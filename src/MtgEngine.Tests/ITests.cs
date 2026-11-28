using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice I (ruling 8217061; walkthrough 2026-11-27-library-search): searching a library (CR 701.23), reveal, every
/// destination, failing to find, the shuffle (701.24), the seven deck cards as real v0.15 data (text from the compiler's data,
/// ruling 8217061 Q5). Every scenario validates state and asserts replay-from-log equality.</summary>
public static class ITests
{
    private static string Spell(string id, string name, string cost, string text, string search)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Sorcery\"],\"text\":\"" + text
           + "\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"search\"," + search + "}]}}";
    internal static readonly string Cultivate = Spell("cultivate", "Cultivate", "{2}{G}", "Search your library for up to two basic land cards, reveal those cards, put one onto the battlefield tapped and the other into your hand, then shuffle.",
        "\"filter\":{\"of\":\"card\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"count\":2,\"upTo\":true,\"reveal\":true,\"destinations\":[\"battlefieldTapped\",\"hand\"],\"shuffle\":\"after\"");
    private static readonly string RampantGrowth = Spell("rampant_growth", "Rampant Growth", "{1}{G}", "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.",
        "\"filter\":{\"of\":\"card\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"destination\":\"battlefieldTapped\",\"shuffle\":\"after\"");
    private static readonly string SylvanTutor = Spell("sylvan_tutor", "Sylvan Tutor", "{G}", "Search your library for a creature card, reveal it, then shuffle and put that card on top.",
        "\"filter\":{\"of\":\"card\",\"types\":[\"Creature\"]},\"reveal\":true,\"destination\":\"libraryTop\",\"shuffle\":\"beforePlacing\"");
    private static readonly string SteelshapersGift = Spell("steelshapers_gift", "Steelshaper's Gift", "{W}", "Search your library for an Equipment card, reveal that card, put it into your hand, then shuffle.",
        "\"filter\":{\"of\":\"card\",\"subtypes\":[\"Equipment\"]},\"reveal\":true,\"destination\":\"hand\",\"shuffle\":\"after\"");
    private static readonly string OpenTheArmory = Spell("open_the_armory", "Open the Armory", "{1}{W}", "Search your library for an Aura or Equipment card, reveal it, put it into your hand, then shuffle.",
        "\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Aura\",\"Equipment\"]},\"reveal\":true,\"destination\":\"hand\",\"shuffle\":\"after\"");
    // 701.23d: no stated quality, so the searcher must find one (a test card; no deck card has this shape).
    private static readonly string AnyCard = Spell("i_any_card", "Test Seek", "{G}", "Search your library for a card, put it into your hand, then shuffle.",
        "\"filter\":{\"of\":\"card\"},\"destination\":\"hand\",\"shuffle\":\"after\"");
    private static readonly string DwarvenRecruiter = "{\"id\":\"dwarven_recruiter\",\"oracleId\":\"dwarven_recruiter\",\"name\":\"Dwarven Recruiter\",\"manaCost\":\"{2}{R}\",\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"],\"power\":2,\"toughness\":2,"
        + "\"text\":\"When this creature enters, search your library for any number of Dwarf cards, reveal them, then shuffle and put those cards on top in any order.\",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"subtypes\":[\"Dwarf\"]},\"anyNumber\":true,\"reveal\":true,\"destination\":\"libraryTop\",\"shuffle\":\"beforePlacing\"}]}]}";
    private static readonly string AridMesa = "{\"id\":\"arid_mesa\",\"oracleId\":\"arid_mesa\",\"name\":\"Arid Mesa\",\"types\":[\"Land\"],\"text\":\"{T}, Pay 1 life, Sacrifice this land: Search your library for a Mountain or Plains card, put it onto the battlefield, then shuffle.\","
        + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"payLife\",\"amount\":1},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],"
        + "\"effects\":[{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Mountain\",\"Plains\"]},\"destination\":\"battlefield\",\"shuffle\":\"after\"}]}]}";
    private static string Simple(string id, string types, string subtypes, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[" + types + "],\"subtypes\":[" + subtypes + "]" + extra + ",\"abilities\":[]}";
    private static readonly string Dwarf = Simple("i_dwarf", "\"Creature\"", "\"Dwarf\"", ",\"power\":1,\"toughness\":1");
    private static readonly string Sword = Simple("i_sword", "\"Artifact\"", "\"Equipment\"");
    // 616.1 both orders: a basic land with two entry replacements (C1's Flip shape on a land).
    private static readonly string FlipForest = "{\"id\":\"i_flip_forest\",\"oracleId\":\"i_flip_forest\",\"name\":\"Flip Forest\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Forest\"],\"abilities\":["
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"},"
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterUntapped\"},\"duration\":\"indefinite\"}]}";
    private static readonly string Drain = Spell("i_drain", "Test Drain", "{0}", "You lose 19 life.", "").Replace("{\"node\":\"search\",}", "{\"node\":\"loseLife\",\"target\":{\"controller\":\"you\",\"of\":\"player\"},\"amount\":19}");

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var docs = new[] { Cultivate, RampantGrowth, SylvanTutor, SteelshapersGift, OpenTheArmory, AnyCard, DwarvenRecruiter, AridMesa, Dwarf, Sword, FlipForest, Drain };
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.15\",\"cards\":[" + string.Join(",", docs) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau (Mountain Plains, nonbasic)
        return new CardDatabase(merged.Values);
    }
    internal static IEnumerable<CardDefinition> FuzzLoad() => Build().All.Where(d => d.Id is "cultivate" or "rampant_growth" or "dwarven_recruiter" or "i_dwarf");

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>A game where player 0 holds `spell` in their first main phase with enough mana, nothing else on the stack.</summary>
    private static GameEngine Ready(string spell, ulong seed, params (string Id, int N)[] library) => ReadyOn("forest", spell, seed, library);
    private static GameEngine ReadyOn(string land, string spell, ulong seed, params (string Id, int N)[] library)
    {
        var deck = new List<(string, int)>(library) { (land, 14), (spell, 4) };
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(deck.ToArray()), TestHelpers.Deck(("forest", 40)) } });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        TestHelpers.DrawUntilHas(eng, 0, spell, 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        return eng;
    }

    /// <summary>Cast `spell` and pass until the first search decision (auto-answers off). Returns it.</summary>
    private static DecisionRequest CastTo(GameEngine eng, string spell)
    {
        TestHelpers.AutoAnswerSearch = false;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, spell));
        return PassToSearch(eng);
    }
    private static DecisionRequest PassToSearch(GameEngine eng)
    {
        for (int i = 0; i < 300; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is SearchLibraryRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest) return eng.Pending;
            if (eng.Pending is PriorityActionRequest pr && !eng.State.Stack.IsEmpty)
                Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
            else throw new Exception($"no search decision (pending {eng.Pending?.GetType().Name ?? "null"})");
        }
        throw new Exception("no search decision");
    }
    private static void Done(GameEngine eng) { TestHelpers.AutoAnswerSearch = true; TestHelpers.ResolveAll(eng); Finish(eng); }
    private static SubmitResult Find(GameEngine eng, SearchLibraryRequest q, params int[] ids) => eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, q.PlayerIndex, ids.ToImmutableArray()));
    private static string Def(GameEngine eng, int id) => eng.State.Objects[id].DefinitionId;
    private static List<ObjectMovedZoneEvent> SearchMoves(GameEngine eng, int from) => eng.Log.Skip(from).OfType<ObjectMovedZoneEvent>().Where(m => m.Reason == "search").ToList();

    // ------------------------------------------------------------------ J guard (ruling d311b70 Bug A)

    [MtgTest]
    public static void Test_J_Guard_SearchOfSeveralBattlefieldCards_IsANamedRejection()
    {
        string f = "\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Mountain\",\"Plains\"]},";
        foreach (var (shape, what) in new[] {
            (f + "\"count\":2,\"upTo\":true,\"destination\":\"battlefield\",\"shuffle\":\"after\"", "2 cards"),
            (f + "\"anyNumber\":true,\"destination\":\"battlefieldTapped\",\"shuffle\":\"after\"", "any number of cards"),
            (f + "\"count\":2,\"destinations\":[\"battlefield\",\"battlefieldTapped\"],\"shuffle\":\"after\"", "2 cards") })
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.15\",\"cards\":[" + Spell("j_two", "Test Two", "{2}", "x", shape) + "]}").All.Single();
            Assert.False(d.Supported, "guarded: " + shape);
            Assert.True(d.UnsupportedReason!.Contains(what) && d.UnsupportedReason.Contains("simultaneous entry"), d.UnsupportedReason);
        }
        Assert.True(Db().Get("cultivate").Supported, "Cultivate (one battlefield card) still loads");
        Assert.True(Db().Get("arid_mesa").Supported && Db().Get("rampant_growth").Supported, "one-card battlefield searches still load");
    }

    // ------------------------------------------------------------------ Cultivate: the split (INT-10)

    private static void CultivateTwo(bool swap)
    {
        var eng = Ready("cultivate", 8101);
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "cultivate");
            Assert.Equal(0, q.Min); Assert.Equal(2, q.Max); // "up to two" basic land cards (701.23b)
            Assert.Equal(eng.State.Players[0].Library.Length, q.Cards.Length); // 701.23a: looks at every card
            int mark = eng.Log.Count;
            Assert.True(Find(eng, q, q.Eligible[0], q.Eligible[1]).Ok, "find two");
            var a = (AssignFoundCardsRequest)eng.Pending!;
            Assert.True(a.Slots.SequenceEqual(new[] { "battlefieldTapped", "hand" }), "slots in written order");
            var pick = swap ? ImmutableArray.Create(a.Cards[1], a.Cards[0]) : a.Cards;
            Assert.True(eng.SubmitDecision(new AssignFoundCardsResponse(a.RequestId, 0, pick)).Ok, "assign");
            var moves = SearchMoves(eng, mark);
            Assert.Equal(2, moves.Count);
            var bf = moves.Single(m => m.OldObjectId == pick[0]); var hand = moves.Single(m => m.OldObjectId == pick[1]);
            Assert.True(bf.NewObject.Zone == Zone.Battlefield && bf.NewObject.Tapped, "the chosen card enters tapped");
            Assert.Equal(Zone.Hand, hand.NewObject.Zone);
            var rev = eng.Log.Skip(mark).OfType<CardsRevealedEvent>().Single();
            Assert.True(rev.CardIds.OrderBy(x => x).SequenceEqual(new[] { pick[0], pick[1] }.OrderBy(x => x)), "both revealed");
            var sh = eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Single();
            Assert.True(sh.Seq > moves.Max(m => m.Seq), "608.2c: then shuffle, after the moves");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }
    [MtgTest] public static void Test_I_Cultivate_TwoFound_AssignEitherWay() { CultivateTwo(false); CultivateTwo(true); }

    [MtgTest]
    public static void Test_I_Cultivate_OneFound_EntersTapped_NothingToHand_INT10()
    {
        var eng = Ready("cultivate", 8102);
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "cultivate");
            int mark = eng.Log.Count, hand = eng.State.Players[0].Hand.Length;
            Assert.True(Find(eng, q, q.Eligible[0]).Ok, "find one");
            Assert.False(eng.Pending is AssignFoundCardsRequest, "one card found: no assignment (INT-10)");
            var mv = SearchMoves(eng, mark).Single();
            Assert.True(mv.NewObject.Zone == Zone.Battlefield && mv.NewObject.Tapped, "it enters tapped");
            Assert.Equal(hand, eng.State.Players[0].Hand.Length); // nothing goes to hand
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }

    [MtgTest]
    public static void Test_I_Ablation_NoAssign_CultivateTestFails()
    {
        GameEngine.TestIAblation = GameEngine.IAblation.NoAssign;
        try
        {
            var eng = Ready("cultivate", 8101);
            var q = (SearchLibraryRequest)CastTo(eng, "cultivate");
            Assert.True(Find(eng, q, q.Eligible[0], q.Eligible[1]).Ok, "find two");
            Assert.False(eng.Pending is AssignFoundCardsRequest, "ablated: no assignment (Test_I_Cultivate_TwoFound_AssignEitherWay fails)");
        }
        finally { GameEngine.TestIAblation = GameEngine.IAblation.None; TestHelpers.AutoAnswerSearch = true; }
    }

    [MtgTest]
    public static void Test_I_FailToFind_StillShuffles_AndValidation()
    {
        var eng = Ready("cultivate", 8103, ("i_sword", 2));
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "cultivate");
            int mark = eng.Log.Count;
            Assert.False(Find(eng, q, q.Cards.First(id => !q.Eligible.Contains(id))).Ok, "a card that doesn't match is a rejection (I15)");
            Assert.False(Find(eng, q, q.Eligible[0], q.Eligible[0]).Ok, "a duplicate is a rejection");
            Assert.False(Find(eng, q, q.Eligible[0], q.Eligible[1], q.Eligible[2]).Ok, "more than the maximum is a rejection");
            Assert.Equal(mark, eng.Log.Count); // rejections commit nothing
            Assert.True(Find(eng, q).Ok, "701.23b: may find nothing even though basics are present");
            Assert.Equal(0, SearchMoves(eng, mark).Count);
            Assert.Equal(1, eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Count());
            Assert.Equal(0, eng.Log.Skip(mark).OfType<CardsRevealedEvent>().Count());
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }

    [MtgTest]
    public static void Test_I_ForcedFind_701_23d_AndAblation()
    {
        foreach (var abl in new[] { GameEngine.IAblation.None, GameEngine.IAblation.IgnoreMin })
        {
            GameEngine.TestIAblation = abl;
            try
            {
                var eng = Ready("i_any_card", 8104);
                var q = (SearchLibraryRequest)CastTo(eng, "i_any_card");
                if (abl == GameEngine.IAblation.None)
                {
                    Assert.Equal(1, q.Min); // "a card": no stated quality, must find one
                    Assert.False(Find(eng, q).Ok, "finding nothing is a rejection");
                    Assert.True(Find(eng, q, q.Eligible[0]).Ok, "find one");
                    Done(eng);
                }
                else Assert.True(Find(eng, q).Ok, "ablated: an empty find is accepted (the unablated branch then fails)");
            }
            finally { GameEngine.TestIAblation = GameEngine.IAblation.None; TestHelpers.AutoAnswerSearch = true; }
        }
    }

    // ------------------------------------------------------------------ Rampant Growth, Steelshaper's Gift, Open the Armory

    [MtgTest]
    public static void Test_I_RampantGrowth_BasicOnly_EntersTapped()
    {
        var eng = Ready("rampant_growth", 8105, ("plateau", 3));
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "rampant_growth");
            Assert.True(q.Eligible.All(id => Def(eng, id) == "forest"), "a basic land card: Plateau (nonbasic) doesn't qualify (205.4c)");
            Assert.True(q.Cards.Any(id => Def(eng, id) == "plateau"), "setup: Plateau is in the library");
            int mark = eng.Log.Count;
            Assert.True(Find(eng, q, q.Eligible[0]).Ok, "find a Forest");
            var mv = SearchMoves(eng, mark).Single();
            Assert.True(mv.NewObject.Zone == Zone.Battlefield && mv.NewObject.Tapped, "onto the battlefield tapped");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }

    [MtgTest]
    public static void Test_I_Gift_And_Armory_ToHand_Revealed()
    {
        foreach (var (spell, want) in new[] { ("steelshapers_gift", new[] { "i_sword" }), ("open_the_armory", new[] { "i_sword" }) /* an Aura card is unsupported until Auras (O-10): only Equipment can be in a library */ })
        {
            var eng = ReadyOn("plains", spell, 8106, ("i_sword", 3), ("i_dwarf", 2));
            try
            {
                var q = (SearchLibraryRequest)CastTo(eng, spell);
                Assert.True(q.Eligible.Select(id => Def(eng, id)).Distinct().OrderBy(x => x).SequenceEqual(want.OrderBy(x => x)), $"{spell}: eligible {string.Join(",", q.Eligible.Select(id => Def(eng, id)).Distinct())}");
                int mark = eng.Log.Count;
                int pick = q.Eligible.Last();
                Assert.True(Find(eng, q, pick).Ok, "find one");
                var mv = SearchMoves(eng, mark).Single();
                Assert.Equal(Zone.Hand, mv.NewObject.Zone);
                Assert.True(eng.Log.Skip(mark).OfType<CardsRevealedEvent>().Single().CardIds.SequenceEqual(new[] { pick }), "revealed");
            }
            finally { TestHelpers.AutoAnswerSearch = true; }
            Done(eng);
        }
    }

    // ------------------------------------------------------------------ Sylvan Tutor and Dwarven Recruiter: 701.24b

    [MtgTest]
    public static void Test_I_SylvanTutor_OnTop_RestShuffledOnly_AndAblation()
    {
        foreach (var abl in new[] { GameEngine.IAblation.None, GameEngine.IAblation.ShuffleFoundToo })
        {
            GameEngine.TestIAblation = abl;
            try
            {
                var eng = Ready("sylvan_tutor", 8107, ("i_dwarf", 5));
                var q = (SearchLibraryRequest)CastTo(eng, "sylvan_tutor");
                int pick = q.Eligible.Last();
                var lib = eng.State.Players[0].Library;
                var (expectRest, expectRng) = eng.State.Rng.Shuffle(lib.Where(id => id != pick).ToImmutableArray());
                int mark = eng.Log.Count;
                Assert.True(Find(eng, q, pick).Ok, "find a creature");
                var sh = eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Single();
                Assert.Equal(pick, sh.ResultingOrder[0]); // on top
                bool exact = sh.ResultingOrder.Skip(1).SequenceEqual(expectRest) && sh.NewRngS == expectRng.S;
                if (abl == GameEngine.IAblation.None) { Assert.True(exact, "701.24b: only the rest is shuffled (one shuffle of |rest| cards)"); Assert.Equal(0, SearchMoves(eng, mark).Count); Done(eng); }
                else Assert.False(exact, "ablated: the found card was shuffled too (the unablated branch then fails)");
            }
            finally { GameEngine.TestIAblation = GameEngine.IAblation.None; TestHelpers.AutoAnswerSearch = true; }
        }
    }

    [MtgTest]
    public static void Test_I_DwarvenRecruiter_ThreeArrangedOnTop()
    {
        var eng = ReadyOn("mountain", "dwarven_recruiter", 8108, ("i_dwarf", 6));
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "dwarven_recruiter");
            Assert.Equal(0, q.Min); Assert.Equal(q.Eligible.Length, q.Max); // any number (107.1c)
            Assert.True(q.Eligible.All(id => Def(eng, id) is "i_dwarf" or "dwarven_recruiter"), "Dwarf cards");
            var three = q.Eligible.Take(3).ToArray();
            Assert.True(Find(eng, q, three).Ok, "find three");
            var ar = (ArrangeLibraryTopRequest)eng.Pending!;
            var order = ImmutableArray.Create(three[2], three[0], three[1]);
            Assert.False(eng.SubmitDecision(new ArrangeLibraryTopResponse(ar.RequestId, 0, order.RemoveAt(0))).Ok, "an order missing a card is a rejection");
            Assert.True(eng.SubmitDecision(new ArrangeLibraryTopResponse(ar.RequestId, 0, order)).Ok, "arrange C, A, B");
            Assert.True(eng.State.Players[0].Library.Take(3).SequenceEqual(order), "the top three are C, A, B");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }

    // ------------------------------------------------------------------ Arid Mesa (subtype filter; cost; 117.5/704.5a)

    private static GameEngine MesaReady(ulong seed, params (string, int)[] lib)
    {
        var deck = new List<(string, int)>(lib) { ("forest", 12), ("arid_mesa", 6), ("i_drain", 2) };
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(deck.ToArray()), TestHelpers.Deck(("forest", 40)) } });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.DrawUntilHas(eng, 0, "arid_mesa", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "arid_mesa"));
        TestHelpers.AutoHandleNonPriority(eng);
        return eng;
    }

    [MtgTest]
    public static void Test_I_AridMesa_FindsMountainOrPlainsBySubtype()
    {
        var eng = MesaReady(8109, ("plateau", 2), ("mountain", 2), ("island", 2));
        int mesa = eng.State.Battlefield.First(id => Def(eng, id) == "arid_mesa");
        int life = eng.State.Players[0].Life;
        try
        {
            TestHelpers.AutoAnswerSearch = false;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, mesa), "activate Arid Mesa");
            Assert.Equal(life - 1, eng.State.Players[0].Life); // paid 1 life (119.4)
            Assert.False(eng.State.Battlefield.Contains(mesa), "sacrificed as a cost");
            var q = (SearchLibraryRequest)PassToSearch(eng);
            var defs = q.Eligible.Select(id => Def(eng, id)).Distinct().OrderBy(x => x).ToArray();
            Assert.True(defs.SequenceEqual(new[] { "mountain", "plateau" }), "a Mountain or Plains card: Plateau (nonbasic) yes, Island and Forest no: " + string.Join(",", defs));
            int mark = eng.Log.Count;
            int plateau = q.Eligible.First(id => Def(eng, id) == "plateau");
            Assert.True(Find(eng, q, plateau).Ok, "find Plateau");
            var mv = SearchMoves(eng, mark).Single();
            Assert.True(mv.NewObject.Zone == Zone.Battlefield && !mv.NewObject.Tapped, "onto the battlefield untapped");
            Assert.True(eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Any(), "then shuffle");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Done(eng);
    }

    [MtgTest]
    public static void Test_I_AridMesa_AtOneLife_LosesBeforeTheSearch_117_5()
    {
        // Ruling 8217061's scenario said the search still happens. CR 117.5/704.3: before the activator next gets priority the
        // game checks state-based actions, and 704.5a makes a player at 0 life lose, so the ability never resolves (flagged).
        var eng = MesaReady(8110, ("mountain", 2));
        TestHelpers.DrawUntilHas(eng, 0, "i_drain", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "i_drain"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.State.Players[0].Life);
        int mesa = eng.State.Battlefield.First(id => Def(eng, id) == "arid_mesa");
        int mark = eng.Log.Count;
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, mesa), "activate at 1 life (119.4: life >= the payment)");
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.IsGameOver || !eng.State.Players[0].IsAlive, "paid to 0: the player loses (704.5a)");
        Assert.Equal(0, eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Count(d => d.Request is SearchLibraryRequest));
        Assert.Equal(0, SearchMoves(eng, mark).Count);
        Finish(eng);
    }

    // ------------------------------------------------------------------ 616.1 both orders during a search's move

    private static ObjectMovedZoneEvent FlipOrder(bool reverse)
    {
        var eng = Ready("rampant_growth", 8111, ("i_flip_forest", 4));
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var q = (SearchLibraryRequest)CastTo(eng, "rampant_growth");
            int mark = eng.Log.Count;
            Assert.True(Find(eng, q, q.Eligible.First(id => Def(eng, id) == "i_flip_forest")).Ok, "find Flip Forest");
            var ror = eng.Pending as ReplacementOrderRequest ?? throw new Exception("two entry replacements: a 616.1 order");
            Assert.Equal(0, eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Count()); // the shuffle is staged behind the move
            var order = reverse ? ror.CandidateReplacementIds.Reverse().ToImmutableArray() : ror.CandidateReplacementIds;
            Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, 0, order)).Ok, "order");
            var mv = SearchMoves(eng, mark).Single();
            var sh = eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Single();
            Assert.True(sh.Seq > mv.Seq, "the staged remainder resumes: shuffle after the move");
            Done(eng);
            return mv;
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; TestHelpers.AutoAnswerSearch = true; }
    }

    [MtgTest]
    public static void Test_I_BothOrders_FoundLandWithTwoEntryReplacements()
    {
        // Rampant Growth puts it in tapped; then 616.1f: the replacement applied last wins.
        Assert.False(FlipOrder(false).NewObject.Tapped, "tapped then untapped: untapped");
        Assert.True(FlipOrder(true).NewObject.Tapped, "untapped then tapped: tapped");
    }
}
