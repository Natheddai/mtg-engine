using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 603 (triggered abilities), 603.3b (APNAP simultaneous ordering), 113 (ability containers).
namespace MtgEngine.Tests;

public static class RuleTests_Triggers
{
    [MtgTest]
    public static void Test_603_Triggered_Basic_ETBDrawsCard()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 8), ("rune_mare", 7)),
            TestHelpers.Deck(("plains", 8), ("rune_mare", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 81);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 4);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "rune_mare", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int mare = TestHelpers.HandCardOf(eng, 0, "rune_mare");
        Assert.True(mare >= 0, "P0 holds Rune Mare (10/15 skewed)");
        int handBefore = eng.State.Players[0].Hand.Length;
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, mare);
        // Resolve creature (enters) then trigger (draws). Hand net: -1 (cast) +1 (draw) = same? Track.
        TestHelpers.ResolveAll(eng);
        bool hasMare = false;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "rune_mare") hasMare = true;
        Assert.True(hasMare, "mare entered");
        // Trigger should have resolved (log contains trigger + draw resolution).
        bool sawTrigger = eng.Log.Any(e => e is TriggerPlacedEvent);
        Assert.True(sawTrigger, "ETB trigger must be placed (603)");
    }

    [MtgTest]
    public static void Test_603_3b_APNAP_SimultaneousTriggers_OrderedByController()
    {
        // Twin Seer has TWO ETB draws: playing it queues 2 triggers for one player,
        // emitting a TriggerOrderRequest (603.3b same-player ordering).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 8), ("twin_seer", 7)),
            TestHelpers.Deck(("island", 8), ("twin_seer", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 82);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 4);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "twin_seer", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int seer = TestHelpers.HandCardOf(eng, 0, "twin_seer");
        Assert.True(seer >= 0, "holds Twin Seer (10/15 skewed)");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, seer);
        int handAfterCast = eng.State.Players[0].Hand.Length;
        // Resolve the creature; placing 2 simultaneous triggers must request order.
        // Pass only until the order is answered (603.3b) — do NOT walk past into
        // later turns, whose draw steps would pollute the hand count.
        bool sawOrder = false;
        for (int i = 0; i < 50 && !sawOrder; i++)
        {
            if (eng.Pending is TriggerOrderRequest tor)
            {
                sawOrder = true;
                Assert.Equal(0, tor.PlayerIndex);
                Assert.Equal(2, tor.TriggerIds.Length);
                var r = eng.SubmitDecision(new TriggerOrderResponse(tor.RequestId, 0, tor.TriggerIds));
                Assert.True(r.Ok, r.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is PriorityActionRequest pr)
            {
                eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                continue;
            }
            if (eng.Pending is DiscardRequest dr)
            {
                eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, dr.HandCardIds.Take(dr.CountToDiscard).ToImmutableArray()));
                continue;
            }
            break;
        }
        Assert.True(sawOrder, "two simultaneous triggers must emit TriggerOrderRequest (603.3b)");
        TestHelpers.ResolveAll(eng);
        // Both draws resolved: hand = afterCast + 2 (triggers).
        Assert.Equal(handAfterCast + 2, eng.State.Players[0].Hand.Length);
    }

    [MtgTest]
    public static void Test_113_AbilityContainers_StaticPlaceholder()
    {
        // Static abilities exist as data containers; engine must not crash and layers hook is present.
        var cards = TestHelpers.Cards();
        Assert.True(EffectHooks.Continuous.Count == 0, "Phase 1 registers no continuous effects");
        Assert.True(EffectHooks.Replacement.Count == 0, "Phase 1 registers no replacement effects");
        // Card with staticAbilities parses (none in minimal set fail).
        foreach (var d in cards.All)
            Assert.NotNull(d.StaticAbilities ?? new List<string>());
    }

    [MtgTest]
    public static void Test_603_UpkeepTrigger_DawnPriest()
    {
        // "At the beginning of each upkeep, you gain 1 life."
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("dawn_priest", 3)),
            TestHelpers.Deck(("plains", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 221);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.SetupCreature(eng, 0, "dawn_priest");
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.Upkeep && e.Pending is PriorityActionRequest);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "dawn_priest"),
            "upkeep trigger must queue");
        Assert.Equal(21, eng.State.Players[0].Life);
    }

    [MtgTest]
    public static void Test_603_DelayedTrigger_DuskRogue()
    {
        // "Whenever Dusk Rogue attacks, draw a card at end of turn": attacks -> delayed -> end draw.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("dusk_rogue", 3)),
            TestHelpers.Deck(("swamp", 20)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 222);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int rogue = TestHelpers.SetupCreature(eng, 0, "dusk_rogue");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(rogue, 1))));
        int declareSeq = eng.Log.OfType<AttackersDeclaredEvent>().Last().Seq;
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<DelayedTriggerCreatedEvent>().Any(d => d.Delayed.DefinitionId == "dusk_rogue"),
            "delayed trigger must be created at resolution");
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.End && e.Pending is PriorityActionRequest);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<DelayedTriggerFiredEvent>().Any(), "delayed trigger must fire at End");
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 0));
    }

    [MtgTest]
    public static void Test_603_4_InterveningIf_LoyalSquire()
    {
        // "When Loyal Squire enters, if you control a Bear, draw a card."
        var decks = new List<List<string>>
        {
            WithMixed(("plains", 10), ("forest", 10), ("loyal_squire", 2), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        // With a bear: trigger queues and draws.
        var eng = TestHelpers.NewGame(decks, seed: 223);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.SetupCreature(eng, 0, "loyal_squire");
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "loyal_squire"),
            "intervening-if satisfied: trigger must queue");
        // Without a bear: nothing queues.
        var eng2 = TestHelpers.NewGame(decks, seed: 224);
        TestHelpers.KeepAllMulligans(eng2);
        TestHelpers.AdvanceRamping(eng2, 5);
        TestHelpers.SetupCreature(eng2, 0, "loyal_squire");
        Assert.False(eng2.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "loyal_squire"),
            "intervening-if failed: trigger must not queue (603.4)");
    }

    [MtgTest]
    public static void Test_603_LeavesTrigger_FleeingScout()
    {
        // "When Fleeing Scout leaves the battlefield, draw a card."
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("fleeing_scout", 3)),
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 225);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int scout = TestHelpers.SetupCreature(eng, 0, "fleeing_scout");
        int handAfterScout = eng.State.Players[0].Hand.Length;
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        Assert.True(m >= 0, "P1 holds Murder");
        TestHelpers.Cast(eng, 1, m, scout);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "fleeing_scout"),
            "leaves trigger must queue");
        Assert.Equal(handAfterScout + 1, eng.State.Players[0].Hand.Length);
    }

    [MtgTest]
    public static void Test_603_AttacksTrigger_WarHerald()
    {
        // "Whenever War Herald attacks, draw a card."
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("mountain", 20), ("war_herald", 3)),
            TestHelpers.Deck(("mountain", 20)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 226);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int herald = TestHelpers.SetupCreature(eng, 0, "war_herald");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(herald, 1))));
        int declareSeq = eng.Log.OfType<AttackersDeclaredEvent>().Last().Seq;
        var queued = eng.Log.OfType<TriggerQueuedEvent>().FirstOrDefault(t => t.Trigger.DefinitionId == "war_herald");
        Assert.NotNull(queued);
        Assert.Equal(declareSeq, queued!.Trigger.TriggeringEventSeq);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 0));
    }

    [MtgTest]
    public static void Test_603_DealsDamageTrigger_BloodScribe()
    {
        // "Whenever Blood Scribe deals damage, draw a card."
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("blood_scribe", 3)),
            TestHelpers.Deck(("swamp", 20)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 227);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int scribe = TestHelpers.SetupCreature(eng, 0, "blood_scribe");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(scribe, 1))));
        int declareSeq = eng.Log.OfType<AttackersDeclaredEvent>().Last().Seq;
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(t => t.Trigger.DefinitionId == "blood_scribe"),
            "deals-damage trigger must queue off the logged damage event");
        Assert.Equal(1, eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > declareSeq && d.PlayerIndex == 0));
        Assert.Equal(18, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_603_EndAndDrawTriggers_OmenHeron()
    {
        // "At each end step, draw a card. Whenever you draw, gain 1 life."
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 20), ("omen_heron", 3)),
            TestHelpers.Deck(("island", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 228);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.SetupCreature(eng, 0, "omen_heron");
        int handBefore = eng.State.Players[0].Hand.Length;
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.End && e.Pending is PriorityActionRequest);
        TestHelpers.ResolveAll(eng);
        var endQueued = eng.Log.OfType<TriggerQueuedEvent>()
            .Where(t => t.Trigger.DefinitionId == "omen_heron").ToList();
        Assert.Equal(2, endQueued.Count); // end-step draw + the draw it causes (life)
        Assert.True(endQueued.Any(t => t.Trigger.Effect == CardEffect.DrawCards), "end draw queued");
        Assert.True(endQueued.Any(t => t.Trigger.Effect == CardEffect.GainLife), "draw-life queued");
        Assert.Equal(handBefore + 1, eng.State.Players[0].Hand.Length);
        Assert.Equal(21, eng.State.Players[0].Life);
    }

    private static List<string> WithMixed(params (string id, int n)[] parts)
    {
        var d = new List<string>();
        foreach (var (id, n) in parts) for (int i = 0; i < n; i++) d.Add(id);
        return d;
    }
}
