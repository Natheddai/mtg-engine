using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.LastingCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Changeling (702.73, D106): Taurean Mauler. One test names each reader of creature types. Path of Ancestry's reader is in ConvokeTests. [wotc] = a Wizards ruling with its date.</summary>
public static class ChangelingTests
{
    private static void With(Changeling.Ablation a, Action run) { Changeling.Test = a; try { run(); } finally { Changeling.Test = 0; } }
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);

    [MtgTest]
    public static void Test_Mauler_LoadsAndSaysItsText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string json = AuraTests.Shape(MaulerFile), says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json));
        Assert.True(CheckCard.RunJson(json).Contains("\"pass\"", StringComparison.Ordinal), "check-card"); string card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
        Assert.True(oracle.Check(card, "0.46").Supported && !oracle.Check(card, "0.45").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.46\"", "\"0.45\"")).All.First().Supported, "from v0.46");
        foreach (var part in new[] { "Creature — Shapeshifter\n", "Changeling.", "Whenever an opponent casts a spell, you may put a +1/+1 counter on Taurean Mauler." }) Assert.True(says.Contains(part, StringComparison.Ordinal), says);
        // only a card itself has it: nothing gives it
        Refused(("given by a static", "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"changeling\",\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]}}"),
            ("a token with it", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"createToken\",\"name\":\"Shapeshifter\",\"types\":[\"Creature\"],\"keywords\":[\"changeling\"],\"power\":1,\"toughness\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}"));
    }

    /// <summary>205.3m: every creature type and no other subtype; asked for "any creature type", everything that has one.</summary>
    [MtgTest]
    public static void Test_Changeling_CreatureTypesOnly()
    {
        var mark = new[] { "Shapeshifter", Changeling.Every };
        foreach (var t in SubtypeTable.Creature) Assert.True(Changeling.Has(mark, t), t);
        foreach (var t in SubtypeTable.All.Except(SubtypeTable.Creature).Append("@chosen:creatureType")) Assert.False(Changeling.Has(mark, t), t);
        Assert.True(Changeling.Has(new[] { "Dwarf" }, Changeling.Every) && !Changeling.Has(new[] { "Equipment" }, Changeling.Every) && !Changeling.Has(Array.Empty<string>(), Changeling.Every), "any creature type");
        HashSet<string> S(params string[] t) => Changeling.Of(t); Assert.Equal((1, 0, 0, 1, 2), (Changeling.Shares(S(mark), S("Dwarf")), Changeling.Shares(S(mark), S("Equipment")), Changeling.Shares(S("Elf"), S("Dwarf")), Changeling.Shares(S(mark), S(mark)), Changeling.Shares(S("Elf", "Dwarf"), S("Dwarf", "Elf"))), "shares");
        var l = mark.ToList(); Changeling.Remove(l, "Dwarf"); Assert.True(!Changeling.Has(l, "Dwarf") && SubtypeTable.Creature.Where(t => t != "Dwarf").All(t => Changeling.Has(l, t)), "all but the one taken away");
    }

    /// <summary>The battlefield: a static, a spell cast, an entry's chosen type, a permanent that died (its last known types), "shares a creature type with equipped creature" both ways, and nothing for a creature with no type.</summary>
    private static void OnTheBattlefield()
    {
        var eng = Play(106010, 2, new[] { (0, "y_dwarves"), (0, "y_cast"), (0, "y_dies"), (0, Bear), (0, "y_typeless") }, Mauler); int life = Life(eng, 0);
        CastFree(eng, 0, Mauler); Settle(eng); Assert.Equal(life + 1, Life(eng, 0), "a Dwarf spell"); int m = One(eng, Mauler, 0);
        Assert.Equal(((3, 3), (2, 2)), (PT(eng, m), PT(eng, One(eng, Bear, 0))), "each Dwarf gets +1/+1"); Assert.True(eng.ViewFor(1).Battlefield.Single(p => p.ObjectId == m).Subtypes.SequenceEqual(new[] { "Shapeshifter", Changeling.Every }), "what a player sees");
        eng.TestMoveObject(m, Zone.Graveyard); Settle(eng); Assert.Equal(life + 2, Life(eng, 0), "a Dwarf died"); Done(eng);
    }
    [MtgTest] public static void Test_Changeling_ReadByStaticCastAndDies() { OnTheBattlefield(); Fails(() => With(Changeling.Ablation.Unread, OnTheBattlefield), "nobody reads the mark"); }

    private static void Shared()
    {
        var eng = Play(106020, 2, new[] { (0, "kondas_banner"), (0, "y_everyone"), (0, "z_big"), (0, "y_typeless"), (0, Dain) }); int banner = One(eng, "kondas_banner", 0), every = One(eng, "y_everyone", 0), big = One(eng, "z_big", 0), none = One(eng, "y_typeless", 0), dain = One(eng, Dain, 0);
        var was = new[] { every, big, none, dain }.ToDictionary(x => x, x => PT(eng, x)); int Up(int x) => PT(eng, x).Item1 - was[x].Item1;
        Attach(eng, banner, every); Assert.Equal((1, 1, 0, 1), (Up(every), Up(big), Up(none), Up(dain)), "on a changeling without colours: whatever has a creature type");
        Attach(eng, banner, dain); Assert.Equal((1, 0, 0), (Up(every), Up(big), Up(none)), "on a Dwarf: the changeling shares it"); Done(eng);
    }
    [MtgTest] public static void Test_Changeling_KondasBanner() { Shared(); Fails(() => With(Changeling.Ablation.Unread, Shared), "the mark isn't read"); }

    [MtgTest]
    public static void Test_Changeling_ChosenType()
    {
        var eng = Play(106030, 2, new[] { (0, Mauler), (0, Bear) }, "vanquishers_banner"); int id = eng.State.Objects.Values.First(o => o.DefinitionId == "vanquishers_banner" && o.OwnerIndex == 0 && o.Zone != Zone.Battlefield).Id;
        eng.TestMoveObject(id, Zone.Battlefield); Say(eng, "Goblin"); Settle(eng); Assert.Equal(((3, 3), (2, 2)), (PT(eng, One(eng, Mauler, 0)), PT(eng, One(eng, Bear, 0))), "of the chosen type"); Done(eng);
    }

    /// <summary>604.3, 702.73a: in a library and in a graveyard too.</summary>
    private static void Elsewhere()
    {
        var eng = Play(106040, 2, new[] { (0, "haven") }, Mauler, "y_seek", Bear); int dead = Put(eng, 0, Mauler, Zone.Graveyard), bear = Put(eng, 0, Bear, Zone.Graveyard); PassTo(eng, 0);
        TestHelpers.TapAllLands(eng, 0); int haven = One(eng, "haven", 0); if (O(eng, haven).Tapped) eng.TestFact(new ObjectTappedEvent(0, haven, false)); var ab = eng.Cards.Get("haven").Activated!;
        int i = ab.FindIndex(a => a.TargetsRequired > 0); Assert.True(O(eng, bear).Zone == Zone.Graveyard, "setup");
        Ok(eng.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, 0, PriorityActionType.ActivateAbility, haven, i))); var tq = (AbilityTargetsRequest)eng.Pending!; Assert.Equal(dead.ToString(), string.Join(",", tq.Options.Select(o => o.Id)), "a Dragon creature card: not the Bear");
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(tq.RequestId, 0, ImmutableArray.Create(new Target(tq.Options[0].Type, dead))))); Settle(eng); Assert.True(eng.State.Players[0].Hand.Any(x => O(eng, x).DefinitionId == Mauler), "a Dragon creature card in the graveyard");
        CastFree(eng, 0, "y_seek"); LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest || e.State.Stack.IsEmpty); var q = eng.Pending as SearchLibraryRequest ?? throw new Exception("a search is asked");
        Assert.True(q.Eligible.Length > 0 && q.Eligible.All(x => O(eng, x).DefinitionId == Mauler), "a Dwarf or Dragon card in the library"); Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ImmutableArray.Create(q.Eligible[0])))); Settle(eng); Done(eng);
    }
    [MtgTest] public static void Test_Changeling_LibraryAndGraveyard() { Elsewhere(); Fails(() => With(Changeling.Ablation.NotInOtherZones, Elsewhere), "not read in a library"); }

    /// <summary>613.3, layer 6 after layer 4: without abilities it is still every creature type, and has no trigger. 707.2: a token copy is one too.</summary>
    [MtgTest]
    public static void Test_Changeling_LosesAbilities_AndCopied()
    {
        var eng = Play(106050, 2, new[] { (0, "y_dwarves"), (0, Mauler), (0, "y_blank") }); int m = One(eng, Mauler, 0); Assert.Equal((3, 3), PT(eng, m), "still a Dwarf"); Assert.False(Has(eng, m, Keywords.Changeling), "without the ability");
        Done(eng);
        var g = Play(106051, 2, new[] { (0, "y_dwarves"), (0, Mauler), (0, Helm) }); Attach(g, One(g, Helm, 0), One(g, Mauler, 0)); At(g, TurnStep.BeginningOfCombat); Settle(g); int t = Tokens(g, Mauler).Single(); Assert.Equal((3, 3), PT(g, t), "the token is every creature type"); Done(g);
    }

    /// <summary>Taurean Mauler, [wotc] 2024-11-08: the counter comes before the spell resolves and also if that spell is countered; the "may" can be declined; your own spells don't count.</summary>
    [MtgTest]
    public static void Test_Mauler_Grows()
    {
        foreach (bool yes in new[] { true, false })
        {
            var eng = Play(106060, 2, new[] { (0, Mauler) }, "y_free", "z_no"); int m = One(eng, Mauler, 0), mine = CastFree(eng, 0, "y_free"), h = Put(eng, 0, "z_no", Zone.Hand); Assert.True(eng.State.QueuedTriggers.IsEmpty && eng.State.Stack.Length == 1, "not your own spell");
            int theirs = CastFree(eng, 1, "z_no", mine); PassTo(eng, 0); TestHelpers.Cast(eng, 0, h, theirs); LeaveForced.Until(eng, e => e.State.Stack.All(s => s.StackId != theirs)); Assert.Equal(0, O(eng, m).PlusOneCounters, "that spell is countered while the trigger waits");
            May(eng, yes); LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest); Assert.Equal((yes ? 1 : 0, true), (O(eng, m).PlusOneCounters, eng.State.Stack.Any(s => s.StackId == mine)), "one spell of the opponent's; before what is below it"); Settle(eng); Done(eng);
        }
    }
}
