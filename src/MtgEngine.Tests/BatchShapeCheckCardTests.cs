using System.IO;
using System.Linq;
using System.Text.Json;

namespace MtgEngine.Tests;

/// <summary>0.3.37 (batch 2 ruling 6233943 change 6, walkthrough §7.3; R-5 per shape): one card file per shape that card batches
/// 1 and 2 added, written from `contract/COMPILER_README.md` (never from the compiler repo), in `data/shapes/`. Every file must
/// pass `check-card` (so a smoke-harness defect fails this repo's CI, not the compiler's), and the manifest-only oracle must agree
/// that it is supported (so a compiler reading only `capabilities.json` can emit it: B1, C1).</summary>
public static class BatchShapeCheckCardTests
{
    internal static int MinShapes = 88; // 0.3.51: + 6 batch 6b (b6b-*). 0.3.50: + 2 batch 6a part 4 (b6a4-*). 0.3.48: + 7 batch 6a part 2 (b6a2-*). 6 batch 5 part 1 + 5 batch 5 part 2 (b5-*) + 13 batch 1 + 20 batch 2 + 6 batch 3 checker fixes (§7.1) + 13 batch 3 card shapes (b3-card-*)
        // + 10 batch 4 (b4-card-*, b4-fix-*)
    internal static IEnumerable<string> ShapeFiles()
    {
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) throw new SkipException("repo root not found; the shape files are read from src/MtgEngine.Tests/data/shapes");
        var files = Directory.GetFiles(Path.Combine(root, "src", "MtgEngine.Tests", "data", "shapes"), "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= MinShapes, $"expected one file per batch shape (>= {MinShapes}), found {files.Count}");
        return files;
    }

    /// <summary>Every shape file passes check-card (each card, its tokens included).</summary>
    [MtgTest]
    public static void Test_Shapes_CheckCardPasses()
    {
        var failures = new List<string>();
        foreach (var f in ShapeFiles())
        {
            using var doc = JsonDocument.Parse(CheckCard.RunJson(File.ReadAllText(f)));
            foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
                if (r.GetProperty("outcome").GetString() != "pass")
                    failures.Add($"{Path.GetFileName(f)}: {r.GetProperty("card").GetString()} {r.GetProperty("outcome").GetString()}: {r.GetProperty("reason").GetString()}");
        }
        Assert.True(failures.Count == 0, "check-card on the shape files:\n  " + string.Join("\n  ", failures));
    }

