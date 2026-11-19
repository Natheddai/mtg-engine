using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice B2 (0.3.2, ruling 7ed61a8-B2): effect lists on the item, resolution-created continuous effects (611.2c,
/// 613.7b), pump / grantKeyword / gainControl, mana abilities (605) with the 605.1a library criterion, the painland pair.
/// Every scenario calls ValidateState and asserts replay-from-log equality (Check). Walkthrough §9 items 4, 6, 7, 9, 10, 11.</summary>
public static class ActivatedB2Tests
{
    private static int Find(GameEngine eng, int ctl, string def)
        => eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == def && eng.State.Objects[id].ControllerIndex == ctl);
    private static int Ctl(GameEngine eng, int id) => EffectHooks.DerivedController(eng.State.Objects[id], eng.State, eng.Cards);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
    private static ActivatedDef Ab(string def, int i = 0) => BCards.Db().Get(def).Activated![i];

    // ------------------------------------------------------------------ loading: 605.1a derivation, v0.7 gate, oracle agreement
    [MtgTest]
    public static void Test_B2_Load_ManaAbilityDerivation_605_1a_AndV07Gate()
    {
        var expect = new Dictionary<string, bool>
        {
            ["zorvax_dork"] = true, ["zorvax_prism"] = true, ["zorvax_border"] = true, ["zorvax_painland"] = true, ["zorvax_ritualist"] = true,
            ["zorvax_seer"] = false,  // 605.1a (2026-11-06): its effect moves a card from a library (draw) -> not a mana ability
            ["zorvax_shard"] = false, // 605.1a: it requires a target -> not a mana ability, goes on the stack
            ["zorvax_brute"] = false, ["zorvax_captain"] = false, ["zorvax_coach"] = false, ["zorvax_wingsmith"] = false,
            ["zorvax_thief"] = false, ["zorvax_tyrant"] = false,
        };
        var db = BCards.Db();
        foreach (var (id, mana) in expect)
        {
            var d = db.Get(id);
            Assert.True(d.Supported, $"{id} loads at v0.7: {d.UnsupportedReason}");
            Assert.Equal(mana, d.Activated![0].IsManaAbility, $"{id}: mana ability per 605.1a");
            Assert.True(d.Produces == null, $"{id}: not the legacy land-mana shape (generic ability)");
        }
        Assert.Equal(2, db.Get("zorvax_painland").Activated![0].Effects.Count, "painland: [addMana, damage you]");
        Assert.Equal(ManaColor.White, db.Get("plains").Produces ?? ManaColor.Colorless, "the legacy land shape still loads as Produces (unchanged logs)");

        // The same cards in a v0.6 file: every one that uses a 0.7 entry (node or slot with since 0.7, or 2 effects) is rejected,
        // and the manifest oracle agrees with the loader card by card in both versions.
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var json in BCards.V07)
            foreach (var ver in new[] { "0.6", "0.7" })
            {
                var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + json + "]}").All.First();
                var o = oracle.Check(json, ver);
                Assert.True(o.Supported == d.Supported && (d.Supported || o.Cause == d.UnsupportedCause),
                    $"{d.Id} @{ver}: oracle {o.Supported}/{o.Cause} vs loader {d.Supported}/{d.UnsupportedCause} ({d.UnsupportedReason})");
                if (ver == "0.7") Assert.True(d.Supported, $"{d.Id} @0.7");
            }
        // painland ([addMana, damage you]) is v0.6 vocabulary (two effects were already allowed by v0.6, maxEffects 2): only the
        // engine's implemented count grew, so it loads from a v0.6 file too. orColors/amount and the three new nodes are 0.7.
        Assert.True(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + BCards.V07.First(j => j.Contains("\"zorvax_painland\"")) + "]}").All.First().Supported,
            "painland in a v0.6 file");
        foreach (var id in new[] { "zorvax_brute", "zorvax_wingsmith", "zorvax_thief", "zorvax_prism", "zorvax_ritualist", "zorvax_captain" })
        {
            var json = BCards.V07.First(j => j.Contains("\"" + id + "\""));
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + json + "]}").All.First();
            Assert.False(d.Supported, $"{id} uses 0.7 vocabulary and is rejected in a v0.6 file");
        }
    }

    // ------------------------------------------------------------------ 605.3b no stack; 302.6 for a non-land mana ability
    [MtgTest]
    public static void Test_B2_ManaAbility_NoStack_NoPriorityPass_And_Sick()
    {
        var eng = Game(9201, new[] { ("zorvax_dork", 16) });
        int d = TestHelpers.SetupCreature(eng, 0, "zorvax_dork");
        Assert.False(Avail(eng, 0, d), "302.6/602.5a: a creature's {T} mana ability is not offered the turn it entered");
        Check(eng);
        NextMain(eng, 0);
        Prio(eng, 0);
        int at = eng.Log.Count, stack = eng.State.Stack.Length, g = eng.State.Players[0].Mana.Green;
        Must(Act(eng, 0, d), "dork mana ability");
        var tail = eng.Log.Skip(at).ToList();
        Assert.False(tail.Any(e => e is AbilityActivatedEvent), "605.3b: no stack item");
        Assert.False(tail.Any(e => e is PriorityPassedEvent), "no priority pass");
        int iAct = tail.FindIndex(e => e is ManaAbilityActivatedEvent), iTap = tail.FindIndex(e => e is ObjectTappedEvent t && t.ObjectId == d);
        int iAdd = tail.FindIndex(e => e is ManaAddedEvent);
        Assert.True(iAct >= 0 && iTap > iAct && iAdd > iTap, "logged activation, then the {T} cost, then the mana");
        Assert.Equal(stack, eng.State.Stack.Length, "stack unchanged");
        Assert.Equal(g + 1, eng.State.Players[0].Mana.Green, "one green added");
        Assert.True(eng.Pending is PriorityActionRequest p && p.PlayerIndex == 0, "the activator keeps priority");
        Check(eng);
    }

    // ------------------------------------------------------------------ painland: [addMana, damage you]; {R} or {W}
    [MtgTest]
    public static void Test_B2_Painland_And_TwoColorLand()
    {
        var eng = Game(9202, new[] { ("zorvax_border", 16) }, land: "zorvax_painland", turn: 6);
        TestHelpers.DrawUntilHas(eng, 0, "zorvax_border");
        TestHelpers.GoToMainFor(eng, 0);
        var pr = Prio(eng, 0);
        var landPlay = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand && a.DefinitionId == "zorvax_border");
        if (landPlay != null) Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.PlayLand, landPlay.CardObjectId)), "play border");
        int pain = eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == "zorvax_painland" && !eng.State.Objects[id].Tapped);
        int life = eng.State.Players[0].Life, b = eng.State.Players[0].Mana.Black, at = eng.Log.Count;
        Must(Act(eng, 0, pain), "painland");
        var tail = eng.Log.Skip(at).ToList();
        int iAdd = tail.FindIndex(e => e is ManaAddedEvent), iDmg = tail.FindIndex(e => e is DamageDealtEvent dd && dd.RecipientPlayerIndex == 0);
        Assert.True(iAdd >= 0 && iDmg > iAdd, "608.2c order: add {B}, then 1 damage to you");
        Assert.Equal(b + 1, eng.State.Players[0].Mana.Black, "{B} added");
        Assert.Equal(life - 1, eng.State.Players[0].Life, "1 damage to you");
        Assert.False(tail.Any(e => e is AbilityActivatedEvent), "a mana ability (605.1a: damage you has no target)");
        Check(eng);

        int border = eng.State.Battlefield.FirstOrDefault(id => eng.State.Objects[id].DefinitionId == "zorvax_border" && !eng.State.Objects[id].Tapped);
        Assert.True(border > 0, "setup: an untapped two-color land");
        Must(Act(eng, 0, border), "border");
        var req = eng.Pending as ManaChoiceRequest ?? throw new Exception("{R} or {W}: a color choice");
        Assert.True(eng.State.Objects[border].Tapped, "605.3b/106.1: the choice comes after the cost is paid");
        Assert.Equal("Red,White", string.Join(",", req.Options), "both colors listed");
        Assert.Equal(border, eng.StagedManaChoice?.SourceObjectId ?? -1, "staged with the request");
        Check(eng);
        int w = eng.State.Players[0].Mana.White;
        Must(eng.SubmitDecision(new ManaChoiceResponse(req.RequestId, 0, 1)), "choose W");
        Assert.Equal(w + 1, eng.State.Players[0].Mana.White, "white added");
        Assert.True(eng.StagedManaChoice == null && eng.Pending is PriorityActionRequest p2 && p2.PlayerIndex == 0, "nothing staged; priority back");
        Check(eng);
    }

    // ------------------------------------------------------------------ §5: a sacrifice-for-mana cost pauses (616.1); both orders
    [MtgTest]
    public static void Test_B2_ManaAbility_SacrificePause_BothOrders()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var eng = Game(9203, new[] { ("zorvax_rest", 5), ("zorvax_hush", 5), ("zorvax_ritualist", 6) });
            TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
            TestHelpers.SetupCreature(eng, 0, "zorvax_hush");
            int rit = TestHelpers.SetupCreature(eng, 0, "zorvax_ritualist");
            var pr = Prio(eng, 0);
            int r0 = eng.State.Players[0].Mana.Red;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, rit, 0)), "ritualist"); }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            var ror = eng.Pending as ReplacementOrderRequest ?? throw new Exception("sacrifice cost with two dies replacements pauses (616.1)");
            Assert.Equal(-1, eng.StagedActivationRemainderStackId ?? 99, "the staged remainder belongs to a mana ability (no stack item)");
            Assert.Equal(r0, eng.State.Players[0].Mana.Red, "no mana before the cost is paid");
            Check(eng);
            var order = reverse ? ror.CandidateReplacementIds.Reverse().ToImmutableArray() : ror.CandidateReplacementIds;
            bool restFirst = eng.State.ReplacementEffects.First(e => e.Id == order[0]).SourceDefId == "zorvax_rest";
            Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, 0, order)), "order");
            var moved = eng.Log.OfType<ObjectMovedZoneEvent>().Last(e => e.OldObjectId == rit);
            Assert.Equal(restFirst ? Zone.Exile : Zone.Hand, moved.NewObject.Zone, "the chosen order decides (fresh at resume, I18)");
            Assert.True(moved.CauseStackId == null, "a mana ability has no stack id to cite");
            Assert.Equal(r0 + 2, eng.State.Players[0].Mana.Red, "the effect ran at resume, after the cost: {R}{R}");
            Assert.False(eng.Log.OfType<AbilityActivatedEvent>().Any(e => e.Item.SourceObjectId == rit), "never on the stack");
            Assert.True(eng.StagedActivationRemainderStackId == null, "nothing staged after the resume");
            Check(eng);
        }
    }

    // ------------------------------------------------------------------ not mana abilities: draw (library criterion) and targeted
    [MtgTest]
    public static void Test_B2_LibraryAndTargetedAddMana_GoOnTheStack()
    {
        var eng = Game(9204, new[] { ("zorvax_seer", 8), ("zorvax_shard", 8) });
        int seer = TestHelpers.SetupCreature(eng, 0, "zorvax_seer");
        int shard = TestHelpers.SetupCreature(eng, 0, "zorvax_shard");
        TestHelpers.SetupCreature(eng, 1, "grizzly");
        NextMain(eng, 0);
        Prio(eng, 0);
        Must(Act(eng, 0, seer), "seer");
        int sid = LastActivated(eng);
        var it = Item(eng, sid);
        Assert.True(it.Kind == StackItemKind.ActivatedAbility && it.Effects?.Length == 2, "605.1a: [addMana, draw] goes on the stack with its effect list");
        int u = eng.State.Players[0].Mana.Blue, hand = eng.State.Players[0].Hand.Length;
        int from = eng.Log.Count;
        TestHelpers.ResolveAll(eng);
        var res = eng.Log.Skip(from).ToList();
        int iAdd = res.FindIndex(e => e is ManaAddedEvent ma && ma.Color == ManaColor.Blue), iDraw = res.FindIndex(e => e is CardDrawnEvent);
        Assert.True(iAdd >= 0 && iDraw > iAdd, "608.2c: in the order written");
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "drew");
        Check(eng);
        int g = Find(eng, 1, "grizzly");
        Must(Act(eng, 0, shard, target: g), "shard");
        int sid2 = LastActivated(eng);
        Assert.True(Item(eng, sid2).Targets.Single().Id == g, "605.1a: a targeted ability with addMana is not a mana ability; on the stack, targeted");
        Check(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.StackId == sid2 && r.Outcome == SpellOutcome.AbilityEffects), "resolved");
        Check(eng);
    }

    // ------------------------------------------------------------------ effect list on the item; targeted pump + gain; cleanup
    [MtgTest]
    public static void Test_B2_EffectList_TargetedPumpThenGain_ExpiresAtCleanup()
    {
        var eng = Game(9205, new[] { ("zorvax_coach", 8), ("grizzly", 8) });
        int coach = TestHelpers.SetupCreature(eng, 0, "zorvax_coach");
        int g = TestHelpers.SetupCreature(eng, 0, "grizzly");
        NextMain(eng, 0);
        var (p0, t0) = PT(eng, g);
        int life = eng.State.Players[0].Life;
        Must(Act(eng, 0, coach, target: g), "coach");
        int sid = LastActivated(eng);
        var item = Item(eng, sid);
        Assert.Equal("Pump,GainLife", string.Join(",", item.Effects!.Value.Select(e => e.Effect)), "the item carries the effect list in order");
        Check(eng);
        int from = eng.Log.Count;
        TestHelpers.ResolveAll(eng);
        var cc = eng.Log.Skip(from).OfType<ContinuousCreatedEvent>().Single();
        Assert.True(cc.Effect.Origin == "resolution" && cc.Effect.AffectedIds!.SequenceEqual(new[] { g }), "611.2c: locked to the target");
        Assert.Equal(cc.Seq, cc.Effect.Timestamp, "613.7b: timestamp = its own creating event");
        Assert.Equal(eng.State.TurnNumber, cc.Effect.CreatedTurn ?? -1, "created turn recorded");
        Assert.Equal((p0 + 2, t0 + 2), PT(eng, g), "+2/+2");
        Assert.Equal(life + 1, eng.State.Players[0].Life, "then gain 1");
        Check(eng);
        NextMain(eng, 1);
        Assert.Equal((p0, t0), PT(eng, g), "until end of turn: gone after cleanup (514.2)");
        Assert.False(eng.State.ContinuousEffects.Any(e => e.Origin == "resolution"), "entry expired");
        Check(eng);
    }

    // ------------------------------------------------------------------ 611.2c locked set, with its ablation; grantKeyword
    [MtgTest]
    public static void Test_B2_LockedSet_611_2c_LaterCreatureUnaffected_WithAblation()
    {
        var eng = Game(9206, new[] { ("zorvax_captain", 6), ("grizzly", 10) });
        int cap = TestHelpers.SetupCreature(eng, 0, "zorvax_captain");
        int g1 = TestHelpers.SetupCreature(eng, 0, "grizzly");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, cap), "captain: creatures you control get +1/+0");
        TestHelpers.ResolveAll(eng);
        var entry = eng.State.ContinuousEffects.Single(e => e.Origin == "resolution");
        Assert.True(entry.AffectedIds!.Value.OrderBy(x => x).SequenceEqual(new[] { cap, g1 }.OrderBy(x => x)), "the set is the creatures I control at resolution");
        Assert.Equal(3, PT(eng, g1).Item1, "grizzly 2 -> 3");
        Check(eng);
        // A creature that enters later (same turn) is not affected.
        int h = TestHelpers.HandCardOf(eng, 0, "grizzly");
        Assert.True(h >= 0, "setup: a grizzly in hand");
        var before = eng.State.Battlefield.ToHashSet();
        TestHelpers.Cast(eng, 0, h);
        TestHelpers.ResolveAll(eng);
        int g2 = eng.State.Battlefield.Single(id => !before.Contains(id));
        Assert.Equal(2, PT(eng, g2).Item1, "611.2c: a later creature is not in the locked set");
        Check(eng);
        // Ablation: the same entry read with a live selector (the static path) would affect it, so the assertion above would fail.
        var live = entry with { Origin = null, AffectedIds = null };
        Assert.True(EffectHooks.EntryAppliesTo(live, eng.State.Objects[g2], eng.State, eng.Cards),
            "ablation: a live 'creatures you control' selector includes the later creature (the test fails under it)");
    }

    // ------------------------------------------------------------------ grantKeyword (layer 6)
    [MtgTest]
    public static void Test_B2_GrantKeyword_TargetGainsFlying_UntilEndOfTurn()
    {
        var eng = Game(9207, new[] { ("zorvax_wingsmith", 8), ("grizzly", 8) });
        int ws = TestHelpers.SetupCreature(eng, 0, "zorvax_wingsmith");
        int g = TestHelpers.SetupCreature(eng, 0, "grizzly");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ws, target: g), "wingsmith");
        TestHelpers.ResolveAll(eng);
        Assert.True(EffectHooks.HasKeyword(eng.State.Objects[g], Keywords.Flying, eng.State, eng.Cards), "flying granted");
        Check(eng);
        NextMain(eng, 1);
        Assert.False(EffectHooks.HasKeyword(eng.State.Objects[g], Keywords.Flying, eng.State, eng.Cards), "expired at cleanup");
        Check(eng);
    }

    // ------------------------------------------------------------------ gain control: persists without its source; 613.7b; 602.5b
    [MtgTest]
    public static void Test_B2_GainControl_PersistsAfterSource_LaterTimestampWins_OncePerTurnKept()
    {
        var eng = Game(9208, new[] { ("zorvax_tyrant", 16) }, new[] { ("forest", 24), ("zorvax_harp", 8), ("zorvax_thief", 8) }, turn: 8);
        int harp = TestHelpers.SetupCreature(eng, 1, "zorvax_harp");
        int thief = TestHelpers.SetupCreature(eng, 1, "zorvax_thief");
        int ty = TestHelpers.SetupCreature(eng, 0, "zorvax_tyrant");
        NextMain(eng, 1);
        NextMain(eng, 0); // P1 tapped nothing on its last turn: its lands are untapped now
        int turn = eng.State.TurnNumber;
        Mana(eng, 0);
        Prio(eng, 1);
        TestHelpers.TapAllLands(eng, 1); // P1 floats mana for the whole main phase
        Must(Act(eng, 1, harp), "P1: harp, once each turn, at instant speed");
        TestHelpers.ResolveAll(eng);
        Must(Act(eng, 0, ty, target: harp), "P0: tyrant ({3}, sacrifice) gains control of harp indefinitely");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(ty), "tyrant was sacrificed as a cost");
        Assert.Equal(0, Ctl(eng, harp), "113.7a: the control effect exists without its source");
        var e1 = eng.State.ContinuousEffects.Single(e => e.Origin == "resolution");
        Assert.True(e1.Node == "setController" && e1.ControllerPlayer == 0 && e1.Duration == "indefinite", "resolved controller (113.7a), indefinite");
        var r = Act(eng, 0, harp);
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("602.5b"), "602.5b: the once-each-turn use P1 made still counts for P0: " + r.Rejection?.Reason);
        Check(eng);
        Prio(eng, 1);
        Must(Act(eng, 1, thief, target: harp), "P1: thief takes harp back until end of turn");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, Ctl(eng, harp), "613.7b: the later control effect wins");
        Check(eng);
        NextMain(eng, 1);
        Assert.Equal(0, Ctl(eng, harp), "cleanup ended the thief's effect; the indefinite one remains (persisted past its source)");
        Assert.True(eng.State.TurnNumber > turn && eng.State.ContinuousEffects.Count(e => e.Origin == "resolution") == 1, "one entry left");
        Check(eng);
    }

    // ------------------------------------------------------------------ 302.6 / 602.5a after gain control
    [MtgTest]
    public static void Test_B2_GainControl_302_6_SickUntilNewControllersTurn()
    {
        var eng = Game(9209, new[] { ("zorvax_tyrant", 16) }, new[] { ("forest", 24), ("zorvax_squire", 16) }, turn: 8);
        int sq = TestHelpers.SetupCreature(eng, 1, "zorvax_squire");
        int ty = TestHelpers.SetupCreature(eng, 0, "zorvax_tyrant");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, ty, target: sq), "tyrant");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, Ctl(eng, sq), "P0 controls the squire");
        var r = Act(eng, 0, sq);
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("302.6"), "302.6: not under P0's control since P0's turn began: " + r.Rejection?.Reason);
        Check(eng);
        NextMain(eng, 1);
        Assert.False(Avail(eng, 1, sq), "the owner no longer controls it");
        NextMain(eng, 0);
        Assert.True(Avail(eng, 0, sq), "P0's next turn: controlled continuously since it began");
        Check(eng);
    }

    // ------------------------------------------------------------------ §7: layer-2 dependency with a locked entry, and its ablation
    private const string StaticCo = "{\"id\":\"zb_co\",\"oracleId\":\"zb_co\",\"name\":\"zb_co\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
        + "\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"static\",\"static\":\"setController\",\"target\":\"otherCreaturesYouControl\",\"duration\":\"indefinite\",\"player\":\"opponent\"}]}";
    private static readonly MethodInfo LayerEntriesFor = typeof(EffectHooks).GetMethod("LayerEntriesFor", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo PrintedTypes = typeof(EffectHooks).GetMethod("PrintedTypes", BindingFlags.NonPublic | BindingFlags.Static)!;

    [MtgTest]
    public static void Test_B2_Layer2_LockedEntry_DependencyOrder_WithAblation()
    {
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Db().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + StaticCo + "]}").All) merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 9210, Cards = db, Decklists = new List<List<string>> {
            TestHelpers.Deck(("forest", 24), ("grizzly", 8), ("zb_co", 8)), TestHelpers.Deck(("forest", 24), ("zorvax_thief", 16)) } });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int g = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int thief = TestHelpers.SetupCreature(eng, 1, "zorvax_thief");
        TestHelpers.SetupCreature(eng, 0, "zb_co"); // static: P0's other creatures are controlled by P0's opponent (layer 2, reads controller)
        NextMain(eng, 1);
        Mana(eng, 1);
        Must(Act(eng, 1, thief, target: g), "thief: gain control of the grizzly (locked layer-2 entry, later timestamp)");
        TestHelpers.ResolveAll(eng);
        Check(eng);
        var s = eng.State; var o = s.Objects[g];
        var printed = (List<string>)PrintedTypes.Invoke(null, new object[] { o, s, db })!;
        var list = (List<ContinuousEffectEntry>)LayerEntriesFor.Invoke(null, new object[] { o, 2, o.ControllerIndex, printed, s, db })!;
        Assert.Equal(2, list.Count, "both layer-2 entries apply to the grizzly");
        var stat = list.Single(e => e.Origin == null); var locked = list.Single(e => e.Origin == "resolution");
        Assert.True(stat.Timestamp < locked.Timestamp, "setup: the static is older");
        Assert.True(list[0] == locked && list[1] == stat,
            "613.8a: the static's set depends on control (it reads controller), the locked entry's does not (611.2c), so the locked entry applies first despite its later timestamp");
        Assert.Equal(1, Ctl(eng, g), "P1 controls it");
        // Ablation (walkthrough §7): declare the locked entry as reading controller. Each then depends on the other: a loop, so
        // timestamp order (613.8b) puts the static first, and the dependency assertion above fails.
        var keys = list.Select((e, i) => EffectHooks.OpKeyFor(e, i, 2)).ToList();
        Assert.True(!keys[0].ReadsController && !keys[0].ReadsTypes && keys[0].WritesController && keys[1].ReadsController, "the keys as built");
        Assert.True(EffectHooks.DependencyOrder(keys).SequenceEqual(new[] { 0, 1 }), "real keys: locked first");
        var ablated = keys.Select((k, i) => i == 0 ? k with { ReadsController = true } : k).ToList();
        Assert.True(EffectHooks.DependencyOrder(ablated).SequenceEqual(new[] { 1, 0 }), "ablation: the static goes first, the dependency test fails");
    }
}

