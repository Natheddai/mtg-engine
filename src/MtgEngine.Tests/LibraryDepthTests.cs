using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ClassLevelTests;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Underdark Rift (D109): "exile this" as a cost, and a permanent put beneath the top X cards of its owner's library (401.7). [wotc 2021-07-23]. Every scenario ends with ValidateState and replay (Done).</summary>
public static class LibraryDepthTests
{
    private static int Index(GameEngine eng) => eng.Cards.Get(Rift).Activated!.Single(a => a.Costs.ExileSelf).Index;
    /// <summary>The Rift's ability at this target; everything else is untapped.</summary>
    private static void Goes(GameEngine eng, int target, bool settle = true) { Ok(Use(eng, One(eng, Rift, 0), Index(eng), target)); LeaveForced.Until(eng, e => e.State.Stack.Any(i => i.DefinitionId == Rift)); if (settle) Settle(eng); }
    /// <summary>What it will roll, from a copy of the game.</summary>
    private static int Rolls(GameEngine eng, int target) { var f = eng.TestFork(); Goes(f, target, false); LeaveForced.Until(f, e => e.Log.OfType<DiceRolledEvent>().Any()); return f.Log.OfType<DiceRolledEvent>().Last().Results[0]; }
    private static ImmutableArray<int> Library(GameEngine eng, int p) => eng.State.Players[p].Library;
    private static string At(GameEngine eng, int p, int place) => O(eng, Library(eng, p)[place]).DefinitionId;

    [MtgTest]
    public static void Test_Rift_LoadsAndSays()
        => LoadsAndSays("rift-underdark-rift", "{T}: Add {C}.", "{5}, {T}, Exile Underdark Rift: Roll a d10. Put target artifact, creature, or planeswalker into its owner's library just beneath the top X cards of that library, where X is the result. Activate only as a sorcery.");

    /// <summary>401.7: exactly X cards stay above it; with X, X-1 or no cards it goes to the bottom. Its owner's library, also when it is stolen. Nothing dies; indestructible doesn't help. Ablation: on top.</summary>
    [MtgTest]
    public static void Test_Rift_Place()
    {
        void Run()
        {
            foreach (var (how, seed) in new[] { ("more", 1), ("x", 2), ("less", 3), ("none", 4) })
            {
                var eng = Play3(109100 + (ulong)seed, 3, new[] { (0, Rift), (1, "v_tough"), (1, "v_mourner") }); int t = One(eng, "v_tough", 1), life = Life(eng, 1); Steal(eng, t, 2); PassTo(eng, 0);
                int x = Rolls(eng, t), keep = how switch { "more" => x + 3, "x" => x, "less" => x - 1, _ => 0 }; Assert.True(Library(eng, 1).Length >= keep, "setup: cards enough");
                foreach (int id in Library(eng, 1).Skip(keep).ToList()) eng.TestMoveObject(id, Zone.Exile);
                PassTo(eng, 0); var was = Library(eng, 1); Goes(eng, t); Assert.Equal(x, eng.Log.OfType<DiceRolledEvent>().Last().Results[0], "the same roll"); int place = Math.Min(x, keep);
                Assert.Equal((keep + 1, "v_tough"), (Library(eng, 1).Length, At(eng, 1, place)), $"{how}: {place} cards above it"); Assert.Equal(string.Join(",", was), string.Join(",", Library(eng, 1).RemoveAt(place)), "the others stay in order");
                Assert.True(Life(eng, 1) == life && eng.State.Exile.Any(e => O(eng, e).DefinitionId == Rift) && All(eng, Rift, 0).Count == 0, "it didn't die; the land is exiled"); Done(eng);
            }
        }
        Run(); LibraryDepth.TestOnTop = true; try { B1ProtectionTests.Fails(Run, "the card goes on top"); } finally { LibraryDepth.TestOnTop = false; }
    }

    /// <summary>A token goes there and ceases to exist (111.7). A planeswalker and an artifact can be the target, an enchantment or a land can't. With Barbarian Class: the better of two dice.</summary>
    [MtgTest]
    public static void Test_Rift_Targets_Token_Class()
    {
        var eng = Play3(109110, 2, new[] { (0, Rift), (0, Rift), (0, Barbarian), (0, Barbarian), (1, W3), (1, "z_watch"), (1, "z_rock2"), (1, Bear) }); int n = Library(eng, 1).Length, w = One(eng, W3, 1);
        PassTo(eng, 0); var f = eng.TestFork(); Ok(f.SubmitDecision(new PriorityActionResponse(f.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, One(f, Rift, 0), Index(f)))); var may = ((AbilityTargetsRequest)f.Pending!).Options.Select(o => o.Id).ToList();
        Assert.Equal(string.Join(",", new[] { w, One(eng, "z_rock2", 1), One(eng, Bear, 1) }.OrderBy(x => x)), string.Join(",", may.OrderBy(x => x)), "a planeswalker, an artifact, a creature; no enchantment, no land");
        Goes(eng, w); var r = Last(eng); int x = r.Results.Single(); Assert.True(r.Ignored!.Value.Length == 2 && r.Ignored.Value.Max() <= x, "the best of three"); Assert.Equal((n + 1, W3), (Library(eng, 1).Length, At(eng, 1, Math.Min(x, n))), "a planeswalker"); Done(eng);
        var e2 = Play3(109111, 2, new[] { (0, Rift), (0, Helm), (0, Bear) }); int bear = One(e2, Bear, 0); Attach(e2, One(e2, Helm, 0), bear); CombatCards.At(e2, TurnStep.Main2); int copy = e2.State.Battlefield.Single(t => O(e2, t).IsToken); n = Library(e2, 0).Length; Goes(e2, copy); Assert.True(Library(e2, 0).Length == n && !e2.State.Objects.ContainsKey(copy) && e2.Log.OfType<DiceRolledEvent>().Count() == 1, "a token ceases to exist"); Done(e2);
    }
    private static DiceRolledEvent Last(GameEngine eng) => eng.Log.OfType<DiceRolledEvent>().Last();

