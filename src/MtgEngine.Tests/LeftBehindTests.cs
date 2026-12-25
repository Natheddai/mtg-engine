using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>What a player who left still controlled is exiled (800.4a, 800.4c; D111). The two ways a card gives such a permanent are in HideawayTests. Every scenario ends with Finish: ValidateState and replay.</summary>
public static class LeftBehindTests
{
    private static void Without(Action run) { run(); GameEngine.TestLeftBehindStays = true; try { B1ProtectionTests.Fails(run, "the leaver's stolen permanent stays"); } finally { GameEngine.TestLeftBehindStays = false; } }
    /// <summary>This player's permanent, put onto the battlefield under somebody else's control (110.2a). Returns the new object.</summary>
    internal static int Under(GameEngine eng, int id, int by)
    {
        var o = O(eng, id); var n = o with { Id = eng.State.NextObjectId, ControllerIndex = by, Zone = Zone.Battlefield, EnteredTurnNumber = eng.State.TurnNumber };
        eng.TestFact(new ObjectMovedZoneEvent(0, id, n, o.Zone, null, "test: under another player's control", Lki(o))); return n.Id;
    }
    private static LastKnownInfo Lki(GameObject o) => new(o.DefinitionId, o.OwnerIndex, o.ControllerIndex, o.Tapped, 0, 0, 0, 0, false);
    private static int On(GameEngine eng, string id, int owner) => eng.State.Battlefield.First(x => O(eng, x).DefinitionId == id && O(eng, x).OwnerIndex == owner);
    private static List<ObjectMovedZoneEvent> Exiled(GameEngine eng) => eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.Reason.StartsWith("800.4a", StringComparison.Ordinal)).ToList();
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);

    /// <summary>800.4a: a nontoken and a token, both exiled at once, others' "leaves" triggers see it; what the leaver owned is just gone, what an effect gave them goes back.</summary>
    [MtgTest]
    public static void Test_LeftBehind_ExiledAtOnce()
        => Without(() =>
        {
            var eng = Game(3, 3, new[] { (0, Bear), (0, "z_big"), (0, "z_wall"), (1, Bear), (2, "z_wall") });
            int a = Under(eng, On(eng, Bear, 0), 1), b = Under(eng, On(eng, "z_big", 0), 1), wall = On(eng, "z_wall", 0); eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, Bear, 0, 1, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "test", null));
            Steal(eng, wall, 1); eng.LeavePlayer(1); Settle(eng);
            Assert.Equal(3, Exiled(eng).Count, "exiled"); Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).ControllerIndex == 1) && eng.State.Battlefield.Contains(wall) && eng.State.Exile.Count(x => O(eng, x).OwnerIndex == 0) == 2, "the token ceased (111.7), the stolen Wall went back");
            Assert.True(eng.Log.OfType<PlayerLeftEvent>().Single().Seq + 1 == Exiled(eng)[0].Seq, "straight after"); Finish(eng);
        });

    /// <summary>800.4c: while a third player controls it through an effect it stays; when that effect ends it is exiled.</summary>
    [MtgTest]
    public static void Test_LeftBehind_ThirdPlayer()
        => Without(() =>
        {
            var eng = Game(3, 4, new[] { (0, Bear) }); int a = Under(eng, On(eng, Bear, 0), 1); Steal(eng, a, 2);
            eng.LeavePlayer(1); Settle(eng); Assert.True(eng.State.Battlefield.Contains(a) && Exiled(eng).Count == 0, "player 2's now");
            eng.TestFact(new ContinuousExpiredEvent(0, eng.State.ContinuousEffects.Single(e => e.Node == "setController").Id, "test: it ends")); Settle(eng);
            Assert.True(!eng.State.Battlefield.Contains(a) && Exiled(eng).Count == 1, "then exiled"); Finish(eng);
        });

    /// <summary>A player who loses, not only one who concedes: stolen permanents, one of them attacking, and a stolen card on the stack.</summary>
    [MtgTest]
    public static void Test_LeftBehind_Loses()
        => Without(() =>
        {
            var eng = Game(3, 3, new[] { (0, Bear), (0, "z_big") }, "z_wall"); int a = Under(eng, On(eng, Bear, 0), 1), b = Under(eng, On(eng, "z_big", 0), 1);
            var card = O(eng, TestHelpers.HandCardOf(eng, 0, "z_wall")); int sid = eng.State.NextObjectId; // cast by player 1, owned by player 0
            eng.TestFact(new ObjectMovedZoneEvent(0, card.Id, card with { Id = sid, ControllerIndex = 1, Zone = Zone.Stack }, Zone.Hand, null, "cast", Lki(card)), true);
            eng.TestFact(new SpellCastEvent(0, eng.State.NextStackId, 1, "z_wall", sid, ImmutableArray<Target>.Empty), true);
            Assert.True(eng.State.Stack.Length == 1 && eng.State.Stack[0].ControllerIndex == 1, "setup: on the stack"); eng.TestSetLife(1, 0); Settle(eng);
            Assert.True(!eng.State.Players[1].IsAlive && eng.State.Stack.IsEmpty && !eng.State.Objects.ContainsKey(sid), "lost, the spell is gone"); Assert.Equal("z_big,z_two,z_wall", string.Join(",", eng.State.Exile.Select(x => O(eng, x).DefinitionId).OrderBy(x => x, StringComparer.Ordinal)), "exiled"); Finish(eng);
        });

    /// <summary>In combat: it attacks for the player who dies from damage in that combat; it leaves combat and deals nothing more.</summary>
    [MtgTest]
    public static void Test_LeftBehind_DiesInCombat()
        => Without(() =>
        {
            var eng = Game(3, 3, new[] { (0, "z_wall"), (1, "z_big") }); int a = Under(eng, On(eng, "z_big", 1), 0); Rested(eng); int life = Life(eng, 2);
            Attacks(eng, 0, (a, 2)); LeaveForced.Until(eng, e => e.State.Step == TurnStep.DeclareBlockers && e.Pending is PriorityActionRequest); eng.TestSetLife(0, 0); LeaveForced.Until(eng, e => e.State.Step == TurnStep.Main2 || e.State.ActivePlayer != 0);
            Assert.True(!eng.State.Battlefield.Contains(a) && Exiled(eng).Count == 1 && Life(eng, 2) == life, "exiled, no damage"); Finish(eng);
        });

    /// <summary>903.9a: a stolen commander is exiled, and its owner is then asked about the command zone.</summary>
    [MtgTest]
    public static void Test_LeftBehind_Commander()
    {
        var eng = BoardOn(CombatCards.Db(), 5, new[] { 0, 0, 0 }, Array.Empty<(int, string)>(), Array.Empty<string>(), new List<List<string>> { new() { "z_elder" }, new(), new() });
        int c = Under(eng, eng.State.Command.Single(x => O(eng, x).DefinitionId == "z_elder"), 1); eng.LeavePlayer(1);
        LeaveForced.Until(eng, e => e.Pending is CommanderZoneChoiceRequest); var q = (CommanderZoneChoiceRequest)eng.Pending!; Assert.True(q.PlayerIndex == 0 && O(eng, q.ObjectId).Zone == Zone.Exile, "its owner is asked, from exile");
        Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(q.RequestId, 0, true))); Assert.True(eng.State.Command.Any(x => O(eng, x).DefinitionId == "z_elder"), "back in the command zone"); Finish(eng);
    }
}
