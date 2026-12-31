// Costs (0.3.21, walkthrough docs/walkthroughs/2026-11-28-cost-modifiers.md, ruling d4391ad, DECISIONS D53): the one module that
// works out what a player pays to cast a spell or activate an ability (601.2f, 602.2b, 118.7). I11 extension: no other engine code
// adds, subtracts or floors a total cost, or reads a card's cost modifiers (pinned by Test_Inv11_CostTotalsLiveInCosts).
//
// Order (INT-14, level 2: the Pearl Medallion rulings; 601.2f, 118.7a): base cost (mana cost; the Adventure's for an Adventure,
// 716.3a) + every increase, then - every reduction (generic only in part 1, so their order doesn't matter), each component
// floored at {0}. Ward is no part of it: it triggers and is paid as it resolves (D94).
// A pure read of state through the characteristics view: Selectors gets an explicit CharView (I21); controllers are derived (I23).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

public static class Costs
{
    /// <summary>TEST-ONLY ablations (report per-commit ablation): reductions before increases; no {0} floor; ignore `targeting`; no lock-in (0.3.22).</summary>
    [Flags] internal enum Ablation { None = 0, ReductionsFirst = 1, NoFloor = 2, NoTargetFilter = 4, NoLockIn = 8, TaxAfterReductions = 16 } // 0.3.22: ignore `targeting`; pay a total recomputed at payment (not the locked one)
    internal static Ablation TestAblation { get; set; }
    /// <summary>601.2f: the engine pays the total locked in at the payment request (false only under the NoLockIn ablation).</summary>
    internal static bool LockIn => (TestAblation & Ablation.NoLockIn) == 0;

    /// <summary>0.3.39 (D74): a card's printed cost modifiers (its own "this spell costs" and its static ones) and an activated
    /// ability's own, handed to card text (`Describe`) as data. I11: the modifier fields are still read only here; nothing outside
    /// `Costs` computes a total from them.</summary>
    internal static (CostModifierDef? Self, IReadOnlyList<CostModifierDef> Statics) PrintedModifiers(CardDefinition def) =>
        (def.SelfCostModifier, (IReadOnlyList<CostModifierDef>?)def.CostModifiers ?? Array.Empty<CostModifierDef>());
    internal static CostModifierDef? PrintedModifier(ActivatedDef a) => a.SelfCostModifier;

    /// <summary>D122: whether a permanent with this definition may change costs: what the list of those permanents on a big board goes by (TokenGroups.MayChangeCosts).</summary>
    internal static bool MayChange(CardDefinition def) => def.CostModifiers != null;
    /// <summary>TEST-ONLY: how many cost changes the permanent has now (TokenGroupTests).</summary>
    internal static int TestChangesOf(GameObject o, GameState state, CardDatabase cards) => EffectHooks.EffectiveCostModifiers(o, state, cards).Count;

    /// <summary>Total cost for <paramref name="caster"/> to cast <paramref name="def"/> (the definition being cast: the Adventure's
    /// for an Adventure) with <paramref name="targets"/>: printed cost, cost modifiers (static ones on the battlefield and the
    /// card's own self modifier), then ward of targeted opponents' permanents.</summary>
    public static ManaCost SpellTotal(GameState state, CardDatabase cards, int caster, CardDefinition def, ImmutableArray<Target> targets,
        int? commanderKey = null, int? castId = null, string? way = null, int x = 0)
    {
        var inc = new List<ManaCost>();
        var red = new List<ManaCost>();
        var view = SpellView(def, caster);
        foreach (var id in TokenGroups.MayChangeCosts(state, cards))
        {
            if (!state.Objects.TryGetValue(id, out var src)) continue;
            var mods = EffectHooks.EffectiveCostModifiers(src, state, cards);
            if (mods.Count == 0) continue;
            int ctl = EffectHooks.DerivedController(src, state, cards); // I23: whose spells "you"/"opponent" means, at computation time
            foreach (var m in mods)
            {
                if (m.AppliesTo != "spell" || !TurnHolds(m, caster, state)) continue;
                // W1: src is never null here (TryGetValue returned true above); the old `src?.` only made the compiler doubt it
                if (m.Affected is Selector s && !Selectors.Matches(Selectors.BindChosen(s, src.ChosenType, src.ChosenColor), new Candidate(CandidateKind.Spell, -1, view), new SelectorContext(src.Id, ctl))) continue; // 0.3.38 (§2.6): bound to this source's choice
                if (!TargetsHold(m, targets, src.Id, ctl, state, cards)) continue;
                (m.Increases ? inc : red).Add(AmountOf(m, src.Id, ctl, state, cards));
            }
        }
        if (def.SelfCostModifier is CostModifierDef self && TurnHolds(self, caster, state))
            (self.Increases ? inc : red).Add(AmountOf(self, castId ?? -1, caster, state, cards)); // "you" = the caster (the spell's controller)
        // E9a (118.9d): an alternative cost replaces the mana cost only; the tax, increases, and reductions still apply to {0}.
        var printed = way is null or Ways.Printed ? AtX(def.Cost ?? ManaCost.Zero, x) : BaseOf(def, way); // 107.3a-b: the chosen X is part of the cost before increases and reductions; without the mana cost it is 0
        // CZ (903.8, 601.2f): the commander tax is an additional cost: added to the base before increases and reductions, so the
        // floor applies to the sum and a generic reduction can lower the tax.
        var tax = commanderKey is int key ? CommanderTax(state, caster, key) : ManaCost.Zero;
        if ((TestAblation & Ablation.TaxAfterReductions) != 0)
            return Add(Modified(printed, inc, red), tax);
        return Modified(Add(printed, tax), inc, red);
    }