    /// <summary>608.2b: the target gone in response: no roll, though the land is exiled. As a sorcery only, and its own mana can't pay for it.</summary>
    [MtgTest]
    public static void Test_Rift_TargetGone_Timing_Costs()
    {
        var eng = Play3(109120, 2, new[] { (0, Rift), (1, Bear), (1, "z_rock2") }); int b = One(eng, Bear, 1); PassTo(eng, 0); Goes(eng, b, false); Assert.True(All(eng, Rift, 0).Count == 0 && All(eng, "plateau", 0).Count(x => O(eng, x).Tapped) == 5, "the costs are paid: {5}, the land");
        eng.TestMoveObject(b, Zone.Graveyard); Settle(eng); Assert.True(!eng.Log.OfType<DiceRolledEvent>().Any(), "no roll"); Done(eng);
        var e2 = Play3(109121, 2, new[] { (0, Rift), (1, Bear) }); int r = One(e2, Rift, 0), bear = One(e2, Bear, 1); foreach (int l in All(e2, "plateau", 0).Skip(4)) e2.TestFact(new ObjectTappedEvent(0, l, true));
        PassTo(e2, 0); Assert.True(!Use(e2, r, Index(e2), bear).Ok, "four other lands: its own mana can't pay"); CombatCards.At(e2, TurnStep.End); PassTo(e2, 0); No(Use(e2, r, Index(e2), bear), "602.5d", "not at the end step"); Done(e2);
    }

    /// <summary>903.9b: a commander's owner may put it into the command zone instead; else it is X cards deep, also after the question.</summary>
    [MtgTest]
    public static void Test_Rift_Commander()
    {
        foreach (bool zone in new[] { true, false })
        {
            var eng = BoardOn(Db3(), 109130, new[] { 6, 0 }, new[] { (0, Rift) }, Array.Empty<string>(), new List<List<string>> { new() { "z_elder" }, new() { "z_elder" } }); eng.TestMoveObject(eng.State.Command.First(c => O(eng, c).OwnerIndex == 1), Zone.Battlefield); Rested(eng);
            int n = Library(eng, 1).Length; Goes(eng, One(eng, "z_elder", 1), false); LeaveForced.Until(eng, e => e.Pending is ReplacementOrderRequest or CommanderZoneChoiceRequest or OptionalEffectRequest); var q = eng.Pending!; Assert.Equal(1, q.PlayerIndex, "its owner is asked");
            Ok(eng.SubmitDecision(q switch { CommanderZoneChoiceRequest c => new CommanderZoneChoiceResponse(c.RequestId, 1, zone), _ => throw new Exception("setup: " + q.GetType().Name) })); Settle(eng); int x = Last(eng).Results[0];
            Assert.Equal(zone ? (n, 2) : (n + 1, 1), (Library(eng, 1).Length, eng.State.Command.Length), "where it is"); if (!zone) Assert.Equal("z_elder", At(eng, 1, Math.Min(x, n)), "X cards deep"); Done(eng);
        }
    }

    [MtgTest]
    public static void Test_Rift_NearMisses_Refused()
    {
        string card = System.Text.Json.JsonDocument.Parse(AuraTests.Shape("rift-underdark-rift")).RootElement.GetProperty("cards")[0].GetRawText(); var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Says(bool good, string what, string was, string now)
        {
            Assert.True(card.Contains(was, StringComparison.Ordinal), $"setup: {what}"); string c = card.Replace(was, now, StringComparison.Ordinal); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + c + "]}").All.First(); var o = oracle.Check(c, "0.46");
            if (d.Supported != good || o.Supported != good) wrong.Add($"{what}: loader {d.Supported} {d.UnsupportedReason}, oracle {o.Supported} {o.Cause}");
        }
        const string exile = ",{\"cost\":\"exile\",\"selector\":{\"self\":true}}"; Says(true, "a d20", "\"sides\":10", "\"sides\":20"); Says(true, "creatures only", "[\"Artifact\",\"Creature\",\"Planeswalker\"]", "[\"Creature\"]");
        foreach (var (what, was, now) in new[] { ("exile another", "\"cost\":\"exile\",\"selector\":{\"self\":true}", "\"cost\":\"exile\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Land\"]}"), ("no selector", exile, ",{\"cost\":\"exile\"}"), ("a fixed place", "{\"kind\":\"diceResult\"}", "3"), ("another zone", "\"library\"", "\"hand\""),
            ("in a mana ability", "[{\"cost\":\"tap\"}]", "[{\"cost\":\"tap\"}" + exile + "]"), ("from the hand", "\"timing\":\"sorcery\"", "\"zone\":\"hand\""), ("an instant as target", "\"Planeswalker\"]", "\"Instant\"]") }) Says(false, what, was, now); Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
