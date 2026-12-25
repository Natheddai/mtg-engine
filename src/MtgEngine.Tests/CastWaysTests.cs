using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
using Ab = MtgEngine.GameEngine.CastWaysAblation;

namespace MtgEngine.Tests;

/// <summary>The ways to pay for a spell (D101; rulings ENGINE-2026-12-24-left-over-cards, -modes-cast-choices rows 4 and 6, -x-costs row 7): overload (Winds of Abandon), generic mana equal to
/// the mana value (Kentaro), flashback (Prismatic Strands). The deck cards are data/shapes/ways-*.json; "y_" cards are made up. Every scenario ends with Finish (state valid, replay equal).</summary>
public static class CastWaysTests
{
    internal static readonly string[] Files = { "ways-winds-of-abandon", "ways-kentaro", "ways-prismatic-strands" };
    private const string Winds = "winds_of_abandon", Kentaro = "kentaro_the_smiling_cat", Strands = "prismatic_strands";
    /// <summary>The way ModesTests.Say answers with (null: as printed).</summary>
    [ThreadStatic] internal static string? Pay;
    /// <summary>Whether the pool alone pays some way to cast this card that has its targets (for the random games' bots). A card without the ways of D101 is asked as before: its printed total.</summary>
    internal static bool PoolPays(GameEngine eng, int player, int cardId, ManaPool pool)
    {
        var ways = eng.TestWays(player, cardId, eng.Cards.Get(eng.State.Objects[cardId].DefinitionId));
        return ways.Any(w => w.Kind is Ways.Overload or Ways.Flashback or Ways.ManaValue or Ways.Sneak) ? ways.Any(w => w.Kind != Ways.Free && pool.CanPay(w.Total)) : pool.CanPay(Costs.CastTotal(eng.State, eng.Cards, player, cardId));
    }

    internal static int PickWay(AlternativeCostRequest q) { int i = q.Options.ToList().FindIndex(o => o.Kind == (Pay ?? Ways.Printed)); return i >= 0 ? i : throw new Exception($"no way '{Pay ?? Ways.Printed}' among {string.Join(", ", q.Options.Select(o => o.Kind))}"); }

