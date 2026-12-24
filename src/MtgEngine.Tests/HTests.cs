using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice H1 (ruling 2b38e8b, walkthrough 2026-11-27-intrinsic-land-mana §7): a land gets one intrinsic mana ability per
/// basic land type in its derived subtypes (CR 305.6, 305.7), a spelled-out copy is folded, and layer 6 removes them (613.1f).
/// Every game scenario validates state and asserts replay-from-log equality.</summary>
public static class HTests
{
    private static string Doc(string ver, params string[] cards) => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    // Real parenthesised Oracle text (ruling 2b38e8b; Plateau's from the ruling's scenarios, Radiant Summit's per walkthrough §0's
    // sources). The compiler strips reminder text, so basic-type mana arrives as "abilities": [].
    internal const string PlateauId = "plateau", SummitId = "radiant_summit", MountainId = "h_real_mountain", SpelledPlainsId = "h_spelled_plains";
    internal static readonly string Plateau =
        "{\"id\":\"" + PlateauId + "\",\"oracleId\":\"" + PlateauId + "\",\"name\":\"Plateau\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"],"
        + "\"text\":\"({T}: Add {R} or {W}.)\",\"abilities\":[]}";
    private static readonly string Summit =
        "{\"id\":\"" + SummitId + "\",\"oracleId\":\"" + SummitId + "\",\"name\":\"Radiant Summit\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"],"
        + "\"text\":\"({T}: Add {R} or {W}.)\\nThis land enters tapped unless you control two or more basic lands.\",\"abilities\":["
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\","
        + "\"unless\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"atLeast\":2}}]}";
    private static readonly string RealMountain =
        "{\"id\":\"" + MountainId + "\",\"oracleId\":\"" + MountainId + "\",\"name\":\"Mountain\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Mountain\"],"
        + "\"text\":\"({T}: Add {R}.)\",\"abilities\":[]}";
    // The engine's own basics spell the intrinsic ability out (src/cards.json); this is the same shape under a test id.
    private static readonly string SpelledPlains =
        "{\"id\":\"" + SpelledPlainsId + "\",\"oracleId\":\"" + SpelledPlainsId + "\",\"name\":\"Plains\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Plains\"],"
        + "\"text\":\"({T}: Add {W}.)\",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]}";

    /// <summary>The fuzz pool's H1 card (seed % 4 == 3 decks, FuzzTests).</summary>
    internal static IEnumerable<CardDefinition> FuzzLoad() => DslLoader.LoadFromJson(Doc("0.14", Plateau)).All;

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc("0.14", Plateau, Summit, RealMountain, SpelledPlains)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>Player 0's deck is all `land`; the land is played in player 0's first main phase. Returns its battlefield id.</summary>
    private static (GameEngine eng, int land) Played(CardDatabase db, string land, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = db,
            Decklists = new List<List<string>> { TestHelpers.Deck((land, 40)), TestHelpers.Deck(("forest", 40)) },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, land);
        Assert.True(hid >= 0, $"setup: {land} in hand");
        TestHelpers.PlayLand(eng, 0, hid);
        TestHelpers.AutoHandleNonPriority(eng);
        int id = eng.State.Battlefield.First(b => eng.State.Objects[b].DefinitionId == land);
        return (eng, id);
    }

    private static List<AvailableAction> ManaActions(GameEngine eng, int id)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.True(pr != null && pr.PlayerIndex == 0, "expected player 0's priority");
        return pr!.Available.Where(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == id).ToList();
    }

    private static SubmitResult Tap(GameEngine eng, int id, int index)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        return eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateManaAbility, id, index));
    }

    private static List<ManaColor> Colors(GameObject o, GameState s, CardDatabase db)
        => EffectHooks.EffectiveManaAbilities(o, s, db).Select(a => a.Color).ToList();

    // ------------------------------------------------------------------ 305.6: one ability per basic land type

    [MtgTest]
    public static void Test_H1_Plateau_TwoAbilities_RThenW_OutOfRangeRejected()
    {
        var db = Db();
        var (eng, p) = Played(db, PlateauId, 7301);
        var acts = ManaActions(eng, p);
        Assert.Equal(2, acts.Count);
        Assert.True(acts.Select(a => a.AbilityIndex).SequenceEqual(new[] { 0, 1 }), "one action per ability, by AbilityIndex");
        var colors = Colors(eng.State.Objects[p], eng.State, db);
        Assert.True(colors.SequenceEqual(new[] { ManaColor.White, ManaColor.Red }), "305.6 order W, U, B, R, G: Plains {W} is #0, Mountain {R} is #1");
        var bad = Tap(eng, p, 2);
        Assert.False(bad.Ok, "an out-of-range AbilityIndex is a rejection (I15)");
        Assert.False(eng.State.Objects[p].Tapped, "a rejected activation changes nothing");
        Assert.True(Tap(eng, p, 1).Ok, "activate {R}");
        Assert.Equal(ManaColor.Red, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Assert.Equal(0, ManaActions(eng, p).Count); // tapped: neither ability is offered ("{R} or {W}", not both)
        ActivatedAbilityTests.NextMain(eng, 0);
        Assert.True(Tap(eng, p, 0).Ok, "next turn: activate {W}");
        Assert.Equal(ManaColor.White, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Finish(eng);
    }

    [MtgTest]
    public static void Test_H1_RealDataMountain_OneAbility()
    {
        var db = Db();
        var (eng, m) = Played(db, MountainId, 7302);
        var acts = ManaActions(eng, m);
        Assert.Equal(1, acts.Count);
        Assert.Equal(0, acts[0].AbilityIndex);
        Assert.True(Tap(eng, m, 0).Ok, "tap the real-data Mountain");
        Assert.Equal(ManaColor.Red, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Finish(eng);
    }

    // ------------------------------------------------------------------ §4: the fold

    [MtgTest]
    public static void Test_H1_EngineBasics_FoldedToOneAbility()
    {
        var db = Db();
        foreach (var basic in new[] { "plains", "island", "swamp", "mountain", "forest", SpelledPlainsId })
            Assert.True(db.Get(basic).ProducesIsIntrinsic, $"{basic}: the spelled-out ability is the intrinsic one written out");
        var (eng, pl) = Played(db, "plains", 7303);
        Assert.Equal(1, ManaActions(eng, pl).Count);
        Assert.True(Tap(eng, pl, 0).Ok, "tap the engine Plains");
        Assert.Equal(ManaColor.White, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Finish(eng);
        var (eng2, sp) = Played(db, SpelledPlainsId, 7304);
        Assert.Equal(1, ManaActions(eng2, sp).Count);
        Finish(eng2);
    }

    [MtgTest]
    public static void Test_H1_Ablation_NoFold_EnginePlainsHasTwoAbilities()
    {
        CardDatabase db;
        EffectHooks.TestHAblation = EffectHooks.HAblation.NoFold;
        try { db = Build(); }
        finally { EffectHooks.TestHAblation = EffectHooks.HAblation.None; }
        Assert.False(db.Get(SpelledPlainsId).ProducesIsIntrinsic, "ablation: nothing folded");
        var (eng, sp) = Played(db, SpelledPlainsId, 7304);
        Assert.Equal(2, ManaActions(eng, sp).Count); // the doubled ability the fold prevents: Test_H1_EngineBasics_FoldedToOneAbility fails here
        Finish(eng);
    }

    [MtgTest]
    public static void Test_H1_OtherColorSpelledOut_IsRulesText()
    {
        // A Mountain whose data says "{T}: Add {G}" has {R} (intrinsic) and {G} (printed): only a matching color folds (§4).
        string odd = SpelledPlains.Replace(SpelledPlainsId, "h_odd_mountain").Replace("\"Plains\"]", "\"Mountain\"]").Replace("\"name\":\"Plains\"", "\"name\":\"Odd Mountain\"")
            .Replace("\"color\":\"W\"", "\"color\":\"G\"").Replace("{T}: Add {W}.", "{T}: Add {G}.");
        var d = DslLoader.LoadFromJson(Doc("0.14", odd)).All.Single(x => x.Id == "h_odd_mountain");
        Assert.True(d.Supported && !d.ProducesIsIntrinsic && d.Produces == ManaColor.Green, "setup: unfolded {G}");
        var merged = Db().All.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase); merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        var (eng, m) = Played(db, d.Id, 7305);
        Assert.True(Colors(eng.State.Objects[m], eng.State, db).SequenceEqual(new[] { ManaColor.Red, ManaColor.Green }), "{R} intrinsic, then printed {G}");
        Assert.Equal(2, ManaActions(eng, m).Count);
        Assert.True(Tap(eng, m, 1).Ok, "activate the printed {G}");
        Assert.Equal(ManaColor.Green, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Finish(eng);
    }

    // ------------------------------------------------------------------ Radiant Summit: C1 entry + two abilities

    [MtgTest]
    public static void Test_H1_RadiantSummit_EntersTappedThenROrW()
    {
        var db = Db();
        var (eng, s) = Played(db, SummitId, 7306);
        Assert.True(eng.State.Objects[s].Tapped, "fewer than two basic lands: enters tapped (INT-6)");
        Assert.Equal(0, ManaActions(eng, s).Count);
        ActivatedAbilityTests.NextMain(eng, 0);
        Assert.Equal(2, ManaActions(eng, s).Count);
        Assert.True(Tap(eng, s, 1).Ok, "activate {R}");
        Assert.Equal(ManaColor.Red, eng.Log.OfType<ManaAddedEvent>().Last().Color);
        Finish(eng);
    }

    // ------------------------------------------------------------------ 305.7 "in addition" and 613.1f, on the characteristics view
    // No card data can put a land-wide changeTypes or removeAllAbilities on lands yet (static targets are creature teams; a v0.6
    // `affected` selector has no engine shape), so these drive `EffectiveManaAbilities` (the read every mana action uses) on the
    // live state plus resolution-origin entries (611.2c locked sets), in both timestamp orders.

    private static ContinuousEffectEntry Entry(int id, string node, int ts, int target, ImmutableArray<string>? addSub = null)
        => new(id, 0, "h_test", node, 0, 0, "", "indefinite", null, false, ts, AddSubtypes: addSub, Origin: "resolution", AffectedIds: ImmutableArray.Create(target));

    private static GameState With(GameState s, params ContinuousEffectEntry[] es) => s with { ContinuousEffects = s.ContinuousEffects.AddRange(es) };

    [MtgTest]
    public static void Test_H1_305_7_AddedForest_GivesG_UntilTheEffectEnds()
    {
        var db = Db();
        var (eng, m) = Played(db, MountainId, 7307);
        var o = eng.State.Objects[m];
        int ts = eng.Log.Count + 10;
        var forest = Entry(90001, "changeTypes", ts, m, ImmutableArray.Create("Forest"));
        var s1 = With(eng.State, forest);
        Assert.True(Colors(s1.Objects[m], s1, db).SequenceEqual(new[] { ManaColor.Red, ManaColor.Green }), "305.7: gains Forest in addition, so {R} and {G}");
        Assert.True(Colors(o, eng.State, db).SequenceEqual(new[] { ManaColor.Red }), "without the effect: only {R}");
        // A folded engine Plains follows its derived types too (the fold is the intrinsic ability, Q2).
        var (eng2, pl) = Played(db, "plains", 7308);
        var s2 = With(eng2.State, Entry(90002, "changeTypes", ts, pl, ImmutableArray.Create("Forest")));
        Assert.True(Colors(s2.Objects[pl], s2, db).SequenceEqual(new[] { ManaColor.White, ManaColor.Green }), "engine Plains + Forest: {W} and {G}, no doubled {W}");
        Finish(eng);
        Finish(eng2);
    }

    [MtgTest]
    public static void Test_H1_613_1f_LoseAllAbilities_BeatsAddedType_BothOrders()
    {
        var db = Db();
        var (eng, m) = Played(db, MountainId, 7309);
        int t = eng.Log.Count + 10;
        foreach (var (tsType, tsWipe, order) in new[] { (t, t + 1, "type first"), (t + 1, t, "wipe first") })
        {
            var s = With(eng.State, Entry(90011, "changeTypes", tsType, m, ImmutableArray.Create("Forest")), Entry(90012, "removeAllAbilities", tsWipe, m));
            Assert.Equal(0, Colors(s.Objects[m], s, db).Count); // layer 6 after layer 4 whatever the timestamps (613.1, 613.7)
            Assert.True(EffectHooks.DerivedTypes(s.Objects[m], s, db).subtypes.Contains("Forest"), $"{order}: the type change still applies (layer 4)");
        }
        var (eng2, p) = Played(db, PlateauId, 7310);
        var w = With(eng2.State, Entry(90013, "removeAllAbilities", t, p));
        Assert.Equal(0, Colors(w.Objects[p], w, db).Count); // Plateau loses both intrinsic abilities
        Finish(eng);
        Finish(eng2);
    }

    // ------------------------------------------------------------------ Q3 gate, describe, checker

    [MtgTest]
    public static void Test_H1_Q3_RemovingABasicLandType_IsANamedRejection()
    {
        string card = "{\"id\":\"h_unplains\",\"oracleId\":\"h_unplains\",\"name\":\"Test Unplains\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Elf\"],"
            + "\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"static\",\"static\":\"changeTypes\",\"target\":\"creaturesYouControl\",\"duration\":\"indefinite\",\"removeSubtypes\":[\"Plains\"]}]}";
        string v14 = card.Replace("\"target\":\"creaturesYouControl\"", "\"affected\":{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}");
        foreach (var (ver, c) in new[] { ("0.5", card), ("0.14", v14) })
        {
            var d = DslLoader.LoadFromJson(Doc(ver, c)).All.Single(x => x.Id == "h_unplains");
            Assert.False(d.Supported, $"{ver}: removing a basic land type is rejected");
            Assert.True(d.UnsupportedReason!.Contains("305.7") && d.UnsupportedReason.Contains("Plains"), $"{ver}: reason names 305.7's set form: {d.UnsupportedReason}");
        }
        string ok = v14.Replace("\"removeSubtypes\":[\"Plains\"]", "\"removeSubtypes\":[\"Elf\"]");
        Assert.True(DslLoader.LoadFromJson(Doc("0.14", ok)).All.Single(x => x.Id == "h_unplains").Supported, "control: removing another subtype still loads");
    }

    [MtgTest]
    public static void Test_H1_Describe_ReminderTextOnce()
    {
        var db = Db();
        string plateau = Describe.Card(db.Get(PlateauId), db);
        Assert.True(plateau.Contains("({T}: Add {R} or {W}.)"), "Plateau prints its Oracle reminder text: " + plateau);
        string plains = Describe.Card(db.Get("plains"), db);
        Assert.Equal(1, CountOf(plains, "{T}: Add {W}"));
        Assert.True(plains.Contains("({T}: Add {W}.)"), "the engine Plains prints the reminder form once: " + plains);
    }

    private static int CountOf(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }

    private static string ReasonOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    [MtgTest]
    public static void Test_H1_CheckCard_PlateauActivatesEachAbility()
    {
        Assert.Equal("pass|smoke scenario completed; state valid; mana: {W}, {R}", ReasonOf(CheckCard.RunJson(Doc("0.14", Plateau)), PlateauId));
        Assert.Equal("pass|smoke scenario completed; state valid; mana: {R}", ReasonOf(CheckCard.RunJson(Doc("0.14", RealMountain)), MountainId));
    }

    [MtgTest]
    public static void Test_H1_Ablation_IntrinsicOff_CheckerFailsPlateau()
    {
        EffectHooks.TestHAblation = EffectHooks.HAblation.IntrinsicOff;
        try
        {
            string r = ReasonOf(CheckCard.RunJson(Doc("0.14", Plateau)), PlateauId);
            Assert.True(r.StartsWith("fail|") && r.Contains("no mana action"), "the pre-H bug's signature fails the checker: " + r);
        }
        finally { EffectHooks.TestHAblation = EffectHooks.HAblation.None; }
    }
}