    /// <summary>118.9 (D101): the cost each way of casting starts from, before the tax, increases and reductions (118.9d). It never changes the spell's mana cost (118.9c).</summary>
    internal static ManaCost BaseOf(CardDefinition def, string way) => way switch
    {
        Ways.Free => ManaCost.Zero,
        Ways.ManaValue => ManaCost.Zero with { Generic = (def.Cost ?? ManaCost.Zero).Total }, // 202.3
        Ways.Overload => def.OverloadCost ?? throw new InvalidOperationException($"{def.Id} has no overload cost"),
        Ways.Sneak => def.SneakCost ?? throw new InvalidOperationException($"{def.Id} has no sneak cost"), // D114: returning the creature is no mana
        Ways.Flashback => (def.Flashback ?? throw new InvalidOperationException($"{def.Id} has no flashback")).Mana ?? ManaCost.Zero, // tapping is no mana
        _ => def.Cost ?? ManaCost.Zero,
    };

    /// <summary>0.3.40 (D75, ruling 0848ff3 Q2): whether a cost reduction whose `targeting` depends on the spell's targets applies to
    /// this spell (a battlefield modifier, read as SpellTotal reads it, or its own modifier). Then the untargeted total is not a lower
    /// bound of what some target makes it cost, so the engine does not refuse the cast at its start (734.1).</summary>
    internal static bool TargetDependentReduction(GameState state, CardDatabase cards, int caster, CardDefinition def)
    {
        if (def.SelfCostModifier is { Increases: false, Targets: not null } self && TurnHolds(self, caster, state)) return true;
        var view = SpellView(def, caster);
        foreach (var id in TokenGroups.MayChangeCosts(state, cards))
        {
            if (!state.Objects.TryGetValue(id, out var src)) continue;
            var mods = EffectHooks.EffectiveCostModifiers(src, state, cards);
            if (mods.Count == 0) continue;
            int ctl = EffectHooks.DerivedController(src, state, cards); // I23
            foreach (var m in mods)
            {
                if (m.AppliesTo != "spell" || m.Increases || m.Targets == null || !TurnHolds(m, caster, state)) continue;
                // W1: src is never null here (TryGetValue returned true above); the old `src?.` only made the compiler doubt it
                if (m.Affected is Selector s && !Selectors.Matches(Selectors.BindChosen(s, src.ChosenType, src.ChosenColor), new Candidate(CandidateKind.Spell, -1, view), new SelectorContext(src.Id, ctl))) continue;
                return true;
            }
        }
        return false;
    }

    /// <summary>CZ: the untargeted total for <paramref name="caster"/> to cast card object <paramref name="cardId"/> from where it
    /// is (the tax when it is a commander in the command zone). For drivers and checkers; the engine's own path is the same.</summary>
    public static ManaCost CastTotal(GameState state, CardDatabase cards, int caster, int cardId, string? way = null)
    {
        var o = state.Objects[cardId];
        int? key = state.Command.Contains(cardId) ? o.CommanderKey : null;
        return SpellTotal(state, cards, caster, cards.Get(o.DefinitionId), ImmutableArray<Target>.Empty, key, cardId, way);
    }

    /// <summary>CZ (903.8): {2} for each previous time <paramref name="caster"/> cast commander card <paramref name="key"/> from the
    /// command zone this game. The one place the tax is computed.</summary>
    public static ManaCost CommanderTax(GameState state, int caster, int key)
    {
        int casts = state.Players[caster].CommanderCasts?.FirstOrDefault(c => c.Key == key)?.Casts ?? 0;
        return ManaCost.Zero with { Generic = Numbers.Times(2, casts) };
    }

