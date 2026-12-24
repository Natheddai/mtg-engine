using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 block requirements (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §3, review 3e69875 Q3, D78). Grappling
/// Hook's "you may have target creature block it this turn if able" makes a requirement in state (BlockRequirementCreatedEvent,
/// cleared at turn start); the defender's declaration must obey the most requirements that can be obeyed without breaking a
/// restriction (509.1c), menace's two blockers (702.111b) included. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4BlockTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Creature(string id, int p, int t, string kw = "")
        => Card(id, "{2}", "\"Creature\"", "\"power\":" + p + ",\"toughness\":" + t + "," + kw + "\"abilities\":[]");

    internal const string HookTrigger = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"of\":\"permanent\",\"relation\":\"host\"}},"
        + "\"effects\":[{\"node\":\"mustBlock\",\"optional\":true,\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]},"
        + "\"attacker\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"},\"duration\":\"untilEndOfTurn\"}]}";
    internal static readonly string Hook = Card("b4_hook", "{4}", "\"Artifact\"", "\"subtypes\":[\"Equipment\"],\"abilities\":["
        + "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"double_strike\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\"},"
        + HookTrigger + ",{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]");
    internal static readonly string Bear = Creature("b4_hbear", 2, 2);
    internal static readonly string Menacer = Creature("b4_menacer", 2, 2, "\"keywords\":[\"Menace\"],");
    internal static readonly string Blk = Creature("b4_blk", 1, 3);
    internal static readonly string[] All = { Hook, Bear, Menacer, Blk };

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
    private static ImmutableArray<BlockAssignment> Blocks(params (int B, int A)[] p) => p.Select(x => new BlockAssignment(x.B, x.A)).ToImmutableArray();

    /// <summary>Seat 0 equips the Hook to its <paramref name="attackerDef"/> and attacks seat 1 with it; the trigger targets
    /// <paramref name="target"/>'s first seat-1 blocker and "you may" is answered <paramref name="use"/>. Returns seat 1's request.</summary>
    private static (GameEngine Eng, int Attacker, List<int> Blockers, DeclareBlockersRequest Req) Attack(ulong seed, string attackerDef, int blockers, bool use)
    {
        var r = TryAttack(seed, attackerDef, blockers, use);
        return (r.Eng, r.Attacker, r.Blockers, r.Req ?? throw new Exception("no declare-blockers request"));
    }
    private static (GameEngine Eng, int Attacker, List<int> Blockers, DeclareBlockersRequest? Req) TryAttack(ulong seed, string attackerDef, int blockers, bool use)
    {
        var eng = CostModifierTests.SetupWith(Db(), 2, seed, new[] { (0, new[] { "b4_hook", attackerDef }), (1, Enumerable.Repeat("b4_blk", blockers).ToArray()) },
            Array.Empty<(int, string)>());
        int hook = Mine(eng, "b4_hook", 0)[0], att = Mine(eng, attackerDef, 0)[0];
        var bl = Mine(eng, "b4_blk", 1);
        Assert.Equal(blockers, bl.Count, "setup: seat 1's blockers");
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, hook, 0, target: att), "equip");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(att, EffectHooks.HostOf(eng.State.Objects[hook], eng.State)?.Id, "the Hook is on the attacker");
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(att, 1)))));
        for (int i = 0; i < 600; i++)
        {
            switch (eng.Pending)
            {
                case AbilityTargetsRequest { TriggerId: not null } atq:
                    var o = atq.Options.First(x => x.Id == bl[0]);
                    LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atq.RequestId, atq.PlayerIndex, ImmutableArray.Create(new Target(o.Type, o.Id)))));
                    break;
                case OptionalEffectRequest oer:
                    LeaveForced.Ok(eng.SubmitDecision(new OptionalEffectResponse(oer.RequestId, oer.PlayerIndex, use)));
                    break;
                case DeclareBlockersRequest dbr: return (eng, att, bl, dbr);
                case var _ when eng.Log.OfType<BlockersDeclaredEvent>().Any(e => e.DefendingPlayer == 1): return (eng, att, bl, null);
                case PriorityActionRequest pr:
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        throw new Exception("no declare-blockers request");
    }
    private static SubmitResult Declare(GameEngine eng, DeclareBlockersRequest dbr, ImmutableArray<BlockAssignment> a)
        => eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, a));
    private static void Refused(SubmitResult r, string what)
    {
        Assert.False(r.Ok, what + " is refused");
        Assert.Contains(r.Rejection!.Reason, "(509.1c)");
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_Loader_VersionGate_Sentence()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Hook)).All.Single();
        Assert.True(d.Supported, "v0.28 Grappling Hook loads: " + d.UnsupportedReason);
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Hook).Replace("\"" + V + "\"", "\"0.27\"")).All.Single();
        Assert.False(old.Supported, "mustBlock needs a v0.28 file");
        var text = Describe.Card(d);
        Assert.Contains(text, "block it this turn if able");
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_TargetMustBlock()
    {
        var (eng, att, bl, dbr) = Attack(42201, "b4_hbear", 2, use: true);
        Assert.True(eng.State.BlockRequirements is { Count: 1 } rq && rq[0] == new BlockAssignment(bl[0], att), "the requirement is in state");
        Assert.True(dbr.Requirements is { Length: 1 } q && q[0] == new BlockAssignment(bl[0], att), "the request lists it");
        Assert.Equal(1, dbr.MustObey, "one requirement can be obeyed");
        Assert.True(dbr.Suggested is { } s && s.SequenceEqual(Blocks((bl[0], att))), "the suggestion obeys it");
        Refused(Declare(eng, dbr, ImmutableArray<BlockAssignment>.Empty), "no block");
        Refused(Declare(eng, dbr, Blocks((bl[1], att))), "the other creature blocking instead");
        LeaveForced.Ok(Declare(eng, dbr, Blocks((bl[0], att), (bl[1], att))));
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Last(e => e.Request is DeclareBlockersRequest).Note == null, "no note: the exact search ran");
        int turn = eng.State.TurnNumber;
        TestHelpers.FinishCombat(eng);
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn);
        Assert.True(eng.State.BlockRequirements == null, "this turn's requirement ends with the turn");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_Declined_NoRequirement()
    {
        var (eng, _, _, dbr) = Attack(42202, "b4_hbear", 2, use: false);
        Assert.True(eng.State.BlockRequirements == null && dbr.Requirements == null && dbr.MustObey == 0 && dbr.Suggested == null, "603.5: declined, nothing made");
        LeaveForced.Ok(Declare(eng, dbr, ImmutableArray<BlockAssignment>.Empty));
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_MenaceAttacker_NeedsSecondBlocker()
    {
        // 509.1c with 702.111b: the target alone can't block a menace creature, but with seat 1's other creature it can, so it must.
        var (eng, att, bl, dbr) = Attack(42203, "b4_menacer", 2, use: true);
        Assert.Equal(1, dbr.MustObey, "the requirement can be obeyed with a second blocker");
        Assert.True(dbr.Suggested is { Length: 2 } s && s.Contains(new BlockAssignment(bl[0], att)) && s.Contains(new BlockAssignment(bl[1], att)), "both block");
        Refused(Declare(eng, dbr, ImmutableArray<BlockAssignment>.Empty), "no block");
        var lone = Declare(eng, dbr, Blocks((bl[0], att)));
        Assert.False(lone.Ok, "the target alone breaks menace");
        Assert.Contains(lone.Rejection!.Reason, "menace");
        LeaveForced.Ok(Declare(eng, dbr, Blocks((bl[0], att), (bl[1], att))));
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_MenaceAttacker_LoneCreature_NotRequired()
    {
        // 509.1c: obeying would break menace's restriction (one creature only), so the requirement can't be obeyed and binds nothing:
        // seat 1 has no legal block at all, so the engine records its empty declaration without asking (the step's usual skip).
        var (eng, att, bl, dbr) = TryAttack(42204, "b4_menacer", 1, use: true);
        Assert.True(eng.State.BlockRequirements is { Count: 1 }, "the requirement exists");
        Assert.True(dbr == null, "no request: no legal block");
        Assert.True(eng.Log.OfType<BlockersDeclaredEvent>().Single(e => e.DefendingPlayer == 1).Assignments.IsEmpty, "seat 1 declares no blocks");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_GrapplingHook_GreedyPath_Noted()
    {
        // Review Q3: above the exact search's bound the greedy search runs. With one such attacker it finds the true maximum, so nothing is noted (D95);
        // ModesTests.Test_Modes_Tarrasque_TwoAttackers_GreedyIsNoted has the case that is still an approximation.
        GameEngine.BlockRequirementExactLimit = 0;
        try
        {
            var (eng, att, bl, dbr) = Attack(42205, "b4_hbear", 2, use: true);
            Refused(Declare(eng, dbr, ImmutableArray<BlockAssignment>.Empty), "no block (greedy maximum 1)");
            LeaveForced.Ok(Declare(eng, dbr, Blocks((bl[0], att))));
            var note = eng.Log.OfType<DecisionLoggedEvent>().Last(e => e.Request is DeclareBlockersRequest).Note;
            Assert.Null(note, "one attacker: the greedy answer is exact");
            Batch4DamageTests.Done(eng);
        }
        finally { GameEngine.BlockRequirementExactLimit = 8; }
    }

    [MtgTest]
    public static void Test_B4_Ablation_NoBlockRequirement_Fails()
    {
        GameEngine.TestNoBlockRequirement = true;
        try
        {
            var (eng, _, _, dbr) = Attack(42201, "b4_hbear", 2, use: true);
            var r = Declare(eng, dbr, ImmutableArray<BlockAssignment>.Empty);
            Assert.True(r.Ok, "ablation: the requirement is ignored, so the empty declaration the real test refuses is accepted");
        }
        finally { GameEngine.TestNoBlockRequirement = false; }
    }
}
