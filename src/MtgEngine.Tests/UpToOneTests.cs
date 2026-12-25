using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"Up to one target" in an ability and a spell, "target tapped creature", loyalty abilities at instant speed, and exile until its owner's next end step (D108): The Wandering Emperor,
/// The Eternal Wanderer's [+1], Banishing Slash. [wotc] = a Wizards ruling with its date. Every scenario ends with ValidateState and replay (Done).</summary>
public static class UpToOneTests
{
    private static List<int> SamuraiOf(GameEngine eng, int p) => eng.State.Battlefield.Where(x => O(eng, x).IsToken && O(eng, x).ControllerIndex == p && eng.Cards.Get(O(eng, x).DefinitionId).Name == "Samurai").ToList();
    private static int Counters(GameEngine eng, int id) => O(eng, id).PlusOneCounters;
    private static void Tap(GameEngine eng, int id, bool tapped = true) => eng.TestFact(new ObjectTappedEvent(0, id, tapped));
    /// <summary>The ability, with this target or none.</summary>
    internal static SubmitResult Uses(GameEngine eng, int id, int idx, int? target, int p = 0)
    {
        PassTo(eng, p); var r = eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, p, PriorityActionType.ActivateAbility, id, idx));
        if (!r.Ok || eng.Pending is not AbilityTargetsRequest q) return r;
        return eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, p, target is int t ? ImmutableArray.Create(new Target(TargetType.Permanent, t)) : ImmutableArray<Target>.Empty));
    }
    /// <summary>Player 0 casts Banishing Slash with this target or none; it is on the stack.</summary>
    private static TargetSelectionRequest? Casts(GameEngine eng, int? target)
    {
        int h = Put(eng, 0, Slash, Zone.Hand); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.CastSpell, h)));
        var q = eng.Pending as TargetSelectionRequest;
        if (q != null) Ok(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, target is int t ? ImmutableArray.Create(new Target(TargetType.Permanent, t)) : ImmutableArray<Target>.Empty)));
        OnStack(eng, Slash); return q;
    }

    [MtgTest]
    public static void Test_UpToOne_LoadsAndSays()
    {
        LoadsAndSays("walker-wandering-emperor", "(loyalty 3)", "As long as The Wandering Emperor entered this turn", "any time you could cast an instant", "+1: ", "up to one target creature", "first strike until end of turn", "\u22121: ", "Samurai", "\u22122: ", "xile target tapped creature", "gain two life");
        LoadsAndSays("walker-eternal-wanderer", "(loyalty 5)", "No more than one creature can attack", "+1: ", "xile up to one target artifact or creature", "that player's next end step", "0: ", "double strike", "\u22124: ", "or each player, choose a creature that player controls");
        LoadsAndSays("walker-banishing-slash", "estroy up to one target artifact, enchantment, or tapped creature", "if you control an artifact and an enchantment", "Samurai");
    }

    // ------------------------------------------------------------------ The Wandering Emperor
    /// <summary>[wotc 2022-02-18], 606.3: cast in an opponent's combat she uses an ability at once, one that turn; [-2] exiles the tapped attacker; from the next turn only at sorcery speed.</summary>
    [MtgTest]
    public static void Test_Emperor_InTheirCombat()
    {
        Holds(Planeswalkers.Ablation.SorceryOnly, () =>
        {
            var eng = Play(108010, 2, new[] { (1, "z_big"), (1, Bear) }, Emperor); int big = One(eng, "z_big", 1), life = Life(eng, 0), h = Put(eng, 0, Emperor, Zone.Hand);
            Attacks(eng, 1, (big, 0)); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); TestHelpers.Cast(eng, 0, h); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
            Assert.Equal(TurnStep.DeclareAttackers, eng.State.Step, "still their attack"); int w = One(eng, Emperor, 0); Assert.Equal("0,1,2", string.Join(",", Offered(eng, w)), "every ability is offered");
            var q = eng.Pending; Ok(eng.SubmitDecision(new PriorityActionResponse(q!.RequestId, 0, PriorityActionType.ActivateAbility, w, 2))); var t = (AbilityTargetsRequest)eng.Pending!;
            Assert.Equal((big.ToString(), true), (string.Join(",", t.Options.Select(o => o.Id)), t.Min == null), "only the tapped creature, and it is not \"up to\"");
            No(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray<Target>.Empty)), "exactly 1", "no target"); Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, big)))));
            No(Use(eng, w, 0), "606.3", "a second one that turn"); Settle(eng); Assert.Equal((false, life + 2, 1), (OnBf(eng, big), Life(eng, 0), Loyal(eng, w)), "exiled; two life; 3 - 2"); Assert.Equal(1, eng.State.Exile.Count(x => O(eng, x).DefinitionId == "z_big"), "in exile");
            No(Use(eng, w, 0), "606.3", "still one a turn"); int turn = eng.State.TurnNumber; Rested(eng); Assert.True(eng.State.TurnNumber > turn && Offered(eng, w).Count > 0, "on your own turn");
            LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); No(ActivatedAbilityTests.Act(eng, 0, w, 0), "606.3", "their next turn, at instant speed"); Done(eng);
        });
    }

    /// <summary>608.2b: the target of [-2] is untapped in response: the ability does nothing, no life either.</summary>
    [MtgTest]
    public static void Test_Emperor_TargetUntapped()
    {
        foreach (bool untap in new[] { false, true })
        {
            var eng = Play(108020, 2, new[] { (0, Emperor), (1, Bear) }); int w = One(eng, Emperor, 0), b = One(eng, Bear, 1), life = Life(eng, 0); Tap(eng, b);
            Ok(Uses(eng, w, 2, b)); if (untap) Tap(eng, b, false); Settle(eng); Assert.Equal((untap, life + (untap ? 0 : 2), 1), (OnBf(eng, b), Life(eng, 0), Loyal(eng, w)), untap ? "untapped" : "tapped"); Done(eng);
        }
    }

    /// <summary>115.6: [+1] without a target, by choice or because there is none, is only the loyalty; with one, both parts are about that creature; an illegal target gets neither.</summary>
    [MtgTest]
    public static void Test_Emperor_PlusOne()
    {
        var eng = Play(108030, 2, new[] { (0, Emperor), (0, Bear), (1, "v_hex") }); int w = One(eng, Emperor, 0), b = One(eng, Bear, 0); PassTo(eng, 0);
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, w, 0))); var q = (AbilityTargetsRequest)eng.Pending!; Assert.Equal((0, 1, b.ToString()), (q.Min ?? -1, q.Max ?? -1, string.Join(",", q.Options.Select(o => o.Id))), "up to one; not the hexproof one");
        No(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, b), new Target(TargetType.Permanent, b)))), "at most 1", "two");
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, 0, ImmutableArray<Target>.Empty))); Settle(eng); Assert.Equal((4, 0, false), (Loyal(eng, w), Counters(eng, b), Has(eng, b, "first_strike")), "none chosen");
        Rested(eng); Ok(Uses(eng, w, 0, b)); Settle(eng); Assert.Equal((5, 1, true), (Loyal(eng, w), Counters(eng, b), Has(eng, b, "first_strike")), "both on the creature"); Rested(eng); Assert.Equal((1, false), (Counters(eng, b), Has(eng, b, "first_strike")), "until end of turn");
        Ok(Uses(eng, w, 0, b)); Steal(eng, b, 1); eng.TestMoveObject(b, Zone.Graveyard); Settle(eng); Assert.Equal(6, Loyal(eng, w), "the target is gone"); Done(eng);
        var e2 = Play(108031, 2, new[] { (0, Emperor) }); int w2 = One(e2, Emperor, 0); PassTo(e2, 0); Assert.Equal("0,1", string.Join(",", Offered(e2, w2)), "[+1] with no creature anywhere; [-2] needs one"); Ok(Uses(e2, w2, 0, null)); Settle(e2); Assert.Equal(4, Loyal(e2, w2), "the loyalty only");
        Rested(e2); Ok(Uses(e2, w2, 1, null)); Settle(e2); var s = SamuraiOf(e2, 0).Single(); Assert.True(Has(e2, s, "vigilance") && EffectHooks.FullPower(O(e2, s), e2.State, e2.Cards) == 2 && Loyal(e2, w2) == 3, "[-1]: a 2/2 with vigilance"); Done(e2);
    }

    // ------------------------------------------------------------------ The Eternal Wanderer's [+1]
    /// <summary>[wotc 2023-02-04]: "that player" is the owner, whoever controlled it. Yours is back this turn, an opponent's at their next end step, also when the Wanderer is gone.</summary>
    [MtgTest]
    public static void Test_Wanderer_ReturnsAtOwnersEndStep()
    {
        foreach (string what in new[] { "yours", "theirs", "stolen", "Wanderer gone" })
        {
            void Run()
            {
                int owner = what == "yours" ? 0 : 1; var eng = Play(108040, 3, new[] { (0, Wanderer), (owner, Bear) }); int w = One(eng, Wanderer, 0), b = One(eng, Bear, owner); if (what == "stolen") { Steal(eng, b, 0); PassTo(eng, 0); }
                Ok(Uses(eng, w, 0, b)); Settle(eng); Assert.True(!OnBf(eng, b) && Loyal(eng, w) == 6 && eng.State.Exile.Length == 1, "exiled"); if (what == "Wanderer gone") eng.TestMoveObject(w, Zone.Graveyard);
                int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.Battlefield.Any(x => O(e, x).DefinitionId == Bear)); int back = eng.State.Battlefield.Single(x => O(eng, x).DefinitionId == Bear);
                Assert.Equal((turn + owner, TurnStep.End, owner, owner), (eng.State.TurnNumber, eng.State.Step, eng.State.ActivePlayer, O(eng, back).ControllerIndex), what); Done(eng);
            }
            if (what == "yours") Run(); else Holds(Planeswalkers.Ablation.ReturnAtControllers, Run);
        }
    }

    /// <summary>[wotc 2023-02-04]: a token stays gone; an Aura on it is put into the graveyard, Equipment stays; "at the beginning of the end step" of the returned card is too late; 903.9a: a commander put into
    /// the command zone stays there. No target: only the loyalty.</summary>
    [MtgTest]
    public static void Test_Wanderer_WhatReturns()
    {
        var eng = Play(108050, 2, new[] { (0, Wanderer), (0, "v_dusk"), (0, "z_stick") }, "v_aura"); int w = One(eng, Wanderer, 0), d = One(eng, "v_dusk", 0), stick = One(eng, "z_stick", 0), life = Life(eng, 0);
        eng.TestMoveObject(eng.State.Objects.Values.First(o => o.OwnerIndex == 0 && o.DefinitionId == "v_aura").Id, Zone.Battlefield); if (eng.Pending is EntryChoiceRequest) AuraTests.Choose(eng, d); int aura = One(eng, "v_aura", 0); Assert.Equal(d, Host(eng, aura) ?? 0, "setup"); Attach(eng, stick, d);
        Ok(Uses(eng, w, 0, d)); Settle(eng); Assert.Equal((0, true, null), (All(eng, "v_aura", 0).Count, OnBf(eng, stick), Host(eng, stick)), "the Aura goes, the Equipment stays");
        LeaveForced.Until(eng, e => All(e, "v_dusk", 0).Count == 1); int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > turn && e.State.Step == TurnStep.Main1); Assert.Equal(life, Life(eng, 0), "not that end step"); LeaveForced.Until(eng, e => e.State.TurnNumber > turn + 1); Assert.Equal(life + 1, Life(eng, 0), "the next one"); Done(eng);
        var e2 = Play(108051, 2, new[] { (0, Wanderer) }); int w2 = One(e2, Wanderer, 0); Ok(Uses(e2, w2, 1, null)); Settle(e2); int tok = SamuraiOf(e2, 0).Single(); Assert.True(Has(e2, tok, "double_strike") && Loyal(e2, w2) == 5, "[0]: a Samurai with double strike");
        Rested(e2); Ok(Uses(e2, w2, 0, tok)); Settle(e2); Rested(e2); Assert.Equal((0, 6), (SamuraiOf(e2, 0).Count, Loyal(e2, w2)), "a token stays gone"); Ok(Uses(e2, w2, 0, null)); Settle(e2); Assert.Equal(7, Loyal(e2, w2), "no target"); Done(e2);
    }
    [MtgTest]
    public static void Test_Wanderer_Commander()
    {
        foreach (bool command in new[] { false, true })
        {
            var eng = BoardOn(Db2(), 108060, new[] { 6, 0 }, new[] { (0, Wanderer) }, Array.Empty<string>(), new List<List<string>> { new() { "z_elder" }, new() { "z_elder" } }); int c = eng.State.Command.First(x => O(eng, x).OwnerIndex == 1);
            eng.TestMoveObject(c, Zone.Battlefield); Rested(eng); int w = One(eng, Wanderer, 0); c = One(eng, "z_elder", 1); Ok(Uses(eng, w, 0, c));
            LeaveForced.Until(eng, e => e.Pending is CommanderZoneChoiceRequest); Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(eng.Pending!.RequestId, 1, command))); Settle(eng); Rested(eng);
            Assert.Equal((command ? 0 : 1, command ? 1 : 0), (All(eng, "z_elder", 1).Count, eng.State.Command.Count(x => O(eng, x).OwnerIndex == 1)), command ? "it stays in the command zone" : "back from exile"); Done(eng);
        }
    }
    /// <summary>800.4a: the owner has left: nothing returns, and the game goes on.</summary>
    [MtgTest]
    public static void Test_Wanderer_OwnerLeaves()
    {
        var eng = Play(108070, 3, new[] { (0, Wanderer), (1, Bear) }); Ok(Uses(eng, One(eng, Wanderer, 0), 0, One(eng, Bear, 1))); Settle(eng); Assert.Equal(1, eng.State.DelayedTriggers.Length, "waiting"); eng.LeavePlayer(1); Assert.Equal(0, eng.State.DelayedTriggers.Length, "that step never comes"); Rested(eng); Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == Bear), "gone with its owner"); Done(eng);
    }

    // ------------------------------------------------------------------ Banishing Slash
    /// <summary>[wotc 2022-02-18], 608.2b-c: no target still makes the token; an illegal one makes nothing happen; "then" looks after the destruction; one permanent of both types is enough.</summary>
    [MtgTest]
    public static void Test_Slash()
    {
        void Case(string what, int tokens, (int, string)[] board, Func<GameEngine, int?> target, Action<GameEngine>? after = null, string gone = "")
        {
            var eng = Play(108080, 2, board, Slash); int? t = target(eng); var q = Casts(eng, t); after?.Invoke(eng); Settle(eng);
            Assert.Equal((tokens, gone == ""), (SamuraiOf(eng, 0).Count, t == null || OnBf(eng, t.Value)), what); if (SamuraiOf(eng, 0).FirstOrDefault() is int s and not 0) Assert.True(Has(eng, s, "vigilance"), what); Done(eng);
        }
        int? None(GameEngine e) => null;
        Case("no target, both", 1, new[] { (0, "z_rock2"), (0, "w_ward"), (1, "z_rock2") }, None); Case("nothing to target", 0, Array.Empty<(int, string)>(), None); Case("no target, an artifact only", 0, new[] { (0, "z_rock2"), (1, "w_ward") }, None);
        Case("no target, one that is both", 1, new[] { (0, "v_both") }, None); Case("your only artifact is the target", 0, new[] { (0, "z_rock2"), (0, "w_ward") }, e => One(e, "z_rock2", 0), gone: "x"); Case("theirs", 1, new[] { (0, "v_both"), (1, "w_ward") }, e => One(e, "w_ward", 1), gone: "x");
        int? Tapped(GameEngine e) { int b = One(e, Bear, 1); Tap(e, b); return b; }
        Case("a tapped creature", 1, new[] { (0, "v_both"), (1, Bear) }, Tapped, gone: "x"); Case("untapped in response", 0, new[] { (0, "v_both"), (1, Bear) }, Tapped, e => Tap(e, One(e, Bear, 1), false));
        Case("indestructible", 1, new[] { (0, "v_both"), (1, "v_hardrock") }, e => One(e, "v_hardrock", 1));
        var eng = Play(108081, 2, new[] { (1, Bear), (1, "v_hexrock"), (1, "z_rock2"), (0, Bear) }, Slash); int mine = One(eng, Bear, 0); Tap(eng, mine); var q = Casts(eng, null)!;
        Assert.Equal((string.Join(",", new[] { mine, One(eng, "z_rock2", 1) }.OrderBy(x => x)), 0, 1), (string.Join(",", q.Options.Select(o => o.Id).OrderBy(x => x)), q.Min, q.Max), "tapped creatures and artifacts, not a hexproof one"); Settle(eng); Done(eng);
    }
}
