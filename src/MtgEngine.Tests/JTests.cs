using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice J part 2 (ruling a47c668): checker smoke mana (J item 4) and Part A, simultaneous entry (walkthrough
/// 2026-11-27 §A3a: A1 the batch view, A2 enters triggers after the batch). Every scenario validates state and asserts
/// replay-from-log equality.</summary>
public static class JTests
{
    private static string Creature(string id, string cost, int p = 2, int t = 2)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost
           + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Bear\"],\"power\":" + p + ",\"toughness\":" + t + "}";
    private static string Typed(string id, string cost, string type)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]}";
    private static string Draw(string id, string cost, string type)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type
           + "\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"count\":1}]}}";
    private static string Doc(string card) => "{\"schemaVersion\":\"0.15\",\"cards\":[" + card + "]}";

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    /// <summary>J item 4: the shapes that failed with "Cast mana failed" under checker 0.3.16 (multicolour, five colours, {C},
    /// 7+ generic, each card kind) now pass: the stage stocks every pip colour and ramps to the card's own cost.</summary>
    [MtgTest]
    public static void Test_J4_SmokeMana_CostShapesPass()
    {
        var cards = new (string Id, string Json)[]
        {
            ("j_boros", Creature("j_boros", "{1}{R}{W}")),
            ("j_wubrg", Creature("j_wubrg", "{W}{U}{B}{R}{G}")),
            ("j_big", Creature("j_big", "{6}{G}{G}", 6, 6)),
            ("j_ten", Creature("j_ten", "{8}{U}{U}", 8, 8)),
            ("j_pairs", Creature("j_pairs", "{W}{W}{U}{U}{B}{B}")),
            ("j_wastes", Creature("j_wastes", "{2}{C}{C}")),
            ("j_grixis", Draw("j_grixis", "{2}{U}{B}{R}", "Sorcery")),
            ("j_izzet", Draw("j_izzet", "{U}{R}", "Instant")),
            ("j_rock", Typed("j_rock", "{9}", "Artifact")),
            ("j_gw", Typed("j_gw", "{2}{G}{W}", "Enchantment")),
        };
        foreach (var (id, json) in cards)
        {
            string o = OutcomeOf(CheckCard.RunJson(Doc(json)), id);
            Assert.True(o.StartsWith("pass|"), id + ": " + o);
        }
    }

    /// <summary>Ruling 8e30398 (checker): an artifact whose activated ability costs a colour its own cost lacks (Leonin Sun
    /// Standard's shape, {2} with "{1}{W}: creatures you control get +1/+1") is activated with that colour. Checker 0.3.18:
    /// "activation: Insufficient mana to pay {1}{W} (pool W0 U0 B0 R0 G5 C0)".</summary>
    [MtgTest]
    public static void Test_J_Checker_AbilityCostColourStocked()
    {
        string card = "{\"id\":\"j_standard\",\"oracleId\":\"j_standard\",\"name\":\"j_standard\",\"manaCost\":\"{2}\",\"types\":[\"Artifact\"],"
            + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}{W}\"}],\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":1,"
            + "\"target\":{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}]}";
        string o = OutcomeOf(CheckCard.RunJson(Doc(card)), "j_standard");
        Assert.True(o.StartsWith("pass|"), o);
    }

    /// <summary>J item 4: a one-colour cost stocks exactly the old single basic, so every card that passed under 0.3.16 runs
    /// the same deck (same log); a split cost stocks every pip colour, at least 3 lands each, and keeps the deck size.</summary>
    [MtgTest]
    public static void Test_J4_SmokeMana_LandMix()
    {
        var one = CheckCard.Lands(ManaCost.Parse("{4}{G}{G}"), 20);
        Assert.Equal(1, one.Length);
        Assert.Equal(("forest", 20), one[0]);
        Assert.Equal(("forest", 16), CheckCard.Lands(ManaCost.Parse("{7}"), 16)[0]);
        var five = CheckCard.Lands(ManaCost.Parse("{W}{U}{B}{R}{G}"), 20);
        Assert.Equal(5, five.Length);
        Assert.Equal(20, five.Sum(x => x.Item2));
        Assert.True(five.All(x => x.Item2 >= 3), "every colour >= 3");
        var wastes = CheckCard.Lands(ManaCost.Parse("{2}{C}{C}"), 20);
        Assert.True(wastes.Any(x => x.Item1 == "wastes"), "{C} stocks Wastes");
        Assert.Equal(20, wastes.Sum(x => x.Item2));
        var tight = CheckCard.Lands(ManaCost.Parse("{W}{U}{B}{R}{G}"), 12);
        Assert.Equal(15, tight.Sum(x => x.Item2)); // 5 colours x 3 minimum beats a 12-land budget; the minimum wins
    }

    // ================================================================== Part A: simultaneous entry (ruling a47c668 A1–A2)

    private static string J(string body) => "{" + body + "}";
    private static string Search(string id, string cost, string filter, string tail)
        => J("\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Sorcery\"],\"text\":\"search\","
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"search\",\"filter\":" + filter + "," + tail + "}]}");
    private static readonly string TwoLands = Search("j_two_lands", "{1}", "{\"of\":\"card\",\"anySubtypes\":[\"Mountain\",\"Plains\",\"Forest\"]}",
        "\"count\":2,\"upTo\":true,\"destination\":\"battlefield\",\"shuffle\":\"after\"");
    private static readonly string TwoCreatures = Search("j_two_creatures", "{1}", "{\"of\":\"card\",\"types\":[\"Creature\"]}",
        "\"count\":2,\"upTo\":true,\"destination\":\"battlefield\",\"shuffle\":\"after\"");
    private static string Crt(string id, string subtype, string abilities)
        => J("\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"" + subtype
            + "\"],\"power\":1,\"toughness\":1,\"abilities\":[" + abilities + "]");
    private const string EntryTapped = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"";
    // Radiant Summit (HTests' real text): enters tapped unless you control two or more basic lands.
    private static readonly string Summit = J("\"id\":\"radiant_summit\",\"oracleId\":\"radiant_summit\",\"name\":\"Radiant Summit\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"],"
        + "\"text\":\"({T}: Add {R} or {W}.)\\nThis land enters tapped unless you control two or more basic lands.\",\"abilities\":[" + EntryTapped + ","
        + "\"unless\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"atLeast\":2}}]");
    // 616.1 both orders on an entrant: a basic Forest with two self entries (ITests' Flip Forest).
    private static readonly string FlipForest = J("\"id\":\"j_flip_forest\",\"oracleId\":\"j_flip_forest\",\"name\":\"Flip Forest\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Forest\"],\"abilities\":["
        + EntryTapped + "},{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterUntapped\"},\"duration\":\"indefinite\"}]");
    // A1 test cards (no searchable vocabulary card has these): a layer-4 static source, an entrant reading it, a bystander.
    private static readonly string Lord = Crt("j_lord", "Human", "{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"other\":true},\"duration\":\"indefinite\",\"addSubtypes\":[\"Bear\"]}");
    private static readonly string Shy = Crt("j_shy", "Elf", EntryTapped + ",\"unless\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Bear\"]},\"atLeast\":1}}");
    private static readonly string Human = Crt("j_human", "Human", "");
    // A1: a basic land whose replacement exiles a card that would be put into a hand from a library (614.4: must exist first).
    private static readonly string Warden = J("\"id\":\"j_warden\",\"oracleId\":\"j_warden\",\"name\":\"Warden Forest\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"],\"subtypes\":[\"Forest\"],\"abilities\":["
        + "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"library\",\"toZone\":\"hand\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"indefinite\"}]");
    // A2: each one's intervening "if" is satisfied only by the other.
    private static string IfCtl(string id, string other) => Crt(id, "Elf", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"draw\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"count\":1}],"
        + "\"interveningIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"definition\":\"" + other + "\"}}}");

    // J item 5 (I22): enters watchers over creatures, "one or more" and per-entrant.
    private static string Watcher(string id, bool oneOrMore) => Crt(id, "Elf", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}"
        + (oneOrMore ? ",\"oneOrMore\":true" : "") + "},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}");

    // Ruling d4391ad (Second Opinion): Corpse Knight's shape, "Whenever another creature you control enters, each opponent loses 1 life."
    private static readonly string Knight = Crt("j_knight", "Knight", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\",\"other\":true}},"
        + "\"effects\":[{\"node\":\"loseLife\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}}]}");

    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= BuildDb();
    private static CardDatabase BuildDb()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var docs = new[] { TwoLands, TwoCreatures, Summit, FlipForest, Lord, Shy, Human, Warden, IfCtl("j_if_a", "j_if_b"), IfCtl("j_if_b", "j_if_a"), ITests.Cultivate, Watcher("j_w_oom", true), Watcher("j_w_each", false), Knight };
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.15\",\"cards\":[" + string.Join(",", docs) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau: nonbasic mana, so the basic count starts at 0
        return new CardDatabase(merged.Values);
    }

    /// <summary>Pass to <paramref name="turn"/> Main1, playing only <paramref name="land"/> (never a library test card).</summary>
    [ThreadStatic] private static bool _oppPlaysLands; // the 603.4 test's opponent plays its own lands; off elsewhere (decks unchanged)
    private static void RampOnly(GameEngine eng, string land, int turn)
    {
        for (int n = 0; n < 2000; n++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            TestHelpers.AutoHandleCombat(eng);
            if (eng.State.TurnNumber >= turn && eng.State.Step == TurnStep.Main1 && eng.State.ActivePlayer == 0 && eng.Pending is PriorityActionRequest p0 && p0.PlayerIndex == 0) return;
            if (eng.Pending is not PriorityActionRequest pr) throw new Exception($"RampOnly stuck on {eng.Pending?.GetType().Name}");
            var play = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand && (a.DefinitionId == land || (_oppPlaysLands && pr.PlayerIndex != 0)));
            var r = eng.SubmitDecision(play != null ? new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.PlayLand, play.CardObjectId)
                : new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
            Assert.True(r.Ok, "ramp: " + r.Rejection?.Reason);
        }
        throw new Exception("RampOnly: too many passes");
    }

    private static int InHand(GameEngine eng, string def) => eng.State.Players[0].Hand.Count(id => eng.State.Objects[id].DefinitionId == def);

    /// <summary>Player 0 in a main phase holding priority, with <paramref name="hand"/> in hand and its lands tapped for mana.</summary>
    private static GameEngine Ready(string land, ulong seed, (string Id, int N)[] hand, params (string Id, int N)[] library)
        => ReadyVs(TestHelpers.Deck(("forest", 40)), land, seed, hand, library);
    private static GameEngine ReadyVs(List<string> opp, string land, ulong seed, (string Id, int N)[] hand, params (string Id, int N)[] library)
    {
        var deck = new List<(string, int)>(library) { (land, 16) };
        foreach (var h in hand) deck.Add((h.Id, h.N + 2));
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(deck.ToArray()), opp } });
        TestHelpers.KeepAllMulligans(eng);
        RampOnly(eng, land, 7);
        for (int t = 0; hand.Any(h => InHand(eng, h.Id) < h.N); t++)
        {
            if (t > 12) throw new Exception("setup: never drew " + string.Join(",", hand.Select(h => h.Id)));
            RampOnly(eng, land, eng.State.TurnNumber + 2);
        }
        if (eng.Pending is PriorityActionRequest pr && pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand && a.DefinitionId == land) is { } pl)
            Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.PlayLand, pl.CardObjectId)).Ok, "land");
        TestHelpers.TapAllLands(eng, 0);
        TestHelpers.AutoHandleNonPriority(eng);
        return eng;
    }

    private static SearchLibraryRequest CastSearch(GameEngine eng, string spell)
    {
        TestHelpers.AutoAnswerSearch = false;
        int hid = eng.State.Players[0].Hand.First(id => eng.State.Objects[id].DefinitionId == spell);
        TestHelpers.Cast(eng, 0, hid);
        for (int i = 0; i < 100; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is SearchLibraryRequest q) return q;
            if (eng.Pending is PriorityActionRequest pr && !eng.State.Stack.IsEmpty)
                Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
            else throw new Exception($"no search decision (pending {eng.Pending?.GetType().Name ?? "null"})");
        }
        throw new Exception("no search decision");
    }

    private static int Eligible(GameEngine eng, SearchLibraryRequest q, string def, int skip = 0)
        => q.Eligible.Where(id => eng.State.Objects[id].DefinitionId == def).Skip(skip).First();
    private static void Find(GameEngine eng, SearchLibraryRequest q, params int[] ids)
    {
        var r = eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ids.ToImmutableArray()));
        Assert.True(r.Ok, "find: " + r.Rejection?.Reason);
    }
    private static ObjectMovedZoneEvent MoveOf(GameEngine eng, int mark, int oldId)
        => eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == oldId);
    private static int Basics(GameEngine eng) => eng.State.Battlefield.Count(id => eng.State.Objects[id].ControllerIndex == 0 && eng.Cards.Get(eng.State.Objects[id].DefinitionId).IsBasicLand);
    private static void Finish(GameEngine eng)
    {
        TestHelpers.AutoAnswerSearch = true;
        TestHelpers.ResolveAll(eng);
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }
    private static void Fails(Action run, string what)
    {
        bool threw = false;
        try { run(); } catch (Exception ex) { threw = true; Console.WriteLine($"  ablation {what}: {ex.Message.Split('\n')[0]}"); }
        finally { TestHelpers.AutoAnswerSearch = true; } // 0.3.22 (P2): a run that throws before Finish left it false (StaticGuard)
        Assert.True(threw, what + " should fail under the ablation");
    }
    private static void WithJ(GameEngine.JAblation a, Action run)
    {
        GameEngine.TestJAblation = a;
        try { run(); } finally { GameEngine.TestJAblation = GameEngine.JAblation.None; TestHelpers.AutoAnswerSearch = true; }
    }

    /// <summary>Plateau mana, one basic Mountain already controlled (a one-card search), then the batch search.</summary>
    private static GameEngine OneBasicThenSearch(ulong seed, out SearchLibraryRequest q)
    {
        var eng = Ready("plateau", seed, new[] { ("j_two_lands", 2) }, ("radiant_summit", 3), ("mountain", 4), ("j_flip_forest", 3));
        var q1 = CastSearch(eng, "j_two_lands");
        Find(eng, q1, Eligible(eng, q1, "mountain"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, Basics(eng));
        TestHelpers.TapAllLands(eng, 0); TestHelpers.AutoHandleNonPriority(eng);
        q = CastSearch(eng, "j_two_lands");
        return eng;
    }

    /// <summary>The reviewer's repro (ruling d311b70 Bug A) in both found orders: with one basic controlled, Mountain and
    /// Radiant Summit found together, Summit enters tapped either way (INT-6: the entrants don't count each other).</summary>
    private static void SummitOrder(bool mountainFirst, bool expectTapped)
    {
        var eng = OneBasicThenSearch(9101, out var q);
        int mtn = Eligible(eng, q, "mountain"), sum = Eligible(eng, q, "radiant_summit"), mark = eng.Log.Count;
        Find(eng, q, mountainFirst ? new[] { mtn, sum } : new[] { sum, mtn });
        Assert.Equal(expectTapped, MoveOf(eng, mark, sum).NewObject.Tapped);
        Assert.False(MoveOf(eng, mark, mtn).NewObject.Tapped, "the Mountain enters untapped");
        Finish(eng);
    }
    [MtgTest] public static void Test_JA_SummitWithMountain_TappedBothOrders() { SummitOrder(true, true); SummitOrder(false, true); }

    /// <summary>Both orders of a 616.1 pause on an entrant: Flip Forest found first pauses; after the order is answered, the
    /// Summit found second still excludes it (the batch rides the remainder, I18). Reversed found order: the pause is on the
    /// second entrant, whose MoveResume carries the batch.</summary>
    [MtgTest]
    public static void Test_JA_PauseOnEntrant_BothOrders_ExclusionSurvivesResume()
    {
        var flipTapped = new List<bool>();
        foreach (bool flipFirst in new[] { true, false })
            foreach (bool reverse in new[] { false, true })
            {
                var eng = OneBasicThenSearch(9101, out var q);
                int flip = Eligible(eng, q, "j_flip_forest"), sum = Eligible(eng, q, "radiant_summit"), mark = eng.Log.Count;
                Find(eng, q, flipFirst ? new[] { flip, sum } : new[] { sum, flip });
                var rq = eng.Pending as ReplacementOrderRequest ?? throw new Exception("expected a 616.1 order, got " + eng.Pending?.GetType().Name);
                var order = reverse ? rq.CandidateReplacementIds.Reverse().ToImmutableArray() : rq.CandidateReplacementIds;
                Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(rq.RequestId, rq.PlayerIndex, order)).Ok, "order");
                Assert.True(MoveOf(eng, mark, sum).NewObject.Tapped, $"Summit tapped (flipFirst={flipFirst}, reverse={reverse})");
                if (flipFirst) flipTapped.Add(MoveOf(eng, mark, flip).NewObject.Tapped);
                Finish(eng);
            }
        Assert.True(flipTapped.Distinct().Count() == 2, "the two 616.1 orders give the Flip Forest different results");
    }

    /// <summary>A1 (614.12): a batch member's layer-4 static ("other creatures you control are Bears") does not exist before
    /// the event, so it does not make the bystander a Bear for the other entrant's "unless you control a Bear".</summary>
    private static void LordOrder(bool lordFirst, bool expectTapped)
    {
        var eng = Ready("plateau", 9103, new[] { ("j_human", 1), ("j_two_creatures", 1) }, ("j_lord", 4), ("j_shy", 4));
        TestHelpers.Cast(eng, 0, eng.State.Players[0].Hand.First(id => eng.State.Objects[id].DefinitionId == "j_human"));
        TestHelpers.ResolveAll(eng);
        var q = CastSearch(eng, "j_two_creatures");
        int lord = Eligible(eng, q, "j_lord"), shy = Eligible(eng, q, "j_shy"), mark = eng.Log.Count;
        Find(eng, q, lordFirst ? new[] { lord, shy } : new[] { shy, lord });
        Assert.Equal(expectTapped, MoveOf(eng, mark, shy).NewObject.Tapped);
        Finish(eng);
        var human = eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == "j_human");
        Assert.True(EffectHooks.DerivedTypes(eng.State.Objects[human], eng.State, eng.Cards).subtypes.Contains("Bear"), "afterwards the static applies");
    }
    [MtgTest] public static void Test_JA_BatchStaticSource_NotSeenByOtherEntrant() { LordOrder(true, true); LordOrder(false, true); }

    /// <summary>A1 (614.4), INT-12: Cultivate puts Warden Forest onto the battlefield and a Forest into hand in one event; Warden's
    /// "library to hand: exile instead" didn't exist before the event, so the Forest reaches the hand.</summary>
    private static void WardenCase(bool expectHand)
    {
        var eng = Ready("forest", 9104, new[] { ("cultivate", 1) }, ("j_warden", 4));
        var q = CastSearch(eng, "cultivate");
        int w = Eligible(eng, q, "j_warden"), f = Eligible(eng, q, "forest"), mark = eng.Log.Count;
        Find(eng, q, w, f);
        var a = eng.Pending as AssignFoundCardsRequest ?? throw new Exception("expected an assignment, got " + eng.Pending?.GetType().Name);
        Assert.True(eng.SubmitDecision(new AssignFoundCardsResponse(a.RequestId, 0, ImmutableArray.Create(w, f))).Ok, "assign");
        Assert.Equal(Zone.Battlefield, MoveOf(eng, mark, w).NewObject.Zone);
        Assert.Equal(expectHand ? Zone.Hand : Zone.Exile, MoveOf(eng, mark, f).NewObject.Zone);
        Finish(eng);
    }
    [MtgTest] public static void Test_JA_BatchReplacementSource_NotAppliedToHandMove() => WardenCase(true);

    /// <summary>A2 (603.6a, 603.4): A's "if you control B" and B's "if you control A" both hold, in both found orders: each
    /// entrant's enters trigger is queued after both are on the battlefield, citing its own move.</summary>
    private static void IfPair(bool aFirst, int expectQueued)
    {
        var eng = Ready("plateau", 9105, new[] { ("j_two_creatures", 1) }, ("j_if_a", 4), ("j_if_b", 4));
        var q = CastSearch(eng, "j_two_creatures");
        int a = Eligible(eng, q, "j_if_a"), b = Eligible(eng, q, "j_if_b"), mark = eng.Log.Count;
        Find(eng, q, aFirst ? new[] { a, b } : new[] { b, a });
        var queued = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(t => t.Trigger.DefinitionId is "j_if_a" or "j_if_b").ToList();
        Assert.Equal(expectQueued, queued.Count);
        var moves = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Where(m => m.Reason == "search").ToList();
        foreach (var t in queued)
        {
            var mv = moves.Single(m => m.NewObject.Id == t.Trigger.SourceObjectId);
            Assert.Equal(mv.Seq, t.Trigger.TriggeringEventSeq);
            Assert.True(t.Seq > moves.Max(m => m.Seq), "queued after the last entrant (603.6a)");
        }
        Finish(eng);
    }
    [MtgTest] public static void Test_JA_InterveningIf_EachSatisfiedByTheOther_BothOrders() { IfPair(true, 2); IfPair(false, 2); }

    /// <summary>Ablations (one line each in the report): NoBatchExclusion re-creates Bug A in each A1 pin; PerMoveEntryTriggers
    /// loses the first entrant's trigger (its "if" is checked before the second arrives).</summary>
    [MtgTest]
    public static void Test_JA_Ablations_Fail()
    {
        WithJ(GameEngine.JAblation.NoBatchExclusion, () =>
        {
            Fails(() => SummitOrder(true, true), "NoBatchExclusion: Summit");
            SummitOrder(false, true); // Summit first: nothing to exclude yet
            Fails(() => LordOrder(true, true), "NoBatchExclusion: Lord");
            Fails(() => WardenCase(true), "NoBatchExclusion: Warden");
            WardenCase(false); // the bug: the Forest is exiled
        });
        WithJ(GameEngine.JAblation.PerMoveEntryTriggers, () => { Fails(() => IfPair(true, 2), "PerMoveEntryTriggers: A first"); Fails(() => IfPair(false, 2), "PerMoveEntryTriggers: B first"); IfPair(true, 1); });
    }

    // ================================================================== J item 5: I22 for a two-card search move

    /// <summary>I22: a search that puts two creatures onto the battlefield is one trigger group. "Whenever one or more
    /// creatures enter" triggers once; "whenever a creature enters" once per entrant; all are detected after the last move.
    /// Ablation PerMemberDetection (detect per move) makes the one-or-more watcher trigger twice.</summary>
    private static void TwoCardWatchers(bool perMember)
    {
        var eng = Ready("plateau", 9106, new[] { ("j_w_oom", 1), ("j_w_each", 1), ("j_two_creatures", 1) }, ("j_human", 6));
        foreach (var w in new[] { "j_w_oom", "j_w_each" })
        {
            TestHelpers.Cast(eng, 0, eng.State.Players[0].Hand.First(id => eng.State.Objects[id].DefinitionId == w));
            TestHelpers.ResolveAll(eng);
        }
        if (perMember) eng.TestWatcherAblation = GameEngine.WatcherAblation.PerMemberDetection;
        try
        {
            var q = CastSearch(eng, "j_two_creatures");
            int h1 = Eligible(eng, q, "j_human"), h2 = Eligible(eng, q, "j_human", 1), mark = eng.Log.Count;
            Find(eng, q, h1, h2);
            var moves = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Where(m => m.Reason == "search").ToList();
            Assert.Equal(2, moves.Count);
            var queued = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().ToList();
            Assert.Equal(1, queued.Count(t => t.Trigger.DefinitionId == "j_w_oom"));
            Assert.Equal(2, queued.Count(t => t.Trigger.DefinitionId == "j_w_each"));
            Assert.True(queued.All(t => t.Seq > moves.Max(m => m.Seq)), "detected after the group's last member (I22)");
        }
        finally { eng.TestWatcherAblation = GameEngine.WatcherAblation.None; }
        Finish(eng);
    }
    [MtgTest] public static void Test_J5_I22_TwoCardSearch_OneGroup() => TwoCardWatchers(false);
    [MtgTest] public static void Test_J5_I22_Ablation_PerMemberDetection_Fails() => Fails(() => TwoCardWatchers(true), "PerMemberDetection");

    // ================================================================== two Knights (ruling d4391ad, Second Opinion)

    /// <summary>603.6a / INT-4: two "another creature you control enters" watchers found by one search enter in one event; each
    /// looks forward from the state after it, so each triggers for the other and the opponent loses 2. Ablation
    /// NoNewcomerWatchers (watchers that entered in the same event skipped) gives 0.</summary>
    private static void TwoKnights(bool ablate)
    {
        var eng = Ready("plateau", 9111, new[] { ("j_two_creatures", 1) }, ("j_knight", 6));
        if (ablate) eng.TestWatcherAblation = GameEngine.WatcherAblation.NoNewcomerWatchers;
        try
        {
            int life0 = eng.State.Players[1].Life;
            var q = CastSearch(eng, "j_two_creatures");
            int k1 = Eligible(eng, q, "j_knight"), k2 = Eligible(eng, q, "j_knight", 1), mark = eng.Log.Count;
            Find(eng, q, k1, k2);
            Assert.Equal(2, eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "j_knight"), "each Knight triggers for the other (603.6a)");
            TestHelpers.AutoAnswerSearch = true;
            TestHelpers.ResolveAll(eng);
            Assert.Equal(life0 - 2, eng.State.Players[1].Life, "each opponent loses 2");
        }
        finally { eng.TestWatcherAblation = GameEngine.WatcherAblation.None; }
        Finish(eng);
    }
    [MtgTest] public static void Test_J_TwoKnights_EachTriggersForTheOther() => TwoKnights(false);
    [MtgTest] public static void Test_J_TwoKnights_Ablation_NoNewcomerWatchers_Fails() => Fails(() => TwoKnights(true), "NoNewcomerWatchers");

    // ================================================================== 603.4 second check (ruling 8e30398)

    /// <summary>603.4: an intervening "if" is checked again as the ability resolves. A and B enter together, each "when this
    /// enters, if you control the other, draw a card": both trigger (A2). The opponent kills B in response; A's ability then
    /// draws nothing, B's still draws (A is still there).</summary>
    [MtgTest]
    public static void Test_J_603_4_InterveningIf_RecheckedOnResolution()
    {
        _oppPlaysLands = true;
        try
        {
            var eng = ReadyVs(TestHelpers.Deck(("swamp", 20), ("murder", 20)), "plateau", 9107, new[] { ("j_two_creatures", 1) }, ("j_if_a", 4), ("j_if_b", 4));
            var q = CastSearch(eng, "j_two_creatures");
            int a = Eligible(eng, q, "j_if_a"), b = Eligible(eng, q, "j_if_b"), mark = eng.Log.Count;
            Find(eng, q, a, b);
            var moves = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Where(m => m.Reason == "search").ToList();
            int bNew = moves.Single(m => m.OldObjectId == b).NewObject.Id;
            Assert.Equal(2, eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId is "j_if_a" or "j_if_b"));
            // Both triggers onto the stack, then the opponent responds with Murder on B.
            TestHelpers.AutoAnswerSearch = true;
            LeaveForced.Until(eng, e => e.State.Stack.Count(it => it.DefinitionId is "j_if_a" or "j_if_b") == 2 && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
            Assert.True(TestHelpers.HandCardOf(eng, 1, "murder") >= 0 && eng.State.Battlefield.Count(id => eng.State.Objects[id].ControllerIndex == 1) >= 3, "setup: the opponent can cast Murder");
            LeaveForced.CastAt(eng, 1, "murder", bNew, TargetType.Permanent);
            int drawMark = eng.Log.Count;
            LeaveForced.Until(eng, e => !e.State.Stack.Any(it => it.DefinitionId is "j_if_a" or "j_if_b" or "murder"));
            Assert.True(eng.Log.Skip(drawMark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == bNew && m.NewObject.Zone == Zone.Graveyard), "B died first");
            Assert.Equal(1, eng.Log.Skip(drawMark).OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0));
            Finish(eng);
        }
        finally { _oppPlaysLands = false; TestHelpers.AutoAnswerSearch = true; }
    }
}
