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

    public static string LogToJson(IReadOnlyList<GameEvent> log)
        => JsonSerializer.Serialize(log, Opts);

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
