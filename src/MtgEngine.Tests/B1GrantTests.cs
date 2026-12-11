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
    private const string Deathtouch = "{\"of\":\"permanent\",\"keywords\":[\"deathtouch\"]}";
    internal static readonly string Shield = B1ProtectionTests.EquipmentCard("b1_shield", "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"hexproof\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\"},"
        + Grant("{\"kind\":\"triggered\",\"trigger\":{\"on\":\"blocks\",\"orOn\":[\"becomesBlocked\"],\"source\":{\"self\":true},\"partner\":" + Deathtouch + "},"
            + "\"effects\":[{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}}]}") + "," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string Viper = B1ProtectionTests.CreatureCard("b1_viper", 1, 1, "", "B", "\"deathtouch\"", "\"Snake\"");
    internal static readonly string Atarka = B1ProtectionTests.CreatureCard("b1_atarka", 6, 4, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}},"
        + "\"effects\":[{\"node\":\"grantKeyword\",\"keyword\":\"double_strike\",\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}}]}", "R", "\"flying\"", "\"Dragon\"");
    internal static readonly string Whelp = B1ProtectionTests.CreatureCard("b1_whelp", 2, 2, "", "R", "", "\"Dragon\"");
    internal static readonly string Armor = B1ProtectionTests.EquipmentCard("b1_armor", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":["
        + "{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},"
        + "{\"node\":\"grantKeyword\",\"keywords\":[\"hexproof\",\"indestructible\"],\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"ref\":\"chosenTarget\"}}]},"
        + B1ProtectionTests.EquipAbility("{0}")).Replace("\"types\":[\"Artifact\"],", "\"types\":[\"Artifact\"],\"keywords\":[\"flash\"],");
    internal static readonly string Nagao = B1ProtectionTests.CreatureCard("b1_nagao", 3, 3, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"]}}]}", "W", "", "\"Human\",\"Samurai\"");
    // G1 (d22ad47-review): Forebear's Blade's shape: whenever equipped creature dies, attach this to target creature you control.
    internal static readonly string Forebear = B1ProtectionTests.EquipmentCard("b1_forebear", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":" + Host + "},"
        + "\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}]},"
        + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string[] All = { Wrench, Shield, Viper, Atarka, Whelp, Armor, Nagao, Forebear };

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

    // ---------------------------------------------------------------- §8.2-8.4 trigger subjects
    private static DeclareBlockersRequest Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())), "attack");
        for (int i = 0; i < 200; i++)
        {
            if (eng.Pending is DeclareBlockersRequest db) return db;
            if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception("no blocker declaration reached");
    }

    /// <summary>Mirror Shield (INT-23): the equipped creature attacks; a deathtouch creature blocks it: the granted trigger destroys
    /// the blocker before damage. A plain blocker doesn't trigger it. Ablation (partner ignored) fails the plain-blocker half.</summary>
    [MtgTest]
    public static void Test_B1_MirrorShield_DeathtouchBlocker()
    {
        void Run(string blocker, bool destroyed)
        {
            var eng = Setup(36205, new[] { (0, new[] { "b1_bear", "b1_shield" }), (1, new[] { blocker }) });
            int bear = One(eng, "b1_bear"), shield = One(eng, "b1_shield"), b = One(eng, blocker, 1);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, shield, 0, bear), "equip");
            TestHelpers.ResolveAll(eng);
            var req = Attack(eng, bear);
            ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray.Create(new BlockAssignment(b, bear)))), "block");
            TestHelpers.ResolveAll(eng);
            Assert.Equal(destroyed, !eng.State.Battlefield.Contains(b), destroyed ? "the deathtouch blocker is destroyed" : "a plain blocker is not");
            TestHelpers.FinishCombat(eng);
            if (destroyed) Assert.True(eng.State.Battlefield.Contains(bear), "no deathtouch damage reached the Bear");
            CostModifierTests.Finish(eng);
        }
        Run("b1_viper", true);
        Run("b1_blackbear", false);
        EngineWatchersAccess.SetPartnerIgnored(true);
        try { B1ProtectionTests.Fails(() => Run("b1_blackbear", false), "ablation: partner quality ignored"); }
        finally { EngineWatchersAccess.SetPartnerIgnored(false); }
    }

    /// <summary>Atarka's shape: a Dragon you control attacks: that Dragon gains double strike until end of turn (the trigger object).</summary>
    [MtgTest]
    public static void Test_B1_Atarka_TriggerObjectGainsDoubleStrike()
    {
        var eng = Setup(36206, new[] { (0, new[] { "b1_atarka", "b1_whelp" }), (0, new[] { "b1_bear" }), (1, new[] { "b1_blackbear" }) });
        int atarka = One(eng, "b1_atarka"), whelp = One(eng, "b1_whelp"), bear = One(eng, "b1_bear");
        var req = Attack(eng, whelp, bear);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
        Assert.True(B1ProtectionTests.Has(eng, whelp, "double_strike"), "the attacking Dragon gains double strike");
        Assert.False(B1ProtectionTests.Has(eng, bear, "double_strike"), "the Bear is not a Dragon");
        Assert.False(B1ProtectionTests.Has(eng, atarka, "double_strike"), "Atarka didn't attack");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Celestial Armor's shape (ruling change 3): flash; enters: attach to target creature you control; that creature gains
    /// hexproof and indestructible. (a) Normal. (b) The Equipment is gone before resolution: no attach, the grant still happens.
    /// (c) The target is gone: nothing happens.</summary>
    [MtgTest]
    public static void Test_B1_CelestialArmor_AttachThenGrant()
    {
        foreach (var mode in new[] { "normal", "equipmentGone", "targetGone" })
        {
            var eng = Setup(36207, new[] { (0, new[] { "b1_bear" }) }, later: new[] { "b1_armor" });
            int bear = One(eng, "b1_bear");
            AttachToTargetTestsAccess.FetchStoppingAtTrigger(eng, "b1_armor");
            // The Armor is on the battlefield; its trigger is on the stack, targeting the Bear (the only creature p0 controls).
            int armor = One(eng, "b1_armor");
            if (mode == "equipmentGone")
            {
                // The Armor leaves in response (the test hook moves it as an opponent's removal would).
                eng.TestMoveObject(armor, Zone.Graveyard);
            }
            if (mode == "targetGone") eng.TestMoveObject(bear, Zone.Graveyard);
            TestHelpers.ResolveAll(eng);
            bool bearHere = eng.State.Battlefield.Contains(bear);
            if (mode == "normal")
            {
                Assert.Equal(bear, EffectHooks.HostOf(eng.State.Objects[armor], eng.State)?.Id, "attached");
                Assert.True(B1ProtectionTests.Has(eng, bear, "hexproof") && B1ProtectionTests.Has(eng, bear, "indestructible"), "hexproof and indestructible");
            }
            else if (mode == "equipmentGone")
                Assert.True(bearHere && B1ProtectionTests.Has(eng, bear, "hexproof") && B1ProtectionTests.Has(eng, bear, "indestructible"), "701.3b: no attach, but the creature still gains them");
            else Assert.False(bearHere, "608.2b: the target is gone, nothing happens");
            CostModifierTests.Finish(eng);
        }
    }

    /// <summary>Nagao's shape (611.2c): whenever it attacks, Samurai creatures you control get +1/+1 until end of turn; a Samurai
    /// that enters later doesn't (the set is locked at resolution); a non-Samurai doesn't.</summary>
    [MtgTest]
    public static void Test_B1_Nagao_GroupPump_LockedSet()
    {
        var eng = Setup(36208, new[] { (0, new[] { "b1_nagao", "b1_ronin" }), (0, new[] { "b1_bear" }), (1, new[] { "b1_blackbear" }) });
        int nagao = One(eng, "b1_nagao"), ronin = One(eng, "b1_ronin"), bear = One(eng, "b1_bear");
        var req = Attack(eng, nagao);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
        Assert.Equal(4, EffectHooks.FullPower(eng.State.Objects[nagao], eng.State, eng.Cards), "Nagao is a Samurai: +1/+1");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[ronin], eng.State, eng.Cards), "the Ronin: +1/+1");
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, eng.Cards), "the Bear: no");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ruling change 4 (702.11b; Champion's Helm ruling 2011-09-22): granted hexproof reads the host's controller, not the
    /// Equipment's. The host changes control (a resolved setController, as a Threaten would make): its new controller may target it,
    /// the Equipment's controller (now an opponent) may not.</summary>
    [MtgTest]
    public static void Test_B1_Hexproof_ReadsHostController()
    {
        var eng = Setup(36209, new[] { (0, new[] { "b1_bear", "b1_shield" }), (1, new[] { "b1_blackbear" }) });
        int bear = One(eng, "b1_bear"), shield = One(eng, "b1_shield");
        B1ProtectionTests.Equip(eng, shield, bear);
        Assert.Equal(bear, B1ProtectionTests.HostOf(eng, shield), "equipped");
        Assert.True(eng.TestWhyUntargetable(bear, 0) == null && eng.TestWhyUntargetable(bear, 1) != null, "before: p0 (controller) may target, p1 may not");
        eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, bear, "b1_bear", "setController", 0, 0, "", "indefinite", null, false, seq,
            Origin: "resolution", AffectedIds: ImmutableArray.Create(bear), ControllerPlayer: 1, CreatedTurn: eng.State.TurnNumber));
        Assert.Equal(1, EffectHooks.DerivedController(eng.State.Objects[bear], eng.State, eng.Cards), "p1 controls the Bear now");
        Assert.Equal(bear, B1ProtectionTests.HostOf(eng, shield), "still equipped (the Equipment's controller doesn't matter, 301.5c)");
        Assert.True(eng.TestWhyUntargetable(bear, 1) == null, "its new controller may target it");
        Assert.True(eng.TestWhyUntargetable(bear, 0) != null, "the Equipment's controller is now an opponent of the host's: hexproof stops it");
        CostModifierTests.Finish(eng);
    }

    /// <summary>G1 (d22ad47-review): Forebear's Blade's shape together: the host dies (603.10a, last-known information), the trigger
    /// targets a creature you control, and the Equipment is attached to it (701.3a).</summary>
    [MtgTest]
    public static void Test_B1_ForebearsBlade_HostDies_AttachesToTarget()
    {
        var eng = Setup(36210, new[] { (0, new[] { "b1_bear", "b1_forebear" }), (0, new[] { "b1_ronin" }), (1, new[] { "b1_blackbear" }) });
        int bear = One(eng, "b1_bear"), blade = One(eng, "b1_forebear"), ronin = One(eng, "b1_ronin");
        B1ProtectionTests.Equip(eng, blade, bear);
        Assert.Equal(bear, B1ProtectionTests.HostOf(eng, blade), "equipped");
        eng.TestMoveObject(bear, Zone.Graveyard);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(bear), "the Bear died");
        Assert.True(eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == blade && a.NewHost?.Id == ronin && a.CauseStackId != null), "attached by the trigger");
        Assert.Equal(ronin, B1ProtectionTests.HostOf(eng, blade), "the Blade moved onto the Ronin (the only creature p0 controls)");
        CostModifierTests.Finish(eng);
    }
}

internal static class EngineWatchersAccess
{
    internal static void SetPartnerIgnored(bool on) => GameEngine.TestPartnerIgnored = on;
}
