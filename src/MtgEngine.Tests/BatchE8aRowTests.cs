// E8a, the rows other than 8: one block per row (ruling ENGINE-2026-12-23-e8a-storied-statics).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

public static partial class BatchE8aTests
{
    private static readonly string[] Shapes = { "explore", "iron-hills-blacksmith", "dain-lord-of-the-iron-hills", "fili-the-pathfinder", "thorin-oakenshield", "koll-the-forgemaster", "magda-brazen-outlaw", "sigardas-aid", "bifur" };
    private static string Card(string id, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, int p, int t, string subtypes = "\"Bear\"", string more = "")
        => Card(id, "\"Creature\"", ",\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t + more);
    private static readonly string[] Extra =
    {
        Creature("e8_bear", 2, 2), Creature("e8_dwarf", 1, 1, "\"Dwarf\""),
        Card("e8_rock", "\"Artifact\"", ""), Card("e8_relic", "\"Artifact\"", ",\"supertypes\":[\"Legendary\"]"),
        Card("e8_press", "\"Enchantment\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"changeTypes\",\"addTypes\":[\"Artifact\"],\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}]"),
        Card("e8_kill", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}"),
        Card("e8_ring", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}]"),
        Card("e8_chest", "\"Artifact\"", ",\"subtypes\":[\"Treasure\"]"), Creature("e8_drake", 3, 3, "\"Dragon\""),
        Creature("e8_tally", 1, 1, "\"Bear\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"oneOrMore\":true,\"source\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Treasure\"]}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"),
        Card("e8_twin", "\"Sorcery\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}"),
        Card("e8_tax", "\"Enchantment\"", ",\"abilities\":[" + Batch4AttackCostTests.AttackCost("{1}") + "]"),
        // row 10
        Creature("e8_echo", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"extraTrigger\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}]"), Creature("e8_horn", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"), Creature("e8_hornbear", 1, 1, "\"Bear\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"),
        Creature("e8_mourn", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"), Creature("e8_later", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"delayUntil\":\"upkeep\",\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"),
        Creature("e8_watch", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"other\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"),
        Creature("e8_warded", 1, 1, "\"Dwarf\"", ",\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]"), Creature("e8_wardbear", 1, 1, "\"Bear\"", ",\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]"), Batch4ThorinTests.Thorin, Batch4MyriadTests.Blade,
    };

    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine e, int id) => e.State.Objects[id];
    private static bool OnBf(GameEngine e, int id) => e.State.Battlefield.Contains(id);
    private static List<int> All(GameEngine e, string id, int p = 0) => e.State.Battlefield.Where(x => e.Cards.Get(O(e, x).DefinitionId) is { } d && (d.Id == id || d.Name == id) && O(e, x).ControllerIndex == p).ToList();
    private static int One(GameEngine e, string id, int p = 0) => All(e, id, p).First();
    private static (int, int) PT(GameEngine e, int id) => EffectHooks.LayeredPT(O(e, id), e.State, e.Cards);
    private static void Settle(GameEngine e) => LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true));
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static void Finish(GameEngine e) => CostModifierTests.Finish(e);

    // ------------------------------------------------------------------ row 9, Iron Hills Blacksmith (111.3, 111.4, 208.1, 301.5)
    [MtgTest] public static void Test_E8a_Row9_AxeTokenEquips()
    {
        var eng = Setup(9101, new[] { "e8_bear", "e8_bear" }, Array.Empty<string>(), "iron_hills_blacksmith");
        Cast(eng, "iron_hills_blacksmith"); Settle(eng);
        int axe = One(eng, "Axe"), bear = All(eng, "e8_bear")[0], other = All(eng, "e8_bear")[1];
        var o = O(eng, axe); var def = eng.Cards.Get(o.DefinitionId);
        Assert.True(o.IsToken && def.Types!.SequenceEqual(new[] { "Artifact" }) && def.Subtypes!.SequenceEqual(new[] { "Equipment" }), "an Equipment artifact token");
        Assert.True(def.Power == null && def.Toughness == null, "no power or toughness (208.1)");
        Assert.False(EffectHooks.IsCreatureDerived(o, eng.State, eng.Cards), "not a creature");
        Assert.Equal(0, def.Colors?.Count ?? 0, "colorless");
        Assert.True(o.AttachedTo == null, "enters unattached (301.5c)");
        void EquipTo(int host)
        {
            int turn = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => e.State.TurnNumber > turn && LeaveForced.PriorityFor(e, 0, true));
            TestHelpers.TapAllLands(eng, 0);
            int before = eng.State.Players[0].Mana.Total;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, axe, 0, target: host), "equip");
            Assert.Equal(before - 2, eng.State.Players[0].Mana.Total, "equip {2}");
            Settle(eng);
        }
        EquipTo(bear);
        Assert.Equal((3, 2), PT(eng, bear), "+1/+0"); Assert.Equal((2, 2), PT(eng, other), "only the equipped creature");
        EquipTo(other);
        Assert.Equal((2, 2), PT(eng, bear), "the bonus moved"); Assert.Equal((3, 2), PT(eng, other), "to the new host");
        Assert.True(OnBf(eng, axe), "the token stays");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row9_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "iron-hills-blacksmith", "equip", "Axe", "Equipment", "createToken", "modifyPT");
        string c = CardOf("iron-hills-blacksmith");
        Compare(bad, c, "0.5", "pre-0.6", false);
        Compare(bad, c.Replace("\"types\":[\"Artifact\"]", "\"types\":[\"Artifact\"],\"power\":1,\"toughness\":1", StringComparison.Ordinal), "0.38", "noncreature with power", false);
        Compare(bad, c.Replace("\"types\":[\"Artifact\"]", "\"types\":[\"Creature\"]", StringComparison.Ordinal), "0.38", "creature without power", false);
        None(bad);
        string text = Describe.Card(Db().Get("iron_hills_blacksmith"), Db());
        Assert.True(text.Contains("create a colorless Equipment artifact token named Axe with \"Equipped creature gets +1/+0 for as long as Axe remains on the battlefield.\" and \"Equip {2}: Attach Axe", StringComparison.Ordinal), text);
        Assert.True(!DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + Spell("old", "{\"node\":\"createToken\",\"name\":\"Rock\",\"types\":[\"Artifact\"],\"count\":1}") + "]}").All.First().Supported, "no artifact tokens before 0.6");
    }
    /// <summary>Without the token's own abilities the Axe does nothing: the test above must see it.</summary>
    [MtgTest] public static void Test_E8a_Row9_Ablation()
    {
        var saved = _db;
        try
        {
            var all = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var d in DslLoader.LoadFromJson(ShapeFile("iron-hills-blacksmith").Replace("{1}{W}", "{0}", StringComparison.Ordinal).Replace("\"power\":1,\"toughness\":0", "\"power\":0,\"toughness\":0", StringComparison.Ordinal)).All) all[d.Id] = d;
            _db = new CardDatabase(all.Values);
            Fails(Test_E8a_Row9_AxeTokenEquips, "an Axe without its bonus");
        }
        finally { _db = saved; }
    }

    // ------------------------------------------------------------------ row 1, the enduring story (702.195a-c)
    private static bool Story(GameEngine e, int p = 0) => e.State.Players[p].HasEnduringStory;
    private static int Stories(GameEngine e) => e.Log.Count(x => x is EnduringStoryEvent);
    private static void Drop(GameEngine e, int id) { e.TestMoveObject(id, Zone.Graveyard); Settle(e); }

    [MtgTest] public static void Test_E8a_Row1_NeedsAStoriedPermanentAtThatMoment()
    {
        var eng = Setup(8111, new[] { "e8_rock", "e8_rock", "e8_rock" }, Array.Empty<string>(), "thorin_oakenshield", "e8_rock");
        Assert.False(Story(eng), "three artifacts, nobody storied");
        foreach (var id in All(eng, "e8_rock").Take(2)) Drop(eng, id);
        Cast(eng, "thorin_oakenshield");
        Assert.False(Story(eng), "Thorin and one artifact: two");
        Cast(eng, "e8_rock");
        Assert.True(Story(eng), "the third"); Assert.False(Story(eng, 1), "the opponent has none"); Assert.Equal(1, Stories(eng), "one event");
        foreach (var id in All(eng, "e8_rock").Append(One(eng, "thorin_oakenshield"))) Drop(eng, id);
        Assert.True(Story(eng), "for the rest of the game (702.195a), with every storied permanent gone");
        Finish(eng);
        int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > turn + 1); Assert.True(Story(eng) && Stories(eng) == 1, "turns later, once");
        Assert.True(eng.ViewFor(1).Seats[0].HasEnduringStory, "the player view shows it");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row1_EachPermanentCountsOnce()
    {
        var eng = Setup(8112, new[] { "thorin_oakenshield", "e8_relic" }, Array.Empty<string>(), "e8_rock");
        Assert.False(Story(eng), "a legendary artifact is one permanent");
        Cast(eng, "e8_rock"); Assert.True(Story(eng), "three permanents");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row1_BothPlayers_AndOnlyYourPermanents()
    {
        var eng = Setup(8113, new[] { "thorin_oakenshield", "e8_rock" }, new[] { "fili_the_pathfinder", "e8_rock", "e8_rock" }, "e8_rock");
        Assert.True(Story(eng, 1) && !Story(eng), "each counts only their own permanents");
        Cast(eng, "e8_rock"); Assert.True(Story(eng) && Story(eng, 1), "both have it (702.195b)"); Assert.Equal(2, Stories(eng), "one each");
        Finish(eng);
    }
    /// <summary>A change that isn't a move: creatures become artifacts (layer 4), and the count is there.</summary>
    [MtgTest] public static void Test_E8a_Row1_TypeChangeGivesIt()
    {
        var eng = Setup(8114, new[] { "thorin_oakenshield", "e8_bear", "e8_bear" }, Array.Empty<string>(), "e8_press");
        Assert.False(Story(eng), "one legendary permanent");
        Cast(eng, "e8_press"); Assert.True(Story(eng), "three artifacts now");
        Finish(eng);
    }
    /// <summary>Ruling 2026-06-29: the second Thorin is the third permanent; the legend rule comes after the story.</summary>
    private static void LegendRule()
    {
        var eng = Setup(8115, new[] { "thorin_oakenshield", "e8_rock" }, Array.Empty<string>(), "thorin_oakenshield");
        Assert.False(Story(eng), "two permanents");
        int from = eng.Log.Count;
        Cast(eng, "thorin_oakenshield");
        Assert.Equal(1, All(eng, "thorin_oakenshield").Count, "the legend rule (704.5j)");
        Assert.True(Story(eng), "the story was given first");
        var since = eng.Log.Skip(from).ToList();
        Assert.True(since.FindIndex(e => e is EnduringStoryEvent) < since.FindIndex(e => e is StateBasedActionsEvent), "before state-based actions");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row1_ThirdLegendDiesAtOnce() => LegendRule();
    [MtgTest] public static void Test_E8a_Row1_Ablation()
    {
        GameEngine.TestNoStory = true;
        try { Fails(LegendRule, "no story"); } finally { GameEngine.TestNoStory = false; }
    }

    // ------------------------------------------------------------------ row 2, while you have an enduring story
    private static void Fili()
    {
        var eng = Setup(8121, new[] { "fili_the_pathfinder", "e8_bear" }, new[] { "e8_bear" }, "e8_rock", "e8_dwarf", "e8_twin");
        int fili = One(eng, "fili_the_pathfinder"), foe = One(eng, "e8_bear", 1);
        int Tokens() => All(eng, "Dwarf").Count;
        Assert.Equal(1, Tokens(), "his own entry, one token; the Bear that entered with him isn't a Dwarf");
        Assert.Equal((2, 2), PT(eng, fili), "no story yet");
        Cast(eng, "e8_dwarf"); Settle(eng); Assert.Equal(2, Tokens(), "another nontoken Dwarf (the Dwarf tokens make none)");
        TestHelpers.DrawUntilHas(eng, 0, "e8_twin"); Settle(eng);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "e8_twin"), fili); Settle(eng);
        Assert.Equal(3, Tokens(), "a token copy of Fili triggers for itself, and only itself"); Assert.Equal(1, All(eng, "fili_the_pathfinder").Count, "the legend rule");
        fili = One(eng, "fili_the_pathfinder");
        Cast(eng, "e8_rock"); Assert.False(Story(eng), "two"); Cast(eng, "e8_rock"); Assert.True(Story(eng), "three");
        Assert.Equal((3, 3), PT(eng, fili), "+1/+1"); Assert.Equal((3, 3), PT(eng, One(eng, "Dwarf")), "every creature you control"); Assert.Equal((2, 2), PT(eng, foe), "not the opponent's");
        Drop(eng, All(eng, "e8_rock")[0]); Assert.Equal((3, 3), PT(eng, fili), "still");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row2_Fili() => Fili();
    [MtgTest] public static void Test_E8a_Row2_Ablation_ConditionIgnored()
    {
        EffectHooks.TestIgnoreStaticCondition = true;
        try { Fails(Fili, "condition ignored: Fili"); Fails(DainTax, "condition ignored: Dain"); Fails(ThorinWard, "condition ignored: Thorin"); } finally { EffectHooks.TestIgnoreStaticCondition = false; }
    }
    private static GameEngine TheirsPlusRock(ulong seed, string legend, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, new[] { "e8_bear", "e8_bear" }), (1, new[] { legend, "e8_rock" }) }, new[] { (1, "e8_rock") }, spells);
    /// <summary>The opponent's third permanent, put onto the battlefield during player 0's main phase.</summary>
    private static void TheirRock(GameEngine eng)
    {
        TestHelpers.DrawUntilHas(eng, 1, "e8_rock"); Settle(eng);
        eng.TestMoveObject(TestHelpers.HandCardOf(eng, 1, "e8_rock"), Zone.Battlefield); Settle(eng);
    }
    /// <summary>508.1h: the cost is locked in when it is worked out: Dáin leaves before the payment, and {2} is still paid; one that comes later adds nothing.</summary>
    private static void DainTaxLocked(bool leaves)
    {
        var eng = Setup(8125, new[] { "e8_bear", "e8_bear" }, leaves ? new[] { "dain_lord_of_the_iron_hills", "e8_rock", "e8_relic" } : new[] { "dain_lord_of_the_iron_hills", "e8_rock", "e8_relic", "e8_tax" });
        if (!leaves) eng.TestMoveObject(One(eng, "e8_tax", 1), Zone.Hand);
        Assert.True(Story(eng, 1), "setup: their story");
        for (int i = 0; i < 4; i++) eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == "plateau"), Zone.Battlefield);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, All(eng, "e8_bear").Select(b => new AttackAssignment(b, 1)).ToImmutableArray())));
        var q = eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked");
        Assert.Equal("{2}", q.Cost.ToString(), "{1} for each attacker");
        eng.TestMoveObject(leaves ? One(eng, "dain_lord_of_the_iron_hills", 1) : TestHelpers.HandCardOf(eng, 1, "e8_tax"), leaves ? Zone.Hand : Zone.Battlefield, keepQuestion: true);
        Assert.True(ReferenceEquals(q, eng.Pending), "setup: the same question");
        Assert.Equal(leaves ? "{0}" : "{2}", eng.AttackCostOf(1) is var now && now.IsZero ? "{0}" : now.ToString(), "what one attacker would cost now");
        int tapped() => eng.State.Battlefield.Count(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau" && O(eng, x).Tapped);
        int before = tapped(), pool = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested)));
        Assert.Equal(2, tapped() - before + pool - eng.State.Players[0].Mana.Total, "{2} is spent, neither less nor more");
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest);
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row2_DainTax_LockedIn()
    {
        DainTaxLocked(true); DainTaxLocked(false);
        GameEngine.TestAttackCostReread = true;
        try { Fails(() => DainTaxLocked(true), "the cost is read again: Dain gone"); Fails(() => DainTaxLocked(false), "the cost is read again: another tax"); } finally { GameEngine.TestAttackCostReread = false; }
    }
    private static void DainTax()
    {
        var eng = TheirsPlusRock(8122, "dain_lord_of_the_iron_hills");
        var bears = All(eng, "e8_bear");
        DeclareAttackersRequest Dar() { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > t && LeaveForced.PriorityFor(e, 0, true)); return TestHelpers.PassToDeclare(eng, 0); }
        SubmitResult Attack(DeclareAttackersRequest d) => eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, 0, bears.Select(b => new AttackAssignment(b, 1)).ToImmutableArray()));
        Assert.True(Attack(Dar()).Ok, "attack"); Assert.False(eng.Pending is AttackCostRequest, "no tax before the story");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, false) || e.Pending is PriorityActionRequest);
        foreach (var b in bears.Where(b => !OnBf(eng, b)).ToList()) throw new Exception("setup: a bear died");
        TheirRock(eng); Assert.True(Story(eng, 1), "their story");
        Assert.True(eng.AttackCostOf(0).IsZero, "attacking the player without Dain is free");
        var dar = Dar(); Assert.True(Attack(dar).Ok, "legal");
        var q = eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked");
        Assert.Equal("{2}", q.Cost.ToString(), "{1} for each of two attackers, locked in (508.1h)");
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest);
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row2_DainTax() => DainTax();
    private static void ThorinWard()
    {
        var eng = TheirsPlusRock(8123, "thorin_oakenshield", "e8_kill");
        int thorin = One(eng, "thorin_oakenshield", 1), rock = One(eng, "e8_rock", 1), bear = One(eng, "e8_bear");
        bool Ward(int id) => EffectHooks.EffectiveKeywords(O(eng, id), eng.State, eng.Cards).Contains("ward:{1}");
        Assert.False(Ward(thorin) || Ward(rock), "no ward before the story");
        TheirRock(eng);
        Assert.True(Ward(thorin) && Ward(rock), "artifacts and creatures"); Assert.False(Ward(bear), "only that player's");
        Assert.False(Ward(eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "plateau" && O(eng, x).ControllerIndex == 1)), "not lands");
        TestHelpers.DrawUntilHas(eng, 0, "e8_kill"); Settle(eng);
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "e8_kill"))).Ok, "cast");
        var options = ((TargetSelectionRequest)eng.Pending!).Options;
        Assert.True(options.Where(x => x.Id == thorin).All(x => x.WardCost?.ToString() == "{1}"), "what Thorin's ward will ask for (702.21a)");
        Assert.True(options.Single(x => x.Id == bear).WardCost == null, "your own Bear doesn't");
        LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, thorin)))));
        Settle(eng); Assert.Equal(1, eng.Log.OfType<TriggerPlacedEvent>().Count(t => t.TriggerName.Contains(" ward {1}")), "one grant, one ward trigger"); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row2_ThorinWard() => ThorinWard();
    [MtgTest] public static void Test_E8a_Row2_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "dain-lord-of-the-iron-hills", "attackCost", "modifyPT", "enduringStory", "turn", "asLongAs", "whileSourceRemains");
        AgreeOn(bad, "fili-the-pathfinder", "dies", "attacks", "entersBattlefield", "Dwarf");
        AgreeOn(bad, "thorin-oakenshield", "grantKeyword", "removeKeyword", "changeTypes", "enduringStory", "Land");
        string dain = CardOf("dain-lord-of-the-iron-hills"), story = "{\"condition\":\"enduringStory\"}";
        foreach (var w in new[] { "{\"condition\":\"not\",\"of\":" + story + "}", "{\"condition\":\"all\",\"of\":[" + story + "]}", "{\"condition\":\"any\",\"of\":[" + story + "," + story + "]}", "{\"condition\":\"turn\",\"whose\":\"you\"}", "{\"condition\":\"controlsCommander\"}" })
            foreach (var c in new[] { dain, CardOf("fili-the-pathfinder"), CardOf("thorin-oakenshield") }) Compare(bad, c.Replace(story, w, StringComparison.Ordinal), "0.38", w);
        None(bad);
        string T(string id) => Describe.Card(Db().Get(id), Db());
        Assert.True(T("fili_the_pathfinder").Contains("Whenever F\u00EDli the Pathfinder or another nontoken Dwarf you control enters the battlefield, create a 2/2 red Dwarf creature token.", StringComparison.Ordinal), T("fili_the_pathfinder"));
        Assert.True(T("thorin_oakenshield").Contains("Artifacts and creatures you control have ward {1} as long as you have an enduring story.", StringComparison.Ordinal), T("thorin_oakenshield"));
        Assert.True(T("dain_lord_of_the_iron_hills").Contains("As long as you have an enduring story, creatures can't attack you unless their controller pays {1}", StringComparison.Ordinal), T("dain_lord_of_the_iron_hills"));
    }

    // ------------------------------------------------------------------ rows 3 and 4, Koll, the Forgemaster (613.4c, 603.10a, 400.7e)
    private static void Equip(GameEngine e, int ring, int host)
    { ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(e, 0, ring, 0, target: host), "equip"); Settle(e); }
    private static void KollBonus()
    {
        var eng = Setup(8131, new[] { "koll_the_forgemaster", "fili_the_pathfinder", "e8_ring", "e8_ring" }, Array.Empty<string>());
        int dwarf = One(eng, "Dwarf"), fili = One(eng, "fili_the_pathfinder"); var rings = All(eng, "e8_ring");
        Assert.Equal((3, 3), PT(eng, dwarf), "a 2/2 token with nothing attached (F\u00EDli's story gives +1/+1)");
        Equip(eng, rings[0], dwarf); Assert.Equal((4, 4), PT(eng, dwarf), "equipped");
        Equip(eng, rings[1], dwarf); Assert.Equal((4, 4), PT(eng, dwarf), "+1/+1 once, however many (ruling 2021-02-05)");
        var theirs = eng.State with { Objects = rings.Aggregate(eng.State.Objects, (o, r) => o.SetItem(r, o[r] with { ControllerIndex = 1 })) };
        Assert.Equal((4, 4), EffectHooks.LayeredPT(theirs.Objects[dwarf], theirs, eng.Cards), "whoever controls the Equipment");
        Equip(eng, rings[1], fili); Assert.Equal((3, 3), PT(eng, fili), "a nontoken creature gets nothing"); Assert.Equal((4, 4), PT(eng, dwarf), "one left");
        Drop(eng, rings[0]); Assert.Equal((3, 3), PT(eng, dwarf), "the last one left");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row3_EquippedTokens() => KollBonus();
    [MtgTest] public static void Test_E8a_Row3_Ablation()
    {
        EffectHooks.TestIgnoreAttachedBy = true;
        try { Fails(KollBonus, "attachments ignored"); } finally { EffectHooks.TestIgnoreAttachedBy = false; }
    }

    private static int InHand(GameEngine e, string id) => e.State.Players[0].Hand.Count(h => O(e, h).DefinitionId == id);
    private static int InGrave(GameEngine e, string id) => e.State.Players[0].Graveyard.Count(h => O(e, h).DefinitionId == id);
    private static int Triggered(GameEngine e, string id) => e.Log.OfType<TriggerPlacedEvent>().Count(t => t.DefinitionId == id);
    /// <summary>Equipped and unequipped, token and nontoken, Koll himself: who comes back.</summary>
    [MtgTest] public static void Test_E8a_Row4_WhoComesBack()
    {
        var eng = Setup(8132, new[] { "koll_the_forgemaster", "e8_bear", "e8_bear", "e8_dwarf", "fili_the_pathfinder", "e8_ring" }, Array.Empty<string>());
        int koll = One(eng, "koll_the_forgemaster"), ring = One(eng, "e8_ring"); var bears = All(eng, "e8_bear");
        int hand = InHand(eng, "e8_bear");
        Equip(eng, ring, bears[0]);
        Drop(eng, bears[1]); Assert.Equal((hand, 1), (InHand(eng, "e8_bear"), InGrave(eng, "e8_bear")), "not equipped: stays");
        Drop(eng, bears[0]); Assert.Equal((hand + 1, 1), (InHand(eng, "e8_bear"), InGrave(eng, "e8_bear")), "it was equipped (603.10a): back to hand");
        Equip(eng, ring, One(eng, "Dwarf")); int n = Triggered(eng, "koll_the_forgemaster");
        Drop(eng, One(eng, "Dwarf")); Assert.Equal(n, Triggered(eng, "koll_the_forgemaster"), "a token doesn't trigger it");
        Equip(eng, ring, koll); Drop(eng, koll); Assert.Equal(1, InGrave(eng, "koll_the_forgemaster"), "another creature, not Koll himself");
        Finish(eng);
    }
    /// <summary>603.10a: Koll, the creature and its Equipment all leave in one event, and the ability still sees it.</summary>
    [MtgTest] public static void Test_E8a_Row4_AllLeaveTogether()
    {
        var eng = Setup(8133, new[] { "koll_the_forgemaster", "e8_bear", "e8_ring" }, Array.Empty<string>());
        Equip(eng, One(eng, "e8_ring"), One(eng, "e8_bear"));
        int hand = InHand(eng, "e8_bear");
        eng.TestMoveTogether(One(eng, "e8_ring"), One(eng, "koll_the_forgemaster"), One(eng, "e8_bear")); Settle(eng);
        Assert.True(InGrave(eng, "koll_the_forgemaster") == 1 && InGrave(eng, "e8_ring") == 1, "all gone at once");
        Assert.Equal((hand + 1, 0), (InHand(eng, "e8_bear"), InGrave(eng, "e8_bear")), "the Bear comes back");
        Finish(eng);
    }
    private static GameEngine KollTriggerOnStack(ulong seed, out int dead, Func<GameEngine, int, GameEngine>? before = null)
    {
        var eng = Setup(seed, new[] { "koll_the_forgemaster", "e8_bear", "e8_ring" }, Array.Empty<string>());
        int bear = One(eng, "e8_bear"); Equip(eng, One(eng, "e8_ring"), bear);
        if (before != null) eng = before(eng, bear);
        eng.TestMoveObject(bear, Zone.Graveyard);
        for (int i = 0; i < 20 && !(eng.Pending is PriorityActionRequest && !eng.State.Stack.IsEmpty); i++)
            if (eng.Pending is CommanderZoneChoiceRequest cz) Assert.True(eng.SubmitDecision(new CommanderZoneChoiceResponse(cz.RequestId, cz.PlayerIndex, false)).Ok, "stay in the graveyard"); else TestHelpers.AutoHandleNonPriority(eng);
        dead = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == bear).NewObject.Id;
        Assert.Equal(Zone.Graveyard, O(eng, dead).Zone, "in the graveyard, the trigger on the stack");
        return eng;
    }
    private static void MovedOn()
    {
        var eng = KollTriggerOnStack(8134, out int dead);
        eng.TestMoveObject(dead, Zone.Exile);
        int now = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == dead).NewObject.Id;
        Settle(eng); Assert.Equal(Zone.Exile, O(eng, now).Zone, "exiled in response: nothing");
        Finish(eng);
        eng = KollTriggerOnStack(8135, out dead);
        eng.TestMoveObject(dead, Zone.Battlefield); now = One(eng, "e8_bear");
        Settle(eng); Assert.True(OnBf(eng, now), "back on the battlefield, a new object (400.7): it stays");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row4_CardMovedOn() => MovedOn();
    /// <summary>I24, D67: a preview started with the trigger already on the stack finds the card that died before it started.</summary>
    [MtgTest] public static void Test_E8a_Row4_PreviewSeesTheEarlierDeath()
    {
        var eng = KollTriggerOnStack(8137, out int dead);
        int hand = InHand(eng, "e8_bear"), log = eng.Log.Count;
        var sandbox = (GameEngine)typeof(GameEngine).GetMethod("SandboxFor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(eng, new object[] { 0 })!;
        for (int i = 0; i < 20 && !sandbox.State.Stack.IsEmpty && sandbox.Pending is PriorityActionRequest pr; i++)
            Assert.True(sandbox.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
        Assert.Equal(hand + 1, InHand(sandbox, "e8_bear"), "the Bear comes back in the preview");
        Assert.True(eng.Log.Count == log && O(eng, dead).Zone == Zone.Graveyard, "the real game is unchanged");
        Settle(eng); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row4_Ablation()
    {
        GameEngine.TestDiedCardAnywhere = true;
        try { Fails(MovedOn, "the card is found anywhere"); } finally { GameEngine.TestDiedCardAnywhere = false; }
    }
    /// <summary>903.9b: a commander returned to its owner's hand may go to the command zone instead.</summary>
    [MtgTest] public static void Test_E8a_Row4_CommanderMayGoToTheCommandZone()
    {
        foreach (bool command in new[] { true, false })
        {
            var eng = KollTriggerOnStack(8136, out int dead, (e, b) => e.TestFork(e.State with { CommandZoneMode = true, Objects = e.State.Objects.SetItem(b, O(e, b) with { CommanderKey = 77 }) }));
            bool asked = false;
            for (int i = 0; i < 20 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty); i++)
                if (eng.Pending is CommanderZoneChoiceRequest cz) { asked = true; Assert.True(eng.SubmitDecision(new CommanderZoneChoiceResponse(cz.RequestId, cz.PlayerIndex, command)).Ok, "answer"); }
                else if (eng.Pending is PriorityActionRequest pr) Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass"); else TestHelpers.AutoHandleNonPriority(eng);
            Assert.True(asked, "its owner is asked");
            Assert.Equal(command ? Zone.Command : Zone.Hand, eng.State.Objects.Values.Single(o => o.CommanderKey == 77).Zone, "where it goes");
        }
    }
    [MtgTest] public static void Test_E8a_Row34_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "koll-the-forgemaster", "dies", "moveZone", "hand", "modifyPT", "Equipment", "triggerObject");
        string c = CardOf("koll-the-forgemaster");
        foreach (var (a, b) in new[] { ("\"on\":\"dies\"", "\"on\":\"dies\",\"oneOrMore\":true"), ("\"on\":\"dies\"", "\"on\":\"dies\",\"orOn\":[\"attacks\"]"), ("\"on\":\"dies\"", "\"on\":\"leavesBattlefield\""), ("\"on\":\"dies\"", "\"on\":\"entersBattlefield\""),
            ("\"destination\":\"hand\"", "\"destination\":\"battlefield\""), ("\"destination\":\"hand\"", "\"destination\":\"exile\""), ("\"destination\":\"hand\"", "\"destination\":\"hand\",\"optional\":true"),
            ("\"destination\":\"hand\"", "\"destination\":\"hand\",\"delayUntil\":\"endStep\"") })
            { Assert.True(c.Contains(a, StringComparison.Ordinal), a); Compare(bad, c.Replace(a, b, StringComparison.Ordinal), "0.38", b, false); }
        Compare(bad, c.Replace("\"other\":true,", "", StringComparison.Ordinal), "0.38", "Koll too", true);
        Compare(bad, c, "0.35", "before the batch", false);
        None(bad);
        string t = Describe.Card(Db().Get("koll_the_forgemaster"), Db());
        Assert.True(t.Contains("Whenever another nontoken creature you control that's enchanted or equipped dies, return it to its owner's hand.", StringComparison.Ordinal), t);
        Assert.True(t.Contains("Creature tokens you control that are enchanted or equipped get +1/+1", StringComparison.Ordinal), t);
    }

    // ------------------------------------------------------------------ rows 5 and 6, Magda, Brazen Outlaw (118.3, 601.2h, 701.21a, 701.23a-b)
    private static string[] Board(int chests, params string[] more) => new[] { "magda_brazen_outlaw" }.Concat(more).Concat(Enumerable.Repeat("e8_chest", chests)).ToArray();
    private static AbilityCostChoiceRequest StartMagda(GameEngine e)
    {
        var pr = ActivatedAbilityTests.Prio(e, 0);
        ActivatedAbilityTests.Must(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, One(e, "magda_brazen_outlaw"), 0)), "activate");
        return e.Pending as AbilityCostChoiceRequest ?? throw new Exception("no choice asked");
    }
    /// <summary>One permanent per question; returns the five chosen.</summary>
    private static List<int> PayFive(GameEngine e, int have)
    {
        var req = StartMagda(e); var chosen = new List<int>();
        for (int k = 0; k < 5; k++)
        {
            Assert.Equal((have - k, 1, "sacrifice", true), (req.Options.Length, req.Count, req.CostKind, req.Cancelable), $"question {k + 1}: what is left, one each");
            Assert.True(req.Options.All(o => o.Length == 1 && !chosen.Contains(o[0])), "chosen ones left out");
            Assert.Equal(have, All(e, "e8_chest").Count, "nothing sacrificed until all are chosen");
            chosen.Add(req.Options[^1][0]);
            Assert.True(e.SubmitDecision(new AbilityCostChoiceResponse(req.RequestId, 0, req.Options.Length - 1)).Ok, "choose");
            if (k < 4) req = e.Pending as AbilityCostChoiceRequest ?? throw new Exception($"question {k + 2} not asked");
        }
        return chosen;
    }
    private static void FiveAsOne()
    {
        var eng = Setup(8151, Board(7, "e8_tally"), Array.Empty<string>());
        int life = eng.State.Players[0].Life;
        var chosen = PayFive(eng, 7);
        Assert.Equal(2, All(eng, "e8_chest").Count, "five sacrificed"); Assert.True(chosen.All(id => !OnBf(eng, id)), "the chosen ones");
        Assert.True(eng.State.Stack.Any(s => s.Kind == StackItemKind.ActivatedAbility), "then the ability is on the stack");
        Settle(eng);
        Assert.Equal(life + 1, eng.State.Players[0].Life, "one payment, one event: \"one or more\" triggers once");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row5_FiveSacrificedAsOnePayment() => FiveAsOne();
    [MtgTest] public static void Test_E8a_Row5_Ablation()
    {
        GameEngine.TestSacrificeOneByOne = true;
        try { Fails(FiveAsOne, "one after another"); } finally { GameEngine.TestSacrificeOneByOne = false; }
    }
    [MtgTest] public static void Test_E8a_Row5_FourAreTooFew_ExactlyFiveAsksNothing()
    {
        var eng = Setup(8152, Board(4), Array.Empty<string>(), "e8_chest");
        int magda = One(eng, "magda_brazen_outlaw");
        Assert.False(ActivatedAbilityTests.Avail(eng, 0, magda), "four Treasures: not offered (118.3)");
        int log = eng.Log.Count; var pr = (PriorityActionRequest)eng.Pending!;
        Assert.False(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, magda, 0)).Ok, "refused"); Assert.Equal(log, eng.Log.Count, "nothing logged (I15)");
        Cast(eng, "e8_chest"); Assert.True(ActivatedAbilityTests.Avail(eng, 0, magda), "five: offered");
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, magda), "activate"); Assert.Equal(0, All(eng, "e8_chest").Count, "all five, no question");
        Settle(eng); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row5_CancelBacksOut()
    {
        var eng = Setup(8154, Board(6), Array.Empty<string>());
        var before = eng.State; var req = StartMagda(eng);
        for (int k = 0; k < 3; k++) { Assert.True(eng.SubmitDecision(new AbilityCostChoiceResponse(req.RequestId, 0, 0)).Ok, "choose"); req = (AbilityCostChoiceRequest)eng.Pending!; }
        Assert.True(eng.SubmitDecision(new CancelResponse(req.RequestId, 0)).Ok, "cancel after three");
        Assert.Equal(6, All(eng, "e8_chest").Count, "nothing sacrificed"); Assert.True(eng.State.Stack.IsEmpty && eng.State.Battlefield.SequenceEqual(before.Battlefield), "as it was");
        PayFive(eng, 6); Assert.Equal(1, All(eng, "e8_chest").Count, "a fresh start asks for all five again");
        Settle(eng); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row6_ArtifactOrDragon()
    {
        foreach (string want in new[] { "e8_drake", "e8_rock" })
        {
            var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, 8161, new[] { (0, Board(5)), (1, Array.Empty<string>()) }, new[] { (0, "e8_drake"), (0, "e8_bear"), (0, "e8_rock") });
            int had = All(eng, want).Count;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, "magda_brazen_outlaw")), "activate");
            LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest);
            var req = (SearchLibraryRequest)eng.Pending!;
            string Def(int id) => O(eng, id).DefinitionId;
            Assert.True(req.Eligible.Select(Def).ToHashSet().SetEquals(new[] { "e8_drake", "e8_rock", "e8_chest" }.Where(d => req.Cards.Any(c => Def(c) == d))), "artifacts and Dragons, not Bears, lands or Magda: " + string.Join(",", req.Eligible.Select(Def).Distinct()));
            Assert.True(req.Min == 0 && req.Max == 1, "one card, or fail to find (701.23b)");
            Assert.True(eng.SubmitDecision(new SearchLibraryResponse(req.RequestId, 0, ImmutableArray.Create(req.Eligible.First(c => Def(c) == want)))).Ok, "find");
            Settle(eng); Assert.Equal(had + 1, All(eng, want).Count, "onto the battlefield"); Finish(eng);
        }
    }
    [MtgTest] public static void Test_E8a_Row56_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "magda-brazen-outlaw", "sacrifice", "Treasure", "search", "anyOf", "Dragon", "becomesTapped", "count");
        string c = CardOf("magda-brazen-outlaw"); const string N = "\"count\":5";
        foreach (var (a, b, ok) in new (string, string, bool?)[] { (N, "\"count\":0", false), (N, "\"count\":1", true), (N, "\"count\":2", true), (N, "\"count\":-1", false),
            (N + "}]", N + "},{\"cost\":\"tap\"}]", false), (N + "}]", "\"count\":1},{\"cost\":\"tap\"}]", true), (N + "}]", N + "},{\"cost\":\"mana\",\"amount\":\"{1}\"}]", false),
            ("{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Treasure\"]}," + N, "{\"self\":true}," + N, false), ("{\"types\":[\"Artifact\"]}", "{\"controller\":\"you\"}", false), ("{\"types\":[\"Artifact\"]}", "{\"supertypes\":[\"Legendary\"]}", true) })
            { Assert.True(c.Contains(a, StringComparison.Ordinal), a); Compare(bad, c.Replace(a, b, StringComparison.Ordinal), "0.38", b, ok); }
        Compare(bad, c, "0.35", "before the batch", false); Compare(bad, c, "0.5", "pre-0.6", false);
        None(bad);
        string t = Describe.Card(Db().Get("magda_brazen_outlaw"), Db());
        Assert.True(t.Contains("Sacrifice five Treasures: Search your library for an artifact or Dragon card, put it onto the battlefield, then shuffle.", StringComparison.Ordinal), t);
    }

    // ------------------------------------------------------------------ row 7, Sigarda's Aid (601.3b, 702.8a)
    private static bool CanCast(GameEngine e, string id) => ((PriorityActionRequest)e.Pending!).Available.Any(a => a.Type == PriorityActionType.CastSpell && O(e, a.CardObjectId).DefinitionId == id);
    private static SubmitResult TryCast(GameEngine e, string id)
    { var pr = (PriorityActionRequest)e.Pending!; return e.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.CastSpell, TestHelpers.HandCardOf(e, pr.PlayerIndex, id))); }
    /// <summary>Player 0 has priority in the opponent's turn, an Equipment, a creature and a sorcery in hand.</summary>
    private static GameEngine TheirTurn(ulong seed, string[] mine, string[] theirs)
    {
        var eng = Setup(seed, mine, theirs, "e8_ring", "e8_bear", "explore");
        foreach (var c in new[] { "e8_ring", "e8_bear", "explore" }) TestHelpers.DrawUntilHas(eng, 0, c);
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Upkeep && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        foreach (var c in new[] { "e8_ring", "e8_bear", "explore" }) // discarded at cleanup since
            if (TestHelpers.HandCardOf(eng, 0, c) < 0) eng.TestMoveObject(eng.State.Players[0].Graveyard.First(id => O(eng, id).DefinitionId == c), Zone.Hand);
        Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && eng.State.ActivePlayer == 1, "setup: priority in the opponent's turn");
        return eng;
    }
    private static void Aid()
    {
        var eng = TheirTurn(8171, new[] { "sigardas_aid", "e8_dwarf" }, new[] { "e8_bear" });
        int log = eng.Log.Count;
        Assert.True(CanCast(eng, "e8_ring"), "an Equipment is offered in the opponent's upkeep");
        Assert.False(CanCast(eng, "e8_bear") || CanCast(eng, "explore"), "a creature or a sorcery isn't");
        Assert.False(TryCast(eng, "e8_bear").Ok, "refused"); Assert.Equal(log, eng.Log.Count, "nothing logged (I15)");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "e8_ring")); Assert.False(eng.State.Stack.IsEmpty, "on the stack");
        for (int i = 0; i < 40 && !(eng.State.Stack.IsEmpty && All(eng, "e8_ring").Count == 1 && eng.Pending is PriorityActionRequest); i++)
            if (eng.Pending is OptionalEffectRequest op) Assert.True(eng.SubmitDecision(new OptionalEffectResponse(op.RequestId, 0, true)).Ok, "you may");
            else if (eng.Pending is PriorityActionRequest pr) Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
            else TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(One(eng, "e8_dwarf"), O(eng, One(eng, "e8_ring")).AttachedTo?.Id ?? -1, "and attached to the only creature you control as it entered");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row7_EquipmentInTheOpponentsTurn() => Aid();
    [MtgTest] public static void Test_E8a_Row7_Ablation()
    {
        GameEngine.TestNoCastAsThoughFlash = true;
        try { Fails(Aid, "permission ignored"); } finally { GameEngine.TestNoCastAsThoughFlash = false; }
    }
    [MtgTest] public static void Test_E8a_Row7_OnlyItsController_OnlyWhileThere()
    {
        var eng = TheirTurn(8172, new[] { "e8_dwarf" }, new[] { "sigardas_aid" });
        Assert.False(CanCast(eng, "e8_ring") || TryCast(eng, "e8_ring").Ok, "the opponent's Aid gives you nothing"); Finish(eng);
        eng = TheirTurn(8173, new[] { "sigardas_aid" }, new[] { "e8_bear" });
        Assert.True(CanCast(eng, "e8_ring"), "with it");
        eng.TestMoveObject(One(eng, "sigardas_aid"), Zone.Graveyard);
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Assert.False(CanCast(eng, "e8_ring") || TryCast(eng, "e8_ring").Ok, "gone with it"); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row7_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "sigardas-aid", "castAsThoughFlash", "you", "Aura", "whileSourceRemains", "attach", "spell");
        string c = CardOf("sigardas-aid"); const string S = "\"static\":\"castAsThoughFlash\"";
        foreach (var (a, b, ok) in new (string, string, bool?)[] { ("\"players\":\"you\"", "\"players\":\"eachPlayer\"", false), ("\"players\":\"you\",", "", false), ("\"whileSourceRemains\"", "\"untilEndOfTurn\"", false),
            (S, S + ",\"affected\":{\"of\":\"player\",\"controller\":\"you\"}", false), (S, S + ",\"zone\":\"graveyard\"", false), (S, S + ",\"while\":{\"condition\":\"enduringStory\"}", false), (S, S + ",\"moreThan\":1", false),
            ("\"spells\":{\"of\":\"spell\",", "\"spells\":{\"of\":\"permanent\",", false), ("\"spells\":{\"of\":\"spell\",", "\"spells\":{", false), ("\"anySubtypes\":[\"Aura\",\"Equipment\"]", "\"types\":[\"Artifact\"]", true),
            (S, "\"static\":\"cantCast\"", false) })
            { Assert.True(c.Contains(a, StringComparison.Ordinal), a); Compare(bad, c.Replace(a, b, StringComparison.Ordinal), "0.38", b, ok); }
        Compare(bad, Card("e8_law", "\"Enchantment\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"cantCast\",\"players\":\"you\",\"moreThan\":1,\"duration\":\"whileSourceRemains\"}]"), "0.38", "cantCast you", false);
        Compare(bad, c, "0.35", "before the batch", false);
        None(bad);
        string t = Describe.Card(Db().Get("sigardas_aid"), Db());
        Assert.True(t.Contains("You may cast Aura and Equipment spells as though they had flash.", StringComparison.Ordinal), t);
    }

    // ------------------------------------------------------------------ row 10, Bifur: a triggered ability triggers an additional time (603.2d)
    private static int Queued(GameEngine e, string id) => e.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == id);
    /// <summary>Resolves everything; each trigger target request is answered by <paramref name="pick"/> (the number of the request).</summary>
    private static int Answer(GameEngine e, Func<AbilityTargetsRequest, int, IEnumerable<int>> pick)
    {
        int asked = 0;
        for (int i = 0; i < 200 && !(e.Pending is PriorityActionRequest && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty); i++)
            if (e.Pending is AbilityTargetsRequest q) LeaveForced.Ok(e.SubmitDecision(new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, pick(q, asked++).Select(id => new Target(TargetType.Permanent, id)).ToImmutableArray())));
            else if (e.Pending is PriorityActionRequest pr) LeaveForced.Ok(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(e);
        return asked;
    }
    private static void Enter(GameEngine e, string id)
    { TestHelpers.DrawUntilHas(e, 0, id); Settle(e); e.TestMoveObject(TestHelpers.HandCardOf(e, 0, id), Zone.Battlefield); }

    /// <summary>Ruling 2026-06-29: Bifur is the third permanent, so his own enter trigger triggers twice, with a target for each.</summary>
    private static void BifurThird()
    {
        var eng = Setup(8201, new[] { "e8_rock", "e8_rock", "e8_bear", "e8_bear" }, Array.Empty<string>(), "bifur_melodic_rider", "e8_horn", "e8_hornbear");
        var bears = All(eng, "e8_bear");
        Enter(eng, "bifur_melodic_rider");
        Assert.True(Story(eng), "the story"); Assert.Equal(2, Queued(eng, "bifur_melodic_rider"), "twice");
        Assert.Equal(2, Answer(eng, (q, n) => new[] { bears[n] }), "targets chosen for each (603.3d)");
        Assert.True(bears.All(b => PT(eng, b) == (3, 3)), "one counter on each Bear");
        int life = eng.State.Players[0].Life;
        Enter(eng, "e8_horn"); Settle(eng); Assert.Equal(life + 2, eng.State.Players[0].Life, "another Dwarf's enter trigger, twice");
        Enter(eng, "e8_hornbear"); Settle(eng); Assert.Equal(life + 3, eng.State.Players[0].Life, "a Bear's once");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row10_BifurEntersThird() => BifurThird();
    [MtgTest] public static void Test_E8a_Row10_NoStory_Once()
    {
        var eng = Setup(8202, new[] { "e8_rock", "e8_bear" }, Array.Empty<string>(), "bifur_melodic_rider");
        Enter(eng, "bifur_melodic_rider"); Assert.False(Story(eng), "two permanents"); Assert.Equal(1, Queued(eng, "bifur_melodic_rider"), "once"); Settle(eng); Finish(eng);
    }
    /// <summary>Bifur and a Dwarf enter in one event (one search) that gives the story: both enter triggers wait for its end and see it.</summary>
    private static void BifurWithOthers()
    {
        foreach (var pair in new[] { new[] { "bifur_melodic_rider", "e8_horn" }, new[] { "e8_horn", "bifur_melodic_rider" } })
        {
            var eng = Setup(8203, new[] { "e8_rock", "e8_rock" }.Concat(pair).ToArray(), Array.Empty<string>());
            Assert.True(Story(eng), "the story as they enter");
            var b = eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.NewObject.Zone == Zone.Battlefield && pair.Contains(m.NewObject.DefinitionId)).Select(m => m.Seq).ToList();
            Assert.True(b.Count == 2 && b[1] - b[0] <= 3, "in one event");
            Assert.Equal((2, 2), (Queued(eng, "bifur_melodic_rider"), Queued(eng, "e8_horn")), "twice each, " + pair[0] + " first");
            Finish(eng);
        }
    }
    [MtgTest] public static void Test_E8a_Row10_BifurEntersWithOthers() => BifurWithOthers();
    /// <summary>A myriad token copy is the third permanent and a second Bifur: its enter trigger triggers three times (603.2d: not four).</summary>
    private static void BifurMyriad()
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 3, 8204, new[] { (0, new[] { "bifur_melodic_rider", "b4_blade" }) }, Array.Empty<(int, string)>());
        int bifur = One(eng, "bifur_melodic_rider"); Equip(eng, One(eng, "b4_blade"), bifur); Assert.False(Story(eng), "two permanents");
        int before = Queued(eng, "bifur_melodic_rider");
        var d = TestHelpers.PassToDeclare(eng, 0); LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, 0, ImmutableArray.Create(new AttackAssignment(bifur, 1)))));
        Assert.Equal(before + 2, Queued(eng, "bifur_melodic_rider"), "his attack trigger and myriad, once each: no story yet");
        for (int i = 0; i < 100 && !Story(eng); i++)
            if (eng.Pending is OptionalEffectRequest o) LeaveForced.Ok(eng.SubmitDecision(new OptionalEffectResponse(o.RequestId, o.PlayerIndex, true)));
            else if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        int token = eng.Log.OfType<TokenCreatedEvent>().Single().Token.Id;
        Assert.Equal(3, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.SourceObjectId == token), "the token's enter trigger: two Bifurs, three times");
        Settle(eng); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row10_MyriadCopyOfBifur() => BifurMyriad();
    /// <summary>Whose abilities, and how many times: two such permanents add one each; attack, dies and watcher triggers; the controller.</summary>
    private static void WhoseAbilities()
    {
        var eng = Setup(8205, new[] { "e8_echo", "e8_mourn", "e8_watch", "e8_bear" }, new[] { "e8_echo" }, "e8_echo", "e8_horn");
        int life = eng.State.Players[0].Life; int L() => eng.State.Players[0].Life - life;
        Enter(eng, "e8_horn"); Settle(eng); Assert.Equal(2, L(), "one: twice (the opponent's isn't about your Dwarves)");
        Drop(eng, One(eng, "e8_bear")); Assert.Equal(4, L(), "a watching Dwarf's trigger too");
        Enter(eng, "e8_echo"); Settle(eng); life = eng.State.Players[0].Life;
        Drop(eng, One(eng, "e8_horn")); Assert.Equal(3, L(), "two of them: three times, not four (603.2d)");
        life = eng.State.Players[0].Life;
        eng.TestMoveTogether(All(eng, "e8_echo").Append(One(eng, "e8_mourn")).ToArray()); Settle(eng);
        Assert.Equal(3 + 3 * 3, L(), "all leave in one event: the dies trigger and the watcher's three look back (603.10a), three times each");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row10_WhoseAbilities_HowMany() => WhoseAbilities();
    /// <summary>603.2d: the ability that makes a delayed or reflexive trigger triggers twice; the delayed or reflexive one doesn't.</summary>
    [MtgTest] public static void Test_E8a_Row10_NotDelayed_NotReflexive()
    {
        var eng = Setup(8206, new[] { "e8_echo", "e8_bear" }, Array.Empty<string>(), "e8_later");
        int life = eng.State.Players[0].Life;
        Enter(eng, "e8_later"); Settle(eng); Assert.Equal(2, eng.State.DelayedTriggers.Length, "two delayed triggers");
        int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > turn && LeaveForced.PriorityFor(e, 0, true) || e.State.TurnNumber > turn + 1);
        Assert.Equal((4, life + 2), (Queued(eng, "e8_later"), eng.State.Players[0].Life), "each of the two triggers once"); Finish(eng);

        eng = Setup(8207, new[] { "e8_echo", "e8_bear", "e8_ring" }, new[] { "e8_bear" }, "b4_thorin");
        int bear = One(eng, "e8_bear"), ring = One(eng, "e8_ring");
        Enter(eng, "b4_thorin"); Answer(eng, (q, n) => q.Options.Any(o => o.Id == ring) ? new[] { ring } : q.Min == 0 ? Array.Empty<int>() : new[] { bear });
        Assert.Equal(2, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "b4_thorin" && !t.Trigger.TriggerName.Contains("reflexive")), "the enter trigger twice");
        Assert.Equal(1, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName.Contains("reflexive")), "one attached the ring: its reflexive trigger once"); Finish(eng);
    }
    /// <summary>Ward is a triggered ability (702.21a), so a Dwarf's triggers twice with extraTrigger; each is paid by itself (603.2d).</summary>
    private static void WardTwice()
    {
        var eng = Setup(8208, new[] { "e8_bear" }, new[] { "e8_echo", "e8_warded", "e8_wardbear" }, "e8_kill");
        TestHelpers.DrawUntilHas(eng, 0, "e8_kill"); Settle(eng); TestHelpers.TapAllLands(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "e8_kill"))));
        var req = (TargetSelectionRequest)eng.Pending!; int dwarf = One(eng, "e8_warded", 1), mana = eng.State.Players[0].Mana.Total;
        Assert.Equal(("{2}", "{1}"), (req.Options.Single(o => o.Id == dwarf).WardCost?.ToString() ?? "", req.Options.Single(o => o.Id == One(eng, "e8_wardbear", 1)).WardCost?.ToString() ?? ""), "the Dwarf's twice, the Bear's once");
        var seen = eng.Seat(0).View().Battlefield; // 0.3.56 (review b87e790, F1): the player view says what ward will ask for in all
        Assert.Equal(("{2}", "{1}"), (seen.Single(o => o.ObjectId == dwarf).WardCost?.ToString() ?? "", seen.Single(o => o.ObjectId == One(eng, "e8_wardbear", 1)).WardCost?.ToString() ?? ""), "the view shows the same");
        LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(req.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, dwarf)))));
        Settle(eng); Assert.False(OnBf(eng, dwarf), "destroyed"); Assert.Equal(mana - 2, eng.State.Players[0].Mana.Total, "{1} paid twice");
        Assert.Equal(2, eng.Log.OfType<DecisionLoggedEvent>().Count(d => d.Request is OptionalEffectRequest { Cost: { } c } && c.ToString() == "{1}"), "asked twice, {1} each"); Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row10_Ward() => WardTwice();
    [MtgTest] public static void Test_E8a_Row10_Ablations()
    {
        EffectHooks.TestNoExtraTrigger = true;
        try { Fails(BifurThird, "ignored"); Fails(BifurWithOthers, "ignored: group"); Fails(WhoseAbilities, "ignored: Dwarves"); Fails(WardTwice, "ignored: ward"); } finally { EffectHooks.TestNoExtraTrigger = false; }
        GameEngine.TestStoryLate = true;
        try { Fails(BifurThird, "the story only at state-based actions"); } finally { GameEngine.TestStoryLate = false; }
        GameEngine.TestExtraNotAtClose = true;
        try { Fails(BifurWithOthers, "counted before the event is over"); Fails(BifurMyriad, "counted before the event is over: tokens"); } finally { GameEngine.TestExtraNotAtClose = false; }
    }
    [MtgTest] public static void Test_E8a_Row10_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "bifur", "extraTrigger", "attackCost", "modifyPT", "enduringStory", "turn", "asLongAs", "whileSourceRemains", "Dwarf", "entersBattlefield", "dies", "attacks", "storied");
        // Not of this slice: the manifest allows a chosen counter target "of player" with card types, a shape with no meaning; the loader refuses it.
        bad.RemoveAll(b => b.StartsWith("bifur $.abilities[1].effects[0].target.of=player at 0.38: loader trigger addCounters target not implemented", StringComparison.Ordinal));
        string c = CardOf("bifur"); const string S = "\"static\":\"extraTrigger\"", W = ",\"while\":{\"condition\":\"enduringStory\"}", L = "\"duration\":\"asLongAs\"";
        foreach (var (a, b, ok) in new (string, string, bool?)[] { (S, S + ",\"zone\":\"graveyard\"", false), (S, S + ",\"zone\":\"battlefield\"", false), (S, S + ",\"players\":\"you\"", false), (S, S + ",\"power\":1", false),
            (L + W, "\"duration\":\"whileSourceRemains\"", true), (W, "", false), (L, "\"duration\":\"untilEndOfTurn\"", false), (W, ",\"while\":{\"condition\":\"turn\",\"whose\":\"you\"}", false),
            ("\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"}", "\"types\":[\"Creature\"],\"controller\":\"you\",\"other\":true}", true), ("\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"},", "", false),
            ("\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],", "\"mode\":\"each\",", null),
            ("\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"}", "\"affected\":{\"self\":true}", true), ("\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"}", "\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"}", null), ("\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"}", "\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"]}", true) })
            { Assert.True(c.Contains(a, StringComparison.Ordinal), a); Compare(bad, c.Replace(a, b, StringComparison.Ordinal), "0.38", a + " to " + b, ok); }
        None(bad);
        string t = Describe.Card(Db().Get("bifur_melodic_rider"), Db());
        Assert.True(t.Contains("As long as you have an enduring story, if a triggered ability of a Dwarf you control triggers, it triggers an additional time.", StringComparison.Ordinal), t);
    }
    private static void CheckerBifur()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(ShapeFile("bifur")));
        var r = doc.RootElement.GetProperty("results")[0];
        Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("reason").GetString() ?? "");
    }
    [MtgTest] public static void Test_E8a_Row10_CheckerSeesIt()
    {
        CheckerBifur();
        EffectHooks.TestNoExtraTrigger = true;
        try { Fails(CheckerBifur, "checker: additional triggers ignored"); } finally { EffectHooks.TestNoExtraTrigger = false; }
    }

    // ------------------------------------------------------------------ carried F4: the checker's second copy holds "another Dwarf" open
    private static void CheckerGate()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(ShapeFile("gate-another-dwarf")));
        var r = doc.RootElement.GetProperty("results")[0];
        Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("reason").GetString() ?? "");
        Assert.True(r.GetProperty("reason").GetString()!.Contains("another permanent meeting the gate removed; while gate closed", StringComparison.Ordinal), "closed for real");
    }
    [MtgTest] public static void Test_E8a_RowF4_CheckerClosesTheGate() => CheckerGate();
    [MtgTest] public static void Test_E8a_RowF4_Ablation_ConditionIgnored()
    {
        EffectHooks.TestIgnoreStaticCondition = true;
        try { Fails(CheckerGate, "condition ignored"); } finally { EffectHooks.TestIgnoreStaticCondition = false; }
    }

    // ------------------------------------------------------------------------------------------------ carried F1 (review d654818)
    private static string Counted(string id, string power, string toughness, string affected)
        => "{\"schemaVersion\":\"0.38\",\"cards\":[{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{3}{G}\",\"types\":[\"Creature\"],\"subtypes\":[\"Elf\"],\"power\":2,\"toughness\":2,"
           + "\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":" + power + ",\"toughness\":" + toughness + ",\"duration\":\"whileSourceRemains\",\"affected\":" + affected + "}]}]}";
    private static string CheckVerdict(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results")[0];
        return r.GetProperty("outcome").GetString() + ": " + r.GetProperty("reason").GetString();
    }
    /// <summary>"Creatures you control get +1/+0 for each creature you control" on a creature, the same for one creature type and for both
    /// numbers: check-card sums the amounts as they are now (611.3a, 613.4c). Ablation: the stored 0 of a computed amount fails them.</summary>
    [MtgTest] public static void Test_E8a_CarriedF1_CountedTeamBonusOnACreature()
    {
        const string N = "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}";
        const string Team = "{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"}";
        var cards = new[] { Counted("f1_team", N, "0", Team), Counted("f1_both", N, N, Team), Counted("f1_elves", N, "1", Team.Replace("\"types\":[\"Creature\"]", "\"subtypes\":[\"Elf\"]")) };
        foreach (var c in cards) Assert.True(CheckVerdict(c).StartsWith("pass", StringComparison.Ordinal), CheckVerdict(c));
        CheckCard.TestStoredAmountsOnly = true;
        try { foreach (var c in cards.Take(2)) Assert.True(CheckVerdict(c).Contains("7c delta", StringComparison.Ordinal), "ablation: " + CheckVerdict(c)); } // a subtype group is judged by its selector only
        finally { CheckCard.TestStoredAmountsOnly = false; }
    }

    /// <summary>611.3a, 613.4c: the same counted bonuses in play, with numbers worked out by hand (check-card takes its number from the engine's own
    /// count): three creatures, +3/+0 each; one leaves, +2/+0; an opponent's creature neither counts nor gets it.</summary>
    [MtgTest] public static void Test_E8a_CountedTeamBonus_FixedNumbers()
    {
        const string N = "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}";
        const string Team = "{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"}";
        foreach (var (toughness, both) in new[] { ("0", false), (N, true) })
        {
            var card = DslLoader.LoadFromJson(Counted("f1_fixed", N, toughness, Team)).Get("f1_fixed");
            Assert.True(card.Supported, "setup: " + card.UnsupportedReason);
            var db = new CardDatabase(CostModifierTests.Db().All.Concat(new[] { card }));
            var eng = CostModifierTests.SetupWith(db, "plateau", 2, 48190, new[] { (0, new[] { "f1_fixed", "grizzly", "grizzly" }), (1, new[] { "grizzly" }) }, Array.Empty<(int, string)>());
            int[] mine = eng.State.Battlefield.Where(x => eng.State.Objects[x].ControllerIndex == 0 && eng.State.Objects[x].DefinitionId is "grizzly").ToArray();
            int theirs = eng.State.Battlefield.First(x => eng.State.Objects[x].ControllerIndex == 1 && eng.State.Objects[x].DefinitionId == "grizzly");
            (int, int) Now(int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
            Assert.Equal((5, both ? 5 : 2), Now(mine[0]), "a 2/2 with three creatures");
            Assert.Equal((2, 2), Now(theirs), "an opponent's");
            eng.TestMoveObject(mine[1], Zone.Graveyard);
            Assert.Equal((4, both ? 4 : 2), Now(mine[0]), "with two");
            CostModifierTests.Finish(eng);
        }
    }

    /// <summary>The checker's story gate is asked of every permanent (E8a review, finding 4): a bonus for other creatures only that ignores its gate
    /// fails check-card. Ablation: the gate always open.</summary>
    [MtgTest] public static void Test_E8a_CheckCard_StoryGate_OnABonusForOthers()
    {
        string card = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText("src/MtgEngine.Tests/data/shapes/e8a-fili-the-pathfinder.json"))!.ToJsonString()
            .Replace("\"mode\":\"each\",\"types\":[\"Creature\"]", "\"mode\":\"each\",\"other\":true,\"types\":[\"Creature\"]");
        Assert.True(card.Contains("other"), "setup: a bonus for the others only");
        Assert.True(CheckVerdict(card).StartsWith("pass", StringComparison.Ordinal), CheckVerdict(card));
        EffectHooks.TestStoryGateOpen = true;
        try { Assert.True(CheckVerdict(card).Contains("gate closed", StringComparison.Ordinal), "ablation: " + CheckVerdict(card)); }
        finally { EffectHooks.TestStoryGateOpen = false; }
    }
}
