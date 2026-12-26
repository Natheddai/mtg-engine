// Loader <=> manifest-oracle proof for DSL v0.6 (walkthrough 5.4, ruling 1cad938 slice A gate 4/5):
//   1. per-slot grid  2. spell-triple grid (0.2.19, re-proven through v0.6)  3. closed subtype table, every entry
//   4. all-pairs across slots  5. 20,000 seeded random cards  6. the named ablations, each shown failing
//   7. keyword expansions through the same oracle  8. table self-consistency  9. amount evaluation dispatch.
// The oracle (ManifestOracle) reads only the serialized manifest; the loader is the real DslLoader.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

public static class V06GridTests
{
    private static readonly ManifestOracle Oracle = new(V06Grid.Manifest);

    public sealed class Tally { public int Cells; public List<string> Mismatches = new(); }

    private static (bool, string?) OracleVerdict(ManifestOracle o, string card)
    {
        var r = o.Check(card);
        return (r.Supported, r.Cause);
    }

    private static void Compare(ManifestOracle o, string label, string card, Tally t)
    {
        t.Cells++;
        var lv = V06Grid.Loader(card);
        if (lv.Cause == "Throw") lv = (false, "Structure"); // the pre-0.6 loader throws on a missing required string; the oracle calls that Structure
        var ov = OracleVerdict(o, card);
        if (lv.Item1 != ov.Item1 || (!lv.Item1 && lv.Item2 != ov.Item2))
            t.Mismatches.Add($"{label}: loader={V06Grid.Show(lv)} oracle={V06Grid.Show(ov)} card={card}");
    }

    private static void Expect(Tally t, string what)
    {
        if (t.Mismatches.Count > 0)
            Assert.Fail($"{what}: {t.Mismatches.Count}/{t.Cells} cells disagree. First: " + string.Join(" || ", t.Mismatches.Take(4)));
    }

    // ------------------------------------------------------------------ 0. baselines
    [MtgTest]
    public static void Test_V06_Baselines_AgreeAndRun()
    {
        foreach (var f in V06Grid.Fillers)
        {
            var lv = V06Grid.Loader(f.Json); var ov = OracleVerdict(Oracle, f.Json);
            Assert.Equal(V06Grid.Show(lv), V06Grid.Show(ov), $"baseline {f.Name}");
            // 0.3.5 (AE): the keyword baseline is equip, now implemented, so it is a supported card like the others.
            Assert.True(lv.Item1, $"baseline {f.Name} must be a supported card: {V06Grid.Show(lv)}");
        }
    }

    // ------------------------------------------------------------------ 1. per-slot grid
    [MtgTest]
    public static void Test_V06_Grid_PerSlot_LoaderEqualsOracle()
    {
        var t = new Tally();
        foreach (var f in V06Grid.AllFillers)
            foreach (var slot in V06Grid.Catalog(f))
                foreach (var v in slot.Variants)
                    Compare(Oracle, $"{f.Name}/{slot.Path}={v ?? "(remove)"}", V06Grid.ApplyEdit(f.Json, slot.Path, v), t);
        Console.WriteLine($"  v06 per-slot grid: {t.Cells} cells over {V06Grid.AllFillers.Length} baselines");
        Assert.True(t.Cells >= 1000, $"grid too small: {t.Cells}");
        Expect(t, "per-slot grid");
    }

