using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.36 card batch 1 (ruling 3e2c7b6, walkthrough 2026-12-11 §5-§6): a static's `while` read at each application (611.3a):
/// host quality (Champion's Helm), "during your turn" (Quick-Draw Katana), "as long as you control a legendary Samurai" on itself
/// (Konda's Hatamoto), a static working from the graveyard (Anger, 113.6b, INT-22), and the finding that a while clause's "you" is
/// the source's controller (109.5). Each scenario ends with ValidateState and replay equality; each new rule has its ablation.</summary>
public static class B1ConditionTests
{
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string Self = "{\"self\":true}";
    private static string Equip(string cost) => B1ProtectionTests.EquipAbility(cost);
    private static string Static(string node, string affected, string extra, string? cond = null, string zone = "")
        => "{\"kind\":\"static\",\"static\":\"" + node + "\"" + extra + ",\"affected\":" + affected
           + (cond != null ? ",\"duration\":\"asLongAs\",\"while\":" + cond : ",\"duration\":\"whileSourceRemains\"") + zone + "}";
    private static string Pt(int p, int t) => ",\"power\":" + p + ",\"toughness\":" + t;
    private static string Kw(string k) => ",\"keyword\":\"" + k + "\"";
    private const string HostLegendary = "{\"condition\":\"host\",\"selector\":{\"of\":\"permanent\",\"supertypes\":[\"Legendary\"]}}";
    private const string YourTurn = "{\"condition\":\"turn\",\"whose\":\"you\"}";
    private const string LegendarySamurai = "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"supertypes\":[\"Legendary\"],\"subtypes\":[\"Samurai\"]}}";
    private const string AMountain = "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"subtypes\":[\"Mountain\"]}}";
    private const string ABear = "{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"definition\":\"b1_bear\"}}";

