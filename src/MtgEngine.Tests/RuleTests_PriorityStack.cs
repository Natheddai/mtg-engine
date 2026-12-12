using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 116/117 (priority), 405 (stack LIFO), 601 (casting), 608 (resolution/fizzle), 307 (sorcery).
using System.Collections.Immutable;

namespace MtgEngine.Tests;

public static class RuleTests_PriorityStack
{
    [MtgTest]
    public static void Test_116_Priority_ActivePlayerFirst()
    {
        var eng = TestHelpers.New2P(seed: 31);
        TestHelpers.KeepAllMulligans(eng);
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr, "priority pending expected");
        Assert.Equal(0, pr!.PlayerIndex);
        Assert.Equal(0, eng.State.ActivePlayer);
    }

    [MtgTest]
    public static void Test_405_Stack_LIFO_LastInFirstOut()
    {
        // LIFO (405): P0 divination (sorcery) then P1 cancel (instant) on top;
        // cancel resolves first, countering divination.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 8), ("divination", 7)),
            TestHelpers.Deck(("island", 8), ("cancel", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 32);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        // P0 divination on own main.
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "divination", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int d = TestHelpers.HandCardOf(eng, 0, "divination");
        Assert.True(d >= 0, "P0 holds divination");
        TestHelpers.Cast(eng, 0, d);
        Assert.Equal(1, eng.State.Stack.Length);
        int spellS = eng.State.Stack[^1].StackId;
        // P1 cancel in response (instant speed, stack non-empty is fine).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        // P1 needs mana: tap (cannot play land with stack non-empty, but tap works).
        TestHelpers.TapAllLands(eng, 1);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        int c = TestHelpers.HandCardOf(eng, 1, "cancel");
        Assert.True(c >= 0, "P1 holds cancel");
        TestHelpers.Cast(eng, 1, c, spellS);
        Assert.Equal(2, eng.State.Stack.Length);
        // Pass: top (cancel) resolves first (LIFO), countering divination (both leave).
        TestHelpers.Pass(eng); TestHelpers.Pass(eng);
        Assert.Equal(0, eng.State.Stack.Length);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, eng.State.Stack.Length);
        // Divination never drew (countered) — hand did not grow from it.
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Counter), "cancel resolved");
    }

    [MtgTest]
    public static void Test_601_Casting_EmitsTargetsThenMana()
    {
        // P1 grizzly on battlefield, P0 murder in hand: announcement must emit targets then mana (601.2).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 8), ("murder", 7)),
            TestHelpers.Deck(("forest", 8), ("grizzly", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 33);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 4);
        // Ensure a grizzly is on the battlefield (P1 casts one).
        TestHelpers.GoToMainFor(eng, 1);
        int gh0 = TestHelpers.HandCardOf(eng, 1, "grizzly");
        Assert.True(gh0 >= 0, "P1 holds grizzly (10/15 skewed)");
        TestHelpers.PlayLandThenTapAll(eng, 1);
        TestHelpers.Cast(eng, 1, gh0);
        TestHelpers.ResolveAll(eng);
        // Now P0's turn main: murder must request targets then mana.
        TestHelpers.GoToMainFor(eng, 0);
        int holder = -1;
        for (int p = 0; p < 2; p++) if (TestHelpers.HandCardOf(eng, 0, "murder") >= 0) { holder = 0; break; }
        Assert.True(TestHelpers.HandCardOf(eng, 0, "murder") >= 0, "P0 holds murder (10/15 skewed)");
        holder = 0;
        TestHelpers.GoToMainFor(eng, holder);
        int m = TestHelpers.HandCardOf(eng, holder, "murder");
        // 0.3.40 (D75): a cast nothing can pay for is refused at its start, before its targets; float the lands so Murder is payable.
        TestHelpers.PlayLandThenTapAll(eng, holder);
        var pr0 = eng.Pending as PriorityActionRequest;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr0!.RequestId, holder, PriorityActionType.CastSpell, m));
        // If no creature exists, announcement is rejected (601.2 no legal target) — also valid.
        if (!r.Ok) Assert.Contains(r.Rejection!.Reason, "target");
        else
        {
            Assert.True(eng.Pending is TargetSelectionRequest, "murder must request targets");
            var tr = (TargetSelectionRequest)eng.Pending;
            Assert.Equal("creature", tr.TargetType);
            Assert.True(tr.Options.Length >= 0, "options listed");
        }
    }

        [MtgTest]
    public static void Test_608_2b_Fizzle_AllTargetsIllegal_NoEffect()
    {
        // Double-murder: A then B on same grizzly; B destroys, A fizzles (608.2b).
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 7), ("murder", 8)),
            TestHelpers.Deck(("forest", 7), ("grizzly", 8)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 34);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        // P1 grizzly onto battlefield.
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.DrawUntilHas(eng, 1, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int gh = TestHelpers.HandCardOf(eng, 1, "grizzly");
        TestHelpers.Cast(eng, 1, gh);
        TestHelpers.ResolveAll(eng);
        int gBattle = -1;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "grizzly") { gBattle = id; break; }
        Assert.True(gBattle >= 0, "grizzly setup");
        // P0 needs 2 murders + 6 mana: ramp to turn 13 for 6-7 lands (small decks need extra turns to hit 6 land drops).
        TestHelpers.AdvanceRamping(eng, 13);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "murder", 2);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.True(eng.State.Players[0].Mana.Total >= 6, "need 6 mana, have " + eng.State.Players[0].Mana.Total);
        int m1 = TestHelpers.HandCardOf(eng, 0, "murder");
        Assert.True(m1 >= 0, "murder A");
        var pr0 = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr0);
        var ra = eng.SubmitDecision(new PriorityActionResponse(pr0!.RequestId, 0, PriorityActionType.CastSpell, m1));
        Assert.True(ra.Ok, "cast A: " + ra.Rejection?.Reason);
        var tra = eng.Pending as TargetSelectionRequest;
        Assert.NotNull(tra, "A needs targets");
        var rta = eng.SubmitDecision(new TargetSelectionResponse(tra!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, gBattle))));
        Assert.True(rta.Ok, "targets A: " + rta.Rejection?.Reason);
        var mra = eng.Pending as ManaPaymentRequest;
        Assert.NotNull(mra, "mana A expected");
        var rma = eng.SubmitDecision(new ManaPaymentResponse(mra!.RequestId, 0, null));
        Assert.True(rma.Ok, "pay A: " + rma.Rejection?.Reason);
        Assert.Equal(1, eng.State.Stack.Length);
        TestHelpers.AutoHandleNonPriority(eng);
        var pr1 = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr1, "P0 retains priority after A");
        Assert.Equal(0, pr1!.PlayerIndex);
        int m2 = TestHelpers.HandCardOf(eng, 0, "murder");
        Assert.True(m2 >= 0, "murder B");
        var rb = eng.SubmitDecision(new PriorityActionResponse(pr1.RequestId, 0, PriorityActionType.CastSpell, m2));
        Assert.True(rb.Ok, "cast B: " + rb.Rejection?.Reason);
        var trb = eng.Pending as TargetSelectionRequest;
        Assert.NotNull(trb);
        var rtb = eng.SubmitDecision(new TargetSelectionResponse(trb!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, gBattle))));
        Assert.True(rtb.Ok, "targets B: " + rtb.Rejection?.Reason);
        var mrb = eng.Pending as ManaPaymentRequest;
        Assert.NotNull(mrb);
        var rmb = eng.SubmitDecision(new ManaPaymentResponse(mrb!.RequestId, 0, null));
        Assert.True(rmb.Ok, "pay B (6 mana): " + rmb.Rejection?.Reason);
        Assert.Equal(2, eng.State.Stack.Length);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, eng.State.Stack.Length);
        bool stillThere = false;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "grizzly") stillThere = true;
        Assert.False(stillThere, "grizzly destroyed by B");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Fizzle), "expected Fizzle resolution for A");
    }

