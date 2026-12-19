using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.51 card batch 6b (ruling ENGINE-2026-12-19-batch6b; walkthrough 2026-12-19-batch6b §7; review
/// ENGINE-2026-12-19-61333c5-walkthrough-review; DSL v0.35): spell effects until end of turn on a target or a group (611.2c, 514.2,
/// 613.7), an effect's own condition (608.2c), dice results tables and "the result" (706.2-706.3, D86). Each scenario ends with
/// ValidateState and replay equality (CostModifierTests.Finish); each new piece has an ablation that fails its test.</summary>
public static class Batch6bTests
{
    internal const string V = "0.35";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Tgt = "{\"of\":\"permanent\",\"mode\":\"target\"}";
    private const string TgtCreature = "{\"of\":\"permanent\",\"types\":[\"Creature\"],\"mode\":\"target\"}";
    private const string TgtMine = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"mode\":\"target\"}";
    private const string Draw = "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
    private static string Card(string id, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, int p, int t, string subtypes = "\"Bear\"", string types = "\"Creature\"")
        => Card(id, types, ",\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t);
    private static string Spell(string id, string type, string? targets, string effects)
        => Card(id, "\"" + type + "\"", ",\"spell\":{" + (targets == null ? "" : "\"targets\":\"" + targets + "\",") + "\"effects\":[" + effects + "]}");
    private static string Grant(string target, params string[] kws)
        => "{\"node\":\"grantKeyword\",\"keywords\":[" + string.Join(",", kws.Select(k => "\"" + k + "\"")) + "],\"duration\":\"untilEndOfTurn\",\"target\":" + target + "}";
    private static string Pump(int p, int t, string target, string extra = "")
        => "{\"node\":\"pump\",\"power\":" + p + ",\"toughness\":" + t + ",\"duration\":\"untilEndOfTurn\",\"target\":" + target + extra + "}";
    private static string Gain(int n, bool optional = false) => "{\"node\":\"gainLife\",\"amount\":" + n + (optional ? ",\"optional\":true" : "") + ",\"target\":" + You + "}";
    private static string Row(int min, int? max, string effects) => "{\"min\":" + min + (max is int m ? ",\"max\":" + m : "") + ",\"effects\":[" + effects + "]}";
    private static string Roll(int sides, params string[] rows) => "{\"node\":\"rollDice\",\"sides\":" + sides + ",\"target\":" + You + ",\"results\":[" + string.Join(",", rows) + "]}";

    // Heroic Intervention: "Permanents you control gain hexproof and indestructible until end of turn."
    internal static readonly string Hi = Spell("b6b_hi", "Instant", null, Grant("{\"of\":\"permanent\",\"controller\":\"you\",\"mode\":\"each\"}", "hexproof", "indestructible"));
    // Call to Glory: "Untap all creatures you control. Samurai creatures you control get +1/+1 until end of turn."
    internal static readonly string Glory = Spell("b6b_glory", "Instant", null, "{\"node\":\"untap\",\"target\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"mode\":\"each\"}},"
        + Pump(1, 1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"mode\":\"each\"}"));
    // Blacksmith's Skill: "Target permanent gains hexproof and indestructible until end of turn. If it's an artifact creature, it gets +2/+2 until end of turn."
    internal static readonly string Skill = Spell("b6b_skill", "Instant", "targetPermanent", Grant(Tgt, "hexproof", "indestructible") + ","
        + Pump(2, 2, Tgt, ",\"if\":{\"condition\":\"is\",\"of\":\"target\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Artifact\",\"Creature\"]}}"));
    // Rile: "Rile deals 1 damage to target creature you control. That creature gains trample until end of turn. Draw a card."
    internal static readonly string Rile = Spell("b6b_rile", "Sorcery", "targetCreatureYouControl", "{\"node\":\"damage\",\"amount\":1,\"target\":" + TgtMine + "},"
        + "{\"node\":\"grantKeyword\",\"keyword\":\"trample\",\"duration\":\"untilEndOfTurn\",\"target\":" + TgtMine + "}," + Draw);
    // Loran's Escape: "Target artifact or creature gains hexproof and indestructible until end of turn. Scry 1."
    internal static readonly string Escape = Spell("b6b_escape", "Instant", "targetArtifactOrCreature",
        Grant("{\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"],\"mode\":\"target\"}", "hexproof", "indestructible") + ",{\"node\":\"scry\",\"count\":1,\"target\":" + You + "}");
    // "Target creature gets +3/+3 until end of turn. Draw a card." (a list spell's pump, for the 613.7 order)
    internal static readonly string Surge = Spell("b6b_surge", "Instant", "targetCreature", Pump(3, 3, TgtCreature) + "," + Draw);
    // Results tables (706.3a): a d20 with a "20+" row; a d20 with a gap (10-11: no row); a d4 whose row starts with a "you may".
    internal static readonly string Table = Spell("b6b_table", "Sorcery", null, Roll(20, Row(1, 9, Gain(1)), Row(10, 19, Draw), Row(20, null, Gain(5))));
    internal static readonly string Gap = Spell("b6b_gap", "Sorcery", null, Roll(20, Row(1, 9, Gain(1)), Row(12, null, Gain(3))));
    internal static readonly string Opt = Spell("b6b_opt", "Sorcery", null, Roll(4, Row(1, null, Gain(2, optional: true) + "," + Draw)) + "," + Gain(1));
    // Strength-Testing Hammer (equip {0} here).
    internal static readonly string Hammer = B1ProtectionTests.EquipmentCard("b6b_hammer", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"of\":\"permanent\",\"relation\":\"host\"}},"
        + "\"effects\":[{\"node\":\"rollDice\",\"sides\":6,\"target\":" + You + "},"
        + Pump(0, 0, "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}").Replace("\"power\":0", "\"power\":{\"kind\":\"diceResult\"}") + ","
        + "{\"node\":\"draw\",\"count\":1,\"target\":" + You + ",\"if\":{\"condition\":\"compare\",\"left\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"triggerObject\"},"
        + "\"op\":\"atLeast\",\"right\":{\"kind\":\"greatest\",\"stat\":\"power\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}}}}]}," + B1ProtectionTests.EquipAbility("{0}"));
    // A static pump (Blackblade-style, 613.7: its timestamp is when it was attached).
    internal static readonly string Plate = B1ProtectionTests.EquipmentCard("b6b_plate", "{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":3,\"toughness\":3,"
        + "\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\"}," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string Big = Creature("b6b_big", 9, 9); // 0.3.52 (E6c, H1): out of the Hammer's reach
    internal static readonly string Bear = Creature("b6b_bear", 2, 2), Cub = Creature("b6b_cub", 2, 2), Foe = Creature("b6b_foe", 2, 2);
    internal static readonly string Samurai = Creature("b6b_samurai", 2, 2, "\"Human\",\"Samurai\"");
    internal static readonly string Golem = Creature("b6b_golem", 3, 3, "\"Golem\"", "\"Artifact\",\"Creature\"");
    internal static readonly string Rock = Card("b6b_rock", "\"Artifact\"", "");
    internal static readonly string[] All = { Hi, Glory, Skill, Rile, Escape, Surge, Table, Gap, Opt, Hammer, Plate, Bear, Cub, Foe, Samurai, Golem, Rock, Big };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Batch6a4Tests.Db().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, Array.Empty<(int, string)>(), spells);
    private static int One(GameEngine eng, string id, int p = 0)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(O(eng, id), eng.State, eng.Cards);
    private static int Life(GameEngine eng) => eng.State.Players[0].Life;
    private static int Lib(GameEngine eng) => eng.State.Players[0].Library.Length;
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);

    /// <summary>A copy of <paramref name="id"/> in player 0's hand: one already there, else one moved from the library or the graveyard
    /// (as another effect would, the test hook), so the turn doesn't pass and "until end of turn" effects stay.</summary>
    private static int Hand(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h >= 0) return h;
        var p0 = eng.State.Players[0];
        int src = p0.Library.Concat(p0.Graveyard).FirstOrDefault(x => eng.State.Objects[x].DefinitionId == id, -1);
        if (src < 0) throw new Exception("setup: no " + id + " left");
        eng.TestMoveObject(src, Zone.Hand);
        return TestHelpers.HandCardOf(eng, 0, id);
    }
    private static void Cast(GameEngine eng, string id, int? target = null, bool resolve = true)
    {
        TestHelpers.Cast(eng, 0, Hand(eng, id), target);
        if (resolve) ResolveStack(eng);
    }
    /// <summary>Pass priority until the stack and the trigger queue are empty, without leaving the step (a combat stays in its step).</summary>
    private static void ResolveStack(GameEngine eng)
    {
        for (int i = 0; i < 200; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty && eng.Pending is PriorityActionRequest) return;
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else throw new Exception("ResolveStack stuck on " + eng.Pending?.GetType().Name);
        }
        throw new Exception("ResolveStack: no end");
    }
    private static void Equip(GameEngine eng, int equipment, int host)
    {
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, equipment, 0, host), "equip");
        ResolveStack(eng);
    }
    private static void Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0); // this turn (SetupAttack passes two turns, with their draws)
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }
    /// <summary>Roll player 1's d<paramref name="sides"/> through the seeded stream (logged rolls, I8) until the game's next roll of
    /// that die will be <paramref name="want"/>.</summary>
    private static void ForceNext(GameEngine eng, int sides, int want)
    {
        for (int i = 0; i < 500; i++)
        {
            if (eng.State.Rng.NextInt(sides).Value + 1 == want) return;
            eng.TestRollDice(1, sides);
        }
        throw new Exception("setup: the stream never reached " + want);
    }
    private static ContinuousEffectEntry Types(int id, int seq, int obj, string defId, string[]? add = null, string[]? removeSub = null, int turn = 0)
        => new(id, obj, defId, "changeTypes", 0, 0, "self", "untilEndOfTurn", null, false, seq,
            AddTypes: add?.ToImmutableArray(), RemoveSubtypes: removeSub?.ToImmutableArray(), Origin: "resolution", AffectedIds: ImmutableArray.Create(obj), CreatedTurn: turn);

    // ------------------------------------------------------------------------------------------------ 1. groups (611.2c)

    /// <summary>Heroic Intervention: permanents you control at resolution gain hexproof and indestructible (one layer-6 entry per keyword,
    /// each with its own timestamp). A creature that enters afterwards, and the opponent's creature you gain control of afterwards, don't
    /// (611.2c: the set is locked). Ablation (group set read live): the later arrivals get it, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_Group_LockedAtResolution_LaterArrivalAndStolenUnaffected()
    {
        void Run()
        {
            var eng = Setup(61101, new[] { (0, new[] { "b6b_bear" }), (1, new[] { "b6b_foe" }) }, "b6b_hi", "b6b_cub");
            int bear = One(eng, "b6b_bear"), foe = One(eng, "b6b_foe", 1);
            Cast(eng, "b6b_hi");
            Assert.True(Has(eng, bear, Keywords.Hexproof) && Has(eng, bear, Keywords.Indestructible), "your creature gains both");
            Assert.False(Has(eng, foe, Keywords.Hexproof), "the opponent's creature: not yours at resolution");
            var hi = eng.State.ContinuousEffects.Where(e => e.SourceDefId == "b6b_hi").ToList();
            Assert.Equal(2, hi.Count, "one layer-6 entry per keyword");
            Assert.True(hi[0].Timestamp != hi[1].Timestamp && hi.All(e => e.Origin == "resolution" && e.AffectedIds!.Value.Contains(bear)), "own timestamps (613.7b), locked set");
            Cast(eng, "b6b_cub");
            int cub = One(eng, "b6b_cub");
            Assert.False(Has(eng, cub, Keywords.Hexproof), "611.2c: a creature that entered after resolution is not affected");
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, foe, "b6b_foe", "setController", 0, 0, "targetCreature", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(foe), ControllerPlayer: 0, CreatedTurn: eng.State.TurnNumber));
            Assert.Equal(0, EffectHooks.DerivedController(O(eng, foe), eng.State, eng.Cards), "setup: you control the foe now");
            Assert.False(Has(eng, foe, Keywords.Hexproof), "611.2c: a permanent you gain control of later is not affected");
            CostModifierTests.Finish(eng);
        }
        Run();
        EffectHooks.TestGroupReadLive = true;
        try { Fails(Run, "ablation: group set read live"); }
        finally { EffectHooks.TestGroupReadLive = false; }
    }

    /// <summary>G3 (walkthrough review): Call to Glory untaps your creatures and gives your Samurai +1/+1; a Samurai that stops being a
    /// Samurai afterwards keeps the +1/+1 (611.2c), a Bear never had it.</summary>
    [MtgTest]
    public static void Test_B6b_G3_CallToGlory_SamuraiLosesSubtype_KeepsBonus()
    {
        var eng = Setup(61102, new[] { (0, new[] { "b6b_samurai", "b6b_bear" }) }, "b6b_glory");
        int sam = One(eng, "b6b_samurai"), bear = One(eng, "b6b_bear");
        Hand(eng, "b6b_glory");
        Attack(eng, sam, bear);
        ResolveStack(eng);
        Assert.True(O(eng, sam).Tapped && O(eng, bear).Tapped, "setup: both tapped by attacking");
        Cast(eng, "b6b_glory");
        Assert.False(O(eng, sam).Tapped || O(eng, bear).Tapped, "701.26b: all creatures you control untap");
        Assert.Equal((3, 3), PT(eng, sam), "the Samurai gets +1/+1");
        Assert.Equal((2, 2), PT(eng, bear), "the Bear doesn't");
        eng.TestCreateEffect((id, seq) => Types(id, seq, sam, "b6b_samurai", removeSub: new[] { "Samurai" }, turn: eng.State.TurnNumber));
        Assert.False(EffectHooks.DerivedTypes(O(eng, sam), eng.State, eng.Cards).subtypes.Contains("Samurai"), "setup: no longer a Samurai");
        Assert.Equal((3, 3), PT(eng, sam), "G3, 611.2c: the locked set keeps it: still +1/+1");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 2. cleanup (514.2)

    /// <summary>Heroic Intervention's effects end in the cleanup step: hexproof and indestructible gone next turn, each expiry logged with
    /// its rule. Ablation (expiry skipped): the keywords stay, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_UntilEndOfTurn_EndsAtCleanup()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61103, new[] { (0, new[] { "b6b_bear" }) }, "b6b_hi");
            int bear = One(eng, "b6b_bear");
            Cast(eng, "b6b_hi");
            var ids = eng.State.ContinuousEffects.Where(e => e.SourceDefId == "b6b_hi").Select(e => e.Id).ToHashSet();
            Assert.True(Has(eng, bear, Keywords.Hexproof), "setup: granted");
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.NoExpiry : GameEngine.B6bAblation.None;
            int turn = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn && e.Pending is PriorityActionRequest);
            Assert.False(Has(eng, bear, Keywords.Hexproof) || Has(eng, bear, Keywords.Indestructible), "514.2: gone after cleanup");
            var exp = eng.Log.OfType<ContinuousExpiredEvent>().Where(x => ids.Contains(x.EffectId)).ToList();
            Assert.Equal(2, exp.Count, "both expiries logged");
            Assert.True(exp.All(x => x.Reason.Contains("514.2")), "with the rule");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: expiry skipped");
    }

    // ------------------------------------------------------------------------------------------------ 3. layer 7c order (613.7)

    /// <summary>613.7: a spell's pump and a static pump apply in timestamp order, read from the layer module's ordered list. Static
    /// first (the Plate attached, then the spell), and spell first (the spell, then the Plate attached: 613.7e, its timestamp is the
    /// attachment). Ablation (timestamp order reversed): the order reads backwards, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_Layer7c_SpellAndStaticPump_TimestampOrder_BothWays()
    {
        void Run()
        {
            var eng = Setup(61104, new[] { (0, new[] { "b6b_bear", "b6b_cub", "b6b_plate" }) }, "b6b_surge");
            int bear = One(eng, "b6b_bear"), cub = One(eng, "b6b_cub"), plate = One(eng, "b6b_plate");
            Equip(eng, plate, bear);
            Cast(eng, "b6b_surge", bear);
            var order = EffectHooks.Layer7Order(O(eng, bear), eng.State, eng.Cards).Select(e => e.SourceDefId).ToList();
            Assert.Equal("b6b_plate,b6b_surge", string.Join(",", order), "static first, then the spell (613.7)");
            Assert.Equal((8, 8), PT(eng, bear), "2/2 +3/+3 +3/+3");
            Cast(eng, "b6b_surge", cub);
            Equip(eng, plate, cub);
            order = EffectHooks.Layer7Order(O(eng, cub), eng.State, eng.Cards).Select(e => e.SourceDefId).ToList();
            Assert.Equal("b6b_surge,b6b_plate", string.Join(",", order), "the spell first, then the static attached later (613.7e)");
            Assert.Equal((5, 5), PT(eng, bear), "the bear keeps its spell pump, the Plate moved");
            CostModifierTests.Finish(eng);
        }
        Run();
        EffectHooks.TestReverseTimestampOrder = true;
        try { Fails(Run, "ablation: timestamp order reversed"); }
        finally { EffectHooks.TestReverseTimestampOrder = false; }
    }

    // ------------------------------------------------------------------------------------------------ 4. an effect's condition (608.2c)

    /// <summary>Blacksmith's Skill: an artifact creature gets +2/+2 as well; a noncreature artifact gets the keywords only; a creature
    /// that became an artifact creature after the spell was cast gets +2/+2 (the condition is read as the effect is reached; Wizards
    /// ruling 2021-06-18). Ablation (`if` ignored): the noncreature artifact gets a pump entry, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_BlacksmithsSkill_IfArtifactCreature()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61105, new[] { (0, new[] { "b6b_golem", "b6b_rock", "b6b_bear" }) }, "b6b_skill");
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.IfIgnored : GameEngine.B6bAblation.None;
            int golem = One(eng, "b6b_golem"), rock = One(eng, "b6b_rock"), bear = One(eng, "b6b_bear");
            bool Pumped(int id) => eng.State.ContinuousEffects.Any(e => e.SourceDefId == "b6b_skill" && e.Node == "modifyPT" && e.AffectedIds!.Value.Contains(id));
            Cast(eng, "b6b_skill", golem);
            Assert.Equal((5, 5), PT(eng, golem), "an artifact creature: +2/+2");
            Assert.True(Has(eng, golem, Keywords.Hexproof) && Has(eng, golem, Keywords.Indestructible), "and both keywords");
            Cast(eng, "b6b_skill", rock);
            Assert.True(Has(eng, rock, Keywords.Hexproof) && Has(eng, rock, Keywords.Indestructible), "a noncreature artifact gains the keywords");
            Assert.False(Pumped(rock), "608.2c: not an artifact creature: no +2/+2");
            Cast(eng, "b6b_skill", bear, resolve: false);
            eng.TestCreateEffect((id, seq) => Types(id, seq, bear, "b6b_bear", add: new[] { "Artifact" }, turn: eng.State.TurnNumber));
            ResolveStack(eng);
            Assert.Equal((4, 4), PT(eng, bear), "became an artifact creature after casting: +2/+2 (read at resolution)");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: if ignored");
    }

    /// <summary>Rile: the damage to the target is prevented (Shieldwyrm prevents 1), and the trample and the draw still happen (the
    /// effects aren't conditional on each other, 608.2c). With the target gone, the spell does nothing (608.2b): no draw.</summary>
    [MtgTest]
    public static void Test_B6b_Rile_PreventedStillTrample_TargetGoneNoDraw()
    {
        var eng = Setup(61106, new[] { (0, new[] { "b2_shieldwyrm", "b6b_bear" }) }, "b6b_rile");
        int wyrm = One(eng, "b2_shieldwyrm"), bear = One(eng, "b6b_bear");
        Hand(eng, "b6b_rile");
        int lib = Lib(eng);
        Cast(eng, "b6b_rile", wyrm);
        Assert.Equal(0, O(eng, wyrm).Damage, "the 1 damage is prevented");
        Assert.True(Has(eng, wyrm, Keywords.Trample), "trample all the same");
        Assert.Equal(lib - 1, Lib(eng), "and a card drawn");
        Hand(eng, "b6b_rile");
        lib = Lib(eng);
        Cast(eng, "b6b_rile", bear, resolve: false);
        eng.TestMoveObject(bear, Zone.Graveyard);
        ResolveStack(eng);
        Assert.Equal(lib, Lib(eng), "608.2b: the target gone, the spell does nothing: no draw");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Last().Outcome == SpellOutcome.Fizzle, "it fizzled");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Loran's Escape targets an artifact or a creature of any controller (a noncreature artifact of yours, a creature of the
    /// opponent's): both gain hexproof and indestructible, and the caster scries 1 each time.</summary>
    [MtgTest]
    public static void Test_B6b_LoransEscape_ArtifactOrCreature_AnyController()
    {
        var eng = Setup(61107, new[] { (0, new[] { "b6b_rock" }), (1, new[] { "b6b_foe" }) }, "b6b_escape");
        int rock = One(eng, "b6b_rock"), foe = One(eng, "b6b_foe", 1);
        Cast(eng, "b6b_escape", rock);
        Cast(eng, "b6b_escape", foe);
        Assert.True(Has(eng, rock, Keywords.Hexproof) && Has(eng, rock, Keywords.Indestructible), "your noncreature artifact");
        Assert.True(Has(eng, foe, Keywords.Hexproof) && Has(eng, foe, Keywords.Indestructible), "the opponent's creature");
        Assert.Equal(2, eng.Log.OfType<LibraryScriedEvent>().Count(), "scry 1, twice");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 5. results tables (706.3a, D86)

    /// <summary>A d20 table picks the row at each boundary: 1 and 9 (1-9: gain 1), 10 (10-19: draw), 20 (20+: gain 5); a table with a gap
    /// (10-11) does nothing on 10 and the "12+" row on 12. The die is forced through the seeded stream; each roll is logged. Ablation
    /// (row read one off): 9 reads the 10-19 row, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_ResultsTable_PicksRowAtBoundaries()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61108, Array.Empty<(int, string[])>(), "b6b_table", "b6b_gap");
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.RowOffByOne : GameEngine.B6bAblation.None;
            void One_(string spell, int want, int life, int draws)
            {
                Hand(eng, spell);
                ForceNext(eng, 20, want);
                int l0 = Life(eng), d0 = Lib(eng);
                Cast(eng, spell);
                Assert.Equal(want, eng.Log.OfType<DiceRolledEvent>().Last().Results.Single(), $"{spell}: the roll is the forced {want}");
                Assert.Equal(l0 + life, Life(eng), $"{spell} on {want}: life");
                Assert.Equal(d0 - draws, Lib(eng), $"{spell} on {want}: draws");
            }
            One_("b6b_table", 1, 1, 0);
            One_("b6b_table", 9, 1, 0);
            One_("b6b_table", 10, 0, 1);
            One_("b6b_table", 20, 5, 0);
            One_("b6b_gap", 10, 0, 0);
            One_("b6b_gap", 12, 3, 0);
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: row off by one");
    }

    /// <summary>I18: a "you may" inside a table's row pauses; the answer resumes the same row (its draw follows), then the effect after
    /// the table. Ablation (the row not spliced): no question is asked, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_ResultsTable_PauseInRow_ResumesSameRow()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61109, Array.Empty<(int, string[])>(), "b6b_opt");
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.SpliceDropped : GameEngine.B6bAblation.None;
            Hand(eng, "b6b_opt");
            int l0 = Life(eng), d0 = Lib(eng);
            var saved = TestHelpers.AutoOptionalUse;
            TestHelpers.AutoOptionalUse = null;
            try
            {
                TestHelpers.Cast(eng, 0, Hand(eng, "b6b_opt"));
                OptionalEffectRequest? q = null;
                for (int i = 0; i < 60 && q == null; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is OptionalEffectRequest oq) q = oq;
                    else if (eng.State.Stack.IsEmpty) break;
                    else if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                }
                Assert.True(q != null, "the row's \"you may\" asks");
                Assert.Equal(1, eng.Log.OfType<DiceRolledEvent>().Count(), "after the roll");
                Assert.Equal(l0, Life(eng), "nothing else yet");
                Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay at the pause");
                LeaveForced.Ok(eng.SubmitDecision(new OptionalEffectResponse(q!.RequestId, 0, true)));
            }
            finally { TestHelpers.AutoOptionalUse = saved; }
            ResolveStack(eng);
            Assert.Equal(l0 + 3, Life(eng), "gain 2 (the row), then gain 1 (after the table)");
            Assert.Equal(d0 - 1, Lib(eng), "the row's draw after the answer");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: row not spliced");
    }

    // ------------------------------------------------------------------------------------------------ 6. "the result" and compare (706.2, 608.2h)

    /// <summary>Strength-Testing Hammer: the equipped creature attacks, the d6 is rolled, the creature gets +X/+0 where X is the final
    /// result (a stubbed +1 modifier, 706.2), then you draw (its power is the greatest). Ablation (the natural face read): X is one
    /// short, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_Hammer_PlusXIsTheFinalResult_ThenDraw()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61110, new[] { (0, new[] { "b6b_bear", "b6b_hammer" }), (1, new[] { "b6b_foe" }) });
            int bear = One(eng, "b6b_bear"), hammer = One(eng, "b6b_hammer");
            Equip(eng, hammer, bear);
            eng.TestDiceResultModifier = 1;
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.ResultFromNatural : GameEngine.B6bAblation.None;
            int d0 = Lib(eng);
            Attack(eng, bear);
            ResolveStack(eng);
            int roll = eng.Log.OfType<DiceRolledEvent>().Last().Results.Single();
            Assert.Equal((2 + roll + 1, 2), PT(eng, bear), "+X/+0, X = the final result (natural " + roll + " + 1)");
            Assert.Equal(d0 - 1, Lib(eng), "the greatest power (or tied): draw");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: natural face read");
    }

    /// <summary>0.3.52 (E6c, PR 27 review H1): the Hammer's compare comes out false while the creature is still on the battlefield: a 9/9
    /// elsewhere is the greatest power, so +X/+0 (at most 2+6) does not reach it and nothing is drawn (608.2c; "if its power is greatest").
    /// Ablation IfIgnored (the compare always held): the card is drawn, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_Hammer_CompareFalse_NoDraw()
    {
        void Run(bool ablate)
        {
            var eng = Setup(61112, new[] { (0, new[] { "b6b_bear", "b6b_hammer" }), (1, new[] { "b6b_big" }) });
            int bear = One(eng, "b6b_bear"), hammer = One(eng, "b6b_hammer");
            Equip(eng, hammer, bear);
            eng.TestB6bAblation = ablate ? GameEngine.B6bAblation.IfIgnored : GameEngine.B6bAblation.None;
            int d0 = Lib(eng);
            Attack(eng, bear);
            ResolveStack(eng);
            Assert.True(eng.State.Objects[bear].Zone == Zone.Battlefield, "the creature is still on the battlefield");
            Assert.True(PT(eng, bear).Item1 < 9, "+X/+0 does not reach the 9/9");
            Assert.Equal(d0, Lib(eng), "the compare is false: no draw");
            CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation: the compare always held");
    }

    /// <summary>INT (608.2h): the Hammer's creature leaves before the trigger resolves: no +X/+0 (a new object, 400.7), and the draw
    /// compares its last-known power (2) with the greatest among creatures on the battlefield (the foe's 2): tied, draw. Ablation
    /// (no last-known information: 0): no draw, and the test fails.</summary>
    [MtgTest]
    public static void Test_B6b_Hammer_CreatureGone_LastKnownPower()
    {
        void Run()
        {
            var eng = Setup(61111, new[] { (0, new[] { "b6b_bear", "b6b_hammer" }), (1, new[] { "b6b_foe" }) });
            int bear = One(eng, "b6b_bear"), hammer = One(eng, "b6b_hammer");
            Equip(eng, hammer, bear);
            int d0 = Lib(eng);
            Attack(eng, bear);
            TestHelpers.AutoHandleNonPriority(eng);
            Assert.True(eng.State.Stack.Any(s => s.DefinitionId == "b6b_hammer"), "setup: the trigger is on the stack");
            eng.TestMoveObject(bear, Zone.Graveyard);
            ResolveStack(eng);
            Assert.False(eng.State.ContinuousEffects.Any(e => e.SourceDefId == "b6b_hammer"), "the creature left: no pump (400.7)");
            Assert.Equal(d0 - 1, Lib(eng), "608.2h: last-known power 2 vs the foe's 2: draw");
            CostModifierTests.Finish(eng);
        }
        Run();
        Amounts.TestAblation = Amounts.Ablation.NoLastKnown;
        try { Fails(Run, "ablation: no last-known information"); }
        finally { Amounts.TestAblation = Amounts.Ablation.None; }
    }

    // ------------------------------------------------------------------------------------------------ 7. G1 (PR 25 review)

    /// <summary>G1: "scry X, where X is the number of artifacts you control" with two artifacts asks for two cards (the top two).</summary>
    [MtgTest]
    public static void Test_B6b_G1_ComputedScryCount_AsksThatMany()
    {
        var eng = Setup(61112, new[] { (0, new[] { "b6b_rock", "b6b_rock" }) }, "b64_seerx");
        Assert.Equal(2, eng.State.Battlefield.Count(x => O(eng, x).DefinitionId == "b6b_rock" && O(eng, x).ControllerIndex == 0), "setup: two artifacts");
        bool saved = TestHelpers.AutoScry;
        TestHelpers.AutoScry = false;
        try
        {
            TestHelpers.Cast(eng, 0, Hand(eng, "b64_seerx"));
            ScryRequest? q = null;
            for (int i = 0; i < 60 && q == null; i++)
            {
                TestHelpers.AutoHandleNonPriority(eng);
                if (eng.Pending is ScryRequest sq) q = sq;
                else if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) break;
                else if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            }
            Assert.True(q != null, "a scry request");
            Assert.Equal(2, q!.Count, "X = 2 artifacts: scry 2");
            Assert.True(q.Cards.SequenceEqual(eng.State.Players[0].Library.Take(2)), "the top two cards");
            LeaveForced.Ok(eng.SubmitDecision(new ScryResponse(q.RequestId, 0, q.Cards, ImmutableArray<int>.Empty)));
        }
        finally { TestHelpers.AutoScry = saved; }
        ResolveStack(eng);
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 8. the checker's refusals

    /// <summary>v0.35 shapes are refused at v0.34 with the old verdicts; table and `if` misuse is refused by name.</summary>
    [MtgTest]
    public static void Test_B6b_Checker_Refusals()
    {
        string Why(string card, string v = V)
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.Single();
            return d.Supported ? "" : d.UnsupportedReason ?? "?";
        }
        Assert.Equal("", Why(Skill), "Blacksmith's Skill at v0.35");
        Assert.True(Why(Skill, "0.34") != "", "an effect's 'if' is not v0.34");
        Assert.True(Why(Glory, "0.34") != "", "untap in a spell is not v0.34");
        Assert.True(Why(Hi, "0.34") != "", "a spell's group is not v0.34");
        Assert.True(Why(Table, "0.34") != "", "results is not v0.34");
        Assert.True(Why(Spell("b6b_x1", "Sorcery", null, Roll(6, Row(1, 4, Gain(1)), Row(4, 6, Gain(2))))).Contains("overlap"), "rows overlap");
        Assert.True(Why(Spell("b6b_x2", "Sorcery", null, Roll(6, Row(1, 7, Gain(1))))).Contains("sides"), "a row beyond the die");
        Assert.True(Why(Spell("b6b_x3", "Sorcery", null, Roll(6, Row(1, null, Gain(1))) + "," + Gain(1).Replace("{\"node\":\"gainLife\"", "{\"node\":\"gainLife\",\"ifYouDid\":true"))) != "",
            "ifYouDid after a table");
        Assert.True(Why(Spell("b6b_x4", "Sorcery", null, Pump(0, 0, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"mode\":\"each\"}").Replace("\"power\":0", "\"power\":{\"kind\":\"diceResult\"}"))) != "",
            "diceResult with no roll before it");
        Assert.True(Why(Spell("b6b_x5", "Sorcery", null, Gain(1).Replace("\"amount\":1", "\"amount\":1,\"if\":{\"condition\":\"is\",\"of\":\"target\",\"selector\":{\"of\":\"permanent\"}}") + "," + Draw)) != "",
            "'is' of target with no target");
    }
}
