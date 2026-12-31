using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// 0.3.34 (ruling 84d2701, walkthrough docs/walkthroughs/2026-12-10-mana-during-payment.md, D68): mana abilities while paying.
// 601.2c targets come first; 601.2f locks the total; 601.2g the payer may activate mana abilities (605.3a); 601.2h pays.
// An activation's targets are those the pool plus the payer's {T}-only and sacrifice-self mana sources can pay for (declared approximation, D68:
// every legal target once cancel exists, D75). When the pool can't pay the locked total, a ManaSourcesRequest asks which
// sources to use; the choice is staged with the cast or activation and committed first in its commit, with the same events
// the sources' own priority actions append. Nothing here appends an event outside CommitSources and its tail.
// 0.3.40 (ruling d4d8d32-treasure-cancel, walkthrough docs/walkthroughs/2026-12-12-treasure-refuse-cancel.md, D75): a source
// may sacrifice itself (Treasure); its sacrifice is routed and pausable, so the rest of the commit rides tails (data only).
namespace MtgEngine;

/// <summary>0.3.40 (D75): after a staged source's sacrifice, add its mana (computed when its costs were paid), commit Rest, run Then.</summary>
internal sealed record StagedSourcesTail(int Player, ImmutableArray<(ManaColor Color, int Amount, ManaPile? Tag)> Adds,
    ImmutableArray<ManaSourceOption> Rest, ReplacementTail Then, ActivatedDef Ability, int Source) : ReplacementTail; // Ability: its dice are rolled once the mana is added (605.3b)
