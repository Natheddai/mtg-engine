using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

/// <summary>Ruling 9be8fc7 §3: F3 (schema-invalid card keys/values the loader used to accept), F4 (unreachable
/// selfExcludes constraint), F5 (comparisons on decoded JSON values). Loader and reference oracle are both checked.</summary>
public static class ContractFixTests
{
    private static ManifestOracle Oracle() => new(DslCapabilities.ToJson());
    private static CardDefinition Load(string card, string ver = "0.8") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.First();

    /// <summary>Re-serialize a JSON text with every key and string value written as \uXXXX escapes (same decoded document).</summary>
    public static string EscapeAll(string json)
    {
        var sb = new StringBuilder();
        void Str(string s) { sb.Append('"'); foreach (char ch in s) sb.Append("\\u").Append(((int)ch).ToString("x4")); sb.Append('"'); }
        void W(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    sb.Append('{'); bool f = true;
                    foreach (var p in e.EnumerateObject()) { if (!f) sb.Append(','); f = false; Str(p.Name); sb.Append(':'); W(p.Value); }
                    sb.Append('}'); break;
                case JsonValueKind.Array:
                    sb.Append('['); bool g = true;
                    foreach (var x in e.EnumerateArray()) { if (!g) sb.Append(','); g = false; W(x); }
                    sb.Append(']'); break;
                case JsonValueKind.String: Str(e.GetString()!); break;
                default: sb.Append(e.GetRawText()); break;
            }
        }
        using var d = JsonDocument.Parse(json);
        W(d.RootElement);
        return sb.ToString();
    }

    // F5: the same decoded card must get the same verdict however its text is escaped, in the loader and in the oracle.
    [MtgTest]
    public static void Test_F5_EscapedKeysAndValues_SameVerdict()
    {
        var cards = V06Grid.Fillers.Concat(V06Grid.NodeFillers).Select(f => f.Json).Concat(BCards.V07).ToList();
        // A card whose verdict hangs on a string comparison in a constraint: duration "asLongAs" without `while`
        // (asLongAsNeedsWhile, an `eq` on a string), and with it.
        cards.Add("{\"id\":\"esc_a\",\"oracleId\":\"esc_a\",\"name\":\"esc_a\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,"
            + "\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"},\"duration\":\"asLongAs\"}]}");
        var oracle = Oracle();
        int n = 0;
        foreach (var c in cards)
        {
            string esc = EscapeAll(c);
            Assert.True(esc != c, "escaped text differs");
            var a = Load(c); var b = Load(esc);
            Assert.True(a.Supported == b.Supported && a.UnsupportedCause == b.UnsupportedCause, $"loader: {a.Id} {a.Supported}/{a.UnsupportedCause} vs escaped {b.Supported}/{b.UnsupportedCause} ({b.UnsupportedReason})");
            var oa = oracle.Check(c, "0.8"); var ob = oracle.Check(esc, "0.8");
            Assert.True(oa.Supported == ob.Supported && oa.Cause == ob.Cause, $"oracle: {a.Id} {oa.Supported}/{oa.Cause} vs escaped {ob.Supported}/{ob.Cause}");
            n++;
        }
        var last = Load(cards[^1]);
        Assert.True(!last.Supported && last.UnsupportedCause == RejectionCauses.Constraint, "asLongAs without while is a Constraint: " + last.UnsupportedReason);
        Console.WriteLine($"  F5: {n} cards, escaped and plain, same verdict in loader and oracle");
    }

    // Fixture finding (lines 91/164/235/...): the loader accepted schema-invalid v0.6+ cards (an unknown card key; layout "NORMAL").
    [MtgTest]
    public static void Test_F3_SchemaInvalidCardKeysAndLayoutCase_Rejected()
    {
        string ok = "{\"id\":\"k1\",\"oracleId\":\"k1\",\"name\":\"k1\",\"types\":[\"Sorcery\"]}";
        Assert.True(Load(ok).Supported, "baseline");
        var oracle = Oracle();
        foreach (var (card, cause) in new[] {
            (ok.Replace("\"types\"", "\"bogusField\":1,\"types\""), RejectionCauses.Structure),
            (ok.Replace("\"types\"", "\"layout\":\"NORMAL\",\"types\""), RejectionCauses.Vocabulary),
            (ok.Replace("\"types\"", "\"layout\":\"Split\",\"types\""), RejectionCauses.Vocabulary),
            (ok.Replace("\"types\"", "\"layout\":\"split\",\"types\""), RejectionCauses.Unimplemented) })
        {
            var d = Load(card);
            Assert.True(!d.Supported && d.UnsupportedCause == cause, $"{card}: loader {d.Supported}/{d.UnsupportedCause} want {cause}");
            var o = oracle.Check(card, "0.8");
            Assert.True(!o.Supported && o.Cause == cause, $"{card}: oracle {o.Supported}/{o.Cause} want {cause}");
        }
        // F3 proper: {"kind":"spell"} inside abilities is schema-invalid; the loader must not accept it.
        var sp = Load("{\"id\":\"k2\",\"oracleId\":\"k2\",\"name\":\"k2\",\"types\":[\"Land\"],\"abilities\":[{\"kind\":\"spell\",\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]}");
        Assert.False(sp.Supported, "kind spell in abilities is not accepted: " + sp.UnsupportedReason);
        // Lowered pre-0.6 cards load as before (case-insensitive layout, extra keys ignored): pinned by the lowering cross-check.
        Assert.True(Load(ok.Replace("\"types\"", "\"layout\":\"Normal\",\"bogusField\":1,\"types\""), "0.5").Supported, "a v0.5 file reads as before");
        // A single-card file carries schemaVersion on the card object: not a card field.
        Assert.True(DslLoader.LoadFromJson(ok.Replace("{\"id\"", "{\"schemaVersion\":\"0.8\",\"id\"")).All.First().Supported, "single-card file");
    }

    // F4: every generated selfExcludes_* constraint can be the deciding rejection (its field shares a position with `self`).
    [MtgTest]
    public static void Test_F4_SelfExcludes_OnlyReachableConstraints()
    {
        using var m = JsonDocument.Parse(DslCapabilities.ToJson());
        var v = m.RootElement.GetProperty("v06");
        var fields = v.GetProperty("selector").GetProperty("fields");
        var selfPos = fields.GetProperty("self").GetProperty("positions").EnumerateArray().Select(x => x.GetString()!).ToHashSet();
        var ids = v.GetProperty("constraints").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).Where(i => i.StartsWith("selfExcludes_")).ToList();
        Assert.False(ids.Contains("selfExcludes_definition"), "removed: `definition` (conditionObject) never shares a position with `self`");
        foreach (var id in ids)
        {
            string f = id.Substring("selfExcludes_".Length);
            var pos = fields.GetProperty(f).GetProperty("positions").EnumerateArray().Select(x => x.GetString()!).ToList();
            Assert.True(pos.Any(selfPos.Contains), $"{id}: shares a position with self");
        }
        // A reachable one decides a verdict: target {self, other} on a pump is rejected by selfExcludes_other.
        var card = BCards.V07.First(j => j.Contains("\"zorvax_brute\"")).Replace("{\"self\":true}", "{\"self\":true,\"other\":true}");
        var d = Load(card);
        Assert.True(!d.Supported && d.UnsupportedCause == RejectionCauses.Constraint && d.UnsupportedReason!.Contains("selfExcludes_other"), d.UnsupportedReason ?? "supported");
    }
}
