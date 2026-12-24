using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using MtgEngine; using static MtgEngine.Tests.AuraTests;
namespace MtgEngine.Tests;
public static partial class PlayFromExileTests
{
    // A damage source that has left keeps the colours it last had (608.2h, 113.7a; D100). Until 0.3.66 it had none.
    private static CardDatabase? _goneDb;
    private static GameEngine Gone(string mine)
    {
        if (_goneDb == null)
        {
            var all = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var d in DslLoader.LoadFromJson(File43(
                C("p_reddies", "Creature", ",\"colors\":[\"R\"]" + PT, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":{\"of\":\"any\",\"mode\":\"target\"}}]}"),
                C("p_prored", "Creature", PT, "{\"kind\":\"keyword\",\"keyword\":\"protection\",\"from\":{\"colors\":[\"R\"]}}"),
                C("p_dies", "Creature", PT, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":{\"of\":\"any\",\"mode\":\"target\"}}]}"),
                C("p_redpaint", "Enchantment", "", "{\"kind\":\"static\",\"static\":\"changeColors\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"colors\":[\"R\"],\"duration\":\"whileSourceRemains\"}"))).All) { if (!d.Supported) throw new Exception(d.UnsupportedReason); all[d.Id] = d; }
            _goneDb = new CardDatabase(all.Values);
        }
        var was = Db(); _db = _goneDb; try { return Game(mine); } finally { _db = was; }
    }
    private static AbilityTargetsRequest Dies(GameEngine eng, string id = "p_reddies")
    {
        eng.TestMoveObject(On(eng, id), Zone.Graveyard);
        for (int i = 0; i < 20 && eng.Pending is not AbilityTargetsRequest; i++) { var p = (PriorityActionRequest)eng.Pending!; LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); }
        return (AbilityTargetsRequest)eng.Pending!;
    }
    /// <summary>608.2h, 113.7a: the red creature that died is still a red source you control: Torbran adds 2.</summary>
    [MtgTest] public static void Test_GoneSource_TorbranAdds()
    {
        var eng = Gone("torbran p_reddies"); var t = Dies(eng); LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1))))); Settle(eng);
        Assert.Equal(15, Life(eng, 1), "3, and Torbran's 2"); Done(eng);
    }
    /// <summary>702.16b: and a creature with protection from red can't be its target.</summary>
    [MtgTest] public static void Test_GoneSource_ProtectionFromRed()
    {
        var eng = Gone("p_reddies p_bear p_prored"); var t = Dies(eng); Assert.True(t.Options.Any(o => o.Id == On(eng, "p_bear")), "the other creature can");
        Assert.False(t.Options.Any(o => o.Id == On(eng, "p_prored")), "protection from red");
    }
    /// <summary>608.2h: the colours it last had, not the printed ones: a colourless creature that was red when it died, though it is not red in the graveyard.
    /// The colours are in the log only when they differ from the printed ones.</summary>
    [MtgTest] public static void Test_GoneSource_LastKnownNotPrinted()
    {
        void Play(string board, int life, bool logged)
        {
            var eng = Gone(board); var t = Dies(eng, "p_dies");
            LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1))))); Settle(eng);
            Assert.Equal(life, Life(eng, 1), board);
            Assert.Equal(logged, eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.LastKnown.DefinitionId == "p_dies" && m.FromZone == Zone.Battlefield).LastKnown.Colors != null, "colours logged: " + board); Done(eng);
        }
        Play("torbran p_dies", 17, false); Play("torbran p_redpaint p_dies", 15, true);
    }
    [MtgTest] public static void Test_GoneSource_Ablation_Colourless()
    {
        GameEngine.TestGoneSourceColourless = true;
        try
        {
            foreach (var t in new Action[] { Test_GoneSource_TorbranAdds, Test_GoneSource_ProtectionFromRed, Test_GoneSource_LastKnownNotPrinted })
            { bool threw = false; try { t(); } catch (Exception) { threw = true; } Assert.True(threw, "ablation: a gone source without colour passes " + t.Method.Name); }
        }
        finally { GameEngine.TestGoneSourceColourless = false; }
    }
}
