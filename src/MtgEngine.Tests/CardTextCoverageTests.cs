using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MtgEngine.Tests;

/// <summary>0.3.39 (ruling ENGINE-2026-12-12-72e517c-card-text §2, review ENGINE-2026-12-12-191d33b changes 3-4; walkthrough
/// 2026-12-12-card-text-and-search-names §4): no silent gaps in card text. The four decks of relay `compiler-decks-87975a7`, vendored
/// byte-for-byte in `decks-text/` (its own SHA256SUMS and SOURCE.txt), and the engine's own `src/cards.json`: every ability slot of
/// every supported definition (tokens they create included) has a part of `Describe.Parts`, and no part shows the marker, an enum
/// name, an underscore or a placeholder, unless the allow-list below names that card and slot. The golden file
/// `golden/deck-card-text.txt` holds every deck card's engine text beside its Oracle text; `card-text-golden` regenerates it.</summary>
public static class CardTextCoverageTests
{
    internal static readonly string[] Seats = { "dain", "frodo", "slow_samurai", "vrondiss" };
    private const string Dir = "src/MtgEngine.Tests/decks-text/";
    internal const string GoldenPath = "src/MtgEngine.Tests/golden/deck-card-text.txt";

    /// <summary>Card id and slot ("activated 0") → why the part may show a gap. Printed in full in the slice's report.</summary>
    internal static readonly Dictionary<string, string> AllowList = new(StringComparer.Ordinal)
    {
    };

    internal sealed record DeckCard(string Id, string Name, string Oracle, string Raw, string Deck);

    internal static string PathOf(string file) => V06GridTests.RepoFile(Dir + file);

