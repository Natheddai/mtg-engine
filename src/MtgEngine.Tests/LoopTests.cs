// D126 (733.2; ruling ENGINE-2026-12-31-repeat-a-loop): a loop done once by hand and then proposed N times.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using Abl = MtgEngine.GameEngine.LoopAblation;

namespace MtgEngine.Tests;

/// <summary>The cards are made up, since almost no supported card makes a real loop yet. Every scenario ends with a valid state and an equal replay (<see cref="End"/>).</summary>
public static class LoopTests
{
    private const string You = "\"target\":{\"of\":\"player\",\"controller\":\"you\"}", Self = "\"target\":{\"self\":true}";
    private static string Card(string id, string types, string rest) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + rest + "}";
    private static string Body(string id, params string[] abilities) => Sized(id, 1, 9, "", abilities);
    private static string Sized(string id, int p, int t, string more, params string[] abilities) => Card(id, "\"Creature\"", ",\"power\":" + p + ",\"toughness\":" + t + more + ",\"abilities\":[" + string.Join(",", abilities) + "]");
    private static string Act(string costs, string effects) => "{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[" + effects + "]}";
    private static string Mana(string m) => "{\"cost\":\"mana\",\"amount\":\"" + m + "\"}";
    private static string When(string on, string source, string effects, string more = "") => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":" + source + "},\"effects\":[" + effects + "]" + more + "}";
    private static string Instead(string does) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeGain\",\"scope\":\"you\"},\"instead\":{" + does + "},\"duration\":\"indefinite\"}";
    private static string Gain(int n = 1) => "{\"node\":\"gainLife\",\"amount\":" + n + "," + You + "}";
    private static string Pump(int p, int t) => "{\"node\":\"pump\",\"power\":" + p + ",\"toughness\":" + t + ",\"duration\":\"untilEndOfTurn\"," + Self + "}";
    private const string Goblin = "{\"node\":\"createToken\",\"name\":\"Goblin\",\"types\":[\"Creature\"],\"subtypes\":[\"Goblin\"],\"colors\":[\"R\"],\"power\":1,\"toughness\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}";
    private const string Counter = "{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":{\"kind\":\"fixed\",\"n\":1},\"target\":{\"self\":true}}";
    /// <summary>Gains 1 life for each creature that enters, and rolls a die as well once you control this many.</summary>
    private static string Gambler(int from) => Body("lp_gambler" + from, When("entersBattlefield", "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", Gain() + ",{\"node\":\"rollDice\",\"sides\":6," + You
        + ",\"if\":{\"condition\":\"compare\",\"left\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},\"op\":\"atLeast\",\"right\":" + from + "}}"));
    private static string Give(string sub) => "{\"cost\":\"sacrifice\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"" + sub + "\"]}}";
    internal static readonly string[] Made =
    {
        Body("lp_well", Act(Mana("{0}"), Gain())), Body("lp_echo", When("gainsLife", "{\"controller\":\"you\",\"of\":\"any\"}", Counter)),
        Sized("lp_wall", 0, 2, "", Act("{\"cost\":\"payLife\",\"amount\":1}", Pump(1, 1))), Sized("lp_hellion", 4, 4, "", Act(Mana("{0}"), Pump(1, -1))), Body("lp_pump", Act(Mana("{1}"), Pump(1, 0))),
        Body("lp_maker", Act(Mana("{0}"), Goblin)), Body("lp_forge", Act(Mana("{0}") + "," + Give("Goblin"), Goblin)),
        Body("lp_horde", When("entersBattlefield", "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", Gain(), ",\"interveningIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Creature\"]},\"atLeast\":10}")),
        Sized("lp_bird", 1, 1, ",\"subtypes\":[\"Bird\"]"),
        Body("lp_altar", Act(Give("Bird"), Gain()), When("dies", "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Bird\"],\"other\":true}", "{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}}")),
        Body("lp_pit", Act(Give("Goblin"), Gain())), Gambler(6), Gambler(7),
        Body("lp_tome", Act(Mana("{0}"), "{\"node\":\"draw\",\"count\":1," + You + "}")),
        Body("lp_drain", Act(Mana("{0}"), "{\"node\":\"loseLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"opponent\",\"mode\":\"each\"}}")),
        Card("lp_ring", "\"Artifact\"", ",\"abilities\":[" + Act("{\"cost\":\"tap\"}", "{\"node\":\"addMana\",\"color\":\"C\",\"amount\":1," + You + "}") + "]"),
        Body("lp_boon", Instead("\"node\":\"gainLife\",\"mode\":\"double\"")), Body("lp_five", Instead("\"node\":\"gainLife\",\"amount\":5")),
        Body("lp_cycler", When("gainsLife", "{\"controller\":\"you\",\"of\":\"any\"}", "{\"node\":\"draw\",\"count\":1," + You + "},{\"node\":\"discard\",\"count\":1," + You + "}")),
        Body("lp_aim", Act(Mana("{0}"), "{\"node\":\"pump\",\"power\":1,\"toughness\":0,\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}")),
        Body("lp_mint", Act(Mana("{1}"), "{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":2," + You + "}")), Body("lp_vent", Act(Mana("{0}"), "{\"node\":\"addMana\",\"color\":\"C\",\"amount\":1," + You + "}")),
        Body("lp_seer", When("gainsLife", "{\"controller\":\"you\",\"of\":\"any\"}", "{\"node\":\"scry\",\"count\":1," + You + "}")),
        Body("lp_may", When("entersBattlefield", "{\"controller\":\"opponent\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", "{\"optional\":true," + Gain()[1..])),
        Card("lp_zap", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in B1ProtectionTests.Db().All) all.TryAdd(d.Id, d);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.48\",\"cards\":[" + string.Join(",", Made) + "]}").All) { if (!d.Supported) { Console.WriteLine("UNSUPPORTED " + d.Id + ": " + d.UnsupportedReason); continue; } all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ by hand and by proposal
    private static GameEngine Board(params string[] mine) => BoardOf(4, mine.Select(id => (0, id)).ToArray());
    private static GameEngine BoardOf(int players, params (int, string)[] perms)
    {
        var e = BoardOn(Db(), 71, new int[players], perms, new[] { "lp_zap", "lp_bird" }); ActivatedAbilityTests.NextMain(e, 0); return e; // nobody is summoning sick
    }
    private static string Treasure => Db().All.First(d => d.Name == "Treasure").Id;
    private static PriorityActionRequest Prio(GameEngine eng) => (PriorityActionRequest)eng.Pending!;
    private static void Pass(GameEngine eng) => Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, Prio(eng).PlayerIndex, PriorityActionType.Pass)));
    /// <summary>Uses an ability; the questions on the way get the first option or what is suggested.</summary>
    private static void Use(GameEngine eng, string id, int ability = 0) { Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, Prio(eng).PlayerIndex, PriorityActionType.ActivateAbility, One(eng, id, 0), ability))); Pay(eng); }
    private static void Pay(GameEngine eng)
    {
        while (eng.Pending is not PriorityActionRequest && !eng.State.IsGameOver)
            Ok(eng.SubmitDecision(eng.Pending switch
            {
                AbilityCostChoiceRequest q => new AbilityCostChoiceResponse(q.RequestId, q.PlayerIndex, _last ? q.Options.Length - 1 : 0), AbilityManaPaymentRequest q => new AbilityManaPaymentResponse(q.RequestId, q.PlayerIndex, 0),
                ManaSourcesRequest q => new ManaSourcesResponse(q.RequestId, q.PlayerIndex, q.Suggested), ManaPaymentRequest q => new ManaPaymentResponse(q.RequestId, q.PlayerIndex, null),
                DiscardRequest q => new DiscardResponse(q.RequestId, q.PlayerIndex, q.HandCardIds.TakeLast(q.CountToDiscard).ToImmutableArray()), TriggerOrderRequest q => new TriggerOrderResponse(q.RequestId, q.PlayerIndex, q.TriggerIds.Reverse().ToImmutableArray()),
                ReplacementOrderRequest q => new ReplacementOrderResponse(q.RequestId, q.PlayerIndex, q.CandidateReplacementIds.Reverse().ToImmutableArray()), AbilityTargetsRequest q => new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(q.Options[^1].Type, q.Options[^1].Id))), ScryRequest q => new ScryResponse(q.RequestId, q.PlayerIndex, q.Cards, ImmutableArray<int>.Empty), OptionalEffectRequest q => new OptionalEffectResponse(q.RequestId, q.PlayerIndex, true),
                var q => throw new Exception("unexpected " + q?.GetType().Name),
            }));
    }
    private static void Settle(GameEngine eng) { while (!eng.State.IsGameOver && !(eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest { PlayerIndex: 0 })) { if (eng.Pending is PriorityActionRequest) Pass(eng); else Pay(eng); } }
    private static Action<GameEngine> Once(string id, int ability = 0) => e => { Use(e, id, ability); Settle(e); };

    private static LoopOption Loop(GameEngine eng, bool whole = false)
    {
        string before = GameSerialization.SnapshotToJson(eng.State); int log = eng.Log.Count; var q = eng.Pending;
        var all = eng.Seat(0).PreviewLoop();
        Assert.True(eng.Log.Count == log && ReferenceEquals(q, eng.Pending) && GameSerialization.SnapshotToJson(eng.State) == before, "I24: a preview changes nothing");
        Assert.True(all.Loops.Length > 0, all.WhyNone ?? ""); return whole ? all.Loops.Where(l => l.WhyNot == null).MinBy(l => l.Loop)! : all.Loops[0]; // whole: all that was done, not only its last part
    }
    private static SubmitResult Propose(GameEngine eng, int loop, int times) => eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ProposeLoop) { Loop = loop, Times = times });
    private static LoopEndedEvent Last(GameEngine eng) => eng.Log.OfType<LoopEndedEvent>().Last();
    /// <summary>Proposes what was just done; every player accepts but those named in <paramref name="stops"/> (player, round, and which of their places).</summary>
    private static LoopEndedEvent Repeat(GameEngine eng, int times, params (int Player, int Round, int Which)[] stops)
    {
        var o = Loop(eng, whole: true) ?? Loop(eng); Assert.True(o.WhyNot == null, o.WhyNot ?? ""); Ok(Propose(eng, o.Loop, times));
        while (eng.Pending is LoopAnswerRequest q)
        {
            var s = stops.FirstOrDefault(x => x.Player == q.PlayerIndex);
            Ok(eng.SubmitDecision(s.Round == 0 ? new LoopAnswerResponse(q.RequestId, q.PlayerIndex) : new LoopAnswerResponse(q.RequestId, q.PlayerIndex, s.Round, q.Places[s.Which].Place)));
        }
        return Last(eng);
    }
    private static void End(GameEngine eng)
    {
        FuzzTests.ValidateState(eng); var r = eng.VerifyReplay(); Assert.True(r.Equal, r.FirstDifference ?? "replay");
        string json = GameSerialization.LogToJson(eng.Log); Assert.Equal(json, GameSerialization.LogToJson(GameSerialization.LogFromJson(json)), "the log reads back as it was written");
    }

    /// <summary>The log without the proposal, its answers and its end, and without what only counts (positions, request numbers), and a pass without what else was on offer.</summary>
    private static List<string> Bare(GameEngine eng)
    {
        var res = new List<string>(); int cut = eng.Log.ToList().FindIndex(e => e is LoopProposedEvent), gone = 0;
        foreach (var e in eng.Log)
        {
            if (e is LoopProposedEvent or LoopEndedEvent or DecisionLoggedEvent { Request: LoopAnswerRequest } or DecisionLoggedEvent { Response: PriorityActionResponse { Action: PriorityActionType.ProposeLoop } }) { gone++; continue; }
            var j = JsonNode.Parse(GameSerialization.LogToJson(new[] { e is DecisionLoggedEvent d && d.Response is not PriorityActionResponse { Action: PriorityActionType.Pass } ? GameEngine.Compact(d) : e }))!; Strip(j, e is DecisionLoggedEvent { Response: PriorityActionResponse { Action: PriorityActionType.Pass } }, cut, gone);
            res.Add(j.ToJsonString());
        }
        return res;
    }
    private static void Strip(JsonNode? n, bool pass, int cut, int gone)
    {
        if (n is JsonArray a) foreach (var x in a) Strip(x, pass, cut, gone);
        if (n is not JsonObject o) return;
        foreach (var k in o.Select(x => x.Key).ToList())
            if (k.ToLowerInvariant() is "seq" or "targeteventseq" or "requestid" or "byloop" or "timestamp" or "createdseq" or "causeseq" or "triggeringeventseq" or "eventseq" || pass && k.ToLowerInvariant() is "available" or "canplaysorceryspeed") o.Remove(k); else Strip(o[k], pass, cut, gone);
    }

    /// <summary>50 rounds by hand and 50 by proposal: the same view for every seat and the same log.</summary>
    private static GameEngine AsByHand(Action<GameEngine> once, params string[] mine) => AsByHand(50, once, mine);
    private static GameEngine AsByHand(int rounds, Action<GameEngine> once, params string[] mine)
    {
        GameEngine hand = Board(mine), loop = Board(mine);
        foreach (var e in new[] { hand, loop }) { if (mine.Contains("lp_forge")) { for (int i = 0; i < 4; i++) { Use(e, i < 2 ? "lp_maker" : "lp_forge"); Settle(e); } } if (mine.Contains("lp_mint")) { TokenBench.Make(e, Treasure, 1); PassTo(e, 0); } ActivatedAbilityTests.NextMain(e, 0); }
        for (int i = 0; i <= rounds; i++) once(hand);
        once(loop); var end = Repeat(loop, rounds); Assert.Equal(rounds, end.Rounds, end.Reason);
        List<string> a = Bare(hand), b = Bare(loop);
        for (int i = 0; i < Math.Min(a.Count, b.Count); i++) if (a[i] != b[i]) { int at = a[i].Zip(b[i]).TakeWhile(x => x.First == x.Second).Count(), from = Math.Max(0, at - 80); throw new Exception($"log entry {i}: by hand ...{a[i][from..Math.Min(a[i].Length, at + 120)]}..., by proposal ...{b[i][from..Math.Min(b[i].Length, at + 120)]}..."); }
        Assert.Equal(a.Count, b.Count, "as many events");
        for (int s = 0; s < 4; s++) Assert.Equal(System.Text.Json.JsonSerializer.Serialize(hand.ViewFor(s)), System.Text.Json.JsonSerializer.Serialize(loop.ViewFor(s)), $"seat {s}'s view");
        End(loop); return loop;
    }

    [MtgTest] public static void Test_Loop_AsByHand_TriggerAndPump() { AsByHand(Once("lp_well"), "lp_well", "lp_echo"); AsByHand(Once("lp_pump"), Enumerable.Repeat("lp_ring", 51).Append("lp_pump").ToArray()); }
    /// <summary>A token given up and one made each round, of several: the next one like it; and one made and given up in the same round: that one, not the one of the first round.</summary>
    [MtgTest] public static void Test_Loop_AsByHand_TokenEachRound()
    {
        AsByHand(Once("lp_forge"), "lp_maker", "lp_forge");
        AsByHand(e => { Use(e, "lp_maker"); Settle(e); _last = true; try { Use(e, "lp_forge"); } finally { _last = false; } Settle(e); }, "lp_maker", "lp_forge");
    }
    private static bool _last; // which option a cost takes
    /// <summary>The questions on the way, each answered the same: the order of two like triggers (603.3b) and of two effects on one life gain (616.1: 1 becomes 5 and then 10), a target, and a card drawn and then discarded.</summary>
    [MtgTest] public static void Test_Loop_AsByHand_Questions()
    {
        AsByHand(Once("lp_well"), "lp_well", "lp_echo", "lp_echo"); var eng = AsByHand(Once("lp_well"), "lp_well", "lp_boon", "lp_five"); Assert.True(eng.Log.Any(e => e is DecisionLoggedEvent { Request: ReplacementOrderRequest, ByLoop: true }), "setup: an order was asked");
        Assert.True(eng.Log.OfType<LifeChangedEvent>().Last().NewLife > 51 * 5, "ten at a time"); eng = AsByHand(20, Once("lp_well"), "lp_well", "lp_cycler"); Assert.True(eng.Log.Any(e => e is DecisionLoggedEvent { Request: DiscardRequest, ByLoop: true }), "setup: a discard was asked");
        eng = AsByHand(Once("lp_aim"), "lp_aim", "lp_echo"); Assert.True(eng.Log.Any(e => e is DecisionLoggedEvent { Request: AbilityTargetsRequest, ByLoop: true }), "setup: a target was asked");
    }
    /// <summary>400.7: a creature that dies, comes back to the hand and is cast again is a new object each time.</summary>
    [MtgTest] public static void Test_Loop_AsByHand_ReturnsAsNewObject()
        => AsByHand(e => { Use(e, "lp_altar"); Settle(e); TestHelpers.Cast(e, 0, e.State.Players[0].Hand.Where(x => O(e, x).DefinitionId == "lp_bird").Max()); Settle(e); }, "lp_altar", "lp_bird");
    /// <summary>Each round gives up a Treasure and makes two; and mana that nothing uses stays in the pool, so there is more of it each round.</summary>
    [MtgTest] public static void Test_Loop_AsByHand_TreasuresAndMana() { AsByHand(Once("lp_mint"), "lp_mint"); AsByHand(Once("lp_vent"), "lp_vent"); }

    // ------------------------------------------------------------------ the preview
    [MtgTest] public static void Test_Loop_Preview()
    {
        var eng = Board("lp_well", "lp_echo"); Assert.True(eng.Seat(0).PreviewLoop().WhyNone != null, "nothing done yet"); Once("lp_well")(eng);
        var o = Loop(eng);
        Assert.Equal("lp_well: {0}: You gain 1 life.|lp_echo's triggered ability goes on the stack.", string.Join("|", o.Steps)); Assert.True(o.Steady && o.WhyNot == null);
        Assert.Equal("0: 1 life, lp_echo +1 counters 1/1", string.Join("; ", o.PerRound.Select(c => $"{c.Seat}: {c.Life} life, " + string.Join(", ", c.Permanents.Select(p => $"{p.Name} +{p.Counters} counters {p.Power}/{p.Toughness}")))));
        Assert.True(eng.Seat(1).PreviewLoop().WhyNone != null, "only who has priority");
        Once("lp_well")(eng); Once("lp_well")(eng); Assert.Equal(1, eng.Seat(0).PreviewLoop().Loops.Length, "three times the same is the same loop");
        ActivatedAbilityTests.NextMain(eng, 0); Assert.True(eng.Seat(0).PreviewLoop().WhyNone != null, "another step, nothing done yet");
        eng = Board("lp_tome"); Once("lp_tome")(eng); o = Loop(eng); Assert.True(o.WhyNot == null && o.PerRound.Single() is { CardsDrawn: 1, Seat: 0 }, "a draw is told as a number"); End(eng);
    }

    /// <summary>733.2a: what can't be foretold isn't offered, with the reason; nor is a round in which somebody else chooses.</summary>
    [MtgTest] public static void Test_Loop_NotOffered()
    {
        foreach (var (who, id, why) in new[] { (0, "lp_seer", "library"), (1, "lp_may", "makes a choice") })
        {
            var eng = BoardOf(4, (0, "lp_well"), (0, "lp_maker"), (who, id)); Once(who == 0 ? "lp_well" : "lp_maker")(eng); var o = Loop(eng); Assert.True(o.WhyNot?.Contains(why) == true, id + ": " + o.WhyNot);
            var no = Propose(eng, o.Loop, 5); Assert.True(!no.Ok && no.Rejection!.Reason == o.WhyNot, "refused with the reason (I15)"); End(eng);
        }
        var e = Board("lp_well"); Once("lp_well")(e); var w = Loop(e);
        foreach (int times in new[] { 0, -1, GameEngine.MaxLoopTimes + 1 }) Assert.True(!Propose(e, w.Loop, times).Ok, $"{times} times");
        Assert.True(!Propose(e, w.Loop + 1, 5).Ok && !Propose(e, 0, 5).Ok, "not a round"); Assert.True(!Prio(e).Available.Any(a => a.Type == PriorityActionType.ProposeLoop), "never on offer, so no bot picks it");
        var two = Board("lp_hellion"); foreach (int _ in new int[2]) Once("lp_hellion")(two); var h = Loop(two); Assert.True(h is { WhyNot: null, Most: 2 }, "it dies of the second more: " + h); 
    }

    /// <summary>733.2a: with mana for two more, two are allowed and three aren't; the option says so beforehand.</summary>
    [MtgTest] public static void Test_Loop_OnlyTwoMore()
    {
        foreach (int more in new[] { 1, 2 })
        {
            var eng = Board(Enumerable.Repeat("lp_ring", more + 1).Append("lp_pump").ToArray()); Once("lp_pump")(eng); var o = Loop(eng);
            Assert.True(o.WhyNot == null && o.Most == more && o.MostWhy!.StartsWith($"It can be done only {(more == 1 ? "once" : "twice")} more: "), o.ToString());
            var no = Propose(eng, o.Loop, more + 1); Assert.True(!no.Ok && no.Rejection!.Reason == o.MostWhy, "one too many"); var end = Repeat(eng, more); Assert.Equal(more, end.Rounds, end.Reason); End(eng);
        }
        var any = Board("lp_well"); Once("lp_well")(any); Assert.True(Loop(any) is { Most: null, MostWhy: null }, "no limit");
    }

    /// <summary>733.2a: the trigger rolls a die once you control six (or seven) creatures; there are three after the round by hand. The run ends in the round that rolls, and what came before stands.</summary>
    [MtgTest] public static void Test_Loop_ChanceThatStartsLater()
    {
        var eng = Board("lp_maker", "lp_gambler6"); Once("lp_maker")(eng); var o = Loop(eng); Assert.True(o is { WhyNot: null, Most: 2 } && o.MostWhy!.EndsWith("A die is rolled in it."), o.ToString());
        eng = Board("lp_maker", "lp_gambler7"); Once("lp_maker")(eng); var end = Repeat(eng, 20);
        Assert.True(end.Rounds == 3 && end.Reason == "A die is rolled in it.", end.ToString()); Assert.Equal(1, eng.Log.Count(e => e is DiceRolledEvent), "one roll"); Assert.Equal(7, eng.State.Battlefield.Count(i => O(eng, i).ControllerIndex == 0), "seven creatures"); End(eng);
    }

    /// <summary>"One just like it": an untapped Goblin is given up each round, never a tapped one; with only tapped ones left the run ends.</summary>
    [MtgTest] public static void Test_Loop_LikeIsUntappedToo()
    {
        var eng = Board("lp_maker", "lp_pit"); foreach (int _ in new int[6]) { Use(eng, "lp_maker"); Settle(eng); } ActivatedAbilityTests.NextMain(eng, 0);
        var goblins = eng.State.Battlefield.Where(i => O(eng, i).IsToken).ToList(); Assert.Equal(6, goblins.Count); foreach (int id in goblins.Take(2)) eng.TestFact(new ObjectTappedEvent(0, id, true)); PassTo(eng, 0);
        _last = true; try { Use(eng, "lp_pit"); } finally { _last = false; } Settle(eng); var end = Repeat(eng, 5); Assert.Equal(3, end.Rounds, end.Reason);
        Assert.Equal(string.Join(",", goblins.Take(2)), string.Join(",", eng.State.Battlefield.Where(i => O(eng, i).IsToken)), "the two tapped ones stay"); End(eng);
    }

    // ------------------------------------------------------------------ opponents (733.2b-c)
    /// <summary>An opponent stops the loop in the first, a middle and the last round, with the trigger on the stack: everything before happened, nothing after; they can't pass; what they cast resolves first.</summary>
    [MtgTest] public static void Test_Loop_Interrupt()
    {
        foreach (int round in new[] { 1, 37, 50 })
        {
            var eng = Board("lp_well", "lp_echo"); Put(eng, 2, "lp_zap", Zone.Hand); Settle(eng); Once("lp_well")(eng);
            int life = eng.State.Players[0].Life, echo = One(eng, "lp_echo", 0);
            var o = Loop(eng); Ok(Propose(eng, o.Loop, 50));
            var first = (LoopAnswerRequest)eng.Pending!; Assert.True(first is { PlayerIndex: 1, Proposer: 0, Times: 50, End: null } && first.Steps.SequenceEqual(o.Steps), "733.2b: in turn order after the proposer");
            Assert.Equal("lp_well's ability is on the stack.|lp_echo's triggered ability is on the stack.", string.Join("|", first.Places.Select(p => p.Text)));
            Ok(eng.SubmitDecision(new LoopAnswerResponse(first.RequestId, 1)));
            var q = (LoopAnswerRequest)eng.Pending!; Assert.Equal(2, q.PlayerIndex);
            Assert.True(!eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 2, 51, q.Places[0].Place)).Ok && !eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 2, 3, first.Places[0].Place)).Ok && !eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 2, 3)).Ok, "no such place");
            Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 2, round, q.Places[1].Place)));
            var later = (LoopAnswerRequest)eng.Pending!; Assert.True(later.End is { Player: 2 } e0 && e0.Round == round, "the next player sees the new end"); Ok(eng.SubmitDecision(new LoopAnswerResponse(later.RequestId, 3)));
            Assert.True(Last(eng) is { StoppedBy: 2 } end && end.Rounds == round - 1, Last(eng).ToString());
            Assert.Equal(life + round, eng.State.Players[0].Life, "the life of that round is gained, its trigger still on the stack"); Assert.Equal(round, O(eng, echo).PlusOneCounters); Assert.Equal(1, eng.State.Stack.Length);
            Assert.True(Prio(eng) is { PlayerIndex: 2, MustAct: true }); var pass = eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 2, PriorityActionType.Pass)); Assert.True(!pass.Ok && pass.Rejection!.Reason.Contains("733.2c"), "no pass");
            var ahead = eng.Seat(2).Imagine(new Guess(eng.Cards, 1, default)).Game!; Assert.True(ahead.Pending is PriorityActionRequest { MustAct: true } aq && !ahead.Submit(new PriorityActionResponse(aq.RequestId, 2, PriorityActionType.Pass)).Ok, "nor in an imagined game (D128)");
            // A cast that is taken back changes nothing: still no pass.
            int zap = eng.State.Players[2].Hand.First(x => O(eng, x).DefinitionId == "lp_zap");
            Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 2, PriorityActionType.CastSpell, zap))); Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 2))); Assert.True(Prio(eng).MustAct, "733.2c still holds");
            TestHelpers.Cast(eng, 2, zap, echo); Assert.True(!Prio(eng).MustAct, "they did something"); Settle(eng);
            Assert.True(!OnBf(eng, echo) && eng.State.Players[0].Life == life + round, "the instant resolves before the trigger it answers"); End(eng);
        }
    }

    /// <summary>Two opponents shorten it: the later one in turn order only to an earlier place, and that one counts. One with nothing to do there may pass.</summary>
    [MtgTest] public static void Test_Loop_TwoShorten()
    {
        var eng = Board("lp_well", "lp_echo"); Put(eng, 3, "lp_zap", Zone.Hand); Settle(eng); Once("lp_well")(eng); Ok(Propose(eng, Loop(eng).Loop, 50));
        var q = (LoopAnswerRequest)eng.Pending!; Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 1, 20, q.Places[0].Place)));
        q = (LoopAnswerRequest)eng.Pending!; Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 2)));
        q = (LoopAnswerRequest)eng.Pending!; Assert.True(!eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 3, 20, q.Places[0].Place)).Ok, "round 20 is over for them: player 1's place there comes first");
        Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, 3, 19, q.Places[1].Place)));
        Assert.True(Last(eng) is { StoppedBy: 3, Rounds: 18 } && Prio(eng) is { PlayerIndex: 3, MustAct: true }, Last(eng).ToString()); End(eng);
        eng = BoardOf(2, (0, "lp_well")); foreach (int x in eng.State.Players[1].Hand.ToArray()) eng.TestMoveObject(x, Zone.Graveyard); PassTo(eng, 0); Once("lp_well")(eng);
        Assert.Equal(4, Repeat(eng, 9, (1, 5, 0)).Rounds); Assert.True(Prio(eng) is { PlayerIndex: 1, MustAct: false }, "nothing else to do"); Pass(eng); End(eng);
    }

    // ------------------------------------------------------------------ it stops by itself
    [MtgTest] public static void Test_Loop_StopsByItself()
    {
        // Mana runs out: nine more.
        var eng = Board(Enumerable.Repeat("lp_ring", 10).Append("lp_pump").ToArray()); Once("lp_pump")(eng); var end = Repeat(eng, 50); Assert.Equal(9, end.Rounds, end.Reason); Assert.True(Prio(eng).PlayerIndex == 0, "the proposer goes on"); End(eng);
        // A trigger that starts at ten creatures: lp_horde and lp_maker are two; the eighth Goblin sets it off, in round 7 after the one by hand.
        eng = Board("lp_maker", "lp_horde"); Once("lp_maker")(eng); end = Repeat(eng, 50); Assert.Equal(6, end.Rounds, end.Reason); Assert.Equal(1, eng.State.Stack.Length, "its trigger is on the stack, and the proposer is asked"); Assert.Equal(10, eng.State.Battlefield.Count(i => O(eng, i).ControllerIndex == 0), "ten creatures"); End(eng);
        // It dies of its own loop: 4/4, and +1/-1 each time.
        eng = Board("lp_hellion"); eng.TestSetCounters(One(eng, "lp_hellion", 0), 4); PassTo(eng, 0); Once("lp_hellion")(eng); end = Repeat(eng, 50); Assert.Equal(7, end.Rounds, end.Reason); Assert.Equal(0, All(eng, "lp_hellion", 0).Count); End(eng);
        // A player dies in round 20 of 50 (704.5a); the game goes on for the others.
        eng = Board("lp_drain"); eng.TestSetLife(1, 21); eng.TestSetLife(2, 400); eng.TestSetLife(3, 400); PassTo(eng, 0); Once("lp_drain")(eng); end = Repeat(eng, 50); Assert.True(end.Rounds is 19 or 20, end.ToString()); Assert.True(end.Reason.Contains("left the game"), end.Reason);
        Assert.True(!eng.State.Players[1].IsAlive && eng.State.Players[2].Life == 379, "20 more, and no further"); End(eng);
        // The library runs out (704.5b): the proposer draws, and has lost.
        eng = BoardOf(2, (0, "lp_tome")); int cards = eng.State.Players[0].Library.Length; Once("lp_tome")(eng); end = Repeat(eng, 500); Assert.Equal(cards - 1, end.Rounds, end.Reason); Assert.True(eng.State.IsGameOver && eng.State.Winner == 1, "a draw from an empty library loses"); Assert.True(eng.VerifyReplay().Equal);
        // Paying life stops before it can't be paid, or at the loss.
        eng = Board("lp_wall"); Once("lp_wall")(eng); int life = eng.State.Players[0].Life; end = Repeat(eng, 5); Assert.Equal(5, end.Rounds); Assert.Equal(life - 5, eng.State.Players[0].Life); Assert.True(eng.Seat(0).PreviewLoop().Loops[0].WhyNot == null, "and again from there"); Assert.Equal(6, Repeat(eng, 6).Rounds, "a loop can follow a loop"); End(eng);
    }

    /// <summary>A player who leaves while the loop is proposed: it is off, and the proposer has priority again.</summary>
    /// <summary>For the leave test: player 1 is asked about a proposed loop.</summary>
    internal static GameEngine LeaveSetup() { var eng = Board("lp_well", "lp_echo"); Once("lp_well")(eng); Ok(Propose(eng, Loop(eng).Loop, 5)); return eng; }

    [MtgTest] public static void Test_Loop_LeaveWhileAsked()
    {
        foreach (int who in new[] { 1, 2, 0 })
        {
            var eng = Board("lp_well", "lp_echo"); Once("lp_well")(eng); Ok(Propose(eng, Loop(eng).Loop, 50)); int life = eng.State.Players[0].Life;
            Assert.True(!eng.PreviewCombatFor(1, new CombatProposal(0, default, default, default)).Legal, "no preview in between");
            eng.LeavePlayer(who); Assert.True(Last(eng).Rounds == 0 && eng.Pending is PriorityActionRequest && (who == 0 || eng.Pending.PlayerIndex == 0) && eng.State.Players[0].Life == life, $"p{who}: {eng.Pending}"); End(eng);
        }
    }

    /// <summary>The proposal, the preview and the places are the same whatever the others hold, and whatever is in the libraries.</summary>
    [MtgTest] public static void Test_Loop_NothingHidden()
    {
        string Told(GameEngine eng) { var o = Loop(eng); Ok(Propose(eng, o.Loop, 7)); string s = System.Text.Json.JsonSerializer.Serialize(o); while (eng.Pending is LoopAnswerRequest q) { s += System.Text.Json.JsonSerializer.Serialize(q); Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, q.PlayerIndex))); } return s; }
        foreach (var mine in new[] { new[] { "lp_well", "lp_echo" }, new[] { "lp_tome", "lp_echo" } })
        {
            var a = Board(mine); Once(mine[0])(a); var b = a.TestFork(Swapped(a.State)); Assert.Equal(Told(a), Told(b), string.Join(",", mine));
        }
        static GameState Swapped(GameState s)
        {
            var objs = s.Objects.ToBuilder();
            foreach (var (id, o) in s.Objects) if (o.Zone == Zone.Library || o.Zone == Zone.Hand && o.OwnerIndex != 0) objs[id] = o with { DefinitionId = o.DefinitionId == "lp_zap" ? "grizzly" : "lp_zap" };
            return s with { Objects = objs.ToImmutable() };
        }
    }

    /// <summary>One of ten alike: each round uses the next Treasure and leaves alone the land that the player didn't use, though the engine's own plan would tap the land first.</summary>
    [MtgTest] public static void Test_Loop_LikeObjects()
    {
        var eng = Board("lp_pump", "plateau"); string treasure = Treasure; TokenBench.Make(eng, treasure, 10); PassTo(eng, 0); int land = One(eng, "plateau", 0);
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "lp_pump", 0)))); var q = (ManaSourcesRequest)eng.Pending!;
        int fifth = All(eng, treasure, 0)[4]; Assert.True(q.Suggested.Any(i => q.Options[i].ObjectId == land), "setup: the plan is the land");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, ImmutableArray.Create(q.Options.ToList().FindIndex(o => o.ObjectId == fifth))))); Pay(eng); Settle(eng); Assert.Equal(9, All(eng, treasure, 0).Count);
        var end = Repeat(eng, 50); Assert.Equal(9, end.Rounds, end.Reason); Assert.True(!O(eng, land).Tapped && All(eng, treasure, 0).Count == 0, "all ten Treasures, and the land is kept"); End(eng);
    }

    /// <summary>Prints only: `loop-bench rounds tokens`: an ability with one trigger, four players, by proposal; Treasures beside it.</summary>
    internal static int Bench(int rounds, int tokens)
    {
        foreach (var (id, more) in new[] { ("lp_well", "lp_echo"), ("lp_pump", ""), ("lp_mint", "") })
        {
            var eng = Board(new[] { id, more }.Where(x => x != "").ToArray()); TokenBench.Make(eng, Treasure, Math.Max(id == "lp_well" ? 0 : id == "lp_mint" ? 1 : rounds + 1, tokens)); PassTo(eng, 0); Once(id)(eng);
            var sw = System.Diagnostics.Stopwatch.StartNew(); var all = eng.Seat(0).PreviewLoop(); long look = sw.ElapsedMilliseconds; Ok(Propose(eng, all.Loops.First(l => l.WhyNot == null).Loop, rounds)); long ask = sw.ElapsedMilliseconds - look;
            long mem = GC.GetTotalMemory(true); sw.Restart(); while (eng.Pending is LoopAnswerRequest q) Ok(eng.SubmitDecision(new LoopAnswerResponse(q.RequestId, q.PlayerIndex)));
            long ms = sw.ElapsedMilliseconds; Console.WriteLine($"{id}: preview {look} ms, proposal {ask} ms, {Last(eng).Rounds} rounds {ms} ms, {(GC.GetTotalMemory(true) - mem) / 1024 / Math.Max(1, Last(eng).Rounds)} KB a round");
        }
        if (tokens > 0)
        {
            var eng = Board("lp_pump"); TokenBench.Make(eng, Treasure, tokens); PassTo(eng, 0); var sw = System.Diagnostics.Stopwatch.StartNew(); void T(string what) { Console.WriteLine($"  by hand: {what} {sw.Elapsed.TotalMilliseconds:F0} ms"); sw.Restart(); }
            for (int k = 0; k < 2; k++)
            {
                Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.ActivateAbility, One(eng, "lp_pump", 0)))); T("action"); Pay(eng); T("payment"); while (!eng.State.Stack.IsEmpty) { Pass(eng); T("pass"); }
            }
        }
        return 0;
    }

    /// <summary>Random games: whatever a player has just done that can be repeated is repeated on a copy of the game, all accepting or one stopping it. Every copy ends in a valid state that its log gives again, and no
    /// game notices. Prints what was tried.</summary>
    internal static int RunGames(ulong from, ulong to)
    {
        int looked = 0, run = 0, full = 0, stopped = 0, rounds = 0; var whys = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (ulong seed = from; seed < to; seed++)
            try
            {
                int step = 0; FuzzTests.OnStep = (_, e) =>
                {
                    step++; if (e.Pending is not PriorityActionRequest { PlayerIndex: var p } || e.State.IsGameOver) return;
                    var all = e.Seat(p).PreviewLoop(); if (all.Loops.IsEmpty) return;
                    looked++; var o = all.Loops[0]; if (o.WhyNot != null) { whys[o.WhyNot] = whys.GetValueOrDefault(o.WhyNot) + 1; return; }
                    int times = o.Most ?? 4; var f = e.TestFork(); Ok(f.SubmitDecision(new PriorityActionResponse(f.Pending!.RequestId, p, PriorityActionType.ProposeLoop) { Loop = o.Loop, Times = times })); run++; bool named = false;
                    while (f.Pending is LoopAnswerRequest q) { bool stop = !named && step % 2 == 0 && q.Places.Length > 0; named |= stop; Ok(f.SubmitDecision(stop ? new LoopAnswerResponse(q.RequestId, q.PlayerIndex, 1 + step % times, q.Places[step % q.Places.Length].Place) : new LoopAnswerResponse(q.RequestId, q.PlayerIndex))); }
                    var end = Last(f); rounds += end.Rounds; if (end.Rounds == times) full++; if (end.StoppedBy != null) stopped++; if (end.Rounds < Math.Min(3, times) && end.StoppedBy == null && !named) throw new Exception($"{string.Join(" ", o.Steps)}: the preview did {Math.Min(3, times)}, the game {end.Rounds}: {end.Reason}");
                    FuzzTests.ValidateState(f); if (!f.VerifyReplay().Equal) throw new Exception("replay");
                };
                try { FuzzTests.RunOneManaAwareSeed(seed); } finally { FuzzTests.OnStep = null; }
            }
            catch (Exception e) { Console.WriteLine($"  FAIL seed {seed}: {e.Message}\n{e.StackTrace}"); return 1; }
        Console.WriteLine($"  seeds {from}-{to - 1}: {looked} times something done could be looked at, {run} repeated ({full} to the end, {stopped} stopped by a player), {rounds} rounds");
        foreach (var w in whys.OrderByDescending(w => w.Value).Take(12)) Console.WriteLine($"    {w.Value,5} {w.Key}");
        return run > 0 ? 0 : 1;
    }
    [MtgTest] public static void Test_Loop_RandomGames() => Assert.Equal(0, RunGames(0, 3));

    [MtgTest] public static void Test_Loop_EveryRequestKindIsNamed()
    {
        var kinds = typeof(DecisionRequest).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(DecisionRequest)) && !t.IsAbstract).ToHashSet();
        Assert.Equal("", string.Join(", ", kinds.Except(GameEngine.LoopAnswers.Keys).Concat(GameEngine.LoopAnswers.Keys.Except(kinds)).Select(t => t.Name)));
    }

    /// <summary>Each of these fails a scenario above by name when its part is missing.</summary>
    [MtgTest] public static void Test_Loop_Ablations()
    {
        foreach (var (off, test) in new (Abl, Action)[] { (Abl.IgnoreDifference, Test_Loop_StopsByItself), (Abl.IgnorePlace, Test_Loop_Interrupt), (Abl.MayPass, Test_Loop_Interrupt), (Abl.NoRenaming, Test_Loop_AsByHand_TokenEachRound), (Abl.LikeMayBeTapped, Test_Loop_LikeIsUntappedToo), (Abl.IgnoreChance, Test_Loop_ChanceThatStartsLater) })
        {
            GameEngine.TestLoopAblation = off; bool failed = false;
            try { test(); } catch (Exception) { failed = true; } finally { GameEngine.TestLoopAblation = Abl.None; }
            Assert.True(failed, $"{off}: nothing noticed");
        }
    }
}
