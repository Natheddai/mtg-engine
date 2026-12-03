using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Commander trigger events (0.3.26, schema v0.19, ruling 684f7ce; milestone 1 slice 2): "whenever ~ blocks / becomes
/// blocked" (509.3a/c/f), bushido N (702.45a/b) as that triggered ability with the existing pump, one ability with several trigger
/// events (603.2c, `orOn`), and "whenever ~ is dealt damage" (603.2c, 510.2, 603.2g). Test cards modelled on the commanders:
/// Konda (bushido 5), Vrondiss (enrage; the d20 is a later slice, so its effect here is "you gain 1 life") and Frodo ("whenever
/// Frodo enters or attacks"; its effect here is also "you gain 1 life").</summary>
public static class CommanderTriggerTests
{
    // ---------------------------------------------------------------- cards
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Gain1 => "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}";
    private static string Trig(string on, string effect, string source = "{\"self\":true}", string extra = "")
        => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\"" + extra + ",\"source\":" + source + "},\"effects\":[" + effect + "]}";
    private static string Bushido(int n) => "{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":" + n + "}";
    private static string Creature(string id, string subtypes, int p, int t, string abilities = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + (abilities == "" ? "" : ",\"abilities\":[" + abilities + "]") + "}";

    internal static readonly string Konda = Creature("ct_konda", "\"Human\",\"Samurai\"", 3, 3, Bushido(5));
    private static readonly string Twinblade = Creature("ct_twinblade", "\"Samurai\"", 2, 2, Bushido(1) + "," + Bushido(2)); // 702.45b
    private static readonly string Bear = Creature("ct_bear", "\"Bear\"", 2, 2);
    private static readonly string Brute = Creature("ct_brute", "\"Ogre\"", 4, 4);
    internal static readonly string Vrondiss = Creature("ct_vrondiss", "\"Dragon\"", 5, 6, Trig("isDealtDamage", Gain1));
    // The same with "prevent the next 10 damage that would be dealt to this creature" (a pre-0.6 replacement body).
    private static readonly string Shielded = Creature("ct_shielded", "\"Dragon\"", 5, 4, Trig("isDealtDamage", Gain1)
        + ",{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":10,\"target\":\"self\"},\"duration\":\"indefinite\"}");
    internal static readonly string Frodo = Creature("ct_frodo", "\"Halfling\"", 1, 2, Trig("entersBattlefield", Gain1, extra: ",\"orOn\":[\"attacks\"]"));
    // Watchers: "Whenever a Dragon you control is dealt damage" and "Whenever a creature you control blocks or becomes blocked".
    private static readonly string DragonWatch = Creature("ct_dragonwatch", "\"Shaman\"", 1, 1,
        Trig("isDealtDamage", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dragon\"]}"));
    private static readonly string BlockWatch = Creature("ct_blockwatch", "\"Soldier\"", 0, 4,
        Trig("blocks", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", ",\"orOn\":[\"becomesBlocked\"]"));

    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.19\",\"cards\":[" + string.Join(",", cards) + "]}";
    internal static readonly string[] All = { Konda, Twinblade, Bear, Brute, Vrondiss, Shielded, Frodo, DragonWatch, BlockWatch };

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, params (int P, string[] Perms)[] boards)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, Array.Empty<(int, string)>());
    private static int One(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int[] All_(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();
    private static int Triggers(GameEngine eng, string defId, int fromLog = 0)
        => eng.Log.Skip(fromLog).OfType<TriggerQueuedEvent>().Count(e => e.Trigger.DefinitionId == defId);
    private static int Pow(GameEngine eng, int id) => EffectHooks.FullPower(eng.State.Objects[id], eng.State, eng.Cards);
    private static int Tough(GameEngine eng, int id) => EffectHooks.FullToughness(eng.State.Objects[id], eng.State, eng.Cards);
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    private static void WithAblation(GameEngine eng, GameEngine.WatcherAblation a, Action run)
    {
        eng.TestWatcherAblation = a;
        try { run(); } finally { eng.TestWatcherAblation = GameEngine.WatcherAblation.None; }
    }

    /// <summary>Player <paramref name="attacker"/> attacks the other player with <paramref name="attackers"/>; the defender blocks as
    /// <paramref name="blocks"/> says (blocker, attacker); combat runs to the attacker's postcombat main phase.</summary>
    private static void Combat(GameEngine eng, int attacker, int[] attackers, (int Blocker, int Attacker)[] blocks)
    {
        var dar = TestHelpers.SetupAttack(eng, attacker);
        var a = attackers.Select(id => new AttackAssignment(id, 1 - attacker)).ToImmutableArray();
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, attacker, a)));
        TestHelpers.FinishCombat(eng, _ => blocks.Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray());
        TestHelpers.ResolveAll(eng);
    }

    private static void ToNextTurn(GameEngine eng)
    {
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > t && e.Pending is PriorityActionRequest);
    }

    // ---------------------------------------------------------------- blocks / bushido
    /// <summary>The ruling's scenario: Konda (3/3, bushido 5) blocks a 4/4. "Whenever this creature blocks" triggers once (509.3a), it
    /// becomes 8/8 until end of turn (702.45a), deals 8, takes 4 and survives; the 4/4 dies. The +5/+5 is gone at cleanup (514.2). A
    /// watcher "whenever a creature you control blocks or becomes blocked" triggers once too. Ablation BlockTriggersNotDetected fails it.</summary>
    [MtgTest]
    public static void Test_CT_Konda_Blocks_GetsPlus5UntilEndOfTurn()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9201, (0, new[] { "ct_konda", "ct_blockwatch" }), (1, new[] { "ct_brute" }));
            int konda = One(eng, 0, "ct_konda"), brute = One(eng, 1, "ct_brute"), mark = eng.Log.Count, l0 = eng.State.Players[0].Life;
            WithAblation(eng, ablate ? GameEngine.WatcherAblation.BlockTriggersNotDetected : GameEngine.WatcherAblation.None,
                () => Combat(eng, 1, new[] { brute }, new[] { (konda, brute) }));
            Assert.Equal(1, Triggers(eng, "ct_konda", mark), "509.3a: one bushido trigger");
            Assert.Equal(8, Pow(eng, konda), "702.45a: +5/+5 until end of turn (still player 1's turn)");
            Assert.Equal(8, Tough(eng, konda), "toughness too");
            Assert.True(eng.Log.Skip(mark).OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == konda && d.Amount == 8 && d.IsCombat), "Konda dealt 8 combat damage");
            Assert.False(eng.State.Battlefield.Contains(brute), "the 4/4 died");
            Assert.True(eng.State.Battlefield.Contains(konda), "Konda survived (4 damage on an 8/8)");
            Assert.Equal(1, Triggers(eng, "ct_blockwatch", mark), "the watcher: one creature you control blocked");
            Assert.Equal(l0 + 1, eng.State.Players[0].Life, "the watcher's life");
            ToNextTurn(eng);
            Assert.Equal(3, Pow(eng, konda), "514.2: the +5/+5 ended at cleanup");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation BlockTriggersNotDetected");
    }

    /// <summary>Konda attacks and two creatures block it: "becomes blocked" triggers once, however many creatures block it (509.3c);
    /// 8/8, it kills both 2/2s and survives. Ablation BecomesBlockedPerBlocker (one per blocker: 13/13) fails it.</summary>
    [MtgTest]
    public static void Test_CT_Konda_BlockedByTwo_TriggersOnce()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9202, (0, new[] { "ct_konda", "ct_blockwatch" }), (1, new[] { "ct_bear", "ct_bear" }));
            int konda = One(eng, 0, "ct_konda"), mark = eng.Log.Count;
            var bears = All_(eng, 1, "ct_bear");
            Assert.Equal(2, bears.Length, "setup: two bears");
            WithAblation(eng, ablate ? GameEngine.WatcherAblation.BecomesBlockedPerBlocker : GameEngine.WatcherAblation.None,
                () => Combat(eng, 0, new[] { konda }, bears.Select(b => (b, konda)).ToArray()));
            Assert.Equal(1, Triggers(eng, "ct_konda", mark), "509.3c: once, though two creatures block it");
            Assert.Equal(8, Pow(eng, konda), "+5/+5 once");
            Assert.Equal(0, All_(eng, 1, "ct_bear").Length, "both bears died");
            Assert.True(eng.State.Battlefield.Contains(konda), "Konda survived");
            Assert.Equal(1, Triggers(eng, "ct_blockwatch", mark), "the watcher: one creature you control became blocked");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation BecomesBlockedPerBlocker");
    }

    /// <summary>702.45b: a creature with bushido 1 and bushido 2 that blocks gets both: two triggers, +3/+3.</summary>
    [MtgTest]
    public static void Test_CT_TwoBushidoInstances_EachTriggers()
    {
        var eng = Setup(9203, (0, new[] { "ct_twinblade" }), (1, new[] { "ct_bear" }));
        int tb = One(eng, 0, "ct_twinblade"), bear = One(eng, 1, "ct_bear"), mark = eng.Log.Count;
        Combat(eng, 1, new[] { bear }, new[] { (tb, bear) });
        Assert.Equal(2, Triggers(eng, "ct_twinblade", mark), "702.45b: each instance triggers");
        Assert.Equal(5, Pow(eng, tb), "2 + 1 + 2");
        Assert.Equal(5, Tough(eng, tb), "2 + 1 + 2");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- is dealt damage
    /// <summary>The ruling's scenario: Vrondiss attacks and two creatures block it; both deal combat damage at once. Combat damage is one
    /// event (510.2), so enrage triggers once (603.2c), and so does "whenever a Dragon you control is dealt damage". Ablation
    /// PerMemberIsDealtDamage (once per damage member) fails it.</summary>
    [MtgTest]
    public static void Test_CT_Vrondiss_DealtCombatDamageByTwo_TriggersOnce()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9204, (0, new[] { "ct_vrondiss", "ct_dragonwatch" }), (1, new[] { "ct_bear", "ct_bear" }));
            int v = One(eng, 0, "ct_vrondiss"), mark = eng.Log.Count, l0 = eng.State.Players[0].Life;
            var bears = All_(eng, 1, "ct_bear");
            WithAblation(eng, ablate ? GameEngine.WatcherAblation.PerMemberIsDealtDamage : GameEngine.WatcherAblation.None,
                () => Combat(eng, 0, new[] { v }, bears.Select(b => (b, v)).ToArray()));
            Assert.Equal(2, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.RecipientObjectId == v && d.Amount > 0), "setup: two damage members");
            Assert.Equal(1, Triggers(eng, "ct_vrondiss", mark), "603.2c: one trigger per damage event");
            Assert.Equal(1, Triggers(eng, "ct_dragonwatch", mark), "the Dragon watcher: one matching recipient");
            Assert.Equal(l0 + 2, eng.State.Players[0].Life, "both resolved");
            Assert.Equal(4, eng.State.Objects[v].Damage, "Vrondiss (5/6) has 4 damage and survives");
            if (!ablate) CostModifierTests.Finish(eng);
        }
        Run(false);
        Fails(() => Run(true), "ablation PerMemberIsDealtDamage");
    }

    /// <summary>603.2g: prevented damage isn't dealt, so "is dealt damage" doesn't trigger (the shield prevents all of it).</summary>
    [MtgTest]
    public static void Test_CT_PreventedDamage_NoTrigger()
    {
        var eng = Setup(9205, (0, new[] { "ct_shielded" }), (1, new[] { "ct_bear" }));
        int v = One(eng, 0, "ct_shielded"), bear = One(eng, 1, "ct_bear"), mark = eng.Log.Count;
        Combat(eng, 0, new[] { v }, new[] { (bear, v) });
        Assert.Equal(0, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.RecipientObjectId == v && d.Amount > 0), "all prevented");
        Assert.Equal(0, eng.State.Objects[v].Damage, "no damage marked");
        Assert.Equal(0, Triggers(eng, "ct_shielded", mark), "603.2g: no trigger");
        Assert.False(eng.State.Battlefield.Contains(bear), "the bear took 5");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- several events
    /// <summary>"Whenever Frodo enters or attacks": it entered during setup (one trigger) and triggers again when it attacks (603.2c).
    /// Ablation TestOrOnIgnored (only the first event) fails it.</summary>
    [MtgTest]
    public static void Test_CT_Frodo_EntersOrAttacks_EachEventTriggers()
    {
        void Run(bool ablate)
        {
            TriggerDef.TestOrOnIgnored = ablate;
            try
            {
                var eng = Setup(9206, (0, new[] { "ct_frodo" }));
                int f = One(eng, 0, "ct_frodo");
                Assert.Equal(1, Triggers(eng, "ct_frodo"), "it entered: one trigger");
                int mark = eng.Log.Count, l0 = eng.State.Players[0].Life;
                Combat(eng, 0, new[] { f }, Array.Empty<(int, int)>());
                Assert.Equal(1, Triggers(eng, "ct_frodo", mark), "it attacked: one more");
                Assert.Equal(l0 + 1, eng.State.Players[0].Life, "resolved");
                if (!ablate) CostModifierTests.Finish(eng);
            }
            finally { TriggerDef.TestOrOnIgnored = false; }
        }
        Run(false);
        Fails(() => Run(true), "ablation TestOrOnIgnored");
    }

    // ---------------------------------------------------------------- loader, oracle, describe
    private static string A(string ability, string id = "t")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[" + ability + "]}";
    private const string Pump2 = "{\"node\":\"pump\",\"power\":2,\"toughness\":2,\"target\":{\"self\":true},\"duration\":\"untilEndOfTurn\"}";

    [MtgTest]
    public static void Test_CT_Loader_ShapesVersionsAndRejections()
    {
        foreach (var c in All)
        {
            var d = DslLoader.LoadFromJson(Doc(c)).All.First();
            Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason);
            CostModifierTests.OracleAgrees(c, "0.19", d);
        }
        var k = DslLoader.LoadFromJson(Doc(Konda)).All.First().Triggers!.Single();
        Assert.Equal(TriggerEvent.Blocks, k.Event); Assert.Equal(TriggerEvent.BecomesBlocked, k.OrOn!.Single());
        Assert.Equal(CardEffect.Pump, k.Effect); Assert.Equal(5, k.Pump!.Power); Assert.Equal(5, k.Pump.Toughness); Assert.Equal("untilEndOfTurn", k.Pump.Duration);
        var tw = DslLoader.LoadFromJson(Doc(Twinblade)).All.First().Triggers!;
        Assert.Equal("1,2", string.Join(",", tw.Select(t => t.Pump!.Power)), "702.45b: two abilities");
        void Rej(string card, string cause, string part, string v = "0.19") => CostModifierTests.Rejected(card, cause, part, v);
        void Ok(string card, string v = "0.19")
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First();
            CostModifierTests.OracleAgrees(card, v, d);
            Assert.True(d.Supported, card + ": " + d.UnsupportedReason);
        }
        // I13: v0.18 files keep their verdicts.
        Rej(A(Trig("blocks", Gain1)), RejectionCauses.Vocabulary, "value 'blocks' unknown", "0.18");
        Rej(A(Trig("isDealtDamage", Gain1)), RejectionCauses.Vocabulary, "value 'isDealtDamage' unknown", "0.18");
        Rej(A(Trig("entersBattlefield", Gain1, extra: ",\"orOn\":[\"attacks\"]")), RejectionCauses.Structure, "unknown field 'orOn'", "0.18");
        Rej(A(Bushido(5)), RejectionCauses.Structure, "unknown field 'n'", "0.18");
        Rej(A("{\"kind\":\"keyword\",\"keyword\":\"bushido\"}"), RejectionCauses.Vocabulary, "value 'bushido' unknown", "0.18");
        Rej(A(Trig("attacks", Pump2)), RejectionCauses.Slot, "effect node 'pump' not legal in a triggered", "0.18");
        // v0.19: accepted shapes.
        Ok(A(Trig("attacks", Pump2)));
        Ok(A(Trig("dies", Gain1, extra: ",\"orOn\":[\"leavesBattlefield\"]")));
        Ok(A(Trig("isDealtDamage", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", ",\"oneOrMore\":true")));
        // v0.19: named rejections.
        Rej(A(Trig("upkeep", Gain1, "{\"controller\":\"you\",\"of\":\"player\"}", ",\"orOn\":[\"attacks\"]")), RejectionCauses.Constraint, "orOnNeedsObjectEvent");
        Rej(A(Trig("entersBattlefield", Gain1, extra: ",\"orOn\":[\"upkeep\"]")), RejectionCauses.Vocabulary, "value 'upkeep' unknown");
        Rej(A(Trig("dealsDamage", Gain1, extra: ",\"orOn\":[\"attacks\"],\"combat\":true")), RejectionCauses.Constraint, "combatNotWithOrOn");
        Rej(A(Trig("dealsDamage", Gain1, extra: ",\"orOn\":[\"isDealtDamage\"]")), RejectionCauses.Constraint, "dealsAndIsDealtDamage");
        Rej(A(Trig("attacks", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", ",\"orOn\":[\"dealsDamage\"]")), RejectionCauses.Constraint, "damageWatcherNotInOrOn");
        Rej(A("{\"kind\":\"keyword\",\"keyword\":\"bushido\"}"), RejectionCauses.Constraint, "bushidoNeedsN");
        Rej(A("{\"kind\":\"keyword\",\"keyword\":\"enchant\",\"n\":2}"), RejectionCauses.Constraint, "nNeedsBushido");
        Rej(A("{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":0}"), RejectionCauses.Parameter, "'n' must be >= 1");
        Rej(A(Trig("attacks", "{\"node\":\"pump\",\"power\":2,\"toughness\":2,\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}")), RejectionCauses.Constraint, "not an implemented shape");
        Rej(A(Trig("isDealtDamage", Gain1, extra: ",\"combat\":true")), RejectionCauses.Constraint, "combatNeedsDealsDamage");
    }

    /// <summary>The manifest names the new events, `orOn`, triggered pump (v0.19) and bushido; the oracle agrees with the loader on every
    /// trigger event as `on` and in `orOn`, self and watcher, with and without a pump, v0.18 and v0.19.</summary>
    [MtgTest]
    public static void Test_CT_Manifest_And_OracleGrid()
    {
        var v = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson()).RootElement.GetProperty("v06");
        Assert.Equal("0.19", v.GetProperty("abilityKinds").GetProperty("triggered").GetProperty("effectsSince").GetProperty("pump").GetString());
        Assert.True(v.GetProperty("keywordExpansions").TryGetProperty("bushido", out _), "bushido expansion");
        var events = DslVocabulary.TriggerEventsByName.Keys.ToArray();
        var sources = new[] { "{\"self\":true}", "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", "{\"controller\":\"you\",\"of\":\"player\"}" };
        int n = 0;
        foreach (var on in events)
            foreach (var src in sources)
                foreach (var extra in new[] { "" }.Concat(events.Select(o => ",\"orOn\":[\"" + o + "\"]")))
                    foreach (var eff in new[] { Gain1, Pump2 })
                        foreach (var ver in new[] { "0.18", "0.19" })
                        {
                            string card = A(Trig(on, eff, src, extra));
                            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.Single(x => x.Id == "t");
                            CostModifierTests.OracleAgrees(card, ver, d);
                            n++;
                        }
        foreach (var ver in new[] { "0.18", "0.19" })
            foreach (var kw in new[] { Bushido(1), Bushido(3), Bushido(1) + "," + Bushido(2), "{\"kind\":\"keyword\",\"keyword\":\"bushido\"}" })
            {
                string card = A(kw);
                CostModifierTests.OracleAgrees(card, ver, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.Single());
                n++;
            }
        Assert.True(n > 1000, $"grid size {n}");
    }

    /// <summary>The published checker drives the new events (found in verification: before this, check-card failed every card with
    /// a blocks / becomes-blocked / is-dealt-damage trigger, and every attack or combat-damage watcher since 0.3.8, as "never placed
    /// on the stack"): each card here must pass check-card.</summary>
    [MtgTest]
    public static void Test_CT_CheckCard_DrivesTheNewEvents()
    {
        string attackWatch = Creature("ct_attackwatch", "\"Soldier\"", 2, 2, Trig("attacks", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}"));
        string hurtWatch = Creature("ct_hurtwatch", "\"Soldier\"", 2, 2, Trig("isDealtDamage", Gain1, "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}"));
        var cards = new[] { Konda, Twinblade, Vrondiss, Frodo, BlockWatch, attackWatch, hurtWatch };
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(cards)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        Assert.Equal(cards.Length, doc.RootElement.GetProperty("results").GetArrayLength(), "every card checked");
    }

    [MtgTest]
    public static void Test_CT_Describe()
    {
        string D(string c) => Describe.Card(DslLoader.LoadFromJson(Doc(c)).All.First());
        Assert.Contains(D(Konda), "Whenever ct_konda blocks or becomes blocked, it gets +5/+5 until end of turn");
        Assert.Contains(D(Frodo), "Whenever ct_frodo enters or attacks");
        Assert.Contains(D(Vrondiss), "Whenever ct_vrondiss is dealt damage");
    }
}
