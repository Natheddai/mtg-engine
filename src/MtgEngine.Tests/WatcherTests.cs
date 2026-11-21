using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice E1 (ruling 4ff86d6): I22 ablations, the 616.1 both-orders test, and the loader rows for watcher sources, v0.9 and
/// the narrowed constraints. Scenario helpers come from the Perchance harness (generic costs, forests).</summary>
public static partial class PerchanceTriggerTests
{
    // ------------------------------------------------------------------ I22 ablations (each breaks the scenario that pins it)
    private static int DestroyAllWatched(ulong seed, string watcher, string other, int others, GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = Game(seed, Deck((watcher, 4), (other, 8)), Deck((Clearing, 8)));
        Play(eng, 0, watcher);
        for (int i = 0; i < others; i++) Play(eng, 0, other);
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count;
        Play(eng, 1, Clearing);
        return Watched(eng, mark, watcher);
    }

    [MtgTest]
    public static void Test_E1_I22_Ablation_PerMemberDetection_BreaksT09()
    {
        Assert.Equal(2, DestroyAllWatched(9601, Mourner, Ox, 2, GameEngine.WatcherAblation.None, out _), "live: T09 sees both Oxen");
        int n = DestroyAllWatched(9601, Mourner, Ox, 2, GameEngine.WatcherAblation.PerMemberDetection, out var e);
        Console.WriteLine($"  E1 ablation PerMemberDetection: T09 watcher triggers {n} (live 2)");
        Assert.True(n != 2, $"ablation (detect per move, not per event): T09 must break, got {n}");
        Check(e);
    }

    [MtgTest]
    public static void Test_E1_I22_Ablation_LiveLookBack_BreaksT30()
    {
        Assert.Equal(3, DestroyAllWatched(9602, Listener, Piglet, 2, GameEngine.WatcherAblation.None, out _), "live: T30 three triggers");
        int n = DestroyAllWatched(9602, Listener, Piglet, 2, GameEngine.WatcherAblation.LiveLookBack, out var e);
        Console.WriteLine($"  E1 ablation LiveLookBack: T30 watcher triggers {n} (live 3)");
        Assert.True(n != 3, $"ablation (leaves watchers read live state, not S0): T30 must break, got {n}");
        Check(e);
    }

    [MtgTest]
    public static void Test_E1_I22_Ablation_PerMemberOneOrMore_BreaksT29()
    {
        Assert.Equal(1, DestroyAllWatched(9603, Swarm, Piglet, 2, GameEngine.WatcherAblation.None, out _), "live: T29 once");
        int n = DestroyAllWatched(9603, Swarm, Piglet, 2, GameEngine.WatcherAblation.PerMemberOneOrMore, out var e);
        Console.WriteLine($"  E1 ablation PerMemberOneOrMore: T29 watcher triggers {n} (live 1)");
        Assert.True(n > 1, $"ablation (oneOrMore queued per member): T29 must trigger more than once, got {n}");
        Check(e);
    }

