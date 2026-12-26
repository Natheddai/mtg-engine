// "No more than N creatures can attack [this planeswalker] each combat" (0.3.74, schema v0.46, DECISIONS D108; ruling ENGINE-2026-12-24-planeswalkers, slice 2): The Eternal Wanderer.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>Rule statics that are judged whole, like the effect lists of AbilityShapes (manifest `v06.wholeStatics`): every other form of the node is refused by name.</summary>
internal static class WholeStatics
{
    internal const string AttackLimit = "attackLimit", LoyaltyAtInstantSpeed = "loyaltyAtInstantSpeed", EnteredThisTurn = "enteredThisTurn", ExtraDice = "extraDice", ExtraField = "extra", Since = DslVocabulary.Batch14Since;
    private static readonly SortedDictionary<string, JsonElement> Forms = new(StringComparer.Ordinal)
    {
        [AttackLimit] = JsonDocument.Parse("{\"kind\":\"static\",\"static\":\"" + AttackLimit + "\",\"affected\":{\"self\":true},\"moreThan\":\"$n\",\"duration\":\"whileSourceRemains\"}").RootElement.Clone(),
        [AttackDuties.IfAble] = JsonDocument.Parse("{\"kind\":\"static\",\"static\":\"" + AttackDuties.IfAble + "\",\"affected\":{\"self\":true},\"duration\":\"whileSourceRemains\"}").RootElement.Clone(), // D117 (508.1d)
        [LoyaltyAtInstantSpeed] = JsonDocument.Parse("{\"kind\":\"static\",\"static\":\"" + LoyaltyAtInstantSpeed + "\",\"affected\":{\"self\":true},\"duration\":\"asLongAs\",\"while\":{\"condition\":\"" + EnteredThisTurn + "\"}}").RootElement.Clone(),
        [LibraryTop.See] = JsonDocument.Parse("{\"kind\":\"static\",\"static\":\"" + LibraryTop.See + "\",\"players\":\"you\",\"duration\":\"whileSourceRemains\"}").RootElement.Clone(), // D110 (401.5)
        [ExtraDice] = JsonDocument.Parse("{\"kind\":\"static\",\"static\":\"" + ExtraDice + "\",\"players\":\"you\",\"" + ExtraField + "\":\"$n\",\"duration\":\"whileSourceRemains\"}").RootElement.Clone(), // D109 (706.6)
    };
    internal static IEnumerable<string> Nodes => Forms.Keys;
    /// <summary>The schema version a form came with, where that is later than the first of them.</summary>
    private static readonly Dictionary<string, string> LaterSince = new() { [AttackDuties.IfAble] = AttackDuties.Since };
    internal static string SinceOf(string node) => LaterSince.TryGetValue(node, out var s) ? s : Since;
    internal static string Refused(string node) => node == AttackLimit ? "attackLimit: \"no more than N creatures can attack this\", for as long as its source remains, only"
        : node == AttackDuties.IfAble ? "attacksIfAble: \"this creature attacks each combat if able\", for as long as its source remains, only"
        : node == LibraryTop.See ? "seeTopCard: \"you may look at the top card of your library any time\", for as long as its source remains, only"
        : node == ExtraDice ? "extraDice: \"if you would roll one or more dice, instead roll that many plus N and ignore the N lowest\", for as long as its source remains, only"
        : "loyaltyAtInstantSpeed: this permanent's loyalty abilities, as long as it entered this turn, only";
    /// <summary>Why this static, as the card file writes it, is refused, or null (also for every other node).</summary>
    internal static string? WhyNot(string node, JsonElement a) => Forms.TryGetValue(node, out var f) && !AbilityShapes.Fits(f, a) ? Refused(node) : null;
    /// <summary>The rule static of a form the checker has let through, from its lowered file.</summary>
    internal static RuleStaticDef? Of(string node, JsonElement a)
    {
        string Str(string f) => a.TryGetProperty(f, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        if (node == AttackLimit) return Str("target") == "self" && Str("duration") == "whileSourceRemains" && !a.TryGetProperty("while", out _) && !a.TryGetProperty("whileV06", out _) && !a.TryGetProperty("zone", out _)
            && a.TryGetProperty("moreThan", out var m) && m.TryGetInt32(out int n) && n >= 1 ? new RuleStaticDef(node, null, "this", n) : null;
        if (node == AttackDuties.IfAble) return Str("target") == "self" && Str("duration") == "whileSourceRemains" && !new[] { "while", "whileV06", "zone", "players" }.Any(f => a.TryGetProperty(f, out _)) ? new RuleStaticDef(node, null, "this") : null;
        if (node == LibraryTop.See) return Str("players") == "you" && Str("duration") == "whileSourceRemains" && !new[] { "affected", "target", "while", "whileV06", "zone" }.Any(f => a.TryGetProperty(f, out _)) ? new RuleStaticDef(node, null, "you") : null;
        if (node == ExtraDice) return Str("players") == "you" && Str("duration") == "whileSourceRemains" && !new[] { "affected", "target", "while", "whileV06", "zone" }.Any(f => a.TryGetProperty(f, out _))
            && a.TryGetProperty(ExtraField, out var x) && x.TryGetInt32(out int more) && more >= 1 ? new RuleStaticDef(node, null, "you", more) : null;
        return Str("target") == "self" && Str("duration") == "asLongAs" && Str("whileV06") == "{\"condition\":\"" + EnteredThisTurn + "\"}" && !a.TryGetProperty("zone", out _) ? new RuleStaticDef(node, While: Str("whileV06")) : null;
    }
    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["laterSince"] = LaterSince, ["forms"] = Forms };
}

public sealed partial class GameEngine
{
    /// <summary>508.1c: the most creatures that can be declared as attacking this planeswalker, or null. Its own statics alone say it, so nothing else is looked at.</summary>
    private int? AttackLimitOf(GameObject walker)
    {
        if (Planeswalkers.Off(Planeswalkers.Ablation.LimitIgnored)) return null;
        int? least = null;
        foreach (var rs in EffectHooks.EffectiveRuleStatics(walker, State, Cards)) if (rs.Node == WholeStatics.AttackLimit) least = Math.Min(least ?? rs.N, rs.N);
        return least;
    }

    /// <summary>508.1c (I15): why a declaration sends too many creatures at one planeswalker, or null. Counted for this declaration, so afresh for each combat; attacks on its controller don't count.</summary>
    private string? WhyTooMany(ImmutableArray<AttackAssignment> declared)
    {
        foreach (var g in declared.Where(a => a.PlaneswalkerId != null).GroupBy(a => a.PlaneswalkerId!.Value))
            if (g.Count() > 1 && State.Objects.TryGetValue(g.Key, out var o) && AttackLimitOf(o) is int most && g.Count() > most)
                return $"No more than {most} creature{(most == 1 ? "" : "s")} can attack {BlockLabel(g.Key)} each combat (508.1c).";
        return null;
    }

    /// <summary>606.3 with "as long as this entered this turn, ... any time you could cast an instant": for whoever controls it in that turn; a new object is new (400.7).</summary>
    private bool LoyaltyAtInstantSpeed(GameObject o)
        => !Planeswalkers.Off(Planeswalkers.Ablation.SorceryOnly) && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == WholeStatics.LoyaltyAtInstantSpeed);
}
