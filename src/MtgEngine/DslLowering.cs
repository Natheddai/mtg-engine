// Lowering (slice A2, engine 0.3.0): a v0.1-v0.5 card is rewritten into v0.6 and loaded through the v0.6 path (check, reduce,
// parse). Pre-0.6 words become their selectors through the `v06.selector.shorthands` table; `trigger.scope` becomes
// `trigger.source`; static `target` becomes `affected`; the v0.5 `controls`/`permanent` condition becomes a selector condition;
// keyword spellings are normalised; the `pump` static alias becomes `modifyPT`; effect fields with no v0.6 slot (never read
// before 0.6, e.g. addMana `amount`) are dropped and, unless an identity (addMana amount 1), make the loader reject the card by
// name (T1, ruling 8f3814e); enum fields holding JSON null (read as absent before 0.6) are dropped. Total: a shape it does not recognise is copied unchanged and the checker rejects it. Design note:
// docs/walkthroughs/2026-11-14-a2-selectors-note.md §3. An independent test-only translator (V06LoweringTests) cross-checks it.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

public static class DslLowering
{
    private static JsonNode? Sel(string position, JsonNode? word)
    {
        if (word is JsonValue v && v.TryGetValue<string>(out var w)
            && V06Tables.Default.Shorthands.TryGetValue(position, out var m) && m.TryGetValue(w, out var json)
            && !V06Tables.V06OnlyShorthands.Contains((position, w))) // AE: v0.6-only words are not v0.5 vocabulary
            return JsonNode.Parse(json);
        return word?.DeepClone(); // not a known word: left for the checker to reject
    }

    private static bool IsStr(JsonNode? n, string want) => n is JsonValue v && v.TryGetValue<string>(out var s) && s == want;

    private static JsonNode? Cond(JsonNode? c, List<string> dropped)
    {
        if (c is JsonObject o && IsStr(o["condition"], "controls") && o["permanent"] is JsonValue p && p.TryGetValue<string>(out var def))
        {
            foreach (var k in o.Select(kv => kv.Key)) if (k != "condition" && k != "permanent") dropped.Add("controls." + k); // T1
            return new JsonObject { ["condition"] = "controls", ["selector"] = new JsonObject { ["of"] = "permanent", ["definition"] = def } };
        }
        return c?.DeepClone();
    }

    private static string NormKeyword(string k) => k.Trim().ToLowerInvariant().Replace("-", "_");

    /// <summary>T1 (ruling 8f3814e): names of the content-bearing fields lowering drops, `<node>.<field>`. A pre-0.6 field with
    /// no v0.6 slot (or only a 0.7+ slot) is not silently dropped any more: the loader rejects the card by name (cause
    /// Unimplemented). One identity drop stays: addMana `amount` 1 (every pre-0.6 schema requires it; v0.6 addMana adds one).</summary>
    private static void Effects(JsonObject owner, List<string> dropped)
    {
        if (owner["effects"] is not JsonArray effs) return;
        foreach (var en in effs)
        {
            if (en is not JsonObject e) continue;
            if (e["node"] is JsonValue nv && nv.TryGetValue<string>(out var node) && V06Tables.Default.EffectNodes.TryGetValue(node, out var spec))
                foreach (var k in e.Select(kv => kv.Key).ToList())
                    if (k != "node" && !(node == "createToken" && k == "supertypes") // D1 cleanup (ruling 4d25501): kept, so it is rejected by name
                        && (!spec.Slots.TryGetValue(k, out var slot) || slot.Since != null)) // 0.3.2: a 0.7+ slot is not a v0.6 slot
                    {
                        bool identity = node == "addMana" && k == "amount" && e[k] is JsonValue av && av.TryGetValue<int>(out var ai) && ai == 1;
                        if (!identity) dropped.Add(node + "." + k);
                        e.Remove(k);
                    }
            if (e["target"] is JsonValue) e["target"] = Sel("target", e["target"]);
        }
    }

