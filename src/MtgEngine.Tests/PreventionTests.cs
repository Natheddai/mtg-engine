using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Prevention by origin and Frodo's gate (0.3.31, schema v0.24, ruling 767b7d2; walkthrough 2026-12-04-prevent-all).
/// One rule (615.1a, 615.6): a permanent's prevention applies to each damage event separately (615.10), a resolved spell's is a
/// shield counted down to 0 (615.7), "all" is the amount word of the same rule. Frodo: "During your turn, prevent all damage that
/// would be dealt to Frodo" (`turn` gate, read through the derived controller when the damage would be dealt; 615.1, I23).
/// Damage comes from "whenever you roll one or more dice, it deals N damage to itself / to you" triggers driven by the roll hook,
/// so any number of events can happen on either player's turn. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class PreventionTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Trig(string trigger, string effect) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effect + "]}";
    private static string Self(string on) => "{\"on\":\"" + on + "\",\"source\":{\"self\":true}}";
    private const string Rolls = "{\"on\":\"rollsDice\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}}";
    private static string DamageSelf(int n) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":{\"self\":true}}";
    private static string DamageYou(int n) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string GainYou(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string Creature(string id, int p, int t, string abilities, string subtypes = "\"Halfling\"")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";
    private static string Prevent(string scope, string amount, string target, string duration, string gate = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"" + scope + "\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":" + amount
           + ",\"target\":\"" + target + "\"},\"duration\":\"" + duration + "\"" + gate + "}";
    private static string TurnGate(string whose) => ",\"while\":{\"condition\":\"turn\",\"whose\":\"" + whose + "\"}";

    /// <summary>Frodo's ability: "During your turn, prevent all damage that would be dealt to Frodo."</summary>
    internal static readonly string FrodoAbility = Prevent("self", "\"all\"", "self", "asLongAs", TurnGate("you"));
    internal static readonly string Frodo = Creature("pv_frodo", 2, 3, FrodoAbility);
    /// <summary>Frodo plus "whenever you roll one or more dice, it deals 1 damage to itself" and an enrage ("whenever it is dealt
    /// damage, you gain 1 life": the "is dealt damage" consumer).</summary>
    internal static readonly string FrodoRoll = Creature("pv_frodo_roll", 2, 3,
        FrodoAbility + "," + Trig(Rolls, DamageSelf(1)) + "," + Trig(Self("isDealtDamage"), GainYou(1)));
    /// <summary>The same gate inverted: "During each opponent's turn, prevent all damage that would be dealt to it."</summary>
    internal static readonly string Nightward = Creature("pv_nightward", 1, 3,
        Prevent("self", "\"all\"", "self", "asLongAs", TurnGate("opponent")) + "," + Trig(Rolls, DamageSelf(1)));
    /// <summary>A static "If damage would be dealt to it, prevent 1 of that damage" (615.10) and a roll trigger dealing 2 to itself.</summary>
    internal static readonly string Ward = Creature("pv_ward", 1, 5, Prevent("self", "1", "self", "indefinite") + "," + Trig(Rolls, DamageSelf(2)), "\"Wall\"");
    /// <summary>"Whenever you roll one or more dice, it deals 2 damage to you."</summary>
    internal static readonly string SelfBurn = Creature("pv_selfburn", 1, 1, Trig(Rolls, DamageYou(2)), "\"Goblin\"");
    /// <summary>A resolved shield: "Prevent the next 3 damage that would be dealt to you this turn." (615.7)</summary>
    internal static readonly string Fog3 = "{\"id\":\"pv_fog3\",\"oracleId\":\"pv_fog3\",\"name\":\"pv_fog3\",\"manaCost\":\"{1}\",\"types\":[\"Instant\"],"
        + "\"abilities\":[" + Prevent("you", "3", "you", "untilEndOfTurn") + "]}";
    /// <summary>Fog: "Prevent all damage that would be dealt to you this turn." (a resolved "all": O-11's no-amount prevention).</summary>
    internal static readonly string FogAll = "{\"id\":\"pv_fogall\",\"oracleId\":\"pv_fogall\",\"name\":\"pv_fogall\",\"manaCost\":\"{1}\",\"types\":[\"Instant\"],"
        + "\"abilities\":[" + Prevent("you", "\"all\"", "you", "untilEndOfTurn") + "]}";
    /// <summary>Two preventions on one event (616.1 both orders): Frodo's "all" and a static "prevent 1", plus 2 damage to itself.</summary>
    internal static readonly string FrodoTwo = Creature("pv_frodo_two", 2, 3,
        FrodoAbility + "," + Prevent("self", "1", "self", "indefinite") + "," + Trig(Rolls, DamageSelf(2)));
    /// <summary>Frodo's "all" and a gain-life instead on the same event ("if damage would be dealt to it, you gain 2 life instead").</summary>
    internal static readonly string FrodoMend = Creature("pv_frodo_mend", 2, 3,
        FrodoAbility + ",{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"gainLife\",\"amount\":2},\"duration\":\"indefinite\"},"
        + Trig(Rolls, DamageSelf(2)));
    /// <summary>"Whenever this creature deals damage, you gain 1 life." (the "deals damage" consumer)</summary>
    internal static readonly string Biter = Creature("pv_biter", 2, 2, Trig(Self("dealsDamage"), GainYou(1)), "\"Wolf\"");
    /// <summary>"Prevent all damage that would be dealt to you." (static, player-directed; commander damage test)</summary>
    internal static readonly string Sanctuary = Creature("pv_sanctuary", 0, 4, Prevent("you", "\"all\"", "you", "indefinite"), "\"Wall\"");
    internal static readonly string[] All = { Frodo, FrodoRoll, Nightward, Ward, SelfBurn, Fog3, FogAll, FrodoTwo, FrodoMend, Biter, Sanctuary };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.24\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase); // c_thief, plateau, c_fetch
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, (int P, string Id)[]? later = null, params string[] p0Spells)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, later ?? Array.Empty<(int, string)>(), p0Spells);
    private static int One(GameEngine eng, string id, int? owner = null)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && (owner == null || eng.State.Objects[x].OwnerIndex == owner));
    private static ReplacementEntry EntryOf(GameEngine eng, int src, bool preventAll)
        => eng.State.ReplacementEffects.First(e => e.SourceObjectId == src && e.PreventAll == preventAll);
    /// <summary>Main phase of player p's next turn with priority and an empty stack.</summary>
    private static void TurnOf(GameEngine eng, int p)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, p, true) && e.State.TurnNumber > t0);
    }
    private static List<DamageDealtEvent> Hits(GameEngine eng, int from, int obj)
        => eng.Log.Skip(from).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == obj).ToList();
    private static void Roll(GameEngine eng, int p = 0) { eng.TestRollDice(p, 6); TestHelpers.ResolveAll(eng); }
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    private static void Ablated(ReplacementEngine.PreventAblation a, Action body)
    {
        ReplacementEngine.TestPreventAblation = a;
        try { body(); } finally { ReplacementEngine.TestPreventAblation = ReplacementEngine.PreventAblation.None; }
    }

    // ---------------------------------------------------------------- the loader and the contract
    [MtgTest]
    public static void Test_PV_Loader_AllAndTurnGate_VersionedAndNamed()
    {
        var f = DslLoader.LoadFromJson(Doc(Frodo)).All.Single();
        var r = f.Replacements!.Single();
        Assert.True(r.PreventAll && r.InsteadAmount == 0 && r.WhileTurn == "you" && r.Duration == "asLongAs", "Frodo: all, gate turn/you");
        Assert.Contains(Describe.Card(f), "prevent all");
        // I13: a v0.23 file keeps its verdict (rejected, Unimplemented: the body passes the v0.6 checker and the loader refuses it).
        void Rej(string card, string part, string ver = "0.24") => CostModifierTests.Rejected(card, RejectionCauses.Unimplemented, part, ver);
        Rej(Creature("t", 2, 3, FrodoAbility), "needs schemaVersion 0.24", "0.23");
        Rej(Creature("t", 1, 1, Prevent("self", "\"all\"", "self", "indefinite")), "amount 'all' needs schemaVersion 0.24", "0.23");
        // Schema-invalid in v0.24 (cause unspecified by contract, so the oracle is not compared): the loader still names them.
        void RejLoader(string card, string part)
        {
            var d = CostModifierTests.Load(card, "0.24");
            Assert.False(d.Supported, "should be rejected: " + card);
            Assert.Contains(d.UnsupportedReason ?? "", part);
        }
        RejLoader(Creature("t", 1, 1, Prevent("self", "\"most\"", "self", "indefinite")), "needs integer 'amount' >= 1");
        RejLoader(Creature("t", 1, 1, Prevent("self", "1", "self", "asLongAs", ",\"while\":{\"condition\":\"turn\"}")), "needs 'whose'");
        RejLoader(Creature("t", 1, 1, Prevent("self", "1", "self", "asLongAs", ",\"while\":{\"condition\":\"turn\",\"whose\":\"you\",\"permanent\":\"x\"}")), "takes no 'permanent'");
        Rej(Creature("t", 1, 1, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"draw\",\"scope\":\"you\"},\"instead\":{\"node\":\"skip\"},\"duration\":\"asLongAs\"" + TurnGate("you") + "}"),
            "on replaces 'draw' not implemented (damage only)");
        // The manifest states it (I12).
        using var doc = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var pv = doc.RootElement.GetProperty("prevention");
        Assert.Equal("0.24", pv.GetProperty("since").GetString());
        Assert.Equal("all", pv.GetProperty("amountWords")[0].GetString());
        Assert.Equal("eachEvent", pv.GetProperty("static").GetString());
        Assert.Equal("shield", pv.GetProperty("resolved").GetString());
        Assert.True(pv.GetProperty("gateConditions").EnumerateArray().Any(e => e.GetString() == "turn"), "turn is a gate condition");
        // The published checker drives Frodo on both turns, and the 615.10 ward.
        using var cc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(Frodo, Ward, Nightward)));
        foreach (var res in cc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", res.GetProperty("outcome").GetString(), res.GetProperty("card").GetString() + ": " + res.GetProperty("reason").GetString());
    }

    // ---------------------------------------------------------------- Frodo: your turn / their turn
    /// <summary>Your turn: 1 damage would be dealt to Frodo; it is all prevented: no marked damage, no "is dealt damage" trigger, the
    /// entry stays (ten events in one turn, all prevented: never exhausted). Their turn: the gate is false, the same damage is dealt
    /// and the enrage triggers.</summary>
    [MtgTest]
    public static void Test_PV_Frodo_YourTurnPreventsAll_TheirTurnDealt()
    {
        void Run()
        {
            var eng = Setup(31101, new[] { (0, new[] { "pv_frodo_roll" }) });
            int fr = One(eng, "pv_frodo_roll");
            Assert.Equal(0, eng.State.ActivePlayer, "setup: your turn");
            int mark = eng.Log.Count, life = eng.State.Players[0].Life;
            for (int i = 0; i < 10; i++) Roll(eng);
            var hits = Hits(eng, mark, fr);
            Assert.Equal(10, hits.Count, "ten damage events");
            Assert.True(hits.All(h => h.Amount == 0), "each prevented in full (615.6: committed at 0, no damage dealt, 120.8)");
            Assert.Equal(0, eng.State.Objects[fr].Damage, "no marked damage");
            Assert.Equal(life, eng.State.Players[0].Life, "no enrage: prevented damage triggers nothing (603.2g)");
            var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
            Assert.Equal(10, apps.Count);
            Assert.True(apps.All(a => a.NewRemaining == null && a.Kind == "preventDamage"), "never counted");
            Assert.True(eng.State.ReplacementEffects.Any(e => e.SourceObjectId == fr), "never exhausted");
            CostModifierTests.Finish(eng);
            // Their turn: the gate is false.
            TurnOf(eng, 1);
            mark = eng.Log.Count; life = eng.State.Players[0].Life;
            Roll(eng);
            Assert.Equal(1, Hits(eng, mark, fr).Single().Amount, "their turn: dealt");
            Assert.Equal(1, eng.State.Objects[fr].Damage);
            Assert.Equal(life + 1, eng.State.Players[0].Life, "enrage triggers on dealt damage");
            Assert.False(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(), "no application on their turn");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(ReplacementEngine.PreventAblation.GateIgnoresTurn, Run), "ablation GateIgnoresTurn");
        Fails(() => Ablated(ReplacementEngine.PreventAblation.ExhaustsLikeShield, Run), "ablation ExhaustsLikeShield");
        Fails(() => Ablated(ReplacementEngine.PreventAblation.WhoseOpponent, Run), "ablation WhoseOpponent");
    }

    /// <summary>`whose: opponent` is the mirror: dealt on your turn, prevented on theirs.</summary>
    [MtgTest]
    public static void Test_PV_OpponentGate_Mirror()
    {
        var eng = Setup(31102, new[] { (0, new[] { "pv_nightward" }) });
        int nw = One(eng, "pv_nightward");
        int mark = eng.Log.Count;
        Roll(eng);
        Assert.Equal(1, Hits(eng, mark, nw).Single().Amount, "your turn: dealt");
        TurnOf(eng, 1);
        mark = eng.Log.Count;
        Roll(eng);
        Assert.Equal(0, Hits(eng, mark, nw).Single().Amount, "their turn: prevented");
        Assert.Equal(0, eng.State.Objects[nw].Damage, "the first hit's damage wore off at cleanup (514.2) and the second was prevented");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The gate reads the derived controller (I23) when the damage would be dealt: an opponent takes Frodo during your turn,
    /// so it is not its controller's turn and the damage is dealt; on the thief's turn it is prevented. Frodo leaving the battlefield
    /// retires the entry (611.3b).</summary>
    [MtgTest]
    public static void Test_PV_Frodo_ControlChange_FlipsGate_LeaveRetires()
    {
        var eng = Setup(31103, new[] { (0, new[] { "pv_frodo_roll" }) }, new[] { (1, "c_thief") });
        int fr = One(eng, "pv_frodo_roll");
        int thief = eng.State.Objects.Values.First(o => o.DefinitionId == "c_thief" && o.OwnerIndex == 1 && o.Zone == Zone.Library).Id;
        eng.TestMoveObject(thief, Zone.Battlefield);
        Assert.Equal(1, EffectHooks.DerivedController(eng.State.Objects[fr], eng.State, eng.Cards), "the opponent controls Frodo now");
        Assert.Equal(0, eng.State.ActivePlayer, "still your (the owner's) turn");
        int mark = eng.Log.Count;
        Roll(eng, 1); // the new controller rolls: Frodo's "you roll" trigger is theirs
        Assert.Equal(1, Hits(eng, mark, fr).Single().Amount, "not its controller's turn: dealt");
        TurnOf(eng, 1);
        mark = eng.Log.Count;
        Roll(eng, 1);
        Assert.Equal(0, Hits(eng, mark, fr).Single().Amount, "the thief's turn: prevented");
        CostModifierTests.Finish(eng);
        int entry = eng.State.ReplacementEffects.First(e => e.SourceObjectId == fr && e.PreventAll).Id;
        eng.TestMoveObject(fr, Zone.Graveyard);
        Assert.True(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == entry), "leaving retires the entry");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 615.10 vs 615.7
    /// <summary>615.10: a static "prevent 1 of that damage" prevents 1 in each of three events in one turn (2 each: 1 dealt each, 3
    /// marked, the 1/5 lives). Ablation StaticCountsDown (the pre-0.3.31 shield behaviour): the first event uses it up and the
    /// creature takes 1 + 2 + 2 = 5 and dies.</summary>
    [MtgTest]
    public static void Test_PV_Static_PreventOne_EachOfThreeEvents()
    {
        void Run()
        {
            var eng = Setup(31104, new[] { (0, new[] { "pv_ward" }) });
            int w = One(eng, "pv_ward");
            int entry = EntryOf(eng, w, false).Id;
            int mark = eng.Log.Count;
            for (int i = 0; i < 3; i++) Roll(eng);
            var hits = Hits(eng, mark, w);
            Assert.Equal(3, hits.Count);
            Assert.True(hits.All(h => h.Amount == 1), "1 of each 2 prevented (615.10)");
            Assert.True(eng.State.Battlefield.Contains(w), "it lives");
            Assert.Equal(3, eng.State.Objects[w].Damage);
            Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().All(a => a.ReplacementId == entry && a.NewRemaining == null), "never counted");
            Assert.Equal(1, eng.State.ReplacementEffects.First(e => e.Id == entry).ShieldRemaining, "the stored amount is untouched");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(ReplacementEngine.PreventAblation.StaticCountsDown, Run), "ablation StaticCountsDown");
    }

    /// <summary>615.7: "prevent the next 3 damage that would be dealt to you this turn" (cast and resolved) still counts down: 2 (1
    /// left), then 1 of 2 (exhausted, retired), then 2 dealt. A resolved "all" (Fog) prevents every event that turn, uncounted, and
    /// expires at cleanup.</summary>
    [MtgTest]
    public static void Test_PV_Resolved_Shield_CountsDown_FogAllDoesNot()
    {
        var eng = Setup(31105, new[] { (0, new[] { "pv_selfburn" }) }, null, "pv_fog3", "pv_fogall");
        foreach (var sp in new[] { "pv_fog3", "pv_fogall" })
            eng.TestMoveObject(eng.State.Objects.Values.First(o => o.DefinitionId == sp && o.OwnerIndex == 0 && o.Zone == Zone.Library).Id, Zone.Hand);
        Assert.True(LeaveForced.PriorityFor(eng, 0, true), "your main phase");
        Cast(eng, "pv_fog3");
        var shield = eng.State.ReplacementEffects.Single(e => e.SourceDefId == "pv_fog3");
        Assert.True(shield.ControllerIndex == 0 && !shield.PreventAll && shield.ShieldRemaining == 3, "a resolved shield");
        int life = eng.State.Players[0].Life;
        int[] dealt = new int[3];
        for (int i = 0; i < 3; i++)
        {
            int mark = eng.Log.Count;
            Roll(eng);
            dealt[i] = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Single(d => d.RecipientPlayerIndex == 0).Amount;
        }
        Assert.True(dealt.SequenceEqual(new[] { 0, 1, 2 }), "0, 1, 2 dealt: " + string.Join(",", dealt));
        Assert.Equal(life - 3, eng.State.Players[0].Life);
        Assert.True(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == shield.Id && e.Reason == "shield exhausted"), "exhausted and retired (615.7)");
        CostModifierTests.Finish(eng);
        // Fog: all, this turn.
        TurnOf(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        Cast(eng, "pv_fogall");
        var fog = eng.State.ReplacementEffects.Single(e => e.SourceDefId == "pv_fogall");
        Assert.True(fog.PreventAll && fog.ControllerIndex == 0, "a resolved all");
        life = eng.State.Players[0].Life;
        int m2 = eng.Log.Count;
        for (int i = 0; i < 3; i++) Roll(eng);
        Assert.True(eng.Log.Skip(m2).OfType<DamageDealtEvent>().Where(d => d.RecipientPlayerIndex == 0).All(d => d.Amount == 0), "all prevented");
        Assert.Equal(life, eng.State.Players[0].Life);
        Assert.False(eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == fog.Id), "never exhausted");
        TurnOf(eng, 1);
        Assert.True(eng.Log.OfType<ReplacementExpiredEvent>().Any(e => e.EffectId == fog.Id), "expires at cleanup");
        CostModifierTests.Finish(eng);
    }

    private static void Cast(GameEngine eng, string def)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        int hid = TestHelpers.HandCardOf(eng, 0, def);
        Assert.True(hid >= 0, "in hand: " + def);
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)));
        if (eng.Pending is ManaPaymentRequest mr) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
    }

    // ---------------------------------------------------------------- 616.1: both orders
    /// <summary>Frodo's "all" and a static "prevent 1" on one 2-damage event: the affected object's controller orders them (616.1).
    /// [all, 1]: all takes both, the "prevent 1" sees 0 (no application); [1, all]: 1 then 1. Same result (0 dealt), different
    /// attribution. Frodo's "all" and a gain-life instead: [all, gain]: prevented, no life; [gain, all]: you gain 2, the damage is
    /// replaced and "all" never runs.</summary>
    [MtgTest]
    public static void Test_PV_BothOrders_TwoPreventions_AndGainLifeInstead()
    {
        (List<ReplacementAppliedEvent> Apps, int Dealt, int Gained) Once(string def, bool allFirst)
        {
            var eng = Setup(31106, new[] { (0, new[] { def }) });
            int fr = One(eng, def);
            int all = EntryOf(eng, fr, true).Id;
            int other = eng.State.ReplacementEffects.First(e => e.SourceObjectId == fr && !e.PreventAll).Id;
            int mark = eng.Log.Count, life = eng.State.Players[0].Life;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                eng.TestRollDice(0, 6);
                for (int i = 0; i < 200 && eng.Pending is not ReplacementOrderRequest; i++)
                {
                    if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
                    else TestHelpers.AutoHandleNonPriority(eng);
                }
                var req = (ReplacementOrderRequest)eng.Pending!;
                Assert.Equal(0, req.PlayerIndex, "the affected object's controller orders");
                Assert.True(req.CandidateReplacementIds.OrderBy(x => x).SequenceEqual(new[] { all, other }.OrderBy(x => x)), "both are candidates");
                LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, allFirst ? ImmutableArray.Create(all, other) : ImmutableArray.Create(other, all))));
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            TestHelpers.ResolveAll(eng);
            CostModifierTests.Finish(eng);
            int dealt = Hits(eng, mark, fr).Sum(h => h.Amount);
            return (eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList(), dealt, eng.State.Players[0].Life - life);
        }
        var a = Once("pv_frodo_two", true);
        Assert.True(a.Dealt == 0 && a.Apps.Count == 1 && a.Apps[0].Kind == "preventDamage", "[all, 1]: one application (all)");
        var b = Once("pv_frodo_two", false);
        Assert.True(b.Dealt == 0 && b.Apps.Count == 2, "[1, all]: two applications");
        var c = Once("pv_frodo_mend", true);
        Assert.True(c.Dealt == 0 && c.Gained == 0 && c.Apps.Count == 1 && c.Apps[0].Kind == "preventDamage", "[all, gain]: prevented, no life");
        var d = Once("pv_frodo_mend", false);
        Assert.True(d.Gained == 2 && d.Apps.Count == 1 && d.Apps[0].Kind == "gainLife", "[gain, all]: 2 life instead, all never runs");
    }

    // ---------------------------------------------------------------- zero-amount consumers (120.8, 615.6)
    /// <summary>Ruling 767b7d2 change 4 (scenario 3) and change 5. Frodo attacks on your turn and a creature blocks it: the blocker's
    /// damage to Frodo is prevented, so a lifelink blocker's controller gains no life (702.15b), a deathtouch blocker destroys nothing
    /// (702.2b, 704.5h), a "deals damage" trigger does not trigger, and nothing is marked. The same board on the opponent's turn
    /// (that creature attacks, Frodo blocks): the gate is false, the damage is dealt and each consumer sees it.</summary>
    [MtgTest]
    public static void Test_PV_ZeroAmount_Lifelink_Deathtouch_DealsDamage_BothTurns()
    {
        foreach (var blocker in new[] { "soul_warden", "venom_snake", "pv_biter" })
        { try { OneBlocker(blocker); } catch (Exception ex) { throw new Exception(blocker + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("PreventionTests"))?.Trim(), ex); } }
    }
    private static void OneBlocker(string blocker)
    {
        {
            var eng = Setup(31107, new[] { (0, new[] { "pv_frodo" }), (1, new[] { blocker, blocker }) });
            int fr = One(eng, "pv_frodo");
            var bl = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == blocker).ToArray();
            // Your turn: Frodo attacks, the first copy blocks.
            int mark = eng.Log.Count, oppLife = eng.State.Players[1].Life;
            var dar = TestHelpers.PassToDeclare(eng, 0);
            LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(fr, 1)))));
            TestHelpers.FinishCombat(eng, _ => ImmutableArray.Create(new BlockAssignment(bl[0], fr)));
            TestHelpers.ResolveAll(eng);
            var toFrodo = Hits(eng, mark, fr).Single(h => h.IsCombat);
            Assert.Equal(0, toFrodo.Amount, blocker + ": prevented on your turn");
            Assert.Equal(0, toFrodo.LifeGained, blocker + ": no lifelink on a prevented event");
            Assert.True(eng.State.Battlefield.Contains(fr), blocker + ": Frodo survives (no deathtouch kill)");
            Assert.True(eng.State.Objects[fr].Damage == 0 && !eng.State.Objects[fr].DeathtouchDamage, blocker + ": nothing marked");
            Assert.Equal(oppLife, eng.State.Players[1].Life, blocker + ": no life for the blocker's controller");
            Assert.False(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(t => t.DefinitionId == "pv_biter"), blocker + ": no 'deals damage' trigger");
            CostModifierTests.Finish(eng);
            // Their turn: the second copy attacks, Frodo blocks (after your next untap step: Frodo attacked, so it is tapped until then).
            TurnOf(eng, 0);
            TurnOf(eng, 1);
            mark = eng.Log.Count; oppLife = eng.State.Players[1].Life;
            var dar1 = TestHelpers.PassToDeclare(eng, 1);
            LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar1.RequestId, 1, ImmutableArray.Create(new AttackAssignment(bl[1], 0)))));
            TestHelpers.FinishCombat(eng, _ => ImmutableArray.Create(new BlockAssignment(fr, bl[1])));
            TestHelpers.ResolveAll(eng);
            var dealt = Hits(eng, mark, fr).Single(h => h.IsCombat);
            Assert.True(dealt.Amount > 0, blocker + ": dealt on their turn");
            switch (blocker)
            {
                case "soul_warden": Assert.Equal(oppLife + 2, eng.State.Players[1].Life, "lifelink gains 2 on their turn"); Assert.Equal(2, eng.State.Objects[fr].Damage); break;
                case "venom_snake": Assert.False(eng.State.Battlefield.Contains(fr), "deathtouch destroys Frodo on their turn (704.5h)"); break;
                case "pv_biter": Assert.True(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(t => t.DefinitionId == "pv_biter"), "the 'deals damage' trigger"); break;
            }
            CostModifierTests.Finish(eng);
        }
    }
}
