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
    ImmutableArray<int>? DiscardIds, Dictionary<ManaColor, int>? GenericFrom, bool ManaChosen);

/// <summary>A routed (pausable) cost still to pay: intent only. No proposed event, no Seq, no precomputed life total.</summary>
internal abstract record CostStep;
internal sealed record PayLifeStep(int Player, int Amount) : CostStep;
/// <summary>Discard (hand -> graveyard) or sacrifice (battlefield -> graveyard) of one object, paid by Player.</summary>
internal sealed record CostMoveStep(int ObjectId, Zone From, int Player, string Reason) : CostStep;

/// <summary>New pause shape (walkthrough §4): the activation's item is on the stack, these routed costs remain, then Tail.</summary>
internal sealed record ActivationRemainder(int StackId, ImmutableArray<CostStep> Steps, ReplacementTail Tail) : ReplacementRemainder;
/// <summary>End of an activation: the activator receives priority (117.3c).</summary>
internal sealed record ActivationTail(int StackId, int Controller) : ReplacementTail;

public sealed partial class GameEngine
{
    private PendingActivation? _activation; // non-null iff Pending is an Ability* request

    /// <summary>Test/ValidateState accessor: the activation whose choices are being made, if any.</summary>
    public (int SourceObjectId, int AbilityIndex, int Player)? StagedActivation
        => _activation == null ? null : (_activation.SourceObjectId, _activation.AbilityIndex, _activation.Player);

    /// <summary>Test/ValidateState accessor: the stack id an ActivationRemainder is paying for, if a 616.1 pause staged one.</summary>
    public int? StagedActivationRemainderStackId
    {
        get
        {
            var r = _pendingReplacement?.Resume.Remainder;
            while (r is InsteadEmissionRemainder ie) r = ie.After;
            return r is ActivationRemainder ar ? ar.StackId : null;
        }
    }

    /// <summary>TEST-ONLY seam (ablation of the "unpayable at resume" assert): rewrites a remaining cost step just before it
    /// runs on the resume path. Null in production; never set by engine code (I1 IL scan).</summary>
    internal Func<CostStep, CostStep>? TestCostStepRewrite { get; set; }

    private static bool IsAbilityRequest(DecisionRequest? r) => r is AbilityTargetsRequest or AbilityCostChoiceRequest or AbilityManaPaymentRequest;

    // ------------------------------------------------------------------ lookup
    private bool TryAbility(int objId, int idx, out GameObject obj, out CardDefinition def, out ActivatedDef ab)
    {
        obj = null!; def = null!; ab = null!;
        if (!State.Objects.TryGetValue(objId, out var o)) return false;
        if (!Cards.TryGet(o.DefinitionId, out var d) || d == null || d.Activated == null) return false;
        if (idx < 0 || idx >= d.Activated.Count) return false;
        obj = o; def = d; ab = d.Activated[idx];
        return true;
    }

