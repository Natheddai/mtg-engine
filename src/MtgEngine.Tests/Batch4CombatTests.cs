using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 extra combat (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §5; 500.8, 505.1, 603.4, 701.26b). Genji
/// Glove: "Whenever equipped creature attacks, if it's the first combat phase of the turn, untap it. After this phase, there is an
/// additional combat phase." The second combat follows EndOfCombat directly with a fresh combat; the intervening-if is false in it.
/// Also the checker's hybrid main basic (Sun-Spider, compiler finding). Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4CombatTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";

    internal const string GloveTrigger = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"of\":\"permanent\",\"relation\":\"host\"}},"
        + "\"interveningIf\":{\"condition\":\"firstCombatPhase\"},"
        + "\"effects\":[{\"node\":\"untap\",\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}},{\"node\":\"additionalCombatPhase\"}]}";
    internal static readonly string Glove = Card("b4_genji", "{5}", "\"Artifact\"", "\"subtypes\":[\"Equipment\"],\"abilities\":["
        + "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"double_strike\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\"},"
        + GloveTrigger + ",{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]");
    internal static readonly string Bear = Card("b4_gbear", "{2}", "\"Creature\"", "\"power\":2,\"toughness\":2,\"abilities\":[]");
    internal static readonly string[] All = { Glove, Bear };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static List<int> Mine(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner).ToList();

    /// <summary>Seat 0 equips the Glove to a 2/2 and attacks seat 1 (no creatures) in every combat phase of that turn. Returns the
    /// engine at seat 0's next turn start, the attacker, the combats it attacked in, and seat 1's life loss.</summary>
    private static (GameEngine Eng, int Attacker, int Attacks, int Loss, List<TurnStep> Steps) Play(ulong seed)
    {
        var eng = CostModifierTests.SetupWith(Db(), 2, seed, new[] { (0, new[] { "b4_genji", "b4_gbear" }) }, Array.Empty<(int, string)>());
        int glove = Mine(eng, "b4_genji", 0)[0], att = Mine(eng, "b4_gbear", 0)[0];
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, glove, 0, target: att), "equip");
        TestHelpers.ResolveAll(eng);
        int life0 = eng.State.Players[1].Life, turn = eng.State.TurnNumber, from = eng.Log.Count, attacks = 0;
        for (int i = 0; i < 2000 && eng.State.TurnNumber == turn; i++)
        {
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar when dar.PlayerIndex == 0:
                    bool can = dar.LegalAttackers.Any(o => o.CreatureId == att);
                    if (can) attacks++;
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
                        can ? ImmutableArray.Create(new AttackAssignment(att, 1)) : ImmutableArray<AttackAssignment>.Empty)));
                    break;
                case PriorityActionRequest pr:
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        var steps = eng.Log.Skip(from).OfType<StepAdvancedEvent>().Select(e => e.NewStep).ToList();
        return (eng, att, attacks, life0 - eng.State.Players[1].Life, steps);
    }

    [MtgTest]
    public static void Test_B4_GenjiGlove_Loader_VersionGate_Sentence()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Glove)).All.Single();
        Assert.True(d.Supported, "v0.28 Genji Glove loads: " + d.UnsupportedReason);
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Glove).Replace("\"" + V + "\"", "\"0.27\"")).All.Single();
        Assert.False(old.Supported, "untap / additionalCombatPhase / firstCombatPhase need a v0.28 file");
        Assert.Contains(Describe.Card(d), "Whenever equipped creature attacks, if it's the first combat phase of the turn, untap it. After this phase, there is an additional combat phase.");
    }

    /// <summary>500.8: the first combat's trigger untaps the attacker and adds a combat phase, which follows EndOfCombat directly (no
    /// main phase between); the attacker attacks again with double strike; the trigger's intervening-if is false in the second
    /// combat (603.4), so no third. 2 + 2 damage in each combat: 8 in all.</summary>
    [MtgTest]
    public static void Test_B4_GenjiGlove_SecondCombat_UntappedDoubleStrike()
    {
        var (eng, att, attacks, loss, steps) = Play(42301);
        Assert.Equal(2, attacks, "the creature attacks in two combat phases");
        Assert.Equal(8, loss, "double strike in both combats: 2 + 2 + 2 + 2");
        Assert.Equal(1, eng.Log.OfType<ExtraPhaseAddedEvent>().Count(), "one additional phase (the second combat's trigger doesn't resolve its effect)");
        int eoc = steps.IndexOf(TurnStep.EndOfCombat);
        Assert.True(eoc >= 0 && steps[eoc + 1] == TurnStep.BeginningOfCombat, "the second combat follows the first directly (500.8)");
        Assert.Equal(2, steps.Count(s => s == TurnStep.BeginningOfCombat), "two combat phases");
        Assert.Equal(1, steps.Count(s => s == TurnStep.Main2), "one second main phase, after the last combat");
        Assert.Equal(0, eng.State.CombatPhasesThisTurn + eng.State.ExtraCombats, "both counts end with the turn");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>Ablation NoExtraCombat: the second combat never begins (one attack, 4 damage).</summary>
    [MtgTest]
    public static void Test_B4_GenjiGlove_Ablation_NoExtraCombat_Fails()
    {
        GameEngine.TestNoExtraCombat = true;
        try
        {
            var (eng, _, attacks, loss, _) = Play(42301);
            Assert.Equal(1, attacks, "ablation: one combat");
            Assert.Equal(4, loss, "ablation: one combat's damage");
        }
        finally { GameEngine.TestNoExtraCombat = false; }
    }

    private static (string outcome, string reason) HybridLegend()
    {
        string json = System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b4-fix-hybrid-main-basic.json"));
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results").EnumerateArray().Single();
        return (r.GetProperty("outcome").GetString()!, r.GetProperty("reason").GetString() ?? "");
    }

    /// <summary>§5 (compiler finding, Sun-Spider): a {3}{W/U} legend's smoke deck has a basic that pays its buddy ({1}{G}).</summary>
    [MtgTest]
    public static void Test_B4_Checker_HybridMainBasic_Passes()
    {
        var r = HybridLegend();
        Assert.Equal("pass", r.outcome, r.reason);
    }

    /// <summary>Ablation: the 0.3.41 main basic (hybrid pips ignored): the buddy is never castable and the smoke runs out of turns.</summary>
    [MtgTest]
    public static void Test_B4_Checker_Ablation_HybridMainBasic_OldLine_Fails()
    {
        CheckCard.TestSunSpiderOldLand = true;
        try
        {
            var r = HybridLegend();
            Assert.Equal("fail", r.outcome, "ablation: the old main basic");
            Assert.Contains(r.reason, "GoToMainFor");
        }
        finally { CheckCard.TestSunSpiderOldLand = false; }
    }
}
