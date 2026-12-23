using System;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>E8a (ruling ENGINE-2026-12-23-e8a-storied-statics).</summary>
public static class BatchE8aTests
{
    // Row 8, engine half (305.2, 305.2a-b): the count alone; the card, offer list and replay tests come with the `additionalLand` effect node.
    private static void LandCounts()
    {
        var eng = CostModifierTests.SetupWith(BatchE7aTests.Db(), "plateau", 2, 81, new[] { (0, Array.Empty<string>()), (1, Array.Empty<string>()) }, Array.Empty<(int, string)>(), Array.Empty<string>());
        int me = eng.State.ActivePlayer;
        var s = EventApplier.Apply(eng.State, new LandPlayedEvent(0, me, 0));
        GameState Do(GameState g, GameEvent e) => EventApplier.Apply(g, e);
        bool Left(GameState g, int p) => GameEngine.HasLandPlayLeft(g.Players[p]);
        s = Do(s, new LandPlayedEvent(0, me, 1));
        Assert.False(Left(s, me), "one land is the normal limit");
        s = Do(s, new AdditionalLandEvent(0, me, 1, 0)); s = Do(s, new AdditionalLandEvent(0, me, 1, 0));
        Assert.True(Left(s, me), "a second land after Explore");
        Assert.Equal(0, s.Players[1 - me].ExtraLandsThisTurn, "the opponent gets nothing");
        s = Do(s, new LandPlayedEvent(0, me, 2)); Assert.True(Left(s, me), "two Explores: a third land");
        s = Do(s, new LandPlayedEvent(0, me, 3)); Assert.False(Left(s, me), "no fourth land");
    }
    [MtgTest] public static void Test_E8a_Row8_ExtraLandsAddUp() => LandCounts();
    [MtgTest] public static void Test_E8a_Row8_Ablation()
    {
        GameEngine.TestNoExtraLands = true;
        try { B1ProtectionTests.Fails(LandCounts, "extra lands ignored"); } finally { GameEngine.TestNoExtraLands = false; }
    }
}
