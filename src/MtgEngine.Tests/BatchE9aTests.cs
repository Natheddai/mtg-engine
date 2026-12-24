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
    /// <summary>LeaveForced: the activator is asked how to pay for the turn's first equip; the asker leaving drops the activation, anyone else leaving re-asks.</summary>
    internal static GameEngine LeaveSetupEquip()
    {
        var e = CostModifierTests.SetupWith(BatchE9aTestDb(), "plateau", 3, 49101, new[] { (0, new[] { "e9_free", "e9_sword", "e9_bear" }) }, Array.Empty<(int, string)>(), Array.Empty<string>());
        Assert.True(Start(e, One(e, "e9_sword")).Ok && e.Pending is AlternativeCostRequest { SpellObjectId: null }, "the cost is asked");
        return e;
    }
    /// <summary>LeaveForced: the caster is asked how to pay for Flawless Maneuver.</summary>
    internal static GameEngine LeaveSetupSpell()
    {
        var e = Maneuver(49102, 3); Put(e, 0, "e9_chief", Zone.Battlefield); TestHelpers.TapAllLands(e, 0);
        var p = (PriorityActionRequest)e.Pending!;
        LeaveForced.Ok(e.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(e, 0, "flawless_maneuver"))));
        Assert.True(e.Pending is AlternativeCostRequest { SpellObjectId: not null }, "the cost is asked");
        return e;
    }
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
        No(C(Abilities(Rule("freeFirstEquip", "\"duration\":\"asLongAs\",\"while\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]}}"))), "with this while");
        No(C(",\"alternativeCost\":{\"mana\":\"{0}\",\"if\":{\"condition\":\"enduringStory\"}}"), "alternative cost other than {0}");
        // the graveyard count belongs to the card's own cost: not to "creature spells you cast cost less", not to a fixed-size static
        No(C(Abilities("{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":" + GraveCreatures + ",\"affected\":{\"of\":\"spell\",\"controller\":\"you\"}}")), "graveyard");
    }

    /// <summary>702.6a: equip written out as an activated ability is refused from v0.40 (it would not count as an equip); an older file loads
    /// (I13), and so does the same attach at instant speed, which is not equip.</summary>
    [MtgTest] public static void Test_E9a_WrittenOutEquip_Refused()
    {
        string Blade(string to, string timing = ",\"timing\":\"sorcery\"") => Card("t", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"]" + Abilities(
            "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]" + timing + ",\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":" + to + "}]}"));
        const string Whole = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}";
        CostModifierTests.Rejected(Blade(Whole), RejectionCauses.Unimplemented, "use the keyword equip", "0.40");
        string granted = Card("t", "\"Enchantment\"", Abilities("{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]},\"ability\":"
            + JsonDocument.Parse(Blade(Whole)).RootElement.GetProperty("abilities")[0].GetRawText() + ",\"duration\":\"whileSourceRemains\"}"));
        var g = CostModifierTests.Load(granted, "0.40"); Assert.False(g.Supported, "granted, too"); CostModifierTests.OracleAgrees(granted, "0.40", g);
        foreach (var (card, v) in new[] { (Blade(Whole), "0.39"), (Blade(Whole, ""), "0.40") })
        {
            var d = CostModifierTests.Load(card, v); Assert.True(d.Supported, v + ": " + d.UnsupportedReason); CostModifierTests.OracleAgrees(card, v, d);
        }
    }

    /// <summary>607.2d (Herald's Horn): a chosen type is refused on a card that never chooses one, at every schema version.</summary>
    [MtgTest] public static void Test_E9a_ChosenTypeNeedsAChoice()
    {
        string Horn(params int[] keep)
        {
            var c = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e8b-heralds-horn.json")))!["cards"]![0]!;
            var a = c["abilities"]!.AsArray(); for (int i = a.Count - 1; i >= 0; i--) if (!keep.Contains(i)) a.RemoveAt(i);
            c["id"] = "t"; return c.ToJsonString();
        }
        foreach (var v in new[] { "0.39", "0.40" })
        {
            var d = CostModifierTests.Load(Horn(0, 1, 2), v); Assert.True(d.Supported, "the real Horn: " + d.UnsupportedReason); CostModifierTests.OracleAgrees(Horn(0, 1, 2), v, d);
            CostModifierTests.Rejected(Horn(1, 2), RejectionCauses.Constraint, "never chooses a creatureType", v);
            CostModifierTests.Rejected(Horn(2), RejectionCauses.Constraint, "never chooses a creatureType", v); // the look alone
        }
        foreach (var v in new[] { "0.27", "0.35", "0.40" })
        {
            CostModifierTests.Rejected(Horn(1), RejectionCauses.Constraint, "never chooses a creatureType", v); // its reduction alone
            CostModifierTests.Rejected(Horn(0, 1).Replace("\"choose\":\"creatureType\"", "\"choose\":\"color\""), RejectionCauses.Constraint, "never chooses a creatureType", v); // a choice of the wrong kind
        }
    }

    // ------------------------------------------------------------------ row 2: equip at instant speed (702.6a, 602.5d, 117.1b)
    private static bool Turn_(GameEngine e, int active, TurnStep step) => e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.ActivePlayer == active && e.State.Step == step && e.State.Stack.IsEmpty;
    [MtgTest] public static void Test_E9a_InstantEquip_YourTurnOnly()
    {
        foreach (bool forge in new[] { true, false })
        {
            var e = Setup(9906, new[] { forge ? "e9_forge" : "e9_free", "e9_sword", "e9_bear" });
            int sword = One(e, "e9_sword"), bear = One(e, "e9_bear"), turn = e.State.TurnNumber;
            foreach (var step in new[] { TurnStep.Upkeep, TurnStep.Main1 }) // an opponent's turn
            {
                LeaveForced.Until(e, x => x.State.TurnNumber > turn && Turn_(x, 1, step));
                Assert.False(Start(e, sword).Ok, $"refused on an opponent's turn ({step})");
            }
            LeaveForced.Until(e, x => Turn_(x, 0, TurnStep.Upkeep));
            if (!forge) { Assert.False(Start(e, sword).Ok, "without the permission: sorcery timing only, though the {0} is offered"); CostModifierTests.Finish(e); continue; }
            Assert.True(Start(e, sword).Ok, "in your upkeep"); Way(e, "free"); Target(e, bear);
            B2TriggerTests.ResolveOne(e);
            Assert.Equal(bear, EffectHooks.HostOf(e.State.Objects[sword], e.State)?.Id ?? -1, "attached in the upkeep");
            CostModifierTests.Finish(e);
        }
    }
    [MtgTest] public static void Test_E9a_InstantEquip_Ablation()
    {
        bool failed = false; GameEngine.TestNoInstantEquip = true;
        try { Test_E9a_InstantEquip_YourTurnOnly(); } catch { failed = true; } finally { GameEngine.TestNoInstantEquip = false; }
        Assert.True(failed, "the test must fail without the permission");
        failed = false; GameEngine.TestFreeEquipEveryTime = true;
        try { Test_E9a_FreeFirstEquip_OncePerTurn(); } catch { failed = true; } finally { GameEngine.TestFreeEquipEveryTime = false; }
        Assert.True(failed, "the test must fail when every equip is free");
    }

    // ------------------------------------------------------------------ row 4: Flawless Maneuver (118.9, 601.2b, 903.3d)
    /// <summary>A command-zone game: player 0 in its first main phase after turn 6, no mana in the pool, the spell in hand, bears out.</summary>
    private static GameEngine Maneuver(ulong seed, int players = 2)
    {
        var all = BatchE9aTestDb().All.Concat(CostModifierTests.Db().All.Where(d => d.Id is "sphere_of_resistance" or "c_thief")).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-flawless-maneuver.json"))).All
            .Concat(Load(Card("e9_chief", "\"Creature\"", ",\"supertypes\":[\"Legendary\"],\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2")).All)) { Assert.True(d.Supported, d.UnsupportedReason ?? ""); all[d.Id] = d; }
        List<string> Deck() => TestHelpers.Deck(("plains", 20), ("flawless_maneuver", 4), ("e9_bear", 8), ("sphere_of_resistance", 3), ("c_thief", 3));
        var e = GameEngine.NewGame(new NewGameOptions { PlayerCount = players, Seed = seed, Cards = new CardDatabase(all.Values), Decklists = Enumerable.Range(0, players).Select(_ => Deck()).ToList(), CommandZone = Enumerable.Range(0, players).Select(_ => new List<string> { "e9_chief" }).ToList() });
        TestHelpers.KeepAllMulligans(e);
        LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true) && x.State.TurnNumber > 6);
        foreach (int p in new[] { 0, 1 }) Put(e, p, "e9_bear", Zone.Battlefield);
        if (TestHelpers.HandCardOf(e, 0, "flawless_maneuver") < 0) Put(e, 0, "flawless_maneuver", Zone.Hand);
        return e;
    }
    private static int Put(GameEngine e, int owner, string id, Zone to)
    {
        e.TestMoveObject(e.State.Objects.Values.Where(o => o.OwnerIndex == owner && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Command).Min(o => o.Id), to);
        return e.State.Objects.Values.Where(o => o.OwnerIndex == owner && o.DefinitionId == id && o.Zone == to).Max(o => o.Id);
    }
    private static bool CastIt(GameEngine e)
    {
        var p = (PriorityActionRequest)e.Pending!; Assert.Equal(0, p.PlayerIndex, "player 0 acts");
        return e.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(e, 0, "flawless_maneuver"))).Ok;
    }
    private static bool Hard(GameEngine e, int id) => EffectHooks.HasKeyword(e.State.Objects[id], "indestructible", e.State, e.Cards);
    private static void PayIfAsked(GameEngine e, string cost)
    {
        if (e.Pending is not ManaPaymentRequest m) { Assert.Equal("{0}", cost, "no payment asked"); return; }
        Assert.Equal(ManaCost.Parse(cost), m.Cost, "the cost asked");
        Assert.True(e.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)).Ok, "paid");
    }

    [MtgTest] public static void Test_E9a_FlawlessManeuver_FreeWithACommander()
    {
        var e = Maneuver(9907);
        Assert.False(CastIt(e), "no mana and the commander in the command zone: no");
        Put(e, 0, "e9_chief", Zone.Battlefield);
        Assert.True(CastIt(e), "with a commander, without mana");
        var q = (AlternativeCostRequest)e.Pending!;
        Assert.False(q.Options.First(o => o.Kind == "printed").Affordable, "{2}{W} can't be paid");
        Way(e, "free"); PayIfAsked(e, "{0}");
        Assert.Equal(1, e.State.Stack.Count(), "on the stack");
        TestHelpers.ResolveAll(e);
        var mine = e.State.Battlefield.Where(x => e.State.Objects[x].OwnerIndex == 0 && e.State.Objects[x].DefinitionId is "e9_bear" or "e9_chief").ToList();
        Assert.True(mine.Count >= 2 && mine.All(x => Hard(e, x)), "my creatures are indestructible");
        Assert.False(e.State.Battlefield.Any(x => e.State.Objects[x].OwnerIndex == 1 && Hard(e, x)), "theirs are not");
        Assert.False(Hard(e, Put(e, 0, "e9_bear", Zone.Battlefield)), "one that enters later is not (611.2c)");
        int turn = e.State.TurnNumber; LeaveForced.Until(e, x => x.State.TurnNumber > turn && x.Pending is PriorityActionRequest);
        Assert.False(e.State.Battlefield.Any(x => Hard(e, x)), "until end of turn"); CostModifierTests.Finish(e);
    }

    /// <summary>The printed cost stays a choice (118.9), and an increase applies to the {0} too (118.9d, 601.2f).</summary>
    [MtgTest] public static void Test_E9a_FlawlessManeuver_PrintedCostAndTax()
    {
        var e = Maneuver(9908); Put(e, 0, "e9_chief", Zone.Battlefield); for (int i = 0; i < 3; i++) Put(e, 0, "plains", Zone.Battlefield);
        TestHelpers.PlayLandThenTapAll(e, 0); int had = e.State.Players[0].Mana.Total; Assert.True(had >= 3, "setup: three lands");
        Assert.True(CastIt(e), "cast"); Way(e, "printed"); PayIfAsked(e, "{2}{W}");
        Assert.Equal(had - 3, e.State.Players[0].Mana.Total, "{2}{W} paid"); TestHelpers.ResolveAll(e); CostModifierTests.Finish(e);

        e = Maneuver(9909); Put(e, 0, "e9_chief", Zone.Battlefield); Put(e, 1, "sphere_of_resistance", Zone.Battlefield);
        Assert.False(CastIt(e), "{0} and {1} more, with no land: no"); Put(e, 0, "plains", Zone.Battlefield);
        TestHelpers.PlayLandThenTapAll(e, 0); had = e.State.Players[0].Mana.Total;
        Assert.True(CastIt(e), "with mana"); Way(e, "free"); PayIfAsked(e, "{1}");
        Assert.Equal(had - 1, e.State.Players[0].Mana.Total, "{1} paid"); TestHelpers.ResolveAll(e); CostModifierTests.Finish(e);
    }

    /// <summary>903.3d: "a commander" is any commander you control, an opponent's too; theirs under their control is not enough.</summary>
    [MtgTest] public static void Test_E9a_FlawlessManeuver_AnyCommanderYouControl()
    {
        var e = Maneuver(9910); Put(e, 1, "e9_chief", Zone.Battlefield);
        Assert.False(CastIt(e), "the opponent controls it");
        Put(e, 0, "c_thief", Zone.Battlefield); // you control all creatures
        Assert.True(CastIt(e), "now you do"); Way(e, "free"); PayIfAsked(e, "{0}"); TestHelpers.ResolveAll(e); CostModifierTests.Finish(e);
    }

    /// <summary>The published checker really triggers Kíli's draw, and sees that a second Dwarf in the same turn draws nothing.</summary>
    [MtgTest] public static void Test_E9a_Checker_DrivesTheDraw()
    {
        (string Outcome, string Reason) Run(string f)
        {
            using var doc = JsonDocument.Parse(CheckCard.RunJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/" + f + ".json"))));
            var r = doc.RootElement.GetProperty("results")[0]; return (r.GetProperty("outcome").GetString()!, r.ToString());
        }
        foreach (var (f, words) in new[] { ("e9a-kili", "driven by a blank Dwarf entering twice, cards drawn counted") })
        {
            var (o, r) = Run(f); Assert.Equal("pass", o, r); Assert.True(r.Contains(words, StringComparison.Ordinal), r);
        }
        GameEngine.TestTriggerLimitIgnored = true;
        try { Assert.Equal("fail", Run("e9a-kili").Outcome, "without the limit the checker must fail"); } finally { GameEngine.TestTriggerLimitIgnored = false; }
    }
    // ------------------------------------------------------------------ carried from the E9a review (notes/e9b-carried-from-e9a.md); the five below are the reviewer's own
    private static GameEngine ProbeSetup(ulong seed, params string[] mine)
    {
        var all = BatchE9aTestDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var f in new[] { "puresteel-paladin", "excalibur", "bruenor", "kili" }) foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-" + f + ".json"))).All) all[d.Id] = d;
        foreach (var d in Load(Card("p_leg", "\"Creature\"", ",\"supertypes\":[\"Legendary\"],\"power\":2,\"toughness\":2"), Card("p_eq", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"]" + Abilities("{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}"))).All) all[d.Id] = d;
        return CostModifierTests.SetupWith(new CardDatabase(all.Values), "plateau", 2, seed, new[] { (0, mine) }, Array.Empty<(int, string)>());
    }
    private static int Pow(GameEngine e, int id) => EffectHooks.FullPower(e.State.Objects[id], e.State, e.Cards);
    private static void Pay(GameEngine e) { if (e.Pending is ManaPaymentRequest m) Assert.True(e.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)).Ok, "paid"); }
    // INT-55: an equip before the permanent arrives uses up the turn's first; next turn it is offered again
    [MtgTest] public static void Test_E9a_LateArrival_And_Reset()
    {
        var e = ProbeSetup(9951, "p_eq", "p_eq", "e9_bear", "e9_free"); int fr = One(e, "e9_free"); e.TestMoveObject(fr, Zone.Hand);
        var eq = e.State.Battlefield.Where(x => e.State.Objects[x].DefinitionId == "p_eq").ToList();
        Assert.True(Start(e, eq[0]).Ok, "first"); Target(e, One(e, "e9_bear")); Pay(e); B2TriggerTests.ResolveOne(e);
        Assert.Equal(1, e.State.Players[0].EquipsThisTurn, "one");
        e.TestMoveObject(e.State.Objects.Values.First(o => o.DefinitionId == "e9_free" && o.Zone == Zone.Hand).Id, Zone.Battlefield);
        Assert.True(Start(e, eq[1]).Ok, "second"); Assert.True(e.Pending is AbilityTargetsRequest, "no free choice after late arrival: " + e.Pending?.GetType().Name);
        Target(e, One(e, "e9_bear")); Pay(e); B2TriggerTests.ResolveOne(e);
        int turn = e.State.TurnNumber; LeaveForced.Until(e, x => x.State.TurnNumber > turn && Turn_(x, 0, TurnStep.Main1));
        Assert.Equal(0, e.State.Players[0].EquipsThisTurn, "reset"); Assert.True(Start(e, eq[0]).Ok, "next turn"); Assert.True(e.Pending is AlternativeCostRequest, "offered again"); CostModifierTests.Finish(e);
    }
    [MtgTest] public static void Test_E9a_PrintedUsesItUp()
    {
        var e = ProbeSetup(9952, "p_eq", "p_eq", "e9_bear", "e9_free");
        var eq = e.State.Battlefield.Where(x => e.State.Objects[x].DefinitionId == "p_eq").ToList();
        Assert.True(Start(e, eq[0]).Ok, "first"); Way(e, "printed"); Target(e, One(e, "e9_bear")); Pay(e); B2TriggerTests.ResolveOne(e);
        Assert.True(Start(e, eq[1]).Ok, "second"); Assert.True(e.Pending is AbilityTargetsRequest, "used up: " + e.Pending?.GetType().Name); CostModifierTests.Finish(e);
    }
    [MtgTest] public static void Test_E9a_MetalcraftLost()
    {
        var e = ProbeSetup(9953, "puresteel_paladin", "e9_sword", "e9_relic", "e9_relic", "e9_bear"); int sword = One(e, "e9_sword"), bear = One(e, "e9_bear");
        var p = (PriorityActionRequest)e.Pending!; Assert.True(e.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.ActivateAbility, sword, AbilityIndex: 1)).Ok, "act"); Target(e, bear);
        e.TestMoveObject(One(e, "e9_relic"), Zone.Graveyard); e.TestMoveObject(One(e, "puresteel_paladin"), Zone.Graveyard);
        B2TriggerTests.ResolveOne(e); Assert.Equal(bear, EffectHooks.HostOf(e.State.Objects[sword], e.State)?.Id ?? -1, "still attaches"); CostModifierTests.Finish(e);
    }
    [MtgTest] public static void Test_E9a_InstantEquip_SpellOnStack()
    {
        var e = ProbeSetup(9954, "e9_forge", "p_eq", "p_eq", "e9_bear"); var eq = e.State.Battlefield.Where(x => e.State.Objects[x].DefinitionId == "p_eq").ToList();
        Assert.True(Start(e, eq[0]).Ok, "first"); Way(e, "free"); Target(e, One(e, "e9_bear")); Pay(e); Assert.False(e.State.Stack.IsEmpty, "stack");
        Assert.True(Start(e, eq[1]).Ok, "second with a non-empty stack"); Target(e, One(e, "e9_bear")); Pay(e); Assert.Equal(2, e.State.Stack.Count(), "two"); CostModifierTests.Finish(e);
    }
    [MtgTest] public static void Test_E9a_ExcaliburAndBruenor()
    {
        var e = ProbeSetup(9955, "excalibur_sword_of_eden", "e9_bear", "p_leg", "bruenor_battlehammer"); int x1 = One(e, "excalibur_sword_of_eden"), bear = One(e, "e9_bear"), leg = One(e, "p_leg");
        Assert.True(Start(e, x1).Ok, "equip"); Way(e, "free"); var t = (AbilityTargetsRequest)e.Pending!;
        Assert.False(e.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))).Ok, "a nonlegendary creature is refused");
        Assert.False(e.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, x1)))).Ok, "a legendary noncreature is refused");
        Target(e, leg); Pay(e); B2TriggerTests.ResolveOne(e);
        Assert.Equal(14, Pow(e, leg), "2 + 10 + Bruenor's 2"); Assert.Equal(2, Pow(e, bear), "no Equipment, no bonus"); CostModifierTests.Finish(e);
    }
    /// <summary>T6 (602.5d): Forge Anew lifts the timing of equip abilities only; another "activate only as a sorcery" ability stays refused in the upkeep.</summary>
    [MtgTest] public static void Test_E9a_InstantEquip_OtherSorceryAbilityStaysRefused()
    {
        var all = BatchE9aTestDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Load(Card("e9_slow", "\"Artifact\"", Abilities("{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"timing\":\"sorcery\",\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"))).All)
        { Assert.True(d.Supported, d.UnsupportedReason ?? ""); all[d.Id] = d; }
        var e = CostModifierTests.SetupWith(new CardDatabase(all.Values), "plateau", 2, 9956, new[] { (0, new[] { "e9_forge", "e9_slow", "e9_sword", "e9_bear" }) }, Array.Empty<(int, string)>());
        int slow = One(e, "e9_slow"), turn = e.State.TurnNumber;
        LeaveForced.Until(e, x => x.State.TurnNumber > turn && Turn_(x, 0, TurnStep.Upkeep));
        Assert.False(Start(e, slow).Ok, "a sorcery-speed ability that isn't equip is refused in the upkeep");
        Assert.True(Start(e, One(e, "e9_sword")).Ok, "equip is allowed in the same upkeep"); Way(e, "free"); Target(e, One(e, "e9_bear")); B2TriggerTests.ResolveOne(e);
        LeaveForced.Until(e, x => Turn_(x, 0, TurnStep.Main1));
        Assert.True(Start(e, slow).Ok, "allowed in the main phase"); Pay(e); CostModifierTests.Finish(e);
    }
    /// <summary>601.2f, 601.2h: Cyan itself cast from hand with three creature cards in the graveyard: {3}{W} is asked and paid, not {6}{W}.</summary>
    [MtgTest] public static void Test_E9a_Cyan_RealCastAtItsReducedCost()
    {
        var all = BatchE9aTestDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-cyan.json"))).All) all[d.Id] = d;
        var e = CostModifierTests.SetupWith(new CardDatabase(all.Values), "plains", 2, 9957, new[] { (0, new[] { "e9_bear", "e9_bear", "e9_bear" }) }, Array.Empty<(int, string)>(), "cyan_vengeful_samurai");
        TestHelpers.DrawUntilHas(e, 0, "cyan_vengeful_samurai");
        foreach (int b in e.State.Battlefield.Where(x => e.State.Objects[x].DefinitionId == "e9_bear" && e.State.Objects[x].OwnerIndex == 0).Take(3).ToArray()) e.TestMoveObject(b, Zone.Graveyard);
        LeaveForced.Until(e, x => Turn_(x, 0, TurnStep.Main1));
        foreach (int l in e.State.Objects.Values.Where(o => o.OwnerIndex == 0 && o.DefinitionId == "plains" && o.Zone == Zone.Library).Select(o => o.Id).OrderBy(x => x).Take(2).ToArray()) e.TestMoveObject(l, Zone.Battlefield);
        TestHelpers.TapAllLands(e, 0);
        int grave = e.State.Players[0].Graveyard.Count(x => e.Cards.Get(e.State.Objects[x].DefinitionId).IsCreature), before = e.State.Players[0].Mana.Total;
        Assert.True(grave >= 3 && before >= 4, $"setup: {grave} creature cards, {before} mana");
        var p = (PriorityActionRequest)e.Pending!;
        Assert.True(e.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(e, 0, "cyan_vengeful_samurai"))).Ok, "cast");
        int due = Math.Max(1, 7 - grave);
        Assert.Equal(due, ((ManaPaymentRequest)e.Pending!).Cost.Total, "{1} less for each creature card"); Pay(e);
        Assert.Equal(before - due, e.State.Players[0].Mana.Total, "paid"); B2TriggerTests.ResolveOne(e);
        Assert.True(One(e, "cyan_vengeful_samurai") > 0, "on the battlefield"); CostModifierTests.Finish(e);
    }
}
