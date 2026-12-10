using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice B1 (0.3.1, ruling 50fa442): generic activated abilities. Scenario ids (Bxx) are the reviewer's
/// scenarios-activated-reviewed.txt; CR letters per the 2026-11-06 text. Every scenario calls ValidateState and asserts
/// replay-from-log equality (Check).</summary>
public static class ActivatedAbilityTests
{
    // ------------------------------------------------------------------ harness
    internal static GameEngine Game(ulong seed, (string, int)[] mine, (string, int)[]? opp = null, string land = "forest", int turn = 5)
    {
        var mineDeck = TestHelpers.Deck(new[] { (land, 24) }.Concat(mine).ToArray());
        var oppDeck = TestHelpers.Deck(opp ?? new[] { ("forest", 24), ("grizzly", 16) });
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = new List<List<string>> { mineDeck, oppDeck }, Seed = seed, Cards = BCards.Db() });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, turn);
        return eng;
    }

    internal static GameEngine? LastEngine;
    internal static void Check(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
    }

    /// <summary>Pass (no stack) until `p` holds priority in `p`'s own next Main1 (a new turn: creatures that were there are unsick).</summary>
    internal static void NextMain(GameEngine eng, int p)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.ActivePlayer == p && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == p, 1500);
    }

    internal static PriorityActionRequest Prio(GameEngine eng, int p)
    {
        LastEngine = eng;
        TestHelpers.AutoHandleNonPriority(eng);
        for (int i = 0; i < 10 && eng.Pending is PriorityActionRequest o && o.PlayerIndex != p; i++)
        {
            var r = eng.SubmitDecision(new PriorityActionResponse(o.RequestId, o.PlayerIndex, PriorityActionType.Pass));
            if (!r.Ok) throw new Exception("Prio pass: " + r.Rejection);
            TestHelpers.AutoHandleNonPriority(eng);
        }
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != p) throw new Exception($"no priority for {p}: {eng.Pending?.GetType().Name}");
        return pr;
    }

    internal static bool Avail(GameEngine eng, int p, int obj, int idx = 0)
        => Prio(eng, p).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == obj && a.AbilityIndex == idx);

    /// <summary>Activate and answer the activation's own requests (target by id if given, else the first option; option 0 for
    /// cost and mana choices). Returns the priority submission's result.</summary>
    internal static SubmitResult Act(GameEngine eng, int p, int obj, int idx = 0, int? target = null, int costOption = 0, int manaOption = 0)
    {
        var pr = Prio(eng, p);
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.ActivateAbility, obj, idx));
        if (!r.Ok) return r;
        for (int i = 0; i < 5; i++)
        {
            SubmitResult rr;
            switch (eng.Pending)
            {
                case AbilityTargetsRequest t:
                    var o = target == null ? t.Options[0] : t.Options.First(x => x.Id == target);
                    rr = eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, p, ImmutableArray.Create(new Target(o.Type, o.Id)))); break;
                case AbilityCostChoiceRequest c: rr = eng.SubmitDecision(new AbilityCostChoiceResponse(c.RequestId, p, costOption)); break;
                case AbilityManaPaymentRequest m: rr = eng.SubmitDecision(new AbilityManaPaymentResponse(m.RequestId, p, manaOption)); break;
                case ManaSourcesRequest ms: rr = eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)); break; // 0.3.34: the suggestion
                default: return r;
            }
            if (!rr.Ok) throw new Exception("activation answer rejected: " + rr.Rejection);
        }
        return r;
    }

    internal static int Mana(GameEngine eng, int p) => TestHelpers.PlayLandThenTapAll(eng, p);
    internal static void Must(SubmitResult r, string what) => Assert.True(r.Ok, what + ": " + r.Rejection?.Reason);
    internal static int Opp(GameEngine eng, string def) => eng.State.Battlefield.First(id => eng.State.Objects[id].ControllerIndex == 1 && eng.State.Objects[id].DefinitionId == def);
    internal static StackItem Item(GameEngine eng, int sid) => eng.State.Stack.Single(s => s.StackId == sid);
    internal static int LastActivated(GameEngine eng) => eng.Log.OfType<AbilityActivatedEvent>().Last().Item.StackId;

    // ------------------------------------------------------------------ 602.2 order, 602.2a, 118.10, 603.3b
    [MtgTest]
    public static void Test_B1_Order_ItemBeforeCosts_TriggerAbove_B02_B09()
    {
        var eng = Game(9101, new[] { ("zorvax_mourner", 16) });
        int m = TestHelpers.SetupCreature(eng, 0, "zorvax_mourner"); // no {T}: usable the turn it enters
        NextMain(eng, 0);
        Mana(eng, 0);
        int life = eng.State.Players[0].Life;
        Prio(eng, 0);
        int logAt = eng.Log.Count;
        Must(Act(eng, 0, m), "{1}, sacrifice-self ability activates");
        var tail = eng.Log.Skip(logAt).ToList();
        int iAct = tail.FindIndex(e => e is AbilityActivatedEvent);
        int iMana = tail.FindIndex(e => e is ManaPoolSetEvent);
        int iSac = tail.FindIndex(e => e is ObjectMovedZoneEvent mv && mv.OldObjectId == m);
        Assert.True(iAct >= 0 && iMana > iAct && iSac > iMana, "602.2a: the ability is on the stack (logged) before any cost is paid; mana, then the sacrifice");
        int sid = ((AbilityActivatedEvent)tail[iAct]).Item.StackId;
        Assert.Equal(sid, ((ObjectMovedZoneEvent)tail[iSac]).CauseStackId ?? -1, "the cost move cites the ability's stack id");
        Assert.False(tail.Any(e => e is SpellCastEvent), "B37: activating is not casting (no cast fact)");
        Assert.True(eng.State.Stack.Length == 2 && eng.State.Stack[0].StackId == sid && eng.State.Stack[1].Kind == StackItemKind.TriggeredAbility,
            "the dies trigger from the sacrifice cost is put on the stack above the ability (603.3b, next time a player would get priority)");
        Assert.True(Item(eng, sid).SourceLki?.DefinitionId == "zorvax_mourner", "113.7a: the item keeps the source's last-known information");
        Check(eng);
        int hand = eng.State.Players[0].Hand.Length;
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life + 2, eng.State.Players[0].Life, "B09: the ability resolves without its source (113.7a)");
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "the dies trigger drew a card");
        Check(eng);
    }

    // ------------------------------------------------------------------ 602.2 rewind, 118.3, 119.4
    [MtgTest]
    public static void Test_B1_IllegalActivation_ChangesNothing_B01_B04_B07_B15()
    {
        var eng = Game(9102, new[] { ("zorvax_leech", 16) });
        int l = TestHelpers.SetupCreature(eng, 0, "zorvax_leech");
        void Rejected(string why, string cite)
        {
            Assert.False(Avail(eng, 0, l), "not offered: " + why);
            string h = GameSerialization.StateHash(eng.State); int n = eng.Log.Count;
            var r = Act(eng, 0, l);
            Assert.False(r.Ok, "rejected: " + why);
            Assert.True(r.Rejection!.Reason.Contains(cite), $"reason cites {cite}: {r.Rejection.Reason}");
            Assert.Equal(h, GameSerialization.StateHash(eng.State), "602.2: nothing changed (" + why + ")");
            Assert.Equal(n, eng.Log.Count, "602.2: nothing logged (" + why + ")");
            Assert.True(eng.Pending is PriorityActionRequest, "priority stays with the player");
        }
        Rejected("summoning sick", "302.6");
        NextMain(eng, 0);
        eng.TestSetLife(0, 1);
        Prio(eng, 0);
        Rejected("1 life, cost 2 life", "119.4");
        eng.TestSetLife(0, 20);
        Must(Act(eng, 0, l), "payable now");
        Assert.Equal(18, eng.State.Players[0].Life, "paid 2 life (119.4: paying life is losing life)");
        Assert.True(eng.State.Objects[l].Tapped, "paid {T}");
        TestHelpers.ResolveAll(eng);
        Prio(eng, 0);
        Rejected("tapped", "118.3");
        Check(eng);
    }

    // ------------------------------------------------------------------ 302.6 / 602.5a (the IsSick finding)
    [MtgTest]
    public static void Test_B1_SummoningSickness_OpponentsTurn_And_Q_B05_B08()
    {
        var eng = Game(9103, new[] { ("zorvax_squire", 8), ("zorvax_mystic", 8) });
        int sq = TestHelpers.SetupCreature(eng, 0, "zorvax_squire");
        Assert.False(Avail(eng, 0, sq), "B05: sick on the turn it entered");
        // The opponent's next turn: it entered during my turn, after my most recent turn began.
        TestHelpers.PassUntil(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0, 1500);
        Assert.False(Avail(eng, 0, sq), "302.6: still sick during the opponent's turn (the 0.3.0 IsSick said 'unsick' here)");
        Assert.True(Act(eng, 0, sq).Rejection!.Reason.Contains("302.6"), "rejected as sick on the opponent's turn");
        NextMain(eng, 0);
        Assert.True(Avail(eng, 0, sq), "unsick on my next turn");
        int my = TestHelpers.SetupCreature(eng, 0, "zorvax_mystic");
        Assert.True(eng.State.Objects[my].Tapped, "the mystic enters tapped");
        Assert.False(Avail(eng, 0, my, 1), "B08 FIX: tapped and sick: {Q} is blocked by 302.6 alone");
        Assert.True(Act(eng, 0, my, 1).Rejection!.Reason.Contains("302.6"), "the reason is summoning sickness");
        NextMain(eng, 0);
        Assert.False(Avail(eng, 0, my, 1), "untapped by my untap step: {Q} can't be paid (118.3)");
        Must(Act(eng, 0, my, 0), "{T}: gain 1");
        TestHelpers.ResolveAll(eng);
        Assert.True(Avail(eng, 0, my, 1), "tapped and unsick: {Q} is legal");
        int hand = eng.State.Players[0].Hand.Length;
        Assert.True(Act(eng, 0, my, 1).Ok && !eng.State.Objects[my].Tapped, "{Q} untaps it as a cost");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "{Q}: draw a card");
        Check(eng);
    }

    // ------------------------------------------------------------------ 602.5d
    [MtgTest]
    public static void Test_B1_SorceryTiming_B17_B18_B19()
    {
        var eng = Game(9104, new[] { ("zorvax_banner", 8), ("zorvax_harp", 8) });
        int b = TestHelpers.SetupCreature(eng, 0, "zorvax_banner");
        int h = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        NextMain(eng, 0);
        Mana(eng, 0);
        Assert.True(Avail(eng, 0, b), "B17: main phase, empty stack: sorcery timing holds");
        Must(Act(eng, 0, h), "harp's ability goes on the stack");
        Assert.False(Avail(eng, 0, b), "B18: the stack is not empty");
        Assert.True(Act(eng, 0, b).Rejection!.Reason.Contains("602.5d"), "reason cites 602.5d");
        TestHelpers.ResolveAll(eng);
        Assert.True(Avail(eng, 0, b), "empty stack again");
        int life = eng.State.Players[0].Life;
        Must(Act(eng, 0, b), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life + 3, eng.State.Players[0].Life, "B17 resolves");
        // B19 (not my main phase): this engine grants no priority in an upkeep with nothing to do, so the check runs where I do get
        // priority outside my main phase: the opponent's main phase, after the opponent passes.
        TestHelpers.PassUntil(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0, 1500);
        Assert.False(Avail(eng, 0, b), "B19: not during the opponent's turn (602.5d: my main phase only)");
        Check(eng);
    }

    // ------------------------------------------------------------------ 602.5b, 400.7
    [MtgTest]
    public static void Test_B1_OncePerTurn_PerObject_ResetsByTurn_B21_B23_B24()
    {
        var eng = Game(9105, new[] { ("zorvax_harp", 16) });
        int h1 = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        int h2 = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, h1), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.ActivationsThisTurn!.Contains(new ActivationUse(h1, 0)), "the use is recorded against the object id (400.7)");
        Assert.False(Avail(eng, 0, h1), "B21: once each turn");
        Assert.True(Act(eng, 0, h1).Rejection!.Reason.Contains("602.5b"), "reason cites 602.5b");
        Assert.True(Avail(eng, 0, h2), "B23: another object's limit is its own");
        Check(eng);
        NextMain(eng, 0);
        Assert.True(eng.State.ActivationsThisTurn == null, "uses end with the turn");
        Mana(eng, 0);
        Assert.True(Avail(eng, 0, h1), "B24: the limit resets next turn");
        Check(eng);
    }

    // ------------------------------------------------------------------ 113.7a, 608.2h (LKI), 608.2b
    [MtgTest]
    public static void Test_B1_SacrificedSource_ResolvesFromLki_Lifelink_B11()
    {
        var eng = Game(9106, new[] { ("zorvax_bomber", 16) });
        int bo = TestHelpers.SetupCreature(eng, 0, "zorvax_bomber");
        TestHelpers.SetupCreature(eng, 1, "grizzly");
        NextMain(eng, 0);
        int g = Opp(eng, "grizzly");
        int life = eng.State.Players[0].Life;
        Must(Act(eng, 0, bo, target: g), "activate");
        Assert.False(eng.State.Objects.ContainsKey(bo), "the bomber was sacrificed as a cost");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(g), "3 damage killed the 2/2");
        Assert.Equal(life + 3, eng.State.Players[0].Life, "608.2h: lifelink read from the gone source's last-known information");
        Check(eng);
    }

    [MtgTest]
    public static void Test_B1_TargetSacrificedAsCost_Fizzles_B03()
    {
        var eng = Game(9107, new[] { ("zorvax_flinger", 16) });
        int f = TestHelpers.SetupCreature(eng, 0, "zorvax_flinger");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, f, target: f), "targets are chosen before costs, so the flinger may target itself and be sacrificed");
        int sid = LastActivated(eng);
        TestHelpers.ResolveAll(eng);
        var res = eng.Log.OfType<SpellResolvedEvent>().Last(e => e.StackId == sid);
        Assert.Equal(SpellOutcome.Fizzle, res.Outcome, "608.2b: its only target is gone");
        Assert.False(eng.Log.SkipWhile(e => e is not AbilityActivatedEvent).Any(e => e is DamageDealtEvent), "no damage dealt");
        Check(eng);
    }

    [MtgTest]
    public static void Test_B1_TargetKilledInResponse_Fizzles_B33_And_RespondsToAbility_B20()
    {
        var eng = Game(9108, new[] { ("zorvax_archer", 8), ("zorvax_slinger", 8) });
        int a = TestHelpers.SetupCreature(eng, 0, "zorvax_archer");
        int s = TestHelpers.SetupCreature(eng, 0, "zorvax_slinger");
        TestHelpers.SetupCreature(eng, 1, "grizzly");
        NextMain(eng, 0);
        int g = Opp(eng, "grizzly");
        Must(Act(eng, 0, a, target: g), "activate");
        int sidA = LastActivated(eng);
        Assert.True(Avail(eng, 0, s), "an ability with no timing restriction can respond (B20)");
        Must(Act(eng, 0, s, target: g), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(g), "the slinger's 2 damage killed the grizzly first");
        Assert.Equal(SpellOutcome.Fizzle, eng.Log.OfType<SpellResolvedEvent>().Last(e => e.StackId == sidA).Outcome, "B33: the archer's ability fizzles");
        Check(eng);
    }

    // ------------------------------------------------------------------ 704.3/704.5a (B14 FIX)
    [MtgTest]
    public static void Test_B1_PayAllLife_LosesBeforeResolution_B14()
    {
        var eng = Game(9109, new[] { ("zorvax_pact", 16) });
        int p = TestHelpers.SetupCreature(eng, 0, "zorvax_pact");
        eng.TestSetLife(0, 3);
        Prio(eng, 0);
        Assert.True(Avail(eng, 0, p), "paying life equal to your total is legal (119.4)");
        Must(Act(eng, 0, p), "activate");
        Assert.True(eng.State.Players[0].HasLost, "704.5a is checked before anyone gets priority: the player loses");
        Assert.False(eng.Log.SkipWhile(e => e is not AbilityActivatedEvent).Any(e => e is CardDrawnEvent), "B14 FIX: nothing was drawn");
        Check(eng);
    }

    // ------------------------------------------------------------------ discard costs; hand-zone ability
    [MtgTest]
    public static void Test_B1_DiscardCost_ListsOwnHand_B13()
    {
        var eng = Game(9110, new[] { ("zorvax_rummager", 16) });
        int r = TestHelpers.SetupCreature(eng, 0, "zorvax_rummager");
        NextMain(eng, 0);
        var hand = eng.State.Players[0].Hand;
        Assert.True(hand.Length >= 2, "setup: a choice exists");
        var pr = Prio(eng, 0);
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, r, 0)).Ok);
        var req = eng.Pending as AbilityCostChoiceRequest ?? throw new Exception("expected a discard choice");
        Assert.Equal(string.Join(",", hand.OrderBy(x => x)), string.Join(",", req.Options.Select(o => o.Single()).OrderBy(x => x)),
            "every option is one card of the activator's own hand, and every such card is an option");
        int pick = req.Options[1][0];
        Assert.True(eng.SubmitDecision(new AbilityCostChoiceResponse(req.RequestId, 0, 1)).Ok);
        Assert.False(eng.State.Players[0].Hand.Contains(pick), "the chosen card was discarded");
        Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(e => e.OldObjectId == pick && e.NewObject.Zone == Zone.Graveyard), "it went to the graveyard (701.9a)");
        int h = eng.State.Players[0].Hand.Length;
        TestHelpers.ResolveAll(eng);
        Assert.Equal(h + 2, eng.State.Players[0].Hand.Length, "draw two");
        Check(eng);
    }

    [MtgTest]
    public static void Test_B1_HandZoneAbility_DiscardThisCard()
    {
        var eng = Game(9111, new[] { ("zorvax_cycler", 16) });
        TestHelpers.DrawUntilHas(eng, 0, "zorvax_cycler");
        TestHelpers.GoToMainFor(eng, 0);
        int c = TestHelpers.HandCardOf(eng, 0, "zorvax_cycler");
        Mana(eng, 0); // a fresh turn: DrawUntilHas/GoToMainFor stop at my Main1 with untapped lands
        Assert.True(Avail(eng, 0, c), "a hand-zone ability is offered for a card in hand");
        int hand = eng.State.Players[0].Hand.Length;
        Must(Act(eng, 0, c), "activate");
        Assert.False(eng.State.Players[0].Hand.Contains(c), "discarded as a cost");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand, eng.State.Players[0].Hand.Length, "discarded one, drew one");
        Check(eng);
    }

    // ------------------------------------------------------------------ mana allocation (ask 6: only when ambiguous)
    [MtgTest]
    public static void Test_B1_ManaChoice_OnlyWhenAmbiguous()
    {
        var eng = Game(9112, new[] { ("zorvax_harp", 6), ("mountain", 20) });
        int h = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        NextMain(eng, 0);
        Mana(eng, 0);
        var pool = eng.State.Players[0].Mana;
        Assert.True(pool.Green > 0 && pool.Red > 0, "setup: two colors floating");
        var pr = Prio(eng, 0);
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, h, 0)).Ok);
        var req = eng.Pending as AbilityManaPaymentRequest ?? throw new Exception("expected a mana choice");
        Assert.Equal(pool, req.Available, "the request shows the activator's own pool");
        Assert.Equal(2, req.Options.Length, "{1} from a G+R pool: two allocations");
        int red = req.Options.ToList().FindIndex(o => o.Red == 1);
        Assert.True(eng.SubmitDecision(new AbilityManaPaymentResponse(req.RequestId, 0, red)).Ok);
        Assert.Equal(pool.Red - 1, eng.State.Players[0].Mana.Red, "paid with red as chosen");
        Assert.Equal(pool.Green, eng.State.Players[0].Mana.Green, "green untouched");
        Assert.Equal(1, GameEngine.ManaAllocations(new ManaPool(0, 0, 0, 0, 3, 0), ManaCost.Parse("{1}")).Length, "one color: no choice, no request");
        Check(eng);
    }

    // ------------------------------------------------------------------ remaining effect/cost shapes
    [MtgTest]
    public static void Test_B1_Counters_RemoveCost_AddEffect_Players()
    {
        var eng = Game(9113, new[] { ("zorvax_grower", 5), ("zorvax_shedder", 5), ("zorvax_hexer", 3), ("zorvax_witch", 3) });
        int gr = TestHelpers.SetupCreature(eng, 0, "zorvax_grower");
        int sh = TestHelpers.SetupCreature(eng, 0, "zorvax_shedder");
        int hx = TestHelpers.SetupCreature(eng, 0, "zorvax_hexer");
        int wi = TestHelpers.SetupCreature(eng, 0, "zorvax_witch");
        NextMain(eng, 0);
        Assert.False(Avail(eng, 0, sh), "no +1/+1 counter to remove (118.3)");
        Mana(eng, 0);
        Must(Act(eng, 0, gr, target: sh), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.State.Objects[sh].PlusOneCounters, "addCounters on the target");
        int ol = eng.State.Players[1].Life;
        Must(Act(eng, 0, sh, target: 1), "activate");
        Assert.Equal(0, eng.State.Objects[sh].PlusOneCounters, "the counter was removed as a cost");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(ol - 1, eng.State.Players[1].Life, "1 damage to the target player");
        Must(Act(eng, 0, hx), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(ol - 2, eng.State.Players[1].Life, "each opponent loses 1");
        Must(Act(eng, 0, wi, target: 1), "activate");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(ol - 3, eng.State.Players[1].Life, "target player loses 1");
        Check(eng);
    }

    [MtgTest]
    public static void Test_B1_OnlyTheController_MayActivate()
    {
        var eng = Game(9114, new[] { ("zorvax_harp", 16) });
        int h = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        TestHelpers.PassUntil(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1, 1500);
        Assert.False(Avail(eng, 1, h), "602.2: only the controller activates");
        Assert.True(Act(eng, 1, h).Rejection!.Reason.Contains("602.2"), "reason cites 602.2");
        Check(eng);
    }

    // ------------------------------------------------------------------ §4: a 616.1 pause inside an activation (both orders)
    private static (GameEngine eng, int pyre, int stackId, int life) PausedPyre(ulong seed)
    {
        var eng = Game(seed, new[] { ("zorvax_rest", 3), ("zorvax_hush", 3), ("zorvax_pyre", 4), ("zorvax_ward_life", 3), ("zorvax_ward_life2", 3) });
        TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
        TestHelpers.SetupCreature(eng, 0, "zorvax_hush");
        TestHelpers.SetupCreature(eng, 0, "zorvax_ward_life");
        TestHelpers.SetupCreature(eng, 0, "zorvax_ward_life2");
        int py = TestHelpers.SetupCreature(eng, 0, "zorvax_pyre");
        int life = eng.State.Players[0].Life;
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            var pr = Prio(eng, 0);
            Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, py, 0)).Ok);
            if (eng.Pending is AbilityTargetsRequest t)
                Assert.True(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1)))).Ok);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        return (eng, py, LastActivated(eng), life);
    }

    [MtgTest]
    public static void Test_B1_PauseInActivation_PayLifeThenSacrifice_BothOrders()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var (eng, py, sid, life0) = PausedPyre(9120);
            var r1 = eng.Pending as ReplacementOrderRequest ?? throw new Exception("pay-life cost pauses: two life-loss replacements (616.1)");
            Assert.Equal(sid, eng.StagedActivationRemainderStackId ?? -1, "the staged remainder pays for the ability on the stack");
            Assert.True(Item(eng, sid).Kind == StackItemKind.ActivatedAbility, "the item is on the stack during the pause");
            Assert.True(eng.State.Battlefield.Contains(py), "the sacrifice is not paid yet");
            Check(eng);
            var o1 = reverse ? r1.CandidateReplacementIds.Reverse().ToImmutableArray() : r1.CandidateReplacementIds;
            Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(r1.RequestId, 0, o1)).Ok);
            Assert.Equal(life0, eng.State.Players[0].Life, "the life payment was skipped by a replacement; the cost still counts as paid (118.11)");
            var r2 = eng.Pending as ReplacementOrderRequest ?? throw new Exception("the remaining sacrifice pauses again: two dies replacements");
            Assert.Equal(sid, eng.StagedActivationRemainderStackId ?? -1, "re-staged remainder, same ability");
            Check(eng);
            var o2 = reverse ? r2.CandidateReplacementIds.Reverse().ToImmutableArray() : r2.CandidateReplacementIds;
            var restFirst = eng.State.ReplacementEffects.First(e => e.Id == o2[0]).SourceDefId == "zorvax_rest";
            Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(r2.RequestId, 0, o2)).Ok);
            var moved = eng.Log.OfType<ObjectMovedZoneEvent>().Last(e => e.OldObjectId == py);
            Assert.Equal(restFirst ? Zone.Exile : Zone.Hand, moved.NewObject.Zone, "the chosen order decides where the sacrificed pyre went (fresh at resume, I18)");
            Assert.Equal(sid, moved.CauseStackId ?? -1, "the cost move cites the ability");
            Assert.True(eng.State.Stack.Any(s => s.StackId == sid), "still on the stack after both costs");
            Assert.True(eng.StagedActivationRemainderStackId == null, "nothing staged after the last resume");
            int ol = eng.State.Players[1].Life;
            TestHelpers.ResolveAll(eng);
            Assert.Equal(ol - 2, eng.State.Players[1].Life, "the ability resolves from LKI: 2 damage");
            Check(eng);
        }
    }

    [MtgTest]
    public static void Test_B1_PauseInActivation_UnpayableAtResume_Throws()
    {
        var (eng, py, sid, _) = PausedPyre(9120);
        var r1 = (ReplacementOrderRequest)eng.Pending!;
        int victim = eng.State.Battlefield.First(id => eng.State.Objects[id].ControllerIndex == 1 && eng.State.Objects[id].Zone == Zone.Battlefield);
        eng.TestCostStepRewrite = st => st is CostMoveStep mv ? mv with { ObjectId = victim } : st; // "the cost's object is not the activator's any more"
        try
        {
            string? msg = null;
            try { eng.SubmitDecision(new ReplacementOrderResponse(r1.RequestId, 0, r1.CandidateReplacementIds)); }
            catch (InvalidOperationException ex) { msg = ex.Message; }
            Assert.True(msg != null && msg.Contains("not payable at resume"), "fail-hard with the assert's message, got: " + (msg ?? "no exception"));
            Assert.True(eng.State.Battlefield.Contains(victim), "the opponent's permanent was not sacrificed silently");
        }
        finally { eng.TestCostStepRewrite = null; }
    }

    // ------------------------------------------------------------------ 115.1 / 701.6: counter target spell can't target an ability (B35)
    [MtgTest]
    public static void Test_B1_CounterTargetSpell_CannotTargetAnAbility_B35()
    {
        var eng = Game(9121, new[] { ("zorvax_harp", 16) }, new[] { ("island", 24), ("cancel", 16) });
        int h = TestHelpers.SetupCreature(eng, 0, "zorvax_harp");
        TestHelpers.DrawUntilHas(eng, 1, "cancel");
        NextMain(eng, 0);
        TestHelpers.TapAllLands(eng, 1); // opponent floats mana? (pools empty between steps; recheck below)
        Mana(eng, 0);
        Must(Act(eng, 0, h), "activate");
        var pr1 = Prio(eng, 1);
        int cancel = TestHelpers.HandCardOf(eng, 1, "cancel");
        Assert.True(cancel >= 0, "setup: the opponent holds Cancel");
        Assert.False(pr1.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == cancel), "only an ability is on the stack: Cancel has no legal target");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr1.RequestId, 1, PriorityActionType.CastSpell, cancel));
        Assert.False(r.Ok, "casting it is rejected");
        Assert.True(r.Rejection!.Reason.Contains("legal target"), "reason: no legal target");
        Check(eng);
    }

    // ------------------------------------------------------------------ decision registration (with decoy) and the §3 requirement
    /// <summary>Every concrete DecisionRequest/DecisionResponse in `asm` (plus `extra`) is registered as a JsonDerivedType; returns the misses.</summary>
    public static List<string> UnregisteredDecisionTypes(Assembly asm, params Type[] extra)
    {
        var miss = new List<string>();
        foreach (var root in new[] { typeof(DecisionRequest), typeof(DecisionResponse) })
        {
            var reg = root.GetCustomAttributes<JsonDerivedTypeAttribute>().Select(a => a.DerivedType).ToHashSet();
            foreach (var t in asm.GetTypes().Concat(extra).Where(t => root.IsAssignableFrom(t) && !t.IsAbstract))
                if (!reg.Contains(t)) miss.Add(t.Name);
        }
        return miss;
    }

    public sealed record DecoyRequest(int RequestId, int PlayerIndex) : DecisionRequest(RequestId, PlayerIndex, "Decoy");

    [MtgTest]
    public static void Test_B1_EveryDecisionType_IsJsonRegistered_WithDecoy()
    {
        var miss = UnregisteredDecisionTypes(typeof(GameEngine).Assembly);
        Assert.True(miss.Count == 0, "unregistered decision types: " + string.Join(", ", miss));
        Assert.True(UnregisteredDecisionTypes(typeof(GameEngine).Assembly, typeof(DecoyRequest)).Contains(nameof(DecoyRequest)), "the check catches an unregistered type (decoy)");
        // and the new pairs round-trip through the log
        var req = new AbilityCostChoiceRequest(1, 0, 5, 0, "discard", 1, ImmutableArray.Create(ImmutableArray.Create(7)));
        var resp = new AbilityCostChoiceResponse(1, 0, 0);
        var log = new List<GameEvent> { new DecisionLoggedEvent(1, req, resp) };
        var back = GameSerialization.LogFromJson(GameSerialization.LogToJson(log));
        Assert.True(back[0] is DecisionLoggedEvent d && d.Request is AbilityCostChoiceRequest && d.Response is AbilityCostChoiceResponse, "DecisionLoggedEvent carries the new types");
    }

    /// <summary>Ruling 50fa442 §3 (a): each new request lists every legal answer; every listed answer is accepted (on a fresh
    /// replica of the scenario) and an unlisted one is rejected with nothing changed. (b) is checked inline per type.</summary>
    [MtgTest]
    public static void Test_B1_NewRequests_ListAllLegalOptions_AndOnlyVisibleInfo()
    {
        // AbilityTargetsRequest: archer at a battlefield with several creatures.
        GameEngine TargetScenario()
        {
            var e = Game(9130, new[] { ("zorvax_archer", 16) });
            TestHelpers.SetupCreature(e, 0, "zorvax_archer");
            TestHelpers.SetupCreature(e, 1, "grizzly");
            NextMain(e, 0);
            int a = e.State.Battlefield.First(id => e.State.Objects[id].DefinitionId == "zorvax_archer");
            var pr = Prio(e, 0);
            Assert.True(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, a, 0)).Ok);
            return e;
        }
        var t0 = TargetScenario();
        var treq = (AbilityTargetsRequest)t0.Pending!;
        var creatures = t0.State.Battlefield.Where(id => t0.Cards.Get(t0.State.Objects[id].DefinitionId).IsCreature).OrderBy(x => x).ToList();
        Assert.Equal(string.Join(",", creatures), string.Join(",", treq.Options.Select(o => o.Id).OrderBy(x => x)), "(a) every creature on the battlefield is listed");
        Assert.True(treq.Options.All(o => o.Type == TargetType.Permanent && t0.State.Battlefield.Contains(o.Id)), "(b) only public objects");
        for (int i = 0; i < treq.Options.Length; i++)
        {
            var e = TargetScenario(); var q = (AbilityTargetsRequest)e.Pending!;
            Assert.True(e.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(q.Options[i].Type, q.Options[i].Id)))).Ok, $"target option {i} accepted");
            Check(e);
        }
        string h0 = GameSerialization.StateHash(t0.State); int n0 = t0.Log.Count;
        Assert.False(t0.SubmitDecision(new AbilityTargetsResponse(treq.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1)))).Ok, "an unlisted target is rejected");
        Assert.True(h0 == GameSerialization.StateHash(t0.State) && n0 == t0.Log.Count, "and nothing changed");

        // AbilityCostChoiceRequest: rummager with a full hand.
        GameEngine CostScenario()
        {
            var e = Game(9110, new[] { ("zorvax_rummager", 16) });
            int r = TestHelpers.SetupCreature(e, 0, "zorvax_rummager");
            NextMain(e, 0);
            var pr = Prio(e, 0);
            Assert.True(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, r, 0)).Ok);
            return e;
        }
        var c0 = CostScenario();
        var creq = (AbilityCostChoiceRequest)c0.Pending!;
        Assert.True(creq.Options.All(o => o.Length == creq.Count && o.All(id => c0.State.Players[0].Hand.Contains(id))), "(b) options are the activator's own hand");
        Assert.Equal(c0.State.Players[0].Hand.Length, creq.Options.Length, "(a) every 1-card set of that hand is listed");
        for (int i = 0; i < creq.Options.Length; i++)
        {
            var e = CostScenario(); var q = (AbilityCostChoiceRequest)e.Pending!;
            Assert.True(e.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, i)).Ok, $"cost option {i} accepted");
            Check(e);
        }
        Assert.False(c0.SubmitDecision(new AbilityCostChoiceResponse(creq.RequestId, 0, creq.Options.Length)).Ok, "an unlisted option is rejected");

        // AbilityManaPaymentRequest: harp with a two-color pool.
        GameEngine ManaScenario()
        {
            var e = Game(9112, new[] { ("zorvax_harp", 6), ("mountain", 20) });
            int h = TestHelpers.SetupCreature(e, 0, "zorvax_harp");
            NextMain(e, 0);
            Mana(e, 0);
            var pr = Prio(e, 0);
            Assert.True(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, h, 0)).Ok);
            return e;
        }
        var m0 = ManaScenario();
        var mreq = (AbilityManaPaymentRequest)m0.Pending!;
        Assert.Equal(m0.State.Players[0].Mana, mreq.Available, "(b) the activator's own pool only");
        var expect = GameEngine.ManaAllocations(mreq.Available, mreq.Cost);
        Assert.Equal(expect.Length, mreq.Options.Length, "(a) every allocation is listed");
        for (int i = 0; i < mreq.Options.Length; i++)
        {
            var e = ManaScenario(); var q = (AbilityManaPaymentRequest)e.Pending!;
            Assert.True(e.SubmitDecision(new AbilityManaPaymentResponse(q.RequestId, 0, i)).Ok, $"mana option {i} accepted");
            Check(e);
        }
        Assert.False(m0.SubmitDecision(new AbilityManaPaymentResponse(mreq.RequestId, 0, -1)).Ok, "an unlisted option is rejected");

        // 0.3.2 (B2) ManaChoiceRequest: prism ({T}: add one mana of any color). Asked after the cost (605.3b/106.1).
        GameEngine ChoiceScenario()
        {
            var e = Game(9131, new[] { ("zorvax_prism", 16) });
            int pz = TestHelpers.SetupCreature(e, 0, "zorvax_prism");
            NextMain(e, 0);
            var pr = Prio(e, 0);
            Assert.True(e.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, pz, 0)).Ok);
            return e;
        }
        var k0 = ChoiceScenario();
        var kreq = (ManaChoiceRequest)k0.Pending!;
        Assert.Equal("White,Blue,Black,Red,Green", string.Join(",", kreq.Options), "(a) every color the ability can add is listed");
        Assert.True(kreq.PlayerIndex == 0 && k0.State.Objects[kreq.SourceObjectId].ControllerIndex == 0 && kreq.Amount == 1,
            "(b) the request names only the activator, its own permanent and the amount (public information)");
        for (int i = 0; i < kreq.Options.Length; i++)
        {
            var e = ChoiceScenario(); var q = (ManaChoiceRequest)e.Pending!;
            var before = e.State.Players[0].Mana;
            Assert.True(e.SubmitDecision(new ManaChoiceResponse(q.RequestId, 0, i)).Ok, $"color option {i} accepted");
            Assert.Equal(before.Total + 1, e.State.Players[0].Mana.Total, "one mana added");
            Assert.Equal(1, e.State.Players[0].Mana.ForColor(q.Options[i]) - before.ForColor(q.Options[i]), "of the chosen color");
            Check(e);
        }
        string kh = GameSerialization.StateHash(k0.State); int kn = k0.Log.Count;
        Assert.False(k0.SubmitDecision(new ManaChoiceResponse(kreq.RequestId, 0, kreq.Options.Length)).Ok, "an unlisted option is rejected");
        Assert.False(k0.SubmitDecision(new ManaChoiceResponse(kreq.RequestId, 1, 0)).Ok, "another player's answer is rejected");
        Assert.True(kh == GameSerialization.StateHash(k0.State) && kn == k0.Log.Count, "and nothing changed");
    }
}
