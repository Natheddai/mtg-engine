using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Durations/expiry slice (card-DSL v0.2, second batch): static durations
// (indefinite/untilEndOfTurn/whileSourceRemains/asLongAs+while), upkeep delay,
// continuousCreated/expired/retired events. Loader bindings, engine expiry /
// retirement / read-time gates, describe goldens, check-card smoke, manifest.

namespace MtgEngine.Tests;

public static class DurationTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Anthem(string id, string name, string duration, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],"
            + "\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"pump\","
            + "\"target\":\"otherCreaturesYouControl\",\"power\":1,\"toughness\":1,"
            + "\"duration\":\"" + duration + "\"" + extra + "}]}";

    private static string Eot()
        => Anthem("t_eot", "Ephemeral Anthem", "untilEndOfTurn");
    private static string Moon()
        => Anthem("t_moon", "Moonlit Anthem", "whileSourceRemains");
    private static string Long()
        => Anthem("t_long", "Lingering Anthem", "asLongAs",
            ",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}");
    private static string Cmd()
        => Anthem("t_cmd", "Command Anthem", "asLongAs",
            ",\"while\":{\"condition\":\"controlsCommander\"}");
    private static string DelayUpkeep()
        => "{\"id\":\"t_due\",\"oracleId\":\"t-due\",\"name\":\"Due Imp\",\"manaCost\":\"{1}{B}\",\"types\":[\"Creature\"],\"subtypes\":[\"Imp\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"delayUntil\":\"upkeep\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed, List<string>? commanders = null)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
            CommanderDefIds = commanders,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    private static List<string> OppMurder()
        => TestHelpers.Deck(("swamp", 20), ("murder", 4));

    private static void OpponentMurders(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        TestHelpers.Cast(eng, 1, m, victim);
        TestHelpers.ResolveAll(eng);
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    // --- loader bindings ---

    [MtgTest]
    public static void Test_Duration_StaticDurationsBind()
    {
        var db = Overlay(Eot(), Moon(), Long(), Cmd());
        var eot = db.Get("t_eot");
        Assert.True(eot.Supported, eot.UnsupportedReason ?? "");
        Assert.NotNull(eot.Statics);
        Assert.Equal(1, eot.Statics!.Count);
        Assert.Equal("modifyPT", eot.Statics[0].Node);
        Assert.Equal("otherCreaturesYouControl", eot.Statics[0].Target);
        Assert.Equal("untilEndOfTurn", eot.Statics[0].Duration);
        Assert.Null(eot.Statics[0].WhileControlsDef);
        Assert.False(eot.Statics[0].WhileRequiresCommander);
        Assert.Equal("whileSourceRemains", db.Get("t_moon").Statics![0].Duration);
        var lo = db.Get("t_long").Statics![0];
        Assert.Equal("asLongAs", lo.Duration);
        Assert.Equal("grizzly", lo.WhileControlsDef);
        Assert.False(lo.WhileRequiresCommander);
        var cm = db.Get("t_cmd").Statics![0];
        Assert.Equal("asLongAs", cm.Duration);
        Assert.Null(cm.WhileControlsDef);
        Assert.True(cm.WhileRequiresCommander, "controlsCommander while must set the flag");
    }

    [MtgTest]
    public static void Test_Duration_AsLongAsRequiresWhile()
    {
        var bad = Anthem("x_al", "X", "asLongAs");
        var d = DslLoader.LoadFromJson(Doc(bad)).Get("x_al");
        Assert.False(d.Supported);
        Assert.Contains(d.UnsupportedReason ?? "", "while");
    }

    [MtgTest]
    public static void Test_Duration_WhileOnlyWithAsLongAs()
    {
        var bad = Anthem("x_w", "X", "indefinite", ",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}");
        var d = DslLoader.LoadFromJson(Doc(bad)).Get("x_w");
        Assert.False(d.Supported);
        Assert.Contains(d.UnsupportedReason ?? "", "while");
        var bad2 = Anthem("x_w2", "X", "untilEndOfTurn", ",\"while\":{\"condition\":\"controls\",\"permanent\":\"grizzly\"}");
        Assert.False(DslLoader.LoadFromJson(Doc(bad2)).Get("x_w2").Supported);
    }

    [MtgTest]
    public static void Test_Duration_WhileShapes()
    {
        // controls without a permanent, and controlsCommander with one, both fail loudly.
        var bad1 = Anthem("x_1", "X", "asLongAs", ",\"while\":{\"condition\":\"controls\"}");
        Assert.False(DslLoader.LoadFromJson(Doc(bad1)).Get("x_1").Supported);
        var bad2 = Anthem("x_2", "X", "asLongAs", ",\"while\":{\"condition\":\"controlsCommander\",\"permanent\":\"grizzly\"}");
        var b2 = DslLoader.LoadFromJson(Doc(bad2)).Get("x_2");
        Assert.False(b2.Supported);
        Assert.Contains(b2.UnsupportedReason ?? "", "controlsCommander");
        var bad3 = Anthem("x_3", "X", "asLongAs", ",\"while\":{\"condition\":\"flying\",\"permanent\":\"grizzly\"}");
        Assert.False(DslLoader.LoadFromJson(Doc(bad3)).Get("x_3").Supported);
    }

    [MtgTest]
    public static void Test_Duration_AsymmetricPumpUnsupported()
    {
        var bad = Anthem("x_asym", "X", "indefinite").Replace("\"power\":1,\"toughness\":1", "\"power\":2,\"toughness\":1");
        var d = DslLoader.LoadFromJson(Doc(bad)).Get("x_asym");
        Assert.False(d.Supported);
        Assert.Contains(d.UnsupportedReason ?? "", "symmetric");
    }

    [MtgTest]
    public static void Test_Duration_LayerNodesBindNow()
    {
        // Layers slice: the former layer-engine holdouts bind with strict pairing.
        var grant = "{\"id\":\"x_gr\",\"oracleId\":\"x-gr\",\"name\":\"X\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"grantKeyword\",\"target\":\"otherCreaturesYouControl\",\"keyword\":\"flying\",\"duration\":\"indefinite\"}]}";
        var g = DslLoader.LoadFromJson(Doc(grant)).Get("x_gr");
        Assert.True(g.Supported, g.UnsupportedReason ?? "");
        Assert.Equal("grantKeyword", g.Statics![0].Node);
        Assert.Equal("flying", g.Statics[0].Keyword);
        var setpt = "{\"id\":\"x_sp\",\"oracleId\":\"x-sp\",\"name\":\"X\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"setPT\",\"target\":\"otherCreaturesYouControl\",\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\"}]}";
        var s = DslLoader.LoadFromJson(Doc(setpt)).Get("x_sp");
        Assert.True(s.Supported, s.UnsupportedReason ?? "");
        Assert.Equal(1, s.Statics![0].Power);
        // grantKeyword without a keyword still fails naming the node.
        var bad = "{\"id\":\"x_bg\",\"oracleId\":\"x-bg\",\"name\":\"X\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"grantKeyword\",\"target\":\"otherCreaturesYouControl\",\"duration\":\"indefinite\"}]}";
        var b = DslLoader.LoadFromJson(Doc(bad)).Get("x_bg");
        Assert.False(b.Supported);
        Assert.Contains(b.UnsupportedReason ?? "", "grantKeyword");
    }

    [MtgTest]
    public static void Test_Duration_UpkeepDelayBinds()
    {
        var db = Overlay(DelayUpkeep());
        var d = db.Get("t_due");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.NotNull(d.Triggers);
        Assert.Equal(TurnStep.Upkeep, d.Triggers![0].DelayedUntilStep);
        // Unknown steps still fail loudly.
        var bad = DelayUpkeep().Replace("\"delayUntil\":\"upkeep\"", "\"delayUntil\":\"drawStep\"");
        var b = DslLoader.LoadFromJson(Doc(bad)).Get("t_due");
        Assert.False(b.Supported);
        Assert.Contains(b.UnsupportedReason ?? "", "drawStep");
    }

    // --- engine execution ---

    [MtgTest]
    public static void Test_Duration_UntilEndOfTurnExpiresInCleanup()
    {
        var db = Overlay(Eot());
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("t_eot", 4), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 24)), 701);
        // Buddy first: setting the source up advances a turn, and an
        // until-end-of-turn effect created earlier would already have expired.
        int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int src = TestHelpers.SetupCreature(eng, 0, "t_eot");
        var created = eng.Log.OfType<ContinuousCreatedEvent>().FirstOrDefault(e => e.Effect.SourceObjectId == src);
        Assert.NotNull(created, "entering source must create its continuous effect");
        Assert.Equal("untilEndOfTurn", created!.Effect.Duration);
        var mv = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.NewObject.Id == src);
        Assert.NotNull(mv);
        Assert.Equal(mv!.Seq, created.Effect.Timestamp, "timestamp = the entry event's Seq (613.7)");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        Assert.Equal(3, EffectHooks.FullToughness(eng.State.Objects[buddy], eng.State, db));
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<ContinuousExpiredEvent>().Any(e => e.EffectId == created.Effect.Id),
            "until-end-of-turn effect must expire in cleanup (514.2)");
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        Assert.Equal(2, EffectHooks.FullToughness(eng.State.Objects[buddy], eng.State, db));
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Duration_IndefiniteSurvivesTurn()
    {
        var db = TestHelpers.Cards();
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("anthem_bearer", 4), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 24)), 702);
        int src = TestHelpers.SetupCreature(eng, 0, "anthem_bearer");
        int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
        Assert.True(eng.Log.OfType<ContinuousCreatedEvent>().Any(e => e.Effect.SourceObjectId == src),
            "indefinite anthem must also ride the created-event path");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 + 1 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1500);
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        Assert.Equal(0, eng.Log.OfType<ContinuousExpiredEvent>().Count(), "indefinite never expires");
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Duration_WhileSourceRemainsRetires()
    {
        var db = Overlay(Moon());
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("t_moon", 4), ("grizzly", 2)),
            OppMurder(), 703);
        int src = TestHelpers.SetupCreature(eng, 0, "t_moon");
        int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        OpponentMurders(eng, src);
        Assert.False(eng.State.Battlefield.Contains(src), "source must die to Murder");
        var created = eng.Log.OfType<ContinuousCreatedEvent>().First(e => e.Effect.SourceObjectId == src);
        Assert.True(eng.Log.OfType<ContinuousRetiredEvent>().Any(e => e.EffectId == created.Effect.Id),
            "source leaving retires its effect (611.2a)");
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Duration_IndefiniteRetiresWhenSourceLeaves()
    {
        // Indefinite statics still end with their source (611.2a): no dangling pumps.
        var db = TestHelpers.Cards();
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("anthem_bearer", 4), ("grizzly", 2)),
            OppMurder(), 704);
        int src = TestHelpers.SetupCreature(eng, 0, "anthem_bearer");
        int buddy = TestHelpers.SetupCreature(eng, 0, "grizzly");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        OpponentMurders(eng, src);
        var created = eng.Log.OfType<ContinuousCreatedEvent>().First(e => e.Effect.SourceObjectId == src);
        Assert.True(eng.Log.OfType<ContinuousRetiredEvent>().Any(e => e.EffectId == created.Effect.Id));
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Duration_AsLongAsControlsGate()
    {
        var db = Overlay(Long());
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("t_long", 4), ("grizzly", 2)),
            OppMurder(), 705);
        int src = TestHelpers.SetupCreature(eng, 0, "t_long");
        var created = eng.Log.OfType<ContinuousCreatedEvent>().First(e => e.Effect.SourceObjectId == src);
        Assert.Equal("asLongAs", created.Effect.Duration);
        Assert.Equal("grizzly", created.Effect.WhileControlsDef);
        // Gate closed: no grizzly yet, so the second copy is unpumped.
        int buddy = TestHelpers.SetupCreature(eng, 0, "t_long");
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        int before = eng.Log.Count;
        // Gate opens: the grizzly arrives and the read-time gate applies with no new events.
        int named = TestHelpers.SetupCreature(eng, 0, "grizzly");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        Assert.Equal(0, eng.Log.OfType<ContinuousCreatedEvent>().Count(e => e.Seq >= before && e.Effect.SourceObjectId == src),
            "asLongAs re-checks at application: no new facts when the gate opens");
        // Gate closes: the named permanent dies and the bonus goes with it.
        OpponentMurders(eng, named);
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[buddy], eng.State, db));
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Duration_AsLongAsCommanderGate()
    {
        var db = Overlay(Cmd());
        // Without the designated commander, the gate stays closed.
        var eng0 = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("t_cmd", 4), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 24)), 706);
        TestHelpers.SetupCreature(eng0, 0, "t_cmd");
        Assert.Equal(0, eng0.Log.OfType<ContinuousCreatedEvent>()
            .Count(e => EffectHooks.WhileHolds(e.Effect, 0, eng0.State, o => EffectHooks.DerivedController(o, eng0.State, db))),
            "no holding asLongAs-commander entry without the commander");
        // With the commander designated (itself) and controlled, the gate holds.
        var eng1 = Fresh2P(db, TestHelpers.Deck(("plains", 9), ("forest", 9), ("t_cmd", 4), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 24)), 707, new List<string> { "t_cmd", null! /* W1: seat 1 has no commander; NewGame skips a null entry (name mode, O-24) */ });
        TestHelpers.SetupCreature(eng1, 0, "t_cmd");
        int buddy = TestHelpers.SetupCreature(eng1, 0, "grizzly");
        Assert.True(eng1.Log.OfType<ContinuousCreatedEvent>()
            .Any(e => EffectHooks.WhileHolds(e.Effect, 0, eng1.State, o => EffectHooks.DerivedController(o, eng1.State, db))));
        Assert.Equal(3, EffectHooks.FullPower(eng1.State.Objects[buddy], eng1.State, db));
        AssertReplayEqual(eng1);
        FuzzTests.ValidateState(eng1);
    }

    [MtgTest]
    public static void Test_Duration_UpkeepDelayFiresAtUpkeep()
    {
        var db = Overlay(DelayUpkeep());
        var eng = Fresh2P(db, TestHelpers.Deck(("swamp", 20), ("t_due", 4)),
            OppMurder(), 708);
        int src = TestHelpers.SetupCreature(eng, 0, "t_due");
        OpponentMurders(eng, src);
        var made = eng.Log.OfType<DelayedTriggerCreatedEvent>()
            .FirstOrDefault(e => e.Delayed.DefinitionId == "t_due");
        Assert.NotNull(made, "dies trigger with delayUntil upkeep must create a delayed trigger");
        Assert.Equal(TurnStep.Upkeep, made!.Delayed.FireStep);
        TestHelpers.PassUntil(eng, e => e.Log.OfType<DelayedTriggerFiredEvent>()
            .Any(f => f.TriggerId == made.Delayed.TriggerId), 1500);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "t_due"),
            "upkeep-delayed trigger must be placed at upkeep");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>()
            .Any(e => e.Outcome == SpellOutcome.AbilityDraw && e.Seq > made.Seq),
            "upkeep-delayed trigger must resolve its draw");
        AssertReplayEqual(eng);
        FuzzTests.ValidateState(eng);
    }

    // --- describe goldens ---

    [MtgTest]
    public static void Test_Duration_DescribeGoldens()
    {
        var db = Overlay(Eot(), Moon(), Long(), Cmd());
        Assert.Contains(Describe.Card(db.Get("t_eot")), "until end of turn");
        Assert.Contains(Describe.Card(db.Get("t_moon")), "for as long as Moonlit Anthem remains on the battlefield");
        Assert.Contains(Describe.Card(db.Get("t_long")), "as long as you control a grizzly");
        Assert.Contains(Describe.Card(db.Get("t_cmd")), "as long as you control your commander");
    }

    // --- check-card + manifest ---

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    [MtgTest]
    public static void Test_Duration_CheckCardPass()
    {
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Eot())), "t_eot").StartsWith("pass"), "eot anthem must pass");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Moon())), "t_moon").StartsWith("pass"), "whileSourceRemains anthem must pass");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Long())), "t_long").StartsWith("pass"), "asLongAs-controls anthem must pass");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Cmd())), "t_cmd").StartsWith("pass"), "asLongAs-commander anthem must pass");
    }

    [MtgTest]
    public static void Test_Duration_ManifestLists()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.41", root.GetProperty("dsl").GetString());
        var durs = root.GetProperty("durations").EnumerateArray().Select(e => e.GetString()).ToList();
        foreach (var d in new[] { "indefinite", "untilEndOfTurn", "whileSourceRemains", "asLongAs" })
            Assert.True(durs.Contains(d), "manifest must list duration " + d);
        Assert.Equal(0, root.GetProperty("durationsDefinedNotImplemented").EnumerateArray().Count());
        var steps = root.GetProperty("steps").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.True(steps.Contains("endStep") && steps.Contains("upkeep"), "manifest must list both delay steps");
        Assert.Equal(0, root.GetProperty("stepsDefinedNotImplemented").EnumerateArray().Count());
    }
}
