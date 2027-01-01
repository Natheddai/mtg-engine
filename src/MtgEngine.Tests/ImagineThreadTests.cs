using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>D130 (I2, I24, I26): copies of imagined games played side by side, each on a thread of its own, go as they go one after the other; and everything that two threads of the engine both reach
/// and that isn't read-only data stands in a table here with why it is safe.</summary>
public static class ImagineThreadTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, Statics = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
    private static readonly FieldInfo LogField = typeof(GameEngine).GetField("_log", All)!;
    private static readonly Assembly Asm = typeof(GameEngine).Assembly;

    // ------------------------------------------------------------------ one try: a game to copy, and the answers given in the copy (play-ahead-cost uses these too)
    internal static List<GameEvent> LogOf(ImaginedGame g) => (List<GameEvent>)LogField.GetValue(ImagineTests.Inside(g))!;
    internal sealed record Line(ImaginedGame Root, ImmutableArray<DecisionResponse> Answers, string Digest, string? Open);
    /// <summary>The answers taken in this game since its log had so many events. Ids are the same in every copy, so another copy takes them too.</summary>
    internal static ImmutableArray<DecisionResponse> AnswersSince(ImaginedGame g, int from) => LogOf(g).Skip(from).OfType<DecisionLoggedEvent>().Select(d => d.Response).ToImmutableArray();
    /// <summary>A fresh copy that is given the answers.</summary>
    internal static ImaginedGame Again(ImaginedGame root, ImmutableArray<DecisionResponse> answers)
    {
        var g = root.Copy();
        foreach (var a in answers) if (!g.Submit(a).Ok) throw new Exception($"an answer taken before is refused: {a.GetType().Name}");
        return g;
    }
    /// <summary>The state, the log since the copy, the question and what every seat sees.</summary>
    internal static string Digest(ImaginedGame g, int from)
    {
        var (e, log) = (ImagineTests.Inside(g), LogOf(g)); var sb = new StringBuilder(GameSerialization.SnapshotToJson(e.State)).Append(log.Count).Append(GameSerialization.LogToJson(log.Skip(from).ToList()));
        if (g.Pending is { } q) sb.Append(GameSerialization.LogToJson(new GameEvent[] { new DecisionLoggedEvent(0, q, new CancelResponse(0, 0)) }));
        for (int p = 0; p < e.State.Players.Length; p++) sb.Append(JsonSerializer.Serialize(g.View(p)));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }
    private static Line Record(ImaginedGame root, int seed, int answers)
    {
        var g = root.Copy(); int from = LogOf(root).Count; var (rng, loop) = (new Random(seed), new FuzzTests.LoopSeen());
        for (int i = 0; i < answers && g.Pending != null && !g.IsOver; i++) FuzzTests.RandomDecision(ImagineTests.Inside(g), g.Pending, rng, 0, loop);
        return new Line(root, AnswersSince(g, from), Digest(g, from), ImagineTests.Inside(root).OpenStaging());
    }

    /// <summary>Lines from random positions, <paramref name="each"/> from one copied game, which are halfway through a cast where they can be.</summary>
    private static List<Line> Lines(IEnumerable<(ulong, bool)> games, int each)
    {
        var lines = new List<Line>();
        ImagineTests.Positions(games, 47, (eng, seat, rng) =>
        {
            var g = eng.Seat(seat).Imagine(ImagineTests.AnyGuess(eng, rng)).Game!; var loop = new FuzzTests.LoopSeen(); int plain = 0, open = 0;
            for (int i = 0; i < 60 && g.Pending != null && !g.IsOver && plain + open < 4; i++)
            {
                bool inside = ImagineTests.Inside(g).OpenStaging() != null;
                if (inside ? open < 2 : plain < 2 && i % 15 == 0) { if (inside) open++; else plain++; var root = g.Copy(); for (int k = 0; k < each; k++) lines.Add(Record(root, rng.Next(), 25)); }
                FuzzTests.RandomDecision(ImagineTests.Inside(g), g.Pending, rng, 0, loop);
            }
        }, most: 3);
        return lines;
    }
    /// <summary>TEST-ONLY tables of answers, thrown away: the next ones to ask work everything out anew, all at once.</summary>
    private static void ForgetKept() { EffectHooks.AnewAfter(0); TokenGroups.TestFewest = TokenGroups.TestFewest; }

    /// <summary>The lines on so many threads, in step: each round every thread takes the next line, and all begin at the same moment with nothing kept. What went wrong, by line.</summary>
    private static List<string> Play(IReadOnlyList<Line> lines, int threads)
    {
        var wrong = new ConcurrentBag<string>(); using var start = new Barrier(threads, _ => ForgetKept()); int rounds = (lines.Count + threads - 1) / threads;
        var all = Enumerable.Range(0, threads).Select(t => new Thread(() =>
        {
            for (int r = 0; r < rounds; r++)
            {
                start.SignalAndWait(); if (r * threads + t >= lines.Count) continue; var l = lines[r * threads + t];
                try { if (Digest(Again(l.Root, l.Answers), LogOf(l.Root).Count) != l.Digest) wrong.Add($"{r * threads + t}: another game"); } catch (Exception x) { wrong.Add($"{r * threads + t}: {x.GetType().Name} {x.Message}"); }
            }
        }, 16 << 20)).ToList();
        all.ForEach(t => t.Start()); all.ForEach(t => t.Join());
        return wrong.ToList();
    }
    private static IEnumerable<(ulong, bool)> Games(int from, int count, bool commanders) => Enumerable.Range(from, count).Select(s => ((ulong)s, commanders));
    /// <summary>Neighbours from games apart, where the lines stand four by four from one.</summary>
    private static List<Line> Apart(List<Line> lines) => Enumerable.Range(0, 4).SelectMany(k => lines.Where((_, i) => i % 4 == k)).ToList();

    [MtgTest]
    public static void Test_Copies_OnFourThreads_GoAsOnOne()
    {
        int? few = TokenGroups.TestFewest; int tries = 0, inside = 0, answers = 0;
        try
        {
            foreach (int? grouped in new int?[] { null, 2 }) // as played, and with every board's tokens in groups: what the groups keep is then asked for everywhere
            {
                TokenGroups.TestFewest = grouped; var lines = Lines(grouped == null ? Games(800, 10, false).Concat(Games(810, 4, true)) : Games(820, 8, false).Concat(new (ulong, bool)[] { (26, false), (54, false) }), 4);
                var roots = lines.Select(l => l.Root).Distinct().ToList(); string Now(ImaginedGame g) => Digest(g, 0); var before = roots.Select(Now).ToList(); var (data, _) = Data();
                tries += lines.Count; inside += lines.Count(l => l.Open != null); answers += lines.Sum(l => l.Answers.Length);
                Assert.Equal("", string.Join("\n", Play(lines, 1).Take(5)), "on one thread");
                Assert.Equal("", string.Join("\n", Play(lines, 4).Take(5)), "on four threads, four copies of one game at a time");
                Assert.Equal("", string.Join("\n", Play(Apart(lines), 4).Take(5)), "on four threads, copies of four games at a time");
                Assert.True(before.SequenceEqual(roots.Select(Now)), "a copied game moved");
                var moved = Data().Text.Where(kv => data[kv.Key] != kv.Value).Select(kv => kv.Key).ToList(); Assert.Equal("", string.Join(", ", moved), "a static that this table takes for read-only data changed while games were played");
            }
        }
        finally { TokenGroups.TestFewest = few; }
        Console.WriteLine($"  {tries} tries, {inside} begun in the middle of something, {answers} answers; each on one thread and twice on four");
        Assert.True(tries >= 500, $"{tries} tries"); Assert.True(inside >= 100, $"{inside} begun in the middle of something");
    }

    /// <summary>A list that the copies share is noticed on four threads.</summary>
    [MtgTest]
    public static void Test_Copies_OnFourThreads_Ablation_SharedLog_IsNoticed()
    {
        var lines = Lines(Games(800, 1, false), 4); GameEngine.TestCopyAblation = GameEngine.CopyAblation.Log;
        try { var wrong = Play(lines, 4); Console.WriteLine($"  {wrong.Count} of {lines.Count} lines go wrong; {wrong.FirstOrDefault()}"); Assert.True(wrong.Count > 0, "a shared log isn't noticed"); } finally { GameEngine.TestCopyAblation = 0; }
    }

    /// <summary>The sharpest clash there is: with nothing kept, four threads ask one position the same things at the same moment (every view, and a pass), again and again. Without the lock of
    /// ReadMemo it finds errors (0.3.95); the games above don't.</summary>
    [MtgTest]
    public static void Test_Copies_FourThreadsAskOnePositionAtOnce()
    {
        const int threads = 4, rounds = 300; var roots = new List<ImaginedGame>(); var wrong = new ConcurrentBag<string>(); int? few = TokenGroups.TestFewest;
        ImagineTests.Positions(Games(960, 10, false).Concat(Games(970, 6, true)).Concat(new (ulong, bool)[] { (26, false), (54, false) }), 53, (eng, seat, rng) =>
        {
            if (!eng.State.ContinuousEffects.IsEmpty && eng.State.Battlefield.Length > 9) roots.Add(eng.Seat(seat).Imagine(ImagineTests.AnyGuess(eng, rng)).Game!);
        }, most: 4);
        static string Ask(ImaginedGame root)
        {
            var g = root.Copy(); var sb = new StringBuilder(); for (int p = 0; p < ImagineTests.Inside(g).State.Players.Length; p++) sb.Append(JsonSerializer.Serialize(g.View(p)));
            if (g.Pending is PriorityActionRequest q) g.Submit(new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass));
            return sb.Append(Digest(g, LogOf(root).Count)).ToString();
        }
        try
        {
            foreach (int? grouped in new int?[] { null, 2 })
            {
                TokenGroups.TestFewest = grouped; var want = roots.Select(Ask).ToList(); using var start = new Barrier(threads, _ => ForgetKept());
                var all = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
                {
                    for (int i = 0; i < rounds; i++)
                    {
                        start.SignalAndWait(); int k = i % roots.Count;
                        try { if (Ask(roots[k]) != want[k]) wrong.Add("another answer"); } catch (Exception x) { wrong.Add($"{x.GetType().Name} {x.Message}"); }
                    }
                }, 16 << 20)).ToList();
                all.ForEach(t => t.Start()); all.ForEach(t => t.Join());
            }
        }
        finally { TokenGroups.TestFewest = few; }
        Console.WriteLine($"  {roots.Count} positions, {rounds} rounds twice, {wrong.Count} wrong");
        Assert.True(roots.Count >= 6, "positions with effects"); Assert.Equal("", string.Join("\n", wrong.Distinct().Take(3)), "asked at the same moment");
    }

    // ------------------------------------------------------------------ what two threads both reach
    private const string PerState = "kept beside something that never changes (I2); ConditionalWeakTable takes several threads; the entry is ";
    private const string Parsed = "a ConcurrentDictionary; the entry is a pure function of its key and only read";
    private const string Count = "TEST-ONLY count, read by tests on one thread: with several it may miss some, and nothing else reads it (no time lost by it on four threads, D130)";
    /// <summary>Every static that changes while games are played, and why that is safe with several threads. Everything else is a test seam (never set by the engine), a thread's own, or read-only data.</summary>
    private static readonly IReadOnlyDictionary<string, string> ChangingStatics = new Dictionary<string, string>
    {
        ["EffectHooks.LayerMemos"] = PerState + "filled and read under its own lock",
        ["EffectHooks.ReadMemos"] = PerState + "a table filled under its lock, and ObjectReads (below); two threads that make one each work the same out twice",
        ["EffectHooks.CopiesById"] = PerState + "made whole by GetValue, then only read", ["TokenGroups.Attackers"] = PerState + "made whole by GetValue, then only read", ["TokenGroups.BlockTable"] = PerState + "made whole by GetValue, then only read",
        ["EffectFacts.Table"] = PerState + "made whole, by GetValue or by Carry for a list no other thread has yet, then only read", ["EffectFacts.Contents"] = PerState + "a string",
        ["TokenGroups.Table"] = PerState + "made whole before it is put in, but for four members filled when first asked (below)",
        ["GameEngine.NamedByCard"] = PerState + "an array made whole, then only read", ["GameEngine.PrintedMana"] = PerState + "a number, the same whoever works it out", ["GameEngine.SandboxDatabases"] = PerState + "a database (below)",
        ["GameEngine.WalkedMembers"] = Parsed, ["EffectHooks._teamSels"] = Parsed, ["EffectHooks._staticConds"] = Parsed + "; GetOrAdd gives every thread the same one, so it is compared by reference", ["EffectHooks.SelfTargets"] = Parsed,
        ["EffectHooks.SelectorParseCache"] = Parsed, ["EffectHooks._staticAmounts"] = Parsed, ["LastingGrants.Triggers"] = Parsed,
        ["DslVocabulary._activatedTargets"] = "read by the loader only; made whole, then set: two threads may make one each, the same",
        ["EffectHooks._staticAmountCache"] = "TEST-ONLY: written only under TestStaticAmountCached", ["EffectHooks._keptOver"] = "TEST-ONLY: written only under TestReadMemoKeptOver",
        ["EffectHooks.TestLayerAnswers"] = Count, ["TokenGroups.TestLooked"] = Count, ["TokenGroups.TestShared"] = Count,
        ["DslLoader.CrossCheckedSupported"] = "TEST-ONLY: counted only under LegacyCrossCheck", ["DslLoader.CrossCheckedUnsupported"] = "TEST-ONLY: counted only under LegacyCrossCheck", ["DslLoader.CrossCheckedDropRejected"] = "TEST-ONLY: counted only under LegacyCrossCheck",
    };
    private static string Name(FieldInfo f) => $"{f.DeclaringType!.Name}.{f.Name.Replace("<", "").Replace(">k__BackingField", "")}";
    /// <summary>A lambda or a list of words that the compiler keeps: made whole, then set.</summary>
    private static bool Compilers(FieldInfo f) => f.DeclaringType!.Name.Contains('<') && (f.FieldType.IsSubclassOf(typeof(Delegate)) || f.FieldType == typeof(string[]) || f.IsInitOnly);
    private static IEnumerable<FieldInfo> AllStatics() => Asm.GetTypes().Where(t => t.Namespace is "MtgEngine" or null).SelectMany(t => t.GetFields(Statics)).Where(f => !f.IsLiteral);
    private static bool OwnThread(FieldInfo f) => f.IsDefined(typeof(ThreadStaticAttribute));

    /// <summary>The content of every static that should be read-only data, as text, and how many there are.</summary>
    private static (Dictionary<string, string> Text, int Count) Data()
    {
        var text = new Dictionary<string, string>(); foreach (var f in AllStatics().Where(f => !Compilers(f) && !OwnThread(f) && !ChangingStatics.ContainsKey(Name(f)))) text[Name(f)] = Words(f.GetValue(null));
        return (text, text.Count);
    }
    private static string Words(object? x)
    {
        var sb = new StringBuilder(); var on = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Put(object? o)
        {
            if (o is null) { sb.Append('-'); return; } var t = o.GetType();
            if (o is string || t.IsPrimitive || t.IsEnum) { sb.Append(o).Append(' '); return; } if (o is JsonElement j) { sb.Append(j.GetRawText()); return; }
            if (o is Delegate or Type or JsonSerializerOptions || !t.IsValueType && !on.Add(o)) { sb.Append(t.Name).Append('#').Append(RuntimeHelpers.GetHashCode(o)); return; }
            if (o is IEnumerable list)
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)t.GetProperty("IsDefault")!.GetValue(o)!) { sb.Append("default"); return; }
                sb.Append('['); foreach (var y in list) { Put(y); sb.Append(','); } sb.Append(']'); return;
            }
            sb.Append(t.Name).Append('{');
            for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) foreach (var f in b.GetFields(All | BindingFlags.DeclaredOnly)) { Put(f.GetValue(o)); sb.Append(';'); }
            sb.Append('}');
        }
        Put(x); return sb.ToString();
    }

    /// <summary>The statics, by reflection, and who writes them, by the engine's own code: one that the engine writes, or a table made to be filled, stands above by name. (That the rest stays as it is
    /// while games are played: the test of the four threads compares it before and after.)</summary>
    [MtgTest]
    public static void Test_Statics_EachThatChanges_StandsInTheTable()
    {
        var all = AllStatics().ToList(); var writers = new Dictionary<string, SortedSet<string>>();
        foreach (var t in Asm.GetTypes().Where(t => t.Namespace is "MtgEngine" or null))
            foreach (var m in t.GetMethods(Statics | All).Cast<MethodBase>().Concat(t.GetConstructors(All)).Where(m => m.GetMethodBody() != null))
                foreach (var (op, what) in InvariantTests.IlOps(m))
                {
                    string? to = op == OpCodes.Stsfld || op == OpCodes.Ldsflda && what is FieldInfo { IsInitOnly: false } ? what is FieldInfo { IsLiteral: false } f && f.DeclaringType!.Assembly == Asm ? Name(f) : null
                        : (op == OpCodes.Call || op == OpCodes.Callvirt) && what is MethodInfo { IsStatic: true, IsSpecialName: true } set && set.Name.StartsWith("set_", StringComparison.Ordinal) && set.DeclaringType!.Assembly == Asm ? $"{set.DeclaringType.Name}.{set.Name[4..]}" : null;
                    if (to == null || m.IsSpecialName && m.IsStatic && m.Name.StartsWith("set_", StringComparison.Ordinal)) continue; // a seam's own setter, which the engine calls nowhere (or it is a writer here)
                    if (!writers.TryGetValue(to, out var by)) writers[to] = by = new(StringComparer.Ordinal); by.Add($"{t.Name}.{m.Name}");
                }
        var named = all.GroupBy(Name).ToDictionary(g => g.Key, g => g.ToList()); var open = new List<string>(); int seams = 0, threads = 0, data = 0, compilers = 0;
        foreach (var (name, fields) in named)
        {
            var f = fields[0]; bool fills = f.FieldType.IsGenericType && (f.FieldType.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>) || f.FieldType.Namespace == "System.Collections.Concurrent");
            if (fields.All(Compilers)) compilers++; else if (ChangingStatics.ContainsKey(name)) continue; else if (OwnThread(f)) threads++;
            else if (fills) open.Add($"{name} is made to be filled"); else if (writers.TryGetValue(name, out var by)) open.Add($"{name} is written by {string.Join(" and ", by)}"); else if (f.IsInitOnly) data++; else seams++;
        }
        Console.WriteLine($"  {ChangingStatics.Count} that change, {seams} test seams nobody in the engine sets, {threads} of each thread's own, {data} read-only, {compilers} of the compiler's; {writers.Count} written somewhere");
        Assert.Equal("", string.Join("\n", open), "a static that several threads may write: say above why that is safe"); Assert.Equal("", string.Join(", ", ChangingStatics.Keys.Where(k => !named.ContainsKey(k))), "in the table and no more in the engine");
        Assert.True(writers.ContainsKey("DslVocabulary._activatedTargets") && writers.ContainsKey("DslLoader.CrossCheckedSupported") && seams > 100 && data > 300, "the scan sees the writers and the statics"); // not blind
    }

    /// <summary>The engine's classes whose objects change after they are made, and why two threads that reach one see it right. Every other class is a record or has only members set while it is made.</summary>
    private static readonly IReadOnlyDictionary<string, string> ChangingObjects = new Dictionary<string, string>
    {
        ["CardDatabase"] = "shared by the copies. The twelve switches are worked out before an imagined game begins (WorkOutSwitches; the test below); _triggerRefs is made whole, then set: a second thread sees none (and makes the same) or all of it",
        ["TokenGroups"] = "shared with the state it belongs to. _each, _attached, _honed and _costers are made whole, then set, and only read after: a second thread sees none (and makes the same) or all of it",
        ["EffectHooks+LayerMemo"] = "shared with its state; read and written under its lock", ["EffectHooks+ReadMemo"] = "shared with its state; its tables are read and written under a lock",
        ["EffectHooks+ObjectReads"] = "shared with its state; each answer is one reference to something made whole: a second thread sees none (and writes the same) or all of it",
        ["EffectFacts"] = "set while it is made, before anyone else has it", ["TokenGroups+Blocks"] = "set while it is made, before anyone else has it", ["TokenGroups+Facts"] = "set while it is made, before anyone else has it",
        ["EntryPass"] = "of one call", ["ReplacementEngine+CommanderPass"] = "of one call", ["PendingReplacementSlot"] = "of one engine: a copy has its own (CopiedFieldTable)",
        ["GameEngine+DriveResult"] = "of one preview", ["GameEngine+PreviewRun"] = "of one preview", ["GameEngine+LoopNames"] = "of one engine: an imagined game proposes no loops", ["GameEngine+LoopRound"] = "of one engine: an imagined game proposes no loops",
        ["GameEngine+LoopRun"] = "of one engine: an imagined game proposes no loops", ["GameEngine+ManaSource"] = "of one engine (_boardMana, fresh in a copy)", ["GameEngine+ManaWay"] = "of one engine (_boardMana, fresh in a copy)",
        ["GameEngine+PlainMana"] = "of one engine (_boardMana, fresh in a copy)", ["V06Checker"] = "of one call of the loader", ["NewGameOptions"] = "the caller's, read once by NewGame",
        ["GameEngine"] = "one game, one thread at a time; what its copies share with it never changes (CopiedFieldTable)",
    };

    [MtgTest]
    public static void Test_Objects_EachThatChanges_StandsInTheTable_AndTheSwitchesAreFilledBeforehand()
    {
        var found = Asm.GetTypes().Where(t => t.Namespace == "MtgEngine" && !t.IsValueType && !t.Name.Contains('<') && t.GetFields(All | BindingFlags.DeclaredOnly).Any(f => !f.IsInitOnly)).Select(t => t.FullName!["MtgEngine.".Length..]).ToHashSet();
        Assert.Equal("", string.Join(", ", found.Except(ChangingObjects.Keys)), "its objects change after they are made: say above why two threads see them right"); Assert.Equal("", string.Join(", ", ChangingObjects.Keys.Except(found)), "in the table and changes no more");
        // filled when first asked: exactly these, so a fifth in TokenGroups or a new one in the database is looked at
        string Members(Type t) => string.Join(" ", t.GetFields(All | BindingFlags.DeclaredOnly).Where(f => !f.IsInitOnly && f.FieldType != typeof(bool?)).Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("_attached _costers _each _honed", Members(typeof(TokenGroups))); Assert.Equal("_triggerRefs", Members(typeof(CardDatabase)));
        var switches = typeof(CardDatabase).GetFields(All).Where(f => f.FieldType == typeof(bool?)).ToList(); Assert.True(switches.Count >= 12, "the switches are found"); int games = 0;
        ImagineTests.Positions(Games(800, 1, false), 47, (eng, seat, rng) =>
        {
            var im = ImagineTests.Inside(eng.Seat(seat).Imagine(ImagineTests.AnyGuess(eng, rng)).Game!); games++;
            Assert.Equal("", string.Join(", ", switches.Where(f => f.GetValue(im.Cards) == null).Select(f => f.Name)), "a switch two threads would work out at once (a bool? isn't written in one go)");
        });
        Assert.True(games > 0 && switches.Any(f => f.GetValue(new CardDatabase(Array.Empty<CardDefinition>())) == null), "a database begins without them");
    }
}
