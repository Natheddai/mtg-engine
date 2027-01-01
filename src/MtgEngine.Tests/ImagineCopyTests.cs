using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>D129 (I2, I24): ImaginedGame.Copy, at any question, in the middle of a cast too. Two copies given the same answers go the same way, and playing one never moves the other: its state, its log,
/// its question and every field of its engine.</summary>
public static class ImagineCopyTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo[] Fields = typeof(GameEngine).GetFields(All);
    private static readonly IReadOnlyDictionary<string, string> Table = GameEngine.CopiedFieldTable;
    private static object? Get(GameEngine e, string field) => Fields.Single(f => f.Name == field).GetValue(e);
    private static List<GameEvent> LogOf(GameEngine e) => (List<GameEvent>)Get(e, "_log")!;
    private static string Json(DecisionRequest? q) => q == null ? "-" : GameSerialization.LogToJson(new GameEvent[] { new DecisionLoggedEvent(0, q, new CancelResponse(0, 0)) });

    /// <summary>Every field of an engine, all that it holds written out. States, events, requests and definitions never change (I2, I3) and are written as who they are: by a number of their own where
    /// <paramref name="ids"/> is given (one engine, before and after), else not at all (two engines: their states, logs and questions are compared as text).</summary>
    private static string Inside(GameEngine e, Dictionary<object, int>? ids)
    {
        var sb = new StringBuilder();
        void Put(object? x, int depth)
        {
            if (x is null) { sb.Append('-'); return; }
            if (depth > 40) throw new Exception("too deep");
            var t = x.GetType();
            if (x is string || t.IsPrimitive || t.IsEnum) { sb.Append(x); return; }
            if (x is GameState or GameEvent or DecisionRequest or CardDefinition or CardDatabase) { sb.Append(t.Name); if (ids != null) sb.Append('#').Append(ids.TryGetValue(x, out int n) ? n : ids[x] = ids.Count); return; }
            if (x is IEnumerable list)
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)t.GetProperty("IsDefault")!.GetValue(x)!) { sb.Append("default"); return; }
                sb.Append('['); foreach (var y in list) { Put(y, depth + 1); sb.Append(','); } sb.Append(']'); return;
            }
            sb.Append(t.Name).Append('{');
            for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType)
                foreach (var f in b.GetFields(All | BindingFlags.DeclaredOnly)) { sb.Append(f.Name).Append('='); Put(f.GetValue(x), depth + 1); sb.Append(';'); }
            sb.Append('}');
        }
        foreach (var f in Fields.OrderBy(f => f.Name, StringComparer.Ordinal))
            if (ids != null || Table[f.Name] is not ("fresh" or "test") && f.Name is not ("_log" or "_sbaClean")) { sb.Append(f.Name).Append(": "); Put(f.GetValue(e), 0); sb.Append('\n'); }
        return sb.ToString();
    }
    private static string Differs(string a, string b) => string.Join(", ", a.Split('\n').Zip(b.Split('\n')).Where(p => p.First != p.Second).Select(p => p.First.Split(':')[0]));

    /// <summary>So many answers by the seeded player, and what came of each.</summary>
    private static List<string> Play(ImaginedGame g, int seed, int answers)
    {
        var (e, rng, loop, said) = (ImagineTests.Inside(g), new Random(seed), new FuzzTests.LoopSeen(), new List<string>());
        for (int i = 0; i < answers && g.Pending != null && !g.IsOver; i++) { said.Add(Json(g.Pending)); FuzzTests.RandomDecision(e, g.Pending, rng, 0, loop); }
        said.Add(Json(g.Pending)); return said;
    }

    private sealed class Seen { public int Copies; public readonly SortedDictionary<string, int> Kinds = new(), Open = new(); public readonly SortedSet<string> Faults = new(); }
    /// <summary>What is wrong with a copy taken here, or null. The game itself goes on by eight answers.</summary>
    private static string? Fault(ImaginedGame g, int seed, Seen seen)
    {
        var e = ImagineTests.Inside(g); seen.Copies++; seen.Kinds[g.Pending!.Kind] = seen.Kinds.GetValueOrDefault(g.Pending.Kind) + 1;
        foreach (var (f, how) in Table) if (how == "cloned" && f != "_log" && Get(e, f) != null || how == "shared" && e.OpenStaging() == f) seen.Open[f] = seen.Open.GetValueOrDefault(f) + 1;
        var ids = new Dictionary<object, int>(ReferenceEqualityComparer.Instance); string? Moved(ImaginedGame x, string was, string who) { var now = Inside(ImagineTests.Inside(x), ids); return now == was ? null : $"{who} moved: {Differs(was, now)}"; }
        string before = Inside(e, ids); var (a, aside) = (g.Copy(), g.Copy()); var (ea, es) = (ImagineTests.Inside(a), ImagineTests.Inside(aside)); string kept = Inside(es, ids);
        if (Moved(g, before, "the copied one") is { } w0) return w0;
        foreach (var f in Fields) // the table, as it was done
        {
            object? x = f.GetValue(e), y = f.GetValue(ea);
            bool ok = Table[f.Name] switch { "shared" or "test" => f.FieldType.IsValueType ? Equals(x, y) : ReferenceEquals(x, y), "cloned" => x == null ? y == null : !ReferenceEquals(x, y),
                "fresh" => y == null, "never" => (x, y) is (null, null) or (false, false) || x is ICollection { Count: 0 } && y is ICollection { Count: 0 } && !ReferenceEquals(x, y), _ => false };
            if (!ok && (GameEngine.TestCopyAblation & ~GameEngine.CopyAblation.Slot) == 0) return $"{f.Name} isn't {Table[f.Name]}";
        }
        if (Differs(Inside(e, null), Inside(ea, null)) is { Length: > 0 } d) return $"the copy differs: {d}";
        // the copy goes on: the game and the other copy stay; the game goes on by the same answers: it goes the same way, and the other copy stays; that one goes on too, by the same answers
        var first = Play(a, seed, 8); if (Moved(g, before, "the game") is { } w1) return w1; if (Moved(aside, kept, "the other copy") is { } w2) return w2;
        var second = Play(g, seed, 8); if (Moved(aside, kept, "the copy set aside") is { } w3) return w3;
        var third = Play(aside, seed, 8);
        foreach (var (said, x) in new[] { (second, e), (third, es) })
        {
            if (!first.SequenceEqual(said)) return "other questions"; if (!GameSerialization.StatesEqual(ea.State, x.State)) return "another state";
            if (GameSerialization.LogToJson(LogOf(ea)) != GameSerialization.LogToJson(LogOf(x))) return "another log"; if (Differs(Inside(ea, null), Inside(x, null)) is { Length: > 0 } f) return $"after it, other fields: {f}";
        }
        for (int p = 0; p < e.State.Players.Length; p++) if (JsonSerializer.Serialize(a.View(p)) != JsonSerializer.Serialize(aside.View(p))) return "another view";
        return null;
    }

    /// <summary>Imagined games from random positions, a copy tried at each question: of every kind a good many, and always where a list that changes in place is open.</summary>
    private static void Try(IEnumerable<(ulong, bool)> games, int perKind, Seen seen, Action<string> fault, int answers = 160)
        => ImagineTests.Positions(games, 47, (eng, seat, rng) =>
        {
            var g = eng.Seat(seat).Imagine(ImagineTests.AnyGuess(eng, rng, new CardDatabase(eng.Cards.All.Concat(ImagineTests.Looks)))).Game!; var im = ImagineTests.Inside(g); var loop = new FuzzTests.LoopSeen();
            for (int i = 0; i < answers && g.Pending != null && !g.IsOver; i++)
            {
                bool open = Get(im, "_pendingReplacement") != null || Get(im, "_sbaBatch") != null || Get(im, "_group") != null;
                if (open && seen.Open.Values.DefaultIfEmpty().Max() < 400 || seen.Kinds.GetValueOrDefault(g.Pending.Kind) < perKind) { if (Fault(g, rng.Next(), seen) is { } f) { fault($"{f} (at {g.Pending?.Kind})"); return; } }
                else FuzzTests.RandomDecision(im, g.Pending, rng, 0, loop);
            }
        }, most: 3);
    /// <summary>The questions of whole random games, those an imagined game seldom comes to: an order of replacements (616.1) while a batch of state-based actions is half done (704.3), a mulligan. The engine
    /// is taken for an imagined one while it is copied, and a copy is what is tried; the random game goes on as ever.</summary>
    private static void TryReal(IEnumerable<(ulong Seed, bool Commanders)> games, int perKind, Seen seen, Action<string> fault)
    {
        var mark = Fields.Single(f => f.Name == "_imagined"); var facts = Activator.CreateInstance(mark.FieldType, ImmutableDictionary<int, (int, string)>.Empty); var rng = new Random(4);
        foreach (var (seed, commanders) in games)
        {
            FuzzTests.OnStep = (_, eng) =>
            {
                if (eng.Pending == null || eng.State.IsGameOver || Get(eng, "_sbaBatch") == null && seen.Kinds.GetValueOrDefault(eng.Pending.Kind) >= perKind) return;
                var hold = FuzzTests.OnStep; FuzzTests.OnStep = null; ImaginedGame g;
                var off = GameEngine.TestCopyAblation;
                try { mark.SetValue(eng, facts); GameEngine.TestCopyAblation = 0; try { g = new ImaginedGame(eng.CopyImagined()); } finally { mark.SetValue(eng, null); GameEngine.TestCopyAblation = off; } if (Fault(g, rng.Next(), seen) is { } f) fault($"{f} (at {eng.Pending.Kind})"); }
                finally { FuzzTests.OnStep = hold; }
            };
            try { FuzzTests.RunOneManaAwareSeed(seed, cz: commanders ? new FuzzTests.CzReach() : null, players: commanders ? 4 : null); } finally { FuzzTests.OnStep = null; }
        }
    }
    private static readonly (ulong, bool)[] Batches = { (55, false), (135, false), (387, false) }; // where a batch of state-based actions stops at an order of replacements
    private static IEnumerable<(ulong, bool)> Games(int from, int count, bool commanders) => Enumerable.Range(from, count).Select(s => ((ulong)s, commanders));

    private static void Say(Seen seen, int kinds, params string[] open)
    {
        Console.WriteLine($"  copies: {seen.Copies}; at {string.Join(" ", seen.Kinds.Select(k => $"{k.Key}={k.Value}"))}; open: {string.Join(" ", seen.Open.Select(k => $"{k.Key}={k.Value}"))}");
        foreach (var f in open) Assert.True(seen.Open.ContainsKey(f), $"a copy while {f} is open"); Assert.True(seen.Kinds.Count >= kinds, $"{seen.Kinds.Count} kinds of question");
    }

    [MtgTest]
    public static void Test_Copy_OfAnImaginedGame_GoesTheSameWay_AndMovesNothing()
    {
        var seen = new Seen(); Try(Games(0, 24, false).Concat(Games(0, 6, true)).Concat(new (ulong, bool)[] { (26, false), (90, false), (154, false), (54, false), (118, false) }), 25, seen, f => throw new Exception(f));
        Say(seen, 22, "_cast", "_activation", "_search", "_optional", "_effectChoice", "_triggerTargets");
    }

    /// <summary>With the test above, every kind of question but two: a proliferate (these games bring none) and the answer to a proposed loop (an imagined game has none).</summary>
    [MtgTest]
    public static void Test_Copy_AtEveryKindOfQuestion_GoesTheSameWay_AndMovesNothing()
    {
        var seen = new Seen(); TryReal(Batches.Concat(Games(0, 2, true)).Concat(new (ulong, bool)[] { (26, false), (20, false), (35, false), (452, false), (508, false) }), 8, seen, f => throw new Exception(f));
        Say(seen, 30, "_pendingReplacement", "_sbaBatch", "_group", "_cast", "_activation", "_search", "_pendingCopyChoice", "_sourceChoice", "_manaChoice");
    }

    /// <summary>Each list that changes in place, shared by the two, is noticed by the test above, by its field's name.</summary>
    [MtgTest]
    public static void Test_Copy_Ablations_EachSharedList_IsNoticed()
    {
        foreach (var (what, field) in new[] { (GameEngine.CopyAblation.Log, "_log"), (GameEngine.CopyAblation.Slot, "_pendingReplacement"), (GameEngine.CopyAblation.Departed, "_sbaBatch"), (GameEngine.CopyAblation.Group, "_group") })
        {
            var seen = new Seen(); GameEngine.TestCopyAblation = what;
            try { TryReal(Batches.Take(2), 1, seen, f => seen.Faults.Add(f)); } finally { GameEngine.TestCopyAblation = 0; }
            Console.WriteLine($"  ablation {what}: {seen.Copies} copies; {string.Join(" | ", seen.Faults.Take(3))}"); Assert.True(seen.Faults.Any(f => f.Contains(field)), $"{what} isn't noticed");
        }
    }

    /// <summary>Every field is in the table by name; and nothing that a shared field can hold changes in place: no list, table or array, and no member that can be set after it is made, but for those named here.</summary>
    [MtgTest]
    public static void Test_Copy_Table_NamesEveryField_AndNothingSharedChangesInPlace()
    {
        var names = Fields.Select(f => f.Name).ToHashSet(); Assert.True(names.SetEquals(Table.Keys), string.Join(", ", names.Except(Table.Keys).Concat(Table.Keys.Except(names))));
        var found = new SortedSet<string>(StringComparer.Ordinal); var asm = typeof(GameState).Assembly;
        static bool Changes(Type t) => t.IsArray || t.IsGenericType && !t.IsValueType && t.Namespace == "System.Collections.Generic" && !t.IsInterface;
        foreach (var f in Fields.Where(f => Table[f.Name] == "shared" && f.Name != "<Cards>k__BackingField")) // the database is made once and never changes
            foreach (var t in InvariantTests.ReachableTypes(f.FieldType).Where(t => t.Assembly == asm && !t.IsEnum && t != typeof(CardDatabase) && !t.IsSubclassOf(typeof(GameEvent)) && t != typeof(GameEvent) && !(t.IsAbstract && t.IsSealed)))
                foreach (var m in t.GetFields(All | BindingFlags.DeclaredOnly).Where(m => !m.IsLiteral))
                    if (Changes(m.FieldType)) found.Add($"{t.Name}.{m.Name}: {m.FieldType.Name}"); else if (!m.IsInitOnly && !t.IsValueType) found.Add($"{t.Name}.{m.Name} can be set");
        // made whole by whoever creates the record, and only read after: a card's definition, the exceptions of a copy (707.9b), and how a player's answer pays generic mana
        string[] readOnly = { "CardDefinition.", "ActivatedDef.", "StaticDef.", "CopyIntent.Except" }; var left = found.Select(x => x.Replace("<", "").Replace(">k__BackingField", "")).Where(x => !readOnly.Any(x.StartsWith) && !x.Contains(".GenericFrom:"));
        Assert.Equal("", string.Join(", ", left), "changes in place and nobody has looked at it: clone it, or say here why it never changes"); Assert.True(found.Count >= 20, "the walk reaches the records"); Assert.True(InvariantTests.ReachableTypes(typeof(GameEngine)).Contains(typeof(ActivationPayTail)));
    }

    // ------------------------------------------------------------------ the objects themselves (review ENGINE-2027-01-01-7a6aec3, probe A)
    private static readonly Dictionary<Type, FieldInfo[]> FieldsOf = new();
    private static FieldInfo[] AllFields(Type t)
    {
        if (FieldsOf.TryGetValue(t, out var f)) return f;
        var l = new List<FieldInfo>(); for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) l.AddRange(b.GetFields(All | BindingFlags.DeclaredOnly));
        return FieldsOf[t] = l.ToArray();
    }
    private static bool Fixed(Type t) => t.Namespace is "System.Collections.Immutable" or "System.Collections.Frozen";
    private static bool Holds(Type t) => t.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true;
    /// <summary>How this object could change in place, or null. By what it is, not by what the field that holds it is declared with.</summary>
    private static string? CouldChange(object x, Type t)
    {
        if (x is Delegate) return "delegate"; if (x is GameEngine) return "engine"; if (t.IsArray) return "array"; if (x is string || Fixed(t)) return null;
        if (Holds(t)) return "collection"; if (t.Assembly != typeof(GameState).Assembly) return t.IsValueType ? null : "foreign";
        return !t.IsValueType && AllFields(t).Any(f => !f.IsInitOnly) ? "settable" : null;
    }
    /// <summary>Every object that can be reached from the engine's fields, by reference, and how: "member: type". A definition and the database are not looked into (made before the game, by nobody
    /// changed), and an event only once in a run (the events of a log are the same ones in every copy).</summary>
    private static void Reach(GameEngine e, HashSet<object> seen, HashSet<object>? events, Action<object, string> at)
    {
        var todo = new Stack<(object, string)>(); foreach (var f in AllFields(typeof(GameEngine))) if (f.GetValue(e) is { } v) todo.Push((v, "GameEngine." + f.Name));
        while (todo.Count > 0)
        {
            var (o, from) = todo.Pop(); var t = o.GetType(); if (t.IsPrimitive || t.IsEnum || o is string or Type || !t.IsValueType && !seen.Add(o)) continue;
            at(o, from);
            if (o is GameEngine or Delegate or CardDatabase or CardDefinition or JsonElement || o is GameEvent && events?.Add(o) != true) continue;
            if (o is IEnumerable list && (t.IsArray || Holds(t)))
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)t.GetProperty("IsDefault")!.GetValue(o)!) continue;
                foreach (var y in list) if (y != null) todo.Push((y, from)); continue;
            }
            foreach (var f in AllFields(t)) if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.FieldType != typeof(string) && f.GetValue(o) is { } v) todo.Push((v, t.Name + "." + f.Name.Replace("<", "").Replace(">k__BackingField", "")));
        }
    }
    /// <summary>What both of two copies hold and could change, with how many copies showed it.</summary>
    private static SortedDictionary<string, int> HeldByBoth(IEnumerable<(ulong, bool)> imagined, IEnumerable<(ulong, bool)> whole, int perKind, Seen seen)
    {
        var both = new SortedDictionary<string, int>(StringComparer.Ordinal); var events = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Compare(GameEngine a, GameEngine b)
        {
            seen.Copies++; seen.Kinds[a.Pending!.Kind] = seen.Kinds.GetValueOrDefault(a.Pending.Kind) + 1;
            var mine = new HashSet<object>(ReferenceEqualityComparer.Instance); Reach(a, mine, null, (_, _) => { });
            Reach(b, new HashSet<object>(ReferenceEqualityComparer.Instance), events, (o, from) => { if (mine.Contains(o) && CouldChange(o, o.GetType()) is { } how) { var k = $"{how} {from}: {o.GetType().Name}"; both[k] = both.GetValueOrDefault(k) + 1; } });
        }
        ImagineTests.Positions(imagined, 61, (eng, seat, rng) =>
        {
            var g = eng.Seat(seat).Imagine(ImagineTests.AnyGuess(eng, rng)).Game!; var e = ImagineTests.Inside(g); var loop = new FuzzTests.LoopSeen();
            for (int i = 0; i < 90 && g.Pending != null && !g.IsOver; i++) { if (seen.Kinds.GetValueOrDefault(g.Pending.Kind) < perKind) Compare(e, ImagineTests.Inside(g.Copy())); FuzzTests.RandomDecision(e, g.Pending, rng, 0, loop); }
        }, most: 3);
        var mark = Fields.Single(f => f.Name == "_imagined"); var facts = Activator.CreateInstance(mark.FieldType, ImmutableDictionary<int, (int, string)>.Empty);
        foreach (var (seed, commanders) in whole) // the rarer questions, as TryReal reaches them
        {
            FuzzTests.OnStep = (_, eng) =>
            {
                if (eng.Pending == null || eng.State.IsGameOver || Get(eng, "_sbaBatch") == null && seen.Kinds.GetValueOrDefault(eng.Pending.Kind) >= perKind) return;
                GameEngine c; mark.SetValue(eng, facts); try { c = eng.CopyImagined(); } finally { mark.SetValue(eng, null); } Compare(eng, c);
            };
            try { FuzzTests.RunOneManaAwareSeed(seed, cz: commanders ? new FuzzTests.CzReach() : null, players: commanders ? 4 : null); } finally { FuzzTests.OnStep = null; }
        }
        return both;
    }
    /// <summary>Shared by two copies though it could change, and why it does no harm.</summary>
    private static readonly IReadOnlyDictionary<string, string> MayBeShared = new Dictionary<string, string>
    {
        ["collection AbilityRun.Effects: List`1"] = "the list of an ability's effects, behind an IReadOnlyList: a definition's own or made with the run, and only read",
        ["settable GameEngine.<Cards>k__BackingField: CardDatabase"] = "only its kept answers can be set: filled before the game or set whole (ImagineThreadTests)",
    };

    /// <summary>The walk of types above sees what a field is declared with. This one follows the objects that two copies really hold.</summary>
    [MtgTest]
    public static void Test_Copy_Objects_BothHoldNothingThatCouldChange_ButWhatIsNamedHere()
    {
        var seen = new Seen(); var both = HeldByBoth(Games(600, 8, false).Concat(new (ulong, bool)[] { (26, false), (54, false), (30, false) }), Batches.Concat(new (ulong, bool)[] { (601, true), (26, false), (20, false), (35, false), (452, false), (508, false) }), 8, seen);
        Say(seen, 28); foreach (var (k, n) in both) Console.WriteLine($"  both hold: {k} ({n})");
        Assert.Equal(string.Join("\n", MayBeShared.Keys.OrderBy(k => k, StringComparer.Ordinal)), string.Join("\n", both.Keys), "what two copies both hold and could change");
        foreach (var (what, field) in new[] { (GameEngine.CopyAblation.Log, "GameEngine._log"), (GameEngine.CopyAblation.Slot, "GameEngine._pendingReplacement"), (GameEngine.CopyAblation.Departed, "SbaBatch."), (GameEngine.CopyAblation.Group, "TriggerGroup.") })
        {
            GameEngine.TestCopyAblation = what; SortedDictionary<string, int> with; try { with = HeldByBoth(Array.Empty<(ulong, bool)>(), Batches.Take(2), 1, new Seen()); } finally { GameEngine.TestCopyAblation = 0; }
            Assert.True(with.Keys.Any(k => k.Contains(field)), $"{what}: the shared {field} isn't noticed ({string.Join(" | ", with.Keys)})");
        }
    }
}
