using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Planeswalkers, the rule (D107): loyalty and loyalty abilities (306, 606), damage to them (120.3c), 0 loyalty (704.5i), attacking them (508.1b, 508.5, 510.1b, 702.19f), leaving combat
/// (506.4) and goad (701.15b). "Ro, the Emberwise" (data/shapes/walker-emberwise.json) and the "w_" cards are made up; the others are the shapes and compiled cards of older slices.
/// Every scenario ends with ValidateState and replay (Done). [wotc] = a Wizards ruling with its date.</summary>
public static class PlaneswalkerTests
{
    internal const string Ro = "emberwise_ro", File1 = "walker-emberwise";
    internal const string W3 = "w_three", W5 = "w_five", W1 = "w_one", Leg = "w_legend", Both = "w_both", You = "{\"of\":\"player\",\"controller\":\"you\"}", AnyT = "{\"of\":\"any\",\"mode\":\"target\"}";
    internal static string L(int n, string effects) => "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"loyalty\",\"amount\":" + n + "}],\"effects\":[" + effects + "]}";
    internal static string GainN(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string Hit(int n) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":" + AnyT + "}";
    internal static string Walker(int loyalty, string more = "", params string[] abilities) => ",\"loyalty\":" + loyalty + more + ",\"abilities\":[" + string.Join(",", abilities) + "]";
    private static string Toll(string id, string cost) => C(id, "Enchantment", "{1}", ",\"abilities\":[" + Batch4AttackCostTests.AttackCost(cost).Replace("\"defender\":\"you\"", "\"defender\":\"youOrPlaneswalkers\"") + "]");
    private static string Shot(string id, int n, string more = "") => C(id, "Instant", "{1}", ",\"colors\":[\"R\"]" + more + ",\"spell\":{\"targets\":\"targetAny\",\"effects\":[" + Hit(n) + "]}");
    private static readonly string Mourns = Gain("dies", "{\"of\":\"permanent\",\"types\":[\"Creature\"]}", 1);
    private static readonly string[] Extra =
    {
        C(W3, "Planeswalker", "{2}", Walker(3, "", L(1, GainN(1)), L(-3, GainN(5)))), C(W5, "Planeswalker", "{2}", Walker(5, "", L(-2, GainN(2)))), C(W1, "Planeswalker", "{1}", Walker(1)),
        C(Leg, "Planeswalker", "{2}", Walker(3, ",\"supertypes\":[\"Legendary\"]", L(0, GainN(1)))),
        C(Both, "Creature Planeswalker", "{2}", Body("Bear", 2, 4, Walker(4))), C("w_hard", "Planeswalker", "{2}", Walker(2, ",\"keywords\":[\"indestructible\"]")),
        C("w_red", "Planeswalker", "{2}", Walker(4, "", "{\"kind\":\"keyword\",\"keyword\":\"protection\",\"from\":{\"colors\":[\"R\"]}}")),
        Shot("w_shot2", 2), Shot("w_shot3", 3), Shot("w_shot5", 5),
        C("w_leech", "Creature", "{1}", Body("Bat", 5, 5, ",\"keywords\":[\"lifelink\"]")), C("w_ember", "Creature", "{1}", Body("Bird", 3, 3, ",\"colors\":[\"R\"]")), C("w_flier", "Creature", "{1}", Body("Bird", 1, 1, ",\"keywords\":[\"flying\"]")),
        C("w_four", "Creature", "{1}", Body("Ogre", 4, 4)), C("w_tramp", "Creature", "{1}", Body("Ogre", 5, 5, ",\"keywords\":[\"trample\",\"lifelink\"]")), C("w_dragon", "Creature", "{1}", Body("Dragon", 1, 1)),
        C("w_quick", "Creature", "{1}", Body("Dwarf", 3, 3, ",\"keywords\":[\"first_strike\"]")), C("w_twice", "Creature", "{1}", Body("Dwarf", 2, 2, ",\"keywords\":[\"double_strike\"]")),
        C("w_ward", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},\"instead\":{\"node\":\"gainLife\",\"amount\":1},\"duration\":\"whileSourceRemains\"}]"),
        Toll("w_annex", "{W/P}"), Toll("w_safety", "{2}"),
        // D108: UpToOneTests, AttackLimitTests, EachPlayerChoiceTests
        C("v_hex", "Creature", "{1}", Body("Elf", 1, 1, ",\"keywords\":[\"hexproof\"]")), C("v_tough", "Creature", "{1}", Body("Elf", 1, 1, ",\"keywords\":[\"indestructible\"]")), C("v_mourner", "Creature", "{1}", Body("Elf", 1, 1, ",\"abilities\":[" + Mourns + "]")),
        C("v_mournbot", "Artifact Creature", "{1}", Body("Golem", 1, 1, ",\"abilities\":[" + Mourns + "]")), C("v_both", "Artifact Enchantment", "{1}", ""), C("v_hexrock", "Artifact", "{1}", ",\"keywords\":[\"hexproof\"]"), C("v_hardrock", "Artifact", "{1}", ",\"keywords\":[\"indestructible\"]"),
        C("v_aura", "Enchantment", "{1}", ",\"subtypes\":[\"Aura\"],\"abilities\":[" + AuraTests.Enchant(",\"types\":[\"Creature\"]") + "]"),
        C("v_dusk", "Creature", "{1}", Body("Elf", 1, 1, ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"endStep\",\"source\":{\"of\":\"any\"}},\"effects\":[" + GainN(1) + "]}]")),
    };
    internal const string Emperor = "the_wandering_emperor", Wanderer = "the_eternal_wanderer", Slash = "banishing_slash", Druid = "druid_of_purification";
    private static readonly string[] Shapes = { File1, "walker-wandering-emperor", "walker-eternal-wanderer", "walker-banishing-slash", "walker-druid-of-purification", "b5-surge", "b5-cleaver", "b5-torbran", "b5-tempest", "e7a-sword-of-fire-and-ice", "x-magmaquake", "aura-ossification", "b6a3-banishing", "modes-tarrasque", "e9b-auron", "b4-card-blade-of-selves" };
    private static CardDatabase? _db;
    internal static CardDatabase Db2()
    {
        if (_db != null) return _db;
        var all = CombatCards.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Shapes.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", Extra.Append(Batch4DamageTests.Worship).Append(B1ProtectionTests.Boots).Append(Batch4AttackCostTests.Annex)) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    /// <summary>Player 0's main phase; everything listed has been there since before this turn. Player 0 has six Plateaus.</summary>
    internal static GameEngine Play(ulong seed, int players, (int P, string Id)[] perms, params string[] spells)
    { var eng = BoardOn(Db2(), seed, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, spells); Rested(eng); return eng; }
    internal static void With(Planeswalkers.Ablation a, Action run) { Planeswalkers.Test = a; try { run(); } finally { Planeswalkers.Test = 0; } }
    /// <summary>The scenario holds, and fails with this part of the rule taken out.</summary>
    internal static void Holds(Planeswalkers.Ablation without, Action run) { run(); With(without, () => B1ProtectionTests.Fails(run, without.ToString())); }
    internal static int Loyal(GameEngine eng, int id) => OnBf(eng, id) ? Planeswalkers.LoyaltyOf(O(eng, id)) : -1;
    internal static void Set(GameEngine eng, int id, int n) => eng.TestSetCounters(id, n, Planeswalkers.Counter);
    internal static SubmitResult Use(GameEngine eng, int id, int idx, int? target = null, int p = 0) { PassTo(eng, p); return ActivatedAbilityTests.Act(eng, p, id, idx, target); }
    internal static void No(SubmitResult r, string why, string what) => Assert.True(!r.Ok && r.Rejection!.Reason.Contains(why, StringComparison.Ordinal), $"{what}: refused with {why}, not {(r.Ok ? "accepted" : r.Rejection!.Reason)}");
    internal static List<int> Offered(GameEngine eng, int id) => ((PriorityActionRequest)eng.Pending!).Available.Where(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == id).Select(a => a.AbilityIndex).ToList();
    private static void Shoot(GameEngine eng, string spell, int target) { int h = Put(eng, 0, spell, Zone.Hand); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); TestHelpers.Cast(eng, 0, h, target); Settle(eng); }
    internal static AttackAssignment To(GameEngine eng, int attacker, int walker) => new(attacker, EffectHooks.DerivedController(O(eng, walker), eng.State, eng.Cards)) { PlaneswalkerId = walker };
    internal static AttackAssignment At(int attacker, int player) => new(attacker, player);
    internal static SubmitResult Tries(GameEngine eng, params AttackAssignment[] with) => eng.SubmitDecision(new DeclareAttackersResponse(Declares(eng, 0).RequestId, 0, with.ToImmutableArray()));
    internal static void Sends(GameEngine eng, params AttackAssignment[] with) => Ok(Tries(eng, with));
    internal static void AfterCombat(GameEngine eng) => CombatCards.At(eng, TurnStep.Main2, eng.State.TurnNumber);
    private static int Dealt(GameEngine eng, int to) => eng.Log.OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == to).Sum(d => d.Amount);
    private static int DealtTo(GameEngine eng, int player) => eng.Log.OfType<DamageDealtEvent>().Where(d => d.RecipientPlayerIndex == player && d.RecipientObjectId == null).Sum(d => d.Amount);

    // ------------------------------------------------------------------ loading, text, what a player sees
    [MtgTest]
    public static void Test_Planeswalker_LoadsAndSaysItsText()
    {
        LoadsAndSays(File1, "(loyalty 4)", "+1: You gain three life.", "0: Draw a card.", "\u22121: Add {R}{R}.", "\u22122: ", "two damage to any target");
        string annex = Describe.Card(Db2().Get("w_annex"), Db2());
        Assert.Contains(annex, "you or planeswalkers you control");
    }

    /// <summary>What an author can get wrong is refused at load, by the loader and by the oracle that reads the manifest only.</summary>
    [MtgTest]
    public static void Test_Planeswalker_NearMisses_Refused()
    {
        string gain = GainN(1), one = L(1, gain), tap = "{\"cost\":\"tap\"}";
        string Granted(string a) => "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\",\"ability\":" + a + "}";
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        void Never(string what, string card, string v = "0.46")
        {
            bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, v).Supported;
            if (loads || says) wrong.Add($"{what}: loader {loads}, oracle {says}");
        }
        Never("no loyalty", C("m", "Planeswalker", "{1}", "")); Never("loyalty 0", C("m", "Planeswalker", "{1}", Walker(0))); Never("X", C("m", "Planeswalker", "{1}", ",\"loyalty\":\"X\"")); Never("one and a half", C("m", "Planeswalker", "{1}", ",\"loyalty\":1.5"));
        Never("loyalty on a creature", C("m", "Creature", "{1}", Body("Bear", 1, 1, ",\"loyalty\":3"))); Never("a loyalty cost on an artifact", C("m", "Artifact", "{1}", ",\"abilities\":[" + one + "]"));
        Never("two costs", C("m", "Planeswalker", "{1}", Walker(3, "", one.Replace("}],\"effects", "}," + tap + "],\"effects"))));
        foreach (var f in new[] { "\"timing\":\"sorcery\"", "\"limit\":\"oncePerTurn\"", "\"zone\":\"graveyard\"" }) Never(f, C("m", "Planeswalker", "{1}", Walker(3, "", one.Replace("\"kind\":\"activated\"", "\"kind\":\"activated\"," + f))));
        Never("granted", C("m", "Planeswalker", "{1}", Walker(3, "", Granted(one)))); Never("X loyalty", C("m", "Planeswalker", "{1}", Walker(3, "", one.Replace("\"amount\":1}]", "\"amount\":\"X\"}]"))));
        Never("no number", C("m", "Planeswalker", "{1}", Walker(3, "", one.Replace(",\"amount\":1}]", "}]"))));
        Never("an instant too", C("m", "Instant Planeswalker", "{1}", Walker(3))); Never("v0.45", C("m", "Planeswalker", "{1}", Walker(3, "", one)), "0.45"); Never("v0.45, no ability", C("m", "Planeswalker", "{1}", Walker(3)), "0.45");
        Never("v0.45, defender", C("m", "Enchantment", "{1}", Toll("m", "{1}").Substring(Toll("m", "{1}").IndexOf(",\"abilities\"", StringComparison.Ordinal)).TrimEnd('}')), "0.45");
        string face = "{\"name\":\"a\",\"types\":[\"Creature\"],\"manaCost\":\"{1}\",\"power\":1,\"toughness\":1}", back = "{\"name\":\"b\",\"types\":[\"Planeswalker\"],\"loyalty\":3}";
        Never("a back face", "{\"id\":\"m\",\"oracleId\":\"m\",\"name\":\"a // b\",\"layout\":\"dfc\",\"faces\":[" + face + "," + back + "]}");
        Never("a token", C("m", "Sorcery", "{1}", ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"count\":1,\"token\":{\"name\":\"t\",\"types\":[\"Planeswalker\"]}}]}"));
        Assert.True(wrong.Count == 0, "accepted: " + string.Join("; ", wrong));
        foreach (var good in new[] { C("m", "Planeswalker", "{1}", Walker(1)), C("m", "Artifact Planeswalker", "{1}", Walker(3, "", one)), C("m", "Planeswalker", "{1}", Walker(3, "", L(-7, gain))) })
            Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[" + good + "]}").All.First().Supported && oracle.Check(good, "0.46").Supported, "accepted: " + good);
    }

    [MtgTest]
    public static void Test_Planeswalker_WhatAPlayerSees()
    {
        var eng = Play(107001, 2, new[] { (0, Ro), (1, W3), (0, Bear) }); int ro = One(eng, Ro, 0), w = One(eng, W3, 1), b = One(eng, Bear, 0);
        PermanentView Seen(int id, int seat) => eng.ViewFor(seat).Battlefield.First(x => x.ObjectId == id);
        foreach (int seat in new[] { 0, 1 }) { Assert.Equal(4, Seen(ro, seat).Loyalty ?? -1, "its loyalty, either seat"); Assert.True(Seen(b, seat).Loyalty == null && Seen(ro, seat).Text == null, "none on a creature, and its own text only when it differs"); }
        var facts = eng.CardFactsFor(0, Ro)!; Assert.Equal((4, "1,0,-1,-2"), (facts.Loyalty ?? -1, string.Join(",", facts.AbilityLoyalty!.Value)), "the card");
        Assert.True(eng.CardFactsFor(0, Bear) is { Loyalty: null, AbilityLoyalty: null }, "a creature card has neither");
        PassTo(eng, 0); Assert.Equal("1,0,-1,-2", string.Join(",", ((PriorityActionRequest)eng.Pending!).Available.Where(a => a.CardObjectId == ro).Select(a => a.LoyaltyChange)), "each offer says the change");
        var q = Declares(eng, 0); var opt = q.LegalAttackers.Single(a => a.CreatureId == b); Assert.Equal($"{w} of 1, free", string.Join(";", opt.Planeswalkers!.Value.Select(x => $"{x.ObjectId} of {x.Defender}, {x.Cost?.ToString() ?? "free"}")), "what it may attack");
        Sends(eng, To(eng, b, w)); PassTo(eng, 1); Assert.Equal((1, w), (Seen(b, 1).AttackingPlayer ?? -1, Seen(b, 1).AttackingPlaneswalker ?? -1), "the attack on the board"); AfterCombat(eng); Assert.Equal(1, Loyal(eng, w), "3 - 2"); Done(eng);
    }

    // ------------------------------------------------------------------ loyalty abilities (606)
    /// <summary>606.3, 606.4: one loyalty ability of a permanent each turn, whichever and whoever controls it; a new object (400.7) may be used again; at sorcery speed only.</summary>
    [MtgTest]
    public static void Test_Loyalty_OnceATurn_SorcerySpeed()
    {
        Holds(Planeswalkers.Ablation.PerAbility, () =>
        {
            var eng = Play(107010, 2, new[] { (0, Ro) }); int ro = One(eng, Ro, 0), life = Life(eng, 0);
            Ok(Use(eng, ro, 0)); Assert.Equal((5, 1), (Loyal(eng, ro), eng.State.Stack.Length), "+1 is paid as it is activated; the ability is on the stack"); No(Use(eng, ro, 1), "606.3", "another while it waits"); Settle(eng); Assert.Equal(life + 3, Life(eng, 0), "gain 3");
            No(Use(eng, ro, 0), "606.3", "again"); No(Use(eng, ro, 1), "606.3", "another one"); Assert.Equal(0, Offered(eng, ro).Count, "none offered");
            Steal(eng, ro, 1); Steal(eng, ro, 0); No(Use(eng, ro, 1), "606.3", "whoever controlled it since"); Done(eng);
        });
        var e2 = Play(107011, 2, new[] { (0, Ro) }); int r2 = One(e2, Ro, 0); Ok(Use(e2, r2, 1)); Settle(e2);
        e2.TestMoveObject(r2, Zone.Exile); e2.TestMoveObject(e2.State.Exile.Last(), Zone.Battlefield); r2 = One(e2, Ro, 0); PassTo(e2, 0); Assert.Equal((4, "0,1,2,3"), (Loyal(e2, r2), string.Join(",", Offered(e2, r2))), "a new object");
        Ok(Use(e2, r2, 0)); Settle(e2); int t = e2.State.TurnNumber; LeaveForced.Until(e2, e => e.State.TurnNumber == t + 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); No(ActivatedAbilityTests.Act(e2, 0, r2, 0), "606.3", "on another's turn");
        Rested(e2); Ok(Use(e2, r2, 0)); Settle(e2); Assert.Equal(6, Loyal(e2, r2), "the next turn"); Done(e2);
    }

    /// <summary>606.6, 704.5i: "-3" with three counters: it is gone before the ability resolves, which then does so without its source (113.7a). With two: refused and not offered.</summary>
    [MtgTest]
    public static void Test_Loyalty_MinusN_ExactlyN()
    {
        var eng = Play(107020, 2, new[] { (0, W3) }); int w = One(eng, W3, 0), life = Life(eng, 0); Ok(Use(eng, w, 1)); PassTo(eng, 0);
        Assert.True(!OnBf(eng, w) && eng.State.Stack.Length == 1, "in the graveyard with the ability still on the stack"); Settle(eng); Assert.Equal(life + 5, Life(eng, 0), "it resolves"); Done(eng);
        var e2 = Play(107021, 2, new[] { (0, W3) }); w = One(e2, W3, 0); Set(e2, w, 2); PassTo(e2, 0); Assert.Equal("0", string.Join(",", Offered(e2, w)), "only +1 offered"); No(Use(e2, w, 1), "606.6", "two counters"); Done(e2);
    }

    /// <summary>605.1a: a loyalty ability that adds mana is no mana ability: it uses the stack and can't pay for anything.</summary>
    [MtgTest]
    public static void Test_Loyalty_AddMana_UsesTheStack()
    {
        var eng = Play(107030, 2, new[] { (0, Ro) }, "w_shot5"); int ro = One(eng, Ro, 0); PassTo(eng, 0);
        Assert.True(((PriorityActionRequest)eng.Pending!).Available.Where(a => a.CardObjectId == ro).All(a => !a.IsManaAbility), "none is a mana ability"); Ok(Use(eng, ro, 2)); Assert.Equal((1, 0), (eng.State.Stack.Length, eng.State.Players[0].Mana.Total), "on the stack, no mana yet");
        LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest); Assert.Equal((2, 3), (eng.State.Players[0].Mana.Red, Loyal(eng, ro)), "{R}{R}"); Done(eng);
        // 605.3a: only mana abilities pay for a spell, so with nothing else a {R} spell can't be paid for.
        var e2 = BoardOn(Db2(), 107031, new[] { 0, 0 }, new[] { (0, Ro) }, new[] { "w_shot5" }); ro = One(e2, Ro, 0); int h = Put(e2, 0, "w_shot5", Zone.Hand); PassTo(e2, 0);
        Assert.True(((PriorityActionRequest)e2.Pending!).Available.All(a => a.CardObjectId != h || !a.Affordable), "not counted as mana for the spell"); Done(e2);
    }

    /// <summary>306.5b: however it comes onto the battlefield, it has its printed loyalty; the legend rule and copies (707.2): never the original's counters.</summary>
    [MtgTest]
    public static void Test_Loyalty_Enters_Copies_LegendRule()
    {
        var eng = Play(107040, 2, new[] { (0, W3) }, Leg); TestHelpers.TapAllLands(eng, 0); int h = Put(eng, 0, Leg, Zone.Hand); TestHelpers.Cast(eng, 0, h, null); Settle(eng); int a = One(eng, Leg, 0); Assert.Equal(3, Loyal(eng, a), "cast"); Ok(Use(eng, a, 0)); Settle(eng);
        Done(eng);
        // Cadric: "whenever another nontoken legendary permanent you control enters, you may pay {1}. If you do, create a token that's a copy of it."
        eng = Play(107041, 2, new[] { (0, "cadric_soul_kindler") }, Leg); a = Put(eng, 0, Leg); Set(eng, a, 7); CopyTokenTests.Pay(eng); Settle(eng); int copy = Tokens(eng, Leg).Single();
        Assert.Equal((7, 3), (Loyal(eng, a), Loyal(eng, copy)), "a copy has the printed number, not the original's counters"); Ok(Use(eng, copy, 0)); Settle(eng); Ok(Use(eng, a, 0)); Settle(eng); Assert.Equal((7, 3), (Loyal(eng, a), Loyal(eng, copy)), "each once a turn");
        eng.TestMoveObject(One(eng, "cadric_soul_kindler", 0), Zone.Graveyard); Settle(eng); Assert.Equal(1, All(eng, Leg, 0).Count, "the legend rule"); Done(eng);
    }

    // ------------------------------------------------------------------ damage to a planeswalker (120.3c, 704.5i)
    /// <summary>120.3c, 120.4c: 5 damage to loyalty 3 is 5 damage (lifelink gains 5) and no more loyalty than it has; it is put into the graveyard, also when indestructible; nothing is marked.</summary>
    [MtgTest]
    public static void Test_Damage_RemovesLoyalty()
    {
        Holds(Planeswalkers.Ablation.Marked, () =>
        {
            var eng = Play(107050, 2, new[] { (1, W3), (1, W5), (0, "w_leech") }, "w_shot2", "w_shot5"); int w = One(eng, W3, 1), w5 = One(eng, W5, 1), life = Life(eng, 0); Shoot(eng, "w_shot2", w5); Assert.Equal((3, 0), (Loyal(eng, w5), O(eng, w5).Damage), "5 - 2, nothing marked");
            Sends(eng, To(eng, One(eng, "w_leech", 0), w)); AfterCombat(eng); Assert.Equal((-1, 5, life + 5, 20), (Loyal(eng, w), Dealt(eng, w), Life(eng, 0), Life(eng, 1)), "gone; 5 dealt, 5 gained, the player untouched"); Done(eng);
        });
        var e2 = Play(107051, 2, new[] { (1, W3), (0, Bear), (0, Bear), (1, "w_hard") }, "w_shot2"); int w3 = One(e2, W3, 1); var bears = All(e2, Bear, 0); Shoot(e2, "w_shot2", One(e2, "w_hard", 1)); Assert.Equal(0, All(e2, "w_hard", 1).Count, "indestructible doesn't help at 0 (704.5i isn't destroying)");
        Sends(e2, To(e2, bears[0], w3), To(e2, bears[1], w3)); AfterCombat(e2); Assert.Equal((-1, 4), (Loyal(e2, w3), Dealt(e2, w3)), "2 and 2 at once on 3");
        Assert.Equal(1, e2.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == w3), "it goes once"); Done(e2);
        // 120.3c, 120.3e: a creature that is a planeswalker gets both results; 704.5g and 704.5i, one move.
        foreach (var (shot, left, marked) in new[] { ("w_shot2", 2, 2), ("w_shot5", -1, 0) })
        { var e3 = Play(107052, 2, new[] { (1, Both) }, shot); int b = One(e3, Both, 1); Shoot(e3, shot, b); Assert.Equal((left, marked), (Loyal(e3, b), OnBf(e3, b) ? O(e3, b).Damage : 0), shot); Done(e3); }
    }

    /// <summary>"Any target" has always offered planeswalkers: now there are some. Warstorm Surge, Sword of Fire and Ice, Dragon Tempest.</summary>
    [MtgTest]
    public static void Test_Damage_AnyTarget_RealCards()
    {
        foreach (var (card, enters, lost) in new[] { ("surge", "z_big", 5), ("tempest", "w_dragon", 1) })
        {
            var eng = Play(107060, 2, new[] { (0, card), (1, W5) }, enters); int w = One(eng, W5, 1); Put(eng, 0, enters); var q = Target(eng, w); Assert.True(q.Options.Any(o => o.Id == w && o.Type == TargetType.Permanent), card + ": offered");
            Settle(eng); Assert.Equal(lost == 5 ? -1 : 5 - lost, Loyal(eng, w), card); Done(eng);
        }
        var e2 = Play(107061, 2, new[] { (0, "sword_of_fire_and_ice"), (0, Bear), (1, W5) }); int b = One(e2, Bear, 0), w5 = One(e2, W5, 1); Attach(e2, One(e2, "sword_of_fire_and_ice", 0), b);
        Sends(e2, At(b, 1)); Target(e2, w5); AfterCombat(e2); Assert.Equal((3, 16), (Loyal(e2, w5), Life(e2, 1)), "combat damage to a player, 2 to the planeswalker"); Done(e2);
        e2 = Play(107062, 2, new[] { (0, "sword_of_fire_and_ice"), (0, Bear), (1, W5) }); b = One(e2, Bear, 0); w5 = One(e2, W5, 1); Attach(e2, One(e2, "sword_of_fire_and_ice", 0), b);
        Sends(e2, To(e2, b, w5)); AfterCombat(e2); Assert.Equal((1, 20, 0), (Loyal(e2, w5), Life(e2, 1), e2.Log.OfType<TriggerPlacedEvent>().Count()), "to a planeswalker: \"to a player\" doesn't trigger"); Done(e2);
    }

    /// <summary>O-64: Magmaquake for 2 ("each creature without flying and each planeswalker"). O-66: Ossification's and Banishing Light's planeswalker; it comes back with its printed loyalty.</summary>
    [MtgTest]
    public static void Test_Damage_Magmaquake_And_ExileUntil()
    {
        var eng = Play(107070, 3, new[] { (0, W5), (1, W5), (2, W1), (1, "w_flier"), (1, Bear) }, "magmaquake"); int f = One(eng, "w_flier", 1); int[] at = { One(eng, W5, 0), One(eng, W5, 1), One(eng, W1, 2) }; XCostTests.CastX(eng, "magmaquake", 2); Settle(eng);
        Assert.Equal("3 3 -1", string.Join(" ", at.Select(x => Loyal(eng, x))), "yours too"); Assert.True(OnBf(eng, f) && All(eng, Bear, 1).Count == 0, "the flier stays, the Bear dies"); Done(eng);
        foreach (string card in new[] { "ossification", "banish" })
        {
            var e2 = Play(107071, 2, new[] { (1, W5), (1, Bear), (0, "plains") }, card); int w = One(e2, W5, 1); Set(e2, w, 2); int o;
            if (card == "banish") { o = Put(e2, 0, card); Target(e2, w); } else { TestHelpers.TapAllLands(e2, 0); int h = Put(e2, 0, card, Zone.Hand); TestHelpers.Cast(e2, 0, h, One(e2, "plains", 0)); LeaveForced.Until(e2, e => e.Pending is AbilityTargetsRequest || e.State.Exile.Length > 0); if (e2.Pending is AbilityTargetsRequest) Target(e2, w); o = One(e2, card, 0); }
            Settle(e2); Assert.True(All(e2, W5, 1).Count == 0 && e2.State.Exile.Any(x => O(e2, x).DefinitionId == W5), card + ": exiled"); e2.TestMoveObject(o, Zone.Graveyard); Settle(e2); Assert.Equal(5, Loyal(e2, One(e2, W5, 1)), card + ": back with its printed loyalty"); Done(e2);
        }
    }

    /// <summary>Torbran's +2 counts for "a permanent an opponent controls"; Worship and "damage to you" don't cover a planeswalker; a shield for "you and creatures you control" leaves it out; protection holds (702.16e).</summary>
    [MtgTest]
    public static void Test_Damage_ReplacedAndPrevented()
    {
        var eng = Play(107080, 2, new[] { (0, "torbran"), (1, W5), (0, W5) }, "w_shot2"); int w = One(eng, W5, 1); Shoot(eng, "w_shot2", w); Assert.Equal((1, 4), (Loyal(eng, w), Dealt(eng, w)), "Torbran: 2 + 2"); Shoot(eng, "w_shot2", One(eng, W5, 0)); Assert.Equal(3, Loyal(eng, One(eng, W5, 0)), "not to yours"); Done(eng);
        eng = Play(107081, 2, new[] { (1, "b4_worship"), (1, Bear), (1, W5) }, "w_shot3"); w = One(eng, W5, 1); eng.TestSetLife(1, 1); Assert.Equal(1, Life(eng, 1), "setup"); Shoot(eng, "w_shot3", w); Assert.Equal((2, 1), (Loyal(eng, w), Life(eng, 1)), "Worship says nothing about it"); Done(eng);
        eng = Play(107082, 2, new[] { (1, "w_red"), (0, "w_ember"), (0, Bear) }); w = One(eng, "w_red", 1); Sends(eng, To(eng, One(eng, "w_ember", 0), w), To(eng, One(eng, Bear, 0), w)); AfterCombat(eng); Assert.Equal(2, Loyal(eng, w), "protection from red: only the colourless Bear's 2"); Done(eng);
        Holds(Planeswalkers.Ablation.YourShields, () =>
        {
            var e2 = Play(107084, 2, new[] { (1, "w_ward"), (1, W5), (1, Bear) }, "w_shot3"); int w5 = One(e2, W5, 1), b = One(e2, Bear, 1); Shoot(e2, "w_shot3", b); Shoot(e2, "w_shot3", w5); Assert.Equal((true, 2), (OnBf(e2, b), Loyal(e2, w5)), "damage to a planeswalker isn't damage to you (306.7)"); Done(e2);
        });
        {
            var e2 = Play(107083, 2, new[] { (0, Bear), (0, Bear), (1, W5) }, "you_look_upon_the_tarrasque"); int pw = One(e2, W5, 1); var bs = All(e2, Bear, 0); ModesTests.CastM(e2, 1, "you_look_upon_the_tarrasque", new[] { 0 }); Settle(e2);
            Sends(e2, At(bs[0], 1), To(e2, bs[1], pw)); AfterCombat(e2); Assert.Equal((20, 3), (Life(e2, 1), Loyal(e2, pw)), "Run and Hide: you and creatures you control, not your planeswalker"); Done(e2);
        }
    }

    // ------------------------------------------------------------------ attacking (508.1b, 510.1b, 702.19f)
    /// <summary>At you and at your planeswalker in one attack; the damage goes where each attacks; a wrong answer is refused (I15).</summary>
    [MtgTest]
    public static void Test_Attack_PlayerAndPlaneswalker()
    {
        Holds(Planeswalkers.Ablation.PlayerHit, () =>
        {
            var eng = Play(107090, 3, new[] { (0, Bear), (0, "z_big"), (1, W3), (2, W5), (0, W1), (1, "z_rock2") }); int b = One(eng, Bear, 0), big = One(eng, "z_big", 0), w = One(eng, W3, 1), w5 = One(eng, W5, 2);
            No(Tries(eng, new AttackAssignment(b, 2) { PlaneswalkerId = w }), "508.5", "the wrong player"); No(Tries(eng, new AttackAssignment(b, 1) { PlaneswalkerId = One(eng, "z_rock2", 1) }), "508.1b", "an artifact");
            No(Tries(eng, new AttackAssignment(b, 1) { PlaneswalkerId = 999999 }), "not on the battlefield", "nothing"); Assert.True(!Tries(eng, new AttackAssignment(b, 0) { PlaneswalkerId = One(eng, W1, 0) }).Ok, "your own");
            Sends(eng, To(eng, b, w), At(big, 1)); AfterCombat(eng); Assert.Equal((1, 15, 5), (Loyal(eng, w), Life(eng, 1), Loyal(eng, w5)), "2 to it, 5 to the player"); Done(eng);
        });
    }

    /// <summary>The Reaver Cleaver's "to a player or planeswalker", with trample (702.19f, 702.19b): 5 blocked by a 2/2, the rest to the planeswalker and never to the player.</summary>
    [MtgTest]
    public static void Test_Attack_ReaverCleaver_Trample()
    {
        var eng = Play(107100, 2, new[] { (0, "cleaver"), (0, "w_four"), (1, W1), (1, Bear) }); int a = One(eng, "w_four", 0), w = One(eng, W1, 1), life = Life(eng, 1); Attach(eng, One(eng, "cleaver", 0), a);
        Sends(eng, To(eng, a, w)); Blocks(eng, 1, (One(eng, Bear, 1), a)); AfterCombat(eng);
        Assert.Equal((-1, 3, life), (Loyal(eng, w), Dealt(eng, w), Life(eng, 1)), "3 tramples over to it"); Assert.Equal(3, eng.State.Battlefield.Count(x => O(eng, x).IsToken && O(eng, x).ControllerIndex == 0), "three Treasures"); Done(eng);
    }

    /// <summary>506.4c, 510.1b, 510.1c: the planeswalker has left: an unblocked attacker deals nothing, a trampler gives its blocker everything, one whose blocker has gone too deals nothing.
    /// First strike takes it away: the double striker's second damage has nowhere to go.</summary>
    [MtgTest]
    public static void Test_Attack_PlaneswalkerLeaves()
    {
        foreach (string how in new[] { "unblocked", "blocked", "no blocker" })
        {
            var eng = Play(107110, 2, new[] { (0, "w_tramp"), (1, W5), (1, Bear) }); int a = One(eng, "w_tramp", 0), w = One(eng, W5, 1), b = One(eng, Bear, 1), life = Life(eng, 0);
            Sends(eng, To(eng, a, w)); Blocks(eng, 1, how == "unblocked" ? Array.Empty<(int, int)>() : new[] { (b, a) }); CombatCards.At(eng, TurnStep.DeclareBlockers); eng.TestMoveObject(w, Zone.Exile); if (how == "no blocker") eng.TestMoveObject(b, Zone.Hand);
            PassTo(eng, 0); Assert.True(eng.ViewFor(0).Battlefield.First(x => x.ObjectId == a) is { AttackingPlaneswalker: null, AttackingPlayer: 1 }, "attacking nothing; the defending player stays"); AfterCombat(eng);
            Assert.Equal((how == "blocked" ? 5 : 0, 0, 20, life + (how == "blocked" ? 5 : 0)), (Dealt(eng, b), Dealt(eng, w), Life(eng, 1), Life(eng, 0)), how); Done(eng);
        }
        var e2 = Play(107111, 2, new[] { (0, "w_quick"), (0, "w_twice"), (1, W5) }); int w5 = One(e2, W5, 1); Sends(e2, To(e2, One(e2, "w_quick", 0), w5), To(e2, One(e2, "w_twice", 0), w5)); AfterCombat(e2);
        Assert.Equal((-1, 5, 20), (Loyal(e2, w5), Dealt(e2, w5), Life(e2, 1)), "3 + 2 with first strike, then nothing"); Done(e2);
    }

    /// <summary>508.1h: "can't attack you unless" costs nothing for an attack on a planeswalker; "you or planeswalkers you control" costs for both, added up.</summary>
    [MtgTest]
    public static void Test_Attack_Costs()
    {
        string Cost(string[] theirs, params string[] at)
        {
            var eng = Play(107120, 2, theirs.Select(t => (1, t)).Append((1, W5)).Append((0, Bear)).Append((0, Bear)).ToArray()); var bs = All(eng, Bear, 0); int w = One(eng, W5, 1); TestHelpers.AutoAnswerAttackCost = false;
            try
            {
                var opt = Declares(eng, 0).LegalAttackers[0].Planeswalkers!.Value.Single(); Sends(eng, at.Select((x, i) => x == "her" ? To(eng, bs[i], w) : At(bs[i], 1)).ToArray());
                string said = $"{opt.Cost?.ToString() ?? "free"}: {(eng.Pending as AttackCostRequest)?.Cost.ToString() ?? "nothing"}"; if (eng.Pending is AttackCostRequest q) Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested))); if (Planeswalkers.Test == 0) { AfterCombat(eng); Assert.Equal(20 - 2 * at.Count(x => x == "you"), Life(eng, 1), "life"); Done(eng); } return said;
            }
            finally { TestHelpers.AutoAnswerAttackCost = true; }
        }
        Holds(Planeswalkers.Ablation.YouCoversThem, () => Assert.Equal(("free: nothing", "free: {2}"), (Cost(new[] { Prison }, "her"), Cost(new[] { Prison }, "her", "you")), "Ghostly Prison"));
        Assert.Equal(("{W/P}: {W/P}", "{W/P}: {W/P}{W/P}"), (Cost(new[] { "w_annex" }, "her"), Cost(new[] { "w_annex" }, "her", "you")), "Norn's Annex");
        Assert.Equal(("{2}: {2}", "{2}: {6}"), (Cost(new[] { "w_safety", Prison }, "her"), Cost(new[] { "w_safety", Prison }, "her", "you")), "Sphere of Safety and Ghostly Prison: 2, and 2 + 2 more for the player");
    }

    /// <summary>508.5, 509.1, 802: the planeswalker's controller is the defending player: only they block, C never does; when they leave, the attack goes on with nothing to hit.</summary>
    [MtgTest]
    public static void Test_Attack_ThreePlayers()
    {
        var eng = Play(107130, 3, new[] { (0, Bear), (1, W3), (1, "z_wall"), (2, "z_wall") }); int b = One(eng, Bear, 0), w = One(eng, W3, 1); Sends(eng, To(eng, b, w)); LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest);
        var q = (DeclareBlockersRequest)eng.Pending!; Assert.Equal((1, w), (q.PlayerIndex, q.Attackers.Single(a => a.AttackerId == b).PlaneswalkerId ?? -1), "asked of its controller, who sees what is attacked"); int asked = eng.Log.Count;
        Ok(eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, ImmutableArray.Create(new BlockAssignment(One(eng, "z_wall", 1), b))))); AfterCombat(eng); Assert.Equal((3, 20, 20), (Loyal(eng, w), Life(eng, 1), Life(eng, 2)), "blocked"); Done(eng);
        foreach (bool blocked in new[] { false, true })
        {
            var e2 = Play(107131, 3, new[] { (0, Bear), (1, W3), (1, "z_wall") }); b = One(e2, Bear, 0); w = One(e2, W3, 1); Sends(e2, To(e2, b, w)); if (blocked) Blocks(e2, 1, (One(e2, "z_wall", 1), b)); CombatCards.At(e2, blocked ? TurnStep.DeclareBlockers : TurnStep.DeclareAttackers);
            e2.LeavePlayer(1); AfterCombat(e2); Assert.Equal((20, 0), (Life(e2, 2), DealtTo(e2, 2)), "player 1 has left"); Done(e2);
        }
    }

    // ------------------------------------------------------------------ goad (701.15b, 508.1d; [wotc] 2023-06-16)
    [MtgTest]
    public static void Test_Attack_Goad()
    {
        // Player 0's Bear, goaded by player 1 (B); 2 is C. What it must attack, and which declarations are accepted.
        void Asked(string what, string must, string legal, string suggested, params (int, string)[] more)
        {
            string said = "", ok = "", sug = "";
            foreach (string t in new[] { "home", "B", "C", "B's", "C's" })
            {
                var eng = Play(107140, 3, more.Prepend((0, Bear)).ToArray()); int b = One(eng, Bear, 0); eng.TestFact(new PermanentGoadedEvent(0, b, 1)); int? pb = All(eng, W5, 1).Cast<int?>().FirstOrDefault(), pc = All(eng, W5, 2).Cast<int?>().FirstOrDefault(); if (t == "B's" && pb == null || t == "C's" && pc == null) continue;
                string Name(int? w, int p) => w == null ? (p == 1 ? "B" : "C") : w == pb ? "B's" : "C's";
                var q = Declares(eng, 0); var a = q.LegalAttackers.Single(x => x.CreatureId == b); said = a.MustAttack == null ? "-" : string.Join(",", a.MustAttack.Value.Select(p => Name(null, p)).Concat((a.MustAttackPlaneswalkers ?? ImmutableArray<int>.Empty).Select(w => Name(w, 0))));
                sug = q.Suggested is { } s ? string.Join(",", s.Select(x => Name(x.PlaneswalkerId, x.DefenderPlayerIndex))) : "-";
                if (Tries(eng, t == "home" ? Array.Empty<AttackAssignment>() : new[] { t switch { "B" => At(b, 1), "C" => At(b, 2), "B's" => To(eng, b, pb!.Value), _ => To(eng, b, pc!.Value) } }).Ok) { ok += "," + t; AfterCombat(eng); Done(eng); }
            }
            Assert.Equal((must, legal, suggested), (said, ok.TrimStart(','), sug), what);
        }
        Asked("C has a planeswalker", "C", "C", "C", (2, W5)); Asked("B has one", "C", "C", "C", (1, W5));
        Asked("C costs, and has one", "B,C,C's", "B,C,C's", "B", (2, W5), (2, Prison));
        Asked("both cost, B has one", "B,C,B's", "B,C,B's", "B's", (1, W5), (1, Prison), (2, Prison));
        Asked("both cost, planeswalkers too", "-", "home,B,C,B's", "-", (1, W5), (1, "w_annex"), (2, "w_annex"));
    }

    // ------------------------------------------------------------------ leaving combat (506.4)
    [MtgTest]
    public static void Test_Combat_ControllerChanges()
    {
        foreach (string who in new[] { "attacker", "blocker", "planeswalker" })
            Holds(Planeswalkers.Ablation.StaysInCombat, () =>
            {
                var eng = Play(107150, 3, new[] { (0, "z_big"), (1, W5), (1, Bear) }); int a = One(eng, "z_big", 0), w = One(eng, W5, 1), b = One(eng, Bear, 1); Sends(eng, To(eng, a, w)); Blocks(eng, 1, who == "blocker" ? new[] { (b, a) } : Array.Empty<(int, int)>()); CombatCards.At(eng, TurnStep.DeclareBlockers);
                int moved = who == "attacker" ? a : who == "blocker" ? b : w; Steal(eng, moved, 2); eng.TestSetLife(2, 20); /* the checks before priority (704.3) */ PassTo(eng, 0); Assert.True(eng.State.Combat!.RemovedFromCombat.Contains(moved), who + ": out of combat"); AfterCombat(eng);
                Assert.Equal((0, 5, 0, 20), (Dealt(eng, b), Loyal(eng, w), Dealt(eng, a), Life(eng, 1)), who + ": no damage"); Done(eng);
            });
    }

    // ------------------------------------------------------------------ "defending player" (508.5)
    /// <summary>Trailblazer's Boots' landwalk, Auron's "creature defending player controls" and myriad (Blade of Selves) read the planeswalker's controller.</summary>
    [MtgTest]
    public static void Test_Attack_DefendingPlayer_RealCards()
    {
        var eng = Play(107160, 3, new[] { (0, "auron_venerated_guardian"), (1, W5), (1, "w_flier"), (2, "w_flier") }); int a = One(eng, "auron_venerated_guardian", 0), w = One(eng, W5, 1); Sends(eng, To(eng, a, w)); Settle(eng);
        Assert.Equal((0, 1), (All(eng, "w_flier", 1).Count, All(eng, "w_flier", 2).Count), "Auron exiles the defending player's"); AfterCombat(eng); Done(eng);
        var e2 = Play(107161, 4, new[] { (0, "blade_of_selves"), (0, Bear), (1, W5) }); int b = One(e2, Bear, 0); w = One(e2, W5, 1); Attach(e2, One(e2, "blade_of_selves", 0), b); Sends(e2, To(e2, b, w)); CombatCards.At(e2, TurnStep.DeclareAttackers);
        Assert.Equal("1,2,3", string.Join(",", e2.State.Combat!.Attackers.Select(x => x.DefenderPlayerIndex).OrderBy(x => x)), "myriad: each opponent other than the defending player"); AfterCombat(e2); Assert.Equal((3, 20, 18, 18), (Loyal(e2, w), Life(e2, 1), Life(e2, 2), Life(e2, 3)), "the damage"); Done(e2);
        foreach (bool special in new[] { true, false })
        {
            var e3 = Play(107162, 2, special ? new[] { (0, "b1_boots"), (0, Bear), (1, W5), (1, "z_wall"), (1, "z_legend_land") } : new[] { (0, "b1_boots"), (0, Bear), (1, W5), (1, "z_wall"), (0, "z_legend_land") }); b = One(e3, Bear, 0); w = One(e3, W5, 1); Attach(e3, One(e3, "b1_boots", 0), b); Sends(e3, To(e3, b, w));
            bool may = true; LeaveForced.Until(e3, e => e.Pending is DeclareBlockersRequest || e.State.Step == TurnStep.Main2); if (e3.Pending is DeclareBlockersRequest q) may = e3.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, ImmutableArray.Create(new BlockAssignment(One(e3, "z_wall", 1), b)))).Ok; else may = false;
            Assert.Equal(!special, may, "nonbasic landwalk looks at the planeswalker's controller"); AfterCombat(e3); Done(e3);
        }
    }

    // ------------------------------------------------------------------ previews (I24)
    /// <summary>A previewed attack on a planeswalker, and previewed blocks against a declared one, are legal and end as the game does.</summary>
    [MtgTest]
    public static void Test_Attack_Preview()
    {
        foreach (bool block in new[] { false, true })
        {
            var eng = Play(107170, 2, new[] { (0, "w_tramp"), (0, Bear), (1, W3), (1, Bear) }); int a = One(eng, "w_tramp", 0), b = One(eng, Bear, 0), w = One(eng, W3, 1), d = One(eng, Bear, 1); Declares(eng, 0);
            var plan = PreviewTests.Attack(0, new[] { (b, 1) }, block ? new[] { (d, a) } : null); plan = plan with { Attacks = plan.Attacks.Add(To(eng, a, w)) }; var pv = PreviewTests.Preview(eng, 0, plan);
            Assert.Equal($"{w} {W3} 1: 3>0 {(block ? 3 : 5)} True", string.Join(";", pv.Planeswalkers.Select(x => $"{x.ObjectId} {x.DefinitionId} {x.Controller}: {x.LoyaltyBefore}>{x.LoyaltyAfter} {x.DamageTaken} {x.Dies}")), "what it does to the planeswalker");
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, plan.Attacks))); LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest);
            var again = PreviewTests.Preview(eng, 1, plan); Assert.True(again.Legal && again.Planeswalkers.Single() == pv.Planeswalkers.Single(), "seen by the defender against the declared attack: " + again.Rejection);
            Assert.True(!PreviewTests.Preview(eng, 1, plan with { Attacks = ImmutableArray.Create(At(a, 1), At(b, 1)) }).Legal, "not the attack that was declared");
            int mark = PreviewTests.PlayLikePreview(eng, plan); PreviewTests.SameAsTheGame(pv, eng, mark, "played"); Assert.Equal(-1, Loyal(eng, w), "gone"); Done(eng);
        }
        var none = Play(107171, 2, new[] { (0, Bear), (1, Bear) }); Declares(none, 0); Assert.True(PreviewTests.Preview(none, 0, PreviewTests.Attack(0, new[] { (One(none, Bear, 0), 1) })).Planeswalkers.IsEmpty, "none without one");
    }

    // ------------------------------------------------------------------ Helm of the Host's token (review of PR 47, R2)
    [MtgTest]
    public static void Test_HelmToken_TextIsNotLegendary()
    {
        var eng = Play(107180, 2, new[] { (0, Helm), (0, Dain) }); int d = One(eng, Dain, 0); Attach(eng, One(eng, Helm, 0), d); LeaveForced.Until(eng, e => Tokens(e, Dain).Count == 1); int t = Tokens(eng, Dain).Single(); Settle(eng);
        foreach (int seat in new[] { 0, 1 })
        {
            string? Text(int id) => eng.ViewFor(seat).Battlefield.First(x => x.ObjectId == id).Text; Assert.True(Text(d) == null && eng.CardFactsFor(seat, Dain)!.Text.Contains("Legendary", StringComparison.Ordinal), "Dáin's own text says it");
            Assert.True(Text(t) is { } own && !own.Contains("Legendary", StringComparison.Ordinal) && own.Contains("Dáin", StringComparison.Ordinal), "the token's doesn't: " + Text(t));
        }
        Done(eng);
    }
}
