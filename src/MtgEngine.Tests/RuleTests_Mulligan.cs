using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 103.4 (London mulligan).
namespace MtgEngine.Tests;

public static class RuleTests_Mulligan
{
    [MtgTest]
    public static void Test_103_4_London_KeepSeven_NoBottom()
    {
        var eng = TestHelpers.New2P(seed: 61);
        Assert.True(eng.Pending is MulliganRequest, "starts with mulligan");
        TestHelpers.KeepAllMulligans(eng);
        Assert.Equal(7, eng.State.Players[0].Hand.Length);
        Assert.Equal(7, eng.State.Players[1].Hand.Length);
        Assert.Equal(0, eng.State.Players[0].MulligansTaken);
        Assert.Equal(GameStatus.InProgress, eng.State.Status);
        Assert.Equal(1, eng.State.TurnNumber);
    }

    [MtgTest]
    public static void Test_103_4_London_MulliganOnce_DrawSevenThenBottomOne()
    {
        var eng = TestHelpers.New2P(seed: 62);
        // P0 mulligans once, then keeps; P1 keeps.
        var m0 = eng.Pending as MulliganRequest;
        Assert.NotNull(m0); Assert.Equal(0, m0!.PlayerIndex);
        var r = eng.SubmitDecision(new MulliganResponse(m0.RequestId, 0, false));
        Assert.True(r.Ok, "mull: " + r.Rejection?.Reason);
        Assert.Equal(1, eng.State.Players[0].MulligansTaken);
        Assert.Equal(7, eng.State.Players[0].Hand.Length); // London: always 7
        // P0 keeps now.
        var m0b = eng.Pending as MulliganRequest;
        Assert.NotNull(m0b); Assert.Equal(0, m0b!.PlayerIndex);
        var r2 = eng.SubmitDecision(new MulliganResponse(m0b.RequestId, 0, true));
        Assert.True(r2.Ok, r2.Rejection?.Reason);
        // P1 keeps.
        var m1 = eng.Pending as MulliganRequest;
        Assert.NotNull(m1); Assert.Equal(1, m1!.PlayerIndex);
        eng.SubmitDecision(new MulliganResponse(m1.RequestId, 1, true));
        // Bottom phase: P0 must bottom 1.
        Assert.True(eng.Pending is BottomCardsRequest, $"expected bottom, got {eng.Pending?.GetType().Name}");
        var br = (BottomCardsRequest)eng.Pending!; // W1: asserted just above
        Assert.Equal(0, br.PlayerIndex);
        Assert.Equal(1, br.CountToBottom);
        var bottom = br.HandCardIds.Take(1).ToImmutableArray();
        var rb = eng.SubmitDecision(new BottomCardsResponse(br.RequestId, 0, bottom));
        Assert.True(rb.Ok, rb.Rejection?.Reason);
        Assert.Equal(6, eng.State.Players[0].Hand.Length); // 7 - 1
        Assert.Equal(7, eng.State.Players[1].Hand.Length);
    }

    [MtgTest]
    public static void Test_103_4_London_MulliganTwice_BottomTwo()
    {
        var eng = TestHelpers.New2P(seed: 63);
        // P0 mulligans twice.
        for (int i = 0; i < 2; i++)
        {
            var m = eng.Pending as MulliganRequest;
            Assert.NotNull(m); Assert.Equal(0, m!.PlayerIndex);
            eng.SubmitDecision(new MulliganResponse(m.RequestId, 0, false));
        }
        Assert.Equal(2, eng.State.Players[0].MulligansTaken);
        var mk = eng.Pending as MulliganRequest;
        eng.SubmitDecision(new MulliganResponse(mk!.RequestId, 0, true));
        var m1 = eng.Pending as MulliganRequest;
        eng.SubmitDecision(new MulliganResponse(m1!.RequestId, 1, true));
        var br = eng.Pending as BottomCardsRequest;
        Assert.NotNull(br); Assert.Equal(2, br!.CountToBottom);
        eng.SubmitDecision(new BottomCardsResponse(br.RequestId, 0, br.HandCardIds.Take(2).ToImmutableArray()));
        Assert.Equal(5, eng.State.Players[0].Hand.Length); // 7 - 2
    }

    [MtgTest]
    public static void Test_103_4_Mulligan_Rejection_WrongCount()
    {
        var eng = TestHelpers.New2P(seed: 64);
        eng.SubmitDecision(new MulliganResponse(((MulliganRequest)eng.Pending!).RequestId, 0, false));
        eng.SubmitDecision(new MulliganResponse(((MulliganRequest)eng.Pending!).RequestId, 0, true));
        eng.SubmitDecision(new MulliganResponse(((MulliganRequest)eng.Pending!).RequestId, 1, true));
        var br = eng.Pending as BottomCardsRequest;
        Assert.NotNull(br);
        var bad = eng.SubmitDecision(new BottomCardsResponse(br!.RequestId, 0, System.Collections.Immutable.ImmutableArray<int>.Empty));
        Assert.False(bad.Ok, "bottoming 0 of 1 must be rejected");
        Assert.Contains(bad.Rejection!.Reason, "exactly 1");
    }
}
