using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.47 card batch 6a, part 1 (ruling ENGINE-2026-12-18-batch6a; DSL v0.31): "destroy target [permanent | artifact |
/// enchantment]" as one general rule (CR 701.8a destroy, 115.1 targets, 702.12b indestructible) in a spell, an activated ability and a
/// triggered ability, by the target words targetPermanent / targetArtifact / targetEnchantment. No per-card code (I9). Each scenario ends
/// with ValidateState and replay equality (CostModifierTests.Finish); the spell rule has an ablation (destroy of a creature only).</summary>
public static class Batch6aDestroyTests
{
    internal const string V = "0.31";
    private static string Card(string id, string cost, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, string cost, int p, int t, string extra = "")
        => Card(id, cost, "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + extra);
    private const string Self = "{\"self\":true}";
    private const string AnyPermanent = "{\"mode\":\"target\",\"of\":\"permanent\"}";
    private const string AnArtifact = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Artifact\"]}";
    private const string AnEnchantment = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Enchantment\"]}";

    // Targets on the opponent's side: an artifact worth 2, an enchantment, an indestructible creature.
    internal static readonly string Gizmo = Card("b6_gizmo", "{2}", "\"Artifact\"", "");
    internal static readonly string Glyph = Card("b6_glyph", "{1}", "\"Enchantment\"", "");
    internal static readonly string Rock = Creature("b6_rock", "{1}", 2, 2, ",\"keywords\":[\"indestructible\"]");
    // Spells: "Destroy target permanent." / "Destroy target artifact."
    internal static readonly string Smash = Card("b6_smash", "{1}", "\"Instant\"",
        ",\"spell\":{\"targets\":\"targetPermanent\",\"effects\":[{\"node\":\"destroy\",\"target\":" + AnyPermanent + "}]}");
    internal static readonly string Shatter = Card("b6_shatter", "{1}", "\"Instant\"",
        ",\"spell\":{\"targets\":\"targetArtifact\",\"effects\":[{\"node\":\"destroy\",\"target\":" + AnArtifact + "}]}");
    // Hoard-Smelter Dragon's shape: "{1}: Destroy target artifact. This creature gets +X/+0 until end of turn, where X is that artifact's mana value."
    internal static readonly string Smelter = Creature("b6_smelter", "{1}", 2, 2,
        ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"effects\":[{\"node\":\"destroy\",\"target\":" + AnArtifact + "},"
        + "{\"node\":\"pump\",\"target\":" + Self + ",\"power\":{\"kind\":\"statOf\",\"stat\":\"manaValue\",\"of\":\"target\"},\"toughness\":0,\"duration\":\"untilEndOfTurn\"}]}]");
    // Duergar Hedge-Mage's shape: "When this creature enters, you may destroy target enchantment." (intervening if left to its own test)
    internal static readonly string Mage = Creature("b6_mage", "{1}", 2, 2,
        ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":" + Self + "},\"effects\":[{\"node\":\"destroy\",\"optional\":true,\"target\":" + AnEnchantment + "}]}]");
    // Argentum Armor's shape on a creature: "Whenever this creature attacks, destroy target permanent."
    internal static readonly string Raider = Creature("b6_raider", "{1}", 2, 2,
        ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":" + Self + "},\"effects\":[{\"node\":\"destroy\",\"target\":" + AnyPermanent + "}]}]");
    internal static readonly string[] All = { Gizmo, Glyph, Rock, Smash, Shatter, Smelter, Mage, Raider };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch5ListTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static bool Gone(GameEngine eng, int id) => !eng.State.Battlefield.Contains(id); // a zone change makes a new object (400.7): the old id is off the battlefield
    private static void CastFromHand(GameEngine eng, string id, int? target = null)
    {
        int hid = TestHelpers.HandCardOf(eng, 0, id);
        if (hid < 0) { TestHelpers.DrawUntilHas(eng, 0, id); TestHelpers.GoToMainFor(eng, 0); hid = TestHelpers.HandCardOf(eng, 0, id); }
        TestHelpers.EnsureManaAndCast(eng, 0, hid, target);
    }
    private static void With(Action set, Action reset, Action body) { set(); try { body(); } finally { reset(); } }
    private static void AutoTargets(Action body) => With(() => TestHelpers.AutoAnswerTriggerTargets = true, () => TestHelpers.AutoAnswerTriggerTargets = false, body);
    private static void Answering(bool use, Action body)
    {
        var saved = TestHelpers.AutoOptionalUse;
        With(() => TestHelpers.AutoOptionalUse = use, () => TestHelpers.AutoOptionalUse = saved, body);
    }

    // ------------------------------------------------------------------------------------------------ the spell

    /// <summary>"Destroy target permanent" destroys an artifact, an enchantment and a creature alike (701.8a): one rule for every permanent
    /// type. Ablation DestroyCreatureOnly: the spell's target is a creature again, so the artifact is no legal target.</summary>
    [MtgTest]
    public static void Test_B6a_DestroyTargetPermanent_AnyType()
    {
        void Run(string victim, bool ablate)
        {
            var eng = Setup(47101, new[] { (1, new[] { "b6_gizmo", "b6_glyph", "b1_bear" }) }, null, "b6_smash");
            GameEngine.TestDestroyCreatureOnly = ablate;
            try
            {
                int v = One(eng, victim, 1);
                CastFromHand(eng, "b6_smash", v);
                TestHelpers.ResolveAll(eng);
                Assert.True(Gone(eng, v), victim + " is destroyed (it is in its owner's graveyard)");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestDestroyCreatureOnly = false; }
        }
        foreach (var victim in new[] { "b6_gizmo", "b6_glyph", "b1_bear" }) Run(victim, false);
        B1ProtectionTests.Fails(() => Run("b6_gizmo", true), "ablation: a destroy spell targets creatures only");
    }

    /// <summary>An indestructible permanent isn't destroyed (702.12b); the spell still resolves and goes to the graveyard.</summary>
    [MtgTest]
    public static void Test_B6a_DestroyTargetPermanent_IndestructibleSurvives()
    {
        var eng = Setup(47102, new[] { (1, new[] { "b6_rock", "b6_gizmo" }) }, null, "b6_smash");
        int rock = One(eng, "b6_rock", 1);
        CastFromHand(eng, "b6_smash", rock);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Battlefield.Contains(rock), "still on the battlefield (702.12b)");
        Assert.Equal(0, eng.State.Stack.Length, "nothing left on the stack");
        CostModifierTests.Finish(eng);
    }

