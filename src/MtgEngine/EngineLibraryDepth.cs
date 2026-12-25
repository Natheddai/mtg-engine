// "Put target [permanent] into its owner's library just beneath the top X cards, where X is the result" and the cost "exile this" (0.3.75, schema v0.46, DECISIONS D109; ruling
// ENGINE-2026-12-25-classes-dice-sagas, row 3): Underdark Rift.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>A listed shape (manifest `abilityShapes`) judged and lowered whole: a roll, then the move of the ability's one target. The place is stated on the move event, after every replacement
/// (ObjectMovedZoneEvent.LibraryBeneath): that many cards stay above it, and with fewer in the library it goes to the bottom (401.7; Wizards 2021-07-23).</summary>
internal static class LibraryDepth
{
    internal const string Since = DslVocabulary.Batch14Since, ShapeName = "rollThenPutBeneath", ExileCost = "exile";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "activated", Since, JsonDocument.Parse("[{\"node\":\"rollDice\",\"sides\":\"$die\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}},{\"node\":\"moveZone\",\"destination\":\"library\",\"beneath\":{\"kind\":\"diceResult\"},"
        + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":\"" + UpToOne.TypesToken + "\"}}]").RootElement.Clone());
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name != ShapeName ? null : ImmutableArray.Create(
        new AbilityEffect(CardEffect.RollDice, 1, 0, "", "you", null, "you", Sides: ef[0].GetProperty("sides").GetInt32()),
        new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, "target", Destination: Zone.Library, Amount: new ComputedAmount("diceResult"),
            TargetQuality: "{\"anyTypes\":" + ef[1].GetProperty("target").GetProperty("anyTypes").GetRawText() + ",\"of\":\"permanent\"}"));
    internal static string? Text(AbilityEffect e) => e is { Effect: CardEffect.MoveZoneTo, Destination: Zone.Library, TargetQuality: { } q }
        ? $"put target {OrList(EffectHooks.ParseSelectorCached(q).AnyTypes.Select(t => t.ToLowerInvariant()).ToList())} into its owner's library just beneath the top X cards of that library, where X is the result" : null;
    private static string OrList(List<string> l) => l.Count < 3 ? string.Join(" or ", l) : string.Join(", ", l.Take(l.Count - 1)) + ", or " + l[^1];

    /// <summary>TEST-ONLY ablation (LibraryDepthTests): the card goes on top.</summary>
    internal static bool TestOnTop { get; set; }

    /// <summary>The cost "exile this [permanent]" (118, 406): the ability's own source, from the battlefield, and not in a mana ability (manifest `v06.exileSelfCost`). Why an activated ability with it is
    /// refused, or null.</summary>
    internal static string? CostRefusal(JsonElement ability)
    {
        static string? S(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
        bool has = ability.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array && cs.EnumerateArray().Any(c => S(c, "cost") == ExileCost);
        if (!has) return null;
        return ability.TryGetProperty("zone", out _) || ability.TryGetProperty("effects", out var es) && es.ValueKind == JsonValueKind.Array && es.EnumerateArray().Any(e => S(e, "node") is string n && V06Tables.SacrificeChosenNotWithEffects.Contains(n))
            ? "the cost \"exile this\" in a mana ability, or from another zone than the battlefield, not implemented" : null;
    }
    internal static object CostManifest => new Dictionary<string, object> { ["since"] = Since, ["cost"] = ExileCost, ["notWithFields"] = new[] { "zone" }, ["notWithEffects"] = V06Tables.SacrificeChosenNotWithEffects };
}
