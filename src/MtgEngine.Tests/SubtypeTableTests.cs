using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.1 (ruling 50fa442 Part 1 item 3): the closed subtype table is CR 205.3 (2026-11-06), generated from
/// docs/cr/cr-205.3-subtypes-20261106.json; U+2019 and U+0027 apostrophes are one spelling.</summary>
public static class SubtypeTableTests
{
    private static readonly ManifestOracle Oracle = new(V06Grid.Manifest);
    private static (bool, string?) Both(string card, string label)
    {
        var lv = V06Grid.Loader(card);
        var r = Oracle.Check(card);
        Assert.True(lv.Supported == r.Supported && (lv.Supported || lv.Cause == r.Cause),
            $"{label}: loader {V06Grid.Show(lv)} vs oracle {V06Grid.Show((r.Supported, r.Cause))}");
        return lv;
    }
    private static string Trig => V06Grid.Fillers.First(f => f.Name == "triggered").Json;
    private static string Spell => V06Grid.Fillers.First(f => f.Name == "spell").Json;
    private static string CardSide(string s) => V06Grid.Apply(Trig, ("subtypes", $"[{JsonSerializer.Serialize(s)}]"));
    private static string SelectorSide(string s) => V06Grid.Apply(Spell, ("spell.effects[0].target",
        $"{{\"mode\":\"target\",\"of\":\"permanent\",\"subtypes\":[{JsonSerializer.Serialize(s)}]}}"));

    [MtgTest]
    public static void Test_Subtypes_TableIsTheCrJson()
    {
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) throw new SkipException("repo root not found; docs/cr/cr-205.3-subtypes-20261106.json unreadable");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "cr", "cr-205.3-subtypes-20261106.json")));
        var want = doc.RootElement.GetProperty("subtypes").EnumerateObject()
            .SelectMany(p => p.Value.EnumerateArray().Select(x => x.GetString()!.Replace('’', '\'')))
            .Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(string.Join("|", want), string.Join("|", SubtypeTable.All));
        Assert.Equal(want.Length, SubtypeTable.Count);
        Assert.True(SubtypeTable.Provenance.Contains("205.3") && SubtypeTable.Provenance.Contains("2026-11-06"), "provenance names CR 205.3 2026-11-06");
        Assert.False(SubtypeTable.All.Any(s => s.Contains('’')), "table stores U+0027 only");
    }

    [MtgTest]
    public static void Test_Subtypes_ProxyDifferences_ResolvedByTheCr()
    {
        foreach (var s in new[] { "Chorus", "Mindless-One", "Undercity", "Vengeance" })
        {
            Assert.Equal("rejected:Vocabulary", V06Grid.Show(Both(CardSide(s), "card " + s)), s + " (Forge-only) rejects on the card side");
            Assert.Equal("rejected:Vocabulary", V06Grid.Show(Both(SelectorSide(s), "selector " + s)), s + " (Forge-only) rejects in a selector");
        }
        foreach (var s in new[] { "Child", "Contraption" })
            Assert.True(Both(CardSide(s), "card " + s).Item1, s + " (CR 205.3) accepts on the card side");
    }

    [MtgTest]
    public static void Test_Subtypes_ApostropheSpellings_AreOne()
    {
        foreach (var ascii in SubtypeTable.All.Where(s => s.Contains('\'')))
        {
            string curly = ascii.Replace('\'', '’');
            foreach (var s in new[] { ascii, curly })
            {
                Assert.True(Both(CardSide(s), "card " + s).Item1, "card subtype accepted: " + s);
                // The selector side passes the vocabulary check; whether a selector subtype is implemented is a separate verdict,
                // so compare the two spellings' verdicts rather than asserting "supported".
                Assert.Equal(V06Grid.Show(Both(SelectorSide(ascii), "sel " + ascii)), V06Grid.Show(Both(SelectorSide(s), "sel " + s)), "selector: both spellings same verdict");
            }
            var db = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + CardSide(curly) + "]}");
            var d = db.All.First(x => x.Id == "g");
            Assert.True(d.Subtypes != null && d.Subtypes.Contains(ascii), $"stored subtype is the U+0027 spelling ({ascii})");
        }
        // Ablation (inline): an unnormalized lookup of the curly spelling misses the table.
        Assert.False(SubtypeTable.All.Contains("Urza’s"), "the table itself has no U+2019 spelling");
    }
}
