using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"Attacks each combat if able" (508.1d) as a card's own ability, and the roll of every player after which a creature can't attack the opponents with the highest result (508.1c, 706): Chaos Dragon
/// (D117; ruling ENGINE-2026-12-26-chaos-dragon-wording). [wotc] = a Wizards ruling with its date. Every scenario ends with ValidateState and replay (Done).</summary>
public static class AttackDutyTests
{
    internal const string Dragon = "chaos_dragon", Ogre = "headlong_ogre", DragonFile = "attackduty-chaos-dragon", OgreFile = "attackduty-headlong-ogre";
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = Db2().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { DragonFile, OgreFile, "class-barbarian" }.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.49\",\"cards\":[" + C("d_rolls", "Enchantment", "{0}", ",\"abilities\":[" + Gain("rollsDice", "{\"controller\":\"you\",\"of\":\"any\"}", 1) + "]") + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    /// <summary>Player 0's main phase; what is listed has been there since before this turn, and the Dragons (haste) are put there now.</summary>
    private static GameEngine Table(int players, int dragons, params (int P, string Id)[] perms)
    {
        var eng = BoardOn(Db(), 117, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, new[] { Dragon }); Rested(eng);
        for (int i = 0; i < dragons; i++) Put(eng, 0, Dragon);
        return eng;
    }
    /// <summary>The next dice show these, in the order they are rolled; then the attack is asked for, unless nobody can attack.</summary>
    private static GameEngine Rolled(GameEngine eng, params int[] results) { StackCopyTests.Rig(eng, 20, results); LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest || e.State.Step > TurnStep.DeclareAttackers); return eng; }
    private static void Goaded(GameEngine eng, int id, params int[] by) { foreach (int p in by) eng.TestFact(new PermanentGoadedEvent(0, id, p)); }
    private static void With(AttackDuties.Ablation a, Action run) { AttackDuties.TestAblation = a; try { run(); } finally { AttackDuties.TestAblation = 0; } }
    /// <summary>The scenario holds, and fails with this part of the rule taken out.</summary>
    private static void Holds(AttackDuties.Ablation without, Action run) { run(); With(without, () => B1ProtectionTests.Fails(run, without.ToString())); }
    private static string Where(GameEngine eng, AttackAssignment a) => a.PlaneswalkerId is int w ? "w" + O(eng, w).ControllerIndex : a.DefenderPlayerIndex.ToString();

    /// <summary>Every way these creatures can be sent, each tried in a copy of the game: "-" home, a player, "w1" player 1's planeswalker. The accepted ones, in order; the offer's own suggestion is accepted, and what a creature isn't offered is refused.</summary>
    private static string Legal(GameEngine eng, params int[] ids)
    {
        if (eng.Pending is not DeclareAttackersRequest q) return "not asked";
        var places = Enumerable.Range(1, eng.State.Players.Length - 1).Select(p => (Name: p.ToString(), To: (Func<int, AttackAssignment>)(c => At(c, p))))
            .Concat(eng.State.Battlefield.Where(x => Planeswalkers.Is(O(eng, x), eng.State, eng.Cards) && EffectHooks.DerivedController(O(eng, x), eng.State, eng.Cards) != 0).Select(w => (Name: "w" + EffectHooks.DerivedController(O(eng, w), eng.State, eng.Cards), To: (Func<int, AttackAssignment>)(c => To(eng, c, w)))))
            .Prepend((Name: "-", To: c => At(c, -1))).ToList();
        IEnumerable<ImmutableArray<int>> Ways(int n) => n == 0 ? new[] { ImmutableArray<int>.Empty } : Ways(n - 1).SelectMany(w => Enumerable.Range(0, places.Count).Select(i => w.Add(i)));
        var ok = new List<string>();
        foreach (var way in Ways(ids.Length))
        {
            var with = way.Select((p, i) => places[p].To(ids[i])).Where(a => a.DefenderPlayerIndex >= 0).ToImmutableArray(); var e = eng.TestFork(); var r = e.SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, with));
            bool offered = with.All(a => q.LegalAttackers.FirstOrDefault(o => o.CreatureId == a.AttackerId) is { } o && (a.PlaneswalkerId is int w ? o.Planeswalkers?.Any(x => x.ObjectId == w) == true : o.CanAttackPlayerIndices.Contains(a.DefenderPlayerIndex)));
            if (r.Ok) { ok.Add(string.Join("+", way.Select(p => places[p].Name))); Assert.True(offered, "accepted, so offered: " + ok[^1]); }
        }
        if (q.Suggested is { } s) Ok(eng.TestFork().SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, s)));
        return string.Join(" ", ok);
    }
    private static void Case(string what, string legal, GameEngine eng) { Assert.Equal(legal, Legal(eng, All(eng, Dragon, 0).ToArray()), what); AfterCombat(eng); Done(eng); }

    // ------------------------------------------------------------------ the requirement (508.1d)
    [MtgTest]
    public static void Test_LoadsAndSays()
    {
        string says(string f) { var db = DslLoader.LoadFromJson(AuraTests.Shape(f)); return Describe.Card(db.All.First(), db); }
        Assert.True(says(OgreFile).Contains("Headlong Ogre attacks each combat if able.", StringComparison.Ordinal), says(OgreFile));
        foreach (string part in new[] { "Chaos Dragon attacks each combat if able.", "At the beginning of combat on your turn, each player rolls a d20. If one or more opponents had the highest result, Chaos Dragon can't attack those players or planeswalkers they control this combat." })
            Assert.True(says(DragonFile).Contains(part, StringComparison.Ordinal), says(DragonFile));
        foreach (string f in new[] { DragonFile, OgreFile }) { string json = AuraTests.Shape(f), card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(); var oracle = new ManifestOracle(DslCapabilities.ToJson());
            Assert.True(oracle.Check(card, "0.49").Supported && !oracle.Check(card, "0.48").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.49\"", "\"0.48\"")).All.First().Supported, f + ": from v0.49"); Assert.True(CheckCard.RunJson(json).Contains("\"pass\"", StringComparison.Ordinal), f); }
    }

    /// <summary>The loader and the oracle agree about every one-word change of both cards.</summary>
    [MtgTest]
    public static void Test_Mutations_LoaderAgreesWithOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>(); int n = 0, refused = 0;
        string[] words = { "each", "target", "player", "any", "permanent", "you", "opponents", AttackDuties.Highest, AttackDuties.Node, AttackDuties.IfAble, AttackDuties.ThisCombat, "untilEndOfTurn", "whileSourceRemains", "rollDice", "cantCast", "attackLimit", "beginningOfCombat" };
        foreach (string file in new[] { DragonFile, OgreFile })
            foreach (var (card, _) in BatchE7aTests.Mutants(System.Text.Json.JsonDocument.Parse(AuraTests.Shape(file)).RootElement.GetProperty("cards")[0].GetRawText(), words, everywhere: true))
            {
                bool loads; try { loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + card + "]}").All.First().Supported; } catch (Exception) { loads = false; }
                bool says = oracle.Check(card, "0.49").Supported; n++; if (!loads) refused++; if (loads != says) wrong.Add($"loader {loads}, oracle {says}: {card}");
            }
        Console.WriteLine($"  {n} changed cards, {refused} refused"); Assert.True(n > 100 && refused > 50, "it changed something"); Assert.True(wrong.Count == 0, $"{wrong.Count}: " + string.Join("\n", wrong.Take(5)));
    }

    /// <summary>508.1d: it must attack someone, anyone; tapped, or with a price on every attack (508.1h), it needn't; without its abilities it needn't, and a copy must (707.2). The reason says so.</summary>
    [MtgTest]
    public static void Test_IfAble_WhenItMust()
    {
        void Ogres(string what, string legal, (int, string)[] more, Action<GameEngine, int>? then = null)
        {
            var eng = Table(3, 0, more.Append((0, Ogre)).Append((0, "z_big")).ToArray()); int o = One(eng, Ogre, 0); then?.Invoke(eng, o); var q = Declares(eng, 0); Assert.Equal(legal, Legal(eng, o), what);
            var a = q.LegalAttackers.FirstOrDefault(x => x.CreatureId == o); Assert.Equal(!legal.Contains('-'), a?.MustAttack != null, what + ": the offer"); if (a?.MustAttack != null) No(eng.TestFork().SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, ImmutableArray<AttackAssignment>.Empty)), "attacks each combat if able", what);
            AfterCombat(eng); Done(eng);
        }
        var none = Array.Empty<(int, string)>();
        Ogres("able", "1 2", none); Ogres("at a planeswalker", "1 2 w1", new[] { (1, W5) }); Ogres("tapped", "-", none, (e, o) => e.TestFact(new ObjectTappedEvent(0, o, true)));
        Ogres("one costs", "1 2", new[] { (1, Prison) }); Ogres("both cost", "- 1 2", new[] { (1, Prison), (2, Prison) });
        Ogres("goaded by 1", "2", none, (e, o) => Goaded(e, o, 1)); Ogres("goaded by both", "1 2", none, (e, o) => Goaded(e, o, 1, 2));
        Ogres("goaded by 1, 2 costs", "1 2", new[] { (2, Prison) }, (e, o) => Goaded(e, o, 1));
        Ogres("no abilities", "- 1 2", none, (e, o) => e.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, o, O(e, o).DefinitionId, "removeAllAbilities", 0, 0, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(o), CreatedTurn: e.State.TurnNumber)));
        var eng = Table(2, 0, (0, Bear), (0, Helm)); Assert.Equal("- 1", Legal(Asks(eng), One(eng, Bear, 0)), "another creature is free"); AfterCombat(eng); Done(eng);
        eng = Table(2, 0, (0, Ogre), (0, Helm)); Attach(eng, One(eng, Helm, 0), One(eng, Ogre, 0)); Asks(eng); Assert.Equal("1+1", Legal(eng, All(eng, Ogre, 0).ToArray()), "its copy, a token with haste"); AfterCombat(eng); Done(eng);
    }
    private static GameEngine Asks(GameEngine eng) { Declares(eng, 0); return eng; }

    // ------------------------------------------------------------------ the roll and the restriction (706, 508.1c)
    /// <summary>[wotc] 2021-07-23: each player rolls, in turn order (101.4), and you alone with the highest result bar nobody. Every opponent with the highest is barred, tied with another or with you.</summary>
    [MtgTest]
    public static void Test_Roll_EveryTie()
    {
        void Run(AttackDuties.Ablation without, params (string What, string Legal, int[] Rolls)[] cases) => Holds(without, () => { foreach (var (what, legal, rolls) in cases) Case(what, legal, Rolled(Table(rolls.Length, 1), rolls)); });
        Run(AttackDuties.Ablation.OneOfTheTied, ("two opponents on top", "3", new[] { 5, 20, 20, 3 }), ("all four", "not asked", new[] { 7, 7, 7, 7 }));
        Run(AttackDuties.Ablation.OwnRollIgnored, ("you alone", "1 2 3", new[] { 20, 5, 3, 5 }), ("you alone, two players", "1", new[] { 2, 1 }));
        foreach (var (what, legal, rolls) in new[] { ("you and one opponent", "2 3", new[] { 20, 20, 5, 3 }), ("one opponent alone", "1 3", new[] { 5, 3, 19, 1 }), ("the only opponent", "not asked", new[] { 1, 2 }) }) Case(what, legal, Rolled(Table(rolls.Length, 1), rolls));
        var eng = Rolled(Table(4, 1), 5, 20, 20, 3); int d = One(eng, Dragon, 0); var said = eng.Log.OfType<AttackBarredEvent>().Single(); Assert.Equal((d, "1,2", "0:5 1:20 2:20 3:3"), (said.ObjectId, string.Join(",", said.Players), string.Join(" ", eng.Log.OfType<DiceRolledEvent>().TakeLast(4).Select(r => $"{r.PlayerIndex}:{r.Results.Single()}"))), "the facts");
        var q = (DeclareAttackersRequest)eng.Pending!; Assert.Equal(("3", "3"), (string.Join(",", q.LegalAttackers.Single().CanAttackPlayerIndices), string.Join(",", q.LegalAttackers.Single().MustAttack!.Value)), "fewer places"); No(Tries(eng, At(d, 1)), "508.1c", "a barred player");
        int life = Life(eng, 3); Sends(eng, At(d, 3)); AfterCombat(eng); Assert.Equal(life - 4, Life(eng, 3), "it attacked"); Done(eng);
    }

    /// <summary>508.1c before 508.1d: nobody left to attack, tapped, or only for a price: it stays home. Goaded: another player than the goader if it isn't barred from all of them.</summary>
    [MtgTest]
    public static void Test_Restriction_BeforeRequirement()
    {
        Holds(AttackDuties.Ablation.RequirementWins, () => Case("the one player left to attack is barred", "2", Rolled(Table(3, 1), 1, 20, 3)));
        void Goad(string what, string legal, int by, params int[] rolls) { var eng = Table(rolls.Length, 1); Goaded(eng, One(eng, Dragon, 0), by); Case(what, legal, Rolled(eng, rolls)); }
        Goad("goaded by the barred one", "2 3", 1, 1, 20, 5, 3); Goad("goaded; the others are barred", "1", 1, 1, 5, 20, 20); Goad("goaded; one other is barred", "3", 1, 1, 5, 20, 3);
        Case("the only one left costs {2}", "- 2", Rolled(Table(3, 1, (2, Prison)), 1, 20, 3));
        var t = Table(3, 1, (0, "z_big")); t.TestFact(new ObjectTappedEvent(0, One(t, Dragon, 0), true)); Case("tapped", "-", Rolled(t, 1, 20, 3));
        var two = Table(2, 1, (0, "z_big")); Rolled(two, 3, 20); int big = One(two, "z_big", 0); Assert.Equal(("- 1", "-"), (Legal(two, big), Legal(two, One(two, Dragon, 0))), "barred from the only opponent; another creature isn't"); Sends(two); AfterCombat(two); Done(two);
    }

    /// <summary>"Planeswalkers they control": as attackers are declared, whoever controlled it at the roll.</summary>
    [MtgTest]
    public static void Test_Planeswalkers_OfTheBarred()
    {
        Holds(AttackDuties.Ablation.PlaneswalkersIgnored, () => Case("a barred player's", "2 w2", Rolled(Table(3, 1, (1, W5), (2, W3)), 1, 20, 3)));
        foreach (var (from, to, legal) in new[] { (1, 2, "2 w2"), (2, 1, "2") })
        {
            var eng = Table(3, 1, (from, W5)); StackCopyTests.Rig(eng, 20, 1, 20, 3); LeaveForced.Until(eng, e => e.State.Step == TurnStep.BeginningOfCombat && e.Log.OfType<AttackBarredEvent>().Any() && e.Pending is PriorityActionRequest); Steal(eng, One(eng, W5, from), to); Asks(eng);
            Assert.Equal(legal, Legal(eng, One(eng, Dragon, 0)), $"player {to} has it now"); AfterCombat(eng);
        }
    }

    /// <summary>"This combat": a second one in the turn has its own roll; two Dragons have their own results; one that left and came back is a new object (400.7).</summary>
    [MtgTest]
    public static void Test_ThisCombat_ThisDragon()
    {
        Holds(AttackDuties.Ablation.OutlivesCombat, () =>
        {
            var eng = Table(3, 1); eng.TestFact(new ExtraPhaseAddedEvent(0, 0)); int turn = eng.State.TurnNumber, d = One(eng, Dragon, 0); Rolled(eng, 1, 20, 3); Assert.Equal("2", Legal(eng, d), "the first"); Sends(eng, At(d, 2)); eng.TestFact(new ObjectTappedEvent(0, d, false));
            LeaveForced.Until(eng, e => e.State.Step == TurnStep.EndOfCombat); StackCopyTests.Rig(eng, 20, 20, 2, 1); Asks(eng); Assert.Equal((turn, "1 2"), (eng.State.TurnNumber, Legal(eng, d)), "the second: you had the highest"); AfterCombat(eng); Done(eng);
        });
        var g = Rolled(Table(4, 2), 1, 20, 3, 2, 5, 6, 20, 20); var ds = All(g, Dragon, 0); var said = g.Log.OfType<AttackBarredEvent>().ToDictionary(e => e.ObjectId, e => string.Join(",", e.Players)); Assert.Equal("1|2,3", string.Join("|", said.Values.OrderBy(x => x)), "two rolls");
        int first = ds.Single(x => said[x] == "1"), other = ds.Single(x => x != first); Assert.Equal("2+1 3+1", Legal(g, first, other), "each its own"); AfterCombat(g); Done(g);
        g = Table(3, 1); StackCopyTests.Rig(g, 20, 1, 20, 3); LeaveForced.Until(g, e => e.Log.OfType<AttackBarredEvent>().Any() && e.Pending is PriorityActionRequest); g.TestMoveObject(One(g, Dragon, 0), Zone.Hand); Put(g, 0, Dragon); Case("a new object", "1 2", Asks(g));
        g = Table(3, 1); int gone = One(g, Dragon, 0); OnStack(g, Dragon); g.TestMoveObject(gone, Zone.Graveyard); StackCopyTests.Rig(g, 20, 1, 20, 3); int before = g.Log.OfType<DiceRolledEvent>().Count(); AfterCombat(g); Assert.Equal((3, 0), (g.Log.OfType<DiceRolledEvent>().Count() - before, g.Log.OfType<AttackBarredEvent>().Count()), "it left before the roll: rolled, nobody barred"); Done(g);
    }

    /// <summary>A player who left doesn't roll; one who leaves after it stops nothing.</summary>
    [MtgTest]
    public static void Test_Players_WhoLeft()
    {
        var eng = Table(4, 1); eng.LeavePlayer(2); Rolled(eng, 1, 20, 3); Assert.Equal("0,1,3", string.Join(",", eng.Log.OfType<DiceRolledEvent>().TakeLast(3).Select(r => r.PlayerIndex)), "who rolls"); Case("player 2 left before", "3", eng);
        eng = Table(4, 1); StackCopyTests.Rig(eng, 20, 1, 20, 20, 3); LeaveForced.Until(eng, e => e.Log.OfType<AttackBarredEvent>().Any() && e.Pending is PriorityActionRequest); eng.LeavePlayer(1); Case("the barred player left after", "3", Asks(eng));
    }

    /// <summary>706: each roll is the roller's own: the dice one player adds, the trigger of another.</summary>
    [MtgTest]
    public static void Test_Roll_IsEachPlayersOwn()
    {
        var eng = Table(3, 1, (1, "barbarian_class"), (2, "d_rolls")); int[] life = { Life(eng, 0), Life(eng, 1), Life(eng, 2) }; Rolled(eng, 6, 3, 20, 7);
        Assert.Equal("0:6 1:20 2:7", string.Join(" ", eng.Log.OfType<DiceRolledEvent>().TakeLast(3).Select(r => $"{r.PlayerIndex}:{r.Results.Single()}")), "player 1 ignores the lowest of two"); Assert.Equal((0, 0, 1), (Life(eng, 0) - life[0], Life(eng, 1) - life[1], Life(eng, 2) - life[2]), "one trigger, for player 2's own roll");
        Case("player 1 is barred", "2", eng);
    }

    /// <summary>508.1d with 508.1c, creatures that share the one place at a planeswalker (D108): one of two must; the one that obeys more must; those barred from its controller aren't counted.</summary>
    [MtgTest]
    public static void Test_SharedPlaces()
    {
        (int, string)[] shut = { (1, Prison), (2, Prison), (1, Wanderer) };
        var eng = Table(3, 0, shut.Append((0, Ogre)).Append((0, Ogre)).ToArray()); Asks(eng); var two = All(eng, Ogre, 0).ToArray(); var q = (DeclareAttackersRequest)eng.Pending!;
        Assert.Equal((1, 2, true), (q.MustAttackTogether!.Count, q.MustAttackTogether.Creatures.Length, q.LegalAttackers.All(a => a.MustAttack == null)), "one of the two"); string legal = Legal(eng, two); Assert.Equal("-+1 -+2 -+w1 1+- 1+1 1+2 1+w1 2+- 2+1 2+2 2+w1 w1+- w1+1 w1+2", legal, "one of them, anywhere"); No(Tries(eng), "508.1d", "none"); AfterCombat(eng); Done(eng);
        eng = Table(3, 0, shut.Append((0, Ogre)).Append((0, Ogre)).ToArray()); two = All(eng, Ogre, 0).ToArray(); Goaded(eng, two[1], 2); Asks(eng); q = (DeclareAttackersRequest)eng.Pending!; Assert.Equal((true, $"{two[1]}"), (q.MustAttackTogether == null, string.Join(",", q.LegalAttackers.Where(a => a.MustAttack != null).Select(a => a.CreatureId))), "the goaded one obeys more");
        Assert.True(!Legal(eng, two).Split(' ').Any(w => w.EndsWith("+-", StringComparison.Ordinal)), "so it must"); AfterCombat(eng); Done(eng);
        eng = Rolled(Table(3, 1, shut.Append((0, Ogre)).ToArray()), 1, 20, 3); q = (DeclareAttackersRequest)eng.Pending!; int ogre = One(eng, Ogre, 0), dragon = One(eng, Dragon, 0);
        Assert.Equal((true, ogre), (q.MustAttackTogether == null, q.LegalAttackers.Single(a => a.MustAttack != null).CreatureId), "the Dragon can't go there"); Assert.Equal("1+- 1+2 2+- 2+2 w1+- w1+2", Legal(eng, ogre, dragon), "the Ogre must, the Dragon needn't pay"); AfterCombat(eng); Done(eng);
        // two Dragons barred from different players, one place at each of two planeswalkers: each takes the other's
        eng = Rolled(Table(3, 2, (1, Prison), (2, Prison), (1, Wanderer), (2, Wanderer)), 1, 20, 3, 1, 3, 20); q = (DeclareAttackersRequest)eng.Pending!; Assert.Equal((true, 2), (q.MustAttackTogether == null, q.Suggested!.Value.Length), "both have a place"); var ds = All(eng, Dragon, 0).ToArray(); Assert.True(!Legal(eng, ds).Contains('-'), "both must"); AfterCombat(eng); Done(eng);
    }

    /// <summary>I24: a preview from before the roll stops at the hidden roll; asking doesn't change the game.</summary>
    [MtgTest]
    public static void Test_Preview_StopsAtTheRoll()
    {
        var eng = Table(3, 1); int d = One(eng, Dragon, 0); OnStack(eng, Dragon); int n = eng.Log.Count; var pv = PreviewTests.Preview(eng, 0, PreviewTests.Attack(0, new[] { (d, 1) })); Assert.True(!pv.Complete || !pv.Legal, "it doesn't know the dice"); Assert.Equal(n, eng.Log.Count, "nothing happened"); AfterCombat(eng); Done(eng);
    }
}
