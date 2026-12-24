using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.53 (E7a, ruling ENGINE-2026-12-23-e7a-triggers-abilities; DSL v0.36, D87): triggers and abilities that do one more thing, on the
/// ten deck cards of the ruling as the shape files spell them (mana costs {0} here). One test or more per row: behaviour, the illegal or gone
/// case, ValidateState and replay equality (Finish), and an ablation that fails it.</summary>
public static class BatchE7aTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string AnyCreature = "{\"of\":\"permanent\",\"types\":[\"Creature\"],\"mode\":\"target\"}";
    internal static readonly string[] Shapes = { "abandoned-air-temple", "chain-reaction", "hammer-of-nazahn", "heros-blade", "imperial-subduer", "kitsune-dawnblade", "path-to-exile",
        "selfless-samurai", "sword-of-fire-and-ice", "the-lonely-mountain" };
    private static string ShapeFile(string n) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e7a-" + n + ".json"));
    private static string Card(string id, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, int p, int t, string subtypes = "\"Bear\"", string more = "")
        => Card(id, "\"Creature\"", ",\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t + more);
    private static string Spell(string id, string? targets, string effects, string type = "Instant")
        => Card(id, "\"" + type + "\"", ",\"spell\":{" + (targets == null ? "" : "\"targets\":\"" + targets + "\",") + "\"effects\":[" + effects + "]}");
    private static string Etb(string effects) => ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[" + effects + "]}]";
    private static string OppTarget => "{\"of\":\"player\",\"controller\":\"opponent\",\"mode\":\"target\"}";
    private static readonly string[] Extra =
    {
        Creature("e7_bear", 2, 2), Creature("e7_cub", 2, 2), Creature("e7_foe", 2, 2), Creature("e7_wall", 0, 9), Creature("e7_legend", 2, 2, "\"Elf\"", ",\"supertypes\":[\"Legendary\"]"),
        Card("e7_plate", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"]"),
        Spell("e7_kill", "targetCreature", "{\"node\":\"destroy\",\"target\":" + AnyCreature + "}"),
        Spell("e7_twins", null, "{\"node\":\"createToken\",\"name\":\"Rod\",\"types\":[\"Creature\"],\"subtypes\":[\"Equipment\"],\"power\":1,\"toughness\":1,\"colors\":[],\"count\":2,\"target\":" + You + "}"),
        // Row 4's other effects as one trigger each: +1/+1 counter then pump-free draw; pump; keyword; damage to an opponent, then life.
        Creature("e7_count", 1, 1, "\"Elf\"", Etb("{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":2,\"target\":" + AnyCreature + "},{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}")),
        Creature("e7_pump", 1, 1, "\"Elf\"", Etb("{\"node\":\"pump\",\"power\":3,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":" + AnyCreature + "}")),
        Creature("e7_fly", 1, 1, "\"Elf\"", Etb("{\"node\":\"grantKeyword\",\"keywords\":[\"flying\"],\"duration\":\"untilEndOfTurn\",\"target\":" + AnyCreature + "},{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}")),
        Creature("e7_ping", 1, 1, "\"Elf\"", Etb("{\"node\":\"damage\",\"amount\":3,\"target\":" + OppTarget + "},{\"node\":\"gainLife\",\"amount\":3,\"target\":" + You + "}")),
        Spell("e7_quake", null, "{\"node\":\"damage\",\"amount\":2,\"target\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"]}}", "Sorcery"),
    };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json)
        {
            foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        }
        foreach (var n in Shapes)
            Add(System.Text.RegularExpressions.Regex.Replace(ShapeFile(n), "\"(manaCost|amount)\": *\"\\{[^\"]*\\}\"", m => n == "the-lonely-mountain" ? m.Value : "\"" + m.Groups[1].Value + "\":\"{0}\""));
        Add("{\"schemaVersion\":\"0.36\",\"cards\":[" + string.Join(",", Extra) + "]}");
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, params string[] spells) => SetupN(seed, 2, mine, theirs, spells);
    private static GameEngine SetupN(ulong seed, int players, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", players, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => O(eng, x).DefinitionId == id && O(eng, x).ControllerIndex == p);
    private static bool On(GameEngine eng, int id) => eng.State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield;
    private static int? Host(GameEngine eng, int equipment) => O(eng, equipment).AttachedTo?.Id;
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(O(eng, id), eng.State, eng.Cards);
    private static int HandSize(GameEngine eng, int p = 0) => eng.State.Players[p].Hand.Length;
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    private static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    private static void SameSet(IEnumerable<int> want, IEnumerable<int> got, string what) => Assert.Equal(string.Join(",", want.OrderBy(x => x)), string.Join(",", got.OrderBy(x => x)), what);
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);

    private static int Hand(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h >= 0) return h;
        eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Hand);
        return TestHelpers.HandCardOf(eng, 0, id);
    }
    /// <summary>A copy of a land put onto the battlefield untapped (the test hook).</summary>
    private static int Land(GameEngine eng, string id) { eng.TestMoveObject(Hand(eng, id), Zone.Battlefield); return One(eng, id); }
    private static void Cast(GameEngine eng, string id, int? target = null) => TestHelpers.Cast(eng, 0, Hand(eng, id), target);
    /// <summary>Pass until a request of type T comes up (it is returned, unanswered), or until nothing is left to resolve (null). Trigger targets,
    /// "you may" and searches are never answered here.</summary>
    private static T? Next<T>(GameEngine eng) where T : DecisionRequest
    {
        for (int i = 0; i < 200; i++)
        {
            if (eng.Pending is T t) return t;
            if (eng.Pending is AbilityTargetsRequest or OptionalEffectRequest or SearchLibraryRequest) throw new Exception("Next: unexpected " + eng.Pending.GetType().Name);
            if (eng.Pending is not PriorityActionRequest pr) { TestHelpers.AutoHandleNonPriority(eng); if (eng.Pending is not PriorityActionRequest && eng.Pending is not T) throw new Exception("Next stuck on " + eng.Pending?.GetType().Name); continue; }
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return null;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        throw new Exception("Next: no end");
    }
    private static void Done(GameEngine eng) => Assert.Null(Next<GameOverProbe>(eng), "resolved");
    private sealed record GameOverProbe() : DecisionRequest(0, 0, "never");
    private static void Target(GameEngine eng, AbilityTargetsRequest q, int id, TargetType type = TargetType.Permanent)
        => Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(type, id)))));
    private static void May(GameEngine eng, bool yes)
    {
        var q = Next<OptionalEffectRequest>(eng);
        Assert.True(q != null, "the player is asked");
        Ok(eng.SubmitDecision(new OptionalEffectResponse(q!.RequestId, q.PlayerIndex, yes)));
    }
    private static void Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }
    /// <summary>Hold the answers this file gives itself.</summary>
    private static void Manual(Action run)
    {
        var (t, s) = (TestHelpers.AutoAnswerTriggerTargets, TestHelpers.AutoAnswerSearch);
        try { run(); } finally { (TestHelpers.AutoAnswerTriggerTargets, TestHelpers.AutoAnswerSearch) = (t, s); }
    }
    private static void Hold() { TestHelpers.AutoAnswerTriggerTargets = false; TestHelpers.AutoAnswerSearch = false; }
    private static void Hexproof(GameEngine eng, int id)
        => eng.TestCreateEffect((eid, seq) => new ContinuousEffectEntry(eid, id, O(eng, id).DefinitionId, "grantKeyword", 0, 0, "targetCreature", "indefinite", null, false, seq,
            Keyword: "hexproof", Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber));

    // ------------------------------------------------------------------------------------------------ 1. Hero's Blade

    /// <summary>701.3a, 603.5: a legendary creature enters: you may attach Hero's Blade to it; yes attaches, no leaves the Blade where it is; a
    /// nonlegendary creature doesn't trigger it.</summary>
    [MtgTest]
    public static void Test_E7a_HerosBlade_AttachToTheEnteringLegend_YesNoAndNonlegendary() => Manual(() =>
    {
        foreach (bool yes in new[] { true, false })
        {
            var eng = Setup(7001, new[] { "heros_blade" }, Array.Empty<string>(), "e7_legend", "e7_bear");
            Hold();
            int blade = One(eng, "heros_blade");
            Cast(eng, "e7_bear");
            Assert.True(Next<OptionalEffectRequest>(eng) == null && Host(eng, blade) == null, "a nonlegendary creature: no trigger");
            Cast(eng, "e7_legend");
            May(eng, yes); Done(eng);
            int legend = One(eng, "e7_legend");
            Assert.Equal(yes ? legend : (int?)null, Host(eng, blade), "attached to the legend: " + yes);
            Assert.Equal(yes ? (5, 4) : (2, 2), PT(eng, legend), "+3/+2 with the Blade");
            Finish(eng);
        }
    });

    /// <summary>608.2h, 701.3b: the legend dies before the trigger resolves: nobody is asked and the Blade stays on its old host. Ablation (the
    /// player is asked anyway): fails.</summary>
    [MtgTest]
    public static void Test_E7a_HerosBlade_CreatureGone_NothingMoves() => Manual(() =>
    {
        void Run(GameEngine.E7aAblation ab)
        {
            var eng = Setup(7002, new[] { "heros_blade", "e7_bear" }, Array.Empty<string>(), "e7_legend", "e7_kill");
            Hold(); eng.TestE7aAblation = ab;
            int blade = One(eng, "heros_blade"), bear = One(eng, "e7_bear");
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, blade, 0, bear), "equip"); Done(eng);
            Assert.Equal((int?)bear, Host(eng, blade), "setup: on the bear");
            Cast(eng, "e7_legend");
            for (int i = 0; i < 4 && !eng.State.Stack.Any(s => s.SourceObjectId == blade); i++)
            { var pr = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); }
            Assert.True(eng.State.Stack.Any(s => s.SourceObjectId == blade), "setup: the trigger is on the stack");
            Cast(eng, "e7_kill", One(eng, "e7_legend"));
            Assert.Null(Next<OptionalEffectRequest>(eng), "nobody is asked");
            Assert.Equal((int?)bear, Host(eng, blade), "the Blade stays");
            Finish(eng);
        }
        Run(0);
        Fails(() => Run(GameEngine.E7aAblation.AskGoneAttach), "ablation: asked about a gone creature");
    });

    // ------------------------------------------------------------------------------------------------ 2. Hammer of Nazahn

    /// <summary>603.2c, 603.3d: two Equipment one after the other: one trigger each, each with its own target (a creature you control only), each
    /// attaching its own Equipment. Ablation (the Hammer itself is attached): fails.</summary>
    [MtgTest]
    public static void Test_E7a_Hammer_AttachesTheEquipmentThatEntered() => Manual(() =>
    {
        void Run(GameEngine.E7aAblation ab)
        {
            var eng = Setup(7003, new[] { "hammer_of_nazahn", "e7_bear", "e7_cub" }, new[] { "e7_foe" }, "e7_plate");
            Hold(); eng.TestE7aAblation = ab;
            int hammer = One(eng, "hammer_of_nazahn"), bear = One(eng, "e7_bear"), cub = One(eng, "e7_cub");
            int? was = Host(eng, hammer); // its own enter trigger in the setup
            foreach (int to in new[] { bear, cub })
            {
                eng.TestMoveObject(eng.State.Players[0].Library.Concat(eng.State.Players[0].Hand).First(x => O(eng, x).DefinitionId == "e7_plate"), Zone.Battlefield);
                var q = Next<AbilityTargetsRequest>(eng)!;
                SameSet(new[] { bear, cub }, q.Options.Select(o => o.Id), "targets: creatures you control");
                Target(eng, q, to);
            }
            Assert.Equal(2, eng.State.Stack.Count(x => x.SourceObjectId == hammer), "one trigger per Equipment");
            May(eng, true); May(eng, true); Done(eng);
            var plates = eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == "e7_plate").ToList();
            Assert.True(plates.Count == 2 && Host(eng, plates[0]) == bear && Host(eng, plates[1]) == cub, "each Equipment on its own trigger's target");
            Assert.Equal(was, Host(eng, hammer), "the Hammer didn't move");
            Finish(eng);
        }
        Run(0);
        Fails(() => Run(GameEngine.E7aAblation.WrongAttachment), "ablation: the source is attached");
    });

    /// <summary>603.2c, 301.5c, 701.3b: two Equipment that are also creatures entering together: two triggers, each with a target; such an Equipment
    /// can't be attached, so nobody is asked and nothing moves.</summary>
    [MtgTest]
    public static void Test_E7a_Hammer_TwoTogether_TwoTriggers_CreatureEquipmentCantAttach() => Manual(() =>
    {
        var eng = Setup(7018, new[] { "hammer_of_nazahn", "e7_bear" }, new[] { "e7_foe" }, "e7_twins");
        Hold();
        int bear = One(eng, "e7_bear");
        Cast(eng, "e7_twins");
        for (int i = 0; i < 2; i++)
        {
            var q = Next<AbilityTargetsRequest>(eng);
            Assert.True(q != null, "one trigger per Equipment");
            Target(eng, q!, bear);
        }
        Assert.Null(Next<OptionalEffectRequest>(eng), "701.3b: can't attach, nobody is asked");
        Assert.True(eng.State.Battlefield.Where(x => O(eng, x).IsToken).All(x => Host(eng, x) == null), "nothing moved");
        Finish(eng);
    });

    /// <summary>The Hammer sees itself enter; its target gone at resolution: nothing attaches and nobody is asked (608.2b). Declined: nothing
    /// attaches (603.5).</summary>
    [MtgTest]
    public static void Test_E7a_Hammer_ItselfEntering_Declined_TargetGone() => Manual(() =>
    {
        foreach (var mode in new[] { "yes", "no", "gone" })
        {
            var eng = Setup(7004, new[] { "e7_bear", "e7_cub" }, Array.Empty<string>(), "hammer_of_nazahn", "e7_kill");
            Hold();
            int bear = One(eng, "e7_bear");
            Cast(eng, "hammer_of_nazahn");
            Target(eng, Next<AbilityTargetsRequest>(eng)!, bear);
            int hammer = One(eng, "hammer_of_nazahn");
            if (mode == "gone") { Cast(eng, "e7_kill", bear); Assert.Null(Next<OptionalEffectRequest>(eng), "nobody is asked"); }
            else { May(eng, mode == "yes"); Done(eng); }
            Assert.Equal(mode == "yes" ? bear : (int?)null, Host(eng, hammer), mode);
            if (mode == "yes") Assert.Equal((4, 2), PT(eng, bear), "+2/+0");
            Finish(eng);
        }
    });

    // ------------------------------------------------------------------------------------------------ 3. tap a chosen target

    /// <summary>701.26a, 603.3d: Imperial Subduer: a Samurai attacks alone: only an opponent's creature is a legal target; it is tapped. A target
    /// that gained hexproof in response is illegal: it stays untapped (608.2b). Ablation (hexproof ignored at the recheck): fails.</summary>
    [MtgTest]
    public static void Test_E7a_Subduer_TapsAnOpponentsCreature_IllegalTargetStaysUntapped() => Manual(() =>
    {
        void Run(bool illegal, bool ablate)
        {
            var eng = Setup(7005, new[] { "imperial_subduer", "e7_bear" }, new[] { "e7_foe", "e7_wall" });
            Hold();
            int foe = One(eng, "e7_foe", 1);
            Attack(eng, One(eng, "imperial_subduer"));
            var q = Next<AbilityTargetsRequest>(eng)!;
            SameSet(new[] { foe, One(eng, "e7_wall", 1) }, q.Options.Select(o => o.Id), "only creatures you don't control");
            Target(eng, q, foe);
            if (illegal) Hexproof(eng, foe);
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.SkipUntargetable;
            for (int i = 0; i < 4 && !eng.State.Stack.IsEmpty; i++)
            { var pr = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); }
            Assert.Equal(!illegal, O(eng, foe).Tapped, "tapped");
            Finish(eng);
        }
        Run(false, false); Run(true, false);
        Fails(() => Run(true, true), "ablation: hexproof ignored at the recheck");
    });

    /// <summary>603.5: Kitsune Dawnblade's "you may tap target creature": yes taps, no doesn't; the target is chosen either way.</summary>
    [MtgTest]
    public static void Test_E7a_Dawnblade_MayTap() => Manual(() =>
    {
        foreach (bool yes in new[] { true, false })
        {
            var eng = Setup(7019, new[] { "e7_bear" }, new[] { "e7_foe" }, "kitsune_dawnblade");
            Hold();
            int foe = One(eng, "e7_foe", 1);
            Cast(eng, "kitsune_dawnblade");
            var q = Next<AbilityTargetsRequest>(eng)!;
            Assert.Equal(3, q.Options.Length, "any creature: itself, yours, theirs");
            Target(eng, q, foe); May(eng, yes); Done(eng);
            Assert.Equal(yes, O(eng, foe).Tapped, "tapped");
            Finish(eng);
        }
    });

    // ------------------------------------------------------------------------------------------------ 4. a chosen target in a list

    /// <summary>115.1d, 608.2b: Sword of Fire and Ice: 2 damage to any target, then draw. The only target gone: no damage and no card. Ablation
    /// (no recheck): the card is drawn and the test fails.</summary>
    [MtgTest]
    public static void Test_E7a_SwordOfFireAndIce_DamageThenDraw_IllegalTargetNoDraw() => Manual(() =>
    {
        void Run(string mode, bool ablate)
        {
            var eng = Setup(7007, new[] { "sword_of_fire_and_ice", "e7_bear" }, new[] { "e7_foe" }, "e7_kill");
            Hold();
            int sword = One(eng, "sword_of_fire_and_ice"), bear = One(eng, "e7_bear"), foe = One(eng, "e7_foe", 1);
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, sword, 0, bear), "equip"); Done(eng);
            Hand(eng, "e7_kill");
            Attack(eng, bear);
            AbilityTargetsRequest? q = null;
            for (int i = 0; i < 30 && (q = eng.Pending as AbilityTargetsRequest) == null; i++)
            {
                if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                else if (eng.Pending is DeclareBlockersRequest db) Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, ImmutableArray<BlockAssignment>.Empty)));
                else TestHelpers.AutoHandleNonPriority(eng);
            }
            Assert.True(q != null, "combat damage to a player triggers it");
            Assert.True(q!.Options.Any(o => o.Type == TargetType.Player) && q.Options.Any(o => o.Id == foe), "any target");
            int life = Life(eng, 1), hand = HandSize(eng);
            if (mode == "player") Target(eng, q, 1, TargetType.Player); else Target(eng, q, foe);
            if (mode == "gone") { Cast(eng, "e7_kill", foe); hand--; }
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.NoResolutionRecheck;
            Done(eng);
            Assert.Equal(mode == "player" ? life - 2 : life, Life(eng, 1), mode + ": life");
            Assert.Equal(false, mode != "player" && On(eng, foe), mode + ": the 2/2 is gone");
            Assert.Equal(mode == "gone" ? hand : hand + 1, HandSize(eng), mode + ": cards in hand");
            Finish(eng);
        }
        Run("player", false); Run("creature", false); Run("gone", false);
        Fails(() => Run("gone", true), "ablation: the target isn't checked again");
    });

    /// <summary>The other effects on a chosen target: counters then life, a pump alone, a keyword then a card, damage to target opponent then
    /// life. Ablation (the effect reads the entering creature, not the target): fails.</summary>
    [MtgTest]
    public static void Test_E7a_ListTarget_CountersPumpKeywordOpponent() => Manual(() =>
    {
        void Run(GameEngine.E7aAblation ab)
        {
            var eng = Setup(7008, new[] { "e7_bear" }, new[] { "e7_foe" }, "e7_count", "e7_pump", "e7_fly", "e7_ping");
            Hold(); eng.TestE7aAblation = ab;
            int foe = One(eng, "e7_foe", 1), life = Life(eng, 0);
            Cast(eng, "e7_count"); Target(eng, Next<AbilityTargetsRequest>(eng)!, foe); Done(eng);
            Assert.True(O(eng, foe).PlusOneCounters == 2 && Life(eng, 0) == life + 1, "two counters on the target, then 1 life");
            Cast(eng, "e7_pump"); Target(eng, Next<AbilityTargetsRequest>(eng)!, foe); Done(eng);
            Assert.Equal((7, 5), PT(eng, foe), "the target gets +3/+1");
            int hand0 = Hand(eng, "e7_fly"), hand = HandSize(eng) - 1;
            Cast(eng, "e7_fly"); Target(eng, Next<AbilityTargetsRequest>(eng)!, foe); Done(eng);
            Assert.True(EffectHooks.HasKeyword(O(eng, foe), Keywords.Flying, eng.State, eng.Cards) && HandSize(eng) == hand + 1, "the target gains flying, then a card");
            Cast(eng, "e7_ping");
            int theirs = Life(eng, 1); life = Life(eng, 0);
            Done(eng); // one opponent, the only legal target: chosen without a question
            Assert.True(Life(eng, 1) == theirs - 3 && Life(eng, 0) == life + 3, "3 damage, then 3 life");
            Finish(eng);
        }
        Run(0);
        Fails(() => Run(GameEngine.E7aAblation.TargetReadsTrigger), "ablation: the effect reads the trigger object");
    });

    // ------------------------------------------------------------------------------------------------ 5. Selfless Samurai

    /// <summary>115.1c, 602.2b, through the player surface: the target is chosen before the sacrifice, never the Samurai itself and never an
    /// opponent's creature; alone it can't be activated. The target gone: nothing. Ablation ("another" ignored): the Samurai is offered.</summary>
    [MtgTest]
    public static void Test_E7a_SelflessSamurai_AnotherTargetBeforeTheSacrifice() => Manual(() =>
    {
        void Run(bool gone, GameEngine.E7aAblation ab)
        {
            var eng = Setup(7009, new[] { "selfless_samurai", "e7_bear" }, new[] { "e7_foe" }, "e7_kill");
            Hold(); eng.TestE7aAblation = ab;
            int sam = One(eng, "selfless_samurai"), bear = One(eng, "e7_bear");
            var seat = eng.Seat(0);
            var pr = (PriorityActionRequest)seat.Pending()!;
            Ok(seat.Submit(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, sam, 0)));
            var q = (AbilityTargetsRequest)seat.Pending()!;
            Assert.True(On(eng, sam), "602.2b: the Samurai is still there when the target is chosen");
            SameSet(new[] { bear }, q.Options.Select(o => o.Id), "another creature you control");
            Assert.Null(eng.Seat(1).Pending(), "the opponent is asked nothing");
            Ok(seat.Submit(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
            for (int i = 0; i < 5 && eng.Pending is AbilityCostChoiceRequest c; i++) Ok(seat.Submit(new AbilityCostChoiceResponse(c.RequestId, 0, 0)));
            Assert.False(On(eng, sam), "sacrificed as a cost");
            if (gone) Cast(eng, "e7_kill", bear);
            Done(eng);
            if (!gone) Assert.True(EffectHooks.HasKeyword(O(eng, bear), Keywords.Indestructible, eng.State, eng.Cards), "indestructible");
            else Assert.False(On(eng, bear), "died first; nothing gains it");
            Finish(eng);
        }
        Run(false, 0); Run(true, 0);
        Fails(() => Run(false, GameEngine.E7aAblation.AnotherIsAny), "ablation: 'another' ignored");
        var alone = Setup(7010, new[] { "selfless_samurai" }, new[] { "e7_foe" });
        Assert.False(ActivatedAbilityTests.Act(alone, 0, One(alone, "selfless_samurai")).Ok, "no other creature: no legal target, no activation");
        Assert.True(On(alone, One(alone, "selfless_samurai")), "not sacrificed");
        Finish(alone);
    });

    // ------------------------------------------------------------------------------------------------ 6. The Lonely Mountain

    /// <summary>602.2b, 111.1: the token ability costs {1} less per Equipment you control and makes a 2/2 red Dwarf; not at instant speed
    /// (602.5d). Ablation (no Equipment): the same cost check fails.</summary>
    [MtgTest]
    public static void Test_E7a_LonelyMountain_TokenForReducedCost_SorceryOnly() => Manual(() =>
    {
        void Run(bool equipment)
        {
            var eng = Setup(7011, new[] { "e7_plate", "e7_plate" }, Array.Empty<string>(), "the_lonely_mountain");
            int land = Land(eng, "the_lonely_mountain");
            Assert.False(O(eng, land).Tapped, "entered untapped: you control an Equipment");
            if (!equipment) while (eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "e7_plate")) eng.TestMoveObject(One(eng, "e7_plate"), Zone.Hand);
            eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == "plateau"), Zone.Battlefield); // {W}{W} floating + one land = {2}{R}
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, land), "activate");
            Done(eng);
            var dwarf = eng.State.Battlefield.Select(x => O(eng, x)).Single(o => o.IsToken);
            Assert.True(PT(eng, dwarf.Id) == (2, 2) && dwarf.ControllerIndex == 0, "a 2/2 token");
            Assert.True(eng.State.Players[0].Mana.Total == 0 && O(eng, land).Tapped, "{4}{R} less {1} for each of two Equipment: three mana, all of it spent");
            Finish(eng);
        }
        Run(true);
        Fails(() => Run(false), "ablation: no Equipment, full cost");
        var e3 = Setup(7012, new[] { "e7_bear" }, Array.Empty<string>(), "the_lonely_mountain");
        Assert.True(O(e3, Land(e3, "the_lonely_mountain")).Tapped, "enters tapped: no Equipment");
        var e2 = Setup(7012, new[] { "e7_bear", "e7_plate" }, Array.Empty<string>(), "the_lonely_mountain");
        int land2 = Land(e2, "the_lonely_mountain");
        Attack(e2, One(e2, "e7_bear"));
        Assert.True(e2.Pending is PriorityActionRequest { PlayerIndex: 0 }, "setup: priority in combat");
        Assert.False(ActivatedAbilityTests.Act(e2, 0, land2).Ok, "sorcery timing");
        Finish(e2);
    });

    // ------------------------------------------------------------------------------------------------ 7. Abandoned Air Temple

    /// <summary>608.2f, 122.1: a +1/+1 counter on each creature you control when it resolves: one killed in response gets none, the
    /// opponent's gets none. Ablation (every permanent): fails.</summary>
    [MtgTest]
    public static void Test_E7a_AirTemple_CounterOnEachCreatureYouControl() => Manual(() =>
    {
        void Run(GameEngine.E7aAblation ab)
        {
            var eng = Setup(7013, new[] { "e7_bear", "e7_cub", "e7_wall" }, new[] { "e7_foe" }, "e7_kill", "abandoned_air_temple", "plains");
            eng.TestE7aAblation = ab;
            eng.TestMoveObject(Hand(eng, "plains"), Zone.Battlefield); // a basic land: the Temple enters untapped
            int temple = Land(eng, "abandoned_air_temple"), bear = One(eng, "e7_bear"), cub = One(eng, "e7_cub"), wall = One(eng, "e7_wall"), foe = One(eng, "e7_foe", 1);
            var a = eng.Cards.Get("abandoned_air_temple").Activated!;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, temple, a.ToList().FindIndex(x => x.Effects.Any(y => y.Effect == CardEffect.AddCounters))), "activate");
            Cast(eng, "e7_kill", cub);
            Done(eng);
            Assert.True(O(eng, bear).PlusOneCounters == 1 && O(eng, wall).PlusOneCounters == 1, "one on each of yours");
            Assert.False(On(eng, cub), "the killed one is gone");
            Assert.Equal(0, O(eng, foe).PlusOneCounters, "none on the opponent's");
            Finish(eng);
        }
        Run(0);
        Fails(() => Run(GameEngine.E7aAblation.GroupIsEverything), "ablation: every permanent");
    });

    // ------------------------------------------------------------------------------------------------ 8. Chain Reaction

    /// <summary>608.2h, 120.3: X is counted once, the damage is dealt at once: with four creatures the 0/9 has 4 damage and the three 2/2s die
    /// together. A fixed amount works too. Ablation (the fixed 2 in place of X): fails.</summary>
    [MtgTest]
    public static void Test_E7a_ChainReaction_XCountedOnce_AllAtOnce() => Manual(() =>
    {
        void Run(string spell, int each)
        {
            var eng = Setup(7014, new[] { "e7_bear", "e7_wall" }, new[] { "e7_foe", "e7_cub" }, spell);
            int wall = One(eng, "e7_wall"), life = Life(eng, 0) + Life(eng, 1);
            Cast(eng, spell); Done(eng);
            Assert.Equal(each, O(eng, wall).Damage, "damage on the wall");
            Assert.Equal(1, eng.State.Battlefield.Count(x => EffectHooks.DerivedTypes(O(eng, x), eng.State, eng.Cards).types.Contains("Creature")), "the 2/2s are gone");
            Assert.Equal(life, Life(eng, 0) + Life(eng, 1), "players take none");
            Finish(eng);
        }
        Run("chain_reaction", 4); Run("e7_quake", 2);
        Fails(() => Run("e7_quake", 4), "ablation: a fixed amount in place of X");
    });

    // ------------------------------------------------------------------------------------------------ 9. Path to Exile

    /// <summary>608.2h, 701.23: through the player surface of a four-player game. The exiled creature's controller, not the caster, is asked and
    /// searches their own library; the land enters tapped under their control; every other seat receives no request and none of their library's
    /// cards. Declined: no search and no shuffle. Ablation (the caster is asked): fails.</summary>
    [MtgTest]
    public static void Test_E7a_PathToExile_ItsControllerSearches_NoOtherSeatSees() => Manual(() =>
    {
        void Run(bool yes, GameEngine.E7aAblation ab)
        {
            var eng = CostModifierTests.SetupWith(Db(), "plains", 4, 7015, new[] { (0, new[] { "e7_bear" }), (1, new[] { "e7_foe" }) }, Array.Empty<(int, string)>(), "path_to_exile");
            Hold(); eng.TestE7aAblation = ab;
            void Hidden(string when)
            {
                var lib = eng.State.Players[1].Library.ToHashSet();
                foreach (int s in new[] { 0, 2, 3 })
                {
                    Assert.Null(eng.Seat(s).Pending(), $"{when}: seat {s} is asked nothing");
                    Assert.False(PlayerSurfaceTests.IdsIn(eng.ViewFor(s)).Any(lib.Contains), $"{when}: seat {s} sees no card of that library");
                }
            }
            int foe = One(eng, "e7_foe", 1);
            Cast(eng, "path_to_exile", foe);
            var q = Next<OptionalEffectRequest>(eng);
            Assert.True(q != null && q.PlayerIndex == 1, "the creature's controller is asked");
            Assert.False(On(eng, foe), "exiled first");
            Hidden("may");
            var before = eng.State.Players[1].Library; int mark = eng.Log.Count;
            Ok(eng.Seat(1).Submit(new OptionalEffectResponse(q!.RequestId, 1, yes)));
            if (yes)
            {
                var sr = (SearchLibraryRequest)eng.Seat(1).Pending()!;
                Assert.True(sr.Cards.SequenceEqual(before), "their own library");
                Hidden("search");
                Assert.True(sr.Eligible.All(c => eng.Cards.Get(O(eng, c).DefinitionId).IsBasicLand) && sr.Eligible.Length > 0, "basic lands only");
                Ok(eng.Seat(1).Submit(new SearchLibraryResponse(sr.RequestId, 1, sr.Eligible.Take(1).ToImmutableArray())));
            }
            Done(eng);
            Assert.Equal(yes, eng.Log.Skip(mark).OfType<LibraryShuffledEvent>().Any(), "shuffled only after a search");
            if (!yes) Assert.True(eng.State.Players[1].Library.SequenceEqual(before), "declined: the library is untouched");
            else
            {
                var land = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.FromZone == Zone.Library).NewObject;
                Assert.True(land.Zone == Zone.Battlefield && land.Tapped && land.ControllerIndex == 1, "enters tapped under their control");
            }
            Finish(eng);
        }
        Run(true, 0); Run(false, 0);
        Fails(() => Run(true, GameEngine.E7aAblation.CasterChooses), "ablation: the caster is asked");
    });

    /// <summary>608.2b, 608.2h: the only target gone: no exile, no question. A creature you gained control of: you, its controller as it left, are
    /// asked, not its owner.</summary>
    [MtgTest]
    public static void Test_E7a_PathToExile_TargetGone_AndLastKnownController() => Manual(() =>
    {
        var eng = Setup(7016, new[] { "e7_bear" }, new[] { "e7_foe" }, "path_to_exile", "e7_kill");
        Hold();
        int foe = One(eng, "e7_foe", 1);
        Cast(eng, "path_to_exile", foe); Cast(eng, "e7_kill", foe);
        Assert.Null(Next<OptionalEffectRequest>(eng), "nobody is asked");
        Finish(eng);
        eng = Setup(7017, new[] { "e7_bear" }, new[] { "e7_foe" }, "path_to_exile");
        Hold();
        foe = One(eng, "e7_foe", 1);
        eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, foe, "e7_foe", "setController", 0, 0, "targetCreature", "indefinite", null, false, seq,
            Origin: "resolution", AffectedIds: ImmutableArray.Create(foe), ControllerPlayer: 0, CreatedTurn: eng.State.TurnNumber));
        Cast(eng, "path_to_exile", foe);
        Assert.Equal(0, Next<OptionalEffectRequest>(eng)?.PlayerIndex ?? -1, "its last controller is asked");
        May(eng, false); Done(eng);
        Finish(eng);
    });

    // ------------------------------------------------------------------------------------------------ versions, refusals, the card checker

    private static string Verdict(string json)
    {
        using var doc = JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results")[0];
        return r.GetProperty("outcome").GetString() + ": " + r.GetProperty("reason").GetString();
    }
    private static string Wrap(string card, string v = "0.36") => "{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}";

    /// <summary>I13: at v0.35 each card is still refused, except those whose shape 0.35 already had. At v0.36: two chosen targets in one list, a
    /// search by the controller before the exile, and a counter kind lists don't run are refused.</summary>
    [MtgTest]
    public static void Test_E7a_OlderVersionAndRefusals()
    {
        foreach (var n in Shapes)
        {
            Assert.True(Verdict(ShapeFile(n)).StartsWith("pass", StringComparison.Ordinal), n + ": " + Verdict(ShapeFile(n)));
            string old = Verdict(ShapeFile(n).Replace("0.36", "0.35"));
            Assert.True(old.StartsWith(n == "chain-reaction" ? "pass" : "unsupported", StringComparison.Ordinal), n + " at 0.35: " + old); // eachTarget is v0.27: only the loader refused it
        }
        string pump = "{\"node\":\"pump\",\"power\":1,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":" + AnyCreature + "}";
        foreach (var (what, card) in new[]
        {
            ("two chosen targets", Creature("e7_r1", 1, 1, "\"Elf\"", Etb(pump + "," + pump))),
            ("search first", Spell("e7_r2", "targetCreature", "{\"node\":\"search\",\"library\":\"targetController\",\"filter\":{\"of\":\"card\",\"types\":[\"Land\"]},\"destination\":\"hand\",\"shuffle\":\"after\"},{\"node\":\"destroy\",\"target\":" + AnyCreature + "}")),
            ("hone counters in a list", Creature("e7_r3", 1, 1, "\"Elf\"", Etb("{\"node\":\"addCounters\",\"kind\":\"hone\",\"count\":1,\"target\":" + AnyCreature + "},{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}"))),
        })
            Assert.True(Verdict(Wrap(card)).StartsWith("unsupported", StringComparison.Ordinal), what + ": " + Verdict(Wrap(card)));
    }

    /// <summary>C1: on every v0.36 shape with one field or list element removed, or one word swapped, and at every MINOR, the loader and the
    /// manifest-only oracle agree on supported or not.</summary>
    [MtgTest]
    public static void Test_E7a_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
        var cards = Shapes.Select(n => JsonDocument.Parse(ShapeFile(n)).RootElement.GetProperty("cards")[0].GetRawText())
            .Concat(Extra.Where(c => !c.Contains("e7_plate", StringComparison.Ordinal))).ToList();
        string[] words = { "you", "opponent", "self", "triggerObject", "pump", "tap", "damage", "addCounters", "destroy", "target", "each", "permanent", "player", "any", "targetController", "p1p1", "hone", "Creature" };
        void Compare(string card, string v, string what)
        {
            cells++;
            var o = oracle.Check(card, v);
            CardDefinition d;
            try { d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(x => !x.Id.Contains("::", StringComparison.Ordinal)); } // the card, not a token definition it makes
            catch (Exception ex) { bad.Add($"{what} at {v}: the loader throws {ex.GetType().Name} {ex.StackTrace!.Split('\n').FirstOrDefault(l => l.Contains("MtgEngine"))?.Trim()}"); return; }
            if (d.Supported != o.Supported) bad.Add($"{d.Id} {what} at {v}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
        }
        foreach (var card in cards)
        {
            for (int m = 25; m <= 36; m++) Compare(card, "0." + m, "whole");
            foreach (var (mutant, what) in Mutants(card, words).Where(m => !(m.What.Contains("$.abilities[0]", StringComparison.Ordinal) && card.Contains("\"abilities\":[{\"kind\":\"replacement\"", StringComparison.Ordinal)))) // the manifest describes replacements outside the oracle's reach
                Compare(mutant, "0.36", what);
        }
        Assert.True(cells > 1000 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(25)));
    }
    internal static IEnumerable<(string Card, string What)> Mutants(string card, string[] words, bool everywhere = false)
    {
        var paths = new List<string>();
        void Walk(System.Text.Json.Nodes.JsonNode? n) { if (n == null) return; if (n.GetPath() != "$") paths.Add(n.GetPath()); if (n is System.Text.Json.Nodes.JsonObject o) foreach (var p in o) Walk(p.Value); else if (n is System.Text.Json.Nodes.JsonArray a) foreach (var x in a) Walk(x); }
        System.Text.Json.Nodes.JsonNode Root() => System.Text.Json.Nodes.JsonNode.Parse(card)!;
        System.Text.Json.Nodes.JsonNode At(System.Text.Json.Nodes.JsonNode root, string path)
        {
            var n = root;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(path, "\\.([A-Za-z0-9_]+)|\\[([0-9]+)\\]")) n = m.Groups[1].Success ? n[m.Groups[1].Value]! : n[int.Parse(m.Groups[2].Value)]!;
            return n;
        }
        Walk(Root()["abilities"] ?? Root()["spell"]);
        foreach (var p in paths)
        {
            var r = Root(); var n = At(r, p);
            if (n.Parent is System.Text.Json.Nodes.JsonObject po) po.Remove(n.GetPropertyName()); else ((System.Text.Json.Nodes.JsonArray)n.Parent!).RemoveAt(n.GetElementIndex());
            yield return (r.ToJsonString(), "without " + p);
            if (n is not System.Text.Json.Nodes.JsonValue v || !v.TryGetValue<string>(out var was) || !(everywhere || p.Contains(".effects", StringComparison.Ordinal))) continue;
            foreach (var w in words.Where(w => w != was)) { r = Root(); At(r, p).ReplaceWith(w); yield return (r.ToJsonString(), $"{p}={w}"); }
        }
    }

    private const string ReturnEtb = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":"
        + "{\"mode\":\"chosen\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}]}";
    private static string Rogue(string id, string cost, string subtypes)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],\"power\":3,\"toughness\":2,\"colorIdentity\":[\"U\"],"
           + "\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":0,\"duration\":\"whileSourceRemains\",\"affected\":{\"self\":true}}," + ReturnEtb + "]}";

    /// <summary>F1 (review e6dc897): Keymaster Rogue, Storm Sculptor: a creature with a static ability and an enter trigger that returns a creature
    /// gets the helper creature too. Ablation (0.3.52: only the plain deck had it): fails.</summary>
    [MtgTest]
    public static void Test_E7a_F1_StaticAndEnterReturn_HasAnotherCreature()
    {
        void Run()
        {
            foreach (var c in new[] { Rogue("e7_rogue", "{3}{U}", "\"Human\",\"Rogue\""), Rogue("e7_sculptor", "{3}{U}", "\"Merfolk\",\"Wizard\"") })
                Assert.True(Verdict(Wrap(c, "0.35")).StartsWith("pass", StringComparison.Ordinal), Verdict(Wrap(c, "0.35")));
        }
        Run();
        CheckCard.TestF1Ablation = true;
        try { Fails(Run, "ablation: no helper beside a static"); } finally { CheckCard.TestF1Ablation = false; }
    }

    /// <summary>F3: a Dwarf with "Other Dwarves you control get +1/+1": the second copy is inside the selector, and a plain creature must stay
    /// outside. Ablations: the 0.3.52 judgement fails the card; an engine that ignores the selector is still caught.</summary>
    [MtgTest]
    public static void Test_E7a_F3_LordOfItsOwnType_CopyJudgedBySelector()
    {
        string lord = "{\"id\":\"e7_lord\",\"oracleId\":\"e7_lord\",\"name\":\"Dwarf Lord\",\"manaCost\":\"{1}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"],\"power\":2,\"toughness\":2,\"colorIdentity\":[\"W\"],"
            + "\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"other\":true,\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"]}}]}";
        void Run() => Assert.True(Verdict(Wrap(lord, "0.35")).StartsWith("pass", StringComparison.Ordinal), Verdict(Wrap(lord, "0.35")));
        Run();
        CheckCard.TestF3Ablation = true;
        try { Fails(Run, "ablation: the copy judged as an outsider"); } finally { CheckCard.TestF3Ablation = false; }
        EffectHooks.TestIgnoreSelectorTeam = true;
        try { Fails(Run, "ablation: the engine ignores the selector"); } finally { EffectHooks.TestIgnoreSelectorTeam = false; }
    }
}
