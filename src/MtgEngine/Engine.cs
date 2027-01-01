using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
// Game engine: turn structure (500), priority (116/117), stack (405), casting (601),
// resolution (608), SBA (704), mulligan (103.4), elimination (800.4), mana (106),
// combat (506-511), keywords + damage (702), triggers (603).
// Schema v2: the engine states every new ID, order, snapshot, and RNG outcome in
// events; the applier (EventApplier.Apply) is a dumb fold with no Cards database.
// Decision-request protocol: AutoAdvance runs until PendingRequest or GameOver.
using System.Collections.Immutable;

namespace MtgEngine;

public sealed class NewGameOptions
{
    public int PlayerCount { get; set; } = 2;
    public List<List<string>> Decklists { get; set; } = new();
    public ulong Seed { get; set; } = 1;
    public List<string>? PlayerNames { get; set; }
    /// <summary>Designated commander definition id per player (null = none).
    /// Evaluated by the controlsCommander intervening-if predicate.</summary>
    public List<string>? CommanderDefIds { get; set; }
    /// <summary>D1: a second commander per player (two commanders, 702.124; null = none). Its color identity joins the first's.</summary>
    public List<string?>? PartnerDefIds { get; set; }
    /// <summary>CZ (0.3.23, CR 903.6, 702.124b): command-zone mode. Per player, 0-2 commander cards that begin in the command
    /// zone (not in the decklist). Replaces CommanderDefIds/PartnerDefIds (name mode); the two can't be combined.</summary>
    public List<List<string>>? CommandZone { get; set; }
    /// <summary>CZ (903.7): starting life (null = 20). A Commander game passes 40.</summary>
    public int? StartingLife { get; set; }
    public required CardDatabase Cards { get; set; }
}

public sealed record SubmitResult(bool Ok, Rejection? Rejection = null)
{
    public static SubmitResult Success() => new(true);
    public static SubmitResult Fail(string reason) => new(false, new Rejection(reason));
}

internal sealed record PendingCast(int HandCardId, string DefinitionId, ImmutableArray<Target> Targets, bool HasTargets, ManaCost? LockedCost = null,
    ImmutableArray<ManaSourceOption>? ManaSources = null, // 0.3.21: LockedCost (601.2f); 0.3.34: ManaSources (601.2g)
    ImmutableArray<int>? DiscardIds = null, string? Alternative = null, // E9a: the one cost chosen (118.9a)
    // 601.2b-c (D95): the modes (printed order), whether the way to pay and the gift were asked, who was promised it, and the targets of each mode so far.
    ImmutableArray<int>? Modes = null, bool WayAsked = false, bool GiftAsked = false, int? GiftTo = null, int? X = null)
{
    public ImmutableArray<ImmutableArray<Target>> ModeTargets { get; init; } = ImmutableArray<ImmutableArray<Target>>.Empty;
    /// <summary>D97 (702.51a): the permanents that will be tapped to pay, and what is left of LockedCost for the pool (null: all of it).</summary>
    public ImmutableArray<ConvokeOption> Convoke { get; init; } = ImmutableArray<ConvokeOption>.Empty;
    public ManaCost? CostLeft { get; init; }
    /// <summary>D101 (702.34a): the permanent tapped as the flashback cost; it makes no mana for this cast.</summary>
    public int? TapForCost { get; init; }
    /// <summary>D113: the counter the permanent will enter with (CastChoices.EntersWith), settled as the cast began (601.3).</summary>
    public string? EntersWith { get; init; }
    /// <summary>D100 (608.2g): the resolving effect this cast belongs to, and what follows it; null for a cast made with priority.</summary>
    public PendingEffectChoice? For { get; init; }
} // 0.3.48 (D83; 601.2h): the cards chosen to pay the spell's discard cost

public sealed partial class GameEngine
{
    internal GameState State { get; private set; } = null!; // 0.3.32: internal (PLAYER_API.md §6); players read ViewFor / PlayerSeat
    public IReadOnlyList<GameEvent> Log => _log;
    public DecisionRequest? Pending { get; private set; }
    public CardDatabase Cards { get; }

    private List<GameEvent> _log = new(); // not readonly: TestFork copies it
    private int _seq;
    private PendingCast? _cast;
    private PendingReplacementSlot? _pendingReplacement; // 616.1 staging; non-null iff Paused() (a ReplacementOrderRequest or a 903.9b CommanderZoneChoiceRequest)
    private PendingCopyChoice? _pendingCopyChoice; // choose staging; non-null iff Pending is ChooseCopyTargetsRequest
    private int _nextRequestId = 1;
    private (int Turn, int Phase, TurnStep Step)? _damageDealtFor; // engine-memory: combat damage auto-action already done
    // D1 (INT-1, 704.3, 104.4b): engine memory, never state, never logged. The state at the start of the last SBA pass that
    // acted, so the next pass can see a fixed point (SbaStep); _sbaMarkRequest is the 616.1 request id when that pass paused.
    // It exists only across a 616.1 pause, and 616.1 staging is not logged (I18): CheckSbaMark makes it null whenever
    // AutoAdvance returns with anything else pending, so it is invisible wherever an engine could be re-created from its log.
    private GameState? _sbaMark;
    private int? _sbaMarkRequest;
    // D1 Part C (704.3, INT-3): the batch in progress. S0 is the state the check gathered from (fixed history, like an LKI, so
    // reading it at a resume is consistent with I18); Members are the objects it moves; Departed collects the members that left
    // the battlefield, whose source retirements are logged at the batch end. Engine memory only across the batch's own 616.1
    // pauses (CheckSbaMark traps any other survival), so a rebuilt engine never needs it.
    private SbaBatch? _sbaBatch;
    // CZ (0.3.23, CR 704.6d): the owners' answers so far in the SBA check being asked (object id -> to the command zone). Engine
    // memory only while a CommanderZoneChoiceRequest is pending; nothing is committed until every offer is answered, and each
    // resume re-gathers from live state with these answers (I18). Cleared by the check that uses them, a leave and teardown.
    private ImmutableDictionary<int, bool>? _czAnswers;
    private sealed class SbaBatch
    {
        public required GameState S0 { get; init; }
        public required ImmutableHashSet<int> Members { get; init; }
        public List<(int Id, string Reason)> Departed { get; } = new();
    }

    /// <summary>Test/ValidateState accessor (D1 Part C): the batch members that already left the battlefield while their batch is
    /// paused on a 616.1 choice. Their source retirements are deferred to the batch end (INT-3), so only they may have live
    /// replacement/copy entries without a battlefield object. Empty outside a batch.</summary>
    internal IReadOnlySet<int> SbaBatchDeparted => _sbaBatch == null ? ImmutableHashSet<int>.Empty : _sbaBatch.Departed.Select(d => d.Id).ToImmutableHashSet();

    /// <summary>TEST-ONLY ablation seams for D1 Part C (each shown failing in D1SbaBatchTests). None in production.</summary>
    [Flags] internal enum SbaAblation { None = 0, OnePerPass = 1, NoReplacementLookBack = 2, NoTriggerLookBack = 4, NoMarkRequestUpdate = 8, StoredControllerLegend = 16, NoTokenCease = 32, KeptWhenChanged = 64, AlwaysCheck = 128, MadeTooHigh = 256 }
    internal SbaAblation TestSbaAblation { get; set; }

    /// <summary>INT-3: the look-back state for a proposed event, S0 when it is the move of a member of the batch in progress.</summary>
    private GameState? LookBackFor(GameEvent proposed)
        => _sbaBatch != null && (TestSbaAblation & SbaAblation.NoReplacementLookBack) == 0
           && proposed is ObjectMovedZoneEvent mv && _sbaBatch.Members.Contains(mv.OldObjectId) ? _sbaBatch.S0 : null;

    /// <summary>LKI of an object about to move: for a batch member, as it last existed at S0 (603.10a: the members leave in one
    /// event, so the earlier members' departures are not part of what a later member last looked like).</summary>
    private LastKnownInfo LkiOf(GameObject old)
        => _sbaBatch != null && (TestSbaAblation & SbaAblation.NoTriggerLookBack) == 0 && _sbaBatch.Members.Contains(old.Id)
           && _sbaBatch.S0.Objects.TryGetValue(old.Id, out var o0)
            ? EffectHooks.LastKnownOf(o0, _sbaBatch.S0, Cards)
            : GroupLookBack(old.Id) is { } g0 ? EffectHooks.LastKnownOf(g0.Objects[old.Id], g0, Cards) // E1: a destroyAll member (INT-4)
            : EffectHooks.LastKnownOf(old, State, Cards);
    private int NextReq() => _nextRequestId++;

    private GameEngine(CardDatabase cards) { Cards = cards; }

    // ============ construction ============

    public static GameEngine NewGame(NewGameOptions opts)
    {
        if (opts.PlayerCount < 2 || opts.PlayerCount > 6)
            throw new ArgumentOutOfRangeException(nameof(opts.PlayerCount), "Player count must be 2-6 (spec).");
        if (opts.Decklists.Count != opts.PlayerCount)
            throw new ArgumentException("Decklists count must equal player count.");
        foreach (var dl in opts.Decklists)
            if (dl.Count == 0) throw new ArgumentException("Decklists must be non-empty.");
        foreach (var dl in opts.Decklists)
            foreach (var id in dl)
                opts.Cards.Get(id);
        if (opts.CommanderDefIds != null)
        {
            if (opts.CommanderDefIds.Count != opts.PlayerCount)
                throw new ArgumentException("CommanderDefIds count must equal player count.");
            foreach (var cid in opts.CommanderDefIds)
                if (cid != null) opts.Cards.Get(cid);
        }
        if (opts.PartnerDefIds != null)
        {
            if (opts.CommanderDefIds == null || opts.PartnerDefIds.Count != opts.PlayerCount)
                throw new ArgumentException("PartnerDefIds needs CommanderDefIds and one entry per player.");
            foreach (var pid in opts.PartnerDefIds)
                if (pid != null) opts.Cards.Get(pid);
        }

        if (opts.CommandZone != null)
        {
            if (opts.CommanderDefIds != null || opts.PartnerDefIds != null)
                throw new ArgumentException("CommandZone replaces CommanderDefIds/PartnerDefIds; pass one or the other.");
            if (opts.CommandZone.Count != opts.PlayerCount)
                throw new ArgumentException("CommandZone count must equal player count.");
            foreach (var cz in opts.CommandZone)
            {
                if (cz.Count > 2) throw new ArgumentException("At most two commanders per player (702.124).");
                foreach (var cid in cz) opts.Cards.Get(cid);
            }
        }
        if (opts.StartingLife is int sl && sl <= 0) throw new ArgumentException("StartingLife must be positive.");

        var eng = new GameEngine(opts.Cards);
        var names = opts.PlayerNames ?? Enumerable.Range(0, opts.PlayerCount).Select(i => $"P{i}").ToList();
        while (names.Count < opts.PlayerCount) names.Add($"P{names.Count}");
            var empty = new GameState(0, RngState.FromSeed(opts.Seed), 1, 1, 1, 0, 0, TurnStep.Untap, -1, 0,
            ImmutableArray<StackItem>.Empty, ImmutableArray<PlayerState>.Empty, ImmutableArray<int>.Empty,
            ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, ImmutableDictionary<int, GameObject>.Empty,
            ImmutableHashSet<int>.Empty, ImmutableList<int>.Empty, ImmutableHashSet<TurnStep>.Empty,
            ImmutableArray<QueuedTrigger>.Empty, ImmutableArray<DelayedTrigger>.Empty, ImmutableArray<ContinuousEffectEntry>.Empty, 1,
            ImmutableArray<ReplacementEntry>.Empty, 1, ImmutableArray<CopyEntry>.Empty, 1, null,
            GameStatus.PreGameMulligan, null, null);
        eng.State = empty;
        eng.Append(new GameCreatedEvent(0, EventSchema.Version, opts.Seed, opts.PlayerCount, opts.Decklists, names, opts.CommanderDefIds, opts.PartnerDefIds,
            opts.CommandZone?.Select(l => l.ToList()).ToList(), opts.StartingLife));
        for (int p = 0; p < opts.PlayerCount; p++) eng.ShufflePlayer(p);
        for (int p = 0; p < opts.PlayerCount; p++) eng.DrawN(p, 7);
        eng.AutoAdvance();
        return eng;
    }

    /// <summary>Rebuild state by folding a log. No Cards database: events are self-sufficient (schema v2).</summary>
    public static GameState RebuildFromLog(IReadOnlyList<GameEvent> log)
    {
        if (log.Count == 0) throw new ArgumentException("Empty log.");
        if (log[0] is not GameCreatedEvent created)
            throw new ArgumentException("Log must start with GameCreatedEvent.");
        var s = new GameState(0, RngState.FromSeed(created.Seed), 1, 1, 1, 0, 0, TurnStep.Untap, -1, 0,
            ImmutableArray<StackItem>.Empty, ImmutableArray<PlayerState>.Empty, ImmutableArray<int>.Empty,
            ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, ImmutableDictionary<int, GameObject>.Empty,
            ImmutableHashSet<int>.Empty, ImmutableList<int>.Empty, ImmutableHashSet<TurnStep>.Empty,
            ImmutableArray<QueuedTrigger>.Empty, ImmutableArray<DelayedTrigger>.Empty, ImmutableArray<ContinuousEffectEntry>.Empty, 1,
            ImmutableArray<ReplacementEntry>.Empty, 1, ImmutableArray<CopyEntry>.Empty, 1, null,
            GameStatus.PreGameMulligan, null, null);
        foreach (var ev in log) s = EventApplier.Apply(s, ev);
        return s;
    }

    /// <summary>Commit an event: propose through the pre-event hook, assign Seq, fold, log. Returns the logged event.</summary>
    /// <summary>The one place an event enters the log and state. E1: remembers the state immediately before the latest move, the
    /// S0 of a single-move trigger group (603.10a look-back), so a resume's commit needs no staged snapshot (I18).</summary>
    private void CommitLogged(GameEvent e)
    {
        if (e is ObjectMovedZoneEvent) _preMove = (e.Seq, State);
        _log.Add(e);
        var before = State;
        State = EventApplier.Apply(before, e);
        EffectFacts.Carry(before, State, e); TokenGroups.Carry(before, State, e); // D122: speed only
    }
    private (int Seq, GameState S0) _preMove;

    /// <summary>0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §2): the events that trigger castSpell (SpellCastEvent, 601.2i),
    /// becomesTapped (an untapped permanent tapped, 603.2e) and becomesTarget (a spell cast, an ability activated or a triggered
    /// ability put on the stack with targets: 601.2i, 602.2b, 603.3d).</summary>
    private void DetectB2Triggers(GameEvent e, GameState before)
    {
        switch (e)
        {
            case ObjectTappedEvent { Tapped: true } te when before.Objects.TryGetValue(te.ObjectId, out var b) && b.Zone == Zone.Battlefield && !b.Tapped:
                DetectTapTriggers(te.Seq, te.ObjectId);
                break;
            case LifeChangedEvent lc: // E8b (119.9)
                DetectLifeChange(lc, before);
                break;
            case SpellCastEvent sc:
                DetectCastTriggers(sc.Seq, sc.Controller, CastSpellCandidate(sc));
                DetectTargetTriggers(sc.Seq, sc.Controller, sc.Targets, sc.StackId, bySpell: true);
                break;
            case SpellCopiedEvent cp when (TestB2Ablation & B2Ablation.CopyIsCast) != 0:
                DetectCastTriggers(cp.Seq, cp.Controller, CastSpellCandidate(new SpellCastEvent(cp.Seq, cp.CopyStackId, cp.Controller, cp.Copy.DefinitionId, cp.Copy.Id, cp.Targets) { Choices = cp.Choices }));
                break;
            case SpellCopiedEvent mc when !Batch7bAmounts.Off(Batch7bAmounts.Ablation.CopyIgnored): // batch 7b (707.10, 603.2c): "cast or copy", once per copy
                DetectCastTriggers(mc.Seq, mc.Controller, CastSpellCandidate(new SpellCastEvent(mc.Seq, mc.CopyStackId, mc.Controller, mc.Copy.DefinitionId, mc.Copy.Id, mc.Targets) { Choices = mc.Choices }), copied: true); // 107.3g, 707.10: the copy's X
                break;
            case AbilityActivatedEvent ae:
                DetectTargetTriggers(ae.Seq, ae.Item.ControllerIndex, ae.Item.Targets, ae.Item.StackId);
                break;
            case TriggerPlacedEvent tp:
                DetectTargetTriggers(tp.Seq, tp.Controller, tp.Targets, tp.StackId);
                break;
        }
        // Its targets, kept or new, become the targets of the copy (D94); outside the switch, whose copy cases are about casting.
        if (e is SpellCopiedEvent ct && (TestWardAblation & WardAblation.CopyTargetsUnseen) == 0) DetectTargetTriggers(ct.Seq, ct.Controller, ct.Targets, ct.CopyStackId, bySpell: true);
        if (e is AbilityCopiedEvent ac) DetectTargetTriggers(ac.Seq, ac.Item.ControllerIndex, ac.Item.Targets, ac.Item.StackId); // D116
        if (e is TargetsChangedEvent tc && !StackCopies.Off(StackCopies.Ablation.ChangeUnseen) && before.Stack.FirstOrDefault(i => i.StackId == tc.StackId) is { } was) // 603.2e: what already was a target doesn't become one
            DetectTargetTriggers(tc.Seq, was.ControllerIndex, StackCopies.Off(StackCopies.Ablation.KeptTriggersAgain) ? tc.Targets : tc.Targets.Where(t => !was.Targets.Contains(t)).ToImmutableArray(), was.StackId, was.Kind == StackItemKind.Spell);
    }

    private GameEvent Append(GameEvent ev)
    {
        var proposed = EffectHooks.Propose(ev, State);
        var withSeq = proposed with { Seq = _seq++ };
        var before = State;
        CommitLogged(withSeq);
        if (withSeq is not (ObjectMovedZoneEvent or TokenCreatedEvent)) CheckStory(); // E8a (702.195c); a move or token: once its copy is applied, in DetectWatchers
        DetectB2Triggers(withSeq, before); // 0.3.37 (v0.26): cast / tapped / target triggers (never in replay: I7)
        if (withSeq is TurnStartedEvent ts) Append(new PlayerTurnBeganEvent(0, ts.ActivePlayer, ts.TurnNumber)); // 0.3.1: 302.6 marks
        return withSeq;
    }

    /// <summary>616.1 propose/commit split. 0/1 candidates: today's synchronous
    /// fast path (commit main first, then applied/retired facts). ≥2
    /// candidates: stage the unsequenced base intent + candidate ids + caller
    /// tail, emit a ReplacementOrderRequest, and return null WITHOUT committing
    /// anything (no Seq consumed, nothing logged). Callers must check Paused()
    /// after a null and unwind (staging loop remainders as needed); the resume
    /// (SubmitReplacementOrder) rebuilds the base event fresh from live state,
    /// runs ApplyOrdered in the chosen order, commits, then runs the staged
    /// follow-ups. Returns null on skip (fast path) and on pause alike.
    /// tailConsumed reports whether an instead-emission already ran the tail
    /// (then the caller must NOT run it again); draw/life/token substitutions
    /// can set it.</summary>
    private GameEvent? AppendReplaced(GameEvent proposed0, out bool tailConsumed, ReplacementTail? tail = null, CopyIntent? copy = null, int postEnterCounters = 0,
        ImmutableArray<int>? excluded = null, int depth = 0, ImmutableArray<int>? batch = null)
    {
        tail ??= NoTail.Instance;
        tailConsumed = false;
        if (proposed0 is DamageDealtEvent pdd) return AppendDamage(pdd, tail, excluded, depth, out tailConsumed); // 0.3.42 (D76)
        var lookBack = LookBackFor(proposed0);
        // C1: the entering object as it would exist on the battlefield (614.12): the copied definition when a copy applies as it
        // enters, and the player it enters under (110.2a; read here, an I23 construction site).
        EntryAsk? copyAsk = null;
        EntryContext? entry = proposed0 is ObjectMovedZoneEvent pmv ? EntryFor(pmv, copy, ImmutableArray<string>.Empty, out copyAsk) : null;
        var view = BeforeBatch(batch); // J A1 (614.4, 614.12): earlier entrants of the same event are neither sources nor counted
        var cz = CommanderContextFor(proposed0, ImmutableArray<bool>.Empty, null); // CZ part B (903.9b): commander events only
        var cands = ReplacementEngine.CandidatesFor(proposed0, view, Cards, excluded, lookBack, entry, cz);
        // 616.1: the affected object's controller orders. For an object entering the battlefield with its own entry modifications
        // among the candidates, that is the player it enters under (110.2a), not its controller before the move.
        int AffectedNow() => entry != null && cands.Any(c => c.ReplacesEvent == DslVocabulary.EntryEvent)
            ? entry.EntersUnder : ReplacementOrderSupport.AffectedPlayerOf(proposed0, State, Cards);
        ReplacementResume Stage(int reqId, int affected, string desc, ImmutableArray<int> ids) => proposed0 switch
        {
            ObjectMovedZoneEvent mv => new MoveResume(reqId, affected, desc, ids, tail, null,
                excluded ?? ImmutableArray<int>.Empty, depth,
                mv.OldObjectId, mv.NewObject.Zone, mv.CauseStackId, mv.Reason,
                mv.NewObject.ControllerIndex, mv.NewObject.Tapped, mv.InsertLibraryTop, copy, postEnterCounters, batch) { Beneath = mv.LibraryBeneath },
            CardDrawnEvent dw => new DrawResume(reqId, affected, desc, ids, tail, null,
                excluded ?? ImmutableArray<int>.Empty, depth, dw.PlayerIndex),
            DamageDealtEvent dd => new DamageResume(reqId, affected, desc, ids, tail, null,
                excluded ?? ImmutableArray<int>.Empty, depth,
                dd.SourceObjectId, dd.SourceController, dd.Amount, dd.RecipientPlayerIndex, dd.RecipientObjectId,
                dd.IsCombat, dd.LifeGained, dd.Deathtouch, dd.CauseStackId),
            LifeChangedEvent lf => new LifeResume(reqId, affected, desc, ids, tail, null,
                excluded ?? ImmutableArray<int>.Empty, depth, lf.PlayerIndex, lf.NewLife),
            _ => throw new InvalidOperationException($"AppendReplaced: unsupported {proposed0.GetType().Name}"),
        };
        if (copyAsk != null)
        {
            // 0.3.38 (D71, 616.1c): "you may have this enter as a copy" is chosen first, before the 616.1 order and the other entry
            // modifications (which then come from the copied definition, 707.5/616.1f). Nothing committed; staged and asked.
            StageEntryAsk(Stage(0, copyAsk.PlayerIndex, $"707.5 for {ReplacementOrderSupport.DescribeProposed(proposed0, State, Cards)}",
                ImmutableArray<int>.Empty), copyAsk);
            return null;
        }
        if (cz == null && SteppedKind(proposed0, view))
        {
            // 0.3.44 (D79, O-26): a draw, life change or non-entry move: one application at a time (ReplacementEngine.Steps).
            int sseq = _seq++;
            var so = ReplacementEngine.Steps(proposed0 with { Seq = sseq }, ImmutableArray<DamageOrder>.Empty, view, Cards, excluded, depth, lookBack);
            if (so.OrderAsk is OrderAsk soa)
            {
                _seq = sseq; // nothing committed; the inputs staged, the order asked (I18: the resume re-runs the loop)
                AskStepOrder(Stage(0, soa.AffectedPlayer, "", soa.Ids) with { Stepped = true }, soa, proposed0);
                return null;
            }
            CommitApplications(sseq, so);
            var semission = so.Emission ?? TestEmitHook?.Invoke(proposed0);
            if (semission != null)
            {
                RunEmission(semission, tail);
                tailConsumed = true;
                if (Paused()) return null;
            }
            return so.Event;
        }
        if (cands.Count < 2)
        {
            int seq = _seq++;
            var outcome = ReplacementEngine.Apply(proposed0 with { Seq = seq }, view, Cards, excluded, depth, lookBack, entry, cz);
            if (outcome.EntryAsk is EntryAsk eask)
            {
                _seq = seq; // 0.3.38 (D71): nothing committed; the Seq is given back, the inputs staged, the choice asked
                StageEntryAsk(Stage(0, eask.PlayerIndex, $"entry choice for {ReplacementOrderSupport.DescribeProposed(proposed0, State, Cards)}",
                    cands.Select(e => e.Id).ToImmutableArray()), eask);
                return null;
            }
            if (outcome.Ask is CommanderAsk ask)
            {
                // CZ part B (903.9b, a "may": a decision, I8): nothing committed, the Seq is given back; the inputs are staged and
                // the owner is asked. The resume re-runs this pass (Order null) with the answers (I18).
                _seq = seq;
                int aff = AffectedNow();
                StageCommanderAsk(Stage(0, aff, $"903.9b for {ReplacementOrderSupport.DescribeProposed(proposed0, State, Cards)}",
                    cands.Select(e => e.Id).ToImmutableArray()), ask, proposed0);
                return null;
            }
            if (outcome.Stays) { _seq = seq; return null; } // 303.4g: nothing happened
            var s0 = State;
            if (outcome.Event != null)
            {
                CommitLogged(outcome.Event);
            }
            foreach (var a in outcome.Applied)
            {
                var aev = new ReplacementAppliedEvent(0, a.Id, seq, a.Kind, a.NewRemaining, a.Note);
                var withSeq = aev with { Seq = _seq++ };
                CommitLogged(withSeq);
                if (a.Exhausted)
                {
                    var rev = new ReplacementRetiredEvent(0, a.Id, "shield exhausted");
                    var rseq = rev with { Seq = _seq++ };
                    CommitLogged(rseq);
                }
            }
            CommitReveals(outcome);
            CommitRiotHaste(outcome); // D106
            if (outcome.Event is LifeChangedEvent lifeEv) DetectLifeChange(lifeEv, s0); // E8b (119.9)
            var emission = outcome.Emission ?? TestEmitHook?.Invoke(proposed0);
            if (emission != null)
            {
                RunEmission(emission, tail);
                tailConsumed = true;
                if (Paused()) return null; // substituted event paused; nested staging in place
            }
            if (outcome.Event == null) return null;
            return outcome.Event;
        }
        int affected = AffectedNow();
        string desc = $"Choose the order {State.Players[affected].Name} applies {cands.Count} replacements to {ReplacementOrderSupport.DescribeProposed(proposed0, State, Cards)} (616.1).";
        int reqId = NextReq();
        var ids = cands.Select(e => e.Id).ToImmutableArray();
        var resume = Stage(reqId, affected, desc, ids);
        _pendingReplacement = new PendingReplacementSlot(resume);
        Pending = new ReplacementOrderRequest(reqId, affected, 0, ids, desc) { Items = ReplacementItems(affected, ids, proposed0, cands) };
        return null;
    }

    /// <summary>0.3.44 (D79): the events the step loop handles outside damage: a draw, a life change, or a move that is not to the
    /// battlefield (an entry keeps D71's pass). The caller also requires no 903.9b context (CommanderPostPass keeps its pass).
    /// A move is stepped only while no replacement could redirect it onto the battlefield: such a redirect keeps the one-pass path,
    /// whose post-pass applies the entering object's own entry modifications (614.12; a declared limit of D79).</summary>
    private static bool SteppedKind(GameEvent ev, GameState view) => ev switch
    {
        CardDrawnEvent or LifeChangedEvent => true,
        ObjectMovedZoneEvent mv => mv.NewObject.Zone != Zone.Battlefield
            && !view.ReplacementEffects.Any(e => e.InsteadNode == "moveZone" && e.InsteadDestination == "battlefield"),
        _ => false,
    };

    /// <summary>0.3.42 (D76, O-26, walkthrough §1.5): a damage event's replacement pass, one application at a time (the step loop,
    /// ReplacementEngine.DamageSteps). It commits, or stages its inputs and asks the affected player for an order (nothing
    /// committed, the Seq given back); the resume re-runs the loop from the rebuilt base event with every order so far (I18).</summary>
    private GameEvent? AppendDamage(DamageDealtEvent dd0, ReplacementTail tail, ImmutableArray<int>? excluded, int depth, out bool tailConsumed)
    {
        tailConsumed = false;
        int seq = _seq++;
        var outcome = ReplacementEngine.DamageSteps(dd0 with { Seq = seq }, ImmutableArray<DamageOrder>.Empty, State, Cards, excluded, depth, LookBackFor(dd0), CurrentDealing);
        if (outcome.OrderAsk is OrderAsk oa)
        {
            _seq = seq;
            var resume = new DamageResume(0, oa.AffectedPlayer, "", oa.Ids, tail, null, excluded ?? ImmutableArray<int>.Empty, depth,
                dd0.SourceObjectId, dd0.SourceController, dd0.Amount, dd0.RecipientPlayerIndex, dd0.RecipientObjectId,
                dd0.IsCombat, dd0.LifeGained, dd0.Deathtouch, dd0.CauseStackId);
            AskDamageOrder(resume, oa, dd0);
            return null;
        }
        CommitApplications(seq, outcome);
        var emission = outcome.Emission ?? TestEmitHook?.Invoke(dd0);
        if (emission != null)
        {
            RunEmission(emission, tail);
            tailConsumed = true;
            if (Paused()) return null;
        }
        return outcome.Event;
    }

    /// <summary>0.3.42 (D76): stage a damage event's inputs and ask its affected player for a 616.1 order over the current set.</summary>
    private void AskDamageOrder(DamageResume resume, OrderAsk oa, GameEvent shown) => AskStepOrder(resume, oa, shown);

    /// <summary>0.3.44 (D79): stage a stepped event's inputs and ask its affected player for a 616.1 order over the current set.</summary>
    private void AskStepOrder(ReplacementResume resume, OrderAsk oa, GameEvent shown)
    {
        int reqId = NextReq();
        // 616.2: asked again for the same event: when that event belongs to an SBA pass paused on the answered request, the pass
        // is now paused on this one (the D1 trap follows it, as ContinueSbaBatch does for the batch's next member).
        if (resume.RequestId != 0 && _sbaMark != null && _sbaMarkRequest == resume.RequestId) _sbaMarkRequest = reqId;
        string desc = $"Choose the order {State.Players[oa.AffectedPlayer].Name} applies {oa.Ids.Length} replacements to {ReplacementOrderSupport.DescribeProposed(shown, State, Cards)} (616.1).";
        _pendingReplacement = new PendingReplacementSlot(resume with { RequestId = reqId, AffectedPlayer = oa.AffectedPlayer, CandidateIds = oa.Ids, Description = desc });
        Pending = new ReplacementOrderRequest(reqId, oa.AffectedPlayer, 0, oa.Ids, desc) { Items = ReplacementItems(oa.AffectedPlayer, oa.Ids, shown) };
    }

    /// <summary>Commit a pass's event (if any), then one ReplacementAppliedEvent per application (and its retirement when used up).</summary>
    private void CommitApplications(int seq, ReplacementOutcome outcome)
    {
        var s0 = State;
        if (outcome.Event != null) CommitLogged(outcome.Event);
        foreach (var a in outcome.Applied)
        {
            CommitLogged(new ReplacementAppliedEvent(_seq++, a.Id, seq, a.Kind, a.NewRemaining, a.Note, a.Dealing));
            if (a.Exhausted) CommitLogged(new ReplacementRetiredEvent(_seq++, a.Id, a.Kind == "redirectDamage" ? "redirect used" : "shield exhausted"));
        }
        if (outcome.Event is LifeChangedEvent lc) DetectLifeChange(lc, s0); // E8b (119.9)
    }

    /// <summary>0.3.42 (D76): a damage event's 616.1 resume: the step loop with every order so far (this answer added), re-run from
    /// the rebuilt base event on live state (I18). It commits, or asks again (616.2: a new candidate, or another affected player).</summary>
    private void CommitDamageResume(DamageResume staged, IList<int>? order)
    {
        if (RebuildProposed(staged) is not DamageDealtEvent main0) { ContinueRemainder(staged, null); return; }
        var orders = order == null ? staged.Orders : staged.Orders.Add(new DamageOrder(staged.AffectedPlayer, order.ToImmutableArray()));
        int seq = _seq++;
        var outcome = ReplacementEngine.DamageSteps(main0 with { Seq = seq }, orders, State, Cards, staged.ExcludedIds, staged.Depth, LookBackFor(main0), CurrentDealing);
        if (outcome.OrderAsk is OrderAsk oa)
        {
            _seq = seq;
            AskDamageOrder(staged with { Orders = orders }, oa, main0);
            return;
        }
        CommitApplications(seq, outcome);
        var main = outcome.Event as DamageDealtEvent;
        if (main != null && main.Amount > 0) QueueDealsDamageTriggers(main);
        if (outcome.Emission != null)
        {
            ContinueRemainderInner(new InsteadEmissionRemainder(outcome.Emission, staged.Tail, staged.Remainder));
            return;
        }
        ContinueRemainder(staged, main);
    }

    /// <summary>0.3.44 (D79, O-26): a stepped draw, life change or move's 616.1 resume: the step loop with every order so far (this
    /// answer added), re-run from the rebuilt base event on live state (I18). It commits, or asks again (616.2, or another affected
    /// player), then runs the same follow-ups as the one-order resume.</summary>
    private void CommitStepsResume(ReplacementResume staged, IList<int>? order)
    {
        GameEvent? main0 = RebuildProposed(staged);
        if (main0 == null)
        {
            if (staged is DrawResume dr0 && AliveCheck(dr0.DrawPlayer)) Append(new DrawAttemptedEmptyEvent(0, dr0.DrawPlayer));
            ContinueRemainder(staged, null);
            return;
        }
        var orders = order == null ? staged.Orders : staged.Orders.Add(new DamageOrder(staged.AffectedPlayer, order.ToImmutableArray()));
        var rview = BeforeBatch((staged as MoveResume)?.Batch);
        int seq = _seq++;
        var outcome = ReplacementEngine.Steps(main0 with { Seq = seq }, orders, rview, Cards, staged.ExcludedIds, staged.Depth, LookBackFor(main0));
        if (outcome.OrderAsk is OrderAsk oa)
        {
            _seq = seq;
            AskStepOrder(staged with { Orders = orders }, oa, main0);
            return;
        }
        CommitApplications(seq, outcome);
        var main = outcome.Event;
        if (staged is MoveResume mr && main is ObjectMovedZoneEvent mv)
            FinishMoveZone(mv, mr.Copy, deferEnter: mr.Batch != null);
        else if (staged is DrawResume dr && main is CardDrawnEvent dw)
            DetectDrawTriggers(dr.DrawPlayer, dw.Seq);
        if (outcome.Emission != null)
        {
            ContinueRemainderInner(new InsteadEmissionRemainder(outcome.Emission, staged.Tail, staged.Remainder));
            return;
        }
        ContinueRemainder(staged, main);
    }

    /// <summary>TEST-ONLY seam (ablation of MoveZone's loud failure): forces an instead-emission on
    /// the fast path for the given proposed event. Null in production; never set by engine code.</summary>
    internal Func<GameEvent, ReplacementEmission?>? TestEmitHook { get; set; }

    /// <summary>True while a 616.1 choice is pending (the last pausable call staged instead of committing). CZ part B: a 903.9b
    /// answer is part of the same staging (the replacement pass stopped to ask).</summary>
    private bool Paused() => Pending is ReplacementOrderRequest || Pending is CommanderZoneChoiceRequest { Rule: Rule903_9b } || Pending is EntryChoiceRequest;

    /// <summary>0.3.38 (D71): the entry context of a move (the definition it enters with, the player it enters under, the entry
    /// answers so far), built at this allowlisted construction site (I23) from the proposed or rebuilt event and live state. The
    /// 616.1c copy step runs here: when the definition has "you may have this enter as a copy of [selector]" and something on the
    /// battlefield matches, the first answer is the copy (copyAsk when it is missing); the copied definition then gives the other
    /// entry modifications (707.5, 616.1f). Ablation: apply the copy after the entries (the definition stays the printed one).</summary>
    private EntryContext EntryFor(ObjectMovedZoneEvent mv, CopyIntent? copy, ImmutableArray<string> answers, out EntryAsk? copyAsk)
    {
        copyAsk = null;
        var ctx = new EntryContext(copy?.CopiedDefId ?? mv.NewObject.DefinitionId, EffectHooks.DerivedController(mv.NewObject, State, Cards), EntryAblationBits()) { Answers = answers };
        if (copy != null || mv.NewObject.Zone != Zone.Battlefield || (ctx.TestAblation & EntryContext.AblateNoSelfEntries) != 0) return ctx;
        if (!Cards.TryGet(ctx.DefinitionId, out var def) || def == null || ReplacementEngine.CopyEntryOf(def) is not { CopyOf: { } of } ce) return ctx;
        var opts = ReplacementEngine.CopyOptions(of, mv.OldObjectId, ctx.EntersUnder, State, Cards);
        if (opts.IsEmpty) return ctx; // nothing to copy: it enters as itself, nothing asked
        if (answers.IsEmpty)
        {
            copyAsk = new EntryAsk(ctx.EntersUnder, mv.OldObjectId, ctx.DefinitionId, "copy", opts, ce.CopyOptional,
                $"You may have {def.Name} enter as a copy of a permanent on the battlefield (707.5).");
            return ctx;
        }
        ctx = ctx with { AnswerStart = 1 };
        if (!opts.Contains(answers[0]) || !State.Objects.TryGetValue(int.Parse(answers[0], System.Globalization.CultureInfo.InvariantCulture), out var target)) return ctx;
        var snap = EffectHooks.CopySnapshot(target, State, null, null);
        return (TestEntryAblation & EntryAblation.CopyAfterEntries) != 0
            ? ctx with { AnsweredCopyDefId = snap.CopiedDefId, AnsweredCopyObjectId = target.Id }
            : ctx with { DefinitionId = snap.CopiedDefId, AnsweredCopyDefId = snap.CopiedDefId, AnsweredCopyObjectId = target.Id };
    }

    /// <summary>0.3.38 (707.5): the copy an entry answer chose, as the CopyIntent FinishMoveZone applies (copiable values recomputed
    /// from the live copied permanent, 707.2; null when none was chosen).</summary>
    private CopyIntent? AnsweredCopy(EntryContext? entry)
    {
        if (entry?.AnsweredCopyObjectId is not int cid || !State.Objects.TryGetValue(cid, out var t)) return null;
        return EffectHooks.CopySnapshot(t, State, null, null);
    }

    /// <summary>0.3.38 (D71, 701.20a): log the pass's reveals, after the move and its applications.</summary>
    private void CommitReveals(ReplacementOutcome outcome)
    {
        if (outcome.Revealed == null) return;
        foreach (var r in outcome.Revealed)
        {
            var rv = new CardRevealedEvent(0, r.PlayerIndex, r.CardObjectId, r.EnteringOldObjectId);
            CommitLogged(rv with { Seq = _seq++ });
        }
    }

    /// <summary>0.3.38 (D71): stage the pass's inputs (order, answers so far) and ask the entry choice.</summary>
    private void StageEntryAsk(ReplacementResume resume, EntryAsk ask)
    {
        int rid = NextReq();
        _pendingReplacement = new PendingReplacementSlot(resume with { RequestId = rid });
        Pending = new EntryChoiceRequest(rid, ask.PlayerIndex, ask.OldObjectId, ask.DefinitionId, ask.Kind, ask.Options, ask.AllowNone, ask.Description);
    }

    /// <summary>0.3.38 (D71): an entry choice answered. The choice must be one of the options (or "none" where allowed; I15). The
    /// pass re-runs from the rebuilt base event on live state with every answer so far (I18).</summary>
    private SubmitResult SubmitEntryChoice(EntryChoiceRequest req, EntryChoiceResponse resp)
    {
        var slot = _pendingReplacement;
        if (slot == null || slot.Resume.RequestId != req.RequestId)
            return SubmitResult.Fail($"Stale entry choice {resp.RequestId}; current is {(slot == null ? "none" : slot.Resume.RequestId.ToString())}.");
        string c = resp.Choice ?? "";
        if (c == ReplacementEngine.EntryChoiceNone ? !req.AllowNone : !req.Options.Contains(c))
            return SubmitResult.Fail($"'{c}' is not one of the {req.EntryKind} options{(req.AllowNone ? " (or none)" : "")}.");
        Pending = null;
        _pendingReplacement = null;
        var staged = slot.Resume with { EntryAnswers = slot.Resume.EntryAnswers.Add(c) };
        CommitReplacementResume(staged, staged.Order);
        if (Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>0.3.38 (D71) test-only ablations. CopyAfterEntries: the copied definition does not give the entry modifications.</summary>
    [Flags] internal enum EntryAblation { None = 0, CopyAfterEntries = 1, OtherOnOldState = 2, RevealNotAsked = 4, TokenNoSelfEntries = 8 }
    internal static EntryAblation TestEntryAblation { get; set; }
    internal const string Rule903_9b = "903.9b", Rule704_6d = "704.6d";

    /// <summary>CZ part B (903.9b): the commander context for a proposed event whose subject (the moved or drawn object) is a
    /// commander card in command-zone mode; null otherwise, so every other event's pass is unchanged. Builds no event (I6).</summary>
    private CommanderContext? CommanderContextFor(GameEvent ev, ImmutableArray<bool> answers, ObjectMovedZoneEvent? drawAsMove)
    {
        if (!State.CommandZoneMode) return null;
        int subject = ev switch { ObjectMovedZoneEvent mv => mv.OldObjectId, CardDrawnEvent dw => dw.OldObjectId, _ => -1 };
        if (subject < 0 || !State.Objects.TryGetValue(subject, out var o) || o.CommanderKey == null) return null;
        int bits = ((TestCzAblation & CzAblation.NoDrawCandidate) != 0 ? CommanderContext.AblateNoDrawCandidate : 0)
                 | ((TestCzAblation & CzAblation.ReofferWithoutChange) != 0 ? CommanderContext.AblateReofferWithoutChange : 0)
                 | ((TestCzAblation & CzAblation.ReturnOnce) != 0 ? CommanderContext.AblateOnce : 0);
        return new CommanderContext(answers, drawAsMove, bits);
    }

    /// <summary>CZ part B: stage the pass's inputs (the order if one was chosen, the answers so far) and ask the owner (903.9b;
    /// the ControllerAnswers ablation asks the 616.1 orderer instead).</summary>
    private void StageCommanderAsk(ReplacementResume resume, CommanderAsk ask, GameEvent proposed)
    {
        int rid = NextReq();
        int to = (TestCzAblation & CzAblation.ControllerAnswers) != 0 ? resume.AffectedPlayer : ask.OwnerIndex;
        _pendingReplacement = new PendingReplacementSlot(resume with { RequestId = rid });
        string name = State.Objects.TryGetValue(ask.ObjectId, out var o) && Cards.TryGet(o.DefinitionId, out var d) && d != null ? d.Name : $"#{ask.ObjectId}";
        string where = proposed switch
        {
            CardDrawnEvent => "your hand (a draw)",
            ObjectMovedZoneEvent mv => mv.NewObject.Zone == Zone.Library ? "your library" : "your hand",
            _ => "your hand or library",
        };
        Pending = new CommanderZoneChoiceRequest(rid, to, ask.ObjectId, Rule903_9b,
            $"Your commander {name} would be put into {where}: put it into the command zone instead? (903.9b)");
    }

    /// <summary>Test/ValidateState accessor: the staged choice, if any.</summary>
    internal (int RequestId, int PlayerIndex, ImmutableArray<int> CandidateIds)? StagedReplacement
        => _pendingReplacement == null ? null
            : (_pendingReplacement.Resume.RequestId, _pendingReplacement.Resume.AffectedPlayer, _pendingReplacement.Resume.CandidateIds);

    /// <summary>Test/ValidateState accessor: the staged copy-target choice, if any.</summary>
    internal (int RequestId, int PlayerIndex, int TwincastStackId, int CopiedStackId)? StagedCopyChoice
        => _pendingCopyChoice == null ? null
            : (_pendingCopyChoice.RequestId, _pendingCopyChoice.PlayerIndex, _pendingCopyChoice.TwincastStackId, _pendingCopyChoice.CopiedStackId);

    private SubmitResult SubmitReplacementOrder(ReplacementOrderRequest req, ReplacementOrderResponse resp)
    {
        var slot = _pendingReplacement;
        if (slot == null || slot.Resume.RequestId != req.RequestId)
            return SubmitResult.Fail($"Stale replacement order {resp.RequestId}; current is {(slot == null ? "none" : slot.Resume.RequestId.ToString())}.");
        var want = slot.Resume.CandidateIds;
        if (resp.OrderedReplacementIds.Length != want.Length)
            return SubmitResult.Fail($"Must order all {want.Length} replacements.");
        if (resp.OrderedReplacementIds.Distinct().Count() != resp.OrderedReplacementIds.Length)
            return SubmitResult.Fail("Duplicate replacements in order.");
        var set = new HashSet<int>(want);
        foreach (var id in resp.OrderedReplacementIds)
            if (!set.Contains(id)) return SubmitResult.Fail($"Replacement {id} is not a candidate for this event.");
        Pending = null;
        _pendingReplacement = null;
        CommitReplacementResume(slot.Resume, resp.OrderedReplacementIds.ToList());
        if (Paused()) return SubmitResult.Success(); // remainder paused again (or 903.9b asks); new staging in place
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>Rebuild the base event fresh from live intent (no Seq, no
    /// outcome carried over). Null only on the defensive draw-into-empty path
    /// (unreachable while pending: state is frozen between propose and resume).</summary>
    private GameEvent? RebuildProposed(ReplacementResume staged) => RebuildProposed(staged, out _, out _);

    /// <param name="entry">C1: the rebuilt move's entry context (definition as it would enter, the player it enters under),
    /// computed here, fresh at resume (I18); null for a non-move.</param>
    /// <param name="cz">CZ part B: the commander context with the staged 903.9b answers; for a commander's draw, the library-to-
    /// command move a "yes" makes of it, built here from live state (this is the allowlisted construction site, I6/I23).</param>
    private GameEvent? RebuildProposed(ReplacementResume staged, out EntryContext? entry, out CommanderContext? cz)
    {
        GameEvent? ev = staged switch
        {
            // §B4b (800.4a/b): a subject that left the game rebuilds as nothing (the staged event is skipped): a moved object
            // gone, a move under a player who left, a drawing/life player who left, a damaged player or object gone.
            MoveResume m when m.ControllerOverride is int co && !AliveCheck(co) => null,
            DamageResume g when RecipientGone(g.RecipPlayer, g.RecipObj) => null,
            LifeResume l when !AliveCheck(l.LifePlayer) => null,
            MoveResume m when State.Objects.TryGetValue(m.OldObjectId, out var old) => new ObjectMovedZoneEvent(0, m.OldObjectId,
                Prepared.AsSpell(WithCastCounter(Auras.WithHost(new GameObject(State.NextObjectId, FrontFace(old.DefinitionId), old.OwnerIndex,
                    m.ControllerOverride ?? old.ControllerIndex, m.ToZone, m.Tapped, 0,
                    CountersAcrossMove(old), State.TurnNumber) { IsToken = old.IsToken || old.IsCopy, CommanderKey = CarryKey(old) }, // E1: a token stays a token (111.1); C0: 122.2
                    Auras.Off(Auras.Ablation.HostLostInPause) ? null : HostOfResolvingAura(old, m.ToZone)), old), old, m.ControllerOverride ?? old.ControllerIndex), // D119; D98: re-read from the stack (I18)
                old.Zone, m.CauseStack, m.Reason, LkiOf(old), m.ToTop) { LibraryBeneath = m.Beneath },
            DrawResume d when State.Players[d.DrawPlayer].IsAlive && !State.Players[d.DrawPlayer].Library.IsEmpty
                => new CardDrawnEvent(0, d.DrawPlayer, State.Players[d.DrawPlayer].Library[0], State.NextObjectId),
            DamageResume g => WithGoneColors(new DamageDealtEvent(0, g.SourceId, g.SourceController, g.Amount,
                g.RecipPlayer, g.RecipObj, g.IsCombat, g.LifeGained, g.Deathtouch, g.CauseStack, CommanderDamageKey(g.SourceId, g.IsCombat))), // CZ: from the live source (I18)
            LifeResume l => new LifeChangedEvent(0, l.LifePlayer, l.LifeNewLife),
            _ => null,
        };
        entry = ev is ObjectMovedZoneEvent emv && staged is MoveResume mr ? EntryFor(emv, mr.Copy, staged.EntryAnswers, out _) : null;
        ObjectMovedZoneEvent? drawAsMove = null;
        if (ev is CardDrawnEvent cdw && State.CommandZoneMode && State.Objects.TryGetValue(cdw.OldObjectId, out var dold) && dold.CommanderKey != null)
            drawAsMove = new ObjectMovedZoneEvent(0, cdw.OldObjectId,
                new GameObject(cdw.NewObjectId, FrontFace(dold.DefinitionId), dold.OwnerIndex, dold.OwnerIndex, Zone.Command, false, 0,
                    CountersAcrossMove(dold), State.TurnNumber) { IsToken = dold.IsToken || dold.IsCopy, CommanderKey = CarryKey(dold) },
                Zone.Library, null, "903.9b: a drawn commander to the command zone", LkiOf(dold));
        cz = ev == null ? null : CommanderContextFor(ev, staged.CommanderAnswers, drawAsMove);
        return ev;
    }

    /// <summary>616.1 resume: reserve the main Seq FRESH (propose consumed
    /// none), run the single pass in the chosen order against live state,
    /// commit main first (lowest Seq, as in the fast path), then run every
    /// follow-up off the committed event + live post-commit state.</summary>
    /// <param name="order">The chosen 616.1 order; null for a pass staged from the 0/1-candidate path (CZ part B, 903.9b).</param>
    private void CommitReplacementResume(ReplacementResume staged, IList<int>? order)
    {
        if (staged is DamageResume dres) { CommitDamageResume(dres, order); return; } // 0.3.42 (D76)
        if (staged.Stepped) { CommitStepsResume(staged, order); return; } // 0.3.44 (D79)
        GameEvent? main0 = RebuildProposed(staged, out var entry, out var cz);
        if (main0 == null)
        {
            // Defensive draw-into-empty fallback (a live drawer only); otherwise the subject left the game (§B4b): skipped.
            if (staged is DrawResume dr && AliveCheck(dr.DrawPlayer)) Append(new DrawAttemptedEmptyEvent(0, dr.DrawPlayer));
            ContinueRemainder(staged, null);
            return;
        }
        var rview = BeforeBatch((staged as MoveResume)?.Batch); // J A1: the same view as at propose, rebuilt from live state
        if (order == null && entry != null && main0 is ObjectMovedZoneEvent && !staged.EntryAnswers.IsEmpty)
        {
            // 0.3.38 (D71, 616.1c then 616.1f): an answer (a copy) can change which entry modifications exist; with two or more now
            // the affected object's controller orders them (616.1), the answers so far kept.
            var rc = ReplacementEngine.CandidatesFor(main0, rview, Cards, staged.ExcludedIds, LookBackFor(main0), entry, cz);
            if (rc.Count >= 2)
            {
                int rreq = NextReq();
                var rids = rc.Select(e => e.Id).ToImmutableArray();
                string rdesc = $"Choose the order {State.Players[entry.EntersUnder].Name} applies {rc.Count} replacements to {ReplacementOrderSupport.DescribeProposed(main0, State, Cards)} (616.1).";
                _pendingReplacement = new PendingReplacementSlot(staged with { RequestId = rreq, AffectedPlayer = entry.EntersUnder, CandidateIds = rids, Description = rdesc });
                Pending = new ReplacementOrderRequest(rreq, entry.EntersUnder, 0, rids, rdesc) { Items = ReplacementItems(entry.EntersUnder, rids, main0, rc) };
                return;
            }
        }
        int seq = _seq++;
        var outcome = order == null
            ? ReplacementEngine.Apply(main0 with { Seq = seq }, rview, Cards, staged.ExcludedIds, staged.Depth, LookBackFor(main0), entry, cz)
            : ReplacementEngine.ApplyOrdered(main0 with { Seq = seq }, order, rview, Cards, staged.ExcludedIds, staged.Depth, LookBackFor(main0), entry, cz);
        if (outcome.Ask is CommanderAsk ask)
        {
            // CZ part B (903.9b): the pass reached 903.9b with no answer left: nothing committed, ask (again) with the inputs.
            _seq = seq;
            StageCommanderAsk(staged with { Order = order?.ToImmutableArray() }, ask, main0);
            return;
        }
        if (outcome.EntryAsk is EntryAsk eask)
        {
            _seq = seq; // 0.3.38 (D71): the pass needs the next entry choice: nothing committed, ask with the inputs
            StageEntryAsk(staged with { Order = order?.ToImmutableArray() }, eask);
            return;
        }
        if (outcome.Stays) { _seq = seq; ContinueRemainder(staged, null); return; } // 303.4g: nothing happened; the rest goes on
        GameEvent? main = null;
        var s0 = State;
        if (outcome.Event != null)
        {
            CommitLogged(outcome.Event);
            main = outcome.Event;
        }
        foreach (var a in outcome.Applied)
        {
            var aev = new ReplacementAppliedEvent(0, a.Id, seq, a.Kind, a.NewRemaining, a.Note);
            var withSeq = aev with { Seq = _seq++ };
            CommitLogged(withSeq);
            if (a.Exhausted)
            {
                var rev = new ReplacementRetiredEvent(0, a.Id, "shield exhausted");
                var rseq = rev with { Seq = _seq++ };
                CommitLogged(rseq);
            }
        }
        CommitReveals(outcome);
        CommitRiotHaste(outcome); // D106
        if (staged is MoveResume mr && main is ObjectMovedZoneEvent mv)
            FinishMoveZone(mv, mr.Copy ?? AnsweredCopy(entry), deferEnter: mr.Batch != null);
        else if (staged is DrawResume dr && main is CardDrawnEvent dw)
            DetectDrawTriggers(dr.DrawPlayer, dw.Seq);
        else if (staged is DrawResume && main is ObjectMovedZoneEvent dmv)
            FinishMoveZone(dmv, null); // CZ part B (903.9b, D56): a drawn commander put into the command zone: a replaced draw, a move
        else if (staged is DamageResume dgr && main is DamageDealtEvent dev && dev.Amount > 0)
            QueueDealsDamageTriggers(dev);
        else if (main is LifeChangedEvent lifeEv) DetectLifeChange(lifeEv, s0); // E8b (119.9)
        if (outcome.Emission != null)
        {
            // Instead-production: emit the substituted events first (each fully
            // pausable with the chain exclusion), then run the staged tail/remainder.
            ContinueRemainderInner(new InsteadEmissionRemainder(outcome.Emission, staged.Tail, staged.Remainder));
            if (Paused()) return;
            return;
        }
        ContinueRemainder(staged, main);
    }

    /// <summary>Fail-hard cap on instead-emission nesting (CR 614.5 exclusion
    /// terminates every legal chain within entries+1; this guard only fires
    /// on an engine bug — and then it must throw loudly, never truncate).</summary>
    private const int MaxInsteadDepth = 32;

    /// <summary>Run an instead-emission post-pass through the normal pausable
    /// paths (never inline in the Apply pass: nested pausing would clobber
    /// the outer staging). The caller's tail runs at emission end on success;
    /// on pause the nested staging carries it via the loop remainder.
    /// Token emissions are the sink: TokenCreatedEvent is not a routed kind,
    /// so CreateTokens never re-enters replacement (no exclusion threading,
    /// no pause); the sink invariant is that no future slice routes token
    /// creation without re-proving termination.</summary>
    private void RunEmission(ReplacementEmission em, ReplacementTail tail)
    {
        if (em.Depth > MaxInsteadDepth)
            throw new InvalidOperationException($"instead-emission depth {em.Depth} exceeded (replacement cycle?)");
        if (em.Kind == "draw") DrawN(em.PlayerIndex, em.Amount, tail, em.ExcludedIds, em.Depth);
        else if (em.Kind == "gainLife")
        {
            var p = State.Players[em.PlayerIndex];
            if (p.IsAlive) GainLifeNPausable(em.PlayerIndex, Numbers.Add(p.Life, em.Amount), tail, em.ExcludedIds, em.Depth);
            else if (!RunTail(tail, null)) return;
        }
        else if (em.Kind == "createToken")
        {
            if (em.TokenDefId == null)
                throw new InvalidOperationException("instead-emission createToken cites no token definition");
            CreateTokens(em.TokenDefId, em.PlayerIndex, em.Amount, null, "replacement creates tokens");
            if (!RunTail(tail, null)) return;
        }
        else throw new InvalidOperationException($"bad emission kind {em.Kind}");
    }

    /// <summary>Run the staged remainder (loop continuation), else the staged
    /// tail (call-site completion). Clone's post-entry counters ride on the
    /// move resume and land after the tail's SpellResolved (same order as today).</summary>
    private void ContinueRemainder(ReplacementResume staged, GameEvent? main)
    {
        if (staged.Remainder is ReplacementRemainder rem)
        {
            ContinueRemainderInner(rem, main);
            if (Paused()) return;
        }
        else if (!RunTail(staged.Tail, main)) return;
        if (staged is MoveResume mr && mr.PostEnterCounters > 0
            && main is ObjectMovedZoneEvent mv && mv.NewObject.Zone == Zone.Battlefield)
            Append(new CounterChangedEvent(0, mv.NewObject.Id, mr.PostEnterCounters));
    }

    private void ContinueRemainderInner(ReplacementRemainder rem, GameEvent? main = null)
    {
        switch (rem)
        {
            case MoveListRemainder mlr:
                // J A1: the resumed move joins the batch if it entered the battlefield (its committed event decides, I18).
                ContinueMoves(mlr.RemainingMoves, mlr.Tail, mlr.Batch is { } b && main is ObjectMovedZoneEvent pmv && pmv.NewObject.Zone == Zone.Battlefield
                    ? b.Add(pmv.NewObject.Id) : mlr.Batch);
                break;
            case DrawListRemainder dlr:
                ContinueDraws(dlr.DrawPlayer, dlr.DrawsLeft, dlr.Tail, dlr.ExcludedIds, dlr.Depth);
                break;
            case MassDestroyRemainder mdr:
                ContinueMassDestroy(mdr.StackId, mdr.SpellObjectId);
                break;
            case SbaBatchRemainder sbr:
                ContinueSbaBatch(sbr.RemainingMoves, sbr.Losers);
                break;
            case DamageSetRemainder dsr:
                ContinueDamageSet(dsr);
                break;
            case LifeSetRemainder lsr:
                ContinueLifeSet(lsr);
                break;
            case CombatRemainder cr:
                ContinueCombat(cr);
                break;
            case ActivationRemainder ar:
                RunActivationSteps(ar.StackId, ar.Steps, ar.Tail, resume: true);
                break;
            case BothRemainders both:
                ContinueRemainderInner(both.First, main);
                if (Paused()) _pendingReplacement!.SetRemainder(both.Then); // asked again inside the first: the second still waits
                else ContinueRemainderInner(both.Then);
                break;
            case TailRemainder tr:
                RunTail(tr.Tail, main);
                break;
            case InsteadEmissionRemainder ier when Off(InsteadChainAblation.TailLost):
                RunEmission(ier.Emission, NoTail.Instance);
                if (Paused()) return;
                if (ier.After is ReplacementRemainder after) ContinueRemainderInner(after); else RunTail(ier.Tail, null);
                break;
            case InsteadEmissionRemainder ier:
                // D125: the rest goes along as the emission's tail (as on the fast path), so it runs once, after the last question.
                RunEmission(ier.Emission, ier.After is { } rest ? new RemainderTail(rest) : ier.Tail);
                break;
            default: throw new InvalidOperationException($"bad remainder {rem.GetType().Name}");
        }
    }

    /// <summary>Run one staged tail. Returns false when the tail itself paused
    /// (nested staging in place); callers must unwind without further commits.</summary>
    private bool StackHas(int stackId) => State.Stack.Any(it => it.StackId == stackId);
    private bool RecipientGone(int? player, int? obj) => player is int p ? !AliveCheck(p) : obj is int o && !State.Objects.ContainsKey(o);

    private bool RunTail(ReplacementTail tail, GameEvent? main)
    {
        if (!tail.AppliesTo(main)) return true;
        switch (tail)
        {
            case NoTail: return true;
            case RemainderTail rt: ContinueRemainderInner(rt.After); return !Paused();
            case PlayLandTail pl:
                if (main is ObjectMovedZoneEvent mv && mv.NewObject.Zone == Zone.Battlefield && AliveCheck(pl.PlayerIndex) && !(mv.FromZone == Zone.Exile && Pfe(PlayFromExileAblation.FreeLand)))
                    Append(new LandPlayedEvent(0, pl.PlayerIndex, State.Players[pl.PlayerIndex].LandsPlayedThisTurn + 1));
                if (pl.Then is { } during) return RunTail(AfterFreeCast(during, main is ObjectMovedZoneEvent { NewObject.Zone: Zone.Battlefield }), null); // D110
                Append(new PriorityResetEvent(0, AliveOrNext(pl.PlayerIndex))); // §B4b: never to a player who left
                return true;
            case HideTail ht: return RunHide(ht); // D110
            case PlayExiledTail pet: return AskFreeCast(new PendingEffectChoice(pet.Run, pet.Effect, pet, pet.Run.Controller)); // D110 (607.3)
            case CastTail { Then: { } unmade } nct when !nct.Landed(main): // D100: a replacement kept the card off the stack: no cast, and the list goes on
                return RunTail(AfterFreeCast(unmade, false), null);
            case CastTail ct:
                _paying = false; // 401.5
                var castEv = Append(new SpellCastEvent(0, ct.StackId, ct.Controller, ct.DefinitionId, ct.StackObjectId, ct.Targets, ct.AsAdventure, ct.FromCommandZone, ct.ManaRiders) { Choices = (TestXAblation & XAblation.LostInCast) != 0 && ct.Choices is { X: not null } lx ? lx with { X = 0 } : ct.Choices });
                UnprepareCast(ct.StackObjectId); // D119 (601.2i)
                QueueSpentRiders(ct, castEv.Seq); // D97 (603.7a)
                if (ct.Then is { } made && !Cfa(CastFreeAblation.PriorityAfter)) return RunTail(AfterFreeCast(made, true), null); // D100 (608.2g, 117.3c): nobody gets priority here
                Append(new PriorityResetEvent(0, ct.Controller));
                return true;
            case CounteredTail ct: // D132
                if (StackHas(ct.StackId)) Append(new SpellResolvedEvent(0, ct.StackId, SpellOutcome.Counter, null, null));
                return RunTail(ct.Then, null);
            case ResolveSpellTail rs when rs.SpellObjectIdToMove.HasValue && !State.Objects.ContainsKey(rs.SpellObjectIdToMove.Value):
                return RunTail(rs with { SpellObjectIdToMove = null, MoveCauseStack = null }, main); // §B4b: the card left the game (800.4a)
            case ResolveSpellTail rs when rs.SpellObjectIdToMove.HasValue:
                MoveSpellToGraveyardOrCeasePausable(rs.SpellObjectIdToMove.Value,
                    rs.MoveCauseStack ?? 0, rs.MoveReason, rs with { SpellObjectIdToMove = null, MoveCauseStack = null });
                return !Paused();
            case ResolveSpellTail rs:
                if (!StackHas(rs.StackId) && rs.Outcome == SpellOutcome.Counter && rs.TargetStackId is int cid && StackHas(cid))
                { Append(new SpellResolvedEvent(0, cid, SpellOutcome.Counter, null, null)); return true; } // its countered spell's card has moved: that spell leaves the stack
                if (!StackHas(rs.StackId)) { Append(new PriorityResetEvent(0, ActiveOrNext())); return true; } // §B4b, 117.3b
                // 0.3.38 (§3.1, 106.6, 400.7a; Carnelian Orb 2022-06-10): mana riders recorded at payment reach the permanent the
                // spell became, as an until-end-of-turn layer-6 effect (one per keyword, in the recorded order).
                if (rs.Outcome == SpellOutcome.EnterBattlefield && main is ObjectMovedZoneEvent rmv && rmv.NewObject.Zone == Zone.Battlefield
                    && State.Stack.FirstOrDefault(it => it.StackId == rs.StackId) is { ManaRiders: { IsDefaultOrEmpty: false } riders })
                    foreach (var kw in riders)
                    {
                        int seq = _seq;
                        Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, rmv.NewObject.Id, rmv.NewObject.DefinitionId, "grantKeyword",
                            0, 0, "self", "untilEndOfTurn", null, false, seq, Keyword: kw,
                            Origin: "resolution", AffectedIds: ImmutableArray.Create(rmv.NewObject.Id), CreatedTurn: State.TurnNumber)));
                    }
                Append(new SpellResolvedEvent(0, rs.StackId, rs.Outcome, rs.TargetObjectId, rs.TargetStackId));
                return true;
            case SneakInTail si: // D114 (508.4): before anything that waits for the resolution
                if (main is ObjectMovedZoneEvent smv && smv.OldObjectId == si.SpellObjectId && smv.NewObject.Zone == Zone.Battlefield) JoinAttack(smv.NewObject.Id, si.Attacks);
                return RunTail(si.Inner, main);
            case AdventureExileTail ax:
                if (main is ObjectMovedZoneEvent amv && amv.OldObjectId == ax.SpellObjectId && amv.NewObject.Zone == Zone.Exile && AliveCheck(ax.Controller)
                    && (EffectHooks.TestFAblation & EffectHooks.FAblation.NoPermission) == 0)
                    Append(new PlayPermissionGrantedEvent(0, amv.NewObject.Id, ax.Controller, "716.3d"));
                return RunTail(ax.Inner, main);
            case ResolveTriggerTail rt:
                if (!StackHas(rt.StackId)) { Append(new PriorityResetEvent(0, ActiveOrNext())); return true; } // §B4b: its item ceased (800.4a)
                Append(new SpellResolvedEvent(0, rt.StackId, rt.Outcome, null, null));
                return true;
            case DrawPhaseTail dp:
                Append(new PriorityResetEvent(0, AliveOrNext(dp.Holder)));
                return true;
            case ActivationTail at:
                Append(new PriorityResetEvent(0, AliveOrNext(at.Controller))); // 117.3c: the activator receives priority afterward
                return true;
            case StagedSourcesTail sst:
                return RunStagedSourcesTail(sst); // 0.3.40 (D75)
            case CastPayTail cpt:
                return RunCastPay(cpt); // 0.3.40 (D75)
            case AttackPayTail atp:
                return RunAttackPay(atp); // 0.3.42 (D77)
            case ActivationPayTail apt:
                return RunActivationPay(apt); // 0.3.40 (D75)
            case ResolutionPayTail rpt:
                return RunResolutionPay(rpt); // E8b (118.12)
            case LookRestTail lrt:
                return RunLookRest(lrt); // E8b
            case SearchFinishTail sft:
                return RunSearchFinish(sft); // I
            case ShuffleTail sht:
                return RunShuffleTail(sht); // D101 (701.23i)
            case ExileTopTail ett:
                return RunExileTopTail(ett); // D99
            case CloseGroupTail cgt:
                return RunCloseGroup(cgt); // 0.3.50 (review F2): a blink's simultaneous exile
            case SpellPartsTail spt:
                return RunSpellParts(spt); // 608.2c: the next chosen mode
            case AbilityEffectsTail aet:
                return RunAbilityEffects(aet.Run, aet.Next, aet.Final); // 0.3.2: the next effect of an ability's list
            case DamagePlayersTail dpt:
                if (dpt.Players.IsEmpty) return RunTail(dpt.Next, null);
                if (!AliveCheck(dpt.Players[0])) return RunTail(dpt with { Players = dpt.Players.RemoveAt(0) }, null); // §B4a: not dealt to a player who left
                return DealAbilityDamage(dpt.SourceId, dpt.Controller, dpt.Amount, dpt.Players[0], null, dpt.Cause, dpt.Lki,
                    dpt.Players.Length == 1 ? dpt.Next : dpt with { Players = dpt.Players.RemoveAt(0) });
            case ExileMarkedTail em:
                return RunExileMarked(em, main); // 0.3.42 (§9; 702.116a)
            default: throw new InvalidOperationException($"bad tail {tail.GetType().Name}");
        }
    }

    /// <summary>Direct MoveZone follow-ups, shared by the fast path and the
    /// resume path: everything reads the COMMITTED event + live post-commit state.</summary>
    /// <param name="deferEnter">J A2: a member of a simultaneous list; its own enters triggers are queued after the list.</param>
    private void FinishMoveZone(ObjectMovedZoneEvent ev, CopyIntent? copy, bool deferEnter = false)
    {
        if (ev.FromZone == Zone.Battlefield && State.Combat != null && IsCombatant(ev.OldObjectId))
            Append(new RemovedFromCombatEvent(0, ev.OldObjectId, ev.Reason));
        if (copy != null && ev.NewObject.Zone == Zone.Battlefield)
            Append(new CopiedEvent(0, copy.Entry(State.NextCopyId, ev.NewObject.Id, ev.Seq)));
        CheckStory(); // E8a (702.195c): before this move's own triggers
        DetectZoneTriggers(ev, deferEnter && (TestJAblation & JAblation.PerMoveEntryTriggers) == 0 ? EnterMode.SkipEnter : EnterMode.All);
        if (ev.FromZone == Zone.Battlefield)
        {
            // INT-3 (D1 Part C): a batch member's effects existed immediately before the batch, so they keep applying to the
            // later members; its retirements are logged at the batch end (EndSbaBatch), in departure order.
            if (_sbaBatch != null && _sbaBatch.Members.Contains(ev.OldObjectId)) _sbaBatch.Departed.Add((ev.OldObjectId, ev.Reason));
            else
            {
                RetireSourceEffects(ev.OldObjectId, $"source left the battlefield ({ev.Reason})");
                RetireCopyOf(ev.OldObjectId, $"copy left the battlefield ({ev.Reason})");
            }
        }
        if (ev.NewObject.Zone == Zone.Battlefield)
        {
            DetectStaticEntry(ev.NewObject, ev.Seq);
            DetectReplacementEntry(ev.NewObject, ev.Seq);
        }
        // 0.3.36 (113.6b, §6): a graveyard static ends when its card leaves the graveyard and starts when one is put there.
        if (ev.FromZone == Zone.Graveyard) RetireSourceEffects(ev.OldObjectId, $"source left the graveyard ({ev.Reason})");
        if (ev.NewObject.Zone == Zone.Graveyard) DetectStaticEntry(ev.NewObject, ev.Seq, "graveyard");
        WatchMove(ev); // E1: watchers (member of the open group, or a group of one)
    }

    /// <summary>Draw loop body: each draw is its own pausable event; the caller
    /// tail runs once at the end (success) or rides the remainder (pause).</summary>
    private void ContinueDraws(int playerIndex, int n, ReplacementTail tail,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        for (int i = 0; i < n; i++)
        {
            var p = State.Players[playerIndex];
            if (!p.IsAlive) break;
            if (p.Library.IsEmpty) { Append(new DrawAttemptedEmptyEvent(0, playerIndex)); break; }
            int oldId = p.Library[0];
            int nid = State.NextObjectId;
            var dev = (CardDrawnEvent?)AppendReplaced(new CardDrawnEvent(0, playerIndex, oldId, nid),
                out _, null, null, 0, excluded, depth);
            if (dev == null)
            {
                if (Paused())
                {
                    _pendingReplacement!.SetRemainder(Off(InsteadChainAblation.ExclusionsLost) ? new DrawListRemainder(playerIndex, n - i - 1, tail) : new DrawListRemainder(playerIndex, n - i - 1, tail, excluded, depth));
                    return;
                }
                continue; // fast-path skip: this draw vanished, keep drawing
            }
            DetectDrawTriggers(playerIndex, dev.Seq);
        }
        RunTail(tail, null);
    }

    /// <summary>TEST-ONLY ablations (InsteadChainTests, D125): each brings back one of the three faults of a second 616.1 question. Never set by engine code.</summary>
    [Flags] internal enum InsteadChainAblation { None = 0, TailLost = 1, ExclusionsLost = 2, InnerRestLost = 4 }
    internal static InsteadChainAblation TestInsteadChainAblation { get; set; }
    internal static bool Off(InsteadChainAblation a) => (TestInsteadChainAblation & a) != 0;

    /// <summary>Run a list of moves, then the tail. J (ruling a47c668, walkthrough 2026-11-27 §A3a): with a non-null
    /// <paramref name="batch"/> the list is one simultaneous event. Each move's replacements are evaluated on
    /// <see cref="BeforeBatch"/> (the earlier entrants are neither sources nor counted, 614.4/614.12/INT-6), and the entrants'
    /// own enters triggers are queued only after the last move, so an intervening "if" sees all of them (603.6a, 603.4).</summary>
    private void ContinueMoves(ImmutableArray<MoveIntent> moves, ReplacementTail tail, ImmutableArray<int>? batch = null)
    {
        for (int i = 0; i < moves.Length; i++)
        {
            var m = moves[i];
            if (!State.Objects.ContainsKey(m.OldObjectId) || (m.ControllerOverride is int mco && !AliveCheck(mco))) continue; // §B4a MoveZoneTo: gone, or under a player who left (800.4b)
            if (batch is { IsEmpty: false } && State.Objects.TryGetValue(m.OldObjectId, out var mo) && mo.Zone == Zone.Battlefield)
                throw new InvalidOperationException("J A1: a simultaneous event that also removes a permanent needs a real before-state (ruling a47c668)");
            var ev = MoveZone(m.OldObjectId, m.ToZone, m.CauseStack, m.Reason, m.ControllerOverride, m.Tapped, m.ToTop,
                m.Copy, batch: batch);
            if (Paused())
            {
                _pendingReplacement!.SetRemainder(new MoveListRemainder(moves.Skip(i + 1).ToImmutableArray(), tail, batch));
                return;
            }
            if (batch is { } b && ev != null && ev.NewObject.Zone == Zone.Battlefield) batch = b.Add(ev.NewObject.Id);
        }
        if (batch is { IsEmpty: false } entrants && (TestJAblation & JAblation.PerMoveEntryTriggers) == 0) QueueBatchEntryTriggers(entrants);
        RunTail(tail, null);
    }

    /// <summary>J A2 (603.6a): after the batch's last move, each entrant's own enters triggers, in move order, read from its
    /// committed move event (so each cites its own Seq).</summary>
    private void QueueBatchEntryTriggers(ImmutableArray<int> entrants)
    {
        foreach (int id in entrants)
        {
            if (!State.Objects.TryGetValue(id, out var eo) || eo.Zone != Zone.Battlefield) continue; // left the game with its owner
            ObjectMovedZoneEvent? mv = null;
            for (int k = _log.Count - 1; k >= SandboxLogFloor && mv == null; k--) // D67: a sandbox reads its own suffix only
                if (_log[k] is ObjectMovedZoneEvent e && e.NewObject.Id == id) mv = e;
            if (mv == null) throw new InvalidOperationException($"J A2: no move event for batch entrant {id}");
            DetectZoneTriggers(mv, EnterMode.EnterOnly);
        }
    }

    /// <summary>TEST-ONLY ablations for slice J Part A (each shown failing in JTests). Never set by engine code (I1 IL scan).</summary>
    [Flags] internal enum JAblation { None = 0, NoBatchExclusion = 1, PerMoveEntryTriggers = 2 }
    internal static JAblation TestJAblation { get; set; }

    /// <summary>J A1 (ruling a47c668; Q1: an event that only adds objects): the live state without the batch's members, as
    /// objects or as sources of continuous, replacement and copy entries. For such an event this is the state before it for
    /// every battlefield reader. Computed fresh from live state (I18); never committed or stored.</summary>
    private GameState BeforeBatch(ImmutableArray<int>? batch)
    {
        if (batch is not { IsEmpty: false } b || Auras.Off(Auras.Ablation.LiveHosts) || (TestJAblation & JAblation.NoBatchExclusion) != 0) return State;
        var set = b.ToHashSet();
        return State with
        {
            Battlefield = State.Battlefield.RemoveAll(set.Contains),
            Objects = State.Objects.RemoveRange(b),
            ContinuousEffects = State.ContinuousEffects.RemoveAll(e => set.Contains(e.SourceObjectId)),
            ReplacementEffects = State.ReplacementEffects.RemoveAll(e => set.Contains(e.SourceObjectId)),
            CopyEffects = State.CopyEffects.RemoveAll(e => set.Contains(e.ObjectId)),
        };
    }

    private void ContinueMassDestroy(int stackId, int spellObjectId)
    {
        var victims = State.Battlefield.ToArray();
        var isSource = new HashSet<int>(State.ReplacementEffects.Select(e => e.SourceObjectId));
        var ordered = victims.OrderBy(id => isSource.Contains(id) ? 1 : 0).ToArray();
        foreach (int id in ordered)
        {
            if (!State.Objects.TryGetValue(id, out var vo)) continue;
            CardDefinition vd;
            try { vd = Cards.Get(vo.DefinitionId); } catch { continue; }
            if (!IsCreature(vo)) continue;
            if (HasKeyword(vo, Keywords.Indestructible)) continue;
            MoveZone(id, Zone.Graveyard, stackId, "destroyed");
            if (Paused())
            {
                _pendingReplacement!.SetRemainder(new MassDestroyRemainder(stackId, spellObjectId));
                return;
            }
        }
        FinishMassDestroyTail(stackId, spellObjectId);
    }

    /// <summary>Wrath tail: own spell to graveyard (or cease) + MassDestroy marker. Returns false on pause.</summary>
    private bool FinishMassDestroyTail(int stackId, int spellObjectId)
    {
        CloseGroup("destroyAll");
        var tail = new ResolveSpellTail(null, null, "", stackId, SpellOutcome.MassDestroy, null, null);
        MoveSpellToGraveyardOrCeasePausable(spellObjectId, stackId, "spell resolved", tail);
        return !Paused();
    }

    private void ContinueDamageSet(DamageSetRemainder dsr)
    {
        var rest = dsr.RemainingPlayers;
        for (int i = 0; i < rest.Length; i++)
        {
            if (!DealEffectDamagePausable(dsr.SourceId, dsr.SourceController, dsr.Amount, rest[i], null, dsr.CauseStack))
            {
                _pendingReplacement!.SetRemainder(dsr with { RemainingPlayers = rest.Skip(i + 1).ToImmutableArray() });
                return;
            }
        }
        // G1: then the remaining objects of a creature set (Easy Pickings), each still on the battlefield.
        var objs = dsr.RemainingObjects ?? ImmutableArray<int>.Empty;
        for (int i = 0; i < objs.Length; i++)
        {
            if (!State.Objects.TryGetValue(objs[i], out var o) || o.Zone != Zone.Battlefield) continue;
            if (!DealEffectDamagePausable(dsr.SourceId, dsr.SourceController, dsr.Amount, null, objs[i], dsr.CauseStack))
            {
                _pendingReplacement!.SetRemainder(dsr with { RemainingPlayers = ImmutableArray<int>.Empty, RemainingObjects = objs.Skip(i + 1).ToImmutableArray() });
                return;
            }
        }
        CloseDamageGroup();
        RunTail(dsr.Tail, null);
    }

    /// <summary>0.3.38 (v0.27, walkthrough 2026-12-12-batch3 §5, rule 10; ruling 41a321a Q6): "damage to each [selector]" in any ability
    /// kind. The set is the permanents matching as the effect resolves, read through the full characteristics view (608.2h, I21); it is
    /// not targeting. Each is dealt the amount once, all as one simultaneous damage event (INT-5's group; 120.3, SBAs afterwards). The
    /// alias eachCreatureOpponentsControl resolves here (Easy Pickings). False when it paused: the rest resumes from
    /// DamageSetRemainder.RemainingObjects, each still on the battlefield. A gone source deals it without its last-known keywords
    /// (declared gap, as the Easy Pickings path always did).</summary>
    private bool DamageEachPermanent(int src, int ctl, int amount, string selectorJson, int? cause, ReplacementTail tail, ImmutableArray<int>? found = null)
    {
        var sel = EffectHooks.ParseSelectorCached(selectorJson);
        int? host = State.Objects.TryGetValue(src, out var so) && so.Zone == Zone.Battlefield ? EffectHooks.HostOf(so, State)?.Id : null;
        var ctx = new SelectorContext(src, ctl, host);
        var victims = found ?? State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var vo)
            && Selectors.Matches(sel, Amounts.FullCandidate(vo, State, Cards), ctx)).ToImmutableArray();
        OpenDamageGroup();
        for (int i = 0; i < victims.Length; i++)
        {
            if (!State.Objects.TryGetValue(victims[i], out var vo2) || vo2.Zone != Zone.Battlefield) continue;
            if (!DealEffectDamagePausable(src, ctl, amount, null, victims[i], cause))
            {
                _pendingReplacement!.SetRemainder(new DamageSetRemainder(src, ctl, amount, cause, ImmutableArray<int>.Empty, tail, victims.Skip(i + 1).ToImmutableArray()));
                return false;
            }
        }
        CloseDamageGroup();
        return RunTail(tail, null);
    }

    /// <summary>TEST-ONLY ablation (0.3.38, §5): the random pick is drawn from a stream that is not the game's (and the game's stream does
    /// not move), so the pick no longer follows from the seed (I8).</summary>
    // (ablation: GameEngine.B3AttackAblation.RandomFreshStream)

    /// <summary>0.3.38 (v0.27, §5; Metzali 2018-01-19 rulings): one permanent chosen at random among a selector's matches as the effect
    /// resolves: not targeting (hexproof does not stop it); drawn from the game's seeded stream and logged with the stream's new state
    /// (RandomChosenEvent, I8, the DiceRolledEvent pattern); the caller applies the effect in the same resolution, so nobody acts
    /// between. Null when nothing matches.</summary>
    private int? ChooseAtRandom(int src, int ctl, string selectorJson)
    {
        var sel = EffectHooks.ParseSelectorCached(selectorJson);
        int? host = State.Objects.TryGetValue(src, out var so) && so.Zone == Zone.Battlefield ? EffectHooks.HostOf(so, State)?.Id : null;
        var ctx = new SelectorContext(src, ctl, host);
        var among = State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o)
            && Selectors.Matches(sel, Amounts.FullCandidate(o, State, Cards), ctx)).ToImmutableArray();
        if (among.IsEmpty) return null;
        bool fresh = (TestB3AttackAblation & B3AttackAblation.RandomFreshStream) != 0; // ablation: a fresh stream, the game's not moved
        var stream = fresh ? new RngState(0x9E3779B97F4A7C15UL) : State.Rng;
        var (v, next) = stream.NextInt(among.Length);
        Append(new RandomChosenEvent(0, among, among[v], fresh ? State.Rng.S : next.S));
        return among[v];
    }

    private void ContinueLifeSet(LifeSetRemainder lsr)
    {
        var rest = lsr.RemainingPlayers;
        for (int i = 0; i < rest.Length; i++)
        {
            if (!LoseLifeNPausable(rest[i], lsr.Amount))
            {
                _pendingReplacement!.SetRemainder(lsr with { RemainingPlayers = rest.Skip(i + 1).ToImmutableArray() });
                return;
            }
        }
        RunTail(lsr.Tail, null);
    }

    /// <summary>Combat-damage emission with coordinates. Returns false when a
    /// pause was staged (remainder carries the continuation position past the
    /// paused emission); the caller must unwind immediately.</summary>
    private bool EmitDamagePausable(int sourceId, int sourceController, int amount,
        int? recipPlayer, int? recipObj, bool deathtouch, bool lifelink, ReplacementTail? tail = null)
    {
        if (amount <= 0) return true;
        int gained = lifelink ? amount : 0;
        return CommitThenTail(new DamageDealtEvent(0, sourceId, sourceController, amount,
            recipPlayer, recipObj, true, gained, deathtouch, null, CommanderDamageKey(sourceId, true)), tail,
            dev => { if (dev is DamageDealtEvent d && d.Amount > 0) QueueDealsDamageTriggers(d); });
    }

    /// <summary>One-shot effect damage (pausable). Tail runs on success and on
    /// fast-path skip; on pause the staging carries it.</summary>
    private bool DealEffectDamagePausable(int sourceId, int sourceController, int amount,
        int? recipPlayer, int? recipObj, int? causeStack, ReplacementTail? tail = null)
    {
        if (amount <= 0) return tail == null || RunTail(tail, null); // 0.3.25: a computed 0 deals nothing (120.8) and the caller's tail still runs
        if (recipPlayer is int rp ? !AliveCheck(rp) : recipObj is int ro && !State.Objects.ContainsKey(ro))
            return tail == null || RunTail(tail, null); // §B4a / 800.4e: no damage to a player or object that left the game
        bool dt = false, ll = false;
        if (State.Objects.TryGetValue(sourceId, out var so) && Cards.TryGet(so.DefinitionId, out var sd) && sd != null && IsCreature(so))
        { dt = HasKeyword(so, Keywords.Deathtouch); ll = HasKeyword(so, Keywords.Lifelink); }
        int gained = ll ? amount : 0;
        return CommitThenTail(WithGoneColors(new DamageDealtEvent(0, sourceId, sourceController, amount,
            recipPlayer, recipObj, false, gained, dt, causeStack, CommanderDamageKey(sourceId, false))), tail,
            dev => { if (dev is DamageDealtEvent d && d.Amount > 0) QueueDealsDamageTriggers(d); });
    }

    /// <summary>Life loss (pausable). Returns false on pause.</summary>
    private bool LoseLifeNPausable(int playerIndex, int amount, ReplacementTail? tail = null)
    {
        if (amount <= 0) return tail == null || RunTail(tail, null); // 0.3.25: a computed 0 loses nothing (as damage above)
        var p = State.Players[playerIndex];
        if (!p.IsAlive) return tail == null || RunTail(tail, null); // §B4a: no life for a player who left; the caller's tail still runs
        return CommitThenTail(new LifeChangedEvent(0, playerIndex, Numbers.Subtract(p.Life, amount)), tail);
    }

    /// <summary>Life gain (pausable). Returns false on pause.</summary>
    private bool GainLifeNPausable(int playerIndex, int newLife, ReplacementTail? tail = null,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        var p = State.Players[playerIndex];
        if (!p.IsAlive) return tail == null || RunTail(tail, null); // §B4a (as LoseLifeNPausable)
        if (newLife == p.Life) return tail == null || RunTail(tail, null); // 0.3.25: a computed gain of 0 is no life-gain event (119.10)
        return CommitThenTail(new LifeChangedEvent(0, playerIndex, newLife), tail, null, excluded, depth);
    }

    /// <summary>The ONE place a pausable commit hands over to its caller's tail (0.2.18, fuzz finding 1).
    /// Commits through AppendReplaced; returns false if a 616.1 pause was staged (the staging carries the
    /// tail). Otherwise runs the tail exactly once: not at all when an instead-emission already ran it
    /// (tailConsumed), and not on a fast-path skip for tails that do not run on skip. Callers never see
    /// tailConsumed, so none can discard it. The 616.1 resume path (CommitReplacementResume) does not
    /// use this helper; it threads the tail through InsteadEmissionRemainder.</summary>
    private bool CommitThenTail(GameEvent proposed, ReplacementTail? tail, Action<GameEvent?>? afterCommit = null,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        var ev = AppendReplaced(proposed, out bool tailConsumed, tail, null, 0, excluded, depth);
        if (Paused()) return false;
        afterCommit?.Invoke(ev);
        if (tailConsumed) return true;
        if (ev == null && tail != null && !tail.RunOnSkip) return true;
        return RunTail(tail ?? NoTail.Instance, ev);
    }

    /// <summary>707.10a-aware spell move (pausable): copies cease instead of moving.</summary>
    /// <summary>The move reason every resolution path passes (the 716.3d exile applies only to it).</summary>
    private const string SpellResolvedReason = "spell resolved";

    private void MoveSpellToGraveyardOrCeasePausable(int sourceObjectId, int causeStack, string reason, ReplacementTail? tail = null)
    {
        if (!State.Objects.ContainsKey(sourceObjectId)) { RunTail(tail ?? NoTail.Instance, null); return; } // §B4b: left with its owner
        if (State.Objects.TryGetValue(sourceObjectId, out var o) && o.IsCopy && o.Zone == Zone.Stack)
        {
            // 707.10a / I17; for a copy of an Adventure spell too (DECISIONS D47: the copy ceases without the 716.3d exile step).
            if (!RunTail(tail ?? NoTail.Instance, null)) return; // cease: no move, tail still runs
            return;
        }
        // F (CR 716.3d): an Adventure spell that resolves goes to exile instead of its owner's graveyard, and its controller gets
        // the play permission (AdventureExileTail, after the committed move). Countered or fizzled: the graveyard as usual. Read
        // here, when the move is proposed, so a resumed resolution reads it fresh (I18).
        if (o != null && o.AsAdventure && o.Zone == Zone.Stack && reason == SpellResolvedReason
            && (EffectHooks.TestFAblation & EffectHooks.FAblation.NoAdventureExile) == 0)
        {
            int controller = State.Stack.FirstOrDefault(it => it.Kind == StackItemKind.Spell && it.SourceObjectId == sourceObjectId)?.ControllerIndex ?? o.OwnerIndex;
            MoveZone(sourceObjectId, Zone.Exile, causeStack, "716.3d: adventure resolved", tail: new AdventureExileTail(controller, sourceObjectId, tail ?? NoTail.Instance));
            return;
        }
        // D101 (702.34a, Wizards 2021-03-19): a spell cast with flashback is exiled however it leaves the stack. The one place a spell leaves it from.
        bool flashback = o is { Zone: Zone.Stack } && !Cwa(CastWaysAblation.NoFlashbackExile) && State.Stack.Any(it => it.Kind == StackItemKind.Spell && it.SourceObjectId == sourceObjectId && it.Choices?.Way == Ways.Flashback);
        MoveZone(sourceObjectId, flashback ? Zone.Exile : Zone.Graveyard, causeStack, reason, tail: tail);
    }

    // ============ public actions ============

    public SubmitResult SubmitDecision(DecisionResponse resp)
    {
        var r = SubmitOne(resp);
        if (_loop is { Running: true }) DriveLoop(); // D126: the last answer accepted a loop; its rounds are played now
        return r;
    }

    private SubmitResult SubmitOne(DecisionResponse resp)
    {
        if (State.IsGameOver) return SubmitResult.Fail("Game is over; no decisions accepted.");
        if (Pending == null) return SubmitResult.Fail("No pending decision; engine is not waiting for input.");
        _decisionNote = null; // 0.3.42 (Q3): a note belongs to this answer only
        if (resp.RequestId != Pending.RequestId)
            return SubmitResult.Fail($"Stale request {resp.RequestId}; current is {Pending.RequestId}.");
        if (resp.PlayerIndex != Pending.PlayerIndex)
            return SubmitResult.Fail($"Decision is for player {resp.PlayerIndex} but pending is for player {Pending.PlayerIndex}.");

        var req = Pending;
        var (asked, log) = (State, _log.Count); // D126
        SubmitResult r = resp is CancelResponse ? SubmitCancel(req) : (req, resp) switch
        {
            (MulliganRequest mr, MulliganResponse mresp) => SubmitMulligan(mr, mresp),
            (BottomCardsRequest br, BottomCardsResponse bresp) => SubmitBottom(br, bresp),
            (PriorityActionRequest pr, PriorityActionResponse presp) => SubmitPriority(pr, presp),
            (LoopAnswerRequest lar, LoopAnswerResponse laresp) => SubmitLoopAnswer(lar, laresp), // D126 (733.2b)
            (TargetSelectionRequest tr, TargetSelectionResponse tresp) => SubmitTargets(tr, tresp),
            (ChooseCopyTargetsRequest ccr, ChooseCopyTargetsResponse ccresp) => SubmitChooseCopyTargets(ccr, ccresp),
            (ManaPaymentRequest mpr, ManaPaymentResponse mpresp) => SubmitMana(mpr, mpresp),
            (TriggerOrderRequest tor, TriggerOrderResponse toresp) => SubmitTriggerOrder(tor, toresp),
            (ReplacementOrderRequest ror, ReplacementOrderResponse roresp) => SubmitReplacementOrder(ror, roresp),
            (DiscardRequest dr, DiscardResponse dresp) => dr.Reason != null && _effectChoice != null ? SubmitEffectDiscard(dr, dresp) : SubmitDiscard(dr, dresp), // 0.3.48 (D83)
            (ChooseObjectsRequest cor, ChooseObjectsResponse coresp) => SubmitChooseObjects(cor, coresp), // 0.3.48 (D83)
            (ProliferateRequest plr, ProliferateResponse plresp) => SubmitProliferate(plr, plresp), // E9b
            (LibraryLookRequest llr, LibraryLookResponse llresp) => SubmitLibraryLook(llr, llresp), // E8b
            (ChooseWordRequest cwr, ChooseWordResponse cwresp) => SubmitChooseWord(cwr, cwresp), // E8b
            (FreeCastRequest fcr, FreeCastResponse fcresp) => SubmitFreeCast(fcr, fcresp), // D100 (608.2g)
            (ScryRequest scr, ScryResponse scresp) => SubmitScry(scr, scresp), // 0.3.50 (v0.34; 701.22a)
            (DeclareAttackersRequest dar, DeclareAttackersResponse daresp) => SubmitDeclareAttackers(dar, daresp),
            (DeclareBlockersRequest dbr, DeclareBlockersResponse dbresp) => SubmitDeclareBlockers(dbr, dbresp),
            (OrderBlockersRequest obr, OrderBlockersResponse obresp) => SubmitOrderBlockers(obr, obresp),
            (AbilityTargetsRequest atr, AbilityTargetsResponse atresp) => SubmitAbilityTargets(atr, atresp),
            (ChooseModesRequest mdr, ChooseModesResponse mdp) => SubmitModes(mdr, mdp), // 700.2
            (GiftRequest gfr, GiftResponse gfp) => SubmitGift(gfr, gfp), // 702.174
            (ChooseXRequest cxr, ChooseXResponse cxp) => SubmitX(cxr, cxp), // 107.3a
            (AlternativeCostRequest altr, AlternativeCostResponse altp) => SubmitAlternativeCost(altr, altp), // E9a
            (AbilityCostChoiceRequest acr, AbilityCostChoiceResponse acresp) => SubmitAbilityCostChoice(acr, acresp),
            (AbilityManaPaymentRequest amr, AbilityManaPaymentResponse amresp) => SubmitAbilityMana(amr, amresp),
            (ManaChoiceRequest mcr, ManaChoiceResponse mcresp) => SubmitManaChoice(mcr, mcresp),
            (ChooseManaMixRequest mxr, ChooseManaMixResponse mxp) => SubmitManaMix(mxr, mxp), // D102
            (ChooseSourceRequest csr, ChooseSourceResponse csresp) => SubmitChooseSource(csr, csresp), // 0.3.42 (D76)
            (SearchLibraryRequest slr, SearchLibraryResponse slresp) => SubmitSearchLibrary(slr, slresp), // I
            (ArrangeLibraryTopRequest alr, ArrangeLibraryTopResponse alresp) => SubmitArrangeLibraryTop(alr, alresp),
            (AssignFoundCardsRequest afr, AssignFoundCardsResponse afresp) => SubmitAssignFoundCards(afr, afresp),
            (CommanderZoneChoiceRequest czr, CommanderZoneChoiceResponse czresp) => SubmitCommanderZoneChoice(czr, czresp),
            (EntryChoiceRequest ecr, EntryChoiceResponse ecresp) => SubmitEntryChoice(ecr, ecresp), // 0.3.38 (D71)
            (OptionalEffectRequest oer, OptionalEffectResponse oeresp) => SubmitOptionalEffect(oer, oeresp), // 0.3.29
            (ManaSourcesRequest msr, ManaSourcesResponse msresp) => SubmitManaSources(msr, msresp), // 0.3.34 (601.2g)
            (AttackCostRequest acq, AttackCostResponse acqresp) => SubmitAttackCost(acq, acqresp), // 0.3.42 (D77; 508.1h-j)
            _ => SubmitResult.Fail($"Response type {resp.GetType().Name} does not match pending {Pending.GetType().Name}."),
        };
        // Every answered request is logged with request + response (audit trail; applier no-op).
        if (r.Ok) Append(_answering ? Compact(new DecisionLoggedEvent(0, req, resp) { Note = _decisionNote, ByLoop = true }) : new DecisionLoggedEvent(0, req, resp) { Note = _decisionNote }); // D126: a loop's own answers
        if (r.Ok && req is PriorityActionRequest mine && resp is PriorityActionResponse did) MarkPriority(mine, did, asked, log);
        _decisionNote = null;
        CheckSbaMark(); // D1 Part C: a resume that pauses again returns without AutoAdvance; the trap holds here too
        return r;
    }

    /// <summary>0.3.40 (D75; ruling d4d8d32-treasure-cancel item 6, 734.1-734.2): back out of a cast or activation that is staged and
    /// not yet committed. Its choices and staged mana sources are dropped, nothing is appended but the usual DecisionLoggedEvent (I8;
    /// its applier is a no-op, so the state and replay are unchanged, I4, I16), and the same player is asked for priority again from
    /// live state (the caster held priority, 117.1). A declared choice (a digital-play convenience), not a CR action. Anywhere else
    /// the answer is refused with a reason (I15).</summary>
    private SubmitResult SubmitCancel(DecisionRequest req)
    {
        if (!req.Cancelable)
            return SubmitResult.Fail($"This request can't be cancelled: a {req.GetType().Name} is not part of a cast or activation that can still be backed out of.");
        if (req is AttackCostRequest) { Pending = null; AutoAdvance(); return SubmitResult.Success(); } // 0.3.42 (D77): declare again (nothing was committed)
        if (_cast == null && _activation == null)
            throw new InvalidOperationException($"cancelable {req.GetType().Name} with nothing staged (Cancelable is set only while a cast or activation is staged)");
        if (_cast?.For is { } during) return CancelFreeCast(during); // D100: the caster doesn't hold priority
        if (State.PriorityPlayer != req.PlayerIndex)
            throw new InvalidOperationException($"cancel by player {req.PlayerIndex} while player {State.PriorityPlayer} holds priority (a staged cast or activation belongs to the priority holder)");
        _cast = null;
        _activation = null;
        Pending = null;
        EmitPriorityRequest();
        return SubmitResult.Success();
    }

    /// <summary>TEST-ONLY ablations for slice J Part B (each shown failing in the leave test). Never set by engine code.</summary>
    [Flags] internal enum BAblation { None = 0, ClearAllOnLeave = 1, EarlyNextTurn = 2, CopyChoiceAskShort = 4, CopyKeepRejected = 8 }
    internal static BAblation TestBAblation { get; set; }
    /// <summary>CZ (0.3.23) test-only ablations: the key not carried by a zone change; 704.6d without the decline flag (offered at
    /// every check); 704.6c counting non-combat damage; "controls a commander" by def id in command-zone mode; the tax counted
    /// per object (lost on a zone change).</summary>
    [Flags] internal enum CzAblation { None = 0, NoKeyCarry = 1, NoDeclineFlag = 2, NonCombatCounts = 4, CommanderByDefId = 8, PerObjectCount = 16,
        // Part B (0.3.24, ruling 04ed6c9): the controller (not the owner) answers 903.9b; no 903.9b candidate on a draw; a "no"
        // re-offered with no change since (Q5); 903.9b at most once per event (as if it were in the 614.5 exclusion set).
        ControllerAnswers = 32, NoDrawCandidate = 64, ReofferWithoutChange = 128, ReturnOnce = 256 }
    internal static CzAblation TestCzAblation { get; set; }
    /// <summary>CZ (903.10a): the key a damage event states: the source's own commander key, on combat damage only (the
    /// NonCombatCounts ablation states it on any damage).</summary>
    internal int? CommanderDamageKey(int sourceId, bool isCombat)
        => (isCombat || (TestCzAblation & CzAblation.NonCombatCounts) != 0) && State.Objects.TryGetValue(sourceId, out var so) ? so.CommanderKey : null;
    private static int? CarryKey(GameObject old) => (TestCzAblation & CzAblation.NoKeyCarry) != 0 ? null : old.CommanderKey;
    /// <summary>TEST-ONLY seam: called with the stack id each time ResolveTop starts resolving an item (the leave test's
    /// "nothing resolves twice" check). Never set by engine code.</summary>
    internal static Action<GameEngine, int>? TestOnResolveStart { get; set; }

    /// <summary>800.4j: the active player, or, once they left, the next player in turn order still in the game.</summary>
    private int ActiveOrNext()
        => State.Players[State.ActivePlayer].IsAlive ? State.ActivePlayer : State.NextAliveAfter(State.ActivePlayer);
    private int AliveOrNext(int p) => p >= 0 && p < State.Players.Length && State.Players[p].IsAlive ? p : ActiveOrNext();

    /// <summary>Player leaves (concession / disconnect), at any moment the engine is waiting (800.4). Walkthrough
    /// 2026-11-27 §B2–B6 (rulings a47c668, 8e30398): the leaver's objects leave (PlayerLeftEvent, 800.4a); staged work is
    /// dropped only where its row says so and otherwise continues (INT-11, 608.2m); the kept request is re-raised (same id
    /// only if identical, B6); the turn is never ended early (800.4j, 800.4k).</summary>
    public void LeavePlayer(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= State.Players.Length) return;
        if (!State.Players[playerIndex].IsAlive) return;
        if ((TestBAblation & BAblation.ClearAllOnLeave) != 0) { LeavePlayerClearAll(playerIndex); return; }
        int L = playerIndex;
        var asked = Pending;
        // 800.4a / 506.4: control effects giving L control end, so permanents L controlled but didn't own return to their
        // owners and leave combat (L's own permanents leave the game with PlayerLeftEvent's combat filter).
        if (State.Combat != null)
            foreach (var id in CombatantIds().ToArray())
                if (State.Objects.TryGetValue(id, out var co) && co.OwnerIndex != L && EffectHooks.DerivedController(co, State, Cards) == L)
                    Append(new RemovedFromCombatEvent(0, id, "800.4a: its controller left the game"));
        Append(new PlayerLeftEvent(0, L));
        Pending = null;
        _czAnswers = null; // CZ (704.6d): the check is asked again from live state; the leaver's commanders left with them (800.4a)
        if (State.IsGameOver) { ClearStaging(); return; }
        PassMonarchOn(); // D112 (726.4)
        ExileLeftBehind(); // D111 (800.4a)
        if (_loop is { } proposed) EndLoop(proposed, "A player left the game."); // D126: before it began; who has priority is asked as usual
        bool asksL = asked?.PlayerIndex == L;
        bool ran = false; // a dropped staging ran its tail (it may have paused or asked again)
        if (_cast != null)
        {
            var during = _cast.For;
            if (asksL) _cast = null; // the spell never became cast; its card left the game
            else if (_cast is { Alternative: not null, TapForCost: null } fc && WayPermanents(asked!.PlayerIndex, Cards.Get(fc.DefinitionId), fc.Alternative) is { IsEmpty: true }) _cast = null; // D101: nothing left to tap (734.1)
            else if (asked is AbilityCostChoiceRequest { CostKind: "tap" or "return" }) ContinueCastCosts(asked.PlayerIndex, _cast.HandCardId, Cards.Get(_cast.DefinitionId), _cast.Targets);
            else if (asked is ChooseModesRequest or GiftRequest or ChooseXRequest or AlternativeCostRequest or TargetSelectionRequest { Mode: not null } || _cast.GiftTo == L) RecheckChoicesAfterLeave(L, asked!); // D95
            else { Pending = RecheckTargets(asked!, () => _cast = null); RecheckPaymentAfterLeave(); }
            if (during != null && _cast == null && Pending == null) { ran = true; FreeCastAfterLeave(during, L); } // D100: back to its question, not to priority
        }
        else if (_activation != null)
        {
            if (asksL) _activation = null; // nothing was logged (800.4a)
            else if (asked is ChooseModesRequest or ChooseXRequest) // 700.2a, 107.3a: what can be chosen now
            {
                var ma = _activation;
                if (ActivationRefusal(ma.Player, ma.SourceObjectId, ma.AbilityIndex) != null) _activation = null; else ContinueActivationChoices();
            }
            else { Pending = RecheckTargets(asked!, () => _activation = null); RecheckPaymentAfterLeave(); }
        }
        else if (_sourceChoice != null)
        {
            var sc = _sourceChoice;
            if (asksL) { _sourceChoice = null; ran = true; RunTail(sc.Next, null); } // INT-11: the rest resolves; no redirect for L
            else
            {
                // I18: the options are recomputed; one that left the game is gone. None left: nothing is chosen.
                var opts = ChooseSourceOptions();
                if (opts.IsEmpty) { _sourceChoice = null; ran = true; RunTail(sc.Next, null); }
                else Pending = asked is ChooseSourceRequest cs && !cs.Options.SequenceEqual(opts) ? cs with { Options = opts } : asked;
            }
        }
        else if (_manaChoice != null)
        {
            var mc = _manaChoice;
            if (asksL) { _manaChoice = null; ran = true; RunTail(mc.Next, null); } // INT-11: the rest of the ability resolves; no mana for L
            else Pending = asked;
        }
        else if (_pendingCopyChoice != null)
        {
            var cc = _pendingCopyChoice;
            bool copiedGone = !State.Stack.Any(it => it.StackId == cc.CopiedStackId);
            if (asksL || copiedGone)
            {
                // 800.4b: no copy under L. Declared approximation (§B4a CopySpell): no copy of a spell that left with L.
                _pendingCopyChoice = null; ran = true; RunTail(cc.Tail, null);
            }
            else if (cc.Kind != StackCopies.Ask.SpellCopies) ran = ReaskNewTargets(cc, State.Stack.First(it => it.StackId == cc.CopiedStackId), asked as ChooseCopyTargetsRequest); // D116
            else if (LiveCopyOptions(asked as ChooseCopyTargetsRequest) < CopyTargetsNeeded(cc)
                     && (TestBAblation & BAblation.CopyChoiceAskShort) == 0
                     && State.Stack.FirstOrDefault(it => it.StackId == cc.CopiedStackId && it.Kind == StackItemKind.Spell) is { } ctst)
            {
                // F1 (ruling 2d60a72, INT-13): fewer live options than the copy needs — a choice is impossible, so it isn't asked.
                // As with zero options at resolution: the copy keeps the original targets (115.7d, 707.10c) and fails to
                // resolve normally if they're illegal (608.2b). The tail runs exactly once.
                ran = true;
                // 700.2g: only this mode keeps its targets; a later mode with targets to choose is still asked.
                if (cc.ByMode == null || !AskModalCopyTargets(cc with { Part = cc.Part + 1 }, ctst)) CommitStagedCopy(cc, ctst, cc.ByMode is { } cby ? CastChoices.Flat(cby) : ctst.Targets);
            }
            else Pending = RecheckTargets(asked!, null) is { } cq ? cq : asked;
        }
        else if (_optional != null)
        {
            // 0.3.29: the asker left — the ability was theirs (113.7a). A trigger left the stack with them (800.4a): nothing ran.
            // An activated list continues without the effect (INT-11: the rest runs; nothing for the leaver).
            var op = _optional;
            if (op.Player == L)
            {
                _optional = null; ran = true;
                if (op.Run != null) OptionalAnswered(op.Run, op.EffectIndex, false, op.Final!);
                else if (State.Stack.Any(it => it.StackId == op.StackId)) RunTail(new ResolveTriggerTail(op.StackId, SpellOutcome.AbilityEffects), null);
            }
            else Pending = asked;
        }
        else if (_myriad != null)
        {
            ran = MyriadAfterLeave(L, asked); // 0.3.42 (§9; 800.4a)
        }
        else if (_effectChoice != null)
        {
            ran = RecheckEffectChoiceAfterLeave(asked, L); // 0.3.48 (D83; 800.4a, INT-11)
        }
        else if (_triggerTargets != null)
        {
            // 0.3.28 (walkthrough §B): the placement is recomputed from state. The leaver's queued triggers left with them
            // (800.4a); anyone else's choice is asked again from the live options (a new request).
            _triggerTargets = null;
        }
        else if (_search != null)
        {
            var st = _search;
            if (st.Searcher == L) { _search = null; ran = true; if (st.Group is { } gs) NextLandSearch(gs); else RunTail(st.Tail, null); } // INT-11: the search does nothing, the rest runs
            else Pending = asked; // C ≠ L: the searcher's own library and found cards are unchanged (O-21, Q2)
        }
        else if (_pendingReplacement != null)
        {
            ran = asked is CommanderZoneChoiceRequest { Rule: Rule903_9b } czq ? ResumeCommanderAskAfterLeave(czq) : ResumeAfterLeave(asked as ReplacementOrderRequest);
        }
        // §B2 `_sbaMark`: no fixed point from before the leave. A surviving SBA batch keeps its pre-leave mark (it can never
        // equal a state after PlayerLeftEvent, so it can't declare a false 104.4b draw) re-keyed to its current request.
        if (_sbaBatch != null && Paused()) _sbaMarkRequest = Pending!.RequestId;
        else { _sbaMark = null; _sbaMarkRequest = null; }
        // Other requests (priority, mulligan, discard, attack/block, trigger order, blocker order) are recomputed from state.
        if (Pending != null || Paused()) { CheckSbaMark(); return; }
        if ((TestBAblation & BAblation.EarlyNextTurn) != 0 && L == State.ActivePlayer && State.Status == GameStatus.InProgress)
            Append(new TurnStartedEvent(0, State.TurnNumber + 1, State.NextAliveAfter(L)));
        else if (!ran && (State.PriorityPlayer < 0 || !State.Players[State.PriorityPlayer].IsAlive))
            Append(new PriorityResetEvent(0, ActiveOrNext()));
        else if (!ran && asked is PriorityActionRequest)
            // 117.4: the step ends only when all players still in the game pass in succession; a pass the leaver made doesn't
            // count, so the round starts again with the same holder (conservative: earlier passes are asked again).
            Append(new PriorityResetEvent(0, State.PriorityPlayer));
        AutoAdvance();
    }

    private IEnumerable<int> CombatantIds()
        => State.Combat == null ? Enumerable.Empty<int>()
            : State.Combat.Attackers.Where(a => !a.RemovedFromCombat).Select(a => a.AttackerId).Concat(State.Combat.Blockers.Select(b => b.BlockerId))
                .Concat(State.Combat.Attackers.Where(a => a.PlaneswalkerId != null).Select(a => a.PlaneswalkerId!.Value)).Distinct(); // D107: the attacked planeswalkers too

    private void ClearStaging()
    {
        _cast = null; _pendingReplacement = null; _sbaMark = null; _sbaMarkRequest = null; _sbaBatch = null; _group = null; _czAnswers = null;
        _pendingCopyChoice = null; _activation = null; _manaChoice = null; _sourceChoice = null; _search = null; _triggerTargets = null; _optional = null; _myriad = null; _effectChoice = null; _loop = null; Pending = null;
    }

    /// <summary>B6: a kept target request after a leave. Options that left the game are dropped; identical options keep the
    /// same request (same id), changed ones are a new request. No legal option left: the action is reversed (734.1), via
    /// <paramref name="reverse"/> (null = keep as is).</summary>
    private DecisionRequest? RecheckTargets(DecisionRequest req, Action? reverse)
    {
        bool Live(TargetOption o) => o.Type == TargetType.Player ? AliveCheck(o.Id)
            : o.Type == TargetType.StackItem ? StackHas(o.Id) : State.Objects.ContainsKey(o.Id);
        ImmutableArray<TargetOption> opts = req switch
        {
            TargetSelectionRequest t => t.Options, AbilityTargetsRequest a => a.Options, ChooseCopyTargetsRequest c => c.Options, _ => default,
        };
        if (opts.IsDefault) return req;
        var keep = opts.Where(Live).ToImmutableArray();
        if (keep.Length == opts.Length) return req;
        if (keep.IsEmpty && reverse != null && req is not TargetSelectionRequest { Min: 0 }) { reverse(); return null; } // 601.2c: "any number" and "up to" may be none
        int rid = NextReq();
        return req switch
        {
            TargetSelectionRequest t => t with { RequestId = rid, Options = keep, Max = t.Max is int tm ? Math.Min(tm, keep.Length) : null },
            AbilityTargetsRequest a => a with { RequestId = rid, Options = keep },
            ChooseCopyTargetsRequest c => ReissueCopyChoice(c with { RequestId = rid, Options = keep }),
            _ => req,
        };
    }

    private int LiveCopyOptions(ChooseCopyTargetsRequest? req)
        => req == null ? 0 : req.Options.Count(o => o.Type == TargetType.Player ? AliveCheck(o.Id)
            : o.Type == TargetType.StackItem ? StackHas(o.Id) : State.Objects.ContainsKey(o.Id));
    private int CopyTargetsNeeded(PendingCopyChoice cc)
        => cc.Count ?? (cc.ByMode != null ? 1 : Cards.TryGet(cc.CopiedDefinitionId, out var d) && d != null ? d.TargetsRequired : 0); // an overloaded spell never comes here: its copy asks nothing

    private DecisionRequest ReissueCopyChoice(ChooseCopyTargetsRequest c)
    {
        _pendingCopyChoice = _pendingCopyChoice! with { RequestId = c.RequestId };
        return c;
    }

    /// <summary>§B2 `_pendingReplacement` row after a leave: the staged event is rebuilt from live state. Its subject gone
    /// (§B4b): skipped, the tail/remainder runs. Otherwise its candidates and affected player are recomputed: identical, the
    /// same request is re-raised; a different set of two or more, a new request; fewer, it commits now in that order.
    /// Returns true when staged work ran.</summary>
    private bool ResumeAfterLeave(ReplacementOrderRequest? asked)
    {
        var slot = _pendingReplacement!;
        var staged = slot.Resume;
        var main0 = RebuildProposed(staged, out var entry, out var cz);
        if (main0 == null)
        {
            _pendingReplacement = null;
            ContinueRemainder(staged, null);
            return true;
        }
        if (staged.Stepped)
        {
            // 0.3.44 (D79): as damage below, for a stepped draw, life change or move.
            var so = ReplacementEngine.Steps(main0, staged.Orders, BeforeBatch((staged as MoveResume)?.Batch), Cards, staged.ExcludedIds,
                staged.Depth, LookBackFor(main0));
            if (so.OrderAsk is OrderAsk soa)
            {
                if (soa.AffectedPlayer == staged.AffectedPlayer && soa.Ids.ToHashSet().SetEquals(staged.CandidateIds) && asked != null)
                { Pending = asked; return false; }
                AskStepOrder(staged, soa, main0);
                return false;
            }
            _pendingReplacement = null;
            CommitReplacementResume(staged, null);
            return true;
        }
        if (staged is DamageResume dres && main0 is DamageDealtEvent dmain)
        {
            // 0.3.42 (D76): the step loop with the orders so far, recomputed on live state (pure); asked again, or committed.
            var o = ReplacementEngine.DamageSteps(dmain, dres.Orders, State, Cards, staged.ExcludedIds, staged.Depth, LookBackFor(dmain), CurrentDealing);
            if (o.OrderAsk is OrderAsk oa)
            {
                if (oa.AffectedPlayer == staged.AffectedPlayer && oa.Ids.ToHashSet().SetEquals(staged.CandidateIds) && asked != null)
                { Pending = asked; return false; }
                AskDamageOrder(dres, oa, dmain);
                return false;
            }
            _pendingReplacement = null;
            CommitReplacementResume(staged, null);
            return true;
        }
        var view = BeforeBatch((staged as MoveResume)?.Batch);
        var cands = ReplacementEngine.CandidatesFor(main0, view, Cards, staged.ExcludedIds, LookBackFor(main0), entry, cz);
        var ids = cands.Select(c => c.Id).ToImmutableArray();
        int affected = entry != null && cands.Any(c => c.ReplacesEvent == DslVocabulary.EntryEvent)
            ? entry.EntersUnder : ReplacementOrderSupport.AffectedPlayerOf(main0, State, Cards); // as AppendReplaced (110.2a)
        if (ids.Length >= 2 && affected == staged.AffectedPlayer && ids.ToHashSet().SetEquals(staged.CandidateIds) && asked != null)
        {
            Pending = asked; // B6: identical request, same id
            return false;
        }
        if (ids.Length >= 2)
        {
            int rid = NextReq();
            // D98: the order is asked again, so what the pass asked under the old one is too; only the copy choice comes before the order.
            var kept = Auras.Off(Auras.Ablation.AnswersKept) ? staged.EntryAnswers : staged.EntryAnswers.Take(entry?.AnswerStart ?? 0).ToImmutableArray();
            slot.Resume = staged with { RequestId = rid, CandidateIds = ids, AffectedPlayer = affected, Order = null, EntryAnswers = kept };
            Pending = new ReplacementOrderRequest(rid, affected, 0, ids, staged.Description) { Items = ReplacementItems(affected, ids, main0, cands) };
            return false;
        }
        _pendingReplacement = null;
        CommitReplacementResume(staged, ids.ToList());
        return true;
    }

    /// <summary>CZ part B, leave cases (d) and (e): a staged 903.9b answer after a leave. The pass re-runs on live state with the
    /// staged order and answers (I18): a subject that left with its owner rebuilds as nothing (D52) and its tail/remainder runs; a
    /// leaver's stored entries simply no longer apply. If the same owner is asked about the same object again, the request is kept
    /// with its id (B6). Returns true when staged work ran.</summary>
    private bool ResumeCommanderAskAfterLeave(CommanderZoneChoiceRequest asked)
    {
        var staged = _pendingReplacement!.Resume;
        // The leaver's stored entries are gone (800.4a): drop their ids from the staged inputs (synthesised ids are negative).
        bool Live(int id) => id < 0 || State.ReplacementEffects.Any(e => e.Id == id);
        staged = staged with { CandidateIds = staged.CandidateIds.Where(Live).ToImmutableArray(), Order = staged.Order?.Where(Live).ToImmutableArray() };
        _pendingReplacement = null;
        Pending = null;
        CommitReplacementResume(staged, staged.Order);
        if (Pending is CommanderZoneChoiceRequest { Rule: Rule903_9b } again && _pendingReplacement != null
            && again.PlayerIndex == asked.PlayerIndex && again.ObjectId == asked.ObjectId)
        {
            _pendingReplacement.Resume = _pendingReplacement.Resume with { RequestId = asked.RequestId };
            Pending = asked;
            return false;
        }
        return true;
    }

    /// <summary>Ablation ClearAllOnLeave: the pre-Part-B staging behaviour (every staged field cleared). The turn half of the
    /// old behaviour is the separate ablation EarlyNextTurn, so each half is shown failing on its own.</summary>
    private void LeavePlayerClearAll(int playerIndex)
    {
        ClearStaging();
        bool wasActive = playerIndex == State.ActivePlayer;
        Append(new PlayerLeftEvent(0, playerIndex));
        if (State.IsGameOver) return;
        if (wasActive && (TestBAblation & BAblation.EarlyNextTurn) != 0) Append(new TurnStartedEvent(0, State.TurnNumber + 1, State.NextAliveAfter(playerIndex)));
        else if (State.PriorityPlayer < 0 || !State.Players[State.PriorityPlayer].IsAlive) Append(new PriorityResetEvent(0, ActiveOrNext()));
        AutoAdvance();
    }

    internal void AddExtraTurn(int playerIndex)
    {
        if (State.IsGameOver) return;
        Append(new ExtraTurnAddedEvent(0, playerIndex));
    }

    internal void SkipStep(TurnStep step)
    {
        if (State.IsGameOver) return;
        Append(new StepSkippedEvent(0, step));
    }

    /// <summary>Coin flip (RNG owned by state; outcome + new state both stated in the event).</summary>
    internal bool FlipCoin(int playerIndex)
    {
        var (v, nr) = State.Rng.NextBool();
        Append(new CoinFlippedEvent(0, playerIndex, v, nr.S));
        return v;
    }

    /// <summary>Test hook: set life directly (triggers SBA 704.5a via AutoAdvance).</summary>
    internal void TestSetLife(int playerIndex, int life)
    {
        if (State.IsGameOver) return;
        Append(new LifeChangedEvent(0, playerIndex, life));
        Pending = null;
        AutoAdvance();
    }

    /// <summary>Test hook: mark damage on a permanent (triggers SBA 704.5g lethal).</summary>
    internal void TestMarkDamage(int objectId, int damage)
    {
        if (State.IsGameOver) return;
        Append(new DamageMarkedEvent(0, objectId, damage));
        Pending = null;
        AutoAdvance();
    }

    /// <summary>Test hook (slice F): move an object as "another effect" would (no shipped effect moves a card out of exile).</summary>
    internal void TestMoveObject(int objectId, Zone to, bool keepQuestion = false) // keepQuestion (0.3.56): the pending question stays, as asked
    {
        if (State.IsGameOver) return;
        MoveZone(objectId, to, null, "test hook");
        if (Paused() || keepQuestion) return;
        Pending = null;
        AutoAdvance();
    }

    /// <summary>Test hook (0.3.38, D73): turn a transforming double-faced permanent over, as another effect would (701.27a); the
    /// check-card stage uses it to reach a back face's abilities. Nothing happens to a permanent that is not one (701.27b).</summary>
    internal void TestTransform(int objectId)
    {
        if (State.IsGameOver || !State.Objects.TryGetValue(objectId, out var o) || o.Zone != Zone.Battlefield) return;
        if (!Cards.TryGet(o.DefinitionId, out var d) || d == null || (o.Transformed ? d.FrontFaceOf : d.BackFaceId) is not string other) return;
        Append(new TransformedEvent(0, o.Id, other, !o.Transformed, o.TransformCount + 1));
        Pending = null;
        AutoAdvance();
    }

    /// <summary>Test hook: set +1/+1 counters (absolute). 0.3.37: or hone counters (`kind` "hone"), as another effect removing them would.</summary>
    internal void TestSetCounters(int objectId, int count, string? kind = null)
    {
        if (State.IsGameOver) return;
        int lore = LoreOn(objectId);
        DetectChapters(objectId, lore, Append(new CounterChangedEvent(0, objectId, count, kind)).Seq);
        Pending = null;
        AutoAdvance();
    }

    // ============ event-construction helpers (engine states everything) ============

    private void ShufflePlayer(int p)
    {
        var lib = State.Players[p].Library;
        var (sh, nr) = State.Rng.Shuffle(lib);
        Append(new LibraryShuffledEvent(0, p, sh, nr.S));
    }

    /// <summary>C0 (walkthrough F1, CR 122.2 as of the 2026-11-06 CR): counters on an object are not retained when it moves
    /// from one zone to another; the new object (400.7) starts with none. Both builders of a moved object (MoveZone and the
    /// 616.1 resume's RebuildProposed) read this one helper, so the ablation seam covers both paths.</summary>
    private int CountersAcrossMove(GameObject old) => (TestCAblation & CAblation.KeepCountersAcrossMove) != 0 ? old.PlusOneCounters : 0;

    /// <summary>TEST-ONLY ablation seams for slice C0/C1 (each shown failing in its test file). Never set by engine code
    /// (pinned by I1's IL scan). None in production.</summary>
    [Flags] internal enum CAblation { None = 0, KeepCountersAcrossMove = 1, DropStepScope = 2, NoSelfEntries = 4, UnlessIgnored = 8, ResumeDefaultOrder = 16 }
    internal CAblation TestCAblation { get; set; }
    /// <summary>Slice D test-only ablations (one per load-bearing rule; default off).</summary>
    [Flags] internal enum DAblation { None = 0, IdentityColorlessGivesC = 1, IgnorePartner = 2, NoCommanderGivesAnyColor = 4 }
    internal DAblation TestDAblation { get; set; }
    /// <summary>Slice G test-only ablations (default off).</summary>
    [Flags] internal enum GAblation { None = 0, CounterResumeToGraveyard = 1, NotOnlyFirstMain = 2 }
    internal GAblation TestGAblation { get; set; }

    private int EntryAblationBits()
        => ((TestCAblation & CAblation.NoSelfEntries) != 0 ? EntryContext.AblateNoSelfEntries : 0)
         | ((TestCAblation & CAblation.UnlessIgnored) != 0 ? EntryContext.AblateUnlessIgnored : 0)
         | ((TestCAblation & CAblation.ResumeDefaultOrder) != 0 ? EntryContext.AblateResumeDefaultOrder : 0)
         | ((TestEntryAblation & EntryAblation.OtherOnOldState) != 0 ? EntryContext.AblateOtherOnOldState : 0)
         | ((TestEntryAblation & EntryAblation.RevealNotAsked) != 0 ? EntryContext.AblateRevealNotAsked : 0);

    /// <summary>0.3.38 (v0.27, §4, D73; 712.8, 400.7): a new object made from a moving one starts with its front face up: only
    /// the front exists outside the battlefield and the stack.</summary>
    private string FrontFace(string defId) => Cards.TryGet(defId, out var d) && d?.FrontFaceOf is string f ? f : defId;

    /// <summary>First-class zone move, routed through the replacement hook.
    /// Returns null when a skip replacement dropped the move OR when a 616.1
    /// choice staged (Paused() — the resume runs FinishMoveZone + tail).
    /// Callers must check Paused() before interpreting a null. On success the
    /// direct follow-ups AND the caller tail run here (tail also runs on a
    /// fast-path skip when tail.RunOnSkip; a CastTail never runs on skip).
    /// Copy (Clone): pass the precomputed 707.2 snapshot; when the object
    /// actually enters the battlefield, the CopiedEvent is appended BEFORE
    /// trigger detection, so copied ETB abilities fire (and entry creation
    /// for statics/replacements reads the copied box).</summary>
    private ObjectMovedZoneEvent? MoveZone(int oldId, Zone toZone, int? causeStack, string reason, int? controllerOverride = null, bool tapped = false, bool toTop = false, CopyIntent? copy = null, ReplacementTail? tail = null, int postEnterCounters = 0,
        ImmutableArray<int>? batch = null, int? beneath = null)
    {
        if (!State.Objects.TryGetValue(oldId, out var old))
            throw new InvalidOperationException($"MoveZone: object {oldId} missing ({reason}).");
        tail ??= NoTail.Instance;
        // CR 614.12: "enters tapped" is read from the permanent as it would exist on the battlefield. C1: that is now one path,
        // the replacement hook's self entries (the card-level flag lowered to an enterTapped entry; a copy's definition when a
        // copy applies, 616.1c). The caller's flag is part of the instruction ("put onto the battlefield tapped"), not a replacement.
        var lki = LkiOf(old);
        int nid = State.NextObjectId;
        var nobj = new GameObject(nid, FrontFace(old.DefinitionId), old.OwnerIndex, controllerOverride ?? old.ControllerIndex,
            toZone, tapped, 0, CountersAcrossMove(old), State.TurnNumber) { IsToken = old.IsToken || old.IsCopy, CommanderKey = CarryKey(old) }; // E1: a token stays a token (111.1); C0: 122.2
        nobj = Prepared.AsSpell(WithCastCounter(Auras.WithHost(nobj, HostOfResolvingAura(old, toZone)), old), old, controllerOverride ?? old.ControllerIndex); // D98 (608.3c); D113 (614.12)
        var ev = (ObjectMovedZoneEvent?)AppendReplaced(new ObjectMovedZoneEvent(0, oldId, nobj, old.Zone, causeStack, reason, lki, toTop) { LibraryBeneath = beneath }, out bool consumed, tail, copy, postEnterCounters, batch: batch);
        if (consumed) throw new InvalidOperationException("MoveZone: instead-emission consumed the tail; route moves through CommitThenTail");
        if (ev == null)
        {
            if (Paused()) return null; // staged; resume runs FinishMoveZone + tail
            if (tail.RunOnSkip && !RunTail(tail, null)) return null; // fast-path skip: tail (nested pause possible)
            return null;
        }
        FinishMoveZone(ev, copy, deferEnter: batch != null);
        if (!RunTail(tail, ev)) return null; // tail itself paused
        return ev;
    }

    /// <summary>707.2: what an object that entered has the abilities of: on the battlefield the card it copies (its CopiedEvent is logged by now); a graveyard card
    /// (<paramref name="zone"/>) is only itself. TEST-ONLY ablation: the printed card, as before 0.3.65.</summary>
    private bool EnteredDef(GameObject entered, string? zone, out CardDefinition? def)
        => zone != null || TestPrintedEntryAbilities ? Cards.TryGet(entered.DefinitionId, out def) : EffectHooks.TryEffectiveDef(entered, State, Cards, out def);
    internal static bool TestPrintedEntryAbilities { get; set; }

    /// <summary>CR 611: a permanent's static abilities generate continuous
    /// effects as it enters (timestamp = the entry event's Seq). Logged facts;
    /// replay folds them without reading card definitions.</summary>
    private void DetectStaticEntry(GameObject entered, int enterSeq, string? zone = null)
    {
        if (!EnteredDef(entered, zone, out var def) || def?.Statics == null) return;
        foreach (var st in def.Statics)
        {
            if (st.Zone != zone) continue; // 0.3.36 (113.6b): a graveyard static starts when its card is put into a graveyard (INT-22)
            int id = State.NextContinuousId;
            Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(
                id, entered.Id, def.Id, st.Node, st.Power, st.Toughness,
                st.Target, st.Duration, st.WhileControlsDef, st.WhileRequiresCommander, enterSeq,
                st.Player, st.Colors.ToImmutableOrNull(), st.Keyword, st.AddTypes.ToImmutableOrNull(), st.RemoveTypes.ToImmutableOrNull(),
                st.AddSubtypes.ToImmutableOrNull(), st.RemoveSubtypes.ToImmutableOrNull(), WhileCond: st.WhileCond, SourceZone: st.Zone, GrantIndex: st.GrantIndex, Amounts: st.Amounts)));
        }
    }

    /// <summary>CR 614: a permanent's replacement abilities generate entries
    /// as it enters (timestamp = the entry event's Seq). Logged facts;
    /// replay folds them without reading card definitions.</summary>
    private void DetectReplacementEntry(GameObject entered, int enterSeq)
    {
        if (!EnteredDef(entered, null, out var def) || def?.Replacements == null) return;
        foreach (var r in def.Replacements)
        {
            if (r.ReplacesEvent == DslVocabulary.EntryEvent && r.Scope != "other") continue; // C1: a self entry acts only as its object enters (614.12), synthesised then
            int id = State.NextReplacementId;
            int? defIndex = r.ReplacesEvent == DslVocabulary.EntryEvent || r.Source != null || r.WhileCond != null ? def.Replacements.IndexOf(r) : null; // 0.3.38 (D71): its `affected` is read there; 0.3.42: a source filter or a controls gate
            Append(new ReplacementCreatedEvent(0, new ReplacementEntry(
                id, entered.Id, def.Id, r.ReplacesEvent, r.Scope, r.FromZone, r.ToZone,
                r.InsteadNode, r.InsteadAmount, r.InsteadDoubles, r.InsteadTarget, r.InsteadDestination,
                r.Duration, r.WhileControlsDef, r.WhileRequiresCommander, enterSeq, r.InsteadAmount, -1, r.DamageScope, r.InsteadTokenId, r.PreventAll, r.WhileTurn,
                defIndex)));
        }
    }

    /// <summary>CR 614: a resolving spell instantiates its replacement
    /// abilities as controller-anchored entries (the spell never enters the
    /// battlefield, so DetectReplacementEntry never fires for it). Plain facts
    /// before the spell's own stack->graveyard/cease move: the new shields
    /// are live for that move (608.2n last-step ordering), and with >=2
    /// covering it they stage the 616.1 choice carrying this same tail — no
    /// new tail shape, and tailConsumed stays false (zone moves never emit).
    /// Timestamp is the creation fact's own Seq (distinct, monotonic).</summary>
    private void CreateSpellShields(StackItem top, CardDefinition def)
    {
        if (def.Replacements == null) return;
        foreach (var r in def.Replacements)
        {
            int id = State.NextReplacementId;
            Append(new ReplacementCreatedEvent(0, new ReplacementEntry(
                id, top.SourceObjectId, def.Id, r.ReplacesEvent, r.Scope, r.FromZone, r.ToZone,
                r.InsteadNode, r.InsteadAmount, r.InsteadDoubles, r.InsteadTarget, r.InsteadDestination,
                r.Duration, r.WhileControlsDef, r.WhileRequiresCommander, _seq, r.InsteadAmount,
                top.ControllerIndex, r.DamageScope, r.InsteadTokenId, r.PreventAll, r.WhileTurn,
                r.Source != null ? def.Replacements.IndexOf(r) : null))); // its source filter is read there (609.7)
        }
    }

    /// <summary>CR 611.2a: a static source leaving the battlefield retires its
    /// effects. All durations (indefinite included — indefinite statics still
    /// end with their source). Replacements retire with their source the same
    /// way (614: a static replacement lasts only while its source is on the
    /// battlefield unless its duration says otherwise — none outlast exit).</summary>
    private void RetireSourceEffects(int sourceObjectId, string reason)
    {
        // D106 (400.7, 611.2a): an effect with no end on objects that have all left can never do anything again; kept, it would be read for every permanent for the rest of the game.
        foreach (var e in State.ContinuousEffects.Where(e => e.Origin == "resolution" && e.Duration == "indefinite" && e.AffectedIds is { } on && on.Contains(sourceObjectId) && !on.Any(State.Objects.ContainsKey)).ToArray())
            Append(new ContinuousRetiredEvent(0, e.Id, reason));
        foreach (var e in State.ContinuousEffects.Where(e => e.SourceObjectId == sourceObjectId && e.Origin != "resolution").ToArray())
            Append(new ContinuousRetiredEvent(0, e.Id, reason)); // 0.3.2: resolution effects don't depend on their source (611.2c)
        // Spell-anchored entries (0.2.12, explicit controller) name no
        // battlefield source to track; they end via expiry/exhaustion/
        // player-gone, never source-exit. (Stack exits never reach here anyway.)
        foreach (var e in State.ReplacementEffects.Where(e => e.SourceObjectId == sourceObjectId && e.ControllerIndex < 0).ToArray())
            Append(new ReplacementRetiredEvent(0, e.Id, reason));
    }

    /// <summary>CR 707: a copy ends when its object leaves the battlefield
    /// (a zone change is a new identity; the copy does not follow it).</summary>
    private void RetireCopyOf(int oldObjectId, string reason)
    {
        foreach (var e in State.CopyEffects.Where(e => e.ObjectId == oldObjectId).ToArray())
            Append(new CopyRetiredEvent(0, e.Id, reason));
    }

    private bool IsCombatant(int id)
    {
        var c = State.Combat;
        if (c == null) return false;
        return TokenGroups.AttackerIn(c, id) != null || c.Attackers.Any(a => a.PlaneswalkerId == id) || TokenGroups.IsBlocker(c, id);
    }

    private void DrawN(int playerIndex, int n, ReplacementTail? tail = null,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        ContinueDraws(playerIndex, n, tail ?? NoTail.Instance, excluded, depth);
    }

    private bool ControlsDef(int player, string defId)
    {
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            if (Ctl(o, StoredCtl.Conditions) != player) continue; // I23
            if (o.DefinitionId.Equals(defId, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool HasKeyword(GameObject o, string kw) => EffectHooks.HasKeyword(o, kw, State, Cards);
    /// <summary>"Can't attack", "can't block", "can't be blocked" (508.1c, 509.1b): the permanent's own word, or a rule on a group it is in now (611.2c).</summary>
    private bool Barred(GameObject o, string word) => HasKeyword(o, word) || GroupRules.Holds(o, word, State, Cards);
    private bool IsCreature(GameObject o) => EffectHooks.IsCreatureDerived(o, State, Cards);
    private int Ctl(GameObject o) => EffectHooks.DerivedController(o, State, Cards); // layer 2 (613.1b): who controls it now
    private int Ctl(GameObject o, StoredCtl group) => EffectHooks.Ctl(o, State, Cards, group); // I23 (with its ablation group)
    private List<TriggerDef> TriggersOf(GameObject o) => EffectHooks.EffectiveTriggers(o, State, Cards);
    private List<EffectHooks.ManaAbility> ManaAbilitiesOf(GameObject o) => EffectHooks.EffectiveManaAbilities(o, State, Cards); // H1
    private int Pow(GameObject o) => EffectHooks.FullPower(o, State, Cards);
    private int Tou(GameObject o) => EffectHooks.FullToughness(o, State, Cards);

    /// <summary>controlsCommander predicate: controller controls their designated commander.</summary>
    private bool ControlsCommander(int player)
        => EffectHooks.ControlsCommander(player, State, o => Ctl(o, StoredCtl.Conditions)); // I23; CZ: one reader (903.3d)

    /// <summary>0.3.25 (v0.18, 608.2h, D57): a computed amount read now through Amounts. A referenced object that left reads its
    /// last-known information from its logged move (the move event's LastKnown).</summary>
    private int AmountNow(ComputedAmount a, int controller, int sourceId, int? targetObjectId, CardDefinition? spellDef, int? x = null)
        => Amounts.Evaluate(a, new AmountContext(controller, sourceId, targetObjectId, spellDef, LastKnownFromLog, x), State, Cards);

    /// <summary>The last-known information of an object that left its zone: the LastKnown of the latest logged move of that object id.</summary>
    private LastKnownInfo? LastKnownFromLog(int oldObjectId)
    {
        for (int k = _log.Count - 1; k >= 0; k--)
            if (_log[k] is ObjectMovedZoneEvent e && e.OldObjectId == oldObjectId)
                return HiddenPrefixMove(k, e) ? null : e.LastKnown; // D67: a hidden prefix move answers nothing in a sandbox
        return null;
    }

    /// <summary>Queue a trigger (intervening-if checked at trigger time, 603.4).</summary>
    /// <summary>0.3.36 (611.2c, 613.1f): a trigger's "it gains ..." on one object: one resolution-created layer-6 entry per keyword (or
    /// one layer-7c entry for a pump), locked to that object.</summary>
    private void GrantToObject(StackItem top, CardDefinition def, AbilityEffect e, int objectId)
    {
        var kws = e.Effect == CardEffect.GrantKeyword ? (e.Keywords is { } ks ? ks : ImmutableArray.Create(e.Keyword!)) : ImmutableArray.Create<string>("");
        foreach (var kw in kws)
        {
            int seq = _seq; // 613.7b
            Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, top.SourceObjectId, def.Id,
                e.Effect == CardEffect.GrantKeyword ? "grantKeyword" : "modifyPT", e.Power, e.Toughness, e.Word, e.Duration ?? "untilEndOfTurn", null, false, seq,
                Keyword: e.Effect == CardEffect.GrantKeyword ? kw : null, Origin: "resolution", AffectedIds: ImmutableArray.Create(objectId), CreatedTurn: State.TurnNumber)));
        }
    }

    private void QueueTrigger(int controller, string defId, int sourceObjectId, string name,
        CardEffect effect, int value, int triggeringSeq, LastKnownInfo lki, string? ifControls, bool fromDelayed = false, TurnStep? delayedUntil = null, string? targetPlayer = null, bool requiresCommander = false, ManaColor? manaColor = null, SearchSpec? search = null, ComputedAmount? amount = null, AbilityEffect? pump = null, string? tokenId = null, string? targetSpec = null, bool optional = false,
        string? condition = null, int? eventPlayer = null, int? eventAmount = null, bool reflexive = false, GameState? lookBack = null, int? oncePerTurn = null, TriggerDef? ability = null, ImmutableArray<int>? cause = null)
    {
        if (ifControls != null && !ControlsDef(controller, ifControls)) return;
        if (requiresCommander && !ControlsCommander(controller)) return;
        if (condition != null && !TriggerConditionHolds(condition, controller, sourceObjectId)) return; // 0.3.37 (603.4): when it triggers
        // E9a row 8 (603.2d, INT-56): the ability has already triggered this turn, so it doesn't trigger.
        if (oncePerTurn is int k && !TestTriggerLimitIgnored && State.ActivationsThisTurn?.Contains(ActivationUse.OfTrigger(sourceObjectId, k)) == true) return;
        // 0.3.37 (v0.26, §5.2-5.3): "that player" / "that much" are stamped on the effect now (in state, I7).
        if (pump != null && (eventPlayer != null || eventAmount != null)) pump = pump with { EventPlayer = eventPlayer, EventAmount = eventAmount };
        int tid = State.NextTriggerId;
        var queued = (TriggerQueuedEvent)Append(new TriggerQueuedEvent(0, new QueuedTrigger(tid, controller, defId, sourceObjectId,
            name, effect, value, triggeringSeq, lki, delayedUntil, ifControls, fromDelayed, targetPlayer, requiresCommander, manaColor) { Search = search, Amount = amount, Pump = pump, TokenId = tokenId, TargetSpec = targetSpec, Optional = optional, Condition = condition, OncePerTurn = oncePerTurn, Chapter = ability?.Chapter ?? 0, Ability = ability == null ? null : Cards.TriggerRefOf(ability, defId), Cause = cause }));
        if (oncePerTurn != null && !TestTriggerLimitBeforeExtra) return; // INT-56: Bifur raises how many times it would trigger; its own limit still leaves one
        if (fromDelayed || reflexive || !Cards.AnyExtraTrigger) return; // E8a row 10 (603.2d): neither delayed nor reflexive triggers
        // Inside a simultaneous event the count waits for its end (CloseGroup): what enters with the source, and the enduring story, count.
        if (_group != null && !TestExtraNotAtClose) _group.Queued.Add((queued.Trigger, lookBack)); else QueueExtra(queued.Trigger, lookBack);
    }

    /// <summary>0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §6, 603.4): a v0.6 intervening-if. `controls`: the controller controls at least
    /// `atLeast` (default 1) permanents matching the selector; `is`: the ability's source is still on the battlefield and matches it. Read
    /// through the full characteristics view (I21; never inside the layer pass). The same reader at trigger time, placement and resolution.</summary>
    private bool TriggerConditionHolds(string json, int controller, int sourceId)
        => TestTriggerConditionIgnored || V06ConditionHolds(json, controller, sourceId);

    /// <summary>A v0.6 condition read now for <paramref name="controller"/> and the ability's source: intervening if (603.4) and,
    /// 0.3.38, activateIf (602.5): controls (any selector, atLeast), is, opponents (living opponents now, INT-34).</summary>
    private bool V06ConditionHolds(string json, int controller, int sourceId)
    {
        using var d = System.Text.Json.JsonDocument.Parse(json);
        var r = d.RootElement;
        string k = r.GetProperty("condition").GetString()!;
        if (k == "opponents") return ReplacementEngine.OpponentCount(controller, State) >= r.GetProperty("atLeast").GetInt32();
        if (k == "controlsCommander") return ControlsCommander(controller);
        if (k == ClassLevels.Condition) return ClassLevels.Holds(r, State.Objects.GetValueOrDefault(sourceId)); // D109 (717.2a)
        if (k == Prepared.Condition) return GraveyardCountHolds(r, controller); // D119 (603.4)
        if (k == Monarch.NoMonarch) return State.Monarch == null; // D112 (603.4)
        if (k == "firstCombatPhase") return State.CombatPhasesThisTurn <= 1; // 0.3.42 (v0.28, §5; 603.4): Genji Glove
        if (k == "step") return r.GetProperty("step").GetString() == "endOfCombat" && State.Step == TurnStep.EndOfCombat; // 0.3.42 (v0.28, §7; 602.5): Desert
        var sel = EffectHooks.ParseSelectorCached(r.GetProperty("selector").GetRawText());
        int? host = State.Objects.TryGetValue(sourceId, out var so) ? EffectHooks.HostOf(so, State)?.Id : null;
        var ctx = new SelectorContext(sourceId, controller, host);
        switch (k)
        {
            case "controls":
                int need = r.TryGetProperty("atLeast", out var al) && al.TryGetInt32(out int n) ? n : 1, have = 0;
                foreach (var id in State.Battlefield)
                    if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == controller
                        && Selectors.Matches(sel, Amounts.FullCandidate(o, State, Cards), ctx) && ++have >= need) return true;
                return false;
            case "is":
                return so != null && so.Zone == Zone.Battlefield && Selectors.Matches(sel, Amounts.FullCandidate(so, State, Cards), ctx);
            default: throw new InvalidOperationException($"condition '{k}' has no evaluator (the loader should have rejected it)");
        }
    }
    /// <summary>0.3.37 (v0.26): a triggered effect resolved by ResolveB2Effect: counters (any subject), and damage to "that player", to a
    /// chosen target, or dealt by the trigger object.</summary>
    private static bool IsB2Effect(AbilityEffect e)
        => e.Effect == CardEffect.AddCounters
           || (e.Effect == CardEffect.DestroyTargetCreature && e.Word == "chosenTarget") // 0.3.47 (v0.31): destroy target [permanent]
           || (e.Effect == CardEffect.DamageAny && (e.Word is "triggerPlayer" or "chosenTarget" or "group" || e.DamageSource != null || e.AmountFromEvent)); // 0.3.38: group (§5)

    /// <summary>0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §4-§5): one triggered effect on its subject, read now (608.2h):
    /// self (the source, if it is still that permanent, 400.7), host (the permanent the source is attached to now), triggerObject (if
    /// still that permanent), group (the permanents matching now, 611.2c-style lock at resolution), chosenTarget (rechecked above,
    /// 608.2b), triggerPlayer (the event's player). Counters: +1/+1 or hone (122.1j). Damage: the stated amount or the event's
    /// (603.2g), from the source or the trigger object (its last-known information if it left, 608.2h, 113.7a). False when it paused.</summary>
    private bool ResolveB2Effect(StackItem top, CardDefinition def, AbilityEffect e)
    {
        var tail = new ResolveTriggerTail(top.StackId, e.Effect == CardEffect.AddCounters ? SpellOutcome.Counters : SpellOutcome.AbilityDamage);
        bool OnBf(int id, out GameObject o) => State.Objects.TryGetValue(id, out o!) && o.Zone == Zone.Battlefield;
        Target? chosen = top.Targets.IsDefaultOrEmpty ? null : top.Targets[0];
        if (e.Effect == CardEffect.AddCounters)
        {
            var ids = new List<int>();
            switch (e.Word)
            {
                case "self": if (OnBf(top.SourceObjectId, out _)) ids.Add(top.SourceObjectId); break;
                case "host": if (OnBf(top.SourceObjectId, out var hs) && EffectHooks.HostOf(hs, State) is { } h) ids.Add(h.Id); break;
                case "triggerObject": if (e.TriggerObject is int to && OnBf(to, out _)) ids.Add(to); break;
                case "chosenTarget": if (chosen is { Type: TargetType.Permanent } ct && OnBf(ct.Id, out _)) ids.Add(ct.Id); break;
                case "group":
                    {
                        var gsel = EffectHooks.ParseSelectorCached(e.GroupSelector!);
                        int? gh = State.Objects.TryGetValue(top.SourceObjectId, out var gso) ? EffectHooks.HostOf(gso, State)?.Id : null;
                        var ctx = new SelectorContext(top.SourceObjectId, top.ControllerIndex, gh);
                        ids.AddRange(State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var go) && Selectors.Matches(gsel, Amounts.FullCandidate(go, State, Cards), ctx)));
                        break;
                    }
            }
            int n = e.Amount is ComputedAmount ca ? AmountNow(ca, top.ControllerIndex, top.SourceObjectId, null, null) : e.Value;
            if (n > 0)
                foreach (var id in ids)
                {
                    var o = State.Objects[id];
                    Append(NamedCounters.Changed(o, e.CounterKind ?? "p1p1", Numbers.Add(NamedCounters.CountOf(o, e.CounterKind ?? "p1p1"), n)));
                }
            return RunTail(tail, null);
        }
        if (e.Effect == CardEffect.DestroyTargetCreature)
        {
            // 0.3.47 (v0.31, E6a; 701.8a, 702.12b): the chosen target, rechecked by the caller (608.2b); indestructible permanents are not
            // destroyed. The move is routed (I6) and may pause; the tail runs after it.
            var dtail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
            if (chosen is { Type: TargetType.Permanent } dct && OnBf(dct.Id, out var dobj) && !HasKeyword(dobj, Keywords.Indestructible))
            {
                MoveZone(dct.Id, Zone.Graveyard, top.StackId, "destroyed", tail: dtail);
                return !Paused();
            }
            return RunTail(dtail, null);
        }
        // Damage.
        int amount = e.AmountFromEvent ? e.EventAmount ?? 0 : e.Amount is ComputedAmount da
            ? AmountNow(da, top.ControllerIndex, top.SourceObjectId, da.Ref == "triggerObject" ? e.TriggerObject : null, null) : e.Value; // 0.3.42 (§10): "its power"
        int src = e.DamageSource == "triggerObject" && e.TriggerObject is int dso ? dso : top.SourceObjectId;
        LastKnownInfo? lki = OnBf(src, out _) ? null : (LastKnownFromLog(src) ?? (src == top.SourceObjectId ? FallbackLKI(def.Id, top.ControllerIndex) : null));
        if (lki == null && !OnBf(src, out _)) return RunTail(tail, null);
        if (e.Word == "group") return amount <= 0 ? RunTail(tail, null) : DamageEachPermanent(src, top.ControllerIndex, amount, e.GroupSelector!, top.StackId, tail); // 0.3.38 (§5)
        int? rp = null, ro = null;
        if (e.Word == "triggerPlayer") rp = e.EventPlayer;
        else if (chosen is { } c) { if (c.Type == TargetType.Player) rp = c.Id; else ro = c.Id; }
        if ((rp == null && ro == null) || (rp is int p && !State.Players[p].IsAlive) || (ro is int r && !OnBf(r, out _)) || amount <= 0) return RunTail(tail, null);
        return DealAbilityDamage(src, top.ControllerIndex, amount, rp, ro, top.StackId, lki, tail);
    }

    /// <summary>0.3.42 (v0.28, walkthrough 2026-12-17 §10; 701.3a-c, 301.5c, 608.2b, 603.12, 603.12a): Thorin, Mountain-king. The targets are
    /// the Equipment, then the creature last. Each is rechecked; if every one is illegal the ability does nothing (608.2b). If the creature
    /// is legal, each legal Equipment is attached to it through the one attach writer (I20); one already attached to it, or one 301.5c
    /// forbids, isn't attached this way (701.3b). If one or more became attached this way, the reflexive trigger triggers now and is queued
    /// in state (I7) with that creature as its trigger object; its target is chosen as it is put on the stack (603.3d).</summary>
    private void ResolveAttachManyThenReflexive(StackItem top, CardDefinition def, AbilityEffect e, string groupSpec)
    {
        var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
        if (top.Targets.IsDefaultOrEmpty) { RunTail(tail, null); return; }
        var hostT = top.Targets[^1];
        var equipment = top.Targets.RemoveAt(top.Targets.Length - 1);
        var gsel = ParseTargetSpec(groupSpec);
        var hsel = ParseTargetSpec(top.TargetSpec!);
        bool recheck = (TestTriggerTargetAblation & TriggerTargetAblation.NoResolutionRecheck) == 0;
        bool hostOk = !recheck || TriggerTargetLegal(hsel, hostT, top.ControllerIndex, top.SourceObjectId);
        var legalEq = equipment.Where(t => !recheck || TriggerTargetLegal(gsel, t, top.ControllerIndex, top.SourceObjectId)).ToList();
        if (!hostOk && legalEq.Count == 0)
        {
            Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
            return;
        }
        int attached = 0;
        if (hostOk && State.Objects.TryGetValue(hostT.Id, out var host0) && host0.Zone == Zone.Battlefield)
            foreach (var t in legalEq)
            {
                if (!State.Objects.TryGetValue(t.Id, out var eq0) || eq0.Zone != Zone.Battlefield) continue;
                bool before = EffectHooks.HostOf(eq0, State)?.Id == hostT.Id;
                ResolveAttach(t.Id, State.Objects[hostT.Id], top.StackId);
                if (!before && State.Objects.TryGetValue(t.Id, out var eq1) && EffectHooks.HostOf(eq1, State)?.Id == hostT.Id) attached++;
            }
        if (attached >= 1 && e.Reflexive is AbilityEffect r && (TestThorinAblation & ThorinAblation.NoReflexive) == 0)
            QueueReflexive(top.ControllerIndex, def, top.SourceObjectId, r, hostT.Id, _log[^1].Seq, e.ReflexiveTargetSpec); // 603.12 (E8b W3)
        RunTail(tail, null);
    }

    /// <summary>TEST-ONLY ablations (0.3.42, Batch4ThorinTests).</summary>
    [Flags] internal enum ThorinAblation { None = 0, NoReflexive = 1 }
    internal static ThorinAblation TestThorinAblation { get; set; }

    /// <summary>TEST-ONLY ablation (0.3.37): v0.6 intervening-if conditions always hold.</summary>
    internal static bool TestTriggerConditionIgnored { get; set; } // W1: a property, as CS0649 flags the never-set field in the single-assembly build (report finding)
    /// <summary>TEST-ONLY ablation (0.3.37, ruling 6233943 ablation list): the condition is not rechecked on resolution.</summary>
    internal static bool TestTriggerConditionNoRecheck;

    /// <summary>Zone-change trigger detection, read from the LOGGED move event (replay never runs this).
    /// Ability view is the layer-6 effective list (Humility silences dies-triggers):
    /// evaluated for a battlefield probe of the departed object (LastKnown
    /// controller + identity), since the object itself has left the zone.
    /// ETB instead reads the ENTERING object: a Clone entering as a copy fires
    /// the copied box's triggers under the copied name, not its own printed box.</summary>
    private enum EnterMode { All, SkipEnter, EnterOnly }

    private void DetectZoneTriggers(ObjectMovedZoneEvent mv, EnterMode mode = EnterMode.All)
    {
        if (!Cards.TryGet(mv.LastKnown.DefinitionId, out var def) || def == null) return;
        var probe = new GameObject(mv.OldObjectId, mv.LastKnown.DefinitionId,
            mv.LastKnown.ControllerIndex, mv.LastKnown.ControllerIndex, Zone.Battlefield);
        if (mv.FromZone == Zone.Battlefield && LeaverView(mv)?.Objects.GetValueOrDefault(mv.OldObjectId)?.ChosenWord is { } word) probe = probe with { ChosenWord = word }; // D99 (607.2m): its chosen ability, as it last existed
        GameObject selfProbe = probe;
        CardDefinition selfDef = def;
        var view = State;
        // 603.10a with 704.3 (D1 Part C): a batch member's leaves/dies abilities are looked back at as of S0, the state the
        // simultaneous event began from; an earlier member's departure (e.g. a removeAllAbilities source) does not change them.
        if (_sbaBatch != null && (TestSbaAblation & SbaAblation.NoTriggerLookBack) == 0 && _sbaBatch.Members.Contains(mv.OldObjectId)
            && mv.FromZone == Zone.Battlefield && mv.NewObject.Zone != Zone.Battlefield
            && _sbaBatch.S0.Objects.TryGetValue(mv.OldObjectId, out var o0))
        { selfProbe = o0; view = _sbaBatch.S0; }
        else if (mv.FromZone == Zone.Battlefield && mv.NewObject.Zone != Zone.Battlefield && GroupLookBack(mv.OldObjectId) is { } g0)
        { selfProbe = g0.Objects[mv.OldObjectId]; view = g0; } // E1 (INT-4): one destroyAll is one event, so its members look back to S0 too
        else if (mv.FromZone == Zone.Battlefield && mv.NewObject.Zone != Zone.Battlefield && (TestWatcherAblation & WatcherAblation.LoneLeaverReadAfter) == 0 && (TestSbaAblation & SbaAblation.NoTriggerLookBack) == 0 && LeaverView(mv) is { } last && last.Objects.TryGetValue(mv.OldObjectId, out var lone))
        { selfProbe = lone; view = last; } // 603.10a: one that leaves alone looks back too: what gave it the ability (Infernal Scarring) no longer does once it has left
        if (mv.NewObject.Zone == Zone.Battlefield
            && State.Objects.TryGetValue(mv.NewObject.Id, out var entered)
            && EffectHooks.TryEffectiveDef(entered, State, Cards, out var edef) && edef != null)
        { selfProbe = entered; selfDef = edef; }
        foreach (var tr in EffectHooks.EffectiveTriggers(selfProbe, view, Cards))
        {
            if (tr.Source != null) continue; // E1: watcher abilities are detected per group (EngineWatchers)
            // 0.3.26 (603.2c): an ability with several events triggers at most once for this one move (the first of its events it matches).
            TriggerEvent? hit = null;
            foreach (var ev in tr.AllEvents())
            {
                bool fire = ev switch
                {
                    TriggerEvent.EntersBattlefield => mv.NewObject.Zone == Zone.Battlefield,
                    TriggerEvent.Dies => mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard,
                    TriggerEvent.LeavesBattlefield => mv.FromZone == Zone.Battlefield && mv.NewObject.Zone != Zone.Battlefield,
                    _ => false,
                };
                if (fire) { hit = ev; break; }
            }
            if (hit is not TriggerEvent fired) continue;
            bool isEnter = fired == TriggerEvent.EntersBattlefield;
            if (isEnter ? mode == EnterMode.SkipEnter : mode == EnterMode.EnterOnly) continue; // J A2: a batch queues enters at its end
            // 0.3.37 (v0.26, §2.5; 603.6a): "if it entered untapped": read on the entered permanent after the event (an entry
            // replacement that tapped it is applied). Ablation EnterTappedTriggers is separate (becomesTapped).
            if (isEnter && tr.EnterState is string es && (TestB2Ablation & B2Ablation.EnteredIgnored) == 0 && !(State.Objects.TryGetValue(mv.NewObject.Id, out var eso) && eso.Zone == Zone.Battlefield && eso.Tapped == (es == "tapped"))) continue;
            int controller = isEnter ? (State.Objects.TryGetValue(mv.NewObject.Id, out var nob) ? Ctl(nob, StoredCtl.Triggers) : mv.LastKnown.ControllerIndex) : LeaverController(mv); // I23
            var named = isEnter ? selfDef : def;
            string what = fired == TriggerEvent.EntersBattlefield ? "ETB"
                : fired == TriggerEvent.Dies ? "dies" : "leaves";
            // An enters trigger's source is the permanent that entered (the new object, 400.7), not the object it was before the
            // move: "it deals 1 damage" is dealt by the permanent, so its damage triggers and keywords apply (0.3.8 fix). Leaves
            // triggers keep the departed object and its LKI (113.7a).
            int srcId = isEnter && State.Objects.ContainsKey(mv.NewObject.Id) ? mv.NewObject.Id : mv.OldObjectId;
            var srcLki = srcId == mv.NewObject.Id ? EffectHooks.LastKnownOf(State.Objects[srcId], State, Cards) : mv.LastKnown;
            QueueTrigger(controller, named.Id, srcId, $"{named.Name} {what}",
                tr.Effect, tr.EffectValue, mv.Seq, srcLki, tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: isEnter ? tr.Pump : StampLeftHost(tr.Pump, mv), tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, lookBack: isEnter ? null : LeaverView(mv), ability: tr);
        }
        if (mv.NewObject.Zone == Zone.Battlefield && mode != EnterMode.SkipEnter) DetectChapters(mv.NewObject.Id, 0, mv.Seq); // D118 (715.3a): the lore counters it entered with
    }

    /// <summary>The state a departing object's own triggers look back at (603.10a): S0 of its batch or group, else the state just before its move.</summary>
    private GameState? LeaverView(ObjectMovedZoneEvent mv)
        => _sbaBatch != null && _sbaBatch.Members.Contains(mv.OldObjectId) ? _sbaBatch.S0
            : GroupLookBack(mv.OldObjectId) ?? (_preMove.Seq == mv.Seq ? _preMove.S0 : null);

    /// <summary>603.3a (ruling b40c0c9): a leaves/dies trigger of the departing object itself is controlled by whoever controlled
    /// it immediately before the event, as the layers derive it (a gainControl effect is a layer-2 entry), not its stored
    /// controller. Read from the look-back state: S0 of its SBA batch or destroyAll group, else the state just before its move.</summary>
    private int LeaverController(ObjectMovedZoneEvent mv)
    {
        GameState? s0 = LeaverView(mv);
        if (s0 != null && s0.Objects.TryGetValue(mv.OldObjectId, out var o0))
            return (TestWatcherAblation & WatcherAblation.StoredSelfLeaveController) != 0 ? EffectHooks.StoredForAblation(o0) : EffectHooks.DerivedController(o0, s0, Cards);
        return mv.LastKnown.ControllerIndex; // LKI: derived at construction (I23)
    }

    /// <summary>Token ETB detection (copy-tokens carry a copied box that may
    /// have ETB triggers; loader-generated plain tokens have no abilities, so
    /// this is a no-op for them — behavior-neutral for existing cards).
    /// Reads the EFFECTIVE def (the copy fires its copied ETBs, like Clone).</summary>
    private void DetectTokenEntryTriggers(GameObject entered, int enterSeq)
    {
        if (!EffectHooks.TryEffectiveDef(entered, State, Cards, out var edef) || edef == null) return;
        foreach (var tr in EffectHooks.EffectiveTriggers(entered, State, Cards))
        {
            if (tr.Source != null) continue; // E1: watcher abilities are detected per group (EngineWatchers)
            if (!tr.On(TriggerEvent.EntersBattlefield)) continue;
            if (tr.EnterState is string es && (TestB2Ablation & B2Ablation.EnteredIgnored) == 0 && entered.Tapped != (es == "tapped")) continue; // 0.3.37 (§2.5)
            QueueTrigger(Ctl(entered, StoredCtl.Triggers), edef.Id, entered.Id, $"{edef.Name} ETB", // I23
                tr.Effect, tr.EffectValue, enterSeq, EffectHooks.LastKnownOf(entered, State, Cards),
                tr.IfControls, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
        }
        DetectChapters(entered.Id, 0, enterSeq); // D118
    }

    private void DetectDrawTriggers(int player, int drawSeq)
    {
        foreach (var id in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            int ctl = Ctl(o, StoredCtl.Triggers); // I23: the ability's controller (603.3a)
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
            {
                if (tr.Source != null) continue; // E1: watcher abilities are detected per group (EngineWatchers)
                if (tr.Event != TriggerEvent.Draw) continue;
                // C0 F3: "whenever you draw" (self/you) vs "whenever a player draws" (each). Pre-fix, each was read as you.
                bool hit = (TestCAblation & CAblation.DropStepScope) != 0 ? ctl == player : tr.Scope == "each" || ctl == player;
                if (!hit) continue;
                QueueTrigger(ctl, def.Id, id, $"{def.Name} draw",
                    tr.Effect, tr.EffectValue, drawSeq, EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
            }
        }
    }

    // ============ decision handlers ============

    private SubmitResult SubmitMulligan(MulliganRequest req, MulliganResponse resp)
    {
        var p = State.Players[req.PlayerIndex];
        if (State.Mulligan is null) return SubmitResult.Fail("Mulligan phase is over.");
        if (resp.Keep)
        {
            Append(new MulliganKeptEvent(0, req.PlayerIndex));
        }
        else
        {
            if (p.Hand.IsEmpty) return SubmitResult.Fail("Cannot mulligan with an empty hand.");
            Append(new MulliganTakenEvent(0, req.PlayerIndex));
            foreach (var hid in State.Players[req.PlayerIndex].Hand.ToArray())
            {
                MoveZone(hid, Zone.Library, null, "mulligan shuffle back");
                if (Paused()) return SubmitResult.Success(); // unreachable pre-game (no permanents); resume runs no tail
            }
            ShufflePlayer(req.PlayerIndex);
            DrawN(req.PlayerIndex, 7); // London (103.4): always 7, then bottom N
            if (Paused()) return SubmitResult.Success(); // unreachable pre-game; remainder carries NoTail
        }
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult SubmitBottom(BottomCardsRequest req, BottomCardsResponse resp)
    {
        if (resp.CardObjectIdsToBottom.Length != req.CountToBottom)
            return SubmitResult.Fail($"Must bottom exactly {req.CountToBottom} cards (chose {resp.CardObjectIdsToBottom.Length}).");
        var hand = State.Players[req.PlayerIndex].Hand.ToHashSet();
        foreach (var id in resp.CardObjectIdsToBottom)
            if (!hand.Contains(id)) return SubmitResult.Fail($"Card object {id} is not in your hand.");
        if (resp.CardObjectIdsToBottom.Distinct().Count() != resp.CardObjectIdsToBottom.Length)
            return SubmitResult.Fail("Duplicate cards selected.");
        var bottomIds = resp.CardObjectIdsToBottom;
        for (int i = 0; i < bottomIds.Length; i++)
        {
            MoveZone(bottomIds[i], Zone.Library, null, "London mulligan bottom");
            if (Paused())
            {
                var rest = bottomIds.Skip(i + 1)
                    .Select(id => new MoveIntent(id, Zone.Library, null, "London mulligan bottom", null, false, false, null))
                    .ToImmutableArray();
                _pendingReplacement!.SetRemainder(new MoveListRemainder(rest, NoTail.Instance));
                return SubmitResult.Success();
            }
        }
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult SubmitPriority(PriorityActionRequest req, PriorityActionResponse resp)
    {
        if (resp.Action == PriorityActionType.ProposeLoop) return SubmitProposeLoop(req, resp); // D126 (733.2a)
        if (req.MustAct && resp.Action == PriorityActionType.Pass) return SubmitResult.Fail(MustActRefusal); // D126 (733.2c)
        if (resp.Action != PriorityActionType.Pass)
        {
            var avail = req.Available.FirstOrDefault(a => a.Type == resp.Action && a.CardObjectId == resp.CardObjectId && a.AbilityIndex == resp.AbilityIndex);
            if (avail == null)
            {
                // 0.3.32 (ruling f6653ff item 2): an action not on offer, naming an object the seat may not see (another seat's hand,
                // any library, no such object), gets one generic message, built without looking the object up: the reasons below
                // name the card or read its definition, and stepping through ids would read hidden cards.
                if (!VisibleTo(req.PlayerIndex, resp.CardObjectId) && (TestViewAblation & ViewAblation.NamedHiddenRejection) == 0)
                    return SubmitResult.Fail(HiddenRejection(resp.Action, resp.CardObjectId));
                if (resp.Action == PriorityActionType.ActivateAbility)
                    return SubmitResult.Fail(ActivationRefusal(req.PlayerIndex, resp.CardObjectId, resp.AbilityIndex) // 0.3.40 (D75): BeginActivation's text
                        ?? $"Ability #{resp.AbilityIndex} of {resp.CardObjectId}: no legal target you could pay for (602.2).");
                if (resp.Action == PriorityActionType.PlayLand)
                {
                    string? why = ValidatePlayLand(req.PlayerIndex, resp.CardObjectId);
                    if (why != null) return SubmitResult.Fail(why);
                }
                if (resp.Action == PriorityActionType.CastSpell)
                {
                    if (State.Objects.TryGetValue(resp.CardObjectId, out var ho2))
                    {
                        try
                        {
                            var d2 = Cards.Get(ho2.DefinitionId);
                            if (!MayCastNow(req.PlayerIndex, d2))
                                return SubmitResult.Fail($"{d2.Name} cannot be cast now: sorcery speed requires your main phase with an empty stack (307.1).");
                            if (CastProhibited(req.PlayerIndex) is string cp2) return SubmitResult.Fail($"{d2.Name} can't be cast: {cp2}"); // 0.3.42 (§4)
                            if (d2.NeedsTargets && LegalTargetOptions(d2, req.PlayerIndex).IsEmpty)
                                return SubmitResult.Fail($"{d2.Name} needs a legal target but none exist; cannot cast (601.2).");
                            if (!SpellDiscardPayable(req.PlayerIndex, d2, resp.CardObjectId)) // 0.3.48: BeginCast's text (601.2h)
                                return SubmitResult.Fail(SpellDiscardRefusal(req.PlayerIndex, d2, resp.CardObjectId));
                        }
                        catch { }
                    }
                }
                return SubmitResult.Fail(HiddenRejection(resp.Action, resp.CardObjectId));
            }
        }
        switch (resp.Action)
        {
            case PriorityActionType.Pass:
                Append(new PriorityPassedEvent(0, req.PlayerIndex));
                Pending = null;
                AutoAdvance();
                return SubmitResult.Success();
            case PriorityActionType.PlayLand:
                return PlayLand(req, resp.CardObjectId);
            case PriorityActionType.ActivateManaAbility:
                return ActivateMana(req, resp.CardObjectId, resp.AbilityIndex);
            case PriorityActionType.CastSpell:
                return BeginCast(req, resp.CardObjectId);
            case PriorityActionType.CastAdventure:
                return BeginCast(req, resp.CardObjectId, asAdventure: true);
            case PriorityActionType.ActivateAbility:
                return BeginActivation(req, resp.CardObjectId, resp.AbilityIndex);
            default:
                return SubmitResult.Fail($"Unknown action {resp.Action}.");
        }
    }

    /// <summary>The one generic rejection for an action not on offer (0.3.32: also every hidden id's, ruling f6653ff item 2). It
    /// depends only on the action and the id the caller sent.</summary>
    private static string HiddenRejection(PriorityActionType action, int id)
        => $"Illegal action {action} for card {id}: not available now (wrong step, tapped, or already used).";

    private SubmitResult PlayLand(PriorityActionRequest req, int cardObjectId)
    {
        string? err = ValidatePlayLand(req.PlayerIndex, cardObjectId);
        if (err != null) return SubmitResult.Fail(err);
        var def = Cards.Get(State.Objects[cardObjectId].DefinitionId);
        // Land play routes through the replacement hook: a skip leaves the
        // land where it was (no land-play credit spent), a rewrite off the
        // battlefield likewise plays nothing (no LandPlayedEvent either way).
        // The tail (maybe-LandPlayed + priority reset) runs inside MoveZone on
        // the fast path and at resume on pause.
        MoveZone(cardObjectId, Zone.Battlefield, null, "land play", req.PlayerIndex, false, // C1: enters tapped = a self entry
            tail: new PlayLandTail(req.PlayerIndex));
        if (Paused()) return SubmitResult.Success(); // resume completes the tail
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>H1 (0.3.15): `abilityIndex` names one of `EffectiveManaAbilities`, read fresh at submission (I18); out of
    /// range is a rejection (I15). A two-type land (Plateau) has two abilities (305.6): the player activates one.</summary>
    private SubmitResult ActivateMana(PriorityActionRequest req, int cardObjectId, int abilityIndex)
    {
        if (!State.Objects.TryGetValue(cardObjectId, out var o))
            return SubmitResult.Fail($"Permanent {cardObjectId} does not exist.");
        if (o.Zone != Zone.Battlefield) return SubmitResult.Fail($"Card {cardObjectId} is not on the battlefield.");
        if (Ctl(o, StoredCtl.Actions) != req.PlayerIndex) return SubmitResult.Fail($"You do not control permanent {cardObjectId}."); // I23 (605.3a)
        if (o.Tapped) return SubmitResult.Fail($"Permanent {cardObjectId} is already tapped.");
        var def = Cards.Get(o.DefinitionId);
        if (ManaTapSick(o)) return SubmitResult.Fail($"{def.Name} has summoning sickness (302.6, 602.5a).");
        var abilities = ManaAbilitiesOf(o);
        if (abilities.Count == 0) return SubmitResult.Fail($"{def.Name} has no mana ability.");
        if (abilityIndex < 0 || abilityIndex >= abilities.Count)
            return SubmitResult.Fail($"{def.Name} has no mana ability #{abilityIndex} (it has {abilities.Count}).");
        Append(new ObjectTappedEvent(0, cardObjectId, true));
        Append(new ManaAddedEvent(0, req.PlayerIndex, abilities[abilityIndex].Color, 1));
        Append(new PriorityResetEvent(0, req.PlayerIndex));
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult BeginCast(PriorityActionRequest req, int handCardId, bool asAdventure = false)
    {
        if (!State.Objects.TryGetValue(handCardId, out var ho))
            return SubmitResult.Fail($"Card {handCardId} does not exist.");
        var pl = State.Players[req.PlayerIndex];
        // 716.3d, 601.3: from exile only with this player's permission; as an Adventure only if they may play the card (D99, 701.18b).
        bool fromExile = (State.Exile.Contains(handCardId) || TopSeenBy(req.PlayerIndex) == handCardId) && PlayableOutsideHand(req.PlayerIndex, handCardId) is var may && (asAdventure ? may.Adventure : may.Spell);
        // 0.3.42 (§6, 601.3): or from a graveyard, with this player's permission (Norika); never as an Adventure.
        bool fromGraveyard = !asAdventure && (GraveyardCastAllowed(handCardId, req.PlayerIndex) || FlashbackOf(handCardId, req.PlayerIndex) != null); // or by its flashback (702.34a)
        // CZ (903.8): a commander its owner owns, from the command zone (never as an Adventure: not in this slice).
        bool fromCommand = !asAdventure && State.Command.Contains(handCardId) && ho.CommanderKey != null && ho.OwnerIndex == req.PlayerIndex;
        if (State.Command.Contains(handCardId) && !fromCommand)
            return SubmitResult.Fail($"Card {handCardId} is in the command zone but is not a commander you own (903.8).");
        if (!pl.Hand.Contains(handCardId) && !fromExile && !fromCommand && !fromGraveyard) return SubmitResult.Fail($"Card {handCardId} is not in your hand.");
        CardDefinition def;
        try { def = Cards.Get(ho.DefinitionId); }
        catch { return SubmitResult.Fail($"Unknown card {ho.DefinitionId}."); }
        if (asAdventure)
        {
            // 716.3a: only the alternative characteristics are evaluated (cost, timing, targets).
            if (def.AdventureId is not string advId || !Cards.TryGet(advId, out var adv) || adv == null)
                return SubmitResult.Fail($"{def.Name} has no Adventure (716.3).");
            def = adv;
        }
        if (!def.Supported)
            return SubmitResult.Fail($"{def.Name} is not supported by engine {EngineVersion.Current}: {def.UnsupportedReason}.");
        if (def.IsLand) return SubmitResult.Fail($"{def.Name} is a land: play via PlayLand, not cast (116.2a).");
        if (!MayCastNow(req.PlayerIndex, def))
            return SubmitResult.Fail($"{def.Name} cannot be cast now: sorcery speed requires your main phase with an empty stack (307.1).");
        if (CastProhibited(req.PlayerIndex) is string cpw) return SubmitResult.Fail($"{def.Name} can't be cast: {cpw}"); // 0.3.42 (§4; 101.2, I15)
        var ways = WaysToCast(req.PlayerIndex, handCardId, def); // D101: each way with its own targets and price
        if (!ways.Any(w => HasLegalTargets(AsCast(def, w.Kind), req.PlayerIndex))) // 0.3.49: "any number" may be zero (601.2c); 700.2a: enough modes that can be chosen
            return SubmitResult.Fail($"{def.Name} needs a legal target but none exist; cannot cast (601.2).");
        if (!SpellDiscardPayable(req.PlayerIndex, def, handCardId)) // 0.3.48 (D83; 601.2h, I15): nothing staged, this request stays pending
            return SubmitResult.Fail(SpellDiscardRefusal(req.PlayerIndex, def, handCardId));
        // 0.3.40 (D75; ruling d4d8d32-treasure-cancel item 5, 601.2h, 734.1, I15): refuse a cast nothing can pay for, with nothing
        // staged and this priority request still pending. The untargeted total (the offer's price) is a lower bound of every
        // target's total unless a target-dependent reduction applies (ruling 0848ff3 Q2); then the chosen target is checked.
        _cast = null; // E9a: no answer yet
        if ((TestTreasureAblation & TreasureAblation.NoRefusal) == 0
            && ways.All(w => WhyNotWay(req.PlayerIndex, handCardId, def, w) != null))
        {
            if (ways.FirstOrDefault(w => WhyNotWay(req.PlayerIndex, handCardId, def, w, priced: false) == null) is not { } way)
                return SubmitResult.Fail($"{def.Name} can't be cast now: {string.Join("; ", ways.Select(w => $"{w.Kind}: {WhyNotWay(req.PlayerIndex, handCardId, def, w, priced: false)}"))}.");
            var startCost = WayTotal(req.PlayerIndex, handCardId, def, way.Kind);
            CastAffordable(req.PlayerIndex, def, startCost, out var refPool, out var refSources);
            return SubmitResult.Fail(CantPayMessage($"cast {def.Name}", startCost, refPool, refSources));
        }
        _cast = new PendingCast(handCardId, def.Id, ImmutableArray<Target>.Empty, false) { EntersWith = fromGraveyard && !GraveyardPermission(handCardId, req.PlayerIndex) && GraveyardStaticAllows(handCardId, req.PlayerIndex) ? GraveyardStatic.Counter : null }; // D113
        return ContinueCastChoices(req.PlayerIndex, handCardId, def); // 601.2b: modes, the way to pay (E9a), the gift; then the targets
    }

    /// <summary>601.2c on: the targets, then the costs. <paramref name="way"/>: the answered alternative cost (E9a), null when none was asked.</summary>
    private SubmitResult ChooseCastTargets(int player, int handCardId, CardDefinition def, string? way)
    {
        if (AsCast(def, way).NeedsTargets) // 702.96a: an overloaded spell has none
        {
            var options = LegalTargetOptions(def, player);
            _cast = _cast! with { Alternative = way };
            var (least, most) = TargetRange(def, options.Length, _cast.X);
            if (def.UpToTargets != null && most == 0) { _cast = _cast with { HasTargets = true }; return ContinueCastCosts(player, handCardId, def, ImmutableArray<Target>.Empty); } // "up to X" of nothing: no choice to make
            Pending = new TargetSelectionRequest(NextReq(), player, handCardId, def.Id, def.TargetType, options)
                { Cancelable = true, Min = def.AnyNumberOfTargets ? least : null, Max = def.AnyNumberOfTargets ? most : null }; // 0.3.49 (D84)
            return SubmitResult.Success();
        }
        else
        {
            _cast = _cast! with { Alternative = way, HasTargets = true };
            return ContinueCastCosts(player, handCardId, def, ImmutableArray<Target>.Empty);
        }
    }

    private SubmitResult SubmitTargets(TargetSelectionRequest req, TargetSelectionResponse resp)
    {
        if (_cast == null || _cast.HandCardId != req.HandCardId)
            return SubmitResult.Fail("No matching cast in progress (stale target request).");
        var def = Cards.Get(req.DefinitionId);
        if (req.Mode != null) return SubmitModeTargets(req, resp, def); // 700.2c
        if (def.AnyNumberOfTargets) // 0.3.49 (D84; 601.2c, 115.3): any number, each object chosen once
        {
            if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail($"{def.Name}: the same target can't be chosen twice (115.3).");
            if (resp.Targets.Length > req.Max) return SubmitResult.Fail($"{def.Name} takes at most {req.Max} target(s).");
        }
        else if (resp.Targets.Length != def.TargetsRequired)
            return SubmitResult.Fail($"{def.Name} needs exactly {def.TargetsRequired} target(s).");
        foreach (var t in resp.Targets)
        {
            string? terr = ValidateTarget(def, t, req.PlayerIndex);
            if (terr != null) return SubmitResult.Fail(terr);
        }
        // 0.3.40 (D75; ruling 0848ff3 Q1): a target that raises the total past what can be made is refused (I15): nothing is
        // appended and this request stays pending (cancelable); the player picks another target or cancels.
        if ((TestTreasureAblation & TreasureAblation.NoRefusal) == 0
            && TotalCastCost(def, resp.Targets, req.PlayerIndex, req.HandCardId) is var tCost
            && !CastAffordable(req.PlayerIndex, def, tCost, out var tPool, out var tSources))
            return SubmitResult.Fail(CantPayMessage($"cast {def.Name} targeting {TargetsText(resp.Targets)}", tCost, tPool, tSources));
        _cast = _cast with { Targets = resp.Targets, HasTargets = true };
        return ContinueCastCosts(req.PlayerIndex, req.HandCardId, def, resp.Targets);
    }

    /// <summary>Answer a staged copy-target choice (CR 707.10b): the exact
    /// target set for the COPIED def (not the Twincast def), each legal for
    /// the copy controller. Rejection commits nothing (propose staged inputs
    /// only: no Seq consumed, nothing logged); success commits the
    /// SpellCopiedEvent with the chosen targets, then runs the resolving
    /// spell's cease + tail exactly once.</summary>
    private SubmitResult SubmitChooseCopyTargets(ChooseCopyTargetsRequest req, ChooseCopyTargetsResponse resp)
    {
        var st = _pendingCopyChoice;
        if (st == null || st.RequestId != req.RequestId)
            return SubmitResult.Fail($"Stale copy-target choice {resp.RequestId}; current is {(st == null ? "none" : st.RequestId.ToString())}.");
        if (req.SourceStackId != st.CopiedStackId)
            return SubmitResult.Fail($"Copy-target choice cites spell #{req.SourceStackId}; staged choice is for #{st.CopiedStackId}.");
        if (st.Kind != StackCopies.Ask.SpellCopies) return SubmitNewTargets(st, resp); // D116
        if (!Cards.TryGet(st.CopiedDefinitionId, out var copiedDef) || copiedDef == null)
            return SubmitResult.Fail($"Unknown copied spell {st.CopiedDefinitionId}.");
        if (req.Mode != null) return State.Stack.FirstOrDefault(i => i.StackId == st.CopiedStackId && i.Kind == StackItemKind.Spell) is { } mst ? SubmitModalCopyTargets(st, resp, mst)
            : SubmitResult.Fail($"Copied spell (stack #{st.CopiedStackId}) is no longer on the stack.");
        // F4 (ruling 2d60a72, INT-13): an empty answer means "keep all the copied spell's targets" (115.7d, 707.10c: they may stay
        // even if illegal; the copy then fails to resolve normally, 608.2b). Only that answer skips validation.
        bool keep = resp.Targets.IsEmpty && (TestBAblation & BAblation.CopyKeepRejected) == 0;
        if (!keep)
        {
            if (resp.Targets.Length != (req.Count ?? copiedDef.TargetsRequired))
                return SubmitResult.Fail($"The copy needs exactly {req.Count ?? copiedDef.TargetsRequired} target(s).");
            if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail("The same target can't be chosen twice (115.3).");
            foreach (var t in resp.Targets)
            {
                string? terr = ValidateTarget(copiedDef, t, req.PlayerIndex);
                if (terr != null) return SubmitResult.Fail(terr);
            }
        }
        StackItem? tst = null;
        foreach (var item in State.Stack)
            if (item.StackId == st.CopiedStackId && item.Kind == StackItemKind.Spell) tst = item;
        if (tst == null)
            return SubmitResult.Fail($"Copied spell (stack #{st.CopiedStackId}) is no longer on the stack.");
        Pending = null;
        CommitStagedCopy(st, tst, keep ? tst.Targets : resp.Targets);
        if (Paused()) return SubmitResult.Success(); // nested 616.1 staged; resume continues
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>Commit a staged copy choice (707.10b/c): the SpellCopiedEvent with <paramref name="targets"/>, then the
    /// resolving copy spell's cease + tail exactly once. Shared by a chosen answer, the keep answer (F4) and a leave that
    /// leaves fewer options than the copy needs (F1). The caller clears Pending.</summary>
    private void CommitStagedCopy(PendingCopyChoice st, StackItem tst, ImmutableArray<Target> targets)
    {
        _pendingCopyChoice = null;
        AppendSpellCopy(st.PlayerIndex, tst, targets, st.ByMode);
        MoveSpellToGraveyardOrCeasePausable(st.TwincastSourceObjectId, st.TwincastStackId, "spell resolved", st.Tail);
    }

    /// <summary>Total cost to cast (601.2f): one function, `Costs.SpellTotal` (D53).</summary>
    private ManaCost TotalCastCost(CardDefinition def, ImmutableArray<Target> targets, int caster, int cardId, int? x = null)
        => Costs.SpellTotal(State, Cards, caster, def, targets,
            (TestCzAblation & CzAblation.PerObjectCount) != 0 && CommanderKeyIfInCommandZone(cardId) != cardId ? (CommanderKeyIfInCommandZone(cardId) is null ? null : -1)
            : CommanderKeyIfInCommandZone(cardId), cardId,
            _cast is { Alternative: { } way } pc && pc.HandCardId == cardId ? way : FreeSpell(caster, def) ? Ways.Free : null, x ?? (_cast is { } xc && xc.HandCardId == cardId ? xc.X ?? 0 : 0)); // D96: the chosen X, 0 before it is asked // E9a: before the answer, the cheapest allowed way

    /// <summary>CZ (903.8): the commander key of a card being cast from the command zone (null otherwise).</summary>
    private int? CommanderKeyIfInCommandZone(int cardId)
        => State.Command.Contains(cardId) && State.Objects.TryGetValue(cardId, out var o) ? o.CommanderKey : null;

    private SubmitResult RequestManaPayment(int playerIndex, int handCardId, CardDefinition def, ImmutableArray<Target> targets)
    {
        var cost = TotalCastCost(def, targets, playerIndex, handCardId);
        var pool = State.Players[playerIndex].Mana;
        if (_cast != null) _cast = _cast with { LockedCost = cost }; // 601.2f: the total is locked in here (walkthrough §4)
        // 0.3.34 (601.2g, 605.3a, D68): a short pool first asks which mana sources to use (staged with the cast).
        if (_cast is { ManaSources: null } && !cost.IsZero && (!pool.CanPay(cost, SpendLegal(playerIndex, def)) || !ConvokeOptions(playerIndex, def, cost).IsEmpty) && SourcesRequest(playerIndex, cost, TapReserved, handCardId, null, null, def) is { } sr)
        {
            Pending = sr;
            return SubmitResult.Success();
        }
        Pending = new ManaPaymentRequest(NextReq(), playerIndex, _cast?.CostLeft ?? cost, Projected(pool, _cast?.ManaSources, playerIndex), handCardId, def.Id) { Cancelable = _cast != null };
        return SubmitResult.Success();
    }

    private SubmitResult SubmitMana(ManaPaymentRequest req, ManaPaymentResponse resp)
    {
        if (_cast == null || _cast.HandCardId != req.HandCardId)
            return SubmitResult.Fail("No matching cast in progress (stale mana request).");
        var def = Cards.Get(req.DefinitionId);
        var cost = _cast.CostLeft ?? (Costs.LockIn ? _cast.LockedCost : null) ?? TotalCastCost(def, _cast.Targets, req.PlayerIndex, req.HandCardId); // 601.2f: pay the locked-in total
        var pool = Projected(State.Players[req.PlayerIndex].Mana, _cast.ManaSources, req.PlayerIndex); // 0.3.34: with the staged sources (601.2g)
        ManaPaid? paid;
        if (cost.IsZero) paid = new ManaPaid(pool, default, default);
        else
        {
            int life = State.Players[req.PlayerIndex].Life; // 0.3.42 (D77, 119.4): a Phyrexian symbol's life half needs 2 life
            if (!pool.CanPay(cost, SpendLegal(req.PlayerIndex, def), life))
                return SubmitResult.Fail($"Insufficient mana to pay {cost} (pool {FormatPool(pool)}). Activate mana abilities first.");
            if (resp.HybridAs is { Length: > 0 } named && ManaCost.LifeFor(named) > life)
                return SubmitResult.Fail($"Paying {cost} that way costs {ManaCost.LifeFor(named)} life; you have {life} (119.4).");
            // 0.3.38 (D72): hybrid halves and tagged piles, as named or by the default rule (ManaPool.Pay; ruling 41a321a Q5)
            paid = pool.Pay(cost, resp.GenericFrom, resp.HybridAs, resp.FromPiles, SpendRank(req.PlayerIndex, def), life);
            if (paid == null)
                return SubmitResult.Fail($"Invalid mana allocation for {cost} (pool {FormatPool(pool)}).");
        }
        // 601.2g then 601.2h: the staged sources are committed first (0.3.40, D75: a sacrificed source's routed move can pause, so
        // the payment and the move to the stack ride CastPayTail), then the cost is paid from the live pool with this answer.
        _castMove = null;
        _castReversed = false;
        var payTail = new CastPayTail(req.PlayerIndex, req.HandCardId, def.Id, _cast.Targets, cost, resp.GenericFrom,
            ManaCost.LifeFor(paid.HybridAs) > 0 ? paid.HybridAs : resp.HybridAs, resp.FromPiles) // 0.3.42: the halves chosen now are kept
            { DiscardIds = (TestSpellDiscardAblation ? null : _cast.DiscardIds) ?? ImmutableArray<int>.Empty, Choices = ChoicesOf(_cast), Convoke = _cast.Convoke, TapForCost = _cast.TapForCost }; // 0.3.48 (D83): paid first (601.2h)
        var sources = _cast.ManaSources ?? ImmutableArray<ManaSourceOption>.Empty;
        if (_cast.For is { } during)
        { // D100: the rest of the list runs inside this commit and may ask again, or start another cast, so nothing staged is left behind and nothing is read back
            _cast = null;
            Pending = null;
            PayWithSources(req.PlayerIndex, sources, payTail with { For = during });
            return AfterResolutionPay();
        }
        PayWithSources(req.PlayerIndex, sources, payTail);
        if (Paused()) { _cast = null; return SubmitResult.Success(); } // resume pays, moves and announces the cast
        if (_castReversed) { _cast = null; Pending = null; AutoAdvance(); return SubmitResult.Success(); } // D97 (734.1)
        var mv = _castMove;
        if (mv == null) return SubmitResult.Fail($"Cast replaced ({def.Name} never reached the stack).");
        if (mv.NewObject.Zone != Zone.Stack) return SubmitResult.Fail($"Cast replaced ({def.Name} went to {mv.NewObject.Zone} instead of the stack).");
        _cast = null;
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>The cast's last move to the stack on the fast path (read by SubmitMana for its replaced-cast messages).</summary>
    private ObjectMovedZoneEvent? _castMove;
    /// <summary>D97 (734.1): RunCastPay took the cast back instead of paying (read by SubmitMana, as _castMove).</summary>
    private bool _castReversed;

    /// <summary>0.3.40 (D75): 601.2h after the staged sources: pay from the live pool with the stored answer, record the riders,
    /// then move the card to the stack (the CastTail announces it). The answer was checked against the projected pool, which the
    /// live pool now equals; a mismatch is an engine bug (I15 fail-hard).</summary>
    private bool RunCastPay(CastPayTail t)
    {
        var def = Cards.Get(t.DefinitionId);
        if (!t.Checked)
        {
            if (!CastStillPayable(t, def)) return ReverseCast(t);
            foreach (var c in t.Convoke) Append(new ObjectTappedEvent(0, c.ObjectId, true)); // 702.51a, 601.2h: after the mana abilities; no mana
            if (t is { TapForCost: int back, Choices.Way: Ways.Sneak }) return PaySneak(t with { Checked = true, Convoke = ImmutableArray<ConvokeOption>.Empty, TapForCost = null }, back); // D114 (702.190a)
            if (t.TapForCost is int tap) Append(new ObjectTappedEvent(0, tap, true)); // D101 (702.34a): once, however often a waiting cost brings the payment back here
            t = t with { Checked = true, Convoke = ImmutableArray<ConvokeOption>.Empty, TapForCost = null };
        }
        else if (!CasterAndCardThere(t) && !Cfa(CastFreeAblation.NoSecondLook)) return ReverseCast(t); // D100 (800.4a): the caster left while a cost waited on a replacement choice
        // 0.3.48 (D83; 601.2h, 701.9a): the discard cost first, one card at a time, each a routed move (I6) that may pause on a replacement;
        // the rest of the payment rides the move's tail (built from live state when it runs, I18). The card must still be in the
        // caster's hand: state is frozen while the cast's choices are made, so anything else is an engine bug (I15 fail-hard).
        if (!t.DiscardIds.IsDefaultOrEmpty)
        {
            int did = t.DiscardIds[0];
            if (!State.Players[t.Player].Hand.Contains(did))
                throw new InvalidOperationException($"spell discard cost: card {did} is no longer in player {t.Player}'s hand (checked at choice time)");
            MoveZone(did, Zone.Graveyard, null, "discarded (cost)", tail: t with { DiscardIds = t.DiscardIds.RemoveAt(0) });
            return !Paused();
        }
        var pool = State.Players[t.Player].Mana;
        // 0.3.42 (D77, 601.2h, 119.4): a Phyrexian symbol paid with life is paid first, as a life loss (routed, I6); the halves
        // are fixed before it, so the mana payment that follows names them and the lower life total cannot change the choice.
        int lifeDue = t.HybridAs is { Length: > 0 } ha ? ManaCost.LifeFor(ha) : 0;
        if (lifeDue > 0 && !t.LifePaid) return LoseLifeNPausable(t.Player, lifeDue, t with { LifePaid = true });
        ManaPaid paid = t.Cost.IsZero ? new ManaPaid(pool, default, default)
            : pool.Pay(t.Cost, t.GenericFrom, t.HybridAs, t.FromPiles, SpendRank(t.Player, def), t.LifePaid ? int.MaxValue : 0)
              ?? throw new InvalidOperationException($"cast mana {t.Cost} unpayable at commit (pool {FormatPool(pool)}; checked at choice time)");
        var riders = (TestManaTagAblation & ManaTagAblation.NoRiderGrant) != 0 ? default : RidersFor(pool, paid, def, t.Player);
        Append(new ManaPoolSetEvent(0, t.Player, paid.After, paid.HybridAs.IsDefaultOrEmpty ? default : paid.HybridAs, paid.Spent.IsDefaultOrEmpty ? default : paid.Spent));
        // Hand -> Stack is its own first-class fact; cast references the new stack object.
        // A replacement may skip the move (cast never reaches the stack) or
        // rewrite it elsewhere (likewise no cast): the card stays where the
        // replacement put it, mana already paid stays paid. The CastTail
        // (announcement + priority) runs inside MoveZone on the fast path and
        // at resume on pause — never on a fast-path skip.
        int predictedStackObj = State.NextObjectId;
        int stackId = State.NextStackId;
        bool fromCommand = CommanderKeyIfInCommandZone(t.HandCardId) != null; // CZ (903.8): counted for the tax
        _castMove = MoveZone(t.HandCardId, Zone.Stack, null, $"cast {def.Name}", controllerOverride: t.For != null || State.Objects[t.HandCardId].IsCopy ? t.Player : null, // D110: a card another player owns; D119: a prepare spell's copy
            tail: new CastTail(stackId, t.Player, def.Id, predictedStackObj, t.Targets, AsAdventure: def.AdventureOf != null, FromCommandZone: fromCommand, ManaRiders: riders) { Choices = t.Choices, SpentRiders = SpentRidersOf(pool, paid), Then = t.For?.Next });
        return !Paused() && (t.For == null || Pending == null);
    }

    private SubmitResult SubmitTriggerOrder(TriggerOrderRequest req, TriggerOrderResponse resp)
    {
        var mine = State.QueuedTriggers.Where(t => t.Controller == req.PlayerIndex).Select(t => t.TriggerId).ToHashSet();
        if (resp.OrderedTriggerIds.Length != mine.Count)
            return SubmitResult.Fail($"Must order all {mine.Count} triggers.");
        foreach (var id in resp.OrderedTriggerIds)
            if (!mine.Contains(id)) return SubmitResult.Fail($"Trigger {id} is not yours to order.");
        if (resp.OrderedTriggerIds.Distinct().Count() != resp.OrderedTriggerIds.Length)
            return SubmitResult.Fail("Duplicate triggers in order.");
        foreach (var tid in resp.OrderedTriggerIds)
            if (!State.QueuedTriggers.Any(t => t.TriggerId == tid)) return SubmitResult.Fail($"Trigger {tid} is no longer queued.");
        Pending = null;
        if (!PlaceInOrder(resp.OrderedTriggerIds, resetPriority: false)) return SubmitResult.Success(); // 0.3.28: a target is asked
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>0.3.28 (walkthrough 2026-12-03 §B): the triggers still to be put on the stack, in their 603.3b order, while the
    /// controller of the first chooses its target (603.3d). Null unless that AbilityTargetsRequest (TriggerId set) is pending.</summary>
    private sealed record PendingTriggerTargets(int RequestId, int TriggerId, ImmutableArray<int> Rest, bool ResetPriority)
    {
        /// <summary>0.3.42 (v0.28, §10): for a trigger with target groups, the group being asked and the targets already chosen.</summary>
        public int Group { get; init; }
        public ImmutableArray<Target> Chosen { get; init; } = ImmutableArray<Target>.Empty;
        public int Min { get; init; } = 1;
        public int Max { get; init; } = 1;
    }
    private PendingTriggerTargets? _triggerTargets;

    /// <summary>0.3.28: put these queued triggers on the stack in this order. False when one of them asks for its target: the rest
    /// waits in `_triggerTargets` (state is frozen while it is asked; I7: the unplaced ones stay queued in state).</summary>
    private bool PlaceInOrder(ImmutableArray<int> ids, bool resetPriority)
    {
        for (int i = 0; i < ids.Length; i++)
        {
            var q = State.QueuedTriggers.FirstOrDefault(t => t.TriggerId == ids[i]);
            if (q == null) continue;
            if (!PlaceOneTrigger(q, null))
            {
                _triggerTargets = new PendingTriggerTargets(Pending!.RequestId, q.TriggerId, ids.RemoveRange(0, i + 1), resetPriority)
                    { Group = _groupAsk?.Group ?? 0, Chosen = _groupAsk?.Chosen ?? ImmutableArray<Target>.Empty, Min = _groupAsk?.Min ?? 1, Max = _groupAsk?.Max ?? 1 };
                _groupAsk = null;
                return false;
            }
        }
        if (resetPriority && !State.Stack.IsEmpty) Append(new PriorityResetEvent(0, ActiveOrNext())); // 101.4 / 800.4j
        return true;
    }

    /// <summary>0.3.28 (603.3d): the target answer for a triggered ability being put on the stack.</summary>
    private SubmitResult SubmitTriggerTargets(AbilityTargetsRequest req, AbilityTargetsResponse resp)
    {
        var pt = _triggerTargets;
        if (pt == null || pt.RequestId != req.RequestId || pt.TriggerId != req.TriggerId) return SubmitResult.Fail("No matching trigger target choice (stale request).");
        if (req.Min != null || req.Max != null) return SubmitTriggerTargetGroup(req, resp, pt);
        if (resp.Targets.Length != 1) return SubmitResult.Fail("This ability needs exactly 1 target.");
        var t = resp.Targets[0];
        if (!req.Options.Any(o => o.Type == t.Type && o.Id == t.Id)) return SubmitResult.Fail($"Target {t.Type} {t.Id} is not one of the offered legal targets.");
        var q = State.QueuedTriggers.FirstOrDefault(x => x.TriggerId == pt.TriggerId) ?? throw new InvalidOperationException("the asked trigger left the queue while frozen");
        _triggerTargets = null;
        Pending = null;
        PlaceOneTrigger(q, resp.Targets);
        if (!PlaceInOrder(pt.Rest, pt.ResetPriority)) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>0.3.28; 0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §5.1, closes O-30): the permanents and players a triggered ability's
    /// chosen target may be, any controller, through the one legality function (TriggerTargetLegal). Ward plays no part (702.21a): its
    /// cost is shown, never a filter.</summary>
    private ImmutableArray<TargetOption> TriggerTargetOptions(string spec, int controller, int sourceId)
    {
        var sel = ParseTargetSpec(BoundSpec(spec, sourceId)); // E9b: "less than its power"
        if (sel.Of == "card") return GraveyardTargetOptions(sel, controller, sourceId); // 0.3.42 (§6): a card in a graveyard
        var b = ImmutableArray.CreateBuilder<TargetOption>();
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && TriggerTargetLegal(sel, new Target(TargetType.Permanent, id), controller, sourceId))
            {
                b.Add(new TargetOption(TargetType.Permanent, id, $"{(Cards.TryGet(o.DefinitionId, out var od) && od != null ? od.Name : o.DefinitionId)} #{id}", WardFor(o, controller)));
            }
        if (sel.Of is "player" or "any")
            foreach (var p in State.Players)
                if (p.IsAlive && TriggerTargetLegal(sel, new Target(TargetType.Player, p.Index), controller, sourceId))
                    b.Add(new TargetOption(TargetType.Player, p.Index, $"player {p.Name}"));
        return b.ToImmutable();
    }

    /// <summary>702.21a: what this permanent's ward will ask of an opponent who targets it (information only; none for its controller, I23).</summary>
    private ManaCost? WardFor(GameObject o, int by) => Ctl(o, StoredCtl.Protection) == by ? null : EffectHooks.WardPayment(o, State, Cards);

    private static Selector ParseTargetSpec(string spec)
    {
        // 0.3.42 (§10): a chosen target's `quantity` is how many are chosen (TargetQuantity), not something each one must match.
        if (spec.Contains("\"quantity\"", StringComparison.Ordinal) && System.Text.Json.Nodes.JsonNode.Parse(spec) is System.Text.Json.Nodes.JsonObject qo && qo.Remove("quantity"))
            spec = qo.ToJsonString();
        using var doc = System.Text.Json.JsonDocument.Parse(spec);
        return Selectors.Parse(doc.RootElement);
    }

    /// <summary>0.3.36 (walkthrough 2026-12-11 §3.1): the one reason a permanent can't be the target of a spell or ability whose
    /// controller is <paramref name="controller"/> and whose source has <paramref name="sourceColors"/>: shroud (702.18a, anyone),
    /// hexproof (702.11b, opponents; the permanent's derived controller, I23), protection from a colour of the source (702.16b).
    /// Null when targetable. Every target path calls it: spells, activated abilities (equip included), triggered abilities.</summary>
    private string? WhyUntargetable(GameObject o, int controller, IEnumerable<string>? sourceColors)
    {
        if (_asIfUnprotected) return null; // D121: only WhyNoTarget asks this way
        if ((TestProtectionAblation & ProtectionAblation.IgnoreTargeting) != 0) sourceColors = null;
        if (HasKeyword(o, Keywords.Shroud)) return "has shroud and cannot be the target of spells or abilities (702.18a).";
        if (Ctl(o, StoredCtl.Protection) != controller && HasKeyword(o, Keywords.Hexproof)) // I23
            return "has hexproof and cannot be targeted by opponents (702.11).";
        if (EffectHooks.ProtectedFrom(EffectHooks.ProtectionsOf(o, State, Cards), sourceColors))
            return "has protection from a colour of the source (702.16b).";
        return null;
    }

    /// <summary>TEST-ONLY (0.3.36, ruling 3e2c7b6 change 4): the targeting reason for a colourless source.</summary>
    internal string? TestWhyUntargetable(int objectId, int controller) => WhyUntargetable(State.Objects[objectId], controller, null);

    /// <summary>0.3.36 TEST-ONLY ablations (walkthrough §3.5): each removes one part of protection.</summary>
    [Flags] internal enum ProtectionAblation { None = 0, IgnoreTargeting = 1, IgnoreAttach = 2, IgnoreBlocking = 4, IgnoreDamage = 8 }
    internal static ProtectionAblation TestProtectionAblation { get; set; }

    /// <summary>0.3.37 (§5.1): the one legality test for a triggered ability's chosen target, at placement (603.3d) and on resolution
    /// (608.2b). A permanent: on the battlefield, targetable by this controller and source (WhyUntargetable: shroud, hexproof,
    /// protection), and matching the selector through the full characteristics view (I21). A player: alive and matching.</summary>
    private bool TriggerTargetLegal(Selector sel, Target t, int controller, int sourceId)
    {
        if ((TestTriggerTargetAblation & TriggerTargetAblation.IgnoreSupertypes) != 0) sel = sel with { Supertypes = ImmutableArray<string>.Empty };
        if ((TestTriggerTargetAblation & TriggerTargetAblation.IgnoreStats) != 0) sel = sel with { Stats = ImmutableArray<StatTest>.Empty };
        if (TestIgnoreEquipQuality && sel.Of == "permanent") sel = ParseTargetSpec("{\"of\":\"permanent\",\"mode\":\"target\"}"); // D127
        var ctx = new SelectorContext(sourceId, controller);
        if (t.Type == TargetType.Player)
            return t.Id >= 0 && t.Id < State.Players.Length && State.Players[t.Id].IsAlive && !PlayerUntargetable(t.Id, controller) && Selectors.Matches(sel, PlayerCandidate(t.Id), ctx);
        if (t.Type == TargetType.Card) return GraveyardTargetLegal(sel, t.Id, controller); // 0.3.42 (§6)
        if (t.Type != TargetType.Permanent || !State.Objects.TryGetValue(t.Id, out var o) || o.Zone != Zone.Battlefield) return false;
        if ((TestTriggerTargetAblation & TriggerTargetAblation.SkipUntargetable) == 0
            && WhyUntargetable(o, controller, SourceColorsNow(sourceId)) != null) return false; // 702.18a, 702.11b, 702.16b
        return Selectors.Matches(sel, Amounts.FullCandidate(o, State, Cards), ctx);
    }

    /// <summary>TEST-ONLY ablations (TriggeredTargetTests).</summary>
    [Flags] internal enum TriggerTargetAblation { None = 0, IgnoreStats = 1, NoResolutionRecheck = 2, IgnoreSupertypes = 4, SkipUntargetable = 8 }
    internal TriggerTargetAblation TestTriggerTargetAblation { get; set; }

    /// <summary>Place one queued trigger on the stack (intervening-if rechecked at placement). 0.3.28 (603.3d): a trigger with a
    /// chosen target gets it now. No legal target: it is removed (logged as dropped). One legal target: it is that one (a forced
    /// choice is not asked, like a single discard set or mana allocation). Several: its controller is asked (an AbilityTargetsRequest
    /// naming the trigger) and this returns false with nothing committed for it. <paramref name="chosen"/> is that answer.</summary>
    private bool PlaceOneTrigger(QueuedTrigger q, ImmutableArray<Target>? chosen)
    {
        if (SandboxDropsTrigger(q)) return true; // D67: a preview leaves out an ability that reads hidden cards or randomness
        if (q.ConditionControlsDef != null && !ControlsDef(q.Controller, q.ConditionControlsDef))
        {
            Append(new TriggerDroppedEvent(0, q.TriggerId, $"its condition no longer holds as it is put on the stack (603.4): {NamedTriggerLine(q.Controller, q)}"));
            return true;
        }
        if (q.RequiresCommander && !ControlsCommander(q.Controller))
        {
            Append(new TriggerDroppedEvent(0, q.TriggerId, $"its condition no longer holds as it is put on the stack (603.4): {NamedTriggerLine(q.Controller, q)}"));
            return true;
        }
        if (q.Condition != null && !TriggerConditionHolds(q.Condition, q.Controller, q.SourceObjectId))
        {
            Append(new TriggerDroppedEvent(0, q.TriggerId, $"its condition no longer holds as it is put on the stack (603.4): {NamedTriggerLine(q.Controller, q)}"));
            return true;
        }
        if (SandboxHoldsTrigger(q)) return true; // D131: in a stack preview it waits
        if (chosen == null && TriggerTargetGroups(q) is { } groups) return PlaceTargetGroups(q, groups, 0, ImmutableArray<Target>.Empty);
        var targets = chosen ?? ImmutableArray<Target>.Empty;
        if (q.TargetSpec != null && chosen == null)
        {
            var opts = TriggerTargetOptions(q.TargetSpec, q.Controller, q.SourceObjectId);
            if (opts.IsEmpty)
            {
                Append(new TriggerDroppedEvent(0, q.TriggerId, $"no legal target as it is put on the stack (603.3d): {NamedTriggerLine(q.Controller, q)}"));
                return true;
            }
            if (opts.Length > 1)
            {
                Pending = new AbilityTargetsRequest(NextReq(), q.Controller, q.SourceObjectId, -1, $"Choose the target for {TriggerItem(q.Controller, q).SourceName}'s triggered ability (603.3d).", opts, q.TriggerId)
                    { Sentence = TriggerTargetSentence(q) };
                return false;
            }
            targets = ImmutableArray.Create(new Target(opts[0].Type, opts[0].Id));
        }
        CommitTriggerPlacement(q, targets);
        return true;
    }

    /// <summary>Put a queued trigger on the stack with these chosen targets.</summary>
    private void CommitTriggerPlacement(QueuedTrigger q, ImmutableArray<Target> targets)
    {
        if (IsPerPlayerTarget(q.Pump)) q = q with { Pump = q.Pump! with { TargetPlayers = targets.Select(TargetSeat).ToImmutableArray() } }; // E9b
        int sid = State.NextStackId;
        Append(new TriggerPlacedEvent(0, q.TriggerId, sid, q.Controller, q.DefinitionId,
            q.SourceObjectId, q.TriggerName, targets, q.ConditionControlsDef, q.FromDelayed,
            q.Effect, q.EffectValue, q.DelayedUntilStep, q.EffectTargetPlayer, q.RequiresCommander, q.ManaColor, q.Search, q.Amount, q.Pump, q.TokenId, q.TargetSpec, q.Optional, q.Condition) { Chapter = q.Chapter });
    }

    /// <summary>0.3.42 (v0.28, walkthrough 2026-12-17 §10; 601.2c, 603.3d, 115.1d): a trigger's target groups, asked in order, when it
    /// has more than one or a group whose count isn't exactly 1 ("any number of target", "up to one target"). Null for the plain one
    /// chosen target. Thorin: the Equipment (0..n), then the creature (1); its reflexive trigger: the creature it damages (0..1).</summary>
    private ImmutableArray<(string Spec, int Min, int Max, int? Seat)>? TriggerTargetGroups(QueuedTrigger q)
    {
        if (q.TargetSpec == null) return null;
        if (IsPerPlayerTarget(q.Pump)) return PerPlayerGroups(q); // E9b
        if (q.Pump is { GroupTargetSpec: string g })
        {
            var (gmin, gmax) = TargetQuantity(g);
            var (tmin, tmax) = TargetQuantity(q.TargetSpec);
            return ImmutableArray.Create((g, gmin, gmax, (int?)null), (q.TargetSpec, tmin, tmax, (int?)null));
        }
        var (min, max) = TargetQuantity(q.TargetSpec);
        return min == 1 && max == 1 ? null : ImmutableArray.Create((q.TargetSpec, min, max, (int?)null));
    }

    /// <summary>0.3.42 (§10): a chosen target's count from its selector's `quantity`: absent is exactly one; {kind:"upTo", n} is 0..n,
    /// and with no n any number (0..unbounded).</summary>
    internal static (int Min, int Max) TargetQuantity(string spec)
    {
        using var d = System.Text.Json.JsonDocument.Parse(spec);
        if (!d.RootElement.TryGetProperty("quantity", out var qn) || qn.ValueKind != System.Text.Json.JsonValueKind.Object) return (1, 1);
        if (qn.TryGetProperty("kind", out var k) && k.GetString() == "upTo")
            return (0, qn.TryGetProperty("n", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.Number ? n.GetInt32() : int.MaxValue);
        return (1, 1);
    }

    private sealed record GroupAsk(int Group, ImmutableArray<Target> Chosen, int Min, int Max);
    private GroupAsk? _groupAsk; // set only between PlaceTargetGroups asking and PlaceInOrder/SubmitTriggerTargetGroup recording it

    /// <summary>0.3.42 (§10; 603.3d): choose each target group in order. A group whose minimum can't be met drops the trigger (603.3d); a
    /// group with no options and minimum 0 chooses none; a group with exactly its minimum of options takes them (a forced choice is not
    /// asked); otherwise the controller is asked with Min/Max and this returns false. Targets are kept in group order.</summary>
    private bool PlaceTargetGroups(QueuedTrigger q, ImmutableArray<(string Spec, int Min, int Max, int? Seat)> groups, int from, ImmutableArray<Target> chosen)
    {
        for (int g = from; g < groups.Length; g++)
        {
            var (spec, min, max, seat) = groups[g];
            var opts = TriggerTargetOptions(spec, q.Controller, q.SourceObjectId);
            if (seat is int of) opts = opts.Where(o => TargetSeat(new Target(o.Type, o.Id)) == of).ToImmutableArray(); // E9b
            if (opts.Length < min)
            {
                Append(new TriggerDroppedEvent(0, q.TriggerId, $"no legal target as it is put on the stack (603.3d): {NamedTriggerLine(q.Controller, q)}"));
                return true;
            }
            if (opts.IsEmpty) continue;
            if (opts.Length == min) { chosen = chosen.AddRange(opts.Select(o => new Target(o.Type, o.Id))); continue; }
            int cap = Math.Min(max, opts.Length);
            Pending = new AbilityTargetsRequest(NextReq(), q.Controller, q.SourceObjectId, -1,
                $"Choose {(min == 0 ? $"up to {cap}" : $"{min} to {cap}")} target{(cap == 1 ? "" : "s")}{(seat is int sp ? $" player {State.Players[sp].Name} controls" : "")} for {TriggerItem(q.Controller, q).SourceName}'s triggered ability (603.3d).", opts, q.TriggerId)
                { Sentence = TriggerTargetSentence(q), Min = min, Max = cap, ForPlayer = seat };
            _groupAsk = new GroupAsk(g, chosen, min, cap);
            return false;
        }
        CommitTriggerPlacement(q, chosen);
        return true;
    }

    /// <summary>0.3.42 (§10): an answer for one target group: between Min and Max distinct offered targets.</summary>
    private SubmitResult SubmitTriggerTargetGroup(AbilityTargetsRequest req, AbilityTargetsResponse resp, PendingTriggerTargets pt)
    {
        int min = req.Min ?? 1, max = req.Max ?? 1;
        if (resp.Targets.Length < min || resp.Targets.Length > max) return SubmitResult.Fail($"This choice needs {min} to {max} targets.");
        if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail("The same target was chosen twice.");
        foreach (var t in resp.Targets)
            if (!req.Options.Any(o => o.Type == t.Type && o.Id == t.Id)) return SubmitResult.Fail($"Target {t.Type} {t.Id} is not one of the offered legal targets.");
        var q = State.QueuedTriggers.FirstOrDefault(x => x.TriggerId == pt.TriggerId) ?? throw new InvalidOperationException("the asked trigger left the queue while frozen");
        _triggerTargets = null;
        Pending = null;
        var groups = TriggerTargetGroups(q) ?? throw new InvalidOperationException("a group answer for a trigger with no target groups");
        if (!PlaceTargetGroups(q, groups, pt.Group + 1, pt.Chosen.AddRange(resp.Targets)))
        {
            _triggerTargets = pt with { RequestId = Pending!.RequestId, Group = _groupAsk!.Group, Chosen = _groupAsk.Chosen, Min = _groupAsk.Min, Max = _groupAsk.Max };
            _groupAsk = null;
            return SubmitResult.Success();
        }
        if (!PlaceInOrder(pt.Rest, pt.ResetPriority)) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult SubmitDiscard(DiscardRequest req, DiscardResponse resp)
    {
        if (resp.CardObjectIdsToDiscard.Length != req.CountToDiscard)
            return SubmitResult.Fail($"Must discard {req.CountToDiscard} cards.");
        var hand = State.Players[req.PlayerIndex].Hand.ToHashSet();
        foreach (var id in resp.CardObjectIdsToDiscard)
            if (!hand.Contains(id)) return SubmitResult.Fail($"Card {id} is not in hand.");
        var discIds = resp.CardObjectIdsToDiscard;
        for (int i = 0; i < discIds.Length; i++)
        {
            MoveZone(discIds[i], Zone.Graveyard, null, "cleanup discard");
            if (Paused())
            {
                var rest = discIds.Skip(i + 1)
                    .Select(id => new MoveIntent(id, Zone.Graveyard, null, "cleanup discard", null, false, false, null))
                    .ToImmutableArray();
                _pendingReplacement!.SetRemainder(new MoveListRemainder(rest, NoTail.Instance));
                return SubmitResult.Success();
            }
        }
        Pending = null;
        AutoAdvance();
        return SubmitResult.Success();
    }

    // ============ combat decisions ============

    /// <summary>0.3.33 (ruling 5d9d7e3, CR 302.6, 602.5a): a land's {T} mana ability can't be activated while the land is a creature
    /// with summoning sickness (haste excepts, inside IsSummoningSick). Reads the DERIVED creature status, so a Land Creature and a
    /// land animated by a layer-4 effect are both covered; the one check for ActivateMana and its offers (Affordable builds on them).</summary>
    private bool ManaTapSick(GameObject o)
    {
        if ((TestManaSickAblation & ManaSickAblation.NoCheck) != 0) return false;
        bool creature = (TestManaSickAblation & ManaSickAblation.PrintedCreature) != 0
            ? Cards.TryGet(o.DefinitionId, out var pd) && pd != null && pd.IsCreature
            : IsCreature(o);
        return creature && IsSummoningSick(o);
    }
    internal enum ManaSickAblation { None = 0, NoCheck = 1, PrintedCreature = 2 }
    /// <summary>TEST-ONLY (0.3.33): log a resolution-origin continuous effect as if a resolving spell had created it (its id and the
    /// creating event's Seq, 613.7b, filled in here), for rules no card data can reach yet (O-20: a layer-4 change on a land or an
    /// artifact). Goes through Append like every effect, so replay-from-log reproduces it (I3, I4).</summary>
    internal void TestCreateEffect(Func<int, int, ContinuousEffectEntry> make)
    {
        int seq = _seq;
        Append(new ContinuousCreatedEvent(0, make(State.NextContinuousId, seq)));
    }
    internal ManaSickAblation TestManaSickAblation { get; set; }
    private bool IsSick(GameObject o) => IsSummoningSick(o); // 0.3.1: 302.6 in full (controlled since the controller's most recent turn began)

    private List<AttackerOption> LegalAttackers(int player)
    {
        var list = new List<AttackerOption>();
        var foes = FoesOf(player);
        if (foes.IsEmpty) return list;
        ImmutableArray<ManaCost>? costs = null; bool priced = false;
        var walkers = ImmutableArray<AttackablePlaneswalker>.Empty;
        foreach (var g in TokenGroups.Each(State)) // D122: one answer for the tokens of a group
        {
            var o = g.Rep; int id = o.Id;
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null || !CanAttackAtAll(o, player)) continue;
            if (!priced) { costs = AttackCostsFor(foes); walkers = AttackablePlaneswalkers(player); priced = true; } // 0.3.42 (D77): the same for every attacker
            var (may, at, price) = (foes, walkers, costs);
            if (BarredFrom(o) is int barred && barred != 0) // D117 (508.1c): what this creature may attack
            {
                may = foes.Where(p => (barred & 1 << p) == 0).ToImmutableArray();
                if (may.IsEmpty) continue;
                if (!AttackDuties.Off(AttackDuties.Ablation.PlaneswalkersIgnored)) at = walkers.Where(w => (barred & 1 << w.Defender) == 0).ToImmutableArray();
                if (costs is { } all) price = may.Select(p => all[foes.IndexOf(p)]).ToImmutableArray();
            }
            var must = MustAttack(o, may, p => costs is not { } cs || cs[foes.IndexOf(p)].IsZero, at); // D105 (508.1d)
            var option = new AttackerOption(id, $"{def.Name} #{id}", may) { AttackCosts = price, MustAttack = must?.Players, Planeswalkers = at.IsEmpty ? null : at,
                MustAttackPlaneswalkers = must is { Planeswalkers.IsEmpty: false } mw ? mw.Planeswalkers.Select(w => w.ObjectId).ToImmutableArray() : null };
            list.Add(option);
            if (g.Count > 1) foreach (int m in g) if (m != id) list.Add(option with { CreatureId = m, Label = $"{def.Name} #{m}" });
        }
        if (TokenGroups.Of(State) != null) list.Sort(static (a, b) => a.CreatureId.CompareTo(b.CreatureId)); // battlefield order
        return list;
    }

    private string? ValidateAttacker(int player, int creatureId, int defender)
    {
        if (!State.Objects.TryGetValue(creatureId, out var o) || o.Zone != Zone.Battlefield)
            return $"Attacker {creatureId} is not on the battlefield.";
        if (Ctl(o) != player) return $"You do not control attacker {creatureId}.";
        if (!Cards.TryGet(o.DefinitionId, out var def) || def == null || !IsCreature(o))
            return $"Permanent {creatureId} is not a creature.";
        if (o.Tapped) return $"{def.Name} #{creatureId} is tapped and cannot attack (508.1a).";
        if (HasKeyword(o, Keywords.Defender)) return $"{def.Name} has defender and cannot attack.";
        if (Barred(o, Keywords.CantAttack)) return $"{def.Name} cannot attack.";
        if (IsSick(o)) return $"{def.Name} #{creatureId} has summoning sickness (302.6).";
        if (defender == player) return "You cannot attack yourself.";
        if (defender < 0 || defender >= State.Players.Length || !State.Players[defender].IsAlive)
            return $"Defender {defender} is not an alive opponent.";
        return null;
    }

    private List<AttackerInfo> DeclaredAttackersOn(int defender)
    {
        var list = new List<AttackerInfo>();
        var c = State.Combat;
        if (c == null) return list;
        foreach (var a in c.Attackers)
        {
            if (a.DefenderPlayerIndex != defender || !c.InCombat(a)) continue;
            if (!State.Objects.TryGetValue(a.AttackerId, out var o) || o.Zone != Zone.Battlefield) continue;
            string nm;
            try { nm = Cards.Get(o.DefinitionId).Name; } catch { nm = o.DefinitionId; }
            list.Add(new AttackerInfo(a.AttackerId, $"{nm} #{a.AttackerId}", c.AttackingPlayer) { PlaneswalkerId = a.PlaneswalkerId != null ? AttackedNow(a).Planeswalker : null });
        }
        return list;
    }

    private List<BlockerOption> LegalBlockers(int defender)
    {
        var list = new List<BlockerOption>();
        var attackers = DeclaredAttackersOn(defender);
        if (attackers.Count == 0) return list;
        // 0.3.41 (O-48, 702.111b, 509.1b): an attacker that needs N blockers lists its blockers only when at least N of this defender's
        // creatures can block it (only the defending player's own creatures block it, 802.4a-b); one function, CanBlock.
        if (TokenGroups.Of(State) is { } grouped) return BlockersByGroup(grouped, attackers, defender);
        var able = new Dictionary<int, List<int>>();
        foreach (var a in attackers)
        {
            if (!State.Objects.TryGetValue(a.AttackerId, out var ao)) continue;
            var who = new List<int>();
            foreach (var id in State.Battlefield)
                if (State.Objects.TryGetValue(id, out var o) && CanBlock(o, ao, defender) == null) who.Add(id);
            if (who.Count >= MinimumBlockers(ao) || (TestBlockAblation & BlockAblation.ListShortMenace) != 0) able[a.AttackerId] = who;
        }
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            var can = attackers.Where(a => able.TryGetValue(a.AttackerId, out var w) && w.Contains(id)).Select(a => a.AttackerId).ToImmutableArray();
            if (can.Length > 0) list.Add(new BlockerOption(id, $"{Cards.Get(o.DefinitionId).Name} #{id}", can));
        }
        return list;
    }

    /// <summary>D122: LegalBlockers on a big board: each group of attackers and each group of possible blockers is asked once, and the blockers of a group share one list.</summary>
    private List<BlockerOption> BlockersByGroup(TokenGroups groups, List<AttackerInfo> attackers, int defender)
    {
        var able = new Dictionary<int, HashSet<int>?>(); // first attacker of a group -> the first members of the groups that can block it; null: too few of them
        var first = new int[attackers.Count];
        for (int i = 0; i < first.Length; i++)
        {
            if (!State.Objects.TryGetValue(attackers[i].AttackerId, out var ao)) { first[i] = -1; continue; }
            ao = groups.FirstOf(ao);
            if (able.ContainsKey(first[i] = ao.Id)) continue;
            var who = new HashSet<int>(); int count = 0;
            foreach (var g in TokenGroups.Each(State)) if (CanBlock(g.Rep, ao, defender) == null) { who.Add(g.Rep.Id); count += g.Count; }
            able[ao.Id] = count >= MinimumBlockers(ao) || (TestBlockAblation & BlockAblation.ListShortMenace) != 0 ? who : null;
        }
        var list = new List<BlockerOption>();
        foreach (var g in TokenGroups.Each(State))
        {
            var can = ImmutableArray.CreateBuilder<int>();
            for (int i = 0; i < first.Length; i++) if (first[i] >= 0 && able[first[i]]?.Contains(g.Rep.Id) == true) can.Add(attackers[i].AttackerId);
            if (can.Count == 0) continue;
            var all = can.ToImmutable(); string name = Cards.Get(g.Rep.DefinitionId).Name;
            foreach (int id in g) list.Add(new BlockerOption(id, $"{name} #{id}", all));
        }
        list.Sort(static (a, b) => a.CreatureId.CompareTo(b.CreatureId)); // battlefield order
        return list;
    }

    /// <summary>0.3.41 (F3 of walkthrough 2026-12-05, O-48): why <paramref name="blocker"/> can't block <paramref name="attacker"/> for
    /// <paramref name="defender"/>, or null. The one block-legality function read by LegalBlockers, ValidateBlock and the combat preview:
    /// a creature (509.1a) the defender controls on the battlefield, untapped (509.1a), able to block (`cant_block`, 509.1b), then the
    /// attacker's evasion (WhyCantBlock).</summary>
    private string? CanBlock(GameObject blocker, GameObject attacker, int defender)
    {
        if (blocker.Zone != Zone.Battlefield || Ctl(blocker) != defender) return "it is not a creature you control on the battlefield (509.1a).";
        if (!Cards.TryGet(blocker.DefinitionId, out var def) || def == null || !IsCreature(blocker)) return "it is not a creature (509.1a).";
        if (blocker.Tapped) return "it is tapped (509.1a).";
        if (Barred(blocker, Keywords.CantBlock)) return "it can't block (509.1b).";
        return WhyCantBlock(blocker, attacker, defender);
    }

    // map: keyword menace
    /// <summary>0.3.41 (O-48, 702.111b, 509.1b): the fewest creatures that may block <paramref name="attacker"/>: the largest N of the
    /// "can't be blocked except by N or more creatures" restrictions it has, read from its derived keywords through one table
    /// (<see cref="Keywords.BlockMinimums"/>: menace 2); 1 when it has none. A later "three or more" is one more row of that table.</summary>
    internal int MinimumBlockers(GameObject attacker)
    {
        int n = 1;
        foreach (var (kw, min) in Keywords.BlockMinimums)
            if (min > n && HasKeyword(attacker, kw)) n = min;
        return n;
    }

    /// <summary>TEST-ONLY (the fuzz menace-diff proof): how many of <paramref name="defender"/>'s creatures could block it now.</summary>
    internal int AbleBlockerCount(int attackerId, int defender)
        => !State.Objects.TryGetValue(attackerId, out var ao) ? 0
            : State.Battlefield.Count(id => State.Objects.TryGetValue(id, out var o) && CanBlock(o, ao, defender) == null);

    /// <summary>TEST-ONLY ablations of the 0.3.41 block legality (each shown failing in MenaceTests). Never set by engine code.
    /// AcceptShortMenace: the 0.2.10 D7 M1 rule (a lone blocker is accepted when no second creature could block, checked over every attacker); ListShortMenace:
    /// a menace attacker is listed though fewer than two creatures can block it; NoFlyingCheck: CanBlock ignores flying.</summary>
    [Flags] internal enum BlockAblation { None = 0, AcceptShortMenace = 1, ListShortMenace = 2, NoFlyingCheck = 4 }
    internal static BlockAblation TestBlockAblation { get; set; }

    private string? ValidateBlock(int defender, int blockerId, int attackerId)
    {
        if (!State.Objects.TryGetValue(blockerId, out var o) || o.Zone != Zone.Battlefield)
            return $"Blocker {blockerId} is not on the battlefield.";
        if (Ctl(o) != defender) return $"You do not control blocker {blockerId}.";
        if (!Cards.TryGet(o.DefinitionId, out var def) || def == null || !IsCreature(o))
            return $"Permanent {blockerId} is not a creature.";
        var c = State.Combat;
        if (c == null) return "There is no combat.";
        var atk = TokenGroups.AttackerIn(c, attackerId);
        if (atk == null) return $"Attacker {attackerId} is not in combat.";
        if (atk.DefenderPlayerIndex != defender) return $"Attacker {attackerId} is not attacking you.";
        if (!c.InCombat(atk)) return $"Attacker {attackerId} was removed from combat.";
        if (!State.Objects.TryGetValue(attackerId, out var ao) || ao.Zone != Zone.Battlefield)
            return $"Attacker {attackerId} is no longer on the battlefield.";
        if (CanBlock(o, ao, defender) is string why) return $"{def.Name} #{blockerId} cannot block attacker #{attackerId}: {why}"; // 0.3.41: one function
        return null;
    }

    /// <summary>0.3.36 (walkthrough 2026-12-11 §3.3): why <paramref name="blocker"/> can't block <paramref name="attacker"/> (509.1b
    /// restrictions from the attacker's evasion abilities), or null. The evasion half of CanBlock (0.3.41), read by LegalBlockers
    /// and ValidateBlock: flying (702.9), "can't be blocked", landwalk (702.14c), protection from a colour of the blocker (702.16f).
    /// Checked only at declaration: a block already declared stays (509.1, 506.4).</summary>
    private string? WhyCantBlock(GameObject blocker, GameObject attacker, int defender)
    {
        if ((TestBlockAblation & BlockAblation.NoFlyingCheck) == 0
            && HasKeyword(attacker, Keywords.Flying) && !(HasKeyword(blocker, Keywords.Flying) || HasKeyword(blocker, Keywords.Reach)))
            return "it has flying (702.9).";
        if (Barred(attacker, Keywords.CantBeBlocked)) return "it can't be blocked.";
        foreach (var walk in EffectHooks.LandwalksOf(attacker, State, Cards))
            if (DefenderControlsLandwalkLand(walk, defender)) return "it has landwalk and the defending player controls such a land (702.14c).";
        if ((TestProtectionAblation & ProtectionAblation.IgnoreBlocking) == 0
            && EffectHooks.ProtectedFrom(EffectHooks.ProtectionsOf(attacker, State, Cards), EffectHooks.EffectiveColors(blocker, State, Cards)))
            return "it has protection from a colour of the blocker (702.16f).";
        return null;
    }

    /// <summary>702.14c: the defending player controls at least one land matching the landwalk's selector (live view, 0.3.36).</summary>
    private bool DefenderControlsLandwalkLand(string walkJson, int defender)
    {
        var sel = EffectHooks.ParseSelectorCached(walkJson);
        foreach (var g in TokenGroups.Each(State))
        {
            var l = g.Rep;
            if (Ctl(l) != defender) continue;
            var cand = Amounts.PermanentCandidate(l, State, Cards);
            if (!cand.View.Types.Contains("Land")) continue;
            if (Selectors.Matches(sel, cand, new SelectorContext(-1, defender))) return true;
        }
        return false;
    }

    private bool StepDeclareAttackers()
    {
        int active = State.ActivePlayer;
        var opts = State.Players[active].IsAlive ? LegalAttackers(active) : new List<AttackerOption>(); // 800.4j: no one declares (508.1)
        if (opts.Count == 0)
        {
            Append(new AttackersDeclaredEvent(0, active, ImmutableArray<AttackAssignment>.Empty));
        }
        else
        {
            Pending = WithAttackRequirements(new DeclareAttackersRequest(NextReq(), active, opts.ToImmutableArray())); // D105 (508.1d)
            return false;
        }
        return true;
    }

    private SubmitResult SubmitDeclareAttackers(DeclareAttackersRequest req, DeclareAttackersResponse resp)
    {
        if (req.PlayerIndex != State.ActivePlayer)
            return SubmitResult.Fail("Only the active player declares attackers.");
        var seen = new HashSet<int>();
        foreach (var a in resp.Assignments)
        {
            if (!seen.Add(a.AttackerId)) return SubmitResult.Fail($"Attacker {a.AttackerId} declared twice.");
            string? err = ValidateAttacker(req.PlayerIndex, a.AttackerId, a.DefenderPlayerIndex) ?? WhyNotAttackable(a) ?? WhyBarred(a); // D107, D117
            if (err != null) return SubmitResult.Fail(err);
        }
        if (WhyTooMany(resp.Assignments) is string many) return SubmitResult.Fail(many); // D108 (508.1c)
        if (CheckAttackRequirements(req.PlayerIndex, resp.Assignments) is string must) return SubmitResult.Fail(must); // D105 (508.1d, 701.15b)
        // 0.3.42 (D77; 508.1d, 508.1h): a declaration that costs something is paid before anything is committed.
        var attackCost = AttackCostTotal(resp.Assignments);
        if (!attackCost.IsZero) return RequestAttackCost(req.PlayerIndex, resp.Assignments, attackCost);
        Pending = null;
        var dev = DeclareAndTap(req.PlayerIndex, resp.Assignments);
        AttackTriggers(req.PlayerIndex, resp.Assignments, dev.Seq);
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>508.1a-f committed: the declaration, then the taps (508.1f; vigilance taps none).</summary>
    private AttackersDeclaredEvent DeclareAndTap(int player, ImmutableArray<AttackAssignment> assignments)
    {
        var dev = (AttackersDeclaredEvent)Append(new AttackersDeclaredEvent(0, player, assignments));
        // 508.1f: tap attackers unless vigilance.
        foreach (var a in assignments)
        {
            if (!State.Objects.TryGetValue(a.AttackerId, out var o)) continue;
            if (!HasKeyword(o, Keywords.Vigilance) && !o.Tapped)
                Append(new ObjectTappedEvent(0, a.AttackerId, true));
        }
        return dev;
    }

    /// <summary>508.2a: the attack triggers and the attack watchers of one declaration.</summary>
    private void AttackTriggers(int player, ImmutableArray<AttackAssignment> assignments, int declSeq)
    {
        // 508.2a: attacks triggers.
        foreach (var a in assignments)
        {
            if (!State.Objects.TryGetValue(a.AttackerId, out var o)) continue;
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
            {
                if (tr.Source != null) continue; // E1: watcher abilities are detected per group (EngineWatchers)
                if (!tr.On(TriggerEvent.Attacks)) continue;
                if (tr.Alone && assignments.Length != 1 && (GameEngine.TestB2Ablation & B2Ablation.AloneIgnored) == 0) continue; // 0.3.37 (506.5)
                QueueTrigger(player, def.Id, a.AttackerId, $"{def.Name} attacks",
                    tr.Effect, tr.EffectValue, declSeq, EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
            }
        }
        DetectAttackWatchers(assignments.Select(a => a.AttackerId).ToList(), declSeq); // E2: one declaration, one event (INT-4)
    }

    /// <summary>0.3.41 (ask 2): a CastAdventure entry's target count, the Adventure's (716.3a). The TEST-ONLY ablation reports the
    /// printed card's instead (Bofur: Concerted Care 1, the creature 0), which the ask's test must catch.</summary>
    private int AdventureTargetsOffered(CardDefinition adventure, CardDefinition card)
        => (TestViewAblation & ViewAblation.AdventureTargetsFromCard) != 0 ? card.TargetsRequired : adventure.TargetsRequired;

    private bool BlockersComplete()
    {
        var c = State.Combat;
        if (c == null) return true;
        foreach (var a in c.Attackers)
        {
            if (!c.InCombat(a)) continue;
            if (!State.Objects.TryGetValue(a.AttackerId, out var o) || o.Zone != Zone.Battlefield) continue;
            if (!State.Players[a.DefenderPlayerIndex].IsAlive) continue;
            if (!c.BlockersDeclaredBy.Contains(a.DefenderPlayerIndex)) return false;
        }
        return true;
    }

    private bool StepDeclareBlockers()
    {
        var c = State.Combat;
        if (c == null) return true;
        // Next defender (seating order from active) that hasn't declared.
        for (int k = 0; k < State.Players.Length; k++)
        {
            int pi = (State.ActivePlayer + k) % State.Players.Length;
            if (!State.Players[pi].IsAlive) continue;
            bool attacked = c.Attackers.Any(a => a.DefenderPlayerIndex == pi && c.InCombat(a)
                && State.Objects.TryGetValue(a.AttackerId, out var ao) && ao.Zone == Zone.Battlefield);
            if (!attacked || c.BlockersDeclaredBy.Contains(pi)) continue;
            var attackers = DeclaredAttackersOn(pi).ToImmutableArray();
            var blockers = LegalBlockers(pi).ToImmutableArray();
            if (blockers.IsEmpty)
            {
                DetectBlockTriggers((BlockersDeclaredEvent)Append(new BlockersDeclaredEvent(0, pi, ImmutableArray<BlockAssignment>.Empty))); // D105: nothing can block, so its attackers aren't blocked
                continue; // keep looking for more defenders
            }
            Pending = WithRequirements(new DeclareBlockersRequest(NextReq(), pi, attackers, blockers)); // 0.3.42 (509.1c)
            return false;
        }
        return true;
    }

    private SubmitResult SubmitDeclareBlockers(DeclareBlockersRequest req, DeclareBlockersResponse resp)
    {
        var seen = new HashSet<int>();
        foreach (var b in resp.Assignments)
        {
            if (!seen.Add(b.BlockerId)) return SubmitResult.Fail($"Blocker {b.BlockerId} assigned twice.");
            string? err = ValidateBlock(req.PlayerIndex, b.BlockerId, b.AttackerId);
            if (err != null) return SubmitResult.Fail(err);
        }
        // 0.3.41 (O-48; 702.111b, 509.1b, 802.4a-b): an attacker that needs N or more blockers (MinimumBlockers) can't be blocked by
        // fewer. Only this defender's own creatures block it, so the declaration is illegal whatever other creatures exist (D7's M1
        // attribution retired). Zero blockers is always legal.
        var counts = new Dictionary<int, int>();
        foreach (var b in resp.Assignments)
        {
            counts.TryGetValue(b.AttackerId, out int n);
            counts[b.AttackerId] = n + 1;
        }
        var c = State.Combat;
        if (c != null)
        {
            var assignedNow = new HashSet<int>(resp.Assignments.Select(b => b.BlockerId));
            foreach (var a in c.Attackers)
            {
                if (!State.Objects.TryGetValue(a.AttackerId, out var ao)) continue;
                // The old M1 rule also looked at other defenders' attackers (a lone block left standing by an earlier defender).
                if (a.DefenderPlayerIndex != req.PlayerIndex && (TestBlockAblation & BlockAblation.AcceptShortMenace) == 0) continue;
                int min = MinimumBlockers(ao);
                if (min <= 1) continue;
                int total = TokenGroups.BlockersOf(c, a.AttackerId).Count()
                    + (counts.TryGetValue(a.AttackerId, out int n) ? n : 0);
                if (total == 0 || total >= min) continue;
                if ((TestBlockAblation & BlockAblation.AcceptShortMenace) != 0 && !CouldAddBlocker(req.PlayerIndex, ao, assignedNow)) continue;
                return SubmitResult.Fail(min == 2
                    ? $"Attacker #{a.AttackerId} has menace and must be blocked by two or more creatures (702.111b)."
                    : $"Attacker #{a.AttackerId} can't be blocked except by {min} or more creatures (509.1b).");
            }
        }
        // 0.3.42 (v0.28, §3, D78; 509.1c): obey as many block requirements as can be obeyed.
        if (CheckBlockRequirements(req.PlayerIndex, resp.Assignments) is string rq) return SubmitResult.Fail(rq);
        Pending = null;
        var bdev = (BlockersDeclaredEvent)Append(new BlockersDeclaredEvent(0, req.PlayerIndex, resp.Assignments));
        DetectBlockTriggers(bdev); // 0.3.26 (509.3a/c/f): blocks / becomes blocked, from the logged declaration (I3, I7)
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>TEST-ONLY (the AcceptShortMenace ablation, the 0.2.10 M1 rule): could this defender add one more blocker to it?</summary>
    private bool CouldAddBlocker(int defender, GameObject attacker, HashSet<int> assignedNow)
        => State.Battlefield.Any(id => !assignedNow.Contains(id) && State.Objects.TryGetValue(id, out var o) && CanBlock(o, attacker, defender) == null);

    private int? FirstAttackerNeedingOrder()
    {
        var c = State.Combat;
        if (c == null) return null;
        foreach (var a in c.Attackers)
        {
            var live = TokenGroups.BlockersOf(c, a.AttackerId)
                .Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield && !c.RemovedFromCombat.Contains(id))
                .ToImmutableArray();
            if (live.Length > 1 && !c.BlockerOrders.Any(o => o.AttackerId == a.AttackerId))
                return a.AttackerId;
        }
        return null;
    }

    private SubmitResult SubmitOrderBlockers(OrderBlockersRequest req, OrderBlockersResponse resp)
    {
        var c = State.Combat;
        if (c == null) return SubmitResult.Fail("There is no combat.");
        if (!c.Attackers.Any(a => a.AttackerId == req.AttackerId))
            return SubmitResult.Fail($"Attacker {req.AttackerId} is not in combat.");
        var live = c.Blockers
            .Where(b => b.AttackerId == req.AttackerId)
            .Select(b => b.BlockerId)
            .Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield)
            .ToHashSet();
        if (resp.OrderedBlockerIds.Length != live.Count || !resp.OrderedBlockerIds.All(live.Contains))
            return SubmitResult.Fail($"Must order exactly the {live.Count} current blockers of attacker {req.AttackerId} (pre-Foundations 509.2).");
        if (resp.OrderedBlockerIds.Distinct().Count() != resp.OrderedBlockerIds.Length)
            return SubmitResult.Fail("Duplicate blockers in order.");
        Pending = null;
        Append(new BlockerOrderEvent(0, req.AttackerId, resp.OrderedBlockerIds));
        AutoAdvance();
        return SubmitResult.Success();
    }

    // ============ combat damage (510) ============

    private bool LiveCombatant(int id)
        => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield
            && (State.Combat == null || !State.Combat.RemovedFromCombat.Contains(id));

    private bool DealsThisStep(GameObject o, bool firstStrikeStep)
    {
        if (AssignsNoCombatDamage(o)) return false; // D105 (510.1a)
        bool fs = HasKeyword(o, Keywords.FirstStrike) || HasKeyword(o, Keywords.DoubleStrike);
        if (firstStrikeStep) return fs;
        // 0.3.38 (ruling 41a321a-double-strike, 510.4): after a first combat damage step, the dealers are the ones that had neither
        // first strike nor double strike as it began, and the ones that have double strike now (702.4c-d, 702.7c).
        if (State.Combat?.FirstStepStrikers is { } had && !TestDoubleStrikeOldRule)
            return !had.Contains(o.Id) || HasKeyword(o, Keywords.DoubleStrike);
        return !HasKeyword(o, Keywords.FirstStrike);
    }
    /// <summary>TEST-ONLY ablation: the second step's dealers by current first strike (the 0.3.37 rule).</summary>
    internal static bool TestDoubleStrikeOldRule;

    /// <summary>0.3.38 (510.4): record who had first strike or double strike as the first combat damage step begins.</summary>
    private void RecordFirstStepStrikers()
    {
        var c = State.Combat!;
        var ids = new List<int>();
        foreach (var a in c.Attackers)
            if (!a.RemovedFromCombat && LiveCombatant(a.AttackerId) && (HasKeyword(State.Objects[a.AttackerId], Keywords.FirstStrike) || HasKeyword(State.Objects[a.AttackerId], Keywords.DoubleStrike)))
                ids.Add(a.AttackerId);
        foreach (var b in c.Blockers)
            if (!ids.Contains(b.BlockerId) && LiveCombatant(b.BlockerId) && (HasKeyword(State.Objects[b.BlockerId], Keywords.FirstStrike) || HasKeyword(State.Objects[b.BlockerId], Keywords.DoubleStrike)))
                ids.Add(b.BlockerId);
        Append(new FirstStrikeStepBeganEvent(0, ids.ToImmutableArray()));
    }

    private int LethalNeeded(GameObject blocker, bool deathtouchSource)
    {
        int tough = Tou(blocker);
        if (deathtouchSource)
            return (blocker.Damage > 0 || blocker.DeathtouchDamage) ? 0 : 1;
        return Math.Max(Numbers.Subtract(tough, blocker.Damage), 0);
    }

    /// <summary>603.2: damage dealt by a source queues its deals-damage triggers (combat or otherwise).</summary>
    /// <summary>E2: a committed damage event with amount > 0 (120.8). Self and watcher damage triggers are detected per event
    /// group (EngineWatchers.WatchDamage, INT-4/INT-5).</summary>
    private void QueueDealsDamageTriggers(DamageDealtEvent d) => WatchDamage(d);

    /// <summary>Fixed player sets for one-shot effects ("you"/"eachOpponent"/"eachPlayer"). Loader-guaranteed.</summary>
    private List<int> PlayerSet(string? selector, int caster)
        => selector switch
        {
            "you" => new List<int> { caster },
            "eachOpponent" => State.Players.Where(p => p.IsAlive && p.Index != caster).Select(p => p.Index).ToList(),
            "eachPlayer" => State.Players.Where(p => p.IsAlive).Select(p => p.Index).ToList(),
            _ => new List<int>(),
        };

    /// <summary>TEST-ONLY ablation (TokenTriggerTests): a triggered "sacrifice it" does nothing.</summary>
    internal bool TestSacrificeDoesNothing { get; set; }

    /// <summary>One-shot token creation: tokens enter untapped with summoning sickness (302.6).</summary>
    /// <returns>The last token made and the Seq of its creation, or null.</returns>
    private (int Id, int Seq)? CreateTokens(string tokenDefId, int controller, int count, int? causeStack, string reason, bool tapped = false)
    {
        (int Id, int Seq)? last = null;
        if (!Cards.TryGet(tokenDefId, out var td) || td == null || !(td.IsCreature || td.IsArtifact)) return null; // loader-guaranteed (D2: predefined Treasure is an artifact, 111.10a)
        if (!AliveCheck(controller)) return null; // §B4a CreateToken, 800.4b: no token under a player who left
        bool own = _group == null; // E1: one CreateTokens call is one event (603.6a, INT-4); inside another group it joins it
        if (own) OpenGroup("tokens", State);
        for (int i = 0; i < count; i++)
        {
            int nid = State.NextObjectId;
            var nobj = new GameObject(nid, tokenDefId, controller, controller, Zone.Battlefield,
                tapped, 0, 0, State.TurnNumber) { IsToken = true }; // E1: 111.1; 0.3.48: "create a tapped token"
            nobj = ReplacementEngine.TokenEntering(nobj, State, Cards, (TestEntryAblation & EntryAblation.TokenNoSelfEntries) != 0); // 0.3.38 (D41 amended, D71): 614.12
            var s0 = State;
            var tev = (TokenCreatedEvent)Append(new TokenCreatedEvent(0, nobj, reason, causeStack));
            DetectStaticEntry(nobj, tev.Seq);
            DetectReplacementEntry(nobj, tev.Seq);
            WatchCreated(tev, s0);
            last = (nid, tev.Seq);
        }
        if (own) CloseGroup("tokens");
        return last;
    }

    private void DealCombatDamage(bool firstStrikeStep)
    {
        var c = State.Combat;
        if (c == null) return;
        if (_preview != null) _preview.DamageStart ??= State; // D67: power and toughness as the first combat damage step begins
        var attackerIds = c.Attackers.Select(a => a.AttackerId).ToImmutableArray();
        OpenCombatGroup(); // E2 (INT-4, 510.2): this combat damage step is one event
        if (!EmitCombatAttackers(firstStrikeStep, attackerIds, 0, 0, 0, false)) return; // paused; remainder staged
        EmitCombatBlockersFrom(firstStrikeStep, attackerIds, 0);
        if (!Paused()) CloseCombatGroup(firstStrikeStep);
    }

    private void StageCombat(bool fss, ImmutableArray<int> attackerIds, int ai, int bi, int remaining, bool inBack, int backIdx)
        => _pendingReplacement!.SetRemainder(new CombatRemainder(fss, attackerIds, ai, bi, remaining, inBack, backIdx));

    /// <summary>Resume combat damage from staged coordinates (recompute order /
    /// power / lethal live — state is frozen while pending, so live recompute
    /// equals pause-time values plus already-committed damage).</summary>
    private void ContinueCombat(CombatRemainder cr)
    {
        if (!cr.InBlockersBack)
        {
            if (!EmitCombatAttackers(cr.FirstStrikeStep, cr.AttackerIds, cr.AttackerIdx, cr.BlockerIdx, cr.RemainingPower, true)) return;
            EmitCombatBlockersFrom(cr.FirstStrikeStep, cr.AttackerIds, 0);
        }
        else EmitCombatBlockersFrom(cr.FirstStrikeStep, cr.AttackerIds, cr.BlockerBackIdx);
        if (Paused()) return;
        CloseCombatGroup(cr.FirstStrikeStep);
        _damageDealtFor = (State.TurnNumber, State.CombatPhasesThisTurn, State.Step);
    }

    /// <summary>Attacker damage loop. (startAi, startBi, startRemaining) is the
    /// continuation position when resumed=true (the paused emission already
    /// committed at resume; continue AFTER it), else ignored. Returns false on pause.</summary>
    private bool EmitCombatAttackers(bool fss, ImmutableArray<int> attackerIds,
        int startAi, int startBi, int startRemaining, bool resumed)
    {
        var c = State.Combat;
        if (c == null) return true;
        for (int ai = startAi; ai < attackerIds.Length; ai++)
        {
            int atkId = attackerIds[ai];
            var atk = TokenGroups.AttackerIn(c, atkId);
            if (atk == null) continue;
            if (!c.InCombat(atk)) continue;
            if (!State.Objects.TryGetValue(atkId, out var ao) || ao.Zone != Zone.Battlefield) continue;
            if (!DealsThisStep(ao, fss)) continue;
            int power = Pow(ao);
            if (power <= 0) continue;
            bool dt = HasKeyword(ao, Keywords.Deathtouch);
            var at = AttackedNow(atk); // D107 (510.1b, 506.4c): the player, the planeswalker, or nothing
            bool attacksNothing = at == (null, null);
            bool trample = !attacksNothing && HasKeyword(ao, Keywords.Trample); // 702.19f: nothing to trample over to, so the blockers take it all
            bool lifelink = HasKeyword(ao, Keywords.Lifelink);
            var liveBlockers = TokenGroups.BlockersOf(c, atkId)
                .Where(LiveCombatant)
                .ToList();
            var ob = c.BlockerOrders.FirstOrDefault(o => o.AttackerId == atkId);
            List<int> order = ob != null
                ? ob.OrderedBlockerIds.Where(LiveCombatant).ToList()
                : liveBlockers;
            foreach (var b in liveBlockers) if (!order.Contains(b)) order.Add(b);
            bool resumeHere = resumed && ai == startAi;
            int bi0 = resumeHere ? startBi : 0;
            if (!atk.WasBlocked)
            {
                if (!attacksNothing && (!resumeHere || bi0 == 0))
                {
                    if (!EmitDamagePausable(atkId, Ctl(ao, StoredCtl.Combat), power, at.Player, at.Planeswalker, dt, lifelink))
                    { StageCombat(fss, attackerIds, ai + 1, 0, 0, false, 0); return false; }
                }
                continue;
            }
            if (order.Count == 0)
            {
                if (trample && (!resumeHere || bi0 == 0))
                {
                    if (!EmitDamagePausable(atkId, Ctl(ao, StoredCtl.Combat), power, at.Player, at.Planeswalker, dt, lifelink))
                    { StageCombat(fss, attackerIds, ai + 1, 0, 0, false, 0); return false; }
                }
                continue;
            }
            int remaining = resumeHere ? startRemaining : power;
            for (int i = bi0; i < order.Count && remaining > 0; i++)
            {
                if (!State.Objects.TryGetValue(order[i], out var bo)) continue;
                int need = LethalNeeded(bo, dt);
                int assign = Math.Min(remaining, need);
                // Non-trample remainder still goes to blockers (510.1c); apply leftover to the last one.
                if (i == order.Count - 1 && !trample) assign = remaining;
                if (assign > 0)
                {
                    if (!EmitDamagePausable(atkId, Ctl(ao, StoredCtl.Combat), assign, null, order[i], dt, lifelink))
                    { StageCombat(fss, attackerIds, ai, i + 1, remaining - assign, false, 0); return false; }
                }
                remaining -= assign;
            }
            if (remaining > 0 && trample)
            {
                if (!EmitDamagePausable(atkId, Ctl(ao, StoredCtl.Combat), remaining, at.Player, at.Planeswalker, dt, lifelink))
                { StageCombat(fss, attackerIds, ai + 1, 0, 0, false, 0); return false; }
            }
        }
        return true;
    }

    /// <summary>Blockers strike back (510.1d), from retry index startBj. Pauses stage the remainder.</summary>
    private void EmitCombatBlockersFrom(bool fss, ImmutableArray<int> attackerIds, int startBj)
    {
        var c = State.Combat;
        if (c == null) return;
        var blockers = c.Blockers.ToArray();
        for (int j = startBj; j < blockers.Length; j++)
        {
            var blk = blockers[j];
            if (!State.Objects.TryGetValue(blk.BlockerId, out var bo) || bo.Zone != Zone.Battlefield) continue;
            if (c.RemovedFromCombat.Contains(blk.BlockerId)) continue;
            if (!State.Objects.TryGetValue(blk.AttackerId, out var ao) || ao.Zone != Zone.Battlefield) continue;
            if (c.RemovedFromCombat.Contains(blk.AttackerId)) continue;
            var atkDecl = TokenGroups.AttackerIn(c, blk.AttackerId);
            if (atkDecl != null && !c.InCombat(atkDecl)) continue;
            if (!DealsThisStep(bo, fss)) continue;
            int power = Pow(bo);
            if (power <= 0) continue;
            if (!EmitDamagePausable(blk.BlockerId, Ctl(bo, StoredCtl.Combat), power, null, blk.AttackerId,
                HasKeyword(bo, Keywords.Deathtouch), HasKeyword(bo, Keywords.Lifelink)))
            { StageCombat(fss, attackerIds, attackerIds.Length, 0, 0, true, j + 1); return; }
        }
    }

    private bool ShouldSkipFirstStrike()
    {
        var c = State.Combat;
        if (c == null) return true;
        if (IsSandbox && (TestPreviewAblation & PreviewAblation.SkipFirstStrikeStep) != 0) return true; // TEST-ONLY (D67 ablation)
        foreach (var a in c.Attackers)
        {
            if (!c.InCombat(a)) continue;
            if (!State.Objects.TryGetValue(a.AttackerId, out var o) || o.Zone != Zone.Battlefield) continue;
            if (HasKeyword(o, Keywords.FirstStrike) || HasKeyword(o, Keywords.DoubleStrike)) return false;
        }
        foreach (var b in c.Blockers)
        {
            if (!State.Objects.TryGetValue(b.BlockerId, out var o) || o.Zone != Zone.Battlefield) continue;
            if (c.RemovedFromCombat.Contains(b.BlockerId)) continue;
            if (HasKeyword(o, Keywords.FirstStrike) || HasKeyword(o, Keywords.DoubleStrike)) return false;
        }
        return true;
    }

    private bool ShouldSkipCombatDamage()
    {
        var c = State.Combat;
        if (c == null) return true;
        // Nothing left to deal damage with: no live attackers and no live blockers facing a live attacker.
        bool anyAttacker = c.Attackers.Any(a => c.InCombat(a)
            && State.Objects.TryGetValue(a.AttackerId, out var o) && o.Zone == Zone.Battlefield);
        if (anyAttacker) return false;
        return true;
    }

    // ============ validation helpers ============

    private string? ValidatePlayLand(int player, int cardObjectId)
    {
        if (!State.Objects.TryGetValue(cardObjectId, out var o))
            return $"Card {cardObjectId} does not exist.";
        var pl = State.Players[player];
        if (!pl.Hand.Contains(cardObjectId) && !PlayableOutsideHand(player, cardObjectId).Land) return $"Card {cardObjectId} is not in your hand."; // D99: or exiled, and they may play it
        CardDefinition def;
        try { def = Cards.Get(o.DefinitionId); } catch { return $"Unknown card {o.DefinitionId}."; }
        if (!def.IsLand) return $"{def.Name} is not a land.";
        if (!TurnStructure.IsMainPhase(State.Step)) return "Lands can only be played during a main phase (116.2a).";
        if (player != State.ActivePlayer) return "Lands can only be played during your own main phase.";
        if (!State.Stack.IsEmpty) return "Lands cannot be played while the stack is non-empty.";
        if (!HasLandPlayLeft(pl)) return "You have no land plays left this turn (305.2).";
        return null;
    }

    private bool CanPlaySorcerySpeed(int player)
        => TurnStructure.IsMainPhase(State.Step) && State.Stack.IsEmpty && player == State.ActivePlayer;

    /// <summary>Sorcery-speed check with flash (702.8): flash cards cast any time an instant could.</summary>
    private bool CastableNow(int player, CardDefinition def, int cardId)
        => MayCastNow(player, def) && CastProhibited(player) == null && SomeWay(player, cardId, def); // 0.3.42 (§4); D101: each way with its own targets

    private bool CanCastNow(int player, CardDefinition def)
    {
        if (def.IsInstant) return true;
        if (def.Keywords != null && def.Keywords.Contains(Keywords.Flash)) return true;
        return CanPlaySorcerySpeed(player) || CastAsThoughFlash(player, def); // E8a row 7
    }

    /// <summary>The spell's chosen-target selector (0.3.0, slice A2): its spellTriples target word, read through the
    /// v06 `target` shorthand table. Null for a spell without a chosen target.</summary>
    /// <summary>TEST-ONLY ablation (0.3.47, Batch6aDestroyTests): a destroy spell's target selector is the creature word whatever its word.</summary>
    internal static bool TestDestroyCreatureOnly;
    private static Selector? SpellTargetSelector(CardDefinition def) => Selectors.Shorthand("target", TargetWordOf(def));
    /// <summary>The target word itself ("targetCreatureYouControl"), or null.</summary>
    private static string? TargetWordOf(CardDefinition def) => def.SpellTargetWord ?? def.Effect switch // 0.3.51 (v0.35): an E6b list spell, by its word
    {
        CardEffect.DamageAny or CardEffect.LoseLife => def.TargetType switch
        {
            "creature" => "targetCreature", "any" => "targetAny", "player" => "targetPlayer", "opponent" => "targetOpponent", _ => null,
        },
        CardEffect.DestroyTargetCreature when TestDestroyCreatureOnly => "targetCreature", // TEST-ONLY ablation (Batch6aDestroyTests)
        CardEffect.DestroyTargetCreature => def.TargetType switch // 0.3.47 (v0.31, E6a): destroy of any permanent type, by its word
        { "permanent" => "targetPermanent", "artifact" => "targetArtifact", "enchantment" => "targetEnchantment", _ => "targetCreature" },
        CardEffect.MoveZoneTo when def.TargetType == "creatureYouControl" => "targetCreatureYouControl", // 0.3.49 (v0.33): the blink list (Cloudshift)
        CardEffect.CopyPermanent or CardEffect.AddCounters or CardEffect.MoveZoneTo => "targetCreature",
        CardEffect.CounterTargetSpell or CardEffect.CopySpell => "targetSpell",
        CardEffect.Attach => "targetCreatureYouControl", // AE: equip (702.6a), the controller read through the derived view (301.5b)
        CardEffect.GrantKeyword => def.TargetType == "creature" ? "targetCreature" : DslVocabulary.TargetArtifactOrCreatureYouControl, // G1: Concerted Care; 0.3.35: target creature
        CardEffect.Pump => "targetCreature", // 0.3.35 (ruling deb93ed-card-pool): "target creature gets +N/+M until end of turn"
        _ => null,
    };

    /// <summary>0.3.35: the spell's target word as a resolution entry names it (the entry's `Target` is a label; AffectedIds decide).</summary>
    private static string SpellTargetWord(CardDefinition def)
        => def.Effect == CardEffect.GrantKeyword && def.TargetType != "creature" ? DslVocabulary.TargetArtifactOrCreatureYouControl : "targetCreature";

    // I21: the engine computes the characteristics view; Selectors only reads it.
    private Candidate PermanentCandidate(GameObject o)
        => new(CandidateKind.Permanent, o.Id, new CharView(EffectHooks.DerivedController(o, State, Cards), EffectHooks.DerivedTypes(o, State, Cards).types, Tapped: o.Tapped)); // D108: Tapped (110.5)
    private static Candidate PlayerCandidate(int p) => new(CandidateKind.Player, p, new CharView(p, Array.Empty<string>()));
    private Candidate SpellCandidate(StackItem st)
        => new(CandidateKind.Spell, st.StackId, new CharView(st.ControllerIndex,
            Cards.TryGet(st.DefinitionId, out var sd) && sd?.Types != null ? sd.Types : (IReadOnlyList<string>)Array.Empty<string>()));
    /// <summary>0.3.36 (702.6c): an equip quality, read through the full characteristics view (I21). True when there is none.</summary>
    private bool QualityMatches(CardDefinition def, GameObject o, int caster)
        => def.TargetQuality == null || TestIgnoreEquipQuality
           || Selectors.Matches(EffectHooks.ParseSelectorCached(def.TargetQuality), Amounts.PermanentCandidate(o, State, Cards, full: !TestQualityWithoutStats), new SelectorContext((TestE7aAblation & E7aAblation.AnotherIsAny) != 0 ? -1 : def.TargetSourceId, caster)); // 0.3.53: the source, for "another"
    /// <summary>TEST-ONLY ablation (0.3.36 §7): equip qualities are ignored; D127: and what a described target must be.</summary>
    internal static bool TestIgnoreEquipQuality;
    /// <summary>TEST-ONLY ablation (0.3.90): power, toughness and mana value are unknown where an activated ability's target is described, so "target creature with power 2 or less" never fits.</summary>
    internal static bool TestQualityWithoutStats;
    // A chosen target's selector is relative to the caster; target words name no `self`/`other`, so no source object.
    private static SelectorContext CasterContext(int caster) => new(-1, caster);
    private static bool TargetMatches(Selector? sel, Candidate c, int caster) => sel != null && Selectors.Matches(sel, c, CasterContext(caster));

    private ImmutableArray<TargetOption> LegalTargetOptions(CardDefinition def, int caster)
    {
        if (StackCopies.IsWord(def.TargetType)) return StackWordOptions(def.TargetType!, caster); // D116: before the card's own kind (an ability of an Aura)
        if (Auras.IsAura(def)) return AuraTargetOptions(def, caster); // D98 (303.4a)
        if (GraveyardCardTargetOf(def) is Selector gsel) return GraveyardTargetOptions(gsel, caster, -1); // 0.3.49 (v0.33, D84): an activated ability's card in your graveyard
        var b = ImmutableArray.CreateBuilder<TargetOption>();
        var sel = SpellTargetSelector(def);
        // 0.3.1 fix: LoseLife with a chosen player was missing here, so a targeted loseLife spell had no options (never castable).
        if (def.SpellTargetWord != null // 0.3.51 (v0.35): an E6b list spell's permanent target (its word's selector decides)
            || def.Effect is CardEffect.DestroyTargetCreature or CardEffect.CopyPermanent or CardEffect.DamageAny or CardEffect.AddCounters or CardEffect.MoveZoneTo
                or CardEffect.Attach // AE: equip targets a creature you control (the selector carries "you control")
                or CardEffect.GrantKeyword // G1: an artifact or creature you control (the selector decides)
                or CardEffect.Pump // 0.3.35: target creature
            || (def.Effect == CardEffect.LoseLife && def.TargetsRequired > 0))
        {
            // One-shot targeted effects (destroy, damage, counters, zone change) all
            // target a creature on the battlefield; hexproof applies equally (702.11).
            // DamageAny with targetType any/player/opponent additionally (or exclusively)
            // offers players; which permanents "any" means is the selector's (creatures and planeswalkers, 115.4).
            bool wantCreatures = def.TargetType is "creature" or "any" or "creatureYouControl" || def.SpellTargetWord != null
                || def.Effect == CardEffect.GrantKeyword // G1: permanents, the selector (artifact or creature you control) decides
                || (def.Effect == CardEffect.DestroyTargetCreature && def.TargetType is "permanent" or "artifact" or "enchantment") // 0.3.47 (v0.31): the word's selector decides
                || (def.Effect != CardEffect.DamageAny && def.TargetType is "" or null);
            if (wantCreatures) foreach (var id in State.Battlefield)
            {
                if (!State.Objects.TryGetValue(id, out var o)) continue;
                if (!TargetMatches(sel, PermanentCandidate(o), caster)) continue;
                if (!QualityMatches(def, o, caster)) continue; // 0.3.36 (702.6c): equip quality
                CardDefinition od;
                try { od = Cards.Get(o.DefinitionId); } catch { continue; }
                if (WhyUntargetable(o, caster, def.Colors) != null) continue; // 0.3.36: shroud, hexproof (I23), protection
                b.Add(new TargetOption(TargetType.Permanent, id, $"{od.Name} #{id}", WardFor(o, caster)));
            }
            if ((def.Effect == CardEffect.DamageAny && def.TargetType is "any" or "player" or "opponent")
                || (def.Effect == CardEffect.LoseLife && def.TargetType is "player" or "opponent"))
            {
                foreach (var p in State.Players)
                {
                    if (!p.IsAlive || PlayerUntargetable(p.Index, caster)) continue; // 702.11c
                    if (!TargetMatches(sel, PlayerCandidate(p.Index), caster)) continue;
                    b.Add(new TargetOption(TargetType.Player, p.Index, $"player {p.Name}"));
                }
            }
        }
        else if (def.Effect is CardEffect.CounterTargetSpell or CardEffect.CopySpell)
        {
            foreach (var st in State.Stack)
                if (st.Kind == StackItemKind.Spell && TargetMatches(sel, SpellCandidate(st), caster))
                {
                    string nm;
                    try { nm = Cards.Get(st.DefinitionId).Name; } catch { nm = st.DefinitionId; }
                    b.Add(new TargetOption(TargetType.StackItem, st.StackId, $"{nm} (stack #{st.StackId})"));
                }
        }
        return b.ToImmutable();
    }

    /// <summary>0.3.49 (v0.33, D84): an ability's spell view whose target is a card in its controller's graveyard (TargetType "card",
    /// the selector in TargetQuality, `zone` left out: the engine reads the graveyard from the shape).</summary>
    private static Selector? GraveyardCardTargetOf(CardDefinition def)
        => def.TargetType == "card" && def.TargetQuality != null ? EffectHooks.ParseSelectorCached(def.TargetQuality) : null;

    private string? ValidateTarget(CardDefinition def, Target t, int caster)
    {
        if (StackCopies.IsWord(def.TargetType)) return WhyNotStackWord(def.TargetType!, t, caster); // D116
        if (Auras.IsAura(def)) return t.Type == TargetType.Permanent ? WhyNotEnchant(def, t.Id, caster) : $"{def.Name} targets permanents (got {t.Type})."; // D98
        if (GraveyardCardTargetOf(def) is Selector gsel) // 0.3.49 (v0.33, D84; 115.1, 400.7): still that card, still in your graveyard
            return t.Type == TargetType.Card && GraveyardTargetLegal(gsel, t.Id, caster) ? null : $"Target {t.Type} {t.Id} is not a legal card in your graveyard.";
        var sel = SpellTargetSelector(def);
        if (def.SpellTargetWord != null) // 0.3.51 (v0.35, E6b): a permanent matching the word's selector (115.1, 608.2b)
        {
            if (t.Type != TargetType.Permanent) return $"{def.Name} targets permanents (got {t.Type}).";
            if (!State.Objects.TryGetValue(t.Id, out var wo) || wo.Zone != Zone.Battlefield) return $"Target permanent {t.Id} is no longer on the battlefield.";
            string wn = Cards.TryGet(wo.DefinitionId, out var wd) && wd != null ? wd.Name : wo.DefinitionId;
            if (!TargetMatches(sel, PermanentCandidate(wo), caster)) return $"Target {t.Id} ({wn}) is not a legal target ({def.SpellTargetWord}).";
            if (!QualityMatches(def, wo, caster)) return $"Target {t.Id} ({wn}) is no longer what this ability can target (115.1, 608.2b)."; // D108: "tapped creature"
            if (WhyUntargetable(wo, caster, def.Colors) is string whyw) return $"Target {wn} #{t.Id} {whyw}";
            return null;
        }
        switch (def.Effect)
        {
            case CardEffect.DestroyTargetCreature:
            case CardEffect.CopyPermanent:
            case CardEffect.DamageAny when def.TargetType is "creature":
            case CardEffect.AddCounters:
            case CardEffect.MoveZoneTo:
            case CardEffect.Attach: // AE: equip, a creature you control (702.6a)
            case CardEffect.GrantKeyword: // G1: an artifact or creature you control (0.3.35: or any creature)
            case CardEffect.Pump: // 0.3.35: target creature
                if (t.Type != TargetType.Permanent) return $"{def.Name} targets permanents (got {t.Type}).";
                if (!State.Objects.TryGetValue(t.Id, out var o) || o.Zone != Zone.Battlefield)
                    return $"Target permanent {t.Id} is no longer on the battlefield.";
                CardDefinition od;
                try { od = Cards.Get(o.DefinitionId); } catch { return $"Unknown target {t.Id}."; }
                if (!TargetMatches(sel, PermanentCandidate(o), caster))
                    return def.Effect == CardEffect.GrantKeyword && def.TargetType != "creature" ? $"Target {t.Id} ({od.Name}) is not an artifact or creature you control."
                        : def.Effect == CardEffect.DestroyTargetCreature && def.TargetType is "permanent" or "artifact" or "enchantment" ? $"Target {t.Id} ({od.Name}) is not a legal {def.TargetType} target." // 0.3.47
                        : $"Target {t.Id} ({od.Name}) is not a creature{(def.Effect == CardEffect.Attach ? " you control" : "")}.";
                if (!QualityMatches(def, o, caster)) return $"Target {t.Id} ({od.Name}) doesn't have this equip ability's quality (702.6c).";
                if (WhyUntargetable(o, caster, def.Colors) is string why1) return $"Target {od.Name} #{t.Id} {why1}";
                return null;
            case CardEffect.DamageAny when def.TargetType is "any":
                if (t.Type == TargetType.Player)
                    return (t.Id < 0 || t.Id >= State.Players.Length || !State.Players[t.Id].IsAlive)
                        ? $"Target player {t.Id} is not in the game." : PlayerUntargetable(t.Id, caster) ? $"Player {t.Id} has hexproof and can't be the target of an opponent's spell or ability (702.11c)." : null;
                if (t.Type != TargetType.Permanent) return $"{def.Name} targets creatures, planeswalkers or players (got {t.Type}).";
                if (!State.Objects.TryGetValue(t.Id, out var o2) || o2.Zone != Zone.Battlefield)
                    return $"Target permanent {t.Id} is no longer on the battlefield.";
                CardDefinition od2;
                try { od2 = Cards.Get(o2.DefinitionId); } catch { return $"Unknown target {t.Id}."; }
                if (!TargetMatches(sel, PermanentCandidate(o2), caster)) return $"Target {t.Id} ({od2.Name}) is not a creature or planeswalker.";
                if (WhyUntargetable(o2, caster, def.Colors) is string why2) return $"Target {od2.Name} #{t.Id} {why2}";
                return null;
            case CardEffect.DamageAny:
            case CardEffect.LoseLife:
                // targetType player/opponent: chosen player (opponents only for "opponent").
                if (t.Type != TargetType.Player) return $"{def.Name} targets a player (got {t.Type}).";
                if (t.Id < 0 || t.Id >= State.Players.Length || !State.Players[t.Id].IsAlive)
                    return $"Target player {t.Id} is not in the game.";
                if (PlayerUntargetable(t.Id, caster)) return $"Player {t.Id} has hexproof and can't be the target of an opponent's spell or ability (702.11c).";
                if (!TargetMatches(sel, PlayerCandidate(t.Id), caster))
                    return $"{def.Name} must target an opponent.";
                return null;
            case CardEffect.CounterTargetSpell:
            case CardEffect.CopySpell:
                if (t.Type != TargetType.StackItem) return $"Counterspells and spell-copies target spells on the stack (got {t.Type}).";
                if (!State.Stack.Any(st => st.StackId == t.Id && st.Kind == StackItemKind.Spell && TargetMatches(sel, SpellCandidate(st), caster)))
                    return $"Target spell (stack #{t.Id}) is no longer on the stack.";
                return null;
            default:
                return $"Card {def.Name} does not need targets.";
        }
    }

    private static string FormatPool(ManaPool p)
        => $"W{p.White} U{p.Blue} B{p.Black} R{p.Red} G{p.Green} C{p.Colorless}";

    // ============ auto-advance ============

    private void AutoAdvance()
    {
        AutoAdvanceCore();
        CheckSbaMark();
    }

    /// <summary>D1 bug trap (ruling 1641bdf, condition 2 re-ruled): the SBA mark may outlive AutoAdvance only while that SBA
    /// pass's own 616.1 request is pending. Anything else is an engine bug (I15: fail hard).
    /// Part C: the same holds for the batch context, and the request must be the batch's CURRENT one (`_sbaMarkRequest` is
    /// updated at each of its pauses). Also checked at every SubmitDecision return, since a resume that pauses again returns
    /// without AutoAdvance.</summary>
    private void CheckSbaMark()
    {
        if (_group != null && !Paused())
            throw new InvalidOperationException($"E1: trigger group '{_group.Kind}' outlived its event (pending {Pending?.GetType().Name ?? "none"}).");
        if (_sbaMark == null && _sbaBatch == null) return;
        if (_sbaMark != null && Paused() && Pending!.RequestId == _sbaMarkRequest) return; // a 616.1 (or 903.9b) pause of that pass
        if (_sbaMark != null && _sbaBatch == null && Pending is CommanderZoneChoiceRequest { Rule: Rule704_6d } cz && cz.RequestId == _sbaMarkRequest) return; // CZ: 704.6d asking
        throw new InvalidOperationException(_sbaMark == null
            ? "D1: SBA batch context outlived its pass."
            : $"D1: SBA fixed-point mark outlived its pass (pending {Pending?.GetType().Name ?? "none"}, request {(Pending as ReplacementOrderRequest)?.RequestId.ToString() ?? "-"}, mark request {_sbaMarkRequest?.ToString() ?? "-"}).");
    }

    private void AutoAdvanceCore()
    {
        int guard = 0;
        while (guard++ < 5000)
        {
            if (State.IsGameOver) { Pending = null; _cast = null; _pendingReplacement = null; _pendingCopyChoice = null; _search = null; _activation = null; _manaChoice = null; _sourceChoice = null; _sbaMark = null; _sbaMarkRequest = null; _sbaBatch = null; _group = null; _czAnswers = null; _triggerTargets = null; _optional = null; _myriad = null; return; }
            if (Pending is ReplacementOrderRequest or EntryChoiceRequest or ChooseCopyTargetsRequest or SearchLibraryRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest or CommanderZoneChoiceRequest) return; // unwound from a pause or a resolution-time choice (I)
            if (IsAbilityRequest(Pending)) return; // an activation's choice is open

            if (State.Status == GameStatus.PreGameMulligan)
            {
                if (!StepMulligan()) return;
                continue;
            }

            _paying = false; // 401.5: whatever was being paid for is done
            AddHiddenCardLookers(); // D110 (406.3)
            if (ExileUncontrolled()) continue; // D111 (800.4c)
            if (LinkedReturnStep()) continue; // 0.3.49 (v0.33, D84; 610.3): the linked-exile watcher, before state-based actions
            RemoveChangedFromCombat(); // D107 (506.4)
            if (!NothingNewToCheck() && SbaStep()) continue;
            _sbaClean = State;

            // 800.4j (§B3): the turn continues without an active player. Pre-Part-B behaviour only under the ablation.
            if ((TestBAblation & BAblation.EarlyNextTurn) != 0 && State.Status == GameStatus.InProgress && !State.Players[State.ActivePlayer].IsAlive)
            {
                int next = State.NextAliveAfter(State.ActivePlayer);
                Append(new TurnStartedEvent(0, State.TurnNumber + 1, next));
                continue;
            }

            if (State.QueuedTriggers.Length > 0)
            {
                if (!StepTriggers()) return;
                continue;
            }

            switch (State.Step)
            {
                case TurnStep.Untap:
                    Append(UntapStepNow(State.ActivePlayer)); // E10 (502.3)
                    GoToStep(NextUnskipped(State.Step));
                    continue;
                case TurnStep.Cleanup:
                    {
                        var ap = State.Players[State.ActivePlayer];
                        int excess = MaxHandSize(ap.Index) is int mh ? ap.Hand.Length - mh : 0; // 0.3.42 (§8; 402.2, 514.1)
                        if (excess > 0)
                        {
                            Pending = new DiscardRequest(NextReq(), ap.Index, excess, ap.Hand);
                            return;
                        }
                        // 514.2: "until end of turn" effects end (logged expiry),
                        // then damage wears off (incl. deathtouch marking).
                        foreach (var e in State.ContinuousEffects.Where(e => e.Duration == "untilEndOfTurn").ToArray())
                            if ((TestB6bAblation & B6bAblation.NoExpiry) == 0 || e.Origin != "resolution") // TEST-ONLY ablation (Batch6bTests)
                                Append(new ContinuousExpiredEvent(0, e.Id, "514.2: until-end-of-turn effects end"));
                        foreach (var e in State.ReplacementEffects.Where(e => e.Duration == "untilEndOfTurn").ToArray())
                            Append(new ReplacementExpiredEvent(0, e.Id, "514.2: until-end-of-turn replacements end"));
                        EndPermissionsAtCleanup(); // 0.3.42 (§6), D99
                        foreach (var hp in State.Players.Where(p => p.HexproofThisTurn).ToArray()) Append(new PlayerHexproofEvent(0, hp.Index, false)); // 514.2, 702.11c
                        foreach (var id in State.Battlefield.ToArray())
                            if (State.Objects.TryGetValue(id, out var o) && o.Damage > 0)
                                Append(new DamageMarkedEvent(0, id, 0)); // 514.2 (+ clears deathtouch marking)
                        AdvanceTurn();
                        continue;
                    }
            }

            // --- combat turn-based actions (before priority grant) ---
            if (State.Step == TurnStep.DeclareAttackers && State.Combat == null)
            {
                if (!StepDeclareAttackers()) return;
                continue;
            }
            if (State.Step == TurnStep.DeclareBlockers && State.Combat != null && !BlockersComplete())
            {
                if (!StepDeclareBlockers()) return;
                continue;
            }
            if ((State.Step == TurnStep.FirstStrikeDamage || State.Step == TurnStep.CombatDamage) && State.Combat != null)
            {
                if (_damageDealtFor != (State.TurnNumber, State.CombatPhasesThisTurn, State.Step))
                {
                    // Blocker order (pre-Foundations 509.2) is declared before damage is assigned.
                    int? needOrder = FirstAttackerNeedingOrder();
                    if (needOrder.HasValue)
                    {
                        var c = State.Combat;
                        var live = c.Blockers
                            .Where(b => b.AttackerId == needOrder.Value)
                            .Select(b => b.BlockerId)
                            .Where(LiveCombatant)
                            .ToImmutableArray();
                        Pending = new OrderBlockersRequest(NextReq(), c.AttackingPlayer, needOrder.Value, live);
                        return;
                    }
                    bool skip = State.Step == TurnStep.FirstStrikeDamage ? ShouldSkipFirstStrike() : ShouldSkipCombatDamage();
                    if (skip) { GoToStep(NextUnskipped(State.Step)); continue; }
                    if (State.Step == TurnStep.FirstStrikeDamage) RecordFirstStepStrikers(); // 0.3.38 (510.4)
                    DealCombatDamage(State.Step == TurnStep.FirstStrikeDamage);
                    if (Paused()) return; // remainder staged; resume sets the flag and continues
                    _damageDealtFor = (State.TurnNumber, State.CombatPhasesThisTurn, State.Step);
                    continue;
                }
            }

            if (State.PriorityPlayer < 0 || !AliveCheck(State.PriorityPlayer))
            {
                if (State.Step == TurnStep.Draw)
                {
                    // 103.8a: only a two-player game skips the first player's first draw; 103.8c: in other
                    // multiplayer games nobody skips it. Players never leaves State, so its length is the starting count.
                    bool skipFirstDraw = State.Players.Length == 2
                        && State.TurnNumber == 1 && State.ActivePlayer == FirstPlayerIndex();
                    if (!skipFirstDraw)
                    {
                        var ap = State.Players[State.ActivePlayer];
                        if (ap.IsAlive)
                        {
                            if (ap.Library.IsEmpty) Append(new DrawAttemptedEmptyEvent(0, ap.Index));
                            else
                            {
                                DrawN(ap.Index, 1, new DrawPhaseTail(State.ActivePlayer));
                                if (Paused()) return; // remainder carries the draw-step tail
                                continue; // tail already reset priority (once, as today)
                            }
                        }
                    }
                }
                int holder = State.ActivePlayer;
                if (!State.Players[holder].IsAlive) holder = State.NextAliveAfter(holder);
                Append(new PriorityResetEvent(0, holder));
                continue;
            }

            if (State.PassCount >= State.AliveCount)
            {
                if (!State.Stack.IsEmpty)
                {
                    ResolveTop();
                    continue;
                }
                else
                {
                    GoToStep(NextUnskipped(State.Step));
                    continue;
                }
            }

            if (_loop is { Running: true }) // D126
            {
                if (_answering) return; // DriveLoop goes on once this answer is logged
                if (LoopPasses()) { guard = 0; continue; } // a pass of the recorded round, made again
                if (_loop is { } run && AskOnlyAgain(run)) return;
            }
            EmitPriorityRequest();
            return;
        }
        throw new InvalidOperationException("AutoAdvance guard tripped (possible infinite loop).");
    }

    private int FirstPlayerIndex() => 0;

    private bool AliveCheck(int i) => i >= 0 && i < State.Players.Length && State.Players[i].IsAlive;

    private static TurnStep? NextUnskipped(GameState s, TurnStep from)
    {
        // 0.3.42 (§5; 500.8): an additional combat phase comes directly after this one (no main phase between).
        if (from == TurnStep.EndOfCombat && s.ExtraCombats > 0 && !TestNoExtraCombat) return TurnStep.BeginningOfCombat;
        var next = TurnStructure.Next(from);
        while (next.HasValue && s.StepsSkippedThisTurn.Contains(next.Value))
            next = TurnStructure.Next(next.Value);
        return next;
    }

    private TurnStep? NextUnskipped(TurnStep from) => NextUnskipped(State, from);

    /// <summary>Central step transition: appends the step event, fires due delayed triggers (603.7) and step triggers.</summary>
    private void GoToStep(TurnStep? next)
    {
        if (!next.HasValue) { AdvanceTurn(); return; }
        if (_marks.Count > 0) _marks.Clear(); // D126: a round stays within one step
        var sev = (StepAdvancedEvent)Append(new StepAdvancedEvent(0, next.Value));
        EndPermissionsAtEndStep(); // D99 (500.4): before anything triggers
        PutTurnLoreCounters(); // D118 (505.4): before anything triggers, so chapters and what this step sets off are put on the stack together
        FireDueDelayed(sev.Seq);
        FireStepTriggers(sev.Seq, next.Value);
    }

    private void FireDueDelayed(int stepSeq)
    {
        foreach (var d in State.DelayedTriggers.ToArray())
        {
            if (d.FireStep != State.Step || (d.YourStep || d.StepOf != null ? d.FireTurnNumber > State.TurnNumber || (d.StepOf ?? d.Controller) != State.ActivePlayer : d.FireTurnNumber != State.TurnNumber)) continue;
            Append(new DelayedTriggerFiredEvent(0, d.TriggerId));
            QueueTrigger(d.Controller, d.DefinitionId, d.SourceObjectId, d.TriggerName,
                d.Effect, d.EffectValue, stepSeq, d.LastKnown, null, fromDelayed: true, targetPlayer: d.EffectTargetPlayer, requiresCommander: d.RequiresCommander, amount: d.Amount);
        }
    }

    /// <summary>C0 F3 (walkthrough C §7): a step trigger's scope. self ≡ you = only the ability controller's own step ("at the
    /// beginning of your upkeep"); each = every player's step. Pre-fix the scope was parsed and dropped (every step fired).</summary>
    private bool StepScopeMatches(string scope, int controller, int activePlayer)
        => (TestCAblation & CAblation.DropStepScope) != 0 || scope == "each" || controller == activePlayer;

    private void FireStepTriggers(int stepSeq, TurnStep step)
    {
        // G1 (505.1a, 505.1b): "your first main phase" is Main1, the turn's only precombat main phase; Main2 is never it.
        TriggerEvent want = step == TurnStep.Upkeep ? TriggerEvent.Upkeep
            : step == TurnStep.End ? TriggerEvent.EndStep
            : step == TurnStep.BeginningOfCombat ? TriggerEvent.BeginningOfCombat // D104 (507.1): every combat phase of the turn
            : step == TurnStep.Main1 || (step == TurnStep.Main2 && (TestGAblation & GAblation.NotOnlyFirstMain) != 0) ? TriggerEvent.FirstMainPhase
            : TriggerEvent.None;
        if (want == TriggerEvent.None) return;
        if (want == TriggerEvent.EndStep) QueueMonarchDraw(stepSeq); // D112 (726.2)
        foreach (var id in TokenGroups.MayWatch(State, Cards, want))
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
            {
                if (tr.Source != null) continue; // E1: watcher abilities are detected per group (EngineWatchers)
                if (tr.Event != want) continue;
                int ctl = Ctl(o, StoredCtl.Triggers); // I23 (603.3a)
                if (!StepScopeMatches(tr.Scope, ctl, State.ActivePlayer)) continue; // C0 F3: "your upkeep" vs "each upkeep"
                QueueTrigger(ctl, def.Id, id, $"{def.Name} {want}",
                    tr.Effect, tr.EffectValue, stepSeq, EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, manaColor: tr.ManaColor, search: tr.Search, amount: tr.Amount, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
            }
        }
    }

    private bool StepMulligan()
    {
        var m = State.Mulligan;
        if (m == null) { BeginFirstTurn(); return true; }
        if (m.Position < m.Order.Length)
        {
            int pi = m.Order[m.Position];
            var pl = State.Players[pi];
            if (!pl.IsAlive) { Append(new MulliganKeptEvent(0, pi)); return true; }
            Pending = new MulliganRequest(NextReq(), pi, pl.Hand, pl.MulligansTaken);
            return false;
        }
        foreach (var pi in m.Order)
        {
            var pl = State.Players[pi];
            if (!pl.IsAlive) continue;
            if (pl.MulligansTaken > 0 && pl.Hand.Length == 7)
            {
                Pending = new BottomCardsRequest(NextReq(), pi, pl.MulligansTaken, pl.Hand);
                return false;
            }
        }
        BeginFirstTurn();
        return true;
    }

    private void BeginFirstTurn()
    {
        State = State with { Mulligan = null };
        Append(new TurnStartedEvent(0, 1, FirstPlayerIndex()));
    }

    /// <summary>The state in which the last check of state-based actions (704.3) found nothing. The check reads the state and nothing else, so while only priority has
    /// passed since, it has nothing to find. Engine memory, speed only.</summary>
    private GameState? _sbaClean;
    private bool NothingNewToCheck()
        => _sbaMark == null && _sbaClean is { } clean && (TestSbaAblation & SbaAblation.AlwaysCheck) == 0
            && (ReferenceEquals(clean, State) || (TestSbaAblation & SbaAblation.KeptWhenChanged) != 0 || (State with { PriorityPlayer = clean.PriorityPlayer, PassCount = clean.PassCount }) == clean);

    /// <summary>D1 (INT-1, `docs/cr/INTERPRETATIONS.md`): one SBA step with fixed-point detection. A replaced SBA counts as
    /// performed (704.3), so the check repeats; a pass that acted and left the whole state unchanged would repeat forever with
    /// only mandatory actions (a 616.1 order choice counts as mandatory, DECISIONS 2026-11-19), so the game is a draw (104.4b,
    /// 733.4). The test is state equality (the replay comparator), not a cap: any progress (a zone, life or effect change) is not
    /// a repeat. After a 616.1 pause the pass completes at resume, and the comparison runs at the top of the next step, before a
    /// second order request is asked. Returns true when the loop should re-run from the top.</summary>
    private bool SbaStep()
    {
        CheckStory(atSba: true); // E8a (702.195a, "any time"): the last chance before state-based actions, for a change no seam above saw
        if (_sbaMark != null && GameSerialization.StatesEqual(_sbaMark, State))
        {
            Append(new GameEndedEvent(0, null)); // 104.4b: a draw for the whole game; the loop top tears down (clears the mark)
            return true;
        }
        var before = State;
        if (RunSbaOnce())
        {
            if (Pending is CommanderZoneChoiceRequest { Rule: Rule704_6d } cz)
            {
                // CZ (704.6d): the check is asking before it acts; nothing changed, so it is not a pass that acted. The previous
                // pass's mark (if any) stays, re-keyed to this request (CheckSbaMark).
                if (_sbaMark != null) _sbaMarkRequest = cz.RequestId;
                return true;
            }
            _sbaMark = before;
            _sbaMarkRequest = Paused() ? Pending!.RequestId : null;
            return true;
        }
        _sbaMark = null;
        _sbaMarkRequest = null;
        return false;
    }

    /// <summary>One state-based-action check (704.3, D1 Part C): every applicable action is gathered from S0, the state at the
    /// start of the check, and performed as one event. Logged as a `StateBasedActionsEvent` marker (the group's first event,
    /// I16), the moves in S0 battlefield order (each its own 616.1 event through MoveZone), then one loss per loser in seat
    /// order (the creatures die first, then 800.4a removes the loser's objects and the triggers they control; two losses in a
    /// two-player game give a draw, 104.4a, through the applier). Nothing is re-read between members: replacements, LKI and
    /// leaves/dies abilities look back at S0 (INT-3, 603.10a), and members' source retirements wait for the batch end.
    /// Returns true if anything was gathered (INT-1: the batch acted).</summary>
    private bool RunSbaOnce()
    {
        var s0 = State;
        // CZ (704.6d): ask every offer of this check before anything is performed (the choice is part of the check, 704.3).
        var offers = CommanderReturnOffers(s0);
        var answers = _czAnswers ?? ImmutableDictionary<int, bool>.Empty;
        if (offers.FirstOrDefault(o => !answers.ContainsKey(o.Id)) is GameObject ask)
        {
            Pending = new CommanderZoneChoiceRequest(NextReq(), ask.OwnerIndex, ask.Id, Rule704_6d,
                $"Your commander {Cards.Get(ask.DefinitionId).Name} is in {(ask.Zone == Zone.Exile ? "exile" : "your graveyard")}: put it into the command zone? (704.6d)");
            return true;
        }
        _czAnswers = null;
        var toCommand = offers.Where(o => answers[o.Id]).Select(o => o.Id).ToList();
        foreach (var o in offers.Where(o => !answers[o.Id]))
            Append(new CommanderReturnDeclinedEvent(0, o.Id)); // not an action (704.3): the check isn't repeated for it
        var losers = new List<(int PlayerIndex, string Reason)>();
        foreach (var pl in s0.Players)
        {
            if (!pl.IsAlive) continue;
            if (pl.Life <= 0) losers.Add((pl.Index, "704.5a: life 0 or less"));
            else if (pl.AttemptedDrawFromEmpty) losers.Add((pl.Index, "704.5b: drew from an empty library"));
            else if (pl.PoisonCounters >= 10 && (TestE9bAblation & E9bAblation.NoPoisonLoss) == 0) losers.Add((pl.Index, "704.5c: ten or more poison counters"));
            // CZ (704.6c, 903.10a): 21 or more combat damage from one commander. A leaver's commander still counts (Q4, D-entry).
            else if (pl.CommanderDamage?.Any(d => d.Amount >= 21) == true) losers.Add((pl.Index, "704.6c: 21 combat damage from one commander"));
        }
        // Each object once, by the first rule that applies (f, then g, then j).
        var moveRule = new Dictionary<int, string>();
        var ruleOrder = new List<int>(); // gathering order (f, g, j): only the OnePerPass ablation reads it
        void Gather(TokenGroup g, string reason) { foreach (int id in g) if (moveRule.TryAdd(id, reason)) ruleOrder.Add(id); } // D122: the same rule for all of a group
        // 704.5f: toughness 0 or less (indestructible does not prevent this).
        bool walkers = Cards.AnyPlaneswalker, sagas = Cards.AnySaga; // D108, D118
        foreach (var g in TokenGroups.Each(s0))
        {
            var o = g.Rep;
            if (walkers && IsPlaneswalker(o) && Planeswalkers.LoyaltyOf(o) == 0) Gather(g, "704.5i: loyalty 0"); // D107: not destroyed, so indestructible doesn't help
            if (sagas && o.Counters != null && SagaIsOver(o)) Gather(g, "704.5s: sacrificed after its last chapter"); // D118
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null || !IsCreature(o)) continue;
            if (Tou(o) <= 0) Gather(g, "704.5f: toughness 0 or less");
        }
        // 704.5g: lethal damage; 704.5h: deathtouch (indestructible is not destroyed either way, 702.12).
        foreach (var g in TokenGroups.Each(s0))
        {
            var o = g.Rep;
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null || !IsCreature(o)) continue;
            if (HasKeyword(o, Keywords.Indestructible)) continue;
            int tough = Tou(o);
            if (tough > 0 && o.Damage >= tough) Gather(g, "704.5g: lethal damage");
            else if (o.Damage > 0 && o.DeathtouchDamage) Gather(g, "704.5g: deathtouch"); // logged reason text: kept for log bytes (the rule is 704.5h; O-34)
        }
        // 704.5j: legend rule. Every duplicate but the kept one (lowest id: the existing approximation of the player's choice).
        foreach (var pl in s0.Players)
        {
            if (!pl.IsAlive) continue;
            var groups = new Dictionary<string, List<int>>();
            foreach (var g in TokenGroups.Each(s0))
            {
                var o = g.Rep;
                // 704.5j: "a player controls two or more legendary permanents": the controller after layer 2 (DerivedController;
                // a control-changing static brings legends together). TestSbaAblation.StoredControllerLegend is the ablation.
                int ctl = (TestSbaAblation & SbaAblation.StoredControllerLegend) != 0 ? EffectHooks.StoredForAblation(o) : EffectHooks.DerivedController(o, s0, Cards);
                if (ctl != pl.Index) continue;
                // Copies share their model's name (707.2), so group by effective
                // name: a Clone of a legend collides with the legend itself.
                if (!EffectHooks.TryEffectiveDef(o, s0, Cards, out var def) || def == null || !def.IsLegendary) continue;
                if (!groups.TryGetValue(def.Name, out var l)) groups[def.Name] = l = new List<int>();
                foreach (int id in g) l.Add(id);
            }
            foreach (var kv in groups)
            {
                // D104: a permanent the rule doesn't apply to is in no group; read on the state before the batch (only where the rule would act, so it costs nothing elsewhere).
                if (kv.Value.Count > 1) kv.Value.RemoveAll(id => LegendRule.Exempts(s0.Objects[id], s0, Cards));
                if (kv.Value.Count > 1)
                {
                    kv.Value.Sort();
                    foreach (var id in kv.Value.Skip(1)) Gather(new TokenGroup(s0.Objects[id], null), "704.5j: legend rule");
                }
            }
        }
        foreach (var (id, why) in StrandedAuras(s0)) Gather(new TokenGroup(s0.Objects[id], null), why); // 704.5m (D98)
        if ((TestSbaAblation & SbaAblation.OnePerPass) != 0)
        {
            // Ablation: the pre-Part C shape, one action per check in rule order (losses first).
            if (losers.Count > 0) { losers.RemoveRange(1, losers.Count - 1); moveRule.Clear(); }
            else if (ruleOrder.Count > 0) { var keep = ruleOrder[0]; var r0 = moveRule[keep]; moveRule.Clear(); moveRule[keep] = r0; }
        }
        // 704.5n (AE): Equipment attached to a permanent it can't equip becomes unattached. An object that also leaves in this
        // batch (a 704.5j member) isn't unattached first: it leaves as a new object anyway (400.7).
        var unattach = IllegalAttachments().Where(id => !moveRule.ContainsKey(id)).ToList();
        // 704.5d / 111.7 (E1): a token in a zone other than the battlefield ceases to exist. Gathered from S0 in id order; a token
        // that dies in this batch reaches the graveyard now and ceases in the repeated check (704.3), after its dies/leaves
        // triggers triggered on the move (111.7's note).
        var ceased = (TestSbaAblation & SbaAblation.NoTokenCease) != 0 ? new List<GameObject>()
            : MadeSinceClean(s0, static o => o.IsToken && o.Zone != Zone.Battlefield).OrderBy(o => o.Id).ToList();
        if (losers.Count == 0 && moveRule.Count == 0 && unattach.Count == 0 && ceased.Count == 0 && toCommand.Count == 0) return false;
        var moves = s0.Battlefield.Where(moveRule.ContainsKey).Select(id => (id, moveRule[id]))
            .Concat(toCommand.Select(id => (id, "704.6d: commander to the command zone"))).ToImmutableArray();
        var actions = unattach.Select(id => new SbaAction("704.5n", id, null))
            .Concat(ceased.Select(o => new SbaAction("704.5d", o.Id, null)))
            .Concat(moves.Select(m => new SbaAction(Rule(m.Item2), m.id, null)))
            .Concat(losers.Select(l => new SbaAction(Rule(l.Reason), null, l.PlayerIndex))).ToImmutableArray();
        Append(new StateBasedActionsEvent(0, actions));
        _sbaBatch = new SbaBatch { S0 = s0, Members = moveRule.Keys.Concat(toCommand).ToImmutableHashSet() };
        OpenGroup("sba", s0); // E1 (INT-4): the batch is one event for watchers; members' LKI already reads S0 (INT-3)
        // 704.3: the unattaches are performed first. They are unreplaceable and never pause, and nothing later in the batch reads
        // them (moves, LKI and triggers look back at S0, INT-3), so the pause/resume staging (SbaBatchRemainder) is unchanged.
        foreach (var id in unattach) UnattachObject(State.Objects[id], "sba 704.5n");
        // 704.5d: ceasing is not a zone change (no 616.1 event, never pauses) and nothing later in the batch reads it, so like
        // the unattaches it is performed before the moves and the pause/resume staging (SbaBatchRemainder) is unchanged.
        foreach (var o in ceased) Append(new TokenCeasedEvent(0, o.Id, o.Zone));
        ContinueSbaBatch(moves, losers.ToImmutableArray());
        return true;

        static string Rule(string reason) => reason.Substring(0, reason.IndexOf(':'));
    }

    /// <summary>The objects a check may have to act on that the last check which found nothing (<see cref="_sbaClean"/>) can't have seen: an object that changes zones is a new object
    /// with a new id (400.7), and both <paramref name="wanted"/> (a token off the battlefield, 704.5d; a commander to offer back, 704.6d) come about by a zone change only. Speed only:
    /// the debug check beside it looks through every object.</summary>
    private IEnumerable<GameObject> MadeSinceClean(GameState s0, Func<GameObject, bool> wanted)
    {
        int from = _sbaClean is { } clean && (TestSbaAblation & SbaAblation.AlwaysCheck) == 0 ? clean.NextObjectId : 0;
        if ((TestSbaAblation & SbaAblation.MadeTooHigh) != 0) from++;
        else Debug.Assert(!s0.Objects.Values.Any(o => o.Id < from && wanted(o)), "an object from before the last clean check needs a look");
        if (s0.NextObjectId - from >= s0.Objects.Count) return s0.Objects.Values.Where(wanted);
        var made = new List<GameObject>();
        for (int id = from; id < s0.NextObjectId; id++) if (s0.Objects.TryGetValue(id, out var o) && wanted(o)) made.Add(o);
        return made;
    }

    private static bool Returnable(GameObject o) => o.CommanderKey != null && o.Zone is (Zone.Graveyard or Zone.Exile);

    /// <summary>CZ (704.6d): the commanders a check offers: in a graveyard or exile, owner still in the game, not declined since
    /// they got there (the flag; "put there since the last check" = "not yet offered at a check", walkthrough §3.1). Owners in
    /// APNAP order (101.4), then object id.</summary>
    private List<GameObject> CommanderReturnOffers(GameState s0)
    {
        if (!s0.CommandZoneMode) return new List<GameObject>();
        bool ignoreFlag = (TestCzAblation & CzAblation.NoDeclineFlag) != 0;
        int n = s0.Players.Length;
        return (ignoreFlag ? s0.Objects.Values.Where(Returnable) : MadeSinceClean(s0, static o => Returnable(o) && !o.CommanderReturnDeclined))
            .Where(o => s0.Players[o.OwnerIndex].IsAlive)
            .Where(o => o.Zone != Zone.Graveyard || s0.Players[o.OwnerIndex].Graveyard.Contains(o.Id))
            .OrderBy(o => (o.OwnerIndex - s0.ActivePlayer + n) % n).ThenBy(o => o.Id).ToList();
    }

    private SubmitResult SubmitCommanderZoneChoice(CommanderZoneChoiceRequest req, CommanderZoneChoiceResponse resp)
    {
        if (req.Rule == Rule903_9b)
        {
            // CZ part B: the replacement pass stopped for this answer. Re-run it from the rebuilt base event on live state with
            // every answer so far (I18); it commits, or asks again (a later change re-offers, Q5).
            var slot = _pendingReplacement;
            if (slot == null || slot.Resume.RequestId != req.RequestId)
                return SubmitResult.Fail($"Stale commander choice {resp.RequestId}; current is {(slot == null ? "none" : slot.Resume.RequestId.ToString())}.");
            Pending = null;
            _pendingReplacement = null;
            var staged = slot.Resume with { CommanderAnswers = slot.Resume.CommanderAnswers.Add(resp.ToCommandZone) };
            CommitReplacementResume(staged, staged.Order);
            if (Paused()) return SubmitResult.Success();
            AutoAdvance();
            return SubmitResult.Success();
        }
        if (req.Rule != Rule704_6d) return SubmitResult.Fail($"Commander choice for rule {req.Rule} is not supported.");
        _czAnswers = (_czAnswers ?? ImmutableDictionary<int, bool>.Empty).SetItem(req.ObjectId, resp.ToCommandZone);
        Pending = null;
        AutoAdvance(); // the check re-gathers from live state with the answers so far (I18)
        return SubmitResult.Success();
    }

    /// <summary>The batch's member moves from `moves` on, then its end. A 616.1 pause stages the rest as an SbaBatchRemainder
    /// and moves the INT-1 trap to the batch's current request.</summary>
    private void ContinueSbaBatch(ImmutableArray<(int ObjectId, string Reason)> moves, ImmutableArray<(int PlayerIndex, string Reason)> losers)
    {
        for (int i = 0; i < moves.Length; i++)
        {
            var (id, reason) = moves[i];
            // Defensive: members are all on the battlefield at S0 (704.6d members in a graveyard or exile) and only members move
            // until the batch ends.
            bool toCmd = reason.StartsWith("704.6d", StringComparison.Ordinal);
            if (!State.Objects.TryGetValue(id, out var o) || (toCmd ? o.Zone is not (Zone.Graveyard or Zone.Exile) : o.Zone != Zone.Battlefield)) continue;
            MoveZone(id, toCmd ? Zone.Command : Zone.Graveyard, null, reason);
            if (Paused())
            {
                _pendingReplacement!.SetRemainder(new SbaBatchRemainder(moves.RemoveRange(0, i + 1), losers));
                if ((TestSbaAblation & SbaAblation.NoMarkRequestUpdate) == 0)
                    _sbaMarkRequest = Pending!.RequestId; // a 616.1 order or a 903.9b answer
                return;
            }
        }
        EndSbaBatch(losers);
    }

    /// <summary>Batch end: the deferred source retirements (611.2a, 707), then the losses (800.4a; 104.4a through the applier).</summary>
    private void EndSbaBatch(ImmutableArray<(int PlayerIndex, string Reason)> losers)
    {
        var b = _sbaBatch ?? throw new InvalidOperationException("D1: SBA batch end without a batch.");
        _sbaBatch = null;
        CloseGroup("sba");
        foreach (var (id, reason) in b.Departed)
        {
            RetireSourceEffects(id, $"source left the battlefield ({reason})");
            RetireCopyOf(id, $"copy left the battlefield ({reason})");
        }
        foreach (var (p, reason) in losers)
            if (State.Players[p].IsAlive) Append(new PlayerLostEvent(0, p, reason));
        if (!losers.IsEmpty && !State.IsGameOver) { PassMonarchOn(); ExileLeftBehind(); } // D112 (726.4), D111 (800.4a)
    }

    /// <summary>Place queued triggers APNAP (603.3b). Returns false if a request was emitted.</summary>
    private bool StepTriggers()
    {
        if (State.QueuedTriggers.IsEmpty) return true;
        var order = new List<int>();
        for (int k = 0; k < State.Players.Length; k++)
        {
            int c = (State.ActivePlayer + k) % State.Players.Length;
            if (State.Players[c].IsAlive && State.QueuedTriggers.Any(t => t.Controller == c)) order.Add(c);
        }
        foreach (var pi in order)
        {
            var mine = State.QueuedTriggers.Where(t => t.Controller == pi).ToImmutableArray();
            if (mine.Length > 1)
            {
                Pending = new TriggerOrderRequest(NextReq(), pi,
                    mine.Select(t => t.TriggerId).ToImmutableArray(),
                    $"Order your {mine.Length} simultaneous triggers (APNAP 603.3b).") { Items = TriggerItems(pi, mine) };
                return false;
            }
        }
        // 0.3.28: placement may stop to ask a target (603.3d); the rest continues from SubmitTriggerTargets.
        var all = order.SelectMany(pi => State.QueuedTriggers.Where(t => t.Controller == pi).Select(t => t.TriggerId)).ToImmutableArray();
        return PlaceInOrder(all, resetPriority: true);
    }

    private void EmitPriorityRequest()
    {
        int pi = State.PriorityPlayer;
        if (SandboxPriorityRequest(pi)) return; // D67: in a preview nobody acts, so the request offers the pass only
        var pl = State.Players[pi];
        var avail = ImmutableArray.CreateBuilder<AvailableAction>();
        avail.Add(new AvailableAction(PriorityActionType.Pass, 0, ""));
        bool landNow = TurnStructure.IsMainPhase(State.Step) && pi == State.ActivePlayer && State.Stack.IsEmpty && HasLandPlayLeft(pl); // 116.2a, 305.2
        if (landNow)
        {
            foreach (var hid in pl.Hand)
            {
                if (!State.Objects.TryGetValue(hid, out var ho)) continue;
                CardDefinition def;
                try { def = Cards.Get(ho.DefinitionId); } catch { continue; }
                if (def.IsLand) avail.Add(new AvailableAction(PriorityActionType.PlayLand, hid, def.Id));
            }
        }
        foreach (var hid in pl.Hand)
        {
            if (!State.Objects.TryGetValue(hid, out var ho)) continue;
            CardDefinition def;
            try { def = Cards.Get(ho.DefinitionId); } catch { continue; }
            if (def.IsLand) continue;
            if (def.AdventureId is string advId && Cards.TryGet(advId, out var adv) && adv != null && CastableNow(pi, adv, hid))
                avail.Add(new AvailableAction(PriorityActionType.CastAdventure, hid, adv.Id) { TargetsRequired = AdventureTargetsOffered(adv, def) }); // F: 716.3, 716.3a (the Adventure's own timing/targets)
            if (!CastableNow(pi, def, hid)) continue;
            if (!SpellDiscardPayable(pi, def, hid)) continue; // 0.3.48 (D83; 601.2h, I15): a discard cost the hand can't pay
            avail.Add(new AvailableAction(PriorityActionType.CastSpell, hid, def.Id) { TargetsRequired = def.TargetsRequired });
        }
        AddExilePlayOffers(pi, landNow, avail); // 716.3d; D99 (701.18b)
        AddGraveyardCastOffers(pi, avail); // 0.3.42 (§6, 601.3): Norika's "cast target card from your graveyard this turn"
        // CZ (CR 903.8): a commander this player owns, from the command zone, at its normal timing.
        foreach (var cid in State.Command)
        {
            if (!State.Objects.TryGetValue(cid, out var co) || co.CommanderKey == null || co.OwnerIndex != pi) continue;
            if (!Cards.TryGet(co.DefinitionId, out var cdef) || cdef == null || cdef.IsLand || !CastableNow(pi, cdef, cid) || !SpellDiscardPayable(pi, cdef, cid)) continue;
            avail.Add(new AvailableAction(PriorityActionType.CastSpell, cid, cdef.Id) { TargetsRequired = cdef.TargetsRequired });
        }
        foreach (var bid in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(bid, out var bo)) continue;
            if (Ctl(bo, StoredCtl.Actions) != pi || bo.Tapped) continue; // I23 (602.2)
            CardDefinition def;
            try { def = Cards.Get(bo.DefinitionId); } catch { continue; }
            if (ManaTapSick(bo)) continue; // 0.3.33 (ruling 5d9d7e3): 302.6 for a land that is a creature (Dryad Arbor, an animated land)
            var mana = ManaAbilitiesOf(bo); // H1: one action per mana ability (305.6); index 0 serializes as before
            for (int mi = 0; mi < mana.Count; mi++) avail.Add(new AvailableAction(PriorityActionType.ActivateManaAbility, bid, def.Id, mi) { IsManaAbility = true });
        }
        var needsMana = new HashSet<AvailableAction>(ReferenceEqualityComparer.Instance);
        foreach (var (act, nm) in AvailableAbilities(pi)) // 0.3.1 (slice B1)
        {
            avail.Add(act);
            if (nm) needsMana.Add(act); // 0.3.32: offered only if a plan of {T}-only mana sources pays it (ruling f6653ff item 3)
        }
        bool canSorcery = CanPlaySorcerySpeed(pi);
        var offers = PriceActions(pi, avail.ToList(), needsMana); // 0.3.32: Payable/Affordable/ManaPlan
        Pending = new PriorityActionRequest(NextReq(), pi, State.Step, canSorcery, offers) { MustAct = MustActNow(pi, offers) };
    }

    private void AdvanceTurn()
    {
        if (State.IsGameOver) return;
        int nextActive;
        if (State.ExtraTurns.Count > 0)
        {
            nextActive = State.ExtraTurns[0];
            if (!State.Players[nextActive].IsAlive) nextActive = State.NextAliveAfter(nextActive);
        }
        else nextActive = State.NextAliveAfter(State.ActivePlayer);
        if (!State.Players[nextActive].IsAlive) return;
        Append(new TurnStartedEvent(0, State.TurnNumber + 1, nextActive));
    }

    private bool IsTargetLegal(Target t, CardDefinition forDef, int caster)
        => ValidateTarget(forDef, t, caster) == null;

    private LastKnownInfo FallbackLKI(string defId, int controller)
    {
        int p = 0, t = 0;
        bool leg = false;
        if (Cards.TryGet(defId, out var def) && def != null)
        {
            p = def.Power ?? 0; t = def.Toughness ?? 0; leg = def.IsLegendary;
        }
        return new LastKnownInfo(defId, controller, controller, false, 0, p, t, 0, leg);
    }

    /// <summary>CR 707.10a: a spell copy that would leave the stack ceases
    /// to exist instead of moving to any zone. The engine skips the zone
    /// move here; the copy's stack object is deleted by ApplyResolved
    /// (which removes a still-present IsCopy stack object when its item
    /// pops). Normal spells move to the graveyard as usual.</summary>
    private void FizzleSpell(StackItem top)
    {
        // 608.2b: fizzled spell goes to the graveyard, no other effect.
        // A fizzled copy ceases to exist instead (707.10a).
        var tail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Fizzle, null, null);
        MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "608.2b: fizzled", tail);
        if (Paused()) return; // tail ran inside on success (or staged on pause)
    }

    private void ResolveTop()
    {
        if (State.Stack.IsEmpty) return;
        var top = State.Stack[^1];
        TestOnResolveStart?.Invoke(this, top.StackId);
        if (!Cards.TryGet(top.DefinitionId, out var def) || def == null)
        {
            if (top.Kind == StackItemKind.Spell && State.Objects.TryGetValue(top.SourceObjectId, out _))
            {
                FizzleSpell(top);
                if (Paused()) return;
            }
            else
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
            return;
        }
        if (top.Kind == StackItemKind.ActivatedAbility) { ResolveActivated(top, def); return; } // 0.3.1: own legality (608.2b)
        if (top.Kind == StackItemKind.Spell && (def.Modal != null || top.Choices is { HasParts: true })) { ResolveSpellParts(top, def); return; } // D95
        bool needsTargets = def.TargetsRequired > 0 || top.Targets.Length > 0;
        // 0.3.28: a trigger's chosen target (TargetSpec) is checked against its own selector below, not the card's spell targeting.
        if (needsTargets && top.Targets.Length > 0 && top.TargetSpec == null)
        {
            bool anyLegal = false;
            foreach (var t in top.Targets)
                if (IsTargetLegal(t, def, top.ControllerIndex)) { anyLegal = true; break; }
            if (!anyLegal)
            {
                if (top.Kind == StackItemKind.Spell) { FizzleSpell(top); if (Paused()) return; }
                else Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
                return;
            }
        }
        // Triggered abilities.
        if (top.Kind == StackItemKind.TriggeredAbility)
        {
            // Intervening-if rechecked on resolution (603.4).
            if (top.ConditionControlsDef != null && !ControlsDef(top.ControllerIndex, top.ConditionControlsDef))
            {
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
                return;
            }
            if (top.RequiresCommander && !ControlsCommander(top.ControllerIndex))
            {
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
                return;
            }
            if (top.Condition != null && !TestTriggerConditionNoRecheck && !TriggerConditionHolds(top.Condition, top.ControllerIndex, top.SourceObjectId))
            {
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null)); // 0.3.37 (603.4)
                return;
            }
            // The effect to execute is stated on the stack item (carried from queue time);
            // the definition is consulted only for names/LKI fallback, never for what to do.
            // This matters for cards with several triggers (each resolves its own effect).
            if (top.DelayedUntilStep.HasValue && !top.FromDelayed)
            {
                int fireTurn = State.TurnNumber;
                var order = TurnStructure.AllSteps.IndexOf(State.Step);
                var fireOrder = TurnStructure.AllSteps.IndexOf(top.DelayedUntilStep.Value);
                if (order >= 0 && fireOrder >= 0 && order >= fireOrder) fireTurn++;
                LastKnownInfo lki = State.Objects.TryGetValue(top.SourceObjectId, out var so)
                    ? EffectHooks.LastKnownOf(so, State, Cards)
                    : FallbackLKI(def.Id, top.ControllerIndex);
                int tid = State.NextTriggerId;
                Append(new DelayedTriggerCreatedEvent(0, new DelayedTrigger(tid, top.ControllerIndex, def.Id,
                    top.SourceObjectId, top.TriggerName ?? $"{def.Name} delayed", top.Effect, top.EffectValue,
                    fireTurn, top.DelayedUntilStep.Value, lki, top.EffectTargetPlayer) { Amount = top.Amount }));
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Delayed, null, null));
                return;
            }
            if (top.Effect == CardEffect.AttachManyThenReflexive && top.Pump is { GroupTargetSpec: string amrGroup } amr && top.TargetSpec != null)
            {
                ResolveAttachManyThenReflexive(top, def, amr, amrGroup); // 0.3.42 (§10): Thorin
                return;
            }
            // 0.3.28 (608.2b, walkthrough §B): a chosen target is checked again; if every target is illegal the ability does nothing.
            if (top.TargetSpec != null && !top.Targets.IsEmpty && (TestTriggerTargetAblation & TriggerTargetAblation.NoResolutionRecheck) == 0)
            {
                var tsel = ParseTargetSpec(BoundSpec(top.TargetSpec, top.SourceObjectId));
                if (IsPerPlayerTarget(top.Pump) ? LegalPerPlayerTargets(top).IsEmpty : !top.Targets.Any(t => TriggerTargetLegal(tsel, t, top.ControllerIndex, top.SourceObjectId)))
                {
                    Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null));
                    return;
                }
            }
            // 0.3.53 (v0.36, E7a, D87; 608.2h, 118.12): an attach whose object the trigger saw is gone, or can't be made (701.3b), is not offered.
            if (AttachesTriggerObject(top) && !TriggerObjectAttachPossible(top)) { RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null); return; }
            if (AskTriggerOptional(top, def)) return; // 0.3.29 (603.5, 608.2d): "you may", asked on resolution after the 608.2b recheck
            if (AttachesTriggerObject(top))
            {
                ResolveTriggerObjectAttach(top); // 0.3.53 (v0.36, E7a): Hero's Blade, Hammer of Nazahn
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            if (top.Effect == CardEffect.AttachSourceTo && top.TargetSpec != null)
            {
                // 0.3.35 (ruling deb93ed-card-pool; 301.5b, 701.3a-c, 301.5c): attach the ability's source (an Equipment) to the target.
                // The source must still be that permanent (400.7: gone, or back as a new object: nothing); ResolveAttach does nothing for
                // a pairing 301.5c forbids or one already made (701.3b): the Equipment stays where it is (card rulings, Mithril Coat).
                if (!top.Targets.IsEmpty && State.Objects.TryGetValue(top.Targets[0].Id, out var newHost) && newHost.Zone == Zone.Battlefield
                    && State.Objects.TryGetValue(top.SourceObjectId, out var eq) && eq.Zone == Zone.Battlefield)
                    ResolveAttach(eq.Id, newHost, top.StackId);
                // 0.3.36 (§8.3; ruling 3e2c7b6 change 3): "That creature gains ..." happens whether or not the attach did (the Equipment
                // may be gone, 701.3b); the target was rechecked above (608.2b: an illegal target means nothing happens).
                if (top.Pump is { Word: "chosenTarget" } ce && !top.Targets.IsEmpty && State.Objects.TryGetValue(top.Targets[0].Id, out var ct) && ct.Zone == Zone.Battlefield)
                    GrantToObject(top, def, ce, ct.Id);
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            if (top.Effect == CardEffect.Attach && top.TargetSpec != null)
            {
                // 0.3.28 (701.3a-c, 301.5c): attach the target (an Equipment) to the ability's source. The source must still be that
                // permanent (400.7); ResolveAttach does nothing for an attachment already there (701.3b) or an illegal pairing (301.5c).
                if (!top.Targets.IsEmpty && State.Objects.TryGetValue(top.SourceObjectId, out var host) && host.Zone == Zone.Battlefield)
                    ResolveAttach(top.Targets[0].Id, host, top.StackId);
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            if (top.Effect == CardEffect.CastFromGraveyard && top.TargetSpec != null)
            {
                ResolveCastFromGraveyard(top); // 0.3.42 (§6, 601.3): Norika
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            if (top.Effect == CardEffect.DelayedDamage) { ResolveDelayedDamage(top); return; } // D99 (603.7)
            if (top.Effect == CardEffect.ReturnLinked) { ResolveReturnLinked(top); return; } // 0.3.49 (v0.33, D84; 603.7): Eerie Interlude's return
            if (top.Effect == CardEffect.AttackingCopies) { ResolveAttackingCopies(top); return; } // 0.3.42 (§9; 702.116a): myriad
            if (top.Effect is CardEffect.SacrificeMade or CardEffect.ExileMade) { ResolveMadeLeaves(top); return; } // D104 (603.7)
            if (top.Effect == CardEffect.ExileMarkedTokens) { ResolveExileMarked(top); return; } // 0.3.42 (§9): its end-of-combat exile
            if (top.Effect is CardEffect.ExtraCombat or CardEffect.UntapTriggerObject)
            {
                ResolveExtraCombat(top); // 0.3.42 (§5; 500.8, 701.26b): Genji Glove
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            if (top.Effect == CardEffect.MustBlock && top.Pump is { Word: "triggerObject" } mbe)
            {
                // 0.3.42 (v0.28, §3, D78; 509.1c): "target creature blocks it this turn if able": a requirement for the chosen creature
                // (rechecked above, 608.2b) and the trigger object, if that is still the same permanent (400.7). Read at blocks (509.1c).
                if (!top.Targets.IsEmpty && State.Objects.TryGetValue(top.Targets[0].Id, out var mbb) && mbb.Zone == Zone.Battlefield
                    && mbe.TriggerObject is int mba && State.Objects.TryGetValue(mba, out var mbo) && mbo.Zone == Zone.Battlefield)
                    Append(new BlockRequirementCreatedEvent(0, mbb.Id, mba, top.StackId));
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
                return;
            }
            // 0.3.25 (v0.18, 608.2h): a computed amount is read now, once, as the ability resolves; else the value stated at queue time.
            int tv = top.Amount is ComputedAmount tca ? AmountNow(tca, top.ControllerIndex, top.SourceObjectId, null, null) : top.EffectValue;
            if (top.Pump is AbilityEffect b2 && IsB2Effect(b2)) // 0.3.37: before the fixed-player damage branch below
            {
                if (!ResolveB2Effect(top, def, b2)) return;
            }
            else if (top.Effect == CardEffect.DrawCards)
            {
                DrawN(top.ControllerIndex, top.Amount != null ? tv : top.EffectValue <= 0 ? 1 : top.EffectValue,
                    new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDraw));
                if (Paused()) return; // tail ran inside DrawN on success (or rides the remainder)
            }
            else if (top.Effect == CardEffect.GainLife)
            {
                if (!GainLifeNPausable(top.ControllerIndex, Numbers.Add(State.Players[top.ControllerIndex].Life, tv),
                    new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityLife))) return;
            }
            else if (top.Effect == CardEffect.AddMana && top.ManaColor is ManaColor tmc)
            {
                // G1 (Glóin): a triggered ability that adds mana resolves from the stack (605.1b); the mana stays until the phase ends (106.4).
                Append(new ManaAddedEvent(0, top.ControllerIndex, tmc, top.EffectValue));
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.None), null)) return;
            }
            else if (top.Effect == CardEffect.Search && top.Search != null)
            {
                StartSearch(top.ControllerIndex, top.Search, top.StackId, new ResolveTriggerTail(top.StackId, SpellOutcome.ZoneChange)); // I
            }
            else if (top.Effect == CardEffect.DamageAny && top.EffectTargetPlayer == "self")
            {
                // 0.3.30 (v0.23): "it deals N damage to itself" — the ability's own source, only if it is still that permanent on the
                // battlefield (a source that left is a new object, 400.7). The one damage path (replacements, triggers, lifelink).
                var sdtail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDamage);
                if (State.Objects.TryGetValue(top.SourceObjectId, out var dso) && dso.Zone == Zone.Battlefield)
                {
                    if (!DealEffectDamagePausable(top.SourceObjectId, top.ControllerIndex, tv, null, top.SourceObjectId, top.StackId, sdtail)) return;
                }
                else if (!RunTail(sdtail, null)) return;
            }
            else if (top.Effect == CardEffect.DamageAny)
            {
                var players = PlayerSet(top.EffectTargetPlayer, top.ControllerIndex).ToImmutableArray();
                var dtail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDamage);
                OpenDamageGroup(); // E2 (INT-5): one "deals N damage to each ..." instruction is one event
                for (int i = 0; i < players.Length; i++)
                {
                    if (Amounts.RecountEachRecipient && top.Amount != null) tv = AmountNow(top.Amount, top.ControllerIndex, top.SourceObjectId, null, null); // test-only ablation (608.2h says once)
                    if (!DealEffectDamagePausable(top.SourceObjectId, top.ControllerIndex, tv, players[i], null, top.StackId))
                    {
                        _pendingReplacement!.SetRemainder(new DamageSetRemainder(
                            top.SourceObjectId, top.ControllerIndex, tv, top.StackId,
                            players.Skip(i + 1).ToImmutableArray(), dtail));
                        return;
                    }
                }
                CloseDamageGroup();
                if (!RunTail(dtail, null)) return;
            }
            else if (top.Effect == CardEffect.LoseLife)
            {
                var players = PlayerSet(top.EffectTargetPlayer, top.ControllerIndex).ToImmutableArray();
                var ltail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityLifeLoss);
                for (int i = 0; i < players.Length; i++)
                {
                    if (!LoseLifeNPausable(players[i], tv))
                    {
                        _pendingReplacement!.SetRemainder(new LifeSetRemainder(
                            tv, players.Skip(i + 1).ToImmutableArray(), ltail));
                        return;
                    }
                }
                if (!RunTail(ltail, null)) return;
            }
            else if (top.Effect == CardEffect.CreateToken && top.TokenId is string ttid)
            {
                // 0.3.27 (v0.20, ruling 708cf4d item 2): the one token path (I19: a replacement sink). The count is read now (608.2h).
                if (top.Pump is { AmountFromEvent: true } tpe) tv = tpe.EventAmount ?? 0; // 0.3.46: "that many" (stamped, D70)
                foreach (int p in PlayerSet(top.EffectTargetPlayer ?? "you", top.ControllerIndex))
                    if (tv > 0) CreateTokens(ttid, p, tv, top.StackId, $"{def.Name} creates tokens");
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.Token), null)) return;
            }
            else if (top.Effect == CardEffect.Transform)
            {
                // 0.3.38 (v0.27, §4, D73; 701.27a/c/g): the source turns over if it is still that permanent, it is a transforming
                // double-faced card (701.27b: otherwise nothing happens), and it has not transformed since this ability was put on
                // the stack (701.27g: the stamp is its TransformCount then, plus one).
                if (State.Objects.TryGetValue(top.SourceObjectId, out var tfo) && tfo.Zone == Zone.Battlefield
                    && ((TestB3AttackAblation & B3AttackAblation.TransformIgnoresStamp) != 0 || top.SourceTransformStamp == tfo.TransformCount + 1)
                    && Cards.TryGet(tfo.DefinitionId, out var tfd) && tfd != null
                    && (tfo.Transformed ? tfd.FrontFaceOf : tfd.BackFaceId) is string other)
                    Append(new TransformedEvent(0, tfo.Id, other, !tfo.Transformed, tfo.TransformCount + 1));
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.None), null)) return;
            }
            else if (top.Effect == CardEffect.Sacrifice)
            {
                // 0.3.27 (v0.20, 701.21a): "sacrifice it": the source, only if it is still that permanent on the battlefield under the
                // ability's controller (a source that left is a new object, 400.7; you sacrifice only your own permanents). The move is
                // routed (I6) and may pause; ContinueMoves stages the rest and runs the tail.
                var stail = new ResolveTriggerTail(top.StackId, SpellOutcome.ZoneChange);
                if (!TestSacrificeDoesNothing && State.Objects.TryGetValue(top.SourceObjectId, out var sso) && sso.Zone == Zone.Battlefield
                    && Ctl(sso, StoredCtl.Actions) == top.ControllerIndex)
                {
                    ContinueMoves(ImmutableArray.Create(new MoveIntent(top.SourceObjectId, Zone.Graveyard, top.StackId, "sacrificed", null, false, false, null)), stail);
                    if (Paused()) return;
                }
                else if (!RunTail(stail, null)) return;
            }
            else if (top.Effect != CardEffect.EffectList && top.Pump is { Word: "triggerObject" } toe) // 0.3.51: a list naming it runs below
            {
                // 0.3.36 (§8.2-8.3): the trigger object, if it is still that permanent (400.7: a new object is not it).
                var totail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
                if (toe.TriggerObject is int oid && State.Objects.TryGetValue(oid, out var tobj) && tobj.Zone == Zone.Battlefield)
                {
                    if (toe.Effect == CardEffect.DestroyTargetCreature)
                    {
                        if (!HasKeyword(tobj, Keywords.Indestructible)) // 702.12b
                        {
                            MoveZone(oid, Zone.Graveyard, top.StackId, "destroyed", tail: totail);
                            if (Paused()) return;
                            return;
                        }
                    }
                    else GrantToObject(top, def, toe, oid);
                }
                if (!RunTail(totail, null)) return;
            }
            else if (top.Effect != CardEffect.EffectList && top.Pump is { Word: "group" } ge)
            {
                // 0.3.36 (§8.4, 611.2c): the permanents matching the group now get +P/+T until end of turn; the set is locked.
                var gsel = EffectHooks.ParseSelectorCached(ge.GroupSelector!);
                var ctx = new SelectorContext(top.SourceObjectId, top.ControllerIndex);
                var ids = State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var go) && Selectors.Matches(gsel, Amounts.PermanentCandidate(go, State, Cards), ctx)).ToImmutableArray();
                int gseq = _seq; // 613.7b
                if (!ids.IsEmpty)
                    Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, top.SourceObjectId, def.Id, "modifyPT",
                        ge.Power, ge.Toughness, "group", ge.Duration ?? "untilEndOfTurn", null, false, gseq,
                        Origin: "resolution", AffectedIds: ids, CreatedTurn: State.TurnNumber)));
                if (!RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null)) return;
            }
            else if (top.Effect == CardEffect.EffectList && top.Pump is { List: { } tlist })
                ResolveTriggerList(top, def, tlist); // 0.3.46 (v0.30, D81; 608.2c): a triggered effect list, through the one runner
            else if (top.Effect == CardEffect.RollDice && top.Pump is AbilityEffect re)
            {
                // 0.3.30 (706): a triggered "roll a dN" is the activated roll effect (one code path, RunAbilityEffect); the effect rides the
                // stack item in the Pump slot (as a triggered pump does, 0.3.26).
                LastKnownInfo rlki = State.Objects.TryGetValue(top.SourceObjectId, out var rso)
                    ? EffectHooks.LastKnownOf(rso, State, Cards) : FallbackLKI(def.Id, top.ControllerIndex);
                var rrun = new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, def.Id, -1, null, rlki, new[] { re });
                RunAbilityEffects(rrun, 0, new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects));
            }
            else if (top.Effect == CardEffect.Pump && top.Pump is AbilityEffect pe)
            {
                // 0.3.26 (v0.19, 702.45a): "it gets +N/+N until end of turn" is the activated pump on its source (one code path,
                // EngineActivated.CreateResolutionEffect: a source that left is a new object, 400.7, and gets nothing).
                LastKnownInfo plki = State.Objects.TryGetValue(top.SourceObjectId, out var pso)
                    ? EffectHooks.LastKnownOf(pso, State, Cards) : FallbackLKI(def.Id, top.ControllerIndex);
                var prun = new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, def.Id, -1, null, plki, new[] { pe });
                RunAbilityEffects(prun, 0, new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects));
            }
            else
            {
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.None, null, null));
            }
            return;
        }
        // Spells.
        // Spell-granted shields (0.2.12): instantiate the spell's replacement
        // abilities BEFORE its own effect and tail move — after the fizzle
        // checks above, so fizzled/countered spells create nothing.
        if (def.IsSpell && def.Replacements?.Count > 0) CreateSpellShields(top, def);
        if (def.SpellEffects is { } slist) { ResolveSpellList(top, def, slist); return; } // 0.3.46 (v0.30, D81; 608.2b-c)
        // 0.3.25 (v0.18, 608.2h): a computed amount is read now, once, as the spell's effect is applied; else the fixed value.
        int sv = def.EffectAmount is ComputedAmount sca
            ? AmountNow(sca, top.ControllerIndex, top.SourceObjectId, top.Targets.FirstOrDefault(t => t.Type == TargetType.Permanent)?.Id, def, top.Choices?.X)
            : def.EffectValue;
        switch (def.Effect)
        {
            case CardEffect.None when def.IsCreature || def.IsLand || def.IsArtifact || def.IsEnchantment || def.IsPlaneswalker: // 608.3 / 303.2: a permanent spell enters
                {
                    if (Auras.IsAura(def) && !top.Targets.Any(t => IsTargetLegal(t, def, top.ControllerIndex))) // 608.3b: an Aura spell with an illegal target
                    { FizzleSpell(top); if (Paused()) return; break; }
                    bool wasCopy = State.Objects[top.SourceObjectId].IsCopy;
                    MoveZone(top.SourceObjectId, Zone.Battlefield, top.StackId,
                        "spell resolved", top.ControllerIndex, top.Choices?.Way == Ways.Sneak, // C1: enters tapped = a self entry; D114 (702.190b): or by sneak
                        tail: new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.EnterBattlefield, null, null) is var done && top.Choices?.Sneak is { } attacks ? new SneakInTail(attacks, top.SourceObjectId, done) : done);
                    if (Paused()) return; // tail ran inside on success (or staged on pause)
                    if (StackCopies.Off(StackCopies.Ablation.AuraCopyIsCreated) && Auras.IsAura(def) && wasCopy) // TEST-ONLY: also as "create a token"
                        MakeTokenCopy(EffectHooks.CopyValues(def.Id, null), top.ControllerIndex, false, "test", top.StackId);
                    break;
                }
            case CardEffect.Search when def.Search != null: // I (701.23): the spell moves to the graveyard after the search's tail
                StartSearch(top.ControllerIndex, def.Search, top.StackId,
                    new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.ZoneChange, null, null));
                return;
            case CardEffect.DrawCards:
                DrawN(top.ControllerIndex, sv,
                    new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.Draw, null, null));
                if (Paused()) return;
                break;
            case CardEffect.DestroyTargetCreature:
                {
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    // 702.12: indestructible permanents can't be destroyed; the spell still resolves.
                    bool indes = State.Objects.TryGetValue(tgt.Id, out var tvo) && HasKeyword(tvo, Keywords.Indestructible);
                    var dtail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                        top.StackId, SpellOutcome.Destroy, tgt.Id, null);
                    if (!indes)
                    {
                        MoveZone(tgt.Id, Zone.Graveyard, top.StackId, "destroyed", tail: dtail);
                        if (Paused()) return;
                    }
                    else if (!RunTail(dtail, null)) return;
                    break;
                }
            case CardEffect.CounterTargetSpell:
                {
                    int targetStack = top.Targets.Length > 0 ? top.Targets[0].Id : -1;
                    StackItem? tst = null;
                    foreach (var st in State.Stack)
                        if (st.StackId == targetStack && st.Kind == StackItemKind.Spell) tst = st;
                    if (tst == null) { FizzleSpell(top); if (Paused()) return; break; }
                    if (SpellCantBeCountered(tst)) // D106: the counterspell resolves, and that spell isn't countered
                    {
                        MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.None, null, null));
                        if (Paused()) return;
                        break;
                    }
                    MoveSpellToGraveyardOrCeasePausable(tst.SourceObjectId, top.StackId, "countered");
                    if (Paused())
                    {
                        // G0 (ruling eb03fc5): the counterspell's own move resumes through the same destination decision as the
                        // unpaused path (MoveSpellToGraveyardOrCeasePausable via ResolveSpellTail.SpellObjectIdToMove), so a
                        // resumed Adventure counterspell reads AsAdventure fresh and goes to exile with its permission (716.3d, I18).
                        _pendingReplacement!.SetRemainder((TestGAblation & GAblation.CounterResumeToGraveyard) != 0
                            ? new MoveListRemainder(
                                ImmutableArray.Create(new MoveIntent(top.SourceObjectId, Zone.Graveyard, top.StackId, "spell resolved", null, false, false, null)),
                                new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Counter, null, targetStack))
                            : new MoveListRemainder(ImmutableArray<MoveIntent>.Empty,
                                new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.Counter, null, targetStack)));
                        return;
                    }
                    var ctail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Counter, null, targetStack);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", ctail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.GainLife:
                if (!GainLifeNPausable(top.ControllerIndex, Numbers.Add(State.Players[top.ControllerIndex].Life, sv),
                    new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.None, null, null))) return;
                break;
            case CardEffect.DamageAny:
                {
                    if (top.Targets.Length > 0)
                    {
                        // Targeted (Bolt, Fireball): first still-legal target takes the damage (608.2b fizzle otherwise).
                        Target? tgt = null;
                        foreach (var t in top.Targets)
                            if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                        if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                        var dttail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                            top.StackId, SpellOutcome.Damage, tgt.Id, null);
                        if (tgt.Type == TargetType.Player)
                        {
                            if (!DealEffectDamagePausable(top.SourceObjectId, top.ControllerIndex, sv, tgt.Id, null, top.StackId, dttail)) return;
                        }
                        else
                        {
                            if (!DealEffectDamagePausable(top.SourceObjectId, top.ControllerIndex, sv, null, tgt.Id, top.StackId, dttail)) return;
                        }
                    }
                    else if (def.EffectGroupSelector != null)
                    {
                        // 0.3.38 (v0.27, §5): damage to each [selector], the one general path (Easy Pickings' alias included).
                        var dctail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.Damage, null, null);
                        if (!DamageEachPermanent(top.SourceObjectId, top.ControllerIndex, sv, def.EffectGroupSelector, top.StackId, dctail)) return;
                    }
                    else
                    {
                        // Fixed player set (e.g. "deals 2 damage to each opponent").
                        var dplayers = PlayerSet(def.EffectTargetPlayer, top.ControllerIndex).ToImmutableArray();
                        var dftail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                            top.StackId, SpellOutcome.Damage, null, null);
                        OpenDamageGroup(); // E2 (INT-5)
                        for (int i = 0; i < dplayers.Length; i++)
                        {
                            if (!DealEffectDamagePausable(top.SourceObjectId, top.ControllerIndex, sv, dplayers[i], null, top.StackId))
                            {
                                _pendingReplacement!.SetRemainder(new DamageSetRemainder(
                                    top.SourceObjectId, top.ControllerIndex, sv, top.StackId,
                                    dplayers.Skip(i + 1).ToImmutableArray(), dftail));
                                return;
                            }
                        }
                        CloseDamageGroup();
                        if (!RunTail(dftail, null)) return;
                    }
                    break;
                }
            case CardEffect.LoseLife:
                {
                    if (top.Targets.Length > 0)
                    {
                        // Targeted player (targetPlayer/targetOpponent): that player loses the life (119.3).
                        Target? tgt = null;
                        foreach (var t in top.Targets)
                            if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                        if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                        if (!LoseLifeNPausable(tgt.Id, sv,
                            new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                                top.StackId, SpellOutcome.LifeLoss, tgt.Id, null))) return;
                        break;
                    }
                    var lplayers = PlayerSet(def.EffectTargetPlayer, top.ControllerIndex).ToImmutableArray();
                    var lftail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                        top.StackId, SpellOutcome.LifeLoss, null, null);
                    for (int i = 0; i < lplayers.Length; i++)
                    {
                        if (!LoseLifeNPausable(lplayers[i], sv))
                        {
                            _pendingReplacement!.SetRemainder(new LifeSetRemainder(
                                sv, lplayers.Skip(i + 1).ToImmutableArray(), lftail));
                            return;
                        }
                    }
                    if (!RunTail(lftail, null)) return;
                    break;
                }
            case CardEffect.DestroyAll:
                {
                    // Wrath of God: every creature on the battlefield is destroyed.
                    // Each death flows through the single movedZone shape with the
                    // resolving stack as cause (same as SBA/spell deaths).
                    // Simultaneous destroy: process non-replacement-sources first
                    // so a Rest-style source still covers the whole batch (its
                    // entry retires with its own move, last).
                    var victims = State.Battlefield.ToArray();
                    // E1 (INT-4, 603.10a): one destroyAll resolution is one event. Its members' LKI and leaves-abilities look back
                    // to the state it began from; watchers are checked once at its end (FinishMassDestroyTail).
                    OpenGroup("destroyAll", State, victims.Where(id => State.Objects.TryGetValue(id, out var v0) && IsCreature(v0)
                        && !HasKeyword(v0, Keywords.Indestructible)).ToImmutableHashSet());
                    var isSource = new HashSet<int>(State.ReplacementEffects.Select(e => e.SourceObjectId));
                    var ordered = victims.OrderBy(id => isSource.Contains(id) ? 1 : 0).ToArray();
                    foreach (int id in ordered)
                    {
                        if (!State.Objects.TryGetValue(id, out var vo)) continue;
                        CardDefinition vd;
                        try { vd = Cards.Get(vo.DefinitionId); } catch { continue; }
                        if (!IsCreature(vo)) continue;
                        bool indes = HasKeyword(vo, Keywords.Indestructible);
                        if (!indes)
                        {
                            MoveZone(id, Zone.Graveyard, top.StackId, "destroyed");
                            if (Paused())
                            {
                                _pendingReplacement!.SetRemainder(new MassDestroyRemainder(top.StackId, top.SourceObjectId));
                                return;
                            }
                        }
                    }
                    if (!FinishMassDestroyTail(top.StackId, top.SourceObjectId)) return;
                    break;
                }
            case CardEffect.CreateToken:
                {
                    if (def.TokenId == null) { FizzleSpell(top); if (Paused()) return; break; }
                    foreach (int p in PlayerSet(def.EffectTargetPlayer, top.ControllerIndex))
                        CreateTokens(def.TokenId, p, sv, top.StackId, $"{def.Name} creates tokens");
                    var totail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Token, null, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", totail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.GrantKeyword:
                {
                    // G1 (Concerted Care; 611.2c, 613.1f): the target gains each keyword until end of turn, one resolution-created
                    // layer-6 effect per keyword; the affected set (the target) is locked now.
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    foreach (var kw in def.GrantedKeywords ?? new List<string>())
                    {
                        int seq = _seq; // 613.7b: the creating event's own Seq
                        Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, top.SourceObjectId, def.Id, "grantKeyword",
                            0, 0, SpellTargetWord(def), "untilEndOfTurn", null, false, seq, Keyword: kw,
                            Origin: "resolution", AffectedIds: ImmutableArray.Create(tgt.Id), CreatedTurn: State.TurnNumber)));
                    }
                    var gktail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.None, tgt.Id, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", gktail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.CantCast: // 0.3.42 (§4; 101.2): Silence
                    ApplyCantCast(top);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved",
                        new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.None, null, null));
                    if (Paused()) return;
                    break;
            case CardEffect.Pump:
                {
                    // 0.3.35 (ruling deb93ed-card-pool; 611.2c, 613.4c, 514.2): the target gets +P/+T until end of turn: one
                    // resolution-created layer-7c effect whose affected set (the target) is locked now. Illegal target: no resolution (608.2b).
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    int pseq = _seq; // 613.7b: the creating event's own Seq
                    Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, top.SourceObjectId, def.Id, "modifyPT",
                        def.SpellPumpPower, def.SpellPumpToughness, "targetCreature", "untilEndOfTurn", null, false, pseq,
                        Origin: "resolution", AffectedIds: ImmutableArray.Create(tgt.Id), CreatedTurn: State.TurnNumber)));
                    var ptail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.None, tgt.Id, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", ptail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.AddCounters:
                {
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    if (sv > 0 && State.Objects.TryGetValue(tgt.Id, out var co)) // 0.3.25: zero counters put nothing
                        Append(new CounterChangedEvent(0, tgt.Id, Numbers.Add(co.PlusOneCounters, sv)));
                    var actail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Counters, tgt.Id, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", actail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.MoveZoneTo:
                {
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    var dest = def.MoveDestination ?? Zone.Graveyard; // loader-guaranteed
                    string reason = dest switch
                    {
                        Zone.Hand => "returned to hand",
                        Zone.Graveyard => "put into graveyard",
                        Zone.Exile => "exiled",
                        Zone.Library => def.MoveToLibraryTop ? "put on top of library" : "put on the bottom of library",
                        Zone.Battlefield => "put onto the battlefield",
                        _ => "moved",
                    };
                    var mztail = new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved",
                        top.StackId, SpellOutcome.ZoneChange, tgt.Id, null);
                    MoveZone(tgt.Id, dest, top.StackId, reason, toTop: dest == Zone.Library && def.MoveToLibraryTop, tail: mztail);
                    if (Paused()) return;
                    break;
                }
            case CardEffect.CopyPermanent when def.IsCreature:
                {
                    // Clone (CR 707): enters the battlefield as a copy of target
                    // creature. Snapshot BEFORE our own entry (pure read; the
                    // move cannot affect the target). plusCounters ride 7d.
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    if (!State.Objects.TryGetValue(tgt.Id, out var to) || to.Zone != Zone.Battlefield)
                    { FizzleSpell(top); if (Paused()) return; break; }
                    var snap = EffectHooks.CopySnapshot(to, State, def.CopyExceptKeywords, def.CopyExceptTypes);
                    var mv = MoveZone(top.SourceObjectId, Zone.Battlefield, top.StackId,
                        "spell resolved", top.ControllerIndex, false, // tapped: read from the copied definition in MoveZone (614.12)
                        copy: snap,
                        tail: new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.EnterBattlefield, null, null),
                        postEnterCounters: def.CopyPlusCounters);
                    if (Paused()) return;
                    if (mv != null && mv.NewObject.Zone == Zone.Battlefield && def.CopyPlusCounters > 0)
                        Append(new CounterChangedEvent(0, mv.NewObject.Id, def.CopyPlusCounters));
                    break;
                }
            case CardEffect.CopyPermanent when !def.IsCreature:
                {
                    // Copy-token (CR 707): a non-creature spell creates a fresh
                    // token that enters as a copy of target creature. Snapshot
                    // BEFORE creating (pure read, like Clone). The token is
                    // fresh (TokenCreatedEvent, no zone move — so no
                    // AppendReplaced interaction), but the copy overlay is the
                    // identical CopyEntry machinery: chain resolution via
                    // CopySnapshot, reads via TryEffectiveDef, retirement on
                    // battlefield exit, player-gone filtering — all keyed by
                    // the new object id.
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    if (tgt == null) { FizzleSpell(top); if (Paused()) return; break; }
                    if (!State.Objects.TryGetValue(tgt.Id, out var to) || to.Zone != Zone.Battlefield)
                    { FizzleSpell(top); if (Paused()) return; break; }
                    var snap = EffectHooks.CopySnapshot(to, State, def.CopyExceptKeywords, def.CopyExceptTypes);
                    int nid = MakeTokenCopy(snap, top.ControllerIndex, Cards.Get(snap.CopiedDefId).EntersTapped, $"{def.Name} creates a token copy", top.StackId); // 614.12: the copy's definition, not the spell's
                    var ttail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.CopyToken, null, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", ttail);
                    if (Paused()) return;
                    if (def.CopyPlusCounters > 0)
                        Append(new CounterChangedEvent(0, nid, def.CopyPlusCounters));
                    break;
                }
            case CardEffect.CopySpell:
                {
                    // Twincast (CR 707.10): put a copy of target spell on the
                    // stack under our control (never cast: no trigger, no cost).
                    // Same-targets commits immediately; newTargets choose stages
                    // a resolution-time choice (707.10b) BEFORE anything
                    // commits — propose stages inputs only, resume commits the
                    // copy and runs the tail exactly once.
                    Target? tgt = null;
                    foreach (var t in top.Targets)
                        if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
                    StackItem? tst = null;
                    if (tgt != null)
                        foreach (var st in State.Stack)
                            if (st.StackId == tgt.Id && st.Kind == StackItemKind.Spell) tst = st;
                    if (tgt == null || tst == null) { FizzleSpell(top); if (Paused()) return; break; }
                    var cstail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.Copy, null, null);
                    if (def.CopyNewTargets == "choose" && tst.Choices?.Modes != null
                        && AskModalCopyTargets(new PendingCopyChoice(0, top.ControllerIndex, top.StackId, top.SourceObjectId, tst.StackId, tst.DefinitionId, cstail), tst)) return; // 700.2g
                    if (def.CopyNewTargets == "choose"
                        && Cards.TryGet(tst.DefinitionId, out var printedDef) && printedDef != null && AsCast(printedDef, tst.Choices?.Way) is var copiedDef // 702.96b: a copy of an overloaded spell has no targets
                        && copiedDef.TargetsRequired > 0 && !(copiedDef.AnyNumberOfTargets && tst.Targets.IsEmpty)) // 601.2c, 707.10c: as many targets as it has, never more
                    {
                        var options = LegalTargetOptions(copiedDef, top.ControllerIndex);
                        int? want = copiedDef.AnyNumberOfTargets && tst.Targets.Length > 1 ? tst.Targets.Length : null;
                        if (!options.IsEmpty && options.Length >= (want ?? 1))
                        {
                            // Any non-empty pool pauses — even a single option,
                            // even short of a future N>1 (cast-time
                            // TargetSelectionRequest behaves the same:
                            // BeginCast fails only on empty, SubmitTargets
                            // enforces the exact count). Zero options falls
                            // through to same-targets below: a choice among
                            // nothing is impossible, so the copy keeps the
                            // original targets and fizzles normally if illegal.
                            int reqId = NextReq();
                            _pendingCopyChoice = new PendingCopyChoice(reqId, top.ControllerIndex,
                                top.StackId, top.SourceObjectId, tst.StackId, tst.DefinitionId, cstail) { Count = want };
                            Pending = new ChooseCopyTargetsRequest(reqId, top.ControllerIndex,
                                tst.StackId, tst.DefinitionId, options) { Count = want };
                            return;
                        }
                    }
                    AppendSpellCopy(top.ControllerIndex, tst, tst.Targets, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", cstail);
                    if (Paused()) return;
                    break;
                }
            default:
                {
                    var ntail = new ResolveSpellTail(null, null, "", top.StackId, SpellOutcome.None, null, null);
                    MoveSpellToGraveyardOrCeasePausable(top.SourceObjectId, top.StackId, "spell resolved", ntail);
                    if (Paused()) return;
                    break;
                }
        }
    }
}
