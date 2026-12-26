using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Replacement/prevention hook slice (card-DSL v0.2, hook batch): permanent
// replacement abilities (CR 614-616) routed through AppendReplaced.
// Loader bindings (incl. strict pairing + instead draw/gainLife + while
// rules), engine walkthroughs (Fog shields + exhaustion + ordering,
// Rest-in-Peace exile suppressing dies triggers, skip-draw scopes,
// skip-lifeLoss/Gain, self-scope Fog Bank, Wrath-into-exile, self-exile,
// durations/expiry/retirement/gates), describe goldens, check-card trio,
// manifest flip. Replay equality + ValidateState throughout.
//
// Test-shape rule: every replacement card is a deliberately-cast CREATURE
// (generic {3} cost unless a colored probe needs otherwise, mono-forest
// decks). Lands would auto-play during ramping and scramble effect
// timestamps, so they are never used as replacement sources here.

namespace MtgEngine.Tests;

public static class ReplacementTests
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

    private static string Fog(string id = "t_fog", string name = "Fog Watcher", string dur = "indefinite", int amount = 3)
        => Critter(id, name, "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":" + amount + ",\"target\":\"you\"", dur));
    private static string FogBank()
        => Critter("t_fogbank", "Fog Bank Test", "{3}", 2, 2, Repl("damage", "self", "preventDamage", ",\"amount\":2,\"target\":\"self\"", "indefinite"));
    private static string Rip(string id = "t_rip", string name = "Rest Test", string dur = "indefinite")
        => Critter(id, name, "{3}", 2, 2, Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", dur));
    private static string Umbrella()
        => Critter("t_umb", "Umbrella Test", "{3}", 2, 2, Repl("dies", "self", "moveZone", ",\"destination\":\"exile\"", "indefinite"));
    private static string Hush()
        => Critter("t_hush", "Hush Test", "{3}", 2, 2, Repl("draw", "you", "skip", "", "indefinite"));
    private static string Calm()
        => Critter("t_calm", "Calm Test", "{3}", 2, 2,
            Repl("lifeLoss", "you", "skip", "", "indefinite") + ","
            + Repl("lifeGain", "you", "skip", "", "indefinite"));
    private static string EotFog()
        => Critter("t_eotf", "Brief Fog", "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":5,\"target\":\"you\"", "untilEndOfTurn"));
    private static string MoonRip()
        => Critter("t_moonr", "Moonlit Rest", "{3}", 2, 2, Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "whileSourceRemains"));
    private static string Gate()
        => Critter("t_gate", "Gated Fog", "{1}{W}", 2, 2,
            Repl("damage", "you", "preventDamage", ",\"amount\":5,\"target\":\"you\"", "asLongAs",
                "", ",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}"));
    private static string CmdGate()
        => Critter("t_cmdg", "Command Fog", "{3}", 2, 2,
            Repl("damage", "you", "preventDamage", ",\"amount\":5,\"target\":\"you\"", "asLongAs",
                "", ",\"while\":{\"condition\":\"controlsCommander\"}"));

    private static string Ache()
        => "{\"id\":\"t_ache\",\"oracleId\":\"t-ache\",\"name\":\"Ache Test\",\"manaCost\":\"{1}{B}{B}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"loseLife\",\"target\":\"eachOpponent\",\"amount\":2}]}}";
    private static string Drip()
        => "{\"id\":\"t_drip\",\"oracleId\":\"t-drip\",\"name\":\"Drip Test\",\"manaCost\":\"{2}{W}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":3}]}}";
    private static string Wrath()
        => "{\"id\":\"t_wrath\",\"oracleId\":\"t-wrath\",\"name\":\"Wrath Test\",\"manaCost\":\"{2}{W}{W}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":\"eachCreature\"}]}}";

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

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed, List<string>? commanders = null)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
            CommanderDefIds = commanders,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    private static List<string> Mine(params (string id, int n)[] parts)
        => TestHelpers.Deck(parts);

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

    /// <summary>Opponent attacks with attackerId; optionally our blockerId blocks. Resolves combat.
    /// Ages a sick attacker (summoning sickness) by ramping two turns first.</summary>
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

    /// <summary>Opponent murders the victim. Returns the log count just before the cast (probe window start).</summary>
    private static int OppMurder(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, m, victim);
        TestHelpers.ResolveAll(eng);
        return mark;
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    // --- loader bindings ---

    [MtgTest]
    public static void Test_Replacement_BindAll()
    {
        var db = Overlay(Fog(), FogBank(), Rip(), Umbrella(), Hush(), Calm(), EotFog(), MoonRip(), Gate(), CmdGate());
        var fog = db.Get("t_fog").Replacements![0];
        Assert.Equal("damage", fog.ReplacesEvent);
        Assert.Equal("you", fog.Scope);
        Assert.Equal("preventDamage", fog.InsteadNode);
        Assert.Equal(3, fog.InsteadAmount);
        Assert.Equal("you", fog.InsteadTarget);
        Assert.Equal("indefinite", fog.Duration);
        var fb = db.Get("t_fogbank").Replacements![0];
        Assert.Equal("self", fb.Scope);
        Assert.Equal("self", fb.InsteadTarget);
        Assert.Equal(2, fb.InsteadAmount);
        var rip = db.Get("t_rip").Replacements![0];
        Assert.Equal("dies", rip.ReplacesEvent);
        Assert.Equal("each", rip.Scope);
        Assert.Equal("moveZone", rip.InsteadNode);
        Assert.Equal("exile", rip.InsteadDestination);
        var umb = db.Get("t_umb").Replacements![0];
        Assert.Equal("self", umb.Scope);
        var hush = db.Get("t_hush").Replacements![0];
        Assert.Equal("draw", hush.ReplacesEvent);
        Assert.Equal("skip", hush.InsteadNode);
        var calm = db.Get("t_calm").Replacements!;
        Assert.Equal(2, calm.Count);
        Assert.Equal("lifeLoss", calm[0].ReplacesEvent);
        Assert.Equal("lifeGain", calm[1].ReplacesEvent);
        Assert.Equal("untilEndOfTurn", db.Get("t_eotf").Replacements![0].Duration);
        Assert.Equal("whileSourceRemains", db.Get("t_moonr").Replacements![0].Duration);
        var gate = db.Get("t_gate").Replacements![0];
        Assert.Equal("asLongAs", gate.Duration);
        Assert.Equal("grizzly", gate.WhileControlsDef);
        Assert.False(gate.WhileRequiresCommander);
        var cmd = db.Get("t_cmdg").Replacements![0];
        Assert.True(cmd.WhileRequiresCommander);
        Assert.Null(cmd.WhileControlsDef);
        foreach (var id in new[] { "t_fog", "t_fogbank", "t_rip", "t_umb", "t_hush", "t_calm", "t_eotf", "t_moonr", "t_gate", "t_cmdg" })
            Assert.True(db.Get(id).Supported, id + " must be supported (" + db.Get(id).UnsupportedReason + ")");
    }

    [MtgTest]
    public static void Test_Replacement_RejectDeferredInsteadAndChosenTargets()
    {
        // draw/gainLife instead are implemented (same-kind substitution + the
        // 0.2.16 cross-kind table: damage→draw, damage→gainLife flat-only,
        // draw/damage→token): they bind as specified; other cross pairs
        // (e.g. draw→gainLife) stay rejected naming the pairing.
        var draw = DslLoader.LoadFromJson(Doc(Critter("x_draw", "X", "{3}", 2, 2,
            Repl("draw", "you", "draw", ",\"amount\":1", "indefinite")))).Get("x_draw");
        Assert.True(draw.Supported, draw.UnsupportedReason ?? "");
        var gain = DslLoader.LoadFromJson(Doc(Critter("x_gain", "X", "{3}", 2, 2,
            Repl("lifeGain", "you", "gainLife", ",\"amount\":2", "indefinite")))).Get("x_gain");
        Assert.True(gain.Supported, gain.UnsupportedReason ?? "");
        var cross = DslLoader.LoadFromJson(Doc(Critter("x_cross", "X", "{3}", 2, 2,
            Repl("draw", "you", "gainLife", ",\"amount\":2", "indefinite")))).Get("x_cross");
        Assert.False(cross.Supported);
        Assert.Contains(cross.UnsupportedReason ?? "", "draw");
        // Chosen targets imply a selection replacements never perform.
        foreach (var t in new[] { "targetPlayer", "targetOpponent", "targetCreature", "targetPermanent", "targetAny" })
        {
            var d = DslLoader.LoadFromJson(Doc(Critter("x_tg", "X", "{3}", 2, 2,
                Repl("damage", "you", "preventDamage", ",\"amount\":2,\"target\":\"" + t + "\"", "indefinite")))).Get("x_tg");
            Assert.False(d.Supported, "chosen target " + t + " must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", t);
        }
    }

    [MtgTest]
    public static void Test_Replacement_RejectBadPairingsParams()
    {
        var cases = new (string id, string replaces, string instead, string needle)[]
        {
            ("x_mv", Repl("damage", "you", "moveZone", ",\"destination\":\"exile\"", "indefinite"), "unused", "moveZone"),
            ("x_pd", Repl("dies", "each", "preventDamage", ",\"amount\":2,\"target\":\"you\"", "indefinite"), "unused", "preventDamage"),
            ("x_sk", Repl("draw", "you", "skip", ",\"amount\":1", "indefinite"), "unused", "skip"),
            ("x_p0", Repl("damage", "you", "preventDamage", ",\"amount\":0,\"target\":\"you\"", "indefinite"), "unused", "amount"),
            ("x_md", Repl("dies", "each", "moveZone", "", "indefinite"), "unused", "destination"),
            ("x_mt", Repl("dies", "each", "moveZone", ",\"destination\":\"exile\",\"target\":\"you\"", "indefinite"), "unused", "target"),
            ("x_pn", Repl("damage", "you", "preventDamage", ",\"amount\":2", "indefinite"), "unused", "target"),
            ("x_pd2", Repl("damage", "you", "preventDamage", ",\"amount\":2,\"target\":\"you\",\"destination\":\"exile\"", "indefinite"), "unused", "destination"),
        };
        foreach (var (id, repl, _, needle) in cases)
        {
            var d = DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2, repl))).Get(id);
            Assert.False(d.Supported, id + " must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", needle);
        }
    }

    [MtgTest]
    public static void Test_Replacement_RejectUnknownsWhileRules()
    {
        string Bad(string id, string repl)
            => DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2, repl))).Get(id).UnsupportedReason ?? "";
        Assert.Contains(Bad("x_ev", Repl("combat", "you", "skip", "", "indefinite")), "combat");
        Assert.Contains(Bad("x_sc", Repl("draw", "them", "skip", "", "indefinite")), "them");
        Assert.Contains(Bad("x_fz", Repl("zoneChange", "each", "skip", "", "indefinite", ",\"fromZone\":\"vault\"")), "vault");
        Assert.Contains(Bad("x_nd", Repl("draw", "you", "counter", "", "indefinite")), "counter");
        Assert.Contains(Bad("x_du", Repl("draw", "you", "skip", "", "eons")), "eons");
        // Dies IS battlefield->graveyard: contradicting filters are a dead card.
        Assert.Contains(Bad("x_df", Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite", ",\"fromZone\":\"hand\"")), "fromZone");
        Assert.Contains(Bad("x_dt", Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite", ",\"toZone\":\"exile\"")), "toZone");
        // Explicit battlefield->graveyard on dies is the same shape: accepted.
        var ok = DslLoader.LoadFromJson(Doc(Critter("x_dok", "X", "{3}", 2, 2,
            Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite", ",\"fromZone\":\"battlefield\",\"toZone\":\"graveyard\"")))).Get("x_dok");
        Assert.True(ok.Supported, ok.UnsupportedReason ?? "");
        // asLongAs needs while; while on other durations is rejected.
        Assert.Contains(Bad("x_aw", Repl("damage", "you", "preventDamage", ",\"amount\":1,\"target\":\"you\"", "asLongAs")), "while");
        Assert.Contains(Bad("x_wo", Repl("damage", "you", "preventDamage", ",\"amount\":1,\"target\":\"you\"", "indefinite",
            "", ",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}")), "while");
        Assert.Contains(Bad("x_wc", Repl("damage", "you", "preventDamage", ",\"amount\":1,\"target\":\"you\"", "asLongAs",
            "", ",\"while\":{\"condition\":\"controlsCommander\",\"permanent\":\"grizzly\"}")), "controlsCommander");
    }

    // --- engine walkthroughs ---

    [MtgTest]
    public static void Test_Replacement_FogPartialExhaust()
    {
        // 0.3.31 (ruling 767b7d2 change 1, CR 615.10): a permanent's "prevent 3" applies to EACH damage event separately; it is
        // never counted down or exhausted. (Before 0.3.31 this pinned a shield: 0, then 1 through and retired, then 2.)
        var db = Overlay(Fog());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_fog", 4)), new List<string>(OppBase), 501);
        int fog = TestHelpers.SetupCreature(eng, 0, "t_fog");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog).Effect.Id;
        int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
        for (int hit = 1; hit <= 3; hit++)
        {
            int before = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
            Assert.Equal(0, dev.Amount, $"hit {hit}: 2 damage vs prevent 3, all prevented");
            Assert.Equal(20, eng.State.Players[0].Life);
            var apps = eng.Log.OfType<ReplacementAppliedEvent>().Skip(before).ToList();
            Assert.Equal(1, apps.Count);
            Assert.Equal(entryId, apps[0].ReplacementId);
            Assert.Null(apps[0].NewRemaining, "a static prevention states no remaining amount (615.10)");
            Assert.Equal(3, eng.State.ReplacementEffects.First(e => e.Id == entryId).ShieldRemaining);
        }
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "a static prevention never exhausts");
        Assert.Equal(a0 + 3, eng.Log.OfType<ReplacementAppliedEvent>().Count());
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_StateAtAcrossShieldExhaustion()
    {
        // Log/Seq lockstep regression (fog_shield shape): StateAt(dev.Seq)
        // must contain the damage event itself. AppendReplaced used to reserve
        // the main event's Seq first and log the applied/retired facts (higher
        // Seqs) BEFORE the main event (lower Seq), so TakeWhile(Seq <= dev.Seq)
        // stopped early and silently dropped the damage from reconstruction.
        var db = Overlay(Fog());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_fog", 4)), new List<string>(OppBase), 513);
        int fog = TestHelpers.SetupCreature(eng, 0, "t_fog");
        int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog).Effect.Id;
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        // 0.3.31 (615.10, ruling 767b7d2): the permanent's prevention is not a shield; the lockstep part stands (the applied fact is
        // logged after the damage event, and StateAt(dev.Seq) contains the damage). Before 0.3.31: 1 left, then 1 through and retired.
        // Hit 1: 2 prevented, life stays 20.
        AttackFromOpp(eng, bear, 0);
        var dev1 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev1.Amount);
        Assert.Equal(20, eng.State.Players[0].Life);
        var at1 = GameEngine.RebuildFromLog(eng.Log.TakeWhile(e => e.Seq <= dev1.Seq).ToList());
        Assert.Equal(20, at1.Players[0].Life);
        var app1 = eng.Log.OfType<ReplacementAppliedEvent>().First(a => a.TargetEventSeq == dev1.Seq);
        Assert.Equal(entryId, app1.ReplacementId);
        Assert.True(dev1.Seq < app1.Seq, "the applied fact follows its damage event");
        Assert.Null(app1.NewRemaining);
        var atApp1 = GameEngine.RebuildFromLog(eng.Log.TakeWhile(e => e.Seq <= app1.Seq).ToList());
        Assert.Equal(3, atApp1.ReplacementEffects.First(e => e.Id == entryId).ShieldRemaining);
        // Hit 2: the same — all 2 prevented, life 20, the entry stays.
        AttackFromOpp(eng, bear, 0);
        var dev2 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(0, dev2.Amount);
        Assert.Equal(20, eng.State.Players[0].Life);
        var at2 = GameEngine.RebuildFromLog(eng.Log.TakeWhile(e => e.Seq <= dev2.Seq).ToList());
        Assert.Equal(20, at2.Players[0].Life);
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "a static prevention never exhausts");
        var atEnd = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, atEnd), "full rebuild must equal live state");
        Assert.True(atEnd.ReplacementEffects.Any(e => e.Id == entryId), "the entry is still there in the rebuild");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_OrderingTwoShields()
    {
        var db = Overlay(Fog("t_fog3", "Fog Three", "indefinite", 3), Fog("t_fog2", "Fog Two", "indefinite", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_fog3", 4), ("t_fog2", 4)), new List<string>(OppBase), 502);
        int fog3 = TestHelpers.SetupCreature(eng, 0, "t_fog3");
        int fog2 = TestHelpers.SetupCreature(eng, 0, "t_fog2");
        int idOld = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog3).Effect.Id;
        int idNew = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog2).Effect.Id;
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        // 2 damage vs prevent 3 + prevent 2: the OLDER entry applies first and takes
        // all of it; the newer sees a fully-prevented remainder (no-op, no log).
        // 0.3.31 (615.10, ruling 767b7d2): both are a permanent's preventions, so the second hit is the same as the first (before
        // 0.3.31 the older was counted down to 1, then exhausted on hit 2 with the newer taking the last 1).
        int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
        for (int hit = 1; hit <= 2; hit++)
        {
            int before = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
            Assert.Equal(0, dev.Amount);
            var apps = eng.Log.OfType<ReplacementAppliedEvent>().Skip(before).ToList();
            Assert.Equal(1, apps.Count, $"hit {hit}: one application");
            Assert.Equal(idOld, apps[0].ReplacementId);
            Assert.Null(apps[0].NewRemaining);
        }
        Assert.Equal(a0 + 2, eng.Log.OfType<ReplacementAppliedEvent>().Count());
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == idOld || e.EffectId == idNew), "neither is exhausted");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_RestInPeaceSuppressesDiesTrigger()
    {
        var db = Overlay(Rip());
        var opps = TestHelpers.Deck(("swamp", 12), ("forest", 8), ("grizzly", 2), ("murder", 2), ("mire_imp", 4));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_rip", 4)), opps, 503);
        int rip = TestHelpers.SetupCreature(eng, 0, "t_rip");
        int imp = TestHelpers.SetupCreature(eng, 1, "mire_imp");
        // Murder the Imp (dies-draw you): exile-instead fires, no dies event,
        // so no trigger and no draw.
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, m, imp);
        TestHelpers.ResolveAll(eng);
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(x => x.OldObjectId == imp);
        Assert.NotNull(mv);
        Assert.Equal(Zone.Exile, mv!.NewObject.Zone);
        Assert.False(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "mire_imp"), "exiled imp must not place its dies trigger");
        Assert.Equal(0, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1));
        Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "moveZone"), "exile-instead must apply");
        Assert.True(eng.State.Battlefield.Contains(rip), "rest itself survives");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_SkipDrawScopeYou()
    {
        var db = Overlay(Hush());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_hush", 4)), new List<string>(OppBase), 504);
        int hush = TestHelpers.SetupCreature(eng, 0, "t_hush");
        int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
        // Window covering one draw step each: ours vanishes, theirs does not.
        TestHelpers.GoToMainFor(eng, 1);
        int d0 = eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0);
        int d1 = eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 1);
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= t + 2 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        Assert.Equal(0, eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0) - d0);
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 1) - d1);
        Assert.True(eng.Log.OfType<ReplacementAppliedEvent>().Any(a => a.ReplacementId == entryId && a.Kind == "skip"), "draw skip must apply");
        // Retirement resumes our draws: murder the Hush, then our next draw step draws.
        OppMurder(eng, hush);
        Assert.True(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "hush must retire with its source");
        TestHelpers.GoToMainFor(eng, 1);
        int d0b = eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0);
        int t2 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t2 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0) - d0b);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_SkipLifeLossAndGain()
    {
        var db = Overlay(Calm(), Ache(), Drip());
        var mine = TestHelpers.Deck(("forest", 12), ("plains", 6), ("t_calm", 4), ("t_drip", 4));
        var opps = TestHelpers.Deck(("swamp", 14), ("forest", 6), ("grizzly", 2), ("murder", 2), ("t_ache", 4));
        var eng = Fresh2P(db, mine, opps, 505);
        int calm = TestHelpers.SetupCreature(eng, 0, "t_calm");
        Assert.Equal(2, eng.Log.OfType<ReplacementCreatedEvent>().Count(e => e.Effect.SourceObjectId == calm));
        // Opponent's drain (lose 2 each opponent): skipped, life stays 20.
        TestHelpers.DrawUntilHas(eng, 1, "t_ache", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int ache = TestHelpers.HandCardOf(eng, 1, "t_ache");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, ache);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.Equal(0, eng.Log.Skip(mark).OfType<LifeChangedEvent>().Count(e => e.PlayerIndex == 0));
        Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "skip"), "life-loss skip must apply");
        // Our own gain-3: skipped too.
        TestHelpers.DrawUntilHas(eng, 0, "t_drip", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int drip = TestHelpers.HandCardOf(eng, 0, "t_drip");
        int mark2 = eng.Log.Count;
        TestHelpers.Cast(eng, 0, drip);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.Equal(0, eng.Log.Skip(mark2).OfType<LifeChangedEvent>().Count(e => e.PlayerIndex == 0));
        Assert.True(eng.Log.Skip(mark2).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "skip"), "life-gain skip must apply");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_SelfScopeFogBank()
    {
        var db = Overlay(FogBank());
        var opps = TestHelpers.Deck(("swamp", 12), ("forest", 12), ("grizzly", 4), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 24), ("t_fogbank", 4)), opps, 506);
        int bank = TestHelpers.SetupCreature(eng, 0, "t_fogbank");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        // Unblocked at our face: self-scope never matches damage to us.
        int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
        AttackFromOpp(eng, bear, 0);
        var dev = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat);
        Assert.Equal(2, dev.Amount);
        Assert.Equal(18, eng.State.Players[0].Life);
        Assert.Equal(a0, eng.Log.OfType<ReplacementAppliedEvent>().Count());
        // Blocked by the bank itself: prevented.
        int bear2 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        AttackFromOpp(eng, bear2, 0, bank);
        var dev2 = eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientObjectId == bank && d.IsCombat);
        Assert.Equal(0, dev2.Amount);
        Assert.Equal(0, eng.State.Objects[bank].Damage);
        Assert.Equal(a0 + 1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_WrathExileInstead()
    {
        var db = Overlay(Rip(), Wrath());
        var mine = TestHelpers.Deck(("forest", 12), ("plains", 10), ("t_rip", 4), ("t_wrath", 4), ("grizzly", 4));
        var eng = Fresh2P(db, mine, new List<string>(OppBase), 507);
        int rip = TestHelpers.SetupCreature(eng, 0, "t_rip");
        int bear1 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int bear2 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int victims = eng.State.Battlefield.Count(id => db.Get(eng.State.Objects[id].DefinitionId).IsCreature);
        Assert.True(victims >= 3, "need rest + two bears on board");
        TestHelpers.DrawUntilHas(eng, 0, "t_wrath", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(2, 0, 0, 0, 0, 0, 2));
        int wrath = TestHelpers.HandCardOf(eng, 0, "t_wrath");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, wrath);
        TestHelpers.ResolveAll(eng);
        // Every creature exiled (including the Rest itself); nothing died.
        Assert.False(eng.State.Battlefield.Any(id => db.Get(eng.State.Objects[id].DefinitionId).IsCreature), "no creature may survive");
        Assert.Equal(victims, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "moveZone"));
        Assert.Equal(0, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .Count(m => m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard && m.CauseStackId != null));
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.MassDestroy), "no MassDestroy resolution");
        Assert.True(eng.State.Battlefield.Contains(rip) == false, "rest exiled itself");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_SelfDiesExile()
    {
        var db = Overlay(Umbrella());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_umb", 4)), new List<string>(OppBase), 508);
        int umb = TestHelpers.SetupCreature(eng, 0, "t_umb");
        int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == umb).Effect.Id;
        int mark = OppMurder(eng, umb);
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == umb);
        Assert.NotNull(mv);
        Assert.Equal(Zone.Exile, mv!.NewObject.Zone);
        Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "moveZone" && a.ReplacementId == entryId));
        Assert.True(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "source exit must retire its entries");
        Assert.False(eng.State.ReplacementEffects.Any(e => e.Id == entryId), "entry must be gone from state");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Replacement_Durations()
    {
        var db = Overlay(EotFog(), MoonRip(), Gate(), CmdGate());
        // untilEndOfTurn: expires in cleanup; the next hit goes through.
        {
            var eng = Fresh2P(db, Mine(("forest", 20), ("t_eotf", 4)), new List<string>(OppBase), 509);
            int fog = TestHelpers.SetupCreature(eng, 0, "t_eotf");
            int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == fog).Effect.Id;
            int t0 = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
                && e.Pending is PriorityActionRequest, 1200);
            Assert.True(eng.Log.OfType<ReplacementExpiredEvent>().Any(e => e.EffectId == entryId), "EOT replacement must expire");
            int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
            int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            Assert.Equal(2, eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat).Amount);
            Assert.Equal(a0, eng.Log.OfType<ReplacementAppliedEvent>().Count());
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // whileSourceRemains: murdering the source retires it; deaths go normal after.
        {
            var moonOpps = TestHelpers.Deck(("swamp", 12), ("forest", 12), ("grizzly", 4), ("murder", 4));
            var eng = Fresh2P(db, Mine(("forest", 20), ("t_moonr", 4), ("grizzly", 4)), moonOpps, 510);
            int moon = TestHelpers.SetupCreature(eng, 0, "t_moonr");
            int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == moon).Effect.Id;
            OppMurder(eng, moon);
            Assert.True(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entryId), "source exit must retire");
            int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
            int mark = OppMurder(eng, bear);
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == bear);
            Assert.NotNull(mv);
            Assert.Equal(Zone.Graveyard, mv!.NewObject.Zone);
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // asLongAs-controls: holds, then closes when the named permanent leaves.
        {
            var eng = Fresh2P(db, Mine(("forest", 12), ("plains", 6), ("t_gate", 4), ("grizzly", 4)), new List<string>(OppBase), 511);
            int gate = TestHelpers.SetupCreature(eng, 0, "t_gate");
            int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
            int entryId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == gate).Effect.Id;
            int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
            int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            Assert.Equal(0, eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat).Amount);
            Assert.Equal(a0 + 1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
            OppMurder(eng, buddy);
            int a1 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            Assert.Equal(2, eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat).Amount);
            Assert.Equal(a1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
            Assert.True(eng.State.ReplacementEffects.Any(e => e.Id == entryId), "gated entry stays listed while closed");
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // asLongAs-controlsCommander: a buddy copy of the card holds the gate.
        {
            var eng = Fresh2P(db, Mine(("forest", 20), ("t_cmdg", 4)), new List<string>(OppBase), 512,
                new List<string> { "t_cmdg", null! /* W1: seat 1 has no commander; NewGame skips a null entry (name mode, O-24) */ });
            int src = TestHelpers.SetupCreature(eng, 0, "t_cmdg");
            int pal = TestHelpers.SetupCreature(eng, 0, "t_cmdg");
            int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
            int a0 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            Assert.Equal(0, eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat).Amount);
            Assert.Equal(a0 + 1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
            OppMurder(eng, pal);
            int a1 = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            AttackFromOpp(eng, bear, 0);
            Assert.Equal(0, eng.Log.OfType<DamageDealtEvent>().Last(d => d.RecipientPlayerIndex == 0 && d.IsCombat).Amount);
            Assert.Equal(a1 + 1, eng.Log.OfType<ReplacementAppliedEvent>().Count());
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
    }

    // --- describe goldens ---

    [MtgTest]
    public static void Test_Replacement_DescribeGoldens()
    {
        var db = Overlay(Fog(), Rip(), Hush(), Calm(), Umbrella());
        Assert.Contains(Describe.Card(db.Get("t_fog")), "If damage would be dealt to you, prevent 3 of that damage.");
        Assert.Contains(Describe.Card(db.Get("t_rip")), "If a creature would die, exile it instead.");
        Assert.Contains(Describe.Card(db.Get("t_hush")), "If you would draw a card, that doesn't happen.");
        Assert.Contains(Describe.Card(db.Get("t_calm")), "If you would lose life, that doesn't happen.");
        Assert.Contains(Describe.Card(db.Get("t_calm")), "If you would gain life, that doesn't happen.");
        Assert.Contains(Describe.Card(db.Get("t_umb")),
            "If Umbrella Test would die, exile it instead.");
    }

    // --- check-card + manifest ---

    [MtgTest]
    public static void Test_Replacement_CheckCardPass()
    {
        string fogOut = OutcomeOf(CheckCard.RunJson(Doc(Fog())), "t_fog");
        Assert.True(fogOut.StartsWith("pass"), fogOut);
        string ripOut = OutcomeOf(CheckCard.RunJson(Doc(Rip())), "t_rip");
        Assert.True(ripOut.StartsWith("pass"), ripOut);
        string hushOut = OutcomeOf(CheckCard.RunJson(Doc(Hush())), "t_hush");
        Assert.True(hushOut.StartsWith("pass"), hushOut);
    }

    [MtgTest]
    public static void Test_Replacement_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.79", root.GetProperty("engine").GetString());
        var nodes = root.GetProperty("insteadNodes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(nodes.SetEquals(new[] { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", "addDamage", "lifeFloor", "riot" }), "instead nodes must be exactly the hook six + C1's three entry modifications + batch 3's enterAsCopy and choose (v0.27) + batch 4's addDamage and lifeFloor (v0.28, D76) + riot (v0.46, D106)");
        Assert.Equal(0, root.GetProperty("insteadNodesDefinedNotImplemented").GetArrayLength());
        var events = root.GetProperty("replacesEvents").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(events.SetEquals(new[] { "draw", "damage", "dies", "zoneChange", "lifeGain", "lifeLoss", "entersBattlefield" }), "the six replaces events + C1's entersBattlefield route");
        // One-shot positions still report the instead-only nodes as not implemented (manifest hygiene).
        var oneShot = root.GetProperty("effectNodesDefinedNotImplemented").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(oneShot.SetEquals(new[] { "skip" }), "one-shot set drops the copy nodes in 0.2.8, and preventDamage in 0.3.42 (D76)");
        // Triangle: every implemented instead node binds in replacement position;
        // unlisted cross pairs (e.g. draw→gainLife) stay rejected naming the pairing.
        var okEach = DslLoader.LoadFromJson(Doc(Rip("t_tri", "Tri"))).Get("t_tri");
        Assert.True(okEach.Supported, okEach.UnsupportedReason ?? "");
        var okDraw = DslLoader.LoadFromJson(Doc(Critter("t_tri2", "Tri", "{3}", 2, 2,
            Repl("draw", "you", "draw", ",\"amount\":2", "indefinite")))).Get("t_tri2");
        Assert.True(okDraw.Supported, okDraw.UnsupportedReason ?? "");
        var badCross = DslLoader.LoadFromJson(Doc(Critter("t_tri3", "Tri", "{3}", 2, 2,
            Repl("draw", "you", "gainLife", ",\"amount\":2", "indefinite")))).Get("t_tri3");
        Assert.False(badCross.Supported);
        Assert.Contains(badCross.UnsupportedReason ?? "", "draw");
    }
}
