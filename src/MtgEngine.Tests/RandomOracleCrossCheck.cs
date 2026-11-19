using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

/// <summary>Ruling 9be8fc7 §3 cross-check: 2,000 random v0.6 files from the compiler (`tests/fixtures/oracle_v06_random.jsonl`,
/// committed unchanged). The loader's verdict is compared with the compiler's on every line; every difference must be listed
/// in `tests/fixtures/oracle_v06_random.expected-diff.json` with its reason (no new ones, no stale ones). The reference
/// oracle (current manifest) must equal the loader on every schema-valid line. The Python CI step checks `schemaValid`
/// and the schema-invalid sets. `verdicts-random` publishes the loader's verdicts (contract/oracle/verdicts-random-2000.jsonl).</summary>
public static class RandomOracleCrossCheck
{
    public const string FixturePath = "tests/fixtures/oracle_v06_random.jsonl";
    public const string ExpectedDiffPath = "tests/fixtures/oracle_v06_random.expected-diff.json";
    public const string FixtureSha256 = "e7e2371b9a43c22e5142cabed64ac9251663b02dd4f96d5080f5d78c4870f767";

    /// <summary>The loader's verdict on one file (its single card). A file the loader refuses outright (throws: e.g. a missing
    /// id) is unsupported with cause Structure.</summary>
    public static (bool Supported, string? Cause, string? Reason) LoaderVerdict(string fileJson)
    {
        try
        {
            var d = DslLoader.LoadFromJson(fileJson).All.First();
            return (d.Supported, d.Supported ? null : d.UnsupportedCause, d.UnsupportedReason);
        }
        catch (InvalidDataException ex) { return (false, RejectionCauses.Structure, ex.Message); }
    }

    public static IEnumerable<(int N, string File, bool SchemaValid, bool Supported, string? Cause)> Fixture()
    {
        foreach (var line in File.ReadLines(V06GridTests.RepoFile(FixturePath)))
        {
            var r = JsonNode.Parse(line)!.AsObject();
            var v = r["verdict"]!.AsObject();
            yield return ((int)r["n"]!, r["file"]!.ToJsonString(), (bool)r["schemaValid"]!, (bool)v["supported"]!, (string?)v["cause"]);
        }
    }

    private static HashSet<int> List(JsonElement root, string key)
        => root.GetProperty(key).GetProperty("n").EnumerateArray().Select(x => x.GetInt32()).ToHashSet();

    [MtgTest]
    public static void Test_Contract_RandomOracle2000_LoaderVsCompiler()
    {
        string path = V06GridTests.RepoFile(FixturePath);
        using (var sha = System.Security.Cryptography.SHA256.Create())
            Assert.Equal(FixtureSha256, Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path))).ToLowerInvariant(), "fixture unchanged");
        using var exp = JsonDocument.Parse(File.ReadAllText(V06GridTests.RepoFile(ExpectedDiffPath)));
        var invalidDiff = List(exp.RootElement, "schemaInvalid");
        var skew = List(exp.RootElement, "manifestSkew");
        var invalidAll = List(exp.RootElement, "schemaInvalidAll");
        Assert.True(invalidDiff.IsSubsetOf(invalidAll) && !skew.Overlaps(invalidAll), "categories are consistent");
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        int n = 0, equal = 0; var diff = new HashSet<int>(); var bad = new List<string>();
        foreach (var f in Fixture())
        {
            n++;
            var (s, c, why) = LoaderVerdict(f.File);
            // Ruling 1641bdf ask 1 (b): on schema-invalid input the contract is "rejected" (supported = false); the cause is
            // unspecified, so only `supported` is compared there.
            bool same = invalidAll.Contains(f.N) ? s == f.Supported : s == f.Supported && c == f.Cause;
            if (same) equal++; else diff.Add(f.N);
            if (invalidAll.Contains(f.N))
            {
                if (s) bad.Add($"n={f.N}: schema-invalid but the loader accepts it");
                continue;
            }
            var doc = JsonNode.Parse(f.File)!;
            var card = doc["cards"]![0]!.ToJsonString();
            var o = oracle.Check(card, (string)doc["schemaVersion"]!); // the line's stamp ('since' entries apply from 0.7)
            if (o.Supported != s || (!s && o.Cause != c)) bad.Add($"n={f.N}: oracle {o.Supported}/{o.Cause} vs loader {s}/{c} ({why})");
        }
        Assert.Equal(2000, n, "2,000 lines");
        foreach (var x in diff.Except(invalidDiff).Except(skew).OrderBy(x => x)) bad.Add($"n={x}: unlisted difference from the compiler's verdict");
        foreach (var x in invalidDiff.Concat(skew).Except(diff).OrderBy(x => x)) bad.Add($"n={x}: listed as a difference but the verdicts agree");
        Assert.True(bad.Count == 0, $"{bad.Count} problems:\n  " + string.Join("\n  ", bad.Take(40)));
        Console.WriteLine($"  random-oracle cross-check: {equal}/{n} equal to the compiler (cause compared on schema-valid lines only); {invalidDiff.Count} schema-invalid + {skew.Count} manifest-skew differences, all listed; oracle == loader on {n - invalidAll.Count} schema-valid lines");
    }

    /// <summary>`verdicts-random`: the loader's verdict per fixture line (same n), JSON lines, for contract/oracle/.</summary>
    public static int RunVerdicts()
    {
        foreach (var f in Fixture())
        {
            var (s, c, _) = LoaderVerdict(f.File);
            Console.WriteLine(new JsonObject { ["n"] = f.N, ["verdict"] = new JsonObject { ["supported"] = s, ["cause"] = c } }.ToJsonString());
        }
        return 0;
    }
}
