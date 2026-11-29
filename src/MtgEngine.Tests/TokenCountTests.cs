using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.23 (ruling 4a1c595 part A item 4; compiler report 563b1c0 finding 1): selector field `token` is legal at position
/// effectCount, so a cost modifier can count tokens, as `costModifier.countFields` already listed and the selector code already
/// read. "This spell costs {1} less to cast for each creature token you control."</summary>
public static class TokenCountTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string DrawYou = "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
    private const string TokenRally = "{\"id\":\"t_tokrally\",\"oracleId\":\"t_tokrally\",\"name\":\"Token Rally\",\"manaCost\":\"{3}{W}\",\"types\":[\"Sorcery\"],"
        + "\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{1}\",\"per\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\",\"token\":true}}},"
        + "\"spell\":{\"targets\":\"none\",\"effects\":[" + DrawYou + "]}}";
    private const string Muster = "{\"id\":\"t_muster\",\"oracleId\":\"t_muster\",\"name\":\"Muster Test\",\"manaCost\":\"{W}\",\"types\":[\"Sorcery\"],\"abilities\":[],"
        + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":" + You + ",\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"colors\":[\"W\"]}]}}";
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.17\",\"cards\":[" + string.Join(",", cards) + "]}";

    [MtgTest]
    public static void Test_TokenCount_CostModifier_CountsCreatureTokens()
    {
        var loaded = DslLoader.LoadFromJson(Doc(TokenRally, Muster)).All.ToList();
        foreach (var d in loaded) Assert.True(d.Supported, $"{d.Id}: {d.UnsupportedReason}");
        Assert.True(loaded.First(d => d.Id == "t_tokrally").SelfCostModifier!.Per!.Token == true, "the count keeps token = true");
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in loaded) merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        var deck = TestHelpers.Deck(("plains", 20), ("t_muster", 12), ("first_blade", 4), ("t_tokrally", 4));
        var eng = TestHelpers.NewGame(new List<List<string>> { deck, TestHelpers.Deck(("plains", 30), ("grizzly", 10)) }, 9201, db);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        ManaCost Total() => Costs.SpellTotal(eng.State, db, 0, db.Get("t_tokrally"), ImmutableArray<Target>.Empty);
        Assert.Equal(ManaCost.Parse("{3}{W}"), Total(), "no tokens yet");
        TestHelpers.SetupCreature(eng, 0, "first_blade");
        Assert.Equal(ManaCost.Parse("{3}{W}"), Total(), "a nontoken creature is not counted");
        for (int i = 0; i < 2; i++)
        {
            TestHelpers.DrawUntilHas(eng, 0, "t_muster");
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_muster"));
            TestHelpers.ResolveAll(eng);
        }
        Assert.Equal(2, eng.State.Battlefield.Count(id => eng.State.Objects[id].IsToken), "two Soldier tokens");
        Assert.Equal(ManaCost.Parse("{1}{W}"), Total(), "{1} less for each of the two creature tokens");
        Assert.Equal(ManaCost.Parse("{3}{W}"), Costs.SpellTotal(eng.State, db, 1, db.Get("t_tokrally"), ImmutableArray<Target>.Empty), "\"you control\": p1 has none");
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equality");
    }

    [MtgTest]
    public static void Test_TokenCount_Manifest_TokenAtEffectCount()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var pos = doc.RootElement.GetProperty("v06").GetProperty("selector").GetProperty("fields").GetProperty("token").GetProperty("positions")
            .EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.True(pos.Contains("effectCount") && pos.Contains("triggerSource"), "token legal at effectCount and triggerSource: " + string.Join(",", pos));
        Assert.True(V06Tables.CostCountFields.Contains("token"), "costModifier.countFields lists token");
    }
}
