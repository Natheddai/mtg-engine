using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 cast from the graveyard this turn (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §6; 601.3, 400.7, 514.2,
/// 608.2b). Norika Yamazaki: "Whenever a Samurai or Warrior you control attacks alone, you may cast target enchantment card from your
/// graveyard this turn." The trigger targets a card in its controller's graveyard (TargetType.Card); resolving grants a play permission
/// that lasts until the cleanup step and ends if the card leaves the graveyard. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4GraveyardTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Trigger(string types)
        => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"of\":\"permanent\",\"controller\":\"you\",\"anySubtypes\":[\"Samurai\",\"Warrior\"]},\"alone\":true},"
         + "\"effects\":[{\"node\":\"castFromGraveyard\",\"target\":{\"of\":\"card\",\"mode\":\"target\",\"controller\":\"you\",\"zone\":\"graveyard\",\"types\":[" + types + "]},"
         + "\"duration\":\"untilEndOfTurn\"}]}";
    internal static readonly string Norika = Card("b4_norika", "{2}{W}", "\"Creature\"", "\"subtypes\":[\"Human\",\"Samurai\"],\"power\":3,\"toughness\":2,"
        + "\"keywords\":[\"vigilance\"],\"abilities\":[" + Trigger("\"Enchantment\"") + "]");
    /// <summary>A test-only variant whose target is a land card: the permission is granted, but a land is never cast (601.3 covers spells).</summary>
    internal static readonly string LandPoet = Card("b4_landpoet", "{1}", "\"Creature\"", "\"subtypes\":[\"Samurai\"],\"power\":1,\"toughness\":1,"
        + "\"abilities\":[" + Trigger("\"Land\"") + "]");
    internal static readonly string Ench = Card("b4_ench", "{0}", "\"Enchantment\"", "\"abilities\":[]");
    internal static readonly string[] All = { Norika, LandPoet, Ench };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All
                     .Concat(DslLoader.LoadFromJson(Batch4DamageTests.Doc(Batch4CombatTests.Bear, Batch4CastTests.Law, Batch4CastTests.Gain)).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);

    /// <summary>Seat 0 has the poet (and a bear) on the battlefield and <paramref name="toGraveyard"/> in its graveyard, at the start of a
    /// fresh turn of its own with priority in its first main phase. Returns the engine and the graveyard cards' ids.</summary>
    private static (GameEngine Eng, List<int> Grave) Setup(ulong seed, string poet, string[] toGraveyard, string[]? board = null, params string[] p0Spells)
        => SetupDb(Db(), seed, poet, toGraveyard, board, p0Spells);
    private static (GameEngine Eng, List<int> Grave) SetupDb(CardDatabase db, ulong seed, string poet, string[] toGraveyard, string[]? board = null, params string[] p0Spells)
    {
        var perms = new[] { poet, "b4_gbear" }.Concat(board ?? Array.Empty<string>()).ToArray();
        var later = toGraveyard.Where(g => g != "plateau").Select(g => (0, g)).ToArray();
        var eng = CostModifierTests.SetupWith(db, 2, seed, new[] { (0, perms) }, later, p0Spells);
        var grave = new List<int>();
        foreach (var g in toGraveyard)
        {
            TestHelpers.DrawUntilHas(eng, 0, g, toGraveyard.Count(x => x == g));
            int id = eng.State.Players[0].Hand.First(h => eng.State.Objects[h].DefinitionId == g && !grave.Contains(h));
            eng.TestMoveObject(id, Zone.Graveyard);
            grave.Add(eng.State.Players[0].Graveyard.Last(x => eng.State.Objects[x].DefinitionId == g && !grave.Contains(x))); // a new object (400.7)
        }
        foreach (var s in p0Spells) TestHelpers.DrawUntilHas(eng, 0, s);
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        return (eng, grave);
    }

    /// <summary>Runs seat 0's turn into its second main phase, attacking seat 1 with <paramref name="attackers"/>; every other request
    /// passes or is auto-answered. <paramref name="beforeResolve"/> runs once, while the poet's trigger is on the stack.</summary>
    private static void AttackThenMain2(GameEngine eng, int[] attackers, Action<GameEngine>? beforeResolve = null)
    {
        int turn = eng.State.TurnNumber;
        bool hooked = beforeResolve == null;
        for (int i = 0; i < 2000; i++)
        {
            if (eng.State.TurnNumber != turn) throw new Exception("the turn ended before its second main phase");
            if (eng.State.Step == TurnStep.Main2 && eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && eng.State.Stack.IsEmpty) return;
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar when dar.PlayerIndex == 0:
                    var picks = attackers.Where(a => dar.LegalAttackers.Any(o => o.CreatureId == a)).Select(a => new AttackAssignment(a, 1)).ToImmutableArray();
                    Assert.Equal(attackers.Length, picks.Length, "every chosen attacker can attack");
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, picks)));
                    break;
                case AbilityTargetsRequest atq when atq.PlayerIndex == 0:
                    var o = atq.Options.First(x => x.Type == TargetType.Card);
                    LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atq.RequestId, 0, ImmutableArray.Create(new Target(o.Type, o.Id)))));
                    break;
                case PriorityActionRequest pr:
                    if (!hooked && !eng.State.Stack.IsEmpty) { hooked = true; beforeResolve!(eng); continue; }
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        throw new Exception("never reached the second main phase: " + eng.Pending?.GetType().Name + " step " + eng.State.Step + " stack " + eng.State.Stack.Length);
    }

    private static AvailableAction? Offer(GameEngine eng, int cardId)
        => eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0
           ? pr.Available.FirstOrDefault(a => a.CardObjectId == cardId && a.Type is PriorityActionType.CastSpell or PriorityActionType.PlayLand) : null;
    private static SubmitResult TryCast(GameEngine eng, int cardId)
    {
        var pr = (PriorityActionRequest)eng.Pending!;
        return eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, cardId));
    }
    private static bool Permitted(GameEngine eng, int cardId)
        => (eng.State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Any(p => p.ObjectId == cardId && p.FromGraveyard);

    [MtgTest]
    public static void Test_B4_Norika_Loader_VersionGate_Sentence()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Norika)).All.Single();
        Assert.True(d.Supported, "v0.28 Norika loads: " + d.UnsupportedReason);
        Assert.True(d.Triggers!.Single().Effect == CardEffect.CastFromGraveyard, "a castFromGraveyard trigger");
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Norika).Replace("\"" + V + "\"", "\"0.27\"")).All.Single();
        Assert.False(old.Supported, "castFromGraveyard needs a v0.28 file");
        Assert.Contains(Describe.Card(d), "Whenever a Samurai or Warrior you control attacks alone, you may cast target enchantment card from your graveyard this turn.");
        var opt = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Norika.Replace("\"duration\":\"untilEndOfTurn\"", "\"duration\":\"untilEndOfTurn\",\"optional\":true"))).All.Single();
        Assert.False(opt.Supported, "castFromGraveyard takes no `optional` (the permission is already a may)");
    }

    /// <summary>601.3: attacking alone puts the trigger on the stack targeting the enchantment card; resolving grants the permission; the
    /// card is offered and cast from the graveyard in the second main phase and resolves onto the battlefield.</summary>
    [MtgTest]
    public static void Test_B4_Norika_AttackAlone_CastEnchantmentFromGraveyard()
    {
        var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" });
        int norika = One(eng, "b4_norika", 0), ench = grave[0];
        Assert.True(Offer(eng, ench) == null, "no offer before the trigger resolves");
        AttackThenMain2(eng, new[] { norika });
        Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(), "the trigger was placed");
        Assert.True(Permitted(eng, ench), "the permission is granted");
        Assert.True(Offer(eng, ench) is { Type: PriorityActionType.CastSpell }, "the graveyard enchantment is offered");
        TestHelpers.Cast(eng, 0, ench); // the payment of {0} included
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId == "b4_ench" && eng.State.Objects[x].OwnerIndex == 0), "the enchantment resolved");
        Assert.False(Permitted(eng, ench), "the permission left with the card (400.7)");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>E9a review F6 (601.2a, 603.6, 603.10a): casting an enchantment creature card from the graveyard with Norika's permission puts it
    /// on the stack, so Cyan triggers once, before the spell resolves.</summary>
    [MtgTest]
    public static void Test_E9a_Cyan_TriggersOnACastFromTheGraveyard()
    {
        var merged = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e9a-cyan.json"))).All
                     .Concat(DslLoader.LoadFromJson(Batch4DamageTests.Doc(Card("e9_spirit", "{0}", "\"Enchantment\",\"Creature\"", "\"power\":1,\"toughness\":1"))).All)) { Assert.True(d.Supported, d.UnsupportedReason ?? ""); merged[d.Id] = d; }
        var (eng, grave) = SetupDb(new CardDatabase(merged.Values), 42306, "b4_norika", new[] { "e9_spirit" }, new[] { "cyan_vengeful_samurai" });
        int cyan = One(eng, "cyan_vengeful_samurai", 0);
        int Triggers() => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName.Contains("leaves graveyard", StringComparison.Ordinal));
        AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0) });
        int t0 = Triggers(), c0 = eng.State.Objects[cyan].PlusOneCounters;
        TestHelpers.Cast(eng, 0, grave[0]);
        Assert.Equal(t0 + 1, Triggers(), "one trigger, as the card becomes a spell");
        Assert.False(eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId == "e9_spirit" && eng.State.Objects[x].OwnerIndex == 0), "the spell hasn't resolved");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(t0 + 1, Triggers(), "none as it resolves"); Assert.Equal(c0 + 1, eng.State.Objects[cyan].PlusOneCounters, "one +1/+1 counter");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>"Attacks alone" (506.5): attacking with the poet and a bear puts no trigger on the stack.</summary>
    [MtgTest]
    public static void Test_B4_Norika_TwoAttackers_NoTrigger()
    {
        var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" });
        AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0), One(eng, "b4_gbear", 0) });
        Assert.False(Permitted(eng, grave[0]), "no permission");
        Assert.True(Offer(eng, grave[0]) == null, "not offered");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>514.2: "this turn" ends in the cleanup step: the permission ends there (PlayPermissionEndedEvent), and the card is not
    /// offered on seat 0's next turn.</summary>
    [MtgTest]
    public static void Test_B4_Norika_PermissionEndsAtCleanup()
    {
        var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" });
        AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0) });
        Assert.True(Permitted(eng, grave[0]), "granted");
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > t);
        Assert.False(Permitted(eng, grave[0]), "ended at cleanup");
        Assert.True(eng.Log.OfType<PlayPermissionEndedEvent>().Any(e => e.ObjectId == grave[0]), "the end is logged");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t + 1);
        Assert.True(Offer(eng, grave[0]) == null, "not offered on a later turn");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>Ablation NoTurnEnd: the permission outlives the turn and the card is offered on seat 0's next turn.</summary>
    [MtgTest]
    public static void Test_B4_Norika_Ablation_NoTurnEnd_Fails()
    {
        GameEngine.TestGraveyardCastAblation = GameEngine.GraveyardCastAblation.NoTurnEnd;
        try
        {
            var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" });
            AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0) });
            int t = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t + 1 && e.State.Step == TurnStep.Main1);
            Assert.True(Permitted(eng, grave[0]), "ablation: the permission outlives the turn");
        }
        finally { GameEngine.TestGraveyardCastAblation = GameEngine.GraveyardCastAblation.None; }
    }

    /// <summary>Ablation NoGrant: the trigger resolves but grants nothing; the card is never offered.</summary>
    [MtgTest]
    public static void Test_B4_Norika_Ablation_NoGrant_Fails()
    {
        GameEngine.TestGraveyardCastAblation = GameEngine.GraveyardCastAblation.NoGrant;
        try
        {
            var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" });
            AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0) });
            Assert.False(Permitted(eng, grave[0]), "ablation: no permission");
            Assert.True(Offer(eng, grave[0]) == null, "ablation: not offered");
        }
        finally { GameEngine.TestGraveyardCastAblation = GameEngine.GraveyardCastAblation.None; }
    }

    /// <summary>608.2b: the target leaves the graveyard while the trigger is on the stack, so the trigger does nothing on resolution; and
    /// 400.7: a permission ends when its card leaves the graveyard.</summary>
    [MtgTest]
    public static void Test_B4_Norika_CardLeavesGraveyard_NoPermission()
    {
        var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench", "b4_ench" });
        int norika = One(eng, "b4_norika", 0);
        int chosen = -1;
        AttackThenMain2(eng, new[] { norika }, e =>
        {
            var top = e.State.Stack.Last();
            chosen = top.Targets.Single().Id;
            e.TestMoveObject(chosen, Zone.Exile);
        });
        Assert.True(grave.Contains(chosen), "the trigger targeted a graveyard enchantment");
        Assert.False((eng.State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Any(p => p.FromGraveyard), "an illegal target grants nothing");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>101.2: a can't-cast rule still applies to a graveyard cast. Rule of Law, and seat 0 already cast a spell this turn: the
    /// permitted enchantment is not offered, and a submitted cast is refused.</summary>
    [MtgTest]
    public static void Test_B4_Norika_CantCastStillApplies()
    {
        var (eng, grave) = Setup(42306, "b4_norika", new[] { "b4_ench" }, new[] { "b4_law" }, "b4_gain");
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_gain"));
        TestHelpers.ResolveAll(eng);
        AttackThenMain2(eng, new[] { One(eng, "b4_norika", 0) });
        Assert.True(Permitted(eng, grave[0]), "the permission is granted");
        Assert.True(Offer(eng, grave[0]) == null, "Rule of Law: not offered");
        var r = TryCast(eng, grave[0]);
        Assert.False(r.Ok, "a submitted cast is refused");
        Assert.Contains(r.Rejection!.Reason, "(101.2)");
        Batch4DamageTests.Done(eng);
    }

    /// <summary>A permission on a land card (a test-only land-target variant) never offers a cast or a land play: 601.3 lets a player
    /// cast spells, and playing a land from the graveyard needs its own permission (305.1).</summary>
    [MtgTest]
    public static void Test_B4_GraveyardPermission_LandNeverOffered()
    {
        var (eng, grave) = Setup(42306, "b4_landpoet", new[] { "plateau" });
        AttackThenMain2(eng, new[] { One(eng, "b4_landpoet", 0) });
        Assert.True(Permitted(eng, grave[0]), "the permission is granted on the land card");
        Assert.True(Offer(eng, grave[0]) == null, "a land in the graveyard is never offered");
        Assert.False(TryCast(eng, grave[0]).Ok, "a cast of the land is refused");
        Batch4DamageTests.Done(eng);
    }

    private static (string outcome, string reason) Check(string version)
    {
        string json = System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/b4-card-norika.json")).Replace("\"0.28\"", "\"" + version + "\"");
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(json));
        var r = doc.RootElement.GetProperty("results").EnumerateArray().Single();
        return (r.GetProperty("outcome").GetString()!, r.GetProperty("reason").GetString() ?? "");
    }

    /// <summary>The checker: the v0.28 card passes with its trigger driven (a helper enchantment in the graveyard); a v0.27 file is
    /// refused (the node is unknown before v0.28).</summary>
    [MtgTest]
    public static void Test_B4_Norika_Checker_Passes_OldVersionConstraint()
    {
        var r = Check("0.28");
        Assert.Equal("pass", r.outcome, r.reason);
        Assert.Contains(r.reason, "driven");
        var old = Check("0.27");
        Assert.True(old.outcome != "pass", "v0.27: not a pass");
        Assert.Contains(old.reason, "castFromGraveyard");
    }
}
