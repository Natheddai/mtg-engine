using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.49 card batch 6a, part 3 (ruling ENGINE-2026-12-18-batch6a-part3; walkthrough 2026-12-18-batch6a-part2 §4; DSL v0.33;
/// D84): zone returns. A target card in your graveyard to your hand or the battlefield (Buried Ruin, Haven of the Spirit Dragon, Forge
/// Anew, Ironsoul Enforcer); an ability that works from the graveyard (Earthquake Dragon) with a "sacrifice a land" cost; blinks
/// (Cloudshift, Eerie Interlude's delayed return, 603.7) and a linked exile (Banishing Light, 610.3). The returned card is a new object
/// (400.7). No per-card code (I9). Each scenario ends with ValidateState and replay equality (CostModifierTests.Finish).</summary>
public static class Batch6a3Tests
{
    internal const string V = "0.33";
    private static string Card(string id, string cost, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\"" + (cost == "" ? "" : ",\"manaCost\":\"" + cost + "\"") + ",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, string cost, int p, int t, string extra = "")
        => Card(id, cost, "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + extra);
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Self = "{\"self\":true}";
    private const string GyArtifact = "{\"of\":\"card\",\"mode\":\"target\",\"controller\":\"you\",\"zone\":\"graveyard\",\"types\":[\"Artifact\"]}";
    private static string Etb(string effects) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":" + Self + "},\"effects\":[" + effects + "]}";

    // An artifact that puts itself into the graveyard: "Sacrifice this artifact: You gain 1 life."
    internal static readonly string Trinket = Card("b63_trinket", "{0}", "\"Artifact\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":" + Self + "}],"
        + "\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}]");
    // Buried Ruin's ability at {1}: "{1}, {T}, Sacrifice this artifact: Return target artifact card from your graveyard to your hand."
    internal static readonly string Ruin = Card("b63_ruin", "{0}", "\"Artifact\"", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},{\"cost\":\"tap\"},"
        + "{\"cost\":\"sacrifice\",\"selector\":" + Self + "}],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":" + GyArtifact + "}]}]");
    // Forge Anew's enters trigger on a creature: "When this enters, return target artifact card from your graveyard to the battlefield."
    internal static readonly string Salvager = Creature("b63_salvager", "{0}", 1, 1, ",\"abilities\":[" + Etb("{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"target\":" + GyArtifact + "}") + "]");
    // Ironsoul Enforcer: "Whenever this creature or a commander you control attacks alone, return target artifact card from your graveyard to the battlefield."
    internal static readonly string Ironsoul = Creature("b63_ironsoul", "{0}", 2, 2, ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"anyOf\":[" + Self
        + ",{\"of\":\"permanent\",\"controller\":\"you\",\"commander\":true}]},\"alone\":true},\"effects\":[{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"target\":" + GyArtifact + "}]}]");
    // Earthquake Dragon's graveyard ability: "{1}, Sacrifice a land: Return this card from your graveyard to your hand."
    internal static readonly string Quake = Creature("b63_quake", "{9}", 9, 9, ",\"abilities\":[{\"kind\":\"activated\",\"zone\":\"graveyard\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},"
        + "{\"cost\":\"sacrifice\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Land\"]}}],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":" + Self + "}]}]");
    // Cloudshift at {0}: "Exile target creature you control, then return that card to the battlefield under your control."
    internal static readonly string Cloud = Card("b63_cloud", "{0}", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreatureYouControl\",\"effects\":["
        + "{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},"
        + "{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"under\":\"you\",\"target\":{\"of\":\"card\",\"ref\":\"movedByPreviousEffect\"}}]}");
    // Eerie Interlude at {0}: "Exile any number of target creatures you control. Return those cards to the battlefield under their owner's control at the beginning of the next end step."
    internal static readonly string Eerie = Card("b63_eerie", "{0}", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreatureYouControl\",\"effects\":["
        + "{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"quantity\":{\"kind\":\"upTo\"}}},"
        + "{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"under\":\"owner\",\"delayUntil\":\"endStep\",\"target\":{\"of\":\"card\",\"ref\":\"movedByPreviousEffect\"}}]}");
    // Banishing Light at {0}: "When this enchantment enters, exile target nonland permanent an opponent controls until this enchantment leaves the battlefield."
    internal static readonly string Banish = Card("b63_banish", "{0}", "\"Enchantment\"", ",\"abilities\":[" + Etb("{\"node\":\"moveZone\",\"destination\":\"exile\",\"until\":\"sourceLeaves\","
        + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"opponent\",\"notTypes\":[\"Land\"]}}") + "]");
    // A creature whose enters trigger is counted: "When this creature enters, you gain 1 life."
    internal static readonly string Greeter = Creature("b63_greeter", "{0}", 2, 2, ",\"abilities\":[" + Etb("{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}") + "]");
    internal static readonly string[] All = { Trinket, Ruin, Salvager, Ironsoul, Quake, Cloud, Eerie, Banish, Greeter };

    // Two redirects for "a card would be put onto the battlefield from exile" (anyone's): to the graveyard / to its owner's hand.
    private static string Redirect(string id, string dest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[\"Enchantment\"],"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"exile\",\"toZone\":\"battlefield\"},"
            + "\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"indefinite\"}]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch6a2Tests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported || d.Id.Contains("::"), $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + Redirect("b63_toGrave", "graveyard") + "," + Redirect("b63_toHand", "hand") + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, Array.Empty<(int, string)>(), spells);

    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int[] All_(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();
    private static int InHand(GameEngine eng, string id, int count = 1)
    {
        if (eng.State.Players[0].Hand.Count(h => eng.State.Objects[h].DefinitionId == id) < count) { TestHelpers.DrawUntilHas(eng, 0, id, count); TestHelpers.GoToMainFor(eng, 0); }
        return TestHelpers.HandCardOf(eng, 0, id);
    }
    private static PriorityActionRequest Prio(GameEngine eng, int p = 0)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        return eng.Pending as PriorityActionRequest is { } pr && pr.PlayerIndex == p ? pr : throw new Exception($"expected priority for {p}, got {eng.Pending?.GetType().Name}");
    }
    private static void Ok(SubmitResult r, string what) => Assert.True(r.Ok, what + ": " + r.Rejection?.Reason);
    private static ObjectMovedZoneEvent? MoveOf(GameEngine eng, int oldId) => eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.OldObjectId == oldId);
    /// <summary>Player 0 announces a spell and answers its target request with <paramref name="targets"/> (mana auto-paid).</summary>
    private static TargetSelectionRequest CastWith(GameEngine eng, int hid, params int[] targets)
    {
        TestHelpers.TapAllLands(eng, 0);
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)), "announce");
        var tr = eng.Pending as TargetSelectionRequest ?? throw new Exception($"expected the target request, got {eng.Pending?.GetType().Name}");
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, targets.Select(t => new Target(TargetType.Permanent, t)).ToImmutableArray())), "targets");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr) Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)), "mana");
        TestHelpers.AutoHandleNonPriority(eng);
        return tr;
    }
    /// <summary>Puts a card of player 0's onto their graveyard as another effect would (the logged test move).</summary>
    private static int ToGraveyard(GameEngine eng, int id)
    {
        eng.TestMoveObject(id, Zone.Graveyard);
        return MoveOf(eng, id)!.NewObject.Id;
    }
    /// <summary>Player 0 casts Banishing Light and passes until its trigger (its target chosen) is on top of the stack.</summary>
    private static int BanishToTrigger(GameEngine eng)
    {
        int hid = InHand(eng, "b63_banish");
        TestHelpers.EnsureManaAndCast(eng, 0, hid);
        int guard = 0;
        while (!(!eng.State.Stack.IsEmpty && eng.State.Stack[^1].Kind == StackItemKind.TriggeredAbility && eng.Pending is PriorityActionRequest) && guard++ < 20)
        {
            if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)), "pass");
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        Assert.True(eng.State.Stack[^1].Kind == StackItemKind.TriggeredAbility, "setup: Banishing Light's trigger is on the stack");
        return One(eng, "b63_banish");
    }
    /// <summary>Passes until the delayed return has fired and resolved (the end step).</summary>
    private static void PassUntilDelayedResolved(GameEngine eng)
        => LeaveForced.Until(eng, e => e.Log.OfType<DelayedTriggerFiredEvent>().Any() && e.Pending is PriorityActionRequest && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty);

    // ------------------------------------------------------------------------------------------------ 3. blink (400.7)

    /// <summary>Cloudshift on a creature that has been there for turns: it leaves and comes back as a new object (400.7): a new id,
    /// summoning sick again (302.6: entered this turn), no counters, its enters trigger fires once (603.6a), under its caster's control.</summary>
    [MtgTest]
    public static void Test_B6a3_Blink_ReturnsNewObject_SickAndEntersOnce()
    {
        var eng = Setup(49101, new[] { (0, new[] { "b63_greeter" }) }, "b63_cloud");
        int old = One(eng, "b63_greeter");
        int hid = InHand(eng, "b63_cloud");
        eng.TestSetCounters(old, 2);
        Assert.True(eng.State.Objects[old].EnteredTurnNumber < eng.State.TurnNumber, "setup: the creature entered on an earlier turn");
        int life = eng.State.Players[0].Life;
        CastWith(eng, hid, old);
        TestHelpers.ResolveAll(eng);
        var exiled = MoveOf(eng, old) ?? throw new Exception("the target moved");
        Assert.Equal(Zone.Exile, exiled.NewObject.Zone, "first exiled");
        var back = MoveOf(eng, exiled.NewObject.Id) ?? throw new Exception("the exiled card moved again");
        Assert.Equal(Zone.Battlefield, back.NewObject.Zone, "then returned to the battlefield");
        int now = back.NewObject.Id;
        Assert.True(now != old && eng.State.Battlefield.Contains(now) && !eng.State.Objects.ContainsKey(old), "a new object (400.7)");
        var o = eng.State.Objects[now];
        Assert.Equal(eng.State.TurnNumber, o.EnteredTurnNumber, "it entered this turn: summoning sick (302.6)");
        Assert.Equal(0, o.PlusOneCounters, "no memory of the old object's counters (400.7)");
        Assert.Equal(0, EffectHooks.DerivedController(o, eng.State, eng.Cards), "under your control");
        Assert.Equal(life + 1, eng.State.Players[0].Life, "its enters trigger resolved once (603.6a)");
        CostModifierTests.Finish(eng);
    }

    /// <summary>"Cloudshift two targets": Cloudshift has exactly one target (a second is refused at the choice, I15); and two Cloudshifts
    /// at the same creature: the second resolves first and the creature comes back as a new object, so the first's target is gone and it
    /// does nothing (608.2b, 400.7): one return, not two.</summary>
    [MtgTest]
    public static void Test_B6a3_Cloudshift_TwoTargets()
    {
        var eng = Setup(49102, new[] { (0, new[] { "b63_greeter", "b63_greeter" }) }, "b63_cloud");
        var two = All_(eng, "b63_greeter");
        int hid = InHand(eng, "b63_cloud", 2);
        TestHelpers.TapAllLands(eng, 0);
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)), "announce");
        var tr = (TargetSelectionRequest)eng.Pending!;
        Assert.True(tr.Min == null && tr.Max == null, "exactly one target: no range on the request");
        var bad = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, two.Select(t => new Target(TargetType.Permanent, t)).ToImmutableArray()));
        Assert.False(bad.Ok, "two targets are refused");
        Assert.True(ReferenceEquals(eng.Pending, tr), "the same request stays (I15)");
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, two[0])))), "one target");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr) Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)), "mana");
        int first = eng.State.Stack[^1].StackId;
        CastWith(eng, TestHelpers.HandCardOf(eng, 0, "b63_cloud"), two[0]); // holding priority (117.3c): a second Cloudshift on top
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.FromZone == Zone.Exile && m.NewObject.Zone == Zone.Battlefield), "one return");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.StackId == first && r.Outcome == SpellOutcome.Fizzle), "the first Cloudshift's target was a new object: it does nothing (608.2b)");
        Assert.True(eng.State.Battlefield.Contains(two[1]), "the other creature was never touched");
        CostModifierTests.Finish(eng);
    }

    /// <summary>111.8, 400.7: a token exiled by Cloudshift does not come back (and ceases to exist, 704.5d). Ablation TokensReturn: it does.</summary>
    [MtgTest]
    public static void Test_B6a3_Blink_TokenDoesNotReturn()
    {
        void Run(bool ablate)
        {
            var eng = Setup(49103, new[] { (0, new[] { "b63_trinket" }) }, "b63_cloud", "b62_beast");
            int trinket = One(eng, "b63_trinket");
            InHand(eng, "b63_cloud");
            CastWith(eng, InHand(eng, "b62_beast"), trinket); // destroy your own artifact: you get the 3/3 Beast token
            TestHelpers.ResolveAll(eng);
            int token = eng.State.Battlefield.Single(x => eng.State.Objects[x].IsToken && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == 0
                && eng.Cards.Get(eng.State.Objects[x].DefinitionId).IsCreature);
            if (ablate) GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.TokensReturn;
            try
            {
                CastWith(eng, InHand(eng, "b63_cloud"), token);
                TestHelpers.ResolveAll(eng);
                Assert.Equal(Zone.Exile, MoveOf(eng, token)!.NewObject.Zone, "the token was exiled");
                Assert.False(eng.State.Battlefield.Any(x => eng.State.Objects[x].IsToken && eng.Cards.Get(eng.State.Objects[x].DefinitionId).IsCreature), "no token came back (111.8)");
                Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.FromZone == Zone.Exile), "nothing left exile");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the exiled token returns");
    }

    /// <summary>616.1, I18, both orders: two replacements apply to the blinked card's return ("from exile onto the battlefield": to the
    /// graveyard / to its owner's hand). The return pauses for the order, resumes, and the card goes where the first-applied one puts it,
    /// once; the spell then finishes resolving.</summary>
    private static void ReturnBothOrders(bool graveFirst, ulong seed)
    {
        var eng = Setup(seed, new[] { (0, new[] { "b63_greeter", "b63_toGrave" }), (0, new[] { "b63_toHand" }) }, "b63_cloud");
        int old = One(eng, "b63_greeter");
        int hid = InHand(eng, "b63_cloud");
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            CastWith(eng, hid, old);
            int guard = 0;
            while (eng.Pending is not ReplacementOrderRequest && guard++ < 20)
            {
                if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)), "pass");
                else TestHelpers.AutoHandleNonPriority(eng);
            }
            var ro = eng.Pending as ReplacementOrderRequest ?? throw new Exception($"616.1: the return pauses for the order, got {eng.Pending?.GetType().Name}");
            Assert.Equal(0, ro.PlayerIndex, "the card's owner chooses (616.1)");
            int exiledId = MoveOf(eng, old)!.NewObject.Id;
            Assert.True(eng.State.Exile.Contains(exiledId), "paused with the card still in exile");
            int graveId = eng.State.ReplacementEffects.Single(r => ro.CandidateReplacementIds.Contains(r.Id)
                && eng.State.Objects.TryGetValue(r.SourceObjectId, out var src) && src.DefinitionId == "b63_toGrave").Id;
            var order = ro.CandidateReplacementIds.OrderBy(i => (i == graveId) == graveFirst ? 0 : 1).ToImmutableArray();
            Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, 0, order)), "order");
            TestHelpers.ResolveAll(eng);
            var mv = MoveOf(eng, exiledId) ?? throw new Exception("the exiled card moved");
            Assert.Equal(graveFirst ? Zone.Graveyard : Zone.Hand, mv.NewObject.Zone, "the first-applied replacement decides where it goes");
            Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == exiledId), "one move (616.1)");
            Assert.True(eng.State.Stack.IsEmpty, "the spell finished resolving after the resume (I18)");
            CostModifierTests.Finish(eng);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }
    [MtgTest] public static void Test_B6a3_Return_616_1_GraveyardFirst() => ReturnBothOrders(true, 49104);
    [MtgTest] public static void Test_B6a3_Return_616_1_HandFirst() => ReturnBothOrders(false, 49104);

    // ------------------------------------------------------------------------------------------------ 4. delayed return (603.7)

    /// <summary>Eerie Interlude with zero targets (601.2c: any number, zero included): it resolves (not a fizzle, 608.2b needs targets),
    /// its delayed trigger waits for the next end step, fires there and returns nothing. The target request states the range.</summary>
    [MtgTest]
    public static void Test_B6a3_Eerie_ZeroTargets_ResolvesAndFiresAtEndStep()
    {
        var eng = Setup(49105, new[] { (0, new[] { "b63_greeter" }) }, "b63_eerie");
        int hid = InHand(eng, "b63_eerie");
        var tr = CastWith(eng, hid);
        Assert.Equal(0, tr.Min, "zero targets allowed");
        Assert.Equal(tr.Options.Length, tr.Max, "up to every legal target");
        int sid = eng.Log.OfType<SpellCastEvent>().Last().StackObjectId;
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Fizzle), "no fizzle with zero targets");
        Assert.Equal(1, eng.State.DelayedTriggers.Length, "the delayed return waits (603.7a)");
        Assert.Equal(TurnStep.End, eng.State.DelayedTriggers[0].FireStep, "for the end step");
        PassUntilDelayedResolved(eng);
        Assert.True(eng.State.DelayedTriggers.IsEmpty && eng.Log.OfType<DelayedTriggerFiredEvent>().Any(), "it fired at the end step");
        Assert.True(eng.State.ExileLinks == null, "its link ended");
        Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.FromZone == Zone.Exile), "nothing returned");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Eerie Interlude on two creatures: both exiled now; at the beginning of the next end step both return together (610.3d: one
    /// simultaneous move, then their enters triggers), each a new object under its owner's control.</summary>
    [MtgTest]
    public static void Test_B6a3_Eerie_TwoTargets_ReturnTogetherAtEndStep()
    {
        var eng = Setup(49106, new[] { (0, new[] { "b63_greeter", "b63_greeter" }) }, "b63_eerie");
        var two = All_(eng, "b63_greeter");
        CastWith(eng, InHand(eng, "b63_eerie"), two);
        TestHelpers.ResolveAll(eng);
        var exiled = two.Select(t => (MoveOf(eng, t) ?? throw new Exception($"target {t} never moved; pending {eng.Pending?.GetType().Name}, stack {eng.State.Stack.Length}")).NewObject).ToArray();
        Assert.True(exiled.All(x => x.Zone == Zone.Exile), "both exiled now");
        int life = eng.State.Players[0].Life;
        PassUntilDelayedResolved(eng);
        var backs = exiled.Select(x => MoveOf(eng, x.Id) ?? throw new Exception("returned")).ToArray();
        Assert.True(backs.All(b => b.NewObject.Zone == Zone.Battlefield && b.NewObject.OwnerIndex == 0), "both back on the battlefield");
        Assert.Equal(1, Math.Abs(backs[0].Seq - backs[1].Seq), "one simultaneous move: the two moves are adjacent (610.3d)");
        Assert.Equal(life + 2, eng.State.Players[0].Life, "each entered: two enters triggers");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 4. linked exile (610.3)

    /// <summary>Banishing Light leaves before its trigger resolves: nothing is exiled (card ruling 2014-04-26). Ablation IgnoreSourceGone:
    /// the creature is exiled (and the link returns it at once as a new object), so the same object is no longer there.</summary>
    [MtgTest]
    public static void Test_B6a3_Banish_LeavesBeforeTrigger_NothingExiled()
    {
        void Run(bool ablate)
        {
            var eng = Setup(49107, new[] { (1, new[] { "b63_greeter" }) }, "b63_banish");
            int victim = One(eng, "b63_greeter", 1);
            int banish = BanishToTrigger(eng);
            if (ablate) GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.IgnoreSourceGone;
            try
            {
                ToGraveyard(eng, banish);
                TestHelpers.ResolveAll(eng);
                Assert.True(eng.State.Battlefield.Contains(victim), "the same creature is still there: nothing exiled");
                Assert.False(eng.Log.OfType<ExileLinkCreatedEvent>().Any(), "no link");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: exiled though the source left");
    }

    /// <summary>Banishing Light leaves after its trigger resolved: the exiled card returns (610.3a) as a new object under its owner's
    /// control, and its enters trigger is its owner's. The link ends. Ablation NoLinkedReturn (the watcher never returns): it stays in exile.</summary>
    [MtgTest]
    public static void Test_B6a3_Banish_LeavesAfter_ReturnsUnderOwner()
    {
        void Run(bool ablate)
        {
            var eng = Setup(49108, new[] { (1, new[] { "b63_greeter" }) }, "b63_banish");
            int victim = One(eng, "b63_greeter", 1);
            int banish = BanishToTrigger(eng);
            TestHelpers.ResolveAll(eng);
            int exiled = MoveOf(eng, victim)!.NewObject.Id;
            Assert.True(eng.State.Exile.Contains(exiled), "exiled");
            Assert.Equal(1, eng.State.ExileLinks!.Count, "one link, in state");
            int oppLife = eng.State.Players[1].Life;
            if (ablate) GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.NoLinkedReturn;
            try
            {
                ToGraveyard(eng, banish);
                TestHelpers.ResolveAll(eng);
                var back = MoveOf(eng, exiled) ?? throw new Exception("the exiled card returned");
                Assert.Equal(Zone.Battlefield, back.NewObject.Zone, "back on the battlefield (610.3a)");
                Assert.Equal(1, EffectHooks.DerivedController(eng.State.Objects[back.NewObject.Id], eng.State, eng.Cards), "under its owner's control (610.3c)");
                Assert.Equal(oppLife + 1, eng.State.Players[1].Life, "its enters trigger is its owner's");
                Assert.True(eng.State.ExileLinks == null, "the link ended");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the linked-exile watcher never returns the card");
    }

    /// <summary>400.7: the exiled card left exile by another effect: when Banishing Light leaves, nothing returns (the card in the
    /// graveyard is a new object the link does not name).</summary>
    [MtgTest]
    public static void Test_B6a3_Banish_ExiledCardMovedAway_NothingReturns()
    {
        var eng = Setup(49109, new[] { (1, new[] { "b63_greeter" }) }, "b63_banish");
        int victim = One(eng, "b63_greeter", 1);
        int banish = BanishToTrigger(eng);
        TestHelpers.ResolveAll(eng);
        int exiled = MoveOf(eng, victim)!.NewObject.Id;
        eng.TestMoveObject(exiled, Zone.Graveyard); // another effect
        int inGy = MoveOf(eng, exiled)!.NewObject.Id;
        ToGraveyard(eng, banish);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Players[1].Graveyard.Contains(inGy), "the card stays in the graveyard");
        Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.Zone == Zone.Battlefield && m.FromZone is Zone.Exile or Zone.Graveyard), "nothing returned");
        Assert.True(eng.State.ExileLinks == null, "the link ended anyway");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 1-2. graveyard card targets

    /// <summary>A target card in your graveyard: Buried Ruin returns it to your hand; the salvager's enters trigger returns one to the
    /// battlefield under your control as a new object (400.7); a card gone from the graveyard before resolution makes the ability do
    /// nothing (608.2b), the costs already paid.</summary>
    [MtgTest]
    public static void Test_B6a3_GraveyardTarget_ReturnsAndFizzlesWhenGone()
    {
        var eng = Setup(49110, new[] { (0, new[] { "b63_trinket", "b63_trinket" }), (0, new[] { "b63_ruin", "b63_ruin" }) }, "b63_salvager");
        var tr = All_(eng, "b63_trinket");
        int g0 = ToGraveyard(eng, tr[0]), g1 = ToGraveyard(eng, tr[1]);
        var ruins = All_(eng, "b63_ruin");
        // (a) to hand
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Ok(ActivatedAbilityTests.Act(eng, 0, ruins[0], 0, g0), "activate Buried Ruin at the first artifact card");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(Zone.Hand, MoveOf(eng, g0)!.NewObject.Zone, "returned to your hand");
        // (b) gone at resolution: the second ruin targets g1, which another effect exiles before it resolves
        Ok(ActivatedAbilityTests.Act(eng, 0, ruins[1], 0, g1), "activate the second ruin");
        int sid = eng.State.Stack[^1].StackId;
        eng.TestMoveObject(g1, Zone.Exile);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.StackId == sid && r.Outcome == SpellOutcome.Fizzle), "the target is gone: the ability does nothing (608.2b)");
        Assert.False(eng.State.Battlefield.Contains(ruins[1]), "its cost was paid (sacrificed)");
        // (c) to the battlefield: the salvager returns the artifact card put back into the graveyard
        int inHand = MoveOf(eng, g0)!.NewObject.Id;
        int g2 = ToGraveyard(eng, inHand);
        TestHelpers.EnsureManaAndCast(eng, 0, InHand(eng, "b63_salvager"));
        for (int i = 0; i < 20 && (!eng.State.Stack.IsEmpty || !eng.State.QueuedTriggers.IsEmpty); i++)
        {
            if (eng.Pending is AbilityTargetsRequest at) // the sacrificed ruins are artifact cards too: choose the trinket
                Ok(eng.SubmitDecision(new AbilityTargetsResponse(at.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Card, g2)))), "target");
            else if (eng.Pending is PriorityActionRequest pp) Ok(eng.SubmitDecision(new PriorityActionResponse(pp.RequestId, pp.PlayerIndex, PriorityActionType.Pass)), "pass");
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        var bf = MoveOf(eng, g2) ?? throw new Exception("returned");
        Assert.Equal(Zone.Battlefield, bf.NewObject.Zone, "onto the battlefield");
        Assert.Equal(0, EffectHooks.DerivedController(eng.State.Objects[bf.NewObject.Id], eng.State, eng.Cards), "under your control (110.2a)");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Earthquake Dragon's ability works only from your graveyard (not offered from the hand), and its "sacrifice a land" cost
    /// asks which land when there is a choice (601.2h): that land is sacrificed and the card returns to your hand.</summary>
    [MtgTest]
    public static void Test_B6a3_FromGraveyard_SacrificeALand()
    {
        var eng = Setup(49111, Array.Empty<(int, string[])>(), "b63_quake");
        int hid = InHand(eng, "b63_quake");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.False(Prio(eng).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == hid), "not from the hand");
        int gy = ToGraveyard(eng, hid);
        var lands = eng.State.Battlefield.Where(x => eng.Cards.Get(eng.State.Objects[x].DefinitionId).IsLand && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == 0).ToList();
        Assert.True(lands.Count >= 2, "setup: two lands to choose from");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Assert.True(Prio(eng).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == gy), "offered from the graveyard");
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, gy, 0)), "activate");
        var q = eng.Pending as AbilityCostChoiceRequest ?? throw new Exception($"expected the sacrifice choice, got {eng.Pending?.GetType().Name}");
        Assert.Equal("sacrifice", q.CostKind, "a sacrifice cost");
        Assert.True(q.Options.All(o => o.Length == 1 && lands.Contains(o[0])), "each option is one land you control");
        int chosen = q.Options[^1][0];
        Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, q.Options.Length - 1)), "choose");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is AbilityManaPaymentRequest am) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(am.RequestId, 0, 0)), "mana");
        Assert.Equal("sacrificed (cost)", MoveOf(eng, chosen)!.Reason, "the chosen land was sacrificed as the cost");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(Zone.Hand, MoveOf(eng, gy)!.NewObject.Zone, "this card returned to your hand");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ I24 previews

    /// <summary>I24: a combat preview of the Ironsoul attack (its trigger targets a card in your graveyard and returns it) leaves the real
    /// game untouched (PreviewTests.Preview asserts state, log, pending and random stream), and the answer is the same on a fork whose
    /// hidden cards are permuted (the graveyard is public).</summary>
    [MtgTest]
    public static void Test_B6a3_Preview_IronsoulAttack_NeverChangesOrReveals()
    {
        var eng = Setup(49112, new[] { (0, new[] { "b63_ironsoul", "b63_trinket" }) });
        int iron = One(eng, "b63_ironsoul");
        ToGraveyard(eng, One(eng, "b63_trinket"));
        TestHelpers.PassToDeclare(eng, 0);
        var p = PreviewTests.Attack(0, new[] { (iron, 1) });
        var pv = PreviewTests.Preview(eng, 0, p);
        Assert.True(pv.Legal, "the preview ran");
        var fork = eng.TestFork(PreviewTests.Permuted(eng.State, 0));
        Assert.Equal(PreviewTests.Describe(pv), PreviewTests.Describe(fork.PreviewCombatFor(0, p)), "the same answer when hidden cards differ");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 800.4a leave scripts

    /// <summary>800.4a (LeaveForced scripts): a game of three waiting on Earthquake Dragon's "sacrifice a land" choice.</summary>
    internal static GameEngine LeaveSetupSacrifice()
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 3, 49120, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), "b63_quake");
        int gy = ToGraveyard(eng, InHand(eng, "b63_quake"));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int t0 = eng.State.TurnNumber; // a second land next turn: the sacrifice is a real choice
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        var pr = Prio(eng);
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, gy, 0)));
        if (eng.Pending is not AbilityCostChoiceRequest { CostKind: "sacrifice" }) throw new Exception("scripted setup: no sacrifice choice (" + eng.Pending?.GetType().Name + ")");
        return eng;
    }
    /// <summary>800.4a (LeaveForced scripts): a game of three waiting on Eerie Interlude's any-number target request.</summary>
    internal static GameEngine LeaveSetupAnyNumber()
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 3, 49121, new[] { (0, new[] { "b63_greeter" }) }, Array.Empty<(int, string)>(), "b63_eerie");
        int hid = InHand(eng, "b63_eerie");
        var pr = Prio(eng);
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)));
        if (eng.Pending is not TargetSelectionRequest { Min: 0 }) throw new Exception("scripted setup: no any-number target request (" + eng.Pending?.GetType().Name + ")");
        return eng;
    }
}
