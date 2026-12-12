using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// Slice C1 (ruling 5a5c02b §2-§4; walkthrough C §4 as narrowed by ruling 4c2faf9 §1): entersBattlefield replacements with self
// scope only. CR (effective 2026-11-06): 614.1c ("[this permanent] enters with ..."), 614.1d ("[this permanent] enters ..."),
// 614.12 (check the permanent as it would exist on the battlefield), 616.1/616.1e/616.1f (the affected object's controller
// orders; repeat after each application), 122.6 (an object entering with counters has them as it enters), 110.2a (the player
// who puts it there controls it), 205.4c ("basic" is the supertype). INT-6: `unless` is read on the state before the move.
// Every scenario ends with ValidateState + replay-from-log equality. Ablations: GameEngine.CAblation.NoSelfEntries /
// UnlessIgnored / ResumeDefaultOrder.

namespace MtgEngine.Tests;

public static class C1Tests
{
    private static string Doc(string ver, params string[] cards)
        => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Entry(string node, string insteadExtra = "", string unless = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"" + node + "\""
            + insteadExtra + "},\"duration\":\"indefinite\"" + (unless.Length > 0 ? ",\"unless\":" + unless : "") + "}";

    private static string Land(string id, string name, string subtypes, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"types\":[\"Land\"],\"subtypes\":[" + subtypes + "],"
            + "\"abilities\":[" + abilities + "]}";

    private static string Creature(string id, string name, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{1}{G}\",\"types\":[\"Creature\"],"
            + "\"subtypes\":[\"Lizard\"],\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private const string ControlsTwoBasics = "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"atLeast\":2}";

    // Cinder Glade: "Land — Mountain Forest. This land enters tapped unless you control two or more basic lands."
    private static readonly string Glade = Land("c1_glade", "Cinder Glade", "\"Mountain\",\"Forest\"", Entry("enterTapped", "", ControlsTwoBasics));
    // Checkland shape: "enters tapped unless you control a Mountain or a Forest".
    private static readonly string Check = Land("c1_check", "Rootbound Test", "",
        Entry("enterTapped", "", "{\"condition\":\"any\",\"of\":[{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Mountain\"]}},"
            + "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Forest\"]}}]}"));
    // Fastland shape: "enters tapped unless you control two or fewer other lands" = unless not(controls 3+ other lands).
    private static readonly string Fast = Land("c1_fast", "Quick Test", "",
        Entry("enterTapped", "", "{\"condition\":\"not\",\"of\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"other\":true},\"atLeast\":3}}"));
    // "This creature enters with two +1/+1 counters on it."
    private static readonly string Hatchling = Creature("c1_hatch", "Hatchling Test", 1, 1, Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":2"));
    // Two competing modifications on one object (A5 both-orders): enters tapped / enters untapped.
    private static readonly string Flip = Creature("c1_flip", "Flip Test", 2, 2, Entry("enterTapped") + "," + Entry("enterUntapped"));
    // Two counter modifications on one object (A5 both-orders): 1 and 2.
    private static readonly string Twin = Creature("c1_twin", "Twin Test", 1, 1,
        Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":1") + "," + Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":2"));

    // Pre-0.6 helpers: a copy-token sorcery and a dies-to-battlefield redirect.
    private const string TokenCopy =
        "{\"id\":\"c1_tokcopy\",\"oracleId\":\"c1_tokcopy\",\"name\":\"Duplicate\",\"manaCost\":\"{2}{G}\",\"types\":[\"Sorcery\"],"
        + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"}]}}";
    private const string Revenant =
        "{\"id\":\"c1_revenant\",\"oracleId\":\"c1_revenant\",\"name\":\"Stubborn Dead\",\"manaCost\":\"{2}{B}\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[\"Test\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"replacement\","
        + "\"replaces\":{\"event\":\"dies\",\"scope\":\"each\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"battlefield\"},"
        + "\"duration\":\"indefinite\"}]}";

