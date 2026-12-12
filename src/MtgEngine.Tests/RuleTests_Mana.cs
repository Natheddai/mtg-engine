using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 106 (mana), 107.4 (colorless), 202 (costs), 605 (mana abilities).
using System.Collections.Immutable;

namespace MtgEngine.Tests;

public static class RuleTests_Mana
{
    [MtgTest]
    public static void Test_106_4_ManaEmpties_OnStepChange()
    {
        // All-land decks guarantee a land in hand.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 40)),
            TestHelpers.Deck(("forest", 40)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 11);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int forest = TestHelpers.HandCardOf(eng, 0, "forest");
        Assert.True(forest >= 0, "P0 should hold a forest");
        TestHelpers.PlayLand(eng, 0, forest);
        // Tap it: pool = G.
        int bf = eng.State.Battlefield[^1];
        TestHelpers.TapForMana(eng, 0, bf);
        Assert.Equal(1, eng.State.Players[0].Mana.Total);
        // Pass through rest of Main1 -> combat steps empty mana.
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.BeginningOfCombat && e.Pending is PriorityActionRequest);
        Assert.Equal(0, eng.State.Players[0].Mana.Total);
        Assert.Equal(0, eng.State.Players[1].Mana.Total);
    }

    [MtgTest]
    public static void Test_202_ManaCost_ParseAndCanPay()
    {
        var cost = ManaCost.Parse("{1}{G}");
        Assert.Equal(1, cost.Generic);
        Assert.Equal(1, cost.Green);
        var poolOk = new ManaPool(0, 0, 0, 0, 2, 0); // GG pays {1}{G}
        Assert.True(poolOk.CanPay(cost), "GG should pay {1}{G}");
        var poolShort = new ManaPool(0, 0, 0, 0, 1, 0);
        Assert.False(poolShort.CanPay(cost), "G should not pay {1}{G}");
        // Colorless {C} needs colorless (107.4c).
        var cCost = ManaCost.Parse("{C}");
        Assert.True(new ManaPool(0, 0, 0, 0, 0, 1).CanPay(cCost));
        Assert.False(new ManaPool(0, 0, 0, 0, 1, 0).CanPay(cCost), "colored cannot pay {C}");
        // {1}{U}{U}
        var cancel = ManaCost.Parse("{1}{U}{U}");
        Assert.True(new ManaPool(0, 2, 0, 0, 1, 0).CanPay(cancel));
        Assert.False(new ManaPool(0, 1, 0, 0, 5, 0).CanPay(cancel), "needs UU");
    }

    [MtgTest]
    public static void Test_605_1b_ManaAbility_TapAddsMana()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 40)),
            TestHelpers.Deck(("island", 40)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 12);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int isl = TestHelpers.HandCardOf(eng, 0, "island");
        Assert.True(isl >= 0, "has island");
        TestHelpers.PlayLand(eng, 0, isl);
        int bf = eng.State.Battlefield[^1];
        Assert.False(eng.State.Objects[bf].Tapped, "fresh land untapped");
        TestHelpers.TapForMana(eng, 0, bf);
        Assert.True(eng.State.Objects[bf].Tapped, "tapped after ability");
        Assert.Equal(1, eng.State.Players[0].Mana.Blue);
        // Tapping again must be rejected (not available).
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is PriorityActionRequest pr)
        {
            bool hasTap = pr.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == bf);
            Assert.False(hasTap, "tapped land offers no mana ability");
        }
        else Assert.Fail("expected priority");
    }

    [MtgTest]
    public static void Test_202_ManaPayment_InsufficientMana_Rejected()
    {
        // Few lands + grizzly: hand has grizzly but no battlefield mana.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 4), ("grizzly", 11)),
            TestHelpers.Deck(("forest", 4), ("grizzly", 11)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 13);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int g = TestHelpers.HandCardOf(eng, 0, "grizzly");
        Assert.True(g >= 0, "P0 holds grizzly (deck skewed)");
        // 0.3.40 (D75, ruling d4d8d32-treasure-cancel): a cast nothing can pay for is refused at its announcement, with one message,
        // nothing staged or logged and the same priority request pending (was: announced, then "Insufficient mana" at the payment).
        TestHelpers.AutoHandleNonPriority(eng);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr, "priority expected");
        var before = eng.State; int logBefore = eng.Log.Count;
        var r1 = eng.SubmitDecision(new PriorityActionResponse(pr!.RequestId, 0, PriorityActionType.CastSpell, g));
        Assert.False(r1.Ok, "a cast with an empty pool and no mana source must be refused at its start");
        Assert.Contains(r1.Rejection!.Reason, "Can't cast Grizzly Bears: it costs {1}{G}");
        Assert.True(ReferenceEquals(before, eng.State) && eng.Log.Count == logBefore, "a refusal changes nothing");
        Assert.True(ReferenceEquals(pr, eng.Pending), "the same priority request stays pending");
    }

    [MtgTest]
    public static void Test_106_ManaPayment_GenericFrom_Explicit()
    {
        var cost = ManaCost.Parse("{2}{G}");
        var pool = new ManaPool(0, 1, 0, 0, 2, 0); // U + GG
        // Pay Green1 colored, generic 2 with U+G: pool 3 - cost 3 = 0 left.
        var after = pool.TryPay(cost, new Dictionary<ManaColor, int> { [ManaColor.Blue] = 1, [ManaColor.Green] = 1 });
        Assert.NotNull(after, "explicit allocation should pay");
        Assert.Equal(0, after!.Total);
        // Wrong total must fail.
        var bad = pool.TryPay(cost, new Dictionary<ManaColor, int> { [ManaColor.Blue] = 1 });
        Assert.Null(bad, "short generic must fail");
    }
}
