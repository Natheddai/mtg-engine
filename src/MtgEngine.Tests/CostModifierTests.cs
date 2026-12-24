using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Cost modifiers part 1 (0.3.21, schema v0.16, ruling d4391ad, walkthrough 2026-11-28-cost-modifiers §6): the deck cards
/// as real v0.16 data (Pearl Medallion, Defense Grid, Dragonlord's Servant, Dragonspeaker Shaman, Goblin Anarchomancer), the W2
/// selector shapes (Thalia, Goblin Electromancer, Grand Arbiter Augustin IV, Sphere of Resistance), INT-14's order (increases
/// first, generic floor), lock-in (601.2f) against a leave, a control change before lock-in (I23), ward after the floor, the
/// self position, and the loader's named rejections (W4-W6). Permanents are put onto the battlefield by a test search (`c_fetch`),
/// so each modifier's own cost doesn't matter.</summary>
public static class CostModifierTests
{
    // ---------------------------------------------------------------- cards (Oracle text from the compiler's oracle-cards-20261127)
    private static string Cm(string dir, string mana, string affected, string turn = "")
        => "{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"" + dir + "\",\"amount\":{\"mana\":\"" + mana + "\"},\"affected\":" + affected
           + (turn == "" ? "" : ",\"turn\":\"" + turn + "\"") + "}";
    private static string Perm(string id, string name, string cost, string types, string subtypes, string colors, string pt, string text, params string[] abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "],\"subtypes\":[" + subtypes
           + "],\"colorIdentity\":[" + colors + "]" + pt + ",\"text\":\"" + text + "\",\"abilities\":[" + string.Join(",", abilities) + "]}";
    private const string Art = "\"Artifact\"", Crt = "\"Creature\"";

    internal static readonly string PearlMedallion = Perm("pearl_medallion", "Pearl Medallion", "{2}", Art, "", "", "", "White spells you cast cost {1} less to cast.",
        Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"colors\":[\"W\"]}"));
    internal static readonly string DefenseGrid = Perm("defense_grid", "Defense Grid", "{2}", Art, "", "", "", "Each spell costs {3} more to cast except during its controller's turn.",
        Cm("increase", "{3}", "{\"of\":\"spell\"}", "notCasterTurn"));
    internal static readonly string DragonlordsServant = Perm("dragonlords_servant", "Dragonlord's Servant", "{1}{R}", Crt, "\"Goblin\",\"Shaman\"", "\"R\"", ",\"power\":1,\"toughness\":3",
        "Dragon spells you cast cost {1} less to cast.", Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}"));
    internal static readonly string DragonspeakerShaman = Perm("dragonspeaker_shaman", "Dragonspeaker Shaman", "{1}{R}{R}", Crt, "\"Human\",\"Barbarian\",\"Shaman\"", "\"R\"", ",\"power\":2,\"toughness\":2",
        "Dragon spells you cast cost {2} less to cast.", Cm("reduce", "{2}", "{\"of\":\"spell\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}"));
    internal static readonly string GoblinAnarchomancer = Perm("goblin_anarchomancer", "Goblin Anarchomancer", "{R}{G}", Crt, "\"Goblin\",\"Shaman\"", "\"G\",\"R\"", ",\"power\":2,\"toughness\":2",
        "Each spell you cast that's red or green costs {1} less to cast.", Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"anyColors\":[\"R\",\"G\"]}"));
    private static readonly string Thalia = Perm("thalia", "Thalia, Guardian of Thraben", "{1}{W}", Crt, "\"Human\",\"Soldier\"", "\"W\"", ",\"power\":2,\"toughness\":1,\"supertypes\":[\"Legendary\"],\"keywords\":[\"first_strike\"]",
        "First strike. Noncreature spells cost {1} more to cast.", Cm("increase", "{1}", "{\"of\":\"spell\",\"notTypes\":[\"Creature\"]}"));
    private static readonly string Electromancer = Perm("goblin_electromancer", "Goblin Electromancer", "{U}{R}", Crt, "\"Goblin\",\"Wizard\"", "\"R\",\"U\"", ",\"power\":2,\"toughness\":2",
        "Instant and sorcery spells you cast cost {1} less to cast.", Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"anyTypes\":[\"Instant\",\"Sorcery\"]}"));
    private static readonly string GrandArbiter = Perm("grand_arbiter", "Grand Arbiter Augustin IV", "{2}{W}{U}", Crt, "\"Human\",\"Advisor\"", "\"U\",\"W\"", ",\"power\":2,\"toughness\":3,\"supertypes\":[\"Legendary\"]",
        "White spells you cast cost {1} less to cast. Blue spells you cast cost {1} less to cast. Spells your opponents cast cost {1} more to cast.",
        Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"colors\":[\"W\"]}"), Cm("reduce", "{1}", "{\"of\":\"spell\",\"controller\":\"you\",\"colors\":[\"U\"]}"),
        Cm("increase", "{1}", "{\"of\":\"spell\",\"controller\":\"opponent\"}"));
    internal static readonly string Sphere = Perm("sphere_of_resistance", "Sphere of Resistance", "{2}", Art, "", "", "", "Spells cost {1} more to cast.", Cm("increase", "{1}", "{\"of\":\"spell\"}"));
    // Test cards. c_thief: "you control all creatures" (layer 2) for the control-change case.
    internal static readonly string Thief = "{\"id\":\"c_thief\",\"oracleId\":\"c_thief\",\"name\":\"Test Thief\",\"manaCost\":\"{1}\",\"types\":[\"Enchantment\"],\"abilities\":[{\"kind\":\"static\",\"static\":\"setController\",\"player\":\"you\",\"duration\":\"indefinite\","
        + "\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}";
    internal static readonly string Fetch = "{\"id\":\"c_fetch\",\"oracleId\":\"c_fetch\",\"name\":\"Test Fetch\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"text\":\"search\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"search\","
        + "\"filter\":{\"of\":\"card\",\"anyTypes\":[\"Artifact\",\"Creature\",\"Enchantment\"]},\"count\":2,\"upTo\":true,\"destination\":\"battlefield\",\"shuffle\":\"after\"}]}}";
    private static string Draw(string id, string cost, string type = "Sorcery", string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]" + extra
           + ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"count\":1}]}}";
    private static string Dragon(string id, string cost)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\"],\"power\":2,\"toughness\":2}";
    private static readonly string Bolt = "{\"id\":\"c_bolt\",\"oracleId\":\"c_bolt\",\"name\":\"Test Bolt\",\"manaCost\":\"{W}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}}";
    private static string SelfCm(string dir, string mana, string turn = "")
        => ",\"costModifier\":{\"direction\":\"" + dir + "\",\"amount\":{\"mana\":\"" + mana + "\"}" + (turn == "" ? "" : ",\"turn\":\"" + turn + "\"") + "}";

    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.16\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= BuildDb();
    private static CardDatabase BuildDb()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var docs = new[] { PearlMedallion, DefenseGrid, DragonlordsServant, DragonspeakerShaman, GoblinAnarchomancer, Thalia, Electromancer, GrandArbiter, Sphere,
            Thief, Fetch, Bolt, Draw("c_w", "{W}"), Draw("c_1w", "{1}{W}"), Draw("c_2w", "{2}{W}"), Draw("c_1r", "{1}{R}"), Draw("c_1g", "{1}{G}"), Draw("c_gold", "{1}{R}{W}"),
            Draw("c_wu", "{2}{W}{U}"), Draw("c_u", "{U}"), Dragon("c_dragon", "{1}{W}"), Dragon("c_bigdragon", "{4}{R}{R}"),
            Draw("c_self", "{2}{U}", extra: SelfCm("reduce", "{1}")), Draw("c_selfup", "{U}", "Instant", SelfCm("increase", "{1}", "notCasterTurn")) };
        foreach (var d in DslLoader.LoadFromJson(Doc(docs)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau ({T}: add {R} or {W})
        return new CardDatabase(merged.Values);
    }

    // ---------------------------------------------------------------- game setup
    /// <summary>A game where each player in <paramref name="boards"/> (in order) searched its permanents onto the battlefield, then
    /// player 0 holds priority in its Main1 with an empty stack. Decks: Plateau, fetches, the permanents, and player 0's spells.</summary>
    private static GameEngine Setup(int players, ulong seed, (int P, string[] Perms)[] boards, params string[] p0Spells)
        => Setup(players, seed, boards, Array.Empty<(int, string)>(), p0Spells);
    /// <param name="later">Extra library cards per player, fetched or cast later by the test.</param>
    private static GameEngine Setup(int players, ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[] later, params string[] p0Spells)
        => SetupWith(Db(), players, seed, boards, later, p0Spells);
    /// <summary>0.3.22: the same setup over another card database (cost modifiers part 2).</summary>
    internal static GameEngine SetupWith(CardDatabase db, int players, ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[] later, params string[] p0Spells)
        => SetupWith(db, "plateau", players, seed, boards, later, p0Spells);
    internal static GameEngine SetupWith(CardDatabase db, string land, int players, ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[] later, params string[] p0Spells)
    {
        var decks = new List<List<string>>();
        for (int p = 0; p < players; p++)
        {
            var parts = new List<(string, int)> { (land, 20), ("c_fetch", 8) };
            foreach (var b in boards.Where(b => b.P == p))
                foreach (var g in b.Perms.GroupBy(x => x)) parts.Add((g.Key, g.Count() + 3));
            if (p == 0) foreach (var s in p0Spells) parts.Add((s, 3));
            foreach (var l in later.Where(l => l.P == p)) parts.Add((l.Id, 4));
            decks.Add(TestHelpers.Deck(parts.ToArray()));
        }
        var eng = TestHelpers.NewGame(decks, seed, db);
        TestHelpers.KeepAllMulligans(eng);
        foreach (var (p, perms) in boards)
            for (int i = 0; i < perms.Length; i += 2) FetchOnto(eng, p, perms.Skip(i).Take(2).ToArray());
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 6);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        return eng;
    }

    internal static void FetchOnto(GameEngine eng, int p, string[] defs)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, p, true) && e.State.TurnNumber > t0);
        TestHelpers.DrawUntilHas(eng, p, "c_fetch");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, p, true));
        TestHelpers.PlayLandThenTapAll(eng, p);
        // The fetch may itself be taxed (Sphere, Thalia, the Arbiter): wait for the engine's total.
        for (int i = 0; !eng.State.Players[p].Mana.CanPay(Total(eng, p, "c_fetch")); i++)
        {
            if (i > 8) throw new Exception("setup: can't pay the fetch");
            int t1 = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, p, true) && e.State.TurnNumber > t1);
            TestHelpers.PlayLandThenTapAll(eng, p);
        }
        TestHelpers.AutoAnswerSearch = false;
        try
        {
            TestHelpers.Cast(eng, p, TestHelpers.HandCardOf(eng, p, "c_fetch"));
            var q = (SearchLibraryRequest)LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest).Pending!;
            var pick = new List<int>();
            foreach (var d in defs) pick.Add(q.Eligible.First(id => eng.State.Objects[id].DefinitionId == d && !pick.Contains(id)));
            LeaveForced.Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, p, pick.ToImmutableArray())));
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest);
        foreach (var d in defs.Distinct())
            Assert.True(eng.State.Battlefield.Count(id => eng.State.Objects[id].DefinitionId == d && eng.State.Objects[id].ControllerIndex == p) >= defs.Count(x => x == d), $"setup: {d} on the battlefield for p{p}");
    }

    private static ManaCost M(string s) => ManaCost.Parse(s);
    private static ManaCost Total(GameEngine eng, int caster, string def, params Target[] targets)
        => Costs.SpellTotal(eng.State, eng.Cards, caster, eng.Cards.Get(def), targets.ToImmutableArray());
    private static void Is(string want, GameEngine eng, int caster, string def, string why, params Target[] targets)
        => Assert.Equal(M(want), Total(eng, caster, def, targets), $"{def} cast by p{caster}: {why}");
    internal static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equality");
    }

    /// <summary>Player 0 casts <paramref name="def"/> (no targets): returns the payment request's cost, then pays it and checks the
    /// pool went down by exactly that much.</summary>
    private static ManaCost CastAndPay(GameEngine eng, string def)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        int hid = TestHelpers.HandCardOf(eng, 0, def);
        Assert.True(hid >= 0, "in hand: " + def);
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)));
        var mr = (ManaPaymentRequest)eng.Pending!;
        int before = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
        Assert.Equal(before - mr.Cost.Total, eng.State.Players[0].Mana.Total, "paid exactly the request's cost");
        TestHelpers.ResolveAll(eng);
        return mr.Cost;
    }

    // ---------------------------------------------------------------- INT-14 (ruling d4391ad W3, level 2)
    [MtgTest]
    public static void Test_CM_PearlMedallion_StacksAndFloors_INT14()
    {
        var eng = Setup(2, 7101, new[] { (0, new[] { "pearl_medallion" }) }, "c_1w", "c_w");
        Is("{W}", eng, 0, "c_w", "one Medallion on {W}: the generic floor (118.7a)");
        Is("{W}", eng, 0, "c_1w", "one Medallion on {1}{W}");
        Is("{1}{R}", eng, 0, "c_1r", "not white");
        Is("{1}{W}", eng, 1, "c_1w", "\"you cast\": the opponent's white spell");
        FetchOnto(eng, 0, new[] { "pearl_medallion" });
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "c_1w");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Is("{W}", eng, 0, "c_1w", "two Medallions on {1}{W}: they stack and stop at zero generic");
        Is("{W}", eng, 0, "c_2w", "two Medallions on {2}{W}");
        Assert.Equal(M("{W}"), CastAndPay(eng, "c_1w"), "the payment request carries the total");
        Finish(eng);
    }

    private static GameEngine GridAndPearl() => Setup(2, 7102, new[] { (0, new[] { "defense_grid" }), (1, new[] { "pearl_medallion" }) });

    [MtgTest]
    public static void Test_CM_DefenseGrid_Pearl_IncreasesBeforeReductions_INT14()
    {
        var eng = GridAndPearl();
        Assert.Equal(0, eng.State.ActivePlayer);
        Is("{2}{W}", eng, 1, "c_w", "Grid +{3} then Pearl -{1} on p1's {W} in p0's turn (INT-14), not {3}{W}");
        Is("{W}", eng, 0, "c_w", "the Grid doesn't apply during the caster's own turn");
        Is("{4}{R}", eng, 1, "c_1r", "a red spell in another player's turn: +{3} only");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CM_Ablation_ReductionsFirst_Fails()
        => Ablated(Costs.Ablation.ReductionsFirst, () => Test_CM_DefenseGrid_Pearl_IncreasesBeforeReductions_INT14(), "ReductionsFirst");
    [MtgTest]
    public static void Test_CM_Ablation_NoFloor_Fails()
        => Ablated(Costs.Ablation.NoFloor, () => Test_CM_PearlMedallion_StacksAndFloors_INT14(), "NoFloor");

    internal static void Ablated(Costs.Ablation a, Action run, string what)
    {
        bool threw = false;
        Costs.TestAblation = a;
        try { run(); } catch (Exception ex) { threw = true; Console.WriteLine($"  ablation {what}: {ex.Message.Split('\n')[0]}"); }
        finally { Costs.TestAblation = Costs.Ablation.None; }
        Assert.True(threw, what + " should fail under the ablation");
    }

    /// <summary>601.2f "in any order": with generic-only reductions applied after every increase, both orders give one total.</summary>
    [MtgTest]
    public static void Test_CM_TwoReductions_BothOrders_SameTotal()
    {
        var inc = new[] { M("{3}") };
        foreach (var b in new[] { "{W}", "{1}{W}", "{4}{R}{R}", "{0}" })
        {
            var r1 = new[] { M("{1}"), M("{2}") };
            var r2 = new[] { M("{2}"), M("{1}") };
            Assert.Equal(Costs.Modified(M(b), inc, r1), Costs.Modified(M(b), inc, r2), "both orders: " + b);
            Assert.Equal(Costs.Modified(M(b), Array.Empty<ManaCost>(), r1), Costs.Modified(M(b), Array.Empty<ManaCost>(), r2), "both orders, no increase: " + b);
        }
    }

    // ---------------------------------------------------------------- the deck cards
    [MtgTest]
    public static void Test_CM_DragonReducers()
    {
        var eng = Setup(2, 7103, new[] { (0, new[] { "dragonspeaker_shaman" }) }, new[] { (0, "dragonlords_servant") }, "c_dragon");
        Is("{W}", eng, 0, "c_dragon", "Dragonspeaker Shaman on a {1}{W} Dragon (Plateau pays W)");
        Is("{2}{R}{R}", eng, 0, "c_bigdragon", "on {4}{R}{R}");
        Is("{1}{R}", eng, 0, "c_1r", "not a Dragon");
        FetchOnto(eng, 0, new[] { "dragonlords_servant" });
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Is("{1}{R}{R}", eng, 0, "c_bigdragon", "Shaman and Servant together: -{3}");
        Is("{W}", eng, 0, "c_dragon", "floor");
        TestHelpers.DrawUntilHas(eng, 0, "c_dragon");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.Equal(M("{W}"), CastAndPay(eng, "c_dragon"));
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CM_GoblinAnarchomancer_RedOrGreen()
    {
        var eng = Setup(2, 7104, new[] { (0, new[] { "goblin_anarchomancer" }) });
        Is("{R}", eng, 0, "c_1r", "red");
        Is("{G}", eng, 0, "c_1g", "green");
        Is("{R}{W}", eng, 0, "c_gold", "red and white: one reduction");
        Is("{1}{W}", eng, 0, "c_1w", "white only");
        Is("{1}{R}", eng, 1, "c_1r", "the opponent's red spell");
        Finish(eng);
    }

    /// <summary>W2: the four selector shapes. Sphere and Electromancer (p0), Thalia and the Grand Arbiter (p1).</summary>
    [MtgTest]
    public static void Test_CM_W2_FourSelectorShapes()
    {
        var eng = Setup(2, 7105, new[] { (0, new[] { "sphere_of_resistance", "goblin_electromancer" }), (1, new[] { "thalia", "grand_arbiter" }) });
        // p0's creature: Sphere +1, Arbiter +1 (an opponent's spell); Thalia no (creature); Electromancer no (not instant/sorcery).
        Is("{3}{W}", eng, 0, "c_dragon", "Sphere + Arbiter");
        // p0's sorcery: Sphere +1, Thalia +1, Arbiter +1, Electromancer -1.
        Is("{3}{W}", eng, 0, "c_1w", "Sphere + Thalia + Arbiter - Electromancer");
        // p1's white sorcery: Sphere +1, Thalia +1 (its own controller too), Arbiter -1 (white, you); Electromancer is p0's.
        Is("{2}{W}", eng, 1, "c_1w", "Sphere + Thalia - Arbiter(white)");
        // p1's white-and-blue sorcery: Arbiter's two reductions both apply.
        Is("{2}{W}{U}", eng, 1, "c_wu", "{2}{W}{U} + Sphere + Thalia - Arbiter(white) - Arbiter(blue)");
        // The selectors themselves, on views (I21: an explicit characteristics view).
        Selector S(string def, int i = 0) => eng.Cards.Get(def).CostModifiers![i].Affected!;
        bool Hit(Selector s, string def, int caster, int srcCtl) => Selectors.Matches(s, new Candidate(CandidateKind.Spell, -1, Costs.SpellView(eng.Cards.Get(def), caster)), new SelectorContext(1, srcCtl));
        Assert.True(Hit(S("thalia"), "c_1w", 0, 1) && !Hit(S("thalia"), "c_dragon", 0, 1), "Thalia: noncreature (notTypes)");
        Assert.True(Hit(S("goblin_electromancer"), "c_1w", 0, 0) && Hit(S("goblin_electromancer"), "c_bolt", 0, 0) && !Hit(S("goblin_electromancer"), "c_dragon", 0, 0) && !Hit(S("goblin_electromancer"), "c_1w", 1, 0), "Electromancer: instant or sorcery you cast (anyTypes)");
        Assert.True(Hit(S("grand_arbiter", 2), "c_1r", 0, 1) && !Hit(S("grand_arbiter", 2), "c_1r", 1, 1), "Arbiter: spells your opponents cast");
        Assert.True(Hit(S("sphere_of_resistance"), "c_dragon", 0, 0) && Hit(S("sphere_of_resistance"), "c_1w", 1, 0), "Sphere: every spell");
        Finish(eng);
    }

    // ---------------------------------------------------------------- lock-in, control, ward, self
    /// <summary>601.2f / walkthrough §4: the total is locked in at the payment request. p2's Sphere is counted; p2 leaves while
    /// p0's request is pending; the re-raised request and the payment keep the locked total, though a fresh total no longer has it.</summary>
    [MtgTest]
    public static void Test_CM_LockIn_LeaveAtPaymentRequest()
    {
        var eng = Setup(3, 7106, new[] { (2, new[] { "sphere_of_resistance" }) }, "c_1w");
        TestHelpers.DrawUntilHas(eng, 0, "c_1w");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.True(eng.State.Players[0].Mana.Total >= 3, "setup: three mana");
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "c_1w"))));
        var mr = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(M("{2}{W}"), mr.Cost, "Sphere counted at lock-in");
        eng.LeavePlayer(2);
        Is("{1}{W}", eng, 0, "c_1w", "a fresh total no longer sees the departed Sphere");
        var again = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(mr.Cost, again.Cost, "the re-raised request keeps the locked total");
        int before = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(again.RequestId, 0, null)));
        Assert.Equal(before - 3, eng.State.Players[0].Mana.Total, "paid the locked {2}{W}");
        TestHelpers.ResolveAll(eng);
        Finish(eng);
    }

    /// <summary>I23 / walkthrough §4: "your opponents" is read against the modifier's derived controller when the total is worked out.</summary>
    [MtgTest]
    public static void Test_CM_ControlChange_BeforeLockIn()
    {
        var eng = Setup(2, 7107, new[] { (1, new[] { "grand_arbiter" }) }, new[] { (0, "c_thief") });
        Is("{2}{R}", eng, 0, "c_1r", "p1's Arbiter taxes p0");
        Is("{1}{R}", eng, 1, "c_1r", "not p1");
        FetchOnto(eng, 0, new[] { "c_thief" });
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[LeaveForced.On(eng, 1, "grand_arbiter")], eng.State, eng.Cards), "p0 controls the Arbiter now");
        Is("{1}{R}", eng, 0, "c_1r", "after the change, p0 is its controller");
        Is("{2}{R}", eng, 1, "c_1r", "and p1 its opponent");
        Is("{W}", eng, 0, "c_1w", "p0's white spells cost {1} less now");
        Finish(eng);
    }

    /// <summary>D94 (was Test_CM_WardAfterTheFloor, D29): ward is a triggered ability (702.21a), never part of a spell's cost.</summary>
    [MtgTest]
    public static void Test_CM_WardIsNoPartOfTheCost()
    {
        var eng = Setup(2, 7108, new[] { (0, new[] { "pearl_medallion" }), (1, new[] { "ward_mage" }) });
        int mage = LeaveForced.On(eng, 1, "ward_mage");
        Is("{W}", eng, 0, "c_bolt", "{W} - {1} floors at {W}, whatever the target", new Target(TargetType.Permanent, mage));
        Is("{W}", eng, 0, "c_bolt", "no target");
        Finish(eng);
    }

    /// <summary>W4: the self position on the card ("this spell costs ..."), with and without a turn condition.</summary>
    [MtgTest]
    public static void Test_CM_SelfPosition()
    {
        var eng = Setup(2, 7109, Array.Empty<(int, string[])>());
        Is("{1}{U}", eng, 0, "c_self", "this spell costs {1} less");
        Is("{U}", eng, 0, "c_selfup", "costs {1} more except during its caster's turn: p0's turn");
        Is("{1}{U}", eng, 1, "c_selfup", "p1 casting it in p0's turn");
        Assert.Null(eng.Cards.Get("c_self").CostModifiers, "a self modifier is not a static one");
        Finish(eng);
    }

    // ---------------------------------------------------------------- loader (W5, W6, part 1 limits)
    internal static CardDefinition Load(string card, string version = "0.16")
        => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}").All.Single(d => d.Id == "t");
    private static string T(string extra, string cost = "{1}", string type = "Artifact")
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]" + extra + "}";
    private static ManifestOracle? _oracle;
    /// <summary>The manifest oracle (a reader of the serialized manifest only) reaches the loader's verdict and cause.</summary>
    internal static void OracleAgrees(string card, string version, CardDefinition d)
    {
        var r = (_oracle ??= new ManifestOracle(DslCapabilities.ToJson())).Check(card, version);
        Assert.Equal(d.Supported, r.Supported, "oracle vs loader (" + r.Cause + "): " + card);
        if (!d.Supported) Assert.Equal(d.UnsupportedCause, r.Cause, "oracle cause: " + card);
    }
    internal static void Rejected(string card, string cause, string reasonPart, string version = "0.16")
    {
        var d = Load(card, version);
        OracleAgrees(card, version, d);
        Assert.False(d.Supported, "should be rejected: " + card);
        Assert.Equal(cause, d.UnsupportedCause, d.UnsupportedReason ?? "");
        Assert.Contains(d.UnsupportedReason ?? "", reasonPart);
    }
    private static string Ab(string body) => ",\"abilities\":[" + body + "]";

    [MtgTest]
    public static void Test_CM_Loader_NamedRejections()
    {
        // W5 (107.3a): {X} in a mana cost is refused by name (it used to make the load throw).
        Rejected(Draw("t", "{X}{R}"),
            RejectionCauses.Unimplemented, "{X} in a mana cost not implemented (107.3a)");
        // W6: nothing expresses "costs at least N"; any other direction is unknown vocabulary.
        Rejected(T(Ab(Cm("atLeast", "{3}", "{\"of\":\"spell\"}"))), RejectionCauses.Vocabulary, "direction");
        // Part 1 limits, each by name.
        Rejected(T(Ab(Cm("reduce", "{W}", "{\"of\":\"spell\"}"))), RejectionCauses.Unimplemented, "coloured cost reduction not implemented");
        // 0.3.22 (part 2): appliesTo activated is implemented; its subject is the ability's source permanent (602.2b).
        Rejected(T(Ab(Cm("reduce", "{1}", "{\"of\":\"spell\"}").Replace("\"spell\",\"direction\"", "\"activated\",\"direction\""))), RejectionCauses.Constraint, "costModifierActivatedAffectsPermanents");
        // 0.3.22 (part 2): `per` and `totalManaValue` (defined since 0.16) are implemented, so a v0.16 file has them too.
        foreach (var counted in new[] { "{\"mana\":\"{1}\",\"per\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]}}", "{\"totalManaValue\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}}" })
        {
            string c = T(Ab("{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":" + counted + ",\"affected\":{\"of\":\"spell\"}}"));
            var cd = Load(c);
            OracleAgrees(c, "0.16", cd);
            Assert.True(cd.Supported, cd.UnsupportedReason ?? "");
        }
        // W2: the subject is a spell; colours exist only at costAffected.
        Rejected(T(Ab(Cm("reduce", "{1}", "{\"of\":\"permanent\"}"))), RejectionCauses.Constraint, "costModifierAffectsSpells");
        Rejected(T(Ab("{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"duration\":\"indefinite\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"colors\":[\"W\"]}}")),
            RejectionCauses.Position, "colors");
        // I13: a v0.15 file doesn't have the vocabulary.
        Rejected(T(Ab(Cm("reduce", "{1}", "{\"of\":\"spell\"}"))), RejectionCauses.Vocabulary, "ability kind 'costModifier' unknown", "0.15");
        Rejected(T(SelfCm("reduce", "{1}")), RejectionCauses.Structure, "costModifier", "0.15");
        // W4: the ability-level self field arrives in part 2 (v0.17); in v0.16 it is an unknown field.
        Rejected(T(Ab("{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"count\":1}],\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"mana\":\"{1}\"}}}")),
            RejectionCauses.Structure, "costModifier");
        // Accepted shapes parse to the record the engine reads.
        var ok = Load(T(Ab(Cm("increase", "{1}{R}", "{\"of\":\"spell\",\"controller\":\"opponent\",\"anyColors\":[\"G\"]}", "casterTurn"))));
        Assert.True(ok.Supported, ok.UnsupportedReason ?? "");
        foreach (var good in new[] { PearlMedallion, DefenseGrid, DragonlordsServant, DragonspeakerShaman, GoblinAnarchomancer, Thalia, Electromancer, GrandArbiter, Sphere,
            Draw("c_self", "{2}{U}", extra: SelfCm("reduce", "{1}")) })
            OracleAgrees(good, "0.16", DslLoader.LoadFromJson(Doc(good)).All.First());
        var cm = ok.CostModifiers!.Single();
        Assert.Equal("increase", cm.Direction); Assert.Equal(M("{1}{R}"), cm.Amount); Assert.Equal("casterTurn", cm.Turn); Assert.Equal("opponent", cm.Affected!.Controller);
    }

    /// <summary>The published checker's smoke stage on each deck card (it stocks `Costs.SpellTotal`).</summary>
    [MtgTest]
    public static void Test_CM_Checker_DeckCardsPass()
    {
        foreach (var (id, json) in new[] { ("pearl_medallion", PearlMedallion), ("defense_grid", DefenseGrid), ("dragonlords_servant", DragonlordsServant),
            ("dragonspeaker_shaman", DragonspeakerShaman), ("goblin_anarchomancer", GoblinAnarchomancer) })
        {
            using var doc = JsonDocument.Parse(CheckCard.RunJson(Doc(json)));
            var r = doc.RootElement.GetProperty("results").EnumerateArray().Single(x => x.GetProperty("card").GetString() == id);
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), id + ": " + r.GetProperty("reason").GetString());
        }
        // A self increase stocks the larger total.
        using var d2 = JsonDocument.Parse(CheckCard.RunJson(Doc(Draw("c_selfmore", "{1}{U}", extra: SelfCm("increase", "{2}")))));
        Assert.Equal("pass", d2.RootElement.GetProperty("results")[0].GetProperty("outcome").GetString(), d2.RootElement.GetRawText());
    }
}