    // ------------------------------------------------------------------ 2. spell triples
    [MtgTest]
    public static void Test_V06_Grid_SpellTriples_ThroughV06()
    {
        var t = new Tally();
        var triples = new HashSet<(string, string, string)>(JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("spellTriples").EnumerateArray()
            .Select(x => (x.GetProperty("node").GetString()!, x.GetProperty("target").GetString()!, x.GetProperty("targets").GetString()!)));
        var m = JsonDocument.Parse(V06Grid.Manifest).RootElement;
        var words = m.GetProperty("v06").GetProperty("selector").GetProperty("shorthands").GetProperty("target").EnumerateObject().ToList();
        var targets = m.GetProperty("spellTargets").EnumerateArray().Select(x => x.GetString()!).ToList();
        var spell = V06Grid.Fillers.First(f => f.Name == "spell");
        var nodes = m.GetProperty("v06").GetProperty("effects").EnumerateObject().Select(x => x.Name).ToList();
        int checkedValid = 0, laterListed = 0;
        foreach (var node in nodes)
            foreach (var w in words)
                foreach (var tg in targets)
                {
                    var eff = JsonNode.Parse(V06Grid.BaseEffect(node, "spell"))!.AsObject();
                    eff["target"] = JsonNode.Parse(w.Value.GetString()!);
                    string card = V06Grid.Apply(spell.Json, ("spell.effects[0]", eff.ToJsonString()), ("spell.targets", $"\"{tg}\""));
                    Compare(Oracle, $"triple {node}/{w.Name}/{tg}", card, t);
                    bool sup = V06Grid.Loader(card).Item1;
                    // G1 (0.3.14): this grid's files are stamped 0.6, so a cell needing a later MINOR (a `valuesSince` value, a selector
                    // field with `since`) is rejected; those triples load at their own version (GTests).
                    bool later = LaterThan06(m, tg, w.Value.GetString()!) || NodeLaterThan06(m, node);
                    Assert.Equal(triples.Contains((node, w.Name, tg)) && !later, sup, $"supported <=> spellTriples for ({node},{w.Name},{tg})");
                    if (sup) checkedValid++;
                    if (later && triples.Contains((node, w.Name, tg))) laterListed++;
                }
        Assert.Equal(triples.Count, checkedValid + laterListed, "every manifest triple loads supported through v0.6 (at its own version)");
        Assert.Equal(6, laterListed, "Concerted Care's triple needs 0.14 (Easy Pickings' set is v0.6 selector vocabulary); 0.3.35's grantKeyword/pump on targetCreature need their nodes (0.7); 0.3.47's three destroy words need 0.31");
        Console.WriteLine($"  v06 triple grid: {t.Cells} cells, {checkedValid} supported");
        Expect(t, "spell triple grid");
    }

    /// <summary>G1: whether a spell `targets` value or a target selector needs a schema MINOR above 0.6 (manifest `valuesSince` /
    /// selector field `since`).</summary>
    /// <summary>0.3.35: an effect node that exists from a later MINOR (manifest v06.effects[node].since: pump and grantKeyword are 0.7).</summary>
    private static bool NodeLaterThan06(JsonElement m, string node)
        => m.GetProperty("v06").GetProperty("effects").GetProperty(node).TryGetProperty("since", out var s) && s.ValueKind == JsonValueKind.String
           && int.Parse(s.GetString()!.Split('.')[1]) > 6;

    private static bool LaterThan06(JsonElement m, string targets, string selectorJson)
    {
        static bool After06(string v) => int.Parse(v.Split('.')[1]) > 6;
        var tf = m.GetProperty("v06").GetProperty("abilityKinds").GetProperty("spell").GetProperty("fields").GetProperty("targets");
        if (tf.TryGetProperty("valuesSince", out var vs) && vs.TryGetProperty(targets, out var v) && After06(v.GetString()!)) return true;
        var fields = m.GetProperty("v06").GetProperty("selector").GetProperty("fields");
        foreach (var p in JsonDocument.Parse(selectorJson).RootElement.EnumerateObject())
            if (fields.TryGetProperty(p.Name, out var f) && f.TryGetProperty("since", out var s) && s.ValueKind == JsonValueKind.String && After06(s.GetString()!)) return true;
        return false;
    }

