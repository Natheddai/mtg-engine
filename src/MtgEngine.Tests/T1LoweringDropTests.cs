// T1 (ruling 8f3814e): the pre-0.6 lowering never drops a content-bearing field silently. Every field it removes or
// overwrites is a named loader rejection (`<node>.<field>`, cause Unimplemented); the one identity drop is addMana amount 1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MtgEngine.Tests;

public static class T1LoweringDropTests
{
    private static string Doc(string version, params string[] cards)
        => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Mini(string id, string kinds, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "-test-001\",\"name\":\"" + id + "\",\"types\":[" + kinds + "]" + extra + "}";

    private const string RubyLand = ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":2,\"target\":\"you\"}]}]";

    /// <summary>The audit, pinned: per pre-0.6 schema version (0.1-0.5) and effect node, the schema-allowed fields with no
    /// v0.6 slot (a 0.7+ slot does not count). Today exactly addMana.amount in every version. A schema-valid pre-0.6 card can
    /// lose no other effect field in lowering; schema-invalid keys are covered by the generic rule (Test_T1_AnyDroppedKey...).</summary>
    [MtgTest]
    public static void Test_T1_LoweringDropAudit_MatchesPreV06Schemas()
    {
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) throw new SkipException("repo root not found; the pre-0.6 schemas are read from src/schema");
        var nodes = V06Tables.Default.EffectNodes;
        foreach (var v in new[] { "0.1", "0.2", "0.3", "0.4", "0.5" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "src", "schema", $"card-dsl.v{v}.json")));
            var defs = doc.RootElement.GetProperty("$defs");
            var fields = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Walk(JsonElement x)
            {
                if (x.ValueKind != JsonValueKind.Object) return;
                if (x.TryGetProperty("oneOf", out var one)) { foreach (var o in one.EnumerateArray()) Walk(o); return; }
                if (x.TryGetProperty("$ref", out var r)) { Walk(defs.GetProperty(r.GetString()!.Split('/').Last())); return; }
                if (!x.TryGetProperty("properties", out var props) || !props.TryGetProperty("node", out var nd)) return;
                var names = nd.TryGetProperty("const", out var c) ? new[] { c.GetString()! }
                          : nd.TryGetProperty("enum", out var en) ? en.EnumerateArray().Select(e => e.GetString()!).ToArray() : Array.Empty<string>();
                foreach (var n in names)
                {
                    if (!fields.TryGetValue(n, out var set)) fields[n] = set = new SortedSet<string>(StringComparer.Ordinal);
                    foreach (var p in props.EnumerateObject()) if (p.Name != "node") set.Add(p.Name);
                }
            }
            Walk(defs.GetProperty("effect"));
            Assert.True(fields.Count > 5, $"v{v}: the effect walk must find the node variants (found {fields.Count})");
            var drops = new List<string>();
            foreach (var (n, set) in fields)
                if (nodes.TryGetValue(n, out var spec))
                    foreach (var f in set)
                        if (!(n == "createToken" && f == "supertypes") && (!spec.Slots.TryGetValue(f, out var s) || s.Since != null)) drops.Add(n + "." + f);
            Assert.Equal("addMana.amount", string.Join(",", drops));
        }
    }

    /// <summary>addMana amount 2 on a v0.5 land was silently lowered to one mana. Now rejected by name, cause Unimplemented.
    /// Ablation: the lowered card, loaded as v0.6 without the T1 rule, is supported and adds ONE red, which is the silent
    /// drop the rule exists to stop (load-bearing).</summary>
    [MtgTest]
    public static void Test_T1_AddManaAmount2_RejectedByName_Ablation()
    {
        var card = Mini("ruby", "\"Land\"", RubyLand);
        var def = DslLoader.LoadFromJson(Doc("0.5", card)).Get("ruby");
        Assert.False(def.Supported, "addMana amount 2 must not load");
        Assert.Equal("addMana.amount not implemented (pre-0.6 field with no v0.6 slot)", def.UnsupportedReason);
        Assert.Equal(RejectionCauses.Unimplemented, def.UnsupportedCause);

        using var src = JsonDocument.Parse(card);
        var lowered = DslLowering.ToV06(src.RootElement, out var dropped);
        Assert.Equal("addMana.amount", string.Join(",", dropped));
        var ablated = DslLoader.LoadFromJson(Doc("0.6", lowered.ToJsonString())).Get("ruby");
        Assert.True(ablated.Supported, "ablation: the lowered card loads (reason: " + ablated.UnsupportedReason + ")");
        int amount = ablated.Activated is { Count: > 0 } acts ? acts[0].Effects[0].Value : ablated.Produces != null ? 1 : -1;
        Assert.Equal(1, amount);
    }

    /// <summary>The identity drop: amount 1 (required by every pre-0.6 schema) still loads, and reports no drop.</summary>
    [MtgTest]
    public static void Test_T1_AddManaAmount1_IsIdentity()
    {
        var card = Mini("plainsish", "\"Land\"", RubyLand.Replace("\"amount\":2", "\"amount\":1"));
        Assert.True(DslLoader.LoadFromJson(Doc("0.5", card)).Get("plainsish").Supported, "amount 1 must load");
        using var src = JsonDocument.Parse(card);
        DslLowering.ToV06(src.RootElement, out var dropped);
        Assert.Equal(0, dropped.Count);
    }

    /// <summary>Every other lowering step that removes or overwrites content: any unslotted effect key (schema-invalid
    /// pre-0.6 input), a 0.7+ slot (orColors), extra keys on a lowered `controls` condition, and an existing trigger
    /// `source` / static `affected` that the rename would overwrite. Each is a named rejection, cause Unimplemented,
    /// in every pre-0.6 version.</summary>
    [MtgTest]
    public static void Test_T1_AnyDroppedKey_IsANamedRejection()
    {
        var cases = new (string id, string extra, string types, string name)[]
        {
            ("x_bonus", ",\"manaCost\":\"{U}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1,\"bonus\":2}]}", "\"Sorcery\"", "draw.bonus"),
            ("x_or", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":1,\"orColors\":[\"G\"],\"target\":\"you\"}]}]", "\"Land\"", "addMana.orColors"),
            ("x_cond", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"upkeep\",\"scope\":\"you\"},\"interveningIf\":{\"condition\":\"controls\",\"permanent\":\"plains\",\"atLeast\":3},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":1}]}]", "\"Creature\"", "controls.atLeast"),
            ("x_src", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\",\"source\":\"anyCreature\"},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":1}]}]", "\"Creature\"", "trigger.source"),
            ("x_aff", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"flying\",\"target\":\"self\",\"affected\":\"anyCreature\"}]", "\"Creature\"", "static.affected"),
        };
        foreach (var v in new[] { "0.1", "0.3", "0.5" })
            foreach (var (id, extra, types, name) in cases)
            {
                var def = DslLoader.LoadFromJson(Doc(v, Mini(id, types, extra))).Get(id);
                Assert.False(def.Supported, $"v{v} {id} must not load");
                Assert.Equal(name + " not implemented (pre-0.6 field with no v0.6 slot)", def.UnsupportedReason);
                Assert.Equal(RejectionCauses.Unimplemented, def.UnsupportedCause);
            }
        // The same keys without the extra field are not rejected for it (the rule names only what lowering drops).
        var clean = DslLoader.LoadFromJson(Doc("0.5", Mini("x_clean", "\"Sorcery\"", cases[0].extra.Replace(",\"bonus\":2", "")))).Get("x_clean");
        Assert.True(clean.Supported, "clean draw must load (reason: " + clean.UnsupportedReason + ")");
    }

    /// <summary>v0.6+ input never goes through lowering: an unknown field there is the v0.6 checker's rejection (unchanged).</summary>
    [MtgTest]
    public static void Test_T1_V06InputUnaffected()
    {
        var def = DslLoader.LoadFromJson(Doc("0.6", Mini("y_bonus", "\"Sorcery\"", ",\"manaCost\":\"{U}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"is\":\"you\"},\"count\":1,\"bonus\":2}]}"))).Get("y_bonus");
        Assert.False(def.Supported, "v0.6 unknown field stays rejected");
        Assert.False((def.UnsupportedReason ?? "").Contains("pre-0.6 field"), "v0.6 input is not lowered: " + def.UnsupportedReason);
    }
}