    // ------------------------------------------------------------------ 616.1 both orders, a pause inside a destroyAll group
    private const string ExileMine = "e1_exile_mine", HandMine = "e1_hand_mine", LeaveWatch = "e1_leave_watch";
    private static CardDatabase? _e1db;
    private static CardDatabase E1Db()
    {
        if (_e1db != null) return _e1db;
        string Repl(string id, string dest) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Enchantment\"],"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"you\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"indefinite\"}]}";
        string watch = "{\"id\":\"" + LeaveWatch + "\",\"oracleId\":\"" + LeaveWatch + "\",\"name\":\"Leave Watcher\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":3,"
            + "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"leavesBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\"}},"
            + "\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]}";
        var merged = ScenarioDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.9\",\"cards\":[" + Repl(ExileMine, "exile") + "," + Repl(HandMine, "hand") + "," + watch + "]}").All)
        { Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _e1db = new CardDatabase(merged.Values);
    }

    [MtgTest]
    public static void Test_E1_BothOrders_ReplacementPauseInsideDestroyAll()
    {
        foreach (bool exileFirst in new[] { true, false })
        {
            var eng = GameEngine.NewGame(new NewGameOptions
            {
                PlayerCount = 2, Seed = 9610, Cards = E1Db(),
                Decklists = new List<List<string>> { Deck((Listener, 4), (LeaveWatch, 4), (Clearing, 6)), Deck((Ox, 5), (ExileMine, 4), (HandMine, 4)) },
            });
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.AdvanceRamping(eng, 13);
            Play(eng, 0, Listener); Play(eng, 0, LeaveWatch);
            int ox = Play(eng, 1, Ox); Play(eng, 1, ExileMine); Play(eng, 1, HandMine);
            TestHelpers.DrawUntilHas(eng, 0, Clearing, 1);
            TestHelpers.GoToMainFor(eng, 0);
            int mark = eng.Log.Count, life = Life(eng, 0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, Clearing));
                ReplacementOrderRequest? ror = null;
                for (int i = 0; i < 100 && ror == null; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is ReplacementOrderRequest r0) { ror = r0; break; }
                    if (eng.Pending is not PriorityActionRequest pr) throw new Exception($"stuck on {eng.Pending?.GetType().Name}");
                    Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
                }
                Assert.True(ror != null, "616.1: Bob chooses the order for his Ox");
                Assert.Equal(1, ror!.PlayerIndex, "the affected object's controller chooses (616.1)");
                var ids = ror.CandidateReplacementIds;
                int exileId = eng.State.ReplacementEffects.Single(e => e.SourceDefId == ExileMine).Id;
                var order = exileFirst ? ids.OrderBy(x => x == exileId ? 0 : 1).ToImmutableArray() : ids.OrderBy(x => x == exileId ? 1 : 0).ToImmutableArray();
                Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, 1, order)).Ok, "order accepted");
                Settle(eng);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(e => e.OldObjectId == ox);
            Assert.Equal(exileFirst ? Zone.Exile : Zone.Hand, mv.NewObject.Zone, "the first chosen replacement decides (616.1)");
            Assert.Equal(2, Watched(eng, mark, Listener), "dies: the Listener itself and the Leave Watcher; the Ox did not die, in both orders");
            Assert.Equal(1, Watched(eng, mark, LeaveWatch), "leaves: Bob's Ox left the battlefield, in both orders (looked back from a destroyed watcher)");
            Assert.Equal(life + 3, Life(eng, 0), "Alice gains 3 in both orders");
            Check(eng);
        }
    }

    // ------------------------------------------------------------------ loader rows
    private static string TrigCard(string id, string trigger, string ver = "0.9")
        => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,"
           + "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]}]}";

    [MtgTest]
    public static void Test_E1_Loader_WatcherShapesVersionsAndConstraints()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var rows = new (string Id, string Trigger, string Ver, bool Ok, string? Cause, string? Why)[]
        {
            ("w_ok", "{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"subtypes\":[\"Goblin\"],\"controller\":\"you\",\"other\":true,\"token\":false}}", "0.9", true, null, null),
            ("w_host", "{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"relation\":\"host\"}}", "0.9", true, null, null),
            ("w_oom", "{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]},\"oneOrMore\":true}", "0.9", true, null, null),
            ("w_v8ok", "{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}}", "0.8", true, null, null),
            ("w_tok8", "{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"token\":false}}", "0.8", false, RejectionCauses.Vocabulary, "selector field 'token' unknown"),
            ("w_oom8", "{\"on\":\"dies\",\"source\":{\"of\":\"permanent\"},\"oneOrMore\":true}", "0.8", false, RejectionCauses.Structure, "unknown field 'oneOrMore'"),
            ("w_any", "{\"on\":\"dies\",\"source\":{\"of\":\"any\"}}", "0.9", false, RejectionCauses.Constraint, "watcherEventSourceIsPermanent"),
            ("w_upk", "{\"on\":\"upkeep\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}}", "0.9", false, RejectionCauses.Constraint, "watcherSourceNeedsWatcherEvent"),
            ("w_att", "{\"on\":\"attacks\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}}", "0.9", false, RejectionCauses.Constraint, "selfScopedTriggerNeedsSelfSource"),
            ("w_selfoom", "{\"on\":\"dies\",\"source\":{\"self\":true},\"oneOrMore\":true}", "0.9", false, RejectionCauses.Constraint, "oneOrMoreNeedsWatcherSource"),
            ("w_state", "{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"state\":[\"tapped\"]}}", "0.9", false, RejectionCauses.Unimplemented, "has no engine shape yet"),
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
            if (r.Ok) Assert.True(d.Triggers!.Single().Source != null, $"{r.Id}: the watcher source reaches the runtime");
        }
        // Constraint ablations: each deleted constraint lets the tables accept a card the runtime can't honour.
        foreach (var (cid, rowId) in new[] { ("watcherEventSourceIsPermanent", "w_any"), ("watcherSourceNeedsWatcherEvent", "w_upk"), ("oneOrMoreNeedsWatcherSource", "w_selfoom") })
        {
            var row = rows.Single(x => x.Id == rowId);
            using var jd = JsonDocument.Parse(TrigCard(row.Id, row.Trigger));
            var card = jd.RootElement.GetProperty("cards")[0];
            Assert.False(V06Checker.Check(card, minor: 9).Supported, $"{cid}: live rejects {rowId}");
            var ab = V06Tables.Default with { Constraints = V06Tables.Default.Constraints.Where(c => c.Id != cid).ToArray() };
            Assert.True(V06Checker.Check(card, ab, minor: 9).Supported, $"ablation: {cid} deleted -> {rowId} accepted by the tables");
        }
    }

    // ------------------------------------------------------------------ ruling a079afb finding 1: the mover's derived controller
    private static CardDatabase? _stealDb;
    private static CardDatabase StealDb()
    {
        if (_stealDb != null) return _stealDb;
        var merged = ScenarioDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Load()) merged[d.Id] = d;
        string diesGain = "{\"id\":\"" + DiesGain + "\",\"oracleId\":\"" + DiesGain + "\",\"name\":\"Mournful Boar\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]}";
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.9\",\"cards\":[" + diesGain + "]}").All)
        { Assert.True(d.Supported, "setup: " + d.Id + " (" + d.UnsupportedReason + ")"); merged[d.Id] = d; }
        return _stealDb = new CardDatabase(merged.Values);
    }

    private const string DiesGain = "e1_dies_gain";

    /// <summary>Ruling b40c0c9: the stolen creature's OWN "when this dies" trigger goes to the thief (603.3a, derived controller).</summary>
    private static (int Thief, int Owner, int ThiefLife, int OwnerLife) StolenSelfDies(GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = Game(9625, Deck(("zorvax_tyrant", 6)), Deck((DiesGain, 6), (Strike, 6)), StealDb());
        int boar = Play(eng, 1, DiesGain);
        int ty = Play(eng, 0, "zorvax_tyrant");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ty, target: boar), "Alice steals Bob's boar");
        Settle(eng);
        Assert.True(EffectHooks.DerivedController(eng.State.Objects[boar], eng.State, eng.Cards) == 0 && eng.State.Objects[boar].ControllerIndex == 1, "derived Alice, stored Bob");
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count, a = Life(eng, 0), b = Life(eng, 1);
        Play(eng, 1, Strike, boar);
        var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == DiesGain).ToList();
        return (q.Count(e => e.Trigger.Controller == 0), q.Count(e => e.Trigger.Controller == 1), Life(eng, 0) - a, Life(eng, 1) - b);
    }

    [MtgTest]
    public static void Test_E2_T1_StolenCreaturesOwnDiesTrigger_GoesToThief()
    {
        var r = StolenSelfDies(GameEngine.WatcherAblation.None, out var eng);
        Assert.True(r.Thief == 1 && r.Owner == 0, $"603.3a: the thief controls its dies trigger (thief {r.Thief}, owner {r.Owner})");
        Assert.True(r.ThiefLife == 1 && r.OwnerLife == 0, $"the thief gains 1 ({r.ThiefLife}, {r.OwnerLife})");
        Check(eng);
        var a = StolenSelfDies(GameEngine.WatcherAblation.StoredSelfLeaveController, out var e2);
        Console.WriteLine($"  E2 ablation StoredSelfLeaveController: thief {a.Thief}, owner {a.Owner} (live 1, 0)");
        Assert.True(a.Thief == 0 && a.Owner == 1, "ablation (stored controller): the owner gets it");
        Check(e2);
    }

    private static (int Thief, int Owner) StolenDies(GameEngine.WatcherAblation ab, out GameEngine eng)
    {
        eng = Game(9620, Deck((Mourner, 4), ("zorvax_tyrant", 6)), Deck((Mourner, 4), (Piglet, 6), (Strike, 6)), StealDb());
        Play(eng, 0, Mourner);
        Play(eng, 1, Mourner);
        int pig = Play(eng, 1, Piglet);
        int ty = Play(eng, 0, "zorvax_tyrant");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ty, target: pig), "Alice: tyrant gains control of Bob's Piglet (layer 2, indefinite)");
        Settle(eng);
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[pig], eng.State, eng.Cards), "Alice controls the Piglet (derived)");
        Assert.Equal(1, eng.State.Objects[pig].ControllerIndex, "its stored controller is still Bob: the two differ in ordinary play");
        eng.TestWatcherAblation = ab;
        int mark = eng.Log.Count;
        Play(eng, 1, Strike, pig);
        Assert.False(eng.State.Battlefield.Contains(pig), "the stolen Piglet died");
        var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == Mourner).ToList();
        return (q.Count(e => e.Trigger.Controller == 0), q.Count(e => e.Trigger.Controller == 1));
    }

    [MtgTest]
    public static void Test_E1_T1_StolenCreatureDies_ThiefsWatcherTriggers()
    {
        var (thief, owner) = StolenDies(GameEngine.WatcherAblation.None, out var eng);
        Assert.Equal(1, thief, "603.10a/603.3a: the thief's 'another creature you control dies' triggers");
        Assert.Equal(0, owner, "the owner's watcher does not: just before the event the Piglet was the thief's");
        Check(eng);
        var (t2, o2) = StolenDies(GameEngine.WatcherAblation.StoredMoverController, out var e2);
        Console.WriteLine($"  E1 ablation StoredMoverController: thief {t2}, owner {o2} (live 1, 0)");
        Assert.True(t2 == 0 && o2 == 1, $"ablation (stored controller): the owner's watcher triggers instead, got thief {t2} owner {o2}");
        Check(e2);
    }

    // ------------------------------------------------------------------ own B2 bug: a stolen creature attacks for its controller
    [MtgTest]
    public static void Test_E2_StolenCreature_AttacksForItsController()
    {
        var eng = Game(9630, TestHelpers.Deck(("forest", 40), ("zorvax_tyrant", 6)), TestHelpers.Deck(("forest", 40), (Piglet, 8)), StealDb());
        int pig = Play(eng, 1, Piglet);
        int keep = Play(eng, 1, Piglet); // Bob keeps one, so he is asked to declare attackers
        int ty = Play(eng, 0, "zorvax_tyrant");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ty, target: pig), "Alice steals Bob's Piglet (indefinite)");
        Settle(eng);
        // Bob's turn: he no longer controls it (508.1a).
        var bobDar = TestHelpers.PassToDeclare(eng, 1);
        Assert.False(bobDar.LegalAttackers.Any(o => o.CreatureId == pig), "Bob can't attack with a creature Alice controls");
        Assert.True(bobDar.LegalAttackers.Any(o => o.CreatureId == keep), "control: his other Piglet can");
        Assert.True(eng.SubmitDecision(new DeclareAttackersResponse(bobDar.RequestId, 1, ImmutableArray<AttackAssignment>.Empty)).Ok, "Bob: no attack");
        TestHelpers.FinishCombat(eng);
        // Alice's next turn: controlled since her turn began (302.6), so it can attack for her.
        var dar = TestHelpers.PassToDeclare(eng, 0);
        Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == pig), "508.1a: Alice may attack with the creature she controls");
        int bob = Life(eng, 1);
        Assert.True(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(pig, 1)))).Ok, "declared");
        TestHelpers.FinishCombat(eng);
        Assert.Equal(bob - 2, Life(eng, 1), "the Piglet deals 2 to its owner");
        Check(eng);
    }
}
