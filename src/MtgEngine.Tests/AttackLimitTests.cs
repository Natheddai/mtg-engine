using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"No more than one creature can attack [her] each combat" (508.1c; D108, The Eternal Wanderer), alone and with goad (508.1d): the first limit that creatures share.</summary>
public static class AttackLimitTests
{
    private static string Id(GameEngine eng, int id) => eng.Cards.Get(O(eng, id).DefinitionId).Id;

    /// <summary>Two at her is refused and the same question stands; one at her and one at her controller is fine; another combat counts afresh, and so does a second Wanderer.</summary>
    [MtgTest]
    public static void Test_AttackLimit_OneEachCombat()
    {
        Holds(Planeswalkers.Ablation.LimitIgnored, () =>
        {
            var eng = Play(108110, 2, new[] { (0, Bear), (0, "z_big"), (1, Wanderer), (1, W5) }); int a = One(eng, Bear, 0), b = One(eng, "z_big", 0), w = One(eng, Wanderer, 1), other = One(eng, W5, 1);
            var q = Declares(eng, 0); Assert.Equal((1, null, true), (q.LegalAttackers[0].Planeswalkers!.Value.Single(x => x.ObjectId == w).MaxAttackers, q.LegalAttackers[0].Planeswalkers!.Value.Single(x => x.ObjectId == other).MaxAttackers, q.MustAttackTogether == null), "the request says it");
            No(Tries(eng, To(eng, a, w), To(eng, b, w)), "508.1c", "two at her"); Assert.True(ReferenceEquals(q, eng.Pending), "the same question"); Sends(eng, To(eng, a, w), At(b, 1)); AfterCombat(eng); Assert.Equal((3, 15), (Loyal(eng, w), Life(eng, 1)), "one at her, one at the player");
            Rested(eng); Sends(eng, To(eng, a, w), To(eng, b, other)); AfterCombat(eng); Assert.Equal((1, -1), (Loyal(eng, w), Loyal(eng, other)), "one at each planeswalker"); Rested(eng); Sends(eng, To(eng, b, w)); AfterCombat(eng); Assert.Equal(-1, Loyal(eng, w), "the next combat"); Done(eng);
        });
    }

    /// <summary>508.1d: two goaded creatures and only she can be attacked for free: one of them must, either one, and then the other may stay home. With somewhere else that is free both must attack.</summary>
    [MtgTest]
    public static void Test_AttackLimit_Goad()
    {
        // a and b are goaded by player 1; every way to send them: "-" home, "1"/"2" that player, "w" the Wanderer (player 1's).
        void Case(string what, string legal, string together, int places, params (int, string)[] more)
        {
            var ok = new List<string>(); string said = ""; int asked = 0;
            foreach (string x in new[] { "-", "1", "2", "w" })
                foreach (string y in new[] { "-", "1", "2", "w" })
                {
                    var eng = Play(108120, 3, more.Concat(new[] { (0, Bear), (0, "z_big"), (1, Wanderer) }).ToArray()); int a = One(eng, Bear, 0), b = One(eng, "z_big", 0), w = One(eng, Wanderer, 1); foreach (int c in new[] { a, b }) eng.TestFact(new PermanentGoadedEvent(0, c, 1));
                    var q = Declares(eng, 0); said = q.MustAttackTogether is { } m ? $"{m.Count} of {string.Join("+", m.Creatures.Select(c => Id(eng, c)))}" : "-"; asked = q.Suggested?.Length ?? 0;
                    if (q.MustAttackTogether != null) Assert.True(q.LegalAttackers.All(o => o.MustAttack == null && o.MustAttackPlaneswalkers == null), "none of them by itself");
                    if (q.Suggested is { } s) { var e2 = eng.TestFork(); Ok(e2.SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, s))); }
                    var with = new[] { (a, x), (b, y) }.Where(p => p.Item2 != "-").Select(p => p.Item2 == "w" ? To(eng, p.Item1, w) : At(p.Item1, p.Item2[0] - '0')).ToArray();
                    if (Tries(eng, with).Ok) ok.Add(x + y);
                }
            Assert.Equal((legal, together, places), (string.Join(" ", ok), said, asked), what);
        }
        Case("only she is free", "-w 11 12 1w 21 22 2w w- w1 w2", "1 of z_two+z_big", 1, (1, Prison), (2, Prison));
        // R-13 (decided by the user, 2026-12-31). Paying to attack a player with one doesn't let the other stay home while she can be attacked for free ("1-", "2-"); once one attacks her, the other would have to pay ("w-").
        GameEngine.TestPayingFreesTheOther = true;
        try { Case("ablation: the count alone", "-1 -2 -w 1- 11 12 1w 2- 21 22 2w w- w1 w2", "1 of z_two+z_big", 1, (1, Prison), (2, Prison)); } finally { GameEngine.TestPayingFreesTheOther = false; }
        Case("player 2 is free too", "22", "-", 2, (1, Prison));
        Case("two planeswalkers, one place each", "11 12 1w 21 22 2w w1 w2", "-", 2, (1, Prison), (2, Prison), (2, Wanderer));
        Case("one of them without a limit", "11 12 1w 21 22 2w w1 w2", "-", 2, (1, Prison), (2, Prison), (2, W5));
    }

    /// <summary>Every other form of the two statics is refused, by the loader and by the oracle that reads the manifest only.</summary>
    [MtgTest]
    public static void Test_WholeStatics_NearMisses_Refused()
    {
        string limit = "{\"kind\":\"static\",\"static\":\"attackLimit\",\"affected\":{\"self\":true},\"moreThan\":1,\"duration\":\"whileSourceRemains\"}", instant = "{\"kind\":\"static\",\"static\":\"loyaltyAtInstantSpeed\",\"affected\":{\"self\":true},\"duration\":\"asLongAs\",\"while\":{\"condition\":\"enteredThisTurn\"}}";
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Says(bool good, string what, string ability, string v = "0.46")
        {
            string card = C("m", "Planeswalker", "{1}", Walker(3, "", ability, L(1, GainN(1)))); bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, v).Supported;
            if (loads != good || says != good) wrong.Add($"{what}: loader {loads}, oracle {says}");
        }
        Says(true, "limit", limit); Says(true, "limit 2", limit.Replace(":1,", ":2,")); Says(true, "instant", instant);
        foreach (var (what, to) in new[] { ("0", limit.Replace(":1,", ":0,")), ("X", limit.Replace(":1,", ":\"X\",")), ("no number", limit.Replace("\"moreThan\":1,", "")), ("of others", limit.Replace("{\"self\":true}", "{\"of\":\"permanent\",\"types\":[\"Planeswalker\"],\"mode\":\"each\"}")), ("until end of turn", limit.Replace("whileSourceRemains", "untilEndOfTurn")),
                     ("limit while", limit.Replace("}", "}").TrimEnd('}') + ",\"while\":{\"condition\":\"enteredThisTurn\"}}"), ("another field", limit.TrimEnd('}') + ",\"defender\":\"you\"}"),
                     ("always", instant.Replace(",\"while\":{\"condition\":\"enteredThisTurn\"}", "").Replace("asLongAs", "whileSourceRemains")), ("another condition", instant.Replace("enteredThisTurn", "yourTurn")), ("instant of others", instant.Replace("{\"self\":true}", "{\"of\":\"permanent\",\"types\":[\"Planeswalker\"],\"mode\":\"each\"}")) }) Says(false, what, to);
        Says(false, "limit v0.45", limit, "0.45"); Says(false, "instant v0.45", instant, "0.45"); Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }
}
