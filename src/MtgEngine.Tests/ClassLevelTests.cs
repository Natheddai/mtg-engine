using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Barbarian Class (D109): dice that are ignored (706.6) and Class levels (717). [wotc] = a Wizards ruling with its date. "c_" cards are made up. Every scenario ends with ValidateState and replay (Done).</summary>
public static class ClassLevelTests
{
    internal const string Barbarian = "barbarian_class", Box = "vexing_puzzlebox", Vron = "vrondiss_rage_of_ancients", Rift = "underdark_rift", Yojimbo = "summon_yojimbo";
    private static string OnRoll(string effects) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"rollsDice\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},\"effects\":[" + effects + "]}";
    private static string Roller(string id, string more) => C(id, "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[" + more + "]}]");
    private static string Roll(int sides, int count = 1, string more = "") => "{\"node\":\"rollDice\",\"sides\":" + sides + ",\"count\":" + count + ",\"target\":" + You + more + "}";
    private static readonly string[] Extra =
    {
        Roller("c_three", Roll(6, 3)), Roller("c_gain", Roll(20) + ",{\"node\":\"gainLife\",\"amount\":{\"kind\":\"diceResult\"},\"target\":" + You + "}"),
        Roller("c_table", Roll(20, 1, ",\"results\":[{\"min\":1,\"max\":10,\"effects\":[{\"node\":\"addCounters\",\"kind\":\"low\",\"count\":1,\"target\":{\"self\":true}}]},{\"min\":11,\"effects\":[{\"node\":\"addCounters\",\"kind\":\"high\",\"count\":1,\"target\":{\"self\":true}}]}]").Replace(",\"count\":1,\"target\":" + You, ",\"target\":" + You)),
        C("c_drum", "Enchantment", "{1}", ",\"abilities\":[" + OnRoll("{\"node\":\"loseLife\",\"amount\":1,\"target\":" + You + "}") + "]"),
        C("c_blank", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"removeAllAbilities\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db3()
    {
        if (_db != null) return _db;
        var all = Db2().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", Extra) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static readonly string[] Files = { "class-barbarian", "e10-vexing-puzzlebox", "rift-underdark-rift" };
    /// <summary>As PlaneswalkerTests.Play, with these cards too.</summary>
    internal static GameEngine Play3(ulong seed, int players, (int P, string Id)[] perms, params string[] spells)
    { var eng = BoardOn(Db3(), seed, Enumerable.Range(0, players).Select(p => p == 0 ? 8 : 0).ToArray(), perms, spells); Rested(eng); return eng; }
    internal static int Level(GameEngine eng, int id) => OnBf(eng, id) ? eng.ViewFor(0).Battlefield.Single(v => v.ObjectId == id).Level ?? 1 : 0;
    private static DiceRolledEvent Last(GameEngine eng) => eng.Log.OfType<DiceRolledEvent>().Last();
    private static void Gains(GameEngine eng, int cls, int level) { Ok(Use(eng, cls, level - 2)); Settle(eng); Assert.Equal(level, Level(eng, cls), "the level it reaches"); }
    private static int Named(GameEngine eng, int id, string kind) => NamedCounters.CountOf(O(eng, id), kind);
    private static void AllLevels(Action run) { run(); ClassLevels.TestAllLevels = true; try { B1ProtectionTests.Fails(run, "every level at once"); } finally { ClassLevels.TestAllLevels = false; } }

    [MtgTest]
    public static void Test_Class_LoadsAndSays()
    {
        LoadsAndSays("class-barbarian", "If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll.\n{1}{R}: Level 2\nWhenever you roll one or more dice, target creature you control gets +2/+0 and gains menace until end of turn.\n{2}{R}: Level 3\nCreatures you control have haste.");
    }

    // ------------------------------------------------------------------ ignored dice (706.6)
    /// <summary>[wotc 2021-07-23]: one die more and the lowest ignored, for each Class; the ignored die is in no result and no sum: Vexing Puzzlebox gets the kept die only. One trigger for each roll.
    /// Another player's roll isn't changed.</summary>
    [MtgTest]
    public static void Test_Dice_LowestIgnored()
    {
        foreach (int classes in new[] { 1, 2 })
        {
            var eng = Play3(109000 + (ulong)classes, 3, Enumerable.Repeat((0, Barbarian), classes).Concat(new[] { (0, Box), (0, "c_drum"), (0, "c_three"), (1, Box) }).ToArray()); int box = One(eng, Box, 0), life = Life(eng, 0), charge = 0, rolls = 0;
            void Kept(int dice)
            {
                var r = Last(eng); Assert.Equal((dice, classes), (r.Results.Length, r.Ignored!.Value.Length), "kept and ignored"); Assert.True(r.Ignored.Value.Max() <= r.Results.Min(), "the lowest are ignored");
                Settle(eng); charge += r.Results.Sum(); rolls++; Assert.Equal((charge, life - rolls), (Named(eng, box, "charge"), Life(eng, 0)), "the kept dice only, one trigger");
            }
            for (int i = 0; i < 6; i++) { eng.TestRollDice(0, 20); Kept(1); }
            Ok(Use(eng, One(eng, "c_three", 0), 0)); LeaveForced.Until(eng, e => e.State.Stack.All(s => s.DefinitionId != "c_three")); Kept(3);
            int seen = Named(eng, box, "charge"); eng.TestRollDice(1, 20); var o = Last(eng); Assert.True(o.Ignored == null && o.Results.Length == 1, "an opponent rolls one die"); Settle(eng);
            Assert.Equal((seen, o.Results[0]), (Named(eng, box, "charge"), Named(eng, One(eng, Box, 1), "charge")), "theirs"); Done(eng);
        }
    }

    /// <summary>"The result" and the row of a results table are the kept die's (706.2, 706.3a). Ablation: the ignored die counts.</summary>
    [MtgTest]
    public static void Test_Dice_ResultAndTable()
    {
        void Run(GameEngine.DiceAblation a)
        {
            for (ulong s = 0; s < 8; s++)
            {
                var eng = Play3(109010 + s, 2, new[] { (0, Barbarian), (0, "c_gain"), (0, "c_table") }); eng.TestDiceAblation = a; int life = Life(eng, 0), t = One(eng, "c_table", 0);
                Ok(Use(eng, One(eng, "c_gain", 0), 0)); Settle(eng); var r = Last(eng); int best = r.Results.Concat(r.Ignored ?? ImmutableArray<int>.Empty).Max(); Assert.Equal(life + best, Life(eng, 0), "the better of two");
                Ok(Use(eng, t, 0)); Settle(eng); r = Last(eng); best = r.Results.Concat(r.Ignored ?? ImmutableArray<int>.Empty).Max(); Assert.Equal(best > 10 ? (0, 1) : (1, 0), (Named(eng, t, "low"), Named(eng, t, "high")), "the kept die's row"); Done(eng);
            }
        }
        Run(0); B1ProtectionTests.Fails(() => Run(GameEngine.DiceAblation.IgnoredCounts), "an ignored die counts");
    }

    /// <summary>A die rolled with a mana ability (605.3b), while a cost is paid too: two dice, one kept, and the trigger waits for priority.</summary>
    [MtgTest]
    public static void Test_Dice_RolledForMana()
    {
        var eng = Play3(109020, 2, new[] { (0, Barbarian), (0, Box) }); int box = One(eng, Box, 0), c = One(eng, Barbarian, 0); foreach (int l in All(eng, "plateau", 0).Skip(1)) eng.TestFact(new ObjectTappedEvent(0, l, true));
        Ok(Use(eng, c, 0)); LeaveForced.Until(eng, e => e.Log.OfType<DiceRolledEvent>().Any());
        Assert.True(Last(eng) is { Results.Length: 1, Ignored.Length: 1 }, "rolled while paying"); Settle(eng); Assert.Equal((2, Last(eng).Results[0]), (Level(eng, c), Named(eng, box, "charge")), "level 2, and the kept die"); Done(eng);
    }

    // ------------------------------------------------------------------ levels (717)
    /// <summary>717.2a [wotc 2021-07-23]: level 2 only at level 1, level 3 only at level 2, as a sorcery, using the stack; lower abilities stay; the level isn't a counter.</summary>
    [MtgTest]
    public static void Test_Class_InOrder()
    {
        AllLevels(() =>
        {
            var eng = Play3(109030, 2, new[] { (0, Barbarian), (0, Bear) }); int c = One(eng, Barbarian, 0), b = One(eng, Bear, 0); PassTo(eng, 0);
            Assert.Equal((1, "0"), (Level(eng, c), string.Join(",", Offered(eng, c))), "level 1"); No(Use(eng, c, 1), "602.5", "level 3 at level 1");
            eng.TestRollDice(0, 6); Assert.True(eng.State.Stack.IsEmpty && !Has(eng, b, Keywords.Haste), "no ability of level 2 or 3 yet");
            Ok(Use(eng, c, 0)); Assert.Equal(1, Level(eng, c), "on the stack"); No(Use(eng, c, 0), "602.5", "not a second time in response"); Settle(eng); Assert.Equal((2, "1"), (Level(eng, c), string.Join(",", Offered(eng, c))), "level 2");
            No(Use(eng, c, 0), "602.5", "level 2 twice"); Assert.True(!Has(eng, b, Keywords.Haste), "not level 3"); Gains(eng, c, 3); Assert.True(Has(eng, b, Keywords.Haste) && Offered(eng, c).Count == 0 && O(eng, c).Counters == null, "level 3, the last one");
            eng.TestRollDice(0, 6); Assert.True(Last(eng).Ignored != null && eng.State.Stack.Length == 1, "the abilities of levels 1 and 2 are still there"); Settle(eng); Done(eng);
        });
    }

    /// <summary>717.2b, 400.7, 707.2: gone in response: nothing happens; stolen: it keeps its level, for its new controller; back from exile, and a copy: level 1. Two Classes: each its own level.</summary>
    [MtgTest]
    public static void Test_Class_GoneStolenReturnedCopied()
    {
        var eng = Play3(109040, 2, new[] { (0, Barbarian), (0, Barbarian), (0, Bear), (1, Bear) }); var cs = All(eng, Barbarian, 0); Gains(eng, cs[0], 2); Assert.Equal(1, Level(eng, cs[1]), "the other one");
        Ok(Use(eng, cs[1], 0)); eng.TestMoveObject(cs[1], Zone.Graveyard); Settle(eng); Assert.Equal(1, eng.Log.OfType<ClassLevelChangedEvent>().Count(), "gone: nothing"); Gains(eng, cs[0], 3);
        Steal(eng, cs[0], 1); Assert.True(Level(eng, cs[0]) == 3 && Has(eng, One(eng, Bear, 1), Keywords.Haste) && !Has(eng, One(eng, Bear, 0), Keywords.Haste), "stolen: level 3, and their creatures");
        eng.TestRollDice(0, 6); Assert.True(Last(eng).Ignored == null, "not your Class any more"); eng.TestRollDice(1, 6); Assert.True(Last(eng).Ignored != null, "theirs"); Settle(eng);
        eng.TestFact(new CopiedEvent(0, CopyOf(eng, One(eng, Bear, 0), Barbarian))); Assert.Equal(1, Level(eng, One(eng, Bear, 0)), "a copy is level 1");
        eng.TestMoveObject(cs[0], Zone.Exile); int back = Put2(eng, Barbarian); Assert.Equal(1, Level(eng, back), "a new object"); Done(eng);
    }
    private static CopyEntry CopyOf(GameEngine eng, int id, string of) => new(eng.State.NextCopyId, id, of, null, null, 0);
    private static int Put2(GameEngine eng, string id) { eng.TestMoveObject(eng.State.Exile.Last(x => O(eng, x).DefinitionId == id), Zone.Battlefield); return eng.State.Battlefield.Last(x => O(eng, x).DefinitionId == id); }

    /// <summary>608.2b, 603.3d: the target gets both; gone or stolen in response, neither; with no creature of yours there is no ability on the stack. Until end of turn. A roll as another ability resolves: the
    /// trigger waits until then.</summary>
    [MtgTest]
    public static void Test_Class_Level2Trigger()
    {
        var eng = Play3(109050, 2, new[] { (0, Barbarian), (0, Bear), (0, "z_big"), (1, Bear), (0, "c_gain") }); int c = One(eng, Barbarian, 0), b = One(eng, Bear, 0), big = One(eng, "z_big", 0); Gains(eng, c, 2);
        int life = Life(eng, 0); Ok(Use(eng, One(eng, "c_gain", 0), 0)); LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest); var q = (AbilityTargetsRequest)eng.Pending!; Assert.True(Life(eng, 0) > life, "the rolling ability has resolved whole");
        Assert.Equal(string.Join(",", new[] { b, big }.OrderBy(x => x)), string.Join(",", q.Options.Select(o => o.Id).OrderBy(x => x)), "creatures you control"); Target(eng, b); Settle(eng); Assert.True(EffectHooks.LayeredPT(O(eng, b), eng.State, eng.Cards) == (4, 2) && Has(eng, b, Keywords.Menace), "+2/+0 and menace");
        eng.TestRollDice(0, 6); Target(eng, big); Steal(eng, big, 1); Settle(eng); Assert.True(EffectHooks.LayeredPT(O(eng, big), eng.State, eng.Cards) == (5, 5) && !Has(eng, big, Keywords.Menace), "an illegal target: neither");
        Rested(eng); Assert.True(EffectHooks.LayeredPT(O(eng, b), eng.State, eng.Cards) == (2, 2) && !Has(eng, b, Keywords.Menace), "until end of turn"); eng.TestMoveObject(b, Zone.Graveyard);
        eng.TestRollDice(0, 6); Assert.True(eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty, "no creature, no ability"); Done(eng);
    }

    /// <summary>Level 3: a creature that has just entered may attack; when the Class leaves, no longer (611.3a).</summary>
    [MtgTest]
    public static void Test_Class_Level3Haste()
    {
        var eng = Play3(109060, 2, new[] { (0, Barbarian) }, Bear); int c = One(eng, Barbarian, 0); Gains(eng, c, 2); Gains(eng, c, 3); int b = Put(eng, 0, Bear); PassTo(eng, 0);
        var q = Declares(eng, 0); Assert.True(q.LegalAttackers.Any(a => a.CreatureId == b), "haste"); Done(eng); eng.TestMoveObject(c, Zone.Graveyard); Assert.True(!Has(eng, b, Keywords.Haste), "the Class is gone"); Done(eng);
    }

    /// <summary>A shape of triggered abilities leaves the same words on a spell as they were (62 supported cards; the reducer judged shapes of any kind).</summary>
    [MtgTest]
    public static void Test_PumpAndKeyword_OnASpellAsBefore()
    {
        const string both = "[{\"node\":\"pump\",\"power\":3,\"toughness\":1,\"duration\":\"untilEndOfTurn\",\"target\":T},{\"node\":\"grantKeyword\",\"keyword\":\"lifelink\",\"duration\":\"untilEndOfTurn\",\"target\":T}]";
        string t = both.Replace("T}", "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}", StringComparison.Ordinal);
        foreach (var v in new[] { "0.45", "0.46" })
        {
            var db = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[{\"id\":\"sp\",\"oracleId\":\"sp\",\"name\":\"Sp\",\"manaCost\":\"{B}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":" + t + "}}]}");
            Assert.True(db.Get("sp").Supported, v + ": " + db.Get("sp").UnsupportedReason);
        }
    }

