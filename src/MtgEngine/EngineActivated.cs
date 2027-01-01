using System;
using System.Collections.Generic;
using System.Linq;
// Slice B1 (0.3.1): generic activated abilities (CR 602), costs (118, 601.2f-h via 602.2b), summoning sickness (302.6 / 602.5a),
// timing and use limits (602.5b, 602.5d), resolution and fizzle (608.2b), last-known information for a gone source (113.7a, 608.2h).
// Walkthrough: docs/walkthroughs/2026-11-14-slice-b.md (approved, ruling 50fa442).
//
// Order (walkthrough §1): every choice is made first and logs nothing but its DecisionLoggedEvent; then one uninterrupted commit:
// AbilityActivatedEvent (the item is on the stack, 602.2a) -> mana -> tap/untap -> remove counters -> pay life -> discard ->
// sacrifice self (the routed, pausable costs last) -> priority back to the activator (117.3c). A 616.1 pause inside a routed cost
// stages an ActivationRemainder of intent-only steps, each rebuilt from live state when it runs (I18).
using System.Collections.Immutable;

namespace MtgEngine;

/// <summary>Choices made so far for the activation in progress (engine memory, like PendingCast; nothing is logged until commit).</summary>
internal sealed record PendingActivation(int SourceObjectId, int AbilityIndex, int Player, ImmutableArray<Target> Targets, bool TargetsChosen,
    ImmutableArray<int>? DiscardIds, Dictionary<ManaColor, int>? GenericFrom, bool ManaChosen, ManaCost? LockedCost = null, ImmutableArray<ManaSourceOption>? ManaSources = null,
    ImmutableArray<string> HybridAs = default, ImmutableArray<int>? SacrificeIds = null, string? Alternative = null, int? Mode = null, int? X = null); // X: the number chosen for {X} (107.3a, D96). Mode: the mode chosen (700.2, D95) // E9a: Alternative, the way to pay chosen (null: not asked) // 0.3.49: SacrificeIds, a chosen sacrifice cost (D84) // 0.3.38: the hybrid halves chosen (D72) // 0.3.21: LockedCost; 0.3.34: ManaSources (601.2g)

/// <summary>A routed (pausable) cost still to pay: intent only. No proposed event, no Seq, no precomputed life total.</summary>
internal abstract record CostStep;
internal sealed record PayLifeStep(int Player, int Amount) : CostStep;
/// <summary>Discard (hand -> graveyard) or sacrifice (battlefield -> graveyard) of one object, paid by Player.</summary>
internal sealed record CostMoveStep(int ObjectId, Zone From, int Player, string Reason, Zone To = Zone.Graveyard) : CostStep;

/// <summary>New pause shape (walkthrough §4): the activation's item is on the stack, these routed costs remain, then Tail.</summary>
internal sealed record ActivationRemainder(int StackId, ImmutableArray<CostStep> Steps, ReplacementTail Tail) : ReplacementRemainder;
/// <summary>End of an activation: the activator receives priority (117.3c).</summary>
internal sealed record ActivationTail(int StackId, int Controller) : ReplacementTail;

/// <summary>0.3.2: one run of an ability's effect list (a resolving stack ability, or a mana ability with StackId -1).
/// Engine memory only (rides tails/remainders); each effect reads live state when it runs (I18).</summary>
internal sealed record AbilityRun(int StackId, int Controller, int SourceId, string DefId, int AbilityIndex, Target? Target,
    LastKnownInfo? SourceLki, IReadOnlyList<AbilityEffect> Effects, bool LastOptionalDeclined = false, // 0.3.29: "if you do" reads it
    ImmutableArray<Target>? AllTargets = null, // 0.3.49 (v0.33, D84): an any-number spell's legal targets (601.2c); null = Target alone
    int? TriggerObject = null, // 0.3.51 (v0.35, E6b): the object a triggered list's trigger saw (stamped at queue time, I7)
    int? RollSeq = null, string? ChosenColor = null, string? ChosenType = null, int? PaidSeq = null,
    int? EventPlayer = null, // E9b: the trigger event's player ("that player"), stamped at queue time (I7)
    ImmutableArray<int>? DestroyVictims = null, ImmutableArray<int>? GroupSet = null, // GroupSet: D133, the permanents one sentence is about
    int? EventAmount = null, int? DiscardedThisWay = null, bool GiftPromised = false, int? X = null, ImmutableArray<int>? Exiled = null, ImmutableArray<(int Id, int Controller)>? LeftBy = null, (int Id, int Seq)? Made = null); // Exiled: the cards this run's exileTop took, in exile (D99). // X: the number chosen for {X} (107.3a, D96) // E10: the trigger event's amount (stamped at queue time, I7); how many cards this run discarded ("this way") // // E9b (701.8a): the permanents this run's mass destroys set out to destroy; how many were is read from the log // 0.3.51 (v0.35, E6b, D86): the Seq of this run's last logged roll ("the result", 706.2)
