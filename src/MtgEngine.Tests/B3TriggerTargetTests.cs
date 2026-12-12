using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 (walkthrough §7.2-7.3, K3, J1/J2): a triggered ability's damage to "target creature" or "any target" (115.4) by
/// its word, through the one TriggerTargetLegal path (D70); hexproof (702.11b) and shroud (702.18a) keep a permanent out of a
/// trigger's target options. Every scenario ends with ValidateState and replay-from-log equality (CostModifierTests.Finish).</summary>
public static class B3TriggerTargetTests
{
    private const string Self = "{\"self\":true}";
    private static string OnAttack(string target)
        => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":" + Self + "},\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":" + target + "}]}";
    internal static readonly string Slinger = B1ProtectionTests.CreatureCard("b3_slinger", 2, 2, OnAttack("{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}"));
    internal static readonly string Pinger = B1ProtectionTests.CreatureCard("b3_pinger", 2, 2, OnAttack("{\"mode\":\"target\",\"of\":\"any\"}"));
    internal static readonly string HexBear = B1ProtectionTests.CreatureCard("b3_hexbear", 2, 3, keywords: "\"hexproof\"");
    internal static readonly string ShroudBear = B1ProtectionTests.CreatureCard("b3_shroudbear", 2, 3, keywords: "\"shroud\"");
    internal static readonly string[] All = { Slinger, Pinger, HexBear, ShroudBear };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3StrikeTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs)
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>());
        TestHelpers.GoToMainFor(eng, 0);
        return eng;
    }
    private static int One(GameEngine eng, string id, int p) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);

    /// <summary>p0 attacks player 1 with <paramref name="attacker"/>; returns the trigger's target question (603.3d), or null when
    /// none was asked.</summary>
    private static AbilityTargetsRequest? AttackTo(GameEngine eng, int attacker)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(attacker, 1)))));
        for (int i = 0; i < 20 && eng.Pending is not AbilityTargetsRequest; i++)
        {
            if (eng.Pending is TriggerOrderRequest or null) TestHelpers.AutoHandleNonPriority(eng);
            else break;
        }
        return eng.Pending as AbilityTargetsRequest;
    }
    private static void Answer(GameEngine eng, AbilityTargetsRequest q, TargetType type, int id)
        => LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(type, id)))));

    /// <summary>"Whenever this attacks, it deals 1 damage to target creature": the opponent's creature is chosen and dealt 1
    /// (noncombat); "any target": the opponent is chosen and loses 1 before combat damage.</summary>
    [MtgTest]
    public static void Test_B3_TriggerDamage_TargetCreatureAndAnyTarget()
    {
        {
            var eng = Setup(9301, new[] { "b3_slinger" }, new[] { "b3_plainbear" });
            int me = One(eng, "b3_slinger", 0), bear = One(eng, "b3_plainbear", 1);
            var q = AttackTo(eng, me) ?? throw new Exception("no target question");
            Assert.True(q.Options.All(o => o.Type == TargetType.Permanent), "target creature: permanents only");
            Assert.True(q.Options.Any(o => o.Id == bear) && q.Options.Any(o => o.Id == me), "both creatures offered");
            Answer(eng, q, TargetType.Permanent, bear);
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == me && d.RecipientObjectId == bear && d.Amount == 1 && !d.IsCombat), "1 noncombat damage to the bear");
            CostModifierTests.Finish(eng);
        }
        {
            var eng = Setup(9302, new[] { "b3_pinger" }, new[] { "b3_plainbear" });
            int me = One(eng, "b3_pinger", 0);
            var q = AttackTo(eng, me) ?? throw new Exception("no target question");
            Assert.True(q.Options.Any(o => o.Type == TargetType.Player && o.Id == 1) && q.Options.Any(o => o.Type == TargetType.Permanent), "any target: players and creatures");
            int life = eng.State.Players[1].Life;
            Answer(eng, q, TargetType.Player, 1);
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == me && d.RecipientPlayerIndex == 1 && d.Amount == 1 && !d.IsCombat), "1 noncombat damage to player 1");
            CostModifierTests.Finish(eng);
        }
    }

    /// <summary>J1/J2: an opponent's hexproof creature (702.11b) and a shroud creature, either side's (702.18a), are not offered as the
    /// trigger's target; the controller's own hexproof creature is. Ablation SkipUntargetable offers them.</summary>
    [MtgTest]
    public static void Test_B3_TriggerTarget_HexproofAndShroudNotOffered_J1J2()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9303, new[] { "b3_slinger", "b3_hexbear" }, new[] { "b3_hexbear", "b3_shroudbear" });
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.SkipUntargetable;
            try
            {
                int me = One(eng, "b3_slinger", 0), myHex = One(eng, "b3_hexbear", 0), theirHex = One(eng, "b3_hexbear", 1), shroud = One(eng, "b3_shroudbear", 1);
                var q = AttackTo(eng, me) ?? throw new Exception("no target question");
                Assert.False(q.Options.Any(o => o.Id == theirHex), "an opponent's hexproof creature is not offered (702.11b)");
                Assert.False(q.Options.Any(o => o.Id == shroud), "a shroud creature is not offered (702.18a)");
                Assert.True(q.Options.Any(o => o.Id == myHex), "the controller's own hexproof creature is offered");
                Answer(eng, q, TargetType.Permanent, myHex);
                TestHelpers.ResolveAll(eng);
                CostModifierTests.Finish(eng);
            }
            finally { eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: hexproof and shroud ignored when offering a trigger's targets");
    }
}
