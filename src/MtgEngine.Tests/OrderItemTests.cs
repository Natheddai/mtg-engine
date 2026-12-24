// PlayerApi 1.24.0 (D102; closes A-4): an ordering question says what each item is: source name, ability text, what set it off.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;

public static class OrderItemTests
{
    private const string You = "{\"of\":\"player\",\"controller\":\"you\"}", PT = ",\"power\":2,\"toughness\":2";
    private static string Gain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string On(string trigger, int gain) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + Gain(gain) + "]}";
    private const string Upkeep = "{\"on\":\"upkeep\",\"source\":{\"of\":\"any\",\"controller\":\"you\"}}", AnyDraw = "{\"on\":\"draw\",\"source\":{\"of\":\"any\"}}", SelfEnters = "{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}",
        YourCreature = "\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}",
        Doubler = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeGain\",\"scope\":\"you\"},\"instead\":{\"node\":\"gainLife\",\"mode\":\"double\"},\"duration\":\"whileSourceRemains\"}";
    private static string C(string id, string name, string type, string more, params string[] abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[\"" + type + "\"]" + more + ",\"abilities\":[" + string.Join(",", abilities) + "]}";
    private static CardDatabase? _db;
    private static CardDatabase Cards() => _db ??= Build();
    private static CardDatabase Build()
    {
        var all = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",",
            C("o_sun", "Sun Shrine", "Enchantment", "", On(Upkeep, 1)), C("o_moon", "Moon Shrine", "Enchantment", "", On(Upkeep, 2)),
            C("o_host", "Village Host", "Creature", PT, On(SelfEnters, 1), On("{\"on\":\"entersBattlefield\"," + YourCreature + "}", 1), On("{\"on\":\"dies\"," + YourCreature + "}", 1)),
            C("o_spy", "First Spy", "Enchantment", "", On(AnyDraw, 1)), C("o_spy2", "Second Spy", "Enchantment", "", On(AnyDraw, 1)),
            C("o_wipe", "Wipe", "Sorcery", ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}"),
            C("o_well", "Life Well", "Enchantment", "", Doubler), C("o_well2", "Deep Well", "Enchantment", "", Doubler),
            C("o_late", "Late Land", "Creature", PT + ",\"entersTapped\":true")) + "]}").All)
        { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static GameEngine Game(string perms, string hand = "") => BoardOn(Cards(), 7, new[] { 0, 0 }, perms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (0, x)).ToArray(), hand.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    private static string Show(ImmutableArray<OrderItem>? items) => string.Join("\n", items!.Value.Select(i => $"{i.SourceName} | {i.Text} | {i.Cause}"));
    private static T Until<T>(GameEngine eng, Func<T, bool>? when = null) where T : DecisionRequest
        => (T)LeaveForced.Until(eng, e => e.Pending is T t && (when == null || when(t))).Pending!;
    private static void Finish(GameEngine eng) { while (eng.Pending is not PriorityActionRequest) TestHelpers.AutoHandleNonPriority(eng); CostModifierTests.Finish(eng); }

    private static void Strip(JsonNode? n)
    {
        if (n is JsonObject o) { foreach (var k in o.Select(p => p.Key).Where(k => k.ToLowerInvariant() is "items" or "ability" or "cause").ToList()) o.Remove(k); foreach (var p in o) Strip(p.Value); }
        else if (n is JsonArray a) foreach (var x in a) Strip(x);
    }

    [MtgTest] public static void Test_OrderItems_TwoCards()
    {
        var eng = Game("o_sun o_moon"); var q = Until<TriggerOrderRequest>(eng);
        Assert.Equal(string.Join(",", q.TriggerIds), string.Join(",", q.Items!.Value.Select(i => i.Id)), "one item for each id, in the same order");
        string me = eng.State.Players[0].Name;
        Assert.Equal($"Sun Shrine | At the beginning of your upkeep, you gain 1 life. | {me}'s upkeep began\nMoon Shrine | At the beginning of your upkeep, you gain two life. | {me}'s upkeep began", Show(q.Items), "the items");
        Ok(eng.SubmitDecision(new TriggerOrderResponse(q.RequestId, 0, q.TriggerIds.Reverse().ToImmutableArray())));
        Assert.Equal("o_sun", eng.State.Stack[^1].DefinitionId, "the order is still the player's: the last one named is on top"); Finish(eng);
    }

    /// <summary>Two abilities of one card set off by one event, then one ability set off twice by one event: every item reads differently.</summary>
    [MtgTest] public static void Test_OrderItems_TwoTriggersOfOneCard()
    {
        var eng = Game("w_bear w_dwarf", "o_host o_wipe"); int h = Put(eng, 0, "o_host", Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, h);
        var q = Until<TriggerOrderRequest>(eng);
        Assert.Equal("Village Host | When Village Host enters the battlefield, you gain 1 life. | Village Host entered\nVillage Host | Whenever a creature you control enters the battlefield, you gain 1 life. | Village Host entered", Show(q.Items), "two abilities");
        GameEngine.TestOrderItemAblation = GameEngine.OrderItemAblation.NoAbilityRef; // both have the same effect: without the reference they read the same
        try { Assert.Equal(1, eng.State.QueuedTriggers.Select(t => eng.TriggerItem(0, t).Text).Distinct().Count(), "ablation: one text for both"); } finally { GameEngine.TestOrderItemAblation = 0; }
        while (eng.Pending is TriggerOrderRequest || !eng.State.Stack.IsEmpty) { if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng); }
        h = Put(eng, 0, "o_wipe", Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, h); q = Until<TriggerOrderRequest>(eng);
        const string dies = "Village Host | Whenever a creature you control dies, you gain 1 life. | ";
        Assert.Equal(string.Join("\n", new[] { "Village Host died", "w_bear died", "w_dwarf died" }.Select(x => dies + x)), string.Join("\n", Show(q.Items).Split('\n').OrderBy(x => x, StringComparer.Ordinal)), "one ability, three deaths; its source is gone too");
        GameEngine.TestOrderItemAblation = GameEngine.OrderItemAblation.NoCause;
        try { Assert.Equal(1, eng.State.QueuedTriggers.Select(t => eng.TriggerItem(0, t) with { Id = 0 }).Distinct().Count(), "ablation: without the cause they can't be told apart"); } finally { GameEngine.TestOrderItemAblation = 0; }
        Finish(eng);
    }