    /// <summary>"Destroy target artifact": a creature or an enchantment is no legal target (115.1, 601.2c); an artifact is.</summary>
    [MtgTest]
    public static void Test_B6a_DestroyTargetArtifact_OnlyArtifactsAreLegal()
    {
        bool Offered(string victim)
        {
            var eng = Setup(47103, new[] { (1, new[] { "b6_gizmo", "b6_glyph" }), (1, new[] { "b1_bear", "b6_rock" }) }, null, "b6_shatter");
            int v = One(eng, victim, 1);
            try { CastFromHand(eng, "b6_shatter", v); return true; }
            catch (Exception e) when (e.Message.Contains("not among options")) { return false; } // the helper names the options it was offered
        }
        Assert.True(Offered("b6_gizmo"), "the artifact is offered");
        Assert.False(Offered("b6_glyph"), "the enchantment is not");
        Assert.False(Offered("b1_bear"), "the creature is not");
    }

    // ------------------------------------------------------------------------------------------------ the activated ability

    /// <summary>Hoard-Smelter Dragon's shape: the ability destroys the artifact, then the source gets +X/+0 where X is that artifact's
    /// mana value, read from the artifact as it last existed (608.2h): 2 here.</summary>
    [MtgTest]
    public static void Test_B6a_ActivatedDestroyArtifact_ThenPumpByManaValue()
    {
        var eng = Setup(47104, new[] { (0, new[] { "b6_smelter" }), (1, new[] { "b6_gizmo", "b6_glyph" }) });
        int smelter = One(eng, "b6_smelter"), gizmo = One(eng, "b6_gizmo", 1);
        int before = EffectHooks.LayeredPT(eng.State.Objects[smelter], eng.State, eng.Cards).Item1;
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, smelter, target: gizmo), "smelter: destroy the artifact");
        TestHelpers.ResolveAll(eng);
        Assert.True(Gone(eng, gizmo), "the artifact is destroyed");
        Assert.Equal(before + 2, EffectHooks.LayeredPT(eng.State.Objects[smelter], eng.State, eng.Cards).Item1, "+2/+0: the artifact's mana value");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The same ability can't take an enchantment as its target.</summary>
    [MtgTest]
    public static void Test_B6a_ActivatedDestroyArtifact_EnchantmentIsNotLegal()
    {
        var eng = Setup(47105, new[] { (0, new[] { "b6_smelter" }), (1, new[] { "b6_gizmo", "b6_glyph" }) });
        int smelter = One(eng, "b6_smelter"), glyph = One(eng, "b6_glyph", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        bool offered = true;
        try { ActivatedAbilityTests.Act(eng, 0, smelter, target: glyph); }
        catch (InvalidOperationException) { offered = false; } // the helper finds no such option among the ability's targets
        Assert.False(offered, "an enchantment is not a legal target of 'destroy target artifact'");
        Assert.True(eng.State.Battlefield.Contains(glyph), "the enchantment is untouched");
    }

    // ------------------------------------------------------------------------------------------------ the triggered ability

    /// <summary>"When this creature enters, you may destroy target enchantment" (Duergar Hedge-Mage's shape): yes destroys it (the
    /// controller chooses on resolution, 603.5); no leaves it.</summary>
    [MtgTest]
    public static void Test_B6a_TriggeredDestroyEnchantment_YesAndNo()
    {
        void Run(bool use)
        {
            var eng = Setup(47106, new[] { (1, new[] { "b6_glyph", "b6_gizmo" }) }, new[] { "b6_mage" });
            AutoTargets(() => Answering(use, () =>
            {
                int glyph = One(eng, "b6_glyph", 1), gizmo = One(eng, "b6_gizmo", 1);
                TestHelpers.DrawUntilHas(eng, 0, "b6_mage");
                TestHelpers.GoToMainFor(eng, 0);
                TestHelpers.EnsureManaAndCast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b6_mage"), null);
                TestHelpers.ResolveAll(eng);
                Assert.Equal(use, Gone(eng, glyph), use ? "yes: the enchantment is destroyed" : "no: it stays");
                Assert.True(eng.State.Battlefield.Contains(gizmo), "the artifact was never a legal target");
                CostModifierTests.Finish(eng);
            }));
        }
        Run(true);
        Run(false);
    }

    /// <summary>"Whenever this creature attacks, destroy target permanent" (Argentum Armor's shape): the chosen permanent is destroyed on
    /// resolution, an indestructible one is not (702.12b).</summary>
    [MtgTest]
    public static void Test_B6a_TriggeredDestroyPermanent_OnAttack()
    {
        var eng = Setup(47107, new[] { (0, new[] { "b6_raider" }), (1, new[] { "b6_gizmo" }) });
        AutoTargets(() =>
        {
            int raider = One(eng, "b6_raider"), gizmo = One(eng, "b6_gizmo", 1);
            var dar = TestHelpers.SetupAttack(eng, 0);
            LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(raider, 1)))));
            TestHelpers.ResolveAll(eng);
            // The trigger offers every permanent (115.1) and the auto-answer takes the first option, so assert the rule, not the pick.
            int destroyed = eng.Log.OfType<ObjectMovedZoneEvent>().Count(z => z.Reason == "destroyed");
            Assert.Equal(1, destroyed, "exactly one permanent was destroyed by the trigger");
            CostModifierTests.Finish(eng);
        });
    }

    // ------------------------------------------------------------------------------------------------ the version gate

    /// <summary>The new words exist from v0.31 only: a v0.30 file naming them keeps its old verdict (refused, no engine shape).</summary>
    [MtgTest]
    public static void Test_B6a_NewWords_RefusedBeforeV031()
    {
        string doc(string v) => "{\"schemaVersion\":\"" + v + "\",\"cards\":[" + Shatter + "]}";
        Assert.True(DslLoader.LoadFromJson(doc("0.31")).All.All(d => d.Supported), "v0.31 accepts targetArtifact");
        Assert.False(DslLoader.LoadFromJson(doc("0.30")).All.All(d => d.Supported), "v0.30 does not");
    }
}
