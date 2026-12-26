using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Cross-kind instead pairings (engine 0.2.16, DSL 0.5): draw→token
// (Hullbreacher shape), damage→draw, damage→gainLife (flat), damage→token.
// The answered rule question first: an emitting edge reads the
// ALREADY-REDUCED amount in cur at its turn in the 616.1 pass (CR 616.1f
// sequential application), fixed substituted count, beneficiary is the entry
// controller, gated on a positive remainder — a fully-prevented remainder is
// a no-op (no application, no emission). The proof test below pins exactly
// that: one general preventDamage shield plus one damage→draw emitter on the
// same combat event, both orders, asserting genuinely different outcomes (a
// draw that exists in one order and not in the other) — not shared-outcome
// attribution like the 0.2.15 combat-only/general pair.
//
// Test-shape rule (from ReplacementTests): every permanent replacement card
// is a deliberately-cast CREATURE (generic {3} unless a probe needs
// otherwise, mono-forest decks) so lands never scramble timestamps.

namespace MtgEngine.Tests;

public static class CrossKindInsteadTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.5\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration, string replacesParams = "", string whileClause = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\""
            + replacesParams + "},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"" + whileClause + "}";

    private static string TokenSpec(string name, int p, int t, string sub)
        => "\"token\":{\"name\":\"" + name + "\",\"power\":" + p + ",\"toughness\":" + t
            + ",\"types\":[\"Creature\"],\"subtypes\":[\"" + sub + "\"]}";

    private static string General(string id = "x_gen", string name = "Fog Watcher", int amount = 3)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", "indefinite"));

    private static string DamageToDraw(string id = "x_dd", string name = "Pain Scholar", int amount = 2)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "draw", ",\"amount\":" + amount, "indefinite"));

    private static string DamageToGain(string id = "x_dg", string name = "Pain Mend", int amount = 3)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "gainLife", ",\"amount\":" + amount, "indefinite"));

    private static string DamageToToken(string id = "x_dt", string name = "Pain Muster", int amount = 2)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "createToken", ",\"amount\":" + amount + "," + TokenSpec("Soldier", 1, 1, "Soldier"), "indefinite"));

    private static string DrawToToken(string id = "x_ht", string name = "Hoarder", int amount = 1, string scope = "you")
        => Critter(id, name, "{3}", 2, 2, Repl("draw", scope, "createToken", ",\"amount\":" + amount + "," + TokenSpec("Soldier", 1, 1, "Soldier"), "indefinite"));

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

    private static void WithManualOrder(Action body)
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { body(); }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static int EntryId(GameEngine eng, int sourceObjectId)
        => eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == sourceObjectId).Effect.Id;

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

    // --- loader: binds ---

    [MtgTest]
    public static void Test_CrossKind_LoaderBinds()
    {
        var db = Overlay(DrawToToken(), DamageToDraw(), DamageToGain(), DamageToToken());
        var ht = db.Get("x_ht").Replacements![0];
        Assert.True(db.Get("x_ht").Supported, db.Get("x_ht").UnsupportedReason ?? "");
        Assert.Equal("draw", ht.ReplacesEvent);
        Assert.Equal("createToken", ht.InsteadNode);
        Assert.Equal(1, ht.InsteadAmount);
        Assert.NotNull(ht.InsteadTokenId);
        Assert.True(db.TryGet(ht.InsteadTokenId!, out var tok) && tok != null && tok.IsCreature, "token def must resolve to a creature");
        Assert.Equal("damage", db.Get("x_dd").Replacements![0].ReplacesEvent);
        Assert.Equal("draw", db.Get("x_dd").Replacements![0].InsteadNode);
        Assert.Equal(2, db.Get("x_dd").Replacements![0].InsteadAmount);
        Assert.False(db.Get("x_dd").Replacements![0].InsteadDoubles);
        Assert.Equal("gainLife", db.Get("x_dg").Replacements![0].InsteadNode);
        Assert.Equal(3, db.Get("x_dg").Replacements![0].InsteadAmount);
        Assert.Equal("createToken", db.Get("x_dt").Replacements![0].InsteadNode);
        Assert.Equal(2, db.Get("x_dt").Replacements![0].InsteadAmount);
        Assert.NotNull(db.Get("x_dt").Replacements![0].InsteadTokenId);
        // Lenient-minor precedent (mode, damageScope): a 0.4-marked cross-kind card loads too.
        var old = DslLoader.LoadFromJson(Doc(DamageToDraw()).Replace("\"schemaVersion\":\"0.5\"", "\"schemaVersion\":\"0.4\""));
        Assert.True(old.Get("x_dd").Supported, old.Get("x_dd").UnsupportedReason ?? "");
    }

    // --- loader: rejects ---

    [MtgTest]
    public static void Test_CrossKind_LoaderRejects()
    {
        var cases = new (string id, string ev, string node, string prm, string needle)[]
        {
            ("x_dg", "draw", "gainLife", ",\"amount\":2", "gainLife"), // draw→gainLife stays outside the table
            ("x_ld", "lifeGain", "draw", ",\"amount\":2", "lifeGain"), // lifeGain→draw stays outside the table
            ("x_ll", "lifeLoss", "gainLife", ",\"amount\":2", "lifeGain"), // lifeLoss→gain stays outside the table
            ("x_dt", "draw", "draw", ",\"mode\":\"double\"", "mode"), // doubling draws still deferred
            ("x_dgt", "damage", "gainLife", ",\"amount\":2,\"mode\":\"double\"", "mode"), // cross-kind gain is flat-only
            ("x_dtgt", "damage", "draw", ",\"amount\":2,\"target\":\"you\"", "target"), // emitting damage takes no target
            ("x_dmd", "damage", "draw", ",\"amount\":2,\"mode\":\"double\"", "mode"),
            ("x_dedd", "damage", "draw", ",\"amount\":2,\"destination\":\"exile\"", "destination"),
            ("x_htt", "draw", "createToken", ",\"amount\":1", "token"), // token object required
            ("x_htg", "draw", "createToken", ",\"amount\":1," + TokenSpec("Soldier", 1, 1, "Soldier") + ",\"target\":\"you\"", "target"),
            ("x_htm", "draw", "createToken", ",\"amount\":0," + TokenSpec("Soldier", 1, 1, "Soldier"), "amount"),
            ("x_dtc", "dies", "createToken", ",\"amount\":1," + TokenSpec("Soldier", 1, 1, "Soldier"), "createToken"), // dies never tokens
            ("x_ztc", "zoneChange", "createToken", ",\"amount\":1," + TokenSpec("Soldier", 1, 1, "Soldier"), "createToken"),
            ("x_ltc", "lifeGain", "createToken", ",\"amount\":1," + TokenSpec("Soldier", 1, 1, "Soldier"), "createToken"),
            ("x_dpc", "damage", "preventDamage", ",\"amount\":2,\"target\":\"you\",\"mode\":\"double\"", "mode"),
        };
        foreach (var (id, ev, node, prm, needle) in cases)
        {
            var d = DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2,
                Repl(ev, "you", node, prm, "indefinite")))).Get(id);
            Assert.False(d.Supported, id + " must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", needle);
        }
    }

    // --- the answered rule question, pinned as a both-orders proof ---

    [MtgTest]
    public static void Test_CrossKind_PreventVsEmitBothOrders()
    {
        // One general preventDamage shield (3, older) plus one damage→draw
        // emitter (2, newer) on the same 2-point combat hit. The emitter reads
        // the ALREADY-REDUCED remainder: [prevent, emit] prevents all and the
        // emitter sees 0 (no-op, no draw); [emit, prevent] draws 2 and the
        // preventer never runs (original skipped). Same life, genuinely
        // different outcomes — not shared-outcome attribution like 0.2.15.
        // Order [prevent, emit]: no draws (0.3.31, 615.10: the static prevention is not counted; before: shield 3->1).
        {
            var db = Overlay(General(), DamageToDraw());
            var eng = Fresh2P(db, Mine(("forest", 24), ("x_gen", 4), ("x_dd", 4)), new List<string>(OppBase), 920);
            int gen = TestHelpers.SetupCreature(eng, 0, "x_gen");
            int emi = TestHelpers.SetupCreature(eng, 0, "x_dd");
            int idGen = EntryId(eng, gen), idEmi = EntryId(eng, emi);
            WithManualOrder(() =>
            {
                var req = DriveToReplacementOrder(eng, TestHelpers.SetupCreature(eng, 1, "grizzly"), 0);
                Assert.Equal(0, req.PlayerIndex); // recipient orders
                Assert.True(req.CandidateReplacementIds.SequenceEqual(new[] { idGen, idEmi }),
                    "proposed in timestamp-then-id order (general first)");
                int mark = eng.Log.Count;
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(idGen, idEmi)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
                Assert.Equal(0, dev.Amount); // shield covered both
                Assert.Equal(20, eng.State.Players[0].Life);
                Assert.Equal(0, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0),
                    "emitter saw a fully-prevented remainder: no draw");
                var apps = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == dev.Seq).ToList();
                Assert.Equal(1, apps.Count); // emitter no-ops: no application, no emission
                Assert.Equal(idGen, apps[0].ReplacementId);
                Assert.Null(apps[0].NewRemaining); // 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention is never counted down (before 0.3.31: 3 -> 1)
                Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining);
                var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                    .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.NotNull(logged);
                Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged after the applied facts");
                FuzzTests.ValidateState(eng);
                AssertReplayEqual(eng);
            });
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // Order [emit, prevent]: two draws, preventer never runs.
        {
            var db = Overlay(General(), DamageToDraw());
            var eng = Fresh2P(db, Mine(("forest", 24), ("x_gen", 4), ("x_dd", 4)), new List<string>(OppBase), 920);
            int gen = TestHelpers.SetupCreature(eng, 0, "x_gen");
            int emi = TestHelpers.SetupCreature(eng, 0, "x_dd");
            int idGen = EntryId(eng, gen), idEmi = EntryId(eng, emi);
            int handBefore = eng.State.Players[0].Hand.Length;
            WithManualOrder(() =>
            {
                var req = DriveToReplacementOrder(eng, TestHelpers.SetupCreature(eng, 1, "grizzly"), 0);
                int mark = eng.Log.Count;
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(idEmi, idGen)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                Assert.Equal(0, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.RecipientPlayerIndex == 0 && d.IsCombat),
                    "original skipped by the emitter: no damage event committed");
                Assert.Equal(20, eng.State.Players[0].Life);
                Assert.Equal(2, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0),
                    "emitter saw the full remainder: fixed two draws");
                Assert.Equal(handBefore + 2, eng.State.Players[0].Hand.Length);
                var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "draw").ToList();
                Assert.Equal(1, apps.Count);
                Assert.Equal(idEmi, apps[0].ReplacementId);
                Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == idGen).ShieldRemaining,
                    "preventer never ran: shield untouched");
                var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                    .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.NotNull(logged);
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

    // --- live edges ---

    [MtgTest]
    public static void Test_CrossKind_DrawToTokenLive()
    {
        // Hullbreacher shape: player-0 entry watches each draw; the opponent's
        // Divination (two draws) becomes two 1/1 Soldiers under player 0.
        var db = Overlay(DrawToToken("x_ht", "Hoarder", 1, "each"),
            "{\"id\":\"t_div\",\"oracleId\":\"t-div\",\"name\":\"Div\",\"manaCost\":\"{2}{U}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":2}]}}");
        string tokenId = db.Get("x_ht").Replacements![0].InsteadTokenId!;
        var eng = Fresh2P(db, Mine(("forest", 20), ("x_ht", 4)), TestHelpers.Deck(("island", 16), ("t_div", 4)), 921);
        int ht = TestHelpers.SetupCreature(eng, 0, "x_ht");
        int idHt = EntryId(eng, ht);
        TestHelpers.DrawUntilHas(eng, 1, "t_div", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int mark = eng.Log.Count;
        int oppHandBefore = eng.State.Players[1].Hand.Length;
        int myTokensBefore = eng.State.Battlefield.Count(id => eng.State.Objects.TryGetValue(id, out var o) && o.DefinitionId == tokenId);
        TestHelpers.Cast(eng, 1, TestHelpers.HandCardOf(eng, 1, "t_div"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(oppHandBefore - 1, eng.State.Players[1].Hand.Length); // spent the Div, drew nothing
        Assert.Equal(0, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1));
        var made = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Where(e => e.Token.DefinitionId == tokenId).ToList();
        Assert.Equal(2, made.Count);
        Assert.True(made.All(e => e.Token.ControllerIndex == 0), "tokens enter under the entry controller");
        Assert.Equal(2, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idHt && a.Kind == "createToken"));
        Assert.Equal(myTokensBefore + 2, eng.State.Battlefield.Count(id => eng.State.Objects.TryGetValue(id, out var o) && o.DefinitionId == tokenId));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_CrossKind_DamageToGainLive()
    {
        // 2-power bear hits player 0: no damage, player 0 gains the fixed 3.
        var db = Overlay(DamageToGain());
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_dg", 4)), new List<string>(OppBase), 922);
        int dg = TestHelpers.SetupCreature(eng, 0, "x_dg");
        int idDg = EntryId(eng, dg);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var bo) && bo.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(bear, 0))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        TestHelpers.FinishCombat(eng, dbr => ImmutableArray<BlockAssignment>.Empty);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(23, eng.State.Players[0].Life);
        Assert.Equal(1, eng.Log.OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idDg && a.Kind == "gainLife"));
        Assert.Equal(0, eng.Log.OfType<DamageDealtEvent>().Count(d => d.RecipientPlayerIndex == 0 && d.IsCombat && d.Amount > 0));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_CrossKind_DamageToTokenLive()
    {
        // 2-power bear hits player 0: no damage, two 1/1 Soldiers under player 0.
        var db = Overlay(DamageToToken());
        string tokenId = db.Get("x_dt").Replacements![0].InsteadTokenId!;
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_dt", 4)), new List<string>(OppBase), 923);
        int dt = TestHelpers.SetupCreature(eng, 0, "x_dt");
        int idDt = EntryId(eng, dt);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var bo) && bo.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        var rr = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(bear, 0))));
        if (!rr.Ok) throw new Exception("attack declaration: " + rr.Rejection?.Reason);
        TestHelpers.FinishCombat(eng, dbr => ImmutableArray<BlockAssignment>.Empty);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(20, eng.State.Players[0].Life);
        var made = eng.Log.OfType<TokenCreatedEvent>().Where(e => e.Token.DefinitionId == tokenId).ToList();
        Assert.Equal(2, made.Count);
        Assert.True(made.All(e => e.Token.ControllerIndex == 0));
        Assert.Equal(1, eng.Log.OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idDt && a.Kind == "createToken"));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- chain: damage→draw fans into draw→token and terminates ---

    [MtgTest]
    public static void Test_CrossKind_ChainDamageDrawTokenTerminates()
    {
        // One combat hit: damage→draw emits 2 draws (controller 0); each draw
        // hits draw→token (same controller) and sinks into a token. Exact
        // fan-out: 0 damage events, 0 committed draws, 2 tokens, emitter ×1,
        // sink ×2. A per-kind-partitioned exclusion would cycle here; the
        // kind-independent chain set terminates within entries+1 per path.
        var db = Overlay(DamageToDraw("x_dd", "Pain Scholar", 2), DrawToToken("x_ht", "Hoarder", 1, "you"));
        string tokenId = db.Get("x_ht").Replacements![0].InsteadTokenId!;
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_dd", 4), ("x_ht", 4)), new List<string>(OppBase), 924);
        int dd = TestHelpers.SetupCreature(eng, 0, "x_dd");
        int ht = TestHelpers.SetupCreature(eng, 0, "x_ht");
        int idDd = EntryId(eng, dd), idHt = EntryId(eng, ht);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var bo) && bo.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        var rr = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(bear, 0))));
        if (!rr.Ok) throw new Exception("attack declaration: " + rr.Rejection?.Reason);
        int mark = eng.Log.Count; // scope the fan-out counts to the combat hit (turn draws pollute the whole log)
        TestHelpers.FinishCombat(eng, dbr => ImmutableArray<BlockAssignment>.Empty);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.Equal(0, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.RecipientPlayerIndex == 0 && d.IsCombat));
        Assert.Equal(0, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0));
        Assert.Equal(2, eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Count(e => e.Token.DefinitionId == tokenId));
        // Applied counts are combat-window-scoped too: while digging for the
        // bear (SetupCreature draws through turns) the live Hullbreacher entry
        // legitimately replaced player-0 turn draws — correct behavior, not
        // part of this fan-out. Post-mark the window is draw-free by
        // construction (FinishCombat + ResolveAll only), so the fan-out is exact.
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idDd && a.Kind == "draw"));
        Assert.Equal(2, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idHt && a.Kind == "createToken"));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- kind-independent exclusion, pinned directly on the damage path ---

    [MtgTest]
    public static void Test_CrossKind_ExclusionThreadedAcrossKinds()
    {
        // The DamageResume shape fix (0.2.16): staging used to drop the
        // incoming chain set for damage/moves (sound only while no emission
        // targeted damage). Pin the kind-independent set directly: with the
        // emitter excluded up-chain, only the shield lists — and ordered
        // application honors the exclusion even when named first.
        var db = Overlay(General(), DamageToDraw());
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_gen", 4), ("x_dd", 4)), new List<string>(OppBase), 925);
        int gen = TestHelpers.SetupCreature(eng, 0, "x_gen");
        int emi = TestHelpers.SetupCreature(eng, 0, "x_dd");
        int idGen = EntryId(eng, gen), idEmi = EntryId(eng, emi);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var proposed = new DamageDealtEvent(0, bear, 1, 2, 0, null, true, 0, false, null);
        var cands = ReplacementEngine.CandidatesFor(proposed, eng.State, db, ImmutableArray.Create(idEmi));
        Assert.Equal(1, cands.Count);
        Assert.Equal(idGen, cands[0].Id);
        var outcome = ReplacementEngine.ApplyOrdered(proposed with { Seq = 7777 },
            new List<int> { idEmi, idGen }, eng.State, db, ImmutableArray.Create(idEmi));
        Assert.Equal(1, outcome.Applied.Count);
        Assert.Equal(idGen, outcome.Applied[0].Id);
        Assert.NotNull(outcome.Event); // shield rewrote; excluded emitter never fired
        Assert.Null(outcome.Emission);
        FuzzTests.ValidateState(eng);
    }

    // --- describe + check-card + manifest + schema gate ---

    [MtgTest]
    public static void Test_CrossKind_DescribeGoldens()
    {
        var db = Overlay(DamageToDraw(), DamageToGain(), DamageToToken(), DrawToToken());
        Assert.Contains(Describe.Card(db.Get("x_dd")), "If damage would be dealt to you, draw 2 cards instead.");
        Assert.Contains(Describe.Card(db.Get("x_dg")), "If damage would be dealt to you, gain 3 life instead.");
        Assert.Contains(Describe.Card(db.Get("x_dt"), db), "create two 1/1 colorless Soldier creature tokens instead");
        Assert.Contains(Describe.Card(db.Get("x_ht"), db), "If you would draw a card, create a 1/1 colorless Soldier creature token instead.");
    }

    [MtgTest]
    public static void Test_CrossKind_CheckCardPass()
    {
        foreach (var (doc, card) in new[] { (Doc(DrawToToken()), "x_ht"), (Doc(DamageToDraw()), "x_dd"), (Doc(DamageToGain()), "x_dg"), (Doc(DamageToToken()), "x_dt") })
        {
            string o = OutcomeOf(CheckCard.RunJson(doc), card);
            Assert.True(o.StartsWith("pass"), card + ": " + o);
        }
    }

    [MtgTest]
    public static void Test_CrossKind_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.83", root.GetProperty("engine").GetString());
        Assert.Equal("0.49", root.GetProperty("dsl").GetString());
        var nodes = root.GetProperty("insteadNodes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(nodes.SetEquals(new[] { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", "addDamage", "lifeFloor", "riot" }),
            "instead nodes must be exactly the hook six + C1's three entry modifications + batch 3's enterAsCopy and choose (v0.27) + batch 4's addDamage and lifeFloor (v0.28, D76) + riot (v0.46, D106)");
        Assert.Equal(0, root.GetProperty("insteadNodesDefinedNotImplemented").GetArrayLength());
    }

    [MtgTest]
    public static void Test_CrossKind_SchemaDiffV04V05()
    {
        // In-suite shape of the real v0.4→v0.5 proof (the files are compared
        // headless and the report ships as an artifact): adding the
        // `createToken` instead-node enum value is purely additive, so a
        // minor bump covers it and the gate passes.
        string Old(string ver)
            => "{\"$id\":\"https://example.com/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"instead\":{\"properties\":{\"node\":{\"enum\":[\"draw\",\"gainLife\"]}}}}}";
        string New(string ver)
            => "{\"$id\":\"https://example.com/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"instead\":{\"properties\":{\"node\":{\"enum\":[\"draw\",\"gainLife\",\"createToken\"]}}}}}";
        using (var ok = JsonDocument.Parse(SchemaDiff.CompareJson(Old("0.4"), New("0.5"))))
        {
            var r = ok.RootElement;
            Assert.Equal("minor", r.GetProperty("requiredBump").GetString());
            Assert.Equal("minor", r.GetProperty("actualBump").GetString());
            Assert.True(r.GetProperty("versionOk").GetBoolean(), "0.4->0.5 absorbs the createToken addition");
            Assert.True(r.GetProperty("compatible").GetBoolean());
        }
        using (var bad = JsonDocument.Parse(SchemaDiff.CompareJson(Old("0.4"), New("0.4"))))
        {
            var r = bad.RootElement;
            Assert.Equal("minor", r.GetProperty("requiredBump").GetString());
            Assert.Equal("none", r.GetProperty("actualBump").GetString());
            Assert.False(r.GetProperty("versionOk").GetBoolean(), "absorbing the node into 0.4 must fail the gate (the 0.3-split precedent)");
        }
    }

    // --- 0.2.18 fuzz finding 1: an instead-emission that already ran the spell's tail must not run it again ---

    private static string Burn(string id = "x_burn", int amount = 3)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"Burn Test\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetAny\",\"amount\":" + amount + "}]}}";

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

    /// <summary>P1 casts the burn spell at player 0; returns the spell's stack object id (the card leaving the stack).</summary>
    private static int OppBurnsPlayerZero(GameEngine eng)
    {
        TestHelpers.DrawUntilHas(eng, 1, "x_burn", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 0, 0, 0, 0, 1));
        int h = TestHelpers.HandCardOf(eng, 1, "x_burn");
        if (h < 0) throw new Exception("opponent never drew the burn spell");
        TestHelpers.Cast(eng, 1, h, 0);
        return eng.Log.OfType<SpellCastEvent>().Last().StackObjectId;
    }

    private static void AssertSpellLeftOnce(GameEngine eng, int stackObj)
        => Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == stackObj && m.NewObject.Zone == Zone.Graveyard),
            "the resolved spell moves to the graveyard exactly once");

    [MtgTest]
    public static void Test_Tail_FastPathInsteadEmissionRunsSpellTailOnce()
    {
        // One candidate (fast path): damage→draw 2 consumes the ResolveSpellTail inside the emission.
        var db = Overlay(DamageToDraw(), Burn());
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_dd", 4)), TestHelpers.Deck(("swamp", 10), ("forest", 10), ("x_burn", 4)), 940);
        TestHelpers.SetupCreature(eng, 0, "x_dd");
        int draws0 = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int stackObj = OppBurnsPlayerZero(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(draws0 + 2, eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) , "two draws instead of 3 damage");
        Assert.Equal(20, eng.State.Players[0].Life);
        AssertSpellLeftOnce(eng, stackObj);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Tail_PausedResumeBothOrdersRunsSpellTailOnce()
    {
        // Two candidates (general shield 3 + damage→draw 2): 616.1 pause, then both orders; the tail
        // rides the staged resume and runs once either way (closes the owed DamageResume end-to-end test).
        foreach (bool shieldFirst in new[] { true, false })
        {
            var db = Overlay(General(), DamageToDraw(), Burn());
            var eng = Fresh2P(db, Mine(("forest", 24), ("x_gen", 4), ("x_dd", 4)), TestHelpers.Deck(("swamp", 10), ("forest", 10), ("x_burn", 4)), 941);
            int gen = TestHelpers.SetupCreature(eng, 0, "x_gen");
            int emi = TestHelpers.SetupCreature(eng, 0, "x_dd");
            int idGen = EntryId(eng, gen), idEmi = EntryId(eng, emi);
            WithManualOrder(() =>
            {
                int stackObj = OppBurnsPlayerZero(eng);
                ReplacementOrderRequest? req = null;
                for (int i = 0; i < 500 && req == null; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is ReplacementOrderRequest r) { req = r; break; }
                    if (eng.Pending is PriorityActionRequest pr)
                        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok);
                    else throw new Exception("stuck on " + eng.Pending?.GetType().Name);
                }
                Assert.NotNull(req, "two candidates must pause (616.1)");
                var order = shieldFirst ? ImmutableArray.Create(idGen, idEmi) : ImmutableArray.Create(idEmi, idGen);
                Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(req!.RequestId, 0, order)).Ok);
                TestHelpers.ResolveAll(eng);
                AssertSpellLeftOnce(eng, stackObj);
                FuzzTests.ValidateState(eng);
                AssertReplayEqual(eng);
            });
        }
    }

    // --- 0.2.18 fuzz finding 2: a player leaving mid-combat takes their creatures out of the blocker orders (800.4a, 506.4) ---

    [MtgTest]
    public static void Test_Combat_PlayerLossPrunesBlockerOrders()
    {
        var eng = Fresh2P(TestHelpers.Cards(), Mine(("forest", 24), ("grizzly", 4)), new List<string>(OppBase), 942);
        int a1 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int a2 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int b1 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int b2 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        eng.TestSetLife(1, 2);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(a1, 1), new AttackAssignment(a2, 1))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        bool ordered = false;
        for (int i = 0; i < 1200 && !eng.State.IsGameOver; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            var p = eng.Pending;
            if (p is DeclareBlockersRequest dbr)   // both of P1's creatures block a1 (a2 stays unblocked and is lethal)
                Assert.True(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
                    ImmutableArray.Create(new BlockAssignment(b1, a1), new BlockAssignment(b2, a1)))).Ok);
            else if (p is OrderBlockersRequest obr)
            {
                ordered = true;
                Assert.True(eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, obr.BlockerIds)).Ok);
            }
            else if (p is PriorityActionRequest pr)
                Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok);
            else if (p == null) break;
        }
        Assert.True(ordered, "the double block must have produced a blocker order");
        Assert.True(eng.State.Players[1].HasLost, "player 1 lost to the unblocked attacker");
        if (eng.State.Combat != null)
            Assert.Equal(0, eng.State.Combat.BlockerOrders.Length, "orders naming removed blockers must be pruned");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- 0.2.18 fuzz finding 3: Seq is not a log index (replaced-away events leave gaps; I16) ---

    [MtgTest]
    public static void Test_Log_SeqGapsAreLegalAndLookupIsBySeq()
    {
        var db = Overlay(DamageToDraw(), Burn());
        var eng = Fresh2P(db, Mine(("forest", 24), ("x_dd", 4)), TestHelpers.Deck(("swamp", 10), ("forest", 10), ("x_burn", 4)), 940);
        TestHelpers.SetupCreature(eng, 0, "x_dd");
        OppBurnsPlayerZero(eng);
        TestHelpers.ResolveAll(eng);
        var log = eng.Log;
        Assert.True(log[log.Count - 1].Seq >= log.Count, "a replaced-away damage event must leave a Seq gap");
        for (int i = 1; i < log.Count; i++) Assert.True(log[i].Seq > log[i - 1].Seq, "still strictly ascending (I16)");
        var present = log.Select(e => e.Seq).ToHashSet();
        int gapSeq = Enumerable.Range(0, log[log.Count - 1].Seq).First(q => !present.Contains(q));
        Assert.False(FuzzTests.LogHasSeq(log, gapSeq), "a gap Seq is not in the log");
        Assert.True(FuzzTests.LogHasSeq(log, log[log.Count - 1].Seq), "the last event is found even though Seq >= Count");
        Assert.True(log.All(e => FuzzTests.LogHasSeq(log, e.Seq)), "every logged Seq is found");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_MoveZone_LoudWhenInsteadEmissionConsumesTail()
    {
        // Ablation: a test-only hook forces an instead-emission on a zone move; MoveZone must throw
        // (moves never emit today; a future emitting move must route through CommitThenTail).
        var eng = Fresh2P(TestHelpers.Cards(), Mine(("forest", 20), ("grizzly", 4)), TestHelpers.Deck(("forest", 24)), 950);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        // Control: without the hook the same death is silent.
        eng.TestMarkDamage(bear, 2);
        Assert.False(eng.State.Battlefield.Contains(bear), "lethal damage kills the bear");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
        int bear2 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        eng.TestEmitHook = ev => ev is ObjectMovedZoneEvent
            ? new ReplacementEmission("draw", 0, 1, System.Collections.Immutable.ImmutableArray<int>.Empty, 1) : null;
        string? msg = null;
        try { eng.TestMarkDamage(bear2, 2); } catch (InvalidOperationException ex) { msg = ex.Message; }
        Assert.True(msg != null && msg.Contains("MoveZone: instead-emission consumed the tail"), "MoveZone throws loudly: " + msg);
    }
}
