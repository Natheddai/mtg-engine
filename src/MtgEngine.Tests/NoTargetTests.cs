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
        Assert.True(((AbilityTargetsRequest)eng.Pending!).Sentence!.StartsWith("Choose the target. Frodo, Determined Hero entered. Whenever Frodo, Determined Hero enters or attacks, ", StringComparison.Ordinal), "the target prompt says what happened too");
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

    /// <summary>What there is none of, in the words of the card: a card in any graveyard, a spell or ability that has a target.</summary>
    [MtgTest] public static void Test_NoTarget_AnyGraveyard_AndWhatHasATarget()
    {
        var eng = BoardOn(TriggerLineTests.Db(), 14, new[] { 0, 0 }, Array.Empty<(int, string)>(), new[] { "return_to_nature", "wylls_reversal" });
        int nature = Put(eng, 0, "return_to_nature", Zone.Hand), wyll = Put(eng, 0, "wylls_reversal", Zone.Hand);
        foreach (int id in eng.State.Players[1].Graveyard) eng.TestMoveObject(id, Zone.Library);
        Again(eng); foreach (int id in eng.State.Players[1].Graveyard.Concat(eng.State.Players[0].Graveyard)) eng.TestMoveObject(id, Zone.Library);
        PassTo(eng, 0);
        Assert.Equal("There is no artifact, enchantment, or card in a graveyard to target.", Why(eng, nature)); Assert.Equal("There is no spell or ability on the stack that has a target.", Why(eng, wyll));
    }
    /// <summary>The questions and stack lines that said too little or too much: "when you do" (603.12) has its sentence, a name isn't said twice, and a delayed ability says its sentence, not the whole card.</summary>
    [MtgTest] public static void Test_TriggerLines_WhenYouDo_NamesOnce_AndDelayed()
    {
        var db = TriggerLineTests.Db();
        string Asked(string card, params string[] others)
        {
            var eng = BoardOn(db, 15, new[] { 6, 6 }, others.Select(o => (1, o)).Append((0, "b1_bear")).ToArray(), new[] { card }); Put(eng, 0, card);
            for (int i = 0; i < 60 && eng.Pending is not AbilityTargetsRequest; i++) { if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng); }
            return (eng.Pending as AbilityTargetsRequest)?.Sentence ?? "nothing asked";
        }
        string saga = Asked("summon_yojimbo", "lightning_greaves", "whispersilk_cloak"); Assert.True(saga.StartsWith("Choose the target. Summon: Yojimbo entered. ", StringComparison.Ordinal), saga);
        string axe = Asked("dain_ironfoot", "lightning_greaves"); Assert.Equal("Choose the target for Dáin Ironfoot: Axe entered. When you do, attach it to target creature you control.", axe);
        string line = "";
        var hawk = BoardOn(db, 16, new[] { 6, 6 }, Array.Empty<(int, string)>(), new[] { "dragonhawk_fates_tempest" }); PassTo(hawk, 0); Put(hawk, 0, "dragonhawk_fates_tempest"); int turn = hawk.State.TurnNumber;
        for (int i = 0; i < 200 && line.Length == 0 && hawk.State.TurnNumber < turn + 3; i++)
        {
            if (hawk.State.Step == TurnStep.End && !hawk.State.Stack.IsEmpty) line = hawk.ViewFor(0).Stack[0].Description ?? "";
            else if (hawk.Pending is PriorityActionRequest p) Ok(hawk.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(hawk);
        }
        Assert.True(line.EndsWith("At the beginning of your next end step, Dragonhawk, Fate's Tempest deals 2 damage to each opponent for each of those cards that are still exiled.", StringComparison.Ordinal) && !line.Contains("Flying"), line);
    }
}
