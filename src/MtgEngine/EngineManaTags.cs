using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// 0.3.38 (card batch 3, walkthrough 2026-12-12 §3.1, ruling 41a321a Q5, DECISIONS D72): tagged mana. An addMana effect with a
// spending restriction (SpendOnlyCast, 106.6) or a rider (RiderSpentOn + RiderKeyword) puts its mana in a tagged pile (ManaPile),
// naming the ability that made it; this file reads those piles' rules from card data. A restricted pile pays only for a cast spell
// its selector matches (601.2h); a rider pile pays for anything and, spent on a spell its selector matches, gives the permanent
// that spell becomes the keyword until end of turn (400.7a). Default order when a payment names no piles (Q5): restricted piles
// legal for this spell, rider piles whose selector matches it, plain mana, then any other rider piles.

namespace MtgEngine;

/// <summary>106.6a (D97): one spent mana whose rider triggers: the ability that made it and the permanent it came from.</summary>
internal sealed record SpentRider(string SourceDefinitionId, int AbilityIndex, int SourceId);

public sealed partial class GameEngine
{
    /// <summary>The tagged addMana effect of ability <paramref name="idx"/> of definition <paramref name="defId"/> (null: none).</summary>
    private AbilityEffect? ManaTagEffect(string defId, int idx)
    {
        if (!Cards.TryGet(defId, out var d) || d?.Activated is not { } acts || idx < 0 || idx >= acts.Count) return null;
        return acts[idx].Effects.FirstOrDefault(e => e.Effect == CardEffect.AddMana && (e.SpendOnlyCast != null || e.SpendOnlyActivate != null || e.RiderSpentOn != null));
    }

    /// <summary>The pile an addMana effect's mana goes to (null: plain mana).</summary>
    private static ManaPile? PileFor(AbilityEffect e, string defId, int abilityIndex, int sourceId)
        => e.SpendOnlyCast != null || e.SpendOnlyActivate != null || e.RiderSpentOn != null
            ? new ManaPile(ManaColor.Colorless, 0, defId, abilityIndex, Restricted: e.SpendOnlyCast != null || e.SpendOnlyActivate != null, Kept: e.KeepMana, SourceId: e.RiderEffect != null ? sourceId : null, // 603.7e: a rider that triggers needs its source
                Only: abilityIndex < 0 && (e.SpendOnlyCast != null || e.SpendOnlyActivate != null) ? new ManaOnly(e.SpendOnlyCast, e.SpendOnlyActivate) : null)
            : e.KeepMana ? new ManaPile(ManaColor.Colorless, 0, defId, abilityIndex, Kept: true) : null; // E10 (500.5): spent like plain mana, after it

    /// <summary>Whether a cast of <paramref name="spell"/> by <paramref name="caster"/> matches a selector (JSON) read at position
    /// spellSpent: the spell as it will be on the stack (Costs.SpellView, I21), "you" = the caster.</summary>
    private bool SpellMatches(string selectorJson, CardDefinition spell, int caster)
        => EffectHooks.ParseSelectorCached(selectorJson) is var sel && (!sel.SharesTypeWithCommander || SharesTypeWithCommander(spell, caster)) && Selectors.Matches(sel, new Candidate(CandidateKind.Spell, -1, Costs.SpellView(spell, caster)),
            new SelectorContext(-1, caster));

    /// <summary>Whether the permanent <paramref name="sourceId"/>, whose ability is activated, matches (106.6): on the battlefield only, as it is now (Crucible of the Spirit
    /// Dragon, Wizards 2014-11-24; I21).</summary>
    private bool SourceMatches(string selectorJson, int sourceId, int player)
        => State.Objects.TryGetValue(sourceId, out var o) && o.Zone == Zone.Battlefield
            && Selectors.Matches(EffectHooks.ParseSelectorCached(selectorJson), Amounts.FullCandidate(o, State, Cards), new SelectorContext(-1, player));

    /// <summary>The mana that may pay for this permanent's (or card's) ability, as plain mana: what every check of an activation's cost counts.</summary>
    private ManaPool PoolForAbility(int player, int sourceId) => State.Players[player].Mana is { HasTagged: true } m ? m.Flatten(SpendLegal(player, null, sourceId)) : State.Players[player].Mana;

