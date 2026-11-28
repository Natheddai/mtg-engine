using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice J part 2 (ruling a47c668): checker smoke mana (J item 4).</summary>
public static class JTests
{
    private static string Creature(string id, string cost, int p = 2, int t = 2)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost
           + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + "}";
    private static string Typed(string id, string cost, string type)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]}";
    private static string Draw(string id, string cost, string type)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type
           + "\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"count\":1}]}}";
    private static string Doc(string card) => "{\"schemaVersion\":\"0.15\",\"cards\":[" + card + "]}";

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    /// <summary>J item 4: the shapes that failed with "Cast mana failed" under checker 0.3.16 (multicolour, five colours, {C},
    /// 7+ generic, each card kind) now pass: the stage stocks every pip colour and ramps to the card's own cost.</summary>
    [MtgTest]
    public static void Test_J4_SmokeMana_CostShapesPass()
    {
        var cards = new (string Id, string Json)[]
        {
            ("j_boros", Creature("j_boros", "{1}{R}{W}")),
            ("j_wubrg", Creature("j_wubrg", "{W}{U}{B}{R}{G}")),
            ("j_big", Creature("j_big", "{6}{G}{G}", 6, 6)),
            ("j_ten", Creature("j_ten", "{8}{U}{U}", 8, 8)),
            ("j_pairs", Creature("j_pairs", "{W}{W}{U}{U}{B}{B}")),
            ("j_wastes", Creature("j_wastes", "{2}{C}{C}")),
            ("j_grixis", Draw("j_grixis", "{2}{U}{B}{R}", "Sorcery")),
            ("j_izzet", Draw("j_izzet", "{U}{R}", "Instant")),
            ("j_rock", Typed("j_rock", "{9}", "Artifact")),
            ("j_gw", Typed("j_gw", "{2}{G}{W}", "Enchantment")),
        };
        foreach (var (id, json) in cards)
        {
            string o = OutcomeOf(CheckCard.RunJson(Doc(json)), id);
            Assert.True(o.StartsWith("pass|"), id + ": " + o);
        }
    }

    /// <summary>J item 4: a one-colour cost stocks exactly the old single basic, so every card that passed under 0.3.16 runs
    /// the same deck (same log); a split cost stocks every pip colour, at least 3 lands each, and keeps the deck size.</summary>
    [MtgTest]
    public static void Test_J4_SmokeMana_LandMix()
    {
        var one = CheckCard.Lands(ManaCost.Parse("{4}{G}{G}"), 20);
        Assert.Equal(1, one.Length);
        Assert.Equal(("forest", 20), one[0]);
        Assert.Equal(("forest", 16), CheckCard.Lands(ManaCost.Parse("{7}"), 16)[0]);
        var five = CheckCard.Lands(ManaCost.Parse("{W}{U}{B}{R}{G}"), 20);
        Assert.Equal(5, five.Length);
        Assert.Equal(20, five.Sum(x => x.Item2));
        Assert.True(five.All(x => x.Item2 >= 3), "every colour >= 3");
        var wastes = CheckCard.Lands(ManaCost.Parse("{2}{C}{C}"), 20);
        Assert.True(wastes.Any(x => x.Item1 == "wastes"), "{C} stocks Wastes");
        Assert.Equal(20, wastes.Sum(x => x.Item2));
        var tight = CheckCard.Lands(ManaCost.Parse("{W}{U}{B}{R}{G}"), 12);
        Assert.Equal(15, tight.Sum(x => x.Item2)); // 5 colours x 3 minimum beats a 12-land budget; the minimum wins
    }
}
