using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MtgEngine.Tests;

/// <summary>A test card that carries a real card's name is that card: same cost, types, power, toughness and text as printed
/// (relay `engine-card-data-20261127`, vendored unchanged in `data/real-cards/`). A shape that only borrows from a real card has a
/// made-up name. The card's abilities are compared by eye, not here.</summary>
public static class RealCardTests
{
    private const string Dir = "src/MtgEngine.Tests/", Data = Dir + "data/real-cards/";
    private static readonly string[] Supertypes = { "Basic", "Legendary", "Snow", "World" };

    private sealed record Printed(string Cost, string TypeLine, string? Power, string? Toughness, string Text);

    private static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
    private static string? Opt(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static string Words(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? string.Join(" ", v.EnumerateArray().Select(x => x.GetString())) : "";

    private static Dictionary<string, Printed> Load()
    {
        var d = new Dictionary<string, Printed>();
        foreach (var line in File.ReadLines(Data + "cards.jsonl"))
        {
            using var doc = JsonDocument.Parse(line);
            var c = doc.RootElement;
            if (c.TryGetProperty("card_faces", out var faces))
                foreach (var f in faces.EnumerateArray())
                    d[Str(f, "name")] = new(Str(f, "mana_cost"), Str(f, "type_line"), Opt(f, "power"), Opt(f, "toughness"), Str(f, "oracle_text"));
            else
                d[Str(c, "name")] = new(Str(c, "mana_cost"), Str(c, "type_line"), Opt(c, "power"), Opt(c, "toughness"), Str(c, "oracle_text"));
        }
        return d;
    }

    /// <summary>Every card object below <paramref name="e"/>: it has a name and types and is no token recipe.</summary>
    private static IEnumerable<JsonElement> Cards(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            if (e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && e.TryGetProperty("types", out _) && !e.TryGetProperty("node", out _)) yield return e;
            foreach (var p in e.EnumerateObject()) foreach (var c in Cards(p.Value)) yield return c;
        }
        else if (e.ValueKind == JsonValueKind.Array)
            foreach (var i in e.EnumerateArray()) foreach (var c in Cards(i)) yield return c;
    }

    /// <summary>What differs from the printed card, or nothing. <paramref name="textElsewhere"/>: the compiler's deck files carry no text
    /// (their `decks-text` copies do).</summary>
    private static string Differences(JsonElement c, Printed p, bool textElsewhere)
    {
        var bad = new List<string>();
        void Same(string what, string? mine, string? real) { if ((mine ?? "") != (real ?? "")) bad.Add($"{what} '{mine}', printed '{real}'"); }
        string sub = Words(c, "subtypes"), left = (Words(c, "supertypes") + " " + Words(c, "types")).Trim();
        Same("cost", Str(c, "manaCost"), p.Cost);
        Same("types", sub == "" ? left : left + " — " + sub, p.TypeLine);
        Same("power", Opt(c, "power"), p.Power);
        Same("toughness", Opt(c, "toughness"), p.Toughness);
        // No text at all: the compiler's deck files, and a card whose printed text is only a reminder (207.2).
        bool reminderOnly = Regex.IsMatch(p.Text, @"^\([^()]*\)$");
        if (c.TryGetProperty("text", out _) || !(textElsewhere || reminderOnly)) Same("text", Str(c, "text"), p.Text);
        return string.Join("; ", bad);
    }

    private static (int Compared, List<string> Wrong, HashSet<string> Names) Check(string json, string where, Dictionary<string, Printed> real, bool textElsewhere = false)
    {
        var wrong = new List<string>(); var names = new HashSet<string>(); int n = 0;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); } catch (JsonException) { return (0, wrong, names); }
        using (doc)
            foreach (var c in Cards(doc.RootElement))
            {
                string name = c.GetProperty("name").GetString()!;
                if (!real.TryGetValue(name, out var p)) continue;
                n++; names.Add(name);
                if (Differences(c, p, textElsewhere) is { Length: > 0 } d) wrong.Add($"{where}: {name}: {d}");
            }
        return (n, wrong, names);
    }

    [MtgTest]
    public static void Test_RealCards_VendoredUnchanged()
    {
        foreach (var line in File.ReadLines(Data + "SHA256SUMS").Where(l => l.Length > 66))
            Assert.Equal(line[..64], Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Data + line[66..].Trim()))).ToLowerInvariant(), line[66..]);
    }

    /// <summary>Card files: the shapes, the vendored decks and their copies with text.</summary>
    [MtgTest]
    public static void Test_RealCards_FilesMatchThePrintedCard()
    {
        var real = Load(); var wrong = new List<string>(); int n = 0;
        foreach (var dir in new[] { "data/shapes", "decks", "decks-text" })
            foreach (var f in Directory.GetFiles(Dir + dir, "*.json").OrderBy(x => x, StringComparer.Ordinal))
            {
                var r = Check(File.ReadAllText(f), Path.GetFileName(f), real, textElsewhere: dir == "decks");
                n += r.Compared; wrong.AddRange(r.Wrong);
            }
        Assert.True(n > 250, $"compared only {n} cards");
        Assert.True(wrong.Count == 0, wrong.Count + " wrong:\n" + string.Join("\n", wrong));
    }

    /// <summary>Cards written in the test code: string fields are read as they are at run time, a card inside a method must be one string
    /// literal. A real name that can't be read either way fails.</summary>
    [MtgTest]
    public static void Test_RealCards_CodeMatchesThePrintedCard()
    {
        var real = Load(); var wrong = new List<string>(); var seen = new HashSet<string>(); int n = 0;
        foreach (var t in typeof(RealCardTests).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters))
            foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.FieldType == typeof(string)))
                if (f.GetValue(null) is string s && s.TrimStart().StartsWith('{'))
                {
                    var r = Check(s, t.Name + "." + f.Name, real);
                    n += r.Compared; wrong.AddRange(r.Wrong);
                    foreach (var name in r.Names) seen.Add(t.Name + "|" + name);
                }
        var named = new Regex(@"\\?""name\\?""\s*:\s*\\?""([^""\\]+)\\?""");
        foreach (var path in Directory.GetFiles(Dir, "*.cs").OrderBy(x => x, StringComparer.Ordinal))
        {
            string file = Path.GetFileNameWithoutExtension(path); int no = 0;
            if (file is "CardsJson" or "RealCardTests") continue; // EmbeddedCards.Json is a field, read above
            foreach (var line in File.ReadLines(path))
            {
                no++;
                foreach (System.Text.RegularExpressions.Match m in named.Matches(line))
                {
                    if (!real.ContainsKey(m.Groups[1].Value) || seen.Contains(file + "|" + m.Groups[1].Value)) continue;
                    var literals = Regex.Matches(line, "\"((?:[^\"\\\\]|\\\\.)*)\"").Select(x => Regex.Unescape(x.Groups[1].Value)).Where(x => x.StartsWith('{'));
                    var checks = literals.Select(x => Check(x, file + ":" + no, real)).Where(x => x.Names.Contains(m.Groups[1].Value)).ToList();
                    if (checks.Count == 0) wrong.Add($"{file}:{no}: {m.Groups[1].Value}: not readable as a card; make it one literal, a string field, or give it a made-up name");
                    foreach (var c in checks) { n += c.Compared; wrong.AddRange(c.Wrong); }
                }
            }
        }
        Assert.True(n > 25, $"compared only {n} cards");
        Assert.True(wrong.Count == 0, wrong.Count + " wrong:\n" + string.Join("\n", wrong));
    }

    /// <summary>The check itself: one changed fact of a right card is reported, for each fact.</summary>
    [MtgTest]
    public static void Test_RealCards_EachDifferenceIsReported()
    {
        var real = Load();
        const string bears = "{\"id\":\"b\",\"name\":\"Grizzly Bears\",\"manaCost\":\"{1}{G}\",\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2,\"text\":\"\"}";
        Assert.Equal(0, Check(bears, "", real).Wrong.Count, "the printed card");
        foreach (var (from, to, what) in new[] { ("{1}{G}", "{2}{G}", "cost"), ("\"Bear\"", "\"Bear\",\"Druid\"", "types"), ("\"power\":2", "\"power\":3", "power"),
            ("\"toughness\":2", "\"toughness\":3", "toughness"), ("\"text\":\"\"", "\"text\":\"Trample\"", "text") })
        {
            var w = Check(bears.Replace(from, to), "", real).Wrong;
            Assert.True(w.Count == 1 && w[0].Contains(": " + what + " '"), what + " not reported");
        }
    }
}
