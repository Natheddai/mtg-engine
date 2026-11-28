using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice J part 3 (ruling 8e30398): Part B hand tests (walkthrough 2026-11-27 §B7). Who takes over, what continues,
/// which request is kept. Every scenario validates state and asserts replay-from-log equality.</summary>
public static class PartBTests
{
    private static string Sorcery(string id, string cost, string effect)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Sorcery\"],"
           + "\"spell\":{\"targets\":\"none\",\"effects\":[" + effect + "]}}";
    // Two damage per opponent, and two damage to each creature opponents control (both fixed sets, 616.1 pauses on a member).
    private static readonly string Fires = Sorcery("pb_fires", "{2}", "{\"node\":\"damage\",\"amount\":2,\"target\":{\"of\":\"player\",\"controller\":\"opponent\",\"mode\":\"each\"}}");
    private static readonly string Sweep = Sorcery("pb_sweep", "{2}", "{\"node\":\"damage\",\"amount\":2,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}");
    // A basic Forest with two self entries (616.1 on its own entry).
    private static readonly string FlipForest = "{\"id\":\"pb_flip_forest\",\"oracleId\":\"pb_flip_forest\",\"name\":\"Flip Forest\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Forest\"],\"abilities\":["
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"},"
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterUntapped\"},\"duration\":\"indefinite\"}]}";

    // A second noncombat prevention shield on a permanent (Fog Shield's ability shape, a different amount).
    private static readonly string Fog2 = "{\"id\":\"pb_fog2\",\"oracleId\":\"pb_fog2\",\"name\":\"Second Fog\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":3,"
        + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":1,\"target\":\"you\"},\"duration\":\"indefinite\"}]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = (FuzzTests.ExamplePool()?.db ?? TestHelpers.Cards()).All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.15\",\"cards\":[" + string.Join(",", Fires, Sweep, FlipForest, Fog2) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static List<string> Mono(string land, params (string, int)[] cards) => LeaveForced.Mono(land, cards);
    private static readonly List<string> Filler = LeaveForced.Filler;
    private static GameEngine Game(params List<string>[] decks) => LeaveForced.GameN(Db(), decks);

