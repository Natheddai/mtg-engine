using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.39 (ruling ENGINE-2026-12-12-72e517c-card-text, review ENGINE-2026-12-12-191d33b, D74; walkthrough
/// 2026-12-12-card-text-and-search-names §9): the exact text of a few deck cards, the menu sentence of every activated ability
/// (printed and granted, `AvailableAction.Sentence`), `CardFactsView.Abilities`, the sentence of an `AbilityTargetsRequest` and a
/// stack item's description. Display sentences are never serialized; the logged `Description` keeps its 0.3.38 text.</summary>
public static class CardTextTests
{
    private static CardDatabase Decks() => CardTextCoverageTests.Db();

    /// <summary>A test-only card (none in the decks has this shape): a hand ability with a target. Kept out of BCards, whose cards
    /// the fuzz pools, so the fuzz digest stays as it was.</summary>
    private const string Channeler = "{\"id\":\"zorvax_channeler\",\"oracleId\":\"zorvax_channeler\",\"name\":\"Zorvax Channeler\",\"manaCost\":\"{3}{R}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,"
        + "\"abilities\":[{\"kind\":\"activated\",\"zone\":\"hand\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}{R}\"},{\"cost\":\"discard\",\"selector\":{\"self\":true}}],"
        + "\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"mode\":\"target\",\"of\":\"any\"}}]}]}";

    private const string SunbladeText = "Sunblade Samurai {4}{W} — Enchantment Creature — Human Samurai\nVigilance.\n"
        + "From your hand — {2}, Discard Sunblade Samurai: Search your library for a basic Plains card, reveal it, put it into your hand, then shuffle. You gain two life.";
    internal const string SunbladeChannel = "From your hand — {2}, Discard Sunblade Samurai: Search your library for a basic Plains card, reveal it, put it into your hand, then shuffle. You gain two life.";

    [MtgTest]
    public static void Test_CardText_Sunblade_TextAndFacts()
    {
        var db = Decks();
        Assert.Equal(SunbladeText, Describe.Card(db.Get("sunblade_samurai"), db), "Sunblade Samurai's text, Channel line included");
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 39101, Cards = db,
            Decklists = new List<List<string>> { TestHelpers.Deck(("plains", 30), ("sunblade_samurai", 10)), TestHelpers.Deck(("forest", 40)) } });
        var facts = eng.Seat(0).CardFacts("sunblade_samurai");
        Assert.NotNull(facts, "own decklist");
        Assert.Equal(SunbladeText, facts!.Text, "CardFacts.Text");
        Assert.Equal(1, facts.Abilities.Length, "one printed activated ability");
        Assert.Equal(SunbladeChannel, facts.Abilities[0], "CardFacts.Abilities[0]");
        Assert.Null(eng.Seat(1).CardFacts("sunblade_samurai"), "not in seat 1's decklist and not visible");
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
    }

    [MtgTest]
    public static void Test_CardText_Wrench_SolRing_CommandTower()
    {
        var db = Decks();
        Assert.Equal("Wrench {W} — Artifact — Clue Equipment\nEquipped creature gets +1/+1.\nEquipped creature has vigilance.\n"
            + "Equipped creature has \"{3}, {T}: Tap target creature.\"\n{2}, Sacrifice Wrench: Draw a card.\n"
            + "Equip {2}: Attach Wrench to target creature you control. Activate only as a sorcery.", Describe.Card(db.Get("wrench"), db), "Wrench");
        Assert.Equal("Sol Ring {1} — Artifact\n{T}: Add {C}{C}.", Describe.Card(db.Get("sol_ring"), db), "Sol Ring");
        Assert.Equal("Command Tower — Land\n{T}: Add one mana of any color in your commander's color identity.", Describe.Card(db.Get("command_tower"), db), "Command Tower");
        var wrench = db.Get("wrench");
        Assert.Equal("{2}, Sacrifice Wrench: Draw a card.|Equip {2}: Attach Wrench to target creature you control. Activate only as a sorcery.",
            string.Join("|", wrench.Activated!.Select(a => Describe.ActivatedSentence(wrench, a, db))), "Wrench's menu sentences");
    }

    [MtgTest]
    public static void Test_CardText_HandAbilityWithATarget()
    {
        var def = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.27\",\"cards\":[" + Channeler + "]}").All.Single();
        Assert.True(def.Supported, "setup: " + def.UnsupportedReason);
        var db = new CardDatabase(TestHelpers.Cards().All.Append(def));
        Assert.Equal("From your hand — {1}{R}, Discard Zorvax Channeler: Zorvax Channeler deals two damage to any target.",
            Describe.ActivatedSentence(def, def.Activated![0], db), "the hand ability with a target");
    }

    /// <summary>Wrench's granted "{3}, {T}: Tap target creature." (the B1 test Wrench: {1}): the menu sentence on the equipped
    /// creature, the target request's sentence beside its logged Description, and the stack item's description.</summary>
    [MtgTest]
    public static void Test_CardText_GrantedAbility_MenuTargetAndStack()
    {
        var eng = CostModifierTests.SetupWith(B1GrantTests.Db(), "plateau", 2, 36203, new[] { (0, new[] { "b1_bear", "b1_wrench" }), (1, new[] { "b1_blackbear" }) }, Array.Empty<(int, string)>());
        int bear = B1ProtectionTests.One(eng, "b1_bear"), wrench = B1ProtectionTests.One(eng, "b1_wrench"), theirs = B1ProtectionTests.One(eng, "b1_blackbear", 1);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, wrench, 1, bear), "equip");
        TestHelpers.ResolveAll(eng);
        var pr = ActivatedAbilityTests.Prio(eng, 0);
        var granted = pr.Available.Single(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == bear);
        const string tap = "{1}, {T}: Tap target creature.";
        Assert.Equal(tap, granted.Sentence, "the granted ability's menu sentence");
        foreach (var a in pr.Available.Where(a => a.Type == PriorityActionType.ActivateAbility))
            Assert.False(string.IsNullOrEmpty(a.Sentence), $"every ActivateAbility entry has a sentence ({a.DefinitionId} {a.AbilityIndex})");
        var wrenchDef = eng.Cards.Get("b1_wrench");
        Assert.Equal(Describe.ActivatedSentence(wrenchDef, wrenchDef.Activated![0], eng.Cards),
            pr.Available.Single(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == wrench && a.AbilityIndex == 0).Sentence, "printed entry");
        ActivatedAbilityTests.Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, bear, granted.AbilityIndex)), "activate");
        TestHelpers.AutoHandleNonPriority(eng);
        var t = (AbilityTargetsRequest)eng.Pending!;
        Assert.Equal("Choose the target for b1_bear: " + tap, t.Sentence, "the target request's sentence");
        Assert.True(t.Description.StartsWith("Choose the target for b1_bear: ") && t.Description != t.Sentence, "the logged Description keeps its 0.3.38 text: " + t.Description);
        var o = t.Options.First(x => x.Id == theirs);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(o.Type, o.Id)))), "target");
        for (int i = 0; i < 5 && eng.Pending is not PriorityActionRequest; i++)
        {
            switch (eng.Pending)
            {
                case AbilityManaPaymentRequest m: ActivatedAbilityTests.Must(eng.SubmitDecision(new AbilityManaPaymentResponse(m.RequestId, 0, 0)), "pay"); break;
                case ManaSourcesRequest ms: ActivatedAbilityTests.Must(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)), "pay"); break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        var item = eng.ViewFor(0).Stack.Single();
        Assert.Equal(tap, item.Description, "the stack item's description");
        Assert.Equal(item.Description, eng.ViewFor(1).Stack.Single().Description, "the same for the other seat");
        string log = GameSerialization.LogToJson(eng.Log.ToList());
        Assert.False(log.Contains("\"sentence\"", StringComparison.OrdinalIgnoreCase), "no Sentence in the log (D74)");
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Objects[theirs].Tapped, "the granted ability resolved");
        CostModifierTests.Finish(eng);
    }
}
