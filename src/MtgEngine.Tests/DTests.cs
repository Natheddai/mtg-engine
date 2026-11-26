using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
// Slice D (ruling 19f32e5). D0: check-card runs the entry check on every permanent (lands included) and the published
// checker reads only its argument. D1/D2 tests are in this file too (commander-identity mana, Treasure).

namespace MtgEngine.Tests;

public static class DTests
{
    private const string GladeDoc =
        "{\"schemaVersion\":\"0.11\",\"cards\":[{\"id\":\"d_glade\",\"oracleId\":\"d_glade\",\"name\":\"Cinder Glade\",\"types\":[\"Land\"],"
        + "\"subtypes\":[\"Mountain\",\"Forest\"],\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},"
        + "\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\",\"unless\":{\"condition\":\"controls\","
        + "\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"atLeast\":2}}]}]}";

    private static string ReasonOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    [MtgTest]
    public static void Test_D0_CheckCard_LandReportsItsEntryCheck()
    {
        string r = ReasonOf(CheckCard.RunJson(GladeDoc), "d_glade");
        Assert.Equal("pass|smoke scenario completed; state valid; entry replacements ok (1 applied on entry, 1 with unless judged on the board)", r);
    }

    [MtgTest]
    public static void Test_D0_Ablation_SkipEntryCheckOnLands_NoEntryNote()
    {
        CheckCard.TestSkipEntryCheckOnNonCreatures = true;
        try
        {
            string r = ReasonOf(CheckCard.RunJson(GladeDoc), "d_glade");
            Assert.Equal("pass|smoke scenario completed; state valid", r); // the pre-D0 gap: the land's entry replacement goes unreported
        }
        finally { CheckCard.TestSkipEntryCheckOnNonCreatures = false; }
    }

    [MtgTest]
    public static void Test_D0_EmbeddedCardsEqualCardsJson()
    {
        // The published check-card stages from EmbeddedCards (it reads no file but its argument); it must be src/cards.json.
        string? path = null;
        string dir = System.IO.Directory.GetCurrentDirectory();
        for (int i = 0; i < 8 && dir != null && path == null; i++)
        {
            string p = System.IO.Path.Combine(dir, "src", "cards.json");
            if (System.IO.File.Exists(p)) path = p;
            dir = System.IO.Path.GetDirectoryName(dir)!;
        }
        Assert.NotNull(path, "src/cards.json not found from the working directory");
        using var a = JsonDocument.Parse(EmbeddedCards.Json);
        using var b = JsonDocument.Parse(System.IO.File.ReadAllText(path!));
        Assert.Equal(b.RootElement.GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""),
            a.RootElement.GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""));
    }
}
