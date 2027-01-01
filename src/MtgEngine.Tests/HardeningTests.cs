using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
// Changeset 3, Part A: capabilities generated from dispatch tables, describe,
// schema-diff, and check-card expect blocks. New tests only; existing tests
// are untouched.
namespace MtgEngine.Tests;

public static class HardeningTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Mini(string id, string kinds, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "-test-001\",\"name\":\"" + id + "\",\"types\":[" + kinds + "]" + extra + "}";

    private static string SpellCard(string id, string kind, string cost, string targets, string node, string ttarget, string countKey, int count)
        => Mini(id, "\"" + kind + "\"", ",\"manaCost\":\"" + cost + "\",\"spell\":{\"targets\":\"" + targets
            + "\",\"effects\":[{\"node\":\"" + node + "\",\"target\":\"" + ttarget + "\"" + (count == 0 ? "" : ",\"" + countKey + "\":" + count) + "}]}"); // T1: no count on destroy/counter (no such field; lowering would drop it)

    // --- capabilities: generated from the interpreter's dispatch tables ---

    [MtgTest]
    public static void Test_Capabilities_ManifestShape()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal(EngineVersion.Current, root.GetProperty("engine").GetString());
        Assert.Equal(DslVersion.Supported, root.GetProperty("dsl").GetString());
        var names = root.EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var k in new[] { "engine", "dsl", "effectNodes", "effectNodesDefinedNotImplemented",
            "triggerEvents", "keywords", "costs", "conditions", "steps", "stepsDefinedNotImplemented",
            "durations", "durationsDefinedNotImplemented", "staticEffects", "staticTargets",
            "triggerScopes", "effectTargets", "spellTargets", "layouts", "layoutsDefinedNotImplemented", "dslAccepted",
            "insteadPairings", "insteadTargets", "copyNewTargets" })
            Assert.True(names.Contains(k), "manifest must list " + k);
        // Delay/duration flips (durations slice): endStep + upkeep delays are wired,
        // and all four durations are implemented — nothing sits in defined-not-implemented.
        var steps = root.GetProperty("steps").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Equal(2, steps.Count);
        Assert.True(steps.Contains("endStep") && steps.Contains("upkeep"), "both delay steps are implemented");
        Assert.Equal(0, root.GetProperty("stepsDefinedNotImplemented").EnumerateArray().Count());
        var durs = root.GetProperty("durations").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Equal(4, durs.Count);
        foreach (var d in new[] { "indefinite", "untilEndOfTurn", "whileSourceRemains", "asLongAs" })
            Assert.True(durs.Contains(d), "duration must be implemented: " + d);
        Assert.Equal(0, root.GetProperty("durationsDefinedNotImplemented").EnumerateArray().Count());
    }

    [MtgTest]
    public static void Test_Capabilities_ManifestMatchesDispatchTables()
    {
        // The manifest IS the vocabulary tables (same contents, sorted): no hand copy.
        var union = DslVocabulary.SpellEffectNodes.Concat(DslVocabulary.TriggerEffectNodes)
            .Concat(DslVocabulary.ActivatedEffectNodes).Distinct()
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();
        Assert.Equal(string.Join(",", union), string.Join(",", DslCapabilities.EffectNodesImplemented));
        Assert.Equal(string.Join(",", DslVocabulary.TriggerEventsByName.Keys.OrderBy(s => s, StringComparer.Ordinal)),
            string.Join(",", DslCapabilities.TriggerEvents));
        Assert.Equal(string.Join(",", DslVocabulary.Keywords), string.Join(",", DslCapabilities.Keywords));
    }

    // --- layouts (0.2.18): table-driven, manifest keys `layouts` + `layoutsDefinedNotImplemented` ---

    private static string LayoutReason(string layout) => $"layout '{layout}' (multi-face) not implemented in Phase 2";

    [MtgTest]
    public static void Test_Capabilities_LayoutsRoundTrip()
    {
        // Manifest = tables: implemented in table order; defined-not-implemented
        // = schema-defined minus implemented, ordinal-sorted (same rule as the
        // other *DefinedNotImplemented keys).
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        var listed = root.GetProperty("layouts").EnumerateArray().Select(e => e.GetString()!).ToArray();
        var dni = root.GetProperty("layoutsDefinedNotImplemented").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(string.Join(",", DslVocabulary.Layouts), string.Join(",", listed));
        Assert.Equal(string.Join(",", DslVocabulary.DefinedLayouts.Where(l => !DslVocabulary.Layouts.Contains(l)).OrderBy(l => l, StringComparer.Ordinal)),
            string.Join(",", dni));
        Assert.Equal("normal,adventure,dfc,prepare", string.Join(",", listed)); // 0.3.13: adventure implemented from schema 0.13 (slice F); 0.3.38: dfc from 0.27 (D73)
        Assert.Equal("mdfc,split", string.Join(",", dni));
        foreach (var l in DslVocabulary.Layouts)
            Assert.True(DslVocabulary.DefinedLayouts.Contains(l), "implemented layout must be schema-defined: " + l);

        // Triangle 1: every implemented layout loads Supported (explicit, and
        // case-insensitively as before), and an absent layout means normal.
        // (adventure is gated to 0.13 files with an `adventure` object: FTests; in this older file it keeps the old rejection;
        // dfc likewise to 0.27 files with `faces`: B3FacesTests)
        var plain = listed.Where(l => l != DslVocabulary.AdventureLayout && l != DslVocabulary.DfcLayout && l != Prepared.Layout).ToArray(); // D119: PreparedTests
        foreach (var l in plain.Concat(plain.Select(x => x.ToUpperInvariant())))
        {
            string id = "lay_ok_" + l;
            var db = DslLoader.LoadFromJson(Doc(Mini(id, "\"Creature\"", ",\"power\":1,\"toughness\":1,\"layout\":\"" + l + "\"")));
            Assert.True(db.Get(id).Supported, id + " must be supported (reason: " + db.Get(id).UnsupportedReason + ")");
        }
        Assert.True(DslLoader.LoadFromJson(Doc(Mini("lay_none", "\"Creature\"", ",\"power\":1,\"toughness\":1"))).Get("lay_none").Supported);

        // Triangle 2: every defined-not-implemented layout loads unsupported with
        // the unchanged pre-0.2.18 reason text, exactly.
        foreach (var l in dni.Append(DslVocabulary.AdventureLayout))
        {
            string id = "lay_no_" + l;
            var db = DslLoader.LoadFromJson(Doc(Mini(id, "\"Creature\"", ",\"power\":1,\"toughness\":1,\"layout\":\"" + l + "\"")));
            Assert.False(db.Get(id).Supported, id + " must be unsupported");
            Assert.Equal(LayoutReason(l), db.Get(id).UnsupportedReason);
        }

        // Triangle 3: outside the table (undefined layout) and `faces` on an
        // implemented layout stay named rejections with the same text as before.
        var undef = DslLoader.LoadFromJson(Doc(Mini("lay_flip", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"layout\":\"flip\"")));
        Assert.False(undef.Get("lay_flip").Supported);
        Assert.Equal(LayoutReason("flip"), undef.Get("lay_flip").UnsupportedReason);
        var faces = DslLoader.LoadFromJson(Doc(Mini("lay_faces", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"layout\":\"normal\",\"faces\":[{},{}]")));
        Assert.False(faces.Get("lay_faces").Supported);
        Assert.Equal(LayoutReason("normal"), faces.Get("lay_faces").UnsupportedReason);
    }

    // --- dslAccepted (0.2.18): the accepted-version table; "0.0" now rejects ---

    private static string VersionError(string v)
    {
        try { DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[]}"); return ""; }
        catch (System.IO.InvalidDataException ex) { return ex.Message; }
    }

    [MtgTest]
    public static void Test_DslVersion_AcceptRejectMatrix()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        Assert.Equal(string.Join(",", DslVersion.Accepted),
            string.Join(",", doc.RootElement.GetProperty("dslAccepted").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal("0.1,0.2,0.3,0.4,0.5,0.6,0.7,0.8,0.9,0.10,0.11,0.12,0.13,0.14,0.15,0.16,0.17,0.18,0.19,0.20,0.21,0.22,0.23,0.24,0.25,0.26,0.27,0.28,0.29,0.30,0.31,0.32,0.33,0.34,0.35,0.36,0.37,0.38,0.39,0.40,0.41,0.42,0.43,0.44,0.45,0.46,0.47,0.48,0.49,0.50,0.51,0.52,0.53", string.Join(",", DslVersion.Accepted));
        Assert.Equal(DslVersion.Supported, DslVersion.Accepted[^1]);

        // Accept: every table entry, plus PATCH tolerance and surrounding space.
        foreach (var v in DslVersion.Accepted.Concat(new[] { "0.6.9", "0.7.9", "0.8.9", "0.1.0", " 0.8 " }))
            Assert.Equal("", VersionError(v));

        // Reject with the unchanged pre-0.2.18 texts (out of range / malformed / missing).
        foreach (var v in new[] { "0.54", "1.0", "9.9", "1.5" })
            Assert.Equal($"Card file rejected: schemaVersion '{v}' incompatible with engine DSL 0.53 (need MAJOR 0, MINOR <= 53).", VersionError(v));
        foreach (var v in new[] { "0", "0.x", "0.6.x", "0.6.1.2" })
            Assert.Equal($"Card file rejected: bad schemaVersion '{v}' (need MAJOR.MINOR, e.g. \"0.1\").", VersionError(v));
        Assert.Equal("Card file rejected: missing schemaVersion (need MAJOR.MINOR, e.g. \"0.1\").", VersionError(""));

        // Reject, NEW in 0.2.18: in range but no schema behind it (I9).
        foreach (var (v, mm) in new[] { ("0.0", "0.0"), ("0.0.3", "0.0"), ("0.-1", "0.-1") })
            Assert.Equal($"Card file rejected: schemaVersion '{v}' not accepted by engine DSL 0.53 (no schema for {mm}; accepted: 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 0.10, 0.11, 0.12, 0.13, 0.14, 0.15, 0.16, 0.17, 0.18, 0.19, 0.20, 0.21, 0.22, 0.23, 0.24, 0.25, 0.26, 0.27, 0.28, 0.29, 0.30, 0.31, 0.32, 0.33, 0.34, 0.35, 0.36, 0.37, 0.38, 0.39, 0.40, 0.41, 0.42, 0.43, 0.44, 0.45, 0.46, 0.47, 0.48, 0.49, 0.50, 0.51, 0.52, 0.53).", VersionError(v));
    }

    [MtgTest]
    public static void Test_DslVersion_EveryAcceptedVersionHasASchemaFile()
    {
        // Test-side filesystem read (I1 boundary: test helpers). Both ways:
        // every accepted version has its schema file, and every schema file's
        // version is accepted. No repo on disk => explicit SKIP, never a pass.
        string? root = null;
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (var d = new System.IO.DirectoryInfo(start); d != null; d = d.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "src", "schema", "card-dsl.v0.1.json"))) { root = d.FullName; break; }
            if (root != null) break;
        }
        if (root == null) throw new SkipException("no src/schema/ on disk from the working or base directory");
        string dir = System.IO.Path.Combine(root, "src", "schema");
        foreach (var v in DslVersion.Accepted)
        {
            string f = System.IO.Path.Combine(dir, $"card-dsl.v{v}.json");
            Assert.True(System.IO.File.Exists(f), "accepted DSL version has no schema file: " + f);
            using var sd = JsonDocument.Parse(System.IO.File.ReadAllText(f));
            Assert.True(sd.RootElement.GetProperty("$id").GetString()!.EndsWith($"/card-dsl.v{v}.json", StringComparison.Ordinal),
                $"schema file for {v} declares a different $id");
        }
        var onDisk = System.IO.Directory.GetFiles(dir, "card-dsl.v*.json")
            .Select(f => System.IO.Path.GetFileName(f)!["card-dsl.v".Length..^".json".Length])
            .OrderBy(v => int.Parse(v.Split('.')[0])).ThenBy(v => int.Parse(v.Split('.')[1])).ToArray(); // 0.3.8: numeric (0.10 after 0.9)
        Assert.Equal(string.Join(",", DslVersion.Accepted), string.Join(",", onDisk));
    }

    // --- insteadPairings / insteadTargets / copyNewTargets (0.2.18) ---

    private static string ReplCard(string id, string ev, string node, string prm)
        => Mini(id, "\"Creature\"", ",\"manaCost\":\"{3}\",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"replacement\","
            + "\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"you\"},\"instead\":{\"node\":\"" + node + "\"" + prm + "},\"duration\":\"indefinite\"}]");

    private static string ReplReason(string id, string ev, string node, string prm)
    {
        var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + ReplCard(id, ev, node, prm) + "]}").Get(id);
        return d.Supported ? "" : d.UnsupportedReason ?? "(null reason)";
    }

    /// <summary>The minimal valid params per node (flat; no mode).</summary>
    private static string FlatParams(string node) => node switch
    {
        "skip" => "",
        "moveZone" => ",\"destination\":\"exile\"",
        "preventDamage" => ",\"amount\":2,\"target\":\"you\"",
        "draw" => ",\"amount\":1",
        "gainLife" => ",\"amount\":2",
        "createToken" => ",\"amount\":1,\"token\":{\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"]}",
        _ => throw new Exception("no params for node " + node),
    };

    [MtgTest]
    public static void Test_Capabilities_InsteadPairingsRoundTrip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        // Manifest literal (node → event → modes), in table order.
        string Flat(JsonElement e) => string.Join(";", e.EnumerateObject().Select(n => n.Name + ":" + string.Join(",",
            n.Value.EnumerateObject().Select(ev => ev.Name + "=[" + string.Join("|", ev.Value.EnumerateArray().Select(m => m.GetString())) + "]"))));
        Assert.Equal("skip:draw=[],damage=[],dies=[],zoneChange=[],lifeGain=[],lifeLoss=[];moveZone:dies=[],zoneChange=[];"
            + "preventDamage:damage=[];draw:draw=[],damage=[];gainLife:damage=[],lifeGain=[double];createToken:draw=[],damage=[];"
            + "enterTapped:entersBattlefield=[];enterUntapped:entersBattlefield=[];enterWithCounters:entersBattlefield=[];" // C1 (0.3.10)
            + "enterAsCopy:entersBattlefield=[];choose:entersBattlefield=[];" // batch 3 (0.3.38)
            + "addDamage:damage=[];lifeFloor:damage=[];" // batch 4 (0.3.42, v0.28: Torbran 616.1, Worship 615)
            + "riot:entersBattlefield=[]", // 0.3.72 (v0.46, D106)
            Flat(root.GetProperty("insteadPairings")));
        Assert.Equal(23, DslVocabulary.InsteadPairings.Length);
        Assert.Equal(string.Join(",", DslVocabulary.InsteadTargets), string.Join(",", root.GetProperty("insteadTargets").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal("same,choose", string.Join(",", root.GetProperty("copyNewTargets").EnumerateArray().Select(e => e.GetString())));
        // Table sanity: nodes/events come from their own tables; every node pairs somewhere; no duplicate rows.
        foreach (var p in DslVocabulary.InsteadPairings)
        {
            Assert.True(DslVocabulary.InsteadNodeSet.Contains(p.Node), "pairing node not implemented: " + p.Node);
            Assert.True(DslVocabulary.ReplacesEventSet.Contains(p.Event), "pairing event not routed: " + p.Event);
        }
        foreach (var n in DslVocabulary.InsteadNodes)
            Assert.True(DslVocabulary.InsteadPairings.Any(p => p.Node == n), "implemented node with no pairing: " + n);
        // C1 (0.3.10): the entersBattlefield rows load only from 0.11 files and have their own shape; this triangle (0.5 files)
        // covers the legacy table, and C1Tests.Test_C1_Loader_* covers the entry rows.
        // 0.3.42 (v0.28, D76): addDamage and lifeFloor load only from 0.28 files, with their own shape (a source and amount, a
        // floor); like the entry rows they stay out of this legacy triangle, and Batch4DamageTests covers them.
        var v028Nodes = new HashSet<string>(StringComparer.Ordinal) { "addDamage", "lifeFloor" };
        var legacyPairs = DslVocabulary.InsteadPairings.Where(p => p.Event != DslVocabulary.EntryEvent && !v028Nodes.Contains(p.Node)).ToArray();
        Assert.Equal(15, legacyPairs.Select(p => p.Node + ">" + p.Event).Distinct().Count());

        // Triangle 1: every listed pairing loads Supported flat, and with each listed mode.
        foreach (var p in legacyPairs)
        {
            string id = "ip_" + p.Node + "_" + p.Event;
            Assert.Equal("", ReplReason(id, p.Event, p.Node, FlatParams(p.Node)));
            foreach (var m in p.Modes) // a mode replaces the flat amount (gainLife double)
                Assert.Equal("", ReplReason(id + "_" + m, p.Event, p.Node, ",\"mode\":\"" + m + "\""));
        }

        // Triangle 2: the table complement — every implemented node × routed event
        // NOT listed — is a named rejection with the pre-0.2.18 text, exactly.
        string PairText(string id, string node, string ev) => node switch
        {
            "moveZone" => $"Card '{id}': instead 'moveZone' pairs with replaces dies/zoneChange only (not '{ev}')",
            "preventDamage" => $"Card '{id}': instead 'preventDamage' pairs with replaces damage only (not '{ev}')",
            "draw" => $"Card '{id}': instead 'draw' pairs with replaces draw or damage only (not '{ev}')",
            "gainLife" => $"Card '{id}': instead 'gainLife' pairs with replaces lifeGain or damage only (not '{ev}')",
            "createToken" => $"Card '{id}': instead 'createToken' pairs with replaces draw or damage only (not '{ev}')",
            _ => throw new Exception("node " + node + " has an unpaired event; add its rejection text"),
        };
        int complement = 0;
        foreach (var n in DslVocabulary.InsteadNodes.Where(n => !DslVocabulary.EntryNodeSet.Contains(n) && !v028Nodes.Contains(n)))
            foreach (var ev in DslVocabulary.ReplacesEvents.Where(e => e != DslVocabulary.EntryEvent && !DslVocabulary.Pairs(n, e)))
            {
                string id = "ix_" + n + "_" + ev;
                Assert.Equal(PairText(id, n, ev), ReplReason(id, ev, n, FlatParams(n)));
                complement++;
            }
        Assert.Equal(6 * 6 - 15, complement); // 21

        // Triangle 3: modes outside the table, on every listed pairing — "double"
        // where not listed, and an unknown "triple" everywhere — exact old texts.
        string ModeText(string id, string node, string ev, string mode) => node switch
        {
            "skip" => $"Card '{id}': instead 'skip' takes no amount/target/destination/mode",
            "moveZone" => $"Card '{id}': instead 'moveZone' takes no amount/target/mode",
            "preventDamage" => $"Card '{id}': instead 'preventDamage' takes no destination/mode",
            "createToken" => $"Card '{id}': instead 'createToken' takes no target/destination/mode",
            _ when ev == "damage" && mode == "double" => $"Card '{id}': instead '{node}' on replaces damage takes no 'mode' (doubling is lifeGain-only)",
            _ when mode != "double" => $"Card '{id}': instead '{node}' mode '{mode}' unknown (double)",
            "draw" => $"Card '{id}': instead 'draw' takes no 'mode' (doubling draws is deferred)",
            _ => throw new Exception($"no expected text for {node}/{ev}/{mode}"),
        };
        foreach (var p in legacyPairs)
            foreach (var m in new[] { "double", "triple" }.Where(m => !p.Modes.Contains(m)))
            {
                string id = "im_" + p.Node + "_" + p.Event + "_" + m;
                Assert.Equal(ModeText(id, p.Node, p.Event, m), ReplReason(id, p.Event, p.Node, FlatParams(p.Node) + ",\"mode\":\"" + m + "\""));
            }

        // insteadTargets: every listed fixed target loads; every defined-but-chosen
        // target is the old named rejection.
        foreach (var t in DslVocabulary.InsteadTargets)
            Assert.Equal("", ReplReason("it_" + t, "damage", "preventDamage", ",\"amount\":2,\"target\":\"" + t + "\""));
        foreach (var t in DslVocabulary.DefinedInsteadTargets.Where(t => !DslVocabulary.InsteadTargetSet.Contains(t)))
            Assert.Equal($"Card 'it_{t}': instead target '{t}' needs a chosen target (not implemented in the replacement hook slice)",
                ReplReason("it_" + t, "damage", "preventDamage", ",\"amount\":2,\"target\":\"" + t + "\""));

        // copyNewTargets: every listed value loads (and absent = same); others keep the old text.
        string Twin(string id, string nt) => Mini(id, "\"Instant\"", ",\"manaCost\":\"{1}{U}{U}\",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":\"targetSpell\"" + nt + "}]}");
        foreach (var nt in DslVocabulary.CopyNewTargets.Select(v => ",\"newTargets\":\"" + v + "\"").Append(""))
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + Twin("cn", nt) + "]}").Get("cn");
            Assert.True(d.Supported, "copySpell " + nt + " must load: " + d.UnsupportedReason);
        }
        var bad = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + Twin("cn_bad", ",\"newTargets\":\"random\"") + "]}").Get("cn_bad");
        Assert.False(bad.Supported);
        Assert.Contains(bad.UnsupportedReason ?? "", "copySpell newTargets 'random' unknown (choose|same)");
    }

    // --- non-string enum fields (0.2.18, I9): never load silently, never crash ---

    internal static string? FindRepoRoot()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var d = new System.IO.DirectoryInfo(start); d != null; d = d.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "src", "schema", "card-dsl.v0.1.json"))) return d.FullName;
        return null;
    }

    /// <summary>Every (path, mutate) pair for the table fields inside one card node.</summary>
    private static IEnumerable<(string path, Action<System.Text.Json.Nodes.JsonObject> mutate)> EnumFieldMutations(System.Text.Json.Nodes.JsonObject card)
    {
        var found = new List<(string, Action<System.Text.Json.Nodes.JsonObject>)>();
        void Walk(System.Text.Json.Nodes.JsonNode? n, string path, Func<System.Text.Json.Nodes.JsonObject, System.Text.Json.Nodes.JsonNode?> locate)
        {
            if (n is System.Text.Json.Nodes.JsonObject o)
            {
                foreach (var kv in o.ToList())
                {
                    if (kv.Key == "expect") continue; // test-only block, not read by the loader
                    string p = path.Length == 0 ? kv.Key : path + "." + kv.Key;
                    string key = kv.Key;
                    System.Text.Json.Nodes.JsonObject? Here(System.Text.Json.Nodes.JsonObject root) => (System.Text.Json.Nodes.JsonObject?)locate(root);
                    if (DslVocabulary.EnumStringFields.Contains(key) && kv.Value is System.Text.Json.Nodes.JsonValue)
                        found.Add((p, root => Here(root)![key] = 7));
                    else if (DslVocabulary.EnumStringArrayFields.Contains(key) && kv.Value is System.Text.Json.Nodes.JsonArray arr)
                    {
                        found.Add((p + " (as string)", root => Here(root)![key] = "x"));
                        if (arr.Count > 0) found.Add((p + "[0]", root => ((System.Text.Json.Nodes.JsonArray)Here(root)![key]!)[0] = 7));
                    }
                    else Walk(kv.Value, p, root => Here(root)?[key]);
                }
            }
            else if (n is System.Text.Json.Nodes.JsonArray a)
                for (int i = 0; i < a.Count; i++)
                {
                    int idx = i;
                    Walk(a[i], path + "[" + i + "]", root => ((System.Text.Json.Nodes.JsonArray?)locate(root))?[idx]);
                }
        }
        Walk(card, "", root => root);
        return found;
    }

    [MtgTest]
    public static void Test_Dsl_NonStringEnumFieldsNeverLoadSilently()
    {
        // Exact texts for the ruled case: a non-string layout is a named rejection;
        // a null layout is absent (null = absent, as for every optional field);
        // `faces` + a numeric layout no longer crashes.
        var problems = new List<string>();
        string Creature(string id, string extra) => "{\"schemaVersion\":\"0.5\",\"cards\":[" + Mini(id, "\"Creature\"", ",\"power\":1,\"toughness\":1" + extra) + "]}";
        string Outcome(string doc, string id)
        {
            try { var d = DslLoader.LoadFromJson(doc).Get(id); return d.Supported ? "SUPPORTED" : d.UnsupportedReason ?? "(null)"; }
            catch (Exception ex) { return "THROWS " + ex.GetType().Name; }
        }
        void Expect(string label, string expected, string actual) { if (expected != actual) problems.Add($"EXACT {label}: expected <{expected}> got <{actual}>"); }
        Expect("layout 3", "layout must be a string (got Number)", Outcome(Creature("lay3", ",\"layout\":3"), "lay3"));
        Expect("normal card", "SUPPORTED", Outcome(Creature("layn", ""), "layn"));
        Expect("layout null", "SUPPORTED", Outcome(Creature("laynull", ",\"layout\":null"), "laynull"));
        Expect("layout 3 + faces", "layout must be a string (got Number)", Outcome(Creature("layf", ",\"layout\":3,\"faces\":[{},{}]"), "layf"));

        // Property, over every shipped card: set each table field to a number (and
        // each array field to a string, and its first element to a number). The
        // card must never load, and the loader must never throw anything but the
        // named file-level InvalidDataException.
        var sources = new List<(string name, string json)> { ("cards.json", EmbeddedCards.Json) };
        string? root = FindRepoRoot();
        if (root != null)
            foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "contract", "examples"), "*.json").OrderBy(f => f, StringComparer.Ordinal))
                sources.Add(("examples/" + System.IO.Path.GetFileName(f), System.IO.File.ReadAllText(f)));
        int mutations = 0;
        foreach (var (name, json) in sources)
        {
            var rootNode = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            bool isSet = rootNode["cards"] is System.Text.Json.Nodes.JsonArray;
            var cards = isSet ? rootNode["cards"]!.AsArray().Select(c => c!.AsObject()).ToList() : new List<System.Text.Json.Nodes.JsonObject> { rootNode };
            var baseDb = DslLoader.LoadFromJson(json);
            for (int ci = 0; ci < cards.Count; ci++)
            {
                string id = cards[ci]["id"]!.GetValue<string>();
                if (!baseDb.Get(id).Supported) continue; // only cards that load as shipped
                foreach (var (path, mutate) in EnumFieldMutations(cards[ci]))
                {
                    var copy = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
                    var target = isSet ? copy["cards"]![ci]!.AsObject() : copy;
                    mutate(target);
                    mutations++;
                    string where = name + " " + id + " " + path;
                    try
                    {
                        var d = DslLoader.LoadFromJson(copy.ToJsonString()).Get(id);
                        if (d.Supported) problems.Add("SILENT " + where);
                    }
                    catch (System.IO.InvalidDataException) { } // named file-level rejection
                    catch (Exception ex) { problems.Add("CRASH " + where + ": " + ex.GetType().Name); }
                }
            }
        }
        Assert.True(mutations > 100, "property must exercise the shipped cards (mutations: " + mutations + ")");
        Assert.True(problems.Count == 0, problems.Count + " non-string enum mutations loaded or crashed:\n  " + string.Join("\n  ", problems));
        if (root == null) throw new SkipException("contract/examples not on disk; property ran on the embedded cards.json only (" + mutations + " mutations)");
    }

    [MtgTest]
    public static void Test_Capabilities_EffectNodesRoundTrip()
    {
        // Every implemented node loads Supported in a valid pairing; every
        // rejected pairing loads unsupported naming the node (never silent).
        var supported = new (string id, string json)[]
        {
            ("s_draw", SpellCard("s_draw", "Sorcery", "{1}{U}", "none", "draw", "you", "count", 2)),
            ("s_destroy", SpellCard("s_destroy", "Instant", "{1}{B}", "targetCreature", "destroy", "targetCreature", "count", 0)),
            ("s_counter", SpellCard("s_counter", "Instant", "{1}{U}", "targetSpell", "counter", "targetSpell", "count", 0)),
            ("s_life", SpellCard("s_life", "Sorcery", "{1}{W}", "none", "gainLife", "you", "amount", 3)),
            ("s_bolt", SpellCard("s_bolt", "Sorcery", "{R}", "targetCreature", "damage", "targetCreature", "amount", 3)),
            ("s_fires", Mini("s_fires", "\"Sorcery\"", ",\"manaCost\":\"{1}{R}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"target\":\"eachOpponent\",\"amount\":2}]}")),
            ("s_edict", Mini("s_edict", "\"Sorcery\"", ",\"manaCost\":\"{1}{B}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"loseLife\",\"target\":\"eachOpponent\",\"amount\":2}]}")),
            ("s_raise", Mini("s_raise", "\"Instant\"", ",\"manaCost\":\"{1}{W}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":\"you\",\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"count\":2}]}")),
            ("s_hunger", Mini("s_hunger", "\"Instant\"", ",\"manaCost\":\"{1}{G}\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":\"targetCreature\"}]}")),
            ("s_unsummon", Mini("s_unsummon", "\"Instant\"", ",\"manaCost\":\"{U}\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"hand\"}]}")),
            ("t_draw", Mini("t_draw", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]")),
            ("t_life", Mini("t_life", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"scope\":\"self\"},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":2}]}]")),
            ("t_burn", Mini("t_burn", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"scope\":\"self\"},\"effects\":[{\"node\":\"damage\",\"target\":\"eachOpponent\",\"amount\":1}]}]")),
            ("t_edict", Mini("t_edict", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"upkeep\",\"scope\":\"you\"},\"effects\":[{\"node\":\"loseLife\",\"target\":\"eachOpponent\",\"amount\":1}]}]")),
            ("l_mana", Mini("l_mana", "\"Land\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"amount\":1,\"target\":\"you\"}]}]")),
        };
        foreach (var (id, json) in supported)
        {
            var db = DslLoader.LoadFromJson(Doc(json));
            Assert.True(db.Get(id).Supported, id + " must be supported (reason: " + db.Get(id).UnsupportedReason + ")");
        }
        // Rejected pairings (defined nodes, unwired shapes) name the node.
        var unsupported = new (string id, string json, string needle)[]
        {
            ("u_tmv", Mini("u_tmv", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"hand\"}]}]"), "moveZone"),
            ("u_ttok", Mini("u_ttok", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"createToken\",\"target\":\"you\",\"name\":\"Z\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"count\":1}]}]"), "createToken"),
            ("u_tcnt", Mini("u_tcnt", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":\"targetCreature\"}]}]"), "addCounters"),
            ("u_sdt", Mini("u_sdt", "\"Sorcery\"", ",\"manaCost\":\"{R}\",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetSpell\",\"amount\":3}]}"), "damage"),
            ("u_spsn", Mini("u_spsn", "\"Instant\"", ",\"manaCost\":\"{G}\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"addCounters\",\"kind\":\"poison\",\"count\":1,\"target\":\"targetCreature\"}]}"), "poison"),
            ("u_stok", Mini("u_stok", "\"Sorcery\"", ",\"manaCost\":\"{2}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":\"you\",\"name\":\"Rock\",\"power\":0,\"toughness\":3,\"types\":[\"Artifact\"],\"count\":1}]}"), "createToken"),
            ("u_stoksup", Mini("u_stoksup", "\"Sorcery\"", ",\"manaCost\":\"{2}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":\"you\",\"name\":\"Crown\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"supertypes\":[\"Legendary\"],\"count\":1}]}"), "createToken.supertypes"),
            // T1 (ruling 8f3814e): a pre-0.6 field lowering would drop is rejected by name (cause Unimplemented).
            ("u_lmana2", Mini("u_lmana2", "\"Land\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":2,\"target\":\"you\"}]}]"), "addMana.amount"),
            ("u_lmanaor", Mini("u_lmanaor", "\"Land\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":1,\"orColors\":[\"G\"],\"target\":\"you\"}]}]"), "addMana.orColors"),
            ("u_sdrawx", Mini("u_sdrawx", "\"Sorcery\"", ",\"manaCost\":\"{U}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1,\"bonus\":2}]}"), "draw.bonus"),
            ("u_sopp", Mini("u_sopp", "\"Sorcery\"", ",\"manaCost\":\"{B}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"loseLife\",\"target\":\"targetOpponent\",\"amount\":2}]}"), "loseLife"),
        };
        foreach (var (id, json, needle) in unsupported)
        {
            var db = DslLoader.LoadFromJson(Doc(json));
            Assert.False(db.Get(id).Supported, id + " must be unsupported");
            Assert.Contains(db.Get(id).UnsupportedReason ?? "", needle);
        }
        // D1 cleanup (ruling 4d25501): the token supertypes rejection is named and has cause Unimplemented (not a Structure error).
        Assert.Equal(RejectionCauses.Unimplemented, DslLoader.LoadFromJson(Doc(unsupported.First(u => u.id == "u_stoksup").json)).Get("u_stoksup").UnsupportedCause);
        foreach (var id in new[] { "u_lmana2", "u_lmanaor", "u_sdrawx" })
            Assert.Equal(RejectionCauses.Unimplemented, DslLoader.LoadFromJson(Doc(unsupported.First(u => u.id == id).json)).Get(id).UnsupportedCause);
    }

    [MtgTest]
    public static void Test_Capabilities_TriggerEventsRoundTrip()
    {
        // Every manifest trigger event loads Supported (self-scoped events take
        // scope self, the rest scope you). Unknown events fail naming the event.
        // G1 (0.3.14): a value gated by `valuesSince` (firstMainPhase, 0.14) is v0.6+ vocabulary: a pre-0.6 file is rejected by name.
        var since = V06Tables.Default.AbilityKinds["triggered"].Fields["trigger"].Fields!["on"].ValuesSince ?? new Dictionary<string, string>();
        foreach (var on in DslCapabilities.TriggerEvents)
        {
            bool selfOnly = DslVocabulary.SelfScopedTriggerEventSet.Contains(on);
            string scope = selfOnly ? "self" : "you";
            var json = Mini("trg_" + on, "\"Creature\"",
                ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on
                + "\",\"scope\":\"" + scope + "\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]");
            var db = DslLoader.LoadFromJson(Doc(json));
            if (since.ContainsKey(on))
            {
                Assert.False(db.Get("trg_" + on).Supported, on + " is a v" + since[on] + " value: a pre-0.6 file rejects it");
                Assert.Contains(db.Get("trg_" + on).UnsupportedReason ?? "", on);
                continue;
            }
            Assert.True(db.Get("trg_" + on).Supported, on + " must be supported (" + db.Get("trg_" + on).UnsupportedReason + ")");
        }
        var bad = DslLoader.LoadFromJson(Doc(Mini("trg_bogus", "\"Creature\"",
            ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"planeswalk\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]")));
        Assert.False(bad.Get("trg_bogus").Supported);
        Assert.Contains(bad.Get("trg_bogus").UnsupportedReason ?? "", "planeswalk");
    }

    [MtgTest]
    public static void Test_Capabilities_KeywordCostConditionRoundTrip()
    {
        // Every manifest keyword parses onto a vanilla creature; every manifest
        // cost/condition appears in the vocabulary the loader consults.
        foreach (var kw in DslCapabilities.Keywords)
        {
            var json = Mini("kw_" + kw.Replace("_", ""), "\"Creature\"",
                ",\"power\":2,\"toughness\":2,\"keywords\":[\"" + kw + "\"]");
            var db = DslLoader.LoadFromJson(Doc(json));
            Assert.True(db.Get("kw_" + kw.Replace("_", "")).Supported, kw + " must be supported");
        }
        Assert.True(DslVocabulary.CostSet.IsSupersetOf(DslCapabilities.Costs));
        Assert.True(DslVocabulary.ConditionSet.IsSupersetOf(DslCapabilities.Conditions));
        Assert.Equal(string.Join(",", DslVocabulary.StaticTargets), string.Join(",", DslCapabilities.StaticTargets));
        Assert.Equal(string.Join(",", DslVocabulary.SpellTargets), string.Join(",", DslCapabilities.SpellTargets));
        // Unknown values fail loudly, naming the value.
        var badKw = DslLoader.LoadFromJson(Doc(Mini("kwx", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"keywords\":[\"phasing\"]")));
        Assert.False(badKw.Get("kwx").Supported);
        Assert.Contains(badKw.Get("kwx").UnsupportedReason ?? "", "phasing");
    }

    // --- describe ---

    /// <summary>Probe: renders the golden-set cards. Public for the browser probe.</summary>
    public static string ProbeDescribe()
    {
        var db = TestHelpers.Cards();
        var ids = new[] { "plains", "grizzly", "rune_mare", "sage_owl", "divination", "murder", "anthem_bearer", "ward_mage" };
        return string.Join("\n====\n", ids.Select(id => "### " + id + "\n" + Describe.Card(db.Get(id))));
    }

    [MtgTest]
    public static void Test_Describe_Goldens()
    {
        var db = TestHelpers.Cards();
        var cases = new Dictionary<string, string>
        {
            ["plains"] = "Plains — Basic Land — Plains\n({T}: Add {W}.)", // H1 (305.6): the intrinsic ability prints as Oracle reminder text, once
            ["grizzly"] = "Grizzly Bears {1}{G} — Creature — Bear",
            ["rune_mare"] = "Rune Mare {2}{W} — Creature — Horse\nWhen Rune Mare enters the battlefield, draw a card.",
            ["sage_owl"] = "Test Owl {1}{U} — Creature — Bird\nFlying.\nWhen Test Owl enters the battlefield, draw a card.",
            ["divination"] = "Divination {2}{U} — Sorcery\nDraw two cards.",
            ["murder"] = "Murder {1}{B}{B} — Instant\nDestroy target creature.",
            ["anthem_bearer"] = "Anthem Bearer {2}{W} — Creature — Soldier\nOther creatures you control get +1/+1.",
            ["ward_mage"] = "Ward Mage {1}{U} — Creature — Wizard\nWard {2}.",
        };
        foreach (var kv in cases)
            Assert.Equal(kv.Value, Describe.Card(db.Get(kv.Key)), "describe " + kv.Key);
    }

    [MtgTest]
    public static void Test_Describe_AllCardsDeterministic()
    {
        // Every test-set card renders non-empty text naming itself, identically twice.
        var db = TestHelpers.Cards();
        Assert.Equal(40, db.Count);
        foreach (var def in db.All)
        {
            string a = Describe.Card(def);
            Assert.True(a.Length > 0, def.Id + " renders empty");
            Assert.Contains(a, def.Name);
            Assert.Equal(a, Describe.Card(def), "describe must be deterministic for " + def.Id);
        }
    }

    [MtgTest]
    public static void Test_Describe_UnsupportedRendersReason()
    {
        var json = Doc(SpellCard("doom", "Sorcery", "{R}", "none", "annihilate", "you", "count", 1));
        using var doc = JsonDocument.Parse(Describe.RunJson(json));
        var card = doc.RootElement.GetProperty("cards").EnumerateArray().First();
        Assert.Equal("unsupported", card.GetProperty("outcome").GetString());
        Assert.Contains(card.GetProperty("text").GetString() ?? "", "Unsupported");
        Assert.Contains(card.GetProperty("text").GetString() ?? "", "annihilate");
    }

    [MtgTest]
    public static void Test_Describe_CliShape()
    {
        using var doc = JsonDocument.Parse(Describe.RunJson(Doc(Mini("grizzly", "\"Creature\"", ",\"power\":2,\"toughness\":2"))));
        Assert.Equal("ok", doc.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(EngineVersion.Current, doc.RootElement.GetProperty("engine").GetString());
        using var bad = JsonDocument.Parse(Describe.RunJson("{\"cards\":[]}"));
        Assert.Equal("fail", bad.RootElement.GetProperty("outcome").GetString());
    }

    // --- schema-diff ---

    private static string MiniSchema(string version, string extraDefs)
        => "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v" + version + ".json\","
            + "\"title\":\"MTG Engine Card DSL v" + version + "\",\"type\":\"object\","
            + "\"$defs\":{\"effect-node\":{\"enum\":[\"draw\",\"damage\"]}" + extraDefs + "},"
            + "\"properties\":{\"cards\":{\"type\":\"array\"}},\"required\":[\"schemaVersion\",\"cards\"]}";

    private static (string required, string actual, bool versionOk, bool compatible, List<string> adds, List<string> breaks)
    ParseReport(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        return (r.GetProperty("requiredBump").GetString()!,
            r.GetProperty("actualBump").GetString()!,
            r.GetProperty("versionOk").GetBoolean(),
            r.GetProperty("compatible").GetBoolean(),
            r.GetProperty("additions").EnumerateArray().Select(e => e.GetString()!).ToList(),
            r.GetProperty("breaking").EnumerateArray().Select(e => e.GetString()!).ToList());
    }

    [MtgTest]
    public static void Test_SchemaDiff_Identical()
    {
        var s = MiniSchema("0.1", "");
        var (required, actual, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(s, s));
        Assert.Equal("none", required);
        Assert.Equal("none", actual);
        Assert.True(ok, "identical schemas need no bump");
        Assert.True(compat);
        Assert.Equal(0, adds.Count + breaks.Count);
    }

    /// <summary>0.3.38 (schema v0.27): an enum wrapped into a branch of a new anyOf that keeps every old value is an addition
    /// (the chosen values in `colors`); one that drops a value is still breaking. A selector *property* named `anyOf` (an object,
    /// v0.26) on both sides is walked as a member, not read as a combinator (the walk used to throw).</summary>
    [MtgTest]
    public static void Test_SchemaDiff_WrappedEnum_AndAnyOfProperty()
    {
        string Sel(string items) => ",\"sel\":{\"type\":\"object\",\"properties\":{\"anyOf\":{\"type\":\"array\"},\"colors\":{\"type\":\"array\",\"items\":" + items + "}}}";
        var oldS = MiniSchema("0.26", Sel("{\"enum\":[\"R\",\"W\"]}"));
        var newS = MiniSchema("0.27", Sel("{\"anyOf\":[{\"enum\":[\"R\",\"W\"]},{\"type\":\"object\"}]}"));
        var (required, _, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("minor", required, "a wrap keeping every value is an addition");
        Assert.True(ok && compat, "0.26 -> 0.27 ok");
        Assert.Equal(0, breaks.Count, "nothing breaking");
        Assert.True(adds.Any(a => a.Contains("wrapped as anyOf/0")), "the wrap is reported");
        var dropS = MiniSchema("0.27", Sel("{\"anyOf\":[{\"enum\":[\"R\"]},{\"type\":\"object\"}]}"));
        var (_, _, _, compat2, _, breaks2) = ParseReport(SchemaDiff.CompareJson(oldS, dropS));
        Assert.False(compat2, "a wrap that drops W is breaking");
        Assert.True(breaks2.Any(b => b.Contains("-W")), "W reported removed");
    }

    [MtgTest]
    public static void Test_SchemaDiff_AdditionNeedsMinor()
    {
        var oldS = MiniSchema("0.1", "");
        var newS = MiniSchema("0.2", ",\"trigger-node\":{\"enum\":[\"draw\"]}");
        var (required, actual, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("minor", required);
        Assert.Equal("minor", actual);
        Assert.True(ok, "0.1->0.2 covers additions");
        Assert.True(compat, "additions are compatible");
        Assert.True(adds.Count > 0);
        Assert.Equal(0, breaks.Count);
        // Same change without a version bump violates the rule.
        var (required2, _, ok2, _, _, _) = ParseReport(SchemaDiff.CompareJson(oldS, MiniSchema("0.1", ",\"trigger-node\":{\"enum\":[\"draw\"]}")));
        Assert.Equal("minor", required2);
        Assert.False(ok2, "additions without a MINOR bump must be flagged");
    }

    [MtgTest]
    public static void Test_SchemaDiff_RemovalNeedsMajor()
    {
        var oldS = MiniSchema("0.1", "");
        var newS = "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v0.1.json\","
            + "\"title\":\"MTG Engine Card DSL v0.1\",\"type\":\"object\","
            + "\"$defs\":{\"effect-node\":{\"enum\":[\"draw\"]}},"
            + "\"properties\":{\"cards\":{\"type\":\"array\"}},\"required\":[\"schemaVersion\",\"cards\"]}";
        var (required, actual, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("major", required);
        Assert.Equal("none", actual);
        Assert.False(ok, "removal without a MAJOR bump must be flagged");
        Assert.False(compat, "removals are breaking");
        Assert.True(breaks.Any(b => b.Contains("damage")), "report names the removed value");
        // Same removal under a major bump is accepted (still incompatible, but versioned).
        var newMajor = newS.Replace("card-dsl.v0.1.json", "card-dsl.v1.0.json").Replace("Card DSL v0.1", "Card DSL v1.0");
        var (required3, actual3, ok3, compat3, _, _) = ParseReport(SchemaDiff.CompareJson(oldS, newMajor));
        Assert.Equal("major", required3);
        Assert.Equal("major", actual3);
        Assert.True(ok3, "1.0 covers the breaking change");
        Assert.False(compat3);
    }

    // 0.3.3 (ruling 9be8fc7 R3): an added property is an addition, a removed one is breaking; before 0.3.3 neither was seen.
    [MtgTest]
    public static void Test_SchemaDiff_PropertiesAreSeen_R3()
    {
        string Obj(string version, string props) => MiniSchema(version, ",\"thing\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{" + props + "}}");
        var oldS = Obj("0.1", "\"a\":{\"type\":\"string\"}");
        var added = Obj("0.1", "\"a\":{\"type\":\"string\"},\"b\":{\"type\":\"string\"}");
        var (req, _, ok, compat, adds, _) = ParseReport(SchemaDiff.CompareJson(oldS, added));
        Assert.True(req == "minor" && !ok && compat, "a new property needs a MINOR bump");
        Assert.True(adds.Contains("property #/$defs/thing: +b"), "the addition is named: " + string.Join("; ", adds));
        var (req2, _, ok2, compat2, _, breaks2) = ParseReport(SchemaDiff.CompareJson(added, Obj("0.2", "\"a\":{\"type\":\"string\"}")));
        Assert.True(req2 == "major" && !ok2 && !compat2 && breaks2.Contains("property #/$defs/thing: -b"), "a removed property is breaking");
        // The real case the ruling names: v0.6 -> v0.7 added keyword/duration/orColors to effectV06; versionOk still holds.
        var (rq, _, vok, _, adds3, _) = ParseReport(SchemaDiff.CompareJson(File.ReadAllText(V06GridTests.RepoFile("src/schema/card-dsl.v0.6.json")),
            File.ReadAllText(V06GridTests.RepoFile("src/schema/card-dsl.v0.7.json"))));
        Assert.True(rq == "minor" && vok, "v0.6 -> v0.7 stays a valid MINOR");
        foreach (var p in new[] { "duration", "keyword", "orColors" }) Assert.True(adds3.Contains("property #/$defs/effectV06: +" + p), "v0.7 adds " + p);
    }

    // 0.3.3: oneOf -> anyOf over the same branches accepts a superset (MINOR); anyOf -> oneOf narrows (MAJOR).
    [MtgTest]
    public static void Test_SchemaDiff_CombinatorChanges()
    {
        string Comb(string version, string kw) => MiniSchema(version, ",\"ab\":{\"" + kw + "\":[{\"type\":\"string\"},{\"minLength\":1}]}");
        var (req, _, ok, compat, adds, _) = ParseReport(SchemaDiff.CompareJson(Comb("0.1", "oneOf"), Comb("0.2", "anyOf")));
        Assert.True(req == "minor" && ok && compat && adds.Any(a => a.StartsWith("combinator #/$defs/ab: oneOf -> anyOf")), "loosening: " + string.Join("; ", adds));
        var (req2, _, ok2, _, _, breaks2) = ParseReport(SchemaDiff.CompareJson(Comb("0.1", "anyOf"), Comb("0.2", "oneOf")));
        Assert.True(req2 == "major" && !ok2 && breaks2.Any(b => b.StartsWith("combinator #/$defs/ab: anyOf -> oneOf")), "narrowing is breaking");
    }

    [MtgTest]
    public static void Test_SchemaDiff_RequiredAndPatternAreBreaking()
    {
        var oldS = MiniSchema("0.1", "");
        var newS = MiniSchema("0.2", "").Replace("\"required\":[\"schemaVersion\",\"cards\"]", "\"required\":[\"schemaVersion\",\"cards\",\"oracleId\"]");
        var (required, _, ok, _, _, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("major", required);
        Assert.False(ok, "new required property breaks old files even under a minor bump");
        Assert.True(breaks.Any(b => b.Contains("oracleId")));
        var patOld = MiniSchema("0.1", "").Replace("\"type\":\"array\"", "\"type\":\"array\",\"pattern\":\"^a\"");
        var patNew = MiniSchema("0.2", "").Replace("\"type\":\"array\"", "\"type\":\"array\",\"pattern\":\"^b\"");
        var (required2, _, _, _, _, breaks2) = ParseReport(SchemaDiff.CompareJson(patOld, patNew));
        Assert.Equal("major", required2);
        Assert.True(breaks2.Count > 0, "pattern changes are meaning changes");
    }

    [MtgTest]
    public static void Test_SchemaDiff_AppendedOneOfBranchIsAdditive()
    {
        // Appending a oneOf alternative (with its own required fields) cannot
        // reject old-valid documents: they validate against the old branches.
        var oldS = "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v0.1.json\","
            + "\"title\":\"MTG Engine Card DSL v0.1\",\"type\":\"object\","
            + "\"oneOf\":[{\"type\":\"object\",\"required\":[\"a\"]}]}";
        var newS = "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v0.2.json\","
            + "\"title\":\"MTG Engine Card DSL v0.2\",\"type\":\"object\","
            + "\"oneOf\":[{\"type\":\"object\",\"required\":[\"a\"]},{\"type\":\"object\",\"required\":[\"b\",\"c\"]}]}";
        var (required, actual, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("minor", required);
        Assert.Equal("minor", actual);
        Assert.True(ok, "appended oneOf branch is a MINOR addition");
        Assert.True(compat);
        Assert.Equal(0, breaks.Count);
    }

    [MtgTest]
    public static void Test_SchemaDiff_VersionMarkerPatternExempt()
    {
        // The file's own version-marker pattern names the bump itself (every MINOR
        // bump rewrites 0.1->0.2 by definition), so it is exempt from the
        // pattern-is-breaking rule. Any other pattern change stays breaking.
        var oldS = MiniSchema("0.1", "").Replace("\"properties\":{\"cards\"",
            "\"properties\":{\"schemaVersion\":{\"pattern\":\"^0\\\\.1\"},\"cards\"");
        var newS = MiniSchema("0.2", ",\"trigger-node\":{\"enum\":[\"draw\"]}").Replace("\"properties\":{\"cards\"",
            "\"properties\":{\"schemaVersion\":{\"pattern\":\"^0\\\\.2\"},\"cards\"");
        var (required, actual, ok, compat, adds, breaks) = ParseReport(SchemaDiff.CompareJson(oldS, newS));
        Assert.Equal("minor", required);
        Assert.Equal("minor", actual);
        Assert.True(ok, "version-marker rewrite + additions is a clean MINOR");
        Assert.True(compat);
        Assert.True(breaks.Count == 0, "version-marker pattern must not flag breaking");
        Assert.True(adds.Count > 0);
    }

    // --- check-card expect ---

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    private static string WithExpect(string cardJson, string expectJson)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + cardJson.Substring(0, cardJson.Length - 1) + ",\"expect\":" + expectJson + "}]}";

    [MtgTest]
    public static void Test_CheckCard_ExpectSpellDraws()
    {
        string div = "{\"id\":\"divination\",\"oracleId\":\"div-test\",\"name\":\"Divination\",\"text\":\"Draw two cards.\",\"manaCost\":\"{2}{U}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":2}]}}";
        string o = OutcomeOf(CheckCard.RunJson(WithExpect(div, "{\"draws\":2}")), "divination");
        Assert.True(o.StartsWith("pass"), o);
        Assert.Contains(o, "expect ok (draws=2)");
        string bad = OutcomeOf(CheckCard.RunJson(WithExpect(div, "{\"draws\":3}")), "divination");
        Assert.True(bad.StartsWith("fail"), bad);
        Assert.Contains(bad, "expect mismatch: draws 2 != 3");
    }

    [MtgTest]
    public static void Test_CheckCard_ExpectTargetDestroyed()
    {
        string mur = "{\"id\":\"murder\",\"oracleId\":\"mur-test\",\"name\":\"Murder\",\"text\":\"Destroy target creature.\",\"manaCost\":\"{1}{B}{B}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":\"targetCreature\"}]}}";
        string o = OutcomeOf(CheckCard.RunJson(WithExpect(mur, "{\"targetDestroyed\":true}")), "murder");
        Assert.True(o.StartsWith("pass"), o);
        Assert.Contains(o, "targetDestroyed=true");
        string bad = OutcomeOf(CheckCard.RunJson(WithExpect(mur, "{\"targetDestroyed\":false}")), "murder");
        Assert.True(bad.StartsWith("fail"), bad);
        Assert.Contains(bad, "expect mismatch");
    }

    [MtgTest]
    public static void Test_CheckCard_ExpectTriggerDrawsAndLife()
    {
        string imp = "{\"id\":\"mire_imp\",\"oracleId\":\"imp-test\",\"name\":\"Mire Imp\",\"manaCost\":\"{1}{B}\",\"types\":[\"Creature\"],\"subtypes\":[\"Imp\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}";
        string o = OutcomeOf(CheckCard.RunJson(WithExpect(imp, "{\"triggerPlaced\":true,\"draws\":1}")), "mire_imp");
        Assert.True(o.StartsWith("pass"), o);
        Assert.Contains(o, "draws=1");
        string font = "{\"id\":\"font\",\"oracleId\":\"font-test\",\"name\":\"Font\",\"manaCost\":\"{1}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Cleric\"],\"power\":1,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"scope\":\"self\"},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":3}]}]}";
        string o2 = OutcomeOf(CheckCard.RunJson(WithExpect(font, "{\"triggerPlaced\":true,\"lifeGained\":3}")), "font");
        Assert.True(o2.StartsWith("pass"), o2);
        Assert.Contains(o2, "lifeGained=3");
        string bad = OutcomeOf(CheckCard.RunJson(WithExpect(imp, "{\"draws\":2}")), "mire_imp");
        Assert.True(bad.StartsWith("fail"), bad);
        Assert.Contains(bad, "expect mismatch: draws 1 != 2");
    }

    [MtgTest]
    public static void Test_CheckCard_ExpectUnknownKeyFails()
    {
        string div = "{\"id\":\"divination\",\"oracleId\":\"div-test\",\"name\":\"Divination\",\"text\":\"Draw two cards.\",\"manaCost\":\"{2}{U}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":2}]}}";
        string o = OutcomeOf(CheckCard.RunJson(WithExpect(div, "{\"power\":99}")), "divination");
        Assert.True(o.StartsWith("fail"), o);
        Assert.Contains(o, "unknown expect key");
    }

    [MtgTest]
    public static void Test_Capabilities_CardTypesAndSupertypesAreLoaderTables()
    {
        // Pin: the contract vocabulary (a change here is a deliberate contract change). 0.3.5 (AE, ruling f6ebf39): + Artifact; 0.3.6 (T1, ruling 669541a): + Enchantment.
        Assert.Equal("Artifact,Creature,Enchantment,Instant,Land,Sorcery", string.Join(",", DslCapabilities.CardTypes));
        Assert.Equal("Basic,Legendary", string.Join(",", DslCapabilities.Supertypes));
        // Each manifest cardType is accepted by the loader as a single-type card (reason never names the type set).
        foreach (var t in DslCapabilities.CardTypes)
        {
            string id = "ct_" + t.ToLowerInvariant();
            var c = DslLoader.LoadFromJson(Doc(Mini(id, "\"" + t + "\"", ",\"power\":1,\"toughness\":1"))).Get(id);
            Assert.True(c.UnsupportedReason == null || !c.UnsupportedReason.Contains("type set"), t + " accepted: " + c.UnsupportedReason);
        }
        // Outside the table is a named rejection, and so is a type set that isn't implemented. 0.3.33 (ruling 5d9d7e3): a set of
        // combinable types loads (Creature + Land is Dryad Arbor's Land Creature), so the unimplemented set is now Instant + Sorcery.
        foreach (var (kinds, part) in new[] { ("\"Planeswalker\"", "card type 'Planeswalker'"), ("\"Instant\",\"Sorcery\"", "type set") })
        {
            var c = DslLoader.LoadFromJson(Doc(Mini("ct_bad", kinds, ",\"power\":1,\"toughness\":1"))).Get("ct_bad");
            Assert.False(c.Supported);
            Assert.True(c.UnsupportedReason!.Contains(part), c.UnsupportedReason);
        }
        Assert.True(DslLoader.LoadFromJson(Doc(Mini("ct_arbor", "\"Land\",\"Creature\"", ",\"power\":1,\"toughness\":1"))).Get("ct_arbor").Supported, "Land Creature loads (0.3.33)");
        foreach (var st in DslCapabilities.Supertypes)
        {
            var c = DslLoader.LoadFromJson(Doc(Mini("st_ok", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"supertypes\":[\"" + st + "\"]"))).Get("st_ok");
            Assert.True(c.UnsupportedReason == null || !c.UnsupportedReason.Contains("supertype"), st + " accepted: " + c.UnsupportedReason);
        }
        var bad = DslLoader.LoadFromJson(Doc(Mini("st_bad", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"supertypes\":[\"Snow\"]"))).Get("st_bad");
        Assert.False(bad.Supported);
        Assert.True(bad.UnsupportedReason!.Contains("supertype 'Snow'"), bad.UnsupportedReason);
    }

    [MtgTest]
    public static void Test_Capabilities_SpellTriplesGrid()
    {
        // Valid parameters for every node, held fixed: the triple is then the only thing that varies,
        // so acceptance <=> membership in spellTriples, and a rejection here is a triple rejection.
        // T1 (ruling 8f3814e): each node gets only its own v0.6 fields (a field lowering would drop is a named rejection).
        var goodFields = new (string key, string json)[] { ("count", "1"), ("amount", "1"), ("kind", "\"p1p1\""), ("destination", "\"hand\""), ("name", "\"Tok\""), ("types", "[\"Creature\"]"), ("power", "1"), ("toughness", "1") };
        string Good(string node) => string.Concat(goodFields.Where(f => V06Tables.Default.EffectNodes.TryGetValue(node, out var sp) && sp.Slots.TryGetValue(f.key, out var sl) && sl.Since == null).Select(f => ",\"" + f.key + "\":" + f.json));
        Assert.Equal(31, DslVocabulary.SpellTriples.Length); // pin: the 0.2.19 contract vocabulary (24) + G1's two (0.3.14) + 0.3.35's two (grantKeyword/pump on targetCreature) + 0.3.47's three (destroy of a permanent, an artifact, an enchantment)
        var listed = DslVocabulary.SpellTriples.ToHashSet();
        var effectTargets = DslVocabulary.EffectTargets.Concat(new[] { "eachCreature" }).Distinct().ToArray();
        int accepted = 0, rejected = 0, n = 0;
        // 0.3.42 (v0.28, §4): cantCast is a spell node with no target (Silence), so it has no triple: a pre-0.6 file naming
        // it with a target is refused by name for the dropped field, checked after the grid.
        var gridNodes = DslVocabulary.SpellEffectNodes.Where(x => x != "cantCast").ToArray();
        foreach (var node in gridNodes)
            foreach (var tgt in effectTargets)
                foreach (var targets in DslVocabulary.SpellTargets)
                {
                    string id = "grid_" + n++;
                    string json = Mini(id, "\"Instant\"", ",\"manaCost\":\"{1}\",\"spell\":{\"targets\":\"" + targets
                        + "\",\"effects\":[{\"node\":\"" + node + "\",\"target\":\"" + tgt + "\"" + Good(node) + "}]}");
                    var c = DslLoader.LoadFromJson(Doc(json)).Get(id);
                    bool inTable = listed.Contains((node, tgt, targets));
                    // G1: a triple naming a v0.6-only word is listed, but a pre-0.6 file (this grid's) rejects it by name.
                    bool v06Only = DslVocabulary.G1SpellWords.Contains(tgt) || DslVocabulary.G1SpellWords.Contains(targets)
                        || DslVocabulary.TargetWordsSince.ContainsKey(tgt) || DslVocabulary.TargetWordsSince.ContainsKey(targets) // 0.3.47: the destroy words
                        || (inTable && DslVocabulary.V06OnlySpellNodes.Contains(node)); // 0.3.35: v0.7+ nodes
                    if (inTable && v06Only) { accepted++; Assert.True(!c.Supported && c.UnsupportedReason!.Contains("needs a v0.6+ file"), $"{node}/{tgt}/{targets}: v0.6-only: {c.UnsupportedReason}"); }
                    else if (inTable) { accepted++; Assert.True(c.Supported, $"{node}/{tgt}/{targets} is in spellTriples but rejected: {c.UnsupportedReason}"); }
                    else
                    {
                        rejected++;
                        Assert.False(c.Supported, $"{node}/{tgt}/{targets} is not in spellTriples but loads");
                        Assert.True(c.UnsupportedReason!.Contains(v06Only ? "needs a v0.6+ file" : "not implemented in Phase 2"), "triple rejection reason: " + c.UnsupportedReason);
                    }
                }
        Assert.Equal(DslVocabulary.SpellTriples.Length, accepted);
        Assert.Equal(gridNodes.Length * effectTargets.Length * DslVocabulary.SpellTargets.Length, accepted + rejected);
        Assert.False(DslVocabulary.SpellTriples.Any(t => t.Item1 == "cantCast"));
        var cc = DslLoader.LoadFromJson(Doc(Mini("grid_cc", "\"Instant\"", ",\"manaCost\":\"{1}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"cantCast\",\"target\":\"opponent\"}]}"))).Get("grid_cc");
        Assert.False(cc.Supported);
        Assert.True(cc.UnsupportedReason!.Contains("not implemented"), "cantCast in a pre-0.6 file: " + cc.UnsupportedReason);
        // Parameter rejection is a different cause: a listed triple with count 0 is rejected, and not as a triple.
        var p = DslLoader.LoadFromJson(Doc(Mini("grid_p", "\"Instant\"", ",\"manaCost\":\"{1}\",\"spell\":{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetAny\",\"amount\":0}]}"))).Get("grid_p"); // T1: amount, damage's own field
        Assert.False(p.Supported);
        Assert.True(p.UnsupportedReason!.Contains("invalid parameters") && !p.UnsupportedReason.Contains("not implemented"), p.UnsupportedReason);
    }

    [MtgTest]
    public static void Test_Capabilities_LimitTablesAreLoaderTables()
    {
        // Pins (0.2.19 contract vocabulary) + behavior at the edge of each table.
        Assert.Equal("activated=2,spell=1,trigger=1", string.Join(",", DslCapabilities.EffectsPerAbility.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value)));
        Assert.Equal("attacks,attacksUnblocked,becomesBlocked,becomesTapped,becomesTarget,blocks,dealsDamage,dies,entersBattlefield,isDealtDamage,leavesBattlefield", string.Join(",", DslCapabilities.SelfScopedTriggerEvents));
        Assert.Equal("faces,modes", string.Join(",", DslCapabilities.UnsupportedCardKeys)); // 0.3.38: `faces` is still unsupported except as the dfc slot (manifest v06.dfc)
        Assert.Equal(1, DslVocabulary.WardMaxPerCard);
        Assert.Equal("tap/addMana/you", string.Join(",", DslVocabulary.ActivatedShapes.Select(a => a.Cost + "/" + a.Node + "/" + a.Target)));
        // unsupportedCardKeys: each key present => unsupported; absent => the same card loads.
        foreach (var key in DslCapabilities.UnsupportedCardKeys)
        {
            var c = DslLoader.LoadFromJson(Doc(Mini("uk_" + key, "\"Creature\"", ",\"power\":1,\"toughness\":1,\"" + key + "\":[]"))).Get("uk_" + key);
            Assert.False(c.Supported, key + " must make the card unsupported");
        }
        Assert.True(DslLoader.LoadFromJson(Doc(Mini("uk_none", "\"Creature\"", ",\"power\":1,\"toughness\":1"))).Get("uk_none").Supported);
        // effectsPerAbility: one effect loads, two do not (spell).
        string two = ",\"manaCost\":\"{1}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1},{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}";
        Assert.False(DslLoader.LoadFromJson(Doc(Mini("epa2", "\"Instant\"", two))).Get("epa2").Supported);
        // ward: one mana ward loads; two wards do not.
        string w1 = "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}";
        Assert.True(DslLoader.LoadFromJson(Doc(Mini("w1", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"abilities\":[" + w1 + "]"))).Get("w1").Supported);
        Assert.False(DslLoader.LoadFromJson(Doc(Mini("w2", "\"Creature\"", ",\"power\":1,\"toughness\":1,\"abilities\":[" + w1 + "," + w1 + "]"))).Get("w2").Supported);
    }
}

