using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.36 card batch 1 (ruling 3e2c7b6, walkthrough 2026-12-11 §2-§4): protection (702.16b-f, one test per part, each with
/// its ablation shown failing, and the two 616.1 both-orders tests), shroud (702.18a), "can't be blocked", landwalk (702.14c), granted
/// ward (702.21a) and "each colour outside your commander's identity" (INT-21). Every scenario ends with ValidateState and
/// replay-from-log equality (CostModifierTests.Finish).</summary>
public static class B1ProtectionTests
{
    internal const string V = "0.25";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string YourCreatures = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string CreatureYouControl = "{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    private static string Prot(params string[] cs) => "{\"kind\":\"keyword\",\"keyword\":\"protection\",\"from\":{\"colors\":[" + string.Join(",", cs.Select(c => "\"" + c + "\"")) + "]}}";
    private static string Grant(string kw, string affected, string extra = "")
        => "{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"" + kw + "\"" + extra + ",\"affected\":" + affected + ",\"duration\":\"whileSourceRemains\"}";
    internal static string EquipAbility(string cost) => Equip(cost);
    private static string Equip(string cost) => "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"" + cost + "\"}]}";
    private static string Card(string id, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[" + types + "]," + body + "}";
    internal static string CreatureCard(string id, int p, int t, string abilities = "", string colors = "", string keywords = "", string subtypes = "\"Bear\"") => Creature(id, p, t, abilities, colors, keywords, subtypes);
    internal static string EquipmentCard(string id, string abilities, string colors = "") => Equipment(id, abilities, colors);
    private static string Creature(string id, int p, int t, string abilities = "", string colors = "", string keywords = "", string subtypes = "\"Bear\"")
        => Card(id, "\"Creature\"", "\"subtypes\":[" + subtypes + "],\"power\":" + p + ",\"toughness\":" + t
            + (colors != "" ? ",\"colors\":[\"" + colors + "\"]" : "") + (keywords != "" ? ",\"keywords\":[" + keywords + "]" : "")
            + (abilities != "" ? ",\"abilities\":[" + abilities + "]" : ""));
    private static string Equipment(string id, string abilities, string colors = "")
        => Card(id, "\"Artifact\"", "\"subtypes\":[\"Equipment\"]" + (colors != "" ? ",\"colors\":[\"" + colors + "\"]" : "") + ",\"abilities\":[" + abilities + "]");
    private static string Kill(string id, string color)
        => Card(id, "\"Instant\"", "\"colors\":[\"" + color + "\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":" + TargetCreature + "}]}");
    private const string Rolls = "{\"on\":\"rollsDice\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}}";
    private static string DamageSelfOnRoll(int n) => "{\"kind\":\"triggered\",\"trigger\":" + Rolls + ",\"effects\":[{\"node\":\"damage\",\"amount\":" + n + ",\"target\":{\"self\":true}}]}";

    internal static readonly string Hoh = Creature("b1_hoh", 2, 2, Prot("B"), "W");                     // Hand of Honor's shape
    internal static readonly string BlackKill = Kill("b1_blackkill", "B"), RedKill = Kill("b1_redkill", "R");
    internal static readonly string Pinger = Creature("b1_pinger", 1, 1, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":" + TargetCreature + "}]}", "B");
    internal static readonly string RedSelf = Creature("b1_redself", 2, 4, Prot("R") + "," + DamageSelfOnRoll(3), "R");
    internal static readonly string RedMend = Creature("b1_redmend", 2, 4, Prot("R") + "," + DamageSelfOnRoll(3)
        + ",{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"gainLife\",\"amount\":2},\"duration\":\"indefinite\"}", "R");
    internal static readonly string RedShield = Creature("b1_redshield", 2, 4, Prot("R") + "," + DamageSelfOnRoll(3)
        + ",{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"preventDamage\",\"amount\":1,\"target\":\"self\"},\"duration\":\"indefinite\"}", "R");
    private static string EnterAttach(string to) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":" + to + "}]}";
    internal static readonly string BlackMaul = Equipment("b1_blackmaul", EnterAttach(CreatureYouControl) + "," + Equip("{3}"), "B");
    internal static readonly string BlackBlade = Equipment("b1_blackblade", Equip("{0}"), "B");
    internal static readonly string Memorial = Card("b1_memorial", "\"Artifact\"", "\"keywords\":[\"flash\"],\"abilities\":["
        + Grant("protection", YourCreatures, ",\"from\":{\"colors\":[\"B\",\"R\"]}") + "]");
    internal static readonly string Bear = Creature("b1_bear", 2, 2, colors: "G"), BlackBear = Creature("b1_blackbear", 2, 2, colors: "B");
    internal static readonly string Greaves = Equipment("b1_greaves", Grant("haste", Host) + "," + Grant("shroud", Host) + "," + Equip("{0}"));
    internal static readonly string Regalia = Equipment("b1_regalia", Grant("ward", Host, ",\"cost\":\"{2}\"") + "," + Grant("cant_be_blocked", Host) + "," + Equip("{0}"));
    internal static readonly string Boots = Equipment("b1_boots", Grant("landwalk", Host, ",\"walk\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"notSupertypes\":[\"Basic\"]}") + "," + Equip("{0}"));
    internal static readonly string Humble = Card("b1_humble", "\"Enchantment\"", "\"abilities\":[{\"kind\":\"static\",\"static\":\"removeAllAbilities\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}]");
    internal static readonly string Plate = Equipment("b1_plate", "{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":3,\"toughness\":3,\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\"},"
        + Grant("protection", Host, ",\"from\":{\"quality\":\"colorsOutsideCommanderIdentity\"}") + "," + Equip("{0}"));
    internal static readonly string Boros = Creature("b1_boros", 3, 3, "", "W", subtypes: "\"Human\"").Replace("\"types\"", "\"colorIdentity\":[\"R\",\"W\"],\"supertypes\":[\"Legendary\"],\"types\"");
    internal static readonly string Golem = Creature("b1_golem", 3, 3).Replace("\"types\"", "\"colorIdentity\":[],\"supertypes\":[\"Legendary\"],\"types\"");
    internal static readonly string Sage = Creature("b1_sage", 1, 1, "", "U").Replace("\"types\"", "\"colorIdentity\":[\"U\"],\"supertypes\":[\"Legendary\"],\"types\"");
    internal static readonly string[] All = { Hoh, BlackKill, RedKill, Pinger, RedSelf, RedMend, RedShield, BlackMaul, BlackBlade, Memorial, Bear, BlackBear, Greaves, Regalia, Boots, Humble, Plate, Boros, Golem, Sage };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase); // plateau, c_fetch
        foreach (var d in TestHelpers.Cards().All) merged.TryAdd(d.Id, d); // forest
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    internal static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null, string land = "plateau", params string[] spells)
        => CostModifierTests.SetupWith(Db(), land, 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells);
    internal static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    internal static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(eng.State.Objects[id], kw, eng.State, eng.Cards);
    internal static int? HostOf(GameEngine eng, int id) => EffectHooks.HostOf(eng.State.Objects[id], eng.State)?.Id;
    internal static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }
    internal static void Ablated(GameEngine.ProtectionAblation a, Action body)
    {
        GameEngine.TestProtectionAblation = a;
        try { body(); } finally { GameEngine.TestProtectionAblation = GameEngine.ProtectionAblation.None; }
    }
    /// <summary>Activate an ability and return the target options it offers (the request is then cancelled by answering the first).</summary>
    internal static ImmutableArray<TargetOption> AbilityOptions(GameEngine eng, int p, int obj, int idx = 0)
    {
        var pr = ActivatedAbilityTests.Prio(eng, p);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.ActivateAbility, obj, idx)), "activate");
        var t = (AbilityTargetsRequest)eng.Pending!;
        return t.Options;
    }
    internal static void Equip(GameEngine eng, int equipment, int target)
    {
        TestHelpers.PlayLandThenTapAll(eng, 0);
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, equipment, 0, target), "equip");
        TestHelpers.ResolveAll(eng);
    }
    /// <summary>p0 attacks player 1 with <paramref name="attacker"/>; returns player 1's blocker request (null when none is asked).</summary>
    internal static DeclareBlockersRequest? AttackAndGetBlockers(GameEngine eng, int attacker)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(attacker, 1)))), "attack");
        for (int i = 0; i < 200; i++)
        {
            if (eng.Pending is DeclareBlockersRequest db) return db;
            if (eng.State.Step is TurnStep.CombatDamage or TurnStep.EndOfCombat or TurnStep.Main2) return null;
            if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception("no blocker declaration reached");
    }

    // ---------------------------------------------------------------- loader and contract
    [MtgTest]
    public static void Test_B1_Loader_CanonicalKeywords()
    {
        var hoh = Db().Get("b1_hoh");
        Assert.True(hoh.Keywords!.Contains("protection:B"), "printed protection from black: the canonical keyword");
        var mem = Db().Get("b1_memorial");
        Assert.Equal("protection:B,protection:R", string.Join(",", mem.Statics!.Select(s => s.Keyword)), "from black and from red: two grants (702.16g)");
        Assert.Equal("ward:{2}", Db().Get("b1_regalia").Statics![0].Keyword, "granted ward with its cost");
        Assert.True(Db().Get("b1_boots").Statics![0].Keyword!.StartsWith("landwalk:{"), "landwalk carries its land selector");
        Assert.Equal("protection:outsideCommanderIdentity", Db().Get("b1_plate").Statics![1].Keyword, "Commander's Plate: expanded at read time");
        // I13: a v0.24 file keeps its verdict (the keyword value is from v0.25).
        var old = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.24\",\"cards\":[" + Hoh + "]}").All.Single();
        Assert.False(old.Supported, "protection needs schemaVersion 0.25");
        // Parameters must match the keyword.
        void Bad(string card, string part)
        {
            var d = DslLoader.LoadFromJson(Doc(card)).All.Single(x => x.Id == "b1_bad");
            Assert.False(d.Supported, "rejected: " + card);
            Assert.Contains(d.UnsupportedReason ?? "", part);
        }
        Bad(Creature("b1_bad", 1, 1, "{\"kind\":\"keyword\",\"keyword\":\"protection\"}"), "protection needs 'from'");
        Bad(Creature("b1_bad", 1, 1, "{\"kind\":\"keyword\",\"keyword\":\"protection\",\"from\":{\"colors\":[\"B\"],\"quality\":\"colorsOutsideCommanderIdentity\"}}"), "exactly one");
        Bad(Equipment("b1_bad", Grant("haste", Host, ",\"cost\":\"{2}\"")), "takes no 'cost'");
        Bad(Equipment("b1_bad", Grant("ward", Host)), "needs 'cost'");
        Bad(Equipment("b1_bad", Grant("landwalk", Host)), "landwalk needs 'walk'");
        // A pre-0.6 file can't name a canonical form.
        var legacy = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":[{\"id\":\"b1_leg\",\"oracleId\":\"b1_leg\",\"name\":\"b1_leg\",\"types\":[\"Creature\"],\"manaCost\":\"{1}\",\"power\":1,\"toughness\":1,\"keywords\":[\"protection:B\"]}]}").All.Single();
        Assert.False(legacy.Supported, "pre-0.6: canonical keyword strings are not keywords");
    }

    // ---------------------------------------------------------------- 702.16b: targeting
    /// <summary>A black spell can't target a creature with protection from black; a red one can. Ablation IgnoreTargeting fails it.</summary>
    [MtgTest]
    public static void Test_B1_Protection_SpellTarget()
    {
        void Run()
        {
            var eng = Setup(36001, new[] { (1, new[] { "b1_hoh", "b1_bear" }) }, spells: new[] { "b1_blackkill", "b1_redkill" });
            int hoh = One(eng, "b1_hoh", 1);
            TestHelpers.DrawUntilHas(eng, 0, "b1_blackkill"); TestHelpers.DrawUntilHas(eng, 0, "b1_redkill");
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
            TestHelpers.PlayLandThenTapAll(eng, 0);
            LeaveForced.CastAt(eng, 0, "b1_blackkill", hoh, TargetType.Permanent, stopAtTargets: true);
            var tr = (TargetSelectionRequest)eng.Pending!;
            Assert.False(tr.Options.Any(o => o.Id == hoh), "702.16b: a black spell can't target it");
            var bear = One(eng, "b1_bear", 1);
            LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
            if (eng.Pending is ManaPaymentRequest mp) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
            TestHelpers.ResolveAll(eng);
            int t0 = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            LeaveForced.CastAt(eng, 0, "b1_redkill", hoh, TargetType.Permanent, stopAtTargets: true);
            tr = (TargetSelectionRequest)eng.Pending!;
            Assert.True(tr.Options.Any(o => o.Id == hoh), "a red spell can");
            LeaveForced.Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, hoh)))));
            if (eng.Pending is ManaPaymentRequest mp2) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mp2.RequestId, 0, null)));
            TestHelpers.ResolveAll(eng);
            Assert.False(eng.State.Battlefield.Contains(hoh), "the red spell destroys it");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreTargeting, Run), "ablation IgnoreTargeting (spell)");
    }

    /// <summary>An ability whose source is black can't target it (702.16b: "abilities from a source with the stated quality").</summary>
    [MtgTest]
    public static void Test_B1_Protection_ActivatedTarget()
    {
        void Run()
        {
            var eng = Setup(36002, new[] { (0, new[] { "b1_pinger" }), (1, new[] { "b1_hoh" }) });
            int hoh = One(eng, "b1_hoh", 1), pinger = One(eng, "b1_pinger");
            var opts = AbilityOptions(eng, 0, pinger);
            Assert.False(opts.Any(o => o.Id == hoh), "702.16b: not offered to a black source's ability");
            Assert.True(opts.Any(o => o.Id == pinger), "the source itself is a legal target");
            LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(((AbilityTargetsRequest)eng.Pending!).RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, pinger)))));
            TestHelpers.ResolveAll(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreTargeting, Run), "ablation IgnoreTargeting (activated)");
    }

    /// <summary>A black Equipment's "attach to target creature you control": a creature with protection from black is never chosen
    /// (603.3d); with it and a Bear, the Bear is the only legal target. Then 608.2b: the Bear gains protection from black (Akroma's
    /// Memorial's shape, flash) with the trigger on the stack: the trigger does nothing.</summary>
    [MtgTest]
    public static void Test_B1_Protection_TriggeredTarget_PlacementAndRecheck()
    {
        void Run()
        {
            var eng = Setup(36003, new[] { (0, new[] { "b1_hoh", "b1_bear" }) }, new[] { "b1_blackmaul" });
            int hoh = One(eng, "b1_hoh"), bear = One(eng, "b1_bear");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_blackmaul" });
            int maul = One(eng, "b1_blackmaul");
            var placed = eng.Log.OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "b1_blackmaul");
            Assert.Equal(bear, placed.Targets.Single().Id, "603.3d: the only legal target is the Bear (not asked)");
            Assert.Equal(bear, HostOf(eng, maul) ?? -1, "attached to the Bear");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreTargeting, Run), "ablation IgnoreTargeting (trigger placement)");

        void Recheck()
        {
            var eng = Setup(36004, new[] { (0, new[] { "b1_bear" }) }, new[] { "b1_blackmaul", "b1_memorial" });
            int bear = One(eng, "b1_bear");
            int mark = eng.Log.Count;
            AttachToTargetTestsAccess.FetchStoppingAtTrigger(eng, "b1_blackmaul");
            TestHelpers.DrawUntilHas(eng, 0, "b1_memorial");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b1_memorial"));
            TestHelpers.ResolveAll(eng);
            Assert.True(Has(eng, bear, "protection:B"), "the Bear has protection from black");
            int maul = One(eng, "b1_blackmaul");
            var trig = eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Last(e => e.DefinitionId == "b1_blackmaul");
            var res = eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Single(r => r.StackId == trig.StackId);
            Assert.Equal(SpellOutcome.Fizzle, res.Outcome, "608.2b: its only target is now illegal");
            Assert.Equal(-1, HostOf(eng, maul) ?? -1, "the Equipment stays unattached");
            CostModifierTests.Finish(eng);
        }
        Recheck();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreTargeting, Recheck), "ablation IgnoreTargeting (608.2b recheck)");
    }

    // ---------------------------------------------------------------- 702.16d: equip, 704.5n
    /// <summary>Equip can't target a creature with protection from the Equipment's colour; and a black Equipment on a Bear falls off
    /// (704.5n, stays on the battlefield) when Akroma's Memorial's shape gives the Bear protection from black.</summary>
    [MtgTest]
    public static void Test_B1_Protection_Equip_RefusedAndFallsOff()
    {
        void Run()
        {
            var eng = Setup(36005, new[] { (0, new[] { "b1_hoh", "b1_bear" }), (0, new[] { "b1_blackblade" }) }, new[] { "b1_memorial" });
            int hoh = One(eng, "b1_hoh"), bear = One(eng, "b1_bear"), blade = One(eng, "b1_blackblade");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            var opts = AbilityOptions(eng, 0, blade);
            Assert.False(opts.Any(o => o.Id == hoh), "702.16d: equip can't target it");
            LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(((AbilityTargetsRequest)eng.Pending!).RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(bear, HostOf(eng, blade) ?? -1, "equipped to the Bear");
            int mark = eng.Log.Count;
            TestHelpers.DrawUntilHas(eng, 0, "b1_memorial");
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "b1_memorial"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(-1, HostOf(eng, blade) ?? -1, "704.5n: unattached");
            Assert.True(eng.State.Objects[blade].Zone == Zone.Battlefield, "it stays on the battlefield");
            Assert.True(eng.Log.Skip(mark).OfType<AttachedEvent>().Any(a => a.AttachmentId == blade && a.NewHost == null), "one unattach fact");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreAttach | GameEngine.ProtectionAblation.IgnoreTargeting, Run), "ablation IgnoreAttach");
    }

    // ---------------------------------------------------------------- 702.16f: blocking
    /// <summary>An attacking creature with protection from black can't be blocked by a black creature; a green one can.</summary>
    [MtgTest]
    public static void Test_B1_Protection_BlockRefused()
    {
        void Run()
        {
            var eng = Setup(36006, new[] { (0, new[] { "b1_hoh" }), (1, new[] { "b1_blackbear", "b1_bear" }) });
            int hoh = One(eng, "b1_hoh"), bb = One(eng, "b1_blackbear", 1), gb = One(eng, "b1_bear", 1);
            var req = AttackAndGetBlockers(eng, hoh)!;
            Assert.False(req.LegalBlockers.Any(b => b.CreatureId == bb && b.CanBlockAttackerIds.Contains(hoh)), "702.16f: the black creature can't block it");
            Assert.True(req.LegalBlockers.Any(b => b.CreatureId == gb && b.CanBlockAttackerIds.Contains(hoh)), "the green one can");
            var r = eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray.Create(new BlockAssignment(bb, hoh))));
            Assert.False(r.Ok, "a submitted block by the black creature is refused");
            ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
            TestHelpers.FinishCombat(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreBlocking, Run), "ablation IgnoreBlocking");
    }

    // ---------------------------------------------------------------- 702.16e: damage
    /// <summary>A red creature with protection from red deals 3 damage to itself (a roll trigger): prevented, logged as protection's
    /// rules-made prevention; no damage marked.</summary>
    [MtgTest]
    public static void Test_B1_Protection_DamagePrevented()
    {
        void Run()
        {
            var eng = Setup(36007, new[] { (0, new[] { "b1_redself" }) });
            int rs = One(eng, "b1_redself");
            int mark = eng.Log.Count;
            eng.TestRollDice(0, 6); TestHelpers.ResolveAll(eng);
            Assert.Equal(0, eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == rs).Sum(d => d.Amount), "702.16e: all prevented");
            Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.ReplacementId == ReplacementEngine.ProtectionId(rs)), "protection's prevention applied");
            Assert.Equal(0, eng.State.Objects[rs].Damage, "no damage marked");
            CostModifierTests.Finish(eng);
        }
        Run();
        Fails(() => Ablated(GameEngine.ProtectionAblation.IgnoreDamage, Run), "ablation IgnoreDamage");
    }

    /// <summary>616.1 both orders. (1) Protection and a static "prevent 1" (615.10): either order, all 3 prevented. (2) Protection and
    /// "you gain 2 life instead": protection first prevents it all and the gain has nothing left to replace; the gain first replaces the
    /// damage (2 life) and protection has nothing left.</summary>
    [MtgTest]
    public static void Test_B1_Protection_BothOrders()
    {
        (int Dealt, int Gained, int Apps) Once(string def, bool protFirst)
        {
            var eng = Setup(36008, new[] { (0, new[] { def }) });
            int c = One(eng, def);
            int prot = ReplacementEngine.ProtectionId(c);
            int other = eng.State.ReplacementEffects.First(e => e.SourceObjectId == c).Id;
            int mark = eng.Log.Count, life = eng.State.Players[0].Life;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                eng.TestRollDice(0, 6);
                for (int i = 0; i < 200 && eng.Pending is not ReplacementOrderRequest; i++)
                {
                    if (eng.Pending is PriorityActionRequest p) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
                    else TestHelpers.AutoHandleNonPriority(eng);
                }
                var req = (ReplacementOrderRequest)eng.Pending!;
                Assert.True(req.CandidateReplacementIds.OrderBy(x => x).SequenceEqual(new[] { prot, other }.OrderBy(x => x)), "protection and the other are candidates");
                LeaveForced.Ok(eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, protFirst ? ImmutableArray.Create(prot, other) : ImmutableArray.Create(other, prot))));
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            TestHelpers.ResolveAll(eng);
            CostModifierTests.Finish(eng);
            return (eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == c).Sum(d => d.Amount),
                eng.State.Players[0].Life - life, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count());
        }
        var a = Once("b1_redshield", true); var b = Once("b1_redshield", false);
        Assert.True(a.Dealt == 0 && b.Dealt == 0, "either order: all 3 prevented");
        Assert.True(a.Apps == 1 && b.Apps == 2, "protection first: one application; prevent-1 first: two");
        var c2 = Once("b1_redmend", true); var d2 = Once("b1_redmend", false);
        Assert.True(c2.Dealt == 0 && c2.Gained == 0, "protection first: nothing left to replace, no life");
        Assert.True(d2.Dealt == 0 && d2.Gained == 2, "gain first: 2 life instead, nothing dealt");
    }

    // ---------------------------------------------------------------- shroud, can't be blocked, landwalk, ward
    /// <summary>Lightning Greaves' shape: the equipped creature has haste and shroud: even its controller's spells and abilities can't
    /// target it (702.18a), and its controller can't move another Equipment onto it (Lightning Greaves ruling 2020-08-07).</summary>
    [MtgTest]
    public static void Test_B1_Shroud_NoOneTargets()
    {
        var eng = Setup(36009, new[] { (0, new[] { "b1_bear", "b1_greaves" }), (0, new[] { "b1_blackblade", "b1_blackbear" }) }, spells: new[] { "b1_redkill" });
        int bear = One(eng, "b1_bear"), greaves = One(eng, "b1_greaves"), blade = One(eng, "b1_blackblade");
        Equip(eng, greaves, bear);
        Assert.True(Has(eng, bear, "shroud") && Has(eng, bear, "haste"), "haste and shroud");
        var opts = AbilityOptions(eng, 0, blade);
        Assert.False(opts.Any(o => o.Id == bear), "702.18a: your own equip can't target it");
        LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(((AbilityTargetsRequest)eng.Pending!).RequestId, 0, ImmutableArray.Create(opts[0] is var o0 ? new Target(o0.Type, o0.Id) : default!))));
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Brotherhood Regalia's shape: ward {2} and "can't be blocked". No blocker is offered; an opponent's spell targeting it
    /// shows the ward cost. Then a later "creatures lose all abilities" removes "can't be blocked" (ruling 3e2c7b6 §12.2): it can be
    /// blocked, and the ward is gone.</summary>
    [MtgTest]
    public static void Test_B1_CantBeBlocked_Ward_AndLosesAllAbilities()
    {
        var eng = Setup(36010, new[] { (0, new[] { "b1_bear", "b1_regalia" }), (1, new[] { "b1_blackbear" }) }, new[] { "b1_humble" });
        int bear = One(eng, "b1_bear"), regalia = One(eng, "b1_regalia");
        Equip(eng, regalia, bear);
        Assert.Equal("{2}", EffectHooks.EffectiveWard(eng.State.Objects[bear], eng.State, eng.Cards)?.ToString() ?? "", "702.21a: ward {2}");
        var req = AttackAndGetBlockers(eng, bear);
        Assert.True(req == null || !req.LegalBlockers.Any(b => b.CanBlockAttackerIds.Contains(bear)), "can't be blocked");
        if (req != null) ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.FetchOnto(eng, 0, new[] { "b1_humble" });
        Assert.False(Has(eng, bear, "cant_be_blocked"), "loses all abilities: 'can't be blocked' is gone");
        Assert.Equal("", EffectHooks.EffectiveWard(eng.State.Objects[bear], eng.State, eng.Cards)?.ToString() ?? "", "and the granted ward");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Step == TurnStep.Main1);
        req = AttackAndGetBlockers(eng, bear);
        Assert.True(req != null && req.LegalBlockers.Any(b => b.CanBlockAttackerIds.Contains(bear)), "now it can be blocked");
        ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req!.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Trailblazer's Boots' shape (702.14c, "without the specified supertype"): unblockable while the defending player controls
    /// a nonbasic land (Plateau), blockable when they control only basic Forests.</summary>
    [MtgTest]
    public static void Test_B1_Landwalk_NonbasicOnly()
    {
        foreach (var (land, blockable) in new[] { ("plateau", false), ("forest", true) })
        {
            var eng = Setup(36011, new[] { (0, new[] { "b1_bear", "b1_boots" }), (1, new[] { "b1_blackbear" }) }, land: land);
            int bear = One(eng, "b1_bear"), boots = One(eng, "b1_boots");
            Equip(eng, boots, bear);
            var req = AttackAndGetBlockers(eng, bear);
            bool can = req != null && req.LegalBlockers.Any(b => b.CanBlockAttackerIds.Contains(bear));
            Assert.Equal(blockable, can, $"defender's lands {land}: blockable = {blockable}");
            if (req != null) ActivatedAbilityTests.Must(eng.SubmitDecision(new DeclareBlockersResponse(req.RequestId, 1, ImmutableArray<BlockAssignment>.Empty)), "no blocks");
            TestHelpers.FinishCombat(eng);
            CostModifierTests.Finish(eng);
        }
    }

    // ---------------------------------------------------------------- Commander's Plate (INT-21)
    /// <summary>INT-21 (Wizards rulings 2020-11-10): protection from each colour outside the controller's commander identity: a R/W
    /// commander gives protection from U, B, G; a colourless commander, from all five; two commanders (R/W and U), from the colours
    /// outside their combined identity (B, G); no commander, none (the +3/+3 still applies, 903.4f).</summary>
    [MtgTest]
    public static void Test_B1_CommandersPlate_IdentityAndNoCommander()
    {
        foreach (var (commanders, expected) in new (string[]?, string)[] { (new[] { "b1_boros" }, "B,G,U"), (new[] { "b1_golem" }, "B,G,R,U,W"),
                     (new[] { "b1_boros", "b1_sage" }, "B,G"), (null, "") })
        {
            var decks = new List<List<string>>();
            for (int p = 0; p < 2; p++) decks.Add(TestHelpers.Deck(("plateau", 20), ("c_fetch", 8), ("b1_bear", 4), ("b1_plate", 4)));
            var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 36012, Cards = Db(), Decklists = decks,
                CommandZone = commanders == null ? null : new() { commanders.ToList(), new() } });
            TestHelpers.KeepAllMulligans(eng);
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_bear", "b1_plate" });
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Step == TurnStep.Main1);
            int bear = One(eng, "b1_bear"), plate = One(eng, "b1_plate");
            Equip(eng, plate, bear);
            var prot = EffectHooks.ProtectionsOf(eng.State.Objects[bear], eng.State, eng.Cards).OrderBy(x => x, StringComparer.Ordinal);
            string what = commanders == null ? "no commander" : string.Join("+", commanders);
            Assert.Equal(expected, string.Join(",", prot), what + ": protection from each colour outside the identity");
            Assert.Equal(5, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, eng.Cards), "+3/+3 either way");
            CostModifierTests.Finish(eng);
        }
    }
}

/// <summary>Access to AttachToTargetTests' private helper (unchanged there).</summary>
internal static class AttachToTargetTestsAccess
{
    internal static void FetchStoppingAtTrigger(GameEngine eng, string def)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.DrawUntilHas(eng, 0, "c_fetch");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.AutoAnswerSearch = false;
        try
        {
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "c_fetch"));
            var q = (SearchLibraryRequest)LeaveForced.Until(eng, e => e.Pending is SearchLibraryRequest).Pending!;
            LeaveForced.Ok(eng.SubmitDecision(new SearchLibraryResponse(q.RequestId, 0, ImmutableArray.Create(q.Eligible.First(id => eng.State.Objects[id].DefinitionId == def)))));
        }
        finally { TestHelpers.AutoAnswerSearch = true; }
        LeaveForced.Until(eng, e => e.State.Stack.Any(s => s.DefinitionId == def) && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
    }
}
