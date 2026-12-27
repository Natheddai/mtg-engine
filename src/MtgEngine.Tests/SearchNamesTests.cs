using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.39 (ruling ENGINE-2026-12-12-72e517c-card-text §4-5, review ENGINE-2026-12-12-191d33b Q4-Q5, D74; walkthrough
/// 2026-12-12-card-text-and-search-names §6-7): a search names every library card to its searcher (`CardDefinitions`, same order as
/// `Cards`) and says what may be found (`Sentence`); the arrange and assign requests name their found cards. Neither field is
/// serialized, so the log keeps its 0.3.38 bytes. P2 on the engine side: no other seat learns anything from seat 0's search, a
/// definition only in seat 0's library stays unknown to seats 1-3 before, during and after it. Every game validates state and
/// checks replay from the log.</summary>
public static class SearchNamesTests
{
    private const string Hidden = "thunderbreak_regent"; // in seat 0's decklist only; never cast (seat 0 has forests only)
    internal const string SunbladeSearch = "Find up to one basic Plains card. Reveal it and put it into your hand, then shuffle.";

    private static string Def(GameEngine eng, int id) => eng.State.Objects[id].DefinitionId;

    /// <summary>Seat 0 holds Sunblade Samurai in its first main phase with two mana, its library of forests (with six Plains, or
    /// none) and two copies of <see cref="Hidden"/>; the other seats play forests.</summary>
    private static GameEngine SunbladeGame(ulong seed, int players, bool plains = true)
    {
        var decks = new List<List<string>> { plains
            ? TestHelpers.Deck(("forest", 18), ("plains", 6), ("sunblade_samurai", 6), (Hidden, 2))
            : TestHelpers.Deck(("forest", 24), ("sunblade_samurai", 6), (Hidden, 2)) };
        for (int p = 1; p < players; p++) decks.Add(TestHelpers.Deck(("forest", 40)));
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = players, Seed = seed, Cards = CardTextCoverageTests.Db(), Decklists = decks });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, players + 1);
        TestHelpers.DrawUntilHas(eng, 0, "sunblade_samurai", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        return eng;
    }

    /// <summary>Activate Sunblade's Channel from the hand (its menu sentence checked) and pass to the search; null when the
    /// ability resolved without asking (nothing could be found).</summary>
    private static SearchLibraryRequest? Channel(GameEngine eng, Action<GameEngine>? each = null)
    {
        var pr = ActivatedAbilityTests.Prio(eng, 0);
        var entry = pr.Available.First(a => a.Type == PriorityActionType.ActivateAbility && Def(eng, a.CardObjectId) == "sunblade_samurai");
        Assert.True(eng.State.Players[0].Hand.Contains(entry.CardObjectId), "offered from the hand");
        Assert.Equal(CardTextTests.SunbladeChannel, entry.Sentence, "Channel's menu sentence");
        TestHelpers.AutoAnswerSearch = false;
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, entry.CardObjectId, entry.AbilityIndex), "channel");
        for (int i = 0; i < 300; i++)
        {
            each?.Invoke(eng);
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is SearchLibraryRequest q) return q;
            if (eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty)
                ActivatedAbilityTests.Must(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)), "pass");
            else if (eng.Pending is PriorityActionRequest) return null;
            else throw new Exception($"no search decision (pending {eng.Pending?.GetType().Name ?? "null"}; last events: {string.Join(" ", eng.Log.TakeLast(6).Select(x => x.GetType().Name))})");
        }
        throw new Exception("no search decision");
    }

    private static void Finish(GameEngine eng)
    {
        TestHelpers.AutoAnswerSearch = true;
        TestHelpers.ResolveAll(eng);
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
        string log = GameSerialization.LogToJson(eng.Log.ToList());
        Assert.False(log.Contains("cardDefinitions", StringComparison.OrdinalIgnoreCase), "no CardDefinitions in the log (D74)");
        Assert.False(log.Contains("\"sentence\"", StringComparison.OrdinalIgnoreCase), "no Sentence in the log (D74)");
    }

    // ------------------------------------------------------------------ the fields

    [MtgTest]
    public static void Test_SN_Sunblade_NamesEveryCard_FindsNone()
    {
        var eng = SunbladeGame(39201, 2);
        try
        {
            int life = eng.State.Players[0].Life;
            var q = Channel(eng)!;
            var lib = eng.State.Players[0].Library;
            Assert.True(q.Cards.SequenceEqual(lib), "701.23a: every library card, in library order");
            Assert.True(q.CardDefinitions.SequenceEqual(lib.Select(id => Def(eng, id))), "CardDefinitions: each card's definition, same order");
            Assert.True(q.CardDefinitions.Contains(Hidden), "the searcher sees its own library's cards");
            Assert.Equal(SunbladeSearch, q.Sentence, "the search sentence");
            Assert.False(string.IsNullOrEmpty(q.Purpose) || q.Purpose == q.Sentence, "Purpose keeps its own (log) text");
            Assert.True(q.Eligible.Length > 0 && q.Eligible.All(id => Def(eng, id) == "plains"), "the Plains left are findable");
            Assert.Equal(0, q.Min, "701.23b: a stated quality, so none may be found");
            Assert.Equal(1, q.Max, "a basic Plains card");
            Assert.True(ITests.Find(eng, q).Ok, "finding none is accepted");
            Finish(eng);
            Assert.Equal(life + 2, eng.State.Players[0].Life, "You gain two life.");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
    }

    /// <summary>Review scenario 3: with no Plains left the searcher is still asked (701.23a) and can only find nothing; the
    /// library is shuffled and the life gained.</summary>
    [MtgTest]
    public static void Test_SN_Sunblade_NoPlainsLeft_AskedFindsNothing()
    {
        var eng = SunbladeGame(39204, 2, plains: false);
        try
        {
            int life = eng.State.Players[0].Life, mark = eng.Log.Count;
            var q = Channel(eng);
            Assert.True(q != null, "the search is asked");
            Assert.Equal((0, 0, 0), (q!.Eligible.Length, q.Min, q.Max), "nothing to find");
            Assert.True(q.Cards.Length > 0 && !eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Any(), "the library is shown first, not yet shuffled");
            ActivatedAbilityTests.Must(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, q.PlayerIndex, ImmutableArray<int>.Empty)), "find nothing");
            Finish(eng);
            Assert.True(eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Any(), "then shuffle");
            Assert.Equal(life + 2, eng.State.Players[0].Life, "You gain two life.");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
    }

    [MtgTest]
    public static void Test_SN_ForcedFind_ZeroRefused_OneAccepted()
    {
        var eng = ITests.Ready("i_any_card", 8104);
        try
        {
            var q = (SearchLibraryRequest)ITests.CastTo(eng, "i_any_card");
            Assert.Equal("Find a card. You must find one if your library has any. Put it into your hand, then shuffle.", q.Sentence, "forced find sentence");
            Assert.True(q.CardDefinitions.SequenceEqual(q.Cards.Select(id => Def(eng, id))), "CardDefinitions");
            Assert.False(ITests.Find(eng, q).Ok, "701.23d: zero found is refused");
            Assert.True(ITests.Find(eng, q, q.Eligible[0]).Ok, "one accepted");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        ITests.Done(eng);
    }

    [MtgTest]
    public static void Test_SN_Cultivate_AssignNamesItsCards()
    {
        var eng = ITests.Ready("cultivate", 8101);
        try
        {
            var q = (SearchLibraryRequest)ITests.CastTo(eng, "cultivate");
            Assert.True(q.CardDefinitions.SequenceEqual(q.Cards.Select(id => Def(eng, id))), "CardDefinitions");
            Assert.True(ITests.Find(eng, q, q.Eligible[0], q.Eligible[1]).Ok, "find two");
            var a = (AssignFoundCardsRequest)eng.Pending!;
            Assert.Equal(2, a.CardDefinitions.Length, "two found");
            Assert.True(a.CardDefinitions.SequenceEqual(a.Cards.Select(id => Def(eng, id))), "assign: each found card's definition");
            Assert.True(eng.SubmitDecision(new AssignFoundCardsResponse(a.RequestId, 0, a.Cards)).Ok, "assign");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        ITests.Done(eng);
        Assert.False(GameSerialization.LogToJson(eng.Log.ToList()).Contains("cardDefinitions", StringComparison.OrdinalIgnoreCase), "never serialized");
    }

    [MtgTest]
    public static void Test_SN_Recruiter_ArrangeNamesItsCards()
    {
        var eng = ITests.ReadyOn("mountain", "dwarven_recruiter", 8108, ("i_dwarf", 6));
        try
        {
            var q = (SearchLibraryRequest)ITests.CastTo(eng, "dwarven_recruiter");
            Assert.Equal("Find any number of Dwarf cards. Reveal them, then shuffle and put them on top of your library in the order you choose.", q.Sentence, "Recruiter's search sentence");
            var three = q.Eligible.Take(3).ToArray();
            Assert.True(ITests.Find(eng, q, three).Ok, "find three");
            var ar = (ArrangeLibraryTopRequest)eng.Pending!;
            Assert.True(ar.CardDefinitions.SequenceEqual(ar.Cards.Select(id => Def(eng, id))), "arrange: each found card's definition");
            Assert.True(ar.CardDefinitions.All(d => d is "i_dwarf" or "dwarven_recruiter"), "Dwarves");
            Assert.True(eng.SubmitDecision(new ArrangeLibraryTopResponse(ar.RequestId, 0, ar.Cards)).Ok, "arrange");
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        ITests.Done(eng);
    }

    // ------------------------------------------------------------------ P2 (walkthrough §7, review Q4)

    private static string Facts(GameEngine eng, int seat, IEnumerable<string> defs)
        => string.Join("\n", defs.Select(d => d + "=" + JsonSerializer.Serialize(eng.Seat(seat).CardFacts(d), PlayerSurfaceTests.ViewJson)));

    /// <summary>What seat <paramref name="seat"/> receives: its view, its pending request (with the never-serialized fields
    /// written out) and its CardFacts answer for every loaded definition.</summary>
    private static string Received(GameEngine eng, int seat)
    {
        var p = eng.PendingFor(seat);
        string pend = p == null ? "null" : JsonSerializer.Serialize<object>(p, PlayerSurfaceTests.ViewJson) + (p switch
        {
            SearchLibraryRequest s => "|" + s.Sentence + "|" + string.Join(",", s.CardDefinitions),
            ArrangeLibraryTopRequest a => "|" + string.Join(",", a.CardDefinitions),
            AssignFoundCardsRequest f => "|" + string.Join(",", f.CardDefinitions),
            _ => "",
        });
        return PlayerSurfaceTests.Canon(eng.ViewFor(seat)) + "\n" + pend + "\n" + Facts(eng, seat, eng.Cards.All.Select(d => d.Id).OrderBy(d => d, StringComparer.Ordinal));
    }

    /// <summary>Q4 and §7 tests 2-3: in a four-player game, seats 1-3 never receive a request of seat 0's, and never learn the
    /// definition that is only in seat 0's library (CardFacts null before, during and after the search). Seat 0's own requests
    /// carry CardDefinitions only while its search is pending.</summary>
    private static void HiddenRun(ulong seed)
    {
        var eng = SunbladeGame(seed, 4);
        void Check(GameEngine e, string when)
        {
            for (int s = 1; s < 4; s++)
            {
                Assert.Null(e.Seat(s).CardFacts(Hidden), $"{when}: seat {s} doesn't know a definition only in seat 0's library");
                var p = e.Seat(s).Pending();
                Assert.True(p == null || p.PlayerIndex == s, $"{when}: seat {s} received seat {p?.PlayerIndex}'s request");
            }
            Assert.NotNull(e.Seat(0).CardFacts(Hidden), $"{when}: own decklist");
            var mine = e.Seat(0).Pending();
            Assert.False(mine is ArrangeLibraryTopRequest or AssignFoundCardsRequest, $"{when}: no other library request");
            if (mine is not SearchLibraryRequest)
            {
                var lib = e.State.Players[0].Library.ToHashSet();
                Assert.False(PlayerSurfaceTests.IdsIn(e.ViewFor(0)).Any(lib.Contains), $"{when}: seat 0's view maps no library id");
            }
        }
        try
        {
            Check(eng, "before");
            var q = Channel(eng, e => Check(e, "activating"))!;
            Check(eng, "during");
            Assert.True(ReferenceEquals(eng.Seat(0).Pending(), q) && q.CardDefinitions.Length == eng.State.Players[0].Library.Length, "seat 0 holds its search");
            Assert.True(ITests.Find(eng, q).Ok, "find none");
            Check(eng, "after the answer");
            TestHelpers.AutoAnswerSearch = true;
            for (int i = 0; i < 60 && !eng.State.IsGameOver; i++)
            {
                TestHelpers.AutoHandleNonPriority(eng);
                Check(eng, "later");
                if (eng.Pending is PriorityActionRequest pr)
                    ActivatedAbilityTests.Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
            }
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Finish(eng);
    }

    [MtgTest]
    public static void Test_SN_P2_OtherSeatsLearnNothing_BeforeDuringAfter() => HiddenRun(39202);

    /// <summary>§7 test 1: at seat 0's search, permuting the cards hidden from seat s (every library, every other hand) changes
    /// nothing seat s receives: view, pending request and every CardFacts answer, compared as JSON.</summary>
    [MtgTest]
    public static void Test_SN_P2_LibrarySwap_ChangesNothingOtherSeatsReceive()
    {
        var eng = SunbladeGame(39203, 4);
        try
        {
            Channel(eng);
            var rng = new Random(39203);
            for (int s = 1; s < 4; s++)
            {
                var fork = eng.TestFork(PlayerSurfaceTests.Permute(eng.State, s, rng));
                Assert.NotEqual(string.Join(",", eng.State.Players[0].Library.Select(id => Def(eng, id))),
                    string.Join(",", fork.State.Players[0].Library.Select(id => fork.State.Objects[id].DefinitionId)), "the swap changed seat 0's library");
                Assert.Equal(Received(eng, s), Received(fork, s), $"seat {s} receives the same after the swap");
            }
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        Finish(eng);
    }

    /// <summary>§7 test 4: sending seat 0's search to the other seats (a test-only flag) is caught by the P2 test.</summary>
    [MtgTest]
    public static void Test_SN_P2_Ablation_SearchToOtherSeatsIsCaught()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.SearchToOtherSeats;
        try { B1ProtectionTests.Fails(() => HiddenRun(39202), "P2 ablation (seat 0's search sent to seats 1-3)"); }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; TestHelpers.AutoAnswerSearch = true; }
    }
}
