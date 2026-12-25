// The ways to pay for a spell (118.9; 702.34a flashback, 702.96a overload; DECISIONS D101): the loader half. A card with `overload` or `flashback` on its spell is checked and
// parsed as the ordinary card without them; an overloaded spell a second time, with "target" changed to "each". Nothing is written twice in the card file.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MtgEngine;

/// <summary>702.34a: a flashback cost: mana, or tapping one untapped permanent you control that the selector (JSON) matches.</summary>
public sealed record FlashbackDef(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ManaCost? Mana,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tap);

/// <summary>What a cast was paid with (AlternativeCostOption.Kind, PendingCast.Alternative, and CastChoices.Way for the two that change what the spell does).</summary>
internal static class Ways
{
    internal const string Printed = "printed", Free = "free", ManaValue = "manaValue", Overload = "overload", Flashback = "flashback", Sneak = "sneak";
}

/// <summary>The JSON shape of `overload` and `flashback` (manifest `v06.castWays`), read by the checker and the loader.</summary>
internal static class CastWaysShape
{
    internal const string Since = DslVocabulary.Batch12Since, ManaPattern = "^(\\{([WUBRGC]|0|[1-9][0-9]?)\\})+$";
    internal static readonly string[] Types = { "Instant", "Sorcery" }, NotBeside = { "gift", "modes" }, TapFields = { "colors", "controller", "of", "subtypes", "types" };
    internal const string ManaRefused = "an overload or flashback cost other than plain mana symbols not implemented", BothRefused = "overload and flashback on one card not implemented",
        BesideRefused = "overload or flashback beside modes, a gift or an {X} in the mana cost not implemented", FlashbackRefused = "a flashback cost other than mana, or tapping one untapped permanent you control, not implemented",
        ConvokeRefused = "flashback paid by tapping a permanent on a spell with convoke or improvise not implemented", TargetRefused = "overload needs a spell with a `target` selector (mode target, no quantity)";

    /// <summary>Error: why it is refused (Cause a RejectionCauses code). Plain: the card without the two fields. Overloaded: that card with "each" for "target" (702.96a).</summary>
    internal sealed record Split(string? Cause, string? Error, JsonObject? Plain = null, JsonObject? Overloaded = null, ManaCost? Overload = null, FlashbackDef? Flashback = null);

    /// <summary>Null when the card has neither (or the file is older): it goes the ordinary way.</summary>
    internal static Split? Of(JsonElement card, int minor)
    {
        if (minor < DslVocabulary.MinorOf(Since) || card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("spell", out var sp) || sp.ValueKind != JsonValueKind.Object) return null;
        bool over = sp.TryGetProperty("overload", out var ov), back = sp.TryGetProperty("flashback", out var fb);
        if (!over && !back) return null;
        Split Not(string why) => new(RejectionCauses.Unimplemented, why);
        if (over && back) return Not(BothRefused);
        if (NotBeside.Any(f => sp.TryGetProperty(f, out _)) || card.TryGetProperty("manaCost", out var mc) && mc.ValueKind == JsonValueKind.String && mc.GetString()!.Contains("{X}", StringComparison.Ordinal)) return Not(BesideRefused);
        if (!(card.TryGetProperty("types", out var ty) && ty.ValueKind == JsonValueKind.Array && ty.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && Types.Contains(t.GetString()))))
            return new(RejectionCauses.Structure, "'overload' and 'flashback' belong to an instant or sorcery");
        static bool Mana(JsonElement v) => v.ValueKind == JsonValueKind.String && Regex.IsMatch(v.GetString()!, ManaPattern);
        JsonObject Copy() { var o = JsonNode.Parse(card.GetRawText())!.AsObject(); var s = o["spell"]!.AsObject(); s.Remove("overload"); s.Remove("flashback"); return o; }
        if (over)
        {
            if (!Mana(ov)) return ov.ValueKind == JsonValueKind.String ? Not(ManaRefused) : new(RejectionCauses.Structure, "'overload' must be a mana cost");
            var o = Copy(); var s = o["spell"]!.AsObject(); int changed = 0;
            if (s["effects"] is JsonArray fx)
                foreach (var e in fx)
                    if (e is JsonObject eo && eo["target"] is JsonObject t && t["mode"] is JsonValue m && m.TryGetValue(out string? ms) && ms == "target" && t["quantity"] == null) { t["mode"] = "each"; changed++; }
            if (changed == 0) return Not(TargetRefused);
            s["targets"] = "none";
            return new(null, null, Copy(), o, ManaCost.Parse(ov.GetString()!));
        }
        if (fb.ValueKind != JsonValueKind.Object || fb.EnumerateObject().Count() != 1) return new(RejectionCauses.Structure, "'flashback' must say one cost, `mana` or `tap`");
        if (fb.TryGetProperty("mana", out var fm)) return Mana(fm) ? new(null, null, Copy(), Flashback: new FlashbackDef(ManaCost.Parse(fm.GetString()!), null)) : Not(ManaRefused);
        if (!fb.TryGetProperty("tap", out var tap) || !IsTap(tap)) return Not(FlashbackRefused);
        if (card.TryGetProperty("keywords", out var kw) && kw.ValueKind == JsonValueKind.Array && kw.EnumerateArray().Any(k => k.ValueKind == JsonValueKind.String && k.GetString() is Keywords.Convoke or Keywords.Improvise)) return Not(ConvokeRefused);
        return new(null, null, Copy(), Flashback: new FlashbackDef(null, tap.GetRawText()));
    }

    /// <summary>`tap`: {of: permanent, controller: you} and any of types, subtypes, colors (non-empty arrays of words).</summary>
    private static bool IsTap(JsonElement t)
        => t.ValueKind == JsonValueKind.Object && t.EnumerateObject().All(p => TapFields.Contains(p.Name)) && t.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "permanent"
           && t.TryGetProperty("controller", out var c) && c.ValueKind == JsonValueKind.String && c.GetString() == "you"
           && t.EnumerateObject().All(p => p.Name is "of" or "controller" || p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() > 0 && p.Value.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String
               && (p.Name == "types" ? DslVocabulary.CardTypeNames.Contains(x.GetString()!) : p.Name == "colors" ? x.GetString()!.Length == 1 && "WUBRG".Contains(x.GetString()!, StringComparison.Ordinal) : x.GetString()!.Length > 0)));

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["fields"] = new[] { "flashback", "overload" }, ["types"] = Types, ["notBeside"] = NotBeside, ["perCard"] = 1, ["manaPattern"] = ManaPattern, ["flashbackCosts"] = new[] { "mana", "tap" },
        ["tap"] = new Dictionary<string, object> { ["of"] = "permanent", ["controller"] = "you", ["fields"] = TapFields, ["notKeywords"] = new[] { Keywords.Convoke, Keywords.Improvise } },
        ["overloaded"] = new Dictionary<string, object> { ["mode"] = "each", ["was"] = "target", ["targets"] = "none", ["without"] = "quantity" },
    };
}
