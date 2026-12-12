using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Computed amounts (0.3.25, schema v0.18, ruling 9571415, DECISIONS D57): an effect amount read when the effect is applied —
/// a count of a selector (`count`, `times` each), the greatest or the total of a stat among a selector (`greatest`, `total`), or a stat
/// of the source or the target (`statOf`). CR 608.2h: "the answer is determined only once, when the effect is applied"; a specific
/// object's current information if it's still in the expected public zone, otherwise its last known information. CR 107.1b: a
/// negative result is 0. The cards here are test cards modelled on the deck cards the ruling names (Dáin's Dwarf count, Swords to
/// Plowshares' "its power"); the printed cards need vocabulary this slice doesn't add ("its controller gains", triggered targets).</summary>
public static class ComputedAmountTests
{
    // ---------------------------------------------------------------- cards
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string EachOpp = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}";
    private const string TgtCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string MyDwarves = "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dwarf\"]}";
    private const string AllDwarves = "{\"of\":\"permanent\",\"subtypes\":[\"Dwarf\"]}";
    private const string MyCreatures = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    private const string MyAttackers = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"attacking\":true}";
    private static string Count(string of, int times = 1) => "{\"kind\":\"count\",\"of\":" + of + (times == 1 ? "" : ",\"times\":" + times) + "}";
    private static string Stat(string kind, string stat, string of) => "{\"kind\":\"" + kind + "\",\"stat\":\"" + stat + "\",\"of\":" + of + "}";
    private static string StatOf(string stat, string of) => "{\"kind\":\"statOf\",\"stat\":\"" + stat + "\",\"of\":\"" + of + "\"}";
    private static string Dmg(string amount, string target = EachOpp) => "{\"node\":\"damage\",\"amount\":" + amount + ",\"target\":" + target + "}";
    private static string Gain(string amount) => "{\"node\":\"gainLife\",\"amount\":" + amount + ",\"target\":" + You + "}";
    private static string Trig(string on, string effect) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":{\"self\":true}},\"effects\":[" + effect + "]}";
    private static string Act(string costs, params string[] effects) => "{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[" + string.Join(",", effects) + "]}";
    private const string Pay1 = "{\"cost\":\"mana\",\"amount\":\"{1}\"}";
    private const string SacSelf = "{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}";
    private static string Creature(string id, string subtypes, int p, int t, string abilities = "", string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + extra + (abilities == "" ? "" : ",\"abilities\":[" + abilities + "]") + "}";
    private static string Spell(string id, string type, string targets, string effect, string cost = "{W}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"],"
           + "\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]}}";

    // "Whenever this attacks, it deals damage to each opponent equal to the number of Dwarves you control." (Dáin's count, test card)
    internal static readonly string Dain = Creature("ca_dain", "\"Dwarf\",\"Noble\"", 3, 3, Trig("attacks", Dmg(Count(MyDwarves))), ",\"supertypes\":[\"Legendary\"]");
    // The same with "the number of Dwarves on the battlefield" (the count-taken-once case: another player's Dwarf token arrives mid-resolution).
    private static readonly string DainAll = Creature("ca_dain_all", "\"Dwarf\"", 3, 3, Trig("attacks", Dmg(Count(AllDwarves))));
    private static readonly string Dwarf = Creature("ca_dwarf", "\"Dwarf\"", 1, 1);
    private static readonly string Ogre = Creature("ca_ogre", "\"Ogre\"", 5, 5);
    // "{1}: Target creature gets +X/+0 until end of turn, where X is the number of Dwarves you control. You gain life equal to its power."
    private static readonly string Captain = Creature("ca_captain", "\"Dwarf\"", 1, 1, Act(Pay1,
        "{\"node\":\"pump\",\"power\":" + Count(MyDwarves) + ",\"toughness\":0,\"target\":" + TgtCreature + ",\"duration\":\"untilEndOfTurn\"}", Gain(StatOf("power", "target"))));
    // "Sacrifice this: it deals damage equal to its power to each opponent." (LKI of a source that left as a cost)
    private static readonly string Flinger = Creature("ca_flinger", "\"Giant\"", 4, 4, Act(SacSelf, Dmg(StatOf("power", "source"))));
    // "When this dies, it deals damage equal to its power to each opponent. {1}, Sacrifice this: You gain 1 life." (dies-trigger LKI)
    private static readonly string Martyr = Creature("ca_martyr", "\"Soldier\"", 3, 3, Trig("dies", Dmg(StatOf("power", "source"))) + "," + Act(Pay1 + "," + SacSelf, Gain("1")));
    // "{1}: This gets -3/-0 until end of turn. {1}: You gain life equal to this creature's power." (107.1b)
    private static readonly string Weakling = Creature("ca_weakling", "\"Spirit\"", 1, 4,
        Act(Pay1, "{\"node\":\"pump\",\"power\":-3,\"toughness\":0,\"target\":{\"self\":true},\"duration\":\"untilEndOfTurn\"}") + "," + Act(Pay1, Gain(StatOf("power", "source"))));
    // "{1}: This deals 1 damage to target creature. You gain life equal to that creature's power." (target bounced in response: 608.2b)
    private static readonly string Plower = Creature("ca_plower", "\"Cleric\"", 1, 1, Act(Pay1, Dmg("1", TgtCreature), Gain(StatOf("power", "target"))));
    private static readonly string Unsummon = Spell("ca_unsummon", "Instant", "targetCreature", "{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":" + TgtCreature + "}");
    // "You gain 2 life for each creature you control."
    private static readonly string Feast = Spell("ca_feast", "Sorcery", "none", Gain(Count(MyCreatures, 2)));
    // "Draw cards equal to the greatest power among creatures you control."
    private static readonly string Insight = Spell("ca_insight", "Sorcery", "none", "{\"node\":\"draw\",\"count\":" + Stat("greatest", "power", MyCreatures) + ",\"target\":" + You + "}");
    // "You gain life equal to the total power of attacking creatures you control." (instant, cast in combat)
    private static readonly string Tally = Spell("ca_tally", "Instant", "none", Gain(Stat("total", "power", MyAttackers)));
    // "Create a 1/1 Dwarf token for each Dwarf you control." / "Put X +1/+1 counters on target creature, X = Dwarves you control."
    private static readonly string Muster = "{\"id\":\"ca_muster\",\"oracleId\":\"ca_muster\",\"name\":\"ca_muster\",\"manaCost\":\"{W}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":["
        + "{\"node\":\"createToken\",\"count\":" + Count(MyDwarves) + ",\"name\":\"Dwarf\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"],\"target\":" + You + "}]}}";
    private static readonly string Anoint = Spell("ca_anoint", "Sorcery", "targetCreature", "{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":" + Count(MyDwarves) + ",\"target\":" + TgtCreature + "}");
    // v0.5 (pre-0.6 replacement shape): "If damage would be dealt to you, create a 1/1 Dwarf token instead."
    private const string DwarfMuster = "{\"id\":\"ca_dwarf_muster\",\"oracleId\":\"ca_dwarf_muster\",\"name\":\"ca_dwarf_muster\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],\"power\":2,\"toughness\":2,"
        + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"createToken\",\"amount\":1,"
        + "\"token\":{\"name\":\"Dwarf\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"]}},\"duration\":\"indefinite\"}]}";

    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.18\",\"cards\":[" + string.Join(",", cards) + "]}";
    internal static readonly string[] All = { Dain, DainAll, Dwarf, Ogre, Captain, Flinger, Martyr, Weakling, Plower, Unsummon, Feast, Insight, Tally, Muster, Anoint };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + DwarfMuster + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau ({T}: add {R} or {W})
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(int players, ulong seed, (int P, string[] Perms)[] boards, params string[] p0Spells)
        => CostModifierTests.SetupWith(Db(), players, seed, boards, Array.Empty<(int, string)>(), p0Spells);
    private static int[] Mine(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    /// <summary>An ablation run must fail one of the test's assertions (Assert throws).</summary>
    private static void Fails(Action run, string what)
    {
        try { run(); } catch (Exception) { return; }
        Assert.Fail(what + ": the ablated run passed");
    }

    /// <summary>Declare <paramref name="attackers"/> of player p against <paramref name="defender"/> in p's next combat; then the
    /// attack triggers resolve (the stack and the trigger queue settle).</summary>
    private static void AttackAndResolve(GameEngine eng, int p, int defender, IEnumerable<int> attackers)
    {
        var dar = TestHelpers.SetupAttack(eng, p);
        var a = attackers.Select(id => new AttackAssignment(id, defender)).ToImmutableArray();
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, p, a)));
        TestHelpers.AutoHandleNonPriority(eng);
        TestHelpers.ResolveAll(eng);
    }

    private static void Cast(GameEngine eng, string def, int? target = null)
    {
        TestHelpers.DrawUntilHas(eng, 0, def);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, def), target);
        TestHelpers.ResolveAll(eng);
    }

    private static void ActivateAndResolve(GameEngine eng, int obj, int idx = 0, int? target = null)
    {
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, obj, idx, target), "activate");
        TestHelpers.ResolveAll(eng);
    }

    // ---------------------------------------------------------------- count
    /// <summary>The ruling's scenario: Dáin attacks with three other Dwarves in play, and each opponent takes 4 (Dáin is a Dwarf; 608.2h:
    /// counted as the trigger resolves). Three players, so "each opponent" is two players.</summary>
    [MtgTest]
    public static void Test_CA_Dain_EachOpponentTakesTheDwarfCount()
    {
        var eng = Setup(3, 9111, new[] { (0, new[] { "ca_dain", "ca_dwarf", "ca_dwarf", "ca_dwarf", "ca_ogre" }) });
        Assert.Equal(3, Mine(eng, 0, "ca_dwarf").Length, "setup: three other Dwarves");
        int l1 = Life(eng, 1), l2 = Life(eng, 2);
        AttackAndResolve(eng, 0, 1, Mine(eng, 0, "ca_dain"));
        Assert.Equal(l1 - 4, Life(eng, 1), "608.2h: four Dwarves you control (the Ogre isn't one)");
        Assert.Equal(l2 - 4, Life(eng, 2), "each opponent takes the same count");
        var d = eng.Log.OfType<DamageDealtEvent>().Where(x => x.SourceObjectId == Mine(eng, 0, "ca_dain")[0]).ToList();
        Assert.Equal(2, d.Count, "one damage event per opponent");
        CostModifierTests.Finish(eng);
    }

    /// <summary>608.2h: the count is taken once. Player 1's damage is replaced by a Dwarf token (614, cross-kind instead), so a Dwarf
    /// arrives between the two opponents' damage; player 2 still takes the count read when the instruction began (3, not 4).
    /// Ablation RecountEachRecipient (re-read per recipient) fails it.</summary>
    [MtgTest]
    public static void Test_CA_CountTakenOnce_TokenMidResolution()
    {
        void Run(bool ablate)
        {
            var eng = Setup(3, 9102, new[] { (0, new[] { "ca_dain_all", "ca_dwarf", "ca_dwarf" }), (1, new[] { "ca_dwarf_muster" }) });
            int l1 = Life(eng, 1), l2 = Life(eng, 2);
            if (ablate) Amounts.TestAblation = Amounts.Ablation.RecountEachRecipient;
            try { AttackAndResolve(eng, 0, 2, Mine(eng, 0, "ca_dain_all")); }
            finally { Amounts.TestAblation = Amounts.Ablation.None; }
            Assert.Equal(l1, Life(eng, 1), "player 1's damage became a token");
            Assert.Equal(1, eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken && eng.State.Objects[x].ControllerIndex == 1), "one Dwarf token for player 1");
            Assert.Equal(l2 - 3, Life(eng, 2), "608.2h: three Dwarves when the effect was applied, not four");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation RecountEachRecipient: player 2 takes 4");
    }

    /// <summary>"N life for each": `times`. Two creatures (the Ogre and a Dwarf) and an opponent's creature that doesn't count.</summary>
    [MtgTest]
    public static void Test_CA_Times_TwoLifeForEachCreatureYouControl()
    {
        var eng = Setup(2, 9103, new[] { (0, new[] { "ca_ogre", "ca_dwarf" }), (1, new[] { "ca_ogre" }) }, "ca_feast");
        int l0 = Life(eng, 0);
        Cast(eng, "ca_feast");
        Assert.Equal(l0 + 4, Life(eng, 0), "2 life x 2 creatures you control");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The greatest power among creatures you control (the Ogre's 5, read through layers), and a token count and a counter count.</summary>
    [MtgTest]
    public static void Test_CA_Greatest_Tokens_Counters()
    {
        var eng = Setup(2, 9104, new[] { (0, new[] { "ca_ogre", "ca_dwarf", "ca_dwarf" }) }, "ca_insight", "ca_muster", "ca_anoint");
        TestHelpers.DrawUntilHas(eng, 0, "ca_insight");
        TestHelpers.GoToMainFor(eng, 0);
        int hand = eng.State.Players[0].Hand.Length;
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "ca_insight"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand - 1 + 5, eng.State.Players[0].Hand.Length, "draw 5: the greatest power among creatures you control");
        Cast(eng, "ca_muster");
        Assert.Equal(2, eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken && eng.State.Objects[x].ControllerIndex == 0), "a token for each of the two Dwarves");
        int ogre = Mine(eng, 0, "ca_ogre")[0];
        Cast(eng, "ca_anoint", ogre);
        Assert.Equal(4, eng.State.Objects[ogre].PlusOneCounters, "X = 4 Dwarves you control (two cards, two tokens)");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The total power of attacking creatures you control, cast in the declare attackers step (two of three attack).</summary>
    [MtgTest]
    public static void Test_CA_Total_PowerOfAttackers()
    {
        var eng = Setup(2, 9105, new[] { (0, new[] { "ca_ogre", "ca_dwarf", "ca_flinger" }) }, "ca_tally");
        TestHelpers.DrawUntilHas(eng, 0, "ca_tally");
        var dar = TestHelpers.SetupAttack(eng, 0);
        var a = new[] { Mine(eng, 0, "ca_ogre")[0], Mine(eng, 0, "ca_dwarf")[0] }.Select(id => new AttackAssignment(id, 1)).ToImmutableArray();
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, a)));
        TestHelpers.AutoHandleNonPriority(eng);
        int l0 = Life(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "ca_tally"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(l0 + 6, Life(eng, 0), "5 + 1: the attackers only (the Flinger stayed home)");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- statOf
    /// <summary>+X/+0 (X = Dwarves you control) then "you gain life equal to its power": the second effect reads the target's power now
    /// (608.2h, current information), after the first effect of the same ability has applied: 5 + 2 = 7.</summary>
    [MtgTest]
    public static void Test_CA_PumpX_ThenItsPower_CurrentInformation()
    {
        var eng = Setup(2, 9106, new[] { (0, new[] { "ca_captain", "ca_dwarf", "ca_ogre" }) });
        int ogre = Mine(eng, 0, "ca_ogre")[0], l0 = Life(eng, 0);
        ActivateAndResolve(eng, Mine(eng, 0, "ca_captain")[0], 0, ogre);
        Assert.Equal(7, EffectHooks.FullPower(eng.State.Objects[ogre], eng.State, eng.Cards), "+2/+0: two Dwarves (the Captain and the Dwarf)");
        Assert.Equal(l0 + 7, Life(eng, 0), "its power now: 7");
        CostModifierTests.Finish(eng);
    }

    /// <summary>LKI (608.2h): the source was sacrificed as a cost, so "its power" is its last-known power (4). Ablation NoLastKnown fails it.</summary>
    [MtgTest]
    public static void Test_CA_SourceSacrificed_LastKnownPower()
    {
        void Run(bool ablate)
        {
            var eng = Setup(2, 9107, new[] { (0, new[] { "ca_flinger" }) });
            int l1 = Life(eng, 1), f = Mine(eng, 0, "ca_flinger")[0];
            if (ablate) Amounts.TestAblation = Amounts.Ablation.NoLastKnown;
            try { ActivateAndResolve(eng, f); }
            finally { Amounts.TestAblation = Amounts.Ablation.None; }
            Assert.False(eng.State.Battlefield.Contains(f), "sacrificed");
            Assert.Equal(l1 - 4, Life(eng, 1), "its last-known power");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation NoLastKnown: 0 damage");
    }

    /// <summary>LKI through a dies trigger: the trigger resolves after the creature is in the graveyard; "its power" is 3.</summary>
    [MtgTest]
    public static void Test_CA_DiesTrigger_LastKnownPower()
    {
        var eng = Setup(2, 9108, new[] { (0, new[] { "ca_martyr" }) });
        int l0 = Life(eng, 0), l1 = Life(eng, 1);
        ActivateAndResolve(eng, Mine(eng, 0, "ca_martyr")[0]);
        Assert.Equal(l0 + 1, Life(eng, 0), "the activated ability resolved");
        Assert.Equal(l1 - 3, Life(eng, 1), "the dies trigger dealt its last-known power");
        CostModifierTests.Finish(eng);
    }

    /// <summary>107.1b: power 1 - 3 = -2, so "life equal to its power" is 0: no life-gain event at all. Ablation NoFloor (use -2) fails it.</summary>
    [MtgTest]
    public static void Test_CA_NegativePower_IsZero()
    {
        void Run(bool ablate)
        {
            var eng = Setup(2, 9109, new[] { (0, new[] { "ca_weakling" }) });
            int w = Mine(eng, 0, "ca_weakling")[0];
            ActivateAndResolve(eng, w, 0);
            Assert.Equal(-2, EffectHooks.FullPower(eng.State.Objects[w], eng.State, eng.Cards), "setup: power -2");
            int l0 = Life(eng, 0), changes = eng.Log.OfType<LifeChangedEvent>().Count();
            if (ablate) Amounts.TestAblation = Amounts.Ablation.NoFloor;
            try { ActivateAndResolve(eng, w, 1); }
            finally { Amounts.TestAblation = Amounts.Ablation.None; }
            Assert.Equal(l0, Life(eng, 0), "107.1b: zero");
            Assert.Equal(changes, eng.Log.OfType<LifeChangedEvent>().Count(), "a gain of 0 is no event (119.10)");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation NoFloor: a gain of -2");
    }

    /// <summary>The ruling's LKI example was Swords to Plowshares on a creature bounced in response. 608.2b: a spell or ability whose
    /// every target is illegal doesn't resolve, so nothing happens (no life). Pinned here with an ability shaped like it (one target,
    /// then "life equal to its power"); LKI applies when the target leaves during the resolution (see the sacrificed-source test).</summary>
    [MtgTest]
    public static void Test_CA_TargetBouncedInResponse_Fizzles()
    {
        var eng = Setup(2, 9110, new[] { (0, new[] { "ca_plower", "ca_ogre" }) }, "ca_unsummon");
        TestHelpers.DrawUntilHas(eng, 0, "ca_unsummon");
        TestHelpers.GoToMainFor(eng, 0);
        int ogre = Mine(eng, 0, "ca_ogre")[0], l0 = Life(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, Mine(eng, 0, "ca_plower")[0], 0, ogre), "activate");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "ca_unsummon"), ogre);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(ogre), "the Ogre was bounced");
        Assert.Equal(l0, Life(eng, 0), "608.2b: the ability fizzled, no life");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Fizzle), "a fizzle was logged");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ruling 684f7ce item 5 (deviation: not expressible as a card). The ruling asked for a two-effect spell "exile target
    /// creature, then gain life equal to its power", where the gain reads the last known power because the spell's own earlier
    /// effect moved the target. No v0.18/v0.19 ability can carry it: a spell takes one effect, and no activated or triggered effect
    /// moves a target. This pins the same read below the card layer: the target left (bounced), and `statOf target` reads the
    /// last known power of the object that left (7: printed 5, +2/+0 from the Captain), not the printed card's and not the new
    /// object in hand (400.7). The resolver is the engine's (the LastKnown of the latest logged move of that object id). Ablation
    /// NoLastKnown (0) fails it.</summary>
    [MtgTest]
    public static void Test_CA_TargetLeft_StatOfTargetReadsLastKnown()
    {
        var eng = Setup(2, 9112, new[] { (0, new[] { "ca_captain", "ca_dwarf", "ca_ogre" }) }, "ca_unsummon");
        TestHelpers.DrawUntilHas(eng, 0, "ca_unsummon");
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber >= t0 + 2 && LeaveForced.PriorityFor(e, 0, true)); // untapped lands
        TestHelpers.GoToMainFor(eng, 0);
        int ogre = Mine(eng, 0, "ca_ogre")[0];
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, Mine(eng, 0, "ca_captain")[0], 0, ogre), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(7, EffectHooks.FullPower(eng.State.Objects[ogre], eng.State, eng.Cards), "setup: 7 power");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "ca_unsummon"), ogre);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Objects.ContainsKey(ogre), "the Ogre left: its old object id is gone (400.7)");
        LastKnownInfo? Lki(int id) => eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(e => e.OldObjectId == id)?.LastKnown;
        var power = new ComputedAmount("statOf", null, Stat: "power", Ref: "target");
        int Read() => Amounts.Evaluate(power, new AmountContext(0, Mine(eng, 0, "ca_captain")[0], ogre, null, Lki), eng.State, eng.Cards);
        Assert.Equal(7, Read(), "608.2h: the last known power, pump included");
        Amounts.TestAblation = Amounts.Ablation.NoLastKnown;
        try { Assert.Equal(0, Read(), "ablation NoLastKnown reads 0"); }
        finally { Amounts.TestAblation = Amounts.Ablation.None; }
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- loader, oracle, describe, D57
    private static string T(string effects, string targets = "none")
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}}";
    private static string A(string ability)
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[" + ability + "]}";

    [MtgTest]
    public static void Test_CA_Loader_ShapesVersionsAndRejections()
    {
        foreach (var c in All)
        {
            var d = DslLoader.LoadFromJson(Doc(c)).All.First();
            Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason);
            CostModifierTests.OracleAgrees(c, "0.18", d);
        }
        var dain = DslLoader.LoadFromJson(Doc(Dain)).All.First().Triggers!.Single();
        Assert.Equal("count", dain.Amount!.Kind); Assert.Equal("Dwarf", dain.Amount.Of!.Subtypes!.Single()); Assert.Equal("you", dain.Amount.Of.Controller);
        var cap = DslLoader.LoadFromJson(Doc(Captain)).All.First().Activated![0].Effects;
        Assert.Equal("count", cap[0].PowerAmount!.Kind); Assert.Equal(null, cap[0].ToughnessAmount, "a fixed +0 stays fixed");
        Assert.Equal("target", cap[1].Amount!.Ref);
        void Rej(string card, string cause, string part, string v = "0.18") => CostModifierTests.Rejected(card, cause, part, v);
        string gainCount = Gain(Count(MyCreatures));
        // I13: v0.17 files keep their verdicts; the new kinds and pump's amount object are v0.18 vocabulary.
        Rej(T(gainCount), RejectionCauses.Unimplemented, "amount kind 'count' not implemented", "0.17");
        Rej(T(Gain(StatOf("power", "source"))), RejectionCauses.Unimplemented, "amount kind 'statOf' not implemented", "0.17");
        Rej(T(Gain(Stat("total", "power", MyCreatures))), RejectionCauses.Vocabulary, "amount kind 'total' unknown", "0.17");
        Rej(A(Act(Pay1, "{\"node\":\"pump\",\"power\":" + Count(MyDwarves) + ",\"toughness\":0,\"target\":{\"self\":true}}")), RejectionCauses.Structure, "'power' must be an integer", "0.17");
        // Where a computed amount can't stand yet.
        // (No implemented owner holds a node with a non-computed amount slot yet — preventDamage and enterWithCounters live in replacements;
        // the manifest's computedSlots guard is exercised by the oracle grid below.)
        Rej(T(Gain(StatOf("power", "triggerObject"))), RejectionCauses.Unimplemented, "'of' value 'triggerObject' not implemented");
        Rej(T(Gain(StatOf("power", "target"))), RejectionCauses.Constraint, "needs a targeted effect");
        Rej(A(Trig("attacks", Gain(StatOf("power", "target")))), RejectionCauses.Constraint, "needs a targeted effect");
        Rej(T(Gain(Count("{\"of\":\"player\"}"))), RejectionCauses.Unimplemented, "count of anything but permanents");
        Rej(T(Gain(Count("{\"of\":\"permanent\",\"zone\":\"graveyard\"}"))), RejectionCauses.Unimplemented, "count selector field 'zone'");
        Rej(T(Gain(Stat("greatest", "power", "{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":2}]}"))), RejectionCauses.Unimplemented, "'stats'");
        // A fixed amount object is unchanged (it reduces to an integer), and statOf target with a targeted effect is accepted.
        var fixedObj = DslLoader.LoadFromJson(Doc(T(Gain("{\"kind\":\"fixed\",\"n\":3}")))).All.First();
        Assert.True(fixedObj.Supported && fixedObj.EffectValue == 3 && fixedObj.EffectAmount == null, "fixed stays fixed");
        var self = DslLoader.LoadFromJson(Doc(T(Dmg(StatOf("power", "target"), TgtCreature), targets: "targetCreature"))).All.First();
        Assert.True(self.Supported && self.EffectAmount!.Ref == "target", self.UnsupportedReason ?? "");
    }

    /// <summary>The manifest says where a computed amount stands, and the oracle (a reader of the manifest only) agrees with the loader on
    /// every computed kind in every amount slot of every effect node, in a spell, an activated and a triggered ability, v0.17 and v0.18.</summary>
    [MtgTest]
    public static void Test_CA_Manifest_And_OracleGrid()
    {
        var m = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson()).RootElement.GetProperty("v06").GetProperty("amount");
        Assert.Equal("damage,draw,gainLife,loseLife", string.Join(",", new[] { "damage", "draw", "gainLife", "loseLife" }.Where(n => m.GetProperty("computedSlots").TryGetProperty(n, out _))));
        Assert.Equal("0.18", m.GetProperty("kinds").GetProperty("count").GetProperty("supportedSince").GetString());
        Assert.Equal(string.Join(",", V06Tables.CostCountFields), string.Join(",", m.GetProperty("kinds").GetProperty("count").GetProperty("countFields").EnumerateArray().Select(x => x.GetString())),
            "D57: the count fields are the counted cost amount's");
        var amounts = new[] { Count(MyDwarves), Count(MyDwarves, 3), Stat("greatest", "toughness", MyCreatures), Stat("total", "manaValue", AllDwarves),
            StatOf("power", "source"), StatOf("toughness", "target"), StatOf("manaValue", "triggerObject") };
        int n = 0;
        foreach (var (node, en) in V06Tables.Default.EffectNodes)
            foreach (var (slot, spec) in en.Slots.Where(s => s.Value.Type == "amount"))
                foreach (var a in amounts)
                {
                    string tgt = en.Slots.ContainsKey("target") ? ",\"target\":" + (node is "addCounters" or "pump" ? TgtCreature : You) : "";
                    string eff = "{\"node\":\"" + node + "\",\"" + slot + "\":" + a + tgt + (node == "addCounters" ? ",\"kind\":\"p1p1\"" : "") + (node == "pump" ? ",\"" + (slot == "power" ? "toughness" : "power") + "\":0" : "") + "}";
                    foreach (var card in new[] { T(eff, targets: node == "addCounters" ? "targetCreature" : "none"), A(Act(Pay1, eff)), A(Trig("attacks", eff)) })
                        foreach (var v in new[] { "0.17", "0.18" })
                        {
                            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.Single(x => x.Id == "t");
                            CostModifierTests.OracleAgrees(card, v, d);
                            n++;
                        }
                }
        Assert.True(n > 300, $"grid size {n}");
    }

    [MtgTest]
    public static void Test_CA_Describe()
    {
        var d = DslLoader.LoadFromJson(Doc(Dain)).All.First();
        var text = Describe.Card(d);
        Assert.Contains(text, "ca_dain deals X damage to each opponent. X is the number of Dwarves you control."); // 0.3.39 (D74)
        Assert.Contains(Describe.Card(DslLoader.LoadFromJson(Doc(Feast)).All.First()), "X is two times the number of");
    }

    /// <summary>D57: one count. A counted cost amount (`per`, `totalManaValue`) is read by Amounts (IL), and Costs has no count of its own.</summary>
    [MtgTest]
    public static void Test_D57_CostCountsReadThroughAmounts()
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var amountOf = typeof(Costs).GetMethod("AmountOf", flags)!;
        var refs = InvariantTests.IlReferences(amountOf).ToList();
        Assert.True(refs.Contains(typeof(Amounts).GetMethod("Count", flags)!), "per reads Amounts.Count");
        Assert.True(refs.Contains(typeof(Amounts).GetMethod("TotalManaValue", flags)!), "totalManaValue reads Amounts.TotalManaValue");
        var sel = typeof(Selectors).GetMethod("Matches", BindingFlags.Public | BindingFlags.Static)!;
        var costCounters = typeof(Costs).GetMethods(flags).Where(m => m.Name != "TargetsHold" && m.Name != "AbilityTotal" && m.Name != "SpellTotal" && m.Name != "TargetDependentReduction" /* 0.3.40: SpellTotal's own spell-selector read (Q2) */ && InvariantTests.IlReferences(m).Contains(sel)).Select(m => m.Name).ToList();
        Assert.Equal("", string.Join(",", costCounters), "no other Costs method matches a selector against the battlefield");
        // Behaviour: the cost modifier's count and an effect's count of the same selector agree.
        var eng = Setup(2, 9111, new[] { (0, new[] { "ca_dwarf", "ca_dwarf", "ca_ogre" }) });
        var s = Selectors.Parse(System.Text.Json.JsonDocument.Parse(MyDwarves).RootElement);
        Assert.Equal(2, Amounts.Count(s, -1, 0, eng.State, eng.Cards), "count");
        Assert.Equal(2, Amounts.Evaluate(new ComputedAmount("count", s), new AmountContext(0, -1, null, null, _ => null), eng.State, eng.Cards), "the same through Evaluate");
        Assert.Equal(2, Amounts.TotalManaValue(s, -1, 0, eng.State, eng.Cards), "two {1} Dwarves");
    }
}
