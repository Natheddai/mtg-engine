using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 channel and the end-of-combat land (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §7; 506.4, 509.1, 511.3,
/// 602.5, 118.3). Eiganjo: "Channel — {2}{W}, Discard this card: It deals 4 damage to target attacking or blocking creature. This ability
/// costs {1} less to activate for each legendary creature you control." Desert: "{T}: This land deals 1 damage to target attacking
/// creature. Activate only during the end of combat step." Selector `state` attacking/blocking (manifest combatTarget) and activateIf
/// `step`. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4ChannelTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private const string Tap = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"color\":\"W\",\"amount\":1}]}";
    internal static readonly string Eiganjo = Card("b4_eiganjo", "", "\"Land\"", "\"supertypes\":[\"Legendary\"],\"abilities\":[" + Tap + ","
        + "{\"kind\":\"activated\",\"zone\":\"hand\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}{W}\"},{\"cost\":\"discard\",\"selector\":{\"self\":true}}],"
        + "\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{1}\",\"per\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"supertypes\":[\"Legendary\"]}}},"
        + "\"effects\":[{\"node\":\"damage\",\"amount\":4,\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"],\"anyOf\":[{\"state\":[\"attacking\"]},{\"state\":[\"blocking\"]}]}}]}]");
    internal static readonly string Desert = Card("b4_desert", "", "\"Land\"", "\"subtypes\":[\"Desert\"],\"abilities\":[" + Tap.Replace("\"W\"", "\"C\"") + ","
        + "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"activateIf\":{\"condition\":\"step\",\"step\":\"endOfCombat\"},"
        + "\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"],\"state\":[\"attacking\"]}}]}]");
    internal static readonly string Legend = Card("b4_legend", "{2}", "\"Creature\"", "\"supertypes\":[\"Legendary\"],\"power\":2,\"toughness\":2,\"abilities\":[]");
    internal static readonly string Big = Card("b4_big", "{2}", "\"Creature\"", "\"power\":2,\"toughness\":6,\"abilities\":[]");
    internal static readonly string[] All = { Eiganjo, Desert, Legend, Big };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All.Concat(DslLoader.LoadFromJson(Batch4DamageTests.Doc(Batch4CombatTests.Bear)).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);

    /// <summary>Boards for both seats, <paramref name="hand"/> drawn by seat 0; a fresh turn of seat 0's, lands untapped, priority in main 1.</summary>
    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, params string[] hand)
    {
        var boards = new List<(int, string[])> { (0, mine) };
        if (theirs.Length > 0) boards.Add((1, theirs));
        var eng = CostModifierTests.SetupWith(Db(), 2, seed, boards.ToArray(), hand.Select(h => (0, h)).ToArray());
        foreach (var h in hand) TestHelpers.DrawUntilHas(eng, 0, h);
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        if (hand.Contains("b4_desert"))
        {
            var pr = (PriorityActionRequest)eng.Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.PlayLand, TestHelpers.HandCardOf(eng, 0, "b4_desert"))));
        }
        return eng;
    }

    /// <summary>Plays seat 0's turn until seat 0 has priority with an empty stack in <paramref name="step"/>, attacking seat 1 with
    /// <paramref name="attackers"/> and blocking as <paramref name="blocks"/> says (seat 1's blocker for each attacker).</summary>
    private static void RunTo(GameEngine eng, TurnStep step, int[] attackers, (int Blocker, int Attacker)[]? blocks = null)
    {
        int turn = eng.State.TurnNumber;
        for (int i = 0; i < 2000; i++)
        {
            if (eng.State.TurnNumber != turn) throw new Exception($"the turn ended before {step}");
            if (eng.State.Step == step && eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && eng.State.Stack.IsEmpty) return;
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar when dar.PlayerIndex == 0:
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
                    break;
                case DeclareBlockersRequest dbr when dbr.PlayerIndex == 1:
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, 1,
                        (blocks ?? Array.Empty<(int, int)>()).Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray())));
                    break;
                case PriorityActionRequest pr:
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        throw new Exception($"never reached {step}");
    }

    private static AvailableAction? Offer(GameEngine eng, int obj)
        => ((PriorityActionRequest)eng.Pending!).Available.FirstOrDefault(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == obj);

    /// <summary>Activates seat 0's non-mana ability of <paramref name="obj"/> (from hand or the battlefield): the target options it
    /// offered, then <paramref name="target"/> chosen and paid by the suggested sources. Returns the options.</summary>
    private static List<int> Activate(GameEngine eng, int obj, int target)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        var a = Offer(eng, obj);
        if (a == null)
        {
            var rj = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, obj, 0));
            throw new Exception("the ability is not offered: " + (rj.Ok ? "but activation was accepted" : rj.Rejection!.Reason));
        }
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, obj, a.AbilityIndex)));
        var opts = new List<int>();
        for (int i = 0; i < 6 && eng.Pending is not PriorityActionRequest; i++)
            switch (eng.Pending)
            {
                case AbilityTargetsRequest t:
                    opts = t.Options.Select(o => o.Id).ToList();
                    LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, target)))));
                    break;
                case ManaSourcesRequest ms: LeaveForced.Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null))); break;
                case AbilityManaPaymentRequest m: LeaveForced.Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(m.RequestId, 0, 0))); break;
                default: throw new Exception("activation: unexpected " + eng.Pending?.GetType().Name);
            }
        return opts;
    }
    private static void Resolve(GameEngine eng)
    {
        for (int i = 0; i < 20 && !eng.State.Stack.IsEmpty; i++)
        {
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
    }
    private static int TappedLands(GameEngine eng)
        => eng.State.Battlefield.Count(x => eng.State.Objects[x].ControllerIndex == 0 && eng.State.Objects[x].Tapped && eng.State.Objects[x].DefinitionId is "plateau" or "b4_eiganjo" or "b4_desert");
    private static int Damage(GameEngine eng, int id) => eng.State.Objects.TryGetValue(id, out var o) ? o.Damage : -1;

    [MtgTest]
    public static void Test_B4_Channel_Desert_Loader_VersionGate_Sentences()
    {
        var ds = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Eiganjo, Desert)).All.ToDictionary(d => d.Id);
        Assert.True(ds["b4_eiganjo"].Supported, "Eiganjo loads: " + ds["b4_eiganjo"].UnsupportedReason);
        Assert.True(ds["b4_desert"].Supported, "Desert loads: " + ds["b4_desert"].UnsupportedReason);
        Assert.Contains(Describe.Card(ds["b4_eiganjo"]), "From your hand — {2}{W}, Discard b4_eiganjo: b4_eiganjo deals four damage to target attacking or blocking creature. This ability costs {1} less to activate for each legendary creature you control.");
        Assert.Contains(Describe.Card(ds["b4_desert"]), "{T}: b4_desert deals one damage to target attacking creature. Activate only during the end of combat step.");
        foreach (var c in new[] { Eiganjo, Desert })
        {
            var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(c).Replace("\"" + V + "\"", "\"0.27\"")).All.Single();
            Assert.False(old.Supported, old.Id + ": needs a v0.28 file");
        }
        // The other `state` values keep no engine reading at a target (unchanged).
        var tapped = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Desert.Replace("\"state\":[\"attacking\"]", "\"state\":[\"tapped\"]"))).All.Single();
        Assert.False(tapped.Supported, "state tapped at an activated target: not a combat target");
    }

    /// <summary>506.4: Eiganjo from hand during the declare attackers step: the attacking bear is a legal target, the creature at home
    /// isn't; 4 damage destroys the bear; Eiganjo is discarded as a cost (118.3). One legendary creature: {1}{W} (two lands tapped).</summary>
    [MtgTest]
    public static void Test_B4_Eiganjo_AttackingCreature_LegendReducesCost()
    {
        var eng = Setup(42307, new[] { "b4_gbear", "b4_legend" }, Array.Empty<string>(), "b4_eiganjo");
        int bear = One(eng, "b4_gbear", 0), legend = One(eng, "b4_legend", 0);
        int eiganjo = TestHelpers.HandCardOf(eng, 0, "b4_eiganjo");
        RunTo(eng, TurnStep.DeclareAttackers, new[] { bear });
        int tapped0 = TappedLands(eng);
        var opts = Activate(eng, eiganjo, bear);
        Assert.True(opts.Contains(bear) && !opts.Contains(legend), "attacking creatures only: " + string.Join(",", opts));
        Assert.Equal(2, TappedLands(eng) - tapped0, "{2}{W} less {1} for the one legendary creature");
        Assert.True(eng.State.Players[0].Graveyard.Any(g => eng.State.Objects[g].DefinitionId == "b4_eiganjo"), "discarded as the cost");
        Resolve(eng);
        Assert.False(eng.State.Battlefield.Contains(bear), "4 damage: the bear dies (704.5g)");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>509.1: in the declare blockers step the blocker is a legal target too (and the attacker); the target with toughness 6
    /// survives with 4 damage marked. No legendary creature: {2}{W} (three lands tapped).</summary>
    [MtgTest]
    public static void Test_B4_Eiganjo_BlockingCreature_FullCost()
    {
        var eng = Setup(42307, new[] { "b4_gbear", "b4_gbear" }, new[] { "b4_big" }, "b4_eiganjo");
        int att = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "b4_gbear" && eng.State.Objects[x].OwnerIndex == 0);
        int home = eng.State.Battlefield.Last(x => eng.State.Objects[x].DefinitionId == "b4_gbear" && eng.State.Objects[x].OwnerIndex == 0);
        int big = One(eng, "b4_big", 1);
        int eiganjo = TestHelpers.HandCardOf(eng, 0, "b4_eiganjo");
        RunTo(eng, TurnStep.DeclareBlockers, new[] { att }, new[] { (big, att) });
        int tapped0 = TappedLands(eng);
        var opts = Activate(eng, eiganjo, big);
        Assert.True(opts.Contains(big) && opts.Contains(att) && !opts.Contains(home), "attacking or blocking: " + string.Join(",", opts));
        Assert.Equal(3, TappedLands(eng) - tapped0, "no legendary creature: {2}{W}");
        Resolve(eng);
        Assert.Equal(4, Damage(eng, big), "4 damage marked on the blocker");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>Outside combat no creature is attacking or blocking: Eiganjo's ability has no legal target and is not offered (601.2c).</summary>
    [MtgTest]
    public static void Test_B4_Eiganjo_NoCombat_NotOffered()
    {
        var eng = Setup(42307, new[] { "b4_gbear" }, Array.Empty<string>(), "b4_eiganjo");
        Assert.True(Offer(eng, TestHelpers.HandCardOf(eng, 0, "b4_eiganjo")) == null, "main phase: not offered");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>602.5 and 511.3: Desert only in the end of combat step, where the attacker is still attacking; refused (and not
    /// offered) in the declare attackers step.</summary>
    [MtgTest]
    public static void Test_B4_Desert_EndOfCombatOnly()
    {
        var eng = Setup(42307, new[] { "b4_gbear", "b4_legend" }, Array.Empty<string>(), "b4_desert");
        int bear = One(eng, "b4_gbear", 0), desert = One(eng, "b4_desert", 0), legend = One(eng, "b4_legend", 0);
        RunTo(eng, TurnStep.DeclareAttackers, new[] { bear });
        Assert.True(Offer(eng, desert) == null, "declare attackers: not offered");
        var pr = (PriorityActionRequest)eng.Pending!;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, desert, 0));
        Assert.False(r.Ok, "declare attackers: refused");
        Assert.Contains(r.Rejection!.Reason, "(602.5)");
        RunTo(eng, TurnStep.EndOfCombat, new[] { bear });
        var opts = Activate(eng, desert, bear);
        Assert.True(opts.Contains(bear) && !opts.Contains(legend), "end of combat: the attacker is still attacking (511.3): " + string.Join(",", opts));
        Resolve(eng);
        Assert.Equal(1, Damage(eng, bear), "1 damage marked");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>Ablation: the activateIf `step` ignored (TestActivateIfIgnored): Desert activates in the declare attackers step.</summary>
    [MtgTest]
    public static void Test_B4_Desert_Ablation_StepIgnored_Fails()
    {
        GameEngine.TestActivateIfIgnored = true;
        try
        {
            var eng = Setup(42307, new[] { "b4_gbear" }, Array.Empty<string>(), "b4_desert");
            RunTo(eng, TurnStep.DeclareAttackers, new[] { One(eng, "b4_gbear", 0) });
            Assert.True(Offer(eng, One(eng, "b4_desert", 0)) != null, "ablation: offered outside the end of combat step");
        }
        finally { GameEngine.TestActivateIfIgnored = false; }
    }

    /// <summary>Ablation NoCombatState: the state test ignored, so a creature at home is offered as Eiganjo's target.</summary>
    [MtgTest]
    public static void Test_B4_Eiganjo_Ablation_NoCombatState_Fails()
    {
        Selectors.TestIgnoreCombatState = true;
        try
        {
            var eng = Setup(42307, new[] { "b4_gbear", "b4_legend" }, Array.Empty<string>(), "b4_eiganjo");
            int bear = One(eng, "b4_gbear", 0), legend = One(eng, "b4_legend", 0);
            RunTo(eng, TurnStep.DeclareAttackers, new[] { bear });
            var opts = Activate(eng, TestHelpers.HandCardOf(eng, 0, "b4_eiganjo"), bear);
            Assert.True(opts.Contains(legend), "ablation: the creature at home is a target");
        }
        finally { Selectors.TestIgnoreCombatState = false; }
    }
}
