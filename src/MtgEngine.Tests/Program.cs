using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;

// Test entry point + headless commands:
//   (no args)            run all tests (default `dotnet run` behavior)
//   only <substring>      run only tests whose Type.Method name contains the substring
//   capabilities          print the engine capabilities manifest (JSON)
//   check-card <file>     smoke-check card(s) in a DSL file (exit 0 pass / 2 unsupported / 1 fail)
//   describe <file>       render DSL card(s) as deterministic plain English (exit 0 ok / 1 file failure)
//   schema-diff <old> <new>  compare two card-DSL schemas (exit 0 versioned / 2 version-rule violation / 1 IO failure)
// env MTG_EMIT_ACCEPTED_V06=<file> (no args): also write every v0.6+ card the loader accepted, one doc per line (CI conformance)
namespace MtgEngine.Tests;

public static class Program
{
    private const string GamesTest = nameof(FuzzTests.Test_Fuzz_1000SeededRandomGames_CompleteWithoutIllegalState);

    public static int Main(string[] args)
    {
        // 0.3.57: CI splits the no-argument run into jobs. "ci-surface" is class PlayerSurfaceTests; "ci-suite" is every other test but
        // the 1000 games (FuzzShards.cs). CI's `test` job compares the names they printed with "list-tests": each exactly once.
        string? job = args.Length == 1 && args[0] is "ci-suite" or "ci-surface" ? args[0] : null;
        if (args.Length == 0 || job != null)
        {
            Console.WriteLine("MTG Core Engine — Phase 2 tests");
            Console.WriteLine("================================");
            DslLoader.LegacyCrossCheck = true; // A2: every pre-0.6 card loaded by the suite and the fuzz is parsed both ways
            string? emit = Environment.GetEnvironmentVariable("MTG_EMIT_ACCEPTED_V06"); // 0.3.3 F1b: CI's schema-conformance input
            var accepted = new SortedSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(emit))
                DslLoader.TestLoadHook = (ver, raws, defs) =>
                {
                    var p = ver.Trim().Split('.');
                    if (p.Length < 2 || p[0] != "0" || !int.TryParse(p[1], out int minor) || minor < 6) return;
                    for (int i = 0; i < raws.Count; i++)
                        if (defs[i].Supported)
                        {
                            var card = System.Text.Json.Nodes.JsonNode.Parse(raws[i])!.AsObject();
                            card.Remove("schemaVersion"); // a single-card file (check-card) carries it on the card itself
                            lock (accepted) accepted.Add("{\"schemaVersion\":" + System.Text.Json.JsonSerializer.Serialize(ver) + ",\"cards\":[" + card.ToJsonString() + "]}");
                        }
                };
            int failures = job switch
            {
                "ci-surface" => TestRunner.RunWhere(m => m.DeclaringType == typeof(PlayerSurfaceTests)),
                "ci-suite" => TestRunner.RunWhere(m => m.DeclaringType != typeof(PlayerSurfaceTests) && m.Name != GamesTest),
                _ => TestRunner.RunAll(),
            };
            if (!string.IsNullOrEmpty(emit))
            {
                DslLoader.TestLoadHook = null;
                System.IO.File.WriteAllLines(emit, accepted);
                Console.WriteLine($"EMIT accepted v0.6+ card files: {accepted.Count} -> {emit}");
            }
            Console.WriteLine($"LOWERING-CROSSCHECK pre-0.6 card loads parsed both ways and equal: {DslLoader.CrossCheckedSupported} supported, {DslLoader.CrossCheckedUnsupported} unsupported; {DslLoader.CrossCheckedDropRejected} rejected by name for a dropped field (T1)");
            if (failures > 0)
            {
                Console.WriteLine($"RESULT: {failures} FAILURE(S)");
                return 1;
            }
            Console.WriteLine(TestRunner.LastSkipped == 0 ? "RESULT: ALL PASS" : $"RESULT: ALL PASS, {TestRunner.LastSkipped} SKIPPED");
            return 0;
        }
        if (args[0] == "list-tests") { foreach (var n in TestRunner.Names()) Console.WriteLine(n); return 0; }
        if (args[0] == "only" && args.Length >= 2) { DslLoader.LegacyCrossCheck = true; return TestRunner.RunMatching(args[1]) > 0 ? 1 : 0; }
        if (args[0] == "capabilities")
        {
            Console.WriteLine(DslCapabilities.ToJson());
            return 0;
        }
        if (args[0] == "check-card" && args.Length >= 2) { TestHelpers.EmbeddedOnly = true; return CheckCard.RunFile(args[1]); } // D0: reads only its argument
        if (args[0] == "describe" && args.Length >= 2) return Describe.RunFile(args[1]);
        if (args[0] == "schema-diff" && args.Length >= 3) return SchemaDiff.RunFiles(args[1], args[2]);
        if (args[0] == "fuzz-shard") return FuzzTests.Shard(ulong.Parse(args[1]), ulong.Parse(args[2])); // 0.3.56: seeds [from, to) of the 1000 games, so a local run can be split; env ONLY46=1: only those with shape cards
        if (args[0] == "loop-games") return LoopTests.RunGames(ulong.Parse(args[1]), ulong.Parse(args[2])); // seeds [from, to)
        if (args[0] == "loop-bench" && args.Length >= 3) return LoopTests.Bench(int.Parse(args[1]), int.Parse(args[2])); // seconds for a loop of so many rounds with so many Treasures in play
        if (args[0] == "token-bench") return TokenBench.Run(args[1..]); // seconds for a round of turns with many copies of one token
        if (args[0] == "fuzz-games" && args.Length >= 4) return FuzzTests.RunGames(ulong.Parse(args[1]), ulong.Parse(args[2]), args[3]); // seeds [from, to) of the 1000, reach written to a file
        if (args[0] == "fuzz-floors" && args.Length >= 2) return FuzzTests.RunFloors(args[1]); // merges those files and applies the floors
        FuzzTests.TestTokens = args.FirstOrDefault(a => a.StartsWith("tokens=", StringComparison.Ordinal)) is { } crowd ? int.Parse(crowd[7..]) : 0; // D122: with fuzz-digest
        if (args[0] == "token-groups") return TokenGroupTests.RunGames(ulong.Parse(args[1]), ulong.Parse(args[2])); // seeds [from, to)
        if (args.FirstOrDefault(a => a.StartsWith("groups=", StringComparison.Ordinal)) is { } g) TokenGroups.TestFewest = g == "groups=off" ? int.MaxValue : int.Parse(g[7..]); // from how many tokens on
        if (args[0] == "fuzz-digest") // 0.3.32: per-seed log digests; `fuzz-digest [path] [hide-new-offers] [exclude-multitype] [exclude-batch1] [exclude-batch2] [exclude-batch3] [restore-0.3.39] [restore-0.3.40] [exclude-batch4] [restore-0.3.41]`
            return FuzzTests.RunDigest(args.Length >= 2 && args[1] != "-" ? args[1] : null, args.Skip(2).Contains("hide-new-offers"), args.Skip(2).Contains("exclude-multitype"), args.Skip(2).Contains("exclude-batch1"), args.Skip(2).Contains("exclude-batch2"), args.Skip(2).Contains("exclude-batch3"), args.Skip(2).Contains("restore-0.3.39"), args.Skip(2).Contains("restore-0.3.40"), args.Skip(2).Contains("exclude-batch4"), args.Skip(2).Contains("restore-0.3.41"), excludeShapes: args.Skip(2).Contains("exclude-shapes"),
                from: args.FirstOrDefault(a => a.StartsWith("from=", StringComparison.Ordinal)) is { } f ? ulong.Parse(f[5..]) : 0, to: args.FirstOrDefault(a => a.StartsWith("to=", StringComparison.Ordinal)) is { } t ? ulong.Parse(t[3..]) : 1000); // seeds [from, to), so a local run can be split
        if (args[0] == "stack-preview-games" && args.Length >= 3) return StackPreviewTests.RunGames(int.Parse(args[1]), int.Parse(args[2])); // D131: each complete preview against the game as it goes on
        if (args[0] == "play-ahead-cost") return PlayAheadCost.Run(args[1..]); // D130: what a try of 50 answers costs, on one thread and on four (a Release build without the debug checks); prints only
        if (args[0] == "preview-cost") return PreviewTests.RunCost(int.Parse(args[1]), int.Parse(args[2]), args.Length >= 4 ? int.Parse(args[3]) : 128); // 0.3.41: prints only
        if (args[0] == "menace-diff") return args.Length >= 4 ? FuzzTests.RunMenaceDiff(null, ulong.Parse(args[1]), ulong.Parse(args[2]), args.Length >= 4 && args[3] == "verbose")
            : FuzzTests.RunMenaceDiff(args.Length >= 2 ? args[1] : null); // 0.3.41: O-48 changed-game proof
        if (args[0] == "card-text-golden") return CardTextCoverageTests.RunGolden(args.Length >= 2 ? args[1] : null); // 0.3.39: golden/deck-card-text.txt
        if (args[0] == "verdicts-random") return RandomOracleCrossCheck.RunVerdicts();
        if (args[0] == "examples-v06" && args.Length >= 2) return ExamplesV06.Run(args[1]);
        Console.Error.WriteLine("usage: [capabilities | check-card <file> | describe <file> | schema-diff <old> <new>]");
        return 3;
    }
}