    private static CardDatabase Db(params (string ver, string card)[] cards)
    {
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var grp in cards.GroupBy(c => c.ver))
            foreach (var d in DslLoader.LoadFromJson(Doc(grp.Key, grp.Select(g => g.card).ToArray())).All)
            {
                Assert.True(d.Supported, $"{d.Id}: {d.UnsupportedReason}");
                merged[d.Id] = d;
            }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine NewGame(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = new List<List<string>> { mine, opps }, Seed = seed, Cards = db });
        TestHelpers.KeepAllMulligans(eng);
        return eng;
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static void ToOwnMain(GameEngine eng, int p)
        => TestHelpers.PassUntil(eng, e => e.State.Status == GameStatus.InProgress && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == p
            && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == p, 1200);

    private static void ToNextTurn(GameEngine eng)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0, 1200);
    }

    private static int Count(GameEngine eng, int p, Func<CardDefinition, bool> f)
        => eng.State.Battlefield.Count(id => eng.State.Objects.TryGetValue(id, out var o) && EffectHooks.DerivedController(o, eng.State, eng.Cards) == p && f(eng.Cards.Get(o.DefinitionId)));

    /// <summary>Plays lands one per turn (no other land play): first `basics` copies of basicId, then `others` copies of the tested
    /// land, then the tested land once more; returns that last entering move. The deck decides what can be drawn.</summary>
    private static ObjectMovedZoneEvent PlayLandsThen(GameEngine eng, int p, string basicId, int basics, string testedId, int others)
    {
        for (int turn = 0; turn < 60; turn++)
        {
            ToOwnMain(eng, p);
            int b = Count(eng, p, d => d.Id == basicId), g = Count(eng, p, d => d.Id == testedId);
            int bh = TestHelpers.HandCardOf(eng, p, basicId), gh = TestHelpers.HandCardOf(eng, p, testedId);
            if (b < basics && bh >= 0) TestHelpers.PlayLand(eng, p, bh);
            else if (b >= basics && g < others && gh >= 0) TestHelpers.PlayLand(eng, p, gh);
            else if (b >= basics && g >= others && gh >= 0)
            {
                int mark = eng.Log.Count;
                TestHelpers.PlayLand(eng, p, gh);
                return eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == gh && m.NewObject.Zone == Zone.Battlefield);
            }
            ToNextTurn(eng);
        }
        throw new Exception($"never assembled {basics} {basicId} + {others} {testedId} and a {testedId} in hand");
    }

    private static List<string> Deck(params (string id, int n)[] parts) => TestHelpers.Deck(parts);

    // ------------------------------------------------------------------ INT-6: Cinder Glade

    private static (ObjectMovedZoneEvent Move, GameEngine Eng) GladeAfter(int basics, int otherGlades, GameEngine.CAblation abl, ulong seed)
    {
        var db = Db(("0.11", Glade));
        var mine = otherGlades > 0 ? Deck(("c1_glade", 30), ("grizzly", 10)) : Deck(("forest", 20), ("c1_glade", 20));
        var eng = NewGame(db, mine, Deck(("forest", 30)), seed);
        eng.TestCAblation = abl;
        var mv = PlayLandsThen(eng, 0, "forest", basics, "c1_glade", otherGlades);
        Assert.Equal(basics, Count(eng, 0, d => d.IsBasicLand));
        Finish(eng);
        return (mv, eng);
    }

    [MtgTest]
    public static void Test_C1_INT6_CinderGlade_TwoBasicsInPlay_EntersUntapped()
    {
        var (mv, eng) = GladeAfter(2, 0, GameEngine.CAblation.None, 6101);
        Assert.False(mv.NewObject.Tapped, "INT-6: two basic lands already in play: Cinder Glade enters untapped");
        Assert.False(eng.Log.OfType<ReplacementAppliedEvent>().Any(a => a.TargetEventSeq == mv.Seq), "the unless held: nothing applied");
    }

    [MtgTest]
    public static void Test_C1_INT6_CinderGlade_OneBasic_EntersTapped()
    {
        var (mv, eng) = GladeAfter(1, 0, GameEngine.CAblation.None, 6102);
        Assert.True(mv.NewObject.Tapped, "INT-6: one basic land in play: Cinder Glade enters tapped");
        var app = eng.Log.OfType<ReplacementAppliedEvent>().Single(a => a.TargetEventSeq == mv.Seq);
        Assert.Equal("enterTapped", app.Kind);
        Assert.True(app.ReplacementId < 0 && ReplacementEngine.DecodeSelfEntryId(app.ReplacementId) == (mv.OldObjectId, 0),
            "a synthesised self entry: id -(oldId*64 + abilityIndex + 1)");
        Assert.True(app.Seq > mv.Seq, "main event first, the applied fact after (I16)");
    }

    [MtgTest]
    public static void Test_C1_INT6_CinderGlade_TwoBattleLandsAreNotBasic_EntersTapped()
    {
        // Wizards ruling 2015-08-25: battle lands have basic land types but are not basic (205.4c), so controlling two of them
        // does not let another enter untapped.
        var (mv, eng) = GladeAfter(0, 2, GameEngine.CAblation.None, 6103);
        Assert.Equal(2, Count(eng, 0, d => d.Id == "c1_glade") - 1);
        Assert.True(mv.NewObject.Tapped, "two Mountain Forest battle lands (not basic) in play: Cinder Glade still enters tapped");
    }

    [MtgTest]
    public static void Test_C1_INT6_Ablation_UnlessIgnored_TwoBasicsFails()
    {
        var (mv, _) = GladeAfter(2, 0, GameEngine.CAblation.UnlessIgnored, 6101);
        Assert.True(mv.NewObject.Tapped, "with unless ignored, Cinder Glade enters tapped despite two basics (the INT-6 test then fails)");
    }

    [MtgTest]
    public static void Test_C1_Ablation_NoSelfEntries_OneBasicFails()
    {
        var (mv, _) = GladeAfter(1, 0, GameEngine.CAblation.NoSelfEntries, 6102);
        Assert.False(mv.NewObject.Tapped, "with self entries off, Cinder Glade enters untapped with one basic (the enterTapped test then fails)");
    }

    // ------------------------------------------------------------------ unless composites (any, not)

    [MtgTest]
    public static void Test_C1_Unless_Any_Checkland()
    {
        var db = Db(("0.11", Check));
        var withForest = NewGame(db, Deck(("forest", 20), ("c1_check", 20)), Deck(("forest", 30)), 6111);
        var a = PlayLandsThen(withForest, 0, "forest", 1, "c1_check", 0);
        Assert.False(a.NewObject.Tapped, "you control a Forest: the checkland enters untapped");
        Finish(withForest);
        var none = NewGame(db, Deck(("swamp", 20), ("c1_check", 20)), Deck(("forest", 30)), 6112);
        var b = PlayLandsThen(none, 0, "swamp", 1, "c1_check", 0);
        Assert.True(b.NewObject.Tapped, "you control neither a Mountain nor a Forest: the checkland enters tapped");
        Finish(none);
    }

    [MtgTest]
    public static void Test_C1_Unless_Not_Fastland()
    {
        var db = Db(("0.11", Fast));
        var early = NewGame(db, Deck(("forest", 20), ("c1_fast", 20)), Deck(("forest", 30)), 6121);
        var a = PlayLandsThen(early, 0, "forest", 2, "c1_fast", 0);
        Assert.False(a.NewObject.Tapped, "two other lands: the fastland enters untapped");
        Finish(early);
        var late = NewGame(db, Deck(("forest", 20), ("c1_fast", 20)), Deck(("forest", 30)), 6122);
        var b = PlayLandsThen(late, 0, "forest", 3, "c1_fast", 0);
        Assert.True(b.NewObject.Tapped, "three other lands: the fastland enters tapped");
        Finish(late);
    }

    // ------------------------------------------------------------------ enterWithCounters (122.6)

    [MtgTest]
    public static void Test_C1_EnterWithCounters_OnTheMoveItself()
    {
        var db = Db(("0.11", Hatchling));
        var eng = NewGame(db, Deck(("forest", 20), ("c1_hatch", 20)), Deck(("forest", 30)), 6131);
        TestHelpers.AdvanceRamping(eng, 5);
        int mark = eng.Log.Count;
        int id = TestHelpers.SetupCreature(eng, 0, "c1_hatch");
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.NewObject.Id == id);
        Assert.Equal(2, mv.NewObject.PlusOneCounters); // 122.6: it enters with them
        Assert.False(eng.Log.Skip(mark).OfType<CounterChangedEvent>().Any(c => c.ObjectId == id), "no counters put on afterwards");
        Assert.Equal(3, EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards).power);
        Finish(eng);
    }

    // ------------------------------------------------------------------ 616.1 both orders (A5)

    private static (ObjectMovedZoneEvent Move, ReplacementOrderRequest Req) CastAndOrder(string card, string defId, bool reverse, GameEngine.CAblation abl, ulong seed)
    {
        var db = Db(("0.11", card));
        var eng = NewGame(db, Deck(("forest", 20), (defId, 20)), Deck(("forest", 30)), seed);
        eng.TestCAblation = abl;
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.DrawUntilHas(eng, 0, defId, 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, defId);
        int mark = eng.Log.Count;
        ReplacementOrderRequest? req = null;
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            TestHelpers.Cast(eng, 0, hid);
            for (int i = 0; i < 300 && req == null; i++)
            {
                TestHelpers.AutoHandleNonPriority(eng);
                if (eng.Pending is ReplacementOrderRequest r) req = r;
                else if (eng.Pending is PriorityActionRequest pr)
                    Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
                else throw new Exception($"stuck on {eng.Pending?.GetType().Name ?? "null"}");
            }
            Assert.NotNull(req, "two entry modifications on one object must pause for a 616.1 order");
            Assert.Equal(0, req!.PlayerIndex); // 616.1 + 110.2a: the player it enters under orders
            Assert.Equal(2, req.CandidateReplacementIds.Length);
            Assert.True(req.CandidateReplacementIds.All(x => x < 0), "both candidates are synthesised self entries");
            int before = eng.Log.Count;
            var order = reverse ? req.CandidateReplacementIds.Reverse().ToImmutableArray() : req.CandidateReplacementIds;
            Assert.Equal(before, eng.Log.Count); // propose commits nothing
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, order));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        TestHelpers.ResolveAll(eng);
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield);
        var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == mv.Seq).ToList();
        Assert.Equal(2, apps.Count);
        Assert.True(apps.All(a => a.Seq > mv.Seq), "main event first (I16), applied facts after");
        var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Single(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req!.RequestId);
        Assert.True(logged.Seq > apps.Max(a => a.Seq), "DecisionLogged after the applied facts (I18)");
        Finish(eng);
        return (mv, req!);
    }

    [MtgTest]
    public static void Test_C1_BothOrders_EnterTappedVsEnterUntapped()
    {
        // Candidates are presented in ability order: [enterTapped, enterUntapped]. 616.1f: whichever applies last wins.
        var (fwd, _) = CastAndOrder(Flip, "c1_flip", reverse: false, GameEngine.CAblation.None, 6141);
        Assert.False(fwd.NewObject.Tapped, "tapped then untapped: enters untapped");
        var (rev, _) = CastAndOrder(Flip, "c1_flip", reverse: true, GameEngine.CAblation.None, 6141);
        Assert.True(rev.NewObject.Tapped, "untapped then tapped: enters tapped");
    }

    [MtgTest]
    public static void Test_C1_Ablation_ResumeDefaultOrder_BothOrdersFails()
    {
        var (rev, _) = CastAndOrder(Flip, "c1_flip", reverse: true, GameEngine.CAblation.ResumeDefaultOrder, 6141);
        Assert.False(rev.NewObject.Tapped, "ignoring the chosen order at resume makes the reversed order enter untapped (the both-orders test then fails)");
    }

    [MtgTest]
    public static void Test_C1_BothOrders_TwoEnterWithCounters()
    {
        var (fwd, _) = CastAndOrder(Twin, "c1_twin", reverse: false, GameEngine.CAblation.None, 6142);
        var (rev, _) = CastAndOrder(Twin, "c1_twin", reverse: true, GameEngine.CAblation.None, 6142);
        Assert.Equal(3, fwd.NewObject.PlusOneCounters);
        Assert.Equal(3, rev.NewObject.PlusOneCounters);
    }

    // ------------------------------------------------------------------ 616.1f after a redirect (DECISIONS D42)

    [MtgTest]
    public static void Test_C1_RedirectToBattlefield_AppliesSelfEntries()
    {
        var db = Db(("0.11", Hatchling), ("0.5", Revenant));
        var eng = NewGame(db, Deck(("forest", 10), ("swamp", 10), ("c1_hatch", 10), ("c1_revenant", 10)),
            Deck(("swamp", 20), ("murder", 10)), 6151);
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.SetupCreature(eng, 0, "c1_revenant");
        int h = TestHelpers.SetupCreature(eng, 0, "c1_hatch");
        Assert.Equal(2, eng.State.Objects[h].PlusOneCounters);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, m, h);
        TestHelpers.ResolveAll(eng);
        var back = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(x => x.OldObjectId == h);
        Assert.Equal(Zone.Battlefield, back.NewObject.Zone);
        Assert.Equal(2, back.NewObject.PlusOneCounters); // 122.2: old counters gone; 614.12 + 616.1f: it enters with its own two
        var kinds = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == back.Seq).Select(a => a.Kind).ToList();
        Assert.True(kinds.SequenceEqual(new[] { "moveZone", "enterWithCounters" }), "redirect first, then the newly applicable self entry: " + string.Join(",", kinds));
        Finish(eng);
    }

    // ------------------------------------------------------------------ tokens (DECISIONS D41) and I19

    [MtgTest]
    public static void Test_C1_TokenCopy_GetsCopiedEntryCounters_O16Closed()
    {
        // 0.3.38 (D41 amended, ruling 41a321a Q1; 707.5, 614.12, 111.1): a token copy of a creature that "enters with two +1/+1
        // counters" enters with them. Token creation stays a sink (I19): the counters are on the TokenCreatedEvent's object and
        // no ReplacementAppliedEvent cites it. Ablation: a token that skips its own entries enters without the counters.
        foreach (bool ablate in new[] { false, true })
        {
            GameEngine.TestEntryAblation = ablate ? GameEngine.EntryAblation.TokenNoSelfEntries : GameEngine.EntryAblation.None;
            try
            {
                var db = Db(("0.11", Hatchling), ("0.5", TokenCopy));
                var eng = NewGame(db, Deck(("forest", 20), ("c1_tokcopy", 20)), Deck(("forest", 20), ("c1_hatch", 10)), 6161);
                TestHelpers.AdvanceRamping(eng, 5);
                int h = TestHelpers.SetupCreature(eng, 1, "c1_hatch");
                TestHelpers.DrawUntilHas(eng, 0, "c1_tokcopy", 1);
                TestHelpers.GoToMainFor(eng, 0);
                TestHelpers.PlayLandThenTapAll(eng, 0);
                int mark = eng.Log.Count;
                TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "c1_tokcopy"), h);
                TestHelpers.ResolveAll(eng);
                var tok = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Single();
                if (ablate) { Assert.Equal(0, tok.Token.PlusOneCounters, "ablation: own entries skipped"); continue; }
                Assert.Equal(2, tok.Token.PlusOneCounters, "the copied 'enters with two +1/+1 counters' applies to the token (O-16)");
                Assert.Equal(2, eng.State.Objects[tok.Token.Id].PlusOneCounters);
                Assert.False(eng.Log.OfType<ReplacementAppliedEvent>().Any(a => a.TargetEventSeq == tok.Seq), "I19: nothing cites the token event");
                Finish(eng);
            }
            finally { GameEngine.TestEntryAblation = GameEngine.EntryAblation.None; }
        }
    }

    // ------------------------------------------------------------------ loader: version gate and named rejections (I9, I13)

    private static CardDefinition LoadOne(string ver, string card) => DslLoader.LoadFromJson(Doc(ver, card)).All.Single(d => d.Id.StartsWith("c1_"));

    [MtgTest]
    public static void Test_C1_Loader_EntryShapesNeedSchema011()
    {
        foreach (var ver in new[] { "0.10", "0.5" })
        {
            var d = LoadOne(ver, Hatchling);
            Assert.False(d.Supported, $"entersBattlefield in a {ver} file must be rejected (I13)");
            Assert.Contains(d.UnsupportedReason ?? "", "0.11");
        }
        Assert.True(LoadOne("0.11", Hatchling).Supported);
    }

    [MtgTest]
    public static void Test_C1_Loader_NamedRejections()
    {
        var cases = new (string Card, string Expect)[]
        {
            (Creature("c1_x1", "X", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"you\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}"), "self only"),
            (Creature("c1_x2", "X", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"untilEndOfTurn\"}"), "indefinite only"),
            (Creature("c1_x3", "X", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}"), "pairs with replaces entersBattlefield only"),
            (Creature("c1_x4", "X", 1, 1, Entry("enterWithCounters", ",\"kind\":\"poison\",\"amount\":1")), "kind 'poison' not implemented"),
            (Creature("c1_x5", "X", 1, 1, Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":0")), "amount' >= 1"),
            (Creature("c1_x6", "X", 1, 1, Entry("enterTapped", "", "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]}}")), "selector field 'stats' not implemented"),
            (Creature("c1_x7", "X", 1, 1, Entry("enterTapped", "", "{\"condition\":\"opponents\",\"atLeast\":2}")), "unless condition 'opponents' not implemented"),
            (Creature("c1_x8", "X", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\",\"affected\":{\"of\":\"permanent\"}},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}"), "takes no 'affected'"),
        };
        foreach (var (card, expect) in cases)
        {
            var d = LoadOne("0.11", card);
            Assert.False(d.Supported, $"{d.Id} must be rejected");
            Assert.Contains(d.UnsupportedReason ?? "", expect);
        }
        // The table complement: every entry node with every other event, and every other node with entersBattlefield.
        foreach (var n in DslVocabulary.EntryNodes)
            foreach (var ev in DslVocabulary.ReplacesEvents.Where(e => e != DslVocabulary.EntryEvent))
            {
                var d = LoadOne("0.11", Creature("c1_xn", "X", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"self\"},\"instead\":{\"node\":\"" + n + "\"},\"duration\":\"indefinite\"}"));
                Assert.Contains(d.UnsupportedReason ?? "(supported)", $"instead '{n}' pairs with replaces entersBattlefield only (not '{ev}')");
            }
        foreach (var n in DslVocabulary.InsteadNodes.Where(n => !DslVocabulary.EntryNodeSet.Contains(n)))
        {
            var d = LoadOne("0.11", Creature("c1_xm", "X", 1, 1, Entry(n)));
            Assert.Contains(d.UnsupportedReason ?? "(supported)", $"instead '{n}' does not pair with replaces entersBattlefield");
        }
    }

    // ------------------------------------------------------------------ fuzz pool (FuzzTests, own deck stream)

    /// <summary>C1 fuzz cards (generic costs so any deck casts them): a counters creature (one self entry) and a creature with two
    /// self entries (a 616.1 pause on every cast), plus a Cinder Glade-shaped land (unless, INT-6).</summary>
    public static readonly string[] FuzzIds = { "c1f_hatch", "c1f_twin", "c1f_glade" };

    public static IEnumerable<CardDefinition> FuzzLoad()
    {
        string C(string id, string cost, string abilities)
            => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],"
                + "\"subtypes\":[\"Lizard\"],\"power\":1,\"toughness\":1,\"abilities\":[" + abilities + "]}";
        var defs = DslLoader.LoadFromJson(Doc("0.11",
            C("c1f_hatch", "{2}", Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":1")),
            C("c1f_twin", "{3}", Entry("enterWithCounters", ",\"kind\":\"p1p1\",\"amount\":1") + "," + Entry("enterTapped")),
            Land("c1f_glade", "c1f_glade", "\"Mountain\",\"Forest\"", Entry("enterTapped", "", ControlsTwoBasics)))).All.ToList();
        foreach (var d in defs) if (!d.Supported) throw new Exception($"C1 fuzz card {d.Id}: {d.UnsupportedReason}");
        return defs;
    }

    [MtgTest]
    public static void Test_C1_Manifest_EntryReplacements()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var er = doc.RootElement.GetProperty("entryReplacements");
        Assert.Equal("0.11", er.GetProperty("since").GetString());
        Assert.Equal("entersBattlefield", er.GetProperty("event").GetString());
        Assert.True(er.GetProperty("scopes").EnumerateArray().Select(e => e.GetString()).SequenceEqual(new[] { "self", "other" }), "self since 0.11; other (with affected) since 0.27, D71");
        var pairs = doc.RootElement.GetProperty("insteadPairings");
        foreach (var n in new[] { "enterTapped", "enterUntapped", "enterWithCounters" })
            Assert.True(pairs.GetProperty(n).TryGetProperty("entersBattlefield", out _), n + " pairs with entersBattlefield");
    }
}