/// <summary>0.3.40 (D75): a cast's payment after its staged sources (601.2h), then the move to the stack with its CastTail. The
/// allocation answer is stored; the pool is read live (it equals the projected pool the answer was checked against).</summary>
internal sealed record CastPayTail(int Player, int HandCardId, string DefinitionId, ImmutableArray<Target> Targets, ManaCost Cost,
    Dictionary<ManaColor, int>? GenericFrom, ImmutableArray<string>? HybridAs, ImmutableArray<PileUse>? FromPiles,
    bool LifePaid = false) : PayTail(Player) // 0.3.42 (D77): the Phyrexian life part was paid (re-entry pays the mana)
{
    /// <summary>0.3.48 (D83; 601.2h): the spell's discard cost still to pay, paid before the life and the mana (any order is legal).</summary>
    public ImmutableArray<int> DiscardIds { get; init; } = ImmutableArray<int>.Empty;
    public CastChoices? Choices { get; init; } // 601.2b (D95)
    /// <summary>702.51a (D97): the permanents tapped to pay, each with what it pays; Cost is what they leave. Emptied once they are tapped.</summary>
    public ImmutableArray<ConvokeOption> Convoke { get; init; } = ImmutableArray<ConvokeOption>.Empty;
    /// <summary>D97: the last look before anything is paid (CastStillPayable) was done; a re-entry after a discard or the life doesn't repeat it.</summary>
    public bool Checked { get; init; }
    public int? TapForCost { get; init; } // D101 (702.34a): tapped with the convoke creatures, once
    public PendingEffectChoice? For { get; init; } // D100: the resolving effect the cast belongs to (PendingCast.For)
}
/// <summary>0.3.40 (D75): an activation's payment after its staged sources: mana, tap/untap, counters, then the routed costs and Tail.</summary>
internal sealed record ActivationPayTail(int Player, int SourceId, int StackId, AbilityCosts Costs, ManaCost Cost,
    Dictionary<ManaColor, int>? GenericFrom, ImmutableArray<string> HybridAs, ImmutableArray<int>? DiscardIds, ReplacementTail Tail) : PayTail(Player)
{
    /// <summary>0.3.49 (D84): the permanents chosen for a "sacrifice a [selector]" cost.</summary>
    public ImmutableArray<int> SacrificeIds { get; init; } = ImmutableArray<int>.Empty;
    /// <summary>D98 (734.1): the announcement this pays for (its Seq) and what it counted as, so that it can be taken back.</summary>
    public int Announced { get; init; }
    public int AbilityIndex { get; init; }
    public bool OncePerTurn { get; init; }
    public bool Equip { get; init; }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (each shown failing in the report). Never set by engine code.</summary>
    [Flags] internal enum MpAblation { None = 0, PoolOnlyTargets = 1, NoSourcesStep = 2, PoolOnlyUntargeted = 4 }
    internal static MpAblation TestMpAblation { get; set; }

    /// <summary>0.3.40 (D75, ruling d4d8d32-treasure-cancel item 5 guard; walkthrough §4-§5): for FuzzTests.ValidateState. A pending
    /// payment step's pool is the live pool plus the staged sources and pays its cost; Cancelable is set exactly on the requests of
    /// a staged cast or activation. Null when both hold, else what is wrong. Tests that set MpAblation.NoSourcesStep reach the
    /// pre-0.3.34 unpayable payment step by design and skip the payment half.</summary>
    internal string? PaymentGuardForTest()
    {
        var req = Pending;
        if (req == null) return null;
        bool staged = _cast != null || _activation != null;
        bool cancelable = (staged && req is TargetSelectionRequest or ManaSourcesRequest or ManaPaymentRequest
            or ChooseModesRequest or GiftRequest or ChooseXRequest or AlternativeCostRequest or AbilityCostChoiceRequest or AbilityManaPaymentRequest or AbilityTargetsRequest { TriggerId: null })
            || req is AttackCostRequest; // 0.3.42 (D77): always cancelable (back to the declaration)
        if (req.Cancelable != cancelable)
            return $"{req.GetType().Name} #{req.RequestId}: Cancelable is {req.Cancelable}, but a cast or activation is {(staged ? "" : "not ")}staged";
        if ((TestMpAblation & MpAblation.NoSourcesStep) != 0) return null;
        ManaPool live = State.Players[req.PlayerIndex].Mana, projected, shown;
        bool pays;
        switch (req)
        {
            case ManaPaymentRequest mp:
                if (_cast == null) return $"ManaPaymentRequest #{mp.RequestId} with no staged cast";
                projected = Projected(live, _cast.ManaSources, mp.PlayerIndex);
                shown = mp.Available;
                if (ConvokeGuard(_cast, mp.Cost) is string cw) return $"ManaPaymentRequest #{mp.RequestId}: {cw}";
                pays = projected.CanPay(mp.Cost, SpendLegal(mp.PlayerIndex, Cards.Get(mp.DefinitionId)), State.Players[mp.PlayerIndex].Life);
                break;
            case AbilityManaPaymentRequest { SourceStackId: not null } rmp: // E8b: a payment during resolution
                if (_effectChoice is not { } rp || !IsPayment(rp.Effect)) return $"AbilityManaPaymentRequest #{rmp.RequestId} with no staged payment";
                projected = Projected(live, rp.Sources, rmp.PlayerIndex);
                shown = rmp.Available;
                pays = projected.CanPay(rmp.Cost);
                break;
            case AbilityManaPaymentRequest amp:
                if (_activation == null) return $"AbilityManaPaymentRequest #{amp.RequestId} with no staged activation";
                projected = Projected(live, _activation.ManaSources, amp.PlayerIndex);
                shown = amp.Available;
                pays = projected.CanPay(amp.Cost, SpendLegal(amp.PlayerIndex, null, _activation.SourceObjectId));
                break;
            default: return null;
        }
        if (!SamePool(projected, shown))
            return $"{req.GetType().Name} #{req.RequestId}: shows pool {PoolSymbols(shown)}, but the live pool plus the staged sources is {PoolSymbols(projected)}";
        return pays ? null : $"{req.GetType().Name} #{req.RequestId}: nothing can pay {(req is ManaPaymentRequest m2 ? m2.Cost : ((AbilityManaPaymentRequest)req).Cost)} from {PoolSymbols(projected)} (item 5: refused at the start)";
    }

    private static bool SamePool(ManaPool a, ManaPool b)
        => a.White == b.White && a.Blue == b.Blue && a.Black == b.Black && a.Red == b.Red && a.Green == b.Green && a.Colorless == b.Colorless
           && (a.Tagged.IsDefaultOrEmpty ? ImmutableArray<ManaPile>.Empty : a.Tagged).SequenceEqual(b.Tagged.IsDefaultOrEmpty ? ImmutableArray<ManaPile>.Empty : b.Tagged);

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
            for (int mi = 0; mi < mana.Count; mi++) res.Add(new AvailableAction(PriorityActionType.ActivateManaAbility, bid, def.Id, mi) { IsManaAbility = true });
        }
        foreach (var id in State.Battlefield.Concat(State.Players[pi].Hand))
        {
            if (!State.Objects.TryGetValue(id, out var o) || !AbilityDefOf(o, out var def) || def.Activated == null) continue;
            foreach (var ab in def.Activated)
                if (ab.IsManaAbility && ab.TargetsRequired == 0 && WhyCannotActivate(pi, id, ab.Index) == null)
                    res.Add(new AvailableAction(PriorityActionType.ActivateAbility, id, def.Id, ab.Index) { Sentence = Describe.ActivatedSentence(def, ab, Cards), IsManaAbility = ab.IsManaAbility, TargetsRequired = ab.TargetsRequired });
        }
        return res;
    }

    /// <summary>The object an activation can't use for mana while paying: its own source when the ability taps, untaps or
    /// sacrifices it (the cost needs it untapped / present, 601.2h).</summary>
    private static int? PaymentExclude(int sourceId, ActivatedDef ab) => ab.Costs.Tap || ab.Costs.Untap || ab.Costs.SacrificeSelf || ab.Costs.ExileSelf ? sourceId : null;

    /// <summary>The {T}-only and (0.3.40, D75) sacrifice-self sources (PLAYER_API.md §4's set and order) usable while paying.</summary>
    private List<PlanSource> PaymentSources(int pi, int? exclude, CardDefinition? spell, int? activated) => Usable(PlanSources(pi, ManaSourceOffers(pi), exclude), pi, spell, activated);

    /// <summary>Every way of using each source, flattened in source order, then variant order.</summary>
    private static ImmutableArray<ManaSourceOption> SourceOptions(List<PlanSource> sources)
        => sources.SelectMany(s => s.Variants.Select(v => new ManaSourceOption(s.ObjectId, v.Type, v.AbilityIndex, v.Choice, v.Produced) { Sacrifices = v.Sacrifices }))
            .ToImmutableArray();

    /// <summary>Whether the pool plus some choice of the payer's sources pays <paramref name="cost"/>.</summary>
    private bool AffordableWithSources(int pi, ManaCost cost, int? exclude)
    {
        var pool = State.Players[pi].Mana;
        return pool.CanPay(cost) || Feasible(pool, cost, PaymentSources(pi, exclude, null, null));
    }

    /// <summary>0.3.40 (D75, ruling d4d8d32-treasure-cancel item 5): whether a spell's total is payable by its caster's pool (the
    /// mana its spend restrictions allow, D72) plus some choice of the sources the engine plans (PLAYER_API.md §4), as the priority
    /// offer prices it (`Affordable`).</summary>
    private bool CastAffordable(int pi, CardDefinition def, ManaCost cost, out ManaPool pool, out List<PlanSource> sources, int? exclude = null)
    {
        var live = State.Players[pi].Mana;
        pool = live.HasTagged ? live.Flatten(SpendLegal(pi, def)) : live;
        sources = WithConvoke(pi, def, PaymentSources(pi, exclude ?? TapReserved, def, null)); // D97 (702.51a)
        int life = State.Players[pi].Life; // 0.3.42 (D77): a spell's Phyrexian symbols may be paid with life
        return live.CanPay(cost, SpendLegal(pi, def), life) || Feasible(pool, cost, sources, life);
    }

    /// <summary>0.3.40 (D75; ruling 0848ff3, plain words): the one refusal message for a cast, an Adventure or an activation that
    /// nothing the engine can use pays for: one sentence of fact, then the hint to make other mana first (restricted or listed
    /// mana, D72, and other mana abilities are made by the player, R-7).</summary>
    private static string CantPayMessage(string what, ManaCost cost, ManaPool pool, List<PlanSource> sources)
    {
        int helpers = sources.Count(s => s.Taps != null);
        sources = sources.Where(s => !s.Variants.IsEmpty).ToList();
        int most = Numbers.Sum(sources, s => s.Variants.Max(v => v.Produced.Total));
        string poolPart = pool.Total == 0 ? "your pool is empty" : $"your pool has {PoolSymbols(pool)}";
        string src = sources.Count == 1 ? "the 1 mana source the engine can use" : $"the {sources.Count} mana sources the engine can use";
        string srcPart = sources.Count == 0 ? "you have no untapped mana source the engine can use"
            : pool.ExactTotal + most >= cost.ExactTotal ? $"{src} can't make the colours it needs"
            : $"{src} {(sources.Count == 1 ? "makes" : "make")} at most {most} more mana";
        if (helpers > 0) srcPart += $"; tapping your untapped permanents ({helpers} can help pay) isn't enough either";
        return $"Can't {what}: it costs {cost}, {poolPart}, and {srcPart}. If you have another way to make mana, make it first.";
    }

    /// <summary>Chosen targets in plain words for a refusal message ("Ward Mage", "player 2", "spell #3").</summary>
    private string TargetsText(ImmutableArray<Target> targets) => string.Join(" and ", targets.Select(t => t.Type switch
    {
        TargetType.Player => $"player {State.Players[t.Id].Name}",
        TargetType.Permanent when State.Objects.TryGetValue(t.Id, out var o) && Cards.TryGet(o.DefinitionId, out var d) && d != null => d.Name,
        TargetType.StackItem => $"spell #{t.Id}",
        _ => $"object {t.Id}",
    }));

    private const int MostSymbolsShown = 100;

    /// <summary>A pool as mana symbols ("{W}{W}{G}"), restricted mana included in its colour.</summary>
    private static string PoolSymbols(ManaPool p)
    {
        var sb = new System.Text.StringBuilder();
        void Add(string sym, int n)
        {
            if (n > MostSymbolsShown) { sb.Append(n).Append(" × {").Append(sym).Append('}'); return; } // D120: a billion symbols are no message
            for (int i = 0; i < n; i++) sb.Append('{').Append(sym).Append('}');
        }
        int T(ManaColor c) => p.Tagged.IsDefaultOrEmpty ? 0 : Numbers.Sum(p.Tagged.Where(x => x.Color == c), x => x.Count);
        Add("W", Numbers.Add(p.White, T(ManaColor.White))); Add("U", Numbers.Add(p.Blue, T(ManaColor.Blue))); Add("B", Numbers.Add(p.Black, T(ManaColor.Black)));
        Add("R", Numbers.Add(p.Red, T(ManaColor.Red))); Add("G", Numbers.Add(p.Green, T(ManaColor.Green))); Add("C", Numbers.Add(p.Colorless, T(ManaColor.Colorless)));
        return sb.ToString();
    }

    /// <summary>The 601.2g request for a total the pool can't pay, or null when no choice of sources pays it (then the payment
    /// step is asked as before and rejects the shortfall).</summary>
    private ManaSourcesRequest? SourcesRequest(int pi, ManaCost cost, int? exclude, int? handCardId, int? sourceObjectId, int? abilityIndex, CardDefinition? spell = null)
    {
        if ((TestMpAblation & MpAblation.NoSourcesStep) != 0) return null;
        var live = State.Players[pi].Mana;
        var legal = PayingPiles(pi, spell, abilityIndex != null ? sourceObjectId : null);
        var pool = live.HasTagged ? live.Flatten(legal) : live; // 106.6: with the restricted mana this spell may use, as CastAffordable counts it
        var sources = WithConvoke(pi, spell, PaymentSources(pi, exclude, spell, abilityIndex != null ? sourceObjectId : null));
        var taps = ConvokeOptions(pi, spell, cost);
        int life = handCardId != null ? State.Players[pi].Life : 0; // 0.3.42 (D77): only a spell's Phyrexian symbols take life
        // 702.51a: asked also when the pool pays already (then nothing is suggested), since tapping creatures instead is a real choice
        if ((!taps.IsEmpty && pool.CanPay(cost, p => !p.Restricted) ? new PaymentPlan(ImmutableArray<ManaStep>.Empty, ImmutableArray<ConvokeOption>.Empty) : PlannedPreferringMana(pool, cost, sources, life)) is not { } whole) return null;
        var plan = whole.Mana;
        // 0.3.42, 0.3.67: the pool pays and no source would save life: straight to the payment step (only then: an empty plan for a
        // pool that can't pay is still a sources request with no suggestion, as before 0.3.42)
        if (taps.IsEmpty && plan.IsEmpty && pool.CanPay(cost, p => !p.Restricted, life)) return null;
        var opts = SourceOptions(sources);
        var sug = ImmutableArray.CreateBuilder<int>(plan.Length);
        foreach (var st in plan)
            for (int i = 0; i < opts.Length; i++)
                if (opts[i].ObjectId == st.ObjectId && opts[i].Type == st.Type && opts[i].AbilityIndex == st.AbilityIndex && opts[i].Choice == st.Choice)
                { sug.Add(i); break; }
        return new ManaSourcesRequest(NextReq(), pi, cost, live, opts, sug.ToImmutable(), handCardId, sourceObjectId, abilityIndex)
        { Cancelable = true, Convoke = taps.IsEmpty ? null : taps, SuggestedConvoke = taps.IsEmpty ? null : whole.Taps.Select(t => taps.IndexOf(t)).ToImmutableArray() };
    }

    /// <summary>Null when the answer can be staged; otherwise the rejection (I15). The options are recomputed from live state,
    /// which is frozen between requests (only a leave changes it, and the leave re-asks).</summary>
    private string? CheckSourcesAnswer(ManaSourcesRequest req, ManaSourcesResponse resp, int? exclude, CardDefinition? spell, out ManaCost left)
    {
        left = req.Cost;
        var live = SourceOptions(PaymentSources(req.PlayerIndex, exclude, spell, req is { AbilityIndex: not null, SourceStackId: null } ? req.SourceObjectId : null));
        if (!live.SequenceEqual(req.Options)) return "The mana sources on offer changed; answer the current request.";
        var seen = new HashSet<int>();
        var pool = State.Players[req.PlayerIndex].Mana;
        foreach (var i in resp.Chosen.IsDefault ? ImmutableArray<int>.Empty : resp.Chosen)
        {
            if (i < 0 || i >= req.Options.Length) return $"Mana source option {i} is not offered.";
            if (!seen.Add(req.Options[i].ObjectId)) return $"Object {req.Options[i].ObjectId} can be used for mana only once ({{T}}).";
            pool = WithSource(pool, req.PlayerIndex, req.Options[i]);
        }
        var legal = PayingPiles(req.PlayerIndex, spell, req is { AbilityIndex: not null, SourceStackId: null } ? req.SourceObjectId : null);
        int life = req.HandCardId != null ? State.Players[req.PlayerIndex].Life : 0;
        if (resp.Convoke is { IsDefaultOrEmpty: false } picks) return CheckConvokeAnswer(req, picks, spell, seen, c => pool.CanPay(c, legal, life), ref left);
        if (!pool.CanPay(req.Cost, legal, life))
            return $"With these sources the pool would be {FormatPool(pool)}, which can't pay {req.Cost} (601.2h: no partial payment).";
        return null;
    }

    private static ImmutableArray<ManaSourceOption> ChosenOptions(ManaSourcesRequest req, ManaSourcesResponse resp)
        => (resp.Chosen.IsDefault ? ImmutableArray<int>.Empty : resp.Chosen).Select(i => req.Options[i]).ToImmutableArray();

    /// <summary>The pool once the staged sources are used (for the allocation step that follows).</summary>
    private ManaPool Projected(ManaPool pool, ImmutableArray<ManaSourceOption>? chosen, int pi)
        => chosen is { } cs ? cs.Aggregate(pool, (p, o) => WithSource(p, pi, o)) : pool;

    /// <summary>The pool with one source's mana added exactly as CommitSources will add it: its tags too (106.6, 500.5).</summary>
    private ManaPool WithSource(ManaPool pool, int pi, ManaSourceOption s)
    {
        if (s.Type == PriorityActionType.ActivateManaAbility || !TryAbility(s.ObjectId, s.AbilityIndex, out _, out var def, out var ab)) return Plus(pool, s.Produced);
        foreach (var (col, n, tag) in SourceAdds(pi, s, def, ab)) pool = tag == null ? pool.Add(col, n) : pool.AddTagged(tag with { Color = col, Count = n });
        return pool;
    }

    /// <summary>Which tagged mana may pay (601.2h): for a spell or an activated ability its spend restrictions decide (D72, D102); for anything else no restricted mana.</summary>
    private Func<ManaPile, bool> PayingPiles(int pi, CardDefinition? spell, int? activated = null) => spell == null && activated == null ? p => !p.Restricted : SpendLegal(pi, spell, activated);

    /// <summary>Whether every staged source can still be used as staged (a leave can take one away).</summary>
    private bool StagedSourcesLive(int pi, ImmutableArray<ManaSourceOption>? chosen, int? exclude, CardDefinition? spell, int? activated)
    {
        if (chosen is not { } cs || cs.IsEmpty) return true;
        var live = SourceOptions(PaymentSources(pi, exclude, spell, activated));
        return cs.All(live.Contains);
    }

    /// <summary>601.2g / 605.3b: the staged sources' facts, in option order, as each source's own priority action appends them:
    /// a plain mana ability taps and adds its one mana (ActivateMana); an activated mana ability is logged, taps, then adds
    /// its mana effect by effect (CommitActivation's mana path), its colour choice already made in the option. 0.3.40 (D75): a
    /// source that is sacrificed is logged, taps if {T} is part of its cost, then is sacrificed through the routed, pausable move
    /// (701.21a, I6); its mana is added by the move's tail (StagedSourcesTail), which then commits the rest of the sources and
    /// finally runs <paramref name="then"/> (the payment and the cast or activation). Returns false when a 616.1 choice paused it
    /// (the chain rides the staged move's tail; resume continues it). {T}-only sources append exactly the 0.3.39 facts.</summary>
    private bool CommitSources(int pi, ImmutableArray<ManaSourceOption> sources, ReplacementTail then)
    {
        for (int i = 0; i < sources.Length; i++)
        {
            var s = sources[i];
            var o = State.Objects[s.ObjectId];
            if (s.Type == PriorityActionType.ActivateManaAbility)
            {
                var abs = ManaAbilitiesOf(o);
                Append(new ObjectTappedEvent(0, s.ObjectId, true));
                Append(new ManaAddedEvent(0, pi, abs[s.AbilityIndex].Color, 1));
                continue;
            }
            if (!TryAbility(s.ObjectId, s.AbilityIndex, out _, out var def, out var ab))
                throw new InvalidOperationException($"staged mana source {s.ObjectId}#{s.AbilityIndex} vanished (checked when staged)");
            Append(new ManaAbilityActivatedEvent(0, pi, s.ObjectId, ab.Index, ab.OncePerTurn));
            if (ab.Costs.Tap) Append(new ObjectTappedEvent(0, s.ObjectId, true));
            var adds = SourceAdds(pi, s, def, ab);
            then = Noting(then, s, adds);
            if (!ab.Costs.SacrificeSelf)
            {
                foreach (var (col, n, tag) in adds) Append(new ManaAddedEvent(0, pi, col, n, tag));
                RollWithMana(pi, ab, s.ObjectId);
                continue;
            }
            // 605.3b: the mana ability's costs are paid (the sacrifice is routed, I6), then it resolves and adds its mana.
            MoveZone(s.ObjectId, Zone.Graveyard, null, "sacrificed (cost)",
                tail: new StagedSourcesTail(pi, adds, sources.RemoveRange(0, i + 1), then, ab, s.ObjectId));
            return !Paused(); // the tail ran the rest of the chain (or rides the staged move)
        }
        return RunTail(then, null);
    }

    /// <summary>The mana one staged source adds, effect by effect: the option's colour choice where the effect offers more than one
    /// colour (read before the source's costs are paid; 605.3b, the choice was made when the source was staged).</summary>
    private ImmutableArray<(ManaColor Color, int Amount, ManaPile? Tag)> SourceAdds(int pi, ManaSourceOption s, CardDefinition def, ActivatedDef ab)
    {
        var b = ImmutableArray.CreateBuilder<(ManaColor, int, ManaPile?)>();
        foreach (var e0 in ab.Effects)
        {
            var e = WithCount(e0, pi, s.ObjectId); // E10
            if (e.Effect != CardEffect.AddMana || e0.Amount != null && e.Value <= 0) continue;
            ImmutableArray<ManaColor>? opts = e.FromCommanderIdentity ? EffectHooks.CommanderIdentity(pi, State, Cards)
                : e.CouldProduce is string cps ? CouldProduceColors(cps, pi, s.ObjectId) // 0.3.38 (106.7)
                : e.Choice is { Length: > 1 } ch ? ch : null;
            if (opts is { Length: 0 }) continue; // D98 (106.7): what it could produce is gone since it was chosen: no mana
            var col = opts is { Length: > 1 } ? s.Choice!.Value : opts?[0] ?? e.Color ?? e.Choice!.Value[0];
            b.Add((col, e.Value, (TestConvokeAblation & ConvokeAblation.TagLost) != 0 ? null : PileFor(e, def.Id, ab.Index, s.ObjectId))); // tagged as its own activation tags it (106.6)
        }
        return b.ToImmutable();
    }

    /// <summary>0.3.40 (D75): a sacrificed staged source's sacrifice committed (or was replaced): its mana is added, the rest of
    /// the staged sources are committed, then Then runs.</summary>
    private bool RunStagedSourcesTail(StagedSourcesTail t)
    {
        // 800.4a: the payer left while the sacrifice waited on a choice: no mana, no further source.
        if (t.Then is PayTail && !State.Players[t.Player].IsAlive) return RunTail(t.Then, null);
        foreach (var (col, n, tag) in t.Adds) Append(new ManaAddedEvent(0, t.Player, col, n, tag));
        RollWithMana(t.Player, t.Ability, t.Source); // 605.3b
        var rest = t.Then is PayTail ? t.Rest.Where(s => State.Objects.ContainsKey(s.ObjectId)).ToImmutableArray() : t.Rest; // a source that left with its owner
        return CommitSources(t.Player, rest, t.Then);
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
            var def = Cards.Get(c.DefinitionId);
            var cost = c.LockedCost ?? TotalCastCost(def, c.Targets, p, c.HandCardId);
            var taps = ConvokeOptions(p, def, cost);
            bool stale = Pending is ManaSourcesRequest ms ? !SourceOptions(PaymentSources(p, TapReserved, def, null)).SequenceEqual(ms.Options) || !taps.SequenceEqual(ms.Convoke ?? ImmutableArray<ConvokeOption>.Empty)
                : !StagedSourcesLive(p, c.ManaSources, TapReserved, def, null) || !c.Convoke.All(taps.Contains);
            if (c.TapForCost is int tapped && WayPermanents(p, def, c.Alternative)?.Contains(tapped) != true) { _cast = null; Pending = null; return; } // 734.1: the creature to tap left with its owner
            if (!stale) return;
            if (!CastAffordable(p, def, cost, out _, out _)) { _cast = null; Pending = null; return; }
            _cast = c with { ManaSources = null, Convoke = ImmutableArray<ConvokeOption>.Empty, CostLeft = null };
            RequestManaPayment(p, c.HandCardId, def, c.Targets);
        }
        else if (_activation is { } a && Pending is ManaSourcesRequest or AbilityManaPaymentRequest
                 && TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out _, out var ab))
        {
            ab = AsChosen(a, ab); // E9a
            var ex = PaymentExclude(a.SourceObjectId, ab);
            bool stale = Pending is ManaSourcesRequest ms ? !SourceOptions(PaymentSources(p, ex, null, a.SourceObjectId)).SequenceEqual(ms.Options)
                : !StagedSourcesLive(p, a.ManaSources, ex, null, a.SourceObjectId);
            if (!stale) return;
            var cost = a.LockedCost ?? TotalAbilityCost(a.SourceObjectId, ab, a.Targets, p, a.X ?? 0);
            if (!Feasible(PoolForAbility(p, a.SourceObjectId), cost, PaymentSources(p, ex, null, a.SourceObjectId))) { _activation = null; Pending = null; return; }
            _activation = a with { ManaSources = null, ManaChosen = false, GenericFrom = null };
            ContinueActivationChoices();
        }
    }

    private SubmitResult SubmitManaSources(ManaSourcesRequest req, ManaSourcesResponse resp)
    {
        if (req.HandCardId is int hand)
        {
            if (_cast == null || _cast.HandCardId != hand) return SubmitResult.Fail("No matching cast in progress (stale mana-source request).");
            if (CheckSourcesAnswer(req, resp, TapReserved, Cards.Get(_cast.DefinitionId), out var left) is string why) return SubmitResult.Fail(why);
            _cast = _cast with { ManaSources = ChosenOptions(req, resp), Convoke = PickedTaps(req, resp), CostLeft = resp.Convoke is { IsDefaultOrEmpty: false } ? left : null };
            return RequestManaPayment(req.PlayerIndex, hand, Cards.Get(_cast.DefinitionId), _cast.Targets);
        }
        if (req.SourceStackId != null) return SubmitResolutionSources(req, resp); // E8b
        var a = _activation;
        if (a == null || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex)
            return SubmitResult.Fail("No matching activation in progress (stale mana-source request).");
        if (!TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out _, out var ab))
            return SubmitResult.Fail("The activation's source is gone.");
        ab = AsChosen(a, ab); // E9a
        if (CheckSourcesAnswer(req, resp, PaymentExclude(a.SourceObjectId, ab), null, out _) is string why2) return SubmitResult.Fail(why2);
        _activation = a with { ManaSources = ChosenOptions(req, resp) };
        return ContinueActivationChoices();
    }
}