    /// <summary>Each tagged pile's place in a payment for <paramref name="spell"/> (null: the cost of <paramref name="activated"/>'s ability, or a payment as something
    /// resolves, which no restricted mana pays): -1 may not pay,
    /// 0 a restricted pile legal for it, 1 a rider pile whose selector matches it, 2 any other rider pile (after plain mana).</summary>
    private Func<ManaPile, int> SpendRank(int caster, CardDefinition? spell, int? activated = null)
    {
        return p =>
        {
            var e = ManaTagEffect(p.SourceDefinitionId, p.AbilityIndex);
            if (p.Restricted)
            {
                if ((TestManaTagAblation & ManaTagAblation.IgnoreRestriction) != 0) return 2;
                var only = p.Only ?? new ManaOnly(e?.SpendOnlyCast, e?.SpendOnlyActivate);
                return spell != null ? only.Cast is string so && SpellMatches(so, spell, caster) ? 0 : -1
                    : activated is int src && only.Activate is string sa && SourceMatches(sa, src, caster) ? 0 : -1;
            }
            if ((TestManaTagAblation & ManaTagAblation.RiderLast) == 0 && spell != null && e?.RiderSpentOn is string rs && SpellMatches(rs, spell, caster)) return 1;
            return 2;
        };
    }

    private Func<ManaPile, bool> SpendLegal(int caster, CardDefinition? spell, int? activated = null)
    {
        var r = SpendRank(caster, spell, activated);
        return p => r(p) >= 0;
    }

    /// <summary>The keywords riders give the permanent <paramref name="spell"/> becomes: each rider pile the payment spent whose
    /// selector matches the spell, once per keyword.</summary>
    private ImmutableArray<string> RidersFor(ManaPool before, ManaPaid paid, CardDefinition spell, int caster)
    {
        if (paid.Spent.IsDefaultOrEmpty || before.Tagged.IsDefaultOrEmpty) return default;
        var b = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var u in paid.Spent)
        {
            var p = before.Tagged[u.Pile];
            if (p.Restricted || ManaTagEffect(p.SourceDefinitionId, p.AbilityIndex) is not { RiderSpentOn: string rs, RiderKeyword: string kw }) continue;
            if (SpellMatches(rs, spell, caster)) b.Add(kw);
        }
        return b.Count == 0 ? default : b.ToImmutableArray();
    }

    /// <summary>106.6a, 603.7a (D97): the riders with effects among the mana this payment spent, one entry for each mana (ruling 2020-11-10), by pile.
    /// Whether the spell fits is asked once it is cast (FitsRider), not here.</summary>
    private ImmutableArray<SpentRider> SpentRidersOf(ManaPool before, ManaPaid paid)
    {
        if (paid.Spent.IsDefaultOrEmpty || before.Tagged.IsDefaultOrEmpty) return default;
        var b = ImmutableArray.CreateBuilder<SpentRider>();
        foreach (var u in paid.Spent)
        {
            var p = before.Tagged[u.Pile];
            if (p.SourceId is int src && ManaTagEffect(p.SourceDefinitionId, p.AbilityIndex) is { RiderSpentOn: not null, RiderEffect: not null })
                for (int i = 0; i < ((TestConvokeAblation & ConvokeAblation.OneRiderTrigger) != 0 ? 1 : u.Count); i++) b.Add(new SpentRider(p.SourceDefinitionId, p.AbilityIndex, src));
        }
        return b.Count == 0 ? default : b.ToImmutable();
    }

    /// <summary>603.7a, 603.7e: once the spell is cast, each mana spent on it whose rider's selector it fits triggers: controlled by the player who made and
    /// spent the mana, from the permanent that made it, also when that has left. Delayed triggers, so nothing makes them trigger twice (603.2d).</summary>
    private void QueueSpentRiders(CastTail ct, int castSeq)
    {
        if (ct.SpentRiders.IsDefaultOrEmpty || !Cards.TryGet(ct.DefinitionId, out var spell) || spell == null) return;
        foreach (var r in ct.SpentRiders)
            if (ManaTagEffect(r.SourceDefinitionId, r.AbilityIndex) is { RiderSpentOn: string on, RiderEffect: { } does } && SpellMatches(on, spell, ct.Controller))
                QueueReflexive(ct.Controller, Cards.Get(r.SourceDefinitionId), r.SourceId, does, null, castSeq, null);
    }

    /// <summary>TEST-ONLY ablations (report): restricted mana pays for anything; rider piles never go first.</summary>
    [Flags] internal enum ManaTagAblation { None = 0, IgnoreRestriction = 1, RiderLast = 2, NoRiderGrant = 4, GreatestFixedPoint = 8 }
    internal static ManaTagAblation TestManaTagAblation { get; set; }
}

public sealed partial class GameEngine
{
    /// <summary>0.3.38: add one list of mana (a combination), one event per colour in the order the list first names it.</summary>
    private void AddCombination(int player, ImmutableArray<ManaColor> combo, ManaPile? tag)
    {
        foreach (var g in combo.GroupBy(c => c)) Append(new ManaAddedEvent(0, player, g.Key, g.Count(), tag));
    }

