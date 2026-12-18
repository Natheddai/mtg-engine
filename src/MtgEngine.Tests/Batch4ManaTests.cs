using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 Treasures (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §8; 111.10a, 113.10, 605.1a, 115.10). Goldspan Dragon:
/// "Flying, haste. Whenever Goldspan Dragon attacks or becomes the target of a spell, create a Treasure token. Treasures you control have
/// '{T}, Sacrifice this artifact: Add two mana of any one color.'" Trigger `by {of: spell}` with orOn becomesTarget, a granted mana
/// ability, and the grantAffected selector. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4ManaTests
{
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    internal static readonly string Goldspan = Card("b4_goldspan", "{3}{R}{R}", "\"Creature\"", "\"subtypes\":[\"Dragon\"],\"power\":4,\"toughness\":4,\"keywords\":[\"flying\",\"haste\"],\"abilities\":["
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true},\"orOn\":[\"becomesTarget\"],\"by\":{\"of\":\"spell\"}},"
        + "\"effects\":[{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]},"
        + "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"subtypes\":[\"Treasure\"]},\"duration\":\"whileSourceRemains\","
        + "\"ability\":{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],"
        + "\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"orColors\":[\"U\",\"B\",\"R\",\"G\"],\"amount\":2,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}}]");
    internal static readonly string Nudge = Card("b4_nudge", "{R}", "\"Instant\"", "\"text\":\"\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":0,"
        + "\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}");
    internal static readonly string Tower = Card("b4_tower", "", "\"Land\"", "\"text\":\"\",\"abilities\":["
        + "{\"kind\":\"static\",\"static\":\"noMaximumHandSize\",\"affected\":{\"of\":\"player\",\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"},"
        + "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"color\":\"C\",\"amount\":1}]}]");
    internal static readonly string[] All = { Goldspan, Nudge, Tower };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All.Concat(DslLoader.LoadFromJson(Batch4DamageTests.Doc(Batch4DamageTests.RedPinger)).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);
    private static List<int> Treasures(GameEngine eng, int p)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].ControllerIndex == p && eng.State.Objects[x].IsToken && eng.State.Objects[x].DefinitionId.Contains("::token::", StringComparison.Ordinal)).ToList();

    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, params string[] hand)
    {
        var boards = new List<(int, string[])> { (0, mine) };
        if (theirs.Length > 0) boards.Add((1, theirs));
        var eng = CostModifierTests.SetupWith(Db(), 2, seed, boards.ToArray(), hand.Select(h => (0, h)).ToArray());
        foreach (var h in hand) TestHelpers.DrawUntilHas(eng, 0, h);
        int t = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t);
        return eng;
    }
    private static void Resolve(GameEngine eng)
    {
        for (int i = 0; i < 30 && (!eng.State.Stack.IsEmpty || eng.Pending is not PriorityActionRequest); i++)
        {
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
    }

    [MtgTest]
    public static void Test_B4_Goldspan_Loader_VersionGate_Sentences()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Goldspan)).All.First(x => x.Id == "b4_goldspan");
        Assert.True(d.Supported, "Goldspan loads: " + d.UnsupportedReason);
        var text = Describe.Card(d, Db());
        Assert.Contains(text, "Whenever b4_goldspan attacks or becomes the target of a spell, create a Treasure token.");
        Assert.Contains(text, "Treasures you control have \"{T}, Sacrifice this artifact: Add two mana of any one color.\"");
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Goldspan).Replace("\"" + Batch4DamageTests.V + "\"", "\"0.27\"")).All.First(x => x.Id == "b4_goldspan");
        Assert.False(old.Supported, "Goldspan needs a v0.28 file");
        // `by` names a spell, an ability or a player: of card / permanent is refused.
        var bad = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Goldspan.Replace("\"by\":{\"of\":\"spell\"}", "\"by\":{\"of\":\"permanent\"}"))).All.First(x => x.Id == "b4_goldspan");
        Assert.False(bad.Supported, "by of permanent: refused");
    }

    /// <summary>508.1m / 603.2: Goldspan attacks: its trigger makes a Treasure for its controller (111.10a).</summary>
    [MtgTest]
    public static void Test_B4_Goldspan_Attack_MakesTreasure()
    {
        var eng = Setup(42311, new[] { "b4_goldspan" }, Array.Empty<string>());
        int g = One(eng, "b4_goldspan", 0);
        for (int i = 0; i < 400 && !(eng.State.Step == TurnStep.DeclareAttackers && eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest && eng.Log.OfType<TokenCreatedEvent>().Any()); i++)
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar when dar.PlayerIndex == 0:
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(g, 1))))); break;
                case PriorityActionRequest pr: LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        Assert.Equal(1, Treasures(eng, 0).Count, "one Treasure from the attack");
        Batch4DamageTests.Done(eng);
    }

    private static (GameEngine Eng, int Gold) TargetedBySpellThenAbility()
    {
        var eng = Setup(42311, new[] { "b4_goldspan", "b4_redping" }, Array.Empty<string>(), "b4_nudge");
        int g = One(eng, "b4_goldspan", 0), ping = One(eng, "b4_redping", 0);
        int casts0 = eng.Log.OfType<SpellCastEvent>().Count();
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b4_nudge"), g);
        if (eng.Pending is ManaSourcesRequest ms) LeaveForced.Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        if (eng.Pending is ManaPaymentRequest mp) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        Assert.True(eng.Log.OfType<SpellCastEvent>().Count() > casts0, "cast: pending " + eng.Pending?.GetType().Name);
        Resolve(eng);
        Assert.Equal(1, Treasures(eng, 0).Count, "a spell targeting Goldspan: one Treasure");
        var r = ActivatedAbilityTests.Act(eng, 0, ping, 0, g);
        Assert.True(r.Ok, "the pinger targets Goldspan: " + r.Rejection);
        Resolve(eng);
        return (eng, g);
    }

    /// <summary>115.10 / the card's Oracle wording: an ability targeting Goldspan makes no Treasure, a spell does.</summary>
    [MtgTest]
    public static void Test_B4_Goldspan_SpellTargets_AbilityDoesNot()
    {
        var (eng, _) = TargetedBySpellThenAbility();
        Assert.Equal(1, Treasures(eng, 0).Count, "an ability targeting Goldspan: still one Treasure");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_Goldspan_Ablation_BySpellIgnored_Fails()
    {
        GameEngine.TestB4BySpellIgnored = true;
        try
        {
            var (eng, _) = TargetedBySpellThenAbility();
            Assert.Equal(2, Treasures(eng, 0).Count, "ablation: the ability counts as a spell");
        }
        finally { GameEngine.TestB4BySpellIgnored = false; }
    }

    /// <summary>113.10 / 605.1a: under Goldspan a Treasure has its own one-mana ability and the granted two-mana one; the granted one
    /// adds two mana of the one chosen colour and sacrifices the Treasure.</summary>
    [MtgTest]
    public static void Test_B4_Goldspan_Treasure_TwoManaOfOneColor()
    {
        var (eng, _) = TargetedBySpellThenAbility();
        int tr = Treasures(eng, 0).Single();
        var pr = (PriorityActionRequest)eng.Pending!;
        var offers = pr.Available.Where(a => a.CardObjectId == tr && a.Type is PriorityActionType.ActivateAbility or PriorityActionType.ActivateManaAbility).ToList();
        Assert.Equal(2, offers.Count, "the printed and the granted mana ability: " + string.Join(",", offers.Select(o => o.Type + "#" + o.AbilityIndex)));
        var granted = offers.OrderBy(o => o.AbilityIndex).Last();
        Assert.True(granted.IsManaAbility, "the granted ability is a mana ability (605.1a)");
        int red0 = eng.State.Players[0].Mana.Red;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, granted.Type, tr, granted.AbilityIndex)));
        Assert.True(eng.Pending is ManaChoiceRequest, "one colour choice: " + eng.Pending?.GetType().Name);
        var mc = (ManaChoiceRequest)eng.Pending!;
        Assert.Equal(2, mc.Amount, "two mana of the chosen colour");
        LeaveForced.Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, mc.Options.IndexOf(ManaColor.Red))));
        Assert.Equal(red0 + 2, eng.State.Players[0].Mana.Red, "{R}{R} added");
        Assert.False(eng.State.Battlefield.Contains(tr), "the Treasure was sacrificed");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_ReliquaryTower_Loader_VersionGate_Sentence()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Tower)).All.Single();
        Assert.True(d.Supported, "Reliquary Tower loads: " + d.UnsupportedReason);
        Assert.Contains(Describe.Card(d, Db()), "You have no maximum hand size.");
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Tower).Replace("\"" + Batch4DamageTests.V + "\"", "\"0.27\"")).All.Single();
        Assert.False(old.Supported, "Reliquary Tower needs a v0.28 file");
        // The player "you" is a rule static's word only: a layer static affecting a player is still refused.
        var bad = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Tower.Replace("\"static\":\"noMaximumHandSize\"", "\"static\":\"grantKeyword\",\"keyword\":\"flying\""))).All.Single();
        Assert.False(bad.Supported, "grantKeyword to a player: refused");
    }

    /// <summary>Seat 0 plays Reliquary Tower, then passes its turns without playing anything: returns its hand size at its third later
    /// main phase and whether it was ever asked to discard in cleanup.</summary>
    private static (int Hand, bool Discarded, GameEngine Eng) TowerTurns()
    {
        var eng = Setup(42313, Array.Empty<string>(), Array.Empty<string>(), "b4_tower");
        var pr0 = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr0.RequestId, 0, PriorityActionType.PlayLand, TestHelpers.HandCardOf(eng, 0, "b4_tower"))));
        bool discarded = false; int mains = 0, turn = eng.State.TurnNumber;
        for (int i = 0; i < 6000 && mains < 3; i++)
        {
            if (eng.Pending is DiscardRequest { PlayerIndex: 0 }) discarded = true;
            if (eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && eng.State.Step == TurnStep.Main1 && eng.State.ActivePlayer == 0 && eng.State.TurnNumber != turn)
            { mains++; turn = eng.State.TurnNumber; if (mains == 3) break; }
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else if (eng.Pending is DeclareAttackersRequest dar) LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, ImmutableArray<AttackAssignment>.Empty)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        Assert.Equal(3, mains, "three more of seat 0's turns");
        return (eng.State.Players[0].Hand.Length, discarded, eng);
    }

    /// <summary>402.2, 514.1: with Reliquary Tower seat 0 keeps more than seven cards through cleanup.</summary>
    [MtgTest]
    public static void Test_B4_ReliquaryTower_KeepsEightPlus()
    {
        var (hand, discarded, eng) = TowerTurns();
        Assert.True(hand > 7, $"more than seven cards kept: {hand}");
        Assert.False(discarded, "never asked to discard");
        Batch4DamageTests.Done(eng);
    }

    [MtgTest]
    public static void Test_B4_ReliquaryTower_Ablation_HandSizeIgnored_Fails()
    {
        GameEngine.TestNoHandSizeRule = true;
        try
        {
            var (hand, discarded, _) = TowerTurns();
            Assert.True(discarded && hand <= 8, $"ablation: cleanup discards to seven (hand {hand} at main 1, after its draw)");
        }
        finally { GameEngine.TestNoHandSizeRule = false; }
    }
}
