// Slice A2 gate (ruling 7cf8241 s3): `LayerEntriesFor` order is identical before and after `Selectors` replaced `TeamMatches`
// and the `LayerOpKey` builder. The trace folds the 8 golden logs and every engine the LayerTests/CopyTests scenarios hand to
// ValidateState, event by event; at every prefix with live continuous effects it calls `LayerEntriesFor` for each battlefield
// object and layer 2/4/5/6/7 with the inputs its real callers use, and hashes the ordered (source#timestamp) lists. The expected
// digest was recorded with this same file at base 7cf8241 (before any A2 layer change). Not vacuous: the test requires
// layer-2/4 lists with two or more entries (the only lists `DependencyOrder` reorders).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MtgEngine.Tests;

public static class A2OrderGateTests
{
    // Recorded at 7cf8241 (see tools/golden/README.md, "order trace").
    private const long ExpectedLists = 54293;
    private const long ExpectedMulti24 = 3869;
    private const long ExpectedReordered = 238;
    private const string ExpectedHash = "B079F5E191A169E5968E285DBDB27C01998A32C2A5F65EFA4CD65A4F70CCDE8A";

    private static readonly MethodInfo LayerEntriesFor = typeof(EffectHooks).GetMethod("LayerEntriesFor", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo PrintedTypes = typeof(EffectHooks).GetMethod("PrintedTypes", BindingFlags.NonPublic | BindingFlags.Static)!;

    public sealed class Trace
    {
        public long Lists, Multi24, Reordered, States;
        public readonly IncrementalHash H = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public void Add(string line) { H.AppendData(Encoding.UTF8.GetBytes(line + "\n")); }
    }

    private static void TraceState(GameState s, CardDatabase cards, Trace t, string tag, Func<int, int> ts)
    {
        if (s.ContinuousEffects.IsEmpty) return;
        t.States++;
        foreach (int id in s.Battlefield)
        {
            if (!s.Objects.TryGetValue(id, out var obj)) continue;
            var printed = (List<string>)PrintedTypes.Invoke(null, new object[] { obj, s, cards })!;
            int ctl = EffectHooks.DerivedController(obj, s, cards);
            var derived = EffectHooks.DerivedTypes(obj, s, cards).types;
            foreach (int layer in new[] { 2, 4, 5, 6, 7 })
            {
                var (c, ty) = layer switch { 2 => (obj.ControllerIndex, printed), 4 => (ctl, printed), _ => (ctl, derived) };
                var l = (List<ContinuousEffectEntry>)LayerEntriesFor.Invoke(null, new object[] { obj, layer, c, new List<string>(ty), s, cards })!;
                if (l.Count == 0) continue;
                t.Lists++;
                if (l.Count >= 2 && layer is 2 or 4)
                {
                    t.Multi24++;
                    // DependencyOrder put an entry ahead of an earlier timestamp: the dependency edges decided this list.
                    if (!l.Select(e => e.Timestamp).SequenceEqual(l.Select(e => e.Timestamp).OrderBy(x => x))) t.Reordered++;
                }
                t.Add($"{tag}|{id}|{layer}|" + string.Join(",", l.Select(e => $"{e.SourceObjectId}#{ts(e.Timestamp)}")));
            }
        }
    }

    private static void Fold(IReadOnlyList<GameEvent> log, CardDatabase cards, Trace t, string tag)
    {
        var s = GameEngine.RebuildFromLog(new[] { log[0] });
        // 0.3.1: PlayerTurnBeganEvent (one per turn, new in slice B1) folds only TurnMarks, which LayerEntriesFor never reads; it
        // is skipped and not counted, so the prefixes and their indices are the ones recorded at 7cf8241.
        // Timestamps are Seqs, and each PlayerTurnBeganEvent consumes one: the trace prints a timestamp minus the number of those
        // events before it, i.e. the Seq the pre-B engine gave the same entry (the order itself is not touched).
        var began = log.Where(e => e is PlayerTurnBeganEvent).Select(e => e.Seq).ToArray();
        int Ts(int seq) { int n = 0; foreach (var b in began) if (b < seq) n++; return seq - n; }
        for (int i = 1, j = 1; i < log.Count; i++)
        {
            s = EventApplier.Apply(s, log[i]);
            if (log[i] is PlayerTurnBeganEvent) continue;
            TraceState(s, cards, t, tag + "@" + j++, Ts);
        }
    }

    public static Trace Run()
    {
        var t = new Trace();
        var db = FuzzTests.ExamplePool()?.db ?? TestHelpers.Cards();
        string dir = Path.GetDirectoryName(V06GridTests.RepoFile("src/MtgEngine.Tests/golden/manaaware-2.json.gz"))!;
        foreach (var f in Directory.GetFiles(dir, "*.json.gz").OrderBy(f => f, StringComparer.Ordinal))
        {
            string text;
            using (var gz = new GZipStream(File.OpenRead(f), CompressionMode.Decompress))
            using (var rd = new StreamReader(gz)) text = rd.ReadToEnd();
            using var doc = JsonDocument.Parse(text);
            Fold(GameSerialization.LogFromJson(doc.RootElement.GetProperty("log").GetRawText()), db, t, Path.GetFileName(f));
        }
        // Scenario engines: every LayerTests / CopyTests test, observed through ValidateState (last log seen per engine).
        var seen = new Dictionary<GameEngine, string>(ReferenceEqualityComparer.Instance);
        var order = new List<GameEngine>();
        string current = "";
        FuzzTests.ValidateStateObserver = e => { if (!seen.ContainsKey(e)) order.Add(e); seen[e] = current; };
        try
        {
            foreach (var type in new[] { typeof(LayerTests), typeof(CopyTests) })
                foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                             .Where(m => m.GetCustomAttribute<MtgTestAttribute>() != null).OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    current = type.Name + "." + m.Name;
                    try { m.Invoke(null, null); }
                    catch (TargetInvocationException ex) when (ex.InnerException is SkipException) { }
                }
        }
        finally { FuzzTests.ValidateStateObserver = null; }
        foreach (var e in order) Fold(e.Log.ToList(), e.Cards, t, seen[e]);
        // 0.3.1: the six dependency scenarios are folded from logs the base engine (c365f17, A2 as approved) wrote, not from a live
        // replay: slice B1's 302.6 fix changes which creatures may attack under a control-changing static, so a live run plays a
        // different game. The live scenarios still run (ValidateState + replay equality); the gate reads the recorded inputs.
        foreach (var (tag, e) in DependencyScenarios()) Fold(RecordedDependencyLog(tag), e.Cards, t, tag);
        return t;
    }