    /// <summary>The manifest-only oracle reads every shape file as supported, at the file's own schema version (B1, C1).</summary>
    [MtgTest]
    public static void Test_Shapes_OracleAgreesSupported()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var failures = new List<string>();
        foreach (var f in ShapeFiles())
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            string version = doc.RootElement.GetProperty("schemaVersion").GetString()!;
            foreach (var c in doc.RootElement.GetProperty("cards").EnumerateArray())
            {
                var r = oracle.Check(c.GetRawText(), version);
                if (!r.Supported) failures.Add($"{Path.GetFileName(f)}: oracle says {r.Cause} ({string.Join(",", r.Causes)})");
            }
        }
        Assert.True(failures.Count == 0, "manifest oracle on the shape files:\n  " + string.Join("\n  ", failures));
    }

    /// <summary>0.3.38 (ruling 41a321a, D72): the manifest's top-level `triggerShapes` is derived from the table the pre-0.6 loader's
    /// TryTrigger reads (DslVocabulary.TriggerShapes, I12), and `v06.triggerShapes` is that table plus every `triggerShapesSince` word.</summary>
    [MtgTest]
    public static void Test_B3_TriggerShapes_LegacyIsTheLoaderTable_V06AddsSince()
    {
        var m = JsonDocument.Parse(V06Grid.Manifest).RootElement;
        string Flat(JsonElement o) => string.Join(";", o.EnumerateObject().OrderBy(p => p.Name, System.StringComparer.Ordinal)
            .Select(p => p.Name + "=" + string.Join(",", p.Value.EnumerateArray().Select(x => x.GetString()).OrderBy(x => x, System.StringComparer.Ordinal))));
        string Table(System.Collections.Generic.IEnumerable<(string n, string w)> pairs) => string.Join(";", pairs.GroupBy(p => p.n)
            .OrderBy(g => g.Key, System.StringComparer.Ordinal).Select(g => g.Key + "=" + string.Join(",", g.Select(p => p.w).Distinct().OrderBy(x => x, System.StringComparer.Ordinal))));
        var legacy = DslVocabulary.TriggerShapes.SelectMany(k => k.Value.Select(w => (k.Key, w))).ToList();
        Assert.Equal(Table(legacy), Flat(m.GetProperty("triggerShapes")), "top-level triggerShapes = the TryTrigger table");
        var since = DslVocabulary.TriggerShapesSince.Keys.Select(k => (k.Split('.')[0], k.Split('.')[1]));
        Assert.Equal(Table(legacy.Concat(since)), Flat(m.GetProperty("v06").GetProperty("triggerShapes")), "v06.triggerShapes = legacy + since");
        // the batch 3 words are since-words only: the pre-0.6 loader never accepts them
        foreach (var k in new[] { "transform.self", "damage.targetCreature", "damage.targetAny" })
            Assert.False(DslVocabulary.TriggerShapes.TryGetValue(k.Split('.')[0], out var ws) && ws.Contains(k.Split('.')[1]), k + " not in the legacy table");
    }

    /// <summary>0.3.38 (ruling 41a321a Q6): `eachCreatureOpponentsControl` is kept for older files (I13) and marked in the manifest
    /// as an alias: listed under `selector.aliases`, and its row in `shorthands` is the general `each` selector a new file writes.</summary>
    [MtgTest]
    public static void Test_B3_Alias_EachCreatureOpponentsControl_Marked()
    {
        var sel = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("selector");
        var aliases = sel.GetProperty("aliases").GetProperty("target").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Equal("eachCreatureOpponentsControl", string.Join(",", aliases), "the one alias");
        var row = JsonDocument.Parse(sel.GetProperty("shorthands").GetProperty("target").GetProperty("eachCreatureOpponentsControl").GetString()!).RootElement;
        Assert.Equal("each", row.GetProperty("mode").GetString(), "lowers to the each form");
        Assert.Equal("opponent", row.GetProperty("controller").GetString(), "controller opponent");
        foreach (var a in aliases)
            Assert.True(sel.GetProperty("shorthands").GetProperty("target").TryGetProperty(a!, out _), a + " is a shorthand row");
    }

    /// <summary>0.3.38 (ruling 41a321a, Test_B3_VersionGates): each batch 3 card shape (b3-card-*.json, written at 0.27) is refused
    /// at 0.26 and supported at 0.27, by all three readers: the v0.6 checker (the loader's verdict), check-card's exit code, and the
    /// manifest-only oracle. So a 0.26 file can't use a batch 3 field, and a compiler reading the manifest sees the same gate.</summary>
    [MtgTest]
    public static void Test_B3_VersionGates()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var files = ShapeFiles().Where(f => Path.GetFileName(f).StartsWith("b3-card-", StringComparison.Ordinal)).ToList();
        Assert.True(files.Count >= 13, $"setup: 13 batch 3 card shapes, found {files.Count}");
        var failures = new List<string>();
        foreach (var f in files)
        {
            string at27 = File.ReadAllText(f);
            using (var d27 = JsonDocument.Parse(at27))
                Assert.Equal("0.27", d27.RootElement.GetProperty("schemaVersion").GetString(), $"{Path.GetFileName(f)} is written at 0.27");
            string at26 = at27.Replace("\"schemaVersion\": \"0.27\"", "\"schemaVersion\": \"0.26\"");
            if (at26 == at27) at26 = at27.Replace("\"schemaVersion\":\"0.27\"", "\"schemaVersion\":\"0.26\"");
            Assert.False(at26 == at27, "setup: schemaVersion rewritten");
            foreach (var (json, version, want) in new[] { (at27, "0.27", true), (at26, "0.26", false) })
            {
                string name = $"{Path.GetFileName(f)} at {version}";
                var loaded = DslLoader.LoadFromJson(json).All.ToList();
                bool loaderOk = loaded.Count > 0 && loaded.All(c => c.Supported);
                if (loaderOk != want) failures.Add($"{name}: loader says {(loaderOk ? "supported" : "unsupported: " + loaded.FirstOrDefault(c => !c.Supported)?.UnsupportedReason)}");
                using var rep = JsonDocument.Parse(CheckCard.RunJson(json));
                var outcomes = rep.RootElement.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("outcome").GetString()).ToList();
                bool checkOk = outcomes.Count > 0 && outcomes.All(o => o == "pass");
                if (checkOk != want || (!want && outcomes.Contains("fail"))) failures.Add($"{name}: check-card says {string.Join(",", outcomes)}");
                using var doc = JsonDocument.Parse(json);
                foreach (var c in doc.RootElement.GetProperty("cards").EnumerateArray())
                    if (oracle.Check(c.GetRawText(), version).Supported != want) failures.Add($"{name}: oracle says {(want ? "unsupported" : "supported")}");
            }
        }
        Assert.True(failures.Count == 0, "batch 3 version gates:\n  " + string.Join("\n  ", failures));
    }
}
