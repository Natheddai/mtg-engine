// PlayerApi 1.37.0 (D121; 601.2c, 602.2b): why a spell or an ability has no legal target.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;

public static class NoTargetTests
{
    private static string Why(GameEngine eng, int id, int seat = 0) => string.Join(" / ", (eng.ViewFor(seat).NoTargets?.ToArray() ?? Array.Empty<NoTargetView>()).Where(n => n.ObjectId == id).Select(n => n.Reason));
    private static bool Offered(GameEngine eng, int id) => ((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == id);
    private static void Settle(GameEngine eng)
    {
        for (int i = 0; eng.Pending is not PriorityActionRequest || !eng.State.Stack.IsEmpty; i++)
        {
            Assert.True(i < 200, $"setup: stuck on {eng.Pending}");
            if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng);
        }
        PassTo(eng, 0);
    }
    /// <summary>The offer is made again for the board as it is now: a round of passes on player 0's own turn, before anything is on the stack.</summary>
    private static void Again(GameEngine eng) { Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.Pass))); Settle(eng); }

    /// <summary>Frodo wears Lightning Greaves: the Soulcleaver can't be moved to him, and the reason is his shroud (702.18a). A creature without it: nothing to explain.</summary>
    [MtgTest] public static void Test_NoTarget_EquipWithOnlyAShroudedCreature()
    {
        var eng = BoardOn(TriggerLineTests.Db(), 12, new[] { 0, 0 }, new[] { (0, "tarrian_s_soulcleaver"), (0, "lightning_greaves"), (0, "whispersilk_cloak"), (0, "frodo_determined_hero"), (0, "b1_bear"), (1, "grizzly") }, Array.Empty<string>());
        int blade = One(eng, "tarrian_s_soulcleaver", 0), greaves = One(eng, "lightning_greaves", 0);
        eng.TestMoveObject(One(eng, "b1_bear", 0), Zone.Library);
        int frodo = One(eng, "frodo_determined_hero", 0); // his own trigger moves an Equipment to him: the Greaves
        for (int i = 0; i < 60 && eng.Pending is not AbilityTargetsRequest; i++) { if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng); }
        Assert.True(((AbilityTargetsRequest)eng.Pending!).Sentence!.StartsWith("Choose the target for Frodo, Determined Hero: Frodo, Determined Hero entered. Whenever Frodo, Determined Hero enters or attacks, ", StringComparison.Ordinal), "the target prompt says what happened too");
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, greaves))))); Settle(eng);
        Assert.Equal((int?)frodo, EffectHooks.HostOf(O(eng, greaves), eng.State)?.Id, "setup: he wears them");
        Assert.Equal("Frodo, Determined Hero would be a target, but has shroud.", Why(eng, blade)); Assert.False(Offered(eng, blade), "not offered, as before");
        var view = eng.ViewFor(0).NoTargets!.Value.Single(n => n.ObjectId == blade); var def = eng.Cards.Get("tarrian_s_soulcleaver");
        Assert.Equal(Describe.ActivatedSentence(def, def.Activated!.Single(a => a.Index == view.AbilityIndex), eng.Cards), view.Sentence, "which ability");
        Assert.Equal("", Why(eng, blade, 1), "not the other player's to use, and not their turn to act");
        GameEngine.TestNoTargetUnexplained = true;
        try { Again(eng); Assert.Equal("There is no creature you control to target.", Why(eng, blade), "ablation: the shroud isn't named"); } finally { GameEngine.TestNoTargetUnexplained = false; }
        eng.TestMoveObject(frodo, Zone.Library); Again(eng); Assert.Equal("There is no creature you control to target.", Why(eng, blade), "nobody at all");
        Put(eng, 0, "b1_bear"); Again(eng);
        Assert.Equal("", Why(eng, blade), "the Bears can carry it");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Spells: nothing there, hexproof (702.11b), protection from the spell's colour (702.16b), a spell on the stack; the list is the seat's own and never has what is on offer.</summary>
    [MtgTest] public static void Test_NoTarget_Spells()
    {
        var eng = BoardOn(TriggerLineTests.Db(), 13, new[] { 0, 0 }, new[] { (1, "b1_hoh") }, new[] { "b1_blackkill", "b1_redkill", "cancel" });
        eng.TestMoveObject(One(eng, "b1_hoh", 1), Zone.Library);
        int black = Put(eng, 0, "b1_blackkill", Zone.Hand), red = Put(eng, 0, "b1_redkill", Zone.Hand), no = Put(eng, 0, "cancel", Zone.Hand);
        Again(eng);
        Assert.Equal("There is no creature to target.", Why(eng, black)); Assert.Equal("There is no spell on the stack to target.", Why(eng, no));
        Put(eng, 1, "b1_hoh"); Again(eng);
        Assert.Equal("b1_hoh would be a target, but has protection from black.", Why(eng, black)); Assert.Equal("", Why(eng, red), "red can");
        Assert.True(((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == red), "and is on offer");
        Assert.Equal(null, eng.ViewFor(0).NoTargets!.Value.First(n => n.ObjectId == no).AbilityIndex, "a spell");
        Assert.True(eng.ViewFor(1).NoTargets == null, "nobody else is told what is in the hand");
        foreach (var n in eng.ViewFor(0).NoTargets!.Value) Assert.False(Offered(eng, n.ObjectId), "what is listed isn't on offer");
        CostModifierTests.Finish(eng);
    }
}
