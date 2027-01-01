// PlayerApi 1.38.0 (D124; ruling ENGINE-2026-12-31-screen-facts, part 4): which spells and abilities on the stack hit everything a player has.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using Abl = MtgEngine.GameEngine.ReachAblation;

namespace MtgEngine.Tests;

public static class StackReachTests
{
    private static string Said(ImmutableArray<int>? seats) => seats is { } s ? string.Join(",", s) : "-";
    /// <summary>"creatures 0,1,2; permanents -" for the top of the stack, as each seat reads it.</summary>
    private static string Top(GameEngine eng) => string.Join(" | ", Enumerable.Range(0, 3).Select(p => eng.ViewFor(p).Stack[^1]).Select(i => $"creatures {Said(i.HitsAllCreaturesOf)}; permanents {Said(i.HitsAllPermanentsOf)}").Distinct());
    private static GameEngine Cast(string card, int? target = null)
    {
        var eng = BoardOn(ManaViewTests.Db(), 31, new[] { 0, 0, 0 }, new[] { (0, "tb_wall"), (1, "tb_wall"), (2, "tb_wall") }, new[] { card });
        int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0);
        for (int c = 0; c < 6; c++) eng.TestFact(new ManaAddedEvent(0, 0, (ManaColor)c, 5), c < 5); PassTo(eng, 0);
        TestHelpers.Cast(eng, 0, h, target == null ? null : One(eng, "tb_wall", target.Value));
        for (int i = 0; i < 20 && (eng.Pending is not PriorityActionRequest || eng.State.Stack.IsEmpty); i++) TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(card, eng.State.Stack[^1].DefinitionId, "setup: it is on the stack");
        return eng;
    }
    private static string Item(string card, Func<StackItem, StackItem>? change = null, int by = 0, Abl off = Abl.None)
    {
        var eng = BoardOn(ManaViewTests.Db(), 31, new[] { 0, 0, 0 }, new[] { (0, "tb_wall") }, Array.Empty<string>());
        var it = new StackItem(1, StackItemKind.Spell, card, by, 1, ImmutableArray<Target>.Empty);
        GameEngine.TestReachAblation = off;
        try { var r = eng.HitsAllOf(change == null ? it : change(it)); return $"creatures {Said(r.Creatures)}; permanents {Said(r.Permanents)}"; } finally { GameEngine.TestReachAblation = Abl.None; }
    }
    private static StackItem Trigger(StackItem it, TriggerDef t) => it with { Kind = StackItemKind.TriggeredAbility, Effect = t.Effect, Pump = t.Pump };
    private const string None = "creatures -; permanents -";

    /// <summary>Cast for real: Day of Judgment hits everybody, Blazing Volley only the opponents of whoever casts it, Murder and an attack on "each creature without flying" nobody's all.</summary>
    [MtgTest] public static void Test_Reach_BoardWipes()
    {
        Assert.Equal("creatures 0,1,2; permanents -", Top(Cast("day_of_judgment")), "destroy all creatures, the same for every seat");
        Assert.Equal("creatures 1,2; permanents -", Top(Cast("blazing_volley")), "each creature your opponents control");
        Assert.Equal(None, Top(Cast("murder", 1)), "one target");
        Assert.Equal("creatures 0,1,2; permanents -", Item("vanquish_the_horde")); Assert.Equal("creatures 0,1,2; permanents -", Item("chain_reaction"), "damage to each creature, whatever the number");
        Assert.Equal("creatures 0,2; permanents -", Item("blazing_volley", by: 1), "cast by another seat");
        Assert.Equal("creatures 0,1,2; permanents -", Item("blazing_volley", off: Abl.Everyones), "ablation: whose they are is ignored");
    }

    /// <summary>A narrower group is not all: "without flying", "artifacts and enchantments". One creature kept by each player (The Eternal Wanderer) isn't either.</summary>
    [MtgTest] public static void Test_Reach_NarrowGroups()
    {
        Assert.Equal(None, Item("magmaquake")); Assert.Equal("creatures 0,1,2; permanents -", Item("magmaquake", off: Abl.NarrowIsAll), "ablation: every group is all");
        var ori = ManaViewTests.Db().Get("ori_plate_stacker").Triggers!.First(); Assert.Equal(None, Item("ori_plate_stacker", it => Trigger(it, ori)));
        var minus = ManaViewTests.Db().Get("the_eternal_wanderer").Activated!.Last(); Assert.Equal(None, Item("the_eternal_wanderer", it => it with { Kind = StackItemKind.ActivatedAbility, Effects = minus.Effects.ToImmutableArray() }));
    }

    /// <summary>As it was cast: Winds of Abandon exiles one creature, or by its overload (702.96a) every creature the caster doesn't control.</summary>
    [MtgTest] public static void Test_Reach_Overload()
    {
        Assert.Equal(None, Item("winds_of_abandon"), "one target");
        Assert.Equal("creatures 1,2; permanents -", Item("winds_of_abandon", it => it with { Choices = new CastChoices { Way = Ways.Overload } }));
    }
    /// <summary>Only the modes that were chosen (700.2f): a made-up "destroy all creatures, or draw a card".</summary>
    [MtgTest] public static void Test_Reach_ChosenModes()
    {
        const string card = "{\"schemaVersion\":\"0.43\",\"cards\":[{\"id\":\"sr_modes\",\"oracleId\":\"sr_modes\",\"name\":\"Two Ways\",\"manaCost\":\"{4}{B}\",\"types\":[\"Sorcery\"],\"spell\":{\"modes\":{\"least\":1,\"most\":1,\"list\":[{\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]},{\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]}},\"text\":\"Choose one.\"}]}";
        var made = DslLoader.LoadFromJson(card).All.Single(); Assert.True(made.Supported, made.UnsupportedReason);
        var eng = BoardOn(new CardDatabase(ManaViewTests.Db().All.Append(made)), 31, new[] { 0, 0, 0 }, new[] { (0, "tb_wall") }, Array.Empty<string>());
        string Mode(int m) { var r = eng.HitsAllOf(new StackItem(1, StackItemKind.Spell, "sr_modes", 0, 1, ImmutableArray<Target>.Empty) { Choices = new CastChoices { Modes = ImmutableArray.Create(m) } }); return Said(r.Creatures); }
        Assert.Equal("0,1,2", Mode(0)); Assert.Equal("-", Mode(1), "drawing a card");
        GameEngine.TestReachAblation = Abl.EveryMode; try { Assert.Equal("0,1,2", Mode(1), "ablation: a mode nobody chose"); } finally { GameEngine.TestReachAblation = Abl.None; }
    }

    /// <summary>The groups a card can name, by its effect: all permanents, all but lands, all others, minus and plus, untapped again.</summary>
    [MtgTest] public static void Test_Reach_ByEffect()
    {
        string As(CardEffect effect, string selector, int power = 0, int toughness = 0, string word = "group", string? counter = null) => Item("murder", it => it with { Kind = StackItemKind.TriggeredAbility, Pump = new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "",
            List: ImmutableArray.Create(new AbilityEffect(effect, 1, 0, "", null, counter, word, GroupSelector: selector, Power: power, Toughness: toughness, Destination: Zone.Exile))) });
        const string all = "{\"mode\":\"each\",\"of\":\"permanent\"}", creatures = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
        Assert.Equal("creatures 0,1,2; permanents 0,1,2", As(CardEffect.MoveZoneTo, all), "exile all permanents");
        Assert.Equal("creatures 0,1,2; permanents -", As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"notTypes\":[\"Land\"]}"), "all nonland permanents: every creature");
        Assert.Equal("creatures 0,1,2; permanents -", As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"]}"), "all artifacts and creatures");
        Assert.Equal(None, As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Artifact\"]}"), "all artifacts");
        Assert.Equal(None, As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Artifact\",\"Creature\"]}"), "all artifact creatures");
        Assert.Equal(None, As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"state\":[\"attacking\"]}"), "attacking creatures");
        Assert.Equal(None, As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"token\":true}"), "creature tokens");
        Assert.Equal("creatures 1,2; permanents -", As(CardEffect.DestroyGroup, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"other\":true}"), "all other creatures: its controller keeps one");
        Assert.Equal("creatures 0; permanents -", As(CardEffect.Sacrifice, "{\"mode\":\"each\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}"), "sacrifice all creatures you control");
        Assert.Equal("creatures 0,1,2; permanents -", As(CardEffect.Pump, creatures, -2, -2), "all creatures get -2/-2"); Assert.Equal(None, As(CardEffect.Pump, creatures, -2, 0), "-2/-0 (0.3.90): nobody loses a creature"); Assert.Equal(None, As(CardEffect.Pump, creatures, 2, 2), "and +2/+2");
        Assert.Equal("creatures 0,1,2; permanents -", As(CardEffect.AddCounters, creatures, counter: "m1m1")); Assert.Equal(None, As(CardEffect.AddCounters, creatures, counter: "p1p1"));
        Assert.Equal(None, As(CardEffect.UntapGroup, creatures)); Assert.Equal(None, As(CardEffect.GrantKeyword, creatures));
    }
}
