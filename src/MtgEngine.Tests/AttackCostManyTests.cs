using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.66 (D100): a cost with many hybrid or Phyrexian symbols (Norn's Annex and 40 attackers, 508.1h, 107.4f). The ways to
/// name the halves double with each symbol; identical symbols are now listed once per count (n + 1 ways). The same payments stay
/// legal and the default payment (D72: the first payable one) is unchanged.</summary>
public static class AttackCostManyTests
{
    private static ImmutableArray<AttackAssignment> At1(IEnumerable<int> ids) => ids.Select(i => new AttackAssignment(i, 1)).ToImmutableArray();
    private static string Repeat(string s, int n) => string.Concat(Enumerable.Repeat(s, n));
    private static GameEngine Board(int attackers, int elves, params string[] theirs)
        => CastFreeTests.Game(Repeat("b4_atkbear ", attackers) + Repeat("b4_vigelf ", elves), "", string.Join(" ", theirs), db: Batch4AttackCostTests.Db());
    private static List<int> Bears(GameEngine eng) => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "b4_atkbear" && eng.State.Objects[x].OwnerIndex == 0).ToList();
    private static AttackCostRequest Ask(GameEngine eng, IEnumerable<int> ids)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, At1(ids)));
        Assert.True(r.Ok, "the declaration is legal: " + r.Rejection);
        return eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked: " + eng.Pending?.GetType().Name);
    }

    [MtgTest]
    public static void Test_AttackCostMany_NornsAnnex_FortyAttackers()
    {
        // 40 attackers, 32 elves that can each make {W}: 32 symbols in mana and 8 with life (16 of the 20).
        var eng = Board(40, 32, "b4_annex");
        int life = eng.State.Players[0].Life; Assert.Equal(20, life, "setup: life");
        var clock = Stopwatch.StartNew();
        var q = Ask(eng, Bears(eng));
        Assert.Equal(Repeat("{W/P}", 40), q.Cost.ToString(), "{W/P} for each of the 40 attackers");
        Assert.True(!q.Suggested.IsEmpty, "sources suggested");
        // The suggestion leaves out every source that life can stand in for (D77), here down to 0 life: this player taps all 32.
        Assert.Equal(30, q.Suggested.Length, "the fewest sources that pay with 20 life");
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, Enumerable.Range(0, q.Options.Length).ToImmutableArray())));
        clock.Stop();
        Assert.True(clock.Elapsed.TotalSeconds < 20, $"offered and paid quickly ({clock.Elapsed.TotalSeconds:0.0} s)"); // 2^40 ways never ended
        Assert.Equal(40, eng.State.Combat!.Attackers.Length, "all 40 attack");
        int byLife = (life - eng.State.Players[0].Life) / 2;
        Assert.Equal(40, byLife + q.Options.Length, "each symbol paid once: one {W} per source used, 2 life for each other");
        Assert.Equal(8, byLife, "life only where the mana ran out");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_AttackCostMany_ChosenHalves_And_Unpayable()
    {
        var eng = Board(40, 0, "b4_annex");
        var bears = Bears(eng);
        // No white source left: 20 life pays for 10 attackers and no more (119.4).
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var no = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, At1(bears.Take(11))));
        Assert.True(!no.Ok && no.Rejection!.Reason.Contains("(508.1h)"), "11 attackers: refused (" + no.Rejection?.Reason + ")");
        Assert.True(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, At1(bears.Take(9)))).Ok, "9 attackers: asked");
        var q = (AttackCostRequest)eng.Pending!;
        Assert.True(!eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested) { HybridAs = Enumerable.Range(0, 9).Select(i => i == 7 ? "W" : "P").ToImmutableArray() }).Ok, "a {W} nobody has: refused");
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested) { HybridAs = Enumerable.Repeat("P", 9).ToImmutableArray() }));
        Assert.Equal(2, eng.State.Players[0].Life, "18 life paid");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>Small boards: over many costs and pools, the same costs in the same order (repeats aside), the same default payment, and
    /// the same options to choose from.</summary>
    [MtgTest]
    public static void Test_AttackCostMany_SamePaymentsAsBefore()
    {
        string[] syms = { "{W/P}", "{R/W}", "{2/W}", "{U/B}", "{R/P}", "{1}", "{G}" };
        var rng = new Random(66);
        int payable = 0, more = 0;
        for (int n = 0; n < 1500; n++)
        {
            var cost = ManaCost.Parse(string.Concat(Enumerable.Range(0, 1 + rng.Next(6)).Select(_ => syms[rng.Next(syms.Length)]).OrderBy(_ => rng.Next())));
            var pool = new ManaPool(rng.Next(4), rng.Next(3), rng.Next(3), rng.Next(4), rng.Next(3), rng.Next(3));
            int life = 2 * rng.Next(5);
            var all = cost.Resolutions(); var distinct = cost.DistinctResolutions().ToList();
            string Key((ManaCost Cost, ImmutableArray<string> HybridAs) r) => r.Cost + "/" + ManaCost.LifeFor(r.HybridAs) + "/" + string.Join(",", r.HybridAs.Select((h, i) => cost.HybridSymbols[i].Symbol + h).OrderBy(x => x, StringComparer.Ordinal));
            var firsts = all.GroupBy(Key).Select(g => string.Join(",", g.First().HybridAs)).ToList();
            Assert.Equal(string.Join(" ", firsts), string.Join(" ", distinct.Select(r => string.Join(",", r.HybridAs))), $"{cost}: the first of each kind, in the same order");
            if (distinct.Count < all.Count) more++;
            (bool Can, string Paid, string Allocs) Now() => (pool.CanPay(cost, _ => true, life),
                pool.Pay(cost, null, null, null, _ => 2, life) is { } p ? p.After + "|" + string.Join(",", p.HybridAs) : "none",
                string.Join(";", GameEngine.ManaAllocations(pool, cost).Select(a => a.ToString() + string.Join(",", a.HybridAs.IsDefault ? ImmutableArray<string>.Empty : a.HybridAs))));
            var now = Now();
            ManaCost.TestEveryResolution = true;
            try { var before = Now(); Assert.Equal(before, now, $"{cost} from {pool} with {life} life"); }
            finally { ManaCost.TestEveryResolution = false; }
            if (now.Can) payable++;
        }
        Assert.True(payable > 200 && payable < 1400 && more > 200, $"both answers met ({payable} payable, {more} with repeats)");
    }

    [MtgTest]
    public static void Test_AttackCostMany_Ablation_EveryResolution()
    {
        var cost = ManaCost.Parse(Repeat("{W/P}", 14));
        Assert.Equal(15, cost.DistinctResolutions().Count(), "n + 1 ways");
        Assert.Equal(41, ManaCost.Parse(Repeat("{W/P}", 40)).DistinctResolutions().Count(), "40 symbols: 41 ways");
        ManaCost.TestEveryResolution = true;
        try { Assert.Equal(1 << 14, cost.DistinctResolutions().Count(), "as before 0.3.66: 2^n"); }
        finally { ManaCost.TestEveryResolution = false; }
    }
}
