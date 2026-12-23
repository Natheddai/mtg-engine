// E9a (0.3.57, schema v0.40, D91): "whenever one or more creature cards leave your graveyard" (Cyan) and "this ability triggers only
// once each turn" (Kíli).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

public static class BatchE9aTriggerTests
{
    private const string Source = "{\"of\":\"card\",\"zone\":\"graveyard\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    private static string Leaves(string source = Source, string rest = ",\"oneOrMore\":true", string target = "{\"self\":true}")
        => ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"leavesGraveyard\",\"source\":" + source + rest + "},\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":" + target + "}]}]";
    private static string Card(string id, string types, string extra) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + extra + "}";
    private const string Body = ",\"power\":2,\"toughness\":2";
    private static string File40(params string[] cards) => "{\"schemaVersion\":\"0.40\",\"cards\":[" + string.Join(",", cards) + "]}";
    private static CardDatabase Db(CardDatabase from, params string[] files)
    {
        var all = from.All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
            foreach (var d in DslLoader.LoadFromJson(f).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static readonly string CyanFile = File40(Card("e9_cyan", "\"Creature\"", Body + Leaves()), Card("e9_bear", "\"Creature\"", Body), Card("e9_rock", "\"Artifact\"", ""));
    private static GameEngine Setup(CardDatabase db, ulong seed, string[] mine, params string[] spells)
        => CostModifierTests.SetupWith(db, "plateau", 2, seed, new[] { (0, mine) }, Array.Empty<(int, string)>(), spells);
    private static int[] All(GameEngine e, string id, Zone z) => e.State.Objects.Values.Where(o => o.DefinitionId == id && o.Zone == z && o.OwnerIndex == 0).Select(o => o.Id).OrderBy(x => x).ToArray();
    private static int Queued(GameEngine e, string name) => e.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName.Contains(name, StringComparison.Ordinal));
    private static int Left(GameEngine e) => Queued(e, "leaves graveyard");
    private static void Settle(GameEngine e)
    {
        for (int i = 0; ; i++) // Bifur's own enter trigger asks for a target
            try { TestHelpers.ResolveAll(e); break; }
            catch (Exception) when (i < 9 && e.Pending is AbilityTargetsRequest)
            {
                var t = (AbilityTargetsRequest)e.Pending!;
                Assert.True(e.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, System.Collections.Immutable.ImmutableArray.Create(new Target(TargetType.Permanent, All(e, "kili_the_resourceful", Zone.Battlefield)[0])))).Ok, "target");
            }
        // ResolveAll also answers the order of simultaneous triggers (603.3b)
        Assert.True(e.State.Stack.IsEmpty && e.State.QueuedTriggers.Count() == 0, "stack empty"); FuzzTests.ValidateState(e);
    }

    /// <summary>603.2c, 603.10a: each event is one trigger however many cards leave; to any zone; creature cards of yours only.</summary>
    [MtgTest] public static void Test_E9a_LeavesGraveyard_OncePerEvent()
    {
        var e = Setup(Db(BatchE7aTests.Db(), CyanFile), 9911, new[] { "e9_cyan", "e9_bear", "e9_bear", "e9_bear", "e9_rock" });
        int cyan = All(e, "e9_cyan", Zone.Battlefield)[0];
        int P() => e.State.Objects[cyan].PlusOneCounters + 2;
        e.TestMoveTogether(All(e, "e9_bear", Zone.Battlefield).Take(3).Append(All(e, "e9_rock", Zone.Battlefield)[0]).ToArray());
        Assert.Equal(0, Left(e), "going there is not leaving");
        e.TestMoveObject(All(e, "e9_rock", Zone.Graveyard)[0], Zone.Hand); Assert.Equal(0, Left(e), "an artifact card is no creature card");
        var g = All(e, "e9_bear", Zone.Graveyard); Assert.Equal(3, g.Length, "three creature cards");
        e.TestMoveTogetherTo(Zone.Exile, g[0], g[1]); Assert.Equal(1, Left(e), "two at once: one trigger");
        Settle(e); Assert.Equal(3, P(), "one +1/+1 counter");
        e.TestMoveObject(g[2], Zone.Battlefield); Assert.Equal(2, Left(e), "reanimated: one trigger");
        Settle(e); Assert.Equal(4, P(), "a second counter");
        CostModifierTests.Finish(e);
    }

    /// <summary>603.10a: Cyan leaving in the same event still triggers (the counter then does nothing); Cyan itself coming back does not.</summary>
    [MtgTest] public static void Test_E9a_LeavesGraveyard_LooksBack()
    {
        var e = Setup(Db(BatchE7aTests.Db(), CyanFile), 9912, new[] { "e9_cyan", "e9_bear" });
        e.TestMoveObject(All(e, "e9_bear", Zone.Battlefield)[0], Zone.Graveyard);
        e.TestMoveTogetherTo(Zone.Hand, All(e, "e9_cyan", Zone.Battlefield)[0], All(e, "e9_bear", Zone.Graveyard)[0]);
        Assert.Equal(1, Left(e), "it was there just before the event"); Settle(e);
        e.TestMoveObject(All(e, "e9_cyan", Zone.Hand)[0], Zone.Graveyard);
        e.TestMoveObject(All(e, "e9_cyan", Zone.Graveyard)[0], Zone.Battlefield);
        Assert.Equal(1, Left(e), "it was not on the battlefield before it left the graveyard"); Settle(e);
        CostModifierTests.Finish(e);
    }
    [MtgTest] public static void Test_E9a_LeavesGraveyard_Ablation_WatchersAfterTheEvent()
    {
        GameEngine.TestGraveyardWatchersLive = true;
        bool failed = false; try { Test_E9a_LeavesGraveyard_LooksBack(); } catch { failed = true; } finally { GameEngine.TestGraveyardWatchersLive = false; }
        Assert.True(failed, "the test must fail without the look-back");
    }

    /// <summary>704.3, 704.6d, 603.2c: the one effect that takes several cards out of a graveyard at once: two commanders go to the command
    /// zone in one state-based check. One trigger.</summary>
    [MtgTest] public static void Test_E9a_LeavesGraveyard_TwoCommandersInOneCheck()
    {
        var decks = new List<List<string>> { TestHelpers.Deck(("forest", 40), ("e9_cyan", 20)), TestHelpers.Deck(("forest", 60)) };
        var e = CommandZoneTests.Game(9913, new() { new() { "cz_seer", "cz_twin" }, new() }, decks, 5, Db(CommandZoneTests.Db(), CyanFile));
        e.TestMoveObject(e.State.Objects.Values.First(o => o.DefinitionId == "e9_cyan" && o.OwnerIndex == 0).Id, Zone.Battlefield);
        e.TestMoveTogetherTo(Zone.Graveyard, e.State.Objects.Values.Where(o => o.CommanderKey != null).Select(o => o.Id).ToArray());
        int asked = 0;
        for (; e.Pending is CommanderZoneChoiceRequest q; asked++) Assert.True(e.SubmitDecision(new CommanderZoneChoiceResponse(q.RequestId, q.PlayerIndex, true)).Ok, "to the command zone");
        Assert.Equal(2, asked, "both offered");
        Assert.True(e.State.Objects.Values.Where(o => o.CommanderKey != null).All(o => o.Zone == Zone.Command), "both moved");
        Assert.Equal(1, Left(e), "one event, one trigger"); Settle(e);
    }

    [MtgTest] public static void Test_E9a_LeavesGraveyard_RefusedByName()
    {
        void No(string abilities, string words)
        {
            string why = "";
            try { why = DslLoader.LoadFromJson(File40(Card("e9_no", "\"Creature\"", Body + abilities))).All.First().UnsupportedReason ?? ""; } catch (Exception x) { why = x.Message; }
            Assert.True(why.Contains(words, StringComparison.Ordinal), $"'{words}' expected, got '{why}'");
        }
        No(Leaves(rest: ""), "leavesGraveyard trigger other than");
        No(Leaves(Source.Replace("you", "opponent")), "leavesGraveyard trigger other than");
        No(Leaves(Source.Replace("graveyard", "hand")), "leavesGraveyard trigger other than");
        No(Leaves(target: "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}"), "leavesGraveyardHasNoTriggerObject");
        var db = DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-cyan.json")));
        string text = string.Join(" ", Describe.Parts(db.All.First(), db).Select(x => x.Text));
        Assert.True(text.Contains("Whenever one or more creature cards leave your graveyard, put a +1/+1 counter on", StringComparison.Ordinal), text);
    }

    // ------------------------------------------------------------------ row 8, Kíli: "this ability triggers only once each turn" (INT-56)
    private static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/" + f + ".json"));
    private static GameEngine KiliSetup(ulong seed, params string[] more)
    {
        var db = Db(BatchE7aTests.Db(), Shape("e9a-kili"), Shape("e8a-bifur"), File40(Card("e9_dwarf", "\"Creature\"", ",\"subtypes\":[\"Dwarf\"]" + Body),
            Card("e9_blade", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"]"), Card("e9_rock", "\"Artifact\"", ""), Card("e9_watch", "\"Creature\"",
            ",\"subtypes\":[\"Dwarf\"]" + Body + ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"other\":true,\"controller\":\"you\",\"anySubtypes\":[\"Dwarf\",\"Equipment\"]}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]")));
        var e = Setup(db, seed, new[] { "kili_the_resourceful", "e9_dwarf", "e9_dwarf", "e9_blade", "e9_rock", "e9_watch" }.Concat(more).ToArray());
        foreach (var id in new[] { "e9_dwarf", "e9_blade", "e9_rock" }.Concat(more).SelectMany(x => All(e, x, Zone.Battlefield)).ToArray()) e.TestMoveObject(id, Zone.Hand);
        Settle(e); e.TestGiveStory(0);
        int turn = e.State.TurnNumber; LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 1, true) && x.State.TurnNumber > turn); // the setup may have used this turn's trigger
        return e;
    }
    private static int Kili(GameEngine e) => Queued(e, "Kíli the Resourceful");
    private static void Enter(GameEngine e, string id) { e.TestMoveObject(All(e, id, Zone.Hand)[0], Zone.Battlefield); Settle(e); }

    [MtgTest] public static void Test_E9a_OnceEachTurn_AndAgainNextTurn()
    {
        var e = KiliSetup(9921); int t0 = Kili(e), draws = Drawn(e);
        Enter(e, "e9_rock"); Assert.Equal(t0, Kili(e), "neither a Dwarf nor an Equipment");
        e.TestMoveTogetherTo(Zone.Battlefield, All(e, "e9_dwarf", Zone.Hand).Take(2).ToArray()); Settle(e);
        Assert.Equal(t0 + 1, Kili(e), "two Dwarves at once: one trigger"); Assert.Equal(draws + 1, Drawn(e), "one card");
        Enter(e, "e9_blade"); Assert.Equal(t0 + 1, Kili(e), "not again this turn"); Assert.Equal(draws + 1, Drawn(e), "no more cards");
        int turn = e.State.TurnNumber; LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true) && x.State.TurnNumber > turn);
        e.TestMoveObject(All(e, "e9_blade", Zone.Battlefield)[0], Zone.Hand); Enter(e, "e9_blade");
        Assert.Equal(t0 + 2, Kili(e), "again in the next turn (the first was an opponent's)");
        // 400.7: a Kíli that left and came back is a new object with its own limit.
        e.TestMoveObject(All(e, "kili_the_resourceful", Zone.Battlefield)[0], Zone.Hand); Enter(e, "kili_the_resourceful");
        e.TestMoveObject(All(e, "e9_blade", Zone.Battlefield)[0], Zone.Hand); Enter(e, "e9_blade");
        Assert.Equal(t0 + 3, Kili(e), "a new object starts fresh"); CostModifierTests.Finish(e);
    }
    private static int Drawn(GameEngine e) => -e.State.Players[0].Library.Count(); // one card fewer = one drawn

    /// <summary>603.2d, INT-56: Bifur makes another ability trigger twice, and Kíli's still once: before and after its first draw.</summary>
    [MtgTest] public static void Test_E9a_OnceEachTurn_WithBifur()
    {
        foreach (bool bifurFirst in new[] { true, false })
        {
            var e = KiliSetup(9922, "bifur_melodic_rider"); int t0 = Kili(e), draws = Drawn(e), other = Queued(e, "e9_watch");
            if (bifurFirst)
            {
                Enter(e, "bifur_melodic_rider"); // a Dwarf entering, seen by Kíli
                Assert.Equal(t0 + 1, Kili(e), "Bifur himself is another Dwarf: one trigger");
                int turn = e.State.TurnNumber; LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true) && x.State.TurnNumber > turn);
                t0 = Kili(e); draws = Drawn(e); other = Queued(e, "e9_watch");
                Enter(e, "e9_dwarf");
                Assert.Equal(other + 2, Queued(e, "e9_watch"), "Bifur is at work: an ability without a limit triggers twice");
                Assert.Equal(t0 + 1, Kili(e), "one trigger with Bifur"); Assert.Equal(draws + 1, Drawn(e), "one card");
            }
            else
            {
                Enter(e, "e9_dwarf"); Assert.Equal(t0 + 1, Kili(e), "the first draw");
                Enter(e, "bifur_melodic_rider"); Enter(e, "e9_blade");
                Assert.Equal(t0 + 1, Kili(e), "Bifur after the first draw brings no second"); Assert.Equal(draws + 1, Drawn(e), "one card");
            }
            CostModifierTests.Finish(e);
        }
    }

    [MtgTest] public static void Test_E9a_OnceEachTurn_Ablations()
    {
        static bool Fails(Action a) { try { a(); return false; } catch { return true; } }
        GameEngine.TestTriggerLimitIgnored = true;
        try { Assert.True(Fails(Test_E9a_OnceEachTurn_AndAgainNextTurn), "the test must fail without the limit"); } finally { GameEngine.TestTriggerLimitIgnored = false; }
        GameEngine.TestTriggerLimitBeforeExtra = true;
        try { Assert.True(Fails(Test_E9a_OnceEachTurn_WithBifur), "the test must fail when the limit comes before the additional triggers"); } finally { GameEngine.TestTriggerLimitBeforeExtra = false; }
    }

    [MtgTest] public static void Test_E9a_OnceEachTurn_RefusedByName()
    {
        string T(string trigger, string limit) => ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}],\"limit\":\"" + limit + "\"}]";
        const string Enters = "{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"other\":true,\"controller\":\"you\"}}";
        string Why(string a) { try { return DslLoader.LoadFromJson(File40(Card("e9_no", "\"Creature\"", Body + a))).All.First().UnsupportedReason ?? ""; } catch (Exception x) { return x.Message; } }
        Assert.Equal("", Why(T(Enters, "oncePerTurn")), "loads");
        Assert.True(Why(T(Enters, "oncePerGame")).Contains("limit", StringComparison.Ordinal), "another limit: " + Why(T(Enters, "oncePerGame")));
        string w = Why(T("{\"on\":\"attacks\",\"source\":{\"self\":true}}", "oncePerTurn"));
        Assert.True(w.Contains(E9aLists.TriggerLimitRefused, StringComparison.Ordinal), "another event: " + w);
        // Legal Magic the engine does not run yet: cause Unimplemented, from the loader and from the manifest alone, granted ones too.
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        string own = T("{\"on\":\"attacks\",\"source\":{\"self\":true}}", "oncePerTurn"), printed = T(Enters, "oncePerTurn");
        string inner = printed.Substring(printed.IndexOf('[') + 1).TrimEnd(']');
        string granted = ",\"abilities\":[{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"},\"ability\":" + inner + ",\"duration\":\"whileSourceRemains\"}]";
        foreach (var (a, ok, cause) in new[] { (printed, true, (string?)null), (own, false, "Unimplemented"), (granted, false, "Unimplemented"), (granted.Replace(",\"limit\":\"oncePerTurn\"", ""), true, null) })
        {
            string file = File40(Card("e9_no", "\"Creature\"", Body + a));
            var (s, c, why) = RandomOracleCrossCheck.LoaderVerdict(file); var doc = System.Text.Json.Nodes.JsonNode.Parse(file)!; var o = oracle.Check(doc["cards"]![0]!.ToJsonString(), "0.40"); var (os, oc) = (o.Supported, o.Cause);
            Assert.True(s == ok && c == cause, $"loader {s}/{c} ({why}): {a}"); Assert.True(os == ok && oc == cause, $"manifest {os}/{oc}: {a}");
        }
        var db = DslLoader.LoadFromJson(Shape("e9a-kili"));
        string text = string.Join(" ", Describe.Parts(db.All.First(), db).Select(x => x.Text));
        Assert.True(text.Contains("draw a card. This ability triggers only once each turn.", StringComparison.Ordinal), text);
    }
}
