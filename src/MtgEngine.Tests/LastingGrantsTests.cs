using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.LastingCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"That creature gains bushido 1 and becomes a Samurai in addition to its other creature types" (611.2a, 205.1b, 702.45, D106): Sensei Golden-Tail. [wotc] = a Wizards ruling with its date.</summary>
public static class LastingGrantsTests
{
    private static void Train(GameEngine eng, int sensei, int target)
    {
        PassTo(eng, 0); if (O(eng, sensei).Tapped) eng.TestFact(new ObjectTappedEvent(0, sensei, false)); TestHelpers.TapAllLands(eng, 0); Ok(ActivatedAbilityTests.Act(eng, 0, sensei, 0, target: target)); Settle(eng);
    }
    private static int Counters(GameEngine eng, int id) => NamedCounters.CountOf(O(eng, id), "training");
    private static int Pumps(GameEngine eng, int id) => eng.Log.OfType<TriggerPlacedEvent>().Count(t => t.SourceObjectId == id);

    [MtgTest]
    public static void Test_Sensei_LoadsAndSaysItsText()
        => LoadsAndSays(SenseiFile, "{1}{W}, {T}: Put a training counter on target creature. That creature gains bushido 1", "becomes a Samurai in addition to its other creature types", "Activate only as a sorcery.");

    [MtgTest]
    public static void Test_LastingGrants_NearMisses_Refused()
    {
        string t = "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", all = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addCounters\",\"kind\":\"training\",\"count\":1," + t + "},{\"node\":\"grantAbility\",\"ability\":{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":1},\"duration\":\"indefinite\"," + t
            + "},{\"node\":\"changeTypes\",\"addSubtypes\":[\"Samurai\"],\"duration\":\"indefinite\"," + t + "}]}";
        Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + C("y_ok", "Creature", "{1}", Body("Fox", 1, 1, ",\"abilities\":[" + all + "]")) + "]}").All.First().Supported, "as Sensei has it");
        Refused(("this turn", all.Replace("indefinite", "untilEndOfTurn")), ("a +1/+1 counter", all.Replace("training", "p1p1")), ("another ability", all.Replace("bushido\",\"n\":1", "myriad\"")), ("an artifact type", all.Replace("Samurai", "Equipment")), ("no type", all.Replace("[\"Samurai\"]", "[]")),
            ("on each creature", all.Replace("\"mode\":\"target\"", "\"mode\":\"each\"")), ("a trigger", all.Replace("activated\",\"costs\":[{\"cost\":\"tap\"}]", "triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}}")));
    }

    /// <summary>205.1b, 611.2a, 702.45b; [wotc] 2004-12-01: the counter, the added type and bushido; twice: two counters and two triggers; without the counters, without Sensei and turns later all of it stays. "For each point of bushido it has" counts what was given.</summary>
    private static void Trained()
    {
        var eng = Play(106310, 2, new[] { (0, Sensei), (0, Bear), (0, "takeno"), (1, "z_wall") }); int s = One(eng, Sensei, 0), b = One(eng, Bear, 0); Assert.Equal((2, 2), PT(eng, b), "before");
        Train(eng, s, b); Assert.Equal((1, "Bear,Samurai", (3, 3)), (Counters(eng, b), string.Join(",", Subs(eng, b)), PT(eng, b)), "once: Takeno gives +1/+1 for the point of bushido");
        Rested(eng); Train(eng, s, b); Assert.Equal((2, "Bear,Samurai", (4, 4)), (Counters(eng, b), string.Join(",", Subs(eng, b)), PT(eng, b)), "twice"); eng.TestFact(NamedCounters.Changed(O(eng, b), "training", 0)); eng.TestMoveObject(s, Zone.Graveyard); Settle(eng); Rested(eng);
        Assert.Equal((0, (4, 4)), (Counters(eng, b), PT(eng, b)), "without counters and without Sensei"); Attacks(eng, 0, (b, 1)); Blocks(eng, 1, (One(eng, "z_wall", 1), b)); LeaveForced.Until(eng, e => Pumps(e, b) == 2 && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty);
        Assert.Equal((6, 6), PT(eng, b), "blocked: each bushido triggers"); Settle(eng); Done(eng); eng.TestMoveObject(b, Zone.Graveyard); Settle(eng); Assert.False(eng.State.ContinuousEffects.Any(e => e.Origin == "resolution" && e.Duration == "indefinite"), "nothing of it is kept once the creature is gone"); Done(eng);
    }
    [MtgTest]
    public static void Test_Sensei_Trains() { Trained(); EffectHooks.TestNoGrantedAbilities = true; try { B1ProtectionTests.Fails(Trained, "no bushido given"); } finally { EffectHooks.TestNoGrantedAbilities = false; } }

    /// <summary>608.2b: the target gone in response: nothing. 602.5d: only as a sorcery. 701.15a: a goaded creature that becomes a Samurai stays goaded. 702.73a: a changeling that becomes a Samurai is still every creature type.</summary>
    [MtgTest]
    public static void Test_Sensei_OtherCases()
    {
        var eng = Play(106320, 2, new[] { (0, Sensei), (0, Bear), (0, Mauler), (0, "y_dwarves") }, "y_free"); int s = One(eng, Sensei, 0), b = One(eng, Bear, 0), m = One(eng, Mauler, 0); TestHelpers.TapAllLands(eng, 0); Ok(ActivatedAbilityTests.Act(eng, 0, s, 0, target: b)); eng.TestMoveObject(b, Zone.Graveyard); int n = eng.State.ContinuousEffects.Length; Settle(eng); Assert.Equal(n, eng.State.ContinuousEffects.Length, "nothing");
        Rested(eng); eng.TestFact(new PermanentGoadedEvent(0, m, 1)); Train(eng, s, m); Assert.True(O(eng, m).GoadedBy != 0 && Changeling.Has(Subs(eng, m), "Samurai") && Changeling.Has(Subs(eng, m), "Dwarf"), "still goaded, still every type"); Assert.Equal((3, 3), PT(eng, m), "a Dwarf");
        Rested(eng); CastFree(eng, 0, "y_free"); TestHelpers.TapAllLands(eng, 0); Assert.False(eng.SubmitDecision(new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, 0, PriorityActionType.ActivateAbility, s, 0)).Ok, "not with a spell on the stack"); Settle(eng); Done(eng);
    }
}
