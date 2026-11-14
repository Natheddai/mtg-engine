// Gate 1 of slice A (ruling 1cad938): lowering equivalence. Every card of src/cards.json and every contract/examples file is
// rewritten into v0.6 by a TEST-ONLY translator (the shorthand words become selectors, `scope` becomes `trigger.source`, ...),
// loaded through the v0.6 path, and must produce a CardDefinition identical to the one the pre-0.6 loader produced from the
// original file. The translator reads the shorthand tables from the serialized manifest, like the oracle does.
//
// A1 scope note: files declared 0.1-0.5 still load through the pre-0.6 parser unchanged (so their behaviour is trivially
// preserved); the v0.6 path is proven here to be able to express the same 70 cards. Switching old versions onto the v0.6 path
// is slice A2.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

public static class V06LoweringTests
{
    // Subtypes the fixtures use that are not in the CR 205.3 table (they are test names, not creature types). The translator maps
    // them to real subtypes and the comparison applies the same map to the pre-0.6 definition, so the check stays exact.
    private static readonly Dictionary<string, string> FixtureSubtypes = new() { ["Test"] = "Wizard", ["Hound"] = "Dog", ["Seraph"] = "Angel" };

    private static readonly JsonElement Sh = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("selector").GetProperty("shorthands").Clone();

    private static JsonNode Selector(string position, string word)
        => JsonNode.Parse(Sh.GetProperty(position).GetProperty(word).GetString()!)!;

    private static JsonNode? Cond(JsonNode? c)
    {
        if (c is not JsonObject o) return c;
        if ((string?)o["condition"] == "controls")
            return new JsonObject { ["condition"] = "controls", ["selector"] = new JsonObject { ["of"] = "permanent", ["definition"] = (string?)o["permanent"] } };
        return o.DeepClone();
    }

    private static void Effects(JsonObject owner, List<string>? notes = null)
    {
        if (owner["effects"] is not JsonArray effs) return;
        foreach (var en in effs)
        {
            if (en is not JsonObject e) continue;
            // v0.5 addMana carries a vestigial `amount` the loader never read (one mana per activation). v0.6 has no such slot,
            // so the translator drops it; behaviour is unchanged because the pre-0.6 loader ignored it.
            if ((string?)e["node"] == "addMana" && e["amount"] != null) { e.Remove("amount"); notes?.Add("addMana amount dropped"); }
            if (e["target"] is JsonValue tv && tv.TryGetValue<string>(out var word)) e["target"] = Selector("target", word);
        }
    }

    /// <summary>pre-0.6 card JSON -> v0.6 card JSON.</summary>
    public static string Translate(string cardJson, out List<string> notes)
    {
        notes = new List<string>();
        var c = JsonNode.Parse(cardJson)!.AsObject();
        if (c["subtypes"] is JsonArray subs)
            for (int i = 0; i < subs.Count; i++)
                if (FixtureSubtypes.TryGetValue((string)subs[i]!, out var real)) { subs[i] = real; notes.Add($"subtype {(string)subs[i]!}"); }
        if (c["keywords"] is JsonArray kws)
            for (int i = 0; i < kws.Count; i++) kws[i] = ((string)kws[i]!).Trim().ToLowerInvariant().Replace("-", "_");
        if (c["abilities"] is JsonArray abs)
            foreach (var an in abs)
            {
                if (an is not JsonObject a) continue;
                switch ((string?)a["kind"])
                {
                    case "triggered":
                        {
                            var tr = a["trigger"]!.AsObject();
                            string scope = (string?)tr["scope"] ?? "self";
                            tr.Remove("scope");
                            tr["source"] = Selector("triggerSource", scope);
                            if (a["interveningIf"] != null) a["interveningIf"] = Cond(a["interveningIf"]);
                            Effects(a, notes);
                            break;
                        }
                    case "activated": Effects(a, notes); break;
                    case "static":
                        {
                            string word = (string)a["target"]!;
                            a.Remove("target");
                            a["affected"] = Selector("staticAffected", word);
                            if (a["while"] != null) a["while"] = Cond(a["while"]);
                            if ((string?)a["static"] == "pump")
                            {
                                a["static"] = "modifyPT"; a["power"] ??= 1; a["toughness"] ??= 1; notes.Add("pump alias");
                            }
                            if (a["keyword"] is JsonValue kv) a["keyword"] = ((string)kv!).Trim().ToLowerInvariant().Replace("-", "_");
                            break;
                        }
                }
            }
        if (c["spell"] is JsonObject sp) Effects(sp, notes);
        return c.ToJsonString();
    }

    private static string Doc(string version, IEnumerable<string> cards) => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Dump(CardDefinition d)
        => JsonSerializer.Serialize(d with { UnsupportedCause = null }, new JsonSerializerOptions { WriteIndented = false });

