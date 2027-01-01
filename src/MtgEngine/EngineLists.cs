using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.46 (v0.30, walkthrough 2026-12-18-batch5 §4-5, D81): effect lists in spells and triggered abilities run through the
/// one effect runner (RunAbilityEffects, as activated lists do); "if you don't"; "its controller" (targetController); an optional
/// action that can't be performed when it is reached is not performed (CR 118.12, 608.2d).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (EffectListTests): a list runs only its first effect; an optional action that can't be performed
    /// is asked anyway (and counts as done on "yes"); "its controller" read from the card now instead of its last-known information.</summary>
    [System.Flags] internal enum ListAblation { None = 0, FirstEffectOnly = 1, AskImpossible = 2, TargetControllerLive = 4 }
    internal ListAblation TestListAblation { get; set; }

    /// <summary>608.2d, 118.12: whether the optional action of `e` can be performed now. Only actions that can become impossible are
    /// checked: sacrificing the source (it must still be that permanent under the ability's controller, 701.21a, 400.7) and acting on
    /// the ability's target (it must still be there). Drawing from an empty library is not impossible (608.2d).</summary>
    private bool OptionalPossible(AbilityRun run, AbilityEffect e)
    {
        if ((TestListAblation & ListAblation.AskImpossible) != 0) return true;
        switch (e.Effect)
        {
            case CardEffect.Sacrifice:
                return State.Objects.TryGetValue(run.SourceId, out var so) && so.Zone == Zone.Battlefield && Ctl(so, StoredCtl.Actions) == run.Controller;
            case CardEffect.MoveZoneTo when e.Word == "chosen": // 0.3.48: possible when something matches
                return !ChosenObjectOptions(run, e).IsEmpty;
            case CardEffect.PayMana: // E8b (118.3, 608.2d, INT-49): a cost that can't be paid isn't offered
                return e.Word == PayX || AffordableWithSources(run.Controller, ManaCost.Parse(e.Word), null); // D103: X can be 0 (107.3f)
            case CardEffect.DiscardHand: // E10 (608.2d): with an empty hand "yes" is still offered; X is 0 either way
                return true;
            case CardEffect.Discard: // 0.3.48 (701.9): an empty hand discards nothing
                return !State.Players[run.Controller].Hand.IsEmpty;
            case CardEffect.MoveZoneTo:
            case CardEffect.DestroyTargetCreature when e.Word != "random":
                if (DescribedTargets.OnItself(e)) return State.Objects.TryGetValue(run.SourceId, out var own) && own.Zone == Zone.Battlefield; // D127
                return run.Target is { Type: TargetType.Permanent } t && State.Objects.TryGetValue(t.Id, out var to) && to.Zone == Zone.Battlefield;
            default:
                return true;
        }
    }

    /// <summary>The list-only effects of the runner (RunAbilityEffect's default branch hands them here); false = not one of them.</summary>
    private bool TryRunListEffect(AbilityRun run, AbilityEffect e, ReplacementTail next, out bool result)
    {
        result = false;
        if (e.Effect == CardEffect.MoveZoneTo && TryRunZoneReturn(run, e, next, out result)) return true; // 0.3.49 (v0.33, D84)
        int cause = run.StackId < 0 ? -1 : run.StackId;
        switch (e.Effect)
        {
            case CardEffect.TapTarget when e.Word == PerOpponentWord: // E9b (701.26a): each creature still legal for its player
                foreach (var pt in RunTargets(run))
                    if (State.Objects.TryGetValue(pt.Id, out var po) && po.Zone == Zone.Battlefield && !po.Tapped) Append(new ObjectTappedEvent(0, pt.Id, true));
                result = RunTail(next, null); return true;
            case CardEffect.Sacrifice when IsPlayerSacrifice(e): // E9b (701.21a): "that player sacrifices a permanent of their choice"
                result = RunChosenMove(run, e, next); return true;
            case CardEffect.Sacrifice: // 701.21a: "sacrifice it" (the source), routed (I6)
                if (State.Objects.TryGetValue(run.SourceId, out var so) && so.Zone == Zone.Battlefield && Ctl(so, StoredCtl.Actions) == run.Controller)
                {
                    ContinueMoves(ImmutableArray.Create(new MoveIntent(run.SourceId, Zone.Graveyard, cause, "sacrificed", null, false, false, null)), next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case CardEffect.Discard: // 0.3.48 (v0.32, D83; 701.9)
                result = RunDiscardEffect(run, e, next); return true;
            case CardEffect.DiscardHand: // E10 (701.9a)
                result = RunDiscardHand(run, next); return true;
            case CardEffect.AdditionalLand: // E8a row 8 (305.2)
                Append(new AdditionalLandEvent(0, run.Controller, e.Value, run.StackId));
                result = RunTail(next, null); return true;
            case CardEffect.Scry: // 0.3.50 (v0.34; 701.22)
                result = RunScryEffect(run, e, next); return true;
            case CardEffect.MoveZoneTo when e.Word == "chosen": // 0.3.48 (v0.32, D83; 608.2c): chosen as it resolves, not targeted
                result = RunChosenMove(run, e, next); return true;
            case CardEffect.CreateToken when e.TokenId is string ltok: // 0.3.48 (v0.32, D83): "you" or "its controller" (INT-48)
                {
                    int? who = e.Word == "targetController" ? TargetControllerNow(run) : run.Controller;
                    int n = Math.Max(0, e.Value);
                    if (who is int tp && State.Players[tp].IsAlive && n > 0)
                    {
                        var made = CreateTokens(ltok, tp, n, run.StackId < 0 ? null : run.StackId, $"{Cards.Get(run.DefId).Name} creates tokens", e.Tapped);
                        if (next is AbilityEffectsTail lt) next = lt with { Run = lt.Run with { Made = made } }; // D105 (603.12): "when you do"
                    }
                    result = RunTail(next, null); return true;
                }
            case CardEffect.MoveZoneTo when e.Word == DslVocabulary.TargetCardInGraveyard: // 115.2, 400.7: that card, still in a graveyard
                if (run.Target is { Type: TargetType.Card } gt && State.Objects.TryGetValue(gt.Id, out var go) && go.Zone == Zone.Graveyard)
                {
                    MoveZone(gt.Id, Zone.Exile, cause, "exiled", tail: next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case CardEffect.MoveZoneTo when e.Word == "group": // D101: "exile each [group]"
                result = RunExileGroup(run, e, next); return true;
            case CardEffect.MoveZoneTo: // the ability's target to Destination (exile: Swords to Plowshares)
                if (run.Target is { Type: TargetType.Permanent } mt && State.Objects.TryGetValue(mt.Id, out var mo) && mo.Zone == Zone.Battlefield)
                {
                    var dest = e.Destination ?? Zone.Graveyard;
                    if (dest == Zone.Exile) next = HandOnLeavers(next, new[] { mt.Id });
                    if (dest == Zone.Library) // D109 (401.7): beneath the top X cards of its owner's library
                    {
                        MoveZone(mt.Id, dest, cause, "put into library", toTop: LibraryDepth.TestOnTop, tail: next, beneath: LibraryDepth.TestOnTop ? null : e.Value);
                        result = !Paused(); return true;
                    }
                    MoveZone(mt.Id, dest, cause, dest == Zone.Exile ? "exiled" : dest == Zone.Hand ? "returned to hand" : "put into graveyard", tail: next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case CardEffect.GainLife when e.Word == "targetController":
                {
                    // 608.2h (INT-48, Wizards ruling 2022-12-08): "its controller": the target's controller now, or as it last existed
                    // on the battlefield if it left (the logged move's last-known information).
                    int? who = TargetControllerNow(run);
                    if (who is not int p || !State.Players[p].IsAlive) { result = RunTail(next, null); return true; }
                    result = GainLifeNPausable(p, Numbers.Add(State.Players[p].Life, e.Value), next); return true;
                }
        }
        return false;
    }

    /// <summary>608.2h (INT-48, Wizards ruling 2022-12-08): "its controller": the target's controller now, or as it last existed on the
    /// battlefield if it left (the logged move's last-known information). 0.3.48: shared by gainLife and createToken.</summary>
    private int? TargetControllerNow(AbilityRun run)
    {
        if (run.Target is not { Type: TargetType.Permanent } ct) return null;
        if (State.Objects.TryGetValue(ct.Id, out var co) && co.Zone == Zone.Battlefield) return Ctl(co);
        if (LastKnownFromLog(ct.Id) is LastKnownInfo lk)
            return (TestListAblation & ListAblation.TargetControllerLive) != 0 ? lk.OwnerIndex : lk.ControllerIndex;
        return null;
    }

    /// <summary>A spell with an effect list (608.2c): after the 608.2b check of its target, its effects run in order through the
    /// runner; then the spell's own move (ResolveSpellTail).</summary>
    private void ResolveSpellList(StackItem top, CardDefinition def, ImmutableArray<AbilityEffect> list)
    {
        Target? tgt = null;
        ImmutableArray<Target>? all = null;
        if (def.AnyNumberOfTargets)
        {
            // 0.3.49 (v0.33, D84; 601.2c, 608.2b): any number of targets, zero included; each is rechecked, and the spell does nothing
            // only if it has targets and all of them are illegal. Zero chosen is not a fizzle.
            var legal = top.Targets.Where(t => IsTargetLegal(t, def, top.ControllerIndex)).ToImmutableArray();
            if (!top.Targets.IsEmpty && legal.IsEmpty) { FizzleSpell(top); return; }
            all = legal;
            tgt = legal.IsEmpty ? null : legal[0];
        }
        else if (def.TargetsRequired > 0)
        {
            foreach (var t in top.Targets)
                if (IsTargetLegal(t, def, top.ControllerIndex)) { tgt = t; break; }
            if (tgt == null) { FizzleSpell(top); return; } // 608.2b: the whole spell does nothing
        }
        var run = new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, def.Id, -1, tgt, null, list, AllTargets: all, X: top.Choices?.X);
        RunAbilityEffects(run, 0, new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.AbilityEffects, tgt?.Id, null));
    }

    /// <summary>A triggered ability with an effect list (Effect EffectList, Pump.List): its effects in order through the runner.</summary>
    private void ResolveTriggerList(StackItem top, CardDefinition def, ImmutableArray<AbilityEffect> list)
    {
        LastKnownInfo lki = State.Objects.TryGetValue(top.SourceObjectId, out var so)
            ? EffectHooks.LastKnownOf(so, State, Cards) : FallbackLKI(def.Id, top.ControllerIndex);
        // 0.3.49 (v0.33, D84): a list with a chosen target (a zone return) gets it; 608.2b already rechecked it (all illegal: no run).
        Target? tt = top.TargetSpec != null && !top.Targets.IsEmpty
            ? top.Targets.FirstOrDefault(t => TriggerTargetLegal(ParseTargetSpec(BoundSpec(top.TargetSpec, top.SourceObjectId)), t, top.ControllerIndex, top.SourceObjectId)) : null;
        var run = new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, def.Id, -1, tt, lki, list,
            TriggerObject: top.Pump?.TriggerObject, EventPlayer: top.Pump?.EventPlayer, EventAmount: top.Pump?.EventAmount,
            AllTargets: IsPerPlayerTarget(top.Pump) ? LegalPerPlayerTargets(top) : null); // 0.3.51 (v0.35): the object the trigger saw (stamped when queued, I7)
        RunAbilityEffects(run, 0, new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects));
    }
}
