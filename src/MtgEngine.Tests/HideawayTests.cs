using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using static MtgEngine.Tests.CastFreeTests;
using static MtgEngine.Tests.LibraryTopTests;
using Off = MtgEngine.Hideaway.Ablation;

namespace MtgEngine.Tests;

/// <summary>Hideaway and the card played from under it (D110; ruling ENGINE-2026-12-25-hidden-cards, rows 3 and 4): Mosswort Bridge. [wotc 2022-04-29]. Every scenario ends with Finish: ValidateState and replay.</summary>
public static class HideawayTests
{
    internal static void With(Off a, Action run, string what) { Hideaway.TestAblation = a; try { B1ProtectionTests.Fails(run, what); } finally { Hideaway.TestAblation = Off.None; } }
    private static int On(GameEngine eng, string id, int p = 0) => LeaveForced.On(eng, p, id);
    private static void Must(SubmitResult r, string what) => ActivatedAbilityTests.Must(r, what);
    private static int Play(GameEngine eng) => eng.Cards.Get(Bridge).Activated!.Single(a => a.Effects.Any(e => e.Effect == CardEffect.PlayExiled)).Index;
    private static void Pass(GameEngine eng) { var p = (PriorityActionRequest)eng.Pending!; Must(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)), "pass"); }

    /// <summary>A Bridge enters from player 0's hand (or as given); the look is asked.</summary>
    internal static LibraryLookRequest Look(GameEngine eng, int? bridge = null)
    {
        eng.TestMoveObject(bridge ?? eng.State.Players[0].Hand.First(x => O(eng, x).DefinitionId == Bridge), Zone.Battlefield);
        for (int i = 0; i < 20 && eng.Pending is PriorityActionRequest; i++) { if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty && i > 2) break; Pass(eng); }
        return eng.Pending as LibraryLookRequest ?? throw new Exception("no look asked but " + eng.Pending?.GetType().Name);
    }
    internal static void Take(GameEngine eng, string pick)
    { var q = (LibraryLookRequest)eng.Pending!; Must(eng.SubmitDecision(new LibraryLookResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(q.Cards.First(x => O(eng, x).DefinitionId == pick)), default)), "take"); }
    /// <summary>The Bridge enters and hides this card; then it is untapped. Returns the Bridge.</summary>
    internal static int Hide(GameEngine eng, string pick) { Look(eng); Take(eng, pick); int b = eng.State.Battlefield.Last(x => O(eng, x).DefinitionId == Bridge); eng.TestFact(new ObjectTappedEvent(0, b, false)); return b; }
    /// <summary>Player 0 activates the last ability; it is on the stack.</summary>
    private static void Use(GameEngine eng, int bridge, int p = 0)
    {
        WardTests.PassTo(eng, p); eng.TestFact(new ManaAddedEvent(0, p, ManaColor.Green, 1)); Must(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, p, PriorityActionType.ActivateAbility, bridge, Play(eng))), "the ability");
        for (int i = 0; i < 5 && eng.Pending is not PriorityActionRequest; i++) TestHelpers.AutoHandleNonPriority(eng); Assert.True(eng.State.Stack.Any(x => x.DefinitionId == Bridge), "setup: on the stack");
    }
    private static FreeCastRequest? Resolve(GameEngine eng) { int n = eng.State.Stack.Length; while (eng.Pending is PriorityActionRequest && eng.State.Stack.Length >= n) Pass(eng); return eng.Pending as FreeCastRequest; }
    private static CardView Down(GameEngine eng, int seat) => eng.ViewFor(seat).Exile.Single(c => c.FaceDown);
    private static void Answer(GameEngine eng, int? i) { var f = (FreeCastRequest)eng.Pending!; Must(eng.SubmitDecision(new FreeCastResponse(f.RequestId, f.PlayerIndex, i)), "the free play"); }
    private static void Finished(GameEngine eng) { while (Step(eng)) { } CombatCards.Settle(eng); Finish(eng); }

    [MtgTest]
    public static void Test_Bridge_LoadsAndSays()
        => CombatCards.LoadsAndSays("hidden-mosswort-bridge", "Mosswort Bridge enters the battlefield tapped.\n{T}: Add {G}.\nHideaway 4\n{G}, {T}: You may play the exiled card without paying its mana cost if creatures you control have total power 10 or greater.");

    /// <summary>702.75a: exactly one of four, face down, the rest to the bottom, nothing revealed; with one card that one; with none nothing is asked.</summary>
    [MtgTest]
    public static void Test_Hideaway_FourOneNone()
    {
        foreach (int cards in new[] { 9, 4, 1, 0 })
        {
            var eng = Table("", Bridge, "", "h_red h_plain c_any h_shot"); foreach (int x in eng.State.Players[0].Library.Skip(cards).ToList()) eng.TestMoveObject(x, Zone.Graveyard); var lib = eng.State.Players[0].Library;
            if (cards == 0) { eng.TestMoveObject(eng.State.Players[0].Hand[0], Zone.Battlefield); for (int i = 0; i < 4; i++) if (eng.Pending is PriorityActionRequest && !eng.State.Stack.IsEmpty) Pass(eng); Assert.True(eng.State.Exile.IsEmpty && eng.State.ExileLinks == null && eng.Pending is PriorityActionRequest, "nothing"); FuzzTests.ValidateState(eng); continue; }
            var q = Look(eng); Assert.True(q.PlayerIndex == 0 && q.Cards.SequenceEqual(lib.Take(4)) && q is { Least: 1, MaxTake: 1, FaceDown: true } && O(eng, On(eng, Bridge)).Tapped, "the look; the Bridge entered tapped");
            Assert.True(!eng.SubmitDecision(new LibraryLookResponse(q.RequestId, 0, ImmutableArray<int>.Empty, default)).Ok, "not optional"); if (cards > 1) Assert.True(!eng.SubmitDecision(new LibraryLookResponse(q.RequestId, 0, q.Cards.Take(2).ToImmutableArray(), default)).Ok, "not two");
            Take(eng, "h_red"); var now = eng.State.Players[0].Library; Assert.Equal(string.Join(",", lib.Skip(4)), string.Join(",", now.Take(Math.Max(0, cards - 4))), "the others stay on top"); Assert.Equal(string.Join(",", lib.Take(4).Skip(1).OrderBy(x => x)), string.Join(",", now.Skip(Math.Max(0, cards - 4)).OrderBy(x => x)), "the rest on the bottom");
            Assert.True(!eng.Log.OfType<CardsRevealedEvent>().Any() && Down(eng, 0) is { DefinitionId: "h_red", ExiledWith: int by } && by == On(eng, Bridge) && Down(eng, 1).DefinitionId == "", "hidden, not revealed"); if (cards > 1) Finish(eng); else FuzzTests.ValidateState(eng);
        }
    }

    /// <summary>608.2h, 107: the power is counted once, as it resolves, a negative one as it is; the ability can always be activated. Ablation: not counted then.</summary>
    [MtgTest]
    public static void Test_Bridge_Power()
    {
        void Run()
        {
            foreach (var (mine, asked) in new[] { ("h_five h_four", false), ("h_five h_five", true), ("h_five h_five h_minus", false) }) { var eng = Table(mine, Bridge, "h_five", "h_red"); int b = Hide(eng, "h_red"); Use(eng, b); Assert.Equal(asked, Resolve(eng) != null, mine); if (asked) Answer(eng, null); Finished(eng); }
            var e2 = Table("h_five h_five", Bridge, "", "h_red"); int br = Hide(e2, "h_red"); Use(e2, br); CombatCards.Steal(e2, On(e2, "h_five"), 1); Assert.Null(Resolve(e2), "10 became 5 in response"); Assert.Equal("h_red", Down(e2, 0).DefinitionId, "it stays"); Finished(e2);
        }
        Run(); With(Off.CountedEarly, Run, "the power isn't counted on resolution");
    }

    /// <summary>608.2g, 118.9: no timing, no mana cost, {X} is 0; a target is needed; what is declined or taken back stays face down and can be asked again; a counterspell finds the spell below.</summary>
    [MtgTest]
    public static void Test_Bridge_Spells()
    {
        var eng = Table("h_five h_five", Bridge, "", "h_red"); int b = Hide(eng, "h_red"); LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); if (O(eng, b).Tapped) eng.TestFact(new ObjectTappedEvent(0, b, false));
        Use(eng, b); Assert.Equal("h_red:0", string.Join(" ", Resolve(eng)!.Options.Select(o => $"{o.DefinitionId}:{(o.Land ? 1 : 0)}")), "a creature on another player's turn"); Assert.Null(eng.PendingFor(1), "asked of its player only"); Answer(eng, null);
        Assert.True(Down(eng, 0).DefinitionId == "h_red" && Down(eng, 1).DefinitionId == "", "declined: it stays"); eng.TestFact(new ObjectTappedEvent(0, b, false)); Use(eng, b); Resolve(eng); Answer(eng, 0); while (Step(eng)) { }
        Assert.True(eng.State.Stack.Any(x => x.DefinitionId == "h_red" && x.ControllerIndex == 0) && eng.State.ExileLinks == null && eng.ViewFor(1).Stack.Any(x => x.DefinitionId == "h_red"), "cast, seen by all, the link gone"); CombatCards.Settle(eng); Assert.Equal(1, WardTests.All(eng, "h_red", 0).Count, "it resolved"); Finish(eng);

        var x0 = Table("h_five h_five", Bridge, "", "h_x"); Use(x0, Hide(x0, "h_x")); Resolve(x0); Answer(x0, 0); while (Step(x0)) { } Assert.Equal(0, x0.State.Stack.Last().Choices?.X, "X is 0"); Finished(x0);

        var no = Table("h_five h_five", Bridge, "", "c_no"); Use(no, Hide(no, "c_no")); Assert.Null(Resolve(no), "nothing to counter: not offered"); Finished(no);
        var yes = Table("h_five h_five", Bridge + " c_one", "", "c_no"); int by = Hide(yes, "c_no"); Pool(yes, (ManaColor.Colorless, 1)); Cast(yes, "c_one"); int spell = yes.State.Stack.Last().StackId; Use(yes, by); Resolve(yes); Answer(yes, 0);
        Assert.True(yes.Pending is TargetSelectionRequest { Cancelable: true }, "its target"); Cancel(yes); Assert.True(yes.Pending is FreeCastRequest && Down(yes, 0).DefinitionId == "c_no" && Down(yes, 1).DefinitionId == "", "taken back: face down again"); Answer(yes, 0);
        var t = (TargetSelectionRequest)yes.Pending!; Must(yes.SubmitDecision(new TargetSelectionResponse(t.RequestId, 0, ImmutableArray.Create(t.Options.Single() is var o ? new Target(o.Type, o.Id) : default!))), "the spell below"); Finished(yes); Assert.True(WardTests.All(yes, "c_one", 0).Count == 0 && spell > 0, "countered");
    }

    /// <summary>305.2b, 305.3: a land only on your own turn with a land play left, and it uses that play. Ablation: free of the limit.</summary>
    [MtgTest]
    public static void Test_Bridge_Land()
    {
        void Run()
        {
            var eng = Table("h_five h_five", Bridge + " plains", "", "h_land"); int b = Hide(eng, "h_land"); Use(eng, b); Assert.True(Resolve(eng)!.Options.Single() is { Land: true, DefinitionId: "h_land" }, "a land"); Answer(eng, 0);
            Assert.True(WardTests.All(eng, "h_land", 0).Count == 1 && eng.State.Players[0].LandsPlayedThisTurn == 1 && eng.State.Stack.IsEmpty && eng.State.ExileLinks == null, "played, and counted"); CombatCards.Settle(eng);
            Assert.True(!((PriorityActionRequest)eng.Pending!).Available.Any(a => a.Type == PriorityActionType.PlayLand), "no other land this turn"); Finish(eng);
            var none = Table("h_five h_five", Bridge + " plains", "", "h_land"); b = Hide(none, "h_land"); Must(Do(none, PriorityActionType.PlayLand, none.State.Players[0].Hand.First(h => O(none, h).DefinitionId == "plains")), "the land play"); Use(none, b); Assert.Null(Resolve(none), "no land play left"); Finished(none);
            var theirs = Table("h_five h_five", Bridge, "", "h_land"); b = Hide(theirs, "h_land"); LeaveForced.Until(theirs, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); if (O(theirs, b).Tapped) theirs.TestFact(new ObjectTappedEvent(0, b, false)); Use(theirs, b); Assert.Null(Resolve(theirs), "another player's turn"); Finished(theirs);
        }
        Run(); With(Off.FreeLand, Run, "a land outside the land limit");
    }

    /// <summary>406.3: stolen, both may look, also after it has left; its new controller may play the card, which stays its owner's. 607.2a, 113.7a: destroyed in response, the ability works. A Bridge that returns is a new one.</summary>
    [MtgTest]
    public static void Test_Bridge_StolenGoneReturned()
    {
        var eng = Table("", Bridge, "h_five h_five", "h_red", 3); int b = Hide(eng, "h_red"); CombatCards.Steal(eng, b, 1); Pass(eng);
        Assert.Equal("h_red,h_red,", string.Join(",", Enumerable.Range(0, 3).Select(s => Down(eng, s).DefinitionId)), "the looker and the thief"); Use(eng, b, 1); eng.TestMoveObject(b, Zone.Graveyard); Assert.True(Resolve(eng) is { PlayerIndex: 1 }, "its controller, though it is gone"); Assert.Equal("h_red", Down(eng, 1).DefinitionId, "still theirs to see");
        Answer(eng, 0); while (Step(eng)) { } CombatCards.Settle(eng); int red = On(eng, "h_red", 1); Assert.True(O(eng, red).OwnerIndex == 0, "the thief controls it, its owner owns it"); Finish(eng);

        var back = Table("h_five h_five", Bridge, "", "h_red h_plain"); b = Hide(back, "h_red"); back.TestMoveObject(b, Zone.Hand); Look(back); Take(back, back.State.Players[0].Library.Take(1).Select(x => O(back, x).DefinitionId).Single()); int b2 = On(back, Bridge); back.TestFact(new ObjectTappedEvent(0, b2, false));
        Assert.True(back.State.ExileLinks!.Count == 2 && back.ViewFor(0).Exile.Count(c => c.FaceDown && c.DefinitionId != "") == 2, "the old card stays, still seen"); int newer = back.ViewFor(0).Exile.Single(c => c.ExiledWith == b2).ObjectId; Use(back, b2); Assert.True(Resolve(back) is not { } f || f.Options.All(o => o.CardObjectId == newer), "only its own card"); if (back.Pending is FreeCastRequest) Answer(back, null); Finished(back);
    }

    /// <summary>607.3: two cards exiled by one Bridge: "the card" is each of them, one after the other.</summary>
    [MtgTest]
    public static void Test_Bridge_TwoCards()
    {
        var eng = Table("h_five h_five", Bridge, "", "h_red"); int b = Hide(eng, "h_red"); eng.TestMoveObject(Library0(eng), Zone.Exile); int more = eng.State.Exile.Last(); eng.TestFact(new ExileLinkCreatedEvent(0, b, 0, ImmutableArray.Create(more), "owner", "702.75a") { FaceDown = true, Lookers = 1 });
        string second = O(eng, more).DefinitionId; Use(eng, b); Assert.Equal(2, Resolve(eng)!.Options.Length, "both"); Answer(eng, eng.Pending is FreeCastRequest f ? f.Options.ToList().FindIndex(o => o.DefinitionId == "h_red") : 0); while (Step(eng)) { }
        Assert.True(eng.Pending is FreeCastRequest { Options: { Length: 1 } left } && left[0].DefinitionId == second && eng.State.Stack.Any(x => x.DefinitionId == "h_red"), $"then the other: {eng.Pending} {string.Join(",", eng.State.Stack.Select(x => x.DefinitionId))} {second}"); Answer(eng, 0); Finished(eng); Assert.True(eng.State.ExileLinks == null, "none left");
    }

    /// <summary>800.4a: the thief leaves: the owner still sees the card. The owner leaves: the card is gone, also while the thief is asked about it.</summary>
    [MtgTest]
    public static void Test_Bridge_PlayersLeave()
    {
        var eng = Table("", Bridge, "h_five h_five", "h_red", 3); int b = Hide(eng, "h_red"); CombatCards.Steal(eng, b, 1); Pass(eng); eng.LeavePlayer(1); Assert.Equal("h_red", Down(eng, 0).DefinitionId, "the owner"); Assert.Equal("", Down(eng, 2).DefinitionId, "the third player doesn't"); Finish(eng);
        var gone = Table("", Bridge, "h_five h_five", "h_red", 3); b = Hide(gone, "h_red"); CombatCards.Steal(gone, b, 1); Pass(gone); Use(gone, b, 1); Assert.True(Resolve(gone) != null, "setup: asked"); gone.LeavePlayer(0); Assert.True(gone.State.ExileLinks == null && gone.State.Exile.IsEmpty && gone.Pending is not FreeCastRequest, "gone with its owner"); CombatCards.Settle(gone); Finish(gone);
    }

    /// <summary>A linked exile (Banishing Light) beside it still returns its card, and a hidden card never returns when its Bridge leaves.</summary>
    [MtgTest]
    public static void Test_Bridge_LinkReturnsNothing()
    { var eng = Table("", Bridge, "", "h_red"); int b = Hide(eng, "h_red"); eng.TestMoveObject(b, Zone.Graveyard); Pass(eng); Assert.True(eng.State.ExileLinks!.Count == 1 && WardTests.All(eng, "h_red", 0).Count == 0 && Down(eng, 0).DefinitionId == "h_red", "it stays in exile, still seen"); Finish(eng); }

    /// <summary>Loader and manifest oracle agree on each change of the card file.</summary>
    internal static void NearMisses(string file, (string What, string Was, string Now)[] good, (string What, string Was, string Now)[] bad)
    {
        string card = Real(file); var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        foreach (var (ok, (what, was, now)) in good.Select(g => (true, g)).Concat(bad.Select(b => (false, b))))
        {
            Assert.True(card.Contains(was, StringComparison.Ordinal), $"setup: {what}"); string c = card.Replace(was, now, StringComparison.Ordinal); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + c + "]}").All.First(); var o = oracle.Check(c, "0.46");
            if (d.Supported != ok || o.Supported != ok) wrong.Add($"{what}: loader {d.Supported} {d.UnsupportedReason}, oracle {o.Supported} {o.Cause}");
        }
        var old = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + card + "]}").All.First(); if (old.Supported || oracle.Check(card, "0.45").Supported) wrong.Add("accepted in a v0.45 file"); Assert.True(oracle.Check(card, "0.46").Supported, "the card itself: " + oracle.Check(card, "0.46").Cause);
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    [MtgTest]
    public static void Test_Bridge_NearMisses_Refused()
        => NearMisses("hidden-mosswort-bridge", new[] { ("hideaway 5", "\"count\":4", "\"count\":5"), ("total power 8", "\"right\":10", "\"right\":8") },
            new[] { ("no hideaway", "{\"kind\":\"triggered\"", "{\"kind\":\"triggered\",\"limit\":\"never\""), ("two cards", "\"exactly\":1", "\"exactly\":2"), ("face up", "\"faceDown\":true,", ""), ("into the hand", "\"destination\":\"exile\"", "\"destination\":\"hand\""), ("on top", "\"rest\":\"bottomRandom\"", "\"rest\":\"top\""),
                ("not optional", "\"optional\":true,", ""), ("total toughness", "\"stat\":\"power\"", "\"stat\":\"toughness\""), ("everybody's creatures", "\"controller\":\"you\",\"types\":[\"Creature\"]", "\"types\":[\"Creature\"]"), ("always", ",\"if\":{\"condition\":\"compare\",\"left\":{\"kind\":\"total\",\"stat\":\"power\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},\"op\":\"atLeast\",\"right\":10}", "") });

    /// <summary>406.3 (D111): in a preview for another seat a commander that is face down is as hidden as any other card; its own player still sees it.</summary>
    [MtgTest]
    public static void Test_Preview_FaceDownCommanderIsHidden()
    {
        var eng = Table("", Bridge, "h_five h_five", "h_red", 3); Hide(eng, "h_red"); int x = eng.State.Exile.Single(i => O(eng, i).DefinitionId == "h_red"); var s = eng.State with { Objects = eng.State.Objects.SetItem(x, O(eng, x) with { CommanderKey = 0 }) };
        var other = GameEngine.Redact(s, 1).Objects[x]; Assert.True(other.CommanderKey == null && other.DefinitionId != "h_red", "hidden: " + other.DefinitionId); Assert.True(GameEngine.Redact(s, 0).Objects[x] is { CommanderKey: 0, DefinitionId: "h_red" }, "the player who hid it"); Finish(eng);
    }

    /// <summary>800.4a, last step: the creature a player played from under a stolen Bridge is another player's; when that player leaves it is exiled.</summary>
    [MtgTest]
    public static void Test_LeavingPlayer_WhatTheyControlledIsExiled_Bridge()
    {
        var eng = Table("", Bridge, "h_five h_five", "h_red", 3); int b = Hide(eng, "h_red"); CombatCards.Steal(eng, b, 1); Pass(eng); Use(eng, b, 1); Assert.True(Resolve(eng) != null, "asked"); Answer(eng, 0); while (Step(eng)) { }
        CombatCards.Settle(eng); Assert.True(O(eng, On(eng, "h_red", 1)).OwnerIndex == 0, "setup: the thief's, owned by player 0");
        eng.LeavePlayer(1); CombatCards.Settle(eng); Assert.True(eng.State.Exile.Any(x => O(eng, x).DefinitionId == "h_red") && !eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "h_red"), "exiled"); Finish(eng);
    }
    /// <summary>The older way to the same state (0.3.49): Cloudshift on a stolen creature.</summary>
    [MtgTest]
    public static void Test_LeavingPlayer_WhatTheyControlledIsExiled_Cloudshift()
    {
        var db = new CardDatabase(Db4().All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + Real("b6a3-cloudshift").Replace("{W}", "{0}") + "]}").All));
        string cs = db.All.Single(d => d.Name == "Cloudshift").Id; var eng = CastFreeTests.Game("", cs, "h_five", "", 3, db); int five = On(eng, "h_five", 1); CombatCards.Steal(eng, five, 0); Pass(eng); WardTests.PassTo(eng, 0);
        Cast(eng, cs, five); CombatCards.Settle(eng); eng.LeavePlayer(0); CombatCards.Settle(eng); Assert.True(eng.State.Exile.Any(x => O(eng, x).DefinitionId == "h_five"), "exiled"); Finish(eng);
    }
}
