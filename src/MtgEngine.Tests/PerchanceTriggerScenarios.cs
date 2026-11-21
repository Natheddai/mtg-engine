using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice E1 (ruling 4ff86d6): the 14 Perchance scenarios whose cards all load in engine 0.3.7, encoded as games (actions and
/// expected result from `triggered-abilities-01.txt`). Player 0 is Alice, player 1 Bob. Harness deviation, stated: the pool cards are
/// loaded with their mana costs made generic (same mana value), so forests pay for everything; no expected result depends on colour.
/// Life totals are checked as changes across the scenario's action. Every test ends with ValidateState + replay equality (Check).</summary>
public static partial class PerchanceTriggerTests
{
    // pool ids
    private const string Watcher = "pc_brasswhisker_watcher", Sipper = "pc_gloomcap_sipper", Warden = "pc_quillwick_warden",
        Drummer = "pc_snarlfang_drummer", Charm = "pc_goblinmask_charm", Ox = "pc_duskfield_ox", Burst = "pc_thistledown_burst",
        Mourner = "pc_vexhollow_mourner", Clearing = "pc_dustwind_clearing", Piglet = "pc_quillbelly_piglet", Strike = "pc_stonefall_strike",
        Mist = "pc_quietgravemist", Swarm = "pc_rotjaw_swarm", Listener = "pc_gravebell_listener", Goblin = "pc_pebbleback_goblin",
        Mimic = "pc_mirrorbelly_mimic";

    /// <summary>E1 fuzz pool: every supported watcher plus a token maker and a destroyAll (generic costs, as in ScenarioDb).</summary>
    public static readonly string[] FuzzIds = { Watcher, Sipper, Warden, Drummer, Mourner, Swarm, Listener, "pc_gloomcap_mourner", Burst, Clearing, Charm };
    public static IEnumerable<CardDefinition> FuzzLoad() // the pool's definitions plus the loader-registered extras (Burst's Soldier token)
    {
        var baseIds = TestHelpers.Cards().All.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ScenarioDb().All.Where(d => !baseIds.Contains(d.Id));
    }

    private static CardDatabase? _sdb;
    /// <summary>The base cards plus every pool card, each with its mana cost made generic (same mana value).</summary>
    internal static CardDatabase ScenarioDb()
    {
        if (_sdb != null) return _sdb;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var p in Pool().Values)
        {
            var doc = JsonNode.Parse(p.FileJson)!;
            var c = doc["cards"]![0]!;
            c["manaCost"] = Generic((string)c["manaCost"]!);
            foreach (var d in DslLoader.LoadFromJson(doc.ToJsonString()).All) merged[d.Id] = d;
        }
        return _sdb = new CardDatabase(merged.Values);
    }

    private static string Generic(string cost)
    {
        int mv = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(cost, @"\{([^}]+)\}"))
            mv += int.TryParse(m.Groups[1].Value, out int n) ? n : 1;
        return "{" + mv + "}";
    }

    private static GameEngine Game(ulong seed, List<string> alice, List<string> bob, CardDatabase? db = null)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = db ?? ScenarioDb(),
            Decklists = new List<List<string>> { alice, bob },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 13); // six lands each: Dustwind Clearing costs 6
        return eng;
    }

    private static List<string> Deck(params (string id, int n)[] cards) => TestHelpers.Deck(new[] { ("forest", 22) }.Concat(cards).ToArray());

    /// <summary>Cast a card (any kind) on the player's next main phase and resolve the stack; returns the new permanent, or -1.</summary>
    private static int Play(GameEngine eng, int p, string defId, int? target = null)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == p
            && e.Pending is PriorityActionRequest);
        TestHelpers.DrawUntilHas(eng, p, defId, 1);
        TestHelpers.GoToMainFor(eng, p);
        int c = TestHelpers.HandCardOf(eng, p, defId);
        if (c < 0) throw new Exception($"Play: {p} never drew {defId}.");
        var before = new HashSet<int>(eng.State.Battlefield);
        TestHelpers.PlayLandThenTapAll(eng, p);
        TestHelpers.Cast(eng, p, c, target);
        Settle(eng);
        return eng.State.Battlefield.FirstOrDefault(id => !before.Contains(id) && eng.State.Objects[id].DefinitionId == defId, -1);
    }

    /// <summary>Resolve the stack, including triggers queued by the last resolution (placed when a player would next receive priority).</summary>
    private static void Settle(GameEngine eng)
    {
        for (int i = 0; i < 20; i++)
        {
            TestHelpers.ResolveAll(eng);
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return;
            if (eng.State.Stack.IsEmpty)
                throw new Exception($"{eng.State.QueuedTriggers.Length} queued trigger(s) with an empty stack and {eng.Pending?.GetType().Name} pending");
        }
    }

    /// <summary>Watcher triggers queued since the log mark, by watcher definition.</summary>
    private static int Watched(GameEngine eng, int mark, string watcherDef)
        => eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(q => q.Trigger.DefinitionId == watcherDef && q.Trigger.TriggerName.Contains("(watcher"));
    private static int Resolved(GameEngine eng, int mark, string watcherDef)
        => eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == watcherDef);
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;

    /// <summary>Pass priority until a triggered ability is on top of the stack (the trigger has been put on the stack).</summary>
    private static void UntilTriggerOnStack(GameEngine eng)
    {
        for (int i = 0; i < 200; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (!eng.State.Stack.IsEmpty && eng.State.Stack[^1].Kind == StackItemKind.TriggeredAbility) return;
            if (eng.Pending is not PriorityActionRequest pr) throw new Exception($"stuck on {eng.Pending?.GetType().Name}");
            var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
            if (!r.Ok) throw new Exception("pass: " + r.Rejection?.Reason);
        }
        throw new Exception("no trigger reached the stack");
    }

    // ------------------------------------------------------------------ enters (603.6a, look forward)
    [MtgTest]
    public static void Test_Perchance_T01_Self_does_not_trigger_another()
    {
        var eng = Game(9501, Deck((Watcher, 8)), Deck((Piglet, 8)));
        int mark = eng.Log.Count, life = Life(eng, 0);
        Assert.True(Play(eng, 0, Watcher) >= 0, "Watcher entered");
        Assert.Equal(0, Watched(eng, mark, Watcher), "603.1: 'another creature' excludes the Watcher itself");
        Assert.Equal(life, Life(eng, 0), "Alice remains at her life total");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T02_Opponent_watcher_only_counts_opponents()
    {
        var eng = Game(9502, Deck((Sipper, 6), (Piglet, 6)), Deck((Piglet, 8)));
        Play(eng, 0, Sipper);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 1, Piglet);
        Assert.Equal(1, Watched(eng, mark, Sipper), "Bob's Piglet: Sipper triggers once");
        Assert.True(eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Single(q => q.Trigger.DefinitionId == Sipper).Trigger.Controller == 0,
            "603.3a: controlled by Alice");
        Assert.Equal(life + 1, Life(eng, 0), "Alice gains 1");
        int mark2 = eng.Log.Count;
        Play(eng, 0, Piglet);
        Assert.Equal(0, Watched(eng, mark2, Sipper), "a creature entering under Alice's control does not trigger it");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T03_Nontoken_excludes_tokens()
    {
        var eng = Game(9503, Deck((Warden, 6), (Burst, 6)), Deck((Piglet, 8)));
        Play(eng, 0, Warden);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 0, Burst);
        Assert.Equal(2, eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Count(t => t.Token.IsToken), "two Soldier tokens, flagged as tokens (111.1)");
        Assert.Equal(0, Watched(eng, mark, Warden), "tokens are not nontoken creatures (v0.9 token:false)");
        Assert.Equal(life, Life(eng, 0), "no life gained");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T04_Goblin_check_uses_battlefield_with_continuous_effect()
    {
        var eng = Game(9504, Deck((Drummer, 5), (Charm, 5), (Ox, 5)), Deck((Piglet, 8)));
        Play(eng, 0, Drummer);
        Play(eng, 0, Charm);
        int mark = eng.Log.Count, bob = Life(eng, 1);
        int ox = Play(eng, 0, Ox);
        Assert.True(EffectHooks.DerivedTypes(eng.State.Objects[ox], eng.State, eng.Cards).subtypes.Contains("Goblin"), "the Ox is a Goblin on the battlefield (layer 4)");
        Assert.Equal(1, Watched(eng, mark, Drummer), "603.10: the entering object as it exists on the battlefield is a Goblin");
        Assert.Equal(bob - 1, Life(eng, 1), "Drummer deals 1 damage to Bob");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T07_Token_pair_triggers_twice()
    {
        var eng = Game(9507, Deck((Watcher, 6), (Burst, 6)), Deck((Piglet, 8)));
        Play(eng, 0, Watcher);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 0, Burst);
        Assert.Equal(2, Watched(eng, mark, Watcher), "603.2: one trigger per token entering together");
        Assert.Equal(2, Resolved(eng, mark, Watcher), "both put on the stack (Alice orders them, 603.3b)");
        Assert.Equal(life + 2, Life(eng, 0), "Alice gains 2");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T40_Copy_enters_as_what_it_copies()
    {
        foreach (bool goblin in new[] { true, false })
        {
            var eng = Game(goblin ? 9540UL : 9541UL, Deck((Drummer, 4), (Goblin, 4), (Piglet, 4), (Mimic, 5)), Deck((Ox, 8)));
            Play(eng, 0, Drummer);
            int model = Play(eng, 0, goblin ? Goblin : Piglet);
            int mark = eng.Log.Count, bob = Life(eng, 1);
            int copy = Play(eng, 0, Mimic, model);
            Assert.True(copy >= 0, "Mimic entered");
            Assert.Equal(goblin ? 1 : 0, Watched(eng, mark, Drummer), goblin ? "707.2: the copy enters as a Goblin" : "a copy of a non-Goblin doesn't trigger");
            Assert.Equal(goblin ? bob - 1 : bob, Life(eng, 1), "Bob's life");
            Check(eng);
        }
    }

    // ------------------------------------------------------------------ dies (603.10a, look back)
    [MtgTest]
    public static void Test_Perchance_T09_Dying_source_still_sees_others_dying_with_it()
    {
        var eng = Game(9509, Deck((Mourner, 4), (Ox, 6)), Deck((Clearing, 8)));
        int m = Play(eng, 0, Mourner);
        Play(eng, 0, Ox); Play(eng, 0, Ox);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 1, Clearing);
        Assert.False(eng.State.Battlefield.Contains(m), "Mourner was destroyed too");
        Assert.Equal(2, Watched(eng, mark, Mourner), "603.10a: one trigger per Ox, none for itself ('another')");
        Assert.Equal(life + 2, Life(eng, 0), "Alice gains 2");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T10_Look_back_checks_who_controlled_just_before()
    {
        var eng = Game(9510, Deck((Mourner, 8)), Deck((Piglet, 4), (Strike, 6)));
        Play(eng, 0, Mourner);
        int pig = Play(eng, 1, Piglet);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 1, Strike, pig);
        Assert.False(eng.State.Battlefield.Contains(pig), "Piglet died");
        Assert.Equal(0, Watched(eng, mark, Mourner), "just before the event, Bob controlled the Piglet");
        Assert.Equal(life, Life(eng, 0), "no life gain");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T11_Exiled_instead_never_dies()
    {
        var eng = Game(9511, Deck((Mourner, 4), (Ox, 4), (Mist, 4)), Deck((Strike, 8)));
        Play(eng, 0, Mourner);
        int ox = Play(eng, 0, Ox);
        Play(eng, 0, Mist);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 1, Strike, ox);
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(e => e.OldObjectId == ox);
        Assert.Equal(Zone.Exile, mv.NewObject.Zone, "Quietgravemist exiles it instead");
        Assert.Equal(0, Watched(eng, mark, Mourner), "700.4: it never died");
        Assert.Equal(life, Life(eng, 0), "no life gain");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T23_Combat_deaths_wait_for_state_actions()
    {
        var eng = Game(9523, Deck((Mourner, 4), (Piglet, 6)), Deck((Ox, 8)));
        Play(eng, 0, Mourner);
        int pig = Play(eng, 0, Piglet);
        int ox = Play(eng, 1, Ox);
        var dar = TestHelpers.SetupAttack(eng, 0);
        Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == pig), "Piglet can attack");
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(pig, 1))));
        Assert.True(r.Ok, "declare: " + r.Rejection?.Reason);
        int mark = eng.Log.Count, life = Life(eng, 0);
        TestHelpers.FinishCombat(eng, br => ImmutableArray.Create(new BlockAssignment(ox, pig)));
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(pig), "Piglet died to combat damage (704.5g via the SBA batch)");
        var sba = eng.Log.Skip(mark).OfType<StateBasedActionsEvent>().First(e => e.Actions.Any(a => a.ObjectId == pig));
        var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Single(e => e.Trigger.DefinitionId == Mourner);
        Assert.True(q.Seq > sba.Seq, "603.3/704.3: the trigger is queued after the state-based actions");
        Assert.Equal(0, q.Trigger.Controller, "controlled by Alice");
        Assert.Equal(life + 1, Life(eng, 0), "Alice gains 1");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T29_One_or_more_dies_once_for_simultaneous()
    {
        var eng = Game(9529, Deck((Swarm, 4), (Piglet, 6)), Deck((Clearing, 8)));
        Play(eng, 0, Swarm);
        Play(eng, 0, Piglet); Play(eng, 0, Piglet);
        int mark = eng.Log.Count, bob = Life(eng, 1);
        Play(eng, 1, Clearing);
        Assert.Equal(1, Watched(eng, mark, Swarm), "603.2c (INT-4): one destroyAll is one event: once for the group");
        Assert.Equal(bob - 1, Life(eng, 1), "Bob loses 1, not 2 or 3");
        Check(eng);
    }

    [MtgTest]
    public static void Test_Perchance_T30_A_creature_dies_once_per_creature()
    {
        var eng = Game(9530, Deck((Listener, 4), (Piglet, 6)), Deck((Clearing, 8)));
        Play(eng, 0, Listener);
        Play(eng, 0, Piglet); Play(eng, 0, Piglet);
        int mark = eng.Log.Count, life = Life(eng, 0);
        Play(eng, 1, Clearing);
        Assert.Equal(3, Watched(eng, mark, Listener), "603.2 + 603.10a: once per Piglet and once for itself");
        Assert.Equal(life + 3, Life(eng, 0), "Alice gains 3");
        Check(eng);
    }

    // ------------------------------------------------------------------ 113.7a: the ability exists independently of its source
    [MtgTest]
    public static void Test_Perchance_T14_Source_removed_before_resolution_still_resolves()
        => RespondWithStrike(9514, killWatcher: true);

    [MtgTest]
    public static void Test_Perchance_T39_Enter_then_leave_still_resolves()
        => RespondWithStrike(9539, killWatcher: false);

    private static void RespondWithStrike(ulong seed, bool killWatcher)
    {
        var eng = Game(seed, Deck((Watcher, 4), (Piglet, 6)), Deck((Strike, 10)));
        int w = Play(eng, 0, Watcher);
        TestHelpers.DrawUntilHas(eng, 1, Strike, 1);
        TestHelpers.DrawUntilHas(eng, 0, Piglet, 1);
        TestHelpers.GoToMainFor(eng, 0);
        int mark = eng.Log.Count, life = Life(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, Piglet));
        UntilTriggerOnStack(eng);
        int pig = eng.State.Battlefield.Single(id => eng.State.Objects[id].DefinitionId == Piglet && eng.State.Objects[id].ControllerIndex == 0);
        Assert.Equal(Watcher, eng.State.Stack[^1].DefinitionId, "the Watcher's trigger is on the stack");
        // Alice passes; Bob responds.
        var pa = (PriorityActionRequest)eng.Pending!;
        Assert.Equal(0, pa.PlayerIndex, "Alice holds priority with the trigger on the stack");
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pa.RequestId, 0, PriorityActionType.Pass)).Ok, "Alice passes");
        int strike = TestHelpers.HandCardOf(eng, 1, Strike);
        Assert.True(strike >= 0, "Bob holds Stonefall Strike");
        TestHelpers.TapAllLands(eng, 1);
        TestHelpers.Cast(eng, 1, strike, killWatcher ? w : pig);
        Settle(eng);
        Assert.False(eng.State.Battlefield.Contains(killWatcher ? w : pig), killWatcher ? "the Watcher left" : "the Piglet left");
        Assert.Equal(1, Resolved(eng, mark, Watcher), "one trigger");
        Assert.Equal(life + 1, Life(eng, 0), "113.7a: it resolves anyway; Alice gains 1");
        Check(eng);
    }
}
