using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>D132 (v0.51, ruling ENGINE-2027-01-01-effect-lists; manifest `v06.composedEffects`): two or three effects in one spell, triggered or activated ability, when each of them alone is taken
/// in that place and all that choose a target have the same one. Nothing lists the pairs. The table says which effects may stand in such a list and on what; the checker judges by it and by its own
/// verdict on each effect alone, the reducer leaves the selectors whole under <see cref="Mark"/>, and <see cref="Lower"/> gives the list to the one effect runner. The rule is asked last: a list an
/// older rule takes keeps its shape and its log (I13).</summary>
internal static class ComposedEffects
{
    internal const string Since = DslVocabulary.Batch19Since, Mark = "composed";
    internal const int MinEffects = 2, MaxEffects = 3, MinInMode = 1; // D134: a mode is always a list, of one effect too

    // What an effect is about: one chosen target (the first four), or something nobody chooses.
    internal const string Permanent = "permanent", Player = "player", Any = "any", Spell = "spell", Self = "self", TriggerObject = "triggerObject", You = "you", EachOpponent = "eachOpponent", EachPlayer = "eachPlayer", Group = "group";
    internal static readonly string[] Chosen = { Any, Permanent, Player, Spell };

    internal sealed record Row(string Node, string[] On, string[] Slots, string[]? Kinds = null, string Target = "target", string[]? Later = null, string[]? LaterSlots = null, string? RowSince = null); // Later: what it is about from v0.52 on (D133); LaterSlots: what it may say from v0.53 on (D134); RowSince: the whole row is that new; Target "": it has none
    private static readonly string[] Permanents = { Permanent, Self, TriggerObject, Group }, Yours = { You }, Groups = { Group };
    internal static readonly Row[] Table =
    {
        new("addCounters", Permanents, new[] { "count", "kind" }),
        new("addMana", Yours, new[] { "amount", "color" }),
        new("attach", new[] { Permanent }, new[] { "attachment" }, new[] { "triggered" }, "to"),
        new("counter", new[] { Spell }, Array.Empty<string>(), new[] { "spell" }),
        new("createToken", Yours, new[] { "colors", "count", "keywords", "name", "power", "predefined", "subtypes", "tapped", "toughness", "types", "abilities" }.OrderBy(x => x, StringComparer.Ordinal).ToArray(), LaterSlots: new[] { "abilities" }), // a Clue or a Food, as a card says it
        new("damage", new[] { Any, Permanent, Player, Self, You, EachOpponent, EachPlayer, Group }, new[] { "amount" }),
        new("destroy", new[] { Permanent, Group }, Array.Empty<string>(), Later: Groups),
        new("destroyAll", Groups, Array.Empty<string>(), Later: Groups),
        new("discard", Yours, new[] { "count" }),
        new("draw", Yours, new[] { "count" }),
        new("gainLife", Yours, new[] { "amount" }),
        new("grantKeyword", Permanents, new[] { "duration", "keyword", "keywords" }),
        new("loseLife", new[] { Player, You, EachOpponent, EachPlayer }, new[] { "amount" }),
        new("moveZone", new[] { Permanent }, new[] { "destination", "until" }),
        new("proliferate", Yours, Array.Empty<string>(), Target: "", Later: Yours),
        new("pump", Permanents, new[] { "duration", "power", "toughness" }),
        new("scry", Yours, new[] { "count" }),
        new("search", Yours, new[] { "anyNumber", "count", "destination", "destinations", "filter", "reveal", "shuffle", "upTo" }, new[] { "spell" }, "", RowSince: ModesShape.EffectsSince), // D134
        new("tap", new[] { Permanent, Self, Group }, Array.Empty<string>(), Later: Groups),
        new("untap", new[] { Permanent, Self, TriggerObject, Group }, Array.Empty<string>(), Later: Groups),
    };
    /// <summary>Effects an ability kind takes in such a list and not alone: "Draw a card, then discard a card" (701.9a).</summary>
    internal static readonly SortedDictionary<string, string[]> OnlyInList = new(StringComparer.Ordinal) { ["activated"] = new[] { "discard" } };
    /// <summary>605.1a: an activated list that adds mana must move a card from a library too, so that it is never a mana ability (those keep their older shapes).</summary>
    internal const string WithMana = "draw";
    internal const string TwoTargets = "effects of one ability with two different targets not implemented";

