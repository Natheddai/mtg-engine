using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using Ab = MtgEngine.GameEngine.PlayFromExileAblation;

namespace MtgEngine.Tests;

/// <summary>Playing cards from exile (D99; ruling ENGINE-2026-12-24-play-from-exile, its required cases, and the walkthrough's section 8). The deck cards are
/// data/shapes/exile-*.json; the "p_" cards are made up (a deck card with another name and cost, or one plain mechanic). Every scenario ends with Done.</summary>
public static partial class PlayFromExileTests
{
    internal const string You = "{\"of\":\"player\",\"controller\":\"you\"}";
    private const string PT = ",\"power\":2,\"toughness\":2";
    internal static string ExileTop(string play, string count = "1") => "{\"node\":\"exileTop\",\"count\":" + count + (play == "" ? "" : ",\"play\":\"" + play + "\"") + ",\"target\":" + You + "}";
    private static string Does(params string[] effects) => "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[" + string.Join(",", effects) + "]}";
    private static string Gain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string Hit(int n) => ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":" + n + ",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}";
    private static string Real(string file) => JsonDocument.Parse(Shape(file)).RootElement.GetProperty("cards")[0].GetRawText();
    internal static readonly string[] Files = { "exile-cori-mountain-monastery", "exile-outpost-siege", "exile-dragonhawk" };
    /// <summary>The deck card under another id and name, free to cast, with <paramref name="swaps"/> made in its text.</summary>
    private static string Free(string file, string id, params (string, string)[] swaps)
    {
        var o = System.Text.Json.Nodes.JsonNode.Parse(Real(file))!;
        o["id"] = id; o["oracleId"] = id; o["name"] = id; if (o["manaCost"] != null) o["manaCost"] = "{0}";
        string s = o.ToJsonString();
        foreach (var (a, b) in swaps) { if (!s.Contains(a, StringComparison.Ordinal)) throw new Exception("setup: no " + a); s = s.Replace(a, b); }
        return s;
    }
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = AuraTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var bad = new List<string>();
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { if (!d.Supported) bad.Add($"{d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        foreach (var f in Files) Add(Shape(f));
        Add(Shape("b5-torbran"));
        Add("{\"schemaVersion\":\"0.13\",\"cards\":[" + FTests.KnightCard + "," + FTests.HunterCard + "]}");
        Add(File43(
            Free(Files[1], "p_siege"), Free(Files[2], "p_hawk", ("\"types\":[\"Creature\"],\"supertypes\"", "\"types\":[\"Creature\"],\"colors\":[\"R\"],\"supertypes\"")), Free(Files[2], "p_lifehawk", ("[\"flying\"]", "[\"flying\",\"lifelink\"]")), Free(Files[2], "p_hasty", ("[\"flying\"]", "[\"flying\",\"haste\"]")),
            Free(Files[1], "p_beast", ("[\"Enchantment\"]", "[\"Creature\"],\"power\":2,\"toughness\":2")), Free(Files[0], "p_cori", ("{3}{R}", "{0}")),
            C("p_mirror", "Enchantment", "", "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterAsCopy\",\"of\":{\"types\":[\"Enchantment\"]},\"optional\":true},\"duration\":\"indefinite\"}"),
            C("p_turn", "Artifact", "", Does(ExileTop("untilEndOfTurn"))), C("p_next", "Artifact", "", Does(ExileTop("untilEndOfYourNextTurn"))), C("p_endstep", "Artifact", "", Does(ExileTop("untilYourNextEndStep"))),
            C("p_only", "Artifact", "", Does(ExileTop(""))), C("p_all", "Artifact", "", Does(ExileTop("untilEndOfTurn", "50"))),
            C("p_spell", "Sorcery", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + ExileTop("untilEndOfTurn", "2") + "]}"),
            C("p_gain", "Instant", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + Gain(3) + "]}"), C("p_shot", "Instant", Hit(1)),
            C("p_bear", "Creature", PT), C("p_big", "Creature", ",\"power\":4,\"toughness\":4"), C("p_huge", "Creature", ",\"power\":6,\"toughness\":6"),
            C("p_three", "Creature", PT).Replace("{0}", "{3}"), C("p_green", "Instant", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + Gain(1) + "]}").Replace("{0}", "{3}{G}"),
            C("p_gate", "Land", "", "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"unless\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Island\"]}},\"duration\":\"indefinite\"}",
                "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[" + Gain(2) + "]}"),
            C("p_cradle", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"orColors\":[\"R\"],\"amount\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}},\"target\":" + You + "}]}"),
            C("p_spawn", "Creature", PT, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"amount\":1,\"target\":" + You + "}]}"),
            C("p_legend", "Creature", ",\"supertypes\":[\"Legendary\"]" + PT)));
        if (bad.Count > 0) throw new Exception("setup: " + string.Join("; ", bad));
        return _db = new CardDatabase(all.Values);
    }

    // ---------------------------------------------------------------- driving
    private static string[] S(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    /// <summary>Player 0's main phase, these permanents in play, <paramref name="top"/> on top of player 0's library in that order.</summary>
    internal static GameEngine Game(string mine, string top = "", string theirs = "", string hand = "", int players = 2, string word = "Khans", int seat = 0)
    {
        var parts = Enumerable.Range(0, players).Select(p => p == 0 ? S(mine).Concat(S(top)).Concat(S(hand)) : p == 1 ? S(theirs) : Array.Empty<string>());
        var eng = TestHelpers.NewGame(parts.Select(x => TestHelpers.Deck(x.GroupBy(y => y).Select(g => (g.Key, g.Count())).Prepend(("plains", 40)).ToArray())).ToList(), 11, Db());
        TestHelpers.KeepAllMulligans(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, seat, true) && e.State.TurnNumber > 2);
        Top(eng, S(top));
        foreach (var (p, ids) in new[] { (0, S(mine)), (1, S(theirs)) })
            foreach (var id in ids) { eng.TestMoveObject(Find(eng, p, id), Zone.Battlefield); Word(eng, word); }
        foreach (var id in S(hand)) eng.TestMoveObject(Find(eng, 0, id), Zone.Hand);
        Top(eng, S(top));
        return eng;
    }
    private static int Find(GameEngine eng, int p, string id) => eng.State.Objects.Values.First(o => o.OwnerIndex == p && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Hand && o.OwnerIndex == p && o.DefinitionId == id).Id;
    /// <summary>These cards, wherever they are in the library or hand, on top of player 0's library.</summary>
    internal static void Top(GameEngine eng, params string[] ids)
    {
        var top = new List<int>();
        foreach (var id in ids)
        {
            int c = eng.State.Players[0].Library.Append(-1).First(x => x < 0 || O(eng, x).DefinitionId == id && !top.Contains(x));
            if (c < 0) { eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, id), Zone.Library); c = eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id && !top.Contains(x)); }
            top.Add(c);
        }
        if (top.Count > 0) eng.TestFact(new LibraryShuffledEvent(0, 0, top.Concat(eng.State.Players[0].Library.Except(top)).ToImmutableArray(), eng.State.Rng.S));
    }
    /// <summary>Settle, answering the entry question with <paramref name="word"/>, any other with its first option.</summary>
    private static void Word(GameEngine eng, string word)
    {
        for (Settle(eng); eng.Pending is EntryChoiceRequest or ReplacementOrderRequest; Settle(eng))
            if (eng.Pending is ReplacementOrderRequest ro) LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, ro.CandidateReplacementIds)));
            else { var q = (EntryChoiceRequest)eng.Pending; LeaveForced.Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, q.EntryKind == "word" ? word : q.Options[0]))); }
    }
    private static void Use(GameEngine eng, string id, bool settle = true)
    {
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, id), eng.Cards.Get(id).Activated!.Count - 1));
        if (settle) Settle(eng);
    }
    private static IEnumerable<int> Exiled(GameEngine eng, string? id = null) => eng.State.Exile.Where(x => O(eng, x).OwnerIndex == 0 && (id == null || O(eng, x).DefinitionId == id));
    private static int Ex(GameEngine eng, string id) => Exiled(eng, id).Append(-1).First();
    private static bool May(GameEngine eng, int card, PriorityActionType a) => eng.Pending is PriorityActionRequest pr && pr.Available.Any(x => x.Type == a && x.CardObjectId == card);
    private static bool MayCast(GameEngine eng, string id) => May(eng, Ex(eng, id), PriorityActionType.CastSpell);
    private static bool MayPlay(GameEngine eng, string id) => May(eng, Ex(eng, id), PriorityActionType.PlayLand);
    /// <summary>The offer and the answer agree: an action that isn't offered is refused and changes nothing (I15).</summary>
    private static void Refused(GameEngine eng, int card, PriorityActionType a, string why)
    {
        var pr = (PriorityActionRequest)eng.Pending!; int log = eng.Log.Count;
        Assert.False(May(eng, card, a), "not offered: " + why);
        Assert.True(!eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, a, card)).Ok && eng.Log.Count == log && ReferenceEquals(eng.Pending, pr), "refused: " + why);
    }
    private static void CastEx(GameEngine eng, string id, int? target = null, PriorityActionType a = PriorityActionType.CastSpell) => TestHelpers.Cast(eng, 0, Ex(eng, id), target, a);
    private static void PlayEx(GameEngine eng, string id) { TestHelpers.PlayLand(eng, 0, Ex(eng, id)); Word(eng, ""); }
    private static bool Permission(GameEngine eng, int card) => (eng.State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Any(p => p.ObjectId == card);
    private static void Until(GameEngine eng, Func<GameEngine, bool> at) => LeaveForced.Until(eng, at);
    private static void To(GameEngine eng, int turn, TurnStep step, int player) => Until(eng, e => e.State.TurnNumber == turn && e.State.Step == step && e.Pending is PriorityActionRequest p && p.PlayerIndex == player);
    private static void Ablate(string why, Ab a, Action test)
    {
        test();
        GameEngine.TestPlayFromExileAblation = a; bool threw = false;
        try { test(); } catch (Exception) { threw = true; } finally { GameEngine.TestPlayFromExileAblation = Ab.None; }
        Assert.True(threw, "ablation: " + why);
    }
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;

    // ---------------------------------------------------------------- "play" (701.18b, 116.2a, 305.2)
    /// <summary>A land is played only in your main phase with an empty stack, and uses the land play (rulings 2014-11-24, 2025-04-04).</summary>
    [MtgTest]
    public static void Test_PlayExile_Land_UsesTheLandPlay() => Ablate("a land from exile uses no land play", Ab.FreeLand, () =>
    {
        var eng = Game("p_next p_next", "plains p_gate", hand: "p_gain");
        Use(eng, "p_next"); Use(eng, "p_next");
        int plains = Ex(eng, "plains"), gate = Ex(eng, "p_gate"), before = eng.State.Players[0].LandsPlayedThisTurn;
        Assert.True(plains > 0 && gate > 0, "both exiled");
        Assert.True(MayPlay(eng, "plains") && MayPlay(eng, "p_gate"), "both may be played");
        Cast(eng, "p_gain"); Refused(eng, plains, PriorityActionType.PlayLand, "a spell is on the stack"); Settle(eng);
        PlayEx(eng, "p_gate");
        Assert.True(O(eng, On(eng, "p_gate")).Tapped, "entered tapped, as from a hand"); Assert.Equal(25, Life(eng, 0), "3 from the spell, 2 from its enters trigger");
        Assert.Equal(before + 1, eng.State.Players[0].LandsPlayedThisTurn, "the land play");
        Refused(eng, plains, PriorityActionType.PlayLand, "one land a turn (305.2)");
        Refused(eng, plains, PriorityActionType.CastSpell, "a land is never cast (305.9)");
        int t = eng.State.TurnNumber; Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Refused(eng, plains, PriorityActionType.PlayLand, "their turn");
        To(eng, t + 2, TurnStep.Main1, 0); PlayEx(eng, "plains"); Assert.True(!Permission(eng, plains) && Ex(eng, "plains") < 0, "played");
        Done(eng);
    });

    /// <summary>A spell keeps its cost and its timing; only that player may cast it; the permission is the player's, not the source's; a card nobody plays stays in
    /// exile for good (rulings: Armory Paladin 2024-03-08, Showdown of the Skalds 2021-02-05).</summary>
    [MtgTest]
    public static void Test_PlayExile_Spell_CostTimingAndSource() => Ablate("\"until end of turn\" never ends", Ab.NoTurnEnd, () =>
    {
        var eng = Game("p_turn p_turn p_turn plains plains", "p_three p_gain p_bear", hand: "plains");
        Use(eng, "p_turn"); Use(eng, "p_turn"); Use(eng, "p_turn");
        int three = Ex(eng, "p_three"), bear = Ex(eng, "p_bear");
        foreach (int x in eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == "p_turn").ToArray()) eng.TestMoveObject(x, Zone.Graveyard);
        var poor = (PriorityActionRequest)eng.Pending!; Assert.True(!eng.SubmitDecision(new PriorityActionResponse(poor.RequestId, 0, PriorityActionType.CastSpell, three)).Ok && O(eng, three).Zone == Zone.Exile && Permission(eng, three), "{3} from two lands");
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "plains")); TestHelpers.TapAllLands(eng, 0);
        CastEx(eng, "p_gain"); Refused(eng, bear, PriorityActionType.CastSpell, "a creature, with a spell on the stack"); Settle(eng);
        CastEx(eng, "p_three"); Assert.Equal(0, eng.State.Players[0].Mana.Total, "its cost was paid"); Settle(eng);
        Assert.True(On(eng, "p_three") > 0 && Life(eng, 0) == 23 && MayCast(eng, "p_bear"), "both cast, the source gone; the third still may be");
        Until(eng, e => e.Pending is PriorityActionRequest { PlayerIndex: 1 }); Assert.False(((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == bear), "not the other player");
        Until(eng, e => e.State.ActivePlayer == 1); Assert.False(Permission(eng, bear), "514.2: ended at cleanup");
        Until(eng, e => LeaveForced.PriorityFor(e, 0, true)); Refused(eng, bear, PriorityActionType.CastSpell, "the turn is over");
        Assert.Equal(Zone.Exile, O(eng, bear).Zone, "it stays in exile"); Done(eng);
    });

    /// <summary>As many as there are (609.3); an empty library exiles nothing, and nobody loses for it (704.5b is about drawing). Without `play` nothing may be played.</summary>
    [MtgTest]
    public static void Test_PlayExile_EmptyLibrary_NoPermission_AndASpell()
    {
        var eng = Game("p_all p_only", "p_bear p_gain", hand: "p_spell"); Use(eng, "p_only");
        Refused(eng, Ex(eng, "p_bear"), PriorityActionType.CastSpell, "exiled without permission"); Assert.True(eng.State.PlayPermissions == null, "none");
        Cast(eng, "p_spell"); Settle(eng); Assert.True(MayCast(eng, "p_gain") && Exiled(eng).Count() == 3, "a spell exiles two");
        int left = eng.State.Players[0].Library.Length; Use(eng, "p_all");
        Assert.True(eng.State.Players[0].Library.IsEmpty && Exiled(eng).Count() == left + 3, "all of them"); Use(eng, "p_all");
        Assert.True(eng.State.Players[0].IsAlive && eng.State.TurnNumber > 0, "still in the game"); Done(eng);
    }

    /// <summary>An adventurer card may be cast as either half (716.3d; rulings 2022-06-10, 2020-04-17). As an Adventure it is exiled again: a new object, castable as
    /// the creature only, with no time limit. Exiled on your turn, its instant half can be cast on an opponent's.</summary>
    [MtgTest]
    public static void Test_PlayExile_Adventurer_EitherHalf()
    {
        string knight = Db().All.First(d => d.Name == "Test Knight").Id, hunter = Db().All.First(d => d.Name == "Test Hunter").Id;
        var eng = Game("p_next p_next p_bear", knight + " " + hunter); Use(eng, "p_next"); Use(eng, "p_next");
        int k = Ex(eng, knight), h = Ex(eng, hunter), t = eng.State.TurnNumber;
        Assert.True(May(eng, k, PriorityActionType.CastSpell) && May(eng, k, PriorityActionType.CastAdventure) && May(eng, h, PriorityActionType.CastAdventure), "either half");
        Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Refused(eng, k, PriorityActionType.CastSpell, "the creature, on their turn"); Refused(eng, h, PriorityActionType.CastAdventure, "the sorcery half, on their turn");
        CastEx(eng, knight, a: PriorityActionType.CastAdventure); Until(eng, e => e.State.Stack.IsEmpty);
        int again = Ex(eng, knight); Assert.True(again > 0 && again != k && Life(eng, 0) == 22, "the Adventure resolved; a new object in exile (400.7)");
        To(eng, t + 2, TurnStep.Main1, 0); Refused(eng, again, PriorityActionType.CastAdventure, "716.3d: not as an Adventure");
        To(eng, t + 4, TurnStep.Main1, 0); Refused(eng, h, PriorityActionType.CastSpell, "over since the last turn's cleanup");
        CastEx(eng, knight); Settle(eng); Assert.True(On(eng, knight) > 0, "still castable, two turns later"); Done(eng);
        // the creature half first: just a creature
        eng = Game("p_turn", knight); Use(eng, "p_turn"); CastEx(eng, knight); Settle(eng); Assert.True(On(eng, knight) > 0 && !eng.State.Exile.Any(x => O(eng, x).DefinitionId == knight), "cast as the creature"); Done(eng);
    }

    /// <summary>903.9a: the owner may move an exiled commander to the command zone; left in exile it is cast without the tax, and that cast doesn't raise it (903.8).</summary>
    [MtgTest]
    public static void Test_PlayExile_Commander()
    {
        foreach (bool home in new[] { true, false })
        {
            var decks = Enumerable.Range(0, 2).Select(p => TestHelpers.Deck(("plains", 40), ("p_turn", 1))).ToList();
            var eng = CommandZoneTests.Game(5, new() { new() { "p_legend" }, new() }, decks, 0, Db());
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true)); eng.TestMoveObject(Find(eng, 0, "p_turn"), Zone.Battlefield);
            TestHelpers.Cast(eng, 0, eng.State.Command.First(x => O(eng, x).DefinitionId == "p_legend")); Settle(eng); int key = O(eng, On(eng, "p_legend")).CommanderKey!.Value;
            int Casts() => eng.State.Players[0].CommanderCasts?.FirstOrDefault(c => c.Key == key)?.Casts ?? 0; int once = Casts();
            eng.TestMoveObject(On(eng, "p_legend"), Zone.Library, keepQuestion: true); Zones(eng, false); Top(eng, "p_legend");
            LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "p_turn"), 0)); Until1(eng); Zones(eng, home); Settle(eng);
            if (home) { Assert.True(eng.State.Command.Any(x => O(eng, x).DefinitionId == "p_legend") && eng.State.PlayPermissions == null, "in the command zone, the permission gone"); }
            else { Assert.True(MayCast(eng, "p_legend"), "for {0}: no tax"); CastEx(eng, "p_legend"); Settle(eng); Assert.True(On(eng, "p_legend") > 0 && Casts() == once, "the tax isn't raised"); }
            Done(eng);
        }
        static void Until1(GameEngine e) { for (int i = 0; i < 20 && e.Pending is PriorityActionRequest p && !e.State.Stack.IsEmpty; i++) LeaveForced.Ok(e.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); }
        static void Zones(GameEngine e, bool yes) { while (e.Pending is CommanderZoneChoiceRequest q) LeaveForced.Ok(e.SubmitDecision(new CommanderZoneChoiceResponse(q.RequestId, q.PlayerIndex, yes))); }
    }

    /// <summary>A spell countered or without a legal target goes to the graveyard with no permission left. A cast taken back at its payment (601.2h, 734.1) leaves the
    /// card in exile, still playable. An Aura is cast from there like any other spell, and not at all when nothing can be enchanted.</summary>
    [MtgTest]
    public static void Test_PlayExile_CastsThatFail()
    {
        var eng = Game("p_turn p_turn p_bear", "p_shot a_plain", hand: "p_shot p_shot"); Use(eng, "p_turn"); Use(eng, "p_turn"); int bear = On(eng, "p_bear"), aura = Ex(eng, "a_plain");
        Assert.True(May(eng, aura, PriorityActionType.CastSpell), "an Aura with something to enchant");
        // cancelled at its targets: nothing happened (I15)
        int shot = Ex(eng, "p_shot"), log = eng.Log.Count; var ask = (PriorityActionRequest)eng.Pending!; LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(ask.RequestId, 0, PriorityActionType.CastSpell, shot)));
        Assert.True(eng.Pending is TargetSelectionRequest, "its target"); LeaveForced.Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 0)));
        Assert.True(May(eng, shot, PriorityActionType.CastSpell) && O(eng, shot).Zone == Zone.Exile && Permission(eng, shot) && eng.Log.Skip(log).All(e => e is DecisionLoggedEvent), "in exile, still playable, only the two answers logged (I8)");
        CastEx(eng, "p_shot", bear); eng.TestMoveObject(bear, Zone.Graveyard); Settle(eng);
        Assert.True(eng.State.Objects.Values.Any(o => o.Zone == Zone.Graveyard && o.DefinitionId == "p_shot") && eng.State.PlayPermissions!.Count == 1, "fizzled: in the graveyard, no permission");
        Refused(eng, aura, PriorityActionType.CastSpell, "nothing to enchant"); Assert.Equal(Zone.Exile, O(eng, aura).Zone, "it stays"); Done(eng);
        eng = Game("p_turn p_bear", "a_plain"); Use(eng, "p_turn"); CastEx(eng, "a_plain", On(eng, "p_bear")); Settle(eng); Assert.Equal<int?>(On(eng, "p_bear"), HostId(eng, "a_plain"), "attached"); Done(eng);
        foreach (bool spawnFirst in new[] { false, true })
        {
            eng = Game("p_turn p_cradle p_spawn p_bear p_bear", "p_green"); Use(eng, "p_turn"); int card = Ex(eng, "p_green"), cr = On(eng, "p_cradle"), sp = On(eng, "p_spawn"), before = eng.State.PlayPermissions!.Count;
            var pr = (PriorityActionRequest)eng.Pending!; LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, card)));
            var q = (ManaSourcesRequest)eng.Pending!; LeaveForced.Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, (spawnFirst ? new[] { sp, cr } : new[] { cr, sp }).Select(s => q.Options.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray())));
            if (eng.Pending is ManaPaymentRequest m) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
            if (!spawnFirst) { Assert.True(eng.State.Stack.Length == 1 && eng.State.PlayPermissions == null, "cast"); Settle(eng); Done(eng); continue; }
            Assert.True(eng.State.Stack.IsEmpty && O(eng, card).Zone == Zone.Exile && Permission(eng, card) && eng.State.PlayPermissions!.Count == before, "taken back: in exile, still playable");
            eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Green, 1)); CastEx(eng, "p_green"); Settle(eng); Assert.Equal(21, Life(eng, 0), "cast after all"); Done(eng);
        }
    }

    /// <summary>A player who leaves takes their permissions along; cards they own leave exile (800.4a). A preview knows no card of a library.</summary>
    [MtgTest]
    public static void Test_PlayExile_LeaverAndPreview()
    {
        var eng = Game("p_next p_big", "p_gain p_bear plains", hand: "p_hawk", players: 3); Use(eng, "p_next"); CastHawk(eng); int gain = Ex(eng, "p_gain");
        Assert.True(eng.State.PlayPermissions is { Count: 3 } && eng.State.DelayedTriggers.Length == 1, "given"); var seen = eng.ViewFor(1).Exile.Single(c => c.ObjectId == gain).Playable!;
        Assert.Equal((0, "untilEndOfYourNextTurn", false), (seen.Player, seen.Until, seen.SpellOnly), "every seat sees who may play it, and until when"); eng.LeavePlayer(0); FuzzTests.ValidateState(eng);
        Assert.True(eng.State.PlayPermissions == null && eng.State.DelayedTriggers.IsEmpty && !eng.State.Exile.Contains(gain), "all gone"); Done(eng);
        Assert.True(DslVocabulary.ReadsHiddenOrRandom(CardEffect.ExileTop, null) && !DslVocabulary.ReadsHiddenOrRandom(CardEffect.DelayedDamage, null), "the preview leaves exileTop out by name");
    }

    // ---------------------------------------------------------------- Cori Mountain Monastery
    /// <summary>Ruling 2025-04-04: a Plains entering at the same time doesn't count; one already there does.</summary>
    [MtgTest]
    public static void Test_Cori_EntersTappedUnless()
    {
        foreach (var (board, with, tapped) in new[] { ("p_bear", "plains", true), ("p_bear", "", true), ("plains", "", false), ("island", "", false) })
        {
            var eng = Game(board, hand: "cori_mountain_monastery " + with); var ids = S("cori_mountain_monastery " + with).Select(x => Find(eng, 0, x)).ToArray();
            eng.TestMoveTogetherTo(Zone.Battlefield, ids); Settle(eng); Assert.Equal(tapped, O(eng, On(eng, "cori_mountain_monastery")).Tapped, $"{board} there, {with} with it"); Done(eng);
        }
        var e2 = Game("cori_mountain_monastery plains plains plains plains", "p_gain"); foreach (int x in e2.State.Battlefield.ToArray()) e2.TestFact(new ObjectTappedEvent(0, x, false));
        foreach (int i in Enumerable.Range(0, 4)) e2.TestFact(new ManaAddedEvent(0, 0, i == 0 ? ManaColor.Red : ManaColor.White, 1));
        Use(e2, "cori_mountain_monastery"); Assert.True(MayCast(e2, "p_gain") && O(e2, On(e2, "cori_mountain_monastery")).Tapped && e2.State.Players[0].Mana.Total == 0, "{3}{R}, {T}"); Done(e2);
    }

    /// <summary>"Until the end of your next turn" (514.2): the last turn it can be played, used on your own turn, on an opponent's, and before an extra turn of yours.</summary>
    [MtgTest]
    public static void Test_Cori_UntilTheEndOfYourNextTurn() => Ablate("\"until the end of your next turn\" never ends", Ab.NoNextTurnEnd, () =>
    {
        foreach (var (theirs, extra, more, what) in new[] { (false, false, 2, "yours: through your next turn"), (true, false, 1, "theirs: through your turn after it"), (false, true, 1, "an extra turn is your next turn") })
        {
            var eng = Game("p_cori plains", "p_gain"); if (theirs) Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
            if (extra) eng.AddExtraTurn(0);
            eng.TestFact(new ObjectTappedEvent(0, On(eng, "p_cori"), false)); int t = eng.State.TurnNumber; Use(eng, "p_cori"); int card = Ex(eng, "p_gain");
            To(eng, t + more, TurnStep.End, 0); Assert.True(eng.State.ActivePlayer == 0 && MayCast(eng, "p_gain"), what + ": still in its end step");
            Until(eng, e => e.State.TurnNumber == t + more + 1); Assert.True(!Permission(eng, card) && O(eng, card).Zone == Zone.Exile, what + ": over after it"); Done(eng);
        }
    });

    // ---------------------------------------------------------------- Outpost Siege
    /// <summary>Rulings 2014-11-24: only the chosen ability exists; Dragons has nothing to do with the creature type and sees creatures that leave with the Siege
    /// (603.10a); a new choice when it is cast again; a new controller keeps the old one.</summary>
    [MtgTest]
    public static void Test_Siege_OnlyTheChosenAbility()
    {
        SiegeWords();
        EffectHooks.TestChosenWordIgnored = true; bool threw = false;
        try { SiegeWords(); } catch (Exception) { threw = true; } finally { EffectHooks.TestChosenWordIgnored = false; }
        Assert.True(threw, "ablation: both abilities exist whatever the word");
    }
    private static void SiegeWords()
    {
        foreach (string word in new[] { "Khans", "Dragons" })
        {
            var eng = Game("p_siege p_bear p_bear", "p_gain", word: word); int siege = On(eng, "p_siege"); Assert.Equal(word, O(eng, siege).ChosenWord, "the word");
            Assert.Equal(1, EffectHooks.EffectiveTriggers(O(eng, siege), eng.State, eng.Cards).Count(), "one ability");
            eng.TestMoveObject(On(eng, "p_bear"), Zone.Hand); Hits(eng, word == "Dragons" ? 1 : 0, "a creature that isn't a Dragon left");
            int t = eng.State.TurnNumber; Until(eng, e => e.State.TurnNumber == t + 2 && e.State.Step == TurnStep.Main1); Assert.Equal(word == "Khans", Exiled(eng).Any(), "your upkeep");
            if (word == "Khans") Assert.True(Permission(eng, Exiled(eng).First()), "playable this turn");
            eng.TestMoveObject(On(eng, "p_bear"), Zone.Graveyard); Hits(eng, word == "Dragons" ? 2 : 0, "the second");
            string now = word == "Khans" ? "Dragons" : "Khans"; eng.TestMoveObject(siege, Zone.Hand); Settle(eng); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "p_siege")); Word(eng, now);
            Assert.Equal(now, O(eng, On(eng, "p_siege")).ChosenWord, "cast again: a new choice"); Done(eng);
        }
        // it leaves together with two creatures: each triggers
        var e2 = Game("p_siege p_bear p_bear", word: "Dragons"); e2.TestMoveTogetherTo(Zone.Graveyard, e2.State.Battlefield.Where(x => O(e2, x).DefinitionId != "plains" && O(e2, x).OwnerIndex == 0).ToArray()); Hits(e2, 2, "together"); Done(e2);
        // taken over: the same word, for the new controller's creatures
        e2 = Game("a_steal p_big", theirs: "p_beast", word: "Dragons"); int beast = On(e2, "p_beast"); LeaveForced.Ok(ActivatedAbilityTests.Act(e2, 0, On(e2, "a_steal"), 0, beast)); Settle(e2);
        Assert.Equal((0, "Dragons"), (EffectHooks.DerivedController(O(e2, beast), e2.State, e2.Cards), O(e2, beast).ChosenWord!), "yours now"); e2.TestMoveObject(On(e2, "p_big"), Zone.Graveyard); Hits(e2, 1, "your creature"); Done(e2);
    }
    /// <summary>The Dragons triggers go to player 1; <paramref name="n"/> points of damage in all so far.</summary>
    private static void Hits(GameEngine eng, int n, string why)
    {
        for (int i = 0; i < 60 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++)
            if (eng.Pending is AbilityTargetsRequest t) LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Player, 1))))); else if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(20 - n, Life(eng, 1), why);
    }
    /// <summary>Ruling 2014-11-24: a permanent that enters as a copy of a Siege makes its own choice (614.12c, 707.2).</summary>
    [MtgTest]
    public static void Test_Siege_ACopyMakesItsOwnChoice()
    {
        var eng = Game("p_siege", hand: "p_mirror", word: "Khans"); TestHelpers.AutoAnswerEntryChoice = false;
        try { TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "p_mirror")); } finally { TestHelpers.AutoAnswerEntryChoice = true; }
        Word(eng, "Dragons"); var all = eng.State.Battlefield.Select(x => O(eng, x)).Where(o => o.ChosenWord != null).Select(o => o.ChosenWord!).ToArray();
        Assert.Equal("Khans,Dragons", string.Join(",", all), "each its own"); Assert.True(eng.Log.OfType<CopiedEvent>().Any(), "a copy"); Done(eng);
    }
    // ---------------------------------------------------------------- Dragonhawk
    private static void CastHawk(GameEngine eng, string id = "p_hawk") { TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, id)); Settle(eng); }
    private static int[] DamageEvents(GameEngine eng, int p, int from = 0) => eng.Log.Skip(from).OfType<DamageDealtEvent>().Where(e => e.RecipientPlayerIndex == p).Select(e => e.Amount).ToArray();
    /// <summary>X is read once and counts Dragonhawk; one land played, one spell cast, one left: one hit of 2 to each opponent; the permission ends before the trigger
    /// is on the stack (500.4).</summary>
    [MtgTest]
    public static void Test_Dragonhawk_CountsWhatIsLeft() => Ablate("\"until your next end step\" never ends", Ab.NoNextEndStep, () =>
    {
        var eng = Game("p_big p_huge p_bear", "p_gain p_bear plains", hand: "p_hawk", players: 3); CastHawk(eng); Assert.Equal(3, Exiled(eng).Count(), "power 4 or greater: itself, 4 and 6, not 2");
        PlayEx(eng, "plains"); CastEx(eng, "p_gain"); Settle(eng); int left = Ex(eng, "p_bear"), t = eng.State.TurnNumber; Assert.True(MayCast(eng, "p_bear"), "until then");
        To(eng, t, TurnStep.End, 0); Assert.True(eng.State.Stack.Length == 1 && !Permission(eng, left), "triggered, nothing playable in response"); Refused(eng, left, PriorityActionType.CastSpell, "500.4");
        Settle(eng); Assert.Equal((23, 18, 18), (Life(eng, 0), Life(eng, 1), Life(eng, 2)), "2 to each opponent"); Assert.True(eng.State.DelayedTriggers.IsEmpty && (eng.State.ExileLinks == null || eng.State.ExileLinks.Count == 0), "once");
        Until(eng, e => e.State.TurnNumber == t + 3 && e.State.Step == TurnStep.Main1); Assert.Equal(18, Life(eng, 1), "never again"); Done(eng);
    });

    /// <summary>One hit of 2 for each card, not many hits (ruling 2018-04-27, Demonlord Belzenlok): an effect that adds damage adds once. A card played and exiled again is
    /// a new object and doesn't count (400.7); none left: no damage (120.8), and the ability still triggered.</summary>
    [MtgTest]
    public static void Test_Dragonhawk_OneHit_AndOnlyItsOwnCards()
    {
        string knight = Db().All.First(d => d.Name == "Test Knight").Id;
        var eng = Game("torbran p_big p_huge", "p_bear p_bear p_bear", hand: "p_hawk"); CastHawk(eng); int from = eng.Log.Count; To(eng, eng.State.TurnNumber, TurnStep.End, 0); Settle(eng);
        Assert.Equal("8", string.Join(",", DamageEvents(eng, 1, from)), "three cards: 6 at once, and Torbran's 2 once"); Done(eng);
        Ablate("cards are counted, not their own objects", Ab.CountByName, () =>
        {
            var e2 = Game("p_big p_only", knight + " p_gain p_bear", hand: "p_hawk"); CastHawk(e2); Use(e2, "p_only"); CastEx(e2, knight, a: PriorityActionType.CastAdventure); Settle(e2); CastEx(e2, "p_gain"); Settle(e2);
            Assert.Equal(2, Exiled(e2).Count(), "the Knight, exiled again, and another effect's card"); int f2 = e2.Log.Count;
            To(e2, e2.State.TurnNumber, TurnStep.End, 0); Assert.Equal(1, e2.State.Stack.Length, "it triggers"); Settle(e2); Assert.Equal(0, DamageEvents(e2, 1, f2).Length, "none left: no damage"); Done(e2);
        });
    }

    /// <summary>It enters and attacks in one turn: two abilities, two later triggers, each with its own cards. Its count is made as it resolves.</summary>
    [MtgTest]
    public static void Test_Dragonhawk_TwoTriggers_EachItsOwnCards()
    {
        var eng = Game("p_big", "p_bear p_bear p_gain p_gain p_gain", hand: "p_hasty"); CastHawk(eng, "p_hasty"); Assert.Equal(2, Exiled(eng).Count(), "two of 4 or more"); eng.TestMoveObject(On(eng, "p_big"), Zone.Graveyard); int hawk = On(eng, "p_hasty");
        for (int i = 0; i < 60 && !(eng.State.Step == TurnStep.EndOfCombat || eng.State.Step == TurnStep.Main2); i++)
            if (eng.Pending is DeclareAttackersRequest d) LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, 0, ImmutableArray.Create(new AttackAssignment(hawk, 1))))); else if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else { TestHelpers.AutoHandleNonPriority(eng); TestHelpers.AutoHandleCombat(eng); }
        Assert.True(Exiled(eng).Count() == 3 && Life(eng, 1) == 15 && eng.State.DelayedTriggers.Length == 2, "then one, itself alone"); int from = eng.Log.Count;
        To(eng, eng.State.TurnNumber, TurnStep.End, 0); Settle(eng); Assert.Equal("2,4", string.Join(",", DamageEvents(eng, 1, from).OrderBy(x => x)), "one for each ability"); Done(eng);
    }

    /// <summary>"Your next end step" (500.4, 513.2; ruling 2017-03-14, Aethermage's Touch): made in your end step, the next turn's; made on an opponent's turn, yours.</summary>
    [MtgTest]
    public static void Test_Dragonhawk_WhichEndStep()
    {
        foreach (bool theirs in new[] { false, true })
        {
            var eng = Game("p_big", "p_bear p_bear", hand: "p_hawk", players: 3); int t = eng.State.TurnNumber;
            if (theirs) Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 1 }); else To(eng, t, TurnStep.End, 0);
            eng.TestMoveObject(Find(eng, 0, "p_hawk"), Zone.Battlefield); Settle(eng); int card = Ex(eng, "p_bear"); Assert.True(Permission(eng, card), "given");
            Until(eng, e => e.State.TurnNumber == t + 3 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); Assert.True(MayCast(eng, "p_bear") && Life(eng, 1) == 20 && Life(eng, 2) == 20, "through your next turn");
            To(eng, t + 3, TurnStep.End, 0); Assert.False(Permission(eng, card), "over"); Settle(eng); Assert.Equal((16, 16), (Life(eng, 1), Life(eng, 2)), "then"); Done(eng);
        }
    }

    /// <summary>Dragonhawk gone: it still deals the damage, as it last existed (608.2h, 113.7a), with lifelink if printed (the known gap: a granted one is not seen).
    /// Its controller gone: no trigger, no permission.</summary>
    [MtgTest]
    public static void Test_Dragonhawk_SourceOrControllerGone()
    {
        var eng = Game("p_big", "p_bear p_bear", hand: "p_lifehawk"); CastHawk(eng, "p_lifehawk"); eng.TestMoveObject(On(eng, "p_lifehawk"), Zone.Graveyard); int from = eng.Log.Count; To(eng, eng.State.TurnNumber, TurnStep.End, 0); Settle(eng);
        Assert.Equal((24, 16, 1), (Life(eng, 0), Life(eng, 1), DamageEvents(eng, 1, from).Length), "4 dealt, 4 gained"); Done(eng);
        // gone before its enters trigger resolves, with nothing else to count: X is 0, nothing is exiled, no damage later
        eng = Game("p_bear", "p_gain", hand: "p_hawk"); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "p_hawk")); Until(eng, e => On(e, "p_hawk") > 0); eng.TestMoveObject(On(eng, "p_hawk"), Zone.Graveyard); Settle(eng); Assert.False(Exiled(eng).Any(), "X is 0 (608.2h)");
        To(eng, eng.State.TurnNumber, TurnStep.End, 0); Settle(eng); Assert.Equal(20, Life(eng, 1), "no damage (120.8)"); Done(eng);
        eng = Game("p_big", "p_bear p_bear", hand: "p_hawk", players: 3); CastHawk(eng); int t = eng.State.TurnNumber; eng.LeavePlayer(0); FuzzTests.ValidateState(eng); Assert.True(eng.State.PlayPermissions == null && eng.State.DelayedTriggers.IsEmpty, "gone");
        Until(eng, e => e.State.TurnNumber == t + 3); Assert.Equal((20, 20), (Life(eng, 1), Life(eng, 2)), "no damage"); Done(eng);
    }
}
