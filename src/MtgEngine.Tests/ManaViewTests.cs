// PlayerApi 1.38.0 (D124; ruling ENGINE-2026-12-31-screen-facts, parts 1 to 3): what each permanent makes, floating mana, and how much more a player could make.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using Abl = MtgEngine.GameEngine.ManaViewAblation;

namespace MtgEngine.Tests;

/// <summary>The cards are real ones (data/screen-facts.json, as compiled). The oracle is the engine itself: every order of every mana ability is played out on a copy, and the facts are held
/// against the most mana any of them ends with.</summary>
public static class ManaViewTests
{
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase? _db;
    private static CardDatabase Build()
    {
        var all = TriggerLineTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in TokenBench.Build().All) all.TryAdd(d.Id, d);
        foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "screen-facts.json"))).All) { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static GameEngine Board(params string[] mine) => BoardOn(Db(), 21, new[] { 0, 0, 0 }, mine.Select(id => (0, id)).ToArray(), Array.Empty<string>());
    private static string Letters(IEnumerable<ManaColor> cs) => string.Concat(cs.Select(c => "WUBRGC"[(int)c]));
    /// <summary>"RW now": the colours, and whether it could be used; "-": no mana ability.</summary>
    private static string Each(GameEngine eng, int id, int seat = 0) => eng.ViewFor(seat).Battlefield.Single(p => p.ObjectId == id).Mana is { } m ? Letters(m.Colors) + (m.Usable ? " now" : "") : "-";
    /// <summary>"2: W1 R2": the total, then each colour; a + for "at least".</summary>
    private static string More(GameEngine eng, int of = 0, int seat = 0) => eng.ViewFor(seat).Seats[of].MoreMana is not { } m ? "-"
        : $"{m.Total}{(m.AtLeast ? "+" : "")}:" + string.Concat(Enum.GetValues<ManaColor>().Where(c => m.ForColor(c) > 0).Select(c => $" {"WUBRGC"[(int)c]}{m.ForColor(c)}")) + (m.ColorsAtLeast ? "+" : "");
    private static void With(Abl off, Action run) { GameEngine.TestManaViewAblation = off; try { run(); } finally { GameEngine.TestManaViewAblation = Abl.None; } }

    // ------------------------------------------------------------------ the oracle
    /// <summary>Everything the seat can reach with its mana abilities alone, on copies of the game: the most mana, and the most of each colour. The seat holds priority.</summary>
    internal static (int Total, int[] Colors, int States) Reach(GameEngine eng, int limit = 6000)
    {
        int total = 0; var by = new int[6]; var seen = new HashSet<string>(); var todo = new Stack<GameEngine>(); todo.Push(eng);
        while (todo.Count > 0 && seen.Count < limit)
        {
            var e = todo.Pop(); var q = e.Pending!; int p = q.PlayerIndex;
            void Next(DecisionResponse r) { var f = e.TestFork(); if (f.SubmitDecision(r).Ok) todo.Push(f); }
            switch (q)
            {
                case PriorityActionRequest pr:
                    var pool = e.State.Players[p].Mana; var flat = pool.Flatten(_ => true);
                    if (!seen.Add(System.Text.Json.JsonSerializer.Serialize(pool) + string.Join(",", e.State.Battlefield.Select(id => id + (O(e, id).Tapped ? "t" : ""))) + (e.State.ActivationsThisTurn is { } used ? string.Join(",", used) : "") + e.State.Players[p].Life)) continue;
                    total = Math.Max(total, pool.Total); for (int c = 0; c < 6; c++) by[c] = Math.Max(by[c], flat.ForColor((ManaColor)c));
                    foreach (var a in pr.Available.Where(a => a.IsManaAbility)) Next(new PriorityActionResponse(q.RequestId, p, a.Type, a.CardObjectId, a.AbilityIndex));
                    break;
                case ManaChoiceRequest m: for (int i = 0; i < (m.Combinations?.Length ?? m.Options.Length); i++) Next(new ManaChoiceResponse(q.RequestId, p, i)); break;
                case AbilityManaPaymentRequest a: for (int i = 0; i < a.Options.Length; i++) Next(new AbilityManaPaymentResponse(q.RequestId, p, i)); break;
                case ManaSourcesRequest: break; // paid out of what is there: the other orders tap the sources first
                default: throw new Exception("the oracle has no answer for " + q);
            }
        }
        Assert.True(seen.Count < limit, "setup: too many orders to play out");
        return (total, by, seen.Count);
    }
    /// <summary>The facts against the oracle: the total is right (or not above it when it says "at least"), and no colour is told too low.</summary>
    private static void Hold(GameEngine eng, string at)
    {
        int before = eng.State.Players[0].Mana.Total; var flat = eng.State.Players[0].Mana.Flatten(_ => true);
        var (total, by, _) = Reach(eng); var m = eng.ViewFor(1).Seats[0].MoreMana;
        if (m?.AtLeast == true) Assert.True(m.Total + before <= total, $"{at}: at least {m.Total}, and {total - before} can be made"); else Assert.Equal(total - before, m?.Total ?? 0, at);
        for (int c = 0; c < 6; c++) if (m?.ColorsAtLeast != true) Assert.True(by[c] <= flat.ForColor((ManaColor)c) + (m?.ForColor((ManaColor)c) ?? 0), $"{at}: {(ManaColor)c} told as {m?.ForColor((ManaColor)c) ?? 0}, and {by[c]} is possible");
    }

    private static readonly string[] Pool =
    {
        "battlefield_forge", "boros_signet", "dimir_signet", "azorius_signet", "llanowar_elves", "mana_confluence", "horizon_canopy", "cascade_bluffs", "rugged_prairie", "fetid_heath", "ancient_ziggurat", "crystal_vein",
        "sol_ring", "gilded_lotus", "boros_garrison", "haven_of_the_spirit_dragon", "crypt_of_the_eternals", "celestial_prism", "implements_of_sacrifice", "mardu_devotee", "blood_vassal", "morgue_toad", "ancient_tomb", "desolate_mire",
        "sultai_banner", "riverpyre_verge", "wild_cantor", "chromatic_star", "courier_s_briefcase", "interplanar_beacon", "standing_stones", "plateau", "arena_of_glory", "exotic_orchard",
    };
    /// <summary>Forty boards of four such cards drawn at random, some tapped, some with mana already in the pool and little life: every order is played out. One a step wrong anywhere fails here.</summary>
    [MtgTest] public static void Test_ManaView_EveryOrderPlayedOut() { int unsure = Boards(11, 40, 4); Assert.True(unsure <= 8, $"{unsure} of 40 boards say 'at least'"); }
    internal static int Boards(int seed, int count, int size)
    {
        var rng = new Random(seed); int unsure = 0;
        for (int n = 0; n < count; n++)
        {
            var mine = Enumerable.Range(0, size).Select(_ => Pool[rng.Next(Pool.Length)]).ToArray(); var eng = Board(mine);
            foreach (int id in eng.State.Battlefield) if (O(eng, id).ControllerIndex == 0) eng.TestFact(new ObjectTappedEvent(0, id, rng.Next(6) == 0), true);
            if (rng.Next(3) == 0) eng.TestSetLife(0, 1);
            if (rng.Next(3) == 0) eng.TestFact(new ManaAddedEvent(0, 0, (ManaColor)rng.Next(6), 1), true);
            Again(eng); if (eng.ViewFor(0).Seats[0].MoreMana?.AtLeast == true) unsure++;
            Hold(eng, $"board {n}: {string.Join(", ", mine)}");
        }
        return unsure;
    }
    /// <summary>In the random games: what the engine offers the player asked now is what the facts say is usable, and the plans it makes for payments never have more mana than the facts tell.</summary>
    internal static void FactsHold(GameEngine eng, PriorityActionRequest pr)
    {
        var v = eng.ViewFor((pr.PlayerIndex + 1) % eng.State.Players.Length); var more = v.Seats[pr.PlayerIndex].MoreMana; int life = v.Seats[pr.PlayerIndex].Life;
        var offered = pr.Available.Where(a => a.IsManaAbility && (a.Payable || a.Affordable)).Select(a => a.CardObjectId).ToHashSet();
        foreach (var p in v.Battlefield)
            if (p.Controller == pr.PlayerIndex && p.Mana is { Usable: true } && !offered.Contains(p.ObjectId)) throw new Exception($"{p.DefinitionId} is told as usable for mana, and isn't on offer");
            else if (p.Controller == pr.PlayerIndex && p.Mana is not { Usable: true } && offered.Contains(p.ObjectId) && p.Mana is not { Colors.IsEmpty: true } && life > 5) throw new Exception($"{p.DefinitionId} is on offer for mana, and told as not usable");
        int planned = eng.TestPlannedMana(pr);
        if (life > 5 + v.Battlefield.Length && planned > (more?.Total ?? 0)) throw new Exception($"a payment could plan {planned} mana, and {more?.Total ?? 0} is told");
        if (v.Battlefield.Any(p => p.Controller == pr.PlayerIndex && p.Mana is { Usable: true }) != (more != null) && more is not { AtLeast: true }) throw new Exception("the permanents and the player's number disagree");
    }
    /// <summary>The offer is made again for the board as it is now.</summary>
    private static void Again(GameEngine eng)
    {
        const System.Reflection.BindingFlags In = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(GameEngine).GetProperty("Pending")!.SetValue(eng, null); typeof(GameEngine).GetMethod("EmitPriorityRequest", In, Type.EmptyTypes)!.Invoke(eng, null);
    }

    // ------------------------------------------------------------------ one permanent, one fact
    /// <summary>A land of two colours counts once in the total and once under each colour (and the colourless it makes instead); tapped, it still shows its colours.</summary>
    [MtgTest] public static void Test_ManaView_TwoColourLand()
    {
        var eng = Board("battlefield_forge", "plateau"); int forge = One(eng, "battlefield_forge", 0);
        Assert.Equal("WRC now", Each(eng, forge)); Assert.Equal("2: W2 R2 C1", More(eng)); Hold(eng, "two lands");
        eng.TestFact(new ObjectTappedEvent(0, forge, true)); PassTo(eng, 0);
        Assert.Equal("WRC", Each(eng, forge), "tapped"); Assert.Equal("1: W1 R1", More(eng));
        Assert.Equal("1: W1 R1", More(eng, 0, 2), "an opponent reads the same"); Assert.Equal("-", More(eng, 1), "nothing on the other side");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Command Tower and Arcane Signet make the commander's colours (903.4f), and nothing without a commander.</summary>
    [MtgTest] public static void Test_ManaView_CommandTower()
    {
        var with = BoardOn(Db(), 21, new[] { 0, 0 }, new[] { (0, "command_tower"), (0, "arcane_signet"), (0, "sol_ring") }, Array.Empty<string>(), new List<List<string>> { new() { "boros_garrison_general" }, new() }.Select(l => l.Where(x => Db().TryGet(x, out _)).ToList()).ToList());
        Assert.Equal("", Each(with, One(with, "command_tower", 0)), "no commander, no colour"); Assert.Equal("2: C2", More(with));
        var frodo = Db().Get("frodo_determined_hero");
        var eng = BoardOn(Db(), 21, new[] { 0, 0 }, new[] { (0, "command_tower"), (0, "arcane_signet"), (0, "sol_ring") }, Array.Empty<string>(), new List<List<string>> { new() { frodo.Id }, new() });
        string his = Letters(EffectHooks.CommanderIdentity(0, eng.State, eng.Cards)!.Value);
        Assert.True(his.Length > 0, "setup: a commander with colours"); Assert.Equal(his + " now", Each(eng, One(eng, "command_tower", 0))); Assert.Equal(4, eng.ViewFor(1).Seats[0].MoreMana!.Total); Hold(eng, "the Tower");
    }

    /// <summary>A Treasure: any colour, once, by leaving; many Treasures are one group (I25) and each says the same.</summary>
    [MtgTest] public static void Test_ManaView_Treasures()
    {
        var eng = Board("plateau"); string treasure = Db().All.First(d => d.Name == "Treasure").Id; TokenBench.Make(eng, treasure, 40);
        Assert.Equal("41: W41 U40 B40 R41 G40", More(eng)); Assert.True(TokenGroups.Of(eng.State) != null, "setup: they are grouped");
        var views = eng.ViewFor(1).Battlefield.Where(p => p.IsToken).ToList(); Assert.True(views.Count == 40 && views.All(v => Letters(v.Mana!.Colors) == "WUBRG" && v.Mana.Usable), "every one of them");
        int one = eng.State.Battlefield.Last(); eng.TestFact(new ObjectTappedEvent(0, one, true));
        Assert.Equal("WUBRG", Each(eng, one), "a tapped one can't pay {T}"); Assert.Equal(40, eng.ViewFor(0).Seats[0].MoreMana!.Total);
    }

    /// <summary>302.6: a mana creature that came this turn can't tap, and then can.</summary>
    [MtgTest] public static void Test_ManaView_SummoningSickness()
    {
        var eng = Board("llanowar_elves"); int elf = One(eng, "llanowar_elves", 0);
        Assert.Equal("G", Each(eng, elf), "came this turn"); Assert.Equal("-", More(eng));
        With(Abl.AlwaysUsable, () => Assert.Equal("1: G1", More(eng), "ablation: sickness ignored"));
        LeaveForced.Until(eng, e => e.State.TurnNumber >= 7 && LeaveForced.PriorityFor(e, 0, true));
        Assert.Equal("G now", Each(eng, elf), "a turn later"); Assert.Equal("1: G1", More(eng));
    }

    /// <summary>A Signet turns one mana into two: with a land to pay for it the total is two, alone it is none. Two of them and a land: three.</summary>
    [MtgTest] public static void Test_ManaView_Signets()
    {
        var alone = Board("boros_signet"); Assert.Equal("WR", Each(alone, One(alone, "boros_signet", 0)), "nothing to pay {1} with"); Assert.Equal("-", More(alone));
        var eng = Board("boros_signet", "dimir_signet", "sol_ring");
        Assert.Equal("WR now", Each(eng, One(eng, "boros_signet", 0))); Assert.Equal("4: W1 U1 B1 R1 C2", More(eng)); Hold(eng, "two Signets and a Ring");
        With(Abl.CostIgnored, () => Assert.Equal("6: W1 U1 B1 R1 C2", More(eng), "ablation: what they cost isn't taken off"));
    }

    /// <summary>Life pays for some mana (119.4) and some hurts: with 2 life one of two Canopies counts, and at 1 life neither, nor the Tomb: the player would have lost (704.5a).</summary>
    [MtgTest] public static void Test_ManaView_Life()
    {
        var eng = Board("horizon_canopy", "horizon_canopy", "ancient_tomb"); int tomb = One(eng, "ancient_tomb", 0);
        Assert.Equal("4: W2 G2 C2", More(eng)); eng.TestSetLife(0, 2); Again(eng);
        Assert.Equal("1: W2 G2", More(eng), "each colour by itself"); Assert.Equal("C", Each(eng, tomb)); Hold(eng, "2 life");
        eng.TestSetLife(0, 1); Again(eng); Assert.Equal("-", More(eng));
    }

    /// <summary>What can't be known is told as the lowest: an ability with no end to its uses.</summary>
    [MtgTest] public static void Test_ManaView_AtLeast()
    {
        var eng = Board("energy_refractor", "sol_ring", "sol_ring"); // {2}: add one mana of any color
        Assert.Equal("4: W1 U1 B1 R1 G1 C4+", More(eng)); Assert.True(eng.ViewFor(0).Seats[0].MoreMana is { AtLeast: false, ColorsAtLeast: true }, "the total is sure: it never makes more than it takes");
    }

    /// <summary>0.3.90: at 1 life Horizon Canopy counts for nothing, but the life Pristine Talisman gives first pays for it: "at least". With life enough, or without the Talisman, the number is sure.</summary>
    [MtgTest] public static void Test_ManaView_LifeFromMana()
    {
        var eng = Board("pristine_talisman", "horizon_canopy"); Assert.Equal("2: W1 G1 C1", More(eng), "life enough");
        eng.TestSetLife(0, 1); PassTo(eng, 0); Assert.Equal("1+: C1+", More(eng), "one for certain, and the Talisman's life pays for the other"); Assert.True(eng.ViewFor(1).Seats[0].MoreMana is { AtLeast: true, ColorsAtLeast: true });
        int canopy = One(eng, "horizon_canopy", 0); eng.TestFact(new ObjectTappedEvent(0, canopy, true)); PassTo(eng, 0); Assert.Equal("1: C1", More(eng), "a tapped one pays for nothing");
        var alone = Board("horizon_canopy", "sol_ring"); alone.TestSetLife(0, 1); PassTo(alone, 0); Assert.Equal("2: C2", More(alone), "no life to come");
    }

    /// <summary>106.4a: every seat's floating mana is public, by colour, with the restricted mana marked; what a payment leaves stays there.</summary>
    [MtgTest] public static void Test_ManaView_FloatingMana()
    {
        var eng = BoardOn(Db(), 21, new[] { 0, 0, 0 }, new[] { (0, "haven_of_the_spirit_dragon"), (0, "sol_ring") }, new[] { "mind_stone" }); int haven = One(eng, "haven_of_the_spirit_dragon", 0);
        Assert.Equal(null, eng.ViewFor(1).Seats[0].ManaPool, "none yet");
        int stone = Put(eng, 0, "mind_stone", Zone.Hand); PassTo(eng, 0);
        var ring = ((PriorityActionRequest)eng.Pending!).Available.Single(a => a.CardObjectId == One(eng, "sol_ring", 0) && a.IsManaAbility);
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, ring.Type, ring.CardObjectId, ring.AbilityIndex)));
        var any = ((PriorityActionRequest)eng.Pending!).Available.Last(a => a.CardObjectId == haven && a.IsManaAbility);
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, any.Type, haven, any.AbilityIndex)));
        if (eng.Pending is ManaChoiceRequest mc) Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, mc.Options.IndexOf(ManaColor.Red))));
        for (int seat = 0; seat < 3; seat++)
        {
            var pool = eng.ViewFor(seat).Seats[0].ManaPool!;
            Assert.Equal(2, pool.Colorless, $"seat {seat}: the Ring's"); var pile = pool.Tagged.Single();
            Assert.True(pile is { Color: ManaColor.Red, Count: 1, Restricted: true, Kept: false }, $"seat {seat}: one red for Dragons only");
        }
        Assert.Equal("-", More(eng), "all used"); Assert.Equal(null, eng.ViewFor(0).Seats[1].ManaPool);
        eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Green, 1)); PassTo(eng, 0);
        TestHelpers.Cast(eng, 0, stone); // {2} of the three plain mana
        while (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
        Assert.Equal(2, eng.ViewFor(2).Seats[0].ManaPool!.Total, "after paying {2} out of four"); Assert.Equal(1, eng.ViewFor(2).Seats[0].ManaPool!.Tagged.Length, "the red is still there");
        CostModifierTests.Finish(eng);
    }

    /// <summary>P2: whatever an opponent holds, their numbers are the same; what they show changes only with public things.</summary>
    [MtgTest] public static void Test_ManaView_NothingFromAHand()
    {
        var eng = BoardOn(Db(), 21, new[] { 0, 0, 0 }, new[] { (0, "mana_confluence"), (0, "boros_signet"), (0, "exotic_orchard") }, new[] { "murder", "sol_ring" }); var before = eng.ViewFor(1); string all = PlayerSurfaceTests.Canon(before);
        var rng = new Random(3); bool changed = false;
        for (int i = 0; i < 20; i++)
        {
            var other = eng.TestFork(PlayerSurfaceTests.Permute(eng.State, 1, rng));
            Assert.Equal(all, PlayerSurfaceTests.Canon(other.ViewFor(1)), "another hand, the same view");
            With(Abl.HandCounts, () => changed |= PlayerSurfaceTests.Canon(other.ViewFor(1)) != PlayerSurfaceTests.Canon(eng.ViewFor(1)));
        }
        Assert.True(changed, "ablation: a number that looks into the hand is caught");
    }

    /// <summary>I24, I4: a view changes nothing, and a game rebuilt from its log tells the same.</summary>
    [MtgTest] public static void Test_ManaView_ChangesNothing_AndReplays()
    {
        var eng = Board("horizon_canopy", "boros_signet", "gilded_lotus"); var s = eng.State; int events = eng.Log.Count; var q = eng.Pending;
        string v = PlayerSurfaceTests.Canon(eng.ViewFor(1));
        Assert.True(ReferenceEquals(s, eng.State) && events == eng.Log.Count && ReferenceEquals(q, eng.Pending), "nothing moved");
        var again = eng.TestFork(GameEngine.RebuildFromLog(eng.Log.ToList())); Assert.Equal(v, PlayerSurfaceTests.Canon(again.ViewFor(1)), "from the log");
    }
}
