using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 card batch 3, mana (ruling ENGINE-2026-12-12-72e517c-batch3 rules 6-8, review 41a321a Q5, walkthrough
/// 2026-12-12-batch3 §3, D72): mana with a spending restriction or a rider (106.6), "could produce" (106.7), fixed combinations,
/// hybrid symbols in mana costs and activation costs (107.4e, 202.2d, 202.3f, 903.4). Every scenario ends with ValidateState and
/// replay-from-log equality (CostModifierTests.Finish).</summary>
public static class B3ManaTests
{
    internal const string V = "0.27";
    internal const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    internal static string Card(string id, string types, string body, string cost = "{1}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    internal static string Creature(string id, string cost, string subtypes, string abilities = "", int p = 2, int t = 2)
        => Card(id, "\"Creature\"", "\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]", cost);
    internal static string AddMana(string more) => "{\"node\":\"addMana\",\"target\":" + You + more + "}";

    // Fíli and Kíli's restriction and Carnelian Orb's rider as general addMana slots (the test cards make two R).
    internal static readonly string Fili = Card("b3_fili", "\"Artifact\"", "\"abilities\":[" + BCards.Act(BCards.Tap, AddMana(",\"color\":\"R\",\"amount\":2,"
        + "\"spendOnly\":{\"cast\":{\"anyOf\":[{\"subtypes\":[\"Dwarf\"]},{\"subtypes\":[\"Equipment\"]},{\"subtypes\":[\"Saga\"]}]}}")) + "]", "{0}");
    internal static readonly string Orb = Card("b3_orb", "\"Artifact\"", "\"abilities\":[" + BCards.Act(BCards.Tap, AddMana(",\"color\":\"R\","
        + "\"rider\":{\"spentOn\":{\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\"]},\"grantKeyword\":\"haste\",\"duration\":\"untilEndOfTurn\"}")) + "]", "{0}");
    internal static readonly string Orchard = Card("b3_orchard", "\"Land\"", "\"abilities\":[" + BCards.Act(BCards.Tap,
        AddMana(",\"couldProduce\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"controller\":\"opponent\"}")) + "]", "");
    internal static readonly string Prairie = Card("b3_prairie", "\"Land\"", "\"abilities\":[" + BCards.Act(BCards.Mana("{R/W}") + "," + BCards.Tap,
        AddMana(",\"combinations\":[[\"R\",\"R\"],[\"R\",\"W\"],[\"W\",\"W\"]]")) + "]", "");
    internal static readonly string Bear = Creature("b3_bear", "{R}{R}", "\"Bear\"");
    internal static readonly string Dwarf = Creature("b3_dwarf", "{R}{R}", "\"Dwarf\"");
    internal static readonly string Goblin = Creature("b3_goblin", "{R}", "\"Goblin\"");
    internal static readonly string Dragon = Creature("b3_dragon", "{R}", "\"Dragon\"");
    internal static readonly string Dwalin = Creature("b3_dwalin", "{1}{R/W}", "\"Dwarf\",\"Warrior\"", "", 3, 3);
    internal static readonly string[] All = { Fili, Orb, Orchard, Prairie, Bear, Dwarf, Goblin, Dragon, Dwalin };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(string land, ulong seed, (int P, string[] Perms)[] boards, params string[] spells)
    {
        var eng = CostModifierTests.SetupWith(Db(), land, 2, seed, boards, Array.Empty<(int, string)>(), spells);
        if (spells.Length == 0) return eng;
        foreach (var s in spells) TestHelpers.DrawUntilHas(eng, 0, s);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        return eng;
    }
    /// <summary>Lands can't be fetched (`c_fetch` finds artifacts, creatures and enchantments): player 0's deck is mostly
    /// <paramref name="land0"/> with a few <paramref name="extra"/>, player 1's all <paramref name="land1"/>. Both ramp to turn 7;
    /// each extra is drawn and the first extra that is a land is played; nothing is tapped.</summary>
    private static GameEngine LandSetup(string land0, string land1, ulong seed, string playLand, params string[] extra)
    {
        var parts0 = new List<(string, int)> { (land0, 18), (playLand, 4) };
        foreach (var sp in extra) parts0.Add((sp, 3));
        var decks = new List<List<string>> { TestHelpers.Deck(parts0.ToArray()), TestHelpers.Deck((land1, 22)) };
        var eng = TestHelpers.NewGame(decks, seed, Db());
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        TestHelpers.DrawUntilHas(eng, 0, playLand);
        foreach (var sp in extra) TestHelpers.DrawUntilHas(eng, 0, sp);
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, playLand));
        return eng;
    }
    /// <summary>Tap every untapped <paramref name="def"/> player 0 controls for mana.</summary>
    private static void TapAll(GameEngine eng, string def)
    {
        for (int g = 0; g < 40; g++)
        {
            var pr = Prio(eng);
            var a = pr.Available.FirstOrDefault(x => x.Type == PriorityActionType.ActivateManaAbility && eng.State.Objects[x.CardObjectId].DefinitionId == def);
            if (a == null) return;
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, a.Type, a.CardObjectId, a.AbilityIndex)));
        }
    }
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static PriorityActionRequest Prio(GameEngine eng) { TestHelpers.AutoHandleNonPriority(eng); return (PriorityActionRequest)eng.Pending!; }
    private static void Activate(GameEngine eng, int obj)
    {
        var pr = Prio(eng);
        var a = pr.Available.First(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == obj);
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, a.Type, obj, a.AbilityIndex)));
    }
    private static SubmitResult TryCast(GameEngine eng, string def, ManaPaymentResponse? pay = null)
    {
        var pr = Prio(eng);
        // 0.3.40 (D75): a cast nothing can pay for is refused at its start (the same rejection, one step earlier)
        var start = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, def)));
        if (!start.Ok) return start;
        if (eng.Pending is ManaSourcesRequest ms) LeaveForced.Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ImmutableArray<int>.Empty)));
        var mp = (ManaPaymentRequest)eng.Pending!;
        return eng.SubmitDecision(pay is null ? new ManaPaymentResponse(mp.RequestId, 0, null) : pay with { RequestId = mp.RequestId });
    }
    private static void Resolve(GameEngine eng)
    {
        int n = eng.State.Stack.Length;
        LeaveForced.Until(eng, e => e.State.Stack.Length < n && e.Pending is PriorityActionRequest);
    }
    private static int Tagged(GameEngine eng) => eng.State.Players[0].Mana.Tagged.IsDefaultOrEmpty ? 0 : eng.State.Players[0].Mana.Tagged.Sum(p => p.Count);
    private static bool Hasty(GameEngine eng, string def)
        => EffectHooks.HasKeyword(eng.State.Objects[One(eng, def)], "haste", eng.State, eng.Cards);

    // ---------------------------------------------------------------- 1. restriction (Fíli and Kíli; 106.6, INT-32)
    private static GameEngine FiliBoard() => Setup("plains", 8801, new[] { (0, new[] { "b3_fili" }) }, "b3_bear", "b3_dwarf");

    [MtgTest]
    public static void Test_B3_RestrictedMana_RefusedForNonDwarf()
    {
        var eng = FiliBoard();
        Activate(eng, One(eng, "b3_fili"));
        Assert.Equal(2, Tagged(eng), "Fíli's two R wait in a restricted pile (106.4: the restriction travels with the mana)");
        var bear = Prio(eng).Available.FirstOrDefault(a => a.Type == PriorityActionType.CastSpell && a.DefinitionId == "b3_bear");
        Assert.True(bear == null || !bear.Payable, "a non-Dwarf creature is not payable from Fíli's mana (Payable agrees)");
        var r = TryCast(eng, "b3_bear");
        Assert.False(r.Ok, "the payment is a rejection (I15), not an exception");
        Assert.Equal(2, Tagged(eng), "nothing was spent");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_RestrictedMana_PaysForDwarf()
    {
        var eng = FiliBoard();
        Activate(eng, One(eng, "b3_fili"));
        int white = eng.State.Players[0].Mana.White;
        var r = TryCast(eng, "b3_dwarf");
        Assert.True(r.Ok, "a Dwarf spell is paid with Fíli's mana: " + r.Rejection?.Reason);
        Assert.Equal(0, Tagged(eng), "both restricted R were spent");
        Assert.Equal(white, eng.State.Players[0].Mana.White, "the plain W stayed");
        var pay = eng.Log.OfType<ManaPoolSetEvent>().Last();
        Assert.False(pay.Spent.IsDefaultOrEmpty, "the logged payment names the piles it spent (I8: replay never re-decides)");
        Resolve(eng);
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_RestrictedMana_Ablation_IgnoreRestriction()
    {
        GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.IgnoreRestriction;
        try
        {
            var eng = FiliBoard();
            Activate(eng, One(eng, "b3_fili"));
            Assert.True(TryCast(eng, "b3_bear").Ok, "ablation: with the restriction ignored the non-Dwarf is paid (what the rejection test catches)");
        }
        finally { GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.None; }
    }

    // ---------------------------------------------------------------- 2. rider (Carnelian Orb 2022-06-10; 400.7a; ruling Q5)
    /// <summary>0.3.38 (found by the player-surface agreement run): Affordable plans a source of rider mana as plain mana of its colour
    /// (106.6: the rider only adds a grant). With islands tapped and the Orb the only red source, a {R} Goblin is affordable and its
    /// plan taps the Orb; following the plan pays. Before the fix the Orb was left out and the Goblin was marked not affordable.</summary>
    [MtgTest]
    public static void Test_B3_RiderMana_SourceIsPlanned()
    {
        var eng = Setup("island", 8803, new[] { (0, new[] { "b3_orb" }) }, "b3_goblin");
        Assert.Equal(0, eng.State.Players[0].Mana.Red, "setup: no red in the pool");
        TestHelpers.AutoHandleNonPriority(eng);
        var pr = (PriorityActionRequest)eng.Pending!;
        var cast = pr.Available.Single(a => a.Type == PriorityActionType.CastSpell && a.DefinitionId == "b3_goblin");
        Assert.False(cast.Payable, "not payable from the pool");
        Assert.True(cast.Affordable, "affordable: the Orb's rider mana pays {R}");
        int orb = One(eng, "b3_orb");
        Assert.True(cast.ManaPlan.Any(st => st.ObjectId == orb), "the plan taps the Orb");
        Activate(eng, orb);
        Assert.True(TryCast(eng, "b3_goblin").Ok, "following the plan, the Goblin is cast with the Orb's mana");
        Resolve(eng);
        Assert.False(Hasty(eng, "b3_goblin"), "a non-Dragon gets no haste from the rider");
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replays from its log");
    }

    private static GameEngine OrbBoard() => Setup("mountain", 8802, new[] { (0, new[] { "b3_orb" }) }, "b3_goblin", "b3_dragon");

    [MtgTest]
    public static void Test_B3_RiderMana_SavedForDragon()
    {
        var eng = OrbBoard();
        Assert.True(eng.State.Players[0].Mana.Red >= 2, "setup: plain R in the pool");
        Activate(eng, One(eng, "b3_orb"));
        Assert.Equal(1, Tagged(eng), "the Orb's R waits in a rider pile");
        Assert.True(TryCast(eng, "b3_goblin").Ok, "a non-Dragon is cast");
        Assert.Equal(1, Tagged(eng), "default order (Q5): plain mana before a rider pile that would give nothing, so the Orb's R is saved");
        Resolve(eng);
        Assert.False(Hasty(eng, "b3_goblin"), "the goblin got no haste");
        Assert.True(TryCast(eng, "b3_dragon").Ok, "the Dragon is cast");
        Assert.Equal(0, Tagged(eng), "default order: a rider pile whose selector matches goes before plain mana");
        Assert.False(eng.State.Stack.Last().ManaRiders.IsDefaultOrEmpty, "the stack object records the grant at payment (a spell that becomes a Dragon later would not)");
        Resolve(eng);
        Assert.True(Hasty(eng, "b3_dragon"), "the permanent the Dragon spell became has haste (400.7a)");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_RiderMana_SpentOnNonDragon_NoGrant()
    {
        var eng = OrbBoard();
        Activate(eng, One(eng, "b3_orb"));
        int pile = eng.State.Players[0].Mana.Tagged.Select((p, i) => (p, i)).First(x => x.p.Count > 0).i;
        var r = TryCast(eng, "b3_goblin", new ManaPaymentResponse(0, 0, null, FromPiles: ImmutableArray.Create(new PileUse(pile, 1))));
        Assert.True(r.Ok, "the rider mana can be spent on anything (named pile): " + r.Rejection?.Reason);
        Assert.Equal(0, Tagged(eng), "the payer named the pile, so it was spent");
        Assert.True(eng.State.Stack.Last().ManaRiders.IsDefaultOrEmpty, "no grant for a non-Dragon spell");
        Resolve(eng);
        Assert.False(Hasty(eng, "b3_goblin"), "no haste");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Rule 6 ablation NoRiderGrant: the rider mana pays the Dragon but no grant is recorded, so the Dragon has no haste
    /// (what the saved-for test catches).</summary>
    [MtgTest]
    public static void Test_B3_RiderMana_Ablation_NoRiderGrant()
    {
        GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.NoRiderGrant;
        try
        {
            var eng = OrbBoard();
            Activate(eng, One(eng, "b3_orb"));
            Assert.True(TryCast(eng, "b3_dragon").Ok, "cast");
            Resolve(eng);
            Assert.False(Hasty(eng, "b3_dragon"), "ablation: no rider grant recorded, so the Dragon gets no haste");
        }
        finally { GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.None; }
    }

    [MtgTest]
    public static void Test_B3_RiderMana_Ablation_RiderLast()
    {
        GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.RiderLast;
        try
        {
            var eng = OrbBoard();
            Activate(eng, One(eng, "b3_orb"));
            Assert.True(TryCast(eng, "b3_dragon").Ok, "cast");
            Resolve(eng);
            Assert.False(Hasty(eng, "b3_dragon"), "ablation: with rider piles last, plain R pays and the Dragon gets no haste (what the saved-for test catches)");
        }
        finally { GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.None; }
    }

    // ---------------------------------------------------------------- 3. could produce (Exotic Orchard 2009-02-01; 106.7)
    [MtgTest]
    public static void Test_B3_CouldProduce_OpponentsLands()
    {
        var eng = LandSetup("plains", "plains", 8803, "b3_orchard");
        Assert.True(eng.State.Battlefield.Any(x => eng.State.Objects[x].ControllerIndex == 1 && eng.State.Objects[x].DefinitionId == "plains"), "setup: the opponent has Plains");
        var opts = eng.CouldProduceForTest(0, One(eng, "b3_orchard"));
        Assert.Equal("W", string.Concat(opts.Select(c => c.ToString()[0])), "opponent's Plains give W; their Orchard adds nothing new (least fixed point)");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_B3_CouldProduce_TwoOrchardsNoLoop()
    {
        // Only Orchards on both sides: each reflects the other, nobody defines a colour, so neither produces anything.
        var colors = GameEngine.CouldProduceFixedPointForTest(new[] { ("a", new[] { "b" }, Array.Empty<ManaColor>()), ("b", new[] { "a" }, Array.Empty<ManaColor>()) }, greatest: false);
        Assert.Equal(0, colors["a"].Count + colors["b"].Count, "two facing Orchards produce nothing (no loop invents a colour)");
        var abl = GameEngine.CouldProduceFixedPointForTest(new[] { ("a", new[] { "b" }, Array.Empty<ManaColor>()), ("b", new[] { "a" }, Array.Empty<ManaColor>()) }, greatest: true);
        Assert.True(abl["a"].Count > 0, "ablation: the greatest fixed point invents colours for two facing Orchards");
        var fed = GameEngine.CouldProduceFixedPointForTest(new[] { ("a", new[] { "b" }, Array.Empty<ManaColor>()), ("b", new[] { "a" }, new[] { ManaColor.Green }) }, greatest: false);
        Assert.True(fed["a"].SetEquals(new[] { ManaColor.Green }), "one land that defines a colour by itself feeds the other");
    }

    // ---------------------------------------------------------------- 4. hybrid (107.4e, 202.2d, 202.3f, 903.4; INT-33)
    [MtgTest]
    public static void Test_B3_Hybrid_Characteristics()
    {
        var d = Db().Get("b3_dwalin");
        Assert.Equal(2, d.Cost!.Total, "mana value 2: {R/W} counts 1 (202.3f)");
        Assert.Equal(3, ManaCost.Parse("{2/W}{R}").Total, "{2/W} counts its largest component, 2");
        var cols = PrintedColors.Of(d.Cost, null);
        Assert.True(cols.Contains("R") && cols.Contains("W") && cols.Count == 2, "a hybrid symbol is each of its colours (202.2d)");
        Assert.Equal("{1}{R/W}", d.Cost.ToString(), "round trip");
        Assert.Equal(4, ManaCost.Parse("{2/W}{2/W}").Total, "two {2/W} count 2 each, {R/W} counts 1 (not 2)");
    }

    /// <summary>Rule 7 ablation (TestHybridCountsTwo): every hybrid symbol counting 2 makes Dwalin's mana value 3, shown failing.</summary>
    [MtgTest]
    public static void Test_B3_Hybrid_Ablation_HybridCountsTwo()
    {
        ManaCost.TestHybridCountsTwo = true;
        try { B1ProtectionTests.Fails(Test_B3_Hybrid_Characteristics, "ablation: {R/W} counted as 2 (202.3f)"); }
        finally { ManaCost.TestHybridCountsTwo = false; }
    }

    [MtgTest]
    public static void Test_B3_Hybrid_DwalinPaidEitherWay()
    {
        foreach (var (land, half) in new[] { ("mountain", "R"), ("plains", "W") })
        {
            var eng = Setup(land, 8804, Array.Empty<(int, string[])>(), "b3_dwalin");
            var r = TryCast(eng, "b3_dwalin");
            Assert.True(r.Ok, $"Dwalin cast for {{1}}{{{half}}}: " + r.Rejection?.Reason);
            var pay = eng.Log.OfType<ManaPoolSetEvent>().Last();
            Assert.Equal(half, pay.HybridAs.Single(), "the engine's pick of the half is in the logged payment (I8)");
            Resolve(eng);
            CostModifierTests.Finish(eng);
        }
    }

    [MtgTest]
    public static void Test_B3_Hybrid_NamedHalfIsHonoured()
    {
        var pool = new ManaPool(1, 0, 0, 1, 0, 0);
        var paid = pool.Pay(ManaCost.Parse("{R/W}"), null, ImmutableArray.Create("W"), null, _ => 2);
        Assert.True(paid != null && paid.After.Red == 1 && paid.After.White == 0, "paying the W half spends W");
        Assert.True(pool.Pay(ManaCost.Parse("{2/W}"), null, ImmutableArray.Create("2"), null, _ => 2) is { } p2 && p2.After.Total == 0, "{2/W} paid with two of any type");
        Assert.True(new ManaPool(0, 0, 0, 1, 0, 0).Pay(ManaCost.Parse("{R/W}"), null, ImmutableArray.Create("W"), null, _ => 2) == null, "a named half that can't be paid is refused");
    }

    [MtgTest]
    public static void Test_B3_Prairie_HybridCostAndCombinations()
    {
        var eng = LandSetup("plains", "plains", 8805, "b3_prairie");
        TapAll(eng, "plains");
        int w0 = eng.State.Players[0].Mana.White, r0 = eng.State.Players[0].Mana.Red;
        Activate(eng, One(eng, "b3_prairie"));
        if (eng.Pending is AbilityManaPaymentRequest ap)
        {
            int wi = ap.Options.Select((o, i) => (o, i)).First(x => x.o.ByRule || x.o.HybridAs.IsDefaultOrEmpty || x.o.HybridAs[0] == "W").i;
            LeaveForced.Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(ap.RequestId, 0, wi)));
        }
        var mc = (ManaChoiceRequest)eng.Pending!;
        Assert.Equal(3, mc.Combinations!.Value.Length, "three fixed combinations");
        LeaveForced.Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, 0)));
        Assert.Equal(w0 - 1, eng.State.Players[0].Mana.White, "{R/W} paid with W");
        Assert.Equal(r0 + 2, eng.State.Players[0].Mana.Red, "{R}{R} added");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 5. load gates (F1, O-45)
    [MtgTest]
    public static void Test_B3_ManaSymbols_NamedAtLoad()
    {
        string Reason(string ver, string cost)
            => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + Creature("b3_sym", cost, "\"Dwarf\"") + "]}").All.Single().UnsupportedReason ?? "";
        Assert.True(Reason("0.26", "{1}{R/W}").Contains("0.27"), "hybrid at 0.26 is named (needs 0.27): " + Reason("0.26", "{1}{R/W}"));
        Assert.True(Reason("0.27", "{1}{R/P}").Contains("Phyrexian"), "Phyrexian is named (O-45): " + Reason("0.27", "{1}{R/P}"));
        Assert.Equal("", Reason("0.27", "{1}{R/W}"), "hybrid at 0.27 loads");
    }
}
