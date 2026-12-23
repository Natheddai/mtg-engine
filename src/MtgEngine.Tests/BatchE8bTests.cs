using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>E8b (ruling ENGINE-2026-12-23-e8b): a word chosen as an effect resolves (part 1: Brave the Elements, Feat of Resistance, Orcrist).
/// The deck cards are the shape files data/shapes/e8b-*.json; every scenario ends with ValidateState and replay equality.</summary>
public static class BatchE8bTests
{
    internal const string V = DslVocabulary.Batch8bSince;
    private static readonly string[] ShapeFiles = { "brave-the-elements", "feat-of-resistance", "orcrist" };
    private static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e8b-" + f + ".json"));
    private static string Bear(string id, string color, string subtypes) => B1ProtectionTests.CreatureCard(id, 2, 2, "", color, "", subtypes);
    private static readonly string Sword = B1ProtectionTests.EquipmentCard("e8_sword", B1ProtectionTests.EquipAbility("{0}"));
    private static readonly string BlackSword = B1ProtectionTests.EquipmentCard("e8_blacksword", B1ProtectionTests.EquipAbility("{0}"), "B");
    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        foreach (var f in ShapeFiles) Add(Shape(f));
        // Orcrist's effect list on an entry trigger: the same shapes without a combat
        using var orc = System.Text.Json.JsonDocument.Parse(Shape("orcrist"));
        string list = orc.RootElement.GetProperty("cards")[0].GetProperty("abilities")[0].GetProperty("effects").GetRawText();
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", Bear("e8_white", "W", "\"Goblin\""), Bear("e8_red", "R", "\"Goblin\""), Sword, BlackSword,
            "{\"id\":\"e8_census\",\"oracleId\":\"e8_census\",\"name\":\"e8_census\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":" + list + "}]}") + "]}");
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, int players, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", players, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int One(GameEngine eng, string id, int p = 0) => B1ProtectionTests.One(eng, id, p);
    private static bool Prot(GameEngine eng, int id, string c) => EffectHooks.HasKeyword(O(eng, id), Keywords.ProtectionPrefix + c, eng.State, eng.Cards);
    private static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void Cast(GameEngine eng, string id, int? target = null) => TestHelpers.Cast(eng, 0, Hand(eng, id), target);
    private static int Hand(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h >= 0) return h;
        eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Hand);
        return TestHelpers.HandCardOf(eng, 0, id);
    }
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
    private static void Word(GameEngine eng, string kind, string word)
    {
        var q = Next<ChooseWordRequest>(eng) ?? throw new Exception("a word is asked");
        Assert.Equal((0, kind), (q.PlayerIndex, q.WordKind), "who is asked, and what (608.2d)");
        Assert.False(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, "nonsense")).Ok, "a word not offered is refused (I15)");
        Assert.True(ReferenceEquals(q, eng.Pending), "the question stays");
        Ok(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, word)));
    }
    /// <summary>800.4a (LeaveForced): three players, Brave the Elements waiting on its colour.</summary>
    internal static GameEngine LeaveSetupWord()
    {
        var eng = Setup(48201, 3, new[] { "e8_white" }, Array.Empty<string>(), "brave_the_elements");
        Cast(eng, "brave_the_elements");
        _ = Next<ChooseWordRequest>(eng) ?? throw new Exception("a word is asked");
        return eng;
    }

    /// <summary>105.4, 611.2c, 702.16a: only the white creatures you control as it resolves; one that turns white later doesn't get it
    /// (Brave the Elements 2009-10-01).</summary>
    [MtgTest]
    public static void Test_E8b_Brave_ColourChosenGroupLocked()
    {
        void Run(E8bAblation a)
        {
            var eng = Setup(48202, 2, new[] { "e8_white", "e8_red" }, new[] { "e8_white" }, "brave_the_elements");
            eng.TestE8bAblation = a;
            int w = One(eng, "e8_white"), r = One(eng, "e8_red"), theirs = One(eng, "e8_white", 1);
            Cast(eng, "brave_the_elements");
            Word(eng, "color", "R");
            _ = Next<ChooseWordRequest>(eng);
            Assert.True(Prot(eng, w, "R") && !Prot(eng, w, "W"), "the white creature has protection from red only");
            Assert.True(!Prot(eng, r, "R") && !Prot(eng, theirs, "R"), "not the red one, not an opponent's");
            Assert.True(eng.State.ContinuousEffects.Last().AffectedIds!.Value.SequenceEqual(new[] { w }), "the group is fixed (611.2c)");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.WordUnbound), "ablation: the chosen colour is not read");
    }

    /// <summary>608.2c, 122.1: the counter, then the colour, then protection on the same creature; a colourless
    /// Equipment stays (702.16d reads the colour), and a target gone asks nothing (608.2b).</summary>
    [MtgTest]
    public static void Test_E8b_Feat_CounterThenProtection_TargetGoneAsksNothing()
    {
        void Run(E8bAblation a)
        {
            var eng = Setup(48203, 2, new[] { "e8_red", "e8_sword" }, Array.Empty<string>(), "feat_of_resistance");
            eng.TestE8bAblation = a;
            int r = One(eng, "e8_red"), sword = One(eng, "e8_sword");
            B1ProtectionTests.Equip(eng, sword, r);
            Cast(eng, "feat_of_resistance", r);
            _ = Next<ChooseWordRequest>(eng);
            Assert.Equal(1, O(eng, r).PlusOneCounters, "the counter comes first (608.2c)");
            Word(eng, "color", "B");
            _ = Next<ChooseWordRequest>(eng);
            Assert.True(Prot(eng, r, "B"), "protection from black");
            Assert.Equal<int?>(r, O(eng, sword).AttachedTo?.Id, "a colourless Equipment stays (702.16d)");
            Finish(eng);
        }
        Run(E8bAblation.None);
        B1ProtectionTests.Fails(() => Run(E8bAblation.NoSpellListCounter), "ablation: the list's counter is not put");

        var gone = Setup(48204, 2, new[] { "e8_red" }, Array.Empty<string>(), "feat_of_resistance");
        int g = One(gone, "e8_red");
        Cast(gone, "feat_of_resistance", g);
        gone.TestMoveObject(g, Zone.Graveyard);
        Assert.True(Next<ChooseWordRequest>(gone) == null, "the target is gone: nothing happens, nothing is asked (608.2b)");
        Finish(gone);
    }

    /// <summary>702.16d, 704.5n: the colour of your own Equipment makes it fall off; it stays on the battlefield. Another colour leaves it on.
    /// (An Aura of the chosen colour goes to the graveyard, 704.5m: no Aura can load yet, EnchantmentTests P2, so nothing to test here.)</summary>
    [MtgTest]
    public static void Test_E8b_Feat_YourOwnEquipmentOfTheChosenColourFallsOff()
    {
        bool StaysOn(string color, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48206, 2, new[] { "e8_red", "e8_blacksword" }, Array.Empty<string>(), "feat_of_resistance");
            eng.TestE8bAblation = a;
            int r = One(eng, "e8_red"), sword = One(eng, "e8_blacksword");
            B1ProtectionTests.Equip(eng, sword, r);
            Assert.Equal<int?>(r, B1ProtectionTests.HostOf(eng, sword), "equipped");
            Cast(eng, "feat_of_resistance", r);
            Word(eng, "color", color);
            _ = Next<ChooseWordRequest>(eng);
            Assert.Equal(Zone.Battlefield, O(eng, sword).Zone, "the Equipment stays on the battlefield (704.5n)");
            bool on = B1ProtectionTests.HostOf(eng, sword) == r;
            Assert.Equal(!on, eng.Log.OfType<StateBasedActionsEvent>().Any(x => x.Actions.Any(y => y.Rule == "704.5n" && y.ObjectId == sword)), "by a state-based action");
            Finish(eng);
            return on;
        }
        Assert.False(StaysOn("B"), "black chosen: your black Equipment falls off");
        Assert.True(StaysOn("G"), "green chosen: it stays");
        B1ProtectionTests.Fails(() => Assert.False(StaysOn("B", E8bAblation.WordUnbound), "it stayed on"), "ablation: the chosen colour is not read");
    }

    /// <summary>510.2, 603.2, 608.2d: Orcrist itself, equipped, through real combat damage: a type is chosen as the trigger resolves, then one Treasure for
    /// each creature you control of it. Blocked, it deals no damage to a player: no trigger.</summary>
    [MtgTest]
    public static void Test_E8b_Orcrist_RealCombatDamage()
    {
        foreach (bool blocked in new[] { false, true })
        {
            var eng = Setup(48207, 2, new[] { "orcrist_goblin_cleaver", "e8_white", "e8_red", "e8_white" }, new[] { "e8_white" });
            int orc = One(eng, "orcrist_goblin_cleaver"), atk = One(eng, "e8_white");
            B1ProtectionTests.Equip(eng, orc, atk);
            var db = B1ProtectionTests.AttackAndGetBlockers(eng, atk);
            Assert.True(db != null, "blockers are asked");
            Ok(eng.SubmitDecision(new DeclareBlockersResponse(db!.RequestId, 1, blocked
                ? System.Collections.Immutable.ImmutableArray.Create(new BlockAssignment(One(eng, "e8_white", 1), atk)) : System.Collections.Immutable.ImmutableArray<BlockAssignment>.Empty)));
            for (int i = 0; i < 60 && eng.Pending is not ChooseWordRequest && eng.State.Step != TurnStep.Main2; i++)
                if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                else TestHelpers.AutoHandleNonPriority(eng);
            Assert.Equal(!blocked, eng.Pending is ChooseWordRequest, blocked ? "blocked: no damage to a player, no question" : "damage to a player: a type is asked");
            if (!blocked)
            {
                Assert.Equal(TurnStep.CombatDamage, eng.State.Step, "in the combat damage step");
                Word(eng, "creatureType", "Goblin");
                _ = Next<ChooseWordRequest>(eng);
            }
            Assert.Equal(blocked ? 0 : 3, eng.State.Battlefield.Count(x => O(eng, x).IsToken && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Treasure"), "three Goblins: three Treasures");
            Finish(eng);
        }
    }

    /// <summary>608.2d, 608.2h, 111.10a: one Treasure per creature you control of the chosen type; none for a type you don't have.</summary>
    [MtgTest]
    public static void Test_E8b_Orcrist_TreasurePerCreatureOfTheChosenType()
    {
        int Made(string type, E8bAblation a = E8bAblation.None)
        {
            var eng = Setup(48205, 2, new[] { "e8_white", "e8_red" }, new[] { "e8_white" }, "e8_census");
            eng.TestE8bAblation = a;
            Cast(eng, "e8_census");
            Word(eng, "creatureType", type);
            _ = Next<ChooseWordRequest>(eng);
            Finish(eng);
            return eng.State.Battlefield.Count(x => O(eng, x).IsToken && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Treasure");
        }
        Assert.Equal(2, Made("Goblin"), "two Goblins, not the opponent's");
        Assert.Equal(0, Made("Dwarf"), "no Dwarf: no Treasure");
        B1ProtectionTests.Fails(() => Assert.Equal(2, Made("Goblin", E8bAblation.WordUnbound), "x"), "ablation: the chosen type is not read");
    }

    /// <summary>The loader and the manifest oracle agree on every one-step mutation of the shape files; the loader never throws.</summary>
    [MtgTest]
    public static void Test_E8b_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "self", "each", "target", "permanent", "color", "creatureType", "choose", "protection", "flying", "W", "p1p1", "hone", "grantKeyword", "createToken" };
        void Compare(string card, string v, string what)
        {
            cells++;
            var o = oracle.Check(card, v);
            CardDefinition d;
            try { d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(); }
            catch (Exception ex) { bad.Add($"{what} at {v}: the loader throws {ex.GetType().Name}"); return; }
            if (d.Supported != o.Supported) bad.Add($"{d.Id} {what} at {v}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
        }
        foreach (var f in ShapeFiles)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(Shape(f));
            string card = doc.RootElement.GetProperty("cards")[0].GetRawText();
            foreach (var v in new[] { "0.35", "0.36", V }) Compare(card, v, "whole");
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words, everywhere: true))
                if (what != "$.abilities[1].keyword=protection" // an older gap, not an E8b shape: the oracle lets a protection keyword ability go without `from`
                    && !BatchE7aTests.OlderGaps.Any(g => what.Contains(g, StringComparison.Ordinal))) Compare(mutant, V, what);
        }
        Assert.True(cells > 200 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(12)));
    }
}