/// <summary>Ruling 9be8fc7 F1: in v0.6/v0.7, $defs/ability was a oneOf whose legacy activated/triggered branches also match
/// v0.6 shapes, so a valid v0.6+ activated ability matched twice and failed. v0.8 is the same schema with that oneOf an anyOf
/// over the same branches (the v0.6/v0.7 files stay published unchanged, I13). The validator run itself is the Python CI step
/// (tools/schema-conformance); this pins the structure.</summary>
public static class SchemaV08Tests
{
    [MtgTest]
    public static void Test_SchemaV08_AbilityIsAnyOfOverTheV07Branches_F1()
    {
        using var v7 = System.Text.Json.JsonDocument.Parse(File.ReadAllText(V06GridTests.RepoFile("src/schema/card-dsl.v0.7.json")));
        using var v8 = System.Text.Json.JsonDocument.Parse(File.ReadAllText(V06GridTests.RepoFile("src/schema/card-dsl.v0.8.json")));
        var a7 = v7.RootElement.GetProperty("$defs").GetProperty("ability");
        var a8 = v8.RootElement.GetProperty("$defs").GetProperty("ability");
        bool shape = a7.TryGetProperty("oneOf", out var b7) & !a8.TryGetProperty("oneOf", out _) & a8.TryGetProperty("anyOf", out var b8);
        Assert.True(shape, "v0.7 oneOf, v0.8 anyOf");
        Assert.Equal(b7.GetRawText(), b8.GetRawText(), "same branches");
        // Everything else is v0.7 apart from the version markers and the two descriptions.
        var n7 = System.Text.Json.Nodes.JsonNode.Parse(v7.RootElement.GetRawText())!.AsObject();
        var n8 = System.Text.Json.Nodes.JsonNode.Parse(v8.RootElement.GetRawText())!.AsObject();
        foreach (var n in new[] { n7, n8 })
        {
            foreach (var k in new[] { "$id", "title", "description" }) n.Remove(k);
            n["properties"]!["schemaVersion"]!.AsObject().Remove("pattern");
            var ab = n["$defs"]!["ability"]!.AsObject(); ab.Remove("description");
            var br = ab["oneOf"] ?? ab["anyOf"]; ab.Remove("oneOf"); ab.Remove("anyOf"); ab["branches"] = br!.DeepClone();
        }
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(n7, n8), "v0.8 = v0.7 + the combinator change");
        Assert.True(DslVersion.IsCompatible("0.8", out _), "the engine accepts v0.8 files");
    }
}
