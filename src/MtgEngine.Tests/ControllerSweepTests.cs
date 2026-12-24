using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Stored-controller sweep (ruling 7a205ad, I23): every rules read of who controls a permanent goes through
/// EffectHooks.Ctl (its derived controller, layer 2). One test per site, each with a stolen permanent (gainControl via
/// zorvax_tyrant) or a static setController; one ablation per site group (EffectHooks.TestStoredController). Generic costs.</summary>
public static partial class PerchanceTriggerTests
{
    private static string Sw(string id, int p, int t, string abilities, string keywords = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],"
           + "\"power\":" + p + ",\"toughness\":" + t + (keywords.Length > 0 ? ",\"keywords\":[" + keywords + "]" : "") + ",\"abilities\":[" + abilities + "]}";
    private const string SwGain = "{\"node\":\"gainLife\",\"amount\":1,\"target\":\"you\"}";
    private static string SwTrig(string on, string extra = "") => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"scope\":\"self\"},\"effects\":[" + SwGain + "]" + extra + "}";

    private const string SwUpkeep = "sw_upkeep", SwDrawer = "sw_drawer", SwEtb = "sw_etb", SwCtrlAll = "sw_ctrl_all", SwLifelink = "sw_lifelink",
        SwHexproof = "sw_hexproof", SwWard = "sw_ward", SwDork = "sw_dork", SwGainer = "sw_gainer", SwCond = "sw_cond", SwExiler = "sw_exiler",
        SwShield = "sw_shield", SwAnthem = "sw_anthem", Tyrant = "zorvax_tyrant";

    private static readonly string[] SweepJson =
    {
        Sw(SwUpkeep, 1, 3, SwTrig("upkeep")),
        Sw(SwDrawer, 1, 3, SwTrig("draw")),
        Sw(SwEtb, 1, 3, SwTrig("entersBattlefield")),
        Sw(SwCtrlAll, 0, 4, "{\"kind\":\"static\",\"static\":\"setController\",\"target\":\"eachCreature\",\"duration\":\"indefinite\",\"player\":\"you\"}"),
        Sw(SwLifelink, 3, 3, "", "\"lifelink\""),
        Sw(SwHexproof, 2, 2, "", "\"hexproof\""),
        Sw(SwWard, 2, 2, "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{9}\"}]}", "\"ward\""),
        Sw(SwDork, 1, 1, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"amount\":1,\"target\":\"you\"}]}"),
        Sw(SwGainer, 1, 3, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"effects\":[" + SwGain + "]}"),
        Sw(SwCond, 1, 3, SwTrig("upkeep", ",\"interveningIf\":{\"condition\":\"controls\",\"permanent\":\"" + SwLifelink + "\"}")),
        Sw(SwExiler, 1, 3, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"you\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"indefinite\"}"),
        Sw(SwShield, 1, 3, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"gainLife\",\"amount\":3},\"duration\":\"indefinite\"}"),
        Sw(SwAnthem, 1, 1, "{\"kind\":\"static\",\"static\":\"modifyPT\",\"target\":\"otherCreaturesYouControl\",\"duration\":\"indefinite\",\"power\":1,\"toughness\":1}"),
    };

