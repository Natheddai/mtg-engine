using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Phase 2 acceptance scenarios (combat, keywords, damage assignment, triggers).
namespace MtgEngine.Tests;

public static class CombatScenarioTests
{
    /// <summary>Murder the victim at the murderer's next DeclareBlockers-step priority, then resolve.
    /// Call right after attackers are declared (step still DeclareAttackers): passes the
    /// declare round, answers other defenders empty, then murders before damage.</summary>
    private static void MurderAfterBlockers(GameEngine eng, int murderer, int victim,
        Func<DeclareBlockersRequest, ImmutableArray<BlockAssignment>>? pickOthers = null)
    {
        int n = 0;
        while (n++ < 400)
        {
            if (eng.State.IsGameOver) throw new Exception("game over before murder");
            TestHelpers.AutoHandleNonPriority(eng);
            var p = eng.Pending;
            if (p is DeclareBlockersRequest dbr)
            {
                if (dbr.PlayerIndex == murderer)
                    throw new Exception("MurderAfterBlockers: murderer owes blockers (declare them first).");
                var a = pickOthers != null ? pickOthers(dbr) : ImmutableArray<BlockAssignment>.Empty;
                var r0 = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, a));
                if (!r0.Ok) throw new Exception("auto-block failed: " + r0.Rejection?.Reason);
                continue;
            }
            if (p is OrderBlockersRequest)
                throw new Exception("MurderAfterBlockers: unexpected order request (empty blocks expected).");
            if (p is PriorityActionRequest pr)
            {
                if (eng.State.Step == TurnStep.DeclareAttackers)
                {
                    eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                    continue;
                }
                if (eng.State.Step == TurnStep.DeclareBlockers)
                {
                    if (pr.PlayerIndex != murderer)
                    {
                        eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                        continue;
                    }
                    TestHelpers.TapAllLands(eng, murderer);
                    int m = TestHelpers.HandCardOf(eng, murderer, "murder");
                    if (m < 0) throw new Exception("murderer never drew Murder");
                    TestHelpers.Cast(eng, murderer, m, victim);
                    TestHelpers.ResolveAll(eng);
                    return;
                }
                throw new Exception($"MurderAfterBlockers: unexpected step {eng.State.Step}.");
            }
            throw new Exception($"MurderAfterBlockers stuck on {p?.GetType().Name}.");
        }
        throw new Exception("MurderAfterBlockers: no priority window.");
    }

    private static string DeathShape(GameEngine eng)
    {
        var move = eng.Log.OfType<ObjectMovedZoneEvent>()
            .Last(e => e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard
                && e.NewObject.DefinitionId == "mire_imp");
        var q = eng.Log.OfType<TriggerQueuedEvent>()
            .First(t => t.Trigger.TriggeringEventSeq == move.Seq);
        return string.Join("|",
            $"move:{move.FromZone}->{move.NewObject.Zone}:{move.NewObject.DefinitionId}",
            $"trig:{q.Trigger.Effect}:{q.Trigger.DefinitionId}",
            $"lki:{q.Trigger.LastKnown.DefinitionId}:{q.Trigger.LastKnown.ControllerIndex}");
    }

    [MtgTest]
    public static void Test_CombatScenario_1_FirstStrikeVsRegular()
    {
        // First strike (2/2) blocked by a 2/2: blocker dies in the FS step, never strikes back.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("first_blade", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 301);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int blade = TestHelpers.SetupCreature(eng, 0, "first_blade");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(blade, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(bear, blade)));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(bear), "bear dies to first strike");
        Assert.True(eng.State.Battlefield.Contains(blade), "blade takes no damage");
        Assert.Equal(0, eng.State.Objects[blade].Damage);
        Assert.Equal(20, eng.State.Players[1].Life);
        Assert.Equal(1, eng.Log.OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == blade));
    }

    [MtgTest]
    public static void Test_CombatScenario_2_TramplePlusDeathtouch()
    {
        // 4/4 trample blocked by 1/1 deathtouch: 1 lethal + 3 trample; the beast dies to deathtouch.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("trample_beast", 3)),
            TestHelpers.Deck(("swamp", 20), ("venom_snake", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 302);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int beast = TestHelpers.SetupCreature(eng, 0, "trample_beast");
        int snake = TestHelpers.SetupCreature(eng, 1, "venom_snake");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(beast, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(snake, beast)));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(snake), "snake takes lethal");
        Assert.False(eng.State.Battlefield.Contains(beast), "beast dies to deathtouch (702.2)");
        Assert.Equal(17, eng.State.Players[1].Life);
        var hits = eng.Log.OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == beast).ToList();
        Assert.Equal(1, hits.Count(h => h.RecipientObjectId == snake && h.Amount == 1));
        Assert.Equal(1, hits.Count(h => h.RecipientPlayerIndex == 1 && h.Amount == 3));
        var back = eng.Log.OfType<DamageDealtEvent>().First(d => d.SourceObjectId == snake);
        Assert.True(back.Deathtouch, "returning damage flagged deathtouch");
    }

    [MtgTest]
    public static void Test_CombatScenario_3_DoubleStrikePlusLifelink()
    {
        // Double-striker hits twice (FS + regular); lifelinker pads its controller on the regular step.
        var decks = new List<List<string>>
        {
            WithMixed(("mountain", 8), ("plains", 8), ("twin_axe", 2), ("soul_warden", 2)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 303);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int axe = TestHelpers.SetupCreature(eng, 0, "twin_axe");
        int warden = TestHelpers.SetupCreature(eng, 0, "soul_warden");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(axe, 1), new AttackAssignment(warden, 1))));
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(14, eng.State.Players[1].Life); // 2 (FS axe) + 2 (axe) + 2 (warden)
        Assert.Equal(22, eng.State.Players[0].Life); // lifelink 2
        Assert.Equal(2, eng.Log.OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == axe));
        var w = eng.Log.OfType<DamageDealtEvent>().First(d => d.SourceObjectId == warden);
        Assert.Equal(2, w.LifeGained);
    }

    [MtgTest]
    public static void Test_CombatScenario_4_MultiBlockOrderedTrample()
    {
        // 4/4 trample double-blocked by 1/1 + 2/2 (imp first): 1 + 2 + 1 trample through.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("trample_beast", 3)),
            WithMixed(("forest", 10), ("swamp", 10), ("grizzly", 2), ("mire_imp", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 304);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int beast = TestHelpers.SetupCreature(eng, 0, "trample_beast");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int imp = TestHelpers.SetupCreature(eng, 1, "mire_imp");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(beast, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(imp, beast), new BlockAssignment(bear, beast)));
        TestHelpers.ResolveAll(eng);
        var order = eng.Log.OfType<BlockerOrderEvent>().FirstOrDefault(o => o.AttackerId == beast);
        Assert.NotNull(order);
        Assert.Equal(2, order!.OrderedBlockerIds.Length);
        Assert.Equal(imp, order.OrderedBlockerIds[0]);
        Assert.Equal(bear, order.OrderedBlockerIds[1]);
        Assert.False(eng.State.Battlefield.Contains(imp), "imp takes 1 lethal");
        Assert.False(eng.State.Battlefield.Contains(bear), "bear takes 2 lethal");
        Assert.Equal(19, eng.State.Players[1].Life); // 4 - 1 - 2 = 1 trample
        Assert.True(eng.State.Battlefield.Contains(beast), "beast survives 3 back (toughness 4)");
        var hits = eng.Log.OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == beast).ToList();
        Assert.Equal(1, hits.Count(h => h.RecipientObjectId == imp && h.Amount == 1));
        Assert.Equal(1, hits.Count(h => h.RecipientObjectId == bear && h.Amount == 2));
        Assert.Equal(1, hits.Count(h => h.RecipientPlayerIndex == 1 && h.Amount == 1));
    }

    [MtgTest]
    public static void Test_CombatScenario_5_FourPlayerSplitWithMidCombatExit()
    {
        // P0 attacks P1 and P2; uninvolved P3 leaves mid-combat (800.4) — combat completes.
        var decks = new List<List<string>>();
        for (int i = 0; i < 4; i++) decks.Add(TestHelpers.Deck(("forest", 20), ("grizzly", 3)));
        var eng = TestHelpers.NewGame(decks, seed: 305);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int aA = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int aB = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int bC = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int bD = TestHelpers.SetupCreature(eng, 2, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(aA, 1), new AttackAssignment(aB, 2))));
        eng.LeavePlayer(3); // P3 concedes mid-combat
        Assert.True(eng.State.Players[3].HasLeft, "P3 left");
        Assert.Equal(0, eng.State.Players[3].Library.Length);
        Assert.Equal(0, eng.State.Players[3].Hand.Length);
        TestHelpers.FinishCombat(eng, dbr =>
            dbr.PlayerIndex == 1
                ? ImmutableArray.Create(new BlockAssignment(bC, aA))
                : ImmutableArray<BlockAssignment>.Empty);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.IsGameOver, "3 players remain: game continues");
        Assert.Equal(20, eng.State.Players[1].Life); // blocked
        Assert.Equal(18, eng.State.Players[2].Life); // unblocked bear
        Assert.False(eng.State.Battlefield.Contains(aA), "blocked 2/2 trades with 2/2 blocker");
        Assert.True(eng.State.Players[0].Graveyard.Any(id => eng.State.Objects[id].DefinitionId == "grizzly"),
            "traded attacker in graveyard (new 400.7 identity)");
        Assert.True(eng.State.Battlefield.Contains(aB), "unblocked attacker lives");
    }

    [MtgTest]
    public static void Test_CombatScenario_6_SimultaneousDeathsAPNAP()
    {
        // 1/1 imp attacks into 1/1 imp: both die to the same damage event; active player's
        // trigger is placed first (603.3b), then the non-active player's. Both draw.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("mire_imp", 3)),
            TestHelpers.Deck(("swamp", 20), ("mire_imp", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 306);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int impA = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        int impB = TestHelpers.SetupCreature(eng, 1, "mire_imp");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(impA, 1))));
        int declareSeq = eng.Log.OfType<AttackersDeclaredEvent>().Last().Seq;
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(impB, impA)));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(impA), "attacker dies");
        Assert.False(eng.State.Battlefield.Contains(impB), "blocker dies");
        var placed = eng.Log.OfType<TriggerPlacedEvent>().Where(t => t.TriggerName.Contains("dies")).ToList();
        Assert.Equal(2, placed.Count);
        Assert.Equal(0, placed[0].Controller); // APNAP: active player first
        Assert.Equal(1, placed[1].Controller);
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 0));
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 1));
    }

    [MtgTest]
    public static void Test_CombatScenario_7_CombatDeathMatchesMurderShape()
    {
        // Dying in combat produces the same death fact shape as Murder (cause differs, fact identical).
        string viaCombat = CombatDeathShape(seed: 307);
        string viaMurder = MurderDeathShape(seed: 308);
        Assert.Equal(viaCombat, viaMurder);
    }

    private static string CombatDeathShape(ulong seed)
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("mire_imp", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int imp = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(imp, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(bear, imp)));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(imp), "imp dies in combat");
        return DeathShape(eng);
    }

    private static string MurderDeathShape(ulong seed)
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("mire_imp", 3)),
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 8);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        int imp = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        Assert.True(m >= 0, "P1 holds Murder");
        TestHelpers.Cast(eng, 1, m, imp);
        TestHelpers.ResolveAll(eng);
        return DeathShape(eng);
    }

    [MtgTest]
    public static void Test_CombatScenario_8_RemovedFromCombatDealsNothing()
    {
        // Attacker Murdered after blockers: removed from combat (509.1h), deals no damage.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 309);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(bear, 1))));
        // P1 has no creatures: blockers auto-empty. Murder before damage.
        MurderAfterBlockers(eng, 1, bear);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<RemovedFromCombatEvent>().Any(e => e.ObjectId == bear),
            "leaving the battlefield removes from combat");
        Assert.False(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == bear),
            "removed attacker deals no damage");
        Assert.Equal(20, eng.State.Players[1].Life);
        Assert.True(eng.State.Players[0].Graveyard.Any(id => eng.State.Objects[id].DefinitionId == "grizzly"),
            "bear was destroyed");
    }

    [MtgTest]
    public static void Test_CombatScenario_9_FirstStrikeDoubleBlockedDiesTrigger()
    {
        // First-strike 2/2 double-blocked by a 1/1 (dies: draw 1, ordered first) + 2/2:
        // FS step: 1 lethal to imp + 1 to bear; imp dies and its trigger draws.
        // The blade (first strike only, 702.7) deals nothing in the regular step;
        // the surviving bear kills it back. P1 is never hit.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("first_blade", 3)),
            WithMixed(("swamp", 10), ("forest", 10), ("mire_imp", 2), ("grizzly", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 312);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int blade = TestHelpers.SetupCreature(eng, 0, "first_blade");
        int imp = TestHelpers.SetupCreature(eng, 1, "mire_imp");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(blade, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(imp, blade), new BlockAssignment(bear, blade)));
        TestHelpers.ResolveAll(eng);

        // Blocker order stated in the log: imp first, bear second.
        var order = eng.Log.OfType<BlockerOrderEvent>().FirstOrDefault(o => o.AttackerId == blade);
        Assert.NotNull(order);
        Assert.Equal(2, order!.OrderedBlockerIds.Length);
        Assert.Equal(imp, order.OrderedBlockerIds[0]);
        Assert.Equal(bear, order.OrderedBlockerIds[1]);

        // Imp's battlefield->graveyard death fact.
        int impDeathSeq = eng.Log.OfType<ObjectMovedZoneEvent>()
            .First(e => e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard
                && e.NewObject.DefinitionId == "mire_imp").Seq;

        // First-strike damage: blade assigns 1 lethal to imp + 1 to bear, all before imp's death.
        var fsHits = eng.Log.OfType<DamageDealtEvent>()
            .Where(d => d.SourceObjectId == blade && d.Seq < impDeathSeq).ToList();
        Assert.Equal(2, fsHits.Count);
        Assert.Equal(1, fsHits.Count(d => d.RecipientObjectId == imp && d.Amount == 1));
        Assert.Equal(1, fsHits.Count(d => d.RecipientObjectId == bear && d.Amount == 1));

        // The death move queues imp's dies trigger (LKI), which resolves into exactly one P1 draw.
        var q = eng.Log.OfType<TriggerQueuedEvent>()
            .First(t => t.Trigger.TriggeringEventSeq == impDeathSeq);
        Assert.Equal("mire_imp", q.Trigger.DefinitionId);
        Assert.Equal(CardEffect.DrawCards, q.Trigger.Effect);
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > q.Seq && d.PlayerIndex == 1));

        // Regular step: first-strike-only blade deals nothing more (702.7); bear strikes back for 2.
        Assert.Equal(0, eng.Log.OfType<DamageDealtEvent>()
            .Count(d => d.SourceObjectId == blade && d.Seq > impDeathSeq));
        var back = eng.Log.OfType<DamageDealtEvent>()
            .Where(d => d.SourceObjectId == bear && d.RecipientObjectId == blade).ToList();
        Assert.Equal(1, back.Count);
        Assert.Equal(2, back[0].Amount);

        // Final board: imp + blade dead, bear alive with 1 marked damage, no player hit.
        Assert.False(eng.State.Battlefield.Contains(imp), "imp dies to first-strike damage");
        Assert.False(eng.State.Battlefield.Contains(blade), "blade dies to the bear striking back");
        Assert.True(eng.State.Battlefield.Contains(bear), "bear survives with 1 damage");
        Assert.Equal(1, eng.State.Objects[bear].Damage);
        Assert.Equal(20, eng.State.Players[0].Life);
        Assert.Equal(20, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_CombatEdge_BlockedStaysBlockedAfterBlockerDies()
    {
        // 509.1h: attacker stays blocked after its blocker dies; without trample nothing gets through.
        var decks = new List<List<string>>
        {
            WithMixed(("forest", 10), ("swamp", 10), ("grizzly", 2), ("murder", 2)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 310);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int atk = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blk = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(atk, 1))));
        // P1 blocks, then P0 murders the blocker before damage.
        MurderAfterBlockers(eng, 0, blk, dbr =>
            ImmutableArray.Create(new BlockAssignment(blk, atk)));
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(blk), "blocker was destroyed");
        Assert.True(eng.State.Battlefield.Contains(atk), "attacker lives");
        Assert.Equal(20, eng.State.Players[1].Life); // still blocked, no trample
        Assert.False(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == atk),
            "blocked attacker with no live blockers and no trample deals nothing (510.1c)");
    }

    [MtgTest]
    public static void Test_CombatEdge_TriggerSurvivesSourceLeaving()
    {
        // 603 independence + LKI: War Herald's attacks trigger resolves even after herald is Murdered.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("mountain", 20), ("war_herald", 3)),
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 311);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int herald = TestHelpers.SetupCreature(eng, 0, "war_herald");
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(herald, 1))));
        int declareSeq = eng.Log.OfType<AttackersDeclaredEvent>().Last().Seq;
        MurderAfterBlockers(eng, 1, herald);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(herald), "herald was destroyed");
        var queued = eng.Log.OfType<TriggerQueuedEvent>().First(t => t.Trigger.DefinitionId == "war_herald");
        Assert.Equal("war_herald", queued.Trigger.LastKnown.DefinitionId); // LKI, not a live lookup
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 0));
    }

    private static List<string> WithMixed(params (string id, int n)[] parts)
    {
        var d = new List<string>();
        foreach (var (id, n) in parts) for (int i = 0; i < n; i++) d.Add(id);
        return d;
    }
}
