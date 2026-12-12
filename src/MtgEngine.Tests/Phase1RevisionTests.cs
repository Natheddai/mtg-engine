using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Changeset 3, Part A: Phase-1 revision verification + the ordered event list
// for the first-strike-double-block scenario, unified death-shape proof, and
// the pre-event hook identity check. All assertions cite CR numbers.
namespace MtgEngine.Tests;

public static class Phase1RevisionTests
{
    private static List<string> Mixed(params (string id, int n)[] parts)
    {
        var d = new List<string>();
        foreach (var (id, n) in parts) for (int i = 0; i < n; i++) d.Add(id);
        return d;
    }

    /// <summary>Scenario-9 setup shared by the golden test and the probe.</summary>
    private static GameEngine Scenario9()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("first_blade", 3)),
            Mixed(("swamp", 10), ("forest", 10), ("mire_imp", 2), ("grizzly", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 312);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int blade = TestHelpers.SetupCreature(eng, 0, "first_blade");
        int imp = TestHelpers.SetupCreature(eng, 1, "mire_imp");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(blade, 1))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(imp, blade), new BlockAssignment(bear, blade)));
        TestHelpers.ResolveAll(eng);
        return eng;
    }

    /// <summary>One line per event in the combat slice. Public for the browser probe.</summary>
    public static string ProbeScenario9EventList()
    {
        var eng = Scenario9();
        return string.Join("\n", Slice(eng).Select(e => Short(e, eng)));
    }

    private static List<GameEvent> Slice(GameEngine eng)
    {
        var log = eng.Log.ToList();
        // The scenario-9 combat: the last attackers declaration with attackers.
        // (Earlier turns log empty declarations while ramping.)
        int start = -1;
        for (int i = 0; i < log.Count; i++)
            if (log[i] is AttackersDeclaredEvent a && a.Assignments.Length > 0) start = i;
        if (start < 0) throw new Exception("no attackers declaration in log");
        return log.Skip(start).ToList();
    }

    private static string Short(GameEvent e, GameEngine eng) => e switch
    {
        AttackersDeclaredEvent a => $"AttackersDeclared atk=[{string.Join(",", a.Assignments.Select(x => x.AttackerId))}]",
        BlockersDeclaredEvent b => $"BlockersDeclared blk=[{string.Join(",", b.Assignments.Select(x => x.BlockerId + "->" + x.AttackerId))}]",
        BlockerOrderEvent o => $"BlockerOrder atk={o.AttackerId} order=[{string.Join(",", o.OrderedBlockerIds)}]",
        StepAdvancedEvent s => $"StepAdvanced {s.NewStep}",
        PriorityResetEvent p => $"PriorityReset p={p.NewPriorityPlayer}",
        PriorityPassedEvent p => $"PriorityPassed p={p.PlayerIndex}",
        DamageDealtEvent d => $"DamageDealt src={d.SourceObjectId} amt={d.Amount} rec={(d.RecipientObjectId?.ToString() ?? "P" + d.RecipientPlayerIndex)} combat={d.IsCombat} dt={d.Deathtouch} life+{d.LifeGained}",
        ObjectMovedZoneEvent m => $"ObjectMovedZone {m.OldObjectId}->{m.NewObject.Id} {m.FromZone}->{m.NewObject.Zone} {m.NewObject.DefinitionId} cause={(m.CauseStackId?.ToString() ?? "sba")} lki={m.LastKnown.DefinitionId} reason=[{m.Reason}]",
        RemovedFromCombatEvent r => $"RemovedFromCombat obj={r.ObjectId} reason=[{r.Reason}]",
        TriggerQueuedEvent q => $"TriggerQueued id={q.Trigger.TriggerId} def={q.Trigger.DefinitionId} fx={q.Trigger.Effect} trigSeq={q.Trigger.TriggeringEventSeq} lki={q.Trigger.LastKnown.DefinitionId}",
        TriggerPlacedEvent t => $"TriggerPlaced id={t.TriggerId} stack={t.StackId} def={t.DefinitionId}",
        TriggerDroppedEvent t => $"TriggerDropped id={t.TriggerId} reason=[{t.Reason}]",
        CardDrawnEvent d => $"CardDrawn p={d.PlayerIndex} {d.OldObjectId}->{d.NewObjectId}",
        SpellResolvedEvent s => $"SpellResolved stack={s.StackId} {s.Outcome}",
        StateBasedActionsEvent sb => $"StateBasedActions [{string.Join(", ", sb.Actions.Select(x => $"{x.Rule} {(x.ObjectId?.ToString() ?? "P" + x.PlayerIndex)}"))}]",
        DecisionLoggedEvent dl => $"DecisionLogged {dl.Request.GetType().Name}->{dl.Response.GetType().Name}",
        CounterChangedEvent c => $"CounterChanged obj={c.ObjectId} n={c.NewPlusOneCounters}",
        LifeChangedEvent l => $"LifeChanged p={l.PlayerIndex} n={l.NewLife}",
        DamageMarkedEvent d => $"DamageMarked obj={d.ObjectId} n={d.NewDamage}",
        _ => e.GetType().Name,
    };

    [MtgTest]
    public static void Test_Phase1_Scenario9_FullOrderedEventList()
    {
        // First-strike 2/2 double-blocked by 1/1 dies-trigger (ordered first) + 2/2.
        // Golden sequence from the final attackers declaration to end of log:
        // FS damage (1 to imp + 1 to bear), imp's 704.5g death queues/places its
        // draw trigger, regular damage (bear kills the blade back), EndOfCombat.
        var eng = Scenario9();
        var slice = Slice(eng);
        var actual = string.Join("\n", slice.Select(e => Short(e, eng)));
        var expected = string.Join("\n", new[]
        {
            "AttackersDeclared atk=[83]",
            "ObjectTappedEvent",
            "PriorityReset p=0",
            "DecisionLogged DeclareAttackersRequest->DeclareAttackersResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "StepAdvanced DeclareBlockers",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "BlockersDeclared blk=[87->83,92->83]",
            "PriorityReset p=0",
            "DecisionLogged DeclareBlockersRequest->DeclareBlockersResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "StepAdvanced FirstStrikeDamage",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "BlockerOrder atk=83 order=[87,92]",
            // 0.3.38 double strike fix (510.4): the first-strike damage step now logs its own step event.
            "FirstStrikeStepBeganEvent",
            "DamageDealt src=83 amt=1 rec=87 combat=True dt=False life+0",
            "DamageDealt src=83 amt=1 rec=92 combat=True dt=False life+0",
            "StateBasedActions [704.5g 87]", // D1 Part C: each 704.3 check opens with its marker
            "ObjectMovedZone 87->97 Battlefield->Graveyard mire_imp cause=sba lki=mire_imp reason=[704.5g: lethal damage]",
            "RemovedFromCombat obj=87 reason=[704.5g: lethal damage]",
            "TriggerQueued id=1 def=mire_imp fx=DrawCards trigSeq=1215 lki=mire_imp",
            "TriggerPlaced id=1 stack=4 def=mire_imp",
            "PriorityReset p=0",
            "DecisionLogged OrderBlockersRequest->OrderBlockersResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "CardDrawn p=1 29->98",
            "SpellResolved stack=4 AbilityDraw",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "StepAdvanced CombatDamage",
            "DamageDealt src=92 amt=2 rec=83 combat=True dt=False life+0",
            "StateBasedActions [704.5g 83]",
            "ObjectMovedZone 83->99 Battlefield->Graveyard first_blade cause=sba lki=first_blade reason=[704.5g: lethal damage]",
            "RemovedFromCombat obj=83 reason=[704.5g: lethal damage]",
            "PriorityReset p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "StepAdvanced EndOfCombat",
            "PriorityReset p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
            "PriorityPassed p=1",
            "StepAdvanced Main2",
            "PriorityReset p=0",
            "DecisionLogged PriorityActionRequest->PriorityActionResponse",
        });
        Assert.Equal(expected, actual, "full ordered combat event list");
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception("could not assemble mana for death-shape test");
    }

    [MtgTest]
    public static void Test_Phase1_DeathShapeUnified_SpellAndSBA()
    {
        // 701.8 + 704: both spell-destroy and SBA lethal produce the same
        // first-class death fact — ObjectMovedZoneEvent BF->GY with LKI — and both
        // queue the victim's dies trigger off the logged move (TriggeringEventSeq).
        var decks = new List<List<string>>
        {
            Mixed(("swamp", 10), ("forest", 10), ("mire_imp", 2), ("murder", 2)),
            Mixed(("swamp", 10), ("forest", 10), ("mire_imp", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 313);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int imp0 = TestHelpers.SetupCreature(eng, 0, "mire_imp");
        int imp1 = TestHelpers.SetupCreature(eng, 1, "mire_imp");

        // Spell death: Murder the opponent's imp.
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int t0 = eng.Log.Count;
        EnsureMana(eng, 0, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 0, "murder");
        if (m < 0) throw new Exception("never drew Murder");
        TestHelpers.Cast(eng, 0, m, imp1);
        TestHelpers.ResolveAll(eng);
        var spellDeath = eng.Log.Skip(t0).OfType<ObjectMovedZoneEvent>()
            .First(e => e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard
                && e.NewObject.DefinitionId == "mire_imp");
        // SBA death: mark lethal damage on our own imp (704.5g).
        int t1 = eng.Log.Count;
        TestHelpers.GoToMainFor(eng, 0);
        eng.TestMarkDamage(imp0, 1);
        var sbaDeath = eng.Log.Skip(t1).OfType<ObjectMovedZoneEvent>()
            .First(e => e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard
                && e.NewObject.DefinitionId == "mire_imp");

        foreach (var death in new[] { spellDeath, sbaDeath })
        {
            // New identity (400.7): the graveyard object is a NEW id.
            Assert.NotEqual(death.OldObjectId, death.NewObject.Id);
            Assert.Equal("mire_imp", death.LastKnown.DefinitionId); // last-known info (608.2h)
            var q = eng.Log.OfType<TriggerQueuedEvent>()
                .First(t => t.Trigger.TriggeringEventSeq == death.Seq);
            Assert.Equal("mire_imp", q.Trigger.DefinitionId);
            Assert.Equal(CardEffect.DrawCards, q.Trigger.Effect);
        }
        Assert.True(spellDeath.CauseStackId.HasValue, "spell death cause = resolving Murder");
        Assert.Equal(1, spellDeath.LastKnown.ControllerIndex);
        Assert.False(sbaDeath.CauseStackId.HasValue, "SBA death cause = null");
        Assert.Equal(0, sbaDeath.LastKnown.ControllerIndex);
    }

    [MtgTest]
    public static void Test_Phase1_PreEventHook_IsIdentityInPhase2()
    {
        // The pre-event interception point exists and is the single commit path:
        // every GameEvent the engine commits passes through EffectHooks.Propose
        // (Engine.Append), and with no replacement effects registered it is the
        // identity (Phase 3 plugs in here; replay never re-runs detection).
        var eng = TestHelpers.New2P(seed: 5);
        TestHelpers.KeepAllMulligans(eng);
        var probe = new LifeChangedEvent(0, 0, eng.State.Players[0].Life + 1);
        var same = EffectHooks.Propose(probe, eng.State);
        Assert.True(ReferenceEquals(probe, same), "no replacements registered: hook is identity");
    }
}
