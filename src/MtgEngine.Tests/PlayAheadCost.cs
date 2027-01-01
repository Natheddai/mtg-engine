using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>`play-ahead-cost [seconds] [threads]` (D130): what a try costs a bot. Four decks (DeckGameTests), four fixed seeds, the first priority question at turn 24 or later; from each, copies of the imagined
/// game that go on by 50 answers, on one thread and on several. The answers are chosen beforehand, so only the engine is timed. It only prints; the clock is the test program's (I1).</summary>
public static class PlayAheadCost
{
    private const int Answers = 50, Each = 12, WarmUp = 1500;
    private static readonly ulong[] Seeds = { 1, 2, 3, 4 };
    private sealed record Line(ImaginedGame Root, ImmutableArray<DecisionResponse> Given);

    /// <summary>The game at turn 24, and its hidden cards guessed as they are but in another order.</summary>
    private static ImaginedGame Position(ulong seed)
    {
        for (ulong again = 0; ; again += 100) // a game that ends before turn 24 gives way to another
        {
            var eng = DeckGameTests.NewGame(seed + again); var rng = new Random(unchecked(DeckGameTests.DecisionStreamBase + (int)(seed + again))); var loop = new FuzzTests.LoopSeen();
            for (int n = 0; n < 6000 && !eng.State.IsGameOver && eng.Pending is { } q; n++)
            {
                if (eng.State.TurnNumber >= 24 && q is PriorityActionRequest && eng.OpenStaging() == null)
                {
                    var s = eng.State; var mix = new Random((int)seed);
                    var seats = s.Players.Select(p =>
                    {
                        var ids = p.Hand.Concat(p.Library).Select(id => (string?)s.Objects[id].DefinitionId).OrderBy(_ => mix.Next()).ToImmutableArray();
                        return new SeatGuess(p.Index, ids[..p.Hand.Length], ids[p.Hand.Length..]);
                    }).ToImmutableArray();
                    var r = eng.Seat(q.PlayerIndex).Imagine(new Guess(eng.Cards, seed, seats)); if (r.Game == null) throw new Exception(r.Refused);
                    Console.WriteLine($"  seed {seed + again}: turn {s.TurnNumber}, {s.Battlefield.Length} permanents, {s.Players.Count(p => p.IsAlive)} players, {ImagineThreadTests.LogOf(r.Game).Count} events");
                    return r.Game;
                }
                FuzzTests.RandomDecision(eng, q, rng, seed, loop);
            }
        }
    }

