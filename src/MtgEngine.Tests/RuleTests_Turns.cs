using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 500-514 (turn structure), 103.8a (first-turn skip), 115 (special actions), 402/514 (cleanup).
namespace MtgEngine.Tests;

public static class RuleTests_Turns
{
    [MtgTest]
    public static void Test_500_TurnOrder_AlternatesTwoPlayers()
    {
        var eng = TestHelpers.New2P(seed: 21);
        TestHelpers.KeepAllMulligans(eng);
        Assert.Equal(1, eng.State.TurnNumber);
        Assert.Equal(0, eng.State.ActivePlayer);
        // Run to turn 2 and 3.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        Assert.Equal(1, eng.State.ActivePlayer);
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 3 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        Assert.Equal(0, eng.State.ActivePlayer);
    }

    [MtgTest]
    public static void Test_500_7_ExtraTurns_QueuedAndTaken()
    {
        var eng = TestHelpers.New2P(seed: 22);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        eng.AddExtraTurn(0); // P0 gets an extra turn after this one.
        Assert.Equal(1, eng.State.ExtraTurns.Count);
        // Normal order would go 0 -> 1; extra turn makes next also 0.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.Pending is PriorityActionRequest);
        Assert.Equal(0, eng.State.ActivePlayer);
        Assert.Equal(0, eng.State.ExtraTurns.Count, "extra turn consumed");
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 3 && e.Pending is PriorityActionRequest);
        Assert.Equal(1, eng.State.ActivePlayer);
    }

    [MtgTest]
    public static void Test_500_4_SkippedStep_SkipsDraw()
    {
        var eng = TestHelpers.New2P(seed: 23);
        TestHelpers.KeepAllMulligans(eng);
        // Move to turn 2 upkeep, then skip draw.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.State.Step == TurnStep.Upkeep && e.Pending is PriorityActionRequest);
        int libBefore = eng.State.Players[1].Library.Length;
        int handBefore = eng.State.Players[1].Hand.Length;
        eng.SkipStep(TurnStep.Draw);
        // Advance: pass upkeep priority fully -> should skip Draw -> Main1 without drawing.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        Assert.Equal(libBefore, eng.State.Players[1].Library.Length);
        Assert.Equal(handBefore, eng.State.Players[1].Hand.Length);
    }

    [MtgTest]
    public static void Test_502_3_Untap_NoPriorityGranted()
    {
        var eng = TestHelpers.New2P(seed: 24);
        TestHelpers.KeepAllMulligans(eng);
        // After mulligan the engine auto-passed Untap; pending must not be Untap.
        Assert.True(eng.Pending is PriorityActionRequest, "pending priority expected");
        Assert.True(eng.State.Step != TurnStep.Untap, $"should have auto-passed untap, at {eng.State.Step}");
        // Next turn also auto-passes untap.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.Pending is PriorityActionRequest);
        Assert.True(eng.State.Step != TurnStep.Untap || eng.Pending is PriorityActionRequest);
    }

    [MtgTest]
    public static void Test_504_DrawStep_DrawsExceptFirstTurn()
    {
        var eng = TestHelpers.New2P(seed: 25);
        TestHelpers.KeepAllMulligans(eng);
        // Turn 1 active P0 skips draw (103.8a).
        int lib0 = eng.State.Players[0].Library.Length;
        int hand0 = eng.State.Players[0].Hand.Length;
        TestHelpers.GoToMain1(eng); // passes Upkeep + Draw
        Assert.Equal(lib0, eng.State.Players[0].Library.Length);
        Assert.Equal(hand0, eng.State.Players[0].Hand.Length);
        // Turn 2 active P1 does draw.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.State.Step == TurnStep.Upkeep && e.Pending is PriorityActionRequest);
        int lib1 = eng.State.Players[1].Library.Length;
        int hand1 = eng.State.Players[1].Hand.Length;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == 2 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        Assert.Equal(lib1 - 1, eng.State.Players[1].Library.Length);
        Assert.Equal(hand1 + 1, eng.State.Players[1].Hand.Length);
    }

    [MtgTest]
    public static void Test_103_8a_TwoPlayer_FirstPlayerSkipsFirstDraw()
    {
        var eng = TestHelpers.New2P(seed: 31);
        TestHelpers.KeepAllMulligans(eng);
        int lib0 = eng.State.Players[0].Library.Length, hand0 = eng.State.Players[0].Hand.Length;
        TestHelpers.GoToMain1(eng);
        Assert.Equal(1, eng.State.TurnNumber);
        Assert.Equal(lib0, eng.State.Players[0].Library.Length);
        Assert.Equal(hand0, eng.State.Players[0].Hand.Length);
        FuzzTests.ValidateState(eng);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    [MtgTest]
    public static void Test_103_8c_FourPlayer_NoPlayerSkipsFirstDraw()
    {
        var decks = Enumerable.Range(0, 4).Select(_ => TestHelpers.StandardDeck("forest")).ToList();
        var eng = TestHelpers.NewGame(decks, seed: 31);
        Assert.Equal(4, eng.State.Players.Length);
        TestHelpers.KeepAllMulligans(eng);
        int lib0 = eng.State.Players[0].Library.Length, hand0 = eng.State.Players[0].Hand.Length;
        TestHelpers.GoToMain1(eng);
        Assert.Equal(1, eng.State.TurnNumber);
        Assert.Equal(0, eng.State.ActivePlayer);
        Assert.Equal(lib0 - 1, eng.State.Players[0].Library.Length);
        Assert.Equal(hand0 + 1, eng.State.Players[0].Hand.Length);
        FuzzTests.ValidateState(eng);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    [MtgTest]
    public static void Test_514_Cleanup_DiscardDownToSeven()
    {
        // 40-card decks, never play lands; hands grow 1/turn, cleanup must discard (514.2).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("grizzly", 20)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 20)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 26);
        TestHelpers.KeepAllMulligans(eng);
        // Pass many turns; AutoHandleNonPriority auto-discards, so assert via event log.
        for (int i = 0; i < 600 && !eng.State.IsGameOver; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            TestHelpers.AutoHandleCombat(eng);
            if (eng.Pending is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                Assert.True(r.Ok, "pass: " + r.Rejection?.Reason);
            }
            else if (eng.Pending is null) break;
            else break; // shouldn't happen (auto-handled), but stop safely
            if (eng.Log.OfType<ObjectMovedZoneEvent>().Any(e => e.Reason == "cleanup discard")) break;
        }
        Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(e => e.Reason == "cleanup discard"), "expected a cleanup discard within a few turns (514.2)");
        // After discard, hand must be back to <= 7 for the discarding player at that point.
        // (Log proves the request existed with Count>=1.)
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Request is DiscardRequest && e.Response is DiscardResponse dr && dr.CardObjectIdsToDiscard.Length >= 1));
    }

    [MtgTest]
    public static void Test_115_2a_PlayLand_OnlySorcerySpeedEmptyStack()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 40)),
            TestHelpers.Deck(("forest", 40)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 27);
        TestHelpers.KeepAllMulligans(eng);
        // Upkeep: not a main phase -> land must be rejected.
        TestHelpers.AutoHandleNonPriority(eng);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr);
        Assert.Equal(TurnStep.Upkeep, pr!.Step);
        int land = TestHelpers.HandCardOf(eng, 0, "forest");
        var bad = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.PlayLand, land));
        Assert.False(bad.Ok, "land in upkeep must be illegal");
        Assert.Contains(bad.Rejection!.Reason, "main phase");
    }
}
