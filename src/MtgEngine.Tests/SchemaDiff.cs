using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
// Headless `schema-diff <old> <new>`: compare two card-DSL JSON Schemas, report
// additions and breaking changes, and enforce the versioning rule (spec §1:
// additions need a MINOR bump, removals/meaning changes need a MAJOR bump).
// Exits 0 when the new file's version covers the detected change class,
// 2 when it does not (version-rule violation), 1 on IO/parse failure.

namespace MtgEngine.Tests;

public static class SchemaDiff
{
    /// <summary>Compare two schema JSON texts. Testable core; deterministic key order.</summary>
    public static string CompareJson(string oldJson, string newJson)
    {
        var report = Compare(Doc(oldJson, "old"), Doc(newJson, "new"));
        return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>CLI entry: schema-diff &lt;old&gt; &lt;new&gt;.</summary>
    public static int RunFiles(string oldPath, string newPath)
    {
        string a, b;
        try { a = File.ReadAllText(oldPath); }
        catch (Exception ex) { Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"read old: " + ex.Message + "\"}"); return 1; }
        try { b = File.ReadAllText(newPath); }
        catch (Exception ex) { Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"read new: " + ex.Message + "\"}"); return 1; }
        JsonDocument da, db;
        try { da = Doc(a, "old"); }
        catch (Exception ex) { Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"parse old: " + ex.Message + "\"}"); return 1; }
        try { db = Doc(b, "new"); }
        catch (Exception ex) { Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"parse new: " + ex.Message + "\"}"); return 1; }
        var report = Compare(da, db);
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(report));
        return parsed.RootElement.GetProperty("versionOk").GetBoolean() ? 0 : 2;
    }

    // --- core ---

    private static JsonDocument Doc(string json, string which)
    {
        try { return JsonDocument.Parse(json); }
        catch (Exception ex) { throw new InvalidDataException($"Schema {which} is not valid JSON: {ex.Message}"); }
    }

    private static Dictionary<string, object?> Compare(JsonDocument oldDoc, JsonDocument newDoc)
    {
        var additions = new List<string>();
        var breaking = new List<string>();

        var oldEnums = Enums(oldDoc.RootElement);
        var newEnums = Enums(newDoc.RootElement);
        foreach (var path in oldEnums.Keys.Union(newEnums.Keys).OrderBy(p => p, StringComparer.Ordinal))
        {
            oldEnums.TryGetValue(path, out var o);
            newEnums.TryGetValue(path, out var n);
            o ??= new List<string>();
            n ??= new List<string>();
            foreach (var v in n.Except(o).OrderBy(v => v, StringComparer.Ordinal))
                additions.Add($"enum {path}: +{v}");
            foreach (var v in o.Except(n).OrderBy(v => v, StringComparer.Ordinal))
                breaking.Add($"enum {path}: -{v}");
        }

        var oldDefs = Defs(oldDoc.RootElement);
        var newDefs = Defs(newDoc.RootElement);
        foreach (var d in newDefs.Except(oldDefs).OrderBy(d => d, StringComparer.Ordinal))
            additions.Add($"$def: +{d}");
        foreach (var d in oldDefs.Except(newDefs).OrderBy(d => d, StringComparer.Ordinal))
            breaking.Add($"$def: -{d}");

        var oldReq = Required(oldDoc.RootElement);
        var newReq = Required(newDoc.RootElement);
        foreach (var path in oldReq.Keys.Union(newReq.Keys).OrderBy(p => p, StringComparer.Ordinal))
        {
            oldReq.TryGetValue(path, out var o);
            newReq.TryGetValue(path, out var n);
            o ??= new HashSet<string>();
            n ??= new HashSet<string>();
            foreach (var v in n.Except(o).OrderBy(v => v, StringComparer.Ordinal))
            {
                // New-alternative exemption: a `required` constraint inside a subschema
                // that does not exist in the old file (appended oneOf branch, brand-new
                // $def) can never reject an old-valid document — old documents cannot
                // reach it. Only constraints added at paths old documents CAN reach
                // (existing objects gaining a mandatory property) are breaking.
                // Limitation: oneOf branches are matched positionally, so this is
                // exact only when new alternatives are appended at the end (our rule).
                if (PathExists(oldDoc.RootElement, path))
                    breaking.Add($"required {path}: +{v}");
                else
                    additions.Add($"required(new) {path}: +{v}");
            }
            foreach (var v in o.Except(n).OrderBy(v => v, StringComparer.Ordinal))
                additions.Add($"required {path}: -{v}");
        }

        foreach (var ch in Narrowings(oldDoc.RootElement, newDoc.RootElement))
            breaking.Add(ch);

        string requiredBump = breaking.Count > 0 ? "major" : additions.Count > 0 ? "minor" : "none";
        string? oldV = ExtractVersion(oldDoc.RootElement);
        string? newV = ExtractVersion(newDoc.RootElement);
        string actualBump = ActualBump(oldV, newV);
        bool versionOk = requiredBump switch
        {
            "none" => true,
            "minor" => actualBump == "minor" || actualBump == "major",
            "major" => actualBump == "major",
            _ => false,
        };

        return new Dictionary<string, object?>
        {
            ["oldVersion"] = oldV,
            ["newVersion"] = newV,
            ["requiredBump"] = requiredBump,
            ["actualBump"] = actualBump,
            ["additions"] = additions,
            ["breaking"] = breaking,
            ["compatible"] = breaking.Count == 0,
            ["versionOk"] = versionOk,
        };
    }

    /// <summary>Version from $id (.../card-dsl.vX.Y.json), else title (...vX.Y...), else null.</summary>
    internal static string? ExtractVersion(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("$id", out var id) && id.ValueKind == JsonValueKind.String)
            {
                var m = Regex.Match(id.GetString() ?? "", @"card-dsl\.v(\d+)\.(\d+)");
                if (m.Success) return $"{m.Groups[1].Value}.{m.Groups[2].Value}";
            }
            if (root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
            {
                var m = Regex.Match(t.GetString() ?? "", @"[Vv](\d+)\.(\d+)");
                if (m.Success) return $"{m.Groups[1].Value}.{m.Groups[2].Value}";
            }
        }
        return null;
    }

    private static string ActualBump(string? oldV, string? newV)
    {
        if (oldV == null || newV == null) return "unknown";
        var o = oldV.Split('.');
        var n = newV.Split('.');
        if (!int.TryParse(o[0], out int om) || !int.TryParse(n[0], out int nm)
            || !int.TryParse(o[1], out int oi) || !int.TryParse(n[1], out int ni))
            return "unknown";
        if (nm != om) return "major";
        if (ni != oi) return "minor";
        return "none";
    }

    // path → sorted enum values, for every {"enum":[...strings]} node in the schema.
    private static Dictionary<string, List<string>> Enums(JsonElement root)
    {
        var out_ = new Dictionary<string, List<string>>();
        void Walk(JsonElement el, string path)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("enum", out var e) && e.ValueKind == JsonValueKind.Array)
                {
                    var vals = e.EnumerateArray()
                        .Where(v => v.ValueKind == JsonValueKind.String)
                        .Select(v => v.GetString()!).Distinct()
                        .OrderBy(v => v, StringComparer.Ordinal).ToList();
                    out_[path + "/enum"] = vals;
                }
                foreach (var p in el.EnumerateObject())
                    Walk(p.Value, path + "/" + p.Name);
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (var v in el.EnumerateArray()) Walk(v, path + "/" + (i++));
            }
        }
        Walk(root, "#");
        return out_;
    }

    /// <summary>Does this #/-rooted comparison path exist in the document?
    /// Numeric segments are array indices; anything else is an object property.</summary>
    internal static bool PathExists(JsonElement root, string path)
    {
        var el = root;
        foreach (var seg in path.Split('/').Skip(1))
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (!el.TryGetProperty(seg, out el)) return false;
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                if (!int.TryParse(seg, out int i) || i < 0 || i >= el.GetArrayLength()) return false;
                el = el[i];
            }
            else return false;
        }
        return true;
    }

    private static HashSet<string> Defs(JsonElement root)    {
        var out_ = new HashSet<string>();
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("$defs", out var defs) && defs.ValueKind == JsonValueKind.Object)
            foreach (var p in defs.EnumerateObject()) out_.Add(p.Name);
        return out_;
    }

    // path → required-property set, for every object schema with "required".
    private static Dictionary<string, HashSet<string>> Required(JsonElement root)
    {
        var out_ = new Dictionary<string, HashSet<string>>();
        void Walk(JsonElement el, string path)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("required", out var r) && r.ValueKind == JsonValueKind.Array)
                    out_[path] = new HashSet<string>(r.EnumerateArray()
                        .Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!));
                foreach (var p in el.EnumerateObject())
                    Walk(p.Value, path + "/" + p.Name);
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (var v in el.EnumerateArray()) Walk(v, path + "/" + (i++));
            }
        }
        Walk(root, "#");
        return out_;
    }

    // Conservative meaning-change detection: same-path scalar keywords that changed.
    private static List<string> Narrowings(JsonElement oldRoot, JsonElement newRoot)
    {
        var out_ = new List<string>();
        void Walk(JsonElement o, JsonElement n, string path)
        {
            if (o.ValueKind != JsonValueKind.Object || n.ValueKind != JsonValueKind.Object) return;
            foreach (var key in new[] { "type", "pattern", "const", "format", "minimum", "maximum", "minItems", "maxItems" })
            {
                // Exemption: the file's own version-marker pattern (#/properties/schemaVersion)
                // names the bump itself rather than narrowing user content — every MINOR
                // bump rewrites it by definition, so it never counts as a breaking
                // meaning change. Any other pattern change stays breaking.
                if (key == "pattern" && path == "#/properties/schemaVersion") continue;
                bool ho = o.TryGetProperty(key, out var ov);
                bool hn = n.TryGetProperty(key, out var nv);
                if (ho && hn && ov.GetRawText() != nv.GetRawText())
                    out_.Add($"{path}/{key}: {ov.GetRawText()} -> {nv.GetRawText()}");
                else if (ho && !hn && key is "pattern" or "const" or "format" or "minimum" or "maximum")
                    out_.Add($"{path}/{key}: removed ({ov.GetRawText()})");
            }
            if (o.TryGetProperty("properties", out var op) && n.TryGetProperty("properties", out var np)
                && op.ValueKind == JsonValueKind.Object && np.ValueKind == JsonValueKind.Object)
                foreach (var p in op.EnumerateObject())
                    if (np.TryGetProperty(p.Name, out var nv)) Walk(p.Value, nv, path + "/properties/" + p.Name);
            foreach (var key in new[] { "$defs", "items", "additionalProperties" })
            {
                if (o.TryGetProperty(key, out var ov2) && n.TryGetProperty(key, out var nv2)
                    && ov2.ValueKind == JsonValueKind.Object && nv2.ValueKind == JsonValueKind.Object)
                    foreach (var p in ov2.EnumerateObject())
                        if (nv2.TryGetProperty(p.Name, out var nv3)) Walk(p.Value, nv3, path + "/" + key + "/" + p.Name);
            }
        }
        Walk(oldRoot, newRoot, "#");
        return out_.OrderBy(s => s, StringComparer.Ordinal).ToList();
    }
}
