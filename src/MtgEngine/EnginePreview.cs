using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace MtgEngine;

// 0.3.41 (PlayerApi 1.5.0, D67, I24; walkthroughs 2026-12-05 §3 and 2026-12-17 combat-preview delta): the combat preview. A player
// asks "if these attack and those block, what happens?" and the engine plays the fight out on a private sandbox engine: a new
// immutable state in which every card the asking seat may not see is a placeholder, a log that extends a copy of the real one, fresh
// engine memory and a fixed random stream. Nobody casts or activates anything (every priority is a pass) and every choice made for a
// player is named in the answer. The real engine is only read (I24).

/// <summary>A combat to preview: the attacking seat's attacks, the blocks each defending seat would declare (a block belongs to the
/// seat that controls its blocker; a defending seat given none declares none) and, for a multiply-blocked attacker, the damage
/// assignment order (510.1c, pre-Foundations, O-2; without one, the order the blocks are listed in).</summary>
public sealed record CombatProposal(int AttackingSeat, ImmutableArray<AttackAssignment> Attacks,
    ImmutableArray<BlockAssignment> Blocks, ImmutableArray<BlockerOrderProposal> Orders);
public sealed record BlockerOrderProposal(int AttackerId, ImmutableArray<int> OrderedBlockerIds);

/// <summary>The answer. Legal=false carries the engine's own reason (I15). Complete=false: the run stopped early (Budget or
/// Unexpected in Flags) and the outcomes are as far as it got.</summary>
public sealed record CombatPreview(bool Legal, string? Rejection, int TurnsAdvanced,
    ImmutableArray<CreatureOutcome> Creatures, ImmutableArray<PlayerOutcome> Players,
    ImmutableArray<PreviewChoice> Choices, ImmutableArray<PreviewFlag> Flags, bool Complete)
{
    /// <summary>1.28.0 (D107): each planeswalker attacked or damaged in this combat; empty when there is none.</summary>
    public ImmutableArray<PlaneswalkerOutcome> Planeswalkers { get; init; } = ImmutableArray<PlaneswalkerOutcome>.Empty;
}
public sealed record CreatureOutcome(int ObjectId, string DefinitionId, int Controller,
    int? PowerWhenDamageBegins, int? ToughnessWhenDamageBegins,
    ImmutableArray<DamageLine> Dealt, ImmutableArray<DamageLine> Taken,
    bool Dies, string? LeftBattlefieldTo, bool RemovedFromCombat, bool ChangedBeforeCombat);
/// <summary>Step: 1 = the first-strike combat damage step, 2 = the regular one, 0 = any other step (a trigger's damage).</summary>
public sealed record DamageLine(int Step, int SourceId, Target Recipient, int Amount);
public sealed record PlayerOutcome(int Seat, int LifeBefore, int LifeAfter, int CombatDamageTaken, int LifeGained,
    ImmutableArray<CommanderDamageView> CommanderDamageAfter, int PoisonAfter, bool WouldLose, string? LoseReason, bool LostBeforeCombat);
public sealed record PreviewChoice(int Seat, string Rule, string What);
/// <summary>Kind: NoOtherActions, LeftOutHidden, Random, HiddenZoneTouched, TurnsAdvanced, Budget, Unexpected.</summary>
public sealed record PreviewFlag(string Kind, string What);
public sealed record BlocksPreview(bool Legal, string? Rejection, ImmutableArray<AttackerBlockOptions> Attackers, ImmutableArray<PreviewFlag> Flags);
public sealed record AttackerBlockOptions(int AttackerId, int DefenderSeat, ImmutableArray<int> CanBeBlockedBy, int MinimumBlockers);

public sealed partial class GameEngine
{
    internal const string HiddenDefinitionId = "__hidden";
    internal const int PreviewMaxDecisions = 2000, PreviewMaxEvents = 20000;
    /// <summary>D122: a combat of many attackers logs an event or more for each, so the events a preview may log grow with the board; it must end, not limit the tokens.</summary>
    private static int PreviewEventsFor(GameState start) => PreviewMaxEvents + 4 * start.Battlefield.Length;

    /// <summary>The run in progress when this engine is a sandbox; null on every real engine.</summary>
    private PreviewRun? _preview;
    private bool IsSandbox => _preview != null;

    private sealed class PreviewRun
    {
        public required int Seat { get; init; }
        public required int Prefix { get; init; } // the real log's length: entries below it are the frozen prefix
        public required TurnStep StartStep { get; init; }
        public readonly List<PreviewChoice> Choices = new();
        public readonly List<PreviewFlag> Flags = new();
        public List<QueuedTrigger>? Waiting; // D131: a stack preview's triggers that wait (EngineStackPreview.cs); null in a combat preview
        public GameState? DamageStart; // the state as the first combat damage step began (510.1a: power and toughness then)
        public void Flag(string kind, string what) { if (!Flags.Any(f => f.Kind == kind && f.What == what)) Flags.Add(new PreviewFlag(kind, what)); }
        public void Choose(int seat, string rule, string what) { if (!Choices.Any(c => c.Seat == seat && c.Rule == rule && c.What == what)) Choices.Add(new PreviewChoice(seat, rule, what)); }
    }

    /// <summary>TEST-ONLY ablations of the preview (each shown failing in PreviewTests). Never set by engine code.</summary>
    [Flags] internal enum PreviewAblation { None = 0, OnRealEngine = 1, NoRedaction = 2, NoDrop = 4, OffersBuilt = 8, LastListedDefault = 16, SkipFirstStrikeStep = 32, DropEveryTrigger = 64, CommanderDamageBeforeStep = 128, AnswerSearchFirst = 256 }
    internal static PreviewAblation TestPreviewAblation { get; set; }

