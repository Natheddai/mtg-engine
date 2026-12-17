using System.Collections.Immutable;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.41 (O-48; 702.111b, 509.1b, 802.4a-b; review bb8ae06 change 1): an attacker that can't be blocked except by N or
/// more creatures (menace: N = 2) is never blocked by 1..N-1 creatures, whatever other creatures exist. The defender's request
/// lists it only when at least N of that defender's creatures can block it. D7's M1 simplification is retired. Each scenario ends
/// with ValidateState and replay-from-log equality.</summary>
public static class MenaceTests
{
    /// <summary>Sneak Thief (menace) and Mire Imp attack; the defender has one Grizzly. The Thief is not listed for it, a lone
    /// block on the Thief is rejected, and the Grizzly may still block the Imp.</summary>
    private static (bool ThiefListed, bool LoneAccepted) OneAbleBlocker(ulong seed)
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("sneak_thief", 3), ("mire_imp", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: seed);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int thief = TestHelpers.SetupCreature(eng, 0, "sneak_thief");
        int bear = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        int guard = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(thief, 1), new AttackAssignment(bear, 1)))));
        var dbr = ToBlockers(eng);
        var opt = dbr.LegalBlockers.Single(o => o.CreatureId == guard);
        bool listed = opt.CanBlockAttackerIds.Contains(thief);
        Assert.True(opt.CanBlockAttackerIds.Contains(bear), "the Grizzly can still block the attacking Imp");
        Assert.True(dbr.Attackers.Any(a => a.AttackerId == thief), "the Thief is still shown as attacking");
        var lone = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
            ImmutableArray.Create(new BlockAssignment(guard, thief))));
        if (lone.Ok) return (listed, true); // only under the ablation
        Assert.Contains(lone.Rejection!.Reason, "two or more");
        LeaveForced.Ok(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
            ImmutableArray.Create(new BlockAssignment(guard, bear)))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(17, eng.State.Players[1].Life); // the unblocked Thief (3) hits
        Assert.True(eng.State.Battlefield.Contains(guard) && !eng.State.Battlefield.Contains(bear), "the Grizzly kills the blocked Imp");
        CostModifierTests.Finish(eng);
        return (listed, false);
    }

    /// <summary>Passes priority until the defender's blocker request is pending.</summary>
    internal static DeclareBlockersRequest ToBlockers(GameEngine eng)
    {
        for (int n = 0; n < 400; n++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is DeclareBlockersRequest d) return d;
            if (eng.Pending is PriorityActionRequest pr)
                LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else throw new Exception("no blocker request: " + eng.Pending?.GetType().Name);
        }
        throw new Exception("no blocker request");
    }

    private static (bool, bool) OneAbleBlockerCatching(ulong seed) => OneAbleBlocker(seed);

    [MtgTest]
    public static void Test_O48_Menace_OneAbleBlocker_NotListed_LoneBlockRejected()
    {
        var (listed, accepted) = OneAbleBlockerCatching(4801);
        Assert.False(listed, "with one able creature the Thief is not listed for it (509.1b)");
        Assert.False(accepted, "a lone block on a menace attacker is rejected even when no second creature could block (702.111b)");
    }

    /// <summary>Ablation AcceptShortMenace + ListShortMenace (the 0.3.40 rule, D7 M1): the same board lists the Thief and accepts
    /// the lone block, so the test above fails.</summary>
    [MtgTest]
    public static void Test_O48_Ablation_OldM1_Fails()
    {
        GameEngine.TestBlockAblation = GameEngine.BlockAblation.AcceptShortMenace | GameEngine.BlockAblation.ListShortMenace;
        try
        {
            var (listed, accepted) = OneAbleBlockerCatching(4801);
            Assert.True(listed && accepted, "under the 0.3.40 rule the lone block is listed and accepted");
        }
        finally { GameEngine.TestBlockAblation = GameEngine.BlockAblation.None; }
    }

    /// <summary>Two able creatures: the Thief is listed for both, a lone block is rejected, a double block is accepted.</summary>
    [MtgTest]
    public static void Test_O48_Menace_TwoAble_Listed_DoubleBlockAccepted()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("sneak_thief", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 4802);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int thief = TestHelpers.SetupCreature(eng, 0, "sneak_thief");
        int a = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int b = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(thief, 1)))));
        TestHelpers.FinishCombat(eng, dbr =>
        {
            Assert.True(dbr.LegalBlockers.Count(o => o.CanBlockAttackerIds.Contains(thief)) == 2, "both Grizzlies are listed for the Thief");
            Assert.False(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
                ImmutableArray.Create(new BlockAssignment(a, thief)))).Ok, "a lone block is rejected");
            return ImmutableArray.Create(new BlockAssignment(a, thief), new BlockAssignment(b, thief));
        });
        Assert.False(eng.State.Battlefield.Contains(thief), "the Thief is double-blocked and dies");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The minimum comes from one table read over the attacker's derived keywords; menace needs 2, a creature without it 1.</summary>
    [MtgTest]
    public static void Test_O48_MinimumBlockers_FromTheTable()
    {
        Assert.True(Keywords.BlockMinimums.Any(r => r.Keyword == Keywords.Menace && r.Minimum == 2), "menace row: 2");
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("sneak_thief", 3), ("mire_imp", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 4803);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int thief = TestHelpers.SetupCreature(eng, 0, "sneak_thief");
        int bear = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        Assert.Equal(2, eng.MinimumBlockers(eng.State.Objects[thief]));
        Assert.Equal(1, eng.MinimumBlockers(eng.State.Objects[bear]));
        CostModifierTests.Finish(eng);
    }
}
