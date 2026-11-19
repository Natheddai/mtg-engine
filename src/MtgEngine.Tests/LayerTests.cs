using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Layers/derived reads slice (card-DSL v0.2, third batch): all nine
// layer-mapped static nodes (setController L2, changeTypes L4, changeColors L5,
// grant/remove/removeAll L6, definePT 7a, setPT 7b, modifyPT 7c + 7d counters),
// per-object per-layer derivation with dependency-then-timestamp order, the
// effective-ability view, and the same-application grant-before-removal
// tiebreak. Loader bindings, layer ordering units, engine walkthroughs
// (Humility x Rancor both orders, Imp/Rune-Mare/dork/ward silencing,
// dependency, tiebreak, worked tiebreak example, 7a/7b/7c/7d,
// control/types/colors, gates, expiry), describe goldens, check-card pass,
// manifest flip.
//
// Test-shape rule: every layer card is a deliberately-cast CREATURE (generic
// {3} cost, mono-forest decks). Lands would auto-play during ramping and
// scramble effect timestamps, so they are never used as static sources here.

namespace MtgEngine.Tests;

public static class LayerTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string St(string node, string target, string dur, string extra = "")
        => "{\"kind\":\"static\",\"static\":\"" + node + "\",\"target\":\"" + target
            + "\",\"duration\":\"" + dur + "\"" + extra + "}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    // All engine-test statics ride generic {3} creatures (no color screw, no auto-play).
    internal static string Hum() => Critter("t_hum", "Humility Monk", "{3}", 2, 2,
        St("removeAllAbilities", "eachCreature", "indefinite") + ","
        + St("setPT", "eachCreature", "indefinite", ",\"power\":1,\"toughness\":1"));
    private static string Ran() => Critter("t_ran", "Rancor Pup", "{3}", 2, 2,
        St("modifyPT", "creaturesYouControl", "indefinite", ",\"power\":2,\"toughness\":0") + ","
        + St("grantKeyword", "creaturesYouControl", "indefinite", ",\"keyword\":\"trample\""));
    private static string Dep1() => Critter("t_dep1", "Decreaser", "{3}", 2, 2,
        St("changeTypes", "eachCreature", "indefinite", ",\"removeTypes\":[\"Creature\"]"));
    private static string Dep2() => Critter("t_dep2", "Sky Pup", "{3}", 2, 2,
        St("grantKeyword", "eachCreature", "indefinite", ",\"keyword\":\"flying\""));
    private static string Tie() => Critter("t_tie", "Tiebreak Pup", "{3}", 2, 2,
        St("grantKeyword", "eachCreature", "indefinite", ",\"keyword\":\"flying\"") + ","
        + St("removeAllAbilities", "eachCreature", "indefinite"));
    // Worked tiebreak example (Darksteel-Mutation shape, minus the aura/type
    // change v0.2 cannot target: no land teams, no attachment). The strip is
    // listed FIRST and the grant second — the adversarial order — so survival
    // proves the same-(source, timestamp) grant-before-removal tiebreak, not
    // list order. Shipped as a zip example (moonbound_seraph.json).
    private static string Moon() => Critter("moonbound_seraph", "Moonbound Seraph", "{3}", 2, 2,
        St("removeAllAbilities", "eachCreature", "indefinite") + ","
        + St("grantKeyword", "eachCreature", "indefinite", ",\"keyword\":\"flying\""));
    private static string Set() => Critter("t_set", "Set Pup", "{3}", 2, 2,
        St("setPT", "eachCreature", "indefinite", ",\"power\":3,\"toughness\":5"));
    private static string Dfine() => Critter("t_dfine", "Define Pup", "{3}", 2, 2,
        St("definePT", "eachCreature", "indefinite", ",\"power\":0,\"toughness\":7"));
    private static string Ctl() => Critter("t_ctl", "Control Pup", "{3}", 2, 2,
        St("setController", "eachCreature", "indefinite", ",\"player\":\"you\""));
    private static string Col() => Critter("t_col", "Paint Pup", "{3}", 2, 2,
        St("changeColors", "eachCreature", "indefinite", ",\"colors\":[\"R\"]"));
    private static string Eotm() => Critter("t_eotm", "Brief Pup", "{3}", 2, 2,
        St("modifyPT", "eachCreature", "untilEndOfTurn", ",\"power\":1,\"toughness\":1"));
    internal static string Dork() => Critter("t_dork", "Llanowar Test", "{1}{G}", 1, 1,
        "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"amount\":1,\"target\":\"you\"}]}");
    private static string Gate() => Critter("t_gate", "Gated Wings", "{1}{W}", 2, 2,
        St("grantKeyword", "creaturesYouControl", "asLongAs",
            ",\"keyword\":\"flying\",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}"));
    private static string Hound() => "{\"id\":\"t_hound\",\"oracleId\":\"t-hound\",\"name\":\"Humility Hound\","
        + "\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Hound\"],\"power\":2,\"toughness\":2,"
        + "\"keywords\":[\"flying\",\"ward\"],\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}]},"
        + St("removeAllAbilities", "eachCreature", "indefinite") + ","
        + St("setPT", "eachCreature", "indefinite", ",\"power\":1,\"toughness\":1") + "]}";
    private static string Pup() => Critter("t_pup", "Rancor Pup", "{2}{G}", 2, 2,
        St("modifyPT", "creaturesYouControl", "indefinite", ",\"power\":2,\"toughness\":0") + ","
        + St("grantKeyword", "creaturesYouControl", "indefinite", ",\"keyword\":\"trample\""));
    private static string Base() => "{\"id\":\"t_base\",\"oracleId\":\"t-base\",\"name\":\"Trample Bear\","
        + "\"manaCost\":\"{1}{G}\",\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],"
        + "\"power\":2,\"toughness\":2,\"keywords\":[\"trample\"]}";

    internal static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    internal static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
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

    private static List<string> OppMurderDeck() => TestHelpers.Deck(("swamp", 28), ("murder", 4));
    internal static List<string> OppForestDeck() => TestHelpers.Deck(("forest", 40));

    private static void OppMurders(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        TestHelpers.Cast(eng, 1, m, victim);
        TestHelpers.ResolveAll(eng);
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        FuzzTests.ValidateStateObserver?.Invoke(eng); // A2 order gate collects scenario engines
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
    public static void Test_Layer_AllNineNodesBind()
    {
        // 0.2.9: the 9 live nodes bind ("pump" is a loader alias for modifyPT,
        // pinned in MigrationTests — it never appears as a normalized Node).
        var card = "{\"id\":\"x_all\",\"oracleId\":\"x-all\",\"name\":\"All\",\"manaCost\":\"{3}\","
            + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
            + St("modifyPT", "creaturesYouControl", "indefinite", ",\"power\":2,\"toughness\":0") + ","
            + St("definePT", "eachCreature", "indefinite", ",\"power\":0,\"toughness\":7") + ","
            + St("setPT", "eachCreature", "indefinite", ",\"power\":3,\"toughness\":5") + ","
            + St("grantKeyword", "creaturesYouControl", "indefinite", ",\"keyword\":\"flying\"") + ","
            + St("removeKeyword", "eachCreature", "indefinite", ",\"keyword\":\"trample\"") + ","
            + St("removeAllAbilities", "eachCreature", "indefinite") + ","
            + St("changeTypes", "eachCreature", "indefinite", ",\"addSubtypes\":[\"Forest\"],\"removeTypes\":[\"Creature\"]") + ","
            + St("changeColors", "eachCreature", "indefinite", ",\"colors\":[\"R\",\"G\"]") + ","
            + St("setController", "eachCreature", "indefinite", ",\"player\":\"opponent\"") + "]}";
        var d = DslLoader.LoadFromJson(Doc(card)).Get("x_all");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(9, d.Statics!.Count);
        var byNode = d.Statics.ToDictionary(s => s.Node);
        Assert.Equal(2, byNode["modifyPT"].Power);
        Assert.Equal(0, byNode["modifyPT"].Toughness);
        Assert.Equal("flying", byNode["grantKeyword"].Keyword);
        Assert.Equal("trample", byNode["removeKeyword"].Keyword);
        Assert.Equal("opponent", byNode["setController"].Player);
        Assert.Equal(2, byNode["changeColors"].Colors!.Count);
        Assert.True(byNode["changeTypes"].RemoveTypes!.Contains("Creature"));
        Assert.True(byNode["changeTypes"].AddSubtypes!.Contains("Forest"));
    }

    [MtgTest]
    public static void Test_Layer_StrictPairing()
    {
        var cases = new (string node, string extra, string needle)[]
        {
            ("modifyPT", "", "modifyPT"), // missing deltas
            ("definePT", ",\"power\":1", "definePT"), // missing toughness
            ("setPT", ",\"toughness\":1", "setPT"), // missing power
            ("grantKeyword", "", "grantKeyword"), // missing keyword
            ("grantKeyword", ",\"keyword\":\"flyingg\",\"power\":1", "grantKeyword"), // unknown keyword + stray param
            ("removeKeyword", ",\"keyword\":\"trample\",\"colors\":[\"R\"]", "removeKeyword"), // stray param
            ("removeAllAbilities", ",\"power\":1,\"toughness\":1", "removeAllAbilities"), // takes no params
            ("changeTypes", "", "changeTypes"), // no type lists
            ("changeColors", "", "changeColors"), // missing colors
            ("setController", "", "setController"), // missing player
            ("setController", ",\"player\":\"us\"", "setController"), // bad player
        };
        foreach (var (node, extra, needle) in cases)
        {
            var json = "{\"id\":\"x_" + node + "\",\"oracleId\":\"x-" + node + "\",\"name\":\"X\","
                + "\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
                + St(node, "eachCreature", "indefinite", extra) + "]}";
            var d = DslLoader.LoadFromJson(Doc(json)).Get("x_" + node);
            Assert.False(d.Supported, node + " with bad pairing must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", needle);
        }
        // Asymmetric modifyPT is the point of the node (Rancor +2/+0).
        var asym = "{\"id\":\"x_as\",\"oracleId\":\"x-as\",\"name\":\"X\",\"manaCost\":\"{1}\","
            + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
            + St("modifyPT", "eachCreature", "indefinite", ",\"power\":2,\"toughness\":0") + "]}";
        Assert.True(DslLoader.LoadFromJson(Doc(asym)).Get("x_as").Supported, "asymmetric modifyPT must bind");
    }

    [MtgTest]
    public static void Test_Layer_Targets()
    {
        foreach (var t in new[] { "otherCreaturesYouControl", "creaturesYouControl", "eachCreature" })
        {
            var json = "{\"id\":\"x_t\",\"oracleId\":\"x-t\",\"name\":\"X\",\"manaCost\":\"{1}\","
                + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
                + St("modifyPT", t, "indefinite", ",\"power\":1,\"toughness\":1") + "]}";
            var d = DslLoader.LoadFromJson(Doc(json)).Get("x_t");
            Assert.True(d.Supported, t + " must bind (" + d.UnsupportedReason + ")");
        }
        foreach (var t in new[] { "you", "enchantedCreature" })
        {
            var json = "{\"id\":\"x_t\",\"oracleId\":\"x-t\",\"name\":\"X\",\"manaCost\":\"{1}\","
                + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
                + St("modifyPT", t, "indefinite", ",\"power\":1,\"toughness\":1") + "]}";
            var d = DslLoader.LoadFromJson(Doc(json)).Get("x_t");
            Assert.False(d.Supported, t + " must stay unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", t);
        }
    }

    [MtgTest]
    public static void Test_Layer_AsLongAsPairingForNewNodes()
    {
        var noWhile = "{\"id\":\"x_nw\",\"oracleId\":\"x-nw\",\"name\":\"X\",\"manaCost\":\"{1}\","
            + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
            + St("grantKeyword", "eachCreature", "asLongAs", ",\"keyword\":\"flying\"") + "]}";
        var d = DslLoader.LoadFromJson(Doc(noWhile)).Get("x_nw");
        Assert.False(d.Supported);
        Assert.Contains(d.UnsupportedReason ?? "", "while");
        var strayWhile = "{\"id\":\"x_sw\",\"oracleId\":\"x-sw\",\"name\":\"X\",\"manaCost\":\"{1}\","
            + "\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
            + St("setPT", "eachCreature", "indefinite",
                ",\"power\":1,\"toughness\":1,\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}") + "]}";
        var d2 = DslLoader.LoadFromJson(Doc(strayWhile)).Get("x_sw");
        Assert.False(d2.Supported);
        Assert.Contains(d2.UnsupportedReason ?? "", "while");
    }

    [MtgTest]
    public static void Test_Layer_DependencyOrderUnit()
    {
        // Chain: writer first regardless of timestamps.
        var chain = new List<EffectHooks.LayerOpKey>
        {
            new(0, 100, ReadsController: true, ReadsTypes: false, WritesController: false, WritesTypes: false),
            new(1, 50, ReadsController: false, ReadsTypes: false, WritesController: true, WritesTypes: false),
        };
        Assert.Equal("1,0", string.Join(",", EffectHooks.DependencyOrder(chain)));
        // Independent ops: pure timestamp.
        var indep = new List<EffectHooks.LayerOpKey>
        {
            new(0, 100, false, false, false, false),
            new(1, 50, false, false, false, false),
        };
        Assert.Equal("1,0", string.Join(",", EffectHooks.DependencyOrder(indep)));
        // Mutual dependency: 613.8b loop fallback is pure timestamp.
        var loop = new List<EffectHooks.LayerOpKey>
        {
            new(0, 100, ReadsController: true, ReadsTypes: true, WritesController: true, WritesTypes: true),
            new(1, 50, ReadsController: true, ReadsTypes: true, WritesController: true, WritesTypes: true),
        };
        Assert.Equal("1,0", string.Join(",", EffectHooks.DependencyOrder(loop)));
    }

    [MtgTest]
    public static void Test_Layer_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.3", root.GetProperty("engine").GetString());
        var statics = root.GetProperty("staticEffects").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        // 0.2.9 rename-with-compat: modifyPT is the only 7c dispatch name. The old
        // "pump" spelling is a loader parsing alias, not a capability — it must
        // appear in NEITHER manifest list (not next to modifyPT, not as
        // defined-but-unimplemented).
        Assert.True(statics.SetEquals(new[] { "setController", "changeTypes", "changeColors", "grantKeyword",
            "removeKeyword", "removeAllAbilities", "definePT", "setPT", "modifyPT" }),
            "static set must be exactly the 9 live nodes, got: " + string.Join(",", statics));
        Assert.False(statics.Contains("pump"), "manifest must not list the pump alias");
        Assert.Equal(0, root.GetProperty("staticEffectsDefinedNotImplemented").EnumerateArray().Count());
        var targets = root.GetProperty("staticTargets").EnumerateArray().Select(e => e.GetString()).ToList();
        foreach (var t in new[] { "otherCreaturesYouControl", "creaturesYouControl", "eachCreature" })
            Assert.True(targets.Contains(t), "static target must be implemented: " + t);
    }

    // --- engine walkthroughs ---

    private static GameEngine HumBoard(ulong seed, bool rancorFirst, out int grizzly)
    {
        var db = Overlay(Hum(), Ran());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("t_hum", 4), ("t_ran", 4), ("grizzly", 4)),
            OppForestDeck(), seed);
        if (rancorFirst)
        {
            TestHelpers.SetupCreature(eng, 0, "t_ran");
            grizzly = TestHelpers.SetupCreature(eng, 0, "grizzly");
            Assert.Equal(4, EffectHooks.FullPower(eng.State.Objects[grizzly], eng.State, db));
            Assert.Equal(2, EffectHooks.FullToughness(eng.State.Objects[grizzly], eng.State, db));
            Assert.True(EffectHooks.HasKeyword(eng.State.Objects[grizzly], "trample", eng.State, db));
            TestHelpers.SetupCreature(eng, 0, "t_hum");
        }
        else
        {
            TestHelpers.SetupCreature(eng, 0, "t_hum");
            grizzly = TestHelpers.SetupCreature(eng, 0, "grizzly");
            Assert.Equal(1, EffectHooks.FullPower(eng.State.Objects[grizzly], eng.State, db));
            TestHelpers.SetupCreature(eng, 0, "t_ran");
        }
        return eng;
    }

    [MtgTest]
    public static void Test_Layer_HumilityAfterRancor()
    {
        // CR 613.2: layer order beats timestamp — the 7c modify always applies
        // after the 7b set, so both orders are 3/1; only the L6 grant differs.
        // (The v0.2 diff draft said 1/1 here; that contradicts 613.2 and is
        // corrected: Giant Growth on a Humility'd creature is 4/4, likewise.)
        var eng = HumBoard(901, true, out int grizzly);
        var go = eng.State.Objects[grizzly];
        Assert.Equal(3, EffectHooks.FullPower(go, eng.State, eng.Cards));
        Assert.Equal(1, EffectHooks.FullToughness(go, eng.State, eng.Cards));
        Assert.False(EffectHooks.HasKeyword(go, "trample", eng.State, eng.Cards),
            "later Humility strips the earlier Rancor grant");
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Layer_RancorAfterHumility()
    {
        var eng = HumBoard(902, false, out int grizzly);
        var go = eng.State.Objects[grizzly];
        Assert.Equal(3, EffectHooks.FullPower(go, eng.State, eng.Cards));
        Assert.Equal(1, EffectHooks.FullToughness(go, eng.State, eng.Cards));
        Assert.True(EffectHooks.HasKeyword(go, "trample", eng.State, eng.Cards),
            "later Rancor grant survives the earlier Humility strip");
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Layer_ImpSilenced()
    {
        var db = Overlay(Hum());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 16), ("swamp", 12), ("t_hum", 4), ("mire_imp", 4)),
            OppMurderDeck(), 903);
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        int imp = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        OppMurders(eng, imp);
        Assert.False(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "mire_imp"),
            "Humility must silence the Imp's dies trigger");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_RuneMareSilenced()
    {
        var db = Overlay(Hum());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 20), ("plains", 8), ("t_hum", 4), ("rune_mare", 4)),
            OppForestDeck(), 904);
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        int mare = TestHelpers.SetupCreature(eng, 0, "rune_mare");
        Assert.True(eng.State.Battlefield.Contains(mare));
        Assert.False(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "rune_mare"),
            "Humility must silence the Mare's ETB trigger");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_DorkSilenced()
    {
        var db = Overlay(Hum(), Dork());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 24), ("plains", 8), ("t_hum", 4), ("t_dork", 4)),
            OppForestDeck(), 905);
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        int dork = TestHelpers.SetupCreature(eng, 0, "t_dork");
        Assert.Null(EffectHooks.EffectiveProduces(eng.State.Objects[dork], eng.State, db),
            "Humility must strip the dork's mana ability");
        TestHelpers.GoToMainFor(eng, 0);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr, "expected priority");
        Assert.False(pr!.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == dork),
            "silenced dork offers no mana ability");
    }

    [MtgTest]
    public static void Test_Layer_WardGone()
    {
        var db = Overlay(Hum());
        var eng = Fresh2P(db, TestHelpers.Deck(("swamp", 28), ("t_hum", 4), ("murder", 2)),
            TestHelpers.Deck(("island", 28), ("ward_mage", 4)), 906);
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        int mage = TestHelpers.SetupCreature(eng, 1, "ward_mage");
        Assert.Null(EffectHooks.EffectiveWard(eng.State.Objects[mage], eng.State, db),
            "Humility must strip ward");
        // Exact-mana proof: three untapped swamps pay {1}{B}{B} but not {1}{B}{B}+{2}.
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int tapped = 0;
        foreach (var id in eng.State.Battlefield.ToArray())
        {
            if (tapped >= 3) break;
            if (!eng.State.Objects.TryGetValue(id, out var o)) continue;
            if (o.ControllerIndex != 0 || o.Tapped || o.DefinitionId != "swamp") continue;
            TestHelpers.TapForMana(eng, 0, id);
            tapped++;
        }
        Assert.Equal(3, tapped);
        Assert.Equal(3, eng.State.Players[0].Mana.Total);
        int m = TestHelpers.HandCardOf(eng, 0, "murder");
        TestHelpers.Cast(eng, 0, m, mage);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(mage), "wardless mage dies to Murder");
    }

    [MtgTest]
    public static void Test_Layer_DependencyBeatsTimestamp()
    {
        foreach (bool depFirst in new[] { true, false })
        {
            var db = Overlay(Dep1(), Dep2());
            var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("t_dep1", 4), ("t_dep2", 4), ("grizzly", 4)),
                OppForestDeck(), depFirst ? (ulong)907 : 908);
            int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
            if (depFirst)
            {
                TestHelpers.SetupCreature(eng, 0, "t_dep1");
                TestHelpers.SetupCreature(eng, 0, "t_dep2");
            }
            else
            {
                TestHelpers.SetupCreature(eng, 0, "t_dep2");
                TestHelpers.SetupCreature(eng, 0, "t_dep1");
            }
            var go = eng.State.Objects[bear];
            Assert.False(EffectHooks.IsCreatureDerived(go, eng.State, db), "bear must lose Creature");
            Assert.False(EffectHooks.HasKeyword(go, "flying", eng.State, db),
                "613.8: the de-creaturing applies first, so the each-creature grant never sees the bear (either timestamp order)");
            AssertReplayEqual(eng);
        }
    }

    [MtgTest]
    public static void Test_Layer_TiebreakKeepsOwnGrant()
    {
        var db = Overlay(Tie(), Base(), Hum());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("t_tie", 4), ("t_base", 4), ("t_hum", 4)),
            OppForestDeck(), 909);
        TestHelpers.SetupCreature(eng, 0, "t_tie");
        int bear = TestHelpers.SetupCreature(eng, 0, "t_base");
        var go = eng.State.Objects[bear];
        Assert.True(EffectHooks.HasKeyword(go, "flying", eng.State, db),
            "same-application grant survives its own removeAll");
        Assert.False(EffectHooks.HasKeyword(go, "trample", eng.State, db),
            "printed abilities are still stripped");
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        go = eng.State.Objects[bear];
        Assert.False(EffectHooks.HasKeyword(go, "flying", eng.State, db),
            "a later-timestamp stripper clears the earlier grant");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_TiebreakWorkedExample()
    {
        // Tiebreak proof for the acceptance set (Moonbound Seraph, shipped as
        // a zip example): ONE card, ONE application — removeAll listed first,
        // grant second. Humility Hound / Rancor Pup only prove cross-card
        // timestamp order; this proves the same-(source, timestamp)
        // grant-before-removal tiebreak: the grant survives its own card's
        // removal at the same Seq, on both another creature and the source
        // itself, and a later-timestamp stripper still clears it.
        var db = Overlay(Moon(), Base(), Hum());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("moonbound_seraph", 4), ("t_base", 4), ("t_hum", 4)),
            OppForestDeck(), 916);
        int seraph = TestHelpers.SetupCreature(eng, 0, "moonbound_seraph");
        var entries = eng.State.ContinuousEffects.Where(e => e.SourceObjectId == seraph).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(entries[0].Timestamp, entries[1].Timestamp);
        int bear = TestHelpers.SetupCreature(eng, 0, "t_base");
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "flying", eng.State, db),
            "own-application grant survives own-application removal at the same Seq");
        Assert.False(EffectHooks.HasKeyword(eng.State.Objects[bear], "trample", eng.State, db),
            "printed abilities are still stripped");
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[seraph], "flying", eng.State, db),
            "self-grant survives self-strip on the source object itself");
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        Assert.False(EffectHooks.HasKeyword(eng.State.Objects[bear], "flying", eng.State, db),
            "a later-timestamp stripper clears the earlier grant (live grant, not immunity)");
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Layer_SetAndModify()
    {
        var db = Overlay(Set(), Ran());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("t_set", 4), ("t_ran", 4), ("grizzly", 4)),
            OppForestDeck(), 910);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.SetupCreature(eng, 0, "t_set");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        Assert.Equal(5, EffectHooks.FullToughness(eng.State.Objects[bear], eng.State, db));
        // Rancor 7c applies on top of the 7b set (613.2): 3+2/5+0 with trample.
        TestHelpers.SetupCreature(eng, 0, "t_ran");
        Assert.Equal(5, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        Assert.Equal(5, EffectHooks.FullToughness(eng.State.Objects[bear], eng.State, db));
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "trample", eng.State, db));
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_DefineAndCounters()
    {
        var db = Overlay(Dfine());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 32), ("t_dfine", 4), ("grizzly", 4)),
            OppForestDeck(), 911);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.SetupCreature(eng, 0, "t_dfine");
        Assert.Equal(0, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        Assert.Equal(7, EffectHooks.FullToughness(eng.State.Objects[bear], eng.State, db));
        // 7d counters apply on top of 7a.
        eng.TestSetCounters(bear, 2);
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        Assert.Equal(9, EffectHooks.FullToughness(eng.State.Objects[bear], eng.State, db));
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_SetController()
    {
        var db = Overlay(Ctl());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 32), ("t_ctl", 4)),
            TestHelpers.Deck(("forest", 32), ("grizzly", 4)), 912);
        int foe = TestHelpers.SetupCreature(eng, 1, "grizzly");
        Assert.Equal(1, eng.State.Objects[foe].ControllerIndex);
        TestHelpers.SetupCreature(eng, 0, "t_ctl");
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[foe], eng.State, eng.Cards),
            "Control Pup steals the opponent's bear");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_ChangeTypesColors()
    {
        var db = Overlay(Dep1(), Col());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 28), ("t_dep1", 4), ("t_col", 4), ("grizzly", 4)),
            OppForestDeck(), 913);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.SetupCreature(eng, 0, "t_col");
        var colors = EffectHooks.EffectiveColors(eng.State.Objects[bear], eng.State, db);
        Assert.Equal(1, colors.Count);
        Assert.Equal("R", colors[0]);
        TestHelpers.SetupCreature(eng, 0, "t_dep1");
        var (types, subs) = EffectHooks.DerivedTypes(eng.State.Objects[bear], eng.State, db);
        Assert.False(types.Contains("Creature"));
        Assert.True(subs.Contains("Bear"), "subtypes survive a type removal");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_AsLongAsGate()
    {
        var db = Overlay(Gate());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 20), ("plains", 12), ("t_gate", 4), ("grizzly", 4)),
            OppMurderDeck(), 914);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int wings = TestHelpers.SetupCreature(eng, 0, "t_gate");
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "flying", eng.State, db));
        OppMurders(eng, bear);
        Assert.False(EffectHooks.HasKeyword(eng.State.Objects[wings], "flying", eng.State, eng.Cards),
            "gate close removes the granted keyword");
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Layer_UntilEndOfTurnThroughLayers()
    {
        var db = Overlay(Eotm());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 32), ("t_eotm", 4), ("grizzly", 4)),
            OppForestDeck(), 915);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int src = TestHelpers.SetupCreature(eng, 0, "t_eotm");
        var created = eng.Log.OfType<ContinuousCreatedEvent>().FirstOrDefault(e => e.Effect.SourceObjectId == src);
        Assert.NotNull(created, "entry must be created");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<ContinuousExpiredEvent>().Any(e => e.EffectId == created!.Effect.Id));
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db));
        AssertReplayEqual(eng);
    }

    // --- describe + check-card ---

    [MtgTest]
    public static void Test_Layer_DescribeGoldens()
    {
        var report = Describe.RunJson(Doc(Hum(), Ran(), Dep1(), Col(), Ctl(), Dfine()));
        using var doc = JsonDocument.Parse(report);
        Assert.Equal("ok", doc.RootElement.GetProperty("outcome").GetString());
        var texts = doc.RootElement.GetProperty("cards").EnumerateArray()
            .ToDictionary(c => c.GetProperty("card").GetString()!, c => c.GetProperty("text").GetString()!);
        Assert.Contains(texts["t_hum"], "All creatures lose all abilities.");
        Assert.Contains(texts["t_hum"], "All creatures become 1/1.");
        Assert.Contains(texts["t_ran"], "Creatures you control get +2/+0.");
        Assert.Contains(texts["t_ran"], "Creatures you control have trample.");
        Assert.Contains(texts["t_dep1"], "All creatures lose Creature.");
        Assert.Contains(texts["t_col"], "All creatures become R.");
        Assert.Contains(texts["t_ctl"], "All creatures are controlled by you.");
        Assert.Contains(texts["t_dfine"], "All creatures have base power and toughness 0/7.");
    }

    [MtgTest]
    public static void Test_Layer_CheckCardPass()
    {
        var report = CheckCard.RunJson(Doc(Hound(), Pup(), Moon()));
        var h = OutcomeOf(report, "t_hound");
        Assert.True(h.StartsWith("pass"), h);
        var p = OutcomeOf(report, "t_pup");
        Assert.True(p.StartsWith("pass"), p);
        var m = OutcomeOf(report, "moonbound_seraph");
        Assert.True(m.StartsWith("pass"), m);
    }
}
