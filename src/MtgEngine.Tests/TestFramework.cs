using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Minimal test framework: no external packages (offline `dotnet run` works).
// Tests are static methods marked with [MtgTest]. Runner reflects over them.
using System.Reflection;

namespace MtgEngine.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class MtgTestAttribute : Attribute { }

/// <summary>Thrown by a test that cannot run its check in this build/runtime
/// (e.g. IL unreadable). The runner reports it as SKIP with the reason: an
/// explicit outcome, never a silent pass.</summary>
public sealed class SkipException : Exception
{
    public SkipException(string reason) : base(reason) { }
}

public static class Assert
{
    public static void True(bool cond, string msg = "expected true")
    {
        if (!cond) throw new Exception("Assert.True failed: " + msg);
    }
    public static void False(bool cond, string msg = "expected false")
    {
        if (cond) throw new Exception("Assert.False failed: " + msg);
    }
    public static void Equal<T>(T expected, T actual, string msg = "")
    {
        if (!Equals(expected, actual))
            throw new Exception($"Assert.Equal failed: expected <{expected}> actual <{actual}> {msg}");
    }
    public static void NotEqual<T>(T a, T b, string msg = "")
    {
        if (Equals(a, b)) throw new Exception($"Assert.NotEqual failed: both <{a}> {msg}");
    }
    public static void NotNull(object? o, string msg = "expected non-null")
    {
        if (o == null) throw new Exception("Assert.NotNull failed: " + msg);
    }
    public static void Null(object? o, string msg = "expected null")
    {
        if (o != null) throw new Exception($"Assert.Null failed: got <{o}> {msg}");
    }
    public static void Fail(string msg) => throw new Exception("Assert.Fail: " + msg);
    public static void Contains(string hay, string needle, string msg = "")
    {
        if (!hay.Contains(needle, StringComparison.OrdinalIgnoreCase))
            throw new Exception($"Assert.Contains failed: '{hay}' lacks '{needle}' {msg}");
    }
}

public static class TestRunner
{
    /// <summary>Tests that reported SKIP in the last RunAll/RunAllExceptFuzz.</summary>
    public static int LastSkipped { get; private set; }

    public static int RunAll() => RunFiltered(_ => true);

    /// <summary>Run only tests whose Type.Method name contains the substring (ablation runs).</summary>
    public static int RunMatching(string sub) => RunFiltered(m => $"{m.DeclaringType!.Name}.{m.Name}".Contains(sub, StringComparison.OrdinalIgnoreCase));

    public static int RunAllExceptFuzz() => RunFiltered(m => !m.DeclaringType!.Name.Contains("Fuzz"));

    public static string RunAllExceptFuzzJson()
    {
        var methods = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<MtgTestAttribute>() != null && !m.DeclaringType!.Name.Contains("Fuzz"))
            .OrderBy(m => m.DeclaringType!.FullName + "." + m.Name)
            .ToList();
        int pass = 0, fail = 0, skip = 0;
        var lines = new List<string>();
        foreach (var m in methods)
        {
            string name = $"{m.DeclaringType!.Name}.{m.Name}";
            try { m.Invoke(null, null); pass++; lines.Add($"PASS {name}"); }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                if (inner is SkipException) { skip++; lines.Add($"SKIP {name}: {inner.Message}"); continue; }
                fail++;
                lines.Add($"FAIL {name}: {inner.Message}");
            }
        }
        lines.Add(Summary(pass, fail, skip, methods.Count));
        return string.Join("\n", lines);
    }

    private static int RunFiltered(Func<System.Reflection.MethodInfo, bool> pred)
    {
        var methods = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<MtgTestAttribute>() != null && pred(m))
            .OrderBy(m => m.DeclaringType!.FullName + "." + m.Name)
            .ToList();
        int pass = 0, fail = 0, skip = 0;
        var failures = new List<string>();
        var skips = new List<string>();
        foreach (var m in methods)
        {
            string name = $"{m.DeclaringType!.Name}.{m.Name}";
            try
            {
                m.Invoke(null, null);
                pass++;
                Console.WriteLine($"  PASS {name}");
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                if (inner is SkipException)
                {
                    skip++;
                    skips.Add($"{name}: {inner.Message}");
                    Console.WriteLine($"  SKIP {name}: {inner.Message}");
                    continue;
                }
                fail++;
                failures.Add($"{name}: {inner.Message}");
                Console.WriteLine($"  FAIL {name}: {inner.Message}"); if (Environment.GetEnvironmentVariable("MTG_TRACE") == "1") Console.WriteLine(inner.ToString());
                if (Environment.GetEnvironmentVariable("MTG_TRACE") == "1") Console.WriteLine(inner.StackTrace);
            }
        }
        Console.WriteLine(Summary(pass, fail, skip, methods.Count));
        foreach (var f in failures) Console.WriteLine("FAILED: " + f);
        foreach (var k in skips) Console.WriteLine("SKIPPED: " + k);
        LastSkipped = skip;
        return fail;
    }

    /// <summary>The count line. With no skips it is byte-identical to the
    /// pre-0.2.17 line, so existing logs and greps stay comparable.</summary>
    private static string Summary(int pass, int fail, int skip, int total) => skip == 0
        ? $"--- {pass} passed, {fail} failed, {total} total ---"
        : $"--- {pass} passed, {fail} failed, {skip} skipped, {total} total ---";
}
