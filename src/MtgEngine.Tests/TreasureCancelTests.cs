using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.40 (ruling d4d8d32-treasure-cancel, review 0848ff3, D75): a mana ability that taps and/or sacrifices its source
/// (a Treasure) is planned and picked while paying (601.2g, 605.3a), sacrificing sources last; a cast or activation nothing can pay
/// for is refused at its start, and a target that makes it unpayable is refused while the target prompt stays open (601.2c,
/// 734.1); every cast and activation step can be cancelled back to priority (734.1, 601.2: undo to before the announcement).
/// The playtest bug: one Plains and a Treasure could not cast Dúnedain Blade ({1}{W}). Dúnedain Blade is not compiled in the
/// vendored Frodo deck, so a test card of its shape stands in. Every scenario ends with ValidateState and replay-from-log
/// equality (CostModifierTests.Finish).</summary>
public static class TreasureCancelTests
{
    private const string You = B3ManaTests.You;
    private static string Card(string id, string name, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private const string AnyCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";

    // "Create a Treasure token." ({0}: the setup casts it without mana)
    private static readonly string Hoard = Card("tt_hoard", "Treasure Maker Test", "{0}", "\"Sorcery\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":" + You + ",\"predefined\":\"Treasure\"}]}");
    // Dúnedain Blade's cost and type: {1}{W} Equipment; equip {1}.
    private static readonly string Blade = Card("tt_blade", "Blade Test", "{1}{W}", "\"Artifact\"",
        "\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]");
    // Lightning Greaves' cost: {2} Equipment (generic only); equip {0}.
    private static readonly string Greaves = Card("tt_greaves", "Greaves Test", "{2}", "\"Artifact\"",
        "\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}]");
    private static readonly string Human = Card("tt_human", "Human Test", "{W}", "\"Creature\"", "\"subtypes\":[\"Human\"],\"power\":1,\"toughness\":3,\"abilities\":[]");
    private static readonly string Glimmer = Card("tt_glimmer", "Glimmer Test", "{W}", "\"Sorcery\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[" + BCards.Gain(1) + "]}");
    // "Boon Test deals 1 damage to target creature." ({2}{W} instant)
    private static readonly string Boon = Card("tt_boon", "Boon Test", "{2}{W}", "\"Instant\"",
        "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + BCards.Dmg(1, AnyCreature) + "]}");
    // "Spells you cast that target a creature you control cost {2} less to cast." (a target-dependent reduction, review Q2)
    private static readonly string Guide = Card("tt_guide", "Guide Test", "{0}", "\"Enchantment\"",
        "\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{2}\"},"
        + "\"affected\":{\"of\":\"spell\",\"controller\":\"you\"},\"targeting\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}]");
    // "Whenever an artifact you control leaves the battlefield, you gain 1 life."
    private static readonly string Watch = Card("tt_watch", "Leave Watch Test", "{0}", "\"Enchantment\"",
        "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"leavesBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Artifact\"],\"controller\":\"you\"}},"
        + "\"effects\":[" + BCards.Gain(1) + "]}]");
    // "{T}, Sacrifice Spark Stone Test: Add {W}." (a one-colour sacrifice source, for the sacrifice-last order)
    private static readonly string Spark = Card("tt_spark", "Spark Stone Test", "{0}", "\"Artifact\"",
        "\"abilities\":[" + BCards.Act(BCards.Tap + "," + BCards.SacSelf, BCards.AddMana("W")) + "]");

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = DeckGameTests.ScenarioDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase); // the four decks' cards
        foreach (var d in B3ManaTests.Db().All) merged[d.Id] = d;
        foreach (var d in BCards.Load()) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(Hoard, Blade, Greaves, Human, Glimmer, Boon, Guide, Watch, Spark)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static void Ok(SubmitResult r) => LeaveForced.Ok(r);
    private static PriorityActionRequest Prio(GameEngine eng) { TestHelpers.AutoHandleNonPriority(eng); return (PriorityActionRequest)eng.Pending!; }
    private static int Mine(GameEngine eng, string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == 0);
    private static int Theirs(GameEngine eng, string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == 1);
    private static int Treasure(GameEngine eng)
        => eng.State.Battlefield.Single(id => eng.State.Objects[id].ControllerIndex == 0 && eng.Cards.Get(eng.State.Objects[id].DefinitionId).Subtypes?.Contains("Treasure") == true);
    private static List<int> UntappedPlains(GameEngine eng)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "plains" && eng.State.Objects[x].ControllerIndex == 0 && !eng.State.Objects[x].Tapped)
              .OrderByDescending(x => x).ToList();
    private static AvailableAction CastOf(GameEngine eng, string def)
        => Prio(eng).Available.FirstOrDefault(a => a.Type == PriorityActionType.CastSpell && a.DefinitionId == def)
           ?? throw new Exception($"setup: no cast of {def} offered (in hand: {TestHelpers.HandCardOf(eng, 0, def) >= 0})");
    private static AvailableAction EquipOf(GameEngine eng, int blade)
        => Prio(eng).Available.FirstOrDefault(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == blade)
           ?? throw new Exception("setup: no equip offered");

    /// <summary>Player 0's permanents fetched onto the battlefield, a Treasure made (Treasure Maker Test, {0}), the hand cards
    /// drawn, then in player 0's main phase every Plains but the <paramref name="untapped"/> newest is tapped and the game moves to the
    /// postcombat main phase, so the pool is empty and exactly those Plains and the Treasure can make mana.</summary>
    private static GameEngine Board(ulong seed, int untapped, (int P, string[] Perms)[] boards, params string[] hand)
    {
        var spells = hand.Prepend("tt_hoard").Distinct().ToArray();
        var deckSpells = spells.Prepend("tt_hoard").ToArray(); // six Treasure makers: the setup needs one early
        var eng = CostModifierTests.SetupWith(Db(), "plains", 2, seed, boards, Array.Empty<(int, string)>(), deckSpells);
        // The Treasure first (tokens stay), then the hand: cleanup discards the oldest cards, so draw again until all are held.
        TestHelpers.DrawUntilHas(eng, 0, "tt_hoard");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && TestHelpers.HandCardOf(e, 0, "tt_hoard") >= 0);
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_hoard"))));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
        for (int i = 0; ; i++)
        {
            if (i > 12) throw new Exception("setup: could not hold " + string.Join(", ", hand) + $" with {untapped} Plains");
            foreach (var s in hand) TestHelpers.DrawUntilHas(eng, 0, s);
            int t0 = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
            var land = Prio(eng).Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand);
            if (land != null) Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.PlayLand, land.CardObjectId)));
            if (hand.All(s => TestHelpers.HandCardOf(eng, 0, s) >= 0) && UntappedPlains(eng).Count >= untapped) break;
        }
        Treasure(eng);
        var plains = UntappedPlains(eng);
        Assert.True(plains.Count >= untapped, $"setup: {plains.Count} untapped Plains, {untapped} wanted");
        foreach (var p in plains.Skip(untapped)) TestHelpers.TapForMana(eng, 0, p);
        LeaveForced.Until(eng, e => e.State.Step == TurnStep.Main2 && e.State.ActivePlayer == 0 && e.State.Stack.IsEmpty
            && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: the pool is empty");
        Assert.Equal(untapped, UntappedPlains(eng).Count, "setup: untapped Plains");
        return eng;
    }

    /// <summary>Cast from hand with the engine's suggested sources and its default payment.</summary>
    private static void CastSuggested(GameEngine eng, string def, int? target = null)
    {
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, def))));
        if (eng.Pending is TargetSelectionRequest tr)
            Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, target ?? tr.Options[0].Id)))));
        if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
    }

    // ---------------------------------------------------------------- 1. the playtest case (Sir, Frodo seed 0)

    /// <summary>One untapped Plains and a Treasure cast Blade Test ({1}{W}): the cast is offered as affordable with a plan that taps
    /// the Plains and sacrifices the Treasure; the sources step offers the Treasure (marked as a sacrifice) and suggests both; the
    /// Blade goes on the stack, the Plains tapped, the Treasure gone.</summary>
    [MtgTest]
    public static void Test_T40_PlainsAndTreasure_CastBlade()
    {
        var eng = Board(4001, 1, Array.Empty<(int, string[])>(), "tt_blade");
        int treasure = Treasure(eng), plains = UntappedPlains(eng).Single();
        var cast = CastOf(eng, "tt_blade");
        Assert.True(cast.Affordable && !cast.Payable, "the Blade is affordable (pool empty, so not payable yet)");
        Assert.True(cast.ManaPlan.Any(s => s.ObjectId == plains && !s.Sacrifices), "plan: tap the Plains");
        Assert.True(cast.ManaPlan.Any(s => s.ObjectId == treasure && s.Sacrifices), "plan: sacrifice the Treasure, marked as a sacrifice");
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, cast.CardObjectId)));
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.True(ms.Cancelable, "the sources step can be cancelled");
        Assert.True(ms.Options.Any(o => o.ObjectId == treasure && o.Sacrifices), "the Treasure is a source option, marked as a sacrifice");
        Assert.True(ms.Suggested.Select(i => ms.Options[i].ObjectId).OrderBy(x => x).SequenceEqual(new[] { plains, treasure }.OrderBy(x => x)),
            "the suggestion uses the Plains and the Treasure");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        TestHelpers.AutoHandleNonPriority(eng);
        Assert.True(eng.State.Stack.Any(s => s.Kind == StackItemKind.Spell && s.DefinitionId == "tt_blade"), "the Blade is on the stack");
        Assert.False(eng.State.Battlefield.Contains(treasure), "the Treasure was sacrificed");
        Assert.True(eng.State.Objects[plains].Tapped, "the Plains is tapped");
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "all the mana was spent");
        TestHelpers.ResolveAll(eng);
        Mine(eng, "tt_blade");
        CostModifierTests.Finish(eng);
    }

    /// <summary>The same for a generic cost: one Plains and a Treasure pay Greaves Test ({2}, Lightning Greaves' cost).</summary>
    [MtgTest]
    public static void Test_T40_PlainsAndTreasure_GenericCost()
    {
        var eng = Board(4011, 1, Array.Empty<(int, string[])>(), "tt_greaves");
        int treasure = Treasure(eng), plains = UntappedPlains(eng).Single();
        var cast = CastOf(eng, "tt_greaves");
        Assert.True(cast.Affordable && cast.ManaPlan.Select(s => s.ObjectId).OrderBy(x => x).SequenceEqual(new[] { plains, treasure }.OrderBy(x => x)),
            "plan: the Plains and the Treasure");
        CastSuggested(eng, "tt_greaves");
        Assert.False(eng.State.Battlefield.Contains(treasure), "the Treasure was sacrificed");
        TestHelpers.ResolveAll(eng);
        Mine(eng, "tt_greaves");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation SacrificeNotPlanned (0.3.39's source set: {T}-only): the same board can't cast the Blade, and the cast is
    /// refused at its start.</summary>
    [MtgTest]
    public static void Test_T40_Ablation_SacrificeNotPlanned_Fails()
    {
        GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.SacrificeNotPlanned; // before the priority request is made
        try
        {
            var eng = Board(4001, 1, Array.Empty<(int, string[])>(), "tt_blade");
            var cast = CastOf(eng, "tt_blade");
            Assert.False(cast.Affordable, "without the Treasure in the plan the Blade is not affordable");
            var r = eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, cast.CardObjectId));
            Assert.False(r.Ok, "the cast is refused");
        }
        finally { GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.None; }
    }

    /// <summary>A Treasure alone pays a coloured cost: Steelshaper's Gift ({W}, the Frodo deck's compiled card) with no untapped
    /// land; the Treasure is asked for white.</summary>
    [MtgTest]
    public static void Test_T40_TreasureAlone_PaysWhite()
    {
        const string Gift = "steelshaper_s_gift";
        var eng = Board(4002, 0, Array.Empty<(int, string[])>(), Gift);
        int treasure = Treasure(eng);
        var cast = CastOf(eng, Gift);
        Assert.True(cast.Affordable && cast.ManaPlan.Single().ObjectId == treasure && cast.ManaPlan.Single().Choice == ManaColor.White, "plan: Treasure for white");
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, cast.CardObjectId)));
        var ms = (ManaSourcesRequest)eng.Pending!;
        var pick = ms.Options[ms.Suggested.Single()];
        Assert.True(pick.ObjectId == treasure && pick.Choice == ManaColor.White && pick.Sacrifices, "suggestion: the Treasure, white");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        Assert.True(eng.State.Stack.Any(x => x.DefinitionId == Gift), "the Gift is on the stack");
        Assert.False(eng.State.Battlefield.Contains(treasure), "the Treasure is gone");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 2. tap first, sacrifice last

    /// <summary>Two Plains and a Treasure: the plan and the suggestion tap the Plains and keep the Treasure.</summary>
    [MtgTest]
    public static void Test_T40_TwoPlains_KeepTheTreasure()
    {
        var eng = Board(4003, 2, Array.Empty<(int, string[])>(), "tt_blade");
        int treasure = Treasure(eng);
        var cast = CastOf(eng, "tt_blade");
        Assert.True(cast.Affordable && cast.ManaPlan.Length == 2 && cast.ManaPlan.All(s => !s.Sacrifices && s.ObjectId != treasure), "plan: the two Plains");
        CastSuggested(eng, "tt_blade");
        Assert.True(eng.State.Battlefield.Contains(treasure) && !eng.State.Objects[treasure].Tapped, "the Treasure is kept, untapped");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>A one-colour sacrifice source with a lower object id than the Plains: the plan still taps the Plains (sacrifice
    /// sources last). Ablation SacrificeOrderIgnored (single colour, then object id) sacrifices the stone instead.</summary>
    [MtgTest]
    public static void Test_T40_SacrificeLast_AndAblation()
    {
        var eng = Board(4004, 1, new[] { (0, new[] { "tt_spark" }) }, "tt_glimmer");
        int spark = Mine(eng, "tt_spark"), plains = UntappedPlains(eng).Single();
        Assert.True(spark < plains, $"setup: the stone ({spark}) comes before the Plains ({plains}) by object id");
        Assert.Equal(plains, CastOf(eng, "tt_glimmer").ManaPlan.Single().ObjectId, "plan: tap the Plains");
        GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.SacrificeOrderIgnored; // the same seed: the same board and ids
        try
        {
            var abl = Board(4004, 1, new[] { (0, new[] { "tt_spark" }) }, "tt_glimmer");
            Assert.True(Mine(abl, "tt_spark") == spark && UntappedPlains(abl).Single() == plains, "setup: the same board");
            Assert.Equal(spark, CastOf(abl, "tt_glimmer").ManaPlan.Single().ObjectId, "ablation: the stone is sacrificed first");
        }
        finally { GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.None; }
        CastSuggested(eng, "tt_glimmer");
        Assert.True(eng.State.Battlefield.Contains(spark), "the stone is kept");
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 3. the sacrifice's trigger, and cancel

    /// <summary>"Whenever an artifact you control leaves the battlefield": sacrificing the Treasure while casting the Blade triggers
    /// it; the trigger goes on the stack above the Blade when the cast is done (603.3).</summary>
    [MtgTest]
    public static void Test_T40_SacrificeTrigger_AboveTheSpell()
    {
        var eng = Board(4005, 1, new[] { (0, new[] { "tt_watch" }) }, "tt_blade");
        int life = eng.State.Players[0].Life;
        CastSuggested(eng, "tt_blade");
        TestHelpers.AutoHandleNonPriority(eng);
        Assert.True(eng.Pending is PriorityActionRequest, "priority after the cast");
        Assert.Equal(2, eng.State.Stack.Length, "the Blade and the trigger");
        Assert.True(eng.State.Stack[0].DefinitionId == "tt_blade" && eng.State.Stack[^1].Kind == StackItemKind.TriggeredAbility, "the trigger is above the Blade");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life + 1, eng.State.Players[0].Life, "the trigger resolved");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Cancel at the sources step: the state is as before the cast (the Treasure untapped on the battlefield, no
    /// trigger), the cancel is logged, and the Blade can be cast again.</summary>
    [MtgTest]
    public static void Test_T40_Cancel_AtSources_NoTrigger()
    {
        var eng = Board(4005, 1, new[] { (0, new[] { "tt_watch" }) }, "tt_blade");
        int treasure = Treasure(eng);
        var before = eng.State;
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_blade"))));
        var ms = (ManaSourcesRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new CancelResponse(ms.RequestId, 0)));
        Assert.True(eng.Pending is PriorityActionRequest p && p.PlayerIndex == 0, "back to player 0's priority");
        Assert.True(GameSerialization.StatesEqual(before, eng.State), "the state is as before the cast");
        Assert.True(eng.State.Battlefield.Contains(treasure) && !eng.State.Objects[treasure].Tapped, "the Treasure is untouched");
        Assert.True(eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty, "no trigger");
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Last().Response is CancelResponse, "the cancel is logged (I8)");
        CastSuggested(eng, "tt_blade");
        TestHelpers.ResolveAll(eng);
        Mine(eng, "tt_blade");
        CostModifierTests.Finish(eng);
    }

    private static void Cancels(GameEngine eng, string what, Action start)
    {
        var before = eng.State;
        start();
        TestHelpers.AutoHandleNonPriority(eng);
        var req = eng.Pending!;
        Assert.True(req.Cancelable, what + ": cancelable");
        Ok(eng.SubmitDecision(new CancelResponse(req.RequestId, 0)));
        Assert.True(eng.Pending is PriorityActionRequest p && p.PlayerIndex == 0, what + ": back to priority");
        Assert.True(GameSerialization.StatesEqual(before, eng.State), what + ": the state is as before");
    }

    /// <summary>Every cancelable step of a cast and of an activation goes back to priority with the state unchanged (floated mana
    /// stays in the pool); a request that is not part of a cast or activation refuses a cancel.</summary>
    [MtgTest]
    public static void Test_T40_Cancel_EveryStep()
    {
        var eng = Board(4016, 2, new[] { (0, new[] { "tt_blade", "tt_human" }), (0, new[] { "zorvax_rummager" }) }, "tt_boon", "tt_glimmer");
        int blade = Mine(eng, "tt_blade"), human = Mine(eng, "tt_human"), treasure = Treasure(eng), rummager = Mine(eng, "zorvax_rummager");
        var plains = UntappedPlains(eng);
        int Hand(string d) => TestHelpers.HandCardOf(eng, 0, d);
        void Act(PriorityActionType t, int obj, int ab = 0) => Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, t, obj, ab)));

        var pr = Prio(eng);
        Assert.False(pr.Cancelable, "priority is not cancelable");
        var no = eng.SubmitDecision(new CancelResponse(pr.RequestId, 0));
        Assert.False(no.Ok, "a cancel at priority is refused");
        Assert.Contains(no.Rejection?.Reason ?? "", "can't be cancelled", "the refusal says why");

        Cancels(eng, "targets", () => Act(PriorityActionType.CastSpell, Hand("tt_boon")));
        Assert.True(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty, "nothing cast");
        Cancels(eng, "sources", () => Act(PriorityActionType.CastSpell, Hand("tt_glimmer")));
        // 0.3.42 (N5, review a1ce72f): an activation's ManaSourcesRequest is cancelable too (the same SourcesRequest sets the flag).
        Cancels(eng, "activation sources", () =>
        {
            Act(PriorityActionType.ActivateAbility, blade, EquipOf(eng, blade).AbilityIndex);
            var at = (AbilityTargetsRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new AbilityTargetsResponse(at.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, human)))));
            Assert.True(eng.Pending is ManaSourcesRequest, "setup: the empty pool needs a land for equip: " + eng.Pending?.GetType().Name);
        });
        TestHelpers.TapForMana(eng, 0, plains[0]);
        Cancels(eng, "payment", () => Act(PriorityActionType.CastSpell, Hand("tt_glimmer")));
        Assert.Equal(1, eng.State.Players[0].Mana.White, "the floated white stays");
        Cancels(eng, "activation targets", () => Act(PriorityActionType.ActivateAbility, blade, EquipOf(eng, blade).AbilityIndex));
        Cancels(eng, "discard choice", () => Act(PriorityActionType.ActivateAbility, rummager));

        // The Treasure's own colour choice is not part of a cast or activation: no cancel.
        Act(PriorityActionType.ActivateAbility, treasure);
        var mc = (ManaChoiceRequest)eng.Pending!;
        Assert.False(mc.Cancelable, "a colour choice is not cancelable");
        Assert.False(eng.SubmitDecision(new CancelResponse(mc.RequestId, 0)).Ok, "a cancel there is refused");
        Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, mc.Options.IndexOf(ManaColor.Red))));
        Assert.True(eng.State.Players[0].Mana.White == 1 && eng.State.Players[0].Mana.Red == 1, "setup: {W}{R} floating");
        Cancels(eng, "activation payment", () =>
        {
            Act(PriorityActionType.ActivateAbility, blade, EquipOf(eng, blade).AbilityIndex);
            var at = (AbilityTargetsRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new AbilityTargetsResponse(at.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, human)))));
            Assert.True(eng.Pending is AbilityManaPaymentRequest, "setup: two ways to pay {1} from {W}{R}");
        });
        Assert.Equal(2, eng.State.Players[0].Mana.Total, "the floated mana stays");
        var da = TestHelpers.PassToDeclare(eng, 0);
        Assert.False(eng.SubmitDecision(new CancelResponse(da.RequestId, 0)).Ok, "a cancel at declare attackers is refused");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 4. refusals

    /// <summary>With nothing left to make mana, the Blade's cast and its equip (not on offer) are refused at their start, with a message that says
    /// what it costs and what is missing; the priority request stays pending and the state does not move.</summary>
    [MtgTest]
    public static void Test_T40_Refused_CastAndActivation()
    {
        var eng = Board(4007, 0, new[] { (0, new[] { "tt_blade", "tt_human" }) }, "tt_glimmer", "tt_blade");
        CastSuggested(eng, "tt_glimmer"); // the Treasure pays
        TestHelpers.ResolveAll(eng);
        int blade = Mine(eng, "tt_blade");
        var pr = Prio(eng);
        var before = eng.State;
        var cast = CastOf(eng, "tt_blade");
        Assert.False(cast.Affordable, "the Blade is not affordable");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, cast.CardObjectId));
        Assert.False(r.Ok, "the cast is refused (I15)");
        Assert.Equal("Can't cast Blade Test: it costs {1}{W}, your pool is empty, and you have no untapped mana source the engine can use. If you have another way to make mana, make it first.",
            r.Rejection?.Reason ?? "", "the refusal says what it costs and what is missing");
        Assert.False(Prio(eng).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == blade), "equip is not offered");
        int equip = eng.Cards.Get("tt_blade").Activated!.Single().Index;
        var ra = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, blade, equip));
        Assert.False(ra.Ok, "the activation is refused");
        Assert.Equal("Can't activate Blade Test: it costs {1}, your pool is empty, and you have no untapped mana source the engine can use. If you have another way to make mana, make it first.",
            ra.Rejection?.Reason ?? "", "the same message as a cast, priced at the cheapest target");
        Assert.True(ReferenceEquals(pr, eng.Pending), "the same priority request is pending");
        Assert.True(GameSerialization.StatesEqual(before, eng.State), "nothing moved");
        CostModifierTests.Finish(eng);
    }

    /// <summary>One untapped Plains and no Treasure (it paid for Glimmer Test): the Blade's cast is refused at its start and says
    /// how much the Plains can make.</summary>
    [MtgTest]
    public static void Test_T40_Refused_OnePlainsNoTreasure()
    {
        var eng = Board(4012, 1, Array.Empty<(int, string[])>(), "tt_glimmer", "tt_blade");
        int treasure = Treasure(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_glimmer"))));
        var ms = (ManaSourcesRequest)eng.Pending!;
        int t = ms.Options.Select((o, i) => (o, i)).First(x => x.o.ObjectId == treasure && x.o.Choice == ManaColor.White).i;
        Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ImmutableArray.Create(t)))); // the player picks the Treasure
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, UntappedPlains(eng).Count, "setup: one untapped Plains, no Treasure");
        var pr = Prio(eng);
        var before = eng.State;
        int logAt = eng.Log.Count;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_blade")));
        Assert.Equal("Can't cast Blade Test: it costs {1}{W}, your pool is empty, and the 1 mana source the engine can use makes at most 1 more mana. If you have another way to make mana, make it first.",
            r.Rejection?.Reason ?? "", "refused at its start");
        Assert.True(ReferenceEquals(pr, eng.Pending) && eng.Log.Count == logAt && GameSerialization.StatesEqual(before, eng.State), "nothing appended, the same request");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation NoRefusal (casts not refused): the unpayable cast reaches a payment request whose pool can't pay it, and
    /// the fuzz's payment guard reports it.</summary>
    [MtgTest]
    public static void Test_T40_Ablation_NoRefusal_GuardFails()
    {
        var eng = Board(4017, 0, new[] { (0, new[] { "tt_human" }) }, "tt_glimmer", "tt_blade");
        CastSuggested(eng, "tt_glimmer");
        TestHelpers.ResolveAll(eng);
        Assert.Null(eng.PaymentGuardForTest(), "the guard is quiet at priority");
        GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.NoRefusal;
        try
        {
            Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_blade"))));
            if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ImmutableArray<int>.Empty)));
            Assert.True(eng.PaymentGuardForTest() != null, "the guard reports a payment its pool can't pay");
        }
        finally { GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.None; }
    }

    /// <summary>Review Q1 and Q2: with "spells that target a creature you control cost {2} less", Boon Test ({2}{W}) is not refused
    /// at its start with only a Treasure (some target makes it {W}); the opponent's creature as target is refused (it would cost
    /// {2}{W}) and the target prompt stays open; the player's own creature is accepted and the Treasure pays.</summary>
    [MtgTest]
    public static void Test_T40_TargetDependentCost_RefuseTargetKeepPrompt()
    {
        var eng = Board(4008, 0, new[] { (0, new[] { "tt_guide", "tt_human" }), (1, new[] { "tt_human" }) }, "tt_boon");
        int mine = Mine(eng, "tt_human"), theirs = Theirs(eng, "tt_human"), treasure = Treasure(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_boon"))));
        var tr = (TargetSelectionRequest)eng.Pending!;
        Assert.True(tr.Options.Any(o => o.Id == theirs) && tr.Options.Any(o => o.Id == mine), "both creatures are offered (601.2c: legality, not price)");
        var r = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, theirs))));
        Assert.False(r.Ok, "the costlier target is refused");
        Assert.True((r.Rejection?.Reason ?? "").StartsWith("Can't cast Boon Test targeting Human Test: it costs {2}{W}"), "refusal: " + r.Rejection?.Reason);
        Assert.True(ReferenceEquals(tr, eng.Pending), "the target prompt stays open");
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, mine)))));
        if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        Assert.False(eng.State.Battlefield.Contains(treasure), "the Treasure paid {W}");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, eng.State.Objects[mine].Damage, "Boon resolved on the player's own creature");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Without the reduction, the same cast is refused at its start: no target makes {2}{W} payable from one Treasure.</summary>
    [MtgTest]
    public static void Test_T40_NoReduction_RefusedAtStart()
    {
        var eng = Board(4008, 0, new[] { (0, new[] { "tt_human" }) }, "tt_boon");
        var r = eng.SubmitDecision(new PriorityActionResponse(Prio(eng).RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "tt_boon")));
        Assert.False(r.Ok, "refused at its start");
        Assert.True((r.Rejection?.Reason ?? "").StartsWith("Can't cast Boon Test: it costs {2}{W}"), "refusal: " + r.Rejection?.Reason);
        CostModifierTests.Finish(eng);
    }
}