    /// <summary>0.3.38 (v0.27, 106.7, walkthrough §3.2): the colours (WUBRG order, never colourless: "one mana of any color") that
    /// the permanents matching <paramref name="selectorJson"/> could produce, read from their mana abilities whatever their costs or
    /// whether they could be activated. Abilities that themselves read "could produce" are the least fixed point: start with
    /// nothing, add what each could produce from the current sets, repeat until nothing changes (two Exotic Orchards facing each
    /// other with nothing else make nothing).</summary>
    internal ImmutableArray<ManaColor> CouldProduceColors(string selectorJson, int controller, int sourceId)
    {
        IEnumerable<GameObject> Matching(string sel, int ctl, int src)
        {
            var s = EffectHooks.ParseSelectorCached(sel);
            var ctx = new SelectorContext(src, ctl);
            foreach (var id in State.Battlefield)
                if (State.Objects.TryGetValue(id, out var o) && Selectors.Matches(s, Amounts.PermanentCandidate(o, State, Cards), ctx)) yield return o;
        }
        // Each permanent: the colours its mana abilities name by themselves, and the permanents its own "could produce" reads.
        var nodes = new List<(int Id, int[] Refs, ManaColor[] Base)>();
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            var b = new HashSet<ManaColor>();
            var refs = new List<int>();
            foreach (var m in ManaAbilitiesOf(o)) b.Add(m.Color);
            if (AbilityDefOf(o, out var d) && d.Activated != null && !EffectHooks.AbilitiesRemoved(o, State, Cards))
            {
                int ctl = Ctl(o, StoredCtl.Conditions);
                foreach (var ab in d.Activated.Where(a => a.IsManaAbility))
                    foreach (var e in ab.Effects.Where(e => e.Effect == CardEffect.AddMana))
                    {
                        if (e.Color is ManaColor c) b.Add(c);
                        foreach (var c2 in e.Choice ?? e.Mix ?? ImmutableArray<ManaColor>.Empty) b.Add(c2);
                        foreach (var combo in e.Combinations ?? ImmutableArray<ImmutableArray<ManaColor>>.Empty) foreach (var c3 in combo) b.Add(c3);
                        if (e.FromCommanderIdentity) foreach (var c4 in EffectHooks.CommanderIdentity(ctl, State, Cards) ?? ImmutableArray<ManaColor>.Empty) b.Add(c4);
                        if (e.CouldProduce is string inner) refs.AddRange(Matching(inner, ctl, o.Id).Select(x => x.Id));
                    }
            }
            nodes.Add((id, refs.Distinct().ToArray(), b.ToArray()));
        }
        var known = CouldProduceFixedPoint(nodes, (TestManaTagAblation & ManaTagAblation.GreatestFixedPoint) != 0);
        var all = new HashSet<ManaColor>();
        foreach (var o in Matching(selectorJson, controller, sourceId)) if (known.TryGetValue(o.Id, out var ks)) all.UnionWith(ks);
        return Wubrg.Where(all.Contains).ToImmutableArray();
    }

    private static readonly ManaColor[] Wubrg = { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green };

    /// <summary>106.7's fixed point over a "could produce" graph: each node produces its own colours plus the colours (never
    /// colourless) of the nodes it reads. Least: start from the own colours and grow until nothing changes. Greatest (TEST-ONLY
    /// ablation): start every reading node at all five colours and shrink; two nodes that only read each other then keep colours
    /// nobody defines.</summary>
    internal static Dictionary<TKey, HashSet<ManaColor>> CouldProduceFixedPoint<TKey>(IEnumerable<(TKey Id, TKey[] Refs, ManaColor[] Base)> graph, bool greatest)
        where TKey : notnull
    {
        var nodes = graph.ToList();
        var cur = nodes.ToDictionary(n => n.Id, n => new HashSet<ManaColor>(greatest && n.Refs.Length > 0 ? n.Base.Concat(Wubrg) : n.Base));
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var n in nodes)
            {
                var next = new HashSet<ManaColor>(n.Base);
                foreach (var r in n.Refs) if (cur.TryGetValue(r, out var rs)) next.UnionWith(rs.Where(c => c != ManaColor.Colorless));
                if (!greatest) next.UnionWith(cur[n.Id]);
                if (!next.SetEquals(cur[n.Id])) { cur[n.Id] = next; changed = true; }
            }
        }
        return cur;
    }

    internal static Dictionary<string, HashSet<ManaColor>> CouldProduceFixedPointForTest(IEnumerable<(string Id, string[] Refs, ManaColor[] Base)> graph, bool greatest)
        => CouldProduceFixedPoint(graph, greatest);

    /// <summary>TEST-ONLY: the colours ability 0 of the "could produce" permanent <paramref name="obj"/> reads now.</summary>
    internal ImmutableArray<ManaColor> CouldProduceForTest(int player, int obj)
    {
        var o = State.Objects[obj];
        var e = Cards.Get(o.DefinitionId).Activated!.SelectMany(a => a.Effects).First(x => x.CouldProduce != null);
        return CouldProduceColors(e.CouldProduce!, player, obj);
    }
}