    /// <summary>Pre-0.6: an enum field (or enum-array field) holding JSON null is read as absent (Dsl.cs NonStringEnumField).
    /// Dropping it is not a T1 drop: null carries no content, so nothing is lost (confirmed, ruling 4323f8e ask 3).</summary>
    private static void DropNullEnums(JsonNode? n)
    {
        if (n is JsonObject o)
        {
            foreach (var k in o.Select(kv => kv.Key).ToList())
                if (o[k] == null && (DslVocabulary.EnumStringFieldSet.Contains(k) || DslVocabulary.EnumStringArrayFieldSet.Contains(k))) o.Remove(k);
            foreach (var kv in o.ToList()) DropNullEnums(kv.Value);
        }
        else if (n is JsonArray a) foreach (var x in a) DropNullEnums(x);
    }

    /// <summary>The pre-0.6 `pump` alias is `modifyPT` under extra rules (Dsl.cs pump arm): deltas default to +1/+1, must be
    /// symmetric, and no keyword/colors/player/type params. Only a pump those rules accept is lowered; any other keeps the word
    /// `pump`, which v0.6 does not define, so the card stays unsupported with the pre-0.6 reason text.</summary>
    private static bool PumpRulesHold(JsonObject a)
    {
        int? Int(string k) => a[k] == null ? 1 : a[k] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;
        int? p = Int("power"), t = Int("toughness");
        if (p == null || t == null || p != t) return false;
        return !new[] { "keyword", "colors", "player", "addTypes", "removeTypes", "addSubtypes", "removeSubtypes" }.Any(a.ContainsKey);
    }

    /// <summary>Test-only seam: applied to every lowered card (ablation of the lowering cross-check). Null in production.</summary>
    internal static System.Func<JsonObject, JsonObject>? TestPostLower { get; set; }

    public static JsonObject ToV06(JsonElement card) => ToV06(card, out _);

    /// <summary>T1 (ruling 8f3814e): `dropped` lists, in card order, every content-bearing field the lowering removed or
    /// overwrote (`<node>.<field>`); the loader rejects a card with any (cause Unimplemented).</summary>
    public static JsonObject ToV06(JsonElement card, out IReadOnlyList<string> dropped)
    {
        var d = new List<string>();
        var c = Lower(card, d);
        dropped = d;
        return TestPostLower != null ? TestPostLower(c) : c;
    }

    private static JsonObject Lower(JsonElement card, List<string> dropped)
    {
        var c = JsonNode.Parse(card.GetRawText())!.AsObject();
        DropNullEnums(c);
        if (c["keywords"] is JsonArray kws)
            for (int i = 0; i < kws.Count; i++)
                if (kws[i] is JsonValue kv && kv.TryGetValue<string>(out var k)) kws[i] = NormKeyword(k);
        if (c["abilities"] is JsonArray abs)
            foreach (var an in abs)
            {
                if (an is not JsonObject a || a["kind"] is not JsonValue kindV || !kindV.TryGetValue<string>(out var kind)) continue;
                switch (kind)
                {
                    case "triggered":
                        if (a["trigger"] is JsonObject tr)
                        {
                            if (tr.ContainsKey("source")) dropped.Add("trigger.source"); // T1: overwritten below
                            var scope = tr["scope"] ?? JsonValue.Create("self");
                            tr.Remove("scope");
                            tr["source"] = Sel("triggerSource", scope);
                        }
                        if (a["interveningIf"] != null) a["interveningIf"] = Cond(a["interveningIf"], dropped);
                        Effects(a, dropped);
                        break;
                    case "activated": Effects(a, dropped); break;
                    case "static":
                        if (a.ContainsKey("target"))
                        {
                            if (a.ContainsKey("affected")) dropped.Add("static.affected"); // T1: overwritten below
                            var word = a["target"];
                            a.Remove("target");
                            a["affected"] = Sel("staticAffected", word);
                        }
                        if (a["while"] != null) a["while"] = Cond(a["while"], dropped);
                        if (a["static"] is JsonValue sv && sv.TryGetValue<string>(out var st) && st == "pump" && PumpRulesHold(a))
                        {
                            a["static"] = "modifyPT"; a["power"] ??= 1; a["toughness"] ??= 1;
                        }
                        if (a["keyword"] is JsonValue kw2 && kw2.TryGetValue<string>(out var k2)) a["keyword"] = NormKeyword(k2);
                        break;
                }
            }
        if (c["spell"] is JsonObject sp) Effects(sp, dropped);
        return c;
    }
}
