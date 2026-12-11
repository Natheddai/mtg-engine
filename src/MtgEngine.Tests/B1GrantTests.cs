using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.36 card batch 1 (ruling 3e2c7b6, walkthrough 2026-12-11 §8): abilities an Equipment grants (113.10, 613.1f) and the
/// effects triggers put on other objects. Wrench's shape (costs {1} here so two lands pay): "Equipped creature has '{3}, {T}: Tap target creature.'" plus its own
/// "{2}, Sacrifice this: Draw a card" (ruling change 1); the granted {T} obeys the host's summoning sickness (change 2); a stack
/// item of a granted ability resolves after the grant ends (113.7a); a later "lose all abilities" removes it, an earlier one
/// doesn't (613.7e). Every scenario ends with ValidateState and replay equality.</summary>
public static class B1GrantTests
{
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static string Grant(string ability) => "{\"kind\":\"static\",\"static\":\"grantAbility\",\"ability\":" + ability + ",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\"}";
    internal const string TapAbility = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"tap\",\"target\":" + TargetCreature + "}]}";
    private const string SacDraw = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}";
    internal static readonly string Wrench = B1ProtectionTests.EquipmentCard("b1_wrench", Grant(TapAbility) + "," + SacDraw + "," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string[] All = { Wrench };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B1ConditionTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B1ProtectionTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static void Equip(GameEngine eng, int equipment, int target)
    {
        var r = ActivatedAbilityTests.Act(eng, 0, equipment, 1, target); // Wrench: 0 = sacrifice-draw, 1 = equip
        ActivatedAbilityTests.Must(r, "equip");
        TestHelpers.ResolveAll(eng);
    }
    private static bool Offered(GameEngine eng, int obj, int idx)
        => ActivatedAbilityTests.Prio(eng, 0).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == obj && a.AbilityIndex == idx);

    /// <summary>Ruling change 1: Wrench's own "{2}, Sacrifice this: Draw a card" loads and works.</summary>
    [MtgTest]
    public static void Test_B1_Wrench_PrintedSacrificeDraw()
    {
        var eng = Setup(36201, new[] { (0, new[] { "b1_wrench" }) });
        int wrench = One(eng, "b1_wrench"), hand = eng.State.Players[0].Hand.Length;
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, wrench, 0), "sacrifice-draw");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(wrench), "sacrificed");
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "drew a card");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The granted ability: the host has it (index after its printed abilities), taps the target; the Equipment doesn't.
    /// A host that came under its controller's control this turn can't use the {T} (302.6, 602.5a; ruling change 2).</summary>
    [MtgTest]
    public static void Test_B1_Granted_Activated_TapsTarget_AndSummoningSickness()
    {
        void Run()
        {
            var eng = Setup(36202, new[] { (0, new[] { "b1_bear", "b1_wrench" }), (1, new[] { "b1_blackbear" }) }, later: new[] { "b1_ronin" });
            int bear = One(eng, "b1_bear"), wrench = One(eng, "b1_wrench"), theirs = One(eng, "b1_blackbear", 1);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            Equip(eng, wrench, bear);
            Assert.True(Offered(eng, bear, 0), "113.10: the equipped creature has the ability");
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, bear, 0, theirs), "granted tap ability");
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.State.Objects[theirs].Tapped, "701.26a: the target is tapped");
            Assert.True(eng.State.Objects[bear].Tapped, "{T}: the host is tapped");
            // A fresh creature: equip it this turn; the {T} ability is not offered (302.6).
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_ronin" });
            int ronin = One(eng, "b1_ronin");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            Equip(eng, wrench, ronin);
            Assert.False(Offered(eng, ronin, 0), "302.6: summoning sick, the granted {T} ability can't be activated");
            var pr = ActivatedAbilityTests.Prio(eng, 0);
            Assert.False(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, ronin, 0)).Ok, "submitting it is refused");
            CostModifierTests.Finish(eng);
        }
        Run();
        EffectHooks.TestNoGrantedAbilities = true;
        try { B1ProtectionTests.Fails(Run, "ablation: no granted abilities"); }
        finally { EffectHooks.TestNoGrantedAbilities = false; }
    }

    /// <summary>113.7a: the granted ability on the stack resolves after the grant ends (Wrench sacrificed in response).</summary>
    [MtgTest]
    public static void Test_B1_Granted_Activated_ResolvesAfterGrantEnds()
    {
        var eng = Setup(36203, new[] { (0, new[] { "b1_bear", "b1_wrench" }), (1, new[] { "b1_blackbear" }) });
        int bear = One(eng, "b1_bear"), wrench = One(eng, "b1_wrench"), theirs = One(eng, "b1_blackbear", 1);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Equip(eng, wrench, bear);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, bear, 0, theirs), "granted tap ability");
        Assert.Equal(1, eng.State.Stack.Length, "on the stack");
        Assert.Equal("b1_wrench", eng.State.Stack[0].GrantedFrom, "the item names the granting definition");
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, wrench, 0), "sacrifice Wrench in response");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(wrench), "Wrench is gone");
        Assert.True(eng.State.Objects[theirs].Tapped, "113.7a: the ability still resolves");
        CostModifierTests.Finish(eng);
    }

    /// <summary>613.1f/613.7e: "creatures lose all abilities" after the equip removes the granted ability; equipping again after it
    /// (a new timestamp, 613.7e) gives it back.</summary>
    [MtgTest]
    public static void Test_B1_Granted_LoseAllAbilities_ByTimestamp()
    {
        var eng = Setup(36204, new[] { (0, new[] { "b1_bear", "b1_wrench" }), (0, new[] { "b1_ronin" }) }, later: new[] { "b1_humble" });
        int bear = One(eng, "b1_bear"), wrench = One(eng, "b1_wrench"), ronin = One(eng, "b1_ronin");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Equip(eng, wrench, bear);
        Assert.True(EffectHooks.GrantedAbilitiesOf(eng.State.Objects[bear], eng.State, eng.Cards).Count == 1, "granted");
        CostModifierTests.FetchOnto(eng, 0, new[] { "b1_humble" });
        Assert.Equal(0, EffectHooks.GrantedAbilitiesOf(eng.State.Objects[bear], eng.State, eng.Cards).Count, "a later 'lose all abilities' removes it");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Equip(eng, wrench, ronin);
        Assert.Equal(1, EffectHooks.GrantedAbilitiesOf(eng.State.Objects[ronin], eng.State, eng.Cards).Count, "613.7e: attached later, the grant is newer: it stays");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Loader: grantAbility is v0.25 vocabulary; a granted mana ability is rejected by name.</summary>
    [MtgTest]
    public static void Test_B1_Granted_Loader()
    {
        var old = DslLoader.LoadFromJson(B1ProtectionTests.Doc(Wrench).Replace("\"0.25\"", "\"0.24\"")).All.Single();
        Assert.False(old.Supported, "v0.24: grantAbility unknown");
        string mana = B1ProtectionTests.EquipmentCard("b1_managrant", Grant("{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"G\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}"));
        var m = DslLoader.LoadFromJson(B1ProtectionTests.Doc(mana)).All.Single();
        Assert.False(m.Supported, "granted mana ability: not implemented");
        Assert.True(m.UnsupportedReason!.Contains("granted mana ability"), "named: " + m.UnsupportedReason);
    }
}
