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
namespace MtgEngine.Tests;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("MTG Core Engine — Phase 2 tests");
            Console.WriteLine("================================");
            DslLoader.LegacyCrossCheck = true; // A2: every pre-0.6 card loaded by the suite and the fuzz is parsed both ways
            int failures = TestRunner.RunAll();
            Console.WriteLine($"LOWERING-CROSSCHECK pre-0.6 card loads parsed both ways and equal: {DslLoader.CrossCheckedSupported} supported, {DslLoader.CrossCheckedUnsupported} unsupported");
            if (failures > 0)
            {
                Console.WriteLine($"RESULT: {failures} FAILURE(S)");
                return 1;
            }
            Console.WriteLine(TestRunner.LastSkipped == 0 ? "RESULT: ALL PASS" : $"RESULT: ALL PASS, {TestRunner.LastSkipped} SKIPPED");
            return 0;
        }
        if (args[0] == "only" && args.Length >= 2) { DslLoader.LegacyCrossCheck = true; return TestRunner.RunMatching(args[1]) > 0 ? 1 : 0; }
        if (args[0] == "capabilities")
        {
            Console.WriteLine(DslCapabilities.ToJson());
            return 0;
        }
        if (args[0] == "check-card" && args.Length >= 2) return CheckCard.RunFile(args[1]);
        if (args[0] == "describe" && args.Length >= 2) return Describe.RunFile(args[1]);
        if (args[0] == "schema-diff" && args.Length >= 3) return SchemaDiff.RunFiles(args[1], args[2]);
        Console.Error.WriteLine("usage: [capabilities | check-card <file> | describe <file> | schema-diff <old> <new>]");
        return 3;
    }
}
