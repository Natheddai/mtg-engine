using System;
using System.Collections.Generic;
using System.Linq;
// Deterministic RNG owned by GameState. Used ONLY for shuffling + coin flips.
// SplitMix64. Immutable: every draw returns (value, nextState).
using System.Collections.Immutable;

namespace MtgEngine;

/// <summary>Immutable SplitMix64 state. Deterministic across runs/platforms.</summary>
public readonly record struct RngState(ulong S)
{
    public static RngState FromSeed(ulong seed) => new(seed);

    private static ulong Mix(ref ulong s)
    {
        ulong z = (s += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Next ulong + next state.</summary>
    public (ulong Value, RngState Next) NextU64()
    {
        ulong s = S;
        ulong v = Mix(ref s);
        return (v, new RngState(s));
    }

    /// <summary>Next int in [0, bound). bound must be &gt; 0. Uses upper bits (deterministic).</summary>
    public (int Value, RngState Next) NextInt(int bound)
    {
        if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
        var (x, ns) = NextU64();
        uint hi = (uint)(x >> 32);
        return ((int)(hi % (uint)bound), ns);
    }

    /// <summary>Coin flip (true = heads).</summary>
    public (bool Value, RngState Next) NextBool()
    {
        var (x, ns) = NextU64();
        return ((x & 1UL) == 1UL, ns);
    }

    /// <summary>Fisher-Yates shuffle (deterministic). Returns shuffled copy + next rng.</summary>
    public (ImmutableArray<T> Shuffled, RngState Next) Shuffle<T>(ImmutableArray<T> items)
    {
        var arr = items.ToArray();
        var r = this;
        for (int i = arr.Length - 1; i > 0; i--)
        {
            var (j, nr) = r.NextInt(i + 1);
            r = nr;
            (arr[i], arr[j]) = (arr[j], arr[i]);
        }
        return (ImmutableArray.Create(arr), r);
    }
}
