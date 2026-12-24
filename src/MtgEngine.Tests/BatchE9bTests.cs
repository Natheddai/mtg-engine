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
    private static readonly string[] ShapeFiles = { "ori", "michiko", "hammers", "auron", "oathkeeper", "karns-bastion" };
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
        Add(Shape("michiko")); Add(Shape("hammers")); Add(Shape("auron"));
        Add(Shape("hammers").Replace("hammers_of_moradin", "e9_tapper").Replace("{2}{W}", "{0}").Replace("\"on\":\"attacks\"", "\"on\":\"entersBattlefield\"").Replace("{\"kind\":\"keyword\",\"keyword\":\"myriad\"},", ""));
        Add(Shape("karns-bastion")); Add(Shape("karns-bastion").Replace("\"karns_bastion\"", "\"e9_bastion\"").Replace("{4}", "{0}").Replace("\"types\":[\"Land\"]", "\"manaCost\":\"{0}\",\"types\":[\"Artifact\"]"));
        Add(Shape("oathkeeper")); Add(Shape("oathkeeper").Replace("oathkeeper_takenos_daisho", Oa).Replace("{3}", "{0}").Replace("{2}", "{0}"));
        Add("{\"schemaVersion\":\"0.5\",\"cards\":[" + "{\"id\":\"e9_bolt\",\"oracleId\":\"e9_bolt\",\"name\":\"e9_bolt\",\"manaCost\":\"{0}\",\"types\":[\"Instant\"],\"abilities\":[],\"spell\":{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":\"targetAny\"}]}}" + "]}");
        Add("{\"schemaVersion\":\"0.5\",\"cards\":[{\"id\":\"e9_clone\",\"oracleId\":\"e9_clone\",\"name\":\"e9_clone\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[],"
            + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"}]}}]}");
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",",
            Perm("e9_sam", "Creature", "", ",\"subtypes\":[\"Human\",\"Samurai\"]" + PT22),
            Perm("e9_shield", "Artifact", "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":1,\"target\":\"you\"},\"duration\":\"whileSourceRemains\"}"),
            Perm("e9_rock", "Artifact", ""), Perm("e9_aura", "Enchantment", ""), Perm("e9_both", "Artifact Enchantment", ""), Perm("e9_golem", "Artifact Creature", "", PT22),
            Perm("e9_hard", "Artifact", "", ",\"keywords\":[\"indestructible\"]"), Perm("e9_bear", "Creature", "", PT22),
            Perm("e9_ward", "Creature", "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}]}", PT22),
            Perm("e9_sink", "Artifact", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"),
            Perm("e9_ogre", "Creature", "", ",\"power\":3,\"toughness\":3"),
            Perm("e9_mint", "Creature", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"createToken\",\"name\":\"Cog\",\"types\":[\"Artifact\"],\"count\":2,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}", PT22),
            Perm("e9_watch", "Artifact Creature", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"token\":false,\"other\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}", PT22),
            Perm("e9_ping", "Artifact", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"other\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"player\",\"mode\":\"each\"}}]}"),
            Perm("e9_twice", "Creature", "", PT22 + ",\"keywords\":[\"double_strike\"]"),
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

    /// <summary>614, 608.2h (rulings on Ori 2026-06-29): a permanent exiled instead was still destroyed and counts; a replacing enchantment that is
    /// itself a victim leaves last, so it covers the others. Two such effects on one move (616.1): the same in either order. The count is Ori's own
    /// victims only (review, change 3).</summary>
    [MtgTest]
    public static void Test_E9b_Ori_ReplacedMovesCount()
    {
        void Run(bool mine, E9bAblation a)
        {
            var eng = Setup(49002, 2, mine ? new[] { "e9_rest" } : Array.Empty<string>(), mine ? new[] { "e9_golem", "e9_rock" } : new[] { "e9_rest", "e9_golem", "e9_rock" }, "e9_ori");
            eng.TestE9bAblation = a;
            int before = eng.State.Players[0].Life;
            Cast(eng, "e9_ori"); Settle(eng);
            Assert.Equal(before + (mine ? 2 : 3), eng.State.Players[0].Life, "the exiled one counts");
            Assert.True(eng.State.Exile.Any(x => O(eng, x).DefinitionId == "e9_golem"), "exiled instead, also when the enchantment is destroyed too");
            Finish(eng);
        }
        Run(true, E9bAblation.None); Run(false, E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(true, E9bAblation.GraveyardOnly), "ablation: an exiled victim isn't counted");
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

    // ------------------------------------------------------------------------------------------------ Michiko Konda (rows 8-9)
    private const string Mk = "michiko_konda_truth_seeker";
    private static int[] Of(GameEngine eng, int p) => eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == p).ToArray();
    private static int Queued(GameEngine eng, int from) => eng.Log.Skip(from).OfType<TriggerQueuedEvent>().Count(q => q.Trigger.DefinitionId == Mk);
    /// <summary>Player 0 has Michiko; a creature enters, so player 1's e9_ping deals 1 damage to each player (not combat): stop at the question.</summary>
    private static (GameEngine Eng, ChooseObjectsRequest Ask) MichikoAsks(ulong seed, int players, string[] mine, string[] theirs, E9bAblation a = E9bAblation.None)
    {
        var eng = Setup(seed, players, mine.Prepend(Mk).ToArray(), theirs, "e9_bear");
        eng.TestE9bAblation = a;
        Cast(eng, "e9_bear"); Settle(eng, q => q is ChooseObjectsRequest);
        return (eng, eng.Pending as ChooseObjectsRequest ?? throw new Exception("the choice is asked"));
    }

    /// <summary>120.3a, 701.21a (rulings 2005-06-01): damage that isn't combat damage; the source's controller chooses among all they control, as it
    /// resolves, with no target; anything else is a rejection (I15). Your own source doesn't trigger it.</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_TheSourcesControllerChooses()
    {
        void Run(E9bAblation a)
        {
            var (eng, ask) = MichikoAsks(49020, 3, new[] { "e9_ping" }, new[] { "e9_hard", "e9_rock", "e9_ping" }, a);
            Assert.Equal(1, ask.PlayerIndex, "that player chooses");
            Assert.Equal(1, Queued(eng, 0), "only the opponent's source");
            Assert.True(ask.Options.OrderBy(x => x).SequenceEqual(Of(eng, 1).OrderBy(x => x)), "any permanent they control, lands and indestructible ones too");
            foreach (var bad in new[] { ImmutableArray<int>.Empty, ask.Options.Take(2).ToImmutableArray(), ImmutableArray.Create(One(eng, Mk)), ImmutableArray.Create(-5) })
                Assert.True(!eng.SubmitDecision(new ChooseObjectsResponse(ask.RequestId, 1, bad)).Ok, "not a legal choice");
            Assert.True(!eng.SubmitDecision(new ChooseObjectsResponse(ask.RequestId, 0, ImmutableArray.Create(ask.Options[0]))).Ok, "not the other player's choice");
            int pick = One(eng, "e9_hard", 1), n0 = Of(eng, 0).Length, n1 = Of(eng, 1).Length, n2 = Of(eng, 2).Length, log = eng.Log.Count;
            Ok(eng.SubmitDecision(new ChooseObjectsResponse(ask.RequestId, 1, ImmutableArray.Create(pick)))); Settle(eng);
            Assert.True(Of(eng, 0).Length == n0 && Of(eng, 1).Length == n1 - 1 && Of(eng, 2).Length == n2, "one permanent of that player");
            var mv = eng.Log.Skip(log).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == pick);
            Assert.True(mv.Reason == "sacrificed" && mv.NewObject.Zone == Zone.Graveyard, "sacrificed, so indestructible doesn't matter (701.21a)");
            Finish(eng);
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.ControllerChooses), "ablation: Michiko's controller chooses");
    }

    /// <summary>608.2c, 109.5: one permanent left goes without a question; none left, nothing happens (the trigger is on the stack meanwhile).</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_OneOrNone()
    {
        foreach (int left in new[] { 1, 0 })
        {
            var eng = Setup(49011, 2, new[] { Mk }, new[] { "e9_ping", "e9_rock" }, "e9_bear");
            Cast(eng, "e9_bear"); Settle(eng, _ => Queued(eng, 0) == 1);
            foreach (var x in Of(eng, 1).Where(x => left == 0 || O(eng, x).DefinitionId != "e9_rock")) eng.TestMoveObject(x, Zone.Exile);
            int log = eng.Log.Count;
            Settle(eng, q => q is ChooseObjectsRequest);
            Assert.True(eng.Pending is not ChooseObjectsRequest, "no question");
            Assert.Equal(left, eng.Log.Skip(log).OfType<ObjectMovedZoneEvent>().Count(m => m.Reason == "sacrificed"), "sacrificed");
            Assert.Equal(0, Of(eng, 1).Length, "nothing left");
            Finish(eng);
        }
    }

    /// <summary>510.2, 510.4, 603.2c: two attackers are two sources (two triggers); double strike deals damage twice (two triggers).</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_CombatPerSource()
    {
        foreach (var who in new[] { new[] { "e9_bear", "e9_golem" }, new[] { "e9_twice" } })
        {
            var eng = Setup(49012, 2, new[] { Mk }, who);
            int log = eng.Log.Count, n1 = 0;
            var dar = TestHelpers.SetupAttack(eng, 1);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1, who.Select(w => new AttackAssignment(One(eng, w, 1), 0)).ToImmutableArray())));
            n1 = Of(eng, 1).Length;
            TestHelpers.FinishCombat(eng); Settle(eng);
            Assert.Equal(2, Queued(eng, log), "one trigger for each source and damage step");
            Assert.Equal(2, eng.Log.Skip(log).OfType<ObjectMovedZoneEvent>().Count(m => m.Reason == "sacrificed"), "two permanents sacrificed");
            Assert.True(Of(eng, 1).Length >= n1 - 2, "no more than two");
            Finish(eng);
        }
    }

    /// <summary>800.4a: the chooser leaves, or Michiko's controller leaves while the other player is asked: nothing is sacrificed and the game goes on.</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_APlayerLeaves()
    {
        foreach (int leaver in new[] { 1, 0, 2 })
        {
            var (eng, ask) = MichikoAsks(49013, 4, Array.Empty<string>(), new[] { "e9_ping", "e9_rock" });
            int log = eng.Log.Count;
            eng.LeavePlayer(leaver);
            if (leaver == 2)
            {
                var again = eng.Pending as ChooseObjectsRequest ?? throw new Exception("still asked");
                Ok(eng.SubmitDecision(new ChooseObjectsResponse(again.RequestId, 1, ImmutableArray.Create(One(eng, "e9_rock", 1)))));
            }
            Assert.True(eng.Pending is not ChooseObjectsRequest, "no question left");
            Assert.Equal(leaver == 2 ? 1 : 0, eng.Log.Skip(log).OfType<ObjectMovedZoneEvent>().Count(m => m.Reason == "sacrificed"), "sacrificed");
            FuzzTests.ValidateState(eng);
            if (leaver == 2) Finish(eng);
        }
    }

    /// <summary>616.1: two effects that exile it instead: the same result in either order; the sacrifice is one routed move (I6).</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_ReplacedSacrifice()
    {
        foreach (int pick in new[] { 0, 1 })
        {
            var (eng, ask) = MichikoAsks(49014, 2, new[] { "e9_rest", "e9_rest2" }, new[] { "e9_golem", "e9_rock", "e9_ping" });
            Ok(eng.SubmitDecision(new ChooseObjectsResponse(ask.RequestId, 1, ImmutableArray.Create(One(eng, "e9_golem", 1)))));
            var r = eng.Pending as ReplacementOrderRequest ?? throw new Exception("616.1: the order is asked");
            Ok(eng.SubmitDecision(new ReplacementOrderResponse(r.RequestId, r.PlayerIndex, pick == 0 ? r.CandidateReplacementIds : r.CandidateReplacementIds.Reverse().ToImmutableArray()))); Settle(eng);
            Assert.True(eng.State.Exile.Any(x => O(eng, x).DefinitionId == "e9_golem"), "exiled instead");
            Finish(eng);
        }
    }

    /// <summary>Loading: "that player" needs a damage event, isn't optional, and only this one shape is taken; each refusal names what is wrong.</summary>
    [MtgTest]
    public static void Test_E9b_Michiko_Refusals()
    {
        string m = Shape("michiko");
        void Bad(string from, string to, string why)
        {
            Assert.True(m.Contains(from, StringComparison.Ordinal), "setup " + from);
            var d = DslLoader.LoadFromJson(m.Replace(from, to)).All.Single(x => x.Id == Mk);
            Assert.True(!d.Supported && (d.UnsupportedReason ?? "").Contains(why), $"{to}: {d.Supported} {d.UnsupportedReason}");
        }
        Bad(m[(m.IndexOf("\"trigger\":", StringComparison.Ordinal))..m.IndexOf(",\"effects\"", StringComparison.Ordinal)], "\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}}", "playerSacrificeNeedsDamageFrom");
        Bad("\"node\":\"sacrifice\"", "\"node\":\"sacrifice\",\"optional\":true", "playerSacrificeNotOptional");
        Bad("\"mode\":\"chosen\"", "\"mode\":\"target\"", "triggerPlayer");
        Bad("\"node\":\"sacrifice\"", "\"node\":\"destroy\"", "triggerPlayer");
        Bad("\"0.41\"", "\"0.40\"", "triggerPlayer");
    }

    // ------------------------------------------------------------------------------------------------ Hammers of Moradin (row 3, printed myriad)
    private const string Hm = "hammers_of_moradin";
    /// <summary>Player 0's Hammers attacks player 1; both triggers wait. Stops at the first target question.</summary>
    private static (GameEngine Eng, int Hammers) HammersAttack(ulong seed, params (int, string[])[] boards)
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 4, seed, boards.Prepend((0, new[] { Hm })).ToArray(), Array.Empty<(int, string)>());
        int h = One(eng, Hm);
        var dar = TestHelpers.SetupAttack(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(h, 1)))));
        Settle(eng, q => q is AbilityTargetsRequest);
        return (eng, h);
    }
    private static AbilityTargetsRequest Ask(GameEngine eng, int seat)
    {
        var r = eng.Pending as AbilityTargetsRequest ?? throw new Exception($"the target for player {seat} is asked, not {eng.Pending?.GetType().Name}");
        Assert.True(r.PlayerIndex == 0 && r.ForPlayer == seat && r.Min == 0 && r.Max == 1, $"up to one, for player {seat} (asked for {r.ForPlayer})");
        Assert.True(r.Options.All(o => O(eng, o.Id).ControllerIndex == seat), "only that player's creatures");
        return r;
    }
    private static void Pick(GameEngine eng, AbilityTargetsRequest r, params int[] ids)
        => Ok(eng.SubmitDecision(new AbilityTargetsResponse(r.RequestId, 0, ids.Select(i => new Target(TargetType.Permanent, i)).ToImmutableArray())));
    /// <summary>Resolves everything on the stack, declining or accepting the myriad copies.</summary>
    private static void Resolve(GameEngine eng, bool copies)
    {
        for (int i = 0; i < 20; i++)
        {
            Settle(eng, q => q is OptionalEffectRequest);
            if (eng.Pending is not OptionalEffectRequest o) return;
            Ok(eng.SubmitDecision(new OptionalEffectResponse(o.RequestId, o.PlayerIndex, copies)));
        }
    }

    /// <summary>603.3d, 115.6: one question per opponent in turn order, none for an opponent without a creature; none chosen is allowed; another
    /// player's creature, two creatures or a land is a rejection (I15). 702.116a, 508.4: the copies attack the other opponents and, never
    /// declared, trigger nothing.</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_ATargetForEachOpponent()
    {
        var (eng, h) = HammersAttack(49030, (1, new[] { "e9_bear", "e9_golem", "e9_rock" }), (3, new[] { "e9_bear", "e9_golem" }));
        int log = eng.Log.Count, b1 = One(eng, "e9_bear", 1), g1 = One(eng, "e9_golem", 1), b3 = One(eng, "e9_bear", 3);
        var r = Ask(eng, 1);
        Assert.Equal(2, r.Options.Length, "both creatures, not the artifact");
        foreach (var bad in new[] { new[] { b3 }, new[] { b1, g1 }, new[] { b1, b1 }, new[] { One(eng, "e9_rock", 1) }, new[] { h } })
            Assert.True(!eng.SubmitDecision(new AbilityTargetsResponse(r.RequestId, 0, bad.Select(i => new Target(TargetType.Permanent, i)).ToImmutableArray())).Ok, "not a legal choice");
        Pick(eng, r, b1);
        Pick(eng, Ask(eng, 3)); // player 2 has no creature; none for player 3
        Resolve(eng, copies: true);
        Assert.True(O(eng, b1).Tapped && !O(eng, g1).Tapped && !O(eng, b3).Tapped, "only the chosen one is tapped");
        var added = eng.Log.Skip(log).OfType<AttackerAddedEvent>().ToList();
        Assert.True(added.Count == 2 && added.All(a => O(eng, a.AttackerId).DefinitionId == Hm && O(eng, a.AttackerId).Tapped), "two copies, tapped and attacking");
        Assert.Equal(0, eng.Log.Skip(log).OfType<TriggerQueuedEvent>().Count(q => added.Any(a => a.AttackerId == q.Trigger.SourceObjectId)), "a copy was never declared");
        Finish(eng);
    }

    /// <summary>608.2b: each target is rechecked alone; one that is now another opponent's is illegal; one that left is skipped.</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_RecheckedForItsPlayer()
    {
        void Run(E9bAblation a)
        {
            var (eng, _) = HammersAttack(49031, (1, new[] { "e9_bear" }), (2, new[] { "e9_golem" }), (3, new[] { "e9_bear" }));
            eng.TestE9bAblation = a;
            int b1 = One(eng, "e9_bear", 1), g2 = One(eng, "e9_golem", 2), b3 = One(eng, "e9_bear", 3);
            Pick(eng, Ask(eng, 1), b1); Pick(eng, Ask(eng, 2), g2); Pick(eng, Ask(eng, 3), b3);
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, b1, "e9_bear", "setController", 0, 0, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(b1), ControllerPlayer: 2, CreatedTurn: eng.State.TurnNumber));
            eng.TestMoveObject(g2, Zone.Exile);
            Resolve(eng, copies: false);
            Assert.True(!O(eng, b1).Tapped, "player 2 controls it now: illegal, though still an opponent's creature");
            Assert.True(O(eng, b3).Tapped, "the legal one is tapped");
            Finish(eng);
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.AnyOpponentsCreature), "ablation: any opponent's creature will do");
    }

    /// <summary>702.21a, D94 (rewritten; the shortcut offered only what could be paid): two chosen creatures with ward {2} each. Both may be chosen with any
    /// mana; two wards trigger, each paid by itself. With 4 mana both are paid; with 3, one, and the other counters the whole ability (Bronze
    /// Guardian, Wizards ruling 2021-04-16); with 0 the first counters it and the second asks nothing.</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_EveryWardIsPaid()
    {
        void Run(int mana, int paid)
        {
            var eng = CostModifierTests.SetupWith(Db(), "plateau", 4, 49060, new[] { (0, new[] { "e9_sink" }), (1, new[] { "e9_ward" }), (3, new[] { "e9_ward", "e9_bear" }) }, Array.Empty<(int, string)>(), "e9_tapper");
            foreach (int land in eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau" && !O(eng, x).Tapped).ToList()) eng.TestFact(new ObjectTappedEvent(0, land, true));
            Assert.True(eng.State.Players[0].Mana.Total >= 4, "setup: at least 4 floating");
            while (eng.State.Players[0].Mana.Total > mana) { Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, "e9_sink"), 0)); Settle(eng); }
            int w1 = One(eng, "e9_ward", 1), w3 = One(eng, "e9_ward", 3), log = eng.Log.Count;
            Cast(eng, "e9_tapper");
            Settle(eng, q => q is AbilityTargetsRequest);
            Pick(eng, Ask(eng, 1), w1);
            var r = Ask(eng, 3);
            Assert.True(r.Options.Select(x => x.Id).ToHashSet().SetEquals(new[] { w3, One(eng, "e9_bear", 3) }), "both offered, whatever the mana");
            Pick(eng, r, w3);
            Assert.Equal(mana, eng.State.Players[0].Mana.Total, "choosing targets costs nothing");
            Settle(eng);
            var since = eng.Log.Skip(log).ToList();
            Assert.Equal(2, since.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "e9_ward"), "two wards trigger");
            Assert.Equal((paid, mana - 2 * paid), (since.OfType<DecisionLoggedEvent>().Count(d => d.Request is OptionalEffectRequest { Cost: not null }), eng.State.Players[0].Mana.Total), "wards paid, mana left");
            Assert.Equal((paid == 2, paid == 2), (O(eng, w1).Tapped, O(eng, w3).Tapped), "tapped only if every ward was paid");
            Finish(eng);
        }
        Run(4, 2); Run(3, 1); Run(0, 0);
    }

    /// <summary>800.4a: an opponent leaves while a later target is asked: the choice starts again for the players left.</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_APlayerLeavesBetweenTargets()
    {
        var (eng, _) = HammersAttack(49032, (1, new[] { "e9_bear" }), (2, new[] { "e9_golem" }), (3, new[] { "e9_bear" }));
        int b1 = One(eng, "e9_bear", 1), b3 = One(eng, "e9_bear", 3);
        Pick(eng, Ask(eng, 1), b1); Ask(eng, 2);
        eng.LeavePlayer(2);
        Pick(eng, Ask(eng, 1), b1); Pick(eng, Ask(eng, 3), b3);
        Resolve(eng, copies: false);
        Assert.True(O(eng, b1).Tapped && O(eng, b3).Tapped, "both tapped");
        Finish(eng);
    }

    /// <summary>KNOWN LIMIT (D78; review, change 6): under 608.2h and 702.116a a Hammers that left is still copied from last known information; the
    /// engine makes no copies then. Its second ability resolves all the same (113.7a).</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_KnownLimit_NoCopiesOnceItLeft()
    {
        var (eng, h) = HammersAttack(49033, (1, new[] { "e9_bear" }));
        int log = eng.Log.Count, b1 = One(eng, "e9_bear", 1);
        Pick(eng, Ask(eng, 1), b1);
        eng.TestMoveObject(h, Zone.Graveyard);
        Resolve(eng, copies: true);
        Assert.Equal(0, eng.Log.Skip(log).OfType<AttackerAddedEvent>().Count(), "the declared limit: no copies (the rules would make two)");
        Assert.True(O(eng, b1).Tapped, "the target is tapped");
        Finish(eng);
    }

    /// <summary>Loading: only this one target shape, never optional, from this version on; the hand-written myriad effect stays refused.</summary>
    [MtgTest]
    public static void Test_E9b_Hammers_Refusals()
    {
        string m = Shape("hammers");
        void Bad(string from, string to, string why)
        {
            Assert.True(m.Contains(from, StringComparison.Ordinal), "setup " + from);
            var d = DslLoader.LoadFromJson(m.Replace(from, to)).All.Single(x => x.Id == Hm);
            Assert.True(!d.Supported && (d.UnsupportedReason ?? "").Contains(why), $"{to}: {d.Supported} {d.UnsupportedReason}");
        }
        Bad("\"node\":\"tap\"", "\"node\":\"tap\",\"optional\":true", "perOpponentTargetNotOptional");
        Bad("\"n\":1", "\"n\":2", "eachOpponent");
        Bad("[\"Creature\"],\"controller\"", "[\"Artifact\"],\"controller\"", "eachOpponent");
        Bad("\"node\":\"tap\"", "\"node\":\"destroy\"", "eachOpponent");
        Bad("\"0.41\"", "\"0.40\"", "eachOpponent");
        var old = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.38\",\"cards\":[" + Perm("e9_old", "Creature", "{\"kind\":\"keyword\",\"keyword\":\"myriad\"}", PT22) + "]}").All.Single(x => x.Id == "e9_old");
        Assert.True(!old.Supported && (old.UnsupportedReason ?? "").Contains("attackingCopies"), "printed myriad in an older file: " + old.UnsupportedReason);
        Bad("{\"kind\":\"keyword\",\"keyword\":\"myriad\"}", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attackingCopies\",\"for\":\"otherOpponents\",\"exileAtEndOfCombat\":true,\"optional\":true}]}", "attackingCopies");
    }

    // ------------------------------------------------------------------------------------------------ Auron, Venerated Guardian (row 6)
    private const string Au = "auron_venerated_guardian";
    /// <summary>Player 0's Auron attacks player 1 of 4; stops with its first trigger on the stack.</summary>
    private static (GameEngine Eng, int Auron) AuronAttacks(ulong seed, params (int, string[])[] boards)
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 4, seed, boards.Prepend((0, new[] { Au })).ToArray(), Array.Empty<(int, string)>());
        int a = One(eng, Au);
        var dar = TestHelpers.SetupAttack(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1)))));
        Assert.True(eng.State.Stack.Count() == 1 && eng.Pending is PriorityActionRequest, "the first ability waits on the stack");
        return (eng, a);
    }
    /// <summary>The first ability resolves: the second is on the stack, its target chosen (a single legal target is not asked for).</summary>
    private static StackItem Reflexive(GameEngine eng)
    {
        int log = eng.Log.Count;
        for (int i = 0; i < 20 && !eng.Log.Skip(log).OfType<TriggerPlacedEvent>().Any(); i++)
        {
            var pr = eng.Pending as PriorityActionRequest ?? throw new Exception("priority, not " + eng.Pending?.GetType().Name);
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        return eng.State.Stack.Single();
    }
    internal static void Steal(GameEngine eng, int id, int to) => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, O(eng, id).DefinitionId, "setController", 0, 0, "", "indefinite", null, false, seq,
        Origin: "resolution", AffectedIds: ImmutableArray.Create(id), ControllerPlayer: to, CreatedTurn: eng.State.TurnNumber));
    private static bool Exiled(GameEngine eng, string id) => eng.State.Exile.Any(x => O(eng, x).DefinitionId == id);

    /// <summary>603.12, 508.5, 610.3, 610.3c: the counter, then a target of the defending player only, weaker than Auron with the counter (3); equal is
    /// not less; exiled until Auron leaves, then back under its owner's control as a new object.</summary>
    [MtgTest]
    public static void Test_E9b_Auron_ExiledUntilItLeaves()
    {
        void Run(E9bAblation ab)
        {
            var (eng, a) = AuronAttacks(49050, (1, new[] { "e9_bear", "e9_golem", "e9_ogre", "e9_rock" }), (2, new[] { "e9_bear" }));
            eng.TestE9bAblation = ab;
            int bear = One(eng, "e9_bear", 1), golem = One(eng, "e9_golem", 1), other = One(eng, "e9_bear", 2);
            Settle(eng, q => q is AbilityTargetsRequest);
            var r = eng.Pending as AbilityTargetsRequest ?? throw new Exception("the target is asked");
            Assert.Equal(1, O(eng, a).PlusOneCounters, "the counter is there before the target is chosen");
            Assert.True(r.PlayerIndex == 0 && r.ForPlayer == 1 && r.Min == 1 && r.Max == 1, "exactly one, of the defending player");
            Assert.True(r.Options.Select(x => x.Id).ToHashSet().SetEquals(new[] { bear, golem }), "power 2 only, not the 3/3 or player 2's");
            Assert.True(r.Sentence!.Contains("power less than Auron, Venerated Guardian's power"), r.Sentence!);
            foreach (var bad in new[] { Array.Empty<int>(), new[] { other }, new[] { One(eng, "e9_ogre", 1) }, new[] { bear, golem } })
                Assert.True(!eng.SubmitDecision(new AbilityTargetsResponse(r.RequestId, 0, bad.Select(i => new Target(TargetType.Permanent, i)).ToImmutableArray())).Ok, "not a legal choice (I15)");
            Pick(eng, r, bear);
            Settle(eng);
            Assert.True(Exiled(eng, "e9_bear") && Count(eng, "e9_bear", 1) == 0 && Count(eng, "e9_golem", 1) == 1, "the chosen one is exiled");
            eng.TestMoveObject(a, Zone.Graveyard);
            Settle(eng);
            Assert.True(!Exiled(eng, "e9_bear") && Count(eng, "e9_bear", 1) == 1 && One(eng, "e9_bear", 1) != bear, "back, a new object");
            Finish(eng);
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.PrintedPower), "ablation: compared with the printed power");
    }

    /// <summary>603.3d, 603.12: no legal target: the second ability is removed, the counter stays. Auron gone first: no counter, so no second ability.</summary>
    [MtgTest]
    public static void Test_E9b_Auron_NoTargetOrNoCounter()
    {
        var (eng, a) = AuronAttacks(49051, (1, new[] { "e9_ogre" }), (2, new[] { "e9_bear" }));
        int log = eng.Log.Count;
        Settle(eng);
        Assert.True(O(eng, a).PlusOneCounters == 1 && eng.Log.Skip(log).OfType<TriggerDroppedEvent>().Count() == 1 && eng.State.Exile.IsEmpty, "a counter; dropped for want of a target");
        Finish(eng);
        (eng, a) = AuronAttacks(49052, (1, new[] { "e9_bear" }));
        eng.TestMoveObject(a, Zone.Graveyard);
        log = eng.Log.Count;
        Settle(eng);
        Assert.True(!eng.Log.Skip(log).Any(x => x is TriggerQueuedEvent or CounterChangedEvent) && Count(eng, "e9_bear", 1) == 1, "nothing at all");
        Finish(eng);
    }

    /// <summary>608.2b: the target is checked again: grown to Auron's power, or now another opponent's, it is illegal. 608.2h, 610.3b: Auron gone in response:
    /// its last known power still allows the target, but nothing is exiled.</summary>
    [MtgTest]
    public static void Test_E9b_Auron_RecheckedOnResolution()
    {
        void Run(ulong seed, Action<GameEngine, int, int> respond, SpellOutcome outcome, E9bAblation ab = E9bAblation.None)
        {
            var (eng, a) = AuronAttacks(seed, (1, new[] { "e9_bear" }));
            eng.TestE9bAblation = ab;
            int bear = One(eng, "e9_bear", 1);
            Assert.Equal(bear, Reflexive(eng).Targets.Single().Id, "its one legal target");
            respond(eng, a, bear);
            int log = eng.Log.Count;
            Settle(eng);
            Assert.True(eng.State.Battlefield.Contains(bear) && !Exiled(eng, "e9_bear"), "not exiled");
            Assert.Equal(outcome, eng.Log.Skip(log).OfType<SpellResolvedEvent>().First().Outcome, "outcome");
            Finish(eng);
        }
        void Grow(GameEngine eng, int id, int by) => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, O(eng, id).DefinitionId, "pump", by, by, "", "indefinite", null, false, seq,
            Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber));
        Run(49053, (eng, _, bear) => Grow(eng, bear, 1), SpellOutcome.Fizzle);
        Run(49054, (eng, a, _) => Grow(eng, a, -1), SpellOutcome.Fizzle);
        Run(49055, (eng, _, bear) => Steal(eng, bear, 2), SpellOutcome.Fizzle);
        B1ProtectionTests.Fails(() => Run(49055, (eng, _, bear) => Steal(eng, bear, 2), SpellOutcome.Fizzle, E9bAblation.AnyOpponentsCreature), "ablation: any opponent's creature will do");
        Run(49056, (eng, a, _) => eng.TestMoveObject(a, Zone.Graveyard), SpellOutcome.AbilityEffects);
    }

    /// <summary>508.5: Auron removed from combat (another player takes control, 506.4c) before the counter: still the player it attacked; the ability stays its
    /// controller's (113.7a).</summary>
    [MtgTest]
    public static void Test_E9b_Auron_RemovedFromCombat()
    {
        var (eng, a) = AuronAttacks(49057, (1, new[] { "e9_bear" }), (2, new[] { "e9_golem" }), (3, new[] { "e9_bear" }));
        int bear = One(eng, "e9_bear", 1);
        Steal(eng, a, 3);
        var top = Reflexive(eng);
        Assert.True(top.ControllerIndex == 0 && top.Targets.Single().Id == bear, "player 1's creature");
        Settle(eng);
        Assert.True(Exiled(eng, "e9_bear") && Count(eng, "e9_bear", 3) == 1, "exiled");
        Finish(eng);
    }

    /// <summary>Loading: only this shape, only of "whenever this attacks", from this version on.</summary>
    [MtgTest]
    public static void Test_E9b_Auron_Refusals()
    {
        string m = Shape("auron");
        void Bad(string from, string to, string why)
        {
            Assert.True(m.Contains(from, StringComparison.Ordinal), "setup " + from);
            var d = DslLoader.LoadFromJson(m.Replace(from, to)).All.Single(x => x.Id == Au);
            Assert.True(!d.Supported && (d.UnsupportedReason ?? "").Contains(why), $"{to}: {d.Supported} {d.UnsupportedReason}");
        }
        Bad("\"on\":\"attacks\"", "\"on\":\"dies\"", "needs exactly 'whenever this attacks'");
        Bad("\"source\":{\"self\":true}", "\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}", "needs exactly 'whenever this attacks'");
        Bad("\"op\":\"<\"", "\"op\":\"<=\"", "2 effects not implemented");
        Bad("\"defendingPlayer\"", "\"opponent\"", "2 effects not implemented");
        Bad("\"countersPut\"", "\"paid\"", "2 effects not implemented");
        Bad("\"count\":1", "\"count\":2", "2 effects not implemented");
        Bad("\"0.41\"", "\"0.40\"", "2 effects not implemented");
    }

    // ------------------------------------------------------------------------------------------------ Oathkeeper, Takeno's Daisho (rows 10-11)
    private const string Oa = "e9_oath";
    /// <summary>Player 0's Oathkeeper attached to a creature of `mine`; `foe`: then player 1 owns the creature, player 0 only controls it.</summary>
    private static (GameEngine Eng, int Oath, int Host) Armed(ulong seed, string host, bool foe = false, params string[] more)
    {
        var eng = Setup(seed, 2, new[] { Oa, host }, more);
        int oath = One(eng, Oa), h = One(eng, host);
        if (foe) eng = eng.TestFork(eng.State with { Objects = eng.State.Objects.SetItem(h, O(eng, h) with { OwnerIndex = 1 }) });
        Ok(ActivatedAbilityTests.Act(eng, 0, oath, 0, target: h));
        Settle(eng);
        Assert.Equal(h, EffectHooks.HostOf(O(eng, oath), eng.State)?.Id, "attached");
        return (eng, oath, h);
    }
    private static bool InGrave(GameEngine eng, string id, int p = 0) => eng.State.Players[p].Graveyard.Any(x => O(eng, x).DefinitionId == id);
    private static int Triggers(GameEngine eng, int from) => eng.Log.Skip(from).OfType<TriggerPlacedEvent>().Count();

    /// <summary>603.10a, 400.7: a Samurai card returns as a new object, unattached; any other creature's card stays, though the ability still triggered
    /// (its "if" is judged on resolution). An opponent's Samurai card returns under your control, and its owner keeps owning it.</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_ReturnsASamuraiCard()
    {
        foreach (var (host, foe) in new[] { ("e9_sam", false), ("e9_bear", false), ("e9_sam", true) })
        {
            var (eng, oath, h) = Armed(49070, host, foe);
            int log = eng.Log.Count, owner = foe ? 1 : 0;
            eng.TestMoveObject(h, Zone.Graveyard); Settle(eng);
            Assert.Equal(1, Triggers(eng, log), "triggers either way");
            bool back = host == "e9_sam";
            Assert.Equal(back ? 1 : 0, Count(eng, host, 0), "back under your control");
            Assert.Equal(!back, InGrave(eng, host, owner), "or still in its owner's graveyard");
            if (back)
            {
                int now = One(eng, host);
                Assert.True(now != h && O(eng, now).OwnerIndex == owner && EffectHooks.HostOf(O(eng, oath), eng.State) == null, $"a new object, not equipped: {h} -> {now}, owner {O(eng, now).OwnerIndex}, foe {foe}, on {EffectHooks.HostOf(O(eng, oath), eng.State)?.Id}");
            }
            Finish(eng);
        }
    }

    /// <summary>Wizards ruling 2004-12-01: the card's type in the graveyard, not what the creature was: one that only became a Samurai, or was a copy of
    /// one, stays; a Samurai card that lost the type comes back. A token doesn't (111.7).</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_TheCardNotTheCreature()
    {
        void Types(GameEngine eng, int obj, string[]? add, string[]? remove) => eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, obj, O(eng, obj).DefinitionId, "changeTypes", 0, 0, "self",
            "untilEndOfTurn", null, false, seq, AddSubtypes: add?.ToImmutableArray(), RemoveSubtypes: remove?.ToImmutableArray(), Origin: "resolution", AffectedIds: ImmutableArray.Create(obj), CreatedTurn: eng.State.TurnNumber));
        void Became(E9bAblation ab)
        {
            var (eng, _, h) = Armed(49071, "e9_bear"); eng.TestE9bAblation = ab;
            Types(eng, h, new[] { "Samurai" }, null);
            eng.TestMoveObject(h, Zone.Graveyard); Settle(eng);
            Assert.True(Count(eng, "e9_bear", 0) == 0 && InGrave(eng, "e9_bear"), "only became a Samurai");
            Finish(eng);
        }
        void Lost(E9bAblation ab)
        {
            var (eng, _, h) = Armed(49072, "e9_sam"); eng.TestE9bAblation = ab;
            Types(eng, h, null, new[] { "Samurai" });
            eng.TestMoveObject(h, Zone.Graveyard); Settle(eng);
            Assert.Equal(1, Count(eng, "e9_sam", 0), "the card is still a Samurai card");
            Finish(eng);
        }
        void Copy(E9bAblation ab)
        {
            var eng = Setup(49073, 2, new[] { Oa, "e9_sam" }, Array.Empty<string>(), "e9_clone"); eng.TestE9bAblation = ab;
            Cast(eng, "e9_clone"); Settle(eng);
            int clone = eng.State.Battlefield.Max();
            Assert.True(EffectHooks.TryEffectiveDef(O(eng, clone), eng.State, Db(), out var cd) && cd!.Subtypes!.Contains("Samurai"), "setup: a copy of the Samurai");
            Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, Oa), 0, target: clone)); Settle(eng);
            eng.TestMoveObject(clone, Zone.Graveyard); Settle(eng);
            Assert.True(InGrave(eng, "e9_clone") && Count(eng, "e9_sam", 0) == 1, "the card isn't a Samurai card");
            Finish(eng);
        }
        foreach (var run in new Action<E9bAblation>[] { Became, Lost, Copy })
        {
            run(E9bAblation.None);
            B1ProtectionTests.Fails(() => run(E9bAblation.WhatTheCreatureWas), "ablation: what the creature was, " + run.Method.Name);
        }
        var (t, _, th) = Armed(49074, "e9_sam");
        t = t.TestFork(t.State with { Objects = t.State.Objects.SetItem(th, O(t, th) with { IsToken = true }) });
        t.TestMoveObject(th, Zone.Graveyard); Settle(t);
        Assert.Equal(0, Count(t, "e9_sam", 0), "a token doesn't return");
    }

    /// <summary>400.7: the card left the graveyard in response, even if it came back to it: nothing returns.</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_CardGoneFromTheGraveyard()
    {
        foreach (bool again in new[] { false, true })
        {
            var (eng, _, h) = Armed(49075, "e9_sam");
            eng.TestMoveObject(h, Zone.Graveyard);
            Assert.Equal(1, eng.State.Stack.Count(), "on the stack");
            int card = eng.State.Players[0].Graveyard.Single(x => O(eng, x).DefinitionId == "e9_sam");
            eng.TestMoveObject(card, Zone.Exile);
            if (again) eng.TestMoveObject(eng.State.Exile.Single(x => O(eng, x).DefinitionId == "e9_sam"), Zone.Graveyard);
            Settle(eng);
            Assert.True(Count(eng, "e9_sam", 0) == 0 && (again ? InGrave(eng, "e9_sam") : Exiled(eng, "e9_sam")), "a new object isn't followed");
            Finish(eng);
        }
    }

    /// <summary>603.10a: Oathkeeper put into a graveyard while attached exiles that creature; unattached, or itself exiled, nothing. Another player's
    /// creature you equipped goes too.</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_ExilesWhatItWasOn()
    {
        foreach (bool foe in new[] { false, true })
        {
            var (eng, oath, _) = Armed(49076, "e9_sam", foe, "e9_bear");
            eng.TestMoveObject(oath, Zone.Graveyard); Settle(eng);
            Assert.True(Exiled(eng, "e9_sam") && Count(eng, "e9_bear", 1) == 1, "only the equipped creature");
            Finish(eng);
        }
        var un = Setup(49077, 2, new[] { Oa, "e9_sam" }, Array.Empty<string>());
        un.TestMoveObject(One(un, Oa), Zone.Graveyard); Settle(un);
        Assert.Equal(1, Count(un, "e9_sam", 0), "unattached: nothing"); Finish(un);
        var (ex, o2, _) = Armed(49078, "e9_sam");
        ex.TestMoveObject(o2, Zone.Exile); Settle(ex);
        Assert.Equal(1, Count(ex, "e9_sam", 0), "Oathkeeper exiled: no trigger"); Finish(ex);
    }

    /// <summary>400.7 (review, change 1): the creature died, or left and came back, before the exile resolves: a new object, not exiled.</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_ExileNeedsTheSameObject()
    {
        void Died(E9bAblation ab)
        {
            var (eng, oath, h) = Armed(49079, "e9_bear"); eng.TestE9bAblation = ab;
            eng.TestMoveObject(oath, Zone.Graveyard); Assert.Equal(1, eng.State.Stack.Count(), "on the stack");
            eng.TestMoveObject(h, Zone.Graveyard); Settle(eng);
            Assert.True(InGrave(eng, "e9_bear") && !Exiled(eng, "e9_bear"), "the card stays in the graveyard");
            Finish(eng);
        }
        Died(E9bAblation.None);
        B1ProtectionTests.Fails(() => Died(E9bAblation.FollowHost), "ablation: followed into the graveyard");
        var (e2, o2, h2) = Armed(49080, "e9_bear");
        e2.TestMoveObject(o2, Zone.Graveyard); Assert.Equal(1, e2.State.Stack.Count(), "on the stack");
        e2.TestMoveObject(h2, Zone.Exile); e2.TestMoveObject(e2.State.Exile.Single(x => O(e2, x).DefinitionId == "e9_bear"), Zone.Battlefield); Settle(e2);
        Assert.Equal(1, Count(e2, "e9_bear", 0), "left and came back: it stays"); Finish(e2);
    }

    /// <summary>603.10a, 603.3b: both die together: both abilities trigger, in either order. A Samurai card returns and isn't exiled; another creature's
    /// card stays in the graveyard, not exiled.</summary>
    [MtgTest]
    public static void Test_E9b_Oathkeeper_BothDieTogether()
    {
        void Run(string host, bool reverse, E9bAblation ab)
        {
            var (eng, oath, h) = Armed(49081, host); eng.TestE9bAblation = ab;
            int log = eng.Log.Count;
            eng.TestMoveTogether(oath, h);
            Settle(eng, q => q is TriggerOrderRequest);
            var r = eng.Pending as TriggerOrderRequest ?? throw new Exception("the order is asked");
            Assert.Equal(2, r.TriggerIds.Length, "both triggered");
            Ok(eng.SubmitDecision(new TriggerOrderResponse(r.RequestId, r.PlayerIndex, reverse ? r.TriggerIds.Reverse().ToImmutableArray() : r.TriggerIds)));
            Settle(eng);
            bool back = host == "e9_sam";
            Assert.True(Triggers(eng, log) == 2 && !Exiled(eng, host), "nothing is exiled");
            Assert.True(Count(eng, host, 0) == (back ? 1 : 0) && InGrave(eng, host) == !back, "returned only if a Samurai card");
            Finish(eng);
        }
        foreach (bool reverse in new[] { false, true }) { Run("e9_sam", reverse, E9bAblation.None); Run("e9_bear", reverse, E9bAblation.None); }
        B1ProtectionTests.Fails(() => Run("e9_bear", false, E9bAblation.FollowHost), "ablation: followed into the graveyard");
    }

    // ------------------------------------------------------------------------------------------------ Karn's Bastion (row 1)
    /// <summary>Activates the {0} Bastion and stops at the question; null: none was asked.</summary>
    private static ProliferateRequest? AskBastion(GameEngine eng)
    {
        Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, "e9_bastion"), 1));
        Settle(eng, q => q is ProliferateRequest);
        return eng.Pending as ProliferateRequest;
    }
    private static SubmitResult Pro(GameEngine eng, ProliferateRequest r, int[] perms, params int[] players)
        => eng.SubmitDecision(new ProliferateResponse(r.RequestId, r.PlayerIndex, perms.ToImmutableArray(), players.ToImmutableArray()));
    private static GameEngine Bastion(ulong seed, int players, string[] mine, params string[] theirs) => Setup(seed, players, new[] { "e9_bastion" }.Concat(mine).ToArray(), theirs);

    /// <summary>701.34a, 122.1: one more of each kind already there; an opponent's permanent and a player count; what isn't chosen, has no counter or
    /// isn't on the battlefield is left alone; duplicates and strangers are refused (I15).</summary>
    [MtgTest]
    public static void Test_E9b_Proliferate_OneMoreOfEachKind()
    {
        void Run(E9bAblation ab)
        {
            var eng = Bastion(49090, 3, new[] { "e9_bear", "e9_rock", "e9_ogre" }, "e9_golem", "e9_bear");
            eng.TestE9bAblation = ab;
            int bear = One(eng, "e9_bear"), rock = One(eng, "e9_rock"), golem = One(eng, "e9_golem", 1), plain = One(eng, "e9_bear", 1), ogre = One(eng, "e9_ogre");
            eng.TestSetCounters(bear, 2); eng.TestSetCounters(bear, 1, "charge"); eng.TestSetCounters(rock, 3, "charge"); eng.TestSetCounters(golem, 1); eng.TestSetCounters(ogre, 1);
            eng.TestMoveObject(ogre, Zone.Graveyard); Settle(eng);
            eng.TestSetPoison((1, 4), (2, 1));
            var r = AskBastion(eng) ?? throw new Exception("asked");
            Assert.True(r.PlayerIndex == 0 && r.Permanents.ToHashSet().SetEquals(new[] { bear, rock, golem }) && r.Players.SequenceEqual(new[] { 1, 2 }), "everything with a counter, no more");
            foreach (var (p, w) in new[] { (new[] { bear, bear }, new int[0]), (new[] { plain }, new int[0]), (new[] { ogre }, new int[0]), (new int[0], new[] { 1, 1 }), (new int[0], new[] { 0 }) })
                Assert.True(!Pro(eng, r, p, w).Ok, "refused");
            Ok(Pro(eng, r, new[] { bear, golem }, 1)); Settle(eng);
            int N(int id, string k) => NamedCounters.CountOf(O(eng, id), k);
            Assert.Equal((3, 2), (N(bear, "p1p1"), N(bear, "charge")), "one of each kind");
            Assert.Equal((3, 2), (N(rock, "charge"), N(golem, "p1p1")), "not chosen; the opponent's");
            Assert.Equal((5, 1, 0), (eng.State.Players[1].PoisonCounters, eng.State.Players[2].PoisonCounters, eng.State.Players[0].PoisonCounters), "players");
            Finish(eng);
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.OneKindOnly), "ablation: one kind only");
    }

    internal static GameEngine LeaveSetupProliferate()
    {
        var eng = Bastion(49096, 3, new[] { "e9_bear", "e9_ogre" }, "e9_golem");
        foreach (var (id, p) in new[] { ("e9_bear", 0), ("e9_ogre", 0), ("e9_golem", 1) }) eng.TestSetCounters(One(eng, id, p), 1);
        _ = AskBastion(eng) ?? throw new Exception("asked");
        return eng;
    }

    /// <summary>701.34a: choosing nothing is legal; with no counter anywhere nobody is asked. A chooser or another player leaving while asked.</summary>
    [MtgTest]
    public static void Test_E9b_Proliferate_NothingAndLeaving()
    {
        var none = Bastion(49091, 2, new[] { "e9_bear" });
        Assert.True(AskBastion(none) == null && none.State.Stack.IsEmpty, "not asked"); Finish(none);
        var eng = Bastion(49092, 2, new[] { "e9_bear" }); eng.TestSetCounters(One(eng, "e9_bear"), 1);
        int log = eng.Log.Count;
        Ok(Pro(eng, AskBastion(eng)!, Array.Empty<int>())); Settle(eng);
        Assert.True(!eng.Log.Skip(log).Any(e => e is CounterChangedEvent), "nothing chosen"); Finish(eng);
        foreach (int leaver in new[] { 0, 1 })
        {
            var l = Bastion(49093, 3, new[] { "e9_bear" }, "e9_golem");
            l.TestSetCounters(One(l, "e9_bear"), 1); l.TestSetCounters(One(l, "e9_golem", 1), 1); l.TestSetPoison((1, 2));
            Assert.Equal(2, AskBastion(l)!.Permanents.Length, "both");
            l.LeavePlayer(leaver);
            if (leaver == 0) Assert.True(l.Pending is not ProliferateRequest, "the ability left with its controller");
            else Assert.True(l.Pending is ProliferateRequest { Permanents.Length: 1, Players.Length: 0 }, "asked again without the leaver");
            Settle(l); Finish(l);
        }
    }

    /// <summary>704.5a, 704.5c, 704.3: players reaching ten poison together lose together; ten poison and 0 life are found in the same check.</summary>
    [MtgTest]
    public static void Test_E9b_Proliferate_TenPoisonLoses()
    {
        void Run(E9bAblation ab)
        {
            var eng = Bastion(49094, 4, Array.Empty<string>()); eng.TestE9bAblation = ab;
            eng.TestSetPoison((1, 9), (2, 9), (3, 8));
            Ok(Pro(eng, AskBastion(eng)!, Array.Empty<int>(), 1, 2, 3)); Settle(eng);
            Assert.True(!eng.State.Players[1].IsAlive && !eng.State.Players[2].IsAlive && eng.State.Players[3].IsAlive, "ten loses, nine doesn't");
            Finish(eng);
            var both = Bastion(49095, 3, Array.Empty<string>()); both.TestE9bAblation = ab;
            both.TestSetPoison((0, 10), (1, 10)); both.TestSetLife(2, 0);
            Assert.True(both.State.Players.All(p => !p.IsAlive), "all at once: a draw (104.4a)");
        }
        Run(E9bAblation.None);
        B1ProtectionTests.Fails(() => Run(E9bAblation.NoPoisonLoss), "ablation: poison doesn't lose");
    }

    /// <summary>Review, change 7: a planeswalker card and a card with changeling are refused by name, so "defending player" (508.5) and "a Samurai card"
    /// (702.73a) can't be silently wrong.</summary>
    [MtgTest]
    public static void Test_E9b_PlaneswalkerAndChangelingRefusedByName()
    {
        void No(string card, string word)
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + card + "]}").All.Single();
            Assert.True(!d.Supported && (d.UnsupportedReason ?? "").Contains($"'{word}' unknown", StringComparison.Ordinal), $"{word}: {d.Supported} {d.UnsupportedReason}");
        }
        No(Perm("e9_walker", "Planeswalker", ""), "Planeswalker");
        No(Perm("e9_shape", "Creature", "", PT22 + ",\"keywords\":[\"changeling\"]"), "changeling");
        No(Perm("e9_shape", "Creature", "{\"kind\":\"keyword\",\"keyword\":\"changeling\"}", PT22), "changeling");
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
        foreach (var f in ShapeFiles) Mutate(Shape(f), (card, what) => { foreach (var v in what == "whole" ? new[] { "0.36", V } : new[] { V }) Compare(card, v, what); });
        Assert.True(cells > 100, "cells " + cells);
        Assert.True(bad.Count == 0, $"{bad.Count} of {cells}: " + string.Join(" | ", bad.Take(12)));
    }
    // From the review of E9b: a spell's damage, two attacks, an effect that shrinks later, an exiled token, no targets, prevented damage.
    [MtgTest]
    public static void Test_E9b_Michiko_ASpellsDamage()
    {
        var eng = Setup(49201, 3, new[] { "e9_rock", "e9_hard" }, new[] { Mk }, "e9_bolt");
        int n0 = Of(eng, 0).Length, n1 = Of(eng, 1).Length, n2 = Of(eng, 2).Length, life = eng.State.Players[1].Life;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "e9_bolt") is var h && h >= 0 ? h : throw new Exception("no bolt"), 1);
        Settle(eng, q => q is ChooseObjectsRequest);
        Assert.Equal(life - 3, eng.State.Players[1].Life, "hit");
        var ask = eng.Pending as ChooseObjectsRequest ?? throw new Exception("asked");
        Assert.True(ask.PlayerIndex == 0 && Queued(eng, 0) == 1, "the caster chooses, once for 3 damage");
        Ok(eng.SubmitDecision(new ChooseObjectsResponse(ask.RequestId, 0, ImmutableArray.Create(One(eng, "e9_rock"))))); Settle(eng);
        Assert.True(Of(eng, 0).Length == n0 - 1 && Of(eng, 1).Length == n1 && Of(eng, 2).Length == n2 && Count(eng, "e9_rock", 0) == 0, "only that one");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E9b_Auron_TwoAttacks_BothComeBack()
    {
        var (eng, a) = AuronAttacks(49202, (1, new[] { "e9_bear", "e9_ogre" }));
        Settle(eng); TestHelpers.FinishCombat(eng); Settle(eng);
        Assert.True(Exiled(eng, "e9_bear") && Count(eng, "e9_ogre", 1) == 1, "first attack: the 2/2");
        var dar = TestHelpers.SetupAttack(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1)))));
        Settle(eng);
        Assert.True(O(eng, a).PlusOneCounters == 2 && Exiled(eng, "e9_ogre") && Exiled(eng, "e9_bear"), "second attack, power 4: the 3/3 too");
        eng.TestMoveObject(a, Zone.Graveyard); Settle(eng);
        Assert.True(Count(eng, "e9_bear", 1) == 1 && Count(eng, "e9_ogre", 1) == 1, "both back");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_E9b_Auron_ShrinksLater_TheCreatureStaysExiled()
    {
        var (eng, a) = AuronAttacks(49203, (1, new[] { "e9_bear" }));
        Settle(eng);
        Assert.True(Exiled(eng, "e9_bear"), "exiled");
        eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, a, Au, "pump", -3, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(a), CreatedTurn: eng.State.TurnNumber));
        TestHelpers.FinishCombat(eng); Settle(eng);
        Assert.True(Exiled(eng, "e9_bear") && Count(eng, "e9_bear", 1) == 0, "still exiled (ruling 2025-06-06)");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E9b_Auron_AnExiledTokenDoesNotReturn()
    {
        var (eng, a) = AuronAttacks(49204, (1, new[] { "e9_bear" }));
        int bear = One(eng, "e9_bear", 1);
        eng = eng.TestFork(eng.State with { Objects = eng.State.Objects.SetItem(bear, O(eng, bear) with { IsToken = true }) });
        Settle(eng);
        Assert.True(Count(eng, "e9_bear", 1) == 0, "gone");
        eng.TestMoveObject(a, Zone.Graveyard); Settle(eng);
        Assert.Equal(0, Count(eng, "e9_bear", 1), "a token doesn't return (ruling 2025-06-06)");
        FuzzTests.ValidateState(eng);
    }
    [MtgTest]
    public static void Test_E9b_Hammers_NoTargetsAtAll()
    {
        var (eng, _) = HammersAttack(49205, (1, new[] { "e9_bear" }), (2, new[] { "e9_golem" }), (3, new[] { "e9_bear" }));
        int log = eng.Log.Count;
        foreach (int p in new[] { 1, 2, 3 }) Pick(eng, Ask(eng, p));
        Resolve(eng, copies: false);
        Assert.Equal(0, eng.Log.Skip(log).OfType<ObjectTappedEvent>().Count(), "nothing tapped");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E9b_Michiko_NoTriggerForPreventedOrCreatureDamage()
    {
        var eng = Setup(49206, 2, new[] { Mk, "e9_shield" }, new[] { "e9_ping" }, "e9_bear");
        int life = eng.State.Players[0].Life;
        Cast(eng, "e9_bear"); Settle(eng, q => q is ChooseObjectsRequest);
        Assert.Equal(life, eng.State.Players[0].Life, "prevented"); Assert.Equal(0, Queued(eng, 0), "no damage, no trigger");
        Finish(eng);
        eng = Setup(49207, 2, new[] { Mk, "e9_ogre" }, new[] { "e9_bear" });
        int at = One(eng, "e9_bear", 1), bl = One(eng, "e9_ogre");
        var dar = TestHelpers.SetupAttack(eng, 1);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1, ImmutableArray.Create(new AttackAssignment(at, 0)))));
        TestHelpers.FinishCombat(eng, _ => ImmutableArray.Create(new BlockAssignment(bl, at))); Settle(eng);
        Assert.True(InGrave(eng, "e9_bear", 1), "blocked and killed"); Assert.Equal(0, Queued(eng, 0), "damage to a creature isn't damage to you");
        Finish(eng);
    }

    /// <summary>A shape file's card and every one-step change of its abilities, with what was changed ("whole": nothing).</summary>
    internal static void Mutate(string file, Action<string, string> compare)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(file)!["cards"]![0]!;
        compare(root.ToJsonString(), "whole");
        void Walk(System.Text.Json.Nodes.JsonNode n)
        {
            if (n is System.Text.Json.Nodes.JsonObject ob)
                foreach (var k in ob.Select(x => x.Key).ToList())
                {
                    var was = ob[k]!; int at = ob.Select(x => x.Key).ToList().IndexOf(k);
                    ob.Remove(k); compare(root.ToJsonString(), $"without {k} ({was.ToJsonString()})");
                    foreach (var alt in Alts(was)) { ob[k] = alt.DeepClone(); compare(root.ToJsonString(), $"{k} {was.ToJsonString()} -> {alt.ToJsonString()}"); ob.Remove(k); }
                    ob.Insert(at, k, was); Walk(was);
                }
            else if (n is System.Text.Json.Nodes.JsonArray ar)
                for (int i = 0; i < ar.Count; i++)
                {
                    if (ar[i] is System.Text.Json.Nodes.JsonObject el && (string?)el["kind"] == "replacement") continue; // the manifest describes replacements outside the oracle's reach
                    var was = ar[i]!; ar.RemoveAt(i); compare(root.ToJsonString(), $"without element {i} ({was.ToJsonString()})");
                    ar.Insert(i, was); ar.Insert(i, was.DeepClone()); compare(root.ToJsonString(), $"element {i} twice"); ar.RemoveAt(i); Walk(ar[i]!);
                }
        }
        Walk(root["abilities"]!);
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
