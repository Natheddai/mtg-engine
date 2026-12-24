using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using Ab = MtgEngine.GameEngine.CastFreeAblation;

namespace MtgEngine.Tests;

/// <summary>D100, the ways back and the ways forward (walkthrough sections 4 to 6, 8): a cast during a resolution taken back at each question, a cost that waits on a
/// replacement choice, a card kept off the stack, a player who leaves, a preview.</summary>
public static partial class CastFreeTests
{
    private static ImmutableArray<int> Everything(GameEngine eng, int p = 0) => eng.State.Players[p].Hand.Concat(eng.State.Players[p].Library).Concat(eng.State.Players[p].Graveyard).ToImmutableArray();
    private static int Drawn(GameEngine eng, int since) => eng.Log.Skip(since).OfType<CardDrawnEvent>().Count();

    /// <summary>734.1: taken back at its mode, target, discard, sources or payment, the cast is as if never begun: the same question again, the list not started again. Then declined, or
    /// another card is cast: one cast.</summary>
    [MtgTest]
    public static void Test_CastFree_TakenBack_AtEachQuestion()
    {
        var met = new HashSet<string>();
        void Play(string card, string board, bool another)
        {
            for (int at = 0; at < 8; at++)
            {
                var eng = Game("c_ogre " + board, $"c_expert {card} c_one", top: "plains plains plains c_six"); Mana(eng, ManaColor.Colorless, 2); int log = eng.Log.Count;
                CastAndAsk(eng, "c_expert"); while (eng.State.Players[0].Mana.Total > 0) eng.TestFact(new ManaPoolSetEvent(0, 0, ManaPool.Empty), keepQuestion: true);
                var offers = Offers((FreeCastRequest)eng.Pending!); var all = Everything(eng); int priority = eng.State.PriorityPlayer;
                Pick(eng, card); for (int i = 0; i < at && eng.StagedCastIsFree; i++) Step(eng);
                if (!eng.StagedCastIsFree) { Assert.True(at > 0 && Casts(eng, card) == 1, "every question was cancelled once"); Settle(eng); Done(eng); return; }
                met.Add(eng.Pending!.GetType().Name); Cancel(eng);
                Assert.Equal(offers, Offers((FreeCastRequest)eng.Pending!), $"{card}, taken back at question {at}: asked again");
                Assert.True(all.SequenceEqual(Everything(eng)) && Drawn(eng, log) == 4 && eng.State.PriorityPlayer == priority && !eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "plains" && O(eng, x).Tapped), "as before the cast; four drawn, once");
                if (another) CastIt(eng, "c_one"); else None(eng);
                Assert.True(eng.Log.Skip(log).OfType<SpellCastEvent>().Count() == (another ? 2 : 1) && Drawn(eng, log) == 4 && In(eng, Zone.Graveyard, "c_expert"), "the Expertise, and what was cast in the end"); Settle(eng); Done(eng);
            }
            throw new Exception("too many questions");
        }
        foreach (var (card, board) in new[] { ("return_to_nature", "c_casts"), ("big_score", ""), ("c_five", "c_tax plains plains plains plains") }) { Play(card, board, false); Play(card, board, board == "" || board == "c_casts"); }
        foreach (string q in new[] { "ChooseModesRequest", "TargetSelectionRequest", "AbilityCostChoiceRequest", "ManaSourcesRequest", "ManaPaymentRequest" }) Assert.True(met.Contains(q), "cancelled at " + q);
        Ablate("a cancel starts the list again", Ab.ListRestarts, () => Play("big_score", "", false));
    }

    /// <summary>Something is asked after the cast (scry), and two casts in one list (built here: no card says it and the loader refuses it): each goes on where the list was.</summary>
    [MtgTest]
    public static void Test_CastFree_TheListGoesOnAfterTheCast()
    {
        var eng = Game("", "c_scry c_one", top: "c_five c_six plains"); CastAndAsk(eng, "c_scry"); CastIt(eng, "c_one");
        Assert.True(eng.Pending is ScryRequest && Stack(eng) == "c_scry c_one", "the scry, with the free spell on the stack"); TestHelpers.AutoHandleNonPriority(eng);
        Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && Stack(eng) == "c_one", "then priority"); Settle(eng); Done(eng);
        var one = Db().Get("c_only"); var twice = new CardDatabase(Db().All.Select(d => d.Id == "c_only" ? one with { SpellEffects = one.SpellEffects!.Value.AddRange(one.SpellEffects.Value) } : d));
        eng = Game("", "c_only c_five c_one c_shot", db: twice); CastAndAsk(eng, "c_only"); CastIt(eng, "c_five"); Assert.Equal("c_one:1", Offers((FreeCastRequest)eng.Pending!), "a second question");
        Pick(eng, "c_one"); Cancel(eng); CastIt(eng, "c_one"); Assert.True(eng.Pending is PriorityActionRequest && Stack(eng) == "c_five c_one", "both, in order"); Settle(eng); Done(eng);
        // "if you do" reads the cast, not what became of the spell (608.2c)
        foreach (bool cast in new[] { true, false }) { eng = Game("", "c_flags c_one"); CastAndAsk(eng, "c_flags"); if (cast) CastIt(eng, "c_one"); else None(eng); Assert.Equal(cast ? 23 : 27, Life(eng), cast ? "if you do" : "if you didn't"); Settle(eng); Done(eng); }
    }

    /// <summary>A sacrifice for mana and a discard as costs, each waiting on two replacements (616.1): the cast goes on after the choice, and the list once, after the cast.</summary>
    private static GameEngine Waiting(bool discard, string first, int players = 2)
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var eng = discard ? Game("c_any c_void c_void2", $"{first} big_score plains", players: players) : Game("c_tax c_void c_void2 p_spawn plains", $"{first} c_one", players: players);
            if (!discard) Mana(eng, ManaColor.Colorless, 2);
            Cast(eng, first); if (eng.Pending is ReplacementOrderRequest) throw new Exception("setup: too early"); Ask(eng);
            if (!discard) eng.TestFact(new ManaPoolSetEvent(0, 0, ManaPool.Empty), keepQuestion: true);
            Pick(eng, discard ? "big_score" : "c_one");
            for (int i = 0; i < 6 && eng.Pending is not ReplacementOrderRequest; i++)
                if (eng.Pending is ManaSourcesRequest s) Ok(eng.SubmitDecision(new ManaSourcesResponse(s.RequestId, 0, Enumerable.Range(0, s.Options.Length).ToImmutableArray()))); else Step(eng);
            if (eng.Pending is not ReplacementOrderRequest) throw new Exception("setup: an order asked, not " + eng.Pending?.GetType().Name);
            return eng;
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }
    [MtgTest]
    public static void Test_CastFree_ACostThatWaits_BothOrders()
    {
        foreach (bool discard in new[] { false, true })
            foreach (bool reverse in new[] { false, true })
            {
                var eng = Waiting(discard, "c_flags"); string card = discard ? "big_score" : "c_one"; Assert.Equal(0, Casts(eng, card), "not cast yet"); Order(eng, reverse);
                while (eng.Pending is ReplacementOrderRequest) Order(eng, reverse); // c_flags' own card, on its way to the graveyard
                Assert.True(Casts(eng, card) == 1 && Stack(eng) == card && Life(eng) == 23, $"cast, and the list once after it ({Stack(eng)}, {Life(eng)})");
                Assert.True(discard ? In(eng, Zone.Exile, "plains") : In(eng, Zone.Exile, "p_spawn"), "paid"); while (!eng.State.Stack.IsEmpty || eng.Pending is not PriorityActionRequest) if (eng.Pending is ReplacementOrderRequest) Order(eng, reverse); else Settle(eng);
                Done(eng);
            }
    }

    /// <summary>The caster leaves while a discard as a cost waits (800.4a): no cast, no exception, the list over; the same for a normal cast, which threw before (found while building this).</summary>
    [MtgTest]
    public static void Test_CastFree_CasterLeavesWhileACostWaits()
    {
        void Play(bool during)
        {
            GameEngine eng;
            if (during) eng = Waiting(true, "c_flags", 3);
            else
            {
                eng = Game("c_void c_void2", "big_score plains", players: 3); Mana(eng, ManaColor.Red, 4); TestHelpers.AutoAnswerReplacementOrder = false;
                try
                {
                    var pr = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, eng.State.Players[0].Hand.First(x => O(eng, x).DefinitionId == "big_score"))));
                    if (eng.Pending is AbilityCostChoiceRequest a) Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(a.RequestId, 0, 0)));
                    if (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
                }
                finally { TestHelpers.AutoAnswerReplacementOrder = true; }
                if (eng.Pending is not ReplacementOrderRequest) throw new Exception("setup: an order asked, not " + eng.Pending?.GetType().Name);
            }
            int log = eng.Log.Count; eng.LeavePlayer(0); FuzzTests.ValidateState(eng);
            while (eng.Pending is ReplacementOrderRequest) Order(eng, false);
            Assert.True(!eng.Log.Skip(log).Any(e => e is SpellCastEvent) && eng.State.Stack.IsEmpty && !eng.StagedCastIsFree && eng.Pending is PriorityActionRequest { PlayerIndex: not 0 } or DeclareAttackersRequest, "nothing cast, the game goes on: " + eng.Pending?.GetType().Name);
            Done(eng);
        }
        Play(true); Play(false);
        Ablate("a normal cast's caster not looked for again", Ab.NoSecondLook, () => Play(false)); Ablate("a free cast's", Ab.NoSecondLook, () => Play(true));
    }

    /// <summary>The trap of walkthrough section 5: a replacement sends the card elsewhere on its way to the stack. It isn't cast, and the first card still finishes, once.</summary>
    [MtgTest]
    public static void Test_CastFree_KeptOffTheStack()
    {
        void Play(string walls, bool reverse)
        {
            var eng = Game("", "c_full c_one", top: "plains plains " + walls); int log = eng.Log.Count; CastAndAsk(eng, "c_full");
            foreach (string w in S(walls)) eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == w), Zone.Battlefield, keepQuestion: true);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { Pick(eng, "c_one"); while (Step(eng)) { } while (eng.Pending is ReplacementOrderRequest) Order(eng, reverse); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            Assert.True(Casts(eng, "c_one") == 0 && In(eng, reverse ? Zone.Graveyard : Zone.Exile, "c_one") && Life(eng) == 27 && Drawn(eng, log) == 1 && In(eng, Zone.Graveyard, "c_full") && eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest { PlayerIndex: 0 },
                $"not cast, and the list ran on once (life {Life(eng)}, {Drawn(eng, log)} drawn)"); Done(eng);
        }
        Ablate("the rest of the list lost", Ab.RestLost, () => Play("c_wall", false)); Play("c_wall c_wall2", false); Play("c_wall c_wall2", true); Ablate("the rest lost after a choice", Ab.RestLost, () => Play("c_wall c_wall2", false));
    }

    /// <summary>D97's way back during a resolution: the sources used first change what a later one makes, the price is no longer paid, and the player is asked again, not given priority.</summary>
    [MtgTest]
    public static void Test_CastFree_ReversedWhilePaying()
    {
        foreach (bool spawnFirst in new[] { false, true })
        {
            var eng = Game("c_tax c_tax c_any p_cradle p_spawn p_bear p_bear", "c_one"); UseAndAsk(eng, "c_any"); Pick(eng, "c_one"); int cr = On(eng, "p_cradle"), sp = On(eng, "p_spawn"); var q = (ManaSourcesRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, (spawnFirst ? new[] { sp, cr } : new[] { cr, sp }).Select(s => q.Options.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray())));
            while (Step(eng)) { }
            if (!spawnFirst) { Assert.Equal("c_one", Stack(eng), "3 + 1 pays {4}"); Settle(eng); Done(eng); continue; }
            Assert.True(eng.State.Stack.All(s => s.Kind != StackItemKind.Spell) && In(eng, Zone.Hand, "c_one"), "2 + 1 doesn't: taken back"); Assert.True(eng.Pending is PriorityActionRequest or FreeCastRequest, "asked again while it can be paid, or the list is over");
            if (eng.Pending is FreeCastRequest) None(eng); Settle(eng); Done(eng);
        }
    }

    /// <summary>903.8: the tax is for casting from the command zone. A commander in hand is cast for nothing, and that cast doesn't raise the tax.</summary>
    [MtgTest]
    public static void Test_CastFree_CommanderInHand()
    {
        var decks = Enumerable.Range(0, 2).Select(p => TestHelpers.Deck(("plains", 40), ("c_any", 1))).ToList();
        var eng = CommandZoneTests.Game(5, new() { new() { "p_legend" }, new() }, decks, 0, Db());
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true)); eng.TestMoveObject(Find(eng, 0, "c_any"), Zone.Battlefield);
        TestHelpers.Cast(eng, 0, eng.State.Command.First(x => O(eng, x).DefinitionId == "p_legend")); Settle(eng); int key = O(eng, On(eng, "p_legend")).CommanderKey!.Value;
        int Count() => eng.State.Players[0].CommanderCasts?.FirstOrDefault(c => c.Key == key)?.Casts ?? 0; int once = Count();
        eng.TestMoveObject(On(eng, "p_legend"), Zone.Hand, keepQuestion: true); while (eng.Pending is CommanderZoneChoiceRequest z) Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(z.RequestId, z.PlayerIndex, false)));
        Settle(eng); UseAndAsk(eng, "c_any"); Pick(eng, "p_legend"); Assert.True(eng.Pending is ManaPaymentRequest { Cost.IsZero: true }, "no tax"); while (Step(eng)) { } Settle(eng);
        Assert.True(On(eng, "p_legend") > 0 && Count() == once, "cast, the tax not raised"); Done(eng);
    }

    /// <summary>I24: a preview that would resolve the ability leaves the cast out, names no hand card, asks nothing and changes nothing.</summary>
    [MtgTest]
    public static void Test_CastFree_Preview()
    {
        Assert.True(DslVocabulary.ReadsHiddenOrRandom(CardEffect.CastFree, null), "left out by name");
        var eng = Armed("c_bear", "c_five", "plains"); int bear = On(eng, "c_bear");
        for (int i = 0; i < 40 && eng.Pending is not DeclareAttackersRequest; i++) if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng);
        var before = eng.State; int log = eng.Log.Count;
        var r = eng.Seat(0).PreviewCombat(new CombatProposal(0, ImmutableArray.Create(new AttackAssignment(bear, 1)), ImmutableArray<BlockAssignment>.Empty, ImmutableArray<BlockerOrderProposal>.Empty));
        string said = System.Text.Json.JsonSerializer.Serialize(r);
        Assert.True(!said.Contains("c_five", StringComparison.Ordinal), "no hand card named"); Assert.Contains(said, "LeftOutHidden");
        Assert.True(ReferenceEquals(before, eng.State) && log == eng.Log.Count && eng.Pending is DeclareAttackersRequest, "nothing changed"); Done(eng);
    }

    // ---------------------------------------------------------------- a player leaves (LeaveForced: each of four seats at each of these)
    internal static GameEngine LeaveSetupFree() { var eng = Game("c_ogre", "c_expert c_five c_shot", players: 4, theirs: "c_bear"); CastAndAsk(eng, "c_expert"); return eng; }
    internal static GameEngine LeaveSetupFreeTarget() { var eng = Game("", "c_only c_shot", players: 4, theirs: "c_bear"); CastAndAsk(eng, "c_only"); Pick(eng, "c_shot"); return eng.Pending is TargetSelectionRequest ? eng : throw new Exception("setup: " + eng.Pending); }
    internal static GameEngine LeaveSetupFreeSources() { var eng = Game("c_any plains plains", "c_one", players: 4, theirs: "c_tax"); UseAndAsk(eng, "c_any"); Pick(eng, "c_one"); return eng.Pending is ManaSourcesRequest ? eng : throw new Exception("setup: " + eng.Pending); }
    internal static GameEngine LeaveSetupFreePayment() { var eng = LeaveSetupFreeSources(); Step(eng); return eng.Pending is ManaPaymentRequest ? eng : throw new Exception("setup: " + eng.Pending); }
    internal static GameEngine LeaveSetupFreeWaiting() => Waiting(false, "c_flags", 4);

    /// <summary>Walkthrough section 6, the outcomes: the caster leaving ends it; the only target's owner leaving, or the tax's, brings the caster back to the question with live options.</summary>
    [MtgTest]
    public static void Test_CastFree_SomeoneLeaves()
    {
        foreach (var setup in new Func<GameEngine>[] { LeaveSetupFree, LeaveSetupFreeTarget, LeaveSetupFreeSources, LeaveSetupFreePayment })
        { var e = setup(); int log = e.Log.Count; e.LeavePlayer(0); FuzzTests.ValidateState(e); Assert.True(!e.StagedCastIsFree && e.State.Stack.IsEmpty && !e.Log.Skip(log).Any(x => x is SpellCastEvent) && e.Pending is not FreeCastRequest, "over"); Done(e); }
        var eng = LeaveSetupFree(); Assert.Equal("c_five:5 c_shot:1", Offers((FreeCastRequest)eng.Pending!), "both"); eng.LeavePlayer(1); Assert.Equal("c_five:5 c_shot:1", Offers((FreeCastRequest)eng.Pending!), "the ogre can still be the target"); CastIt(eng, "c_five"); Settle(eng); Done(eng);
        eng = LeaveSetupFreeTarget(); eng.LeavePlayer(1); FuzzTests.ValidateState(eng); Assert.True(eng.Pending is PriorityActionRequest && In(eng, Zone.Hand, "c_shot") && eng.State.Stack.IsEmpty, "no target left, nothing else to cast: the list is over"); Done(eng);
        eng = LeaveSetupFreeSources(); eng.LeavePlayer(1); FuzzTests.ValidateState(eng); while (Step(eng)) { } if (eng.Pending is FreeCastRequest) CastIt(eng, "c_one"); Assert.Equal("c_one", Stack(eng), "cast, without the tax"); Settle(eng); Done(eng);
    }
}
