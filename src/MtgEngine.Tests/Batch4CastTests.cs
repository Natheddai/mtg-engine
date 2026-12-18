using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 "can't cast" (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §4; 101.2, 601.3). Rule of Law's static
/// cantCast {players: eachPlayer, moreThan: 1} and Silence's spell cantCast {players: opponents, duration: untilEndOfTurn}, both read
/// by GameEngine.CastProhibited: a forbidden cast is never offered and is rejected when submitted (I15). Every scenario:
/// ValidateState + replay-from-log equality.</summary>
public static class Batch4CastTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";

    internal static readonly string Law = Card("b4_law", "{0}", "\"Enchantment\"",
        "\"abilities\":[{\"kind\":\"static\",\"static\":\"cantCast\",\"players\":\"eachPlayer\",\"moreThan\":1,\"duration\":\"whileSourceRemains\"}]");
    internal static readonly string Silence = Card("b4_silence", "{0}", "\"Instant\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"cantCast\",\"players\":\"opponents\",\"duration\":\"untilEndOfTurn\"}]}");
    internal static readonly string Gain = Card("b4_gain", "{0}", "\"Instant\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}");
    internal static readonly string Counter = Card("b4_counter", "{0}", "\"Instant\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}");
    internal static readonly string[] All = { Law, Silence, Gain, Counter };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, (int, string[])[] boards, (int, string)[] later, params string[] p0Spells)
    {
        var eng = CostModifierTests.SetupWith(Db(), 2, seed, boards, later, p0Spells);
        foreach (var g in p0Spells.GroupBy(x => x)) TestHelpers.DrawUntilHas(eng, 0, g.Key, g.Count());
        foreach (var (p, id) in later) TestHelpers.DrawUntilHas(eng, p, id);
        int t = eng.State.TurnNumber; // a fresh turn of seat 0's: the setup's own casts (the fetch) count this turn
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        return eng;
    }
    private static bool Offered(GameEngine eng, int p, string def)
        => eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == p
           && pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.DefinitionId == def);
    private static SubmitResult TryCast(GameEngine eng, int p, string def)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        return eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, p, def)));
    }
    private static void Refused(SubmitResult r, string what)
    {
        Assert.False(r.Ok, what + " is refused");
        Assert.Contains(r.Rejection!.Reason, "(101.2)");
    }
    private static void Pass(GameEngine eng, int p)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.Equal(p, pr.PlayerIndex, "priority holder");
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.Pass)));
        TestHelpers.AutoHandleNonPriority(eng);
    }
    private static int Cast(GameEngine eng, int p, string def) => eng.State.Players[p].SpellsCastThisTurn;

    [MtgTest]
    public static void Test_B4_CantCast_Loader_VersionGate_Sentences()
    {
        var ds = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Law, Silence)).All.ToDictionary(d => d.Id);
        Assert.True(ds["b4_law"].Supported && ds["b4_law"].RuleStatics is { Count: 1 } rs && rs[0] == new RuleStaticDef("cantCast", null, "eachPlayer", 1), "Rule of Law: one cantCast rule static");
        Assert.True(ds["b4_silence"].Supported && ds["b4_silence"].Effect == CardEffect.CantCast, "Silence: a cantCast spell");
        Assert.Contains(Describe.Card(ds["b4_law"]), "Each player can't cast more than one spell each turn.");
        Assert.Contains(Describe.Card(ds["b4_silence"]), "Your opponents can't cast spells this turn.");
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(Law, Silence).Replace("\"" + V + "\"", "\"0.27\"")).All)
            Assert.False(d.Supported, d.Id + ": cantCast needs a v0.28 file");
    }

    [MtgTest]
    public static void Test_B4_RuleOfLaw_SecondSpellForbidden_EachPlayer_ResetEachTurn()
    {
        var eng = Setup(42301, new[] { (0, new[] { "b4_law" }) }, new[] { (1, "b4_gain") }, "b4_gain", "b4_gain");
        Assert.Equal(0, Cast(eng, 0, ""), "no spell yet this turn");
        Assert.True(Offered(eng, 0, "b4_gain"), "the first spell is offered");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, Cast(eng, 0, ""), "one spell cast");
        Assert.False(Offered(eng, 0, "b4_gain"), "the second spell is not offered");
        Refused(TryCast(eng, 0, "b4_gain"), "a second cast submitted anyway");
        Assert.True(eng.Pending is PriorityActionRequest, "the refusal leaves the priority request pending (I15)");
        // "Each player": the opponent on its own turn, with a fresh count.
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 1, true));
        Assert.True(eng.State.Players.All(p => p.SpellsCastThisTurn == 0), "the counts reset at the turn's start");
        TestHelpers.Cast(eng, 1, TestHelpers.HandCardOf(eng, 1, "b4_gain"));
        TestHelpers.ResolveAll(eng);
        if (eng.State.Players[1].Hand.Any(id => eng.State.Objects[id].DefinitionId == "b4_gain") && eng.Pending is PriorityActionRequest { PlayerIndex: 1 })
            Assert.False(Offered(eng, 1, "b4_gain"), "the opponent's second spell is not offered either");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_RuleOfLaw_CountsSpellsCastBeforeItArrived()
    {
        // Rule of Law ruling (2019-07-12): spells cast before it entered count.
        var eng = Setup(42302, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), "b4_gain", "b4_law", "b4_gain");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
        TestHelpers.ResolveAll(eng);
        Assert.True(Offered(eng, 0, "b4_law"), "no Rule of Law yet: a second spell is fine");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_law"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(2, Cast(eng, 0, ""), "two spells cast");
        Assert.False(Offered(eng, 0, "b4_gain"), "with Rule of Law out, a third is not offered");
        Refused(TryCast(eng, 0, "b4_gain"), "a third cast");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_RuleOfLaw_CounteredSpellCounts()
    {
        // Rule of Law ruling (2019-07-12): a spell that was countered still counts.
        var eng = Setup(42303, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), "b4_gain", "b4_counter");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
        int gainStack = eng.State.Stack[^1].StackId;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_counter"));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.StackId == gainStack), "the life-gain spell was countered");
        Assert.Equal(2, Cast(eng, 0, ""), "the countered spell counts");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_Silence_OpponentsCantCast_ThisTurnOnly()
    {
        var eng = Setup(42304, Array.Empty<(int, string[])>(), new[] { (1, "b4_gain") }, "b4_silence", "b4_gain");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_silence"));
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Players[1].CantCastThisTurn && !eng.State.Players[0].CantCastThisTurn, "only the opponent is silenced");
        Assert.True(eng.Log.OfType<CastProhibitedEvent>().Single().PlayerIndex == 1, "one CastProhibitedEvent, for the opponent");
        Assert.True(Offered(eng, 0, "b4_gain"), "Silence's controller still casts");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
        Pass(eng, 0);
        Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 1 }, "the opponent gets priority with the spell on the stack");
        Assert.False(Offered(eng, 1, "b4_gain"), "the opponent's instant is not offered");
        Refused(TryCast(eng, 1, "b4_gain"), "the opponent's cast");
        TestHelpers.ResolveAll(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 1, true));
        Assert.False(eng.State.Players[1].CantCastThisTurn, "Silence ends with its turn");
        Assert.True(Offered(eng, 1, "b4_gain"), "next turn the opponent casts again");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_Ablation_NoCastLimit_Fails()
    {
        GameEngine.TestNoCastLimit = true;
        try
        {
            var eng = Setup(42301, new[] { (0, new[] { "b4_law" }) }, new[] { (1, "b4_gain") }, "b4_gain", "b4_gain");
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
            TestHelpers.ResolveAll(eng);
            Assert.True(Offered(eng, 0, "b4_gain"), "ablation: the second spell the real test forbids is offered");
        }
        finally { GameEngine.TestNoCastLimit = false; }
    }

    [MtgTest]
    public static void Test_B4_Ablation_NoSilence_Fails()
    {
        GameEngine.TestNoSilence = true;
        try
        {
            var eng = Setup(42304, Array.Empty<(int, string[])>(), new[] { (1, "b4_gain") }, "b4_silence", "b4_gain");
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_silence"));
            TestHelpers.ResolveAll(eng);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
            Pass(eng, 0);
            Assert.True(Offered(eng, 1, "b4_gain"), "ablation: the opponent's instant the real test forbids is offered");
        }
        finally { GameEngine.TestNoSilence = false; }
    }
}
