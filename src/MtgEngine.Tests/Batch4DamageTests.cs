using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 damage (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §1, review 3e69875): Torbran's addDamage and
/// Opal-Eye's redirect in the amount stage (120.4b, 616.1 with re-check and re-ask), Worship's lifeFloor in the result stage
/// (120.4c), Opal-Eye's chooseSource (609.7a) and its 615.7 shield. Damage comes from a "{T}: N damage to any target" pinger, so
/// either seat can deal it to a player or a permanent. Every scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4DamageTests
{
    internal const string V = "0.28";
    private const string TgtAny = "{\"mode\":\"target\",\"of\":\"any\"}";
    private const string Self = "{\"self\":true}";
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Creature(string id, string cost, int p, int t, string abilities, string kw = "")
        => Card(id, cost, "\"Creature\"", "\"power\":" + p + ",\"toughness\":" + t + "," + kw + "\"abilities\":[" + abilities + "]");

    internal static readonly string TorbranAbility = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"each\","
        + "\"source\":{\"controller\":\"you\",\"colors\":[\"R\"],\"of\":\"any\"}},\"instead\":{\"node\":\"addDamage\",\"amount\":2,\"target\":\"eachOpponent\"},\"duration\":\"indefinite\"}";
    internal static readonly string WorshipAbility = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"},"
        + "\"instead\":{\"node\":\"lifeFloor\",\"amount\":1,\"target\":\"you\"},\"duration\":\"asLongAs\","
        + "\"while\":{\"condition\":\"controls\",\"selector\":{\"types\":[\"Creature\"],\"of\":\"permanent\"}}}";
    internal static readonly string Torbran = Creature("b4_torbran", "{1}{R}{R}{R}", 6, 4, TorbranAbility);
    internal static readonly string Worship = Card("b4_worship", "{3}{W}", "\"Enchantment\"", "\"abilities\":[" + WorshipAbility + "]");
    internal static readonly string OpalRedirect = BCards.Act(BCards.Tap, "{\"node\":\"chooseSource\",\"target\":" + Self + "}");
    internal static readonly string OpalShield = BCards.Act(BCards.Mana("{1}{W}"), "{\"node\":\"preventDamage\",\"amount\":1,\"target\":" + Self + "}");
    internal static readonly string OpalEye = Creature("b4_opaleye", "{1}{W}{W}", 1, 4, OpalRedirect + "," + OpalShield);
    /// <summary>A test twin of Opal-Eye whose shield costs {0}, for the opponent's seat (it has one land untapped on my turn).</summary>
    internal static readonly string OpalFree = Creature("b4_opalfree", "{1}{W}{W}", 1, 4, OpalRedirect + ","
        + BCards.Act(BCards.Mana("{0}"), "{\"node\":\"preventDamage\",\"amount\":1,\"target\":" + Self + "}"));
    /// <summary>"{T}: this deals 2 damage to any target." Red, and a white twin (not Torbran's).</summary>
    internal static readonly string RedPinger = Creature("b4_redping", "{R}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(2, TgtAny)));
    internal static readonly string WhitePinger = Creature("b4_whiteping", "{W}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(2, TgtAny)));
    internal static readonly string Wall = Creature("b4_wall", "{1}", 0, 6, "");
    internal static readonly string RedPinger1 = Creature("b4_redping1", "{R}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(1, TgtAny)));
    private static string Kw(string k, string more = "") => "{\"kind\":\"keyword\",\"keyword\":\"" + k + "\"" + more + "}";
    internal static readonly string RedBear = Creature("b4_redbear", "{R}", 2, 2, "");
    internal static readonly string RedTrampler = Creature("b4_redtrample", "{3}{R}{R}", 5, 5, "", "\"keywords\":[\"Trample\"],");
    internal static readonly string GrayTrampler = Creature("b4_graytrample", "{5}", 5, 5, "", "\"keywords\":[\"Trample\"],");
    internal static readonly string ProRedWall = Creature("b4_prowall", "{1}", 0, 4, Kw("protection", ",\"from\":{\"colors\":[\"R\"]}"));
    /// <summary>A 0/6 with a static "if damage would be dealt to it, prevent 1 of that damage" (615.10).</summary>
    internal static readonly string WardWall = Creature("b4_wardwall", "{1}", 0, 6, "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},"
        + "\"instead\":{\"node\":\"preventDamage\",\"amount\":1,\"target\":\"self\"},\"duration\":\"indefinite\"}");
    internal static readonly string Bear = Creature("b4_bear", "{2}", 2, 2, "");
    internal static readonly string Chump = Creature("b4_chump", "{1}", 1, 1, "");
    internal static readonly string LifelinkPinger = Creature("b4_linkping", "{W}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(3, TgtAny)), "\"keywords\":[\"Lifelink\"],");
    internal static readonly string Drainer = Creature("b4_drain", "{B}", 1, 1, BCards.Act(BCards.Tap, BCards.Lose(2, "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}")));
    internal static readonly string DragonbornAbility = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dealsDamage\",\"source\":{\"controller\":\"you\",\"of\":\"any\"},"
        + "\"recipient\":{\"of\":\"player\"},\"amountAtLeast\":5},\"effects\":[" + BCards.Draw(1) + "]}";
    internal static readonly string Dragonborn = Creature("b4_dragonborn", "{3}{R}", 4, 4, DragonbornAbility);
    internal static readonly string Pinger5 = Creature("b4_ping5", "{1}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(5, TgtAny)));
    internal static readonly string RedPinger3 = Creature("b4_redping3", "{R}", 1, 1, BCards.Act(BCards.Tap, BCards.Dmg(3, TgtAny)));
    /// <summary>An instant: 5 damage to each opponent (a spell source, not a permanent).</summary>
    internal static readonly string Blast = Card("b4_blast", "{0}", "\"Instant\"", "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"amount\":5,"
        + "\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}}]}");
    internal static readonly string[] All = { Torbran, Worship, OpalEye, OpalFree, RedPinger, WhitePinger, Wall, RedPinger1, RedBear, RedTrampler, GrayTrampler,
        ProRedWall, WardWall, Bear, Chump, LifelinkPinger, Drainer, Dragonborn, Pinger5, RedPinger3, Blast };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, params (int P, string[] Perms)[] boards)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, Array.Empty<(int, string)>());
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);
    private static IEnumerable<int> All2(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);
    private static List<DamageDealtEvent> Hits(GameEngine eng, int from) => eng.Log.Skip(from).OfType<DamageDealtEvent>().ToList();
    private static int Marked(GameEngine eng, int obj) => eng.State.Objects[obj].Damage;
    internal static void Done(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay from the log equals the live state");
    }
    /// <summary>Seat p pings `target` (a player index or an object id) with the pinger `ping`, answering any replacement order with
    /// `order` (ids in the order to apply; null = the proposed order) and resolving the stack.</summary>
    private static void Ping(GameEngine eng, int p, int ping, int target, Func<ReplacementOrderRequest, ImmutableArray<int>>? order = null)
    {
        var r = ActivatedAbilityTests.Act(eng, p, ping, 0, target);
        Assert.True(r.Ok, "ping activates: " + r.Rejection);
        Resolve(eng, order);
    }
    private static void Resolve(GameEngine eng, Func<ReplacementOrderRequest, ImmutableArray<int>>? order = null)
    {
        var keep = TestHelpers.ReplacementOrderPicker;
        TestHelpers.ReplacementOrderPicker = order ?? keep;
        try { TestHelpers.ResolveAll(eng); }
        finally { TestHelpers.ReplacementOrderPicker = keep; }
    }
    /// <summary>Order the candidate ids so that `firstId` comes first (the rest as proposed).</summary>
    private static Func<ReplacementOrderRequest, ImmutableArray<int>> First(Func<ReplacementOrderRequest, int> firstId)
        => rq => { int f = firstId(rq); return rq.CandidateReplacementIds.OrderBy(i => i == f ? 0 : 1).ToImmutableArray(); };
    private static int EntryFrom(GameEngine eng, int src, string node)
        => eng.State.ReplacementEffects.First(e => e.SourceObjectId == src && e.InsteadNode == node).Id;
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    private static void Ablated(ReplacementEngine.DamageAblation a, Action body)
    {
        ReplacementEngine.TestDamageAblation = a;
        try { body(); } finally { ReplacementEngine.TestDamageAblation = 0; }
    }
    /// <summary>Seat `atk` attacks seat `def` with `attacker`; `blocker` (if any) blocks it; combat is finished under `order`.</summary>
    private static void Combat(GameEngine eng, int atk, int def, int attacker, int? blocker, Func<ReplacementOrderRequest, ImmutableArray<int>>? order = null)
    {
        var keep = TestHelpers.ReplacementOrderPicker;
        TestHelpers.ReplacementOrderPicker = order ?? keep;
        try
        {
            var dar = TestHelpers.PassToDeclare(eng, atk);
            LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, atk, ImmutableArray.Create(new AttackAssignment(attacker, def)))));
            TestHelpers.FinishCombat(eng, _ => blocker is int b ? ImmutableArray.Create(new BlockAssignment(b, attacker)) : ImmutableArray<BlockAssignment>.Empty);
            TestHelpers.ResolveAll(eng);
        }
        finally { TestHelpers.ReplacementOrderPicker = keep; }
    }
    /// <summary>Seat p activates Opal-Eye's {T} redirect and chooses `source`.</summary>
    private static void Redirect(GameEngine eng, int p, int opal, int source)
    {
        bool keep = TestHelpers.AutoAnswerChooseSource;
        TestHelpers.AutoAnswerChooseSource = false;
        try
        {
            var r = ActivatedAbilityTests.Act(eng, p, opal, 0);
            Assert.True(r.Ok, "redirect activates: " + r.Rejection);
            for (int guard = 0; guard < 50 && eng.Pending is not ChooseSourceRequest; guard++)
            {
                if (eng.Pending is PriorityActionRequest pr)
                    Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
                else TestHelpers.AutoHandleNonPriority(eng);
                if (eng.State.Stack.IsEmpty && eng.Pending is not ChooseSourceRequest) break;
            }
            var cs = eng.Pending as ChooseSourceRequest ?? throw new Exception("no source choice: " + eng.Pending?.GetType().Name);
            Assert.True(cs.Options.Contains(source), "the source is offered");
            Assert.True(eng.SubmitDecision(new ChooseSourceResponse(cs.RequestId, cs.PlayerIndex, source)).Ok, "source chosen");
            Resolve(eng);
        }
        finally { TestHelpers.AutoAnswerChooseSource = keep; }
    }
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;

    // ---------------------------------------------------------------- loader, version gate, sentences
    [MtgTest]
    public static void Test_B4_Damage_Loader_VersionGate_Sentences()
    {
        var defs = DslLoader.LoadFromJson(Doc(Torbran, Worship, OpalEye)).All.ToDictionary(d => d.Id);
        foreach (var d in defs.Values) Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason);
        Assert.Contains(Describe.Card(defs["b4_torbran"]), "it deals that much damage plus 2 instead");
        Assert.Contains(Describe.Card(defs["b4_worship"]), "reduces it to 1 instead");
        Assert.Contains(Describe.Card(defs["b4_opaleye"]), "a source of your choice");
        Assert.Contains(Describe.Card(defs["b4_opaleye"]), "prevent the next 1 damage");
        var db = DslLoader.LoadFromJson(Doc(Dragonborn)).All.Single();
        Assert.True(db.Supported, "dragonborn: " + db.UnsupportedReason);
        Assert.Contains(Describe.Card(db), "Whenever a source you control deals 5 or more damage to a player");
        // amountAtLeast belongs to dealsDamage over any source; the constraints say so.
        foreach (var (bad, why) in new[] {
            (DragonbornAbility.Replace("\"on\":\"dealsDamage\"", "\"on\":\"dies\""), "amountAtLeast on dies"),
            (DragonbornAbility.Replace("{\"controller\":\"you\",\"of\":\"any\"}", "{\"controller\":\"you\",\"of\":\"permanent\",\"types\":[\"Creature\"]}"), "a creature source") })
        {
            var x = DslLoader.LoadFromJson(Doc(Creature("b4_x", "{1}", 1, 1, bad))).All.Single();
            Assert.False(x.Supported, why + " is rejected");
        }
        foreach (var c in new[] { Torbran, Worship, OpalEye, Dragonborn })
        {
            var old = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.27\",\"cards\":[" + c + "]}").All.Single();
            Assert.False(old.Supported, "a v0.27 file keeps its verdict: " + old.Id);
        }
    }

    // ---------------------------------------------------------------- Torbran
    [MtgTest]
    public static void Test_B4_Torbran_AddsTwo_ToOpponentsAndTheirPermanents_RedSourcesYouControlOnly()
    {
        var eng = Setup(41001, (0, new[] { "b4_torbran", "b4_redping", "b4_whiteping" }), (1, new[] { "b4_wall" }));
        int red = One(eng, "b4_redping", 0), white = One(eng, "b4_whiteping", 0), wall = One(eng, "b4_wall", 1);
        int life = Life(eng, 1);
        Ping(eng, 0, red, 1);
        Assert.Equal(life - 4, Life(eng, 1), "red source to an opponent: 2 + 2");
        Ping(eng, 0, white, wall);
        Assert.Equal(2, Marked(eng, wall), "white source: unchanged");
        Done(eng);
        var e2 = Setup(41002, (0, new[] { "b4_torbran", "b4_redping", "b4_redping", "b4_wall" }), (1, new[] { "b4_wall" }));
        int myWall = One(e2, "b4_wall", 0), theirWall = One(e2, "b4_wall", 1);
        var pings = All2(e2, "b4_redping", 0).ToList();
        Ping(e2, 0, pings[0], myWall);
        Assert.Equal(2, Marked(e2, myWall), "to my own permanent: unchanged");
        Ping(e2, 0, pings[1], theirWall);
        Assert.Equal(4, Marked(e2, theirWall), "to an opponent's permanent: 4");
        Done(e2);
    }

    [MtgTest]
    public static void Test_B4_TwoTorbrans_AddFour_BothOrders()
    {
        foreach (bool rev in new[] { false, true })
        {
            var eng = Setup(41003, (0, new[] { "b4_torbran", "b4_torbran", "b4_redping" }));
            int life = Life(eng, 1), mark = eng.Log.Count;
            Ping(eng, 0, One(eng, "b4_redping", 0), 1, rq => rev ? rq.CandidateReplacementIds.Reverse().ToImmutableArray() : rq.CandidateReplacementIds);
            Assert.Equal(life - 6, Life(eng, 1), "2 + 2 + 2 in either order");
            Assert.True(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is ReplacementOrderRequest), "the order is asked (616.1)");
            Done(eng);
        }
    }

    // ---------------------------------------------------------------- Worship
    [MtgTest]
    public static void Test_B4_Worship_FloorsLife_DamageStaysDealt_GateNeedsCreature()
    {
        var eng = Setup(41004, (0, new[] { "b4_torbran", "b4_redping", "b4_redping" }), (1, new[] { "b4_worship", "b4_wall" }));
        eng.TestSetLife(1, 3);
        var pings = All2(eng, "b4_redping", 0).ToList();
        int mark = eng.Log.Count;
        Ping(eng, 0, pings[0], 1);
        Assert.Equal(1, Life(eng, 1), "life to 1, not below");
        var hit = Hits(eng, mark).Single(d => d.RecipientPlayerIndex == 1);
        Assert.Equal(4, hit.Amount, "the damage dealt is the full 4 (Torbran applied, Worship never changes the damage)");
        Assert.Equal(2, hit.LifeLoss ?? -1, "the life loss is 2");
        Assert.False(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is ReplacementOrderRequest), "Worship is never in an order request (120.4c)");
        Done(eng);
        // No creature: the gate fails and the player dies.
        var e2 = Setup(41005, (0, new[] { "b4_redping" }), (1, new[] { "b4_worship" }));
        e2.TestSetLife(1, 2);
        Ping(e2, 0, One(e2, "b4_redping", 0), 1);
        Assert.True(Life(e2, 1) <= 0 || e2.State.Players[1].HasLost, "no creature: Worship does nothing");
        Done(e2);
    }

    // ---------------------------------------------------------------- Opal-Eye
    [MtgTest]
    public static void Test_B4_OpalEye_RedirectsTheChosenSourceOnce_ThenRetires()
    {
        var eng = Setup(41006, (0, new[] { "b4_opaleye", "b4_redping" }), (1, new[] { "b4_whiteping" }));
        int opal = One(eng, "b4_opaleye", 0), red = One(eng, "b4_redping", 0);
        Redirect(eng, 0, opal, red);
        Assert.True(eng.State.ReplacementEffects.Any(e => e.RedirectTo == opal && e.SourceObjectFilter == red), "the redirect waits");
        int life = Life(eng, 1), mark = eng.Log.Count;
        Ping(eng, 0, red, 1);
        Assert.Equal(life, Life(eng, 1), "the opponent is not dealt the damage");
        Assert.Equal(2, Marked(eng, opal), "Opal-Eye is dealt it instead");
        Assert.True(Hits(eng, mark).Single().RecipientObjectId == opal, "one event, to Opal-Eye");
        Assert.False(eng.State.ReplacementEffects.Any(e => e.RedirectTo == opal), "the redirect is used up");
        Done(eng);
    }

    [MtgTest]
    public static void Test_B4_OpalEye_Shield_PreventsTheNextOne()
    {
        var eng = Setup(41007, (0, new[] { "b4_opaleye", "b4_redping" }));
        int opal = One(eng, "b4_opaleye", 0), red = One(eng, "b4_redping", 0);
        var r = ActivatedAbilityTests.Act(eng, 0, opal, 1);
        Assert.True(r.Ok, "shield activates: " + r.Rejection);
        Resolve(eng);
        Ping(eng, 0, red, opal);
        Assert.Equal(1, Marked(eng, opal), "2 - 1");
        Done(eng);
    }

    // ---------------------------------------------------------------- 616.1 both orders (walkthrough §1.5)
    /// <summary>Torbran × shield: my red 1-damage source hits the opponent's Opal-Eye with a 1-shield. The opponent (the affected
    /// player) orders. Shield first: 0 is dealt and Torbran no longer applies (ruling 2019-10-04). Torbran first: 3, then 2.</summary>
    private static void TorbranShield(bool shieldFirst)
    {
        var eng = Setup(41010, (0, new[] { "b4_torbran", "b4_redping1" }), (1, new[] { "b4_opalfree" }));
        int opal = One(eng, "b4_opalfree", 1), torb = One(eng, "b4_torbran", 0), ping = One(eng, "b4_redping1", 0);
        var r = ActivatedAbilityTests.Act(eng, 1, opal, 1);
        Assert.True(r.Ok, "the opponent's shield: " + r.Rejection);
        Resolve(eng);
        int shield = EntryFrom(eng, opal, "preventDamage"), add = EntryFrom(eng, torb, "addDamage");
        int mark = eng.Log.Count;
        Ping(eng, 0, ping, opal, First(_ => shieldFirst ? shield : add));
        var asked = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Select(d => d.Request).OfType<ReplacementOrderRequest>().ToList();
        Assert.True(asked.Count == 1 && asked[0].PlayerIndex == 1, "one order request, to the opponent (616.1)");
        Assert.Equal(shieldFirst ? 0 : 2, Marked(eng, opal), shieldFirst ? "shield first: 0, Torbran not applied" : "Torbran first: 3, then the shield: 2");
        Assert.Equal(shieldFirst ? 0 : 1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == add), "Torbran's application");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Pair_TorbranShield_ShieldFirst() => TorbranShield(true);
    [MtgTest] public static void Test_B4_Pair_TorbranShield_TorbranFirst() => TorbranShield(false);
    [MtgTest]
    public static void Test_B4_Ablation_NoRecheck_Fails()
        => Ablated(ReplacementEngine.DamageAblation.NoRecheck, () => Fails(() => TorbranShield(true), "NoRecheck (Torbran still added after a full prevention)"));

    /// <summary>Torbran × protection: my red 2/2 is blocked by the opponent's 0/4 with protection from red. Protection first: 0,
    /// Torbran not applied. Torbran first: 4, then all of it prevented: 0 (the log differs).</summary>
    private static void TorbranProtection(bool protFirst)
    {
        var eng = Setup(41011, (0, new[] { "b4_torbran", "b4_redbear" }), (1, new[] { "b4_prowall" }));
        int bear = One(eng, "b4_redbear", 0), wall = One(eng, "b4_prowall", 1), torb = One(eng, "b4_torbran", 0);
        int add = EntryFrom(eng, torb, "addDamage");
        int mark = eng.Log.Count;
        Combat(eng, 0, 1, bear, wall, First(rq => protFirst ? rq.CandidateReplacementIds.First(i => i != add) : add));
        var toWall = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == wall && d.IsCombat).ToList();
        Assert.True(toWall.All(d => d.Amount == 0), "no damage reaches the wall either way");
        Assert.True(eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Any(d => d.Request is ReplacementOrderRequest { PlayerIndex: 1 }), "the wall's controller orders");
        Assert.Equal(protFirst ? 0 : 1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == add), "Torbran's application");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Pair_TorbranProtection_ProtectionFirst() => TorbranProtection(true);
    [MtgTest] public static void Test_B4_Pair_TorbranProtection_TorbranFirst() => TorbranProtection(false);

    /// <summary>Torbran × redirect: I control Torbran and Opal-Eye; Opal-Eye's redirect chose my red pinger; 2 damage to the
    /// opponent. The opponent orders. Redirect first: 2 to my Opal-Eye (Torbran no longer applies: my permanent). Torbran first: 4
    /// to my Opal-Eye (614.5: Torbran is not applied again).</summary>
    private static void TorbranRedirect(bool redirectFirst)
    {
        var eng = Setup(41012, (0, new[] { "b4_torbran", "b4_opaleye", "b4_redping", "b4_wall" }));
        int opal = One(eng, "b4_opaleye", 0), ping = One(eng, "b4_redping", 0), torb = One(eng, "b4_torbran", 0);
        Redirect(eng, 0, opal, ping);
        int redir = EntryFrom(eng, opal, "redirectDamage"), add = EntryFrom(eng, torb, "addDamage");
        int life = Life(eng, 1), mark = eng.Log.Count;
        Ping(eng, 0, ping, 1, First(_ => redirectFirst ? redir : add));
        Assert.Equal(life, Life(eng, 1), "the opponent is dealt nothing");
        Assert.Equal(redirectFirst ? 2 : 4, Hits(eng, mark).Single(h => h.RecipientObjectId == opal).Amount, redirectFirst ? "redirect first: 2" : "Torbran first: 4 (Opal-Eye dies)");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Pair_TorbranRedirect_RedirectFirst() => TorbranRedirect(true);
    [MtgTest] public static void Test_B4_Pair_TorbranRedirect_TorbranFirst() => TorbranRedirect(false);

    /// <summary>Redirect × shield, with the 616.2 re-ask: the opponent controls Opal-Eye (a 1-shield on it, and a redirect that chose
    /// my red pinger) and a 0/6 that prevents 1 of each damage to it; I control Torbran and ping the 0/6 for 2. The opponent orders.
    /// Shield first: 1, the redirect moves it to Opal-Eye; now Opal-Eye's shield applies too, which was not in the first order, so
    /// the opponent is asked again (616.2): shield first, 0, and Torbran no longer applies. Redirect first: 2 to Opal-Eye; the
    /// wall's prevention no longer applies; Opal-Eye's shield and Torbran are asked: Torbran first, 4 then 3.</summary>
    private static void RedirectShield(bool wallFirst)
    {
        var eng = Setup(41013, (0, new[] { "b4_torbran", "b4_redping" }), (1, new[] { "b4_opalfree", "b4_wardwall" }));
        int opal = One(eng, "b4_opalfree", 1), wall = One(eng, "b4_wardwall", 1), ping = One(eng, "b4_redping", 0), torb = One(eng, "b4_torbran", 0);
        var r = ActivatedAbilityTests.Act(eng, 1, opal, 1);
        Assert.True(r.Ok, "the opponent's shield: " + r.Rejection);
        Resolve(eng);
        Redirect(eng, 1, opal, ping);
        int shield = EntryFrom(eng, opal, "preventDamage"), redir = EntryFrom(eng, opal, "redirectDamage"), add = EntryFrom(eng, torb, "addDamage");
        int ward = eng.State.ReplacementEffects.First(e => e.SourceObjectId == wall).Id;
        int mark = eng.Log.Count;
        Ping(eng, 0, ping, wall, rq => rq.CandidateReplacementIds.Contains(shield)
            ? (wallFirst ? new[] { shield, add } : new[] { add, shield }).Where(rq.CandidateReplacementIds.Contains).ToImmutableArray()
            : (wallFirst ? new[] { ward, redir, add } : new[] { redir, ward, add }).Where(rq.CandidateReplacementIds.Contains).ToImmutableArray());
        var asked = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>().Select(d => d.Request).OfType<ReplacementOrderRequest>().ToList();
        Assert.Equal(2, asked.Count, "asked again after the redirect (616.2)");
        Assert.True(asked[1].CandidateReplacementIds.Contains(shield) && !asked[0].CandidateReplacementIds.Contains(shield), "Opal-Eye's shield is offered only after the redirect");
        Assert.Equal(0, Marked(eng, wall), "the wall is dealt nothing");
        Assert.Equal(wallFirst ? 0 : 3, Marked(eng, opal), wallFirst ? "1, then the shield: 0" : "2, Torbran 4, the shield 3");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Pair_RedirectShield_WallFirst_ReAsked() => RedirectShield(true);
    [MtgTest] public static void Test_B4_Pair_RedirectShield_RedirectFirst_ReAsked() => RedirectShield(false);
    [MtgTest]
    public static void Test_B4_Ablation_NoReask_Fails()
        => Ablated(ReplacementEngine.DamageAblation.NoReask, () => Fails(() => RedirectShield(true), "NoReask (Opal-Eye's shield never offered)"));

    // ---------------------------------------------------------------- Opal-Eye: Q1, 614.9, 609.7a options, the decision
    /// <summary>Q1 (review 3e69875): the redirect covers every damage event of the chosen source in one simultaneous dealing. The
    /// opponent's 5/5 trampler is blocked by my 1/1 and assigns 1 and 4: both events are dealt to Opal-Eye.</summary>
    [MtgTest]
    public static void Test_B4_OpalEye_Trampler_BothEventsOfOneDealing_Redirected()
    {
        var eng = Setup(41014, (0, new[] { "b4_opaleye", "b4_chump" }), (1, new[] { "b4_graytrample" }));
        int opal = One(eng, "b4_opaleye", 0), chump = One(eng, "b4_chump", 0), tr = One(eng, "b4_graytrample", 1);
        ActivatedAbilityTests.NextMain(eng, 1);
        Redirect(eng, 0, opal, tr);
        int life = Life(eng, 0), mark = eng.Log.Count;
        Combat(eng, 1, 0, tr, chump);
        var hits = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == tr).ToList();
        Assert.Equal(2, hits.Count, "two events: blocker and player");
        Assert.True(hits.All(h => h.RecipientObjectId == opal), "both are dealt to Opal-Eye");
        Assert.Equal(life, Life(eng, 0), "I lose no life");
        Assert.True(eng.State.Battlefield.Contains(chump), "the blocker is dealt nothing");
        Assert.False(eng.State.Battlefield.Contains(opal), "Opal-Eye is dealt 5 and dies");
        Done(eng);
    }

    /// <summary>614.9: Opal-Eye left the battlefield after its redirect was set up; the damage is dealt to the original recipient.</summary>
    private static void RedirectGone()
    {
        var eng = Setup(41015, (0, new[] { "b4_opaleye", "b4_redping" }));
        int opal = One(eng, "b4_opaleye", 0), ping = One(eng, "b4_redping", 0);
        Redirect(eng, 0, opal, ping);
        eng.TestMoveObject(opal, Zone.Graveyard);
        int life = Life(eng, 1);
        Ping(eng, 0, ping, 1);
        Assert.Equal(life - 2, Life(eng, 1), "dealt to the opponent as before (614.9)");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_OpalEye_Gone_DamageStays() => RedirectGone();
    [MtgTest]
    public static void Test_B4_Ablation_NoRedirectGate_Fails()
        => Ablated(ReplacementEngine.DamageAblation.NoRedirectGate, () => Fails(RedirectGone, "NoRedirectGate (the damage vanishes)"));

    /// <summary>609.7a options (review change 3): permanents, spells on the stack and the command zone, in id order; a creature card
    /// in a graveyard is not a source you can choose (the "referred to by" objects are left out, DECISIONS D76).</summary>
    [MtgTest]
    public static void Test_B4_OpalEye_SourceOptions_NoGraveyardCard_AndTheResponseMatters()
    {
        foreach (bool ignore in new[] { false, true })
        {
            var eng = Setup(41016, (0, new[] { "b4_opaleye", "b4_redping", "b4_whiteping", "b4_bear" }));
            int opal = One(eng, "b4_opaleye", 0), red = One(eng, "b4_redping", 0), white = One(eng, "b4_whiteping", 0);
            eng.TestMoveObject(One(eng, "b4_bear", 0), Zone.Graveyard);
            int grave = eng.State.Players[0].Graveyard.First(x => eng.State.Objects[x].DefinitionId == "b4_bear");
            TestHelpers.AutoAnswerChooseSource = false;
            try
            {
                Assert.True(ActivatedAbilityTests.Act(eng, 0, opal, 0).Ok, "activate");
                for (int g = 0; g < 20 && eng.Pending is PriorityActionRequest pr; g++)
                    eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                var cs = eng.Pending as ChooseSourceRequest ?? throw new Exception("no source choice");
                Assert.False(cs.Options.Contains(grave), "a graveyard card is not offered");
                Assert.True(cs.Options.SequenceEqual(cs.Options.OrderBy(x => x)), "id order");
                Assert.True(cs.Options.Contains(red) && cs.Options.Contains(white) && cs.Options.Contains(opal), "the battlefield is offered");
                int want = Math.Max(red, white); // not the first option, so ignoring the response changes the result
                GameEngine.TestIgnoreChooseSource = ignore;
                try { Assert.True(eng.SubmitDecision(new ChooseSourceResponse(cs.RequestId, 0, want)).Ok, "chosen"); }
                finally { GameEngine.TestIgnoreChooseSource = false; }
                Resolve(eng);
                int life = Life(eng, 1);
                Ping(eng, 0, want, 1);
                if (ignore) Assert.True(Life(eng, 1) == life - 2, "ablation: the response ignored, the chosen source is not redirected");
                else { Assert.Equal(life, Life(eng, 1), "the chosen source is redirected"); Assert.Equal(2, Marked(eng, opal)); }
                Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(d => d.Request is ChooseSourceRequest), "the choice is logged (I8)");
                Done(eng);
            }
            finally { TestHelpers.AutoAnswerChooseSource = true; }
        }
    }

    // ---------------------------------------------------------------- Torbran: divided damage; Worship: lifelink, loseLife
    /// <summary>Torbran ruling (2019-10-04): a red 5/5 trampler assigns 2 to a blocker and 3 to the player: it deals 4 and 5.</summary>
    [MtgTest]
    public static void Test_B4_Torbran_DividedCombatDamage_FourAndFive()
    {
        var eng = Setup(41017, (0, new[] { "b4_torbran", "b4_redtrample" }), (1, new[] { "b4_bear" }));
        int tr = One(eng, "b4_redtrample", 0), bear = One(eng, "b4_bear", 1);
        int life = Life(eng, 1), mark = eng.Log.Count;
        Combat(eng, 0, 1, tr, bear);
        var hits = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == tr).ToList();
        Assert.Equal(4, hits.Single(h => h.RecipientObjectId == bear).Amount, "2 + 2 to the blocker");
        Assert.Equal(5, hits.Single(h => h.RecipientPlayerIndex == 1).Amount, "3 + 2 to the player");
        Assert.Equal(life - 5, Life(eng, 1));
        Done(eng);
    }

    private static void WorshipLifelink()
    {
        var eng = Setup(41018, (0, new[] { "b4_linkping" }), (1, new[] { "b4_worship", "b4_wall" }));
        eng.TestSetLife(1, 2);
        int mine = Life(eng, 0), mark = eng.Log.Count;
        Ping(eng, 0, One(eng, "b4_linkping", 0), 1);
        Assert.Equal(1, Life(eng, 1), "Worship: 1 life");
        Assert.Equal(mine + 3, Life(eng, 0), "lifelink gains the full 3 dealt");
        Assert.Equal(3, Hits(eng, mark).Single().Amount, "3 dealt");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Worship_Lifelink_GainsTheFullAmount() => WorshipLifelink();
    [MtgTest]
    public static void Test_B4_Ablation_WorshipAsAmount_Fails()
        => Ablated(ReplacementEngine.DamageAblation.WorshipAsAmount, () => Fails(WorshipLifelink, "WorshipAsAmount (lifelink reads the smaller number)"));

    [MtgTest]
    public static void Test_B4_Worship_LoseLife_Bypasses()
    {
        var eng = Setup(41019, (0, new[] { "b4_drain" }), (1, new[] { "b4_worship", "b4_wall" }));
        eng.TestSetLife(1, 2);
        Ping(eng, 0, One(eng, "b4_drain", 0), 1);
        Assert.True(eng.State.Players[1].HasLost, "loss of life is not damage: Worship does nothing (2004-10-04)");
        Done(eng);
    }

    // ---------------------------------------------------------------- Dragonborn Champion (§1.6)
    private static int Hand(GameEngine eng, int p) => eng.State.Objects.Values.Count(o => o.OwnerIndex == p && o.Zone == Zone.Hand);
    private static int Draws(GameEngine eng, int from) => eng.Log.Skip(from).OfType<TriggerPlacedEvent>().Count(t => t.DefinitionId == "b4_dragonborn");

    [MtgTest]
    public static void Test_B4_Dragonborn_FiveToAPlayer_Triggers()
    {
        var eng = Setup(41101, (0, new[] { "b4_dragonborn", "b4_ping5", "b4_redping" }), (1, new[] { "b4_wall" }));
        int mark = eng.Log.Count, hand = Hand(eng, 0);
        Ping(eng, 0, One(eng, "b4_ping5", 0), 1);
        Assert.Equal(1, Draws(eng, mark), "5 damage to a player: one trigger");
        Assert.Equal(hand + 1, Hand(eng, 0), "drew a card");
        mark = eng.Log.Count;
        Ping(eng, 0, One(eng, "b4_redping", 0), 1);
        Assert.Equal(0, Draws(eng, mark), "2 damage: none");
        Done(eng);
        var e2 = Setup(41102, (0, new[] { "b4_dragonborn", "b4_ping5" }), (1, new[] { "b4_wall" }));
        mark = e2.Log.Count;
        Ping(e2, 0, One(e2, "b4_ping5", 0), One(e2, "b4_wall", 1));
        Assert.Equal(0, Draws(e2, mark), "5 damage to a creature: none (to a player)");
        Done(e2);
    }

    [MtgTest]
    public static void Test_B4_Dragonborn_ReadsTheFinalAmount_Torbran()
    {
        var eng = Setup(41113, (0, new[] { "b4_torbran", "b4_dragonborn", "b4_redping3", "b4_redping" }), (1, new[] { "b4_wall" }));
        int mark = eng.Log.Count;
        Ping(eng, 0, One(eng, "b4_redping", 0), 1);
        Assert.Equal(4, Hits(eng, mark).Single().Amount, "2 + 2");
        Assert.Equal(0, Draws(eng, mark), "4: none");
        mark = eng.Log.Count;
        Ping(eng, 0, One(eng, "b4_redping3", 0), 1);
        Assert.Equal(5, Hits(eng, mark).Single().Amount, "3 + 2");
        Assert.Equal(1, Draws(eng, mark), "Torbran makes it 5: one trigger");
        Done(eng);
    }

    private static void DragonbornWorship()
    {
        var eng = Setup(41104, (0, new[] { "b4_dragonborn", "b4_ping5" }), (1, new[] { "b4_worship", "b4_wall" }));
        eng.TestSetLife(1, 3);
        int mark = eng.Log.Count;
        Ping(eng, 0, One(eng, "b4_ping5", 0), 1);
        Assert.Equal(1, Life(eng, 1), "Worship: 1 life");
        Assert.Equal(1, Draws(eng, mark), "5 damage was still dealt (Worship ruling 2004-10-04): one trigger");
        Done(eng);
    }
    [MtgTest] public static void Test_B4_Dragonborn_Worship_StillFive() => DragonbornWorship();
    [MtgTest]
    public static void Test_B4_Ablation_WorshipAsAmount_Dragonborn_Fails()
        => Ablated(ReplacementEngine.DamageAblation.WorshipAsAmount, () => Fails(DragonbornWorship, "WorshipAsAmount (Dragonborn reads the smaller number)"));

    [MtgTest]
    public static void Test_B4_Dragonborn_SpellSource_And_NotOpponentsSource()
    {
        var eng = CostModifierTests.SetupWith(Db(), 2, 41105, new[] { (0, new[] { "b4_dragonborn" }), (1, new[] { "b4_ping5" }) }, Array.Empty<(int, string)>(), "b4_blast");
        int mark = eng.Log.Count;
        Ping(eng, 1, One(eng, "b4_ping5", 1), 0);
        Assert.Equal(5, Hits(eng, mark).Single().Amount, "the opponent dealt me 5");
        Assert.Equal(0, Draws(eng, mark), "a source I don't control: none");
        var blast = eng.State.Objects.Values.First(o => o.DefinitionId == "b4_blast" && o.OwnerIndex == 0 && o.Zone == Zone.Library).Id;
        eng.TestMoveObject(blast, Zone.Hand);
        blast = eng.State.Objects.Values.First(o => o.DefinitionId == "b4_blast" && o.OwnerIndex == 0 && o.Zone == Zone.Hand).Id;
        mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, blast);
        Resolve(eng);
        Assert.Equal(1, Draws(eng, mark), "an instant I control dealt 5 (not a permanent, not combat): one trigger");
        Done(eng);
    }

    [MtgTest]
    public static void Test_B4_Dragonborn_CombatDamage_Triggers()
    {
        var eng = Setup(41106, (0, new[] { "b4_dragonborn", "b4_graytrample" }), (1, new[] { "b4_wall" }));
        int mark = eng.Log.Count;
        Combat(eng, 0, 1, One(eng, "b4_graytrample", 0), null);
        Assert.Equal(1, Draws(eng, mark), "5 combat damage to a player: one trigger");
        Done(eng);
    }
}
