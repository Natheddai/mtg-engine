using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Replay: serialize log, rebuild from seed, compare (spec acceptance).
namespace MtgEngine.Tests;

public static class ReplayTests
{
    [MtgTest]
    public static void Test_Replay_SerializeLog_Rebuild_EqualAfterMulligan()
    {
        var eng = TestHelpers.New2P(seed: 121);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        string logJson = GameSerialization.LogToJson(eng.Log.ToList());
        var log2 = GameSerialization.LogFromJson(logJson);
        Assert.Equal(eng.Log.Count, log2.Count);
        var rebuilt = GameEngine.RebuildFromLog(log2);
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt),
            $"rebuilt state must equal (hash {GameSerialization.StateHash(eng.State)} vs {GameSerialization.StateHash(rebuilt)})");
    }

    [MtgTest]
    public static void Test_Replay_Snapshot_RoundTrip_Equal()
    {
        var eng = TestHelpers.New2P(seed: 122);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        string snap = GameSerialization.SnapshotToJson(eng.State);
        var back = GameSerialization.SnapshotFromJson(snap);
        Assert.True(GameSerialization.StatesEqual(eng.State, back), "snapshot round-trip must preserve state");
    }

    [MtgTest]
    public static void Test_Replay_AfterCastsAndCombatStubs_Equal()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 10), ("grizzly", 5)),
            TestHelpers.Deck(("forest", 10), ("grizzly", 5)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 123);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= 4 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        var rebuilt = GameEngine.RebuildFromLog(GameSerialization.LogFromJson(GameSerialization.LogToJson(eng.Log.ToList())));
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "mid-game replay must match");
        Assert.Equal(GameSerialization.StateHash(eng.State), GameSerialization.StateHash(rebuilt));
    }

    [MtgTest]
    public static void Test_Replay_EventsOnly_NoCardsDatabaseNeeded()
    {
        // The log is self-sufficient: RebuildFromLog takes ONLY the event list —
        // no Cards database, no RNG calls, no ID generation. Exercise it over a game
        // with casts, combat declarations, deaths and triggers, through a JSON round-trip.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 10), ("mire_imp", 5)),
            TestHelpers.Deck(("forest", 10), ("grizzly", 5)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 124);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 4);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "mire_imp", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int imp = TestHelpers.HandCardOf(eng, 0, "mire_imp");
        if (imp >= 0)
        {
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, imp);
            TestHelpers.ResolveAll(eng);
        }
        // Walk several full turns (combat declarations, draws, triggers) to enrich the log.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= 7 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        string json = GameSerialization.LogToJson(eng.Log.ToList());
        var log2 = GameSerialization.LogFromJson(json);
        Assert.Equal(eng.Log.Count, log2.Count);
        var rebuilt = GameEngine.RebuildFromLog(log2);
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "events-only rebuild must match live state");
        Assert.Equal(GameSerialization.StateHash(eng.State), GameSerialization.StateHash(rebuilt));
        Assert.True(rebuilt.QueuedTriggers.All(q => q.TriggerId < rebuilt.NextTriggerId), "trigger ids stay below watermark");
    }

    [MtgTest]
    public static void Test_Replay_SchemaV1Log_Rejected()
    {
        // Schema v1 logs (Phase 1 vocabulary) must not replay under the v2 applier.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20)),
            TestHelpers.Deck(("forest", 20)),
        };
        var v1 = new List<GameEvent>
        {
            new GameCreatedEvent(0, 1, 7UL, 2, decks, new List<string> { "P0", "P1" }),
        };
        bool threw = false;
        try { GameEngine.RebuildFromLog(v1); }
        catch (InvalidOperationException ex) { threw = ex.Message.Contains("v1"); }
        Assert.True(threw, "v1 log must be rejected with a schema error");
    }

    [MtgTest]
    public static void Test_Replay_LegacyCompatFields_Ignored()
    {
        // Migration (0.2.8) retired GameObject.ExtraPower/ExtraToughness
        // (quiescent 0 — no writer ever remained). A 0.2.7-era log still
        // carries those properties in its object payloads; the applier must
        // fold it identically. Nonzero legacy values prove no reader sums
        // them anymore (unknown JSON properties are ignored on the way in).
        var eng = TestHelpers.New2P(seed: 125);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        string json = GameSerialization.LogToJson(eng.Log.ToList());
        string legacy = json.Replace("\"tapped\":", "\"extraPower\":2,\"extraToughness\":3,\"tapped\":");
        var log2 = GameSerialization.LogFromJson(legacy);
        Assert.Equal(eng.Log.Count, log2.Count);
        var rebuilt = GameEngine.RebuildFromLog(log2);
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "legacy-compat log must fold identically");
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Replay_Pre029PumpEntriesFold()
    {
        // Pre-0.2.9 engines logged continuous entries with Node="pump" (the file
        // spelling rode straight into the log). The 0.2.9 loader normalizes new
        // entries to "modifyPT", but the 7c read path still folds the old
        // spelling — a 0.2.8-era log must replay identically under 0.2.9.
        var db = TestHelpers.Cards();
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 9), ("forest", 9), ("anthem_bearer", 4), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 24)),
        };
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = decks,
            Seed = 704,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int src = TestHelpers.SetupCreature(eng, 0, "anthem_bearer");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        var legacy = eng.Log.Select(e => e is ContinuousCreatedEvent c
            ? c with { Effect = c.Effect with { Node = "pump" } }
            : e).ToList();
        var rebuilt = GameEngine.RebuildFromLog(legacy);
        // Behavior is identical: the buddy still gets +1/+1 through the old spelling.
        Assert.Equal(3, EffectHooks.FullPower(rebuilt.Objects[buddy], rebuilt, db));
        Assert.Equal(3, EffectHooks.FullToughness(rebuilt.Objects[buddy], rebuilt, db));
        var live = eng.State.ContinuousEffects.Single(e => e.SourceObjectId == src);
        var leg = rebuilt.ContinuousEffects.Single(e => e.SourceObjectId == src);
        Assert.Equal(live with { Node = "pump" }, leg);
        // And modulo the spelling itself, the folded state is exactly the live one.
        var normalized = rebuilt with
        {
            ContinuousEffects = rebuilt.ContinuousEffects
                .Select(e => e.Node == "pump" ? e with { Node = "modifyPT" } : e).ToImmutableArray()
        };
        Assert.True(GameSerialization.StatesEqual(eng.State, normalized), "pre-0.2.9 pump entries must fold identically");
        FuzzTests.ValidateState(eng);
    }
}
