using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Edge cases from the spec (each also cites its CR).
using System.Collections.Immutable;

namespace MtgEngine.Tests;

public static class EdgeCaseTests
{
    [MtgTest]
    public static void Test_Edge_104_704_DrawEmpty_ThenLosesAtSBA()
    {
        // Drawing from an empty library loses at the NEXT SBA check (704.5b), not instantly.
        var tiny = new List<string> { "forest", "forest", "forest", "forest", "forest", "forest", "forest" };
        var eng = TestHelpers.NewGame(new List<List<string>> { new List<string>(tiny), new List<string>(tiny) }, seed: 91);
        TestHelpers.KeepAllMulligans(eng);
        // P0 turn 1 skips draw; P1 turn 2 draws from empty (must reach Draw/Main1, not just Upkeep).
        TestHelpers.PassUntil(eng, e => e.State.IsGameOver || (e.State.TurnNumber == 2 && e.State.Step == TurnStep.Main1));
        Assert.True(eng.State.Players[1].HasLost, "empty draw must lose at SBA");
        Assert.True(eng.Log.Any(e => e is PlayerLostEvent pl && pl.Reason.Contains("704.5b")), "loss reason cites 704.5b");
    }

    [MtgTest]
    public static void Test_Edge_601_608_Counterspell_RespondsToSpell()
    {
        // Counterspell responding to a spell: cancel targets a spell on the stack (601 + 608).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
            TestHelpers.Deck(("island", 8), ("cancel", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 92);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        // P0 grizzly on own main.
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int g = TestHelpers.HandCardOf(eng, 0, "grizzly");
        Assert.True(g >= 0, "P0 holds grizzly");
        TestHelpers.Cast(eng, 0, g);
        Assert.Equal(1, eng.State.Stack.Length);
        // P1 responds with cancel (instant speed, any priority).
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        // Ensure P1 has mana: ramp islands (play + tap) on their next priority.
        // P1 priority is next after P0 cast; tap now via available actions when their turn comes.
        // For immediacy, use PlayLandThenTapAll when P1 gets priority (stack has grizzly, so no land play, but tap works).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        TestHelpers.TapAllLands(eng, 1);
        int c = TestHelpers.HandCardOf(eng, 1, "cancel");
        Assert.True(c >= 0, "P1 holds cancel");
        int spellId = eng.State.Stack[^1].StackId;
        TestHelpers.Cast(eng, 1, c, spellId);
        Assert.Equal(2, eng.State.Stack.Length);
        TestHelpers.ResolveAll(eng);
        // Grizzly countered: never entered.
        bool entered = eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == "grizzly");
        Assert.False(entered, "countered spell must not enter");
    }

    [MtgTest]
    public static void Test_Edge_608_Fizzle_IllegalTargets()
    {
        // Covered in RuleTests 608.2b; edge asserts fizzle goes to graveyard with no effect.
        RuleTests_PriorityStack.Test_608_2b_Fizzle_AllTargetsIllegal_NoEffect();
    }

    [MtgTest]
    public static void Test_Edge_106_ManaEmpties_BetweenSteps()
    {
        RuleTests_Mana.Test_106_4_ManaEmpties_OnStepChange();
    }

    [MtgTest]
    public static void Test_Edge_800_LeaveMidTurn_HoldingPriority()
    {
        RuleTests_Players.Test_800_Leaving_HoldingPriority_PassesOn();
    }

    [MtgTest]
    public static void Test_Edge_800_LeaveMidTurn_ActivePlayer()
    {
        RuleTests_Players.Test_800_Leaving_ActivePlayerMidTurn_NextTurnStarts();
    }

    [MtgTest]
    public static void Test_Edge_603_APNAP_SimultaneousTriggers()
    {
        RuleTests_Triggers.Test_603_3b_APNAP_SimultaneousTriggers_OrderedByController();
    }

    [MtgTest]
    public static void Test_Edge_400_ObjectIdentity_AfterZoneMoves()
    {
        RuleTests_Zones.Test_400_7_ZoneChange_NewIdentity_HandToBattlefield();
        RuleTests_Zones.Test_400_7_ZoneChange_NewIdentity_StackToBattlefield();
    }

    [MtgTest]
    public static void Test_Edge_Determinism_SameSeed_SameGame()
    {
        // Same seed must yield identical game (event log + state hash).
        var decks = new List<List<string>> { TestHelpers.StandardDeck("forest"), TestHelpers.StandardDeck("forest") };
        var a = TestHelpers.NewGame(decks, seed: 99);
        TestHelpers.KeepAllMulligans(a);
        var b = TestHelpers.NewGame(decks, seed: 99);
        TestHelpers.KeepAllMulligans(b);
        Assert.Equal(GameSerialization.StateHash(a.State), GameSerialization.StateHash(b.State));
        Assert.Equal(a.Log.Count, b.Log.Count);
        for (int i = 0; i < a.Log.Count; i++)
            Assert.Equal(a.Log[i].GetType(), b.Log[i].GetType());
    }

    [MtgTest]
    public static void Test_Edge_Rejections_NeverCrash_IllegalActions()
    {
        // A battery of illegal actions must all be Rejections, never exceptions.
        var eng = TestHelpers.New2P(seed: 100);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr);
        // 1. Play a non-land as land.
        int nonLand = TestHelpers.HandCardOf(eng, 0, "grizzly");
        if (nonLand >= 0)
        {
            var r = eng.SubmitDecision(new PriorityActionResponse(pr!.RequestId, 0, PriorityActionType.PlayLand, nonLand));
            Assert.False(r.Ok, "non-land as land must be rejected");
        }
        // 2. Cast with wrong player index.
        var pr2 = eng.Pending as PriorityActionRequest;
        if (pr2 != null && TestHelpers.HandCardOf(eng, 1, "grizzly") >= 0)
        {
            int g1 = TestHelpers.HandCardOf(eng, 1, "grizzly");
            var r = eng.SubmitDecision(new PriorityActionResponse(pr2.RequestId, 0, PriorityActionType.CastSpell, g1));
            Assert.False(r.Ok, "other player's card must be rejected");
        }
        // 3. Stale request id.
        var stale = eng.SubmitDecision(new PriorityActionResponse(999999, 0, PriorityActionType.Pass));
        Assert.False(stale.Ok, "stale id must be rejected");
        Assert.Contains(stale.Rejection!.Reason, "Stale");
    }
}
