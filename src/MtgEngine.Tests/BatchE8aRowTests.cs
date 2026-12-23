// E8a, the rows other than 8: one block per row (ruling ENGINE-2026-12-23-e8a-storied-statics).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

public static partial class BatchE8aTests
{
    private static readonly string[] Shapes = { "explore", "iron-hills-blacksmith" };
    private static string Card(string id, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, int p, int t, string subtypes = "\"Bear\"", string more = "")
        => Card(id, "\"Creature\"", ",\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t + more);
    private static readonly string[] Extra =
    {
        Creature("e8_bear", 2, 2),
    };

    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine e, int id) => e.State.Objects[id];
    private static bool OnBf(GameEngine e, int id) => e.State.Battlefield.Contains(id);
    private static List<int> All(GameEngine e, string id, int p = 0) => e.State.Battlefield.Where(x => e.Cards.Get(O(e, x).DefinitionId) is { } d && (d.Id == id || d.Name == id) && O(e, x).ControllerIndex == p).ToList();
    private static int One(GameEngine e, string id, int p = 0) => All(e, id, p).First();
    private static (int, int) PT(GameEngine e, int id) => EffectHooks.LayeredPT(O(e, id), e.State, e.Cards);
    private static void Settle(GameEngine e) => LeaveForced.Until(e, x => LeaveForced.PriorityFor(x, 0, true));
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static void Finish(GameEngine e) => CostModifierTests.Finish(e);

    // ------------------------------------------------------------------ row 9, Iron Hills Blacksmith (111.3, 111.4, 208.1, 301.5)
    [MtgTest] public static void Test_E8a_Row9_AxeTokenEquips()
    {
        var eng = Setup(9101, new[] { "e8_bear", "e8_bear" }, Array.Empty<string>(), "iron_hills_blacksmith");
        Cast(eng, "iron_hills_blacksmith"); Settle(eng);
        int axe = One(eng, "Axe"), bear = All(eng, "e8_bear")[0], other = All(eng, "e8_bear")[1];
        var o = O(eng, axe); var def = eng.Cards.Get(o.DefinitionId);
        Assert.True(o.IsToken && def.Types!.SequenceEqual(new[] { "Artifact" }) && def.Subtypes!.SequenceEqual(new[] { "Equipment" }), "an Equipment artifact token");
        Assert.True(def.Power == null && def.Toughness == null, "no power or toughness (208.1)");
        Assert.False(EffectHooks.IsCreatureDerived(o, eng.State, eng.Cards), "not a creature");
        Assert.Equal(0, def.Colors?.Count ?? 0, "colorless");
        Assert.True(o.AttachedTo == null, "enters unattached (301.5c)");
        void EquipTo(int host)
        {
            int turn = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => e.State.TurnNumber > turn && LeaveForced.PriorityFor(e, 0, true));
            TestHelpers.TapAllLands(eng, 0);
            int before = eng.State.Players[0].Mana.Total;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, axe, 0, target: host), "equip");
            Assert.Equal(before - 2, eng.State.Players[0].Mana.Total, "equip {2}");
            Settle(eng);
        }
        EquipTo(bear);
        Assert.Equal((3, 2), PT(eng, bear), "+1/+0"); Assert.Equal((2, 2), PT(eng, other), "only the equipped creature");
        EquipTo(other);
        Assert.Equal((2, 2), PT(eng, bear), "the bonus moved"); Assert.Equal((3, 2), PT(eng, other), "to the new host");
        Assert.True(OnBf(eng, axe), "the token stays");
        Finish(eng);
    }
    [MtgTest] public static void Test_E8a_Row9_LoaderOracleDescribe()
    {
        var bad = new List<string>();
        AgreeOn(bad, "iron-hills-blacksmith", "equip", "Axe", "Equipment", "createToken", "modifyPT");
        string c = CardOf("iron-hills-blacksmith");
        Compare(bad, c, "0.5", "pre-0.6", false);
        Compare(bad, c.Replace("\"types\":[\"Artifact\"]", "\"types\":[\"Artifact\"],\"power\":1,\"toughness\":1", StringComparison.Ordinal), "0.36", "noncreature with power", false);
        Compare(bad, c.Replace("\"types\":[\"Artifact\"]", "\"types\":[\"Creature\"]", StringComparison.Ordinal), "0.36", "creature without power", false);
        None(bad);
        string text = Describe.Card(Db().Get("iron_hills_blacksmith"), Db());
        Assert.True(text.Contains("create a colorless Equipment artifact token named Axe with \"Equipped creature gets +1/+0 for as long as Axe remains on the battlefield.\" and \"Equip {2}: Attach Axe", StringComparison.Ordinal), text);
        Assert.True(!DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[" + Spell("old", "{\"node\":\"createToken\",\"name\":\"Rock\",\"types\":[\"Artifact\"],\"count\":1}") + "]}").All.First().Supported, "no artifact tokens before 0.6");
    }
    /// <summary>Without the token's own abilities the Axe does nothing: the test above must see it.</summary>
    [MtgTest] public static void Test_E8a_Row9_Ablation()
    {
        var saved = _db;
        try
        {
            var all = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var d in DslLoader.LoadFromJson(ShapeFile("iron-hills-blacksmith").Replace("{1}{W}", "{0}", StringComparison.Ordinal).Replace("\"power\":1,\"toughness\":0", "\"power\":0,\"toughness\":0", StringComparison.Ordinal)).All) all[d.Id] = d;
            _db = new CardDatabase(all.Values);
            Fails(Test_E8a_Row9_AxeTokenEquips, "an Axe without its bonus");
        }
        finally { _db = saved; }
    }
}
