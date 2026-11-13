using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>External format/legality data loader (I14). Ban lists, legality,
/// brackets, and game-changer lists live in data files
/// (`src/data/formats.json`), never in code: the audit at adoption found no
/// format data in the engine, and this loader is the only sanctioned home for
/// any future additions. The embedded copy mirrors the data file for the
/// no-filesystem harness; `LoadFromJson` accepts either source.</summary>
public sealed record FormatEntry(
    string Name,
    List<string> Banned,
    List<string> Restricted,
    List<string> GameChangers,
    string? Bracket);

public sealed record FormatData(List<FormatEntry> Formats)
{
    /// <summary>True when <paramref name="defId"/> is legal in every listed format.</summary>
    public bool IsLegalEverywhere(string defId)
        => Formats.All(f => !f.Banned.Contains(defId, StringComparer.OrdinalIgnoreCase));
}

public static class Formats
{
    /// <summary>Embedded mirror of src/data/formats.json (kept in sync; the
    /// invariant test compares them whenever the filesystem is available).</summary>
    public const string EmbeddedJson = """
{
  "$schema": "formats-v1",
  "note": "Canonical home for format/legality data (I14). The engine assumes nothing about formats: every ban list here is empty at adoption, so all test cards are legal everywhere. Ban or restrict a card by adding its definition id to a list; mirrors the embedded copy in src/MtgEngine/Formats.cs (kept in sync; the embedded copy serves the no-filesystem harness).",
  "formats": [
    {
      "name": "test-standard",
      "banned": [],
      "restricted": [],
      "gameChangers": [],
      "bracket": null
    }
  ]
}
""";

    public static FormatData LoadDefault() => LoadFromJson(EmbeddedJson);

    /// <summary>Load from a file, falling back to the embedded copy when the
    /// filesystem is unavailable (browser harness).</summary>
    public static FormatData LoadFromFile(string path)
    {
        try { return LoadFromJson(File.ReadAllText(path)); }
        catch { return LoadDefault(); }
    }

    public static FormatData LoadFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var list = new List<FormatEntry>();
        if (root.TryGetProperty("formats", out var fm) && fm.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in fm.EnumerateArray())
            {
                static List<string> Strs(JsonElement el, string prop)
                    => el.TryGetProperty(prop, out var a) && a.ValueKind == JsonValueKind.Array
                        ? a.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String)
                            .Select(v => v.GetString()!).ToList()
                        : new List<string>();
                list.Add(new FormatEntry(
                    f.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    Strs(f, "banned"),
                    Strs(f, "restricted"),
                    Strs(f, "gameChangers"),
                    f.TryGetProperty("bracket", out var b) && b.ValueKind == JsonValueKind.String
                        ? b.GetString() : null));
            }
        }
        return new FormatData(list);
    }
}
