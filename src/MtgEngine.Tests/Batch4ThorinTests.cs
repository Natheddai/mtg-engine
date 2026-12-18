using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 Thorin, Mountain-king (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §10; 603.3d, 603.12, 603.12a, 701.3b,
/// 608.2b, 608.2h). "When Thorin enters, attach any number of target Equipment you control to target creature you control. When one or
/// more Equipment become attached to that creature this way, that creature deals damage equal to its power to up to one target creature."
/// The Equipment are a target group (AbilityTargetsRequest Min 0 / Max n), the creature a second; the reflexive trigger is queued in
/// state on resolution only if at least one Equipment became attached this way, and its "up to one" target is chosen as it is put on
/// the stack (Min 0 / Max 1). Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4ThorinTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    internal const string ThorinAbility = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":["
        + "{\"node\":\"attach\",\"attachment\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Equipment\"],\"quantity\":{\"kind\":\"upTo\"}},"
        + "\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},"
        + "{\"node\":\"reflexive\",\"when\":{\"attachedThisWay\":{\"atLeast\":1}},\"ability\":{\"effects\":[{\"node\":\"damage\",\"source\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"},"
        + "\"amount\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"triggerObject\"},\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"quantity\":{\"kind\":\"upTo\",\"n\":1}}}]}}]}";
    internal static readonly string Thorin = Card("b4_thorin", "{3}{R}", "\"Creature\"", "\"supertypes\":[\"Legendary\"],\"subtypes\":[\"Dwarf\",\"Noble\"],\"power\":3,\"toughness\":4,\"keywords\":[\"trample\"],\"abilities\":[" + ThorinAbility + "]");
    internal static readonly string Eq = Card("b4_teq", "{1}", "\"Artifact\"", "\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}]");
    internal static readonly string Bear = Card("b4_tbear", "{2}", "\"Creature\"", "\"power\":2,\"toughness\":2");
    internal static readonly string Ox = Card("b4_tox", "{2}", "\"Creature\"", "\"power\":1,\"toughness\":5");
    internal static readonly string[] All = { Thorin, Eq, Bear, Ox };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static List<int> Mine(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner).ToList();

    private sealed record Run(GameEngine Eng, int Bear, int Ox, int Thorin, List<int> Equipment, List<AbilityTargetsRequest> Asked, List<GameEvent> Events);

    /// <summary>Seat 0 has a 2/2 and <paramref name="eqs"/> Equipment (the first <paramref name="preAttached"/> already on the 2/2); seat 1
    /// has a 1/5. Seat 0 puts Thorin onto the battlefield (a search), and every trigger target is answered by <paramref name="answer"/>
    /// (given the request and the ids), then the stack resolves.</summary>
    private static Run Play(ulong seed, int eqs, int preAttached, Func<AbilityTargetsRequest, Run, IEnumerable<int>> answer)
    {
        var board = new[] { "b4_tbear" }.Concat(Enumerable.Repeat("b4_teq", eqs)).ToArray(); // the creature first: the last card fetched entered this turn
        // The scripted setup can fail for a seed (a card drawn before it is fetched, the game over first): the next seed is used, so a
        // test always plays the same game.
        GameEngine? eng = null;
        for (ulong s = seed; eng == null && s < seed + 40; s++)
            try { eng = CostModifierTests.SetupWith(Db(), 2, s, new[] { (0, board), (1, new[] { "b4_tox" }) }, new[] { (0, "b4_thorin") }); }
            catch (Exception) when (s + 1 < seed + 40) { }
        if (eng == null) throw new InvalidOperationException("setup: no seed worked");
        int bear = Mine(eng, "b4_tbear", 0)[0], ox = Mine(eng, "b4_tox", 1)[0];
        var equipment = Mine(eng, "b4_teq", 0);
        foreach (var e in equipment.Take(preAttached))
        {
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, e, 0, target: bear), "equip");
            TestHelpers.ResolveAll(eng);
        }
        // Thorin enters by the fetch (CostModifierTests.FetchOnto's steps, with the trigger targets answered here).
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.DrawUntilHas(eng, 0, "c_fetch");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int from = eng.Log.Count;
        var asked = new List<AbilityTargetsRequest>();
        var run = new Run(eng, bear, ox, -1, equipment, asked, new List<GameEvent>());
        TestHelpers.AutoAnswerSearch = false;
        try
        {
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "c_fetch"));
            var q = (SearchLibraryRequest)LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest).Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ImmutableArray.Create(q.Eligible.First(id => eng.State.Objects[id].DefinitionId == "b4_thorin")))));
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        run = run with { Thorin = Mine(eng, "b4_thorin", 0).Single() };
        for (int i = 0; i < 400 && !eng.State.IsGameOver; i++)
        {
            switch (eng.Pending)
            {
                case AbilityTargetsRequest atr when atr.TriggerId != null:
                    asked.Add(atr);
                    LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex,
                        answer(atr, run).Select(id => atr.Options.First(o => o.Id == id)).Select(o => new Target(o.Type, o.Id)).ToImmutableArray())));
                    break;
                case PriorityActionRequest pr when eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty:
                    i = 400;
                    break;
                case PriorityActionRequest pr:
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        return run with { Events = eng.Log.Skip(from).ToList() };
    }

    private static int? HostOf(GameEngine eng, int id) => eng.Log.OfType<AttachedEvent>().LastOrDefault(a => a.AttachmentId == id)?.NewHost?.Id;
    private static List<DamageDealtEvent> Damage(Run r) => r.Events.OfType<DamageDealtEvent>().ToList();

    /// <summary>The loader reads the shape; a v0.27 file is refused; the Describe sentence follows the Oracle text.</summary>
    [MtgTest]
    public static void Test_B4_Thorin_Loader()
    {
        var d = Db().Get("b4_thorin");
        var t = d.Triggers!.Single();
        Assert.Equal(CardEffect.AttachManyThenReflexive, t.Effect);
        Assert.Equal((0, int.MaxValue), GameEngine.TargetQuantity(t.Pump!.GroupTargetSpec!));
        Assert.Equal((0, 1), GameEngine.TargetQuantity(t.Pump!.ReflexiveTargetSpec!));
        Assert.Equal((1, 1), GameEngine.TargetQuantity(t.TargetSpec!));
        var text = Describe.Card(d);
        Assert.True(text.Contains("attach any number of target Equipment you control to target creature you control. When one or more Equipment become attached to that creature this way, that creature deals damage equal to its power to up to one target creature."), text);
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Thorin).Replace("\"schemaVersion\":\"" + V + "\"", "\"schemaVersion\":\"0.27\"")).All.Single();
        Assert.False(old.Supported, "v0.27 has no reflexive node");
    }

    /// <summary>Two Equipment attached this way: one reflexive trigger, its damage dealt by that creature (the 2/2) equal to its power.</summary>
    [MtgTest]
    public static void Test_B4_Thorin_AttachTwo_Reflexive()
    {
        var r = Play(1202, 2, 0, (q, run) => q.Max == 1 && q.Options.Any(o => o.Id == run.Ox) ? new[] { run.Ox }
                                           : q.Options.All(o => run.Equipment.Contains(o.Id)) ? run.Equipment : new[] { run.Bear });
        Assert.Equal(3, r.Asked.Count);
        Assert.Equal((0, 2), (r.Asked[0].Min, r.Asked[0].Max));
        Assert.Equal((1, 1), (r.Asked[1].Min, r.Asked[1].Max));
        Assert.Equal((0, 1), (r.Asked[2].Min, r.Asked[2].Max));
        Assert.True(r.Equipment.All(e => HostOf(r.Eng, e) == r.Bear), "both Equipment on the 2/2");
        Assert.Equal(1, r.Events.OfType<TriggerQueuedEvent>().Count(q => q.Trigger.TriggerName.Contains("reflexive")));
        var dmg = Damage(r).Single();
        Assert.Equal((r.Bear, 2, (int?)r.Ox), (dmg.SourceObjectId, dmg.Amount, dmg.RecipientObjectId));
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>No Equipment chosen: nothing became attached this way, so no reflexive trigger (603.12a).</summary>
    [MtgTest]
    public static void Test_B4_Thorin_NoneAttached_NoReflexive()
    {
        var r = Play(1102, 2, 0, (q, run) => q.Min == 0 && q.Max == 2 ? Array.Empty<int>() : new[] { run.Bear });
        Assert.Equal(2, r.Asked.Count);
        Assert.False(r.Events.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.TriggerName.Contains("reflexive")), "no reflexive trigger");
        Assert.Equal(0, Damage(r).Count);
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>An Equipment already on that creature doesn't become attached this way (701.3b): alone, no reflexive trigger.</summary>
    [MtgTest]
    public static void Test_B4_Thorin_AlreadyAttached_DoesNotCount()
    {
        var r = Play(1203, 1, 1, (q, run) => q.Options.All(o => run.Equipment.Contains(o.Id)) ? run.Equipment : q.Max == 1 && q.Min == 0 ? new[] { run.Ox } : new[] { run.Bear });
        Assert.False(r.Events.OfType<AttachedEvent>().Any(), "no new attachment");
        Assert.False(r.Events.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.TriggerName.Contains("reflexive")), "no reflexive trigger");
        Assert.Equal(0, Damage(r).Count);
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>One already on the 2/2 and one moved from Thorin's side: one became attached this way, so it triggers; "up to one
    /// target" may choose none: the reflexive trigger resolves and deals no damage. Thorin as the creature: its power (3).</summary>
    [MtgTest]
    public static void Test_B4_Thorin_UpToOne_ChoosesNone_And_ThorinPower()
    {
        var none = Play(1204, 2, 1, (q, run) => q.Options.All(o => run.Equipment.Contains(o.Id)) ? run.Equipment : q.Min == 0 && q.Max == 1 ? Array.Empty<int>() : new[] { run.Bear });
        Assert.Equal(1, none.Events.OfType<TriggerQueuedEvent>().Count(q => q.Trigger.TriggerName.Contains("reflexive")));
        Assert.Equal(0, Damage(none).Count);
        Batch4DamageTests.Done(none.Eng);
        var thorin = Play(1205, 1, 0, (q, run) => q.Options.All(o => run.Equipment.Contains(o.Id)) ? run.Equipment : q.Min == 0 && q.Max == 1 ? new[] { run.Ox } : new[] { run.Thorin });
        var dmg = Damage(thorin).Single();
        Assert.Equal((thorin.Thorin, 3, (int?)thorin.Ox), (dmg.SourceObjectId, dmg.Amount, dmg.RecipientObjectId));
        Batch4DamageTests.Done(thorin.Eng);
    }

    /// <summary>The answers are checked: more than Max, or the same target twice, is refused.</summary>
    [MtgTest]
    public static void Test_B4_Thorin_GroupAnswerChecked()
    {
        bool checkedOnce = false;
        var r = Play(1106, 2, 0, (q, run) =>
        {
            if (!checkedOnce && q.Max == 2)
            {
                checkedOnce = true;
                var dup = new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, run.Equipment[0]), new Target(TargetType.Permanent, run.Equipment[0])));
                Assert.False(run.Eng.SubmitDecision(dup).Ok, "a target twice");
                var three = new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, run.Equipment[0]), new Target(TargetType.Permanent, run.Equipment[1]), new Target(TargetType.Permanent, run.Bear)));
                Assert.False(run.Eng.SubmitDecision(three).Ok, "more than Max");
            }
            return q.Max == 2 ? new[] { run.Equipment[0] } : q.Max == 1 && q.Min == 0 ? new[] { run.Ox } : new[] { run.Bear };
        });
        Assert.True(checkedOnce);
        Assert.Equal(1, Damage(r).Count);
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>Ablation: without the reflexive trigger, attaching two deals no damage (pins that the damage comes from 603.12).</summary>
    [MtgTest]
    public static void Test_B4_Thorin_Ablation_NoReflexive()
    {
        GameEngine.TestThorinAblation = GameEngine.ThorinAblation.NoReflexive;
        try
        {
            var r = Play(1202, 2, 0, (q, run) => q.Options.All(o => run.Equipment.Contains(o.Id)) ? run.Equipment : q.Max == 1 && q.Min == 0 ? new[] { run.Ox } : new[] { run.Bear });
            Assert.Equal(0, Damage(r).Count);
        }
        finally { GameEngine.TestThorinAblation = GameEngine.ThorinAblation.None; }
    }
}
