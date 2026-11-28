// Costs (0.3.21, walkthrough docs/walkthroughs/2026-11-28-cost-modifiers.md, ruling d4391ad, DECISIONS D53): the one module that
// works out what a player pays to cast a spell or activate an ability (601.2f, 602.2b, 118.7). I11 extension: no other engine code
// adds, subtracts or floors a total cost, or reads a card's cost modifiers (pinned by Test_Inv11_CostTotalsLiveInCosts).
//
// Order (INT-14, level 2: the Pearl Medallion rulings; 601.2f, 118.7a): base cost (mana cost; the Adventure's for an Adventure,
// 716.3a) + every increase, then - every reduction (generic only in part 1, so their order doesn't matter), each component
// floored at {0}; then ward (the engine's added-cost model, D29), which no modifier increases or reduces.
// A pure read of state through the characteristics view: Selectors gets an explicit CharView (I21); controllers are derived (I23).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

public static class Costs
{
    /// <summary>TEST-ONLY ablations (report per-commit ablation): reductions before increases; no {0} floor.</summary>
    [Flags] internal enum Ablation { None = 0, ReductionsFirst = 1, NoFloor = 2 }
    internal static Ablation TestAblation { get; set; }

    /// <summary>Total cost for <paramref name="caster"/> to cast <paramref name="def"/> (the definition being cast: the Adventure's
    /// for an Adventure) with <paramref name="targets"/>: printed cost, cost modifiers (static ones on the battlefield and the
    /// card's own self modifier), then ward of targeted opponents' permanents.</summary>
    public static ManaCost SpellTotal(GameState state, CardDatabase cards, int caster, CardDefinition def, ImmutableArray<Target> targets)
    {
        var inc = new List<ManaCost>();
        var red = new List<ManaCost>();
        var view = SpellView(def, caster);
        foreach (var id in state.Battlefield)
        {
            if (!state.Objects.TryGetValue(id, out var src)) continue;
            var mods = EffectHooks.EffectiveCostModifiers(src, state, cards);
            if (mods.Count == 0) continue;
            int ctl = EffectHooks.DerivedController(src, state, cards); // I23: whose spells "you"/"opponent" means, at computation time
            foreach (var m in mods)
            {
                if (m.AppliesTo != "spell" || !TurnHolds(m, caster, state)) continue;
                if (m.Affected is Selector s && !Selectors.Matches(s, new Candidate(CandidateKind.Spell, -1, view), new SelectorContext(src.Id, ctl))) continue;
                (m.Increases ? inc : red).Add(m.Amount);
            }
        }
        if (def.SelfCostModifier is CostModifierDef self && TurnHolds(self, caster, state)) (self.Increases ? inc : red).Add(self.Amount);
        return AddWard(state, cards, caster, Modified(def.Cost ?? ManaCost.Zero, inc, red), targets);
    }

    /// <summary>Total cost to activate <paramref name="ab"/> with <paramref name="targets"/> (602.2b: its activation cost is the
    /// analog of a mana cost). Part 1 has no activated-ability modifiers, so this is the activation mana plus ward.</summary>
    public static ManaCost AbilityTotal(GameState state, CardDatabase cards, int player, ActivatedDef ab, ImmutableArray<Target> targets)
        => AddWard(state, cards, player, ab.Costs.Mana ?? ManaCost.Zero, targets);

    /// <summary>601.2f with INT-14's order: + increases, - reductions (118.7a: generic only), floor each component at {0}.</summary>
    internal static ManaCost Modified(ManaCost baseCost, IReadOnlyList<ManaCost> increases, IReadOnlyList<ManaCost> reductions)
    {
        int reduceGeneric = reductions.Sum(r => r.Generic);
        ManaCost Inc(ManaCost c) => increases.Aggregate(c, Add);
        ManaCost Red(ManaCost c)
        {
            int g = c.Generic - reduceGeneric;
            if ((TestAblation & Ablation.NoFloor) == 0) g = Math.Max(0, g);
            return c with { Generic = g };
        }
        return (TestAblation & Ablation.ReductionsFirst) != 0 ? Inc(Red(baseCost)) : Red(Inc(baseCost));
    }

    private static ManaCost AddWard(GameState state, CardDatabase cards, int payer, ManaCost cost, ImmutableArray<Target> targets)
    {
        foreach (var t in targets)
        {
            if (t.Type != TargetType.Permanent || !state.Objects.TryGetValue(t.Id, out var o)) continue;
            if (EffectHooks.Ctl(o, state, cards, StoredCtl.Protection) == payer) continue; // I23; ward only vs opponents' spells/abilities (702.21a)
            if (EffectHooks.EffectiveWard(o, state, cards) is ManaCost w) cost = Add(cost, w);
        }
        return cost;
    }

    private static bool TurnHolds(CostModifierDef m, int caster, GameState state) => m.Turn switch
    {
        "casterTurn" => state.ActivePlayer == caster,
        "notCasterTurn" => state.ActivePlayer != caster,
        _ => true,
    };

    /// <summary>The spell as it will be on the stack (walkthrough §3, §6 W2): the cast definition's types and subtypes, the
    /// caster as its controller, and its colours from its mana cost (105.2, 202.2a).</summary>
    internal static CharView SpellView(CardDefinition def, int caster)
    {
        var types = def.Types is { Count: > 0 } t ? (IReadOnlyList<string>)t : new[] { def.Kind.ToString() };
        var c = def.Cost ?? ManaCost.Zero;
        var colors = new List<string>();
        if (c.White > 0) colors.Add("W");
        if (c.Blue > 0) colors.Add("U");
        if (c.Black > 0) colors.Add("B");
        if (c.Red > 0) colors.Add("R");
        if (c.Green > 0) colors.Add("G");
        return new CharView(caster, types, def.Subtypes ?? new List<string>(), Name: def.Name, Colors: colors);
    }

    internal static ManaCost Add(ManaCost a, ManaCost b) => new(
        a.White + b.White, a.Blue + b.Blue, a.Black + b.Black, a.Red + b.Red,
        a.Green + b.Green, a.Colorless + b.Colorless, a.Generic + b.Generic);
}
