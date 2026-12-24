// Convoke and improvise (702.51, 702.126), the last look before a cast is paid (734.1), and "shares a creature type with your commander" (DECISIONS D97;
// walkthrough: mtg-reviewer notes/convoke-walkthrough.md). Tapping a permanent for convoke is no mana: it lowers what is left of the locked total.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>What a spell's keyword lets its caster tap instead of paying mana: which permanents, and whether each may pay for its colours or only for {1}.</summary>
internal sealed record TapToPay(string Type, bool ForColour);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (ConvokeTests): a colourless creature counts as {C}; a creature may be a mana source and tapped to pay as well; the tag of mana made
    /// while paying is lost; one trigger however much of the mana was spent; no look before paying; the printed types of a commander on the battlefield.</summary>
    [Flags] internal enum ConvokeAblation { None = 0, ColourlessIsC = 1, SourceAndTap = 2, TagLost = 4, OneRiderTrigger = 8, NoLastLook = 16, PrintedCommander = 32 }
    internal ConvokeAblation TestConvokeAblation { get; set; }

    /// <summary>What pays for a spell: the mana sources to use, then the permanents to tap.</summary>
    private sealed record PaymentPlan(ImmutableArray<ManaStep> Mana, ImmutableArray<ConvokeOption> Taps);

    // map: keyword convoke, keyword improvise
    internal static TapToPay? TapRuleOf(CardDefinition? spell)
        => spell?.Keywords is not { } k ? null : k.Contains(Keywords.Convoke) ? new TapToPay("Creature", true) : k.Contains(Keywords.Improvise) ? new TapToPay("Artifact", false) : null;

    private static readonly string[] ColourLetters = { "W", "U", "B", "R", "G" };

    /// <summary>The colours <paramref name="o"/> may pay for under this rule (a mask, 0: generic only), or null when it can't be tapped for it: untapped, on the
    /// battlefield, the caster's, of that type, all as they are now (702.51a, I23). Summoning sickness doesn't matter (302.6 is about {T} costs).</summary>
    private int? TapMask(int pi, TapToPay rule, int id)
    {
        if (!State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield || o.Tapped || Ctl(o, StoredCtl.Actions) != pi || !EffectHooks.DerivedTypes(o, State, Cards).types.Contains(rule.Type)) return null;
        if (!rule.ForColour) return 0;
        var cols = EffectHooks.EffectiveColors(o, State, Cards);
        int m = 0;
        for (int c = 0; c < 5; c++) if (cols.Contains(ColourLetters[c])) m |= 1 << c;
        return m == 0 && (TestConvokeAblation & ConvokeAblation.ColourlessIsC) != 0 ? 1 << 5 : m;
    }

    /// <summary>One entry for each way to tap one permanent for this cost: each of its colours the cost still asks for, then {1} if it asks for generic mana.</summary>
    private ImmutableArray<ConvokeOption> ConvokeOptions(int pi, CardDefinition? spell, ManaCost cost)
    {
        if (TapRuleOf(spell) is not { } rule || cost.IsZero) return ImmutableArray<ConvokeOption>.Empty;
        var b = ImmutableArray.CreateBuilder<ConvokeOption>();
        foreach (int id in State.Battlefield.OrderBy(x => x))
            if (TapMask(pi, rule, id) is int mask) b.AddRange(TapsOf(id, mask).Where(t => Without(cost, t.Pays).Any()));
        return b.ToImmutable();
    }

    private static IEnumerable<ConvokeOption> TapsOf(int id, int mask)
    {
        for (int c = 0; c < 5; c++) if ((mask & 1 << c) != 0) yield return new ConvokeOption(id, (ManaColor)c);
        yield return new ConvokeOption(id, null);
    }

    /// <summary>What can be left of a cost once one permanent paid for a mana of <paramref name="pays"/> (null: generic). A colour takes a plain symbol, else a hybrid or
    /// Phyrexian one with that colour, in printed order; generic takes {1}, else one of the two of a {2/W}. None: it would pay for nothing.</summary>
    private static IEnumerable<ManaCost> Without(ManaCost cost, ManaColor? pays)
    {
        if (pays is { } col ? cost.ForColor(col) > 0 : cost.Generic > 0)
        {
            yield return pays switch
            {
                ManaColor.White => cost with { White = cost.White - 1 }, ManaColor.Blue => cost with { Blue = cost.Blue - 1 }, ManaColor.Black => cost with { Black = cost.Black - 1 },
                ManaColor.Red => cost with { Red = cost.Red - 1 }, ManaColor.Green => cost with { Green = cost.Green - 1 }, _ => cost with { Generic = cost.Generic - 1 },
            };
            yield break;
        }
        var hs = cost.HybridSymbols;
        for (int i = 0; i < hs.Count; i++)
        {
            if (pays is { } c ? hs[i].First.ForColor(c) == 0 && hs[i].Second.ForColor(c) == 0 : hs[i].First.Generic == 0) continue;
            string rest = string.Concat(hs.Where((_, k) => k != i).Select(h => "{" + h.Symbol + "}"));
            yield return cost with { Hybrid = rest == "" ? null : rest, Generic = cost.Generic + (pays == null ? hs[i].First.Generic - 1 : 0) };
        }
    }

    /// <summary>Everything that can be left after all these taps, the first in the cost's printed order first (I8: the same answer always leaves the same).</summary>
    internal static List<ManaCost> LeftAfter(ManaCost cost, IEnumerable<ConvokeOption> taps)
        => taps.Aggregate(new List<ManaCost> { cost }, (all, t) => all.SelectMany(c => Without(c, t.Pays)).Distinct().ToList());

    // ------------------------------------------------------------------ affordability: a permanent is one unit (D97)
    /// <summary>The sources with this spell's permanents to tap: one that also makes mana stays one source with one more use; the others come last, lowest power
    /// first, then id, so that the leave-out pass keeps as few as possible. Unchanged for any other spell.</summary>
    private List<PlanSource> WithConvoke(int pi, CardDefinition? spell, List<PlanSource> sources)
    {
        if (TapRuleOf(spell) is not { } rule) return sources;
        var masks = State.Battlefield.Select(id => (Id: id, Mask: TapMask(pi, rule, id))).Where(x => x.Mask != null).ToDictionary(x => x.Id, x => x.Mask!.Value);
        bool twice = (TestConvokeAblation & ConvokeAblation.SourceAndTap) != 0;
        var res = sources.Select(s => !twice && masks.TryGetValue(s.ObjectId, out int m) ? s with { Taps = m } : s).ToList();
        var makes = twice ? new HashSet<int>() : sources.Select(s => s.ObjectId).ToHashSet();
        res.AddRange(masks.Where(x => !makes.Contains(x.Key)).OrderBy(x => PowerNow(x.Key)).ThenBy(x => x.Key).Select(x => new PlanSource(x.Key, ImmutableArray<PlanVariant>.Empty) { Taps = x.Value }));
        return res;
    }
    private int PowerNow(int id) => EffectHooks.LayeredPT(State.Objects[id], State, Cards).power;

    /// <summary>A creature with a mana ability is planned for its mana, and tapped for convoke only when nothing else pays.</summary>
    private List<PlanSource> ManaBeforeTaps(List<PlanSource> sources, Func<List<PlanSource>, bool> pays)
    {
        foreach (int id in sources.Where(s => s.Taps != null && !s.Variants.IsEmpty).OrderByDescending(s => PowerNow(s.ObjectId)).ThenByDescending(s => s.ObjectId).Select(s => s.ObjectId).ToList())
        {
            var manaOnly = sources.Select(s => s.ObjectId == id && !s.Variants.IsEmpty ? s with { Taps = null } : s).ToList();
            if (pays(manaOnly)) sources = manaOnly;
        }
        return sources;
    }

    /// <summary>The first way to tap this permanent that lets the rest pay what it leaves.</summary>
    private static (ConvokeOption Tap, ManaCost Left) FirstTap(PlanSource s, ManaCost cost, Func<ManaCost, bool> pays)
        => TapsOf(s.ObjectId, s.Taps ?? throw new InvalidOperationException($"payment plan: source {s.ObjectId} has no use left")).SelectMany(t => Without(cost, t.Pays).Select(c => (t, c))).First(x => pays(x.c));

    // ------------------------------------------------------------------ the answer (I15: a refusal logs nothing)
    private string? CheckConvokeAnswer(ManaSourcesRequest req, ImmutableArray<int> picks, CardDefinition? spell, HashSet<int> used, Func<ManaCost, bool> pays, ref ManaCost left)
    {
        var live = ConvokeOptions(req.PlayerIndex, spell, req.Cost);
        if (!live.SequenceEqual(req.Convoke ?? ImmutableArray<ConvokeOption>.Empty)) return "The permanents that can help pay changed; answer the current request.";
        foreach (int i in picks)
        {
            if (i < 0 || i >= live.Length) return $"Convoke option {i} is not offered.";
            if (!used.Add(live[i].ObjectId) && (TestConvokeAblation & ConvokeAblation.SourceAndTap) == 0) return $"Object {live[i].ObjectId} can be used only once: for mana, or tapped to help pay (702.51a).";
        }
        var ways = LeftAfter(req.Cost, picks.Sort().Select(i => live[i]));
        if (ways.Count == 0) return $"Those permanents would pay for more than {req.Cost} asks for; one that pays for nothing can't be tapped (702.51a).";
        if (ways.FirstOrDefault(pays) is not { } way) return $"Tapping those permanents leaves {ways[0]} of {req.Cost} to pay, and the pool with the chosen sources can't pay it (601.2h: no partial payment).";
        left = way;
        return null;
    }

    private static ImmutableArray<ConvokeOption> PickedTaps(ManaSourcesRequest req, ManaSourcesResponse resp)
        => resp.Convoke is { IsDefaultOrEmpty: false } picks ? picks.Sort().Select(i => req.Convoke!.Value[i]).ToImmutableArray() : ImmutableArray<ConvokeOption>.Empty;

    /// <summary>For ValidateState: what the staged permanents pay and what is shown as left add up to the locked total, and none is used twice.</summary>
    private static string? ConvokeGuard(PendingCast c, ManaCost shown)
    {
        if (c.Convoke.IsEmpty) return c.CostLeft == null ? null : $"{c.CostLeft} is left of the total, but nothing was tapped to pay";
        var ids = c.Convoke.Select(t => t.ObjectId).Concat((c.ManaSources ?? ImmutableArray<ManaSourceOption>.Empty).Select(s => s.ObjectId)).ToList();
        if (ids.Distinct().Count() != ids.Count) return "a permanent pays twice";
        return LeftAfter(c.LockedCost!, c.Convoke).Contains(shown) ? null : $"tapping {c.Convoke.Length} permanent(s) can't leave {shown} of {c.LockedCost}";
    }

    // ------------------------------------------------------------------ the commit
    /// <summary>601.2g-h: the mana abilities are done, so look once more before anything is paid: using one, or a player who left while its sacrifice waited, can have
    /// changed a creature that was to be tapped, or taken a source away.</summary>
    private bool CastStillPayable(CastPayTail t, CardDefinition def)
    {
        if ((TestConvokeAblation & ConvokeAblation.NoLastLook) != 0) return true;
        if (!State.Players[t.Player].IsAlive || !State.Objects.ContainsKey(t.HandCardId)) return false;
        if (!t.Convoke.IsEmpty && (TapRuleOf(def) is not { } rule || !t.Convoke.All(c => TapMask(t.Player, rule, c.ObjectId) is int m && (c.Pays is not { } col || (m & 1 << (int)col) != 0)))) return false;
        if (t.Cost.IsZero || State.Players[t.Player].Mana.Pay(t.Cost, t.GenericFrom, t.HybridAs, t.FromPiles, SpendRank(t.Player, def), State.Players[t.Player].Life) != null) return true;
        return !State.Players.Any(p => p.HasLeft); // nobody left: an engine bug, which the payment itself reports (I15 fail-hard)
    }

    /// <summary>734.1: the cast is taken back: nothing is tapped or paid, the card stays where it was, the mana made stays in the pool (D97: 734.1 would also let the
    /// player take back the mana abilities). The caster has priority again.</summary>
    private bool ReverseCast(CastPayTail t)
    {
        _castReversed = true;
        Append(new PriorityResetEvent(0, AliveOrNext(t.Player)));
        return true;
    }

    // ------------------------------------------------------------------ "shares a creature type with your commander" (903.3e, 205.3m)
    /// <summary>205.3g-i: the artifact, enchantment and land types; a creature's other subtypes are creature types.</summary>
    private static readonly HashSet<string> OtherSubtypes = new(StringComparer.Ordinal)
    {
        "Attraction", "Blood", "Bobblehead", "Clue", "Contraption", "Equipment", "Food", "Fortification", "Gold", "Incubator", "Infinity", "Junk", "Lander", "Map", "Mutagen", "Powerstone", "Spacecraft", "Stone", "Treasure", "Vehicle",
        "Aura", "Background", "Cartouche", "Case", "Class", "Curse", "Role", "Room", "Rune", "Saga", "Shard", "Shrine",
        "Cave", "Desert", "Forest", "Gate", "Island", "Lair", "Locus", "Mine", "Mountain", "Plains", "Planet", "Power-Plant", "Sphere", "Swamp", "Tower", "Town", "Urza's",
    };
    private static IEnumerable<string> CreatureTypes(IEnumerable<string>? types, IEnumerable<string>? subtypes)
        => types?.Contains("Creature") == true ? (subtypes ?? Array.Empty<string>()).Select(SubtypeTable.Normalize).Where(s => !OtherSubtypes.Contains(s)) : Array.Empty<string>();

    /// <summary>Whether the spell shares a creature type with a commander its caster owns, wherever that is and whoever controls it: its types as they are now on the
    /// battlefield, the printed ones elsewhere (nothing here changes them there). A noncreature spell shares none.</summary>
    private bool SharesTypeWithCommander(CardDefinition spell, int caster)
    {
        var own = CreatureTypes(spell.Types, spell.Subtypes).ToHashSet(StringComparer.Ordinal);
        if (own.Count == 0) return false;
        var mine = State.Objects.Values.Where(o => EffectHooks.IsCommander(o) && o.OwnerIndex == caster).ToList();
        if (mine.Count == 0) // a game set up with commander names only (O-24)
            return new[] { State.Players[caster].CommanderDefId, State.Players[caster].PartnerDefId }.Where(id => !string.IsNullOrEmpty(id)).Any(id => CreatureTypes(Cards.Get(id!).Types, Cards.Get(id!).Subtypes).Any(own.Contains));
        return mine.Any(o =>
        {
            if (o.Zone == Zone.Battlefield && (TestConvokeAblation & ConvokeAblation.PrintedCommander) == 0) { var (ts, subs) = EffectHooks.DerivedTypes(o, State, Cards); return CreatureTypes(ts, subs).Any(own.Contains); }
            return Cards.TryGet(o.DefinitionId, out var d) && d != null && CreatureTypes(d.Types, d.Subtypes).Any(own.Contains);
        });
    }
}

