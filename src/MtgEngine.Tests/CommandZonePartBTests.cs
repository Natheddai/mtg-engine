using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Command zone part B (0.3.24, ruling 04ed6c9; walkthrough 2026-11-29-command-zone §3.2, ruling 4a1c595 Q2/Q3/Q5): 903.9b,
/// a commander that would be put into its owner's hand or library from anywhere (a draw included) may go to the command zone
/// instead. A rules-made replacement candidate; the pass stops to ask the owner (CommanderZoneChoiceRequest, rule 903.9b); the
/// controller orders it with the other replacements (616.1). Also the reserved index 62, leave cases (d)/(e) and the copy-effect
/// key test missing from part A (item 6).</summary>
public static partial class CommandZoneTests
{
    private static bool SpellDone(GameEngine e) => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest;
    private static int ReturnId(int objectId) => ReplacementEngine.CommanderReturnId(objectId);
    private static List<CommanderZoneChoiceRequest> Asks903(GameEngine eng, int from)
        => eng.Log.Skip(from).OfType<DecisionLoggedEvent>().Select(d => d.Request).OfType<CommanderZoneChoiceRequest>().Where(q => q.Rule == "903.9b").ToList();
    private static int StoredEntry(GameEngine eng, string defId) => eng.State.ReplacementEffects.Single(e => e.SourceDefId == defId).Id;

    /// <summary>Casts <paramref name="spell"/> at <paramref name="target"/> with automatic 616.1 answers off, stopping at the first
    /// order request, commander choice, or the spell's end.</summary>
    private static void CastAtManual(GameEngine eng, int p, string spell, int target)
    {
        DrawUntil(eng, p, spell);
        if (!MainFor(eng, p)) ToMain(eng, p);
        TestHelpers.TapAllLands(eng, p);
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            LeaveForced.CastAt(eng, p, spell, target, TargetType.Permanent);
            Until(eng, e => e.Pending is ReplacementOrderRequest or CommanderZoneChoiceRequest || SpellDone(e));
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }
    private static void Order(GameEngine eng, params int[] ids)
    {
        var r = eng.Pending as ReplacementOrderRequest ?? throw new Exception("expected a 616.1 order request, got " + eng.Pending?.GetType().Name);
        Ok(eng.SubmitDecision(new ReplacementOrderResponse(r.RequestId, r.PlayerIndex, ids.ToImmutableArray())));
    }

