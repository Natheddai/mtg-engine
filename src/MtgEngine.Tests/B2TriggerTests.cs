using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.37 card batch 2 (ruling ENGINE-2026-12-11-6233943, walkthrough 2026-12-11-batch2): cast, tapped and target triggers,
/// attacks alone, "if it entered untapped", hone counters (122.1j), triggered counters and chosen targets of any controller,
/// "that player" / "that much" / "it deals", and v0.6 intervening-if conditions (603.4). Every scenario ends with ValidateState and
/// replay-from-log equality (CostModifierTests.Finish).</summary>
public static class B2TriggerTests
{
    private const string V = "0.26";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Self = "{\"self\":true}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string EquipOrAura = "{\"of\":\"permanent\",\"attachedBy\":{\"anySubtypes\":[\"Aura\",\"Equipment\"]}}";
    private static string Card(string id, string types, string body, string cost = "{1}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Creature(string id, int p, int t, string abilities, string subtypes, string extra = "")
        => Card(id, "\"Creature\"", "\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t + extra + ",\"abilities\":[" + abilities + "]");
    private static string Trig(string trigger, string effect, string extra = "")
        => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effect + "]" + extra + "}";
    private static string Counters(string target, string kind = "p1p1", int n = 1, string extra = "")
        => "{\"node\":\"addCounters\",\"kind\":\"" + kind + "\",\"count\":" + n + ",\"target\":" + target + extra + "}";
    private static string Token(string name, int p, int t, string subtypes)
        => "{\"node\":\"createToken\",\"name\":\"" + name + "\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],\"colors\":[\"R\"],\"power\":" + p + ",\"toughness\":" + t + ",\"target\":" + You + "}";
    private static string Burn(string id, int n)
        => Card(id, "\"Instant\"", "\"colors\":[\"R\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":" + n + ",\"target\":" + TargetCreature + "}]}");

    internal static readonly string Dwalin = Creature("b2_dwalin", 3, 3, Trig("{\"on\":\"entersBattlefield\",\"orOn\":[\"attacks\"],\"source\":" + Self + "}",
        Counters("{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"subtypes\":[\"Equipment\"]}", "hone")), "\"Dwarf\",\"Warrior\"", ",\"supertypes\":[\"Legendary\"]");
    internal static readonly string Cathars = Card("b2_cathars", "\"Enchantment\"", "\"abilities\":[" + Trig("{\"on\":\"entersBattlefield\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}",
        Counters("{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}")) + "]");
    internal static readonly string Infantry = Creature("b2_infantry", 1, 2, Trig("{\"on\":\"castSpell\",\"source\":{\"controller\":\"you\",\"of\":\"spell\",\"anyTypes\":[\"Instant\",\"Sorcery\"]}}",
        Counters(Self)), "\"Dwarf\",\"Wizard\"");
    internal static readonly string Cheapen = Card("b2_cheapen", "\"Enchantment\"", "\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"spell\",\"types\":[\"Instant\"]}}]");
    internal static readonly string Twin = Card("b2_twin", "\"Instant\"", "\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"},\"newTargets\":\"same\"}]}");
    internal static readonly string Burn3 = Burn("b2_burn3", 3), Burn6 = Burn("b2_burn6", 6);
    internal static readonly string Wrathful = Creature("b2_wrathful", 5, 5, Trig("{\"on\":\"isDealtDamage\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}}",
        "{\"node\":\"damage\",\"amount\":{\"kind\":\"eventAmount\"},\"source\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"},\"target\":{\"mode\":\"target\",\"of\":\"any\",\"notSubtypes\":[\"Dragon\"]}}"), "\"Dragon\"");
    internal static readonly string Shieldwyrm = Creature("b2_shieldwyrm", 2, 6,
        "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":1,\"target\":\"self\"},\"duration\":\"indefinite\"}", "\"Dragon\"");
    internal static readonly string Thunderbreak = Creature("b2_thunderbreak", 4, 4, Trig("{\"on\":\"becomesTarget\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]},\"by\":{\"controller\":\"opponent\"}}",
        "{\"node\":\"damage\",\"amount\":3,\"target\":{\"of\":\"player\",\"ref\":\"triggerPlayer\"}}"), "\"Dragon\"");
    internal static readonly string Skald = Creature("b2_skald", 2, 2, Trig("{\"on\":\"becomesTapped\",\"source\":" + Self + "}", Token("Dwarf Berserker", 2, 1, "\"Dwarf\",\"Berserker\""),
        ",\"interveningIf\":{\"condition\":\"is\",\"selector\":" + EquipOrAura + "}"), "\"Dwarf\",\"Bard\"");
    internal static readonly string Mine = Card("b2_mine", "\"Land\"", "\"subtypes\":[\"Mountain\"],\"abilities\":[" + Trig("{\"on\":\"entersBattlefield\",\"source\":" + Self + ",\"entered\":\"untapped\"}",
        Token("Dwarf", 1, 1, "\"Dwarf\"")) + "]", "");
    internal static readonly string Ramp = Card("b2_ramp", "\"Sorcery\"", "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"name\":\"b2_mine\"},\"destination\":\"battlefieldTapped\",\"shuffle\":\"after\"}]}");
    internal static readonly string Exemplar = Creature("b2_exemplar", 2, 2, Trig("{\"on\":\"attacks\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"anySubtypes\":[\"Samurai\",\"Warrior\"]},\"alone\":true}",
        "{\"node\":\"pump\",\"power\":1,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}}"), "\"Human\",\"Samurai\"");
    internal static readonly string Gimli = Creature("b2_gimli", 3, 3, Trig("{\"on\":\"dies\",\"source\":{\"controller\":\"opponent\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}",
        "{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"player\",\"ref\":\"triggerPlayer\"}}"), "\"Dwarf\",\"Warrior\"", ",\"supertypes\":[\"Legendary\"]");
    internal static readonly string Rally = Card("b2_rally", "\"Enchantment\"", "\"abilities\":[" + Trig("{\"on\":\"entersBattlefield\",\"source\":" + Self + "}",
        "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}", ",\"interveningIf\":{\"condition\":\"controls\",\"atLeast\":2,\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Samurai\"]}}") + "]");
    internal static readonly string PumpFoe = Card("b2_pumpfoe", "\"Enchantment\"", "\"abilities\":[" + Trig("{\"on\":\"entersBattlefield\",\"source\":" + Self + "}",
        Counters("{\"controller\":\"opponent\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}")) + "]", "{0}");
    internal static readonly string Soulcleaver = B1ProtectionTests.EquipmentCard("b2_soulcleaver", Trig("{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"],\"other\":true}}",
        Counters("{\"of\":\"permanent\",\"relation\":\"host\"}")) + "," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string Wrath = Card("b2_wrath", "\"Sorcery\"", "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}");
    internal static readonly string[] All = { Wrath, Dwalin, Cathars, Infantry, Cheapen, Twin, Burn3, Burn6, Wrathful, Shieldwyrm, Thunderbreak, Skald, Mine, Ramp, Exemplar, Gimli, Rally, PumpFoe, Soulcleaver };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B1GrantTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[]? later = null, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, later ?? Array.Empty<(int, string)>(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static int Count(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    private static void Equip(GameEngine eng, int equipment, int target, int idx = 0)
    {
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, equipment, idx, target), "equip");
        TestHelpers.ResolveAll(eng);
    }
    /// <summary>Draw <paramref name="id"/>, go to <paramref name="p"/>'s main phase with all lands tapped, cast it (at a target).</summary>
    internal static void CastNow(GameEngine eng, int p, string id, int? target = null, bool resolve = true)
    {
        TestHelpers.DrawUntilHas(eng, p, id);
        TestHelpers.GoToMainFor(eng, p);
        TestHelpers.PlayLandThenTapAll(eng, p);
        TestHelpers.Cast(eng, p, TestHelpers.HandCardOf(eng, p, id), target);
        if (resolve) TestHelpers.ResolveAll(eng);
    }
    private static void Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }
    /// <summary>Pass priority until the top stack item has resolved (triggers it makes are placed).</summary>
    internal static void ResolveOne(GameEngine eng)
    {
        int n = eng.State.Stack.Length, top = eng.State.Stack.Last().StackId;
        for (int i = 0; i < 50 && eng.State.Stack.Any(x => x.StackId == top); i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else throw new Exception("ResolveOne stuck on " + eng.Pending?.GetType().Name);
        }
        TestHelpers.AutoHandleNonPriority(eng);
    }
    private static int Placed(GameEngine eng, string defId) => eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == defId);
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);

    // ---------------------------------------------------------------- hone counters (122.1j, INT-25)

    /// <summary>Ruling change 3: Dwalin enters and puts a hone counter on each Equipment you control (any Equipment); an equipped
    /// creature gets +1/+0 per hone counter on the Equipment; it survives "lose all abilities" (the bonus is the counter's rule, not an
    /// ability); it moves with the Equipment (Magic scenario: hone counters on an Equipment moved to another creature); it ends when
    /// the counter is removed and when the Equipment leaves. Ablation: hone ignored fails it.</summary>
    [MtgTest]
    public static void Test_B2_Hone_PlusOnePerCounter_MovesWithEquipment_EndsOnRemovalAndLeaving()
    {
        void Run()
        {
            var eng = Setup(37101, new[] { (0, new[] { "b1_bear", "b1_wrench" }), (0, new[] { "b1_ronin", "b1_greaves" }) }, new[] { (0, "b2_dwalin"), (0, "b1_humble") });
            int bear = One(eng, "b1_bear"), ronin = One(eng, "b1_ronin"), wrench = One(eng, "b1_wrench"), greaves = One(eng, "b1_greaves");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b2_dwalin" });
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, eng.State.Objects[wrench].HoneCounters, "a hone counter on Wrench");
            Assert.Equal(1, eng.State.Objects[greaves].HoneCounters, "and on the other Equipment (any Equipment)");
            Assert.Equal(0, eng.State.Objects[bear].HoneCounters, "not on a creature");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            Equip(eng, wrench, bear, 1);
            Assert.Equal((3, 2), PT(eng, bear), "122.1j: +1/+0 per hone counter on the Equipment attached to it");
            Equip(eng, wrench, ronin, 1);
            Assert.Equal((2, 2), PT(eng, bear), "the old host loses it when the Equipment moves");
            Assert.Equal((3, 2), PT(eng, ronin), "the new host gets it");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_humble" });
            Assert.Equal((3, 2), PT(eng, ronin), "lose all abilities: the counter still gives +1/+0 (it is not an ability)");
            eng.TestSetCounters(wrench, 0, "hone");
            Assert.Equal((2, 2), PT(eng, ronin), "removing the counter ends it");
            eng.TestSetCounters(wrench, 2, "hone");
            Assert.Equal((4, 2), PT(eng, ronin), "two counters, +2/+0");
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, wrench, 0), "sacrifice Wrench");
            TestHelpers.ResolveAll(eng);
            Assert.Equal((2, 2), PT(eng, ronin), "the Equipment left: no bonus");
            CostModifierTests.Finish(eng);
        }
        Run();
        EffectHooks.TestHoneIgnored = true;
        try { Fails(Run, "ablation: hone counters ignored"); }
        finally { EffectHooks.TestHoneIgnored = false; }
    }

    // ---------------------------------------------------------------- castSpell (601.2i, INT-24)

    /// <summary>Ruling change 4: "whenever you cast an instant or sorcery spell" reads the spell as cast: an instant made cheaper by a
    /// cost reducer still triggers it, and the trigger resolves before the spell (it goes on the stack above it); a creature spell
    /// doesn't (its type is the filter). A copy of the instant is not cast (707.10) and never triggers it; ablation CopyIsCast fails it.</summary>
    [MtgTest]
    public static void Test_B2_CastSpell_AsCast_CostReduced_TypeFilter_CopyNeverTriggers()
    {
        void Run()
        {
            var eng = Setup(37102, new[] { (0, new[] { "b2_infantry", "b2_cheapen" }), (1, new[] { "b1_blackbear" }) }, null, "b1_redkill", "b2_twin", "b1_ronin");
            int inf = One(eng, "b2_infantry"), theirs = One(eng, "b1_blackbear", 1);
            CastNow(eng, 0, "b1_redkill", theirs, resolve: false);
            Assert.Equal(2, eng.State.Stack.Length, "the trigger is above the spell");
            TestHelpers.ResolveAll(eng);
            int c1 = eng.State.Objects[inf].PlusOneCounters;
            Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "b2_infantry"), "a cost-reduced instant triggers it");
            CastNow(eng, 0, "b1_ronin"); // a creature spell: its type is not the filter
            Assert.Equal(c1, eng.State.Objects[inf].PlusOneCounters, "a creature spell: no counter");
            // A copy: cast Twin on our own Murder-like spell; the copy isn't cast.
            TestHelpers.DrawUntilHas(eng, 0, "b1_redkill"); TestHelpers.DrawUntilHas(eng, 0, "b2_twin");
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            int ronin = One(eng, "b1_ronin");
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b1_redkill"), ronin);
            Assert.Equal(2, eng.State.Stack.Length, "Murder and the Infantry trigger");
            ResolveOne(eng); // the Infantry trigger only
            int spell = eng.State.Stack.Last().StackId;
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_twin"), spell);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(c1 + 2, eng.State.Objects[inf].PlusOneCounters, "two cast instants (Murder, Twin); the copy adds none");
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB2Ablation = GameEngine.B2Ablation.CopyIsCast;
        try { Fails(Run, "ablation: a copy counts as cast"); }
        finally { GameEngine.TestB2Ablation = GameEngine.B2Ablation.None; }
    }

    // ---------------------------------------------------------------- eventAmount, damage source (603.2g, 608.2h, INT-26)

    /// <summary>Ruling change 5: "that much" is the damage after prevention. A 3-damage spell on a Dragon that prevents 1: the trigger
    /// deals 2 (the Dragon is the source). A 1-damage ping fully prevented: no damage was dealt, no trigger.</summary>
    [MtgTest]
    public static void Test_B2_EventAmount_AfterPrevention_FullPreventionNoTrigger()
    {
        var eng = Setup(37103, new[] { (0, new[] { "b2_wrathful", "b2_shieldwyrm" }), (0, new[] { "b1_pinger" }) }, null, "b2_burn3");
        int wyrm = One(eng, "b2_shieldwyrm"), pinger = One(eng, "b1_pinger");
        int life1 = Life(eng, 1);
        TestHelpers.GoToMainFor(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, pinger, 0, wyrm), "ping");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, Placed(eng, "b2_wrathful"), "fully prevented: no damage dealt, no trigger");
        CastNow(eng, 0, "b2_burn3", wyrm, resolve: false);
        PickTargetThenResolve(eng, new Target(TargetType.Player, 1));
        Assert.Equal(1, Placed(eng, "b2_wrathful"), "dealt 2: one trigger");
        Assert.Equal(life1 - 2, Life(eng, 1), "that much = 3 - 1 prevented");
        Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == wyrm && d.Amount == 2), "the damaged Dragon deals it");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Magic scenario: Wrathful Red Dragon dealt lethal damage still deals that much (its last-known information, 608.2h).</summary>
    [MtgTest]
    public static void Test_B2_Wrathful_LethalDamage_DealsThatMuchFromLki()
    {
        var eng = Setup(37104, new[] { (0, new[] { "b2_wrathful" }) }, null, "b2_burn6");
        int wr = One(eng, "b2_wrathful");
        int life1 = Life(eng, 1);
        CastNow(eng, 0, "b2_burn6", wr, resolve: false);
        PickTargetThenResolve(eng, new Target(TargetType.Player, 1));
        Assert.False(eng.State.Battlefield.Contains(wr), "the Dragon died");
        Assert.Equal(life1 - 6, Life(eng, 1), "it still deals 6");
        CostModifierTests.Finish(eng);
    }

    private static void PickTargetThenResolve(GameEngine eng, Target pick)
    {
        for (int i = 0; i < 400; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is AbilityTargetsRequest atr)
            {
                Assert.True(atr.Options.Any(o => o.Type == pick.Type && o.Id == pick.Id), "offered: " + string.Join(",", atr.Options.Select(o => o.Label)));
                LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex, ImmutableArray.Create(pick))));
                continue;
            }
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return;
            if (eng.Pending is PriorityActionRequest pr) { LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); continue; }
            throw new Exception("stuck on " + eng.Pending?.GetType().Name);
        }
    }

    // ---------------------------------------------------------------- becomesTarget, triggerPlayer (601.2i, 603.3d, INT-24)

    /// <summary>Magic scenario: Thunderbreak Regent targeted by an opponent's removal: that player takes 3 first (the trigger resolves
    /// before the spell). Our own spell targeting it doesn't trigger it (`by` opponent).</summary>
    [MtgTest]
    public static void Test_B2_Thunderbreak_OpponentRemoval_ThreeDamageFirst_OwnSpellNoTrigger()
    {
        var eng = Setup(37105, new[] { (0, new[] { "b2_thunderbreak", "b2_thunderbreak" }) }, new[] { (1, "b1_redkill") }, "b1_redkill");
        var tbs = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "b2_thunderbreak").ToList();
        int life1 = Life(eng, 1);
        CastNow(eng, 0, "b1_redkill", tbs[0]);
        Assert.Equal(0, Placed(eng, "b2_thunderbreak"), "our own spell: no trigger");
        CastNow(eng, 1, "b1_redkill", tbs[1], resolve: false);
        Assert.Equal(2, eng.State.Stack.Length, "the trigger is above the removal");
        ResolveOne(eng);
        Assert.Equal(life1 - 3, Life(eng, 1), "that player took 3 before the removal resolved");
        Assert.True(eng.State.Battlefield.Contains(tbs[1]), "the Dragon is still there while the removal waits");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(tbs[1]), "then it is destroyed");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Gimli, Counter of Kills' shape: a creature an opponent controls dies; "that creature's controller" (the mover's
    /// last-known controller, 603.10a) is dealt 1.</summary>
    [MtgTest]
    public static void Test_B2_Dies_TriggerPlayer_IsTheDeadCreaturesController()
    {
        var eng = Setup(37106, new[] { (0, new[] { "b2_gimli" }), (1, new[] { "b1_blackbear" }) }, null, "b1_redkill");
        int life0 = Life(eng, 0), life1 = Life(eng, 1);
        CastNow(eng, 0, "b1_redkill", One(eng, "b1_blackbear", 1));
        Assert.Equal(life1 - 1, Life(eng, 1), "its controller is dealt 1");
        Assert.Equal(life0, Life(eng, 0), "not us");
        CostModifierTests.Finish(eng);
    }

    /// <summary>INT-26 (Gimli ruling): Gimli dies at the same time as two creatures an opponent controls: it triggers for each (leave
    /// watchers look back, 603.10a), and each deals 1 to their controller.</summary>
    [MtgTest]
    public static void Test_B2_Gimli_DiesWithThem_TriggersForEach()
    {
        var eng = Setup(37115, new[] { (0, new[] { "b2_gimli" }), (1, new[] { "b1_blackbear", "b1_blackbear" }) }, null, "b2_wrath");
        int life1 = Life(eng, 1);
        CastNow(eng, 0, "b2_wrath");
        Assert.Equal(0, Count(eng, "b2_gimli"), "Gimli died too");
        Assert.Equal(2, Placed(eng, "b2_gimli"), "one trigger per opposing creature");
        Assert.Equal(life1 - 2, Life(eng, 1), "1 each to their controller");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- becomesTapped + is (Warchanter Skald)

    /// <summary>Magic scenario: Warchanter Skald tapped by attacking while equipped makes a 2/1; unequipped, it doesn't (603.4).</summary>
    [MtgTest]
    public static void Test_B2_Skald_TappedByAttacking_EquippedOnly()
    {
        var eng = Setup(37107, new[] { (0, new[] { "b2_skald", "b1_blackblade" }) });
        int skald = One(eng, "b2_skald"), blade = One(eng, "b1_blackblade");
        Attack(eng, skald);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, Placed(eng, "b2_skald"), "not equipped: no token");
        TestHelpers.GoToMainFor(eng, 0);
        Equip(eng, blade, skald);
        Attack(eng, skald);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, Placed(eng, "b2_skald"), "equipped and tapped by attacking: one trigger");
        Assert.True(eng.State.Battlefield.Any(x => eng.State.Objects[x].IsToken && eng.State.Objects[x].ControllerIndex == 0), "a Dwarf Berserker token");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- entered untapped (Dwarven Mine)

    /// <summary>Magic scenario: Dwarven Mine played untapped makes a Dwarf; put onto the battlefield tapped, it doesn't (603.6a: it
    /// reads the object as it entered). Ablation EnterTappedTriggers fails it.</summary>
    [MtgTest]
    public static void Test_B2_Mine_EntersUntapped_Dwarf_EntersTapped_None()
    {
        void Run()
        {
            var eng = Setup(37108, Array.Empty<(int, string[])>(), null, "b2_mine", "b2_ramp");
            TestHelpers.DrawUntilHas(eng, 0, "b2_mine");
            int t = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
            int before = Placed(eng, "b2_mine");
            TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_mine"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(before + 1, Placed(eng, "b2_mine"), "played (untapped): a Dwarf");
            TestHelpers.DrawUntilHas(eng, 0, "b2_ramp");
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.TapAllLands(eng, 0);
            int mines = Count(eng, "b2_mine"), placed = Placed(eng, "b2_mine");
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_ramp"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(mines + 1, Count(eng, "b2_mine"), "a Mine entered tapped (searched)");
            Assert.Equal(placed, Placed(eng, "b2_mine"), "entered tapped: no Dwarf");
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB2Ablation = GameEngine.B2Ablation.EnteredIgnored;
        try { Fails(Run, "ablation: entered state ignored"); }
        finally { GameEngine.TestB2Ablation = GameEngine.B2Ablation.None; }
    }

    // ---------------------------------------------------------------- attacks alone (506.5)

    /// <summary>A Samurai attacking alone gets +1/+1 (the trigger object); two attackers: no trigger. Ablation AloneIgnored fails it.</summary>
    [MtgTest]
    public static void Test_B2_AttacksAlone_PumpsTriggerObject_NotWithTwo()
    {
        void Run()
        {
            var eng = Setup(37109, new[] { (0, new[] { "b2_exemplar", "b1_ronin" }) });
            int ex = One(eng, "b2_exemplar"), ronin = One(eng, "b1_ronin");
            Attack(eng, ex, ronin);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(0, Placed(eng, "b2_exemplar"), "two attackers: nobody attacks alone");
            TestHelpers.FinishCombat(eng);
            Attack(eng, ronin);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, Placed(eng, "b2_exemplar"), "alone: one trigger");
            Assert.Equal((3, 3), PT(eng, ronin), "the attacking Samurai gets +1/+1");
            TestHelpers.FinishCombat(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB2Ablation = GameEngine.B2Ablation.AloneIgnored;
        try { Fails(Run, "ablation: alone ignored"); }
        finally { GameEngine.TestB2Ablation = GameEngine.B2Ablation.None; }
    }

    // ---------------------------------------------------------------- group counters (Cathars' Crusade)

    /// <summary>Magic scenario: Cathars' Crusade with two creatures entering one at a time: the first gets two counters, the second one
    /// (each resolution counts the creatures there then, 611.2c).</summary>
    [MtgTest]
    public static void Test_B2_Cathars_TwoCreaturesOneAtATime()
    {
        var eng = Setup(37110, new[] { (0, new[] { "b2_cathars" }) }, new[] { (0, "b1_bear"), (0, "b1_ronin") });
        CostModifierTests.FetchOnto(eng, 0, new[] { "b1_bear" });
        TestHelpers.ResolveAll(eng);
        CostModifierTests.FetchOnto(eng, 0, new[] { "b1_ronin" });
        TestHelpers.ResolveAll(eng);
        Assert.Equal(2, eng.State.Objects[One(eng, "b1_bear")].PlusOneCounters, "the first creature: two counters");
        Assert.Equal(1, eng.State.Objects[One(eng, "b1_ronin")].PlusOneCounters, "the second: one");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- a dies watcher of a noncreature artifact (Soulcleaver)

    /// <summary>Tarrian's Soulcleaver's shape (walkthrough §3.1): another artifact put into a graveyard from the battlefield (700.4 "dies"
    /// for any object) puts a +1/+1 counter on the equipped creature.</summary>
    [MtgTest]
    public static void Test_B2_Soulcleaver_NoncreatureArtifactDies_CounterOnEquipped()
    {
        var eng = Setup(37111, new[] { (0, new[] { "b1_bear", "b2_soulcleaver" }), (0, new[] { "b1_wrench" }) });
        int bear = One(eng, "b1_bear"), sc = One(eng, "b2_soulcleaver"), wrench = One(eng, "b1_wrench");
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Equip(eng, sc, bear);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, wrench, 0), "sacrifice Wrench");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.State.Objects[bear].PlusOneCounters, "the equipped creature gets a counter");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- v0.6 intervening-if (603.4)

    /// <summary>"If you control two or more Samurai": one Samurai, no draw; two, a draw; one of them killed with the trigger on the stack,
    /// no draw (rechecked on resolution). Ablation NoRecheck fails it.</summary>
    [MtgTest]
    public static void Test_B2_InterveningIf_AtLeast_CheckedWhenTriggeredAndOnResolution()
    {
        void Run()
        {
            var eng = Setup(37112, new[] { (0, new[] { "b1_ronin", "b1_ronin" }) }, null, "b2_rally", "b1_redkill");
            TestHelpers.DrawUntilHas(eng, 0, "b1_redkill");
            CastNow(eng, 0, "b2_rally", resolve: false);
            ResolveOne(eng); // the enchantment resolves; the trigger is queued and placed
            Assert.Equal(1, Placed(eng, "b2_rally"), "two Samurai: it triggers");
            int hand = eng.State.Players[0].Hand.Length;
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b1_redkill"), One(eng, "b1_ronin"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(hand - 1, eng.State.Players[0].Hand.Length, "one Samurai left at resolution: no draw (603.4)");
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestTriggerConditionNoRecheck = true;
        try { Fails(Run, "ablation: no recheck on resolution"); }
        finally { GameEngine.TestTriggerConditionNoRecheck = false; }
    }

    /// <summary>0.3.44 (E5a, Q2): one Samurai, so the intervening "if" is false and the Rally doesn't trigger (603.4). The test switch
    /// TestTriggerConditionIgnored (the condition read as true) fails it.</summary>
    [MtgTest]
    public static void Test_B2_InterveningIf_AtLeast_FalseWhenTriggered_NoTrigger()
    {
        void Run()
        {
            var eng = Setup(37112, new[] { (0, new[] { "b1_ronin" }) }, null, "b2_rally");
            CastNow(eng, 0, "b2_rally", resolve: false);
            ResolveOne(eng);
            Assert.Equal(0, Placed(eng, "b2_rally"), "one Samurai: it doesn't trigger");
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestTriggerConditionIgnored = true;
        try { Fails(Run, "switch: condition ignored"); }
        finally { GameEngine.TestTriggerConditionIgnored = false; }
    }

    // ---------------------------------------------------------------- ward on a trigger's target (D70, ruling §9 Q2)

    /// <summary>A trigger's only legal target has ward {2} under an opponent. With {2} floating, the target is offered and ward is paid
    /// as the trigger is put on the stack; with nothing floating it isn't offered, and the mandatory trigger is removed (603.3d).
    /// Ablation IgnoreWard fails the second.</summary>
    [MtgTest]
    public static void Test_B2_WardOnTriggerTarget_PaidAtPlacement_UnaffordableRemoved()
    {
        GameEngine Board(ulong seed)
        {
            var eng = Setup(seed, new[] { (1, new[] { "b1_blackbear", "b1_regalia" }) }, null, "b2_pumpfoe");
            int bear = One(eng, "b1_blackbear", 1), reg = One(eng, "b1_regalia", 1);
            TestHelpers.GoToMainFor(eng, 1);
            TestHelpers.PlayLandThenTapAll(eng, 1);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 1, reg, 0, bear), "their equip");
            TestHelpers.ResolveAll(eng);
            TestHelpers.DrawUntilHas(eng, 0, "b2_pumpfoe");
            TestHelpers.GoToMainFor(eng, 0);
            return eng;
        }
        // Affordable: all lands tapped.
        {
            var eng = Board(37113);
            int bear = One(eng, "b1_blackbear", 1);
            int pool = TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_pumpfoe"));
            ResolveOne(eng);
            Assert.Equal(pool - 2, eng.State.Players[0].Mana.Total, "ward {2} paid from the pool as the trigger was put on the stack");
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, eng.State.Objects[bear].PlusOneCounters, "ward paid: the counter is placed");
            Assert.True(eng.Log.OfType<ManaPoolSetEvent>().Any(), "ward paid from the pool");
            Assert.True(pool >= 2 && eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "b2_pumpfoe"), "placed with {2} floating");
            CostModifierTests.Finish(eng);
        }
        void Unaffordable(bool ablate)
        {
            var eng = Board(37114);
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.IgnoreWard;
            int bear = One(eng, "b1_blackbear", 1);
            int land = eng.State.Battlefield.First(x => eng.State.Objects[x].ControllerIndex == 0 && eng.State.Objects[x].DefinitionId == "plateau" && !eng.State.Objects[x].Tapped);
            TestHelpers.TapForMana(eng, 0, land);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b2_pumpfoe"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(0, eng.State.Objects[bear].PlusOneCounters, "no counter");
            Assert.True(eng.Log.OfType<TriggerDroppedEvent>().Any(d => d.Reason.Contains("603.3d", StringComparison.Ordinal)), "removed: no legal (affordable) target (603.3d)");
            CostModifierTests.Finish(eng);
        }
        Unaffordable(false);
        Fails(() => Unaffordable(true), "ablation: ward ignored when offering a trigger's targets");
    }

    // ---------------------------------------------------------------- version gates (ruling change 7)

    /// <summary>Every batch 2 shape file is supported at v0.26 and refused at v0.25 by the checker, the loader and the manifest-only
    /// oracle (the three agree).</summary>
    [MtgTest]
    public static void Test_B2_VersionGates()
    {
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) throw new SkipException("repo root not found");
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var files = Directory.GetFiles(Path.Combine(root, "src", "MtgEngine.Tests", "data", "shapes"), "b2-*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= 20, "20 batch 2 shape files");
        var bad = new List<string>();
        foreach (var f in files)
        {
            string json = File.ReadAllText(f);
            foreach (var (ver, want) in new[] { ("0.26", true), ("0.25", false) })
            {
                string doc = json.Replace("\"schemaVersion\": \"0.26\"", "\"schemaVersion\": \"" + ver + "\"").Replace("\"schemaVersion\":\"0.26\"", "\"schemaVersion\":\"" + ver + "\"");
                var loaded = DslLoader.LoadFromJson(doc).All.ToList();
                using var jd = JsonDocument.Parse(doc);
                foreach (var c in jd.RootElement.GetProperty("cards").EnumerateArray())
                {
                    string id = c.GetProperty("id").GetString()!;
                    bool loader = loaded.First(d => d.Id == id).Supported;
                    bool orc = oracle.Check(c.GetRawText(), ver).Supported;
                    if (loader != want || orc != want) bad.Add($"{Path.GetFileName(f)} at {ver}: loader {loader}, oracle {orc}, want {want}");
                }
            }
        }
        Assert.True(bad.Count == 0, "version gates:\n  " + string.Join("\n  ", bad));
    }
}
