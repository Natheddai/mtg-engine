using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 card batch 3, Path of Mettle's pieces (ruling ENGINE-2026-12-12-72e517c-batch3 rule 10, walkthrough 2026-12-12-batch3
/// §5, review 41a321a Q6): damage to each [selector] on a spell, a trigger and an activated ability (the eachCreatureOpponentsControl
/// shorthand kept as an alias of the each form), keyword filters (anyKeywords / notKeywords), "whenever you attack with at least two
/// creatures that have ..." (atLeast), and "choose a creature at random that attacked this turn; destroy it" (mode random,
/// attackedThisTurn, RandomChosenEvent). Every scenario ends with ValidateState and replay-from-log equality.</summary>
public static class B3PathOfMettleTests
{
    private const string Four = "[\"double_strike\",\"first_strike\",\"haste\",\"vigilance\"]";
    private static string Kw(string id, string kw) => B3ManaTests.Card(id, "\"Creature\"",
        "\"subtypes\":[\"Human\"],\"power\":2,\"toughness\":2" + (kw != "" ? ",\"keywords\":[\"" + kw + "\"]" : "") + ",\"abilities\":[]");

    internal static readonly string Bear = Kw("b3_pm_bear", "");
    internal static readonly string Fs = Kw("b3_pm_fs", "first_strike");
    internal static readonly string Hasty = Kw("b3_pm_haste", "haste");
    internal static readonly string Vig = Kw("b3_pm_vig", "vigilance");
    internal static readonly string Hex = Kw("b3_pm_hex", "hexproof");
    internal static readonly string Ind = Kw("b3_pm_ind", "indestructible");
    /// <summary>Path of Mettle's front: "When this enters, it deals 1 damage to each creature that doesn't have first strike, double
    /// strike, vigilance, or haste."</summary>
    internal static readonly string Scorch = B3ManaTests.Card("b3_pm_scorch", "\"Enchantment\"", "\"abilities\":["
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":1,"
        + "\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"notKeywords\":" + Four + "}}]}]");
    /// <summary>"Whenever you attack with at least two creatures that have first strike, double strike, vigilance, and/or haste, ..."
    /// (the transform is §4's; here the effect is a life gain).</summary>
    internal static readonly string Watch = B3ManaTests.Card("b3_pm_watch", "\"Enchantment\"", "\"abilities\":["
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\",\"types\":[\"Creature\"],"
        + "\"anyKeywords\":" + Four + "},\"atLeast\":2},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + B3ManaTests.You + "}]}]");
    /// <summary>Metzali's "{T}: Choose a creature at random that attacked this turn. Destroy that creature." (cost trimmed to {T}).</summary>
    internal static readonly string Tower = B3ManaTests.Card("b3_pm_tower", "\"Artifact\"", "\"abilities\":["
        + BCards.Act(BCards.Tap, "{\"node\":\"destroy\",\"target\":{\"mode\":\"random\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"attackedThisTurn\":true}}") + "]");
    /// <summary>An activated "{T}: 1 damage to each creature your opponents control": the selector that reduces to the old
    /// eachCreatureOpponentsControl shorthand (the alias, Q6).</summary>
    internal static readonly string Pinger = B3ManaTests.Card("b3_pm_pinger", "\"Artifact\"", "\"abilities\":["
        + BCards.Act(BCards.Tap, "{\"node\":\"damage\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}") + "]");
    internal static readonly string[] All = { Bear, Fs, Hasty, Vig, Hex, Ind, Scorch, Watch, Tower, Pinger };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3EntryTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string[] Perms)[] boards, params string[] p0)
        => CostModifierTests.SetupWith(Db(), "plains", 2, seed, boards, Array.Empty<(int, string)>(), p0);
    private static int One(GameEngine eng, string id, int p = 0)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == p);
    private static bool OnField(GameEngine eng, int id) => eng.State.Battlefield.Contains(id);
    private static void Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static int DamageTo(GameEngine eng, int mark, int obj)
        => eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == obj).Sum(d => d.Amount);

    /// <summary>Magic scenario: Path of Mettle enters with a first striker and a bear on my side and a haste creature and a bear on the
    /// opponent's: each bear takes 1, the first striker and the haste creature take none; one damage group (the bears are dealt
    /// damage at once).</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_EntersDamagesEachCreatureWithoutTheFourKeywords()
    {
        var eng = Game(38101, new[] { (0, new[] { "b3_pm_bear", "b3_pm_fs" }), (1, new[] { "b3_pm_bear", "b3_pm_haste" }) }, "b3_pm_scorch");
        int b0 = One(eng, "b3_pm_bear"), fs = One(eng, "b3_pm_fs"), b1 = One(eng, "b3_pm_bear", 1), hs = One(eng, "b3_pm_haste", 1);
        int mark = eng.Log.Count;
        CostModifierTests.FetchOnto(eng, 0, new[] { "b3_pm_scorch" });
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, DamageTo(eng, mark, b0), "my bear takes 1");
        Assert.Equal(1, DamageTo(eng, mark, b1), "the opponent's bear takes 1");
        Assert.Equal(0, DamageTo(eng, mark, fs), "first strike: none");
        Assert.Equal(0, DamageTo(eng, mark, hs), "haste: none");
        var dealt = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == b0 || d.RecipientObjectId == b1).ToList();
        Assert.Equal(2, dealt.Count, "two damage events");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Magic scenario: attack with a first striker and a plain bear: no trigger (only one has a listed keyword). Next turn,
    /// attack with a first striker and a vigilance creature: one trigger. Ablation AtLeastIgnored: the first attack triggers.</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_AttackWithAtLeastTwo_Threshold()
    {
        void Run()
        {
            var eng = Game(38102, new[] { (0, new[] { "b3_pm_watch", "b3_pm_fs", "b3_pm_vig", "b3_pm_bear" }) });
            int fs = One(eng, "b3_pm_fs"), vig = One(eng, "b3_pm_vig"), bear = One(eng, "b3_pm_bear");
            Attack(eng, fs, bear);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(0, eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == "b3_pm_watch"), "one qualifying attacker: no trigger");
            TestHelpers.FinishCombat(eng);
            Attack(eng, fs, vig);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == "b3_pm_watch"), "two qualifying attackers: one trigger");
            TestHelpers.FinishCombat(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.AtLeastIgnored;
        try { Fails(Run, "ablation: at least N ignored"); }
        finally { GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.None; }
    }

    /// <summary>Activate the tower at the main phase after combat; returns the log mark before activating.</summary>
    private static int Activate(GameEngine eng)
    {
        TestHelpers.FinishCombat(eng);
        Assert.True(eng.State.Step == TurnStep.Main2 && eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "setup: player 0's second main phase");
        int mark = eng.Log.Count;
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, "b3_pm_tower")), "activate the tower");
        TestHelpers.ResolveAll(eng);
        return mark;
    }

    /// <summary>Magic scenario (Metzali ruling 2018-01-19: not targeting): a hexproof creature attacked alone; the tower destroys it.
    /// A creature that did not attack is not among the choices.</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_RandomDestroy_HitsHexproof_SkipsNonAttackers()
    {
        var eng = Game(38103, new[] { (0, new[] { "b3_pm_tower", "b3_pm_hex", "b3_pm_bear" }) });
        int hex = One(eng, "b3_pm_hex"), bear = One(eng, "b3_pm_bear");
        Attack(eng, hex);
        int mark = Activate(eng);
        var pick = eng.Log.Skip(mark).OfType<RandomChosenEvent>().Single();
        Assert.Equal(hex, pick.Chosen, "the attacker is chosen");
        Assert.True(pick.Among.SequenceEqual(new[] { hex }), "the bear did not attack: not among the choices");
        Assert.False(OnField(eng, hex), "hexproof does not stop it");
        Assert.True(OnField(eng, bear), "the bear stays");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Magic scenario: an indestructible creature attacked; the tower chooses it and it survives.</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_RandomDestroy_IndestructibleSurvives()
    {
        var eng = Game(38104, new[] { (0, new[] { "b3_pm_tower", "b3_pm_ind" }) });
        int ind = One(eng, "b3_pm_ind");
        Attack(eng, ind);
        int mark = Activate(eng);
        Assert.Equal(ind, eng.Log.Skip(mark).OfType<RandomChosenEvent>().Single().Chosen, "chosen");
        Assert.True(OnField(eng, ind), "indestructible: not destroyed");
        CostModifierTests.Finish(eng);
    }

    /// <summary>I8: the pick is the game's seeded stream's next value, and the logged stream state is where the stream moved to.
    /// Ablation RandomFreshStream (a fresh stream, the game's not moved) fails it.</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_RandomPick_IsTheSeededStreamsNext()
    {
        void Run()
        {
            var eng = Game(38105, new[] { (0, new[] { "b3_pm_tower", "b3_pm_hex", "b3_pm_bear" }) });
            int hex = One(eng, "b3_pm_hex"), bear = One(eng, "b3_pm_bear");
            Attack(eng, hex, bear);
            TestHelpers.FinishCombat(eng);
            var before = eng.State.Rng;
            int mark = eng.Log.Count;
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, "b3_pm_tower")), "activate the tower");
            TestHelpers.ResolveAll(eng);
            var pick = eng.Log.Skip(mark).OfType<RandomChosenEvent>().Single();
            Assert.Equal(2, pick.Among.Length, "both attackers are choices");
            var (v, next) = before.NextInt(2);
            Assert.Equal(pick.Among[v], pick.Chosen, "the stream's next value picks");
            Assert.Equal(next.S, pick.NewRngS, "the logged stream state is the moved stream");
            Assert.False(OnField(eng, pick.Chosen), "the chosen creature is destroyed");
            Assert.True(OnField(eng, pick.Chosen == hex ? bear : hex), "the other stays");
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.RandomFreshStream;
        try { Fails(Run, "ablation: a fresh stream"); }
        finally { GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.None; }
    }

    /// <summary>Q6: the eachCreatureOpponentsControl shorthand on an activated ability at v0.27 takes the general each path: the
    /// opponent's creatures take 1, mine none.</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_ActivatedEachAlias()
    {
        var eng = Game(38106, new[] { (0, new[] { "b3_pm_pinger", "b3_pm_bear" }), (1, new[] { "b3_pm_bear", "b3_pm_haste" }) });
        int mine = One(eng, "b3_pm_bear"), b1 = One(eng, "b3_pm_bear", 1), hs = One(eng, "b3_pm_haste", 1);
        TestHelpers.GoToMainFor(eng, 0);
        int mark = eng.Log.Count;
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, One(eng, "b3_pm_pinger")), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, DamageTo(eng, mark, b1), "opponent's bear");
        Assert.Equal(1, DamageTo(eng, mark, hs), "opponent's haste creature");
        Assert.Equal(0, DamageTo(eng, mark, mine), "mine: none");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The new fields are v0.27: at v0.26 each card is refused (the checker names the field or value).</summary>
    [MtgTest]
    public static void Test_B3_PathOfMettle_VersionGates_026()
    {
        foreach (var (id, json) in new[] { ("b3_pm_scorch", Scorch), ("b3_pm_watch", Watch), ("b3_pm_tower", Tower), ("b3_pm_pinger", Pinger) })
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.26\",\"cards\":[" + json + "]}").All.Single();
            Assert.False(d.Supported, id + " is refused at 0.26");
        }
    }
}
