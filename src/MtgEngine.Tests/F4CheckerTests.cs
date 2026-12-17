namespace MtgEngine.Tests;

/// <summary>0.3.41 (F4 of c00d5f5; review bb8ae06 Q1): the checker's smoke deck for a card whose self trigger has an intervening-if
/// `controls` permanent stocks two of it, and the smoke casts it with its colours paid. Loyal Squire ("if you control a Bear")
/// moves fail → pass; no other checker verdict over src/cards.json and the four vendored decks moves (stated in the report).</summary>
public static class F4CheckerTests
{
    private static string Squire()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(V06GridTests.RepoFile("src/cards.json")));
        var card = doc.RootElement.GetProperty("cards").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "loyal_squire");
        return "{\"schemaVersion\":\"" + doc.RootElement.GetProperty("schemaVersion").GetString() + "\",\"cards\":[" + card.GetRawText() + "]}";
    }

    private static (string outcome, string reason) Result(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results").EnumerateArray().Single(x => x.GetProperty("card").GetString() == "loyal_squire");
        return (r.GetProperty("outcome").GetString()!, r.GetProperty("reason").GetString() ?? "");
    }

    [MtgTest]
    public static void Test_F4_Checker_LoyalSquire_StocksItsBear()
    {
        Assert.True(CheckCard.IfControlsNeeds(TestHelpers.Cards().Get("loyal_squire")).SequenceEqual(new[] { "grizzly" }), "the named permanent");
        var r = Result(Squire());
        Assert.Equal("pass", r.outcome, r.reason);
    }

    /// <summary>Ablation: the 0.3.40 smoke deck (no Bear stocked): Loyal Squire fails as before ("DrawUntilHas(grizzly)").</summary>
    [MtgTest]
    public static void Test_F4_Ablation_NoBearStocked_Fails()
    {
        CheckCard.TestF4Ablation = 1;
        try
        {
            var r = Result(Squire());
            Assert.Equal("fail", r.outcome, "ablation: no Bear in the smoke deck");
            Assert.Contains(r.reason, "DrawUntilHas(grizzly)");
        }
        finally { CheckCard.TestF4Ablation = 0; }
    }
}
