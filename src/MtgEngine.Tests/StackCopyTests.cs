using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.LastingCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Copying triggered abilities, new targets for what is on the stack, and a number added to a roll: Strionic Resonator, Wyll's Reversal (707.10, 115.7d-f, 706.2; D116; ruling
/// ENGINE-2026-12-26-stack-copies, rows 1 to 4). Every scenario ends with Finish: ValidateState and replay.</summary>
public static class StackCopyTests
{
    internal const string Strionic = "strionic_resonator", Wylls = "wylls_reversal", Gains = "s_gain", Shot = "s_shot", Tap = "s_tap", Foe = "s_foe", Twist = "s_twist", Swat = "s_swat", Many = "s_many";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}", Any = "{\"mode\":\"target\",\"of\":\"any\"}", Item = "{\"mode\":\"target\",\"of\":\"spellOrAbility\"}", ItemT = "{\"mode\":\"target\",\"of\":\"spellOrAbility\",\"withTargets\":true}",
        Change = "{\"node\":\"chooseNewTargets\",\"target\":" + ItemT + "}", CopyIt = "{\"node\":\"copySpell\",\"target\":" + ItemT + ",\"newTargets\":\"choose\"}",
        Plus = "\"plus\":{\"kind\":\"greatest\",\"stat\":\"power\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}";
    private static string GainLife(int n, string more = "") => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + more + "}";
    private static string On(string trigger, string effects, string more = "") => "{\"kind\":\"triggered\",\"trigger\":" + trigger + more + ",\"effects\":[" + effects + "]}";
    private static string Enters(string effects, string more = "") => On("{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}", effects, more);
    private static string Elf(string id, int p, int t, string abilities = "", string keywords = "\"flash\"") => C(id, "Creature", "{0}", Body("Elf", p, t, ",\"keywords\":[" + keywords + "],\"abilities\":[" + abilities + "]"));
    private static string Spell(string id, string targets, string effects, string cost = "{0}") => C(id, "Instant", cost, ",\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}");
    private static string Roll(string rows) => "{\"node\":\"rollDice\",\"sides\":20,\"target\":" + You + "," + Plus + ",\"results\":[" + rows + "]}";
    private static readonly string[] Extra =
    {
        Elf(Gains, 1, 1, Enters(GainLife(3))), Elf(Shot, 1, 1, Enters("{\"node\":\"damage\",\"amount\":2,\"target\":" + Any + "}")),
        Elf(Tap, 1, 1, Enters("{\"node\":\"tap\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"eachOpponent\",\"quantity\":{\"kind\":\"upTo\",\"n\":1}}}")),
        Elf(Foe, 1, 1, Enters("{\"node\":\"damage\",\"amount\":2,\"target\":{\"mode\":\"target\",\"of\":\"player\",\"controller\":\"opponent\"}}")),
        Elf("s_pay", 1, 1, Enters("{\"node\":\"pay\",\"mana\":\"{1}\",\"optional\":true}," + GainLife(3, ",\"ifYouDid\":true"))), Elf("s_may", 1, 1, Enters("{\"node\":\"draw\",\"count\":1,\"optional\":true,\"target\":" + You + "}")),
        Elf("s_if", 1, 1, Enters(GainLife(3), ",\"interveningIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]}}")),
        Elf("s_hurt", 2, 9, On("{\"on\":\"isDealtDamage\",\"source\":{\"self\":true}}", "{\"node\":\"damage\",\"amount\":{\"kind\":\"eventAmount\"},\"target\":" + Any + "}")),
        Spell("s_bolt", "targetCreature", "{\"node\":\"damage\",\"amount\":4,\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}"),
        Spell(Many, "x", "", "{X}").Replace("\"targets\":\"x\",\"effects\":[]", "\"modes\":{\"least\":1,\"most\":1,\"list\":[{\"targets\":\"targetArtifactOrEnchantment\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"],\"quantity\":{\"kind\":\"upTo\",\"n\":{\"kind\":\"x\"}}}}]},{\"effects\":[" + GainLife(2) + "]}]}"),
        Spell(Twist, StackCopies.WithTargets, Roll("{\"min\":1,\"effects\":[" + Change + "," + CopyIt + "]}")), Spell(Swat, StackCopies.SpellOrAbility, "{\"node\":\"chooseNewTargets\",\"target\":" + Item + "}"),
        C("s_sees", "Enchantment", "{0}", ",\"abilities\":[" + On("{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Enchantment\"],\"controller\":\"you\"}}", GainLife(1)) + "]"),
        C("s_aura", "Enchantment", "{0}", ",\"subtypes\":[\"Aura\"],\"abilities\":[" + AuraTests.Enchant(AuraTests.Creature) + ",{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\"}]"),
        Elf("s_four", 4, 4, "", ""), Elf("s_five", 5, 5, "", ""), Elf("s_six", 6, 6, "", ""), Elf("s_cursed", -1, 2, "", ""), C("s_pot", "Artifact", "{0}", ""),
        C("s_keep", "Artifact", "{0}", ",\"abilities\":[" + WardTests.Ward("{2}") + "]"), Elf("s_dwarf", 1, 1, Enters(GainLife(3))).Replace("Elf", "Dwarf"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = AuraTests.Db().All.Concat(WardTests.Db().All).Concat(CombatCards.Db().All).Concat(MonarchTests.Db().All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { "stackcopy-strionic-resonator", "stackcopy-wylls-reversal", "class-barbarian", "e10-vexing-puzzlebox", "b6a3-banishing", "e8a-bifur" }.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.48\",\"cards\":[" + string.Join(",", Extra) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ the game
    /// <summary>Player 0's main phase with six Plateaus; every deck holds the test cards named in <paramref name="hand"/>.</summary>
    internal static GameEngine Game(int players, (int P, string Id)[] perms, params string[] hand)
    { var eng = BoardOn(Db(), 7, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, hand); Rested(eng); return eng; }
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static int P(int player) => -1 - player;
    private static Target T(IEnumerable<TargetOption> options, int id, Target? had = null)
        => id < 0 ? new Target(TargetType.Player, -1 - id) : options.FirstOrDefault(o => o.Id == id && o.Type != TargetType.Player) is { } o ? new Target(o.Type, id) : new Target(had?.Type is { } k and not TargetType.Player ? k : TargetType.Permanent, id);
    /// <summary>That player casts the creature; its trigger, with these targets where it asks, is on the stack. Its stack id.</summary>
    internal static int Trig(GameEngine eng, int p, string id, params int[] targets)
    {
        CastFree(eng, p, id);
        for (LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest || Triggered(e, id, p)); eng.Pending is AbilityTargetsRequest q; LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest || Triggered(e, id, p)))
            Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, targets.Select(t => T(q.Options, t)).Where(t => q.Options.Any(o => o.Type == t.Type && o.Id == t.Id)).ToImmutableArray())));
        return eng.State.Stack.Last(i => i.DefinitionId == id).StackId;
    }
    private static bool Triggered(GameEngine e, string id, int? p = null) => e.Pending is PriorityActionRequest && e.State.Stack.Any(i => i.DefinitionId == id && i.Kind == StackItemKind.TriggeredAbility && (p == null || i.ControllerIndex == p));
    private static void Copy(GameEngine eng, int stackId, int p = 0) { PassTo(eng, p); Ok(ActivatedAbilityTests.Act(eng, p, One(eng, Strionic, p), 0, stackId)); }
    /// <summary>Runs until new targets are asked for; null: the stack emptied, or <paramref name="gone"/> left it, first.</summary>
    internal static ChooseCopyTargetsRequest? Asked(GameEngine eng, string? gone = null)
    {
        bool was = TestHelpers.AutoAnswerChooseCopyTargets; TestHelpers.AutoAnswerChooseCopyTargets = false;
        try { LeaveForced.Until(eng, e => e.Pending is ChooseCopyTargetsRequest || (gone == null ? e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty : e.State.Stack.All(i => i.DefinitionId != gone))); } finally { TestHelpers.AutoAnswerChooseCopyTargets = was; }
        return eng.Pending as ChooseCopyTargetsRequest;
    }
    private static ChooseCopyTargetsRequest Ask(GameEngine eng) => Asked(eng) ?? throw new Exception("no new targets are asked for");
    private static SubmitResult Say(GameEngine eng, params int[] ids)
    { var q = Ask(eng); return eng.SubmitDecision(new ChooseCopyTargetsResponse(q.RequestId, q.PlayerIndex, ids.Select((x, i) => T(q.Options, x, q.Current is { } c && i < c.Length ? c[i] : null)).ToImmutableArray())); }
    private static void Choose(GameEngine eng, params int[] ids) => Ok(Say(eng, ids));
    private static void No(GameEngine eng, string what, params int[] ids) { var r = Say(eng, ids); Assert.True(!r.Ok, what + ": refused"); }
    /// <summary>The next dice rolled show these numbers (the state of the random stream is stated by a roll's event).</summary>
    internal static void Rig(GameEngine eng, int sides, params int[] want)
    {
        for (ulong s = 1; ; s++)
        {
            var rng = new RngState(s); bool all = true;
            foreach (int w in want) { var (v, next) = rng.NextInt(sides); rng = next; if (v + 1 != w) { all = false; break; } }
            if (all) { eng.TestFact(new DiceRolledEvent(0, 0, sides, ImmutableArray.Create(1), s), keepQuestion: true); return; }
        }
    }
    private static int Copies(GameEngine eng) => eng.Log.OfType<AbilityCopiedEvent>().Count();
    private static List<TargetsChangedEvent> Changes(GameEngine eng) => eng.Log.OfType<TargetsChangedEvent>().ToList();
    private static int Queued(GameEngine eng, string def) => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == def);
    private static bool Offers(ChooseCopyTargetsRequest q, int id) => q.Options.Any(o => id < 0 ? o.Type == TargetType.Player && o.Id == -1 - id : o.Type != TargetType.Player && o.Id == id);
    private static StackItem Item_(GameEngine eng, int sid) => eng.State.Stack.Single(i => i.StackId == sid);
    private static void With(StackCopies.Ablation a, Action run, string what) { run(); StackCopies.TestAblation = a; try { B1ProtectionTests.Fails(run, what); } finally { StackCopies.TestAblation = 0; } }

    // ------------------------------------------------------------------ the cards
    [MtgTest]
    public static void Test_Cards_LoadAndSay()
    {
        LoadsAndSays("stackcopy-strionic-resonator", "{2}, {T}: Copy target triggered ability you control. You may choose new targets for the copy.");
        LoadsAndSays("stackcopy-wylls-reversal", "Choose target spell or ability with one or more targets. Roll a d20 and add the greatest power among creatures you control.", "1-14 | You may choose new targets for that spell or ability.",
            "15+ | You may choose new targets for that spell or ability. Copy that spell or ability. You may choose new targets for the copy.");
    }

    /// <summary>What the engine doesn't do is refused, by the loader and by the oracle: the unit's parts one at a time.</summary>
    [MtgTest]
    public static void Test_NewWords_Refusals()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Not(string what, string card)
        { bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.48\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, "0.48").Supported; if (loads || says) wrong.Add($"{what}: loader {loads}, oracle {says}"); }
        string Row(string range, string effects) => "{" + range + ",\"effects\":[" + effects + "]}";
        void Rolls(string what, string rows) => Not(what, Spell("s_miss", StackCopies.WithTargets, Roll(rows)));
        string Uses(string target, string more = "") => C("s_miss", "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"copySpell\",\"newTargets\":\"choose\",\"target\":" + target + "}" + more + "]}]");
        Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.48\",\"cards\":[" + Uses("{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"triggered\",\"controller\":\"you\"}") + "]}").All.First().Supported, "the control loads");
        Not("an ability anyone controls", Uses("{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"triggered\"}")); Not("an activated ability", Uses("{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"activated\",\"controller\":\"you\"}"));
        Not("then draw", Uses("{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"triggered\",\"controller\":\"you\"}", ",{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}"));
        Not("the same targets", Uses("{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"triggered\",\"controller\":\"you\"}").Replace("\"choose\"", "\"same\""));
        Not("the wrong word above", Spell("s_miss", "targetSpell", "{\"node\":\"chooseNewTargets\",\"target\":" + Item + "}")); Not("copying without choosing first", Spell("s_miss", StackCopies.WithTargets, CopyIt));
        Rolls("no rows", ""); Rolls("rows that overlap", Row("\"min\":1,\"max\":14", Change) + "," + Row("\"min\":14", Change)); Rolls("a row after the open one", Row("\"min\":1", Change) + "," + Row("\"min\":30", Change)); Rolls("a row upside down", Row("\"min\":9,\"max\":3", Change));
        Rolls("a row from 0", Row("\"min\":0", Change)); Rolls("the copy first", Row("\"min\":1", CopyIt + "," + Change)); Rolls("another effect", Row("\"min\":1", GainLife(1)));
        Not("a roll with another number added", Spell("s_miss", StackCopies.WithTargets, Roll(Row("\"min\":1", Change)).Replace("\"stat\":\"power\"", "\"stat\":\"toughness\"")));
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ Strionic Resonator (707.10)
    /// <summary>A trigger without a target: twice the life, one trigger; the copy goes above the original and isn't "triggered" or put there as a trigger. The source left (113.7a): nothing changes.</summary>
    [MtgTest]
    public static void Test_Strionic_NoTarget_SourceGone()
    {
        void Run()
        {
            var eng = Game(2, new[] { (0, Strionic) }, Gains); int life = Life(eng, 0), t = Trig(eng, 0, Gains); Copy(eng, t); eng.TestMoveObject(One(eng, Gains, 0), Zone.Graveyard);
            Assert.True(Asked(eng, Strionic) == null, "nothing to choose"); var top = eng.State.Stack[^1];
            Assert.Equal((2, Gains, StackItemKind.TriggeredAbility, 0, t), (eng.State.Stack.Length, top.DefinitionId, top.Kind, top.ControllerIndex, eng.Log.OfType<AbilityCopiedEvent>().Single().SourceStackId), "the copy, above it");
            Settle(eng); Assert.Equal((life + 6, 1, 1), (Life(eng, 0), Queued(eng, Gains), Copies(eng)), "3 and 3"); Finish(eng);
        }
        Run();
    }

    /// <summary>603.2d, 707.10: "triggers an additional time" makes the ability trigger twice; a copy of one of them didn't trigger, so there is one copy.</summary>
    [MtgTest]
    public static void Test_Strionic_CopyDoesNotTrigger()
    {
        void Run()
        {
            var eng = Game(2, new[] { (0, Strionic), (0, "s_pot"), (0, "bifur_melodic_rider") }, "s_dwarf"); int life = Life(eng, 0), t = Trig(eng, 0, "s_dwarf"); LeaveForced.Until(eng, e => e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest);
            Assert.Equal(2, Queued(eng, "s_dwarf"), "triggered twice"); Copy(eng, t); Settle(eng); Assert.Equal((life + 9, 1, 2), (Life(eng, 0), Copies(eng), Queued(eng, "s_dwarf")), "two and one copy"); Finish(eng);
        }
        With(StackCopies.Ablation.CountsAsTrigger, Run, "the copy counts as a trigger");
    }

    /// <summary>A trigger with a target: the question names the copy's present target; another is chosen, the original keeps its own. An empty answer keeps it, and so does naming it again.</summary>
    [MtgTest]
    public static void Test_Strionic_OneTarget()
    {
        foreach (var (answer, lost) in new[] { (new[] { P(0) }, (2, 2)), (Array.Empty<int>(), (0, 4)), (new[] { P(1) }, (0, 4)) })
        {
            var eng = Game(2, new[] { (0, Strionic) }, Shot); int mine = Life(eng, 0), theirs = Life(eng, 1), t = Trig(eng, 0, Shot, P(1)); Copy(eng, t); var q = Ask(eng);
            Assert.True(q.PlayerIndex == 0 && !q.Original && q.Count == 1 && q.SourceStackId == t && q.Current!.Value.Single() == new Target(TargetType.Player, 1) && Offers(q, One(eng, Shot, 0)), $"the question: {q}");
            No(eng, "two for one", P(0), P(1)); No(eng, "a land", One(eng, "plateau", 0)); Choose(eng, answer); Settle(eng);
            Assert.Equal((mine - lost.Item1, theirs - lost.Item2, 0), (Life(eng, 0), Life(eng, 1), Changes(eng).Count), "2 each"); Finish(eng);
        }
    }

    /// <summary>115.1: only a triggered ability on the stack that its user controls, whoever controls its source: not a spell, an activated ability, or an opponent's trigger.</summary>
    [MtgTest]
    public static void Test_Strionic_WhatItTargets()
    {
        var eng = Game(2, new[] { (0, Strionic), (0, "w_gun"), (0, "w_bear") }, Gains, "w_zap");
        int theirs = Trig(eng, 1, Gains), mine = Trig(eng, 0, Gains); CastFree(eng, 0, "w_zap"); Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, "w_gun", 0), 0, One(eng, "w_bear", 0))); Steal(eng, One(eng, Gains, 0), 1);
        PassTo(eng, 0); Ok(ModesTests.Start(eng, 0, One(eng, Strionic, 0), 0)); var q = (AbilityTargetsRequest)eng.Pending!;
        Assert.Equal($"{mine}", string.Join(",", q.Options.Select(o => o.Id)), "one of the four things on the stack");
        Assert.True(!eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.StackItem, theirs)))).Ok, "not the opponent's");
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.StackItem, mine))))); ModesTests.Say(eng, SubmitResult.Success(), null, null); Settle(eng); Finish(eng);
    }

    /// <summary>"For each opponent, up to one target creature": none chosen, none for the copy (707.10a); one each: any may change, never two of one player's (the copy names as many as the original).</summary>
    [MtgTest]
    public static void Test_Strionic_UpToOne_PerOpponent()
    {
        var eng = Game(2, new[] { (0, Strionic), (1, "w_bear") }, Tap); int t = Trig(eng, 0, Tap); Copy(eng, t); Assert.True(Asked(eng) == null, "none chosen: nothing to change");
        Assert.True(Copies(eng) == 1 && !O(eng, One(eng, "w_bear", 1)).Tapped, "copied, and nothing is tapped"); Finish(eng);
        eng = Game(3, new[] { (0, Strionic), (1, "w_bear"), (1, "w_golem"), (2, "w_bear"), (2, "w_golem") }, Tap); int B(int p) => One(eng, "w_bear", p); int G(int p) => One(eng, "w_golem", p);
        t = Trig(eng, 0, Tap, B(1), B(2)); Copy(eng, t); Ask(eng); No(eng, "two of one player's", G(1), B(1)); No(eng, "one fewer", G(1)); No(eng, "your own", One(eng, Tap, 0), B(2)); Choose(eng, G(1), B(2)); Settle(eng);
        Assert.Equal((true, true, true, false), (O(eng, B(1)).Tapped, O(eng, G(1)).Tapped, O(eng, B(2)).Tapped, O(eng, G(2)).Tapped), "the copy tapped another of player 1's"); Finish(eng);
    }

    /// <summary>What is chosen on resolution is asked again for the copy ("you may pay", "you may draw"); "that much" is what the trigger saw (707.10); an "if" is checked again (603.4).</summary>
    [MtgTest]
    public static void Test_Strionic_AskedAgain_ThatMuch_If()
    {
        var eng = Game(2, new[] { (0, Strionic) }, "s_pay"); int life = Life(eng, 0); Copy(eng, Trig(eng, 0, "s_pay")); May(eng, true); May(eng, false); Settle(eng); Assert.Equal(life + 3, Life(eng, 0), "paid once"); Finish(eng);
        eng = Game(2, new[] { (0, Strionic) }, "s_may"); Copy(eng, Trig(eng, 0, "s_may")); int hand = eng.State.Players[0].Hand.Length; May(eng, false); May(eng, true); Settle(eng); Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "drawn once"); Finish(eng);
        eng = Game(2, new[] { (0, Strionic), (0, "s_hurt") }, "s_bolt"); life = Life(eng, 1); CastFree(eng, 0, "s_bolt", One(eng, "s_hurt", 0)); LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest);
        var q = (AbilityTargetsRequest)eng.Pending!; Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1))))); LeaveForced.Until(eng, e => Triggered(e, "s_hurt"));
        Copy(eng, eng.State.Stack[^1].StackId); Choose(eng); Settle(eng); Assert.Equal(life - 8, Life(eng, 1), "4 and 4"); Finish(eng);
        foreach (bool still in new[] { true, false })
        {
            eng = Game(2, new[] { (0, Strionic) }, "s_if"); life = Life(eng, 0); Copy(eng, Trig(eng, 0, "s_if")); Asked(eng, Strionic); if (!still) eng.TestMoveObject(One(eng, Strionic, 0), Zone.Graveyard);
            Settle(eng); Assert.Equal(life + (still ? 6 : 0), Life(eng, 0), $"an artifact: {still}"); Assert.Equal(1, Copies(eng), "copied"); Finish(eng);
        }
    }

    /// <summary>A delayed trigger, a ward trigger (both have to be paid) and the monarch's draw can be copied: each is a triggered ability you control (603.7, 702.21a, 725.2).</summary>
    [MtgTest]
    public static void Test_Strionic_Delayed_Ward_Monarch()
    {
        var eng = Game(2, new[] { (0, Strionic) }, Gains); eng.TestFact(new MonarchEvent(0, 0, null, "test")); int hand = eng.State.Players[0].Hand.Length;
        LeaveForced.Until(eng, e => Triggered(e, Monarch.DefId)); Copy(eng, eng.State.Stack[^1].StackId); Settle(eng); Assert.Equal((hand + 2, 1), (eng.State.Players[0].Hand.Length, Copies(eng)), "two cards"); Finish(eng);
        foreach (var (lands, dies) in new[] { (4, true), (3, false) })
        {
            eng = BoardOn(Db(), 7, new[] { 6, lands }, new[] { (0, Strionic), (0, "w_ward") }, new[] { "w_kill" }); Rested(eng); int it = One(eng, "w_ward", 0); CastFree(eng, 1, "w_kill", it); LeaveForced.Until(eng, e => Triggered(e, "w_ward"));
            Copy(eng, eng.State.Stack[^1].StackId); Assert.True(Asked(eng, Strionic) == null, "ward has no target");
            for (int asked = 0; WardTests.Ask(eng) is { } pay; asked++) { Assert.True(pay.PlayerIndex == 1 && asked < 2, "twice, of the opponent"); Ok(eng.SubmitDecision(new OptionalEffectResponse(pay.RequestId, 1, true))); }
            Settle(eng); Assert.Equal(dies, !OnBf(eng, it), $"{lands} lands: {{2}} and {{2}}"); Finish(eng);
        }
        eng = Game(2, new[] { (0, Strionic), (0, "z_echo") }, Gains); Attacks(eng, 0, (One(eng, "z_echo", 0), 1)); LeaveForced.Until(eng, e => e.State.Step == TurnStep.End && Triggered(e, "z_echo"));
        Assert.Equal(1, Tokens(eng, "z_echo").Count, "one token"); Copy(eng, eng.State.Stack[^1].StackId); Settle(eng); Assert.Equal((0, 1), (Tokens(eng, "z_echo").Count, Copies(eng)), "exiled; the copy finds nothing"); Finish(eng);
    }

    /// <summary>"Exile target ... until this leaves": copied it exiles two things and both return as it leaves (610.3); it left before either resolved: nothing is exiled.</summary>
    [MtgTest]
    public static void Test_Strionic_ExileUntil()
    {
        foreach (bool gone in new[] { false, true })
        {
            var eng = Game(2, new[] { (0, Strionic), (1, "w_bear"), (1, "w_golem") }, "banish"); int bear = One(eng, "w_bear", 1), golem = One(eng, "w_golem", 1); int t = Trig(eng, 0, "banish", bear); Copy(eng, t); Choose(eng, golem);
            if (gone) eng.TestMoveObject(One(eng, "banish", 0), Zone.Graveyard); Settle(eng); Assert.Equal((gone, gone), (OnBf(eng, bear), OnBf(eng, golem)), $"gone first: {gone}");
            if (!gone) { eng.TestMoveObject(One(eng, "banish", 0), Zone.Graveyard); Settle(eng); }
            Assert.Equal((1, 1), (All(eng, "w_bear", 1).Count, All(eng, "w_golem", 1).Count), "both are there"); Finish(eng);
        }
    }

    /// <summary>608.2b: the ability is countered in response (its new target has ward): Strionic Resonator's ability does nothing.</summary>
    [MtgTest]
    public static void Test_Strionic_OriginalCountered()
    {
        var eng = Game(2, new[] { (0, Strionic), (1, "w_ward") }, Shot, Swat); int life = Life(eng, 1), t = Trig(eng, 0, Shot, P(1)); Copy(eng, t); CastFree(eng, 0, Swat, t); Choose(eng, One(eng, "w_ward", 1));
        var pay = WardTests.Ask(eng)!; Assert.Equal((0, "{2}"), (pay.PlayerIndex, pay.Cost!.ToString()), "ward sees its new target"); Ok(eng.SubmitDecision(new OptionalEffectResponse(pay.RequestId, 0, false)));
        Assert.True(Asked(eng) == null && Copies(eng) == 0 && Life(eng, 1) == life && Changes(eng).Count == 1, "countered, and not copied"); Finish(eng);
    }

    // ------------------------------------------------------------------ new targets (115.7d-f)
    /// <summary>Two targets of one word, one of them illegal by now: only the other changed, both changed, swapped, one named twice (refused), none changed.</summary>
    [MtgTest]
    public static void Test_NewTargets_Two()
    {
        foreach (string how in new[] { "other", "both", "keep" })
        {
            var eng = Game(2, new[] { (0, "s_pot"), (0, "s_sees"), (1, "w_rock"), (1, "w_golem") }, Many, Swat); int a = One(eng, "s_pot", 0), b = One(eng, "s_sees", 0), c = One(eng, "w_rock", 1), d = One(eng, "w_golem", 1);
            int s = ModesTests.CastM(eng, 0, Many, new[] { 0 }, null, a, b); eng.TestMoveObject(a, Zone.Graveyard); CastFree(eng, 0, Swat, s); var q = Ask(eng);
            Assert.True(q.Original && q.Count == 2 && q.Mode == 0 && q.Current!.Value.Select(x => x.Id).SequenceEqual(new[] { a, b }) && !Offers(q, a), $"the question: {q}");
            No(eng, "one twice", c, c); No(eng, "one alone", c); No(eng, "a new one that is illegal", b, a); No(eng, "a land", One(eng, "plateau", 0), b);
            if (how == "other") Choose(eng, a, c); else if (how == "both") Choose(eng, c, d); else Choose(eng); Settle(eng);
            Assert.Equal(how switch { "other" => (true, false, true), "both" => (true, false, false), _ => (false, true, true) }, (OnBf(eng, b), OnBf(eng, c), OnBf(eng, d)), how); Assert.Equal(how == "keep" ? 0 : 1, Changes(eng).Count, how); Finish(eng);
        }
        var e2 = Game(2, new[] { (0, "s_pot"), (1, "w_rock") }, Many, Swat); int x = One(e2, "s_pot", 0), y = One(e2, "w_rock", 1), z = ModesTests.CastM(e2, 0, Many, new[] { 0 }, null, x, y); CastFree(e2, 0, Swat, z); Choose(e2, y, x);
        Assert.Equal($"{y},{x}", string.Join(",", Item_(e2, z).Targets.Select(t => t.Id)), "swapped"); Settle(e2); Assert.True(!OnBf(e2, x) && !OnBf(e2, y), "both destroyed"); Finish(e2);
        e2 = Game(2, new[] { (0, "s_pot") }, Many, Swat); int life = Life(e2, 0); CastFree(e2, 0, Swat, ModesTests.CastM(e2, 0, Many, new[] { 1 }, null)); Assert.True(Asked(e2) == null, "no target: nothing is asked"); Assert.Equal(life + 2, Life(e2, 0), "it resolves"); Finish(e2);
    }

    /// <summary>115.7e: an opponent's removal spell is still the opponent's: their own hexproof creature may be chosen for it, yours not; a protection ablation judges it for who chooses.</summary>
    [MtgTest]
    public static void Test_NewTargets_JudgedForItsController()
    {
        void Run()
        {
            var eng = Game(2, new[] { (0, "a_hex"), (0, "w_bear"), (1, "a_hex") }, "w_kill", Swat); int mine = One(eng, "a_hex", 0), theirs = One(eng, "a_hex", 1); CastFree(eng, 1, "w_kill", One(eng, "w_bear", 0)); CastFree(eng, 0, Swat, eng.State.Stack[^1].StackId); var q = Ask(eng);
            Assert.True(q.PlayerIndex == 0 && Offers(q, theirs) && !Offers(q, mine), "theirs, not mine"); No(eng, "my hexproof creature", mine); Choose(eng, theirs); Settle(eng);
            Assert.True(!OnBf(eng, theirs) && OnBf(eng, mine) && OnBf(eng, One(eng, "w_bear", 0)), "their own creature dies"); Finish(eng);
        }
        With(StackCopies.Ablation.JudgedForChooser, Run, "judged for the chooser");
    }

    /// <summary>603.2e, 702.21a: ward sees a creature that becomes a target now, from the spell's own controller; not one that was a target and stays, and not one that isn't an opponent's.</summary>
    [MtgTest]
    public static void Test_NewTargets_Ward()
    {
        void New()
        {
            var eng = BoardOn(Db(), 7, new[] { 6, 2, 0 }, new[] { (0, "w_bear"), (2, "w_ward"), (1, "w_ward") }, new[] { "w_kill", Swat }); Rested(eng); int theirs = One(eng, "w_ward", 1), other = One(eng, "w_ward", 2); CastFree(eng, 1, "w_kill", One(eng, "w_bear", 0)); CastFree(eng, 0, Swat, eng.State.Stack[^1].StackId); Choose(eng, other);
            var pay = WardTests.Ask(eng); Assert.True(pay is { PlayerIndex: 1 }, "player 1, whose spell it is, is asked to pay"); Ok(eng.SubmitDecision(new OptionalEffectResponse(pay!.RequestId, 1, false))); Settle(eng); Assert.True(OnBf(eng, other), "countered"); Finish(eng);
            eng = Game(3, new[] { (0, "w_bear"), (1, "w_ward") }, "w_kill", Swat); theirs = One(eng, "w_ward", 1); CastFree(eng, 1, "w_kill", One(eng, "w_bear", 0)); CastFree(eng, 0, Swat, eng.State.Stack[^1].StackId); Choose(eng, theirs);
            Assert.True(WardTests.Ask(eng) == null && !OnBf(eng, theirs), "its own controller's creature: no ward"); Finish(eng);
        }
        void Kept()
        {
            var eng = BoardOn(Db(), 7, new[] { 6, 2 }, new[] { (0, "w_ward"), (0, "w_bear") }, new[] { "w_kill", Swat }); Rested(eng); int it = One(eng, "w_ward", 0); CastFree(eng, 1, "w_kill", it); var pay = WardTests.Ask(eng)!; Ok(eng.SubmitDecision(new OptionalEffectResponse(pay.RequestId, 1, true)));
            LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Length == 1); CastFree(eng, 0, Swat, eng.State.Stack[0].StackId); Choose(eng, it);
            Assert.True(WardTests.Ask(eng) == null && !OnBf(eng, it) && Queued(eng, "w_ward") == 1, "it was a target already: no second trigger"); Finish(eng);
        }
        void KeptOfTwo() // one of two targets changes: ward, paid for the one that stays, isn't asked again; the newly named one's is
        {
            var eng = BoardOn(Db(), 7, new[] { 6, 8 }, new[] { (0, "s_keep"), (0, "s_pot"), (0, "s_keep") }, new[] { Many, Swat }); Rested(eng); var kept = All(eng, "s_keep", 0); int pot = One(eng, "s_pot", 0);
            int s = ModesTests.CastM(eng, 1, Many, new[] { 0 }, null, kept[0], pot); Ok(eng.SubmitDecision(new OptionalEffectResponse(WardTests.Ask(eng)!.RequestId, 1, true))); LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Length == 1);
            CastFree(eng, 0, Swat, s); Choose(eng, kept[0], kept[1]); int asked = 0; for (; WardTests.Ask(eng) is { } pay; asked++) Ok(eng.SubmitDecision(new OptionalEffectResponse(pay.RequestId, 1, true)));
            Assert.Equal((1, 2), (asked, Queued(eng, "s_keep")), "one new target, one more trigger"); Settle(eng); Assert.True(!OnBf(eng, kept[0]) && !OnBf(eng, kept[1]) && OnBf(eng, pot), "both destroyed"); Finish(eng);
        }
        With(StackCopies.Ablation.ChangeUnseen, New, "a change nobody notices"); Kept(); With(StackCopies.Ablation.KeptTriggersAgain, KeptOfTwo, "a target that stays triggers again");
    }

    /// <summary>115.5: a counterspell aimed at a spell of yours may be aimed at the very spell that changes it, which is gone when it resolves (608.2n); it can never target itself.</summary>
    [MtgTest]
    public static void Test_NewTargets_CounterspellAtItself()
    {
        var eng = Game(2, new[] { (0, "s_pot") }, "w_zap", "z_no", Wylls); int life = Life(eng, 0); int zap = CastFree(eng, 0, "w_zap"), no = CastFree(eng, 1, "z_no", zap), w = CastFree(eng, 0, Wylls, no); Rig(eng, 20, 5); var q = Ask(eng);
        Assert.True(Offers(q, w) && Offers(q, zap) && !Offers(q, no), "this spell, not itself"); No(eng, "itself", no); Choose(eng, w); Settle(eng);
        Assert.True(ModesTests.Fizzled(eng, no) && Life(eng, 0) == life + 1, "it does nothing"); Finish(eng);
    }

    // ------------------------------------------------------------------ copies of any spell or ability (707.10, 608.3f)
    /// <summary>An opponent's trigger, 15 or more: new targets for it, judged for its controller, then a copy that is yours, starting from the changed target: "an opponent" is now yours.</summary>
    [MtgTest]
    public static void Test_Wylls_OpponentsTrigger()
    {
        void Run()
        {
            var eng = Game(3, new[] { (0, "s_pot") }, Foe, Wylls); int[] life = { Life(eng, 0), Life(eng, 1), Life(eng, 2) }; int t = Trig(eng, 1, Foe, P(0)); CastFree(eng, 0, Wylls, t); Rig(eng, 20, 15); var q = Ask(eng);
            Assert.True(q.Original && !Offers(q, P(1)) && Offers(q, P(2)), "an opponent of its controller"); Choose(eng, P(2)); q = Ask(eng);
            Assert.True(!q.Original && q.Current!.Value[0].Id == 2 && Offers(q, P(1)) && !Offers(q, P(0)), "the copy starts from the changed target, and is mine"); Choose(eng, P(1)); Settle(eng);
            Assert.Equal((life[0], life[1] - 2, life[2] - 2), (Life(eng, 0), Life(eng, 1), Life(eng, 2)), "2 and 2"); Assert.Equal((1, 1, 0), (Changes(eng).Count, Copies(eng), eng.Log.OfType<AbilityCopiedEvent>().Single().Item.ControllerIndex), "one change, one copy"); Finish(eng);
        }
        With(StackCopies.Ablation.KeepsController, Run, "the copy keeps the original's controller");
    }

    /// <summary>An activated ability is copied without being activated, a modal spell with its mode and X (707.10a); the copies' targets are chosen for them.</summary>
    [MtgTest]
    public static void Test_Copy_Activated_AndModal()
    {
        var eng = Game(2, new[] { (1, "w_gun"), (0, "w_bear"), (1, "w_golem"), (1, "w_dwarf") }, Twist); int bear = One(eng, "w_bear", 0), golem = One(eng, "w_golem", 1), dwarf = One(eng, "w_dwarf", 1);
        PassTo(eng, 1); Ok(ActivatedAbilityTests.Act(eng, 1, One(eng, "w_gun", 1), 0, bear)); int uses = eng.Log.OfType<AbilityActivatedEvent>().Count(); CastFree(eng, 0, Twist, eng.State.Stack[^1].StackId); Choose(eng, golem); Choose(eng, dwarf); Settle(eng);
        Assert.Equal((true, false, false, uses), (OnBf(eng, bear), OnBf(eng, golem), OnBf(eng, dwarf), eng.Log.OfType<AbilityActivatedEvent>().Count()), "both of theirs"); Finish(eng);
        eng = Game(2, new[] { (0, "s_pot"), (0, "s_sees"), (1, "w_rock"), (1, "w_golem") }, Many, Twist); int a = One(eng, "s_pot", 0), b = One(eng, "s_sees", 0), c = One(eng, "w_rock", 1), d = One(eng, "w_golem", 1);
        CastFree(eng, 0, Twist, ModesTests.CastM(eng, 0, Many, new[] { 0 }, null, a, b)); Choose(eng); Choose(eng, c, d); var copy = eng.State.Stack[^1];
        Assert.True(copy.Kind == StackItemKind.Spell && copy.Choices is { X: 2 } ch && ch.Modes!.Value.Single() == 0 && ch.ModeTargets!.Value[0].Select(t => t.Id).SequenceEqual(new[] { c, d }), "its mode and X"); Settle(eng);
        Assert.True(new[] { a, b, c, d }.All(x => !OnBf(eng, x)), "all four"); Finish(eng);
    }

    /// <summary>608.3f: the copy of an Aura spell becomes a token attached to its target. It enters (both are seen), but isn't "created" (111.1 is another way). Its target gone: it ceases to exist.</summary>
    [MtgTest]
    public static void Test_Copy_AuraSpell()
    {
        void Run()
        {
            foreach (bool dies in new[] { false, true })
            {
                var eng = Game(2, new[] { (0, "s_sees"), (0, "w_bear"), (0, "w_dwarf") }, "s_aura", Twist); int bear = One(eng, "w_bear", 0), dwarf = One(eng, "w_dwarf", 0), life = Life(eng, 0); CastFree(eng, 0, Twist, CastFree(eng, 0, "s_aura", bear)); Choose(eng); Choose(eng, dwarf);
                if (dies) eng.TestMoveObject(dwarf, Zone.Graveyard); Settle(eng); var on = Tokens(eng, "s_aura"); Assert.Equal((dies ? 0 : 1, dies ? 1 : 2, life + (dies ? 1 : 2)), (on.Count, All(eng, "s_aura", 0).Count, Life(eng, 0)), $"the target dies: {dies}");
                Assert.Equal(0, eng.Log.OfType<TokenCreatedEvent>().Count(), "no token was created"); if (!dies) Assert.Equal((dwarf, (3, 3)), (Host(eng, on[0])!.Value, PT(eng, dwarf)), "on its target");
                if (!dies) { eng.TestMoveObject(dwarf, Zone.Graveyard); Settle(eng); Assert.Equal(1, All(eng, "s_aura", 0).Count, "the token is gone with it"); Assert.Equal(1, eng.State.Players[0].Graveyard.Count(x => O(eng, x).DefinitionId == "w_dwarf"), "in the graveyard"); }
                Assert.True(!eng.State.Players[0].Graveyard.Any(x => O(eng, x).DefinitionId == "s_aura"), "a copy is never a card in a graveyard"); Finish(eng);
            }
        }
        With(StackCopies.Ablation.AuraCopyIsCreated, Run, "the Aura's copy is created");
    }

    // ------------------------------------------------------------------ a number added to a roll (706.2, 706.3a)
    /// <summary>Natural 10 with a power of 4 and 5; 20 with 6; no creature adds 0; a power of -1 is subtracted, and a result below 1 fits no row. One more die: the lowest is ignored first. "Whenever you roll" sees the total.</summary>
    [MtgTest]
    public static void Test_Roll_Plus()
    {
        void Run()
        {
            foreach (var (die, power, result, copies) in new[] { (10, "s_four", 14, 0), (10, "s_five", 15, 1), (20, "s_six", 26, 1), (14, null, 14, 0), (15, null, 15, 1), (1, "s_cursed", 0, -1), (15, "s_cursed", 14, 0) })
            {
                var eng = Game(2, power == null ? new[] { (1, "s_six") } : new[] { (0, power), (1, "s_six") }, Shot, Wylls); int t = Trig(eng, 1, Shot, P(0)); CastFree(eng, 0, Wylls, t); Rig(eng, 20, die); bool asked = Asked(eng, Wylls) != null;
                var e = eng.Log.OfType<DiceRolledEvent>().Last(); Assert.Equal((die, result, copies >= 0), (e.Results[0], e.Results[0] + (e.Added ?? 0), asked), $"{die} and {power}");
                Settle(eng); Assert.Equal(Math.Max(copies, 0), Copies(eng), $"{result}"); Finish(eng);
            }
        }
        With(StackCopies.Ablation.NothingAdded, Run, "nothing is added");
        var g = Game(2, new[] { (0, "barbarian_class"), (0, "vexing_puzzlebox"), (0, "s_five") }, Shot, Wylls); CastFree(g, 0, Wylls, Trig(g, 1, Shot, P(0))); Rig(g, 20, 3, 11); Assert.True(Asked(g, Wylls) != null, "16: a row"); var r = g.Log.OfType<DiceRolledEvent>().Last();
        Assert.Equal((11, 5, 3), (r.Results.Single(), r.Added!.Value, r.Ignored!.Value.Single()), "the lower die is ignored, then 5 is added"); Settle(g); var charge = g.Log.OfType<CounterChangedEvent>().Where(c => c.Kind == "charge").Select(c => c.NewPlusOneCounters).ToList(); Assert.Equal((1, 16), (Copies(g), charge[^1] - charge[^2]), "Vexing Puzzlebox: the result, 16"); Finish(g);
    }

    // ------------------------------------------------------------------ the new words, previews, leaving
    /// <summary>Each new word is there from v0.48: the loader and the oracle take it, and both refuse it under v0.47, which is frozen as 0.3.78 shipped it.</summary>
    [MtgTest]
    public static void Test_NewWords_From048()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        foreach (var (what, card) in new[] { ("chooseNewTargets", Spell("s_word", StackCopies.SpellOrAbility, "{\"node\":\"chooseNewTargets\",\"target\":" + Item + "}")), ("plus", Spell("s_word", StackCopies.WithTargets, Roll("{\"min\":1,\"effects\":[" + Change + "]}"))),
            ("an ability", C("s_word", "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"copySpell\",\"newTargets\":\"choose\",\"target\":{\"mode\":\"target\",\"of\":\"ability\",\"kind\":\"triggered\",\"controller\":\"you\"}}]}]")) })
            foreach (var (v, want) in new[] { ("0.48", true), ("0.47", false) })
            {
                bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, v).Supported;
                if (loads != want || says != want) wrong.Add($"{what} under v{v}: loader {loads}, oracle {says}");
            }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>The loader and the oracle agree about every one-word change of both cards.</summary>
    [MtgTest]
    public static void Test_Mutations_LoaderAgreesWithOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>(); int n = 0, refused = 0;
        string[] words = { "target", "each", "spell", "ability", "spellOrAbility", "permanent", "player", "triggered", "activated", "you", "opponent", "same", "choose", "copySpell", "chooseNewTargets", "power", "toughness", "greatest", StackCopies.WithTargets, StackCopies.SpellOrAbility, "targetSpell", "none" };
        foreach (string file in new[] { "stackcopy-strionic-resonator", "stackcopy-wylls-reversal" })
            foreach (var (card, _) in BatchE7aTests.Mutants(System.Text.Json.JsonDocument.Parse(AuraTests.Shape(file)).RootElement.GetProperty("cards")[0].GetRawText(), words, everywhere: true))
            {
                bool loads, says;
                try { loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.48\",\"cards\":[" + card + "]}").All.First().Supported; } catch (Exception) { loads = false; }
                says = oracle.Check(card, "0.48").Supported; n++; if (!loads) refused++; if (loads != says) wrong.Add($"loader {loads}, oracle {says}: {card}");
            }
        Console.WriteLine($"  {n} changed cards, {refused} refused"); Assert.True(n > 100 && refused > 50, "it changed something"); Assert.True(wrong.Count == 0, $"{wrong.Count}: " + string.Join("\n", wrong.Take(5)));
    }

    /// <summary>I24: while new targets are being asked for there is no preview; with the ability still on the stack the preview stops at the question. Neither changes the game.</summary>
    [MtgTest]
    public static void Test_Preview_AtTheQuestions()
    {
        foreach (var setup in new[] { LeaveSetupOriginal(), LeaveSetupTrigger(), LeaveSetupRolled() })
        { Assert.False(PreviewTests.Preview(setup, 0, PreviewTests.Attack(0, Array.Empty<(int, int)>())).Legal, "a question is open"); Settle(setup); Finish(setup); }
        var eng = Game(2, new[] { (0, Strionic), (0, "w_golem") }, Shot); int t = Trig(eng, 0, Shot, P(1)); Copy(eng, t);
        var pv = PreviewTests.Preview(eng, 0, PreviewTests.Attack(0, new[] { (One(eng, "w_golem", 0), 1) })); Assert.True(pv.Legal && !pv.Complete && pv.Flags.Any(f => f.What.Contains("ChooseCopyTargets")), "it stops there and says why");
        Settle(eng); Finish(eng);
    }

    internal static GameEngine LeaveSetupOriginal() { var eng = Game(4, new[] { (2, "w_bear"), (3, "w_bear") }, "w_kill", Swat); CastFree(eng, 1, "w_kill", One(eng, "w_bear", 2)); CastFree(eng, 0, Swat, eng.State.Stack[^1].StackId); Ask(eng); return eng; }
    internal static GameEngine LeaveSetupTrigger() { var eng = Game(4, new[] { (0, Strionic), (1, "w_bear"), (2, "w_bear"), (3, "w_bear") }, Tap); int t = Trig(eng, 0, Tap, One(eng, "w_bear", 1), One(eng, "w_bear", 2), One(eng, "w_bear", 3)); Copy(eng, t); Ask(eng); return eng; }
    internal static GameEngine LeaveSetupRolled() { var eng = Game(4, new[] { (0, "s_pot") }, Foe, Twist); int t = Trig(eng, 1, Foe, P(0)); CastFree(eng, 0, Twist, t); Choose(eng, P(2)); Ask(eng); return eng; }

    /// <summary>D0: the published check-card reads no file but its argument, so the check of these two cards may not take its board from shape files.</summary>
    [MtgTest]
    public static void Test_StackCopy_PublishedCheckReadsNoFile()
    {
        var docs = new[] { "strionic-resonator", "wylls-reversal" }.Select(n => File.ReadAllText(V06GridTests.RepoFile($"src/MtgEngine.Tests/data/shapes/stackcopy-{n}.json"))).ToList();
        bool was = TestHelpers.EmbeddedOnly;
        TestHelpers.EmbeddedOnly = true;
        try { foreach (var d in docs) { string r = CheckCard.RunJson(d); Assert.True(r.Contains("\"outcome\": \"pass\""), r); } }
        finally { TestHelpers.EmbeddedOnly = was; }
    }
}