    /// <summary>The ability seen as the one-effect spell with the same effect: target legality and resolution reuse the spell code.</summary>
    private static CardDefinition AbilityAsSpell(CardDefinition def, ActivatedDef ab) => def with
    {
        Effect = ab.Effect, EffectValue = ab.EffectValue, TargetsRequired = ab.TargetsRequired, TargetType = ab.TargetType,
        EffectTargetPlayer = ab.EffectTargetPlayer, CounterKind = ab.CounterKind,
    };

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
            if (EffectHooks.LayerOf(e.Node) == 2 && e.Timestamp > mark.Seq && EffectHooks.EntryAppliesTo(e, o, State, Cards)) return true;
        return false;
    }

    // ------------------------------------------------------------------ legality (offer and submit)
    /// <summary>Null when the ability can be activated now (targets and ward aside), else the reason (602.5, 118.3, 119.4, 302.6).</summary>
    private string? WhyCannotActivate(int player, int objId, int idx)
    {
        if (!TryAbility(objId, idx, out var o, out var def, out var ab)) return $"Object {objId} has no activated ability #{idx}.";
        if (!def.Supported) return $"{def.Name} is not supported by engine {EngineVersion.Current}: {def.UnsupportedReason}.";
        string name = $"{def.Name} #{objId}";
        if (ab.Zone == "battlefield")
        {
            if (o.Zone != Zone.Battlefield) return $"{name} is not on the battlefield.";
            if (EffectHooks.DerivedController(o, State, Cards) != player) return $"You do not control {name} (602.2).";
        }
        else if (o.Zone != Zone.Hand || !State.Players[player].Hand.Contains(objId)) return $"{name} is not in your hand.";
        if (ab.Timing == "sorcery" && !CanPlaySorcerySpeed(player))
            return $"{name}: activate only as a sorcery (602.5d): your main phase, empty stack.";
        if (ab.OncePerTurn && State.ActivationsThisTurn?.Contains(new ActivationUse(objId, idx)) == true)
            return $"{name}: this ability was already activated this turn (602.5b).";
        if (ab.IfControlsDef != null && !ControlsDef(player, ab.IfControlsDef)) return $"{name}: activation condition not met.";
        if (ab.IfControlsCommander && !ControlsCommander(player)) return $"{name}: activation condition not met (you control no commander).";
        var k = ab.Costs;
        bool onBf = o.Zone == Zone.Battlefield;
        if (k.Tap || k.Untap)
        {
            if (!onBf) return $"{name} can't be tapped or untapped: it is not a permanent (118.3).";
            if (k.Tap && o.Tapped) return $"{name} is already tapped (118.3).";
            if (k.Untap && !o.Tapped) return $"{name} is untapped and can't pay {{Q}} (118.3).";
            if (IsCreature(o) && IsSummoningSick(o)) return $"{name} has summoning sickness (302.6, 602.5a).";
        }
        if (k.SacrificeSelf && !onBf) return $"{name} can't be sacrificed: it is not a permanent (701.21a).";
        if (k.RemoveP1P1 > 0 && (!onBf || o.PlusOneCounters < k.RemoveP1P1)) return $"{name} has fewer than {k.RemoveP1P1} +1/+1 counters (118.3).";
        if (k.DiscardSelf && !(o.Zone == Zone.Hand && State.Players[player].Hand.Contains(objId))) return $"{name} is not in your hand to discard (118.3).";
        if (k.DiscardCount > 0 && DiscardCandidates(player, objId, ab).Length < k.DiscardCount) return $"Not enough cards in hand to discard {k.DiscardCount} (118.3).";
        if (k.PayLife > 0 && State.Players[player].Life < k.PayLife) return $"Can't pay {k.PayLife} life with {State.Players[player].Life} (119.4).";
        if (k.Mana is ManaCost m && !m.IsZero && !State.Players[player].Mana.CanPay(m))
            return $"Insufficient mana to pay {m} (pool {FormatPool(State.Players[player].Mana)}). Activate mana abilities first.";
        return null;
    }

    private ImmutableArray<int> DiscardCandidates(int player, int sourceId, ActivatedDef ab)
        => State.Players[player].Hand.Where(id => !(ab.Costs.DiscardSelf && id == sourceId)).ToImmutableArray();

    private ManaCost TotalAbilityCost(ActivatedDef ab, ImmutableArray<Target> targets, int player)
    {
        var cost = ab.Costs.Mana ?? ManaCost.Zero;
        foreach (var t in targets)
        {
            if (t.Type != TargetType.Permanent || !State.Objects.TryGetValue(t.Id, out var o) || o.ControllerIndex == player) continue;
            if (EffectHooks.EffectiveWard(o, State, Cards) is ManaCost w) cost = AddCosts(cost, w); // engine ward model (702.21, see report)
        }
        return cost;
    }

    /// <summary>Every legal target for which the activation can still be completed (its total cost, ward included, is payable).</summary>
    private ImmutableArray<TargetOption> AbilityTargetOptions(CardDefinition def, ActivatedDef ab, int player)
    {
        var pool = State.Players[player].Mana;
        return LegalTargetOptions(AbilityAsSpell(def, ab), player)
            .Where(opt => pool.CanPay(TotalAbilityCost(ab, ImmutableArray.Create(new Target(opt.Type, opt.Id)), player)))
            .ToImmutableArray();
    }

    /// <summary>Activated abilities the priority holder can start now (each one can also be completed).</summary>
    private IEnumerable<AvailableAction> AvailableAbilities(int pi)
    {
        var pl = State.Players[pi];
        foreach (var id in State.Battlefield.Concat(pl.Hand))
        {
            if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var def) || def?.Activated == null) continue;
            foreach (var ab in def.Activated)
            {
                if (WhyCannotActivate(pi, id, ab.Index) != null) continue;
                if (ab.TargetsRequired > 0 && AbilityTargetOptions(def, ab, pi).IsEmpty) continue;
                yield return new AvailableAction(PriorityActionType.ActivateAbility, id, def.Id, ab.Index);
            }
        }
    }

    // ------------------------------------------------------------------ choose phase
    private SubmitResult BeginActivation(PriorityActionRequest req, int objId, int idx)
    {
        string? why = WhyCannotActivate(req.PlayerIndex, objId, idx);
        if (why != null) return SubmitResult.Fail(why);
        TryAbility(objId, idx, out _, out var def, out var ab);
        if (ab.TargetsRequired > 0 && AbilityTargetOptions(def, ab, req.PlayerIndex).IsEmpty)
            return SubmitResult.Fail($"{def.Name}: no legal target that you could pay for; cannot activate (602.2, 601.2c).");
        _activation = new PendingActivation(objId, idx, req.PlayerIndex, ImmutableArray<Target>.Empty, ab.TargetsRequired == 0, null, null, false);
        return ContinueActivationChoices();
    }

    private SubmitResult ContinueActivationChoices()
    {
        var a = _activation!;
        if (!TryAbility(a.SourceObjectId, a.AbilityIndex, out var o, out var def, out var ab))
            throw new InvalidOperationException("activation source vanished during choices (state is frozen between requests)");
        if (!a.TargetsChosen)
        {
            Pending = new AbilityTargetsRequest(NextReq(), a.Player, o.Id, ab.Index, $"Choose the target for {def.Name}: {ab.Text}.",
                AbilityTargetOptions(def, ab, a.Player));
            return SubmitResult.Success();
        }
        if (ab.Costs.DiscardCount > 0 && a.DiscardIds == null)
        {
            var sets = DiscardOptions(a.Player, o.Id, ab);
            if (sets.Length == 1) a = _activation = a with { DiscardIds = sets[0] };
            else
            {
                Pending = new AbilityCostChoiceRequest(NextReq(), a.Player, o.Id, ab.Index, "discard", ab.Costs.DiscardCount, sets);
                return SubmitResult.Success();
            }
        }
        if (!a.ManaChosen)
        {
            var cost = TotalAbilityCost(ab, a.Targets, a.Player);
            var allocs = ManaAllocations(State.Players[a.Player].Mana, cost);
            if (allocs.Length > 1)
            {
                Pending = new AbilityManaPaymentRequest(NextReq(), a.Player, o.Id, ab.Index, cost, State.Players[a.Player].Mana, allocs);
                return SubmitResult.Success();
            }
            a = _activation = a with { ManaChosen = true, GenericFrom = allocs.Length == 1 ? allocs[0].ToGenericFrom() : null };
        }
        _activation = null;
        Pending = null;
        CommitActivation(a, o, def, ab);
        if (Paused()) return SubmitResult.Success(); // resume pays the remaining costs and gives priority back
        AutoAdvance();
        return SubmitResult.Success();
    }

    private ImmutableArray<ImmutableArray<int>> DiscardOptions(int player, int sourceId, ActivatedDef ab)
    {
        var cand = DiscardCandidates(player, sourceId, ab);
        var res = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        void Rec(int start, ImmutableArray<int> acc)
        {
            if (acc.Length == ab.Costs.DiscardCount) { res.Add(acc); return; }
            for (int i = start; i < cand.Length; i++) Rec(i + 1, acc.Add(cand[i]));
        }
        Rec(0, ImmutableArray<int>.Empty);
        return res.ToImmutable();
    }

    /// <summary>Every distinct way the pool pays the generic part after the colored parts (empty when unpayable).</summary>
    internal static ImmutableArray<ManaAllocation> ManaAllocations(ManaPool pool, ManaCost cost)
    {
        if (!pool.CanPay(cost)) return ImmutableArray<ManaAllocation>.Empty;
        int[] rem = { pool.White - cost.White, pool.Blue - cost.Blue, pool.Black - cost.Black, pool.Red - cost.Red, pool.Green - cost.Green, pool.Colorless - cost.Colorless };
        var res = ImmutableArray.CreateBuilder<ManaAllocation>();
        var x = new int[6];
        void Rec(int c, int left)
        {
            if (c == 5) { if (left <= rem[5]) { x[5] = left; res.Add(new ManaAllocation(x[0], x[1], x[2], x[3], x[4], x[5])); } return; }
            for (int n = Math.Min(left, rem[c]); n >= 0; n--) { x[c] = n; Rec(c + 1, left - n); }
        }
        Rec(0, cost.Generic);
        return res.ToImmutable();
    }

    private SubmitResult SubmitAbilityTargets(AbilityTargetsRequest req, AbilityTargetsResponse resp)
    {
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale target request).");
        if (resp.Targets.Length != 1) return SubmitResult.Fail("This ability needs exactly 1 target.");
        var t = resp.Targets[0];
        if (!req.Options.Any(o => o.Type == t.Type && o.Id == t.Id)) return SubmitResult.Fail($"Target {t.Type} {t.Id} is not one of the offered legal targets.");
        _activation = a with { Targets = resp.Targets, TargetsChosen = true };
        return ContinueActivationChoices();
    }

    private SubmitResult SubmitAbilityCostChoice(AbilityCostChoiceRequest req, AbilityCostChoiceResponse resp)
    {
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale cost request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        _activation = a with { DiscardIds = req.Options[resp.OptionIndex] };
        return ContinueActivationChoices();
    }

    private SubmitResult SubmitAbilityMana(AbilityManaPaymentRequest req, AbilityManaPaymentResponse resp)
    {
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale mana request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        _activation = a with { ManaChosen = true, GenericFrom = req.Options[resp.OptionIndex].ToGenericFrom() };
        return ContinueActivationChoices();
    }

    // ------------------------------------------------------------------ commit phase
    private void CommitActivation(PendingActivation a, GameObject o, CardDefinition def, ActivatedDef ab)
    {
        int sid = State.NextStackId;
        var item = new StackItem(sid, StackItemKind.ActivatedAbility, def.Id, a.Player, o.Id, a.Targets,
            TriggerName: $"{def.Name}: {ab.Text}", Effect: ab.Effect, EffectValue: ab.EffectValue, EffectTargetPlayer: ab.EffectTargetPlayer,
            AbilityIndex: ab.Index, SourceLki: EffectHooks.LastKnownOf(o, State, Cards));
        Append(new AbilityActivatedEvent(0, item, ab.OncePerTurn)); // 602.2a: on the stack before any cost is paid
        var cost = TotalAbilityCost(ab, a.Targets, a.Player);
        if (!cost.IsZero)
        {
            var after = State.Players[a.Player].Mana.TryPay(cost, a.GenericFrom)
                ?? throw new InvalidOperationException($"activation mana {cost} unpayable at commit (checked at choice time)");
            Append(new ManaPoolSetEvent(0, a.Player, after));
        }
        if (ab.Costs.Tap) Append(new ObjectTappedEvent(0, o.Id, true));
        if (ab.Costs.Untap) Append(new ObjectTappedEvent(0, o.Id, false));
        if (ab.Costs.RemoveP1P1 > 0) Append(new CounterChangedEvent(0, o.Id, State.Objects[o.Id].PlusOneCounters - ab.Costs.RemoveP1P1));
        var steps = ImmutableArray.CreateBuilder<CostStep>();
        if (ab.Costs.PayLife > 0) steps.Add(new PayLifeStep(a.Player, ab.Costs.PayLife));
        foreach (var id in a.DiscardIds ?? ImmutableArray<int>.Empty) steps.Add(new CostMoveStep(id, Zone.Hand, a.Player, "discarded (cost)"));
        if (ab.Costs.DiscardSelf) steps.Add(new CostMoveStep(o.Id, Zone.Hand, a.Player, "discarded (cost)"));
        if (ab.Costs.SacrificeSelf) steps.Add(new CostMoveStep(o.Id, Zone.Battlefield, a.Player, "sacrificed (cost)"));
        RunActivationSteps(sid, steps.ToImmutable(), new ActivationTail(sid, a.Player), resume: false);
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
                                             : mo.ControllerIndex == mv.Player)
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
                    MoveZone(mv.ObjectId, Zone.Graveyard, sid, mv.Reason); // 701.9a discard / 701.21a sacrifice (routed, I6)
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

    // ------------------------------------------------------------------ resolution
    /// <summary>608.2b: recheck the target with the ability's own legality (the controller is the ability's, 113.7a); all illegal
    /// means the ability does nothing and leaves the stack. The source leaving is not a fizzle; damage keywords come from the
    /// source's last-known information when it is gone (608.2h).</summary>
    private void ResolveActivated(StackItem top, CardDefinition def)
    {
        int ctl = top.ControllerIndex;
        if (def.Activated == null || top.AbilityIndex >= def.Activated.Count)
            throw new InvalidOperationException($"activated ability #{top.AbilityIndex} of {def.Id} missing at resolution");
        var ab = def.Activated[top.AbilityIndex];
        var sdef = AbilityAsSpell(def, ab);
        Target? tgt = null;
        if (ab.TargetsRequired > 0)
        {
            foreach (var t in top.Targets)
                if (IsTargetLegal(t, sdef, ctl)) { tgt = t; break; }
            if (tgt == null) { Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Fizzle, null, null)); return; }
        }
        int src = top.SourceObjectId;
        switch (top.Effect)
        {
            case CardEffect.DrawCards:
                DrawN(ctl, top.EffectValue, new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDraw));
                return;
            case CardEffect.GainLife:
                {
                    var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityLife);
                    if (!State.Players[ctl].IsAlive) { RunTail(tail, null); return; } // the helper is a silent no-op for a gone player
                    GainLifeNPausable(ctl, State.Players[ctl].Life + top.EffectValue, tail);
                    return;
                }
            case CardEffect.AddCounters:
                if (State.Objects.TryGetValue(tgt!.Id, out var co))
                    Append(new CounterChangedEvent(0, tgt.Id, co.PlusOneCounters + top.EffectValue));
                Append(new SpellResolvedEvent(0, top.StackId, SpellOutcome.Counters, tgt.Id, null));
                return;
            case CardEffect.DamageAny when tgt != null:
                {
                    var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDamage);
                    var lki = State.Objects.ContainsKey(src) ? null : top.SourceLki;
                    if (tgt.Type == TargetType.Player) DealAbilityDamage(src, ctl, top.EffectValue, tgt.Id, null, top.StackId, lki, tail);
                    else DealAbilityDamage(src, ctl, top.EffectValue, null, tgt.Id, top.StackId, lki, tail);
                    return;
                }
            case CardEffect.LoseLife when tgt != null:
                {
                    var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityLifeLoss);
                    if (!State.Players[tgt.Id].IsAlive) { RunTail(tail, null); return; }
                    LoseLifeNPausable(tgt.Id, top.EffectValue, tail);
                    return;
                }
            case CardEffect.DamageAny:
                {
                    var players = PlayerSet(top.EffectTargetPlayer, ctl).ToImmutableArray();
                    var dtail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityDamage);
                    for (int i = 0; i < players.Length; i++)
                        if (!DealEffectDamagePausable(src, ctl, top.EffectValue, players[i], null, top.StackId))
                        {
                            _pendingReplacement!.SetRemainder(new DamageSetRemainder(src, ctl, top.EffectValue, top.StackId, players.Skip(i + 1).ToImmutableArray(), dtail));
                            return;
                        }
                    RunTail(dtail, null);
                    return;
                }
            case CardEffect.LoseLife:
                {
                    var players = PlayerSet(top.EffectTargetPlayer, ctl).ToImmutableArray();
                    var ltail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityLifeLoss);
                    for (int i = 0; i < players.Length; i++)
                        if (!LoseLifeNPausable(players[i], top.EffectValue))
                        {
                            _pendingReplacement!.SetRemainder(new LifeSetRemainder(top.EffectValue, players.Skip(i + 1).ToImmutableArray(), ltail));
                            return;
                        }
                    RunTail(ltail, null);
                    return;
                }
            default:
                throw new InvalidOperationException($"activated effect {top.Effect} has no resolution (loader should have rejected it)");
        }
    }

    /// <summary>Ability damage: the source's deathtouch/lifelink come from the live object, or from its last-known definition
    /// when it has left (608.2h; printed keywords only: a gone object's layer-granted keywords are not in LastKnownInfo).</summary>
    private bool DealAbilityDamage(int sourceId, int controller, int amount, int? recipPlayer, int? recipObj, int causeStack, LastKnownInfo? lki, ReplacementTail tail)
    {
        if (lki == null || amount <= 0) return DealEffectDamagePausable(sourceId, controller, amount, recipPlayer, recipObj, causeStack, tail);
        bool creature = false, dt = false, ll = false;
        if (Cards.TryGet(lki.DefinitionId, out var ld) && ld != null)
        {
            creature = ld.IsCreature;
            dt = creature && ld.Keywords?.Contains(Keywords.Deathtouch) == true;
            ll = creature && ld.Keywords?.Contains(Keywords.Lifelink) == true;
        }
        return CommitThenTail(new DamageDealtEvent(0, sourceId, controller, amount, recipPlayer, recipObj, false, ll ? amount : 0, dt, causeStack), tail,
            dev => { if (dev is DamageDealtEvent d && d.Amount > 0) QueueDealsDamageTriggers(sourceId, controller, d.Seq); });
    }
}
