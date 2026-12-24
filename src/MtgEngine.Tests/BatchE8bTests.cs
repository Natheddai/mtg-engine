using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>E8b (ruling ENGINE-2026-12-23-e8b): a word chosen as an effect resolves (part 1: Brave the Elements, Feat of Resistance, Orcrist).
/// The deck cards are the shape files data/shapes/e8b-*.json; every scenario ends with ValidateState and replay equality.</summary>
public static class BatchE8bTests
{
    internal const string V = DslVocabulary.Batch8bSince;
    private static readonly string[] ShapeFiles = { "brave-the-elements", "feat-of-resistance", "orcrist", "heralds-horn", "gathering-stone", "dawn-of-hope", "ancestral-katana", "brainstone", "dains-company" };
    private static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e8b-" + f + ".json"));
    private static string Bear(string id, string color, string subtypes) => B1ProtectionTests.CreatureCard(id, 2, 2, "", color, "", subtypes);
    private static readonly string Sword = B1ProtectionTests.EquipmentCard("e8_sword", B1ProtectionTests.EquipAbility("{0}"));
    private static readonly string BlackSword = B1ProtectionTests.EquipmentCard("e8_blacksword", B1ProtectionTests.EquipAbility("{0}"), "B");
    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        foreach (var f in ShapeFiles) Add(Shape(f));
        // Orcrist's effect list on an entry trigger: the same shapes without a combat
        using var orc = System.Text.Json.JsonDocument.Parse(Shape("orcrist"));
        string list = orc.RootElement.GetProperty("cards")[0].GetProperty("abilities").EnumerateArray().First(a => a.GetProperty("kind").GetString() == "triggered").GetProperty("effects").GetRawText();
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", Bear("e8_white", "W", "\"Goblin\""), Bear("e8_red", "R", "\"Goblin\""), Sword, BlackSword,
            "{\"id\":\"e8_census\",\"oracleId\":\"e8_census\",\"name\":\"e8_census\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":" + list + "}]}") + "]}");
        Add(Shape("heralds-horn").Replace("herald_s_horn", "e8_horn").Replace("{3}", "{0}"));
        Add(Shape("gathering-stone").Replace("gathering_stone", "e8_stone").Replace("{4}", "{0}"));
        Add(Shape("dains-company").Replace("dain_s_company", "e8_company").Replace("{R}{W}", "{0}"));
        // Dáin's Company's look on an entry trigger
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[{\"id\":\"e8_scout\",\"oracleId\":\"e8_scout\",\"name\":\"e8_scout\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
            + "\"effects\":[{\"node\":\"lookTop\",\"count\":4,\"take\":{\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Goblin\",\"Equipment\"]},\"upTo\":1},\"rest\":\"bottomRandom\"}]}]}]}");
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + Bear("e8_boss", "R", "\"Goblin\"").Replace("\"types\"", "\"supertypes\":[\"Legendary\"],\"types\"") + "]}");
        string Perm(string id, string types, string abilities) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[\"" + types + "\"],\"abilities\":[" + abilities + "]}";
        const string you = ",\"target\":{\"of\":\"player\",\"controller\":\"you\"}", doubler = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeGain\",\"scope\":\"you\"},\"instead\":{\"node\":\"gainLife\",\"mode\":\"double\"},\"duration\":\"whileSourceRemains\"}";
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",",
            Perm("e8_doubler", "Artifact", doubler), B3ManaTests.Fili,
            Perm("e8_tonic", "Artifact", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":2" + you + "}]}"),
            Perm("e8_treasure", "Artifact", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[" + B3ManaTests.AddMana(",\"color\":\"R\",\"amount\":1") + "]}"),
            Perm("e8_echo_eq", "Artifact", "{\"kind\":\"static\",\"static\":\"extraTrigger\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Equipment\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}"),
            Perm("e8_echo_dw", "Artifact", "{\"kind\":\"static\",\"static\":\"extraTrigger\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"subtypes\":[\"Dwarf\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}"),
            Bear("e8_dwarf", "R", "\"Dwarf\""), Bear("e8_samurai", "W", "\"Samurai\""), Bear("e8_warrior", "R", "\"Warrior\""),
            Perm("e8_prism", "Artifact", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[" + B3ManaTests.AddMana(",\"color\":\"G\",\"amount\":1") + "]}"),
            B1ProtectionTests.CreatureCard("e8_link", 4, 5, "", "W", "\"lifelink\"", "\"Cat\""), B1ProtectionTests.CreatureCard("e8_linkping", 2, 5,
                "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"opponent\",\"mode\":\"each\"}}]}", "W", "\"lifelink\"", "\"Cat\"")) + "]}");
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, int players, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", players, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int One(GameEngine eng, string id, int p = 0) => B1ProtectionTests.One(eng, id, p);
    private static bool Prot(GameEngine eng, int id, string c) => EffectHooks.HasKeyword(O(eng, id), Keywords.ProtectionPrefix + c, eng.State, eng.Cards);
    private static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void Cast(GameEngine eng, string id, int? target = null) => TestHelpers.Cast(eng, 0, Hand(eng, id), target);
    private static int Hand(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h >= 0) return h;
        eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Hand);
        return TestHelpers.HandCardOf(eng, 0, id);
    }
    private static T? Next<T>(GameEngine eng) where T : DecisionRequest
    {
        for (int i = 0; i < 200; i++)
        {
            if (eng.Pending is T t) return t;
            if (eng.Pending is AbilityTargetsRequest or OptionalEffectRequest or SearchLibraryRequest) throw new Exception("Next: unexpected " + eng.Pending.GetType().Name);
            if (eng.Pending is not PriorityActionRequest pr) { TestHelpers.AutoHandleNonPriority(eng); if (eng.Pending is not PriorityActionRequest && eng.Pending is not T) throw new Exception("Next stuck on " + eng.Pending?.GetType().Name); continue; }
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return null;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        throw new Exception("Next: no end");
    }
    private static void Word(GameEngine eng, string kind, string word)
    {
        var q = Next<ChooseWordRequest>(eng) ?? throw new Exception("a word is asked");
        Assert.Equal((0, kind), (q.PlayerIndex, q.WordKind), "who is asked, and what (608.2d)");
        Assert.False(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, "nonsense")).Ok, "a word not offered is refused (I15)");
        Assert.False(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, kind == "color" ? "Goblin" : "R")).Ok, "nor a real word of the other kind");
        Assert.True(ReferenceEquals(q, eng.Pending), "the question stays");
        Ok(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, word)));
    }
    /// <summary>800.4a (LeaveForced): three players, Brave the Elements waiting on its colour.</summary>
    internal static GameEngine LeaveSetupWord()
    {
        var eng = Setup(48201, 3, new[] { "e8_white" }, Array.Empty<string>(), "brave_the_elements");
        Cast(eng, "brave_the_elements");
        _ = Next<ChooseWordRequest>(eng) ?? throw new Exception("a word is asked");
        return eng;
    }

    private static ImmutableArray<int> Ids(params int[] x) => x.ToImmutableArray();
    private static ImmutableArray<int> Lib(GameEngine eng) => eng.State.Players[0].Library;
    private static void DigTo(GameEngine eng, Func<string, bool> top) { while (!top(O(eng, Lib(eng)[0]).DefinitionId)) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard); }
    private static void EnterChoosing(GameEngine eng, string id)
    {
        Cast(eng, id);
        var q = Next<EntryChoiceRequest>(eng) ?? throw new Exception("a type is asked");
        Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, 0, "Goblin")));
    }
    private static LibraryLookRequest UntilLook(GameEngine eng, Action? withTriggerOnStack = null)
    {
        for (int i = 0; i < 400; i++)
        {
            if (eng.Pending is LibraryLookRequest q) return q;
            if (withTriggerOnStack != null && !eng.State.Stack.IsEmpty && eng.State.Step == TurnStep.Upkeep) { withTriggerOnStack(); withTriggerOnStack = null; }
            if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception("no look");
    }
    private static SubmitResult Look(GameEngine eng, LibraryLookRequest q, ImmutableArray<int> take, ImmutableArray<int> gy) => eng.SubmitDecision(new LibraryLookResponse(q.RequestId, 0, take, gy));
    /// <summary>800.4a (LeaveForced): three players, a look at the top four cards waiting.</summary>
    internal static GameEngine LeaveSetupLook()
    {
        var eng = Setup(48210, 3, new[] { "e8_white" }, Array.Empty<string>(), "e8_scout");
        Cast(eng, "e8_scout");
        _ = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
        return eng;
    }

    /// <summary>701.20a, 701.20e, 701.24a: Dáin's Company's look: four cards, one matching card revealed and taken, the rest on the bottom in a logged
    /// random order; the cards below stay in order. The other seat learns nothing from the request (I24).</summary>
    [MtgTest]
    public static void Test_E8b_LookFour_TakeOne_RestToTheBottom()
    {
        void Run(E8bAblation a)
        {
            var eng = Setup(48211, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_scout", "e8_red", "e8_sword");
            eng.TestE8bAblation = a;
            int scout = Hand(eng, "e8_scout");
            DigTo(eng, d => d is "e8_red" or "e8_sword");
            var lib = Lib(eng);
            Cast(eng, "e8_scout");
            var q = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
            Assert.True(q.PlayerIndex == 0 && q.Cards.SequenceEqual(lib.Take(4)) && q.Eligible.Contains(lib[0]) && !q.MayGraveyard && q.MaxTake == 1, "the top four, top first");
            Assert.True(q.Eligible.All(x => O(eng, x).DefinitionId.StartsWith("e8_red", StringComparison.Ordinal) || O(eng, x).DefinitionId.Contains("sword", StringComparison.Ordinal)), "only Goblins and Equipment");
            Assert.False(Look(eng, q, Ids(lib[4]), Ids()).Ok || Look(eng, q, Ids(), Ids(lib[1])).Ok || Look(eng, q, Ids(lib[0], lib[0]), Ids()).Ok, "illegal answers are refused (I15)");
            Ok(Look(eng, q, Ids(lib[0]), Ids()));
            Assert.True(eng.Log.OfType<CardsRevealedEvent>().Last().CardIds.SequenceEqual(new[] { lib[0] }), "the taken card is revealed");
            Assert.True(Lib(eng).Take(lib.Length - 4).SequenceEqual(lib.Skip(4)), "the library below keeps its order, now on top");
            Assert.True(Lib(eng).TakeLast(3).OrderBy(x => x).SequenceEqual(lib.Skip(1).Take(3).OrderBy(x => x)), "the other three are on the bottom");
            Assert.True(eng.Log.OfType<LibraryBottomedEvent>().Single().Bottom.SequenceEqual(Lib(eng).TakeLast(3)), "in the logged order (I8)");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.LookNothingTaken), "ablation: nothing is taken");
        B1ProtectionTests.Fails(() => Run(E8bAblation.LookRestStays), "ablation: the rest stays on top");
    }

    /// <summary>701.20e, W5: only the looking seat learns the cards: the other seat isn't asked, may not know their definitions, and sees the same
    /// view with every card hidden from it permuted, while the look waits and after a card was taken.</summary>
    [MtgTest]
    public static void Test_E8b_Look_HiddenFromOtherSeats()
    {
        var eng = Setup(48214, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_scout", "e8_red", "e8_red", "e8_red", "e8_red", "e8_red", "e8_red", "e8_red", "e8_red");
        Hand(eng, "e8_scout");
        while (Lib(eng).Take(2).Any(c => O(eng, c).DefinitionId != "e8_red")) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard); // the permutation below shifts by one
        Cast(eng, "e8_scout");
        var q = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
        Assert.True(eng.Seat(1).Pending() == null, "seat 1 is not asked");
        Assert.True(eng.Seat(0).Pending() is LibraryLookRequest, "seat 0 is");
        Assert.Equal(q.Cards.Select(c => O(eng, c).DefinitionId).Distinct().Count(), q.CardDefinitions.Distinct().Count(), "every looked-at card's definition is listed");
        foreach (var d in q.CardDefinitions) Assert.True(eng.Seat(0).CardFacts(d) != null, $"seat 0 may know {d}");
        string Seen(GameEngine e) => System.Text.Json.JsonSerializer.Serialize(e.Seat(1).View()) + "|" + (e.Seat(1).Pending() == null) + "|"
            + string.Join(",", e.Cards.All.Select(d => d.Id).OrderBy(x => x, StringComparer.Ordinal).Where(d => e.Seat(1).CardFacts(d) != null));
        var fork = eng.TestFork(PreviewTests.Permuted(eng.State, 1));
        Assert.True(q.Cards.Any(c => O(eng, c).DefinitionId != O(fork, c).DefinitionId), "the looked-at cards differ on the fork");
        Assert.Equal(Seen(eng), Seen(fork), "seat 1 sees the same with the hidden cards permuted");
        int take = q.Eligible.First(c => Look(fork, q, Ids(c), Ids()).Ok);
        Ok(Look(eng, q, Ids(take), Ids()));
        Assert.Equal(Seen(eng), Seen(fork), "and after a card was taken");
        Finish(eng);
    }

    /// <summary>609.3, 704.5b: a library of three is looked at whole; an empty one asks nothing, loses nothing by itself, and the list ends.</summary>
    [MtgTest]
    public static void Test_E8b_Look_ShortAndEmptyLibrary()
    {
        foreach (int n in new[] { 3, 1, 0 })
        {
            var eng = Setup(48215, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_scout");
            Hand(eng, "e8_scout");
            while (Lib(eng).Length > n) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard);
            var lib = Lib(eng);
            Cast(eng, "e8_scout");
            var q = Next<LibraryLookRequest>(eng);
            Assert.Equal(n > 0, q != null, "asked only with a card to look at");
            if (q != null)
            {
                Assert.True(q.Cards.SequenceEqual(lib), "those there are");
                Ok(Look(eng, q, Ids(), Ids()));
                Assert.True(Lib(eng).OrderBy(x => x).SequenceEqual(lib.OrderBy(x => x)), "all still in the library");
                _ = Next<LibraryLookRequest>(eng);
            }
            Assert.Equal(n > 0 ? 1 : 0, eng.Log.OfType<LibraryBottomedEvent>().Count(), "no cards left: no event");
            Assert.True(eng.State.Players[0].IsAlive && eng.State.Stack.IsEmpty, "looking at an empty library is not drawing from it (704.5b)");
            Finish(eng);
        }
    }

    /// <summary>903.9b: a commander taken by the look: its owner may put it into the command zone instead of their hand. The rest goes to the
    /// bottom only after that answer, once.</summary>
    [MtgTest]
    public static void Test_E8b_Look_TakesACommander()
    {
        foreach (bool toCommandZone in new[] { true, false })
        {
            var deck = TestHelpers.Deck(("plateau", 25), ("e8_scout", 15));
            var eng = CommandZoneTests.Game(48216, new() { new() { "e8_boss" }, new() }, new() { deck, TestHelpers.Deck(("plateau", 40)) }, 4, Db());
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
            Hand(eng, "e8_scout");
            int key = eng.State.Command.Single();
            GameObject Boss() => eng.State.Objects.Values.Single(o => o.CommanderKey != null);
            Assert.Equal(key, Boss().Id, "setup: in the command zone");
            CommanderZoneChoiceRequest Asked() => eng.Pending as CommanderZoneChoiceRequest ?? throw new Exception("903.9b is asked, got " + eng.Pending?.GetType().Name);
            void Answer(bool yes) { var c = Asked(); Assert.Equal("903.9b", c.Rule, "which rule"); Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(c.RequestId, 0, yes))); }
            eng.TestMoveObject(key, Zone.Library);
            Answer(false);
            while (Lib(eng).Length > 6) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard);
            while (Lib(eng)[3] != Boss().Id) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard);
            var lib = Lib(eng);
            Cast(eng, "e8_scout");
            var q = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
            Assert.True(q.Eligible.SequenceEqual(new[] { Boss().Id }), "the commander is the one Goblin");
            Ok(Look(eng, q, q.Eligible, Ids()));
            Assert.True(Asked().PlayerIndex == 0 && !eng.Log.OfType<LibraryBottomedEvent>().Any() && Lib(eng).SequenceEqual(lib), "nothing moved while asking");
            Answer(toCommandZone);
            _ = Next<LibraryLookRequest>(eng);
            Assert.Equal(toCommandZone ? Zone.Command : Zone.Hand, Boss().Zone, "where it went");
            Assert.True(eng.Log.OfType<LibraryBottomedEvent>().Single().Bottom.OrderBy(x => x).SequenceEqual(lib.Take(3).OrderBy(x => x)), "the other three go to the bottom, once");
            Finish(eng);
        }
    }

    /// <summary>607.2d: a card that chooses a kind of word as it enters and again in an effect list is refused by name (a reference would be
    /// ambiguous); the other kind is fine. The manifest oracle agrees.</summary>
    [MtgTest]
    public static void Test_E8b_SameWordChosenOnEntryAndInAList_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (kind, ok) in new[] { ("creatureType", false), ("color", true) })
        {
            string file = Shape("heralds-horn").Replace("\"effects\":[", "\"effects\":[{\"node\":\"choose\",\"choice\":\"" + kind + "\"},");
            var d = DslLoader.LoadFromJson(file).All.Single();
            Assert.Equal(ok, d.Supported, $"{kind}: {d.UnsupportedReason}");
            if (!ok) Assert.True(d.UnsupportedReason!.Contains("both as the card enters and in an effect list", StringComparison.Ordinal), d.UnsupportedReason!);
            using var doc = System.Text.Json.JsonDocument.Parse(file);
            Assert.Equal(ok, oracle.Check(doc.RootElement.GetProperty("cards")[0].GetRawText(), V).Supported, "the oracle: " + kind);
        }
    }

    /// <summary>607.2d, 608.2h (W4): Herald's Horn in your upkeep, destroyed with its trigger on the stack, still knows its type; a card not of
    /// the type is looked at, can't be taken and stays on top.</summary>
    [MtgTest]
    public static void Test_E8b_Horn_ReadsTheEntryChoice_AlsoWhenGone()
    {
        void Run(string top, bool gone, E8bAblation a)
        {
            var eng = Setup(48212, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_horn", "e8_red");
            eng.TestE8bAblation = a;
            EnterChoosing(eng, "e8_horn");
            _ = Next<ChooseWordRequest>(eng);
            int horn = One(eng, "e8_horn");
            DigTo(eng, d => d == top);
            int card = Lib(eng)[0], hand = eng.State.Players[0].Hand.Length;
            var q = UntilLook(eng, gone ? () => eng.TestMoveObject(horn, Zone.Graveyard) : null);
            Assert.True(eng.State.Step == TurnStep.Upkeep && eng.State.ActivePlayer == 0 && q.Cards.SequenceEqual(new[] { card }), "your upkeep, the top card");
            Assert.Equal(top == "e8_red", q.Eligible.Contains(card), "a Goblin can be taken, another card can't");
            Ok(Look(eng, q, q.Eligible, Ids()));
            if (top == "e8_red") Assert.True(!Lib(eng).Contains(card), "taken"); else Assert.Equal(card, Lib(eng)[0], "it stays on top");
            Finish(eng);
        }
        Run("e8_red", false, E8bAblation.None); Run("e8_red", true, E8bAblation.None); Run("plateau", false, E8bAblation.None);
        B1ProtectionTests.Fails(() => Run("e8_red", true, E8bAblation.EntryChoiceUnread), "ablation: the entry choice is not read");
    }

    /// <summary>607.2d: a Horn that never asked for its type (put onto the battlefield without its entry choice, as after a type-changing effect)
    /// has none: the card is looked at, but no card is "of the chosen type".</summary>
    [MtgTest]
    public static void Test_E8b_Horn_NoTypeChosen_NothingCanBeTaken()
    {
        var eng = Setup(48214, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_horn", "e8_red");
        EnterChoosing(eng, "e8_horn");
        int horn = One(eng, "e8_horn");
        eng = eng.TestFork(eng.State with { Objects = eng.State.Objects.SetItem(horn, O(eng, horn) with { ChosenType = null }) });
        DigTo(eng, d => d == "e8_red");
        int card = Lib(eng)[0];
        var q = UntilLook(eng);
        Assert.True(q.Cards.SequenceEqual(new[] { card }) && q.Eligible.IsEmpty, "a Goblin on top, no type chosen: it can't be taken");
        Assert.False(Look(eng, q, Ids(card), Ids()).Ok, "taking it is refused (I15)");
        Ok(Look(eng, q, Ids(), Ids()));
        Assert.Equal(card, Lib(eng)[0], "it stays on top");
        FuzzTests.ValidateState(eng);
    }

    /// <summary>603.6a, 503.1a (Gathering Stone): the second trigger, at the beginning of your upkeep, looks too, and not in an opponent's.</summary>
    [MtgTest]
    public static void Test_E8b_Stone_UpkeepTrigger()
    {
        var eng = Setup(48215, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_stone", "e8_red");
        EnterChoosing(eng, "e8_stone");
        Ok(Look(eng, Next<LibraryLookRequest>(eng)!, Ids(), Ids())); // as it entered: kept
        DigTo(eng, d => d == "e8_red");
        int entered = eng.State.TurnNumber, mark = eng.Log.Count;
        var q = UntilLook(eng);
        int card = q.Cards.Single();
        Assert.True(eng.State.Step == TurnStep.Upkeep && eng.State.ActivePlayer == 0 && eng.State.TurnNumber > entered, "your next upkeep, not the opponent's");
        Assert.Equal(1, eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "e8_stone"), "one trigger since it entered");
        Ok(Look(eng, q, q.Eligible, Ids()));
        Assert.True(!Lib(eng).Contains(card), "a Goblin: taken");
        Finish(eng);
    }

    /// <summary>Gathering Stone (2025-11-17): as it enters: take it, keep it on top, or put it into your graveyard, a matching card too.</summary>
    [MtgTest]
    public static void Test_E8b_Stone_TakeKeepOrGraveyard()
    {
        foreach (var (top, act) in new[] { ("e8_red", "take"), ("e8_red", "graveyard"), ("plateau", "graveyard"), ("plateau", "keep") })
        {
            var eng = Setup(48213, 2, Array.Empty<string>(), Array.Empty<string>(), "e8_stone", "e8_red");
            Hand(eng, "e8_stone");
            DigTo(eng, d => d == top);
            int card = Lib(eng)[0], gy = eng.State.Players[0].Graveyard.Length;
            EnterChoosing(eng, "e8_stone");
            var q = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
            Assert.True(q.MayGraveyard && q.Eligible.Contains(card) == (top == "e8_red"), "what may be done");
            Assert.False(Look(eng, q, Ids(card), Ids(card)).Ok, "not both");
            Ok(Look(eng, q, act == "take" ? Ids(card) : Ids(), act == "graveyard" ? Ids(card) : Ids()));
            Assert.Equal(act == "keep", Lib(eng)[0] == card, "on top only when kept");
            Assert.Equal(gy + (act == "graveyard" ? 1 : 0), eng.State.Players[0].Graveyard.Length, act);
            Finish(eng);
        }
    }

    // ------------------------------------------------------------------------------------------------ part 3: Dawn of Hope
    private static int HandSize(GameEngine eng) => eng.State.Players[0].Hand.Length;
    private static int Gains(GameEngine eng, int from = 0) => eng.Log.Skip(from).OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "dawn_of_hope");
    private static void Answer(GameEngine eng, bool yes)
    {
        var q = Next<OptionalEffectRequest>(eng) ?? throw new Exception("the payment is offered");
        Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, yes)));
    }
    /// <summary>To player 0's next main phase with an empty pool and `lands` untapped lands (the others tapped).</summary>
    private static void Lands(GameEngine eng, int lands)
    {
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.TurnNumber > t && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Upkeep);
        while (eng.State.Battlefield.Count(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau") < lands) eng.TestMoveObject(Lib(eng).First(x => O(eng, x).DefinitionId == "plateau"), Zone.Battlefield);
        foreach (var id in eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau").Skip(lands).ToArray())
            Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateManaAbility, id)));
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true)); // the mana made in the upkeep is gone (106.4)
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: an empty pool");
        Assert.Equal(lands, eng.State.Battlefield.Count(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau" && !O(eng, x).Tapped), "setup: untapped lands");
    }
    private static void Gain(GameEngine eng, int p = 0) => eng.TestSetLife(p, eng.State.Players[p].Life + 3);

    /// <summary>800.4a (LeaveForced): three players, Dawn of Hope's payment waiting on its mana sources.</summary>
    internal static GameEngine LeaveSetupPay()
    {
        var eng = Setup(48230, 3, new[] { "dawn_of_hope" }, Array.Empty<string>());
        Lands(eng, 3);
        Gain(eng);
        Answer(eng, true);
        if (eng.Pending is not ManaSourcesRequest) throw new Exception("setup: sources are asked");
        return eng;
    }

    /// <summary>118.12, 119.9 (Dawn of Hope 2018-10-05, one payment however much life): from the pool: {2} is spent, then one card is drawn; "no"
    /// does neither; an opponent's gain, a loss and a gain of nothing trigger nothing.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_PayFromThePool()
    {
        void Run(bool yes, E8bAblation a)
        {
            var eng = Setup(48231, 2, new[] { "dawn_of_hope" }, Array.Empty<string>());
            eng.TestE8bAblation = a;
            int mana = eng.State.Players[0].Mana.Total, hand = HandSize(eng);
            Assert.True(mana >= 2, "setup: mana in the pool");
            Gain(eng, 1); eng.TestSetLife(0, eng.State.Players[0].Life - 2); eng.TestSetLife(0, eng.State.Players[0].Life);
            Assert.Equal(0, Gains(eng), "only when you gain life");
            Gain(eng);
            Assert.Equal(1, Gains(eng), "one trigger for three life");
            Answer(eng, yes);
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "asked once");
            Assert.Equal(yes ? mana - 2 : mana, eng.State.Players[0].Mana.Total, "the mana");
            Assert.Equal(hand + (yes ? 1 : 0), HandSize(eng), "one card if you do");
            Finish(eng);
        }
        Run(true, E8bAblation.None); Run(false, E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(true, E8bAblation.PayNothing), "ablation: nothing is paid");
        B1ProtectionTests.Fails(() => Run(true, E8bAblation.LifeEventUnseen), "ablation: the life gain is not seen");
    }

    /// <summary>605.3a, 608.2g: an empty pool: the payer picks mana sources during the resolution; a cancel and a short or doubled answer are
    /// refused and the question stays (I15); nothing is committed before the answer. One land only: not offered (118.3), nothing drawn.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_PayFromSources()
    {
        var eng = Setup(48232, 2, new[] { "dawn_of_hope" }, Array.Empty<string>());
        Lands(eng, 3);
        int hand = HandSize(eng);
        Gain(eng);
        Answer(eng, true);
        var q = eng.Pending as ManaSourcesRequest ?? throw new Exception("sources are asked");
        Assert.True(q.SourceStackId is int s && eng.State.Stack.Any(i => i.StackId == s) && q.HandCardId == null && q.AbilityIndex == null && !q.Cancelable && q.PlayerIndex == 0, "a payment of the resolving ability");
        Assert.True(System.Text.Json.JsonSerializer.Serialize<DecisionRequest>(q).Contains("SourceStackId", StringComparison.Ordinal), "stated when set");
        int mark = eng.Log.Count;
        Assert.False(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, Ids(0))).Ok || eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, Ids(0, 0))).Ok
            || eng.SubmitDecision(new CancelResponse(q.RequestId, 0)).Ok, "too little, the same land twice, a cancel: refused");
        Assert.True(ReferenceEquals(q, eng.Pending) && !eng.Log.Skip(mark).Any(e => e is ObjectTappedEvent or ManaPoolSetEvent), "nothing happened");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested)));
        _ = Next<OptionalEffectRequest>(eng);
        var facts = eng.Log.Skip(mark).ToList();
        Assert.True(facts.OfType<ObjectTappedEvent>().Count(t => t.Tapped) == 2 && facts.FindIndex(e => e is ObjectTappedEvent) < facts.FindIndex(e => e is ManaPoolSetEvent)
            && facts.FindIndex(e => e is ManaPoolSetEvent) < facts.FindIndex(e => e is CardDrawnEvent), "two lands, then the payment, then the card (608.2c)");
        Assert.True(HandSize(eng) == hand + 1 && eng.State.Players[0].Mana.Total == 0, "one card, nothing left over");
        Finish(eng);

        var poor = Setup(48233, 2, new[] { "dawn_of_hope" }, Array.Empty<string>());
        Lands(poor, 1);
        hand = HandSize(poor);
        Gain(poor);
        Assert.True(Gains(poor) == 1 && Next<OptionalEffectRequest>(poor) == null && HandSize(poor) == hand, "one land can't pay {2}: not offered, no card");
        Finish(poor);
    }

    /// <summary>106.6 (W2): mana that may only be spent to cast spells doesn't pay, neither in the pool nor as a source.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_RestrictedManaDoesNotPay()
    {
        foreach (bool inPool in new[] { false, true })
        {
            var eng = Setup(48234, 2, new[] { "dawn_of_hope", "b3_fili" }, Array.Empty<string>());
            Lands(eng, 0);
            if (inPool)
            {
                var pr = (PriorityActionRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "b3_fili"))));
                Assert.Equal(2, eng.State.Players[0].Mana.Total, "setup: two restricted mana");
            }
            int hand = HandSize(eng);
            Gain(eng);
            Assert.True(Gains(eng) == 1 && Next<OptionalEffectRequest>(eng) == null && HandSize(eng) == hand, "not offered");
            Finish(eng);
        }
    }

    /// <summary>605.3b, 701.21a: a Treasure-like source is sacrificed for the payment.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_SacrificedSourcePays()
    {
        var eng = Setup(48235, 2, new[] { "dawn_of_hope", "e8_treasure" }, Array.Empty<string>());
        Lands(eng, 1);
        int hand = HandSize(eng);
        Gain(eng);
        Answer(eng, true);
        var q = eng.Pending as ManaSourcesRequest ?? throw new Exception("sources are asked");
        Assert.Equal(2, q.Suggested.Length, "the land and the artifact");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested)));
        _ = Next<OptionalEffectRequest>(eng);
        Assert.True(HandSize(eng) == hand + 1 && !eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "e8_treasure"), "sacrificed, one card");
        Finish(eng);
    }

    /// <summary>119.9, 616.1: a gain two replacements double (paused for their order) is still one gain.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_ReplacedGainIsOneGain()
    {
        foreach (int doublers in new[] { 1, 2 })
        {
            var eng = Setup(48236, 2, new[] { "dawn_of_hope" }.Concat(Enumerable.Repeat("e8_doubler", doublers)).ToArray(), Array.Empty<string>(), "e8_tonic");
            int life = eng.State.Players[0].Life;
            Cast(eng, "e8_tonic");
            Answer(eng, false);
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "asked once");
            Assert.Equal(life + (doublers == 1 ? 4 : 8), eng.State.Players[0].Life, "doubled");
            Assert.Equal(doublers == 2, eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is ReplacementOrderRequest), "two doublers: their order is asked");
            Assert.Equal(1, Gains(eng), "one gain");
            Finish(eng);
        }
    }

    /// <summary>702.15e, 510.2 (Dawn of Hope 2023-09-01): two creatures with lifelink dealing combat damage: two gains; one dealing damage to two
    /// blockers at once: one gain; one ability damaging each opponent: one gain. An opponent's lifelink: none.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_LifelinkGains()
    {
        int Combat(int attackers, int blockers, bool theirs, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48237, 2, new[] { "dawn_of_hope" }.Concat(Enumerable.Repeat(theirs ? "e8_red" : "e8_link", attackers)).ToArray(), Enumerable.Repeat(theirs ? "e8_link" : "e8_white", blockers).ToArray());
            eng.TestE8bAblation = a;
            var atk = eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId is "e8_link" or "e8_red" && O(eng, x).ControllerIndex == 0).ToArray();
            var blk = eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 1 && O(eng, x).DefinitionId is "e8_link" or "e8_white" && O(eng, x).ControllerIndex == 1).ToArray();
            var dar = TestHelpers.PassToDeclare(eng, 0);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, atk.Select(x => new AttackAssignment(x, 1)).ToImmutableArray())));
            for (int i = 0; i < 100 && eng.State.Step != TurnStep.Main2; i++)
                if (eng.Pending is DeclareBlockersRequest db) Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, 1, blk.Select(x => new BlockAssignment(x, atk[0])).ToImmutableArray())));
                else if (eng.Pending is OrderBlockersRequest ob) Ok(eng.SubmitDecision(new OrderBlockersResponse(ob.RequestId, ob.PlayerIndex, ob.BlockerIds)));
                else if (eng.Pending is OptionalEffectRequest oq) Ok(eng.SubmitDecision(new OptionalEffectResponse(oq.RequestId, 0, false)));
                else if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                else TestHelpers.AutoHandleNonPriority(eng);
            Finish(eng);
            return Gains(eng);
        }
        Assert.Equal(2, Combat(2, 0, false), "two sources: two gains");
        Assert.Equal(1, Combat(1, 2, false), "one source, two blockers: one gain");
        Assert.Equal(0, Combat(1, 1, true), "an opponent's lifelink");
        B1ProtectionTests.Fails(() => Assert.Equal(2, Combat(2, 0, false, E8bAblation.LifelinkUnseen), "x"), "ablation: lifelink is not seen");
        B1ProtectionTests.Fails(() => Assert.Equal(1, Combat(1, 2, false, E8bAblation.GainPerDamage), "x"), "ablation: one gain per damaged creature");

        var three = Setup(48238, 3, new[] { "dawn_of_hope", "e8_linkping" }, Array.Empty<string>());
        int cat = One(three, "e8_linkping"), life = three.State.Players[0].Life;
        var d3 = TestHelpers.PassToDeclare(three, 0);
        Ok(three.SubmitDecision(new DeclareAttackersResponse(d3.RequestId, 0, ImmutableArray.Create(new AttackAssignment(cat, 1)))));
        _ = Next<OptionalEffectRequest>(three);
        Assert.True(Gains(three) == 1 && three.State.Players[0].Life == life + 2, "each opponent damaged at once: one gain of two");
        Finish(three);
    }

    /// <summary>Dawn of Hope's payment with two colours in the pool: how to pay is asked (800.4a, LeaveForced: three players).</summary>
    internal static GameEngine LeaveSetupHowToPay() => HowToPay(3);
    private static GameEngine HowToPay(int players)
    {
        var eng = Setup(48240, players, new[] { "dawn_of_hope", "e8_prism" }, Array.Empty<string>());
        if (eng.State.Players[0].Mana.Green == 0) // the setup may have tapped it with the lands
            Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "e8_prism"))));
        Assert.True(eng.State.Players[0].Mana.Green == 1 && eng.State.Players[0].Mana.Total >= 3, "setup: two colours in the pool");
        Gain(eng);
        Answer(eng, true);
        if (eng.Pending is not AbilityManaPaymentRequest) throw new Exception("setup: how to pay is asked");
        return eng;
    }

    /// <summary>118.12, 107.4b: a pool that can pay {2} in more than one way: the payer says which mana; nothing is spent before, a bad index and a
    /// cancel are refused (I15), each answer spends what it says. A bystander leaving changes nothing (W1).</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_HowToPayIsAsked()
    {
        var seen = new HashSet<int>();
        for (int i = 0, n = 1; i < n; i++)
        {
            var eng = HowToPay(i == 0 ? 3 : 2);
            var q = (AbilityManaPaymentRequest)eng.Pending!;
            n = q.Options.Length;
            Assert.True(n > 1 && q.AbilityIndex == -1 && q.PlayerIndex == 0 && eng.State.Stack.Any(x => x.StackId == q.SourceStackId), "a payment of the resolving ability, more than one way");
            var pool = eng.State.Players[0].Mana; int hand = HandSize(eng), mark = eng.Log.Count;
            Assert.False(eng.SubmitDecision(new AbilityManaPaymentResponse(q.RequestId, 0, n)).Ok || eng.SubmitDecision(new AbilityManaPaymentResponse(q.RequestId, 0, -1)).Ok
                || eng.SubmitDecision(new CancelResponse(q.RequestId, 0)).Ok, "no such way, a cancel: refused");
            if (i == 0) eng.LeavePlayer(2);
            Assert.True(ReferenceEquals(q, eng.Pending) && eng.State.Players[0].Mana == pool && !eng.Log.Skip(mark).Any(e => e is ManaPoolSetEvent or CardDrawnEvent), "nothing happened yet");
            Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(q.RequestId, 0, i)));
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "asked once");
            var after = eng.State.Players[0].Mana;
            Assert.True(after.Green == pool.Green - q.Options[i].Green && after.Red == pool.Red - q.Options[i].Red && after.White == pool.White - q.Options[i].White && after.Total == pool.Total - 2, "the mana chosen");
            Assert.Equal(hand + 1, HandSize(eng), "one card");
            seen.Add(q.Options[i].Green);
            Finish(eng);
        }
        Assert.Equal(2, seen.Count, "with and without the green mana");
    }

    /// <summary>D67, I24 (walkthrough §2): a combat preview with Dawn of Hope's trigger already on the stack: the sandbox pays with the suggested
    /// sources, or the first way, and names it; the game and the payer are untouched. A trigger made inside the preview is left out (it draws).</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_PreviewWithTheTriggerOnTheStack()
    {
        foreach (bool pool in new[] { false, true })
        {
            var eng = Setup(48241, 2, new[] { "dawn_of_hope", "e8_prism", "e8_red" }, Array.Empty<string>());
            if (!pool) Lands(eng, 3);
            else if (eng.State.Players[0].Mana.Green == 0) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "e8_prism"))));
            Gain(eng);
            // the queued trigger goes on the stack at the next priority (603.3)
            for (int i = 0; i < 10 && eng.State.Stack.IsEmpty; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)));
            Assert.True(eng.Pending is PriorityActionRequest && eng.State.Stack.Length == 1, "setup: the trigger waits on the stack");
            int red = One(eng, "e8_red");
            var pv = PreviewTests.Preview(eng, 0, PreviewTests.Attack(0, new[] { (red, 1) }));
            Assert.True(pv.Legal && pv.Complete, "the run finishes: " + PreviewTests.Describe(pv));
            Assert.Equal(1, pv.Choices.Count(c => c.Rule == "118.12" && c.Seat == 0 && c.What.Contains(pool ? "the first way to pay it" : "suggested sources", StringComparison.Ordinal)), "the payment is named: " + PreviewTests.Describe(pv));
            Finish(eng);
        }
    }

    /// <summary>800.4a (W1): the only source that could pay belonged to a player who leaves while the payment waits: it counts as declined. With
    /// sources of your own left, you are asked again.</summary>
    [MtgTest]
    public static void Test_E8b_Dawn_TheSourcesOwnerLeaves()
    {
        foreach (int own in new[] { 1, 2 })
        {
            var eng = Setup(48239, 3, new[] { "dawn_of_hope" }, new[] { "e8_treasure" });
            Lands(eng, own);
            int art = One(eng, "e8_treasure", 1);
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, art, "e8_treasure", "setController", 0, 0, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(art), ControllerPlayer: 0, CreatedTurn: eng.State.TurnNumber));
            int hand = HandSize(eng);
            Gain(eng);
            Answer(eng, true);
            var q = eng.Pending as ManaSourcesRequest ?? throw new Exception("sources are asked");
            Assert.True(q.Options.Any(o => o.ObjectId == art), "setup: their artifact is on offer");
            eng.LeavePlayer(1);
            if (own == 2)
            {
                var again = eng.Pending as ManaSourcesRequest ?? throw new Exception("asked again");
                Assert.True(again.RequestId != q.RequestId && again.SourceStackId == q.SourceStackId && !again.Options.Any(o => o.ObjectId == art), "a new question without it");
                Ok(eng.SubmitDecision(new ManaSourcesResponse(again.RequestId, 0, again.Suggested)));
            }
            _ = Next<OptionalEffectRequest>(eng);
            Assert.Equal(hand + (own == 2 ? 1 : 0), HandSize(eng), own == 2 ? "paid with your own lands" : "nothing can pay: declined, no card");
            Finish(eng);
        }
    }

    // ------------------------------------------------------------------------------------------------ part 4: Ancestral Katana
    private static int? Host(GameEngine eng, int eq) => EffectHooks.HostOf(O(eng, eq), eng.State)?.Id;
    private static void Attack(GameEngine eng, params int[] who)
    {
        if (eng.Pending is not DeclareAttackersRequest) TestHelpers.PassToDeclare(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, who.Select(x => new AttackAssignment(x, 1)).ToImmutableArray())));
    }
    private static int Queued(GameEngine eng, string name) => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName == name);
    private const string KatanaReflex = "Ancestral Katana reflexive";
    /// <summary>To the moment the reflexive ability is on the stack and player 0 has priority.</summary>
    private static bool ReflexOnStack(GameEngine eng)
        => eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && eng.State.Stack.Any(s => s.TriggerName == KatanaReflex);

    /// <summary>603.12, 603.12a, 118.12 (Ancestral Katana 2022-02-18): paying makes a second triggered ability, put on the stack at the next
    /// priority, so players can respond; it cites the payment and carries the attacker (I7); it attaches the Katana. "No": neither. Two
    /// attackers, or an attacker of another type: no trigger. The Equipment stays when the ability's creature attacks with it attached (701.3b).</summary>
    [MtgTest]
    public static void Test_E8b_Katana_WhenYouDo()
    {
        void Run(string who, bool yes, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48250, 2, new[] { "ancestral_katana", who, "e8_red" }, Array.Empty<string>());
            eng.TestE8bAblation = a;
            int kat = One(eng, "ancestral_katana"), sam = One(eng, who);
            Lands(eng, 2);
            Attack(eng, sam);
            Answer(eng, yes);
            if (eng.Pending is ManaSourcesRequest q) { Assert.True(yes, "asked only when paying"); Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested))); }
            Assert.Equal(yes ? 1 : 0, Queued(eng, KatanaReflex), "one reflexive trigger, only if paid");
            if (yes)
            {
                Assert.True(ReflexOnStack(eng) && Host(eng, kat) == null, "players may respond; nothing is attached yet");
                var t = eng.Log.OfType<TriggerQueuedEvent>().Single(x => x.Trigger.TriggerName == KatanaReflex).Trigger;
                Assert.True(eng.Log[t.TriggeringEventSeq] is ManaPoolSetEvent && t.Pump?.TriggerObject == sam, "it cites the payment and carries the attacker");
            }
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "asked once");
            Assert.Equal(yes ? sam : (int?)null, Host(eng, kat), "attached if you paid");
            Assert.Equal(yes ? (4, 3) : (2, 2), EffectHooks.LayeredPT(O(eng, sam), eng.State, eng.Cards), "+2/+1");
            Finish(eng);
        }
        Run("e8_samurai", true); Run("e8_warrior", true); Run("e8_samurai", false);
        B1ProtectionTests.Fails(() => Run("e8_samurai", true, E8bAblation.NoReflexive), "ablation: no reflexive trigger");
        B1ProtectionTests.Fails(() => Run("e8_samurai", false, E8bAblation.ReflexiveUnpaid), "ablation: it triggers without the payment");

        foreach (bool two in new[] { true, false })
        {
            var eng = Setup(48251, 2, new[] { "ancestral_katana", "e8_samurai", "e8_red" }, Array.Empty<string>());
            Lands(eng, 2);
            Attack(eng, two ? new[] { One(eng, "e8_samurai"), One(eng, "e8_red") } : new[] { One(eng, "e8_red") });
            Assert.True(Next<OptionalEffectRequest>(eng) == null && !eng.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "ancestral_katana"), "not alone, or neither a Samurai nor a Warrior");
            Finish(eng);
        }
        // nothing to pay with: not offered, no second trigger (118.3)
        var poor = Setup(48252, 2, new[] { "ancestral_katana", "e8_samurai" }, Array.Empty<string>());
        Lands(poor, 0);
        Attack(poor, One(poor, "e8_samurai"));
        Assert.True(Next<OptionalEffectRequest>(poor) == null && Queued(poor, KatanaReflex) == 0 && poor.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "ancestral_katana"), "triggered, but it can't be paid");
        Finish(poor);
    }

    /// <summary>603.2d, 603.12 (review b87e790): with "triggers an additional time" for Equipment, the Katana's attack trigger triggers twice and each
    /// asks for its own {1}; each "when you do" triggers once, not twice. Paying once: one.</summary>
    [MtgTest]
    public static void Test_E8b_Katana_WhenYouDo_NotDoubled()
    {
        foreach (bool both in new[] { true, false })
        {
            var eng = Setup(48255, 2, new[] { "ancestral_katana", "e8_samurai", "e8_echo_eq" }, Array.Empty<string>());
            int sam = One(eng, "e8_samurai");
            Lands(eng, 3);
            Attack(eng, sam);
            Assert.Equal(2, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "ancestral_katana" && t.Trigger.TriggerName != KatanaReflex), "the attack trigger twice (603.2d)");
            foreach (bool yes in new[] { true, both })
            {
                Answer(eng, yes);
                if (eng.Pending is ManaSourcesRequest q) Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested)));
            }
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "asked twice");
            Assert.Equal(both ? 2 : 1, Queued(eng, KatanaReflex), "one 'when you do' for each payment, never two");
            Assert.Equal((int?)sam, Host(eng, One(eng, "ancestral_katana")), "attached");
            Finish(eng);
        }
    }

    // ------------------------------------------------------------------------------------------------ part 6: Dáin's Company
    /// <summary>The card itself: lifelink only beside another Dwarf (611.3a), then its look: a Dwarf or Equipment card taken, the rest bottomed; nothing
    /// taken is allowed; with Dwarves' triggers doubled (603.2d) it looks twice, the second time at the next four.</summary>
    [MtgTest]
    public static void Test_E8b_Company()
    {
        bool Link(GameEngine e, int id) => EffectHooks.HasKeyword(O(e, id), "lifelink", e.State, e.Cards);
        foreach (bool take in new[] { true, false })
        {
            var eng = Setup(48270, 2, Array.Empty<string>(), new[] { "e8_dwarf" }, "e8_company", "e8_dwarf", "e8_red", "e8_sword");
            _ = Hand(eng, "e8_company");
            DigTo(eng, d => d == "e8_sword");
            var lib = Lib(eng);
            Cast(eng, "e8_company");
            var q = Next<LibraryLookRequest>(eng) ?? throw new Exception("a look is asked");
            Assert.True(q.Cards.SequenceEqual(lib.Take(4)) && q.Eligible.SequenceEqual(lib.Take(4).Where(x => O(eng, x).DefinitionId is "e8_dwarf" or "e8_sword" or "e8_company")), "the top four; Dwarf and Equipment cards");
            int co = One(eng, "e8_company"), hand = HandSize(eng);
            Assert.False(Link(eng, co), "their Dwarf doesn't count, nor does it count itself");
            Ok(Look(eng, q, take ? Ids(lib[0]) : Ids(), Ids()));
            Assert.Equal(hand + (take ? 1 : 0), HandSize(eng), "taken or not");
            Assert.True(Lib(eng).Length == lib.Length - (take ? 1 : 0) && Lib(eng).Take(lib.Length - 4).SequenceEqual(lib.Skip(4)), "the rest are on the bottom");
            _ = Next<LibraryLookRequest>(eng);
            int dwarf = Hand(eng, "e8_dwarf");
            eng.TestMoveObject(dwarf, Zone.Battlefield);
            Assert.True(Link(eng, co) && !Link(eng, One(eng, "e8_dwarf")), "lifelink beside another Dwarf, for itself only");
            eng.TestMoveObject(One(eng, "e8_dwarf"), Zone.Graveyard);
            Assert.False(Link(eng, co), "and no longer");
            Finish(eng);
        }
        var two = Setup(48271, 2, new[] { "e8_echo_dw" }, Array.Empty<string>(), "e8_company");
        _ = Hand(two, "e8_company");
        var l = Lib(two);
        Cast(two, "e8_company");
        foreach (int skip in new[] { 0, 4 })
        {
            var q = Next<LibraryLookRequest>(two) ?? throw new Exception("two looks");
            Assert.True(q.Cards.SequenceEqual(l.Skip(skip).Take(4)), "the first four went to the bottom before the second look");
            Ok(Look(two, q, Ids(), Ids()));
        }
        Assert.True(Next<LibraryLookRequest>(two) == null, "twice, not more");
        Finish(two);
    }

    /// <summary>400.7, 608.2b, 701.3b: in response to the reflexive ability the creature or the Equipment leaves: nothing is attached, nothing
    /// is asked, and the mana stays spent.</summary>
    [MtgTest]
    public static void Test_E8b_Katana_GoneInResponse()
    {
        foreach (bool creature in new[] { true, false })
        {
            var eng = Setup(48253, 2, new[] { "ancestral_katana", "e8_samurai" }, Array.Empty<string>());
            int kat = One(eng, "ancestral_katana"), sam = One(eng, "e8_samurai");
            Lands(eng, 1);
            Attack(eng, sam);
            Answer(eng, true);
            if (eng.Pending is ManaSourcesRequest q) Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested)));
            Assert.True(ReflexOnStack(eng), "setup: the second ability waits");
            eng.TestMoveObject(creature ? sam : kat, Zone.Graveyard);
            Assert.True(Next<OptionalEffectRequest>(eng) == null, "nothing asked");
            Assert.False(eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == kat), "nothing is attached");
            Finish(eng);
        }
    }

    /// <summary>I24, D67: the preview pays with the suggested sources, runs the second ability and shows the bonus; the game does the same.</summary>
    [MtgTest]
    public static void Test_E8b_Katana_Preview()
    {
        var eng = Setup(48254, 2, new[] { "ancestral_katana", "e8_samurai" }, new[] { "e8_white" });
        int sam = One(eng, "e8_samurai");
        Lands(eng, 1);
        TestHelpers.PassToDeclare(eng, 0);
        var p = PreviewTests.Attack(0, new[] { (sam, 1) });
        var pv = PreviewTests.Preview(eng, 0, p);
        Assert.True(pv.Legal && pv.Complete && pv.Flags.All(f => f.Kind == "NoOtherActions") && pv.Choices.Any(c => c.Rule == "118.12"), "complete, nothing left out, the payment named: " + PreviewTests.Describe(pv));
        PreviewTests.SameAsTheGame(pv, eng, PreviewTests.PlayLikePreview(eng, p), "Katana");
        Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ part 5: Brainstone
    /// <summary>800.4a (LeaveForced): three players, Brainstone waiting on the two cards.</summary>
    internal static GameEngine LeaveSetupPutBack() => Brain(48263, 3, -1);
    private static GameEngine Brain(ulong seed, int players, int handBefore, E8bAblation a = E8bAblation.None)
    {
        var eng = Setup(seed, players, new[] { "brainstone" }, Array.Empty<string>());
        eng.TestE8bAblation = a;
        while (handBefore >= 0 && HandSize(eng) > handBefore) eng.TestMoveObject(eng.State.Players[0].Hand[0], Zone.Graveyard);
        while (handBefore == 0 && Lib(eng).Length > 1) eng.TestMoveObject(Lib(eng)[0], Zone.Graveyard); // one card left to draw
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "brainstone"))));
        for (int i = 0; i < 20 && !eng.State.IsGameOver && eng.Pending is not ChooseObjectsRequest && !(handBefore == 0 && eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest); i++)
            if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng);
        return eng;
    }

    /// <summary>401.4, 608.2c (Brainstone): draw three, then two cards of your hand on top, the first chosen on top; the options are your whole hand
    /// now; a wrong count, a doubled or foreign card and a cancel are refused (I15); no other seat is asked or shown a card (W5).</summary>
    [MtgTest]
    public static void Test_E8b_Brainstone_OrderIsYours()
    {
        void Run(E8bAblation a)
        {
            var eng = Brain(48261, 2, 2, a);
            var q = eng.Pending as ChooseObjectsRequest ?? throw new Exception("the cards are asked");
            Assert.True(q.Ordered && q.Count == 2 && q.PlayerIndex == 0 && q.Options.SequenceEqual(eng.State.Players[0].Hand) && q.Options.Length == 5, "two of five, in order");
            Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "brainstone") && eng.PendingFor(1) is not ChooseObjectsRequest, "sacrificed; the other seat sees no question");
            var other = eng.ViewFor(1);
            string seen = System.Text.Json.JsonSerializer.Serialize(other);
            Assert.True(other.Seats[0].HandSize == 5 && eng.PendingFor(1) == null && !q.Options.Any(x => System.Text.RegularExpressions.Regex.IsMatch(seen, "ObjectId\":" + x + "\\b")), "the other seat's view: five cards, none of them named");
            int x0 = q.Options[4], x1 = q.Options[0], lib = Lib(eng).Length;
            Assert.False(eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, Ids(x0))).Ok || eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, Ids(x0, x0))).Ok
                || eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, Ids(x0, Lib(eng)[0]))).Ok || eng.SubmitDecision(new CancelResponse(q.RequestId, 0)).Ok, "refused");
            int mark = eng.Log.Count;
            Ok(eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, Ids(x0, x1))));
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().ToList();
            Assert.True(mv.Count == 2 && Lib(eng).Length == lib + 2 && HandSize(eng) == 3, "two cards moved");
            Assert.True(Lib(eng)[0] == mv.Single(m => m.OldObjectId == x0).NewObject.Id && Lib(eng)[1] == mv.Single(m => m.OldObjectId == x1).NewObject.Id, "the first chosen is on top");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.PutBackUnordered), "ablation: the order is reversed");
    }

    /// <summary>609.3, 121.4, 704.3: an empty hand and one card in the library: that one card is drawn and put back with no question, and only then
    /// is the game lost for the draws that found no card.</summary>
    [MtgTest]
    public static void Test_E8b_Brainstone_AsMuchAsPossible()
    {
        var eng = Brain(48262, 2, 0);
        Assert.True(!eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is ChooseObjectsRequest) && eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.FromZone == Zone.Hand && m.NewObject.Zone == Zone.Library), "one card, no question");
        Assert.True(eng.State.IsGameOver && HandSize(eng) == 0, "then the loss");
        Finish(eng);
    }

    /// <summary>105.4, 611.2c, 702.16a: only the white creatures you control as it resolves; one that turns white later doesn't get it
    /// (Brave the Elements 2009-10-01).</summary>
    [MtgTest]
    public static void Test_E8b_Brave_ColourChosenGroupLocked()
    {
        void Run(E8bAblation a)
        {
            var eng = Setup(48202, 2, new[] { "e8_white", "e8_red" }, new[] { "e8_white" }, "brave_the_elements");
            eng.TestE8bAblation = a;
            int w = One(eng, "e8_white"), r = One(eng, "e8_red"), theirs = One(eng, "e8_white", 1);
            Cast(eng, "brave_the_elements");
            Word(eng, "color", "R");
            _ = Next<ChooseWordRequest>(eng);
            Assert.True(Prot(eng, w, "R") && !Prot(eng, w, "W"), "the white creature has protection from red only");
            Assert.True(!Prot(eng, r, "R") && !Prot(eng, theirs, "R"), "not the red one, not an opponent's");
            Assert.True(eng.State.ContinuousEffects.Last().AffectedIds!.Value.SequenceEqual(new[] { w }), "the group is fixed (611.2c)");
            // it turns white later (105.3): still not in the group
            eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, r, "e8_red", "changeColors", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(r), CreatedTurn: eng.State.TurnNumber, Colors: ImmutableArray.Create("W")));
            Assert.True(EffectHooks.EffectiveColors(O(eng, r), eng.State, eng.Cards).SequenceEqual(new[] { "W" }) && !Prot(eng, r, "R"), "white now, no protection");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.WordUnbound), "ablation: the chosen colour is not read");
    }

    /// <summary>608.2c, 122.1: the counter, then the colour, then protection on the same creature; a colourless
    /// Equipment stays (702.16d reads the colour), and a target gone asks nothing (608.2b).</summary>
    [MtgTest]
    public static void Test_E8b_Feat_CounterThenProtection_TargetGoneAsksNothing()
    {
        void Run(E8bAblation a)
        {
            var eng = Setup(48203, 2, new[] { "e8_red", "e8_sword" }, Array.Empty<string>(), "feat_of_resistance");
            eng.TestE8bAblation = a;
            int r = One(eng, "e8_red"), sword = One(eng, "e8_sword");
            B1ProtectionTests.Equip(eng, sword, r);
            Cast(eng, "feat_of_resistance", r);
            _ = Next<ChooseWordRequest>(eng);
            Assert.Equal(1, O(eng, r).PlusOneCounters, "the counter comes first (608.2c)");
            Word(eng, "color", "B");
            _ = Next<ChooseWordRequest>(eng);
            Assert.True(Prot(eng, r, "B"), "protection from black");
            Assert.Equal<int?>(r, O(eng, sword).AttachedTo?.Id, "a colourless Equipment stays (702.16d)");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.NoSpellListCounter), "ablation: the list's counter is not put");

        var gone = Setup(48204, 2, new[] { "e8_red" }, Array.Empty<string>(), "feat_of_resistance");
        int g = One(gone, "e8_red");
        Cast(gone, "feat_of_resistance", g);
        gone.TestMoveObject(g, Zone.Graveyard);
        Assert.True(Next<ChooseWordRequest>(gone) == null, "the target is gone: nothing happens, nothing is asked (608.2b)");
        Finish(gone);
    }

    /// <summary>702.16d, 704.5n: the colour of your own Equipment makes it fall off; it stays on the battlefield. Another colour leaves it on.
    /// (An Aura of the chosen colour goes to the graveyard, 704.5m: no Aura can load yet, EnchantmentTests P2, so nothing to test here.)</summary>
    [MtgTest]
    public static void Test_E8b_Feat_YourOwnEquipmentOfTheChosenColourFallsOff()
    {
        bool StaysOn(string color, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48206, 2, new[] { "e8_red", "e8_blacksword" }, Array.Empty<string>(), "feat_of_resistance");
            eng.TestE8bAblation = a;
            int r = One(eng, "e8_red"), sword = One(eng, "e8_blacksword");
            B1ProtectionTests.Equip(eng, sword, r);
            Assert.Equal<int?>(r, B1ProtectionTests.HostOf(eng, sword), "equipped");
            Cast(eng, "feat_of_resistance", r);
            Word(eng, "color", color);
            _ = Next<ChooseWordRequest>(eng);
            Assert.Equal(Zone.Battlefield, O(eng, sword).Zone, "the Equipment stays on the battlefield (704.5n)");
            bool on = B1ProtectionTests.HostOf(eng, sword) == r;
            Assert.Equal(!on, eng.Log.OfType<StateBasedActionsEvent>().Any(x => x.Actions.Any(y => y.Rule == "704.5n" && y.ObjectId == sword)), "by a state-based action");
            Finish(eng);
            return on;
        }
        Assert.False(StaysOn("B"), "black chosen: your black Equipment falls off");
        Assert.True(StaysOn("G"), "green chosen: it stays");
        B1ProtectionTests.Fails(() => Assert.False(StaysOn("B", E8bAblation.WordUnbound), "it stayed on"), "ablation: the chosen colour is not read");
    }

    /// <summary>510.2, 603.2, 608.2d: Orcrist itself, equipped, through real combat damage: a type is chosen as the trigger resolves, then one Treasure for
    /// each creature you control of it. Blocked, it deals no damage to a player: no trigger.</summary>
    [MtgTest]
    public static void Test_E8b_Orcrist_RealCombatDamage()
    {
        foreach (bool blocked in new[] { false, true })
        {
            var eng = Setup(48207, 2, new[] { "orcrist_goblin_cleaver", "e8_white", "e8_red", "e8_white" }, new[] { "e8_link" });
            int orc = One(eng, "orcrist_goblin_cleaver"), atk = One(eng, "e8_white");
            B1ProtectionTests.Equip(eng, orc, atk);
            var db = B1ProtectionTests.AttackAndGetBlockers(eng, atk);
            Assert.True(db != null, "blockers are asked");
            Ok(eng.SubmitDecision(new DeclareBlockersResponse(db!.RequestId, 1, blocked
                ? System.Collections.Immutable.ImmutableArray.Create(new BlockAssignment(One(eng, "e8_link", 1), atk)) : System.Collections.Immutable.ImmutableArray<BlockAssignment>.Empty)));
            for (int i = 0; i < 60 && eng.Pending is not ChooseWordRequest && eng.State.Step != TurnStep.Main2; i++)
                if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                else TestHelpers.AutoHandleNonPriority(eng);
            Assert.Equal(!blocked, eng.Pending is ChooseWordRequest, blocked ? "a 4/4 trampler blocked by toughness 5: no damage to a player, no question" : "damage to a player: a type is asked");
            if (!blocked)
            {
                Assert.Equal(TurnStep.CombatDamage, eng.State.Step, "in the combat damage step");
                Word(eng, "creatureType", "Goblin");
                _ = Next<ChooseWordRequest>(eng);
            }
            Assert.Equal(blocked ? 0 : 3, eng.State.Battlefield.Count(x => O(eng, x).IsToken && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Treasure"), "three Goblins: three Treasures");
            Finish(eng);
        }
    }

    /// <summary>608.2d, 608.2h, 111.10a: one Treasure per creature you control of the chosen type; none for a type you don't have.</summary>
    [MtgTest]
    public static void Test_E8b_Orcrist_TreasurePerCreatureOfTheChosenType()
    {
        int Made(string type, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48205, 2, new[] { "e8_white", "e8_red" }, new[] { "e8_white" }, "e8_census");
            eng.TestE8bAblation = a;
            Cast(eng, "e8_census");
            Word(eng, "creatureType", type);
            _ = Next<ChooseWordRequest>(eng);
            Finish(eng);
            return eng.State.Battlefield.Count(x => O(eng, x).IsToken && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Treasure");
        }
        Assert.Equal(2, Made("Goblin"), "two Goblins, not the opponent's");
        Assert.Equal(0, Made("Dwarf"), "no Dwarf: no Treasure");
        B1ProtectionTests.Fails(() => Assert.Equal(2, Made("Goblin", E8bAblation.WordUnbound), "x"), "ablation: the chosen type is not read");
    }

    /// <summary>The loader and the manifest oracle agree on every one-step mutation of the shape files; the loader never throws.</summary>
    [MtgTest]
    public static void Test_E8b_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "self", "each", "target", "permanent", "color", "creatureType", "choose", "protection", "flying", "W", "p1p1", "hone", "grantKeyword", "createToken", "lookTop", "top", "topOrGraveyard", "bottomRandom", "card", "pay", "reflexive", "triggerObject", "attach", "hand", "libraryTop", "chosen", "moveZone" };
        void Compare(string card, string v, string what)
        {
            cells++;
            var o = oracle.Check(card, v);
            CardDefinition d;
            try { d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(); }
            catch (Exception ex) { bad.Add($"{what} at {v}: the loader throws {ex.GetType().Name}"); return; }
            if (d.Supported != o.Supported) bad.Add($"{d.Id} {what} at {v}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
        }
        foreach (var f in ShapeFiles)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(Shape(f));
            string card = doc.RootElement.GetProperty("cards")[0].GetRawText();
            foreach (var v in new[] { "0.35", "0.36", V }) Compare(card, v, "whole");
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words, everywhere: true))
                if (f is not ("heralds-horn" or "gathering-stone") || what.Contains(".effects", StringComparison.Ordinal)) // the entry choice and the cost modifier are older shapes with their own older gaps
                    Compare(mutant, V, what);
        }
        Assert.True(cells > 200 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(6)));
    }
}
