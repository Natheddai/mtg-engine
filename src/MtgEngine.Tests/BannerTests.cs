using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Konda's Banner ("can be attached only to", "share a color / a creature type with equipped creature": 301.5b, 704.5n, 613.4c) and Banner of Kinship (enters with a named counter for each
/// creature of the type just chosen: 614.1c, 614.12, 607.2d, 122.6), D103, from data/shapes/banner-*.json; the "z_" cards are made up. Every scenario ends with ValidateState and replay (Done).</summary>
public static class BannerTests
{
    internal static readonly string[] Files = { "banner-kondas-banner", "banner-of-kinship" };
    private const string Konda = "kondas_banner", Kinship = "banner_of_kinship", Legend = ",\"supertypes\":[\"Legendary\"]";
    private static string C(string id, string types, string cost, string more) => PayXTests.C(id, types, cost, more);
    private static string Body(string subtypes, int p, int t, string more = "") => PayXTests.Body(subtypes, p, t, more);
    private const string EntryHead = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"duration\":\"indefinite\",\"instead\":", Choose = EntryHead + "{\"node\":\"choose\",\"choose\":\"creatureType\"}}";
    private static string Enter(string kind, string amount) => EntryHead + "{\"node\":\"enterWithCounters\",\"kind\":\"" + kind + "\",\"amount\":" + amount + "}}";
    private const string OfChosen = "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"subtypes\":[{\"chosen\":\"creatureType\"}]}}";
    private static readonly string[] Extra =
    {
        C("z_lord", "Creature", "{W}", Legend + Body("Samurai Human", 2, 2)), C("z_kin", "Creature", "{W}", Body("Samurai Human", 1, 1)), C("z_white", "Creature", "{W}", Body("Bird", 1, 1)), C("z_type", "Creature", "{R}", Body("Samurai", 1, 1)),
        C("z_none", "Creature", "{G}", Body("Bear", 1, 1)), C("z_grey", "Creature", "{2}", Legend + Body("Golem", 2, 2)), C("z_grey2", "Creature", "{2}", Body("Golem", 1, 1)),
        C("z_late", "Artifact", "{1}", ",\"abilities\":[" + Enter("fellowship", OfChosen) + "," + Choose + "]"), // the number first, the choice after it
        C("z_self", "Creature", "{1}", Body("Samurai", 0, 1, ",\"abilities\":[" + Choose + "," + Enter("p1p1", OfChosen) + "]")), // of the type itself
        C("z_all", "Artifact", "{1}", ",\"abilities\":[" + Enter("charge", "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}") + "," + Enter("charge", "2") + "]"),
        C("z_gate", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"other\",\"affected\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]}},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.SelectMany(f => DslLoader.LoadFromJson(AuraTests.Shape(f)).All).Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",", Extra) + "]}").All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 6, 0 }, perms, spells);
    private static int Power(GameEngine eng, int id) => EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards) == EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards) ? EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards) : throw new Exception("not square");
    private static string Powers(GameEngine eng, params int[] ids) => string.Join(" ", ids.Select(i => Power(eng, i)));
    private static int? Host(GameEngine eng, int banner) => EffectHooks.HostOf(O(eng, banner), eng.State)?.Id;
    private static void Equip(GameEngine eng, int banner, int to)
    {
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true)); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 2)); Ok(ActivatedAbilityTests.Act(eng, 0, banner, 0, target: to)); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty);
    }
    private static void Change(GameEngine eng, int id, string node, string[]? colors = null, string[]? remove = null, string[]? add = null)
        => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, O(eng, id).DefinitionId, node, 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber,
            Colors: colors?.ToImmutableArray(), RemoveSubtypes: remove?.ToImmutableArray(), AddSubtypes: add?.ToImmutableArray()));

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_Banner_Shapes_LoadPassCheckCardAndSayTheirText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var f in Files)
        {
            string json = AuraTests.Shape(f), r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), $"{f}: {r}"); string card = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
            Assert.True(oracle.Check(card, "0.44").Supported && !oracle.Check(card, "0.43").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.44\"", "\"0.43\"")).All.First().Supported, $"{f}: from v0.44");
            string says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json));
            foreach (var part in f == Files[0] ? new[] { "Konda's Banner can be attached only to a legendary creature.", "Creatures that share a color with equipped creature get +1/+1", "Creatures that share a creature type with equipped creature get +1/+1" }
                : new[] { "As Banner of Kinship enters, choose a creature type.", "Banner of Kinship enters with a fellowship counter on it for each creature you control of the chosen type.", "Creatures you control of the chosen type get +1/+1 for each fellowship counter on this permanent" })
                Assert.True(says.Contains(part, StringComparison.Ordinal), $"{f} says: {part}\n{says}");
        }
    }

    [MtgTest]
    public static void Test_Banner_NearMisses_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); const string equip = ",\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]", eq = ",\"subtypes\":[\"Equipment\"]";
        string Only(string sel) => ",\"attachOnlyTo\":" + sel; string Stat(string affected, string node = "\"static\":\"modifyPT\",\"power\":1,\"toughness\":1") => ",\"abilities\":[{\"kind\":\"static\"," + node + ",\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\"," + affected + "}}]";
        string Entry(string kind, string amount) => ",\"abilities\":[" + Choose + "," + Enter(kind, amount) + "]";
        foreach (var (more, ok) in new[] { (eq + Only("{\"of\":\"permanent\",\"types\":[\"Creature\"],\"supertypes\":[\"Legendary\"]}") + equip, true), (eq + Only("{\"of\":\"permanent\",\"subtypes\":[\"Dwarf\"]}") + equip, true),
            (Only("{\"of\":\"permanent\",\"supertypes\":[\"Legendary\"]}"), false) /* not an Equipment */, (eq + Only("{\"of\":\"permanent\"}") + equip, false), (eq + Only("{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}") + equip, false),
            (eq + Only("{\"of\":\"permanent\",\"supertypes\":[]}") + equip, false), (eq + Only("\"legendary\"") + equip, false), (eq + Only("{\"of\":\"permanent\",\"supertypes\":[\"Famous\"]}") + equip, false),
            (eq + Stat("\"types\":[\"Creature\"],\"sharesWithHost\":\"color\""), true), (eq + Stat("\"types\":[\"Creature\"],\"sharesWithHost\":\"name\""), false), (eq + Stat("\"sharesWithHost\":\"color\""), false),
            (eq + Stat("\"types\":[\"Creature\"],\"sharesWithHost\":\"color\"", "\"static\":\"grantKeyword\",\"keyword\":\"flying\""), false) /* 7c only */,
            (Entry("fellowship", OfChosen), true), (Entry("fellowship", "3"), true), (Entry("p1p1", OfChosen), true), (Entry("stun", "1"), false) /* a counter with a rule of its own */,
            (Entry("fellowship", OfChosen.Replace("\"controller\":\"you\",", "")), false), (Entry("fellowship", OfChosen.Replace("\"count\",", "\"count\",\"times\":2,")), false) })
        {
            string card = C("z_try", "Artifact", "{1}", more); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.44\",\"cards\":[" + card + "]}").All.First();
            Assert.Equal(ok, d.Supported, card + ": " + d.UnsupportedReason); Assert.Equal(ok, oracle.Check(card, "0.44").Supported, "oracle: " + card);
        }
    }

    // ------------------------------------------------------------------ Konda's Banner
    /// <summary>301.5b, 701.3b, 702.6a; [wotc] O-Naginata 2020-08-07: equip may target any creature you control; on one that isn't legendary the Banner stays where it is.</summary>
    [MtgTest]
    public static void Test_Konda_OnlyALegendaryCreature()
    {
        var eng = Game(103100, new[] { (0, Konda), (0, "z_lord"), (0, "z_kin") }); int b = One(eng, Konda, 0), lord = One(eng, "z_lord", 0), kin = One(eng, "z_kin", 0);
        Assert.Equal("2 1", Powers(eng, lord, kin), "unattached: nobody gets anything"); Equip(eng, b, kin); Assert.Equal<int?>(null, Host(eng, b), "not legendary: it isn't attached");
        Equip(eng, b, lord); Assert.Equal<int?>(lord, Host(eng, b), "legendary"); Equip(eng, b, kin); Assert.Equal<int?>(lord, Host(eng, b), "it doesn't move"); Done(eng);
        EquipmentRules.TestHostAblation = EquipmentRules.Ablation.AnyHost; try { Equip(eng, b, kin); Assert.Equal<int?>(kin, Host(eng, b), "ablation: the restriction not read"); } finally { EquipmentRules.TestHostAblation = 0; }
        LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.State.TurnNumber > 0); eng.TestMoveObject(kin, Zone.Graveyard); Done(eng);
    }

    /// <summary>704.5n: on a creature that isn't legendary (any more) it becomes unattached and stays on the battlefield.</summary>
    [MtgTest]
    public static void Test_Konda_FallsOffWhatItCantBeOn()
    {
        var eng = Game(103101, new[] { (0, Konda), (0, "z_lord"), (0, "z_kin") }); int b = One(eng, Konda, 0), kin = One(eng, "z_kin", 0);
        int before = eng.Log.Count; eng.TestFact(new AttachedEvent(0, b, null, new Target(TargetType.Permanent, kin), "test", null));
        Assert.Equal($"test {kin}|sba 704.5n ", string.Join("|", eng.Log.Skip(before).OfType<AttachedEvent>().Where(e => e.AttachmentId == b).Select(e => e.Reason + " " + e.NewHost?.Id)), "put there by hand, and off again");
        Assert.True(OnBf(eng, b) && Host(eng, b) == null, "unattached by state-based actions"); Done(eng);
    }

    /// <summary>613.4c; [wotc] 2004-12-01: the equipped creature shares with itself; at most +2/+2, however many colours or types are shared; anyone's creatures count.</summary>
    [MtgTest]
    public static void Test_Konda_SharesColourAndType()
    {
        var eng = Game(103102, new[] { (0, Konda), (0, "z_lord"), (0, "z_kin"), (0, "z_white"), (0, "z_type"), (0, "z_none"), (0, "z_grey"), (0, "z_grey2"), (1, "z_kin") });
        int b = One(eng, Konda, 0), lord = One(eng, "z_lord", 0), grey = One(eng, "z_grey", 0); int[] all = { lord, One(eng, "z_kin", 0), One(eng, "z_white", 0), One(eng, "z_type", 0), One(eng, "z_none", 0), grey, One(eng, "z_grey2", 0), One(eng, "z_kin", 1) };
        Equip(eng, b, lord); Assert.Equal("4 3 2 2 1 2 1 3", Powers(eng, all), "itself; two types and a colour shared; colour; type; neither; colourless; theirs");
        Equip(eng, b, grey); Assert.Equal("2 1 1 1 1 3 2 1", Powers(eng, all), "a colourless Golem shares no colour, not even with itself; the other Golem shares its type"); Done(eng);
        EquipmentRules.TestHostAblation = EquipmentRules.Ablation.SharesAlways; try { Assert.Equal("4 3 3 3 3 4 3 3", Powers(eng, all), "ablation: everybody shares"); } finally { EquipmentRules.TestHostAblation = 0; }
    }

    /// <summary>613.1d-f before 613.4c: the host's and the others' colours and types are the ones they have now, in both directions.</summary>
    [MtgTest]
    public static void Test_Konda_ReadsColoursAndTypesAfterTheirLayers()
    {
        var eng = Game(103103, new[] { (0, Konda), (0, "z_lord"), (0, "z_kin"), (0, "z_none") }); int b = One(eng, Konda, 0), lord = One(eng, "z_lord", 0), kin = One(eng, "z_kin", 0), bear = One(eng, "z_none", 0); Equip(eng, b, lord);
        Assert.Equal("4 3 1", Powers(eng, lord, kin, bear), "white Samurai Humans"); Change(eng, lord, "changeColors", colors: new[] { "G" }); Assert.Equal("4 2 2", Powers(eng, lord, kin, bear), "the lord is green now");
        Change(eng, bear, "changeTypes", add: new[] { "Human" }); Assert.Equal("4 2 3", Powers(eng, lord, kin, bear), "the Bear is a Human too"); Change(eng, lord, "changeTypes", remove: new[] { "Samurai", "Human" }); Assert.Equal("3 1 2", Powers(eng, lord, kin, bear), "the lord has no creature type"); Done(eng);
    }

    // ------------------------------------------------------------------ Banner of Kinship
    private static int Cast(GameEngine eng, string id) { int h = Put(eng, 0, id, Zone.Hand); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null); return h; }
    private static int EnterAs(GameEngine eng, string id, string? type)
    {
        TestHelpers.AutoAnswerEntryChoice = false; Cast(eng, id);
        try
        {
            LeaveForced.Until(eng, e => e.Pending is EntryChoiceRequest or ReplacementOrderRequest || e.State.Stack.IsEmpty);
            if (type == null) Assert.True(eng.Pending is PriorityActionRequest, "nothing is asked: " + eng.Pending);
            else { var q = eng.Pending as EntryChoiceRequest ?? throw new Exception("asked something else: " + eng.Pending); FuzzTests.ValidateState(eng); Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, 0, type))); Assert.True(eng.Pending is PriorityActionRequest, "one question: " + eng.Pending); }
        }
        finally { TestHelpers.AutoAnswerEntryChoice = true; }
        return One(eng, id, 0);
    }
    private static int Fellows(GameEngine eng, int id) => NamedCounters.CountOf(O(eng, id), "fellowship");

    /// <summary>614.1c, 614.12, 607.2d, 122.6: the type is chosen, then your creatures of that type are counted, as the Banner enters; it never has fewer in between. Later arrivals get the bonus, not a counter.</summary>
    [MtgTest]
    public static void Test_Kinship_CountsTheTypeJustChosen()
    {
        foreach (var (type, n, pt) in new[] { ("Samurai", 2, "3 3 1 1"), ("Bear", 1, "1 1 2 1"), ("Dragon", 0, "1 1 1 1") })
        {
            var eng = Game(103110, new[] { (0, "z_kin"), (0, "z_type"), (0, "z_none"), (1, "z_kin") }, Kinship, "z_kin"); int[] all = { One(eng, "z_kin", 0), One(eng, "z_type", 0), One(eng, "z_none", 0), One(eng, "z_kin", 1) };
            int b = EnterAs(eng, Kinship, type); Assert.Equal((type, n), (O(eng, b).ChosenType, Fellows(eng, b)), "one for each of yours"); Assert.Equal(pt, Powers(eng, all), "+1/+1 for each counter: " + type);
            Assert.True(!eng.Log.OfType<CounterChangedEvent>().Any(e => e.ObjectId == b) && eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.Id == b).NewObject.Counters?.Length == (n == 0 ? null : 1), "it entered with them");
            int late = Put(eng, 0, "z_kin"); Assert.Equal((type == "Samurai" ? 3 : 1, n), (Power(eng, late), Fellows(eng, b)), "a later one"); Done(eng);
        }
    }

    /// <summary>The choice comes first also when the card file lists the number first, and there is never an order to choose between the two; an "enters tapped" beside them is ordered with the choice.</summary>
    [MtgTest]
    public static void Test_Kinship_ChoiceFirst_WhateverTheOrder()
    {
        var eng = Game(103111, new[] { (0, "z_kin"), (0, "z_type") }, "z_late"); int b = EnterAs(eng, "z_late", "Samurai"); Assert.Equal(2, Fellows(eng, b), "counted after the choice"); Done(eng);
        foreach (bool reverse in new[] { false, true })
        {
            eng = Game(103112, new[] { (0, "z_kin"), (1, "z_gate") }, Kinship); TestHelpers.AutoAnswerReplacementOrder = false; TestHelpers.AutoAnswerEntryChoice = false;
            try
            {
                Cast(eng, Kinship); LeaveForced.Until(eng, e => e.Pending is ReplacementOrderRequest); var q = (ReplacementOrderRequest)eng.Pending!; Assert.Equal(2, q.CandidateReplacementIds.Length, "tapped, and the choice; not the number");
                Ok(eng.SubmitDecision(new ReplacementOrderResponse(q.RequestId, q.PlayerIndex, reverse ? q.CandidateReplacementIds.Reverse().ToImmutableArray() : q.CandidateReplacementIds)));
                var c = (EntryChoiceRequest)eng.Pending!; Ok(eng.SubmitDecision(new EntryChoiceResponse(c.RequestId, 0, "Samurai")));
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; TestHelpers.AutoAnswerEntryChoice = true; }
            b = One(eng, Kinship, 0); Assert.True(O(eng, b).Tapped && Fellows(eng, b) == 1, "both orders end the same"); Done(eng);
        }
        Selectors.TestChosenIgnored = true; try { eng = Game(103113, new[] { (0, "z_kin"), (0, "z_none") }, Kinship); Assert.Equal(2, Fellows(eng, EnterAs(eng, Kinship, "Samurai")), "ablation: the chosen type isn't read"); } finally { Selectors.TestChosenIgnored = false; }
    }

    /// <summary>INT-6, 614.12: the count reads the battlefield before the move, so a creature of the type never counts itself. A number that names no chosen type needs no choice; two such entries add up.</summary>
    [MtgTest]
    public static void Test_Kinship_NeverCountsItself_AndOtherNumbers()
    {
        var eng = Game(103114, new[] { (0, "z_kin"), (0, "z_none") }, "z_self", "z_all"); int s = EnterAs(eng, "z_self", "Samurai"); Assert.Equal(1, O(eng, s).PlusOneCounters, "the other Samurai only"); Done(eng);
        int a = Put(eng, 0, "z_all", Zone.Hand); eng.TestMoveObject(a, Zone.Battlefield); TestHelpers.AutoHandleNonPriority(eng); Assert.Equal(5, NamedCounters.CountOf(O(eng, One(eng, "z_all", 0)), "charge"), "three creatures and two"); Done(eng);
    }

    /// <summary>D71, O-47: a token copy isn't asked for its choice: no type, no counters, and it helps nobody.</summary>
    [MtgTest]
    public static void Test_Kinship_TokenHasNoType()
    {
        var eng = Game(103115, new[] { (0, "z_kin") }); var token = new GameObject(9999, Kinship, 0, 0, Zone.Battlefield) with { IsToken = true };
        var entered = ReplacementEngine.TokenEntering(token, eng.State, eng.Cards); Assert.True(entered.ChosenType == null && entered.Counters == null && entered.PlusOneCounters == 0, "nothing");
    }
}
