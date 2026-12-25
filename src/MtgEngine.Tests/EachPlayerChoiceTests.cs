using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>One question after another, then one thing at once (D108): The Eternal Wanderer's [-4] (one creature kept for each player) and Druid of Purification (each player may choose one to destroy).
/// [wotc] = a Wizards ruling with its date. Every scenario ends with ValidateState and replay (Done).</summary>
public static class EachPlayerChoiceTests
{
    /// <summary>The next question, and its answer; the options and whose they are, for a comparison.</summary>
    private static string Chooses(GameEngine eng, params int[] with)
    {
        LeaveForced.Until(eng, e => e.Pending is ChooseObjectsRequest); var q = (ChooseObjectsRequest)eng.Pending!; Ok(eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, q.PlayerIndex, with.ToImmutableArray()))); return Says(q);
    }
    private static string Says(ChooseObjectsRequest q) => $"p{q.PlayerIndex}{(q.ForPlayer is int f ? $" for p{f}" : "")}: {string.Join(",", q.Options)}{(q.Min is int m ? $" ({m}+)" : "")}{(q.Earlier is { } e ? $" after {string.Join(",", e)}" : "")}";
    private static void Four(GameEngine eng) { int w = One(eng, Wanderer, 0); Ok(Use(eng, w, 2)); }
    private static void Without(GameEngine.EachChoiceAblation a, Action run)
    {
        run(); GameEngine.TestEachChoiceAblation = a; try { B1ProtectionTests.Fails(run, a.ToString()); } finally { GameEngine.TestEachChoiceAblation = 0; }
    }
    /// <summary>The Druid enters, and its trigger is on the stack.</summary>
    private static void Enters(GameEngine eng) { Put(eng, 0, Druid); OnStack(eng, Druid); }

    [MtgTest]
    public static void Test_EachChoice_LoadsAndSays() => LoadsAndSays("walker-druid-of-purification", "starting with you, each player may choose an artifact or enchantment you don't control. Destroy each permanent chosen this way");

    // ------------------------------------------------------------------ The Eternal Wanderer's [-4]
    /// <summary>[wotc 2023-02-04], 701.21a: her controller chooses for every player with two or more creatures; one creature is kept unasked; the rest is sacrificed at once, also hexproof and indestructible ones,
    /// each to its owner's graveyard; a creature that watches others die sees them all.</summary>
    [MtgTest]
    public static void Test_Wanderer_KeepsOneEach()
    {
        Without(GameEngine.EachChoiceAblation.OneByOne, () =>
        {
            var eng = Play(108210, 4, new[] { (0, Wanderer), (0, "v_mourner"), (0, Bear), (0, "z_big"), (1, "v_hex"), (1, "v_tough"), (1, "z_wall"), (2, "w_four") }); int life = Life(eng, 0), m = One(eng, "v_mourner", 0), b = One(eng, Bear, 0), big = One(eng, "z_big", 0), hex = One(eng, "v_hex", 1), tough = One(eng, "v_tough", 1), wall = One(eng, "z_wall", 1), one = One(eng, "w_four", 2);
            Steal(eng, tough, 0); PassTo(eng, 0); Four(eng); Settle0(eng); var q = (ChooseObjectsRequest)eng.Pending!; Assert.Equal(1, Loyal(eng, One(eng, Wanderer, 0)), "5 - 4");
            foreach (var bad in new[] { Array.Empty<int>(), new[] { hex }, new[] { b, big } }) Assert.True(!eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, bad.ToImmutableArray())).Ok, "refused: " + string.Join(",", bad));
            Assert.Equal($"p0 for p0: {string.Join(",", new[] { m, b, big, tough }.OrderBy(x => x))}", Chooses(eng, b), "yours, with the stolen one"); Assert.Equal(8, eng.State.Battlefield.Count(x => Creature(eng, x)) + 1, "nothing goes yet");
            Assert.Equal($"p0 for p1: {hex},{wall}", Chooses(eng, wall), "theirs, chosen by you"); Settle(eng); Assert.Equal(string.Join(",", new[] { b, wall, one }.OrderBy(x => x)), string.Join(",", eng.State.Battlefield.Where(x => Creature(eng, x)).OrderBy(x => x)), "one each");
            Assert.True(eng.State.Players[1].Graveyard.Count(x => O(eng, x).DefinitionId is "v_tough" or "v_hex") == 2 && eng.State.Players[0].Graveyard.Count(x => O(eng, x).DefinitionId is "v_mourner" or "z_big") == 2, "owners' graveyards"); Assert.Equal(life + 4, Life(eng, 0), "the mourner saw all four, itself too"); Done(eng);
        });
    }
    private static bool Creature(GameEngine eng, int id) => EffectHooks.IsCreatureDerived(O(eng, id), eng.State, eng.Cards);
    private static void Settle0(GameEngine eng) => LeaveForced.Until(eng, e => e.Pending is ChooseObjectsRequest);

    /// <summary>800.4a: a creature chosen for player 1 goes back to its owner, player 2, when 1 leaves; it was not chosen for 2, so 2 is still asked about, and both stay (D109; review of PR 51, R1).
    /// The same creature may be chosen for 2 as well: then only it stays.</summary>
    [MtgTest]
    public static void Test_Wanderer_KeptCreatureGoesBackToItsOwner()
    {
        void Run(bool again)
        {
            var eng = Play(108233, 3, new[] { (0, Wanderer), (1, Bear), (2, "z_wall"), (2, Bear), (2, "z_big") }); int s = One(eng, "z_wall", 2), b = One(eng, Bear, 2); Steal(eng, s, 1); Four(eng); Chooses(eng, s); Settle0(eng);
            eng.LeavePlayer(1); Assert.True(eng.Pending is ChooseObjectsRequest { ForPlayer: 2 }, "player 2 is still asked about"); Chooses(eng, again ? s : b); Settle(eng);
            Assert.Equal(string.Join(",", (again ? new[] { s } : new[] { s, b }).OrderBy(x => x)), string.Join(",", eng.State.Battlefield.Where(x => Creature(eng, x)).OrderBy(x => x)), "what was chosen stays"); Done(eng);
        }
        Without(GameEngine.EachChoiceAblation.ForAnyone, () => Run(false)); Run(true);
    }

    /// <summary>Nobody has two creatures: nobody is asked and nothing goes. A commander among the sacrificed may go to the command zone (903.9a).</summary>
    [MtgTest]
    public static void Test_Wanderer_NothingToChoose_Commander()
    {
        var eng = Play(108220, 3, new[] { (0, Wanderer), (0, Bear), (1, Bear) }); int asked = 0; Four(eng); LeaveForced.Until(eng, e => { if (e.Pending is ChooseObjectsRequest) asked++; return e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest; }); Assert.Equal((0, 1, 1), (asked, All(eng, Bear, 0).Count, All(eng, Bear, 1).Count), "one each, or none"); Done(eng);
        var e2 = BoardOn(Db2(), 108221, new[] { 6, 0 }, new[] { (0, Wanderer), (1, Bear) }, Array.Empty<string>(), new List<List<string>> { new() { "z_elder" }, new() { "z_elder" } }); e2.TestMoveObject(e2.State.Command.First(x => O(e2, x).OwnerIndex == 1), Zone.Battlefield); Rested(e2);
        Four(e2); Chooses(e2, One(e2, Bear, 1)); LeaveForced.Until(e2, e => e.Pending is CommanderZoneChoiceRequest); Ok(e2.SubmitDecision(new CommanderZoneChoiceResponse(e2.Pending!.RequestId, 1, true))); Settle(e2); Assert.Equal((0, 2), (All(e2, "z_elder", 1).Count, e2.State.Command.Length), "to the command zone"); Done(e2);
    }

    /// <summary>800.4a: the player asked about leaves: the question about them is no longer asked, and earlier answers stand. Her controller leaves: the ability is gone.</summary>
    [MtgTest]
    public static void Test_Wanderer_Leaves()
    {
        Without(GameEngine.EachChoiceAblation.ForgetOnLeave, () =>
        {
            var eng = Play(108230, 4, new[] { (0, Wanderer), (0, Bear), (0, "z_big"), (1, Bear), (1, "z_big"), (2, Bear), (2, "z_big") }); int kept = One(eng, "z_big", 0), k2 = One(eng, Bear, 2); Four(eng); Chooses(eng, kept); Settle0(eng); eng.LeavePlayer(1);
            Assert.Equal($"p0 for p2: {string.Join(",", new[] { k2, One(eng, "z_big", 2) }.OrderBy(x => x))}", Chooses(eng, k2), "the next player at once"); Settle(eng); Assert.Equal((1, 0, 1, 0), (All(eng, "z_big", 0).Count, All(eng, Bear, 0).Count, All(eng, Bear, 2).Count, All(eng, "z_big", 2).Count), "one each"); Done(eng);
        });
        var e2 = LeaveSetupKeep(); e2.LeavePlayer(0); Assert.True(e2.Pending is not ChooseObjectsRequest && All(e2, Bear, 1).Count == 1 && All(e2, "z_big", 1).Count == 1, "nothing is sacrificed"); Done(e2);
    }
    /// <summary>LeaveForced scripts (800.4a): her controller is asked about player 1.</summary>
    internal static GameEngine LeaveSetupKeep() { var eng = Play(108231, 3, new[] { (0, Wanderer), (1, Bear), (1, "z_big"), (2, Bear), (2, "z_big") }); Four(eng); Settle0(eng); return eng; }
    /// <summary>LeaveForced scripts (800.4a): player 1 may choose, after player 0 did.</summary>
    internal static GameEngine LeaveSetupDruid() { var eng = Play(108232, 3, new[] { (1, "z_rock2"), (2, "w_ward"), (2, "z_rock2") }, Druid); Enters(eng); Chooses(eng, One(eng, "z_rock2", 1)); Settle0(eng); return eng; }

    // ------------------------------------------------------------------ Druid of Purification
    /// <summary>[wotc 2021-07-23], 101.4b: in turn order from its controller each player may choose one that this controller doesn't control, their own too, knowing the earlier choices, the same one too; hexproof doesn't
    /// matter, indestructible does; all are destroyed at once.</summary>
    [MtgTest]
    public static void Test_Druid_EachMayChoose()
    {
        var eng = Play(108240, 4, new[] { (0, "z_rock2"), (1, "v_mournbot"), (1, "v_hexrock"), (2, "z_elder"), (2, Bear), (3, "v_hardrock") }, Druid); int life = Life(eng, 1), bot = One(eng, "v_mournbot", 1), hex = One(eng, "v_hexrock", 1), elder = One(eng, "z_elder", 2), hard = One(eng, "v_hardrock", 3);
        string all = string.Join(",", new[] { bot, hex, elder, hard }.OrderBy(x => x)); string All4(string after = "") => $"{all} (0+){after}"; Enters(eng);
        Assert.Equal("p0: " + All4(), Chooses(eng, bot), "you first"); Assert.Equal("p1: " + All4($" after {bot}"), Chooses(eng, elder), "then the next"); Assert.Equal("p2: " + All4($" after {bot},{elder}"), Chooses(eng, elder), "the same one again");
        Settle0(eng); var q = (ChooseObjectsRequest)eng.Pending!; Assert.True(!eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 3, ImmutableArray.Create(One(eng, "z_rock2", 0)))).Ok, "not the Druid's controller's"); Chooses(eng); Settle(eng);
        Assert.True(!OnBf(eng, bot) && !OnBf(eng, elder) && OnBf(eng, hex) && OnBf(eng, hard), "the two chosen"); Assert.Equal(life + 2, Life(eng, 1), "at once: the Golem saw the other die"); Done(eng);
        var e2 = Play(108241, 3, new[] { (1, "v_hexrock"), (2, "v_hardrock") }, Druid); int h = One(e2, "v_hexrock", 1), i = One(e2, "v_hardrock", 2); Enters(e2); Chooses(e2, i); Chooses(e2, h); Chooses(e2); Settle(e2); Assert.Equal((false, true), (OnBf(e2, h), OnBf(e2, i)), "hexproof is no help, indestructible is"); Done(e2);
    }

    /// <summary>Nothing to choose: nobody is asked. Everyone declines: nothing happens. One asked leaves: the next is asked, and what they chose from is what is left.</summary>
    [MtgTest]
    public static void Test_Druid_Nothing_Leaves()
    {
        var eng = Play(108250, 3, new[] { (0, "z_rock2"), (1, Bear) }, Druid); int asked = 0; Enters(eng); LeaveForced.Until(eng, e => { if (e.Pending is ChooseObjectsRequest) asked++; return e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest; }); Assert.Equal(0, asked, "nobody asked"); Done(eng);
        var e2 = Play(108251, 3, new[] { (1, "z_rock2") }, Druid); int r = One(e2, "z_rock2", 1); Enters(e2); foreach (int _ in new[] { 0, 1, 2 }) Chooses(e2); Settle(e2); Assert.True(OnBf(e2, r), "all declined"); Done(e2);
        var e3 = LeaveSetupDruid(); int w = One(e3, "w_ward", 2), rock = One(e3, "z_rock2", 2); e3.LeavePlayer(1); Assert.Equal($"p2: {string.Join(",", new[] { w, rock }.OrderBy(x => x))} (0+)", Chooses(e3, w), "the one chosen left with its owner"); Settle(e3); Assert.Equal((false, true), (OnBf(e3, w), OnBf(e3, rock)), "one destroyed"); Done(e3);
        var e4 = LeaveSetupDruid(); e4.LeavePlayer(0); Assert.True(e4.Pending is not ChooseObjectsRequest && All(e4, "z_rock2", 1).Count == 1, "its controller left: nothing"); Done(e4);
    }

    /// <summary>What an author can get wrong in the four effect lists of D108 is refused, by the loader and by the oracle that reads the manifest only.</summary>
    [MtgTest]
    public static void Test_WalkerShapes_NearMisses_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Says(bool good, string file, params (string From, string To)[] edits)
        {
            string s = AuraTests.Shape(file); s = System.Text.Json.JsonDocument.Parse(s).RootElement.GetProperty("cards")[0].GetRawText(); s = System.Text.Json.Nodes.JsonNode.Parse(s)!.ToJsonString();
            foreach (var (f, t) in edits) { if (!s.Contains(f, StringComparison.Ordinal)) throw new Exception($"{file}: no {f}"); s = s.Replace(f, t); }
            bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + s + "]}").All.First().Supported, says = oracle.Check(s, "0.46").Supported; if (loads != good || says != good) wrong.Add($"{file} {string.Join(",", edits.Select(e => e.To))}: loader {loads}, oracle {says}");
        }
        const string E = "walker-wandering-emperor", W = "walker-eternal-wanderer", S = "walker-banishing-slash", D = "walker-druid-of-purification";
        Says(false, E, ("\"n\":1}", "\"n\":2}")); Says(false, E, ("[\"tapped\"]", "[\"untapped\"]")); Says(false, W, ("ownersNextEndStep", "ownersNextUpkeep")); Says(false, W, ("\"chosenForEachPlayer\":1", "\"chosenForEachPlayer\":2")); Says(false, W, ("\"under\":\"owner\"", "\"under\":\"you\""));
        Says(false, S, ("controlsEach", "controlsAny")); Says(false, S, ("targetArtifactEnchantmentOrTappedCreature", "targetPermanent")); Says(false, D, ("eachPlayer", "eachOpponent")); Says(false, D, ("\"chosenBy\":\"eachPlayer\"", "\"optional\":true")); Says(false, D, ("\"controller\":\"opponent\"", "\"controller\":\"any\"")); Says(false, D, ("[\"Artifact\",\"Enchantment\"]", "[\"Artifact\",\"Instant\"]"));
        Says(true, D, ("[\"Artifact\",\"Enchantment\"]", "[\"Creature\",\"Planeswalker\"]")); Says(true, E, ("first_strike", "vigilance")); Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
