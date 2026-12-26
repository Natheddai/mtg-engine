using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.48 card batch 6a, part 2 (ruling ENGINE-2026-12-18-batch6a-part2; walkthrough 2026-12-18-batch6a-part2 §2, §3, §6;
/// DSL v0.32; D83): a spell's additional cost "discard N cards" (601.2b, 601.2f, 601.2h; 118.8), the effect "discard N cards" (701.9),
/// "return a land you control to its owner's hand" (a chosen permanent, 608.2c), tokens and destroy in spell lists (Big Score, Seize the
/// Spoils, Beast Within). No per-card code (I9). Each scenario ends with ValidateState and replay equality (CostModifierTests.Finish).</summary>
public static class Batch6a2Tests
{
    internal const string V = "0.32";
    private static string Card(string id, string cost, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, string cost, int p, int t, string extra = "")
        => Card(id, cost, "\"Creature\"", ",\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + extra);
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Self = "{\"self\":true}";
    private const string Discard1 = "\"additionalCosts\":[{\"cost\":\"discard\",\"count\":1}]";
    private static string Draw(int n) => "{\"node\":\"draw\",\"count\":" + n + ",\"target\":" + You + "}";

    // Thrill of Possibility's shape at {1} and at {0}: "As an additional cost to cast this spell, discard a card. Draw two cards."
    internal static readonly string Thrill = Card("b62_thrill", "{1}", "\"Instant\"", ",\"spell\":{" + Discard1 + ",\"effects\":[" + Draw(2) + "]}");
    internal static readonly string Thrill0 = Card("b62_thrill0", "{0}", "\"Instant\"", ",\"spell\":{" + Discard1 + ",\"effects\":[" + Draw(2) + "]}");
    // Big Score's shape: "... Draw two cards and create two tapped Treasure tokens."
    internal static readonly string Score = Card("b62_score", "{1}", "\"Instant\"", ",\"spell\":{" + Discard1 + ",\"effects\":[" + Draw(2)
        + ",{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":2,\"tapped\":true,\"target\":" + You + "}]}");
    // Beast Within's shape: "Destroy target permanent. Its controller creates a 3/3 green Beast creature token."
    internal static readonly string Beast = Card("b62_beast", "{1}", "\"Instant\"", ",\"spell\":{\"targets\":\"targetPermanent\",\"effects\":["
        + "{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\"}},"
        + "{\"node\":\"createToken\",\"name\":\"Beast\",\"power\":3,\"toughness\":3,\"colors\":[\"G\"],\"types\":[\"Creature\"],\"subtypes\":[\"Beast\"],\"count\":1,"
        + "\"target\":{\"of\":\"player\",\"ref\":\"targetController\"}}]}");
    // Mask of Memory's effect on an entering creature: "When this creature enters, you may draw two cards. If you do, discard a card."
    internal static readonly string Sage = Creature("b62_sage", "{0}", 1, 1, ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":" + Self + "},"
        + "\"effects\":[{\"optional\":true,\"node\":\"draw\",\"count\":2,\"target\":" + You + "},{\"ifYouDid\":true,\"node\":\"discard\",\"count\":1,\"target\":" + You + "}]}]");
    // Mask of Memory's trigger on an attacker: "Whenever this creature deals combat damage to a player, you may draw two cards. If you do, discard a card."
    internal static readonly string Rememberer = Creature("b62_rememberer", "{0}", 3, 3, ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dealsDamage\",\"source\":" + Self
        + ",\"combat\":true,\"recipient\":{\"of\":\"player\"}},\"effects\":[{\"optional\":true,\"node\":\"draw\",\"count\":2,\"target\":" + You + "},{\"ifYouDid\":true,\"node\":\"discard\",\"count\":1,\"target\":" + You + "}]}]");
    // Gruul Turf's trigger on a land: "When this land enters, return a land you control to its owner's hand."
    internal static readonly string Turf = Card("b62_turf", "", "\"Land\"", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":" + Self + "},"
        + "\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":{\"mode\":\"chosen\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Land\"]}}]}]").Replace("\"manaCost\":\"\",", "");
    internal static readonly string[] All = { Thrill, Thrill0, Score, Beast, Sage, Rememberer, Turf };

    // Two redirects for "a card would be put into a graveyard from a hand" (any player's): to exile / to the bottom of its library.
    private static string Redirect(string id, string dest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"hand\",\"toZone\":\"graveyard\"},"
            + "\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"indefinite\"}]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch6aDestroyTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported || d.Id.Contains("::"), $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + Redirect("b62_toExile", "exile") + "," + Redirect("b62_toLib", "libraryBottom") + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, Array.Empty<(int, string)>(), spells);
    private static GameEngine Setup3(ulong seed, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 3, seed, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), spells);

    /// <summary>800.4a (LeaveForced scripts): a game of three waiting on the Turf's ChooseObjectsRequest.</summary>
    internal static GameEngine LeaveSetupChoose() { var eng = Setup3(48120, "b62_turf"); ToTurfChoice(eng); return eng; }
    /// <summary>800.4a (LeaveForced scripts): a game of three waiting on an effect's DiscardRequest (701.9).</summary>
    internal static GameEngine LeaveSetupDiscard()
    {
        var eng = Setup3(48121, "b62_sage");
        var saved = TestHelpers.AutoOptionalUse;
        TestHelpers.AutoOptionalUse = true;
        try { ToEffectDiscard(eng, InHand(eng, "b62_sage")); }
        finally { TestHelpers.AutoOptionalUse = saved; }
        return eng;
    }

    /// <summary>Plays the Turf in player 0's next turn with a land drop left and passes until its trigger asks the choice.</summary>
    private static int ToTurfChoice(GameEngine eng)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        InHand(eng, "b62_turf");
        if (eng.State.Players[0].LandsPlayedThisTurn > 0) { int t1 = eng.State.TurnNumber; LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t1); }
        int hid = TestHelpers.HandCardOf(eng, 0, "b62_turf");
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.PlayLand, hid)), "play the land");
        int turf = eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == "b62_turf");
        int guard = 0;
        while (eng.Pending is not ChooseObjectsRequest && guard++ < 20)
        {
            if (eng.Pending is PriorityActionRequest p2) Ok(eng.SubmitDecision(new PriorityActionResponse(p2.RequestId, p2.PlayerIndex, PriorityActionType.Pass)), "pass");
            else throw new Exception("unexpected " + eng.Pending?.GetType().Name);
        }
        return turf;
    }

    /// <summary>Casts the sage (yes to "you may") and passes until its trigger's DiscardRequest.</summary>
    private static void ToEffectDiscard(GameEngine eng, int hid)
    {
        TestHelpers.EnsureManaAndCast(eng, 0, hid);
        int guard = 0;
        while (eng.Pending is not DiscardRequest { Reason: not null } && guard++ < 40)
        {
            if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
            else if (eng.Pending is OptionalEffectRequest oe) Ok(eng.SubmitDecision(new OptionalEffectResponse(oe.RequestId, oe.PlayerIndex, true)), "may: yes");
            else if (eng.Pending is DiscardRequest) throw new Exception("a cleanup discard came first");
            else throw new Exception("unexpected " + eng.Pending?.GetType().Name); // the auto-answerer would answer the discard too
        }
        if (eng.Pending is not DiscardRequest { Reason: not null }) throw new Exception($"no effect discard request, got {eng.Pending?.GetType().Name}");
    }
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int InHand(GameEngine eng, string id)
    {
        int hid = TestHelpers.HandCardOf(eng, 0, id);
        if (hid < 0) { TestHelpers.DrawUntilHas(eng, 0, id); TestHelpers.GoToMainFor(eng, 0); hid = TestHelpers.HandCardOf(eng, 0, id); }
        return hid;
    }
    private static PriorityActionRequest Prio(GameEngine eng, int p = 0)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        return eng.Pending as PriorityActionRequest is { } pr && pr.PlayerIndex == p ? pr : throw new Exception($"expected priority for {p}, got {eng.Pending?.GetType().Name}");
    }
    private static void Ok(SubmitResult r, string what) => Assert.True(r.Ok, what + ": " + r.Rejection?.Reason);
    private static bool InGraveyard(GameEngine eng, int oldId) => eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == oldId && m.NewObject.Zone == Zone.Graveyard);
    private static ObjectMovedZoneEvent? MoveOf(GameEngine eng, int oldId) => eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.OldObjectId == oldId);

    /// <summary>Player 0 announces <paramref name="hid"/> (no targets) and is asked which card pays the discard cost.</summary>
    private static AbilityCostChoiceRequest AnnounceToCostChoice(GameEngine eng, int hid)
    {
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)), "announce");
        var q = eng.Pending as AbilityCostChoiceRequest ?? throw new Exception($"expected the discard cost choice, got {eng.Pending?.GetType().Name}");
        Assert.Equal(hid, q.SpellObjectId, "the request names the card being cast");
        Assert.Equal("discard", q.CostKind, "a discard cost");
        Assert.True(q.Cancelable, "the cast can be cancelled here (734)");
        Assert.False(q.Options.Any(o => o.Contains(hid)), "601.2a: the card being cast is on the stack and can't pay its own discard cost");
        return q;
    }
    /// <summary>Pays the rest of the cast (mana) the way the Cast helper does.</summary>
    private static void PayRest(GameEngine eng)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr) Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)), "mana");
        TestHelpers.AutoHandleNonPriority(eng);
    }

    /// <summary>Keeps <paramref name="keep"/> cards in player 0's opening hand (the London mulligan, 103.5), every card of a deck of
    /// <paramref name="defId"/>; returns with player 0 at priority in its first main phase. Player 0 holds exactly <paramref name="keep"/>
    /// cards then: when player 1 starts, one card fewer is kept and player 0's first draw makes up the difference.</summary>
    private static GameEngine MulliganTo(ulong seed, string defId, int keep)
    {
        var eng = TestHelpers.NewGame(new List<List<string>> { TestHelpers.Deck((defId, 60), ("plateau", 39)), TestHelpers.Deck(("plateau", 99)) }, seed, Db());
        int want = eng.State.ActivePlayer == 0 ? keep : keep - 1;
        int guard = 0;
        while (guard++ < 40)
        {
            if (eng.Pending is MulliganRequest mr)
            {
                bool keepNow = mr.PlayerIndex != 0 || 7 - Math.Max(0, mr.MulligansTaken - FreeMulligans(eng)) <= want;
                Ok(eng.SubmitDecision(new MulliganResponse(mr.RequestId, mr.PlayerIndex, keepNow)), "mulligan");
            }
            else if (eng.Pending is BottomCardsRequest br)
            {
                // Keep the deck's own card: bottom plateaus first.
                var bottom = br.HandCardIds.OrderBy(id => eng.State.Objects[id].DefinitionId == defId ? 1 : 0).Take(br.CountToBottom).ToImmutableArray();
                Ok(eng.SubmitDecision(new BottomCardsResponse(br.RequestId, br.PlayerIndex, bottom)), "bottom");
            }
            else break;
        }
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        return eng;
    }
    private static int FreeMulligans(GameEngine eng) => eng.State.Players.Length > 2 ? 1 : 0; // 103.5c: the free first mulligan is multiplayer only

    // ------------------------------------------------------------------------------------------------ the spell's discard cost

    /// <summary>601.2h, I15: a hand holding only the spell can't pay "discard a card" (the spell itself is on the stack, 601.2a). The
    /// cast is not offered, and announcing it anyway is refused with the reason; nothing is committed.</summary>
    [MtgTest]
    public static void Test_B6a2_DiscardCost_OneCardHand_Refused()
    {
        var eng = MulliganTo(48101, "b62_thrill0", 1);
        Assert.Equal(1, eng.State.Players[0].Hand.Length, "setup: player 0 holds one card");
        int hid = eng.State.Players[0].Hand[0];
        Assert.Equal("b62_thrill0", eng.State.Objects[hid].DefinitionId, "setup: that card is the spell");
        var pr = Prio(eng);
        Assert.False(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == hid), "the cast is not offered (601.2h: no partial payment)");
        int logBefore = eng.Log.Count;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid));
        Assert.False(r.Ok, "announcing it is refused (I15)");
        Assert.True(r.Rejection!.Reason.Contains("601.2h"), "the refusal names the rule: " + r.Rejection.Reason);
        Assert.True(eng.State.Players[0].Hand.Contains(hid) && eng.State.Stack.IsEmpty, "nothing moved");
        Assert.True(ReferenceEquals(eng.Pending, pr), "the same priority request stays");
        Assert.True(eng.Log.Count >= logBefore, "the log only grows");
        CostModifierTests.Finish(eng);
    }

    /// <summary>A hand of the spell and two other cards: the player is asked which card to discard (601.2h), and exactly that card is
    /// discarded before the spell becomes cast (601.2i); then two cards are drawn. Ablation TestSpellDiscardAblation: the cost is chosen but
    /// never paid, so the chosen card stays in hand.</summary>
    [MtgTest]
    public static void Test_B6a2_DiscardCost_TwoCards_AsksAndDiscardsChosen()
    {
        void Run(bool ablate)
        {
            var eng = MulliganTo(48102, "b62_thrill0", 3);
            Assert.Equal(3, eng.State.Players[0].Hand.Length, "setup: player 0 holds three cards");
            int hid = eng.State.Players[0].Hand.First(id => eng.State.Objects[id].DefinitionId == "b62_thrill0");
            GameEngine.TestSpellDiscardAblation = ablate;
            try
            {
                var q = AnnounceToCostChoice(eng, hid);
                Assert.Equal(2, q.Options.Length, "two ways to pay: one per other card");
                Assert.True(q.Options.All(o => o.Length == 1), "each way is one card");
                int chosen = q.Options[1][0], other = q.Options[0][0];
                Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, 1)), "choose");
                PayRest(eng);
                Assert.True(InGraveyard(eng, chosen), "the chosen card was discarded");
                Assert.False(InGraveyard(eng, other), "the other card was not");
                var cast = eng.Log.OfType<SpellCastEvent>().Last(c => c.DefinitionId == "b62_thrill0");
                Assert.True(MoveOf(eng, chosen)!.Seq < cast.Seq, "the discard is paid before the spell becomes cast (601.2h-i)");
                Assert.Equal("discarded (cost)", MoveOf(eng, chosen)!.Reason, "logged as a cost payment");
                TestHelpers.ResolveAll(eng);
                Assert.Equal(3, eng.State.Players[0].Hand.Length, "3 - the spell - the discard + two draws");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestSpellDiscardAblation = false; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the discard cost is never paid");
    }

    /// <summary>734 (cancel) after the discard choice: at the mana payment the cast is cancelled; nothing was discarded, the spell is back
    /// in hand, and the same player has priority again with the same hand and graveyard. Also a cancel at the choice itself.</summary>
    [MtgTest]
    public static void Test_B6a2_DiscardCost_CancelAfterChoice_RestoresEverything()
    {
        foreach (bool atChoice in new[] { false, true })
        {
            var eng = Setup(48103, Array.Empty<(int, string[])>(), "b62_thrill");
            int hid = InHand(eng, "b62_thrill");
            var hand = eng.State.Players[0].Hand;
            var grave = eng.State.Players[0].Graveyard;
            var pool = eng.State.Players[0].Mana;
            var battlefield = eng.State.Battlefield;
            var q = AnnounceToCostChoice(eng, hid);
            DecisionRequest at = q;
            if (!atChoice)
            {
                Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, q.Options.Length - 1)), "choose");
                at = eng.Pending ?? throw new Exception("a payment request follows the choice");
                Assert.False(at is PriorityActionRequest, "the cast is still being paid for: " + at.GetType().Name);
            }
            Ok(eng.SubmitDecision(new CancelResponse(at.RequestId, 0)), "cancel");
            Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "player 0 has priority again (734.2)");
            Assert.True(eng.State.Players[0].Hand.SequenceEqual(hand), "the same hand, the spell and the chosen card included");
            Assert.True(eng.State.Players[0].Graveyard.SequenceEqual(grave), "nothing was discarded");
            Assert.Equal(pool, eng.State.Players[0].Mana, "the same mana pool");
            Assert.True(eng.State.Battlefield.SequenceEqual(battlefield) && eng.State.Stack.IsEmpty, "nothing on the stack, nothing tapped or sacrificed");
            CostModifierTests.Finish(eng);
        }
    }

    /// <summary>616.1, I18, both orders: two replacements apply to the discard paid as a cost (exile / the bottom of the library). The
    /// cast pauses for the order, resumes, and the spell is cast and resolves; the discarded card moves once, where the first-applied
    /// replacement puts it. Each order is its own test.</summary>
    private static void CostDiscardBothOrders(bool exileFirst, ulong seed)
    {
        var eng = Setup(seed, new[] { (0, new[] { "b62_toExile", "b62_toLib" }) }, "b62_thrill");
        int hid = InHand(eng, "b62_thrill");
        var q = AnnounceToCostChoice(eng, hid);
        int chosen = q.Options[0][0];
        Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, 0)), "choose");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr) Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)), "mana");
        var ro = eng.Pending as ReplacementOrderRequest ?? throw new Exception($"616.1: the discard pauses for the order, got {eng.Pending?.GetType().Name}");
        Assert.Equal(0, ro.PlayerIndex, "the discarding player chooses (616.1)");
        Assert.Equal(2, ro.CandidateReplacementIds.Length, "both apply");
        Assert.False(eng.Log.OfType<SpellCastEvent>().Any(c => c.StackObjectId == hid || c.DefinitionId == "b62_thrill" && eng.State.Stack.Any()), "not cast yet: the cost is being paid");
        int exileId = eng.State.ReplacementEffects.Single(r => ro.CandidateReplacementIds.Contains(r.Id)
            && eng.State.Objects.TryGetValue(r.SourceObjectId, out var src) && src.DefinitionId == "b62_toExile").Id;
        var order = ro.CandidateReplacementIds.OrderBy(i => (i == exileId) == exileFirst ? 0 : 1).ToImmutableArray();
        Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, 0, order)), "order");
        TestHelpers.AutoHandleNonPriority(eng);
        var mv = MoveOf(eng, chosen) ?? throw new Exception("the chosen card moved");
        Assert.Equal(exileFirst ? Zone.Exile : Zone.Library, mv.NewObject.Zone, "the first-applied replacement decides where it goes");
        Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == chosen), "one move (616.1: one replacement applied)");
        Assert.True(eng.Log.OfType<SpellCastEvent>().Any(c => c.DefinitionId == "b62_thrill"), "the cast finished after the resume (I18)");
        int handAfterCast = eng.State.Players[0].Hand.Length;
        TestHelpers.ResolveAll(eng);
        Assert.Equal(handAfterCast + 2, eng.State.Players[0].Hand.Length, "the spell resolved: two cards drawn");
        CostModifierTests.Finish(eng);
    }
    [MtgTest] public static void Test_B6a2_DiscardCost_616_1_ExileFirst() => CostDiscardBothOrders(true, 48104);
    [MtgTest] public static void Test_B6a2_DiscardCost_616_1_LibraryFirst() => CostDiscardBothOrders(false, 48104);

    // ------------------------------------------------------------------------------------------------ the discard effect (701.9)

    /// <summary>"You may draw two cards. If you do, discard a card." (Mask of Memory's effect): yes draws two and asks which card to
    /// discard (701.9b: the player chooses; the request names the effect); no draws nothing and discards nothing (ifYouDid, INT-49).</summary>
    [MtgTest]
    public static void Test_B6a2_DiscardEffect_YouMayDrawThenDiscard()
    {
        foreach (bool use in new[] { true, false })
        {
            var eng = Setup(48105, Array.Empty<(int, string[])>(), "b62_sage");
            int hid = InHand(eng, "b62_sage");
            var saved = TestHelpers.AutoOptionalUse;
            TestHelpers.AutoOptionalUse = use;
            try
            {
                TestHelpers.EnsureManaAndCast(eng, 0, hid);
                int handBefore = eng.State.Players[0].Hand.Length;
                int guard = 0;
                while (eng.Pending is not DiscardRequest && guard++ < 30)
                {
                    if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
                    else if (eng.Pending is OptionalEffectRequest oe) Ok(eng.SubmitDecision(new OptionalEffectResponse(oe.RequestId, oe.PlayerIndex, use)), "may");
                    else if (eng.Pending is DiscardRequest) break;
                    else TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty && eng.Pending is PriorityActionRequest) break;
                }
                if (use)
                {
                    var dr = eng.Pending as DiscardRequest ?? throw new Exception($"yes: a discard request, got {eng.Pending?.GetType().Name}");
                    Assert.Equal(1, dr.CountToDiscard, "discard a card");
                    Assert.True(dr.Reason != null && dr.Reason.Contains("701.9"), "the request names the effect (not cleanup): " + dr.Reason);
                    Assert.Equal(handBefore + 2, dr.HandCardIds.Length, "asked after the two draws");
                    int pick = dr.HandCardIds[^1];
                    Ok(eng.SubmitDecision(new DiscardResponse(dr.RequestId, 0, ImmutableArray.Create(pick))), "discard");
                    Assert.True(InGraveyard(eng, pick), "the chosen card is discarded");
                    Assert.Equal("discarded", MoveOf(eng, pick)!.Reason, "logged as a discard");
                    Assert.Equal(handBefore + 1, eng.State.Players[0].Hand.Length, "+2 -1");
                }
                else
                {
                    Assert.False(eng.Pending is DiscardRequest, "no: nothing to discard");
                    Assert.Equal(handBefore, eng.State.Players[0].Hand.Length, "no draw, no discard");
                }
                TestHelpers.ResolveAll(eng);
                CostModifierTests.Finish(eng);
            }
            finally { TestHelpers.AutoOptionalUse = saved; }
        }
    }

    /// <summary>616.1, I18, both orders, for the discard effect: the two replacements apply to the effect's discard; it pauses, resumes,
    /// and the card goes where the first-applied replacement puts it.</summary>
    private static void EffectDiscardBothOrders(bool exileFirst)
    {
        var eng = Setup(48106, new[] { (0, new[] { "b62_toExile", "b62_toLib" }) }, "b62_sage");
        int hid = InHand(eng, "b62_sage");
        var saved = TestHelpers.AutoOptionalUse;
        TestHelpers.AutoOptionalUse = true;
        try
        {
            ToEffectDiscard(eng, hid);
            var dr = (DiscardRequest)eng.Pending!;
            int pick = dr.HandCardIds[0];
            Ok(eng.SubmitDecision(new DiscardResponse(dr.RequestId, 0, ImmutableArray.Create(pick))), "discard");
            var ro = eng.Pending as ReplacementOrderRequest ?? throw new Exception($"616.1: the discard pauses, got {eng.Pending?.GetType().Name}");
            int exileId = eng.State.ReplacementEffects.Single(r => ro.CandidateReplacementIds.Contains(r.Id)
                && eng.State.Objects.TryGetValue(r.SourceObjectId, out var src) && src.DefinitionId == "b62_toExile").Id;
            Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, 0, ro.CandidateReplacementIds.OrderBy(i => (i == exileId) == exileFirst ? 0 : 1).ToImmutableArray())), "order");
            TestHelpers.AutoHandleNonPriority(eng);
            Assert.Equal(exileFirst ? Zone.Exile : Zone.Library, MoveOf(eng, pick)!.NewObject.Zone, "the first-applied replacement decides");
            Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == pick), "one move");
            TestHelpers.ResolveAll(eng);
            CostModifierTests.Finish(eng);
        }
        finally { TestHelpers.AutoOptionalUse = saved; }
    }
    [MtgTest] public static void Test_B6a2_DiscardEffect_616_1_ExileFirst() => EffectDiscardBothOrders(true);
    [MtgTest] public static void Test_B6a2_DiscardEffect_616_1_LibraryFirst() => EffectDiscardBothOrders(false);

    /// <summary>I24: the combat preview leaves the Mask-of-Memory-shaped trigger out (it reads hidden cards: the draws and the discard),
    /// names that it did, never reveals a card, and the real game is untouched (PreviewTests.Preview asserts it).</summary>
    [MtgTest]
    public static void Test_B6a2_Preview_DiscardTrigger_LeftOut_GameUntouched()
    {
        var eng = Setup(48107, new[] { (0, new[] { "b62_rememberer" }) });
        int rem = One(eng, "b62_rememberer");
        TestHelpers.PassToDeclare(eng, 0);
        var proposal = new CombatProposal(0, ImmutableArray.Create(new AttackAssignment(rem, 1)), ImmutableArray<BlockAssignment>.Empty, ImmutableArray<BlockerOrderProposal>.Empty);
        var pv = PreviewTests.Preview(eng, 0, proposal);
        Assert.True(pv.Legal && pv.Complete, "the preview runs to the end");
        Assert.True(pv.Flags.Any(f => f.Kind == "LeftOutHidden"), "the draw-then-discard trigger is left out, named");
        var opponentHand = eng.State.Players[1].Hand.Select(id => eng.State.Objects[id].DefinitionId).Distinct().ToList();
        foreach (var text in pv.Flags.Select(f => f.What).Concat(pv.Choices.Select(c => c.What)))
            foreach (var card in eng.State.Players[0].Hand.Concat(eng.State.Players[0].Library).Select(id => eng.Cards.Get(eng.State.Objects[id].DefinitionId).Name).Distinct())
                Assert.False(card != "b62_rememberer" && text.Contains(card), $"the preview names no hidden card ({card} in \"{text}\")");
        _ = opponentHand;
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ the shapes of §6

    /// <summary>Big Score's shape: discard a card, draw two, create two tapped Treasures (111.1, 111.10a).</summary>
    [MtgTest]
    public static void Test_B6a2_BigScore_DrawsAndTwoTappedTreasures()
    {
        var eng = Setup(48108, Array.Empty<(int, string[])>(), "b62_score");
        int hid = InHand(eng, "b62_score");
        int mark = eng.Log.Count;
        TestHelpers.EnsureManaAndCast(eng, 0, hid);
        TestHelpers.ResolveAll(eng);
        var made = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().ToList();
        Assert.Equal(2, made.Count, "two tokens");
        foreach (var t in made)
        {
            Assert.Equal(0, t.Token.ControllerIndex, "yours");
            Assert.True(eng.Cards.Get(t.Token.DefinitionId).Name == "Treasure", "a Treasure");
            Assert.True(t.Token.Tapped, "created tapped");
        }
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Count(m => m.Reason == "discarded (cost)"), "one card discarded as the cost");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Beast Within's shape: destroy target permanent of any type (701.8a); its controller (read as the spell resolves, from
    /// last known information) creates the 3/3 Beast, on either side.</summary>
    [MtgTest]
    public static void Test_B6a2_BeastWithin_ItsControllerGetsTheBeast()
    {
        foreach (var (victimDef, side) in new[] { ("b6_gizmo", 1), ("b1_bear", 0) })
        {
            var eng = Setup(48109, new[] { (1, new[] { "b6_gizmo" }), (0, new[] { "b1_bear" }) }, "b62_beast");
            int v = One(eng, victimDef, side);
            int hid = InHand(eng, "b62_beast");
            int mark = eng.Log.Count;
            TestHelpers.EnsureManaAndCast(eng, 0, hid, v);
            TestHelpers.ResolveAll(eng);
            Assert.False(eng.State.Battlefield.Contains(v), victimDef + " is destroyed");
            var beast = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Single();
            Assert.Equal(side, beast.Token.ControllerIndex, "the destroyed permanent's controller gets the Beast");
            var bd = eng.Cards.Get(beast.Token.DefinitionId);
            Assert.True(bd.Power == 3 && bd.Toughness == 3 && bd.IsCreature, "a 3/3 creature token");
            CostModifierTests.Finish(eng);
        }
    }

    /// <summary>Gruul Turf's trigger: "return a land you control to its owner's hand" chooses as it resolves, without targeting (608.2c):
    /// every land its controller controls is an option (the Turf itself too), no opponent's land; the chosen land returns.</summary>
    [MtgTest]
    public static void Test_B6a2_GruulTurf_ChoosesALandYouControl()
    {
        var eng = Setup(48110, Array.Empty<(int, string[])>(), "b62_turf");
        int turf = ToTurfChoice(eng);
        var q = eng.Pending as ChooseObjectsRequest ?? throw new Exception("a choose-objects request");
        Assert.Equal(1, q.Count, "choose one");
        Assert.True(q.Options.Contains(turf), "the Turf itself may be returned");
        Assert.True(q.Options.All(id => eng.State.Objects[id].ControllerIndex == 0 && eng.Cards.Get(eng.State.Objects[id].DefinitionId).IsLand), "only lands you control");
        Assert.True(eng.State.Battlefield.Any(x => eng.State.Objects[x].ControllerIndex == 1 && eng.Cards.Get(eng.State.Objects[x].DefinitionId).IsLand), "setup: the opponent has lands");
        int plateau = q.Options.First(id => id != turf);
        var bad = eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, ImmutableArray.Create(plateau, turf)));
        Assert.False(bad.Ok, "two objects for a choice of one are refused (I15)");
        Ok(eng.SubmitDecision(new ChooseObjectsResponse(q.RequestId, 0, ImmutableArray.Create(plateau))), "choose");
        var mv = MoveOf(eng, plateau) ?? throw new Exception("the land moved");
        Assert.Equal(Zone.Hand, mv.NewObject.Zone, "returned to its owner's hand");
        Assert.True(eng.State.Battlefield.Contains(turf), "the Turf stays");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Mask of Memory (O-52): the trigger is the Mask's own, so its controller (603.3a) is asked, draws two and discards one, also when another player
    /// controls the equipped creature.</summary>
    [MtgTest]
    public static void Test_B6a2_MaskOfMemory_ItsControllerDraws_WhoeverControlsTheCreature()
    {
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b6a2-mask-of-memory.json"))).All) { Assert.True(d.Supported, d.UnsupportedReason ?? ""); all[d.Id] = d; }
        foreach (bool stolen in new[] { true, false })
        {
            var eng = WardTests.BoardOn(new CardDatabase(all.Values), 48130, new[] { 1, 0, 0 }, new[] { (0, "mask_of_memory"), (0, "m_big") }, Array.Empty<string>());
            int mask = WardTests.One(eng, "mask_of_memory", 0), big = WardTests.One(eng, "m_big", 0), attacker = stolen ? 1 : 0;
            WardTests.PassTo(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, mask, 0), null, null, big); WardTests.Ask(eng);
            Assert.Equal(big, eng.State.Objects[mask].AttachedTo?.Id ?? -1, "equipped");
            if (stolen) eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, big, "m_big", "setController", 0, 0, "targetCreature", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(big), ControllerPlayer: 1, CreatedTurn: eng.State.TurnNumber));
            LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest d && d.PlayerIndex == attacker);
            int[] Hands() => eng.State.Players.Select(p => p.Hand.Length).ToArray(); string Text(int[] h) => string.Join(",", h);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, attacker, ImmutableArray.Create(new AttackAssignment(big, 2)))), "attack");
            var before = Hands(); var was = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = null;
            try { LeaveForced.Until(eng, e => e.Pending is OptionalEffectRequest); } finally { TestHelpers.AutoOptionalUse = was; }
            Assert.Equal(0, eng.Pending!.PlayerIndex, "the Mask's controller is asked"); Assert.Equal(Text(before), Text(Hands()), "nothing yet");
            Ok(eng.SubmitDecision(new OptionalEffectResponse(eng.Pending.RequestId, 0, true)), "yes");
            var q = eng.Pending as DiscardRequest ?? throw new Exception($"a discard is asked, not {eng.Pending?.GetType().Name}");
            Assert.True(q.PlayerIndex == 0 && q.CountToDiscard == 1 && eng.State.Players[0].Hand.Length == before[0] + 2, "two cards drawn, then the same player discards one");
            Ok(eng.SubmitDecision(new DiscardResponse(q.RequestId, 0, ImmutableArray.Create(q.HandCardIds[0]))), "discard");
            Assert.Equal(Text(before.Select((n, p) => p == 0 ? n + 1 : n).ToArray()), Text(Hands()), "nobody else drew or discarded");
            TestHelpers.ResolveAll(eng); CostModifierTests.Finish(eng);
        }
    }
}