    private static void Finish(GameEngine eng, int answers = 400)
    {
        var rng = new Random(3);
        for (int i = 0; i < answers && !eng.State.IsGameOver && eng.Pending != null; i++) LeaveTests.Answer(eng, rng);
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    private static int Resolutions(GameEngine eng, int mark, int stackId)
        => eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Count(e => e.StackId == stackId);

    private static void CastNoTargets(GameEngine eng, int p, string spell)
    {
        TestHelpers.TapAllLands(eng, p);
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, p, spell))));
        if (eng.Pending is ManaPaymentRequest mp) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, p, null)));
    }

    // ------------------------------------------------------------------ B3: the turn carries on

    /// <summary>800.4j/k: the active player leaves in their main phase (3 players). Nothing starts a turn until that turn's
    /// cleanup is over; priority goes to the next player in turn order; no one declares attackers; cleanup still removes
    /// marked damage (514.2); the next turn is the next player's.</summary>
    [MtgTest]
    public static void Test_PB_ActivePlayerLeaves_TurnContinuesToCleanup()
    {
        var eng = Game(Filler, Filler, Filler);
        int g = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.GoToMainFor(eng, 0);
        Assert.Equal(0, eng.State.ActivePlayer);
        eng.TestMarkDamage(g, 1);
        TestHelpers.GoToMainFor(eng, 0);
        int turn = eng.State.TurnNumber, mark = eng.Log.Count;
        eng.LeavePlayer(0);
        Assert.Equal(turn, eng.State.TurnNumber);
        var asked = new List<DecisionRequest>();
        LeaveForced.Until(eng, e => { if (e.Pending != null) asked.Add(e.Pending); return e.Log.Skip(mark).OfType<TurnStartedEvent>().Any(); });
        var after = eng.Log.Skip(mark).ToList();
        int ts = after.FindIndex(e => e is TurnStartedEvent);
        Assert.True(after.Take(ts).OfType<StepAdvancedEvent>().Any(s => s.NewStep == TurnStep.Cleanup), "cleanup ran before the next turn");
        Assert.True(after.Take(ts).OfType<DamageMarkedEvent>().Any(d => d.ObjectId == g && d.NewDamage == 0), "514.2: marked damage wore off");
        Assert.Equal(1, ((TurnStartedEvent)after[ts]).ActivePlayer);
        Assert.Equal(turn + 1, ((TurnStartedEvent)after[ts]).TurnNumber);
        Assert.True(asked.All(r => r.PlayerIndex != 0), "the departed player is never asked");
        Assert.False(asked.Any(r => r is DeclareAttackersRequest), "no one declares attackers on the departed player's turn (508.1)");
        Finish(eng);
    }

    // ------------------------------------------------------------------ B2 `_pendingReplacement`: caster leaves while another orders

    /// <summary>Murder by player 0 on player 2's Grizzly with two Rest-in-Peace-style replacements of player 1's: player 2
    /// orders (616.1). Player 0 concedes: the candidates are unchanged, so it is the same request (B6); the spell keeps
    /// resolving (INT-11): the Grizzly is exiled after the answer, and the departed caster's spell logs no resolution marker.</summary>
    [MtgTest]
    public static void Test_PB_CasterLeaves_OtherPlayerOrders_SameRequest() => CasterLeaves(casterHasSource: false);

    /// <summary>The same, but player 0 also controls a third candidate: it leaves with them, so the order is a new request
    /// (new id, the two remaining candidates), still player 2's.</summary>
    [MtgTest]
    public static void Test_PB_CasterLeaves_OwnSourceAmongCandidates_NewRequest() => CasterLeaves(casterHasSource: true);

    private static void CasterLeaves(bool casterHasSource)
    {
        var p0 = casterHasSource ? Mono("swamp", ("murder", 8), ("rest_peace", 6)) : Mono("swamp", ("murder", 10));
        var eng = Game(p0, Mono("plains", ("rest_peace", 10)), Filler, Filler);
        TestHelpers.SetupCreature(eng, 1, "rest_peace");
        TestHelpers.SetupCreature(eng, 1, "rest_peace");
        if (casterHasSource) TestHelpers.SetupCreature(eng, 0, "rest_peace");
        int g = TestHelpers.SetupCreature(eng, 2, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "murder");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 8);
        int mark = eng.Log.Count;
        LeaveForced.CastAt(eng, 0, "murder", g, TargetType.Permanent);
        int murder = eng.Log.Skip(mark).OfType<SpellCastEvent>().Single().StackId;
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var ro = (ReplacementOrderRequest)LeaveForced.Until(eng, e => e.Pending is ReplacementOrderRequest).Pending!;
            Assert.Equal(2, ro.PlayerIndex);
            Assert.Equal(casterHasSource ? 3 : 2, ro.CandidateReplacementIds.Length);
            eng.LeavePlayer(0);
            var now = (ReplacementOrderRequest)eng.Pending!;
            Assert.Equal(2, now.PlayerIndex);
            if (casterHasSource)
            {
                Assert.True(now.RequestId != ro.RequestId, "a changed candidate set is a new request (B6)");
                Assert.Equal(2, now.CandidateReplacementIds.Length);
            }
            else Assert.Equal(ro.RequestId, now.RequestId);
            LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(now.RequestId, 2, now.CandidateReplacementIds)));
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == g);
            Assert.Equal(Zone.Exile, mv.NewObject.Zone);
            Assert.Equal(0, Resolutions(eng, mark, murder));
            Assert.False(eng.State.Stack.Any(it => it.StackId == murder), "the departed caster's spell left the stack (800.4a)");
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Finish(eng);
    }

    // ------------------------------------------------------------------ B2 `_search`

    private static GameEngine CultivateCast(List<string>? p0 = null)
    {
        var eng = Game(p0 ?? Mono("forest", ("cultivate", 10)), Filler, Filler, Filler);
        TestHelpers.DrawUntilHas(eng, 0, "cultivate");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 12);
        TestHelpers.AutoAnswerSearch = false;
        CastNoTargets(eng, 0, "cultivate");
        return LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest);
    }

    private static int[] FindTwo(GameEngine eng, string first, string second)
    {
        var q = (SearchLibraryRequest)eng.Pending!;
        int a = q.Eligible.First(id => eng.State.Objects[id].DefinitionId == first);
        int b = q.Eligible.First(id => id != a && eng.State.Objects[id].DefinitionId == second);
        LeaveForced.Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ImmutableArray.Create(a, b))));
        return new[] { a, b };
    }

    /// <summary>Player 0's Cultivate is waiting for the assignment of its two found cards; player 2 leaves. Same request,
    /// same found cards; the search isn't offered again and Cultivate resolves once.</summary>
    [MtgTest]
    public static void Test_PB_Cultivate_AssignPending_BystanderLeaves_SameRequest()
    {
        try
        {
            var eng = CultivateCast();
            int mark = eng.Log.Count, cult = eng.State.Stack[^1].StackId;
            var found = FindTwo(eng, "forest", "forest");
            var asg = (AssignFoundCardsRequest)eng.Pending!;
            eng.LeavePlayer(2);
            Assert.True(ReferenceEquals(asg, eng.Pending), "the same assignment request (B6)");
            LeaveForced.Ok(eng.SubmitDecision(new AssignFoundCardsResponse(asg.RequestId, 0, ImmutableArray.Create(found))));
            Assert.Equal(1, Resolutions(eng, mark, cult));
            Assert.Equal(2, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Count(m => found.Contains(m.OldObjectId)));
            Assert.False(eng.Pending is SearchLibraryRequest, "the search is not offered again");
            Finish(eng);
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
    }

    /// <summary>The same with a 616.1 pause on the first move (Flip Forest's two self entries): player 2 leaves; the same
    /// order request; after the answer the other card still goes to hand and Cultivate resolves once.</summary>
    [MtgTest]
    public static void Test_PB_Cultivate_PausedFirstMove_BystanderLeaves_RemainderResumes()
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var eng = CultivateCast(Mono("forest", ("cultivate", 8), ("pb_flip_forest", 6)));
            int mark = eng.Log.Count, cult = eng.State.Stack[^1].StackId;
            var found = FindTwo(eng, "pb_flip_forest", "forest");
            var asg = (AssignFoundCardsRequest)eng.Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new AssignFoundCardsResponse(asg.RequestId, 0, ImmutableArray.Create(found))));
            var ro = (ReplacementOrderRequest)eng.Pending!;
            eng.LeavePlayer(2);
            Assert.Equal(ro.RequestId, eng.Pending!.RequestId);
            LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, 0, ro.CandidateReplacementIds)));
            Assert.Equal(Zone.Hand, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == found[1]).NewObject.Zone);
            Assert.Equal(1, Resolutions(eng, mark, cult));
            Finish(eng);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; TestHelpers.AutoAnswerSearch = true; }
    }

    /// <summary>The searcher leaves mid-search (INT-11): the search does nothing (their library left with them), the rest of
    /// the resolution runs, nothing stays staged, and the departed player's Cultivate logs no marker (its item is gone).</summary>
    [MtgTest]
    public static void Test_PB_SearcherLeavesMidSearch_NothingStaged()
    {
        try
        {
            var eng = CultivateCast();
            int mark = eng.Log.Count, cult = eng.State.Stack[^1].StackId;
            eng.LeavePlayer(0);
            Assert.True(eng.StagedSearch == null, "no search staged");
            Assert.True(eng.Pending is PriorityActionRequest pr && pr.PlayerIndex != 0, "play goes on with the others");
            Assert.False(eng.State.Stack.Any(it => it.StackId == cult));
            Assert.Equal(0, Resolutions(eng, mark, cult));
            Finish(eng);
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
    }

    /// <summary>Ablation ClearAllOnLeave re-creates the reviewer's repro: the search is offered again.</summary>
    [MtgTest]
    public static void Test_PB_Ablation_ClearAllOnLeave_SearchOfferedAgain()
    {
        GameEngine.TestBAblation = GameEngine.BAblation.ClearAllOnLeave;
        try
        {
            var eng = CultivateCast();
            FindTwo(eng, "forest", "forest");
            eng.LeavePlayer(2);
            Assert.True(eng.Pending is SearchLibraryRequest, "ablation: the cleared staging lets Cultivate resolve again");
            Console.WriteLine("  ablation ClearAllOnLeave (hand test): the search is offered again after player 2 leaves");
        }
        finally { GameEngine.TestBAblation = GameEngine.BAblation.None; TestHelpers.AutoAnswerSearch = true; }
    }

    // ------------------------------------------------------------------ B4: remainders touching the leaver

    /// <summary>"Deals 2 damage to each opponent" pauses on player 1 (two prevention shields, 616.1). Player 2 leaves: after
    /// the answer, player 2 is dealt nothing and player 3 is dealt 2 (800.4a; the others' parts happen).</summary>
    [MtgTest]
    public static void Test_PB_DamageSet_LeaverSkipped_OthersDealt()
    {
        var eng = Game(Mono("forest", ("pb_fires", 10)), Mono("plains", ("fog_shield", 5), ("pb_fog2", 5)), Filler, Filler);
        TestHelpers.SetupCreature(eng, 1, "fog_shield");
        TestHelpers.SetupCreature(eng, 1, "pb_fog2");
        TestHelpers.DrawUntilHas(eng, 0, "pb_fires");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 8);
        int life3 = eng.State.Players[3].Life, mark = eng.Log.Count;
        CastNoTargets(eng, 0, "pb_fires");
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var ro = (ReplacementOrderRequest)LeaveForced.Until(eng, e => e.Pending is ReplacementOrderRequest).Pending!;
            Assert.Equal(1, ro.PlayerIndex);
            eng.LeavePlayer(2);
            Assert.Equal(ro.RequestId, eng.Pending!.RequestId);
            LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, 1, ro.CandidateReplacementIds)));
            var dmg = eng.Log.Skip(mark).OfType<DamageDealtEvent>().ToList();
            Assert.False(dmg.Any(d => d.RecipientPlayerIndex == 2), "no damage to a player who left");
            Assert.True(dmg.Any(d => d.RecipientPlayerIndex == 3 && d.Amount == 2), "player 3 is dealt 2");
            Assert.Equal(life3 - 2, eng.State.Players[3].Life);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Finish(eng);
    }

    /// <summary>An SBA batch (two Grizzlies dealt lethal damage together) pauses on one member (player 3's two dies
    /// replacements, 616.1). The other member's controller leaves: that member left the game with them, the paused one is
    /// exiled after the answer, and the batch ends (D1 Part C).</summary>
    [MtgTest]
    public static void Test_PB_SbaBatch_OtherMembersControllerLeaves_BatchCompletes()
    {
        var eng = Game(Mono("forest", ("pb_sweep", 10)), Filler, Filler, Mono("plains", ("rest_peace", 10)));
        int g1 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int g2 = TestHelpers.SetupCreature(eng, 2, "grizzly");
        TestHelpers.SetupCreature(eng, 3, "rest_peace");
        TestHelpers.SetupCreature(eng, 3, "rest_peace");
        TestHelpers.DrawUntilHas(eng, 0, "pb_sweep");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 12);
        int mark = eng.Log.Count;
        CastNoTargets(eng, 0, "pb_sweep");
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var ro = (ReplacementOrderRequest)LeaveForced.Until(eng, e => e.Pending is ReplacementOrderRequest).Pending!;
            int asked = ro.PlayerIndex, other = asked == 1 ? 2 : 1, paused = asked == 1 ? g1 : g2;
            Assert.True(asked is 1 or 2, "a member's controller orders");
            eng.LeavePlayer(other);
            Assert.Equal(ro.RequestId, eng.Pending!.RequestId);
            LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, asked, ro.CandidateReplacementIds)));
            Assert.Equal(Zone.Exile, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == paused).NewObject.Zone);
            Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == (paused == g1 ? g2 : g1)), "the leaver's member left the game, it isn't moved");
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Finish(eng);
    }
}
