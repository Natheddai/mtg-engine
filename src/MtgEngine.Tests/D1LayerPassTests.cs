using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>D1 Part B (walkthrough docs/walkthroughs/2026-11-19-d1-partB-rev-and-704-3.md, ruling 368d9d7): layers 2 and 4 by
/// 613.8a-c over the whole battlefield (`EffectHooks.LayerPass`). Results on the recorded A2 dependency logs (the ruled sets,
/// INT-2 for dep3 @3676), one live pin per approximation the walkthrough's models separate, and the memo pin. Live scenarios call
/// ValidateState and assert replay-from-log equality (Check).</summary>
public static class D1LayerPassTests
{
    private static string St(string node, string target, string extra)
        => "{\"kind\":\"static\",\"static\":\"" + node + "\",\"target\":\"" + target + "\",\"duration\":\"indefinite\"" + extra + "}";
    private static string Pup(string id, string ability)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],"
            + "\"subtypes\":[\"Test\"],\"power\":2,\"toughness\":2,\"abilities\":[" + ability + "]}";
    private static readonly string[] Pins =
    {
        Pup("d1_add_c", St("changeTypes", "eachCreature", ",\"addTypes\":[\"Creature\"]")),
        Pup("d1_forest", St("changeTypes", "eachCreature", ",\"addSubtypes\":[\"Forest\"]")),
        Pup("d1_rm_c", St("changeTypes", "eachCreature", ",\"removeTypes\":[\"Creature\"]")),
        Pup("d1_each_you", St("setController", "eachCreature", ",\"player\":\"you\"")),
        Pup("d1_each_opp", St("setController", "eachCreature", ",\"player\":\"opponent\"")),
        Pup("d1_mine_you", St("setController", "creaturesYouControl", ",\"player\":\"you\"")),
        Pup("d1_mine_opp", St("setController", "creaturesYouControl", ",\"player\":\"opponent\"")),
    };

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", Pins) + "]}").All)
        {
            Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")");
            merged[d.Id] = d;
        }
        return _db = new CardDatabase(merged.Values);
    }

    /// <summary>Live game: each player gets a grizzly, then the given statics enter in order (their timestamps are that order).</summary>
    private static (GameEngine eng, int g0, int g1) Game(ulong seed, params (int player, string id)[] statics)
    {
        List<string> Deck() => TestHelpers.Deck(new[] { ("forest", 24), ("grizzly", 4) }.Concat(Pins.Select((_, i) => (PinId(i), 2))).ToArray());
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = seed, Cards = Db(), Decklists = new List<List<string>> { Deck(), Deck() } });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int g0 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int g1 = TestHelpers.SetupCreature(eng, 1, "grizzly");
        foreach (var (p, id) in statics) TestHelpers.SetupCreature(eng, p, id);
        return (eng, g0, g1);
    }
    private static string PinId(int i) => System.Text.Json.JsonDocument.Parse(Pins[i]).RootElement.GetProperty("id").GetString()!;

    private static string Ids(IEnumerable<ContinuousEffectEntry> es) => string.Join(",", es.Select(e => e.Id));
    private static string Ts(GameEngine eng, int obj, int layer)
        => string.Join(",", EffectHooks.AppliedLayerEntries(eng.State.Objects[obj], layer, eng.State, eng.Cards).Select(e => e.SourceDefId));

    // ---- the recorded dependency logs (A2 gate inputs) --------------------------------------------------------------------

    private static readonly MethodInfo Recorded = typeof(A2OrderGateTests).GetMethod("RecordedDependencyLog", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static CardDatabase? _gdb;
    internal static CardDatabase GateDb()
    {
        if (_gdb != null) return _gdb;
        var cards = (string[])typeof(A2OrderGateTests).GetField("GateCards", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}").All) merged[d.Id] = d;
        return _gdb = new CardDatabase(merged.Values);
    }
    internal static GameState StateAt(string tag, int prefix)
    {
        var log = (List<GameEvent>)Recorded.Invoke(null, new object[] { tag })!;
        return GameEngine.RebuildFromLog(log.Take(prefix + 1).ToList());
    }

    [MtgTest]
    public static void Test_D1Layer_Dep0_RemoveFirst_NoForest()
    {
        foreach (int at in new[] { 2210, 2211, 2212 })
        {
            var s = StateAt("dep0", at); var o = s.Objects[160];
            Assert.Equal("ga_osub", o.DefinitionId, "setup: object #160 is ga_osub");
            Assert.Equal("2", Ids(EffectHooks.AppliedLayerEntries(o, 4, s, GateDb())), $"dep0 @{at}: only ga_rm applies (613.8a: ga_sub depends on ga_rm)");
            var (ty, sub) = EffectHooks.DerivedTypes(o, s, GateDb());
            Assert.Equal("", string.Join(",", ty), "types []");
            Assert.False(sub.Contains("Forest"), "no Forest");
        }
    }

    [MtgTest]
    public static void Test_D1Layer_DependencyLogs_RuledSets()
    {
        foreach (var (tag, at, obj, applied, ctl) in new[] { ("dep2", 3589, 155, "2,1", 0), ("dep3", 2479, 152, "1,2", 0), ("dep4", 2970, 171, "1,2", 1) })
        {
            var s = StateAt(tag, at); var o = s.Objects[obj];
            Assert.Equal(applied, Ids(EffectHooks.AppliedLayerEntries(o, 2, s, GateDb())), $"{tag} @{at} #{obj}: applied layer-2 entries");
            Assert.Equal(ctl, EffectHooks.DerivedController(o, s, GateDb()), $"{tag} @{at} #{obj}: controller");
        }
    }

    /// <summary>INT-2 (docs/cr/INTERPRETATIONS.md): a static's "you" is its source's running controller within layer 2.</summary>
    [MtgTest]
    public static void Test_D1Layer_Int2_Dep3At3676_SourceRunningController()
    {
        var s = StateAt("dep3", 3676); var o = s.Objects[152];
        Assert.Equal("1,3,2", Ids(EffectHooks.AppliedLayerEntries(o, 2, s, GateDb())), "E1 (ga_ce), then E3 (ga_co), then E2 (ga_cy)");
        Assert.Equal(1, EffectHooks.DerivedController(o, s, GateDb()), "P1 controls the grizzly (reading R)");
    }

    // ---- live pins: each fails under the approximation named (walkthrough §1.6) ------------------------------------------

    /// <summary>Structural reads/writes keys instead of running dependency: "gain Creature" and "lose Creature" would form a
    /// loop, timestamp order would apply the Forest effect while the grizzly is still a creature.</summary>
    [MtgTest]
    public static void Test_D1Layer_Pin_RunningDependency_NotStructuralKeys()
    {
        var (eng, g0, _) = Game(9601, (0, "d1_add_c"), (0, "d1_forest"), (0, "d1_rm_c"));
        Assert.Equal("d1_rm_c", Ts(eng, g0, 4), "only 'lose Creature' applies (the other two depend on it)");
        var (ty, sub) = EffectHooks.DerivedTypes(eng.State.Objects[g0], eng.State, eng.Cards);
        Assert.True(!ty.Contains("Creature") && !sub.Contains("Forest"), "not a creature, no Forest");
        Check(eng);
    }

    /// <summary>613.8b: only the loop members go in timestamp order. The two "lose Creature" entries depend on each other; the
    /// Forest effect waits on that loop (whole-set timestamp order would apply it first).</summary>
    [MtgTest]
    public static void Test_D1Layer_Pin_LoopMembersOnly_613_8b()
    {
        var (eng, g0, _) = Game(9602, (0, "d1_forest"), (0, "d1_rm_c"), (1, "d1_rm_c"));
        var applied = EffectHooks.AppliedLayerEntries(eng.State.Objects[g0], 4, eng.State, eng.Cards);
        Assert.Equal(1, applied.Count, "one 'lose Creature' (the earlier loop member) applies, then nothing else matches");
        Assert.Equal("d1_rm_c", applied[0].SourceDefId, "it is a 'lose Creature' entry");
        Assert.False(EffectHooks.DerivedTypes(eng.State.Objects[g0], eng.State, eng.Cards).subtypes.Contains("Forest"), "no Forest");
        Check(eng);
    }

    /// <summary>613.8a over the battlefield, not one object: P1's "creatures you control: opponent" depends on P0's "each
    /// creature: opponent" (it moves every creature into P1's control), so P0's entry applies first and P1's then gives
    /// everything to P0. Per object, P1's grizzly would see no dependency and end with P1.</summary>
    [MtgTest]
    public static void Test_D1Layer_Pin_BattlefieldWide_NotPerObject()
    {
        var (eng, g0, g1) = Game(9603, (1, "d1_mine_opp"), (0, "d1_each_opp"));
        Assert.Equal("d1_each_opp,d1_mine_opp", Ts(eng, g1, 2), "P0's entry first, then P1's (613.8a)");
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[g1], eng.State, eng.Cards), "P1's grizzly ends with P0");
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[g0], eng.State, eng.Cards), "P0's grizzly too");
        Check(eng);
    }

    /// <summary>613.8c, order-only pin (the models find no outcome difference with up to 4 entries; ruling 368d9d7 accepts an
    /// order pin): after the first "each creature: you" applies, "creatures you control: you" no longer depends on the second,
    /// so it applies before it by timestamp. Computing the order once would apply them as 1, 3, 2.</summary>
    [MtgTest]
    public static void Test_D1Layer_Pin_613_8c_Reevaluation_OrderOnlyPin()
    {
        var (eng, _, g1) = Game(9604, (0, "d1_each_you"), (0, "d1_mine_you"), (0, "d1_each_you"));
        var applied = EffectHooks.AppliedLayerEntries(eng.State.Objects[g1], 2, eng.State, eng.Cards);
        Assert.Equal("d1_each_you,d1_mine_you,d1_each_you", string.Join(",", applied.Select(e => e.SourceDefId)), "re-evaluated order 1, 2, 3");
        Assert.True(applied[0].Timestamp < applied[1].Timestamp && applied[1].Timestamp < applied[2].Timestamp, "timestamp order after re-evaluation");
        Check(eng);
    }

    /// <summary>Ruling 368d9d7 Q1 pin: the memo only affects speed. Every 13th prefix (with layer-2/4 entries) of the six recorded
    /// dependency logs: identical applied lists and derived values with the memo bypassed.</summary>
    [MtgTest]
    public static void Test_D1Layer_MemoBypassed_SameResults()
    {
        int states = 0;
        for (int k = 0; k < 6; k++)
        {
            var log = (List<GameEvent>)Recorded.Invoke(null, new object[] { "dep" + k })!;
            var s = GameEngine.RebuildFromLog(new[] { log[0] });
            int eligible = 0;
            for (int i = 1; i < log.Count; i++)
            {
                s = EventApplier.Apply(s, log[i]);
                if (!s.ContinuousEffects.Any(e => EffectHooks.LayerOf(e.Node) is 2 or 4) || eligible++ % 13 != 0) continue;
                states++;
                foreach (int id in s.Battlefield)
                {
                    var o = s.Objects[id];
                    string Read() => $"{EffectHooks.DerivedController(o, s, GateDb())}|{string.Join(",", EffectHooks.DerivedTypes(o, s, GateDb()).types)}|"
                        + $"{string.Join(",", EffectHooks.DerivedTypes(o, s, GateDb()).subtypes)}|{Ids(EffectHooks.AppliedLayerEntries(o, 2, s, GateDb()))}|{Ids(EffectHooks.AppliedLayerEntries(o, 4, s, GateDb()))}";
                    string memo = Read();
                    EffectHooks.BypassLayerMemo = true;
                    try { Assert.Equal(memo, Read(), $"dep{k}@{i} #{id}: memo and recomputation agree"); }
                    finally { EffectHooks.BypassLayerMemo = false; }
                }
            }
        }
        Assert.True(states > 0, "not vacuous");
        Console.WriteLine($"  D1 memo pin: {states} states, memo == recomputation");
    }
}
