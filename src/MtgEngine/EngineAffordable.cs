using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// 0.3.32 (PLAYER_API.md §4, ruling f6653ff item 3): what each priority action costs against what the seat could pay. `Payable`: the
// current pool pays the engine's own total (Costs). `Affordable`: the pool plus mana from the seat's offered {T}-only and (0.3.40, D75) sacrifice-self mana abilities
// pays it (605.1a: mana abilities of both kinds, plain lands and ActivateAbility with IsManaAbility). `ManaPlan`: one such plan, by a
// fixed rule. Read-only: nothing here appends an event or changes state; requests carry the results in [JsonIgnore] fields only.

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY switch for the digest proof (report): the priority request offers no activation that needs mana first, as
    /// before 0.3.32. Never set by engine code.</summary>
    internal static bool TestHideAffordableOffers { get; set; }

    /// <summary>TEST-ONLY ablations of 0.3.40 (D75; each shown failing in the report). SacrificeNotPlanned: 0.3.39's source set (a mana
    /// ability that sacrifices its source is never planned). SacrificeOrderIgnored: 0.3.39's order (sacrificing sources are not put
    /// last). NoRefusal: a cast nothing can pay for is not refused (at its start or at its target; activations keep their 0.3.39 checks). Restore0339 = all three (the digest proof).
    /// Never set by engine code.</summary>
    [Flags] internal enum TreasureAblation { None = 0, SacrificeNotPlanned = 1, SacrificeOrderIgnored = 2, NoRefusal = 4, Restore0339 = 7 }
    internal static TreasureAblation TestTreasureAblation { get; set; }

    /// <summary>One way a mana source can be used: the offered action that names it, the mana it makes, and the colour to answer
    /// its ManaChoiceRequest with (null when it asks none).</summary>
    private sealed record PlanVariant(PriorityActionType Type, int AbilityIndex, ManaPool Produced, ManaColor? Choice, bool Sacrifices = false)
    {
        /// <summary>0.3.85 (106.6): set = its mana has a spending restriction, read as the pile it would make (<see cref="Usable"/>).</summary>
        public ManaPile? Only { get; init; }
    }

    /// <summary>One source: an object whose offered mana abilities cost only {T} and/or sacrificing it (so it is used at most once).
    /// Simple when every variant makes one mana: then it is one unit of mana of any of its variants' colours.</summary>
    private sealed record PlanSource(int ObjectId, ImmutableArray<PlanVariant> Variants)
    {
        /// <summary>702.51a, 702.126a (D97): set = it can also be tapped to pay for this spell, as one unit: the colours it may pay for (none: generic only; never {C}).</summary>
        public int? Taps { get; init; }
        /// <summary>0.3.40 (D75): some way of using it sacrifices it; such sources come last in the plan order.</summary>
        public bool Sacrifices => Variants.Any(v => v.Sacrifices);
        public bool Simple => Variants.All(v => v.Produced.Total == 1);
        public bool SingleColour => Variants.Select(v => ColorMask(v.Produced)).Distinct().Count() == 1 && Variants.All(v => BitCount(ColorMask(v.Produced)) == 1);
        public int UnitMask => Variants.Aggregate(Taps ?? 0, (m, v) => m | ColorMask(v.Produced));
    }

    private static readonly ManaColor[] ColorOrder = { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless };
    private static int Amount(ManaPool p, int c) => c switch { 0 => p.White, 1 => p.Blue, 2 => p.Black, 3 => p.Red, 4 => p.Green, _ => p.Colorless };
    private static int Demand(ManaCost k, int c) => c switch { 0 => k.White, 1 => k.Blue, 2 => k.Black, 3 => k.Red, 4 => k.Green, _ => k.Colorless };
    private static int ColorMask(ManaPool p) { int m = 0; for (int c = 0; c < 6; c++) if (Amount(p, c) > 0) m |= 1 << c; return m; }
    private static int BitCount(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }
    /// <summary>`a` with the plain mana of `b` added; a's piles stay (E10: they used to vanish once a source was chosen beside them).</summary>
    private static ManaPool Plus(ManaPool a, ManaPool b)
        => a with { White = Numbers.Add(a.White, b.White), Blue = Numbers.Add(a.Blue, b.Blue), Black = Numbers.Add(a.Black, b.Black), Red = Numbers.Add(a.Red, b.Red), Green = Numbers.Add(a.Green, b.Green), Colorless = Numbers.Add(a.Colorless, b.Colorless) };
    private static ManaPool One(ManaColor c, int n) => c switch
    {
        ManaColor.White => new(n, 0, 0, 0, 0, 0), ManaColor.Blue => new(0, n, 0, 0, 0, 0), ManaColor.Black => new(0, 0, n, 0, 0, 0),
        ManaColor.Red => new(0, 0, 0, n, 0, 0), ManaColor.Green => new(0, 0, 0, 0, n, 0), _ => new(0, 0, 0, 0, 0, n),
    };

    /// <summary>Whether <paramref name="pool"/> plus one unit for each mask in <paramref name="units"/> (a unit may be any colour in its
    /// mask) pays <paramref name="cost"/>. Exact: the coloured demands are a bipartite matching, decided by Hall's condition over the
    /// 63 colour sets; generic needs only the count.</summary>
    private static bool PaysWithUnits(ManaPool pool, ManaCost cost, IReadOnlyList<int> units, int life = 0)
    {
        if (cost.Hybrid != null) // 0.3.38: either half (107.4e); 0.3.42 (D77): a life half only within the payer's life (119.4)
            return cost.DistinctResolutions().Any(r => ManaCost.LifeFor(r.HybridAs) <= Math.Max(0, life) && PaysWithUnits(pool, r.Cost, units));
        return pool.ExactTotal + units.Count >= cost.ExactTotal && UnitsCoverColours(pool, cost, units);
    }

    /// <summary>The coloured part of <see cref="PaysWithUnits"/>, for a cost with no hybrid symbols: Hall's condition over the 63 colour sets.</summary>
    private static bool UnitsCoverColours(ManaPool pool, ManaCost cost, IReadOnlyList<int> units)
    {
        for (int mask = 1; mask < 64; mask++)
        {
            long need = 0, have = 0;
            for (int c = 0; c < 6; c++) if ((mask & (1 << c)) != 0) { need += Demand(cost, c); have += Amount(pool, c); }
            if (need == 0) continue;
            foreach (var u in units) if ((u & mask) != 0) have++;
            if (have < need) return false;
        }
        return true;
    }

    /// <summary>TEST-ONLY ablation (0.3.83): every combination of the sources' variants is tried, as before 0.3.83 (v variants on n sources: v^n).</summary>
    [ThreadStatic] internal static bool TestEveryVariant;

    /// <summary>Whether the pool plus every source in <paramref name="use"/> (each used once, any variant) pays the cost.</summary>
    private static bool Feasible(ManaPool pool, ManaCost cost, IReadOnlyList<PlanSource> use, int life = 0)
    {
        if (pool.HasTagged) pool = pool.Flatten(p => !p.Restricted); // 0.3.38: callers pass a spell's legal piles already flattened
        var units = use.Where(s => s.Simple).Select(s => s.UnitMask).ToList();
        var complex = use.Where(s => !s.Simple).ToList();
        if (complex.Count == 0) return PaysWithUnits(pool, cost, units, life);
        if (TestEveryVariant) return PaysTryingEveryVariant(pool, cost, units, complex, life);
        if (cost.Hybrid == null) return PaysWithComplex(pool, cost, units, complex);
        return cost.DistinctResolutions().Any(r => ManaCost.LifeFor(r.HybridAs) <= Math.Max(0, life) && PaysWithComplex(pool, r.Cost, units, complex)); // as PaysWithUnits
    }

    /// <summary>0.3.83: <see cref="Feasible"/> with sources that make more than one mana, for a cost with no hybrid symbols. Exact, source by source:
    /// what counts of the mana made so far is how much of each colour the cost still asks for it covers (more of a colour than its symbols pays
    /// generic only) and the total, where more is never worse. So for each covered part only the greatest total is kept: at most the product of
    /// (symbols + 1) over the colours, however many sources there are. Trying every combination took 10^10 steps for ten Treasures under Goldspan
    /// Dragon.</summary>
    private static bool PaysWithComplex(ManaPool pool, ManaCost cost, List<int> units, List<PlanSource> complex)
    {
        if (pool.ExactTotal + units.Count + Numbers.Sum(complex, s => s.Variants.Max(v => v.Produced.Total)) < cost.ExactTotal) return false;
        ManaPool Covered(ManaPool p) => new(Math.Min(p.White, cost.White), Math.Min(p.Blue, cost.Blue), Math.Min(p.Black, cost.Black),
            Math.Min(p.Red, cost.Red), Math.Min(p.Green, cost.Green), Math.Min(p.Colorless, cost.Colorless));
        var reached = new Dictionary<ManaPool, long> { [Covered(pool)] = pool.ExactTotal };
        foreach (var s in complex)
        {
            var next = new Dictionary<ManaPool, long>();
            void Reach(ManaPool made, long total) { var k = Covered(made); if (!next.TryGetValue(k, out long t) || t < total) next[k] = total; }
            foreach (var (made, total) in reached)
            {
                foreach (var v in s.Variants) Reach(Plus(made, v.Produced), total + v.Produced.Total);
                if (s.Taps is not int own) continue;
                Reach(made, total + 1); // tapped to pay instead (702.51a): one generic, or one symbol of a colour it may pay for
                for (int c = 0; c < 6; c++) if ((own & (1 << c)) != 0) Reach(Plus(made, One(ColorOrder[c], 1)), total + 1);
            }
            reached = next;
        }
        return reached.Any(r => r.Value + units.Count >= cost.ExactTotal && UnitsCoverColours(r.Key, cost, units));
    }

    private static bool PaysTryingEveryVariant(ManaPool pool, ManaCost cost, List<int> units, List<PlanSource> complex, int life)
    {
        bool Rec(int i, ManaPool p)
        {
            if (i == complex.Count) return PaysWithUnits(p, cost, units, life);
            foreach (var v in complex[i].Variants) if (Rec(i + 1, Plus(p, v.Produced))) return true;
            if (complex[i].Taps is not int own) return false;
            units.Add(own); // tapped to pay instead: one unit, no mana
            bool ok = Rec(i + 1, p);
            units.RemoveAt(units.Count - 1);
            return ok;
        }
        return Rec(0, pool);
    }

    /// <summary>TEST-ONLY: <see cref="Feasible"/> for sources given as what each may make and, if it can be tapped to pay, the colours it may pay for.</summary>
    internal static bool TestFeasible(ManaPool pool, ManaCost cost, IEnumerable<(int? Taps, ImmutableArray<ManaPool> Makes)> sources, int life)
        => Feasible(pool, cost, sources.Select((s, i) => new PlanSource(i, s.Makes.Select(m => new PlanVariant(PriorityActionType.ActivateAbility, 0, m, null)).ToImmutableArray()) { Taps = s.Taps }).ToList(), life);

    /// <summary>The seat's offered mana sources (ruling f6653ff item 3; 0.3.40, D75): plain mana abilities (ActivateManaAbility) and
    /// offered, payable ActivateAbility mana abilities whose total cost is zero, whose costs are only {T} and/or sacrificing their own
    /// source (a Treasure), and whose every effect adds mana with at most one colour choice. Grouped by object (one use each), ordered
    /// non-sacrificing first, then single colour, then object id. <paramref name="exclude"/>: an object the action itself taps or
    /// sacrifices.</summary>
    private List<PlanSource> PlanSources(int pi, IEnumerable<AvailableAction> offered, int? exclude)
    {
        var byObj = new SortedDictionary<int, List<PlanVariant>>();
        void Add(int id, PlanVariant v) { if (!byObj.TryGetValue(id, out var l)) byObj[id] = l = new(); l.Add(v); }
        foreach (var a in offered)
        {
            if (exclude == a.CardObjectId || !State.Objects.TryGetValue(a.CardObjectId, out var o)) continue;
            if (a.Type == PriorityActionType.ActivateManaAbility)
            {
                var abs = ManaAbilitiesOf(o);
                if (a.AbilityIndex >= 0 && a.AbilityIndex < abs.Count) Add(o.Id, new PlanVariant(a.Type, a.AbilityIndex, One(abs[a.AbilityIndex].Color, 1), null));
                continue;
            }
            if (a.Type != PriorityActionType.ActivateAbility || !a.Payable) continue;
            if (!TryAbility(o.Id, a.AbilityIndex, out _, out _, out var ab) || !ab.IsManaAbility) continue;
            var k = ab.Costs;
            // 0.3.40 (ruling d4d8d32-treasure-cancel item 1, D75): {T} and/or "sacrifice this", nothing else (Treasure, Lotus Petal,
            // a sacrifice-only Spawn token). Each object is still used at most once: it taps or it leaves.
            bool sac = k.SacrificeSelf && (TestTreasureAblation & TreasureAblation.SacrificeNotPlanned) == 0;
            if (k.SacrificeSelf && !sac) continue;
            if (!(k.Tap || sac) || k.Untap || k.Exert || k.DiscardCount > 0 || k.DiscardSelf || k.PayLife > 0 || k.RemoveP1P1 > 0 || k.RemoveNamed != null || k.RemoveXKind != null || k.Loyalty != null) continue;
            if (ab.Costs.Mana is { X: > 0 } || !TotalAbilityCost(o.Id, ab, ImmutableArray<Target>.Empty, pi).IsZero) continue; // D96: an {X} ability is never a free source
            if (ab.Effects.Any(e => !(e.Effect == CardEffect.AddMana || e.Effect == CardEffect.RollDice && e.Results == null) || e.Optional || e.IfYouDid)) continue;
            // 0.3.38 (D72): lists of mana aren't planned (the player makes it first). Rider mana is planned as plain mana of its
            // colour: it pays any cost (106.6; the rider only adds a grant), and the default pile order spends it. 0.3.85 (106.6,
            // 601.2g): restricted mana is planned for what its restriction allows (Usable), when every mana effect has the same one.
            if (ab.Effects.Any(e => e.Combinations != null || e.Mix != null)) continue;
            ManaPile? only = null;
            if (ab.Effects.Any(e => e.SpendOnlyCast != null || e.SpendOnlyActivate != null))
            {
                var made = ab.Effects.Where(e => e.Effect == CardEffect.AddMana).ToList();
                if (made.Count == 0 || made.Any(e => e.SpendOnlyCast != made[0].SpendOnlyCast || e.SpendOnlyActivate != made[0].SpendOnlyActivate)) continue;
                only = PileFor(made[0], o.DefinitionId, ab.Index, o.Id);
            }
            var fixedPart = new ManaPool(0, 0, 0, 0, 0, 0);
            (int Amount, ImmutableArray<ManaColor> Opts)? choice = null;
            bool usable = true;
            foreach (var e0 in ab.Effects)
            {
                if (e0.Effect == CardEffect.RollDice) continue; // E10 (605.1a): the roll happens when the ability is used, never while planning (I24)
                var e = WithCount(e0, pi, o.Id); // E10: "for each" mana, counted now
                if (e0.Amount != null && e.Value <= 0) continue;
                ImmutableArray<ManaColor>? opts = e.FromCommanderIdentity ? EffectHooks.CommanderIdentity(pi, State, Cards)
                    : e.CouldProduce is string cps ? CouldProduceColors(cps, pi, o.Id) // 0.3.38 (106.7)
                    : e.Choice is { Length: > 1 } ch ? ch : null;
                if ((e.FromCommanderIdentity || e.CouldProduce != null) && opts is not { IsEmpty: false }) { usable = false; break; } // no identity / nothing it could produce: no mana
                if (opts is { Length: > 1 } o2)
                {
                    if (choice != null) { usable = false; break; } // two choices in one ability: not planned
                    choice = (e.Value, o2);
                }
                else fixedPart = Plus(fixedPart, One(opts?[0] ?? e.Color ?? e.Choice!.Value[0], e.Value));
            }
            if (!usable || choice == null && fixedPart.Total == 0) continue; // E10: a count of nothing makes nothing
            if (choice is { } cc)
                foreach (var col in cc.Opts) Add(o.Id, new PlanVariant(a.Type, a.AbilityIndex, Plus(fixedPart, One(col, cc.Amount)), col, sac) { Only = only });
            else Add(o.Id, new PlanVariant(a.Type, a.AbilityIndex, fixedPart, null, sac) { Only = only });
        }
        // The documented order (PLAYER_API.md §4): 0.3.40 (D75) sources that don't sacrifice before those that do, so the
        // leave-out pass drops a Treasure first; then single-colour sources first, then the rest; ascending object id within each.
        return InPlanOrder(byObj.Select(kv => new PlanSource(kv.Key, kv.Value.ToImmutableArray())));
    }

    /// <summary>The documented order of <see cref="PlanSources"/>; 0.3.85: among sources that sacrifice alike, those with restricted
    /// mana first, so the leave-out pass keeps them and leaves a source that could pay for anything.</summary>
    private static List<PlanSource> InPlanOrder(IEnumerable<PlanSource> sources)
    {
        bool sacLast = (TestTreasureAblation & TreasureAblation.SacrificeOrderIgnored) == 0;
        return sources.OrderBy(s => sacLast && s.Sacrifices ? 1 : 0).ThenBy(s => s.Variants.Any(v => v.Only != null) ? 0 : 1)
            .ThenBy(s => s.SingleColour ? 0 : 1).ThenBy(s => s.ObjectId).ToList();
    }

    /// <summary>TEST-ONLY ablation (0.3.85): restricted mana is planned for anything.</summary>
    internal static bool TestPlanIgnoresRestriction { get; set; }

    /// <summary>0.3.85 (106.6, 601.2g): the sources as they can pay for <paramref name="spell"/>, or for an ability of the object
    /// <paramref name="activated"/> (neither: a payment no restricted mana pays): the restriction is asked the same way as when the
    /// mana is spent (<see cref="SpendLegal"/>). A source with no way left is dropped.</summary>
    private List<PlanSource> Usable(List<PlanSource> sources, int pi, CardDefinition? spell, int? activated)
    {
        if (TestPlanIgnoresRestriction || !sources.Any(s => s.Variants.Any(v => v.Only != null))) return sources;
        var legal = PayingPiles(pi, spell, activated);
        return InPlanOrder(sources.Select(s => s with { Variants = s.Variants.Where(v => v.Only == null || legal(v.Only with { Count = 1 })).ToImmutableArray() })
            .Where(s => !s.Variants.IsEmpty));
    }

    /// <summary>The plan for <paramref name="cost"/> (null when not affordable). Rule: start from every source; going from the last
    /// source in the order back to the first, leave a source out when the rest still pays; then, in order, give each kept source its
    /// first variant (ability index, then the colours in the order the ability lists them) that still lets the rest pay.</summary>
    private ImmutableArray<ManaStep>? PlanFor(ManaPool pool, ManaCost cost, List<PlanSource> sources, int life = 0) => WholePlan(pool, cost, sources, life)?.Mana;

    /// <summary>PlanFor with the permanents tapped to pay (D97): mana first, then as few of them as possible.</summary>
    private PaymentPlan? WholePlan(ManaPool pool, ManaCost cost, List<PlanSource> sources, int life = 0)
    {
        // 0.3.38: flatten once, as Feasible does, so the step-by-step variant check below (Plus keeps no piles) sees the same
        // mana as the whole-set check; else tagged mana that only the whole-set check counts leaves no variant to pick.
        if (pool.HasTagged) pool = pool.Flatten(p => !p.Restricted);
        if (!Feasible(pool, cost, sources, life)) return null;
        sources = ManaBeforeTaps(sources, s => Feasible(pool, cost, s, life));
        var keep = TestLeaveOutOneByOne ? LeaveOutOneByOne(pool, cost, sources, life) : new List<PlanSource>();
        // The same as leaving out one source at a time, from the last back to the first: more sources never pay less, so the next one that must stay is found by halving (0.3.91: 1,000 Treasures).
        for (int open = sources.Count; !Feasible(pool, cost, keep, life);)
        {
            int no = 0, yes = open; // the first `yes` sources, with those kept, pay; the first `no` don't
            while (yes - no > 1) { int mid = (no + yes) / 2; if (Feasible(pool, cost, sources.Take(mid).Concat(keep).ToList(), life)) yes = mid; else no = mid; }
            keep.Insert(0, sources[yes - 1]); open = yes - 1;
        }
        var steps = ImmutableArray.CreateBuilder<ManaStep>(); var taps = ImmutableArray.CreateBuilder<ConvokeOption>();
        var p = pool;
        for (int i = 0; i < keep.Count; i++)
        {
            var rest = keep.Skip(i + 1).ToList();
            var v = keep[i].Variants.FirstOrDefault(x => Feasible(Plus(p, x.Produced), cost, rest, life)); // exists: the set as a whole is feasible
            if (v == null)
            {
                var (tap, left) = FirstTap(keep[i], cost, c => Feasible(p, c, rest, life));
                taps.Add(tap); cost = left;
                continue;
            }
            p = Plus(p, v.Produced);
            steps.Add(new ManaStep(v.Type, keep[i].ObjectId, v.AbilityIndex, v.Choice) { Sacrifices = v.Sacrifices });
        }
        var plan = steps.ToImmutable();
        if ((TestViewAblation & ViewAblation.PlanDropsStep) != 0 && plan.Length > 0) plan = plan.RemoveAt(plan.Length - 1);
        return new PaymentPlan(plan, taps.ToImmutable());
    }

    /// <summary>TEST-ONLY (0.3.91): the rule as it is written, one source at a time, to compare with.</summary>
    [ThreadStatic] internal static bool TestLeaveOutOneByOne;
    private static List<PlanSource> LeaveOutOneByOne(ManaPool pool, ManaCost cost, List<PlanSource> sources, int life)
    {
        var keep = sources.ToList();
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            var without = keep.Where(s => s.ObjectId != sources[i].ObjectId).ToList();
            if (Feasible(pool, cost, without, life)) keep = without;
        }
        return keep;
    }
    /// <summary>TEST-ONLY: the plan of sources given as in <see cref="TestFeasible"/>, in their order; null when they don't pay.</summary>
    internal string? TestPlan(ManaPool pool, ManaCost cost, IEnumerable<(int? Taps, ImmutableArray<ManaPool> Makes)> sources, int life)
        => WholePlan(pool, cost, sources.Select((s, i) => new PlanSource(State.Objects.Keys.Order().ElementAt(i), s.Makes.Select(m => new PlanVariant(PriorityActionType.ActivateAbility, 0, m, null)).ToImmutableArray()) { Taps = s.Taps }).ToList(), life) is { } p
            ? string.Join(",", p.Mana.Select(x => x.ToString())) + "|" + string.Join(",", p.Taps.Select(x => x.ToString())) : null;

    /// <summary>TEST-ONLY ablation (0.3.67): the payer's whole life may be planned, as before 0.3.67 (as few sources as possible, the rest as life).</summary>
    internal static bool TestLifeBeforeMana { get; set; }

    /// <summary>0.3.42 (D77, change 5); 0.3.67 (D101): the suggested sources for a cost with Phyrexian symbols take the least life the pool and the sources allow (none when
    /// mana pays every symbol), then as few sources as that needs. The payment itself pays symbols with mana first, so it takes exactly that life. For a cost without
    /// Phyrexian symbols this is <see cref="PlanFor"/> (life never matters there).</summary>
    private PaymentPlan? PlannedPreferringMana(ManaPool pool, ManaCost cost, List<PlanSource> sources, int life)
    {
        if (WholePlan(pool, cost, sources) is { } manaOnly) return manaOnly;
        if (life <= 0 || !cost.HasPhyrexian || !Feasible(pool, cost, sources, life)) return null;
        int no = 0, yes = Math.Min(life, 2 * cost.HybridSymbols.Count); // 107.4f: 2 life a symbol; more life never pays less, so halve the gap
        while (yes - no > 1) { int mid = (no + yes) / 2; if (Feasible(pool, cost, sources, mid)) yes = mid; else no = mid; }
        return WholePlan(pool, cost, sources, TestLifeBeforeMana ? life : yes);
    }

    /// <summary>Price one action (PLAYER_API.md §4): Payable against the pool, Affordable with the {T}-only and sacrifice-self sources, and a plan when
    /// it is affordable but not payable now.</summary>
    private AvailableAction Priced(AvailableAction a, ManaCost total, ManaPool pool, List<PlanSource> sources, int life = 0)
    {
        if (pool.CanPay(total, p => !p.Restricted, life)) return a with { Payable = true, Affordable = true };
        var plan = PlannedPreferringMana(pool, total, sources, life)?.Mana;
        return plan is { } pl ? a with { Payable = false, Affordable = true, ManaPlan = pl } : a with { Payable = false, Affordable = false };
    }

    /// <summary>Fill Payable / Affordable / ManaPlan on a priority request's actions. <paramref name="needsMana"/>: activations offered
    /// only if a plan makes them payable (dropped when none does). Returns the request's final action list.</summary>
    private ImmutableArray<AvailableAction> PriceActions(int pi, List<AvailableAction> offered, HashSet<AvailableAction> needsMana) // reference set: records with equal fields stay distinct
    {
        var pool = State.Players[pi].Mana;
        var all = PlanSources(pi, offered.Where(a => !needsMana.Contains(a)), null);
        var res = ImmutableArray.CreateBuilder<AvailableAction>(offered.Count);
        foreach (var a in offered)
        {
            switch (a.Type)
            {
                case PriorityActionType.CastSpell:
                    res.Add(PricedByWay(a, pi, all)); // 0.3.42 (D77): a spell's Phyrexian symbols may be paid with life; D101: the easiest way
                    break;
                case PriorityActionType.CastAdventure:
                    res.Add(Priced(a, Costs.SpellTotal(State, Cards, pi, Cards.Get(a.DefinitionId), ImmutableArray<Target>.Empty),
                        pool.HasTagged ? pool.Flatten(SpendLegal(pi, Cards.Get(a.DefinitionId))) : pool, WithConvoke(pi, Cards.Get(a.DefinitionId), Usable(all, pi, Cards.Get(a.DefinitionId), null)), State.Players[pi].Life));
                    break;
                case PriorityActionType.ActivateAbility:
                    {
                        TryAbility(a.CardObjectId, a.AbilityIndex, out _, out var def, out var ab);
                        ab = EasiestWay(pi, ab); // E9a
                        var own = PoolForAbility(pi, a.CardObjectId); // D102 (106.6): with the restricted mana this ability may use
                        if (!needsMana.Contains(a))
                        {
                            // Offered as before: payable now (an untargeted total, or some target's). Computed for the agreement test.
                            bool pay = ab.TargetsRequired == 0 || !ab.NeedsTarget && LegalTargetOptions(AbilityAsSpell(def, ab, a.CardObjectId), pi).IsEmpty
                                ? own.CanPay(TotalAbilityCost(a.CardObjectId, ab, ImmutableArray<Target>.Empty, pi))
                                : !PoolPayableTargetOptions(a.CardObjectId, def, ab, pi).IsEmpty;
                            res.Add(a with { Payable = pay, Affordable = pay });
                            break;
                        }
                        // Needs mana first: the plan may not tap or sacrifice the ability's own source.
                        var k = ab.Costs;
                        var src = Usable(k.Tap || k.Untap || k.SacrificeSelf || k.ExileSelf ? PlanSources(pi, offered.Where(x => !needsMana.Contains(x)), a.CardObjectId) : all, pi, null, a.CardObjectId);
                        ImmutableArray<ManaStep>? plan = null;
                        if (!ab.NeedsTarget) plan = PlanFor(own, TotalAbilityCost(a.CardObjectId, ab, ImmutableArray<Target>.Empty, pi), src);
                        else
                            foreach (var opt in LegalTargetOptions(AbilityAsSpell(def, ab, a.CardObjectId), pi)) // the first target (option order) a plan pays
                            {
                                plan = PlanFor(own, TotalAbilityCost(a.CardObjectId, ab, ImmutableArray.Create(new Target(opt.Type, opt.Id)), pi), src);
                                if (plan != null) break;
                            }
                        if (plan is { } pl) res.Add(a with { Payable = false, Affordable = true, ManaPlan = pl });
                        break;
                    }
                default:
                    res.Add(a with { Payable = true, Affordable = true });
                    break;
            }
        }
        return res.ToImmutable();
    }
}
