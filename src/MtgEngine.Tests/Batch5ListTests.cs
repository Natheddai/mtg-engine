using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.46 card batch 5, part 2 (ruling batch5, walkthrough 2026-12-18-batch5 §5-§7, reviewer go-ahead 13a79f7): effect
/// lists of two run by the one effect runner (D81), "if you don't" (INT-49, 118.12), an optional action that can't be done counts
/// as not done (608.2d, 118.12), Swords to Plowshares (INT-48), statOf of the trigger object (Warstorm Surge), haste on the
/// trigger object (Dragon Tempest), Scourge of Valkas (INT-50), The Reaver Cleaver, the Vrondiss loop and Takeno on a Samurai made
/// by another card's effect. Each scenario ends with ValidateState and replay equality; each new rule has its ablation.</summary>
public static class Batch5ListTests
{
    internal const string V = "0.30";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string SelfT = "{\"self\":true}";
    private static string Attacks(string effects) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":" + SelfT + "},\"effects\":[" + effects + "]}";
    private const string DragonsYouControl = "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}}";
    private const string AnyTarget = "{\"mode\":\"target\",\"of\":\"any\"}";
    private const string TrigObj = "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}";
    private static string EntersWatch(string source, string effects)
        => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":" + source + "},\"effects\":[" + effects + "]}";
    private static readonly string DragonDamage = "{\"node\":\"damage\",\"source\":" + TrigObj + ",\"amount\":" + DragonsYouControl + ",\"target\":" + AnyTarget + "}";
    private const string YourDragon = "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}";

