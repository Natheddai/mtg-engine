// Modes and gift (601.2b, 700.2, 702.174; DECISIONS D95): the loader half. A card with `modes` (on its spell or on one activated ability) or a
// spell with `gift` is checked and parsed once per mode, as the ordinary card it would be with that mode alone, and the results are put together.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>One mode (700.2): its printed name if it has one, and the spell or the activated ability it is on its own.</summary>
public sealed record ModeDef(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CardDefinition? Spell = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ActivatedDef? Ability = null)
{
    [JsonIgnore] public bool NeedsTargets => (Spell?.TargetsRequired ?? Ability?.TargetsRequired ?? 0) > 0;
}

/// <summary>700.2: "choose Least to Most" of Modes, in printed order; MostWithCommander is the higher "at most" while the player controls a
/// commander (read once, as the modes are chosen), 0 when there is none.</summary>
public sealed record ModalDef(int Least, int Most, int MostWithCommander, ImmutableArray<ModeDef> Modes);

/// <summary>What was chosen as a spell was cast or an ability activated (601.2b), kept on the stack item and copied with the spell (707.10).
/// Modes: the mode numbers, in printed order. ModeTargets: the targets of each of those modes, same index. GiftTo: the opponent promised the gift.</summary>
public sealed record CastChoices(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? Modes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<ImmutableArray<Target>>? ModeTargets = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? GiftTo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? X = null, // 107.3a (D96): the number chosen for {X}
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Way = null) // D101: "overload", "flashback" or "sneak", the ways that change what the spell does
{
    /// <summary>D113 (122.1h, 614.12): the counter the permanent this spell becomes enters with, because of the effect that let it be cast. A copy isn't cast, so it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EntersWith { get; init; }
    /// <summary>D114 (702.190b): what the creature returned for the sneak cost was attacking.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SneakTarget? Sneak { get; init; }
    /// <summary>A mode or a gift was chosen, or the spell was overloaded, so it resolves by its parts (X alone changes no path).</summary>
    [JsonIgnore] public bool HasParts => Modes != null || GiftTo != null || Way == Ways.Overload;
    /// <summary>Every chosen mode's targets in one list, what StackItem.Targets holds (ward and "becomes the target" read that).</summary>
    public static ImmutableArray<Target> Flat(ImmutableArray<ImmutableArray<Target>> byMode) => byMode.SelectMany(t => t).ToImmutableArray();
}

/// <summary>The JSON shape of `modes` and `gift` (manifest `v06.modes`), read by the checker and the loader.</summary>
internal static class ModesShape
{
    internal const string Since = DslVocabulary.Batch11Since;
    /// <summary>D134: from this version on a mode takes what a spell takes: one effect on a described permanent or group (D127, D133), and two or three effects that each work alone (D132). Asked last, so a mode of an older file keeps its shape (I13).</summary>
    internal const string EffectsSince = DslVocabulary.Batch21Since;
    internal static readonly string[] EffectKinds = { "spell" }; // not a modal activated ability, nor another ability of a card with a modal spell
    internal static readonly string[] Fields = { "least", "list", "most", "mostIf" }, SpellModeFields = { "effects", "name", "targets" }, AbilityModeFields = { "effects", "name" }, Beside = { "additionalCosts", "gift", "modes" };
    /// <summary>Modal wordings refused by name: the field that would say them, and what it is.</summary>
    internal static readonly SortedDictionary<string, string> Refused = new(StringComparer.Ordinal)
    {
        ["chosenBy"] = "a mode chosen by an opponent (700.2e)", ["cost"] = "a cost on a mode (700.2h)", ["notChosen"] = "a mode \"that hasn't been chosen\"",
        ["pawprints"] = "pawprint modes (700.2i)", ["repeat"] = "choosing the same mode more than once (700.2d)",
    };
    internal const string TriggeredRefused = "a modal triggered ability (603.3c) not implemented", AbilityCountRefused = "an activated ability that chooses other than exactly one mode not implemented",
        TwoRefused = "more than one modal spell or ability on a card not implemented", GiftOfRefused = "a gift other than a card not implemented", GiftUnpromised = "\"if the gift was promised\" on a spell without a gift";
    internal const string GiftPromised = "giftPromised";

