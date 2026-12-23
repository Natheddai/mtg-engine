using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 card batch 3, entering (ruling ENGINE-2026-12-12-72e517c-batch3 rules 1-5, review 41a321a Q1-Q3 and Q7,
/// walkthrough 2026-12-12-batch3 §2, D71): "you may reveal a [card] from your hand; if you don't, it enters tapped" (614.12a),
/// "creatures your opponents control enter tapped" (614.1d, other scope), "you may have this enter as a copy of any
/// [Equipment]" (707.5, 616.1c then 616.1f), "as this enters, choose a creature type" and the chosen reference (614.1c,
/// Urza's Incubator). Every scenario ends with ValidateState and replay-from-log equality (CostModifierTests.Finish).</summary>
public static class B3EntryTests
{
    private const string V = B3ManaTests.V;
    private static string Repl(string scope, string instead, string extra = "", string affected = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"" + scope + "\"" + affected + "},\"instead\":"
           + instead + ",\"duration\":\"indefinite\"" + extra + "}";
    private static string Node(string n, string more = "") => "{\"node\":\"" + n + "\"" + more + "}";
    private static string Body(string subtypes, params string[] abilities)
        => "\"subtypes\":[" + subtypes + "],\"abilities\":[" + string.Join(",", abilities) + "]";
    private static string Creature(string id, string subtypes, params string[] abilities)
        => B3ManaTests.Card(id, "\"Creature\"", Body(subtypes, abilities) + ",\"power\":2,\"toughness\":2", "{1}");

    internal static readonly string RevealLand = B3ManaTests.Card("b3_rland", "\"Land\"", "\"abilities\":["
        + Repl("self", Node("enterTapped"), ",\"optionalCost\":{\"kind\":\"reveal\",\"from\":\"hand\",\"card\":{\"subtypes\":[\"Dragon\"]}}") + ","
        + BCards.Act(BCards.Tap, B3ManaTests.AddMana(",\"color\":\"R\"")) + "]", "");
    internal static readonly string Authority = B3ManaTests.Card("b3_authority", "\"Enchantment\"", "\"abilities\":["
        + Repl("other", Node("enterTapped"), "", ",\"affected\":{\"types\":[\"Creature\"],\"controller\":\"opponent\"}") + ","
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"controller\":\"opponent\",\"of\":\"permanent\",\"types\":[\"Creature\"]}},"
        + "\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + B3ManaTests.You + "}]}]");
    internal static readonly string FrostLands = B3ManaTests.Card("b3_frostlands", "\"Enchantment\"", "\"abilities\":["
        + Repl("other", Node("enterTapped"), "", ",\"affected\":{\"types\":[\"Land\"],\"controller\":\"opponent\"}") + "]");
    internal static readonly string Bear = Creature("b3_e_bear", "\"Bear\"");
    internal static readonly string Hatch = Creature("b3_e_hatch", "\"Lizard\"", Repl("self", Node("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":1")));
    internal static readonly string TokenSpell = B3ManaTests.Card("b3_e_tokens", "\"Sorcery\"", "\"spell\":{\"effects\":[{\"node\":\"createToken\",\"name\":\"Soldier\","
        + "\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"colors\":[\"W\"],\"power\":1,\"toughness\":1,\"target\":" + B3ManaTests.You + "}]}");
    internal static readonly string Masterwork = B3ManaTests.Card("b3_masterwork", "\"Artifact\"", Body("\"Equipment\"",
        Repl("self", Node("enterAsCopy", ",\"of\":{\"subtypes\":[\"Equipment\"]},\"optional\":true"))));
    internal static readonly string Mimic = B3ManaTests.Card("b3_mimic", "\"Artifact\"", Body("",
        Repl("self", Node("enterAsCopy", ",\"of\":{\"types\":[\"Creature\"]},\"optional\":true"))));
    internal static readonly string TapGear = B3ManaTests.Card("b3_tapgear", "\"Artifact\"", Body("\"Equipment\"", Repl("self", Node("enterTapped"))));
    internal static readonly string TwoGear = B3ManaTests.Card("b3_twogear", "\"Artifact\"", Body("\"Equipment\"",
        Repl("self", Node("enterTapped")), Repl("self", Node("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":1"))));
    internal static readonly string ChooseGear = B3ManaTests.Card("b3_choosegear", "\"Artifact\"", Body("\"Equipment\"",
        Repl("self", Node("choose", ",\"choose\":\"creatureType\""))));
    internal static readonly string Incubator = B3ManaTests.Card("b3_incubator", "\"Artifact\"", "\"abilities\":["
        + Repl("self", Node("choose", ",\"choose\":\"creatureType\"")) + ","
        + "{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{2}\"},"
        + "\"affected\":{\"of\":\"spell\",\"types\":[\"Creature\"],\"subtypes\":[{\"chosen\":\"creatureType\"}]}}]");
    internal static readonly string BigDwarf = B3ManaTests.Card("b3_bigdwarf", "\"Creature\"", "\"subtypes\":[\"Dwarf\"],\"power\":4,\"toughness\":4,\"abilities\":[]", "{3}{R}");
    internal static readonly string BigGoblin = B3ManaTests.Card("b3_biggoblin", "\"Creature\"", "\"subtypes\":[\"Goblin\"],\"power\":4,\"toughness\":4,\"abilities\":[]", "{3}{R}");
    internal static readonly string[] All = { RevealLand, Authority, FrostLands, Bear, Hatch, TokenSpell, Masterwork, Mimic, TapGear, TwoGear, ChooseGear, Incubator, BigDwarf, BigGoblin };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3LandTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    /// <summary>Two players, plains decks; <paramref name="boards"/> fetched onto the battlefield first; player 0's deck also holds
    /// <paramref name="p0"/>. Returns at player 0's turn-7 main phase with the land drop played (CostModifierTests.SetupWith).</summary>
    private static GameEngine Game(ulong seed, (int P, string[] Perms)[] boards, params string[] p0)
        => CostModifierTests.SetupWith(Db(), "plains", 2, seed, boards, Array.Empty<(int, string)>(), p0);

    /// <summary>Leave sweep (LeaveForced): three players; player 0 casts Urza's Incubator and the seats leave while its creature-type
    /// choice is pending (D71). The test's automatic answers are restored before returning.</summary>
    internal static GameEngine LeaveSetup()
    {
        bool e0 = TestHelpers.AutoAnswerEntryChoice, r0 = TestHelpers.AutoAnswerReplacementOrder;
        try
        {
            var eng = CostModifierTests.SetupWith(Db(), "plains", 3, 3839, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), "b3_incubator");
            CastToDecision(eng, "b3_incubator");
            if (eng.Pending is not EntryChoiceRequest) throw new Exception("scripted setup: no entry choice (" + eng.Pending?.GetType().Name + ")");
            return eng;
        }
        finally { TestHelpers.AutoAnswerEntryChoice = e0; TestHelpers.AutoAnswerReplacementOrder = r0; }
    }

    /// <summary>Run <paramref name="body"/> with entry choices and 616.1 orders answered by the test, never automatically.</summary>
    private static void Manual(Action body, GameEngine.EntryAblation ablation = GameEngine.EntryAblation.None)
    {
        bool e0 = TestHelpers.AutoAnswerEntryChoice, r0 = TestHelpers.AutoAnswerReplacementOrder;
        GameEngine.TestEntryAblation = ablation;
        try { body(); }
        finally { TestHelpers.AutoAnswerEntryChoice = e0; TestHelpers.AutoAnswerReplacementOrder = r0; GameEngine.TestEntryAblation = GameEngine.EntryAblation.None; }
    }
    private static void Off() { TestHelpers.AutoAnswerEntryChoice = false; TestHelpers.AutoAnswerReplacementOrder = false; }

    /// <summary>Player 0 casts <paramref name="def"/> (drawn first, at a main phase, everything tapped for mana); stops at the first
    /// entry choice or 616.1 order request, or once the stack is empty.</summary>
    private static int CastToDecision(GameEngine eng, string def)
    {
        TestHelpers.DrawUntilHas(eng, 0, def);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int mark = eng.Log.Count;
        Off();
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, def));
        LeaveForced.Until(eng, e => e.Pending is EntryChoiceRequest or ReplacementOrderRequest
            || (e.State.Stack.IsEmpty && e.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.FromZone == Zone.Stack)));
        return mark;
    }
    private static GameObject Entered(GameEngine eng, int mark)
        => eng.State.Objects[eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.Zone == Zone.Battlefield).NewObject.Id];
    private static void Answer(GameEngine eng, string choice)
    {
        var req = (EntryChoiceRequest)eng.Pending!;
        var r = eng.SubmitDecision(new EntryChoiceResponse(req.RequestId, req.PlayerIndex, choice));
        Assert.True(r.Ok, "entry choice accepted: " + r.Rejection?.Reason);
    }
    private static void Order(GameEngine eng, bool reverse)
    {
        var ro = (ReplacementOrderRequest)eng.Pending!;
        var order = reverse ? ro.CandidateReplacementIds.Reverse().ToImmutableArray() : ro.CandidateReplacementIds;
        Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, order)).Ok, "616.1 order accepted");
    }
    private static void Done(GameEngine eng)
    {
        TestHelpers.AutoAnswerEntryChoice = true; TestHelpers.AutoAnswerReplacementOrder = true;
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }
    private static string EffId(GameEngine eng, GameObject o)
        => EffectHooks.TryEffectiveDef(o, eng.State, eng.Cards, out var d) && d != null ? d.Id : o.DefinitionId;

    /// <summary>Player 0 plays the reveal land at its next main phase; returns the log mark before the play.</summary>
    private static int PlayRevealLand(GameEngine eng)
    {
        TestHelpers.DrawUntilHas(eng, 0, "b3_rland");
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        TestHelpers.GoToMainFor(eng, 0);
        int mark = eng.Log.Count;
        Off();
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "b3_rland"));
        return mark;
    }

    // ---------------------------------------------------------------- reveal lands (§2.3, 614.12a, ruling Q2)
    [MtgTest]
    public static void Test_B3_Entry_RevealLand_RevealEntersUntapped_DeclineEntersTapped()
    {
        foreach (bool reveal in new[] { true, false })
            Manual(() =>
            {
                var eng = Game(3801, Array.Empty<(int, string[])>(), "b3_rland", "b3_dragon");
                TestHelpers.DrawUntilHas(eng, 0, "b3_dragon");
                int mark = PlayRevealLand(eng);
                var req = eng.Pending as EntryChoiceRequest;
                Assert.True(req != null && req.EntryKind == "reveal" && req.AllowNone && req.PlayerIndex == 0, "the reveal is asked of the land's controller");
                int dragon = TestHelpers.HandCardOf(eng, 0, "b3_dragon");
                Assert.True(req!.Options.Contains(dragon.ToString(System.Globalization.CultureInfo.InvariantCulture)), "the Dragon in hand is an option");
                Assert.False(req.Options.Any(o => eng.State.Objects[int.Parse(o)].DefinitionId != "b3_dragon"), "only Dragon cards are options");
                Answer(eng, reveal ? dragon.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none");
                var land = Entered(eng, mark);
                Assert.Equal("b3_rland", land.DefinitionId);
                Assert.Equal(!reveal, land.Tapped, reveal ? "revealed: untapped" : "not revealed: tapped");
                var rev = eng.Log.Skip(mark).OfType<CardRevealedEvent>().ToList();
                Assert.Equal(reveal ? 1 : 0, rev.Count, "a CardRevealedEvent only when revealed");
                if (reveal) Assert.True(rev[0].CardObjectId == dragon && rev[0].PlayerIndex == 0, "the revealed card and who revealed it");
                Assert.True(eng.State.Players[0].Hand.Contains(dragon), "a revealed card stays in hand (701.20a)");
                Assert.True(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is EntryChoiceRequest), "the choice is logged (I8)");
                Done(eng);
            });
    }

    [MtgTest]
    public static void Test_B3_Entry_RevealLand_NoDragonNotAsked_Tapped()
    {
        Manual(() =>
        {
            var eng = Game(3802, Array.Empty<(int, string[])>(), "b3_rland");
            int mark = PlayRevealLand(eng);
            Assert.False(eng.Pending is EntryChoiceRequest, "no card to reveal: not asked");
            Assert.True(Entered(eng, mark).Tapped, "enters tapped");
            Done(eng);
        });
    }

    [MtgTest]
    public static void Test_B3_Entry_RevealLand_AskedEvenWhenTappedAnyway()
    {
        // Ruling Q2: the reveal is the player's legal choice even when an opponent's "lands your opponents control enter tapped"
        // taps the land anyway. Ablation RevealNotAsked: the question is skipped (fails the first assertion).
        foreach (bool ablate in new[] { false, true })
            Manual(() =>
            {
                var eng = Game(3803, new[] { (1, new[] { "b3_frostlands" }) }, "b3_rland", "b3_dragon");
                TestHelpers.DrawUntilHas(eng, 0, "b3_dragon");
                int mark = PlayRevealLand(eng);
                if (eng.Pending is ReplacementOrderRequest) Order(eng, false); // its own entry and the opponent's: 616.1
                if (ablate) { Assert.False(eng.Pending is EntryChoiceRequest, "ablation: not asked"); Done(eng); return; }
                Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "reveal" }, "asked although the land enters tapped anyway");
                Answer(eng, TestHelpers.HandCardOf(eng, 0, "b3_dragon").ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(Entered(eng, mark).Tapped, "revealed, but the opponent's effect still taps it");
                Assert.Equal(1, eng.Log.Skip(mark).OfType<CardRevealedEvent>().Count());
                Done(eng);
            }, ablate ? GameEngine.EntryAblation.RevealNotAsked : GameEngine.EntryAblation.None);
    }

    // ---------------------------------------------------------------- other-scope entries (§2.4, 614.1d, Q7)
    [MtgTest]
    public static void Test_B3_Entry_Authority_OpponentCreatureTapped_OwnAndLandsNot_LifeWatcher()
    {
        Manual(() =>
        {
            var eng = Game(3811, new[] { (1, new[] { "b3_authority" }), (1, new[] { "b3_e_bear" }) }, "b3_e_bear");
            var own = eng.State.Battlefield.Select(x => eng.State.Objects[x]).Single(o => o.ControllerIndex == 1 && o.DefinitionId == "b3_e_bear");
            Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.DefinitionId == "b3_e_bear" && m.NewObject.ControllerIndex == 1).NewObject.Tapped,
                "Authority's controller's own creature enters untapped");
            Assert.True(eng.State.Battlefield.Select(x => eng.State.Objects[x]).Where(o => o.ControllerIndex == 0 && o.DefinitionId == "plains").Any(o => !o.Tapped)
                || eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.NewObject.ControllerIndex == 0 && m.NewObject.DefinitionId == "plains" && m.NewObject.Zone == Zone.Battlefield).All(m => !m.NewObject.Tapped),
                "an opponent's land enters untapped (not a creature)");
            int life = eng.State.Players[1].Life;
            int mark = CastToDecision(eng, "b3_e_bear");
            var bear = Entered(eng, mark);
            Assert.True(bear.Tapped, "an opponent's creature enters tapped");
            Done(eng);
            Assert.Equal(life + 1, eng.State.Players[1].Life, "the watcher: Authority's controller gains 1");
        });
    }

    [MtgTest]
    public static void Test_B3_Entry_Authority_OpponentToken_EntersTapped()
    {
        Manual(() =>
        {
            var eng = Game(3812, new[] { (1, new[] { "b3_authority" }) }, "b3_e_tokens");
            int mark = CastToDecision(eng, "b3_e_tokens");
            TestHelpers.ResolveAll(eng);
            var tok = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Single();
            Assert.True(tok.Token.Tapped, "Q7: an opponent's creature token enters tapped (614.1d)");
            Done(eng);
        });
    }

    [MtgTest]
    public static void Test_B3_Entry_Authority_BothOrders_WithOwnCounter()
    {
        // 616.1: the entering creature's controller orders Authority's entry and its own "enters with a +1/+1 counter"; both
        // orders give a tapped creature with the counter.
        foreach (bool reverse in new[] { false, true })
            Manual(() =>
            {
                var eng = Game(3813, new[] { (1, new[] { "b3_authority" }) }, "b3_e_hatch");
                int mark = CastToDecision(eng, "b3_e_hatch");
                Assert.True(eng.Pending is ReplacementOrderRequest { PlayerIndex: 0 } ro && ro.CandidateReplacementIds.Length == 2,
                    "two entries apply: the entering creature's controller orders them");
                Order(eng, reverse);
                var h = Entered(eng, mark);
                Assert.True(h.Tapped && h.PlusOneCounters == 1, $"tapped with the counter ({(reverse ? "reversed" : "proposed")} order)");
                Done(eng);
            });
    }

    [MtgTest]
    public static void Test_B3_Entry_Authority_DecidedAsItWouldExist_CopyOfCreature()
    {
        // §2.4: decided on the object as it would exist on the battlefield: a noncreature artifact entering as a copy of a creature
        // is a creature then, so Authority taps it. Ablation OtherOnOldState (decide on the spell as it was): untapped.
        foreach (bool ablate in new[] { false, true })
            Manual(() =>
            {
                var eng = Game(3814, new[] { (1, new[] { "b3_authority" }), (1, new[] { "b3_e_bear" }) }, "b3_mimic");
                int bear = eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == "b3_e_bear");
                int mark = CastToDecision(eng, "b3_mimic");
                Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "copy" } c && c.Options.Contains(bear.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    "asked which creature to copy");
                Answer(eng, bear.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var m = Entered(eng, mark);
                Assert.Equal("b3_e_bear", EffId(eng, m), "it entered as a copy of the bear");
                Assert.Equal(!ablate, m.Tapped, ablate ? "ablation: decided on the old object, untapped" : "a creature as it enters: tapped");
                Done(eng);
            }, ablate ? GameEngine.EntryAblation.OtherOnOldState : GameEngine.EntryAblation.None);
    }

    // ---------------------------------------------------------------- enter as a copy (§2.5, 707.5, 616.1c then 616.1f, O-26)
    [MtgTest]
    public static void Test_B3_Entry_Masterwork_CopiesEquipmentWithEntersTapped()
    {
        // Ablation CopyAfterEntries: the entries are taken from the card's own definition before the copy (no 616.1f): untapped.
        foreach (bool ablate in new[] { false, true })
            Manual(() =>
            {
                var eng = Game(3821, new[] { (1, new[] { "b3_tapgear" }) }, "b3_masterwork");
                int gear = eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == "b3_tapgear");
                int mark = CastToDecision(eng, "b3_masterwork");
                var req = eng.Pending as EntryChoiceRequest;
                Assert.True(req != null && req.EntryKind == "copy" && req.AllowNone && req.Options.Contains(gear.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    "asked which Equipment to copy (any controller; 'you may')");
                Answer(eng, gear.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var m = Entered(eng, mark);
                Assert.Equal("b3_tapgear", EffId(eng, m), "a copy of the Equipment");
                Assert.Equal(!ablate, m.Tapped, ablate ? "ablation: the copied 'enters tapped' is missed" : "the copied 'enters tapped' applies (707.5)");
                Assert.True(EffectHooks.HostOf(m, eng.State) == null, "enters unattached (attachment is not copiable, 707.2)");
                Done(eng);
            }, ablate ? GameEngine.EntryAblation.CopyAfterEntries : GameEngine.EntryAblation.None);
    }

    [MtgTest]
    public static void Test_B3_Entry_Masterwork_DeclineCopy_EntersAsItself()
    {
        Manual(() =>
        {
            var eng = Game(3822, new[] { (1, new[] { "b3_tapgear" }) }, "b3_masterwork");
            int mark = CastToDecision(eng, "b3_masterwork");
            Answer(eng, "none");
            var m = Entered(eng, mark);
            Assert.True(EffId(eng, m) == "b3_masterwork" && !m.Tapped, "declined: itself, untapped");
            Assert.False(eng.Log.Skip(mark).OfType<CopiedEvent>().Any(), "no copy effect");
            Done(eng);
        });
    }

    [MtgTest]
    public static void Test_B3_Entry_Masterwork_CopyWithChoose_MakesItsOwnChoice()
    {
        Manual(() =>
        {
            var eng = Game(3823, new[] { (1, new[] { "b3_choosegear" }) }, "b3_masterwork");
            int gear = eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == "b3_choosegear");
            string theirs = eng.State.Objects[gear].ChosenType!;
            Assert.True(theirs != null, "setup: the original made a choice");
            int mark = CastToDecision(eng, "b3_masterwork");
            Answer(eng, gear.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "creatureType", AllowNone: false, PlayerIndex: 0 }, "the copy asks its own choice (707.5)");
            string mine = theirs == "Dwarf" ? "Goblin" : "Dwarf";
            var bad = (EntryChoiceRequest)eng.Pending!;
            var rej = eng.SubmitDecision(new EntryChoiceResponse(bad.RequestId, 0, "Planeswalker"));
            Assert.False(rej.Ok, "a value outside the options is rejected (I15)");
            Assert.True(eng.Pending is EntryChoiceRequest p2 && p2.RequestId == bad.RequestId, "the same request stays pending");
            Answer(eng, mine);
            var m = Entered(eng, mark);
            Assert.True(m.ChosenType == mine && eng.State.Objects[gear].ChosenType == theirs, "each keeps its own choice (not copiable, 707.2)");
            Done(eng);
        });
    }

    [MtgTest]
    public static void Test_B3_Entry_Masterwork_BothOrders_TwoEntriesAfterCopy()
    {
        foreach (bool reverse in new[] { false, true })
            Manual(() =>
            {
                var eng = Game(3824, new[] { (1, new[] { "b3_twogear" }) }, "b3_masterwork");
                int gear = eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == "b3_twogear");
                int mark = CastToDecision(eng, "b3_masterwork");
                Answer(eng, gear.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(eng.Pending is ReplacementOrderRequest { PlayerIndex: 0 } ro && ro.CandidateReplacementIds.Length == 2,
                    "after the copy, its two entries are ordered (616.1f)");
                Order(eng, reverse);
                var m = Entered(eng, mark);
                Assert.True(m.Tapped && m.PlusOneCounters == 1, "tapped with the counter in either order");
                Done(eng);
            });
    }

    // ---------------------------------------------------------------- choose a creature type, and `chosen` (§2.6)
    [MtgTest]
    public static void Test_B3_Entry_Incubator_ChosenTypeReducesThatType_TwoCumulative()
    {
        Manual(() =>
        {
            var eng = Game(3831, Array.Empty<(int, string[])>(), "b3_incubator", "b3_incubator", "b3_bigdwarf", "b3_biggoblin");
            var dwarf = eng.Cards.Get("b3_bigdwarf"); var gob = eng.Cards.Get("b3_biggoblin");
            ManaCost Cost(CardDefinition d) => Costs.SpellTotal(eng.State, eng.Cards, 0, d, ImmutableArray<Target>.Empty);
            Assert.Equal(ManaCost.Parse("{3}{R}"), Cost(dwarf));
            foreach (var pick in new[] { "Dwarf", "Goblin", "Dwarf" })
            {
                int mark = CastToDecision(eng, "b3_incubator");
                Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "creatureType" } q && q.Options.Contains("Dwarf") && !q.Options.Contains("Equipment"),
                    "creature types only (205.3m)");
                Answer(eng, pick);
                Assert.Equal(pick, Entered(eng, mark).ChosenType);
                var view = eng.Seat(1).View().Battlefield.Single(p => p.ObjectId == Entered(eng, mark).Id);
                Assert.Equal(pick, view.Chosen, "the chosen type is public on the permanent (seat view)");
                TestHelpers.AutoAnswerEntryChoice = true; TestHelpers.AutoAnswerReplacementOrder = true;
                TestHelpers.ResolveAll(eng);
            }
            Assert.Equal(ManaCost.Parse("{R}"), Cost(dwarf), "two Incubators naming Dwarf: {4} less (each binds its own source)");
            Assert.Equal(ManaCost.Parse("{1}{R}"), Cost(gob), "the Goblin Incubator: {2} less for a Goblin only");
            Done(eng);
        });
    }

    /// <summary>Rule 5 ablation (TestChosenIgnored): the chosen type dropped, every Incubator reduces every creature spell, shown failing.</summary>
    [MtgTest]
    public static void Test_B3_Entry_Incubator_Ablation_ChosenIgnored()
    {
        Selectors.TestChosenIgnored = true;
        try { B1ProtectionTests.Fails(Test_B3_Entry_Incubator_ChosenTypeReducesThatType_TwoCumulative, "ablation: the chosen type ignored"); }
        finally { Selectors.TestChosenIgnored = false; }
    }

    [MtgTest]
    public static void Test_B3_Entry_ChosenReference_Loader()
    {
        string Card(string affected) => B3ManaTests.Card("b3_x", "\"Artifact\"", "\"abilities\":[" // the choice too: from 0.3.57 a reference that nothing chooses is refused (607.2d)
            + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"choose\",\"choose\":\"" + (affected.Contains("\"colors\"") ? "color" : "creatureType") + "\"},\"duration\":\"indefinite\"},"
            + "{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{1}\"},\"affected\":" + affected + "}]");
        CardDefinition Load(string ver, string c) => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + c + "]}").All.Single(d => d.Id == "b3_x");
        string ok = "{\"of\":\"spell\",\"subtypes\":[{\"chosen\":\"creatureType\"}]}";
        Assert.True(Load(V, Card(ok)).Supported, "chosen creature type at costAffected (v0.27)");
        Assert.False(Load("0.26", Card(ok)).Supported, "not before 0.27 (I13)");
        Assert.False(Load(V, Card("{\"of\":\"spell\",\"subtypes\":[{\"chosen\":\"color\"}]}")).Supported, "a colour cannot fill subtypes");
        var col = Load(V, Card("{\"of\":\"spell\",\"colors\":[{\"chosen\":\"color\"}]}"));
        Assert.True(col.Supported, "chosen colour in colors: " + col.UnsupportedReason);
    }
}
