using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>0.3.33 (ruling 5d9d7e3, walkthrough docs/walkthroughs/2026-12-05-multi-type.md §6): cards with more than one card type.
/// A card is the set of its printed types (CR 300.2), no main type. Every scenario calls ValidateState and asserts replay-from-log
/// equality (ActivatedAbilityTests.Check). Ablations: CardDefinition.TestMultiTypeAblation, GameEngine.TestManaSickAblation,
/// GameEngine.AttachAblation.CreatureEquipmentEquips. No card data can put a layer-4 type change on a land or an artifact yet
/// (a v0.6 `affected` selector other than a creature team has no engine shape, O-20), so those cases use TestCreateEffect.</summary>
public static class MultiTypeTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Card(string id, string types, string extra = "", string cost = "{2}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\"" + (cost.Length > 0 ? ",\"manaCost\":\"" + cost + "\"" : "")
           + ",\"types\":[" + types + "]" + extra + "}";
    private const string PT22 = ",\"power\":2,\"toughness\":2";
    private const string EquipKw = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}";
    private const string TapW = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"target\":" + You + "}]}";
    private const string EquipTarget = "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]}";

    internal static readonly string[] Cards =
    {
        Card("mt_golem", "\"Artifact\",\"Creature\"", ",\"subtypes\":[\"Golem\"]" + PT22),                                 // Artifact Creature
        Card("mt_nymph", "\"Enchantment\",\"Creature\"", ",\"subtypes\":[\"Nymph\"]" + PT22),                               // Enchantment Creature
        Card("mt_den", "\"Artifact\",\"Land\"", ",\"abilities\":[" + TapW + "]", ""),                                       // Ancient Den shape
        Card("mt_idol", "\"Artifact\",\"Enchantment\"", "", "{1}"),                                                         // Artifact Enchantment
        Card("mt_arbor", "\"Land\",\"Creature\"", ",\"subtypes\":[\"Forest\",\"Dryad\"],\"colors\":[\"G\"],\"power\":1,\"toughness\":1", ""), // Dryad Arbor shape
        Card("mt_hastearbor", "\"Land\",\"Creature\"", ",\"subtypes\":[\"Forest\",\"Dryad\"],\"colors\":[\"G\"],\"power\":1,\"toughness\":1,\"keywords\":[\"haste\"]", ""),
        Card("mt_bladebeast", "\"Artifact\",\"Creature\"", ",\"subtypes\":[\"Equipment\",\"Golem\"]" + PT22 + ",\"abilities\":[" + EquipKw + "]"), // Equipment that is a creature
        Card("mt_squire", "\"Creature\"", ",\"subtypes\":[\"Human\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\","
            + "\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attach\",\"attachment\":" + EquipTarget + ",\"to\":{\"self\":true}}]}]", "{1}"), // O-30: triggered attach
        Card("mt_deartifier", "\"Enchantment\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":{\"controller\":\"you\",\"mode\":\"each\","
            + "\"of\":\"permanent\",\"types\":[\"Creature\"]},\"removeTypes\":[\"Artifact\"],\"duration\":\"whileSourceRemains\"}]", "{1}"), // creatures you control lose Artifact
    };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.24\",\"cards\":[" + string.Join(",", cards) + "]}";
    internal static IEnumerable<CardDefinition> Load() => DslLoader.LoadFromJson(Doc(Cards)).All;
    /// <summary>The fuzz pool's cards: one of each new combination (not the test-only squire and deartifier).</summary>
    internal static readonly string[] FuzzIds = { "mt_golem", "mt_nymph", "mt_den", "mt_idol", "mt_arbor", "mt_bladebeast" };
    internal static IEnumerable<CardDefinition> FuzzLoad() => Load().Where(d => FuzzIds.Contains(d.Id));

    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = AeEquipmentTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Load()) { Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _db = new CardDatabase(merged.Values);
    }

    private static GameEngine Game(ulong seed, (string, int)[] mine, (string, int)[]? opp = null, int turn = 5)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>>
            {
                TestHelpers.Deck(mine),
                TestHelpers.Deck(opp ?? new[] { ("forest", 24), ("grizzly", 16) }),
            },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, turn);
        return eng;
    }

    private static GameObject Obj(GameEngine eng, int id) => eng.State.Objects[id];
    /// <summary>Play the land card from hand; returns its battlefield id (a new object, 400.7).</summary>
    private static int Play(GameEngine eng, int handId)
    {
        var before = eng.State.Battlefield.ToHashSet();
        TestHelpers.PlayLand(eng, 0, handId);
        return eng.State.Battlefield.Single(id => !before.Contains(id));
    }
    private static List<string> Types(GameEngine eng, int id) => EffectHooks.DerivedTypes(Obj(eng, id), eng.State, eng.Cards).types;
    private static bool IsCreature(GameEngine eng, int id) => EffectHooks.IsCreatureDerived(Obj(eng, id), eng.State, eng.Cards);
    private static int? HostId(GameEngine eng, int id) => EffectHooks.HostOf(Obj(eng, id), eng.State)?.Id;
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  MT-ABLATION {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }

    // ------------------------------------------------------------------ 1. loading
    [MtgTest]
    public static void Test_MT_Loader_TypeSetsLoad_PredicatesReadTheSet()
    {
        var db = DslLoader.LoadFromJson(Doc(Cards));
        foreach (var d in db.All) Assert.True(d.Supported, d.Id + " loads: " + d.UnsupportedReason);
        Assert.Equal("Artifact,Creature", string.Join(",", db.Get("mt_golem").Types!), "printed order kept");
        Assert.True(db.Get("mt_golem").IsArtifact && db.Get("mt_golem").IsCreature && !db.Get("mt_golem").IsLand, "300.2: an Artifact Creature is both");
        Assert.True(db.Get("mt_nymph").IsEnchantment && db.Get("mt_nymph").IsCreature, "Enchantment Creature");
        Assert.True(db.Get("mt_den").IsArtifact && db.Get("mt_den").IsLand && !db.Get("mt_den").IsSpell, "Artifact Land");
        Assert.True(db.Get("mt_idol").IsArtifact && db.Get("mt_idol").IsEnchantment && !db.Get("mt_idol").IsCreature, "Artifact Enchantment");
        Assert.True(db.Get("mt_arbor").IsLand && db.Get("mt_arbor").IsCreature, "Land Creature");
        Assert.Equal(ManaColor.White, db.Get("mt_den").Produces, "the Den's {T}: Add {W} is its land mana ability");
        // The pre-0.6 loader path takes a type set too (no abilities: a v0.5 file).
        Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + Card("mt_old", "\"Artifact\",\"Creature\"", PT22) + "]}").Get("mt_old").Supported, "v0.5 Artifact Creature loads");

        void Rejected(string card, string id, string part, string cause)
        {
            var d = DslLoader.LoadFromJson(Doc(card)).Get(id);
            Assert.False(d.Supported, id + " must not load");
            Assert.True((d.UnsupportedReason ?? "").Contains(part), id + ": '" + d.UnsupportedReason + "' names " + part);
            Assert.Equal(cause, d.UnsupportedCause, id + " cause");
        }
        string draw = ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}";
        Rejected(Card("x_is", "\"Instant\",\"Sorcery\"", draw, "{1}"), "x_is", "Instant and Sorcery stand alone", RejectionCauses.Unimplemented);
        var dup = DslLoader.LoadFromJson(Doc(Card("x_dup", "\"Creature\",\"Creature\"", PT22))).Get("x_dup");
        Assert.True(dup.Supported && string.Join(",", dup.Types!) == "Creature", "a type written twice counts once (as before 0.3.33)");
        Rejected(Card("x_kin", "\"Kindred\",\"Instant\"", ",\"subtypes\":[\"Goblin\"]" + draw, "{1}"), "x_kin", "type 'Kindred' unknown", RejectionCauses.Vocabulary);
        try { DslLoader.LoadFromJson(Doc(Card("x_nopt", "\"Artifact\",\"Creature\""))); Assert.Fail("x_nopt: an Artifact Creature without P/T must not load"); }
        catch (System.IO.InvalidDataException ex) { Assert.True(ex.Message.Contains("power and toughness"), ex.Message); }
        // A spell body on an Artifact Creature stays a Constraint (the clone shape is exactly [Creature]).
        Rejected(Card("x_meta", "\"Artifact\",\"Creature\"", PT22 + draw),
            "x_meta", "constraint ", RejectionCauses.Constraint); // the first constraint met (creatureSpellBodyIsCloneShape) names it
    }

    [MtgTest]
    public static void Test_MT_Loader_TypesNeverEmptyAfterLoad()
    {
        // The three Kind fallbacks are gone (Effects.PrintedTypes, Costs.SpellView, PlayerApi card facts): every loaded definition,
        // tokens and Adventures included, carries its printed types.
        int n = 0;
        var pools = new List<IEnumerable<CardDefinition>> { TestHelpers.Cards().All, Db().All };
        if (FuzzTests.ExamplePool() is { } pool) pools.Add(pool.db.All);
        foreach (var pool2 in pools)
            foreach (var d in pool2)
            {
                n++;
                Assert.True(d.Types is { Count: > 0 }, d.Id + ": types never empty after load");
            }
        Assert.True(n > 100, "checked " + n);
    }

    [MtgTest]
    public static void Test_MT_Manifest_CardTypeSets()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var ts = doc.RootElement.GetProperty("v06").GetProperty("cardTypeSets");
        Assert.Equal("Artifact,Creature,Enchantment,Land", string.Join(",", ts.GetProperty("combinable").EnumerateArray().Select(e => e.GetString())), "combinable");
        Assert.Equal("Instant,Sorcery", string.Join(",", ts.GetProperty("alone").EnumerateArray().Select(e => e.GetString())), "alone");
        Assert.Equal("0.3.33", ts.GetProperty("since").GetString(), "since (engine version; DSL unchanged)");
        // I12: the manifest's sets are the loader's table, and every name in them is a manifest cardType.
        var names = doc.RootElement.GetProperty("cardTypes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(DslVocabulary.CombinableCardTypes.Concat(DslVocabulary.AloneCardTypes).All(names.Contains), "sets name only cardTypes");
        Assert.Equal(names.Count, DslVocabulary.CombinableCardTypes.Length + DslVocabulary.AloneCardTypes.Length, "every cardType is in one set");
    }

    // ------------------------------------------------------------------ 2. 301.5c: an Equipment that is also a creature can't equip
    private static (GameEngine eng, int beast, int bear) Equip301_5c(GameEngine.AttachAblation abl)
    {
        var eng = Game(9811, new[] { ("forest", 22), ("mt_bladebeast", 8), ("grizzly", 8) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int beast = TestHelpers.SetupCreature(eng, 0, "mt_bladebeast");
        NextMain(eng, 0);
        Mana(eng, 0);
        eng.TestAttachAblation = abl;
        try
        {
            Must(Act(eng, 0, beast, target: bear), "702.6a: equip can be activated (301.5c decides at resolution)");
            TestHelpers.ResolveAll(eng);
        }
        finally { eng.TestAttachAblation = GameEngine.AttachAblation.None; }
        return (eng, beast, bear);
    }

    [MtgTest]
    public static void Test_MT_301_5c_CreatureEquipment_EquipDoesNothing()
    {
        var (eng, beast, bear) = Equip301_5c(GameEngine.AttachAblation.None);
        Assert.Equal(0, eng.Log.OfType<AttachedEvent>().Count(), "301.5c, 701.3b: nothing attaches");
        Assert.Equal(null, HostId(eng, beast), "the beast is unattached");
        Assert.True(IsCreature(eng, beast) && eng.State.Battlefield.Contains(beast), "it stays a creature on the battlefield");
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_301_5c_Ablation_CreatureEquipmentAttaches()
        => Fails(() => Test_MT_301_5c_Ablation_Run(), "301.5c equip (CreatureEquipmentEquips)");
    private static void Test_MT_301_5c_Ablation_Run()
    {
        var (eng, beast, _) = Equip301_5c(GameEngine.AttachAblation.CreatureEquipmentEquips);
        Assert.Equal(0, eng.Log.OfType<AttachedEvent>().Count(), "301.5c, 701.3b: nothing attaches");
        Assert.Equal(null, HostId(eng, beast), "the beast is unattached");
    }

    // O-30: the same rule for a triggered attach ("attach target Equipment you control to it"): the target is legal when chosen
    // (603.3d) and on resolution (608.2b), and the attach does nothing (ResolveAttach defers to LegalEquipHost).
    private static (GameEngine eng, int beast, int squire) TriggeredAttach(GameEngine.AttachAblation abl)
    {
        var eng = Game(9812, new[] { ("forest", 22), ("mt_bladebeast", 8), ("mt_squire", 8) });
        int beast = TestHelpers.SetupCreature(eng, 0, "mt_bladebeast");
        eng.TestAttachAblation = abl;
        int squire;
        try { squire = TestHelpers.SetupCreature(eng, 0, "mt_squire"); }
        finally { eng.TestAttachAblation = GameEngine.AttachAblation.None; }
        return (eng, beast, squire);
    }

    [MtgTest]
    public static void Test_MT_O30_TriggeredAttach_CreatureEquipment_DoesNothing()
    {
        var (eng, beast, squire) = TriggeredAttach(GameEngine.AttachAblation.None);
        var placed = eng.Log.OfType<TriggerPlacedEvent>().Last();
        Assert.True(placed.Targets.Any(t => t.Id == beast), "603.3d: the creature Equipment was a legal target (an Equipment you control)");
        Assert.Equal(0, eng.Log.OfType<AttachedEvent>().Count(), "301.5c: the triggered attach does nothing");
        Assert.Equal(null, HostId(eng, beast), "unattached");
        Assert.True(eng.State.Battlefield.Contains(squire), "the squire is there");
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_O30_Ablation_TriggeredAttachAttaches()
        => Fails(() =>
        {
            var (eng, beast, _) = TriggeredAttach(GameEngine.AttachAblation.CreatureEquipmentEquips);
            Assert.Equal(0, eng.Log.OfType<AttachedEvent>().Count(), "301.5c: the triggered attach does nothing");
        }, "301.5c triggered attach (CreatureEquipmentEquips)");

    // ------------------------------------------------------------------ 3. 704.5n: an attached Equipment becomes a creature
    private static (GameEngine eng, int blade, int bear) EquipmentBecomesCreature(GameEngine.AttachAblation abl)
    {
        var eng = Game(9813, new[] { ("forest", 22), ("ae_blade", 8), ("grizzly", 8) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, blade, target: bear), "equip");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(bear, HostId(eng, blade), "equipped");
        eng.TestAttachAblation = abl;
        try
        {
            // "Target artifact becomes a 3/3 artifact creature" (205.1b: still an artifact), as a resolved effect (O-20: no card shape).
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, blade, "ae_blade", "changeTypes", 0, 0, "", "indefinite", null, false, seq,
                AddTypes: ImmutableArray.Create("Creature"), Origin: "resolution", AffectedIds: ImmutableArray.Create(blade)));
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, blade, "ae_blade", "setPT", 3, 3, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(blade)));
            NextMain(eng, 0); // state-based actions are checked on the way (704.3)
        }
        finally { eng.TestAttachAblation = GameEngine.AttachAblation.None; }
        return (eng, blade, bear);
    }

    [MtgTest]
    public static void Test_MT_704_5n_AttachedEquipmentBecomesCreature_Unattached()
    {
        var (eng, blade, bear) = EquipmentBecomesCreature(GameEngine.AttachAblation.None);
        Assert.Equal("Artifact,Creature", string.Join(",", Types(eng, blade)), "205.1b: an artifact creature (still an artifact)");
        var un = eng.Log.OfType<AttachedEvent>().Single(a => a.NewHost == null);
        Assert.True(un.Reason == "sba 704.5n" && un.OldHost == new Target(TargetType.Permanent, bear), "704.5n: unattached (301.5c: a creature can't equip)");
        Assert.True(eng.State.Battlefield.Contains(blade), "704.5n: it stays on the battlefield");
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_704_5n_Ablation_StaysAttached()
    {
        var (eng, blade, bear) = EquipmentBecomesCreature(GameEngine.AttachAblation.NoSba704_5n);
        Assert.Equal(bear, HostId(eng, blade), "ablation: still attached");
        Console.WriteLine("  MT-ABLATION 704.5n (NoSba704_5n): the creature Equipment stays attached");
    }

    // ------------------------------------------------------------------ 4. 300.2a / 305.9: an Artifact Land is played, never cast
    private static void ArtifactLandRun()
    {
        var eng = Game(9814, new[] { ("mt_den", 20), ("grizzly", 20) }, turn: 3);
        NextMain(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "mt_den");
        NextMain(eng, 0);
        var pr = Prio(eng, 0);
        int den = eng.State.Players[0].Hand.First(id => Obj(eng, id).DefinitionId == "mt_den");
        Assert.True(pr.Available.Any(a => a.Type == PriorityActionType.PlayLand && a.CardObjectId == den), "305.1: offered as a land play");
        Assert.False(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == den), "305.9: never offered as a spell");
        var cast = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, den));
        Assert.False(cast.Ok, "300.2a: a cast is rejected (I15), not thrown");
        int played = eng.State.Players[0].LandsPlayedThisTurn;
        den = Play(eng, den);
        Assert.Equal(played + 1, eng.State.Players[0].LandsPlayedThisTurn, "116.2a: it used the land drop");
        Assert.Equal("Artifact,Land", string.Join(",", Types(eng, den)), "it entered with both types");
        var pr2 = Prio(eng, 0);
        Assert.True(pr2.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == den), "not a creature: taps the turn it entered");
        Must(eng.SubmitDecision(new PriorityActionResponse(pr2.RequestId, 0, PriorityActionType.ActivateManaAbility, den, 0)), "tap for {W}");
        Assert.Equal(ManaColor.White, eng.Log.OfType<ManaAddedEvent>().Last().Color, "{W}");
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_305_9_ArtifactLand_PlayedNotCast() => ArtifactLandRun();

    [MtgTest]
    public static void Test_MT_305_9_Ablation_FirstTypeOnly_OffersACast()
    {
        CardDefinition.TestMultiTypeAblation = CardDefinition.MultiTypeAblation.PrintedFirstTypeOnly; // the Den prints Artifact first
        try { Fails(ArtifactLandRun, "305.9 (PrintedFirstTypeOnly)"); }
        finally { CardDefinition.TestMultiTypeAblation = CardDefinition.MultiTypeAblation.None; }
    }

    // ------------------------------------------------------------------ 5. cast as a creature, selectors by type
    [MtgTest]
    public static void Test_MT_CastAsCreature_EntersWithAllTypes_SelectorsMatchEach()
    {
        var eng = Game(9815, new[] { ("forest", 22), ("mt_golem", 6), ("mt_nymph", 6), ("mt_idol", 6) });
        foreach (var id in new[] { "mt_golem", "mt_nymph", "mt_idol" })
        {
            var view = Costs.SpellView(eng.Cards.Get(id), 0);
            Assert.Equal(string.Join(",", eng.Cards.Get(id).Types!), string.Join(",", view.Types), id + ": 601.2a: the spell has all the card's types");
        }
        int golem = TestHelpers.SetupCreature(eng, 0, "mt_golem");
        int nymph = TestHelpers.SetupCreature(eng, 0, "mt_nymph");
        int idol = TestHelpers.SetupCreature(eng, 0, "mt_idol");
        Assert.Equal("Artifact,Creature", string.Join(",", Types(eng, golem)), "608.3: entered with both types");
        Assert.Equal("Enchantment,Creature", string.Join(",", Types(eng, nymph)), "608.3: entered with both types");
        Assert.True(IsCreature(eng, golem) && IsCreature(eng, nymph) && !IsCreature(eng, idol), "creature = has Creature (300.2)");
        Assert.True(eng.Log.OfType<SpellCastEvent>().Count(c => c.DefinitionId is "mt_golem" or "mt_nymph") == 2, "cast as creature spells");
        SelectorRows(eng, golem, nymph, idol);
        // Sorcery timing (307.1 via 302.1): not offered on the opponent's turn.
        TestHelpers.DrawUntilHas(eng, 0, "mt_golem");
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        var pr = Prio(eng, 0);
        int inHand = eng.State.Players[0].Hand.First(id => Obj(eng, id).DefinitionId == "mt_golem");
        Assert.False(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == inHand), "an artifact creature spell is cast at sorcery speed");
        Check(eng);
    }

    private static void SelectorRows(GameEngine eng, int golem, int nymph, int idol)
    {
        bool M(string json, int id)
        {
            var o = Obj(eng, id);
            var (t, s) = EffectHooks.DerivedTypes(o, eng.State, eng.Cards);
            var view = new CharView(EffectHooks.DerivedController(o, eng.State, eng.Cards), t, s);
            return Selectors.Matches(Selectors.Parse(System.Text.Json.JsonDocument.Parse(json).RootElement), new Candidate(CandidateKind.Permanent, id, view), new SelectorContext(0, 0));
        }
        const string Art = "{\"of\":\"permanent\",\"types\":[\"Artifact\"]}", Ench = "{\"of\":\"permanent\",\"types\":[\"Enchantment\"]}";
        const string Crea = "{\"of\":\"permanent\",\"types\":[\"Creature\"]}", NonCrea = "{\"of\":\"permanent\",\"notTypes\":[\"Creature\"]}";
        const string ArtOrCrea = "{\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"]}";
        Assert.True(M(Art, golem) && M(Art, idol) && !M(Art, nymph), "types [Artifact]: the Artifact Creature and the Artifact Enchantment");
        Assert.True(M(Ench, nymph) && M(Ench, idol) && !M(Ench, golem), "types [Enchantment]: the Enchantment Creature and the Artifact Enchantment");
        Assert.True(M(Crea, golem) && M(Crea, nymph) && !M(Crea, idol), "types [Creature]");
        Assert.True(!M(NonCrea, golem) && !M(NonCrea, nymph) && M(NonCrea, idol), "noncreature (notTypes [Creature]) excludes an Artifact Creature");
        Assert.True(M(ArtOrCrea, golem) && M(ArtOrCrea, nymph) && M(ArtOrCrea, idol), "anyTypes");
    }

    [MtgTest]
    public static void Test_MT_Selectors_Ablation_FirstTypeOnly()
    {
        var eng = Game(9815, new[] { ("forest", 22), ("mt_golem", 6), ("mt_nymph", 6), ("mt_idol", 6) });
        int golem = TestHelpers.SetupCreature(eng, 0, "mt_golem");
        int nymph = TestHelpers.SetupCreature(eng, 0, "mt_nymph");
        int idol = TestHelpers.SetupCreature(eng, 0, "mt_idol");
        CardDefinition.TestMultiTypeAblation = CardDefinition.MultiTypeAblation.SelectorFirstTypeOnly;
        try { Fails(() => SelectorRows(eng, golem, nymph, idol), "selectors (SelectorFirstTypeOnly)"); }
        finally { CardDefinition.TestMultiTypeAblation = CardDefinition.MultiTypeAblation.None; }
    }

    // ------------------------------------------------------------------ 6. 302.6 for a land that is a creature
    /// <summary>P0's deck is all Land Creatures (or forests for the animated case), so every land drop is one. At a fresh Main1 the
    /// ones played earlier are unsick and the one played now is sick: not offered, rejected on submit, never in a ManaPlan.</summary>
    private static void LandCreatureRun(string landId, bool expectSickBlocked)
    {
        var eng = Game(9816, new[] { (landId, 30), ("grizzly", 10) }, turn: 5);
        NextMain(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, landId);
        NextMain(eng, 0);
        var old = eng.State.Battlefield.Where(id => Obj(eng, id).DefinitionId == landId && Obj(eng, id).ControllerIndex == 0).ToList();
        Assert.True(old.Count > 0, "earlier land drops are on the battlefield");
        int fresh = Play(eng, eng.State.Players[0].Hand.First(id => Obj(eng, id).DefinitionId == landId));
        Assert.True(IsCreature(eng, fresh), "a Land Creature");
        var pr = Prio(eng, 0);
        bool offered = pr.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == fresh);
        Assert.True(old.All(o => pr.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == o)), "302.6: the ones under control since the turn began tap");
        var seat = eng.ViewFor(0).Battlefield.Single(p => p.ObjectId == fresh);
        if (expectSickBlocked)
        {
            Assert.False(offered, "302.6: the one that entered this turn is not offered");
            Assert.True(pr.Available.All(a => a.ManaPlan.All(st => st.ObjectId != fresh)), "302.6: never in a ManaPlan");
            Assert.True(seat.SummoningSick, "PlayerView: SummoningSick");
            var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateManaAbility, fresh, 0));
            Assert.False(r.Ok, "302.6: rejected on submit (I15)");
            NextMain(eng, 0);
            Assert.True(Prio(eng, 0).Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == fresh), "next turn it taps");
        }
        else
        {
            Assert.True(offered, "702.10: with haste it taps the turn it entered");
            Assert.False(seat.SummoningSick, "PlayerView: not sick (haste)");
            Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateManaAbility, fresh, 0)), "tap with haste");
        }
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_302_6_LandCreature_SickTheTurnItEnters() => LandCreatureRun("mt_arbor", true);

    [MtgTest]
    public static void Test_MT_302_6_LandCreature_WithHaste_Taps() => LandCreatureRun("mt_hastearbor", false);

    [MtgTest]
    public static void Test_MT_302_6_Ablation_NoCheck()
    {
        Fails(() =>
        {
            var eng0 = Game(9816, new[] { ("mt_arbor", 30), ("grizzly", 10) });
            eng0.TestManaSickAblation = GameEngine.ManaSickAblation.NoCheck;
            NextMain(eng0, 0);
            TestHelpers.DrawUntilHas(eng0, 0, "mt_arbor");
            NextMain(eng0, 0);
            int fresh = Play(eng0, eng0.State.Players[0].Hand.First(id => Obj(eng0, id).DefinitionId == "mt_arbor"));
            Assert.False(Prio(eng0, 0).Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == fresh), "302.6: not offered");
        }, "302.6 Land Creature (NoCheck)");
    }

    /// <summary>A land made a creature this turn by a layer-4 effect (an "animate" effect; O-20: no card shape, so TestCreateEffect).
    /// One land was under P0's control since the turn began (not sick, taps), one entered this turn (sick, can't).</summary>
    private static void AnimatedLandRun(GameEngine.ManaSickAblation abl)
    {
        var eng = Game(9817, new[] { ("forest", 30), ("grizzly", 10) });
        eng.TestManaSickAblation = abl;
        NextMain(eng, 0);
        int old = eng.State.Battlefield.First(id => Obj(eng, id).DefinitionId == "forest" && Obj(eng, id).ControllerIndex == 0);
        int fresh = Play(eng, eng.State.Players[0].Hand.First(id => Obj(eng, id).DefinitionId == "forest"));
        foreach (int land in new[] { old, fresh })
        {
            int l = land;
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, l, "forest", "changeTypes", 0, 0, "", "untilEndOfTurn", null, false, seq,
                AddTypes: ImmutableArray.Create("Creature"), Origin: "resolution", AffectedIds: ImmutableArray.Create(l), CreatedTurn: eng.State.TurnNumber));
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, l, "forest", "setPT", 2, 2, "", "untilEndOfTurn", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(l), CreatedTurn: eng.State.TurnNumber));
        }
        Assert.True(IsCreature(eng, old) && IsCreature(eng, fresh), "both lands are 2/2 creatures now");
        Assert.False(eng.Cards.Get("forest").IsCreature, "the printed card is not a creature (the derived view is)");
        // The pending request was offered before the lands became creatures, so it still lists both: this reaches ActivateMana's own check.
        var stale = Prio(eng, 0);
        Assert.True(stale.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == fresh), "setup: the request predates the effect");
        var r = eng.SubmitDecision(new PriorityActionResponse(stale.RequestId, 0, PriorityActionType.ActivateManaAbility, fresh, 0));
        Assert.False(r.Ok, "302.6: rejected on submit (I15)");
        Assert.True(r.Rejection!.Reason.Contains("302.6"), "the rejection names 302.6: " + r.Rejection.Reason);
        Must(eng.SubmitDecision(new PriorityActionResponse(stale.RequestId, 0, PriorityActionType.ActivateManaAbility, old, 0)), "302.6: controlled since the turn began: the old land taps");
        var pr = Prio(eng, 0); // a fresh request
        Assert.False(pr.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == fresh), "302.6: entered this turn: not offered");
        Assert.True(pr.Available.All(a => a.ManaPlan.All(st => st.ObjectId != fresh)), "302.6: never in a ManaPlan");
        Assert.True(eng.ViewFor(0).Battlefield.Single(p => p.ObjectId == fresh).SummoningSick, "PlayerView: SummoningSick");
        eng.TestManaSickAblation = GameEngine.ManaSickAblation.None;
        Check(eng);
    }

    [MtgTest]
    public static void Test_MT_302_6_AnimatedLand_SickOnlyIfItEnteredThisTurn() => AnimatedLandRun(GameEngine.ManaSickAblation.None);

    [MtgTest]
    public static void Test_MT_302_6_Ablation_PrintedPredicate_MissesAnimatedLand()
        => Fails(() => AnimatedLandRun(GameEngine.ManaSickAblation.PrintedCreature), "302.6 animated land (PrintedCreature)");

    // ------------------------------------------------------------------ 7. layer 4, both orders: 613.8a dependency
    /// <summary>On a printed Artifact Creature: A = "creatures you control lose the artifact type" (mt_deartifier) and B = "your
    /// other creatures aren't creatures" (ae_unmaker). B changes what A applies to, so A depends on B (613.8a(b)); A changes nothing
    /// B reads. B first whatever the timestamps: the golem stops being a creature, A no longer applies, it stays an artifact
    /// ([Artifact]; timestamp order alone, A then B, would leave it with no type). It has no P/T (208.3) and does not die (704.5f).</summary>
    private static GameEngine Layer4(bool deartifierFirst)
    {
        var eng = Game(deartifierFirst ? 9818UL : 9819UL, new[] { ("forest", 22), ("mt_golem", 6), ("mt_deartifier", 6), ("ae_unmaker", 6) });
        int golem = TestHelpers.SetupCreature(eng, 0, "mt_golem");
        foreach (var id in deartifierFirst ? new[] { "mt_deartifier", "ae_unmaker" } : new[] { "ae_unmaker", "mt_deartifier" })
            TestHelpers.SetupCreature(eng, 0, id);
        Assert.Equal("Artifact", string.Join(",", Types(eng, golem)), (deartifierFirst ? "A then B" : "B then A") + ": 613.8a: B first, [Artifact]");
        Assert.False(IsCreature(eng, golem), "no longer a creature");
        Assert.True(eng.State.Battlefield.Contains(golem), "208.3: a noncreature has no toughness; it does not die");
        Check(eng);
        return eng;
    }

    [MtgTest]
    public static void Test_MT_Layer4_Dependency_BothOrders()
    {
        Layer4(true);
        Layer4(false);
    }
}
