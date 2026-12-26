using System;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>What a player reads of a card names the right things (ruling ENGINE-2026-12-26-chaos-dragon-wording, row 3): one card of each kind, by the text its players get when they choose or while it is on the stack. Every scenario ends with ValidateState and replay (Done).</summary>
public static class NamedObjectsTextTests
{
    private static readonly string[] Printed =
    {
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"shatter\",\"oracleId\":\"84d32e68-72b9-432d-a023-7bc6a26b8ad0\",\"name\":\"Shatter\",\"manaCost\":\"{1}{R}\",\"types\":[\"Instant\"],\"colorIdentity\":[\"R\"],\"text\":\"Destroy target artifact.\",\"spell\":{\"targets\":\"targetArtifact\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"types\":[\"Artifact\"],\"mode\":\"target\"}}]}}]}",
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"thalia_s_lieutenant\",\"oracleId\":\"91508175-fa1d-4c51-99d4-036a2de6abb0\",\"name\":\"Thalia's Lieutenant\",\"manaCost\":\"{1}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Soldier\"],\"colorIdentity\":[\"W\"],\"power\":1,\"toughness\":1,\"text\":\"When this creature enters, put a +1/+1 counter on each other Human you control.\\nWhenever another Human you control enters, put a +1/+1 counter on this creature.\",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":{\"of\":\"permanent\",\"controller\":\"you\",\"other\":true,\"subtypes\":[\"Human\"],\"mode\":\"each\"}}]},{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Human\"],\"other\":true}},\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":{\"self\":true}}]}]}]}",
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"imposing_sovereign\",\"oracleId\":\"4bba3663-7f3c-4589-88aa-cf0bfe36b171\",\"name\":\"Imposing Sovereign\",\"manaCost\":\"{1}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Noble\"],\"colorIdentity\":[\"W\"],\"power\":2,\"toughness\":1,\"text\":\"Creatures your opponents control enter tapped.\",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"other\",\"affected\":{\"of\":\"permanent\",\"controller\":\"opponent\",\"types\":[\"Creature\"]}},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}]}]}",
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"clone\",\"oracleId\":\"42226b87-0746-4ebf-9fd0-108d508462af\",\"name\":\"Clone\",\"manaCost\":\"{3}{U}\",\"types\":[\"Creature\"],\"subtypes\":[\"Shapeshifter\"],\"colorIdentity\":[\"U\"],\"power\":0,\"toughness\":0,\"text\":\"You may have this creature enter as a copy of any creature on the battlefield.\",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterAsCopy\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"]},\"optional\":true},\"duration\":\"indefinite\"}]}]}",
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"old_gnawbone\",\"oracleId\":\"dff3f4c7-f792-4ca3-9b0a-0738e70664d9\",\"name\":\"Old Gnawbone\",\"manaCost\":\"{5}{G}{G}\",\"supertypes\":[\"Legendary\"],\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\"],\"colorIdentity\":[\"G\"],\"power\":7,\"toughness\":7,\"text\":\"Flying\\nWhenever a creature you control deals combat damage to a player, create that many Treasure tokens.\",\"keywords\":[\"flying\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dealsDamage\",\"source\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]},\"combat\":true,\"recipient\":{\"of\":\"player\"}},\"effects\":[{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"target\":{\"controller\":\"you\",\"of\":\"player\"},\"count\":{\"kind\":\"eventAmount\"}}]}]}]}",
        "{\"schemaVersion\":\"0.49\",\"cards\":[{\"id\":\"embereth_shieldbreaker\",\"oracleId\":\"52e439d0-a263-4d53-9ae3-fa1f8aa8293e\",\"name\":\"Embereth Shieldbreaker\",\"manaCost\":\"{1}{R}\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\",\"Knight\"],\"colorIdentity\":[\"R\"],\"power\":2,\"toughness\":1,\"layout\":\"adventure\",\"adventure\":{\"name\":\"Battle Display\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],\"subtypes\":[\"Adventure\"],\"text\":\"Destroy target artifact. (Then exile this card. You may cast the creature later from exile.)\",\"spell\":{\"targets\":\"targetArtifact\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"types\":[\"Artifact\"],\"mode\":\"target\"}}]}}}]}"
    };
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = AttackDutyTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Printed.SelectMany(j => DslLoader.LoadFromJson(j).All)) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Table(int[] lands, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), 118, lands, perms, spells);
    private static int Cast(GameEngine eng, string id, int? target = null, PriorityActionType how = PriorityActionType.CastSpell)
    { int h = Put(eng, 0, id, Zone.Hand); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); TestHelpers.Cast(eng, 0, h, target, how); return h; }
    /// <summary>The top of the stack as the other player reads it: the facts of what is there, without the line of name, cost and types.</summary>
    private static string TopOfStack(GameEngine eng) { var seat = eng.Seat(1); return Rules(seat.CardFacts(seat.View().Stack[^1].DefinitionId)!.Text); }
    private static string Rules(string text) => text[(text.IndexOf('\n') + 1)..];
    private static T Until<T>(GameEngine eng) where T : DecisionRequest { LeaveForced.Until(eng, e => e.Pending is T); return (T)eng.Pending!; }
    private static string Texts(ImmutableArray<OrderItem>? items) => string.Join("\n", items!.Value.Select(i => i.Text).OrderBy(x => x, StringComparer.Ordinal));

    [MtgTest]
    public static void Test_DestroySpell_AndTheOtherHalf()
    {
        var eng = Table(new[] { 6, 0 }, new[] { (1, "z_rock2"), (0, "mountain") }, "shatter", "embereth_shieldbreaker");
        Cast(eng, "shatter", One(eng, "z_rock2", 1));
        Assert.Equal("Destroy target artifact.", TopOfStack(eng), "Shatter on the stack"); Done(eng);

        // A two-part card: the offer and the stack name the half that is cast, and its text is that half's own.
        eng = Table(new[] { 6, 0 }, new[] { (1, "z_rock2"), (0, "mountain") }, "embereth_shieldbreaker"); int h = Put(eng, 0, "embereth_shieldbreaker", Zone.Hand); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0);
        var offers = ((PriorityActionRequest)eng.Pending!).Available.Where(a => a.CardObjectId == h).ToDictionary(a => a.Type, a => eng.Seat(0).CardFacts(a.DefinitionId)!);
        Assert.Equal(("Embereth Shieldbreaker", "Battle Display"), (offers[PriorityActionType.CastSpell].Name, offers[PriorityActionType.CastAdventure].Name), "the two offers");
        Assert.True(Rules(offers[PriorityActionType.CastAdventure].Text).StartsWith("Destroy target artifact.", StringComparison.Ordinal), offers[PriorityActionType.CastAdventure].Text);
        TestHelpers.Cast(eng, 0, h, One(eng, "z_rock2", 1), PriorityActionType.CastAdventure);
        Assert.True(TopOfStack(eng).StartsWith("Destroy target artifact.", StringComparison.Ordinal), "on the stack: " + TopOfStack(eng)); Done(eng);
        Assert.Equal(0, All(eng, "z_rock2", 1).Count, "and that is what it does");
    }

    [MtgTest]
    public static void Test_EachOther_InTheOrderQuestion()
    {
        var eng = Table(new[] { 6, 0 }, new[] { (0, "thalia_s_lieutenant") }, "thalia_s_lieutenant"); Rested(eng); Cast(eng, "thalia_s_lieutenant");
        Assert.Equal("When Thalia's Lieutenant enters the battlefield, put a +1/+1 counter on each other Human you control.\nWhenever another Human you control enters the battlefield, put a +1/+1 counter on Thalia's Lieutenant.", Texts(Until<TriggerOrderRequest>(eng).Items), "the two triggers"); Done(eng);
    }

    [MtgTest]
    public static void Test_EnteringTapped_AndAsACopy()
    {
        var eng = Table(new[] { 6, 0 }, new[] { (1, "imposing_sovereign"), (1, "imposing_sovereign"), (0, "mountain") }, "embereth_shieldbreaker"); Cast(eng, "embereth_shieldbreaker");
        Assert.Equal("Creatures your opponents control enter tapped.\nCreatures your opponents control enter tapped.", Texts(Until<ReplacementOrderRequest>(eng).Items), "which applies first"); Done(eng);
        eng = Table(new[] { 6, 0 }, new[] { (1, "imposing_sovereign"), (0, "island") }, "clone"); Cast(eng, "clone");
        Assert.Equal("You may have Clone enter as a copy of any creature on the battlefield.", TopOfStack(eng), "Clone on the stack"); Done(eng);
    }

    [MtgTest]
    public static void Test_ThatManyTreasures_InTheOrderQuestion()
    {
        var eng = Table(new[] { 6, 0 }, new[] { (0, "old_gnawbone"), (0, "grizzly") }); Rested(eng); Attacks(eng, 0, (One(eng, "old_gnawbone", 0), 1), (One(eng, "grizzly", 0), 1));
        const string one = "Whenever a creature you control deals combat damage to a player, create that many Treasure tokens.";
        Assert.Equal(one + "\n" + one, Texts(Until<TriggerOrderRequest>(eng).Items), "one for each creature"); PlaneswalkerTests.AfterCombat(eng);
        Assert.Equal(9, eng.State.Battlefield.Count(x => O(eng, x).IsToken && O(eng, x).ControllerIndex == 0), "seven and two"); Done(eng);
    }
}
