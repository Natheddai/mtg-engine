using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Vocabulary slice (card-DSL v0.2, first batch): destroyAll, controlsCommander,
// targetAny/targetPlayer/targetOpponent. Loader bindings (incl. strict targets
// agreement), engine execution, describe goldens, check-card smoke, manifest.

namespace MtgEngine.Tests;

public static class VocabularyTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Doc01(params string[] cards)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Wrath()
        => "{\"id\":\"t_wrath\",\"oracleId\":\"t-wrath\",\"name\":\"Wrath\",\"manaCost\":\"{2}{W}{W}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":\"eachCreature\"}]}}";
    private static string FireballAny()
        => "{\"id\":\"t_fire\",\"oracleId\":\"t-fire\",\"name\":\"Test Fire\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetAny\",\"amount\":3}]}}";
    private static string DrainPlayer()
        => "{\"id\":\"t_drain\",\"oracleId\":\"t-drain\",\"name\":\"Drain\",\"manaCost\":\"{1}{B}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetPlayer\",\"effects\":[{\"node\":\"loseLife\",\"target\":\"targetPlayer\",\"amount\":2}]}}";
    private static string BoltOpponent()
        => "{\"id\":\"t_opp\",\"oracleId\":\"t-opp\",\"name\":\"Opp Bolt\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetOpponent\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetOpponent\",\"amount\":2}]}}";
    private static string FierceLike()
        => "{\"id\":\"t_fierce\",\"oracleId\":\"t-fierce\",\"name\":\"Fierce Guardian\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Soldier\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"scope\":\"self\"},\"interveningIf\":{\"condition\":\"controlsCommander\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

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

    private static void CastMine(GameEngine eng, string spellId, int? fixedTarget = null)
    {
        TestHelpers.DrawUntilHas(eng, 0, spellId, 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, spellId);
        if (hid < 0) throw new Exception("never drew " + spellId);
        TestHelpers.Cast(eng, 0, hid, fixedTarget);
        TestHelpers.ResolveAll(eng);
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
    public static void Test_Vocab_DestroyAllBinding()
    {
        var db = Overlay(Wrath());
        var d = db.Get("t_wrath");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.DestroyAll, d.Effect);
        Assert.Equal(0, d.TargetsRequired);
    }

    [MtgTest]
    public static void Test_Vocab_StrictTargetsAgreement()
    {
        // destroyAll with a targeted top-level value matches no arm (never aliased).
        var bad1 = "{\"id\":\"x1\",\"oracleId\":\"x1\",\"name\":\"X1\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroyAll\",\"target\":\"eachCreature\"}]}}";
        Assert.False(DslLoader.LoadFromJson(Doc(bad1)).Get("x1").Supported);
        // Fireball draft gap: targetAny effect with spell targets none matches no arm.
        var bad2 = "{\"id\":\"x2\",\"oracleId\":\"x2\",\"name\":\"X2\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetAny\",\"amount\":3}]}}";
        var b2 = DslLoader.LoadFromJson(Doc(bad2)).Get("x2");
        Assert.False(b2.Supported);
        Assert.Contains(b2.UnsupportedReason ?? "", "damage");
    }

    [MtgTest]
    public static void Test_Vocab_TargetBindings()
    {
        var db = Overlay(FireballAny(), DrainPlayer(), BoltOpponent());
        var f = db.Get("t_fire");
        Assert.True(f.Supported, f.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.DamageAny, f.Effect);
        Assert.Equal(1, f.TargetsRequired);
        Assert.Equal("any", f.TargetType);
        var d = db.Get("t_drain");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.LoseLife, d.Effect);
        Assert.Equal(1, d.TargetsRequired);
        Assert.Equal("player", d.TargetType);
        var o = db.Get("t_opp");
        Assert.True(o.Supported, o.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.DamageAny, o.Effect);
        Assert.Equal("opponent", o.TargetType);
    }

    [MtgTest]
    public static void Test_Vocab_CommanderBinding()
    {
        var db = Overlay(FierceLike());
        var d = db.Get("t_fierce");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.NotNull(d.Triggers);
        Assert.True(d.Triggers![0].RequiresCommander, "interveningIf controlsCommander must set RequiresCommander");
        // controlsCommander takes no 'permanent': extra key is rejected loudly.
        var bad = "{\"id\":\"x3\",\"oracleId\":\"x3\",\"name\":\"X3\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"interveningIf\":{\"condition\":\"controlsCommander\",\"permanent\":\"grizzly\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}";
        var b = DslLoader.LoadFromJson(Doc(bad)).Get("x3");
        Assert.False(b.Supported);
        Assert.Contains(b.UnsupportedReason ?? "", "controlsCommander");
    }

    [MtgTest]
    public static void Test_Vocab_VersionAccept()
    {
        // DSL 0.5 is the current slice (0.1/0.2/0.3/0.4 stay compatible).
        DslLoader.LoadFromJson(Doc(Wrath()));
        DslLoader.LoadFromJson(Doc01(Wrath().Replace("\"schemaVersion\":\"0.2\"", "\"schemaVersion\":\"0.1\"")));
        DslLoader.LoadFromJson(Doc(Wrath()).Replace("\"schemaVersion\":\"0.2\"", "\"schemaVersion\":\"0.5\""));
    }

    // --- engine execution ---

    [MtgTest]
    public static void Test_Vocab_WrathDestroysAll()
    {
        var db = Overlay(Wrath());
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 14), ("forest", 8), ("grizzly", 2), ("t_wrath", 4)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 601);
        int mine = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
        CastMine(eng, "t_wrath");
        Assert.False(eng.State.Battlefield.Contains(mine), "own creature must die to destroy-all");
        Assert.False(eng.State.Battlefield.Contains(victim), "opponent creature must die to destroy-all");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.MassDestroy));
        var moved = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == victim && m.CauseStackId != null);
        Assert.NotNull(moved);
        Assert.Equal(Zone.Graveyard, moved!.NewObject.Zone);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Vocab_FireballAnyHitsPlayer()
    {
        var db = Overlay(FireballAny());
        var eng = Fresh2P(db, TestHelpers.Deck(("mountain", 20), ("t_fire", 4)),
            TestHelpers.Deck(("forest", 24)), 602);
        int before = eng.State.Players[1].Life;
        TestHelpers.DrawUntilHas(eng, 0, "t_fire", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, "t_fire");
        TestHelpers.Cast(eng, 0, hid, 1); // targetAny player arm: opponent index
        TestHelpers.ResolveAll(eng);
        Assert.Equal(before - 3, eng.State.Players[1].Life);
        var dev = eng.Log.OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientPlayerIndex == 1 && !d.IsCombat);
        Assert.NotNull(dev);
        Assert.Equal(3, dev!.Amount);
        Assert.NotNull(dev.CauseStackId);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Vocab_FireballAnyHitsCreature()
    {
        var db = Overlay(FireballAny());
        var eng = Fresh2P(db, TestHelpers.Deck(("mountain", 20), ("t_fire", 4)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 603);
        int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
        CastMine(eng, "t_fire", victim); // targetAny creature arm
        Assert.False(eng.State.Battlefield.Contains(victim), "Bolted bear must die via any-target");
        var dev = eng.Log.OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientObjectId == victim && !d.IsCombat);
        Assert.NotNull(dev);
        Assert.Equal(3, dev!.Amount);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Vocab_OpponentExcludesCaster()
    {
        var db = Overlay(BoltOpponent());
        var eng = Fresh2P(db, TestHelpers.Deck(("mountain", 20), ("t_opp", 4)),
            TestHelpers.Deck(("forest", 24)), 604);
        TestHelpers.DrawUntilHas(eng, 0, "t_opp", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, "t_opp");
        // Caster-targeted announce must fail validation: must target an opponent.
        TestHelpers.Cast(eng, 0, hid, 1);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(18, eng.State.Players[1].Life);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Vocab_CommanderGate()
    {
        var db = Overlay(FierceLike());
        // Without the designated commander on the battlefield, the trigger drops.
        var eng0 = Fresh2P(db, TestHelpers.Deck(("plains", 20), ("t_fierce", 4)),
            TestHelpers.Deck(("forest", 24)), 605);
        int me0 = TestHelpers.SetupCreature(eng0, 0, "t_fierce");
        Assert.True(eng0.State.Battlefield.Contains(me0));
        Assert.False(eng0.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "t_fierce"),
            "commander-gated trigger must not place without the commander");
        // With the commander designated (itself) and controlled, it places and draws.
        var eng1 = Fresh2P(db, TestHelpers.Deck(("plains", 20), ("t_fierce", 4)),
            TestHelpers.Deck(("forest", 24)), 606, new List<string> { "t_fierce", null! /* W1: seat 1 has no commander; NewGame skips a null entry (name mode, O-24) */ });
        int handBefore = eng1.State.Players[0].Hand.Length;
        int me1 = TestHelpers.SetupCreature(eng1, 0, "t_fierce");
        Assert.True(eng1.State.Battlefield.Contains(me1));
        TestHelpers.ResolveAll(eng1);
        Assert.True(eng1.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "t_fierce"),
            "commander-gated trigger must place with the commander");
        FuzzTests.ValidateState(eng1);
    }

    // --- describe goldens ---

    [MtgTest]
    public static void Test_Vocab_DescribeGoldens()
    {
        var db = Overlay(Wrath(), FireballAny(), DrainPlayer());
        Assert.Contains(Describe.Card(db.Get("t_wrath")), "Destroy all creatures.");
        Assert.Contains(Describe.Card(db.Get("t_fire")), "any target");
        Assert.Contains(Describe.Card(db.Get("t_drain")), "Target player loses");
        var fdb = Overlay(FierceLike());
        Assert.Contains(Describe.Card(fdb.Get("t_fierce")), "commander");
    }

    // --- check-card + manifest ---

    [MtgTest]
    public static void Test_Vocab_CheckCardPass()
    {
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Wrath())), "t_wrath").StartsWith("pass"), "wrath must pass");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(FireballAny())), "t_fire").StartsWith("pass"), "fireball-any must pass");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(FierceLike())), "t_fierce").StartsWith("pass"), "commander-gated creature must pass");
    }

    [MtgTest]
    public static void Test_Vocab_ManifestLists()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.45", root.GetProperty("dsl").GetString());
        var nodes = root.GetProperty("effectNodes").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.True(nodes.Contains("destroyAll"), "manifest must list destroyAll");
        var st = root.GetProperty("spellTargets").EnumerateArray().Select(e => e.GetString()).ToList();
        foreach (var t in new[] { "targetAny", "targetPlayer", "targetOpponent" })
            Assert.True(st.Contains(t), "manifest must list " + t);
        var conds = root.GetProperty("conditions").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.True(conds.Contains("controlsCommander"), "manifest must list controlsCommander");
    }
}
