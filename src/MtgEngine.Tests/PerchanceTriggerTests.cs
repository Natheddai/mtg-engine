using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Ruling d6bfe2f §3 + addendum fixture-v2: the 40 Perchance trigger scenarios (`tests/scenarios/perchance/triggered-abilities-01.txt`,
/// committed verbatim) as tests. Every bracketed card is written as a v0.8 single-card file in `triggered-abilities-01.cards.jsonl`, from its
/// scenario text (the test checks name, type line, cost and text against the scenario file). A card that does not load is asserted by its
/// loader verdict (the pinned table below), so the suite doubles as a trigger coverage probe. In engine 0.3.4 every scenario's subject
/// card is unsupported (most by `selfScopedTriggerNeedsSelfSource`: enters/dies triggers must be self-sourced), so no expected result is
/// reachable yet and none disagrees. Each test then plays the subject card's rejected cast in a game (I9: casting an unsupported card
/// returns a rejection and logs nothing) and calls ValidateState + replay-from-log equality (Check). When a subject starts to load, its
/// test fails on the pinned verdict: encode that scenario's actions then.</summary>
public static class PerchanceTriggerTests
{
    public const string ScenarioPath = "tests/scenarios/perchance/triggered-abilities-01.txt";
    public const string PoolPath = "tests/scenarios/perchance/triggered-abilities-01.cards.jsonl";

    /// <summary>Loader verdict per card name in engine 0.3.6 (supported, cause, reason). Changing a verdict is a reviewed change
    /// (0.3.5 AE changed four: Bonepit Altar, Copper Token, Copperpin Assembler, Shatterglass Spray; 0.3.6 T1 changed three: Goblinmask Charm, Quietgravemist, Mindloop Circlet).</summary>
    private static readonly Dictionary<string, (bool Supported, string? Cause, string? Reason)> Pinned = new()
    {
        ["Bonepit Altar"] = (false, RejectionCauses.Constraint, "cost 'sacrifice' selector must be {self:true} (objectScope)"), // 0.3.5 AE: was type 'Artifact' unknown
        ["Brasswhisker Watcher"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Broodcaller Warden"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Broodcount Spider"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Copper Token"] = (true, null, null), // 0.3.5 AE: a vanilla single-type artifact loads (was type 'Artifact' unknown)
        ["Copperpin Assembler"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"), // 0.3.5 AE: was type 'Artifact' unknown
        ["Copperpin Chronicler"] = (false, RejectionCauses.Vocabulary, "effect node 'discard' unknown"),
        ["Culling Rebirth"] = (false, RejectionCauses.Constraint, "spell takes at most 1 effects"),
        ["Duskfield Ox"] = (true, null, null),
        ["Dustwind Clearing"] = (true, null, null),
        ["Flickerwisp Toss"] = (true, null, null),
        ["Gloomcap Mourner"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Gloomcap Sipper"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Goblinmask Charm"] = (true, null, null), // 0.3.6 T1: a plain Enchantment loads (was Vocabulary: type 'Enchantment' unknown)
        ["Gravebell Listener"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Gravebloom Return"] = (false, RejectionCauses.Constraint, "constraint targetModeNotOnCard"),
        ["Mindloop Circlet"] = (false, RejectionCauses.Unimplemented, "enchantment subtype 'Aura' not implemented"), // 0.3.6 T1: Aura is rejected by name (parked)
        ["Mirrorbelly Mimic"] = (true, null, null),
        ["Murkveil Conjuring"] = (false, RejectionCauses.Structure, "unknown field 'faceDown'"),
        ["Pebbleback Goblin"] = (true, null, null),
        ["Quietgravemist"] = (true, null, null), // 0.3.6 T1: a plain Enchantment loads
        ["Quillbelly Piglet"] = (true, null, null),
        ["Quillwick Warden"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Rotjaw Swarm"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Shatterglass Spray"] = (false, RejectionCauses.Unimplemented, "selector 'target' has no engine shape yet"), // 0.3.5 AE: was selector 'types' value 'Artifact' unknown
        ["Shriveling Mist"] = (false, RejectionCauses.Slot, "effect node 'pump' not legal in a spell"),
        ["Snarlfang Drummer"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Sparkspine Archer"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Starveling Sprite"] = (true, null, null),
        ["Stonefall Strike"] = (true, null, null),
        ["Stoneshape Druid"] = (false, RejectionCauses.Vocabulary, "effect node 'becomeCreature' unknown"),
        ["Sweetberry Forager"] = (false, RejectionCauses.Structure, "unknown field 'optional'"),
        ["Thistledown Burst"] = (true, null, null),
        ["Twinbolt Shaman"] = (false, RejectionCauses.Unimplemented, "selector 'target' has no engine shape yet"),
        ["Vexhollow Mourner"] = (false, RejectionCauses.Constraint, "constraint selfScopedTriggerNeedsSelfSource"),
        ["Warhorn Bard"] = (false, RejectionCauses.Slot, "effect node 'pump' not legal in a triggered"),
        ["Widefield Rebirth"] = (false, RejectionCauses.Constraint, "constraint targetModeNotOnCard"),
        ["Widefield Resurgence"] = (false, RejectionCauses.Constraint, "constraint targetModeNotOnCard"),
    };

    private sealed record ScenarioCard(string Name, string TypeLine, string Cost, string Text);
    private sealed record Scenario(string Id, string Title, string Setup, string Action, string Expected, string Cr, List<ScenarioCard> Cards);
    private sealed record PoolCard(string Id, string Name, string TypeLine, string Cost, string Text, string FileJson);

    private static readonly Regex Bracket = new(@"\[([^:\]]+): ([^\]]*)\]", RegexOptions.Compiled);

    private static List<Scenario>? _scen;
    private static List<Scenario> Scenarios()
    {
        if (_scen != null) return _scen;
        var list = new List<Scenario>();
        foreach (var line in File.ReadAllLines(V06GridTests.RepoFile(ScenarioPath)).Where(l => l.Length > 0))
        {
            var f = line.Split(" | ");
            Assert.Equal(7, f.Length, "id | batch | title | setup | action | expected | CR: " + line[..Math.Min(40, line.Length)]);
            var cards = new List<ScenarioCard>();
            foreach (System.Text.RegularExpressions.Match m in Bracket.Matches(f[3] + " " + f[4]))
            {
                string inner = m.Groups[2].Value;
                int q = inner.IndexOf('"');
                var head = inner[..q].TrimEnd(' ', ',').Split(", ");
                cards.Add(new ScenarioCard(m.Groups[1].Value.Trim(), head[0], head[1], inner[(q + 1)..inner.LastIndexOf('"')]));
            }
            list.Add(new Scenario(f[0], f[2], f[3], f[4], f[5], f[6], cards));
        }
        return _scen = list;
    }

    private static Dictionary<string, PoolCard>? _pool;
    private static Dictionary<string, PoolCard> Pool()
    {
        if (_pool != null) return _pool;
        var d = new Dictionary<string, PoolCard>();
        foreach (var line in File.ReadAllLines(V06GridTests.RepoFile(PoolPath)).Where(l => l.Length > 0))
        {
            var c = JsonNode.Parse(line)!["cards"]![0]!;
            var types = string.Join(" ", c["types"]!.AsArray().Select(x => (string)x!));
            var subs = c["subtypes"]!.AsArray().Select(x => (string)x!).ToList();
            var p = new PoolCard((string)c["id"]!, (string)c["name"]!, subs.Count == 0 ? types : types + " — " + string.Join(" ", subs), (string)c["manaCost"]!, (string)c["text"]!, line);
            Assert.True(d.TryAdd(p.Name, p), "one pool card per name: " + p.Name);
        }
        return _pool = d;
    }

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var p in Pool().Values) foreach (var d in DslLoader.LoadFromJson(p.FileJson).All) merged[d.Id] = d;
        return _db = new CardDatabase(merged.Values);
    }

    private static void Probe(string id, string subject)
    {
        var s = Scenarios().Single(x => x.Id == id);
        var pool = Pool();
        Assert.True(s.Cards.Any(c => c.Name == subject), $"{id}: the subject {subject} is a card of the scenario");
        foreach (var c in s.Cards)
        {
            Assert.True(pool.TryGetValue(c.Name, out var p), $"{id}: {c.Name} is in the pool");
            Assert.Equal(c.TypeLine, p!.TypeLine, $"{id}: {c.Name} type line as written in the scenario");
            Assert.Equal(c.Cost, p.Cost, $"{id}: {c.Name} cost as written");
            Assert.Equal(c.Text, p.Text, $"{id}: {c.Name} text as written");
            var live = RandomOracleCrossCheck.LoaderVerdict(p.FileJson);
            var pin = Pinned[c.Name];
            Assert.True(live.Supported == pin.Supported && live.Cause == pin.Cause && (pin.Supported || live.Reason == pin.Reason),
                $"{id}: {c.Name} loader verdict {live.Supported}/{live.Cause}/{live.Reason}, pinned {pin.Supported}/{pin.Cause}/{pin.Reason}");
        }
        var sv = Pinned[subject];
        Assert.False(sv.Supported, $"{id}: {subject} loads now; encode the scenario's actions and expected result (d6bfe2f §3)");

        // I9/I15: the subject's cast is rejected with the loader's reason and logs nothing. ValidateState + replay on the game.
        var pc = pool[subject];
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = 9400UL + ulong.Parse(id[1..]), Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(("forest", 20), (pc.Id, 20)), TestHelpers.Deck(("forest", 40)) },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, pc.Id);
        TestHelpers.GoToMainFor(eng, 0);
        var pr = Prio(eng, 0);
        int hand = TestHelpers.HandCardOf(eng, 0, pc.Id), at = eng.Log.Count;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hand));
        Assert.False(r.Ok, $"{id}: casting {subject} is rejected");
        Assert.Equal($"{subject} is not supported by engine {EngineVersion.Current}: {sv.Reason}.", r.Rejection?.Reason, $"{id}: the rejection names the construct (I9)");
        Assert.Equal(at, eng.Log.Count, $"{id}: a rejected cast logs nothing (I15)");
        Assert.True(eng.State.Players[0].Hand.Contains(hand), $"{id}: the card stays in hand");
        Check(eng);
    }

    /// <summary>The scenario file and the pool agree: 40 lines T01..T40, every bracketed card in the pool with one text, every pool card used,
    /// and one test per scenario id.</summary>
    [MtgTest]
    public static void Test_Perchance_FileAndPoolParity()
    {
        var sc = Scenarios();
        Assert.Equal(40, sc.Count, "40 scenarios");
        for (int i = 0; i < 40; i++) Assert.Equal($"T{i + 1:00}", sc[i].Id, "ids in order");
        var texts = new Dictionary<string, ScenarioCard>();
        foreach (var c in sc.SelectMany(x => x.Cards))
            if (texts.TryGetValue(c.Name, out var prev)) Assert.True(prev == c, $"{c.Name}: one type line, cost and text across the file");
            else texts[c.Name] = c;
        Assert.True(texts.Keys.ToHashSet().SetEquals(Pool().Keys), "pool = the set of bracketed cards: extra " + string.Join(", ", Pool().Keys.Except(texts.Keys)) + "; missing " + string.Join(", ", texts.Keys.Except(Pool().Keys)));
        Assert.True(Pinned.Keys.ToHashSet().SetEquals(Pool().Keys), "a pinned verdict per pool card");
        var tests = typeof(PerchanceTriggerTests).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.GetCustomAttribute<MtgTestAttribute>() != null).Select(m => m.Name).ToList();
        foreach (var x in sc) Assert.Equal(1, tests.Count(n => n.StartsWith($"Test_Perchance_{x.Id}_")), $"one test for {x.Id}");
        int loads = Pinned.Values.Count(v => v.Supported);
        Console.WriteLine($"  perchance triggers: 40 scenarios, {Pool().Count} cards ({loads} load, {Pool().Count - loads} rejected); every subject rejected: "
            + string.Join(", ", Pinned.Where(p => !p.Value.Supported).GroupBy(p => p.Value.Cause).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
    }

    [MtgTest] public static void Test_Perchance_T01_Self_does_not_trigger_another() => Probe("T01", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T02_Opponent_watcher_only_counts_opponents() => Probe("T02", "Gloomcap Sipper");
    [MtgTest] public static void Test_Perchance_T03_Nontoken_excludes_tokens() => Probe("T03", "Quillwick Warden");
    [MtgTest] public static void Test_Perchance_T04_Goblin_check_uses_battlefield_with_continuous_effect() => Probe("T04", "Snarlfang Drummer");
    [MtgTest] public static void Test_Perchance_T05_Two_entering_Watchers_see_each_other() => Probe("T05", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T06_Stationary_watcher_sees_two_simultaneous_entrants() => Probe("T06", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T07_Token_pair_triggers_twice() => Probe("T07", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T08_Two_Goblins_entering_together_trigger_twice() => Probe("T08", "Snarlfang Drummer");
    [MtgTest] public static void Test_Perchance_T09_Dying_source_still_sees_others_dying_with_it() => Probe("T09", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T10_Look_back_checks_who_controlled_just_before() => Probe("T10", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T11_Exiled_instead_never_dies() => Probe("T11", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T12_Animated_land_dying_counts_as_creature_dying() => Probe("T12", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T13_Steal_after_trigger_does_not_steal_ability() => Probe("T13", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T14_Source_removed_before_resolution_still_resolves() => Probe("T14", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T15_Steal_before_event_gives_trigger_to_new_controller() => Probe("T15", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T16_Stolen_death_watcher_triggers_for_thief() => Probe("T16", "Gloomcap Mourner");
    [MtgTest] public static void Test_Perchance_T17_Two_of_your_triggers_you_order() => Probe("T17", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T18_APNAP_active_first_on_stack_resolves_last() => Probe("T18", "Gravebell Listener");
    [MtgTest] public static void Test_Perchance_T19_Four_player_APNAP_order() => Probe("T19", "Gravebell Listener");
    [MtgTest] public static void Test_Perchance_T20_Order_changes_whether_token_gets_buff() => Probe("T20", "Broodcaller Warden");
    [MtgTest] public static void Test_Perchance_T21_Triggers_wait_for_spell_to_finish() => Probe("T21", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T22_Deaths_to_state_actions_trigger_after_check() => Probe("T22", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T23_Combat_deaths_wait_for_state_actions() => Probe("T23", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T24_Spell_causing_death_and_entry_waits_together() => Probe("T24", "Vexhollow Mourner");
    [MtgTest] public static void Test_Perchance_T25_Intervening_if_false_at_event_never_triggers() => Probe("T25", "Copperpin Assembler");
    [MtgTest] public static void Test_Perchance_T26_True_at_trigger_false_on_resolution_does_nothing() => Probe("T26", "Copperpin Assembler");
    [MtgTest] public static void Test_Perchance_T27_True_both_times_resolves() => Probe("T27", "Copperpin Assembler");
    [MtgTest] public static void Test_Perchance_T28_Separate_events_checked_separately() => Probe("T28", "Copperpin Assembler");
    [MtgTest] public static void Test_Perchance_T29_One_or_more_dies_once_for_simultaneous() => Probe("T29", "Rotjaw Swarm");
    [MtgTest] public static void Test_Perchance_T30_A_creature_dies_once_per_creature() => Probe("T30", "Gravebell Listener");
    [MtgTest] public static void Test_Perchance_T31_Counting_how_many_entered() => Probe("T31", "Broodcount Spider");
    [MtgTest] public static void Test_Perchance_T32_Same_one_or_more_in_separate_events_triggers_twice() => Probe("T32", "Rotjaw Swarm");
    [MtgTest] public static void Test_Perchance_T33_No_legal_target_removed_without_resolving() => Probe("T33", "Sparkspine Archer");
    [MtgTest] public static void Test_Perchance_T34_You_may_chosen_on_resolution() => Probe("T34", "Sweetberry Forager");
    [MtgTest] public static void Test_Perchance_T35_Multi_target_partial_still_resolves() => Probe("T35", "Twinbolt Shaman");
    [MtgTest] public static void Test_Perchance_T36_Single_illegal_target_fizzles() => Probe("T36", "Sparkspine Archer");
    [MtgTest] public static void Test_Perchance_T37_Entering_source_still_sees_simultaneous_others() => Probe("T37", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T38_Face_down_Goblin_has_no_subtype() => Probe("T38", "Snarlfang Drummer");
    [MtgTest] public static void Test_Perchance_T39_Enter_then_leave_still_resolves() => Probe("T39", "Brasswhisker Watcher");
    [MtgTest] public static void Test_Perchance_T40_Copy_enters_as_what_it_copies() => Probe("T40", "Snarlfang Drummer");
}