    /// <summary>Total cost for <paramref name="player"/> to activate ability <paramref name="ab"/> of object
    /// <paramref name="sourceId"/> with <paramref name="targets"/> (602.2b: the activation cost is the analog of a mana cost, so
    /// the same order as a spell: + increases, - reductions, floor). 0.3.22 (part 2): static modifiers with
    /// `appliesTo: activated` (their `affected` reads the ability's source; `keywordAbility: equip` only equip abilities, 702.6; `targeting`
    /// the announced targets, so the targets are chosen before the price, 601.2c then 601.2f), then the ability's own self modifier
    /// (W4). Mana abilities are priced the same way (they pay through the same activation flow).</summary>
    public static ManaCost AbilityTotal(GameState state, CardDatabase cards, int player, int sourceId, ActivatedDef ab, ImmutableArray<Target> targets, int x = 0)
    {
        var inc = new List<ManaCost>();
        var red = new List<ManaCost>();
        Candidate? source = state.Objects.TryGetValue(sourceId, out var so)
            ? (so.Zone == Zone.Battlefield ? Amounts.PermanentCandidate(so, state, cards)
               : new Candidate(CandidateKind.Card, so.Id, PrintedView(so, state, cards)))
            : null;
        foreach (var id in TokenGroups.MayChangeCosts(state, cards))
        {
            if (!state.Objects.TryGetValue(id, out var src)) continue;
            var mods = EffectHooks.EffectiveCostModifiers(src, state, cards);
            if (mods.Count == 0) continue;
            int ctl = EffectHooks.DerivedController(src, state, cards); // I23
            foreach (var m in mods)
            {
                if (m.AppliesTo != "activated" || !TurnHolds(m, player, state)) continue;
                if (m.Keyword != null && ab.Keyword != m.Keyword) continue; // 702.6: an equip-only modifier
                // W1: src is never null here (TryGetValue returned true above); the old `src?.` only made the compiler doubt it
                if (m.Affected is Selector s && (source is not Candidate sc || !Selectors.Matches(Selectors.BindChosen(s, src.ChosenType, src.ChosenColor), sc, new SelectorContext(src.Id, ctl)))) continue;
                if ((TestAblation & Ablation.NoTargetFilter) == 0 && !TargetsHold(m, targets, src.Id, ctl, state, cards)) continue;
                (m.Increases ? inc : red).Add(AmountOf(m, src.Id, ctl, state, cards));
            }
        }
        if (ab.SelfCostModifier is CostModifierDef self && TurnHolds(self, player, state))
            (self.Increases ? inc : red).Add(AmountOf(self, sourceId, player, state, cards)); // "you" = the activator (602.2)
        return Modified(AtX(ab.Costs.Mana ?? ManaCost.Zero, x), inc, red);
    }

    /// <summary>0.3.22: a modifier's amount now (it is locked in with the total, 601.2f; INT-15 for Embercleave): a fixed amount; `per` = that amount once
    /// per matching permanent; `totalManaValue` = generic mana equal to the total mana value (202.3) of the matching permanents.
    /// Matching reads the characteristics view of each permanent on the battlefield (I21), "you" = <paramref name="ctl"/>.</summary>
    private static ManaCost AmountOf(CostModifierDef m, int srcId, int ctl, GameState state, CardDatabase cards)
    {
        // 0.3.25 (D57): the count and the total are read by Amounts, the reader every computed effect amount uses.
        if (m.TotalManaValue is Selector tmv) return ManaCost.Zero with { Generic = Amounts.TotalManaValue(tmv, srcId, ctl, state, cards) };
        if (m.Per is { Of: "card" } gy) return Times(m.Amount, Amounts.GraveyardCards(gy, srcId, ctl, state, cards)); // E9a: the card's own modifier; srcId = the card being cast
        if (m.Per is Selector per) return Times(m.Amount, Amounts.Count(per, srcId, ctl, state, cards));
        return m.Amount;
    }

    /// <summary>`targeting` (0.3.22): at least one announced target matches ("abilities that target this creature"). No field = always.</summary>
    private static bool TargetsHold(CostModifierDef m, ImmutableArray<Target> targets, int srcId, int ctl, GameState state, CardDatabase cards)
    {
        if (m.Targets is not Selector ts) return true;
        var ctx = new SelectorContext(srcId, ctl);
        foreach (var t in targets)
        {
            Candidate? c = t.Type == TargetType.Player ? new Candidate(CandidateKind.Player, t.Id, new CharView(t.Id, Array.Empty<string>()))
                : t.Type == TargetType.Permanent && state.Objects.TryGetValue(t.Id, out var o) ? Amounts.PermanentCandidate(o, state, cards) : null;
            if (c is Candidate cc && Selectors.Matches(ts, cc, ctx)) return true;
        }
        return false;
    }

