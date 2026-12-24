using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>E8a (ruling ENGINE-2026-12-23-e8a-storied-statics).</summary>
public static partial class BatchE8aTests
{
    // Row 8, engine half (305.2, 305.2a-b): the count alone; the card, offer list and replay tests come with the `additionalLand` effect node.
    private static void LandCounts()
    {
        var eng = CostModifierTests.SetupWith(BatchE7aTests.Db(), "plateau", 2, 81, new[] { (0, Array.Empty<string>()), (1, Array.Empty<string>()) }, Array.Empty<(int, string)>(), Array.Empty<string>());
        int me = eng.State.ActivePlayer;
        var s = EventApplier.Apply(eng.State, new LandPlayedEvent(0, me, 0));
        GameState Do(GameState g, GameEvent e) => EventApplier.Apply(g, e);
        bool Left(GameState g, int p) => GameEngine.HasLandPlayLeft(g.Players[p]);
        s = Do(s, new LandPlayedEvent(0, me, 1));
        Assert.False(Left(s, me), "one land is the normal limit");
        s = Do(s, new AdditionalLandEvent(0, me, 1, 0)); s = Do(s, new AdditionalLandEvent(0, me, 1, 0));
        Assert.True(Left(s, me), "a second land after Explore");
        Assert.Equal(0, s.Players[1 - me].ExtraLandsThisTurn, "the opponent gets nothing");
        s = Do(s, new LandPlayedEvent(0, me, 2)); Assert.True(Left(s, me), "two Explores: a third land");
        s = Do(s, new LandPlayedEvent(0, me, 3)); Assert.False(Left(s, me), "no fourth land");
    }
    [MtgTest] public static void Test_E8a_Row8_ExtraLandsAddUp() => LandCounts();
    [MtgTest] public static void Test_E8a_Row8_Ablation()
    {
        GameEngine.TestNoExtraLands = true;
        try { B1ProtectionTests.Fails(LandCounts, "extra lands ignored"); } finally { GameEngine.TestNoExtraLands = false; }
    }

