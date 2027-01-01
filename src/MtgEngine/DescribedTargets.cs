using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>D127 (v0.50, ruling ENGINE-2027-01-01-one-effect-any-permanent; manifest `v06.describedTargets`): one effect on one permanent, for every pair of the table below: a target
/// said by any words of the selector ("target attacking creature with flying"), or the ability's own permanent. One table says what may stand where; the checker judges by it, the
/// reducer leaves such an effect whole under <see cref="Mark"/>, and <see cref="Lower"/> gives it to the one effect runner. An effect an older shape already takes keeps that shape, so
/// every older file, and its log, is as it was (I13).</summary>
internal static class DescribedTargets
{
    internal const string Since = DslVocabulary.Batch18Since, Mark = "described", Target = "target", Self = "self";

    /// <summary>One effect: the ability kinds where it takes a target, those where it takes its own permanent, and the slots it may say beside `target`.</summary>
    internal sealed record Row(string Node, string[] Targets, string[] Own, string[] Slots);
    private static readonly string[] Everywhere = { "activated", "spell", "triggered" }, Abilities = { "activated", "triggered" };
    internal static readonly Row[] Table =
    {
        new("addCounters", Everywhere, Abilities, new[] { "count", "kind" }),
        new("damage", Everywhere, Abilities, new[] { "amount" }),
        new("destroy", Everywhere, Abilities, Array.Empty<string>()),
        new("grantKeyword", Everywhere, Abilities, new[] { "duration", "keyword", "keywords" }),
        new("moveZone", Everywhere, new[] { "activated" }, new[] { "destination", "until" }), // a trigger that moves its own permanent may have seen it leave (400.7e): not here
        new("pump", Everywhere, Abilities, new[] { "duration", "power", "toughness" }),
        new("tap", Everywhere, Abilities, Array.Empty<string>()),
        new("untap", Everywhere, Abilities, Array.Empty<string>()),
    };

    /// <summary>The words a target may be described by: every selector field known at position `target`, but for those that point at something (`ref`, `relation`, `self`), look in
    /// another zone or count targets (DescribedTargetTests holds the two lists equal).</summary>
    internal static readonly string[] Fields = { "anyKeywords", "anyOf", "anySubtypes", "anyTypes", "attachedBy", "attackedThisTurn", "colors", "commander", "controller", "mode", "notColors", "notKeywords",
        "notSubtypes", "notSupertypes", "notTypes", "of", "other", "state", "stats", "subtypes", "supertypes", "token", "types" };
    internal static readonly string[] NotHere = { "attacking", "quantity", "ref", "relation", "self", "zone" };
    internal static readonly string[] States = { "attacking", "blocking", "tapped", "untapped" };
    /// <summary>Words a member of `anyOf` may use here and nowhere else ("artifact, enchantment, or creature with flying").</summary>
    internal static readonly string[] MemberFields = { "anyKeywords", "notKeywords" };
    internal static readonly string[] Destinations = { "exile", "hand" };

