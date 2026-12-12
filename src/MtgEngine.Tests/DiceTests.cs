using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Dice (0.3.30, schema v0.23, ruling 348cdd9 slice 5; CR 706): "roll a dN" / "roll N dN" is one instruction and one logged fact
/// (I8); "whenever you roll one or more dice" triggers once per instruction; Vrondiss end to end (roll, an optional "deal 1 damage to
/// itself", its enrage, an optional Dragon Spirit).</summary>
public static class DiceTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Opt(string effect) => "{\"optional\":true," + effect.Substring(1);
    private static string Roll(int sides, int count = 1) => "{\"node\":\"rollDice\",\"sides\":" + sides + (count == 1 ? "" : ",\"count\":" + count) + ",\"target\":" + You + "}";
    private static string Trig(string trigger, string effect) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effect + "]}";
    private static string Self(string on) => "{\"on\":\"" + on + "\",\"source\":{\"self\":true}}";
    private static string Rolls(string who) => "{\"on\":\"rollsDice\",\"source\":" + (who == "each" ? "{\"of\":\"any\"}" : "{\"controller\":\"you\",\"of\":\"any\"}") + "}";
    private static string Creature(string id, int p, int t, string abilities, string subtypes = "\"Human\"")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";
    private static string DamageSelf => "{\"node\":\"damage\",\"amount\":1,\"target\":{\"self\":true}}";
    // Vrondiss, Rage of Ancients: "Whenever you roll one or more dice, you may have Vrondiss deal 1 damage to itself. Whenever Vrondiss is
    // dealt damage, you may create a 5/4 red and green Dragon Spirit creature token with flying and 'When this token deals damage, sacrifice it.'"
    internal static readonly string Vrondiss = Creature("dx_vrondiss", 5, 6,
        Trig(Rolls("you"), Opt(DamageSelf)) + "," + Trig(Self("isDealtDamage"), Opt(TokenTriggerTests.DragonSpirit)), "\"Dragon\"");
    // The same roll trigger for any player's roll ("whenever a player rolls one or more dice").
    internal static readonly string Watcher = Creature("dx_watcher", 1, 1, Trig(Rolls("each"), "{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}"));
    // "{T}: Roll a d20." and "When this creature enters, roll two d6." (a triggered roll)
    internal static readonly string Die = "{\"id\":\"dx_die\",\"oracleId\":\"dx_die\",\"name\":\"dx_die\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
        + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + BCards.Tap + "],\"effects\":[" + Roll(20) + "]}]}";
    internal static readonly string Roller = Creature("dx_roller", 1, 1, Trig(Self("entersBattlefield"), Roll(6, 2)));
    internal static readonly string[] All = { Vrondiss, Watcher, Die, Roller };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.23\",\"cards\":[" + string.Join(",", cards) + "]}";

    internal static IEnumerable<CardDefinition> FuzzLoad() => DslLoader.LoadFromJson(Doc(All)).All;

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TriggeredTargetTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(TokenTriggerTests.Doc(TokenTriggerTests.All)).All) merged[d.Id] = d; // tt_bear
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params (int P, string Id)[] later)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, later);
    private static int One(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int Tokens(GameEngine eng, int p) => eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static List<DiceRolledEvent> Rolls(GameEngine eng, int from) => eng.Log.Skip(from).OfType<DiceRolledEvent>().ToList();
    private static int Placed(GameEngine eng, int from, string def) => eng.Log.Skip(from).OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == def);
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    private static void Scripted(bool[] answers, Action body)
    {
        var saved = TestHelpers.AutoOptionalScript; var savedUse = TestHelpers.AutoOptionalUse;
        TestHelpers.AutoOptionalScript = new Queue<bool>(answers);
        TestHelpers.AutoOptionalUse = false;
        try { body(); } finally { TestHelpers.AutoOptionalScript = saved; TestHelpers.AutoOptionalUse = savedUse; }
    }

    /// <summary>"{T}: Roll a d20." The result is the seeded stream's next value (706.1), logged with the stream's new state as ONE event
    /// (I8); the same seed gives the same die; replay from the log is equal (the log, not the stream, is the source).</summary>
    [MtgTest]
    public static void Test_DX_Roll_IsOneLoggedFact_AndReplays()
    {
        int RollOnce(out ulong before, out DiceRolledEvent ev)
        {
            var eng = Setup(9601, new[] { (0, new[] { "dx_die" }) });
            before = eng.State.Rng.S;
            int mark = eng.Log.Count;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, 0, "dx_die"), 0, null), "activate the die");
            TestHelpers.ResolveAll(eng);
            var rolls = Rolls(eng, mark);
            Assert.Equal(1, rolls.Count, "one roll instruction is one event");
            ev = rolls[0];
            Assert.Equal(0, ev.PlayerIndex, "the controller rolls");
            Assert.Equal(20, ev.Sides, "a d20");
            Assert.Equal(1, ev.Results.Length, "one die");
            Assert.True(ev.Results[0] >= 1 && ev.Results[0] <= 20, "a d20 shows 1..20");
            Assert.Equal(eng.State.Rng.S, ev.NewRngS, "the stream's new state is stated by the event");
            CostModifierTests.Finish(eng); // ValidateState + replay-from-log equality
            return ev.Results[0];
        }
        int a = RollOnce(out ulong b1, out var e1), b = RollOnce(out ulong b2, out var e2);
        Assert.Equal(a, b, "deterministic: the same seed rolls the same die");
        var (v, next) = new RngState(b1).NextInt(20);
        Assert.Equal(v + 1, e1.Results[0], "the result is the stream's next value, plus one (706.1)");
        Assert.Equal(next.S, e1.NewRngS, "and the stream moved exactly once");
        Assert.True(e1.NewRngS != b1, "the stream advanced");
    }

    /// <summary>"When this enters, roll two d6" with Vrondiss on your side: one roll instruction of two dice, so one Vrondiss trigger
    /// ("one or more", 706 / 603.2c). An opponent's roll does not trigger a "you" trigger; "each" sees it. Ablations: one trigger per die;
    /// "you" read as "each".</summary>
    [MtgTest]
    public static void Test_DX_OneOrMoreDice_TriggerOnce_ScopeYou()
    {
        void TwoDice(bool perDie)
        {
            var eng = Setup(9602, new[] { (0, new[] { "dx_vrondiss" }) }, (0, "dx_roller"));
            if (perDie) eng.TestDiceAblation = GameEngine.DiceAblation.TriggerPerDie;
            TestHelpers.AutoOptionalUse = false;
            try
            {
                int mark = eng.Log.Count;
                CostModifierTests.FetchOnto(eng, 0, new[] { "dx_roller" });
                TestHelpers.ResolveAll(eng);
                var r = Rolls(eng, mark);
                Assert.Equal(1, r.Count, "the roller's trigger rolled once");
                Assert.Equal(2, r[0].Results.Length, "two dice in one instruction");
                Assert.True(r[0].Results.All(x => x >= 1 && x <= 6) && r[0].Sides == 6, "two d6");
                Assert.Equal(1, Placed(eng, mark, "dx_vrondiss") , "Vrondiss triggers once for two dice");
                CostModifierTests.Finish(eng);
            }
            finally { TestHelpers.AutoOptionalUse = true; }
        }
        TwoDice(false);
        Fails(() => TwoDice(true), "ablation TriggerPerDie");
        void Opponent(bool ignoreScope)
        {
            var eng = Setup(9603, new[] { (0, new[] { "dx_vrondiss", "dx_watcher" }) });
            if (ignoreScope) eng.TestDiceAblation = GameEngine.DiceAblation.IgnoreScope;
            int mark = eng.Log.Count;
            eng.TestRollDice(1, 6, 3);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(0, Placed(eng, mark, "dx_vrondiss"), "an opponent's roll does not trigger a 'you' ability");
            Assert.Equal(1, Placed(eng, mark, "dx_watcher"), "a 'whenever a player rolls' ability sees it, once for three dice");
            CostModifierTests.Finish(eng);
        }
        Opponent(false);
        Fails(() => Opponent(true), "ablation IgnoreScope");
    }

    /// <summary>Vrondiss end to end: you roll a d20; you may have it deal 1 damage to itself; it is dealt damage (enrage); you may create a
    /// 5/4 Dragon Spirit. Answers: yes/yes = damage + token; yes/no = damage, no token; no = nothing (no damage, no enrage, one question).
    /// Each answer is a logged decision; replay equal; ValidateState.</summary>
    [MtgTest]
    public static void Test_DX_Vrondiss_RollDamageEnrageDragon()
    {
        void Run(bool first, bool second)
        {
            var eng = Setup(9604, new[] { (0, new[] { "dx_vrondiss", "dx_die" }) });
            Scripted(new[] { first, second }, () =>
            {
                int v = One(eng, 0, "dx_vrondiss"), die = One(eng, 0, "dx_die"), mark = eng.Log.Count;
                ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, die, 0, null), "roll the d20");
                TestHelpers.ResolveAll(eng);
                var asked = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Where(d => d.Request is OptionalEffectRequest).Select(d => ((OptionalEffectResponse)d.Response).Use).ToList();
                Assert.Equal(first ? 2 : 1, asked.Count, first ? "two questions: the damage, then the Dragon" : "one question: the damage (declined)");
                Assert.Equal(first, asked[0], "the first answer is logged (I8)");
                if (first) Assert.Equal(second, asked[1], "the second answer is logged");
                Assert.Equal(first ? 1 : 0, eng.State.Objects[v].Damage, first ? "1 damage marked on Vrondiss itself" : "no damage");
                Assert.Equal(first && second ? 1 : 0, Tokens(eng, 0), first && second ? "a Dragon Spirit" : "no token");
                Assert.Equal(first ? 1 : 0, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == v && d.RecipientObjectId == v && d.Amount == 1), "one damage event, Vrondiss to itself");
                CostModifierTests.Finish(eng);
            });
        }
        Run(true, true);
        Run(true, false);
        Run(false, false);
    }

    // ---------------------------------------------------------------- loader, versions, oracle, checker, describe
    [MtgTest]
    public static void Test_DX_Loader_Versions_Oracle_CheckCard()
    {
        foreach (var c in All)
        {
            var id = System.Text.Json.JsonDocument.Parse(c).RootElement.GetProperty("id").GetString();
            CostModifierTests.OracleAgrees(c, "0.23", DslLoader.LoadFromJson(Doc(c)).All.First(d => d.Id == id));
        }
        var die = DslLoader.LoadFromJson(Doc(Die)).All.First();
        Assert.True(die.Activated![0].Effects[0].Effect == CardEffect.RollDice && die.Activated[0].Effects[0].Sides == 20 && die.Activated[0].Effects[0].Value == 1, "the die's effect");
        var v = DslLoader.LoadFromJson(Doc(Vrondiss)).All.First(d => d.Id == "dx_vrondiss");
        Assert.True(v.Triggers!.Any(t => t.Event == TriggerEvent.RollsDice && t.Scope == "you" && t.Optional && t.TargetPlayer == "self"), "the roll trigger: you, optional, damage to self");
        void Rej(string card, string cause, string part, string ver = "0.23") => CostModifierTests.Rejected(card, cause, part, ver);
        string Card(string abil, string type = "Creature") => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"" + type + "\"],"
            + (type == "Creature" ? "\"power\":1,\"toughness\":1," : "") + "\"abilities\":[" + abil + "]}";
        string Spell(string eff) => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"spell\":{\"effects\":[" + eff + "]}}";
        string Act(string eff) => Card("{\"kind\":\"activated\",\"costs\":[" + BCards.Tap + "],\"effects\":[" + eff + "]}", "Artifact");
        string Tr(string trigger, string eff) => Card(Trig(trigger, eff));
        // v0.23 rejections, by name.
        Rej(Spell(Roll(6)), RejectionCauses.Unimplemented, "effect node 'rollDice' not implemented in a spell");
        Rej(Act("{\"node\":\"rollDice\",\"sides\":1,\"target\":" + You + "}"), RejectionCauses.Parameter, "sides");
        Rej(Act("{\"node\":\"rollDice\",\"target\":" + You + "}"), RejectionCauses.Structure, "sides");
        Rej(Tr(Self("entersBattlefield"), "{\"node\":\"damage\",\"amount\":1,\"target\":{\"self\":true}}"), RejectionCauses.Constraint, "not an implemented shape", "0.22"); // I13: unchanged verdict
        // I13: a v0.22 file keeps every verdict: the node, the event and the shape are unknown or unimplemented there.
        Rej(Act(Roll(6)), RejectionCauses.Vocabulary, "rollDice", "0.22");
        Rej(Tr(Rolls("you"), Opt("{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}")), RejectionCauses.Vocabulary, "rollsDice", "0.22");
        // The oracle agrees on a grid of placements x versions (kinds the node and event are implemented in, or not).
        var cards = new[] { Act(Roll(20)), Act(Roll(6, 2)), Spell(Roll(6)), Tr(Self("entersBattlefield"), Roll(6)), Tr(Rolls("you"), DamageSelf), Tr(Rolls("each"), DamageSelf),
            Tr(Self("entersBattlefield"), DamageSelf), Tr(Rolls("you"), Roll(6)), Act("{\"node\":\"rollDice\",\"sides\":1,\"target\":" + You + "}") };
        foreach (var ver in new[] { "0.22", "0.23" })
            foreach (var c in cards)
                CostModifierTests.OracleAgrees(c, ver, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + c + "]}").All.First(x => x.Id == "t"));
        // The published checker drives them (its smoke stage has the controller roll a die; it answers "you may" with yes).
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(All)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        Assert.Contains(Describe.Card(v), "Whenever you roll one or more dice, you may have dx_vrondiss deal one damage to itself.");
        Assert.Contains(Describe.Card(DslLoader.LoadFromJson(Doc(Roller)).All.First()), "roll two d6");
    }
}