    // ------------------------------------------------------------------ 3. the closed subtype table, every entry
    [MtgTest]
    public static void Test_V06_Subtypes_EveryEntry_CardSideAndSelectorSide()
    {
        var t = new Tally();
        var subs = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("subtypes").EnumerateArray().Select(x => x.GetString()!).ToList();
        Assert.True(subs.Count >= 500, "subtype table present in the manifest");
        var spell = V06Grid.Fillers.First(f => f.Name == "spell");
        var trig = V06Grid.Fillers.First(f => f.Name == "triggered");
        foreach (var s in subs)
        {
            string q = JsonSerializer.Serialize(s);
            Compare(Oracle, "card subtype " + s, V06Grid.Apply(trig.Json, ("subtypes", $"[{q}]")), t);
            Assert.True(V06Grid.Loader(V06Grid.Apply(trig.Json, ("subtypes", $"[{q}]"))).Item1, "card subtype accepted: " + s);
            Compare(Oracle, "selector subtype " + s, V06Grid.Apply(spell.Json, ("spell.effects[0].target", $"{{\"mode\":\"target\",\"of\":\"permanent\",\"subtypes\":[{q}]}}")), t);
            Compare(Oracle, "selector subtype wrong case " + s, V06Grid.Apply(spell.Json, ("spell.effects[0].target", $"{{\"mode\":\"target\",\"of\":\"permanent\",\"subtypes\":[{JsonSerializer.Serialize(s.ToLowerInvariant() == s ? s.ToUpperInvariant() : s.ToLowerInvariant())}]}}")), t);
        }
        Console.WriteLine($"  v06 subtype cells: {t.Cells} ({subs.Count} subtypes)");
        Expect(t, "subtype table");
    }

    // ------------------------------------------------------------------ 4. all-pairs across slots
    private static List<(string, string?)> Reps(V06Grid.Slot s, int max)
    {
        var all = s.Variants;
        if (all.Count <= max) return all.Select(v => (s.Path, v)).ToList();
        var r = new List<(string, string?)>();
        for (int i = 0; i < max; i++) r.Add((s.Path, all[i * (all.Count - 1) / (max - 1)]));
        return r.Distinct().ToList();
    }

    private static bool Conflicts(string a, string b) => a == b || a.StartsWith(b + ".") || a.StartsWith(b + "[") || b.StartsWith(a + ".") || b.StartsWith(a + "[");

    public static Tally AllPairs(ManifestOracle o, string? onlyFiller = null, int max = 6)
    {
        var t = new Tally();
        foreach (var f in V06Grid.AllFillers.Where(f => onlyFiller == null || f.Name == onlyFiller))
        {
            int cap = V06Grid.NodeFillers.Contains(f) ? Math.Min(max, 3) : max; // node fillers: 3 representatives per slot
            var slots = V06Grid.Catalog(f);
            for (int i = 0; i < slots.Count; i++)
                for (int j = i + 1; j < slots.Count; j++)
                {
                    if (Conflicts(slots[i].Path, slots[j].Path)) continue;
                    foreach (var a in Reps(slots[i], cap))
                        foreach (var b in Reps(slots[j], cap))
                        {
                            string card = V06Grid.ApplyEdit(V06Grid.ApplyEdit(f.Json, a.Item1, a.Item2), b.Item1, b.Item2);
                            Compare(o, $"{f.Name}: {a.Item1}={a.Item2 ?? "(remove)"} & {b.Item1}={b.Item2 ?? "(remove)"}", card, t);
                        }
                }
        }
        return t;
    }

    [MtgTest]
    public static void Test_V06_AllPairs_LoaderEqualsOracle()
    {
        var t = AllPairs(Oracle);
        Console.WriteLine($"  v06 all-pairs: {t.Cells} cells");
        Assert.True(t.Cells >= 10000, $"all-pairs too small: {t.Cells}");
        Expect(t, "all-pairs");
    }

    // ------------------------------------------------------------------ 5. seeded random composition
    // Sampling bias (not part of the verdict): cross-slot constraints only bite when BOTH slots hold well-formed values, so a draw takes
    // a well-formed variant (cause none or Unimplemented when applied alone, judged by the oracle) 60% of the time, an ability-level slot
    // 75% of the time, and the first/last (remove, null, bogus, extremes) of a slot's variants a third of the rest. Seeded SplitMix64.
    private static readonly Dictionary<V06Grid.Filler, List<(V06Grid.Slot Slot, List<int> Good)>> poolCache = new();

