using System;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.LastingCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Riot (702.136, D106): Rhythm of the Wild gives it, a card may print it. [wotc] = a Wizards ruling with its date. Every scenario ends with ValidateState and replay (Done).</summary>
public static class RiotTests
{
    private static void With(GameEngine.RiotAblation a, Action run) { GameEngine.TestRiotAblation = a; try { run(); } finally { GameEngine.TestRiotAblation = 0; } }
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    private static bool MayAttack(GameEngine eng, int id) { int t = eng.State.TurnNumber; var q = Declares(eng, 0); return eng.State.TurnNumber == t && q.LegalAttackers.Any(a => a.CreatureId == id); }
    private static int Newest(GameEngine eng, string id, int p = 0) => All(eng, id, p).Max();

    [MtgTest]
    public static void Test_Rhythm_LoadsAndSaysItsText()
        => LoadsAndSays(RhythmFile, "Creature spells you control can't be countered.", "Nontoken creatures you control have riot. (They enter with your choice of a +1/+1 counter or haste.)");

    [MtgTest]
    public static void Test_Riot_NearMisses_Refused()
    {
        string riot = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"other\",\"affected\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}},\"instead\":{\"node\":\"riot\"},\"duration\":\"indefinite\"}";
        Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + C("y_odd", "Creature", "{1}", Body("Elf", 1, 1, ",\"abilities\":[" + riot.Replace("\"you\"}", "\"you\",\"token\":false}") + "]")) + "]}").All.First().Supported, "nontoken: loads");
        foreach (var odd in new[] { riot.Replace("\"riot\"}", "\"riot\",\"amount\":2}"), riot.Replace("entersBattlefield", "dies"), riot, riot.Replace("\"you\"}", "\"you\",\"token\":true}") }) // the last two: tokens too; the loader's own rules (O-5)
            Assert.False(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + C("y_odd", "Creature", "{1}", Body("Elf", 1, 1, ",\"abilities\":[" + odd + "]")) + "]}").All.First().Supported, odd);
        Refused(("as its own", riot.Replace(",\"affected\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}", "").Replace("other", "self")),
            ("given as a keyword", "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"riot\",\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]}}"));
    }

    /// <summary>702.136a; [wotc] 2019-01-25: asked as it enters, before anybody can act; a counter it already has as it enters, or haste with no end (it stays on later turns, without Rhythm, and under another player).</summary>
    private static void Chosen(string answer)
    {
        var eng = Play(106110, 2, new[] { (0, Rhythm) }, "y_free"); int spell = CastFree(eng, 0, "y_free"); Assert.True(Entering(eng) is EntryChoiceRequest { EntryKind: "riot", AllowNone: false, PlayerIndex: 0 } q && q.Options.SequenceEqual(Riot.Options), "asked, of its controller");
        Assert.True(All(eng, "y_free", 0).Count == 0 && eng.State.Stack.Any(s => s.StackId == spell), "it hasn't entered yet"); FuzzTests.ValidateState(eng); int mark = eng.Log.Count; Say(eng, answer); int b = Newest(eng, "y_free");
        var moved = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.NewObject.Id == b); bool haste = answer == Riot.Haste; Assert.Equal((haste ? 0 : 1, haste), (moved.NewObject.PlusOneCounters, Has(eng, b, Keywords.Haste)), "a counter it enters with, or haste");
        Assert.Equal(haste ? (2, 2) : (3, 3), PT(eng, b), "its size"); Assert.Equal(haste, MayAttack(eng, b), "may attack this turn"); if (!haste) { Settle(eng); Done(eng); return; }
        Rested(eng); Assert.True(Has(eng, b, Keywords.Haste), "on a later turn"); eng.TestMoveObject(One(eng, Rhythm, 0), Zone.Graveyard); Steal(eng, b, 1); Assert.True(Has(eng, b, Keywords.Haste), "without Rhythm, and another player's"); Done(eng);
        eng.TestMoveObject(b, Zone.Graveyard); Settle(eng); Assert.False(eng.State.ContinuousEffects.Any(e => e.Keyword == Keywords.Haste), "it ends with the creature (400.7)"); Done(eng);
    }
    [MtgTest]
    public static void Test_Riot_CounterOrHaste()
    {
        Chosen(Riot.Counter); Chosen(Riot.Haste); Fails(() => With(GameEngine.RiotAblation.NoHaste, () => Chosen(Riot.Haste)), "no haste"); Fails(() => With(GameEngine.RiotAblation.HasteThisTurn, () => Chosen(Riot.Haste)), "only this turn");
    }

    /// <summary>702.136b, 616.1; [wotc] 2019-01-25: two instances, two choices, whatever their order: two counters, one of each, or haste twice. A printed riot beside Rhythm's is the same.</summary>
    [MtgTest]
    public static void Test_Riot_TwoInstances()
    {
        foreach (bool printed in new[] { true, false })
            foreach (bool reversed in new[] { true, false })
                foreach (var (a, b, n) in new[] { (Riot.Counter, Riot.Counter, 2), (Riot.Counter, Riot.Haste, 1), (Riot.Haste, Riot.Haste, 0) })
                {
                    string id = printed ? "y_rioter" : "y_free"; var eng = Play(106120, 2, printed ? new[] { (0, Rhythm) } : new[] { (0, Rhythm), (0, Rhythm) }, id); TestHelpers.TapAllLands(eng, 0); CastFree(eng, 0, id);
                    Assert.True(Entering(eng) is ReplacementOrderRequest, "two replacements: their order (616.1)"); Order(eng, reversed); Assert.True(eng.Pending is EntryChoiceRequest, "the first"); Say(eng, a); Assert.True(eng.Pending is EntryChoiceRequest, "the second"); FuzzTests.ValidateState(eng); Say(eng, b);
                    int c = Newest(eng, id); Assert.Equal((n, n < 2), (O(eng, c).PlusOneCounters, Has(eng, c, Keywords.Haste)), $"{a}, {b}"); Settle(eng); Done(eng);
                }
        var g = Play(106121, 2, Array.Empty<(int, string)>(), "y_rioter"); TestHelpers.TapAllLands(g, 0); CastFree(g, 0, "y_rioter"); Assert.True(Entering(g) is EntryChoiceRequest { EntryKind: "riot" }, "printed, alone"); Say(g, Riot.Haste); Assert.True(MayAttack(g, Newest(g, "y_rioter")), "haste"); Done(g);
    }

    /// <summary>614.12, 616.1: a token, an opponent's creature and a noncreature aren't asked; a creature that enters tapped, as a copy, or back from exile is; both orders with "enters tapped" give the same.</summary>
    [MtgTest]
    public static void Test_Riot_WhoIsAsked()
    {
        var eng = Play(106130, 2, new[] { (0, Rhythm) }, "y_token", "z_rock2", "y_free", "y_clone"); TestHelpers.TapAllLands(eng, 0); foreach (var id in new[] { "y_token", "z_rock2" }) { CastFree(eng, 0, id); Assert.True(Entering(eng) == null, id + ": not asked"); }
        bool was = TestHelpers.AutoAnswerEntryChoice; Put(eng, 1, "y_free"); Assert.True(eng.Pending is PriorityActionRequest && O(eng, Newest(eng, "y_free", 1)).PlusOneCounters == 0, "an opponent's");
        CastFree(eng, 0, "y_clone"); Assert.True(Entering(eng) is EntryChoiceRequest { EntryKind: "copy" }, "copy first (616.1c)"); Say(eng, Newest(eng, "y_free", 1).ToString()); Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "riot" }, "the copy is a creature that enters"); Say(eng, Riot.Counter);
        int c = Newest(eng, "y_clone"); Assert.Equal((3, 3), PT(eng, c), "a 2/2 copy with a counter"); Settle(eng); eng.TestMoveObject(c, Zone.Exile); int x = eng.State.Exile.Last(); eng.TestMoveObject(x, Zone.Battlefield);
        if (eng.Pending is EntryChoiceRequest { EntryKind: "copy" }) Say(eng, "none"); Assert.True(eng.Pending is EntryChoiceRequest { EntryKind: "riot" }, "back from exile: asked again"); Say(eng, Riot.Counter); Settle(eng); Done(eng); TestHelpers.AutoAnswerEntryChoice = was;
        foreach (bool reversed in new[] { true, false })
        {
            var t = Play(106131, 2, new[] { (0, Rhythm), (0, "y_tapped") }, "y_free"); CastFree(t, 0, "y_free"); Assert.True(Entering(t) is ReplacementOrderRequest, "an order"); Order(t, reversed); Assert.True(t.Pending is EntryChoiceRequest, "asked"); Say(t, Riot.Counter);
            int f = Newest(t, "y_free"); Assert.True(O(t, f).Tapped && O(t, f).PlusOneCounters == 1, "tapped, with a counter"); Settle(t); Done(t);
        }
    }

    /// <summary>707.2: the haste isn't copied (Helm of the Host's token has its own, only from the Helm). 508.1d: a creature with haste that is goaded in the turn it came must attack.</summary>
    [MtgTest]
    public static void Test_Riot_HasteNotCopied_AndGoaded()
    {
        var eng = Play(106140, 3, new[] { (0, Rhythm) }, "y_free"); foreach (string how in new[] { Riot.Haste, Riot.Counter }) { CastFree(eng, 0, "y_free"); Entering(eng); Say(eng, how); Settle(eng); }
        var both = All(eng, "y_free", 0); int fast = both.Single(b => Has(eng, b, Keywords.Haste)), slow = both.Single(b => b != fast); foreach (int b in both) eng.TestFact(new PermanentGoadedEvent(0, b, 1));
        var q = Declares(eng, 0); Assert.True(q.LegalAttackers.Single(a => a.CreatureId == fast).MustAttack is { } must && must.SequenceEqual(new[] { 2 }) && q.LegalAttackers.All(a => a.CreatureId != slow), "the one with haste must attack, the other can't"); Assert.False(Attack(eng, 0).Ok, "staying home is refused"); Attacks(eng, 0, (fast, 2)); Done(eng);
        var snap = EffectHooks.CopySnapshot(O(eng, fast), eng.State, null, null); Assert.Equal("y_free", snap.CopiedDefId, "a copy takes the printed card, not the haste");
    }
}
