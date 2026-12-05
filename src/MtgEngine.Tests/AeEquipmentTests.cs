using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>Slice AE (0.3.5, ruling f6ebf39): Artifacts + Equipment. Scenario ids (E1-E12, L1) are the walkthrough's test plan
/// (docs/walkthroughs/2026-11-20-ae-artifacts-equipment.md §8). Every scenario calls ValidateState and asserts replay-from-log
/// equality (ActivatedAbilityTests.Check). Ablations use the internal seams TestAttachAblation / EffectHooks.TestNoAttachTimestamp.</summary>
public static class AeEquipmentTests
{
    // ------------------------------------------------------------------ cards (v0.8)
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string Each = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string OtherMine = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"other\":true,\"types\":[\"Creature\"]}";

    private static string Equipment(string id, string statics, string extraAbilities = "", string equipCost = "{1}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
           + "\"abilities\":[" + statics + (statics.Length > 0 ? "," : "")
           + "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"" + equipCost + "\"}]}" + extraAbilities + "]}";
    private static string HostPT(int p, int t) => "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + Host + ",\"power\":" + p + ",\"toughness\":" + t + ",\"duration\":\"whileSourceRemains\"}";
    private static string HostKw(string kw) => "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"affected\":" + Host + ",\"keyword\":\"" + kw + "\",\"duration\":\"whileSourceRemains\"}";
    private static string Static(string node, string affected, string extra)
        => "{\"kind\":\"static\",\"static\":\"" + node + "\",\"affected\":" + affected + extra + ",\"duration\":\"whileSourceRemains\"}";
    private static string Creature(string id, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],"
           + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    internal static readonly string[] Cards =
    {
        Equipment("ae_blade", HostPT(2, 0) + "," + HostKw("trample")),                                    // +2/+0 and trample
        Equipment("ae_wings", HostKw("flying")),                                                        // flying
        Equipment("ae_charm", HostPT(1, 1), ",{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],"
            + "\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}"),                 // equip + "sacrifice: gain 1"
        "{\"id\":\"ae_archive\",\"oracleId\":\"ae_archive\",\"name\":\"ae_archive\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
            + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"},{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],"
            + "\"effects\":[{\"node\":\"draw\",\"count\":2,\"target\":" + You + "}]}]}",                       // Hedron Archive shape
        "{\"id\":\"ae_hushall\",\"oracleId\":\"ae_hushall\",\"name\":\"ae_hushall\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
            + "\"abilities\":[" + Static("removeAllAbilities", Each, "") + "]}",                           // layer 6: every creature loses all abilities
        Creature("ae_unmaker", 1, 1, Static("changeTypes", OtherMine, ",\"removeTypes\":[\"Creature\"]")),   // layer 4: my other creatures stop being creatures
        Creature("ae_unmaker0", 0, 0, Static("changeTypes", OtherMine, ",\"removeTypes\":[\"Creature\"]")),  // the same, and dies to 704.5f on entering
    };

    /// <summary>The AE cards alone (the fuzz pool adds them, like BCards).</summary>
    internal static IEnumerable<CardDefinition> Load() => DslLoader.LoadFromJson("{\"schemaVersion\":\"0.8\",\"cards\":[" + string.Join(",", Cards) + "]}").All;
    internal static string[] Ids => Load().Select(d => d.Id).ToArray();

    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in D1SbaLoopTests.Db().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.8\",\"cards\":[" + string.Join(",", Cards) + "]}").All)
        {
            Assert.True(d.Supported, "setup: " + d.Id + " loads (" + d.UnsupportedReason + ")");
            merged[d.Id] = d;
        }
        return _db = new CardDatabase(merged.Values);
    }

    private static GameEngine Game(ulong seed, (string, int)[] mine, (string, int)[]? opp = null)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>>
            {
                TestHelpers.Deck(new[] { ("forest", 22) }.Concat(mine).ToArray()),
                TestHelpers.Deck(new[] { ("forest", 22) }.Concat(opp ?? new[] { ("grizzly", 16) }).ToArray()),
            },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        return eng;
    }

    private static GameObject Obj(GameEngine eng, int id) => eng.State.Objects[id];
    private static int? HostId(GameEngine eng, int id) => EffectHooks.HostOf(Obj(eng, id), eng.State)?.Id;
    private static (int p, int t) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(Obj(eng, id), eng.State, eng.Cards);
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(Obj(eng, id), kw, eng.State, eng.Cards);
    private static List<AttachedEvent> Attaches(GameEngine eng) => eng.Log.OfType<AttachedEvent>().ToList();

    /// <summary>Equip `eq` to `host` (P0) and resolve: one AttachedEvent "equip".</summary>
    private static void Equip(GameEngine eng, int p, int eq, int host, int idx = 0)
    {
        NextMain(eng, p); // untapped lands (setup casts tap them all)
        Mana(eng, p);
        Must(Act(eng, p, eq, idx, target: host), "equip");
        TestHelpers.ResolveAll(eng);
    }

    // ------------------------------------------------------------------ E1: artifact permanent spell, sacrifice ~
    [MtgTest]
    public static void Test_AE_E1_Artifact_CastsAndSacrificeDraws()
    {
        var eng = Game(9701, new[] { ("ae_archive", 16) });
        int a = TestHelpers.SetupCreature(eng, 0, "ae_archive");
        Assert.True(eng.State.Battlefield.Contains(a), "608.3: the artifact spell entered the battlefield");
        Assert.False(EffectHooks.IsCreatureDerived(Obj(eng, a), eng.State, eng.Cards), "a noncreature artifact");
        int hand = eng.State.Players[0].Hand.Count();
        Assert.True(Avail(eng, 0, a), "302.6: {T} on a noncreature artifact the turn it entered");
        Must(Act(eng, 0, a), "activate: {1}, {T}, sacrifice");
        Assert.False(eng.State.Battlefield.Contains(a), "sacrificed as a cost (701.21a)");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand + 2, eng.State.Players[0].Hand.Count(), "drew two from a gone source (113.7a)");
        Check(eng);
    }

    // ------------------------------------------------------------------ E2: equip, P/T and trample in combat
    [MtgTest]
    public static void Test_AE_E2_Equip_BonusAndKeywordInCombat()
    {
        var eng = Game(9702, new[] { ("ae_blade", 8), ("grizzly", 8) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Assert.Equal(null, HostId(eng, blade), "301.5b: Equipment enters unattached");
        Equip(eng, 0, blade, bear);
        var at = Attaches(eng).Single();
        Assert.True(at.NewHost == new Target(TargetType.Permanent, bear) && at.OldHost == null && at.Reason == "equip" && at.CauseStackId != null, "one equip AttachedEvent");
        Assert.Equal(at.Seq, Obj(eng, blade).AttachTimestamp, "613.7e: the attach is its new timestamp");
        Assert.Equal((4, 2), PT(eng, bear), "+2/+0 (layer 7c)");
        Assert.True(Has(eng, bear, "trample"), "trample (layer 6)");
        NextMain(eng, 0);
        var dar = TestHelpers.SetupAttack(eng, 0);
        int life = eng.State.Players[1].Life;
        Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(bear, 1)))), "attack");
        TestHelpers.FinishCombat(eng, _ => ImmutableArray<BlockAssignment>.Empty);
        Assert.Equal(life - 4, eng.State.Players[1].Life, "combat damage reads the equipped power");
        Check(eng);
    }

    // ------------------------------------------------------------------ E3: sorcery timing
    [MtgTest]
    public static void Test_AE_E3_Equip_SorceryTimingOnly()
    {
        var eng = Game(9703, new[] { ("ae_blade", 8), ("grizzly", 8) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        NextMain(eng, 0);
        Mana(eng, 0);
        Assert.True(Avail(eng, 0, blade), "main phase, empty stack: equip is offered");
        // Opponent's turn: not offered (602.5d), and a direct submission is refused.
        NextMain(eng, 1);
        var pr = Prio(eng, 1);
        Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 1, PriorityActionType.Pass)), "opponent passes");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is PriorityActionRequest p0 && p0.PlayerIndex == 0)
        {
            Assert.False(p0.Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == blade), "602.5d: not offered on the opponent's turn");
            var r = eng.SubmitDecision(new PriorityActionResponse(p0.RequestId, 0, PriorityActionType.ActivateAbility, blade, 0));
            Assert.False(r.Ok, "602.5d: refused on the opponent's turn");
        }
        // With a non-empty stack in my own main phase: not offered.
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, blade, target: bear), "equip once (on the stack)");
        Assert.False(Prio(eng, 0).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == blade), "602.5d: not with a non-empty stack");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(bear, HostId(eng, blade), "the first activation resolved");
        Check(eng);
    }

    // ------------------------------------------------------------------ E4: 608.2b target recheck (301.5b control)
    private static GameEngine E4(GameEngine.AttachAblation abl)
    {
        var eng = Game(9704, new[] { ("ae_blade", 8), ("grizzly", 8) }, new[] { ("zorvax_thief", 16) });
        int thief = TestHelpers.SetupCreature(eng, 1, "zorvax_thief");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        NextMain(eng, 0);
        Mana(eng, 0);
        eng.TestAttachAblation = abl;
        Must(Act(eng, 0, blade, target: bear), "equip on the stack");
        var pr = Prio(eng, 0);
        Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.Pass)), "P0 passes");
        Mana(eng, 1);
        Must(Act(eng, 1, thief, target: bear), "in response: the thief steals the bear");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, EffectHooks.DerivedController(Obj(eng, bear), eng.State, eng.Cards), "the bear is the opponent's now");
        return eng;
    }

    [MtgTest]
    public static void Test_AE_E4_Equip_TargetChangedControl_Fizzles()
    {
        var eng = E4(GameEngine.AttachAblation.None);
        int blade = eng.State.Battlefield.First(id => Obj(eng, id).DefinitionId == "ae_blade");
        Assert.Equal(0, Attaches(eng).Count, "608.2b: not a creature you control at resolution: no attach");
        Assert.Equal(null, HostId(eng, blade), "still unattached");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Fizzle), "the equip ability didn't resolve");
        Check(eng);
    }

    [MtgTest]
    public static void Test_AE_E4_Ablation_NoRecheck_AttachesToOpponentsCreature()
    {
        var eng = E4(GameEngine.AttachAblation.NoEquipTargetRecheck);
        int blade = eng.State.Battlefield.First(id => Obj(eng, id).DefinitionId == "ae_blade");
        Assert.True(HostId(eng, blade) != null, "ablation: without the recheck the Equipment attaches to the opponent's creature");
    }

    // ------------------------------------------------------------------ E5: 701.3b, re-equip to the current host
    private static GameEngine E5(GameEngine.AttachAblation abl)
    {
        var eng = Game(9705, new[] { ("ae_blade", 6), ("grizzly", 6), ("ae_hushall", 6) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Equip(eng, 0, blade, bear);                                  // T2: trample
        TestHelpers.SetupCreature(eng, 0, "ae_hushall");             // T3: every creature loses all abilities
        Assert.False(Has(eng, bear, "trample"), "the later remover wins (613.7)");
        NextMain(eng, 0);
        eng.TestAttachAblation = abl;
        Equip(eng, 0, blade, bear);                                  // re-equip to the same creature
        return eng;
    }

    [MtgTest]
    public static void Test_AE_E5_ReequipSameHost_DoesNothing()
    {
        var eng = E5(GameEngine.AttachAblation.None);
        int blade = eng.State.Battlefield.First(id => Obj(eng, id).DefinitionId == "ae_blade");
        int bear = HostId(eng, blade)!.Value;
        Assert.Equal(1, Attaches(eng).Count, "701.3b: no second AttachedEvent");
        Assert.Equal(Attaches(eng)[0].Seq, Obj(eng, blade).AttachTimestamp, "no new timestamp");
        Assert.False(Has(eng, bear, "trample"), "trample stays removed");
        Check(eng);
    }

    [MtgTest]
    public static void Test_AE_E5_Ablation_AlwaysAttach_TrampleReturns()
    {
        var eng = E5(GameEngine.AttachAblation.ReattachSameHost);
        int blade = eng.State.Battlefield.First(id => Obj(eng, id).DefinitionId == "ae_blade");
        Assert.True(Has(eng, HostId(eng, blade)!.Value, "trample"), "ablation: a new timestamp puts the grant after the remover");
    }

    // ------------------------------------------------------------------ E6: 613.7e
    private static bool E6(bool ablate)
    {
        var eng = Game(9706, new[] { ("ae_wings", 6), ("grizzly", 6), ("ae_hushall", 6) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int wings = TestHelpers.SetupCreature(eng, 0, "ae_wings");  // T0 (entry)
        TestHelpers.SetupCreature(eng, 0, "ae_hushall");            // T1: loses all abilities
        NextMain(eng, 0);
        Equip(eng, 0, wings, bear);                                 // T2
        EffectHooks.TestNoAttachTimestamp = ablate;
        try
        {
            bool flying = Has(eng, bear, "flying");
            if (!ablate) Check(eng);
            return flying;
        }
        finally { EffectHooks.TestNoAttachTimestamp = false; }
    }

    [MtgTest]
    public static void Test_AE_E6_AttachTimestamp_GrantAfterEarlierRemover() => Assert.True(E6(false), "613.7e: attached after the remover, so the host flies");

    [MtgTest]
    public static void Test_AE_E6_Ablation_EntryTimestamp_NoFlying() => Assert.False(E6(true), "ablation: the entry timestamp puts the grant before the remover");

    // ------------------------------------------------------------------ E7: 704.5n
    private static (GameEngine eng, int blade, int van) E7(GameEngine.AttachAblation abl)
    {
        var eng = Game(9707, new[] { ("ae_blade", 6), ("zd_vanilla", 6), ("ae_unmaker", 6) }, new[] { ("zorvax_archer", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        int van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Equip(eng, 0, blade, van);
        Assert.Equal((3, 1), PT(eng, van), "equipped 1/1 is 3/1");
        eng.TestAttachAblation = abl;
        int unmaker = TestHelpers.SetupCreature(eng, 0, "ae_unmaker"); // my other creatures stop being creatures
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: unmaker), "archer pings the unmaker");
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(unmaker), "the unmaker died; the vanilla is a creature again");
        return (eng, blade, van);
    }

    [MtgTest]
    public static void Test_AE_E7_HostStopsBeingCreature_Unattached()
    {
        var (eng, blade, van) = E7(GameEngine.AttachAblation.None);
        var un = Attaches(eng).Single(a => a.NewHost == null);
        Assert.True(un.Reason == "sba 704.5n" && un.OldHost == new Target(TargetType.Permanent, van) && un.CauseStackId == null, "704.5n unattach");
        int i = eng.Log.ToList().IndexOf(un);
        Assert.True(eng.Log[i - 1] is StateBasedActionsEvent m && m.Actions[0].Rule == "704.5n" && m.Actions[0].ObjectId == blade,
            "the marker lists the unattach first, and it is the batch's first member event");
        Assert.True(eng.State.Battlefield.Contains(blade), "704.5n: it stays on the battlefield");
        Assert.Equal(null, HostId(eng, blade), "unattached");
        Assert.Equal((1, 1), PT(eng, van), "a creature again, no bonus");
        Check(eng);
    }

    [MtgTest]
    public static void Test_AE_E7_Ablation_No704_5n_BonusReturns()
    {
        var (eng, blade, van) = E7(GameEngine.AttachAblation.NoSba704_5n);
        Assert.Equal(van, HostId(eng, blade), "ablation: still attached");
        Assert.Equal((3, 1), PT(eng, van), "ablation: the bonus comes back when the host is a creature again");
    }

    // ------------------------------------------------------------------ E8: LKI and a host that dies
    [MtgTest]
    public static void Test_AE_E8_EquippedCreatureDies_LkiIncludesBonus_NoEvent()
    {
        var eng = Game(9708, new[] { ("ae_blade", 8), ("zd_vanilla", 8) }, new[] { ("zorvax_archer", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        int van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Equip(eng, 0, blade, van);
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: van), "1 damage to the equipped 3/1");
        TestHelpers.ResolveAll(eng);
        var mv = eng.Log.OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == van);
        Assert.True(mv.NewObject.Zone == Zone.Graveyard && mv.LastKnown.Power == 3 && mv.LastKnown.Toughness == 1, "603.10a: LKI includes the Equipment's +2/+0");
        Assert.True(eng.State.Battlefield.Contains(blade), "the Equipment stays");
        Assert.Equal(null, HostId(eng, blade), "701.3d: unattached");
        Assert.Equal(1, Attaches(eng).Count, "no 704.5n event for a host that left (v06 §12.10)");
        Assert.Equal(new Target(TargetType.Permanent, van), Obj(eng, blade).AttachedTo, "the stale id stays");
        Check(eng);
    }

    // ------------------------------------------------------------------ E9: unattach + a paused move in one check, both orders
    [MtgTest]
    public static void Test_AE_E9_UnattachAndPausedMove_OneBatch_BothOrders()
    {
        foreach (bool restFirst in new[] { true, false })
        {
            var eng = Game(restFirst ? 9709UL : 9719UL, new[] { ("ae_blade", 4), ("zd_vanilla", 4), ("zorvax_rest", 4), ("zorvax_hush", 4), ("ae_unmaker0", 4) });
            int van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
            int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
            Equip(eng, 0, blade, van);
            TestHelpers.SetupCreature(eng, 0, "zorvax_rest");   // dies -> exile instead
            TestHelpers.SetupCreature(eng, 0, "zorvax_hush");   // dies -> hand instead
            NextMain(eng, 0);
            int hand0 = TestHelpers.HandCardOf(eng, 0, "ae_unmaker0");
            if (hand0 < 0) { TestHelpers.DrawUntilHas(eng, 0, "ae_unmaker0", 1); TestHelpers.GoToMainFor(eng, 0); hand0 = TestHelpers.HandCardOf(eng, 0, "ae_unmaker0"); }
            Mana(eng, 0);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                TestHelpers.Cast(eng, 0, hand0);
                ReplacementOrderRequest? ror = null;
                for (int i = 0; i < 50 && ror == null; i++)
                {
                    if (eng.Pending is ReplacementOrderRequest r) { ror = r; break; }
                    if (eng.Pending is PriorityActionRequest pr) Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)), "pass");
                    else TestHelpers.AutoHandleNonPriority(eng);
                }
                Assert.NotNull(ror);
                var marker = eng.Log.OfType<StateBasedActionsEvent>().Last();
                Assert.True(marker.Actions.Length == 2 && marker.Actions[0].Rule == "704.5n" && marker.Actions[0].ObjectId == blade && marker.Actions[1].Rule == "704.5f",
                    "one check: the unattach, then the 0/0's move");
                var un = Attaches(eng).Where(a => a.NewHost == null).ToList();
                Assert.True(un.Count == 1 && un[0].Seq > marker.Seq, "the unattach is logged before the pause");
                Check(eng);
                var bySrc = ror!.CandidateReplacementIds.ToDictionary(id => eng.State.ReplacementEffects.First(e => e.Id == id).SourceDefId);
                var order = restFirst ? ImmutableArray.Create(bySrc["zorvax_rest"], bySrc["zorvax_hush"]) : ImmutableArray.Create(bySrc["zorvax_hush"], bySrc["zorvax_rest"]);
                Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order)), "order");
                TestHelpers.ResolveAll(eng);
                Assert.Equal(1, Attaches(eng).Count(a => a.NewHost == null), "resume runs only the move remainder: no second unattach");
                Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.DefinitionId == "ae_unmaker0" && m.NewObject.Zone == (restFirst ? Zone.Exile : Zone.Hand)),
                    $"restFirst={restFirst}: the chosen replacement applied");
                Assert.Equal(null, HostId(eng, blade), "unattached");
                Assert.Equal((1, 1), PT(eng, van), "the vanilla is a creature again, unequipped");
                Check(eng);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }
    }

    // ------------------------------------------------------------------ E10: 301.5d, the host changes control
    [MtgTest]
    public static void Test_AE_E10_HostChangesControl_StaysAttached()
    {
        var eng = Game(9710, new[] { ("ae_blade", 8), ("grizzly", 8) }, new[] { ("zorvax_thief", 16) });
        int thief = TestHelpers.SetupCreature(eng, 1, "zorvax_thief");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Equip(eng, 0, blade, bear);
        NextMain(eng, 1);
        Mana(eng, 1);
        Must(Act(eng, 1, thief, target: bear), "steal the equipped bear");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, EffectHooks.DerivedController(Obj(eng, bear), eng.State, eng.Cards), "the bear is the opponent's");
        Assert.Equal(bear, HostId(eng, blade), "301.5d: still attached");
        Assert.Equal((4, 2), PT(eng, bear), "the bonus follows the creature");
        Assert.False(Prio(eng, 1).Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == blade), "only the Equipment's controller may equip");
        Check(eng);
    }

    // ------------------------------------------------------------------ E11: the Equipment leaves with equip on the stack
    [MtgTest]
    public static void Test_AE_E11_EquipmentLeaves_EquipDoesNothing()
    {
        var eng = Game(9711, new[] { ("ae_charm", 8), ("grizzly", 8) });
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int charm = TestHelpers.SetupCreature(eng, 0, "ae_charm");
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, charm, 0, target: bear), "equip on the stack");
        Must(Act(eng, 0, charm, 1), "hold priority: sacrifice it (gain 1)");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, Attaches(eng).Count, "nothing to attach (the source left): no event");
        Assert.False(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Fizzle), "the target was legal: it resolved, doing nothing");
        Check(eng);
    }

    // ------------------------------------------------------------------ E12: 400.7, the host returns as a new object
    [MtgTest]
    public static void Test_AE_E12_HostReturns_NewObjectNotEquipped()
    {
        var eng = Game(9712, new[] { ("ae_blade", 6), ("zd_vanilla", 6), ("zorvax_hush", 6) }, new[] { ("zorvax_archer", 16) });
        int archer = TestHelpers.SetupCreature(eng, 1, "zorvax_archer");
        TestHelpers.SetupCreature(eng, 0, "zorvax_hush");   // dies -> hand instead
        int van = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        int blade = TestHelpers.SetupCreature(eng, 0, "ae_blade");
        Equip(eng, 0, blade, van);
        NextMain(eng, 1);
        Must(Act(eng, 1, archer, target: van), "kill it: it returns to hand");
        TestHelpers.ResolveAll(eng);
        int back = TestHelpers.SetupCreature(eng, 0, "zd_vanilla");
        Assert.True(back != van, "400.7: a new object");
        Assert.Equal(null, HostId(eng, blade), "the Equipment is not attached to the new object");
        Assert.Equal((1, 1), PT(eng, back), "no bonus");
        Check(eng);
    }

    // ------------------------------------------------------------------ T1: equipNeedsEquipmentSubtype ablation
    /// <summary>T1 (ruling edb1cc6). The constraint is load-bearing: with it deleted from the tables, the checker accepts a
    /// Creature carrying equip (a card whose equip could never attach anything, the silent no-op the loader must not admit).</summary>
    [MtgTest]
    public static void Test_AE_T1_EquipNeedsEquipmentSubtype_Ablation()
    {
        string card = "{\"id\":\"x_eqcre\",\"oracleId\":\"x_eqcre\",\"name\":\"x_eqcre\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]}";
        using var doc = System.Text.Json.JsonDocument.Parse(card);
        var live = V06Checker.Check(doc.RootElement, minor: 8);
        Assert.True(!live.Supported && live.Cause == RejectionCauses.Constraint && live.Reason == "constraint equipNeedsEquipmentSubtype", "live: " + live.Reason);
        var t = V06Tables.Default with { Constraints = V06Tables.Default.Constraints.Where(c => c.Id != "equipNeedsEquipmentSubtype").ToArray() };
        var ablated = V06Checker.Check(doc.RootElement, t, minor: 8);
        Assert.True(ablated.Supported, "ablation: without the constraint the Creature with equip is accepted (" + ablated.Reason + ")");
        // The Equipment subtype satisfies it.
        using var ok = System.Text.Json.JsonDocument.Parse(card.Replace("\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,", "\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"));
        Assert.True(V06Checker.Check(ok.RootElement, minor: 8).Supported, "an Equipment with equip is accepted");
    }

    // ------------------------------------------------------------------ L1: loader rows
    [MtgTest]
    public static void Test_AE_L1_LoaderRows()
    {
        string Doc(string v, params string[] cards) => "{\"schemaVersion\":\"" + v + "\",\"cards\":[" + string.Join(",", cards) + "]}";
        var ok = DslLoader.LoadFromJson(Doc("0.8", Cards));
        foreach (var d in ok.All) Assert.True(d.Supported, d.Id + " loads: " + d.UnsupportedReason);
        Assert.Equal("Artifact", string.Join(",", ok.Get("ae_blade").Types!), "single-type Artifact");
        Assert.Equal(CardEffect.Attach, ok.Get("ae_blade").Activated![0].Effects[0].Effect, "equip expands to one activated attach");
        Assert.Equal("sorcery", ok.Get("ae_blade").Activated![0].Timing, "702.6a: as a sorcery");

        void Rejected(string v, string card, string id, string reasonPart, string cause)
        {
            var d = DslLoader.LoadFromJson(Doc(v, card)).Get(id);
            Assert.False(d.Supported, id + " must not load");
            Assert.True((d.UnsupportedReason ?? "").Contains(reasonPart), id + ": reason '" + d.UnsupportedReason + "' names " + reasonPart);
            Assert.Equal(cause, d.UnsupportedCause, id + " cause");
        }
        string Eq(string id, string abilities) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"abilities\":[" + abilities + "]}";
        Rejected("0.8", Eq("x_setpt", Static("setPT", Host, ",\"power\":2,\"toughness\":2")), "x_setpt", "affecting the equipped creature not implemented", RejectionCauses.Unimplemented);
        Rejected("0.8", Eq("x_types", Static("changeTypes", Host, ",\"addSubtypes\":[\"Zombie\"]")), "x_types", "affecting the equipped creature not implemented", RejectionCauses.Unimplemented);
        Rejected("0.8", Eq("x_lw", "{\"kind\":\"keyword\",\"keyword\":\"livingWeapon\"}"), "x_lw", "livingWeapon", RejectionCauses.Unimplemented);
        Rejected("0.8", Eq("x_rc", "{\"kind\":\"keyword\",\"keyword\":\"reconfigure\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}]}"), "x_rc", "reconfigure", RejectionCauses.Unimplemented);
        Rejected("0.8", Eq("x_en", "{\"kind\":\"keyword\",\"keyword\":\"enchant\"}"), "x_en", "enchant", RejectionCauses.Unimplemented);
        // 0.3.33 (ruling 5d9d7e3): these two rows load now (multi-type cards; MultiTypeTests has the rest of the rows).
        Assert.True(DslLoader.LoadFromJson(Doc("0.8", "{\"id\":\"x_den\",\"oracleId\":\"x_den\",\"name\":\"Ancient Den\",\"types\":[\"Artifact\",\"Land\"]}")).Get("x_den").Supported, "x_den (Artifact Land) loads");
        Assert.True(DslLoader.LoadFromJson(Doc("0.8", "{\"id\":\"x_ac\",\"oracleId\":\"x_ac\",\"name\":\"x_ac\",\"manaCost\":\"{2}\",\"types\":[\"Artifact\",\"Creature\"],\"power\":2,\"toughness\":2}")).Get("x_ac").Supported, "x_ac (Artifact Creature) loads");
        // AE fix (0.3.5): a spell body on an Artifact is a Constraint (the tables used to over-promise it; the loader rejected it).
        Rejected("0.8", "{\"id\":\"x_artsp\",\"oracleId\":\"x_artsp\",\"name\":\"x_artsp\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}}", "x_artsp", "constraint spellBodyNotOnArtifact", RejectionCauses.Constraint);
        // T1 (ruling edb1cc6): equip on a card without the Equipment subtype would never do anything (301.5, 701.3b).
        string eqKw = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}";
        Rejected("0.8", "{\"id\":\"x_eqcre\",\"oracleId\":\"x_eqcre\",\"name\":\"x_eqcre\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[" + eqKw + "]}",
            "x_eqcre", "constraint equipNeedsEquipmentSubtype", RejectionCauses.Constraint);
        Rejected("0.8", "{\"id\":\"x_eqsor\",\"oracleId\":\"x_eqsor\",\"name\":\"x_eqsor\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"abilities\":[" + eqKw + "]}",
            "x_eqsor", "constraint equipNeedsEquipmentSubtype", RejectionCauses.Constraint);
        Rejected("0.8", "{\"id\":\"x_eqart\",\"oracleId\":\"x_eqart\",\"name\":\"x_eqart\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"abilities\":[" + eqKw + "]}",
            "x_eqart", "constraint equipNeedsEquipmentSubtype", RejectionCauses.Constraint);
        // Attach on another object (Hammer of Nazahn shape): attachment selector without an engine shape.
        Rejected("0.8", Eq("x_other", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"effects\":[{\"node\":\"attach\",\"attachment\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]},\"to\":{\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}"),
            "x_other", "no engine shape", RejectionCauses.Unimplemented);
        // v0.6-only words: a v0.5 static "equippedCreature" and a v0.5 attach stay rejected both ways (the cross-check runs here).
        string v05 = "{\"id\":\"x_v05\",\"oracleId\":\"x_v05\",\"name\":\"x_v05\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
            + "\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"target\":\"equippedCreature\",\"power\":2,\"toughness\":0,\"duration\":\"whileSourceRemains\"}]}";
        Assert.False(DslLoader.LoadFromJson(Doc("0.5", v05)).Get("x_v05").Supported, "v0.5 equippedCreature is not v0.5 vocabulary");
        string v05a = "{\"id\":\"x_v05a\",\"oracleId\":\"x_v05a\",\"name\":\"x_v05a\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
            + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}],\"timing\":\"sorcery\",\"effects\":[{\"node\":\"attach\",\"attachment\":\"self\",\"to\":\"targetCreatureYouControl\"}]}]}";
        Assert.False(DslLoader.LoadFromJson(Doc("0.5", v05a)).Get("x_v05a").Supported, "v0.5 attach is not v0.5 vocabulary");
        // A v0.5 single-type artifact loads (the type is shared vocabulary).
        string v05art = "{\"id\":\"x_v05art\",\"oracleId\":\"x_v05art\",\"name\":\"x_v05art\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"]}";
        Assert.True(DslLoader.LoadFromJson(Doc("0.5", v05art)).Get("x_v05art").Supported, "v0.5 gains the Artifact type");
    }
}