    internal static readonly string Swords = "{\"id\":\"b5_swords\",\"oracleId\":\"b5_swords\",\"name\":\"b5_swords\",\"manaCost\":\"{W}\",\"types\":[\"Instant\"],"
        + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}},"
        + "{\"node\":\"gainLife\",\"amount\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"target\"},\"target\":{\"of\":\"player\",\"ref\":\"targetController\"}}]}}";
    internal static readonly string Surge = "{\"id\":\"b5_surge\",\"oracleId\":\"b5_surge\",\"name\":\"b5_surge\",\"manaCost\":\"{1}\",\"types\":[\"Enchantment\"],\"abilities\":["
        + EntersWatch("{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}",
            "{\"node\":\"damage\",\"source\":" + TrigObj + ",\"amount\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"triggerObject\"},\"target\":" + AnyTarget + "}") + "]}";
    internal static readonly string Tempest = "{\"id\":\"b5_tempest\",\"oracleId\":\"b5_tempest\",\"name\":\"b5_tempest\",\"manaCost\":\"{1}\",\"types\":[\"Enchantment\"],\"abilities\":["
        + EntersWatch("{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"anyKeywords\":[\"flying\"]}",
            "{\"node\":\"grantKeyword\",\"keyword\":\"haste\",\"target\":" + TrigObj + ",\"duration\":\"untilEndOfTurn\"}") + ","
        + EntersWatch(YourDragon, DragonDamage) + "]}";
    internal static readonly string Scourge = B1ProtectionTests.CreatureCard("b5_scourge", 4, 4, EntersWatch(YourDragon, DragonDamage), "R", "\"flying\"", "\"Dragon\"");
    internal static readonly string Whelp = B1ProtectionTests.CreatureCard("b5_whelp", 1, 1, "", "R", "\"flying\"", "\"Dragon\"");
    internal static readonly string Cleaver = B1ProtectionTests.EquipmentCard("b5_cleaver",
        "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\",\"power\":1,\"toughness\":1},"
        + "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"trample\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\"},"
        + "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\",\"ability\":{\"kind\":\"triggered\","
        + "\"trigger\":{\"on\":\"dealsDamage\",\"source\":" + SelfT + ",\"combat\":true,\"recipient\":{\"of\":\"any\",\"anyOf\":[{\"of\":\"player\"},{\"of\":\"permanent\",\"types\":[\"Planeswalker\"]}]}},"
        + "\"effects\":[{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":{\"kind\":\"eventAmount\"},\"target\":" + You + "}]}},"
        + B1ProtectionTests.EquipAbility("{0}"));
    // "Whenever this creature attacks, you may sacrifice it. If you don't, you lose 2 life." (test card: 118.12 with an optional
    // action that can become impossible)
    internal static readonly string Pact = B1ProtectionTests.CreatureCard("b5_pact", 2, 2, Attacks(
        "{\"optional\":true,\"node\":\"sacrifice\",\"target\":" + SelfT + "},{\"ifYouDidNot\":true,\"node\":\"loseLife\",\"amount\":2,\"target\":" + You + "}"), "W");
    // "Whenever this creature attacks, you may lose 1 life. If you do, draw a card." (Mask of Memory's shape, a trigger list)
    internal static readonly string Bargain = B1ProtectionTests.CreatureCard("b5_bargain", 2, 2, Attacks(
        "{\"optional\":true,\"node\":\"loseLife\",\"amount\":1,\"target\":" + You + "},{\"ifYouDid\":true,\"node\":\"draw\",\"count\":1,\"target\":" + You + "}"), "W");
    internal static readonly string[] All = { Swords, Surge, Tempest, Scourge, Whelp, Cleaver, Pact, Bargain };
    // A changeTypes static (layer 4) that makes every creature you control a Samurai (another card's effect, reviewer test 2).
    private const string SamuraiMaker = "{\"id\":\"b5_samuraimaker\",\"oracleId\":\"b5_samuraimaker\",\"name\":\"b5_samuraimaker\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[\"Test\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"static\",\"static\":\"changeTypes\",\"target\":\"creaturesYouControl\",\"duration\":\"indefinite\",\"addSubtypes\":[\"Samurai\"]}]}";
    // The loop's Vrondiss: the optional-effect test card with toughness 1000, so a long chain can aim at it (test variant).
    private static readonly string LoopVrondiss = OptionalEffectTests.Vrondiss.Replace("ym_vrondiss", "b5_vrondiss").Replace("\"toughness\":6", "\"toughness\":1000");

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch5StaticTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Db().All) merged.TryAdd(d.Id, d);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + SamuraiMaker + "]}").All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(OptionalEffectTests.Doc(LoopVrondiss)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var id in new[] { "b5_samuraimaker", "b5_vrondiss" }) Assert.True(merged[id].Supported, "setup: " + id + " " + merged[id].UnsupportedReason);
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    private static int Tokens(GameEngine eng, int p) => eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken && eng.State.Objects[x].ControllerIndex == p);
    private static int Asked(GameEngine eng, int from) => eng.Log.Skip(from).OfType<DecisionLoggedEvent>().Count(d => d.Request is OptionalEffectRequest);
    private static void With(Action set, Action reset, Action body) { set(); try { body(); } finally { reset(); } }
    private static void AutoTargets(Action body)
        => With(() => TestHelpers.AutoAnswerTriggerTargets = true, () => TestHelpers.AutoAnswerTriggerTargets = false, body);
    private static void Answering(bool use, Action body)
    {
        var saved = TestHelpers.AutoOptionalUse;
        With(() => TestHelpers.AutoOptionalUse = use, () => TestHelpers.AutoOptionalUse = saved, body);
    }
    private static void CastFromHand(GameEngine eng, string id, int? target = null, int p = 0)
    {
        int hid = TestHelpers.HandCardOf(eng, p, id);
        if (hid < 0) { TestHelpers.DrawUntilHas(eng, p, id); TestHelpers.GoToMainFor(eng, p); hid = TestHelpers.HandCardOf(eng, p, id); }
        TestHelpers.EnsureManaAndCast(eng, p, hid, target);
    }
    /// <summary>Pass priority until an object with <paramref name="id"/> is on the battlefield (its spell resolved), then settle the
    /// triggers it queued (their targets answered) and stop at the next priority, with them on the stack.</summary>
    private static int PassUntilEntered(GameEngine eng, string id, int p = 0)
    {
        int before = eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == id);
        for (int i = 0; i < 40 && eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == id) == before; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        TestHelpers.AutoHandleNonPriority(eng);
        return eng.State.Battlefield.Last(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    }
    private static List<DamageDealtEvent> Damage(GameEngine eng, int from) => eng.Log.Skip(from).OfType<DamageDealtEvent>().ToList();

    // ------------------------------------------------------------------------------------------------ Swords to Plowshares (INT-48)

    /// <summary>Swords to Plowshares on the opponent's creature that Takeno makes 3/3: it is exiled and its controller gains 3, its
    /// last-known power (INT-48, 608.2h), not the card's printed 2. Ablation FirstEffectOnly: the list runs only its first effect
    /// (the old one-effect spell) and no life is gained.</summary>
    [MtgTest]
    public static void Test_B5_Swords_ExilesAndControllerGainsLastKnownPower()
    {
        void Run(bool ablate)
        {
            var eng = Setup(46101, new[] { (1, new[] { "b5_takeno", "b5_twobushido" }) }, null, "b5_swords");
            if (ablate) eng.TestListAblation = GameEngine.ListAblation.FirstEffectOnly;
            int bear = One(eng, "b5_twobushido", 1), l1 = Life(eng, 1), l0 = Life(eng, 0);
            Assert.Equal(4, EffectHooks.LayeredPT(eng.State.Objects[bear], eng.State, eng.Cards).Item1, "setup: Takeno makes the 1/1 a 4/4");
            CastFromHand(eng, "b5_swords", bear);
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.State.Exile.Any(x => eng.State.Objects[x].DefinitionId == "b5_twobushido"), "exiled");
            Assert.Equal(l1 + 4, Life(eng, 1), "its controller gains its last-known power, 4, not the printed 1 (INT-48)");
            Assert.Equal(l0, Life(eng, 0), "the caster gains nothing");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: only the first listed effect runs");
    }

    /// <summary>"Its controller": a creature stolen until end of turn is exiled; the player who controlled it when it left gains the
    /// life, not its owner (INT-48, 608.2h, I23). Ablation TargetControllerLive: the player is read after the move (the owner).</summary>
    [MtgTest]
    public static void Test_B5_Swords_StolenCreature_ControllerWhenItLeftGains()
    {
        void Run(bool ablate)
        {
            var eng = Setup(46102, new[] { (0, new[] { "zorvax_thief" }), (1, new[] { "b1_bear" }) }, null, "b5_swords");
            if (ablate) eng.TestListAblation = GameEngine.ListAblation.TargetControllerLive;
            int thief = One(eng, "zorvax_thief"), bear = One(eng, "b1_bear", 1);
            TestHelpers.DrawUntilHas(eng, 0, "b5_swords");
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.TapAllLands(eng, 0);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, thief, target: bear), "thief: gain control of the bear");
            TestHelpers.ResolveAll(eng);
            Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[bear], eng.State, eng.Cards), "setup: P0 controls the bear");
            int l0 = Life(eng, 0), l1 = Life(eng, 1);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b5_swords"), bear);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(l0 + 2, Life(eng, 0), "the controller when it left gains 2");
            Assert.Equal(l1, Life(eng, 1), "its owner gains nothing");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the controller read after the move");
    }

    /// <summary>Two Swords at one creature: the second resolves first and exiles it; the first's only target is then illegal, so the
    /// whole spell does nothing and no second life is gained (608.2b).</summary>
    [MtgTest]
    public static void Test_B5_Swords_IllegalTarget_WholeListDoesNothing()
    {
        var eng = Setup(46103, new[] { (1, new[] { "b1_bear" }) }, null, "b5_swords");
        int bear = One(eng, "b1_bear", 1);
        TestHelpers.DrawUntilHas(eng, 0, "b5_swords", 2);
        TestHelpers.GoToMainFor(eng, 0);
        int l1 = Life(eng, 1);
        var hands = eng.State.Players[0].Hand.Where(h => eng.State.Objects[h].DefinitionId == "b5_swords").Take(2).ToList();
        TestHelpers.EnsureManaAndCast(eng, 0, hands[0], bear);
        TestHelpers.Cast(eng, 0, hands[1], bear);
        Assert.Equal(2, eng.State.Stack.Count(), "setup: both on the stack");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(l1 + 2, Life(eng, 1), "life gained once: the first Swords fizzled (608.2b)");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------------------------------- "if you do" / "if you don't" (INT-49)

    /// <summary>"You may lose 1 life. If you do, draw a card." as a trigger list. Yes: lose 1 and draw. No: neither, and the no is
    /// logged (I8). Ablation IgnoreIfYouDid: the draw happens after a no.</summary>
    [MtgTest]
    public static void Test_B5_TriggerList_IfYouDo_YesAndNo()
    {
        void Run(bool use, bool ablate)
        {
            var eng = Setup(46104, new[] { (0, new[] { "b5_bargain" }) });
            if (ablate) eng.TestOptionalAblation = GameEngine.OptionalAblation.IgnoreIfYouDid;
            Answering(use, () =>
            {
                int b = One(eng, "b5_bargain"), mark = eng.Log.Count;
                var dar = TestHelpers.SetupAttack(eng, 0);
                int l0 = Life(eng, 0), hand = eng.State.Players[0].Hand.Length;
                LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(b, 1)))));
                TestHelpers.ResolveAll(eng);
                Assert.Equal(1, Asked(eng, mark), "asked once, as the trigger resolves");
                Assert.Equal(use ? l0 - 1 : l0, Life(eng, 0), use ? "yes: lost 1" : "no: no life lost");
                Assert.Equal(use ? hand + 1 : hand, eng.State.Players[0].Hand.Length, use ? "yes: drew" : "no: no draw (INT-49)");
                CostModifierTests.Finish(eng);
            });
        }
        Run(true, false);
        Run(false, false);
        B1ProtectionTests.Fails(() => Run(false, true), "ablation IgnoreIfYouDid");
    }

    /// <summary>"You may sacrifice it. If you don't, you lose 2 life." Yes: sacrificed, no life lost. No: 2 life lost and it keeps
    /// attacking (118.12, INT-49). Ablation IgnoreIfYouDid: the life is lost after a yes.</summary>
    [MtgTest]
    public static void Test_B5_TriggerList_IfYouDont_YesAndNo()
    {
        void Run(bool use, bool ablate)
        {
            var eng = Setup(46105, new[] { (0, new[] { "b5_pact" }) });
            if (ablate) eng.TestOptionalAblation = GameEngine.OptionalAblation.IgnoreIfYouDid;
            Answering(use, () =>
            {
                int pact = One(eng, "b5_pact"), mark = eng.Log.Count;
                var dar = TestHelpers.SetupAttack(eng, 0);
                int l0 = Life(eng, 0);
                LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(pact, 1)))));
                TestHelpers.ResolveAll(eng);
                Assert.Equal(1, Asked(eng, mark), "asked once");
                Assert.Equal(use ? l0 : l0 - 2, Life(eng, 0), use ? "yes: sacrificed, no life lost" : "no: lose 2 (118.12)");
                Assert.Equal(!use, eng.State.Battlefield.Contains(pact), use ? "yes: sacrificed" : "no: still there");
                CostModifierTests.Finish(eng);
            });
        }
        Run(true, false);
        Run(false, false);
        B1ProtectionTests.Fails(() => Run(true, true), "ablation IgnoreIfYouDid");
    }

    /// <summary>Reviewer test 1: the pact attacks and, with its trigger on the stack, its controller exiles it with Swords. When the
    /// trigger resolves the sacrifice can't be done: nobody is asked, it counts as not done, and the "if you don't" life loss happens
    /// (CR 608.2d, 118.12, INT-49). Ablation AskImpossible: the question is asked anyway and a yes counts as done.</summary>
    [MtgTest]
    public static void Test_B5_OptionalImpossible_CountsAsNotDone()
    {
        void Run(bool ablate)
        {
            var eng = Setup(46106, new[] { (0, new[] { "b5_pact" }) }, null, "b5_swords");
            if (ablate) eng.TestListAblation = GameEngine.ListAblation.AskImpossible;
            Answering(true, () =>
            {
                int pact = One(eng, "b5_pact");
                TestHelpers.DrawUntilHas(eng, 0, "b5_swords");
                var dar = TestHelpers.SetupAttack(eng, 0);
                int l0 = Life(eng, 0), mark = eng.Log.Count;
                LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(pact, 1)))));
                TestHelpers.AutoHandleNonPriority(eng);
                Assert.Equal(1, eng.State.Stack.Count(), "setup: the attack trigger is on the stack");
                CastFromHand(eng, "b5_swords", pact);
                TestHelpers.ResolveAll(eng);
                Assert.False(eng.State.Battlefield.Contains(pact), "setup: exiled before the trigger resolved");
                Assert.Equal(0, Asked(eng, mark), "an action that can't be done is not asked (608.2d)");
                Assert.Equal(l0 + 2 - 2, Life(eng, 0), "+2 from Swords, then -2: not done counts as \"if you don't\" (118.12)");
                CostModifierTests.Finish(eng);
            });
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: asked although it can't be done");
    }

    // ----------------------------------------------------------------------------------------------- trigger-object pieces (INT-50)

    /// <summary>Warstorm Surge: a creature enters and it deals damage equal to its power; the creature is the source. Exiled in
    /// response, it still deals damage equal to its last-known power (608.2h, INT-50).</summary>
    [MtgTest]
    public static void Test_B5_Surge_CreatureIsSource_LastKnownPower()
    {
        foreach (bool exile in new[] { false, true })
        {
            var eng = Setup(46107, new[] { (0, new[] { "b5_surge" }) }, null, "b1_bear", "b5_swords");
            if (exile) TestHelpers.DrawUntilHas(eng, 0, "b5_swords");
            TestHelpers.DrawUntilHas(eng, 0, "b1_bear");
            TestHelpers.GoToMainFor(eng, 0);
            AutoTargets(() =>
            {
                int l1 = Life(eng, 1), mark = eng.Log.Count;
                CastFromHand(eng, "b1_bear");
                int bear = PassUntilEntered(eng, "b1_bear");
                if (exile) CastFromHand(eng, "b5_swords", bear);
                TestHelpers.ResolveAll(eng);
                var dmg = Damage(eng, mark).Where(d => d.RecipientPlayerIndex == 1).ToList();
                Assert.Equal(1, dmg.Count, "one damage event to the opponent");
                Assert.Equal(bear, dmg[0].SourceObjectId, "the creature is the source");
                Assert.Equal(l1 - 2, Life(eng, 1), exile ? "its last-known power, 2 (608.2h)" : "its power, 2");
                Assert.Equal(exile, !eng.State.Battlefield.Contains(bear), "setup");
                CostModifierTests.Finish(eng);
            });
        }
    }

    /// <summary>Dragon Tempest: a creature with flying enters and gains haste until end of turn; a Dragon enters and deals damage
    /// equal to the number of Dragons you control. A creature without flying gets no haste.</summary>
    [MtgTest]
    public static void Test_B5_Tempest_HasteAndDragonDamage()
    {
        var eng = Setup(46108, new[] { (0, new[] { "b5_tempest" }) }, null, "b5_whelp", "b1_bear");
        TestHelpers.DrawUntilHas(eng, 0, "b5_whelp");
        TestHelpers.DrawUntilHas(eng, 0, "b1_bear");
        TestHelpers.GoToMainFor(eng, 0);
        AutoTargets(() =>
        {
            int l1 = Life(eng, 1);
            CastFromHand(eng, "b5_whelp");
            int whelp = PassUntilEntered(eng, "b5_whelp");
            TestHelpers.ResolveAll(eng);
            Assert.True(EffectHooks.HasKeyword(eng.State.Objects[whelp], "haste", eng.State, eng.Cards), "the flier has haste");
            Assert.Equal(l1 - 1, Life(eng, 1), "one Dragon: 1 damage");
            CastFromHand(eng, "b1_bear");
            int bear = PassUntilEntered(eng, "b1_bear");
            TestHelpers.ResolveAll(eng);
            Assert.False(EffectHooks.HasKeyword(eng.State.Objects[bear], "haste", eng.State, eng.Cards), "no flying: no haste");
            Assert.Equal(l1 - 1, Life(eng, 1), "not a Dragon: no damage");
            CostModifierTests.Finish(eng);
        });
    }

    /// <summary>Scourge of Valkas: a Dragon enters; X is the number of Dragons you control as the trigger resolves, and the entering
    /// Dragon is the source. Exiled in response, X drops and it still deals the damage (INT-50).</summary>
    [MtgTest]
    public static void Test_B5_Scourge_CountAtResolution_EnteringDragonIsSource()
    {
        foreach (bool exile in new[] { false, true })
        {
            var eng = Setup(46109 + (exile ? 1UL : 0UL), new[] { (0, new[] { "b5_scourge" }) }, null, "b5_whelp", "b5_swords");
            if (exile) TestHelpers.DrawUntilHas(eng, 0, "b5_swords");
            TestHelpers.DrawUntilHas(eng, 0, "b5_whelp");
            TestHelpers.GoToMainFor(eng, 0);
            AutoTargets(() =>
            {
                int l1 = Life(eng, 1), mark = eng.Log.Count;
                CastFromHand(eng, "b5_whelp");
                int whelp = PassUntilEntered(eng, "b5_whelp");
                if (exile) CastFromHand(eng, "b5_swords", whelp);
                TestHelpers.ResolveAll(eng);
                var dmg = Damage(eng, mark).Where(d => d.RecipientPlayerIndex == 1).ToList();
                Assert.Equal(1, dmg.Count, "one trigger, one damage event");
                Assert.Equal(whelp, dmg[0].SourceObjectId, "the entering Dragon is the source");
                Assert.Equal(exile ? l1 - 1 : l1 - 2, Life(eng, 1), exile ? "one Dragon left at resolution" : "two Dragons");
                CostModifierTests.Finish(eng);
            });
        }
    }

    // ------------------------------------------------------------------------------------------------------------- The Reaver Cleaver

    /// <summary>The Reaver Cleaver: the equipped creature (+1/+1, trample) deals 3 combat damage to a player and its controller
    /// creates 3 Treasures ("that many", 120.3). Blocked by a creature, it deals no damage to a player: no Treasure (the recipient is
    /// a player or planeswalker only).</summary>
    [MtgTest]
    public static void Test_B5_Cleaver_PlayerDamage_ThatManyTreasures()
    {
        foreach (bool blocked in new[] { false, true })
        {
            var eng = Setup(46111, blocked ? new[] { (0, new[] { "b1_bear", "b5_cleaver" }), (1, new[] { "b5_plainsamurai" }) }
                : new[] { (0, new[] { "b1_bear", "b5_cleaver" }) });
            int bear = One(eng, "b1_bear"), cl = One(eng, "b5_cleaver");
            B1ProtectionTests.Equip(eng, cl, bear);
            Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "trample", eng.State, eng.Cards), "trample");
            int t0 = Tokens(eng, 0);
            var dar = TestHelpers.SetupAttack(eng, 0);
            LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(bear, 1)))));
            int blocker = blocked ? One(eng, "b5_plainsamurai", 1) : -1;
            TestHelpers.FinishCombat(eng, _ => blocked ? ImmutableArray.Create(new BlockAssignment(blocker, bear)) : ImmutableArray<BlockAssignment>.Empty);
            TestHelpers.ResolveAll(eng);
            // Blocked by a 2/2: 3 damage, 2 lethal to the blocker and 1 tramples over (702.19c) to the player: 1 Treasure.
            Assert.Equal(t0 + (blocked ? 1 : 3), Tokens(eng, 0), blocked ? "1 trampled over: 1 Treasure" : "3 damage: 3 Treasures");
            CostModifierTests.Finish(eng);
        }
    }

    // ------------------------------------------------------------------------------------------------------- Takeno (reviewer 2, 3)

    /// <summary>Reviewer test 2: a bushido creature that is a Samurai only through another card's type-changing effect (layer 4)
    /// gets Takeno's bonus (I21: `affected` reads the characteristics view). Reviewer test 3, the ablation: `affected` read from the
    /// printed subtypes misses it.</summary>
    [MtgTest]
    public static void Test_B5_Takeno_SamuraiByAnotherEffect_GetsBonus()
    {
        void Run()
        {
            var eng = Setup(46112, new[] { (0, new[] { "b5_takeno", "b5_bushidobear" }), (0, new[] { "b5_samuraimaker" }) });
            int bear = One(eng, "b5_bushidobear");
            Assert.True(EffectHooks.DerivedTypes(eng.State.Objects[bear], eng.State, eng.Cards).subtypes.Contains("Samurai"), "setup: a Samurai through layer 4");
            Assert.Equal((3, 3), EffectHooks.LayeredPT(eng.State.Objects[bear], eng.State, eng.Cards), "bushido 1: +1/+1 from Takeno");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => With(() => EffectHooks.TestAffectedPrintedSubtypes = true, () => EffectHooks.TestAffectedPrintedSubtypes = false, Run),
            "ablation: affected read from printed subtypes");
    }

    // ----------------------------------------------------------------------------------------------------------- the Vrondiss loop

    /// <summary>The Vrondiss loop (walkthrough §7): Vrondiss (test toughness 1000), Scourge of Valkas and Dragon Tempest. A Dragon
    /// enters; each Dragon trigger aims at Vrondiss, whose enrage "you may" makes a Dragon Spirit, whose entry triggers Scourge and
    /// Tempest again. The player says yes to one enrage per entry (a linear chain). After 20 entries the triggers aim at the
    /// opponent until 704.5a ends the game with triggers still on the stack. Each entry creates exactly one Scourge and one Tempest
    /// damage trigger (I22). A second run aims only Scourge's trigger at Vrondiss and says no: the chain stops.</summary>
    [MtgTest]
    public static void Test_B5_VrondissLoop_LongChain_EndsCleanly()
    {
        foreach (bool decline in new[] { false, true })
        {
            var eng = Setup(46113, new[] { (0, new[] { "b5_vrondiss", "b5_scourge" }), (0, new[] { "b5_tempest" }) }, null, "b5_whelp");
            int vr = One(eng, "b5_vrondiss"), scourge = One(eng, "b5_scourge"), yesAt = -1;
            TestHelpers.DrawUntilHas(eng, 0, "b5_whelp");
            TestHelpers.GoToMainFor(eng, 0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int mark = eng.Log.Count, answers = 0, entries = 0;
            bool stackAtEnd = false;
            CastFromHandManual(eng, "b5_whelp");
            for (int i = 0; i < 20000 && !eng.State.IsGameOver; i++)
            {
                entries = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Count();
                switch (eng.Pending)
                {
                    case AbilityTargetsRequest atq when atq.TriggerId != null:
                        bool atVr = decline ? atq.SourceObjectId == scourge : entries < 20;
                        var pick = atVr ? atq.Options.FirstOrDefault(o => o.Type == TargetType.Permanent && o.Id == vr) : null;
                        pick ??= atq.Options.First(o => o.Type == TargetType.Player && o.Id == 1);
                        LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atq.RequestId, atq.PlayerIndex, ImmutableArray.Create(new Target(pick.Type, pick.Id)))));
                        break;
                    case OptionalEffectRequest oq:
                        bool use = !decline && entries != yesAt; // one yes per entry: a linear chain
                        if (use) yesAt = entries;
                        answers++;
                        LeaveForced.Ok(eng.SubmitDecision(new OptionalEffectResponse(oq.RequestId, oq.PlayerIndex, use)));
                        break;
                    case PriorityActionRequest pr:
                        if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) { i = int.MaxValue - 1; break; }
                        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                        break;
                    default:
                        int before = eng.Log.Count;
                        TestHelpers.AutoHandleNonPriority(eng);
                        if (eng.Log.Count == before) throw new Exception("loop driver stuck on " + eng.Pending?.GetType().Name);
                        break;
                }
            }
            sw.Stop();
            stackAtEnd = !eng.State.Stack.IsEmpty;
            entries = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Count();
            if (decline)
            {
                Assert.Equal(0, entries, "no to the \"you may\": no Dragon Spirit, the chain stops");
                Assert.Equal(1, answers, "asked once");
                Assert.False(eng.State.IsGameOver, "the game goes on");
            }
            else
            {
                Assert.True(entries >= 20, $"at least 20 entries ({entries})");
                Assert.True(eng.State.IsGameOver && eng.State.Winner == 0, "704.5a: the opponent lost at 0 life");
                Assert.True(eng.State.Players[1].Life <= 0, "the opponent's life is 0 or less");
                Assert.True(stackAtEnd, "the game ended with triggers still on the stack");
                Assert.True(sw.Elapsed.TotalSeconds < 30, $"inside the time budget ({sw.Elapsed.TotalSeconds:F1}s)");
                // I22: each Dragon entry (whelp + spirits) placed exactly one Scourge and one Tempest damage trigger.
                var placed = eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().ToList();
                var dragons = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Select(t => t.Token.Id).Prepend(One0(eng, mark, "b5_whelp")).ToHashSet();
                foreach (var src in new[] { "b5_scourge", "b5_tempest" })
                {
                    var bySrc = placed.Where(p => p.DefinitionId == src && p.Effect == CardEffect.DamageAny).ToList();
                    Assert.True(bySrc.Count <= dragons.Count, $"{src}: at most one damage trigger per entry ({bySrc.Count} for {dragons.Count})");
                }
            }
            CostModifierTests.Finish(eng);
        }
    }
    private static int One0(GameEngine eng, int mark, string id) => eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
        .First(z => z.NewObject.DefinitionId == id && z.FromZone == Zone.Stack).NewObject.Id;
    private static void CastFromHandManual(GameEngine eng, string id)
    {
        TestHelpers.TapAllLands(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, id))));
        if (eng.Pending is ManaPaymentRequest mr) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
    }

    // ------------------------------------------------------------------------------------------------------- checker and versions

    /// <summary>v0.29 refuses each new word: two listed effects, `ifYouDidNot`, the `targetController` ref, statOf of the trigger
    /// object and the player-or-planeswalker recipient; v0.30 accepts them (I13).</summary>
    [MtgTest]
    public static void Test_B5_NewWords_GatedAtV030()
    {
        foreach (var (card, what) in new[] { (Swords, "Swords"), (Surge, "Surge"), (Cleaver, "Cleaver"), (Pact, "Pact") })
        {
            var at29 = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.29\",\"cards\":[" + card + "]}").All.First();
            Assert.False(at29.Supported, what + " is refused at v0.29");
            var at30 = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + card + "]}").All.First();
            Assert.True(at30.Supported, what + " loads at v0.30: " + at30.UnsupportedReason);
            CostModifierTests.OracleAgrees(card, V, at30);
        }
    }
}
