// 0.3.90 (compiler review 3a82d78, "The fault"): an activated ability that describes its target by power, toughness or mana value.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

public static class StatTargetTests
{
    private static readonly string Shape = V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/stat-target.json");
    private static readonly string Body = "{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",", new[] { ("st_three", 3, 3, 3), ("st_four", 4, 1, 1) }.Select(c =>
        "{\"id\":\"" + c.Item1 + "\",\"oracleId\":\"" + c.Item1 + "\",\"name\":\"" + c.Item1 + "\",\"manaCost\":\"{" + c.Item4 + "}\",\"types\":[\"Creature\"],\"power\":" + c.Item2 + ",\"toughness\":" + c.Item3 + ",\"abilities\":[]}")) + "]}";
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Body).All.Concat(DslLoader.LoadFromJson(System.IO.File.ReadAllText(Shape)).All)) { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; }
        foreach (var d in B1ProtectionTests.Db().All) all.TryAdd(d.Id, d);
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Board(params (int, string)[] perms) { var e = BoardOn(Db(), 61, new[] { 0, 0 }, perms, new[] { "st_four" }); ActivatedAbilityTests.NextMain(e, 0); return e; } // no summoning sickness
    private static bool Offered(GameEngine eng, int id) => ((PriorityActionRequest)eng.Pending!).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == id);
    private static AbilityTargetsRequest Begin(GameEngine eng, int id)
    {
        var p = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.ActivateAbility, id)));
        return (AbilityTargetsRequest)eng.Pending!;
    }

    /// <summary>Intrepid Hero: "{T}: Destroy target creature with power 4 or greater" (115.1, 602.2b). Power is read as it is now (613.4): a 3/3 with a +1/+1 counter fits. It is read again as the ability
    /// resolves (608.2b): without its counter the creature lives.</summary>
    [MtgTest] public static void Test_StatTarget_Power()
    {
        var eng = Board((0, "intrepid_hero"), (1, "st_three")); int hero = One(eng, "intrepid_hero", 0), three = One(eng, "st_three", 1);
        Assert.True(!Offered(eng, hero), "a 3/3 doesn't fit, so there is nothing to offer");
        eng.TestSetCounters(three, 1); int four = Put(eng, 0, "st_four"); PassTo(eng, 0); Assert.True(Offered(eng, hero), "4/4 with its counter");
        var ask = Begin(eng, hero); Assert.Equal(string.Join(",", new[] { three, four }.Order()), string.Join(",", ask.Options.Select(o => o.Id).Order()), "both with power 4, and not the Hero");
        Assert.True(!eng.SubmitDecision(new AbilityTargetsResponse(ask.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, hero)))).Ok, "the Hero itself has power 1");
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(ask.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, three)))));
        eng.TestSetCounters(three, 0); TestHelpers.ResolveAll(eng);
        Assert.Equal(SpellOutcome.Fizzle, eng.Log.OfType<SpellResolvedEvent>().Last().Outcome, "608.2b: it has power 3 now"); Assert.True(OnBf(eng, three), "it lives");
        ActivatedAbilityTests.NextMain(eng, 0); Begin(eng, hero);
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, four))))); TestHelpers.ResolveAll(eng);
        Assert.True(!OnBf(eng, four), "destroyed"); CostModifierTests.Finish(eng);
    }

    /// <summary>Toughness (Errant Doomsayers, 2 or less) and mana value (Law-Rune Enforcer, 2 or more): each by its own number.</summary>
    [MtgTest] public static void Test_StatTarget_ToughnessAndManaValue()
    {
        var eng = Board((0, "errant_doomsayers"), (0, "law_rune_enforcer"), (1, "st_three"), (1, "st_four"), (0, "plateau")); int three = One(eng, "st_three", 1), four = One(eng, "st_four", 1);
        var ids = Begin(eng, One(eng, "errant_doomsayers", 0)).Options.Select(o => o.Id).ToList(); Assert.True(ids.Contains(four) && !ids.Contains(three), "toughness 1, and not 3");
        Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 0)));
        ids = Begin(eng, One(eng, "law_rune_enforcer", 0)).Options.Select(o => o.Id).ToList(); Assert.True(ids.Contains(three) && !ids.Contains(four), "mana value 3, and not 1");
    }

    /// <summary>Whole cards through check-card, which uses the ability; without the repair each of them fails there by name.</summary>
    [MtgTest] public static void Test_StatTarget_CheckCard()
    {
        string json = System.IO.File.ReadAllText(Shape), ok = CheckCard.RunJson(json);
        Assert.Equal(6, ok.Split("\"outcome\": \"pass\"").Length - 1, ok); Assert.Equal(6, ok.Split("used on a creature that fits").Length - 1, ok);
        GameEngine.TestQualityWithoutStats = true;
        try { string no = CheckCard.RunJson(json); Assert.Equal(6, no.Split("\"outcome\": \"fail\"").Length - 1, no); }
        finally { GameEngine.TestQualityWithoutStats = false; }
    }
}
