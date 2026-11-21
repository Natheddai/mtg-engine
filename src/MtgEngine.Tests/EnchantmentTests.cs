using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice T1 of ruling 669541a (0.3.6): plain Enchantment only. Scenario ids P1/P2 are the Aura walkthrough's test plan
/// (docs/walkthroughs/2026-11-20-auras-enchantment.md §8, parked). Every scenario calls ValidateState and asserts replay equality.</summary>
public static class EnchantmentTests
{
    private const string Mine = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";

    private static string Ench(string id, string subtypes, string abilities, string extra = "", string types = "[\"Enchantment\"]")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":" + types
           + (subtypes.Length > 0 ? ",\"subtypes\":[" + subtypes + "]" : "") + extra + ",\"abilities\":[" + abilities + "]}";

    private static readonly string Anthem = "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + Mine + ",\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\"}";
    private static string Doc(string v, params string[] cards) => "{\"schemaVersion\":\"" + v + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in D1SbaLoopTests.Db().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc("0.8", Ench("en_anthem", "", Anthem))).All)
        { Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _db = new CardDatabase(merged.Values);
    }

    // ------------------------------------------------------------------ P1: a plain enchantment is cast, enters, and its static applies
    [MtgTest]
    public static void Test_T1_P1_PlainEnchantment_CastsAndAnthemApplies()
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = 9801, Cards = Db(),
            Decklists = new List<List<string>>
            {
                TestHelpers.Deck(("forest", 22), ("en_anthem", 8), ("grizzly", 8)),
                TestHelpers.Deck(("forest", 22), ("grizzly", 16)),
            },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        var before = EffectHooks.LayeredPT(eng.State.Objects[bear], eng.State, eng.Cards);
        int en = TestHelpers.SetupCreature(eng, 0, "en_anthem");
        Assert.True(eng.State.Battlefield.Contains(en), "303.2 / 608.3: the enchantment spell entered the battlefield");
        Assert.Equal(CardKind.Enchantment, eng.Cards.Get("en_anthem").Kind, "single-type Enchantment");
        Assert.False(EffectHooks.IsCreatureDerived(eng.State.Objects[en], eng.State, eng.Cards), "a noncreature permanent");
        var after = EffectHooks.LayeredPT(eng.State.Objects[bear], eng.State, eng.Cards);
        Assert.Equal((before.power + 1, before.toughness + 1), after, "my creatures get +1/+1 from the anthem (layer 7c)");
        Check(eng);
    }

    // ------------------------------------------------------------------ P2: loader rows, the subtype gate, the spell-body constraint
    [MtgTest]
    public static void Test_T1_P2_Loader_SubtypeGateMultiTypeAndSpellBody()
    {
        var ok = DslLoader.LoadFromJson(Doc("0.8", Ench("en_ok", "", Anthem), Ench("en_shrine", "\"Shrine\"", Anthem)));
        foreach (var d in ok.All) Assert.True(d.Supported, d.Id + " loads: " + d.UnsupportedReason);

        foreach (var sub in new[] { "Saga", "Class", "Room", "Case", "Role", "Background", "Aura" })
        {
            string id = "en_" + sub.ToLowerInvariant();
            var d = DslLoader.LoadFromJson(Doc("0.8", Ench(id, "\"" + sub + "\"", Anthem))).Get(id);
            Assert.False(d.Supported, sub + " must not load");
            Assert.Equal(RejectionCauses.Unimplemented, d.UnsupportedCause, sub + " cause");
            Assert.True((d.UnsupportedReason ?? "").Contains("enchantment subtype '" + sub + "' not implemented"), sub + ": " + d.UnsupportedReason);
        }
        // Enchantment Creature (multi-type) and a spell body on an enchantment.
        var mt = DslLoader.LoadFromJson(Doc("0.8", Ench("en_multi", "", Anthem, ",\"power\":1,\"toughness\":1", "[\"Enchantment\",\"Creature\"]"))).Get("en_multi");
        Assert.True(!mt.Supported && mt.UnsupportedCause == RejectionCauses.Unimplemented && (mt.UnsupportedReason ?? "").Contains("multi-type"), "multi-type: " + mt.UnsupportedReason);
        string body = Ench("en_body", "", Anthem).Replace("\"abilities\":", "\"spell\":{\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]},\"abilities\":");
        var sb = DslLoader.LoadFromJson(Doc("0.8", body)).Get("en_body");
        Assert.True(!sb.Supported && sb.UnsupportedCause == RejectionCauses.Constraint && (sb.UnsupportedReason ?? "").Contains("spellBodyNotOnEnchantment"), "spell body: " + sb.UnsupportedReason);

        // Ablation 1: without the constraint the tables accept a spell body on an enchantment.
        using var bd = JsonDocument.Parse(body);
        Assert.False(V06Checker.Check(bd.RootElement, minor: 8).Supported, "live: rejected");
        var noC = V06Tables.Default with { Constraints = V06Tables.Default.Constraints.Where(c => c.Id != "spellBodyNotOnEnchantment").ToArray() };
        Assert.True(V06Checker.Check(bd.RootElement, noC, minor: 8).Supported, "ablation: spellBodyNotOnEnchantment deleted -> accepted");
        // Ablation 2: without the gate a Saga loads as a plain enchantment (the silent no-rules failure the gate prevents).
        using var sd = JsonDocument.Parse(Ench("en_saga2", "\"Saga\"", Anthem));
        Assert.False(V06Checker.Check(sd.RootElement, minor: 8).Supported, "live: Saga rejected");
        var noG = V06Tables.Default with { UnimplementedSubtypes = Array.Empty<string>() };
        Assert.True(V06Checker.Check(sd.RootElement, noG, minor: 8).Supported, "ablation: gate cleared -> a Saga is accepted as a plain enchantment");
        Check(GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 9802, Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(("forest", 40)), TestHelpers.Deck(("forest", 40)) } }));
    }

    // ------------------------------------------------------------------ oracle: the chosen-target slot is read by position (ruling 669541a compiler question)
    // activatedTargets.attach is meaningful: the engine's checker reads the word in the effect's chosen-target slot (position "target";
    // attach names it `to`) and requires it in the table. The reference oracle used to track the slot by FIELD NAME ("target"), so an
    // attach never set it and the shape check was skipped (a card the engine rejects as Constraint was accepted).
    [MtgTest]
    public static void Test_T1_Oracle_AttachToSlot_IsShapeChecked()
    {
        string Equip(string id, string to) => "{\"id\":\"" + id + "\",\"oracleId\":\"x\",\"name\":\"x\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
            + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"timing\":\"sorcery\","
            + "\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":" + to + "}]}]}";
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var words = new[] { ("targetCreatureYouControl", "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}"),
                            ("targetCreature", "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}") };
        foreach (var (w, sel) in words)
        {
            string json = Equip("x_eq_" + w.ToLowerInvariant(), sel);
            var d = DslLoader.LoadFromJson(Doc("0.8", json)).All.First();
            var o = oracle.Check(json, "0.8");
            Assert.True(o.Supported == d.Supported && (d.Supported || o.Cause == d.UnsupportedCause),
                $"attach to '{w}': oracle {o.Supported}/{o.Cause} vs loader {d.Supported}/{d.UnsupportedCause} ({d.UnsupportedReason})");
            Assert.Equal(w == "targetCreatureYouControl", d.Supported, "only the word in activatedTargets.attach loads (" + d.UnsupportedReason + ")");
            if (!d.Supported) Assert.Equal(RejectionCauses.Constraint, o.Cause, "an unimplemented attach target is a Constraint");
        }
    }

    // ------------------------------------------------------------------ oracle: the subtype gate (ruling 4ff86d6 compiler finding)
    // `unimplementedSubtypes` is generated under the manifest's `v06` object; the 0.3.6 oracle read it from the root and threw.
    [MtgTest]
    public static void Test_T1_Oracle_UnimplementedSubtypes_ReadFromV06()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (id, sub) in new[] { ("en_o_saga", "\"Saga\""), ("en_o_shrine", "\"Shrine\""), ("en_o_none", "") })
        {
            string json = Ench(id, sub, Anthem);
            var d = DslLoader.LoadFromJson(Doc("0.8", json)).All.First();
            ManifestOracle.Result o;
            try { o = oracle.Check(json, "0.8"); }
            catch (Exception ex) { Assert.True(false, $"{id}: oracle threw {ex.GetType().Name}: {ex.Message}"); return; }
            Assert.True(o.Supported == d.Supported && (d.Supported || o.Cause == d.UnsupportedCause),
                $"{id}: oracle {o.Supported}/{o.Cause} vs loader {d.Supported}/{d.UnsupportedCause} ({d.UnsupportedReason})");
        }
    }
}
