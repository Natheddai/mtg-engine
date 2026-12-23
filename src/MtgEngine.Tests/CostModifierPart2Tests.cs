using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Cost modifiers part 2 (0.3.22, schema v0.17, ruling 11dcff7, walkthrough 2026-11-28-cost-modifiers §1/§6): counted amounts
/// (`per`, `totalManaValue`) locked in with the total (601.2f), modifiers of activated abilities (602.2b) with `keywordAbility` (702.6)
/// and `targeting` (target chosen before the price, 601.2c then 601.2f), the ability-level self modifier (W4), and the affordability
/// of a targeted ability per target. Card readings are the ruling's (W1, the compiler's oracle-cards-20261127). The printed cards'
/// other abilities that are not implemented (Embercleave's enters-attach trigger, The Lonely Mountain's token) are left out of the
/// mechanics cards and pinned as named rejections in Test_CM2_PrintedCards.</summary>
public static class CostModifierPart2Tests
{
    // ---------------------------------------------------------------- cards
    private static string Card(string id, string cost, string types, string rest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\"" + (cost == "" ? "" : ",\"manaCost\":\"" + cost + "\"") + ",\"types\":[" + types + "]" + rest + "}";
    private const string Attackers = """{"of":"permanent","types":["Creature"],"controller":"you","attacking":true}""";
    private const string SelfPerAttacker = ""","costModifier":{"direction":"reduce","amount":{"mana":"{1}","per":""" + Attackers + "}}";
    private const string SelfDragonMv = ""","costModifier":{"direction":"reduce","amount":{"totalManaValue":{"of":"permanent","subtypes":["Dragon"],"controller":"you"}}}""";
    private const string EquipKw = """{"kind":"keyword","keyword":"equip","costs":[{"cost":"mana","amount":"{N}"}]}""";
    private const string DrawYou = """{"node":"draw","count":1,"target":{"of":"player","controller":"you"}}""";

    // Embercleave: "Flash. This spell costs {1} less to cast for each attacking creature you control. ... Equip {3}" (its enters
    // trigger and equipped-creature statics are left out here; see the printed-card test).
    internal static readonly string Embercleave = Card("embercleave", "{4}{R}{R}", "\"Artifact\"",
        ",\"subtypes\":[\"Equipment\"],\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"R\"],\"keywords\":[\"flash\"]" + SelfPerAttacker
        + ",\"abilities\":[" + EquipKw.Replace("{N}", "{3}") + "]");
    // Earthquake Dragon: "This spell costs {X} less to cast, where X is the total mana value of Dragons you control."
    internal static readonly string EarthquakeDragon = Card("earthquake_dragon", "{14}{G}", "\"Creature\"",
        ",\"subtypes\":[\"Elemental\",\"Dragon\"],\"colorIdentity\":[\"G\"],\"power\":10,\"toughness\":10,\"keywords\":[\"flying\",\"trample\"]" + SelfDragonMv);
    // Dwarven Mauler: "Equip abilities you activate that target this creature cost {2} less to activate."
    internal static readonly string DwarvenMauler = Card("dwarven_mauler", "{2}{R}", "\"Creature\"",
        ",\"subtypes\":[\"Dwarf\",\"Berserker\"],\"colorIdentity\":[\"R\"],\"power\":3,\"toughness\":3,\"abilities\":["
        + """{"kind":"costModifier","appliesTo":"activated","direction":"reduce","amount":{"mana":"{2}"},"affected":{"of":"permanent","controller":"you"},"keywordAbility":"equip","targeting":{"self":true}}""" + "]");
    // The Lonely Mountain (the counted ability's cost; a draw stands in for the token, which activated abilities can't create yet).
    internal static readonly string LonelyMountain = Card("the_lonely_mountain", "", "\"Land\"", ",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"R\"],\"abilities\":["
        + """{"kind":"activated","costs":[{"cost":"mana","amount":"{4}{R}"},{"cost":"tap"}],"effects":[""" + DrawYou + "],"
        + "\"costModifier\":" + """{"direction":"reduce","amount":{"mana":"{1}","per":{"of":"permanent","controller":"you","subtypes":["Equipment"]}}}}""" + "]");

    // Test cards.
    private static string Bear(string id, string cost, string subtypes = "\"Bear\"") => Card(id, cost, "\"Creature\"", ",\"subtypes\":[" + subtypes + "],\"power\":2,\"toughness\":2");
    private static string Equipment(string id, string equip) => Card(id, "{1}", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"],\"abilities\":[" + EquipKw.Replace("{N}", equip) + "]");
    // A non-equip way to attach: an activated attach ability that isn't the equip keyword (not 702.6).
    private static readonly string Hook = Card("t_hook", "{1}", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"],\"abilities\":["
        + """{"kind":"activated","costs":[{"cost":"mana","amount":"{1}"}],"timing":"sorcery","effects":[{"node":"attach","attachment":{"self":true},"to":{"mode":"target","of":"permanent","types":["Creature"],"controller":"you"}}]}""" + "]");
    // A {W} spell with the same counted reduction (a reduction bigger than the generic part).
    private static readonly string WCleave = Card("t_wcleave", "{W}", "\"Sorcery\"", SelfPerAttacker.Replace(",\"attacking\":true", "") + ",\"spell\":{\"targets\":\"none\",\"effects\":[" + DrawYou + "]}");
    // The fuzz pool's counted spell: {3}{W}, {1} less per creature you control.
    private static readonly string Rally = Card("t_rally", "{3}{W}", "\"Sorcery\"", SelfPerAttacker.Replace(",\"attacking\":true", "") + ",\"spell\":{\"targets\":\"none\",\"effects\":[" + DrawYou + "]}");
    // The Dragon count with a cost Plateau can pay (the lock-in case pays it).
    private static readonly string QuakeW = Card("t_quakew", "{5}{W}", "\"Creature\"", ",\"subtypes\":[\"Dragon\"],\"power\":5,\"toughness\":5" + SelfDragonMv);

    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.17\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch, CostModifierTests.Thief)).All) merged[d.Id] = d;
        var mine = new[] { Embercleave, EarthquakeDragon, DwarvenMauler, LonelyMountain, Hook, WCleave, QuakeW, Rally,
            Bear("t_bear", "{1}{W}"), Bear("t_dragon3", "{2}{R}", "\"Dragon\""), Bear("t_dragon5", "{4}{R}", "\"Dragon\""),
            Equipment("t_sword", "{1}"), Equipment("t_greatsword", "{3}") };
        foreach (var d in DslLoader.LoadFromJson(Doc(mine)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau ({T}: add {R} or {W})
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(int players, ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[] later, params string[] p0Spells)
        => CostModifierTests.SetupWith(Db(), players, seed, boards, later, p0Spells);
    /// <summary>The same with Mountains (red mana) as the lands.</summary>
    private static GameEngine SetupRed(int players, ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[] later, params string[] p0Spells)
        => CostModifierTests.SetupWith(Db(), "mountain", players, seed, boards, later, p0Spells);
    private static ManaCost M(string s) => ManaCost.Parse(s);
    private static void Spell(string want, GameEngine eng, int caster, string def, string why)
        => Assert.Equal(M(want), Costs.SpellTotal(eng.State, eng.Cards, caster, eng.Cards.Get(def), ImmutableArray<Target>.Empty), $"{def} cast by p{caster}: {why}");
    private static ManaCost Ability(GameEngine eng, int player, int sourceId, int? target = null)
    {
        var def = eng.Cards.Get(eng.State.Objects[sourceId].DefinitionId);
        var t = target is int ti ? ImmutableArray.Create(new Target(TargetType.Permanent, ti)) : ImmutableArray<Target>.Empty;
        return Costs.AbilityTotal(eng.State, eng.Cards, player, sourceId, def.Activated![0], t);
    }
    private static int[] Mine(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();

    /// <summary>Declare the given creatures of player <paramref name="p"/> as attackers against <paramref name="defender"/> in the next
    /// combat of p's (passing to it), then pass to p's priority in the declare attackers step (if any attacker was declared).</summary>
    private static void Attack(GameEngine eng, int p, int defender, IEnumerable<int> attackers)
    {
        var dar = TestHelpers.SetupAttack(eng, p);
        var a = attackers.Select(id => new AttackAssignment(id, defender)).ToImmutableArray();
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, p, a)));
        if (a.IsEmpty) return;
        TestHelpers.AutoHandleNonPriority(eng);
        Assert.True(eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == p && eng.State.Step == TurnStep.DeclareAttackers, "priority in the declare attackers step");
    }

    // ---------------------------------------------------------------- counted spell reductions
    /// <summary>Embercleave in its controller's combat with 0, 2 and 7 attackers ({R}{R} is the floor: generic only, 118.7a), then a
    /// real cast with 2 attackers paying the request's total.</summary>
    [MtgTest]
    public static void Test_CM2_Embercleave_Attackers_0_2_7()
    {
        var bears = Enumerable.Repeat("t_bear", 7).ToArray();
        var eng = SetupRed(2, 7201, new[] { (0, bears) }, Array.Empty<(int, string)>(), "embercleave");
        var mine = Mine(eng, 0, "t_bear");
        Assert.Equal(7, mine.Length, "setup: seven bears");
        Spell("{4}{R}{R}", eng, 0, "embercleave", "main phase, no combat");
        Attack(eng, 0, 1, Array.Empty<int>());
        Spell("{4}{R}{R}", eng, 0, "embercleave", "0 attackers declared");
        TestHelpers.FinishCombat(eng);
        Attack(eng, 0, 1, mine.Take(2));
        Spell("{2}{R}{R}", eng, 0, "embercleave", "2 attacking creatures");
        // Cast it for real now (flash): the request carries the counted total, the pool pays exactly that.
        TestHelpers.DrawUntilHas(eng, 0, "embercleave");
        TestHelpers.TapAllLands(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(eng.State.Players[0].Mana.Total >= 4, "setup: four mana in combat");
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "embercleave"))));
        var mr = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(M("{2}{R}{R}"), mr.Cost, "the payment request: {4}{R}{R} - 2 (601.2f)");
        int before = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
        Assert.Equal(before - 4, eng.State.Players[0].Mana.Total, "paid {2}{R}{R}");
        TestHelpers.FinishCombat(eng);
        Attack(eng, 0, 1, mine);
        Spell("{R}{R}", eng, 0, "embercleave", "7 attackers: generic floors at {0} (118.7a, 601.2f)");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Official Embercleave ruling (level 2): only attacking creatures you control count, so outside your combat (here the
    /// opponent's attack) it costs full price.</summary>
    [MtgTest]
    public static void Test_CM2_Embercleave_OutsideYourCombat_FullPrice()
    {
        var eng = Setup(2, 7202, new[] { (1, new[] { "t_bear", "t_bear" }), (0, new[] { "t_bear" }) }, Array.Empty<(int, string)>(), "embercleave");
        Attack(eng, 1, 0, Mine(eng, 1, "t_bear"));
        Spell("{4}{R}{R}", eng, 0, "embercleave", "p1's two attackers are not p0's");
        Spell("{2}{R}{R}", eng, 1, "embercleave", "for p1 they count");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Earthquake Dragon: X = the total mana value of Dragons you control (202.3), a generic reduction with the floor; the
    /// opponent's Dragons don't count. A counted reduction bigger than the generic part leaves the coloured part ({W} stays {W}).</summary>
    [MtgTest]
    public static void Test_CM2_TotalManaValue_AndColouredPartStays()
    {
        var eng = Setup(2, 7203, new[] { (0, new[] { "t_dragon3", "t_dragon5" }), (1, new[] { "t_dragon5" }), (0, new[] { "t_bear", "t_bear" }) },
            Array.Empty<(int, string)>(), "earthquake_dragon", "t_wcleave");
        Spell("{6}{G}", eng, 0, "earthquake_dragon", "{14}{G} - (3 + 5)");
        Spell("{9}{G}", eng, 1, "earthquake_dragon", "p1 controls one Dragon (MV 5)");
        Spell("{W}", eng, 0, "t_wcleave", "4 creatures, {1} each, on a {W} spell: the coloured part stays (118.7a)");
        CostModifierTests.Finish(eng);
    }

    /// <summary>601.2f: the count is taken when the total is locked in. p0 controls p2's Dragon (c_thief, layer 2); p2 leaves while
    /// p0's payment request is pending, so the Dragon leaves the game (800.4a): a fresh total no longer counts it, the payment still
    /// uses the locked one.</summary>
    [MtgTest]
    public static void Test_CM2_CountChangesAfterLockIn_PaidUnchanged()
    {
        var eng = Setup(3, 7204, new[] { (2, new[] { "t_dragon3" }), (0, new[] { "c_thief" }) }, Array.Empty<(int, string)>(), "t_quakew");
        int dragon = Mine(eng, 0, "t_dragon3").Single();
        Assert.Equal(2, eng.State.Objects[dragon].OwnerIndex, "setup: p0 controls p2's Dragon");
        TestHelpers.DrawUntilHas(eng, 0, "t_quakew");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.True(eng.State.Players[0].Mana.Total >= 3, "setup: three mana");
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "t_quakew"))));
        var mr = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(M("{2}{W}"), mr.Cost, "{5}{W} - 3, counted at lock-in");
        eng.LeavePlayer(2);
        Assert.False(eng.State.Objects.ContainsKey(dragon) && eng.State.Battlefield.Contains(dragon), "the Dragon left with its owner (800.4a)");
        Spell("{5}{W}", eng, 0, "t_quakew", "a fresh total counts no Dragon");
        var again = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(mr.Cost, again.Cost, "the re-raised request keeps the locked total");
        int before = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(again.RequestId, 0, null)));
        Assert.Equal(before - 3, eng.State.Players[0].Mana.Total, "paid the locked {2}{W}");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_CM2_Ablation_NoLockIn_Fails()
        => CostModifierTests.Ablated(Costs.Ablation.NoLockIn, Test_CM2_CountChangesAfterLockIn_PaidUnchanged, "NoLockIn");

    // ---------------------------------------------------------------- activated abilities (602.2b)
    private static GameEngine MaulerGame(ulong seed, params (int P, string Id)[] later)
        => SetupRed(2, seed, new[] { (0, new[] { "dwarven_mauler", "t_bear" }), (0, new[] { "t_sword", "t_greatsword" }), (0, new[] { "t_hook" }) }, later);

    /// <summary>Dwarven Mauler: equip abilities aimed at it cost {2} less (generic only: Equip {1} costs {0}); aimed at another creature,
    /// or a non-equip attach ability aimed at it, full price.</summary>
    [MtgTest]
    public static void Test_CM2_DwarvenMauler_TargetFilter()
    {
        var eng = MaulerGame(7205);
        int mauler = Mine(eng, 0, "dwarven_mauler").Single(), bear = Mine(eng, 0, "t_bear").Single();
        int sword = Mine(eng, 0, "t_sword").Single(), great = Mine(eng, 0, "t_greatsword").Single(), hook = Mine(eng, 0, "t_hook").Single();
        Assert.Equal(ManaCost.Zero, Ability(eng, 0, sword, mauler), "Equip {1} at Mauler: {1} - {2} floors at {0}");
        Assert.Equal(M("{1}"), Ability(eng, 0, great, mauler), "Equip {3} at Mauler");
        TargetFilterHolds(eng, sword, great, bear);
        Assert.Equal(M("{1}"), Ability(eng, 0, hook, mauler), "a non-equip attach ability (not 702.6) isn't an equip ability");
        CostModifierTests.Finish(eng);
    }
    private static void TargetFilterHolds(GameEngine eng, int sword, int great, int bear)
    {
        Assert.Equal(M("{1}"), Ability(eng, 0, sword, bear), "Equip {1} at another creature: full price");
        Assert.Equal(M("{3}"), Ability(eng, 0, great, bear), "Equip {3} at another creature: full price");
    }

    [MtgTest]
    public static void Test_CM2_Ablation_NoTargetFilter_Fails()
        => CostModifierTests.Ablated(Costs.Ablation.NoTargetFilter, () =>
        {
            var eng = MaulerGame(7205);
            TargetFilterHolds(eng, Mine(eng, 0, "t_sword").Single(), Mine(eng, 0, "t_greatsword").Single(), Mine(eng, 0, "t_bear").Single());
        }, "NoTargetFilter");

    /// <summary>601.2c then 601.2f (602.2b): with 2 mana, Equip {3} is offered, Mauler is an offered target (the bear, {3}, only if an
    /// untapped land tops up the pool: 0.3.34), and the activation pays {1}. Before 0.3.22 the offer priced the ability with no target and refused it.</summary>
    [MtgTest]
    public static void Test_CM2_TargetBeforePrice_TwoMana_EquipThreeOffered()
    {
        var eng = MaulerGame(7206);
        int mauler = Mine(eng, 0, "dwarven_mauler").Single(), great = Mine(eng, 0, "t_greatsword").Single();
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1);
        foreach (var land in eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "mountain" && eng.State.Objects[x].ControllerIndex == 0
                     && !eng.State.Objects[x].Tapped).Take(2).ToArray())
            TestHelpers.TapForMana(eng, 0, land);
        Assert.Equal(2, eng.State.Players[0].Mana.Total, "setup: exactly two mana");
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(pr.Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == great), "Equip {3} is offered with 2 mana (some target makes it payable)");
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, great, 0)));
        var tr = (AbilityTargetsRequest)eng.Pending!;
        // 0.3.34 (ruling 84d2701, D68): a target is offered when the pool plus the untapped {T}-only sources pay it (601.2c, 601.2g).
        int bear = Mine(eng, 0, "t_bear").Single();
        bool landLeft = eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId == "mountain" && eng.State.Objects[x].ControllerIndex == 0 && !eng.State.Objects[x].Tapped);
        Assert.True(tr.Options.Any(o => o.Id == mauler), "Mauler is offered (pool pays {1})");
        Assert.True(tr.Options.Any(o => o.Id == bear), "O-50 (601.2c): the bear ({3}) is offered, a legal target");
        if (!landLeft)
        {
            var refused = eng.SubmitDecision(new AbilityTargetsResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear))));
            Assert.False(refused.Ok, "the bear's {3} is refused at its choice when no untapped land tops up the pool");
        }
        LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, mauler)))));
        if (eng.Pending is AbilityManaPaymentRequest mp)
        {
            Assert.Equal(M("{1}"), mp.Cost, "the locked total");
            LeaveForced.Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(mp.RequestId, 0, 0)));
        }
        Assert.Equal(1, eng.State.Players[0].Mana.Total, "paid {1}");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(mauler, EffectHooks.HostOf(eng.State.Objects[great], eng.State)?.Id, "the greatsword is attached to Mauler");
        CostModifierTests.Finish(eng);
    }

    /// <summary>W4: The Lonely Mountain's own modifier: {1} less for each Equipment you control, generic only. Three Equipment: {1}{R};
    /// then a real activation pays that.</summary>
    [MtgTest]
    public static void Test_CM2_LonelyMountain_AbilitySelfCounted()
    {
        var eng = MaulerGame(7207, (0, "the_lonely_mountain"));
        TestHelpers.DrawUntilHas(eng, 0, "the_lonely_mountain");
        int t1 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t1 && e.State.Step == TurnStep.Main1); // a land drop left
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "the_lonely_mountain"));
        int mtn = Mine(eng, 0, "the_lonely_mountain").Single();
        Assert.Equal(M("{1}{R}"), Ability(eng, 0, mtn), "{4}{R} - 3 Equipment");
        TestHelpers.TapAllLands(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        int hand = eng.State.Players[0].Hand.Length, pool = eng.State.Players[0].Mana.Total;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, mtn, 0)));
        if (eng.Pending is AbilityManaPaymentRequest mp) LeaveForced.Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(mp.RequestId, 0, 0)));
        Assert.Equal(pool - 2, eng.State.Players[0].Mana.Total, "paid {1}{R}");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "drew a card");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- loader, checker, oracle
    private static string T(string extra, string cost = "{1}", string type = "Artifact")
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]" + extra + "}";
    private static string Mod(string body) => ",\"abilities\":[{\"kind\":\"costModifier\",\"direction\":\"reduce\"," + body + "}]";

    [MtgTest]
    public static void Test_CM2_Loader_ShapesAndRejections()
    {
        foreach (var c in new[] { Embercleave, EarthquakeDragon, DwarvenMauler, LonelyMountain, Hook, WCleave })
        {
            var d = DslLoader.LoadFromJson(Doc(c)).All.First();
            Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason);
            CostModifierTests.OracleAgrees(c, "0.17", d);
        }
        var em = DslLoader.LoadFromJson(Doc(Embercleave)).Get("embercleave");
        Assert.True(em.SelfCostModifier!.Per!.Attacking == true && em.SelfCostModifier.Amount == M("{1}"), "Embercleave: {1} per attacking creature");
        Assert.Equal("equip", em.Activated![0].Keyword, "the equip expansion is marked as equip (702.6)");
        Assert.Null(DslLoader.LoadFromJson(Doc(Hook)).Get("t_hook").Activated![0].Keyword, "a hand-written attach ability is not equip");
        var ma = DslLoader.LoadFromJson(Doc(DwarvenMauler)).Get("dwarven_mauler").CostModifiers!.Single();
        Assert.Equal("activated|equip|True", $"{ma.AppliesTo}|{ma.Keyword}|{ma.Targets!.Self}", "Mauler's record");
        // I13: none of the new words in a v0.16 file.
        CostModifierTests.Rejected(DwarvenMauler.Replace("\"id\":\"dwarven_mauler\"", "\"id\":\"t\""), RejectionCauses.Structure, "keywordAbility");
        CostModifierTests.Rejected(T(",\"colors\":[\"G\"]"), RejectionCauses.Structure, "colors");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\",\"per\":" + Attackers + "},\"affected\":{\"of\":\"spell\"}")), RejectionCauses.Vocabulary, "attacking");
        // v0.17 rules.
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\",\"totalManaValue\":{\"of\":\"permanent\"}},\"affected\":{\"of\":\"spell\"}")), RejectionCauses.Parameter, "totalManaValue", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\",\"per\":{\"of\":\"permanent\",\"state\":[\"tapped\"]}},\"affected\":{\"of\":\"spell\"}")), RejectionCauses.Unimplemented, "'state' not implemented", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\",\"per\":{\"of\":\"player\"}},\"affected\":{\"of\":\"spell\"}")), RejectionCauses.Unimplemented, "permanents", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"spell\"},\"keywordAbility\":\"equip\"")), RejectionCauses.Constraint, "costModifierKeywordActivatedOnly", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"activated\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"spell\"}")), RejectionCauses.Constraint, "costModifierActivatedAffectsPermanents", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"activated\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"permanent\"},\"keywordAbility\":\"reconfigure\"")), RejectionCauses.Vocabulary, "keywordAbility", "0.17");
        CostModifierTests.Rejected(T(Mod("\"appliesTo\":\"spell\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"spell\"},\"targeting\":{\"of\":\"permanent\",\"state\":[\"tapped\"]}")), RejectionCauses.Position, "state", "0.17");
        // Excalibur's "historic" (700.6: artifact or Legendary or Saga) has no v0.17 selector: the nearest shapes are refused.
        CostModifierTests.Rejected(T(",\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"totalManaValue\":{\"of\":\"permanent\",\"controller\":\"you\",\"anyTypes\":[\"Artifact\"]}}}"), RejectionCauses.Position, "anyTypes", "0.17");
        CostModifierTests.Rejected(T(",\"costModifier\":{\"direction\":\"reduce\",\"amount\":{\"totalManaValue\":{\"of\":\"permanent\",\"controller\":\"you\",\"anySupertypes\":[\"Legendary\"]}}}"), RejectionCauses.Vocabulary, "anySupertypes", "0.17");
        using var man = JsonDocument.Parse(DslCapabilities.ToJson());
        // 0.3.57 (E9a row 7): the one entry was Excalibur's "historic", a legal selector from v0.40: the list is empty and the card loads.
        Assert.Equal(0, man.RootElement.GetProperty("v06").GetProperty("costModifier").GetProperty("notExpressible").GetArrayLength(), "notExpressible");
        var ex = DslLoader.LoadFromJson(System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-excalibur.json"))).All.First();
        Assert.True(ex.Supported, ex.Id + ": " + ex.UnsupportedReason);
        // The colour indicator's own rules.
        CostModifierTests.Rejected(T(",\"colors\":[]"), RejectionCauses.Parameter, "colors", "0.17");
        CostModifierTests.Rejected(T(",\"colors\":[\"G\",\"G\"]"), RejectionCauses.Parameter, "twice", "0.17");
        CostModifierTests.Rejected(T(",\"colors\":[\"C\"]"), RejectionCauses.Vocabulary, "colors", "0.17");
    }

    /// <summary>The published checker's smoke stage on the part-2 cards (it stocks the engine's totals).</summary>
    [MtgTest]
    public static void Test_CM2_Checker_CardsPass()
    {
        foreach (var json in new[] { Embercleave, EarthquakeDragon, DwarvenMauler, LonelyMountain })
        {
            using var doc = JsonDocument.Parse(CheckCard.RunJson(Doc(json)));
            var r = doc.RootElement.GetProperty("results")[0];
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        }
    }

    /// <summary>The printed cards with their other abilities: what stays unsupported, by name (no silent partial card).</summary>
    [MtgTest]
    public static void Test_CM2_PrintedCards()
    {
        string trig = ",{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}]}]";
        var em = DslLoader.LoadFromJson(Doc(Embercleave.Replace("{3}\"}]}]", "{3}\"}]}" + trig))).Get("embercleave");
        Assert.False(em.Supported, "Embercleave with its enters-attach trigger");
        Assert.Contains(em.UnsupportedReason ?? "", "'attach' not implemented in a triggered");
        string token = LonelyMountain.Replace(DrawYou, "{\"node\":\"createToken\",\"name\":\"Dwarf\",\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"],\"power\":2,\"toughness\":2,\"colors\":[\"R\"],\"target\":{\"of\":\"player\",\"controller\":\"you\"}}");
        var lm = DslLoader.LoadFromJson(Doc(token)).Get("the_lonely_mountain");
        Assert.False(lm.Supported, "The Lonely Mountain with its token");
        Assert.Contains(lm.UnsupportedReason ?? "", "createToken");
    }

    // ---------------------------------------------------------------- printed colours (ruling 11dcff7 P1)
    private static string Gr(string id, string cost, string identity, string rest = "")
        => Card(id, cost, "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2,\"colorIdentity\":[" + identity + "]" + rest);

    /// <summary>202.2a/b, 204, 903.4: colour comes from the mana cost or the colour indicator, never from colour identity.</summary>
    [MtgTest]
    public static void Test_P1_PrintedColours()
    {
        var db = DslLoader.LoadFromJson(Doc(
            Gr("p_rg", "{1}{G}", "\"G\",\"R\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{R}\"}],\"effects\":[" + DrawYou + "]}]"),
            Card("p_ind", "", "\"Land\"", ",\"colors\":[\"G\"],\"colorIdentity\":[\"G\"]"),
            Card("p_ind2", "{2}", "\"Artifact\"", ",\"colors\":[\"U\",\"W\"],\"colorIdentity\":[\"U\",\"W\"]"),
            Card("p_forest", "", "\"Land\"", ",\"supertypes\":[\"Basic\"],\"subtypes\":[\"Forest\"],\"colorIdentity\":[\"G\"]"))).All.ToDictionary(d => d.Id);
        Assert.Equal("G", string.Join(",", db["p_rg"].Colors!), "a mono-green card with an {R} activation cost is green only");
        Assert.Equal("G,R", string.Join(",", db["p_rg"].ColorIdentity!), "its identity is G and R (903.4)");
        Assert.Equal("G", string.Join(",", db["p_ind"].Colors!), "no mana cost, a green indicator (Dryad Arbor's shape): green");
        Assert.Equal("W,U", string.Join(",", db["p_ind2"].Colors!), "an indicator wins over the mana cost, WUBRG order");
        Assert.Equal(0, db["p_forest"].Colors!.Count, "a Forest is colourless (202.2b)");
        Assert.Equal(0, TestHelpers.Cards().Get("forest").Colors!.Count, "the engine's own Forest too");
        // Spell and permanent paths read one function.
        Assert.Equal("G", string.Join(",", Costs.SpellView(db["p_rg"], 0).Colors!), "the spell view's colours are the card's printed colours");
    }

    [MtgTest]
    public static void Test_P1_Ablation_ColorsFromIdentity_Fails()
    {
        bool threw = false;
        DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.ColorsFromIdentity;
        try { Test_P1_PrintedColours(); } catch (Exception ex) { threw = true; Console.WriteLine($"  ablation ColorsFromIdentity: {ex.Message.Split('\n')[0]}"); }
        finally { DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.None; }
        Assert.True(threw, "colours read from colorIdentity should fail the printed-colour test");
    }

    /// <summary>P2 (ruling 11dcff7): the runner's static guard watches Costs' ablation (and the other static ones).</summary>
    [MtgTest]
    public static void Test_P2_StaticGuard_WatchesCostsAblation()
    {
        var w = StaticGuard.Watched.ToList();
        Assert.True(w.Contains("Costs.TestAblation") && w.Contains("DslLoader.TestDLoaderAblation") && w.Contains("TestHelpers.AutoAnswerSearch"), string.Join(", ", w));
        Costs.TestAblation = Costs.Ablation.NoFloor;
        bool threw = false;
        try { StaticGuard.AssertReset(); } catch (InvalidOperationException) { threw = true; }
        Assert.True(threw && Costs.TestAblation == Costs.Ablation.None, "a left ablation fails the test and is reset");
    }

    /// <summary>On the battlefield: layer 5 starts from the printed colours (a Forest isn't green; a "green permanents" selector
    /// doesn't match it, read through the characteristics view, I21); changeColors still overrides; the commander identity is
    /// still colour identity.</summary>
    [MtgTest]
    public static void Test_P1_PermanentColours_Layer5_AndIdentity()
    {
        var eng = TestHelpers.New2P(7210);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        int ap = eng.State.ActivePlayer;
        int forest = eng.State.Battlefield.Concat(eng.State.Players[ap].Hand).First(id => eng.State.Objects[id].DefinitionId == "forest");
        if (!eng.State.Battlefield.Contains(forest))
        {
            TestHelpers.PlayLand(eng, ap, forest);
            forest = eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == "forest"); // a new object (400.7)
        }
        var fo = eng.State.Objects[forest];
        var cols = EffectHooks.EffectiveColors(fo, eng.State, eng.Cards);
        Assert.Equal(0, cols.Count, "a Forest on the battlefield has no colour");
        using (var d = JsonDocument.Parse("{\"of\":\"permanent\",\"colors\":[\"G\"]}"))
            Assert.False(Selectors.Matches(Selectors.Parse(d.RootElement), new Candidate(CandidateKind.Permanent, forest, new CharView(0, new[] { "Land" }, Colors: cols)), new SelectorContext(-1, 0)),
                "a green-permanents selector doesn't match the Forest");
        var gd = TestHelpers.Cards().Get("grizzly");
        Assert.Equal("G", string.Join(",", gd.Colors!), "Grizzly Bears ({1}{G}) is green");
        CostModifierTests.Finish(eng);
    }
}
