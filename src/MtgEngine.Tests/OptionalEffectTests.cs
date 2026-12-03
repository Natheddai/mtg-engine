using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>"You may" (0.3.29, schema v0.22, ruling 55a36c4 slice 4b; walkthrough 2026-12-03 §A with the ruling's changes 1-3): an
/// effect flagged `optional` asks its controller as it is reached on resolution (603.5, 608.2c, 608.2d); `ifYouDid` effects run only
/// if the last optional effect before them was performed. One OptionalEffectRequest for every optional effect, logged (I8).
/// A1: an ability whose targets are all illegal does nothing and asks nothing (608.2b).</summary>
public static class OptionalEffectTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Opt(string effect) => "{\"optional\":true," + effect.Substring(1);
    private static string IfDid(string effect) => "{\"ifYouDid\":true," + effect.Substring(1);
    private static string Draw => "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
    private static string Gain => "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}";
    private static string Trig(string on, string effect) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":{\"self\":true}},\"effects\":[" + effect + "]}";
    private static string Creature(string id, int p, int t, string abilities, string subtypes = "\"Human\"")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";
    // Vrondiss, Rage of Ancients without its d20: "Whenever this creature is dealt damage, you may create a 5/4 red and green Dragon
    // Spirit creature token with flying and 'When this token deals damage, sacrifice it.'"
    internal static readonly string Vrondiss = Creature("ym_vrondiss", 5, 6, Trig("isDealtDamage", Opt(TokenTriggerTests.DragonSpirit)), "\"Dragon\"");
    // Frodo, Adventurous Hobbit's attach: "Whenever Frodo enters or attacks, you may attach target Equipment you control with mana
    // value 2 or 3 to it."
    internal static readonly string Frodo = TriggeredTargetTests.Frodo.Replace("tg_frodo", "ym_frodo").Replace("{\"node\":\"attach\"", "{\"optional\":true,\"node\":\"attach\"");
    // "When this creature enters, you may draw a card." (fuzz: a triggered "you may")
    internal static readonly string Scholar = Creature("ym_scholar", 1, 1, Trig("entersBattlefield", Opt(Draw)));
    // "{T}: You may gain 1 life. If you do, draw a card." (fuzz and tests: an activated "you may" with an "if you do")
    internal static readonly string Lamp = "{\"id\":\"ym_lamp\",\"oracleId\":\"ym_lamp\",\"name\":\"ym_lamp\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
        + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + BCards.Tap + "],\"effects\":[" + Opt(Gain) + "," + IfDid(Draw) + "]}]}";
    internal static readonly string[] All = { Vrondiss, Frodo, Scholar, Lamp };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.22\",\"cards\":[" + string.Join(",", cards) + "]}";
    internal static readonly string[] FuzzIds = { "ym_scholar", "ym_lamp" };
    internal static IEnumerable<CardDefinition> FuzzLoad() => DslLoader.LoadFromJson(Doc(Scholar, Lamp)).All;

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TriggeredTargetTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(TokenTriggerTests.Doc(TokenTriggerTests.All)).All) merged[d.Id] = d; // tt_bear
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params (int P, string Id)[] later)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, later);
    private static int One(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int Tokens(GameEngine eng, int p) => eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static List<OptionalEffectResponse> Answers(GameEngine eng, int from)
        => eng.Log.Skip(from).OfType<DecisionLoggedEvent>().Select(d => d.Response).OfType<OptionalEffectResponse>().ToList();
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    /// <summary>Run with AutoHandleNonPriority answering "you may" with <paramref name="use"/>.</summary>
    private static void Answering(bool use, Action body)
    {
        var saved = TestHelpers.AutoOptionalUse;
        TestHelpers.AutoOptionalUse = use;
        try { body(); } finally { TestHelpers.AutoOptionalUse = saved; }
    }

    /// <summary>Vrondiss attacks and a 2/2 blocks it; it is dealt damage and its controller is asked. Yes: one Dragon Spirit. No:
    /// none, and the "no" is a logged decision (replay equal). Ablation NeverAsk (always perform) fails the "no" run.</summary>
    [MtgTest]
    public static void Test_YM_Vrondiss_YesAndNo()
    {
        void Run(bool use, bool ablate)
        {
            var eng = Setup(9501, new[] { (0, new[] { "ym_vrondiss" }), (1, new[] { "tt_bear" }) });
            if (ablate) eng.TestOptionalAblation = GameEngine.OptionalAblation.NeverAsk;
            Answering(use, () =>
            {
                int v = One(eng, 0, "ym_vrondiss"), bear = One(eng, 1, "tt_bear"), mark = eng.Log.Count;
                var dar = TestHelpers.SetupAttack(eng, 0);
                LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(v, 1)))));
                TestHelpers.FinishCombat(eng, _ => ImmutableArray.Create(new BlockAssignment(bear, v)));
                TestHelpers.ResolveAll(eng);
                var asked = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Where(d => d.Request is OptionalEffectRequest).ToList();
                Assert.Equal(1, asked.Count, "asked once, as the trigger resolves (603.5)");
                Assert.Equal(0, asked[0].Request.PlayerIndex, "its controller is asked");
                Assert.Equal(use, ((OptionalEffectResponse)asked[0].Response).Use, "the answer is logged (I8)");
                Assert.Equal(use ? 1 : 0, Tokens(eng, 0), use ? "yes: one Dragon Spirit" : "no: no token");
                CostModifierTests.Finish(eng);
            });
        }
        Run(true, false);
        Run(false, false);
        Fails(() => Run(false, true), "ablation NeverAsk");
    }

    /// <summary>Frodo enters with one legal Equipment (mana value 2): the target is chosen without a question (603.3d, one legal
    /// target) and on resolution its controller is asked. Yes: it moves onto Frodo. No: it stays. Then A1: Frodo attacks, the chosen
    /// Equipment is sacrificed in response, so on resolution every target is illegal: it does nothing and asks nothing (608.2b).</summary>
    [MtgTest]
    public static void Test_YM_Frodo_YesNo_AndNoQuestionWithoutALegalTarget()
    {
        foreach (bool use in new[] { true, false })
        {
            var eng = Setup(9502, new[] { (0, new[] { "tg_eq3" }) }, (0, "ym_frodo"));
            Answering(use, () =>
            {
                int eq3 = One(eng, 0, "tg_eq3"), mark = eng.Log.Count;
                CostModifierTests.FetchOnto(eng, 0, new[] { "ym_frodo" });
                TestHelpers.ResolveAll(eng);
                int frodo = One(eng, 0, "ym_frodo");
                Assert.Equal(1, Answers(eng, mark).Count, "asked once (one legal target, so no target question)");
                Assert.Equal(use ? frodo : -1, EffectHooks.HostOf(eng.State.Objects[eq3], eng.State)?.Id ?? -1, use ? "yes: attached" : "no: not attached");
                CostModifierTests.Finish(eng);
            });
        }
        var e2 = Setup(9503, new[] { (0, new[] { "tg_eq3" }) }, (0, "ym_frodo"));
        Answering(false, () => { CostModifierTests.FetchOnto(e2, 0, new[] { "ym_frodo" }); TestHelpers.ResolveAll(e2); });
        int f2 = One(e2, 0, "ym_frodo"), q3 = One(e2, 0, "tg_eq3");
        Answering(true, () =>
        {
            int mark = e2.Log.Count;
            var dar = TestHelpers.SetupAttack(e2, 0);
            LeaveForced.Ok(e2.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(f2, 1)))));
            Assert.True(e2.State.Stack.Any(s => s.DefinitionId == "ym_frodo"), "the attack trigger is on the stack");
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(e2, 0, q3, 1, null), "sacrifice the target in response");
            var sid = e2.State.Stack.Last(s => s.DefinitionId == "tg_eq3").StackId;
            while (e2.State.Stack.Any(s => s.StackId == sid)) LeaveForced.Ok(e2.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)e2.Pending!).RequestId, ((PriorityActionRequest)e2.Pending!).PlayerIndex, PriorityActionType.Pass)));
            TestHelpers.FinishCombat(e2, _ => ImmutableArray<BlockAssignment>.Empty);
            TestHelpers.ResolveAll(e2);
            var trig = e2.Log.Skip(mark).OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "ym_frodo");
            Assert.Equal(SpellOutcome.Fizzle, e2.Log.Skip(mark).OfType<SpellResolvedEvent>().Single(r => r.StackId == trig.StackId).Outcome, "608.2b: does nothing");
            Assert.Equal(0, Answers(e2, mark).Count, "A1: every target illegal, so no question");
        });
        CostModifierTests.Finish(e2);
    }

    /// <summary>"{T}: You may gain 1 life. If you do, draw a card." Yes: both. No: neither (608.2c: "if you do" reads the answer).
    /// Ablation IgnoreIfYouDid fails the "no" run (the draw happens anyway).</summary>
    [MtgTest]
    public static void Test_YM_Lamp_IfYouDo()
    {
        void Run(bool use, bool ablate)
        {
            var eng = Setup(9504, new[] { (0, new[] { "ym_lamp" }) });
            if (ablate) eng.TestOptionalAblation = GameEngine.OptionalAblation.IgnoreIfYouDid;
            Answering(use, () =>
            {
                int lamp = One(eng, 0, "ym_lamp"), life = eng.State.Players[0].Life, hand = eng.State.Players[0].Hand.Length, mark = eng.Log.Count;
                ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, lamp, 0, null), "activate the lamp");
                TestHelpers.ResolveAll(eng);
                Assert.Equal(1, Answers(eng, mark).Count, "asked once");
                Assert.Equal(life + (use ? 1 : 0), eng.State.Players[0].Life, use ? "yes: gained 1" : "no: no life");
                Assert.Equal(hand + (use ? 1 : 0), eng.State.Players[0].Hand.Length, use ? "if you do: drew a card" : "no: no card either");
                CostModifierTests.Finish(eng);
            });
        }
        Run(true, false);
        Run(false, false);
        Fails(() => Run(false, true), "ablation IgnoreIfYouDid");
    }

    /// <summary>LeaveForced row: a three-player game paused on the lamp's "you may" (player 0 asked); each seat leaves in turn.</summary>
    internal static GameEngine LeaveSetup()
    {
        var eng = CostModifierTests.SetupWith(Db(), 3, 9505, new[] { (0, new[] { "ym_lamp" }) }, Array.Empty<(int, string)>());
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, 0, "ym_lamp"), 0, null), "activate the lamp");
        LeaveForced.Until(eng, e => e.Pending is OptionalEffectRequest);
        return eng;
    }

    // ---------------------------------------------------------------- loader, versions, oracle, checker, describe
    [MtgTest]
    public static void Test_YM_Loader_VersionsConstraintOracleAndCheckCard()
    {
        foreach (var c in All)
        {
            var id = System.Text.Json.JsonDocument.Parse(c).RootElement.GetProperty("id").GetString();
            CostModifierTests.OracleAgrees(c, "0.22", DslLoader.LoadFromJson(Doc(c)).All.First(d => d.Id == id));
        }
        var v = DslLoader.LoadFromJson(Doc(Vrondiss)).All.First(d => d.Id == "ym_vrondiss");
        Assert.True(v.Triggers!.Single().Optional, "the trigger is optional");
        var lamp = DslLoader.LoadFromJson(Doc(Lamp)).All.First();
        Assert.True(lamp.Activated![0].Effects[0].Optional && lamp.Activated[0].Effects[1].IfYouDid, "the lamp's flags");
        void Rej(string card, string cause, string part, string ver = "0.22") => CostModifierTests.Rejected(card, cause, part, ver);
        string Spell(string eff) => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"spell\":{\"effects\":[" + eff + "]}}";
        string Act(params string[] effs) => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + BCards.Tap + "],\"effects\":[" + string.Join(",", effs) + "]}]}";
        string Tr(string eff) => Creature("t", 1, 1, Trig("entersBattlefield", eff));
        // I13: a v0.21 file keeps its verdicts (the flags are unknown there: Structure).
        Rej(Tr(Opt(Draw)), RejectionCauses.Structure, "optional", "0.21");
        Rej(Act(Opt(Gain), IfDid(Draw)), RejectionCauses.Structure, "optional", "0.21");
        // v0.22: named rejections.
        Rej(Spell(Opt(Draw)), RejectionCauses.Unimplemented, "an optional effect not implemented in a spell");
        Rej(Act(Gain, IfDid(Draw)), RejectionCauses.Constraint, "ifYouDidNeedsEarlierOptional");
        Rej(Act(IfDid(Draw), Opt(Gain)), RejectionCauses.Constraint, "ifYouDidNeedsEarlierOptional");
        Rej(Tr(IfDid(Draw)), RejectionCauses.Constraint, "ifYouDidNeedsEarlierOptional");
        // The oracle agrees on a grid of flag placements x kinds x versions.
        var cards = new[] { Tr(Opt(Draw)), Tr(IfDid(Draw)), Tr(Draw), Act(Opt(Gain), IfDid(Draw)), Act(Opt(Gain), Draw), Act(Gain, IfDid(Draw)), Act(IfDid(Draw), Opt(Gain)),
            Act(Opt(Gain), Opt(Draw)), Spell(Opt(Draw)), Spell(IfDid(Draw)), Act("{\"optional\":false," + Gain.Substring(1)) };
        foreach (var ver in new[] { "0.21", "0.22" })
            foreach (var c in cards)
                CostModifierTests.OracleAgrees(c, ver, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + c + "]}").All.First(x => x.Id == "t"));
        // The published checker drives them (its smoke stage answers yes).
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(All)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        Assert.Contains(Describe.Card(v), "you may create a token");
        Assert.Contains(Describe.Card(DslLoader.LoadFromJson(Doc(Frodo)).All.First()), "you may attach target Equipment");
    }
}
