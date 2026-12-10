using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.35 (ruling deb93ed-card-pool): (1) a triggered ability attaches its own source to a chosen target ("When this
/// Equipment enters, attach it to target creature you control": Embercleave, Maul of the Skyclaves, Mithril Coat) — manifest
/// `triggerTarget.implementsAlso`, CR 301.5b-c, 603.3d, 608.2b, 701.3a-c; (2) a spell gives target creature a keyword or +N/+M until
/// end of turn (Withstand Death, Giant Growth) — spellTriples {grantKeyword, targetCreature} and {pump, targetCreature}, 611.2c,
/// 613.4c, 514.2. Every scenario ends with ValidateState and replay-from-log equality (CostModifierTests.Finish).</summary>
public static class AttachToTargetTests
{
    private const string CreatureYouControl = "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    private const string LegendaryYouControl = "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"types\":[\"Creature\"],\"supertypes\":[\"Legendary\"]}";
    private const string EquipKw = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{3}\"}]}";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string SacGain = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}";
    private static string EnterAttach(string to) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":" + to + "}]}";
    internal static string Equipment(string id, string to, bool creature = false)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"" + (creature ? ",\"Creature\"],\"power\":1,\"toughness\":1" : "]")
           + ",\"subtypes\":[\"Equipment\"],\"abilities\":[" + EnterAttach(to) + "," + EquipKw + "]}";
    private static string Creature(string id, string extra = "", bool legendary = false, string keywords = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\"," + (legendary ? "\"supertypes\":[\"Legendary\"]," : "")
           + "\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2" + (keywords != "" ? ",\"keywords\":[" + keywords + "]" : "")
           + (extra != "" ? ",\"abilities\":[" + extra + "]" : "") + "}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static string Spell(string id, string effect)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + effect + "]}}";
    internal static readonly string Maul = Equipment("at_maul", CreatureYouControl);
    internal static readonly string Coat = Equipment("at_coat", LegendaryYouControl);
    private static readonly string Walker = Equipment("at_walker", CreatureYouControl, creature: true);
    private static readonly string Bear = Creature("at_bear"), Legend = Creature("at_legend", legendary: true), SacBear = Creature("at_sacbear", SacGain);
    private static readonly string HexBear = Creature("at_hexbear", keywords: "\"hexproof\"");
    internal static readonly string Withstand = Spell("at_withstand", "{\"node\":\"grantKeyword\",\"keywords\":[\"indestructible\"],\"duration\":\"untilEndOfTurn\",\"target\":" + TargetCreature + "}");
    internal static readonly string Growth = Spell("at_growth", "{\"node\":\"pump\",\"power\":3,\"toughness\":3,\"duration\":\"untilEndOfTurn\",\"target\":" + TargetCreature + "}");
    private static readonly string Kill = Spell("at_kill", "{\"node\":\"destroy\",\"target\":" + TargetCreature + "}");
    private static readonly string[] All = { Maul, Coat, Walker, Bear, Legend, SacBear, HexBear, Withstand, Growth, Kill };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.24\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[] later, params string[] spells)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, later.Select(l => (0, l)).ToArray(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static int? Host(GameEngine eng, int id) => EffectHooks.HostOf(eng.State.Objects[id], eng.State)?.Id;
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }

    /// <summary>Embercleave's shape. No creature: the trigger is removed as it is put on the stack (603.3d), the Equipment stays
    /// unattached. One creature: it is attached without a question (a forced choice). Two creatures: the controller is asked (both are
    /// the options) and the Equipment moves onto the chosen one (701.3a, an AttachedEvent caused by the trigger).</summary>
    [MtgTest]
    public static void Test_AT_Enters_NoneOneTwo()
    {
        // None: removed as it is put on the stack (603.3d), logged; the Equipment stays unattached.
        var eng = Setup(9501, Array.Empty<(int, string[])>(), new[] { "at_maul" });
        CostModifierTests.FetchOnto(eng, 0, new[] { "at_maul" });
        Assert.True(eng.Log.OfType<TriggerDroppedEvent>().Any(d => d.Reason.Contains("603.3d")), "no creature: removed (603.3d), logged");
        Assert.Equal(-1, Host(eng, One(eng, "at_maul")) ?? -1, "unattached");
        CostModifierTests.Finish(eng);
        // One: attached without a question (a forced choice).
        eng = Setup(9502, new[] { (0, new[] { "at_bear" }) }, new[] { "at_maul" });
        int bear = One(eng, "at_bear");
        int mark = eng.Log.Count;
        CostModifierTests.FetchOnto(eng, 0, new[] { "at_maul" });
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is AbilityTargetsRequest), "one legal target: not asked");
        Assert.Equal(bear, Host(eng, One(eng, "at_maul")) ?? -1, "attached to the only creature");
        CostModifierTests.Finish(eng);
        // Two: asked (both offered), attached to the chosen one by the trigger.
        eng = Setup(9503, new[] { (0, new[] { "at_bear", "at_legend" }) }, new[] { "at_maul" });
        bear = One(eng, "at_bear"); int legend = One(eng, "at_legend");
        mark = eng.Log.Count;
        CostModifierTests.FetchOnto(eng, 0, new[] { "at_maul" });
        int m = One(eng, "at_maul");
        var asked = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Select(d => d.Request).OfType<AbilityTargetsRequest>().Single();
        Assert.Equal(string.Join(",", new[] { bear, legend }.OrderBy(x => x)), string.Join(",", asked.Options.Select(o => o.Id).OrderBy(x => x)), "two legal targets offered");
        var placed = eng.Log.OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "at_maul");
        Assert.Equal(placed.Targets.Single().Id, Host(eng, m) ?? -1, "attached to the chosen creature (the target on the stack item)");
        Assert.True(eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == m && a.CauseStackId == placed.StackId), "attached by the trigger (701.3a)");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Mithril Coat's shape: "target legendary creature you control". With a Bear and a legendary creature out, only the
    /// legendary one is legal, so nothing is asked. Ablation IgnoreSupertypes (both legal: a question is asked) fails it.</summary>
    [MtgTest]
    public static void Test_AT_Legendary_OnlyLegendIsLegal()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9507, new[] { (0, new[] { "at_bear", "at_legend" }) }, new[] { "at_coat" });
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.IgnoreSupertypes;
            try
            {
                int legend = One(eng, "at_legend");
                int mark = eng.Log.Count;
                CostModifierTests.FetchOnto(eng, 0, new[] { "at_coat" });
                Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is AbilityTargetsRequest), "one legal target: not asked");
                Assert.Equal(legend, Host(eng, One(eng, "at_coat")) ?? -1, "attached to the legendary creature");
                if (!ablate) CostModifierTests.Finish(eng);
            }
            finally { eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.None; }
        }
        Run(false);
        Fails(() => Run(true), "ablation IgnoreSupertypes");
    }

    /// <summary>608.2b (Wizards ruling, Maul of the Skyclaves 2020-09-25: "If the target creature becomes an illegal target, the
    /// Equipment remains on the battlefield unattached"): the only creature is sacrificed with the trigger on the stack; the trigger
    /// does nothing. Ablation NoResolutionRecheck (the resolution then finds no creature to attach to) still leaves it unattached, so the
    /// logged outcome is the evidence: Fizzle, not AbilityEffects.</summary>
    [MtgTest]
    public static void Test_AT_TargetLeft_EquipmentStaysUnattached()
    {
        void Run(bool ablate)
        {
            var eng = Setup(9508, new[] { (0, new[] { "at_sacbear" }) }, new[] { "at_maul" });
            if (ablate) eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.NoResolutionRecheck;
            try
            {
                int bear = One(eng, "at_sacbear");
                int mark = eng.Log.Count;
                FetchStoppingAtTrigger(eng, "at_maul");
                ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, bear, 0, null), "sacrifice the target in response");
                TestHelpers.ResolveAll(eng);
                int maul = One(eng, "at_maul");
                Assert.Equal(-1, Host(eng, maul) ?? -1, "the Equipment stays on the battlefield unattached");
                var trig = eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "at_maul");
                var res = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Single(r => r.StackId == trig.StackId);
                Assert.Equal(SpellOutcome.Fizzle, res.Outcome, "608.2b: its only target is illegal, it does nothing");
                if (!ablate) CostModifierTests.Finish(eng);
            }
            finally { eng.TestTriggerTargetAblation = GameEngine.TriggerTargetAblation.None; }
        }
        Run(false);
        Fails(() => Run(true), "ablation NoResolutionRecheck");
    }

    /// <summary>301.5c: an Equipment that is also a creature can't equip a creature, and an Equipment can't equip itself. Alone, its
    /// own trigger's only legal target is itself (a creature you control); on resolution it doesn't move (701.3b).</summary>
    [MtgTest]
    public static void Test_AT_CreatureEquipment_DoesNotMove()
    {
        var eng = Setup(9504, Array.Empty<(int, string[])>(), new[] { "at_walker" });
        CostModifierTests.FetchOnto(eng, 0, new[] { "at_walker" });
        int w = One(eng, "at_walker");
        var placed = eng.Log.OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "at_walker");
        Assert.Equal(w, placed.Targets.Single().Id, "its only legal target is itself");
        Assert.Equal(-1, Host(eng, w) ?? -1, "301.5c: it doesn't move");
        Assert.False(eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == w), "no attach event");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Withstand Death's shape: target creature gains indestructible until end of turn (layer 6, 611.2c): a destroy spell then
    /// does nothing to it, and the keyword is gone after the cleanup step (514.2). A hexproof creature an opponent controls is not
    /// offered (702.11b).</summary>
    [MtgTest]
    public static void Test_AT_Withstand_IndestructibleUntilEndOfTurn()
    {
        var eng = Setup(9505, new[] { (0, new[] { "at_bear" }), (1, new[] { "at_hexbear" }) }, Array.Empty<string>(), "at_withstand", "at_kill");
        int bear = One(eng, "at_bear"), hex = One(eng, "at_hexbear", 1);
        TestHelpers.DrawUntilHas(eng, 0, "at_withstand"); TestHelpers.DrawUntilHas(eng, 0, "at_kill");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        LeaveForced.CastAt(eng, 0, "at_withstand", bear, TargetType.Permanent, stopAtTargets: true);
        var tr = (TargetSelectionRequest)eng.Pending!;
        Assert.True(tr.Options.Any(o => o.Id == bear), "your creature is offered");
        Assert.False(tr.Options.Any(o => o.Id == hex), "702.11b: the opponent's hexproof creature is not offered");
        LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
        if (eng.Pending is ManaPaymentRequest mp) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[bear], "indestructible", eng.State, eng.Cards), "the target gained indestructible");
        LeaveForced.CastAt(eng, 0, "at_kill", bear, TargetType.Permanent);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Objects[bear].Zone == Zone.Battlefield, "indestructible: the destroy does nothing (702.12b)");
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > t0);
        Assert.False(EffectHooks.HasKeyword(eng.State.Objects[bear], "indestructible", eng.State, eng.Cards), "514.2: gone after the cleanup step");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Giant Growth's shape: +3/+3 until end of turn (layer 7c, 613.4c), gone after the cleanup step. Then the target is
    /// sacrificed in response to a second one: the spell doesn't resolve (608.2b, Fizzle) and goes to the graveyard.</summary>
    [MtgTest]
    public static void Test_AT_Growth_PumpUntilEndOfTurn_AndFizzle()
    {
        var eng = Setup(9506, new[] { (0, new[] { "at_sacbear" }) }, Array.Empty<string>(), "at_growth");
        int bear = One(eng, "at_sacbear");
        TestHelpers.DrawUntilHas(eng, 0, "at_growth", 2);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        LeaveForced.CastAt(eng, 0, "at_growth", bear, TargetType.Permanent);
        TestHelpers.ResolveAll(eng);
        var o = eng.State.Objects[bear];
        Assert.Equal(5, EffectHooks.FullPower(o, eng.State, eng.Cards), "2 + 3 power");
        Assert.Equal(5, EffectHooks.FullToughness(o, eng.State, eng.Cards), "2 + 3 toughness");
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > t0);
        Assert.Equal(2, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, eng.Cards), "514.2: gone after the cleanup step");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int mark = eng.Log.Count;
        LeaveForced.CastAt(eng, 0, "at_growth", bear, TargetType.Permanent);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, bear, 0, null), "sacrifice the target in response");
        TestHelpers.ResolveAll(eng);
        var cast = eng.Log.Skip(mark).OfType<SpellCastEvent>().First(e => e.DefinitionId == "at_growth");
        Assert.Equal(SpellOutcome.Fizzle, eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Single(r => r.StackId == cast.StackId).Outcome, "608.2b: no legal target, no resolution");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Loader, checker, oracle and describe: both new shapes load at v0.24 (manifest `triggerTarget.implementsAlso`, the two
    /// spellTriples rows); the reference oracle (reading only the manifest) agrees; the published checker passes them; named rejections
    /// for what is still not implemented.</summary>
    [MtgTest]
    public static void Test_AT_Loader_OracleCheckerDescribe()
    {
        foreach (var c in All)
        {
            var id = System.Text.Json.JsonDocument.Parse(c).RootElement.GetProperty("id").GetString();
            CostModifierTests.OracleAgrees(c, "0.24", DslLoader.LoadFromJson(Doc(c)).All.First(d => d.Id == id));
        }
        var t = DslLoader.LoadFromJson(Doc(Maul)).All.First().Triggers!.Single();
        Assert.Equal(CardEffect.AttachSourceTo, t.Effect); Assert.True(t.TargetSpec != null, "the target selector rides the trigger");
        string T(string attachment, string to) => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"triggered\","
            + "\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attach\",\"attachment\":" + attachment + ",\"to\":" + to + "}]}]}";
        void Rej(string card, string cause, string part) => CostModifierTests.Rejected(card, cause, part, "0.24");
        // Still not implemented, by name: an opponent's creature, "attach this to it" with no chosen target, both slots chosen.
        Rej(T("{\"self\":true}", "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"opponent\",\"types\":[\"Creature\"]}"), RejectionCauses.Unimplemented, "has no engine shape yet");
        Rej(T("{\"self\":true}", "{\"self\":true}"), RejectionCauses.Unimplemented, "without a chosen target");
        var sels = new[] { CreatureYouControl, LegendaryYouControl, "{\"self\":true}", "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\"}",
            "{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]}", "{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}" };
        foreach (var v in new[] { "0.20", "0.21", "0.24" })
            foreach (var a in new[] { "{\"self\":true}", "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"]}" })
                foreach (var s in sels)
                    CostModifierTests.OracleAgrees(T(a, s), v, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + T(a, s) + "]}").All.First(x => x.Id == "t"));
        // A spell pump with a computed amount is not implemented (named).
        var comp = Spell("at_comp", "{\"node\":\"pump\",\"power\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},\"toughness\":0,\"duration\":\"untilEndOfTurn\",\"target\":" + TargetCreature + "}");
        Assert.False(DslLoader.LoadFromJson(Doc(comp)).All.First().Supported, "spell pump with a computed amount: not implemented");
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(Maul, Coat, Withstand, Growth)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        Assert.Contains(Describe.Card(DslLoader.LoadFromJson(Doc(Coat)).All.First()), "attach it to target legendary creature you control");
    }

    /// <summary>Test seam for the "target left" scenario: fetch <paramref name="def"/> and stop with its enter trigger on the stack and
    /// player 0 holding priority (FetchOnto resolves everything).</summary>
    private static void FetchStoppingAtTrigger(GameEngine eng, string def)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.DrawUntilHas(eng, 0, "c_fetch");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.AutoAnswerSearch = false;
        try
        {
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "c_fetch"));
            var q = (SearchLibraryRequest)LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest).Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ImmutableArray.Create(q.Eligible.First(id => eng.State.Objects[id].DefinitionId == def)))));
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        LeaveForced.Until(eng, e => e.State.Stack.Any(s => s.DefinitionId == def) && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
    }
}
