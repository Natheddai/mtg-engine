// Konda's Banner (0.3.69, schema v0.45, DECISIONS D103; walkthrough notes/aura-walkthrough.md §7): an Equipment that "can be attached only to" some
// creatures (301.5b-c, 704.5n), and creatures that share a colour or a creature type with the equipped creature (613.4c).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The card field `attachOnlyTo` and the selector field `sharesWithHost`: their shapes (manifest `v06.attachOnlyTo`, `v06.filteredAffected`), and how they are read.</summary>
internal static class EquipmentRules
{
    internal const string Since = DslVocabulary.Batch13Since, Field = "attachOnlyTo", Color = "color", CreatureType = "creatureType";
    internal static readonly string[] Lists = { "subtypes", "supertypes", "types" }, HostNodes = { "modifyPT" };
    internal const string Refused = "'attachOnlyTo' other than {of: permanent} with types, subtypes or supertypes not implemented", NotEquipment = "'attachOnlyTo' belongs to an Equipment (301.5b)";

    /// <summary>TEST-ONLY ablations: the restriction is not read; a creature that shares nothing counts too.</summary>
    [Flags] internal enum Ablation { None = 0, AnyHost = 1, SharesAlways = 2 }
    internal static Ablation TestHostAblation { get; set => field = EffectHooks.AnewAfter(value); }

    /// <summary>Why this card's `attachOnlyTo` is refused, or null (also when it has none).</summary>
    internal static (string Cause, string Why)? Refusal(JsonElement card)
    {
        if (!card.TryGetProperty(Field, out var v)) return null;
        if (v.ValueKind != JsonValueKind.Object) return (RejectionCauses.Structure, $"'{Field}' must be a selector");
        static bool Words(JsonElement l, Func<string, bool> ok) => l.ValueKind == JsonValueKind.Array && l.GetArrayLength() > 0 && l.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String && ok(x.GetString()!));
        if (!(card.TryGetProperty("subtypes", out var st) && Words(st, _ => true) && st.EnumerateArray().Any(x => x.GetString() == "Equipment"))) return (RejectionCauses.Constraint, NotEquipment);
        bool ok = v.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "permanent" && v.EnumerateObject().Count() > 1
            && v.EnumerateObject().All(p => p.Name == "of" || Lists.Contains(p.Name) && Words(p.Value, w => p.Name == "types" ? DslVocabulary.CardTypeNames.Contains(w) : p.Name == "supertypes" ? DslVocabulary.Supertypes.Contains(w) : SubtypeTable.All.Contains(SubtypeTable.Normalize(w))));
        return ok ? null : (RejectionCauses.Unimplemented, Refused);
    }

    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["field"] = Field, ["of"] = "permanent", ["lists"] = Lists, ["cardSubtype"] = "Equipment" };

    /// <summary>301.5b-c: whether this Equipment's own restriction lets it be attached to <paramref name="host"/> as it is now. Equip can still target any creature you control
    /// (702.6a): this is asked as it would be attached, and by 704.5n.</summary>
    internal static bool AllowsHost(GameObject equipment, GameObject host, GameState state, CardDatabase cards)
        => (TestHostAblation & Ablation.AnyHost) != 0 || !EffectHooks.TryEffectiveDef(equipment, state, cards, out var d) || d?.AttachOnlyTo is not { } json
            || Selectors.Matches(EffectHooks.ParseSelectorCached(json), Amounts.PermanentCandidate(host, state, cards, colors: false), new SelectorContext(equipment.Id, EffectHooks.DerivedController(equipment, state, cards)));

    /// <summary>The selector with `sharesWithHost` replaced by what the equipped creature is now: "has one of these colours" or "has one of these creature types" (105.2, 205.3m).
    /// Read in layer 7c, after layers 4 and 5. No host, or a host with none: the field stays, which matches nothing.</summary>
    internal static Selector BindHost(Selector s, GameObject src, GameState state, CardDatabase cards)
    {
        if (s.SharesWithHost is not { } what) return s;
        if ((TestHostAblation & Ablation.SharesAlways) != 0) return s with { SharesWithHost = null };
        if (EffectHooks.HostOf(src, state) is not { } host) return s;
        var has = (what == Color ? EffectHooks.EffectiveColors(host, state, cards).AsEnumerable() : Batch7bAmounts.CreatureTypes(host, state, cards)).ToImmutableArray();
        return has.IsEmpty ? s : what == Color ? s with { SharesWithHost = null, AnyColors = has } : s with { SharesWithHost = null, AnySubtypes = has };
    }
}
