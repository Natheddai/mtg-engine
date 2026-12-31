// PlayerApi 1.37.0 (D121; 608.2d, 601.2b, 706): the choices every player may know, and the effects that depend on one.
using System;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;

public static class PublicChoiceTests
{
    private static string Told(GameEngine eng, int after = -1) => string.Join("\n", eng.Seat(1).PublicChoices(after).Select(c => c.Text));
    private static string Effects(GameEngine eng) => string.Join("\n", (eng.ViewFor(1).ChosenEffects?.ToArray() ?? Array.Empty<ChosenEffectView>()).Select(e => $"{e.Text} [{string.Join(",", e.Affected)}] {e.Kind} {e.Chosen} p{e.Controller}"));
    private static int Last(GameEngine eng) => eng.Log[^1].Seq;
    private static T Until<T>(GameEngine eng) where T : DecisionRequest => (T)LeaveForced.Until(eng, e => e.Pending is T).Pending!;
    private static GameEngine Game(ulong seed, string perms, params string[] spells)
        => BoardOn(TriggerLineTests.Db(), seed, new[] { 6, 0 }, perms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (0, x)).ToArray(), spells);
    /// <summary>A game rebuilt from its log tells the same (I8), and so does reading it a piece at a time.</summary>
    private static void SameFromTheLog(GameEngine eng)
    {
        var all = eng.PublicChoicesAfter(-1);
        for (int cut = -1; cut < eng.Log.Count; cut += 7)
            Assert.True(eng.PublicChoicesAfter(cut).SequenceEqual(all.Where(c => c.Seq > cut)), $"after {cut}: what came later");
        CostModifierTests.Finish(eng); // replay gives the same state
    }

    /// <summary>Brave the Elements: the other player reads the colour, and the creatures show it until the turn ends.</summary>
    [MtgTest] public static void Test_PublicChoice_BraveTheElements()
    {
        foreach (bool forgets in new[] { false, true })
        {
            var eng = Game(21, "b1_hoh b1_boros", "brave_the_elements");
            int hoh = One(eng, "b1_hoh", 0), boros = One(eng, "b1_boros", 0), mark = Last(eng);
            int card = Put(eng, 0, "brave_the_elements", Zone.Hand); PassTo(eng, 0);
            GameEngine.TestPublicChoiceAblation = forgets ? GameEngine.PublicChoiceAblation.EffectForgets : 0;
            try
            {
                TestHelpers.Cast(eng, 0, card); var q = Until<ChooseWordRequest>(eng);
                Assert.Equal("", Told(eng, mark), "nothing chosen yet"); Assert.Equal("", Effects(eng));
                Ok(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, "R")));
                string me = eng.State.Players[0].Name;
                Assert.Equal($"{me} chose red for Brave the Elements.", Told(eng, mark), "the choice");
                if (forgets) { Assert.Equal("", Effects(eng), "ablation: the effect doesn't show it"); continue; }
                Assert.Equal($"Brave the Elements: red was chosen. [{string.Join(",", eng.State.Battlefield.Where(b => b == hoh || b == boros))}] color R p0", Effects(eng), "the effect and its creatures");
                int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.TurnNumber > turn);
                Assert.Equal("", Effects(eng), "gone with the effect (514.2)");
                SameFromTheLog(eng);
            }
            finally { GameEngine.TestPublicChoiceAblation = 0; }
        }
    }

    /// <summary>Three Tree City: the creature type as it enters (614.1c), shown on the land too, and the colour of its mana.</summary>
    [MtgTest] public static void Test_PublicChoice_ThreeTreeCity()
    {
        var eng = Game(22, "", "three_tree_city");
        int land = Put(eng, 0, "three_tree_city", Zone.Hand), mark = Last(eng); LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Players[0].LandsPlayedThisTurn == 0);
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.PlayLand, land)));
        var q = Until<EntryChoiceRequest>(eng); Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, 0, "Goblin")));
        string me = eng.State.Players[0].Name;
        Assert.Equal($"{me} chose Goblin for Three Tree City.", Told(eng, mark));
        Assert.Equal("Goblin", eng.ViewFor(1).Battlefield.Single(p => p.DefinitionId == "three_tree_city").Chosen, "on the land");
        SameFromTheLog(eng);
    }

    /// <summary>A roll (706) names its card, also when a mana ability made it, and X and a mode are told as the spell is put on the stack, not while it could be taken back.</summary>
    [MtgTest] public static void Test_PublicChoice_DiceModesAndX()
    {
        var eng = Game(24, "vexing_puzzlebox"); int box = One(eng, "vexing_puzzlebox", 0), mark = Last(eng); string me = eng.State.Players[0].Name;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        var tap = ((PriorityActionRequest)eng.Pending!).Available.First(a => a.CardObjectId == box && a.IsManaAbility);
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, tap.Type, box, tap.AbilityIndex)));
        if (eng.Pending is ManaChoiceRequest mc) Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, 0)));
        var roll = eng.Log.OfType<DiceRolledEvent>().Last();
        var told = eng.Seat(1).PublicChoices(mark).Single(c => c.Kind == "dice");
        Assert.Equal($"{me} rolled {roll.Results[0]} on a d20 for Vexing Puzzlebox.", told.Text); Assert.Equal((int?)box, told.ObjectId);
        SameFromTheLog(eng);

        foreach (var def in eng.Cards.All.Where(d => d.Supported && d.Modal != null && d.Modal.Modes.Any(m => !m.NeedsTargets) && d.Modal.Least == 1).OrderBy(d => d.Id, StringComparer.Ordinal).Take(1))
        {
            int free = Enumerable.Range(0, def.Modal!.Modes.Length).First(i => !def.Modal.Modes[i].NeedsTargets);
            var item = new CastChoices(ImmutableArray.Create(free), ImmutableArray.Create(ImmutableArray<Target>.Empty), X: 3);
            var g = eng.TestFork(); g.TestLog(new SpellCastEvent(g.Log[^1].Seq + 1, 1, 0, def.Id, -5, ImmutableArray<Target>.Empty) { Choices = item });
            Assert.Equal($"{me} chose for {def.Name}: {Describe.ModeText(def, def.Modal.Modes[free], eng.Cards)}\n{me} chose X = 3 for {def.Name}.", Told(g, g.Log[^1].Seq - 1));
        }
    }

    /// <summary>A preview of an attack that would roll a die leaves no roll in the list (I24); the attack itself does.</summary>
    [MtgTest] public static void Test_PublicChoice_APreviewTellsNothing()
    {
        var eng = Game(26, "strength_testing_hammer grizzly wastes wastes wastes"); int hammer = One(eng, "strength_testing_hammer", 0), bear = One(eng, "grizzly", 0);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, hammer, eng.Cards.Get("strength_testing_hammer").Activated![0].Index)));
        LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest);
        Assert.Equal((int?)bear, EffectHooks.HostOf(eng.State.Objects[hammer], eng.State)?.Id, "setup: the Bears hold it");
        int mark = Last(eng); var attack = ImmutableArray.Create(new AttackAssignment(bear, 1));
        eng.Seat(0).PreviewCombat(new CombatProposal(0, attack, ImmutableArray<BlockAssignment>.Empty, ImmutableArray<BlockerOrderProposal>.Empty));
        Assert.Equal(mark, Last(eng), "nothing recorded"); Assert.Equal("", Told(eng, mark), "nothing told");
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, attack)));
        LeaveForced.Until(eng, e => e.Log.OfType<DiceRolledEvent>().Any());
        Assert.Equal($"{eng.State.Players[0].Name} rolled {eng.Log.OfType<DiceRolledEvent>().Last().Results[0]} on a d6 for Strength-Testing Hammer.", Told(eng, mark));
        SameFromTheLog(eng);
    }

    /// <summary>What is chosen among hidden cards is told to nobody: a discard, a search, a look at a library.</summary>
    [MtgTest] public static void Test_PublicChoice_HiddenStaysHidden()
    {
        static GameEngine Play()
        {
            var eng = BoardOn(TriggerLineTests.Db(), 23, new[] { 4, 4 }, Array.Empty<(int, string)>(), Array.Empty<string>());
            for (int n = 0; n < 600 && !eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is DiscardRequest); n++) { if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); else TestHelpers.AutoHandleNonPriority(eng); }
            return eng;
        }
        var eng = Play();
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is DiscardRequest), "setup: a discard was chosen");
        Assert.Equal("", Told(eng));
        GameEngine.TestPublicChoiceAblation = GameEngine.PublicChoiceAblation.TellsHidden;
        try { Assert.False(Told(eng) == "", "ablation: it would show"); } finally { GameEngine.TestPublicChoiceAblation = 0; }
    }
}
