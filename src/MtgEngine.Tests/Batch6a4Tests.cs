using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.50 card batch 6a, part 4 (ruling ENGINE-2026-12-19-batch6a-part4; walkthrough 2026-12-18-batch6a-part2 §5; DSL v0.34):
/// scry (701.22): one ScryRequest to the scrying seat only (I8, I24, P2), one LibraryScriedEvent, scry 0 is nothing (701.22b), a short
/// library looks at what it has (609.3, 701.22d). Also the part 3 review findings: two exile links ended by one event return their
/// cards together (F1, 610.3d), and a blink's exile of several targets is one event (F2, 603.10a). Each scenario ends with
/// ValidateState and replay equality (CostModifierTests.Finish).</summary>
public static class Batch6a4Tests
{
    internal const string V = "0.34";
    private static string Card(string id, string cost, string types, string extra)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\"" + (cost == "" ? "" : ",\"manaCost\":\"" + cost + "\"") + ",\"types\":[" + types + "]" + extra + "}";
    private static string Creature(string id, int p, int t, string extra = "", string types = "\"Creature\"")
        => Card(id, "{0}", types, ",\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + extra);
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Self = "{\"self\":true}";
    private static string On(string on, string effects) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":" + Self + "},\"effects\":[" + effects + "]}";
    private static string Scry(string count) => "{\"node\":\"scry\",\"count\":" + count + ",\"target\":" + You + "}";

    // Imperial Oath at {0}: "Create three 2/2 white Samurai creature tokens with vigilance. Scry 3."
    internal static readonly string Oath = Card("b64_oath", "{0}", "\"Sorcery\"", ",\"spell\":{\"effects\":[{\"node\":\"createToken\",\"name\":\"Samurai\",\"power\":2,\"toughness\":2,"
        + "\"colors\":[\"W\"],\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"keywords\":[\"vigilance\"],\"count\":3,\"target\":" + You + "}," + Scry("3") + "]}");
    // "When this creature enters, scry X, where X is the number of artifacts you control." (X = 0 is no scry, 701.22b)
    internal static readonly string SeerX = Creature("b64_seerx", 1, 1, ",\"abilities\":[" + On("entersBattlefield",
        Scry("{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Artifact\"]}}")) + "]");
    // "Whenever this creature attacks, scry 1."
    internal static readonly string Raider = Creature("b64_raider", 3, 3, ",\"abilities\":[" + On("attacks", Scry("1")) + "]");
    // "Whenever another creature you control leaves the battlefield, you gain 1 life."
    internal static readonly string Watch = Creature("b64_watch", 1, 1, ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"leavesBattlefield\",\"source\":"
        + "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"other\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}]");
    // Banishing Light as an enchantment creature (so one wrath removes two of them at once).
    internal static readonly string BanishC = Creature("b64_banishc", 1, 1, ",\"abilities\":[" + On("entersBattlefield", "{\"node\":\"moveZone\",\"destination\":\"exile\",\"until\":\"sourceLeaves\","
        + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"opponent\",\"notTypes\":[\"Land\"]}}") + "]", "\"Enchantment\",\"Creature\"");
    internal static readonly string Wrath = Card("b64_wrath", "{0}", "\"Sorcery\"", ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}");
    internal static readonly string[] All = { Oath, SeerX, Raider, Watch, BanishC, Wrath };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch6a3Tests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported || d.Id.Contains("::"), $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, Array.Empty<(int, string)>(), spells);

    private static int[] All_(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();
    private static int InHand(GameEngine eng, string id, int count = 1)
    {
        if (eng.State.Players[0].Hand.Count(h => eng.State.Objects[h].DefinitionId == id) < count) { TestHelpers.DrawUntilHas(eng, 0, id, count); TestHelpers.GoToMainFor(eng, 0); }
        return TestHelpers.HandCardOf(eng, 0, id);
    }
    private static void Ok(SubmitResult r, string what) => Assert.True(r.Ok, what + ": " + r.Rejection?.Reason);

    /// <summary>Player 0 casts <paramref name="hid"/> and passes until its scry asks (or the stack and queue are empty: null).</summary>
    private static ScryRequest? CastToScry(GameEngine eng, int hid)
    {
        bool saved = TestHelpers.AutoScry;
        TestHelpers.AutoScry = false;
        try
        {
            TestHelpers.EnsureManaAndCast(eng, 0, hid);
            return PassToScry(eng);
        }
        finally { TestHelpers.AutoScry = saved; }
    }
    private static ScryRequest? PassToScry(GameEngine eng)
    {
        bool saved = TestHelpers.AutoScry;
        TestHelpers.AutoScry = false;
        try
        {
            for (int guard = 0; guard < 60; guard++)
            {
                TestHelpers.AutoHandleNonPriority(eng);
                if (eng.Pending is ScryRequest sq) return sq;
                if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return null;
                if (eng.Pending is PriorityActionRequest pr) Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
                else throw new Exception("unexpected " + eng.Pending?.GetType().Name);
            }
            throw new Exception("no scry");
        }
        finally { TestHelpers.AutoScry = saved; }
    }
    /// <summary>Moves player 0's library cards to the graveyard (as another effect would) until <paramref name="left"/> remain.</summary>
    private static void MillTo(GameEngine eng, int left)
    {
        while (eng.State.Players[0].Library.Length > left) eng.TestMoveObject(eng.State.Players[0].Library[^1], Zone.Graveyard);
    }

    // ------------------------------------------------------------------------------------------------ 1. scry (701.22a)

    /// <summary>Imperial Oath: three Samurai, then scry 3. The request names the top three cards, top first, to player 0 only. Two go
    /// to the bottom in the order given, one stays on top; the rest of the library keeps its order. Ablation (nothing reaches the
    /// bottom): the bottom check fails.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry_SomeToBottom_OrderKept()
    {
        void Run(bool ablate)
        {
            var eng = Setup(50101, Array.Empty<(int, string[])>(), "b64_oath");
            int hid = InHand(eng, "b64_oath");
            GameEngine.TestScryNothingToBottom = ablate;
            try
            {
                var lib0 = eng.State.Players[0].Library;
                var q = CastToScry(eng, hid) ?? throw new Exception("no scry request");
                Assert.Equal(0, q.PlayerIndex, "the caster scries");
                Assert.Equal(3, q.Count, "scry 3");
                Assert.True(q.Cards.SequenceEqual(lib0.Take(3)), "the request names the top three cards, top first");
                Assert.Equal(3, eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken), "three tokens first (608.2c: in order)");
                Ok(eng.SubmitDecision(new ScryResponse(q.RequestId, 0, ImmutableArray.Create(q.Cards[2]), ImmutableArray.Create(q.Cards[0], q.Cards[1]))), "scry");
                var lib = eng.State.Players[0].Library;
                Assert.Equal(q.Cards[2], lib[0], "the kept card is on top");
                Assert.True(lib.Skip(1).Take(lib.Length - 3).SequenceEqual(lib0.Skip(3)), "the rest keeps its order");
                Assert.True(lib.TakeLast(2).SequenceEqual(new[] { q.Cards[0], q.Cards[1] }), "the two go to the bottom in the order given (the last is the bottom card)");
                var ev = eng.Log.OfType<LibraryScriedEvent>().Single();
                Assert.Equal(3, ev.Count, "one scry event, logged (I8)");
                TestHelpers.ResolveAll(eng);
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestScryNothingToBottom = false; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: nothing reaches the bottom");
    }

    /// <summary>609.3, 701.22d: scry 3 with two cards in the library looks at both (the request names two, Count stays 3); with an empty
    /// library the scry still happens (logged) and asks nothing.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry_ShortAndEmptyLibrary()
    {
        var eng = Setup(50102, Array.Empty<(int, string[])>(), "b64_oath");
        InHand(eng, "b64_oath", 2);
        MillTo(eng, 2);
        var two = eng.State.Players[0].Library;
        var q = CastToScry(eng, TestHelpers.HandCardOf(eng, 0, "b64_oath")) ?? throw new Exception("no scry request");
        Assert.Equal(3, q.Count, "scry 3");
        Assert.True(q.Cards.SequenceEqual(two), "a short library: the player looks at all of it (609.3)");
        Ok(eng.SubmitDecision(new ScryResponse(q.RequestId, 0, ImmutableArray<int>.Empty, ImmutableArray.Create(two[1], two[0]))), "both to the bottom, reversed");
        Assert.True(eng.State.Players[0].Library.SequenceEqual(new[] { two[1], two[0] }), "reordered as answered");
        TestHelpers.ResolveAll(eng);
        MillTo(eng, 0);
        TestHelpers.GoToMainFor(eng, 0);
        var none = CastToScry(eng, TestHelpers.HandCardOf(eng, 0, "b64_oath"));
        Assert.True(none == null, "an empty library: nothing to ask");
        var last = eng.Log.OfType<LibraryScriedEvent>().Last();
        Assert.True(last.Count == 3 && last.Top.IsEmpty && last.Bottom.IsEmpty, "the scry still happened (701.22d), with no cards");
        CostModifierTests.Finish(eng);
    }

    /// <summary>701.22b: scry X with X = 0 (no artifacts) is no scry event: no request, nothing logged, and the trigger resolves.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry0_NoRequestNoEvent()
    {
        var eng = Setup(50103, Array.Empty<(int, string[])>(), "b64_seerx");
        int hid = InHand(eng, "b64_seerx");
        Assert.True(!eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId.StartsWith("b6", StringComparison.Ordinal) && eng.Cards.Get(eng.State.Objects[x].DefinitionId).Types!.Contains("Artifact")), "setup: no artifacts");
        int logBefore = eng.Log.Count;
        var q = CastToScry(eng, hid);
        Assert.True(q == null, "scry 0 asks nothing");
        Assert.False(eng.Log.Skip(logBefore).OfType<LibraryScriedEvent>().Any(), "and logs no scry event (701.22b)");
        Assert.True(eng.Log.Skip(logBefore).OfType<SpellResolvedEvent>().Count() >= 2, "the creature and its trigger resolved");
        CostModifierTests.Finish(eng);
    }

    /// <summary>I15: an answer that names a card twice, a card not looked at, a card of the library below the looked-at ones, or leaves a
    /// card out is refused and the same request stays; a good answer then goes through.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry_IllegalAnswersRefused()
    {
        var eng = Setup(50104, Array.Empty<(int, string[])>(), "b64_oath");
        var q = CastToScry(eng, InHand(eng, "b64_oath")) ?? throw new Exception("no scry request");
        int deeper = eng.State.Players[0].Library[3];
        int handCard = eng.State.Players[0].Hand.FirstOrDefault(-1);
        var bad = new List<ScryResponse>
        {
            new(q.RequestId, 0, q.Cards, ImmutableArray.Create(q.Cards[0])),                              // twice
            new(q.RequestId, 0, q.Cards.RemoveAt(0), ImmutableArray.Create(deeper)),                     // a card below the three
            new(q.RequestId, 0, q.Cards.RemoveAt(0), ImmutableArray<int>.Empty),                         // one left out
            new(q.RequestId, 1, q.Cards, ImmutableArray<int>.Empty),                                     // the other seat
        };
        if (handCard >= 0) bad.Add(new(q.RequestId, 0, q.Cards.RemoveAt(0).Add(handCard), ImmutableArray<int>.Empty)); // not a library card
        foreach (var b in bad)
        {
            Assert.False(eng.SubmitDecision(b).Ok, "refused: " + string.Join(",", b.Top) + " / " + string.Join(",", b.Bottom));
            Assert.True(ReferenceEquals(eng.Pending, q), "the same request stays (I15)");
        }
        Ok(eng.SubmitDecision(new ScryResponse(q.RequestId, 0, ImmutableArray<int>.Empty, q.Cards)), "all to the bottom");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 2. hidden information (I24, P2)

    /// <summary>While player 0 scries, seat 1 has no request, and seat 1's view, pending and card facts are the same as on a fork whose
    /// hidden cards (to seat 1) are permuted: seat 1 learns nothing of the looked-at cards. Seat 0's card facts know them. After the
    /// answer, seat 1's view still matches the permuted fork's.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry_HiddenFromOtherSeats()
    {
        var eng = Setup(50105, Array.Empty<(int, string[])>(), "b64_oath");
        var q = CastToScry(eng, InHand(eng, "b64_oath")) ?? throw new Exception("no scry request");
        var game = eng;
        Assert.True(game.Seat(1).Pending() == null, "seat 1 is not asked");
        Assert.True(game.Seat(0).Pending() is ScryRequest, "seat 0 is");
        foreach (var d in q.CardDefinitions) Assert.True(game.Seat(0).CardFacts(d) != null, $"seat 0 may know {d}");
        string Seen(GameEngine e)
        {
            var h = e;
            var defs = e.Cards.All.Select(d => d.Id).OrderBy(x => x, StringComparer.Ordinal).Where(d => h.Seat(1).CardFacts(d) != null);
            return System.Text.Json.JsonSerializer.Serialize(h.Seat(1).View()) + "|" + (h.Seat(1).Pending() == null) + "|" + string.Join(",", defs);
        }
        var fork = eng.TestFork(PreviewTests.Permuted(eng.State, 1));
        Assert.Equal(Seen(eng), Seen(fork), "seat 1 sees the same with the hidden cards permuted");
        Ok(eng.SubmitDecision(new ScryResponse(q.RequestId, 0, ImmutableArray.Create(q.Cards[1]), ImmutableArray.Create(q.Cards[0], q.Cards[2]))), "scry");
        Ok(fork.SubmitDecision(new ScryResponse(q.RequestId, 0, ImmutableArray.Create(q.Cards[1]), ImmutableArray.Create(q.Cards[0], q.Cards[2]))), "scry on the fork");
        Assert.Equal(Seen(eng), Seen(fork), "and after the answer");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>I24: a combat preview of an attack whose trigger scries leaves the trigger out (flag LeftOutHidden), never changes the
    /// game (PreviewTests.Preview asserts it) and answers the same when the hidden cards are permuted. The real attack then asks seat 0.</summary>
    [MtgTest]
    public static void Test_B6a4_Scry_PreviewLeavesItOut()
    {
        var eng = Setup(50106, new[] { (0, new[] { "b64_raider" }) });
        int raider = All_(eng, "b64_raider").Single();
        TestHelpers.PassToDeclare(eng, 0);
        var p = PreviewTests.Attack(0, new[] { (raider, 1) });
        var pv = PreviewTests.Preview(eng, 0, p);
        Assert.True(pv.Legal, "the preview ran");
        Assert.True(pv.Flags.Any(f => f.Kind == "LeftOutHidden"), "the scry trigger is left out of the preview");
        var fork = eng.TestFork(PreviewTests.Permuted(eng.State, 0));
        Assert.Equal(PreviewTests.Describe(pv), PreviewTests.Describe(fork.PreviewCombatFor(0, p)), "the same answer when hidden cards differ");
        CostModifierTests.Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ 3. review findings F1, F2

    /// <summary>F1 (610.3d): two Banishing Lights (here enchantment creatures) destroyed by one wrath: both links end and both exiled
    /// creatures return in one simultaneous move batch (the two returns are adjacent moves after both links ended; each enters once).
    /// Ablation LinksOneByOne (one link per pass): the returns are two batches and the check fails.</summary>
    [MtgTest]
    public static void Test_B6a4_F1_TwoLinksOneEvent_ReturnTogether()
    {
        void Run(bool ablate)
        {
            bool att0 = TestHelpers.AutoAnswerTriggerTargets;
            TestHelpers.AutoAnswerTriggerTargets = true; // each Banishing Light's target: the first option
            try { RunF1(ablate); } finally { TestHelpers.AutoAnswerTriggerTargets = att0; }
        }
        void RunF1(bool ablate)
        {
            var eng = Setup(50107, new[] { (1, new[] { "b63_greeter", "b63_greeter" }) }, "b64_banishc", "b64_wrath");
            var victims = All_(eng, "b63_greeter", 1);
            InHand(eng, "b64_banishc", 2);
            TestHelpers.EnsureManaAndCast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b64_banishc"));
            TestHelpers.ResolveAll(eng);
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.EnsureManaAndCast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b64_banishc"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(2, eng.State.ExileLinks?.Count ?? 0, "setup: two links");
            Assert.True(victims.All(v => !eng.State.Battlefield.Contains(v)), "setup: both creatures exiled");
            int oppLife = eng.State.Players[1].Life;
            int hid = InHand(eng, "b64_wrath");
            if (ablate) GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.LinksOneByOne;
            try
            {
                TestHelpers.EnsureManaAndCast(eng, 0, hid);
                TestHelpers.ResolveAll(eng);
                var ends = eng.Log.OfType<ExileLinkEndedEvent>().ToList();
                var backs = eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.FromZone == Zone.Exile && m.NewObject.Zone == Zone.Battlefield).ToList();
                Assert.Equal(2, ends.Count, "both links ended");
                Assert.Equal(2, backs.Count, "both cards returned");
                Assert.True(backs.All(b => b.NewObject.OwnerIndex == 1 && EffectHooks.DerivedController(eng.State.Objects[b.NewObject.Id], eng.State, eng.Cards) == 1), "under their owner's control (610.3c)");
                Assert.True(ends.Max(e => e.Seq) < backs.Min(b => b.Seq) && Math.Abs(backs[0].Seq - backs[1].Seq) == 1, "one simultaneous return: both links ended, then the two moves together (610.3d)");
                Assert.Equal(oppLife + 2, eng.State.Players[1].Life, "each entered once");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the links return one by one");
    }

    /// <summary>0.3.55 (found by the 1000 games, seed 262): Banishing Light's source dies as a state-based action, and two replacements
    /// apply to the returned creature's entry (614.1c, 616.1). The return asks for their order; before the fix the engine threw "SBA
    /// fixed-point mark outlived its pass", because the mark of the state-based check before the return was still set.</summary>
    [MtgTest]
    public static void Test_B6a4_LinkedReturn_AfterSba_TwoEntryReplacements()
    {
        var merged = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        string sweep = Card("b64_sweep", "{0}", "\"Sorcery\"", ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}");
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + sweep + "," + B3EntryTests.Authority + "]}").All)
        { Assert.True(d.Supported || d.Id.Contains("::"), $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (int first in new[] { 0, 1 }) // both orders (616.1)
        {
            bool att0 = TestHelpers.AutoAnswerTriggerTargets;
            TestHelpers.AutoAnswerTriggerTargets = true;
            try
            {
                var eng = CostModifierTests.SetupWith(new CardDatabase(merged.Values), "plateau", 2, 55262, new[] { (1, new[] { "b63_greeter" }), (0, new[] { "b3_authority", "b3_authority" }) },
                    Array.Empty<(int, string)>(), new[] { "b64_banishc", "b64_sweep" });
                TestHelpers.EnsureManaAndCast(eng, 0, InHand(eng, "b64_banishc"));
                TestHelpers.ResolveAll(eng);
                Assert.Equal(1, eng.State.ExileLinks?.Count ?? 0, "setup: one link");
                TestHelpers.EnsureManaAndCast(eng, 0, InHand(eng, "b64_sweep"));
                for (int n = 0; eng.Pending is not ReplacementOrderRequest && n < 20; n++)
                    Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)), "pass");
                Assert.True(eng.Log.OfType<StateBasedActionsEvent>().Any() && eng.Log.OfType<ExileLinkEndedEvent>().Count() == 1, "the source died to a state-based action and its link ended");
                var ror = eng.Pending as ReplacementOrderRequest ?? throw new Exception("no order asked for the returned creature's entry");
                var order = first == 0 ? ror.CandidateReplacementIds : ror.CandidateReplacementIds.Reverse().ToImmutableArray();
                Ok(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order)), "order");
                TestHelpers.ResolveAll(eng);
                int back = All_(eng, "b63_greeter", 1).Single();
                Assert.True(eng.State.Objects[back].Tapped, "returned to its owner, tapped");
                CostModifierTests.Finish(eng);
            }
            finally { TestHelpers.AutoAnswerTriggerTargets = att0; }
        }
    }

    /// <summary>F2 (603.10a): Eerie Interlude exiles two creatures that each say "whenever another creature you control leaves the
    /// battlefield, you gain 1 life". The exile is one event, so each looks back and sees the other leave: 2 life. Ablation
    /// ExileOneByOne (two events): the second to leave no longer sees the first, 1 life.</summary>
    [MtgTest]
    public static void Test_B6a4_F2_MultiExileOneEvent_LooksBack()
    {
        void Run(bool ablate)
        {
            var eng = Setup(50108, new[] { (0, new[] { "b64_watch", "b64_watch" }) }, "b63_eerie");
            var two = All_(eng, "b64_watch");
            int hid = InHand(eng, "b63_eerie");
            int life = eng.State.Players[0].Life;
            if (ablate) GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.ExileOneByOne;
            try
            {
                TestHelpers.TapAllLands(eng, 0);
                TestHelpers.AutoHandleNonPriority(eng);
                var pr = (PriorityActionRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)), "announce");
                var tr = (TargetSelectionRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, two.Select(t => new Target(TargetType.Permanent, t)).ToImmutableArray())), "two targets");
                TestHelpers.AutoHandleNonPriority(eng);
                if (eng.Pending is ManaPaymentRequest mr) Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)), "mana");
                TestHelpers.ResolveAll(eng);
                Assert.True(two.All(t => !eng.State.Battlefield.Contains(t)), "both exiled");
                Assert.Equal(life + 2, eng.State.Players[0].Life, "each saw the other leave (603.10a)");
                CostModifierTests.Finish(eng);
            }
            finally { GameEngine.TestZoneReturnAblation = GameEngine.ZoneReturnAblation.None; }
        }
        Run(false);
        B1ProtectionTests.Fails(() => Run(true), "ablation: the exiles are separate events");
    }

    // ------------------------------------------------------------------------------------------------ 4. checker refusals

    /// <summary>701.22c (several players scry at once) is refused by name; a v0.33 file does not know the node (I13); Loran's Escape's
    /// grant half is not a spell list shape yet (E6b), so the card is refused for that, not for its scry.</summary>
    [MtgTest]
    public static void Test_B6a4_Checker_Refusals()
    {
        string Reason(string json)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
            var r = doc.RootElement.GetProperty("results")[0];
            Assert.Equal("unsupported", r.GetProperty("outcome").GetString(), "refused");
            return r.GetProperty("reason").GetString()!;
        }
        string each = "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + Creature("b64_each", 1, 1, ",\"abilities\":[" + On("entersBattlefield",
            "{\"node\":\"scry\",\"count\":1,\"target\":{\"mode\":\"each\",\"of\":\"player\"}}") + "]") + "]}";
        Assert.True(Reason(each).Contains("701.22c"), "each player scries: refused by name");
        string old = "{\"schemaVersion\":\"0.33\",\"cards\":[" + Creature("b64_old", 1, 1, ",\"abilities\":[" + On("entersBattlefield", Scry("1")) + "]") + "]}";
        Assert.True(Reason(old).Contains("'scry' unknown"), "a v0.33 file has no scry node");
        string loran = "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + Card("b64_loran", "{U}", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":["
            + "{\"node\":\"grantKeyword\",\"keywords\":[\"hexproof\",\"indestructible\"],\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}},"
            + Scry("1") + "]}") + "]}";
        Assert.False(Reason(loran).Contains("scry"), "Loran's Escape waits for its grant half, not for scry");
    }

    // ------------------------------------------------------------------------------------------------ 800.4a leave script

    /// <summary>800.4a (LeaveForced scripts): a game of three waiting on Imperial Oath's ScryRequest.</summary>
    internal static GameEngine LeaveSetupScry()
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 3, 50120, Array.Empty<(int, string[])>(), Array.Empty<(int, string)>(), "b64_oath");
        if (CastToScry(eng, InHand(eng, "b64_oath")) == null) throw new Exception("scripted setup: no scry request (" + eng.Pending?.GetType().Name + ")");
        return eng;
    }
}
