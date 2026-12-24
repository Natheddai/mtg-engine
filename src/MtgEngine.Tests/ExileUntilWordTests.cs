using System; using System.Linq; using System.Text.Json; using MtgEngine;
namespace MtgEngine.Tests;
/// <summary>PR 44 review, R1: a word for a target (V06Tables.Shorthands) must not change a card that names the same target in "exile ... until ~ leaves the battlefield" (610.3).</summary>
public static class ExileUntilWordTests
{
    private static string Card(string id, string target) => "{\"schemaVersion\":\"0.44\",\"cards\":[{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}{W}{W}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"moveZone\",\"destination\":\"exile\",\"until\":\"sourceLeaves\",\"target\":" + target + "}]}]}]}";
    [MtgTest] public static void Test_ExileUntil_ATargetThatHasAWord_LoadsAndPlays()
    {
        // Banisher Priest, Fairgrounds Warden, Trapjaw Tyrant and Stasis Snare say the first one
        string[] own = { "{\"of\":\"permanent\",\"controller\":\"opponent\",\"types\":[\"Creature\"],\"mode\":\"target\"}" };
        var words = V06Tables.Default.Shorthands["target"].Where(w => { using var d = JsonDocument.Parse(w.Value); return V06Tables.IsExileUntilTargetShape(d.RootElement); }).Select(w => w.Value);
        int n = 0;
        foreach (string t in own.Concat(words).Distinct())
        {
            string json = Card("eu_" + n, t); using var doc = JsonDocument.Parse(json);
            bool says = V06Checker.Check(doc.RootElement.GetProperty("cards")[0], minor: 44).Supported; var d = DslLoader.LoadFromJson(json).All.First();
            Assert.Equal(says, d.Supported, t + ": the checker and the loader agree: " + d.UnsupportedReason);
            if (n++ == 0) Assert.True(d.Supported, t);
            if (d.Supported) Assert.True(CheckCard.RunJson(json).Contains("\"pass\"", StringComparison.Ordinal), t + ": check-card passes");
        }
        Assert.True(n > 3, "words read: " + n);
    }
}
