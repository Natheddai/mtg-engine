using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 (ruling ENGINE-2026-12-12-41a321a-double-strike): the second combat damage step's dealers are the remaining
/// attackers and blockers that had neither first strike nor double strike as the first step began, plus the remaining ones that
/// have double strike now (510.4, 702.4b-d, 702.7b-c). Keywords come from the characteristics view (Equipment, statics, spells;
/// I21). Every scenario ends with ValidateState and replay-from-log equality.</summary>
public static class B3StrikeTests
{
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string OthersYouControl = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\",\"other\":true}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static string Grant(string affected, string kw)
        => "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"" + kw + "\",\"affected\":" + affected + ",\"duration\":\"whileSourceRemains\"}";
    private static string Instant(string id, string effect)
        => B3ManaTests.Card(id, "\"Instant\"", "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + effect + "]}", "{0}");

    internal static readonly string DsBear = B1ProtectionTests.CreatureCard("b3_dsbear", 2, 2, keywords: "\"double_strike\"");
    internal static readonly string FsBear = B1ProtectionTests.CreatureCard("b3_fsbear", 2, 2, keywords: "\"first_strike\"");
    internal static readonly string Plain = B1ProtectionTests.CreatureCard("b3_plainbear", 2, 2);
    internal static readonly string Wall = B1ProtectionTests.CreatureCard("b3_wall", 0, 10);
    internal static readonly string Maul = B1ProtectionTests.EquipmentCard("b3_fsmaul", Grant(Host, "first_strike") + "," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string DsLord = B1ProtectionTests.CreatureCard("b3_dslord", 1, 1, Grant(OthersYouControl, "double_strike"));
    internal static readonly string FsLord = B1ProtectionTests.CreatureCard("b3_fslord", 1, 1, Grant(OthersYouControl, "first_strike"));
    internal static readonly string Kill = Instant("b3_kill", "{\"node\":\"destroy\",\"target\":" + TargetCreature + "}");
    internal static readonly string GiveDs = Instant("b3_giveds", "{\"node\":\"grantKeyword\",\"keywords\":[\"double_strike\"],\"duration\":\"untilEndOfTurn\",\"target\":" + TargetCreature + "}");
    internal static readonly string GiveFs = Instant("b3_givefs", "{\"node\":\"grantKeyword\",\"keywords\":[\"first_strike\"],\"duration\":\"untilEndOfTurn\",\"target\":" + TargetCreature + "}");
    internal static readonly string[] All = { DsBear, FsBear, Plain, Wall, Maul, DsLord, FsLord, Kill, GiveDs, GiveFs };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3LandTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, string[] mine, string[]? theirs = null, params string[] spells)
    {
        var boards = new List<(int, string[])>();
        for (int i = 0; i < mine.Length; i += 2) boards.Add((0, mine.Skip(i).Take(2).ToArray()));
        if (theirs != null) boards.Add((1, theirs));
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards.ToArray(), Array.Empty<(int, string)>(), spells);
        foreach (var s in spells) TestHelpers.DrawUntilHas(eng, 0, s);
        TestHelpers.GoToMainFor(eng, 0);
        return eng;
    }
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);

    private static void Pass(GameEngine eng)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
    }

    /// <summary>p0 attacks player 1 with <paramref name="attackers"/> (blocked as <paramref name="blocks"/> says); <paramref name="between"/>
    /// runs at p0's priority in the first combat damage step. Returns (damage to player 1 in the first step, in the second step).</summary>
    private static (int First, int Second) Fight(GameEngine eng, int[] attackers, (int Blocker, int Attacker)[]? blocks = null, Action<GameEngine>? between = null)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
        int life0 = eng.State.Players[1].Life, life1 = -1;
        for (int i = 0; i < 400 && eng.State.Step is not (TurnStep.EndOfCombat or TurnStep.Main2); i++)
        {
            if (eng.Pending is DeclareBlockersRequest db)
            {
                var asg = (blocks ?? Array.Empty<(int, int)>()).Select(b => new BlockAssignment(b.Item1, b.Item2)).ToImmutableArray();
                LeaveForced.Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, asg)));
                continue;
            }
            if (eng.State.Step == TurnStep.FirstStrikeDamage && life1 < 0 && eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0)
            {
                life1 = eng.State.Players[1].Life;
                if (between != null)
                {
                    between(eng);
                    for (int k = 0; k < 20 && !eng.State.Stack.IsEmpty; k++) Pass(eng);
                    Assert.Equal(TurnStep.FirstStrikeDamage, eng.State.Step, "setup: the instant resolved between the two steps");
                }
            }
            if (eng.Pending is PriorityActionRequest) Pass(eng); else TestHelpers.AutoHandleNonPriority(eng);
        }
        Assert.True(life1 >= 0, "setup: there was a first combat damage step");
        return (life0 - life1, life1 - eng.State.Players[1].Life);
    }
    private static void Off(Action body) { GameEngine.TestDoubleStrikeOldRule = true; try { body(); } finally { GameEngine.TestDoubleStrikeOldRule = false; } }

    // ---------------------------------------------------------------- the Maul shape (the user's Frodo)
    [MtgTest]
    public static void Test_B3_Strike_DoubleStrikePlusFirstStrike_Unblocked()
    {
        int Run()
        {
            var eng = Setup(8821, new[] { "b3_dsbear", "b3_fsmaul" });
            int bear = One(eng, "b3_dsbear");
            B1ProtectionTests.Equip(eng, One(eng, "b3_fsmaul"), bear);
            Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "first_strike", eng.State, eng.Cards), "setup: the Equipment gives first strike");
            TestHelpers.GoToMainFor(eng, 0);
            var (a, b) = Fight(eng, new[] { bear });
            Assert.Equal(2, a, "first step: 2");
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return a + b;
        }
        Assert.Equal(4, Run(), "double strike with first strike from an Equipment deals damage in both steps (510.4, 702.4b)");
        Off(() => Assert.Equal(2, Run(), "ablation: the 0.3.37 rule hits once (the user's report)"));
    }

    [MtgTest]
    public static void Test_B3_Strike_DoubleStrikePlusFirstStrike_Blocked()
    {
        int Run()
        {
            var eng = Setup(8822, new[] { "b3_dsbear", "b3_fsmaul" }, new[] { "b3_wall" });
            int bear = One(eng, "b3_dsbear"), wall = One(eng, "b3_wall", 1);
            B1ProtectionTests.Equip(eng, One(eng, "b3_fsmaul"), bear);
            TestHelpers.GoToMainFor(eng, 0);
            Fight(eng, new[] { bear }, new[] { (wall, bear) });
            int dmg = eng.State.Objects[wall].Damage;
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return dmg;
        }
        Assert.Equal(4, Run(), "the blocking 0/10 takes 2 in each step");
        Off(() => Assert.Equal(2, Run(), "ablation: once"));
    }

    [MtgTest]
    public static void Test_B3_Strike_Regressions_DoubleAloneFirstAlone()
    {
        var eng = Setup(8823, new[] { "b3_dsbear", "b3_fsbear" });
        var (a, b) = Fight(eng, new[] { One(eng, "b3_dsbear"), One(eng, "b3_fsbear") });
        Assert.Equal(4, a, "first step: double strike 2 + first strike 2");
        Assert.Equal(2, b, "second step: only the double striker");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 702.4c / 702.4d
    [MtgTest]
    public static void Test_B3_Strike_DoubleStrikeRemovedBetweenSteps_NoSecondHit()
    {
        int Run()
        {
            var eng = Setup(8824, new[] { "b3_plainbear", "b3_dslord" }, null, "b3_kill");
            int bear = One(eng, "b3_plainbear"), lord = One(eng, "b3_dslord");
            var (a, b) = Fight(eng, new[] { bear }, null, e => LeaveForced.CastAt(e, 0, "b3_kill", lord, TargetType.Permanent));
            Assert.Equal(2, a, "first step: 2 (double strike from the lord)");
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return b;
        }
        Assert.Equal(0, Run(), "702.4c: double strike gone after the first step, no second hit");
        Off(() => Assert.Equal(2, Run(), "ablation: the 0.3.37 rule hits again"));
    }

    [MtgTest]
    public static void Test_B3_Strike_DoubleStrikeGivenToFirstStriker_DealsAgain()
    {
        int Run()
        {
            var eng = Setup(8825, new[] { "b3_fsbear" }, null, "b3_giveds");
            int bear = One(eng, "b3_fsbear");
            var (a, b) = Fight(eng, new[] { bear }, null, e => LeaveForced.CastAt(e, 0, "b3_giveds", bear, TargetType.Permanent));
            Assert.Equal(2, a, "first step: 2");
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return b;
        }
        Assert.Equal(2, Run(), "702.4d: double strike given after the first step lets the first striker deal again");
        Off(() => Assert.Equal(0, Run(), "ablation: the 0.3.37 rule skips it"));
    }

    // ---------------------------------------------------------------- 702.7c, both halves
    [MtgTest]
    public static void Test_B3_Strike_FirstStrikeGainedBetweenSteps_StillDeals()
    {
        int Run()
        {
            var eng = Setup(8826, new[] { "b3_plainbear", "b3_fsbear" }, null, "b3_givefs");
            int plain = One(eng, "b3_plainbear"), fs = One(eng, "b3_fsbear");
            var (a, b) = Fight(eng, new[] { plain, fs }, null, e => LeaveForced.CastAt(e, 0, "b3_givefs", plain, TargetType.Permanent));
            Assert.Equal(2, a, "first step: only the first striker");
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return b;
        }
        Assert.Equal(2, Run(), "702.7c: a creature that had neither still deals in the second step after gaining first strike");
        Off(() => Assert.Equal(0, Run(), "ablation: the 0.3.37 rule skips it"));
    }

    [MtgTest]
    public static void Test_B3_Strike_FirstStrikeLostBetweenSteps_NoSecondHit()
    {
        int Run()
        {
            var eng = Setup(8827, new[] { "b3_plainbear", "b3_fslord" }, null, "b3_kill");
            int bear = One(eng, "b3_plainbear"), lord = One(eng, "b3_fslord");
            var (a, b) = Fight(eng, new[] { bear }, null, e => LeaveForced.CastAt(e, 0, "b3_kill", lord, TargetType.Permanent));
            Assert.Equal(2, a, "first step: 2 (first strike from the lord)");
            if (!GameEngine.TestDoubleStrikeOldRule) CostModifierTests.Finish(eng);
            return b;
        }
        Assert.Equal(0, Run(), "702.7c: losing first strike after dealing first-step damage doesn't let it deal again");
        Off(() => Assert.Equal(2, Run(), "ablation: the 0.3.37 rule deals again"));
    }
}
