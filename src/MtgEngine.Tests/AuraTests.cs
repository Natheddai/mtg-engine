using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Auras (D98; ruling ENGINE-2026-12-24-auras and its table of required tests; CR 303.4, 702.5, 704.5m). The deck cards are the shape
/// files data/shapes/aura-*.json; the "a_" cards are made up. Every scenario ends with ValidateState and replay equality (Done).</summary>
public static partial class AuraTests
{
    internal static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/" + f + ".json"));
    private const string W = ",\"colors\":[\"W\"]", Aura = ",\"subtypes\":[\"Aura\"]", PT22 = ",\"power\":2,\"toughness\":2", Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string TC = "{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}", SelfEnters = "\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}";
    internal static string C(string id, string types, string more, params string[] abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"types\":[" + string.Join(",", types.Split(' ').Select(t => "\"" + t + "\"")) + "]"
           + (types.Contains("Land") ? "" : ",\"manaCost\":\"{0}\"") + more + (abilities.Length > 0 ? ",\"abilities\":[" + string.Join(",", abilities) + "]" : "") + "}";
    internal static string Enchant(string selector) => "{\"kind\":\"keyword\",\"keyword\":\"enchant\",\"selector\":{\"of\":\"permanent\"" + selector + "}}";
    private static string Bonus(int n) => "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"power\":" + n + ",\"toughness\":" + n + "}";
    private static string Replace(string replaces, string instead) => "{\"kind\":\"replacement\",\"replaces\":{" + replaces + "},\"instead\":{" + instead + "},\"duration\":\"whileSourceRemains\"}";
    private static string Other(string node) => Replace("\"event\":\"entersBattlefield\",\"scope\":\"other\",\"affected\":{\"types\":[\"Enchantment\"]}", node).Replace("whileSourceRemains", "indefinite");
    private static string AsEnters(string choose) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"choose\",\"choose\":\"" + choose + "\"},\"duration\":\"indefinite\"}";
    internal const string Creature = ",\"types\":[\"Creature\"]", Mine = Creature + ",\"controller\":\"you\"";
    internal static string File43(params string[] cards) => "{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", cards) + "]}";
    private static string Spell(string targets, string effects) => ",\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B2TriggerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var bad = new List<string>();
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { if (!d.Supported) bad.Add($"{d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        string Free(string shape, string id, string newId, string cost) => Shape(shape).Replace("\"" + id + "\"", "\"" + newId + "\"").Replace("\"manaCost\":\"" + cost + "\"", "\"manaCost\":\"{0}\",\"colors\":[\"W\"]");
        foreach (var f in new[] { "aura-ethereal-armor", "aura-all-that-glitters", "aura-ossification", "b4-card-norika", "e8a-sigardas-aid", "e8a-koll-the-forgemaster", "b7b-thran-power-suit", "b2-cast-spell-subtypes-draw", "b2-attacks-attached-by", "b2-becomes-tapped-is-attached" }) Add(Shape(f));
        Add(Free("aura-ethereal-armor", "ethereal_armor", "a_armor", "{W}")); Add(Free("aura-all-that-glitters", "all_that_glitters", "a_glitters", "{1}{W}")); Add(Free("aura-ossification", "ossification", "a_bone", "{1}{W}"));
        Add(Free("b6a3-banishing", "banish", "a_light", "{2}{W}"));
        Add(Shape("e8b-feat-of-resistance").Replace("feat_of_resistance", "a_feat").Replace("{1}{W}", "{0}")); Add(Shape("e8b-brave-the-elements").Replace("brave_the_elements", "a_brave").Replace("{W}", "{0}"));
        Add(File43(
            C("a_plain", "Enchantment", W + Aura, Enchant(Creature), Bonus(1)), C("a_mine", "Enchantment", W + Aura, Enchant(Mine), Bonus(1)),
            C("a_land", "Enchantment", Aura, Enchant(",\"types\":[\"Land\"]"), "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":" + TC + "}]}"),
            C("a_hexgift", "Enchantment", Aura, Enchant(Creature), "{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"addSubtypes\":[\"Dragon\"]}"),
            C("a_dragononly", "Enchantment", Aura, Enchant(",\"subtypes\":[\"Dragon\"]")),
            C("a_bear", "Creature", PT22 + ",\"subtypes\":[\"Bear\"]"), C("a_dragon", "Creature", PT22 + ",\"subtypes\":[\"Dragon\"]"), C("a_whitebear", "Creature", PT22 + W), C("a_hex", "Creature", PT22 + ",\"keywords\":[\"hexproof\"]"), C("a_shroud", "Creature", PT22 + ",\"keywords\":[\"shroud\"]"),
            C("a_pro", "Creature", PT22, "{\"kind\":\"keyword\",\"keyword\":\"protection\",\"from\":{\"colors\":[\"W\"]}}"),
            C("a_ward", "Creature", PT22, "{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{9}\"}]}"),
            C("a_both", "Artifact Enchantment", ""), C("a_art", "Artifact", ""), C("a_ench", "Enchantment", ""),
            C("a_blade", "Artifact", ",\"subtypes\":[\"Equipment\"]", "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}"),
            C("a_kill", "Instant", Spell("targetPermanent", "{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\"}}")),
            C("a_wrath", "Sorcery", Spell("none", "{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}")),
            C("a_sweep", "Artifact", "", "{\"kind\":\"triggered\"," + SelfEnters + ",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Enchantment\"]}},{\"node\":\"gainLife\",\"amount\":{\"kind\":\"destroyedThisWay\"},\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"),
            C("a_steal", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"gainControl\",\"duration\":\"untilEndOfTurn\",\"target\":" + TC + "}]}"),
            C("a_nocreatures", "Enchantment", "", "{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"removeTypes\":[\"Creature\"],\"addTypes\":[\"Artifact\"],\"duration\":\"whileSourceRemains\"}"),
            C("a_tapped", "Artifact", "", Other("\"node\":\"enterTapped\"")), C("a_tapped2", "Artifact", "", Other("\"node\":\"enterTapped\"")),
            C("a_toexile", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"stack\",\"toZone\":\"battlefield\"", "\"node\":\"moveZone\",\"destination\":\"exile\"")),
            C("a_rest", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"toZone\":\"graveyard\"", "\"node\":\"moveZone\",\"destination\":\"exile\"")),
            C("a_bounce", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"toZone\":\"graveyard\"", "\"node\":\"moveZone\",\"destination\":\"hand\"")),
            C("a_back", "Artifact", "", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"target\":{\"of\":\"card\",\"mode\":\"target\",\"controller\":\"you\",\"zone\":\"graveyard\",\"types\":[\"Enchantment\"]}}]}"),
            C("a_token", "Creature", PT22, "{\"kind\":\"triggered\"," + SelfEnters + ",\"effects\":[{\"node\":\"createToken\",\"name\":\"Cat\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"),
            C("a_tohand", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"exile\",\"toZone\":\"battlefield\"", "\"node\":\"moveZone\",\"destination\":\"hand\"")),
            C("a_tograve", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"exile\",\"toZone\":\"battlefield\"", "\"node\":\"moveZone\",\"destination\":\"graveyard\"")),
            C("a_undying", "Artifact", "", Replace("\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"battlefield\",\"toZone\":\"graveyard\"", "\"node\":\"moveZone\",\"destination\":\"battlefield\"")),
            C("a_chooser", "Enchantment", Aura, Enchant(Creature), AsEnters("creatureType"), AsEnters("color")),
            C("a_armory", "Sorcery", Spell("none", "{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Aura\",\"Equipment\"]},\"reveal\":true,\"destination\":\"hand\",\"shuffle\":\"after\"}")),
            C("a_fetchaura", "Sorcery", Spell("none", "{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"subtypes\":[\"Aura\"]},\"destination\":\"battlefield\",\"shuffle\":\"after\"}")),
            C("a_copyspell", "Instant", Spell("targetSpell", "{\"node\":\"copySpell\",\"target\":{\"of\":\"spell\",\"mode\":\"target\"}}"))));
        Add(File43(ProbeCards));
        Assert.True(bad.Count == 0, "setup: " + string.Join("; ", bad));
        return new CardDatabase(merged.Values);
    }

    // ---------------------------------------------------------------- driving
    /// <summary>A game at player 0's main phase with each named card moved from its owner's library onto the battlefield.</summary>
    internal static GameEngine New(int players, string mine, string theirs = "", string third = "", string hand = "", string theirHand = "", string thirdHand = "")
    {
        static string[] S(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var boards = new[] { S(mine), S(theirs), S(third) };
        var decks = Enumerable.Range(0, players).Select(p => TestHelpers.Deck(boards[p].Concat(S(p == 0 ? hand : p == 1 ? theirHand : thirdHand)).GroupBy(x => x).Select(g => (g.Key, g.Count())).Prepend(("plains", 40)).ToArray())).ToList();
        var eng = TestHelpers.NewGame(decks, 11, Db());
        TestHelpers.KeepAllMulligans(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 1);
        for (int p = 0; p < players; p++) foreach (var id in boards[p]) Put(eng, p, id);
        foreach (var id in S(hand)) eng.TestMoveObject(Card(eng, 0, id), Zone.Hand);
        foreach (var id in S(theirHand)) eng.TestMoveObject(Card(eng, 1, id), Zone.Hand);
        return eng;
    }
    internal static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int Card(GameEngine eng, int p, string id) => eng.State.Objects.Values.First(o => o.OwnerIndex == p && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Hand && o.OwnerIndex == p && o.DefinitionId == id).Id;
    /// <summary>The one card with this id on the battlefield, or -1.</summary>
    internal static int On(GameEngine eng, string id, int owner = -1) => eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == id && (owner < 0 || O(eng, x).OwnerIndex == owner)).DefaultIfEmpty(-1).First();
    private static bool In(GameEngine eng, Zone z, string id) => eng.State.Objects.Values.Any(o => o.Zone == z && o.DefinitionId == id);
    internal static int? HostId(GameEngine eng, string id) => On(eng, id) is var a && a >= 0 ? EffectHooks.HostOf(O(eng, a), eng.State)?.Id : null;
    /// <summary>Put a card onto the battlefield without casting it; an Aura's owner is asked, and <paramref name="host"/> answers.</summary>
    internal static void Put(GameEngine eng, int p, string id, int? host = null)
    {
        eng.TestMoveObject(Card(eng, p, id), Zone.Battlefield);
        if (host is int h) Choose(eng, h);
        Settle(eng);
    }
    internal static EntryChoiceRequest Asked(GameEngine eng, int player = -1)
    {
        var q = eng.Pending as EntryChoiceRequest ?? throw new Exception("expected the enchant question, got " + eng.Pending?.GetType().Name);
        Assert.Equal("enchant", q.EntryKind, "the kind");
        Assert.False(q.AllowNone, "303.4f: something must be chosen");
        if (player >= 0) Assert.Equal(player, q.PlayerIndex, "the player it enters under chooses");
        return q;
    }
    internal static HashSet<int> Options(EntryChoiceRequest q) => q.Options.Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToHashSet();
    private static SubmitResult Say(GameEngine eng, string answer) { var q = (EntryChoiceRequest)eng.Pending!; return eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, answer)); }
    internal static void Choose(GameEngine eng, int host) { Asked(eng); LeaveForced.Ok(Say(eng, host.ToString(CultureInfo.InvariantCulture))); }
    /// <summary>Passes until the stack is empty, or a question about an entry or a 616.1 order is asked; a trigger's target is <paramref name="target"/> or the first option.</summary>
    internal static void Settle(GameEngine eng, int? target = null)
    {
        for (int i = 0; i < 200; i++)
        {
            switch (eng.Pending)
            {
                case EntryChoiceRequest or ReplacementOrderRequest or null: return;
                case PriorityActionRequest pr:
                    if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return;
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); break;
                case AbilityTargetsRequest t:
                    var o = t.Options.FirstOrDefault(x => x.Id == target) ?? t.Options[0];
                    LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(new Target(o.Type, o.Id))))); break;
                default: { var was = eng.Pending; AutoOne(eng); if (ReferenceEquals(was, eng.Pending)) throw new Exception("Settle stuck on " + was.GetType().Name); break; }
            }
        }
        throw new Exception("Settle: no end");
    }
    /// <summary>The usual automatic answers, but never to an entry choice or a 616.1 order.</summary>
    private static void AutoOne(GameEngine eng)
    {
        TestHelpers.AutoAnswerEntryChoice = false; TestHelpers.AutoAnswerReplacementOrder = false;
        try { TestHelpers.AutoHandleNonPriority(eng); } finally { TestHelpers.AutoAnswerEntryChoice = true; TestHelpers.AutoAnswerReplacementOrder = true; }
    }
    /// <summary>Setup only: orders and other entry choices take the first option, the enchant question <paramref name="host"/>.</summary>
    private static void Through(GameEngine eng, int host, int? target = null)
    {
        for (Settle(eng, target); eng.Pending is EntryChoiceRequest or ReplacementOrderRequest; Settle(eng, target))
            if (eng.Pending is ReplacementOrderRequest ro) LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, ro.CandidateReplacementIds)));
            else LeaveForced.Ok(Say(eng, eng.Pending is EntryChoiceRequest { EntryKind: "enchant" } ? host.ToString(CultureInfo.InvariantCulture) : ((EntryChoiceRequest)eng.Pending).Options[0]));
    }
    internal static void Cast(GameEngine eng, string id, int? target = null) => TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, id), target);
    private static void Pay(GameEngine eng) { if (eng.Pending is ManaPaymentRequest m) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, m.PlayerIndex, null))); }
    private static void CastAndSettle(GameEngine eng, string id, int? target = null) { Cast(eng, id, target); Settle(eng); }
    private static (int P, int T) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(O(eng, id), eng.State, eng.Cards);
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    internal static void Done(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void With(Auras.Ablation a, Action body) { Auras.TestAblation = a; try { body(); } finally { Auras.TestAblation = Auras.Ablation.None; } }
    private static void Fails(string why, Auras.Ablation a, Action body)
    {
        bool threw = false;
        With(a, () => { try { body(); } catch (Exception) { threw = true; } });
        Assert.True(threw, "ablation: " + why);
    }
    private static int Checks(GameEngine eng, string rule, int from = 0) => eng.Log.Skip(from).OfType<StateBasedActionsEvent>().Count(e => e.Actions.Any(a => a.Rule == rule));

    // ---------------------------------------------------------------- the cards (303.4, 702.5a, 613.4c)
    /// <summary>Ruling 2021-03-19: Ethereal Armor counts itself. Cast for its printed cost.</summary>
    [MtgTest]
    public static void Test_Aura_EtherealArmor_CountsItself()
    {
        var eng = New(2, "a_bear a_art", hand: "ethereal_armor");
        int bear = On(eng, "a_bear");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        CastAndSettle(eng, "ethereal_armor", bear);
        Assert.Equal<int?>(bear, HostId(eng, "ethereal_armor"), "it enters attached to its target (303.4a, 608.3c)");
        Assert.Equal((3, 3), PT(eng, bear), "2/2 and one enchantment");
        Assert.True(Has(eng, bear, "first_strike"), "first strike");
        Assert.Equal(0, eng.Log.OfType<AttachedEvent>().Count(), "I20: the move itself carries the host");
        Done(eng);
    }
    /// <summary>Rulings 2021-03-19, 2019-10-04: "you" is the Aura's controller, whoever controls the creature; your Aura on an opponent's
    /// permanent counts. 303.4e: the creature changing controller changes nothing.</summary>
    [MtgTest]
    public static void Test_Aura_CountsYourEnchantments_WhoeverControlsTheCreature()
    {
        var eng = New(2, "a_ench a_steal a_bear", "a_dragon a_ench a_ench", hand: "a_armor a_plain");
        int theirs = On(eng, "a_dragon"), mine = On(eng, "a_bear");
        CastAndSettle(eng, "a_armor", mine);
        CastAndSettle(eng, "a_plain", theirs);
        Assert.Equal((5, 5), PT(eng, mine), "a_ench, the Armor and the Aura on their creature: three");
        Assert.Equal((3, 3), PT(eng, theirs), "a_plain");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_steal"), 0, theirs)); Settle(eng);
        Assert.Equal<int?>(theirs, HostId(eng, "a_plain"), "303.4e: still on it");
        Assert.Equal((5, 5), PT(eng, mine), "unchanged");
        Done(eng);
    }
    [MtgTest]
    public static void Test_Aura_ArmorOnTheirCreature()
    {
        var eng = New(2, "a_ench", "a_bear a_ench a_ench a_ench", hand: "a_armor");
        int bear = On(eng, "a_bear");
        CastAndSettle(eng, "a_armor", bear);
        Assert.Equal((4, 4), PT(eng, bear), "a_ench and the Armor, not their three");
        Assert.Equal(0, EffectHooks.DerivedController(O(eng, On(eng, "a_armor")), eng.State, eng.Cards), "still yours (303.4e)");
        Done(eng);
    }
    /// <summary>Ruling 2019-10-04: an artifact enchantment counts once.</summary>
    [MtgTest]
    public static void Test_Aura_AllThatGlitters_CountsEachPermanentOnce()
    {
        var eng = New(2, "a_bear a_both a_art", "a_art", hand: "a_glitters");
        CastAndSettle(eng, "a_glitters", On(eng, "a_bear"));
        Assert.Equal((5, 5), PT(eng, On(eng, "a_bear")), "the artifact enchantment, the artifact and the Aura: three");
        CastAndSettleKill(eng, "a_both");
        Assert.Equal((4, 4), PT(eng, On(eng, "a_bear")), "one less, read now (611.3a)");
        Done(eng);
    }
    private static void CastAndSettleKill(GameEngine eng, string id, int owner = -1) => Destroy(eng, On(eng, id, owner));
    /// <summary>Another effect puts it into the graveyard.</summary>
    internal static void Destroy(GameEngine eng, int id) { eng.TestMoveObject(id, Zone.Graveyard); Settle(eng); }

    // ---------------------------------------------------------------- casting (601.2c, 608.3b)
    [MtgTest]
    public static void Test_Aura_LegalTargets()
    {
        var eng = New(2, "a_bear a_art a_hex", "a_dragon a_hex a_shroud a_pro", hand: "a_plain a_plain");
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "a_plain"))));
        var q = (TargetSelectionRequest)eng.Pending!;
        var want = new[] { On(eng, "a_bear"), On(eng, "a_hex", 0), On(eng, "a_dragon") };
        Assert.True(q.Options.Select(o => o.Id).ToHashSet().SetEquals(want), "creatures only; not their hexproof one (702.11b), not one with shroud (702.18a), not protection from white (702.16b)");
        foreach (int bad in new[] { On(eng, "a_art"), On(eng, "a_hex", 1), On(eng, "a_shroud"), On(eng, "a_pro"), 9999 })
            Assert.False(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bad)))).Ok, $"target {bad} refused (I15)");
        LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, want[1])))));
        Pay(eng); Settle(eng);
        Assert.Equal<int?>(want[1], HostId(eng, "a_plain"), "on your own hexproof creature");
        Done(eng);
    }
    /// <summary>601.2c: with nothing to enchant the Aura can't be cast, and isn't offered.</summary>
    [MtgTest]
    public static void Test_Aura_NoTarget_NotCastable()
    {
        var eng = New(2, "a_art", "a_shroud", hand: "a_plain");
        int h = TestHelpers.HandCardOf(eng, 0, "a_plain");
        Assert.False(((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == h), "not offered");
        Assert.False(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.CastSpell, h)).Ok, "refused");
        Done(eng);
    }
    /// <summary>608.3b; ruling 2018-03-16 (Rancor): with its target gone the Aura goes to the graveyard and was never on the battlefield.</summary>
    [MtgTest]
    public static void Test_Aura_TargetGoneOnResolution()
    {
        var eng = New(2, "a_bear", hand: "a_plain a_kill");
        Cast(eng, "a_plain", On(eng, "a_bear"));
        Cast(eng, "a_kill", On(eng, "a_bear"));
        int from = eng.Log.Count; Settle(eng);
        Assert.True(In(eng, Zone.Graveyard, "a_plain"), "in the graveyard");
        Assert.False(eng.Log.Skip(from).OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.Zone == Zone.Battlefield), "never on the battlefield");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Fizzle), "it doesn't resolve");
        Done(eng);
    }
    /// <summary>608.2b, 608.3b: a target that became illegal (protection from white) does the same.</summary>
    [MtgTest]
    public static void Test_Aura_TargetIllegalOnResolution()
    {
        var eng = New(2, "a_bear", hand: "a_plain a_feat");
        Cast(eng, "a_plain", On(eng, "a_bear"));
        CastNaming(eng, "a_feat", On(eng, "a_bear"));
        Assert.True(In(eng, Zone.Graveyard, "a_plain"), "in the graveyard");
        Done(eng);
    }
    private static void CastNaming(GameEngine eng, string id, int? target)
    {
        Cast(eng, id, target);
        for (int i = 0; i < 40; i++)
        {
            if (eng.Pending is ChooseWordRequest w) { LeaveForced.Ok(eng.SubmitDecision(new ChooseWordResponse(w.RequestId, w.PlayerIndex, w.Options.First(x => x is "W" or "white" or "White")))); break; }
            var pr = (PriorityActionRequest)eng.Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        Settle(eng);
    }
    /// <summary>602.1: an Aura's own ability targets what the ability says, not what the Aura enchants (AbilityAsSpell).</summary>
    [MtgTest]
    public static void Test_Aura_ItsAbilityHasItsOwnTarget()
    {
        var eng = New(2, "a_bear plains", hand: "a_land");
        int land = On(eng, "plains"), bear = On(eng, "a_bear");
        CastAndSettle(eng, "a_land", land);
        Assert.Equal<int?>(land, HostId(eng, "a_land"), "on the land");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_land"), 0, bear)); Settle(eng);
        Assert.Equal((3, 3), PT(eng, bear), "the counter is on the creature");
        Done(eng);
    }
    /// <summary>608.3f (D116; refused by name before 0.3.79): the copy of an Aura spell becomes a token as it resolves, on the same creature here; the card itself is no token.</summary>
    [MtgTest]
    public static void Test_Aura_CopyingTheSpell()
    {
        var eng = New(2, "a_bear", hand: "a_plain a_copyspell");
        Cast(eng, "a_plain", On(eng, "a_bear"));
        var pr = (PriorityActionRequest)eng.Pending!;
        int h = TestHelpers.HandCardOf(eng, 0, "a_copyspell");
        Assert.True(pr.Available.Any(a => a.CardObjectId == h), "offered with only an Aura spell to copy");
        TestHelpers.Cast(eng, 0, h, eng.State.Stack[^1].StackId);
        Settle(eng);
        var auras = eng.State.Battlefield.Select(x => eng.State.Objects[x]).Where(o => o.DefinitionId == "a_plain").ToList();
        Assert.Equal((2, 1), (auras.Count, auras.Count(o => o.IsToken)), "the Aura and a token of it");
        Assert.True(auras.All(o => EffectHooks.HostOf(o, eng.State)?.DefinitionId == "a_bear"), "both on the creature");
        Done(eng);
    }
    /// <summary>702.21a, 115.1b: an Aura spell targets, so ward triggers; an Aura put there without being cast targets nothing.</summary>
    [MtgTest]
    public static void Test_Aura_Ward()
    {
        var eng = New(2, "", "a_ward", hand: "a_plain a_mine");
        int ward = On(eng, "a_ward");
        CastAndSettle(eng, "a_plain", ward);
        Assert.True(In(eng, Zone.Graveyard, "a_plain"), "ward {9} isn't paid: the Aura spell is countered");
        int from = eng.Log.Count;
        eng.TestMoveObject(eng.State.Objects.Values.First(o => o.DefinitionId == "a_plain").Id, Zone.Battlefield);
        Choose(eng, ward); Settle(eng);
        Assert.Equal<int?>(ward, HostId(eng, "a_plain"), "there");
        Assert.False(eng.Log.Skip(from).OfType<TriggerPlacedEvent>().Any(), "no ward trigger");
        Done(eng);
    }

    // ---------------------------------------------------------------- staying and falling off (704.5m)
    [MtgTest]
    public static void Test_Aura_CreatureDies()
    {
        void Run()
        {
            var eng = New(2, "a_bear a_dragon", hand: "a_plain a_mine a_wrath");
            CastAndSettle(eng, "a_plain", On(eng, "a_bear")); CastAndSettle(eng, "a_mine", On(eng, "a_dragon"));
            int from = eng.Log.Count;
            CastAndSettle(eng, "a_wrath");
            Assert.True(In(eng, Zone.Graveyard, "a_plain") && In(eng, Zone.Graveyard, "a_mine"), "both Auras followed");
            Assert.Equal(1, Checks(eng, "704.5m", from), "in one check (704.3)");
            Assert.Equal(2, eng.Log.Skip(from).OfType<StateBasedActionsEvent>().Single(e => e.Actions.Any(a => a.Rule == "704.5m")).Actions.Length, "two actions");
            Done(eng);
        }
        Run();
        Fails("without 704.5m the Auras lie on the battlefield", Auras.Ablation.NoSba, Run);
    }
    /// <summary>702.16c (Feat of Resistance, Brave the Elements): a white Aura falls off; an Equipment of no colour stays.</summary>
    [MtgTest]
    public static void Test_Aura_ProtectionFromItsColour()
    {
        foreach (var spell in new[] { "a_feat", "a_brave" })
        {
            var eng = New(2, "a_whitebear a_blade", hand: "a_plain a_land " + spell);
            int bear = On(eng, "a_whitebear");
            CastAndSettle(eng, "a_plain", bear);
            LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_blade"), 0, bear)); Settle(eng);
            CastNaming(eng, spell, spell == "a_feat" ? bear : null);
            Assert.True(In(eng, Zone.Graveyard, "a_plain"), spell + ": the white Aura is in the graveyard");
            Assert.Equal<int?>(bear, HostId(eng, "a_blade"), spell + ": the colourless Equipment stays");
            Done(eng);
        }
    }
    /// <summary>303.4c, 109.5; ruling 2017-04-18 (the Cartouches): "enchant creature you control" when the creature changes controller. The Aura
    /// changing controller, or both, is the same test on a prepared state: nothing in the engine takes control of an Aura.</summary>
    [MtgTest]
    public static void Test_Aura_EnchantCreatureYouControl_ControlChanges()
    {
        var eng = New(2, "a_steal", "a_bear", theirHand: "a_mine");
        int bear = On(eng, "a_bear");
        Put(eng, 1, "a_mine", bear);
        Assert.Equal<int?>(bear, HostId(eng, "a_mine"), "their Aura on their creature");
        int aura = On(eng, "a_mine");
        bool Legal(int auraOf, int bearOf)
        {
            var s = eng.State with { Objects = eng.State.Objects.SetItem(aura, O(eng, aura) with { ControllerIndex = auraOf }).SetItem(bear, O(eng, bear) with { ControllerIndex = bearOf }) };
            return Auras.LegalHost(aura, eng.Cards.Get("a_mine"), new[] { "W" }, EffectHooks.DerivedController(s.Objects[aura], s, eng.Cards), s.Objects[bear], s, eng.Cards);
        }
        Assert.True(Legal(1, 1) && Legal(0, 0), "the same player controls both: it stays");
        Assert.False(Legal(0, 1) || Legal(1, 0), "different players: it can't");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_steal"), 0, bear)); Settle(eng);
        Assert.True(In(eng, Zone.Graveyard, "a_mine"), "you took the creature: their Aura is in the graveyard");
        Done(eng);
    }
    /// <summary>303.4c, 704.5m-n: on something that stops being a creature an Aura falls off and an Equipment is only unattached.</summary>
    [MtgTest]
    public static void Test_Aura_HostStopsBeingACreature()
    {
        var eng = New(2, "a_bear a_blade", hand: "a_plain a_nocreatures");
        int bear = On(eng, "a_bear");
        CastAndSettle(eng, "a_plain", bear);
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_blade"), 0, bear)); Settle(eng);
        CastAndSettle(eng, "a_nocreatures");
        Assert.True(In(eng, Zone.Graveyard, "a_plain"), "the Aura is in the graveyard");
        Assert.True(On(eng, "a_blade") >= 0 && HostId(eng, "a_blade") == null, "the Equipment stays, unattached");
        Done(eng);
    }
    /// <summary>616.1 on two Auras that fall off in one check, both orders: one check, one group, the rest runs after each answer.</summary>
    [MtgTest]
    public static void Test_Aura_704_5m_TwoAuras_TwoReplacements_BothOrders()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var eng = New(2, "a_bear", hand: "a_plain a_mine a_rest a_bounce");
            int bear = On(eng, "a_bear");
            CastAndSettle(eng, "a_plain", bear); CastAndSettle(eng, "a_mine", bear);
            Put(eng, 0, "a_rest"); Put(eng, 0, "a_bounce");
            int from = eng.Log.Count;
            eng.TestMoveObject(bear, Zone.Exile);
            int asked = 0;
            while (eng.Pending is ReplacementOrderRequest ro)
            {
                asked++;
                var ids = ro.CandidateReplacementIds;
                LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, reverse ? ids.Reverse().ToImmutableArray() : ids)));
            }
            Assert.Equal(2, asked, "each Aura's move is ordered");
            var z = reverse ? Zone.Hand : Zone.Exile;
            Assert.True(In(eng, z, "a_plain") && In(eng, z, "a_mine"), $"the first replacement applied decides ({z})");
            Assert.Equal(1, Checks(eng, "704.5m", from), "one check");
            Done(eng);
        }
    }

    // ---------------------------------------------------------------- Ossification (303.4c, 610.3)
    /// <summary>205.4c, 303.4a: only a basic land you control. (Nothing in the engine makes a land nonbasic or takes control of one, so "stops
    /// being basic" and "stops being yours" are the legality test on a prepared state; ruling 2013-09-15, Chained to the Rocks.)</summary>
    [MtgTest]
    public static void Test_Aura_Ossification_BasicLandYouControl()
    {
        void Run()
        {
            var eng = New(2, "plains plateau", "plains a_bear", hand: "a_bone");
            int mine = On(eng, "plains", 0), dual = On(eng, "plateau"), theirs = On(eng, "plains", 1);
            var pr = (PriorityActionRequest)eng.Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "a_bone"))));
            var q = (TargetSelectionRequest)eng.Pending!;
            var opts = q.Options.Select(o => o.Id).ToHashSet();
            Assert.True(opts.Contains(mine) && !opts.Contains(dual) && !opts.Contains(theirs), "your basic land; not a nonbasic one, not theirs");
            LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, mine)))));
            Pay(eng); Settle(eng);
            Assert.True(In(eng, Zone.Exile, "a_bear"), "the creature is exiled");
            int aura = On(eng, "a_bone"); var def = eng.Cards.Get("a_bone");
            bool Legal(GameState s, int host) => Auras.LegalHost(aura, def, new[] { "W" }, 0, s.Objects[host], s, eng.Cards);
            Assert.True(Legal(eng.State, mine), "legal now");
            Assert.False(Legal(eng.State with { Objects = eng.State.Objects.SetItem(mine, O(eng, mine) with { ControllerIndex = 1 }) }, mine), "another player's: 704.5m takes it");
            Assert.False(Legal(eng.State with { Objects = eng.State.Objects.SetItem(mine, O(eng, mine) with { DefinitionId = "plateau" }) }, mine), "no longer basic: 704.5m takes it");
            Done(eng);
        }
        Run();
        Fails("a candidate without supertypes finds no basic land", Auras.Ablation.ShortHost, Run);
    }
    [MtgTest]
    public static void Test_Aura_Ossification_LandDestroyed()
    {
        var eng = New(2, "plains", "a_bear a_dragon", hand: "a_bone");
        Cast(eng, "a_bone", On(eng, "plains", 0)); Settle(eng, On(eng, "a_dragon"));
        Assert.True(In(eng, Zone.Exile, "a_dragon") && On(eng, "a_bear") >= 0, "the chosen creature is exiled");
        Destroy(eng, On(eng, "plains", 0));
        Assert.True(In(eng, Zone.Graveyard, "a_bone"), "704.5m");
        Assert.Equal(1, O(eng, On(eng, "a_dragon")).ControllerIndex, "and the card is back, its owner's (610.3c)");
        Done(eng);
    }
    /// <summary>Rulings 2023-02-04: gone before its trigger resolves, nothing is exiled; an exiled token never returns; an enchanted and equipped
    /// creature leaves its Auras for the graveyard and its Equipment on the battlefield.</summary>
    [MtgTest]
    public static void Test_Aura_Ossification_Rulings()
    {
        var eng = New(2, "plains", "a_bear", hand: "a_bone a_kill");
        Cast(eng, "a_bone", On(eng, "plains", 0));
        LeaveForced.Until(eng, e => On(e, "a_bone") >= 0 && !e.State.Stack.IsEmpty && LeaveForced.PriorityFor(e, 0, false) || e.Pending is AbilityTargetsRequest);
        if (eng.Pending is AbilityTargetsRequest t) LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(t.Options[0].Type, t.Options[0].Id)))));
        Cast(eng, "a_kill", On(eng, "a_bone")); Settle(eng);
        Assert.True(On(eng, "a_bear") >= 0, "it left first: nothing exiled");
        Done(eng);

        eng = New(2, "plains", "a_token", hand: "a_bone");
        int cat = eng.State.Battlefield.First(x => O(eng, x).IsToken);
        Cast(eng, "a_bone", On(eng, "plains", 0)); Settle(eng, cat);
        Assert.False(eng.State.Battlefield.Any(x => O(eng, x).IsToken), "the token is exiled");
        CastAndSettleKill(eng, "a_bone");
        Assert.False(eng.State.Objects.Values.Any(o => o.IsToken), "and never returns (111.7)");
        Done(eng);

        eng = New(2, "plains", "a_bear a_blade", hand: "a_bone a_plain");
        int bear = On(eng, "a_bear");
        CastAndSettle(eng, "a_plain", bear);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 1, true));
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 1, On(eng, "a_blade"), 0, bear));
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        Assert.Equal<int?>(bear, HostId(eng, "a_blade"), "setup: equipped");
        Cast(eng, "a_bone", On(eng, "plains", 0)); Settle(eng, bear);
        Assert.True(In(eng, Zone.Exile, "a_bear") && In(eng, Zone.Graveyard, "a_plain"), "the Aura is in the graveyard");
        Assert.True(On(eng, "a_blade") >= 0 && HostId(eng, "a_blade") == null, "the Equipment stays");
        Done(eng);
    }

    // ---------------------------------------------------------------- entering without being cast (303.4f-g)
    private static GameEngine Light(GameEngine eng, int target) { Cast(eng, "a_light"); Through(eng, -1, target); Assert.True(!eng.State.Battlefield.Contains(target), "setup: exiled"); return eng; }
    /// <summary>A game where player 1's <paramref name="aura"/> on <paramref name="host"/> is exiled by player 0's Banishing Light.</summary>
    private static GameEngine Exiled(string aura, string host, string mine, string theirs, int players = 2, string third = "", string hand = "")
    {
        var eng = New(players, mine, theirs, third, hand: "a_light " + hand, theirHand: aura);
        eng.TestMoveObject(Card(eng, 1, aura), Zone.Battlefield);
        Through(eng, eng.State.Battlefield.First(x => O(eng, x).DefinitionId == host));
        return Light(eng, On(eng, aura));
    }
    /// <summary>303.4f; ruling 2025-07-25 (Banishing Light): its owner chooses, nothing is targeted, so your hexproof creature is a choice.</summary>
    [MtgTest]
    public static void Test_Aura_BanishingLightGivesItBack()
    {
        var eng = Exiled("a_plain", "a_bear", "a_hex a_shroud a_pro a_art", "a_bear");
        CastAndSettleKill(eng, "a_light");
        var q = Asked(eng, 1);
        Assert.True(Options(q).SetEquals(new[] { On(eng, "a_hex"), On(eng, "a_shroud"), On(eng, "a_bear") }), "every creature but the one with protection from white");
        Assert.True(In(eng, Zone.Exile, "a_plain"), "still in exile while it is asked");
        foreach (var bad in new[] { "", "none", "9999", On(eng, "a_art").ToString(CultureInfo.InvariantCulture), On(eng, "a_pro").ToString(CultureInfo.InvariantCulture), "x" })
            Assert.False(Say(eng, bad).Ok, $"'{bad}' refused (I15)");
        Assert.True(eng.Pending is EntryChoiceRequest p && p.RequestId == q.RequestId, "the same question stays");
        Choose(eng, On(eng, "a_hex")); Settle(eng);
        Assert.Equal<int?>(On(eng, "a_hex"), HostId(eng, "a_plain"), "on the hexproof creature");
        Assert.Equal((3, 3), PT(eng, On(eng, "a_hex")), "with its bonus");
        // It dies again: the link is used up, nothing comes back a second time.
        Destroy(eng, On(eng, "a_hex"));
        Assert.True(In(eng, Zone.Graveyard, "a_plain") && !(eng.State.ExileLinks?.Any() == true), "graveyard, no link left");
        Done(eng);
    }
    /// <summary>303.4g; the same ruling: with nothing to enchant it stays in exile for good. No event names it, and a replacement of its entry
    /// has not applied.</summary>
    [MtgTest]
    public static void Test_Aura_NothingToEnchant_StaysWhereItIs()
    {
        var eng = Exiled("a_plain", "a_bear", "a_tapped a_pro", "a_bear");
        Destroy(eng, On(eng, "a_bear"));
        int from = eng.Log.Count, card = eng.State.Objects.Values.First(o => o.DefinitionId == "a_plain").Id;
        CastAndSettleKill(eng, "a_light");
        Assert.True(O(eng, card).Zone == Zone.Exile && !(eng.State.ExileLinks?.Any() == true), "the same object, in exile, its link gone");
        Assert.False(eng.Log.Skip(from).Any(e => e is ObjectMovedZoneEvent m && m.OldObjectId == card || e is ReplacementAppliedEvent), "no event at all");
        Put(eng, 1, "plains"); // the game goes on
        Assert.Equal(Zone.Exile, O(eng, card).Zone, "for good");
        Done(eng);
        // From the graveyard it stays there too (from the library: Test_Aura_SearchedOntoTheBattlefield).
        eng = New(2, "a_back a_art", hand: "a_plain");
        eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, "a_plain"), Zone.Graveyard);
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_back"))); Settle(eng);
        Assert.True(In(eng, Zone.Graveyard, "a_plain") && eng.State.Stack.IsEmpty, "the ability resolved, the card stayed");
        Done(eng);
    }
    /// <summary>Ruling 2020-08-07 (Open the Vaults): a bad choice that is the only one must be taken.</summary>
    [MtgTest]
    public static void Test_Aura_OnlyABadChoice()
    {
        var eng = Exiled("a_plain", "a_bear", "a_dragon", "a_bear");
        Destroy(eng, On(eng, "a_bear"));
        CastAndSettleKill(eng, "a_light");
        Assert.True(Options(Asked(eng, 1)).SetEquals(new[] { On(eng, "a_dragon") }), "only their opponent's creature");
        Assert.False(Say(eng, "none").Ok, "it can't be declined");
        Choose(eng, On(eng, "a_dragon")); Settle(eng);
        Assert.Equal((3, 3), PT(eng, On(eng, "a_dragon")), "it helps the opponent");
        Done(eng);
    }
    /// <summary>610.3d, 303.4f; rulings 2020-11-10 (Triumphant Reckoning), 2020-08-07 (Open the Vaults): the Aura can't go on a creature that
    /// returns in the same event, whichever Light holds which; one Light after the other, it can.</summary>
    [MtgTest]
    public static void Test_Aura_ReturnsTogetherWithACreature()
    {
        void Run()
        {
            foreach (bool auraFirst in new[] { true, false })
                foreach (bool together in new[] { true, false })
                {
                    var eng = New(2, "a_hex", "a_dragon a_bear", hand: "a_light a_light a_sweep", theirHand: "a_plain");
                    Put(eng, 1, "a_plain", On(eng, "a_bear"));
                    Light(eng, auraFirst ? On(eng, "a_plain") : On(eng, "a_dragon"));
                    int first = On(eng, "a_light");
                    Light(eng, auraFirst ? On(eng, "a_dragon") : On(eng, "a_plain"));
                    int second = eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "a_light" && x != first);
                    if (together) CastAndSettle(eng, "a_sweep");
                    else { Destroy(eng, auraFirst ? second : first); Destroy(eng, auraFirst ? first : second); }
                    var o = Options(Asked(eng, 1));
                    Assert.True(o.Contains(On(eng, "a_bear")) && o.Contains(On(eng, "a_hex")), "what was there before");
                    if (together) Assert.False(On(eng, "a_dragon") is var d && d >= 0 && o.Contains(d), "not the creature entering with it");
                    else Assert.True(o.Contains(On(eng, "a_dragon")), "back already: it can be chosen");
                    Choose(eng, On(eng, "a_bear")); Settle(eng);
                    Assert.True(On(eng, "a_dragon") >= 0 && HostId(eng, "a_plain") == On(eng, "a_bear"), "both are back");
                    Done(eng);
                }
        }
        Run();
        Fails("hosts read from the live state offer the creature entering with it", Auras.Ablation.LiveHosts, Run);
    }
    /// <summary>Ruling 2007-02-01 (Retether): two Auras returning in one event: neither sees what the other gives (here the subtype Dragon).</summary>
    [MtgTest]
    public static void Test_Aura_TwoAurasInOneEvent()
    {
        foreach (bool giftFirst in new[] { true, false })
        {
            var eng = New(2, "", "a_dragon a_bear", hand: "a_light a_light a_sweep", theirHand: "a_hexgift a_dragononly");
            int dragon = On(eng, "a_dragon"), bear = On(eng, "a_bear");
            Put(eng, 1, "a_hexgift", bear); Put(eng, 1, "a_dragononly", dragon);
            Light(eng, On(eng, giftFirst ? "a_hexgift" : "a_dragononly")); Light(eng, On(eng, giftFirst ? "a_dragononly" : "a_hexgift"));
            CastAndSettle(eng, "a_sweep");
            for (int i = 0; i < 2; i++)
            {
                var q = Asked(eng, 1);
                bool gift = q.DefinitionId == "a_hexgift";
                Assert.True(Options(q).SetEquals(gift ? new[] { dragon, bear } : new[] { dragon }), gift ? "any creature" : "only what was a Dragon before");
                Choose(eng, gift ? bear : dragon);
            }
            Settle(eng);
            Assert.True(HostId(eng, "a_hexgift") == bear && HostId(eng, "a_dragononly") == dragon, "both back");
            Done(eng);
        }
    }
    /// <summary>101.4; ruling 2020-08-07 (Open the Vaults): Auras of several owners in one event: asked in turn order from the active player.</summary>
    [MtgTest]
    public static void Test_Aura_TwoOwners_TurnOrder()
    {
        void Run()
        {
            var eng = New(3, "a_bear", hand: "a_light a_sweep a_plain", theirHand: "a_plain", thirdHand: "a_light");
            int bear = On(eng, "a_bear");
            Put(eng, 1, "a_plain", bear); int second = On(eng, "a_plain");
            Light(eng, second); // the later player's Aura is exiled first
            Put(eng, 0, "a_plain", bear); int own = On(eng, "a_plain");
            // Banishing Light takes an opponent's permanent: your own Aura is exiled by the third player's Light.
            Put3(eng, own);
            CastAndSettle(eng, "a_sweep");
            Assert.Equal(0, Asked(eng).PlayerIndex, "the active player first");
            Choose(eng, bear);
            Assert.Equal(1, Asked(eng).PlayerIndex, "then the next in turn order");
            Choose(eng, bear); Settle(eng);
            Assert.Equal((4, 4), PT(eng, bear), "both on it");
            Done(eng);
        }
        Run();
        Fails("in the order the links were made", Auras.Ablation.SeatOrder, Run);
        static void Put3(GameEngine eng, int target)
        {
            eng.TestMoveObject(Card3(eng), Zone.Battlefield); Settle(eng, target);
            Assert.False(eng.State.Battlefield.Contains(target), "setup: exiled by the third player");
        }
        static int Card3(GameEngine eng) => eng.State.Objects.Values.First(o => o.OwnerIndex == 2 && o.DefinitionId == "a_light").Id;
    }

    /// <summary>303.4f, 603.6a: Ossification comes back only onto a basic land of its owner, and its trigger happens again with a new target.</summary>
    [MtgTest]
    public static void Test_Aura_BanishingLightGivesOssificationBack()
    {
        var eng = New(2, "a_bear a_dragon plains", "plains plains", hand: "a_light", theirHand: "a_bone");
        eng.TestMoveObject(Card(eng, 1, "a_bone"), Zone.Battlefield);
        int theirLand = On(eng, "plains", 1);
        Choose(eng, theirLand); Settle(eng, On(eng, "a_bear"));
        Assert.True(In(eng, Zone.Exile, "a_bear"), "setup: your creature is exiled");
        Light(eng, On(eng, "a_bone"));
        Assert.True(On(eng, "a_bear") >= 0, "Ossification left: your creature is back (610.3)");
        CastAndSettleKill(eng, "a_light");
        Assert.True(Options(Asked(eng, 1)).All(x => O(eng, x).ControllerIndex == 1 && O(eng, x).DefinitionId == "plains"), "only their own basic lands");
        Choose(eng, theirLand); Settle(eng, On(eng, "a_dragon"));
        Assert.True(In(eng, Zone.Exile, "a_dragon") && On(eng, "a_bear") >= 0, "a new trigger, a new target");
        Done(eng);
    }
    /// <summary>303.4f from the library: a search puts the Aura onto the battlefield, its controller chooses; with nothing to enchant it stays in
    /// the library (303.4g) and the search ends as usual.</summary>
    [MtgTest]
    public static void Test_Aura_SearchedOntoTheBattlefield()
    {
        foreach (bool creature in new[] { true, false })
        {
            var eng = New(2, creature ? "a_bear a_art" : "a_art", hand: "a_fetchaura a_plain");
            int card = TestHelpers.HandCardOf(eng, 0, "a_plain");
            eng.TestMoveObject(card, Zone.Library);
            int lib = eng.State.Players[0].Library.Length;
            CastAndSettle(eng, "a_fetchaura");
            if (creature) { Choose(eng, On(eng, "a_bear")); Settle(eng); Assert.Equal((3, 3), PT(eng, On(eng, "a_bear")), "on the creature"); }
            else Assert.Equal(lib, eng.State.Players[0].Library.Length, "still in the library");
            Assert.True(eng.Log.OfType<LibraryShuffledEvent>().Any(), "shuffled either way");
            Done(eng);
        }
    }

    // ---------------------------------------------------------------- 616.1, pauses and leaving (I18, 800.4a)
    private static int OrderOf(GameEngine eng, bool reverse, int player)
    {
        var ro = eng.Pending as ReplacementOrderRequest ?? throw new Exception("expected a 616.1 order, got " + eng.Pending?.GetType().Name);
        Assert.Equal(player, ro.PlayerIndex, "who orders (616.1)");
        LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, reverse ? ro.CandidateReplacementIds.Reverse().ToImmutableArray() : ro.CandidateReplacementIds)));
        return ro.CandidateReplacementIds.Length;
    }
    /// <summary>An Aura spell entering under two replacements, both orders: its target is read again after the pause.</summary>
    [MtgTest]
    public static void Test_Aura_SpellUnderTwoReplacements_BothOrders()
    {
        void Run()
        {
            foreach (bool reverse in new[] { false, true })
            {
                var eng = New(2, "a_bear a_dragon a_tapped a_tapped2", hand: "a_plain");
                CastAndSettle(eng, "a_plain", On(eng, "a_dragon"));
                Assert.Equal(2, OrderOf(eng, reverse, 0), "two entry replacements"); Settle(eng);
                Assert.True(HostId(eng, "a_plain") == On(eng, "a_dragon") && O(eng, On(eng, "a_plain")).Tapped, "tapped, on its target; nothing was asked");
                Done(eng);
            }
        }
        Run();
        Fails("a resumed Aura spell that forgot its target goes to the graveyard", Auras.Ablation.HostLostInPause, Run);
    }
    /// <summary>800.4a, 608.3b: the target's owner leaves while the order is asked: nothing to enchant, so the graveyard.</summary>
    [MtgTest]
    public static void Test_Aura_SpellPaused_TargetLeaves()
    {
        var eng = New(3, "a_tapped a_tapped2 a_bear", "a_dragon", hand: "a_plain");
        CastAndSettle(eng, "a_plain", On(eng, "a_dragon"));
        Assert.True(eng.Pending is ReplacementOrderRequest, "setup: paused");
        eng.LeavePlayer(1);
        if (eng.Pending is ReplacementOrderRequest) OrderOf(eng, false, 0);
        Settle(eng);
        Assert.True(In(eng, Zone.Graveyard, "a_plain") && eng.State.Stack.IsEmpty, "in the graveyard, not on your own creature");
        Done(eng);
    }
    /// <summary>614.6: an Aura spell put into exile as it would enter is attached to nothing.</summary>
    [MtgTest]
    public static void Test_Aura_SpellRedirectedToExile()
    {
        void Run()
        {
            var eng = New(2, "a_bear a_toexile", hand: "a_plain");
            CastAndSettle(eng, "a_plain", On(eng, "a_bear"));
            Assert.True(In(eng, Zone.Exile, "a_plain"), "exiled");
            Done(eng); // ValidateState: nothing off the battlefield is attached
        }
        Run();
        Fails("a redirected Aura keeps its host", Auras.Ablation.HostKeptOnRedirect, Run);
    }
    /// <summary>An Aura coming back under two replacements, both orders: entry modifications first, then what it enchants; and two
    /// redirections, where the first applied decides and nothing is asked.</summary>
    [MtgTest]
    public static void Test_Aura_ReturnUnderTwoReplacements_BothOrders()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var eng = Exiled("a_plain", "a_bear", "a_dragon a_tapped a_tapped2", "a_bear");
            CastAndSettleKill(eng, "a_light");
            OrderOf(eng, reverse, 1);
            Assert.True(Options(Asked(eng, 1)).SetEquals(new[] { On(eng, "a_dragon"), On(eng, "a_bear") }), "asked after the order");
            Choose(eng, On(eng, "a_bear")); Settle(eng);
            Assert.True(HostId(eng, "a_plain") == On(eng, "a_bear") && O(eng, On(eng, "a_plain")).Tapped, "tapped, on the chosen creature");
            Done(eng);

            eng = Exiled("a_plain", "a_bear", "a_tohand a_tograve", "a_bear");
            CastAndSettleKill(eng, "a_light");
            OrderOf(eng, reverse, 1); Settle(eng);
            Assert.True(In(eng, reverse ? Zone.Graveyard : Zone.Hand, "a_plain"), "the first replacement applied decides; nothing asked");
            Done(eng);
        }
    }
    /// <summary>800.4a: the chooser leaves: the card leaves with its owner. The owner of a listed creature leaves: asked again without it.</summary>
    [MtgTest]
    public static void Test_Aura_LeaveWhileAsked()
    {
        var eng = Exiled("a_plain", "a_bear", "a_dragon", "a_bear", players: 3, third: "a_hex");
        CastAndSettleKill(eng, "a_light");
        int gone = On(eng, "a_hex");
        Assert.True(Options(Asked(eng, 1)).Contains(gone), "setup: listed");
        eng.LeavePlayer(2);
        Assert.True(Options(Asked(eng, 1)).SetEquals(new[] { On(eng, "a_dragon"), On(eng, "a_bear") }), "asked again, live options");
        Choose(eng, On(eng, "a_dragon")); Settle(eng);
        Assert.Equal<int?>(On(eng, "a_dragon"), HostId(eng, "a_plain"), "there");
        Done(eng);

        eng = Exiled("a_plain", "a_bear", "a_dragon", "a_bear", players: 3);
        CastAndSettleKill(eng, "a_light");
        Asked(eng, 1);
        eng.LeavePlayer(1); Settle(eng);
        Assert.False(eng.State.Objects.Values.Any(o => o.DefinitionId == "a_plain"), "gone with its owner");
        Done(eng);
    }
    /// <summary>I18: the order is asked again after a leave, so the choices made under the old order are asked again too; none is read as an
    /// answer to another question.</summary>
    [MtgTest]
    public static void Test_Aura_OrderThenQuestionThenLeave()
    {
        void Run()
        {
            var eng = Exiled("a_chooser", "a_bear", "a_dragon", "a_bear", players: 3, third: "a_tapped");
            CastAndSettleKill(eng, "a_light");
            Assert.Equal(3, OrderOf(eng, false, 1), "two choices of its own and the third player's");
            string[] picks = { "Bear", "W" };
            void Answer(string kind) { var q = (EntryChoiceRequest)eng.Pending!; Assert.Equal(kind, q.EntryKind, "asked in the chosen order"); LeaveForced.Ok(Say(eng, kind == "color" ? picks[1] : picks[0])); }
            string first = ((EntryChoiceRequest)eng.Pending!).EntryKind, second = first == "color" ? "creatureType" : "color";
            Answer(first); Answer(second); Asked(eng, 1);
            eng.LeavePlayer(2);
            Assert.Equal(2, OrderOf(eng, true, 1), "the order again, without the leaver's");
            Answer(second); Answer(first);
            Choose(eng, On(eng, "a_dragon")); Settle(eng);
            var a = O(eng, On(eng, "a_chooser"));
            Assert.True(a.ChosenColor == "W" && a.ChosenType == "Bear" && HostId(eng, "a_chooser") == On(eng, "a_dragon"), "every answer went to its own question");
            Done(eng);
        }
        Run();
        Fails("answers kept from the old order", Auras.Ablation.AnswersKept, Run);
    }
    /// <summary>104.4b, INT-1: "goes to the battlefield instead of the graveyard" on an Aura with nothing to enchant: 704.5m finds it again and
    /// nothing changes (303.4g keeps it where it is), a loop nobody can stop, so a draw. With another creature there it moves over instead.</summary>
    [MtgTest]
    public static void Test_Aura_LoopIsADraw()
    {
        foreach (bool other in new[] { false, true })
        {
            var eng = New(2, "a_bear a_undying" + (other ? " a_dragon" : ""), hand: "a_plain");
            int bear = On(eng, "a_bear");
            CastAndSettle(eng, "a_plain", bear);
            eng.TestMoveObject(bear, Zone.Exile);
            if (!other)
            {
                Assert.True(eng.State.IsGameOver && eng.State.Players.All(p => p.IsAlive), "the game is a draw (104.4b)");
                Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equality");
                continue;
            }
            Choose(eng, On(eng, "a_dragon")); Settle(eng);
            Assert.Equal<int?>(On(eng, "a_dragon"), HostId(eng, "a_plain"), "a new object on the other creature");
            Done(eng);
        }
    }
    /// <summary>400.7: exiled and given back twice: a new object and a new choice each time.</summary>
    [MtgTest]
    public static void Test_Aura_ReturnTwice_EachTimeAsked()
    {
        var eng = Exiled("a_plain", "a_bear", "a_dragon", "a_bear", hand: "a_light");
        CastAndSettleKill(eng, "a_light");
        Choose(eng, On(eng, "a_dragon")); Settle(eng);
        Light(eng, On(eng, "a_plain"));
        CastAndSettleKill(eng, "a_light");
        Choose(eng, On(eng, "a_bear")); Settle(eng);
        Assert.Equal<int?>(On(eng, "a_bear"), HostId(eng, "a_plain"), "a new object, a new choice (400.7)");
        Done(eng);
    }

    // ---------------------------------------------------------------- cards that were waiting for Auras (step 4)
    [MtgTest]
    public static void Test_Aura_OpenTheArmory_FindsOne()
    {
        var eng = New(2, "", hand: "a_armory a_plain");
        eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, "a_plain"), Zone.Library);
        CastAndSettle(eng, "a_armory");
        Assert.True(TestHelpers.HandCardOf(eng, 0, "a_plain") >= 0, "the Aura is in hand");
        Done(eng);
    }
    [MtgTest]
    public static void Test_Aura_SigardasAid_InstantSpeed()
    {
        foreach (bool aid in new[] { true, false })
        {
            var eng = New(2, aid ? "sigardas_aid a_bear" : "a_bear", hand: "a_plain");
            LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
            int h = TestHelpers.HandCardOf(eng, 0, "a_plain");
            Assert.Equal(aid, ((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == h), "on the opponent's turn");
            if (aid) { CastAndSettle(eng, "a_plain", On(eng, "a_bear")); Assert.Equal((3, 3), PT(eng, On(eng, "a_bear")), "cast then"); }
            Done(eng);
        }
    }
    [MtgTest]
    public static void Test_Aura_ThranPowerSuit_CountsOne()
    {
        var eng = New(2, "a_bear", hand: "a_plain thran_power_suit");
        int bear = On(eng, "a_bear");
        CastAndSettle(eng, "a_plain", bear);
        Put(eng, 0, "thran_power_suit");
        TestHelpers.PlayLandThenTapAll(eng, 0);
        for (int i = 0; i < 6 && !eng.State.Players[0].Mana.CanPay(ManaCost.Parse("{2}")); i++)
        {
            int turn = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > turn);
            TestHelpers.PlayLandThenTapAll(eng, 0);
        }
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "thran_power_suit"), 0, bear)); Settle(eng);
        Assert.Equal((5, 5), PT(eng, bear), "2/2, the Aura's +1/+1, and +1/+1 for each of the Aura and the Suit");
        Done(eng);
    }
    [MtgTest]
    public static void Test_Aura_Koll_EnchantedCreatureComesBack()
    {
        var eng = New(2, "koll_the_forgemaster a_bear a_dragon", hand: "a_plain");
        CastAndSettle(eng, "a_plain", On(eng, "a_bear"));
        Destroy(eng, On(eng, "a_dragon"));
        Assert.True(In(eng, Zone.Graveyard, "a_dragon"), "not enchanted: it stays dead");
        Destroy(eng, On(eng, "a_bear"));
        Assert.True(In(eng, Zone.Hand, "a_bear") && In(eng, Zone.Graveyard, "a_plain"), "enchanted as it died: back in hand, the Aura in the graveyard");
        Done(eng);
    }
    private static void Attack(GameEngine eng, int attacker, Func<GameEngine, bool> until)
    {
        for (int i = 0; i < 400 && !until(eng); i++)
            switch (eng.Pending)
            {
                case DeclareAttackersRequest d:
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, d.PlayerIndex == 0 && d.LegalAttackers.Any(a => a.CreatureId == attacker) ? ImmutableArray.Create(new AttackAssignment(attacker, 1)) : ImmutableArray<AttackAssignment>.Empty))); break;
                case AbilityTargetsRequest t: LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(new Target(t.Options[0].Type, t.Options[0].Id))))); break;
                case PriorityActionRequest pr: LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        Assert.True(until(eng), "the attack got there");
    }
    private static void NextTurnOf0(GameEngine eng) { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t); }
    /// <summary>Reyav sees an enchanted attacker; Warchanter Skald makes a Dwarf when it becomes tapped while enchanted.</summary>
    [MtgTest]
    public static void Test_Aura_Reyav_And_WarchanterSkald()
    {
        foreach (bool enchanted in new[] { true, false })
        {
            var eng = New(2, "reyav_master_smith warchanter_skald", hand: "a_plain");
            int skald = On(eng, "warchanter_skald");
            if (enchanted) CastAndSettle(eng, "a_plain", skald);
            NextTurnOf0(eng);
            Attack(eng, skald, e => e.State.Combat is { } c && c.Attackers.Any(a => a.AttackerId == skald) && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest);
            Assert.Equal(enchanted, Has(eng, skald, "double_strike"), "Reyav");
            Assert.Equal(enchanted ? 1 : 0, eng.State.Battlefield.Count(x => O(eng, x).IsToken), "Warchanter Skald");
            Done(eng);
        }
    }
    [MtgTest]
    public static void Test_Aura_Sram_Draws()
    {
        var eng = New(2, "sram_senior_edificer", hand: "a_plain");
        int hand = eng.State.Players[0].Hand.Length;
        CastAndSettle(eng, "a_plain", On(eng, "sram_senior_edificer"));
        Assert.Equal(hand, eng.State.Players[0].Hand.Length, "one card cast, one drawn");
        Done(eng);
    }
    [MtgTest]
    public static void Test_Aura_Norika_CastsOneFromTheGraveyard()
    {
        var eng = New(2, "norika_yamazaki_the_poet", hand: "a_plain");
        int norika = On(eng, "norika_yamazaki_the_poet");
        eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, "a_plain"), Zone.Graveyard);
        NextTurnOf0(eng);
        Attack(eng, norika, e => e.State.Step == TurnStep.Main2 && e.State.ActivePlayer == 0 && e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.Stack.IsEmpty);
        int card = eng.State.Objects.Values.First(o => o.DefinitionId == "a_plain").Id;
        TestHelpers.Cast(eng, 0, card, norika); Settle(eng);
        Assert.Equal<int?>(norika, HostId(eng, "a_plain"), "cast from the graveyard, on Norika");
        Done(eng);
    }

    // ---------------------------------------------------------------- the loader (AuraRules; the manifest oracle agrees)
    [MtgTest]
    public static void Test_Aura_Loader_Refusals()
    {
        string E = Enchant(Creature);
        const string noncreature = ",\"types\":[\"Land\"]";
        string ChangeHost = "{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"addSubtypes\":[\"Forest\"]}";
        void Refused(string card, string cause, string part, string version = "0.43")
        {
            string json = "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
            var d = DslLoader.LoadFromJson(json).All.First(x => !x.Id.Contains("::"));
            Assert.True(!d.Supported && d.UnsupportedCause == cause && d.UnsupportedReason!.Contains(part, StringComparison.Ordinal), $"{part}: {d.Supported} {d.UnsupportedCause} {d.UnsupportedReason}");
            var (accepts, oracle) = Judge(json, version);
            Assert.True(!accepts && oracle == cause, $"the manifest oracle on '{part}': {oracle}");
        }
        void Loads(string card)
        {
            string json = File43(card); var d = DslLoader.LoadFromJson(json).All.First();
            Assert.True(d.Supported, d.UnsupportedReason ?? ""); Assert.True(Judge(json, "0.43").Accepts, "the oracle accepts");
        }
        foreach (var sel in new[] { Creature, Mine, noncreature, ",\"anyTypes\":[\"Artifact\",\"Creature\"]", ",\"notTypes\":[\"Land\"]", ",\"controller\":\"opponent\",\"types\":[\"Creature\"]", ",\"anyOf\":[{\"types\":[\"Creature\"]},{\"subtypes\":[\"Vehicle\"]}]", "" })
            Loads(C("x", "Enchantment", Aura, Enchant(sel)));
        Refused(C("x", "Enchantment", Aura), RejectionCauses.Constraint, "303.4a");
        Refused(C("x", "Enchantment", "", E), RejectionCauses.Constraint, "subtype Aura");
        Refused(C("x", "Artifact", ",\"subtypes\":[\"Equipment\"]", E), RejectionCauses.Constraint, "subtype Aura");
        Refused(C("x", "Enchantment", Aura, E, E), RejectionCauses.Unimplemented, "more than one enchant");
        Refused(C("x", "Enchantment", Aura, "{\"kind\":\"keyword\",\"keyword\":\"enchant\"}"), RejectionCauses.Slot, "needs 'selector'");
        Refused(C("x", "Enchantment", Aura, E, "{\"kind\":\"keyword\",\"keyword\":\"myriad\",\"selector\":{\"of\":\"permanent\"}}"), RejectionCauses.Slot, "belongs to enchant only");
        Refused(C("x", "Enchantment", Aura, E.Replace("\"selector\"", "\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"selector\"")), RejectionCauses.Slot, "takes no 'costs'");
        Refused(C("x", "Enchantment", Aura, Enchant("").Replace("permanent", "player")), RejectionCauses.Unimplemented, "a player");
        Refused(C("x", "Enchantment", Aura, Enchant("").Replace("permanent", "card")), RejectionCauses.Unimplemented, "a card in a graveyard");
        Refused(C("x", "Enchantment", Aura, Enchant(",\"state\":[\"tapped\"]")), RejectionCauses.Position, "state");
        Refused(C("x", "Enchantment Creature", Aura + PT22, E), RejectionCauses.Unimplemented, "303.4d");
        Refused(C("x", "Enchantment", Aura, Enchant(noncreature), ChangeHost), RejectionCauses.Unimplemented, "changing the types");
        Refused(C("x", "Artifact", ",\"subtypes\":[\"Equipment\"]", "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"ability\":" + E + "}"), RejectionCauses.Unimplemented, "a granted ability");
        Refused(C("x", "Creature", PT22, "{\"kind\":\"triggered\"," + SelfEnters + ",\"effects\":[{\"node\":\"createToken\",\"name\":\"R\",\"types\":[\"Artifact\"],\"subtypes\":[\"Aura\"],\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"), RejectionCauses.Unimplemented, "Aura token");
        // I13: an older file keeps its answer.
        Refused(C("x", "Enchantment", Aura), RejectionCauses.Unimplemented, "subtype 'Aura'", "0.42");
        // D98: counts with anyTypes, and "creature or planeswalker", from 0.43.
        Refused(C("x", "Artifact", ",\"subtypes\":[\"Equipment\"]", Bonus(1).Replace("\"power\":1", "\"power\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"]}}")), RejectionCauses.Position, "anyTypes", "0.42");
        string until = "{\"kind\":\"triggered\"," + SelfEnters + ",\"effects\":[{\"node\":\"moveZone\",\"destination\":\"exile\",\"until\":\"sourceLeaves\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"]}}]}";
        Loads(C("x", "Enchantment", "", until));
        Refused(C("x", "Enchantment", "", until), RejectionCauses.Unimplemented, "", "0.42");
        Refused(C("x", "Enchantment", "", until.Replace("\"Artifact\"", "\"Planeswalker\"")), RejectionCauses.Vocabulary, "Planeswalker", "0.42");
    }
    private static readonly Lazy<ManifestOracle> Oracle = new(() => new ManifestOracle(DslCapabilities.ToJson()));
    private static (bool Accepts, string? Cause) Judge(string json, string version)
    {
        var r = Oracle.Value.Check(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(), version);
        return (r.Supported, r.Cause);
    }
    /// <summary>The three cards: check-card passes, the oracle agrees and the text says what the card does.</summary>
    [MtgTest]
    public static void Test_Aura_Cards_CheckAndText()
    {
        foreach (var (f, says) in new[] { ("aura-ethereal-armor", "Enchanted creature gets +1/+1 for each enchantment you control"), ("aura-all-that-glitters", "for each artifact or enchantment you control"), ("aura-ossification", "exile target creature or planeswalker an opponent controls until") })
        {
            string json = Shape(f), r = CheckCard.RunJson(json);
            Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), $"{f}: {r}");
            Assert.True(Judge(json, "0.43").Accepts, f + ": the oracle agrees");
            var db = DslLoader.LoadFromJson(json); string text = Describe.Card(db.All.First(), db);
            Assert.True(text.Contains(says, StringComparison.Ordinal) && !text.Contains("quipped", StringComparison.Ordinal) && !text.Contains(Describe.Marker, StringComparison.Ordinal), text);
        }
    }
}
