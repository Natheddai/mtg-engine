// Gate 1 of slice A (ruling 1cad938): lowering equivalence. Every card of src/cards.json and every contract/examples file is
// rewritten into v0.6 by a TEST-ONLY translator (the shorthand words become selectors, `scope` becomes `trigger.source`, ...),
// loaded through the v0.6 path, and must produce a CardDefinition identical to the one the pre-0.6 loader produced from the
// original file. The translator reads the shorthand tables from the serialized manifest, like the oracle does.
//
// A2 (ruling 7cf8241): files declared 0.1-0.5 now load THROUGH lowering (DslLowering.ToV06 -> check -> reduce -> parse). The
// tests at the end of this file compare that live path with the pre-A2 parse of the same card (the LegacyCrossCheck shadow
// parse), compare the engine's lowering with this independent test translator, and show the cross-check catches a broken
// lowering.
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

    private static string Bare(JsonElement singleCardRoot)
    {
        var o = JsonNode.Parse(singleCardRoot.GetRawText())!.AsObject();
        o.Remove("schemaVersion");
        return o.ToJsonString();
    }

    private static List<(string Source, string Version, string CardJson)> AllCards()
    {
        var l = new List<(string, string, string)>();
        void Add(string rel)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(V06GridTests.RepoFile(rel)));
            var root = doc.RootElement;
            string ver = root.GetProperty("schemaVersion").GetString()!;
            if (root.TryGetProperty("cards", out var arr)) foreach (var c in arr.EnumerateArray()) l.Add((rel, ver, c.GetRawText()));
            else l.Add((rel, ver, Bare(root))); // a single-card file: its schemaVersion is the file's, not a card field (0.3.3)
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
            var cardsEl = doc.RootElement.TryGetProperty("cards", out var arr) ? arr.EnumerateArray().Select(c => c.GetRawText()).ToList() : new List<string> { Bare(doc.RootElement) };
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

    // ---------------------------------------------------------------- A2: lowering is the live path

    [MtgTest]
    public static void Test_A2_Lowering_LivePathEqualsPreA2Parse_EveryCard()
    {
        bool was = DslLoader.LegacyCrossCheck;
        DslLoader.LegacyCrossCheck = true;   // each load below also parses the original with the pre-0.6 parser and throws on a difference
        try
        {
            int n = 0, supported = 0;
            foreach (var (src, ver, json) in AllCards())
            {
                Assert.True(ver.StartsWith("0.") && ver != "0.6", $"{src} is a pre-0.6 file ({ver})");
                foreach (var d in DslLoader.LoadFromJson(Doc(ver, new[] { json })).All) { n++; if (d.Supported) supported++; }
            }
            Console.WriteLine($"  A2 lowering live path: {n} definitions ({supported} supported) equal to the pre-A2 parse");
            Assert.True(n >= 71, "every card of cards.json and the 30 examples");
        }
        finally { DslLoader.LegacyCrossCheck = was; }
    }

    [MtgTest]
    public static void Test_A2_Lowering_EngineAgreesWithTestTranslator()
    {
        int n = 0;
        foreach (var (src, _, json) in AllCards())
        {
            using var doc = JsonDocument.Parse(json);
            var engine = JsonNode.Parse(DslLowering.ToV06(doc.RootElement).ToJsonString())!;
            var test = JsonNode.Parse(Translate(json, out _))!;
            // The test translator renames fixture subtypes (it predates F2's non-strict subtypes for pre-0.6 files); undo that.
            if (test["subtypes"] is JsonArray subs && engine["subtypes"] is JsonArray esubs) test["subtypes"] = esubs.DeepClone();
            using var a = JsonDocument.Parse(engine.ToJsonString());
            using var b = JsonDocument.Parse(test.ToJsonString());
            Assert.Equal(V06Checker.Canon(b.RootElement), V06Checker.Canon(a.RootElement), "lowering of " + src);
            n++;
        }
        Console.WriteLine($"  A2 lowering: engine and test translator agree on {n} cards");
    }

    [MtgTest]
    public static void Test_A2_LoweringCrossCheck_CatchesABrokenLowering()
    {
        // Ablation: a lowering that loses a damage amount must be caught by the cross-check, not loaded silently.
        string card = "{\"id\":\"xc_bolt\",\"oracleId\":\"xc_bolt\",\"name\":\"XC\",\"manaCost\":\"{R}\",\"types\":[\"Instant\"],"
            + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetCreature\",\"amount\":3}]}}";
        bool was = DslLoader.LegacyCrossCheck;
        DslLoader.LegacyCrossCheck = true;
        try
        {
            Assert.Equal(3, DslLoader.LoadFromJson(Doc("0.5", new[] { card })).Get("xc_bolt").EffectValue);
            DslLowering.TestPostLower = o => { if (o["spell"]?["effects"]?[0] is JsonObject e) e["amount"] = 2; return o; };
            bool caught = false;
            try { DslLoader.LoadFromJson(Doc("0.5", new[] { card })); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("lowering cross-check")) { caught = true; }
            Assert.True(caught, "the cross-check must reject a lowering that changes the definition");
        }
        finally { DslLowering.TestPostLower = null; DslLoader.LegacyCrossCheck = was; }
    }
}
