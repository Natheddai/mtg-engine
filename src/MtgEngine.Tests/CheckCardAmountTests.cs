using System;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.27 (ruling 708cf4d item 1; compiler finding 1 at `095205a`): check-card's spell smoke stage compared every amount
/// with the card's fixed `EffectValue`, so a correct computed-amount spell failed ("player 1 life 20 != 19 after targeted damage"
/// for a Dogpile with no attackers, "damage amount 5 != 1" for a Spitting Earth with five Mountains). It now reads the amount with
/// `Amounts.Evaluate` on the state just before resolution. Three computed-amount spells: a count, a greatest, and a 0 result.
/// Ablation `CheckCard.TestFixedExpectedAmount` (the old comparison) fails all three.</summary>
public static class CheckCardAmountTests
{
    private const string MyMountains = "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Mountain\"]}";
    private const string Creatures = "{\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string MyAttackers = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"],\"attacking\":true}";
    private const string TgtCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string TgtPlayer = "{\"mode\":\"target\",\"of\":\"player\"}";
    private static string Spell(string id, string targets, string effect)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}{R}\",\"types\":[\"Sorcery\"],"
           + "\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]}}";
    private static string Dmg(string amount, string target) => "{\"node\":\"damage\",\"amount\":" + amount + ",\"target\":" + target + "}";

    // "Deals damage to target creature equal to the number of Mountains you control." (Spitting Earth)
    private static readonly string Earth = Spell("cc_earth", "targetCreature", Dmg("{\"kind\":\"count\",\"of\":" + MyMountains + "}", TgtCreature));
    // "Deals damage to target creature equal to the greatest power among creatures." (the target grizzly: 2)
    private static readonly string Greatest = Spell("cc_greatest", "targetCreature", Dmg("{\"kind\":\"greatest\",\"stat\":\"power\",\"of\":" + Creatures + "}", TgtCreature));
    // "Deals damage to target player equal to the number of attacking creatures you control." (Dogpile, cast with none: 0)
    private static readonly string Dogpile = Spell("cc_dogpile", "targetPlayer", Dmg("{\"kind\":\"count\",\"of\":" + MyAttackers + "}", TgtPlayer));

    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.18\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static (string Outcome, string Reason)[] Check()
    {
        using var doc = JsonDocument.Parse(CheckCard.RunJson(Doc(Earth, Greatest, Dogpile)));
        return doc.RootElement.GetProperty("results").EnumerateArray()
            .Select(r => (r.GetProperty("outcome").GetString()!, r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString())).ToArray();
    }

    [MtgTest]
    public static void Test_CC_ComputedAmountSpells_PassCheckCard()
    {
        var res = Check();
        Assert.Equal(3, res.Length, "three cards checked");
        foreach (var (o, why) in res) Assert.Equal("pass", o, why);
        CheckCard.TestFixedExpectedAmount = true;
        try
        {
            var abl = Check();
            foreach (var (o, why) in abl)
            {
                Assert.Equal("fail", o, "ablation TestFixedExpectedAmount must fail " + why);
                Console.WriteLine($"  ablation TestFixedExpectedAmount: {why}");
            }
        }
        finally { CheckCard.TestFixedExpectedAmount = false; }
    }
}
