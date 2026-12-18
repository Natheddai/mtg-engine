using System;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.45 card batch 5, part 1 (ruling batch5, walkthrough 2026-12-18-batch5 §2, reviewer go-ahead): a static modifyPT
/// whose amount is computed and read on every layer-7c read (Blackblade Reforged: a count of lands you control), the sum of every
/// bushido instance (Takeno, 702.45b, D80 declared approximation) and a filtered `affected` group (other Samurai creatures you
/// control). Each scenario ends with ValidateState and replay equality; each new rule has its ablation.</summary>
public static class Batch5StaticTests
{
    internal const string V = "0.29";
    private const string Host = "{\"of\":\"permanent\",\"relation\":\"host\"}";
    private const string Lands = "{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Land\"]}}";
    private const string Bushido = "{\"kind\":\"keywordValue\",\"keyword\":\"bushido\",\"of\":\"affected\"}";
    private static string Bu(int n) => "{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":" + n + "}";
    private static string ModPT(string affected, string p, string t)
        => "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":" + affected + ",\"duration\":\"whileSourceRemains\",\"power\":" + p + ",\"toughness\":" + t + "}";

    internal static readonly string Blackblade = B1ProtectionTests.EquipmentCard("b5_blackblade", ModPT(Host, Lands, Lands) + "," + B1ProtectionTests.EquipAbility("{0}"));
    internal static readonly string Takeno = B1ProtectionTests.CreatureCard("b5_takeno", 3, 3, Bu(2) + ","
        + ModPT("{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"other\":true}", Bushido, Bushido),
        "W", subtypes: "\"Human\",\"Samurai\"");
    internal static readonly string TwoBushido = B1ProtectionTests.CreatureCard("b5_twobushido", 1, 1, Bu(1) + "," + Bu(2), "W", subtypes: "\"Human\",\"Samurai\"");
    internal static readonly string PlainSamurai = B1ProtectionTests.CreatureCard("b5_plainsamurai", 2, 2, "", "W", subtypes: "\"Human\",\"Samurai\"");
    internal static readonly string BushidoBear = B1ProtectionTests.CreatureCard("b5_bushidobear", 2, 2, Bu(1), "G");
    internal static readonly string[] All = { Blackblade, Takeno, TwoBushido, PlainSamurai, BushidoBear };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B1ProtectionTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",", All) + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, (int P, string[] Perms)[] boards, string[]? later = null)
        => CostModifierTests.SetupWith(Db(), "plateau", 2, seed, boards, (later ?? Array.Empty<string>()).Select(l => (0, l)).ToArray());
    private static int One(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
    private static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(eng.State.Objects[id], eng.State, eng.Cards);
    private static int LandsOf(GameEngine eng, int p) => eng.State.Battlefield.Count(x => eng.State.Objects[x].ControllerIndex == p
        && EffectHooks.DerivedTypes(eng.State.Objects[x], eng.State, eng.Cards).types.Contains("Land"));
    private static void Ablate(Action set, Action reset, Action body) { set(); try { body(); } finally { reset(); } }

    /// <summary>Blackblade Reforged: +1/+1 for each land you control, read on every read (611.3a, 613.4c): a land played later raises
    /// it at once. Ablation: the first value read is kept (a cached amount) and the later land is missed.</summary>
    [MtgTest]
    public static void Test_B5_StaticCount_Blackblade_ReadOnEveryRead()
    {
        void Run()
        {
            var eng = Setup(45101, new[] { (0, new[] { "b1_bear", "b5_blackblade" }) }, later: new[] { "b1_bear" });
            int bear = One(eng, "b1_bear"), blade = One(eng, "b5_blackblade");
            B1ProtectionTests.Equip(eng, blade, bear);
            int n0 = LandsOf(eng, 0);
            Assert.Equal((2 + n0, 2 + n0), PT(eng, bear), "+1/+1 for each land you control");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b1_bear" });
            int n1 = LandsOf(eng, 0);
            Assert.True(n1 > n0, "setup: a land entered later");
            Assert.Equal((2 + n1, 2 + n1), PT(eng, bear), "the later land counts at once");
            int other = eng.State.Battlefield.First(x => x != bear && eng.State.Objects[x].DefinitionId == "b1_bear");
            Assert.Equal((2, 2), PT(eng, other), "an unequipped creature gets nothing");
            CostModifierTests.Finish(eng);
        }
        EffectHooks.ResetStaticAmountCache();
        Run();
        B1ProtectionTests.Fails(() => Ablate(() => { EffectHooks.ResetStaticAmountCache(); EffectHooks.TestStaticAmountCached = true; },
            () => { EffectHooks.TestStaticAmountCached = false; EffectHooks.ResetStaticAmountCache(); }, Run), "ablation: amount cached at the first read");
    }

    /// <summary>Takeno, Samurai General: each other Samurai creature you control gets +1/+1 per point of bushido it has. Every bushido
    /// instance counts (702.45b; D80 declared approximation: two instances 1 and 2 give +3/+3); a Samurai without bushido and a
    /// non-Samurai with bushido get nothing; Takeno itself is not "other". Ablation: only the first instance counts.</summary>
    [MtgTest]
    public static void Test_B5_KeywordValue_Takeno_SumsEveryInstance()
    {
        void Run()
        {
            var eng = Setup(45102, new[] { (0, new[] { "b5_takeno", "b5_twobushido", "b5_plainsamurai", "b5_bushidobear" }), (1, new[] { "b5_twobushido" }) });
            Assert.Equal((4, 4), PT(eng, One(eng, "b5_twobushido")), "bushido 1 + bushido 2: +3/+3");
            Assert.Equal((2, 2), PT(eng, One(eng, "b5_plainsamurai")), "a Samurai without bushido: +0/+0");
            Assert.Equal((2, 2), PT(eng, One(eng, "b5_bushidobear")), "not a Samurai: nothing");
            Assert.Equal((3, 3), PT(eng, One(eng, "b5_takeno")), "Takeno is not 'other'");
            Assert.Equal((1, 1), PT(eng, One(eng, "b5_twobushido", 1)), "an opponent's Samurai: nothing");
            CostModifierTests.Finish(eng);
        }
        Run();
        B1ProtectionTests.Fails(() => Ablate(() => EffectHooks.TestKeywordValueFirstOnly = true, () => EffectHooks.TestKeywordValueFirstOnly = false, Run),
            "ablation: only the first bushido instance counts");
    }

    /// <summary>The checker: a static modifyPT amount object loads from v0.29 only; any other static's power keeps an integer.</summary>
    [MtgTest]
    public static void Test_B5_StaticAmount_VersionGateAndNodeGate()
    {
        string card = Blackblade;
        var old = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.28\",\"cards\":[" + card + "]}").All.Single();
        Assert.False(old.Supported, "a v0.28 file: a static amount object is refused");
        var now = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + card + "]}").All.Single();
        Assert.True(now.Supported, $"v0.29 loads ({now.UnsupportedReason})");
        string set = B1ProtectionTests.CreatureCard("t", 1, 1, ModPT("{\"self\":true}", Lands, Lands).Replace("modifyPT", "setPT"));
        var setDef = CostModifierTests.Load(set, V);
        Assert.False(setDef.Supported, "setPT with an amount object is refused (a computed set would be a CDA, 604.3)");
        CostModifierTests.OracleAgrees(set, V, setDef);
    }

    /// <summary>The manifest oracle (a reader of the serialized manifest only) reaches the loader's verdict on the new shapes and on
    /// Phyrexian mana (manaPatternPhyrexian, C4 review finding): a manaCost and an attackCost cost from 0.28, refused in 0.27.</summary>
    [MtgTest]
    public static void Test_B5_ManifestOracle_AgreesOnNewShapesAndPhyrexian()
    {
        foreach (var card in new[] { Blackblade, Takeno })
            foreach (var ver in new[] { "0.28", V })
                CostModifierTests.OracleAgrees(card, ver, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.Single());
        string phyrexian = "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}{W/P}\",\"types\":[\"Artifact\"]}";
        string attack = "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{2}\",\"types\":[\"Enchantment\"],\"abilities\":["
            + "{\"kind\":\"static\",\"static\":\"attackCost\",\"cost\":\"{W/P}\",\"defender\":\"you\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}]}";
        foreach (var (card, ver, ok) in new[] { (phyrexian, "0.27", false), (phyrexian, "0.28", true), (attack, "0.28", true), (attack, V, true) })
        {
            var d = CostModifierTests.Load(card, ver);
            CostModifierTests.OracleAgrees(card, ver, d);
            if (ok) Assert.True(d.Supported, $"{ver}: {d.UnsupportedReason}"); else Assert.False(d.Supported, ver + ": refused");
        }
    }

    private static string Outcome(string file, out string reason)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/" + file))));
        var r = doc.RootElement.GetProperty("results")[0];
        reason = r.GetProperty("reason").GetString()!;
        return r.GetProperty("outcome").GetString()!;
    }

    private static void CheckerFix(string file, CheckCard.B5CheckerAblation ablation, string passNote, string failNote)
    {
        Assert.Equal("pass", Outcome(file, out var why), why);
        if (passNote.Length > 0) Assert.True(why.Contains(passNote), why);
        CheckCard.TestB5CheckerAblation = ablation;
        try { Assert.Equal("fail", Outcome(file, out var ab), ab); Assert.True(ab.Contains(failNote), ab); }
        finally { CheckCard.TestB5CheckerAblation = CheckCard.B5CheckerAblation.None; }
    }

    /// <summary>C4's held-back cards (compiler review 8fb1bb1): the checker now passes each, and fails it again with its fix ablated.
    /// Opal-Eye: a defender with bushido is only probed as a blocker (it can't attack, 702.3b).</summary>
    [MtgTest]
    public static void Test_B5_Checker_OpalEye_DefenderNotSentToAttack()
        => CheckerFix("b5-opal.json", CheckCard.B5CheckerAblation.Defender, "", ""); // ablated: the probe sends the defender to attack and fails

    /// <summary>Dragonborn Champion: a dealsDamage watcher with amountAtLeast 5 is driven by one hit of 5 or more.</summary>
    [MtgTest]
    public static void Test_B5_Checker_Dragonborn_AmountAtLeastDriven()
        => CheckerFix("b5-dragonborn.json", CheckCard.B5CheckerAblation.AmountAtLeast, "watcher trigger(s) driven", "never");

    /// <summary>Torbran: the addDamage smoke probe has a red source of its controller's hit an opponent; the damage is power + 2.</summary>
    [MtgTest]
    public static void Test_B5_Checker_Torbran_AddDamageProbe()
        => CheckerFix("b5-torbran.json", CheckCard.B5CheckerAblation.AddDamage, "damage/addDamage applied", "has no smoke probe");

    /// <summary>Reliquary Tower (E4 review): the land smoke checks that its controller has no maximum hand size and the opponent
    /// keeps seven; ablated, the note is gone.</summary>
    [MtgTest]
    public static void Test_B5_Checker_ReliquaryTower_HandSizeChecked()
    {
        Assert.Equal("pass", Outcome("b5-tower.json", out var why), why);
        Assert.True(why.Contains("no maximum hand size (you), seven (opponent)"), why);
        CheckCard.TestNoHandSizeCheckAblation = true;
        try { Assert.Equal("pass", Outcome("b5-tower.json", out var ab), ab); Assert.False(ab.Contains("no maximum hand size"), "ablated: no check: " + ab); }
        finally { CheckCard.TestNoHandSizeCheckAblation = false; }
    }

    /// <summary>The new cards' probe files pass the checker end to end (Blackblade Reforged, Takeno).</summary>
    [MtgTest]
    public static void Test_B5_Checker_NewCardsPass()
    {
        foreach (var f in new[] { "b5-blackblade.json", "b5-takeno.json" })
            Assert.Equal("pass", Outcome(f, out var why), f + ": " + why);
    }

    /// <summary>Torbran's `colors` is read in `replaces.source` (DamageSourceFields), not by the dealsDamage watcher: the manifest
    /// names it under `replacementSource`, and `amountSource` keeps the watcher's controller only.</summary>
    [MtgTest]
    public static void Test_B5_Manifest_ReplacementSourceListsColors()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var rs = doc.RootElement.GetProperty("v06").GetProperty("replacementSource").GetProperty("fields").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.True(rs.Contains("colors") && rs.Contains("controller"), "replacementSource.fields: " + string.Join(",", rs));
        var am = doc.RootElement.GetProperty("v06").GetProperty("amountSource").GetProperty("fields").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.False(am.Contains("colors"), "amountSource (the watcher) does not read colors");
    }
}