// E8b: ChosenColor / ChosenType below: the word this run's `choose` was answered with (608.2d). PaidSeq: the Seq of this resolution's payment, if made (118.12).
/// <summary>Continue an ability's effect list at Next, then Final (effects run in order, 608.2c; a pause in one rides this).</summary>
internal sealed record AbilityEffectsTail(AbilityRun Run, int Next, ReplacementTail Final) : ReplacementTail;
/// <summary>D132 (701.6a): a list's countered spell has left its place on the stack for another zone; it leaves the stack, and the list goes on.</summary>
internal sealed record CounteredTail(int StackId, ReplacementTail Then) : ReplacementTail;
/// <summary>A pending "add {R} or {W}" choice (605.3b: the mana ability is resolving): the run, the effect, what follows.</summary>
/// <summary>Ability damage to a fixed player set from a gone source (LKI keywords), one player per step.</summary>
internal sealed record DamagePlayersTail(int SourceId, int Controller, int Amount, int Cause, LastKnownInfo Lki, ImmutableArray<int> Players, ReplacementTail Next) : ReplacementTail;
internal sealed record PendingManaChoice(AbilityRun Run, AbilityEffect Effect, ReplacementTail Next);
/// <summary>0.3.42 (D76): a pending source choice (609.7a) of a resolving ability: the run, what follows.</summary>
internal sealed record PendingSourceChoice(AbilityRun Run, ReplacementTail Next);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (0.3.38, rule 8): a v0.6 activateIf is ignored (the ability activates whatever the condition).</summary>
    internal static bool TestActivateIfIgnored;

    private PendingActivation? _activation; // non-null iff Pending is an Ability* request

    /// <summary>Test/ValidateState accessor: the activation whose choices are being made, if any.</summary>
    internal (int SourceObjectId, int AbilityIndex, int Player)? StagedActivation
        => _activation == null ? null : (_activation.SourceObjectId, _activation.AbilityIndex, _activation.Player);

    /// <summary>Test/ValidateState accessor (0.3.28): the trigger whose target is being chosen (603.3d), if any.</summary>
    internal int? StagedTriggerTarget => _triggerTargets?.TriggerId;

    /// <summary>Test/ValidateState accessor: the stack id an ActivationRemainder is paying for, if a 616.1 pause staged one.</summary>
    internal int? StagedActivationRemainderStackId
    {
        get
        {
            // Wherever it waits: behind an inner loop's rest, or carried as a tail (D125).
            static int? In(ReplacementRemainder? r) => r switch
            {
                ActivationRemainder ar => ar.StackId,
                InsteadEmissionRemainder ie => In(ie.After) ?? Behind(ie.Tail),
                BothRemainders b => In(b.First) ?? In(b.Then),
                TailRemainder t => Behind(t.Tail),
                DrawListRemainder d => Behind(d.Tail),
                MoveListRemainder m => Behind(m.Tail),
                _ => null,
            };
            static int? Behind(ReplacementTail t) => t is RemainderTail rt ? In(rt.After) : null;
            return _pendingReplacement?.Resume is { } s ? In(s.Remainder) ?? Behind(s.Tail) : null;
        }
    }

    /// <summary>TEST-ONLY seam (ablation of the "unpayable at resume" assert): rewrites a remaining cost step just before it
    /// runs on the resume path. Null in production; never set by engine code (I1 IL scan).</summary>
    internal Func<CostStep, CostStep>? TestCostStepRewrite { get; set; }

    private static bool IsAbilityRequest(DecisionRequest? r) => r is AbilityTargetsRequest or ChooseModesRequest { SpellObjectId: null } or AlternativeCostRequest { SpellObjectId: null } or AbilityCostChoiceRequest or AbilityManaPaymentRequest or ManaChoiceRequest or ChooseManaMixRequest or OptionalEffectRequest or ChooseSourceRequest
        or ChooseObjectsRequest or DiscardRequest { Reason: not null } // 0.3.48 (D83): an effect's choice is open
        or ScryRequest // 0.3.50 (v0.34)
        or FreeCastRequest // D100
        or ManaSourcesRequest { SourceStackId: not null } // E8b (608.2g)
        or ChooseWordRequest or LibraryLookRequest or ProliferateRequest; // E8b

    private PendingSourceChoice? _sourceChoice; // 0.3.42: non-null iff Pending is a ChooseSourceRequest

    /// <summary>Test/ValidateState accessor (0.3.42): the ability whose source choice is pending, if any.</summary>
    internal (int SourceObjectId, int AbilityIndex, int Player)? StagedSourceChoice
        => _sourceChoice == null ? null : (_sourceChoice.Run.SourceId, _sourceChoice.Run.AbilityIndex, _sourceChoice.Run.Controller);

    private PendingManaChoice? _manaChoice; // non-null iff Pending is a ManaChoiceRequest or a ChooseManaMixRequest

    /// <summary>Test/ValidateState accessor: the source of the mana ability whose color choice is pending, if any.</summary>
    internal (int SourceObjectId, int AbilityIndex, int Player)? StagedManaChoice
        => _manaChoice == null ? null : (_manaChoice.Run.SourceId, _manaChoice.Run.AbilityIndex, _manaChoice.Run.Controller);

    // ------------------------------------------------------------------ lookup
    /// <summary>The definition an object's activated abilities come from: its copiable values (CR 707.2, layer 1 / 613.1a), i.e. the
    /// copied definition when the object is a copy, else its printed one. Layer 6 removal is applied by the callers (613.1f).</summary>
    private bool AbilityDefOf(GameObject o, out CardDefinition d)
    {
        d = null!;
        if (!EffectHooks.TryEffectiveDef(o, State, Cards, out var e) || e == null) return false;
        var acts = EffectHooks.EffectiveActivated(o, e, State, Cards); // 0.3.36: granted abilities follow the printed ones (113.10)
        d = ReferenceEquals(acts, e.Activated) ? e : e with { Activated = acts };
        return true;
    }

    /// <summary>TEST-ONLY (0.3.41, ask 1's agreement test): the engine's own 605.1a answer for this object's ability, or null.</summary>
    internal bool? AbilityIsManaForTest(int objId, int idx) => TryAbility(objId, idx, out _, out _, out var ab) ? ab.IsManaAbility : null;

    private bool TryAbility(int objId, int idx, out GameObject obj, out CardDefinition def, out ActivatedDef ab)
    {
        obj = null!; def = null!; ab = null!;
        if (!State.Objects.TryGetValue(objId, out var o)) return false;
        if (!AbilityDefOf(o, out var d) || d.Activated == null) return false;
        if (idx < 0 || idx >= d.Activated.Count) return false;
        if (o.Zone == Zone.Battlefield && d.Activated[idx].GrantedFrom == null && EffectHooks.AbilitiesRemoved(o, State, Cards)) return false; // 613.1f: layer 6 removed them (a later grant stays, GrantedAbilitiesOf)
        obj = o; def = d; ab = d.Activated[idx];
        return true;
    }

    /// <summary>The ability seen as the one-effect spell with the same effect: target legality and resolution reuse the spell code.</summary>
    /// <summary>The ability's targeted (or first) effect seen as the one-effect spell with the same effect: target legality reuses
    /// the spell code. The layer effects target "target creature" exactly like addCounters, so they borrow its legality.</summary>
    private CardDefinition AbilityAsSpell(CardDefinition def, ActivatedDef ab, int sourceId)
    {
        var p = ab.Primary;
        // 0.3.36 (702.16b): an ability's "spell view" carries its SOURCE's colours (layer 5; the last known when the source is gone, D100),
        // which the target check reads for protection.
        var cols = SourceColorsNow(sourceId).ToList();
        var eff = p.Effect is CardEffect.Pump or CardEffect.GrantKeyword or CardEffect.GainControl or CardEffect.TapTarget or CardEffect.Goad or CardEffect.GrantAbility or CardEffect.ChangeTypes ? CardEffect.AddCounters : p.Effect;
        return def with
        {
            Effect = eff, EffectValue = p.Value, TargetsRequired = p.TargetsRequired, TargetType = p.TargetType,
            EffectTargetPlayer = p.TargetPlayer, CounterKind = p.CounterKind, Colors = cols, TargetQuality = p.TargetQuality, SpellTargetWord = p is { TargetType: "permanent", TargetQuality: not null } ? "targetPermanent" : def.SpellTargetWord, TargetSourceId = sourceId, EnchantSelector = null, // D98: the Aura's own enchant is not its ability's target
        };
    }

    // ------------------------------------------------------------------ 302.6 / 602.5a
    /// <summary>CR 302.6 / 602.5a: a creature is "sick" unless it has been under its controller's control continuously since
    /// that player's most recent turn began (haste excepts, 702.10b-c). Entering counts from its entry turn; a control change
    /// counts from the timestamp of the layer-2 effect that applies to it. A player whose turn has not begun has no such turn.</summary>
    private bool IsSummoningSick(GameObject o)
    {
        if (HasKeyword(o, Keywords.Haste)) return false;
        int c = EffectHooks.DerivedController(o, State, Cards);
        var mark = State.TurnMarks?.FirstOrDefault(m => m.Player == c);
        // No mark: a pre-B state keeps the old rule; otherwise the controller's turn has not begun yet, so nothing is unsick.
        if (mark == null) return State.TurnMarks == null ? o.EnteredTurnNumber == State.TurnNumber : true;
        if (o.EnteredTurnNumber >= mark.TurnNumber) return true;
        foreach (var e in State.ContinuousEffects)
            if (e.Layer == 2 && (e.CreatedTurn is int ct ? ct >= mark.TurnNumber : e.Timestamp > mark.Seq)
                && EffectHooks.EntryAppliesTo(e, o, State, Cards)) return true;
        return false;
    }

    // ------------------------------------------------------------------ legality (offer and submit)
    // map: cost sacrifice, cost discard, cost removeCounters, cost loyalty
    /// <summary>Null when the ability can be activated now (targets aside), else the reason (602.5, 118.3, 119.4, 302.6).</summary>
    private string? WhyCannotActivate(int player, int objId, int idx, bool ignoreMana = false, bool withSources = false, bool printedOnly = false)
    {
        if (!TryAbility(objId, idx, out var o, out var def, out var ab)) return $"Object {objId} has no activated ability #{idx}.";
        if (!printedOnly) ab = EasiestWay(player, ab); // E9a: {0} is payable whenever the printed cost is
        if (!def.Supported) return $"{def.Name} is not supported by engine {EngineVersion.Current}: {def.UnsupportedReason}.";
        string name = $"{def.Name} #{objId}";
        if (!HasLegalMode(def, ab, objId, player)) return $"{name}: no mode of this ability has a legal target (700.2a).";
        if (ab.Zone == "battlefield")
        {
            if (o.Zone != Zone.Battlefield) return $"{name} is not on the battlefield.";
            if (EffectHooks.Ctl(o, State, Cards, StoredCtl.Actions) != player) return $"You do not control {name} (602.2)."; // I23
        }
        else if (ab.Zone == "graveyard") // 0.3.49 (v0.33, D84; 113.6, 602.2): an ability that works only while its card is in your graveyard
        {
            if (o.Zone != Zone.Graveyard || o.OwnerIndex != player || !State.Players[player].Graveyard.Contains(objId)) return $"{name} is not in your graveyard.";
        }
        else if (o.Zone != Zone.Hand || !State.Players[player].Hand.Contains(objId)) return $"{name} is not in your hand.";
        if (ab.Timing == "sorcery" && !CanPlaySorcerySpeed(player) && !EquipAtInstantSpeed(player, ab)) // E9a row 2
            return $"{name}: activate only as a sorcery (602.5d): your main phase, empty stack.";
        if (ab.Costs.Loyalty is int loyalty && WhyNotLoyalty(player, o, loyalty, idx, name) is { } notNow) return notNow; // D107
        if (ab.OncePerTurn && State.ActivationsThisTurn?.Contains(new ActivationUse(objId, idx)) == true)
            return $"{name}: this ability was already activated this turn (602.5b).";
        if (ab.IfControlsDef != null && !ControlsDef(player, ab.IfControlsDef)) return $"{name}: activation condition not met.";
        if (ab.IfControlsCommander && !ControlsCommander(player)) return $"{name}: activation condition not met (you control no commander).";
        if (ab.IfCondV06 != null && !TestActivateIfIgnored && !V06ConditionHolds(ab.IfCondV06, player, objId)) return $"{name}: activation condition not met (602.5).";
        var k = ab.Costs;
        bool onBf = o.Zone == Zone.Battlefield;
        if (k.Tap || k.Untap)
        {
            if (!onBf) return $"{name} can't be tapped or untapped: it is not a permanent (118.3).";
            if (k.Tap && o.Tapped) return $"{name} is already tapped (118.3).";
            if (k.Untap && !o.Tapped) return $"{name} is untapped and can't pay {{Q}} (118.3).";
            if (IsCreature(o) && IsSummoningSick(o)) return $"{name} has summoning sickness (302.6, 602.5a).";
        }
        if (k.Exert && !onBf) return $"{name} can't be exerted: it is not a permanent (701.43c).";
        if (k.ExileSelf && !onBf) return $"{name} can't be exiled: it is not on the battlefield (118.3)."; // D109
        if (k.SacrificeSelf && !onBf) return $"{name} can't be sacrificed: it is not a permanent (701.21a).";
        if (k.RemoveP1P1 > 0 && (!onBf || o.PlusOneCounters < k.RemoveP1P1)) return $"{name} has fewer than {k.RemoveP1P1} +1/+1 counters (118.3).";
        if (k.RemoveNamed is { } rn && (!onBf || NamedCounters.CountOf(o, rn.Name) < rn.Count)) return $"{name} has fewer than {rn.Count} {rn.Name} counters (118.3).";
        if (k.RemoveXKind != null && !onBf) return $"{name} has no counters to remove: it is not a permanent (118.3).";
        if (k.DiscardSelf && !(o.Zone == Zone.Hand && State.Players[player].Hand.Contains(objId))) return $"{name} is not in your hand to discard (118.3).";
        if (k.DiscardCount > 0 && DiscardCandidates(player, objId, ab).Length < k.DiscardCount) return $"Not enough cards in hand to discard {k.DiscardCount} (118.3).";
        if (k.PayLife > 0 && State.Players[player].Life < k.PayLife) return $"Can't pay {k.PayLife} life with {State.Players[player].Life} (119.4).";
        if (k.SacrificeSelector != null && SacrificeCandidates(player, k.SacrificeSelector).Length < k.SacrificeCount) return $"{name}: you control {(k.SacrificeCount == 1 ? "nothing" : "too few permanents")} to sacrifice for its cost (118.3, 701.21a).";
        // D53. 0.3.22 (ruling 11dcff7, 601.2c then 601.2f via 602.2b): a targeted ability is priced per target (a modifier may
        // depend on the target), so its affordability is AbilityTargetOptions' (some legal target makes it
        // payable), which every caller checks. An untargeted ability is priced here.
        // 0.3.36 (F3 of 9907b3c-review, 601.2g via 602.2b): at activation (withSources) an untargeted non-mana ability is refused only
        // when the pool plus the payer's {T}-only sources can't pay it, like a targeted one (AbilityTargetOptions); the priority offer
        // keeps the pool-only check (its NeedsMana pricing adds the plan).
        if (!ignoreMana && ab.TargetsRequired == 0 && TotalAbilityCost(objId, ab, ImmutableArray<Target>.Empty, player) is ManaCost m && !m.IsZero && !PoolForAbility(player, objId).CanPay(m)
            && !(withSources && !ab.IsManaAbility && (TestMpAblation & MpAblation.PoolOnlyUntargeted) == 0
                 && Feasible(PoolForAbility(player, objId), m, PaymentSources(player, PaymentExclude(objId, ab), null, objId))))
            return withSources && !ab.IsManaAbility // 0.3.40 (D75): the one refusal message at the start (item 5)
                ? CantPayMessage($"activate {name}", m, State.Players[player].Mana, PaymentSources(player, PaymentExclude(objId, ab), null, objId))
                : $"Insufficient mana to pay {m} (pool {FormatPool(State.Players[player].Mana)}). Activate mana abilities first.";
        return null;
    }

    /// <summary>0.3.49 (v0.33, D84; 701.21a, I21, I23): the permanents the player controls that match a "sacrifice a [selector]" cost.</summary>
    private ImmutableArray<int> SacrificeCandidates(int player, string selector)
    {
        var sel = EffectHooks.ParseSelectorCached(selector);
        return State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var p) && EffectHooks.Ctl(p, State, Cards, StoredCtl.Actions) == player
            && Selectors.Matches(sel, Amounts.FullCandidate(p, State, Cards), new SelectorContext(-1, player))).ToImmutableArray();
    }

    private ImmutableArray<int> DiscardCandidates(int player, int sourceId, ActivatedDef ab)
        => State.Players[player].Hand.Where(id => !(ab.Costs.DiscardSelf && id == sourceId)).ToImmutableArray();

    private ManaCost TotalAbilityCost(int sourceId, ActivatedDef ab, ImmutableArray<Target> targets, int player, int x = 0)
        => Costs.AbilityTotal(State, Cards, player, sourceId, ab, targets, x); // D53: one function

    /// <summary>Every legal target for which the activation can still be completed (its total cost is payable).
    /// 0.3.34 (ruling 84d2701, 601.2c, D68): payable with the pool plus the payer's {T}-only mana sources (asked for at 601.2g),
    /// not the pool alone; the pool-only list is PoolPayableTargetOptions (the offer and Payable keep it).</summary>
    private ImmutableArray<TargetOption> AbilityTargetOptions(int sourceId, CardDefinition def, ActivatedDef ab, int player)
    {
        if ((TestMpAblation & MpAblation.PoolOnlyTargets) != 0) return PoolPayableTargetOptions(sourceId, def, ab, player);
        var pool = PoolForAbility(player, sourceId);
        var src = PaymentSources(player, PaymentExclude(sourceId, ab), null, sourceId);
        return LegalTargetOptions(AbilityAsSpell(def, ab, sourceId), player)
            .Where(opt => Feasible(pool, TotalAbilityCost(sourceId, ab, ImmutableArray.Create(new Target(opt.Type, opt.Id)), player), src))
            .ToImmutableArray();
    }

    /// <summary>The targets whose total the current pool alone pays (before 0.3.34 the only list): what the priority offer and
    /// `Payable` read (PLAYER_API.md §4, unchanged).</summary>
    private ImmutableArray<TargetOption> PoolPayableTargetOptions(int sourceId, CardDefinition def, ActivatedDef ab, int player)
    {
        var pool = PoolForAbility(player, sourceId);
        return LegalTargetOptions(AbilityAsSpell(def, ab, sourceId), player)
            .Where(opt => pool.CanPay(TotalAbilityCost(sourceId, ab, ImmutableArray.Create(new Target(opt.Type, opt.Id)), player)))
            .ToImmutableArray();
    }

    /// <summary>Activated abilities the priority holder can start now (each one can also be completed): NeedsMana false. 0.3.32
    /// (ruling f6653ff item 3): with NeedsMana true, also those that only mana stands in the way of (an untargeted total the pool
    /// can't pay, or a target whose total it can't pay); PriceActions keeps them only when a plan of {T}-only sources pays.</summary>
    private IEnumerable<(AvailableAction Action, bool NeedsMana)> AvailableAbilities(int pi)
    {
        var pl = State.Players[pi];
        if (TokenGroups.Of(State) == null) return AbilitiesOffered(pi, State.Battlefield.Concat(pl.Hand).Concat(pl.Graveyard)); // 0.3.49 (D84): and graveyard abilities
        // D122: the tokens of a group can start the same abilities. In battlefield order, an object's abilities in theirs.
        var res = new List<(AvailableAction Action, bool NeedsMana)>();
        foreach (var g in TokenGroups.Each(State))
        {
            int from = res.Count; res.AddRange(AbilitiesOffered(pi, new[] { g.Rep.Id })); int to = res.Count;
            if (to > from && g.Count > 1)
                foreach (int id in g) if (id != g.Rep.Id) for (int i = from; i < to; i++) res.Add((res[i].Action with { CardObjectId = id }, res[i].NeedsMana));
        }
        return res.OrderBy(a => a.Action.CardObjectId).Concat(AbilitiesOffered(pi, pl.Hand.Concat(pl.Graveyard))); // OrderBy keeps the order of equals
    }
    private IEnumerable<(AvailableAction Action, bool NeedsMana)> AbilitiesOffered(int pi, IEnumerable<int> ids)
    {
        foreach (var id in ids)
        {
            if (!State.Objects.TryGetValue(id, out var o) || !AbilityDefOf(o, out var def) || def.Activated == null) continue;
            if (o.Zone == Zone.Graveyard && !def.Activated.Any(x => x.Zone == "graveyard")) continue;
            foreach (var ab in def.Activated)
            {
                var act = new AvailableAction(PriorityActionType.ActivateAbility, id, def.Id, ab.Index) { Sentence = Describe.ActivatedSentence(def, ab, Cards), IsManaAbility = ab.IsManaAbility, TargetsRequired = ab.TargetsRequired, LoyaltyChange = ab.Costs.Loyalty };
                if (WhyCannotActivate(pi, id, ab.Index) == null && !(ab.NeedsTarget && PoolPayableTargetOptions(id, def, EasiestWay(pi, ab), pi).IsEmpty))
                {
                    yield return (act, false);
                    continue;
                }
                if (TestHideAffordableOffers || WhyCannotActivate(pi, id, ab.Index, ignoreMana: true) != null) continue;
                if (ab.NeedsTarget && LegalTargetOptions(AbilityAsSpell(def, ab, id), pi).IsEmpty) continue;
                yield return (act, true);
            }
        }
    }

    // ------------------------------------------------------------------ choose phase
    /// <summary>0.3.40 (D75): why the activation can't start, or null: WhyCannotActivate with the payer's sources, then for a targeted
    /// ability with no target it could pay for, the one refusal message priced at the cheapest legal target (D68 (2): only affordable
    /// targets are offered). The same text whether the action was on offer or not.</summary>
    private string? ActivationRefusal(int player, int objId, int idx)
    {
        string? why = WhyCannotActivate(player, objId, idx, withSources: true);
        if (why != null || !TryAbility(objId, idx, out _, out var def, out var ab) || !ab.NeedsTarget
            || !AbilityTargetOptions(objId, def, ab = EasiestWay(player, ab), player).IsEmpty) return why;
        var legal = LegalTargetOptions(AbilityAsSpell(def, ab, objId), player);
        if (legal.IsEmpty) return $"{def.Name}: no legal target; cannot activate (602.2, 601.2c).";
        var cheapest = legal.Select(t => TotalAbilityCost(objId, ab, ImmutableArray.Create(new Target(t.Type, t.Id)), player))
            .OrderBy(c => c.Total).First();
        return CantPayMessage($"activate {def.Name}", cheapest, State.Players[player].Mana, PaymentSources(player, PaymentExclude(objId, ab), null, objId));
    }

    private SubmitResult BeginActivation(PriorityActionRequest req, int objId, int idx)
    {
        string? why = ActivationRefusal(req.PlayerIndex, objId, idx);
        if (why != null) return SubmitResult.Fail(why);
        TryAbility(objId, idx, out _, out var def, out var ab);
        _activation = new PendingActivation(objId, idx, req.PlayerIndex, ImmutableArray<Target>.Empty, ab.TargetsRequired == 0 || !ab.NeedsTarget && LegalTargetOptions(AbilityAsSpell(def, ab, objId), req.PlayerIndex).IsEmpty, null, null, false); // D108: "up to one" of nothing: no question
        return ContinueActivationChoices();
    }

    private SubmitResult ContinueActivationChoices()
    {
        var a = _activation!;
        if (!TryAbility(a.SourceObjectId, a.AbilityIndex, out var o, out var def, out var ab))
            throw new InvalidOperationException("activation source vanished during choices (state is frozen between requests)");
        if (a.Alternative == null && EquipChoice(a, def, ab) is { } acr) // E9a (601.2b via 602.2b): before the targets and the total
        {
            Pending = acr;
            return SubmitResult.Success();
        }
        if (ab.Modal is { } modal && a.Mode == null) { Pending = ModesRequest(modal, a.Player, def, o.Id, ab.Index); return SubmitResult.Success(); } // 602.2b, 601.2b
        ab = AsChosen(a, ab);
        if ((ab.Costs.Mana is { X: > 0 } || ab.Costs.RemoveXKind != null) && a.X == null) { Pending = AbilityXRequest(a, def, ab); return SubmitResult.Success(); } // 107.3a (602.2b): before the targets
        if (!a.TargetsChosen)
        {
            // 0.3.48 (O-50, 601.2c; retires D68 (2)): every legal target is offered, priced or not; a target whose total the pool and
            // the payer's sources can't pay is refused at its choice (SubmitAbilityTargets), as a spell's is (D75), and cancel backs out.
            Pending = new AbilityTargetsRequest(NextReq(), a.Player, o.Id, ab.Index, $"Choose the target for {def.Name}: its activated ability (602.2b).",
                (TestMpAblation & MpAblation.PoolOnlyTargets) != 0 ? AbilityTargetOptions(o.Id, def, ab, a.Player) : LegalTargetOptions(AbilityAsSpell(def, ab, o.Id), a.Player)) { Sentence = $"Choose the target for {def.Name}: {Describe.ActivatedSentence(def, ab, Cards)}", Cancelable = true, Min = ab.NeedsTarget ? null : 0, Max = ab.NeedsTarget ? null : 1 };
            return SubmitResult.Success();
        }
        if (ab.Costs.DiscardCount > 0 && a.DiscardIds == null)
        {
            var sets = DiscardOptions(a.Player, o.Id, ab);
            if (sets.Length == 1) a = _activation = a with { DiscardIds = sets[0] };
            else
            {
                Pending = new AbilityCostChoiceRequest(NextReq(), a.Player, o.Id, ab.Index, "discard", ab.Costs.DiscardCount, sets) { Cancelable = true };
                return SubmitResult.Success();
            }
        }
        if (ab.Costs.SacrificeSelector is string ssel && (a.SacrificeIds?.Length ?? 0) < ab.Costs.SacrificeCount)
        {
            // 0.3.49 (v0.33, D84; 601.2h via 602.2b, 701.21a): which permanent pays "sacrifice a [selector]" (asked when there is a choice).
            // E8a row 5: "sacrifice N": N questions of one permanent each, the ones already chosen left out (never every set of N).
            var chosen = a.SacrificeIds ?? ImmutableArray<int>.Empty;
            var cands = SacrificeCandidates(a.Player, ssel).RemoveRange(chosen);
            if (cands.Length == ab.Costs.SacrificeCount - chosen.Length) a = _activation = a with { SacrificeIds = chosen.AddRange(cands) };
            else
            {
                Pending = new AbilityCostChoiceRequest(NextReq(), a.Player, o.Id, ab.Index, "sacrifice", 1, cands.Select(c => ImmutableArray.Create(c)).ToImmutableArray()) { Cancelable = true };
                return SubmitResult.Success();
            }
        }
        if (!a.ManaChosen)
        {
            var cost = TotalAbilityCost(o.Id, ab, a.Targets, a.Player, a.X ?? 0);
            a = _activation = a with { LockedCost = cost }; // 601.2f via 602.2b: locked in here (walkthrough §4)
            // 0.3.34 (601.2g, 605.3a, D68): a short pool first asks which mana sources to use (staged until the commit).
            if (!PoolForAbility(a.Player, o.Id).CanPay(cost) && a.ManaSources == null
                && SourcesRequest(a.Player, cost, PaymentExclude(o.Id, ab), null, o.Id, ab.Index) is { } sr)
            {
                Pending = sr;
                return SubmitResult.Success();
            }
            var pool = Projected(State.Players[a.Player].Mana, a.ManaSources, a.Player);
            var allocs = ManaAllocations(pool, cost, SpendLegal(a.Player, null, o.Id));
            if (allocs.Length > 1)
            {
                Pending = new AbilityManaPaymentRequest(NextReq(), a.Player, o.Id, ab.Index, cost, pool, allocs) { Cancelable = true };
                return SubmitResult.Success();
            }
            a = _activation = a with { ManaChosen = true, GenericFrom = allocs.Length == 1 ? allocs[0].ToGenericFromOrRule() : null, HybridAs = allocs.Length == 1 ? allocs[0].HybridAs : default };
        }
        _activation = null;
        Pending = null;
        CommitActivation(a, o, def, ab);
        if (Paused()) return SubmitResult.Success(); // resume pays the remaining costs and gives priority back
        AutoAdvance();
        return SubmitResult.Success();
    }

    private ImmutableArray<ImmutableArray<int>> DiscardOptions(int player, int sourceId, ActivatedDef ab)
        => Subsets(DiscardCandidates(player, sourceId, ab), ab.Costs.DiscardCount); // 0.3.48: the one enumeration, shared with a spell's discard cost

    internal const int MaxAllocations = 100;
    internal const int MaxHybridListed = 6;
    /// <summary>Every distinct way the pool pays the generic part after the colored parts (empty when unpayable).</summary>
    internal static ImmutableArray<ManaAllocation> ManaAllocations(ManaPool pool, ManaCost cost, Func<ManaPile, bool>? legal = null)
    {
        if (!pool.CanPay(cost, legal ?? (p => !p.Restricted))) return ImmutableArray<ManaAllocation>.Empty;
        // 0.3.38 (D72): tagged mana in the pool: one option, the default rule. Hybrid: each payable resolution's options, in order.
        if (pool.HasTagged) return ImmutableArray.Create(new ManaAllocation(0, 0, 0, 0, 0, 0, ByRule: true));
        if (cost.Hybrid != null)
        {
            var all = ImmutableArray.CreateBuilder<ManaAllocation>();
            // 0.3.66 (D100): up to MaxHybridListed symbols, every naming of the halves is its own option, as before; above, the repeats go
            foreach (var r in cost.HybridSymbols.Count <= MaxHybridListed ? cost.Resolutions() : cost.DistinctResolutions())
                foreach (var al in ManaAllocations(pool, r.Cost)) all.Add(al with { HybridAs = r.HybridAs });
            return all.ToImmutable();
        }
        int[] rem = { pool.White - cost.White, pool.Blue - cost.Blue, pool.Black - cost.Black, pool.Red - cost.Red, pool.Green - cost.Green, pool.Colorless - cost.Colorless };
        var res = ImmutableArray.CreateBuilder<ManaAllocation>();
        var x = new int[6];
        void Rec(int c, int left)
        {
            if (res.Count > MaxAllocations) return;
            if (c == 5) { if (left <= rem[5]) { x[5] = left; res.Add(new ManaAllocation(x[0], x[1], x[2], x[3], x[4], x[5])); } return; }
            for (int n = Math.Min(left, rem[c]); n >= 0; n--) { x[c] = n; Rec(c + 1, left - n); }
        }
        Rec(0, cost.Generic);
        // D96: a large X has thousands of ways to pay: above the limit, one option, the default rule
        return res.Count > MaxAllocations ? ImmutableArray.Create(new ManaAllocation(0, 0, 0, 0, 0, 0, ByRule: true)) : res.ToImmutable();
    }

    private SubmitResult SubmitAbilityTargets(AbilityTargetsRequest req, AbilityTargetsResponse resp)
    {
        if (req.TriggerId != null) return SubmitTriggerTargets(req, resp); // 0.3.28: a triggered ability's target (603.3d)
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale target request).");
        if (resp.Targets.IsDefault || resp.Targets.Length != 1 && !(resp.Targets.IsEmpty && req.Min == 0)) return SubmitResult.Fail(req.Min == 0 ? "This ability takes at most 1 target." : "This ability needs exactly 1 target.");
        if (resp.Targets.FirstOrDefault() is { } t && !req.Options.Any(o => o.Type == t.Type && o.Id == t.Id)) return SubmitResult.Fail($"Target {t.Type} {t.Id} is not one of the offered legal targets.");
        // 0.3.48 (O-50): the total for this target (601.2f via 602.2b) must be payable by the pool plus the payer's sources (601.2g-h).
        if (TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out var tdef, out var tab))
        {
            tab = AsChosen(a, tab); // E9a
            var cost = TotalAbilityCost(a.SourceObjectId, tab, resp.Targets, a.Player, a.X ?? 0);
            var src = PaymentSources(a.Player, PaymentExclude(a.SourceObjectId, tab), null, a.SourceObjectId);
            if (!Feasible(PoolForAbility(a.Player, a.SourceObjectId), cost, src))
                return SubmitResult.Fail(CantPayMessage($"activate {tdef.Name} with that target", cost, State.Players[a.Player].Mana, src));
        }
        _activation = a with { Targets = resp.Targets, TargetsChosen = true };
        return ContinueActivationChoices();
    }

    private SubmitResult SubmitAbilityCostChoice(AbilityCostChoiceRequest req, AbilityCostChoiceResponse resp)
    {
        if (req.SpellObjectId != null) return SubmitSpellCostChoice(req, resp); // 0.3.48 (D83): a spell's additional cost
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale cost request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        _activation = req.CostKind == "sacrifice" ? a with { SacrificeIds = (a.SacrificeIds ?? ImmutableArray<int>.Empty).AddRange(req.Options[resp.OptionIndex]) } : a with { DiscardIds = req.Options[resp.OptionIndex] };
        return ContinueActivationChoices();
    }

    private SubmitResult SubmitAbilityMana(AbilityManaPaymentRequest req, AbilityManaPaymentResponse resp)
    {
        if (req.SourceStackId != null) return SubmitResolutionMana(req, resp); // E8b
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale mana request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        _activation = a with { ManaChosen = true, GenericFrom = req.Options[resp.OptionIndex].ToGenericFromOrRule(), HybridAs = req.Options[resp.OptionIndex].HybridAs };
        return ContinueActivationChoices();
    }

    // ------------------------------------------------------------------ commit phase
    private void CommitActivation(PendingActivation a, GameObject o, CardDefinition def, ActivatedDef ab)
    {
        var lki = EffectHooks.LastKnownOf(o, State, Cards);
        int sid = -1, announced;
        ReplacementTail tail;
        if (ab.IsManaAbility)
        {
            // 605.3b: no stack. The activation is logged (audit + once-each-turn), costs are paid, then the effects run
            // immediately (a color choice is asked after the costs), then priority comes back.
            announced = Append(new ManaAbilityActivatedEvent(0, a.Player, o.Id, ab.Index, ab.OncePerTurn) { X = a.X }).Seq;
            var run = new AbilityRun(-1, a.Player, o.Id, def.Id, ab.Index, null, lki, ab.Effects, X: a.X);
            tail = new AbilityEffectsTail(run, 0, new ActivationTail(-1, a.Player));
        }
        else
        {
            sid = State.NextStackId;
            var p = ab.Primary;
            var item = new StackItem(sid, StackItemKind.ActivatedAbility, def.Id, a.Player, o.Id, a.Targets,
                TriggerName: $"{def.Name}: {ab.Text}", Effect: p.Effect, EffectValue: p.Value, EffectTargetPlayer: p.TargetPlayer,
                AbilityIndex: ab.Index, SourceLki: lki, Effects: ab.Effects.ToImmutableOrNull(), GrantedFrom: ab.GrantedFrom, GrantedIndex: ab.GrantedIndex);
            if (a.Mode is int mode) item = item with { Choices = new CastChoices(ImmutableArray.Create(mode), ImmutableArray.Create(a.Targets)) }; // 700.2: public, and fixed
            if (a.X is int ax) item = item with { Choices = (item.Choices ?? new CastChoices()) with { X = ax } }; // 107.3a
            announced = Append(new AbilityActivatedEvent(0, item, ab.OncePerTurn) { Equip = ab.Keyword == "equip", Loyalty = ab.Costs.Loyalty != null }).Seq; // E9a: Equip
            // // 602.2a: on the stack before any cost is paid
            tail = new ActivationTail(sid, a.Player);
        }
        var cost = (Costs.LockIn ? a.LockedCost : null) ?? TotalAbilityCost(o.Id, ab, a.Targets, a.Player, a.X ?? 0);
        // 0.3.34 (601.2g): the staged sources after the announcement (602.2a), before any cost (601.2h). 0.3.40 (D75): a sacrificed
        // source's routed move can pause, so the rest of the payment rides ActivationPayTail.
        PayWithSources(a.Player, a.ManaSources ?? ImmutableArray<ManaSourceOption>.Empty,
            new ActivationPayTail(a.Player, o.Id, sid, ab.Costs, cost, a.GenericFrom, a.HybridAs, a.DiscardIds, tail) { SacrificeIds = a.SacrificeIds ?? ImmutableArray<int>.Empty, Announced = announced, AbilityIndex = ab.Index, OncePerTurn = ab.OncePerTurn, Equip = !ab.IsManaAbility && ab.Keyword == "equip" });
    }

    // map: cost sacrifice, cost removeCounters, cost loyalty
    /// <summary>0.3.40 (D75): the activation's costs after its staged sources, in the slice-B order: mana, tap/untap, counters, then
    /// the routed costs (pay life, discard, sacrifice self) and the tail.</summary>
    private bool RunActivationPay(ActivationPayTail t)
    {
        if (MayFallShort(t) && !ActivationStillPayable(t)) return ReverseActivation(t); // D98 (734.1)
        if (!t.Cost.IsZero)
        {
            var paid = State.Players[t.Player].Mana.Pay(t.Cost, t.GenericFrom, t.HybridAs.IsDefaultOrEmpty ? null : t.HybridAs, null, SpendRank(t.Player, null, t.SourceId))
                ?? throw new InvalidOperationException($"activation mana {t.Cost} unpayable at commit (checked at choice time)");
            Append(new ManaPoolSetEvent(0, t.Player, paid.After, paid.HybridAs.IsDefaultOrEmpty ? default : paid.HybridAs, paid.Spent.IsDefaultOrEmpty ? default : paid.Spent));
        }
        if (t.Costs.Tap) Append(new ObjectTappedEvent(0, t.SourceId, true));
        if (t.Costs.Untap) Append(new ObjectTappedEvent(0, t.SourceId, false));
        if (t.Costs.Exert) Append(new PermanentExertedEvent(0, t.SourceId, t.Player)); // E10 (701.43a)
        if (t.Costs.RemoveP1P1 > 0) Append(new CounterChangedEvent(0, t.SourceId, Numbers.Subtract(State.Objects[t.SourceId].PlusOneCounters, t.Costs.RemoveP1P1)));
        if (t.Costs.Loyalty is int loyalty) PayLoyalty(t.SourceId, loyalty); // D107 (606.4)
        if (t.Costs.RemoveNamed is { Count: > 0 } rnc) Append(NamedCounters.Changed(State.Objects[t.SourceId], rnc.Name, Numbers.Subtract(NamedCounters.CountOf(State.Objects[t.SourceId], rnc.Name), rnc.Count)));
        var steps = ImmutableArray.CreateBuilder<CostStep>();
        if (t.Costs.PayLife > 0) steps.Add(new PayLifeStep(t.Player, t.Costs.PayLife));
        foreach (var id in t.DiscardIds ?? ImmutableArray<int>.Empty) steps.Add(new CostMoveStep(id, Zone.Hand, t.Player, "discarded (cost)"));
        if (t.Costs.DiscardSelf) steps.Add(new CostMoveStep(t.SourceId, Zone.Hand, t.Player, "discarded (cost)"));
        if (t.Costs.SacrificeSelf) steps.Add(new CostMoveStep(t.SourceId, Zone.Battlefield, t.Player, "sacrificed (cost)"));
        if (t.Costs.ExileSelf) steps.Add(new CostMoveStep(t.SourceId, Zone.Battlefield, t.Player, "exiled (cost)", Zone.Exile)); // D109
        if (t.SacrificeIds.Length > 1 && !TestSacrificeOneByOne)
        {
            // E8a row 5 (118.3, 603.10a): the ability's only cost, N permanents sacrificed in one event: one trigger group.
            OpenGroup("sacrifice", State, t.SacrificeIds.ToImmutableHashSet());
            ContinueMoves(t.SacrificeIds.Select(id => new MoveIntent(id, Zone.Graveyard, t.StackId < 0 ? null : t.StackId, "sacrificed (cost)", null, false, false, null)).ToImmutableArray(),
                new CloseGroupTail("sacrifice", t.Tail));
            return !Paused();
        }
        foreach (var id in t.SacrificeIds) steps.Add(new CostMoveStep(id, Zone.Battlefield, t.Player, "sacrificed (cost)")); // 0.3.49 (D84)
        return RunActivationSteps(t.StackId, steps.ToImmutable(), t.Tail, resume: false);
    }

    /// <summary>Pay the routed costs in order; each step is built from live state when it runs. On a 616.1 pause the rest is
    /// staged as an ActivationRemainder. A step that is no longer payable is an engine bug (state is frozen while a choice is
    /// pending, and instead-emissions only draw, gain life or create tokens), so it throws (I15 fail-hard), never skips.</summary>
    private bool RunActivationSteps(int sid, ImmutableArray<CostStep> steps, ReplacementTail tail, bool resume)
    {
        for (int i = 0; i < steps.Length; i++)
        {
            var step = resume && TestCostStepRewrite != null ? TestCostStepRewrite(steps[i]) : steps[i];
            string? bad = step switch
            {
                PayLifeStep pl => State.Players[pl.Player].Life >= pl.Amount ? null : $"life {State.Players[pl.Player].Life} < {pl.Amount}",
                CostMoveStep mv => State.Objects.TryGetValue(mv.ObjectId, out var mo) && mo.Zone == mv.From
                    && (mv.From == Zone.Hand ? mo.OwnerIndex == mv.Player && State.Players[mv.Player].Hand.Contains(mv.ObjectId)
                                             : EffectHooks.Ctl(mo, State, Cards, StoredCtl.Actions) == mv.Player) // I23 (602.2b, sacrifice: a permanent you control)
                    ? null : $"object {mv.ObjectId} is no longer in {mv.From} under player {mv.Player}",
                _ => "unknown cost step",
            };
            if (bad != null)
                throw new InvalidOperationException($"activation cost step not payable at {(resume ? "resume" : "commit")} (stack #{sid}): {bad}");
            switch (step)
            {
                case PayLifeStep pl:
                    LoseLifeNPausable(pl.Player, pl.Amount); // 119.4: paying life is losing that much life (routed, I6)
                    break;
                case CostMoveStep mv:
                    MoveZone(mv.ObjectId, mv.To, sid < 0 ? null : sid, mv.Reason); // 701.9a discard / 701.21a sacrifice / D109: exile (routed, I6)
                    break;
            }
            if (Paused())
            {
                _pendingReplacement!.SetRemainder(new ActivationRemainder(sid, steps.RemoveRange(0, i + 1), tail));
                return false;
            }
        }
        return RunTail(tail, null);
    }

    /// <summary>0.3.36 (113.7a): the activated ability a stack item is: a granted one is read from its granting definition (the grant
    /// may have ended), a printed one from the source's definition.</summary>
    internal ActivatedDef? AbilityOfItem(StackItem top, CardDefinition def)
        => PrintedAbilityOfItem(top, def) is { Modal: { } modal } && top.Choices?.Modes is { Length: 1 } ms ? modal.Modes[ms[0]].Ability! : PrintedAbilityOfItem(top, def); // the chosen mode (700.2f)
    private ActivatedDef? PrintedAbilityOfItem(StackItem top, CardDefinition def)
    {
        if (top.GrantedFrom != null)
            return Cards.TryGet(top.GrantedFrom, out var g) && g?.GrantedAbilities is { } gl && top.GrantedIndex < gl.Count && gl[top.GrantedIndex].Activated is { } ga
                ? ga with { Index = top.AbilityIndex, GrantedFrom = top.GrantedFrom, GrantedIndex = top.GrantedIndex } : null;
        return def.Activated != null && top.AbilityIndex < def.Activated.Count ? def.Activated[top.AbilityIndex] : null;
    }

    // ------------------------------------------------------------------ resolution
    /// <summary>608.2b: recheck the target with the ability's own legality (the controller is the ability's, 113.7a); all illegal
    /// means the ability does nothing and leaves the stack. The source leaving is not a fizzle. Then the effect list runs in
    /// order (608.2c), each effect reading live state when it runs.</summary>
    private void ResolveActivated(StackItem top, CardDefinition def)
    {
        int ctl = top.ControllerIndex;
        var ab = AbilityOfItem(top, def) ?? throw new InvalidOperationException($"activated ability #{top.AbilityIndex} of {def.Id} missing at resolution");
        var sdef = AbilityAsSpell(def, ab, top.SourceObjectId);
        Target? tgt = null;
        bool none = ab.TargetsRequired > 0 && !ab.NeedsTarget && top.Targets.IsEmpty; // D108 (115.6): "up to one", and none was chosen
        if (ab.TargetsRequired > 0 && !none)
        {
            bool noRecheck = (TestAttachAblation & AttachAblation.NoEquipTargetRecheck) != 0 && sdef.Effect == CardEffect.Attach; // AE ablation E4
            foreach (var t in top.Targets)
                if (noRecheck || IsTargetLegal(t, sdef, ctl)) { tgt = t; break; }
            if (tgt == null) { Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null)); return; }
        }
        IReadOnlyList<AbilityEffect> effects = top.Effects is { } te ? te : ab.Effects; // B1 items carried one effect in the item's single fields; the def has the same list
        if (none) effects = UpToOne.WithoutTarget(effects);
        var run = new AbilityRun(top.StackId, ctl, top.SourceObjectId, def.Id, top.AbilityIndex, tgt, top.SourceLki, effects, X: top.Choices?.X);
        RunAbilityEffects(run, 0, new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects));
    }

    private bool RunAbilityEffects(AbilityRun run, int i, ReplacementTail final)
    {
        if (i >= run.Effects.Count || (i > 0 && (TestListAblation & ListAblation.FirstEffectOnly) != 0)) return RunTail(final, null);
        var e = run.Effects[i];
        // 0.3.29 (608.2c): "if you do" — skipped when the last optional effect before it was declined. 0.3.46 (v0.30): "if you don't" —
        // skipped when it was performed (CR 118.12: whether the player chose to, not what then happened).
        if (e.IfYouDid && run.LastOptionalDeclined && (TestOptionalAblation & OptionalAblation.IgnoreIfYouDid) == 0)
            return RunAbilityEffects(run, i + 1, final);
        if (e.IfYouDidNot && !run.LastOptionalDeclined && (TestOptionalAblation & OptionalAblation.IgnoreIfYouDid) == 0)
            return RunAbilityEffects(run, i + 1, final);
        // 0.3.51 (v0.35, E6b; 608.2c): an effect's own condition, read as the effect is reached (Blacksmith's Skill, the Hammer).
        if (e.If is { } cond && (TestB6bAblation & B6bAblation.IfIgnored) == 0 && !EffectIfHolds(run, cond))
            return RunAbilityEffects(run, i + 1, final);
        if (e.Unless != null) return RunUnless(run, e, new AbilityEffectsTail(run, i + 1, final)); // 118.12a
        if (e.Optional && e.Effect != CardEffect.CastFree) // D100: its own question has "none"
        {
            // 603.5/608.2d: asked as it is reached. A controller who left can't choose: the effect isn't performed (INT-11: the rest
            // of the list runs; nothing for the leaver). 0.3.46 (INT-49, CR 118.12 Standstill, 608.2d): an action that can't be performed
            // now isn't offered and counts as not done.
            // 0.3.53 (v0.36, E7a; 608.2d, 608.2h): "its controller may ...": that player (last known) is asked, not the spell's controller.
            int chooser = e.Word == "targetController" && e.Effect == CardEffect.Search && (TestE7aAblation & E7aAblation.CasterChooses) == 0 ? TargetControllerNow(run) ?? -1 : run.Controller;
            if (chooser < 0 || !State.Players[chooser].IsAlive || !OptionalPossible(run, e)) return RunAbilityEffects(run with { LastOptionalDeclined = true }, i + 1, final);
            if ((TestOptionalAblation & OptionalAblation.NeverAsk) == 0)
            {
                AskOptional(chooser, run.StackId, i, $"{Cards.Get(run.DefId).Name}: {(e.Effect == CardEffect.PayMana && e.Word == PayX ? "you may pay {X}; X is asked next" : Describe.MayText(e, Cards.Get(run.DefId).Name, Cards) ?? "you may use this part of its effect")}.", run, final);
                return false;
            }
            run = run with { LastOptionalDeclined = false };
        }
        return RunAbilityEffect(run, e, new AbilityEffectsTail(run, i + 1, final));
    }

    /// <summary>One effect; completes by running `next`, or stages it (616.1 pause, or the mana-color choice) and returns false.</summary>
    private bool RunAbilityEffect(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        e = BindChosenWords(run, e); // E8b (608.2d, 607.2d): {"chosen": ...} read as the effect is reached
        if (e.Keyword?.Contains(Selectors.ChosenPrefix, StringComparison.Ordinal) == true) return RunTail(next, null); // nothing was chosen
        if (e is { SameGroup: true, GroupSelector: { } one } && run.GroupSet == null && !TestGroupAskedAgain) // D133 (608.2c): found once, for this effect and the next
        {
            run = run with { GroupSet = GroupNow(run, one).ToImmutableArray() };
            if (next is AbilityEffectsTail later) next = later with { Run = later.Run with { GroupSet = run.GroupSet } };
        }
        int ctl = run.Controller, src = run.SourceId, cause = run.StackId < 0 ? -1 : run.StackId;
        if (DescribedTargets.OnItself(e)) // D127 (400.7): this permanent, if it is still there
        {
            if (!State.Objects.TryGetValue(src, out var me) || me.Zone != Zone.Battlefield) return RunTail(next, null);
            run = run with { Target = new Target(TargetType.Permanent, src) }; e = e with { TargetsRequired = 1 };
        }
        var tgt = e.TargetsRequired > 0 ? run.Target : null;
        if (ComposedEffects.TestChecksAgain && tgt is { Type: TargetType.Permanent } && e.TargetQuality is { } again // TEST-ONLY ablation (608.2b)
            && !(State.Objects.TryGetValue(tgt.Id, out var ao) && Selectors.Matches(EffectHooks.ParseSelectorCached(again), Amounts.FullCandidate(ao, State, Cards), new SelectorContext(src, ctl)))) return RunTail(next, null);
        // 608.2h: a source that left keeps its last-known information (used for damage keywords).
        var lki = State.Objects.TryGetValue(src, out var so) && so.Zone is Zone.Battlefield or Zone.Hand ? null : run.SourceLki;
        // §B4a (ruling 8e30398 C1; INT-11): the rest of an ability's list can run after its controller left. Effects for that
        // player do nothing: no mana, no search, no control change to them (800.4a, 800.4b); draws/life already no-op.
        bool ctlGone = !State.Players[ctl].IsAlive;
        if (ctlGone && e.Word is not ("targetController" or DslVocabulary.ExiledControllers) && e.Effect is CardEffect.AddMana or CardEffect.Search or CardEffect.GainControl or CardEffect.RollDice) return RunTail(next, null);
        // 0.3.25 (v0.18, 608.2h): this effect's computed amounts are read now, once, as it is applied (an earlier effect of the list has
        // already happened; a later one reads its own when it comes). A target that left reads its last-known information.
        if (e.Amount != null || e.PowerAmount != null || e.ToughnessAmount != null)
        {
            int Now(ComputedAmount? a, int dflt) => a == null ? dflt : RunAmountNow(run, a); // 0.3.51: "the result", the trigger object
            e = e with { Value = Now(e.Amount, e.Value), Power = Now(e.PowerAmount, e.Power), Toughness = Now(e.ToughnessAmount, e.Toughness) };
        }
        switch (e.Effect)
        {
            case CardEffect.Sacrifice or CardEffect.DestroyGroup when EachPlayerChoice.Is(e): // D108
                return RunEachPlayerChoice(new PendingEffectChoice(run, e, next, ctl));
            case CardEffect.Sacrifice or CardEffect.MoveZoneTo:
            case CardEffect.GainLife when e.Word == "targetController":
            case CardEffect.Discard or CardEffect.CreateToken: // 0.3.48 (v0.32, D83)
            case CardEffect.Scry: // 0.3.50 (v0.34; 701.22a)
            case CardEffect.DiscardHand: // E10 (701.9a)
            case CardEffect.AdditionalLand: // E8a row 8 (305.2)
                TryRunListEffect(run, e, next, out bool lr); return lr; // 0.3.46 (v0.30, D81): list-only effects (EngineLists)
            case CardEffect.CopyPermanent when e.Copy != null: // D104 (707.2)
                return RunCopyToken(run, e, next);
            case CardEffect.CounterStackItem: // ward (701.6a)
                return RunCounterStackItem(run, e, next);
            case CardEffect.DoubleCounters: // E10 (701.10e)
                return RunDoubleCounters(run, next);
            case CardEffect.DrawCards or CardEffect.DamageAny or CardEffect.AddMana or CardEffect.GainLife or CardEffect.LoseLife when e.Amount?.Kind == "x" && e.Value <= 0: // D96: X is 0
                return RunTail(next, null);
            case CardEffect.DrawCards or CardEffect.DamageAny or CardEffect.AddMana when e.Amount?.Kind is "discardedThisWay" or "eventAmount" or "count" && e.Value <= 0 && (e.Amount.Kind != "count" || e.Effect == CardEffect.AddMana):
                return RunTail(next, null); // E10 (107.1b, 120.8): zero cards, damage or mana: nothing happens, and no colour is asked for
            case CardEffect.Proliferate: // E9b (701.34a)
                return RunProliferate(run, e, next);
            case CardEffect.ChooseWord: // E8b (608.2d)
                return RunChooseWord(run, e, next);
            case CardEffect.PayMana: // E8b (118.12): chosen and payable; the "you may" was answered yes
                return AskResolutionPay(new PendingEffectChoice(run, e, next, ctl));
            case CardEffect.PutBackOnTop: // E8b (401.4)
                return RunPutBack(new PendingEffectChoice(run, e, next, ctl));
            case CardEffect.DestroyGroup: // E9b (701.8)
                return RunDestroyGroup(run, e, next);
            case CardEffect.GainLife when e.Amount?.Kind == "destroyedThisWay" && e.Value == 0: // E9b (119.9): no life gained, no event
                return RunTail(next, null);
            case CardEffect.CopyOnStack: // D116 (707.10)
                return RunCopyOnStack(run, next);
            case CardEffect.ChooseNewTargets: // D116 (115.7d)
                return RunChooseNewTargets(run, next);
            case CardEffect.RollToBarAttacks: // D117
                return RunRollToBarAttacks(run, e, next);
            case CardEffect.TaxAttacks: // D118
                return RunTaxAttacks(run, e, next);
            case CardEffect.BecomePrepared: // D119 (723.3a)
                return RunBecomePrepared(run, next);
            case CardEffect.BecomeMonarch: // D112 (726.1)
                return RunBecomeMonarch(run, e, next);
            case CardEffect.Goad: // D105 (701.15a)
                return RunGoad(run, tgt, next);
            case CardEffect.GainLevel: // D109 (717.2a)
                return RunGainLevel(run, e, next);
            case CardEffect.NoCombatDamage: // D105 (510.1a)
                return RunNoCombatDamage(run, next);
            case CardEffect.WhenPaid: // E8b (603.12)
                if (e.Word == AttachCreated.Word) RunWhenCreated(run, e); else RunWhenPaid(run, e); // D105
                return RunTail(next, null);
            case CardEffect.CastFree: // D100 (608.2g)
                return RunCastFree(run, e, next);
            case CardEffect.PlayExiled: // D110 (608.2g)
                return RunPlayExiled(run, e, next);
            case CardEffect.ExileTop: // D99 (701.18b)
                return RunExileTop(run, e, next);
            case CardEffect.DelayedDamage: // D99 (603.7a)
                return RunDelayedDamage(run, e, next);
            case CardEffect.LookTop: // E8b (701.20e)
                return RunLookTop(run, e, next);
            case CardEffect.DrawCards:
                DrawN(ctl, e.Value, next); return !Paused();
            case CardEffect.RollDice: // 0.3.30 (706): one instruction, one event; its triggers are queued now and wait for priority
                {
                    int? rseq = RollDiceNow(ctl, e.Sides, e.Value <= 0 ? 1 : e.Value, AddedToRoll(run, e), run.DefId, run.SourceId);
                    return RunTail(AfterRoll(run, e, rseq, next), null); // 0.3.51 (v0.35, D86): "the result" and a results table
                }
            case CardEffect.CounterTargetSpell: // D132 (701.6a): in a list; a spell that can't be countered stays, and the rest of the list happens
                {
                    var item = State.Stack.FirstOrDefault(it => it.StackId == tgt?.Id && it.Kind == StackItemKind.Spell);
                    if (item == null || SpellCantBeCountered(item)) return RunTail(next, null);
                    MoveSpellToGraveyardOrCeasePausable(item.SourceObjectId, run.StackId, "countered", new CounteredTail(item.StackId, next));
                    return !Paused();
                }
            case CardEffect.UntapTarget when e.Word == "triggerObject": // D132: "untap it"
                if (run.TriggerObject is int uo && State.Objects.TryGetValue(uo, out var uto) && uto.Zone == Zone.Battlefield && uto.Tapped) Append(new ObjectTappedEvent(0, uo, false));
                return RunTail(next, null);
            case CardEffect.UntapTarget: // D127 (701.26b)
                if (tgt != null && State.Objects.TryGetValue(tgt.Id, out var ut) && ut.Zone == Zone.Battlefield && ut.Tapped) Append(new ObjectTappedEvent(0, tgt.Id, false));
                return RunTail(next, null);
            case CardEffect.UntapGroup: // 0.3.51 (v0.35, E6b): untap each matching permanent (701.26b), battlefield order
                UntapGroupNow(run, e);
                return RunTail(next, null);
            case CardEffect.Search when e.Search != null: // I: Arid Mesa (the search happens at resolution, 605.1a)
                if (e.Word == DslVocabulary.ExiledControllers) return RunLandsForExiled(run, e, next); // D101 (701.23i)
                if (e.Word == "targetController") // 0.3.53 (v0.36, E7a; 608.2h): that player searches their own library; a gone player doesn't
                    return TargetControllerNow(run) is int sp && State.Players[sp].IsAlive ? StartSearch(sp, e.Search, cause, next) : RunTail(next, null);
                return StartSearch(ctl, e.Search, cause, next);
            case CardEffect.GainLife:
                if (!State.Players[ctl].IsAlive) return RunTail(next, null); // the helper is a silent no-op for a gone player
                return GainLifeNPausable(ctl, Numbers.Add(State.Players[ctl].Life, e.Value), next);
            case CardEffect.AddCounters when e.Word == "group": // 0.3.53 (v0.36, E7a; 608.2f, 122.1): on each permanent matching now, of the kind it names
                if (e.Value > 0)
                    foreach (var gid in GroupOf(run, e))
                        Append(NamedCounters.Changed(State.Objects[gid], e.CounterKind ?? "p1p1", Numbers.Add(NamedCounters.CountOf(State.Objects[gid], e.CounterKind ?? "p1p1"), e.Value)));
                return RunTail(next, null);
            case CardEffect.AddCounters when (TestE8bAblation & E8bAblation.NoSpellListCounter) != 0 && e.Word.StartsWith("targetCreature", StringComparison.Ordinal): // TEST-ONLY ablation
                return RunTail(next, null);
            case CardEffect.AddCounters when e.Word == "triggerObject" || e.Word == "self" && (e.CounterKind is not (null or "p1p1") || e.Amount != null): // E10: any kind, on this or on "it"
                return RunCountersOn(e.Word == "self" ? run.SourceId : run.TriggerObject, e, next);
            case CardEffect.AddCounters when e.Word == "self": // E9b (603.12)
                return RunCounterOnSource(run, e, next);
            case CardEffect.AddCounters when tgt != null && e.CounterKind is not (null or "p1p1"): // D106: a named counter on the target
                return RunCountersOn(tgt.Id, e, next);
            case CardEffect.AddCounters:
                if (e.Value > 0 && tgt != null && State.Objects.TryGetValue(tgt.Id, out var co)) // 0.3.25: zero counters put nothing
                    Append(new CounterChangedEvent(0, tgt.Id, Numbers.Add(co.PlusOneCounters, e.Value)));
                return RunTail(next, null);
            case CardEffect.DamageAny when tgt != null:
                if (tgt.Type == TargetType.Player ? !State.Players[tgt.Id].IsAlive : !State.Objects.ContainsKey(tgt.Id)) return RunTail(next, null); // §B4a: gone
                return tgt.Type == TargetType.Player
                    ? DealAbilityDamage(src, ctl, e.Value, tgt.Id, null, cause, lki, next)
                    : DealAbilityDamage(src, ctl, e.Value, null, tgt.Id, cause, lki, next);
            case CardEffect.LoseLife when tgt != null:
                if (!State.Players[tgt.Id].IsAlive) return RunTail(next, null);
                return LoseLifeNPausable(tgt.Id, e.Value, next);
            case CardEffect.DamageAny when e.Word == "group": // 0.3.38 (v0.27, §5): damage to each [selector] (the general path)
                return DamageEachPermanent(src, ctl, e.Value, e.GroupSelector!, cause, next, e.SameGroup ? GroupOf(run, e) : null);
            case CardEffect.DestroyTargetCreature: // 0.3.38 (v0.27, §5): destroy target creature, or one chosen at random (not targeting)
                {
                    int? victim = e.Word == "random" ? ChooseAtRandom(src, ctl, e.GroupSelector!) : tgt?.Id;
                    if (victim is int vid && State.Objects.TryGetValue(vid, out var vo) && vo.Zone == Zone.Battlefield && !HasKeyword(vo, Keywords.Indestructible)) // 702.12b
                    {
                        MoveZone(vid, Zone.Graveyard, cause, "destroyed", tail: next);
                        return !Paused();
                    }
                    return RunTail(next, null);
                }
            case CardEffect.DamageAny:
                {
                    var players = PlayerSet(e.TargetPlayer, ctl).ToImmutableArray();
                    if (lki != null) // gone source: damage with LKI keywords, one player at a time (each step's tail carries the rest)
                        return RunTail(new DamagePlayersTail(src, ctl, e.Value, cause, lki, players, next), null);
                    OpenDamageGroup(); // E2 (INT-5)
                    for (int i = 0; i < players.Length; i++)
                        if (!DealEffectDamagePausable(src, ctl, e.Value, players[i], null, cause))
                        {
                            _pendingReplacement!.SetRemainder(new DamageSetRemainder(src, ctl, e.Value, cause, players.Skip(i + 1).ToImmutableArray(), next));
                            return false;
                        }
                    CloseDamageGroup();
                    return RunTail(next, null);
                }
            case CardEffect.LoseLife:
                {
                    var players = PlayerSet(e.TargetPlayer, ctl).ToImmutableArray();
                    for (int i = 0; i < players.Length; i++)
                        if (!LoseLifeNPausable(players[i], e.Value))
                        {
                            _pendingReplacement!.SetRemainder(new LifeSetRemainder(e.Value, players.Skip(i + 1).ToImmutableArray(), next));
                            return false;
                        }
                    return RunTail(next, null);
                }
            case CardEffect.AddMana when e.Mix is { } mix: // D102
                return RunManaMix(run, e, mix, next);
            case CardEffect.AddMana:
                if (e.Combinations is { } combos) // 0.3.38 (v0.27): one of these lists of mana, chosen as it resolves (605.3b)
                {
                    if (combos.Length > 1)
                    {
                        _manaChoice = new PendingManaChoice(run, e, next);
                        Pending = new ManaChoiceRequest(NextReq(), ctl, src, run.AbilityIndex, e.Value, ImmutableArray<ManaColor>.Empty, combos);
                        return false;
                    }
                    AddCombination(ctl, combos[0], PileFor(e, run.DefId, run.AbilityIndex, src));
                    return RunTail(next, null);
                }
                if (e.CouldProduce is string cpSel) // 0.3.38 (v0.27, 106.7): the colours those permanents could produce, read now
                {
                    var cp = CouldProduceColors(cpSel, ctl, src);
                    if (cp.IsEmpty) return RunTail(next, null); // nothing they could produce: no mana (106.7)
                    if (cp.Length > 1)
                    {
                        _manaChoice = new PendingManaChoice(run, e, next);
                        Pending = new ManaChoiceRequest(NextReq(), ctl, src, run.AbilityIndex, e.Value, cp);
                        return false;
                    }
                    Append(new ManaAddedEvent(0, ctl, cp[0], e.Value, PileFor(e, run.DefId, run.AbilityIndex, src)));
                    return RunTail(next, null);
                }
                if (e.FromCommanderIdentity)
                {
                    // D1 (INT-7; CR 903.4f): the options are the colors in the activator's commander color identity, read now (the
                    // ability resolves immediately, 605.3b). No commander, or a colorless identity: no mana (not {C}). One color: no
                    // choice to make. Two or more: the same ManaChoiceRequest as orColors.
                    var ident = EffectHooks.CommanderIdentity(ctl, State, Cards);
                    if ((TestDAblation & DAblation.IgnorePartner) != 0 && State.Players[ctl].PartnerDefId != null)
                        ident = EffectHooks.CommanderIdentity(ctl, State with { Players = State.Players.SetItem(ctl, State.Players[ctl] with { PartnerDefId = null }) }, Cards);
                    if ((TestDAblation & DAblation.IdentityColorlessGivesC) != 0 && ident is { IsEmpty: true }) ident = ImmutableArray.Create(ManaColor.Colorless);
                    if ((TestDAblation & DAblation.NoCommanderGivesAnyColor) != 0 && ident == null)
                        ident = ImmutableArray.Create(ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green);
                    if (ident is not { IsEmpty: false } opts) return RunTail(next, null);
                    if (opts.Length > 1)
                    {
                        _manaChoice = new PendingManaChoice(run, e, next);
                        Pending = new ManaChoiceRequest(NextReq(), ctl, src, run.AbilityIndex, e.Value, opts);
                        return false;
                    }
                    Append(new ManaAddedEvent(0, ctl, opts[0], e.Value, PileFor(e, run.DefId, run.AbilityIndex, src)));
                    return RunTail(next, null);
                }
                if (e.Choice is { Length: > 1 } choice)
                {
                    // 605.3b / 106.1: the color is chosen as the ability resolves (after its costs). All options listed (§3a).
                    _manaChoice = new PendingManaChoice(run, e, next);
                    Pending = new ManaChoiceRequest(NextReq(), ctl, src, run.AbilityIndex, e.Value, choice.ToImmutableArray());
                    return false;
                }
                Append(new ManaAddedEvent(0, ctl, e.Color ?? e.Choice!.Value[0], e.Value, PileFor(e, run.DefId, run.AbilityIndex, src)));
                return RunTail(next, null);
            case CardEffect.GrantKeyword when e.Word == "you": // 702.11c
                if (!ctlGone) Append(new PlayerHexproofEvent(0, ctl, true));
                return RunTail(next, null);
            case CardEffect.Pump:
            case CardEffect.GrantKeyword:
            case CardEffect.RemoveKeyword: // batch 7b (113.10b, 611.2c)
            case CardEffect.GainControl:
            case CardEffect.GrantAbility: // D106
            case CardEffect.ChangeTypes:
                CreateResolutionEffect(run, e, tgt);
                return RunTail(next, null);
            case CardEffect.PreventDamageShield when e.Word == PreventChosenColor:
                CreateColorShield(run, e);
                return RunTail(next, null);
            case CardEffect.PreventDamageShield when e.Word == "youAndGroup":
                CreateYouAndGroupShield(run, e);
                return RunTail(next, null);
            case CardEffect.MustBlock when tgt != null: // 509.1c, 611.2c: read at each declaration, so later creatures must block too
                if (State.Objects.TryGetValue(tgt.Id, out var mba) && mba.Zone == Zone.Battlefield)
                    Append(new BlockAllRequirementCreatedEvent(0, tgt.Id, ctl, run.StackId));
                return RunTail(next, null);
            case CardEffect.MustBlock:
                return RunTail(next, null);
            case CardEffect.PreventDamageShield:
                // 0.3.42 (v0.28, D76, 615.7): a shield on the ability's source (this object; a new object after a zone change is not it,
                // 400.7), counted down by the activator's entry, until end of turn.
                CreateAbilityEntry(run, "preventDamage", e.Value, "self", "self", null, null);
                return RunTail(next, null);
            case CardEffect.RedirectNextDamage:
                {
                    // 0.3.42 (v0.28, D76, 609.7a): the source is chosen as the ability resolves. One option: no choice to make.
                    var opts = ChooseSourceOptions();
                    if (opts.IsEmpty) return RunTail(next, null);
                    if (opts.Length == 1) { CreateAbilityEntry(run, "redirectDamage", 0, "each", null, opts[0], src); return RunTail(next, null); }
                    _sourceChoice = new PendingSourceChoice(run, next);
                    Pending = new ChooseSourceRequest(NextReq(), ctl, src, run.AbilityIndex, opts,
                        $"{Cards.Get(run.DefId).Name}: choose a source; the next time it would deal damage this turn, that damage is dealt to {Cards.Get(run.DefId).Name} instead (609.7a).");
                    return false;
                }
            case CardEffect.TapTarget when e.Word == "group": // D133 (701.26a)
                foreach (int tid in GroupOf(run, e)) if (!State.Objects[tid].Tapped) Append(new ObjectTappedEvent(0, tid, true));
                return RunTail(next, null);
            case CardEffect.TapTarget when e.Word == PerOpponentWord: TryRunListEffect(run, e, next, out bool pr); return pr; // E9b (EngineLists)
            case CardEffect.TapTarget:
                // 0.3.36 (701.26a): tap it; an already-tapped permanent stays tapped (nothing happens).
                if (tgt != null && State.Objects.TryGetValue(tgt.Id, out var tt) && tt.Zone == Zone.Battlefield && !tt.Tapped)
                    Append(new ObjectTappedEvent(0, tt.Id, true));
                return RunTail(next, null);
            case CardEffect.Attach:
                // AE (702.6a): the target was rechecked above (608.2b); the source and 701.3b are checked by ResolveAttach.
                if (tgt != null && State.Objects.TryGetValue(tgt.Id, out var host)) ResolveAttach(src, host, run.StackId);
                return RunTail(next, null);
            default:
                throw new InvalidOperationException($"activated effect {e.Effect} has no resolution (loader should have rejected it)");
        }
    }

    /// <summary>0.3.42 (D76, 609.7a): the sources a player may choose, read now: the battlefield's permanents, the stack's spells
    /// and the command zone's objects, in id order. Objects only "referred to by" another object are left out (declared approximation;
    /// a card in a graveyard is never a source here).</summary>
    private ImmutableArray<int> ChooseSourceOptions()
    {
        var ids = new SortedSet<int>(State.Battlefield);
        foreach (var it in State.Stack)
            if (it.Kind == StackItemKind.Spell && State.Objects.ContainsKey(it.SourceObjectId)) ids.Add(it.SourceObjectId);
        foreach (var o in State.Objects.Values)
            if (o.Zone == Zone.Command) ids.Add(o.Id);
        return ids.ToImmutableArray();
    }

    /// <summary>0.3.42 (D76): a replacement entry made by a resolving activated ability (615.7 shield, 609.7a redirect): its controller
    /// is the ability's (never retired by the source leaving: the object it names is what it watches), until end of turn.</summary>
    private void CreateAbilityEntry(AbilityRun run, string node, int amount, string scope, string? target, int? sourceFilter, int? redirectTo)
    {
        int id = State.NextReplacementId;
        Append(new ReplacementCreatedEvent(0, new ReplacementEntry(
            id, run.SourceId, run.DefId, "damage", scope, null, null, node, amount, false, target, null,
            "untilEndOfTurn", null, false, _seq, amount, run.Controller, "all", null,
            SourceObjectFilter: sourceFilter, RedirectTo: redirectTo)));
    }

    /// <summary>TEST-ONLY (0.3.42, walkthrough §15): ignore a ChooseSourceResponse and redirect the first option's damage.</summary>
    internal static bool TestIgnoreChooseSource;

    private SubmitResult SubmitChooseSource(ChooseSourceRequest req, ChooseSourceResponse resp)
    {
        var sc = _sourceChoice;
        if (sc == null || sc.Run.SourceId != req.SourceObjectId || sc.Run.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching source choice in progress (stale request).");
        var opts = ChooseSourceOptions(); // I18: recomputed from the live state
        if (!opts.Contains(resp.Chosen)) return SubmitResult.Fail($"Object {resp.Chosen} is not a source you can choose (609.7a).");
        _sourceChoice = null;
        Pending = null;
        int chosen = TestIgnoreChooseSource ? opts.Min() : resp.Chosen; // TEST-ONLY ablation: the response ignored
        CreateAbilityEntry(sc.Run, "redirectDamage", 0, "each", null, chosen, sc.Run.SourceId);
        RunTail(sc.Next, null);
        if (Pending != null) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult SubmitManaChoice(ManaChoiceRequest req, ManaChoiceResponse resp)
    {
        var mc = _manaChoice;
        if (mc == null || mc.Run.SourceId != req.SourceObjectId || mc.Run.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching mana choice in progress (stale request).");
        int count = req.Combinations is { } cs ? cs.Length : req.Options.Length;
        if (resp.OptionIndex < 0 || resp.OptionIndex >= count) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        _manaChoice = null;
        Pending = null;
        var tag = PileFor(mc.Effect, mc.Run.DefId, mc.Run.AbilityIndex, mc.Run.SourceId);
        if (req.Combinations is { } cs2) AddCombination(req.PlayerIndex, cs2[resp.OptionIndex], tag);
        else Append(new ManaAddedEvent(0, req.PlayerIndex, req.Options[resp.OptionIndex], req.Amount, tag));
        RunTail(mc.Next, null);
        if (Pending != null) return SubmitResult.Success(); // a later effect paused or asked again
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>611.2c / 613.7b: a resolution-created continuous effect. Its affected set is locked now (object ids; a later
    /// object, or this one after a zone change (400.7), is not affected); its timestamp is its own creating event's Seq; a
    /// control change names the resolved controller (113.7a). The set is computed by Selectors over views the resolver builds
    /// (I21).</summary>
    private void CreateResolutionEffect(AbilityRun run, AbilityEffect e, Target? tgt)
    {
        // D133 (611.2c): a word that says what players may do with a group is a rule, read live; the other words of the same effect are given to who is there now.
        if (e.Effect == CardEffect.GrantKeyword && !GroupRules.TestLocked && RuleGroupOf(e) is { } rule)
        {
            var words = e.Keywords ?? ImmutableArray.Create(e.Keyword!);
            foreach (string w in words.Where(GroupRules.Words.Contains))
                Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, run.SourceId, run.DefId, GroupRules.Node, 0, 0, "creatures", e.Duration ?? "untilEndOfTurn", null, false, _seq, Keyword: w,
                    Origin: "resolution", CreatedTurn: State.TurnNumber) { RuleGroup = rule, RuleBy = run.Controller }));
            words = words.RemoveAll(w => GroupRules.Words.Contains(w));
            if (words.IsEmpty) return;
            e = e with { Keyword = words[0], Keywords = words.Length > 1 ? words : null };
        }
        var ids = new List<int>();
        if (e.Word == "target" && (TestE7aAblation & E7aAblation.TargetReadsTrigger) != 0) e = e with { Word = "triggerObject" };
        switch (e.Word)
        {
            case "self":
                if (State.Objects.TryGetValue(run.SourceId, out var so) && so.Zone == Zone.Battlefield) ids.Add(run.SourceId); // gone: affects nothing
                break;
            case "equippedCreature":
                if (EquippedCreatureNow(run) is not int worn) return; // not attached, or that creature is gone: nothing
                ids.Add(worn);
                break;
            case "targetCreature":
            case "target": // 0.3.53 (v0.36, E7a, D87): a triggered ability's chosen target
            case "targetPermanent" or "targetArtifactOrCreature" or "targetArtifactOrCreatureYouControl" or "targetCreatureYouControl": // 0.3.51 (v0.35)
                if (tgt != null && State.Objects.ContainsKey(tgt.Id)) ids.Add(tgt.Id);
                break;
            case "triggerObject": // 0.3.51 (v0.35): the object the trigger saw, if it is still that permanent (400.7); gone: no effect
                if (run.TriggerObject is int toid && State.Objects.TryGetValue(toid, out var tob) && tob.Zone == Zone.Battlefield) ids.Add(toid);
                if (ids.Count == 0) return;
                break;
            case "group": // 0.3.51 (v0.35, E6b; 611.2c): the permanents matching the selector now; the set is locked
                {
                    ids.AddRange(GroupOf(run, e));
                    if (ids.Count == 0) return; // nothing matched: no effect (as a triggered group)
                    break;
                }
            default:
                {
                    var sel = Selectors.Shorthand("staticAffected", e.Word)
                        ?? throw new InvalidOperationException($"no selector for affected word '{e.Word}'");
                    var ctx = new SelectorContext(run.SourceId, run.Controller);
                    foreach (var id in State.Battlefield)
                    {
                        var o = State.Objects[id];
                        var view = new CharView(EffectHooks.DerivedController(o, State, Cards), EffectHooks.DerivedTypes(o, State, Cards).types);
                        if (Selectors.Matches(sel, new Candidate(CandidateKind.Permanent, id, view), ctx)) ids.Add(id);
                    }
                    break;
                }
        }
        string? chosen = (TestPublicChoiceAblation & PublicChoiceAblation.EffectForgets) != 0 ? null : run.ChosenColor ?? run.ChosenType; // D121: what this resolution chose (608.2d), for the players to see
        string node = e.Effect switch { CardEffect.Pump => "modifyPT", CardEffect.GrantKeyword => "grantKeyword", CardEffect.RemoveKeyword => "removeKeyword", CardEffect.GrantAbility => "grantAbility", CardEffect.ChangeTypes => "changeTypes", _ => "setController" };
        // 0.3.51 (v0.35): "gains A and B": one layer-6 entry per keyword, each with its own creating event's Seq (as GrantToObject).
        var kws = e.Effect is CardEffect.GrantKeyword or CardEffect.RemoveKeyword && e.Keywords is { Length: > 1 } ks ? ks : ImmutableArray.Create(e.Keyword ?? "");
        foreach (var kw in kws)
        {
            int seq = _seq; // 613.7b: the creating event's own Seq (Append assigns _seq next; the applier checks it)
            var entry = new ContinuousEffectEntry(State.NextContinuousId, run.SourceId, e.GrantFrom ?? run.DefId, node, e.GrantIndex != null ? 0 : e.Power, e.Toughness, e.Word,
                e.Duration ?? "untilEndOfTurn", null, false, seq, Keyword: kws.Length > 1 ? kw : e.Keyword, // one keyword: as before (byte-identical)
                Origin: "resolution", AffectedIds: ids.ToImmutableOrNull(), ControllerPlayer: e.Effect == CardEffect.GainControl ? run.Controller : null,
                CreatedTurn: State.TurnNumber, AddSubtypes: e.AddSubtypes, GrantIndex: e.GrantIndex) { Chosen = chosen, ChosenBy = chosen == null ? 0 : run.Controller }; // the last two: D106; D121
            Append(new ContinuousCreatedEvent(0, entry));
        }
    }

    /// <summary>The group a keyword grant is about, when one of its words is a rule (GroupRules.Words): its selector, or the one its older word stands for ("creaturesYouControl"). Null for one permanent.</summary>
    private static string? RuleGroupOf(AbilityEffect e)
        => !(e.Keywords ?? ImmutableArray.Create(e.Keyword ?? "")).Any(GroupRules.Words.Contains) ? null : e.Word == "group" ? e.GroupSelector
            : V06Tables.Default.Shorthands["staticAffected"].TryGetValue(e.Word, out var said) && Selectors.Shorthand("staticAffected", e.Word) is { Self: false, Relation: null } ? said : null;
    /// <summary>The permanents a group effect is about: those matching now, or those the first effect of its sentence found that are still here (D133, 608.2c, 400.7).</summary>
    private ImmutableArray<int> GroupOf(AbilityRun run, AbilityEffect e)
        => e.SameGroup && run.GroupSet is { } set ? set.Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield).ToImmutableArray() : GroupNow(run, e.GroupSelector!).ToImmutableArray();
    /// <summary>TEST-ONLY ablation (D133): each effect of a sentence asks for its group again.</summary>
    internal static bool TestGroupAskedAgain;

    /// <summary>D100 (608.2h, 113.7a): the colours of the source of an ability or of damage: live while it is an object; once it has left, those it last
    /// had, from its own logged move (the colours it had if they weren't printed, else its card's).</summary>
    private IReadOnlyList<string> SourceColorsNow(int sourceId)
    {
        if (sourceId < 0 || State.Objects.ContainsKey(sourceId)) return EffectHooks.SourceColors(sourceId, State, Cards);
        if (!TestGoneSourceColourless && LastKnownFromLog(sourceId) is { } lk) return lk.Colors is { } had ? had : EffectHooks.CardColors(lk.DefinitionId, Cards).ToList();
        return Array.Empty<string>();
    }
    /// <summary>TEST-ONLY ablation: a source that has left has no colour, as before 0.3.66.</summary>
    internal static bool TestGoneSourceColourless { get; set; }

    /// <summary>The damage event with the last known colours of a source that has left (the replacement module reads state only, I11).</summary>
    private DamageDealtEvent WithGoneColors(DamageDealtEvent d)
        => !State.Objects.ContainsKey(d.SourceObjectId) && SourceColorsNow(d.SourceObjectId) is { Count: > 0 } cols ? d with { GoneColors = cols.ToImmutableArray() } : d;

    /// <summary>Ability damage: the source's deathtouch/lifelink come from the live object, or from its last-known definition
    /// when it has left (608.2h; printed keywords only: a gone object's layer-granted keywords are not in LastKnownInfo).</summary>
    private bool DealAbilityDamage(int sourceId, int controller, int amount, int? recipPlayer, int? recipObj, int causeStack, LastKnownInfo? lki, ReplacementTail tail)
    {
        if (recipPlayer is int rp0 ? !AliveCheck(rp0) : recipObj is int ro0 && !State.Objects.ContainsKey(ro0)) return RunTail(tail, null); // §B4a
        if (lki == null || amount <= 0) return DealEffectDamagePausable(sourceId, controller, amount, recipPlayer, recipObj, causeStack, tail);
        bool creature = false, dt = false, ll = false;
        if (Cards.TryGet(lki.DefinitionId, out var ld) && ld != null)
        {
            creature = ld.IsCreature;
            dt = creature && ld.Keywords?.Contains(Keywords.Deathtouch) == true;
            ll = creature && ld.Keywords?.Contains(Keywords.Lifelink) == true;
        }
        return CommitThenTail(WithGoneColors(new DamageDealtEvent(0, sourceId, controller, amount, recipPlayer, recipObj, false, ll ? amount : 0, dt, causeStack,
            CommanderDamageKey(sourceId, false))), tail,
            dev => { if (dev is DamageDealtEvent d && d.Amount > 0) QueueDealsDamageTriggers(d); });
    }
}