    /// <summary>A card another player draws sets triggers off and is not named; a replacement of a card in a hidden zone tells nobody but its owner what it is (O-37).</summary>
    [MtgTest] public static void Test_OrderItems_NothingHidden()
    {
        var eng = Game("o_spy o_spy2", "w_bear w_kill w_golem"); CardDrawnEvent? drawn = null;
        var q = Until<TriggerOrderRequest>(eng, r => { int s = eng.State.QueuedTriggers.First(t => t.TriggerId == r.TriggerIds[0]).TriggeringEventSeq; drawn = eng.Log.OfType<CardDrawnEvent>().FirstOrDefault(d => d.Seq == s && d.PlayerIndex == 1); return drawn != null; });
        string foe = eng.State.Players[1].Name;
        Assert.Equal($"First Spy | Whenever a player draws a card, you gain 1 life. | {foe} drew a card\nSecond Spy | Whenever a player draws a card, you gain 1 life. | {foe} drew a card", Show(q.Items), "the draw, not the card");
        var other = eng.TestFork(PlayerSurfaceTests.Permute(eng.State, 0, new Random(3))); // the opponent's hand and library shuffled
        Assert.True(other.State.Players[1].Library.Any(x => other.State.Objects[x].DefinitionId != eng.State.Objects[x].DefinitionId), "setup: hidden cards differ");
        Assert.Equal(Show(q.Items), Show(other.State.QueuedTriggers.Select(t => other.TriggerItem(0, t)).ToImmutableArray()), "other hidden cards, the same question");

        int lib = eng.State.Players[1].Library[^1]; eng = eng.TestFork(eng.State with { Objects = eng.State.Objects.SetItem(lib, eng.State.Objects[lib] with { DefinitionId = "o_late" }) });
        var entry = new ReplacementEntry(-(lib * 64 + ReplacementEngine.LoweredFlagIndex + 1), lib, "o_late", DslVocabulary.EntryEvent, "self", null, null, "enterTapped", 0, false, null, null, "indefinite", null, false, int.MaxValue, 0, 0);
        Assert.Equal("a hidden card | An ability of a hidden card. | x", Show(ImmutableArray.Create(eng.ReplacementItem(0, entry, "x"))), "another player isn't told");
        Assert.Equal("Late Land | Late Land enters tapped. | x", Show(ImmutableArray.Create(eng.ReplacementItem(1, entry, "x"))), "its owner is (A-3)");
        GameEngine.TestOrderItemAblation = GameEngine.OrderItemAblation.NameHidden;
        try { Assert.Equal("Late Land", eng.ReplacementItem(0, entry, "x").SourceName, "ablation: the check is what hides it"); } finally { GameEngine.TestOrderItemAblation = 0; }
    }

    [MtgTest] public static void Test_OrderItems_ReplacementEffects_AndOldLogs()
    {
        var eng = Game("o_sun o_well o_well2"); var q = Until<ReplacementOrderRequest>(eng); string me = eng.State.Players[0].Name;
        Assert.Equal(string.Join(",", q.CandidateReplacementIds), string.Join(",", q.Items!.Value.Select(i => i.Id)), "one item for each id, in the same order");
        Assert.Equal(string.Join("\n", new[] { "Life Well", "Deep Well" }.Select(n => $"{n} | If you would gain life, gain twice that much life instead for as long as {n} remains on the battlefield. | {me} would gain 1 life")), Show(q.Items), "the items");
        Ok(eng.SubmitDecision(new ReplacementOrderResponse(q.RequestId, 0, q.CandidateReplacementIds))); Finish(eng);

        eng = Game("w_bear w_void w_void2", "w_kill"); int h = Put(eng, 0, "w_kill", Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, h, All(eng, "w_bear", 0)[0]); q = Until<ReplacementOrderRequest>(eng);
        Assert.Equal("w_void,w_void2 w_bear would die", string.Join(",", q.Items!.Value.Select(i => i.SourceName)) + " " + q.Items!.Value[0].Cause, "a death");
        Finish(eng);

        // A log from before 1.24.0 has none of the new fields: it reads, and replays to the same life totals and zones.
        eng = Game("o_sun o_moon"); var t = Until<TriggerOrderRequest>(eng); Ok(eng.SubmitDecision(new TriggerOrderResponse(t.RequestId, 0, t.TriggerIds))); Finish(eng);
        string json = GameSerialization.LogToJson(eng.Log.ToList()); var tree = JsonNode.Parse(json)!; Strip(tree); string old = tree.ToJsonString();
        Assert.True(json.Contains("you gain 1 life", StringComparison.Ordinal) && !old.Contains("you gain 1 life", StringComparison.Ordinal), "setup: the new fields are gone");
        var log = GameSerialization.LogFromJson(old); var back = GameEngine.RebuildFromLog(log);
        Assert.True(log.OfType<DecisionLoggedEvent>().Any(d => d.Request is TriggerOrderRequest { Items: null }), "read as null");
        Assert.Equal(GameSerialization.StateHash(eng.State), GameSerialization.StateHash(back), "the same state");
    }
}
