using System;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.LastingCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"Creature spells you control can't be countered" (101.2, 701.6a, D106): Rhythm of the Wild. Every scenario ends with ValidateState and replay (Done).</summary>
public static class CantBeCounteredTests
{
    [MtgTest]
    public static void Test_CantBeCountered_NearMisses_Refused()
    {
        string s = Uncounter(",\"types\":[\"Creature\"]"); Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + C("y_ok", "Creature", "{1}", Body("Elf", 1, 1, ",\"abilities\":[" + s + "]")) + "]}").All.First().Supported, "as Rhythm has it");
        Refused(("each player", s.Replace("\"you\"", "\"eachPlayer\"")), ("permanents", s.Replace("\"of\":\"spell\"", "\"of\":\"permanent\"")), ("this turn", s.Replace("whileSourceRemains", "untilEndOfTurn")), ("no spells", s.Replace(",\"spells\":{\"of\":\"spell\",\"types\":[\"Creature\"]}", "")),
            ("with a while", Uncounter("", ",\"while\":{\"condition\":\"enduringStory\"}")));
    }

    /// <summary>[wotc] 2019-01-25: it can be the target; as the counterspell resolves, the creature spell stays and the counterspell goes to its owner's graveyard. Another kind of spell, an opponent's creature spell, and yours once Rhythm is gone are countered.</summary>
    private static void Countering()
    {
        foreach (var (what, id, gone, stays) in new[] { ("your creature spell", "y_free", false, true), ("your sorcery", "y_token", false, false), ("Rhythm left in response", "y_free", true, false) })
        {
            var eng = Play(106210, 2, new[] { (0, Rhythm) }, id, "z_no"); int spell = CastFree(eng, 0, id); int no = CastFree(eng, 1, "z_no", spell); if (gone) eng.TestMoveObject(One(eng, Rhythm, 0), Zone.Graveyard);
            LeaveForced.Until(eng, e => e.State.Stack.All(s => s.StackId != no)); Assert.Equal(stays, eng.State.Stack.Any(s => s.StackId == spell), what); Assert.True(eng.State.Players[1].Graveyard.Any(x => O(eng, x).DefinitionId == "z_no"), "the counterspell resolved"); FuzzTests.ValidateState(eng);
            Settle(eng); Assert.Equal(stays ? 1 : 0, All(eng, id, 0).Count, what + ": on the battlefield"); Done(eng);
        }
        var g = Play(106211, 2, new[] { (1, Rhythm) }, "y_free", "z_no"); int s2 = CastFree(g, 0, "y_free"); CastFree(g, 1, "z_no", s2); Settle(g); Assert.Equal(0, All(g, "y_free", 0).Count, "an opponent of Rhythm's player: countered"); Done(g);
    }
    [MtgTest]
    public static void Test_CantBeCountered_Counterspell() { Countering(); GameEngine.TestCounterable = true; try { B1ProtectionTests.Fails(Countering, "the static isn't read"); } finally { GameEngine.TestCounterable = false; } }

    /// <summary>702.21a: ward triggers and its payment is asked; not paid, the spell isn't countered and does what it does.</summary>
    private static void Warded(bool sure)
    {
        var eng = Play(106220, 2, sure ? new[] { (0, "y_sure"), (1, "y_warded") } : new[] { (1, "y_warded") }, "y_zap"); int w = One(eng, "y_warded", 1); CastFree(eng, 0, "y_zap", w); var q = Ask(eng); Assert.True(q is { PlayerIndex: 0 }, "the payment is asked");
        Ok(eng.SubmitDecision(new OptionalEffectResponse(q!.RequestId, 0, false))); Settle(eng); Assert.Equal(sure ? 2 : 0, O(eng, w).Damage, "damage"); Done(eng);
    }
    [MtgTest] public static void Test_CantBeCountered_Ward() { Warded(true); Warded(false); }
}
