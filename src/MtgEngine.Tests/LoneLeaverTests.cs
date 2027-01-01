using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>603.10a: a "dies" or "leaves the battlefield" ability is looked for in the game as it was just before the permanent left, also when it left alone and had the ability from something
/// else. And 704.3: the check of state-based actions isn't made again while only priority has passed.</summary>
public static class LoneLeaverTests
{
    private const string Creature = "{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}", Host = "{\"of\":\"permanent\",\"relation\":\"host\"}", Scarring = "{\"schemaVersion\":\"0.50\",\"cards\":[{\"id\":\"infernal_scarring\",\"oracleId\":\"infernal_scarring\",\"name\":\"Infernal Scarring\",\"manaCost\":\"{1}{B}\","
        + "\"types\":[\"Enchantment\"],\"subtypes\":[\"Aura\"],\"colorIdentity\":[\"B\"],\"text\":\"Enchant creature\\nEnchanted creature gets +2/+0 and has \\\"When this creature dies, draw a card.\\\"\",\"abilities\":["
        + "{\"kind\":\"keyword\",\"keyword\":\"enchant\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}},"
        + "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"power\":2,\"toughness\":0},"
        + "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"ability\":{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}}]}]}";

    /// <summary>Player 1 enchants a creature of player 0's ("you" is the creature's controller, 109.5) beside another one; then something happens to it. How many cards each drew.</summary>
    private static (int Mine, int Theirs, GameEngine Eng) After(Action<GameEngine, int, int> what)
    {
        var d = DslLoader.LoadFromJson(Scarring); Assert.True(d.All.All(c => c.Supported), d.All.First().UnsupportedReason ?? "");
        var extra = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.50\",\"cards\":[" + AuraTests.C("kill", "Instant", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":" + Creature + "}]}")
            + "," + AuraTests.C("altar", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}") + "]}");
        Assert.Equal("", string.Join("; ", extra.All.Select(c => c.UnsupportedReason)).Trim(' ', ';'));
        var db = new CardDatabase(TestHelpers.Cards().All.Concat(d.All).Concat(extra.All));
        var eng = TestHelpers.NewGame(new() { TestHelpers.Deck(("plains", 20), ("grizzly", 8), ("kill", 20), ("altar", 8)), TestHelpers.Deck(("plains", 30), ("infernal_scarring", 10)) }, 5, db);
        TestHelpers.KeepAllMulligans(eng); TestHelpers.GoToMain1(eng);
        int Card(int p, string id) => eng.State.Objects.Values.First(o => o.OwnerIndex == p && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Hand && o.DefinitionId == id && o.OwnerIndex == p).Id;
        foreach (int _ in new[] { 0, 1 }) eng.TestMoveObject(Card(0, "grizzly"), Zone.Battlefield);
        int bear = eng.State.Battlefield[0], other = eng.State.Battlefield[1];
        eng.TestMoveObject(Card(1, "infernal_scarring"), Zone.Battlefield); AuraTests.Choose(eng, bear); AuraTests.Settle(eng);
        Assert.Equal(4, EffectHooks.LayeredPT(eng.State.Objects[bear], eng.State, eng.Cards).power, "enchanted");
        int mine = eng.State.Players[0].Hand.Length, theirs = eng.State.Players[1].Hand.Length;
        what(eng, bear, other); int turn = eng.State.TurnNumber;
        for (int i = 0; i < 40 && (eng.State.Stack.Length > 0 || eng.Pending is not PriorityActionRequest); i++) if (eng.Pending is PriorityActionRequest) TestHelpers.Pass(eng); else TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(turn, eng.State.TurnNumber); FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replays from its log");
        return (eng.State.Players[0].Hand.Length - mine, eng.State.Players[1].Hand.Length - theirs, eng);
    }

    [MtgTest]
    public static void Test_InfernalScarring_DrawsWhereverItsCreatureDies_AndNotWhenExiled()
    {
        var ways = new (string Name, Action<GameEngine, int, int> Do, int Draws)[]
        {
            ("put into the graveyard alone (as destroyed or sacrificed)", (e, a, b) => e.TestMoveObject(a, Zone.Graveyard), 1), ("lethal damage", (e, a, b) => e.TestMarkDamage(a, 2), 1),
            ("together with another creature", (e, a, b) => e.TestMoveTogether(a, b), 1), ("exiled", (e, a, b) => e.TestMoveObject(a, Zone.Exile), 0), ("returned to hand", (e, a, b) => e.TestMoveObject(a, Zone.Hand), 1 /* the card itself */),
            ("the other one dies", (e, a, b) => e.TestMoveObject(b, Zone.Graveyard), 0),
        };
        foreach (var w in ways) { var r = After(w.Do); Assert.Equal((w.Draws, 0), (r.Mine, r.Theirs), w.Name); }
        Assert.Equal(0, After((e, a, b) => TestHelpers.Cast(e, 0, e.State.Players[0].Hand.First(h => e.State.Objects[h].DefinitionId == "kill"), a)).Mine, "destroyed by a spell: the spell left the hand, a card came");
        Assert.Equal(1, After((e, a, b) =>
        {
            int altar = e.State.Objects.Values.First(o => o.DefinitionId == "altar" && o.OwnerIndex == 0).Id; e.TestMoveObject(altar, Zone.Battlefield); altar = e.State.Battlefield.First(x => e.State.Objects[x].DefinitionId == "altar");
            LeaveForced.Ok(e.SubmitDecision(new PriorityActionResponse(e.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, altar)));
            if (e.Pending is AbilityCostChoiceRequest c) LeaveForced.Ok(e.SubmitDecision(new AbilityCostChoiceResponse(c.RequestId, 0, Enumerable.Range(0, c.Options.Length).First(i => c.Options[i].Contains(a)))));
        }).Mine, "sacrificed as a cost");
    }

    [MtgTest]
    public static void Test_LoneLeaver_Ablation_ReadAfterItLeft_DrawsNothing()
    {
        Assert.Equal(0, After((e, a, b) => { e.TestWatcherAblation = GameEngine.WatcherAblation.LoneLeaverReadAfter; e.TestMoveObject(a, Zone.Graveyard); }).Mine);
    }

    // ------------------------------------------------------------------ 704.3
    /// <summary>A pass with nobody doing anything asks for no check: fewer answers worked out, and the same log as with a check each time.</summary>
    [MtgTest]
    public static void Test_Sba_NotCheckedAgain_WhenOnlyPriorityPassed()
    {
        (long Worked, string Log) Passes(GameEngine.SbaAblation a)
        {
            var eng = TestHelpers.NewGame(new() { TestHelpers.Deck(("forest", 20), ("grizzly", 20)), TestHelpers.Deck(("forest", 20), ("grizzly", 20)) }, 6); eng.TestSbaAblation = a; TestHelpers.KeepAllMulligans(eng); TestHelpers.GoToMain1(eng);
            for (int i = 0; i < 6; i++) eng.TestMoveObject(eng.State.Objects.Values.First(o => o.DefinitionId == "grizzly" && o.Zone == Zone.Library).Id, Zone.Battlefield);
            long before = EffectHooks.TestLayerAnswers;
            for (int i = 0; i < 30; i++) if (eng.Pending is PriorityActionRequest) TestHelpers.Pass(eng); else TestHelpers.AutoHandleCombat(eng);
            return (EffectHooks.TestLayerAnswers - before, GameSerialization.LogToJson(eng.Log));
        }
        var (kept, always) = (Passes(GameEngine.SbaAblation.None), Passes(GameEngine.SbaAblation.AlwaysCheck));
        Assert.Equal(always.Log, kept.Log, "the same game"); Assert.True(kept.Worked * 3 < always.Worked * 2, $"answers worked out: {kept.Worked} and {always.Worked}");
    }

    /// <summary>Ablation: kept although something happened: a creature with lethal damage stays, and a player at 0 life plays on.</summary>
    [MtgTest]
    public static void Test_Sba_Ablation_KeptWhenSomethingChanged_MissesADeath()
    {
        foreach (bool stale in new[] { false, true })
        {
            var eng = TestHelpers.NewGame(new() { TestHelpers.Deck(("forest", 20), ("grizzly", 20)), TestHelpers.Deck(("forest", 40)) }, 6); TestHelpers.KeepAllMulligans(eng); TestHelpers.GoToMain1(eng);
            eng.TestMoveObject(eng.State.Objects.Values.First(o => o.DefinitionId == "grizzly" && o.Zone == Zone.Library).Id, Zone.Battlefield);
            if (stale) eng.TestSbaAblation = GameEngine.SbaAblation.KeptWhenChanged;
            eng.TestMarkDamage(eng.State.Battlefield[0], 2); Assert.Equal(stale ? 1 : 0, eng.State.Battlefield.Length, "704.5g");
            eng.TestSetLife(1, 0); Assert.Equal(!stale, eng.State.IsGameOver, "704.5a");
        }
    }
}