    /// <summary>Every other form of a level bar and of the dice static is refused, by the loader and by the oracle that reads the manifest only.</summary>
    [MtgTest]
    public static void Test_Class_NearMisses_Refused()
    {
        string json = AuraTests.Shape("class-barbarian"), card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Says(bool good, string what, string was, string now)
        {
            Assert.True(card.Contains(was, StringComparison.Ordinal), $"setup: {what}"); string c = card.Replace(was, now, StringComparison.Ordinal);
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + c + "]}").All.First(); var o = oracle.Check(c, "0.46");
            if (d.Supported != good || o.Supported != good || !good && d.UnsupportedCause != o.Cause) wrong.Add($"{what}: loader {d.Supported} {d.UnsupportedCause} {d.UnsupportedReason}, oracle {o.Supported} {o.Cause}");
        }
        Says(true, "as it is", "\"extra\":1", "\"extra\":1"); Says(true, "two dice more", "\"extra\":1", "\"extra\":2"); Says(true, "another cost", "{1}{R}", "{3}");
        foreach (var (what, was, now) in new[] { ("no dice more", "\"extra\":1", "\"extra\":0"), ("each player's dice", "\"players\":\"you\"", "\"players\":\"eachPlayer\""), ("not a Class", "\"Class\"", "\"Shrine\""), ("levels out of order", "\"level\":2", "\"level\":3"),
            ("a cost that isn't mana", "\"cost\":\"{1}{R}\"", "\"cost\":[\"tap\"]"), ("Phyrexian mana", "{1}{R}", "{R/P}"), ("another field", "\"level\":2,", "\"level\":2,\"timing\":\"instant\","), ("a level static with a condition", "\"keyword\":\"haste\",", "\"keyword\":\"haste\",\"while\":{\"condition\":\"controlsCommander\"},"),
            ("a level static until end of turn", "\"haste\",\"duration\":\"whileSourceRemains\"", "\"haste\",\"duration\":\"untilEndOfTurn\""), ("an unknown keyword", "\"haste\"", "\"hasty\""), ("two different targets", "\"keyword\":\"menace\",\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}", "\"keyword\":\"menace\",\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}") }) Says(false, what, was, now);
        int bar = card.IndexOf(",{\"kind\":\"classLevel\"", StringComparison.Ordinal); Says(false, "no level bars", card[bar..card.IndexOf("],\"colorIdentity\"", StringComparison.Ordinal)], ""); Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