    /// <summary>A card outside the battlefield (an ability's source in hand): its printed characteristics, its owner as controller.</summary>
    private static CharView PrintedView(GameObject o, GameState state, CardDatabase cards)
    {
        var d = cards.Get(o.DefinitionId);
        return new CharView(o.OwnerIndex, d.Types ?? new List<string>(), d.Subtypes ?? new List<string>(), Name: d.Name);
    }

    /// <summary>107.3a, 601.2f (D96): the cost once X is chosen: every {X} is that much generic mana. The one place {X} becomes mana; every total this
    /// class returns has none left.</summary>
    private static ManaCost AtX(ManaCost c, int x) => c.X == 0 ? c : c with { Generic = Numbers.Add(c.Generic, Numbers.Times(x, c.X)), X = 0 };

    /// <summary>202.3e, 107.3g: a spell's mana value on the stack: each {X} counts the number chosen for it. Everywhere else X is 0.</summary>
    internal static int ManaValueOnStack(CardDefinition def, int? x) => def.Cost is not { } c ? 0 : Numbers.Add(c.Total, Numbers.Times(c.X, TestStackXIgnored ? 0 : x ?? 0));
    /// <summary>TEST-ONLY ablation (XCostTests): a spell on the stack counts X as 0.</summary>
    internal static bool TestStackXIgnored;

    internal static ManaCost Times(ManaCost a, int n) => new(Numbers.Times(a.White, n), Numbers.Times(a.Blue, n), Numbers.Times(a.Black, n), Numbers.Times(a.Red, n), Numbers.Times(a.Green, n), Numbers.Times(a.Colorless, n), Numbers.Times(a.Generic, n),
        a.Hybrid == null || n <= 0 ? null : string.Concat(Enumerable.Repeat(a.Hybrid, n)), Numbers.Times(a.X, n));

    /// <summary>601.2f with INT-14's order: + increases, - reductions (118.7a: generic only), floor each component at {0}.</summary>
    internal static ManaCost Modified(ManaCost baseCost, IReadOnlyList<ManaCost> increases, IReadOnlyList<ManaCost> reductions)
    {
        int reduceGeneric = Numbers.Sum(reductions, r => r.Generic);
        ManaCost Inc(ManaCost c) => increases.Aggregate(c, Add);
        ManaCost Red(ManaCost c)
        {
            int g = Numbers.Subtract(c.Generic, reduceGeneric);
            if ((TestAblation & Ablation.NoFloor) == 0) g = Math.Max(0, g);
            return c with { Generic = g };
        }
        return (TestAblation & Ablation.ReductionsFirst) != 0 ? Inc(Red(baseCost)) : Red(Inc(baseCost));
    }

    private static bool TurnHolds(CostModifierDef m, int caster, GameState state) => (!m.IfMonarch || state.Monarch == caster) && m.Turn switch
    {
        "casterTurn" => state.ActivePlayer == caster,
        "notCasterTurn" => state.ActivePlayer != caster,
        _ => true,
    };

    /// <summary>The spell as it will be on the stack (walkthrough §3, §6 W2): the cast definition's types and subtypes, the
    /// caster as its controller, and its printed colours (0.3.22: CardDefinition.Colors, the same PrintedColors.Of result layer 5
    /// starts from; 105.2, 202.2a, 204).</summary>
    internal static CharView SpellView(CardDefinition def, int caster)
    {
        IReadOnlyList<string> types = def.Types ?? new List<string>(); // 0.3.33: no Kind fallback
        return new CharView(caster, types, def.Subtypes ?? new List<string>(), Name: def.Name,
            Colors: def.Colors ?? PrintedColors.Of(def.Cost, null)) { Power = def.Power, Toughness = def.Toughness }; // D113: the card's own numbers; null where it has none
    }

    internal static ManaCost Add(ManaCost a, ManaCost b) => new(
        Numbers.Add(a.White, b.White), Numbers.Add(a.Blue, b.Blue), Numbers.Add(a.Black, b.Black), Numbers.Add(a.Red, b.Red),
        Numbers.Add(a.Green, b.Green), Numbers.Add(a.Colorless, b.Colorless), Numbers.Add(a.Generic, b.Generic),
        a.Hybrid == null ? b.Hybrid : b.Hybrid == null ? a.Hybrid : a.Hybrid + b.Hybrid, Numbers.Add(a.X, b.X)); // 0.3.38: hybrid symbols kept, written order
}