/// <summary>0.3.2 fix of a B1 bug found in B2 verification: a generic activated ability (here a creature's mana ability, which
/// B2 routes to the generic path) is removed by a layer-6 removeAllAbilities (613.1f). Kept out of LayerTests so the A2 order
/// gate's observed scenario set is unchanged.</summary>
public static class ActivatedB2FixTests
{
    [MtgTest]
    public static void Test_B2Fix_Humility_RemovesGenericActivatedAbility_613_1f()
    {
        var db = LayerTests.Overlay(LayerTests.Hum(), LayerTests.Dork());
        var eng = LayerTests.Fresh2P(db, TestHelpers.Deck(("forest", 24), ("plains", 8), ("t_hum", 4), ("t_dork", 4)), LayerTests.OppForestDeck(), 905);
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        int dork = TestHelpers.SetupCreature(eng, 0, "t_dork");
        Assert.True(db.Get("t_dork").Produces == null && db.Get("t_dork").Activated?[0].IsManaAbility == true, "the dork is a generic mana ability");
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest p0 && p0.PlayerIndex == 0, 1500); // P0's next turn: the dork is not sick
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.False(pr.Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == dork),
            "613.1f: Humility removes the dork's activated ability (layer 6)");
        string h = GameSerialization.StateHash(eng.State); int n = eng.Log.Count;
        Assert.False(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, dork, 0)).Ok, "submitting it is rejected");
        Assert.True(h == GameSerialization.StateHash(eng.State) && n == eng.Log.Count, "and nothing changed");
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equals live state");
    }
}
