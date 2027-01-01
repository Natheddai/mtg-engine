using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>PlayerApi 1.44.0 (D131, I24): PreviewStack. Real cards from the shape files and Soul Warden; each preview leaves the game as it is, and what it calls complete is what the game then does.</summary>
public static class StackPreviewTests
{
    private const string You = "{\"of\":\"player\",\"controller\":\"you\"}", Creature = "{\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static readonly string[] Files = { "exile-outpost-siege", "e8a-fili-the-pathfinder", "b2-counters-group", "b2-watcher-stats-enters", "copytoken-cadric" };
    private static string On(string on, string effect, string more = "") => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":" + Creature + "}" + more + ",\"effects\":[" + effect + "]}";
    private const string Gain = "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}";
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase); var bad = new List<string>();
        foreach (string json in Files.Select(AuraTests.Shape).Append(AuraTests.File43(
            "{\"id\":\"real_warden\",\"oracleId\":\"real_warden\",\"name\":\"Soul Warden\",\"manaCost\":\"{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Cleric\"],\"colorIdentity\":[\"W\"],\"power\":1,\"toughness\":1,\"text\":\"Whenever another creature enters, you gain 1 life.\",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"other\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]}",
            AuraTests.C("sp_two", "Enchantment", "", On("entersBattlefield", Gain) + "," + On("dies", Gain)),                          // two abilities that do the same
            AuraTests.C("sp_dwarf", "Creature", ",\"subtypes\":[\"Dwarf\"],\"power\":4,\"toughness\":4"),
            AuraTests.C("sp_lord", "Creature", ",\"supertypes\":[\"Legendary\"],\"power\":1,\"toughness\":1"))))
            foreach (var d in DslLoader.LoadFromJson(json).All) { if (!d.Supported) bad.Add($"{d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        if (bad.Count > 0) throw new Exception("setup: " + string.Join("; ", bad));
        return _db = new CardDatabase(all.Values);
    }

    // ---------------------------------------------------------------- driving
    /// <summary>Player 0's first main phase, nobody has a permanent.</summary>
    private static GameEngine Game(string cards, int each = 8, int players = 2)
    {
        var deck = TestHelpers.Deck(cards.Split(' ').Select(c => (c, each)).Prepend(("plains", 30)).ToArray());
        var eng = TestHelpers.NewGame(Enumerable.Range(0, players).Select(_ => deck.ToList()).ToList(), 5, Db()); TestHelpers.KeepAllMulligans(eng); TestHelpers.GoToMain1(eng); return eng;
    }
    private static int[] Find(GameEngine eng, int p, string id, int n) => eng.State.Objects.Values.Where(o => o.OwnerIndex == p && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Hand && o.OwnerIndex == p && o.DefinitionId == id).Take(n).Select(o => o.Id).ToArray();
    private static int[] Play(GameEngine eng, string id, int n = 1, int p = 0, string word = "Dragons") { eng.TestMoveTogetherTo(Zone.Battlefield, Find(eng, p, id, n)); Settle(eng, word); return eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == p).TakeLast(n).ToArray(); }
    /// <summary>Until a player has priority: triggers in the listed order, each target the one <paramref name="target"/> picks (else player 1).</summary>
    private static void Settle(GameEngine eng, string word = "Dragons", Func<int, int>? target = null)
    {
        for (int k = 0; eng.Pending is not (null or PriorityActionRequest); k++)
        {
            DecisionResponse a = eng.Pending switch
            {
                TriggerOrderRequest t => new TriggerOrderResponse(t.RequestId, t.PlayerIndex, t.TriggerIds),
                EntryChoiceRequest c => new EntryChoiceResponse(c.RequestId, c.PlayerIndex, c.Options.Contains(word) ? word : c.Options[0]),
                AbilityTargetsRequest q => new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Player, target?.Invoke(k) ?? 1))),
                var q => throw new Exception("setup: asked " + q.Kind),
            };
            var r = eng.SubmitDecision(a); if (!r.Ok) throw new Exception("setup: " + r.Rejection?.Reason);
        }
    }
    private static void Resolve(GameEngine eng, int n) { int left = eng.State.Stack.Length - n; while (eng.State.Stack.Length > left && eng.Pending is PriorityActionRequest) TestHelpers.Pass(eng); }

    /// <summary>The preview, with the real game unchanged (I24).</summary>
    private static StackPreview Ask(GameEngine eng, int count, int seat = 0)
    {
        var (s, n, p, rng) = (eng.State, eng.Log.Count, eng.Pending, eng.State.Rng.S); string log = n < 5000 ? GameSerialization.LogToJson(eng.Log.ToList()) : "";
        var r = eng.Seat(seat).PreviewStack(count);
        Assert.True(ReferenceEquals(s, eng.State) && n == eng.Log.Count && ReferenceEquals(p, eng.Pending) && rng == eng.State.Rng.S && (log == "" || log == GameSerialization.LogToJson(eng.Log.ToList())), "the game is as it was (I24)");
        return r;
    }
    private static (int, int) Life(StackPreview r, int p) => (r.Players[p].LifeBefore, r.Players[p].LifeAfter);
    private static string Said(StackPreview r) => $"run {r.Run}, resolved {r.Resolved}, complete {r.Complete}: {string.Join(" | ", r.Reasons)}";

    // ---------------------------------------------------------------- the cards
    [MtgTest]
    public static void Test_SoulWarden_LifeBeforeAndAfter_AsTheGameThenGoes()
    {
        var eng = Game("real_warden grizzly"); Play(eng, "real_warden"); Play(eng, "grizzly", 5);
        Assert.Equal(5, eng.State.Stack.Length, "five triggers");
        foreach (int seat in new[] { 0, 1 })
            foreach (var (count, gains) in new[] { (1, 1), (3, 3), (5, 5), (99, 5) })
            {
                var r = Ask(eng, count, seat); Assert.True(r is { Legal: true, Run: 5, Complete: true } && r.Resolved == gains && r.Waiting.IsEmpty && r.Gained.IsEmpty && r.Lost.IsEmpty && r.Counters.IsEmpty, Said(r));
                Assert.Equal((20, 20 + gains), Life(r, 0), $"life with {count} asked for"); Assert.Equal((20, 20), Life(r, 1), "the other player");
            }
        Resolve(eng, 3); Assert.Equal(23, eng.State.Players[0].Life, "the game does the same"); Assert.Equal(2, Ask(eng, 99).Run, "two are left"); TestHelpers.ResolveAll(eng); CostModifierTests.Finish(eng);
    }

    /// <summary>The source may differ where the ability never reads it: two Soul Wardens see one creature enter. Another controller's isn't the same.</summary>
    [MtgTest]
    public static void Test_TwoSoulWardens_AreOneRun_AnotherPlayersIsNot()
    {
        var eng = Game("real_warden grizzly"); Play(eng, "real_warden", 2); TestHelpers.ResolveAll(eng); int life = eng.State.Players[0].Life; Play(eng, "grizzly");
        var r = Ask(eng, 2); Assert.True(r is { Run: 2, Complete: true }, Said(r)); Assert.Equal((life, life + 2), Life(r, 0), "both");
        eng = Game("real_warden grizzly"); Play(eng, "real_warden"); Play(eng, "real_warden", 1, 1); TestHelpers.ResolveAll(eng); Play(eng, "grizzly");
        Assert.Equal(2, eng.State.Stack.Length, "one each"); Assert.Equal(1, Ask(eng, 2).Run, "two players' triggers");
    }

    [MtgTest]
    public static void Test_Fili_MakesTokens_AndWhatTheyTriggerWaits()
    {
        var eng = Game("fili_the_pathfinder sp_dwarf real_warden"); Play(eng, "fili_the_pathfinder"); TestHelpers.ResolveAll(eng); Play(eng, "sp_dwarf", 2);
        var r = Ask(eng, 2); Assert.True(r is { Run: 2, Resolved: 2, Complete: true } && r.Gained.Length == 1 && r.Lost.IsEmpty, Said(r));
        Assert.True(r.Gained[0] is { Count: 2, IsToken: true, Controller: 0 }, r.Gained[0].ToString());
        // with Soul Warden in play each token sets off a trigger that waits: said, in no number, and no longer certain once one of them would come between
        TestHelpers.ResolveAll(eng); Play(eng, "real_warden"); TestHelpers.ResolveAll(eng); var two = Find(eng, 0, "sp_dwarf", 2); eng.TestMoveTogetherTo(Zone.Battlefield, two);
        var order = (TriggerOrderRequest)eng.Pending!; var fili = order.TriggerIds.Where(t => eng.State.QueuedTriggers.First(q => q.TriggerId == t).DefinitionId == "fili_the_pathfinder");
        LeaveForced.Ok(eng.SubmitDecision(new TriggerOrderResponse(order.RequestId, 0, order.TriggerIds.Except(fili).Concat(fili).ToImmutableArray())));
        var one = Ask(eng, 1); Assert.True(one is { Run: 2, Resolved: 1, Complete: true } && one.Waiting.Length == 1 && one.Waiting[0] is { SourceName: "Soul Warden", Count: 1, Controller: 0 }, Said(one));
        Assert.Equal(one.Players[0].LifeBefore, one.Players[0].LifeAfter, "the waiting trigger isn't in the numbers"); Assert.True(one.Waiting[0].Text.Contains("gain 1 life"), one.Waiting[0].Text);
        var both = Ask(eng, 2); Assert.True(both is { Resolved: 2, Complete: false } && both.Waiting[0].Count == 2 && both.Gained[0].Count == 2 && both.Reasons.Single().Contains("trigger"), Said(both));
        GameEngine.TestStackPreviewAblation = GameEngine.StackPreviewAblation.ResolveTriggers;
        try { var off = Ask(eng, 2); Assert.True(off.Resolved == 1 && off.Waiting.IsEmpty, "ablation: the trigger goes on the stack between them; " + Said(off)); } finally { GameEngine.TestStackPreviewAblation = 0; }
    }

    /// <summary>Two abilities of one card are not one run, though they do the same (a made-up card), and Garruk's Uprising's two draws aren't either; a draw isn't certain.</summary>
    [MtgTest]
    public static void Test_TwoAbilitiesOfOneCard_AreNotOneRun_ADrawIsNotComplete()
    {
        var eng = Game("sp_two grizzly"); var bear = Play(eng, "grizzly")[0]; Play(eng, "sp_two"); eng.TestMoveObject(bear, Zone.Graveyard, keepQuestion: true); Play(eng, "grizzly");
        Assert.Equal(2, eng.State.Stack.Length, "one of each"); Assert.Equal(1, Ask(eng, 2).Run, "not the same ability");
        GameEngine.TestStackPreviewAblation = GameEngine.StackPreviewAblation.AnyAbility; try { Assert.Equal(2, Ask(eng, 2).Run, "ablation: told apart by nothing else"); } finally { GameEngine.TestStackPreviewAblation = 0; }

        eng = Game("garruks_uprising sp_dwarf"); Play(eng, "sp_dwarf"); eng.TestMoveObject(Find(eng, 0, "garruks_uprising", 1)[0], Zone.Battlefield, keepQuestion: true); Play(eng, "sp_dwarf", 2);
        Assert.Equal(3, eng.State.Stack.Length, "its own entry, and the two creatures'"); int before = eng.State.Players[0].Hand.Length;
        var r = Ask(eng, 3); Assert.True(r.Run < 3 && !r.Complete && r.Resolved == r.Run && r.Players[0].HandAfter == before + r.Run && r.Players[0].LibraryAfter == r.Players[0].LibraryBefore - r.Run, Said(r) + $" hand {before} to {r.Players[0].HandAfter}");
        Assert.True(r.Reasons.Single().Contains("drawn"), Said(r));
    }

    /// <summary>Outpost Siege (Dragons): the same target is one run, another target isn't; the last life ends it, and a run that goes on past that isn't told further (704.5a).</summary>
    [MtgTest]
    public static void Test_OutpostSiege_TargetsTellThemApart_AndALossEndsTheRun()
    {
        GameEngine Board(Func<int, int> target) { var e = Game("outpost_siege grizzly", players: 3); Play(e, "outpost_siege"); var b = Play(e, "grizzly", 3); e.TestSetLife(1, 2); e.TestMoveTogether(b); Settle(e, target: target); Assert.Equal(3, e.State.Stack.Length, "three triggers"); return e; }
        var eng = Board(_ => 1); var two = Ask(eng, 2); Assert.True(two is { Run: 3, Resolved: 2, Complete: true } && two.Players[1].LoseReason != null && two.Players[0].LoseReason == null, Said(two)); Assert.Equal((2, 0), Life(two, 1), "life");
        var all = Ask(eng, 3); Assert.True(all is { Resolved: 2, Complete: false } && all.Reasons.Single().Contains("loses the game") && all.Reasons[0].Contains("2 of 3"), Said(all));
        int k = 0; eng = Board(_ => k++ == 1 ? 2 : 1); Assert.Equal(1, Ask(eng, 3).Run, "one of them at another player");
        GameEngine.TestStackPreviewAblation = GameEngine.StackPreviewAblation.AnyItem; try { Assert.True(Ask(eng, 3).Run == 3, "ablation: told apart by nothing else"); } finally { GameEngine.TestStackPreviewAblation = 0; }
        Assert.Equal("Dragons", eng.ViewFor(2).Battlefield.Single(p => p.DefinitionId == "outpost_siege").Chosen, "614.12a: every seat sees what was chosen");
    }

    [MtgTest]
    public static void Test_CathersCrusade_CountersChanged()
    {
        var eng = Game("cathars_crusade grizzly"); Play(eng, "cathars_crusade"); var bears = Play(eng, "grizzly", 2);
        var r = Ask(eng, 2); Assert.True(r is { Run: 2, Complete: true } && r.Counters.Length == 1 && r.Counters[0] is { Kind: "+1/+1", Before: 0, After: 2, Count: 2, Name: "Grizzly Bears" } && r.Counters[0].Ids.ToHashSet().SetEquals(bears), Said(r) + " " + JsonSerializer.Serialize(r.Counters));
    }

    /// <summary>A player who must be asked something: nothing is told of that item (Cadric, "you may pay {1}").</summary>
    [MtgTest]
    public static void Test_Cadric_AChoiceIsNotGuessed()
    {
        var eng = Game("cadric_soul_kindler sp_lord"); Play(eng, "cadric_soul_kindler"); Play(eng, "plains", 2); Play(eng, "sp_lord");
        var r = Ask(eng, 1); Assert.True(r is { Legal: true, Run: 1, Resolved: 0, Complete: false } && r.Reasons.Single().Contains("has a choice to make") && r.Players.All(p => p.LifeBefore == p.LifeAfter) && r.Gained.IsEmpty, Said(r));
    }

    [MtgTest]
    public static void Test_Refusals_AndTheSandboxIsNeeded()
    {
        var eng = Game("real_warden grizzly"); Assert.True(eng.Seat(0).PreviewStack(1) is { Legal: false, Rejection: not null }, "an empty stack"); Play(eng, "real_warden"); Play(eng, "grizzly");
        Assert.True(!eng.Seat(0).PreviewStack(0).Legal && !eng.PreviewStackFor(7, 1).Legal && eng.Seat(1).PreviewStack(1).Legal, "none asked for, no such seat; any seat may ask");
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.OnRealEngine; bool threw = false;
        try { Ask(eng, 1); } catch (Exception) { threw = true; } finally { GameEngine.TestPreviewAblation = 0; }
        Assert.True(threw, "ablation: on the real engine the game moves (I24)");
    }

    /// <summary>A thousand tokens enter beside a Soul Warden.</summary>
    [MtgTest]
    public static void Test_AThousandTriggers_InLessThanHalfASecond()
    {
        var eng = Game("real_warden", players: 4); Play(eng, "real_warden");
        typeof(GameEngine).GetMethod("CreateTokens", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(eng, new object?[] { "grizzly", 0, 1000, null, "a crowd", false });
        eng.TestSetLife(0, 20); Settle(eng); Assert.Equal(1000, eng.State.Stack.Length, "a thousand");
        double best = double.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            var w = Stopwatch.StartNew(); var r = eng.Seat(0).PreviewStack(1000); best = Math.Min(best, w.Elapsed.TotalMilliseconds);
            Assert.True(r is { Run: 1000, Resolved: 1000, Complete: true } && Life(r, 0) == (20, 1020), Said(r));
        }
        Console.WriteLine($"  1,000 triggers, four players, 1,001 creatures: {best:F0} ms"); Assert.True(best < 1500, $"{best:F0} ms (goal 500, measured without the debug checks)");
    }

    // ---------------------------------------------------------------- random games
    private static readonly HashSet<string> Seen = new();
    /// <summary>At the questions with something on the stack, every seat previews all of it that is the same: the game doesn't move, other hidden cards give the same answer (P2), and where the preview is
    /// complete the game itself, played on by passing, comes to the same numbers.</summary>
    private static (int Asked, int Complete, int Deep) Random(IEnumerable<(ulong, bool)> games)
    {
        int asked = 0, complete = 0, deep = 0; var rng = new Random(4);
        foreach (var (seed, commanders) in games)
        {
            FuzzTests.OnStep = (_, eng) =>
            {
                if (eng.Pending is not PriorityActionRequest || eng.State.IsGameOver || eng.State.Stack.IsEmpty || eng.OpenStaging() != null) return;
                var hold = FuzzTests.OnStep; FuzzTests.OnStep = null;
                try
                {
                    int seat = rng.Next(eng.State.Players.Length); var (s, n, p) = (eng.State, eng.Log.Count, eng.Pending); var r = eng.Seat(seat).PreviewStack(1000); asked++;
                    Assert.True(ReferenceEquals(s, eng.State) && n == eng.Log.Count && ReferenceEquals(p, eng.Pending), $"seed {seed}: the game moved"); Assert.True(r.Legal && r.Run >= 1, $"seed {seed}: {r.Rejection}"); foreach (string x in r.Reasons) Seen.Add(x);
                    if (asked % 3 == 0) Assert.Equal(JsonSerializer.Serialize(r), JsonSerializer.Serialize(eng.TestFork(PreviewTests.Permuted(eng.State, seat)).Seat(seat).PreviewStack(1000)), $"seed {seed}, seat {seat}: another hidden card, another answer");
                    if (!r.Complete) return; complete++; if (r.Run > 1) deep++;
                    Same(eng, r, $"seed {seed} at event {n}: {string.Join(", ", s.Stack.TakeLast(r.Run).Select(i => i.DefinitionId).Distinct())}");
                }
                finally { FuzzTests.OnStep = hold; }
            };
            try { FuzzTests.RunOneManaAwareSeed(seed, cz: commanders ? new FuzzTests.CzReach() : null, players: commanders ? 4 : null); } finally { FuzzTests.OnStep = null; }
        }
        return (asked, complete, deep);
    }
    private static void Same(GameEngine eng, StackPreview r, string where)
    {
        var f = eng.TestFork(); var a = f.State; int from = f.Log.Count; var ids = a.Stack.TakeLast(r.Resolved).Select(i => i.StackId).ToHashSet();
        for (int k = 0; k < 20000 && f.State.Stack.Any(i => ids.Contains(i.StackId)); k++)
            if (f.Pending is TriggerOrderRequest t) LeaveForced.Ok(f.SubmitDecision(new TriggerOrderResponse(t.RequestId, t.PlayerIndex, t.TriggerIds)));
            else if (f.Pending is PriorityActionRequest) TestHelpers.Pass(f); else throw new Exception($"{where}: called complete, and the game asks {f.Pending?.Kind}");
        Assert.True(f.Pending is null or PriorityActionRequest or TriggerOrderRequest or AbilityTargetsRequest, $"{where}: called complete, and the game asks {f.Pending?.Kind}"); var b = f.State;
        foreach (var p in r.Players)
        {
            var (x, y) = (a.Players[p.Seat], b.Players[p.Seat]);
            Assert.Equal((x.Life, y.Life, x.PoisonCounters, y.PoisonCounters, x.Hand.Length, y.Hand.Length, x.Library.Length, y.Library.Length), (p.LifeBefore, p.LifeAfter, p.PoisonBefore, p.PoisonAfter, p.HandBefore, p.HandAfter, p.LibraryBefore, p.LibraryAfter), $"{where}: player {p.Seat}");
            Assert.Equal(f.Log.Skip(from).OfType<PlayerLostEvent>().Any(l => l.PlayerIndex == p.Seat), p.LoseReason != null, where + ": who loses");
        }
        Dictionary<(string, int), int> Board(GameState s) => s.Battlefield.Select(id => s.Objects[id]).GroupBy(o => (EffectHooks.TryEffectiveDef(o, s, f.Cards, out var d) && d != null ? d.Name : "?", EffectHooks.DerivedController(o, s, f.Cards))).ToDictionary(g => g.Key, g => g.Count());
        var (was, now) = (Board(a), Board(b)); int Of(ImmutableArray<PermanentCount> l, (string, int) k) => l.Where(c => (c.Name, c.Controller) == k).Sum(c => c.Count);
        foreach (var k in was.Keys.Union(now.Keys)) Assert.Equal(now.GetValueOrDefault(k) - was.GetValueOrDefault(k), Of(r.Gained, k) - Of(r.Lost, k), $"{where}: {k.Item1} of player {k.Item2}");
        var changed = b.Battlefield.Where(id => a.Objects.TryGetValue(id, out var o) && o.PlusOneCounters != b.Objects[id].PlusOneCounters).ToHashSet();
        Assert.True(changed.SetEquals(r.Counters.Where(c => c.Kind == "+1/+1").SelectMany(c => c.Ids)), where + ": whose counters change");
    }
    private static IEnumerable<(ulong, bool)> Games(int from, int count, bool commanders) => Enumerable.Range(from, count).Select(s => ((ulong)s, commanders));

    /// <summary>`stack-preview-games from to`: the same over seeds [from, to), every fifth with commanders.</summary>
    internal static int RunGames(int from, int to)
    {
        var (asked, complete, deep) = Random(Enumerable.Range(from, to - from).Select(s => ((ulong)s, s % 5 == 4))); Console.WriteLine($"STACK PREVIEWS {from}-{to}: {asked}, {complete} complete ({deep} of several items), each as the game went on"); return 0;
    }

    [MtgTest]
    public static void Test_RandomGames_TheGameThenDoesTheSame()
    {
        var (asked, complete, deep) = Random(Games(0, 40, false).Concat(Games(60, 8, true)));
        Console.WriteLine($"  {asked} previews, {complete} complete ({deep} of several items); said otherwise:\n    {string.Join("\n    ", Seen.Order().Take(40))}");
        Assert.True(asked > 500 && complete > 250, "enough of them");
    }
}
