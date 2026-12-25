using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Finality counters, casting small creatures from the graveyard, sneak: Leonardo, Sewer Samurai (122.1h, 601.3, 702.190, 508.4; D113, D114; ruling ENGINE-2026-12-25-monarch-sneak, rows 2 to 4).
/// [wotc 2026-01-27]. Every scenario ends with Finish: ValidateState and replay.</summary>
public static class SneakTests
{
    internal const string Leo = "leonardo_sewer_samurai", File = "sneak-leonardo-sewer-samurai", Small = "s_15", Weak = "s_51", Mid = "s_22", Walker = "s_walker", Exiler = "s_exiler", Altar = "s_altar", Dies = "s_dies";
    private const string AnyCreature = "{\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static readonly string[] Extra =
    {
        C(Small, "Creature", "{W}", Body("Wall", 1, 5)), C(Weak, "Creature", "{W}", Body("Ogre", 5, 1)), C(Mid, "Creature", "{W}", Body("Bear", 2, 2)), C("s_flash", "Creature", "{W}", Body("Bird", 1, 1, ",\"keywords\":[\"flash\"]")),
        C("s_thing", "Artifact", "{1}", ""), C(Walker, "Planeswalker", "{1}", ",\"loyalty\":9"), C(Dies, "Enchantment", "{1}", ",\"abilities\":[" + Gain("dies", AnyCreature, 1) + "]"),
        C("s_attack", "Enchantment", "{1}", ",\"abilities\":[" + Gain("attacks", AnyCreature, 1) + "]"),
        C(Exiler, "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"battlefield\",\"toZone\":\"graveyard\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"whileSourceRemains\"}]"),
        C(Altar, "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = CombatCards.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(AuraTests.Shape(File)).All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + string.Join(",", Extra) + "]}").All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(int players, string perms, params string[] hand)
    { var eng = BoardOn(Db(), 23, new int[players], perms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x[0] - '0', x[2..])).ToArray(), hand.Append(Leo).ToArray()); Rested(eng); return eng; }
    private static int Id(GameEngine eng, string def, int p = 0) => eng.State.Battlefield.First(x => O(eng, x).DefinitionId == def && O(eng, x).OwnerIndex == p);
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void White(GameEngine eng, int n = 8, int p = 0) { PassTo(eng, p); eng.TestFact(new ManaAddedEvent(0, p, ManaColor.White, n)); }
    private static int Finality(GameEngine eng, int id) => NamedCounters.CountOf(O(eng, id), "finality");
    private static void Mark(GameEngine eng, int id, int n = 1) => eng.TestFact(new CounterChangedEvent(0, id, n, "finality"));
    private static bool Offered(GameEngine eng, int card, int p = 0) { PassTo(eng, p); return ((PriorityActionRequest)eng.Pending!).Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == card); }
    private static bool Begins(GameEngine eng, int card, int p = 0) { PassTo(eng, p); int n = eng.Log.Count; bool ok = ModesTests.Start(eng, p, card, -1).Ok; if (!ok) Assert.Equal(n, eng.Log.Count, "a refusal logs nothing"); return ok; }
    /// <summary>Cast this card by the way named (null: no question expected), returning this creature if asked. The spell is on the stack after it.</summary>
    private static StackItem Cast(GameEngine eng, int card, string? way = null, int? back = null)
    {
        PassTo(eng, 0); Ok(ModesTests.Start(eng, 0, card, -1));
        for (int i = 0; i < 20 && eng.Pending is not (null or PriorityActionRequest); i++)
            if (eng.Pending is AlternativeCostRequest q) Ok(eng.SubmitDecision(new AlternativeCostResponse(q.RequestId, 0, q.Options.ToList().FindIndex(o => o.Kind == way))));
            else if (eng.Pending is AbilityCostChoiceRequest c) { Assert.Equal("return", c.CostKind, "kind"); Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(c.RequestId, 0, c.Options.ToList().FindIndex(o => o[0] == back)))); }
            else if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
            else if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
            else TestHelpers.AutoHandleNonPriority(eng);
        return eng.State.Stack.Last(s => s.Kind == StackItemKind.Spell);
    }
    private static void Resolve(GameEngine eng) => LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending != null);
    /// <summary>These creatures of player 0 attack player 1; the blocks are made and player 0 has priority in the declare blockers step with mana.</summary>
    private static void Combat(GameEngine eng, int[] with, params (int, int)[] blocks) => Combat(eng, with.Select(a => new AttackAssignment(a, 1)).ToArray(), blocks);
    private static void Combat(GameEngine eng, AttackAssignment[] with, params (int, int)[] blocks)
    {
        var q = Declares(eng, 0); Ok(eng.SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, with.ToImmutableArray())));
        if (blocks.Length > 0) Blocks(eng, 1, blocks);
        LeaveForced.Until(eng, e => e.State.Step == TurnStep.DeclareBlockers && e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(eng);
    }
    private static AttackerDecl? Decl(GameEngine eng, int id) => eng.State.Combat?.Attackers.FirstOrDefault(a => a.AttackerId == id);
    private static void With(GameEngine.SneakAblation a, Action run, string what) { run(); GameEngine.TestSneakAblation = a; try { B1ProtectionTests.Fails(run, what); } finally { GameEngine.TestSneakAblation = 0; } }

    [MtgTest]
    public static void Test_Leonardo_LoadsAndSays()
        => LoadsAndSays(File, "Sneak {2}{W}{W}", "Double strike", "During your turn, you may cast creature spells with power or toughness 1 or less from your graveyard. If you cast a spell this way, that creature enters with a finality counter on it.");

    /// <summary>Only the one form is built; the loader and the manifest's oracle agree on each.</summary>
    [MtgTest]
    public static void Test_Leonardo_NearMisses_Refused()
    {
        string card = System.Text.Json.Nodes.JsonNode.Parse(AuraTests.Shape(File))!["cards"]![0]!.ToJsonString(); var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (what, from, to) in new[] { ("no counter", ",\"withCounter\":\"finality\"", ""), ("another counter", "\"withCounter\":\"finality\"", "\"withCounter\":\"charge\""), ("any turn", "\"during\":\"yourTurn\",", ""), ("everyone", "\"players\":\"you\"", "\"players\":\"eachPlayer\""),
            ("mana value", "\"stat\":\"power\"", "\"stat\":\"manaValue\""), ("until end of turn", "whileSourceRemains", "untilEndOfTurn"), ("sneak with X", "{2}{W}{W}", "{X}{W}"), ("sneak as a number", "\"{2}{W}{W}\"", "4"), ("sneak on an artifact", "\"types\":[\"Creature\"],\"subtypes\"", "\"types\":[\"Artifact\"],\"subtypes\"") })
        {
            string bad = card.Replace(from, to, StringComparison.Ordinal); Assert.True(bad != card, "setup: " + what);
            bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + bad + "]}").All.First().Supported, says = oracle.Check(bad, "0.47").Supported; Assert.True(!loads && !says, $"{what}: loader {loads}, oracle {says}");
        }
        Assert.True(oracle.Check(card, "0.47").Supported, "the oracle takes the card itself");
        Refused(("a finality counter placed by an effect", "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"addCounters\",\"counter\":\"finality\",\"count\":1,\"target\":{\"self\":true}}]}"));
    }

    // ------------------------------------------------------------------ finality (rules 8 and 9)
    /// <summary>122.1h: destroyed, sacrificed as a cost, 0 toughness, two counters, no abilities, a noncreature, a token: exiled, and nothing died. To the hand: as usual. Ablation: ignored on a sacrifice.</summary>
    [MtgTest]
    public static void Test_Finality_ExiledInstead()
    {
        void Run()
        {
            foreach (var how in new[] { "destroy", "sacrifice", "toughness", "two", "blank", "thing", "hand", "none" })
            {
                var eng = Game(2, "0:s_22 0:s_dies 0:s_altar 0:s_thing"); int id = Id(eng, how == "thing" ? "s_thing" : Mid); if (how != "none") Mark(eng, id, how == "two" ? 2 : 1);
                int life = Life(eng, 0);
                if (how == "blank") eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, Mid, "removeAllAbilities", 0, 0, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(id)));
                if (how == "sacrifice") { PassTo(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, Id(eng, Altar), 0), null, null); }
                else if (how == "toughness") eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, Mid, "modifyPT", 0, -2, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(id)));
                else eng.TestMoveObject(id, how == "hand" ? Zone.Hand : Zone.Graveyard);
                if (how == "toughness") At(eng, TurnStep.End); Settle(eng); var moved = eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.OldObjectId == id); Assert.True(moved != null, how + ": moved"); var went = moved!.NewObject;
                Assert.Equal(how == "hand" ? Zone.Hand : how == "none" ? Zone.Graveyard : Zone.Exile, went.Zone, how); Assert.Equal(life + (how == "sacrifice" ? 1 : 0) + (how == "none" ? 1 : 0), Life(eng, 0), how + ": nothing died"); Assert.True(went.Counters == null, "400.7"); Finish(eng);
            }
        }
        Run(); ReplacementEngine.TestFinalityIgnoresSacrifice = true; try { B1ProtectionTests.Fails(Run, "finality ignored on a sacrifice"); } finally { ReplacementEngine.TestFinalityIgnoresSacrifice = false; }
    }

    /// <summary>616.1: beside "if it would go to a graveyard, exile it": its controller orders them, either first, and it is exiled once. The counter's name and text are there.</summary>
    [MtgTest]
    public static void Test_Finality_BothOrders()
    {
        foreach (bool first in new[] { true, false })
        {
            var eng = Game(2, "0:s_exiler 1:s_22"); int id = Id(eng, Mid, 1); Mark(eng, id); eng.TestMoveObject(id, Zone.Graveyard); var q = (ReplacementOrderRequest)eng.Pending!;
            Assert.True(q.PlayerIndex == 1 && q.CandidateReplacementIds.Length == 2 && q.Items!.Value.Any(i => i.Text.StartsWith("Finality counter: exile", StringComparison.Ordinal)), "both: " + string.Join("; ", q.Items!.Value.Select(i => i.Text)));
            Ok(eng.SubmitDecision(new ReplacementOrderResponse(q.RequestId, 1, q.CandidateReplacementIds.OrderBy(i => first ? i : -i).ToImmutableArray()))); Settle(eng);
            Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == id && m.NewObject.Zone == Zone.Exile), "exiled once"); Assert.Equal(1, eng.Log.OfType<ReplacementAppliedEvent>().Count(), "the second no longer applies"); Finish(eng);
        }
    }

    // ------------------------------------------------------------------ casting from the graveyard (rules 10 to 12)
    /// <summary>601.3: 1/5 and 5/1, not 2/2, a noncreature, a land; on your own turn, at sorcery speed unless it has flash; with Leonardo only; from your own graveyard.</summary>
    [MtgTest]
    public static void Test_Leonardo_WhatMayBeCast()
    {
        var eng = Game(2, "0:" + Leo + " 1:s_15", Small, Weak, Mid, "s_thing", "s_flash"); var at = new[] { Small, Weak, Mid, "s_thing", "s_flash" }.ToDictionary(x => x, x => Put(eng, 0, x, Zone.Graveyard)); int theirs = Put(eng, 1, Small, Zone.Graveyard); White(eng);
        Assert.Equal("s_15 s_51 s_flash", string.Join(" ", at.Where(x => Offered(eng, x.Value)).Select(x => x.Key).OrderBy(x => x, StringComparer.Ordinal)), "main phase"); Assert.True(!Offered(eng, theirs) && !Begins(eng, theirs) && !Begins(eng, at[Mid]), "not these");
        Assert.True(!Offered(eng, theirs, 1), "their own turn isn't this one");
        LeaveForced.Until(eng, e => e.State.Step == TurnStep.End && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(eng); Assert.True(Offered(eng, at["s_flash"]) && !Offered(eng, at[Small]) && !Begins(eng, at[Small]), "timing");
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(eng); Assert.True(!Offered(eng, at["s_flash"]) && !Begins(eng, at["s_flash"]), "not on another's turn"); Finish(eng);
        var none = Game(2, "0:s_22", Small); int c = Put(none, 0, Small, Zone.Graveyard); White(none); Assert.True(!Offered(none, c) && !Begins(none, c), "no Leonardo");
    }

    /// <summary>The creature enters with one finality counter, also when Leonardo is gone by then; by another permission it has none (rule 12); killed, it is exiled.</summary>
    [MtgTest]
    public static void Test_Leonardo_TheCounter()
    {
        foreach (var how in new[] { "stays", "gone", "norika" })
        {
            var eng = Game(2, "0:" + Leo, Small); int c = Put(eng, 0, Small, Zone.Graveyard); if (how == "norika") eng.TestFact(new PlayPermissionGrantedEvent(0, c, 0, "601.3", FromGraveyard: true, UntilEndOfTurn: true)); White(eng);
            var st = Cast(eng, c); Assert.Equal(how == "norika" ? null : "finality", st.Choices?.EntersWith, how); if (how == "gone") eng.TestMoveObject(Id(eng, Leo), Zone.Hand); Resolve(eng);
            int id = Id(eng, Small); Assert.Equal(how == "norika" ? 0 : 1, Finality(eng, id), how); Assert.True(eng.ViewFor(1).Battlefield.First(v => v.ObjectId == id).Counters is var seen && (seen?.Any(x => x.Name == "finality") ?? false) == (how != "norika"), "public");
            eng.TestMoveObject(id, Zone.Graveyard); Settle(eng); Assert.Equal(how == "norika" ? 1 : 0, eng.State.Players[0].Graveyard.Count(x => O(eng, x).DefinitionId == Small), "then"); Finish(eng);
        }
        var cancel = Game(2, "0:" + Leo, Small); int k = Put(cancel, 0, Small, Zone.Graveyard); White(cancel); Ok(ModesTests.Start(cancel, 0, k, -1)); if (cancel.Pending is { } p and not PriorityActionRequest) Ok(cancel.SubmitDecision(new CancelResponse(p.RequestId, 0)));
        Assert.True(cancel.State.Stack.IsEmpty ? Offered(cancel, k) : true, "taken back: the same offer"); Finish(cancel);
    }

    // ------------------------------------------------------------------ sneak (rules 13 to 17)
    /// <summary>702.190a: no attacker, a blocked one, an unblocked one, a stolen one, a token; another step, the opponent's turn; a non-empty stack is fine. Ablation: a blocked one will do.</summary>
    [MtgTest]
    public static void Test_Sneak_When()
        => With(GameEngine.SneakAblation.BlockedToo, () =>
        {
            var main = Game(2, "0:s_22", Leo); int h0 = Put(main, 0, Leo, Zone.Hand); White(main); Assert.True(Offered(main, h0), "for its mana cost"); Ok(ModesTests.Start(main, 0, h0, -1)); Assert.True(main.Pending is not AlternativeCostRequest, "one way only"); Finish(main);
            var eng = Game(2, "0:s_22 1:s_15", Leo); int h = Put(eng, 0, Leo, Zone.Hand), a = Id(eng, Mid); Combat(eng, new[] { a }, (Id(eng, Small, 1), a)); Assert.True(!Offered(eng, h) && !Begins(eng, h), "blocked"); Finish(eng);
            var free = Game(2, "0:s_22 1:s_15", Leo); h = Put(free, 0, Leo, Zone.Hand); a = Id(free, Mid);
            Ok(free.SubmitDecision(new DeclareAttackersResponse(Declares(free, 0).RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1))))); LeaveForced.Until(free, e => e.State.Step == TurnStep.DeclareAttackers && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(free); Assert.True(!Offered(free, h), "before blocks");
            LeaveForced.Until(free, e => e.State.Step == TurnStep.DeclareBlockers && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(free, 3); Assert.True(!((PriorityActionRequest)free.Pending!).Available.First(x => x.CardObjectId == h).Affordable && !Begins(free, h), "{2}{W}{W} is more than three"); White(free, 1); Assert.True(Offered(free, h), "unblocked"); Finish(free);
            var theirs = Game(2, "1:s_22", Leo); h = Put(theirs, 0, Leo, Zone.Hand); Attacks(theirs, 1, (Id(theirs, Mid, 1), 0)); LeaveForced.Until(theirs, e => e.State.Step == TurnStep.DeclareBlockers && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); White(theirs); Assert.True(!Offered(theirs, h) && !Begins(theirs, h), "their turn"); Finish(theirs);
        }, "a blocked creature may be returned");

    /// <summary>Rules 14 to 16: the choice among two, a stolen creature goes to its owner's hand, a token ceases to exist; Leonardo is tapped, attacking the same player, unblocked, never declared (508.4c), and deals damage twice (510.4).</summary>
    [MtgTest]
    public static void Test_Sneak_TakesItsPlace()
        => With(GameEngine.SneakAblation.AttacksAnyone, () =>
        {
            foreach (var how in new[] { "two", "stolen", "token", "stack" })
            {
                var eng = Game(3, "0:s_22 0:s_51 1:s_22 0:s_attack", Leo, "s_flash"); int h = Put(eng, 0, Leo, Zone.Hand), mine = Id(eng, Mid), other = Id(eng, Weak), back = mine;
                if (how == "stolen") { back = Id(eng, Mid, 1); Steal(eng, back, 0); Rested(eng); }
                if (how == "token") { back = eng.State.NextObjectId; eng.TestFact(new TokenCreatedEvent(0, new GameObject(back, Mid, 0, 0, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "test", null)); Rested(eng); }
                Combat(eng, new[] { new AttackAssignment(back, 2), new AttackAssignment(other, 1) }); int l1 = Life(eng, 1), l2 = Life(eng, 2), l0 = Life(eng, 0);
                if (how == "stack") { Cast(eng, Put(eng, 0, "s_flash", Zone.Hand)); PassTo(eng, 0); }
                var st = Cast(eng, h, null, back); Assert.True(!OnBf(eng, back) && st.Choices is { Way: "sneak", Sneak: { Player: 2, PlaneswalkerId: null } } && eng.State.Players[0].Mana.Total == (how == "stack" ? 3 : 4), "paid");
                Assert.Equal(how == "token" ? 0 : 1, eng.State.Players[how == "stolen" ? 1 : 0].Hand.Count(x => O(eng, x).DefinitionId == Mid && x > back), how + ": its owner's hand"); Assert.True(eng.ViewFor(1).Stack.Last().Description!.Contains("sneak", StringComparison.Ordinal), "public");
                Resolve(eng); int leo = Id(eng, Leo); Assert.True(O(eng, leo).Tapped && Decl(eng, leo) is { DefenderPlayerIndex: 2, WasBlocked: false, PlaneswalkerId: null } && Decl(eng, other) is { DefenderPlayerIndex: 1 }, how + ": tapped, attacking player 2"); Assert.Equal(l0, Life(eng, 0), "nothing attacked again");
                At(eng, TurnStep.Main2); Assert.Equal((l1 - 5, l2 - 6), (Life(eng, 1), Life(eng, 2)), how + ": twice"); Finish(eng);
            }
        }, "a sneaked creature chooses freely what it attacks");

    /// <summary>Rule 15: a planeswalker, still there, gone, or gone over to the attacking player (506.3, 508.4a), or its player gone; the player gone; the spell countered (17): the creature is tapped and attacks only what is left.</summary>
    [MtgTest]
    public static void Test_Sneak_WhatIsAttacked()
    {
        foreach (var how in new[] { "walker", "walkerGone", "walkerMine", "playerGone", "countered" })
        {
            var eng = Game(3, "0:s_22 1:" + Walker, Leo, "z_no"); int h = Put(eng, 0, Leo, Zone.Hand), a = Id(eng, Mid), w = Id(eng, Walker, 1); Combat(eng, new[] { new AttackAssignment(a, 1) { PlaneswalkerId = how == "playerGone" ? null : w } });
            var st = Cast(eng, h); if (how == "walkerGone") eng.TestMoveObject(w, Zone.Hand); if (how == "walkerMine") Steal(eng, w, 0); if (how == "playerGone") eng.LeavePlayer(1);
            if (how == "countered") { int no = Put(eng, 1, "z_no", Zone.Hand); PassTo(eng, 1); ModesTests.Say(eng, ModesTests.Start(eng, 1, no, -1), null, null, st.StackId); Resolve(eng); Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == Leo) && eng.State.Players[0].Hand.Any(x => O(eng, x).DefinitionId == Mid), "it was a cost"); Finish(eng); continue; }
            Resolve(eng); int leo = Id(eng, Leo); Assert.True(O(eng, leo).Tapped, how); Assert.Equal(how == "walker" ? w : null, Decl(eng, leo)?.PlaneswalkerId, how); Assert.Equal(how == "walker", Decl(eng, leo) != null, how + ": attacking"); int life = Life(eng, 1);
            At(eng, TurnStep.Main2); if (how == "walker") Assert.Equal(3, NamedCounters.CountOf(O(eng, w), "loyalty"), "9 - 6"); if (how == "walkerMine") Assert.Equal(9, NamedCounters.CountOf(O(eng, w), "loyalty"), "nor its own planeswalker"); Assert.Equal(life, Life(eng, 1), "not the player"); Finish(eng);
        }
    }

    /// <summary>From the graveyard through another Leonardo: tapped, attacking, with a counter. And with flash as well both ways are asked; the cast taken back leaves everything as it was.</summary>
    [MtgTest]
    public static void Test_Sneak_FromTheGraveyard_AndTakenBack()
    {
        var small = "leonardo_small"; string card = System.Text.Json.Nodes.JsonNode.Parse(AuraTests.Shape(File))!["cards"]![0]!.ToJsonString().Replace(Leo, small, StringComparison.Ordinal).Replace("Leonardo, Sewer Samurai", "Small", StringComparison.Ordinal).Replace("\"power\":3", "\"power\":1", StringComparison.Ordinal).Replace("[\"double_strike\"]", "[\"flash\"]", StringComparison.Ordinal);
        var db = new CardDatabase(Db().All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.47\",\"cards\":[" + card + "]}").All)); Assert.True(db.Get(small).Supported, db.Get(small).UnsupportedReason ?? "");
        var eng = BoardOn(db, 31, new int[2], new[] { (0, Leo), (0, Mid), (0, Weak) }, new[] { small }); Rested(eng); int c = Put(eng, 0, small, Zone.Graveyard), m = Id(eng, Mid), w = Id(eng, Weak); Combat(eng, new[] { m, w });
        int Facts() => eng.Log.Count(e => e is not DecisionLoggedEvent); int log = Facts(); Ok(ModesTests.Start(eng, 0, c, -1)); var q = (AlternativeCostRequest)eng.Pending!; Assert.Equal("printed sneak", string.Join(" ", q.Options.Select(o => o.Kind)), "both ways");
        Ok(eng.SubmitDecision(new CancelResponse(q.RequestId, 0))); Assert.True(Facts() == log && Offered(eng, c), "taken back at the way");
        Ok(ModesTests.Start(eng, 0, c, -1)); q = (AlternativeCostRequest)eng.Pending!; Ok(eng.SubmitDecision(new AlternativeCostResponse(q.RequestId, 0, 1))); var r = (AbilityCostChoiceRequest)eng.Pending!; Assert.True(r.CostKind == "return" && r.Options.Length == 2 && r.Cancelable, "which one");
        Assert.True(!eng.SubmitDecision(new AbilityCostChoiceResponse(r.RequestId, 0, 2)).Ok, "not offered"); Ok(eng.SubmitDecision(new CancelResponse(r.RequestId, 0))); Assert.True(Facts() == log && OnBf(eng, m) && OnBf(eng, w) && Offered(eng, c), "taken back at the creature");
        Cast(eng, c, "sneak", w); Resolve(eng); int id = Id(eng, small); Assert.True(O(eng, id).Tapped && Decl(eng, id) is { DefenderPlayerIndex: 1 } && Finality(eng, id) == 1 && !OnBf(eng, w), "tapped, attacking, with a counter"); At(eng, TurnStep.Main2); Finish(eng);
    }

    /// <summary>903.9b in the middle of paying: the returned creature is a commander and its owner is asked where it goes; the payment goes on after either answer, and Leonardo attacks what it attacked.</summary>
    [MtgTest]
    public static void Test_Sneak_ReturnsACommander()
    {
        foreach (bool command in new[] { true, false })
        {
            var eng = BoardOn(Db(), 41, new int[2], Array.Empty<(int, string)>(), new[] { Leo }, new List<List<string>> { new() { Mid }, new() }); eng.TestMoveObject(eng.State.Command.Single(), Zone.Battlefield); int boss = Id(eng, Mid); Rested(eng); int h = Put(eng, 0, Leo, Zone.Hand); Combat(eng, new[] { boss }); int life = Life(eng, 1);
            Ok(ModesTests.Start(eng, 0, h, -1)); while (eng.Pending is ManaSourcesRequest or ManaPaymentRequest) Ok(eng.SubmitDecision(eng.Pending is ManaSourcesRequest ms ? ManaSourcesBot.Respond(ms, null) : new ManaPaymentResponse(eng.Pending.RequestId, 0, null)));
            Assert.True(eng.Pending is CommanderZoneChoiceRequest && eng.State.Stack.IsEmpty, "asked while paying: " + eng.Pending?.GetType().Name); FuzzTests.ValidateState(eng); Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(eng.Pending!.RequestId, 0, command))); Assert.True(eng.State.Stack.Single().Choices?.Way == Ways.Sneak, "cast"); Resolve(eng);
            Assert.Equal(command ? 1 : 0, eng.State.Command.Count(x => O(eng, x).DefinitionId == Mid), "where it went"); Assert.True(Decl(eng, Id(eng, Leo)) is { DefenderPlayerIndex: 1 }, "attacking"); At(eng, TurnStep.Main2); Assert.Equal(life - 6, Life(eng, 1), "twice"); Finish(eng);
        }
    }
}
