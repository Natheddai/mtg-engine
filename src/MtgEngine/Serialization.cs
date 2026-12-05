using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
// Snapshots + log serialization (JSON). Replay: fold log from seed.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

public static class GameSerialization
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        IncludeFields = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string SnapshotToJson(GameState state)
        => JsonSerializer.Serialize(state, Opts);

    public static GameState SnapshotFromJson(string json)
        => JsonSerializer.Deserialize<GameState>(json, Opts)
            ?? throw new InvalidDataException("Bad snapshot JSON.");

    /// <summary>0.3.32 (ruling f6653ff item 7): the log as indented JSON with "\n" line endings on every platform (System.Text.Json
    /// writes the OS newline, "\r\n" on Windows). On Linux the bytes are unchanged.</summary>
    public static string LogToJson(IReadOnlyList<GameEvent> log)
    {
        var json = JsonSerializer.Serialize(log, Opts);
        if (TestOsNewline != null) json = json.Replace("\n", TestOsNewline); // TEST-ONLY: what another OS's serializer writes
        return TestKeepOsNewline ? json : json.Replace("\r\n", "\n"); // string values escape CR, so every raw CR is a line ending
    }
    /// <summary>TEST-ONLY (item 7): simulate the serializer's newline on another OS ("\r\n" = Windows); null in production.</summary>
    internal static string? TestOsNewline { get; set; }
    /// <summary>TEST-ONLY (item 7's ablation): keep the OS newline. Never set by engine code.</summary>
    internal static bool TestKeepOsNewline { get; set; }

    public static List<GameEvent> LogFromJson(string json)
        => JsonSerializer.Deserialize<List<GameEvent>>(json, Opts)
            ?? throw new InvalidDataException("Bad log JSON.");

    /// <summary>Deep equality via canonical JSON (records + Immutable* value-compare).</summary>
    public static bool StatesEqual(GameState a, GameState b)
    {
        if (ReferenceEquals(a, b)) return true;
        // Compare canonical (non-indented) JSON to avoid formatting diffs.
        var o = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };
        return JsonSerializer.Serialize(a, o) == JsonSerializer.Serialize(b, o);
    }

    public static string StateHash(GameState s)
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };
        string j = JsonSerializer.Serialize(s, o);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(j));
        return Convert.ToHexString(h)[..16];
    }
}
