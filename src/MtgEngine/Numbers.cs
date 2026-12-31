using System;
using System.Collections.Generic;
namespace MtgEngine;

/// <summary>D120: the one place game numbers are added, subtracted and multiplied (life, damage, counters, power and toughness, mana, computed amounts,
/// token counts). They are exact up to one billion (one billion below zero for the lower end) and held there: the CR sets no maximum, a 32-bit number
/// that passed 2,147,483,647 would turn negative. Every step is done in 64 bits and stopped before the next, so no chain of them can overflow either.
/// Ids, positions, turn and cast counts are not game numbers and don't come here.</summary>
internal static class Numbers
{
    public const int Max = 1_000_000_000, Min = -Max;

    /// <summary>TEST-ONLY ablation: plain 32-bit arithmetic, as before D120.</summary>
    [ThreadStatic] internal static bool TestWraps;

    public static int Hold(long n) => TestWraps ? unchecked((int)n) : n > Max ? Max : n < Min ? Min : (int)n;
    public static int Add(int a, int b) => Hold((long)a + b);
    public static int Subtract(int a, int b) => Hold((long)a - b);
    public static int Times(int a, int b) => Hold((long)a * b);

    /// <summary>Added one by one, held after each.</summary>
    public static int Sum(IEnumerable<int> each)
    {
        int sum = 0;
        foreach (int n in each) sum = Add(sum, n);
        return sum;
    }
    public static int Sum<T>(IEnumerable<T> each, Func<T, int> number)
    {
        int sum = 0;
        foreach (var t in each) sum = Add(sum, number(t));
        return sum;
    }

    /// <summary>The exact 64-bit sum, only for comparing two totals (what a pool holds against what a cost asks): held at the same end, both would look equal.</summary>
    public static long Exact(ReadOnlySpan<int> each)
    {
        long sum = 0;
        foreach (int n in each) sum += n;
        return sum;
    }
}
