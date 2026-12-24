using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// Slice C0 (ruling 5a5c02b §2; walkthrough C §7 findings F1 and F3).
//   F1: counters on an object are not retained when it moves from one zone to another (CR 122.2, CR effective 2026-11-06);
//       the new object starts with none. Two builders of a moved object exist (MoveZone, and the 616.1 resume's
//       RebuildProposed); each has a test, and one ablation (GameEngine.CAblation.KeepCountersAcrossMove) flips both.
//   F3: a step/draw trigger's `scope` was parsed and dropped. Player events: self ≡ you = the ability controller's own
//       upkeep / end step / draws; each = every player's. Ablation CAblation.DropStepScope restores the pre-fix reading.
// Every scenario ends with ValidateState + replay-from-log equality.

namespace MtgEngine.Tests;

public static class C0Tests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.5\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{1}{G}\","
            + "\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],\"power\":2,\"toughness\":2,\"abilities\":[" + abilities + "]}";

    // Sorcery: put target creature onto the battlefield (a battlefield-to-battlefield move: a new object, 400.7).
    private const string Blink =
        "{\"id\":\"c0_blink\",\"oracleId\":\"c0_blink\",\"name\":\"Test Blink\",\"manaCost\":\"{G}\",\"types\":[\"Sorcery\"],"
        + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"battlefield\"}]}}";

    private static string Repl(string ev, string scope, string node, string insteadParams)
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\"},\"instead\":{\"node\":\""
            + node + "\"" + insteadParams + "},\"duration\":\"indefinite\"}";

    private static readonly string Rip = Critter("c0_rip", "Rest Test", Repl("dies", "each", "moveZone", ",\"destination\":\"exile\""));
    private static readonly string Hush = Critter("c0_hush", "Hush Dies", Repl("dies", "you", "skip", ""));

    private static string StepTrig(string id, string on, string scope)
        => Critter(id, "Watcher " + on + " " + scope, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"scope\":\"" + scope
            + "\"},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":1}]}");

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        foreach (var d in over.All) Assert.True(d.Supported, $"{d.Id}: {d.UnsupportedReason}");
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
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
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    private static int CastFor(GameEngine eng, int player, string defId, int target)
    {
        TestHelpers.DrawUntilHas(eng, player, defId, 1);
        TestHelpers.GoToMainFor(eng, player);
        EnsureMana(eng, player, eng.Cards.Get(defId).Cost ?? ManaCost.Zero);
        int hid = TestHelpers.HandCardOf(eng, player, defId);
        if (hid < 0) throw new Exception($"{player} never drew {defId}");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, player, hid, target);
        return mark;
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    // ------------------------------------------------------------------ F1: MoveZone path

    private static int BlinkedCounters(GameEngine.CAblation ablation)
    {
        var db = Overlay(Blink);
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 16), ("c0_blink", 4)), TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 5101);
        eng.TestCAblation = ablation;
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        eng.TestSetCounters(bear, 2);
        Assert.Equal(2, eng.State.Objects[bear].PlusOneCounters);
        int mark = CastFor(eng, 0, "c0_blink", bear);
        TestHelpers.ResolveAll(eng);
        var moved = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == bear && m.NewObject.Zone == Zone.Battlefield);
        Assert.NotNull(moved, "the effect never put the creature onto the battlefield");
        Finish(eng);
        return moved!.NewObject.PlusOneCounters;
    }

    [MtgTest]
    public static void Test_C0_F1_CountersDoNotSurviveAZoneChange_MoveZone()
    {
        Assert.Equal(0, BlinkedCounters(GameEngine.CAblation.None)); // CR 122.2: the new object has no counters
    }

    [MtgTest]
    public static void Test_C0_F1_Ablation_KeepCounters_MoveZoneFails()
    {
        Assert.Equal(2, BlinkedCounters(GameEngine.CAblation.KeepCountersAcrossMove)); // the pre-fix bug, reproduced by the seam
    }

    // ------------------------------------------------------------------ F1: the 616.1 resume path (RebuildProposed)

    private static int ExiledAfterOrderCounters(GameEngine.CAblation ablation)
    {
        var db = Overlay(Rip, Hush);
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 20), ("c0_rip", 4), ("c0_hush", 4), ("grizzly", 4)),
            TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2)), 5102);
        eng.TestCAblation = ablation;
        int rip = TestHelpers.SetupCreature(eng, 0, "c0_rip");
        int hush = TestHelpers.SetupCreature(eng, 0, "c0_hush");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        eng.TestSetCounters(bear, 3);
        int ripId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == rip).Effect.Id;
        int hushId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
        int counters = -1;
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
            TestHelpers.GoToMainFor(eng, 1);
            EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
            int m = TestHelpers.HandCardOf(eng, 1, "murder");
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 1, m, bear);
            ReplacementOrderRequest? req = null;
            for (int i = 0; i < 500 && req == null; i++)
            {
                TestHelpers.AutoHandleNonPriority(eng);
                if (eng.Pending is ReplacementOrderRequest r) req = r;
                else if (eng.Pending is PriorityActionRequest pr)
                    Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
                else throw new Exception($"stuck on {eng.Pending?.GetType().Name ?? "null"}");
            }
            Assert.NotNull(req, "the death never paused for a 616.1 order");
            // Exile first: the move is rebuilt at resume (RebuildProposed), then committed as an exile.
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req!.RequestId, 0, ImmutableArray.Create(ripId, hushId)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().First(x => x.OldObjectId == bear);
            Assert.Equal(Zone.Exile, mv.NewObject.Zone);
            counters = mv.NewObject.PlusOneCounters;
            Finish(eng);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Finish(eng);
        return counters;
    }

    [MtgTest]
    public static void Test_C0_F1_CountersDoNotSurviveAZoneChange_ResumePath()
    {
        Assert.Equal(0, ExiledAfterOrderCounters(GameEngine.CAblation.None));
    }

    [MtgTest]
    public static void Test_C0_F1_Ablation_KeepCounters_ResumePathFails()
    {
        Assert.Equal(3, ExiledAfterOrderCounters(GameEngine.CAblation.KeepCountersAcrossMove));
    }

    // ------------------------------------------------------------------ F3: step-trigger scope

    /// <summary>Plays turns with a watcher on player 0's battlefield and returns, for every trigger it queued, the active player
    /// of the turn it was queued in, plus the controllers the queued triggers carry.</summary>
    private static (List<int> ActiveAtTrigger, List<int> Controllers) StepTriggerTurns(string on, string scope, GameEngine.CAblation ablation, ulong seed)
    {
        string id = "c0_w_" + on + "_" + scope;
        var db = Overlay(StepTrig(id, on, scope));
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 20), (id, 4)), TestHelpers.Deck(("forest", 24)), seed);
        eng.TestCAblation = ablation;
        int w = TestHelpers.SetupCreature(eng, 0, id);
        int mark = eng.Log.Count;
        TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 4);
        Assert.True(eng.State.Battlefield.Contains(w), "the watcher must survive the turns played");
        var active = new List<int>();
        var ctls = new List<int>();
        int cur = -1;
        foreach (var e in eng.Log.Skip(mark))
        {
            if (e is TurnStartedEvent ts) cur = ts.ActivePlayer;
            if (e is TriggerQueuedEvent tq && tq.Trigger.SourceObjectId == w) { active.Add(cur); ctls.Add(tq.Trigger.Controller); }
        }
        Finish(eng);
        return (active, ctls);
    }

    [MtgTest]
    public static void Test_C0_F3_YourUpkeepFiresOnlyInYourUpkeep()
    {
        var (active, ctls) = StepTriggerTurns("upkeep", "you", GameEngine.CAblation.None, 5201);
        Assert.True(active.Count >= 2, $"expected at least two of the controller's upkeeps in four turns (got {active.Count})");
        Assert.True(active.All(a => a == 0), "\"at the beginning of your upkeep\" fired in an opponent's upkeep");
        Assert.True(ctls.All(c => c == 0), "the trigger's controller is the watcher's controller (603.3a)");
    }

    [MtgTest]
    public static void Test_C0_F3_EachEndStepFiresEveryTurn()
    {
        var (active, _) = StepTriggerTurns("endStep", "each", GameEngine.CAblation.None, 5202);
        Assert.True(active.Contains(0) && active.Contains(1), "\"at the beginning of each end step\" fires in both players' turns");
    }

    [MtgTest]
    public static void Test_C0_F3_Ablation_DropScope_YourUpkeepFiresInOpponentsUpkeep()
    {
        var (active, _) = StepTriggerTurns("upkeep", "you", GameEngine.CAblation.DropStepScope, 5201);
        Assert.True(active.Contains(1), "with the scope dropped (pre-fix), a \"your upkeep\" trigger fires in the opponent's upkeep");
    }

    [MtgTest]
    public static void Test_C0_F3_EachDrawFiresOnAnOpponentsDraw()
    {
        var (active, ctls) = StepTriggerTurns("draw", "each", GameEngine.CAblation.None, 5203);
        Assert.True(active.Contains(1), "\"whenever a player draws a card\" fires on the opponent's draw");
        Assert.True(ctls.All(c => c == 0), "the trigger's controller is the watcher's controller, not the drawing player (603.3a)");
    }

    [MtgTest]
    public static void Test_C0_F3_Ablation_DropScope_EachDrawMissesOpponentsDraw()
    {
        var (active, _) = StepTriggerTurns("draw", "each", GameEngine.CAblation.DropStepScope, 5203);
        Assert.False(active.Contains(1), "with the scope dropped (pre-fix), an each-draw trigger is read as \"you\"");
    }

    [MtgTest]
    public static void Test_C0_F3_YouDrawFiresOnlyOnYourDraw()
    {
        var (active, _) = StepTriggerTurns("draw", "you", GameEngine.CAblation.None, 5204);
        Assert.True(active.Count >= 1 && active.All(a => a == 0), "\"whenever you draw a card\" fires only on the controller's draws here");
    }
}
