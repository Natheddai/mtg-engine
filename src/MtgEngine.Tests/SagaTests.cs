using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Sagas (CR 715, 505.4, 704.5s) and Summon: Yojimbo (D118; ruling ENGINE-2026-12-25-classes-dice-sagas, row 4). [wotc] = a Wizards ruling, all of 2025-06-06. Every scenario ends with ValidateState and
/// replay (Done).</summary>
public static class SagaTests
{
    internal const string Yojimbo = "summon_yojimbo", File = "saga-summon-yojimbo", Plain = "g_tale", Bastion = "g_bastion", Stop = "g_stop", Four = "g_four", Rock = "g_rock", Main = "g_main", Treasure = Yojimbo + "::token::0";
    private const string YouP = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string GainL(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + YouP + "}";
    private static string Chapter(string numbers, string effects) => "{\"kind\":\"chapter\",\"chapters\":[" + numbers + "],\"effects\":[" + effects + "]}";
    /// <summary>A Saga that is no creature: I 1 life, II 10, III 100.</summary>
    internal static readonly string Tale = C(Plain, "Enchantment", "{0}", ",\"subtypes\":[\"Saga\"],\"abilities\":[" + Chapter("1", GainL(1)) + "," + Chapter("2", GainL(10)) + "," + Chapter("3", GainL(100)) + "]");
    private static readonly string[] Extra =
    {
        Tale, C(Four, "Creature", "{0}", Body("Ogre", 4, 9)), C(Rock, "Artifact", "{0}", ""),
        C(Bastion, "Artifact", "{0}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"proliferate\"}]}]"),
        C(Main, "Enchantment", "{0}", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"firstMainPhase\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},\"effects\":[" + GainL(1000) + "]}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = AttackDutyTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { AuraTests.Shape(File), AuraTests.Shape("stackcopy-strionic-resonator"), "{\"schemaVersion\":\"0.49\",\"cards\":[" + string.Join(",", Extra) + "]}" }.SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ the game
    /// <summary>Player 0's main phase; what is listed has been there since before this turn. Player 0 has six Plateaus.</summary>
    private static GameEngine Table(int players, (int P, string Id)[] perms, params string[] cards)
    { var eng = BoardOn(Db(), 118, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, cards.Append(Yojimbo).ToArray()); Rested(eng); return eng; }
    private static readonly (int, string)[] Nothing = Array.Empty<(int, string)>();
    private static int Lore(GameEngine eng, int id) => OnBf(eng, id) ? NamedCounters.CountOf(O(eng, id), Sagas.Counter) : -1;
    private static void SetLore(GameEngine eng, int id, int n) => eng.TestSetCounters(id, n, Sagas.Counter);
    /// <summary>The chapters of this object that triggered so far, in order.</summary>
    private static string Chapters(GameEngine eng, int id) => string.Join(",", eng.Log.OfType<TriggerQueuedEvent>().Where(e => e.Trigger.SourceObjectId == id && e.Trigger.Chapter > 0).Select(e => Sagas.Roman(e.Trigger.Chapter)));
    private static bool Waiting(GameEngine e, int id, int chapter) => e.State.Stack.Any(i => i.SourceObjectId == id && i.Chapter == chapter);
    private static void Until(GameEngine eng, int id, int chapter) => LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && Waiting(e, id, chapter));
    private static void Main1(GameEngine eng, int player) { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > t && e.State.ActivePlayer == player && e.State.Step == TurnStep.Main1 && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest); }
    private static void With(Sagas.Ablation a, Action run) { Sagas.TestAblation = a; try { run(); } finally { Sagas.TestAblation = 0; } }
    /// <summary>The scenario holds, and fails with this part of the rule taken out.</summary>
    private static void Holds(Sagas.Ablation without, Action run) { run(); With(without, () => B1ProtectionTests.Fails(run, without.ToString())); }
    private static int Yo(GameEngine eng, int p = 0) { int id = Put(eng, p, Yojimbo); Settle(eng); return id; }
    private static void Taxed(GameEngine eng, int p, string cost = "{2}") => eng.TestFact(new AttackTaxedEvent(0, p, cost, p));
    private static string Taxes(GameEngine eng, int p) => string.Join(" ", eng.State.Players[p].AttackTaxes?.Select(t => t.Cost) ?? Array.Empty<string>());
    /// <summary>What this creature costs, for each place it may attack: "1:{2} 2:{0}".</summary>
    private static string Prices(DeclareAttackersRequest q, int creature)
    { var o = q.LegalAttackers.Single(a => a.CreatureId == creature); return string.Join(" ", o.CanAttackPlayerIndices.Select((p, i) => $"{p}:{(o.AttackCosts is { } c ? c[i].Total : 0)}")); }
    private static int Money(GameEngine eng, int p = 0) => All(eng, Treasure, p).Count;

    // ------------------------------------------------------------------ the card file and its text
    [MtgTest]
    public static void Test_LoadsAndSays()
    {
        string json = AuraTests.Shape(File), card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
        var db = DslLoader.LoadFromJson(json); string says = Describe.Card(db.All.First(), db);
        foreach (string part in new[] { "I — Exile target artifact, enchantment, or tapped creature an opponent controls.", "II, III — Until your next turn, creatures can't attack you unless their controller pays {2} for each of those creatures.",
            "IV — Create X Treasure tokens. X is the number of opponents who control a creature with power 4 or greater.", "Vigilance" }) Assert.True(says.Contains(part, StringComparison.OrdinalIgnoreCase), part + "\n in: " + says);
        Assert.True(!says.Contains("lore", StringComparison.OrdinalIgnoreCase), "the rules of Sagas aren't said: " + says);
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        Assert.True(oracle.Check(card, "0.49").Supported && !oracle.Check(card, "0.48").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.49\"", "\"0.48\"")).All.First().Supported, "from v0.49");
        Assert.True(CheckCard.RunJson(json).Contains("4 chapters, then sacrificed", StringComparison.Ordinal), "check-card");
        Assert.True(CheckCard.RunJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + Tale + "]}").Contains("3 chapters, then sacrificed", StringComparison.Ordinal), "a Saga that is no creature");
    }

    [MtgTest]
    public static void Test_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        void No(string what, string cause, string card)
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + card + "]}").All.First(); Assert.True(!d.Supported, what); var o = oracle.Check(card, "0.49"); Assert.True(!o.Supported, what + ": the oracle");
            Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + Tale + "]}").All.First().Supported, "the card without the change"); Console.WriteLine($"  {what}: {d.UnsupportedReason}");
            Assert.True(d.UnsupportedReason!.Contains(cause, StringComparison.OrdinalIgnoreCase), $"{what}: {d.UnsupportedReason}");
        }
        No("a chapter on another card", "Saga", Tale.Replace("\"Saga\"", "\"Shrine\"")); No("a Saga without chapters", "Saga", C("x", "Enchantment", "{0}", ",\"subtypes\":[\"Saga\"]"));
        No("a number missing", "chapters", Tale.Replace("[2]", "[4]")); No("a number twice", "chapters", Tale.Replace("[2]", "[1]")); No("no numbers", "chapter", Tale.Replace("[2]", "[]")); No("an unknown field", "'readAhead'", Tale.Replace("\"chapters\":[2],", "\"chapters\":[2],\"readAhead\":true,"));
        No("a lore counter put by an effect", "", C("x", "Artifact", "{0}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addCounters\",\"counter\":\"lore\",\"amount\":1,\"target\":{\"self\":true}}]}]"));
    }

    /// <summary>The loader and the oracle agree about every one-word change of the card.</summary>
    [MtgTest]
    public static void Test_Mutations_LoaderAgreesWithOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>(); int n = 0, refused = 0;
        string[] words = { "each", "target", "player", "permanent", "you", "opponent", "count", "greatest", Sagas.WhoControl, Sagas.Kind, "triggered", "attackCost", Sagas.UntilYourNextTurn, "untilEndOfTurn", "exile", "graveyard", "Saga", "Class", "upkeep" };
        foreach (string json in new[] { AuraTests.Shape(File), "{\"cards\":[" + Tale + "]}" })
            foreach (var (card, _) in BatchE7aTests.Mutants(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(), words, everywhere: true))
            {
                bool loads; try { loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + card + "]}").All.First().Supported; } catch (Exception) { loads = false; }
                bool says = oracle.Check(card, "0.49").Supported; n++; if (!loads) refused++; if (loads != says) wrong.Add($"loader {loads}, oracle {says}: {card}");
            }
        Console.WriteLine($"  {n} changed cards, {refused} refused"); Assert.True(n > 100 && refused > 50, "it changed something"); Assert.True(wrong.Count == 0, $"{wrong.Count}: " + string.Join("\n", wrong.Take(5)));
    }

    // ------------------------------------------------------------------ lore counters, chapters, the end (715.2 to 715.4)
    /// <summary>Four turns: one counter as it enters and one as each of its controller's first main phases begins, one chapter each time; chapter IV resolves first, then it is sacrificed (704.5s). [wotc]</summary>
    [MtgTest]
    public static void Test_FourTurns()
    {
        Holds(Sagas.Ablation.SacrificedWhileChapterWaits, () =>
        {
            var eng = Table(2, new[] { (1, Rock), (1, Four) }); int rock = One(eng, Rock, 1), y = Put(eng, 0, Yojimbo);
            Assert.Equal(1, Lore(eng, y), "it entered with one"); Assert.True(eng.Log.OfType<CounterChangedEvent>().All(e => e.Kind != Sagas.Counter), "with it, not put on it later (614.1c)");
            Settle(eng); Assert.Equal((1, false, "I"), (eng.State.Exile.Count(x => O(eng, x).DefinitionId == Rock), OnBf(eng, rock), Chapters(eng, y)), "chapter I: the only target there is");
            Main1(eng, 1); Assert.Equal(1, Lore(eng, y), "not on another player's turn"); Main1(eng, 0); Assert.Equal((2, "I,II", "{2}"), (Lore(eng, y), Chapters(eng, y), Taxes(eng, 0)), "chapter II");
            Main1(eng, 0); Assert.Equal((3, "I,II,III", "{2}"), (Lore(eng, y), Chapters(eng, y), Taxes(eng, 0)), "chapter III, and II is over");
            Until(eng, y, 4); Assert.Equal((4, 0), (Lore(eng, y), Money(eng)), "chapter IV on the stack: still there"); Settle(eng);
            Assert.Equal((-1, 1, "I,II,III,IV"), (Lore(eng, y), Money(eng), Chapters(eng, y)), "resolved, then sacrificed"); Assert.True(eng.State.Players[0].Graveyard.Any(x => O(eng, x).DefinitionId == Yojimbo), "in its owner's graveyard"); Done(eng);
        });
    }

    /// <summary>505.4: the counter comes with no priority before it, and the chapter goes on the stack together with "at the beginning of your first main phase", in the order its controller chooses (603.3b); only on the active player's Sagas.</summary>
    [MtgTest]
    public static void Test_TurnCounter_BeforeAnyoneActs_TogetherWithTheStep()
    {
        var eng = Table(2, new[] { (0, Plain), (0, Main), (1, Plain) }); int t = One(eng, Plain, 0), other = One(eng, Plain, 1); Settle(eng); SetLore(eng, t, 1); SetLore(eng, other, 0); int had = 1, theirs = 0; int turn = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => e.State.TurnNumber > turn && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Draw);
        LeaveForced.Until(eng, e => e.State.Step == TurnStep.Main1 && e.Pending is TriggerOrderRequest or PriorityActionRequest && e.State.Step == TurnStep.Main1);
        Assert.Equal((had + 1, theirs + 1), (Lore(eng, t), Lore(eng, other)), "one each on its controller's turn"); var q = eng.Pending as TriggerOrderRequest; Assert.True(q != null && q.TriggerIds.Length == 2, "an order of two is asked, not " + eng.Pending?.GetType().Name);
        Settle(eng); AfterCombat(eng); Done(eng);
    }

    /// <summary>715.2b, [wotc]: several counters at once: every chapter passed triggers, one below doesn't again, fewer counters trigger nothing, and a counter put back triggers again.</summary>
    [MtgTest]
    public static void Test_SeveralCounters_AndFewer()
    {
        Holds(Sagas.Ablation.OnlyHighestChapter, () =>
        {
            var eng = Table(2, new[] { (0, Rock) }); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng); Assert.Equal(("I,II,III", "{2} {2}"), (Chapters(eng, y), Taxes(eng, 0)), "II and III, both hold");
            SetLore(eng, y, 1); Settle(eng); Assert.Equal((1, "I,II,III"), (Lore(eng, y), Chapters(eng, y)), "removed: nothing"); SetLore(eng, y, 2); Settle(eng); Assert.Equal("I,II,III,II", Chapters(eng, y), "II again");
            SetLore(eng, y, 0); SetLore(eng, y, 2); Settle(eng); Assert.Equal("I,II,III,II,I,II", Chapters(eng, y), "from none"); Done(eng);
        });
    }

    /// <summary>[wotc]: chapters that trigger together are ordered by their controller, and the targets are chosen as they are put on the stack, before any resolves.</summary>
    [MtgTest]
    public static void Test_TogetherOnTheStack_TargetsFirst()
    {
        var eng = Table(2, new[] { (1, Rock), (1, Rock), (1, Rock) }); int y = Yo(eng); SetLore(eng, y, 0); int rock2 = One(eng, Rock, 1); SetLore(eng, y, 2);
        LeaveForced.Until(eng, e => e.Pending is TriggerOrderRequest); Assert.Equal(2, ((TriggerOrderRequest)eng.Pending!).TriggerIds.Length, "both"); Target(eng, rock2);
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest); Assert.True(Waiting(eng, y, 1) && Waiting(eng, y, 2) && Taxes(eng, 0) == "" && OnBf(eng, rock2), "both on the stack, none resolved"); Settle(eng); Assert.True(Taxes(eng, 0) == "{2}" && !OnBf(eng, rock2), "both resolved"); Done(eng);
    }

    /// <summary>701.34a: proliferate gives another lore counter: at 1 chapter II, at 3 chapter IV and then the sacrifice. Two Sagas at once: both chapters.</summary>
    [MtgTest]
    public static void Test_Proliferate()
    {
        void More(GameEngine eng, params int[] ids)
        {
            PassTo(eng, 0); Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, Bastion, 0), 0, null)); LeaveForced.Until(eng, e => e.Pending is ProliferateRequest); var q = (ProliferateRequest)eng.Pending!;
            Assert.True(ids.All(q.Permanents.Contains), "offered"); Ok(eng.SubmitDecision(new ProliferateResponse(q.RequestId, 0, ids.ToImmutableArray(), ImmutableArray<int>.Empty)));
        }
        var eng = Table(2, new[] { (0, Bastion), (1, Four) }); int y = Yo(eng); More(eng, y); Settle(eng); Assert.Equal((2, "I,II"), (Lore(eng, y), Chapters(eng, y)), "at 1");
        More(eng); Settle(eng); Assert.Equal((2, "I,II"), (Lore(eng, y), Chapters(eng, y)), "not chosen"); SetLore(eng, y, 3); Settle(eng); More(eng, y); Until(eng, y, 4); Assert.Equal(4, Lore(eng, y), "at 3: IV waits"); Settle(eng); Assert.Equal((-1, 1), (Lore(eng, y), Money(eng)), "then sacrificed"); Done(eng);
        eng = Table(2, new[] { (0, Bastion), (0, Plain) }); y = Yo(eng); int t = One(eng, Plain, 0); SetLore(eng, t, 1); Settle(eng); int life = Life(eng, 0); More(eng, y, t); Settle(eng); Assert.Equal(("{2}", 10), (Taxes(eng, 0), Life(eng, 0) - life), "both"); Done(eng);
    }

    /// <summary>[wotc] Yojimbo dies with IV on the stack: still Treasures. IV leaves the stack without resolving: it is sacrificed all the same (704.5s).</summary>
    [MtgTest]
    public static void Test_LastChapter_WithoutItsSaga_OrWithoutResolving()
    {
        var eng = Table(2, new[] { (1, Four) }); int y = Yo(eng); SetLore(eng, y, 4); Until(eng, y, 4); eng.TestMoveObject(y, Zone.Graveyard); Settle(eng); Assert.Equal(1, Money(eng), "gone, and still Treasures"); Done(eng);
        eng = Table(2, new[] { (1, Four) }); y = Yo(eng); SetLore(eng, y, 3); Settle(eng); SetLore(eng, y, 4); Until(eng, y, 4); eng.TestFact(new SpellResolvedEvent(0, eng.State.Stack.Single(i => i.Chapter == 4).StackId, SpellOutcome.None, null, null)); Settle(eng); AfterCombat(eng);
        Assert.Equal((false, 0), (OnBf(eng, y), Money(eng)), "countered: sacrificed, no Treasure"); Done(eng);
    }

    /// <summary>704.5s: any of its own chapters keeps it, not only the last; another Saga's doesn't. A last chapter dropped for want of a target (603.3d) has left the stack.</summary>
    [MtgTest]
    public static void Test_WhatKeepsIt()
    {
        Holds(Sagas.Ablation.OnlyLastChapterCounts, () =>
        {
            var eng = Table(2, Nothing, Plain); int t = Put(eng, 0, Plain), life = Life(eng, 0); Settle(eng); SetLore(eng, t, 3); LeaveForced.Until(eng, e => e.Pending is TriggerOrderRequest); var q = (TriggerOrderRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new TriggerOrderResponse(q.RequestId, 0, q.TriggerIds.OrderBy(i => eng.State.QueuedTriggers.Single(x => x.TriggerId == i).Chapter).ToImmutableArray()))); // III on top: it resolves first, and II keeps the Saga
            for (int left = 2; left > 0; left--) { LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Count(i => i.Chapter > 0) == left); Assert.Equal((true, left == 2), (OnBf(eng, t), Waiting(eng, t, 3)), $"{left} on the stack: it stays"); }
            Settle(eng); Assert.Equal((false, 111), (OnBf(eng, t), Life(eng, 0) - life), "then not"); Done(eng);
        });
        var eng = Table(2, Nothing, Plain); int a = Put(eng, 0, Plain); Settle(eng); int y = Yo(eng); SetLore(eng, y, 2); Until(eng, y, 2); SetLore(eng, a, 3); LeaveForced.Until(eng, e => !OnBf(e, a)); Assert.True(Waiting(eng, y, 2) && eng.State.Stack.Length == 1, "gone while another Saga's chapter waits"); Done(eng);
    }

    [MtgTest]
    public static void Test_LastChapter_NoTarget()
    {
        string only = C("g_only", "Enchantment", "{0}", ",\"subtypes\":[\"Saga\"],\"abilities\":[" + Chapter("1", "{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"controller\":\"opponent\",\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Enchantment\"]},{\"types\":[\"Creature\"],\"state\":[\"tapped\"]}]}}") + "]");
        var one = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + only + "]}").All.ToList(); Assert.True(one[0].Supported, "setup: " + one[0].UnsupportedReason); var all = Db().All.Concat(one); var eng = BoardOn(new CardDatabase(all), 1181, new[] { 6, 0 }, Nothing, new[] { "g_only" }); Rested(eng);
        int s = Put(eng, 0, "g_only"); Settle(eng); Assert.True(eng.Log.OfType<TriggerDroppedEvent>().Any(d => d.Reason.Contains("603.3d", StringComparison.Ordinal)), "setup: dropped"); Assert.True(!OnBf(eng, s), "sacrificed"); Done(eng);
    }

    /// <summary>715.3c, 109.5: stolen: the new controller puts the counters on, on their own turn, and is "you" of the chapters.</summary>
    [MtgTest]
    public static void Test_Stolen()
    {
        var eng = Table(3, Nothing); int y = Yo(eng); Steal(eng, y, 1); Main1(eng, 1); Assert.Equal((2, "", "{2}"), (Lore(eng, y), Taxes(eng, 0), Taxes(eng, 1)), "player 1's turn, player 1's tax"); Main1(eng, 0); Assert.Equal(2, Lore(eng, y), "not on yours"); Done(eng);
    }

    /// <summary>[wotc]: without its chapter abilities it gets no counter and isn't sacrificed (505.4, 704.5s).</summary>
    [MtgTest]
    public static void Test_NoAbilities()
    {
        Holds(Sagas.Ablation.NoChaptersSacrificed, () =>
        {
            var eng = Table(2, Nothing); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng); eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, y, Yojimbo, "removeAllAbilities", 0, 0, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(y), CreatedTurn: eng.State.TurnNumber));
            SetLore(eng, y, 5); Settle(eng); Assert.Equal((5, "I,II,III"), (Lore(eng, y), Chapters(eng, y)), "no chapter, no sacrifice"); Main1(eng, 0); Assert.Equal(5, Lore(eng, y), "no counter"); Done(eng);
        });
    }

    /// <summary>707.2, 715.3a: a token copy enters with one lore counter of its own and starts at chapter I. 707.10: a copy of a chapter ability hasn't triggered.</summary>
    [MtgTest]
    public static void Test_TokenCopy()
    {
        var eng = Table(2, new[] { (0, Helm) }); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng); Attach(eng, One(eng, Helm, 0), y); LeaveForced.Until(eng, e => Tokens(e, Yojimbo).Count == 1); int copy = Tokens(eng, Yojimbo)[0]; Settle(eng);
        Assert.Equal((1, "I", 3), (Lore(eng, copy), Chapters(eng, copy), Lore(eng, y)), "the token starts at I"); AfterCombat(eng); Main1(eng, 0); Assert.Equal((2, "I,II"), (Lore(eng, copy), Chapters(eng, copy)), "and goes on"); Done(eng);
    }
    [MtgTest]
    public static void Test_CopiedChapter()
    {
        var eng = Table(2, new[] { (0, StackCopyTests.Strionic), (1, Four) }); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng); SetLore(eng, y, 4); Until(eng, y, 4); PassTo(eng, 0); int iv = eng.State.Stack.Single(i => i.Chapter == 4).StackId;
        Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, StackCopyTests.Strionic, 0), 0, iv)); LeaveForced.Until(eng, e => e.State.Stack.Count(i => i.SourceObjectId == y) == 2); Assert.Equal(1, eng.State.Stack.Count(i => i.Chapter == 4), "only the first is the chapter that triggered"); Settle(eng);
        Assert.Equal((false, 2), (OnBf(eng, y), Money(eng)), "both resolve"); Done(eng);
    }

    // ------------------------------------------------------------------ chapter I
    /// <summary>"An opponent controls" goes with all three kinds; a creature must be tapped, also when the ability resolves (608.2b).</summary>
    [MtgTest]
    public static void Test_ChapterI_Targets()
    {
        var eng = Table(3, new[] { (0, Rock), (1, Rock), (2, Main), (1, Four), (2, Four), (0, Four) }); int tapped = One(eng, Four, 1), rock = One(eng, Rock, 1), ench = One(eng, Main, 2);
        foreach (int id in new[] { tapped, One(eng, Four, 0) }) eng.TestFact(new ObjectTappedEvent(0, id, true)); int y = Put(eng, 0, Yojimbo); LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest); var q = (AbilityTargetsRequest)eng.Pending!;
        Assert.Equal(string.Join(",", new[] { tapped, rock, ench }.OrderBy(x => x)), string.Join(",", q.Options.Select(o => o.Id).OrderBy(x => x)), "their artifact, enchantment and tapped creature"); Assert.Equal("Choose the target for Summon: Yojimbo: Summon: Yojimbo entered. I — Exile target artifact, enchantment, or tapped creature an opponent controls.", q.Sentence);
        Target(eng, tapped); LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest); eng.TestFact(new ObjectTappedEvent(0, tapped, false)); Settle(eng); Assert.True(OnBf(eng, tapped), "untapped in response: nothing happens"); Assert.True(OnBf(eng, y), "Yojimbo stays"); Done(eng);
        eng = Table(2, new[] { (1, Four) }); tapped = One(eng, Four, 1); eng.TestFact(new ObjectTappedEvent(0, tapped, true)); Put(eng, 0, Yojimbo); Settle(eng); Assert.True(!OnBf(eng, tapped) && eng.State.Exile.Count(x => O(eng, x).DefinitionId == Four) == 1, "exiled"); Done(eng);
    }

    // ------------------------------------------------------------------ chapters II and III
    /// <summary>The tax is on every creature, also one that comes later (611.2c), and stays when Yojimbo is gone; it adds to another and to Ghostly Prison (508.1h); it isn't about your planeswalkers.</summary>
    [MtgTest]
    public static void Test_Tax_WhatItCosts()
    {
        void Case(string what, string prices, (int, string)[] perms, Action<GameEngine, int>? then = null)
        {
            var eng = Table(3, perms.Append((1, Bear)).ToArray(), Prison); int y = Yo(eng); SetLore(eng, y, 2); Settle(eng); then?.Invoke(eng, y);
            var q = Declares(eng, 1); Assert.Equal(prices, Prices(q, One(eng, Bear, 1)), what); AfterCombat(eng); Done(eng);
        }
        Case("chapter II", "0:2 2:0", Nothing); Case("beside Ghostly Prison", "0:4 2:0", new[] { (0, Prison) }); Case("II and III", "0:4 2:0", Nothing, (e, y) => { SetLore(e, y, 3); Settle(e); }); Case("another player's Prison", "0:2 2:2", Nothing, (e, _) => Put(e, 2, Prison));
        Holds(Sagas.Ablation.TaxEndsWithSource, () => Case("Yojimbo gone", "0:2 2:0", Nothing, (e, y) => { e.TestMoveObject(y, Zone.Graveyard); Settle(e); }));
        Holds(Sagas.Ablation.TaxOnPlaneswalkers, () =>
        {
            var eng = Table(2, new[] { (1, W5), (0, Bear) }); Taxed(eng, 1); int w = One(eng, W5, 1); var q = Declares(eng, 0); int lands = All(eng, "plateau", 0).Count(x => !O(eng, x).Tapped); int bear = One(eng, Bear, 0);
            Assert.Equal("1:2", Prices(q, bear), "the player"); Sends(eng, To(eng, bear, w)); LeaveForced.Until(eng, e => e.State.Step > TurnStep.DeclareAttackers || e.Pending is PriorityActionRequest); Assert.Equal(lands, All(eng, "plateau", 0).Count(x => !O(eng, x).Tapped), "the planeswalker is free"); AfterCombat(eng); Done(eng);
        });
    }

    /// <summary>It is paid as attackers are declared, for each creature that attacks you (508.1h-j); one that enters after the chapter resolved pays too.</summary>
    [MtgTest]
    public static void Test_Tax_IsPaid()
    {
        var eng = Table(2, new[] { (0, Bear), (0, Bear) }, AttackDutyTests.Dragon); Taxed(eng, 1); int late = Put(eng, 0, AttackDutyTests.Dragon); StackCopyTests.Rig(eng, 20, 20, 1); var q = Declares(eng, 0); var bears = All(eng, Bear, 0);
        Assert.Equal("1:2", Prices(q, late), "it came later"); int free() => All(eng, "plateau", 0).Count(x => !O(eng, x).Tapped); int had = free(); Sends(eng, At(bears[0], 1), At(late, 1)); AfterCombat(eng); Assert.Equal(4, had - free(), "{2} for each of two"); Done(eng);
    }

    /// <summary>Until your next turn begins (also an extra turn); if you leave the game, until it would have begun (800.4m); not at another player's.</summary>
    [MtgTest]
    public static void Test_Tax_HowLong()
    {
        var eng = Table(3, Nothing); int turn = eng.State.TurnNumber; Taxed(eng, 0); Taxed(eng, 1); Main1(eng, 1); Assert.Equal(("{2}", ""), (Taxes(eng, 0), Taxes(eng, 1)), "player 1's began"); Main1(eng, 2); Assert.Equal("{2}", Taxes(eng, 0), "not yours yet"); Main1(eng, 0); Assert.Equal("", Taxes(eng, 0), "yours"); Done(eng);
        eng = Table(3, Nothing); Taxed(eng, 0); eng.AddExtraTurn(0); int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber == t + 1 && e.Pending is PriorityActionRequest); Assert.Equal((0, ""), (eng.State.ActivePlayer, Taxes(eng, 0)), "an extra turn"); Done(eng);
        eng = Table(3, new[] { (1, Bear) }); int y = Yo(eng); SetLore(eng, y, 2); Settle(eng); Main1(eng, 1); eng.LeavePlayer(0); var q = Declares(eng, 1); Assert.Equal("2:0", Prices(q, One(eng, Bear, 1)), "you left: no exception, no cost"); AfterCombat(eng); Main1(eng, 2); Main1(eng, 1); Done(eng);
        eng = Table(3, Nothing); y = Yo(eng); SetLore(eng, y, 2); Until(eng, y, 2); eng.LeavePlayer(0); Settle(eng); Assert.Equal("", Taxes(eng, 0), "left with the chapter on the stack"); Done(eng);
    }

    /// <summary>508.1d, [wotc]: a creature that must attack may stay home rather than pay, as long as nobody else and no planeswalker can be attacked for free.</summary>
    [MtgTest]
    public static void Test_Tax_AndMustAttack()
    {
        void Case(string what, bool must, int players, (int, string)[] perms, Action<GameEngine, int> then)
        {
            var eng = Table(players, perms.Append((0, AttackDutyTests.Ogre)).ToArray()); int o = One(eng, AttackDutyTests.Ogre, 0); Taxed(eng, 1); then(eng, o); Assert.Equal(must, Declares(eng, 0).LegalAttackers.Single(a => a.CreatureId == o).MustAttack != null, what); AfterCombat(eng); Done(eng);
        }
        Case("the only opponent", false, 2, Nothing, (_, _) => { }); Case("another opponent", true, 3, Nothing, (_, _) => { }); Case("a planeswalker", true, 2, new[] { (1, W5) }, (_, _) => { }); Case("both ask a price", false, 3, Nothing, (e, _) => Taxed(e, 2));
        Case("goaded by the other, who is free", true, 3, Nothing, (e, o) => e.TestFact(new PermanentGoadedEvent(0, o, 2)));
    }

    /// <summary>The test PR 57's review asked for: a creature that can't attack one opponent, beside a tax that differs between opponents: each place left shows its own price (508.1c, 508.1h).</summary>
    [MtgTest]
    public static void Test_BarredCreature_EachPlaceLeftHasItsOwnPrice()
    {
        var eng = Table(4, new[] { (0, Bear), (3, Prison) }, AttackDutyTests.Dragon); Taxed(eng, 1, "{1}"); Taxed(eng, 3, "{3}"); int d = Put(eng, 0, AttackDutyTests.Dragon); StackCopyTests.Rig(eng, 20, 1, 20, 3, 2); var q = Declares(eng, 0);
        Assert.Equal(("1:1 2:0 3:5", "2:0 3:5"), (Prices(q, One(eng, Bear, 0)), Prices(q, d)), "player 1 is barred for the Dragon"); int free() => All(eng, "plateau", 0).Count(x => !O(eng, x).Tapped); int had = free(); Sends(eng, At(d, 3)); AfterCombat(eng); Assert.Equal(5, had - free(), "and that is what it costs"); Done(eng);
    }

    /// <summary>1.35.0: the player's view shows each tax and whose turn ends it, to every seat.</summary>
    [MtgTest]
    public static void Test_PlayerSurface()
    {
        var eng = Table(2, Nothing); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng);
        foreach (int seat in new[] { 0, 1 }) { var v = eng.ViewFor(seat); Assert.Equal("2@0 2@0", string.Join(" ", v.Seats[0].AttackTaxes!.Value.Select(t => $"{t.Cost.Total}@{t.UntilTurnOf}"))); Assert.True(v.Seats[1].AttackTaxes == null, "nothing on the other"); Assert.Equal(3, v.Battlefield.Single(x => x.ObjectId == y).Counters!.Value.Single(c => c.Name == Sagas.Counter).Count, "lore counters"); }
        Done(eng);
    }

    // ------------------------------------------------------------------ chapter IV
    /// <summary>[wotc]: X is counted once, as it resolves: opponents, not creatures; power 4 or more, tapped or not; not you, not a player who left.</summary>
    [MtgTest]
    public static void Test_ChapterIV_CountsOpponents()
    {
        void Case(string what, int x, (int, string)[] perms, Action<GameEngine>? then = null)
        { var eng = Table(4, perms); int y = Yo(eng); SetLore(eng, y, 3); Settle(eng); SetLore(eng, y, 4); Until(eng, y, 4); then?.Invoke(eng); Settle(eng); Assert.Equal((x, false), (Money(eng), OnBf(eng, y)), what); Done(eng); }
        Case("two of one, one of another, a small one of the third", 2, new[] { (1, Four), (1, Four), (2, Four), (3, Bear), (0, Four) }); Case("none", 0, new[] { (3, Bear), (0, Four) }); Case("tapped counts", 1, new[] { (1, Four) }, e => e.TestFact(new ObjectTappedEvent(0, One(e, Four, 1), true)));
        Case("one goes before it resolves", 1, new[] { (1, Four), (2, Four) }, e => e.TestMoveObject(One(e, Four, 1), Zone.Graveyard)); Case("one leaves the game", 1, new[] { (1, Four), (2, Four) }, e => e.LeavePlayer(1));
    }

    /// <summary>The creature: 5/5 with vigilance the whole time: it attacks on the turn after it came, stays untapped, and may die like any other (704.5g).</summary>
    [MtgTest]
    public static void Test_IsACreature()
    {
        var eng = Table(2, Nothing); int y = Yo(eng); Main1(eng, 0); int life = Life(eng, 1); Attacks(eng, 0, (y, 1)); AfterCombat(eng); Assert.Equal((life - 5, false), (Life(eng, 1), O(eng, y).Tapped), "vigilance"); eng.TestMoveObject(y, Zone.Graveyard); int again = Yo(eng); Assert.Equal((1, "I"), (Lore(eng, again), Chapters(eng, again)), "back: a new object, chapter I"); Done(eng);
    }

    /// <summary>It enters in the middle of combat: chapter I then, the next counter only in the next precombat main phase (505.4: not the second main phase).</summary>
    [MtgTest]
    public static void Test_EntersInCombat()
    {
        var eng = Table(2, new[] { (0, Bear), (1, Rock) }); int rock = One(eng, Rock, 1); Attacks(eng, 0, (One(eng, Bear, 0), 1)); int y = Put(eng, 0, Yojimbo); AfterCombat(eng); Assert.Equal((1, "I", false), (Lore(eng, y), Chapters(eng, y), OnBf(eng, rock)), "chapter I in combat, nothing in the second main phase"); Main1(eng, 0); Assert.Equal(2, Lore(eng, y), "next turn"); Done(eng);
    }
}
