using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.1: bugs in earlier work found while building slice B1 (each reported in the report's findings).</summary>
public static class Fixes031Tests
{
    /// <summary>Targeted loseLife (spell triple loseLife/targetPlayer) had no target options, so the spell was never castable.</summary>
    [MtgTest]
    public static void Test_Fix031_TargetedLoseLifeSpell_IsCastable()
    {
        string drain = "{\"id\":\"f_drain\",\"oracleId\":\"f_drain\",\"name\":\"Drain\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"targetPlayer\",\"effects\":[{\"node\":\"loseLife\",\"amount\":2,\"target\":{\"mode\":\"target\",\"of\":\"player\"}}]}}";
        var over = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + drain + "]}");
        Assert.True(over.Get("f_drain").Supported, "loads: " + over.Get("f_drain").UnsupportedReason);
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        merged["f_drain"] = over.Get("f_drain");
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = 3101, Cards = new CardDatabase(merged.Values),
            Decklists = new List<List<string>> { TestHelpers.Deck(("forest", 24), ("f_drain", 16)), TestHelpers.Deck(("forest", 40)) },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.DrawUntilHas(eng, 0, "f_drain");
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int c = TestHelpers.HandCardOf(eng, 0, "f_drain");
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == c), "offered (it has legal targets: players)");
        int life = eng.State.Players[1].Life;
        TestHelpers.Cast(eng, 0, c, fixedTarget: 1);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life - 2, eng.State.Players[1].Life, "the target player loses 2");
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
    }

    /// <summary>800.4a: a spell on the stack whose object the leaving player owns ceases to exist even when another player
    /// controls it (the applier used to keep the item with a dangling source; fuzz seed 964 reached it through a copy).</summary>
    [MtgTest]
    public static void Test_Fix031_LeaverOwnedSpell_LeavesTheStack()
    {
        var eng = TestHelpers.New2P(3102);
        TestHelpers.KeepAllMulligans(eng);
        var s = eng.State;
        int oid = s.NextObjectId, sid = s.NextStackId;
        var obj = new GameObject(oid, "divination", 1, 0, Zone.Stack, false, 0, 0, s.TurnNumber, false, true);
        s = s with
        {
            Objects = s.Objects.Add(oid, obj), NextObjectId = oid + 1, NextStackId = sid + 1,
            Stack = s.Stack.Add(new StackItem(sid, StackItemKind.Spell, "divination", 0, oid, ImmutableArray<Target>.Empty)),
        };
        var after = EventApplier.Apply(s, new PlayerLeftEvent(1, 1));
        Assert.False(after.Stack.Any(it => it.StackId == sid), "owned by the leaver: the spell left with its object");
        Assert.False(after.Objects.ContainsKey(oid), "its object is gone");
    }
}
