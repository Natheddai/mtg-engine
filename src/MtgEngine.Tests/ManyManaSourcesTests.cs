using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ModesTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>What a board with many mana sources can pay (0.3.83). Goldspan Dragon gives every Treasure a second mana ability ("{T}, Sacrifice this
/// artifact: Add two mana of any one color"), so a Treasure can be used in ten ways; trying every combination of them never ended on a board of
/// ten Treasures (Play seed 13079, Klauth's Will). The answers must be those of trying every combination.</summary>
public static class ManyManaSourcesTests
{
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string file) { foreach (var d in DslLoader.LoadFromJson(file).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        Add(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/x-klauths-will.json")));
        Add(Batch4DamageTests.Doc(Batch4ManaTests.Goldspan));
        Add("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", new[] { 3, 12 }.Select(n => C($"mm_hoard{n}", "Sorcery", Sp("\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":" + n + ",\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]"))))
            + "," + C("mm_wubrg", "Instant", Sp("\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"amount\":{\"kind\":\"x\"},\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]"), "{X}{W}{W}{U}{U}{B}{B}{R}{R}{G}{G}") + "]}");
        return _db = new CardDatabase(all.Values);
    }

    /// <summary>Player 0 with this many untapped Plateaus and Treasures and Goldspan Dragon announces the spell, up to the question for X.</summary>
    private static GameEngine AskedX(ulong seed, int lands, int treasures, string spell)
    {
        var eng = BoardOn(Db(), seed, new[] { lands, 0, 0, 0 }, new[] { (0, "b4_goldspan") }, new[] { spell, $"mm_hoard{treasures}" });
        int hoard = Put(eng, 0, $"mm_hoard{treasures}", Zone.Hand); PassTo(eng, 0);
        Say(eng, Start(eng, 0, hoard, -1), null, null);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(treasures, eng.State.Battlefield.Count(id => eng.Cards.Get(eng.State.Objects[id].DefinitionId).Subtypes?.Contains("Treasure") == true), "setup: Treasures");
        int h = Put(eng, 0, spell, Zone.Hand); PassTo(eng, 0);
        Ok(Start(eng, 0, h, -1));
        if (eng.Pending is ChooseModesRequest m) Ok(eng.SubmitDecision(new ChooseModesResponse(m.RequestId, 0, ImmutableArray.Create(0))));
        return eng;
    }

    /// <summary>13 lands, 12 Treasures and Goldspan Dragon: 13 + 24 mana, so X is at most 37 less the coloured part. The whole cast goes through at that X
    /// with the suggested sources (all of them), and one more is refused. Without 0.3.83 this test never ends.</summary>
    [MtgTest]
    public static void Test_ManyManaSources_GoldspanBoard_GreatestX()
    {
        foreach (var (spell, most) in new[] { ("klauths_will", 34), ("mm_wubrg", 27) })
        {
            var eng = AskedX(98301, 13, 12, spell);
            var q = (ChooseXRequest)eng.Pending!;
            Assert.Equal(most, q.Most, $"{spell}: the greatest X");
            Assert.True(!eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, most + 1)).Ok, "one more is refused");
            Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, most)));
            var ms = (ManaSourcesRequest)eng.Pending!;
            Assert.Equal(25, ms.Suggested.Select(i => ms.Options[i].ObjectId).Distinct().Count(), "every source is needed");
            Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
            if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
            Assert.Equal(most, eng.State.Stack.Last(i => i.Kind == StackItemKind.Spell).Choices?.X ?? -1, "cast with that X");
            Assert.Equal(0, eng.State.Players[0].Mana.Total, "all the mana was spent");
            Done(eng);
        }
    }

    /// <summary>A board the old search finishes: the same greatest X and the same suggested sources from both.</summary>
    [MtgTest]
    public static void Test_ManyManaSources_SmallBoard_SameAsEveryCombination()
    {
        (int Most, string Suggested) Play(int x)
        {
            var eng = AskedX(98302, 4, 3, "klauths_will");
            var q = (ChooseXRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, x)));
            var ms = (ManaSourcesRequest)eng.Pending!;
            return (q.Most, string.Join(",", ms.Suggested));
        }
        for (int x = 0; x <= 7; x++)
        {
            var now = Play(x);
            GameEngine.TestEveryVariant = true;
            try { Assert.Equal(Play(x), now, $"X = {x}"); }
            finally { GameEngine.TestEveryVariant = false; }
            Assert.Equal(7, now.Most, "4 lands and 3 Treasures: 10 mana, 3 of it coloured");
        }
    }

    /// <summary>Random costs (hybrid and Phyrexian too), pools, life and up to five sources, some of which can be tapped to pay instead (convoke):
    /// payable exactly when some combination pays.</summary>
    [MtgTest]
    public static void Test_ManyManaSources_SameAnswersAsEveryCombination()
    {
        string[] syms = { "{W}", "{U}", "{B}", "{R}", "{R}", "{G}", "{C}", "{1}", "{2}", "{3}", "{R/W}", "{2/U}", "{G/P}" };
        var rng = new Random(83);
        ManaPool Mana(int most) { var p = ManaPool.Empty; for (int n = 1 + rng.Next(most); n > 0; n--) p = p.Add((ManaColor)rng.Next(6)); return p; }
        int yes = 0, no = 0, closeNo = 0;
        for (int n = 0; n < 20000; n++)
        {
            var cost = ManaCost.Parse(string.Concat(Enumerable.Range(0, 2 + rng.Next(8)).Select(_ => syms[rng.Next(syms.Length)])));
            var pool = rng.Next(2) == 0 ? ManaPool.Empty : Mana(3);
            var sources = Enumerable.Range(0, 1 + rng.Next(5)).Select(_ => (Taps: rng.Next(4) == 0 ? rng.Next(32) : (int?)null,
                Makes: Enumerable.Range(0, rng.Next(6) == 0 ? 0 : 1 + rng.Next(4)).Select(_ => Mana(3)).ToImmutableArray())).Where(s => s.Taps != null || !s.Makes.IsEmpty).ToList();
            int life = rng.Next(4);
            bool now = GameEngine.TestFeasible(pool, cost, sources, life), before;
            GameEngine.TestEveryVariant = true;
            try { before = GameEngine.TestFeasible(pool, cost, sources, life); } finally { GameEngine.TestEveryVariant = false; }
            Assert.Equal(before, now, $"{cost} from {pool}, {life} life, sources {string.Join(" / ", sources.Select(s => s.Taps + ":" + string.Join(" or ", s.Makes)))}");
            if (now) yes++; else no++;
            if (!now && pool.Total + sources.Sum(s => s.Makes.IsEmpty ? 1 : s.Makes.Max(m => m.Total)) >= cost.Total) closeNo++; // enough mana, wrong colours
        }
        Assert.True(yes > 3000 && no > 3000 && closeNo > 1000, $"both answers met ({yes} yes, {no} no, {closeNo} of them for want of a colour)");
    }

    /// <summary>0.3.91: the suggested sources found by halving are those the written rule finds (leave out one at a time, from the last): random costs, pools and up to fourteen sources, of one kind of mana, of several, and some that can be tapped to pay.</summary>
    [MtgTest]
    public static void Test_ManyManaSources_PlanByHalving_SameAsOneByOne()
    {
        string[] syms = { "{W}", "{U}", "{B}", "{R}", "{R}", "{G}", "{C}", "{1}", "{2}", "{3}", "{R/W}", "{2/U}", "{G/P}" };
        var rng = new Random(91); var eng = BoardOn(Db(), 1, new[] { 5, 5, 5, 5 }, Array.Empty<(int, string)>(), Array.Empty<string>());
        ManaPool Mana(int most) { var p = ManaPool.Empty; for (int n = 1 + rng.Next(most); n > 0; n--) p = p.Add((ManaColor)rng.Next(6)); return p; }
        int plans = 0, left = 0;
        for (int n = 0; n < 15000; n++)
        {
            var cost = ManaCost.Parse(string.Concat(Enumerable.Range(0, 1 + rng.Next(6)).Select(_ => syms[rng.Next(syms.Length)])));
            var pool = rng.Next(3) > 0 ? ManaPool.Empty : Mana(3); int most = rng.Next(3) == 0 ? 1 : 3;
            var sources = Enumerable.Range(0, 1 + rng.Next(14)).Select(_ => (Taps: most > 1 && rng.Next(4) == 0 ? rng.Next(32) : (int?)null,
                Makes: Enumerable.Range(0, 1 + rng.Next(3)).Select(_ => Mana(most)).ToImmutableArray())).ToList();
            int life = rng.Next(4); string? now = eng.TestPlan(pool, cost, sources, life), before;
            GameEngine.TestLeaveOutOneByOne = true;
            try { before = eng.TestPlan(pool, cost, sources, life); } finally { GameEngine.TestLeaveOutOneByOne = false; }
            Assert.Equal(before ?? "none", now ?? "none", $"{cost} from {pool}, {life} life, sources {string.Join(" / ", sources.Select(s => s.Taps + ":" + string.Join(" or ", s.Makes)))}");
            if (now != null) { plans++; if (now.Split("Step {").Length - 1 + now.Split("Option {").Length - 1 < sources.Count) left++; }
        }
        Assert.True(plans > 5000 && left > 3000, $"{plans} plans, {left} that leave a source out");
    }
}
