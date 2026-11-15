using System;
using System.Collections.Generic;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice B1 (0.3.1) test-side cards (generic mana costs, so any basic land pays them): invented "Zorvax" cards from the reviewer's scenarios-activated-reviewed.txt
/// (B01-B40), written as DSL v0.6 files, plus two dies-replacement creatures so the fuzz can pause inside an activation.
/// Merged over the base cards like ExamplePool (ruling 50fa442 ask 4: contract/examples stays frozen).</summary>
public static class BCards
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string Opp = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}";
    private const string TgtCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string TgtAny = "{\"mode\":\"target\",\"of\":\"any\"}";
    private const string TgtPlayer = "{\"mode\":\"target\",\"of\":\"player\"}";
    private const string Self = "{\"self\":true}";

    private static string Card(string id, string type, string cost, int p, int t, string abilities, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"],"
           + (type == "Creature" ? "\"power\":" + p + ",\"toughness\":" + t + "," : "") + extra + "\"abilities\":[" + abilities + "]}";
    public static string Act(string costs, string effect, string more = "")
        => "{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[" + effect + "]" + more + "}";
    public const string Tap = "{\"cost\":\"tap\"}";
    public const string Untap = "{\"cost\":\"untap\"}";
    public static string Mana(string m) => "{\"cost\":\"mana\",\"amount\":\"" + m + "\"}";
    public const string SacSelf = "{\"cost\":\"sacrifice\",\"selector\":" + Self + "}";
    public const string DiscardSelf = "{\"cost\":\"discard\",\"selector\":" + Self + "}";
    public static string Discard(int n) => "{\"cost\":\"discard\",\"count\":" + n + "}";
    public static string Life(int n) => "{\"cost\":\"payLife\",\"amount\":" + n + "}";
    public static string Counters(int n) => "{\"cost\":\"removeCounters\",\"kind\":\"p1p1\",\"count\":" + n + "}";
    public static string Draw(int n) => "{\"node\":\"draw\",\"count\":" + n + ",\"target\":" + You + "}";
    public static string Gain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    public static string Dmg(int n, string tgt) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":" + tgt + "}";
    public static string Lose(int n, string tgt) => "{\"node\":\"loseLife\",\"amount\":" + n + ",\"target\":" + tgt + "}";
    public static string Grow(int n) => "{\"node\":\"addCounters\",\"count\":" + n + ",\"kind\":\"p1p1\",\"target\":" + TgtCreature + "}";
    private const string DiesTrigger = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}";

    public static readonly string[] V06 =
    {
        Card("zorvax_archer", "Creature", "{3}", 2, 3, Act(Tap, Dmg(1, TgtCreature))),                                   // B01/B33/B36
        Card("zorvax_slinger", "Creature", "{3}", 2, 2, Act(Tap, Dmg(2, TgtAny))),                                       // B20
        Card("zorvax_martyr", "Creature", "{2}", 1, 1, Act(Tap + "," + SacSelf, Gain(4))),                              // B09
        Card("zorvax_mourner", "Creature", "{2}", 1, 1, Act(Mana("{1}") + "," + SacSelf, Gain(2)) + "," + DiesTrigger),                      // sacrifice cost + dies trigger
        Card("zorvax_flinger", "Creature", "{3}", 2, 2, Act(Mana("{1}") + "," + SacSelf, Dmg(2, TgtCreature))),          // B03 analog
        Card("zorvax_bomber", "Creature", "{3}", 3, 2, Act(Tap + "," + SacSelf, Dmg(3, TgtCreature)), "\"keywords\":[\"lifelink\"],"), // B11 analog (LKI)
        Card("zorvax_leech", "Creature", "{2}", 1, 1, Act(Life(2) + "," + Tap, Draw(1))),                                // B04
        Card("zorvax_pact", "Creature", "{3}", 0, 4, Act(Life(3), Draw(1))),                                             // B14/B15
        Card("zorvax_rummager", "Creature", "{2}", 1, 2, Act(Discard(1) + "," + Tap, Draw(2))),                          // B13/B40
        Card("zorvax_squire", "Creature", "{2}", 2, 2, Act(Tap, Gain(2))),                                               // B05
        Card("zorvax_mystic", "Creature", "{3}", 1, 3, Act(Tap, Gain(1)) + "," + Act(Untap, Draw(1)), "\"entersTapped\":true,"), // B08 FIX
        Card("zorvax_banner", "Creature", "{2}", 0, 2, Act(Mana("{3}"), Gain(3), ",\"timing\":\"sorcery\"")),               // B17-B19
        Card("zorvax_harp", "Creature", "{2}", 0, 2, Act(Mana("{1}"), Draw(1), ",\"limit\":\"oncePerTurn\"")),              // B21-B24
        Card("zorvax_grove", "Land", "", 0, 0, Act(Mana("{1}") + "," + Tap, Draw(1))),                                      // a land's {T} is never sick
        Card("zorvax_grower", "Creature", "{2}", 1, 1, Act(Mana("{2}"), Grow(1))),
        Card("zorvax_shedder", "Creature", "{2}", 2, 2, Act(Counters(1), Dmg(1, TgtAny))),
        Card("zorvax_hexer", "Creature", "{2}", 1, 1, Act(Mana("{1}") + "," + Tap, Lose(1, Opp))),
        Card("zorvax_witch", "Creature", "{2}", 1, 1, Act(Mana("{1}"), Lose(1, TgtPlayer))),
        Card("zorvax_cycler", "Instant", "{4}", 0, 0, Act(Mana("{1}") + "," + DiscardSelf, Draw(1), ",\"zone\":\"hand\""),
            "\"spell\":{\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":" + You + "}]},"),                    // cycling-like
        Card("zorvax_pyre", "Creature", "{2}", 1, 1, Act(Life(1) + "," + SacSelf, Dmg(2, TgtAny))),                             // §4: pay life, then sacrifice
    };

    private const string Mine = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    public static string AddMana(string color, string more = "") => "{\"node\":\"addMana\",\"color\":\"" + color + "\",\"target\":" + You + more + "}";
    public static string Pump(int p, int t, string tgt, string dur = "") => "{\"node\":\"pump\",\"power\":" + p + ",\"toughness\":" + t + ",\"target\":" + tgt
        + (dur == "" ? "" : ",\"duration\":\"" + dur + "\"") + "}";
    public static string Grant(string kw, string tgt) => "{\"node\":\"grantKeyword\",\"keyword\":\"" + kw + "\",\"target\":" + tgt + "}";
    public static string Steal(string dur) => "{\"node\":\"gainControl\",\"target\":" + TgtCreature + ",\"duration\":\"" + dur + "\"}";
    public const string SelfSel = Self, TargetCreatureSel = TgtCreature, MineSel = Mine;

    /// <summary>Slice B2 (0.3.2) cards, DSL v0.7: mana abilities (605.1a), effect lists, resolution-created continuous effects.</summary>
    public static readonly string[] V07 =
    {
        Card("zorvax_dork", "Creature", "{1}", 1, 1, Act(Tap, AddMana("G"))),                                           // non-land {T}: add {G} (sick)
        Card("zorvax_prism", "Creature", "{2}", 0, 1, Act(Tap, AddMana("W", ",\"orColors\":[\"U\",\"B\",\"R\",\"G\"]"))), // any color
        Card("zorvax_border", "Land", "", 0, 0, Act(Tap, AddMana("R", ",\"orColors\":[\"W\"]"))),                      // {R} or {W}
        Card("zorvax_painland", "Land", "", 0, 0, Act(Tap, AddMana("B") + "," + Dmg(1, You))),                         // painland [addMana, damage you]
        Card("zorvax_ritualist", "Creature", "{2}", 1, 1, Act(SacSelf, AddMana("R", ",\"amount\":2"))),               // sacrifice: add {R}{R}
        Card("zorvax_seer", "Creature", "{2}", 1, 1, Act(Tap, AddMana("U") + "," + Draw(1))),                          // 605.1a: draw -> not a mana ability
        Card("zorvax_shard", "Creature", "{2}", 1, 1, Act(Tap, AddMana("R") + "," + Dmg(1, TgtCreature))),            // 605.1a: targeted -> stack
        Card("zorvax_brute", "Creature", "{2}", 2, 2, Act(Mana("{1}"), Pump(1, 1, Self))),                              // firebreathing-like
        Card("zorvax_captain", "Creature", "{3}", 2, 2, Act(Mana("{2}") + "," + Tap, Pump(1, 0, Mine))),                 // team pump, locked set
        Card("zorvax_coach", "Creature", "{2}", 1, 2, Act(Tap, Pump(2, 2, TgtCreature) + "," + Gain(1))),               // targeted pump + gain
        Card("zorvax_wingsmith", "Creature", "{2}", 1, 1, Act(Mana("{1}"), Grant("flying", TgtCreature))),
        Card("zorvax_thief", "Creature", "{3}", 1, 1, Act(Mana("{2}") + "," + Tap, Steal("untilEndOfTurn"))),          // threaten-like
        Card("zorvax_tyrant", "Creature", "{4}", 2, 2, Act(Mana("{3}") + "," + SacSelf, Steal("indefinite"))),         // control persists after source leaves
    };

    /// <summary>Dies replacements (v0.2 shape, as ReplacementOrderTests): two at once make a sacrifice cost pause (616.1). Neither is
    /// "skip": a skipped lethal-damage death loops the SBA pass forever (pre-existing; reported, not fixed here).</summary>
    public static readonly string[] Replacements =
    {
        "{\"id\":\"zorvax_rest\",\"oracleId\":\"zorvax_rest\",\"name\":\"zorvax_rest\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"each\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"exile\"},\"duration\":\"indefinite\"}]}",
        "{\"id\":\"zorvax_hush\",\"oracleId\":\"zorvax_hush\",\"name\":\"zorvax_hush\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"dies\",\"scope\":\"you\"},\"instead\":{\"node\":\"moveZone\",\"destination\":\"hand\"},\"duration\":\"indefinite\"}]}",
        "{\"id\":\"zorvax_ward_life\",\"oracleId\":\"zorvax_ward_life\",\"name\":\"zorvax_ward_life\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeLoss\",\"scope\":\"you\"},\"instead\":{\"node\":\"skip\"},\"duration\":\"indefinite\"}]}",
        "{\"id\":\"zorvax_ward_life2\",\"oracleId\":\"zorvax_ward_life2\",\"name\":\"zorvax_ward_life2\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"subtypes\":[\"Spirit\"],\"power\":1,\"toughness\":1,"
            + "\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeLoss\",\"scope\":\"you\"},\"instead\":{\"node\":\"skip\"},\"duration\":\"indefinite\"}]}",
    };

    public static IEnumerable<CardDefinition> Load()
        => DslLoader.LoadFromJson("{\"schemaVersion\":\"0.6\",\"cards\":[" + string.Join(",", V06) + "]}").All
            .Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.7\",\"cards\":[" + string.Join(",", V07) + "]}").All)
            .Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", Replacements) + "]}").All);

    public static string[] Ids => Load().Select(d => d.Id).ToArray();

    private static CardDatabase? _db;
    /// <summary>Base cards + these cards.</summary>
    public static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in Load()) merged[d.Id] = d;
        return _db = new CardDatabase(merged.Values);
    }
}