    private static List<(V06Grid.Slot Slot, List<int> Good)> Pool(ManifestOracle o, V06Grid.Filler f)
    {
        lock (poolCache)
        {
            if (poolCache.TryGetValue(f, out var c)) return c;
            var l = new List<(V06Grid.Slot, List<int>)>();
            foreach (var s in V06Grid.Catalog(f))
            {
                var good = new List<int>();
                for (int i = 0; i < s.Variants.Count; i++)
                {
                    var r = Oracle.Check(V06Grid.ApplyEdit(f.Json, s.Path, s.Variants[i]));
                    if (r.Supported || r.Cause == "Unimplemented") good.Add(i);
                }
                l.Add((s, good));
            }
            poolCache[f] = l;
            return l;
        }
    }

    public static Tally Random(ManifestOracle o, int draws, ulong seed, bool stopAtFirstMismatch = false)
    {
        var t = new Tally();
        var r = new V06Grid.Rand(seed);
        var fillers = V06Grid.AllFillers;
        for (int n = 0; n < draws && !(stopAtFirstMismatch && t.Mismatches.Count > 0); n++)
        {
            var f = fillers[r.Next(fillers.Length)];
            var pool = Pool(o, f);
            var abilityPool = pool.Where(p => p.Slot.Path.StartsWith(f.Prefix)).ToList();
            string card = f.Json;
            int edits = 1 + r.Next(4);
            var desc = new List<string>();
            for (int k = 0; k < edits; k++)
            {
                var (s, good) = (r.Next(4) != 0 && abilityPool.Count > 0 ? abilityPool[r.Next(abilityPool.Count)] : pool[r.Next(pool.Count)]);
                int vi;
                if (good.Count > 0 && r.Next(10) < 6) vi = good[r.Next(good.Count)];
                else if (r.Next(3) == 0) vi = r.Next(2) == 0 ? r.Next(Math.Min(4, s.Variants.Count)) : s.Variants.Count - 1 - r.Next(Math.Min(4, s.Variants.Count));
                else vi = r.Next(s.Variants.Count);
                card = V06Grid.ApplyEdit(card, s.Path, s.Variants[vi]);
                desc.Add($"{s.Path}={s.Variants[vi] ?? "(remove)"}");
            }
            Compare(o, $"random#{n} {f.Name}: " + string.Join(" & ", desc), card, t);
        }
        return t;
    }

    [MtgTest]
    public static void Test_V06_Random20000_LoaderEqualsOracle()
    {
        var t = Random(Oracle, 20000, 0x6A09E667F3BCC908UL);
        Console.WriteLine($"  v06 random: {t.Cells} cards, seed 0x6A09E667F3BCC908");
        Assert.Equal(20000, t.Cells);
        Expect(t, "random layer");
    }

    // ------------------------------------------------------------------ 6. ablations (each must FAIL when the manifest lies)
    [MtgTest]
    public static void Test_V06_Ablation_DropSelectorFieldPosition_FlipsGridCell()
    {
        // `types` removed from the target position: the manifest now under-reports; the cell `types` at target must flip.
        string lie = V06Grid.Tamper(m =>
        {
            var pos = m["v06"]!["selector"]!["fields"]!["types"]!["positions"]!.AsArray();
            for (int i = pos.Count - 1; i >= 0; i--) if (pos[i]!.GetValue<string>() == "target") pos.RemoveAt(i);
        });
        var t = new Tally();
        var o = new ManifestOracle(lie);
        var f = V06Grid.Fillers.First(x => x.Name == "spell");
        foreach (var slot in V06Grid.Catalog(f).Where(s => s.Path == "spell.effects[0].target"))
            foreach (var v in slot.Variants) Compare(o, slot.Path + "=" + v, V06Grid.ApplyEdit(f.Json, slot.Path, v), t);
        Assert.True(t.Mismatches.Count > 0, "ablation must flip at least one grid cell");
        Assert.True(t.Mismatches.Any(x => x.Contains("Position")), "and the flipped cell is a Position verdict");
    }

