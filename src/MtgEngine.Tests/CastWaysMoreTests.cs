// From the review of 0.3.67 (mtg-reviewer notes/left-over-1-review-probes.cs.txt, part 2): two tests the slice was missing.
using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using MtgEngine; using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;
public static class CastWaysMoreTests
{
    private static CardDatabase With(params string[] cards)
    {
        var all = CastFreeTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; } }
        foreach (var f in CastWaysTests.Files) Add(AuraTests.Shape(f));
        Add("{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",", cards) + "]}"); return new CardDatabase(all.Values);
    }
    private static string Samurai(string id, string cost) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"power\":2,\"toughness\":2}";
    private static void Mana(GameEngine e, ManaColor c, int n) { e.TestFact(new ManaAddedEvent(0, 0, c, n)); LeaveForced.Until(e, x => x.Pending != null); }
    private static void Pass(GameEngine eng) { while (eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); }

    /// <summary>Wizards 2019-06-14, 111.7, 903.9a: tokens and a commander that goes to the command zone were exiled this way too.</summary>
    [MtgTest] public static void Test_Winds_TokensAndACommander_Count()
    {
        var eng = BoardOn(With(Samurai("m_boss", "{1}{W}{W}")), 5, new[] { 0, 0, 0 }, Array.Empty<(int, string)>(), new[] { "winds_of_abandon", "plains", "c_bear" }, new List<List<string>> { new(), new() { "m_boss" }, new() });
        eng.TestMoveObject(eng.State.Command.Single(x => O(eng, x).DefinitionId == "m_boss"), Zone.Battlefield);
        for (int i = 0; i < 2; i++) eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, "c_bear", 1, 1, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "setup", null));
        LeaveForced.Until(eng, e => e.Pending != null); Mana(eng, ManaColor.White, 6); int h = Put(eng, 0, "winds_of_abandon", Zone.Hand); PassTo(eng, 0);
        CastWaysTests.Pay = "overload"; try { ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null); } finally { CastWaysTests.Pay = null; }
        Pass(eng); var q = (SearchLibraryRequest)eng.Pending!; Assert.Equal("1 3", q.PlayerIndex + " " + q.Max, "two tokens and the commander");
        Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 1, q.Eligible.Take(3).ToImmutableArray()))); Assert.Equal(3, All(eng, "plains", 1).Count, "three lands"); FuzzTests.ValidateState(eng);
    }

    /// <summary>107.3b: paid by mana value, X of the spell's own mana cost can only be 0. On 0.3.67 it asked for X and offered up to 1,048,575 for nothing.</summary>
    [MtgTest] public static void Test_Kentaro_ASamuraiWithX_XIsZero()
    {
        var eng = BoardOn(With(Samurai("m_x", "{X}{W}")), 5, new[] { 0, 0 }, new[] { (0, "kentaro_the_smiling_cat") }, new[] { "m_x" });
        Mana(eng, ManaColor.Colorless, 1); int h = Put(eng, 0, "m_x", Zone.Hand); PassTo(eng, 0); Ok(ModesTests.Start(eng, 0, h, -1));
        var q = (AlternativeCostRequest)eng.Pending!; Ok(eng.SubmitDecision(new AlternativeCostResponse(q.RequestId, 0, q.Options.ToList().FindIndex(o => o.Kind == "manaValue"))));
        Assert.True(eng.Pending is not ChooseXRequest, "X isn't asked: it is 0"); FuzzTests.ValidateState(eng);
    }
}
