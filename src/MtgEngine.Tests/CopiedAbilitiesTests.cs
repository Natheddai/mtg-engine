using System;
using System.Collections.Generic;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>707.2: a permanent that enters as a copy has the copied static and replacement abilities, for as long as it is that copy (the fault found by
/// the Auras review: Masterwork of Ingenuity gave no bonus).</summary>
public static class CopiedAbilitiesTests
{
    private static string Json(string id, string types, string more) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + more + "}";
    private static string AsCopy(string of) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterAsCopy\",\"of\":{" + of + "},\"optional\":true},\"duration\":\"indefinite\"}";
    private const string PT22 = ",\"power\":2,\"toughness\":2";
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string j) { foreach (var d in DslLoader.LoadFromJson(j).All) { if (!d.Supported) throw new Exception(d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; } }
        Add("{\"schemaVersion\":\"0.42\",\"cards\":[" + string.Join(",",
            Json("q_bear", "\"Creature\"", PT22),
            Json("q_split", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\",\"power\":2,\"toughness\":0},{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}]"),
            Json("q_lord", "\"Creature\"", PT22 + ",\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\",\"other\":true},\"duration\":\"whileSourceRemains\",\"power\":1,\"toughness\":1}]"),
            Json("q_rest", "\"Artifact\"", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"toZone\":\"graveyard\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"whileSourceRemains\"}]"),
            Json("q_master", "\"Artifact\"", ",\"subtypes\":[\"Equipment\"],\"abilities\":[" + AsCopy("\"subtypes\":[\"Equipment\"]") + "]"),
            Json("q_clone", "\"Creature\"", ",\"power\":0,\"toughness\":1,\"abilities\":[" + AsCopy("\"types\":[\"Creature\"]") + "]"),
            Json("q_mirror", "\"Artifact\"", ",\"abilities\":[" + AsCopy("\"types\":[\"Artifact\"]") + "]")) + "]}");
        return _db = new CardDatabase(all.Values);
    }
    private static void Auto(GameEngine eng)
    {
        for (int i = 0; i < 100; i++)
            switch (eng.Pending)
            {
                case EntryChoiceRequest or null: return;
                case PriorityActionRequest pr: if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return; eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)); break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
    }
    private static int Find(GameEngine eng, string id) => eng.State.Objects.Values.First(o => o.OwnerIndex == 0 && o.DefinitionId == id).Id;
    private static (int, int) PT(GameEngine eng, string id) => EffectHooks.LayeredPT(eng.State.Objects[Find(eng, id)], eng.State, eng.Cards);
    /// <summary>A game with <paramref name="board"/> on player 0's battlefield, then <paramref name="copier"/> cast and copying <paramref name="what"/>.</summary>
    private static GameEngine Copied(string board, string copier, string what)
    {
        var ids = board.Split(' ');
        var eng = TestHelpers.NewGame(Enumerable.Range(0, 2).Select(_ => TestHelpers.Deck(ids.Append(copier).Select(x => (x, 1)).Prepend(("plains", 40)).ToArray())).ToList(), 11, Db());
        TestHelpers.KeepAllMulligans(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 1);
        foreach (var id in ids) { eng.TestMoveObject(Find(eng, id), Zone.Battlefield); Auto(eng); }
        eng.TestMoveObject(Find(eng, copier), Zone.Hand); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, copier), null);
        TestHelpers.AutoAnswerEntryChoice = false; try { Auto(eng); } finally { TestHelpers.AutoAnswerEntryChoice = true; }
        var q = (EntryChoiceRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, 0, Find(eng, what).ToString(System.Globalization.CultureInfo.InvariantCulture)))); Auto(eng);
        Assert.Equal(Zone.Battlefield, eng.State.Objects[Find(eng, copier)].Zone, "in play");
        return eng;
    }
    /// <summary>Runs <paramref name="test"/>, then shows that it fails with the printed card's abilities (before 0.3.65).</summary>
    private static void WithAblation(Action test)
    {
        test();
        GameEngine.TestPrintedEntryAbilities = true;
        bool failed = false;
        try { test(); } catch (Exception) { failed = true; } finally { GameEngine.TestPrintedEntryAbilities = false; }
        Assert.True(failed, "ablation: with the printed card's abilities the test fails");
    }

    /// <summary>Masterwork of Ingenuity copying a +2/+0 Equipment gives +2/+0.</summary>
    [MtgTest] public static void Test_CopyStatics_Masterwork() => WithAblation(() =>
    {
        var eng = Copied("q_bear q_split", "q_master", "q_split");
        int m = Find(eng, "q_master"), bear = Find(eng, "q_bear");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, m, 0, bear)); Auto(eng);
        Assert.Equal<int?>(bear, EffectHooks.HostOf(eng.State.Objects[m], eng.State)?.Id, "the copy is equipped (its equip ability was copied)");
        Assert.Equal((4, 2), PT(eng, "q_bear"), "and gives its bonus");
        eng.TestMoveObject(m, Zone.Hand); Auto(eng);
        Assert.Equal((2, 2), PT(eng, "q_bear"), "gone with the copy"); CostModifierTests.Finish(eng);
    });
    /// <summary>A copy of a creature that gives others +1/+1: both give it, to each other too; it ends when the copy leaves.</summary>
    [MtgTest] public static void Test_CopyStatics_BonusForOthers() => WithAblation(() =>
    {
        var eng = Copied("q_bear q_lord", "q_clone", "q_lord");
        Assert.Equal((4, 4), PT(eng, "q_bear"), "two bonuses"); Assert.Equal((3, 3), PT(eng, "q_clone"), "the lord's"); Assert.Equal((3, 3), PT(eng, "q_lord"), "the copy's");
        eng.TestMoveObject(Find(eng, "q_clone"), Zone.Hand); Auto(eng);
        Assert.Equal((3, 3), PT(eng, "q_bear"), "one left"); Assert.Equal((2, 2), PT(eng, "q_lord"), "none"); CostModifierTests.Finish(eng);
    });
    /// <summary>614: a copied replacement ability works after the copied permanent has gone, and ends when the copy leaves.</summary>
    [MtgTest] public static void Test_CopyReplacements() => WithAblation(() =>
    {
        var eng = Copied("q_bear q_lord q_rest", "q_mirror", "q_rest");
        eng.TestMoveObject(Find(eng, "q_rest"), Zone.Hand); Auto(eng);
        eng.TestMoveObject(Find(eng, "q_bear"), Zone.Graveyard); Auto(eng);
        Assert.Equal(Zone.Exile, eng.State.Objects[Find(eng, "q_bear")].Zone, "exiled instead");
        eng.TestMoveObject(Find(eng, "q_mirror"), Zone.Hand); Auto(eng);
        eng.TestMoveObject(Find(eng, "q_lord"), Zone.Graveyard); Auto(eng);
        Assert.Equal(Zone.Graveyard, eng.State.Objects[Find(eng, "q_lord")].Zone, "no more"); CostModifierTests.Finish(eng);
    });
}
