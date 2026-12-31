using System;
using System.Collections.Generic;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;
using static MtgEngine.Tests.ModesTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>The "can this be cast or activated" check counts mana sources with a spending restriction, for what the restriction
/// allows (106.6; mana abilities are activated while paying, 601.2g). Ruling ENGINE-2026-12-28-restricted-mana-offers.</summary>
public static class RestrictedManaOfferTests
{
    private const string Red1 = ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{R}\"}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}]";
    private static readonly string[] Cards =
    {
        C("d_whelp", "Creature", ",\"subtypes\":[\"Dragon\"],\"power\":1,\"toughness\":1", "{R}"),
        C("d_imp", "Creature", ",\"subtypes\":[\"Devil\"],\"power\":1,\"toughness\":1", "{R}"),
        C("d_dwarf", "Creature", ",\"subtypes\":[\"Dwarf\"],\"power\":1,\"toughness\":1", "{R}{R}"),
        C("d_axe", "Artifact", ",\"subtypes\":[\"Equipment\"]", "{R}{R}"),
        C("d_bear", "Creature", ",\"subtypes\":[\"Bear\"],\"power\":1,\"toughness\":1", "{R}{R}"),
        // The second kind of restriction: "Dragon spells or abilities of Dragons" (Crucible's words, on a plain tap for {R}).
        C("d_hatchery", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},"
            + "\"spendOnly\":{\"cast\":{\"of\":\"spell\",\"subtypes\":[\"Dragon\"]},\"activate\":{\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}}}]}]"),
        C("d_wyrm", "Creature", ",\"subtypes\":[\"Dragon\"],\"power\":1,\"toughness\":1" + Red1, "{3}"),
        C("d_golem", "Creature", ",\"subtypes\":[\"Golem\"],\"power\":1,\"toughness\":1" + Red1, "{3}"),
        C("d_bones", "Creature", ",\"subtypes\":[\"Dragon\"],\"power\":1,\"toughness\":1" + ",\"abilities\":[{\"kind\":\"activated\",\"zone\":\"graveyard\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{R}\"}],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":{\"self\":true}}]}]", "{3}"),
    };

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = ConvokeTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + string.Join(",", Cards) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    /// <summary>No lands: the permanents given are player 0's only sources of mana. The spells are drawn into hand.</summary>
    private static GameEngine Board(ulong seed, string[] perms, params string[] hand)
    {
        var eng = BoardOn(Db(), seed, new[] { 0, 0 }, perms.Select(p => (0, p)).ToArray(), hand);
        return eng;
    }
    private static int Hand(GameEngine eng, string id) { int h = Put(eng, 0, id, Zone.Hand); PassTo(eng, 0); return h; }
    private static bool Offered(GameEngine eng, int obj, PriorityActionType type)
        => ((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == obj && a.Type == type && a.Affordable);
    private static bool CanCast(GameEngine eng, int hand) => Offered(eng, hand, PriorityActionType.CastSpell);
    private static bool CanUse(GameEngine eng, int obj) => Offered(eng, obj, PriorityActionType.ActivateAbility);
    /// <summary>Announce and answer with what the engine suggests, to the end.</summary>
    private static void Pay(GameEngine eng, int obj, int ability)
    {
        Ok(Start(eng, 0, obj, ability));
        for (int i = 0; i < 6 && eng.Pending is not (null or PriorityActionRequest); i++)
        {
            if (eng.Pending is ManaSourcesRequest s) { Assert.True(s.Suggested.Length > 0, "a source is suggested"); Ok(eng.SubmitDecision(new ManaSourcesResponse(s.RequestId, 0, s.Suggested))); }
            else if (eng.Pending is ManaChoiceRequest c) Ok(eng.SubmitDecision(new ManaChoiceResponse(c.RequestId, 0, c.Options.IndexOf(ManaColor.Red))));
            else if (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
            else if (eng.Pending is AbilityManaPaymentRequest a) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(a.RequestId, 0, 0)));
            else throw new Exception("unexpected question " + eng.Pending.GetType().Name);
        }
    }
    private static void CastAndResolve(GameEngine eng, int hand, string id)
    {
        Pay(eng, hand, -1);
        TestHelpers.ResolveAll(eng);
        Assert.True(All(eng, id, 0).Count == 1, id + " resolved");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Haven of the Spirit Dragon's two mana abilities (made-up name): a Dragon creature spell is offered and paid; another is not.</summary>
    [MtgTest]
    public static void Test_Offer_Haven()
    {
        var eng = Board(7100, new[] { "haven_dragon" }, "d_whelp", "d_imp");
        int imp = Hand(eng, "d_imp"), whelp = Hand(eng, "d_whelp");
        Assert.True(!CanCast(eng, imp), "a Devil: not offered");
        Assert.False(Start(eng, 0, imp, -1).Ok, "and refused (I15)");
        Assert.True(CanCast(eng, whelp), "a Dragon creature spell: offered");
        CastAndResolve(eng, whelp, "d_whelp");
    }

    [MtgTest]
    public static void Test_Offer_FiliAndKili()
    {
        ulong seed = 7110;
        foreach (var spell in new[] { "d_dwarf", "d_axe" })
        {
            var eng = Board(seed++, new[] { "fili_and_kili" }, spell, "d_bear");
            int bear = Hand(eng, "d_bear"), s = Hand(eng, spell);
            Assert.True(!CanCast(eng, bear), "a Bear: not offered");
            Assert.False(Start(eng, 0, bear, -1).Ok, "and refused");
            Assert.True(CanCast(eng, s), spell + ": offered");
            CastAndResolve(eng, s, spell);
        }
    }

    /// <summary>"Abilities of Dragons" is an ability of a Dragon permanent (109.2): not a Golem's, and not a Dragon card's in the graveyard.</summary>
    [MtgTest]
    public static void Test_Offer_DragonAbility()
    {
        var eng = Board(7120, new[] { "d_hatchery", "d_wyrm", "d_golem", "d_bones" });
        eng.TestMoveObject(One(eng, "d_bones", 0), Zone.Graveyard);
        PassTo(eng, 0);
        int bones = eng.State.Players[0].Graveyard.Single(x => O(eng, x).DefinitionId == "d_bones");
        int wyrm = One(eng, "d_wyrm", 0), golem = One(eng, "d_golem", 0);
        Assert.True(!CanUse(eng, golem), "a Golem's ability: not offered");
        Assert.False(Start(eng, 0, golem, 0).Ok, "and refused");
        Assert.True(!CanUse(eng, bones), "a Dragon card in the graveyard: not offered");
        Assert.False(Start(eng, 0, bones, 0).Ok, "and refused");
        Assert.True(CanUse(eng, wyrm), "a Dragon on the battlefield: offered");
        int life = eng.State.Players[0].Life;
        Pay(eng, wyrm, 0);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life + 1, eng.State.Players[0].Life, "resolved");
        Assert.True(O(eng, One(eng, "d_hatchery", 0)).Tapped && eng.State.Players[0].Mana.Total == 0, "paid with the restricted source");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_Offer_TwoSpellsOneSource()
    {
        var eng = Board(7130, new[] { "haven_dragon" }, "d_whelp");
        int first = Hand(eng, "d_whelp"), second = Hand(eng, "d_whelp");
        Assert.True(CanCast(eng, first) && CanCast(eng, second), "both offered while the source is untapped");
        Pay(eng, first, -1);
        TestHelpers.ResolveAll(eng);
        PassTo(eng, 0);
        Assert.True(!CanCast(eng, second), "the source is used up: the other is not offered");
        Assert.False(Start(eng, 0, second, -1).Ok, "and refused");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation: a check that forgets the restriction offers a spell that can't be paid for.</summary>
    [MtgTest]
    public static void Test_Offer_Ablation_IgnoreRestriction()
    {
        GameEngine.TestPlanIgnoresRestriction = true;
        try
        {
            var eng = Board(7140, new[] { "haven_dragon" }, "d_imp");
            int imp = Hand(eng, "d_imp");
            Assert.True(CanCast(eng, imp), "without the restriction the Devil is offered");
        }
        finally { GameEngine.TestPlanIgnoresRestriction = false; }
    }
}
