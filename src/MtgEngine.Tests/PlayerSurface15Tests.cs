using System.Collections.Immutable;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.41 (PlayerApi 1.5.0; walkthrough 2026-12-05 §1, §2, §4, renamed PS11 → PS15 by the 2026-12-17 delta): the small
/// player-surface asks. Ask 1: AvailableAction.IsManaAbility (605.1a) and O-39's library-move table. Ask 2: TargetsRequired on
/// actions and card facts. Ask 4: CardFactsView.EntersTapped. Game runs end with ValidateState and replay-from-log equality (the
/// shared driver checks both).</summary>
public static class PlayerSurface15Tests
{
    /// <summary>Every offered action over fuzz and four-deck games: IsManaAbility is true for ActivateManaAbility, the engine's own
    /// test for ActivateAbility, false otherwise; and the known cards read right.</summary>
    [MtgTest]
    public static void Test_PS15_IsManaAbility_EqualsTheEnginesOwnTest()
    {
        int checkedActions = 0, manaActivated = 0, nonMana = 0;
        var bad = new List<string>();
        PlayerSurfaceTests.Drive((at, eng) =>
        {
            if (eng.Pending is not PriorityActionRequest pr) return;
            foreach (var a in pr.Available)
            {
                checkedActions++;
                bool want = a.Type switch
                {
                    PriorityActionType.ActivateManaAbility => true,
                    PriorityActionType.ActivateAbility => eng.AbilityIsManaForTest(a.CardObjectId, a.AbilityIndex) ?? false,
                    _ => false,
                };
                if (a.Type == PriorityActionType.ActivateAbility) { if (want) manaActivated++; else nonMana++; }
                if (a.IsManaAbility != want && bad.Count < 5) bad.Add($"{at}: {a.Type} {a.DefinitionId}#{a.CardObjectId}/{a.AbilityIndex} says {a.IsManaAbility}, engine {want}");
            }
        }, every: 7, fuzzSeeds: 20, deckSeeds: 6);
        Assert.True(bad.Count == 0, "IsManaAbility disagrees: " + string.Join("; ", bad));
        Assert.True(checkedActions > 0 && manaActivated > 0 && nonMana > 0, $"coverage: {checkedActions} actions, {manaActivated} mana / {nonMana} other activations");
        var db = DeckGameTests.Db();
        Assert.True(db.Get("sol_ring").Activated![0].IsManaAbility, "Sol Ring: a mana ability");
        Assert.True(db.Get("commander_s_sphere").Activated![0].IsManaAbility, "Commander's Sphere {T}: a mana ability");
        Assert.False(db.Get("commander_s_sphere").Activated![1].IsManaAbility, "Commander's Sphere sacrifice-draw: not one (it draws, 605.1a)");
        var equip = db.All.SelectMany(d => d.Activated ?? new List<ActivatedDef>()).FirstOrDefault(a => a.Keyword == "equip");
        Assert.True(equip != null && !equip.IsManaAbility, "an equip ability is not a mana ability");
        Console.WriteLine($"  PS15 IsManaAbility: {checkedActions} offered actions, {manaActivated} mana and {nonMana} other activations");
    }

