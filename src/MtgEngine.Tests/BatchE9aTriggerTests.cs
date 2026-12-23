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
        for (int i = 0; i < 20 && !e.State.Stack.IsEmpty; i++) B2TriggerTests.ResolveOne(e);
        Assert.True(e.State.Stack.IsEmpty, "stack empty"); FuzzTests.ValidateState(e);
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
}
