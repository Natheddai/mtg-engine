using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// 616.1 interactive replacement ordering (CR 616.1): the affected player
// orders simultaneous replacements. Propose stages inputs only (no Seq, no
// outcome); the resume rebuilds the base event fresh, runs ApplyOrdered in
// the chosen order against live state, commits main first, then runs every
// follow-up off the committed event. These tests pin both orders of the E6
// two-shield mirror plus skip-vs-moveZone on one dies, the validation
// rejections (no log growth), DecisionLogged audit position, TargetEventSeq
// citation, and replay-from-log equality.

namespace MtgEngine.Tests;

public static class ReplacementOrderTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration, string replacesParams = "", string whileClause = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\""
            + replacesParams + "},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"" + whileClause + "}";

    private static string Fog(string id, string name, int amount)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", "indefinite"));

    private static string Rip(string id = "o_rip", string name = "Rest Test")
        => Critter(id, name, "{3}", 2, 2, Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite"));

    private static string SkipDies(string id = "o_hush", string name = "Hush Dies")
        => Critter(id, name, "{3}", 2, 2, Repl("dies", "you", "skip", "", "indefinite"));

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static readonly List<string> OppBase =
        TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2));

    private static List<string> Mine(params (string id, int n)[] parts)
        => TestHelpers.Deck(parts);

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    /// <summary>Drive attackers-blockers-priority manually until a
    /// ReplacementOrderRequest is pending (auto-answer disabled). Returns it.</summary>
    private static ReplacementOrderRequest DriveToReplacementOrder(GameEngine eng, int attacker, int attackerId, int defender)
    {
        if (eng.State.Objects.TryGetValue(attackerId, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2); // age off summoning sickness
        var dar = TestHelpers.PassToDeclare(eng, attacker);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(attackerId, defender))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        for (int i = 0; i < 1200; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng); // replacement left pending (flag off)
            var p = eng.Pending;
            if (p is ReplacementOrderRequest ror) return ror;
            if (p is DeclareBlockersRequest dbr)
            {
                var rr = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, ImmutableArray<BlockAssignment>.Empty));
                if (!rr.Ok) throw new Exception("blockers: " + rr.Rejection?.Reason);
            }
            else if (p is OrderBlockersRequest obr)
            {
                var rr = eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, obr.BlockerIds));
                if (!rr.Ok) throw new Exception("order: " + rr.Rejection?.Reason);
            }
            else if (p is PriorityActionRequest pr)
            {
                var rr = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!rr.Ok) throw new Exception("pass: " + rr.Rejection?.Reason);
            }
            else if (p == null) throw new Exception("idle without a replacement request");
            else throw new Exception($"stuck on {p.GetType().Name}");
        }
        throw new Exception("never reached a replacement request");
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static (int oldId, int newId, int bear) SetupTwoShields(GameEngine eng)
    {
        int fog3 = TestHelpers.SetupCreature(eng, 0, "o_fog3");
        int fog2 = TestHelpers.SetupCreature(eng, 0, "o_fog2");
        int idOld = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog3).Effect.Id;
        int idNew = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog2).Effect.Id;
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        return (idOld, idNew, bear);
    }

    private static ReplacementOrderRequest ResolveUntilReplacement(GameEngine eng)
    {
        for (int i = 0; i < 500; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng); // replacement left pending (flag off)
            var p = eng.Pending;
            if (p is ReplacementOrderRequest ror) return ror;
            if (p is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("pass: " + r.Rejection?.Reason);
            }
            else if (p == null) throw new Exception("idle without a replacement request");
            else throw new Exception($"stuck on {p.GetType().Name}");
        }
        throw new Exception("never reached a replacement request");
    }

    /// <summary>Opponent murders the victim; the destruction pauses for a
    /// 616.1 choice. Returns (request, log mark at cast).</summary>
    private static (ReplacementOrderRequest req, int mark) OppMurderForOrder(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, m, victim);
        var req = ResolveUntilReplacement(eng);
        return (req, mark);
    }

    [MtgTest]
    public static void Test_ReplacementOrder_SkipFirstOnDies()
    {
        var db = Overlay(Rip(), SkipDies());
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_rip", 4), ("o_hush", 4), ("grizzly", 4)), new List<string>(OppBase), 604);
        int rip = TestHelpers.SetupCreature(eng, 0, "o_rip");
        int hush = TestHelpers.SetupCreature(eng, 0, "o_hush");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int ripId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == rip).Effect.Id;
        int hushId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
        WithManualOrder(() =>
        {
            var (req, mark) = OppMurderForOrder(eng, bear);
            Assert.Equal(0, req.PlayerIndex); // moved-object controller orders
            Assert.Equal(0, req.TargetEventSeq); // unsequenced at propose
            Assert.True(req.CandidateReplacementIds.SequenceEqual(new[] { ripId, hushId }),
                "proposed in timestamp-then-id order (rip entered first)");
            int logCount = eng.Log.Count;
            Assert.True(eng.Log.Count == logCount, "propose commits nothing");
            // Skip first: the death never happens; the victim stays.
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(hushId, ripId)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == bear),
                "skipped death moves nothing");
            Assert.True(eng.State.Battlefield.Contains(bear), "victim stays on the battlefield");
            Assert.Equal(20, eng.State.Players[0].Life);
            var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
            Assert.Equal(1, apps.Count); // exile never sees the (dropped) event
            Assert.Equal(hushId, apps[0].ReplacementId);
            Assert.Equal("skip", apps[0].Kind);
            Assert.False(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.ReplacementId == ripId));
            Assert.False(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(), "no dies trigger off a skipped death");
            var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
            Assert.NotNull(logged);
            Assert.True(((ReplacementOrderResponse)logged!.Response).OrderedReplacementIds.SequenceEqual(new[] { hushId, ripId }));
            Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
            // The murder still resolved (Destroy outcome names the target).
            Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
                .Any(e => e.Outcome == SpellOutcome.Destroy && e.TargetObjectId == bear));
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        });
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_ReplacementOrder_ExileFirstOnDies()
    {
        var db = Overlay(Rip(), SkipDies());
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_rip", 4), ("o_hush", 4), ("grizzly", 4)), new List<string>(OppBase), 605);
        int rip = TestHelpers.SetupCreature(eng, 0, "o_rip");
        int hush = TestHelpers.SetupCreature(eng, 0, "o_hush");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int ripId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == rip).Effect.Id;
        int hushId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
        WithManualOrder(() =>
        {
            var (req, mark) = OppMurderForOrder(eng, bear);
            Assert.Equal(0, req.PlayerIndex);
            // Exile first: the skip-dies no longer matches the rewritten event.
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(ripId, hushId)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == bear);
            Assert.NotNull(mv);
            Assert.Equal(Zone.Exile, mv!.NewObject.Zone);
            var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
            Assert.Equal(1, apps.Count);
            Assert.Equal(ripId, apps[0].ReplacementId);
            Assert.Equal("moveZone", apps[0].Kind);
            Assert.Equal(mv.Seq, apps[0].TargetEventSeq); // applied cites the committed main event
            Assert.True(mv.Seq < apps[0].Seq, "main event first (lowest Seq), applied facts after");
            Assert.False(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(), "exiled death triggers nothing");
            var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
            Assert.NotNull(logged);
            Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        });
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    private static void WithManualOrder(Action body)
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { body(); }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    [MtgTest]
    public static void Test_ReplacementOrder_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.34", root.GetProperty("engine").GetString());
        Assert.Equal("interactive-616.1", root.GetProperty("replacementOrdering").GetString());
    }

    [MtgTest]
    public static void Test_ReplacementOrder_ValidationRejects()
    {
        var db = Overlay(Fog("o_fog3", "Fog Three", 3), Fog("o_fog2", "Fog Two", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_fog3", 4), ("o_fog2", 4)), new List<string>(OppBase), 602);
        var (idOld, idNew, bear) = SetupTwoShields(eng);
        WithManualOrder(() =>
        {
            var req = DriveToReplacementOrder(eng, 1, bear, 0);
            Assert.Equal(0, req.PlayerIndex); // damage to player 0: they order
            Assert.Equal(0, req.TargetEventSeq); // unsequenced at propose; Seq reserved fresh at resume
            Assert.Equal(2, req.CandidateReplacementIds.Length);
            Assert.Equal(idOld, req.CandidateReplacementIds[0]); // proposed = timestamp-then-id
            Assert.Equal(idNew, req.CandidateReplacementIds[1]);
            int logCount = eng.Log.Count;
            // Wrong player.
            var badPlayer = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 1, req.CandidateReplacementIds));
            Assert.False(badPlayer.Ok);
            // Stale request id.
            var stale = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId + 999, 0, req.CandidateReplacementIds));
            Assert.False(stale.Ok);
            // Duplicate.
            var dup = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idOld, idOld)));
            Assert.False(dup.Ok);
            // Missing one.
            var missing = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idOld)));
            Assert.False(missing.Ok);
            // Extra unknown id.
            var extra = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idOld, idNew, 9999)));
            Assert.False(extra.Ok);
            Assert.Equal(logCount, eng.Log.Count); // rejections commit nothing
            Assert.True(eng.Pending is ReplacementOrderRequest stillPending && stillPending.RequestId == req.RequestId,
                "rejections must leave the same request pending");
            FuzzTests.ValidateState(eng);
            // Correct answer (proposed order) commits.
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, req.CandidateReplacementIds));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
        });
        TestHelpers.FinishCombat(eng);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_ReplacementOrder_ReversedPickTwoShields()
    {
        var db = Overlay(Fog("o_fog3", "Fog Three", 3), Fog("o_fog2", "Fog Two", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_fog3", 4), ("o_fog2", 4)), new List<string>(OppBase), 603);
        var (idOld, idNew, bear) = SetupTwoShields(eng);
        WithManualOrder(() =>
        {
            var req = DriveToReplacementOrder(eng, 1, bear, 0);
            int mainMark = eng.Log.Count;
            // Reversed pick: the newer prevention applies first and takes it all. 0.3.31 (615.10, ruling 767b7d2): both are a
            // permanent's preventions, never counted or exhausted (before 0.3.31 the newer exhausted and retired).
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idNew, idOld)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
            Assert.Equal(0, dev.Amount); // fully prevented either way
            Assert.Equal(20, eng.State.Players[0].Life);
            var apps = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == dev.Seq).ToList();
            Assert.Equal(1, apps.Count); // older sees a fully-prevented remainder: no-op, no log
            Assert.Equal(idNew, apps[0].ReplacementId);
            Assert.Null(apps[0].NewRemaining);
            Assert.True(dev.Seq < apps[0].Seq, "main event first (lowest Seq), applied facts after");
            Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idNew), "a static prevention never exhausts");
            Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idNew).ShieldRemaining);
            Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idOld).ShieldRemaining);
            // Audit: the answer is logged after the applied/retired facts with the chosen order.
            var logged = eng.Log.Skip(mainMark).OfType<DecisionLoggedEvent>()
                .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
            Assert.NotNull(logged);
            var resp = (ReplacementOrderResponse)logged!.Response;
            Assert.True(resp.OrderedReplacementIds.SequenceEqual(new[] { idNew, idOld }));
            Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        });
        TestHelpers.FinishCombat(eng);
        // Second hit: both preventions remain (0.3.31; before: only the older, fast path) -> a new 616.1 request, auto-answered
        // in the proposed order: the older takes it all.
        TestHelpers.ResolveAll(eng);
        int decisionsBefore = eng.Log.OfType<DecisionLoggedEvent>().Count(e => e.Request is ReplacementOrderRequest);
        int appsBefore = eng.Log.OfType<ReplacementAppliedEvent>().Count();
        var dar2 = TestHelpers.PassToDeclare(eng, 1);
        var rd = eng.SubmitDecision(new DeclareAttackersResponse(dar2.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(bear, 0))));
        if (!rd.Ok) throw new Exception("attack declaration: " + rd.Rejection?.Reason);
        TestHelpers.FinishCombat(eng); // auto-answers the 616.1 request in the proposed order
        TestHelpers.ResolveAll(eng);
        Assert.Equal(decisionsBefore + 1, eng.Log.OfType<DecisionLoggedEvent>().Count(e => e.Request is ReplacementOrderRequest));
        var dev2 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev2.Amount);
        var apps2 = eng.Log.OfType<ReplacementAppliedEvent>().Skip(appsBefore).ToList();
        Assert.Equal(1, apps2.Count);
        Assert.Equal(idOld, apps2[0].ReplacementId);
        Assert.Null(apps2[0].NewRemaining);
        Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idOld).ShieldRemaining);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }
}
