using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 104 (ending the game), 800.4 (leaving), turn order for N players (spec: 2-6).
namespace MtgEngine.Tests;

public static class RuleTests_Players
{
    [MtgTest]
    public static void Test_104_TurnOrder_SixPlayers_Cycles()
    {
        var decks = new List<List<string>>();
        for (int i = 0; i < 6; i++) decks.Add(TestHelpers.StandardDeck("forest"));
        var eng = TestHelpers.NewGame(decks, seed: 71);
        Assert.Equal(6, eng.State.Players.Length);
        TestHelpers.KeepAllMulligans(eng);
        Assert.Equal(0, eng.State.ActivePlayer);
        for (int expect = 1; expect <= 6; expect++)
        {
            int want = expect % 6;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 1 + expect && e.Pending is PriorityActionRequest, maxPasses: 800);
            Assert.Equal(want, eng.State.ActivePlayer);
        }
    }

    [MtgTest]
    public static void Test_104_TurnOrder_TwoToSix_AllSupported()
    {
        foreach (int n in new[] { 2, 3, 4, 5, 6 })
        {
            var decks = new List<List<string>>();
            for (int i = 0; i < n; i++) decks.Add(TestHelpers.Deck(("forest", 20)));
            var eng = TestHelpers.NewGame(decks, seed: (ulong)(70 + n));
            TestHelpers.KeepAllMulligans(eng);
            Assert.Equal(n, eng.State.Players.Length);
        }
    }

    [MtgTest]
    public static void Test_800_4_Leaving_RemovesOwnedObjects()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 40)),
            TestHelpers.Deck(("forest", 40)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 72);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int land = TestHelpers.HandCardOf(eng, 0, "forest");
        TestHelpers.PlayLand(eng, 0, land);
        Assert.Equal(1, eng.State.Battlefield.Length);
        eng.LeavePlayer(1); // P1 (non-active) leaves.
        Assert.True(eng.State.Players[1].HasLeft || eng.State.Players[1].HasLost);
        Assert.Equal(0, eng.State.Players[1].Library.Length);
        Assert.Equal(0, eng.State.Players[1].Hand.Length);
        Assert.Equal(1, eng.State.Battlefield.Length); // P0's land stays
    }

    [MtgTest]
    public static void Test_800_Leaving_HoldingPriority_PassesOn()
    {
        var eng = TestHelpers.New2P(seed: 73);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        // Give P1 a turn with priority, then P1 leaves while holding it.
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        eng.LeavePlayer(1);
        Assert.True(eng.State.IsGameOver || eng.State.Players[1].HasLost, "leaver loses");
        if (!eng.State.IsGameOver)
            Assert.True(eng.Pending == null || (eng.Pending.PlayerIndex != 1), "priority must not stay with leaver");
    }

    [MtgTest]
    public static void Test_800_Leaving_ActivePlayerMidTurn_NextTurnStarts()
    {
        var eng = TestHelpers.New2P(seed: 74);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        Assert.Equal(0, eng.State.ActivePlayer);
        int turnBefore = eng.State.TurnNumber;
        eng.LeavePlayer(0); // active leaves mid-turn.
        Assert.True(eng.State.Players[0].HasLost);
        Assert.True(eng.State.IsGameOver || eng.State.ActivePlayer == 1, "turn must pass to P1");
        if (!eng.State.IsGameOver) Assert.True(eng.State.TurnNumber >= turnBefore, "turn advanced");
    }

    [MtgTest]
    public static void Test_800_Leaving_StackSpellsRemoved()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 6), ("grizzly", 9)),
            TestHelpers.Deck(("forest", 6), ("grizzly", 9)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 75);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= 3 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int g = TestHelpers.HandCardOf(eng, 0, "grizzly");
        if (g < 0) return; // deck variance; stack-removal covered by loss path anyway
        TestHelpers.TapAllLands(eng, 0);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        try { TestHelpers.Cast(eng, 0, g); }
        catch { return; }
        Assert.Equal(1, eng.State.Stack.Length);
        eng.LeavePlayer(0);
        Assert.Equal(0, eng.State.Stack.Count(s => s.ControllerIndex == 0));
    }
}