    internal static SortedDictionary<string, object> Manifest() => new(StringComparer.Ordinal)
    {
        ["anyOfMemberFields"] = MemberFields, ["counterKinds"] = new[] { "p1p1" }, ["destinations"] = Destinations, ["durations"] = new[] { "untilEndOfTurn" },
        ["effects"] = new SortedDictionary<string, object>(Table.ToDictionary(r => r.Node, r => (object)new SortedDictionary<string, object>(StringComparer.Ordinal) { ["self"] = r.Own, ["slots"] = r.Slots, ["target"] = r.Targets }), StringComparer.Ordinal),
        ["fields"] = Fields, ["mode"] = "target", ["notAmounts"] = new[] { "eventAmount" }, ["notKeywords"] = new[] { "protection" }, ["of"] = "permanent", ["onlyHere"] = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["activated.grantKeyword"] = new[] { "keywords" } }, ["optional"] = new[] { "triggered" },
        ["maxEffects"] = 1, ["since"] = Since, ["states"] = States, ["until"] = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["destination"] = "exile", ["kinds"] = new[] { "triggered" }, ["values"] = new[] { "sourceLeaves" } },
        ["zones"] = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["self"] = new[] { "battlefield" }, ["target"] = new[] { "battlefield", "hand" } },
    };

    private static string? Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>The table's word ("target" or "self") for an ability's effects, or null: the table has no row for them. Says only which effects are judged here; what each slot and each
    /// selector field holds is the checker's ordinary walk.</summary>
    internal static string? Of(string kind, JsonElement effects, JsonElement owner)
    {
        if (effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() != 1 || effects[0].ValueKind != JsonValueKind.Object) return null;
        var e = effects[0];
        if (Str(e, "node") is not { } node || Table.FirstOrDefault(r => r.Node == node) is not { } row || !e.TryGetProperty("target", out var t) || t.ValueKind != JsonValueKind.Object) return null;
        bool self = t.EnumerateObject().Count() == 1 && t.TryGetProperty("self", out var sv) && sv.ValueKind == JsonValueKind.True;
        if (!(self ? row.Own : row.Targets).Contains(kind)) return null;
        if (!self && (Str(t, "of") != "permanent" || Str(t, "mode") != "target" || t.EnumerateObject().Any(p => !Fields.Contains(p.Name)) || !Plain(t))) return null;
        foreach (var p in e.EnumerateObject())
            if (!(p.Name is "node" or "target" or Mark || row.Slots.Contains(p.Name) || p.Name == "optional" && kind == "triggered")) return null;
            else if (Str(p.Value, "kind") == "eventAmount") return null;
        if (node == "addCounters" && Str(e, "kind") != "p1p1" || e.TryGetProperty("duration", out _) && Str(e, "duration") != "untilEndOfTurn" || Str(e, "keyword") == "protection") return null;
        if (node == "moveZone" && (!Destinations.Contains(Str(e, "destination")) || e.TryGetProperty("until", out _) && (Str(e, "until") != "sourceLeaves" || kind != "triggered" || Str(e, "destination") != "exile"))) return null;
        if (kind == "activated" && owner.TryGetProperty("zone", out _) && !(Str(owner, "zone") == "battlefield" || Str(owner, "zone") == "hand" && !self)) return null;
        // 603.7: a delayed ability, and one about "that creature" (a partner), keep their own shapes
        if (kind == "triggered" && (owner.TryGetProperty("delayUntil", out _) || owner.TryGetProperty("trigger", out var tr) && tr.ValueKind == JsonValueKind.Object && tr.TryGetProperty("partner", out _))) return null;
        return self ? Self : Target;
    }
    /// <summary>No reference to a choice ({"chosen": ...}), and only states that are read from the permanent itself; in the members of `anyOf` too.</summary>
    internal static bool Plain(JsonElement t) => t.EnumerateObject().All(p => p.Value.ValueKind != JsonValueKind.Array || p.Value.EnumerateArray().All(x =>
        p.Name switch { "anyOf" => x.ValueKind == JsonValueKind.Object && Plain(x), "state" => x.ValueKind == JsonValueKind.String && States.Contains(x.GetString()), "stats" => true, _ => x.ValueKind == JsonValueKind.String }));

    /// <summary>A spell's `targets` word says no more than its effect's target does: each of the word's own fields stands in the description too ("targetCreature" for a tapped creature).</summary>
    internal static bool WordFits(string? word, JsonElement target)
    {
        if (word == null || !V06Tables.Default.Shorthands["target"].TryGetValue(word, out var json)) return false;
        var w = JsonNode.Parse(json)!.AsObject(); var t = JsonNode.Parse(target.GetRawText())!.AsObject();
        return (string?)w["mode"] == "target" && (string?)w["of"] == "permanent" && w.All(p => JsonNode.DeepEquals(p.Value, t[p.Key]));
    }

    internal static bool Marked(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(Mark, out var m) && m.ValueKind == JsonValueKind.True;
    internal static bool MarkedList(JsonElement effects) => effects.ValueKind == JsonValueKind.Array && effects.GetArrayLength() == 1 && Marked(effects[0]);

    /// <summary>A reduced, marked effect for the one effect runner. `until ~ leaves the battlefield` (610.3) is the exile and the link that returns the card, as for Banishing Light.</summary>
    internal static ImmutableArray<AbilityEffect>? Lower(JsonElement e, out string? why)
    {
        if (DescribedGroups.Lower(e, out why) is { } group) return ImmutableArray.Create(group); // D133
        if (why != null) return null;
        int Int(string f) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : 0;
        bool self = e.GetProperty("target").TryGetProperty("self", out _), optional = DslLoader.EffectFlag(e, "optional");
        string node = Str(e, "node")!, word = self ? Self : Target;
        AbilityEffect On(CardEffect effect, int value = 0) => new(effect, value, self ? 0 : 1, self ? "" : "permanent", null, null, word, TargetQuality: self ? null : e.GetProperty("target").GetRawText(), Optional: optional);
        if (node is "addCounters" or "damage")
        {
            int n = Int(node == "damage" ? "amount" : "count"); var amount = DslLoader.ComputedOfAny(e);
            if (n < 1 && amount == null) { why = $"{node} needs an amount >= 1"; return null; }
            return ImmutableArray.Create(On(node == "damage" ? CardEffect.DamageAny : CardEffect.AddCounters, n) with { Amount = amount, CounterKind = node == "damage" ? null : "p1p1" });
        }
        if (node == "grantKeyword")
        {
            var kws = DslLoader.GrantedKeywordsOf(e);
            if (kws is not { Count: > 0 } || kws.Any(k => !DslVocabulary.GrantableKeywords.Contains(k))) { why = "grantKeyword needs known keywords"; return null; }
            return ImmutableArray.Create(On(CardEffect.GrantKeyword) with { Keyword = kws[0], Keywords = kws.Count > 1 ? kws.ToImmutableArray() : null, Duration = "untilEndOfTurn" });
        }
        if (node == "moveZone" && e.TryGetProperty("until", out _))
            return ImmutableArray.Create(On(CardEffect.MoveZoneTo) with { Word = ZoneReturnWords.ExileUntil, Destination = Zone.Exile },
                new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.MovedByPreviousEffect, Destination: Zone.Battlefield, Under: "owner", Until: "sourceLeaves", IfYouDid: optional));
        return ImmutableArray.Create(node switch
        {
            "destroy" => On(CardEffect.DestroyTargetCreature),
            "tap" => On(CardEffect.TapTarget),
            "untap" => On(CardEffect.UntapTarget),
            "moveZone" => On(CardEffect.MoveZoneTo) with { Destination = Str(e, "destination") == "hand" ? Zone.Hand : Zone.Exile },
            _ => On(CardEffect.Pump) with { Power = Int("power"), Toughness = Int("toughness"), PowerAmount = DslLoader.ComputedOf(e, "power"), ToughnessAmount = DslLoader.ComputedOf(e, "toughness"), Duration = "untilEndOfTurn" },
        });
    }

    /// <summary>The effects that act on a target and, here, on the ability's own permanent: it is then their target in all but name, if it is still there (400.7).</summary>
    internal static bool OnItself(AbilityEffect e) => e.Word == Self && e.Effect is CardEffect.DamageAny or CardEffect.DestroyTargetCreature or CardEffect.MoveZoneTo or CardEffect.TapTarget or CardEffect.UntapTarget;
}
