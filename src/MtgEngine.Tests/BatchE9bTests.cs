using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>E9b (ruling ENGINE-2026-12-23-e9b, walkthrough and its review): triggers, targets and mass effects. The deck cards are the shape files
/// data/shapes/e9b-*.json; every scenario ends with ValidateState and replay equality.</summary>
public static class BatchE9bTests
{
    internal const string V = DslVocabulary.Batch9bSince;
    private static readonly string[] ShapeFiles = { "ori" };
    internal static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9b-" + f + ".json"));
    private static string Perm(string id, string types, string abilities, string more = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + string.Join(",", types.Split(' ').Select(t => "\"" + t + "\"")) + "]" + more + ",\"abilities\":[" + abilities + "]}";
    private const string PT22 = ",\"power\":2,\"toughness\":2";
    private static string Rest(string dest, string duration) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"each\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"" + duration + "\"}";
    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        Add(Shape("ori")); Add(Shape("ori").Replace("ori_plate_stacker", "e9_ori").Replace("{5}{W}{W}", "{0}"));
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",",
            Perm("e9_rock", "Artifact", ""), Perm("e9_aura", "Enchantment", ""), Perm("e9_both", "Artifact Enchantment", ""), Perm("e9_golem", "Artifact Creature", "", PT22),
            Perm("e9_hard", "Artifact", "", ",\"keywords\":[\"indestructible\"]"), Perm("e9_bear", "Creature", "", PT22),
            Perm("e9_mint", "Creature", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"createToken\",\"name\":\"Cog\",\"types\":[\"Artifact\"],\"count\":2,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}", PT22),
            Perm("e9_watch", "Artifact Creature", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"token\":false,\"other\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}", PT22),
            Perm("e9_rest", "Enchantment", Rest("exile", "whileSourceRemains")), Perm("e9_rest2", "Enchantment", Rest("exile", "whileSourceRemains"))) + "]}");
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, int players, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", players, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int One(GameEngine eng, string id, int p = 0) => B1ProtectionTests.One(eng, id, p);
    private static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    private static void Cast(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h < 0) { eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Hand); h = TestHelpers.HandCardOf(eng, 0, id); }
        TestHelpers.Cast(eng, 0, h);
    }
    /// <summary>Everyone passes until the stack is empty or a question other than priority is asked that `stop` wants.</summary>
    private static void Settle(GameEngine eng, Func<DecisionRequest, bool>? stop = null)
    {
        for (int i = 0; i < 300; i++)
        {
            if (eng.Pending is null || stop?.Invoke(eng.Pending) == true) return;
            if (eng.Pending is not PriorityActionRequest pr) { var was = eng.Pending; TestHelpers.AutoHandleNonPriority(eng); if (ReferenceEquals(was, eng.Pending)) throw new Exception("Settle stuck on " + was.GetType().Name); continue; }
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        throw new Exception("Settle: no end");
    }
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static int Count(GameEngine eng, string id, int p) => eng.State.Battlefield.Count(x => O(eng, x).DefinitionId == id && O(eng, x).ControllerIndex == p);

    // ------------------------------------------------------------------------------------------------ Ori, Plate Stacker (row 2)
    /// <summary>701.8a-b, 702.12b, 608.2h (Ori): the opponents' artifacts and enchantments are destroyed together, not your own; an indestructible one
    /// survives and gives nothing; an artifact enchantment counts once; one life-gain event; nothing destroyed, no life and no event.</summary>
    [MtgTest]
    public static void Test_E9b_Ori_LifeForEachDestroyed()
    {
        void Run(string[] theirs, int life, E9bAblation a = E9bAblation.None)
        {
            var eng = Setup(49001, 3, new[] { "e9_rock", "e9_aura" }, theirs, "e9_ori");
            eng.TestE9bAblation = a;
            int before = eng.State.Players[0].Life, log = eng.Log.Count;
            Cast(eng, "e9_ori"); Settle(eng);
            Assert.Equal(before + life, eng.State.Players[0].Life, "1 life for each permanent destroyed");
            Assert.Equal(life > 0 ? 1 : 0, eng.Log.Skip(log).OfType<LifeChangedEvent>().Count(), "one life gain, none for 0");
            Assert.True(Count(eng, "e9_rock", 0) == 1 && Count(eng, "e9_aura", 0) == 1, "your own stay");
            Assert.True(Count(eng, "e9_rock", 1) + Count(eng, "e9_aura", 1) + Count(eng, "e9_both", 1) + Count(eng, "e9_golem", 1) == 0, "theirs are gone");
            Assert.Equal(theirs.Count(x => x == "e9_hard"), Count(eng, "e9_hard", 1), "indestructible survives");
            Assert.Equal(theirs.Count(x => x == "e9_bear"), Count(eng, "e9_bear", 1), "a creature that is neither stays");
            Finish(eng);
        }
        var all = new[] { "e9_rock", "e9_aura", "e9_both", "e9_golem", "e9_hard", "e9_bear" };
        Run(all, 4); Run(new[] { "e9_hard", "e9_bear" }, 0); Run(Array.Empty<string>(), 0);
        B1ProtectionTests.Fails(() => Run(all, 4, E9bAblation.IndestructibleToo), "ablation: indestructible ignored");
    }

    /// <summary>614, 608.2h (Wizards ruling 2024-11-08): a permanent exiled instead was still destroyed and counts; a replacing enchantment that is
    /// itself a victim leaves last, so it covers the others. Two such effects on one move (616.1): the same in either order. The count is Ori's own
    /// victims only (review, change 3).</summary>
    [MtgTest]
    public static void Test_E9b_Ori_ReplacedMovesCount()
    {
        foreach (var mine in new[] { true, false })
        {
            var eng = Setup(49002, 2, mine ? new[] { "e9_rest" } : Array.Empty<string>(), mine ? new[] { "e9_golem", "e9_rock" } : new[] { "e9_rest", "e9_golem", "e9_rock" }, "e9_ori");
            int before = eng.State.Players[0].Life;
            Cast(eng, "e9_ori"); Settle(eng);
            Assert.Equal(before + (mine ? 2 : 3), eng.State.Players[0].Life, "the exiled one counts");
            Assert.True(eng.State.Exile.Any(x => O(eng, x).DefinitionId == "e9_golem"), "exiled instead, also when the enchantment is destroyed too");
            Finish(eng);
        }
        foreach (int pick in new[] { 0, 1 })
        {
            var eng = Setup(49003, 2, new[] { "e9_rest", "e9_rest2" }, new[] { "e9_golem", "e9_rock" }, "e9_ori");
            int before = eng.State.Players[0].Life;
            Cast(eng, "e9_ori"); Settle(eng, q => q is ReplacementOrderRequest);
            var r = eng.Pending as ReplacementOrderRequest ?? throw new Exception("616.1: the order is asked");
            Assert.Equal(before, eng.State.Players[0].Life, "no life before the moves are done (I18)");
            Ok(eng.SubmitDecision(new ReplacementOrderResponse(r.RequestId, r.PlayerIndex, pick == 0 ? r.CandidateReplacementIds : r.CandidateReplacementIds.Reverse().ToImmutableArray()))); Settle(eng);
            Assert.Equal(before + 2, eng.State.Players[0].Life, "counted once each, whichever applied");
            Finish(eng);
        }
    }

    /// <summary>111.8, 603.10a: tokens count; the victims leave together, so two that each watch other creatures die see each other.</summary>
    [MtgTest]
    public static void Test_E9b_Ori_TokensAndOneEvent()
    {
        void Run(E9bAblation a)
        {
            var eng = Setup(49004, 2, Array.Empty<string>(), new[] { "e9_mint", "e9_watch", "e9_watch" }, "e9_ori");
            Settle(eng);
            eng.TestE9bAblation = a;
            Assert.Equal(2, eng.State.Battlefield.Count(x => O(eng, x).IsToken), "setup: two artifact tokens");
            int before = eng.State.Players[0].Life, his = eng.State.Players[1].Life;
            Cast(eng, "e9_ori"); Settle(eng);
            Assert.Equal(before + 4, eng.State.Players[0].Life, "the tokens count");
            Assert.Equal(his + 2, eng.State.Players[1].Life, "each watcher saw the other die");
            Finish(eng);
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.OneByOne), "ablation: the victims leave one after another");
    }

    /// <summary>Loading: the amount needs a mass destroy before it; other shapes are refused by name.</summary>
    [MtgTest]
    public static void Test_E9b_Ori_Refusals()
    {
        string ori = Shape("ori");
        void Bad(string from, string to, string why)
        {
            Assert.True(ori.Contains(from, StringComparison.Ordinal), "setup " + from);
            var d = DslLoader.LoadFromJson(ori.Replace(from, to)).All.Single(x => x.Id == "ori_plate_stacker");
            Assert.True(!d.Supported && (d.UnsupportedReason ?? "").Contains(why), $"{to}: {d.Supported} {d.UnsupportedReason}");
        }
        Bad("\"mode\":\"each\",\"controller\":\"opponent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"]", "\"mode\":\"each\",\"attacking\":true", "");
        Bad("{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"opponent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"]}}", "{\"node\":\"scry\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}", "destroyedThisWay");
    }

    /// <summary>The loader and the manifest oracle agree on every one-step change of the shape files (a field dropped, a string or number
    /// replaced, a list element doubled or dropped); the loader never throws.</summary>
    [MtgTest]
    public static void Test_E9b_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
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
            var root = System.Text.Json.Nodes.JsonNode.Parse(Shape(f))!["cards"]![0]!;
            foreach (var v in new[] { "0.36", V }) Compare(root.ToJsonString(), v, "whole");
            void Walk(System.Text.Json.Nodes.JsonNode n)
            {
                if (n is System.Text.Json.Nodes.JsonObject ob)
                    foreach (var k in ob.Select(x => x.Key).ToList())
                    {
                        var was = ob[k]!; int at = ob.Select(x => x.Key).ToList().IndexOf(k);
                        ob.Remove(k); Compare(root.ToJsonString(), V, $"without {k} ({was.ToJsonString()})");
                        foreach (var alt in Alts(was)) { ob[k] = alt.DeepClone(); Compare(root.ToJsonString(), V, $"{k} {was.ToJsonString()} -> {alt.ToJsonString()}"); ob.Remove(k); }
                        ob.Insert(at, k, was); Walk(was);
                    }
                else if (n is System.Text.Json.Nodes.JsonArray ar)
                    for (int i = 0; i < ar.Count; i++)
                    {
                        var was = ar[i]!; ar.RemoveAt(i); Compare(root.ToJsonString(), V, $"without element {i} ({was.ToJsonString()})");
                        ar.Insert(i, was); ar.Insert(i, was.DeepClone()); Compare(root.ToJsonString(), V, $"element {i} twice"); ar.RemoveAt(i); Walk(ar[i]!);
                    }
            }
            Walk(root["abilities"]!);
        }
        Assert.True(cells > 100, "cells " + cells);
        Assert.True(bad.Count == 0, $"{bad.Count} of {cells}: " + string.Join(" | ", bad.Take(12)));
    }
    private static readonly string[] Words = { "you", "opponent", "each", "target", "permanent", "card", "destroy", "sacrifice", "tap", "draw", "chosen", "triggerObject", "source", "power", "exile", "flying" };
    private static IEnumerable<System.Text.Json.Nodes.JsonNode> Alts(System.Text.Json.Nodes.JsonNode n)
        => n.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => Words.Where(w => w != n.GetValue<string>()).Select(w => (System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonValue.Create(w)!),
            System.Text.Json.JsonValueKind.Number => new System.Text.Json.Nodes.JsonNode[] { 0, 2, -1 },
            System.Text.Json.JsonValueKind.True => new System.Text.Json.Nodes.JsonNode[] { false },
            _ => new System.Text.Json.Nodes.JsonNode[] { 1, "x" },
        };
}
