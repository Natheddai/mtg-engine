// E9a (0.3.57, schema v0.40, D91): free first equip, equip at instant speed, graveyard and historic discounts, refusals.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

public static class BatchE9aTests
{
    private const string Turn = "\"while\":{\"condition\":\"turn\",\"whose\":\"you\"}";
    private static string Card(string id, string types, string extra, string cost = "{0}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]" + extra + "}";
    private static string Abilities(params string[] a) => ",\"abilities\":[" + string.Join(",", a) + "]";
    private static string Rule(string node, string rest = "\"duration\":\"whileSourceRemains\"", string players = "you") => "{\"kind\":\"static\",\"static\":\"" + node + "\",\"players\":\"" + players + "\"," + rest + "}";
    private static string Reduce(string amount) => ",\"costModifier\":{\"direction\":\"reduce\",\"amount\":" + amount + "}";
    private const string GraveCreatures = "{\"mana\":\"{1}\",\"per\":{\"of\":\"card\",\"zone\":\"graveyard\",\"controller\":\"you\",\"types\":[\"Creature\"]}}";
    private static readonly string[] Pool =
    {
        Card("e9_bear", "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2"),
        Card("e9_sword", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"]" + Abilities("{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{3}\"}]}")),
        Card("e9_free", "\"Enchantment\"", Abilities(Rule("freeFirstEquip"))),
        Card("e9_forge", "\"Enchantment\"", Abilities(Rule("equipAtInstantSpeed", "\"duration\":\"asLongAs\"," + Turn), Rule("freeFirstEquip", "\"duration\":\"asLongAs\"," + Turn))),
        Card("e9_story", "\"Enchantment\"", Abilities(Rule("freeFirstEquip", "\"duration\":\"asLongAs\",\"while\":{\"condition\":\"enduringStory\"}"))),
        Card("e9_grave", "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2" + Reduce(GraveCreatures), "{2}{W}"),
        Card("e9_historic", "\"Artifact\"", Reduce("{\"totalManaValue\":{\"of\":\"permanent\",\"controller\":\"you\",\"historic\":true}}"), "{12}"),
        Card("e9_relic", "\"Artifact\"", "", "{4}"), Card("e9_plain", "\"Enchantment\"", "", "{5}"),
    };
    private static CardDatabase Load(params string[] cards) => DslLoader.LoadFromJson("{\"schemaVersion\":\"0.40\",\"cards\":[" + string.Join(",", cards) + "]}");
    private static GameEngine Setup(ulong seed, string[] mine, params string[] spells)
    {
        var db = BatchE9aTestDb(); return CostModifierTests.SetupWith(db, "plateau", 2, seed, new[] { (0, mine) }, Array.Empty<(int, string)>(), spells);
    }
    private static CardDatabase BatchE9aTestDb() 
    {
        var all = BatchE7aTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Load(Pool).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static int One(GameEngine e, string id) => e.State.Battlefield.First(x => e.State.Objects[x].DefinitionId == id && e.State.Objects[x].ControllerIndex == 0);
    private static SubmitResult Start(GameEngine e, int sword)
    {
        var p = (PriorityActionRequest)e.Pending!;
        return e.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.ActivateAbility, sword, AbilityIndex: 0));
    }
    private static void Way(GameEngine e, string kind)
    {
        var q = e.Pending as AlternativeCostRequest ?? throw new Exception($"expected the cost question, got {e.Pending?.GetType().Name}");
        Assert.True(q.Cancelable && q.Options.Length == 2, "two ways, cancelable");
        FuzzTests.ValidateState(e);
        var r = e.SubmitDecision(new AlternativeCostResponse(q.RequestId, q.PlayerIndex, q.Options.ToList().FindIndex(o => o.Kind == kind)));
        Assert.True(r.Ok, r.Rejection?.ToString() ?? "");
    }
    private static void Target(GameEngine e, int id)
    {
        var t = (AbilityTargetsRequest)e.Pending!;
        var r = e.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, id))));
        Assert.True(r.Ok, r.Rejection?.ToString() ?? "");
    }

    /// <summary>118.9, 702.6a, INT-55: {0} for the turn's first equip only, and two permits still give one.</summary>
    [MtgTest] public static void Test_E9a_FreeFirstEquip_OncePerTurn()
    {
        var e = Setup(9901, new[] { "e9_free", "e9_forge", "e9_sword", "e9_sword", "e9_bear" });
        Assert.True(Start(e, One(e, "e9_sword")).Ok, "offered with no mana");
        var q = (AlternativeCostRequest)e.Pending!;
        int printed = q.Options.ToList().FindIndex(o => o.Kind == "printed");
        if (!q.Options[printed].Affordable) Assert.False(e.SubmitDecision(new AlternativeCostResponse(q.RequestId, 0, printed)).Ok, "an unaffordable way is refused (I15)");
        Assert.Equal(0, e.State.Players[0].EquipsThisTurn, "nothing counted before the commit");
        Way(e, "free"); Target(e, One(e, "e9_bear"));
        Assert.Equal(1, e.State.Players[0].EquipsThisTurn, "counted");
        Assert.True(e.State.Stack.Count() == 1, "on the stack, no mana asked");
        var again = Start(e, e.State.Battlefield.Last(x => e.State.Objects[x].DefinitionId == "e9_sword")); // e9_forge: instant speed, with an ability on the stack
        Assert.True(!again.Ok || e.Pending is not AlternativeCostRequest, "the second equip has no {0} choice");
        CostModifierTests.Finish(e);
    }

    /// <summary>702.195b: Kíli's condition; no enduring story, no {0}.</summary>
    [MtgTest] public static void Test_E9a_FreeFirstEquip_NeedsTheStory()
    {
        var e = Setup(9902, new[] { "e9_story", "e9_sword", "e9_bear" });
        Assert.True(!Start(e, One(e, "e9_sword")).Ok || e.Pending is not AlternativeCostRequest, "no enduring story: the printed cost only");
        CostModifierTests.Finish(e);
    }

    /// <summary>601.2f, 118.7a: {1} less per creature card in your graveyard, generic only. 700.6: historic mana values.</summary>
    [MtgTest] public static void Test_E9a_CountedReductions()
    {
        var e = Setup(9903, new[] { "e9_relic", "e9_plain", "e9_bear" });
        var st = e.State;
        ManaCost Total(string id) => Costs.SpellTotal(st, e.Cards, 0, e.Cards.Get(id), ImmutableArray<Target>.Empty);
        Assert.Equal("{2}{W}", Total("e9_grave").ToString(), "empty graveyard");
        Assert.Equal(8, Total("e9_historic").Total, "12 less the relic's 4; the enchantment and the bear are not historic");
        var bears = st.Players[0].Library.Where(x => st.Objects[x].DefinitionId == "e9_bear").Take(3).ToList();
        st = st with { Players = st.Players.SetItem(0, st.Players[0] with { Graveyard = st.Players[0].Graveyard.AddRange(bears) }) };
        Assert.Equal("{W}", Total("e9_grave").ToString(), "three creature cards: {W} stays");
        Assert.Equal(1, Costs.SpellTotal(st, e.Cards, 0, e.Cards.Get("e9_grave"), ImmutableArray<Target>.Empty, castId: bears[0]).Total, "the card being cast is not counted (601.2a)");
    }

    /// <summary>Metalcraft (611.3a), 702.6a, 702.6d: Puresteel Paladin's equip {0} beside the printed equip, only with three artifacts; the
    /// ability on the stack doesn't need them any more (113.7a).</summary>
    [MtgTest] public static void Test_E9a_Puresteel_EquipZeroWithThreeArtifacts()
    {
        var all = BatchE9aTestDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-puresteel-paladin.json"))).All) { Assert.True(d.Supported, d.UnsupportedReason ?? ""); all[d.Id] = d; }
        var db = new CardDatabase(all.Values);
        foreach (bool three in new[] { false, true })
        {
            var e = CostModifierTests.SetupWith(db, "plateau", 2, 9905, new[] { (0, new[] { "puresteel_paladin", "e9_sword", "e9_relic", three ? "e9_relic" : "e9_plain", "e9_bear" }) }, Array.Empty<(int, string)>());
            int sword = One(e, "e9_sword");
            var equips = EffectHooks.EffectiveActivated(e.State.Objects[sword], e.Cards.Get("e9_sword"), e.State, e.Cards)!;
            Assert.Equal(three ? 2 : 1, equips.Count, three ? "three artifacts: a second equip" : "two artifacts: only the printed equip");
            if (!three) { CostModifierTests.Finish(e); continue; }
            Assert.True(equips[1].Keyword == "equip" && equips[1].Costs.Mana!.IsZero, "equip {0}");
            var p = (PriorityActionRequest)e.Pending!;
            Assert.True(e.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.ActivateAbility, sword, AbilityIndex: 1)).Ok, "activated without mana");
            int bear = One(e, "e9_bear"); Target(e, bear);
            Assert.Equal(1, e.State.Players[0].EquipsThisTurn, "a granted equip counts as an equip (INT-55)");
            B2TriggerTests.ResolveOne(e); CostModifierTests.Finish(e);
            Assert.Equal(bear, EffectHooks.HostOf(e.State.Objects[sword], e.State)?.Id ?? -1, "attached");
        }
        Assert.True(Describer(db, "puresteel_paladin").Contains("have equip {0} as long as you control three or more artifacts", StringComparison.Ordinal), Describer(db, "puresteel_paladin"));
    }
    private static string Describer(CardDatabase db, string id) => string.Join(" ", Describe.Parts(db.Get(id), db).Select(x => x.Text));

    [MtgTest] public static void Test_E9a_RefusedByName()
    {
        void No(string card, string words)
        {
            string why = "";
            try { why = Load(card).All.First().UnsupportedReason ?? ""; } catch (Exception x) { why = x.Message; }
            Assert.True(why.Contains(words, StringComparison.Ordinal), $"'{words}' expected, got '{why}'");
        }
        string C(string x) => Card("e9_no", "\"Enchantment\"", x);
        No(C(Abilities(Rule("freeFirstEquip", players: "eachPlayer"))), "freeFirstEquip");
        No(C(Abilities(Rule("equipAtInstantSpeed", "\"duration\":\"asLongAs\",\"while\":{\"condition\":\"enduringStory\"}"))), "with this while");
        No(C(Abilities(Rule("equipAtInstantSpeed"))), "without a while");
        No(C(",\"alternativeCost\":{\"mana\":\"{1}\",\"if\":{\"condition\":\"controlsCommander\"}}"), "alternative cost other than {0}");
        No(C(Reduce("{\"totalManaValue\":{\"of\":\"permanent\",\"controller\":\"you\",\"historic\":false}}")), "historic");
        No(C(Abilities("{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]},\"ability\":{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]},\"duration\":\"whileSourceRemains\"}")), "granted equip on anything but Equipment");
        No(C(Reduce("{\"mana\":\"{1}\",\"per\":{\"of\":\"card\",\"zone\":\"hand\",\"controller\":\"you\"}}")), "graveyard");
    }
}
