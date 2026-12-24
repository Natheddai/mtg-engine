using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using Ab = MtgEngine.GameEngine.CastFreeAblation;

namespace MtgEngine.Tests;

/// <summary>Casting a spell while something resolves (D100; ruling ENGINE-2026-12-24-cast-while-resolving, its required cases, and the walkthrough's sections 2 to 10). The deck
/// cards are data/shapes/castfree-*.json; "c_" cards are made up (a deck card with another name and cost, or one plain mechanic). Every scenario ends with Done.</summary>
public static partial class CastFreeTests
{
    internal const string You = "{\"of\":\"player\",\"controller\":\"you\"}";
    private const string PT = ",\"power\":2,\"toughness\":2";
    internal static readonly string[] Files = { "castfree-rishkars-expertise", "castfree-buster-sword" };
    internal static string Free(string limit = "\"manaValue\":5,\"compare\":\"<=\"", string filter = "")
        => "{\"node\":\"castFree\",\"from\":\"hand\"," + (limit == "" ? "" : limit + ",") + (filter == "" ? "" : "\"filter\":{\"of\":\"spell\"," + filter + "},") + "\"optional\":true,\"target\":" + You + "}";
    private static string Draw(int n) => "{\"node\":\"draw\",\"count\":" + n + ",\"target\":" + You + "}";
    private static string Gain(int n, string flag = "") => "{\"node\":\"gainLife\",\"amount\":" + n + flag + ",\"target\":" + You + "}";
    private static string List(string targets, params string[] effects) => ",\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + string.Join(",", effects) + "]}";
    private static string Does(params string[] effects) => "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[" + string.Join(",", effects) + "]}";
    private static string When(string trigger, params string[] effects) => "{\"kind\":\"triggered\",\"trigger\":{" + trigger + "},\"effects\":[" + string.Join(",", effects) + "]}";
    private static string Cost(string card, string cost) => card.Replace("\"manaCost\":\"{0}\"", "\"manaCost\":\"" + cost + "\"");
    private static string Hit(int n) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}";
    private static string Moved(string from, string to, string dest) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\"," + (from == "" ? "" : "\"fromZone\":\"" + from + "\",") + "\"toZone\":\"" + to + "\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"whileSourceRemains\"}";
    internal static string Real(string file) => JsonDocument.Parse(Shape(file)).RootElement.GetProperty("cards")[0].GetRawText();
    /// <summary>The deck card under another id and name, free to cast and to equip.</summary>
    private static string Cheap(string file, string id)
    {
        var o = System.Text.Json.Nodes.JsonNode.Parse(Real(file))!;
        o["id"] = id; o["oracleId"] = id; o["name"] = id; o["manaCost"] = "{0}";
        return o.ToJsonString().Replace("\"amount\":\"{2}\"", "\"amount\":\"{0}\"");
    }
    private static string File44(params string[] cards) => File43(cards).Replace("\"0.43\"", "\"0.44\"");
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = PlayFromExileTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase); var bad = new List<string>();
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { if (!d.Supported) bad.Add($"{d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; } }
        foreach (var f in Files.Concat(new[] { "b6a2-big-score", "b6a2-seize-the-spoils", "x-magmaquake", "e9a-flawless-maneuver", "modes-dawns-truce", "modes-return-to-nature", "convoke-obelisk-of-urd" })) Add(Shape(f));
        string onCast = "\"on\":\"castSpell\",\"source\":{\"of\":\"spell\",\"controller\":\"you\"}";
        Add(File44(Cheap(Files[0], "c_expert"), Cheap(Files[1], "c_sword"),
            C("c_scry", "Sorcery", List("none", Draw(1), Free(), "{\"node\":\"scry\",\"count\":1,\"target\":" + You + "}")),
            C("c_flags", "Sorcery", List("none", Free(), Gain(3, ",\"ifYouDid\":true"), Gain(7, ",\"ifYouDidNot\":true"))),
            C("c_full", "Sorcery", List("none", Draw(1), Free(), Gain(7, ",\"ifYouDidNot\":true"))), C("c_only", "Sorcery", List("none", Free())), C("c_any", "Artifact", "", Does(Free(""))), C("c_exact", "Artifact", "", Does(Free("\"manaValue\":5,\"compare\":\"=\""))),
            C("c_adept", "Artifact", "", Does(Free("", "\"anyTypes\":[\"Instant\",\"Sorcery\"]"))), C("c_kin", "Artifact", "", Does(Free("", "\"subtypes\":[\"Dwarf\"],\"colors\":[\"R\"]"))),
            C("c_count", "Artifact", "", Does(Free("\"manaValue\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}},\"compare\":\"<=\""))),
            C("c_zap", "Instant", List("targetAny", Hit(2).Replace("{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}", "{\"of\":\"any\",\"mode\":\"target\"}"), Free())),
            Cost(C("c_five", "Creature", ",\"power\":5,\"toughness\":5"), "{4}{G}"), Cost(C("c_six", "Creature", ",\"power\":6,\"toughness\":6"), "{5}{G}"), Cost(C("c_one", "Creature", PT), "{1}"),
            Cost(C("c_dwarf", "Creature", PT + ",\"colors\":[\"R\"],\"subtypes\":[\"Dwarf\"]"), "{1}{R}"), Cost(C("c_paledwarf", "Creature", PT + ",\"colors\":[\"W\"],\"subtypes\":[\"Dwarf\"]"), "{1}{W}"),
            Cost(C("c_shot", "Instant", List("targetCreature", Hit(1))), "{1}"), Cost(C("c_no", "Instant", ",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"of\":\"spell\",\"mode\":\"target\"}}]}"), "{1}{U}"),
            Cost(C("c_again", "Sorcery", List("none", Draw(1), Free("\"manaValue\":2,\"compare\":\"<=\""))), "{3}"),
            C("c_bear", "Creature", PT), C("c_ogre", "Creature", ",\"power\":4,\"toughness\":4"), C("c_twice", "Creature", ",\"power\":1,\"toughness\":1,\"keywords\":[\"double_strike\"]"), C("c_tramp", "Creature", PT + ",\"keywords\":[\"trample\"]"),
            C("c_casts", "Enchantment", "", When(onCast, Gain(10))),
            C("c_tax", "Enchantment", "").Replace("\"types\"", "\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"increase\",\"amount\":{\"mana\":\"{2}\"},\"affected\":{\"of\":\"spell\"}}],\"types\""),
            C("c_law", "Enchantment", "", "{\"kind\":\"static\",\"static\":\"cantCast\",\"players\":\"eachPlayer\",\"moreThan\":1,\"duration\":\"whileSourceRemains\"}"),
            C("c_void", "Enchantment", "", Moved("", "graveyard", "exile")), C("c_void2", "Enchantment", "", Moved("", "graveyard", "exile")),
            C("c_wall", "Enchantment", "", Moved("hand", "stack", "exile")), C("c_wall2", "Enchantment", "", Moved("hand", "stack", "graveyard")),
            "{\"id\":\"c_adv\",\"oracleId\":\"c_adv\",\"name\":\"c_adv\",\"manaCost\":\"{6}{G}\",\"types\":[\"Creature\"],\"layout\":\"adventure\",\"power\":7,\"toughness\":7,\"abilities\":[],\"adventure\":{\"name\":\"Small Half\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"subtypes\":[\"Adventure\"],\"text\":\"\",\"spell\":{\"targets\":\"none\",\"effects\":[" + Gain(2) + "]}}}"));
        // "Whenever you draw a card" is said only in the first files' form
        Add("{\"schemaVersion\":\"0.5\",\"cards\":[{\"id\":\"c_drawn\",\"oracleId\":\"c_drawn\",\"name\":\"c_drawn\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"abilities\":["
            + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"draw\",\"scope\":\"you\"},\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":1}]}]}]}");
        if (bad.Count > 0) throw new Exception("setup: " + string.Join("; ", bad));
        return _db = new CardDatabase(all.Values);
    }

    // ---------------------------------------------------------------- driving
    private static string[] S(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    private static void Ok(SubmitResult r) => LeaveForced.Ok(r);
    /// <summary>Player 0's main phase (turn 3 or later): these permanents and hand cards, and <paramref name="top"/> on top of player 0's library.</summary>
    internal static GameEngine Game(string mine, string hand, string theirs = "", string top = "", int players = 2, CardDatabase? db = null)
    {
        var parts = Enumerable.Range(0, players).Select(p => p == 0 ? S(mine).Concat(S(top)).Concat(S(hand)) : p == 1 ? S(theirs) : Array.Empty<string>());
        var eng = TestHelpers.NewGame(parts.Select(x => TestHelpers.Deck(x.GroupBy(y => y).Select(g => (g.Key, g.Count())).Prepend(("plains", 40)).ToArray())).ToList(), 11, db ?? Db());
        TestHelpers.KeepAllMulligans(eng);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        foreach (var (p, ids) in new[] { (0, S(mine)), (1, S(theirs)) })
            foreach (var id in ids) { eng.TestMoveObject(Find(eng, p, id), Zone.Battlefield); Settle(eng); }
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > 2); // the creatures can attack and tap (302.6)
        foreach (var id in S(hand).Concat(S(top)).ToHashSet()) foreach (int h in eng.State.Players[0].Hand.Where(x => O(eng, x).DefinitionId == id).ToArray()) eng.TestMoveObject(h, Zone.Library);
        foreach (int h in eng.State.Players[0].Hand.ToArray()) eng.TestMoveObject(h, Zone.Library); // only the named cards in hand
        PlayFromExileTests.Top(eng, S(top));
        foreach (var id in S(hand)) eng.TestMoveObject(eng.State.Players[0].Library.Last(x => O(eng, x).DefinitionId == id), Zone.Hand);
        return eng;
    }
    private static int Find(GameEngine eng, int p, string id) => eng.State.Objects.Values.First(o => o.OwnerIndex == p && o.DefinitionId == id && o.Zone is Zone.Library or Zone.Hand && o.OwnerIndex == p && o.DefinitionId == id).Id;
    private static bool In(GameEngine eng, Zone z, string id) => eng.State.Objects.Values.Any(o => o.Zone == z && o.DefinitionId == id);
    private static int Life(GameEngine eng, int p = 0) => eng.State.Players[p].Life;
    private static void Mana(GameEngine eng, ManaColor c, int n) => eng.TestFact(new ManaAddedEvent(0, 0, c, n));
    /// <summary>Passes until the free cast is asked.</summary>
    internal static FreeCastRequest Ask(GameEngine eng)
    {
        for (int i = 0; i < 60; i++)
            switch (eng.Pending)
            {
                case FreeCastRequest f: FuzzTests.ValidateState(eng); return f;
                case PriorityActionRequest p when !eng.State.Stack.IsEmpty: Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); break;
                case TriggerOrderRequest: TestHelpers.AutoHandleNonPriority(eng); break;
                default: throw new Exception("no free cast asked, but " + eng.Pending?.GetType().Name);
            }
        throw new Exception("no free cast asked");
    }
    /// <summary>Everybody passes until the stack is empty or something else is asked.</summary>
    private static void PassAll(GameEngine eng) { while (eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); }
    private static FreeCastRequest Asked(GameEngine eng, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => eng.Pending as FreeCastRequest ?? throw new Exception($"line {line}: no free cast asked but {eng.Pending?.GetType().Name} in {eng.State.Step}, turn {eng.State.TurnNumber}, life {Life(eng, 1)}");
    private static FreeCastRequest CastAndAsk(GameEngine eng, string id, int? target = null) { Cast(eng, id, target); return Ask(eng); }
    private static FreeCastRequest UseAndAsk(GameEngine eng, string id) { Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, id), 0)); return Ask(eng); }
    private static string Offers(FreeCastRequest f) => string.Join(" ", f.Options.Select(o => $"{o.DefinitionId}:{o.ManaValue}").OrderBy(x => x, StringComparer.Ordinal));
    /// <summary>Choose this one; the first question of its cast is pending.</summary>
    internal static void Pick(GameEngine eng, string def)
    {
        var f = (FreeCastRequest)eng.Pending!; int i = f.Options.ToList().FindIndex(o => o.DefinitionId == def);
        Assert.True(i >= 0, $"{def} is offered, not only {Offers(f)}"); Ok(eng.SubmitDecision(new FreeCastResponse(f.RequestId, f.PlayerIndex, i))); FuzzTests.ValidateState(eng);
    }
    internal static void None(GameEngine eng, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) { var f = Asked(eng, line); Ok(eng.SubmitDecision(new FreeCastResponse(f.RequestId, f.PlayerIndex, null))); }
    internal static void Cancel(GameEngine eng) { Assert.True(eng.Pending!.Cancelable, "cancelable: " + eng.Pending.GetType().Name); Ok(eng.SubmitDecision(new CancelResponse(eng.Pending.RequestId, eng.Pending.PlayerIndex))); FuzzTests.ValidateState(eng); }
    /// <summary>One question of a cast, answered in the plainest way; false at anything else.</summary>
    internal static bool Step(GameEngine eng, int? target = null)
    {
        if (!eng.StagedCastIsFree) return false;
        Ok(eng.Pending switch
        {
            TargetSelectionRequest t => eng.SubmitDecision(new TargetSelectionResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create((t.Options.FirstOrDefault(o => o.Id == target) ?? t.Options[0]) is var o ? new Target(o.Type, o.Id) : throw new Exception()))),
            ChooseModesRequest m => eng.SubmitDecision(new ChooseModesResponse(m.RequestId, m.PlayerIndex, m.Options.Where(o => o.Legal).Take(m.Least).Select(o => o.Index).ToImmutableArray())),
            GiftRequest g => eng.SubmitDecision(new GiftResponse(g.RequestId, g.PlayerIndex, null)),
            AbilityCostChoiceRequest a => eng.SubmitDecision(new AbilityCostChoiceResponse(a.RequestId, a.PlayerIndex, 0)),
            ManaSourcesRequest s => eng.SubmitDecision(ManaSourcesBot.Respond(s, null)),
            ManaPaymentRequest p => eng.SubmitDecision(new ManaPaymentResponse(p.RequestId, p.PlayerIndex, null)),
            _ => throw new Exception("an unexpected question of a cast: " + eng.Pending?.GetType().Name),
        });
        FuzzTests.ValidateState(eng);
        return true;
    }
    internal static void CastIt(GameEngine eng, string def, int? target = null) { Pick(eng, def); while (Step(eng, target)) { } }
    /// <summary>For the random games: none one time in four, otherwise any option.</summary>
    internal static FreeCastResponse AnyFree(FreeCastRequest f, Random rng) => new(f.RequestId, f.PlayerIndex, rng.Next(4) == 0 ? null : rng.Next(f.Options.Length));
    private static string Stack(GameEngine eng) => string.Join(" ", eng.State.Stack.Select(s => s.Kind == StackItemKind.Spell ? s.DefinitionId : "(" + s.DefinitionId + ")"));
    private static int Casts(GameEngine eng, string id) => eng.Log.OfType<SpellCastEvent>().Count(e => e.DefinitionId == id);
    private static void Ablate(string why, Ab a, Action test)
    {
        test();
        GameEngine.TestCastFreeAblation = a; bool threw = false;
        try { test(); } catch (Exception) { threw = true; } finally { GameEngine.TestCastFreeAblation = Ab.None; }
        Assert.True(threw, "ablation: " + why);
    }
    private static void Order(GameEngine eng, bool reverse) { var ro = (ReplacementOrderRequest)eng.Pending!; Ok(eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, reverse ? ro.CandidateReplacementIds.Reverse().ToImmutableArray() : ro.CandidateReplacementIds))); }
    private static void Attack(GameEngine eng, int attacker, int? blockedBy = null)
    {
        for (int i = 0; i < 60; i++)
            switch (eng.Pending)
            {
                case FreeCastRequest: return;
                case DeclareAttackersRequest d: Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, ImmutableArray.Create(new AttackAssignment(attacker, 1))))); break;
                case DeclareBlockersRequest b: Ok(eng.SubmitDecision(new DeclareBlockersResponse(b.RequestId, b.PlayerIndex, blockedBy is int x ? ImmutableArray.Create(new BlockAssignment(x, attacker)) : ImmutableArray<BlockAssignment>.Empty))); break;
                case PriorityActionRequest p when eng.State.Step == TurnStep.Main2: return;
                case PriorityActionRequest p: Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); break;
                default: TestHelpers.AutoHandleNonPriority(eng); TestHelpers.AutoHandleCombat(eng); break;
            }
    }
    /// <summary>Attacks, unblocked, until the damage trigger is on the stack.</summary>
    private static void AttackToTrigger(GameEngine eng, int attacker)
    {
        for (int i = 0; i < 60 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.Any(s => s.Kind != StackItemKind.Spell)); i++)
            if (eng.Pending is DeclareAttackersRequest d) Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, ImmutableArray.Create(new AttackAssignment(attacker, 1)))));
            else if (eng.Pending is PriorityActionRequest p) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleCombat(eng);
    }
    private static GameEngine Armed(string creature, string hand, string top, string theirs = "", string also = "")
    {
        var eng = Game("c_sword " + creature + " " + also, hand, theirs, top); int sword = On(eng, "c_sword");
        Ok(ActivatedAbilityTests.Act(eng, 0, sword, 0));
        for (int i = 0; i < 20 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty); i++) if (eng.Pending is AbilityTargetsRequest t) Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, On(eng, creature)))))); else Settle(eng);
        Assert.Equal<int?>(On(eng, creature), HostId(eng, "c_sword"), "equipped"); return eng;
    }

    // ---------------------------------------------------------------- row 1, and the order of events
    /// <summary>Rishkar's Expertise (608.2g, 117.3b, 603.3; Wizards 2017-02-09): the cards drawn can be cast; a sorcery or creature although it isn't that time; mana value 5, not 6; the first
    /// card finishes under the new spell with no priority in between; the triggers of the draw and of the cast wait and go on the stack together above it.</summary>
    [MtgTest]
    public static void Test_CastFree_Expertise_InOrder()
    {
        void Play()
        {
            var eng = Game("c_ogre c_drawn c_casts", "c_expert", top: "c_five c_six plains c_shot"); int log = eng.Log.Count, life = Life(eng);
            var f = CastAndAsk(eng, "c_expert"); Settle0(eng);
            Assert.Equal("c_five:5 c_shot:1", Offers(f), "four cards drawn; no land, nothing above 5"); Assert.Equal(4, eng.State.Players[0].Hand.Length, "drawn");
            Assert.True(f.PlayerIndex == 0 && !f.Cancelable && eng.ViewFor(1).Seats[0].HandSize == 4 && eng.Seat(1).Pending() == null, "asked of the caster only: hand cards");
            Pick(eng, "c_five"); Assert.True(eng.Pending is ManaPaymentRequest { Cost.IsZero: true }, "free"); while (Step(eng)) { }
            if (eng.Pending is TriggerOrderRequest) TestHelpers.AutoHandleNonPriority(eng);
            Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "the active player has priority");
            Assert.Equal("c_five (c_casts) (c_drawn) (c_drawn) (c_drawn) (c_drawn)", string.Join(" ", new[] { Stack(eng).Split(' ')[0] }.Concat(Stack(eng).Split(' ').Skip(1).OrderBy(x => x, StringComparer.Ordinal))), "above the free spell, the draw's and the cast's triggers together");
            Assert.True(In(eng, Zone.Graveyard, "c_expert"), "the Expertise has finished");
            int cast = eng.Log.ToList().FindIndex(e => e is SpellCastEvent { DefinitionId: "c_five" }), done = eng.Log.ToList().FindIndex(cast, e => e is ObjectMovedZoneEvent { NewObject: { Zone: Zone.Graveyard, DefinitionId: "c_expert" } });
            Assert.True(cast > log && done > cast && !eng.Log.Skip(cast).Take(done - cast).Any(e => e is PriorityResetEvent or TriggerPlacedEvent), "cast, then the rest of the Expertise, no priority and no trigger between them");
            Assert.Equal(2, eng.State.Players[0].SpellsCastThisTurn, "it was cast"); Settle(eng); Assert.True(On(eng, "c_five") >= 0 && Life(eng) == life + 4 + 10 + 10, $"all resolved ({life} to {Life(eng)})"); Done(eng);
        }
        Play();
        foreach (var (a, why) in new[] { (Ab.PriorityAfter, "priority given after the cast"), (Ab.TimingChecked, "the card's timing checked"), (Ab.LimitOne, "limit read as 1") }) Ablate(why, a, Play);
    }
    /// <summary>What the first cast's own trigger does is over before the Expertise resolves (test bookkeeping only: nothing is pending but the question).</summary>
    private static void Settle0(GameEngine eng) => Assert.True(eng.Pending is FreeCastRequest && eng.State.QueuedTriggers.Length > 0, "the draw's triggers wait (603.3)");

    /// <summary>Only as it resolves: declined, it is gone (Wizards 2017-02-09). No creature: nothing drawn, the cast still offered. Nothing castable: no question (608.2d).</summary>
    [MtgTest]
    public static void Test_CastFree_DeclinedOrNothing()
    {
        var eng = Game("", "c_expert c_five"); CastAndAsk(eng, "c_expert"); Assert.Equal(1, eng.State.Players[0].Hand.Length, "nothing drawn"); None(eng);
        Assert.True(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && In(eng, Zone.Hand, "c_five") && In(eng, Zone.Graveyard, "c_expert"), "declined"); Done(eng);
        eng = Game("", "c_expert c_six"); Cast(eng, "c_expert"); int log = eng.Log.Count; Settle(eng); Assert.False(eng.Log.Skip(log).Any(e => e is DecisionLoggedEvent { Request: FreeCastRequest }), "nothing to cast, nothing asked"); Done(eng);
        foreach (var (cast, life) in new[] { (true, 23), (false, 27) }) { eng = Game("", "c_flags c_five"); CastAndAsk(eng, "c_flags"); if (cast) CastIt(eng, "c_five"); else None(eng); Assert.Equal(life, Life(eng), "\"if you do\", \"if you don't\" (608.2c)"); Settle(eng); Done(eng); }
        eng = Game("", "c_flags c_six"); Cast(eng, "c_flags"); Settle(eng); Assert.Equal(27, Life(eng), "nothing to cast: not done"); Done(eng);
    }

    /// <summary>Another player's turn, with an activated ability (Omnispell Adept 2018-10-05): any card type; the filter, "equal to", and a limit counted on the battlefield.</summary>
    [MtgTest]
    public static void Test_CastFree_AnotherTurn_FilterAndLimits()
    {
        var eng = Game("c_any", "c_six"); LeaveForced.Until(eng, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        UseAndAsk(eng, "c_any"); CastIt(eng, "c_six"); Assert.Equal("c_six", Stack(eng), "a creature on another player's turn, with no limit"); Settle(eng); Done(eng);
        foreach (var (with, offers) in new[] { ("c_adept", "c_shot:1"), ("c_kin", "c_dwarf:2"), ("c_exact", "c_five:5"), ("c_count", "c_shot:1 c_one:1") })
        { eng = Game(with + " c_bear", "c_five c_six c_shot c_one c_dwarf c_paledwarf plains"); Assert.Equal(string.Join(" ", offers.Split(' ').OrderBy(x => x, StringComparer.Ordinal)), Offers(UseAndAsk(eng, with)), with); None(eng); Settle(eng); Done(eng); }
    }

    /// <summary>101.2, 601.3: Rule of Law with the Expertise as the first spell of the turn, and Silence: nothing is offered; the draw stands.</summary>
    [MtgTest]
    public static void Test_CastFree_Prohibited()
    {
        void Play(bool law)
        {
            var eng = Game("c_ogre" + (law ? " c_law" : ""), "c_expert c_five"); Cast(eng, "c_expert"); if (!law) eng.TestFact(new CastProhibitedEvent(0, 0, 0));
            Settle(eng); Assert.True(eng.State.Players[0].Hand.Length == 5 && eng.State.Stack.IsEmpty && Casts(eng, "c_five") == 0 && !eng.Log.Any(e => e is DecisionLoggedEvent { Request: FreeCastRequest }), "four drawn, nothing asked"); Done(eng);
        }
        Ablate("a prohibition ignored", Ab.ProhibitionIgnored, () => Play(true)); Play(false);
    }

    /// <summary>118.9a, d, 107.3b, 202.3e, 702.174a: additional costs are paid (Big Score, Seize the Spoils), X is 0 without a question (Magmaquake: mana value 2), no second alternative cost is
    /// asked (Flawless Maneuver), gift and modes are.</summary>
    [MtgTest]
    public static void Test_CastFree_CostsAndChoices()
    {
        foreach (var id in new[] { "big_score", "seize_the_spoils" })
        {
            var e0 = Game("", $"c_only {id}"); Cast(e0, "c_only"); Settle(e0); Assert.True(In(e0, Zone.Hand, id) && !e0.Log.Any(e => e is DecisionLoggedEvent { Request: FreeCastRequest }), "no other card to discard: not offered"); Done(e0);
            e0 = Game("", $"c_only {id} plains c_six"); CastAndAsk(e0, "c_only"); Pick(e0, id); Assert.True(e0.Pending is AbilityCostChoiceRequest { Options.Length: 2 }, "which card is discarded"); while (Step(e0)) { }
            Assert.True(Stack(e0) == id && e0.State.Players[0].Hand.Length == 1 && e0.Log.Any(e => e is ObjectMovedZoneEvent { Reason: "discarded (cost)" }), "paid"); Settle(e0); Assert.Equal(3, e0.State.Players[0].Hand.Length, "drew two"); Done(e0);
        }
        var eng = Game("c_bear", "c_only magmaquake"); Assert.Equal("magmaquake:2", Offers(CastAndAsk(eng, "c_only")), "X is 0"); Pick(eng, "magmaquake"); Assert.True(eng.Pending is ManaPaymentRequest, "no question about X"); while (Step(eng)) { }
        Assert.Equal<int?>(0, eng.State.Stack[^1].Choices!.X, "X is 0 on the stack"); Settle(eng); Assert.True(On(eng, "c_bear") >= 0, "no damage"); Done(eng);
        eng = Game("c_bear", "c_only flawless_maneuver"); CastAndAsk(eng, "c_only"); Pick(eng, "flawless_maneuver"); Assert.True(eng.Pending is ManaPaymentRequest { Cost.IsZero: true }, "no other way to pay is asked"); while (Step(eng)) { } Settle(eng); Done(eng);
        eng = Game("c_bear", "c_only dawns_truce"); CastAndAsk(eng, "c_only"); Pick(eng, "dawns_truce"); var g = (GiftRequest)eng.Pending!; Ok(eng.SubmitDecision(new GiftResponse(g.RequestId, 0, 1))); while (Step(eng)) { } int h = eng.State.Players[1].Hand.Length; Settle(eng); Assert.Equal(h + 1, eng.State.Players[1].Hand.Length, "the gift"); Done(eng);
        eng = Game("c_law", "c_any return_to_nature"); eng = Game("c_any c_law", "return_to_nature"); UseAndAsk(eng, "c_any"); Pick(eng, "return_to_nature"); Assert.True(eng.Pending is ChooseModesRequest, "its mode"); int law = On(eng, "c_law");
        while (Step(eng, law)) { } Settle(eng); Done(eng);
        eng = Game("c_any", "c_shot return_to_nature a_plain"); Assert.Equal("return_to_nature:2", Offers(UseAndAsk(eng, "c_any")), "nothing to target, nothing to enchant: only the one with a legal mode (601.2c)"); None(eng); Done(eng);
        eng = Game("c_any c_bear", "a_plain"); UseAndAsk(eng, "c_any"); CastIt(eng, "a_plain", On(eng, "c_bear")); Settle(eng); Assert.Equal<int?>(On(eng, "c_bear"), HostId(eng, "a_plain"), "an Aura cast free is attached (303.4a)"); Done(eng);
    }

    /// <summary>118.9d, 605.3a, 702.51a: an increase is paid, with mana abilities or convoke; not payable, not offered. An offer never counts an increase in the mana value (202.3).</summary>
    [MtgTest]
    public static void Test_CastFree_IncreasePaid()
    {
        void Play()
        {
            var eng = Game("c_tax c_any", "c_five"); Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "c_any"), 0)); PassAll(eng); Assert.True(eng.Pending is PriorityActionRequest && In(eng, Zone.Hand, "c_five"), "{2} can't be paid: nothing to offer"); Done(eng);
        }
        Ablate("increases skipped", Ab.IncreasesSkipped, Play);
        var e = Game("c_tax c_any plains plains", "c_five"); Assert.Equal("c_five:5", Offers(UseAndAsk(e, "c_any")), "its printed mana value"); Pick(e, "c_five"); Assert.True(e.Pending is ManaSourcesRequest, "the lands are asked for (605.3a)"); while (Step(e)) { }
        Assert.True(e.State.Battlefield.Count(x => O(e, x).DefinitionId == "plains" && O(e, x).Tapped) == 2 && Stack(e) == "c_five", "paid with two lands"); Settle(e); Done(e);
        e = Game("c_tax c_any c_bear c_ogre", "obelisk_of_urd"); UseAndAsk(e, "c_any"); Pick(e, "obelisk_of_urd"); var ms = (ManaSourcesRequest)e.Pending!;
        Ok(e.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ImmutableArray<int>.Empty) { Convoke = Enumerable.Range(0, ms.Convoke!.Value.Length).ToImmutableArray() })); while (Step(e)) { }
        Assert.True(Stack(e) == "obelisk_of_urd" && O(e, On(e, "c_bear")).Tapped && O(e, On(e, "c_ogre")).Tapped, "convoke pays the increase"); Settle(e); TestHelpers.AutoHandleNonPriority(e); Settle(e); Done(e);
    }

    /// <summary>716.3a (Wizards 2026-06-29 on Gandalf, Party Guest): either half, each judged by its own type and mana value; the Adventure goes to exile as always.</summary>
    [MtgTest]
    public static void Test_CastFree_Adventure()
    {
        var eng = Game("", "c_expert c_adv"); var f = CastAndAsk(eng, "c_expert"); Assert.True(f.Options.Length == 1 && f.Options[0].ManaValue == 1 && eng.Cards.Get(f.Options[0].DefinitionId).Name == "Small Half", "only the half that fits (limit 5 between 1 and 7)");
        CastIt(eng, f.Options[0].DefinitionId); Settle(eng); Assert.True(Life(eng) == 22 && eng.State.Exile.Any(x => O(eng, x).DefinitionId == "c_adv") && eng.State.PlayPermissions?.Count == 1, "resolved, on an adventure"); Done(eng);
        eng = Game("c_any", "c_adv"); f = UseAndAsk(eng, "c_any"); Assert.Equal(2, f.Options.Length, "both halves"); CastIt(eng, "c_adv"); Settle(eng); Assert.True(On(eng, "c_adv") >= 0, "the creature"); Done(eng);
    }

    /// <summary>The Expertise is on the stack during the cast: a free counterspell may target it, and then has an illegal target (608.2b). A copy of it gives its controller a cast
    /// too (707.10). A creature with lethal damage is still there (704.3; Electrodominance 2024-04-12).</summary>
    [MtgTest]
    public static void Test_CastFree_WhatIsThereDuringTheCast()
    {
        var eng = Game("", "c_expert c_no"); CastAndAsk(eng, "c_expert"); int ex = eng.State.Stack[0].StackId; Pick(eng, "c_no"); Assert.True(eng.Pending is TargetSelectionRequest t && t.Options.Single().Id == ex, "it may target the Expertise"); while (Step(eng)) { }
        int log = eng.Log.Count; Settle(eng); Assert.True(eng.Log.Skip(log).OfType<SpellResolvedEvent>().Single().Outcome == SpellOutcome.Fizzle, "no target left"); Done(eng);
        eng = Game("", "c_expert a_copyspell c_five c_one"); Cast(eng, "c_expert"); Cast(eng, "a_copyspell", eng.State.Stack[^1].StackId);
        Ask(eng); CastIt(eng, "c_five"); Assert.Equal("c_expert c_five", Stack(eng), "the copy is done; the original waits"); Ask(eng); CastIt(eng, "c_one"); Settle(eng); Assert.True(On(eng, "c_five") >= 0 && On(eng, "c_one") >= 0, "a cast each"); Done(eng);
        eng = Game("c_bear", "c_zap c_shot"); int bear = On(eng, "c_bear"); CastAndAsk(eng, "c_zap", bear); Assert.Equal(2, O(eng, bear).Damage, "lethal damage, still there"); CastIt(eng, "c_shot", bear);
        Assert.True(!eng.State.Objects.ContainsKey(bear) && Stack(eng) == "c_shot", "then it dies, before anyone acts"); Settle(eng); Done(eng);
    }

    /// <summary>An empty library: the draw fails, the free cast happens, then the player loses (704.3, 704.5b).</summary>
    [MtgTest]
    public static void Test_CastFree_EmptyLibrary()
    {
        var eng = Game("c_ogre", "c_expert c_five", players: 3); foreach (int x in eng.State.Players[0].Library.ToArray()) eng.TestMoveObject(x, Zone.Exile);
        CastAndAsk(eng, "c_expert"); Assert.True(eng.State.Players[0].IsAlive, "not yet"); CastIt(eng, "c_five");
        Assert.True(Casts(eng, "c_five") == 1 && !eng.State.Players[0].IsAlive && eng.State.Stack.IsEmpty, "cast, then lost"); Done(eng);
    }

    // ---------------------------------------------------------------- row 2: Buster Sword
    /// <summary>"That damage" (608.2h, 603.2; Wizards 2025-06-06): what was dealt to that player: a card of exactly that mana value, none above; a trampler's without the blocker's part;
    /// the drawn card counts; fixed by the event though the Sword is gone (113.7a); double strike: each time its own number. Nothing dealt, nothing happens (120.8).</summary>
    [MtgTest]
    public static void Test_CastFree_BusterSword()
    {
        var eng = Armed("c_bear", "c_six c_one", "c_five"); Attack(eng, On(eng, "c_bear"));
        Assert.Equal("c_five:5 c_one:1", Offers(Asked(eng)), "5 damage, the card just drawn among them"); Assert.Equal(15, Life(eng, 1), "5 damage");
        CastIt(eng, "c_five"); Assert.True(Stack(eng) == "c_five" && TurnStructure.IsMainPhase(eng.State.Step) == false, "in the combat damage step"); Settle(eng); Assert.True(On(eng, "c_five") >= 0, "resolved in combat"); Done(eng);
        eng = Armed("c_bear", "c_five", "plains"); Attack(eng, On(eng, "c_bear")); None(eng); Settle(eng); Assert.True(In(eng, Zone.Hand, "c_five"), "declined"); Done(eng);
        // the trampler: 5 power, a 2/2 in the way: 3 to the player
        eng = Armed("c_tramp", "c_five c_again c_one", "plains", "c_bear"); Attack(eng, On(eng, "c_tramp"), On(eng, "c_bear")); Assert.Equal(17, Life(eng, 1), "3 tramples over"); Assert.Equal("c_again:3 c_one:1", Offers(Asked(eng)), "3, not 5"); None(eng); Settle(eng); Done(eng);
        // blocked: no damage to a player, no trigger
        eng = Armed("c_bear", "c_five", "plains", "c_ogre"); int log = eng.Log.Count; Attack(eng, On(eng, "c_bear"), On(eng, "c_ogre")); Assert.False(eng.Log.Skip(log).Any(e => e is CardDrawnEvent), "no trigger"); Done(eng);
        // the Sword and its bearer leave before the trigger resolves
        eng = Armed("c_bear", "c_five c_six", "plains"); int bear = On(eng, "c_bear"), sword = On(eng, "c_sword");
        AttackToTrigger(eng, bear); eng.TestMoveObject(sword, Zone.Graveyard); eng.TestMoveObject(bear, Zone.Graveyard); Assert.Equal("c_five:5", Offers(Ask(eng)), "still 5"); None(eng); Settle(eng); Done(eng);
        // double strike: 4 and 4, and the first cast doesn't use up the second
        eng = Armed("c_twice", "c_five c_again c_one", "plains plains"); Attack(eng, On(eng, "c_twice")); Assert.Equal("c_again:3 c_one:1", Offers(Asked(eng)), "4 the first time"); CastIt(eng, "c_one"); Settle(eng);
        Attack(eng, On(eng, "c_twice")); Assert.Equal("c_again:3", Offers(Asked(eng)), "4 again"); Assert.Equal(12, Life(eng, 1), "twice"); None(eng); Settle(eng); Done(eng);
        Ablate("the limit read as 1", Ab.LimitOne, () => { var e = Armed("c_bear", "c_five", "plains"); Attack(e, On(e, "c_bear")); Assert.Equal("c_five:5", Offers(Asked(e)), "exactly 5"); });
    }
}
