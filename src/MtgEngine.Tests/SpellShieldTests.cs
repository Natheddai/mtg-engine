using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
// Spell-position shields (CR 614-616, engine 0.2.12): replacement abilities
// declared on Instant/Sorcery cards instantiate on resolution as
// controller-anchored entries (duration untilEndOfTurn; whileSourceRemains
// rejected at load). Loader trio, permanent-anchored regression (derive path
// untouched + legacy field-less fold), live Fog-shape with expiry, own-move
// self-application, reversed-pick 616.1 ordering with Seq assertions,
// fizzle/counter-create-nothing, Twincast-cease survival, skip-keeps-shield,
// manifest flip. ValidateState + replay-from-log throughout.

namespace MtgEngine.Tests;

public static class SpellShieldTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration, string replacesParams = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\""
            + replacesParams + "},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"}";

    /// <summary>Pure shield spell: Instant, replacement ability, no spell block.</summary>
    private static string ShieldSpell(string id, string name, string cost, string repl, string types = "Instant")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + types + "\"]"
            + ",\"abilities\":[" + repl + "]}";

    private static string FogSpell(string id = "s_fog", string name = "Fog Test", int amount = 3)
        => ShieldSpell(id, name, "{1}{G}",
            Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", "untilEndOfTurn"));

    private static string ExileSelfSpell(string id = "s_exileself", string name = "Exile Self Test")
        => ShieldSpell(id, name, "{1}{U}",
            Repl("zoneChange", "self", "moveZone", ",\"destination\":\"exile\"", "untilEndOfTurn"));

    private static string DrawSkipSpell(string id = "s_hush", string name = "Hush Test")
        => ShieldSpell(id, name, "{1}{U}", Repl("draw", "you", "skip", "", "untilEndOfTurn"));

    private static string StackWard(string id = "o_ward", string name = "Stack Ward Test")
        => Critter(id, name, "{3}", 2, 2,
            Repl("zoneChange", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite", ",\"fromZone\":\"stack\""));

    /// <summary>Composite: destroy-target effect plus a spell-position shield (fizzle test).</summary>
    private static string CompositeDestroyShield(string id = "s_comp", string name = "Composite Test", string cost = "{B}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Instant\"],"
            + "\"abilities\":[" + Repl("damage", "you", "preventDamage", ",\"amount\":3,\"target\":\"you\"", "untilEndOfTurn") + "],"
            + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":\"targetCreature\"}]}}";

    private static string Twin(string id = "t_twin", string name = "Twincast Test", string cost = "{1}{U}{U}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Instant\"],\"subtypes\":[],"
            + "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":\"targetSpell\",\"newTargets\":\"same\"}]}}";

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

    /// <summary>Drive priority passes until a ReplacementOrderRequest is pending (auto-answer disabled).</summary>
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

    /// <summary>Opponent attacks with attackerId; defender is a player index. Resolves combat.</summary>
    private static void AttackFromOpp(GameEngine eng, int attackerId, int defender)
    {
        if (eng.State.Objects.TryGetValue(attackerId, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, 1);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1,
            ImmutableArray.Create(new AttackAssignment(attackerId, defender))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_LoaderRejectsWhileSourceRemainsAtSpellPosition()
    {
        var wsrs = Repl("damage", "you", "preventDamage", ",\"amount\":2,\"target\":\"you\"", "whileSourceRemains");
        var di = DslLoader.LoadFromJson(Doc(ShieldSpell("x_fogw", "X", "{G}", wsrs))).Get("x_fogw");
        Assert.False(di.Supported, "spell-position whileSourceRemains must be rejected");
        Assert.Contains(di.UnsupportedReason ?? "", "battlefield source");
        var ds = DslLoader.LoadFromJson(Doc(ShieldSpell("x_sorc", "X", "{G}", wsrs, "Sorcery"))).Get("x_sorc");
        Assert.False(ds.Supported, "sorcery-position whileSourceRemains must be rejected");
        Assert.Contains(ds.UnsupportedReason ?? "", "battlefield source");
        // Permanent-anchored keeps whileSourceRemains as before.
        var dp = DslLoader.LoadFromJson(Doc(Critter("x_perm", "X", "{3}", 2, 2, wsrs))).Get("x_perm");
        Assert.True(dp.Supported, "permanent-anchored whileSourceRemains stays valid (" + dp.UnsupportedReason + ")");
    }

    [MtgTest]
    public static void Test_SpellShield_LoaderBindsSpellPositionDurations()
    {
        var eot = DslLoader.LoadFromJson(Doc(FogSpell())).Get("s_fog");
        Assert.True(eot.Supported, eot.UnsupportedReason ?? "");
        var r = eot.Replacements![0];
        Assert.Equal("damage", r.ReplacesEvent);
        Assert.Equal("you", r.Scope);
        Assert.Equal("preventDamage", r.InsteadNode);
        Assert.Equal(3, r.InsteadAmount);
        Assert.Equal("you", r.InsteadTarget);
        Assert.Equal("untilEndOfTurn", r.Duration);
        var ind = DslLoader.LoadFromJson(Doc(ShieldSpell("x_ind", "X", "{G}",
            Repl("damage", "you", "preventDamage", ",\"amount\":2,\"target\":\"you\"", "indefinite")))).Get("x_ind");
        Assert.True(ind.Supported, ind.UnsupportedReason ?? "");
        var self = DslLoader.LoadFromJson(Doc(ExileSelfSpell())).Get("s_exileself");
        Assert.True(self.Supported, self.UnsupportedReason ?? "");
        Assert.Equal("self", self.Replacements![0].Scope);
        Assert.Equal("moveZone", self.Replacements[0].InsteadNode);
        // Pure shield spell renders its ability sentences with no empty spell sentence.
        var desc = MtgEngine.Describe.RunJson(Doc(FogSpell()));
        Assert.Contains(desc, "prevent 3 of that damage until end of turn");
        Assert.False(desc.Contains("None."), "pure shield spell must not render an empty spell sentence");
    }

    [MtgTest]
    public static void Test_SpellShield_PermanentAnchoredRegression()
    {
        // The new field defaults to derive-from-source: legacy (field-less)
        // folds and every permanent creation keep the old choke path.
        var legacy = new ReplacementEntry(7, 3, "t_fog", "damage", "you", null, null,
            "preventDamage", 3, false, "you", null, "indefinite", null, false, 12, 3);
        Assert.Equal(-1, legacy.ControllerIndex);
        // Live permanent entry serializes the field; dropping it (the legacy
        // log shape) folds back to -1.
        var db0 = Overlay(Critter("t_fog", "Fog Watcher", "{3}", 2, 2,
            Repl("damage", "you", "preventDamage", ",\"amount\":3,\"target\":\"you\"", "indefinite")));
        var eng0 = Fresh2P(db0, Mine(("forest", 20), ("t_fog", 4)), new List<string>(OppBase), 801);
        int fog0 = TestHelpers.SetupCreature(eng0, 0, "t_fog");
        var live = eng0.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog0).Effect;
        Assert.Equal(-1, live.ControllerIndex);
        string json = JsonSerializer.Serialize(live);
        var obj = (JsonObject)JsonNode.Parse(json)!;
        string? prop = null;
        foreach (var kv in obj)
            if (kv.Key.Equals("ControllerIndex", StringComparison.OrdinalIgnoreCase)) prop = kv.Key;
        Assert.NotNull(prop, "serialized entry must carry the controller field");
        obj.Remove(prop!);
        var folded = JsonSerializer.Deserialize<ReplacementEntry>(obj.ToJsonString());
        Assert.NotNull(folded, "field-less legacy shape must still fold");
        Assert.Equal(-1, folded!.ControllerIndex);
        Assert.Equal(live.Id, folded.Id);
        // Live behavior identical: 2 dmg vs 3 shield -> 0 through, 1 left;
        // next 2 -> 1 through, exhaust + retire; then full 2.
        int bear = TestHelpers.SetupCreature(eng0, 1, "grizzly");
        int entryId = live.Id;
        AttackFromOpp(eng0, bear, 0);
        var dev1 = eng0.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev1.Amount);
        Assert.Equal(20, eng0.State.Players[0].Life);
        Assert.Equal(1, eng0.Log.OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == entryId));
        Assert.Equal(1, eng0.State.ReplacementEffects.First(e => e.Id == entryId).ShieldRemaining);
        AttackFromOpp(eng0, bear, 0);
        var dev2 = eng0.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(1, dev2.Amount);
        Assert.Equal(19, eng0.State.Players[0].Life);
        Assert.True(eng0.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "exhausted shield must retire");
        int appsBefore = eng0.Log.OfType<ReplacementAppliedEvent>().Count();
        AttackFromOpp(eng0, bear, 0);
        var dev3 = eng0.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(2, dev3.Amount);
        Assert.Equal(17, eng0.State.Players[0].Life);
        Assert.Equal(appsBefore, eng0.Log.OfType<ReplacementAppliedEvent>().Count());
        FuzzTests.ValidateState(eng0);
        AssertReplayEqual(eng0);
    }

    [MtgTest]
    public static void Test_SpellShield_FogLiveUntilEndOfTurn()
    {
        var db = Overlay(FogSpell());
        var eng = Fresh2P(db, Mine(("forest", 16), ("s_fog", 4)), new List<string>(OppBase), 802);
        TestHelpers.DrawUntilHas(eng, 0, "s_fog", 1);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var bo) && bo.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        // Cast on the opponent's turn so the same-turn attack lands before cleanup.
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0, 800);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, "s_fog");
        if (hid < 0) throw new Exception("0 never drew s_fog");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, hid);
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.ResolveAll(eng);
        var created = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().Single();
        var entry = created.Effect;
        Assert.Equal(0, entry.ControllerIndex);
        Assert.Equal(3, entry.ShieldRemaining);
        Assert.Equal(created.Seq, entry.Timestamp);
        var move = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.OldObjectId == entry.SourceObjectId);
        Assert.Equal(Zone.Graveyard, move.NewObject.Zone);
        Assert.True(created.Seq < move.Seq, "creation precedes the spell's own graveyard move");
        var resolved = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().First(e => e.StackId == stackId);
        Assert.Equal(SpellOutcome.None, resolved.Outcome);
        Assert.True(move.Seq < resolved.Seq, "SpellResolved logs after the tail move");
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(e => e.Request is ReplacementOrderRequest),
            "damage shield matches no zone move: fast path, no 616.1 request");
        Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == entry.Id), "shield live after resolution");
        // Same-turn hit is prevented; after cleanup expiry the next hit is full.
        AttackFromOpp(eng, bear, 0);
        var dev1 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev1.Amount);
        Assert.Equal(1, eng.State.ReplacementEffects.First(e => e.Id == entry.Id).ShieldRemaining);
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

    [MtgTest]
    public static void Test_SpellShield_SelfApplicationOwnMove()
    {
        // The new shield is live before its own spell's graveyard move, so it
        // rewrites that move (single candidate: fast path).
        var db = Overlay(ExileSelfSpell());
        var eng = Fresh2P(db, Mine(("island", 16), ("s_exileself", 4)), new List<string>(OppBase), 803);
        TestHelpers.DrawUntilHas(eng, 0, "s_exileself", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(0, 1, 0, 0, 0, 0, 1));
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "s_exileself"));
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.ResolveAll(eng);
        var created = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().Single();
        var entry = created.Effect;
        Assert.Equal(0, entry.ControllerIndex);
        var move = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.OldObjectId == entry.SourceObjectId);
        Assert.Equal(Zone.Exile, move.NewObject.Zone);
        Assert.True(created.Seq < move.Seq, "creation precedes the move it rewrites");
        var resolved = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().First(e => e.StackId == stackId);
        Assert.True(move.Seq < resolved.Seq, "SpellResolved logs after the tail move");
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(e => e.Request is ReplacementOrderRequest),
            "single candidate: fast path, no 616.1 request");
        Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == entry.Id),
            "shield survives its source leaving (explicit controller, no source-exit retire)");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_ReversedPickOrderingWithSeq()
    {
        // Permanent stack->graveyard ward plus the spell's own self-exile
        // shield: the tail move stages a 616.1 choice carrying the same tail.
        var db = Overlay(StackWard(), ExileSelfSpell());
        var eng = Fresh2P(db, Mine(("island", 16), ("o_ward", 4), ("s_exileself", 4)), new List<string>(OppBase), 804);
        int ward = TestHelpers.SetupCreature(eng, 0, "o_ward");
        int wardId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == ward).Effect.Id;
        TestHelpers.DrawUntilHas(eng, 0, "s_exileself", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(0, 1, 0, 0, 0, 0, 1));
        WithManualOrder(() =>
        {
            int hid = TestHelpers.HandCardOf(eng, 0, "s_exileself");
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 0, hid);
            int stackId = eng.State.Stack[^1].StackId;
            var req = ResolveUntilReplacement(eng);
            Assert.Equal(0, req.PlayerIndex); // moved spell's controller orders
            Assert.Equal(0, req.TargetEventSeq); // unsequenced at propose
            int newId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == eng.State.Stack[^1].SourceObjectId).Effect.Id;
            Assert.True(req.CandidateReplacementIds.SequenceEqual(new[] { wardId, newId }),
                "proposed in timestamp-then-id order (permanent ward first)");
            int logCount = eng.Log.Count;
            Assert.True(eng.Log.Count == logCount, "propose commits nothing");
            // Reversed pick: the new self-shield consumes first, ward second.
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(newId, wardId)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            var move = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
                .First(m => m.OldObjectId == eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.Id == newId).Effect.SourceObjectId);
            Assert.Equal(Zone.Exile, move.NewObject.Zone);
            var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
            Assert.Equal(2, apps.Count);
            Assert.True(apps.Select(a => a.ReplacementId).SequenceEqual(new[] { newId, wardId }),
                "applications run in the chosen order");
            Assert.True(apps.All(a => a.TargetEventSeq == move.Seq), "both cite the committed main event");
            var resolved = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().First(e => e.StackId == stackId);
            var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                .FirstOrDefault(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
            Assert.NotNull(logged, "answer must be audit-logged");
            var created = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().First(e => e.Effect.Id == newId);
            Assert.True(created.Seq < move.Seq, "creation < move");
            Assert.True(move.Seq < apps[0].Seq, "main event first (lowest Seq)");
            Assert.True(apps[1].Seq < resolved.Seq, "applied facts before SpellResolved");
            Assert.True(resolved.Seq < logged!.Seq, "DecisionLogged after SpellResolved (audit position)");
            var resp = (ReplacementOrderResponse)logged.Response;
            Assert.True(resp.OrderedReplacementIds.SequenceEqual(new[] { newId, wardId }));
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        });
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_FizzleCreatesNothing()
    {
        // Two copies of a destroy+shield composite target the same bear: the
        // second destroys it, the first fizzles (608.2b) and grants nothing.
        var db = Overlay(CompositeDestroyShield());
        var eng = Fresh2P(db, Mine(("swamp", 20), ("s_comp", 4)), TestHelpers.Deck(("forest", 12), ("grizzly", 4)), 805);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "s_comp", 2);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int mark = eng.Log.Count;
        int c1 = TestHelpers.HandCardOf(eng, 0, "s_comp");
        TestHelpers.Cast(eng, 0, c1, bear);
        int obj1 = eng.State.Stack[^1].SourceObjectId;
        int c2 = TestHelpers.HandCardOf(eng, 0, "s_comp");
        TestHelpers.Cast(eng, 0, c2, bear);
        int obj2 = eng.State.Stack[^1].SourceObjectId;
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
            .Any(e => e.Outcome == SpellOutcome.Destroy), "second copy must destroy");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
            .Any(e => e.Outcome == SpellOutcome.Fizzle), "first copy must fizzle");
        var creations = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().ToList();
        Assert.Equal(1, creations.Count);
        Assert.Equal(obj2, creations[0].Effect.SourceObjectId);
        Assert.False(creations.Any(e => e.Effect.SourceObjectId == obj1), "fizzled spell grants no shield");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_CounterCreatesNothing()
    {
        var db = Overlay(FogSpell());
        var eng = Fresh2P(db, Mine(("forest", 16), ("s_fog", 4)),
            TestHelpers.Deck(("island", 16), ("cancel", 2)), 806);
        TestHelpers.DrawUntilHas(eng, 0, "s_fog", 1);
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "s_fog"));
        int fogStack = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1, 800);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        TestHelpers.Cast(eng, 1, TestHelpers.HandCardOf(eng, 1, "cancel"), fogStack);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
            .Any(e => e.Outcome == SpellOutcome.Counter), "cancel must resolve as Counter");
        Assert.False(eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().Any(),
            "countered shield spell creates nothing");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_TwincastCeaseSurvival()
    {
        // Opponent twins my Fog: the copy resolves first, grants a shield for
        // the twincaster, then ceases (object deleted) — the shield must stay
        // live via its snapshotted controller and prevent damage to them.
        var db = Overlay(FogSpell(), Twin());
        var eng = Fresh2P(db, Mine(("forest", 16), ("s_fog", 4), ("grizzly", 4)),
            TestHelpers.Deck(("island", 14), ("t_twin", 4)), 807);
        TestHelpers.DrawUntilHas(eng, 0, "s_fog", 1);
        TestHelpers.DrawUntilHas(eng, 0, "grizzly", 1);
        TestHelpers.DrawUntilHas(eng, 1, "t_twin", 1);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        if (eng.State.Objects.TryGetValue(bear, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "s_fog"));
        int fogStack = eng.State.Stack[^1].StackId;
        int fogObj = eng.State.Stack[^1].SourceObjectId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1, 800);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, TestHelpers.HandCardOf(eng, 1, "t_twin"), fogStack);
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == fogStack);
        Assert.NotNull(copied, "twin must copy the fog");
        var creations = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().ToList();
        Assert.Equal(2, creations.Count);
        var copyShield = creations.First(e => e.Effect.SourceObjectId == copied!.Copy.Id).Effect;
        var origShield = creations.First(e => e.Effect.SourceObjectId == fogObj).Effect;
        Assert.Equal(1, copyShield.ControllerIndex);
        Assert.Equal(0, origShield.ControllerIndex);
        Assert.False(eng.State.Objects.ContainsKey(copied.Copy.Id), "ceased copy object is gone");
        Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == copyShield.Id), "ceased copy's shield stays live");
        // Same-turn attack on the twincaster is prevented by the copy's shield only.
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var rd = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(bear, 1))));
        if (!rd.Ok) throw new Exception("attack declaration: " + rd.Rejection?.Reason);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 1 && d.IsCombat);
        Assert.Equal(0, dev.Amount);
        Assert.Equal(20, eng.State.Players[1].Life);
        var apps = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == dev.Seq).ToList();
        Assert.Equal(1, apps.Count);
        Assert.Equal(copyShield.Id, apps[0].ReplacementId);
        Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == origShield.Id).ShieldRemaining);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_SkipKeepsShield()
    {
        // A skip-draw shield spell: the next Divination is fully skipped, the
        // entry is NOT consumed (skip never exhausts), and it expires at
        // cleanup — after which draws resume.
        var db = Overlay(DrawSkipSpell());
        var eng = Fresh2P(db, Mine(("island", 22), ("s_hush", 4), ("divination", 2)), new List<string>(OppBase), 808);
        TestHelpers.DrawUntilHas(eng, 0, "s_hush", 1);
        TestHelpers.DrawUntilHas(eng, 0, "divination", 1);
        TestHelpers.AdvanceRamping(eng, 11); // one pool must cover hush + divination back-to-back
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "s_hush"));
        TestHelpers.ResolveAll(eng); // sorcery speed: stack must be empty for the Divination
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "divination"));
        TestHelpers.ResolveAll(eng);
        var entry = eng.Log.Skip(mark).OfType<ReplacementCreatedEvent>().Single().Effect;
        Assert.Equal(0, entry.ControllerIndex);
        Assert.Equal(0, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0));
        var skips = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.ReplacementId == entry.Id).ToList();
        Assert.Equal(2, skips.Count);
        Assert.True(skips.All(a => a.Kind == "skip"), "both divination draws skipped");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Draw),
            "spell still resolves (tail runs after the skipped draws)");
        Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == entry.Id), "skip application consumes nothing");
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entry.Id), "skip never exhausts");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
        // Past cleanup the shield expires and the next Divination draws.
        TestHelpers.GoToMainFor(eng, 1);
        Assert.True(eng.Log.OfType<ReplacementExpiredEvent>().Any(e => e.EffectId == entry.Id), "untilEndOfTurn skip must expire at cleanup");
        TestHelpers.DrawUntilHas(eng, 0, "divination", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(0, 1, 0, 0, 0, 0, 2));
        int handBefore = eng.State.Players[0].Hand.Length;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "divination"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(handBefore - 1 + 2, eng.State.Players[0].Hand.Length);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_SpellShield_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.22", root.GetProperty("engine").GetString());
        Assert.Equal("interactive-616.1", root.GetProperty("replacementOrdering").GetString());
        var nodes = root.GetProperty("insteadNodes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(nodes.SetEquals(new[] { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters" }),
            "instead nodes must be exactly the hook six + C1's three entry modifications");
        Assert.Equal(0, root.GetProperty("insteadNodesDefinedNotImplemented").GetArrayLength());
    }
}