    internal static SortedDictionary<string, object> Manifest() => new(StringComparer.Ordinal)
    {
        ["activatedManaNeeds"] = WithMana, ["chosen"] = Chosen, ["destinations"] = DescribedTargets.Destinations, ["durations"] = new[] { "untilEndOfTurn" }, ["eachAlone"] = true,
        ["effects"] = new SortedDictionary<string, object>(Table.ToDictionary(r => r.Node, r => (object)new SortedDictionary<string, object>(StringComparer.Ordinal) { ["kinds"] = r.Kinds ?? new[] { "activated", "spell", "triggered" }, ["on"] = r.On, ["onSince"] = (r.Later ?? Array.Empty<string>()).ToDictionary(w => w, _ => DescribedGroups.Since), ["slots"] = r.Slots, ["slotsSince"] = (r.LaterSlots ?? Array.Empty<string>()).ToDictionary(w => w, _ => ModesShape.EffectsSince), ["targetSlot"] = r.Target, ["since"] = r.RowSince ?? Since }), StringComparer.Ordinal),
        ["maxEffects"] = MaxEffects, ["minEffects"] = MinEffects, ["minEffectsInMode"] = MinInMode, ["notAmounts"] = new[] { "eventAmount" }, ["onlyInList"] = OnlyInList, ["otherBesideTarget"] = false, ["sameGroupApart"] = false, ["sameTarget"] = true, ["since"] = Since,
        ["triggerWithout"] = new[] { "delayUntil", "partner" },
    };

    private static string? Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>What a selector is about, one of the words above; null: nothing a list takes.</summary>
    internal static string? On(JsonElement t)
    {
        if (t.ValueKind != JsonValueKind.Object) return null;
        int n = t.EnumerateObject().Count(); string? of = Str(t, "of"), mode = Str(t, "mode"), ctl = Str(t, "controller");
        if (t.TryGetProperty("self", out var sv)) return n == 1 && sv.ValueKind == JsonValueKind.True ? Self : null;
        if (t.TryGetProperty("quantity", out _)) return null;
        if (mode == "target") return of switch { "permanent" => t.TryGetProperty("zone", out _) ? null : Permanent, "player" => Player, "any" => Any, "spell" => Spell, _ => null };
        if (of == "permanent") return mode == "each" ? Group : n == 2 && Str(t, "ref") == "triggerObject" ? TriggerObject : null;
        if (of != "player") return null;
        return mode == null ? n == 2 && ctl == "you" ? You : null : mode != "each" ? null : n == 2 ? EachPlayer : n == 3 && ctl == "opponent" ? EachOpponent : null;
    }

