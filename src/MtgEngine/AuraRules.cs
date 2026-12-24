// Auras (0.3.64, schema v0.43, ruling ENGINE-2026-12-24-auras, DECISIONS D98): the shape the loader judges whole. The rules half is
// EngineAura.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>702.5a, 303.4: "Enchant [quality]" is the keyword ability `enchant` with a `selector`. An Aura has exactly one, and only an
/// Aura has one. Anything else an Aura could print is refused by name (manifest `enchant`).</summary>
public static class AuraRules
{
    public const string Since = DslVocabulary.Batch11Since;
    public const string Subtype = "Aura";
    /// <summary>The key of the reduced card that holds the enchant selector (JSON), read by the loader into CardDefinition.EnchantSelector.</summary>
    internal const string CardKey = "enchantSelector";
    /// <summary>Subtypes of <see cref="V06Tables.UnimplementedSubtypes"/> that load from a MINOR.</summary>
    internal static Dictionary<string, string> SubtypesSince => new() { [Subtype] = Since };
    internal const string FaceRefused = "an Aura as a face of a double-faced card not implemented";

    internal static Dictionary<string, object> Manifest => new()
    {
        ["since"] = Since, ["keyword"] = "enchant", ["field"] = "selector", ["subtype"] = Subtype, ["type"] = "Enchantment", ["of"] = "permanent", ["maxPerCard"] = 1,
        ["notWithTypes"] = new[] { "Creature" }, ["notWithLayouts"] = new[] { "adventure", "dfc" }, ["withoutFields"] = new[] { "costs" }, ["ownAbilitiesOnly"] = true,
        ["hostTypesChange"] = new Dictionary<string, object> { ["static"] = "changeTypes", ["needsType"] = "Creature" },
        ["notMadeBy"] = new Dictionary<string, object> { ["createToken"] = "subtypes", ["changeTypes"] = "addSubtypes" },
    };

    internal static bool IsEnchant(JsonObject a) => (string?)a["kind"] == "keyword" && (string?)a["keyword"] == "enchant" && a["selector"] != null;
    private static string? S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Lists(JsonElement e, string k, string value) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
        && v.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == value);
    private static bool IsKeyword(JsonElement a) => S(a, "kind") == "keyword";
    private static List<JsonElement> Own(JsonElement card) => card.ValueKind == JsonValueKind.Object && card.TryGetProperty("abilities", out var abs) && abs.ValueKind == JsonValueKind.Array
        ? abs.EnumerateArray().Where(a => IsKeyword(a) && S(a, "keyword") == "enchant").ToList() : new();
    internal static bool HasEnchant(JsonElement card) => Own(card).Count > 0;

    private static IEnumerable<JsonElement> Objects(JsonElement x)
    {
        if (x.ValueKind == JsonValueKind.Array) { foreach (var e in x.EnumerateArray()) foreach (var o in Objects(e)) yield return o; yield break; }
        if (x.ValueKind != JsonValueKind.Object) yield break;
        yield return x;
        foreach (var p in x.EnumerateObject()) foreach (var o in Objects(p.Value)) yield return o;
    }

    /// <summary>Every reason this card is not an Aura the engine can run (or not an Aura and yet written like one).</summary>
    internal static IEnumerable<(string Cause, string Why)> Refusals(JsonElement card)
    {
        var own = Own(card);
        bool aura = Lists(card, "types", "Enchantment") && Lists(card, "subtypes", Subtype);
        int all = 0;
        foreach (var o in Objects(card))
        {
            if (IsKeyword(o))
            {
                bool enchant = S(o, "keyword") == "enchant";
                if (enchant) all++;
                if (enchant != o.TryGetProperty("selector", out _)) yield return (RejectionCauses.Slot, enchant ? "enchant needs 'selector' (702.5a)" : "'selector' belongs to enchant only (702.5a)");
                if (enchant && o.TryGetProperty("costs", out _)) yield return (RejectionCauses.Slot, "enchant takes no 'costs'");
            }
            if (S(o, "node") == "createToken" && Lists(o, "subtypes", Subtype)) yield return (RejectionCauses.Unimplemented, "an Aura token not implemented (303.4g)");
            if (S(o, "static") == "changeTypes" && Lists(o, "addSubtypes", Subtype)) yield return (RejectionCauses.Unimplemented, "making a permanent an Aura not implemented");
        }
        if (all > own.Count) yield return (RejectionCauses.Unimplemented, "enchant on anything but the card itself (a granted ability, a token) not implemented");
        if (own.Count > 0 && !aura) yield return (RejectionCauses.Constraint, "enchant needs the type Enchantment and the subtype Aura (303.4)");
        if (own.Count == 0 && aura) yield return (RejectionCauses.Constraint, "an Aura needs an enchant ability (303.4a)");
        if (own.Count > 1) yield return (RejectionCauses.Unimplemented, "more than one enchant ability not implemented (702.5e)");
        if (!aura) yield break;
        if (Lists(card, "types", "Creature")) yield return (RejectionCauses.Unimplemented, "an Aura that is also a creature not implemented (303.4d)");
        if (S(card, "layout") == DslVocabulary.AdventureLayout) yield return (RejectionCauses.Unimplemented, "an Aura with an Adventure not implemented");
        foreach (var e in own)
        {
            if (!e.TryGetProperty("selector", out var sel) || sel.ValueKind != JsonValueKind.Object) continue;
            if (S(sel, "of") != "permanent") yield return (RejectionCauses.Unimplemented, "enchant anything but a permanent (a player, a card in a graveyard) not implemented (303.4a)");
            // 613: the engine reads the host's types while it works out types (layer 4), so "enchanted [thing] is a [type]" keeps the creature-only reading.
            if (!Lists(sel, "types", "Creature") && card.TryGetProperty("abilities", out var abs)
                && abs.EnumerateArray().Any(a => S(a, "static") == "changeTypes" && a.TryGetProperty("affected", out var af) && S(af, "relation") == "host"))
                yield return (RejectionCauses.Unimplemented, "changing the types of an enchanted noncreature permanent not implemented");
        }
    }
}
