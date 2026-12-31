using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>`token-bench [limit=seconds] board:count ...`: four players, player 0 has that many copies of one token; everybody passes for a round of turns with
/// one attack with everything, and a view is made for each decision. Prints the round, the slowest step and the slowest view. Times are for a person to read;
/// the test run checks work instead (TokenGroupTests).</summary>
public static class TokenBench
{
    private const string Each = "\"mode\":\"each\",\"of\":\"permanent\"", Gone = ",\"duration\":\"whileSourceRemains\"}", You = ",\"controller\":\"you\",\"types\":[\"Creature\"]";
    private static string With(string a) => ",\"abilities\":[" + a + "]";
    private static readonly string[] Cards =
    {
        ModesTests.Cr("tb_soldier", 1, 1), ModesTests.Cr("tb_wall", 0, 9),
        ModesTests.Cr("tb_lord", 1, 1, With("{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"affected\":{" + Each + You + ",\"other\":true}" + Gone)),
        ModesTests.Cr("tb_self", 1, 1, With("{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"affected\":{\"self\":true}" + Gone)),
        ModesTests.Cr("tb_att", 1, 1, With("{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}")),
        ModesTests.C("tb_mint", "Instant", ModesTests.Sp("\"effects\":[{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]")),
        ModesTests.C("tb_sweep", "Instant", ModesTests.Sp("\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{" + Each + ",\"types\":[\"Creature\"]}}]")),
        ModesTests.C("tb_rally", "Instant", ModesTests.Sp("\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":{" + Each + You + "}}]")),
    };
    internal static CardDatabase Build()
    {
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", Cards) + "]}").All)
        {
            if (!d.Supported) throw new InvalidOperationException(d.Id + ": " + d.UnsupportedReason);
            all[d.Id] = d;
        }
        return new CardDatabase(all.Values);
    }

    public static int Run(string[] args)
    {
        double limit = 60;
        foreach (var a in args)
            if (a.StartsWith("limit=", StringComparison.Ordinal)) limit = double.Parse(a[6..], System.Globalization.CultureInfo.InvariantCulture);
            else if (a != "detail") { var p = a.Split(':'); Board(p[0], 20, double.MaxValue, quiet: true); Board(p[0], int.Parse(p[1]), limit * 1000, quiet: false, detail: args.Contains("detail")); }
        return 0;
    }

    /// <summary>The boards: plain, rally (after "creatures you control get +1/+1 until end of turn"), lord, self, treasure, mix (a third with counters, some
    /// tapped), blocks (as many on the other side, all blocking), sweep ("1 damage to each creature"), att (each triggers on attacking), lords (each pumps the
    /// others).</summary>
    private static void Board(string kind, int n, double limit, bool quiet, bool detail = false)
    {
        var db = Build();
        string tok = kind switch { "treasure" => db.All.First(d => d.Name == "Treasure").Id, "att" => "tb_att", "self" => "tb_self", "lords" => "tb_lord", _ => "tb_soldier" };
        var perms = new List<(int, string)> { (0, "tb_wall"), (1, "tb_wall"), (2, "tb_wall"), (3, "tb_wall") };
        if (kind == "lord") perms.Add((0, "tb_lord"));
        var eng = BoardOn(db, 6, new[] { 4, 4, 4, 4 }, perms.ToArray(), new[] { "tb_sweep", "tb_rally" });
        for (int p = 0; p < 4; p++) eng.TestSetLife(p, 1000000);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        Make(eng, tok, n);
        if (kind == "blocks") Make(eng, tok, n, 1);
        double made = sw.Elapsed.TotalMilliseconds;
        if (kind == "mix")
        {
            var ids = eng.State.Battlefield.Where(i => eng.State.Objects[i].IsToken).ToList();
            for (int i = 0; i < ids.Count; i++) if (i % 3 == 0) eng.TestSetCounters(ids[i], 1 + i % 4); else if (i % 10 == 4) eng.TestFact(new ObjectTappedEvent(0, ids[i], true));
            Make(eng, tok, 1);
        }
        if (kind == "sweep")
        {
            sw.Restart(); CastAndResolve(eng, "tb_sweep");
            if (!quiet) Console.WriteLine($"{kind}:{n}  make {made:F0} ms, cast and resolve {sw.ElapsedMilliseconds} ms, tokens left {eng.State.Battlefield.Count(i => eng.State.Objects[i].IsToken)}");
            return;
        }
        var t = new Dictionary<string, List<double>>();
        bool done = Round(eng, t, limit, kind == "blocks", kind == "blocks", kind == "rally");
        if (quiet) return;
        double Max(Func<string, bool> of) => t.Where(k => of(k.Key)).SelectMany(k => k.Value).DefaultIfEmpty().Max();
        Console.WriteLine($"{kind}:{n}  {(done ? "" : "NOT DONE ")}make {made:F0} ms, round {t.Values.Sum(v => v.Sum()):F0} ms, slowest step {Max(k => k != "view"):F0} ms, slowest view {Max(k => k == "view"):F0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) >> 20} MB");
        if (detail) foreach (var kv in t.OrderByDescending(k => k.Value.Sum()).Take(8)) Console.WriteLine($"    {kv.Key,-34} x{kv.Value.Count,-4} total {kv.Value.Sum(),8:F0}  max {kv.Value.Max(),8:F0}");
    }
    internal static void Make(GameEngine eng, string tok, int n, int player = 0)
    {
        const BindingFlags In = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(GameEngine).GetMethod("CreateTokens", In)!.Invoke(eng, new object?[] { tok, player, n, null, "bench", false });
        typeof(GameEngine).GetProperty("Pending")!.SetValue(eng, null);
        typeof(GameEngine).GetMethod("EmitPriorityRequest", In, Type.EmptyTypes)!.Invoke(eng, null);
    }
    internal static void CastAndResolve(GameEngine eng, string card)
    {
        int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0);
        TestHelpers.Cast(eng, 0, h, null, PriorityActionType.CastSpell);
        while (!eng.State.Stack.IsEmpty || eng.Pending is not PriorityActionRequest)
            if (eng.Pending is PriorityActionRequest q) Ok(eng.SubmitDecision(new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
    }
    private static bool Round(GameEngine eng, Dictionary<string, List<double>> t, double limit, bool block, bool oneTarget, bool rally)
    {
        int turn = eng.State.TurnNumber; var all = Stopwatch.StartNew(); bool rallied = false;
        while (!eng.State.IsGameOver && eng.State.TurnNumber <= turn + 4 && !(eng.State.TurnNumber == turn + 4 && eng.State.Step == TurnStep.End))
        {
            if (all.Elapsed.TotalMilliseconds > limit) return false;
            if (rally && !rallied && eng.State.TurnNumber == turn + 4 && eng.State.Step == TurnStep.Main1) { rallied = true; var s = Stopwatch.StartNew(); CastAndResolve(eng, "tb_rally"); T(t, "rally", s); }
            var q = eng.Pending!; string key; DecisionResponse resp;
            var s0 = Stopwatch.StartNew(); eng.ViewFor(q.PlayerIndex); T(t, "view", s0);
            switch (q)
            {
                case PriorityActionRequest: key = $"pass {eng.State.Step}{(eng.State.Stack.IsEmpty ? "" : " (stack)")}"; resp = new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass); break;
                case DeclareAttackersRequest d:
                    var attack = q.PlayerIndex != 0 ? ImmutableArray<AttackAssignment>.Empty : d.LegalAttackers.Where(o => eng.State.Objects[o.CreatureId].IsToken).Select((o, i) => new AttackAssignment(o.CreatureId, oneTarget ? 1 : 1 + i % 3)).ToImmutableArray();
                    key = $"attack with {attack.Length}"; resp = new DeclareAttackersResponse(q.RequestId, q.PlayerIndex, attack); break;
                case DeclareBlockersRequest b:
                    var blocks = block ? b.LegalBlockers.Where(x => eng.State.Objects[x.CreatureId].IsToken).Select((x, i) => new BlockAssignment(x.CreatureId, x.CanBlockAttackerIds[i % x.CanBlockAttackerIds.Length])).ToImmutableArray() : ImmutableArray<BlockAssignment>.Empty;
                    key = $"block with {blocks.Length}"; resp = new DeclareBlockersResponse(q.RequestId, q.PlayerIndex, blocks); break;
                default:
                    var s2 = Stopwatch.StartNew(); TestHelpers.AutoHandleNonPriority(eng); T(t, q.GetType().Name, s2);
                    if (ReferenceEquals(q, eng.Pending)) throw new InvalidOperationException("stuck at " + q);
                    continue;
            }
            var sw = Stopwatch.StartNew(); var r = eng.SubmitDecision(resp); T(t, key, sw);
            if (!r.Ok) throw new InvalidOperationException(r.Rejection!.ToString());
        }
        return true;
    }
    private static void T(Dictionary<string, List<double>> t, string k, Stopwatch s) { if (!t.TryGetValue(k, out var l)) t[k] = l = new(); l.Add(s.Elapsed.TotalMilliseconds); }
}