    /// <summary>As a bot that always acts when it can: a land, a spell or an ability that the offers call affordable, with its mana plan first; else what the seeded player answers, but a pass at priority.</summary>
    private static void Act(ImaginedGame g, Random rng, FuzzTests.LoopSeen loop)
    {
        if (g.Pending is not PriorityActionRequest q) { FuzzTests.RandomDecision(ImagineTests.Inside(g), g.Pending!, rng, 0, loop); return; }
        static bool Do(ImaginedGame x, AvailableAction a)
        {
            bool Say(PriorityActionType type, int id, int ability) => x.Pending is PriorityActionRequest p && x.Submit(new PriorityActionResponse(p.RequestId, p.PlayerIndex, type, id, ability)).Ok;
            return a.ManaPlan.All(m => Say(m.Type, m.ObjectId, m.AbilityIndex)) && Say(a.Type, a.CardObjectId, a.AbilityIndex);
        }
        foreach (var a in q.Available.Where(a => a.Type is not (PriorityActionType.Pass or PriorityActionType.ActivateManaAbility or PriorityActionType.ProposeLoop) && !a.IsManaAbility && (a.Payable || a.Affordable)).OrderBy(_ => rng.Next()).ToList())
            if (Do(g.Copy(), a)) { Do(g, a); return; }
        g.Submit(new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass));
    }

    private static List<Line> Lines(List<ImaginedGame> roots, bool acting)
    {
        var lines = new List<Line>(); var kinds = new SortedDictionary<string, int>(); int events = 0;
        for (int k = 0; k < Each; k++)
            foreach (var root in roots)
            {
                var (g, rng, loop) = (root.Copy(), new Random(k * 31 + 7), new FuzzTests.LoopSeen()); int from = ImagineThreadTests.LogOf(root).Count; var given = ImmutableArray<DecisionResponse>.Empty;
                while (given.Length < Answers && g.Pending != null && !g.IsOver) { if (acting) Act(g, rng, loop); else FuzzTests.RandomDecision(ImagineTests.Inside(g), g.Pending, rng, 0, loop); given = ImagineThreadTests.AnswersSince(g, from); }
                given = given.Take(Answers).ToImmutableArray(); lines.Add(new Line(root, given)); events += ImagineThreadTests.LogOf(g).Count - from;
                foreach (var a in given) { var w = a is PriorityActionResponse p ? p.Action.ToString() : "other"; kinds[w] = kinds.GetValueOrDefault(w) + 1; }
            }
        Console.WriteLine($"    {lines.Count} tries, {(double)lines.Sum(l => l.Given.Length) / lines.Count:F1} answers and {(double)events / lines.Count:F0} events each: {string.Join(" ", kinds.OrderByDescending(x => x.Value).Select(x => $"{x.Key}={x.Value}"))}");
        return lines;
    }

    private static void OnThreads(int threads, Action<int> run)
    {
        Exception? bad = null; var all = Enumerable.Range(0, threads).Select(t => new Thread(() => { try { run(t); } catch (Exception x) { bad = x; } }, 16 << 20)).ToList(); all.ForEach(t => t.Start()); all.ForEach(t => t.Join()); if (bad != null) throw new Exception("a try failed", bad);
    }
    /// <summary>Every line once: the digest of all their ends.</summary>
    private static string Ends(List<Line> lines, int threads)
    {
        var ends = new string[lines.Count]; int next = -1;
        OnThreads(threads, _ => { for (int i; (i = Interlocked.Increment(ref next)) < lines.Count;) ends[i] = ImagineThreadTests.Digest(ImagineThreadTests.Again(lines[i].Root, lines[i].Given), ImagineThreadTests.LogOf(lines[i].Root).Count); });
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Concat(ends))))[..16];
    }
    private static (double Us, double Tries) Time(List<Line> lines, int threads, double seconds)
    {
        var (tries, answers) = (new long[threads], new long[threads]); GC.Collect(); long bytes = GC.GetTotalAllocatedBytes(); var (pause, gcs) = (GC.GetTotalPauseDuration(), GC.CollectionCount(0)); var sw = Stopwatch.StartNew();
        OnThreads(threads, t => { long n = 0, a = 0; for (int i = t * 7; sw.Elapsed.TotalSeconds < seconds; i += 1) { var l = lines[i % lines.Count]; ImagineThreadTests.Again(l.Root, l.Given); n++; a += l.Given.Length; } tries[t] = n; answers[t] = a; });
        double s = sw.Elapsed.TotalSeconds; var (us, rate) = (s * 1e6 / answers.Sum(), tries.Sum() / s);
        Console.WriteLine($"    {threads} thread{(threads == 1 ? " " : "s")}: {us,6:F1} µs an answer, {rate,6:F0} tries a second, {(GC.GetTotalAllocatedBytes() - bytes) / 1024.0 / answers.Sum():F1} KB an answer, {(GC.GetTotalPauseDuration() - pause).TotalSeconds / s:P0} of the time collecting garbage ({GC.CollectionCount(0) - gcs} times)");
        return (us, rate);
    }

    public static int Run(string[] args)
    {
        double seconds = args.Length > 0 ? double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 4; int threads = args.Length > 1 ? int.Parse(args[1]) : 4; bool debug = false;
#if DEBUG
        debug = true;
#endif
        Console.WriteLine($"play-ahead-cost: engine {typeof(GameEngine).Assembly.GetName().Version}, {Environment.ProcessorCount} cores, {(System.Runtime.GCSettings.IsServerGC ? "server" : "workstation")} garbage collector{(debug ? "; WITH THE DEBUG CHECKS: the times mean nothing" : "")}");
        var roots = Seeds.Select(Position).ToList(); bool same = true;
        foreach (bool acting in new[] { false, true })
        {
            Console.WriteLine($"  {(acting ? "answers that act when they can" : "random answers")}:"); var lines = Lines(roots, acting); int next = 0;
            OnThreads(threads, _ => { for (int i; (i = Interlocked.Increment(ref next)) < WarmUp;) ImagineThreadTests.Again(lines[i % lines.Count].Root, lines[i % lines.Count].Given); });
            const int Copies = 20000; var sw = Stopwatch.StartNew(); for (int i = 0; i < Copies; i++) roots[i % roots.Count].Copy(); Console.WriteLine($"    a copy: {sw.Elapsed.TotalMicroseconds / Copies:F1} µs");
            Time(lines, 1, seconds); Time(lines, threads, seconds); var (one, many) = (Ends(lines, 1), Ends(lines, threads)); same &= one == many;
            Console.WriteLine($"    results: {one} on 1 thread, {many} on {threads}{(one == many ? "" : ": DIFFERENT")}");
        }
        return same ? 0 : 1;
    }
}
