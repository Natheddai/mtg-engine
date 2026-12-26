using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>Ward as a triggered ability and "unless that player pays" (D94; ruling ENGINE-2026-12-24-ward-trigger, walkthrough notes/ward-walkthrough.md).
/// Permanents, lands and hands are set by the test hooks, so what a player could pay is exact; every scenario ends with ValidateState and replay equality.</summary>
public static class WardTests
{
    // ------------------------------------------------------------------ cards
    private const string You = "{\"of\":\"player\",\"controller\":\"you\"}", Foe = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\"}",
        AnyCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", PT22 = ",\"power\":2,\"toughness\":2", V = "0.42";
    private static string Card(string id, string cost, string types, string more, string abilities = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + string.Join(",", types.Split(' ').Select(t => "\"" + t + "\"")) + "]" + more + ",\"abilities\":[" + abilities + "]}";
    internal static string Ward(string mana) => "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"" + mana + "\"}]}";
    private static string Destroy(string target) => "{\"node\":\"destroy\",\"target\":" + target + "}";
    private static string Spell(string targets, string effect) => ",\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]}";
    internal static string SentinelFile => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/ward-esper-sentinel.json"));
    /// <summary>"If a card or token would be put into a graveyard from anywhere, exile it instead."</summary>
    private const string Void = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"toZone\":\"graveyard\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"whileSourceRemains\"}";
    private static readonly string[] Extra =
    {
        Card("w_ward", "{0}", "Creature", ",\"subtypes\":[\"Bear\"]" + PT22, Ward("{2}")), Card("w_bear", "{0}", "Creature", ",\"subtypes\":[\"Bear\"]" + PT22),
        Card("w_dwarf", "{0}", "Creature", ",\"subtypes\":[\"Dwarf\"]" + PT22), Card("w_golem", "{0}", "Artifact Creature", PT22), Card("w_rock", "{0}", "Artifact", ""),
        Card("w_kill", "{0}", "Instant", Spell("targetCreature", Destroy(AnyCreature))), Card("w_kill1", "{1}", "Instant", Spell("targetCreature", Destroy(AnyCreature))),
        Card("w_charger", "{0}", "Creature", PT22, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":" + AnyCreature + "}]}"),
        Card("w_tapper", "{0}", "Creature", PT22, "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"tap\",\"target\":" + Foe + "}]}"),
        Card("w_gun", "{0}", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[" + Destroy(AnyCreature) + "]}"),
        Card("w_gun1", "{0}", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"effects\":[" + Destroy(AnyCreature) + "]}"),
        Card("w_zap", "{0}", "Instant", Spell("none", "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}")),
        Card("w_same", "{0}", "Instant", Spell("targetSpell", "{\"node\":\"copySpell\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"},\"newTargets\":\"same\"}")),
        Card("w_choose", "{0}", "Instant", Spell("targetSpell", "{\"node\":\"copySpell\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"},\"newTargets\":\"choose\"}")),
        Card("w_hoard", "{0}", "Sorcery", Spell("none", "{\"node\":\"createToken\",\"target\":" + You + ",\"predefined\":\"Treasure\"}")),
        Card("w_void", "{0}", "Enchantment", "", Void), Card("w_void2", "{0}", "Enchantment", "", Void),
        Card("w_tally", "{0}", "Enchantment", "", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"leavesBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Artifact\"],\"controller\":\"you\"}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db() => TestHelpers.EmbeddedOnly ? throw new InvalidOperationException("check-card reads only its argument (D0): this database reads shape files") : _db ??= Build();
    private static CardDatabase Build()
    {
        var all = BatchE8aTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<CardDefinition> ds) { foreach (var d in ds) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        Add(BatchE9bTests.Db().All.Where(d => d.Supported)); Add(FTests.Db().All.Where(d => d.Id.StartsWith("f_", StringComparison.Ordinal)));
        Add(DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Thief)).All);
        Add(DslLoader.LoadFromJson(SentinelFile).All);
        Add(DslLoader.LoadFromJson(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b7b-thran-power-suit.json"))).All);
        Add(DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", Extra) + "]}").All);
        return new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ the game
    /// <summary>Player 0's first main phase, after every player's first turn; no land was played. Each player has `lands` untapped Plateaus and the
    /// permanents listed; every deck holds the test cards named in <paramref name="spells"/>.</summary>
    internal static GameEngine Board(ulong seed, int[] lands, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, lands, perms, spells);
    internal static GameEngine BoardOn(CardDatabase db, ulong seed, int[] lands, (int P, string Id)[] perms, string[] spells, List<List<string>>? commanders = null)
    {
        var decks = Enumerable.Range(0, lands.Length).Select(p => TestHelpers.Deck(new[] { ("plateau", 30) }
            .Concat(perms.Where(x => x.P == p).GroupBy(x => x.Id).Select(g => (g.Key, g.Count()))).Concat(spells.Select(s => (s, 4))).ToArray())).ToList();
        var eng = commanders == null ? TestHelpers.NewGame(decks, seed, db) : GameEngine.NewGame(new NewGameOptions { PlayerCount = decks.Count, Decklists = decks, Seed = seed, Cards = db, CommandZone = commanders });
        TestHelpers.KeepAllMulligans(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > lands.Length);
        foreach (var (p, id) in perms.Concat(lands.SelectMany((n, p) => Enumerable.Repeat((P: p, Id: "plateau"), n)))) Put(eng, p, id);
        return eng;
    }
    internal static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    internal static bool OnBf(GameEngine eng, int id) => eng.State.Battlefield.Contains(id);
    internal static List<int> All(GameEngine eng, string id, int p) => eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == id && O(eng, x).ControllerIndex == p).ToList();
    internal static int One(GameEngine eng, string id, int p) => All(eng, id, p)[0];
    /// <summary>A card of that player's not on the battlefield or the stack is moved to the zone; its new id.</summary>
    internal static int Put(GameEngine eng, int p, string id, Zone to = Zone.Battlefield)
    {
        var had = eng.State.Objects.Keys.ToHashSet();
        eng.TestMoveObject(eng.State.Objects.Values.Where(o => o.OwnerIndex == p && o.DefinitionId == id && (o.Zone is Zone.Library or Zone.Graveyard || o.Zone == Zone.Hand && to != Zone.Hand)).Min(o => o.Id), to);
        return eng.State.Objects.Keys.Where(k => !had.Contains(k)).Max();
    }
    internal static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    internal static void PassTo(GameEngine eng, int p)
    {
        for (int i = 0; i < 12 && !(eng.Pending is PriorityActionRequest q && q.PlayerIndex == p); i++) Ok(eng.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, eng.Pending!.PlayerIndex, PriorityActionType.Pass)));
        Assert.True(eng.Pending is PriorityActionRequest { } x && x.PlayerIndex == p, $"setup: p{p} has priority, not {eng.Pending?.GetType().Name}");
    }
    /// <summary>The player (holding priority) casts the card from hand; returns the spell's stack id.</summary>
    private static int Cast(GameEngine eng, int p, string id, int? target = null, PriorityActionType how = PriorityActionType.CastSpell)
    {
        int h = Put(eng, p, id, Zone.Hand); PassTo(eng, p);
        if (Db().Get(id).Cost is { Total: > 0 }) TestHelpers.TapAllLands(eng, p);
        TestHelpers.Cast(eng, p, h, target, how);
        return eng.Log.OfType<SpellCastEvent>().Last().StackId;
    }
    /// <summary>Everyone passes and every other question gets its usual answer, until a payment is asked of someone or the stack is empty.</summary>
    internal static OptionalEffectRequest? Ask(GameEngine eng, Func<GameEngine, bool>? stop = null)
    {
        var was = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = null;
        try
        {
            for (int i = 0; i < 400; i++)
            {
                if (eng.Pending is null || stop?.Invoke(eng) == true) return null;
                if (eng.Pending is OptionalEffectRequest { Cost: not null } q) return q;
                if (eng.Pending is not PriorityActionRequest pr) { var b = eng.Pending; TestHelpers.AutoHandleNonPriority(eng); if (ReferenceEquals(b, eng.Pending)) return null; continue; }
                if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return null;
                Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            }
        }
        finally { TestHelpers.AutoOptionalUse = was; }
        throw new Exception("Ask: no end");
    }
    /// <summary>The payment is asked of that player at that cost, and answered.</summary>
    private static void Pays(GameEngine eng, int payer, string cost, bool yes)
    {
        var q = Ask(eng) ?? throw new Exception($"no payment asked of p{payer} (pending {eng.Pending?.GetType().Name})");
        Assert.Equal((payer, cost), (q.PlayerIndex, q.Cost!.ToString()), "who is asked, and for what");
        Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, yes)));
    }
    /// <summary>Nothing more is asked; the stack empties; the state is valid and the log replays to it.</summary>
    internal static void Done(GameEngine eng)
    {
        if (Ask(eng) is { } q) throw new Exception($"asked again: p{q.PlayerIndex} {q.Cost}");
        CostModifierTests.Finish(eng);
    }
    private static int Queued(GameEngine eng, string what) => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName.Contains(what, StringComparison.Ordinal));
    private static int Untapped(GameEngine eng, int p) => All(eng, "plateau", p).Count(x => !O(eng, x).Tapped);
    private static bool InGraveyard(GameEngine eng, int p, string id) => eng.State.Players[p].Graveyard.Any(x => O(eng, x).DefinitionId == id);
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static void Grant(GameEngine eng, int id, string node, string? keyword, int power = 0) => eng.TestCreateEffect((eid, seq) => new ContinuousEffectEntry(eid, id, O(eng, id).DefinitionId, node, power, 0, "self", "indefinite", null, false, seq,
        Keyword: keyword, Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber));

    // ------------------------------------------------------------------ the user's test
    /// <summary>The user's test (2026-12-23), for an attack trigger, a spell and an activated ability; 601.2c, 603.3d, 702.21a, 118.3, 701.6a-b: the creature with
    /// ward may be targeted with no mana floating, whatever lands there are. {2} from untapped lands lets it through; declining counters it; with
    /// nothing to pay it is countered with no question, and what the spell or ability cost stays paid.</summary>
    private static void UsersTest(string kind, bool canPay, bool yes, WardAblation a = 0)
    {
        bool costs = kind != "trigger" && !canPay; // "its costs stay paid": a {1} spell and ability
        var eng = Board(60001, new[] { canPay ? 3 : costs ? 1 : 0, 0 }, new[] { (0, "w_charger"), (0, costs ? "w_gun1" : "w_gun"), (1, "w_ward") }, "w_kill", "w_kill1");
        eng.TestWardAblation = a;
        int ward = One(eng, "w_ward", 1), lands = Untapped(eng, 0);
        if (kind == "trigger")
        {
            int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > t && LeaveForced.PriorityFor(e, 0, true));
            var da = TestHelpers.PassToDeclare(eng, 0);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, 0, ImmutableArray.Create(new AttackAssignment(One(eng, "w_charger", 0), 1)))));
            if (eng.Pending is AbilityTargetsRequest tr) Ok(eng.SubmitDecision(new AbilityTargetsResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, ward)))));
        }
        else if (kind == "spell") Cast(eng, 0, costs ? "w_kill1" : "w_kill", ward);
        else ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, costs ? "w_gun1" : "w_gun", 0), 0, ward), "activate");
        Assert.Equal((0, lands - (costs ? 1 : 0)), (eng.State.Players[0].Mana.Total, Untapped(eng, 0)), "targeted with an empty pool; ward is no part of the cost");
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.SourceObjectId == ward), "ward triggered");
        if (canPay) Pays(eng, 0, "{2}", yes);
        Ask(eng, e => e.State.Stack.IsEmpty);
        Assert.Equal(!(canPay && yes), OnBf(eng, ward), canPay && yes ? "paid: destroyed" : "countered: it lives");
        Assert.Equal(lands - (costs ? 1 : canPay && yes ? 2 : 0), Untapped(eng, 0), "the lands used");
        Assert.False(!canPay && eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is OptionalEffectRequest), "nobody is asked for what can't be paid (118.3)");
        if (kind == "spell") Assert.True(InGraveyard(eng, 0, costs ? "w_kill1" : "w_kill"), "the spell is in its owner's graveyard either way");
        CostModifierTests.Finish(eng);
    }
    [MtgTest] public static void Test_Ward_AttackTrigger_PaidDeclinedOrUnaffordable() { UsersTest("trigger", true, true); UsersTest("trigger", true, false); UsersTest("trigger", false, false); }
    [MtgTest] public static void Test_Ward_Spell_PaidDeclinedOrUnaffordable() { UsersTest("spell", true, true); UsersTest("spell", true, false); UsersTest("spell", false, false); }
    [MtgTest] public static void Test_Ward_ActivatedAbility_PaidDeclinedOrUnaffordable() { UsersTest("ability", true, true); UsersTest("ability", true, false); UsersTest("ability", false, false); }
    [MtgTest]
    public static void Test_Ward_Ablations()
    {
        Fails(() => UsersTest("spell", true, true, WardAblation.ControllerPays), "ablation: the ward's controller is asked");
        Fails(() => UsersTest("spell", true, false, WardAblation.DeclineIsFree), "ablation: a decline counters nothing");
        Fails(() => Copy("same", WardAblation.CopyTargetsUnseen), "ablation: a copy targets nothing");
        Fails(() => OneSource(true, WardAblation.CounterBySource), "ablation: countered by its source");
    }

    // ------------------------------------------------------------------ how many wards
    /// <summary>702.21a, 603.2c (Plate Armor, Wizards ruling 2021-07-23): Brotherhood Regalia and Thran Power Suit on one creature are two wards {2}; each triggers
    /// and each is paid by itself, {4} in all. One declined counters the spell, and the other then asks nothing.</summary>
    [MtgTest]
    public static void Test_Ward_RegaliaAndPowerSuit_TwoTriggers()
    {
        foreach (bool both in new[] { true, false })
        {
            var eng = Board(60002, new[] { 5, 0 }, new[] { (1, "w_bear"), (1, "b1_regalia"), (1, "thran_power_suit") }, "w_kill");
            int bear = One(eng, "w_bear", 1);
            foreach (var e in new[] { "b1_regalia", "thran_power_suit" }) eng.TestFact(new AttachedEvent(0, One(eng, e, 1), null, new Target(TargetType.Permanent, bear), "test", null));
            Assert.Equal("{4}", EffectHooks.WardPayment(O(eng, bear), eng.State, eng.Cards)?.ToString(), "what ward will ask for in all");
            Cast(eng, 0, "w_kill", bear);
            Pays(eng, 0, "{2}", both); if (both) Pays(eng, 0, "{2}", true);
            Done(eng);
            Assert.Equal((2, both ? 1 : 5, !both), (Queued(eng, " ward {2}"), Untapped(eng, 0), OnBf(eng, bear)), "two triggers, lands left, alive");
        }
    }
    /// <summary>One grant is one instance, however many of its types match (Radagast, Wizard of Wilds, 2023-06-16): Thorin's "artifacts and creatures you control have
    /// ward {1}" on an artifact creature triggers once. With Bifur's story a Dwarf's triggers twice, each paid by itself (603.2d; Bifur, 2026-06-29).</summary>
    [MtgTest]
    public static void Test_Ward_ThorinsGrant_OneInstance_TwiceForADwarfWithBifur()
    {
        void Run(string at, int times)
        {
            var eng = Board(60003, new[] { 3, 0 }, new[] { (1, "thorin_oakenshield"), (1, "w_golem"), (1, "w_dwarf") }, "w_kill", "bifur_melodic_rider");
            Put(eng, 1, "bifur_melodic_rider"); TestHelpers.AutoAnswerTriggerTargets = true;
            try { Ask(eng); } finally { TestHelpers.AutoAnswerTriggerTargets = false; } // its own counter
            if (!eng.State.Players[1].HasEnduringStory) eng.TestGiveStory(1);
            int x = One(eng, at, 1); Cast(eng, 0, "w_kill", x);
            for (int i = 0; i < times; i++) Pays(eng, 0, "{1}", true);
            Done(eng);
            Assert.Equal((times, 3 - times, false), (Queued(eng, " ward {1}"), Untapped(eng, 0), OnBf(eng, x)), at + ": triggers, lands left, alive");
        }
        Run("w_golem", 1); Run("w_dwarf", 2);
    }

    // ------------------------------------------------------------------ whose ward, and when
    /// <summary>113.7a (Bronze Guardian 2021-04-16, Cathedral Acolyte 2024-03-08): once ward has triggered, the creature losing it or leaving changes nothing: pay or
    /// be countered. Gaining ward after becoming the target triggers nothing (Hall of Storm Giants, 2021-07-23).</summary>
    [MtgTest]
    public static void Test_Ward_LostLeftOrGainedAfterTheTargetWasChosen()
    {
        foreach (bool leaves in new[] { false, true })
            foreach (bool yes in new[] { true, false })
            {
                var eng = Board(60004, new[] { 2, 0 }, new[] { (1, "w_ward") }, "w_kill");
                int w = One(eng, "w_ward", 1), spell = Cast(eng, 0, "w_kill", w);
                if (leaves) eng.TestMoveObject(w, Zone.Hand); else { Grant(eng, w, "removeAllAbilities", null); Assert.Equal(0, EffectHooks.WardCosts(O(eng, w), eng.State, eng.Cards).Count, "setup: no ward now"); }
                Pays(eng, 0, "{2}", yes); Done(eng);
                var end = eng.Log.OfType<SpellResolvedEvent>().Any(r => r.TargetStackId == spell && r.Outcome == SpellOutcome.Counter);
                Assert.Equal((!yes, yes ? 0 : 2), (end, Untapped(eng, 0)), "countered unless paid; lands left");
                if (!leaves) Assert.Equal(!yes, OnBf(eng, w), "alive");
            }
        var late = Board(60005, new[] { 2, 0 }, new[] { (1, "w_bear") }, "w_kill");
        int bear = One(late, "w_bear", 1); Cast(late, 0, "w_kill", bear); Grant(late, bear, "grantKeyword", "ward:{2}");
        Assert.Equal(1, EffectHooks.WardCosts(O(late, bear), late.State, late.Cards).Count, "setup: ward now");
        Done(late); Assert.Equal((0, false), (Queued(late, "ward"), OnBf(late, bear)), "it was already the target: no trigger");
    }
    /// <summary>702.21a, I23: your own spell at your own creature with ward triggers nothing. Under another player's control the creature's ward is that
    /// player's: its owner, now an opponent, is asked, and the thief isn't. 115.10a: an effect that doesn't target it triggers nothing.</summary>
    [MtgTest]
    public static void Test_Ward_YourOwn_Stolen_NotTargeted()
    {
        void Run(bool stolen, int caster, bool asked)
        {
            var eng = Board(60006, new[] { 2, 2 }, stolen ? new[] { (1, "w_ward"), (0, "c_thief") } : new[] { (1, "w_ward") }, "w_kill");
            int w = eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "w_ward"); Cast(eng, caster, "w_kill", w);
            if (asked) Pays(eng, caster, "{2}", true);
            Done(eng); Assert.Equal((asked ? 1 : 0, false), (Queued(eng, "ward"), OnBf(eng, w)), $"stolen {stolen}, cast by p{caster}");
        }
        Run(false, 1, false); Run(false, 0, true); Run(true, 1, true); Run(true, 0, false);
        var all = Board(60007, new[] { 1, 0 }, new[] { (1, "w_ward") }, "b2_wrath");
        int id = One(all, "w_ward", 1); Cast(all, 0, "b2_wrath"); Done(all);
        Assert.Equal((0, false), (Queued(all, "ward"), OnBf(all, id)), "destroyed without being targeted");
    }

    // ------------------------------------------------------------------ copies
    /// <summary>A copy's targets become targets too (Dormant Gomazoa, Wizards ruling 2010-06-15; 707.10c), so ward triggers for whoever controls the copy, with the
    /// targets kept and with new ones. A countered copy just ceases (707.10a).</summary>
    private static void Copy(string how, WardAblation a = 0)
    {
        var eng = Board(60008, new[] { 2, 2, 0 }, new[] { (2, "w_ward"), (2, "w_bear") }, "w_kill", "w_" + how);
        eng.TestWardAblation = a;
        int w = One(eng, "w_ward", 2), bear = One(eng, "w_bear", 2);
        int first = Cast(eng, 1, "w_kill", how == "same" ? w : bear);
        if (how == "same") { Pays(eng, 1, "{2}", true); Ask(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Length == 1); }
        int copier = Cast(eng, 0, "w_" + how, first);
        var was = TestHelpers.AutoAnswerChooseCopyTargets; TestHelpers.AutoAnswerChooseCopyTargets = false;
        try { Ask(eng, e => e.Pending is ChooseCopyTargetsRequest || !e.State.Stack.Any(s => s.StackId == copier)); } finally { TestHelpers.AutoAnswerChooseCopyTargets = was; }
        if (eng.Pending is ChooseCopyTargetsRequest c) Ok(eng.SubmitDecision(new ChooseCopyTargetsResponse(c.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, w)))));
        int copies = eng.State.Stack.Count(s => s.StackId != first && s.Kind == StackItemKind.Spell);
        Pays(eng, 0, "{2}", false); // the copy's controller
        Ask(eng, e => e.State.Stack.Length == 1 && e.State.Stack[0].StackId == first);
        Assert.True(copies == 1 && OnBf(eng, w), "the copy was countered");
        Assert.False(eng.State.Players[0].Graveyard.Any(x => O(eng, x).DefinitionId == "w_kill"), "and left no card (707.10a)");
        Done(eng); Assert.Equal((how == "same", false), (OnBf(eng, bear), how == "same" && OnBf(eng, w)), "the first spell resolved at its own target");
    }
    [MtgTest] public static void Test_Ward_Copy_KeepsItsTargets() => Copy("same");
    [MtgTest] public static void Test_Ward_Copy_NewTargets() => Copy("choose");
    /// <summary>The same event for "whenever a Dragon you control becomes the target of a spell or ability an opponent controls" (Thunderbreak Regent): once for the
    /// spell, dealing 3 to its caster, and once for the copy, dealing 3 to the copy's controller.</summary>
    [MtgTest]
    public static void Test_Ward_Copy_BecomesTheTarget_ThunderbreakRegent()
    {
        var eng = Board(60009, new[] { 0, 0, 0 }, new[] { (2, "b2_thunderbreak") }, "w_kill", "w_same");
        int l0 = eng.State.Players[0].Life, l1 = eng.State.Players[1].Life, first = Cast(eng, 1, "w_kill", One(eng, "b2_thunderbreak", 2));
        Ask(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Length == 1);
        Cast(eng, 0, "w_same", first); Done(eng);
        Assert.Equal((l0 - 3, l1 - 3), (eng.State.Players[0].Life, eng.State.Players[1].Life), "3 to each");
    }

    // ------------------------------------------------------------------ which spell or ability
    /// <summary>701.6a: two abilities of one source are on the stack and only one targets the creature with ward: that one is countered, whichever is on top.</summary>
    private static void OneSource(bool wardedLast, WardAblation a = 0)
    {
        var eng = Board(60010, new[] { 2, 0 }, new[] { (0, "w_gun"), (1, "w_ward"), (1, "w_bear") });
        eng.TestWardAblation = a;
        int gun = One(eng, "w_gun", 0), w = One(eng, "w_ward", 1), bear = One(eng, "w_bear", 1);
        foreach (int x in wardedLast ? new[] { bear, w } : new[] { w, bear })
        {
            var pr = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, gun)));
            Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, x)))));
        }
        Pays(eng, 0, "{2}", false); Done(eng);
        Assert.Equal((true, false), (OnBf(eng, w), OnBf(eng, bear)), "the ability at the Bear resolved, the other was countered");
    }
    [MtgTest] public static void Test_Ward_TwoAbilitiesOfOneSource() { OneSource(true); OneSource(false); }
    /// <summary>The spell is already gone (approved shortcut, D94): countered by something else, ward asks nothing. 716.3d: a countered Adventure goes to the
    /// graveyard, not to exile.</summary>
    [MtgTest]
    public static void Test_Ward_SpellAlreadyGone_AsksNothing_AdventureCountered()
    {
        var eng = Board(60011, new[] { 2, 0 }, new[] { (1, "w_ward") }, "w_kill", "f_cancel");
        int w = One(eng, "w_ward", 1), spell = Cast(eng, 0, "w_kill", w); Cast(eng, 1, "f_cancel", spell); Done(eng);
        Assert.Equal((1, 2, true), (Queued(eng, " ward {2}"), Untapped(eng, 0), OnBf(eng, w)), "ward triggered and resolved with no question");
        eng = Board(60012, new[] { 2, 0 }, new[] { (1, "w_ward") }, FTests.Hunter);
        Cast(eng, 0, FTests.Hunter, One(eng, "w_ward", 1), PriorityActionType.CastAdventure);
        Pays(eng, 0, "{2}", false); Done(eng);
        Assert.True(InGraveyard(eng, 0, FTests.Hunter) && !eng.State.Objects.Values.Any(o => o.DefinitionId == FTests.Hunter && o.Zone == Zone.Exile), "in the graveyard, not on an adventure");
    }

    // ------------------------------------------------------------------ paying with a Treasure
    /// <summary>One land and one Treasure for ward {2}, stopped when the payment is asked. `rest` puts two "exile it instead of putting it into a graveyard" effects under p3.</summary>
    private static (GameEngine Eng, int W, int Treasure) TreasureBoard(int players, bool rest, bool stolen = false)
    {
        var perms = new List<(int, string)> { (0, "w_tally"), (stolen ? 2 : 1, "w_ward") };
        if (stolen) perms.Add((1, "c_thief"));
        if (rest) { perms.Add((players - 1, "w_void")); perms.Add((players - 1, "w_void2")); }
        var lands = new int[players]; lands[0] = 1;
        var eng = Board(60013, lands, perms.ToArray(), "w_kill", "w_hoard");
        Cast(eng, 0, "w_hoard"); Ask(eng, e => e.State.Stack.IsEmpty);
        int treasure = eng.State.Battlefield.Single(x => O(eng, x).IsToken), w = eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "w_ward");
        Cast(eng, 0, "w_kill", w);
        if (Ask(eng) is null) throw new Exception("setup: the payment is asked");
        return (eng, w, treasure);
    }
    private static void Yes(GameEngine eng) => Ok(eng.SubmitDecision(new OptionalEffectResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, true)));
    private static void UseSuggested(GameEngine eng) { var ms = (ManaSourcesRequest)eng.Pending!; Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, ms.PlayerIndex, ms.Suggested))); }
    /// <summary>605.3a, 603.3: the {2} comes from a land and a Treasure sacrificed while ward resolves; "whenever an artifact you control leaves" triggers then, and
    /// is put on the stack only after ward has left it. The same with two effects that would exile the Treasure instead (616.1), in both orders.</summary>
    [MtgTest]
    public static void Test_Ward_PaidWithATreasure_ItsTriggersWait_BothOrders()
    {
        void Run(bool rest, bool reverse)
        {
            var (eng, w, treasure) = TreasureBoard(2, rest); int life = eng.State.Players[0].Life, orders = 0;
            var ward = eng.State.Stack[^1].StackId;
            TestHelpers.ReplacementOrderPicker = q => { orders++; return reverse ? q.CandidateReplacementIds.Reverse().ToImmutableArray() : q.CandidateReplacementIds; };
            try { Pays(eng, 0, "{2}", true); Done(eng); } finally { TestHelpers.ReplacementOrderPicker = null; }
            Assert.Equal((false, false, life + 1, rest), (OnBf(eng, w), OnBf(eng, treasure), eng.State.Players[0].Life, orders > 0), "destroyed; the Treasure used; 1 life; asked for an order");
            int left = eng.Log.First(e => e is SpellResolvedEvent r && r.StackId == ward).Seq;
            Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Single(t => t.Trigger.DefinitionId == "w_tally").Seq < left
                && eng.Log.OfType<TriggerPlacedEvent>().Single(t => t.DefinitionId == "w_tally").Seq > left, "triggered during the payment, put on the stack after ward resolved");
        }
        Run(false, false); Run(true, false); Run(true, true);
    }

    // ------------------------------------------------------------------ a player leaves (800.4a, 800.4f)
    internal static GameEngine LeaveSetupAsk() => TreasureBoard(4, true).Eng;
    internal static GameEngine LeaveSetupSources() { var e = TreasureBoard(4, true).Eng; Yes(e); if (e.Pending is not ManaSourcesRequest) throw new Exception("setup: sources asked, not " + e.Pending?.GetType().Name); return e; }
    internal static GameEngine LeaveSetupSacrifice() { var e = LeaveSetupSources(); UseSuggested(e); if (e.Pending is not ReplacementOrderRequest) throw new Exception("setup: an order asked, not " + e.Pending?.GetType().Name); return e; }
    /// <summary>The countered spell's card is on its way to the graveyard, and two effects would exile it instead (616.1).</summary>
    internal static GameEngine LeaveSetupCountered()
    {
        var eng = Board(60014, new[] { 0, 0, 0, 0 }, new[] { (1, "w_ward"), (3, "w_void"), (3, "w_void2") }, "w_kill");
        Cast(eng, 0, "w_kill", One(eng, "w_ward", 1));
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { Ask(eng); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        if (eng.Pending is not ReplacementOrderRequest) throw new Exception("setup: an order asked, not " + eng.Pending?.GetType().Name);
        return eng;
    }
    /// <summary>Walkthrough §5, for each point where someone can leave: the yes or no, the sources, and a sacrificed Treasure waiting on a replacement choice. The payer:
    /// not paid, and the spell left too. The ward's controller: nothing more is asked or countered, and before the sources are used nothing is paid; the spell resolves
    /// if its target is still there (stolen: back with its owner). Anyone else: asked as before, and paying lets the spell resolve.</summary>
    [MtgTest]
    public static void Test_Ward_SomeoneLeavesWhileItIsPaid()
    {
        foreach (bool stolen in new[] { false, true })
            foreach (string stage in new[] { "ask", "sources", "sacrifice" })
                for (int leaver = 0; leaver < 4; leaver++)
                {
                    string at = $"{stage}, p{leaver} leaves, stolen {stolen}";
                    var (eng, w, treasure) = TreasureBoard(4, true, stolen);
                    if (stage != "ask") Yes(eng);
                    if (stage == "sacrifice") UseSuggested(eng);
                    Assert.Equal(stage switch { "ask" => typeof(OptionalEffectRequest), "sources" => typeof(ManaSourcesRequest), _ => typeof(ReplacementOrderRequest) }, eng.Pending!.GetType(), at + ": setup");
                    var asked = eng.Pending;
                    eng.LeavePlayer(leaver);
                    FuzzTests.ValidateState(eng);
                    if (leaver >= 2 && stage == "ask") Assert.Equal((asked.GetType(), 0), (eng.Pending!.GetType(), eng.Pending.PlayerIndex), at + ": still asked");
                    if (eng.Pending is OptionalEffectRequest) Yes(eng);
                    Done(eng);
                    bool ownerLeft = leaver == (stolen ? 2 : 1);
                    if (leaver == 0) { Assert.True(OnBf(eng, w) && !eng.State.Stack.Any(), at + ": the spell left with its caster"); continue; }
                    Assert.False(OnBf(eng, w), at + (ownerLeft ? ": it left" : ": destroyed"));
                    Assert.False(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Counter), at + ": nothing was countered");
                    Assert.Equal(leaver == 1 && stage != "sacrifice" ? (1, true) : (0, false), (Untapped(eng, 0), OnBf(eng, treasure)), at + ": what was paid");
                }
    }
    /// <summary>616.1, 800.4a: the countered spell's move waits on a choice between two exile effects, and someone leaves: the spell never resolves.</summary>
    [MtgTest]
    public static void Test_Ward_SomeoneLeavesWhileTheSpellIsCountered()
    {
        foreach (int leaver in new[] { -1, 0, 1, 2, 3 })
        {
            var eng = LeaveSetupCountered(); int w = One(eng, "w_ward", 1);
            if (leaver >= 0) eng.LeavePlayer(leaver);
            FuzzTests.ValidateState(eng); Done(eng);
            Assert.True(eng.State.Stack.IsEmpty && OnBf(eng, w) == (leaver != 1), $"p{leaver} leaves: countered all the same");
            Assert.False(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Destroy), $"p{leaver} leaves: nothing destroyed");
        }
    }

    // ------------------------------------------------------------------ Esper Sentinel
    /// <summary>p1's Sentinel; p0 and p2 are its opponents, with two lands each.</summary>
    private static GameEngine SentinelBoard(ulong seed, int power, params (int, string)[] more)
    {
        var eng = Board(seed, new[] { 2, 2, 2 }, new[] { (1, "esper_sentinel") }.Concat(more).ToArray(), "w_zap", "w_bear", "w_golem", "w_rock", "w_same", "w_kill", "f_cancel");
        if (power > 1) eng.TestSetCounters(One(eng, "esper_sentinel", 1), power - 1);
        if (power < 1) Grant(eng, One(eng, "esper_sentinel", 1), "pump", null, power - 1);
        Assert.Equal(power, EffectHooks.LayeredPT(O(eng, One(eng, "esper_sentinel", 1)), eng.State, eng.Cards).Item1, "setup: power");
        return eng;
    }
    private static int Drawn(GameEngine eng) => eng.Log.OfType<CardDrawnEvent>().Count(e => e.PlayerIndex == 1);
    private static void SentinelAsks(int power, bool yes, WardAblation a = 0)
    {
        var eng = SentinelBoard(60020, power); eng.TestWardAblation = a; int before = Drawn(eng);
        Cast(eng, 0, "w_zap"); Pays(eng, 0, "{" + Math.Max(0, power) + "}", yes); Done(eng);
        Assert.Equal((yes ? 0 : 1, yes ? 2 - Math.Max(0, power) : 2), (Drawn(eng) - before, Untapped(eng, 0)), $"power {power}, paid {yes}: cards you drew, their lands");
    }
    /// <summary>118.12a, 608.2h (Wizards rulings 2021-06-18): the caster may pay {X}, the Sentinel's power as its ability resolves; if they don't, you draw. At power 0 or
    /// less they are asked for {0} and may decline. More than they have: not asked, you draw.</summary>
    [MtgTest]
    public static void Test_Sentinel_PayOrDraw()
    {
        foreach (int power in new[] { 1, 2, 0, -2 }) { SentinelAsks(power, true); SentinelAsks(power, false); }
        var eng = SentinelBoard(60021, 3); int before = Drawn(eng);
        Cast(eng, 0, "w_zap"); Done(eng); Assert.Equal(1, Drawn(eng) - before, "can't pay {3}: you draw");
        Fails(() => SentinelAsks(1, true, WardAblation.ControllerPays), "ablation: the Sentinel's controller is asked");
        Fails(() => SentinelAsks(1, false, WardAblation.DeclineIsFree), "ablation: a decline draws nothing");
    }
    /// <summary>Gone when its ability resolves: its last known power, counters included (113.7a, 608.2h; ruling 2021-06-18); its power read late otherwise.</summary>
    [MtgTest]
    public static void Test_Sentinel_PowerAsItResolves_OrLastKnown()
    {
        var eng = SentinelBoard(60022, 2); Cast(eng, 0, "w_zap"); eng.TestMoveObject(One(eng, "esper_sentinel", 1), Zone.Graveyard);
        Pays(eng, 0, "{2}", true); Done(eng);
        eng = SentinelBoard(60023, 1); Cast(eng, 0, "w_zap"); eng.TestSetCounters(One(eng, "esper_sentinel", 1), 1);
        Pays(eng, 0, "{2}", true); Done(eng);
    }
    /// <summary>603.2c (rulings 2021-06-18): only an opponent's first noncreature spell of a turn, counted for each opponent and over the whole turn: a spell cast before
    /// the Sentinel arrived counts, countered or not. Creature spells, artifact creatures too, don't count and don't trigger it; an artifact does. Your own spells
    /// and copies never do.</summary>
    private static void SentinelFirst(WardAblation a = 0)
    {
        int Asked(GameEngine e) => Queued(e, "") == 0 ? 0 : e.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "esper_sentinel");
        void Is(GameEngine e, int n, string why) { Assert.Equal(n, Asked(e), why); }
        void Go(GameEngine e, int p, string id, int? target = null) { Cast(e, p, id, target); while (Ask(e) is { } q) Ok(e.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, true))); }
        var eng = SentinelBoard(60024, 1); eng.TestWardAblation = a;
        Go(eng, 0, "w_bear"); Go(eng, 0, "w_golem"); Is(eng, 0, "creature spells");
        Go(eng, 1, "w_zap"); Is(eng, 0, "your own spell");
        Go(eng, 0, "w_rock"); Is(eng, 1, "an artifact is their first noncreature spell"); Go(eng, 0, "w_zap"); Is(eng, 1, "their second");
        Go(eng, 2, "w_zap"); Is(eng, 2, "each opponent's first"); Go(eng, 2, "w_zap"); Is(eng, 2, "and not that one's second");
        int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > turn && e.Pending is PriorityActionRequest && e.State.Stack.IsEmpty);
        Go(eng, 0, "w_zap"); Is(eng, 3, "a new turn"); CostModifierTests.Finish(eng);
        // Cast before it arrived; and countered.
        foreach (bool countered in new[] { false, true })
        {
            eng = Board(60025, new[] { 2, 2, 2 }, new[] { (2, "w_bear") }, "w_zap", "f_cancel", "esper_sentinel"); eng.TestWardAblation = a;
            int zap = Cast(eng, 0, "w_zap"); if (countered) Cast(eng, 1, "f_cancel", zap); Ask(eng);
            Put(eng, 1, "esper_sentinel"); Go(eng, 0, "w_zap"); Is(eng, 0, "their first was cast before the Sentinel arrived"); CostModifierTests.Finish(eng);
        }
        // A copy isn't cast (707.10): p0 copies p1's spell, then casts one (the Twin is p0's first; the copy adds none).
        eng = SentinelBoard(60026, 1); eng.TestWardAblation = a;
        int mine = Cast(eng, 1, "w_zap"); Go(eng, 0, "w_same", mine); Is(eng, 1, "the spell that copies, not the copy");
        Assert.Equal(1, eng.State.Players[0].SpellIdsCastThisTurn!.Count, "one spell cast"); CostModifierTests.Finish(eng);
    }
    [MtgTest]
    public static void Test_Sentinel_FirstNoncreatureSpellEachTurn() { SentinelFirst(); Fails(() => SentinelFirst(WardAblation.NthIgnored), "ablation: every noncreature spell"); }
    /// <summary>800.4a, 800.4f: the payer leaving hasn't paid: you draw. The Sentinel's controller leaving: nothing happens. Someone else: asked as before.</summary>
    [MtgTest]
    public static void Test_Sentinel_SomeoneLeaves()
    {
        foreach (bool sources in new[] { false, true })
            for (int leaver = 0; leaver < 3; leaver++)
            {
                var eng = LeaveSetupSentinel(); int before = Drawn(eng); if (sources) Yes(eng);
                eng.LeavePlayer(leaver); FuzzTests.ValidateState(eng);
                if (leaver == 2) { Assert.Equal(0, eng.Pending!.PlayerIndex, "still asked"); if (eng.Pending is OptionalEffectRequest) Yes(eng); }
                Done(eng); Assert.Equal((leaver == 0 ? 1 : 0, leaver == 2 ? 1 : 2), (Drawn(eng) - before, leaver == 0 ? 2 : Untapped(eng, 0)), $"p{leaver} leaves, sources {sources}: cards drawn, lands untapped");
            }
    }
    internal static GameEngine LeaveSetupSentinel() { var eng = SentinelBoard(60027, 1); Cast(eng, 0, "w_zap"); if (Ask(eng) is null) throw new Exception("setup: the payment is asked"); return eng; }

    // ------------------------------------------------------------------ what players and previews see
    /// <summary>The question goes to the seat that may pay, with its cost, and no other seat (PlayerApi 1.16).</summary>
    [MtgTest]
    public static void Test_Ward_TheQuestion_AsSeatsSeeIt()
    {
        var eng = LeaveSetupSentinel();
        Assert.Equal("{1}", (eng.Seat(0).Pending() as OptionalEffectRequest)?.Cost?.ToString(), "asked of the caster, with the cost");
        Assert.True(eng.Seat(1).Pending() is null && eng.Seat(2).Pending() is null, "of nobody else");
        Assert.False(eng.SubmitDecision(new OptionalEffectResponse(eng.Pending!.RequestId, 1, true)).Ok, "another player's answer is refused (I15)");
        Done2(eng);
        static void Done2(GameEngine e) { Yes(e); Done(e); }
    }
    /// <summary>I24: an attack trigger into ward in a preview: ward triggers as in the game, the payment is made and named in Choices (118.12a), and the game is untouched.</summary>
    [MtgTest]
    public static void Test_Ward_Preview_AttackTrigger()
    {
        var eng = Board(60030, new[] { 2, 0 }, new[] { (0, "w_tapper"), (1, "w_ward") });
        int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > t && LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PassToDeclare(eng, 0);
        var p = PreviewTests.Attack(0, new[] { (One(eng, "w_tapper", 0), 1) });
        int log = eng.Log.Count; var pv = PreviewTests.Preview(eng, 0, p);
        Assert.True(pv.Legal && pv.Complete && pv.Choices.Any(c => c.Seat == 0 && c.Rule == "118.12a"), "the payment is named: " + string.Join("; ", pv.Choices));
        Assert.Equal(log, eng.Log.Count, "the game is untouched");
        PreviewTests.SameAsTheGame(pv, eng, PreviewTests.PlayLikePreview(eng, p), "ward in a preview");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------ the DSL
    /// <summary>`trigger.nth` and `unless`: the loader and the manifest agree on Esper Sentinel, from v0.42 only, and on what is refused: `unless` on anything but a trigger's
    /// only draw, an event that supplies no player, another payer, `nth` off castSpell, below 1 or with copies. Ward stays one plain-mana ward to a card.</summary>
    [MtgTest]
    public static void Test_Sentinel_LoaderOracleDescribe()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var bad = new List<string>();
        string card = System.Text.Json.JsonDocument.Parse(SentinelFile).RootElement.GetProperty("cards")[0].GetRawText().Replace("\r", "").Replace("\n", "");
        card = System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(card).RootElement);
        void Is(string c, string v, bool want, string what, string? reason = null)
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + c + "]}").All.First(); var o = oracle.Check(c, v);
            if (d.Supported != want || o.Supported != want) bad.Add($"{what}: loader {d.UnsupportedReason ?? "supported"}, manifest {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
            else if (reason != null && !(d.UnsupportedReason ?? "").Contains(reason, StringComparison.Ordinal)) bad.Add($"{what}: refused with '{d.UnsupportedReason}', not '{reason}'");
        }
        string R(string a, string b) { Assert.True(card.Contains(a, StringComparison.Ordinal), "setup: " + a); return card.Replace(a, b, StringComparison.Ordinal); }
        Is(card, "0.42", true, "the card"); Is(card, "0.41", false, "before v0.42");
        const string Nth = ",\"nth\":1", Gen = "\"generic\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"source\"}", On = "\"on\":\"castSpell\"", Un = "\"unless\":{\"player\":\"triggerPlayer\",\"pays\":{" + Gen + "}}";
        Is(R(Nth, ""), "0.42", true, "every noncreature spell"); Is(R(Nth, ",\"nth\":2"), "0.42", true, "the second"); Is(R(Nth, ",\"nth\":0"), "0.42", false, "nth 0"); Is(R(Nth, ",\"nth\":1,\"orCopied\":true"), "0.42", false, "nth with copies", "nth");
        Is(R(Gen, "\"generic\":2"), "0.42", true, "a printed {2}"); Is(R(Gen, "\"generic\":0"), "0.42", false, "{0}"); Is(R(Gen, "\"life\":2"), "0.42", false, "a cost other than mana");
        Is(R("triggerPlayer", "targetController"), "0.42", false, "another payer"); Is(R("triggerPlayer", "you"), "0.42", false, "you");
        Is(R("\"count\":1", "\"count\":2"), "0.42", true, "draw two");
        Is(R("\"node\":\"draw\",\"count\":1", "\"node\":\"gainLife\",\"amount\":1"), "0.42", false, "life unless paid");
        Is(R("\"effects\":[", "\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}},"), "0.42", false, "with another effect");
        string enters = R(On, "\"on\":\"entersBattlefield\"").Replace(Nth, "").Replace("\"of\":\"spell\"", "\"of\":\"permanent\"");
        Is(enters, "0.42", false, "an event with no player", "player"); Is(enters.Replace("," + Un, "").Replace("\"trigger\":{", "\"trigger\":{\"nth\":1,"), "0.42", false, "nth on another event", "nth");
        Is(Card("s1", "{0}", "Sorcery", ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "," + Un + "}]}"), "0.42", false, "on a spell");
        Is(Card("s2", "{0}", "Creature", PT22, Ward("{2}") + "," + Ward("{1}")), "0.42", false, "two printed wards");
        Is(Card("s3", "{0}", "Creature", PT22, "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"life\",\"amount\":2}]}"), "0.42", false, "ward: pay life");
        Assert.True(bad.Count == 0, string.Join("\n  ", bad));
        string text = Describe.Card(Db().Get("esper_sentinel"), Db());
        Assert.True(text.Contains("Whenever an opponent casts their first noncreature spell each turn, draw a card unless that player pays {X}, where X is Esper Sentinel's power.", StringComparison.Ordinal), text);
    }
    /// <summary>check-card drives the trigger: an opponent's noncreature spells, paid once and not once; a wrong engine fails the card.</summary>
    [MtgTest]
    public static void Test_Sentinel_CheckCardDrivesIt()
    {
        void Check(string want, string says)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(SentinelFile)); var r = doc.RootElement.GetProperty("results")[0];
            string reason = r.GetProperty("reason").GetString() ?? "";
            Assert.True(r.GetProperty("outcome").GetString() == want && reason.Contains(says, StringComparison.Ordinal), want + ": " + reason);
        }
        Check("pass", "paid once, not paid once, only on spell 1 of the turn");
        foreach (var (a, says) in new[] { (WardAblation.ControllerPays, "no payment was asked"), (WardAblation.DeclineIsFree, "0 card(s) drawn"), (WardAblation.NthIgnored, "triggered on spell 2") })
        { CheckCard.TestUnlessAblation = a; try { Check("fail", says); } finally { CheckCard.TestUnlessAblation = 0; } }
    }

    // ------------------------------------------------------------------ from the ward review (engine PR 37)
    /// <summary>800.4a, 701.6a: p1 has stolen p2's creature with ward. The countered spell's card waits on two exile effects (616.1) and p1, the ward's
    /// controller, leaves: the creature goes back to p2, and the spell is countered all the same.</summary>
    [MtgTest]
    public static void Test_Ward_StolenCreature_WardsControllerLeavesWhileTheSpellIsCountered()
    {
        foreach (int leaver in new[] { -1, 0, 1, 2, 3 })
        {
            var eng = Board(60014, new[] { 0, 0, 0, 0 }, new[] { (2, "w_ward"), (1, "c_thief"), (3, "w_void"), (3, "w_void2") }, "w_kill");
            int w = eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "w_ward");
            Assert.Equal(1, EffectHooks.DerivedController(O(eng, w), eng.State, eng.Cards), "setup: stolen");
            Cast(eng, 0, "w_kill", w);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { Ask(eng); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            Assert.True(eng.Pending is ReplacementOrderRequest, "setup: an order is asked");
            if (leaver >= 0) eng.LeavePlayer(leaver);
            FuzzTests.ValidateState(eng); Done(eng);
            Assert.Equal(leaver != 2, OnBf(eng, w), $"p{leaver} leaves: the creature lives unless its owner left");
        }
    }
    /// <summary>800.4a, 800.4f: the fifth point where someone can leave: the payer is choosing which of their floating mana pays for ward.</summary>
    [MtgTest]
    public static void Test_Ward_SomeoneLeavesWhileTheManaIsChosen()
    {
        for (int leaver = 0; leaver < 4; leaver++)
        {
            var eng = Board(60100, new[] { 2, 0, 0, 0 }, new[] { (1, "w_ward") }, "w_kill"); int w = One(eng, "w_ward", 1);
            Cast(eng, 0, "w_kill", w); Assert.True(Ask(eng) != null, "setup: the payment is asked");
            eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.White, 2)); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 2));
            Yes(eng); Assert.True(eng.Pending is AbilityManaPaymentRequest { PlayerIndex: 0 }, "setup: which mana");
            eng.LeavePlayer(leaver); FuzzTests.ValidateState(eng);
            if (leaver >= 2) Assert.True(eng.Pending is AbilityManaPaymentRequest { PlayerIndex: 0 }, "still asked");
            Done(eng); Assert.Equal(leaver == 0, OnBf(eng, w), $"p{leaver} leaves");
        }
    }
}
