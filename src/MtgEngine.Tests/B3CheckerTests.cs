using System;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 batch 3 checker fixes (ruling ENGINE-2026-12-12-72e517c-batch3 §7, extra ruling 41a321a-double-strike K5).
/// Cards written from their Oracle text.</summary>
public static class B3CheckerTests
{
    const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    const string AnyColor = "{\"node\":\"addMana\",\"color\":\"W\",\"orColors\":[\"U\",\"B\",\"R\",\"G\"],\"target\":" + You + "}";

    /// <summary>Chromatic Star: "{1}, {T}, Sacrifice this artifact: Add one mana of any color." and "When this artifact is put into a
    /// graveyard from the battlefield, draw a card."</summary>
    internal const string ChromaticStar = "{\"id\":\"chromatic_star\",\"oracleId\":\"chromatic_star\",\"name\":\"Chromatic Star\",\"text\":\"{1}, {T}, Sacrifice this artifact: Add one mana of any color.\\nWhen this artifact is put into a graveyard from the battlefield, draw a card.\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
        + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[" + AnyColor + "]},"
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}]}";

    /// <summary>Lotus Petal: "{T}, Sacrifice this artifact: Add one mana of any color."</summary>
    internal const string LotusPetal = "{\"id\":\"lotus_petal\",\"oracleId\":\"lotus_petal\",\"name\":\"Lotus Petal\",\"text\":\"{T}, Sacrifice this artifact: Add one mana of any color.\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"],"
        + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[" + AnyColor + "]}]}";

    static (string outcome, string reason) Result(string json, string card)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results").EnumerateArray().Single(x => x.GetProperty("card").GetString() == card);
        return (r.GetProperty("outcome").GetString()!, r.GetProperty("reason").GetString() ?? "");
    }

    static string File(params string[] cards) => "{\"schemaVersion\":\"0.26\",\"cards\":[" + string.Join(",", cards) + "]}";

    /// <summary>K5: the smoke answers the colour choice of a mana ability, then checks the mana was added. Chromatic Star's
    /// sacrifice cost queues its graveyard trigger before the colour is chosen (605.3a, 603.3), which is why ResolveAll met the open
    /// request; Lotus Petal had no trigger, so the open request went unnoticed. Ablation (leave the choice open): Chromatic Star
    /// fails as at 0.3.37, and Lotus Petal now fails on the mana check instead of passing.</summary>
    [MtgTest]
    public static void Test_B3_Checker_ChromaticStar_ManaChoiceAnswered_K5()
    {
        var star = Result(File(ChromaticStar), "chromatic_star");
        Assert.Equal("pass", star.outcome, star.reason);
        var petal = Result(File(LotusPetal), "lotus_petal");
        Assert.Equal("pass", petal.outcome, petal.reason);
        CheckCard.TestSkipManaChoiceAnswer = true;
        try
        {
            var s2 = Result(File(ChromaticStar), "chromatic_star");
            Assert.Equal("fail", s2.outcome, "ablation: Chromatic Star must get stuck again");
            Assert.Contains(s2.reason, "ResolveAll stuck on ManaChoiceRequest");
            var p2 = Result(File(LotusPetal), "lotus_petal");
            Assert.Equal("fail", p2.outcome, "ablation: Lotus Petal's missing mana must be caught");
            Assert.Contains(p2.reason, "without adding mana");
        }
        finally { CheckCard.TestSkipManaChoiceAnswer = false; }
    }

    // ---------------------------------------------------------------- §7.1 smoke fixes (R-5, K3)
    const string Self = "{\"self\":true}";
    const string Draw = "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
    const string Gain = "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}";
    static string Creature(string id, string cost, int p, int t, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\"],"
           + "\"power\":" + p + ",\"toughness\":" + t + extra + "}";
    static string Trig(string trigger, string effect) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effect + "]}";

    /// <summary>Sejiri Merfolk: {1}{U}, 2/1: "As long as you control a Plains, Sejiri Merfolk has first strike and lifelink."</summary>
    internal static readonly string Sejiri = Creature("b3_sejiri", "{1}{U}", 2, 1, ",\"abilities\":["
        + "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"first_strike\",\"affected\":" + Self + ",\"duration\":\"asLongAs\",\"while\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Plains\"]}}},"
        + "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"lifelink\",\"affected\":" + Self + ",\"duration\":\"asLongAs\",\"while\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Plains\"]}}}]");
    /// <summary>A menace creature with "whenever this becomes blocked, draw a card" (702.111b: two blockers or none).</summary>
    internal static readonly string Brute = Creature("b3_brute", "{2}{R}", 3, 3, ",\"keywords\":[\"menace\"],\"abilities\":[" + Trig("{\"on\":\"becomesBlocked\",\"source\":" + Self + "}", Draw) + "]");
    /// <summary>"Whenever this creature becomes tapped, you gain 1 life."</summary>
    internal static readonly string Tapper = Creature("b3_tapper", "{1}{W}", 2, 2, ",\"abilities\":[" + Trig("{\"on\":\"becomesTapped\",\"source\":" + Self + "}", Gain) + "]");
    /// <summary>"Whenever this creature becomes the target of a spell or ability an opponent controls, draw a card."</summary>
    internal static readonly string Watched = Creature("b3_watched", "{1}{U}", 1, 3, ",\"abilities\":[" + Trig("{\"on\":\"becomesTarget\",\"source\":" + Self + ",\"by\":{\"controller\":\"opponent\"}}", Draw) + "]");
    /// <summary>"Whenever a creature you control becomes tapped, you gain 1 life." (a watcher)</summary>
    internal static readonly string Herald = Creature("b3_herald", "{2}{W}", 1, 4, ",\"abilities\":[" + Trig("{\"on\":\"becomesTapped\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}", Gain) + "]");

    /// <summary>§7.1 (R-5): Sejiri Merfolk's Plains gate is met by a Plains the smoke stocks and plays (the deck's lands are Islands);
    /// ablation GateBasic: it fails its self-static check, as at 0.3.37.</summary>
    [MtgTest]
    public static void Test_B3_Checker_BasicGate_StockedAndPlayed()
    {
        var r = Result(File(Sejiri), "b3_sejiri");
        Assert.Equal("pass", r.outcome, r.reason);
        CheckCard.TestB3GateBasicAblation = CheckCard.B3CheckerAblation.GateBasic;
        try { Assert.Equal("fail", Result(File(Sejiri), "b3_sejiri").outcome, "ablation: no Plains, the static never applies"); }
        finally { CheckCard.TestB3GateBasicAblation = CheckCard.B3CheckerAblation.None; }
    }

    /// <summary>§7.1 (702.111b): a menace attacker is blocked by two creatures; ablation OneBlocker: one blocker, refused.</summary>
    [MtgTest]
    public static void Test_B3_Checker_MenaceBlockedByTwo()
    {
        var r = Result(File(Brute), "b3_brute");
        Assert.Equal("pass", r.outcome, r.reason);
        CheckCard.TestB3MenaceAblation = CheckCard.B3MenaceAblation.OneBlocker;
        try { Assert.Equal("fail", Result(File(Brute), "b3_brute").outcome, "ablation: one blocker for a menace attacker"); }
        finally { CheckCard.TestB3MenaceAblation = CheckCard.B3MenaceAblation.None; }
    }

    /// <summary>§7.1 (K3): a self becomesTapped trigger (the creature attacks), a self becomesTarget trigger (an opponent's helper
    /// instant targets it) and a watcher becomesTapped trigger (attacking probes) are each put on the stack and resolved.</summary>
    [MtgTest]
    public static void Test_B3_Checker_TappedAndTargetTriggersDriven()
    {
        foreach (var (card, id) in new[] { (Tapper, "b3_tapper"), (Watched, "b3_watched"), (Herald, "b3_herald") })
        {
            var r = Result(File(card), id);
            Assert.Equal("pass", r.outcome, id + ": " + r.reason);
        }
    }
}