    /// <summary>Error: why the shape is refused (Cause a RejectionCauses code). Ability: the modal ability's index, -1 for the spell. Cards: the
    /// ordinary card for each mode (one for a spell with only a gift), each with its mode's name.</summary>
    internal sealed record Split(string? Cause, string? Error, int Ability, bool Modal, bool Gift, int Least, int Most, int MostIf, List<(string? Name, JsonObject Card)> Cards);

    /// <summary>Null when the card has neither (or the file is older): it goes the ordinary way.</summary>
    internal static Split? Of(JsonElement card, int minor)
    {
        if (minor < DslVocabulary.MinorOf(Since) || card.ValueKind != JsonValueKind.Object) return null;
        bool Has(JsonElement o, string f, out JsonElement v) { v = default; return o.ValueKind == JsonValueKind.Object && o.TryGetProperty(f, out v); }
        Has(card, "spell", out var sp);
        bool gift = Has(sp, "gift", out var giftEl), spellModal = Has(sp, "modes", out var modes);
        int at = -1, modalAbilities = 0; string? kind = null;
        if (Has(card, "abilities", out var abs) && abs.ValueKind == JsonValueKind.Array)
            for (int i = 0; i < abs.GetArrayLength(); i++)
                if (Has(abs[i], "modes", out var m)) { modalAbilities++; at = i; modes = m; kind = Has(abs[i], "kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null; }
        bool promised = sp.ValueKind == JsonValueKind.Object && Mentions(sp, GiftPromised);
        if (!gift && !spellModal && modalAbilities == 0 && !promised) return null;
        Split Bad(string cause, string why) => new(cause, why, -1, false, false, 0, 0, 0, new());
        if (promised && !gift) return Bad(RejectionCauses.Constraint, GiftUnpromised);
        if (gift && giftEl.ValueKind != JsonValueKind.String) return Bad(RejectionCauses.Structure, "'gift' must be a string");
        if (gift && giftEl.GetString() != "card") return Bad(RejectionCauses.Unimplemented, GiftOfRefused);
        if (modalAbilities + (spellModal ? 1 : 0) > 1) return Bad(RejectionCauses.Unimplemented, TwoRefused);
        if (modalAbilities == 1 && kind == "triggered") return Bad(RejectionCauses.Unimplemented, TriggeredRefused);
        if (modalAbilities == 1 && kind != "activated") return Bad(RejectionCauses.Structure, "'modes' belongs to a spell or an activated ability");
        JsonObject Copy() => JsonNode.Parse(card.GetRawText())!.AsObject();
        if (!spellModal && modalAbilities == 0) { var plain = Copy(); plain["spell"]!.AsObject().Remove("gift"); return new(null, null, -1, false, true, 0, 0, 0, new() { (null, plain) }); }

        var host = spellModal ? sp : abs[at];
        if (spellModal && host.EnumerateObject().Select(p => p.Name).FirstOrDefault(n => !Beside.Contains(n)) is { } beside) return Bad(RejectionCauses.Structure, $"'{beside}' beside 'modes' (it belongs in a mode)");
        if (!spellModal && host.TryGetProperty("effects", out _)) return Bad(RejectionCauses.Structure, "'effects' beside 'modes' (it belongs in a mode)");
        if (modes.ValueKind != JsonValueKind.Object) return Bad(RejectionCauses.Structure, "'modes' must be an object");
        foreach (var p in modes.EnumerateObject())
            if (Refused.TryGetValue(p.Name, out var what)) return Bad(RejectionCauses.Unimplemented, what + " not implemented");
            else if (!Fields.Contains(p.Name)) return Bad(RejectionCauses.Structure, $"unknown field 'modes.{p.Name}'");
        if (!Has(modes, "list", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() < 2) return Bad(RejectionCauses.Structure, "'modes.list' needs two or more modes");
        int Int(JsonElement o, string f) => Has(o, f, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
        int count = list.GetArrayLength(), least = Int(modes, "least"), most = Int(modes, "most"), mostIf = 0;
        if (least < 1 || most < least || most > count) return Bad(RejectionCauses.Parameter, "'modes' needs 1 <= least <= most <= the number of modes");
        if (Has(modes, "mostIf", out var mi))
        {
            mostIf = Int(mi, "most");
            if (mi.ValueKind != JsonValueKind.Object || mi.EnumerateObject().Any(p => p.Name is not ("most" or "if")) || mostIf <= most || mostIf > count) return Bad(RejectionCauses.Parameter, "'modes.mostIf' needs a 'most' above 'modes.most' and an 'if'");
            if (!Has(mi, "if", out var cond) || cond.ValueKind != JsonValueKind.Object || cond.EnumerateObject().Count() != 1 || !Has(cond, "condition", out var cn) || cn.ValueKind != JsonValueKind.String || cn.GetString() != "controlsCommander")
                return Bad(RejectionCauses.Unimplemented, "a 'modes.mostIf' condition other than controlsCommander not implemented");
        }
        if (!spellModal && (least != 1 || most != 1 || mostIf != 0)) return Bad(RejectionCauses.Unimplemented, AbilityCountRefused);
        var cards = new List<(string?, JsonObject)>();
        foreach (var m in list.EnumerateArray())
        {
            if (m.ValueKind != JsonValueKind.Object) return Bad(RejectionCauses.Structure, "a mode must be an object");
            foreach (var p in m.EnumerateObject())
                if (Refused.TryGetValue(p.Name, out var what)) return Bad(RejectionCauses.Unimplemented, what + " not implemented");
                else if (!(spellModal ? SpellModeFields : AbilityModeFields).Contains(p.Name)) return Bad(RejectionCauses.Structure, $"unknown field '{p.Name}' in a mode");
            if (Has(m, "name", out var nm) && nm.ValueKind != JsonValueKind.String) return Bad(RejectionCauses.Structure, "a mode's 'name' must be a string");
            var c = Copy();
            var o = spellModal ? c["spell"]!.AsObject() : c["abilities"]![at]!.AsObject();
            o.Remove("modes"); o.Remove("gift");
            foreach (var f in new[] { "targets", "effects" }) if (m.TryGetProperty(f, out var v)) o[f] = JsonNode.Parse(v.GetRawText());
            cards.Add((nm.ValueKind == JsonValueKind.String ? nm.GetString() : null, c));
        }
        return new(null, null, spellModal ? -1 : at, true, gift, least, most, mostIf, cards);
    }
    private static bool Mentions(JsonElement v, string condition) => v.ValueKind switch
    {
        JsonValueKind.Array => v.EnumerateArray().Any(x => Mentions(x, condition)),
        JsonValueKind.Object => v.EnumerateObject().Any(p => p.Name == "condition" && p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() == condition || Mentions(p.Value, condition)),
        _ => false,
    };

    /// <summary>The definitions parsed for each mode, put together: the first one's card, whose spell (or ability) says nothing until a mode is chosen.</summary>
    internal static CardDefinition Join(Split s, List<CardDefinition> defs)
    {
        var d = defs[0];
        if (!s.Modal) return d with { GiftsCard = true };
        var modal = new ModalDef(s.Least, s.Most, s.MostIf, defs.Select((x, i) => s.Ability < 0
            ? new ModeDef(s.Cards[i].Name, Spell: x) : new ModeDef(s.Cards[i].Name, Ability: x.Activated![AbilityAt(s)])).ToImmutableArray());
        if (s.Ability >= 0)
        {
            var acts = d.Activated!.ToList(); int at = AbilityAt(s);
            acts[at] = acts[at] with { Modal = modal };
            return d with { Activated = acts };
        }
        return d with { Modal = modal, GiftsCard = s.Gift, Effect = CardEffect.None, EffectValue = 0, TargetsRequired = 0, TargetType = "", TargetQuality = null, SpellEffects = null, SpellTargetWord = null, AnyNumberOfTargets = false, UpToTargets = null };
    }
    /// <summary>The modal ability's place among the card's activated abilities (keywords such as equip expand after the printed ones).</summary>
    private static int AbilityAt(Split s) => s.Cards[0].Card["abilities"]!.AsArray().Take(s.Ability).Count(a => (string?)a!["kind"] == "activated");

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["kinds"] = new[] { "activated", "spell" }, ["fields"] = Fields, ["spellModeFields"] = SpellModeFields, ["activatedModeFields"] = AbilityModeFields, ["besideSpellModes"] = Beside,
        ["activatedLeastMost"] = 1, ["mostIfConditions"] = new[] { "controlsCommander" }, ["perCard"] = 1, ["refused"] = Refused, ["gifts"] = new[] { "card" }, ["giftCondition"] = GiftPromised, ["effectsSince"] = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["composedEffects"] = EffectsSince, ["describedGroups"] = EffectsSince, ["describedTargets"] = EffectsSince }, ["effectsKinds"] = EffectKinds,
    };
}