    [MtgTest]
    public static void Test_V06_Ablation_AddEffectNodeWithoutSlotSignature_ThrowsAtStartup()
    {
        var d = V06Tables.Default;
        d.SelfCheck();
        var ak = d.AbilityKinds["activated"];
        var bad = d with { AbilityKinds = new Dictionary<string, AbilityKind>(d.AbilityKinds) { ["activated"] = ak with { Effects = ak.Effects.Append("noSuchNode").ToArray() } } };
        bool threw = false;
        try { bad.SelfCheck(); } catch (InvalidOperationException e) { threw = e.Message.Contains("noSuchNode"); }
        Assert.True(threw, "an effect node listed for an ability kind with no slot signature throws in SelfCheck");
    }

    private const int AblationDraws = 200000;

    [MtgTest]
    public static void Test_V06_Ablation_DeleteConstraint_RandomLayerFails()
    {
        foreach (var id in new[] { "asLongAsNeedsWhile", "watcherEventSourceIsPermanent", "sorceryTimingNotFromHand" } /* 0.3.8: selfScopedTriggerNeedsSelfSource retired (E2) */)
        {
            string lie = V06Grid.Tamper(m =>
            {
                var cs = m["v06"]!["constraints"]!.AsArray();
                for (int i = cs.Count - 1; i >= 0; i--) if (cs[i]!["id"]!.GetValue<string>() == id) cs.RemoveAt(i);
            });
            // 0.3.38: 100,000 draws, stopping at the first disagreement (batch 3's new selector fields and effect nodes dilute the
            // slot pool, so a deleted constraint was first caught past draw 20,000).
        // 0.3.42: 200,000 draws (batch 4's attachThenReflexive shape and reflexive node dilute it again; asLongAsNeedsWhile is
        // caught at draw 152,258 on the fixed seed).
            var t = Random(new ManifestOracle(lie), AblationDraws, 0x6A09E667F3BCC908UL, stopAtFirstMismatch: true);
            Assert.True(t.Mismatches.Count > 0, $"deleting constraint '{id}' must fail the random layer within {AblationDraws} draws");
            Console.WriteLine($"  v06 ablation delete {id}: caught at draw {t.Cells}");
        }
    }

    [MtgTest]
    public static void Test_V06_Ablation_SwapConstraintPredicate_RandomLayerFails()
    {
        string lie = V06Grid.Tamper(m =>
        {
            foreach (var c in m["v06"]!["constraints"]!.AsArray())
                if (c!["id"]!.GetValue<string>() == "sorceryTimingNotFromHand") c["if"]![1]!["op"] = "ne"; // zone != hand instead of zone == hand
        });
        var t = Random(new ManifestOracle(lie), AblationDraws, 0x6A09E667F3BCC908UL, stopAtFirstMismatch: true);
        Assert.True(t.Mismatches.Count > 0, "swapping a constraint's predicate must fail the random layer");
        Console.WriteLine($"  v06 ablation swap: caught at draw {t.Cells}");
    }

    [MtgTest]
    public static void Test_V06_Ablation_OtherLies_EachCaught()
    {
        // each lie is a different table: a defined-but-unimplemented value marked implemented, a node listed as implemented
        // that is not, a cost kind dropped, an amount kind position added, a shorthand removed.
        var lies = new Dictionary<string, Action<JsonNode>>
        {
            // 0.3.1 (slice B1): draw in activated and sorcery timing became true, so the lies moved to what B1 still lacks.
            // 0.3.5 (AE): attach in activated became true; the lie moved to unattach, which AE still lacks.
            ["unattach listed implemented for activated"] = m => m["v06"]!["abilityKinds"]!["activated"]!["effectsImplemented"]!.AsArray().Add("unattach"),
            ["selfState condition marked supported"] = m => m["v06"]!["conditions"]!["kinds"]!["selfState"]!["supported"] = true,
            ["x amount marked supported"] = m => m["v06"]!["amount"]!["kinds"]!["x"]!["supported"] = true,
            ["shorthand targetAny removed"] = m => m["v06"]!["selector"]!["shorthands"]!["target"]!.AsObject().Remove("targetAny"),
            ["cost payLife dropped"] = m => m["v06"]!["costs"]!["kinds"]!.AsObject().Remove("payLife"),
            ["poison counters marked implemented"] = m => m["v06"]!["effects"]!["addCounters"]!["slots"]!["kind"]!["implemented"]!.AsArray().Add("poison"),
        };
        foreach (var (name, edit) in lies)
        {
            var o = new ManifestOracle(V06Grid.Tamper(edit));
            var t = new Tally();
            foreach (var f in V06Grid.AllFillers)
                foreach (var slot in V06Grid.Catalog(f))
                    foreach (var v in slot.Variants) Compare(o, $"{f.Name}/{slot.Path}={v ?? "(remove)"}", V06Grid.ApplyEdit(f.Json, slot.Path, v), t);
            if (t.Mismatches.Count == 0) t = AllPairs(o, null, 4);
            Assert.True(t.Mismatches.Count > 0, $"ablation '{name}' must be caught by the grid layers");
        }
    }

