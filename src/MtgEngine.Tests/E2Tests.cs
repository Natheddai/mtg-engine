using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice E2 (ruling b40c0c9; addendum docs/walkthroughs/2026-11-21-e2-attacks-combat-damage.md): attack watchers, combat
/// damage groups (INT-4: one combat damage step is one event), the self damage path (INT-5), 301.5d, loader rows and ablations.
/// Test-local v0.10 cards with generic costs (forests pay). Every game test ends with ValidateState + replay equality (Check).</summary>
public static partial class PerchanceTriggerTests
{
    private const string You0 = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string MyCreatures = "{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}";
    private const string HostSel = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private static string Gain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You0 + "}";
    private const string Draw1 = "{\"node\":\"draw\",\"count\":1,\"target\":" + You0 + "}";
    private static string Trig(string trigger, string effect) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effect + "]}";
    private static string E2Creature(string id, int p, int t, string abilities, string keywords = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],"
           + "\"power\":" + p + ",\"toughness\":" + t + (keywords.Length > 0 ? ",\"keywords\":[" + keywords + "]" : "") + ",\"abilities\":[" + abilities + "]}";
    private static string E2Equipment(string id, string trigger)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
           + "\"abilities\":[" + trigger + ",{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]}";
    private static string E2Repl(string id, string node, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Enchantment\"],"
           + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"" + node + "\"" + extra + "},\"duration\":\"indefinite\"}]}";

    private const string Rallier = "e2_rallier", Warcry = "e2_warcry", Banner = "e2_banner", Sword = "e2_sword", Raidmark = "e2_raidmark",
        Trampler = "e2_trampler", Pinger = "e2_pinger", EtbPinger = "e2_etb_pinger", FirstStriker = "e2_first_striker", DmgDraw = "e2_dmg_draw", DmgGain = "e2_dmg_gain";

    internal static readonly string[] E2CardJson =
    {
        E2Creature(Rallier, 1, 3, Trig("{\"on\":\"attacks\",\"source\":" + MyCreatures + "}", Gain(1))),
        E2Creature(Warcry, 1, 3, Trig("{\"on\":\"attacks\",\"source\":" + MyCreatures + ",\"oneOrMore\":true}", Gain(1))),
        E2Equipment(Banner, Trig("{\"on\":\"attacks\",\"source\":" + HostSel + "}", Gain(1))),
        E2Equipment(Sword, Trig("{\"on\":\"dealsDamage\",\"source\":" + HostSel + ",\"combat\":true,\"recipient\":{\"of\":\"player\"}}", Gain(1))),
        E2Creature(Raidmark, 1, 3, Trig("{\"on\":\"dealsDamage\",\"source\":" + MyCreatures + ",\"combat\":true,\"recipient\":{\"of\":\"player\"},\"oneOrMore\":true}", Gain(1))),
        E2Creature(Trampler, 3, 3, Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true}}", Gain(1)) + ","
            + Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"combat\":true,\"recipient\":{\"of\":\"player\"}}", Draw1), "\"trample\""),
        E2Creature(Pinger, 1, 3, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],"
                + "\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}}]},"
            + Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true}}", Gain(1)) + ","
            + Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"recipient\":{\"controller\":\"opponent\",\"of\":\"player\"}}", Draw1) + ","
            + Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"combat\":true}", Gain(5))),
        E2Creature(FirstStriker, 2, 2, "", "\"first_strike\""),
        E2Creature(EtbPinger, 1, 3, Trig("{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}",
                "{\"node\":\"damage\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}}") + ","
            + Trig("{\"on\":\"dealsDamage\",\"source\":{\"self\":true}}", Gain(1))),
        E2Repl(DmgDraw, "draw", ",\"amount\":2"),
        E2Repl(DmgGain, "gainLife", ",\"amount\":3"),
    };

    private static CardDatabase? _e2db;
    internal static CardDatabase E2Db()
    {
        if (_e2db != null) return _e2db;
        var merged = StealDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.10\",\"cards\":[" + string.Join(",", E2CardJson) + "]}").All)
        { Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _e2db = new CardDatabase(merged.Values);
    }
    /// <summary>E2 fuzz additions: the two Equipment watchers and the attack watchers.</summary>
    public static readonly string[] E2FuzzIds = { Rallier, Warcry, Banner, Sword, Raidmark };
    public static IEnumerable<CardDefinition> E2FuzzLoad() => E2FuzzIds.Select(id => E2Db().Get(id));

    private static GameEngine E2Game(ulong seed, params List<string>[] decks)
    {
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = decks.Length, Seed = seed, Cards = E2Db(), Decklists = decks.ToList() });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7 * decks.Length);
        return eng;
    }
    private static List<string> Big(params (string id, int n)[] cards) => TestHelpers.Deck(new[] { ("forest", 36) }.Concat(cards).ToArray());
    private static int Q(GameEngine eng, int mark, string def, int? ctl = null)
        => eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(q => q.Trigger.DefinitionId == def && (ctl == null || q.Trigger.Controller == ctl));

    private static void EquipTo(GameEngine eng, int p, int eq, int host)
    {
        NextMain(eng, p);
        Mana(eng, p);
        Must(Act(eng, p, eq, 0, target: host), "equip");
        Settle(eng);
        Assert.Equal(host, EffectHooks.HostOf(eng.State.Objects[eq], eng.State)?.Id, "attached");
    }

    /// <summary>Declare the given attacks (creature, defender) at the attacker's next declaration, then finish combat and settle.</summary>
    private static int Attack(GameEngine eng, int p, (int Id, int Def)[] atk, Func<DeclareBlockersRequest, ImmutableArray<BlockAssignment>>? blocks = null, bool settle = true)
    {
        var dar = TestHelpers.SetupAttack(eng, p);
        foreach (var (id, _) in atk) Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == id), $"{id} may attack");
        int mark = eng.Log.Count;
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, p, atk.Select(a => new AttackAssignment(a.Id, a.Def)).ToImmutableArray())), "declare");
        if (!settle) return mark;
        TestHelpers.FinishCombat(eng, blocks);
        Settle(eng);
        return mark;
    }

    // ------------------------------------------------------------------ attacks (508.1m, 508.3a/d, INT-4)
    [MtgTest]
    public static void Test_E2_AttackWatchers_PerAttackerAndOneOrMore()
    {
        var eng = E2Game(9701, Big((Rallier, 4), (Warcry, 4), (Piglet, 8)), Big((Ox, 4)));
        Play(eng, 0, Rallier); Play(eng, 0, Warcry);
        int a = Play(eng, 0, Piglet), b = Play(eng, 0, Piglet);
        int life = Life(eng, 0);
        int mark = Attack(eng, 0, new[] { (a, 1), (b, 1) });
        Assert.Equal(2, Q(eng, mark, Rallier), "508.3a: one trigger per creature declared as an attacker");
        Assert.Equal(1, Q(eng, mark, Warcry), "508.3d/INT-4: one or more declared in one declaration: once");
        Assert.True(Life(eng, 0) >= life + 3, "Alice gains 3 (before combat damage)");
        Check(eng);
    }

    private static (int Alice, int Bob) EquippedStolenAttacks(GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = E2Game(9702, Big((Banner, 4), (Piglet, 6)), Big(("zorvax_tyrant", 6), (Ox, 2)));
        int eq = Play(eng, 0, Banner);
        int pig = Play(eng, 0, Piglet);
        EquipTo(eng, 0, eq, pig);
        int mark0 = Attack(eng, 0, new[] { (pig, 1) });
        Assert.Equal(1, Q(eng, mark0, Banner, 0), "control: Alice's equipped Piglet attacks, Alice's Banner triggers");
        int ty = Play(eng, 1, "zorvax_tyrant");
        NextMain(eng, 1);
        Mana(eng, 1);
        Must(Act(eng, 1, ty, target: pig), "Bob steals the equipped Piglet");
        Settle(eng);
        Assert.Equal(pig, EffectHooks.HostOf(eng.State.Objects[eq], eng.State)?.Id, "301.5d: still attached to a creature Alice doesn't control");
        eng.TestWatcherAblation = ab;
        int mark = Attack(eng, 1, new[] { (pig, 0) });
        return (Q(eng, mark, Banner, 0), Q(eng, mark, Banner, 1));
    }

    [MtgTest]
    public static void Test_E2_EquippedCreatureAttacks_TriggerIsTheEquipmentControllers_301_5d()
    {
        var (a, b) = EquippedStolenAttacks(GameEngine.WatcherAblation.None, out var eng);
        Assert.True(a == 1 && b == 0, $"301.5d/603.3a: Bob attacks with it, the Banner's trigger is Alice's (Alice {a}, Bob {b})");
        Check(eng);
        var (a2, b2) = EquippedStolenAttacks(GameEngine.WatcherAblation.HostController301_5d, out var e2);
        Console.WriteLine($"  E2 ablation HostController301_5d: Alice {a2}, Bob {b2} (live 1, 0)");
        Assert.True(a2 == 0 && b2 == 1, "ablation (the host's controller): Bob gets it");
        Check(e2);
    }

    // ------------------------------------------------------------------ combat damage to a player (510.2, INT-4/INT-5)
    [MtgTest]
    public static void Test_E2_EquippedCreatureDealsCombatDamageToAPlayer()
    {
        foreach (var (mode, want) in new[] { ("unblocked", 1), ("blocked", 0), ("trample", 1) })
        {
            var eng = E2Game(9703, Big((Sword, 4), (Piglet, 4), (Trampler, 4)), Big((Ox, 4), (Piglet, 4)));
            int eq = Play(eng, 0, Sword);
            int atk = Play(eng, 0, mode == "trample" ? Trampler : Piglet);
            int blocker = Play(eng, 1, mode == "trample" ? Piglet : Ox);
            EquipTo(eng, 0, eq, atk);
            int mark = Attack(eng, 0, new[] { (atk, 1) }, mode == "unblocked" ? null : br => ImmutableArray.Create(new BlockAssignment(blocker, atk)));
            Assert.Equal(want, Q(eng, mark, Sword), $"{mode}: equipped creature deals combat damage to a player -> {want}");
            Check(eng);
        }
    }

    private static int FirstStrikeRegular(GameEngine.WatcherAblation ab, bool firstStrike, out GameEngine eng)
    {
        eng = E2Game(9704, Big((Raidmark, 4), (FirstStriker, 4), (Piglet, 6)), Big((Ox, 2)));
        Play(eng, 0, Raidmark);
        int a = Play(eng, 0, firstStrike ? FirstStriker : Piglet), b = Play(eng, 0, Piglet);
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count;
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1), new AttackAssignment(b, 1)))), "declare");
        TestHelpers.FinishCombat(eng);
        Settle(eng);
        return Q(eng, mark, Raidmark);
    }

    [MtgTest]
    public static void Test_E2_OneOrMoreCombatDamage_OncePerStep_TwoStepsTwoEvents()
    {
        Assert.Equal(1, FirstStrikeRegular(GameEngine.WatcherAblation.None, false, out var e1), "INT-4/510.2: two creatures in one step: once");
        Check(e1);
        Assert.Equal(2, FirstStrikeRegular(GameEngine.WatcherAblation.None, true, out var e2), "INT-4/510.4: first-strike step and regular step are two events");
        Check(e2);
        int perMember = FirstStrikeRegular(GameEngine.WatcherAblation.PerMemberDetection, false, out var e3);
        Console.WriteLine($"  E2 ablation PerMemberDetection (combat group): one-or-more watcher triggers {perMember} (live 1)");
        Assert.True(perMember == 2, "ablation: per-member detection triggers per creature");
        Check(e3);
        int oneGroup = FirstStrikeRegular(GameEngine.WatcherAblation.OneGroupForBothSteps, true, out var e4);
        Console.WriteLine($"  E2 ablation OneGroupForBothSteps: one-or-more watcher triggers {oneGroup} (live 2)");
        Assert.True(oneGroup == 1, "ablation: one group for both steps triggers once");
        Check(e4);
    }

    // ------------------------------------------------------------------ INT-5: unqualified once per event; qualified once per recipient
    private static (int Unq, int Qual) TrampleOver(GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = E2Game(9705, Big((Trampler, 6)), Big((Piglet, 6)));
        int t = Play(eng, 0, Trampler);
        int pig = Play(eng, 1, Piglet);
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count;
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(t, 1)))), "declare");
        TestHelpers.FinishCombat(eng, br => ImmutableArray.Create(new BlockAssignment(pig, t)));
        Settle(eng);
        var dmg = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == t).ToList();
        Assert.True(dmg.Any(d => d.RecipientObjectId == pig) && dmg.Any(d => d.RecipientPlayerIndex == 1), "trample: the blocker and the player are dealt damage in one step");
        var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == Trampler).ToList();
        return (q.Count(e => e.Trigger.Effect == CardEffect.GainLife), q.Count(e => e.Trigger.Effect == CardEffect.DrawCards));
    }

    [MtgTest]
    public static void Test_E2_INT5_TrampleOver_UnqualifiedOncePerEvent()
    {
        var (u, q) = TrampleOver(GameEngine.WatcherAblation.None, out var eng);
        Assert.Equal(1, u, "INT-5 (Archangel of Thune): 'whenever ~ deals damage' triggers once for one event, two recipients");
        Assert.Equal(1, q, "'...combat damage to a player': one matching recipient, once");
        Check(eng);
        var (u2, _) = TrampleOver(GameEngine.WatcherAblation.PerEventSelfDamage, out var e2);
        Console.WriteLine($"  E2 ablation PerEventSelfDamage: unqualified triggers {u2} (live 1)");
        Assert.Equal(2, u2, "ablation (per damage event, the pre-E2 behaviour): twice");
        Check(e2);
    }

    private static (int Unq, int Qual, int Combat) PingEachOpponent(GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = E2Game(9706, Big((Pinger, 6)), Big((Ox, 2)), Big((Ox, 2)));
        int p = Play(eng, 0, Pinger);
        Assert.True(p >= 0, "Pinger entered");
        NextMain(eng, 0);
        Mana(eng, 0);
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count;
        Must(Act(eng, 0, p), "{1}: the Pinger deals 1 damage to each opponent");
        Settle(eng);
        Assert.Equal(2, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == p && d.RecipientPlayerIndex is 1 or 2), "1 damage to each opponent");
        var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == Pinger && e.Trigger.TriggerName.Contains("deals damage")).ToList();
        return (q.Count(e => e.Trigger.Effect == CardEffect.GainLife && e.Trigger.EffectValue == 1), q.Count(e => e.Trigger.Effect == CardEffect.DrawCards),
            q.Count(e => e.Trigger.Effect == CardEffect.GainLife && e.Trigger.EffectValue == 5));
    }

    [MtgTest]
    public static void Test_E2_INT5_EachOpponent_QualifiedOncePerRecipient()
    {
        var (u, q, c) = PingEachOpponent(GameEngine.WatcherAblation.None, out var eng);
        Assert.Equal(1, u, "INT-5 (Blaze Commando): one 'deals damage to each opponent' instruction: unqualified once");
        Assert.Equal(2, q, "INT-5 (Quest for Pure Flame): '...to an opponent': once per opponent dealt damage");
        Assert.Equal(0, c, "noncombat damage doesn't trigger a combat-qualified ability");
        Check(eng);
        var (_, q2, _) = PingEachOpponent(GameEngine.WatcherAblation.PerSourceQualified, out var e2);
        Console.WriteLine($"  E2 ablation PerSourceQualified: qualified triggers {q2} (live 2)");
        Assert.Equal(1, q2, "ablation (once per source): once");
        Check(e2);
    }

    // ------------------------------------------------------------------ 616.1 both orders inside a combat damage group
    [MtgTest]
    public static void Test_E2_BothOrders_ReplacementPauseInsideCombatDamage()
    {
        foreach (bool drawFirst in new[] { true, false })
        {
            var eng = E2Game(9707, Big((Raidmark, 4), (Piglet, 8)), Big((DmgDraw, 4), (DmgGain, 4)), Big((Ox, 2)));
            Play(eng, 0, Raidmark);
            int a = Play(eng, 0, Piglet), b = Play(eng, 0, Piglet);
            Play(eng, 1, DmgDraw); Play(eng, 1, DmgGain);
            var dar = TestHelpers.SetupAttack(eng, 0);
            int mark = eng.Log.Count, bob = Life(eng, 1), carol = Life(eng, 2), alice = Life(eng, 0);
            int bobDraws = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1);
            Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1), new AttackAssignment(b, 2)))), "declare");
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                ReplacementOrderRequest? ror = null;
                for (int i = 0; i < 300 && ror == null; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is ReplacementOrderRequest r0) { ror = r0; break; }
                    if (eng.Pending is DeclareBlockersRequest dbr) { Must(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, ImmutableArray<BlockAssignment>.Empty)), "no blocks"); continue; }
                    if (eng.Pending is not PriorityActionRequest pr) throw new Exception($"stuck on {eng.Pending?.GetType().Name}");
                    Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
                }
                Assert.True(ror != null && ror.PlayerIndex == 1, "616.1: Bob orders the two replacements for the damage to him");
                int drawId = eng.State.ReplacementEffects.Single(e => e.SourceDefId == DmgDraw).Id;
                var order = ror!.CandidateReplacementIds.OrderBy(x => (x == drawId) == drawFirst ? 0 : 1).ToImmutableArray();
                Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, 1, order)), "order");
                TestHelpers.FinishCombat(eng);
                Settle(eng);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            int drew = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1) - bobDraws;
            Assert.True(drawFirst ? drew >= 2 && Life(eng, 1) == bob : Life(eng, 1) == bob + 3, $"the first chosen replacement decides (drawFirst {drawFirst}: drew {drew}, Bob {Life(eng, 1) - bob})");
            Assert.Equal(carol - 2, Life(eng, 2), "Carol is dealt 2 combat damage");
            Assert.Equal(1, Q(eng, mark, Raidmark), "one combat damage step, one event: the watcher triggers once, in both orders (only Carol was dealt damage)");
            Assert.Equal(alice + 1, Life(eng, 0), "Alice gains 1 in both orders");
            Check(eng);
        }
    }

    // ------------------------------------------------------------------ loader rows (v0.10)
    [MtgTest]
    public static void Test_E2_Loader_DamageQualifiersVersionsAndConstraints()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var rows = new (string Id, string Trigger, string Ver, bool Ok, string? Cause, string? Why)[]
        {
            ("d_sword", "{\"on\":\"dealsDamage\",\"source\":" + HostSel + ",\"combat\":true,\"recipient\":{\"of\":\"player\"}}", "0.10", true, null, null),
            ("d_opp", "{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"recipient\":{\"controller\":\"opponent\",\"of\":\"player\"}}", "0.10", true, null, null),
            ("d_att", "{\"on\":\"attacks\",\"source\":" + HostSel + "}", "0.10", true, null, null),
            ("d_v9", "{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"combat\":true}", "0.9", false, RejectionCauses.Structure, "unknown field 'combat'"),
            ("d_perm", "{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"recipient\":{\"of\":\"permanent\"}}", "0.10", false, RejectionCauses.Unimplemented, "damage recipient 'permanent' not implemented"),
            ("d_rtypes", "{\"on\":\"dealsDamage\",\"source\":{\"self\":true},\"recipient\":{\"of\":\"player\",\"types\":[\"Creature\"]}}", "0.10", false, RejectionCauses.Unimplemented, "has no engine shape yet"),
            ("d_nocombat", "{\"on\":\"dealsDamage\",\"source\":" + MyCreatures + "}", "0.10", false, RejectionCauses.Constraint, "damageWatcherNeedsCombat"),
            ("d_combatdies", "{\"on\":\"dies\",\"source\":{\"self\":true},\"combat\":true}", "0.10", false, RejectionCauses.Constraint, "combatNeedsDealsDamage"),
            ("d_recipatt", "{\"on\":\"attacks\",\"source\":{\"self\":true},\"recipient\":{\"of\":\"player\"}}", "0.10", false, RejectionCauses.Constraint, "recipientNeedsDealsDamage"),
        };
        foreach (var r in rows)
        {
            string doc = TrigCard(r.Id, r.Trigger, r.Ver);
            var d = DslLoader.LoadFromJson(doc).All.First();
            Assert.True(d.Supported == r.Ok && (r.Ok || (d.UnsupportedCause == r.Cause && (d.UnsupportedReason ?? "").Contains(r.Why!))),
                $"{r.Id}: loader {d.Supported}/{d.UnsupportedCause}/{d.UnsupportedReason}, want {r.Ok}/{r.Cause}/{r.Why}");
            using var jd = JsonDocument.Parse(doc);
            var o = oracle.Check(jd.RootElement.GetProperty("cards")[0].GetRawText(), r.Ver);
            Assert.True(o.Supported == d.Supported && (d.Supported || o.Cause == d.UnsupportedCause), $"{r.Id}: oracle {o.Supported}/{o.Cause} vs loader");
        }
        var sword = DslLoader.LoadFromJson(TrigCard("d_sword2", rows[0].Trigger, "0.10")).All.First().Triggers!.Single();
        Assert.True(sword.Source != null && sword.Combat && sword.Recipient != null, "source, combat and recipient reach the runtime");
        foreach (var (cid, rowId) in new[] { ("damageWatcherNeedsCombat", "d_nocombat"), ("combatNeedsDealsDamage", "d_combatdies"), ("recipientNeedsDealsDamage", "d_recipatt") })
        {
            var row = rows.Single(x => x.Id == rowId);
            using var jd = JsonDocument.Parse(TrigCard(row.Id, row.Trigger, "0.10"));
            var card = jd.RootElement.GetProperty("cards")[0];
            Assert.False(V06Checker.Check(card, minor: 10).Supported, $"{cid}: live rejects {rowId}");
            var ab = V06Tables.Default with { Constraints = V06Tables.Default.Constraints.Where(c => c.Id != cid).ToArray() };
            Assert.True(V06Checker.Check(card, ab, minor: 10).Supported, $"ablation: {cid} deleted -> {rowId} accepted by the tables");
        }
    }

    // ------------------------------------------------------------------ pre-existing bug: an ETB trigger's source is the permanent
    [MtgTest]
    public static void Test_E2_EtbTriggerSourceIsThePermanent()
    {
        var eng = E2Game(9708, Big((EtbPinger, 6)), Big((Ox, 2)));
        int mark = eng.Log.Count, life = Life(eng, 0);
        int p = Play(eng, 0, EtbPinger);
        var dmg = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientPlayerIndex == 1).ToList();
        Assert.Equal(1, dmg.Count, "the ETB trigger deals 1 damage to the opponent");
        Assert.Equal(p, dmg[0].SourceObjectId, "603.6a/113.7a: the source of 'it deals 1 damage' is the permanent, not the spell object it was");
        Assert.Equal(1, Q(eng, mark, EtbPinger) - 1, "so its own 'whenever ~ deals damage' triggers (ETB + deals-damage = 2 queued)");
        Assert.Equal(life + 1, Life(eng, 0), "Alice gains 1");
        Check(eng);
    }
}
