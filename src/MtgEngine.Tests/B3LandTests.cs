using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 card batch 3, land conditions (ruling ENGINE-2026-12-12-72e517c-batch3, walkthrough 2026-12-12-batch3 §2.2, §3.5):
/// "unless you have two or more opponents" (Spectator Seating) and "activate only if you control five or more lands" on a mana
/// ability (Temple of the False God; 602.5, 605.3, INT-34). Every scenario ends with ValidateState and replay-from-log equality.</summary>
public static class B3LandTests
{
    private const string V = B3ManaTests.V;
    internal static readonly string Temple = B3ManaTests.Card("b3_temple", "\"Land\"", "\"abilities\":[" + BCards.Act(BCards.Tap,
        B3ManaTests.AddMana(",\"color\":\"C\",\"amount\":2"),
        ",\"activateIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"]},\"atLeast\":5}") + "]", "");
    internal static readonly string Seating = B3ManaTests.Card("b3_seating", "\"Land\"", "\"abilities\":["
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},"
        + "\"duration\":\"indefinite\",\"unless\":{\"condition\":\"opponents\",\"atLeast\":2}}]", "");
    // Sunbillow Verge's shape: "{T}: Add {W}." and "{T}: Add {U}. Activate only if you control an Island or a Plains." (§3.5).
    internal static readonly string Verge = B3ManaTests.Card("b3_verge", "\"Land\"", "\"abilities\":[" + BCards.Act(BCards.Tap, B3ManaTests.AddMana(",\"color\":\"W\""))
        + "," + BCards.Act(BCards.Tap, B3ManaTests.AddMana(",\"color\":\"U\""),
        ",\"activateIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"anySubtypes\":[\"Island\",\"Plains\"]}}") + "]", "");
    // A non-basic Plains (a Plains without the Basic supertype, 205.4c): the condition reads subtypes, not basics.
    internal static readonly string Snowfield = B3ManaTests.Card("b3_snowfield", "\"Land\"", "\"subtypes\":[\"Plains\"],\"abilities\":[]", "");
    internal static readonly string[] All = { Temple, Seating, Verge, Snowfield };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3ManaTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Game(int players, ulong seed, string special)
    {
        var decks = new List<List<string>> { TestHelpers.Deck(("plains", 16), (special, 6)) };
        for (int p = 1; p < players; p++) decks.Add(TestHelpers.Deck(("plains", 22)));
        var eng = TestHelpers.NewGame(decks, seed, Db());
        TestHelpers.KeepAllMulligans(eng);
        return eng;
    }
    private static IEnumerable<GameObject> Mine(GameEngine eng, string def)
        => eng.State.Battlefield.Select(x => eng.State.Objects[x]).Where(o => o.ControllerIndex == 0 && o.DefinitionId == def);
    private static int Lands(GameEngine eng) => eng.State.Battlefield.Count(x => eng.State.Objects[x].ControllerIndex == 0);
    private static PriorityActionRequest Prio(GameEngine eng) { TestHelpers.AutoHandleNonPriority(eng); return (PriorityActionRequest)eng.Pending!; }

    /// <summary>Player 0's next main phase with <paramref name="def"/> in hand, played as the land drop.</summary>
    private static GameObject PlaySpecial(GameEngine eng, string def)
    {
        TestHelpers.DrawUntilHas(eng, 0, def);
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        TestHelpers.GoToMainFor(eng, 0);
        int h = TestHelpers.HandCardOf(eng, 0, def);
        TestHelpers.PlayLand(eng, 0, h);
        return Mine(eng, def).OrderBy(o => o.Id).Last();
    }

    // ---------------------------------------------------------------- Temple of the False God (§3.5)
    /// <summary>Rule 8 ablation (TestActivateIfIgnored): the condition ignored, the Temple is offered with four lands, shown failing.</summary>
    [MtgTest]
    public static void Test_B3_Temple_Ablation_ConditionIgnored()
    {
        GameEngine.TestActivateIfIgnored = true;
        try { B1ProtectionTests.Fails(Test_B3_Temple_FourLandsNoManaFiveLandsMana, "ablation: activateIf ignored (602.5)"); }
        finally { GameEngine.TestActivateIfIgnored = false; }
    }

    [MtgTest]
    public static void Test_B3_Temple_FourLandsNoManaFiveLandsMana()
    {
        var eng = Game(2, 8811, "b3_temple");
        var temple = PlaySpecial(eng, "b3_temple");
        bool sawUnder = false, sawFive = false;
        for (int turn = 0; turn < 30 && !sawFive; turn++)
        {
            int lands = Lands(eng);
            var pr = Prio(eng);
            var offer = pr.Available.FirstOrDefault(a => a.CardObjectId == temple.Id && a.Type is PriorityActionType.ActivateAbility or PriorityActionType.ActivateManaAbility);
            bool tapped = eng.State.Objects[temple.Id].Tapped;
            if (!tapped && lands < 5)
            {
                sawUnder = true;
                Assert.True(offer == null, $"with {lands} lands the Temple's mana ability is not offered (602.5)");
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, temple.Id, 0));
                Assert.False(r.Ok, "activating it anyway is a rejection (I15)");
                Assert.True(r.Rejection!.Reason.Contains("condition"), "the rejection names the condition: " + r.Rejection.Reason);
            }
            else if (!tapped)
            {
                sawFive = true;
                Assert.True(offer != null, $"with {lands} lands the Temple's mana ability is offered");
                int c0 = eng.State.Players[0].Mana.Colorless;
                LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, offer!.Type, temple.Id, offer.AbilityIndex)));
                Assert.Equal(c0 + 2, eng.State.Players[0].Mana.Colorless, "{C}{C} added");
                break;
            }
            int t = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
            TestHelpers.GoToMainFor(eng, 0);
            var land = Prio(eng).Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand);
            if (land != null) TestHelpers.PlayLand(eng, 0, land.CardObjectId);
        }
        Assert.True(sawUnder && sawFive, $"setup: saw the Temple under five lands ({sawUnder}) and at five ({sawFive})");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_Temple_PaysOnlyAtFiveWhilePaying()
    {
        // The mana-source offer while paying (601.2g) obeys the same condition: under five lands the Temple is not among them.
        var eng = Game(2, 8812, "b3_temple");
        var temple = PlaySpecial(eng, "b3_temple");
        Assert.True(Lands(eng) < 5, "setup: fewer than five lands");
        Assert.False(eng.ManaSourceOffersForTest(0).Any(a => a.CardObjectId == temple.Id), "under five lands the Temple is no mana source while paying");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- Sunbillow Verge (§3.5)
    private static GameEngine VergeGame(ulong seed, string other)
    {
        var eng = TestHelpers.NewGame(new List<List<string>> { TestHelpers.Deck((other, 16), ("b3_verge", 6)), TestHelpers.Deck(("plains", 22)) }, seed, Db());
        TestHelpers.KeepAllMulligans(eng);
        return eng;
    }

    [MtgTest]
    public static void Test_B3_Verge_NoIslandOrPlains_OnlyWhite()
    {
        // Two abilities stay two: the conditioned {U} ability is never folded into the plain one-colour land shape (regression:
        // an activateIf carried whole as activateIfV06 made it look unconditioned, and its {U} replaced the {W}).
        var eng = VergeGame(8815, "mountain");
        var v = PlaySpecial(eng, "b3_verge");
        Assert.False(Mine(eng, "plains").Any() || Mine(eng, "b3_snowfield").Any(), "setup: no Island or Plains");
        var w = Prio(eng).Available.Where(a => a.CardObjectId == v.Id && a.Type is PriorityActionType.ActivateAbility or PriorityActionType.ActivateManaAbility).ToList();
        Assert.True(w.Count == 1, $"only the {{W}} ability is offered (602.5): {w.Count} offers");
        int w0 = eng.State.Players[0].Mana.White;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, w[0].Type, v.Id, w[0].AbilityIndex)));
        Assert.Equal(w0 + 1, eng.State.Players[0].Mana.White, "{W} added");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_Verge_NonBasicPlains_BlueOffered()
    {
        var eng = VergeGame(8816, "b3_snowfield");
        TestHelpers.DrawUntilHas(eng, 0, "b3_snowfield");
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "b3_snowfield"));
        Assert.True(Mine(eng, "b3_snowfield").Any(), "setup: a non-basic Plains");
        var v = PlaySpecial(eng, "b3_verge");
        var u = Prio(eng).Available.Where(a => a.CardObjectId == v.Id && a.Type is PriorityActionType.ActivateAbility or PriorityActionType.ActivateManaAbility).ToList();
        Assert.True(u.Count == 2, $"with a Plains both abilities are offered: {u.Count} offers");
        var blue = u.Single(a => a.Type == PriorityActionType.ActivateAbility); // the {W} is the plain land mana (Produces); the {U} an activated ability
        int u0 = eng.State.Players[0].Mana.Blue;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, blue.Type, v.Id, blue.AbilityIndex)));
        Assert.Equal(u0 + 1, eng.State.Players[0].Mana.Blue, "{U} added");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- Spectator Seating (§2.2)
    [MtgTest]
    public static void Test_B3_Seating_OneOpponentEntersTapped()
    {
        var eng = Game(2, 8813, "b3_seating");
        var s = PlaySpecial(eng, "b3_seating");
        Assert.True(eng.State.Objects[s.Id].Tapped, "one opponent: it enters tapped");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_Seating_TwoOpponentsUntapped()
    {
        var eng = Game(3, 8814, "b3_seating");
        var s = PlaySpecial(eng, "b3_seating");
        Assert.False(eng.State.Objects[s.Id].Tapped, "two opponents: it enters untapped");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_Seating_OpponentLeftCountsNow()
    {
        foreach (bool ablate in new[] { false, true })
        {
            ReplacementEngine.TestOpponentsCountStarting = ablate;
            try
            {
                var eng = Game(3, 8815, "b3_seating");
                TestHelpers.DrawUntilHas(eng, 0, "b3_seating");
                eng.LeavePlayer(2);
                Assert.False(eng.State.Players[2].IsAlive, "setup: player 2 left");
                var s = PlaySpecial(eng, "b3_seating");
                if (!ablate)
                {
                    Assert.True(eng.State.Objects[s.Id].Tapped, "one opponent left in the game: it enters tapped (800.4a: a player who left is no opponent)");
                    CostModifierTests.Finish(eng);
                }
                else Assert.False(eng.State.Objects[s.Id].Tapped, "ablation: counting the starting players untaps it (what the test catches)");
            }
            finally { ReplacementEngine.TestOpponentsCountStarting = false; }
        }
    }
}