    [MtgTest]
    public static void Test_V06_Ablation_SchemaFieldWithoutVersionCut_FailsSchemaDiff()
    {
        // I13: a schema addition absorbed into an existing version name must report versionOk:false.
        string oldS = File.ReadAllText(RepoFile("src/schema/card-dsl.v0.6.json"));
        var n = JsonNode.Parse(oldS)!;
        n["$defs"]!.AsObject()["duration"]!.AsObject()["enum"]!.AsArray().Add("untilYourNextTurn"); // schema gains a value, version name unchanged
        string json = SchemaDiff.CompareJson(oldS, n.ToJsonString());
        Assert.Contains(json, "\"versionOk\": false");
        Assert.Contains(SchemaDiff.CompareJson(oldS, oldS), "\"versionOk\": true");
    }

    // ------------------------------------------------------------------ 7. keyword expansions go through the oracle
    [MtgTest]
    public static void Test_V06_KeywordExpansions_PassTheSameOracle()
    {
        var t = new Tally();
        var exp = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("keywordExpansions");
        var creature = V06Grid.Fillers.First(f => f.Name == "keyword").Json; // an Equipment since 0.3.5 T1
        int templates = 0;
        foreach (var kw in exp.EnumerateObject())
        {
            string card = V06Grid.Apply(creature, ("abilities[0].keyword", JsonSerializer.Serialize(kw.Name)));
            Compare(Oracle, "keyword " + kw.Name, card, t);
            var lv = V06Grid.Loader(card);
            // 0.3.26: bushido is a v0.19 value (valuesSince); this grid writes v0.6 files, so it is Vocabulary here. Its expansion
            // and the oracle at v0.19 are pinned in CommanderTriggerTests (Test_CT_Loader_*, Test_CT_Manifest_And_OracleGrid).
            if (kw.Name == "bushido") { Assert.Equal("rejected:Vocabulary", V06Grid.Show(lv), "keyword 'bushido' is v0.19 vocabulary"); continue; }
            // 0.3.42: myriad is a v0.28 value (and its attackingCopies node a v0.28 node); pinned in Batch4MyriadTests.
            if (kw.Name == "myriad") { Assert.Equal("rejected:Vocabulary", V06Grid.Show(lv), "keyword 'myriad' is v0.28 vocabulary"); continue; }
            if (kw.Name == "equip") Assert.Equal("supported", V06Grid.Show(lv), "keyword 'equip' is implemented (0.3.5 AE)");
            else Assert.Equal("rejected:Unimplemented", V06Grid.Show(lv), $"keyword '{kw.Name}' is structurally valid and not yet implemented");
            // the expanded abilities, written out by hand, take the same path
            using var tmpl = JsonDocument.Parse(kw.Value.GetString()!.Replace("\"$costs\"", "[{\"cost\":\"mana\",\"amount\":\"{2}\"}]"));
            foreach (var a in tmpl.RootElement.EnumerateArray())
            {
                templates++;
                string hand = V06Grid.Apply(creature, ("abilities[0]", a.GetRawText()));
                Compare(Oracle, "expansion " + kw.Name, hand, t);
                // 0.3.5 (AE): an expanded ability that is exactly equip's (an activated attach, no activateIf) is implemented;
                // every other expanded ability (reconfigure's unattach, living weapon's trigger) is still Unimplemented.
                bool equipShape = a.GetProperty("kind").GetString() == "activated" && !a.TryGetProperty("activateIf", out _)
                    && a.GetProperty("effects").GetArrayLength() == 1 && a.GetProperty("effects")[0].GetProperty("node").GetString() == "attach";
                Assert.Equal(equipShape ? "supported" : "rejected:Unimplemented", V06Grid.Show(V06Grid.Loader(hand)),
                    $"expansion of '{kw.Name}' has no structural failure below Unimplemented (an equip-shaped ability is implemented, 0.3.5 AE)");
                var causes = Oracle.Check(hand).Causes.Distinct().ToList();
                Assert.True(causes.All(c => c == "Unimplemented"), $"expansion of '{kw.Name}' fails only as Unimplemented: {string.Join(",", causes)}");
            }
        }
        Assert.True(templates >= 4, "every expansion template exercised");
        Expect(t, "keyword expansions");
    }