    private static string C(string id, string types, string more, params string[] abilities) => AuraTests.C(id, types, more, abilities);
    private static string File43(params string[] cards) => AuraTests.File43(cards);
    private static string Shape(string file) => AuraTests.Shape(file);
    private static string Pt(int p, int t) => $",\"power\":{p},\"toughness\":{t}";
    private static string Cost(string card, string cost) => card.Replace("\"manaCost\":\"{0}\"", "\"manaCost\":\"" + cost + "\"");
    private static string Moved(string from, string to, string dest) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"" + from + "\",\"toZone\":\"" + to + "\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"whileSourceRemains\"}";
    private const string AnyTarget = "{\"of\":\"any\",\"mode\":\"target\"}", TargetSpell = "{\"of\":\"spell\",\"mode\":\"target\"}",
        Ping = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":" + AnyTarget + "}]}";
    private static string Hit(int n) => ",\"spell\":{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"amount\":" + n + ",\"target\":" + AnyTarget + "}]}";
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = CastFreeTests.Db().All.Concat(WardTests.Db().All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase); var bad = new List<string>();
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { if (!d.Supported) bad.Add($"{d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        foreach (var f in Files) Add(Shape(f));
        string W = ",\"colors\":[\"W\"]", R = ",\"colors\":[\"R\"]", Sam = ",\"subtypes\":[\"Samurai\"]";
        Add(File43(
            C("y_bear", "Creature", Pt(2, 2), Ping), C("y_white", "Creature", Pt(2, 2) + W, Ping), C("y_shy", "Creature", Pt(2, 2) + ",\"keywords\":[\"hexproof\"]"), C("y_red", "Creature", Pt(3, 3) + R, Ping), C("y_gold", "Creature", Pt(3, 3) + ",\"colors\":[\"R\",\"G\"]", Ping),
            C("y_elf", "Creature", Pt(1, 1) + W, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}"),
            C("y_burn", "Instant", R + Hit(3)), C("y_frost", "Instant", ",\"colors\":[\"U\"]" + Hit(3)),
            Cost(C("y_sam", "Creature", Pt(3, 3) + Sam + W), "{1}{W}{W}"), Cost(C("y_plain", "Creature", Pt(3, 3) + Sam), "{3}"), Cost(C("y_other", "Creature", Pt(3, 3) + W), "{1}{W}{W}"),
            Cost(C("y_twobrid", "Creature", Pt(3, 3) + Sam), "{2/W}{2/W}"),
            C("y_twin", "Instant", ",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":" + TargetSpell + ",\"newTargets\":\"choose\"}]}"),
            C("y_no", "Instant", ",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":" + TargetSpell + "}]}"),
            C("y_tax", "Enchantment", "").Replace("\"types\"", "\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"increase\",\"amount\":{\"mana\":\"{2}\"},\"affected\":{\"of\":\"spell\"}}],\"types\""),
            C("y_grave", "Enchantment", "", Moved("battlefield", "exile", "graveyard")), C("y_hand", "Enchantment", "", Moved("stack", "graveyard", "hand"))));
        Add("{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",",
            C("y_back", "Sorcery", W + ",\"spell\":{\"targets\":\"targetCreature\",\"flashback\":{\"mana\":\"{1}{W}\"},\"effects\":[{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}").Replace("\"manaCost\":\"{0}\"", "\"manaCost\":\"{5}\""),
            C("y_all", "Instant", ",\"spell\":{\"targets\":\"targetCreature\",\"overload\":\"{3}\",\"effects\":[{\"node\":\"pump\",\"power\":2,\"toughness\":0,\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}").Replace("\"manaCost\":\"{0}\"", "\"manaCost\":\"{1}\""),
            Cost(C("y_freesam", "Creature", Pt(2, 2) + Sam + ",\"alternativeCost\":{\"mana\":\"{0}\",\"if\":{\"condition\":\"controlsCommander\"}}"), "{1}{W}")) + "]}");
        if (bad.Count > 0) throw new Exception("setup: " + string.Join("; ", bad));
        return _db = new CardDatabase(all.Values);
    }

    // ---------------------------------------------------------------- driving
    private static GameEngine Game(int players, string perms, params string[] cards)
        => BoardOn(Db(), 77, new int[players], perms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x[0] - '0', x[2..])).ToArray(), cards.Append("plains").Append("y_bear").ToArray());
    private static void Mana(GameEngine eng, int p, ManaColor c, int n) { if (n > 0) eng.TestFact(new ManaAddedEvent(0, p, c, n)); LeaveForced.Until(eng, e => e.Pending != null); }
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    /// <summary>The player starts to cast this card from the zone; the first question (or the refusal) is there.</summary>
    private static SubmitResult Begin(GameEngine eng, int p, int card) { PassTo(eng, p); return ModesTests.Start(eng, p, card, -1); }
    private static int CastWay(GameEngine eng, int p, string id, string? way, int? card = null, params int[] targets)
    {
        int h = card ?? Put(eng, p, id, Zone.Hand); PassTo(eng, p); Pay = way;
        try { ModesTests.Say(eng, ModesTests.Start(eng, p, h, -1), null, null, targets); } finally { Pay = null; }
        FuzzTests.ValidateState(eng);
        return eng.Log.OfType<SpellCastEvent>().Last(e => e.DefinitionId == id).StackId;
    }
    private static AvailableAction? Offer(GameEngine eng, int p, int card) { PassTo(eng, p); return ((PriorityActionRequest)eng.Pending!).Available.FirstOrDefault(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == card); }
    private static string WaysAsked(GameEngine eng) => eng.Pending is AlternativeCostRequest q ? string.Join(" ", q.Options.Select(o => o.Kind + (o.Affordable ? "" : "-"))) : eng.Pending?.GetType().Name ?? "none";
    private static void Cancel(GameEngine eng) => Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex)));
    private static void Pass(GameEngine eng) { while (eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); }
    private static void Color(GameEngine eng, string c) { Pass(eng); var q = (ChooseWordRequest)eng.Pending!; Ok(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, q.PlayerIndex, c))); Pass(eng); }
    private static bool InZone(GameEngine eng, Zone z, string id) => eng.State.Objects.Values.Any(o => o.Zone == z && o.DefinitionId == id);
    private static int Lands(GameEngine eng, int p) => All(eng, "plains", p).Count;
    /// <summary>Answer each search with up to this many basics; the players asked, with the most each could find.</summary>
    private static string Search(GameEngine eng, params int[] take)
    {
        var asked = new List<string>();
        for (Pass(eng); eng.Pending is SearchLibraryRequest q; Pass(eng))
        {
            Assert.Equal(0, eng.Log.Skip(eng.Log.ToList().FindLastIndex(e => e is SpellCastEvent)).OfType<ObjectMovedZoneEvent>().Count(m => m.FromZone == Zone.Library), "nothing enters before everybody looked (701.23i)");
            int n = asked.Count < take.Length ? take[asked.Count] : q.Max; asked.Add($"{q.PlayerIndex}:{q.Max}"); FuzzTests.ValidateState(eng);
            Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, q.PlayerIndex, q.Eligible.Take(n).ToImmutableArray())));
        }
        return string.Join(" ", asked);
    }
    private static void Ablate(string why, Ab a, Action test)
    {
        test(); GameEngine.TestCastWaysAblation = a; bool threw = false;
        try { test(); } catch (Exception) { threw = true; } finally { GameEngine.TestCastWaysAblation = Ab.None; Pay = null; }
        Assert.True(threw, "ablation: " + why);
    }

    // ---------------------------------------------------------------- the cards
    [MtgTest] public static void Test_Ways_DeckCards_PassCheckCard_AndSayTheirText()
    {
        foreach (var f in Files)
        {
            string json = Shape(f); var def = DslLoader.LoadFromJson(json).All.First();
            Assert.True(def.Supported, f + ": " + def.UnsupportedReason);
            string r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal) && r.Contains("cast once with", StringComparison.Ordinal), f + ": " + r); string said = Describe.Card(def);
            string text = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetProperty("text").GetString()!;
            foreach (var line in text.Split('\n').Where(l => !l.StartsWith("Bushido", StringComparison.Ordinal)))
                Assert.True(said.Contains(line, StringComparison.Ordinal), $"{f} says \"{line}\", not:\n{said}");
        }
    }

    // ---------------------------------------------------------------- Winds of Abandon
    [MtgTest] public static void Test_Winds_Printed_OneTarget_ItsControllerSearches()
    {
        foreach (int find in new[] { 1, 0 })
        {
            var eng = Game(3, "0:y_white 1:y_bear 1:y_shy 2:y_red", Winds); Mana(eng, 0, ManaColor.White, 2);
            int h = Put(eng, 0, Winds, Zone.Hand), bear = One(eng, "y_bear", 1);
            Ok(Begin(eng, 0, h)); Assert.Equal("printed overload-", WaysAsked(eng), "two ways, one too dear");
            Assert.True(!eng.SubmitDecision(new AlternativeCostResponse(eng.Pending!.RequestId, 0, 1)).Ok, "overload can't be paid with two mana");
            Ok(eng.SubmitDecision(new AlternativeCostResponse(eng.Pending!.RequestId, 0, 0)));
            var t = (TargetSelectionRequest)eng.Pending!; Assert.Equal("1 2", string.Join(" ", t.Options.Select(o => O(eng, o.Id).ControllerIndex).OrderBy(x => x)), "not your own, not the hexproof one");
            Cancel(eng); CastWay(eng, 0, Winds, null, h, bear);
            int before = eng.Log.Count; Assert.Equal("1:1", Search(eng, find), "its controller alone looks, for one card; nobody asks whether they want to");
            Assert.True(InZone(eng, Zone.Exile, "y_bear") && Lands(eng, 1) == find && All(eng, "plains", 1).All(x => O(eng, x).Tapped), "exiled; the land is tapped; finding nothing is allowed (701.23b)");
            Assert.Equal(1, eng.Log.Skip(before).OfType<LibraryShuffledEvent>().Count(e => e.PlayerIndex == 1), "then they shuffle"); Assert.True(InZone(eng, Zone.Graveyard, Winds), "to the graveyard"); Finish(eng);
        }
    }

    [MtgTest] public static void Test_Winds_Overloaded_EachCreature_EachLastController()
    {
        void Run()
        {
            // p1: two of their own, one with hexproof, and y_white which they stole from p0; p2: one; p3: none
            var eng = Game(4, "0:y_white 0:y_bear 1:y_bear 1:y_shy 2:y_red", Winds); Mana(eng, 0, ManaColor.White, 6);
            int stolen = One(eng, "y_white", 0); BatchE9bTests.Steal(eng, stolen, 1); LeaveForced.Until(eng, e => e.Pending != null);
            CastWay(eng, 0, Winds, Ways.Overload);
            var item = eng.State.Stack.Last(); Assert.True(item.Targets.IsEmpty && item.Choices?.Way == Ways.Overload, "no targets (702.96b)");
            Assert.True(eng.ViewFor(0).Stack.Last().Description?.StartsWith("Exile each creature you don't control.", StringComparison.Ordinal) == true, "the stack says each: " + eng.ViewFor(0).Stack.Last().Description);
            int from = eng.Log.Count;
            Assert.Equal("1:3 2:1", Search(eng, 2), "in turn order, as many as each last controlled; p3 lost nothing");
            var after = eng.Log.Skip(from).ToList();
            Assert.Equal("y_bear", string.Join(" ", eng.State.Battlefield.Where(x => O(eng, x).DefinitionId.StartsWith("y_", StringComparison.Ordinal)).Select(x => O(eng, x).DefinitionId)), "only your own creature stays");
            Assert.True(Lands(eng, 1) == 2 && Lands(eng, 2) == 1 && Lands(eng, 0) == 0, $"two for p1, who took fewer, one for p2: {Lands(eng, 1)}, {Lands(eng, 2)}");
            Assert.Equal("1 2", string.Join(" ", after.OfType<LibraryShuffledEvent>().Select(e => e.PlayerIndex)), "then those players shuffle");
            Assert.True(after.FindLastIndex(e => e is ObjectMovedZoneEvent { FromZone: Zone.Library }) < after.FindIndex(e => e is LibraryShuffledEvent), "after every land entered"); Finish(eng);
        }
        Ablate("an overloaded spell read as printed", Ab.OverloadIgnored, Run);
    }

    [MtgTest] public static void Test_Winds_Overload_NoCreatures_TaxAndManaValue()
    {
        var eng = Game(2, "0:y_white 1:y_tax", Winds); int h = Put(eng, 0, Winds, Zone.Hand); Mana(eng, 0, ManaColor.White, 7);
        Assert.True(Offer(eng, 0, h) is { Payable: false, Affordable: false, TargetsRequired: 0 }, "offered with nothing to target, but {6}{W}{W} is too much for seven");
        Assert.True(Begin(eng, 0, h) is { Ok: false } no && no.Rejection!.Reason.Contains("{6}{W}{W}", StringComparison.Ordinal), "refused by its price, with the increase");
        Mana(eng, 0, ManaColor.White, 1); Assert.True(Offer(eng, 0, h) is { Payable: true }, "eight pay it");
        Ok(Begin(eng, 0, h)); var q = (AlternativeCostRequest)eng.Pending!; Assert.Equal("printed- overload", WaysAsked(eng), "no target, so not as printed"); Assert.True(q.Options[0].WhyNot!.Contains("target", StringComparison.Ordinal), "and it says why");
        Cancel(eng); int s = CastWay(eng, 0, Winds, Ways.Overload, h);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "eight paid"); Assert.Equal(2, eng.ViewFor(0).Stack.Single(x => x.StackId == s).ManaValue!.Value, "mana value 2 all the same (Wizards 2024-01-12)");
        Assert.Equal("", Search(eng), "nobody looks"); Finish(eng);
    }

    /// <summary>Wizards 2019-06-14: a creature that ended up elsewhere was still exiled this way. A copy of the overloaded spell asks for no target and finds nothing left.</summary>
    [MtgTest] public static void Test_Winds_EndsUpElsewhere_AndCopied()
    {
        void Run()
        {
            var eng = Game(2, "0:y_grave 1:y_bear 1:y_red", Winds, "y_twin"); Mana(eng, 0, ManaColor.White, 6);
            int s = CastWay(eng, 0, Winds, Ways.Overload); int casts = eng.Log.Count; CastWay(eng, 0, "y_twin", null, null, s);
            Assert.Equal("1:2", SearchBoth(eng, casts, s), "the copy exiles both; the original finds nobody");
            Assert.True(InZone(eng, Zone.Graveyard, "y_bear") && Lands(eng, 1) == 2, "in the graveyard, and counted"); Finish(eng);
        }
        Ablate("a copy that forgets the way", Ab.CopyForgets, Run);
    }
    private static string SearchBoth(GameEngine eng, int from, int original)
    {
        var asked = new List<string>();
        for (Pass(eng); eng.Pending is SearchLibraryRequest q; Pass(eng)) { Assert.True(q.SourceStackId != original, "it is the copy that resolves first"); asked.Add($"{q.PlayerIndex}:{q.Max}"); Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, q.PlayerIndex, q.Eligible.Take(q.Max).ToImmutableArray()))); }
        Assert.True(!eng.Log.Skip(from).Any(e => e is DecisionLoggedEvent { Request: ChooseCopyTargetsRequest }), "a copy of an overloaded spell is asked no targets"); return string.Join(" ", asked);
    }

    /// <summary>800.4a, 701.23i: the first searcher leaves while looking: the next still looks, and only those still in the game get lands.</summary>
    [MtgTest] public static void Test_Winds_ASearcherLeaves()
    {
        var eng = Game(4, "1:y_bear 2:y_red 3:y_bear", Winds); Mana(eng, 0, ManaColor.White, 6); CastWay(eng, 0, Winds, Ways.Overload); Pass(eng);
        Assert.Equal(1, eng.Pending!.PlayerIndex, "p1 looks first"); eng.LeavePlayer(1); Assert.True(eng.Pending is SearchLibraryRequest { PlayerIndex: 2 }, "then p2: " + eng.Pending?.GetType().Name);
        var q = (SearchLibraryRequest)eng.Pending!; Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 2, q.Eligible.Take(1).ToImmutableArray()))); Assert.Equal("3:1", Search(eng), "then p3");
        Assert.True(Lands(eng, 2) == 1 && Lands(eng, 3) == 1, "a land each"); Finish(eng);
    }

    /// <summary>118.9a, Wizards 2024-01-12: cast without paying its mana cost, so not overloaded; the printed text needs a target. The general mechanic: a made-up pump.</summary>
    [MtgTest] public static void Test_Overload_NotOnAFreeCast_AndOnAnyListEffect()
    {
        foreach (bool foe in new[] { false, true })
        {
            var eng = CastFreeTests.Game("c_any c_bear", Winds + " c_one", foe ? "c_ogre" : "", db: Db()); Ok(ActivatedAbilityTests.Act(eng, 0, eng.State.Battlefield.First(x => O(eng, x).DefinitionId == "c_any"), 0));
            var f = CastFreeTests.Ask(eng); Assert.Equal(foe, f.Options.Any(o => o.DefinitionId == Winds), "offered only with a target"); if (!foe) { CastFreeTests.None(eng); continue; }
            CastFreeTests.Pick(eng, Winds); Assert.True(eng.Pending is TargetSelectionRequest, "no question about the way: " + eng.Pending?.GetType().Name); while (CastFreeTests.Step(eng)) { } Assert.True(eng.State.Stack.Last().Choices?.Way == null, "as printed"); Search(eng); Finish(eng);
        }
        var g = Game(2, "0:y_bear 1:y_red", "y_all"); Mana(g, 0, ManaColor.White, 3); CastWay(g, 0, "y_all", Ways.Overload); Pass(g);
        Assert.True(g.State.Battlefield.Select(x => EffectHooks.LayeredPT(O(g, x), g.State, g.Cards).power).OrderBy(x => x).SequenceEqual(new[] { 4, 5 }), "each creature gets +2/+0"); Finish(g);
    }

    // ---------------------------------------------------------------- Kentaro, the Smiling Cat
    [MtgTest] public static void Test_Kentaro_SamuraiForGenericMana()
    {
        // whose Kentaro, the card, colourless mana, castable?, the ways asked
        foreach (var (owner, card, mana, ok, ways) in new[] { (0, "y_sam", 3, true, "printed- manaValue"), (0, "y_sam", 2, false, ""), (1, "y_sam", 3, false, ""), (0, "y_other", 3, false, ""), (0, "y_plain", 3, true, "ManaPaymentRequest"), (0, "y_twobrid", 4, true, "printed manaValue"), (2, "y_sam", 3, false, "") })
        {
            string at = $"{card} with {mana} colourless, Kentaro {owner}";
            var eng = Game(2, owner == 2 ? "" : owner + ":" + Kentaro, card, Kentaro); int h = Put(eng, 0, card, Zone.Hand); Mana(eng, 0, ManaColor.Colorless, mana);
            Assert.Equal(ok, Offer(eng, 0, h)!.Payable, at + ": payable"); var r = Begin(eng, 0, h); Assert.Equal(ok, r.Ok, at + ": " + r.Rejection?.Reason);
            if (!ok) { Finish(eng); continue; }
            Assert.Equal(ways, WaysAsked(eng), at); Cancel(eng); if (ways == "ManaPaymentRequest") continue;
            int s = CastWay(eng, 0, card, Ways.ManaValue, h); Assert.Equal(0, eng.State.Players[0].Mana.Total, at + ": its mana value paid");
            if (card == "y_sam") { Assert.Equal(3, eng.ViewFor(0).Stack.Single(x => x.StackId == s).ManaValue!.Value, "the mana value stays (118.9c)"); Pass(eng); Assert.True(EffectHooks.EffectiveColors(O(eng, One(eng, "y_sam", 0)), eng.State, eng.Cards).Contains("W"), "and so do its colours"); }
            Finish(eng);
        }
        // Wizards 2005-02-01: he must be on the battlefield, so he never pays for himself; and the timing doesn't change
        var own = Game(2, "", Kentaro); int k = Put(own, 0, Kentaro, Zone.Hand); Mana(own, 0, ManaColor.Colorless, 5); Assert.True(!Begin(own, 0, k).Ok, "he still costs {1}{W}");
        var late = Game(2, "0:" + Kentaro, "y_sam", "y_burn"); int c = Put(late, 0, "y_sam", Zone.Hand); Mana(late, 0, ManaColor.Colorless, 3); CastWay(late, 0, "y_burn", null, null, 1); Assert.True(Offer(late, 0, c) == null, "not with a spell on the stack"); Finish(late);
    }

    [MtgTest] public static void Test_Kentaro_TaxesAndCommander_ThreeWays()
    {
        var eng = Game(2, "0:" + Kentaro + " 1:y_tax", "y_sam"); int h = Put(eng, 0, "y_sam", Zone.Hand); Mana(eng, 0, ManaColor.Colorless, 5); CastWay(eng, 0, "y_sam", Ways.ManaValue, h); Assert.Equal(0, eng.State.Players[0].Mana.Total, "{3} and {2} more (118.9d)"); Finish(eng);
        // a Samurai commander cast for the second time: mana value and the tax, all generic; and with {0} allowed too, three ways and one choice (118.9a)
        var g = BoardOn(Db(), 78, new[] { 0, 0 }, new[] { (0, Kentaro) }, new[] { "y_freesam", "y_no" }, new List<List<string>> { new() { "y_sam" }, new() });
        int boss = g.State.Command.Single(x => O(g, x).DefinitionId == "y_sam"); Mana(g, 0, ManaColor.Colorless, 3); int s = CastWay(g, 0, "y_sam", Ways.ManaValue, boss); CastWay(g, 0, "y_no", null, null, s); Pass(g);
        for (int i = 0; i < 5 && !g.State.Command.Any(x => O(g, x).DefinitionId == "y_sam"); i++) if (g.Pending is CommanderZoneChoiceRequest z) Ok(g.SubmitDecision(new CommanderZoneChoiceResponse(z.RequestId, z.PlayerIndex, true))); else TestHelpers.AutoHandleNonPriority(g);
        boss = g.State.Command.Single(x => O(g, x).DefinitionId == "y_sam"); Mana(g, 0, ManaColor.Colorless, 4); Assert.True(!Begin(g, 0, boss).Ok, "four are not enough"); Mana(g, 0, ManaColor.Colorless, 1);
        CastWay(g, 0, "y_sam", Ways.ManaValue, boss); Assert.Equal(0, g.State.Players[0].Mana.Total, "{3} and the {2} tax"); Pass(g);
        int f = Put(g, 0, "y_freesam", Zone.Hand); Mana(g, 0, ManaColor.White, 2); Ok(Begin(g, 0, f)); Assert.Equal("free printed manaValue", WaysAsked(g), "three ways"); Cancel(g); CastWay(g, 0, "y_freesam", Ways.Free, f); Assert.Equal(2, g.State.Players[0].Mana.Total, "for nothing"); Finish(g);
        // a free cast during a resolution is free, Kentaro or not
        var e = CastFreeTests.Game("c_any " + Kentaro, "y_sam", db: Db()); Ok(ActivatedAbilityTests.Act(e, 0, e.State.Battlefield.First(x => O(e, x).DefinitionId == "c_any"), 0)); CastFreeTests.Ask(e); CastFreeTests.CastIt(e, "y_sam"); Assert.True(e.State.Stack.Any(x => x.DefinitionId == "y_sam"), "cast for nothing"); Pass(e); Finish(e);
    }

    // ---------------------------------------------------------------- Prismatic Strands
    [MtgTest] public static void Test_Strands_PreventsTheChosenColour()
    {
        var eng = Game(2, "0:y_white 0:y_red 1:y_bear 1:y_gold", Strands, "y_burn", "y_frost"); Mana(eng, 0, ManaColor.White, 3); int life = eng.State.Players[1].Life, mine = eng.State.Players[0].Life;
        CastWay(eng, 0, "y_burn", null, null, 1); CastWay(eng, 0, Strands, null); Color(eng, "R");
        Assert.Equal(life, eng.State.Players[1].Life, "your own red spell is stopped too, one that was cast before");
        CastWay(eng, 0, "y_frost", null, null, 1); Pass(eng); Assert.Equal(life - 3, eng.State.Players[1].Life, "blue gets through");
        CastWay(eng, 0, "y_burn", null, null, One(eng, "y_bear", 1)); Pass(eng); Assert.True(OnBf(eng, One(eng, "y_bear", 1)), "a later red one is stopped, for a creature as well");
        foreach (var (id, gets) in new[] { ("y_red", 0), ("y_gold", 0), ("y_white", 2), ("y_bear", 2) })
        { // 105.2: a source of two colours is of each; a colourless one of none
            int src = eng.State.Battlefield.First(x => O(eng, x).DefinitionId == id), was = eng.State.Players[0].Life, by = O(eng, src).ControllerIndex; PassTo(eng, by); ModesTests.Say(eng, ModesTests.Start(eng, by, src, 0), null, null, 0); Pass(eng); Assert.Equal(was - gets, eng.State.Players[0].Life, id + " deals " + gets);
        }
        Finish(eng);
        // the source is gone when its damage is dealt: its last colour counts (609.7b, 608.2h), and the next turn everything is dealt again (514.2)
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber % 2 == 1 && e.State.TurnNumber > 3); int now = eng.State.Players[1].Life; CastWay(eng, 0, "y_burn", null, null, 1); Pass(eng); Assert.Equal(now - 3, eng.State.Players[1].Life, "only that turn"); Finish(eng);
    }

    [MtgTest] public static void Test_Strands_Flashback_TapsOnce_ThenExiled()
    {
        void Run()
        {
            // countered or not; a second untapped white creature or not
            foreach (var (counter, two) in new[] { (false, false), (true, false), (false, true) })
            {
                var eng = Game(2, "0:y_white 0:y_red" + (two ? " 0:y_elf" : "") + " 1:y_white 0:y_hand", Strands, "y_no"); int g = Put(eng, 0, Strands, Zone.Graveyard), theirs = Put(eng, 1, Strands, Zone.Graveyard);
                Assert.True(Offer(eng, 0, g) is { Payable: true } && Offer(eng, 0, theirs) == null, "yours, for no mana, never cast before (Wizards 2021-03-19); not theirs");
                Ok(Begin(eng, 0, g)); Assert.True(two == eng.Pending is AbilityCostChoiceRequest { CostKind: "tap" }, "asked which one only with two: " + eng.Pending?.GetType().Name); Cancel(eng);
                Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).Tapped) && O(eng, g).Zone == Zone.Graveyard, "a cancel leaves nothing (I15)");
                int from = eng.Log.Count, s = CastWay(eng, 0, Strands, Ways.Flashback, g); int tapped = eng.Log.Skip(from).OfType<ObjectTappedEvent>().Single(e => e.Tapped).ObjectId;
                Assert.True(O(eng, tapped).DefinitionId == "y_white" && O(eng, tapped).ControllerIndex == 0 && eng.State.Stack.Last().Choices?.Way == Ways.Flashback, "your own white creature, tapped once");
                Assert.True(!two == (Offer(eng, 0, Put(eng, 0, Strands, Zone.Graveyard)) == null), "a second one needs another creature");
                if (counter) { CastWay(eng, 0, "y_no", null, null, s); Pass(eng); } else Color(eng, "R");
                Assert.Equal(Zone.Exile, eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.FromZone == Zone.Stack && m.NewObject.DefinitionId == Strands).NewObject.Zone, "exiled, countered or not; what would return a spell from the stack to a hand doesn't get it (702.34a)"); Finish(eng);
            }
        }
        Ablate("a flashback spell that leaves the stack as usual", Ab.NoFlashbackExile, Run);
        // from the hand it is an ordinary spell, and goes to the graveyard
        var h = Game(2, "0:y_white", Strands); Mana(h, 0, ManaColor.White, 3); CastWay(h, 0, Strands, null); Color(h, "G"); Assert.True(InZone(h, Zone.Graveyard, Strands), "to the graveyard"); Finish(h);
    }

    /// <summary>707.10a: the copy ceases to exist, the card is still exiled. And with a cost increase, the creature tapped for flashback can't make mana for the same cast (601.2h).</summary>
    [MtgTest] public static void Test_Strands_Copied_AndTheTappedCreatureMakesNoMana()
    {
        var eng = Game(2, "0:y_white", Strands, "y_twin"); int g = Put(eng, 0, Strands, Zone.Graveyard); int s = CastWay(eng, 0, Strands, Ways.Flashback, g); CastWay(eng, 0, "y_twin", null, null, s);
        Pass(eng); var q = (ChooseWordRequest)eng.Pending!; Ok(eng.SubmitDecision(new ChooseWordResponse(q.RequestId, 0, "U"))); Assert.Equal(1, eng.State.Stack.Count(x => x.DefinitionId == Strands), "the original waits"); Color(eng, "R");
        Assert.Equal(1, eng.State.Objects.Values.Count(o => o.DefinitionId == Strands && o.Zone == Zone.Exile), "one card in exile"); Assert.Equal("U R", string.Join(" ", eng.State.ReplacementEffects.Where(r => r.SourceColor != null).Select(r => r.SourceColor)), "a colour each"); Finish(eng);
        void Run()
        {
            foreach (var (elves, ok) in new[] { (2, false), (3, true) })
            {
                var t = Game(2, "1:y_tax" + string.Concat(Enumerable.Repeat(" 0:y_elf", elves)), Strands); LeaveForced.Until(t, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 4); int c = Put(t, 0, Strands, Zone.Graveyard);
                Assert.Equal(ok, Offer(t, 0, c)!.Affordable, $"{elves} elves: one is tapped as the cost, {{2}} needs two more"); Assert.Equal(ok, Begin(t, 0, c).Ok, "and so says the cast"); if (!ok) { Finish(t); continue; }
                var ask = (AbilityCostChoiceRequest)t.Pending!; int tap = ask.Options[1][0]; Ok(t.SubmitDecision(new AbilityCostChoiceResponse(ask.RequestId, 0, 1)));
                var m = (ManaSourcesRequest)t.Pending!; Assert.True(m.Options.Length == 2 && m.Options.All(o => o.ObjectId != tap), "the tapped one is no source"); Cancel(t);
                CastWay(t, 0, Strands, Ways.Flashback, c); Assert.Equal(3, t.State.Battlefield.Count(x => O(t, x).Tapped), "all three"); Color(t, "R"); Finish(t);
            }
        }
        Ablate("the tapped creature also makes mana", Ab.TapAndMana, Run);
    }

    /// <summary>702.34a in general: a mana cost, the card's own timing, a target; and a permission to cast from the graveyard beside it gives the choice.</summary>
    [MtgTest] public static void Test_Flashback_ForMana()
    {
        var eng = Game(2, "1:y_red 0:y_tax", "y_back", "y_burn"); int g = Put(eng, 0, "y_back", Zone.Graveyard); Mana(eng, 0, ManaColor.White, 3); Assert.True(Offer(eng, 0, g) is { Payable: false }, "{3}{W}, one short");
        Mana(eng, 0, ManaColor.White, 1); CastWay(eng, 0, "y_back", Ways.Flashback, g); Assert.Equal(0, eng.State.Players[0].Mana.Total, "paid with the increase"); Pass(eng); Assert.True(InZone(eng, Zone.Graveyard, "y_red") && InZone(eng, Zone.Exile, "y_back"), "destroyed; exiled"); Finish(eng);
        var late = Game(2, "1:y_red 0:y_white", "y_back", "y_burn"); g = Put(late, 0, "y_back", Zone.Graveyard); Mana(late, 0, ManaColor.White, 7); late.TestFact(new PlayPermissionGrantedEvent(0, g, 0, "601.3", FromGraveyard: true, UntilEndOfTurn: true)); LeaveForced.Until(late, e => e.Pending != null);
        Ok(Begin(late, 0, g)); Assert.Equal("printed flashback", WaysAsked(late), "both reasons: the player chooses"); Cancel(late); CastWay(late, 0, "y_back", null, g, One(late, "y_red", 1)); Pass(late); Assert.True(InZone(late, Zone.Graveyard, "y_back"), "cast by the permission: not exiled"); Finish(late);
        int n = Put(late, 0, "y_back", Zone.Graveyard); CastWay(late, 0, "y_burn", null, null, 1); Assert.True(Offer(late, 0, n) == null, "a sorcery's timing (Wizards 2021-03-19)"); Finish(late);
    }

    // ---------------------------------------------------------------- the loader
    [MtgTest] public static void Test_Ways_Refusals_LoaderAndOracleAgree()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); int n = 0;
        foreach (var (file, from, to, says) in new[]
        {
            (0, "", "", ""), (1, "", "", ""), (2, "", "", ""),
            (0, "\"{4}{W}{W}\"", "\"{X}{W}\"", "overload or flashback cost"), (0, "\"{4}{W}{W}\"", "7", "must be a mana cost"), (0, "\"manaCost\":\"{1}{W}\"", "\"manaCost\":\"{X}{W}\"", "beside modes"), (0, "[\"Sorcery\"]", "[\"Artifact\"]", "instant or sorcery"),
            (0, "\"overload\":\"{4}{W}{W}\"", "\"overload\":\"{4}{W}{W}\",\"gift\":\"card\"", "beside modes"), (0, "\"library\":\"exiledControllers\"", "\"library\":\"targetController\"", ""), (0, "\"controller\":\"opponent\",", "", ""), (0, "\"mode\":\"target\"", "\"mode\":\"each\"", "overload needs"),
            (1, "\"players\":\"you\"", "\"players\":\"eachPlayer\"", ""), (1, "\"duration\":\"whileSourceRemains\"", "\"duration\":\"untilEndOfTurn\"", ""), (1, "\"of\":\"spell\"", "\"of\":\"card\"", ""), (1, ",\"spells\":{\"of\":\"spell\",\"subtypes\":[\"Samurai\"]}", "", ""),
            (2, "\"controller\":\"you\",\"types\"", "\"types\"", "a flashback cost"), (2, "\"tap\":{", "\"sacrifice\":{", "a flashback cost"), (2, "\"flashback\":{", "\"overload\":\"{3}\",\"flashback\":{", "on one card"), (2, "\"types\":[\"Instant\"]", "\"types\":[\"Instant\"],\"keywords\":[\"convoke\"]", "convoke"),
            (2, "{\"chosen\":\"color\"}", "\"R\"", ""), (2, "\"amount\":\"all\"", "\"amount\":3", ""),
        })
        {
            string json = Shape(Files[file]); if (from != "") { Assert.True(json.Contains(from, StringComparison.Ordinal), "mutation: " + from); json = json.Replace(from, to); }
            foreach (string version in new[] { "0.44", "0.43" })
            {
                string at = $"{Files[file]} {version} {from} -> {to}"; var d = DslLoader.LoadFromJson(json.Replace("\"0.44\"", $"\"{version}\"")).All.First(); var o = oracle.Check(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(), version);
                Assert.Equal(d.Supported, o.Supported, at + ": " + d.UnsupportedReason); if (!d.Supported) Assert.Equal(d.UnsupportedCause, o.Cause, at + ": " + d.UnsupportedReason);
                Assert.Equal(from == "" && version == "0.44", d.Supported, at); if (version == "0.44" && says != "") Assert.True(d.UnsupportedReason!.Contains(says, StringComparison.Ordinal), at + ": " + d.UnsupportedReason); n++;
            }
        }
        Assert.True(n > 40, "cases");
    }
}
