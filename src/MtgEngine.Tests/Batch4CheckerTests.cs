using System.IO;
using System.Linq;
using System.Text.Json;

namespace MtgEngine.Tests;

/// <summary>0.3.42 (batch 4 walkthrough §11): checker findings and Play ride-alongs.</summary>
public static class Batch4CheckerTests
{
    private static string Outcome(string json, out string reason)
    {
        using var doc = JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results")[0];
        reason = r.GetProperty("reason").GetString()!;
        return r.GetProperty("outcome").GetString()!;
    }

    /// <summary>Mox Jasper ("activate only if you control a Dragon", 602.5): the checker stocks a synthesized Dragon before it
    /// activates, so the card passes; with the helper ablated the activation is refused and the card fails, as before 0.3.42.</summary>
    [MtgTest]
    public static void Test_B4_Checker_MoxJasper_ActivateIfGateMet()
    {
        string json = File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b4-fix-mox-jasper.json"));
        Assert.Equal("pass", Outcome(json, out var why), why);
        Assert.True(why.Contains("activate"), "the ability is activated, not skipped: " + why);
        CheckCard.TestActivateGateAblation = true;
        try
        {
            Assert.Equal("fail", Outcome(json, out var ab), ab);
            Assert.True(ab.Contains("activation condition not met (602.5)"), ab);
        }
        finally { CheckCard.TestActivateGateAblation = false; }
    }

    /// <summary>An activateIf no helper can meet (an opponent controlling three or more creatures) is not applicable: the
    /// card passes with that verdict instead of failing the smoke.</summary>
    [MtgTest]
    public static void Test_B4_Checker_ActivateIf_Unmeetable_NotApplicable()
    {
        string json = File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b4-fix-mox-jasper.json"))
            .Replace("\"activateIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}}",
                     "\"activateIf\":{\"condition\":\"controls\",\"atLeast\":3,\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}}");
        Assert.True(json.Contains("\"atLeast\":3"), "the test file still has Mox Jasper's gate");
        Assert.Equal("pass", Outcome(json, out var why), why);
        Assert.True(why.Contains("not applicable"), why);
    }

    /// <summary>Play O-23 (seed 10 of the bot run), investigated: with every land tapped and the pool empty, an Equipment already
    /// on Dwarven Mauler ("equip abilities that target this creature cost {2} less") is offered as payable, because equip onto the
    /// Mauler costs {0}; Dáin is not among the targets because equip onto him costs {2} and nothing can pay it (601.2c, D68). Equip
    /// onto the creature it is already on is legal and does nothing (701.3b): no attach event. With mana, Dáin is offered
    /// (Test_MP_CollarOntoDain_WithMaulerOut_TapsWhilePaying). No engine defect: the loop was the bot's (Play fixed it in bot-v1).</summary>
    [MtgTest]
    public static void Test_B4_PlayO23_FreeEquipOntoItsHost_DainNeedsMana()
    {
        var eng = ManaDuringPaymentTests.Board(8401, new[] { "dain_of_the_ancient_halls", "dwarven_mauler", "basilisk_collar" });
        int dain = ManaDuringPaymentTests.Mine(eng, "dain_of_the_ancient_halls"), mauler = ManaDuringPaymentTests.Mine(eng, "dwarven_mauler"),
            collar = ManaDuringPaymentTests.Mine(eng, "basilisk_collar");
        var tr = ManaDuringPaymentTests.StartEquip(eng, collar);
        ManaDuringPaymentTests.Target(eng, tr, mauler);
        ManaDuringPaymentTests.PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(mauler, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "setup: the Collar is on the Mauler");
        int turn = eng.State.TurnNumber;
        TestHelpers.PlayLandThenTapAll(eng, 0);
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.Stack.IsEmpty && e.State.TurnNumber == turn && e.State.Step == TurnStep.Main2);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "the pool is empty");
        Assert.Equal(0, eng.State.Battlefield.Count(x => eng.State.Objects[x].ControllerIndex == 0 && eng.State.Objects[x].DefinitionId == "plateau"
            && !eng.State.Objects[x].Tapped), "every land is tapped");
        var eq = ManaDuringPaymentTests.Prio(eng).Available.Single(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == collar);
        Assert.True(eq.Payable, "equip is payable with no mana: onto the Mauler it costs {0}");
        var tr2 = ManaDuringPaymentTests.StartEquip(eng, collar);
        Assert.True(tr2.Options.Any(o => o.Id == mauler), "the Mauler (its host) is a legal target (702.6a)");
        Assert.True(!tr2.Options.Any(o => o.Id == dain), "Dáin is not offered: equip onto him costs {2} and nothing pays it (601.2c, D68)");
        int mark = eng.Log.Count;
        ManaDuringPaymentTests.Target(eng, tr2, mauler);
        ManaDuringPaymentTests.PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(!eng.Log.Skip(mark).OfType<AttachedEvent>().Any(), "attaching to its own host does nothing (701.3b)");
        Assert.Equal(mauler, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "still on the Mauler");
        CostModifierTests.Finish(eng);
    }
}
