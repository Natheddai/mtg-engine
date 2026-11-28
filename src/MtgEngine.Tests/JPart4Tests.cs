using System;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice J part 4 (ruling 2d60a72): F1 (a copy-target choice with fewer live options than the copy needs is not
/// asked; the copy keeps the original targets) and F4 (an empty ChooseCopyTargetsResponse keeps all the copied spell's
/// targets, 115.7d / 707.10c). Four players: P1 casts Murder on P2's Grizzly, P0 casts twincast_choose on Murder.</summary>
public static class JPart4Tests
{
    private sealed record Game(GameEngine Eng, int MurderStack, int BearP2, int? BearP3);

    /// <summary>Stops at P0's ChooseCopyTargetsRequest. <paramref name="p3Bear"/>: P3 also has a Grizzly.
    /// <paramref name="p1Responds"/>: P1 (more lands, two Murders) kills P2's Grizzly in response to Twincast (no leave).</summary>
    private static Game Build(bool p3Bear, bool p1Responds = false)
    {
        var decks = new[] { LeaveForced.Mono("island", ("twincast_choose", 10)), LeaveForced.Mono("swamp", ("murder", 10)), LeaveForced.Filler, LeaveForced.Filler };
        GameEngine eng;
        if (!p1Responds) eng = LeaveForced.Game4(decks);
        else
        {
            var pool = FuzzTests.ExamplePool();
            eng = TestHelpers.NewGame(decks.ToList(), 9301, pool?.db ?? TestHelpers.Cards());
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.AdvanceRamping(eng, 29); // six lands a seat: P1 pays both Murders from one tap-out
        }
        int bear2 = TestHelpers.SetupCreature(eng, 2, "grizzly");
        if (p3Bear) TestHelpers.SetupCreature(eng, 3, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "twincast_choose");
        TestHelpers.DrawUntilHas(eng, 1, "murder", p1Responds ? 2 : 1);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 1, true) && e.State.TurnNumber > 12);
        bear2 = LeaveForced.On(eng, 2, "grizzly");
        int? bear3 = p3Bear ? LeaveForced.On(eng, 3, "grizzly") : null;
        LeaveForced.CastAt(eng, 1, "murder", bear2, TargetType.Permanent);
        int murderStack = eng.State.Stack[^1].StackId;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, false));
        LeaveForced.CastAt(eng, 0, "twincast_choose", murderStack, TargetType.StackItem);
        if (p1Responds)
        {
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 1, false));
            LeaveForced.CastAt(eng, 1, "murder", bear2, TargetType.Permanent);
        }
        LeaveForced.Until(eng, e => e.Pending is ChooseCopyTargetsRequest);
        return new Game(eng, murderStack, bear2, bear3);
    }

    private static SpellCopiedEvent Copied(Game g)
        => g.Eng.Log.OfType<SpellCopiedEvent>().Single(e => e.SourceStackId == g.MurderStack);
    private static SpellOutcome OutcomeOf(GameEngine eng, int stackId)
        => eng.Log.OfType<SpellResolvedEvent>().Single(e => e.StackId == stackId).Outcome;
    private static bool OnField(GameEngine eng, int id) => eng.State.Battlefield.Contains(id);
    private static void SettleStack(GameEngine eng) => LeaveForced.Until(eng, e => e.State.IsGameOver || (e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest));
    private static void Check(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equality");
    }
    private static SubmitResult Answer(GameEngine eng, params int[] targetIds)
    {
        var r = (ChooseCopyTargetsRequest)eng.Pending!;
        return eng.SubmitDecision(new ChooseCopyTargetsResponse(r.RequestId, 0, targetIds.Select(id => new Target(TargetType.Permanent, id)).ToImmutableArray()));
    }

    /// <summary>F1: P2's Grizzly is the only creature; P2 concedes while P0's copy-target choice is pending. P0 is not asked
    /// again; the copy exists once (old target), Twincast is in the graveyard, the copy and Murder both do nothing.</summary>
    [MtgTest]
    public static void Test_F1_CopyChoice_NoLiveOptionAfterLeave_NotAsked_CopyKeepsTargets()
    {
        var g = Build(p3Bear: false);
        var eng = g.Eng;
        var twin = eng.State.Stack.Single(it => it.ControllerIndex == 0);
        int twinStack = twin.StackId, twinObj = twin.SourceObjectId;
        eng.LeavePlayer(2);
        Assert.False(eng.Pending is ChooseCopyTargetsRequest, "P0 is not asked again (0 live options)");
        Assert.True(eng.Pending != null && eng.State.Players[eng.Pending.PlayerIndex].IsAlive, "game continues");
        var cp = Copied(g);
        Assert.Equal(g.BearP2, cp.Targets.Single().Id, "the copy keeps the original target");
        Assert.False(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Response is ChooseCopyTargetsResponse), "no copy-target answer logged");
        Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(e => e.OldObjectId == twinObj && e.NewObject.Zone == Zone.Graveyard), "Twincast in P0's graveyard");
        Assert.False(eng.State.Stack.Any(it => it.StackId == twinStack), "Twincast left the stack");
        SettleStack(eng);
        Assert.Equal(1, eng.Log.OfType<SpellCopiedEvent>().Count(e => e.SourceStackId == g.MurderStack), "the copy exists once");
        Assert.Equal(SpellOutcome.Fizzle, OutcomeOf(eng, cp.CopyStackId), "the copy resolves doing nothing (608.2b)");
        Check(eng);
    }

    /// <summary>F4 hand test 1: P2 and P3 have a Grizzly; P2 concedes. P0 IS asked, offered only P3's Grizzly.
    /// Keep (empty answer): the copy and Murder do nothing; P3's Grizzly survives.</summary>
    [MtgTest]
    public static void Test_F4_AfterLeave_Asked_Keep_BothDoNothing()
    {
        var g = Build(p3Bear: true);
        var eng = g.Eng;
        eng.LeavePlayer(2);
        var req = eng.Pending as ChooseCopyTargetsRequest;
        Assert.NotNull(req, "P0 is asked again (one live option)");
        Assert.True(req!.Options.Select(o => o.Id).SequenceEqual(new[] { g.BearP3!.Value }), "offered only P3's Grizzly");
        var bad = Answer(eng, g.BearP2);
        Assert.False(bad.Ok, "naming the departed target is still rejected (non-empty answers are validated)");
        var ok = Answer(eng);
        Assert.True(ok.Ok, ok.Rejection?.Reason ?? "empty answer (keep) accepted");
        var cp = Copied(g);
        Assert.Equal(g.BearP2, cp.Targets.Single().Id, "the copy keeps the old target");
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Response is ChooseCopyTargetsResponse r && r.Targets.IsEmpty), "keep answer logged");
        SettleStack(eng);
        Assert.Equal(SpellOutcome.Fizzle, OutcomeOf(eng, cp.CopyStackId), "copy does nothing");
        Assert.Equal(SpellOutcome.Fizzle, OutcomeOf(eng, g.MurderStack), "Murder does nothing");
        Assert.True(OnField(eng, g.BearP3!.Value), "P3's Grizzly survives");
        Check(eng);
    }

    /// <summary>F4 hand test 1, switch: the copy destroys P3's Grizzly.</summary>
    [MtgTest]
    public static void Test_F4_AfterLeave_Asked_Switch_CopyDestroysOther()
    {
        var g = Build(p3Bear: true);
        var eng = g.Eng;
        eng.LeavePlayer(2);
        Assert.True(eng.Pending is ChooseCopyTargetsRequest, "P0 is asked again");
        var ok = Answer(eng, g.BearP3!.Value);
        Assert.True(ok.Ok, ok.Rejection?.Reason ?? "switch accepted");
        var cp = Copied(g);
        SettleStack(eng);
        Assert.Equal(SpellOutcome.Destroy, OutcomeOf(eng, cp.CopyStackId), "copy resolves");
        Assert.False(OnField(eng, g.BearP3.Value), "the copy destroyed P3's Grizzly");
        Check(eng);
    }

    /// <summary>F4 hand test 2 (no leave): P1 kills P2's Grizzly in response; P3's Grizzly exists; P0 is asked and keeps
    /// the old target: copy and Murder do nothing, P3's Grizzly survives.</summary>
    [MtgTest]
    public static void Test_F4_NoLeave_OldTargetGone_Keep()
    {
        var g = Build(p3Bear: true, p1Responds: true);
        var eng = g.Eng;
        Assert.False(OnField(eng, g.BearP2), "P2's Grizzly died in response");
        var req = (ChooseCopyTargetsRequest)eng.Pending!;
        Assert.True(req.Options.Any(o => o.Id == g.BearP3!.Value), "P3's Grizzly is offered");
        var ok = Answer(eng);
        Assert.True(ok.Ok, ok.Rejection?.Reason ?? "keep accepted");
        var cp = Copied(g);
        Assert.Equal(g.BearP2, cp.Targets.Single().Id, "the copy keeps the (now illegal) old target");
        SettleStack(eng);
        Assert.Equal(SpellOutcome.Fizzle, OutcomeOf(eng, cp.CopyStackId), "copy does nothing");
        Assert.True(OnField(eng, g.BearP3!.Value), "P3's Grizzly survives");
        Check(eng);
    }

    /// <summary>F4 hand test 3: the old target is still legal; an empty answer keeps it and the copy destroys it.</summary>
    [MtgTest]
    public static void Test_F4_OldTargetLegal_Keep_CopyDestroysIt()
    {
        var g = Build(p3Bear: true);
        var eng = g.Eng;
        var ok = Answer(eng);
        Assert.True(ok.Ok, ok.Rejection?.Reason ?? "keep accepted");
        var cp = Copied(g);
        Assert.Equal(g.BearP2, cp.Targets.Single().Id, "the copy keeps the old target");
        SettleStack(eng);
        Assert.Equal(SpellOutcome.Destroy, OutcomeOf(eng, cp.CopyStackId), "copy resolves");
        Assert.False(OnField(eng, g.BearP2), "the copy destroyed P2's Grizzly");
        Assert.Equal(SpellOutcome.Fizzle, OutcomeOf(eng, g.MurderStack), "Murder then has no legal target");
        Assert.True(OnField(eng, g.BearP3!.Value), "P3's Grizzly untouched");
        Check(eng);
    }

    /// <summary>Ruling 2d60a72 report: with the F4 fix undone, hand test 1 (keep) fails (one line in the report).</summary>
    [MtgTest]
    public static void Test_F4_Ablation_KeepRejected_Fails()
    {
        GameEngine.TestBAblation = GameEngine.BAblation.CopyKeepRejected;
        string? line = null;
        try { Test_F4_AfterLeave_Asked_Keep_BothDoNothing(); }
        catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestBAblation = GameEngine.BAblation.None; }
        Assert.NotNull(line, "the keep test passed with the F4 fix undone");
        Console.WriteLine("  ablation CopyKeepRejected: " + line);
    }
}
