using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>D128 (I24, I26): a player program plays ahead on a game of its own, with the cards it can't see guessed (401.2, 402.3, 406.3, 903.3). The leak test decides: two real games that the seat
/// can't tell apart give the same imagined game, request for request and view for view. The truth test: with the real cards guessed, the imagined game goes as the real one would.</summary>
public static class ImagineTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    internal static GameEngine Inside(ImaginedGame g) => (GameEngine)typeof(ImaginedGame).GetField("_engine", All)!.GetValue(g)!;
    private static List<GameEvent> LogOf(GameEngine e) => (List<GameEvent>)typeof(GameEngine).GetField("_log", All)!.GetValue(e)!;
    private static T Call<T>(GameEngine e, string name, params object[] args) => (T)typeof(GameEngine).GetMethod(name, All)!.Invoke(e, args)!;
    private static string Json(DecisionRequest? q) => q == null ? "-" : GameSerialization.LogToJson(new GameEvent[] { new DecisionLoggedEvent(0, q, new CancelResponse(0, 0)) });
    private static string Json(PlayerView v) => JsonSerializer.Serialize(v);

    // ------------------------------------------------------------------ positions
    /// <summary>Random games (with commanders or without), each stopped at some questions a seat may imagine from.</summary>
    internal static void Positions(IEnumerable<(ulong Seed, bool Commanders)> games, int every, Action<GameEngine, int, Random> at, int from = 12, int most = 4)
    {
        foreach (var (seed, commanders) in games)
        {
            int n = 0, taken = 0; var rng = new Random((int)seed * 13 + 5); int turnAt = -1;
            FuzzTests.OnStep = (_, eng) =>
            {
                if (eng.Pending is not (PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest) || eng.State.IsGameOver || eng.OpenStaging() != null) return;
                if (taken >= most || ++n < from || n % every != (int)(seed % (ulong)every) || eng.State.TurnNumber == turnAt && every > 20) return;
                taken++; turnAt = eng.State.TurnNumber; var hold = FuzzTests.OnStep; FuzzTests.OnStep = null;
                try { at(eng, eng.Pending.PlayerIndex, rng); } finally { FuzzTests.OnStep = hold; }
            };
            try { FuzzTests.RunOneManaAwareSeed(seed, cz: commanders ? new FuzzTests.CzReach() : null, players: commanders ? 4 : null); } finally { FuzzTests.OnStep = null; }
        }
    }
    private static IEnumerable<(ulong, bool)> Seeds(int from, int count, bool commanders) => Enumerable.Range(from, count).Select(s => ((ulong)s, commanders));

    /// <summary>A guess of real card names drawn at random; one card in ten stays blank; one looks into a library, where the definitions have such cards (Looks). The lists are as long as the zones.</summary>
    internal static Guess AnyGuess(GameEngine eng, Random rng, CardDatabase? handed = null, IReadOnlyList<string>? names = null)
    {
        handed ??= eng.Cards; names ??= Names(handed); var land = new[] { "plains", "island", "swamp", "mountain", "forest" };
        ImmutableArray<string?> Some(int n) => Enumerable.Range(0, n).Select(_ => rng.Next(10) is var d && d == 0 ? null : d == 1 && handed.TryGet("free_seek", out CardDefinition? looks) && looks != null ? rng.Next(2) == 0 ? "free_seek" : "free_scry" : d < 5 ? land[rng.Next(5)] : names[rng.Next(names.Count)]).ToImmutableArray();
        return new Guess(handed, (ulong)rng.Next(), eng.State.Players.Select(p => new SeatGuess(p.Index, Some(p.Hand.Length), Some(p.Library.Length), Some(FaceDown(eng, p.Index).Length))).ToImmutableArray());
    }
    /// <summary>Two free spells that show a seat the ids of cards in its library: the guess's own cards, which no real game has.</summary>
    internal static readonly CardDefinition[] Looks = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.50\",\"cards\":[" + AuraTests.C("free_seek", "Sorcery", ",\"spell\":{\"effects\":[{\"node\":\"search\",\"filter\":{\"of\":\"card\"},\"destination\":\"hand\",\"shuffle\":\"after\"}]}")
        + "," + AuraTests.C("free_scry", "Instant", ",\"spell\":{\"effects\":[{\"node\":\"scry\",\"count\":2,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}") + "]}").All.ToArray();
    internal static List<string> Names(CardDatabase db) => db.All.Where(d => d.Supported && d.Types is { Count: > 0 } && d.Cost != null && !d.IsToken() && d.AdventureOf == null && d.FrontFaceOf == null && d.PrepareOf == null).Select(d => d.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
    private static bool IsToken(this CardDefinition d) => d.Id.Contains("token", StringComparison.OrdinalIgnoreCase);
    private static ImmutableArray<int> FaceDown(GameEngine eng, int owner) => eng.ViewFor(0).Exile.Where(c => c.FaceDown && c.Owner == owner).Select(c => c.ObjectId).ToImmutableArray();
    private static ImaginedGame Must(ImagineResult r) { Assert.True(r.Game != null, r.Refused); return r.Game!; }

    // ------------------------------------------------------------------ the twin: another real game that looks the same to the seat
    private static List<int> Hidden(GameEngine eng, int seat, int owner) => eng.State.Players[owner].Library.Concat(eng.State.Players[owner].Hand).Where(id => !eng.VisibleTo(seat, id)).ToList();
    private static GameEngine Twin(GameEngine eng, int seat, Random rng, SortedSet<string> differs)
    {
        var s = eng.State; var objs = s.Objects.ToBuilder(); var names = Names(eng.Cards);
        var extra = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.50\",\"cards\":[" + AuraTests.C("never_seen_before", "Creature", ",\"power\":3,\"toughness\":3") + "]}").Get("never_seen_before");
        var players = s.Players;
        foreach (var p in s.Players)
        {
            var slots = Hidden(eng, seat, p.Index); var cards = slots.Select(id => (s.Objects[id].DefinitionId, s.Objects[id].CommanderKey)).OrderBy(_ => rng.Next()).ToList();
            if (slots.Count > 1 && cards.Any(c => c.CommanderKey != null)) // it goes to the other zone, where there is one
            {
                int k = cards.FindIndex(c => c.CommanderKey != null), was = slots.FindIndex(id => s.Objects[id].CommanderKey != null); bool wasHand = s.Objects[slots[was]].Zone == Zone.Hand;
                int to = Enumerable.Range(0, slots.Count).Where(i => i != was).OrderByDescending(i => s.Objects[slots[i]].Zone == Zone.Hand != wasHand).ThenBy(_ => rng.Next()).First(); (cards[k], cards[to]) = (cards[to], cards[k]); differs.Add("a commander's place");
                if (wasHand != (s.Objects[slots[to]].Zone == Zone.Hand)) differs.Add("a commander in hand or library");
            }
            for (int i = 0; i < slots.Count; i++) objs[slots[i]] = s.Objects[slots[i]] with { DefinitionId = cards[i].CommanderKey != null ? cards[i].DefinitionId : rng.Next(8) == 0 ? extra.Id : cards[i].DefinitionId, CommanderKey = cards[i].CommanderKey };
            bool top = p.Library.Length > 0 && eng.VisibleTo(seat, p.Library[0]);
            players = players.SetItem(p.Index, p with { Library = p.Library.Take(top ? 1 : 0).Concat(p.Library.Skip(top ? 1 : 0).Reverse()).ToImmutableArray() });
        }
        foreach (int id in s.Exile) if (!eng.VisibleTo(seat, id)) { objs[id] = s.Objects[id] with { DefinitionId = names[rng.Next(names.Count)], CommanderKey = null }; differs.Add("a card face down in exile"); }
        var twin = eng.TestFork(s with { Objects = objs.ToImmutable(), Players = players, Seed = s.Seed + 99, Rng = RngState.FromSeed(s.Rng.S ^ 0x5555) });
        // the same changes in the log
        var ids = new Dictionary<int, int>(); int Other(int id) => id < 1 ? id : ids.TryGetValue(id, out int v) ? v : ids[id] = 500_000_000 + id; string Def() => names[rng.Next(names.Count)];
        var log = LogOf(twin);
        for (int k = 0; k < log.Count; k++)
            log[k] = log[k] switch
            {
                GameCreatedEvent g => g with { Seed = 77, Decklists = g.Decklists.Select((d, i) => i == seat ? d : d.Select(_ => Def()).ToList()).ToList() },
                LibraryShuffledEvent x => x with { ResultingOrder = x.ResultingOrder.Reverse().ToImmutableArray(), NewRngS = 5 },
                CoinFlippedEvent x => x with { NewRngS = 5 }, DiceRolledEvent x => x with { NewRngS = 5 }, RandomChosenEvent x => x with { NewRngS = 5 },
                LibraryBottomedEvent x => x with { NewRngS = 5, Bottom = x.Bottom.Select(Other).ToImmutableArray() }, LibraryScriedEvent x => x with { Top = x.Top.Select(Other).ToImmutableArray(), Bottom = x.Bottom.Select(Other).ToImmutableArray() },
                CardDrawnEvent x => x with { OldObjectId = Other(x.OldObjectId) },
                DecisionLoggedEvent x when x.Request.PlayerIndex != seat => x with { Request = new MulliganRequest(x.Request.RequestId, x.Request.PlayerIndex, ImmutableArray<int>.Empty, 0) },
                ObjectMovedZoneEvent x => Move(x),
                var e => e,
            };
        GameEvent Move(ObjectMovedZoneEvent x)
        {
            bool mine = x.NewObject.OwnerIndex == seat, from = x.FromZone == Zone.Library || x.FromZone == Zone.Hand && !mine, to = x.NewObject.Zone == Zone.Library || x.NewObject.Zone == Zone.Hand && !mine;
            if (from) x = x with { OldObjectId = Other(x.OldObjectId) };
            if (from && to || from && x.NewObject.Zone == Zone.Exile && !eng.VisibleTo(seat, x.NewObject.Id) && eng.State.Objects.ContainsKey(x.NewObject.Id)) { string d = Def(); x = x with { NewObject = x.NewObject with { DefinitionId = d }, LastKnown = x.LastKnown with { DefinitionId = d } }; }
            return x;
        }
        // a database that holds only what the seat may know and what this game's hidden cards are
        var have = new Dictionary<string, CardDefinition>(Call<Dictionary<string, CardDefinition>>(eng, "KnownToSeat", seat), StringComparer.OrdinalIgnoreCase) { [extra.Id] = extra };
        var todo = new Stack<string>(objs.Values.Select(o => o.DefinitionId));
        while (todo.Count > 0) if (todo.Pop() is var id && !have.ContainsKey(id) && eng.Cards.TryGet(id, out var d)) { have[id] = d!; foreach (var n in GameEngine.NamedBy(d!)) todo.Push(n); }
        typeof(GameEngine).GetField("<Cards>k__BackingField", All)!.SetValue(twin, new CardDatabase(have.Values.DistinctBy(d => d.Id, StringComparer.OrdinalIgnoreCase)));
        return twin;
    }
    /// <summary>A commander out of the command zone, among the hidden cards of its owner's library (903.9a: its owner may leave it there).</summary>
    private static GameEngine CommanderHidden(GameEngine eng, int seat, Random rng)
    {
        var s = eng.State;
        foreach (int c in s.Command)
            if (s.Objects[c] is { CommanderKey: int key } o && Hidden(eng, seat, o.OwnerIndex) is { Count: > 3 } slots)
            {
                int at = slots[rng.Next(slots.Count)];
                s = s with { Command = s.Command.Remove(c), Objects = s.Objects.Remove(c).SetItem(at, s.Objects[at] with { DefinitionId = o.DefinitionId, CommanderKey = key }) };
            }
        return ReferenceEquals(s, eng.State) ? eng : eng.TestFork(s);
    }

    private sealed class Seen { public int Points, Steps; public readonly SortedSet<string> Differs = new(), Kinds = new(); public readonly SortedDictionary<string, int> Leaks = new(); }
    /// <summary>The same guess and the same answers in the two games: the first difference in what comes out (or stays inside), or null.</summary>
    private static string? Leak(GameEngine eng, int seat, Random rng, int answers, Seen seen)
    {
        eng = CommanderHidden(eng, seat, rng);
        var twin = Twin(eng, seat, new Random(rng.Next()), seen.Differs);
        foreach (int p in new[] { seat }) Assert.Equal(Json(eng.ViewFor(p)), Json(twin.ViewFor(p)), "the two games look the same to the seat");
        // a name neither in Definitions nor known to the seat, that the first game's database has and the second's hasn't
        var all = Names(eng.Cards); var known = Call<Dictionary<string, CardDefinition>>(eng, "KnownToSeat", seat);
        var without = new CardDatabase(eng.Cards.All.Concat(Looks)); string? secret = all.FirstOrDefault(n => !known.ContainsKey(n) && !twin.Cards.TryGet(n, out _));
        if (secret != null && eng.State.Players[(seat + 1) % eng.State.Players.Length] is { Library.Length: > 0 } q)
        {
            var asks = new Guess(new CardDatabase(Array.Empty<CardDefinition>()), 1, ImmutableArray.Create(new SeatGuess(q.Index, default, Enumerable.Repeat<string?>(secret, q.Library.Length).ToImmutableArray())));
            var (r1, r2) = (eng.Seat(seat).Imagine(asks), twin.Seat(seat).Imagine(asks));
            if (r1.Refused != r2.Refused) return "a refusal"; Assert.True(r1.Refused!.Contains(secret), r1.Refused);
        }
        var guess = AnyGuess(eng, rng, without, all);
        var (a, b) = (Must(eng.Seat(seat).Imagine(guess)), Must(twin.Seat(seat).Imagine(guess)));
        var (ea, eb) = (Inside(a), Inside(b)); int play = rng.Next(); var (ra, rb) = (new Random(play), new Random(play)); var (sa, sb) = (new FuzzTests.LoopSeen(), new FuzzTests.LoopSeen()); seen.Points++;
        string? inside = !GameSerialization.StatesEqual(ea.State, eb.State) ? "the state" : GameSerialization.LogToJson(LogOf(ea)) != GameSerialization.LogToJson(LogOf(eb)) ? "the log"
            : !ea.Cards.All.Select(d => d.Id).ToHashSet().SetEquals(eb.Cards.All.Select(d => d.Id)) ? "the definitions" : null;
        for (int i = 0; ; i++)
        {
            if (Json(a.Pending) != Json(b.Pending)) return $"a question ({a.Pending?.Kind})";
            for (int p = 0; p < ea.State.Players.Length; p++) if (Json(a.View(p)) != Json(b.View(p))) return "a view";
            if (i >= answers || a.Pending == null || a.IsOver) return inside;
            seen.Kinds.Add(a.Pending.Kind); seen.Steps++;
            FuzzTests.RandomDecision(ea, a.Pending, ra, 0, sa);
            try { FuzzTests.RandomDecision(eb, b.Pending!, rb, 0, sb); } catch (Exception x) when (GameEngine.TestImagineAblation != 0) { return "a refusal: " + x.Message; }
        }
    }
    private static readonly (ulong, bool)[] LeakGames = Seeds(0, 10, true).Concat(Seeds(0, 16, false)).Concat(new (ulong, bool)[] { (26, false), (90, false), (154, false) }).ToArray();

    [MtgTest]
    public static void Test_Inv26_TwoGamesTheSeatCantTellApart_GiveTheSameImaginedGame()
    {
        Assert.Equal("", string.Concat(Looks.Select(d => d.UnsupportedReason))); var seen = new Seen();
        Positions(LeakGames, 37, (eng, seat, rng) => { var l = Leak(eng, seat, rng, 50, seen); Assert.True(l == null, $"shows through: {l}"); });
        Console.WriteLine($"  imagined twice: {seen.Points} positions, {seen.Steps} answers; different in the twin: {string.Join(", ", seen.Differs)}; questions: {string.Join(" ", seen.Kinds)}");
        Assert.True(seen.Points >= 100 && seen.Differs.Count == 3, "not vacuous"); Assert.True(new[] { "SearchLibrary", "Scry", "DeclareAttackers", "Mana" }.All(seen.Kinds.Contains), string.Join(" ", seen.Kinds));
    }

    /// <summary>Each thing taken from the real game's hidden part shows, and by this test.</summary>
    [MtgTest]
    public static void Test_Imagine_Ablations_EachHiddenThing_ShowsThrough()
    {
        foreach (var what in new[] { GameEngine.ImagineAblation.RealIds, GameEngine.ImagineAblation.CommanderInPlace, GameEngine.ImagineAblation.WholeLog, GameEngine.ImagineAblation.RealDatabase, GameEngine.ImagineAblation.RealRandom })
        {
            var seen = new Seen(); GameEngine.TestImagineAblation = what;
            try { Positions(LeakGames.Take(6), 61, (eng, seat, rng) => { if (Leak(eng, seat, rng, 40, seen) is { } l) seen.Leaks[l.Split(':')[0]] = seen.Leaks.GetValueOrDefault(l.Split(':')[0]) + 1; }); } finally { GameEngine.TestImagineAblation = 0; }
            Console.WriteLine($"  ablation {what}: of {seen.Points} positions {string.Join(", ", seen.Leaks.Select(kv => $"{kv.Key} {kv.Value}"))}");
            Assert.True(seen.Leaks.Count > 0, $"{what} isn't noticed");
        }
    }

    // ------------------------------------------------------------------ the name check
    /// <summary>The leak test's second game keeps the state's records, so it can't see a name that one of them holds. This looks for the names themselves: with every hidden card left blank, no card that is
    /// hidden now and that the seat has never seen is named by the imagined game: its definitions, its state and log, the questions and the views of 20 answers.</summary>
    [MtgTest]
    public static void Test_Inv26_NoHiddenCardsName_IsAnywhereInTheImaginedGame()
    {
        int points = 0, secrets = 0; var bad = new SortedDictionary<string, int>(); var blank = new Guess(new CardDatabase(Array.Empty<CardDefinition>()), 9, default);
        foreach (var (seed, commanders) in Seeds(200, 5, false).Concat(Seeds(1018, 4, false)).Concat(Seeds(200, 2, true)))
        {
            var ever = new Dictionary<int, HashSet<string>>(); int k = 0; var rng = new Random((int)seed);
            FuzzTests.OnStep = (_, eng) =>
            {
                foreach (var p in eng.State.Players) { if (!ever.TryGetValue(p.Index, out var h)) ever[p.Index] = h = new(StringComparer.OrdinalIgnoreCase); h.UnionWith(eng.KnownDefinitionsNow(p.Index)); }
                if (eng.Pending is not (PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest) || eng.State.IsGameOver || ++k % 41 != 0) return;
                int seat = eng.Pending.PlayerIndex; var hold = FuzzTests.OnStep; FuzzTests.OnStep = null;
                try
                {
                    if (eng.Seat(seat).Imagine(blank).Game is not { } game) return; points++; var im = Inside(game);
                    var ok = new HashSet<string>(ever[seat], StringComparer.OrdinalIgnoreCase); var todo = new Stack<string>(ok);
                    while (todo.Count > 0) if (eng.Cards.TryGet(todo.Pop(), out var d) && d != null) foreach (var x in GameEngine.NamedBy(d)) if (ok.Add(x)) todo.Push(x);
                    var secret = eng.State.Objects.Values.Where(o => !eng.VisibleTo(seat, o.Id) && !ok.Contains(o.DefinitionId)).Select(o => o.DefinitionId).Distinct().ToList(); secrets += secret.Count;
                    var words = secret.Concat(secret.Select(x => eng.Cards.Get(x).Name)).Where(w => w.Length > 0 && w != "cancel" && !SubtypeTable.All.Contains(w)).Select(w => JsonSerializer.Serialize(w)).ToArray(); // a whole string, in its quotes; not for a card called as a word of the rules is (Mountain, Soldier, cancel)
                    void Look(string where, string json) { foreach (var w in words) if (json.Contains(w, StringComparison.Ordinal)) bad[where + " " + w] = bad.GetValueOrDefault(where + " " + w) + 1; }
                    foreach (var d in im.Cards.All) if (d.Id != GameEngine.HiddenDefinitionId && !ok.Contains(d.Id)) bad["definition " + d.Id] = 1;
                    Look("state", GameSerialization.SnapshotToJson(im.State)); Look("log", GameSerialization.LogToJson(LogOf(im))); var loop = new FuzzTests.LoopSeen();
                    for (int i = 0; i < 20 && game.Pending != null && !game.IsOver; i++)
                    {
                        Look("question " + game.Pending.Kind, Json(game.Pending)); if (i % 5 == 0) for (int p = 0; p < im.State.Players.Length; p++) Look("view", Json(game.View(p)));
                        FuzzTests.RandomDecision(im, game.Pending, rng, 0, loop);
                    }
                }
                finally { FuzzTests.OnStep = hold; }
            };
            try { FuzzTests.RunOneManaAwareSeed(seed, cz: commanders ? new FuzzTests.CzReach() : null, players: commanders ? 4 : null); } finally { FuzzTests.OnStep = null; }
        }
        Console.WriteLine($"  names: {points} positions, {secrets} secret cards"); Assert.Equal("", string.Join("; ", bad.Keys.Take(8)), "named"); Assert.True(points >= 60 && secrets > 300, $"not vacuous: {points}, {secrets}");
    }

    // ------------------------------------------------------------------ the truth test
    /// <summary>The real hidden cards guessed and the real random state passed as the seed: the imagined game goes as a fork of the real one does, event for event, hidden ids aside.</summary>
    [MtgTest]
    public static void Test_Imagine_WithTheRealCards_GoesAsTheRealGame()
    {
        int points = 0, answers = 0; var kinds = new SortedSet<string>();
        Positions(Seeds(20, 8, true).Concat(Seeds(0, 24, false)).Concat(new (ulong, bool)[] { (26, false), (90, false) }), 41, (eng, seat, rng) =>
        {
            var s = eng.State; var real = eng.TestFork(); string Def(int id) => s.Objects[id].DefinitionId;
            var guess = new Guess(eng.Cards, s.Rng.S, s.Players.Select(p => new SeatGuess(p.Index, p.Hand.Select(id => (string?)Def(id)).ToImmutableArray(), p.Library.Select(id => (string?)Def(id)).ToImmutableArray(),
                FaceDown(eng, p.Index).Select(id => (string?)Def(id)).ToImmutableArray())).ToImmutableArray());
            var game = Must(eng.Seat(seat).Imagine(guess)); var im = Inside(game); var t = im.State; points++;
            var back = new Dictionary<int, int>(); void Pair(ImmutableArray<int> x, ImmutableArray<int> y) { for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) back[x[i]] = y[i]; }
            foreach (var p in s.Players) { Pair(t.Players[p.Index].Hand, p.Hand); Pair(t.Players[p.Index].Library, p.Library); } Pair(t.Exile, s.Exile);
            // the ids of replacements that come from an object hold its id (ReplacementEngine.DecodeSelfEntryId)
            string Real(string json) => Regex.Replace(json, @"-?\b\d{8,10}\b", m => !long.TryParse(m.Value, out long n) || n is > int.MaxValue or < int.MinValue ? m.Value : n < 0
                ? ReplacementEngine.DecodeSelfEntryId((int)n) is { } of && back.TryGetValue(of.OldObjectId, out int o) ? (-(o * 64 + of.AbilityIndex + 1)).ToString() : m.Value : back.TryGetValue((int)n, out int r) ? r.ToString() : m.Value);
            var loop = new FuzzTests.LoopSeen(); var play = new Random(rng.Next());
            for (int i = 0; i < 60 && game.Pending != null && !game.IsOver; i++)
            {
                Assert.Equal(Json(real.Pending), Real(Json(game.Pending)), $"the question after {i} answers");
                for (int p = 0; p < s.Players.Length; p++) Assert.Equal(Json(real.ViewFor(p)), Real(Json(game.View(p))), $"seat {p}'s view after {i} answers");
                kinds.Add(game.Pending.Kind); int at = LogOf(im).Count, rat = LogOf(real).Count;
                FuzzTests.RandomDecision(im, game.Pending, play, 0, loop);
                foreach (var d in LogOf(im).Skip(at).OfType<DecisionLoggedEvent>())
                {
                    var say = ((DecisionLoggedEvent)GameSerialization.LogFromJson(Real(GameSerialization.LogToJson(new GameEvent[] { d })))[0]).Response;
                    var r = real.SubmitDecision(say); Assert.True(r.Ok, $"the real game refuses {say}: {r.Rejection}"); answers++;
                }
                Assert.Equal(GameSerialization.LogToJson(LogOf(real).Skip(rat).ToList()), Real(GameSerialization.LogToJson(LogOf(im).Skip(at).ToList())), $"what happened at answer {i}");
            }
        });
        Console.WriteLine($"  as the real game: {points} positions, {answers} answers; questions: {string.Join(" ", kinds)}"); Assert.True(points >= 60 && answers > 2000, "not vacuous");
    }

    // ------------------------------------------------------------------ to the end, and the real game unchanged
    [MtgTest]
    public static void Test_Imagine_PlaysToTheEnd_AndTheRealGameStays()
    {
        int games = 0, over = 0, left = 0; var kinds = new SortedDictionary<string, int>(); var events = new HashSet<Type>();
        Positions(Seeds(40, 5, true).Concat(Seeds(30, 12, false)), 149, (eng, seat, rng) =>
        {
            var (state, pending, count, text) = (eng.State, eng.Pending, LogOf(eng).Count, GameSerialization.SnapshotToJson(eng.State));
            var fields = typeof(GameEngine).GetFields(All).Where(f => f.Name is not ("_known" or "_noTargets" or "_boardMana")).Select(f => (f, f.GetValue(eng))).ToList();
            var game = Must(eng.Seat(seat).Imagine(AnyGuess(eng, rng))); var im = Inside(game); var loop = new FuzzTests.LoopSeen(); int start = LogOf(im).Count, s0 = im.State.Players.Count(p => !p.IsAlive); games++;
            for (int i = 0; i < 1500 && game.Pending != null && !game.IsOver; i++)
            {
                kinds[game.Pending.Kind] = kinds.GetValueOrDefault(game.Pending.Kind) + 1; FuzzTests.RandomDecision(im, game.Pending, rng, 0, loop);
                if (i % 50 == 0) { for (int p = 0; p < im.State.Players.Length; p++) game.View(p); }
            }
            if (im.State.Players.Count(p => !p.IsAlive) > s0 && im.State.Players.Length > 2) left++; if (game.IsOver) over++; else Assert.True(game.Pending != null, "it waits for an answer"); foreach (var e in LogOf(im).Skip(start)) events.Add(e.GetType());
            Assert.True(ReferenceEquals(state, eng.State) && ReferenceEquals(pending, eng.Pending) && LogOf(eng).Count == count && GameSerialization.SnapshotToJson(eng.State) == text, "I24: the real game is as it was");
            foreach (var (f, v) in fields) Assert.True(Equals(v, f.GetValue(eng)), $"I24: {f.Name}");
        });
        Console.WriteLine($"  to the end: {over} of {games} games over; questions: {string.Join(" ", kinds.Select(kv => $"{kv.Key}={kv.Value}"))}");
        Assert.True(over >= 5, $"{over} ended"); foreach (var t in new[] { typeof(SpellCastEvent), typeof(AbilityActivatedEvent), typeof(DamageDealtEvent), typeof(LibraryShuffledEvent), typeof(DiceRolledEvent), typeof(PlayerLostEvent) }) Assert.True(events.Contains(t), $"reached: {t.Name}"); Assert.True(left > 0, "800.4a: a player left a game that had more than two");
    }

    // ------------------------------------------------------------------ what it says no to, blank cards, commanders
    [MtgTest]
    public static void Test_Imagine_Refusals_SayNothingHidden()
    {
        var eng = AuraTests.New(3, "a_plain", "grizzly", hand: "a_mine a_plain", theirHand: "a_land"); var (s, before) = (eng.State, LogOf(eng).Count); ImmutableArray<string?> Blank(int n) => Enumerable.Repeat<string?>(null, n).ToImmutableArray();
        ImagineResult Ask(int seat, params SeatGuess[] g) => eng.Seat(seat).Imagine(new Guess(new CardDatabase(Array.Empty<CardDefinition>()), 3, g.ToImmutableArray()));
        void No(ImagineResult r, string why) => Assert.True(r.Game == null && r.Refused!.Contains(why), $"{r.Refused} ({why})");
        int hand = s.Players[1].Hand.Length, lib = s.Players[1].Library.Length;
        No(Ask(1), "this seat has priority"); No(eng.ImagineFor(7, new Guess(eng.Cards, 1, default)), "No seat 7"); No(eng.Seat(0).Imagine(new Guess(null!, 1, default)), "no Definitions"); No(Ask(0, new SeatGuess(5, default, default)), "no such seat");
        No(Ask(0, new(1, Blank(hand), default), new(1, default, default)), "twice"); No(Ask(0, new SeatGuess(1, Blank(hand + 1), default)), $"has {hand + 1} entries; the zone has {hand} cards"); No(Ask(0, new SeatGuess(1, default, Blank(lib - 1))), "library"); No(Ask(0, new SeatGuess(1, default, default, Blank(1))), "face-down exile");
        No(Ask(0, new SeatGuess(1, Blank(hand).SetItem(0, "a_land"), default)), "\"a_land\", which is neither"); // it is in that hand, and in the real game's database
        // a card the engine can't play: refused by name, from the guess's own Definitions, where it would change something; for a card the seat sees already the entry changes nothing
        var cant = new CardDatabase(new[] { new CardDefinition("odd_card", "Odd Card", "", null, null, null, "") { Supported = false, UnsupportedReason = "a rule nobody built" } });
        ImagineResult Odd(CardDatabase d, int of) => eng.Seat(0).Imagine(new Guess(d, 3, ImmutableArray.Create(new SeatGuess(of, Enumerable.Repeat<string?>("ODD_CARD", s.Players[of].Hand.Length).ToImmutableArray(), default))));
        No(Odd(cant, 1), "\"Odd Card\" (odd_card), a card the engine doesn't support"); Must(Odd(cant, 0)); No(Odd(new CardDatabase(Array.Empty<CardDefinition>()), 1), "\"ODD_CARD\", which is neither");
        var mine = Must(Ask(0, new SeatGuess(1, Blank(hand).SetItem(0, "a_mine").SetItem(1, "GRIZZLY"), default), new SeatGuess(0, Enumerable.Repeat<string?>("no such card", s.Players[0].Hand.Length).ToImmutableArray(), default))); // its own cards, and a name for a card it sees
        Assert.Equal("a_mine,grizzly", string.Join(",", mine.View(1).Self.Hand.Take(2).Select(c => c.DefinitionId))); Assert.Equal(Json(eng.ViewFor(0)), Json(mine.View(0)), "its own view is as it was");
        Assert.True(mine.CardFacts("a_mine")?.Name == "a_mine" && mine.CardFacts("a_land") == null, "facts of the imagined cards only"); Assert.True(eng.State == s && LogOf(eng).Count == before);
        var q = mine.Pending!; Assert.True(!mine.Submit(new PriorityActionResponse(q.RequestId, 0, PriorityActionType.CastSpell, 12345)).Ok && ReferenceEquals(q, mine.Pending), "an illegal answer changes nothing");
        Assert.True(mine.Submit(new PriorityActionResponse(q.RequestId, 0, PriorityActionType.ProposeLoop) { Loop = 0, Times = 2 }).Rejection!.Reason.Contains("played on"), "no loops to propose");
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "a_plain"))) is var cast && cast.Ok && eng.Pending is not PriorityActionRequest, $"inside a cast: {cast.Rejection}"); No(Ask(0), "only while");
    }

    /// <summary>Nothing guessed: every hidden card is blank. It is drawn, held and discarded, and never offered; the game goes on to its end by damage and empty libraries.</summary>
    [MtgTest]
    public static void Test_Imagine_BlankCards_AreNeverPlayable()
    {
        int n = 0;
        Positions(Seeds(70, 3, true).Concat(Seeds(70, 3, false)), 83, (eng, seat, rng) =>
        {
            var game = Must(eng.Seat(seat).Imagine(new Guess(new CardDatabase(Array.Empty<CardDefinition>()), 9, default))); var im = Inside(game); var loop = new FuzzTests.LoopSeen();
            for (int i = 0; i < 300 && game.Pending != null && !game.IsOver; i++)
            {
                if (game.Pending is PriorityActionRequest p) foreach (var a in p.Available) Assert.True(a.Type == PriorityActionType.Pass || a.DefinitionId != GameEngine.HiddenDefinitionId, "a blank card is offered");
                FuzzTests.RandomDecision(im, game.Pending, rng, 0, loop);
            }
            if (im.State.Players.Any(p => p.Hand.Any(id => im.State.Objects[id].DefinitionId == GameEngine.HiddenDefinitionId))) n++;
        }, most: 2);
        Assert.True(n >= 5, $"blanks were held in {n}");
    }

    /// <summary>903.3: a hidden commander is where the guess first puts its card (hand before library); with the guess naming it nowhere it is nowhere, and its name and its damage stay known.</summary>
    [MtgTest]
    public static void Test_Imagine_HiddenCommander_IsWhereTheGuessPutsIt()
    {
        int n = 0;
        Positions(Seeds(80, 3, true), 53, (eng, seat, rng) =>
        {
            eng = CommanderHidden(eng, seat, rng); var s = eng.State;
            foreach (var o in s.Objects.Values.Where(o => o.CommanderKey != null && !eng.VisibleTo(seat, o.Id)))
            {
                var p = s.Players[o.OwnerIndex]; int key = o.CommanderKey!.Value, hand = p.Index == seat ? 0 : p.Hand.Length; if (p.Library.Length < 5) continue; n++;
                ImmutableArray<string?> At(int len, params int[] at) => Enumerable.Range(0, len).Select(i => at.Contains(i) ? o.DefinitionId : null).ToImmutableArray();
                GameObject? Key(SeatGuess g) => Inside(Must(eng.Seat(seat).Imagine(new Guess(eng.Cards, 1, ImmutableArray.Create(g))))).State is var t && t.Objects.Values.SingleOrDefault(x => x.CommanderKey == key) is { } f ? f : null;
                Assert.True(Key(new(p.Index, default, At(p.Library.Length, 2, 4)))?.Id is int lib && Inside(Must(eng.Seat(seat).Imagine(new Guess(eng.Cards, 1, default)))).State.Players[p.Index].Library.IndexOf(lib) == 2, "the first one in the library");
                if (hand > 1) Assert.Equal(Zone.Hand, Key(new(p.Index, At(p.Hand.Length, 1), At(p.Library.Length, 2)))!.Zone, "the hand first");
                Assert.True(Key(new(p.Index, default, default)) == null, "nowhere"); Assert.Equal(o.DefinitionId, Call<string>(Inside(Must(eng.Seat(seat).Imagine(new Guess(eng.Cards, 1, default)))), "CommanderDefId", key));
            }
        });
        Assert.True(n > 5, $"{n}");
    }

    // ------------------------------------------------------------------ the tables
    [MtgTest]
    public static void Test_Imagine_Tables_NameEveryField_Event_AndDefinitionMember()
    {
        var fields = typeof(GameEngine).GetFields(All).Select(f => f.Name).ToHashSet(); Assert.True(fields.SetEquals(GameEngine.ImaginedFieldTable.Keys), string.Join(", ", fields.Except(GameEngine.ImaginedFieldTable.Keys)));
        var events = typeof(GameEvent).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(GameEvent)) && !t.IsAbstract).ToHashSet();
        Assert.Equal("", string.Join(", ", events.Except(GameEngine.ImaginedLogTable.Keys).Concat(GameEngine.ImaginedLogTable.Keys.Except(events)).Select(t => t.Name)), "event types nobody has looked at");
        // each string member that looks like a definition's name is walked, or said not to be one
        var not = new HashSet<string> { "Of", "OracleId", "KeywordOf", "Turn", "WhileTurn" /* whose turn */, "GrantFrom" /* an effect of the ability */, "Id" /* the definition itself */ }; var asm = typeof(GameState).Assembly; var looks = new SortedSet<string>();
        foreach (var t in InvariantTests.ReachableTypes(typeof(GameState)).Concat(InvariantTests.ReachableTypes(typeof(CardDefinition))).Where(t => t.Assembly == asm && !t.IsEnum))
            foreach (var p in t.GetProperties(All).Where(p => p.DeclaringType == t && (p.PropertyType == typeof(string) || p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Contains(typeof(string))) && Regex.IsMatch(p.Name, "(Id|Ids|Def|Of|From|Face|Turn|Controls)$"))) looks.Add(p.Name);
        Assert.Equal("", string.Join(", ", looks.Except(GameEngine.DefinitionMembers).Except(not)), "string members nobody has looked at");
    }

    /// <summary>No record of the imagined state holds the id of a real card that is hidden from the seat: what holds ids is TokenGroupTests.Ids.</summary>
    [MtgTest]
    public static void Test_Imagine_NoRecordHoldsAHiddenCardsId()
    {
        int held = 0; var bad = new SortedSet<string>();
        Positions(Seeds(50, 6, true).Concat(Seeds(0, 32, false)).Concat(new (ulong, bool)[] { (26, false), (90, false) }), 23, (eng, seat, rng) =>
        {
            var hidden = eng.State.Objects.Values.Where(o => !eng.VisibleTo(seat, o.Id) || o.Zone == Zone.Library).Select(o => o.Id).ToHashSet(); var t = Inside(Must(eng.Seat(seat).Imagine(AnyGuess(eng, rng)))).State;
            foreach (var (member, id) in IdsIn(t)) { held++; if (hidden.Contains(id)) bad.Add(member); }
            Assert.True(t.Objects.Keys.All(id => !hidden.Contains(id)), "the cards themselves");
        });
        Assert.Equal("", string.Join(", ", bad)); Assert.True(held > 10000, $"{held}");
    }
    private static IEnumerable<(string, int)> IdsIn(object? x, string member = "", int depth = 0)
    {
        if (x is null or string || depth > 14) yield break;
        if (x is int n) { if (TokenGroupTests.Ids.ContainsKey(member)) yield return (member, n); yield break; }
        var t = x.GetType(); if (t.IsPrimitive || t.IsEnum) yield break;
        if (x is IEnumerable list) { if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)t.GetProperty("IsDefault")!.GetValue(x)!) yield break; foreach (var e in list) foreach (var y in IdsIn(e, member, depth + 1)) yield return y; yield break; }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)) { foreach (var y in IdsIn(t.GetProperty("Value")!.GetValue(x), member, depth + 1)) yield return y; yield break; }
        if (t.Assembly != typeof(GameState).Assembly) yield break;
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.CanWrite)) foreach (var y in IdsIn(p.GetValue(x), t.Name + "." + p.Name, depth + 1)) yield return y;
    }
}
