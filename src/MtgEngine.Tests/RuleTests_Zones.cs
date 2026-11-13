using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 400.7 (zone-change identity), 400 (zones).
namespace MtgEngine.Tests;

public static class RuleTests_Zones
{
    [MtgTest]
    public static void Test_400_7_ZoneChange_NewIdentity_LibraryToHand()
    {
        var eng = TestHelpers.New2P(seed: 51);
        // Opening draw: library top object must not equal any hand object (new identities).
        var p0 = eng.State.Players[0];
        foreach (var hid in p0.Hand)
            Assert.False(p0.Library.Contains(hid), "hand/library ids must be disjoint (400.7)");
        Assert.Equal(7, p0.Hand.Length);
        Assert.Equal(33, p0.Library.Length); // 40 - 7
    }

    [MtgTest]
    public static void Test_400_7_ZoneChange_NewIdentity_HandToBattlefield()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 40)),
            TestHelpers.Deck(("forest", 40)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 52);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int handId = TestHelpers.HandCardOf(eng, 0, "forest");
        Assert.True(handId >= 0, "has forest");
        TestHelpers.PlayLand(eng, 0, handId);
        int bfId = eng.State.Battlefield[^1];
        Assert.True(handId != bfId, "battlefield permanent must be a new object (400.7)");
        Assert.False(eng.State.Objects.ContainsKey(handId), "old hand object must not exist");
        var perm = eng.State.Objects[bfId];
        Assert.Equal(Zone.Battlefield, perm.Zone);
        Assert.Equal("forest", perm.DefinitionId);
        Assert.Equal(0, eng.State.Players[0].Hand.Count(h => h == handId), "old id gone from hand");
    }

    [MtgTest]
    public static void Test_400_7_ZoneChange_NewIdentity_StackToBattlefield()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 53);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 4);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int g = TestHelpers.HandCardOf(eng, 0, "grizzly");
        Assert.True(g >= 0, "has grizzly (deck skewed 10/15)");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        // Capture stack object id, then resolve and verify battlefield id differs.
        TestHelpers.Cast(eng, 0, g);
        Assert.Equal(1, eng.State.Stack.Length);
        int stackObj = eng.State.Stack[^1].SourceObjectId;
        TestHelpers.ResolveAll(eng);
        int bfId = eng.State.Battlefield[^1];
        Assert.True(stackObj != bfId, "battlefield permanent must be new identity vs stack (400.7)");
        Assert.False(eng.State.Objects.ContainsKey(stackObj), "old stack object gone");
    }

    [MtgTest]
    public static void Test_400_Zones_AllPresent()
    {
        var eng = TestHelpers.New2P(seed: 54);
        TestHelpers.KeepAllMulligans(eng);
        // Library/hand/battlefield/graveyard/stack/exile/command all exist in model.
        var s = eng.State;
        Assert.True(s.Players[0].Library.Length > 0, "library");
        Assert.True(s.Players[0].Hand.Length > 0, "hand");
        Assert.NotNull(s.Battlefield, "battlefield");
        Assert.NotNull(s.Players[0].Graveyard, "graveyard");
        Assert.NotNull(s.Stack, "stack");
        Assert.NotNull(s.Exile, "exile");
        Assert.NotNull(s.Command, "command (empty Phase 1)");
        Assert.Equal(0, s.Command.Length);
    }

        [MtgTest]
    public static void Test_400_7_ObjectIdentity_DestroyCreatesNewGraveObject()
    {
        // Destroy moves to graveyard with NEW id (400.7).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 7), ("murder", 8)),
            TestHelpers.Deck(("forest", 7), ("grizzly", 8)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 55);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        // P1 grizzly first.
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.DrawUntilHas(eng, 1, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int gh = TestHelpers.HandCardOf(eng, 1, "grizzly");
        TestHelpers.Cast(eng, 1, gh);
        TestHelpers.ResolveAll(eng);
        int gBattle = -1;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "grizzly") { gBattle = id; break; }
        Assert.True(gBattle >= 0, "grizzly on battlefield");
        // P0 murder it.
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int m = TestHelpers.HandCardOf(eng, 0, "murder");
        Assert.True(m >= 0, "P0 holds murder");
        TestHelpers.Cast(eng, 0, m, gBattle);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Objects.ContainsKey(gBattle), "destroyed battlefield object must be gone (400.7)");
    }

}
