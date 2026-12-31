// Amounts (0.3.25, schema v0.18, ruling 9571415, DECISIONS D57, INT-19): the one reader of a computed amount — a count of a selector, a fixed
// amount per counted object, the greatest or the total of a stat among a selector, or a stat of a referenced object. Effects read it
// once, when the effect is applied (608.2h); a negative result is 0 (107.1b). A counted cost amount (`per`, `totalManaValue`, 0.3.22)
// is read through the same functions (Costs.AmountOf), so a count means the same thing everywhere (pinned by Test_D57_*).
// A pure read of state through the characteristics view: Selectors gets an explicit CharView (I21); controllers are derived (I23).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>0.3.25 (v0.18): an amount computed when its effect is applied. Kind: count (Of = a selector over permanents; Times = the
/// amount per counted object) | greatest / total (Stat among Of's permanents) | statOf (Stat of Ref: "source" = the spell or the
/// ability's source, "target" = the spell's or ability's target). Stat: power | toughness | manaValue.</summary>
public sealed record ComputedAmount(
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? Of = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Times = 1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Stat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Ref = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Plus = 0) // D96: kind x only, "X plus one"
{
    /// <summary>From a checked v0.18 amount object (the loader's reduced `computedAmounts.&lt;slot&gt;`).</summary>
    public static ComputedAmount FromJson(JsonElement a)
    {
        string kind = a.GetProperty("kind").GetString()!;
        string? stat = a.TryGetProperty("stat", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null;
        int times = a.TryGetProperty("times", out var tm) && tm.TryGetInt32(out int t) ? t : 1;
        if (kind == "statOf") return new ComputedAmount(kind, Stat: stat, Ref: a.GetProperty("of").GetString());
        if (kind == "x") return new ComputedAmount(kind, Times: times, Plus: a.TryGetProperty("plus", out var pl) && pl.TryGetInt32(out int p) ? p : 0); // 107.3 (D96)
        if (kind == "destroyedThisWay") return new ComputedAmount(kind); // E9b: read by the effect runner from the log
        if (kind == "diceResult") return new ComputedAmount(kind); // 0.3.51 (v0.35): read by the effect runner from the ability's roll
        return new ComputedAmount(kind, Selectors.Parse(a.GetProperty("of")), times, stat);
    }

    /// <summary>Rules text for describe ("the number of …", "its power").</summary>
    public string Describe() => Kind switch
    {
        "count" => (Times != 1 ? $"{Times} for each" : "the number of") + " matching permanent" + (Times != 1 ? "" : "s"),
        "greatest" => $"the greatest {Stat} among matching permanents",
        "total" => $"the total {Stat} of matching permanents",
        Sagas.WhoControl => "the number of opponents who control a matching permanent", // D118
        "statOf" => $"{(Ref == "source" ? "this object's" : Ref == "triggerObject" ? "that creature's" : "its target's")} {Stat}",
        "destroyedThisWay" => "the number of permanents destroyed this way", // E9b
        "diceResult" => "the result", // 0.3.51 (706.2)
        "x" => "X",
        _ => Kind,
    };
}

/// <summary>What a computed amount is read against: the controller ("you"), the source object (and whether it is a spell, whose own
/// characteristics are its card's), the effect's target object if any, and how to find the last-known information of an object that
/// left (the engine reads it from the logged move, 608.2h).</summary>
public sealed record AmountContext(int Controller, int SourceId, int? TargetObjectId, CardDefinition? SpellDef, Func<int, LastKnownInfo?> LastKnown, int? X = null); // X: the number chosen as the spell or ability was put on the stack (107.3a)

public static class Amounts
{
    /// <summary>TEST-ONLY ablations (report per-commit ablation): no 107.1b floor; a gone object reads 0 instead of its last-known
    /// information; the amount re-read for each recipient of a "to each" instruction (608.2h says once).</summary>
    [Flags] internal enum Ablation { None = 0, NoFloor = 1, NoLastKnown = 2, RecountEachRecipient = 4 }
    internal static Ablation TestAblation { get; set => field = EffectHooks.AnewAfter(value); }
    internal static bool RecountEachRecipient => (TestAblation & Ablation.RecountEachRecipient) != 0;

    /// <summary>The amount now (608.2h: once, when the effect is applied). 107.1b: a negative result is 0.</summary>
    public static int Evaluate(ComputedAmount a, AmountContext c, GameState state, CardDatabase cards)
        => Unfloored(a, c, state, cards) is var raw && (TestAblation & Ablation.NoFloor) != 0 ? raw : Math.Max(0, raw);

    /// <summary>D116: the same before 107.1b: a number that is added to another may be negative.</summary>
    internal static int Unfloored(ComputedAmount a, AmountContext c, GameState state, CardDatabase cards) => a.Kind switch
        {
            "count" => Numbers.Times(Matching(a.Of!, c.SourceId, c.Controller, state, cards).Count(), a.Times),
            "total" => Numbers.Sum(Matching(a.Of!, c.SourceId, c.Controller, state, cards), o => StatOf(o, a.Stat!, state, cards)),
            "greatest" => Matching(a.Of!, c.SourceId, c.Controller, state, cards).Select(o => (int?)StatOf(o, a.Stat!, state, cards)).Max() ?? 0,
            Sagas.WhoControl => Matching(a.Of!, c.SourceId, c.Controller, state, cards).Select(o => EffectHooks.DerivedController(o, state, cards)).Distinct().Count(p => p != c.Controller && state.Players[p].IsAlive), // D118
            "statOf" => Referenced(a, c, state, cards),
            "x" => OfX(a, c.X),
            _ => throw new InvalidOperationException($"computed amount kind '{a.Kind}' has no reader (loader should have rejected it)"),
    };

    /// <summary>107.3a (D96): X, "X plus N", "N times X", from the number chosen, never from the card or the mana spent. No number is a loader bug.</summary>
    internal static int OfX(ComputedAmount a, int? x) => Numbers.Add(Numbers.Times(x ?? throw new InvalidOperationException("amount X without a chosen X (the loader refuses it)"), a.Times), a.Plus);

    /// <summary>D57: a counted cost amount — `per` (count) and `totalManaValue` (the total mana value) — through the same reader.</summary>
    internal static int Count(Selector sel, int srcId, int ctl, GameState state, CardDatabase cards)
        => Evaluate(new ComputedAmount("count", sel), new AmountContext(ctl, srcId, null, null, _ => null), state, cards);
    internal static int TotalManaValue(Selector sel, int srcId, int ctl, GameState state, CardDatabase cards)
        => Evaluate(new ComputedAmount("total", sel, Stat: "manaValue"), new AmountContext(ctl, srcId, null, null, _ => null), state, cards);

    /// <summary>E9a: the cards in <paramref name="player"/>'s graveyard that match, without the card being cast from there: it is on the
    /// stack before costs are fixed (601.2a, 601.2f), though the engine moves it later. Printed characteristics (I21).</summary>
    internal static int GraveyardCards(Selector sel, int castId, int player, GameState state, CardDatabase cards)
        => state.Players[player].Graveyard.Count(id => id != castId && state.Objects.TryGetValue(id, out var o) && !o.IsToken // 108.2b: a token is no card
            && Selectors.Matches(sel, new Candidate(CandidateKind.Card, id, new CharView(o.OwnerIndex, EffectHooks.PrintedTypes(o, state, cards), EffectHooks.PrintedSubtypes(o, state, cards))), new SelectorContext(-1, player)));

    /// <summary>608.2h: a specific object's current information if it is still in the zone it's expected to be in (the battlefield,
    /// or the stack for the spell itself), else its last-known information.</summary>
    private static int Referenced(ComputedAmount a, AmountContext c, GameState state, CardDatabase cards)
    {
        if (a.Ref == "source" && c.SpellDef != null) return PrintedStat(c.SpellDef, a.Stat!, c.X);
        int? id = a.Ref == "source" ? c.SourceId : c.TargetObjectId;
        if (id is not int oid) return 0;
        if (state.Objects.TryGetValue(oid, out var o)) // the same object (400.7): on the battlefield, its characteristics now; a card in hand, printed
            return o.Zone == Zone.Battlefield ? StatOf(o, a.Stat!, state, cards) : cards.TryGet(o.DefinitionId, out var od) && od != null ? PrintedStat(od, a.Stat!, o.Zone == Zone.Stack && a.Ref == "source" ? c.X : null) : 0;
        if ((TestAblation & Ablation.NoLastKnown) != 0) return 0;
        if (c.LastKnown(oid) is not LastKnownInfo lki) return 0;
        return a.Stat switch
        {
            "power" => lki.Power,
            "toughness" => lki.Toughness,
            _ => cards.TryGet(lki.DefinitionId, out var d) && d?.Cost is ManaCost mc ? mc.Total : 0,
        };
    }

    private static int PrintedStat(CardDefinition d, string stat, int? x = null) => stat switch
    {
        "power" => d.Power ?? 0,
        "toughness" => d.Toughness ?? 0,
        _ => Costs.ManaValueOnStack(d, x), // 202.3e: x is the spell's own
    };

    /// <summary>A permanent's stat through the characteristics view: power/toughness after every layer (613), mana value 202.3.</summary>
    internal static int StatOf(GameObject o, string stat, GameState state, CardDatabase cards) => stat switch
    {
        "power" => EffectHooks.FullPower(o, state, cards),
        "toughness" => EffectHooks.FullToughness(o, state, cards),
        _ => ManaValue(o, state, cards),
    };

    /// <summary>202.3: a permanent's mana value is the total of its mana cost (a copy's: the copied card's, 707.2; a token's: 0).</summary>
    internal static int ManaValue(GameObject o, GameState state, CardDatabase cards)
        => EffectHooks.TryEffectiveDef(o, state, cards, out var d) && d != null
            && ((d.FrontFaceOf is string ff && cards.TryGet(ff, out var front) ? front : d)?.Cost is ManaCost mc) ? mc.Total : 0; // 0.3.38 (712.8e): a back face's mana value is its front face's

    /// <summary>The permanents on the battlefield matching <paramref name="sel"/>, "you" = <paramref name="ctl"/>, "other" = not
    /// <paramref name="srcId"/>, read through the characteristics view (I21).</summary>
    internal static IEnumerable<GameObject> Matching(Selector sel, int srcId, int ctl, GameState state, CardDatabase cards)
    {
        var ctx = new SelectorContext(srcId, ctl);
        foreach (var id in state.Battlefield)
            if (state.Objects.TryGetValue(id, out var o) && Selectors.Matches(sel, PermanentCandidate(o, state, cards, full: !sel.Stats.IsDefaultOrEmpty), ctx)) yield return o; // D99: "with power 4 or greater" reads the layers
    }

    /// <summary>A permanent as a selector reads it (I21: computed here, through the characteristics view): derived controller,
    /// types and subtypes (layers 2, 4), colours (layer 5), printed supertypes, token-ness, and whether it is an attacking creature (506.4: declared
    /// as an attacker this combat and not removed from combat).</summary>
    internal static Candidate PermanentCandidate(GameObject o, GameState state, CardDatabase cards, bool colors = true, bool full = false)
    {
        if (full) return FullCandidate(o, state, cards);
        var (types, subs) = EffectHooks.DerivedTypes(o, state, cards);
        bool leg = false, basic = false;
        if (EffectHooks.TryEffectiveDef(o, state, cards, out var od) && od != null) { leg = od.IsLegendary; basic = od.IsBasicLand; }
        var supers = leg && basic ? new[] { "Basic", "Legendary" } : leg ? new[] { "Legendary" } : basic ? new[] { "Basic" } : Array.Empty<string>();
        var c = state.Combat;
        bool attacking = c != null && TokenGroups.AttackerIn(c, o.Id) is { } atk && c.InCombat(atk);
        bool blocking = c != null && TokenGroups.IsBlocker(c, o.Id) && !c.RemovedFromCombat.Contains(o.Id); // 0.3.42 (§7; 509.1)
        return new Candidate(CandidateKind.Permanent, o.Id, new CharView(EffectHooks.DerivedController(o, state, cards), types,
            subs.Select(SubtypeTable.Normalize).ToList(), supers, o.IsToken, Colors: colors ? EffectHooks.EffectiveColors(o, state, cards) : null, IsAttacking: attacking,
            IsCommander: EffectHooks.IsCommander(o), IsBlocking: blocking, Tapped: o.Tapped));
    }

    /// <summary>0.3.37 (v0.26, walkthrough 2026-12-11 §3, I21): a permanent as every selector position outside the layer pass reads it:
    /// the PermanentCandidate view plus mana value, power and toughness (layer 7 output, creatures only), keywords, and the permanents
    /// attached to it (their derived types and subtypes, for `attachedBy`). Never called inside the layer 2/4 pass (613.8; H4).</summary>
    internal static Candidate FullCandidate(GameObject o, GameState state, CardDatabase cards)
    {
        var c = PermanentCandidate(o, state, cards);
        bool creature = c.View.Types.Contains("Creature");
        var att = new List<CharView>();
        foreach (var id in TokenGroups.MayBeOn(o.Id, state))
            if (id != o.Id && state.Objects.TryGetValue(id, out var a) && EffectHooks.HostOf(a, state)?.Id == o.Id)
            {
                var (at, asubs) = EffectHooks.DerivedTypes(a, state, cards);
                att.Add(new CharView(EffectHooks.DerivedController(a, state, cards), at, asubs.Select(SubtypeTable.Normalize).ToList()));
            }
        return c with { View = c.View with { ManaValue = ManaValue(o, state, cards),
            Power = creature ? EffectHooks.FullPower(o, state, cards) : null, Toughness = creature ? EffectHooks.FullToughness(o, state, cards) : null,
            Keywords = EffectHooks.EffectiveKeywords(o, state, cards), Attached = att,
            AttackedThisTurn = o.AttackedTurn != 0 && o.AttackedTurn == state.TurnNumber } }; // 0.3.38 (§5)
    }
}