    private static string ManaSearch => "{\"schemaVersion\":\"0.15\",\"cards\":[{\"id\":\"ps15_fetch\",\"oracleId\":\"ps15_fetch\",\"name\":\"Test Fetch\",\"types\":[\"Land\"],"
        + "\"text\":\"{T}: Add {C}. Search your library for a basic land card, put it into your hand, then shuffle.\",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],"
        + "\"effects\":[{\"node\":\"addMana\",\"color\":\"C\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}},"
        + "{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"]},\"destination\":\"hand\",\"shuffle\":\"after\"}]}]}]}";

    private static ActivatedDef? LoadManaSearch()
    {
        var d = DslLoader.LoadFromJson(ManaSearch).All.Single();
        return d.Supported ? d.Activated![0] : throw new Exception("setup: " + d.UnsupportedReason);
    }

    /// <summary>O-39 (F1, 605.1a): an ability that adds mana and searches the library moves a library card, so it is not a mana
    /// ability. Every CardEffect is classified by the table.</summary>
    [MtgTest]
    public static void Test_PS15_605_1a_SearchIsALibraryMove()
    {
        foreach (CardEffect e in Enum.GetValues(typeof(CardEffect))) _ = DslVocabulary.EffectMovesLibraryCard(e); // completeness: none throws
        Assert.True(DslVocabulary.EffectMovesLibraryCard(CardEffect.DrawCards) && DslVocabulary.EffectMovesLibraryCard(CardEffect.Search), "draw and search move library cards");
        Assert.False(DslVocabulary.EffectMovesLibraryCard(CardEffect.AddMana), "add mana does not");
        var ab = LoadManaSearch()!;
        Assert.False(ab.IsManaAbility, "[addMana, search] is not a mana ability (605.1a)");
    }

    /// <summary>Ablation: the table without Search marks [addMana, search] a mana ability, so the test above fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_SearchNotALibraryMove_Fails()
    {
        DslVocabulary.TestLibraryMoveAblation = 1;
        try { Assert.True(LoadManaSearch()!.IsManaAbility, "without Search in the table the ability reads as a mana ability"); }
        finally { DslVocabulary.TestLibraryMoveAblation = 0; }
    }

    /// <summary>Every offered cast or activation over fuzz and four-deck games: taken on a fork, the next request asks for exactly
    /// TargetsRequired targets (a target request means one; anything else, none).</summary>
    [MtgTest]
    public static void Test_PS15_TargetsRequired_MatchesTheNextRequest()
    {
        int taken = 0, targeted = 0, costAsked = 0, xAsked = 0;
        var bad = new List<string>();
        PlayerSurfaceTests.Drive((at, eng) =>
        {
            if (eng.Pending is not PriorityActionRequest pr) return;
            foreach (var a in pr.Available)
            {
                if (a.Type is not (PriorityActionType.CastSpell or PriorityActionType.CastAdventure or PriorityActionType.ActivateAbility)) continue;
                if (a.Type != PriorityActionType.ActivateAbility && !a.Affordable) continue;
                var f = eng.TestFork();
                if (!f.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, a.Type, a.CardObjectId, a.AbilityIndex)).Ok) continue;
                // E9a (601.2b): which cost to pay is asked before targets (601.2c); the count is of the next target request, whichever is chosen.
                var next = new List<(GameEngine G, int Says)> { (f, a.TargetsRequired) };
                if (f.Pending is AlternativeCostRequest alt)
                {
                    next.Clear();
                    for (int o = 0; o < alt.Options.Length; o++)
                    {
                        if (!alt.Options[o].Affordable) continue;
                        var g = f.TestFork();
                        Assert.True(g.SubmitDecision(new AlternativeCostResponse(alt.RequestId, alt.PlayerIndex, o)).Ok, $"{at}: {a.DefinitionId}: affordable option {o} accepted");
                        next.Add((g, alt.Options[o].Kind == Ways.Overload ? 0 : a.TargetsRequired)); costAsked++; // D101: an overloaded spell has no targets (702.96a), PLAYER_API 4r
                    }
                }
                foreach (var (g, says) in next)
                {
                    // D96 (601.2b): X too is asked before targets.
                    if (g.Pending is ChooseXRequest xq) { Assert.True(g.SubmitDecision(new ChooseXResponse(xq.RequestId, xq.PlayerIndex, 0)).Ok, $"{at}: {a.DefinitionId}: X = 0 accepted"); xAsked++; }
                    int asked = g.Pending is TargetSelectionRequest or AbilityTargetsRequest ? 1 : 0;
                    taken++; targeted += asked;
                    if (asked != says && bad.Count < 5) bad.Add($"{at}: {a.Type} {a.DefinitionId} says {says}, next request {g.Pending?.GetType().Name}");
                }
            }
        }, every: 11, fuzzSeeds: 16, deckSeeds: 6);
        Assert.True(bad.Count == 0, "TargetsRequired disagrees: " + string.Join("; ", bad));
        Assert.True(taken > 0 && targeted > 0 && targeted < taken, $"coverage: {taken} taken, {targeted} targeted");
        var (adv, creature, eng2) = GTests.BofurOffers(8341);
        Assert.Equal(1, adv.TargetsRequired);
        Assert.Equal(0, creature.TargetsRequired);
        var facts = eng2.Seat(0).CardFacts(GTests.BofurId)!;
        Assert.True(facts.TargetsRequired == 0 && facts.AdventureTargetsRequired == 1, "Bofur's facts: the creature 0, Concerted Care 1");
        CostModifierTests.Finish(eng2);
        Console.WriteLine($"  PS15 TargetsRequired: {taken} actions taken on forks, {targeted} asked for a target, {costAsked} after a cost question, {xAsked} after X");
    }

    /// <summary>Ablation AdventureTargetsFromCard: Bofur's Adventure reports the creature's count (0), and the test above fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_AdventureCountFromCard_Fails()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.AdventureTargetsFromCard;
        try { Assert.Equal(0, GTests.BofurOffers(8341).Adventure.TargetsRequired); }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }

    /// <summary>Ask 4 (614.1c-d): The Autonomous Furnace and The Hunter Maze always enter tapped; Clifftop Retreat and Cinder Glade
    /// only unless (false); a basic false; the card-level flag true; and the seat's facts carry it.</summary>
    [MtgTest]
    public static void Test_PS15_EntersTapped()
    {
        var eng = DeckGameTests.NewGame(0);
        var db = eng.Cards;
        Assert.True(eng.AlwaysEntersTapped(db.Get("the_autonomous_furnace")) && eng.AlwaysEntersTapped(db.Get("the_hunter_maze")), "unconditional: true");
        Assert.False(eng.AlwaysEntersTapped(db.Get("clifftop_retreat")) || eng.AlwaysEntersTapped(db.Get("cinder_glade")), "with unless: false");
        var basic = db.All.First(d => d.IsLand && d.IsBasicLand);
        Assert.False(eng.AlwaysEntersTapped(basic), "a basic: false");
        Assert.True(eng.AlwaysEntersTapped(basic with { EntersTapped = true }), "the card-level flag: true");
        int vr = Array.IndexOf(DeckGameTests.Seats, "vrondiss");
        Assert.True(eng.Seat(vr).CardFacts("the_autonomous_furnace")!.EntersTapped, "the seat's facts carry it");
        Assert.False(eng.Seat(vr).CardFacts("cinder_glade")!.EntersTapped, "and the conditional one is false");
        FuzzTests.ValidateState(eng);
        Assert.True(eng.VerifyReplay().Equal, "replay");
    }

    /// <summary>Ablation EntersTappedFlagOnly: reading only the card-level flag makes The Autonomous Furnace false.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_EntersTappedFlagOnly_Fails()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.EntersTappedFlagOnly;
        try { Assert.False(DeckGameTests.NewGame(0).AlwaysEntersTapped(DeckGameTests.Db().Get("the_autonomous_furnace")), "the Furnace reads false"); }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }
}
