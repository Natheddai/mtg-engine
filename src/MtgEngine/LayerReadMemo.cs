using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MtgEngine;

/// <summary>D115 (I10): what the layer module (Effects.cs) has already worked out in one state: per object its layer 5, 6 and 7 entries, its keywords
/// and its power and toughness; per static condition its answer. It sits beside the state, never in it: a state never changes (I2) and every read is a
/// pure function of (state, cards), so the memo changes speed only, and the next state starts with none. Filled as things are asked, never ahead.</summary>
public static partial class EffectHooks
{
    private sealed class ReadMemo(CardDatabase cards)
    {
        public readonly CardDatabase Cards = cards;
        private readonly Dictionary<int, ObjectReads> _objects = new();
        private Dictionary<(int Source, int You, ConditionKey Condition), bool>? _conditions;

        /// <summary>D122: tokens of one group (TokenGroups) share one set of answers.</summary>
        public ObjectReads Of(GameObject obj, TokenGroups? groups)
        {
            lock (_objects)
            {
                if (_objects.TryGetValue(obj.Id, out var r)) return r;
                if (groups != null && groups.FirstOf(obj) is var first && first.Id != obj.Id)
                {
                    TokenGroups.TestShared++;
                    if (!_objects.TryGetValue(first.Id, out r)) _objects[first.Id] = r = new ObjectReads();
                    return _objects[obj.Id] = r;
                }
                return _objects[obj.Id] = new ObjectReads();
            }
        }
        public bool? Condition(int source, int you, StaticCond c)
        {
            lock (_objects) return _conditions != null && _conditions.TryGetValue((source, you, new(c)), out bool v) ? v : null;
        }
        public void KeepCondition(int source, int you, StaticCond c, bool holds)
        {
            lock (_objects) (_conditions ??= new())[(source, you, new(c))] = holds;
        }
    }

    /// <summary>A parsed condition by reference: each text is parsed once (_staticConds), and comparing two selectors by value costs more than it saves.</summary>
    private readonly struct ConditionKey(StaticCond c) : IEquatable<ConditionKey>
    {
        private readonly StaticCond _c = c;
        public bool Equals(ConditionKey other) => ReferenceEquals(_c, other._c);
        public override bool Equals(object? obj) => obj is ConditionKey k && Equals(k);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_c);
    }

    /// <summary>One object's answers; null: not asked yet. Two threads that ask at once write the same answer.</summary>
    private sealed class ObjectReads
    {
        private ContinuousEffectEntry[]? _colours, _abilities, _pt;
        private StrongBox<(int, int)>? _size;
        public IReadOnlySet<string>? Keywords;
        public (int power, int toughness)? PT { get => _size?.Value; set => _size = new(value!.Value); }
        public ContinuousEffectEntry[]? Entries(int layer) => layer switch { 5 => _colours, 6 => _abilities, 7 => _pt, _ => null };
        public void Keep(int layer, ContinuousEffectEntry[] ops)
        {
            if (layer == 5) _colours = ops; else if (layer == 6) _abilities = ops; else if (layer == 7) _pt = ops;
        }
    }

    private static readonly ConditionalWeakTable<GameState, ReadMemo> ReadMemos = new();

    /// <summary>TEST-ONLY: a test switch that a layer read depends on is set through this. The switch is not in the state, so what was worked out before it
    /// changed must not answer after it.</summary>
    internal static T AnewAfter<T>(T value) { ReadMemos.Clear(); return value; }

    /// <summary>TEST-ONLY: every read is worked out anew (LayerReadMemoTests: the same results either way).</summary>
    internal static bool BypassReadMemo;
    /// <summary>TEST-ONLY ablation: the memo of one state goes on answering for the next ones.</summary>
    internal static bool TestReadMemoKeptOver { get; set { field = value; _keptOver = null; } }
    private static ReadMemo? _keptOver;

    /// <summary>The memo to use for this object, or null: only for the state's own object (a probe of a departed one, or a hypothetical copy, has its own
    /// values), and only when the state has continuous effects or groups of tokens (else there is nothing worth keeping).</summary>
    private static ReadMemo? ReadMemoFor(GameObject obj, GameState state, CardDatabase cards)
    {
        if (BypassReadMemo || state.ContinuousEffects.IsEmpty && TokenGroups.Of(state) == null) return null;
        if (!state.Objects.TryGetValue(obj.Id, out var own) || !ReferenceEquals(own, obj)) return null;
        if (TestReadMemoKeptOver && _keptOver is { } old && ReferenceEquals(old.Cards, cards)) return old;
        if (!ReadMemos.TryGetValue(state, out var memo) || !ReferenceEquals(memo.Cards, cards))
            ReadMemos.AddOrUpdate(state, memo = new ReadMemo(cards));
        if (TestReadMemoKeptOver) _keptOver = memo;
        return memo;
    }
}
