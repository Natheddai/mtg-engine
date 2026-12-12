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
    internal static int MinShapes = 39; // 13 batch 1 + 20 batch 2 + 6 batch 3 checker fixes (§7.1)
    internal static IEnumerable<string> ShapeFiles()
    {
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) throw new SkipException("repo root not found; the shape files are read from src/MtgEngine.Tests/data/shapes");
        var files = Directory.GetFiles(Path.Combine(root, "src", "MtgEngine.Tests", "data", "shapes"), "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= MinShapes, $"expected one file per batch 1 and batch 2 shape (>= 30), found {files.Count}");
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
}
