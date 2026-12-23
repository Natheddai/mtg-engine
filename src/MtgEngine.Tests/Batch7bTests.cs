using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Batch7bAmounts;

namespace MtgEngine.Tests;

/// <summary>Card batch 7b (ruling 2026-12-23-e7b): the chosen creature type in statics and cast triggers, named counters, static bonuses that
/// count counters, attachments and creatures sharing a type, a group losing keywords, "cast or copy". The nine deck cards are the shape
/// files data/shapes/b7b-*.json. Every scenario ends with ValidateState and replay equality; every row has an ablation.</summary>
public static class Batch7bTests
{
    internal const string V = DslVocabulary.Batch7bSince;
    private static readonly string[] ShapeFiles = { "attached-each", "chronicle-of-victory", "door-of-destinies", "dragons-hoard", "patchwork-banner",
        "shadowspear", "stoneforge-masterwork", "storm-kiln-artist", "thran-power-suit", "vanquishers-banner" };
    private static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b7b-" + f + ".json"));
    private static string Bear(string id, string subtypes, string keywords = "", int p = 2, int t = 2) => B1ProtectionTests.CreatureCard(id, p, t, "", "R", keywords, subtypes);
    private static readonly string AuraSuit = B1ProtectionTests.EquipmentCard("t7_aurasuit",
        "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\",\"power\":{\"kind\":\"attachedTo\",\"of\":{\"subtypes\":[\"Aura\"]},\"to\":\"affected\"},\"toughness\":0},"
        + B1ProtectionTests.EquipAbility("{0}"));
    private const string Cancel = "{\"id\":\"t7_cancel\",\"oracleId\":\"t7_cancel\",\"name\":\"t7_cancel\",\"manaCost\":\"{0}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}}";
    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        foreach (var f in ShapeFiles) Add(Shape(f));
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", AuraSuit, Cancel, Bear("t7_goblin", "\"Goblin\",\"Warrior\""), Bear("t7_shaman", "\"Goblin\",\"Shaman\""),
            Bear("t7_human", "\"Human\",\"Shaman\""), Bear("t7_dragon", "\"Dragon\""), Bear("t7_blank", ""), Bear("t7_hard", "\"Giant\"", "\"hexproof\",\"indestructible\"")) + "]}");
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, string? type, (int P, string[] Perms)[] boards, string[]? later = null, params string[] spells)
    {
        TestHelpers.EntryWant = type;
        try { return CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells); }
        finally { TestHelpers.EntryWant = null; }
    }
    private static void Fetch(GameEngine eng, int p, string? type, params string[] ids)
    { TestHelpers.EntryWant = type; try { CostModifierTests.FetchOnto(eng, p, ids); } finally { TestHelpers.EntryWant = null; } }
    private static int One(GameEngine eng, string id, int p = 0) => B1ProtectionTests.One(eng, id, p);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(eng.State.Objects[id], kw, eng.State, eng.Cards);
    private static int Count(GameEngine eng, int id, string name) => NamedCounters.CountOf(eng.State.Objects[id], name);
    private static int Hand(GameEngine eng) => eng.State.Players[0].Hand.Length;
    private static void Equip(GameEngine eng, int eq, int target) { ActivatedAbilityTests.NextMain(eng, 0); B1ProtectionTests.Equip(eng, eq, target); }
    private static void Done(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void Ablated(Action run, Ablation a, string what)
    {
        run();
        Batch7bAmounts.Test = a;
        try { B1ProtectionTests.Fails(run, what); } finally { Batch7bAmounts.Test = Ablation.None; }
    }

    /// <summary>607.2d, 611.3a, 613.4c, 613.1f: each banner boosts creatures you control of its own chosen type; a creature of both types gets
    /// both; the opponent's Goblin gets nothing; a type change counts at once; when the banner leaves, damage kills (704.5g).</summary>
    [MtgTest]
    public static void Test_B7b_ChosenType_TwoBannersOwnTypes()
    {
        Ablated(() =>
        {
            var eng = Setup(47101, "Goblin", new[] { (0, new[] { "patchwork_banner", "t7_goblin", "t7_shaman", "t7_human" }), (1, new[] { "t7_goblin" }) }, new[] { "chronicle_of_victory" });
            int gob = One(eng, "t7_goblin"), both = One(eng, "t7_shaman"), hum = One(eng, "t7_human");
            Assert.Equal((3, 3), PT(eng, gob), "a Goblin");
            Assert.Equal((2, 2), PT(eng, hum), "a Human Shaman: not a Goblin");
            Assert.Equal((2, 2), PT(eng, One(eng, "t7_goblin", 1)), "an opponent's Goblin");
            Fetch(eng, 0, "Shaman", "chronicle_of_victory");
            Assert.Equal((3, 3), PT(eng, gob), "the second source chose Shaman");
            Assert.Equal((5, 5), PT(eng, both), "a Goblin Shaman gets both");
            Assert.Equal((4, 4), PT(eng, hum), "a Shaman gets the second only");
            Assert.True(Has(eng, both, "first_strike") && Has(eng, hum, "trample") && !Has(eng, gob, "trample"), "the keywords follow the chosen type (613.1f)");
            int banner = One(eng, "patchwork_banner");
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, banner, "patchwork_banner", "changeTypes", 0, 0, "self", "untilEndOfTurn", null, false, seq,
                AddSubtypes: System.Collections.Immutable.ImmutableArray.Create("Goblin"), Origin: "resolution", AffectedIds: System.Collections.Immutable.ImmutableArray.Create(hum), CreatedTurn: eng.State.TurnNumber));
            Assert.Equal((5, 5), PT(eng, hum), "a creature that becomes a Goblin gains the bonus at once");
            eng.TestMarkDamage(gob, 2);
            Assert.True(eng.State.Battlefield.Contains(gob), "2 damage on a 3/3");
            eng.TestMoveObject(banner, Zone.Graveyard);
            Assert.False(eng.State.Battlefield.Contains(gob), "the banner left: 2 damage on a 2/2 (704.5g)");
            Done(eng);
        }, Ablation.ChosenUnbound, "ablation: the chosen type is not read");
    }

    /// <summary>A source with no choice matches nothing (a copy doesn't copy the choice, 707.2; read from its own object).</summary>
    [MtgTest]
    public static void Test_B7b_ChosenType_NoChoiceMatchesNothing()
    {
        var eng = Setup(47102, "Goblin", new[] { (0, new[] { "patchwork_banner", "t7_goblin" }) });
        var b = eng.State.Objects[One(eng, "patchwork_banner")];
        Assert.Equal("Goblin", b.ChosenType, "setup");
        var s = eng.State with { Objects = eng.State.Objects.SetItem(b.Id, b with { ChosenType = null }) };
        Assert.Equal((2, 2), EffectHooks.LayeredPT(s.Objects[One(eng, "t7_goblin")], s, eng.Cards), "no choice made: no bonus");
        Done(eng);
    }

    /// <summary>601.2i, 603.3b: "whenever you cast a creature spell of the chosen type" resolves before the spell, and still resolves if the
    /// spell leaves the stack first (ruling 2017-09-29); another type doesn't trigger it.</summary>
    [MtgTest]
    public static void Test_B7b_ChosenType_CastTrigger()
    {
        Ablated(() =>
        {
            var eng = Setup(47103, "Goblin", new[] { (0, new[] { "vanquishers_banner" }) }, null, "t7_goblin", "t7_human");
            B2TriggerTests.CastNow(eng, 0, "t7_goblin", resolve: false);
            Assert.Equal(2, eng.State.Stack.Length, "the trigger is above the Goblin spell");
            int h = Hand(eng);
            B2TriggerTests.ResolveOne(eng);
            Assert.True(Hand(eng) == h + 1 && eng.State.Stack.Length == 1, "the draw resolves first");
            TestHelpers.ResolveAll(eng);
            Assert.Equal((3, 3), PT(eng, One(eng, "t7_goblin")), "it enters with the bonus");
            ActivatedAbilityTests.NextMain(eng, 0);
            B2TriggerTests.CastNow(eng, 0, "t7_human", resolve: false);
            Assert.Equal(1, eng.State.Stack.Length, "a Human Shaman spell: no trigger");
            TestHelpers.ResolveAll(eng);
            Done(eng);
        }, Ablation.ChosenUnbound, "ablation: the chosen type is not read");
    }

    /// <summary>Ruling 2017-09-29: the cast trigger resolves even if the spell left the stack first.</summary>
    [MtgTest]
    public static void Test_B7b_ChosenType_CastTriggerOutlivesTheSpell()
    {
        Ablated(() =>
        {
            var eng = Setup(47112, "Goblin", new[] { (0, new[] { "vanquishers_banner" }) }, null, "t7_goblin", "t7_cancel");
            TestHelpers.DrawUntilHas(eng, 0, "t7_cancel");
            B2TriggerTests.CastNow(eng, 0, "t7_goblin", resolve: false);
            Assert.Equal(2, eng.State.Stack.Length, "the trigger is above the Goblin spell");
            int spell = eng.State.Stack.Single(x => x.Kind == StackItemKind.Spell).StackId;
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t7_cancel"), spell);
            int h2 = Hand(eng);
            B2TriggerTests.ResolveOne(eng);
            Assert.True(eng.State.Stack.Length == 1 && eng.State.Stack[0].Kind == StackItemKind.TriggeredAbility, "the Goblin spell is countered; the trigger is left");
            TestHelpers.ResolveAll(eng);
            Assert.Equal(h2 + 1, Hand(eng), "the spell left the stack: the trigger still draws");
            Done(eng);
        }, Ablation.ChosenUnbound, "ablation: the chosen type is not read");
    }

    /// <summary>122.1, 122.2, 602.2b: a Dragon entering puts a gold counter; removing one pays for the draw; without one the ability is
    /// neither offered nor accepted; a new object has no counters.</summary>
    [MtgTest]
    public static void Test_B7b_NamedCounters_DragonsHoard()
    {
        var eng = Setup(47104, null, new[] { (0, new[] { "dragons_hoard" }) }, new[] { "t7_dragon", "t7_goblin" });
        int hoard = One(eng, "dragons_hoard");
        ActivatedAbilityTests.NextMain(eng, 0);
        Assert.False(ActivatedAbilityTests.Avail(eng, 0, hoard, 0), "no gold counter: not offered");
        Assert.False(ActivatedAbilityTests.Act(eng, 0, hoard, 0).Ok, "no gold counter: rejected (118.3)");
        Assert.True(eng.State.Objects[hoard].Counters == null && !System.Text.Json.JsonSerializer.Serialize(eng.State.Objects[hoard]).Contains("\"Counters\"", StringComparison.Ordinal), "nothing stored when empty");
        Fetch(eng, 0, null, "t7_goblin");
        Assert.Equal(0, Count(eng, hoard, "gold"), "a Goblin: no counter");
        Fetch(eng, 0, null, "t7_dragon");
        Assert.Equal(1, Count(eng, hoard, "gold"), "a Dragon: one gold counter");
        Assert.True(eng.ViewFor(0).Battlefield.Single(p => p.ObjectId == hoard).Counters is { Length: 1 } vc && vc[0] == new NamedCounter("gold", 1), "the player sees it");
        ActivatedAbilityTests.NextMain(eng, 0);
        Assert.True(ActivatedAbilityTests.Avail(eng, 0, hoard, 0), "offered now");
        int h = Hand(eng);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, hoard, 0), "tap, remove a gold counter");
        Assert.True(Count(eng, hoard, "gold") == 0 && eng.State.Objects[hoard].Counters == null, "the cost removed it");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(h + 1, Hand(eng), "drew a card");
        Done(eng);
    }

    /// <summary>122.2, 400.7: a permanent that leaves and returns has no counters. Two names are kept apart.</summary>
    [MtgTest]
    public static void Test_B7b_NamedCounters_GoneAfterZoneChange()
    {
        var eng = Setup(47105, null, new[] { (0, new[] { "dragons_hoard" }) });
        int hoard = One(eng, "dragons_hoard");
        eng.TestSetCounters(hoard, 3, "gold"); eng.TestSetCounters(hoard, 2, "charge");
        Assert.True(Count(eng, hoard, "gold") == 3 && Count(eng, hoard, "charge") == 2 && Count(eng, hoard, "p1p1") == 0, "each name on its own");
        eng.TestMoveObject(hoard, Zone.Exile);
        int inExile = eng.State.Objects.Values.Single(x => x.Zone == Zone.Exile && x.DefinitionId == "dragons_hoard").Id;
        Assert.True(eng.State.Objects[inExile].Counters == null, "gone in exile (122.2)");
        eng.TestMoveObject(inExile, Zone.Battlefield);
        Assert.True(eng.State.Objects[One(eng, "dragons_hoard")].Counters == null, "gone after the blink");
        Done(eng);
    }

    /// <summary>611.3a, 613.4c: the bonus follows the charge counters; the cast trigger's counter is there before the creature enters
    /// (ruling 2008-04-01); with fewer counters, damage kills (704.5g).</summary>
    [MtgTest]
    public static void Test_B7b_CountersOn_DoorOfDestinies()
    {
        Ablated(() =>
        {
            var eng = Setup(47106, "Goblin", new[] { (0, new[] { "door_of_destinies", "t7_goblin", "t7_human" }) }, null, "t7_shaman");
            int door = One(eng, "door_of_destinies"), gob = One(eng, "t7_goblin");
            Assert.Equal((2, 2), PT(eng, gob), "no counters");
            B2TriggerTests.CastNow(eng, 0, "t7_shaman", resolve: false);
            B2TriggerTests.ResolveOne(eng);
            Assert.True(Count(eng, door, "charge") == 1 && eng.State.Stack.Length == 1, "the counter comes before the creature");
            TestHelpers.ResolveAll(eng);
            Assert.Equal((3, 3), PT(eng, One(eng, "t7_shaman")), "+1/+1 for one counter");
            eng.TestSetCounters(door, 3, "charge");
            Assert.Equal((5, 5), PT(eng, gob), "three counters");
            Assert.Equal((2, 2), PT(eng, One(eng, "t7_human")), "not the chosen type");
            eng.TestMarkDamage(gob, 3);
            eng.TestSetCounters(door, 1, "charge");
            Assert.False(eng.State.Battlefield.Contains(gob), "3 damage on a 3/3 (704.5g)");
            Done(eng);
        }, Ablation.CountersUnread, "ablation: counters not read");
    }

    /// <summary>301.5, 303.4, 613.4c: the bonus counts what is attached to the equipped creature by subtype and moves with it.</summary>
    [MtgTest]
    public static void Test_B7b_AttachedTo_ThranPowerSuit()
    {
        Ablated(() =>
        {
            var eng = Setup(47107, null, new[] { (0, new[] { "thran_power_suit", "t7_aurasuit", "t7_goblin", "t7_human" }) });
            int suit = One(eng, "thran_power_suit"), aura = One(eng, "t7_aurasuit"), gob = One(eng, "t7_goblin"), hum = One(eng, "t7_human");
            Equip(eng, suit, gob);
            Assert.Equal((3, 3), PT(eng, gob), "the Suit counts itself");
            Assert.True(EffectHooks.EffectiveWard(eng.State.Objects[gob], eng.State, eng.Cards) is { } w && w == ManaCost.Parse("{2}"), "ward {2}");
            Equip(eng, aura, gob);
            Assert.Equal((4, 4), PT(eng, gob), "a second Equipment: +2/+2; the Aura-only counter sees no Aura");
            Assert.Equal((2, 2), PT(eng, hum), "nothing attached");
            eng.TestMarkDamage(gob, 3);
            eng.TestMoveObject(aura, Zone.Graveyard);
            Assert.False(eng.State.Battlefield.Contains(gob), "3 damage on a 3/3 (704.5g)");
            Equip(eng, suit, hum);
            Assert.Equal((3, 3), PT(eng, hum), "the bonus moved with the Suit");
            Done(eng);
        }, Ablation.AnyAttachment, "ablation: every attachment counts");
    }

    /// <summary>"Each creature you control gets +2/+0 for each Equipment attached to it": each creature counts its own.</summary>
    [MtgTest]
    public static void Test_B7b_AttachedTo_EachCreatureCountsItsOwn()
    {
        var eng = Setup(47108, null, new[] { (0, new[] { "b7b_attached_each", "t7_aurasuit", "t7_goblin" }) });
        int gob = One(eng, "t7_goblin"), src = One(eng, "b7b_attached_each");
        Assert.Equal((2, 2), PT(eng, gob), "nothing attached");
        Equip(eng, One(eng, "t7_aurasuit"), gob);
        Assert.Equal((4, 2), PT(eng, gob), "+2/+0 for one Equipment");
        Assert.Equal((3, 3), PT(eng, src), "nothing attached to this one");
        Done(eng);
    }

    /// <summary>205.3m, 613.4c, ruling 2016-01-22: each other creature you control that shares at least one creature type counts once; an
    /// opponent's doesn't; a creature with no creature types gets nothing; the bonus falls as they leave (704.5g).</summary>
    [MtgTest]
    public static void Test_B7b_SharesType_StoneforgeMasterwork()
    {
        void Run()
        {
            var eng = Setup(47109, null, new[] { (0, new[] { "stoneforge_masterwork", "t7_shaman", "t7_shaman", "t7_goblin", "t7_human", "t7_dragon", "t7_blank" }), (1, new[] { "t7_goblin" }) });
            int mw = One(eng, "stoneforge_masterwork"), me = One(eng, "t7_shaman"), blank = One(eng, "t7_blank");
            Equip(eng, mw, me);
            Assert.Equal((5, 5), PT(eng, me), "Goblin Warrior, Human Shaman and another Goblin Shaman (once): +3/+3");
            eng.TestMarkDamage(me, 4);
            eng.TestMoveObject(One(eng, "t7_human"), Zone.Graveyard);
            Assert.False(eng.State.Battlefield.Contains(me), "4 damage on a 4/4 (704.5g)");
            Equip(eng, mw, blank);
            Assert.Equal((2, 2), PT(eng, blank), "no creature types: nothing is shared");
            Done(eng);
        }
        Ablated(Run, Ablation.OncePerType, "ablation: once per shared type");
        Ablated(Run, Ablation.CountsItself, "ablation: the equipped creature counts itself");
    }

    /// <summary>113.10b, 611.2c, 514.2, rulings 2020-01-24: the opponents' permanents on the battlefield as it resolves lose both keywords
    /// until end of turn; damage already marked on a creature that was indestructible destroys it; yours keep them; a creature entering
    /// afterwards and a keyword gained later stay.</summary>
    [MtgTest]
    public static void Test_B7b_RemoveKeywords_Shadowspear()
    {
        void Run()
        {
            var eng = Setup(47110, null, new[] { (0, new[] { "shadowspear", "t7_hard" }), (1, new[] { "t7_hard", "t7_hard" }) });
            var theirs = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "t7_hard" && eng.State.Objects[x].ControllerIndex == 1).ToList();
            ActivatedAbilityTests.NextMain(eng, 0);
            eng.TestMarkDamage(theirs[0], 2);
            Assert.True(eng.State.Battlefield.Contains(theirs[0]), "indestructible: 2 damage doesn't destroy it (702.12b)");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, "shadowspear"), 0), "{1}, unattached");
            TestHelpers.ResolveAll(eng);
            Assert.False(eng.State.Battlefield.Contains(theirs[0]), "it lost indestructible: destroyed (704.5g)");
            Assert.True(!Has(eng, theirs[1], "hexproof") && !Has(eng, theirs[1], "indestructible"), "the other lost both");
            Assert.True(Has(eng, One(eng, "t7_hard"), "hexproof"), "yours keep theirs");
            int gy = eng.State.Players[1].Graveyard.First(x => eng.State.Objects[x].DefinitionId == "t7_hard");
            eng.TestMoveObject(gy, Zone.Battlefield);
            int late = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "t7_hard" && eng.State.Objects[x].ControllerIndex == 1 && x != theirs[1]);
            Assert.True(Has(eng, late, "hexproof") && Has(eng, late, "indestructible"), "a creature entering afterwards keeps them");
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, theirs[1], "t7_hard", "grantKeyword", 0, 0, "self", "untilEndOfTurn", null, false, seq,
                Keyword: "hexproof", Origin: "resolution", AffectedIds: System.Collections.Immutable.ImmutableArray.Create(theirs[1]), CreatedTurn: eng.State.TurnNumber));
            Assert.True(Has(eng, theirs[1], "hexproof") && !Has(eng, theirs[1], "indestructible"), "a keyword gained later stays (613.7)");
            ActivatedAbilityTests.NextMain(eng, 0);
            Assert.True(Has(eng, theirs[1], "indestructible"), "back after end of turn (514.2)");
            Done(eng);
        }
        Ablated(Run, Ablation.KeywordKept, "ablation: the keywords are kept");
        EffectHooks.TestGroupReadLive = true;
        try { B1ProtectionTests.Fails(Run, "ablation: the group is read live (611.2c)"); } finally { EffectHooks.TestGroupReadLive = false; }
    }

    /// <summary>707.10, 603.2c, rulings 2021-04-16: "whenever you cast or copy": once for each cast, once for each copy put on the stack; a
    /// creature spell doesn't trigger it. The static part counts your artifacts (the Treasures too).</summary>
    [MtgTest]
    public static void Test_B7b_CastOrCopy_StormKilnArtist()
    {
        Ablated(() =>
        {
            var eng = Setup(47111, null, new[] { (0, new[] { "storm_kiln_artist", "t7_goblin" }) }, new[] { "b1_redkill", "b2_twin", "t7_dragon" }, "b1_redkill", "b2_twin", "t7_dragon");
            int art = One(eng, "storm_kiln_artist");
            int Treasures() => eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken && eng.State.Objects[x].ControllerIndex == 0);
            int s0 = Treasures(); // the setup's sorceries
            B2TriggerTests.CastNow(eng, 0, "t7_dragon");
            Assert.Equal(s0, Treasures(), "a creature spell");
            TestHelpers.DrawUntilHas(eng, 0, "b1_redkill"); TestHelpers.DrawUntilHas(eng, 0, "b2_twin");
            ActivatedAbilityTests.NextMain(eng, 0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            int t0 = Treasures();
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b1_redkill"), One(eng, "t7_goblin"));
            B2TriggerTests.ResolveOne(eng);
            Assert.Equal(t0 + 1, Treasures(), "one for the cast");
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_twin"), eng.State.Stack.Last().StackId);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, eng.Log.OfType<SpellCopiedEvent>().Count(), "setup: one copy");
            Assert.Equal(t0 + 3, Treasures(), "the second cast and the copy: one each");
            Assert.Equal((2 + Treasures(), 2), PT(eng, art), "+1/+0 for each artifact you control");
            Done(eng);
        }, Ablation.CopyIgnored, "ablation: a copy doesn't trigger it");
    }

    /// <summary>The loader and the manifest oracle agree on each shape and on its near misses; the refusals name the reason.</summary>
    [MtgTest]
    public static void Test_B7b_LoaderAndOracleAgree()
    {
        string Body(string f) { using var d = System.Text.Json.JsonDocument.Parse(Shape(f)); var c = d.RootElement.GetProperty("cards")[0]; return c.GetRawText().Replace($"\"id\": \"{c.GetProperty("id").GetString()}\"", "\"id\": \"t\""); }
        void Check(string card, bool ok, string what)
        {
            var d = CostModifierTests.Load(card, V);
            Assert.True(d.Supported == ok, $"{what}: supported={d.Supported} ({d.UnsupportedReason})");
            CostModifierTests.OracleAgrees(card, V, d);
        }
        foreach (var f in ShapeFiles) Check(Body(f), true, f);
        string hoard = Body("dragons-hoard").Replace("\r", ""), art = Body("storm-kiln-artist"), spear = Body("shadowspear"), door = Body("door-of-destinies");
        Check(hoard.Replace("\"gold\"", "\"stun\""), false, "a counter with rules of its own (122.1d)");
        Check(hoard.Replace("\"gold\"", "\"Gold!\""), false, "not a counter name");
        Check(hoard.Replace("\"gold\"", "\"poison\""), false, "a player's counter");
        Check(door.Replace("\"of\": \"source\"", "\"of\": \"target\""), false, "counters on something else");
        Check(art.Replace("\"castSpell\"", "\"attacks\""), false, "orCopied on another event");
        Check(spear.Replace("\"untilEndOfTurn\"", "\"indefinite\""), false, "a permanent loss of keywords");
        Check(spear.Replace("\"mode\": \"each\"", "\"mode\": \"target\""), false, "a targeted loss of keywords");
        Check(Body("dragons-hoard").Replace("\"Dragon\"", "{\"chosen\":\"creatureType\"}"), false, "the chosen type in a watcher of permanents");
    }

    /// <summary>A replacement ability's body, which the oracle doesn't judge (O-5): the banners' "as this enters, choose a creature type"
    /// (with its duration, skipped below). Also older than this slice and skipped: a granted ward without its cost (the loader refuses it).</summary>
    private static readonly string[] NotJudged = { ".replaces", ".instead" };
    /// <summary>The loader and the manifest oracle give the same verdict on every one-step mutation of the shape files (a field removed, or any
    /// string replaced by a word of these shapes), and on each file at every MINOR from 0.35; the loader never throws.</summary>
    [MtgTest]
    public static void Test_B7b_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "self", "source", "affected", "host", "each", "target", "permanent", "spell", "gold", "stun", "p1p1", "hone", "countersOn", "attachedTo",
            "sharesType", "count", "removeKeyword", "addCounters", "grantKeyword", "castSpell", "attacks", "modifyPT" };
        void Compare(string card, string v, string what)
        {
            cells++;
            var o = oracle.Check(card, v);
            CardDefinition d;
            try { d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(); }
            catch (Exception ex) { bad.Add($"{what} at {v}: the loader throws {ex.GetType().Name}: {ex.StackTrace!.Split('\n').FirstOrDefault(l => l.Contains("MtgEngine"))?.Trim()}"); return; }
            if (d.Supported != o.Supported) bad.Add($"{d.Id} {what} at {v}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
        }
        foreach (var f in ShapeFiles)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(Shape(f));
            string card = doc.RootElement.GetProperty("cards")[0].GetRawText();
            foreach (var v in new[] { "0.35", "0.36", V }) Compare(card, v, "whole");
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words, everywhere: true))
                if (!BatchE7aTests.OlderGaps.Concat(NotJudged).Any(g => what.Contains(g, StringComparison.Ordinal))
                    && !(card.Contains("\"replaces\"", StringComparison.Ordinal) && what.Contains("$.abilities[0].duration", StringComparison.Ordinal)) // that replacement's own duration
                    && what != "without $.abilities[1].cost") Compare(mutant, V, what);
        }
        Assert.True(cells > 1000 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(25)));
    }
}
