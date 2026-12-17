// Gate 3 of slice A (ruling 1cad938): logs written by the pre-0.3.0 engine must replay to the same state under 0.3.0.
// The eight logs under golden/ were produced by engine 0.2.19 (commit 1cad938); see tools/golden/README.md.
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine.Tests;

public static class V06ReplayTests
{
    [MtgTest]
    public static void Test_Golden_Pre030Logs_ReplayToTheSameState()
    {
        string dir = Path.GetDirectoryName(V06GridTests.RepoFile("src/MtgEngine.Tests/golden/manaaware-2.json.gz"))!;
        var files = Directory.GetFiles(dir, "*.json.gz").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(8, files.Count, "eight golden logs");
        long events = 0;
        var changed = new System.Collections.Generic.List<string>();
        foreach (var f in files)
        {
            string text;
            using (var gz = new GZipStream(File.OpenRead(f), CompressionMode.Decompress))
            using (var rd = new StreamReader(gz)) text = rd.ReadToEnd();
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            Assert.Equal("0.2.19", root.GetProperty("engine").GetString(), "golden written by 0.2.19");
            var log = GameSerialization.LogFromJson(root.GetProperty("log").GetRawText());
            Assert.Equal(root.GetProperty("events").GetInt32(), log.Count, "event count " + Path.GetFileName(f));
            // seq strictly ascending by position (I16) in the old logs too
            for (int i = 1; i < log.Count; i++) Assert.True(log[i].Seq > log[i - 1].Seq, "Seq ascending " + Path.GetFileName(f));
            var rebuilt = GameEngine.RebuildFromLog(log);
            string want = root.GetProperty("stateHash").GetString()!;
            if (GameSerialization.StateHash(rebuilt) != want) changed.Add(Path.GetFileName(f));
            // 0.3.38 (D73): GameObject.AttackedTurn is state the 0.2.19 engine never tracked (set by the old logs' own
            // AttackersDeclaredEvent). Everything that engine tracked must still replay identically: zero the new field, then compare.
            Assert.Equal(want, GameSerialization.StateHash(WithoutPost0219Fields(rebuilt)), "replayed state hash " + Path.GetFileName(f));
            events += log.Count;
        }
        // Pinned: all eight logs end with a former attacker on the battlefield, so every full hash moves, and only by this field.
        Assert.Equal(8, changed.Count, "logs whose full hash moves only by AttackedTurn");
        Console.WriteLine($"  golden pre-0.3.0 logs: {files.Count} games, {events} events replay to the identical state hash (AttackedTurn zeroed; moves {changed.Count})");
    }

    // Fields added after 0.2.19 that the old logs' events now set, reset to their defaults. Add a field here only with a DECISIONS entry.
    // 0.3.42 (D78): Player.SpellsCastThisTurn and GameState.CombatPhasesThisTurn fold from the old logs' own cast and step facts.
    internal static GameState WithoutPost0219Fields(GameState s)
        => s with { Objects = s.Objects.ToImmutableDictionary(kv => kv.Key, kv => kv.Value with { AttackedTurn = 0 }),
            Players = s.Players.Select(p => p with { SpellsCastThisTurn = 0 }).ToImmutableArray(), CombatPhasesThisTurn = 0 };

    [MtgTest]
    public static void Test_CheckCard_ReportsCauseOnlyForRejectedV06Cards()
    {
        // The spell baseline is supported; swapping its effect for an unknown node must come back unsupported with a cause.
        var ok = V06Grid.Fillers.First(f => f.Kind == "spell").Json;
        string Wrap(string card) => "{\"schemaVersion\":\"0.6\",\"cards\":[" + card + "]}";
        using (var d = JsonDocument.Parse(CheckCard.RunJson(Wrap(ok))))
        {
            var r = d.RootElement.GetProperty("results")[0];
            Assert.False(r.TryGetProperty("cause", out _), "a supported card carries no cause (pass output unchanged)");
        }
        var bad = ok.Replace("\"node\":\"destroy\"", "\"node\":\"noSuchNode\"");
        Assert.True(bad != ok, "edit applied");
        using (var d = JsonDocument.Parse(CheckCard.RunJson(Wrap(bad))))
        {
            var r = d.RootElement.GetProperty("results")[0];
            Assert.Equal("unsupported", r.GetProperty("outcome").GetString());
            Assert.True(RejectionCauses.All.Contains(r.GetProperty("cause").GetString()!), "cause is a RejectionCauses value");
        }
    }
}