    private static CardDatabase? _swdb;
    internal static CardDatabase SweepDb()
    {
        if (_swdb != null) return _swdb;
        var merged = E2Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + string.Join(",", SweepJson) + "]}").All)
        { Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _swdb = new CardDatabase(merged.Values);
    }

    private static GameEngine SwGame(ulong seed, List<string> alice, List<string> bob)
    {
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = seed, Cards = SweepDb(), Decklists = new List<List<string>> { alice, bob } });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 13);
        return eng;
    }

    /// <summary>Alice (0) steals Bob's (1) `victim` with the tyrant; returns at Alice's main with the steal resolved.</summary>
    private static int StealFromBob(GameEngine eng, string victim)
    {
        int v = Play(eng, 1, victim);
        int ty = Play(eng, 0, Tyrant);
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ty, target: v), "Alice steals " + victim);
        Settle(eng);
        Assert.True(EffectHooks.DerivedController(eng.State.Objects[v], eng.State, eng.Cards) == 0 && eng.State.Objects[v].ControllerIndex == 1,
            "derived Alice, stored Bob");
        return v;
    }

    /// <summary>Runs a site scenario live and under its group's ablation (stored controller), returning both results.</summary>
    private static (T Live, T Ablated) Both<T>(StoredCtl group, Func<T> run)
    {
        var live = run();
        EffectHooks.TestStoredController = group;
        try { return (live, run()); }
        finally { EffectHooks.TestStoredController = StoredCtl.None; }
    }

    // ------------------------------------------------------------------ group Triggers (603.3a)
    [MtgTest]
    public static void Test_I23_Triggers_UpkeepTriggerOfAStolenCreature_IsTheThiefs()
    {
        var r = Both(StoredCtl.Triggers, () =>
        {
            var eng = SwGame(9801, Big((Tyrant, 6)), Big((SwUpkeep, 6)));
            int v = StealFromBob(eng, SwUpkeep);
            int mark = eng.Log.Count;
            TestHelpers.GoToMainFor(eng, 1); TestHelpers.GoToMainFor(eng, 0);
            var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == SwUpkeep).ToList();
            Check(eng);
            return q.Count > 0 && q.All(e => e.Trigger.Controller == 0);
        });
        Console.WriteLine($"  I23 ablation Triggers (upkeep): thief controls every trigger = {r.Ablated} (live {r.Live})");
        Assert.True(r.Live && !r.Ablated, "603.3a: the stolen creature's upkeep trigger is Alice's; the stored-controller ablation gives it to Bob");
    }

    [MtgTest]
    public static void Test_I23_Triggers_DrawTriggerOfAStolenCreature_FiresOnTheThiefsDraw()
    {
        var r = Both(StoredCtl.Triggers, () =>
        {
            var eng = SwGame(9802, Big((Tyrant, 6)), Big((SwDrawer, 6)));
            StealFromBob(eng, SwDrawer);
            int mark = eng.Log.Count;
            TestHelpers.GoToMainFor(eng, 1); TestHelpers.GoToMainFor(eng, 0); // Bob draws, then Alice draws
            var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == SwDrawer).ToList();
            Check(eng);
            return (q.Count(e => e.Trigger.Controller == 0), q.Count(e => e.Trigger.Controller == 1));
        });
        Console.WriteLine($"  I23 ablation Triggers (draw): thief {r.Ablated.Item1}, owner {r.Ablated.Item2} (live {r.Live.Item1}, {r.Live.Item2})");
        Assert.True(r.Live == (1, 0), "'whenever you draw' on a permanent Alice controls: her draw only");
        Assert.True(r.Ablated == (0, 1), "ablation: Bob's draw instead");
    }

    [MtgTest]
    public static void Test_I23_Triggers_EntersUnderAStaticSetController_IsTheNewControllers()
    {
        var r = Both(StoredCtl.Triggers, () =>
        {
            var eng = SwGame(9803, Big((SwEtb, 6)), Big((SwCtrlAll, 6)));
            Play(eng, 1, SwCtrlAll); // Bob: "you control each creature" (layer 2 static)
            int mark = eng.Log.Count;
            int e = Play(eng, 0, SwEtb);
            Assert.Equal(1, EffectHooks.DerivedController(eng.State.Objects[e], eng.State, eng.Cards), "it enters under Bob's control (layer 2)");
            var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Single(x => x.Trigger.DefinitionId == SwEtb);
            Check(eng);
            return q.Trigger.Controller;
        });
        Console.WriteLine($"  I23 ablation Triggers (enters): controller {r.Ablated} (live {r.Live})");
        Assert.True(r.Live == 1 && r.Ablated == 0, "603.3a: its ETB trigger is Bob's; ablation: Alice's (stored)");
    }

    // ------------------------------------------------------------------ group Combat (702.15b)
    [MtgTest]
    public static void Test_I23_Combat_StolenLifelinkCreature_GainsTheThiefLife()
    {
        var r = Both(StoredCtl.Combat, () =>
        {
            var eng = SwGame(9804, Big((Tyrant, 6)), Big((SwLifelink, 6)));
            int v = StealFromBob(eng, SwLifelink);
            int a = Life(eng, 0), b = Life(eng, 1);
            Attack(eng, 0, new[] { (v, 1) });
            Check(eng);
            return (Life(eng, 0) - a, Life(eng, 1) - b);
        });
        Console.WriteLine($"  I23 ablation Combat (lifelink): Alice {r.Ablated.Item1:+#;-#;0}, Bob {r.Ablated.Item2:+#;-#;0} (live {r.Live.Item1:+#;-#;0}, {r.Live.Item2:+#;-#;0})");
        Assert.True(r.Live == (3, -3), "702.15b: Alice gains 3, Bob is dealt 3");
        Assert.True(r.Ablated == (0, 0), "ablation: Bob gains the 3 he is dealt");
    }

    // ------------------------------------------------------------------ group Protection (702.11b, 702.21a)
    /// <summary>Cast without throwing: false when the target isn't offered or the cost can't be paid (the game is then left
    /// mid-cast, so each attempt runs in its own game).</summary>
    private static bool TryCast(GameEngine eng, int p, int card, int target)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != p) return false;
        if (!eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.CastSpell, card)).Ok) return false;
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is TargetSelectionRequest tr)
        {
            var opt = tr.Options.FirstOrDefault(o => o.Id == target);
            if (opt == null) return false;
            if (!eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, p, ImmutableArray.Create(new Target(opt.Type, opt.Id)))).Ok) return false;
        }
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr && !eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, p, null)).Ok) return false;
        Settle(eng);
        return true;
    }

    /// <summary>Whether `who` (0 = Alice, the thief; 1 = Bob, the owner) can destroy the stolen creature with Stonefall Strike.</summary>
    private static bool StrikeStolen(string victim, ulong seed, int who)
    {
        // A targeted steal can't reach a hexproof or ward-9 creature, so Alice takes it with her static "you control each creature".
        var eng = SwGame(seed, Big((SwCtrlAll, 6), (Strike, 6)), Big((victim, 6), (Strike, 8)));
        Play(eng, 0, SwCtrlAll);
        int v = Play(eng, 1, victim);
        Assert.True(EffectHooks.DerivedController(eng.State.Objects[v], eng.State, eng.Cards) == 0 && eng.State.Objects[v].ControllerIndex == 1,
            "derived Alice (layer-2 static), stored Bob");
        TestHelpers.DrawUntilHas(eng, who, Strike, 1);
        TestHelpers.GoToMainFor(eng, who);
        TestHelpers.PlayLandThenTapAll(eng, who);
        bool ok = TryCast(eng, who, TestHelpers.HandCardOf(eng, who, Strike), v) && !eng.State.Battlefield.Contains(v);
        Check(eng);
        return ok;
    }
    private static (bool AliceOk, bool BobOk) TargetStolen(string victim, ulong seed) => (StrikeStolen(victim, seed, 0), StrikeStolen(victim, seed, 1));

    [MtgTest]
    public static void Test_I23_Protection_StolenHexproofCreature()
    {
        var r = Both(StoredCtl.Protection, () => TargetStolen(SwHexproof, 9805));
        Console.WriteLine($"  I23 ablation Protection (hexproof): Alice {r.Ablated.AliceOk}, Bob {r.Ablated.BobOk} (live {r.Live.AliceOk}, {r.Live.BobOk})");
        Assert.True(r.Live == (true, false), "702.11b: its controller (Alice) may target it, her opponent (Bob) may not");
        Assert.True(r.Ablated.BobOk, "ablation: Bob may target it (hexproof read against its stored controller)");
    }

    [MtgTest]
    public static void Test_I23_Protection_StolenWardCreature()
    {
        var r = Both(StoredCtl.Protection, () => TargetStolen(SwWard, 9806));
        Console.WriteLine($"  I23 ablation Protection (ward 9): Alice {r.Ablated.AliceOk}, Bob {r.Ablated.BobOk} (live {r.Live.AliceOk}, {r.Live.BobOk})");
        Assert.True(r.Live == (true, false), "702.21a: ward {9} triggers for Bob's spell (an opponent of its controller) and counters it, not for Alice's");
        Assert.True(r.Ablated.BobOk && !r.Ablated.AliceOk, "ablation: it triggers for Alice's instead");
    }

    // ------------------------------------------------------------------ group Actions (602.2, 605.3a)
    [MtgTest]
    public static void Test_I23_Actions_StolenCreaturesActivatedAbility_IsListedForTheThief()
    {
        var r = Both(StoredCtl.Actions, () =>
        {
            var eng = SwGame(9808, Big((Tyrant, 6)), Big((SwGainer, 6)));
            int v = StealFromBob(eng, SwGainer);
            NextMain(eng, 0);
            Mana(eng, 0);
            var pr = Prio(eng, 0);
            bool listed = pr.Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == v);
            int life = Life(eng, 0);
            bool ok = Act(eng, 0, v).Ok;
            if (ok) Settle(eng);
            Check(eng);
            return (listed, ok && Life(eng, 0) == life + 1);
        });
        Console.WriteLine($"  I23 ablation Actions (activate): listed {r.Ablated.Item1}, resolved {r.Ablated.Item2} (live {r.Live.Item1}, {r.Live.Item2})");
        Assert.True(r.Live == (true, true), "602.2: Alice may activate the stolen creature's ability; it is listed and resolves");
        Assert.True(r.Ablated == (false, false), "ablation: not listed, and rejected ('You do not control')");
    }

    // ------------------------------------------------------------------ group Conditions (603.4 intervening if)
    [MtgTest]
    public static void Test_I23_Conditions_ControlsAStolenPermanent()
    {
        var r = Both(StoredCtl.Conditions, () =>
        {
            var eng = SwGame(9809, Big((Tyrant, 6), (SwCond, 6)), Big((SwLifelink, 6)));
            Play(eng, 0, SwCond);
            StealFromBob(eng, SwLifelink);
            int mark = eng.Log.Count;
            TestHelpers.GoToMainFor(eng, 1); TestHelpers.GoToMainFor(eng, 0);
            int n = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(e => e.Trigger.DefinitionId == SwCond);
            Check(eng);
            return n;
        });
        Console.WriteLine($"  I23 ablation Conditions (if you control): triggers {r.Ablated} (live {r.Live})");
        Assert.True(r.Live > 0 && r.Ablated == 0, "603.4: Alice controls the stolen permanent, so the condition holds; ablation: it doesn't");
    }

    // ------------------------------------------------------------------ group Replacement (614, 616.1)
    [MtgTest]
    public static void Test_I23_Replacement_StolenReplacementSource_AppliesToTheThiefsCreatures()
    {
        var r = Both(StoredCtl.Replacement, () =>
        {
            var eng = SwGame(9810, Big((Tyrant, 6), (Piglet, 6)), Big((SwExiler, 6), (Strike, 6)));
            StealFromBob(eng, SwExiler);
            int pig = Play(eng, 0, Piglet);
            int mark = eng.Log.Count;
            Play(eng, 1, Strike, pig);
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(e => e.OldObjectId == pig);
            Check(eng);
            return mv.NewObject.Zone;
        });
        Console.WriteLine($"  I23 ablation Replacement (scope you): Alice's Piglet -> {r.Ablated} (live {r.Live})");
        Assert.True(r.Live == Zone.Exile && r.Ablated == Zone.Graveyard, "614: the stolen exiler is Alice's: her dying creature is exiled; ablation: it dies");
    }

    [MtgTest]
    public static void Test_I23_Replacement_DamageScopeYou_ProtectsTheThiefsCreatures()
    {
        var r = Both(StoredCtl.Replacement, () =>
        {
            var eng = SwGame(9811, Big((Tyrant, 6), (Ox, 6)), Big((SwShield, 6), (Piglet, 8)));
            StealFromBob(eng, SwShield);
            int ox = Play(eng, 0, Ox);
            int pig = Play(eng, 1, Piglet);
            int a = Life(eng, 0);
            Attack(eng, 1, new[] { (pig, 0) }, br => ImmutableArray.Create(new BlockAssignment(ox, pig)));
            bool dealt = eng.Log.OfType<DamageDealtEvent>().Any(d => d.RecipientObjectId == ox);
            Check(eng);
            return (dealt, Life(eng, 0) - a);
        });
        Console.WriteLine($"  I23 ablation Replacement (damage scope you): Ox dealt {r.Ablated.Item1}, Alice {r.Ablated.Item2:+#;-#;0} (live {r.Live.Item1}, {r.Live.Item2:+#;-#;0})");
        Assert.True(r.Live == (false, 3), "damage to a creature Alice controls is replaced: she gains 3");
        Assert.True(r.Ablated.Item1, "ablation: the Ox is dealt the damage");
    }

    [MtgTest]
    public static void Test_I23_Replacement_616_1_TheStolenCreaturesControllerOrders()
    {
        var r = Both(StoredCtl.Replacement, () =>
        {
            var db = new CardDatabase(SweepDb().All.Concat(E1Db().All.Where(d => d.Id is ExileMine or HandMine)).GroupBy(d => d.Id).Select(g => g.First()));
            var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 9812, Cards = db,
                Decklists = new List<List<string>> { Big((Tyrant, 4), (ExileMine, 3), (HandMine, 3)), Big((Piglet, 6), (Strike, 6)) } });
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.AdvanceRamping(eng, 13);
            Play(eng, 0, ExileMine); Play(eng, 0, HandMine);
            int v = StealFromBob(eng, Piglet);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                TestHelpers.DrawUntilHas(eng, 1, Strike, 1);
                TestHelpers.GoToMainFor(eng, 1);
                TestHelpers.PlayLandThenTapAll(eng, 1);
                TestHelpers.Cast(eng, 1, TestHelpers.HandCardOf(eng, 1, Strike), v);
                for (int i = 0; i < 100; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is ReplacementOrderRequest ror) return ror.PlayerIndex;
                    if (eng.Pending is not PriorityActionRequest pr) return -1;
                    Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
                    if (!eng.State.Battlefield.Contains(v)) return -1;
                }
                return -1;
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        });
        Console.WriteLine($"  I23 ablation Replacement (616.1 chooser): player {r.Ablated} (live {r.Live})");
        Assert.True(r.Live == 0, "616.1: the affected object's controller (Alice) orders Alice's two replacements");
        Assert.True(r.Ablated == -1 || r.Ablated == 1, "ablation: with stored controllers her 'creature you control' replacements don't apply (or Bob orders)");
    }

    // ------------------------------------------------------------------ group Layers (613, static "you")
    [MtgTest]
    public static void Test_I23_Layers_StolenAnthem_PumpsTheThiefsTeam()
    {
        var r = Both(StoredCtl.Layers, () =>
        {
            var eng = SwGame(9813, Big((Tyrant, 6), (Piglet, 6)), Big((SwAnthem, 6), (Ox, 4)));
            int ox = Play(eng, 1, Ox);
            StealFromBob(eng, SwAnthem);
            int pig = Play(eng, 0, Piglet);
            var p = EffectHooks.LayeredPT(eng.State.Objects[pig], eng.State, eng.Cards);
            var o = EffectHooks.LayeredPT(eng.State.Objects[ox], eng.State, eng.Cards);
            Check(eng);
            return (p.power, o.power);
        });
        Console.WriteLine($"  I23 ablation Layers (anthem): Piglet {r.Ablated.Item1}, Ox {r.Ablated.Item2} (live {r.Live.Item1}, {r.Live.Item2})");
        Assert.True(r.Live == (3, 3), "layer 7c: Alice's Piglet 2+1, Bob's Ox unpumped 3");
        Assert.True(r.Ablated == (2, 4), "ablation: the anthem pumps Bob's team");
    }

    // ------------------------------------------------------------------ group Lki (603.10a)
    [MtgTest]
    public static void Test_I23_Lki_StolenCreatureDies_LkiNamesTheThief()
    {
        var r = Both(StoredCtl.Lki, () =>
        {
            var eng = SwGame(9814, Big((Tyrant, 6)), Big((Piglet, 6), (Strike, 6)));
            int v = StealFromBob(eng, Piglet);
            int mark = eng.Log.Count;
            Play(eng, 1, Strike, v);
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(e => e.OldObjectId == v);
            Check(eng);
            return mv.LastKnown.ControllerIndex;
        });
        Console.WriteLine($"  I23 ablation Lki: LKI controller {r.Ablated} (live {r.Live})");
        Assert.True(r.Live == 0 && r.Ablated == 1, "603.10a: last known controller is Alice; ablation: Bob");
    }
}