    /// <summary>Does the table take these effects together, and is the target one? <paramref name="apart"/>: it would, but for two different targets. Whether each alone is taken is the checker's.</summary>
    internal static bool Takes(string kind, JsonElement effects, JsonElement owner, int least, bool later, bool latest, out string? apart)
    {
        apart = null;
        if (effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() < least || effects.GetArrayLength() > MaxEffects) return false;
        if (kind == "triggered" && (owner.TryGetProperty("delayUntil", out _) || owner.TryGetProperty("trigger", out var tr) && tr.ValueKind == JsonValueKind.Object && tr.TryGetProperty("partner", out _))) return false;
        bool mana = false, library = false; JsonNode? target = null; bool two = false, others = false; var groups = new List<string>();
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || Str(e, "node") is not { } node || RowOf(node) is not { } row || row.Kinds?.Contains(kind) == false || row.RowSince != null && !latest) return false;
            if (About(e, row) is not { } on || !row.On.Contains(on) || !later && row.Later?.Contains(on) == true) return false;
            foreach (var p in e.EnumerateObject())
                if (!(p.Name is "node" or Mark || p.Name == row.Target || row.Slots.Contains(p.Name) && (latest || row.LaterSlots?.Contains(p.Name) != true)) || Str(p.Value, "kind") == "eventAmount") return false;
            if (e.TryGetProperty("duration", out _) && Str(e, "duration") != "untilEndOfTurn" || Str(e, "keyword") == "protection") return false;
            if (node == "moveZone" && !DescribedTargets.Destinations.Contains(Str(e, "destination"))) return false;
            if (node == "attach" && !(e.TryGetProperty("attachment", out var at) && On(at) == Self)) return false;
            mana |= node == "addMana"; library |= node == WithMana;
            if (on != Group) groups.Add(""); else { string g = e.GetProperty("target").GetRawText(); if (groups.Count > 0 && groups[^1] != g && groups.Contains(g)) return false; groups.Add(g); others |= e.GetProperty("target").TryGetProperty("other", out _); } // the same group again after something else: one sentence or two? Not guessed
            if (!Chosen.Contains(on)) continue;
            var said = JsonNode.Parse(e.GetProperty(row.Target).GetRawText())!;
            two |= target != null && !JsonNode.DeepEquals(target, said); target ??= said;
        }
        if (others && target != null && On(JsonSerializer.SerializeToElement(target)) == Permanent) return false; // "target creature ... Other creatures you control ...": other than the target, or than the source? Not guessed
        if (mana && !library && kind == "activated") return false;
        if (kind == "spell" && target == null && Str(owner, "targets") is not (null or "none")) return false;
        apart = two ? TwoTargets : null;
        return apart == null;
    }
    /// <summary>What the effect is about, or null. An effect without a target slot is yours.</summary>
    internal static string? About(JsonElement e, Row row) => row.Target == "" ? e.TryGetProperty("target", out _) ? null : You : e.TryGetProperty(row.Target, out var t) ? On(t) : null;
    internal static Row? RowOf(string node) => Table.FirstOrDefault(r => r.Node == node);

    /// <summary>This one effect as the ability's only one: what "alone" is judged on. A spell's effect that chooses nothing stands in a spell without targets.</summary>
    internal static JsonElement Alone(JsonElement effect, string kind, JsonElement owner)
    {
        var o = JsonNode.Parse(owner.GetRawText())!.AsObject();
        o["effects"] = new JsonArray(JsonNode.Parse(effect.GetRawText()));
        if (kind == "spell" && !(About(effect, RowOf(Str(effect, "node")!)!) is { } on && Chosen.Contains(on))) o["targets"] = "none";
        return JsonSerializer.SerializeToElement(o);
    }

    internal static bool Marked(JsonElement effects) => effects.ValueKind == JsonValueKind.Array && effects.GetArrayLength() > 0
        && effects.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(Mark, out var m) && m.ValueKind == JsonValueKind.True);

    /// <summary>A reduced, marked list for the one effect runner. Each effect is what the same effect alone does: the one effect on a permanent is D127's.</summary>
    internal static ImmutableArray<AbilityEffect>? Lower(JsonElement effects, string cardId, string oracleId, List<CardDefinition>? extra, out string? why)
    {
        why = null;
        var list = ImmutableArray.CreateBuilder<AbilityEffect>();
        foreach (var e in effects.EnumerateArray())
        {
            string node = Str(e, "node")!; var row = RowOf(node)!;
            if (node == "search")
            {
                if (!DslLoader.TrySearchSpec(e, out var spec, out why)) return null;
                list.Add(new AbilityEffect(CardEffect.Search, 0, 0, "", You, null, "", Search: spec)); continue; // 701.23: as an activated ability's own search
            }
            if (row.Target == "" || On(e.GetProperty(row.Target)) == Group && (node != "addCounters" || Str(e, "kind") == "p1p1")) // D133
            {
                if (DescribedGroups.Lower(e, out why) is not { } group) return null;
                list.Add(group); continue;
            }
            var t = e.GetProperty(row.Target); string on = On(t)!, raw = t.GetRawText();
            bool about = on is Permanent or Self && DescribedTargets.Table.Any(r => r.Node == node) && (node != "addCounters" || Str(e, "kind") == "p1p1");
            if (about)
            {
                if (DescribedTargets.Lower(e, out why) is not { } said) return null;
                list.AddRange(said); continue;
            }
            int Int(string f, int dflt = 0) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : dflt;
            var amount = DslLoader.ComputedOfAny(e);
            bool chosen = Chosen.Contains(on);
            AbilityEffect Of(CardEffect effect, int value = 0) => new(effect, value, chosen ? 1 : 0,
                !chosen ? "" : on == Player && Str(t, "controller") == "opponent" ? "opponent" : on, on is You or EachOpponent or EachPlayer ? on : null, null,
                chosen ? "target" : on, TargetQuality: on == Permanent ? raw : null, Amount: amount, GroupSelector: on == Group ? raw : null);
            int many = node is "draw" or "discard" or "scry" or "createToken" or "addCounters" ? Int("count", node == "addCounters" ? 0 : 1) : Int("amount", node == "addMana" ? 1 : 0);
            if (node is "draw" or "discard" or "scry" or "createToken" or "addCounters" or "damage" or "gainLife" or "loseLife" or "addMana" && many < 1 && amount == null) { why = $"{node} needs an amount >= 1"; return null; }
            string? token = null;
            if (node == "createToken" && (extra == null || !DslLoader.TryTokenDef(e, cardId, oracleId, extra, out token, out why))) { why ??= "createToken: no token registry"; return null; }
            ManaColor? color = null;
            if (node == "addMana") { color = DslLoader.ColorOf(Str(e, "color") ?? ""); if (color == null) { why = "addMana in a list needs one color"; return null; } }
            var kws = node == "grantKeyword" ? DslLoader.GrantedKeywordsOf(e) : null;
            if (node == "grantKeyword" && kws is not { Count: > 0 }) { why = "grantKeyword needs known keywords"; return null; }
            list.Add(node switch
            {
                "addCounters" => Of(CardEffect.AddCounters, many) with { CounterKind = Str(e, "kind") },
                "addMana" => Of(CardEffect.AddMana, many) with { Color = color },
                "attach" => Of(CardEffect.Attach),
                "counter" => Of(CardEffect.CounterTargetSpell),
                "createToken" => Of(CardEffect.CreateToken, many) with { TokenId = token, Tapped = DslLoader.EffectFlag(e, "tapped") },
                "damage" => Of(CardEffect.DamageAny, many),
                "discard" => Of(CardEffect.Discard, many),
                "draw" => Of(CardEffect.DrawCards, many),
                "gainLife" => Of(CardEffect.GainLife, many),
                "grantKeyword" => Of(CardEffect.GrantKeyword) with { Keyword = kws![0], Keywords = kws.Count > 1 ? kws.ToImmutableArray() : null, Duration = "untilEndOfTurn" },
                "loseLife" => Of(CardEffect.LoseLife, many),
                "pump" => Of(CardEffect.Pump) with { Power = Int("power"), Toughness = Int("toughness"), PowerAmount = DslLoader.ComputedOf(e, "power"), ToughnessAmount = DslLoader.ComputedOf(e, "toughness"), Duration = "untilEndOfTurn" },
                "scry" => Of(CardEffect.Scry, many),
                "untap" => Of(CardEffect.UntapTarget),
                _ => throw new InvalidOperationException($"composed effect '{node}' on '{on}' has no lowering"),
            });
        }
        DescribedGroups.OneSet(list);
        return list.ToImmutable();
    }
    /// <summary>The list's one target, as the first effect that chooses one says it: its description (a trigger's target, 603.3d), and its effect.</summary>
    internal static (string Said, AbilityEffect Effect)? TargetOf(JsonElement effects, ImmutableArray<AbilityEffect> list)
    {
        foreach (var e in effects.EnumerateArray())
            if (RowOf(Str(e, "node")!) is { } row && Chosen.Contains(About(e, row))) return (e.GetProperty(row.Target).GetRawText(), list.First(x => x.TargetsRequired > 0));
        return null;
    }
    /// <summary>TEST-ONLY ablation: the target is checked again before each later effect (it is checked once, as the ability begins to resolve: 608.2b).</summary>
    internal static bool TestChecksAgain;
}