    private static List<(string Source, string Version, string CardJson)> AllCards()
    {
        var l = new List<(string, string, string)>();
        void Add(string rel)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(V06GridTests.RepoFile(rel)));
            var root = doc.RootElement;
            string ver = root.GetProperty("schemaVersion").GetString()!;
            if (root.TryGetProperty("cards", out var arr)) foreach (var c in arr.EnumerateArray()) l.Add((rel, ver, c.GetRawText()));
            else l.Add((rel, ver, root.GetRawText()));
        }
        Add("src/cards.json");
        string dir = Path.GetDirectoryName(V06GridTests.RepoFile("contract/examples/burn.json"))!;
        foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(x => x, StringComparer.Ordinal)) Add("contract/examples/" + Path.GetFileName(f));
        return l;
    }

    [MtgTest]
    public static void Test_V06_Lowering_EveryExistingCard_LoadsIdentically()
    {
        var cards = AllCards();
        Assert.True(cards.Count >= 70, $"expected 70 cards (40 + 30 examples), found {cards.Count}");
        int supported = 0, unsupported = 0, mapped = 0;
        var bad = new List<string>();
        foreach (var (src, ver, json) in cards)
        {
            // fixtures that point at each other (a card that needs a sibling's id) load in the one-card overlay too, as in check-card
            var legacy = DslLoader.LoadFromJson(Doc(ver, new[] { json }));
            string v06 = Translate(json, out var notes);
            if (notes.Count > 0) mapped++;
            var lowered = DslLoader.LoadFromJson(Doc("0.6", new[] { v06 }));
            var a = legacy.All.OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
            var b = lowered.All.OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
            if (a.Count != b.Count) { bad.Add($"{src}: {a.Count} defs vs {b.Count}"); continue; }
            for (int i = 0; i < a.Count; i++)
            {
                var x = a[i];
                if (x.Subtypes != null && x.Subtypes.Any(s => FixtureSubtypes.ContainsKey(s)))
                    x = x with { Subtypes = x.Subtypes.Select(s => FixtureSubtypes.GetValueOrDefault(s, s)).ToList(), TypeLine = FixtureSubtypes.Aggregate(x.TypeLine, (t, kv) => t.Replace(kv.Key, kv.Value)) };
                if (x.Supported != b[i].Supported) { bad.Add($"{src}/{x.Id}: Supported {x.Supported} vs {b[i].Supported} ({b[i].UnsupportedReason})"); continue; }
                if (x.Supported) { supported++; if (Dump(x) != Dump(b[i])) bad.Add($"{src}/{x.Id}: definitions differ\n  legacy:  {Dump(x)}\n  lowered: {Dump(b[i])}"); }
                else { unsupported++; if (Dump(x with { UnsupportedReason = null }) != Dump(b[i] with { UnsupportedReason = null })) bad.Add($"{src}/{x.Id}: unsupported definitions differ beyond the reason text"); }
            }
        }
        Console.WriteLine($"  v06 lowering: {cards.Count} cards, {supported} supported defs identical, {unsupported} unsupported defs equal modulo reason text, {mapped} used a fixture-subtype/alias mapping");
        if (bad.Count > 0) Assert.Fail($"{bad.Count} lowering differences. First: " + string.Join(" || ", bad.Take(12)));
    }

    [MtgTest]
    public static void Test_V06_Lowering_CheckCardOutcomesMatch_ForEveryExample()
    {
        int n = 0;
        string dir = Path.GetDirectoryName(V06GridTests.RepoFile("contract/examples/burn.json"))!;
        foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(x => x, StringComparer.Ordinal))
        {
            string text = File.ReadAllText(f);
            using var doc = JsonDocument.Parse(text);
            string ver = doc.RootElement.GetProperty("schemaVersion").GetString()!;
            var cardsEl = doc.RootElement.TryGetProperty("cards", out var arr) ? arr.EnumerateArray().Select(c => c.GetRawText()).ToList() : new List<string> { doc.RootElement.GetRawText() };
            string before = CheckCard.RunJson(text);
            string after = CheckCard.RunJson(Doc("0.6", cardsEl.Select(c => Translate(c, out _))));
            Assert.Equal(string.Join(",", Outcomes(before)), string.Join(",", Outcomes(after)), "check-card outcome for " + Path.GetFileName(f));
            Assert.True(Outcomes(before).All(o => o.EndsWith(":pass")), "example passes check-card: " + Path.GetFileName(f) + " " + string.Join(",", Outcomes(before)));
            n++;
        }
        Assert.True(n >= 30, $"all 30 examples checked, got {n}");
        Console.WriteLine($"  v06 check-card: {n} example files pass before and after lowering");
    }

    private static List<string> Outcomes(string report)
    {
        using var d = JsonDocument.Parse(report);
        return d.RootElement.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("card").GetString() + ":" + r.GetProperty("outcome").GetString()).ToList();
    }
}
