using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// 0.3.34 (ruling 84d2701, walkthrough docs/walkthroughs/2026-12-10-mana-during-payment.md, D68): mana abilities while paying.
// 601.2c targets come first; 601.2f locks the total; 601.2g the payer may activate mana abilities (605.3a); 601.2h pays.
// An activation's targets are those the pool plus the payer's {T}-only mana sources can pay for (declared approximation, D68:
// every legal target once cancel exists, O-15). When the pool can't pay the locked total, a ManaSourcesRequest asks which
// sources to use; the choice is staged with the cast or activation and committed first in its commit, with the same events
// the sources' own priority actions append. Nothing here appends an event outside AppendManaSources.
namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (each shown failing in the report). Never set by engine code.</summary>
    [Flags] internal enum MpAblation { None = 0, PoolOnlyTargets = 1, NoSourcesStep = 2, PoolOnlyUntargeted = 4 }
    internal static MpAblation TestMpAblation { get; set; }

    /// <summary>The mana abilities the seat could activate at priority right now, with the priority offer's own legality
    /// (controlled, untapped, 302.6 summoning sickness, 602.5b once each turn, activation conditions): plain mana abilities
    /// (the same loop as the priority request) and activated mana abilities (605.1a; no targets) that WhyCannotActivate allows.</summary>
    internal List<AvailableAction> ManaSourceOffersForTest(int pi) => ManaSourceOffers(pi);
    private List<AvailableAction> ManaSourceOffers(int pi)
    {
        var res = new List<AvailableAction>();
        foreach (var bid in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(bid, out var bo)) continue;
            if (Ctl(bo, StoredCtl.Actions) != pi || bo.Tapped) continue; // I23 (602.2)
            CardDefinition def;
            try { def = Cards.Get(bo.DefinitionId); } catch { continue; }
            if (ManaTapSick(bo)) continue; // 302.6
            var mana = ManaAbilitiesOf(bo);
            for (int mi = 0; mi < mana.Count; mi++) res.Add(new AvailableAction(PriorityActionType.ActivateManaAbility, bid, def.Id, mi));
        }
        foreach (var id in State.Battlefield.Concat(State.Players[pi].Hand))
        {
            if (!State.Objects.TryGetValue(id, out var o) || !AbilityDefOf(o, out var def) || def.Activated == null) continue;
            foreach (var ab in def.Activated)
                if (ab.IsManaAbility && ab.TargetsRequired == 0 && WhyCannotActivate(pi, id, ab.Index) == null)
                    res.Add(new AvailableAction(PriorityActionType.ActivateAbility, id, def.Id, ab.Index) { Sentence = Describe.ActivatedSentence(def, ab, Cards) });
        }
        return res;
    }

    /// <summary>The object an activation can't use for mana while paying: its own source when the ability taps, untaps or
    /// sacrifices it (the cost needs it untapped / present, 601.2h).</summary>
    private static int? PaymentExclude(int sourceId, ActivatedDef ab) => ab.Costs.Tap || ab.Costs.Untap || ab.Costs.SacrificeSelf ? sourceId : null;

    /// <summary>The {T}-only sources (PLAYER_API.md §4's set and order) usable while paying.</summary>
    private List<PlanSource> PaymentSources(int pi, int? exclude) => PlanSources(pi, ManaSourceOffers(pi), exclude);

    /// <summary>Every way of using each source, flattened in source order, then variant order.</summary>
    private static ImmutableArray<ManaSourceOption> SourceOptions(List<PlanSource> sources)
        => sources.SelectMany(s => s.Variants.Select(v => new ManaSourceOption(s.ObjectId, v.Type, v.AbilityIndex, v.Choice, v.Produced)))
            .ToImmutableArray();

    /// <summary>Whether the pool plus some choice of the payer's sources pays <paramref name="cost"/>.</summary>
    private bool AffordableWithSources(int pi, ManaCost cost, int? exclude)
    {
        var pool = State.Players[pi].Mana;
        return pool.CanPay(cost) || Feasible(pool, cost, PaymentSources(pi, exclude));
    }

    /// <summary>The 601.2g request for a total the pool can't pay, or null when no choice of sources pays it (then the payment
    /// step is asked as before and rejects the shortfall).</summary>
    private ManaSourcesRequest? SourcesRequest(int pi, ManaCost cost, int? exclude, int? handCardId, int? sourceObjectId, int? abilityIndex)
    {
        if ((TestMpAblation & MpAblation.NoSourcesStep) != 0) return null;
        var pool = State.Players[pi].Mana;
        var sources = PaymentSources(pi, exclude);
        if (PlanFor(pool, cost, sources) is not { } plan) return null;
        var opts = SourceOptions(sources);
        var sug = ImmutableArray.CreateBuilder<int>(plan.Length);
        foreach (var st in plan)
            for (int i = 0; i < opts.Length; i++)
                if (opts[i].ObjectId == st.ObjectId && opts[i].Type == st.Type && opts[i].AbilityIndex == st.AbilityIndex && opts[i].Choice == st.Choice)
                { sug.Add(i); break; }
        return new ManaSourcesRequest(NextReq(), pi, cost, pool, opts, sug.ToImmutable(), handCardId, sourceObjectId, abilityIndex);
    }

    /// <summary>Null when the answer can be staged; otherwise the rejection (I15). The options are recomputed from live state,
    /// which is frozen between requests (only a leave changes it, and the leave re-asks).</summary>
    private string? CheckSourcesAnswer(ManaSourcesRequest req, ManaSourcesResponse resp, int? exclude)
    {
        var live = SourceOptions(PaymentSources(req.PlayerIndex, exclude));
        if (!live.SequenceEqual(req.Options)) return "The mana sources on offer changed; answer the current request.";
        var seen = new HashSet<int>();
        var pool = State.Players[req.PlayerIndex].Mana;
        foreach (var i in resp.Chosen.IsDefault ? ImmutableArray<int>.Empty : resp.Chosen)
        {
            if (i < 0 || i >= req.Options.Length) return $"Mana source option {i} is not offered.";
            if (!seen.Add(req.Options[i].ObjectId)) return $"Object {req.Options[i].ObjectId} can be used for mana only once ({{T}}).";
            pool = Plus(pool, req.Options[i].Produced);
        }
        if (!pool.CanPay(req.Cost))
            return $"With these sources the pool would be {FormatPool(pool)}, which can't pay {req.Cost} (601.2h: no partial payment).";
        return null;
    }

    private static ImmutableArray<ManaSourceOption> ChosenOptions(ManaSourcesRequest req, ManaSourcesResponse resp)
        => (resp.Chosen.IsDefault ? ImmutableArray<int>.Empty : resp.Chosen).Select(i => req.Options[i]).ToImmutableArray();

    /// <summary>The pool once the staged sources are used (for the allocation step that follows).</summary>
    private static ManaPool Projected(ManaPool pool, ImmutableArray<ManaSourceOption>? chosen)
        => chosen is { } cs ? cs.Aggregate(pool, (p, o) => Plus(p, o.Produced)) : pool;

    /// <summary>Whether every staged source can still be used as staged (a leave can take one away).</summary>
    private bool StagedSourcesLive(int pi, ImmutableArray<ManaSourceOption>? chosen, int? exclude)
    {
        if (chosen is not { } cs || cs.IsEmpty) return true;
        var live = SourceOptions(PaymentSources(pi, exclude));
        return cs.All(live.Contains);
    }

    /// <summary>601.2g / 605.3b: the staged sources' facts, in option order, as each source's own priority action appends them:
    /// a plain mana ability taps and adds its one mana (ActivateMana); an activated mana ability is logged, taps, then adds
    /// its mana effect by effect (CommitActivation's mana path), its colour choice already made in the option.</summary>
    private void AppendManaSources(int pi, ImmutableArray<ManaSourceOption>? chosen)
    {
        if (chosen is not { } cs) return;
        foreach (var s in cs)
        {
            var o = State.Objects[s.ObjectId];
            if (s.Type == PriorityActionType.ActivateManaAbility)
            {
                var abs = ManaAbilitiesOf(o);
                Append(new ObjectTappedEvent(0, s.ObjectId, true));
                Append(new ManaAddedEvent(0, pi, abs[s.AbilityIndex].Color, 1));
                continue;
            }
            if (!TryAbility(s.ObjectId, s.AbilityIndex, out _, out _, out var ab))
                throw new InvalidOperationException($"staged mana source {s.ObjectId}#{s.AbilityIndex} vanished (checked when staged)");
            Append(new ManaAbilityActivatedEvent(0, pi, s.ObjectId, ab.Index, ab.OncePerTurn));
            Append(new ObjectTappedEvent(0, s.ObjectId, true));
            foreach (var e in ab.Effects)
            {
                ImmutableArray<ManaColor>? opts = e.FromCommanderIdentity ? EffectHooks.CommanderIdentity(pi, State, Cards)
                    : e.CouldProduce is string cps ? CouldProduceColors(cps, pi, s.ObjectId) // 0.3.38 (106.7)
                    : e.Choice is { Length: > 1 } ch ? ch : null;
                var col = opts is { Length: > 1 } ? s.Choice!.Value : opts?[0] ?? e.Color ?? e.Choice!.Value[0];
                Append(new ManaAddedEvent(0, pi, col, e.Value));
            }
        }
    }

    /// <summary>After a leave (800.4a can take away a source the payer controlled but the leaver owned): a pending
    /// ManaSourcesRequest whose options changed, or a payment step whose staged sources are no longer usable, is asked again
    /// from live state. If no choice of sources pays any more, the cast or activation is reversed (734.1), as when its last
    /// target leaves (RecheckTargets).</summary>
    private void RecheckPaymentAfterLeave()
    {
        if (Pending == null) return;
        int p = Pending.PlayerIndex;
        if (_cast is { } c && Pending is ManaSourcesRequest or ManaPaymentRequest)
        {
            bool stale = Pending is ManaSourcesRequest ms ? !SourceOptions(PaymentSources(p, null)).SequenceEqual(ms.Options)
                : !StagedSourcesLive(p, c.ManaSources, null);
            if (!stale) return;
            var def = Cards.Get(c.DefinitionId);
            var cost = c.LockedCost ?? TotalCastCost(def, c.Targets, p, c.HandCardId);
            if (!AffordableWithSources(p, cost, null)) { _cast = null; Pending = null; return; }
            _cast = c with { ManaSources = null };
            RequestManaPayment(p, c.HandCardId, def, c.Targets);
        }
        else if (_activation is { } a && Pending is ManaSourcesRequest or AbilityManaPaymentRequest
                 && TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out _, out var ab))
        {
            var ex = PaymentExclude(a.SourceObjectId, ab);
            bool stale = Pending is ManaSourcesRequest ms ? !SourceOptions(PaymentSources(p, ex)).SequenceEqual(ms.Options)
                : !StagedSourcesLive(p, a.ManaSources, ex);
            if (!stale) return;
            var cost = a.LockedCost ?? TotalAbilityCost(a.SourceObjectId, ab, a.Targets, p);
            if (!AffordableWithSources(p, cost, ex)) { _activation = null; Pending = null; return; }
            _activation = a with { ManaSources = null, ManaChosen = false, GenericFrom = null };
            ContinueActivationChoices();
        }
    }

    private SubmitResult SubmitManaSources(ManaSourcesRequest req, ManaSourcesResponse resp)
    {
        if (req.HandCardId is int hand)
        {
            if (_cast == null || _cast.HandCardId != hand) return SubmitResult.Fail("No matching cast in progress (stale mana-source request).");
            if (CheckSourcesAnswer(req, resp, null) is string why) return SubmitResult.Fail(why);
            _cast = _cast with { ManaSources = ChosenOptions(req, resp) };
            return RequestManaPayment(req.PlayerIndex, hand, Cards.Get(_cast.DefinitionId), _cast.Targets);
        }
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale mana-source request).");
        if (!TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out _, out var ab))
            return SubmitResult.Fail("The activation's source is gone.");
        if (CheckSourcesAnswer(req, resp, PaymentExclude(a.SourceObjectId, ab)) is string why2) return SubmitResult.Fail(why2);
        _activation = a with { ManaSources = ChosenOptions(req, resp) };
        return ContinueActivationChoices();
    }
}
