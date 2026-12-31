using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>The monarch and Crown of Gondor (725, 726; D112; ruling ENGINE-2026-12-25-monarch-sneak, row 1). [wotc 2023-06-16]. Every scenario ends with Finish: ValidateState and replay.</summary>
public static class MonarchTests
{
    internal const string Crown = "crown_of_gondor", Legend = "k_legend", Thing = "k_thing", Cheap = "k_cheap", Now = "k_now", Zap = "k_zap", Wizard = "k_wizard";
    private static readonly string[] Extra =
    {
        C(Legend, "Creature", "{1}", ",\"supertypes\":[\"Legendary\"]" + Body("Human", 2, 2)), C("k_legend2", "Creature", "{1}", ",\"supertypes\":[\"Legendary\"]" + Body("Elf", 1, 1)),
        C(Thing, "Artifact", "{1}", ",\"supertypes\":[\"Legendary\"]"),
        C(Cheap, "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"activated\",\"keywordAbility\":\"equip\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{2}\"},\"affected\":{\"of\":\"permanent\",\"controller\":\"you\"}}]"),
        C(Now, "Creature", "{0}", Body("Bird", 1, 1, ",\"keywords\":[\"flash\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"becomeMonarch\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]")),
        C(Wizard, "Creature", "{1}", Body("Wizard", 1, 1, ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"mode\":\"target\",\"of\":\"any\"}}]}]")),
        C("k_walker", "Planeswalker", "{1}", ",\"loyalty\":6"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = CombatCards.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(AuraTests.Shape("monarch-crown-of-gondor")).All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + string.Join(",", Extra) + "]}").All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(int players, (int P, string Id)[] perms, params string[] hand)
    { var eng = BoardOn(Db(), 11, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, hand); Rested(eng); return eng; }
    private static void Crowned(GameEngine eng, int p) => eng.TestFact(new MonarchEvent(0, p, null, "test"));
    private static int Id(GameEngine eng, string def, int p = 0) => eng.State.Battlefield.First(x => O(eng, x).DefinitionId == def && O(eng, x).OwnerIndex == p);
    private static int From(GameEngine eng, string def, int p = 0) => eng.State.Players[p].Hand.Concat(eng.State.Players[p].Library).First(x => O(eng, x).DefinitionId == def);
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static int Hand(GameEngine eng, int p) => eng.State.Players[p].Hand.Length;
    private static int Triggers(GameEngine eng) => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == Monarch.DefId);
    private static void With(Monarch.Ablation a, Action run, string what) { run(); Monarch.TestAblation = a; try { B1ProtectionTests.Fails(run, what); } finally { Monarch.TestAblation = 0; } }

    [MtgTest]
    public static void Test_Crown_LoadsAndSays()
        => LoadsAndSays("monarch-crown-of-gondor", "Equipped creature gets +1/+1 for each creature you control", "Whenever a legendary creature you control enters the battlefield, if there is no monarch, you become the monarch.",
            "This ability costs {3} less to activate if you're the monarch.");

    [MtgTest]
    public static void Test_Crown_Refusals()
    {
        const string eq = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}],\"costModifier\":";
        Refused(("a gate on a triggered ability's word", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"becomeMonarch\",\"target\":{\"controller\":\"opponent\",\"of\":\"player\"}}]}"),
            ("noMonarch with a field", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"interveningIf\":{\"condition\":\"noMonarch\",\"atLeast\":1},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}"),
            ("noMonarch as a while", "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"self\":true},\"duration\":\"whileSourceRemains\",\"while\":{\"condition\":\"noMonarch\"},\"power\":1,\"toughness\":1}"),
            ("the gate on another ability", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}],\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}],\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":true}}"));
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (what, mod) in new[] { ("no gate", "{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{3}\"}}"), ("gate false", "{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":false}"), ("more", "{\"direction\":\"increase\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":true}"),
            ("a colour", "{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{W}\"},\"ifMonarch\":true}"), ("a turn too", "{\"direction\":\"reduce\",\"turn\":\"casterTurn\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":true}") })
        {
            string card = C("k_miss", "Artifact", "{1}", ",\"subtypes\":[\"Equipment\"],\"abilities\":[" + eq + mod + "}]"); bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, "0.47").Supported;
            Assert.True(!loads && !says, $"{what}: loader {loads}, oracle {says}");
        }
        string granted = C("k_grant", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]},\"duration\":\"whileSourceRemains\",\"ability\":" + eq + "{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":true}}}]");
        Assert.True(!DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + granted + "]}").All.First().Supported && !oracle.Check(granted, "0.47").Supported, "a granted one");
    }

    /// <summary>Each word of 0.3.77 is there from v0.47: the loader and the oracle take it, and both refuse it under v0.46, which is frozen as 0.3.76 shipped it.</summary>
    [MtgTest]
    public static void Test_NewWords_From047()
    {
        const string you = "\"target\":{\"controller\":\"you\",\"of\":\"player\"}", enters = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},", small = "{\"types\":[\"Creature\"],\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":1}]}",
            draw = "\"effects\":[{\"node\":\"draw\",\"count\":1," + you + "}]}", rest = "\"players\":\"you\",\"spells\":{\"of\":\"spell\",", always = "},\"duration\":\"whileSourceRemains\"";
        string On(string ability) => C("k_word", "Creature", "{1}", Body("Dwarf", 2, 2, ",\"abilities\":[" + ability + "]")); var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        foreach (var (what, card) in new[] { ("becomeMonarch", On(enters + "\"effects\":[{\"node\":\"becomeMonarch\"," + you + "}]}")), ("noMonarch", On(enters + "\"interveningIf\":{\"condition\":\"noMonarch\"}," + draw)),
            ("ifMonarch", C("k_word", "Artifact", "{1}", ",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}],\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{3}\"},\"ifMonarch\":true}}]")),
            ("castFromGraveyard", On("{\"kind\":\"static\",\"static\":\"castFromGraveyard\"," + rest + "\"types\":[\"Creature\"]" + always + ",\"during\":\"yourTurn\",\"withCounter\":\"finality\"}")),
            ("stats in anyOf", On("{\"kind\":\"static\",\"static\":\"seeTopCard\",\"players\":\"you\",\"duration\":\"whileSourceRemains\"},{\"kind\":\"static\",\"static\":\"castFromTop\"," + rest + "\"anyOf\":[" + small + ",{\"types\":[\"Artifact\"]}]" + always + "}")),
            ("sneak", C("k_word", "Creature", "{1}", ",\"sneak\":\"{W}\"" + Body("Dwarf", 2, 2))) })
            foreach (var (v, good) in new[] { ("0.47", true), ("0.46", false) })
            {
                var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(); var o = oracle.Check(card, v);
                if (d.Supported != good || o.Supported != good) wrong.Add($"{what} under {v}: loader {d.Supported} ({d.UnsupportedReason}), oracle {o.Supported} ({o.Cause})");
            }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>726.1, 603.4: a legendary creature, itself, a token; not another legendary permanent, a plain creature or an opponent's; two at once make two triggers and the second does nothing.</summary>
    [MtgTest]
    public static void Test_Crown_LegendaryCreatureEnters()
    {
        foreach (var (def, p, crown) in new[] { (Legend, 0, true), (Bear, 0, false), (Thing, 0, false), (Legend, 1, false) })
        {
            var eng = Game(2, new[] { (0, Crown), (0, "z_wall") }, Legend, Bear, Thing); if (p == 1) { eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, def, 1, 1, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "test", null)); }
            else eng.TestMoveObject(From(eng, def), Zone.Battlefield);
            Settle(eng); Assert.Equal(crown ? 0 : null, eng.State.Monarch, def + p); Assert.Equal(crown ? 0 : null, eng.ViewFor(1).Monarch, "public"); Finish(eng);
        }
        var two = Game(2, new[] { (0, Crown) }, Legend, "k_legend2"); two.TestMoveTogetherTo(Zone.Battlefield, From(two, Legend), From(two, "k_legend2")); Settle(two);
        Assert.Equal(2, two.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == Crown), "two triggers"); Assert.Equal(1, two.Log.OfType<MonarchEvent>().Count(), "once"); Finish(two);
    }

    /// <summary>603.4: checked as it triggers, and again as it resolves. Ablation: the second check is left out.</summary>
    [MtgTest]
    public static void Test_Crown_MonarchInResponse()
    {
        void Run()
        {
            var had = Game(2, new[] { (0, Crown) }, Legend); Crowned(had, 1); had.TestMoveObject(From(had, Legend), Zone.Battlefield); Settle(had); Assert.True(had.State.Monarch == 1 && !had.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == Crown), "it doesn't trigger");
            var eng = Game(2, new[] { (0, Crown) }, Legend); eng.TestMoveObject(From(eng, Legend), Zone.Battlefield); OnStack(eng, Crown); eng.TestFact(new MonarchEvent(0, 1, null, "in response")); Settle(eng); Assert.Equal(1, eng.State.Monarch, "the second check"); Finish(eng);
        }
        Run(); GameEngine.TestTriggerConditionNoRecheck = true; try { B1ProtectionTests.Fails(Run, "no second check of \"no monarch\""); } finally { GameEngine.TestTriggerConditionNoRecheck = false; }
    }

    /// <summary>726.2: the draw at the monarch's own end step only; if the crown moves in response, the first monarch draws.</summary>
    [MtgTest]
    public static void Test_Monarch_Draws()
    {
        var eng = Game(3, new[] { (0, "z_wall") }); Crowned(eng, 1); int turn = eng.State.TurnNumber; At(eng, TurnStep.End, turn); Assert.Equal(0, Triggers(eng), "not at another's end step");
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.End && e.Pending is PriorityActionRequest); Assert.True(eng.State.Stack.Length == 1 && eng.State.Stack[0] is { ControllerIndex: 1, DefinitionId: Monarch.DefId }, "on the stack, theirs");
        var view = eng.ViewFor(0).Stack[0]; Assert.True(view.SourceObjectId == null, "no source"); Assert.Equal($"{eng.State.Players[1].Name}'s end step began. At the beginning of the monarch's end step, that player draws a card.", view.Description);
        int h1 = Hand(eng, 1), h2 = Hand(eng, 2); eng.TestFact(new MonarchEvent(0, 2, null, "in response")); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending != null);
        Assert.True(Hand(eng, 1) == h1 + 1 && Hand(eng, 2) == h2, "the first monarch draws"); Finish(eng);
    }

    /// <summary>726.2: each creature that deals combat damage to the monarch, in each damage step; not other damage, not damage to their planeswalker. Ablation: the old monarch stays.</summary>
    [MtgTest]
    public static void Test_Monarch_CombatDamageMovesIt()
        => With(Monarch.Ablation.NeverReplaced, () =>
        {
            foreach (var (who, n) in new[] { (new[] { Bear, "z_big" }, 2), (new[] { "z_double" }, 2), (new[] { Bear }, 1) })
            {
                var eng = Game(3, who.Select(w => (0, w)).ToArray()); Crowned(eng, 1); Attacks(eng, 0, who.Select(w => (Id(eng, w), 1)).ToArray()); var use = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = false; try { At(eng, TurnStep.Main2); } finally { TestHelpers.AutoOptionalUse = use; }
                Assert.Equal(0, eng.State.Monarch, "the attacker's controller"); int hits = who[0] == "z_double" ? 1 : n; // after the first strike the crown is theirs already
                Assert.Equal(hits, Triggers(eng), "triggers"); Assert.Equal(1, eng.Log.OfType<MonarchEvent>().Count(e => e.Reason == "726.2"), "it moves once"); Finish(eng);
            }
            var walker = Game(3, new[] { (0, Bear), (0, Wizard) }, "k_walker"); walker.TestMoveObject(From(walker, "k_walker", 1), Zone.Battlefield); Crowned(walker, 1); var q = Declares(walker, 0);
            Ok(walker.SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, ImmutableArray.Create(new AttackAssignment(Id(walker, Bear), 1) { PlaneswalkerId = Id(walker, "k_walker", 1) })))); At(walker, TurnStep.Main2);
            Assert.True(walker.State.Monarch == 1 && walker.Log.OfType<DamageDealtEvent>().Any(d => d.IsCombat && d.RecipientObjectId == Id(walker, "k_walker", 1)), "their planeswalker was hit"); PassTo(walker, 0); Ok(ActivatedAbilityTests.Act(walker, 0, Id(walker, Wizard), 0, 1)); Settle(walker);
            Assert.True(Life(walker, 1) < 20 && walker.State.Monarch == 1, "other damage"); Finish(walker);
        }, "the monarch isn't replaced");

    /// <summary>608.2h: "its controller" is read as the trigger resolves: stolen meanwhile, the thief; gone, its last controller.</summary>
    [MtgTest]
    public static void Test_Monarch_ItsControllerThen()
    {
        foreach (bool gone in new[] { false, true })
        {
            var eng = Game(4, new[] { (0, Bear) }); int b = Id(eng, Bear); Crowned(eng, 1); Attacks(eng, 0, (b, 1)); OnStack(eng, Monarch.DefId); if (gone) eng.TestMoveObject(b, Zone.Hand); else Steal(eng, b, 3); Settle(eng);
            Assert.Equal(gone ? 0 : 3, eng.State.Monarch, gone ? "last known" : "stolen"); Finish(eng);
        }
    }

    /// <summary>726.4: on their own turn the next player, on another's the active player, by leaving, losing and dying from the hit itself.</summary>
    [MtgTest]
    public static void Test_Monarch_Leaves()
    {
        var own = Game(3, new[] { (0, Bear) }); Crowned(own, 0); own.LeavePlayer(0); Settle(own); Assert.Equal(1, own.State.Monarch, "the next player"); Finish(own);
        var other = Game(3, new[] { (0, Bear) }); Crowned(other, 2); other.LeavePlayer(2); Settle(other); Assert.Equal(0, other.State.Monarch, "the active player"); Finish(other);
        var loses = Game(3, new[] { (0, Bear) }); Crowned(loses, 0); loses.TestSetLife(0, 0); Settle(loses); Assert.Equal(1, loses.State.Monarch, "lost on their turn"); Finish(loses);
        var dies = Game(4, new[] { (0, "z_big") }); Crowned(dies, 1); dies.TestSetLife(1, 5); Attacks(dies, 0, (Id(dies, "z_big"), 1)); At(dies, TurnStep.Main2);
        Assert.True(!dies.State.Players[1].IsAlive && dies.State.Monarch == 0 && !dies.Log.OfType<MonarchEvent>().Any(e => e.Reason == "726.2"), "the trigger left with them, 726.4 did it"); Finish(dies);
    }

    /// <summary>601.2f: {4}, {1} for the monarch, less with another reduction, never below {0}; and +1/+1 for each creature.</summary>
    [MtgTest]
    public static void Test_Crown_Equip()
    {
        foreach (var (monarch, cheap, pays) in new[] { (-1, false, 4), (0, false, 1), (1, false, 4), (-1, true, 2), (0, true, 0) })
        {
            var eng = Game(2, cheap ? new[] { (0, Crown), (0, Bear), (0, "z_wall"), (0, Cheap) } : new[] { (0, Crown), (0, Bear), (0, "z_wall") }); if (monarch >= 0) Crowned(eng, monarch);
            int c = Id(eng, Crown), b = Id(eng, Bear); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); int had = eng.State.Players[0].Mana.Total; Ok(ActivatedAbilityTests.Act(eng, 0, c, 0, b)); for (int i = 0; i < 5 && eng.Pending is not PriorityActionRequest; i++) TestHelpers.AutoHandleNonPriority(eng);
            Assert.Equal(pays, had - eng.State.Players[0].Mana.Total, $"monarch {monarch}, cheaper {cheap}"); Settle(eng); Assert.Equal("4/4", EffectHooks.LayeredPT(O(eng, b), eng.State, eng.Cards) is var (pw, tg) ? pw + "/" + tg : "", "two creatures"); Finish(eng);
        }
    }

    /// <summary>603.3b: their text and cause for the player who orders them: nothing on a card says it.</summary>
    [MtgTest]
    public static void Test_Monarch_OrderText()
    {
        var eng = Game(3, new[] { (0, Bear), (0, "z_big") }); Crowned(eng, 1); Attacks(eng, 0, (Id(eng, Bear), 1), (Id(eng, "z_big"), 1)); 
        LeaveForced.Until(eng, e => e.Pending is TriggerOrderRequest); var q = (TriggerOrderRequest)eng.Pending!; Assert.True(q.PlayerIndex == 1 && q.Items!.Value.All(i => i.SourceName == "The Monarch" && i.Text.StartsWith("Whenever a creature deals combat damage", StringComparison.Ordinal)), "named");
        Assert.True(q.Items!.Value.Any(i => i.Cause?.Contains(eng.Cards.Get(Bear).Name, StringComparison.Ordinal) == true), "the cause: " + string.Join("; ", q.Items!.Value.Select(i => i.Cause)));
    }
}