    // ------------------------------------------------------------------ row 8, the card (Explore; rulings 2017-03-14)
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string LandThenDraw = "{\"node\":\"additionalLand\",\"count\":1,\"target\":" + You + "},{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
    private static string ShapeFile(string n) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e8a-" + n + ".json"));
    private static string Spell(string id, string effects, string type = "Sorcery", string targets = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[\"" + type + "\"],\"spell\":{" + targets + "\"effects\":[" + effects + "]}}";
    private static CardDefinition Load(string card, string v) => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(x => !x.Id.Contains("::", StringComparison.Ordinal));

    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = BatchE7aTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<CardDefinition> ds) { foreach (var d in ds) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        foreach (var n in Shapes)
            Add(DslLoader.LoadFromJson(System.Text.RegularExpressions.Regex.Replace(ShapeFile(n), "\"(manaCost)\": *\"\\{[^\"]*\\}\"", "\"$1\":\"{0}\"")).All);
        Add(Extra.Select(c => Load(c, "0.38")));
        Add(new[] { Load(Spell("e8_flash", LandThenDraw, "Instant"), "0.38") });
        return _db = new CardDatabase(all.Values);
    }
    /// <summary>Player 0's main phase, stack empty, no land played yet this turn, with the lands and spells asked for in hand.</summary>
    private static GameEngine Fresh(ulong seed, int lands, params string[] spells)
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, Array.Empty<string>()), (1, Array.Empty<string>()) }, Array.Empty<(int, string)>(), spells.Distinct().ToArray());
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && e.State.Players[0].LandsPlayedThisTurn == 0
            && Count(e, "plateau") >= lands && spells.GroupBy(x => x).All(g => Count(e, g.Key) >= g.Count()));
        return eng;
    }
    private static int Count(GameEngine e, string id) => e.State.Players[0].Hand.Count(h => e.State.Objects[h].DefinitionId == id);
    private static bool Offered(GameEngine e) => ((PriorityActionRequest)e.Pending!).Available.Any(a => a.Type == PriorityActionType.PlayLand);
    private static SubmitResult TryLand(GameEngine e)
        => e.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)e.Pending!).RequestId, 0, PriorityActionType.PlayLand, TestHelpers.HandCardOf(e, 0, "plateau")));
    private static void Land(GameEngine e, string what) { Assert.True(Offered(e), what + ": offered"); var r = TryLand(e); Assert.True(r.Ok, what + ": " + r.Rejection?.Reason); }
    /// <summary>Not in the offer list, and refused (I15: a rejection that leaves the game as it was).</summary>
    private static void NoLand(GameEngine e, string what)
    {
        Assert.False(Offered(e), what + ": not offered");
        int n = e.Log.Count;
        Assert.False(TryLand(e).Ok, what + ": refused"); Assert.Equal(n, e.Log.Count, what + ": nothing logged");
    }
    private static void Cast(GameEngine e, string id, bool resolve = true)
    {
        if (resolve && TestHelpers.HandCardOf(e, 0, id) < 0) { TestHelpers.DrawUntilHas(e, 0, id); LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true)); }
        TestHelpers.Cast(e, 0, TestHelpers.HandCardOf(e, 0, id));
        if (resolve) LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true));
    }

    private static void TwoExplores()
    {
        var eng = Fresh(8101, 4, "explore", "explore");
        Land(eng, "first land"); NoLand(eng, "one land is the limit (305.2)");
        int hand = eng.State.Players[0].Hand.Length, from = eng.Log.Count;
        Cast(eng, "explore");
        Assert.Equal(hand, eng.State.Players[0].Hand.Length, "Explore replaced itself");
        var since = eng.Log.Skip(from).ToList();
        int grant = since.FindIndex(e => e is AdditionalLandEvent { PlayerIndex: 0, Count: 1 }), draw = since.FindIndex(e => e is CardDrawnEvent { PlayerIndex: 0 });
        Assert.True(grant >= 0 && draw > grant, $"the permission, then the card (608.2c): {grant}, {draw}");
        Cast(eng, "explore");
        Land(eng, "second land"); Land(eng, "third land (two Explores add up)"); NoLand(eng, "no fourth land");
        Assert.Equal(0, eng.State.Players[1].ExtraLandsThisTurn, "the opponent gets nothing");
        CostModifierTests.Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row8_TwoExplores_ThreeLands() => TwoExplores();
    [MtgTest] public static void Test_E8a_Row8_TwoExplores_Ablation()
    {
        GameEngine.TestNoExtraLands = true;
        try { B1ProtectionTests.Fails(TwoExplores, "extra lands ignored"); } finally { GameEngine.TestNoExtraLands = false; }
    }

    /// <summary>"This turn": an unused permission is gone on every later turn.</summary>
    [MtgTest] public static void Test_E8a_Row8_EndsWithTheTurn()
    {
        var eng = Fresh(8102, 3, "explore");
        int turn = eng.State.TurnNumber;
        Cast(eng, "explore"); Assert.Equal(1, eng.State.Players[0].ExtraLandsThisTurn);
        LeaveForced.Until(eng, e => e.State.TurnNumber > turn && e.Pending is PriorityActionRequest);
        Assert.Equal(0, eng.State.Players[0].ExtraLandsThisTurn, "gone as the next turn starts");
        CostModifierTests.Finish(eng);
        LeaveForced.Until(eng, e => e.State.TurnNumber > turn + 1 && LeaveForced.PriorityFor(e, 0, true) && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1);
        Land(eng, "next turn's land"); NoLand(eng, "one land again");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The permission changes how many, not when (116.2a, 305.2b): empty stack, own main phase only.</summary>
    [MtgTest] public static void Test_E8a_Row8_NormalLandTiming()
    {
        var eng = Fresh(8103, 3, "explore", "explore");
        Cast(eng, "explore");
        Cast(eng, "explore", resolve: false);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, false));
        Assert.False(eng.State.Stack.IsEmpty, "setup: the second Explore is on the stack");
        NoLand(eng, "a spell on the stack");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        int turn = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > turn || !TurnStructure.IsMainPhase(e.State.Step) && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Assert.True(eng.State.TurnNumber == turn && eng.State.Players[0].ExtraLandsThisTurn == 2, "setup: my own turn, outside the main phase");
        NoLand(eng, "outside the main phase");
        LeaveForced.Until(eng, e => e.State.TurnNumber > turn || e.State.Step == TurnStep.Main2 && e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Assert.Equal(turn, eng.State.TurnNumber, "setup: my second main phase");
        Land(eng, "second main phase");
        CostModifierTests.Finish(eng);
    }

    /// <summary>On an opponent's turn the effect allows nothing (305.3), and it doesn't wait for your turn.</summary>
    [MtgTest] public static void Test_E8a_Row8_OpponentsTurn()
    {
        var eng = Fresh(8104, 3, "e8_flash");
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Cast(eng, "e8_flash", resolve: false);
        LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Assert.True(eng.State.ActivePlayer == 1 && eng.State.Players[0].ExtraLandsThisTurn == 1, "setup: resolved in the opponent's turn");
        NoLand(eng, "the opponent's turn");
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && LeaveForced.PriorityFor(e, 0, true));
        Land(eng, "my land"); NoLand(eng, "one land");
        CostModifierTests.Finish(eng);
    }

    private static ManifestOracle? _oracle;
    private static void Compare(List<string> bad, string card, string v, string what, bool? want = null)
    {
        var o = (_oracle ??= new ManifestOracle(DslCapabilities.ToJson())).Check(card, v);
        CardDefinition d;
        try { d = Load(card, v); } catch (Exception ex) { bad.Add($"{what} at {v}: the loader throws {ex.GetType().Name}: {ex.Message}"); return; }
        if (d.Supported != o.Supported || want is bool w && d.Supported != w) bad.Add($"{what} at {v}: loader {d.UnsupportedReason ?? "supported"}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
    }
    private static string CardOf(string shape) => JsonDocument.Parse(ShapeFile(shape)).RootElement.GetProperty("cards")[0].GetRawText();
    /// <summary>Loader and manifest oracle agree on a shape file at every MINOR (supported from 0.38 only) and on its one-step mutations.</summary>
    private static void AgreeOn(List<string> bad, string shape, params string[] words)
    {
        string card = CardOf(shape);
        for (int m = 25; m <= 38; m++) Compare(bad, card, "0." + m, shape, m >= 38);
        foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words.Concat(new[] { "you", "opponent", "target", "each", "permanent", "player", "Creature", "Artifact" }).Distinct().ToArray())) Compare(bad, mutant, "0.38", shape + " " + what);
    }
    private static void None(List<string> bad) => Assert.True(bad.Count == 0, bad.Count + ":\n  " + string.Join("\n  ", bad.Take(12)));

    /// <summary>Loader, manifest oracle and Describe on the shape file, its one-step mutations and near shapes, at each MINOR.</summary>
    [MtgTest] public static void Test_E8a_Row8_LoaderOracleDescribe()
    {
        string explore = JsonDocument.Parse(ShapeFile("explore")).RootElement.GetProperty("cards")[0].GetRawText();
        Assert.True(Describe.Card(Load(explore, "0.38"), Db()).Contains("You may play an additional land this turn. Draw a card.", StringComparison.Ordinal), "Describe");
        var bad = new List<string>(); void Cell(string card, string v, string what, bool? want = null) => Compare(bad, card, v, what, want);
        for (int m = 25; m <= 38; m++) Cell(explore, "0." + m, "whole", m >= 38);
        foreach (var (mutant, what) in BatchE7aTests.Mutants(explore, new[] { "you", "opponent", "any", "each", "draw", "scry", "player", "permanent" })) Cell(mutant, "0.38", what);
        string land = "{\"node\":\"additionalLand\",\"count\":2,\"target\":" + You + "}", draw = "{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}";
        Cell(Spell("a", land), "0.38", "alone", true);
        Cell(Spell("b", draw + "," + land), "0.38", "draw first", true);
        Cell(Spell("c", land.Replace("2", "0", StringComparison.Ordinal)), "0.38", "count 0", false);
        Cell(Spell("d", land + ",{\"node\":\"destroy\",\"target\":\"targetCreature\"}", "Sorcery", "\"targets\":\"targetCreature\","), "0.38", "before a targeted effect");
        Cell("{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[" + land + "]}]}", "0.38", "triggered", false);
        Assert.True(bad.Count == 0, string.Join("\n  ", bad.Take(12)));
    }
}
