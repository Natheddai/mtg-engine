using System;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"Whenever ~ attacks and isn't blocked" (509.3g) and "assigns no combat damage this turn" (510.1a), D105: Dwarven Vigilantes. [wotc] = a Wizards ruling with its date. Every scenario
/// ends with ValidateState and replay (Done).</summary>
public static class UnblockedTests
{
    private static void With(GameEngine.UnblockedAblation a, Action run) { GameEngine.TestUnblockedAblation = a; try { run(); } finally { GameEngine.TestUnblockedAblation = 0; } }
    private static int Triggers(GameEngine eng, string id, string name = "") => eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == id && e.TriggerName.Contains(name, StringComparison.Ordinal));

    [MtgTest]
    public static void Test_Vigilantes_LoadsAndSaysItsText()
        => LoadsAndSays(Files[1], "Whenever Dwarven Vigilantes attacks and isn't blocked, you may have Dwarven Vigilantes deal X damage to target creature.", "If you do, Dwarven Vigilantes assigns no combat damage this turn.");

    [MtgTest]
    public static void Test_Unblocked_NearMisses_Refused()
        => Refused(("another event", Strike.Replace("attacksUnblocked", "attacks").Replace("\"optional\":true,", "")), ("no \"may\"", Strike.Replace("\"optional\":true,", "")), ("whether or not you do", Strike.Replace(",\"ifYouDid\":true", "")), ("any target", Strike.Replace("\"types\":[\"Creature\"]", "\"types\":[\"Creature\",\"Artifact\"]")),
            ("a fixed number", Strike.Replace("{\"kind\":\"statOf\",\"of\":\"source\",\"stat\":\"power\"}", "2")), ("toughness", Strike.Replace("\"power\"", "\"toughness\"")), ("with no end", Strike.Replace("untilEndOfTurn", "indefinite")),
            ("the mark alone", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacksUnblocked\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"assignNoCombatDamage\",\"target\":{\"self\":true},\"duration\":\"untilEndOfTurn\"}]}"));

    /// <summary>509.3g; [wotc] 2013-04-15: it triggers once when no creature is declared as its blocker: when another attacker is blocked, when the defender declares none, and when they have none
    /// to declare. Blocked, it doesn't, also when the blocker has left. Ablation: a defender who has no creatures isn't looked at.</summary>
    [MtgTest]
    public static void Test_Vigilantes_WhenItTriggers()
    {
        foreach (var (what, ablation, want) in new (string, GameEngine.UnblockedAblation, int)[] { ("another blocked", 0, 1), ("none declared", 0, 1), ("no creatures", 0, 1), ("blocked", 0, 0), ("no creatures", GameEngine.UnblockedAblation.EmptyDeclarationSkipped, 0) }) With(ablation, () =>
        {
            var eng = Game(105100, 2, new[] { (0, Vigilantes), (0, Bear) }.Concat(what == "no creatures" ? Array.Empty<(int, string)>() : new[] { (1, "z_wall") }).ToArray()); int v = One(eng, Vigilantes, 0), bear = One(eng, Bear, 0); Attacks(eng, 0, (v, 1), (bear, 1));
            if (what != "no creatures") { int wall = One(eng, "z_wall", 1); if (what == "none declared") Blocks(eng, 1); else Blocks(eng, 1, (wall, what == "blocked" ? v : bear)); if (what == "blocked") eng.TestMoveObject(wall, Zone.Hand); }
            int turn = eng.State.TurnNumber; At(eng, TurnStep.Main2, turn); Assert.Equal(want, Triggers(eng, Vigilantes), $"{what} ({ablation})"); if (ablation == 0) Done(eng);
        });
    }

    /// <summary>510.1a, 500.8: after a yes it deals its power to the target and no combat damage in this combat or the next one this turn: no damage event at all; on the next turn it does again.
    /// Ablation: the mark isn't read.</summary>
    [MtgTest]
    public static void Test_Vigilantes_NoCombatDamageThisTurn()
    {
        foreach (var (ablation, first) in new[] { (GameEngine.UnblockedAblation.None, 0), (GameEngine.UnblockedAblation.MarkNotRead, 2) }) With(ablation, () =>
        {
            var eng = Game(105110, 2, new[] { (0, Vigilantes), (1, "z_big") }); int v = One(eng, Vigilantes, 0), big = One(eng, "z_big", 1), life = Life(eng, 1), turn = eng.State.TurnNumber; eng.TestFact(new ExtraPhaseAddedEvent(0, 0));
            Attacks(eng, 0, (v, 1)); Blocks(eng, 1); Target(eng, big); May(eng, true); Settle(eng); Assert.Equal(2, O(eng, big).Damage, "two damage"); LeaveForced.Until(eng, e => e.State.Step is TurnStep.EndOfCombat && e.Pending is PriorityActionRequest);
            Assert.Equal(life - first, Life(eng, 1), $"{ablation}"); if (ablation != 0) return; Assert.True(eng.ViewFor(1).Battlefield.Single(p => p.ObjectId == v).NoCombatDamage, "everyone sees it");
            eng.TestFact(new ObjectTappedEvent(0, v, false)); Attacks(eng, 0, (v, 1)); Assert.Equal(turn, eng.State.TurnNumber, "a second combat"); Blocks(eng, 1); Target(eng, big); May(eng, false); At(eng, TurnStep.Main2, turn);
            Assert.Equal((life, 2), (Life(eng, 1), O(eng, big).Damage), "declined, and still none this turn"); Rested(eng); Attacks(eng, 0, (v, 1)); Blocks(eng, 1); Target(eng, big); May(eng, false); At(eng, TurnStep.Main2); Assert.Equal(life - 2, Life(eng, 1), "two turns later it does"); Done(eng);
        });
    }

    /// <summary>510.1a, 510.4, 702.19: none in either damage step, with trample or first strike either.</summary>
    [MtgTest]
    public static void Test_Vigilantes_DoubleStrikeAndTrample()
    {
        foreach (var id in new[] { "z_double", "z_first" }) foreach (bool yes in new[] { true, false })
        {
            var eng = Game(105120, 2, new[] { (0, id), (1, "z_big") }); int v = One(eng, id, 0), big = One(eng, "z_big", 1), life = Life(eng, 1); Attacks(eng, 0, (v, 1)); Blocks(eng, 1); Target(eng, big); May(eng, yes); At(eng, TurnStep.Main2);
            Assert.Equal((life - (yes ? 0 : id == "z_double" ? 4 : 2), yes ? 2 : 0), (Life(eng, 1), O(eng, big).Damage), $"{id}, {(yes ? "yes" : "declined")}"); Done(eng);
        }
    }

    /// <summary>608.2b, 608.2h, 400.7: the target gone: the ability does nothing and it deals combat damage; it has more power by then: that much; it has left: its power as it last was; no creature anywhere to
    /// target but itself: it may hit itself.</summary>
    [MtgTest]
    public static void Test_Vigilantes_ChangedInResponse()
    {
        (GameEngine, int, int, int) Start(ulong seed) { var eng = Game(seed, 2, new[] { (0, Vigilantes), (1, "z_big") }); int v = One(eng, Vigilantes, 0), big = One(eng, "z_big", 1); Attacks(eng, 0, (v, 1)); Blocks(eng, 1); Target(eng, big); return (eng, v, big, Life(eng, 1)); }
        var (eng, v, big, life) = Start(105130); eng.TestMoveObject(big, Zone.Hand); At(eng, TurnStep.Main2); Assert.Equal(life - 2, Life(eng, 1), "target gone: combat damage as usual"); Done(eng);
        (eng, v, big, life) = Start(105131); eng.TestFact(new CounterChangedEvent(0, v, 1)); May(eng, true); At(eng, TurnStep.Main2); Assert.Equal((life, 3), (Life(eng, 1), O(eng, big).Damage), "its power as it resolves"); Done(eng);
        (eng, v, big, life) = Start(105132); eng.TestFact(new CounterChangedEvent(0, v, 1)); eng.TestMoveObject(v, Zone.Hand); May(eng, true); At(eng, TurnStep.Main2); Assert.Equal((life, 3), (Life(eng, 1), O(eng, big).Damage), "it has left: its last power"); Done(eng);
        eng = Game(105133, 2, new[] { (0, Vigilantes) }); v = One(eng, Vigilantes, 0); Attacks(eng, 0, (v, 1)); May(eng, true); Settle(eng); Assert.True(!OnBf(eng, v), "itself, for two"); Done(eng);
    }

    /// <summary>509.3g, 506.3: a creature that entered attacking (myriad) and isn't blocked triggers too, each once; each defender's blocks settle their own attackers (802.4a); "a creature you control" sees every one of yours.</summary>
    [MtgTest]
    public static void Test_Unblocked_EnteredAttacking_AndWatchers()
    {
        var eng = Game(105140, 3, new[] { (0, "z_many"), (0, "z_watch"), (0, Bear), (1, "z_wall") }); int m = One(eng, "z_many", 0), life = Life(eng, 0); Attacks(eng, 0, (m, 1), (One(eng, Bear, 0), 2)); May(eng, true); Settle(eng); Assert.Equal(1, Tokens(eng, "z_many").Count, "attacking player 2");
        Blocks(eng, 1, (One(eng, "z_wall", 1), m)); At(eng, TurnStep.Main2); Assert.Equal((life + 1 + 2, 1, 2), (Life(eng, 0), Triggers(eng, "z_many", "blocked"), Triggers(eng, "z_watch")), "the token, not the blocked card; the watcher for the token and the bear"); Done(eng);
    }

    /// <summary>707.2, 400.7: the mark isn't copied: Helm's token of Vigilantes that assign no combat damage this turn deals its own.</summary>
    [MtgTest]
    public static void Test_Vigilantes_CopiedByHelm()
    {
        var eng = Game(105150, 2, new[] { (0, Vigilantes), (0, Helm), (1, "z_big") }); int v = One(eng, Vigilantes, 0), life = Life(eng, 1); eng.TestFact(new CombatDamageWithheldEvent(0, v, eng.State.TurnNumber)); Attach(eng, One(eng, Helm, 0), v); OnStack(eng, Helm); Settle(eng);
        int t = Tokens(eng, Vigilantes).Single(); Attacks(eng, 0, (v, 1), (t, 1)); Blocks(eng, 1); foreach (var _ in new[] { v, t }) Target(eng, One(eng, "z_big", 1)); foreach (var _ in new[] { v, t }) May(eng, false); At(eng, TurnStep.Main2);
        Assert.Equal(life - 2, Life(eng, 1), "the token's two"); Done(eng);
    }

    /// <summary>The combat preview reads the mark as the game does; the ordering question says why it triggered (D102).</summary>
    [MtgTest]
    public static void Test_Unblocked_PreviewAndCause()
    {
        var eng = Game(105160, 2, new[] { (0, Vigilantes), (0, Bear), (1, "z_big") }); int v = One(eng, Vigilantes, 0), bear = One(eng, Bear, 0); eng.TestFact(new CombatDamageWithheldEvent(0, v, eng.State.TurnNumber));
        var pv = PreviewTests.Preview(eng, 0, PreviewTests.Attack(0, new[] { (v, 1), (bear, 1) })); Assert.True(pv.Legal && pv.Players[1].CombatDamageTaken == 2, "only the bear's: " + pv.Players[1]);
        Attacks(eng, 0, (v, 1), (bear, 1)); Blocks(eng, 1); LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest); var item = eng.TriggerItem(0, eng.Log.OfType<TriggerQueuedEvent>().Last(e => e.Trigger.DefinitionId == Vigilantes).Trigger);
        Assert.True(item.Text.StartsWith("Whenever Dwarven Vigilantes attacks and isn't blocked", StringComparison.Ordinal) && item.Cause!.Contains("blocked", StringComparison.Ordinal), item.Text + " | " + item.Cause); Target(eng, bear); May(eng, false); Done(eng);
    }
}
