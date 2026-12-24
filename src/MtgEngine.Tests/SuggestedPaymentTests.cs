// 0.3.67 (D101): the suggested payment of a cost with Phyrexian symbols takes the least life. The first test is the reviewer's (mtg-reviewer
// notes/cast-while-resolving-review-probes.cs.txt, part 1).
using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using MtgEngine; using static MtgEngine.Tests.AuraTests;
namespace MtgEngine.Tests;
public static partial class CastFreeTests
{
    /// <summary>508.1h, 107.4f, 119.4: with mana for only some of the {W/P} symbols, the suggestion uses all of it and takes the least life.</summary>
    [MtgTest] public static void Test_AttackCost_SuggestionTakesTheLeastLife()
    {
        foreach (var (attackers, elves, life, after) in new[] { (3, 2, 20, 18), (3, 2, 6, 4), (4, 2, 6, 2), (5, 3, 8, 4), (3, 3, 6, 6), (3, 0, 6, 0) })
        {
            var eng = Game(string.Concat(Enumerable.Repeat("b4_atkbear ", attackers).Concat(Enumerable.Repeat("b4_vigelf ", elves))), "", "b4_annex", db: Batch4AttackCostTests.Db());
            eng.TestFact(new LifeChangedEvent(0, 0, life)); var dar = TestHelpers.PassToDeclare(eng, 0);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == "b4_atkbear" && O(eng, x).OwnerIndex == 0).Select(x => new AttackAssignment(x, 1)).ToImmutableArray())));
            var q = (AttackCostRequest)eng.Pending!; Assert.Equal(elves, q.Suggested.Length, $"{attackers} attackers, {elves} sources, {life} life: every source suggested");
            Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested))); Assert.Equal(after, eng.State.Players[0].Life, "the least life"); if (after > 0) Done(eng);
        }
    }
}
/// <summary>0.3.67 (D101): the same rule for a spell (601.2h, 107.4f): a source that saves life is asked for, also when the pool and life pay already.</summary>
public static class SuggestedPaymentTests
{
    [MtgTest] public static void Test_SpellCost_SuggestionTakesTheLeastLife()
    {
        var all = Batch4AttackCostTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, cost) in new[] { ("s_two", "{W/P}{W/P}"), ("s_mix", "{1}{W/P}{G/P}") })
            foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.28\",\"cards\":[{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Artifact\"]}]}").All) { Assert.True(d.Supported, d.UnsupportedReason ?? ""); all[d.Id] = d; }
        var db = new CardDatabase(all.Values);
        // spell, sources ({W} each), {W} in the pool, life; how many sources are suggested, life after (null: no source question)
        foreach (var (spell, elves, pool, life, use, after) in new[] { ("s_two", 1, 0, 20, 1, 18), ("s_two", 1, 0, 4, 1, 2), ("s_two", 2, 0, 4, 2, 4), ("s_two", 1, 1, 4, 1, 4), ("s_two", 0, 1, 4, 0, 2), ("s_mix", 1, 1, 9, 1, 7), ("s_mix", 3, 0, 9, 2, 7) })
        {
            string at = $"{spell}, {elves} sources, {pool} in the pool, {life} life";
            var eng = CastFreeTests.Game(string.Concat(System.Linq.Enumerable.Repeat("b4_vigelf ", elves)), spell, db: db);
            if (pool > 0) eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.White, pool));
            eng.TestFact(new LifeChangedEvent(0, 0, life));
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
            var p = (PriorityActionRequest)eng.Pending!; int card = eng.State.Players[0].Hand.Single(x => eng.State.Objects[x].DefinitionId == spell);
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastSpell, card)));
            var q = eng.Pending as ManaSourcesRequest;
            Assert.Equal(use, q?.Suggested.Length ?? 0, at + ": suggested");
            if (q != null) LeaveForced.Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, q.Suggested)));
            var m = (ManaPaymentRequest)eng.Pending!; LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
            Assert.Equal(after, eng.State.Players[0].Life, at + ": life after"); FuzzTests.ValidateState(eng);
        }
    }

    /// <summary>Ablation: with the whole life planned first, the old suggestion comes back and three attackers at 6 life die.</summary>
    [MtgTest] public static void Test_Suggestion_Ablation()
    {
        GameEngine.TestLifeBeforeMana = true;
        try
        {
            bool failed = false; try { CastFreeTests.Test_AttackCost_SuggestionTakesTheLeastLife(); } catch (Exception) { failed = true; }
            Assert.True(failed, "the least-life test needs the search for the least life");
        }
        finally { GameEngine.TestLifeBeforeMana = false; }
    }
}