    // ------------------------------------------------------------------ what the sandbox does with each engine field
    /// <summary>Every instance field of GameEngine and what the sandbox constructor does with it (the test lists the fields by
    /// reflection and fails on one this table does not name). staging: must be null (or empty) for a preview to be allowed and
    /// starts null in the sandbox; copied: the sandbox starts from the real value; redacted: the state; prefix: the log; fresh: a
    /// new value; scratch: written just before its one reader in the same call (SubmitMana reads `_castMove` right after
    /// RunCastPay sets it), so a stale value is never read and the sandbox starts it null; sandbox: the sandbox's own; test: a TEST-ONLY seam, left at its default (the library never sets a seam: I1).</summary>
    internal static readonly IReadOnlyDictionary<string, string> SandboxFieldTable = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["<State>k__BackingField"] = "redacted", ["<Pending>k__BackingField"] = "copied", ["<Cards>k__BackingField"] = "sandbox",
        ["_log"] = "prefix", ["_seq"] = "copied", ["_nextRequestId"] = "copied", ["_damageDealtFor"] = "copied", ["_preMove"] = "fresh",
        ["_preview"] = "sandbox", ["_imagined"] = "fresh", ["_known"] = "fresh", ["_noTargets"] = "fresh", ["_boardMana"] = "fresh" /* 0.3.89 (D124) */, ["_asIfUnprotected"] = "fresh", // 0.3.87 (D121): what a view kept, and a mark set and cleared in one call
        ["_cast"] = "staging", ["_castMove"] = "scratch", ["_castReversed"] = "scratch", ["_paying"] = "scratch", ["_pendingReplacement"] = "staging", ["_pendingCopyChoice"] = "staging",
        ["_decisionNote"] = "scratch", ["_activation"] = "staging", ["_manaChoice"] = "staging", ["_sourceChoice"] = "staging", ["_optional"] = "staging", ["_optionalAccepted"] = "staging",
        ["_search"] = "staging", ["_triggerTargets"] = "staging", ["_group"] = "staging", ["_carriedDamage"] = "staging",
        ["_sbaBatch"] = "staging", ["_sbaClean"] = "fresh", ["_sbaMark"] = "staging", ["_sbaMarkRequest"] = "staging", ["_czAnswers"] = "staging",
        ["_marks"] = "fresh", ["_loop"] = "staging", ["_driving"] = "fresh", ["_answering"] = "fresh", ["_mustAct"] = "fresh", // D126: a loop's preview sets the sandbox's own _loop (TryRound)
        ["_myriad"] = "staging", ["_groupAsk"] = "scratch", ["_effectChoice"] = "staging", // 0.3.48 (D83) // 0.3.42: myriad's pending question; a target group asked and recorded in one call
        ["<TestShortPaymentThrows>k__BackingField"] = "test", // 0.3.64 (D98, step 0)
        ["<TestSbaAblation>k__BackingField"] = "test", ["<TestEmitHook>k__BackingField"] = "test", ["<TestCAblation>k__BackingField"] = "test",
        ["<TestDAblation>k__BackingField"] = "test", ["<TestGAblation>k__BackingField"] = "test", ["<TestTriggerTargetAblation>k__BackingField"] = "test",
        ["<TestManaSickAblation>k__BackingField"] = "test", ["<TestSacrificeDoesNothing>k__BackingField"] = "test",
        ["<TestCostStepRewrite>k__BackingField"] = "test", ["<TestAttachAblation>k__BackingField"] = "test", ["<TestE7aAblation>k__BackingField"] = "test", ["<TestE10Ablation>k__BackingField"] = "test", ["<TestModesAblation>k__BackingField"] = "test", ["<TestXAblation>k__BackingField"] = "test", ["<TestConvokeAblation>k__BackingField"] = "test", ["<TestWardAblation>k__BackingField"] = "test", ["<TestE9bAblation>k__BackingField"] = "test", ["<TestE8bAblation>k__BackingField"] = "test", ["<TestDiceAblation>k__BackingField"] = "test", ["<TestB6bAblation>k__BackingField"] = "test", ["<TestDiceResultModifier>k__BackingField"] = "test",
        ["<TestOptionalAblation>k__BackingField"] = "test", ["<TestListAblation>k__BackingField"] = "test", ["<TestWatcherAblation>k__BackingField"] = "test",
    };

    /// <summary>The first staging field that is open, by name, else null. A preview is allowed only when this is null (and the pending
    /// request is a priority, declare attackers or declare blockers request).</summary>
    internal string? OpenStaging()
    {
        if (_cast != null) return "_cast";
        if (_pendingReplacement != null) return "_pendingReplacement";
        if (_pendingCopyChoice != null) return "_pendingCopyChoice";
        if (_activation != null) return "_activation";
        if (_manaChoice != null) return "_manaChoice";
        if (_sourceChoice != null) return "_sourceChoice";
        if (_effectChoice != null) return "_effectChoice";
        if (_optional != null) return "_optional";
        if (_optionalAccepted != null) return "_optionalAccepted";
        if (_search != null) return "_search";
        if (_triggerTargets != null) return "_triggerTargets";
        if (_group != null) return "_group";
        if (_carriedDamage != null) return "_carriedDamage";
        if (_sbaBatch != null) return "_sbaBatch";
        if (_sbaMark != null) return "_sbaMark";
        if (_sbaMarkRequest != null) return "_sbaMarkRequest";
        if (_czAnswers != null) return "_czAnswers";
        if (_myriad != null) return "_myriad"; // 0.3.42
        if (_loop != null) return "_loop"; // D126
        return null;
    }

    private string? PreviewNotAllowed(int seat)
    {
        if (seat < 0 || seat >= State.Players.Length) return $"No seat {seat}.";
        if (State.IsGameOver) return "The game is over.";
        if (Pending is not (PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest))
            return "A preview is available only while a priority, declare attackers or declare blockers request is pending.";
        if (OpenStaging() is string f) return $"A preview is not available while the engine is in the middle of a step ({f}).";
        return null;
    }

    // ------------------------------------------------------------------ the sandbox
    private static readonly ConditionalWeakTable<CardDatabase, CardDatabase> SandboxDatabases = new();

    /// <summary>The real database plus the placeholder definition (no types, no abilities, no cost), built once per database.</summary>
    private static CardDatabase SandboxDatabaseOf(CardDatabase real)
        => SandboxDatabases.GetValue(real, r => new CardDatabase(r.All.Append(new CardDefinition(HiddenDefinitionId, "a hidden card", "", null, null, null, ""))));

    /// <summary>D67: a sandbox engine for seat <paramref name="seat"/>, built by a constructor (not MemberwiseClone): the redacted
    /// state, the real pending request, a copy of the real log (the frozen prefix), the real counters and the combat-damage mark,
    /// every staging field null, every TEST-ONLY seam at its default (only tests set seams: I1, 0.2.19). See SandboxFieldTable.</summary>
    private GameEngine(GameEngine real, int seat) : this(SandboxDatabaseOf(real.Cards))
    {
        State = (TestPreviewAblation & PreviewAblation.NoRedaction) != 0 ? real.State : Redact(real.State, seat, real.TopSeenBy(seat));
        Pending = real.Pending;
        _log = new List<GameEvent>(real._log);
        _seq = real._seq;
        _nextRequestId = real._nextRequestId;
        _damageDealtFor = real._damageDealtFor;
        _preview = new PreviewRun { Seat = seat, Prefix = real._log.Count, StartStep = real.State.Step };
    }

    /// <summary>D64/D67: every object seat <paramref name="seat"/> may not see (every library but its own top card where it sees that, other seats' hands, face-down cards in exile it may not look at) becomes a placeholder
    /// with the same id, owner, controller and zone (the object with its definition replaced); zone sizes stay (401.2, 402.3). A
    /// commander card keeps its identity, as in the views (903.3, PLAYER_API.md §10), except one it may not look at in exile. The random stream becomes a fixed constant.</summary>
    internal static GameState Redact(GameState s, int seat, int? top = null)
    {
        var objs = s.Objects.ToBuilder();
        var hand = s.Players[seat].Hand;
        foreach (var (id, o) in s.Objects)
            if (o.Zone == Zone.Exile && HiddenLink(s, id) is { } face && !MayLook(face, seat)) objs[id] = o with { DefinitionId = HiddenDefinitionId, CommanderKey = null }; // D110: a face-down commander too (406.3), as its view
            else if (o.CommanderKey == null && (o.Zone == Zone.Library && id != top || (o.Zone == Zone.Hand && !hand.Contains(id))))
                objs[id] = o with { DefinitionId = HiddenDefinitionId };
        return s with { Objects = objs.ToImmutable(), Rng = RngState.FromSeed(0) };
    }

    /// <summary>In a sandbox, the log entries this engine may read for its own batch: the suffix only (I24, design §3.3).</summary>
    private int SandboxLogFloor => _preview?.Prefix ?? 0;

    /// <summary>In a sandbox, a prefix move out of a zone hidden to the asking seat (a library, another seat's hand) answers nothing.</summary>
    private bool HiddenPrefixMove(int k, ObjectMovedZoneEvent e)
        => _preview is { } p && k < p.Prefix && (e.FromZone == Zone.Library || (e.FromZone == Zone.Hand && e.NewObject.OwnerIndex != p.Seat));

    /// <summary>In a sandbox, a triggered ability whose effect reads or moves a hidden card or uses randomness is left out as it would be
    /// put on the stack (the TriggerDroppedEvent path), and named in Flags. Returns true when dropped.</summary>
    private bool SandboxDropsTrigger(QueuedTrigger q)
    {
        if (_preview is not { Waiting: null } p || _loop != null || (TestPreviewAblation & PreviewAblation.NoDrop) != 0) return false; // D126: a round that reads a hidden card or chance isn't tried at all
        bool hidden = DslVocabulary.ReadsHiddenOrRandom(q.Effect, q.Pump?.Word)
            || (q.Effect == CardEffect.EffectList && q.Pump?.List is { } ql && ql.Any(x => DslVocabulary.ReadsHiddenOrRandom(x.Effect, x.Word))); // 0.3.46 (D81)
        if (!hidden && (TestPreviewAblation & PreviewAblation.DropEveryTrigger) == 0) return false;
        bool random = q.Effect == CardEffect.RollDice || q.Pump?.Word == "random"
            || (q.Effect == CardEffect.EffectList && q.Pump?.List is { } rl && rl.Any(x => x.Effect == CardEffect.RollDice)); // 0.3.51: the Hammer
        string src = Cards.TryGet(q.DefinitionId, out var d) && d != null ? d.Name : q.DefinitionId;
        p.Flag(random ? "Random" : "LeftOutHidden", $"An ability of {src} #{q.SourceObjectId} was left out: {TriggerItem(p.Seat, q).Text}");
        Append(new TriggerDroppedEvent(0, q.TriggerId, $"left out of the preview: {NamedTriggerLine(p.Seat, q)}"));
        return true;
    }

    /// <summary>In a sandbox, a priority request carries the pass only (nobody acts, so no offer is read; design §3.8).</summary>
    private bool SandboxPriorityRequest(int pi)
    {
        if (!IsSandbox || _loop is { Running: true } || (TestPreviewAblation & PreviewAblation.OffersBuilt) != 0) return false; // D126: in a loop's preview the proposer acts
        Pending = new PriorityActionRequest(NextReq(), pi, State.Step, false, ImmutableArray.Create(new AvailableAction(PriorityActionType.Pass, 0, "")));
        return true;
    }

    // ------------------------------------------------------------------ the questions
    /// <summary>Runner twin of <see cref="PlayerSeat.PreviewCombat"/>: the preview as seat <paramref name="seat"/> may know it.</summary>
    public CombatPreview PreviewCombatFor(int seat, CombatProposal proposal)
    {
        if (PreviewNotAllowed(seat) is string why) return Refused(why);
        if (proposal.AttackingSeat < 0 || proposal.AttackingSeat >= State.Players.Length || !State.Players[proposal.AttackingSeat].IsAlive)
            return Refused($"Seat {proposal.AttackingSeat} can't attack: no such seat in the game.");
        var sb = SandboxFor(seat);
        try { return sb.RunCombat(Norm(proposal)); }
        finally { EndRun(sb); }
    }

    /// <summary>Runner twin of <see cref="PlayerSeat.PreviewBlocks"/>.</summary>
    public BlocksPreview PreviewBlocksFor(int seat, int attackingSeat, ImmutableArray<AttackAssignment> attacks)
    {
        if (PreviewNotAllowed(seat) is string why) return new BlocksPreview(false, why, ImmutableArray<AttackerBlockOptions>.Empty, ImmutableArray<PreviewFlag>.Empty);
        if (attackingSeat < 0 || attackingSeat >= State.Players.Length || !State.Players[attackingSeat].IsAlive)
            return new BlocksPreview(false, $"Seat {attackingSeat} can't attack: no such seat in the game.", ImmutableArray<AttackerBlockOptions>.Empty, ImmutableArray<PreviewFlag>.Empty);
        var sb = SandboxFor(seat);
        try { return sb.RunBlocks(Norm(new CombatProposal(attackingSeat, attacks, default, default))); }
        finally { EndRun(sb); }
    }

    private GameEngine SandboxFor(int seat)
    {
        if ((TestPreviewAblation & PreviewAblation.OnRealEngine) == 0) return new GameEngine(this, seat);
        _preview = new PreviewRun { Seat = seat, Prefix = _log.Count, StartStep = State.Step }; // TEST-ONLY (I24 ablation): the run plays on the real engine
        return this;
    }

    private void EndRun(GameEngine sb) { if (ReferenceEquals(sb, this)) _preview = null; } // TEST-ONLY path (OnRealEngine)

    /// <summary>D67 (delta §2): every <see cref="DecisionRequest"/> subtype, answered by the sandbox with a stated default or never
    /// reached (only inside a cast, an activation, a search or the game's start, which a sandbox never begins). A test fails on a
    /// subtype this table does not name. A never-reached request met in a run ends it with Complete=false and flag Unexpected.</summary>
    internal static readonly IReadOnlyDictionary<Type, bool> SandboxAnswers = new Dictionary<Type, bool>
    {
        [typeof(PriorityActionRequest)] = true, [typeof(DeclareAttackersRequest)] = true, [typeof(DeclareBlockersRequest)] = true,
        [typeof(OrderBlockersRequest)] = true, [typeof(TriggerOrderRequest)] = true, [typeof(ReplacementOrderRequest)] = true,
        [typeof(AbilityTargetsRequest)] = true, [typeof(OptionalEffectRequest)] = true, [typeof(CommanderZoneChoiceRequest)] = true,
        [typeof(DiscardRequest)] = true, [typeof(EntryChoiceRequest)] = true, [typeof(ChooseSourceRequest)] = true, [typeof(AttackCostRequest)] = true,
        [typeof(ChooseObjectsRequest)] = true, // 0.3.48 (D83): the first Count options
        [typeof(ChooseModesRequest)] = true, [typeof(GiftRequest)] = true, [typeof(ChooseXRequest)] = true, // D96: the greatest X. D95: the first modes that can be chosen, as few as allowed; no gift
        [typeof(AlternativeCostRequest)] = true, // E9a: the first affordable way, {0} first
        [typeof(ProliferateRequest)] = true, // E9b: nothing chosen
        [typeof(LibraryLookRequest)] = true, // E8b: nothing taken (a trigger with a look is left out)
        [typeof(ChooseWordRequest)] = true, // E8b: the first word listed
        [typeof(FreeCastRequest)] = false, // D100: a free cast is left out of a preview
        [typeof(ScryRequest)] = true, // 0.3.50: every card stays on top in its order (only reached by a resolving spell; a trigger is left out)
        [typeof(TargetSelectionRequest)] = false, [typeof(ManaPaymentRequest)] = false, [typeof(ManaSourcesRequest)] = true /* E8b: a payment during resolution, the suggested sources */,
        [typeof(AbilityCostChoiceRequest)] = false, [typeof(AbilityManaPaymentRequest)] = true /* E8b, as above: the first allocation */, [typeof(ManaChoiceRequest)] = false, [typeof(ChooseManaMixRequest)] = true /* D102: all of the first colour */,
        [typeof(ChooseCopyTargetsRequest)] = false, [typeof(SearchLibraryRequest)] = false, [typeof(ArrangeLibraryTopRequest)] = false,
        [typeof(AssignFoundCardsRequest)] = false, [typeof(MulliganRequest)] = false, [typeof(BottomCardsRequest)] = false, [typeof(LoopAnswerRequest)] = false,
    };

    private static CombatProposal Norm(CombatProposal p) => p with
    {
        Attacks = p.Attacks.IsDefault ? ImmutableArray<AttackAssignment>.Empty : p.Attacks,
        Blocks = p.Blocks.IsDefault ? ImmutableArray<BlockAssignment>.Empty : p.Blocks,
        Orders = p.Orders.IsDefault ? ImmutableArray<BlockerOrderProposal>.Empty : p.Orders,
    };

    private static CombatPreview Refused(string why) => new(false, why, 0, ImmutableArray<CreatureOutcome>.Empty, ImmutableArray<PlayerOutcome>.Empty,
        ImmutableArray<PreviewChoice>.Empty, ImmutableArray<PreviewFlag>.Empty, true);

    // ------------------------------------------------------------------ the driver (runs on the sandbox)
    private sealed class DriveResult
    {
        public string? Illegal;
        public bool Complete = true;
        public int AttackIndex = -1;          // log index from which the combat part begins (the attacks' submission)
        public GameState? AtAttack;            // the sandbox state as the attacks were submitted (or found declared)
        public int TurnsAdvanced;
        public readonly List<DeclareBlockersRequest> BlockRequests = new();
    }

    private static bool CombatStep(TurnStep s) => s is TurnStep.DeclareAttackers or TurnStep.DeclareBlockers or TurnStep.FirstStrikeDamage or TurnStep.CombatDamage;

    /// <summary>Answer every request with the stated defaults until the attacking seat's combat is over (or, blocksOnly, until every
    /// defending seat has been asked for blockers), the game ends or the budget is spent.</summary>
    private DriveResult Drive(CombatProposal p, bool blocksOnly)
    {
        var run = _preview!;
        var res = new DriveResult();
        var usedBlocks = new HashSet<BlockAssignment>();
        int startTurn = State.TurnNumber;
        bool attacked = false;
        int attackTurn = -1;

        // Attacks already declared this combat by the attacking seat: the run starts there and the proposal must name them.
        if (Pending is not DeclareAttackersRequest && State.ActivePlayer == p.AttackingSeat && CombatStep(State.Step)
            && State.Combat is { } c0 && c0.AttackingPlayer == p.AttackingSeat)
        {
            var declared = c0.Attackers.Select(a => new AttackAssignment(a.AttackerId, a.DefenderPlayerIndex) { PlaneswalkerId = a.PlaneswalkerId }).ToHashSet(); // D107
            var asked = p.Attacks.ToHashSet();
            if (!declared.SetEquals(asked))
            {
                static string Name(AttackAssignment a) => $"#{a.AttackerId}→{a.DefenderPlayerIndex}{(a.PlaneswalkerId is int w ? $" (planeswalker #{w})" : "")}";
                var missing = declared.Except(asked).Select(Name);
                var extra = asked.Except(declared).Select(Name);
                res.Illegal = $"Attackers are already declared this combat; the proposal must name them (missing: {string.Join(", ", missing)}; not declared: {string.Join(", ", extra)}).";
                return res;
            }
            attacked = true; attackTurn = State.TurnNumber; res.AttackIndex = _log.Count; res.AtAttack = State;
        }

        int decisions = 0, maxEvents = PreviewEventsFor(State);
        while (true)
        {
            if (State.IsGameOver) break;
            if (attacked && (State.TurnNumber != attackTurn || !CombatStep(State.Step) || State.Combat == null)) break;
            if (blocksOnly && attacked && State.Step != TurnStep.DeclareAttackers && Pending is PriorityActionRequest) break;
            if (decisions >= PreviewMaxDecisions || _log.Count - run.Prefix >= maxEvents)
            { run.Flag("Budget", $"stopped after {decisions} decisions and {_log.Count - run.Prefix} events"); res.Complete = false; break; }
            if (!attacked && State.TurnNumber - startTurn > State.Players.Length)
            { run.Flag("Budget", $"seat {p.AttackingSeat} did not reach a declare attackers step within {State.Players.Length} turns"); res.Complete = false; break; }
            var req = Pending;
            if (req == null) { run.Flag("Unexpected", "no request was pending"); res.Complete = false; break; }

            DecisionResponse? resp;
            bool proposalAnswer = false;
            switch (req)
            {
                case PriorityActionRequest pr:
                    run.Flag("NoOtherActions", "every player passes priority: nobody casts a spell or activates an ability");
                    resp = new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass);
                    break;
                case DeclareAttackersRequest dar when dar.PlayerIndex == p.AttackingSeat && !attacked:
                    res.AttackIndex = _log.Count; res.AtAttack = State;
                    resp = new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, p.Attacks);
                    proposalAnswer = true;
                    break;
                case DeclareAttackersRequest { Suggested: { } must } dar: // D105 (508.1d): a goaded creature attacks where the engine suggests
                    run.Choose(dar.PlayerIndex, "508.1d", $"seat {dar.PlayerIndex} declares only the attacks its creatures must make (turn {State.TurnNumber})");
                    resp = new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, must);
                    break;
                case DeclareAttackersRequest dar:
                    run.Choose(dar.PlayerIndex, "508.1", $"seat {dar.PlayerIndex} declares no attackers (turn {State.TurnNumber})");
                    resp = new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, ImmutableArray<AttackAssignment>.Empty);
                    break;
                case DeclareBlockersRequest dbr:
                    {
                        if (attacked) res.BlockRequests.Add(dbr);
                        var mine = attacked && !blocksOnly
                            ? p.Blocks.Where(b => State.Objects.TryGetValue(b.BlockerId, out var bo) && bo.Zone == Zone.Battlefield
                                && Ctl(bo, StoredCtl.Combat) == dbr.PlayerIndex).ToImmutableArray()
                            : ImmutableArray<BlockAssignment>.Empty;
                        foreach (var b in mine) usedBlocks.Add(b);
                        proposalAnswer = !mine.IsEmpty;
                        if (mine.IsEmpty && dbr.Suggested is { IsEmpty: false } sug)
                        {
                            // 0.3.42 (509.1c, D78): a defender bound by block requirements declares the engine's suggested blocks.
                            run.Choose(dbr.PlayerIndex, "509.1c", $"seat {dbr.PlayerIndex} declares the blocks its requirements need (turn {State.TurnNumber})");
                            mine = sug;
                        }
                        else if (mine.IsEmpty) run.Choose(dbr.PlayerIndex, "509.1a", $"seat {dbr.PlayerIndex} declares no blockers (turn {State.TurnNumber})");
                        resp = new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, mine);
                        break;
                    }
                case OrderBlockersRequest obr:
                    {
                        var given = p.Orders.FirstOrDefault(o => o.AttackerId == obr.AttackerId);
                        if (given != null) { resp = new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, given.OrderedBlockerIds); proposalAnswer = true; }
                        else
                        {
                            var listed = p.Blocks.Where(b => b.AttackerId == obr.AttackerId && obr.BlockerIds.Contains(b.BlockerId)).Select(b => b.BlockerId)
                                .Concat(obr.BlockerIds).Distinct().ToImmutableArray();
                            if ((TestPreviewAblation & PreviewAblation.LastListedDefault) != 0) listed = listed.Reverse().ToImmutableArray();
                            run.Choose(obr.PlayerIndex, "510.1c", $"damage assignment order for #{obr.AttackerId}: {string.Join(", ", listed.Select(i => "#" + i))} (the order the blocks are listed in)");
                            resp = new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, listed);
                        }
                        break;
                    }
                case TriggerOrderRequest tor:
                    {
                        var order = DefaultOrder(tor.TriggerIds);
                        run.Choose(tor.PlayerIndex, "603.3b", $"triggered abilities put on the stack in the listed order: {string.Join(", ", order)}");
                        resp = new TriggerOrderResponse(tor.RequestId, tor.PlayerIndex, order);
                        break;
                    }
                case ReplacementOrderRequest ror:
                    {
                        var order = DefaultOrder(ror.CandidateReplacementIds);
                        run.Choose(ror.PlayerIndex, "616.1", $"{ror.Description}: replacement effects applied in the listed order {string.Join(", ", order)}");
                        resp = new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order);
                        break;
                    }
                case AbilityTargetsRequest atr when !atr.Options.IsEmpty:
                    {
                        var o = atr.Options[0];
                        run.Choose(atr.PlayerIndex, "603.3d", $"{atr.Description} → the first option listed: {o.Label}");
                        resp = new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex, ImmutableArray.Create(new Target(o.Type, o.Id)));
                        break;
                    }
                case OptionalEffectRequest oer: // a payment (118.12a) as any other: paid
                    run.Choose(oer.PlayerIndex, oer.Cost != null ? "118.12a" : "603.5", $"{oer.Description} → yes");
                    resp = new OptionalEffectResponse(oer.RequestId, oer.PlayerIndex, true);
                    break;
                case CommanderZoneChoiceRequest czr:
                    run.Choose(czr.PlayerIndex, czr.Rule, $"{czr.Description} → yes, to the command zone");
                    resp = new CommanderZoneChoiceResponse(czr.RequestId, czr.PlayerIndex, true);
                    break;
                case DiscardRequest dr:
                    {
                        var disc = dr.HandCardIds.Take(dr.CountToDiscard).ToImmutableArray();
                        run.Choose(dr.PlayerIndex, dr.Reason != null ? "701.9" : "514.1", $"seat {dr.PlayerIndex} discards the first {disc.Length} card(s) listed (turn {State.TurnNumber})");
                        resp = new DiscardResponse(dr.RequestId, dr.PlayerIndex, disc);
                        break;
                    }
                case EntryChoiceRequest ecr when !ecr.Options.IsEmpty || ecr.AllowNone:
                    {
                        string pick = ecr.Options.IsEmpty ? "none" : ecr.Options[0];
                        string rule = ecr.EntryKind switch { "reveal" => "614.12a", "copy" => "707.5", "enchant" => "303.4f", Riot.Node => Riot.Rule, _ => "614.1c" };
                        run.Choose(ecr.PlayerIndex, rule, $"{ecr.Description} (#{ecr.EntryObjectId}) → the first option listed: {pick}");
                        resp = new EntryChoiceResponse(ecr.RequestId, ecr.PlayerIndex, pick);
                        break;
                    }
                case AttackCostRequest acq: // 0.3.42 (D77): the suggested sources, each Phyrexian half as mana where the pool pays it, else life
                    run.Choose(acq.PlayerIndex, "508.1h", $"the attack's cost {acq.Cost} → paid with the suggested sources");
                    resp = new AttackCostResponse(acq.RequestId, acq.PlayerIndex, acq.Suggested);
                    break;
                case ManaSourcesRequest { SourceStackId: not null } msq: // E8b (608.2g): as the attack's cost above
                    run.Choose(msq.PlayerIndex, "118.12", $"the payment {msq.Cost} → paid with the suggested sources");
                    resp = new ManaSourcesResponse(msq.RequestId, msq.PlayerIndex, msq.Suggested);
                    break;
                case AbilityManaPaymentRequest { SourceStackId: not null } rpq: // E8b
                    run.Choose(rpq.PlayerIndex, "118.12", $"the payment {rpq.Cost} → the first way to pay it");
                    resp = new AbilityManaPaymentResponse(rpq.RequestId, rpq.PlayerIndex, 0);
                    break;
                case ChooseWordRequest cwq when !cwq.Options.IsEmpty: // E8b (608.2d): the player is not asked
                    run.Choose(cwq.PlayerIndex, "608.2d", $"{cwq.Description} → the first option listed: {cwq.Options[0]}");
                    resp = new ChooseWordResponse(cwq.RequestId, cwq.PlayerIndex, cwq.Options[0]);
                    break;
                case ChooseModesRequest mq when mq.Options.Count(o => o.Legal) >= mq.Least: // 601.2b: the player is not asked
                    {
                        var ms = mq.Options.Where(o => o.Legal).Take(mq.Least).ToList();
                        run.Choose(mq.PlayerIndex, "700.2", $"which modes → {string.Join(" / ", ms.Select(o => o.Sentence))}");
                        resp = new ChooseModesResponse(mq.RequestId, mq.PlayerIndex, ms.Select(o => o.Index).ToImmutableArray());
                        break;
                    }
                case ChooseXRequest xq: // D96 (107.3a): the greatest X that can be paid
                    run.Choose(xq.PlayerIndex, "107.3a", $"X → {xq.Most}");
                    resp = new ChooseXResponse(xq.RequestId, xq.PlayerIndex, xq.Most);
                    break;
                case ChooseManaMixRequest mxq: // D102: the player is not asked
                    run.Choose(mxq.PlayerIndex, "106.1", $"which mana → {mxq.Amount} {mxq.Colors[0]}");
                    resp = new ChooseManaMixResponse(mxq.RequestId, mxq.PlayerIndex, ImmutableArray.Create(new ManaAmount(mxq.Colors[0], mxq.Amount)));
                    break;
                case GiftRequest gq:
                    run.Choose(gq.PlayerIndex, "702.174a", "the gift → not promised");
                    resp = new GiftResponse(gq.RequestId, gq.PlayerIndex, null);
                    break;
                case AlternativeCostRequest aq when aq.Options.Any(o => o.Affordable): // E9a (601.2b): the first affordable way, {0} first
                    {
                        int w = aq.Options.TakeWhile(o => !o.Affordable).Count();
                        run.Choose(aq.PlayerIndex, "601.2b", $"which cost to pay → {aq.Options[w].Kind switch { Ways.Free => "{0}", Ways.Printed => "the printed cost " + aq.Options[w].Cost, Ways.ManaValue => $"{aq.Options[w].Cost}, its mana value", var k => $"its {k} cost{(aq.Options[w].Tap == null ? " " + aq.Options[w].Cost : "")}" }}");
                        resp = new AlternativeCostResponse(aq.RequestId, aq.PlayerIndex, w);
                        break;
                    }
                case ProliferateRequest plq: // E9b (701.34a): the player is not asked; none is a legal choice
                    run.Choose(plq.PlayerIndex, "701.34a", $"{plq.Description} → nothing chosen");
                    resp = new ProliferateResponse(plq.RequestId, plq.PlayerIndex, ImmutableArray<int>.Empty, ImmutableArray<int>.Empty);
                    break;
                case LibraryLookRequest lq: // E8b (701.20e): a redacted library; nothing is taken or revealed
                    run.Choose(lq.PlayerIndex, "701.20e", $"{lq.Description} → no card taken");
                    resp = new LibraryLookResponse(lq.RequestId, lq.PlayerIndex, lq.Least > 0 ? lq.Eligible.Take(lq.Least).ToImmutableArray() : ImmutableArray<int>.Empty, ImmutableArray<int>.Empty); // D96: Least is never above 0 in a redacted library
                    break;
                case ScryRequest sq: // 0.3.50 (701.22a): a redacted library; nothing moves, nothing is revealed
                    run.Choose(sq.PlayerIndex, "701.22a", $"{sq.Description} → every card stays on top in its order");
                    resp = new ScryResponse(sq.RequestId, sq.PlayerIndex, sq.Cards, ImmutableArray<int>.Empty);
                    break;
                case ChooseObjectsRequest cor when cor.Options.Length >= cor.Count: // 0.3.48 (D83)
                    {
                        var pick = cor.Options.Take(cor.Count).ToImmutableArray();
                        run.Choose(cor.PlayerIndex, "608.2c", $"{cor.Description} → the first {pick.Length} listed");
                        resp = new ChooseObjectsResponse(cor.RequestId, cor.PlayerIndex, pick);
                        break;
                    }
                case ChooseSourceRequest csq when !csq.Options.IsEmpty:
                    run.Choose(csq.PlayerIndex, "609.7a", $"{csq.Description} → the first source listed: #{csq.Options[0]}");
                    resp = new ChooseSourceResponse(csq.RequestId, csq.PlayerIndex, csq.Options[0]);
                    break;
                case SearchLibraryRequest slr when (TestPreviewAblation & PreviewAblation.AnswerSearchFirst) != 0:
                    {
                        // TEST-ONLY (the non-interference ablation, walkthrough 2026-12-05 §3.3 (a)): with the drop off and no
                        // redaction, the real library decides; never reached in production (SandboxAnswers: a search is never met).
                        var found = slr.Eligible.Take(slr.Max).ToImmutableArray();
                        run.Choose(slr.PlayerIndex, "701.23", "search found " + string.Join(", ", found.Select(id => $"#{id} {State.Objects[id].DefinitionId}")));
                        resp = new SearchLibraryResponse(slr.RequestId, slr.PlayerIndex, found);
                        break;
                    }
                default:
                    resp = null;
                    break;
            }
            if (resp == null)
            {
                // SandboxAnswers: a request the sandbox never reaches (only inside a cast, an activation, a search or the game's start).
                run.Flag("Unexpected", $"the run met a {req.Kind} request for seat {req.PlayerIndex}, which a preview never answers");
                res.Complete = false;
                break;
            }
            var r = SubmitDecision(resp);
            if (!r.Ok)
            {
                if (proposalAnswer) { res.Illegal = r.Rejection?.Reason ?? "rejected"; return res; }
                run.Flag("Unexpected", $"the engine refused the default answer to a {req.Kind} request: {r.Rejection?.Reason}");
                res.Complete = false;
                break;
            }
            if (req is DeclareAttackersRequest dar2 && dar2.PlayerIndex == p.AttackingSeat && !attacked) { attacked = true; attackTurn = State.TurnNumber; }
            decisions++;
        }
        if (res.Illegal == null && !attacked && res.Complete && State.IsGameOver)
            run.Flag("Unexpected", "the game ended before the attacking seat's declare attackers step");
        res.TurnsAdvanced = _log.Skip(run.Prefix).Take(res.AttackIndex < 0 ? int.MaxValue : res.AttackIndex - run.Prefix).Count(e => e is TurnStartedEvent);
        if (res.TurnsAdvanced > 0) run.Flag("TurnsAdvanced", $"the run passed {res.TurnsAdvanced} turn(s) to reach seat {p.AttackingSeat}'s combat");
        if (res.Illegal == null && !blocksOnly)
        {
            var unused = p.Blocks.Where(b => !usedBlocks.Contains(b)).ToList();
            if (attacked && unused.Count > 0 && res.Complete)
                res.Illegal = $"These blocks were never declared (no defending seat controls the blocker, or its attacker is not attacking that seat): {string.Join(", ", unused.Select(b => $"#{b.BlockerId}→#{b.AttackerId}"))}.";
        }
        return res;
    }

    private ImmutableArray<int> DefaultOrder(ImmutableArray<int> listed)
        => (TestPreviewAblation & PreviewAblation.LastListedDefault) != 0 ? listed.Reverse().ToImmutableArray() : listed;

    private void FlagSuffix()
    {
        var run = _preview!;
        for (int k = run.Prefix; k < _log.Count; k++)
            switch (_log[k])
            {
                case RandomChosenEvent or DiceRolledEvent or CoinFlippedEvent or LibraryShuffledEvent or LibraryBottomedEvent:
                    run.Flag("Random", $"the run used a random result ({_log[k].GetType().Name.Replace("Event", "")}); the outcome is one possible result");
                    break;
                case CardDrawnEvent or DrawAttemptedEmptyEvent:
                    run.Flag("HiddenZoneTouched", "a card was drawn: the run drew a placeholder");
                    break;
                case ObjectMovedZoneEvent mv when mv.FromZone == Zone.Library || mv.NewObject.Zone == Zone.Library
                    || (mv.FromZone == Zone.Hand && mv.NewObject.OwnerIndex != run.Seat):
                    run.Flag("HiddenZoneTouched", $"a card moved {mv.FromZone} → {mv.NewObject.Zone}: the run moved a placeholder");
                    break;
            }
    }

    private CombatPreview RunCombat(CombatProposal p)
    {
        var d = Drive(p, blocksOnly: false);
        var run = _preview!;
        if (d.Illegal != null) return new CombatPreview(false, d.Illegal, d.TurnsAdvanced, ImmutableArray<CreatureOutcome>.Empty, ImmutableArray<PlayerOutcome>.Empty,
            run.Choices.ToImmutableArray(), run.Flags.ToImmutableArray(), d.Complete);
        FlagSuffix();
        int combatFrom = d.AttackIndex < 0 ? _log.Count : d.AttackIndex;
        var at = d.AtAttack ?? State;

        // The step each suffix event was committed in.
        var step = new TurnStep[_log.Count];
        var cur = run.StartStep;
        for (int k = run.Prefix; k < _log.Count; k++)
        {
            if (_log[k] is StepAdvancedEvent sa) cur = sa.NewStep; else if (_log[k] is TurnStartedEvent) cur = TurnStep.Untap;
            step[k] = cur;
        }

        // Who is in the combat: attackers and blockers as declared, and every object dealt or dealing damage in it.
        var ids = new List<int>();
        void Add(int id) { if (!ids.Contains(id)) ids.Add(id); }
        for (int k = combatFrom; k < _log.Count; k++)
            switch (_log[k])
            {
                case AttackersDeclaredEvent ad: foreach (var a in ad.Assignments) Add(a.AttackerId); break;
                case BlockersDeclaredEvent bd: foreach (var b in bd.Assignments) Add(b.BlockerId); break;
            }
        if (d.AttackIndex >= 0 && d.AtAttack?.Combat is { } c0 && combatFrom == run.Prefix)
        {
            foreach (var a in c0.Attackers) Add(a.AttackerId);
            foreach (var b in c0.Blockers) Add(b.BlockerId);
        }
        for (int k = combatFrom; k < _log.Count; k++)
            if (_log[k] is DamageDealtEvent dd)
            {
                if (at.Objects.TryGetValue(dd.SourceObjectId, out var so) && so.Zone == Zone.Battlefield) Add(dd.SourceObjectId);
                if (dd.RecipientObjectId is int ro && !dd.Unmarked) Add(ro); // D107: a planeswalker is in Planeswalkers, not among the creatures
            }

        var creatures = ImmutableArray.CreateBuilder<CreatureOutcome>();
        var ds = run.DamageStart;
        foreach (int id in ids)
        {
            var (o, os) = at.Objects.TryGetValue(id, out var ao) ? (ao, at) : State.Objects.TryGetValue(id, out var so2) ? (so2, State) : (null, at);
            if (o == null) continue;
            int? pw = null, tg = null;
            if (ds != null && ds.Objects.TryGetValue(id, out var dso) && dso.Zone == Zone.Battlefield)
            {
                var (types, _) = EffectHooks.DerivedTypes(dso, ds, Cards);
                if (types.Contains("Creature")) { var pt = EffectHooks.LayeredPT(dso, ds, Cards); pw = pt.power; tg = pt.toughness; }
            }
            var dealt = ImmutableArray.CreateBuilder<DamageLine>();
            var taken = ImmutableArray.CreateBuilder<DamageLine>();
            bool dies = false, removed = false; string? leftTo = null;
            for (int k = combatFrom; k < _log.Count; k++)
                switch (_log[k])
                {
                    case DamageDealtEvent dd:
                        {
                            var rcp = dd.RecipientObjectId is int rid ? new Target(TargetType.Permanent, rid) : new Target(TargetType.Player, dd.RecipientPlayerIndex ?? -1);
                            var line = new DamageLine(StepNumber(step[k]), dd.SourceObjectId, rcp, dd.Amount);
                            if (dd.SourceObjectId == id) dealt.Add(line);
                            if (dd.RecipientObjectId == id) taken.Add(line);
                            break;
                        }
                    case ObjectMovedZoneEvent mv when mv.OldObjectId == id && mv.FromZone == Zone.Battlefield && leftTo == null:
                        leftTo = mv.NewObject.Zone.ToString(); dies = mv.NewObject.Zone == Zone.Graveyard; break;
                    case RemovedFromCombatEvent rc when rc.ObjectId == id: removed = true; break;
                }
            bool before = false;
            for (int k = run.Prefix; k < combatFrom && !before; k++)
                before = _log[k] switch
                {
                    DamageDealtEvent dd => dd.RecipientObjectId == id,
                    ObjectMovedZoneEvent mv => mv.NewObject.Id == id,
                    CounterChangedEvent cc => cc.ObjectId == id,
                    _ => false,
                };
            creatures.Add(new CreatureOutcome(id, o.DefinitionId, EffectHooks.DerivedController(o, os, Cards), pw, tg,
                dealt.ToImmutable(), taken.ToImmutable(), dies, leftTo, removed, before));
        }

        // Life gained: every rise of a player's life from the attacks on, read by re-applying the combat part of the log to the
        // state as the attacks began (lifelink rides on DamageDealtEvent, other gains on LifeChangedEvent).
        var gainedBy = new int[State.Players.Length];
        if (d.AtAttack != null)
        {
            var w = d.AtAttack;
            for (int k = combatFrom; k < _log.Count; k++)
            {
                var nx = EventApplier.Apply(w, _log[k]);
                for (int i = 0; i < gainedBy.Length; i++) if (nx.Players[i].Life > w.Players[i].Life) gainedBy[i] = Numbers.Add(gainedBy[i], Numbers.Subtract(nx.Players[i].Life, w.Players[i].Life));
                w = nx;
            }
        }
        var players = ImmutableArray.CreateBuilder<PlayerOutcome>();
        foreach (var ps in State.Players)
        {
            int combatTaken = 0, gained = gainedBy[ps.Index]; bool lose = false, lostBefore = false; string? reason = null;
            for (int k = combatFrom; k < _log.Count; k++)
                switch (_log[k])
                {
                    case DamageDealtEvent dd when dd.RecipientPlayerIndex == ps.Index && dd.IsCombat: combatTaken = Numbers.Add(combatTaken, dd.Amount); break;
                    case PlayerLostEvent pl when pl.PlayerIndex == ps.Index: lose = true; reason = pl.Reason; break;
                }
            for (int k = run.Prefix; k < combatFrom; k++)
                if (_log[k] is PlayerLostEvent pl0 && pl0.PlayerIndex == ps.Index) { lostBefore = true; reason = pl0.Reason; }
            var cdFrom = (TestPreviewAblation & PreviewAblation.CommanderDamageBeforeStep) != 0 ? at.Players[ps.Index] : ps;
            var cd = (cdFrom.CommanderDamage ?? ImmutableList<CommanderDamageTaken>.Empty).OrderBy(c => c.Key)
                .Select(c => new CommanderDamageView(c.Key, CommanderDefId(c.Key), c.Amount)).ToImmutableArray();
            players.Add(new PlayerOutcome(ps.Index, at.Players[ps.Index].Life, ps.Life, combatTaken, gained, cd, ps.PoisonCounters, lose, reason, lostBefore));
        }
        return new CombatPreview(true, null, d.TurnsAdvanced, creatures.ToImmutable(), players.ToImmutable(),
            run.Choices.ToImmutableArray(), run.Flags.ToImmutableArray(), d.Complete) { Planeswalkers = PlaneswalkerOutcomes(at, combatFrom) };
    }

    private static int StepNumber(TurnStep s) => s switch { TurnStep.FirstStrikeDamage => 1, TurnStep.CombatDamage => 2, _ => 0 };

    private BlocksPreview RunBlocks(CombatProposal p)
    {
        var d = Drive(p, blocksOnly: true);
        var run = _preview!;
        if (d.Illegal != null) return new BlocksPreview(false, d.Illegal, ImmutableArray<AttackerBlockOptions>.Empty, run.Flags.ToImmutableArray());
        FlagSuffix();
        var list = ImmutableArray.CreateBuilder<AttackerBlockOptions>();
        if (State.Combat is { } c && c.AttackingPlayer == p.AttackingSeat)
            foreach (var a in c.Attackers.Where(c.InCombat))
            {
                if (!State.Objects.TryGetValue(a.AttackerId, out var ao)) continue;
                var req = d.BlockRequests.LastOrDefault(r => r.PlayerIndex == a.DefenderPlayerIndex);
                var can = req == null ? ImmutableArray<int>.Empty
                    : req.LegalBlockers.Where(b => b.CanBlockAttackerIds.Contains(a.AttackerId)).Select(b => b.CreatureId).ToImmutableArray();
                list.Add(new AttackerBlockOptions(a.AttackerId, a.DefenderPlayerIndex, can, MinimumBlockers(ao)));
            }
        if (!d.Complete) run.Flag("Budget", "the run stopped before every defending seat was asked");
        return new BlocksPreview(true, null, list.ToImmutable(), run.Flags.ToImmutableArray());
    }
}