    // ---------------------------------------------------------------- fast path (one candidate)
    /// <summary>Scenario 1: an opponent bounces your commander with an Unsummon effect; you put it into the command zone instead
    /// (903.9b). Its next cast costs {2} more (903.8). One candidate: no order request, the owner is asked.</summary>
    [MtgTest]
    public static void Test_CZ9b_Bounce_FastPath_Yes_CommandZone_TaxNext()
    {
        var eng = Two(9201, "cz_seer", d0: new[] { ("grizzly", 4) }, d1: new[] { ("cz_bounce", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, mark = eng.Log.Count;
        CastAt(eng, 1, "cz_bounce", bf);
        var q = Asked(eng);
        Assert.Equal("903.9b", q.Rule, "903.9b");
        Assert.Equal(0, q.PlayerIndex, "its owner is asked");
        Assert.Equal(bf, q.ObjectId, "about the commander");
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is ReplacementOrderRequest), "one candidate: no 616.1 order");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == bf), "nothing committed while asking");
        Answer(eng, true);
        Until(eng, SpellDone);
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == bf);
        Assert.Equal(Zone.Command, mv.NewObject.Zone, "into the command zone instead (903.9b)");
        Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.ReplacementId == ReturnId(bf) && a.Kind == "commanderReturn"), "one applied fact");
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{4}{G}"), CastCommander(eng, 0, key), "next cast: {2} more (903.8)");
        Finish(eng);
    }

    /// <summary>Scenario 2: a Hinder-style effect would put it on top of its owner's library; the owner chooses the command zone.</summary>
    [MtgTest]
    public static void Test_CZ9b_Tuck_LibraryTop_Yes_CommandZone()
    {
        var eng = Two(9202, "cz_seer", d1: new[] { ("cz_tuck", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, lib = eng.State.Players[0].Library.Length;
        CastAt(eng, 1, "cz_tuck", bf);
        Assert.Equal("903.9b", Asked(eng).Rule, "903.9b covers a library too");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone");
        Assert.Equal(lib, eng.State.Players[0].Library.Length, "the library is unchanged");
        Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == bf).InsertLibraryTop, "no library position on a command-zone move");
        Finish(eng);
    }

    /// <summary>Q3 (INT-17, D56): the owner lets the tuck happen, then draws the commander: 903.9b replaces the draw. A redirected
    /// draw is a replaced draw: no CardDrawnEvent, the hand doesn't grow, the card goes library → command.</summary>
    [MtgTest]
    public static void Test_CZ9b_Draw_Q3_ReplacedDrawToCommandZone()
    {
        var eng = Two(9203, "cz_seer", d1: new[] { ("cz_tuck", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 1, "cz_tuck", Card(eng, key)!.Id);
        Answer(eng, false);
        Until(eng, SpellDone);
        int top = eng.State.Players[0].Library[0];
        Assert.Equal(key, eng.State.Objects[top].CommanderKey, "declined: on top of the library");
        int mark = eng.Log.Count;
        Until(eng, e => e.Pending is CommanderZoneChoiceRequest, max: 400);
        var q = Asked(eng);
        Assert.Equal("903.9b", q.Rule, "the draw is offered");
        Assert.Equal(top, q.ObjectId, "the library card");
        Assert.Equal(TurnStep.Draw, eng.State.Step, "at p0's draw");
        int hand = eng.State.Players[0].Hand.Length;
        Answer(eng, true);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "drawn into the command zone instead");
        Assert.Equal(hand, eng.State.Players[0].Hand.Length, "the hand didn't grow");
        Assert.False(eng.Log.Skip(mark).OfType<CardDrawnEvent>().Any(d => d.OldObjectId == top), "a replaced draw: no draw fact (D56)");
        var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == top);
        Assert.Equal(Zone.Library, mv.FromZone, "library → command");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ9b_Ablation_NoDrawCandidate_Fails() => Cz(GameEngine.CzAblation.NoDrawCandidate, Test_CZ9b_Draw_Q3_ReplacedDrawToCommandZone, "NoDrawCandidate");

    /// <summary>616.2 / 616.1f: a stored "if a creature would die, return it to its owner's hand instead" makes 903.9b applicable
    /// part-way through: the owner is asked after it applied, and the commander goes to the command zone. No 704.6d offer follows.</summary>
    [MtgTest]
    public static void Test_CZ9b_DiesRedirectedToHand_NewlyApplicable()
    {
        var eng = Two(9204, "cz_twin", d0: new[] { ("cz_slay", 6) }, d1: new[] { ("cz_returner", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 1, "cz_returner");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, mark = eng.Log.Count;
        CastAt(eng, 0, "cz_slay", bf);
        Assert.Equal("903.9b", Asked(eng).Rule, "asked after the redirect into the hand");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone");
        var applied = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Select(a => a.Kind).ToList();
        Assert.Equal("moveZone,commanderReturn", string.Join(",", applied), "the redirect, then 903.9b");
        ToMain(eng, 0); // Until throws on a 704.6d offer: none (it's in the command zone)
        Finish(eng);
    }

    // ---------------------------------------------------------------- both orders (616.1) with a stored hand→exile entry
    private static GameEngine BothOrdersSetup(ulong seed, out int key, out int bf, out int exiler, out int mark)
    {
        var eng = Two(seed, "cz_seer", d0: new[] { ("grizzly", 4) }, d1: new[] { ("cz_exiler", 6), ("cz_bounce", 6) }, rampTo: 7);
        key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 1, "cz_exiler");
        exiler = StoredEntry(eng, "cz_exiler");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        bf = Card(eng, key)!.Id;
        mark = eng.Log.Count;
        CastAtManual(eng, 1, "cz_bounce", bf);
        var r = eng.Pending as ReplacementOrderRequest ?? throw new Exception("expected an order request");
        Assert.Equal(0, r.PlayerIndex, "the commander's controller orders (616.1)");
        Assert.Equal(string.Join(",", new[] { exiler, ReturnId(bf) }.OrderBy(x => x)), string.Join(",", r.CandidateReplacementIds.OrderBy(x => x)), "two candidates: the stored entry and 903.9b");
        return eng;
    }

    /// <summary>903.9b first: command zone; the exile entry no longer matches (it never applies).</summary>
    [MtgTest]
    public static void Test_CZ9b_BothOrders_903_9bFirst_CommandZone()
    {
        var eng = BothOrdersSetup(9205, out int key, out int bf, out int exiler, out int mark);
        Order(eng, ReturnId(bf), exiler);
        Assert.Equal(0, Asked(eng).PlayerIndex, "then its owner answers");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone");
        Assert.False(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.ReplacementId == exiler), "the exile entry didn't apply");
        Finish(eng);
    }

    /// <summary>The exile entry first: exiled, 903.9b no longer applies (not asked); 704.6d offers it at the next check.</summary>
    [MtgTest]
    public static void Test_CZ9b_BothOrders_ExileFirst_Then704_6d()
    {
        var eng = BothOrdersSetup(9206, out int key, out int bf, out int exiler, out int mark);
        Order(eng, exiler, ReturnId(bf));
        var q = Asked(eng);
        Assert.Equal("704.6d", q.Rule, "no 903.9b offer; 704.6d at the next check");
        Assert.Equal(Zone.Exile, eng.State.Objects[q.ObjectId].Zone, "exiled");
        Assert.Equal(0, Asks903(eng, mark).Count, "903.9b was never asked");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "then the command zone (704.6d)");
        Finish(eng);
    }

    // ---------------------------------------------------------------- Q2: controller orders, owner answers
    /// <summary>A stolen commander bounced: its controller (the thief) orders the replacements (616.1), its owner answers 903.9b.</summary>
    [MtgTest]
    public static void Test_CZ9b_StolenCommander_ControllerOrders_OwnerAnswers_Q2()
    {
        var eng = Two(9207, "cz_seer", "cz_colossus", d0: new[] { ("c_thief", 4), ("cz_exiler", 4), ("cz_bounce", 6) }, rampTo: 11);
        int k1 = Key(eng, 1);
        TestHelpers.SetupCreature(eng, 0, "cz_exiler");
        int exiler = StoredEntry(eng, "cz_exiler");
        ToMain(eng, 1);
        CastCommander(eng, 1, k1);
        ToMain(eng, 0);
        CastThief(eng, 0);
        int bf = Card(eng, k1)!.Id;
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[bf], eng.State, eng.Cards), "p0 controls p1's commander");
        CastAtManual(eng, 0, "cz_bounce", bf);
        Assert.Equal(0, ((ReplacementOrderRequest)eng.Pending!).PlayerIndex, "the controller orders (616.1)");
        Order(eng, ReturnId(bf), exiler);
        var q = Asked(eng);
        Assert.Equal(1, q.PlayerIndex, "the owner answers (903.9b)");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, k1)!.Zone, "its owner's command zone");
        Assert.Equal(1, Card(eng, k1)!.OwnerIndex, "p1's");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ9b_Ablation_ControllerAnswers_Fails() => Cz(GameEngine.CzAblation.ControllerAnswers, Test_CZ9b_StolenCommander_ControllerOrders_OwnerAnswers_Q2, "ControllerAnswers");

    // ---------------------------------------------------------------- Q5: a "no", and a later change
    /// <summary>Q5 (D56): "no", then a stored entry turns the bounce into a tuck: the event changed, so 903.9b is offered again.</summary>
    [MtgTest]
    public static void Test_CZ9b_Q5_NoThenLaterChange_ReOffered()
    {
        var eng = Two(9208, "cz_seer", d1: new[] { ("cz_tucker", 6), ("cz_bounce", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 1, "cz_tucker");
        int tucker = StoredEntry(eng, "cz_tucker");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, mark = eng.Log.Count;
        CastAtManual(eng, 1, "cz_bounce", bf);
        Order(eng, ReturnId(bf), tucker);
        Answer(eng, false);
        var again = Asked(eng);
        Assert.Equal("903.9b", again.Rule, "re-offered after the tuck changed the event (Q5)");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone");
        Assert.Equal(2, Asks903(eng, mark).Count, "asked twice");
        Finish(eng);
    }

    /// <summary>Q5: the tuck first, then "no": nothing changed since, so it isn't asked again; the commander is on top of the library.</summary>
    [MtgTest]
    public static void Test_CZ9b_Q5_NoWithoutChange_NotReOffered()
    {
        var eng = Two(9209, "cz_seer", d1: new[] { ("cz_tucker", 6), ("cz_bounce", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 1, "cz_tucker");
        int tucker = StoredEntry(eng, "cz_tucker");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, mark = eng.Log.Count;
        CastAtManual(eng, 1, "cz_bounce", bf);
        Order(eng, tucker, ReturnId(bf));
        Answer(eng, false);
        Assert.False(eng.Pending is CommanderZoneChoiceRequest, "a \"no\" with no change since is not asked again");
        Until(eng, SpellDone);
        Assert.Equal(key, eng.State.Objects[eng.State.Players[0].Library[0]].CommanderKey, "on top of the library");
        Assert.Equal(1, Asks903(eng, mark).Count, "asked once");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ9b_Ablation_ReofferWithoutChange_Fails() => Cz(GameEngine.CzAblation.ReofferWithoutChange, Test_CZ9b_Q5_NoWithoutChange_NotReOffered, "ReofferWithoutChange");

    /// <summary>903.9b "may apply more than once to the same event" (an exception to 614.5): a stored "if a card would be put into
    /// the command zone, return it to its owner's hand instead" turns the "yes" back into a bounce; 903.9b is offered again.</summary>
    [MtgTest]
    public static void Test_CZ9b_MayApplyMoreThanOnce_614_5Exception()
    {
        var eng = Two(9210, "cz_seer", d1: new[] { ("cz_recaller", 6), ("cz_bounce", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 1, "cz_recaller");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        int bf = Card(eng, key)!.Id, mark = eng.Log.Count;
        CastAt(eng, 1, "cz_bounce", bf);
        Answer(eng, true);
        Assert.Equal("903.9b", Asked(eng).Rule, "the recaller sent it back toward the hand: asked again");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone (the recaller applies once, 614.5)");
        Assert.Equal("commanderReturn,moveZone,commanderReturn",
            string.Join(",", eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Select(a => a.Kind)), "903.9b twice");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ9b_Ablation_ReturnOnce_Fails() => Cz(GameEngine.CzAblation.ReturnOnce, Test_CZ9b_MayApplyMoreThanOnce_614_5Exception, "ReturnOnce (903.9b in the 614.5 exclusion)");

    // ---------------------------------------------------------------- item 4: the reserved index 62
    private static string ManyReplacements(string id, int n)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Wizard\"],"
           + "\"power\":1,\"toughness\":1,\"abilities\":[" + string.Join(",", Enumerable.Repeat(
               "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"self\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"indefinite\"}", n)) + "]}";

    [MtgTest]
    public static void Test_CZ9b_ReservedIndex62_RejectedByName()
    {
        Assert.Equal(62, ReplacementEngine.CommanderReturnIndex, "index 62");
        Assert.Equal(-(7 * 64 + 63), ReplacementEngine.CommanderReturnId(7), "-(id*64 + 63)");
        Assert.Equal((7, 62), ReplacementEngine.DecodeSelfEntryId(ReplacementEngine.CommanderReturnId(7))!.Value, "decodes as a self entry with index 62");
        var db = DslLoader.LoadFromJson(Doc(ManyReplacements("r62", 62), ManyReplacements("r63", 63)));
        Assert.True(db.Get("r62").Supported, "62 replacement abilities (indices 0-61): loads");
        var r63 = db.Get("r63");
        Assert.False(r63.Supported, "63 replacement abilities would need index 62: rejected (I15)");
        Assert.Contains(r63.UnsupportedReason ?? "", "903.9b", "rejected by name");
    }
    [MtgTest]
    public static void Test_CZ9b_Ablation_ReservedIndexUnchecked_Fails()
    {
        bool threw = false;
        DslLoader.TestAllowReservedReplacementIndex = true;
        try { Test_CZ9b_ReservedIndex62_RejectedByName(); }
        catch (Exception ex) { threw = true; Console.WriteLine($"  ablation ReservedIndexUnchecked: {ex.Message.Split('\n')[0]}"); }
        finally { DslLoader.TestAllowReservedReplacementIndex = false; }
        Assert.True(threw, "the index-62 collision should be caught");
    }

    // ---------------------------------------------------------------- item 6: a commander under a copy effect keeps its key
    /// <summary>Ruling 4a1c595 change 1 (903.3's example): a Clone commander enters as a copy of a Grizzly Bears. It is still the
    /// commander: it keeps its key, its combat damage is commander damage, 704.6d offers it and its next cast pays the tax.</summary>
    [MtgTest]
    public static void Test_CZ9b_CopyEffect_CommanderKeepsKey()
    {
        var eng = Two(9211, "cz_mimic", d0: new[] { ("grizzly", 6), ("cz_slay", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        ToMain(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, Card(eng, key)!.Id)));
        var tr = (TargetSelectionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
        var mr = (ManaPaymentRequest)eng.Pending!;
        Assert.Equal(ManaCost.Parse("{3}"), mr.Cost, "first cast: no tax");
        Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
        Until(eng, e => SpellDone(e) && MainFor(e, 0));
        var mimic = Card(eng, key)!;
        Assert.Equal(Zone.Battlefield, mimic.Zone, "on the battlefield");
        Assert.True(eng.State.CopyEffects.Any(c => c.ObjectId == mimic.Id && c.CopiedDefId == "grizzly"), "under a copy effect (a Grizzly Bears)");
        Assert.Equal(2, EffectHooks.FullPower(mimic, eng.State, eng.Cards), "the copied 2/2");
        ToMain(eng, 0);
        AttackWith(eng, 0, new[] { Card(eng, key)!.Id }, 1);
        Assert.Equal(2, eng.State.Players[1].CommanderDamage!.Single(d => d.Key == key).Amount, "its combat damage is commander damage (903.3)");
        ToMain(eng, 0);
        CastAt(eng, 0, "cz_slay", Card(eng, key)!.Id);
        Assert.Equal("704.6d", Asked(eng).Rule, "704.6d offers it");
        Answer(eng, true);
        ToMain(eng, 0);
        pr = (PriorityActionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, Card(eng, key)!.Id)));
        tr = (TargetSelectionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
        Assert.Equal(ManaCost.Parse("{5}"), ((ManaPaymentRequest)eng.Pending!).Cost, "second cast: {2} more");
        Finish(eng);
    }

    // ---------------------------------------------------------------- §6 leave cases (d) and (e)
    /// <summary>Leave setup: four players; p1 bounces p0's commander and p0's 903.9b answer is pending (the leave test's script).</summary>
    internal static GameEngine LeaveSetup903_9b()
    {
        var eng = Game(9213, new() { new() { "cz_seer" }, new() { "cz_colossus" }, new() { "cz_squire" }, new() { "cz_twin" } },
            new() { Deck("forest"), Deck("forest", ("cz_bounce", 10)), Deck("forest"), Deck("forest") }, rampTo: 13);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 1, "cz_bounce", Card(eng, key)!.Id);
        Assert.Equal("903.9b", Asked(eng).Rule, "setup: 903.9b pending");
        return eng;
    }

    /// <summary>Leave case (d): the commander's owner leaves while asked. The request is dropped, the commander left the game with
    /// its owner (800.4a), the bounce finishes resolving (its tail runs once).</summary>
    [MtgTest]
    public static void Test_CZ9b_Leave_d_OwnerLeavesWhileAsked()
    {
        var eng = LeaveSetup903_9b();
        int key = Key(eng, 0), mark = eng.Log.Count;
        eng.LeavePlayer(0);
        Assert.False(eng.Pending is CommanderZoneChoiceRequest, "the request is dropped");
        Assert.Null(Card(eng, key), "the commander left with its owner");
        Until(eng, SpellDone);
        Assert.Equal(1, eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Count(), "the bounce resolved once");
        Finish(eng);
    }

    /// <summary>Leave case (e): another player leaves while the owner (who stays) is asked: the request is kept with its id (B6) and
    /// the answer still works.</summary>
    [MtgTest]
    public static void Test_CZ9b_Leave_e_OtherPlayerLeaves_RequestKept()
    {
        var eng = LeaveSetup903_9b();
        int key = Key(eng, 0);
        var before = Asked(eng);
        eng.LeavePlayer(2);
        var after = Asked(eng);
        Assert.Equal(before.RequestId, after.RequestId, "kept, same id (B6)");
        Assert.Equal(0, after.PlayerIndex, "still the owner");
        Answer(eng, true);
        Until(eng, SpellDone);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "command zone");
        Finish(eng);
    }
}
