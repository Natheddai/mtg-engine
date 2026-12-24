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
}
