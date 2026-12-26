using System;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.31 (ruling 767b7d2, compiler finding 2 of 9692efe): both "did not enter" results were checker bugs. Force of Savagery
/// (8/0) enters and dies to 704.5f: the smoke stage now accepts "entered, then left by a state-based action". Kongming (legendary,
/// "other creatures you control get +1/+1"): the static probe's second copy died to the legend rule (704.5j); a legendary card's
/// buddy is now a grizzly. Cards written from their Oracle text.</summary>
public static class CheckerFindingTests
{
    internal const string ForceOfSavagery = "{\"id\":\"force_of_savagery\",\"oracleId\":\"force_of_savagery\",\"name\":\"Force of Savagery\",\"text\":\"Trample\",\"manaCost\":\"{2}{G}\",\"types\":[\"Creature\"],\"subtypes\":[\"Elemental\"],\"power\":8,\"toughness\":0,\"keywords\":[\"trample\"],\"abilities\":[]}";
    internal const string Kongming = "{\"id\":\"kongming_sleeping_dragon\",\"oracleId\":\"kongming_sleeping_dragon\",\"name\":\"Kongming, Sleeping Dragon\",\"manaCost\":\"{2}{W}{W}\",\"supertypes\":[\"Legendary\"],\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Advisor\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"affected\":{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"other\":true,\"types\":[\"Creature\"]},\"duration\":\"indefinite\"}]}";

    [MtgTest]
    public static void Test_Checker_ForceOfSavagery_And_Kongming_Pass()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson("{\"schemaVersion\":\"0.24\",\"cards\":[" + ForceOfSavagery + "," + Kongming + "]}"));
        var res = doc.RootElement.GetProperty("results").EnumerateArray().ToDictionary(r => r.GetProperty("card").GetString()!, r => (r.GetProperty("outcome").GetString(), r.GetProperty("reason").GetString()));
        Assert.Equal("pass", res["force_of_savagery"].Item1, res["force_of_savagery"].Item2 ?? "");
        Assert.Contains(res["force_of_savagery"].Item2 ?? "", "704.5f");
        Assert.Equal("pass", res["kongming_sleeping_dragon"].Item1, res["kongming_sleeping_dragon"].Item2 ?? "");
        Assert.Contains(res["kongming_sleeping_dragon"].Item2 ?? "", "buddy: a grizzly");
    }

    /// <summary>Two faults of the checker only (reviews 8e6059a and 5305ba7): "whenever a land an opponent controls enters" (Shattered Angel's trigger) got its land on the wrong
    /// side, and "a Dwarf you control deals combat damage to a player" (Thorin, Company's Leader) never saw an attack get through when its probe was another card of the file.</summary>
    [MtgTest]
    public static void Test_Checker_OpponentsLand_AndDamageToAPlayer_Pass()
    {
        string C(string id, string more, string on, string source) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{3}{W}{W}\",\"types\":[\"Creature\"],\"power\":3,\"toughness\":3" + more
            + (on == "" ? "" : ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + ",\"source\":{\"of\":\"permanent\"," + source + "}},\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]") + "}";
        var res = CheckCard.RunJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + C("cf_angel", ",\"keywords\":[\"flying\"]", "entersBattlefield\"", "\"controller\":\"opponent\",\"types\":[\"Land\"]")
            + "," + C("cf_leader", ",\"subtypes\":[\"Dwarf\"]", "dealsDamage\",\"combat\":true,\"recipient\":{\"of\":\"player\"}", "\"controller\":\"you\",\"subtypes\":[\"Dwarf\"]") + "," + C("cf_dwarf", ",\"subtypes\":[\"Dwarf\"]", "", "").Replace("{3}{W}{W}", "{W}") + "]}");
        using var doc = System.Text.Json.JsonDocument.Parse(res);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray()) Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetRawText());
        Assert.Contains(res, "entering twice"); Assert.Contains(res, "driven with probe cf_dwarf");
    }

    /// <summary>0.3.83 (review 5225ee1, Battle-Mad Ronin): a creature that must attack was still tapped from its own attack when the blocking combat came,
    /// so the checker said it can't block. One that really can't block still fails.</summary>
    [MtgTest]
    public static void Test_Checker_MustAttack_StillBlocks()
    {
        string C(string id, string more) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}{R}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":["
            + "{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":2},{\"kind\":\"static\"," + more + ",\"affected\":{\"self\":true},\"duration\":\"whileSourceRemains\"}]}";
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + C("cf_must", "\"static\":\"attacksIfAble\"") + "," + C("cf_cant", "\"static\":\"grantKeyword\",\"keyword\":\"cant_block\"") + "]}"));
        var res = doc.RootElement.GetProperty("results").EnumerateArray().ToDictionary(r => r.GetProperty("card").GetString()!, r => (r.GetProperty("outcome").GetString(), r.GetProperty("reason").GetString()));
        Assert.Equal("pass", res["cf_must"].Item1, res["cf_must"].Item2 ?? "");
        Assert.True(res["cf_cant"].Item1 != "pass", "a creature that can't block still fails"); Assert.Contains(res["cf_cant"].Item2 ?? "", "cannot block");
    }
}
