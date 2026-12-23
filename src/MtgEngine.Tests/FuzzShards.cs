using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

// 0.3.57: the 1000 games of Test_Fuzz_1000SeededRandomGames split into seed ranges for CI. Each job writes its seeds and
// reach counts to a file; the floors are checked once, on the sum of all files, and only if together they hold every seed
// 0-999 exactly once. The no-argument run (the local gate) still plays all 1000 in one test.
public static partial class FuzzTests
{
    internal const ulong GameSeeds = 1000;

    internal static int RunGames(ulong from, ulong to, string path)
    {
        DslLoader.LegacyCrossCheck = true; // as in the suite
        if (ExamplePool() == null) { Console.WriteLine("BAD contract/examples not on disk"); return 1; }
        var reach = new Reach();
        var seeds = new JsonArray();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        FuzzTargetCancels = 0;
        for (ulong seed = from; seed < to; seed++)
        {
            try { RunOneManaAwareSeed(seed, reach); }
            catch (Exception ex) { Console.WriteLine($"FAIL seed {seed}: {ex.Message}"); Console.WriteLine(ex.ToString()); return 1; }
            seeds.Add(seed);
        }
        StaticGuard.AssertReset();
        var counts = new JsonObject();
        foreach (var f in typeof(Reach).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            counts[f.Name] = f.GetValue(reach) switch
            {
                int n => JsonValue.Create(n),
                List<ulong> l => new JsonArray(l.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                Dictionary<string, int> d => new JsonObject(d.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(kv.Value)))),
                _ => throw new Exception($"Reach.{f.Name}: a field type the games jobs cannot add up"),
            };
        System.IO.File.WriteAllText(path, new JsonObject { ["seeds"] = seeds, ["targetCancels"] = FuzzTargetCancels, ["secs"] = sw.Elapsed.TotalSeconds, ["reach"] = counts }.ToJsonString());
        Console.WriteLine($"GAMES {from}-{to} played={seeds.Count} secs={sw.Elapsed.TotalSeconds:F1}");
        return 0;
    }

    /// <summary>Reads every games-*.json under <paramref name="dir"/>, adds them up and applies CheckReachFloors.</summary>
    internal static int RunFloors(string dir)
    {
        var reach = new Reach();
        var seeds = new List<ulong>();
        int cancels = 0;
        double secs = 0;
        var files = System.IO.Directory.GetFiles(dir, "games-*.json", System.IO.SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList();
        foreach (var file in files)
        {
            var n = JsonNode.Parse(System.IO.File.ReadAllText(file))!;
            seeds.AddRange(n["seeds"]!.AsArray().Select(x => x!.GetValue<ulong>()));
            cancels += n["targetCancels"]!.GetValue<int>();
            secs += n["secs"]!.GetValue<double>();
            var counts = n["reach"]!.AsObject();
            foreach (var f in typeof(Reach).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                var v = counts[f.Name] ?? throw new Exception($"{file}: no count for {f.Name}");
                switch (f.GetValue(reach))
                {
                    case int have: f.SetValue(reach, have + v.GetValue<int>()); break;
                    case List<ulong> l: l.AddRange(v.AsArray().Select(x => x!.GetValue<ulong>())); break;
                    case Dictionary<string, int> d: foreach (var kv in v.AsObject()) d[kv.Key] = d.GetValueOrDefault(kv.Key) + kv.Value!.GetValue<int>(); break;
                    default: throw new Exception($"Reach.{f.Name}: a field type the games jobs cannot add up");
                }
            }
        }
        seeds.Sort();
        if (!seeds.SequenceEqual(Enumerable.Range(0, (int)GameSeeds).Select(i => (ulong)i)) || reach.Games != (int)GameSeeds)
        {
            Console.WriteLine($"FUZZ-FLOORS: FAIL the {files.Count} files must hold seeds 0-{GameSeeds - 1} once each; they hold {seeds.Count} seeds ({seeds.Distinct().Count()} distinct), games={reach.Games}");
            return 1;
        }
        reach.CappedSeeds.Sort();
        Console.WriteLine($"FUZZ-TARGET-CANCELS {cancels}");
        Console.WriteLine(reach + $" poolExamples={ExamplePool()!.Value.exampleIds.Length} skippedExamples={ExamplePool()!.Value.skipped}");
        // Time is each job's own play time, summed (a slower runner shows here too); an action is one answered decision.
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"FUZZ-TIME games={reach.Games} actions={reach.Actions} secs={secs:F0} msPerGame={1000 * secs / reach.Games:F0} msPerAction={1000 * secs / reach.Actions:F2}"));
        try { CheckReachFloors(reach); }
        catch (Exception ex) { Console.WriteLine("FUZZ-FLOORS: FAIL " + ex.Message); return 1; }
        Console.WriteLine($"FUZZ-FLOORS: ALL PASS ({files.Count} files, {seeds.Count} seeds)");
        return 0;
    }
}
