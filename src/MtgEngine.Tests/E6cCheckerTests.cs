using System;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.52 (E6c, ruling ENGINE-2026-12-19-checker-gaps; compiler review of 6932ea9): the check-card verdicts the compiler could not
/// use were the checker's own gaps, not the cards'. Spell scry (701.22a) alone and at the front of a list; "destroy target artifact /
/// enchantment" with no such permanent on the board (115.1, 601.2c); "draw two, then discard two" (121.1, 701.9a); an enter trigger that
/// returns "a creature you control" (the probe was its own only choice); an activated "return target [type] card from your graveyard"
/// with an empty graveyard (115.1, 602.2b). Each test names the cards of the compiler's list it stands for; each has an ablation of its
/// fix (a test must fail).</summary>
public static class E6cCheckerTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Card(string id, string name, string mana, string types, string body, string colors = "[]")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"" + mana + "\",\"types\":[" + types + "],\"colorIdentity\":" + colors + body + "}";
    private static string Spell(string id, string name, string mana, string type, string targets, string effects)
        => Card(id, name, mana, "\"" + type + "\"", ",\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}");
    private static string Scry(int n) => "{\"node\":\"scry\",\"target\":" + You + ",\"count\":" + n + "}";
    private static string Draw(int n) => "{\"node\":\"draw\",\"target\":" + You + ",\"count\":" + n + "}";
    private static string Discard(int n) => "{\"node\":\"discard\",\"target\":" + You + ",\"count\":" + n + "}";
    private static string Destroy(string ty) => "{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"types\":[\"" + ty + "\"],\"mode\":\"target\"}}";
    private static string Act(string costs, string ty, string dest)
        => ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"" + dest
           + "\",\"target\":{\"of\":\"card\",\"mode\":\"target\",\"controller\":\"you\",\"zone\":\"graveyard\",\"types\":[\"" + ty + "\"]}}]}]";
    private static string Mana(string a) => "{\"cost\":\"mana\",\"amount\":\"" + a + "\"}";

    internal static readonly string Opt = Spell("e6c_opt", "Opt", "{U}", "Instant", "none", Scry(1) + "," + Draw(1));
    internal static readonly string Preordain = Spell("e6c_preordain", "Preordain", "{U}", "Sorcery", "none", Scry(2) + "," + Draw(1));
    internal static readonly string ScryOnly = Spell("e6c_scry_only", "Scry Only", "{U}", "Sorcery", "none", Scry(2));
    internal static readonly string Shatter = Spell("e6c_shatter", "Shatter", "{1}{R}", "Instant", "targetArtifact", Destroy("Artifact"));
    internal static readonly string Demystify = Spell("e6c_demystify", "Demystify", "{W}", "Instant", "targetEnchantment", Destroy("Enchantment"));
    internal static readonly string CarefulStudy = Spell("e6c_careful", "Careful Study", "{U}", "Sorcery", "none", Draw(2) + "," + Discard(2));
    internal static readonly string Lion = Card("e6c_lion", "Whitemane Lion", "{1}{W}", "\"Creature\"",
        ",\"subtypes\":[\"Cat\"],\"power\":2,\"toughness\":2,\"keywords\":[\"flash\"],\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},"
        + "\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":{\"mode\":\"chosen\",\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}}]}]", "[\"W\"]");
    internal static readonly string Reclamation = Card("e6c_reclamation", "Phyrexian Reclamation", "{1}{B}", "\"Enchantment\"",
        Act(Mana("{1}{B}") + ",{\"cost\":\"payLife\",\"amount\":2}", "Creature", "hand"), "[\"B\"]");
    internal static readonly string Skull = Card("e6c_skull", "Skull of Orm", "{3}", "\"Artifact\"", Act(Mana("{5}") + ",{\"cost\":\"tap\"}", "Enchantment", "hand"));
    internal static readonly string Powder = Card("e6c_powder", "Protomatter Powder", "{3}{W}", "\"Artifact\"",
        Act(Mana("{4}{W}") + ",{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}", "Artifact", "battlefield"), "[\"W\"]");

    private static string Verdict(string card)
    {
        using var doc = JsonDocument.Parse(CheckCard.RunJson("{\"schemaVersion\":\"0.35\",\"cards\":[" + card + "]}"));
        var r = doc.RootElement.GetProperty("results")[0];
        return r.GetProperty("outcome").GetString() + ": " + r.GetProperty("reason").GetString();
    }
    private static void Passes(string card, string what) => Assert.True(Verdict(card).StartsWith("pass", StringComparison.Ordinal), what + " -> " + Verdict(card));

    /// <summary>Opt, Preordain, Foresee (a spell list that starts with scry) and a spell that is scry alone pass the checker and the
    /// engine loader (701.22a). Ablation: the 0.3.51 loader asked the single-effect path about 'scry' ("effect node 'scry' unknown").</summary>
    [MtgTest]
    public static void Test_E6c_SpellScryFirstList_And_ScryAlone_Pass()
    {
        foreach (var c in new[] { Opt, Preordain, ScryOnly }) Passes(c, "scry spell");
        DslLoader.TestE6cNoScrySpellList = true;
        try
        {
            Assert.True(Verdict(Opt).StartsWith("unsupported", StringComparison.Ordinal), "ablation: Opt is refused again: " + Verdict(Opt));
            Assert.True(Verdict(ScryOnly).StartsWith("unsupported", StringComparison.Ordinal), "ablation: scry alone refused: " + Verdict(ScryOnly));
        }
        finally { DslLoader.TestE6cNoScrySpellList = false; }
    }

    /// <summary>The manifest says what the loader does: spell `scry` is in effectsImplemented from 0.34, and the single-effect shape scry.you is in
    /// the spell's effectLists singles (I12: generated from the tables).</summary>
    [MtgTest]
    public static void Test_E6c_Manifest_SpellScryImplemented()
    {
        using var m = JsonDocument.Parse(DslCapabilities.ToJson());
        var spell = m.RootElement.GetProperty("v06").GetProperty("abilityKinds").GetProperty("spell");
        Assert.True(spell.GetProperty("effectsImplemented").EnumerateArray().Any(x => x.GetString() == "scry"), "scry is implemented in a spell");
        Assert.Equal("0.34", spell.GetProperty("effectsImplementedSince").GetProperty("scry").GetString() ?? "", "since v0.34");
        Assert.True(m.RootElement.GetProperty("v06").GetProperty("effectLists").GetProperty("singles").GetProperty("spell").EnumerateArray().Any(x => x.GetString() == "scry.you"), "scry.you is a one-effect spell shape");
    }

    /// <summary>Shatter, Smelt, Battle Display (artifact), Demystify, Quiet Purity (enchantment): the probe board gets a permanent of the target's
    /// type (115.1). Ablation: no helper, "needs a legal target but none exist".</summary>
    [MtgTest]
    public static void Test_E6c_DestroyTargetArtifactOrEnchantment_GetsATarget()
    {
        Passes(Shatter, "Shatter"); Passes(Demystify, "Demystify");
        CheckCard.TestE6cAblation = 1;
        try { Assert.True(Verdict(Shatter).StartsWith("fail", StringComparison.Ordinal) && Verdict(Shatter).Contains("legal target"), "ablation: " + Verdict(Shatter)); }
        finally { CheckCard.TestE6cAblation = 0; }
    }

    /// <summary>Careful Study, Prying Eyes, Thoughtflare: "draw two cards, then discard two cards" leaves the hand one smaller (the card cast),
    /// not two larger. Ablation: the list's discard is ignored, "draw count mismatch".</summary>
    [MtgTest]
    public static void Test_E6c_DrawThenDiscard_HandCount()
    {
        Passes(CarefulStudy, "Careful Study");
        CheckCard.TestE6cAblation = 2;
        try { Assert.True(Verdict(CarefulStudy).Contains("draw count mismatch"), "ablation: " + Verdict(CarefulStudy)); }
        finally { CheckCard.TestE6cAblation = 0; }
    }

    /// <summary>Keymaster Rogue, Shrieking Drake, Storm Sculptor, Whitemane Lion: the enter trigger returns "a creature you control"; a second
    /// creature is on the board, so the probe stays. Ablation: the probe is its own only choice and goes back to hand ("did not enter").</summary>
    [MtgTest]
    public static void Test_E6c_EnterReturnsACreature_ProbeStays()
    {
        Passes(Lion, "Whitemane Lion");
        CheckCard.TestE6cAblation = 4;
        try { Assert.True(Verdict(Lion).StartsWith("fail", StringComparison.Ordinal), "ablation: " + Verdict(Lion)); }
        finally { CheckCard.TestE6cAblation = 0; }
    }

    /// <summary>Phyrexian Reclamation (creature card), Skull of Orm (enchantment card), Protomatter Powder (artifact card): a card of the
    /// target's type is in the graveyard first. Ablation: "no legal target; cannot activate".</summary>
    [MtgTest]
    public static void Test_E6c_ActivatedGraveyardReturn_GetsACard()
    {
        foreach (var c in new[] { Reclamation, Skull, Powder }) Passes(c, "graveyard return");
        CheckCard.TestE6cAblation = 8;
        try { foreach (var c in new[] { Reclamation, Skull, Powder }) Assert.True(Verdict(c).Contains("no legal target"), "ablation: " + Verdict(c)); }
        finally { CheckCard.TestE6cAblation = 0; }
    }
}
