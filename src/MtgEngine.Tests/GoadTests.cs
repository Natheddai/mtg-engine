using System;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Goad (701.15) and attack requirements (508.1d), "a historic spell" (700.6) and "once each turn" for a cast trigger (603.2d), D105: Glóin, Dwarf Emissary. [wotc] = a Wizards ruling with its
/// date. Every scenario ends with ValidateState and replay (Done).</summary>
public static class GoadTests
{
    private const string Treasure = Gloin + "::token::0";
    private static void With(GameEngine.GoadAblation a, Action run) { GameEngine.TestGoadAblation = a; try { run(); } finally { GameEngine.TestGoadAblation = 0; } }
    private static void Mark(GameEngine eng, int id, int by) => eng.TestFact(new PermanentGoadedEvent(0, id, by));
    private static string By(GameEngine eng, int id) => string.Join(",", Goad.Players(O(eng, id).GoadedBy));
    /// <summary>What the request says that player 0's Bear must do ("-": nothing), and which declarations are accepted: "home" and each player. One game for each try.</summary>
    private static void Asked(string what, string must, string legal, int players, int[] goadedBy, (int, string)[]? more = null, Action<GameEngine, int>? then = null)
    {
        string said = "", ok = "";
        foreach (int d in Enumerable.Range(0, players))
        {
            var eng = Game(105200, players, (more ?? Array.Empty<(int, string)>()).Prepend((0, Bear)).Append((0, "z_big")).ToArray()); int b = One(eng, Bear, 0); foreach (int by in goadedBy) Mark(eng, b, by); then?.Invoke(eng, b);
            var q = Declares(eng, 0); var a = q.LegalAttackers.FirstOrDefault(x => x.CreatureId == b); said = a?.MustAttack is { } m ? string.Join(",", m) : "-"; Assert.Equal(said == "-" ? "" : $"{b}>{said[0]}", string.Join(" ", (q.Suggested?.ToArray() ?? Array.Empty<AttackAssignment>()).Select(x => $"{x.AttackerId}>{x.DefenderPlayerIndex}")), what + ": the suggestion");
            var r = Attack(eng, 0, d == 0 ? Array.Empty<(int, int)>() : new[] { (b, d) }); if (r.Ok) { ok += "," + (d == 0 ? "home" : d); if (GameEngine.TestGoadAblation == 0) Done(eng); } else Assert.True(a == null || r.Rejection!.Reason.Contains("508.1d", StringComparison.Ordinal), what + ": " + r.Rejection);
        }
        Assert.Equal((must, legal), (said, ok.TrimStart(',')), what);
    }
    private static int CastIt(GameEngine eng, string id) { int h = Put(eng, 0, id, Zone.Hand); TestHelpers.Cast(eng, 0, h, null); return eng.State.Stack.Last(i => i.DefinitionId == id).StackId; }
    private static int Placed(GameEngine eng) => eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == Gloin);

    [MtgTest]
    public static void Test_Gloin_LoadsAndSaysItsText()
    {
        string json = AuraTests.Shape(Files[2]), says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json)), card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(); var oracle = new ManifestOracle(DslCapabilities.ToJson());
        Assert.True(oracle.Check(card, "0.46").Supported && !oracle.Check(card, "0.45").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.46\"", "\"0.45\"")).All.First().Supported, "from v0.46"); Assert.True(CheckCard.RunJson(json).Contains("\"pass\"", StringComparison.Ordinal), "check-card");
        foreach (var part in new[] { "Whenever you cast a historic spell, create a Treasure token. This ability triggers only once each turn.", "{T}, Sacrifice a Treasure: Goad target creature." }) Assert.True(says.Contains(part, StringComparison.Ordinal), says);
    }

    [MtgTest]
    public static void Test_Goad_NearMisses_Refused()
    {
        string goad = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"goad\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}", life = "{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}";
        string cast = "{\"kind\":\"triggered\",\"limit\":\"oncePerTurn\",\"trigger\":{\"on\":\"castSpell\",\"source\":{\"of\":\"spell\",\"controller\":\"you\",\"historic\":true}},\"effects\":[" + life + "]}";
        Refused(("a trigger", goad.Replace("activated\",\"costs\":[{\"cost\":\"tap\"}]", "triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}}")), ("each creature", goad.Replace("\"mode\":\"target\"", "\"mode\":\"each\"")), ("only an opponent's", goad.Replace("\"of\":\"permanent\"", "\"of\":\"permanent\",\"controller\":\"opponent\"")),
            ("beside another effect", goad.Replace("[{\"node\":\"goad\"", "[" + life + ",{\"node\":\"goad\"")), ("an artifact", goad.Replace("\"Creature\"", "\"Artifact\"")), ("twice each turn", cast.Replace("oncePerTurn", "twicePerTurn")), ("once each turn, attacks", cast.Replace("castSpell", "attacks")), ("not historic: a number", cast.Replace("\"historic\":true", "\"historic\":1")));
    }

    /// <summary>700.6, 603.2d, 601.2i; [wotc] 2023-06-16: an artifact or a legendary spell, one that is both once (no Saga loads yet); the first each turn, on a new turn again; the Treasure comes before the spell resolves
    /// and also when it is countered; not for another spell, a legendary land or an opponent's spell.</summary>
    [MtgTest]
    public static void Test_Gloin_HistoricSpells()
    {
        foreach (var (id, want) in new[] { ("z_rock2", 1), ("z_elder", 1), (CopyKing, 1), (Bear, 0) })
        {
            var eng = Game(105210, 2, new[] { (0, Gloin) }, id, "z_rock2", "z_no"); TestHelpers.TapAllLands(eng, 0); int spell = CastIt(eng, id); Assert.Equal(want, Placed(eng) + eng.State.QueuedTriggers.Length, id); if (want == 0) { Settle(eng); Assert.Equal(0, Tokens(eng, Treasure).Count, id); Done(eng); continue; }
            LeaveForced.Until(eng, e => Tokens(e, Treasure).Count == 1); Assert.True(eng.State.Stack.Any(i => i.StackId == spell), id + ": before the spell resolves"); int no = Put(eng, 0, "z_no", Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, no, spell); Settle(eng);
            Assert.True(eng.State.Battlefield.All(x => O(eng, x).DefinitionId != id) && Tokens(eng, Treasure).Count == 1, "countered; the Treasure stays"); CastIt(eng, "z_rock2"); Settle(eng); Assert.Equal((1, 1), (Placed(eng), Tokens(eng, Treasure).Count), "once each turn");
            Rested(eng); TestHelpers.TapAllLands(eng, 0); CastIt(eng, "z_rock2"); Settle(eng); Assert.Equal(2, Placed(eng), "a new turn"); Done(eng);
        }
        var g = Game(105211, 2, new[] { (0, Gloin) }, "z_legend_land"); Put(g, 0, "z_legend_land"); Settle(g); Assert.Equal(0, Placed(g), "a land isn't cast"); Done(g);
    }
    private const string CopyKing = "z_king";

    /// <summary>701.15a, 602.2: {T} and a Treasure are paid, the target is marked, everyone sees it, and on its controller's turn it must attack somebody else; a declaration without it is refused with the reason.</summary>
    [MtgTest]
    public static void Test_Gloin_GoadsWithATreasure()
    {
        var eng = Game(105220, 3, new[] { (0, Gloin), (1, Bear), (1, "z_big"), (2, "z_wall") }, "z_rock2"); int g = One(eng, Gloin, 0), b = One(eng, Bear, 1), big = One(eng, "z_big", 1); TestHelpers.TapAllLands(eng, 0); CastIt(eng, "z_rock2"); Settle(eng);
        Ok(ActivatedAbilityTests.Act(eng, 0, g, 0, target: b)); Assert.True(O(eng, g).Tapped && Tokens(eng, Treasure).Count == 0, "both costs paid"); Settle(eng); Assert.Equal(("0", ""), (By(eng, b), By(eng, big)), "that creature");
        Assert.Equal("0", string.Join(",", eng.ViewFor(2).Battlefield.Single(p => p.ObjectId == b).GoadedBy!.Value), "everyone sees who goaded it"); var q = Declares(eng, 1); Assert.Equal("2", string.Join(",", q.LegalAttackers.Single(a => a.CreatureId == b).MustAttack!.Value), "player 1 must send it at player 2");
        Assert.True(q.LegalAttackers.Single(a => a.CreatureId == big).MustAttack == null, "the other is free"); var no = Attack(eng, 1, (big, 0)); Assert.True(!no.Ok && no.Rejection!.Reason.Contains("goaded", StringComparison.Ordinal), "refused: " + no.Rejection); Attacks(eng, 1, (big, 0), (b, 2)); Done(eng);
    }

    /// <summary>508.1d, 701.15b-c; [wotc] 2023-06-16: as many requirements as it can: another player than each who goaded it; both: either of them; the only one left: that one. Paying is never required, but allowed where it
    /// obeys as many. One that can't attack stays home. Ablations: the marks aren't read; a cost counts as "able".</summary>
    [MtgTest]
    public static void Test_Goad_WhomItMustAttack()
    {
        Asked("nobody", "-", "home,1,2", 3, new int[0]); Asked("by one of two", "2", "2", 3, new[] { 1 }); Asked("by both", "1,2", "1,2", 3, new[] { 1, 2 }); Asked("by the only opponent", "1", "1", 2, new[] { 1 }); Asked("by two of three", "3", "3", 4, new[] { 1, 2 });
        Asked("the other costs {2}", "1,2", "1,2", 3, new[] { 1 }, new[] { (2, Prison) }); Asked("the goader costs {2}", "2", "2", 3, new[] { 1 }, new[] { (1, Prison) }); Asked("by both, one costs {2}", "1,2", "1,2", 3, new[] { 1, 2 }, new[] { (2, Prison) });
        Asked("everyone costs {2}", "-", "home,1,2", 3, new[] { 1 }, new[] { (1, Prison), (2, Prison) });
        Asked("tapped", "-", "home", 3, new[] { 1 }, then: (e, b) => e.TestFact(new ObjectTappedEvent(0, b, true)));
        With(GameEngine.GoadAblation.MarksNotRead, () => Asked("ablation: not read", "-", "home,1,2", 3, new[] { 1 })); With(GameEngine.GoadAblation.CostsIgnored, () => Asked("ablation: costs", "2", "2", 3, new[] { 1 }, new[] { (1, Prison), (2, Prison) }));
        var eng = Game(105201, 3, new[] { (0, "z_wall"), (0, "z_big") }); int wall = One(eng, "z_wall", 0), late = Put(eng, 0, "plateau"); _ = late; Mark(eng, wall, 1); Attacks(eng, 0); Done(eng); // a defender
        eng = Game(105202, 3, new[] { (0, "z_big") }, Bear); Mark(eng, Put(eng, 0, Bear), 1); Attacks(eng, 0); Done(eng); // summoning sick (302.6)
        eng = Game(105203, 3, new[] { (0, Bear), (0, "z_big"), (2, Prison) }); int b = One(eng, Bear, 0), life = Life(eng, 2); Mark(eng, b, 1); Mark(eng, One(eng, "z_big", 0), 2); Assert.True(!Attack(eng, 0, (b, 2)).Ok, "each of them must"); Attacks(eng, 0, (b, 2), (One(eng, "z_big", 0), 1)); // pays
        var pay = (AttackCostRequest)eng.Pending!; Ok(eng.SubmitDecision(new AttackCostResponse(pay.RequestId, 0, pay.Suggested))); At(eng, TurnStep.Main2); Assert.Equal(life - 2, Life(eng, 2), "paid and attacked"); Done(eng);
    }

    /// <summary>701.15a-d, 400.7, 800.4m, 500.7; [wotc] 2023-06-16: until the goading player's next turn, in every combat until then, whoever controls it; the same player again adds nothing; it isn't copied and goes with the object. The
    /// one who goaded it left: until their turn would have begun. Ablation: it never ends.</summary>
    [MtgTest]
    public static void Test_Goad_HowLong()
    {
        foreach (var (ablation, after) in new[] { (GameEngine.GoadAblation.None, ""), (GameEngine.GoadAblation.NeverEnds, "0") }) With(ablation, () =>
        {
            var e = Game(105230, 3, new[] { (1, Bear) }); int b = One(e, Bear, 1), t = e.State.TurnNumber; Mark(e, b, 0); At(e, TurnStep.Main1, t + 2); Assert.Equal("0", By(e, b), "two turns later"); At(e, TurnStep.Main1, t + 3); Assert.Equal(after, By(e, b), $"player 0's next turn: {ablation}"); if (ablation == 0) Done(e);
        });
        var eng = Game(105231, 3, new[] { (0, Bear), (0, "z_big") }); int bear = One(eng, Bear, 0), turn = eng.State.TurnNumber; Mark(eng, bear, 1); Mark(eng, bear, 2); eng.TestFact(new ExtraPhaseAddedEvent(0, 0)); Attacks(eng, 0, (bear, 1)); LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest || e.State.Step > TurnStep.DeclareAttackers);
        eng.TestFact(new ObjectTappedEvent(0, bear, false)); LeaveForced.Until(eng, e => e.State.Step == TurnStep.EndOfCombat); Assert.True(!Attack(eng, 0).Ok && eng.State.TurnNumber == turn, "the second combat of the turn as well"); At(eng, TurnStep.Main1, turn + 1); Assert.Equal("2", By(eng, bear), "player 1's turn: only theirs has ended"); Done(eng);
        eng = Game(105232, 3, new[] { (0, Bear) }); bear = One(eng, Bear, 0); turn = eng.State.TurnNumber; Mark(eng, bear, 2); Steal(eng, bear, 1); At(eng, TurnStep.Main1, turn + 1); Assert.Equal("2", By(eng, bear), "stolen: still"); LeaveForced.Until(eng, e => e.State.TurnNumber > turn + 1); Assert.Equal("", By(eng, bear), "until player 2's turn"); Done(eng);
        eng = Game(105233, 3, new[] { (0, Bear) }); bear = One(eng, Bear, 0); turn = eng.State.TurnNumber; Mark(eng, bear, 2); eng.TestFact(new ExtraTurnAddedEvent(0, 0)); eng.LeavePlayer(2); At(eng, TurnStep.Main1, turn + 1); Assert.Equal((0, "2"), (eng.State.ActivePlayer, By(eng, bear)), "an extra turn passes nobody");
        At(eng, TurnStep.Main1, turn + 2); Assert.Equal((1, "2"), (eng.State.ActivePlayer, By(eng, bear)), "player 1's"); At(eng, TurnStep.Main1, turn + 3); Assert.Equal((0, ""), (eng.State.ActivePlayer, By(eng, bear)), "where player 2's would have begun"); Done(eng);
        eng = Game(105234, 3, new[] { (0, Bear), (0, Helm) }); bear = One(eng, Bear, 0); Mark(eng, bear, 1); Attach(eng, One(eng, Helm, 0), bear); OnStack(eng, Helm); Settle(eng); int copy = Tokens(eng, Bear).Single(); Assert.Equal(("1", ""), (By(eng, bear), By(eng, copy)), "a copy isn't goaded (707.2)");
        Attacks(eng, 0, (bear, 2)); Assert.Equal("", By(eng, Bounce(eng, bear)), "a new object (400.7)"); Done(eng);
    }
    private static int Bounce(GameEngine eng, int id) { eng.TestMoveObject(id, Zone.Hand); return Put(eng, 0, Bear); }

    /// <summary>701.15b, 508.1d: a creature that has changed hands must attack for its new controller; goaded by its own controller, it attacks someone.</summary>
    [MtgTest]
    public static void Test_Goad_ChangesHands()
    {
        var eng = Game(105240, 3, new[] { (0, Gloin), (2, Bear), (0, "z_rock2") }, CopyKing); int b = One(eng, Bear, 2), turn = eng.State.TurnNumber; Mark(eng, b, 0); Steal(eng, b, 1); At(eng, TurnStep.Main1, turn + 1); var q = Declares(eng, 1); Assert.Equal("2", string.Join(",", q.LegalAttackers.Single(a => a.CreatureId == b).MustAttack!.Value), "for player 1, at player 2");
        Assert.True(!Attack(eng, 1).Ok && !Attack(eng, 1, (b, 0)).Ok, "neither home nor player 0"); Attacks(eng, 1, (b, 2)); Done(eng);
        Asked("by its controller", "1,2", "1,2", 3, new[] { 0 });
    }

    /// <summary>I24, 508.1d: the preview of another seat's combat refuses a proposal that leaves a goaded creature home, with the engine's reason, and gives the game's result for a legal one.</summary>
    [MtgTest]
    public static void Test_Goad_Preview()
    {
        var eng = Game(105250, 2, new[] { (0, Bear), (0, "z_big"), (1, Bear) }); int b = One(eng, Bear, 0), big = One(eng, "z_big", 0), foe = One(eng, Bear, 1); Mark(eng, b, 1); Mark(eng, foe, 0);
        var bad = PreviewTests.Preview(eng, 1, PreviewTests.Attack(0, new[] { (big, 1) })); Assert.True(!bad.Legal && bad.Rejection!.Contains("508.1d", StringComparison.Ordinal), "refused: " + bad.Rejection);
        var good = PreviewTests.Preview(eng, 1, PreviewTests.Attack(0, new[] { (b, 1) })); Assert.True(good.Legal && good.Players[1].CombatDamageTaken == 2, "legal: " + good.Rejection);
        // from player 1's seat, looking past player 0's combat: player 0's Bear attacks as it must
        var later = PreviewTests.Preview(eng, 1, PreviewTests.Attack(1, new[] { (foe, 0) })); Assert.True(later.Legal && later.Choices.Any(c => c.Rule == "508.1d" && c.Seat == 0), "player 0's forced attack is named: " + later.Rejection + " " + string.Join(";", later.Choices)); Done(eng);
    }
}