    private static List<GameEvent> RecordedDependencyLog(string tag)
    {
        string f = V06GridTests.RepoFile($"src/MtgEngine.Tests/golden/a2-dep/a2-{tag}.json.gz");
        using var gz = new GZipStream(File.OpenRead(f), CompressionMode.Decompress);
        using var rd = new StreamReader(gz);
        using var doc = JsonDocument.Parse(rd.ReadToEnd());
        return GameSerialization.LogFromJson(doc.RootElement.GetProperty("log").GetRawText());
    }

    [MtgTest]
    public static void Test_A2_LayerEntriesFor_OrderUnchanged()
    {
        var t = Run();
        string hash = Convert.ToHexString(t.H.GetHashAndReset());
        Console.WriteLine($"  layer order trace: {t.States} states, {t.Lists} non-empty lists, {t.Multi24} layer-2/4 lists with >=2 entries ({t.Reordered} ordered by dependency, not timestamp), sha256 {hash}");
        if (Environment.GetEnvironmentVariable("A2_TRACE_RECORD") == "1") return; // recording run at the base SHA
        Assert.True(t.Multi24 > 0 && t.Reordered > 0, "the trace must contain layer-2/4 lists that dependency ordering decides (else the gate is vacuous)");
        Assert.Equal(ExpectedReordered, t.Reordered, "lists ordered by dependency");
        Assert.Equal(ExpectedLists, t.Lists, "non-empty LayerEntriesFor lists");
        Assert.Equal(ExpectedMulti24, t.Multi24, "layer-2/4 lists with >=2 entries");
        Assert.Equal(ExpectedHash, hash, "LayerEntriesFor order digest (recorded at 7cf8241)");
    }

    // Scenarios with several layer-2 and layer-4 entries on one object (the only lists DependencyOrder reorders), mixing the
    // three static words so `ReadsController`/`ReadsTypes` differ between entries (eachCreature reads no controller).
    private static string St(string node, string target, string extra)
        => "{\"kind\":\"static\",\"static\":\"" + node + "\",\"target\":\"" + target + "\",\"duration\":\"indefinite\"" + extra + "}";
    private static string Pup(string id, string ability)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],"
            + "\"subtypes\":[\"Test\"],\"power\":2,\"toughness\":2,\"abilities\":[" + ability + "]}";
    private static readonly string[] GateCards =
    {
        Pup("ga_rm", St("changeTypes", "eachCreature", ",\"removeTypes\":[\"Creature\"]")),
        Pup("ga_sub", St("changeTypes", "creaturesYouControl", ",\"addSubtypes\":[\"Forest\"]")),
        Pup("ga_osub", St("changeTypes", "otherCreaturesYouControl", ",\"addTypes\":[\"Creature\"]")),
        Pup("ga_cy", St("setController", "creaturesYouControl", ",\"player\":\"you\"")),
        Pup("ga_ce", St("setController", "eachCreature", ",\"player\":\"opponent\"")),
        Pup("ga_co", St("setController", "otherCreaturesYouControl", ",\"player\":\"opponent\"")),
    };

    private static IEnumerable<(string, GameEngine)> DependencyScenarios()
    {
        var over = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", GateCards) + "]}");
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        var plays = new[]
        {
            new[] { (0, "ga_sub"), (1, "ga_rm"), (0, "ga_osub") },
            new[] { (1, "ga_rm"), (0, "ga_osub"), (0, "ga_sub") },
            new[] { (0, "ga_cy"), (1, "ga_ce") },
            new[] { (1, "ga_ce"), (0, "ga_cy"), (1, "ga_co") },
            new[] { (0, "ga_co"), (1, "ga_cy"), (0, "ga_rm"), (1, "ga_sub") },
            new[] { (0, "ga_rm"), (1, "ga_sub"), (0, "ga_ce"), (1, "ga_osub") },
        };
        for (int k = 0; k < plays.Length; k++)
        {
            List<string> Deck() => TestHelpers.Deck(("forest", 24), ("grizzly", 4), ("ga_rm", 2), ("ga_sub", 2), ("ga_osub", 2), ("ga_cy", 2), ("ga_ce", 2), ("ga_co", 2));
            var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = new List<List<string>> { Deck(), Deck() }, Seed = (ulong)(7100 + k), Cards = db });
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.AdvanceRamping(eng, 7);
            TestHelpers.SetupCreature(eng, 0, "grizzly");
            TestHelpers.SetupCreature(eng, 1, "grizzly");
            foreach (var (p, id) in plays[k]) TestHelpers.SetupCreature(eng, p, id);
            FuzzTests.ValidateState(eng);
            Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
            yield return ("dep" + k, eng);
        }
    }
}
