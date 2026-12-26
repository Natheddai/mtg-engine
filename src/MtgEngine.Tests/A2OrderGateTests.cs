// Slice A2 gate (ruling 7cf8241 s3), reshaped in D1 Part B (ruling 368d9d7 Q1/gate): the trace folds the 8 golden logs, every
// engine the LayerTests/CopyTests scenarios hand to ValidateState, and the six recorded dependency logs, event by event; at every
// prefix with live continuous effects it hashes, per battlefield object, the entries the derivation applied in layers 2 and 4
// (`AppliedLayerEntries`, in application order) and the `LayerEntriesFor` lists of layers 5/6/7 with the inputs their real
// callers use. Re-recorded once on the D1 Part B commit; `tools/golden/a2-gate-partB-diff.tsv` lists every line that moved
// (old = the derivation before Part B). Not vacuous: the trace must contain layer-2/4 applied lists with two or more entries
// applied out of timestamp order. `A2_TRACE_DUMP=<file>` writes the lines (for that diff).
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
    // Re-recorded on the D1 Part B commit (ruling 368d9d7).
    private const long ExpectedLists = 54293;
    private const long ExpectedMulti24 = 6833;
    private const long ExpectedReordered = 24;
    private const string ExpectedHash = "98327E09BA61396AC634F5E2E2E9A610FE2972D1D86830FB432BE7129EB0EA3E";

    private static readonly MethodInfo LayerEntriesFor = typeof(EffectHooks).GetMethod("LayerEntriesFor", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo PrintedTypes = typeof(EffectHooks).GetMethod("PrintedTypes", BindingFlags.NonPublic | BindingFlags.Static)!;

    public sealed class Trace
    {
        public long Lists, Multi24, Reordered, States;
        public string Where = "(start)"; // O-23: the input being folded or run (with its seed)
        public readonly IncrementalHash H = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public StreamWriter? Dump;
        public void Add(string line) { H.AppendData(Encoding.UTF8.GetBytes(line + "\n")); Dump?.WriteLine(line); }
    }

    private static void TraceState(GameState s, CardDatabase cards, Trace t, string tag, Func<int, int> ts)
    {
        if (s.ContinuousEffects.IsEmpty) return;
        t.States++;
        foreach (int id in s.Battlefield)
        {
            if (!s.Objects.TryGetValue(id, out var obj)) continue;
            int ctl = EffectHooks.DerivedController(obj, s, cards);
            var derived = EffectHooks.DerivedTypes(obj, s, cards).types;
            foreach (int layer in new[] { 2, 4, 5, 6, 7 })
            {
                // Layers 2/4: what the 613.8 pass applied (D1 Part B). Layers 5-7: LayerEntriesFor with the callers' inputs.
                var l = layer is 2 or 4 ? EffectHooks.AppliedLayerEntries(obj, layer, s, cards).ToList()
                    : ((IReadOnlyList<ContinuousEffectEntry>)LayerEntriesFor.Invoke(null, new object[] { obj, layer, ctl, new List<string>(derived), s, cards })!).ToList();
                if (l.Count == 0) continue;
                t.Lists++;
                if (l.Count >= 2 && layer is 2 or 4)
                {
                    t.Multi24++;
                    // Applied ahead of an earlier timestamp: dependency (613.8) decided this list.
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
        // D1 Part C (ruling 368d9d7 Q4): StateBasedActionsEvent, the 704.3 marker, is skipped and discounted the same way. Its
        // applier is a no-op, so its prefix repeats the previous state; the gate inputs and digest stay the ones Part B recorded.
        var began = log.Where(e => e is PlayerTurnBeganEvent or StateBasedActionsEvent).Select(e => e.Seq).ToArray();
        int Ts(int seq) { int n = 0; foreach (var b in began) if (b < seq) n++; return seq - n; }
        for (int i = 1, j = 1; i < log.Count; i++)
        {
            s = EventApplier.Apply(s, log[i]);
            if (log[i] is PlayerTurnBeganEvent or StateBasedActionsEvent) continue;
            TraceState(s, cards, t, tag + "@" + j++, Ts);
        }
    }

    public static Trace Run()
    {
        var t = new Trace();
        try { RunInto(t); }
        catch (Exception ex) when (ex is not SkipException) { t.Dump?.Dispose(); throw Diagnose(ex, t); }
        return t;
    }

    private static void RunInto(Trace t)
    {
        var dumpPath = Environment.GetEnvironmentVariable("A2_TRACE_DUMP");
        if (!string.IsNullOrEmpty(dumpPath)) t.Dump = new StreamWriter(dumpPath);
        var db = FuzzTests.ExamplePool()?.db ?? TestHelpers.Cards();
        string dir = Path.GetDirectoryName(V06GridTests.RepoFile("src/MtgEngine.Tests/golden/manaaware-2.json.gz"))!;
        foreach (var f in Directory.GetFiles(dir, "*.json.gz").OrderBy(f => f, StringComparer.Ordinal))
        {
            string text;
            using (var gz = new GZipStream(File.OpenRead(f), CompressionMode.Decompress))
            using (var rd = new StreamReader(gz)) text = rd.ReadToEnd();
            using var doc = JsonDocument.Parse(text);
            t.Where = "golden " + Path.GetFileName(f);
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
                    t.Where = "scenario test " + current;
                    try { m.Invoke(null, null); }
                    catch (TargetInvocationException ex) when (ex.InnerException is SkipException) { }
                }
        }
        finally { FuzzTests.ValidateStateObserver = null; }
        foreach (var e in order) { t.Where = "scenario log " + seen[e] + " (seed " + e.State.Seed + ")"; Fold(e.Log.ToList(), e.Cards, t, seen[e]); }
        // 0.3.1: the six dependency scenarios are folded from logs the base engine (c365f17, A2 as approved) wrote, not from a live
        // replay: slice B1's 302.6 fix changes which creatures may attack under a control-changing static, so a live run plays a
        // different game. The live scenarios still run (ValidateState + replay equality); the gate reads the recorded inputs.
        t.Where = "dependency scenarios (seeds 7100-7105)";
        foreach (var (tag, e) in DependencyScenarios()) { t.Where = $"dependency scenario {tag} (seed {7100 + int.Parse(tag[3..])})"; Fold(RecordedDependencyLog(tag), e.Cards, t, tag); }
        t.Where = "(done)";
        t.Dump?.Dispose();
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
        // O-23 (ruling 684f7ce item 5): a failure names where the trace stood, so the next occurrence can be diagnosed.
        string at = $" [A2 state: last input {t.Where}, {t.States} states, {t.Lists} lists, {t.Multi24} multi, {t.Reordered} reordered, sha256 {hash}]";
        Assert.True(t.Multi24 > 0 && t.Reordered > 0, "the trace must contain layer-2/4 applied lists that dependency ordering decides (else the gate is vacuous)" + at);
        Assert.Equal(ExpectedReordered, t.Reordered, "lists ordered by dependency" + at);
        Assert.Equal(ExpectedLists, t.Lists, "non-empty lists" + at);
        Assert.Equal(ExpectedMulti24, t.Multi24, "layer-2/4 lists with >=2 entries" + at);
        Assert.Equal(ExpectedHash, hash, "layer order digest (re-recorded on the D1 Part B commit)" + at);
    }

    /// <summary>O-23 (ruling 684f7ce): rethrow an exception from inside the trace with its input (golden file, scenario test or
    /// dependency scenario and its seed), the trace counters so far, and the innermost exception's type, message and stack (a
    /// TargetInvocationException alone said only "Exception has been thrown by the target of an invocation").</summary>
    private static Exception Diagnose(Exception ex, Trace t)
    {
        var inner = ex;
        while (inner is TargetInvocationException { InnerException: { } ie }) inner = ie;
        return new Exception($"A2 gate failed at input {t.Where} (states {t.States}, lists {t.Lists}, multi {t.Multi24}, reordered {t.Reordered}): "
            + $"{inner.GetType().Name}: {inner.Message}\n{inner.StackTrace}", ex);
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