    internal static List<DeckCard> ReadDeckCards()
    {
        var byId = new SortedDictionary<string, DeckCard>(StringComparer.Ordinal);
        foreach (var seat in Seats)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(PathOf(seat + ".json")));
            foreach (var c in doc.RootElement.GetProperty("cards").EnumerateArray())
            {
                string id = c.GetProperty("id").GetString()!;
                if (byId.TryGetValue(id, out var prev)) { byId[id] = prev with { Deck = prev.Deck + ", " + seat }; continue; }
                byId[id] = new DeckCard(id, c.GetProperty("name").GetString()!, OracleOf(c), c.GetRawText(), seat);
            }
        }
        return byId.Values.ToList();
    }

    internal static string DeckDsl()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(PathOf("dain.json")));
        return doc.RootElement.GetProperty("dsl").GetString()!;
    }

    private static CardDatabase? _db;
    /// <summary>The engine's built-in set overlaid with the four decks' cards (and the definitions the loader registers for them:
    /// tokens, Adventures, back faces).</summary>
    internal static CardDatabase Db() => _db ??= BuildDb();
    private static CardDatabase BuildDb()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        string dsl = DeckDsl();
        var cards = ReadDeckCards();
        foreach (var def in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + dsl + "\",\"cards\":[" + string.Join(",", cards.Select(c => c.Raw)) + "]}").All)
            merged[def.Id] = def;
        return new CardDatabase(merged.Values);
    }

    /// <summary>A deck card's Oracle text; 0.3.42 (N1, review 2381390): an Adventure's own text follows the card's, after "//".</summary>
    private static string OracleOf(JsonElement c)
    {
        string front = c.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        if (c.TryGetProperty("adventure", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("text", out var at) && at.GetString() is { Length: > 0 } adv)
            return front + "\n//\n" + adv;
        if (c.TryGetProperty("prepare", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("text", out var pt)) return front + "\n" + p.GetProperty("name").GetString() + "\n" + pt.GetString(); // D119
        return front;
    }

    /// <summary>The golden text: one block per deck card, sorted by id: its Oracle text, then the engine's text (an Adventure's or a
    /// back face's definition follows its card's, after "//").</summary>
    internal static string GoldenText()
    {
        var db = Db();
        var sb = new StringBuilder();
        sb.Append("# Engine card text beside Oracle text, every card of relay compiler-decks-87975a7 (regenerate: card-text-golden).\n");
        foreach (var c in ReadDeckCards())
        {
            var def = db.Get(c.Id);
            sb.Append("\n== ").Append(c.Name).Append(" [").Append(c.Id).Append("] (").Append(c.Deck).Append(")\n");
            sb.Append("Oracle:\n").Append(c.Oracle.Replace("\r", "")).Append('\n');
            sb.Append("Engine:\n").Append(Describe.Card(def, db)).Append('\n');
            foreach (var extra in new[] { def.AdventureId, def.BackFaceId })
                if (extra != null && db.TryGet(extra, out var x) && x != null)
                    sb.Append("//\n").Append(Describe.Card(x, db)).Append('\n');
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ coverage

    private static readonly string[] EnumNames = Enum.GetNames(typeof(CardEffect)).Concat(Enum.GetNames(typeof(TriggerEvent)))
        // Only CamelCase names: one-word names (Search, Sacrifice, Pump, Attach) are also English words at a sentence's start.
        .Where(n => n.Skip(1).Any(char.IsUpper)).ToArray();

    /// <summary>Why a line of text is a gap, or null: the marker, an enum name, an underscore, "triggers," or "(described below)".</summary>
    internal static string? Gap(string text)
    {
        if (text.Contains(Describe.Marker)) return "marker";
        foreach (var n in EnumNames)
            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\b" + n + @"\b")) return "enum name " + n;
        if (text.Contains('_')) return "underscore";
        if (text.Contains('@')) return "\"@\""; // a selector's own word, like "@chosen:color"
        if (text.Contains("triggers,")) return "\"triggers,\"";
        if (text.Contains("(described below)")) return "placeholder";
        return null;
    }

    /// <summary>Every gap in the text of every supported definition of <see cref="Db"/> (the four decks, the engine's src/cards.json,
    /// and the tokens, Adventures and back faces they register), as "card slot: why: text", minus the allow-list.</summary>
    internal static List<string> Violations()
    {
        var db = Db();
        var o = new List<string>();
        void Check(string id, string slot, string text)
        {
            var why = Gap(text);
            if (why != null && !AllowList.ContainsKey(id + " " + slot)) o.Add($"{id} {slot}: {why}: {text}");
        }
        foreach (var def in db.All.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            if (!def.Supported) continue;
            var parts = Describe.Parts(def, db);
            int Count(Describe.PartKind k) => parts.Count(p => p.Ref.Kind == k);
            void Slots(Describe.PartKind k, int want, string slot)
            {
                for (int i = 0; i < want; i++)
                    if (!parts.Any(p => p.Ref.Kind == k && p.Ref.Index == i) && !AllowList.ContainsKey($"{def.Id} {slot} {i}"))
                        o.Add($"{def.Id} {slot} {i}: no text");
            }
            Slots(Describe.PartKind.Keyword, def.Keywords?.Count ?? 0, "keyword");
            Slots(Describe.PartKind.Static, def.Statics?.Count ?? 0, "static");
            Slots(Describe.PartKind.CostModifier, def.CostModifiers?.Count ?? 0, "cost modifier");
            Slots(Describe.PartKind.Replacement, def.Replacements?.Count ?? 0, "replacement");
            Slots(Describe.PartKind.Trigger, def.Triggers?.Count ?? 0, "trigger");
            if (def.Activated != null)
                foreach (var a in def.Activated)
                    if (!parts.Any(p => p.Ref.Kind == Describe.PartKind.Activated && p.Ref.Index == a.Index) && !AllowList.ContainsKey($"{def.Id} activated {a.Index}"))
                        o.Add($"{def.Id} activated {a.Index}: no text");
            if (def.FreeWithCommander && Count(Describe.PartKind.AlternativeCost) == 0) o.Add($"{def.Id} alternative cost: no text"); // E9a
            if (def.SelfCostModifier != null && Count(Describe.PartKind.SelfCostModifier) == 0) o.Add($"{def.Id} self cost modifier: no text");
            // A granted ability is printed inside the static that grants it (113.10).
            for (int g = 0; g < (def.GrantedAbilities?.Count ?? 0); g++)
                if (!(def.Statics ?? new List<StaticDef>()).Any(st => st.Node == "grantAbility" && st.GrantIndex == g))
                    o.Add($"{def.Id} granted {g}: no static prints it");
            foreach (var (r, text) in parts) Check(def.Id, r.ToString(), text);
            // The engine's menu and request sentences: every activated ability's sentence, every library search's request.
            if (def.Activated != null)
                foreach (var a in def.Activated)
                {
                    Check(def.Id, $"menu {a.Index}", Describe.ActivatedSentence(def, a, db));
                    foreach (var e in a.Effects) if (e.Search != null) Check(def.Id, $"search activated {a.Index}", Describe.SearchRequestSentence(e.Search));
                }
            if (def.Search != null) Check(def.Id, "search spell", Describe.SearchRequestSentence(def.Search));
            var trs = def.Triggers ?? new List<TriggerDef>();
            for (int i = 0; i < trs.Count; i++)
                if (trs[i].Search != null) Check(def.Id, $"search trigger {i}", Describe.SearchRequestSentence(trs[i].Search!));
        }
        return o;
    }

    /// <summary>Change 4: no gap in any card's text. The allow-list is printed in full in the report (expected empty).</summary>
    [MtgTest]
    public static void Test_CardText_NoGaps()
    {
        var v = Violations();
        Assert.True(v.Count == 0, $"{v.Count} gap(s): " + string.Join(" | ", v.Take(10)));
        Assert.True(Db().All.Count(d => d.Supported) > 120, "the decks and src/cards.json loaded: " + Db().All.Count(d => d.Supported));
    }

    /// <summary>Ablation (review change 6): with the activated parts left out, coverage fails on Sol Ring's `activated 0`.</summary>
    [MtgTest]
    public static void Test_CardText_Ablation_ActivatedOff()
    {
        Describe.TestActivatedPartsOff = true;
        try { Assert.True(Violations().Contains("sol_ring activated 0: no text"), "ablation: sol_ring activated 0 reported"); }
        finally { Describe.TestActivatedPartsOff = false; }
    }

    /// <summary>Change 3: the golden file is byte-for-byte what `card-text-golden` writes.</summary>
    [MtgTest]
    public static void Test_CardText_GoldenFile()
    {
        string want = GoldenText();
        string have = File.ReadAllText(V06GridTests.RepoFile(GoldenPath), new UTF8Encoding(false));
        if (want == have) return;
        var a = want.Split('\n'); var b = have.Split('\n');
        int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        Assert.Fail($"golden/deck-card-text.txt differs at line {i + 1}: file '{(i < b.Length ? b[i] : "<end>")}', engine '{(i < a.Length ? a[i] : "<end>")}' (regenerate: card-text-golden)");
    }

    /// <summary>Q2: decks-text/ is relay compiler-decks-87975a7, byte-for-byte: its SHA256SUMS hold for every file, SOURCE.txt names it.</summary>
    [MtgTest]
    public static void Test_CardText_DecksVendored()
    {
        Assert.Contains(File.ReadAllText(PathOf("SOURCE.txt")), "87975a7");
        int n = 0;
        foreach (var line in File.ReadAllLines(PathOf("SHA256SUMS")))
        {
            if (line.Trim().Length == 0) continue;
            var parts = line.Split(new[] { ' ' }, 2);
            string file = parts[1].TrimStart(' ', '*');
            string got = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(PathOf(file)))).ToLowerInvariant();
            Assert.Equal(parts[0], got, "sha256 of decks-text/" + file);
            n++;
        }
        Assert.True(n >= 4, "SHA256SUMS lists the four decks");
    }

    /// <summary>`card-text-golden [path]`: write the golden text (to the repo file by default).</summary>
    internal static int RunGolden(string? path)
    {
        string p = path ?? V06GridTests.RepoFile(GoldenPath);
        File.WriteAllText(p, GoldenText(), new UTF8Encoding(false));
        Console.WriteLine("wrote " + p);
        return 0;
    }
}
