using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>D1 Part A (walkthrough docs/walkthroughs/2026-11-19-d1-sba-loop-and-layer-recheck.md, approved in ruling 1641bdf with
/// condition 2 re-ruled): INT-1. A replaced SBA counts as performed (704.3); a pass that acts and leaves the state unchanged is a
/// fixed point, and the game is a draw (104.4b). Every scenario calls ValidateState and asserts replay-from-log equality (Check).</summary>
public static class D1SbaLoopTests
{
    private static string Skipper(string id, string scope)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,"
           + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"" + scope + "\"},\"instead\":{\"node\":\"skip\"},\"duration\":\"indefinite\"}]}";
    private const string Vanilla = "{\"id\":\"zd_vanilla\",\"oracleId\":\"zd_vanilla\",\"name\":\"zd_vanilla\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,\"abilities\":[]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Db().All) merged[d.Id] = d;
        var mine = new[] { Skipper("zd_skip", "each"), Skipper("zd_skip_you", "you"), Vanilla };
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", mine) + "]}").All)
        {
            Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")");
            merged[d.Id] = d;
        }
        return _db = new CardDatabase(merged.Values);
    }

    private static GameEngine Game(ulong seed, params (string, int)[][] decks)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = decks.Length, Seed = seed, Cards = Db(),
            Decklists = decks.Select(d => TestHelpers.Deck(new[] { ("forest", 24) }.Concat(d).ToArray())).ToList(),
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 3 * decks.Length); // every player has made at least 2-3 land drops
        return eng;
    }

    /// <summary>Test-only re-execution (ruling 1641bdf, condition 2 re-ruled): a fresh engine from the log's GameCreatedEvent,
    /// then every logged decision (I8) resubmitted in order, the first `decisions` of them (all when null).</summary>
    internal static GameEngine Reexecute(IReadOnlyList<GameEvent> log, CardDatabase db, int? decisions = null)
    {
        var g = (GameCreatedEvent)log[0];
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = g.PlayerCount, Seed = g.Seed, Cards = db, PlayerNames = g.PlayerNames,
            Decklists = g.Decklists.Select(d => d.ToList()).ToList(), CommanderDefIds = g.Commanders?.ToList(),
        });
        var all = log.OfType<DecisionLoggedEvent>().ToList();
        foreach (var d in all.Take(decisions ?? all.Count))
            Must(eng.SubmitDecision(d.Response), "re-execute decision " + d.Seq);
        return eng;
    }

    private static readonly FieldInfo MarkField = typeof(GameEngine).GetField("_sbaMark", BindingFlags.NonPublic | BindingFlags.Instance)!;
    internal static bool HasMark(GameEngine eng) => MarkField.GetValue(eng) != null;

    /// <summary>Pass priority (answering nothing else) until a 616.1 order request is pending.</summary>
    private static ReplacementOrderRequest PassUntilOrder(GameEngine eng)
    {
        for (int i = 0; i < 50; i++)
        {
            if (eng.Pending is ReplacementOrderRequest ror) return ror;
            if (eng.Pending is PriorityActionRequest pr)
            {
                Assert.False(HasMark(eng), "the SBA mark is null whenever a priority request is pending");
                Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
            }
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception("no ReplacementOrderRequest");
    }

    private static int Index(GameEngine eng, Func<GameEvent, bool> f) => eng.Log.Select((e, i) => (e, i)).First(x => f(x.e)).i;

    // 1 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Sba_SkipDies_LethalDamage_IsADraw()
    {
        var eng = Game(9501, new[] { ("zd_skip", 16) }, new[] { ("zorvax_archer", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        int skip = TestHelpers.SetupCreature(eng, 0, "zd_skip");
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: skip), "archer: 1 damage to the skipper");
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "104.4b: the game is a draw");
        Assert.True(eng.State.Losers.IsEmpty && eng.State.Players.All(p => p.IsAlive), "nobody lost");
        Assert.True(eng.State.Battlefield.Contains(skip) && eng.State.Objects[skip].Damage >= 1, "the skipper stays, lethally damaged");
        int dmg = Index(eng, e => e is DamageDealtEvent d && d.RecipientObjectId == skip);
        int end = Index(eng, e => e is GameEndedEvent);
        var between = eng.Log.Skip(dmg + 1).Take(end - dmg - 1).ToList();
        Assert.Equal(1, between.Count(e => e is ReplacementAppliedEvent r && r.Kind == "skip"), "exactly one replaced SBA before the end");
        Assert.True(eng.Log.Skip(end + 1).All(e => e is DecisionLoggedEvent), "nothing after the end but the audit of the last decision");
        // Premise of A3 (condition 1): the replaced pass logs only ReplacementAppliedEvent and that changes no state field, so no
        // counter moves per logged event and StatesEqual needs no exclusions.
        int applied = Index(eng, e => e is ReplacementAppliedEvent r && r.Kind == "skip" && r.Seq > eng.Log[dmg].Seq);
        Assert.True(GameSerialization.StatesEqual(GameEngine.RebuildFromLog(eng.Log.Take(applied).ToList()), GameEngine.RebuildFromLog(eng.Log.Take(applied + 1).ToList())),
            "the replaced SBA pass leaves the whole state unchanged (premise)");
        Assert.False(HasMark(eng), "the mark is cleared at game end");
        Check(eng);
    }

    // 2 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Sba_TwoDiesReplacements_BothOrders()
    {
        foreach (bool skipFirst in new[] { true, false })
        {
            var eng = Game(9502, new[] { ("zd_skip", 8), ("zorvax_rest", 8) }, new[] { ("zorvax_archer", 16) });
            int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
            int skip = TestHelpers.SetupCreature(eng, 0, "zd_skip");
            TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
            NextMain(eng, 1);
            Must(Act(eng, 1, archer, target: skip), "archer: 1 damage to the skipper");
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                var ror = PassUntilOrder(eng);
                Assert.True(HasMark(eng), "the mark lives across its own 616.1 pause");
                Check(eng);
                var bySrc = ror.CandidateReplacementIds.ToDictionary(id => eng.State.ReplacementEffects.First(e => e.Id == id).SourceDefId);
                var order = skipFirst ? ImmutableArray.Create(bySrc["zd_skip"], bySrc["zorvax_rest"]) : ImmutableArray.Create(bySrc["zorvax_rest"], bySrc["zd_skip"]);
                Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order)), "order");
                Assert.Equal(1, eng.Log.OfType<DecisionLoggedEvent>().Count(d => d.Response is ReplacementOrderResponse), "one order request was asked");
                if (skipFirst)
                {
                    Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "skip first: the creature stays, the state repeats: a draw before a second request");
                    Assert.True(eng.Pending == null, "no second ReplacementOrderRequest");
                }
                else
                {
                    Assert.False(eng.State.IsGameOver, "exile first: the skip no longer applies (not a death), the creature is gone, the game goes on");
                    Assert.False(eng.State.Battlefield.Contains(skip), "the skipper left");
                    Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == skip && m.NewObject.Zone == Zone.Exile), "exiled");
                }
                Assert.False(HasMark(eng) && !(eng.Pending is ReplacementOrderRequest), "the mark never outlives its pause");
                Check(eng);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }
    }

    // 3 (replaces walkthrough A6.3: a finite dies-skip shield does not exist; skip replacements are indefinite) ---------------
    [MtgTest]
    public static void Test_D1Sba_ProgressIsNotARepeat_BlockerDiesThenFixedPoint()
    {
        var eng = Game(9503, new[] { ("zd_skip_you", 16) }, new[] { ("zd_vanilla", 16) });
        int blocker = TestHelpers.SetupCreature(eng, 1, "zd_vanilla"); // earlier on the battlefield: the first SBA pass reaches it first
        int att = TestHelpers.SetupCreature(eng, 0, "zd_skip_you");     // its replacement covers P0's creatures only ("you")
        if (eng.State.Objects[att].EnteredTurnNumber == eng.State.TurnNumber) TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == att), "setup: the skipper can attack");
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(att, 1)))), "attack");
        TestHelpers.FinishCombat(eng, dbr => ImmutableArray.Create(new BlockAssignment(blocker, att)));
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "the second pass is a fixed point: draw");
        int died = Index(eng, e => e is ObjectMovedZoneEvent m && m.OldObjectId == blocker && m.NewObject.Zone == Zone.Graveyard);
        int skipped = Index(eng, e => e is ReplacementAppliedEvent r && r.Kind == "skip");
        int end = Index(eng, e => e is GameEndedEvent);
        Assert.True(died < skipped && skipped < end, "pass 1 moved the blocker (progress, no draw); pass 2 replaced the attacker's death; then the draw");
        Check(eng);
    }

    // 4 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Sba_ThreePlayers_DrawEndsTheWholeGame()
    {
        var eng = Game(9504, new[] { ("zd_skip", 16) }, new[] { ("zorvax_archer", 16) }, new[] { ("forest", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        int skip = TestHelpers.SetupCreature(eng, 0, "zd_skip");
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: skip), "archer: 1 damage to the skipper");
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "104.4b: a draw for the whole game");
        Assert.True(eng.State.Losers.IsEmpty && eng.State.Players.Count(p => p.IsAlive) == 3, "nobody is eliminated by it (800.4 does not apply)");
        Check(eng);
    }

    // 5: condition 2 (re-ruled) --------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Sba_ReexecutedEngine_SameContinuation()
    {
        var eng = Game(9505, new[] { ("zd_skip", 8), ("zorvax_rest", 8) }, new[] { ("zorvax_archer", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        int skip = TestHelpers.SetupCreature(eng, 0, "zd_skip");
        TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: skip), "archer: 1 damage to the skipper");
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var ror = PassUntilOrder(eng);
            int before = eng.Log.OfType<DecisionLoggedEvent>().Count();
            var bySrc = ror.CandidateReplacementIds.ToDictionary(id => eng.State.ReplacementEffects.First(e => e.Id == id).SourceDefId);
            var order = ImmutableArray.Create(bySrc["zd_skip"], bySrc["zorvax_rest"]);
            // Re-execute to the same pause (every decision before the order answer), then answer the same order.
            var re = Reexecute(eng.Log, Db(), before);
            Assert.True(re.Pending is ReplacementOrderRequest r2 && r2.RequestId == ror.RequestId && r2.CandidateReplacementIds.SequenceEqual(ror.CandidateReplacementIds),
                "the re-executed engine is paused on the same request");
            Assert.True(GameSerialization.StatesEqual(eng.State, re.State), "same state at the pause");
            Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order)), "original: order");
            Must(re.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order)), "re-executed: order");
            int Req(GameEngine g) => g.Log.OfType<DecisionLoggedEvent>().Count(d => d.Response is ReplacementOrderResponse);
            Assert.Equal(Req(eng), Req(re), "same number of order requests");
            Assert.Equal(Index(eng, e => e is GameEndedEvent), Index(re, e => e is GameEndedEvent), "the draw is declared at the same log position");
            Assert.True(GameSerialization.StatesEqual(eng.State, re.State), "same end state");
            Check(eng);
            Check(re);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }
}
