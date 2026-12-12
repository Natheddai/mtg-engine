// Test-side generators for the v0.6 loader <=> manifest-oracle proof (walkthrough 5.4): baselines, slot catalogs,
// variant sets. Everything here is derived from the SERIALIZED manifest plus the hand-written baseline cards; none of
// it reads the engine's tables, so a manifest that drifts from the loader shows up as a verdict disagreement.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

public static class V06Grid
{
    public static readonly string Manifest = DslCapabilities.ToJson();
    private static readonly JsonElement MJ = JsonDocument.Parse(Manifest).RootElement.Clone();
    private static JsonElement V06 => MJ.GetProperty("v06");

    public sealed record Slot(string Path, List<string?> Variants);
    public sealed record Filler(string Name, string Kind, string Prefix, string Json);

    private const string Head = "\"id\":\"g\",\"oracleId\":\"g\",\"name\":\"G\",\"manaCost\":\"{1}\",\"power\":1,\"toughness\":1,";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string TgtCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string Team = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";

    public static readonly Filler[] Fillers =
    {
        new("spell", "spell", "spell", "{" + Head + "\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":" + TgtCreature + "}]}}"),
        new("triggered", "triggered", "abilities[0]", "{" + Head + "\"types\":[\"Creature\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}]}"),
        new("activated", "activated", "abilities[0]", "{" + Head + "\"types\":[\"Land\"],\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"target\":" + You + "}]}]}"),
        new("static", "static", "abilities[0]", "{" + Head + "\"types\":[\"Creature\"],\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + Team + ",\"duration\":\"indefinite\",\"power\":1,\"toughness\":1}]}"),
        new("ward", "ward", "abilities[0]", "{" + Head + "\"types\":[\"Creature\"],\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]}"),
        // 0.3.5 T1 (ruling edb1cc6): an Equipment, since equip needs the Equipment subtype (constraint equipNeedsEquipmentSubtype).
        new("keyword", "keyword", "abilities[0]", "{" + Head + "\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}]}]}"),
    };

    /// <summary>One filler per (ability kind, effect node the kind defines): the base filler with its effect replaced by that node's
    /// base effect (and, for a spell, the spell `targets` its first triple uses). Their slot catalogs sweep every node's own slots,
    /// not only the node the base filler happens to carry.</summary>
    public static readonly Filler[] NodeFillers = BuildNodeFillers();
    public static readonly Filler[] AllFillers = Fillers.Concat(NodeFillers).ToArray();

    private static Filler[] BuildNodeFillers()
    {
        var list = new List<Filler>();
        foreach (var f in Fillers.Where(x => x.Kind is "spell" or "triggered" or "activated"))
        {
            var ak = V06.GetProperty("abilityKinds").GetProperty(f.Kind);
            foreach (var n in ak.GetProperty("effects").EnumerateArray().Select(x => x.GetString()!))
            {
                var edits = new List<(string, string?)> { (f.Prefix + ".effects[0]", BaseEffect(n, f.Kind)) };
                if (f.Kind == "spell")
                {
                    var tr = MJ.GetProperty("spellTriples").EnumerateArray().FirstOrDefault(t => t.GetProperty("node").GetString() == n);
                    if (tr.ValueKind == JsonValueKind.Object) edits.Add(("spell.targets", Q(tr.GetProperty("targets").GetString()!)));
                }
                list.Add(new Filler($"{f.Name}:{n}", f.Kind, f.Prefix, Apply(f.Json, edits.ToArray())));
            }
        }
        return list.ToArray();
    }

    // ------------------------------------------------------------------ verdicts
    public static (bool Supported, string? Cause) Loader(string cardJson)
    {
        try
        {
            var db = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + cardJson + "]}");
            var d = db.All.First(x => x.Id == "g");
            return (d.Supported, d.Supported ? null : d.UnsupportedCause);
        }
        catch (InvalidDataException) { return (false, "Throw"); }
    }

    public static string Show((bool, string?) v) => v.Item1 ? "supported" : "rejected:" + v.Item2;

    // ------------------------------------------------------------------ editing
    /// <summary>Set (json) or remove (null) the value at a path such as "abilities[0].effects[0].count".</summary>
    public static string Apply(string json, params (string Path, string? Val)[] edits)
    {
        var root = JsonNode.Parse(json)!;
        foreach (var (path, val) in edits)
        {
            var segs = path.Split('.');
            JsonNode cur = root;
            for (int i = 0; i < segs.Length; i++)
            {
                string name = segs[i]; int? idx = null;
                int br = name.IndexOf('[');
                if (br >= 0) { idx = int.Parse(name.Substring(br + 1, name.Length - br - 2)); name = name.Substring(0, br); }
                bool last = i == segs.Length - 1;
                if (last && idx == null)
                {
                    var o = cur.AsObject();
                    if (val == null) o.Remove(name); else o[name] = JsonNode.Parse(val);
                }
                else
                {
                    var o = cur.AsObject();
                    if (o[name] == null) o[name] = idx == null ? new JsonObject() : new JsonArray();
                    var child = o[name]!;
                    if (idx != null)
                    {
                        var a = child.AsArray();
                        if (last) { if (val == null) a.RemoveAt(idx.Value); else a[idx.Value] = JsonNode.Parse(val); }
                        else cur = a[idx.Value]!;
                    }
                    else cur = child;
                }
            }
        }
        return root.ToJsonString();
    }

    // ------------------------------------------------------------------ variants (all from the manifest)
    private static string Q(string s) => JsonSerializer.Serialize(s);
    private static IEnumerable<string> Sample(IEnumerable<string> all, int max = 6)
    {
        var l = all.ToList();
        if (l.Count <= max) return l;
        var r = new List<string>();
        for (int i = 0; i < max; i++) r.Add(l[i * (l.Count - 1) / (max - 1)]);
        return r.Distinct();
    }

    private static string[] Values(JsonElement spec)
    {
        if (spec.TryGetProperty("valuesFrom", out var vf) && vf.GetString() == "subtypes") return V06.GetProperty("subtypes").EnumerateArray().Select(x => x.GetString()!).ToArray();
        return spec.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString()!).ToArray() : Array.Empty<string>();
    }

    public static List<string?> SelectorVariants(string position)
    {
        var l = new List<string?> { null, "null", "7", "{}", "\"x\"", "{\"of\":\"__bogus\"}", "{\"__bogus\":1,\"of\":\"permanent\"}", "{\"self\":true}", "{\"self\":true,\"of\":\"permanent\"}", "{\"mode\":\"target\",\"of\":\"card\"}" };
        if (V06.GetProperty("selector").GetProperty("shorthands").TryGetProperty(position, out var words))
            foreach (var w in words.EnumerateObject()) l.Add(w.Value.GetString());
        foreach (var f in V06.GetProperty("selector").GetProperty("fields").EnumerateObject())
        {
            string t = f.Value.GetProperty("type").GetString()!;
            string fn = f.Name;
            var vals = Values(f.Value);
            switch (t)
            {
                case "bool": l.Add($"{{\"of\":\"permanent\",{Q(fn)}:true}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:\"s\"}}"); break;
                case "string": l.Add($"{{\"of\":\"permanent\",{Q(fn)}:\"x\"}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:\"\"}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:3}}"); break;
                case "enum":
                    if (fn == "of") { foreach (var v in vals) l.Add($"{{\"of\":{Q(v)}}}"); break; }
                    foreach (var v in Sample(vals)) l.Add($"{{\"of\":\"permanent\",{Q(fn)}:{Q(v)}}}");
                    l.Add($"{{\"of\":\"permanent\",{Q(fn)}:\"__bogus\"}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:7}}");
                    break;
                case "enumlist":
                    foreach (var v in Sample(vals, 4)) l.Add($"{{\"of\":\"permanent\",{Q(fn)}:[{Q(v)}]}}");
                    l.Add($"{{\"of\":\"permanent\",{Q(fn)}:[]}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:[\"__bogus\"]}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:\"s\"}}"); l.Add($"{{\"of\":\"permanent\",{Q(fn)}:[1]}}");
                    break;
                case "stats":
                    foreach (var st in f.Value.GetProperty("sub").GetProperty("stat").EnumerateArray())
                        foreach (var op in f.Value.GetProperty("sub").GetProperty("op").EnumerateArray())
                            l.Add($"{{\"of\":\"permanent\",\"stats\":[{{\"stat\":{Q(st.GetString()!)},\"op\":{Q(op.GetString()!)},\"value\":4}}]}}");
                    l.Add("{\"of\":\"permanent\",\"stats\":[{\"stat\":\"__bogus\",\"op\":\">=\",\"value\":4}]}"); l.Add("{\"of\":\"permanent\",\"stats\":[]}");
                    l.Add("{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\"=\"}]}"); l.Add("{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\"=\",\"value\":1,\"x\":1}]}");
                    break;
                case "quantity":
                    foreach (var k in f.Value.GetProperty("sub").GetProperty("kind").EnumerateArray()) l.Add($"{{\"of\":\"permanent\",\"quantity\":{{\"kind\":{Q(k.GetString()!)},\"n\":1}}}}");
                    l.Add("{\"of\":\"permanent\",\"quantity\":{\"kind\":\"one\",\"n\":0}}"); l.Add("{\"of\":\"permanent\",\"quantity\":{\"kind\":\"__bogus\"}}"); l.Add("{\"of\":\"permanent\",\"quantity\":3}");
                    break;
            }
        }
        return l.Distinct().ToList();
    }

    public static List<string?> AmountVariants()
    {
        var l = new List<string?> { null, "null", "1", "0", "-1", "2", "\"s\"", "1.5", "{}", "{\"kind\":\"__bogus\"}", "{\"kind\":\"fixed\",\"n\":2}", "{\"kind\":\"fixed\",\"n\":0}", "{\"kind\":\"fixed\"}", "{\"kind\":\"x\"}",
            "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\"}}", "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]}}", "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\"},\"times\":2}", "{\"kind\":\"count\"}",
            "{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"source\"}", "{\"kind\":\"statOf\",\"stat\":\"__bogus\",\"of\":\"source\"}" };
        return l;
    }

    public static List<string?> ConditionVariants()
    {
        var l = new List<string?> { null, "null", "7", "{}", "{\"condition\":\"__bogus\"}", "{\"condition\":\"controlsCommander\"}", "{\"condition\":\"controlsCommander\",\"x\":1}",
            "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"definition\":\"x\"}}", "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"definition\":\"x\"},\"atLeast\":2}",
            "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\"}}", "{\"condition\":\"controls\"}", "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]}}",
            "{\"condition\":\"opponents\",\"atLeast\":2}", "{\"condition\":\"opponents\",\"atLeast\":0}", "{\"condition\":\"not\",\"of\":{\"condition\":\"controlsCommander\"}}", "{\"condition\":\"not\"}",
            "{\"condition\":\"all\",\"of\":[{\"condition\":\"controlsCommander\"}]}", "{\"condition\":\"any\",\"of\":[{\"condition\":\"controlsCommander\"},{\"condition\":\"turn\",\"whose\":\"you\"}]}", "{\"condition\":\"any\",\"of\":[]}" };
        foreach (var k in V06.GetProperty("conditions").GetProperty("kinds").EnumerateObject())
        {
            if (!k.Value.TryGetProperty("params", out var ps)) continue;
            foreach (var p in ps.EnumerateObject())
                if (p.Value.GetProperty("type").GetString() == "enum")
                {
                    foreach (var v in Values(p.Value)) l.Add($"{{\"condition\":{Q(k.Name)},{Q(p.Name)}:{Q(v)}}}");
                    l.Add($"{{\"condition\":{Q(k.Name)},{Q(p.Name)}:\"__bogus\"}}");
                }
        }
        return l.Distinct().ToList();
    }

    public static List<string?> CostVariants()
    {
        var l = new List<string?> { null, "null", "7", "[]", "[7]", "[{}]", "[{\"cost\":\"__bogus\"}]", "[{\"cost\":\"tap\"},{\"cost\":\"tap\"}]", "[{\"cost\":\"tap\"},{\"cost\":\"mana\",\"amount\":\"{1}\"}]",
            "[{\"cost\":\"tap\",\"x\":1}]", "[{\"cost\":\"mana\"}]", "[{\"cost\":\"mana\",\"amount\":\"{X}\"}]", "[{\"cost\":\"mana\",\"amount\":3}]", "[{\"cost\":\"mana\",\"amount\":\"{1}{W}\"}]", "[{\"cost\":\"mana\",\"amount\":\"\"}]",
            "[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}]", "[{\"cost\":\"sacrifice\",\"selector\":{\"of\":\"permanent\"}}]", "[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true,\"other\":true}}]", "[{\"cost\":\"sacrifice\"}]",
            "[{\"cost\":\"discard\",\"count\":1}]", "[{\"cost\":\"discard\",\"selector\":{\"self\":true}}]", "[{\"cost\":\"discard\",\"count\":0}]", "[{\"cost\":\"payLife\",\"amount\":2}]", "[{\"cost\":\"payLife\",\"amount\":0}]",
            "[{\"cost\":\"removeCounters\",\"kind\":\"p1p1\",\"count\":1}]", "[{\"cost\":\"removeCounters\",\"kind\":\"__bogus\",\"count\":1}]", "[{\"cost\":\"untap\"}]" };
        foreach (var k in V06.GetProperty("costs").GetProperty("kinds").EnumerateObject()) l.Add($"[{{\"cost\":{Q(k.Name)}}}]");
        return l.Distinct().ToList();
    }

    public static List<string?> SpecVariants(JsonElement spec, string kind)
    {
        string type = spec.GetProperty("type").GetString()!;
        string? pos = spec.TryGetProperty("position", out var p) ? p.GetString() : null;
        var vals = Values(spec);
        var l = new List<string?> { null, "null" };
        switch (type)
        {
            case "enum": foreach (var v in vals) l.Add(Q(v)); l.Add("\"__bogus\""); l.Add("7"); break;
            case "int": l.AddRange(new[] { "-1", "0", "1", "3", "\"s\"", "1.5" }); break;
            case "bool": l.AddRange(new[] { "true", "false", "\"s\"" }); break;
            case "string": l.AddRange(new[] { "\"x\"", "\"\"", "3" }); break;
            case "mana": l.AddRange(new[] { "\"{1}{W}\"", "\"{X}\"", "\"abc\"", "3", "\"\"", "\"{2}\"" }); break;
            case "strlist":
                l.AddRange(new[] { "[]", "[\"__bogus\"]", "\"s\"", "[1]" });
                foreach (var v in Sample(vals, 5)) l.Add($"[{Q(v)}]");
                if (vals.Length >= 2) l.Add($"[{Q(vals[0])},{Q(vals[1])}]");
                break;
            case "selector": l = SelectorVariants(pos!); break;
            case "amount": l = AmountVariants(); break;
            case "condition": l = ConditionVariants(); break;
            case "conditions": l.AddRange(new[] { "[]", "7", "[{\"condition\":\"controlsCommander\"}]", "[7]" }); break;
            case "costs": l = CostVariants(); break;
            case "object": l.AddRange(new[] { "{}", "7" }); break;
            case "effects": break;
        }
        return l.Distinct().ToList();
    }

    // ------------------------------------------------------------------ base effect per node
    public static string BaseEffect(string node, string kind)
    {
        if (!V06.GetProperty("effects").TryGetProperty(node, out var en)) return "{\"node\":" + Q(node) + "}";
        var o = new JsonObject { ["node"] = node };
        foreach (var s in en.GetProperty("slots").EnumerateObject())
        {
            if (!(s.Value.TryGetProperty("required", out var r) && r.GetBoolean())) continue;
            string t = s.Value.GetProperty("type").GetString()!;
            JsonNode? v = t switch
            {
                "enum" => JsonValue.Create(s.Value.TryGetProperty("implemented", out var im) && im.GetArrayLength() > 0 ? im[0].GetString() : Values(s.Value).First()),
                "int" => JsonValue.Create(1),
                "string" => JsonValue.Create("x"),
                "amount" => JsonValue.Create(1),
                "strlist" => new JsonArray(s.Value.TryGetProperty("implemented", out var im2) && im2.GetArrayLength() > 0 ? JsonValue.Create(im2[0].GetString()) : JsonValue.Create(Values(s.Value).First())),
                "selector" => JsonNode.Parse(TargetFor(node, kind, s.Value.GetProperty("position").GetString()!)),
                _ => null,
            };
            if (v != null) o[s.Name] = v;
        }
        return o.ToJsonString();
    }

    private static string TargetFor(string node, string kind, string pos)
    {
        if (pos == "search") return "{\"of\":\"card\",\"types\":[\"Land\"]}"; // I: a full selector, no shorthand word
        string? word = null;
        if (kind == "spell") word = MJ.GetProperty("spellTriples").EnumerateArray().Where(t => t.GetProperty("node").GetString() == node).Select(t => t.GetProperty("target").GetString()).FirstOrDefault();
        else if (kind == "triggered" && V06.GetProperty("triggerShapes").TryGetProperty(node, out var ws)) word = ws[0].GetString();
        else if (kind == "activated" && V06.TryGetProperty("activatedTargets", out var aw) && aw.TryGetProperty(node, out var awn)) word = awn[0].GetString();
        else if (kind == "activated") word = MJ.GetProperty("activatedShapes").EnumerateArray().Where(t => t.GetProperty("node").GetString() == node).Select(t => t.GetProperty("target").GetString()).FirstOrDefault();
        var sh = V06.GetProperty("selector").GetProperty("shorthands");
        if (sh.TryGetProperty(pos, out var m) && m.TryGetProperty(word ?? "you", out var sel)) return sel.GetString()!;
        return "{\"mode\":\"target\",\"of\":\"permanent\"}";
    }

    // ------------------------------------------------------------------ slot catalog
    public static List<Slot> Catalog(Filler f)
    {
        var slots = new List<Slot>();
        var ak = V06.GetProperty("abilityKinds").GetProperty(f.Kind);
        string pre = f.Prefix + ".";
        // card level
        slots.Add(new("types", new() { null, "[\"Creature\"]", "[\"Sorcery\"]", "[\"Instant\"]", "[\"Land\"]", "[\"__bogus\"]", "[]", "[\"Creature\",\"Land\"]", "[\"creature\"]", "\"Creature\"", "[1]" }));
        slots.Add(new("supertypes", new() { null, "[]", "[\"Legendary\"]", "[\"Basic\"]", "[\"__bogus\"]", "\"s\"", "[1]" }));
        slots.Add(new("subtypes", new() { null, "[]", "[\"Bear\"]", "[\"Human\",\"Soldier\"]", "[\"__bogus\"]", "[\"bear\"]", "\"s\"" }));
        slots.Add(new("keywords", new() { null, "[]", "[\"flying\"]", "[\"first-strike\"]", "[\"__bogus\"]", "\"s\"" }));
        slots.Add(new("layout", new() { null, "\"normal\"", "\"split\"", "\"mdfc\"", "\"__bogus\"", "7" })); // 0.3.38: dfc is implemented from 0.27 with faces only (a flat dfc card is Structure; B3FacesTests): mdfc keeps the defined-not-implemented cell
        slots.Add(new("faces", new() { null, "[]" }));
        slots.Add(new("modes", new() { null, "[]" }));
        if (f.Kind != "spell")
            slots.Add(new("spell", new() { null, "{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}",
                "{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}", "7" }));
        // ability level
        foreach (var fld in ak.GetProperty("fields").EnumerateObject())
        {
            string path = pre + fld.Name; string t = fld.Value.GetProperty("type").GetString()!;
            if (t == "effects")
            {
                string node = EffectNodeOf(f);
                var eff = new List<string?> { null, "null", "[]", "7", "[7]", "[{}]", "[{\"node\":7}]" };
                string baseE = BaseEffect(node, f.Kind);
                eff.Add($"[{baseE},{baseE}]"); eff.Add($"[{baseE},{baseE},{baseE}]"); eff.Add($"[{baseE}]");
                slots.Add(new(path, eff));
                var nodes = new List<string?> { "{\"node\":\"__bogus\"}" };
                foreach (var n in V06.GetProperty("effects").EnumerateObject().Select(x => x.Name)) nodes.Add(BaseEffect(n, f.Kind));
                nodes.Add("{\"node\":\"destroy\"}");
                slots.Add(new(path + "[0]", nodes));
                if (V06.GetProperty("effects").TryGetProperty(node, out var en))
                    foreach (var s in en.GetProperty("slots").EnumerateObject())
                        slots.Add(new(path + "[0]." + s.Name, SpecVariants(s.Value, f.Kind)));
            }
            else if (t == "object" && fld.Value.TryGetProperty("fields", out var nf))
            {
                slots.Add(new(path, new() { null, "null", "{}", "7" }));
                foreach (var s in nf.EnumerateObject()) slots.Add(new(path + "." + s.Name, SpecVariants(s.Value, f.Kind)));
            }
            else slots.Add(new(path, SpecVariants(fld.Value, f.Kind)));
        }
        if (ak.GetProperty("fields").TryGetProperty("costs", out _))
        {
            // the filler's own first cost object: its params
            string cname = FirstCostKind(f);
            if (cname != "" && V06.GetProperty("costs").GetProperty("kinds").TryGetProperty(cname, out var ck))
                foreach (var s in ck.GetProperty("params").EnumerateObject()) slots.Add(new(pre + "costs[0]." + s.Name, SpecVariants(s.Value, f.Kind)));
        }
        return slots;
    }

    private static string EffectNodeOf(Filler f)
    {
        var root = JsonNode.Parse(f.Json)!;
        JsonNode? n = f.Prefix == "spell" ? root["spell"] : root["abilities"]![0];
        return n!["effects"]?[0]?["node"]?.GetValue<string>() ?? "";
    }

    private static string FirstCostKind(Filler f)
    {
        var root = JsonNode.Parse(f.Json)!;
        JsonNode? n = f.Prefix == "spell" ? root["spell"] : root["abilities"]![0];
        return n!["costs"]?[0]?["cost"]?.GetValue<string>() ?? "";
    }

    /// <summary>The variants of a slot that exist as a path in a card whose ability sits at the filler prefix. Paths in the
    /// catalog already include the prefix for ability-level slots; card-level ones do not.</summary>
    public static string ApplyEdit(string cardJson, string path, string? variant)
    {
        try { return Apply(cardJson, (path, variant)); }
        catch (Exception) { return cardJson; }
    }

    // ------------------------------------------------------------------ deterministic PRNG (the engine's own SplitMix64)
    public sealed class Rand
    {
        private RngState s;
        public Rand(ulong seed) { s = RngState.FromSeed(seed); }
        public int Next(int bound) { var (v, n) = s.NextInt(bound); s = n; return v; }
        public T Pick<T>(IReadOnlyList<T> l) => l[Next(l.Count)];
    }

    // ------------------------------------------------------------------ manifest tampering (ablations)
    public static string Tamper(Action<JsonNode> edit)
    {
        var root = JsonNode.Parse(Manifest)!;
        edit(root);
        return root.ToJsonString();
    }
}
