using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>E5a (0.3.44, D79, O-26 closed; walkthrough 2026-12-18-batch5a): the step loop for draws, life changes and moves that are
/// not entries (616.1, 616.1e, 616.1f, 616.2). Each 616.1 pair is run in both orders; every scenario ends with ValidateState and
/// replay-from-log equality. Permanents are placed in the order given, so their timestamps follow it.</summary>
public static class E5aOrderTests
{
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Creature(string id, int p, int t, string abilities)
        => Card(id, "{1}", "\"Creature\"", "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]");
    private static string Repl(string ev, string scope, string node, string insteadParams = "", string replacesParams = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope + "\"" + replacesParams
            + "},\"instead\":{\"node\":\"" + node + "\"" + insteadParams + "},\"duration\":\"indefinite\"}";
    private const string Soldier = ",\"amount\":1,\"token\":{\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"]}";

    // draws (Thought Reflection's "draw two instead", a Hullbreacher-shape token instead, a skip)
    internal static readonly string DrawTwo = Creature("e5a_drawtwo", 1, 1, Repl("draw", "you", "draw", ",\"amount\":2"));
    internal static readonly string DrawToken = Creature("e5a_drawtoken", 1, 1, Repl("draw", "you", "createToken", Soldier));
    internal static readonly string DrawSkip = Creature("e5a_drawskip", 1, 1, Repl("draw", "you", "skip"));
    internal static readonly string Drawer = Creature("e5a_drawer", 1, 1, BCards.Act(BCards.Tap, BCards.Draw(1)));
    // life
    internal static readonly string GainDouble = Creature("e5a_gaindouble", 1, 1, Repl("lifeGain", "you", "gainLife", ",\"mode\":\"double\""));
    internal static readonly string GainSkip = Creature("e5a_gainskip", 1, 1, Repl("lifeGain", "you", "skip"));
    internal static readonly string Gainer = Creature("e5a_gainer", 1, 1, BCards.Act(BCards.Tap, BCards.Gain(3)));
    // moves (a creature dying to a pinger)
    internal static readonly string DiesExile = Creature("e5a_diesexile", 1, 1, Repl("dies", "each", "moveZone", ",\"destination\":\"exile\""));
    internal static readonly string DiesHand = Creature("e5a_dieshand", 1, 1, Repl("dies", "each", "moveZone", ",\"destination\":\"hand\""));
    internal static readonly string ExileBottom = Creature("e5a_exilebottom", 1, 1,
        Repl("zoneChange", "each", "moveZone", ",\"destination\":\"librarybottom\"", ",\"fromZone\":\"battlefield\",\"toZone\":\"exile\""));
    internal static readonly string ExileTop = Creature("e5a_exiletop", 1, 1,
        Repl("zoneChange", "each", "moveZone", ",\"destination\":\"librarytop\"", ",\"fromZone\":\"battlefield\",\"toZone\":\"exile\""));
    internal static readonly string Victim = Card("e5a_victim", "{1}", "\"Creature\"", "\"power\":1,\"toughness\":1,\"abilities\":[]");
    internal static readonly string[] All = { DrawTwo, DrawToken, DrawSkip, Drawer, GainDouble, GainSkip, Gainer, DiesExile, DiesHand, ExileBottom, ExileTop, Victim };

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = Batch4DamageTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, params (int P, string[] Perms)[] boards)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, Array.Empty<(int, string)>());
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);
    private static int Entry(GameEngine eng, string defId)
        => eng.State.ReplacementEffects.First(e => eng.State.Objects.TryGetValue(e.SourceObjectId, out var o) && o.DefinitionId == defId).Id;
    private static int Asks(GameEngine eng, int from)
        => eng.Log.Skip(from).OfType<DecisionLoggedEvent>().Count(d => d.Request is ReplacementOrderRequest);
    private static Func<ReplacementOrderRequest, ImmutableArray<int>> FirstOf(int id)
        => rq => rq.CandidateReplacementIds.OrderBy(i => i == id ? 0 : 1).ToImmutableArray();

    /// <summary>Seat 0 activates `src`'s first ability (with `target`, if any) and resolves, answering 616.1 orders with `order`.</summary>
    private static void Use(GameEngine eng, int src, int? target, Func<ReplacementOrderRequest, ImmutableArray<int>> order)
    {
        var keep = TestHelpers.ReplacementOrderPicker;
        TestHelpers.ReplacementOrderPicker = order;
        try
        {
            var r = target is int t ? ActivatedAbilityTests.Act(eng, 0, src, 0, t) : ActivatedAbilityTests.Act(eng, 0, src, 0);
            Assert.True(r.Ok, "activates: " + r.Rejection);
            TestHelpers.ResolveAll(eng);
            // a death's order is asked by the state-based actions after the stack empties
            for (int guard = 0; guard < 8 && eng.Pending is ReplacementOrderRequest; guard++) TestHelpers.AutoHandleNonPriority(eng);
            TestHelpers.ResolveAll(eng);
        }
        finally { TestHelpers.ReplacementOrderPicker = keep; }
    }
    private static int Tokens(GameEngine eng) => eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken);
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    private static void Ablated(ReplacementEngine.StepAblation a, Action body)
    {
        ReplacementEngine.TestStepAblation = a;
        try { body(); } finally { ReplacementEngine.TestStepAblation = 0; }
    }

    // ---------------------------------------------------------------- draws

    /// <summary>"Create a token instead" and "draw two instead" on one draw: the drawing player orders them (616.1). Token first:
    /// one token, no card. Draw-two first: two draws, each replaced by a token (614.5: draw-two never again), two tokens.</summary>
    [MtgTest]
    public static void Test_E5a_Draw_TokenInstead_vs_DrawTwo_BothOrders()
    {
        foreach (bool tokenFirst in new[] { true, false })
        {
            var eng = Setup(51001, (0, new[] { "e5a_drawer", "e5a_drawtwo", "e5a_drawtoken" }));
            int two = Entry(eng, "e5a_drawtwo"), tok = Entry(eng, "e5a_drawtoken");
            int hand = eng.State.Players[0].Hand.Length, tokens = Tokens(eng), mark = eng.Log.Count;
            Use(eng, One(eng, "e5a_drawer", 0), null, FirstOf(tokenFirst ? tok : two));
            Assert.Equal(1, Asks(eng, mark), "the drawing player is asked once (616.1)");
            Assert.Equal(tokenFirst ? 1 : 2, Tokens(eng) - tokens, tokenFirst ? "token first: one token" : "draw two first: two tokens");
            Assert.Equal(hand, eng.State.Players[0].Hand.Length, "no card drawn either way");
            Batch4DamageTests.Done(eng);
        }
    }

    /// <summary>INT-46 (Thought Reflection and Island Sanctuary rulings; 614.5, 616.1): "skip that draw" and "draw two instead" on one
    /// draw. The drawing player orders them; skip first drops the draw; draw-two first makes two draws and the skip applies to each
    /// of them. 0 cards either way.</summary>
    [MtgTest]
    public static void Test_E5a_Draw_Skip_vs_DrawTwo_BothOrders_ZeroCards()
    {
        foreach (bool skipFirst in new[] { true, false })
        {
            var eng = Setup(51002, (0, new[] { "e5a_drawer", "e5a_drawtwo", "e5a_drawskip" }));
            int two = Entry(eng, "e5a_drawtwo"), skip = Entry(eng, "e5a_drawskip");
            int hand = eng.State.Players[0].Hand.Length, mark = eng.Log.Count;
            Use(eng, One(eng, "e5a_drawer", 0), null, FirstOf(skipFirst ? skip : two));
            Assert.Equal(1, Asks(eng, mark), "the drawing player chooses the order (616.1)");
            Assert.Equal(hand, eng.State.Players[0].Hand.Length, skipFirst ? "skip first: 0 cards" : "draw two first: both new draws skipped, 0 cards");
            var applied = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
            Assert.Equal(skipFirst ? 1 : 3, applied.Count(a => a.ReplacementId == skip || a.ReplacementId == two),
                skipFirst ? "one skip" : "draw two once, then the skip on each of the two draws");
            Batch4DamageTests.Done(eng);
        }
    }

    // ---------------------------------------------------------------- life

    /// <summary>Two "gain twice that much instead": 3 becomes 12 in either order (each applies once to the event, 614.5).</summary>
    [MtgTest]
    public static void Test_E5a_Life_Double_x_Double_FourTimes_BothOrders()
    {
        foreach (bool rev in new[] { false, true })
        {
            var eng = Setup(51003, (0, new[] { "e5a_gainer", "e5a_gaindouble", "e5a_gaindouble" }));
            int life = eng.State.Players[0].Life, mark = eng.Log.Count;
            Use(eng, One(eng, "e5a_gainer", 0), null, rq => rev ? rq.CandidateReplacementIds.Reverse().ToImmutableArray() : rq.CandidateReplacementIds);
            Assert.Equal(1, Asks(eng, mark), "asked once (616.1)");
            Assert.Equal(life + 12, eng.State.Players[0].Life, "3 doubled twice");
            Batch4DamageTests.Done(eng);
        }
    }

    /// <summary>"Gain twice that much instead" and "skip that gain": no change in either order (the doubled gain is still a gain).</summary>
    [MtgTest]
    public static void Test_E5a_Life_Double_x_Skip_NoChange_BothOrders()
    {
        foreach (bool skipFirst in new[] { true, false })
        {
            var eng = Setup(51004, (0, new[] { "e5a_gainer", "e5a_gaindouble", "e5a_gainskip" }));
            int dbl = Entry(eng, "e5a_gaindouble"), skip = Entry(eng, "e5a_gainskip");
            int life = eng.State.Players[0].Life, mark = eng.Log.Count;
            Use(eng, One(eng, "e5a_gainer", 0), null, FirstOf(skipFirst ? skip : dbl));
            Assert.Equal(1, Asks(eng, mark), "asked once (616.1)");
            Assert.Equal(life, eng.State.Players[0].Life, "no life gained either way");
            Batch4DamageTests.Done(eng);
        }
    }

    // ---------------------------------------------------------------- moves

    /// <summary>"Exile it instead" and "return it to hand instead" on one death: exile first, the hand one no longer applies (it
    /// replaces a death), so exile; hand first, hand. Ablation NoRecheck (the stale pick still applies) fails the exile order.</summary>
    [MtgTest]
    public static void Test_E5a_Move_ExileVsHand_BothOrders_Recheck()
    {
        void Run(bool exileFirst)
        {
            var eng = Setup(51015, (0, new[] { "b4_redping", "e5a_diesexile", "e5a_dieshand" }), (1, new[] { "e5a_victim" }));
            int ex = Entry(eng, "e5a_diesexile"), hd = Entry(eng, "e5a_dieshand"), victim = One(eng, "e5a_victim", 1), mark = eng.Log.Count;
            Use(eng, One(eng, "b4_redping", 0), victim, FirstOf(exileFirst ? ex : hd));
            Assert.Equal(1, Asks(eng, mark), "the owner orders them (616.1)");
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == victim);
            Assert.Equal(exileFirst ? Zone.Exile : Zone.Hand, mv.NewObject.Zone, exileFirst ? "exile first: exiled" : "hand first: returned to hand");
            Batch4DamageTests.Done(eng);
        }
        Run(true);
        Run(false);
        Ablated(ReplacementEngine.StepAblation.NoRecheck, () => Fails(() => Run(true), "ablation NoRecheck"));
    }

    /// <summary>616.2: a replacement that only applies after another one did is offered then. The exile-to-library-bottom one is
    /// older (so the one-pass order would have passed it before the death was replaced); after "exile it instead" the move is
    /// battlefield to exile and it applies: library bottom. Ablation NoReask (only the first set) fails it.</summary>
    [MtgTest]
    public static void Test_E5a_Move_NewlyApplicable_Offered_616_2()
    {
        void Run()
        {
            var eng = Setup(51006, (0, new[] { "b4_redping", "e5a_exilebottom", "e5a_diesexile" }), (1, new[] { "e5a_victim" }));
            int victim = One(eng, "e5a_victim", 1), mark = eng.Log.Count;
            Use(eng, One(eng, "b4_redping", 0), victim, rq => rq.CandidateReplacementIds);
            Assert.Equal(0, Asks(eng, mark), "one candidate at each step: nothing to order");
            var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == victim);
            Assert.Equal(Zone.Library, mv.NewObject.Zone, "exiled instead, then put on the bottom of its library instead");
            Batch4DamageTests.Done(eng);
        }
        Run();
        Ablated(ReplacementEngine.StepAblation.NoReask, () => Fails(Run, "ablation NoReask"));
    }

    /// <summary>616.2 with a new order: after "exile it instead" two exile replacements apply, so the owner is asked a second time;
    /// the second answer decides top or bottom. Ablation NoReask fails it.</summary>
    [MtgTest]
    public static void Test_E5a_Move_SecondOrder_Asked_After_Exile()
    {
        void Run(bool topFirst)
        {
            var eng = Setup(51007, (0, new[] { "b4_redping", "e5a_diesexile", "e5a_dieshand", "e5a_exilebottom", "e5a_exiletop" }), (1, new[] { "e5a_victim" }));
            int ex = Entry(eng, "e5a_diesexile"), top = Entry(eng, "e5a_exiletop"), victim = One(eng, "e5a_victim", 1);
            int lib = eng.State.Players[1].Library.Length, mark = eng.Log.Count;
            Use(eng, One(eng, "b4_redping", 0), victim, rq => rq.CandidateReplacementIds.Contains(ex) ? FirstOf(ex)(rq)
                : topFirst ? FirstOf(top)(rq) : FirstOf(rq.CandidateReplacementIds.First(i => i != top))(rq));
            Assert.Equal(2, Asks(eng, mark), "asked again over the two exile replacements (616.2)");
            var library = eng.State.Players[1].Library;
            Assert.Equal(lib + 1, library.Length, "the card went to its library");
            int at = topFirst ? 0 : library.Length - 1; // index 0 is the top (Events.cs: the engine appends to the bottom)
            Assert.Equal("e5a_victim", eng.State.Objects[library[at]].DefinitionId, topFirst ? "top first: on top" : "bottom first: on the bottom");
            Batch4DamageTests.Done(eng);
        }
        Run(true);
        Run(false);
        Ablated(ReplacementEngine.StepAblation.NoReask, () => Fails(() => Run(true), "ablation NoReask"));
    }
}
