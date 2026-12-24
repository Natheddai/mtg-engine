using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using Ab = MtgEngine.GameEngine.PlayFromExileAblation;

namespace MtgEngine.Tests;

/// <summary>D99, the card checker's side: what is refused by name, the DSL version gate (I13), the loader against the manifest oracle, and check-card.</summary>
public static partial class PlayFromExileTests
{
    private static CardDefinition Load(string card, string dsl = "0.43") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + dsl + "\",\"cards\":[" + card + "]}").All.Single(d => d.AdventureOf == null);

    /// <summary>The ruling's "refused by name" list, each for the loader and the manifest oracle; nothing of this slice loads in v0.42 (I13).</summary>
    [MtgTest]
    public static void Test_PlayExile_RefusedByName_AndTheVersionGate()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        string top = ExileTop("untilEndOfTurn"), siege = Real(Files[1]), hawk = Real(Files[2]), choice = "\"choose\":\"word\",\"options\":[\"Khans\",\"Dragons\"]";
        string With(string more) => C("x", "Artifact", "", Does(top[..^1] + "," + more + "}"));
        string Swap(string s, string a, string b) { if (!s.Contains(a, StringComparison.Ordinal)) throw new Exception("setup: no " + a); return s.Replace(a, b); }
        foreach (var (card, what) in new[]
        {
            (With("\"castOnly\":true"), "cast only"), (With("\"filter\":{\"of\":\"card\",\"types\":[\"Creature\"]}"), "a filter"), (With("\"free\":true"), "without paying"), (With("\"anyMana\":true"), "mana of any type"),
            (With("\"faceDown\":true"), "face down"), (With("\"choose\":1"), "choose one of them"), (C("x", "Artifact", "", Does(ExileTop("whileExiled"))), "for as long as it remains exiled"),
            (C("x", "Artifact", "", Does(Swap(top, "\"controller\":\"you\"", "\"controller\":\"opponent\",\"mode\":\"each\""))), "another player's library"), (C("x", "Artifact", "", Does(ExileTop("untilEndOfTurn", "0"))), "no cards"),
            (Swap(siege, "\"ifChosen\":\"Khans\"", "\"ifChosen\":\"Mardu\""), "a word the card doesn't offer"), (Swap(siege, choice, "\"choose\":\"word\",\"options\":[\"Khans\"]"), "one word"), (Swap(siege, choice, "\"choose\":\"word\""), "no words"),
            (Swap(siege, choice, "\"choose\":\"color\""), "a word that is never chosen"), (Swap(siege, "\"ifChosen\":\"Khans\",", ""), "an idle word"),
            (C("x", "Artifact", "", AsWord, Does(Gain(1))[..^1] + ",\"ifChosen\":\"A\"}", Upkeep("B")), "ifChosen on an activated ability"),
            (C("x", "Artifact", "", AsWord, "{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\",\"ifChosen\":\"A\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"]}}", Upkeep("B")), "ifChosen on a static ability"),
            (Swap(hawk, "\"times\":2", "\"times\":0"), "no damage"), (Swap(hawk, "\"controller\":\"opponent\"", "\"controller\":\"you\""), "damage to you"), (Swap(hawk, "yourNextEndStep\",\"ability", "nextUpkeep\",\"ability"), "another step"),
            (Swap(hawk, "\"node\":\"exileTop\"", "\"node\":\"draw\"").Replace(",\"play\":\"untilYourNextEndStep\"", ""), "a delayed ability with no exile before it"),
        })
        {
            var d = Load(card); Assert.True(!d.Supported && !string.IsNullOrEmpty(d.UnsupportedReason), what + " is refused"); Assert.False(oracle.Check(card, "0.43").Supported, what + ": the oracle agrees");
        }
        Assert.Contains(Load(Swap(siege, "\"ifChosen\":\"Khans\"", "\"ifChosen\":\"Mardu\"")).UnsupportedReason!, "Mardu"); // by name
        // a count with `stats` belongs to an effect; a static's count, which the layers read, still refuses it (613.8)
        string bonus(string more) => C("x", "Creature", PT, "{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"self\":true},\"duration\":\"whileSourceRemains\",\"power\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"" + more + "}},\"toughness\":0}");
        Assert.True(Load(bonus("")).Supported && !Load(bonus(",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]")).Supported && !oracle.Check(bonus(",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]"), "0.43").Supported, "stats in a static's count");
        foreach (var card in Files.Select(Real)) { Assert.True(Load(card).Supported && oracle.Check(card, "0.43").Supported, "v0.43: " + Load(card).UnsupportedReason); Assert.True(!Load(card, "0.42").Supported && !oracle.Check(card, "0.42").Supported, "v0.42 is frozen"); }
    }
    private const string AsWord = "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"choose\",\"choose\":\"word\",\"options\":[\"A\",\"B\"]},\"duration\":\"indefinite\"}";
    private static string Upkeep(string word) => "{\"kind\":\"triggered\",\"ifChosen\":\"" + word + "\",\"trigger\":{\"on\":\"upkeep\",\"source\":{\"of\":\"any\",\"controller\":\"you\"}},\"effects\":[" + Gain(1) + "]}";

    [MtgTest]
    public static void Test_PlayExile_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "opponent", "each", "permanent", "player", "card", "any", "exileTop", "delayed", "scry", "draw", "damage", "untilEndOfTurn", "yourNextEndStep", "Khans", "Dragons", "word", "color", "count", "stillExiled", "power", "triggered", "activated", "upkeep" };
        foreach (var card in Files.Select(Real).Concat(new[] { Load(C("p_s", "Sorcery", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + ExileTop("untilEndOfTurn", "2") + "," + Gain(1) + "]}")).Supported ? C("p_s", "Sorcery", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + ExileTop("untilEndOfTurn", "2") + "," + Gain(1) + "]}") : throw new Exception("setup: a spell's list") }))
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words, everywhere: true)
                .Where(m => !(m.What.Contains("$.abilities[0]", StringComparison.Ordinal) && !m.What.Contains(".options", StringComparison.Ordinal) && card.Contains("\"abilities\":[{\"kind\":\"replacement\"", StringComparison.Ordinal)))) // as E7a: the manifest doesn't list an entry replacement's inner words
            {
                cells++;
                var o = oracle.Check(mutant, "0.43"); CardDefinition d;
                try { d = Load(mutant); } catch (Exception ex) { bad.Add($"{what}: the loader throws {ex.GetType().Name}"); continue; }
                if (d.Supported != o.Supported) bad.Add($"{d.Id} {what}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
            }
        Assert.True(cells > 500 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(30)));
    }

    /// <summary>check-card plays what was exiled, once for each word, and Dragonhawk through its end step; it notices each fault, and a copy without the copied static
    /// abilities (step 0).</summary>
    [MtgTest]
    public static void Test_PlayExile_CheckCard_DrivesTheCards()
    {
        string Check(string file) => CheckCard.RunJson(Shape(file));
        string cori = Check(Files[0]), siege = Check(Files[1]), hawk = Check(Files[2]);
        Assert.Contains(cori, "2 exiled cards played, 0 left"); Assert.Contains(siege, "Khans: its ability only; 2 exiled cards played"); Assert.Contains(siege, "Dragons: its ability only"); Assert.Contains(hawk, "4 exiled cards played, 2 left, 2 damage for them");
        Assert.True(new[] { cori, siege, hawk }.All(x => x.Contains("\"pass\"", StringComparison.Ordinal)), "all pass");
        void Notices(string file, Action<bool> set, string what) { set(true); try { Assert.False(Check(file).Contains("\"pass\"", StringComparison.Ordinal), "check-card notices: " + what); } finally { set(false); } }
        Notices(Files[2], on => GameEngine.TestPlayFromExileAblation = on ? Ab.NoNextEndStep : Ab.None, "playable in the end step");
        Notices(Files[1], on => EffectHooks.TestChosenWordIgnored = on, "both abilities");
        Notices("b3-card-enter-as-copy", on => GameEngine.TestPrintedEntryAbilities = on, "a copy without its static ability");
    }
}
