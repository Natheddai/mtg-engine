using System;
using System.Collections.Generic;
using System.Linq;
// Enters-tapped reachability (ruling 1cad938 item 3, CR 614.12): a permanent's
// "enters tapped" is determined from the permanent as it would exist on the
// battlefield, whichever path moves it there. Three paths besides land play and
// permanent-spell resolution put a permanent onto the battlefield (four, all reachable with today's DSL):
//   (a) a one-shot effect moveZone with destination battlefield,
//   (b) a creature spell that enters as a copy (Clone, CR 707.9 + 614.12),
//   (c) a replacement `instead moveZone` redirect to the battlefield,
//   (d) a copy token (non-creature spell, copyPermanent) of an enters-tapped creature.
// Each test loads only today's DSL (card key `entersTapped`) and asserts the
// entered object is tapped; each ends with ValidateState + replay equality.

namespace MtgEngine.Tests;

public static class EntersTappedTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.5\",\"cards\":[" + string.Join(",", cards) + "]}";

    // A green 2/2 whose card says it enters tapped.
    private const string TapBear =
        "{\"id\":\"t_tapbear\",\"oracleId\":\"t_tapbear\",\"name\":\"Sluggish Bear\",\"manaCost\":\"{1}{G}\","
        + "\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2,\"entersTapped\":true,\"abilities\":[]}";

    // Sorcery: put target creature onto the battlefield (a battlefield-to-battlefield move, 400.7).
    private const string Blink =
        "{\"id\":\"t_blink\",\"oracleId\":\"t_blink\",\"name\":\"Test Blink\",\"manaCost\":\"{G}\",\"types\":[\"Sorcery\"],"
        + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"battlefield\"}]}}";

    private const string Clone =
        "{\"id\":\"t_clone\",\"oracleId\":\"t_clone\",\"name\":\"Mirror Beast\",\"manaCost\":\"{2}{G}\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[\"Test\"],\"power\":0,\"toughness\":0,\"abilities\":[],"
        + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"}]}}";

    // Creature: if a creature would die, it returns to the battlefield instead.
    private const string Revenant =
        "{\"id\":\"t_revenant\",\"oracleId\":\"t_revenant\",\"name\":\"Stubborn Dead\",\"manaCost\":\"{2}{B}\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[\"Test\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"replacement\","
        + "\"replaces\":{\"event\":\"dies\",\"scope\":\"each\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"battlefield\"},"
        + "\"duration\":\"indefinite\"}]}";

    // Sorcery: create a token that is a copy of target creature.
    private const string TokenCopy =
        "{\"id\":\"t_tokcopy\",\"oracleId\":\"t_tokcopy\",\"name\":\"Duplicate\",\"manaCost\":\"{2}{G}\",\"types\":[\"Sorcery\"],"
        + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"}]}}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    private static int CastFor(GameEngine eng, int player, string defId, int target)
    {
        TestHelpers.DrawUntilHas(eng, player, defId, 1);
        TestHelpers.GoToMainFor(eng, player);
        EnsureMana(eng, player, eng.Cards.Get(defId).Cost ?? ManaCost.Zero);
        int hid = TestHelpers.HandCardOf(eng, player, defId);
        if (hid < 0) throw new Exception($"{player} never drew {defId}");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, player, hid, target);
        return mark;
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static List<string> Mine(params (string id, int n)[] parts) => TestHelpers.Deck(parts);

    [MtgTest]
    public static void Test_EntersTapped_ControlCastEntersTapped()
    {
        // Control: the baseline path (permanent spell resolution) already honours the flag, so a
        // failure in the three tests below is the path's, not the fixture's.
        var db = Overlay(TapBear);
        Assert.True(db.Get("t_tapbear").Supported && db.Get("t_tapbear").EntersTapped, "fixture must load enters-tapped");
        var eng = Fresh2P(db, Mine(("forest", 20), ("grizzly", 4)),
            TestHelpers.Deck(("forest", 20), ("t_tapbear", 4)), 701);
        int bear = TestHelpers.SetupCreature(eng, 1, "t_tapbear");
        var entered = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.Id == bear || m.NewObject.DefinitionId == "t_tapbear" && m.NewObject.Zone == Zone.Battlefield);
        Assert.True(entered.NewObject.Tapped, "cast path: an enters-tapped creature enters tapped");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_EntersTapped_EffectMoveZoneToBattlefield()
    {
        var db = Overlay(TapBear, Blink);
        Assert.True(db.Get("t_blink").Supported, db.Get("t_blink").UnsupportedReason ?? "");
        var eng = Fresh2P(db, Mine(("forest", 16), ("t_blink", 4)),
            TestHelpers.Deck(("forest", 20), ("t_tapbear", 4)), 702);
        int bear = TestHelpers.SetupCreature(eng, 1, "t_tapbear");
        int mark = CastFor(eng, 0, "t_blink", bear);
        TestHelpers.ResolveAll(eng);
        var moved = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.OldObjectId == bear && m.NewObject.Zone == Zone.Battlefield);
        Assert.NotNull(moved, "the creature was never put onto the battlefield by the effect");
        Assert.True(moved!.NewObject.Tapped, "CR 614.12: a creature whose card enters tapped enters tapped when an effect puts it onto the battlefield");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_EntersTapped_CloneOfEntersTappedPermanent()
    {
        var db = Overlay(TapBear, Clone);
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4)),
            TestHelpers.Deck(("forest", 20), ("t_tapbear", 4)), 703);
        int bear = TestHelpers.SetupCreature(eng, 1, "t_tapbear");
        int mark = CastFor(eng, 0, "t_clone", bear);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone");
        Assert.NotNull(entered, "clone never entered");
        Assert.True(entered!.NewObject.Tapped, "CR 614.12/707.9: a Clone entering as a copy of an enters-tapped creature enters tapped");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_EntersTapped_RedirectToBattlefield()
    {
        var db = Overlay(TapBear, Revenant);
        var eng = Fresh2P(db, Mine(("swamp", 20), ("murder", 4)),
            TestHelpers.Deck(("swamp", 10), ("forest", 10), ("t_tapbear", 3), ("t_revenant", 3)), 704);
        int rev = TestHelpers.SetupCreature(eng, 1, "t_revenant");
        int bear = TestHelpers.SetupCreature(eng, 1, "t_tapbear");
        int mark = CastFor(eng, 0, "murder", bear);
        TestHelpers.ResolveAll(eng);
        var back = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.OldObjectId == bear && m.NewObject.Zone == Zone.Battlefield);
        Assert.NotNull(back, "the replacement never returned the creature to the battlefield");
        Assert.True(back!.NewObject.Tapped, "CR 614.12: a creature returned to the battlefield by a replacement enters tapped when its card says so");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_EntersTapped_CopyTokenOfEntersTappedCreature()
    {
        var db = Overlay(TapBear, TokenCopy);
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_tokcopy", 4)),
            TestHelpers.Deck(("forest", 20), ("t_tapbear", 4)), 705);
        int bear = TestHelpers.SetupCreature(eng, 1, "t_tapbear");
        int mark = CastFor(eng, 0, "t_tokcopy", bear);
        TestHelpers.ResolveAll(eng);
        var tok = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().FirstOrDefault();
        Assert.NotNull(tok, "no token was created");
        Assert.True(tok!.Token.Tapped, "CR 614.12: a token that is a copy of an enters-tapped creature enters tapped");
        Finish(eng);
    }

    // Ruling 7cf8241 §1: the caller's explicit flag only ever adds, on the copy branch too. No caller puts a copy
    // onto the battlefield tapped today, so this drives MoveZone directly: a card in hand entering as a copy of an
    // untapped-entering Grizzly with tapped=true must enter tapped (the pre-fix copy branch dropped the flag).
    [MtgTest]
    public static void Test_EntersTapped_CopyBranchKeepsCallerFlag()
    {
        var db = Overlay(TapBear, Clone);
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 706);
        TestHelpers.SetupCreature(eng, 1, "grizzly");
        // Any card in player 0's hand serves as the object entering as the copy (the copy effect decides what it is).
        int clone = eng.State.Objects.Values.Where(o => o.Zone == Zone.Hand && o.OwnerIndex == 0).Min(o => o.Id);
        Assert.False(db.Get("grizzly").EntersTapped, "the copied card does not say enters tapped");
        var mz = typeof(GameEngine).GetMethod("MoveZone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        (string, List<string>, List<string>)? copy = ("grizzly", new List<string>(), new List<string>());
        var mv = (ObjectMovedZoneEvent?)mz.Invoke(eng, new object?[] { clone, Zone.Battlefield, null, "test: copy entering tapped", null, true, false, copy, null, 0, null });
        Assert.NotNull(mv, "the copy never moved");
        Assert.True(mv!.NewObject.Tapped, "caller asked for tapped; a copy branch must not drop it");
        Finish(eng);
    }
}