    // ------------------------------------------------------------------ 8. tables and manifest
    [MtgTest]
    public static void Test_V06_Tables_SelfConsistent_AndManifestIsTheirProjection()
    {
        V06Tables.Default.SelfCheck();
        var m = JsonDocument.Parse(V06Grid.Manifest).RootElement;
        Assert.Equal("0.3.79", m.GetProperty("engine").GetString());
        Assert.Equal("0.48", m.GetProperty("dsl").GetString());
        Assert.Equal(string.Join(",", RejectionCauses.All), string.Join(",", m.GetProperty("rejectionCauses").EnumerateArray().Select(x => x.GetString())));
        Assert.Equal(string.Join(",", RejectionCauses.All), string.Join(",", m.GetProperty("v06").GetProperty("causes").EnumerateArray().Select(x => x.GetString())));
        var v = m.GetProperty("v06");
        foreach (var k in new[] { "positions", "subtypes", "selector", "amount", "costs", "conditions", "abilityKinds", "effects", "staticNodes", "triggerShapes", "keywordExpansions", "constraints" })
            Assert.True(v.TryGetProperty(k, out _), "manifest v06 key " + k);
        // every defined position appears; positions with no hosting slot in 0.3.0 are reported by the next test
        Assert.Equal(18, v.GetProperty("positions").GetArrayLength()); // 0.3.68: + abilitySource; 0.3.66: + castFree; 0.3.8: + damageRecipient; 0.3.16: + search; 0.3.21: + costAffected; 0.3.22: + costTargets; 0.3.37: + effectSource; 0.3.38: + spellSpent, couldProduce
        // triggerShapes in the manifest is the table TryTrigger reads
        Assert.Equal(DslVocabulary.TriggerShapes["damage"].Length + DslVocabulary.TriggerShapesSince.Keys.Count(k => k.StartsWith("damage.")), v.GetProperty("triggerShapes").GetProperty("damage").GetArrayLength()); // 0.3.30: the v06 view adds the since-words
    }