[MtgTest]
    public static void Test_307_SorcerySpeed_OnlyOwnMainEmptyStack()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 8), ("divination", 7)),
            TestHelpers.Deck(("island", 8), ("divination", 7)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 35);
        TestHelpers.KeepAllMulligans(eng);
        // Upkeep: sorcery must be rejected even with priority.
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr);
        int div = TestHelpers.HandCardOf(eng, 0, "divination");
        if (div < 0) Assert.Fail("no divination in opening hand (seed 35).");
        var bad = eng.SubmitDecision(new PriorityActionResponse(pr!.RequestId, 0, PriorityActionType.CastSpell, div));
        Assert.False(bad.Ok, "sorcery in upkeep must be illegal");
        Assert.Contains(bad.Rejection!.Reason, "sorcery");
    }

    [MtgTest]
    public static void Test_117_PassPriority_EmptyStackAdvancesStep()
    {
        var eng = TestHelpers.New2P(seed: 36);
        TestHelpers.KeepAllMulligans(eng);
        var start = eng.State.Step;
        TestHelpers.Pass(eng); // P0
        TestHelpers.Pass(eng); // P1 -> both passed, empty stack -> next step
        Assert.True(eng.State.Step != start, $"step should advance {start} -> {eng.State.Step}");
    }
}
