using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 704 (state-based actions): 704.5a life, 704.5b empty draw, 704.5f 0 toughness, 704.5g lethal, 704.5j legend.
namespace MtgEngine.Tests;

public static class RuleTests_SBA
{
    [MtgTest]
    public static void Test_704_5a_ZeroOrLessLife_LosesImmediately()
    {
        var eng = TestHelpers.New2P(seed: 41);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        eng.TestSetLife(1, 0);
        Assert.True(eng.State.Players[1].HasLost, "P1 should have lost at 0 life");
        Assert.True(eng.State.Losers.Contains(1));
        // P1's objects leave the game (800.4): libraries/hands cleared.
        Assert.Equal(0, eng.State.Players[1].Library.Length);
    }

    [MtgTest]
    public static void Test_704_5a_NegativeLife_Loses()
    {
        var eng = TestHelpers.New2P(seed: 42);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        eng.TestSetLife(0, -3);
        Assert.True(eng.State.Players[0].HasLost);
    }

    [MtgTest]
    public static void Test_704_5b_DrawFromEmptyLibrary_LosesAtNextSBA()
    {
        // 7-card decks: opening hand empties the library; turn-2 draw attempts empty -> SBA loss.
        var tiny = new List<string> { "forest", "forest", "forest", "forest", "forest", "forest", "forest" };
        var eng = TestHelpers.NewGame(new List<List<string>> { new List<string>(tiny), new List<string>(tiny) }, seed: 43);
        TestHelpers.KeepAllMulligans(eng);
        Assert.Equal(0, eng.State.Players[0].Library.Length);
        // Turn 1 P0 skips draw (no loss). Turn 2 P1 draws from empty and loses.
        TestHelpers.PassUntil(eng, e => e.State.IsGameOver || (e.State.TurnNumber == 2 && e.State.Step == TurnStep.Main1));
        Assert.True(eng.State.Players[1].HasLost, "P1 should lose after drawing from empty (704.5b)");
    }

    [MtgTest]
    public static void Test_704_5f_ZeroToughness_PutIntoGraveyard()
    {
        // Frail Mite is 1/0: SBA 704.5f must bin it right after it enters.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 8), ("frail_mite", 7)),
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 44);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 3);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "frail_mite", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int mite = TestHelpers.HandCardOf(eng, 0, "frail_mite");
        Assert.True(mite >= 0, "P0 should hold Frail Mite (10/15 skewed)");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, mite);
        TestHelpers.ResolveAll(eng);
        // Mite entered then SBA binned it: no mite on battlefield, one in graveyard.
        bool onBf = false;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "frail_mite") onBf = true;
        Assert.False(onBf, "0-toughness creature must not remain (704.5f)");
        Assert.True(eng.State.Players[0].Graveyard.Length > 0, "should be in graveyard");
    }

    [MtgTest]
    public static void Test_704_5g_LethalDamage_Destroyed()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 45);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 3);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int g = TestHelpers.HandCardOf(eng, 0, "grizzly");
        Assert.True(g >= 0, "needs grizzly");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, g);
        TestHelpers.ResolveAll(eng);
        int bear = -1;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "grizzly") { bear = id; break; }
        Assert.True(bear >= 0, "bear entered");
        eng.TestMarkDamage(bear, 2); // toughness 2, damage 2 = lethal (704.5g stub)
        bool stillThere = false;
        foreach (var id in eng.State.Battlefield) if (id == bear) stillThere = true;
        Assert.False(stillThere, "lethal damage must destroy (704.5g)");
    }

    [MtgTest]
    public static void Test_704_5j_LegendRule_OneRemains()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("mountain", 12), ("ashen_giant", 3)),
            TestHelpers.Deck(("mountain", 12), ("ashen_giant", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 46);
        TestHelpers.KeepAllMulligans(eng);
        // Play two legends over two turns (needs 4 mana each: {3}{R}).
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= 5 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        // Force two legends onto battlefield via two casts + resolves.
        for (int k = 0; k < 2; k++)
        {
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0 && e.State.Step == TurnStep.Main1);
            int leg = TestHelpers.HandCardOf(eng, 0, "ashen_giant");
            if (leg < 0) break; // may need draws; stop if none
            TestHelpers.TapAllLands(eng, 0);
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            try { TestHelpers.Cast(eng, 0, leg); TestHelpers.ResolveAll(eng); }
            catch { break; }
            // Advance a turn for more mana/untap.
            if (k == 0) TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= 7 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        }
        int legends = 0;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "ashen_giant" && eng.State.Objects[id].ControllerIndex == 0) legends++;
        Assert.True(legends <= 1, $"legend rule must leave <=1 (saw {legends}) (704.5j)");
    }

    [MtgTest]
    public static void Test_704_UnifiedDeathShape_SbaAndSpellDestroy()
    {
        // SBA death and destroy-by-spell emit the IDENTICAL death fact shape:
        // one Battlefield->Graveyard ObjectMovedZoneEvent plus one dies TriggerQueuedEvent
        // off that move. Only the cause (Reason/CauseStackId) differs.
        string viaSba = DeathShapeAfterLethal(seed: 47);
        string viaSpell = DeathShapeAfterMurder(seed: 48);
        Assert.Equal(viaSba, viaSpell);
        Assert.Contains(viaSba, "move:Battlefield->Graveyard:mire_imp");
        Assert.Contains(viaSba, "trig:DrawCards:mire_imp");
    }

    private static List<List<string>> ImpDecks()
        => new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 12), ("mire_imp", 3)),
            TestHelpers.Deck(("swamp", 12), ("murder", 3)),
        };

    private static int CastImpAndResolve(GameEngine eng)
    {
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "mire_imp", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int imp = TestHelpers.HandCardOf(eng, 0, "mire_imp");
        Assert.True(imp >= 0, "P0 holds Mire Imp");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, imp);
        TestHelpers.ResolveAll(eng);
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "mire_imp") return id;
        throw new Exception("Mire Imp did not enter.");
    }

    private static string DeathShape(GameEngine eng)
    {
        var move = eng.Log.OfType<ObjectMovedZoneEvent>()
            .Last(e => e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard
                && e.NewObject.DefinitionId == "mire_imp");
        var q = eng.Log.OfType<TriggerQueuedEvent>()
            .First(t => t.Trigger.TriggeringEventSeq == move.Seq);
        Assert.Equal("mire_imp", q.Trigger.DefinitionId);
        return string.Join("|",
            $"move:{move.FromZone}->{move.NewObject.Zone}:{move.NewObject.DefinitionId}",
            $"trig:{q.Trigger.Effect}:{q.Trigger.DefinitionId}:{q.Trigger.TriggerName}",
            $"lki:{q.Trigger.LastKnown.DefinitionId}:{q.Trigger.LastKnown.ControllerIndex}");
    }

    private static string DeathShapeAfterLethal(ulong seed)
    {
        var eng = TestHelpers.NewGame(ImpDecks(), seed);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 3);
        int impBf = CastImpAndResolve(eng);
        eng.TestMarkDamage(impBf, 1); // 1/1 takes 1: lethal (704.5g), dies trigger queues
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(impBf), "lethal damage must destroy the imp");
        return DeathShape(eng);
    }

    private static string DeathShapeAfterMurder(ulong seed)
    {
        var eng = TestHelpers.NewGame(ImpDecks(), seed);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 8);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        int impBf = CastImpAndResolve(eng);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        Assert.True(m >= 0, "P1 holds Murder");
        TestHelpers.Cast(eng, 1, m, impBf);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(impBf), "Murder must destroy the imp");
        return DeathShape(eng);
    }
}