    [MtgTest]
    public static void Test_V06_Constraints_AreData_OracleNamesNone()
    {
        string src = File.ReadAllText(RepoFile("src/MtgEngine.Tests/ManifestOracle.cs"));
        var ids = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("constraints").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToList();
        Assert.True(ids.Count >= 10, "constraints exported");
        foreach (var id in ids) Assert.False(src.Contains(id), $"oracle source names constraint '{id}'");
        foreach (var c in JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06").GetProperty("constraints").EnumerateArray())
        {
            Assert.True(c.GetProperty("scope").GetString() is "card" or "ability" or "selector", "closed scope");
            Assert.True(c.GetProperty("kind").GetString() is "implies" or "forbids", "closed kind");
            foreach (var m in c.GetProperty("if").EnumerateArray().Concat(c.GetProperty("then").EnumerateArray()))
                Assert.True(m.GetProperty("op").GetString() is "eq" or "ne" or "in" or "present" or "absent", "closed op");
        }
    }

    [MtgTest]
    public static void Test_V06_UnreachablePositions_AreExactlyThoseWithNoHostSlot()
    {
        // A position is "hosted" when some slot in the tables (or a constraint-free nested position) uses it. Positions that no slot
        // hosts in 0.3.0 are legal rows in selector.fields but cannot be exercised by any card yet. The set is pinned so a slice that
        // adds a host slot must also add grid coverage (and a slice that removes one is noticed).
        var v = JsonDocument.Parse(V06Grid.Manifest).RootElement.GetProperty("v06");
        var hosted = new HashSet<string>();
        void Scan(JsonElement specs) { foreach (var s in specs.EnumerateObject()) { if (s.Value.TryGetProperty("position", out var p)) hosted.Add(p.GetString()!); if (s.Value.TryGetProperty("fields", out var f)) Scan(f); } }
        foreach (var a in v.GetProperty("abilityKinds").EnumerateObject()) Scan(a.Value.GetProperty("fields"));
        foreach (var e in v.GetProperty("effects").EnumerateObject()) Scan(e.Value.GetProperty("slots"));
        foreach (var c in v.GetProperty("costs").GetProperty("kinds").EnumerateObject()) Scan(c.Value.GetProperty("params"));
        foreach (var c in v.GetProperty("conditions").GetProperty("kinds").EnumerateObject()) Scan(c.Value.GetProperty("params"));
        foreach (var a in v.GetProperty("amount").GetProperty("kinds").EnumerateObject()) if (a.Value.TryGetProperty("params", out var ps)) Scan(ps);
        var unhosted = v.GetProperty("positions").EnumerateArray().Select(x => x.GetString()!).Where(p => !hosted.Contains(p)).OrderBy(x => x).ToList();
        Assert.Equal("resolutionAffected,staticCount", string.Join(",", unhosted));
    }

    // ------------------------------------------------------------------ 9. amount evaluation dispatches on the table
    [MtgTest]
    public static void Test_V06_AmountEvaluator_DispatchesOnEvaluatedAt()
    {
        using var two = JsonDocument.Parse("{\"kind\":\"fixed\",\"n\":2}");
        Assert.Equal(2, AmountEvaluator.Evaluate(two.RootElement));
        using var bare = JsonDocument.Parse("3");
        Assert.Equal(3, AmountEvaluator.Evaluate(bare.RootElement));
        using var x = JsonDocument.Parse("{\"kind\":\"x\"}");
        Assert.Equal(9, AmountEvaluator.Evaluate(x.RootElement, new AmountEvaluator.Context(AnnouncedX: 9)));
        bool threw = false;
        try { AmountEvaluator.Evaluate(x.RootElement); } catch (InvalidOperationException) { threw = true; }
        Assert.True(threw, "x needs an announced value");
        // ablation: change the table value and the behaviour follows (the evaluator reads the table, not a literal)
        var d = V06Tables.Default;
        var moved = d with { AmountKinds = new Dictionary<string, AmountKind>(d.AmountKinds) { ["fixed"] = d.AmountKinds["fixed"] with { EvaluatedAt = "resolve" } } };
        threw = false;
        try { AmountEvaluator.Evaluate(two.RootElement, null, moved); } catch (InvalidOperationException) { threw = true; }
        Assert.True(threw, "fixed re-timed to 'resolve' in the table now needs a resolution context");
        using var cnt = JsonDocument.Parse("{\"kind\":\"count\",\"of\":{\"of\":\"permanent\"}}");
        Assert.Equal(4, AmountEvaluator.Evaluate(cnt.RootElement, new AmountEvaluator.Context(CountAtResolution: _ => 4)));
        Assert.Equal("announce", AmountEvaluator.EvaluatedAt("x"));
        Assert.Equal("resolve", AmountEvaluator.EvaluatedAt("count"));
        Assert.Equal("parse", AmountEvaluator.EvaluatedAt("fixed"));
    }

    // ------------------------------------------------------------------ helpers
    public static string RepoFile(string rel)
    {
        if (TestHelpers.EmbeddedOnly) throw new InvalidOperationException($"check-card reads only its argument (D0), not {rel}"); // so a check run inside the repo fails as the published one would
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, rel))) return Path.Combine(dir.FullName, rel);
        if (File.Exists(rel)) return rel;
        throw new FileNotFoundException(rel);
    }
}
