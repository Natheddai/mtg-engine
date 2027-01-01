using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>D133 (v0.52, ruling ENGINE-2027-01-01-groups-proliferate-modes; manifest `v06.describedGroups`): one effect on every permanent a card describes ("destroy all white creatures", "attacking creatures
/// get +1/+0"), in every pair of the table below, and the places proliferate and scry were missing. The same road as D127: the table judges, the reducer leaves the effect whole under its mark,
/// <see cref="Lower"/> gives it to the one effect runner, and it is asked last, so an effect an older shape takes keeps that shape and its log (I13).</summary>
internal static class DescribedGroups
{
    internal const string Since = DslVocabulary.Batch20Since, Group = "group", None = "none", You = "you";
    internal sealed record Row(string Node, string[] Kinds, string[] Slots);
    private static readonly string[] Everywhere = { "activated", "spell", "triggered" };
    internal static readonly Row[] Table =
    {
        new("addCounters", Everywhere, new[] { "count", "kind" }),
        new("damage", Everywhere, new[] { "amount" }),
        new("destroy", Everywhere, Array.Empty<string>()),
        new("destroyAll", Everywhere, Array.Empty<string>()), // the same thing, as older files say it
        new("grantKeyword", Everywhere, new[] { "duration", "keyword", "keywords" }),
        new("pump", Everywhere, new[] { "duration", "power", "toughness" }),
        new("tap", Everywhere, Array.Empty<string>()),
        new("untap", Everywhere, Array.Empty<string>()),
    };
    /// <summary>Effects on nothing described, in the ability kinds that lacked them: "proliferate" has no target, "scry" is yours.</summary>
    internal static readonly Row[] Places = { new("proliferate", new[] { "spell", "triggered" }, Array.Empty<string>()), new("scry", new[] { "activated" }, new[] { "count" }) };
    /// <summary>The words of a described target, and `attacking: true`, which means the same as the state.</summary>
    internal static readonly string[] Fields = DescribedTargets.Fields.Append("attacking").OrderBy(f => f, StringComparer.Ordinal).ToArray();
    internal static readonly string[] Controllers = { "any", "opponent", "you" };

    internal static SortedDictionary<string, object> Manifest() => new(StringComparer.Ordinal)
    {
        ["anyOfMemberFields"] = DescribedTargets.MemberFields, ["controllers"] = Controllers, ["counterKinds"] = new[] { "p1p1" }, ["durations"] = new[] { "untilEndOfTurn" },
        ["effects"] = Of(Table), ["fields"] = Fields, ["maxEffects"] = 1, ["mode"] = "each", ["notAmounts"] = new[] { "eventAmount" }, ["notKeywords"] = new[] { "protection" }, ["otherIn"] = new[] { "activated", "triggered" }, ["of"] = "permanent",
        ["places"] = Of(Places), ["readLive"] = GroupRules.Words, ["since"] = Since, ["states"] = DescribedTargets.States, ["zones"] = new[] { "battlefield", "hand" },
    };
    private static SortedDictionary<string, object> Of(Row[] rows) => new(rows.ToDictionary(r => r.Node, r => (object)new SortedDictionary<string, object>(StringComparer.Ordinal) { ["kinds"] = r.Kinds, ["slots"] = r.Slots }), StringComparer.Ordinal);

    private static string? Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    internal static bool IsGroup(JsonElement t) => t.ValueKind == JsonValueKind.Object && Str(t, "of") == "permanent" && Str(t, "mode") == "each";

    /// <summary>"group", "none" (proliferate) or "you" (scry) for an ability's one effect, or null: no row for it here. As <see cref="DescribedTargets.Of"/>, it says which effects are judged here, not what each slot holds.</summary>
    internal static string? Of(string kind, JsonElement effects, JsonElement owner)
    {
        if (effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() != 1 || effects[0].ValueKind != JsonValueKind.Object) return null;
        var e = effects[0];
        if (Str(e, "node") is not { } node) return null;
        bool aimed = e.TryGetProperty("target", out var t); string on;
        if (Table.FirstOrDefault(r => r.Node == node) is { } row && aimed && IsGroup(t))
        {
            if (t.EnumerateObject().Any(p => !Fields.Contains(p.Name)) || !DescribedTargets.Plain(t) || Str(t, "controller") is { } c && !Controllers.Contains(c)) return null;
            if (kind == "spell" && t.TryGetProperty("other", out _)) return null; // "other" is measured from the permanent whose ability it is; a spell's "other creatures" means other than those it named before
            on = Group;
        }
        else if (Places.FirstOrDefault(r => r.Node == node) is { } place && (node == "proliferate" ? !aimed : aimed && ComposedEffects.On(t) == You)) { row = place; on = node == "proliferate" ? None : You; }
        else return null;
        if (!row.Kinds.Contains(kind)) return null;
        foreach (var p in e.EnumerateObject())
            if (!(p.Name is "node" or "target" or DescribedTargets.Mark || row.Slots.Contains(p.Name)) || Str(p.Value, "kind") == "eventAmount") return null;
        if (node == "addCounters" && Str(e, "kind") != "p1p1" || e.TryGetProperty("duration", out _) && Str(e, "duration") != "untilEndOfTurn" || Str(e, "keyword") == "protection") return null;
        if (kind == "activated" && owner.TryGetProperty("zone", out _) && Str(owner, "zone") is not ("battlefield" or "hand")) return null;
        if (kind == "triggered" && (owner.TryGetProperty("delayUntil", out _) || owner.TryGetProperty("trigger", out var tr) && tr.ValueKind == JsonValueKind.Object && tr.TryGetProperty("partner", out _))) return null;
        return on;
    }

    /// <summary>A reduced effect on a group, proliferate or scry, for the one effect runner; null when it is none of them.</summary>
    internal static AbilityEffect? Lower(JsonElement e, out string? why)
    {
        why = null;
        string node = Str(e, "node")!;
        if (node == "proliferate") return new AbilityEffect(CardEffect.Proliferate, 0, 0, "", null, null, "");
        bool group = e.TryGetProperty("target", out var t) && IsGroup(t);
        if (!group && node != "scry") return null;
        int Int(string f) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : 0;
        AbilityEffect On(CardEffect effect, int value = 0) => new(effect, value, 0, "", group ? null : You, null, group ? Group : You, GroupSelector: group ? t.GetRawText() : null);
        if (node is "addCounters" or "damage" or "scry")
        {
            int n = Int(node == "damage" ? "amount" : "count"); var amount = DslLoader.ComputedOfAny(e);
            if (n < 1 && amount == null) { why = $"{node} needs an amount >= 1"; return null; }
            return On(node switch { "damage" => CardEffect.DamageAny, "scry" => CardEffect.Scry, _ => CardEffect.AddCounters }, n) with { Amount = amount, CounterKind = node == "addCounters" ? "p1p1" : null };
        }
        if (node == "grantKeyword")
        {
            var kws = DslLoader.GrantedKeywordsOf(e);
            if (kws is not { Count: > 0 } || kws.Any(k => !DslVocabulary.GrantableKeywords.Contains(k))) { why = "grantKeyword needs known keywords"; return null; }
            return On(CardEffect.GrantKeyword) with { Keyword = kws[0], Keywords = kws.Count > 1 ? kws.ToImmutableArray() : null, Duration = "untilEndOfTurn" };
        }
        return node switch
        {
            "destroy" or "destroyAll" => On(CardEffect.DestroyGroup),
            "tap" => On(CardEffect.TapTarget),
            "untap" => On(CardEffect.UntapGroup),
            _ => On(CardEffect.Pump) with { Power = Int("power"), Toughness = Int("toughness"), PowerAmount = DslLoader.ComputedOf(e, "power"), ToughnessAmount = DslLoader.ComputedOf(e, "toughness"), Duration = "untilEndOfTurn" },
        };
    }

    /// <summary>608.2c: effects side by side on the same group are one sentence about it ("... get +2/+2 and gain flying"): the later ones are about the permanents the first one found.</summary>
    internal static void OneSet(ImmutableArray<AbilityEffect>.Builder list)
    {
        for (int i = 1; i < list.Count; i++)
            if (list[i] is { Word: Group, GroupSelector: { } g } && list[i - 1] is { Word: Group, GroupSelector: { } before } && g == before) { list[i - 1] = list[i - 1] with { SameGroup = true }; list[i] = list[i] with { SameGroup = true }; }
    }
}

/// <summary>D133 (611.2c): "creatures your opponents control can't block this turn" changes no characteristic and no controller, so it isn't about the creatures there as it resolves: it is a rule until the turn ends, and
/// who it covers is read at each declaration (Cosmotronic Wave, Wizards 2018-10-05; Seismic Stomp, 2016-06-08). A continuous effect entry of its own node carries the description and whose "you" it is; no layer reads it.</summary>
internal static class GroupRules
{
    internal const string Node = "groupRule";
    internal static readonly string[] Words = { Keywords.CantAttack, Keywords.CantBeBlocked, Keywords.CantBlock };
    /// <summary>TEST-ONLY ablation: the word is given to the permanents there as it resolves, as before 0.3.97.</summary>
    internal static bool TestLocked;

    /// <summary>Does a rule with this word cover the permanent now?</summary>
    internal static bool Holds(GameObject o, string word, GameState s, CardDatabase cards)
    {
        if (s.ContinuousEffects.IsEmpty) return false;
        if (EffectFacts.ForMany(s) is { } many) { foreach (var e in many.Rules) if (e.Keyword == word && Covers(e, o, s, cards)) return true; return false; }
        foreach (var e in s.ContinuousEffects) if (e.Node == Node && e.Keyword == word && Covers(e, o, s, cards)) return true;
        return false;
    }
    private static bool Covers(ContinuousEffectEntry e, GameObject o, GameState s, CardDatabase cards)
        => Selectors.Matches(EffectHooks.ParseSelectorCached(e.RuleGroup!), Amounts.FullCandidate(o, s, cards), new SelectorContext(e.SourceObjectId, e.RuleBy));
    /// <summary>The rules that cover the permanent, by their words: for the players to see beside its keywords.</summary>
    internal static IEnumerable<string> On(GameObject o, GameState s, CardDatabase cards) => s.ContinuousEffects.IsEmpty ? Array.Empty<string>() : Words.Where(w => Holds(o, w, s, cards));
}