    internal static readonly string Helm = B1ProtectionTests.EquipmentCard("b1_helm", Static("modifyPT", Host, Pt(1, 1)) + ","
        + Static("grantKeyword", Host, Kw("hexproof"), HostLegendary) + "," + Equip("{0}"));
    internal static readonly string Katana = B1ProtectionTests.EquipmentCard("b1_katana", Static("modifyPT", Host, Pt(2, 0), YourTurn) + ","
        + Static("grantKeyword", Host, Kw("first_strike"), YourTurn) + "," + Equip("{0}"));
    internal static readonly string Konda = B1ProtectionTests.CreatureCard("b1_konda", 1, 2, Static("modifyPT", Self, Pt(1, 2), LegendarySamurai) + ","
        + Static("grantKeyword", Self, Kw("vigilance"), LegendarySamurai), "W", subtypes: "\"Human\",\"Samurai\"");
    internal static readonly string Daimyo = B1ProtectionTests.CreatureCard("b1_daimyo", 3, 3, "", "W", subtypes: "\"Human\",\"Samurai\"")
        .Replace("\"types\"", "\"supertypes\":[\"Legendary\"],\"types\"");
    internal static readonly string Ronin = B1ProtectionTests.CreatureCard("b1_ronin", 2, 2, "", "W", subtypes: "\"Human\",\"Samurai\"");
    internal static readonly string Anger = B1ProtectionTests.CreatureCard("b1_anger", 2, 2,
        Static("grantKeyword", "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", Kw("haste"), AMountain, ",\"zone\":\"graveyard\""), "R",
        subtypes: "\"Incarnation\"");
    internal static readonly string Banner = B1ProtectionTests.EquipmentCard("b1_banner", Static("modifyPT", "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", Pt(1, 1), ABear))
        .Replace("\"subtypes\":[\"Equipment\"],", "");
    private static string EquipQ(string cost, string quality) => "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"" + cost + "\"}],\"target\":" + quality + "}";
    internal static readonly string HumanBlade = B1ProtectionTests.EquipmentCard("b1_humanblade", Static("modifyPT", Host, Pt(1, 1)) + "," + EquipQ("{0}", "{\"of\":\"permanent\",\"subtypes\":[\"Human\"]}"));
    internal static readonly string CmdBlade = B1ProtectionTests.EquipmentCard("b1_cmdblade", Static("modifyPT", Host, Pt(1, 1)) + "," + EquipQ("{0}", "{\"of\":\"permanent\",\"commander\":true}") + "," + Equip("{0}"));
    internal static readonly string LegBlade = B1ProtectionTests.EquipmentCard("b1_legblade", Static("modifyPT", Host, Pt(1, 1)) + "," + EquipQ("{0}", "{\"of\":\"permanent\",\"supertypes\":[\"Legendary\"]}"));
    internal static readonly string[] All = { Helm, Katana, Konda, Daimyo, Ronin, Anger, Banner, HumanBlade, CmdBlade, LegBlade };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B1ProtectionTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B1ProtectionTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null, string land = "plateau", params string[] spells)
        => CostModifierTests.SetupWith(Db(), land, 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray(), spells);
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(eng.State.Objects[id], kw, eng.State, eng.Cards);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
    private static void Ablate(Action set, Action reset, Action body) { set(); try { body(); } finally { reset(); } }
    private static void NoCond(Action body) => Ablate(() => EffectHooks.TestIgnoreStaticCondition = true, () => EffectHooks.TestIgnoreStaticCondition = false, body);

    /// <summary>Champion's Helm's shape: hexproof only while the equipped creature is legendary (§5.1); the +1/+1 always.</summary>
    [MtgTest]
    public static void Test_B1_While_HostLegendary_ChampionsHelm()
    {
        void Run()
        {
            var eng = Setup(36101, new[] { (0, new[] { "b1_bear", "b1_helm" }), (0, new[] { "b1_daimyo" }) });
            int bear = One(eng, "b1_bear"), helm = One(eng, "b1_helm"), daimyo = One(eng, "b1_daimyo");
            B1ProtectionTests.Equip(eng, helm, bear);
            Assert.Equal((3, 3), PT(eng, bear), "+1/+1 on any creature");
            Assert.False(Has(eng, bear, "hexproof"), "a nonlegendary host: no hexproof");
            B1ProtectionTests.Equip(eng, helm, daimyo);
            Assert.True(Has(eng, daimyo, "hexproof"), "a legendary host: hexproof");
            Assert.False(Has(eng, bear, "hexproof"), "the old host lost everything");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => NoCond(Run), "ablation: host condition ignored");
    }

    /// <summary>Quick-Draw Katana's shape: +2/+0 and first strike during its controller's turn only (§5.2; O-33 static half).</summary>
    [MtgTest]
    public static void Test_B1_While_YourTurn_QuickDrawKatana()
    {
        void Run()
        {
            var eng = Setup(36102, new[] { (0, new[] { "b1_bear", "b1_katana" }) });
            int bear = One(eng, "b1_bear"), katana = One(eng, "b1_katana");
            B1ProtectionTests.Equip(eng, katana, bear);
            Assert.Equal((4, 2), PT(eng, bear), "your turn: +2/+0");
            Assert.True(Has(eng, bear, "first_strike"), "your turn: first strike");
            int t = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => e.State.TurnNumber > t && e.Pending is PriorityActionRequest);
            Assert.Equal(1, eng.State.ActivePlayer, "setup: the opponent's turn");
            Assert.Equal((2, 2), PT(eng, bear), "the opponent's turn: no bonus");
            Assert.False(Has(eng, bear, "first_strike"), "the opponent's turn: no first strike");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => NoCond(Run), "ablation: turn condition ignored");
    }

    /// <summary>Konda's Hatamoto's shape (`affected: self`, `controls` with a selector, §5.3-5.4): a nonlegendary Samurai doesn't count,
    /// a legendary one does; read fresh as permanents come and go.</summary>
    [MtgTest]
    public static void Test_B1_While_ControlsLegendarySamurai_Self_KondasHatamoto()
    {
        void Run()
        {
            var eng = Setup(36103, new[] { (0, new[] { "b1_konda", "b1_ronin" }) }, later: new[] { "b1_daimyo" });
            int konda = One(eng, "b1_konda");
            Assert.Equal((1, 2), PT(eng, konda), "a nonlegendary Samurai doesn't count");
            Assert.False(Has(eng, konda, "vigilance"), "no vigilance yet");
            Assert.Equal((2, 2), PT(eng, One(eng, "b1_ronin")), "the static affects only itself");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_daimyo" });
            Assert.Equal((2, 4), PT(eng, konda), "a legendary Samurai: +1/+2");
            Assert.True(Has(eng, konda, "vigilance"), "and vigilance");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => NoCond(Run), "ablation: controls condition ignored");
    }

    /// <summary>Anger (113.6b, INT-22): nothing while it is on the battlefield; in its owner's graveyard it gives that player's creatures
    /// haste while that player controls a Mountain (Plateau is one); the opponent's creatures never. Leaving the graveyard ends it.</summary>
    [MtgTest]
    public static void Test_B1_GraveyardStatic_Anger()
    {
        void Run()
        {
            var eng = Setup(36104, new[] { (0, new[] { "b1_anger", "b1_bear" }), (1, new[] { "b1_blackbear" }) }, spells: new[] { "b1_redkill" });
            int anger = One(eng, "b1_anger"), bear = One(eng, "b1_bear"), theirs = One(eng, "b1_blackbear", 1);
            Assert.False(Has(eng, bear, "haste"), "on the battlefield Anger does nothing");
            TestHelpers.DrawUntilHas(eng, 0, "b1_redkill");
            int t0 = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
            TestHelpers.PlayLandThenTapAll(eng, 0);
            LeaveForced.CastAt(eng, 0, "b1_redkill", anger, TargetType.Permanent);
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.State.Players[0].Graveyard.Any(g => eng.State.Objects[g].DefinitionId == "b1_anger"), "setup: Anger is in the graveyard");
            Assert.True(Has(eng, bear, "haste"), "in the graveyard, with a Mountain: your creatures have haste");
            Assert.False(Has(eng, theirs, "haste"), "the opponent's creatures don't ('you' = the owner, 109.5)");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => Ablate(() => EffectHooks.TestGraveyardStaticsOff = true, () => EffectHooks.TestGraveyardStaticsOff = false, Run),
            "ablation: graveyard statics need the battlefield");
    }

    /// <summary>Anger without a Mountain: Forest lands, no haste.</summary>
    [MtgTest]
    public static void Test_B1_GraveyardStatic_Anger_NoMountain()
    {
        var eng = Setup(36105, new[] { (0, new[] { "b1_anger", "b1_bear" }) }, land: "forest", spells: new[] { "b1_redkill" });
        int anger = One(eng, "b1_anger"), bear = One(eng, "b1_bear");
        TestHelpers.DrawUntilHas(eng, 0, "b1_redkill");
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        LeaveForced.CastAt(eng, 0, "b1_redkill", anger, TargetType.Permanent);
        TestHelpers.ResolveAll(eng);
        Assert.False(Has(eng, bear, "haste"), "no Mountain: no haste");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Finding (109.5): an "as long as you control X" static that affects each creature reads its source's controller. The
    /// opponent's creature gets +1/+1 while the source's controller controls the Bear. Ablation (the pre-0.3.36 read of the affected
    /// creature's controller) fails it.</summary>
    [MtgTest]
    public static void Test_B1_While_YouIsTheSourcesController()
    {
        void Run()
        {
            var eng = Setup(36106, new[] { (0, new[] { "b1_bear", "b1_banner" }), (1, new[] { "b1_blackbear" }) });
            int theirs = One(eng, "b1_blackbear", 1);
            Assert.Equal((3, 3), PT(eng, theirs), "the opponent's creature is pumped: the source's controller controls a Bear");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => Ablate(() => EffectHooks.TestWhileReadsAffected = true, () => EffectHooks.TestWhileReadsAffected = false, Run),
            "ablation: while reads the affected creature's controller");
    }

    /// <summary>Loader (ruling 3e2c7b6 change 8): `controls` with a selector only on layer 5-7 statics; rejected by name on 2 and 4.
    /// `host` is unknown to a v0.24 file.</summary>
    [MtgTest]
    public static void Test_B1_While_Loader_LayerRestriction()
    {
        string bad = B1ProtectionTests.EquipmentCard("b1_bad", Static("changeTypes", Host, ",\"addSubtypes\":[\"Assassin\"]", AMountain));
        var d = DslLoader.LoadFromJson(B1ProtectionTests.Doc(bad)).All.Single();
        Assert.False(d.Supported, "layer 4 + controls selector");
        Assert.True(d.UnsupportedReason!.Contains("layer-2/4"), "named: " + d.UnsupportedReason);
        string ok = B1ProtectionTests.EquipmentCard("b1_ok", Static("changeTypes", Host, ",\"addSubtypes\":[\"Assassin\"]") + "," + Equip("{0}"));
        Assert.True(DslLoader.LoadFromJson(B1ProtectionTests.Doc(ok)).All.Single().Supported, "Brotherhood Regalia's host type change loads");
        var old = DslLoader.LoadFromJson(B1ProtectionTests.Doc(Helm).Replace("\"0.25\"", "\"0.24\"")).All.Single();
        Assert.False(old.Supported, "v0.24 has no host condition");
    }

    // ---------------------------------------------------------------- §7 equip with a quality (702.6c)
    private static ImmutableArray<TargetOption> EquipOptions(GameEngine eng, int equipment, int idx)
    {
        TestHelpers.PlayLandThenTapAll(eng, 0);
        var opts = B1ProtectionTests.AbilityOptions(eng, 0, equipment, idx);
        var req = (AbilityTargetsRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(req.RequestId, 0, ImmutableArray.Create(new Target(opts[0].Type, opts[0].Id)))));
        TestHelpers.ResolveAll(eng);
        return opts;
    }

    /// <summary>Dúnedain Blade's shape ("Equip Human"): only Humans you control are offered; a Bear is refused by name. Brotherhood
    /// Regalia's ("Equip legendary creature") likewise. Ablation (quality ignored) fails it.</summary>
    [MtgTest]
    public static void Test_B1_EquipQuality_HumanAndLegendary()
    {
        void Run()
        {
            var eng = Setup(36107, new[] { (0, new[] { "b1_bear", "b1_ronin" }), (0, new[] { "b1_humanblade", "b1_daimyo" }), (0, new[] { "b1_legblade" }) });
            int bear = One(eng, "b1_bear"), ronin = One(eng, "b1_ronin"), daimyo = One(eng, "b1_daimyo");
            var h = EquipOptions(eng, One(eng, "b1_humanblade"), 0);
            Assert.False(h.Any(o => o.Id == bear), "702.6c: a Bear is not a Human");
            Assert.True(h.Any(o => o.Id == ronin) && h.Any(o => o.Id == daimyo), "Humans are offered");
            var l = EquipOptions(eng, One(eng, "b1_legblade"), 0);
            Assert.Equal(1, l.Length, "only the legendary creature");
            Assert.Equal(daimyo, l[0].Id, "the Daimyo");
            B1ProtectionTests.AbilityOptions(eng, 0, One(eng, "b1_humanblade"), 0);
            var req = (AbilityTargetsRequest)eng.Pending!;
            var r = eng.SubmitDecision(new AbilityTargetsResponse(req.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear))));
            Assert.False(r.Ok, "submitting the Bear is refused");
            LeaveForced.Ok(eng.SubmitDecision(new AbilityTargetsResponse(req.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, ronin)))));
            TestHelpers.ResolveAll(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => Ablate(() => GameEngine.TestIgnoreEquipQuality = true, () => GameEngine.TestIgnoreEquipQuality = false, Run), "ablation: equip quality ignored");
    }

    /// <summary>Commander's Plate's shape ("Equip commander {3}", "Equip {5}"; 702.6c-d, 903.3): ability 0 offers only your
    /// commander; ability 1 any creature you control.</summary>
    [MtgTest]
    public static void Test_B1_EquipQuality_Commander()
    {
        var decks = new List<List<string>>();
        for (int p = 0; p < 2; p++) decks.Add(TestHelpers.Deck(("plateau", 20), ("c_fetch", 8), ("b1_bear", 4), ("b1_cmdblade", 4)));
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Seed = 36108, Cards = Db(), Decklists = decks, CommandZone = new() { new() { "b1_boros" }, new() } }); // 903.6: the commander starts in the command zone
        TestHelpers.KeepAllMulligans(eng);
        CostModifierTests.FetchOnto(eng, 0, new[] { "b1_bear", "b1_cmdblade" });
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        var cmd = eng.State.Objects.Values.First(o => o.Zone == Zone.Command && o.OwnerIndex == 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, cmd.Id)));
        if (eng.Pending is ManaPaymentRequest mr) LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
        int boros = One(eng, "b1_boros"), bear = One(eng, "b1_bear"), blade = One(eng, "b1_cmdblade");
        var c = EquipOptions(eng, blade, 0);
        Assert.Equal(1, c.Length, "equip commander: one option");
        Assert.Equal(boros, c[0].Id, "the commander");
        var any = EquipOptions(eng, blade, 1);
        Assert.True(any.Any(o => o.Id == bear) && any.Any(o => o.Id == boros), "plain equip: any creature you control");
        CostModifierTests.Finish(eng);
    }
}