/// <summary>A mana rider's effects (D97; 106.6a, 603.7a): "when that mana is spent to cast [spell], [effects]". One to three plain effects on the player with a printed
/// number: none has a target or refers to the event, so nothing else is accepted.</summary>
internal static class RiderEffects
{
    internal const string Since = DslVocabulary.Batch11Since;
    private static readonly SortedDictionary<string, string> CountOf = new(StringComparer.Ordinal) { ["draw"] = "count", ["gainLife"] = "amount", ["scry"] = "count" };

    /// <summary>Null when every effect is one of these: node, its number (1 or more) and target you.</summary>
    internal static string? Refused(System.Text.Json.JsonElement v)
    {
        if (v.ValueKind != System.Text.Json.JsonValueKind.Array) return "a mana rider's effects must be a list";
        if (v.GetArrayLength() is < 1 or > 3) return "a mana rider takes one to three effects";
        foreach (var e in v.EnumerateArray())
        {
            string? node = e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() : null;
            if (node == null || !CountOf.TryGetValue(node, out var count) || e.EnumerateObject().Count() != 3 || !e.TryGetProperty(count, out var c) || c.ValueKind != System.Text.Json.JsonValueKind.Number || !c.TryGetInt32(out int k) || k < 1
                || !e.TryGetProperty("target", out var t) || !IsYou(t)) return $"a mana rider's effect '{node}' in this shape not implemented (draw, gainLife or scry with a number, for you)";
        }
        return null;
    }
    private static bool IsYou(System.Text.Json.JsonElement t)
        => t.ValueKind == System.Text.Json.JsonValueKind.Object && t.EnumerateObject().Count() == 2 && t.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "player"
            && t.TryGetProperty("controller", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.String && c.GetString() == "you";

    private static System.Text.Json.JsonElement? Rider(System.Text.Json.JsonElement addMana) => addMana.TryGetProperty("rider", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.Object ? r : null;
    internal static string? SpentOn(System.Text.Json.JsonElement addMana) => Rider(addMana) is { } r && r.TryGetProperty("spentOn", out var s) ? s.GetRawText() : null;
    internal static string? Keyword(System.Text.Json.JsonElement addMana) => Rider(addMana) is { } r && r.TryGetProperty("grantKeyword", out var k) && k.ValueKind == System.Text.Json.JsonValueKind.String ? k.GetString() : null;

    /// <summary>The rider's effects as one list for the trigger they become, or null when it has none.</summary>
    internal static AbilityEffect? Of(System.Text.Json.JsonElement addMana)
    {
        if (Rider(addMana) is not { } r || !r.TryGetProperty("effects", out var fx) || Refused(fx) != null) return null;
        var list = fx.EnumerateArray().Select(e => (Node: e.GetProperty("node").GetString()!, N: e.GetProperty(CountOf[e.GetProperty("node").GetString()!]).GetInt32()))
            .Select(x => new AbilityEffect(x.Node switch { "draw" => CardEffect.DrawCards, "gainLife" => CardEffect.GainLife, _ => CardEffect.Scry }, x.N, 0, "", "you", null, "you")).ToImmutableArray();
        return new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: list);
    }

    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["effects"] = CountOf, ["target"] = "you", ["least"] = 1, ["most"] = 3, ["without"] = new[] { "duration", "grantKeyword" } };
}
