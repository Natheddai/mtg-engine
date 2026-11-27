using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>D1 Part C (walkthrough docs/walkthroughs/2026-11-19-d1-partB-rev-and-704-3.md §2, approved in ruling 368d9d7, go in
/// ruling f215951): one 704.3 check performs every applicable state-based action as one event, logged as a
/// `StateBasedActionsEvent` marker, the moves in battlefield order, then the losses. INT-3 (a replacement applies to an event if
/// it existed immediately before it) and 603.10a (leaves/dies abilities looked back at) read S0. Every scenario calls
/// ValidateState and asserts replay-from-log equality (Check). Ablations use `GameEngine.TestSbaAblation`.</summary>
public static class D1SbaBatchTests
{
    private static string Spell(string id, string effects)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Sorcery\"],"
           + "\"spell\":{\"targets\":\"none\",\"effects\":[" + effects + "]}}";
    private static string Critter(string id, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],"
           + "\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,\"abilities\":[" + abilities + "]}";
    private static readonly string[] Mine =
    {
        Spell("zc_doom", "{\"node\":\"loseLife\",\"target\":\"eachPlayer\",\"amount\":40}"),
        Spell("zc_pact", "{\"node\":\"loseLife\",\"target\":\"you\",\"amount\":19}"),
        // 704.5j: a legend and copy-token spells (CopyTests shape).
        "{\"id\":\"zc_legend\",\"oracleId\":\"zc_legend\",\"name\":\"zc_legend\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],"
            + "\"supertypes\":[\"Legendary\"],\"power\":1,\"toughness\":1,\"abilities\":[]}",
        // D1 cleanup: a control-changing static.
        Critter("zc_gain", "{\"kind\":\"static\",\"static\":\"setController\",\"target\":\"eachCreature\",\"duration\":\"indefinite\",\"player\":\"you\"}"),
        "{\"id\":\"zc_mirror\",\"oracleId\":\"zc_mirror\",\"name\":\"zc_mirror\",\"manaCost\":\"{2}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"}]}}",
        Critter("zc_imp", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}"),
        Critter("zc_monk", "{\"kind\":\"static\",\"static\":\"removeAllAbilities\",\"target\":\"otherCreaturesYouControl\",\"duration\":\"indefinite\"}"),
        // The batch trigger: on entry every creature gets -1/-1, so every 1/1 has toughness 0 in the same check (704.5f); the
        // 2/3 itself survives. (No mass-damage spell triple exists in the DSL.)
        Critter("zc_plague", "{\"kind\":\"static\",\"static\":\"modifyPT\",\"target\":\"eachCreature\",\"duration\":\"indefinite\",\"power\":-1,\"toughness\":-1}")
            .Replace("\"power\":1,\"toughness\":1,\"abilities\"", "\"power\":2,\"toughness\":3,\"abilities\""),
    };

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in D1SbaLoopTests.Db().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", Mine) + "]}").All)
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
        TestHelpers.AdvanceRamping(eng, 3 * decks.Length);
        return eng;
    }

    /// <summary>Cast a no-target card in `p`'s next Main1 (untapped lands) and leave it on the stack.</summary>
    private static void CastNoResolve(GameEngine eng, int p, string id)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == p && e.Pending is PriorityActionRequest);
        TestHelpers.GoToMainFor(eng, p);
        TestHelpers.DrawUntilHas(eng, p, id, 1);
        TestHelpers.GoToMainFor(eng, p);
        int c = TestHelpers.HandCardOf(eng, p, id);
        if (c < 0) throw new Exception($"CastNoResolve: {p} never drew {id}.");
        TestHelpers.PlayLandThenTapAll(eng, p);
        TestHelpers.Cast(eng, p, c);
    }

    /// <summary>Pass priority (answering nothing else) until a 616.1 order request is pending, or the stack is empty.</summary>
    private static ReplacementOrderRequest? PassUntilOrderOrEmpty(GameEngine eng)
    {
        for (int i = 0; i < 50; i++)
        {
            if (eng.Pending is ReplacementOrderRequest ror) return ror;
            if (eng.State.IsGameOver || eng.State.Stack.IsEmpty) return null;
            if (eng.Pending is PriorityActionRequest pr)
                Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception("PassUntilOrderOrEmpty: no progress");
    }

    private static List<StateBasedActionsEvent> Markers(GameEngine eng) => eng.Log.OfType<StateBasedActionsEvent>().ToList();
    private static int Pos(GameEngine eng, GameEvent e) => eng.Log.Select((x, i) => (x, i)).First(t => ReferenceEquals(t.x, e)).i;
    private static int Index(GameEngine eng, Func<GameEvent, bool> f) => eng.Log.Select((e, i) => (e, i)).First(x => f(x.e)).i;
    private static ObjectMovedZoneEvent MoveOf(GameEngine eng, int id) => eng.Log.OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == id);
    private static string Acts(StateBasedActionsEvent m) => string.Join(",", m.Actions.Select(a => $"{a.Rule}:{(a.ObjectId?.ToString() ?? "P" + a.PlayerIndex)}"));

    private static readonly FieldInfo BatchField = typeof(GameEngine).GetField("_sbaBatch", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static bool HasBatch(GameEngine eng) => BatchField.GetValue(eng) != null;

    // 1 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Batch_TwoLethal_OneMarkerTwoMoves()
    {
        var eng = Game(9601, new[] { ("zd_vanilla", 16) }, new[] { ("zc_plague", 16) });
        int a = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        int b = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        TestHelpers.SetupCreature(eng, 1, "zc_plague"); // its -1/-1 makes the 1/1s toughness 0 in one check
        var ms = Markers(eng);
        Assert.Equal(1, ms.Count, "one 704.3 check acted");
        Assert.Equal($"704.5f:{a},704.5f:{b}", Acts(ms[0]), "the marker lists both members, in battlefield order");
        int mk = Pos(eng, ms[0]);
        Assert.True(eng.Log[mk + 1] is ObjectMovedZoneEvent m1 && m1.OldObjectId == a && eng.Log.Skip(mk + 2).OfType<ObjectMovedZoneEvent>().First().OldObjectId == b,
            "the marker is the group's first event (I16), then the two moves in battlefield order");
        Assert.True(MoveOf(eng, a).NewObject.Zone == Zone.Graveyard && MoveOf(eng, b).NewObject.Zone == Zone.Graveyard, "both died");
        Assert.False(HasBatch(eng) || D1SbaLoopTests.HasMark(eng), "no batch memory survives");
        Check(eng);
    }

    // 2: INT-3 --------------------------------------------------------------------------------------------------------
    private static (GameEngine eng, int rest, int van) RestAndVanilla(bool restFirst, GameEngine.SbaAblation abl)
    {
        var eng = Game(restFirst ? 9602UL : 9612UL, new[] { ("zorvax_rest", 8), ("zd_vanilla", 8) }, new[] { ("zc_plague", 16) });
        int rest, van;
        if (restFirst) { rest = TestHelpers.SetupCreature(eng, 0, "zorvax_rest"); van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla"); }
        else { van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla"); rest = TestHelpers.SetupCreature(eng, 0, "zorvax_rest"); }
        eng.TestSbaAblation = abl;
        TestHelpers.SetupCreature(eng, 1, "zc_plague"); // its -1/-1 makes the 1/1s toughness 0 in one check
        return (eng, rest, van);
    }

    [MtgTest]
    public static void Test_D1Batch_Int3_DyingSourceStillReplaces_BothMemberOrders()
    {
        foreach (bool restFirst in new[] { true, false })
        {
            var (eng, rest, van) = RestAndVanilla(restFirst, GameEngine.SbaAblation.None);
            var ms = Markers(eng);
            Assert.Equal(1, ms.Count, "one check");
            Assert.Equal(restFirst ? $"704.5f:{rest},704.5f:{van}" : $"704.5f:{van},704.5f:{rest}", Acts(ms[0]), "member order = battlefield order");
            Assert.True(MoveOf(eng, rest).NewObject.Zone == Zone.Exile, $"restFirst={restFirst}: the source's own death is replaced (it exists immediately before)");
            Assert.True(MoveOf(eng, van).NewObject.Zone == Zone.Exile, $"restFirst={restFirst}: INT-3: the other member is exiled too, even after its source left");
            Assert.Equal(2, eng.Log.OfType<ReplacementAppliedEvent>().Count(r => r.Kind == "moveZone"), "two applications");
            int retired = Index(eng, e => e is ReplacementRetiredEvent rr && rr.Reason.StartsWith("source left the battlefield"));
            Assert.True(retired > Pos(eng, MoveOf(eng, rest)) && retired > Pos(eng, MoveOf(eng, van)),
                "the source's retirement is logged at the batch end, after every member's move");
            Check(eng);
        }
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_NoLookBack_LaterMemberDies()
    {
        var (eng, rest, van) = RestAndVanilla(true, GameEngine.SbaAblation.NoReplacementLookBack);
        Assert.True(MoveOf(eng, rest).NewObject.Zone == Zone.Exile, "the source itself is still replaced (on the battlefield when it moves)");
        Assert.True(MoveOf(eng, van).NewObject.Zone == Zone.Graveyard, "ablated: without the look-back the later member dies normally (INT-3 is load-bearing)");
    }

    // 3: 104.4a -------------------------------------------------------------------------------------------------------
    private static GameEngine Doom(GameEngine.SbaAblation abl)
    {
        var eng = Game(9603, new[] { ("zc_doom", 16) }, new[] { ("forest", 16) });
        eng.TestSbaAblation = abl;
        CastNoResolve(eng, 0, "zc_doom");
        TestHelpers.ResolveAll(eng);
        return eng;
    }

    [MtgTest]
    public static void Test_D1Batch_TwoPlayerDoubleLoss_IsADraw()
    {
        var eng = Doom(GameEngine.SbaAblation.None);
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "104.4a: both lose simultaneously, the game is a draw");
        Assert.True(eng.State.Losers.Contains(0) && eng.State.Losers.Contains(1), "both players lost");
        var ms = Markers(eng);
        Assert.Equal(1, ms.Count, "one check");
        Assert.Equal("704.5a:P0,704.5a:P1", Acts(ms[0]), "both losses in one marker, seat order");
        Check(eng);
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_OnePerPass_DoubleLossHasAWinner()
    {
        var eng = Doom(GameEngine.SbaAblation.OnePerPass);
        Assert.True(eng.State.IsGameOver && eng.State.Winner == 1, "ablated: one action per check, P0 loses first and P1 wins (104.4a is load-bearing)");
    }

    // 4: 800.4a -------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Batch_LossWithOwnLethalCreature_DiesThenLeaves()
    {
        var eng = Game(9604, new[] { ("zc_imp", 8), ("zc_pact", 8) }, new[] { ("zd_vanilla", 16) }, new[] { ("forest", 16) });
        int a1 = TestHelpers.SetupCreature(eng, 1, "zd_vanilla");
        int a2 = TestHelpers.SetupCreature(eng, 1, "zd_vanilla");
        int imp = TestHelpers.SetupCreature(eng, 0, "zc_imp");
        CastNoResolve(eng, 0, "zc_pact");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.State.Players[0].Life, "setup: P0 at 1 life");
        var dar = TestHelpers.PassToDeclare(eng, 1);
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(a1, 0), new AttackAssignment(a2, 0)))), "P1 attacks P0 with both");
        TestHelpers.FinishCombat(eng, dbr => dbr.PlayerIndex == 0 ? ImmutableArray.Create(new BlockAssignment(imp, a1)) : ImmutableArray<BlockAssignment>.Empty);
        // One combat damage step: the imp and a1 trade, a2 takes P0 to 0. One 704.3 check holds all three actions.
        var ms = Markers(eng);
        Assert.Equal(1, ms.Count, "one check");
        Assert.Equal($"704.5g:{a1},704.5g:{imp},704.5a:P0", Acts(ms[0]), "the deaths and the loss are one event: moves in battlefield order, then the loss");
        var mv = MoveOf(eng, imp);
        Assert.True(mv.NewObject.Zone == Zone.Graveyard && mv.LastKnown.DefinitionId == "zc_imp" && mv.LastKnown.ControllerIndex == 0,
            "the creature dies (graveyard, LKI logged) before its controller leaves");
        int moved = Pos(eng, mv);
        int queued = Index(eng, e => e is TriggerQueuedEvent q && q.Trigger.SourceObjectId == imp);
        int lost = Index(eng, e => e is PlayerLostEvent l && l.PlayerIndex == 0);
        Assert.True(moved < queued && queued < lost, "its dies trigger is queued from the LKI, then the loss");
        // 800.4a: when a player leaves the game, all objects they own leave too and any abilities they control cease to exist:
        // the queued dies trigger is removed and never put on the stack.
        Assert.False(eng.Log.OfType<TriggerPlacedEvent>().Any(t => t.DefinitionId == "zc_imp"), "800.4a: the loser's dies trigger is dropped");
        Assert.False(eng.State.QueuedTriggers.Any(t => t.Controller == 0) || eng.State.Objects.Values.Any(o => o.OwnerIndex == 0), "800.4a: nothing of P0's remains");
        Assert.False(eng.State.IsGameOver, "two players remain");
        Check(eng);
    }

    // 5: 603.10a ------------------------------------------------------------------------------------------------------
    private static GameEngine MonkAndImp(GameEngine.SbaAblation abl)
    {
        var eng = Game(9605, new[] { ("zc_monk", 8), ("zc_imp", 8) }, new[] { ("zc_plague", 16) });
        TestHelpers.SetupCreature(eng, 0, "zc_monk"); // first on the battlefield: it leaves first in the batch
        TestHelpers.SetupCreature(eng, 0, "zc_imp");
        eng.TestSbaAblation = abl;
        TestHelpers.SetupCreature(eng, 1, "zc_plague"); // its -1/-1 makes the 1/1s toughness 0 in one check
        return eng;
    }

    [MtgTest]
    public static void Test_D1Batch_RemoveAllAbilitiesSourceDiesWithIt_NoDiesTrigger()
    {
        var eng = MonkAndImp(GameEngine.SbaAblation.None);
        Assert.Equal(1, Markers(eng).Count, "monk and imp die in one check");
        Assert.Equal(2, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.Reason.StartsWith("704.5f")), "both died");
        Assert.False(eng.Log.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.DefinitionId == "zc_imp"),
            "603.10a: looked back at S0 the imp had no abilities, so no dies trigger");
        Check(eng);
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_LiveTriggerView_DiesTriggerFires()
    {
        var eng = MonkAndImp(GameEngine.SbaAblation.NoTriggerLookBack);
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.DefinitionId == "zc_imp"),
            "ablated: the live view after the monk left lets the imp's dies trigger fire (the S0 view is load-bearing)");
    }

    // 6: INT-1 with a mixed batch ---------------------------------------------------------------------------------------
    private static (GameEngine eng, int skip, int van) Mixed(GameEngine.SbaAblation abl)
    {
        var eng = Game(9606, new[] { ("zd_skip_you", 16) }, new[] { ("zd_vanilla", 8), ("zc_plague", 8) });
        int skip = TestHelpers.SetupCreature(eng, 0, "zd_skip_you"); // first on the battlefield
        int van = TestHelpers.SetupCreature(eng, 1, "zd_vanilla");
        eng.TestSbaAblation = abl;
        TestHelpers.SetupCreature(eng, 1, "zc_plague"); // its -1/-1 makes the 1/1s toughness 0 in one check
        return (eng, skip, van);
    }

    [MtgTest]
    public static void Test_D1Batch_MixedBatch_NoDrawThenDraw()
    {
        var (eng, skip, van) = Mixed(GameEngine.SbaAblation.None);
        var ms = Markers(eng);
        Assert.Equal(2, ms.Count, "two checks acted");
        Assert.Equal($"704.5f:{skip},704.5f:{van}", Acts(ms[0]), "check 1: the skip and the death together; progress, no draw");
        Assert.Equal($"704.5f:{skip}", Acts(ms[1]), "check 2: only the skipped member");
        int died = Pos(eng, MoveOf(eng, van));
        int end = Index(eng, e => e is GameEndedEvent);
        Assert.True(Pos(eng, ms[0]) < died && died < Pos(eng, ms[1]) && Pos(eng, ms[1]) < end,
            "the unprotected creature died in check 1; check 2 is the fixed point; then the draw");
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null && eng.State.Battlefield.Contains(skip), "104.4b: a draw, the skipper stays");
        Check(eng);
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_OnePerPass_DrawsTooEarly()
    {
        var (eng, skip, van) = Mixed(GameEngine.SbaAblation.OnePerPass);
        Assert.True(eng.State.IsGameOver && eng.State.Winner == null, "ablated: the draw comes");
        Assert.True(eng.State.Battlefield.Contains(van), "ablated: one member per check, the skip repeats first and the draw comes before the other creature dies");
    }

    // 7: legend rule (two copies; a third needs two copy effects in one resolution, which the vocabulary cannot express: spells take
    // exactly one effect and copyPermanent has no trigger/activated triple, and SBAs run between resolutions) --------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Batch_LegendRule_CopyToken_OneMarker()
    {
        var eng = Game(9607, new[] { ("zc_legend", 8), ("zc_mirror", 8) }, new[] { ("forest", 16) });
        int leg = TestHelpers.SetupCreature(eng, 0, "zc_legend");
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == 0 && e.Pending is PriorityActionRequest);
        TestHelpers.DrawUntilHas(eng, 0, "zc_mirror", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "zc_mirror"), leg);
        TestHelpers.ResolveAll(eng);
        var tok = eng.Log.OfType<TokenCreatedEvent>().Single().Token.Id;
        var ms = Markers(eng);
        // Slice E1 (704.5d): the repeated check (704.3) then ceases the token in the graveyard, a second marker.
        int grave = eng.Log.OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == tok).NewObject.Id;
        Assert.Equal(2, ms.Count, "the legend-rule check, then the 704.5d check");
        Assert.Equal($"704.5j:{tok}", Acts(ms[0]), "704.5j: every duplicate but the kept one (lowest id) is in the batch");
        Assert.Equal($"704.5d:{grave}", Acts(ms[1]), "704.5d: the copy token in the graveyard ceases to exist");
        Assert.True(eng.State.Battlefield.Contains(leg) && !eng.State.Battlefield.Contains(tok), "the legend is kept, the copy token is put into the graveyard");
        Check(eng);
    }

    // 8: two order requests in one batch -------------------------------------------------------------------------------
    private static GameEngine RestAndHush(GameEngine.SbaAblation abl, out ReplacementOrderRequest first)
    {
        var eng = Game(9608, new[] { ("zorvax_rest", 8), ("zorvax_hush", 8) }, new[] { ("zc_plague", 16) });
        TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
        TestHelpers.SetupCreature(eng, 0, "zorvax_hush");
        eng.TestSbaAblation = abl;
        CastNoResolve(eng, 1, "zc_plague");
        first = PassUntilOrderOrEmpty(eng) ?? throw new Exception("setup: no order request");
        return eng;
    }

    private static ReplacementOrderResponse Answer(GameEngine eng, ReplacementOrderRequest r)
        => new(r.RequestId, r.PlayerIndex, r.CandidateReplacementIds.OrderByDescending(id => id).ToImmutableArray());

    [MtgTest]
    public static void Test_D1Batch_TwoOrderRequestsInOneBatch_ReexecuteAndTrap()
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var eng = RestAndHush(GameEngine.SbaAblation.None, out var r1);
            Assert.True(D1SbaLoopTests.HasMark(eng) && HasBatch(eng), "mark and batch live across the batch's first pause");
            Check(eng);
            int before = eng.Log.OfType<DecisionLoggedEvent>().Count();
            Must(eng.SubmitDecision(Answer(eng, r1)), "order 1");
            Assert.True(eng.Pending is ReplacementOrderRequest r2 && r2.RequestId != r1.RequestId && r2.CandidateReplacementIds.Length == 2,
                "the second member asks its own order (its candidates include the first member's, INT-3)");
            var r2b = (ReplacementOrderRequest)eng.Pending!;
            Assert.Equal(1, Markers(eng).Count, "still one batch");
            Assert.True(D1SbaLoopTests.HasMark(eng) && HasBatch(eng), "mark and batch live across the second pause (CheckSbaMark held at the submit)");
            Check(eng);
            // Re-execute to the first pause, then answer both the same way.
            var re = D1SbaLoopTests.Reexecute(eng.Log, Db(), before);
            Assert.True(re.Pending is ReplacementOrderRequest q1 && q1.RequestId == r1.RequestId && q1.CandidateReplacementIds.SequenceEqual(r1.CandidateReplacementIds),
                "the re-executed engine is paused on the same first request");
            Must(re.SubmitDecision(Answer(re, r1)), "re: order 1");
            Assert.True(re.Pending is ReplacementOrderRequest q2 && q2.RequestId == r2b.RequestId && q2.CandidateReplacementIds.SequenceEqual(r2b.CandidateReplacementIds),
                "and then on the same second request");
            Must(eng.SubmitDecision(Answer(eng, r2b)), "order 2");
            Must(re.SubmitDecision(Answer(re, r2b)), "re: order 2");
            Assert.False(HasBatch(eng) || HasBatch(re), "the batch ended");
            Assert.Equal(2, eng.Log.OfType<DecisionLoggedEvent>().Count(d => d.Response is ReplacementOrderResponse), "two order requests in the batch");
            Assert.True(GameSerialization.StatesEqual(eng.State, re.State) && eng.Log.Count == re.Log.Count, "the re-executed engine continues identically");
            Check(eng);
            Check(re);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_StaleMarkRequest_TrapTrips()
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var eng = RestAndHush(GameEngine.SbaAblation.NoMarkRequestUpdate, out var r1);
            string? msg = null;
            try { eng.SubmitDecision(Answer(eng, r1)); }
            catch (InvalidOperationException ex) { msg = ex.Message; }
            Assert.True(msg != null && msg.StartsWith("D1: SBA fixed-point mark outlived its pass"),
                "ablated: the mark still names the first request while the second is pending, and the trap trips at the submit (got: " + (msg ?? "no throw") + ")");
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    // D1 cleanup, 704.5j by DerivedController -------------------------------------------------------------------------------
    private static (GameEngine eng, int l0, int l1) Seized(GameEngine.SbaAblation abl)
    {
        var eng = Game(9610, new[] { ("zc_legend", 8), ("zc_gain", 8) }, new[] { ("zc_legend", 16) });
        int l0 = TestHelpers.SetupCreature(eng, 0, "zc_legend");
        int l1 = TestHelpers.SetupCreature(eng, 1, "zc_legend"); // same name, other controller: no legend rule yet
        Assert.Equal(0, Markers(eng).Count, "setup: legends under different controllers do not collide");
        eng.TestSbaAblation = abl;
        TestHelpers.SetupCreature(eng, 0, "zc_gain"); // "each creature is controlled by you": P1's legend comes under P0
        return (eng, l0, l1);
    }

    [MtgTest]
    public static void Test_D1Batch_LegendRule_UsesDerivedController()
    {
        var (eng, l0, l1) = Seized(GameEngine.SbaAblation.None);
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects.TryGetValue(l1, out var o1) ? o1 : eng.State.Objects[l0], eng.State, eng.Cards) == 0 ? 0 : 1, "setup: the derived controller of the seized legend is P0");
        var ms = Markers(eng);
        Assert.Equal(1, ms.Count, "one check");
        Assert.Equal($"704.5j:{l1}", Acts(ms[0]), "704.5j: P0 controls two legends named alike (layer 2 result); the later one goes");
        Assert.True(eng.State.Battlefield.Contains(l0) && !eng.State.Battlefield.Contains(l1), "the lowest id is kept");
        Check(eng);
    }

    [MtgTest]
    public static void Test_D1Batch_Ablation_StoredControllerLegend_BothStay()
    {
        var (eng, l0, l1) = Seized(GameEngine.SbaAblation.StoredControllerLegend);
        Assert.Equal(0, Markers(eng).Count, "ablated: stored controllers differ, no legend rule");
        Assert.True(eng.State.Battlefield.Contains(l0) && eng.State.Battlefield.Contains(l1), "ablated: both legends stay (DerivedController is load-bearing)");
    }
}
