using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>D134 (v0.53): a mode takes what a spell takes: a described target or group, proliferate, a search, a counterspell, and two or three effects together. The modes themselves (D95) are ModesTests'. Real cards: data/shapes/choose-*.</summary>
public static class ModeEffectTests
{
    private const string You = "{\"of\":\"player\",\"controller\":\"you\"}", Eot = ",\"duration\":\"untilEndOfTurn\"", Mine = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}",
        Small = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\",\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":2}]}", AllSmall = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
        Basic = "{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"reveal\":true,\"destination\":\"hand\",\"shuffle\":\"after\"}",
        Clue = "{\"node\":\"createToken\",\"target\":" + You + ",\"name\":\"Clue\",\"types\":[\"Artifact\"],\"subtypes\":[\"Clue\"],\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}]}";
    private static string E(string node, string target, string more = "") => "{\"node\":\"" + node + "\"" + (target == "" ? "" : ",\"target\":" + target) + more + "}";
    private static string Mode(string effects, string targets = "none") => "{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}";
    private static string Modal(int most, params string[] modes) => "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{0}\",\"types\":[\"Instant\"],\"spell\":{\"modes\":{\"least\":1,\"most\":" + most + ",\"list\":[" + string.Join(",", modes) + "]}}}";
    private static string Plain(string effects, string targets = "none") => "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{0}\",\"types\":[\"Instant\"],\"spell\":" + Mode(effects, targets) + "}";
    /// <summary>A modal activated ability, or a modal spell with an activated ability beside it: neither takes the new effects.</summary>
    private static string Ability(bool modal, string mode)
    {
        string effects = mode[mode.IndexOf("\"effects\"", StringComparison.Ordinal)..^1], costs = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],", gain = E("gainLife", You, ",\"amount\":1");
        return modal ? "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"],\"abilities\":[" + costs + "\"modes\":{\"least\":1,\"most\":1,\"list\":[{" + effects + "},{\"effects\":[" + gain + "]}]}}]}"
            : Modal(1, Mode(gain), Mode(gain))[..^1] + ",\"abilities\":[" + costs + effects + ",\"zone\":\"hand\"}]}";
    }
    private static string File(string card, string version = "0.53") => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
    private static string Body(string id, int p, int t, string more = "", string cost = "{1}", string subs = "\"Golem\"") => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[" + subs + "],\"power\":" + p + ",\"toughness\":" + t + more + "}";
    private static readonly string Helpers = string.Join(",", Body("own_two", 2, 2), Body("own_big", 4, 4, "", "{4}"), Body("own_wizard", 1, 5, "", "{1}", "\"Wizard\""), Body("own_bird", 1, 1, ",\"keywords\":[\"flying\"]"),
        "{\"id\":\"own_forest\",\"oracleId\":\"own_forest\",\"name\":\"own_forest\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"],\"subtypes\":[\"Forest\"]}", "{\"id\":\"own_relic\",\"oracleId\":\"own_relic\",\"name\":\"own_relic\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"]}");
    private static string[] Files => Directory.GetFiles(Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "choose-*.json");
    /// <summary>The real cards with their tokens, by their own ids.</summary>
    private static readonly List<CardDefinition> Shapes = Files.SelectMany(f => DslLoader.LoadFromJson(System.IO.File.ReadAllText(f)).All).ToList();
    private static string Id(string shape) => shape.Replace("tyrants", "tyrant_s", StringComparison.Ordinal).Replace("dromars", "dromar_s", StringComparison.Ordinal).Replace('-', '_');
    private static CardDatabase Db(string? card = null)
    {
        var d = DslLoader.LoadFromJson(File(Helpers + (card == null ? "" : "," + card))); var bad = d.All.FirstOrDefault(c => !c.Supported); Assert.True(bad == null, $"{bad?.Id}: {bad?.UnsupportedReason}");
        return new CardDatabase(ModesTests.DbM().All.Concat(Shapes).Prepend(CheckModes.FuzzPlateau).Concat(d.All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
    }
    private static GameEngine Board(CardDatabase db, (int, string)[] perms, params string[] cards)
    {
        var eng = BoardOn(db, 9981, new[] { 2, 2 }, perms, cards.Append("own_two").ToArray()); PassTo(eng, 0);
        foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 9));
        return eng;
    }
    /// <summary>Player 0 casts the card with these modes (by their numbers from 0) and targets, in order; it is on the stack.</summary>
    private static int Cast(GameEngine eng, string card, int[] modes, params int[] targets)
    {
        int held = eng.State.Players[0].Hand.Where(x => O(eng, x).DefinitionId == card).DefaultIfEmpty(-1).First();
        ModesTests.Say(eng, ModesTests.Start(eng, 0, held >= 0 ? held : Put(eng, 0, card, Zone.Hand), -1), modes, null, targets); Assert.Equal(card, eng.State.Stack.Last().DefinitionId); return eng.State.Stack.Last().StackId;
    }
    private static ChooseModesRequest Asked(GameEngine eng, string card) { Ok(ModesTests.Start(eng, 0, Put(eng, 0, card, Zone.Hand), -1)); return (ChooseModesRequest)eng.Pending!; }
    private static (int P, int T) Size(GameEngine eng, int id) => (EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards));
    private static bool Has(GameEngine eng, int id, string k) => EffectHooks.HasKeyword(O(eng, id), k, eng.State, eng.Cards);
    private static void Same(GameEngine eng) { FuzzTests.ValidateState(eng); Assert.True(GameSerialization.StatesEqual(eng.State, RebuildFromLog(eng.Log.ToList())), "its log gives the same state"); }
    private static void Gone(GameEngine eng, int id) => eng.TestMoveObject(id, Zone.Exile);

    // ------------------------------------------------------------------ real cards
    /// <summary>Winterflame, "choose one or both": each mode alone; both on two creatures and on the same one (115.3). 608.2b: with one target gone only that mode does nothing, whichever it is (the ablation that stops the whole spell fails); both
    /// gone: it doesn't resolve.</summary>
    [MtgTest]
    public static void Test_ModeEffect_Winterflame_EachTargetItsOwn()
    {
        string card = Id("winterflame");
        (GameEngine, int, int) Two() { var e = Board(Db(), new[] { (1, "own_big"), (1, "own_wizard") }, card); return (e, One(e, "own_big", 1), One(e, "own_wizard", 1)); }
        var (eng, big, wiz) = Two(); Cast(eng, card, new[] { 0 }, big); DescribedBoard.Resolve(eng); Assert.True(O(eng, big).Tapped && O(eng, big).Damage == 0 && !O(eng, wiz).Tapped, "tapped only"); Same(eng);
        (eng, big, wiz) = Two(); Cast(eng, card, new[] { 1 }, wiz); DescribedBoard.Resolve(eng); Assert.True(!O(eng, wiz).Tapped && O(eng, wiz).Damage == 2, "damaged only"); Same(eng);
        (eng, big, wiz) = Two(); Cast(eng, card, new[] { 1, 0 }, big, wiz); DescribedBoard.Resolve(eng); Assert.True(O(eng, big).Tapped && O(eng, big).Damage == 0 && !O(eng, wiz).Tapped && O(eng, wiz).Damage == 2, "the first target is the first mode's"); Same(eng);
        (eng, big, wiz) = Two(); Cast(eng, card, new[] { 0, 1 }, big, big); DescribedBoard.Resolve(eng); Assert.True(O(eng, big).Tapped && O(eng, big).Damage == 2, "the same creature for both"); Same(eng);
        foreach (var stops in new[] { ModesAblation.None, ModesAblation.OneGoneStopsAll })
            foreach (bool first in new[] { true, false })
            {
                (eng, big, wiz) = Two(); eng.TestModesAblation = stops; Cast(eng, card, new[] { 0, 1 }, big, wiz); Gone(eng, first ? big : wiz); DescribedBoard.Resolve(eng);
                Assert.Equal(stops == ModesAblation.None, first ? O(eng, wiz).Damage == 2 : O(eng, big).Tapped, $"{stops}: the other mode when the {(first ? "first" : "second")} target is gone"); Same(eng);
            }
        (eng, big, wiz) = Two(); int id = Cast(eng, card, new[] { 0, 1 }, big, wiz); Gone(eng, big); Gone(eng, wiz); DescribedBoard.Resolve(eng); Assert.Equal(SpellOutcome.Fizzle, eng.Log.OfType<SpellResolvedEvent>().Last(e => e.StackId == id).Outcome); Same(eng);
    }

    /// <summary>608.2b: with its only target gone, a second mode without a target doesn't happen either; with that target there, modes happen in printed order (608.2c), and a creature with lethal damage is saved by a later mode, for state-based
    /// actions wait for the whole spell (704.3).</summary>
    [MtgTest]
    public static void Test_ModeEffect_OrderAndNoTarget()
    {
        const string Any = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"notSubtypes\":[\"Wall\"]}";
        var db = Db(Modal(2, Mode(E("pump", AllSmall, ",\"power\":0,\"toughness\":3" + Eot)), Mode(E("damage", Any, ",\"amount\":2"), "targetCreature"), Mode(E("damage", Any, ",\"amount\":2") + "," + E("gainLife", You, ",\"amount\":1"), "targetCreature")));
        var eng = Board(db, new[] { (1, "own_two") }, "own_card"); int two = One(eng, "own_two", 1); Cast(eng, "own_card", new[] { 1, 2 }, two, two); DescribedBoard.Resolve(eng); Assert.True(!OnBf(eng, two), "four damage in two modes"); Assert.Equal(21, eng.State.Players[0].Life); Same(eng);
        var late = Db(Modal(2, Mode(E("damage", Any, ",\"amount\":2"), "targetCreature"), Mode(E("pump", AllSmall, ",\"power\":0,\"toughness\":3" + Eot))));
        eng = Board(late, new[] { (1, "own_two") }, "own_card"); two = One(eng, "own_two", 1); Cast(eng, "own_card", new[] { 0, 1 }, two); DescribedBoard.Resolve(eng); Assert.True(OnBf(eng, two) && O(eng, two).Damage == 2 && Size(eng, two) == (2, 5), "lethal damage first, then +0/+3: it lives"); Same(eng);
        eng = Board(late, new[] { (1, "own_two"), (1, "own_big") }, "own_card"); int big = One(eng, "own_big", 1); Cast(eng, "own_card", new[] { 0, 1 }, One(eng, "own_two", 1)); Gone(eng, One(eng, "own_two", 1)); DescribedBoard.Resolve(eng);
        Assert.Equal((4, 4), Size(eng, big)); Same(eng);
    }

    /// <summary>700.2a: what can't be chosen isn't offered. Tyrant's Scorn with only a five-drop can't destroy; Fever Charm without a Wizard can't shoot, and a Wizard that stops being one before it resolves isn't hit (608.2b). Abrade: with neither a
    /// creature nor an artifact it can't be cast.</summary>
    [MtgTest]
    public static void Test_ModeEffect_WhatCantBeChosenIsntOffered()
    {
        string scorn = Id("tyrants-scorn"), fever = Id("fever-charm"), abrade = Id("abrade");
        var eng = Board(Db(), new[] { (1, "own_big") }, scorn); var q = Asked(eng, scorn); Assert.Equal("False,True", string.Join(",", q.Options.Select(o => o.Legal)));
        Assert.True(!eng.SubmitDecision(new ChooseModesResponse(q.RequestId, 0, ImmutableArray.Create(0))).Ok, "refused, and the game goes on"); ModesTests.Say(eng, eng.SubmitDecision(new ChooseModesResponse(q.RequestId, 0, ImmutableArray.Create(1))), null, null);
        DescribedBoard.Resolve(eng); Assert.True(eng.State.Players[1].Hand.Any(x => O(eng, x).DefinitionId == "own_big"), "returned to its owner's hand"); Same(eng);
        eng = Board(Db(), new[] { (1, "own_big"), (1, "own_two") }, scorn); q = Asked(eng, scorn); Assert.True(q.Options.All(o => o.Legal), "a two-drop too"); Ok(eng.SubmitDecision(new ChooseModesResponse(q.RequestId, 0, ImmutableArray.Create(0))));
        Assert.Equal(One(eng, "own_two", 1).ToString(), string.Join(",", ((TargetSelectionRequest)eng.Pending!).Options.Select(o => o.Id)));

        eng = Board(Db(), new[] { (1, "own_big") }, fever); Assert.Equal("True,True,False", string.Join(",", Asked(eng, fever).Options.Select(o => o.Legal)));
        foreach (int mode in new[] { 0, 1, 2 })
        {
            eng = Board(Db(), new[] { (1, "own_wizard") }, fever); int wiz = One(eng, "own_wizard", 1); Cast(eng, fever, new[] { mode }, wiz); DescribedBoard.Resolve(eng);
            Assert.Equal((mode == 0, mode == 1 ? 3 : 1, mode == 2 ? 3 : 0), (Has(eng, wiz, "haste"), Size(eng, wiz).P, O(eng, wiz).Damage)); Same(eng);
        }
        eng = Board(Db(), Array.Empty<(int, string)>(), abrade); Assert.True(!ModesTests.Start(eng, 0, Put(eng, 0, abrade, Zone.Hand), -1).Ok, "no mode can be chosen");
        eng = Board(Db(), new[] { (1, "own_relic") }, abrade); Cast(eng, abrade, new[] { 1 }, One(eng, "own_relic", 1)); DescribedBoard.Resolve(eng); Assert.True(!All(eng, "own_relic", 1).Any(), "destroyed"); Same(eng);
    }

    /// <summary>Slagstorm: each creature, or each player, never both. Selesnya Charm: two effects on one target. Dromar's Charm counters a spell. Thirsting Roots finds a basic land, or proliferates. Pawpatch Formation draws and makes a Food.</summary>
    [MtgTest]
    public static void Test_ModeEffect_RealCards()
    {
        foreach (int mode in new[] { 0, 1 })
        {
            var e = Board(Db(), new[] { (0, "own_big"), (1, "own_big") }, Id("slagstorm")); Cast(e, Id("slagstorm"), new[] { mode }); DescribedBoard.Resolve(e);
            foreach (int p in new[] { 0, 1 }) Assert.Equal((mode == 0 ? 3 : 0, mode == 0 ? 20 : 17), (O(e, One(e, "own_big", p)).Damage, e.State.Players[p].Life), $"mode {mode}, player {p}");
            Same(e);
        }
        var eng = Board(Db(), new[] { (0, "own_big") }, Id("selesnya-charm")); int big = One(eng, "own_big", 0); Cast(eng, Id("selesnya-charm"), new[] { 0 }, big); DescribedBoard.Resolve(eng); Assert.True(Size(eng, big) == (6, 6) && Has(eng, big, "trample"), "both"); Cast(eng, Id("selesnya-charm"), new[] { 1 }, big);
        DescribedBoard.Resolve(eng); Assert.Equal(Zone.Exile, eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == big).NewObject.Zone); Same(eng);

        string dromar = Id("dromars-charm"); eng = Board(Db(), Array.Empty<(int, string)>(), dromar); Assert.Equal("True,False,False", string.Join(",", Asked(eng, dromar).Options.Select(o => o.Legal)));
        eng = Board(Db(), Array.Empty<(int, string)>(), dromar); int spell = Put(eng, 0, "own_two", Zone.Hand); ModesTests.Say(eng, ModesTests.Start(eng, 0, spell, -1), null, null); Cast(eng, dromar, new[] { 1 }, eng.State.Stack[0].StackId); DescribedBoard.Resolve(eng);
        Assert.True(!All(eng, "own_two", 0).Any() && eng.State.Players[0].Graveyard.Any(x => O(eng, x).DefinitionId == "own_two"), "countered"); Same(eng);

        string roots = Id("thirsting-roots"); eng = Board(Db(), new[] { (0, "own_big") }, roots, "own_forest"); int Forests(GameEngine e) => e.State.Players[0].Hand.Count(x => O(e, x).DefinitionId == "own_forest"); int had = Forests(eng);
        Cast(eng, roots, new[] { 0 }); DescribedBoard.Resolve(eng); Assert.Equal(had + 1, Forests(eng)); Assert.True(eng.Log.OfType<LibraryShuffledEvent>().Any(e => e.PlayerIndex == 0), "then shuffled"); Same(eng);
        eng = Board(Db(), new[] { (0, "own_big") }, roots); big = One(eng, "own_big", 0); eng.TestSetCounters(big, 1); Cast(eng, roots, new[] { 1 }); for (int i = 0; i < 9 && eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
        Ok(eng.SubmitDecision(new ProliferateResponse(((ProliferateRequest)eng.Pending!).RequestId, 0, ImmutableArray.Create(big), ImmutableArray<int>.Empty))); DescribedBoard.Resolve(eng); Assert.Equal(2, O(eng, big).PlusOneCounters); Same(eng);

        string paw = Id("pawpatch-formation"); eng = Board(Db(), Array.Empty<(int, string)>(), paw); Put(eng, 0, paw, Zone.Hand); int hand = eng.State.Players[0].Hand.Length; Cast(eng, paw, new[] { 2 }); DescribedBoard.Resolve(eng); Assert.Equal(hand, eng.State.Players[0].Hand.Length);
        Assert.True(eng.State.Battlefield.Any(x => O(eng, x).IsToken && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Food"), "a Food"); Same(eng);
    }

    /// <summary>D133 (3) inside a mode and never across two: "Small creatures get +2/+2" in one mode and "small creatures gain flying" in the next: the second asks again and finds none. In one mode both are about the same creatures.</summary>
    [MtgTest]
    public static void Test_ModeEffect_OneSentence_OneMode()
    {
        string pump = E("pump", Small, ",\"power\":2,\"toughness\":2" + Eot), fly = E("grantKeyword", Small, ",\"keyword\":\"flying\"" + Eot);
        foreach (bool apart in new[] { true, false })
        {
            var eng = Board(Db(apart ? Modal(2, Mode(pump), Mode(fly)) : Modal(2, Mode(pump + "," + fly), Mode(E("gainLife", You, ",\"amount\":1")))), new[] { (0, "own_two") }, "own_card"); int two = One(eng, "own_two", 0);
            Cast(eng, "own_card", new[] { 0, 1 }); DescribedBoard.Resolve(eng); Assert.Equal((4, 4), Size(eng, two)); Assert.Equal(!apart, Has(eng, two, "flying")); Same(eng);
        }
    }

    /// <summary>707.10, 700.2g: a copy has the same modes, each with its own target, and the described targets hold for new ones too. An ablation that forgets the modes fails.</summary>
    [MtgTest]
    public static void Test_ModeEffect_Copies()
    {
        string card = Id("winterflame");
        void Run(ModesAblation a)
        {
            var eng = Board(Db(), new[] { (1, "own_big"), (1, "own_wizard") }, card, "w_same"); eng.TestModesAblation = a; int big = One(eng, "own_big", 1), wiz = One(eng, "own_wizard", 1);
            int s = Cast(eng, card, new[] { 0, 1 }, big, wiz); ModesTests.Say(eng, ModesTests.Start(eng, 0, Put(eng, 0, "w_same", Zone.Hand), -1), null, null, s); DescribedBoard.Resolve(eng);
            Assert.Equal((true, 4), (O(eng, big).Tapped, O(eng, wiz).Damage), "the copy and the spell"); Same(eng);
        }
        Run(ModesAblation.None);
        bool failed = false; try { Run(ModesAblation.CopyForgets); } catch (Exception) { failed = true; } Assert.True(failed, "a copy that forgets its modes");
    }

    /// <summary>D131, D128: the stack preview and an imagined game take such a mode with no case of their own.</summary>
    [MtgTest]
    public static void Test_ModeEffect_PreviewAndImagined()
    {
        var eng = Board(Db(), new[] { (1, "own_big"), (1, "own_two") }, Id("winterflame"), Id("selesnya-charm")); Cast(eng, Id("winterflame"), new[] { 0, 1 }, One(eng, "own_big", 1), One(eng, "own_two", 1));
        var p = new PlayerSeat(eng, 0).PreviewStack(1); Assert.True(p.Legal && p.Complete && p.Resolved == 1 && p.Lost.Sum(c => c.Count) == 1, string.Join(" ", p.Reasons)); DescribedBoard.Resolve(eng); Assert.True(!All(eng, "own_two", 1).Any() && O(eng, One(eng, "own_big", 1)).Tapped, "as it said"); Same(eng);
        Put(eng, 0, Id("selesnya-charm"), Zone.Hand); int before = eng.Log.Count, big = One(eng, "own_big", 1); var g = ImagineTests.Inside(eng.Seat(0).Imagine(ImagineTests.AnyGuess(eng, new Random(3))).Game!);
        int held = g.State.Players[0].Hand.First(x => O(g, x).DefinitionId == Id("selesnya-charm")); ModesTests.Say(g, ModesTests.Start(g, 0, held, -1), new[] { 0 }, null, big); DescribedBoard.Resolve(g); Assert.Equal((6, 6), Size(g, big)); Assert.Equal((4, 4), Size(eng, big)); Assert.Equal(before, eng.Log.Count);
    }

    // ------------------------------------------------------------------ lists
    /// <summary>A Clue beside another effect (Foul Play, Callous Inspector): the token has its ability, and it draws a card. A search beside another effect in a plain spell, in both orders. Both from v0.53 on.</summary>
    [MtgTest]
    public static void Test_ModeEffect_Lists_TokenWithAnAbility_Search()
    {
        string foul = Id("foul-play"); var eng = Board(Db(), new[] { (1, "own_two"), (1, "own_big") }, foul); Cast(eng, foul, Array.Empty<int>(), One(eng, "own_two", 1)); DescribedBoard.Resolve(eng); Assert.True(!All(eng, "own_two", 1).Any(), "destroyed");
        int clue = eng.State.Battlefield.First(x => O(eng, x).IsToken), hand = eng.State.Players[0].Hand.Length; Assert.Equal("Clue", eng.Cards.Get(O(eng, clue).DefinitionId).Name);
        ModesTests.Say(eng, ModesTests.Start(eng, 0, clue, 0), null, null); DescribedBoard.Resolve(eng); Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length); Assert.True(!OnBf(eng, clue), "sacrificed"); Same(eng);
        string gain = E("gainLife", You, ",\"amount\":3");
        foreach (string effects in new[] { Basic + "," + gain, gain + "," + Basic })
        {
            eng = Board(Db(Plain(effects)), Array.Empty<(int, string)>(), "own_card", "own_forest"); int Forests() => eng.State.Players[0].Hand.Count(x => O(eng, x).DefinitionId == "own_forest"); int had = Forests();
            Cast(eng, "own_card", Array.Empty<int>()); DescribedBoard.Resolve(eng); Assert.Equal((had + 1, 23), (Forests(), eng.State.Players[0].Life)); Same(eng);
        }
        foreach (string version in new[] { "0.53", "0.52", "0.51" }) Assert.Equal(version == "0.53", DslLoader.LoadFromJson(File(Plain(Basic + "," + gain), version)).All.First().Supported, version);
    }

    // ------------------------------------------------------------------ the loader
    /// <summary>Every shape card passes check-card, which plays each mode, all of them together where that is allowed, and each described mode as the spell it is alone; nothing is left untried. In a file of v0.52 each is refused with a reason.</summary>
    [MtgTest]
    public static void Test_ModeEffect_RealCards_CheckCard_AndOlderFiles()
    {
        var files = Files; Assert.Equal(13, files.Length);
        foreach (var f in files)
        {
            string json = System.IO.File.ReadAllText(f), said = CheckCard.RunJson(json); Assert.True(said.Contains("\"pass\"", StringComparison.Ordinal) && !said.Contains("not tried", StringComparison.Ordinal), f + said);
            var old = DslLoader.LoadFromJson(json.Replace("\"schemaVersion\":\"0.53\"", "\"schemaVersion\":\"0.52\"", StringComparison.Ordinal)).All.First(); Assert.True(!old.Supported && !string.IsNullOrEmpty(old.UnsupportedReason), f + " loads as v0.52");
        }
        foreach (string id in new[] { "fever-charm", "winterflame" }) { string text = Describe.Card(Db().Get(Id(id)), Db()); Assert.True(text.Contains("Wizard", StringComparison.Ordinal) || text.Contains("two damage to target creature", StringComparison.Ordinal), text); }
    }

    /// <summary>I12: the loader and the manifest's own reader give the same verdict on made-up modes of one to three effects, and on plain spells with a search or a token with an ability, in v0.53 and the version before.</summary>
    [MtgTest]
    public static void Test_ModeEffect_Grid_TheManifestSaysWhatTheLoaderTakes()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); var rng = new Random(134); var wrong = new List<string>(); int taken = 0, gaps = 0, n = 0;
        const string T = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]";
        string[] aims = { T + "}", T + ",\"controller\":\"you\"}", T + ",\"anyKeywords\":[\"flying\"]}", T + ",\"state\":[\"attacking\"]}", T + ",\"zone\":\"graveyard\"}", T + ",\"other\":true}", "{\"mode\":\"target\",\"of\":\"permanent\",\"subtypes\":[\"Wall\"]}", "{\"mode\":\"target\",\"of\":\"any\"}", "{\"mode\":\"target\",\"of\":\"spell\"}", "{\"mode\":\"target\",\"of\":\"player\"}",
            AllSmall, Mine, Small, You, "{\"mode\":\"each\",\"of\":\"player\"}", "{\"mode\":\"each\",\"of\":\"player\",\"controller\":\"opponent\"}", "{\"self\":true}", "" };
        string[] words = { "targetCreature", "targetCreatureYouControl", "targetCreature", "targetCreature", "targetCreature", "targetCreature", "targetPermanent", "targetAny", "targetSpell", "targetPlayer" };
        (string, string)[] says = { ("damage", ",\"amount\":2"), ("destroy", ""), ("tap", ""), ("untap", ""), ("pump", ",\"power\":1,\"toughness\":1" + Eot), ("grantKeyword", ",\"keyword\":\"haste\"" + Eot), ("moveZone", ",\"destination\":\"hand\""), ("counter", ""), ("gainLife", ",\"amount\":1"), ("loseLife", ",\"amount\":1"), ("draw", ",\"count\":1"), ("discard", ",\"count\":1"), ("scry", ",\"count\":1"), ("proliferate", ""), ("addCounters", ",\"kind\":\"p1p1\",\"count\":1"), ("destroyAll", "") };
        string Effect(int aim) { int k = rng.Next(12); if (k == 0) return Basic; if (k == 1) return Clue; var (node, more) = says[rng.Next(says.Length)]; bool mine = node is "gainLife" or "draw" or "discard" or "scry" && rng.Next(6) > 0; return E(node, node == "proliferate" ? "" : mine ? You : aims[rng.Next(5) == 0 ? rng.Next(aims.Length) : aim], rng.Next(25) == 0 ? more + ",\"optional\":true" : more); }
        foreach (string version in new[] { "0.53", "0.52" })
            for (int i = 0; i < 5000; i++)
            {
                string M() { int aim = rng.Next(aims.Length), count = rng.Next(2) == 0 ? 1 : 2 + rng.Next(2); string effects = string.Join(",", Enumerable.Range(0, count).Select(_ => Effect(aim))); return Mode(effects, rng.Next(20) == 0 ? "targetPermanent" : aim < words.Length && effects.Contains(aims[aim], StringComparison.Ordinal) ? words[aim] : "none"); }
                string card = rng.Next(6) == 0 ? Plain("@").Replace(Mode("@"), M(), StringComparison.Ordinal) : rng.Next(6) == 0 ? Ability(rng.Next(2) == 0, M()) : Modal(1 + rng.Next(2), M(), Mode(E("gainLife", You, ",\"amount\":1")));
                CardDefinition? d = null; try { d = DslLoader.LoadFromJson(File(card, version)).All.First(); } catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException) { }
                bool loads = d?.Supported == true, said; try { said = oracle.Check(card, version).Supported; } catch (Exception e) { throw new Exception(e.StackTrace + card); } n++; if (loads) taken++;
                if (!loads && said && oracle.Check(card, "0.50").Supported) { gaps++; continue; } // what the manifest has said since before v0.51 and the loader refuses (O-90, O-93)
                if (loads != said) wrong.Add($"v{version} loader {loads} ({d?.UnsupportedReason}), oracle {said} ({string.Join(",", oracle.Check(card, version).Causes)}): {card}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n}: {string.Join("\n", wrong.Take(5))}"); Assert.True(taken > 1500, $"{taken} loaded"); Console.WriteLine($"  {n} cards, {taken} loaded, {gaps} of an older gap");
    }
}
