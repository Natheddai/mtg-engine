using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Combat-only damage scope (engine 0.2.15, DSL 0.4): the optional
// `replaces.damageScope` qualifier (all|combat, absent = all) on damage
// replacements — the Tangle / Moment's-Peace shape. Loader validation
// (combat pairs with damage only, unknown values rejected, lenient-minor
// loading like the mode precedent), the CandidatesFor arm (combat-scoped
// entries never list on non-combat events; general entries cover both),
// engine execution (combat prevented, non-combat full; exhaustion;
// spell-position Tangle), the 616.1 interaction (a combat-only shield and a
// general shield both covering the same combat event under affected-player
// ordering — both orders legal, consumption attributed per application), the
// describe sentence, check-card pass on both example shapes, the manifest
// flip, and the in-suite v0.3→v0.4 machine proof.
//
// Test-shape rule (from ReplacementTests): every permanent replacement card
// is a deliberately-cast CREATURE (generic {3} unless a probe needs
// otherwise, mono-forest decks) so lands never scramble timestamps.

namespace MtgEngine.Tests;

public static class CombatShieldTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.4\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration, string replacesParams = "", string whileClause = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\""
            + replacesParams + "},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"" + whileClause + "}";

    private static string Combat(string id, string name, int amount)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", "indefinite", ",\"damageScope\":\"combat\""));

    private static string General(string id, string name, int amount)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", "indefinite"));

    private static string Tangle()
        => "{\"id\":\"c_tangle\",\"oracleId\":\"c-tangle\",\"name\":\"Tangle Test\",\"manaCost\":\"{1}{G}\",\"types\":[\"Instant\"],"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\",\"damageScope\":\"combat\"},"
            + "\"instead\":{\"node\":\"preventDamage\",\"amount\":5,\"target\":\"you\"},\"duration\":\"untilEndOfTurn\"}]}";

    private static string Bolt()
        => "{\"id\":\"c_zb\",\"oracleId\":\"c-zb\",\"name\":\"Zap Test\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"targetOpponent\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetOpponent\",\"amount\":2}]}}";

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

    private static readonly List<string> OppBolts =
        TestHelpers.Deck(("mountain", 14), ("forest", 10), ("c_zb", 4), ("grizzly", 2));

    private static readonly List<string> OppBig =
        TestHelpers.Deck(("swamp", 10), ("forest", 14), ("grizzly", 2), ("murder", 2));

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

    private static void AttackFromOpp(GameEngine eng, int attackerId, int defender, int? blockerId = null)
    {
        if (eng.State.Objects.TryGetValue(attackerId, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        if (!dar.LegalAttackers.Any(o => o.CreatureId == attackerId))
            throw new Exception("attacker cannot attack (tapped/sick/illegal)");
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(attackerId, defender))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        if (blockerId.HasValue)
            TestHelpers.FinishCombat(eng, dbr => ImmutableArray.Create(new BlockAssignment(blockerId.Value, attackerId)));
        else
            TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
    }

    private static void CastOppBolt(GameEngine eng, int defender)
    {
        TestHelpers.DrawUntilHas(eng, 1, "c_zb", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 0, 1, 0, 0, 0));
        TestHelpers.TapAllLands(eng, 1);
        int hid = TestHelpers.HandCardOf(eng, 1, "c_zb");
        if (hid < 0) throw new Exception("opponent never drew the bolt");
        TestHelpers.Cast(eng, 1, hid, defender);
        TestHelpers.ResolveAll(eng);
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static int EntryId(GameEngine eng, int sourceId)
        => eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == sourceId).Effect.Id;

    private static void WithManualOrder(Action body)
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { body(); }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    private static ReplacementOrderRequest DriveToReplacementOrder(GameEngine eng, int attackerId, int defender)
    {
        if (eng.State.Objects.TryGetValue(attackerId, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(attackerId, defender))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        for (int i = 0; i < 1200; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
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

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    // --- loader: binds + validation ---

    [MtgTest]
    public static void Test_CombatShield_BindsScope()
    {
        var db = Overlay(Combat("c_cmb", "Peace Watcher", 2), General("c_gen", "Fog Watcher", 3));
        var c = db.Get("c_cmb").Replacements![0];
        Assert.True(db.Get("c_cmb").Supported, db.Get("c_cmb").UnsupportedReason ?? "");
        Assert.Equal("damage", c.ReplacesEvent);
        Assert.Equal("combat", c.DamageScope);
        Assert.Equal(2, c.InsteadAmount);
        Assert.Equal("you", c.InsteadTarget);
        var g = db.Get("c_gen").Replacements![0];
        Assert.True(db.Get("c_gen").Supported, db.Get("c_gen").UnsupportedReason ?? "");
        Assert.Equal("all", g.DamageScope); // absent scope key folds to all
        // Lenient-minor precedent (mode): a 0.2-marked combat card loads too.
        var old = DslLoader.LoadFromJson(Doc(Combat("c_old", "Old Peace", 2)).Replace("\"schemaVersion\":\"0.4\"", "\"schemaVersion\":\"0.2\""));
        Assert.True(old.Get("c_old").Supported, old.Get("c_old").UnsupportedReason ?? "");
        Assert.Equal("combat", old.Get("c_old").Replacements![0].DamageScope);
        // Damage + skip with a combat scope is a coherent shield shape (loads).
        var skip = DslLoader.LoadFromJson(Doc(Critter("c_skip", "Skip Combat", "{3}", 2, 2,
            Repl("damage", "you", "skip", "", "indefinite", ",\"damageScope\":\"combat\"")))).Get("c_skip");
        Assert.True(skip.Supported, skip.UnsupportedReason ?? "");
        Assert.Equal("combat", skip.Replacements![0].DamageScope);
    }

    [MtgTest]
    public static void Test_CombatShield_RejectsBadPairings()
    {
        var cases = new (string id, string ev, string node, string prm, string needle)[]
        {
            ("x_draw", "draw", "skip", "", "damageScope"),
            ("x_dies", "dies", "moveZone", ",\"destination\":\"exile\"", "damageScope"),
            ("x_zone", "zoneChange", "skip", "", "damageScope"),
            ("x_gain", "lifeGain", "skip", "", "damageScope"),
            ("x_loss", "lifeLoss", "skip", "", "damageScope"),
            ("x_bogus", "damage", "preventDamage", ",\"amount\":2,\"target\":\"you\"", "damageScope"),
        };
        foreach (var (id, ev, node, prm, needle) in cases)
        {
            string scopeParam = id == "x_bogus" ? ",\"damageScope\":\"melee\"" : ",\"damageScope\":\"combat\"";
            var dd = DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2,
                Repl(ev, "you", node, prm, "indefinite", scopeParam)))).Get(id);
            Assert.False(dd.Supported, id + " must be unsupported");
            Assert.Contains(dd.UnsupportedReason ?? "", needle);
        }
    }

    // --- the CandidatesFor arm, pinned directly ---

    [MtgTest]
    public static void Test_CombatShield_CandidatesForArm()
    {
        var db = Overlay(Combat("c_cmb", "Peace Watcher", 2), General("c_gen", "Fog Watcher", 3));
        var eng = Fresh2P(db, Mine(("forest", 24), ("c_gen", 4), ("c_cmb", 4)), new List<string>(OppBase), 910);
        int gen = TestHelpers.SetupCreature(eng, 0, "c_gen");
        int cmb = TestHelpers.SetupCreature(eng, 0, "c_cmb");
        int idGen = EntryId(eng, gen), idCmb = EntryId(eng, cmb);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        FuzzTests.ValidateState(eng);
        // Non-combat damage to the controller: only the general shield lists.
        var nonCombat = new DamageDealtEvent(0, bear, 1, 2, 0, null, false, 0, false, null);
        var candsOff = ReplacementEngine.CandidatesFor(nonCombat, eng.State, db);
        Assert.Equal(1, candsOff.Count);
        Assert.Equal(idGen, candsOff[0].Id);
        // Combat damage to the controller: both list, timestamp-then-id.
        var combat = new DamageDealtEvent(0, bear, 1, 2, 0, null, true, 0, false, null);
        var candsOn = ReplacementEngine.CandidatesFor(combat, eng.State, db);
        Assert.Equal(2, candsOn.Count);
        Assert.Equal(idGen, candsOn[0].Id);
        Assert.Equal(idCmb, candsOn[1].Id);
    }

    // --- engine: combat prevented, non-combat full ---

    [MtgTest]
    public static void Test_CombatShield_CombatOnlyIgnoresNonCombat()
    {
        var db = Overlay(Combat("c_cmb", "Peace Watcher", 2), Bolt());
        var eng = Fresh2P(db, Mine(("forest", 24), ("c_cmb", 4)), new List<string>(OppBolts), 911);
        int cmb = TestHelpers.SetupCreature(eng, 0, "c_cmb");
        int idCmb = EntryId(eng, cmb);
        int mark = eng.Log.Count;
        CastOppBolt(eng, 0);
        var zap = eng.Log.Skip(mark).OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientPlayerIndex == 0 && !d.IsCombat);
        Assert.NotNull(zap);
        Assert.Equal(2, zap!.Amount); // combat-only shield ignores non-combat
        Assert.Equal(18, eng.State.Players[0].Life);
        Assert.Equal(0, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idCmb));
        Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idCmb).ShieldRemaining);
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(e => e.Request is ReplacementOrderRequest),
            "single covering shield: fast path, no 616.1 request");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        AttackFromOpp(eng, bear, 0);
        var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev.Amount); // same prevention covers combat
        Assert.Equal(18, eng.State.Players[0].Life);
        // 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention applies to each event separately and is never counted down (before 0.3.31: exhausted 2 -> 0 and retired).
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idCmb), "a static prevention never exhausts");
        Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idCmb).ShieldRemaining);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_CombatShield_GeneralStillCoversBoth()
    {
        var db = Overlay(General("c_gen", "Fog Watcher", 3), Bolt());
        var eng = Fresh2P(db, Mine(("forest", 24), ("c_gen", 4)), new List<string>(OppBolts), 912);
        int gen = TestHelpers.SetupCreature(eng, 0, "c_gen");
        int idGen = EntryId(eng, gen);
        int mark = eng.Log.Count;
        CastOppBolt(eng, 0);
        var zap = eng.Log.Skip(mark).OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientPlayerIndex == 0 && !d.IsCombat);
        Assert.NotNull(zap);
        Assert.Equal(0, zap!.Amount); // absent scope key = all: non-combat prevented
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idGen));
        // 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention applies to each event separately and is never counted down (before 0.3.31: 1 left after the zap, then 1 of 2 combat prevented, life 19, retired).
        Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        AttackFromOpp(eng, bear, 0);
        var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev.Amount); // prevent 3 again, in this event
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idGen), "a static prevention never exhausts");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- 616.1: one combat event, two covering shields, both orders ---

    [MtgTest]
    public static void Test_CombatShield_BothOrdersCoverSameCombatEvent()
    {
        // The user-flagged interaction, tested rather than asserted: a
        // combat-only shield (newer) and a general all-damage shield (older)
        // both cover the same 2-point combat hit. Under 616.1 the affected
        // player (the damage recipient, player 0) may order them either way;
        // both orders are legal and the engine must honor the chosen order,
        // attributing consumption to the entry that actually applied.
        // Order [general, combat]: general prevents both; combat sees 0, no-op.
        {
            var db = Overlay(General("c_gen", "Fog Watcher", 3), Combat("c_cmb", "Peace Watcher", 2));
            var eng = Fresh2P(db, Mine(("forest", 24), ("c_gen", 4), ("c_cmb", 4)), new List<string>(OppBase), 913);
            int gen = TestHelpers.SetupCreature(eng, 0, "c_gen");
            int cmb = TestHelpers.SetupCreature(eng, 0, "c_cmb");
            int idGen = EntryId(eng, gen), idCmb = EntryId(eng, cmb);
            WithManualOrder(() =>
            {
                var req = DriveToReplacementOrder(eng, TestHelpers.SetupCreature(eng, 1, "grizzly"), 0);
                Assert.Equal(0, req.PlayerIndex); // recipient orders
                Assert.Equal(0, req.TargetEventSeq); // unsequenced at propose
                Assert.True(req.CandidateReplacementIds.SequenceEqual(new[] { idGen, idCmb }),
                    "proposed in timestamp-then-id order (general first)");
                int mainMark = eng.Log.Count;
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(idGen, idCmb)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
                Assert.Equal(0, dev.Amount);
                Assert.Equal(20, eng.State.Players[0].Life);
                var apps = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == dev.Seq).ToList();
                Assert.Equal(1, apps.Count); // combat shield sees a fully-prevented remainder: no-op, no log
                Assert.Equal(idGen, apps[0].ReplacementId);
                Assert.Null(apps[0].NewRemaining); // 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention applies to each event separately and is never counted down (before 0.3.31: 1 left)
                Assert.True(dev.Seq < apps[0].Seq, "main event first, applied facts after");
                Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining);
                Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idCmb).ShieldRemaining);
                var logged = eng.Log.Skip(mainMark).OfType<DecisionLoggedEvent>()
                    .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.NotNull(logged);
                Assert.True(((ReplacementOrderResponse)logged!.Response).OrderedReplacementIds.SequenceEqual(new[] { idGen, idCmb }));
                Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
                FuzzTests.ValidateState(eng);
                AssertReplayEqual(eng);
            });
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // Order [combat, general]: combat prevents both; general sees 0, no-op.
        // Same final life, different attribution. (Before 0.3.31 combat also exhausted and retired; 615.10: it stays.)
        {
            var db = Overlay(General("c_gen", "Fog Watcher", 3), Combat("c_cmb", "Peace Watcher", 2));
            var eng = Fresh2P(db, Mine(("forest", 24), ("c_gen", 4), ("c_cmb", 4)), new List<string>(OppBase), 913);
            int gen = TestHelpers.SetupCreature(eng, 0, "c_gen");
            int cmb = TestHelpers.SetupCreature(eng, 0, "c_cmb");
            int idGen = EntryId(eng, gen), idCmb = EntryId(eng, cmb);
            WithManualOrder(() =>
            {
                var req = DriveToReplacementOrder(eng, TestHelpers.SetupCreature(eng, 1, "grizzly"), 0);
                int mainMark = eng.Log.Count;
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(idCmb, idGen)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
                Assert.Equal(0, dev.Amount);
                Assert.Equal(20, eng.State.Players[0].Life);
                var apps = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == dev.Seq).ToList();
                Assert.Equal(1, apps.Count);
                Assert.Equal(idCmb, apps[0].ReplacementId);
                Assert.Null(apps[0].NewRemaining);
                Assert.True(dev.Seq < apps[0].Seq, "main event first, applied facts after");
                Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idCmb), "a static prevention never exhausts");
                Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idCmb).ShieldRemaining);
                Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining);
                var logged = eng.Log.Skip(mainMark).OfType<DecisionLoggedEvent>()
                    .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.NotNull(logged);
                Assert.True(((ReplacementOrderResponse)logged!.Response).OrderedReplacementIds.SequenceEqual(new[] { idCmb, idGen }));
                Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
                FuzzTests.ValidateState(eng);
                AssertReplayEqual(eng);
            });
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
    }

    [MtgTest]
    public static void Test_CombatShield_ExhaustionLeavesGeneral()
    {
        // 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention applies to each event separately and is never counted down: the name is kept for the old->new list (before 0.3.31 the second hit exhausted the combat-only
        // shield and the third was covered by the general one alone, 1 of 2 prevented). Now neither ever exhausts: every hit has
        // both candidates (a 616.1 request each time) and is fully prevented.
        var db = Overlay(General("c_gen", "Fog Watcher", 3), Combat("c_cmb", "Peace Watcher", 2));
        var eng = Fresh2P(db, Mine(("forest", 24), ("c_gen", 4), ("c_cmb", 4)), new List<string>(OppBig), 914);
        int gen = TestHelpers.SetupCreature(eng, 0, "c_gen");
        int cmb = TestHelpers.SetupCreature(eng, 0, "c_cmb");
        int idGen = EntryId(eng, gen), idCmb = EntryId(eng, cmb);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        AttackFromOpp(eng, bear, 0); // auto-answer: proposed (timestamp) order, general first
        var dev1 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev1.Amount);
        Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining);
        Assert.Equal(2, eng.State.ReplacementEffects.First(e => e.Id == idCmb).ShieldRemaining);
        // A second hit ordered combat-first: the combat-only prevention takes it all and stays.
        WithManualOrder(() =>
        {
            var req = DriveToReplacementOrder(eng, bear, 0);
            Assert.Equal(2, req.CandidateReplacementIds.Length);
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idCmb, idGen)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
        });
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == idCmb), "the combat-only prevention is still there");
        int decisionsBefore = eng.Log.OfType<DecisionLoggedEvent>().Count(e => e.Request is ReplacementOrderRequest);
        int appsBefore = eng.Log.OfType<ReplacementAppliedEvent>().Count();
        AttackFromOpp(eng, bear, 0);
        var dev3 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev3.Amount); // general first (auto order) prevents both
        Assert.Equal(decisionsBefore + 1, eng.Log.OfType<DecisionLoggedEvent>().Count(e => e.Request is ReplacementOrderRequest),
            "two covering preventions: a new 616.1 request");
        Assert.Equal(appsBefore + 1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idGen || e.EffectId == idCmb), "neither exhausts");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- Tangle shape: spell-position combat shield ---

    [MtgTest]
    public static void Test_CombatShield_TangleSpell()
    {
        // Tangle: an instant granting "prevent all combat damage" this turn.
        // Finite-shield model: prevent 5 (deferred: no infinite shields yet).
        var db = Overlay(Tangle());
        var eng = Fresh2P(db, Mine(("forest", 20), ("c_tangle", 4)), new List<string>(OppBase), 915);
        TestHelpers.DrawUntilHas(eng, 0, "c_tangle", 1);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var bo) && bo.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        // Cast on the opponent's turn so the same-turn attack lands before cleanup.
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0, 800);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, "c_tangle");
        if (hid < 0) throw new Exception("0 never drew the tangle");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, hid);
        TestHelpers.ResolveAll(eng);
        var created = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().Single();
        var entry = created.Effect;
        Assert.Equal(0, entry.ControllerIndex); // spell-anchored: controller snapshot
        Assert.Equal("combat", entry.DamageScope);
        Assert.Equal(5, entry.ShieldRemaining);
        AttackFromOpp(eng, bear, 0);
        var dev1 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev1.Amount);
        Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == entry.Id).ShieldRemaining);
        // The same entry never lists on non-combat damage (the arm, live).
        var nonCombat = new DamageDealtEvent(0, bear, 1, 2, 0, null, false, 0, false, null);
        Assert.Equal(0, ReplacementEngine.CandidatesFor(nonCombat, eng.State, db).Count);
        var combatEv = new DamageDealtEvent(0, bear, 1, 2, 0, null, true, 0, false, null);
        Assert.Equal(1, ReplacementEngine.CandidatesFor(combatEv, eng.State, db).Count);
        // Expires at the granting turn's cleanup; the next combat is full.
        TestHelpers.GoToMainFor(eng, 0);
        Assert.True(eng.Log.OfType<ReplacementExpiredEvent>().Any(e => e.EffectId == entry.Id), "untilEndOfTurn shield must expire at cleanup");
        Assert.False(eng.State.ReplacementEffects.Any(e => e.Id == entry.Id), "expired shield gone from state");
        AttackFromOpp(eng, bear, 0);
        var dev2 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(2, dev2.Amount);
        Assert.Equal(18, eng.State.Players[0].Life);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- describe + check-card + manifest + schema gate ---

    [MtgTest]
    public static void Test_CombatShield_DescribeGolden()
    {
        var db = Overlay(Combat("c_cmb", "Peace Watcher", 2), General("c_gen", "Fog Watcher", 3), Tangle());
        Assert.Contains(Describe.Card(db.Get("c_cmb")), "If combat damage would be dealt to you, prevent 2 of that damage.");
        Assert.Contains(Describe.Card(db.Get("c_gen")), "If damage would be dealt to you, prevent 3 of that damage.");
        Assert.Contains(Describe.Card(db.Get("c_tangle")), "If combat damage would be dealt to you, prevent 5 of that damage until end of turn.");
    }

    [MtgTest]
    public static void Test_CombatShield_CheckCardPass()
    {
        string cmbOut = OutcomeOf(CheckCard.RunJson(Doc(Combat("c_cmb", "Peace Watcher", 4))), "c_cmb");
        Assert.True(cmbOut.StartsWith("pass"), cmbOut);
        string tanOut = OutcomeOf(CheckCard.RunJson(Doc(Tangle())), "c_tangle");
        Assert.True(tanOut.StartsWith("pass"), tanOut);
    }

    [MtgTest]
    public static void Test_CombatShield_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.35", root.GetProperty("engine").GetString());
        Assert.Equal("0.24", root.GetProperty("dsl").GetString());
        var scopes = root.GetProperty("damageScopes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(scopes.SetEquals(new[] { "all", "combat" }), "damage scopes must be exactly all/combat");
        var events = root.GetProperty("replacesEvents").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(events.SetEquals(new[] { "draw", "damage", "dies", "zoneChange", "lifeGain", "lifeLoss", "entersBattlefield" }), "the six replaces events + C1's entersBattlefield still route");
    }

    [MtgTest]
    public static void Test_CombatShield_SchemaDiffV03V04()
    {
        // In-suite shape of the real v0.3->v0.4 proof (the files are compared
        // headless and the report ships as an artifact): an optional
        // enum-valued `damageScope` key on `replaces` is purely additive, so
        // a minor bump covers it and the gate passes.
        string Old(string ver)
            => "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"replaces\":{\"properties\":{\"scope\":{\"enum\":[\"you\"]}}}}}";
        string addition = ",\"damageScope\":{\"enum\":[\"all\",\"combat\"]}";
        string New(string ver)
            => "{\"$id\":\"https://perchance.org/mtg-engine/schema/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"replaces\":{\"properties\":{\"scope\":{\"enum\":[\"you\"]}" + addition + "}}}}";
        using (var ok = JsonDocument.Parse(SchemaDiff.CompareJson(Old("0.3"), New("0.4"))))
        {
            var r = ok.RootElement;
            Assert.Equal("minor", r.GetProperty("requiredBump").GetString());
            Assert.Equal("minor", r.GetProperty("actualBump").GetString());
            Assert.True(r.GetProperty("versionOk").GetBoolean(), "0.3->0.4 absorbs the damageScope addition");
            Assert.True(r.GetProperty("compatible").GetBoolean());
            Assert.True(r.GetProperty("additions").EnumerateArray().Any(e => (e.GetString() ?? "").Contains("damageScope")),
                "the addition must name damageScope");
            Assert.Equal(0, r.GetProperty("breaking").GetArrayLength());
        }
    }
}
