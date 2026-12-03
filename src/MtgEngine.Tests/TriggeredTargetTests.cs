using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Targets for triggered abilities and a triggered attach (0.3.28, schema v0.21, ruling 55a36c4; walkthrough 2026-12-03 §B):
/// the controller chooses the target as the trigger is put on the stack (603.3d), after APNAP ordering (603.3b); with no legal target
/// the trigger is removed (logged); with one, it is that one (a forced choice is not asked); with several, an AbilityTargetsRequest
/// naming the trigger is asked. On resolution the target is checked again (608.2b). Frodo's form without its "you may" (slice 4b):
/// "Whenever Frodo enters or attacks, attach target Equipment you control with mana value 2 or 3 to it" (701.3a-c, 301.5c).</summary>
public static class TriggeredTargetTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string FrodoTarget = "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"],"
        + "\"stats\":[{\"stat\":\"manaValue\",\"op\":\">=\",\"value\":2},{\"stat\":\"manaValue\",\"op\":\"<=\",\"value\":3}]}";
    private static string Attach(string attachment) => "{\"node\":\"attach\",\"attachment\":" + attachment + ",\"to\":{\"self\":true}}";
    internal static readonly string Frodo = "{\"id\":\"tg_frodo\",\"oracleId\":\"tg_frodo\",\"name\":\"tg_frodo\",\"manaCost\":\"{W}\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[\"Halfling\"],\"power\":1,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"orOn\":[\"attacks\"],"
        + "\"source\":{\"self\":true}},\"effects\":[" + Attach(FrodoTarget) + "]}]}";
    private const string EquipKw = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}";
    private const string SacGain = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}";
    private static string Equipment(string id, string cost, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
           + "\"abilities\":[" + EquipKw + extra + "]}";
    private static readonly string Eq2 = Equipment("tg_eq2", "{2}");
    private static readonly string Eq3 = Equipment("tg_eq3", "{3}", "," + SacGain); // "Sacrifice this: you gain 1 life" (to leave in response)
    private static readonly string Eq4 = Equipment("tg_eq4", "{4}");
    internal static readonly string[] All = { Frodo, Eq2, Eq3, Eq4 };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.21\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms) board, params string[] later)
        => CostModifierTests.SetupWith(Db(), 2, seed, new[] { board }, later.Select(l => (0, l)).ToArray());
    private static int One(GameEngine eng, string id) => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id);
    private static int? Host(GameEngine eng, int id) => EffectHooks.HostOf(eng.State.Objects[id], eng.State)?.Id;
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }

    /// <summary>Player 0 attacks with Frodo; if a target is asked, <paramref name="pick"/> answers it (null: assert none is asked).
    /// Returns the asked options (empty if none). Combat then runs out.</summary>
    private static ImmutableArray<TargetOption> AttackWithFrodo(GameEngine eng, int frodo, Func<ImmutableArray<TargetOption>, int>? pick, Action? beforeResolve = null)
    {
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(frodo, 1)))));
        var asked = ImmutableArray<TargetOption>.Empty;
        if (eng.Pending is AbilityTargetsRequest atr)
        {
            Assert.True(atr.TriggerId != null, "a trigger's target request names the trigger");
            Assert.True(pick != null, "a target was asked: " + string.Join(",", atr.Options.Select(o => o.Label)));
            asked = atr.Options;
            LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, pick!(atr.Options))))));
        }
        beforeResolve?.Invoke();
        TestHelpers.FinishCombat(eng, _ => ImmutableArray<BlockAssignment>.Empty);
        TestHelpers.ResolveAll(eng);
        return asked;
    }

    /// <summary>The ruling's scenario: Frodo enters with a mana value 2 Equipment and a mana value 4 one on your side. Only the first
    /// is a legal target; with one legal target nothing is asked, and it moves onto Frodo (701.3a). Ablation IgnoreStats (both
    /// legal: a question is asked and the setup can't answer it) fails it.</summary>
    [MtgTest]
    public static void Test_TG_Frodo_Enters_AttachesTheOnlyLegalEquipment()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9401, (0, new[] { "tg_eq2", "tg_eq4" }), "tg_frodo");
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.IgnoreStats;
            try
            {
                int eq2 = One(eng, "tg_eq2"), eq4 = One(eng, "tg_eq4");
                int mark = eng.Log.Count;
                CostModifierTests.FetchOnto(eng, 0, new[] { "tg_frodo" });
                Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is AbilityTargetsRequest), "one legal target: not asked");
                TestHelpers.ResolveAll(eng);
                int frodo = One(eng, "tg_frodo");
                Assert.Equal(frodo, Host(eng, eq2) ?? -1, "the mana value 2 Equipment is attached to Frodo");
                Assert.Equal(-1, Host(eng, eq4) ?? -1, "the mana value 4 one is not");
                var placed = eng.Log.OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "tg_frodo");
                Assert.Equal(eq2, placed.Targets.Single().Id, "the target is on the stack item (logged at placement)");
                if (!ablate) CostModifierTests.Finish(eng);
            }
            finally { eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.None; }
        }
        Run(false);
        Fails(() => Run(true), "ablation IgnoreStats");
    }

    /// <summary>No legal target: Frodo enters with no Equipment, so its trigger is removed as it is put on the stack (603.3d, logged).
    /// Then two legal targets (mana value 2 and 3): attacking asks the controller (an AbilityTargetsRequest naming the trigger), the
    /// mana value 4 one is not offered, and the chosen one moves onto Frodo. Attacking again with the same choice: it is already
    /// attached, so nothing happens and there is no new timestamp (701.3b). Ablation ReattachSameHost fails it.</summary>
    [MtgTest]
    public static void Test_TG_Frodo_ChoosesAmongTwo_AndReattachDoesNothing()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9402, (0, new[] { "tg_frodo" }), "tg_eq2", "tg_eq3", "tg_eq4");
            if (ablate) eng.TestAttachAblation = GameEngine.AttachAblation.ReattachSameHost;
            int frodo = One(eng, "tg_frodo");
            Assert.True(eng.Log.OfType<TriggerDroppedEvent>().Any(d => d.Reason.Contains("603.3d")), "no legal target: removed (603.3d), logged");
            Assert.False(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "tg_frodo"), "never put on the stack");
            CostModifierTests.FetchOnto(eng, 0, new[] { "tg_eq2", "tg_eq3" }); CostModifierTests.FetchOnto(eng, 0, new[] { "tg_eq4" });
            int eq3 = One(eng, "tg_eq3");
            var asked = AttackWithFrodo(eng, frodo, o => eq3);
            Assert.Equal("tg_eq2,tg_eq3", string.Join(",", asked.Select(o => eng.State.Objects[o.Id].DefinitionId).OrderBy(x => x)), "two legal targets offered, not the mana value 4 one");
            Assert.Equal(frodo, Host(eng, eq3) ?? -1, "the chosen Equipment is attached");
            int attaches = eng.Log.OfType<AttachedEvent>().Count(a => a.AttachmentId == eq3);
            AttackWithFrodo(eng, frodo, o => eq3);
            Assert.Equal(attaches, eng.Log.OfType<AttachedEvent>().Count(a => a.AttachmentId == eq3), "701.3b: already attached, no new attach (no new timestamp)");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation ReattachSameHost");
    }

    /// <summary>608.2b: the chosen Equipment is sacrificed in response; on resolution the trigger's only target is illegal, so it does
    /// nothing (logged as fizzled). Ablation NoResolutionRecheck fails it.</summary>
    [MtgTest]
    public static void Test_TG_TargetLeft_TriggerDoesNothing()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9403, (0, new[] { "tg_eq2", "tg_eq3", "tg_frodo" }));
            TestHelpers.ResolveAll(eng);
            int frodo = One(eng, "tg_frodo"), eq3 = One(eng, "tg_eq3");
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.NoResolutionRecheck;
            try
            {
                int mark = eng.Log.Count;
                AttackWithFrodo(eng, frodo, o => eq3, () =>
                {
                    // In response (player 0 has priority with the trigger on the stack): sacrifice the target.
                    Assert.True(eng.State.Stack.Any(s => s.DefinitionId == "tg_frodo"), "the trigger is on the stack");
                    ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, eq3, 1, null), "sacrifice the Equipment");
                    var sid = eng.State.Stack.Last(s => s.DefinitionId == "tg_eq3").StackId;
                    while (eng.State.Stack.Any(s => s.StackId == sid)) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, ((PriorityActionRequest)eng.Pending!).PlayerIndex, PriorityActionType.Pass)));
                });
                var trig = eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "tg_frodo");
                var res = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Single(r => r.StackId == trig.StackId);
                Assert.Equal(SpellOutcome.Fizzle, res.Outcome, "608.2b: its only target is illegal, it does nothing");
                if (!ablate) CostModifierTests.Finish(eng);
            }
            finally { eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.None; }
        }
        Run(false);
        Fails(() => Run(true), "ablation NoResolutionRecheck");
    }

    /// <summary>LeaveForced row (walkthrough §B): a three-player game paused on a trigger's target request (player 0 chooses between two
    /// Equipment). Each seat leaves in turn; the placement is recomputed from state.</summary>
    internal static GameEngine LeaveSetup()
    {
        var eng = CostModifierTests.SetupWith(Db(), 3, 9405, new[] { (0, new[] { "tg_eq2", "tg_eq3", "tg_frodo" }) }, Array.Empty<(int, string)>());
        TestHelpers.ResolveAll(eng); // Frodo's enter trigger: two legal targets, so the engine asks
        if (eng.Pending is AbilityTargetsRequest { TriggerId: not null }) return eng;
        int frodo = One(eng, "tg_frodo");
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(frodo, 1)))));
        Assert.True(eng.Pending is AbilityTargetsRequest { TriggerId: not null }, "paused on the trigger's target");
        return eng;
    }

    // ---------------------------------------------------------------- loader, versions, oracle, checker
    private static string T(string attachment, string to = "{\"self\":true}")
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\","
           + "\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attach\",\"attachment\":" + attachment + ",\"to\":" + to + "}]}]}";

    [MtgTest]
    public static void Test_TG_Loader_VersionsShapesOracleAndCheckCard()
    {
        foreach (var c in All)
        {
            var id = System.Text.Json.JsonDocument.Parse(c).RootElement.GetProperty("id").GetString();
            CostModifierTests.OracleAgrees(c, "0.21", DslLoader.LoadFromJson(Doc(c)).All.First(d => d.Id == id));
        }
        var f = DslLoader.LoadFromJson(Doc(Frodo)).All.First().Triggers!.Single();
        Assert.Equal(CardEffect.Attach, f.Effect); Assert.True(f.TargetSpec != null, "the target selector rides the trigger");
        void Rej(string card, string cause, string part, string v = "0.21") => CostModifierTests.Rejected(card, cause, part, v);
        void Ok(string card, string v = "0.21")
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(x => x.Id == "t");
            CostModifierTests.OracleAgrees(card, v, d);
            Assert.True(d.Supported, card + ": " + d.UnsupportedReason);
        }
        // I13: a v0.20 file keeps its verdicts and causes.
        Rej(T(FrodoTarget), RejectionCauses.Position, "selector field 'mode' not legal at position attachment", "0.20");
        Rej(T("{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]}"), RejectionCauses.Unimplemented, "selector 'attachment' has no engine shape yet", "0.20"); // as 0.3.27 said
        // v0.21: accepted, and named rejections.
        Ok(T(FrodoTarget));
        Ok(T("{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"types\":[\"Artifact\"]}"));
        Rej(T("{\"self\":true}"), RejectionCauses.Unimplemented, "without a chosen target as its attachment"); // "attach this to it" (living weapon's form): not yet
        Rej(T("{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"opponent\",\"subtypes\":[\"Equipment\"]}"), RejectionCauses.Unimplemented, "selector 'attachment' has no engine shape yet");
        Rej(T("{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"supertypes\":[\"Legendary\"]}"), RejectionCauses.Unimplemented, "selector 'attachment' has no engine shape yet");
        Rej(T(FrodoTarget, "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}"), RejectionCauses.Constraint, "not an implemented shape");
        // The oracle agrees on a grid of attachment selectors x versions.
        var sels = new[] { FrodoTarget, "{\"self\":true}", "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\"}", "{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\"}",
            "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":2}]}", "{\"of\":\"permanent\",\"mode\":\"target\"}" };
        foreach (var v in new[] { "0.20", "0.21" })
            foreach (var s in sels)
                CostModifierTests.OracleAgrees(T(s), v, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + T(s) + "]}").All.First(x => x.Id == "t"));
        // The published checker drives it (removed for no target in the smoke game: 603.3d is evidence it triggered).
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(Frodo)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        Assert.Contains(Describe.Card(DslLoader.LoadFromJson(Doc(Frodo)).All.First()), "attach target Equipment you control with mana value 2 or greater and mana value 3 or less to it");
    }

    /// <summary>Ruling 55a36c4 item 3 (compiler finding at 1f6416d): the smoke stage can drive a "becomes blocked" trigger on a flier
    /// (a reach blocker). Araba Mothrider and Mothrider Samurai (Flying, Bushido 1) pass check-card.</summary>
    [MtgTest]
    public static void Test_TG_CheckCard_FlierWithBushido()
    {
        string Moth(string id, string cost, int p, int t) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],"
            + "\"subtypes\":[\"Human\",\"Samurai\"],\"power\":" + p + ",\"toughness\":" + t + ",\"keywords\":[\"flying\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":1}]}";
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(Moth("araba_mothrider", "{1}{W}", 1, 1), Moth("mothrider_samurai", "{3}{W}", 2, 2))));
        var res = doc.RootElement.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(2, res.Count, "two cards");
        foreach (var r in res)
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
    }
}
