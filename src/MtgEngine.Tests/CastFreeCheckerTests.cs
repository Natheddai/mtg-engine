using System;
using System.Collections.Generic;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using Ab = MtgEngine.GameEngine.CastFreeAblation;

namespace MtgEngine.Tests;

/// <summary>D100, the card checker's side: what is refused by name, the DSL version gate (I13), the sentence, the loader against the manifest oracle, and check-card.</summary>
public static partial class CastFreeTests
{
    private static CardDefinition Load(string card, string dsl = "0.44") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + dsl + "\",\"cards\":[" + card + "]}").All.Single(d => d.AdventureOf == null);

    /// <summary>The ruling's "refused by name" list, for the loader and the manifest oracle; nothing of this slice loads in v0.43.</summary>
    [MtgTest]
    public static void Test_CastFree_RefusedByName_AndTheVersionGate()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string f = Free();
        string With(string more) => C("x", "Artifact", "", Does(f[..^1] + "," + more + "}"));
        string Swap(string a, string b) { if (!f.Contains(a, StringComparison.Ordinal)) throw new Exception("setup: no " + a); return C("x", "Artifact", "", Does(f.Replace(a, b))); }
        foreach (var (card, what) in new[]
        {
            (Swap("\"from\":\"hand\"", "\"from\":\"exile\""), "from exile"), (Swap("\"from\":\"hand\"", "\"from\":\"graveyard\""), "from the graveyard"), (Swap("\"from\":\"hand\",", ""), "from nowhere named"),
            (With("\"count\":2"), "more than one spell"), (With("\"copy\":true"), "a copy"), (With("\"cost\":\"{2}\""), "by paying something"), (Swap("\"controller\":\"you\"", "\"controller\":\"opponent\""), "an opponent casting"),
            (Swap("\"optional\":true", "\"optional\":false"), "having to cast"), (Swap("\"optional\":true,", ""), "no \"may\""), (Swap("\"compare\":\"<=\"", "\"compare\":\">=\""), "at least"),
            (Swap(",\"compare\":\"<=\"", ""), "a mana value without its comparison"), (Swap("\"manaValue\":5,", ""), "a comparison without its mana value"), (Swap("\"manaValue\":5", "\"manaValue\":-1"), "a negative mana value"),
            (C("x", "Artifact", "", Does(f, f)), "two casts in one ability"), (C("x", "Sorcery", List("none", f, f)), "two casts in one spell"),
            (C("x", "Artifact", "", Does(Free(filter: "\"controller\":\"you\""))), "whose spell"),
        })
        {
            var d = Load(card); Assert.True(!d.Supported && !string.IsNullOrEmpty(d.UnsupportedReason), what + " is refused"); Assert.False(oracle.Check(card, "0.44").Supported, what + ": the oracle agrees");
        }
        foreach (var card in Files.Select(Real)) { Assert.True(Load(card).Supported && oracle.Check(card, "0.44").Supported, "v0.44: " + Load(card).UnsupportedReason); Assert.True(!Load(card, "0.43").Supported && !oracle.Check(card, "0.43").Supported, "v0.43 is frozen"); }
        Assert.Contains(Describe.Card(Load(Real(Files[0]))), "You may cast a spell from your hand with mana value 5 or less without paying its mana cost.");
        Assert.Contains(Describe.Card(Load(Real(Files[1]))), "You may cast a spell from your hand with mana value less than or equal to that damage without paying its mana cost");
    }

    [MtgTest]
    public static void Test_CastFree_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "opponent", "each", "permanent", "player", "spell", "card", "any", "castFree", "draw", "hand", "exile", "<=", "=", ">=", "eventAmount", "count", "dealsDamage", "Creature", "Instant", "W", "triggered", "activated" };
        foreach (var card in Files.Select(Real).Append(C("x", "Artifact", "", Does(Free("\"manaValue\":3,\"compare\":\"=\"", "\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\"],\"colors\":[\"R\"]")))).Append(C("x", "Sorcery", List("none", Draw(1), Free(""), Gain(2, ",\"ifYouDid\":true")))))
        {
            Assert.True(Load(card).Supported, "setup: " + Load(card).UnsupportedReason);
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words, everywhere: true))
            {
                cells++; var o = oracle.Check(mutant, "0.44"); CardDefinition d;
                try { d = Load(mutant); } catch (Exception ex) { bad.Add($"{what}: the loader throws {ex.GetType().Name}"); continue; }
                if (d.Supported != o.Supported) bad.Add($"{d.Id} {what}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
            }
        }
        Assert.True(cells > 500 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(30)));
    }

    /// <summary>The schema step (I13): <c>from</c> took an object and now also takes "hand". A type widened to a list that still holds it is an addition; any other change of type stays breaking.</summary>
    [MtgTest]
    public static void Test_CastFree_SchemaDiff_AWidenedType()
    {
        static string S(string minor, string type) => "{\"$id\":\"x/card-dsl.v0." + minor + ".json\",\"properties\":{\"schemaVersion\":{\"pattern\":\"^0." + minor + "\"},\"from\":{\"type\":" + type + "}}}";
        static bool Breaks(string a, string b) => !System.Text.Json.JsonDocument.Parse(SchemaDiff.CompareJson(S("1", a), S("2", b))).RootElement.GetProperty("compatible").GetBoolean();
        Assert.True(!Breaks("\"object\"", "[\"object\",\"string\"]"), "wider"); Assert.True(Breaks("\"object\"", "[\"string\"]") && Breaks("\"object\"", "\"string\"") && Breaks("[\"object\",\"string\"]", "\"object\""), "another type, or a narrower one");
    }

    [MtgTest]
    public static void Test_CastFree_CheckCard_DrivesTheCards()
    {
        string Check(string file) => CheckCard.RunJson(Shape(file));
        foreach (string file in Files)
        {
            string said = Check(file); Assert.Contains(said, "a free cast taken once and declined once"); Assert.Contains(said, "\"pass\"");
            GameEngine.TestCastFreeAblation = Ab.TimingChecked | Ab.LimitOne; try { Assert.False(Check(file) == said, "check-card notices: only instants, only mana value 1"); } finally { GameEngine.TestCastFreeAblation = Ab.None; }
        }
    }
}
