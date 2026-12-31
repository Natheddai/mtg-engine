// O-87 (D125; ruling ENGINE-2026-12-31-instead-chains): three or more effects that each replace the same event, so that one question of order (616.1) leads to another (616.1f).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using Abl = MtgEngine.GameEngine.InsteadChainAblation;

namespace MtgEngine.Tests;

/// <summary>"If you control three Boon Reflections, you'll gain eight times the original amount" and "If you have three [Thought Reflections], you'll draw eight times the number of cards" (Wizards,
/// 2020-08-07). The cards are simplified ones with made-up names. Every scenario ends with a valid state and an equal replay, and with the effect's own last part run once.</summary>
public static class InsteadChainTests
{
    private static string Card(string id, string types, string rest) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]" + rest + "}";
    private static string Body(string id, string ability, string more = "", int power = 1) => Card(id, "\"Creature\"", ",\"power\":" + power + ",\"toughness\":9" + more + ",\"abilities\":[" + ability + "]");
    private static string Instead(string what, string does) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + what + "\",\"scope\":\"you\"},\"instead\":{" + does + "},\"duration\":\"indefinite\"}";
    private static string Spell(string id, string effect) => Card(id, "\"Sorcery\"", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + effect + "]}");
    private const string Gain3 = "{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":3}";
    private static readonly string[] Cards =
    {
        Body("ic_boon", Instead("lifeGain", "\"node\":\"gainLife\",\"mode\":\"double\"")), Body("ic_five", Instead("lifeGain", "\"node\":\"gainLife\",\"amount\":5")),
        Body("ic_thought", Instead("draw", "\"node\":\"draw\",\"amount\":2")), Body("ic_study", Instead("damage", "\"node\":\"draw\",\"amount\":2")),
        Body("ic_gift", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"amount\":3}]}"),
        Body("ic_well", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"gainLife\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"amount\":3}]}"),
        Body("ic_link", "", ",\"keywords\":[\"lifelink\"]", 3), Body("ic_plain", ""),
        Spell("ic_gain", Gain3), Spell("ic_draw1", "{\"node\":\"draw\",\"target\":\"you\",\"count\":1}"), Spell("ic_draw2", "{\"node\":\"draw\",\"target\":\"you\",\"count\":2}"),
        Spell("ic_storm", "{\"node\":\"damage\",\"target\":\"eachPlayer\",\"amount\":3}"),
    };
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in B1ProtectionTests.Db().All) all.TryAdd(d.Id, d);
        foreach (var card in Cards) foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + (card.Contains("ic_gift") || card.Contains("ic_well") ? "0.43" : "0.3") + "\",\"cards\":[" + card + "]}").All) { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    /// <summary>Player 0 has these permanents; the spells are in every deck.</summary>
    private static GameEngine Board(params string[] mine)
        => BoardOn(Db(), 41, new[] { 0, 0, 0 }, mine.Select(id => (0, id)).ToArray(), new[] { "ic_gain", "ic_draw1", "ic_draw2", "ic_storm", "ic_gift" });
    private static string[] Many(int n, string id, params string[] more) => Enumerable.Repeat(id, n).Concat(more).ToArray();

    /// <summary>Answers and passes until the stack is empty; <paramref name="order"/> gives the n-th question's order. Returns how many questions of order came.</summary>
    private static int Finish(GameEngine eng, Func<int, ImmutableArray<int>, ImmutableArray<int>>? order = null, Action<int>? before = null, int most = 400)
    {
        bool auto = TestHelpers.AutoAnswerReplacementOrder; TestHelpers.AutoAnswerReplacementOrder = false; int asked = 0;
        try
        {
            for (int i = 0; ; i++)
            {
                if (i > most) throw new Exception("it never finishes");
                if (eng.State.IsGameOver) return asked;
                switch (eng.Pending)
                {
                    case ReplacementOrderRequest r:
                        before?.Invoke(asked); if (!ReferenceEquals(eng.Pending, r)) { asked++; continue; }
                        Ok(eng.SubmitDecision(new ReplacementOrderResponse(r.RequestId, r.PlayerIndex, order?.Invoke(asked, r.CandidateReplacementIds) ?? r.CandidateReplacementIds))); asked++; break;
                    case PriorityActionRequest p when eng.State.Stack.IsEmpty: return asked;
                    case PriorityActionRequest p: Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); break;
                    default: TestHelpers.AutoHandleNonPriority(eng); break;
                }
            }
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = auto; }
    }
    private static void Cast(GameEngine eng, string id, int by = 0)
    {
        int h = Put(eng, by, id, Zone.Hand); if (by != 0) LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, by, true)); else PassTo(eng, 0);
        TestHelpers.Cast(eng, by, h);
    }
    private static void Done(GameEngine eng, string card, int resolved = 1)
    {
        Assert.Equal(resolved, eng.Log.OfType<SpellResolvedEvent>().Count(e => eng.Log.OfType<SpellCastEvent>().Any(c => c.StackId == e.StackId && c.DefinitionId == card)), $"{card} resolves once");
        CostModifierTests.Finish(eng);
    }
    private static int Life(GameEngine eng, int p = 0) => eng.State.Players[p].Life;
    private static int Drawn(GameEngine eng, int from) => eng.Log.Skip(from).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
    private static void Without(Abl fix, Action run) { GameEngine.TestInsteadChainAblation = fix; try { run(); } finally { GameEngine.TestInsteadChainAblation = Abl.None; } }

    /// <summary>Boon Reflection, Wizards 2020-08-07: two give four times as much, three eight times, four sixteen. Close to the engine's ceiling of one billion (D120) it stops there and still resolves once.</summary>
    [MtgTest] public static void Test_Chain_LifeDoublers()
    {
        foreach (var (n, want) in new[] { (1, 6), (2, 12), (3, 24), (4, 48) })
        {
            var eng = Board(Many(n, "ic_boon")); eng.TestSetLife(0, 20); Cast(eng, "ic_gain"); Finish(eng);
            Assert.Equal(20 + want, Life(eng), $"{n} doublers"); Done(eng, "ic_gain");
        }
        var top = Board(Many(3, "ic_boon")); top.TestSetLife(0, Numbers.Max - 10); Cast(top, "ic_gain"); Finish(top);
        Assert.Equal(Numbers.Max, Life(top)); Done(top, "ic_gain");
        Without(Abl.TailLost, () =>
        {
            var eng = Board(Many(3, "ic_boon")); eng.TestSetLife(0, 20); Cast(eng, "ic_gain"); string what = "finished";
            try { Finish(eng, most: 60); } catch (Exception e) { what = e.Message; }
            Assert.Equal("it never finishes", what, "ablation: the spell loses its last part and resolves again and again");
        });
    }

    /// <summary>Thought Reflection, Wizards 2020-08-07: with three, eight cards for one and sixteen for two; each replacement is applied once to each draw it started from (614.5).</summary>
    [MtgTest] public static void Test_Chain_DrawDoublers()
    {
        foreach (var (n, card, want) in new[] { (2, "ic_draw1", 4), (3, "ic_draw1", 8), (3, "ic_draw2", 16) })
        {
            var eng = Board(Many(n, "ic_thought")); Cast(eng, card); int from = eng.Log.Count; Finish(eng);
            Assert.Equal(want, Drawn(eng, from), $"{n} doublers, {card}"); Done(eng, card);
        }
        Without(Abl.ExclusionsLost, () =>
        {
            var eng = Board(Many(3, "ic_thought")); Cast(eng, "ic_draw1"); int from = eng.Log.Count, cards = eng.State.Players[0].Library.Length; Finish(eng, most: 4000);
            Assert.True(Drawn(eng, from) > 8, $"ablation: the same effects apply again ({Drawn(eng, from)} of {cards} cards)");
        });
    }

    /// <summary>A loop inside a loop: "3 damage to each player", where player 0 draws two cards instead of being dealt damage and has two draw doublers. Eight cards, and each other player is dealt the 3 once.</summary>
    [MtgTest] public static void Test_Chain_DrawsInsideDamageToEach()
    {
        (int Cards, int One, int Two, GameEngine Eng) Storm() { var eng = Board(Many(2, "ic_thought", "ic_study")); Cast(eng, "ic_storm"); int from = eng.Log.Count, a = Life(eng, 1), b = Life(eng, 2); Finish(eng, most: 4000); return (Drawn(eng, from), a - Life(eng, 1), b - Life(eng, 2), eng); }
        var (cards, one, two, eng) = Storm();
        Assert.Equal(8, cards); Assert.True(one == 3 && two == 3, $"the others: {one} and {two}"); Done(eng, "ic_storm");
        Without(Abl.InnerRestLost, () => Assert.Equal(4, Storm().Cards, "ablation: the draws still waiting are forgotten"));
    }

    /// <summary>Not from a spell: a triggered ability, an activated one, and combat damage (510.2), where each attacker's damage waits for the questions of the one before. The life that lifelink gives is part of the
    /// damage event here and isn't doubled, as before (O-88).</summary>
    [MtgTest] public static void Test_Chain_OtherSources()
    {
        var gift = Board(Many(3, "ic_boon")); gift.TestSetLife(0, 20); Cast(gift, "ic_gift"); Finish(gift);
        Assert.Equal(44, Life(gift), "a triggered ability"); CostModifierTests.Finish(gift);

        var well = Board(Many(3, "ic_boon", "ic_well")); well.TestSetLife(0, 20); int w = One(well, "ic_well", 0);
        Ok(well.SubmitDecision(new PriorityActionResponse(well.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, w, 0))); Finish(well);
        Assert.Equal(44, Life(well), "an activated ability"); Assert.Equal(1, well.Log.OfType<AbilityActivatedEvent>().Count()); CostModifierTests.Finish(well);

        // Player 1 attacks: two creatures at player 0, who draws two cards instead of each one's damage and has two draw doublers, and one at player 2.
        var war = BoardOn(Db(), 43, new[] { 0, 0, 0 }, new[] { (0, "ic_thought"), (0, "ic_thought"), (0, "ic_study"), (1, "ic_plain"), (1, "ic_plain"), (1, "ic_link") }, Array.Empty<string>());
        war.TestSetLife(1, 20); war.TestSetLife(2, 20); var two = All(war, "ic_plain", 1); int last = One(war, "ic_link", 1);
        LeaveForced.Until(war, e => e.Pending is DeclareAttackersRequest { PlayerIndex: 1 } d && d.LegalAttackers.Length == 3);
        Ok(war.SubmitDecision(new DeclareAttackersResponse(war.Pending!.RequestId, 1, ImmutableArray.Create(new AttackAssignment(two[0], 0), new AttackAssignment(two[1], 0), new AttackAssignment(last, 2)))));
        int from = war.Log.Count;
        for (int i = 0; i < 200 && war.State.Step != TurnStep.Main2; i++)
            if (war.Pending is ReplacementOrderRequest r) Ok(war.SubmitDecision(new ReplacementOrderResponse(r.RequestId, r.PlayerIndex, r.CandidateReplacementIds)));
            else if (war.Pending is PriorityActionRequest p) Ok(war.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else if (war.Pending is DeclareBlockersRequest bl) Ok(war.SubmitDecision(new DeclareBlockersResponse(bl.RequestId, bl.PlayerIndex, ImmutableArray<BlockAssignment>.Empty)));
            else TestHelpers.AutoHandleNonPriority(war);
        Assert.Equal(16, Drawn(war, from), "eight cards for each of the two"); Assert.Equal(17, Life(war, 2), "the third attacker's damage, once"); Assert.Equal(23, Life(war, 1), "and its lifelink");
        CostModifierTests.Finish(war);
    }

    /// <summary>800.4a: the player who is asked leaves at the second question. What the spell still had to do for the others happens, once.</summary>
    [MtgTest] public static void Test_Chain_LeavingAtTheSecondQuestion()
    {
        foreach (var mine in new[] { Many(3, "ic_thought", "ic_study"), Many(2, "ic_thought", "ic_study") })
        {
            var eng = Board(mine); Cast(eng, "ic_storm", 1); int a = Life(eng, 1), b = Life(eng, 2); bool left = false;
            Finish(eng, before: n => { if (n == 1) { eng.LeavePlayer(0); left = true; } });
            Assert.True(left && eng.State.Players[0].HasLeft, "setup: a second question came, and they left");
            Assert.True(a - Life(eng, 1) == 3 && b - Life(eng, 2) == 3, $"the others were dealt {a - Life(eng, 1)} and {b - Life(eng, 2)}"); Done(eng, "ic_storm");
        }
    }

    /// <summary>616.1, 616.1f: two doublers and one "you gain 5 life instead": the player's order decides, 5, 10 or 20.</summary>
    [MtgTest] public static void Test_Chain_TheOrderIsThePlayers()
    {
        var got = new SortedSet<int>();
        for (int k = 0; k < 24; k++)
        {
            var eng = Board("ic_boon", "ic_boon", "ic_five"); eng.TestSetLife(0, 20); Cast(eng, "ic_gain");
            Finish(eng, (n, ids) => { var l = ids.ToList(); var o = ImmutableArray.CreateBuilder<int>(); int pick = n == 0 ? k % 6 : k / 6; while (l.Count > 0) { o.Add(l[pick % l.Count]); l.RemoveAt(pick % l.Count); pick /= l.Count + 1; } return o.ToImmutable(); });
            got.Add(Life(eng) - 20); Done(eng, "ic_gain");
        }
        Assert.Equal("5 10 20", string.Join(" ", got));
    }
}
