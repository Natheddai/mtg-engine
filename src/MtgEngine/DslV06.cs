// DSL v0.6 checker, reducer and loader entry (engine 0.3.0, slice A1).
//
// The checker is a generic walk over the V06Tables rows: it never switches on a vocabulary literal. It COLLECTS every
// failure (no early exit); a card's verdict is "supported" iff there are none, and its cause is the failure with the
// lowest RejectionCauses rank (ties: first in traversal order). That makes the verdict independent of traversal order,
// which is what lets an independent reader of the serialized manifest (the test oracle) reproduce it exactly.
//
// A supported v0.6 card is REDUCED to the pre-0.6 JSON shape and handed to the unchanged ParseCard, so it runs exactly
// as the equivalent v0.5 card does (A1 adds no engine behaviour). An unsupported card still loads, as Supported=false
// with the reason and, new in 0.3.0, the cause.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

public sealed record V06Failure(string Cause, string Reason);

public sealed record V06Verdict(IReadOnlyList<V06Failure> Failures)
{
    public bool Supported => Failures.Count == 0;
    private V06Failure? Top => Failures.Count == 0 ? null
        : Failures.Select((f, i) => (f, i)).OrderBy(x => RejectionCauses.Rank(x.f.Cause)).ThenBy(x => x.i).First().f;
    public string? Cause => Top?.Cause;
    public string? Reason => Top?.Reason;
}

public sealed class V06Checker
{
    private readonly V06Tables T;
    private readonly List<V06Failure> F = new();
    private readonly Dictionary<string, Dictionary<string, string>> _wordByCanon = new();

    private bool _strictVocabulary = true;
    private bool _asMode; // the spell is one mode of a card (ModesShape): always an effect list, of one effect too
    private int _minor = 6; // 0.3.2: the file's schema MINOR; vocabulary marked Since a later minor is unknown to it

    private bool _marks;     // D127: reducing a file of v0.50 or later
    private bool _composes;  // D132: reducing a file of v0.51 or later
    private bool _groups;    // D133: reducing a file of v0.52 or later, or an effect of one judged alone
    private bool _inModes;   // D134: reducing a file of v0.53 or later
    private bool InModes => _inModes || _minor >= DslVocabulary.MinorOf(ModesShape.EffectsSince);
    private bool Grouped => _groups || _minor >= DslVocabulary.MinorOf(DescribedGroups.Since);
    private bool _older;     // D127: judge as before v0.50, without DescribedTargets
    private bool _described; // D127: inside an effect DescribedTargets has a row for

    /// <summary>D127: the same tables and words, as they judged an effect before v0.50.</summary>
    private V06Checker(V06Checker c) { T = c.T; _wordByCanon = c._wordByCanon; _minor = DslVocabulary.MinorOf(DescribedTargets.Since); _older = true; }
    /// <summary>The same, for this place. A mode took neither described nor composed effects before v0.53 (D134), so what it took until then is judged with v0.52's words.</summary>
    private V06Checker Older()
    {
        var older = new V06Checker(this);
        if (_asMode) { older._asMode = true; older._minor = DslVocabulary.MinorOf(ModesShape.EffectsSince) - 1; }
        return older;
    }

    private V06Checker(V06Tables t)
    {
        T = t;
        foreach (var (pos, words) in t.Shorthands)
        {
            var m = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (w, sel) in words) { using var d = JsonDocument.Parse(sel); m[Canon(d.RootElement)] = w; }
            _wordByCanon[pos] = m;
        }
    }

    /// <param name="strictVocabulary">Check the card's own subtype line against the subtype table, and fields that were free text
    /// before 0.6 (`FieldSpec.LegacyFreeText`) against their value sets. True for files declaring 0.6; false for lowered v0.1-v0.5
    /// cards (ruling 7cf8241 F2: pre-0.6 files keep loading as before).</param>
    public static V06Verdict Check(JsonElement card, V06Tables? tables = null, bool strictVocabulary = true, int minor = 6, bool asMode = false)
    {
        // 0.3.38 (v0.27, §4, D73): a transforming double-faced card is checked as its two faces, each a card.
        if (TrySplitDfc(card, minor, out var dfront, out var dback, out var derr))
        {
            if (derr != null) return new V06Verdict(new[] { new V06Failure(RejectionCauses.Structure, derr) });
            using var fd = JsonDocument.Parse(dfront!.ToJsonString());
            using var bd = JsonDocument.Parse(dback!.ToJsonString());
            var ff = Check(fd.RootElement, tables, strictVocabulary, minor).Failures.Select(f => f with { Reason = "front face: " + f.Reason });
            var bf = Check(bd.RootElement, tables, strictVocabulary, minor).Failures.Select(f => f with { Reason = "back face: " + f.Reason });
            if (minor >= DslVocabulary.MinorOf(AuraRules.Since) && (AuraRules.HasEnchant(fd.RootElement) || AuraRules.HasEnchant(bd.RootElement)))
                bf = bf.Append(new V06Failure(RejectionCauses.Unimplemented, AuraRules.FaceRefused));
            if (minor >= DslVocabulary.MinorOf(Planeswalkers.Since) && (Planeswalkers.IsOne(fd.RootElement) || Planeswalkers.IsOne(bd.RootElement)))
                bf = bf.Append(new V06Failure(RejectionCauses.Unimplemented, Planeswalkers.FaceRefused)); // D107
            if (minor >= DslVocabulary.MinorOf(Sagas.Since) && (Sagas.IsOne(fd.RootElement) || Sagas.IsOne(bd.RootElement)))
                bf = bf.Append(new V06Failure(RejectionCauses.Unimplemented, Sagas.FaceRefused)); // D118
            return new V06Verdict(ff.Concat(bf).ToList());
        }
        if (!asMode && strictVocabulary && CastWaysShape.Of(card, minor) is { } ways) // D101: the card without its overload or flashback, and the overloaded spell
        {
            if (ways.Error != null) return new V06Verdict(new[] { new V06Failure(ways.Cause!, ways.Error) });
            using var pd = JsonDocument.Parse(ways.Plain!.ToJsonString());
            var plain = Check(pd.RootElement, tables, strictVocabulary, minor).Failures;
            if (ways.Overloaded == null) return new V06Verdict(plain);
            using var od = JsonDocument.Parse(ways.Overloaded.ToJsonString());
            return new V06Verdict(plain.Concat(Check(od.RootElement, tables, strictVocabulary, minor, asMode: true).Failures.Select(f => f with { Reason = "overloaded: " + f.Reason })).ToList());
        }
        if (!asMode && strictVocabulary && ModesShape.Of(card, minor) is { } split) // 700.2, 702.174: one ordinary card per mode
        {
            if (split.Error != null) return new V06Verdict(new[] { new V06Failure(split.Cause!, split.Error) });
            var all = new List<V06Failure>();
            for (int i = 0; i < split.Cards.Count; i++)
            {
                using var md = JsonDocument.Parse(split.Cards[i].Card.ToJsonString());
                all.AddRange(Check(md.RootElement, tables, strictVocabulary, minor, asMode: true).Failures.Select(f => split.Modal ? f with { Reason = $"mode {i + 1}: " + f.Reason } : f));
            }
            return new V06Verdict(all);
        }
        if (strictVocabulary && (ClassLevels.Of(card, minor) ?? Sagas.Of(card, minor)) is { } leveled) // D118 (715): a Saga as the card with its chapters as triggered abilities; D109 (717): judged as the card with every ability of every level
        {
            if (leveled.Error != null) return new V06Verdict(new[] { new V06Failure(leveled.Cause!, leveled.Error) });
            using var ld = JsonDocument.Parse(leveled.Judged!.ToJsonString());
            return Check(ld.RootElement, tables, strictVocabulary, minor, asMode);
        }
        var c = new V06Checker(tables ?? V06Tables.Default) { _strictVocabulary = strictVocabulary, _minor = minor, _asMode = asMode };
        c.Card(card);
        if (c.InVersion(XAmounts.Since) && XAmounts.Misplaced(card) is { } noX) c.Fail(RejectionCauses.Unimplemented, noX); // 107.3i-m (D96)
        if (c.InVersion(LibraryTop.Since) && LibraryTop.Missing(card) is { } lost) c.Fail(RejectionCauses.Unimplemented, lost); // D110 (manifest cardNeeds)
        return new V06Verdict(c.F);
    }

    /// <summary>0.3.38 (v0.27, §4, D73; 712): true when <paramref name="card"/> is a v0.27+ `layout: "dfc"` card. Its faces become two
    /// card objects: the front takes the card's id, oracleId and colorIdentity; the back takes id and oracleId with "::back" and an
    /// empty mana cost (a back face has none; its mana value is the front's, 712.8e). A shape problem is returned as
    /// <paramref name="error"/> (Structure).</summary>
    public static bool TrySplitDfc(JsonElement card, int minor, out JsonObject? front, out JsonObject? back, out string? error)
    {
        front = back = null; error = null;
        if (minor < DslVocabulary.DfcMinor || card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("layout", out var lay)
            || lay.ValueKind != JsonValueKind.String || lay.GetString() != DslVocabulary.DfcLayout) return false;
        foreach (var p in card.EnumerateObject())
            if (!DslVocabulary.DfcCardFields.Contains(p.Name, StringComparer.Ordinal)) { error = $"unknown card field '{p.Name}' (a dfc card holds its characteristics in 'faces')"; return true; }
        if (!card.TryGetProperty("faces", out var faces) || faces.ValueKind != JsonValueKind.Array || faces.GetArrayLength() != 2
            || faces.EnumerateArray().Any(f => f.ValueKind != JsonValueKind.Object)) { error = "layout 'dfc' needs 'faces': [front, back] (two objects)"; return true; }
        string? Str(string k) => card.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (Str("id") is not string id || Str("oracleId") is not string oid) { error = "a dfc card needs string 'id' and 'oracleId'"; return true; }
        var f0 = JsonNode.Parse(faces[0].GetRawText())!.AsObject();
        var f1 = JsonNode.Parse(faces[1].GetRawText())!.AsObject();
        foreach (var f in new[] { f0, f1 })
            foreach (var k in new[] { "id", "oracleId", "layout", "faces", "colorIdentity" })
                if (f.ContainsKey(k)) { error = $"a face can't hold '{k}'"; return true; }
        if (f1.ContainsKey("manaCost")) { error = "a back face has no 'manaCost' (712.8e: its mana value is the front face's)"; return true; }
        f0["id"] = id; f0["oracleId"] = oid;
        if (card.TryGetProperty("colorIdentity", out var ci)) f0["colorIdentity"] = JsonNode.Parse(ci.GetRawText());
        f1["id"] = id + "::back"; f1["oracleId"] = oid + "::back"; f1["manaCost"] = "";
        front = f0; back = f1;
        return true;
    }

    private void Fail(string cause, string reason) => F.Add(new V06Failure(cause, reason));
    private bool InVersion(string? since) => since == null || int.Parse(since.Split('.')[1]) <= _minor;

    // ------------------------------------------------------------------ card
    private void Card(JsonElement c)
    {
        if (c.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "card must be an object"); return; }
        var typeNames = StrArray(c, "types", required: true, out bool typesOk);
        if (typesOk)
        {
            if (typeNames.Count == 0) Fail(RejectionCauses.Structure, "types must not be empty");
            foreach (var t in typeNames)
                if (!Planeswalkers.IsCardType(t, _minor, StringComparer.Ordinal))
                    Fail(RejectionCauses.Vocabulary, $"type '{t}' unknown");
            // 0.3.33 (ruling 5d9d7e3): the implemented type sets (DslVocabulary.TypeSetProblem, manifest v06.cardTypeSets).
            if (typeNames.Count > 0 && typeNames.All(t => Planeswalkers.IsCardType(t, _minor, StringComparer.Ordinal))
                && DslVocabulary.TypeSetProblem(typeNames, StringComparer.Ordinal, out bool structural) is string tsp)
                Fail(structural ? RejectionCauses.Structure : RejectionCauses.Unimplemented, tsp);
        }
        if (typesOk && typeNames.Contains("Enchantment", StringComparer.Ordinal))
            foreach (var s in StrArray(c, "subtypes", false, out _))
                if (T.UnimplementedSubtypes.Contains(SubtypeTable.Normalize(s), StringComparer.Ordinal)
                    && !(AuraRules.SubtypesSince.TryGetValue(SubtypeTable.Normalize(s), out var sis) && InVersion(sis))) // D98
                    Fail(RejectionCauses.Unimplemented, $"enchantment subtype '{s}' not implemented");
        foreach (var s in StrArray(c, "supertypes", false, out _))
            if (!DslVocabulary.Supertypes.Contains(s, StringComparer.Ordinal) && !(DslVocabulary.CardSupertypesSince.TryGetValue(s, out var css) && InVersion(css))) Fail(RejectionCauses.Vocabulary, $"supertype '{s}' unknown");
        var subSet = new HashSet<string>(T.SelectorFields["subtypes"].Values!, StringComparer.Ordinal);
        foreach (var s in StrArray(c, "subtypes", false, out _))
            if (_strictVocabulary && !subSet.Contains(SubtypeTable.Normalize(s))) Fail(RejectionCauses.Vocabulary, $"subtype '{s}' not in the CR 205.3 table");
        foreach (var k in StrArray(c, "keywords", false, out _))
            if (!DslVocabulary.KeywordSet.Contains(k.ToLowerInvariant().Replace("-", "_"))
                || (_strictVocabulary && DslVocabulary.KeywordsSince.TryGetValue(k.ToLowerInvariant().Replace("-", "_"), out var ks) && !InVersion(ks))) // 0.3.37 (H3)
                Fail(RejectionCauses.Vocabulary, $"keyword '{k}' unknown");
        if (c.TryGetProperty("layout", out var lay))
        {
            // 0.3.3: a v0.6+ file is matched exactly (the schema's enum is case-sensitive); lowered pre-0.6 cards keep the old
            // case-insensitive reading.
            var cmp = _strictVocabulary ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
            if (lay.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, "layout must be a string");
            else if (cmp.Equals(lay.GetString(), Prepared.Layout) && _minor < Prepared.Minor) Fail(RejectionCauses.Vocabulary, $"layout '{lay.GetString()}' not implemented"); // D119: unknown to the older schemas
            else if (!DslVocabulary.Layouts.Contains(lay.GetString()!, cmp)
                || (cmp.Equals(lay.GetString(), DslVocabulary.AdventureLayout) && _minor < DslVocabulary.AdventureMinor) // F: adventure since 0.13
                || (cmp.Equals(lay.GetString(), DslVocabulary.DfcLayout) && _minor < DslVocabulary.DfcMinor)) // 0.3.38: dfc since 0.27 (split by Check before here)
                Fail(DslVocabulary.DefinedLayouts.Contains(lay.GetString()!, cmp) ? RejectionCauses.Unimplemented : RejectionCauses.Vocabulary,
                    $"layout '{lay.GetString()}' not implemented");
        }
        if (_strictVocabulary) // 0.3.3: an unknown card key in a v0.6+ file is Structure (the schema has additionalProperties:false)
            foreach (var p in c.EnumerateObject())
                if (!V06Tables.CardFields.Contains(p.Name, StringComparer.Ordinal)
                    || (V06Tables.CardFieldsSince.TryGetValue(p.Name, out var fs) && !InVersion(fs))) Fail(RejectionCauses.Structure, $"unknown card field '{p.Name}'");
        foreach (var key in DslVocabulary.UnsupportedCardKeys)
            if (c.TryGetProperty(key, out _))
                Fail(RejectionCauses.Unimplemented, $"card key '{key}' not implemented" + (key == "faces" && _minor >= DslVocabulary.DfcMinor ? " outside layout 'dfc'" : "")); // 0.3.38
        ManaCostSymbols(c, "");
        if (c.TryGetProperty("alternativeCost", out var alt) && InVersion(DslVocabulary.Batch9aSince) && !E9aLists.IsFreeWithCommander(alt)) // E9a row 4 (manifest alternativeCost)
            Fail(alt.ValueKind == JsonValueKind.Object ? RejectionCauses.Unimplemented : RejectionCauses.Structure, E9aLists.AlternativeCostRefused);
        if (c.TryGetProperty(SneakField.Name, out var snk) && InVersion(SneakField.Since) && !SneakField.Fits(c, snk)) // D114 (manifest sneak)
            Fail(snk.ValueKind == JsonValueKind.String ? RejectionCauses.Unimplemented : RejectionCauses.Structure, SneakField.Refused);
        if (InVersion(EquipmentRules.Since) && EquipmentRules.Refusal(c) is { } only) Fail(only.Cause, only.Why); // D103
        if (InVersion(Planeswalkers.Since) && Planeswalkers.Refusal(c) is { } noWalker) Fail(RejectionCauses.Unimplemented, noWalker); // D107
        // 0.3.21 (W4): the self position of a cost modifier ("this spell costs ..."), since 0.16; an older file has it as an unknown key.
        if (c.TryGetProperty("costModifier", out var scm) && InVersion(V06Tables.CardFieldsSince["costModifier"]))
        {
            if (scm.ValueKind != JsonValueKind.Object) Fail(RejectionCauses.Structure, "costModifier must be an object");
            else { Fields(scm, V06Tables.CostModifierFields(withAffected: false), new Ctx("costModifier", null, null)); CostModifierParams(scm, ofCard: true); }
        }
        // 0.3.22 (ruling 11dcff7 P1, v0.17): the colour indicator (204): a non-empty list of colours, each at most once.
        if (c.TryGetProperty("colors", out var ci) && InVersion(V06Tables.CardFieldsSince["colors"]))
        {
            if (ci.ValueKind != JsonValueKind.Array || ci.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String)) Fail(RejectionCauses.Structure, "'colors' must be an array of strings");
            else if (ci.GetArrayLength() == 0) Fail(RejectionCauses.Parameter, "'colors' must not be empty");
            else foreach (var x in ci.EnumerateArray())
                if (!new[] { "B", "G", "R", "U", "W" }.Contains(x.GetString()!, StringComparer.Ordinal)) Fail(RejectionCauses.Vocabulary, $"'colors' value '{x.GetString()}' unknown");
            if (ci.ValueKind == JsonValueKind.Array && ci.EnumerateArray().Select(x => x.ToString()).Distinct().Count() != ci.GetArrayLength()) Fail(RejectionCauses.Parameter, "'colors' holds a colour twice");
        }
        Constraints("card", c);

        int wards = 0;
        if (c.TryGetProperty("abilities", out var abs))
        {
            if (abs.ValueKind != JsonValueKind.Array) Fail(RejectionCauses.Structure, "abilities must be an array");
            else foreach (var a in abs.EnumerateArray())
            {
                if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("kind", out var kk) && kk.ValueKind == JsonValueKind.String && kk.GetString() == "ward") wards++;
                Ability(a, 0);
            }
        }
        if (wards > DslVocabulary.WardMaxPerCard) Fail(RejectionCauses.Unimplemented, "multiple ward abilities not implemented");
        if (InVersion(ChosenWords.Since) && ChosenWords.Refusal(c) is string cw) Fail(RejectionCauses.Unimplemented, cw); // D99 (607.2m; manifest entry chooseWord)
        if (InVersion(DslVocabulary.Batch8bSince) && E8bLists.ChosenOnEntryToo(c) is string ce) Fail(RejectionCauses.Unimplemented, ce); // E8b (607.2d)
        if (c.TryGetProperty("spell", out var sp))
        {
            if (sp.ValueKind != JsonValueKind.Object) Fail(RejectionCauses.Structure, "spell must be an object");
            else AbilityBody(sp, "spell", sp);
        }
        Adventure(c, typeNames);
        PrepareSpell(c, typeNames);
        if (InVersion(AuraRules.Since)) foreach (var (cause, why) in AuraRules.Refusals(c)) Fail(cause, why); // D98
        if (F.Count == 0 && E9aLists.NeverChosen(c) is string nc) Fail(RejectionCauses.Constraint, $"a chosen {nc} on a card that never chooses a {nc} (607.2d)"); // E9a (manifest selector.chosen.needsChoice)
    }

    /// <summary>F (0.3.13, CR 716): `adventure` (since 0.13) needs layout `adventure` and the reverse; the card itself is a
    /// nonland permanent card (716: an Adventure's normal characteristics; lands not implemented); the object holds the Adventure's
    /// alternative characteristics (716.2): an Instant or Sorcery with exactly the subtype Adventure, and a spell judged as any
    /// card's spell.</summary>
    private void Adventure(JsonElement c, List<string> typeNames)
    {
        bool layoutAdv = c.TryGetProperty("layout", out var lay) && lay.ValueKind == JsonValueKind.String && lay.GetString() == DslVocabulary.AdventureLayout;
        if (!c.TryGetProperty("adventure", out var a))
        {
            if (layoutAdv && _minor >= DslVocabulary.AdventureMinor) Fail(RejectionCauses.Structure, "layout 'adventure' needs an 'adventure' object");
            return;
        }
        if (_minor < DslVocabulary.AdventureMinor) return; // unknown card field (checked with the card's keys)
        if (!layoutAdv) Fail(RejectionCauses.Structure, "'adventure' needs layout 'adventure'");
        if (typeNames.Any(t => t is "Instant" or "Sorcery")) Fail(RejectionCauses.Structure, "an adventurer card is a permanent card (716): its own types can't be Instant or Sorcery");
        else if (typeNames.Contains("Land")) Fail(RejectionCauses.Unimplemented, "adventurer land not implemented");
        if (a.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "adventure must be an object"); return; }
        ManaCostSymbols(a, "adventure: ");
        foreach (var p in a.EnumerateObject())
            if (!DslVocabulary.AdventureFields.Contains(p.Name, StringComparer.Ordinal)) Fail(RejectionCauses.Structure, $"unknown adventure field '{p.Name}'");
        foreach (var f in new[] { "name", "manaCost" })
            if (!a.TryGetProperty(f, out var v)) Fail(RejectionCauses.Structure, $"adventure: missing '{f}'");
            else if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"adventure: '{f}' must be a string");
        if (a.TryGetProperty("text", out var tx) && tx.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, "adventure: 'text' must be a string");
        var at = StrArray(a, "types", required: true, out bool tok);
        if (tok && !(at.Count == 1 && at[0] is "Instant" or "Sorcery")) Fail(RejectionCauses.Structure, "adventure: types must be exactly [\"Instant\"] or [\"Sorcery\"]");
        var ast = StrArray(a, "subtypes", required: true, out bool sok);
        if (sok && !(ast.Count == 1 && ast[0] == "Adventure")) Fail(RejectionCauses.Structure, "adventure: subtypes must be exactly [\"Adventure\"]");
        if (!a.TryGetProperty("spell", out var sp)) Fail(RejectionCauses.Structure, "adventure: missing 'spell'");
        else if (sp.ValueKind != JsonValueKind.Object) Fail(RejectionCauses.Structure, "adventure: spell must be an object");
        else AbilityBody(sp, "spell", sp);
    }

    /// <summary>D119 (CR 723.1, 723.2): `prepare` (the prepare spell's characteristics: an Instant or Sorcery with a spell judged as any card's spell) needs layout `prepare` and the reverse; the
    /// card itself is a creature card and has no other second half.</summary>
    private void PrepareSpell(JsonElement c, List<string> typeNames)
    {
        if (_minor < Prepared.Minor) return; // unknown layout and unknown card field
        const string f0 = Prepared.Layout;
        bool layout = Prepared.Has(c);
        if (!c.TryGetProperty(f0, out var a))
        {
            if (layout) Fail(RejectionCauses.Structure, $"layout '{f0}' needs a '{f0}' object");
            return;
        }
        if (!layout) Fail(RejectionCauses.Structure, $"'{f0}' needs layout '{f0}'");
        if (!typeNames.Contains("Creature") || typeNames.Any(t => t is "Instant" or "Sorcery" or "Land")) Fail(RejectionCauses.Unimplemented, "a prepare spell on a card that isn't a nonland creature card not implemented");
        if (a.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, $"{f0} must be an object"); return; }
        ManaCostSymbols(a, $"{f0}: ");
        foreach (var p in a.EnumerateObject())
            if (!Prepared.Fields.Contains(p.Name, StringComparer.Ordinal)) Fail(RejectionCauses.Structure, $"unknown {f0} field '{p.Name}'");
        foreach (var f in new[] { "name", "manaCost" })
            if (!a.TryGetProperty(f, out var v)) Fail(RejectionCauses.Structure, $"{f0}: missing '{f}'");
            else if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"{f0}: '{f}' must be a string");
        if (a.TryGetProperty("text", out var tx) && tx.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"{f0}: 'text' must be a string");
        if (a.TryGetProperty("manaCost", out var mc) && mc.ValueKind == JsonValueKind.String && mc.GetString()!.Contains("{X}", StringComparison.Ordinal)) Fail(RejectionCauses.Unimplemented, $"{f0}: a spell with {{X}} in its cost not implemented");
        var at = StrArray(a, "types", required: true, out bool tok);
        if (tok && !(at.Count == 1 && at[0] is "Instant" or "Sorcery")) Fail(RejectionCauses.Structure, $"{f0}: types must be exactly [\"Instant\"] or [\"Sorcery\"]");
        if (!a.TryGetProperty("spell", out var sp)) Fail(RejectionCauses.Structure, $"{f0}: missing 'spell'");
        else if (sp.ValueKind != JsonValueKind.Object) Fail(RejectionCauses.Structure, $"{f0}: spell must be an object");
        else AbilityBody(sp, "spell", sp);
    }

    private List<string> StrArray(JsonElement o, string name, bool required, out bool ok)
    {
        var l = new List<string>(); ok = true;
        if (!o.TryGetProperty(name, out var a))
        { if (required) { Fail(RejectionCauses.Structure, $"missing '{name}'"); ok = false; } return l; }
        if (a.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of strings"); ok = false; return l; }
        foreach (var e in a.EnumerateArray())
            if (e.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of strings"); ok = false; }
            else l.Add(e.GetString()!);
        return l;
    }

    // ------------------------------------------------------------------ abilities
    private void Ability(JsonElement a, int depth)
    {
        if (a.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "ability must be an object"); return; }
        if (!a.TryGetProperty("kind", out var kEl) || kEl.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, "ability needs a string 'kind'"); return; }
        string kind = kEl.GetString()!;
        if (!T.AbilityKinds.TryGetValue(kind, out var spec) || !InVersion(spec.Since)) { Fail(RejectionCauses.Vocabulary, $"ability kind '{kind}' unknown"); return; } // 0.3.21: Since
        if (!spec.Supported) { Fail(RejectionCauses.Unimplemented, $"ability kind '{kind}' not implemented"); return; }
        if (spec.Passthrough && _strictVocabulary) ReplacementFields(a);
        if (spec.Passthrough) return; // replacement: body is the pre-0.6 shape, validated by its own loader (A1 scope; slice C)
        AbilityBody(a, kind, a);
        if (kind == "triggered" && a.TryGetProperty("limit", out _) && InVersion(DslVocabulary.Batch9aSince) && (depth > 0 || !E9aLists.IsLimitedAsWritten(a, _minor)))
            Fail(RejectionCauses.Unimplemented, E9aLists.TriggerLimitRefused); // E9a row 8 (manifest triggerLimit)
        if (depth == 0) WrittenOutEquip(a, kind); // depth 1: the keyword's own expansion
        if (kind == "keyword") KeywordParams(a, true); // 0.3.36
        if (kind == "keyword" && a.TryGetProperty("target", out _) && !(a.TryGetProperty("keyword", out var tk) && tk.ValueKind == JsonValueKind.String && tk.GetString() == "equip"))
            Fail(RejectionCauses.Slot, "'target' belongs to equip only (702.6c)");
        if (kind == "keyword" && depth == 0) Expand(a);
    }

    /// <summary>A replacement ability's fields at each level (manifest `v06.replacementFields`): one it doesn't know, or that belongs a level
    /// lower, is refused by name (`damageScope` on the ability itself used to load and cover all damage).</summary>
    private void ReplacementFields(JsonElement a)
    {
        foreach (var (at, known) in V06Tables.ReplacementFields)
        {
            var o = at == "ability" ? a : a.TryGetProperty(at, out var x) ? x : default;
            if (o.ValueKind != JsonValueKind.Object) continue; // the loader names a missing or malformed part
            foreach (var p in o.EnumerateObject())
                if (!known.Contains(p.Name, StringComparer.Ordinal))
                    Fail(RejectionCauses.Structure, $"unknown field '{p.Name}' in a replacement ability{(at == "ability" ? "" : "'s '" + at + "'")}"
                        + (V06Tables.ReplacementFields.FirstOrDefault(k => k.Key != at && k.Value.Contains(p.Name, StringComparer.Ordinal)).Key is { } home ? $" (it belongs in {(home == "ability" ? "the ability itself" : "'" + home + "'")})" : ""));
        }
    }

    private void WrittenOutEquip(JsonElement a, string? kind) // E9a (702.6a; manifest writtenOutEquip)
    {
        if (kind == "activated" && InVersion(DslVocabulary.Batch9aSince) && E9aLists.IsWrittenOutEquip(a)) Fail(RejectionCauses.Unimplemented, E9aLists.WrittenOutEquipRefused);
    }

    private void AbilityBody(JsonElement obj, string kind, JsonElement owner)
    {
        var spec = T.AbilityKinds[kind];
        _attackCostField = kind == "static" && obj.TryGetProperty("static", out var acs) && acs.ValueKind == JsonValueKind.String && acs.GetString() == "attackCost";
        Fields(obj, spec.Fields, new Ctx(kind, null, null), skip: "kind");
        _attackCostField = false;
        Constraints("ability", obj);
        if (EventReferences.Refusal(kind, obj, InVersion(DslVocabulary.Batch5bSince)) is string noRef) Fail(RejectionCauses.Constraint, noRef); // E10 (manifest eventReferences): every version
        if (kind == "static") StaticParams(obj);
        if (kind == "costModifier") CostModifierParams(obj);
        if (kind == "activated" && obj.TryGetProperty("costModifier", out var acm) && acm.ValueKind == JsonValueKind.Object && InVersion("0.17")) CostModifierParams(acm); // 0.3.22 (W4)
        if (kind == "keyword" && obj.TryGetProperty("costModifier", out var kcm) && kcm.ValueKind == JsonValueKind.Object && InVersion(Monarch.Since)) CostModifierParams(kcm); // D112
        if (kind == "activated" && InVersion(DslVocabulary.Batch6a3Since)) ZoneReturnActivated(obj);
        if (kind == "activated" && InVersion(LibraryDepth.Since) && LibraryDepth.CostRefusal(obj) is { } noExile) Fail(RejectionCauses.Unimplemented, noExile); // D109
    }

    /// <summary>0.3.49 (v0.33, D84; manifest zoneReturns.sacrificeChosen / selfFromGraveyard): a sacrifice-a-[selector] cost is not
    /// implemented in a mana ability, and an ability with `zone: graveyard` is only "return this card to your hand" without the
    /// listed costs (113.6, 602.2).</summary>
    private void ZoneReturnActivated(JsonElement a)
    {
        var costs = a.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array ? cs.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.Object).ToList() : new();
        var effs = a.TryGetProperty("effects", out var es) && es.ValueKind == JsonValueKind.Array ? es.EnumerateArray().ToList() : new();
        static string? S(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
        bool SelfSel(JsonElement c) => c.TryGetProperty("selector", out var sl) && Canon(sl) == "{\"self\":true}";
        if (costs.Any(c => S(c, "cost") == "sacrifice" && c.TryGetProperty("selector", out var sl) && V06Tables.IsSacrificeChosenShape(sl))
            && effs.Any(e => S(e, "node") is string n && V06Tables.SacrificeChosenNotWithEffects.Contains(n)))
            Fail(RejectionCauses.Unimplemented, "a mana ability with a sacrifice cost of another permanent not implemented");
        if (costs.Any(c => S(c, "cost") == "sacrifice" && c.TryGetProperty("count", out var ct)
                && (!(c.TryGetProperty("selector", out var csl) && V06Tables.IsSacrificeChosenShape(csl)) || (ct.TryGetInt32(out int cn2) && cn2 > 1 && costs.Count > 1))))
            Fail(RejectionCauses.Unimplemented, "a sacrifice cost with a count: only of a chosen permanent you control, and above 1 only as the ability's one cost"); // E8a row 5
        if (S(a, "zone") != "graveyard") return;
        if (effs.Count != 1 || S(effs[0], "node") != "moveZone" || !effs[0].TryGetProperty("target", out var t) || Canon(t) != "{\"self\":true}"
            || costs.Any(c => S(c, "cost") is string cn && (V06Tables.SelfFromGraveyardCostsNot.Contains(cn) || (V06Tables.SelfFromGraveyardSelfCostsNot.Contains(cn) && SelfSel(c)))))
            Fail(RejectionCauses.Unimplemented, "an ability from the graveyard: only \"return this card to your hand\" without tap, untap, counter or self costs is implemented");
    }

    /// <summary>0.3.21 (v0.16, walkthrough 2026-11-28 §6): rules of a cost modifier the field walk can't state. A reduction by
    /// coloured or colorless mana is Unimplemented by name in part 1 (manifest `costModifier.reductionGenericOnly`; 118.7b-d).</summary>
    private void CostModifierParams(JsonElement a, bool ofCard = false)
    {
        // 0.3.22: a counted amount: {mana, per} or {totalManaValue}; never both counts, never mana with totalManaValue (Parameter).
        // Its selector counts permanents (`of` permanent) with the implemented fields only (manifest costModifier.countFields).
        if (a.TryGetProperty("amount", out var amt) && amt.ValueKind == JsonValueKind.Object)
        {
            bool per = amt.TryGetProperty("per", out var pe), tmv = amt.TryGetProperty("totalManaValue", out var te);
            if (tmv && (per || amt.TryGetProperty("mana", out _))) Fail(RejectionCauses.Parameter, "costModifier totalManaValue takes no mana and no per");
            foreach (var (on, sel, isPer) in new[] { (per, pe, true), (tmv, te, false) })
            {
                if (!on || sel.ValueKind != JsonValueKind.Object) continue;
                if (InVersion(DslVocabulary.Batch9aSince) && E9aLists.WhyNotCount(sel, isPer, ofCard) is { } e9) // E9a (manifest costModifier.graveyardCount, historic)
                { if (e9.Length > 0) Fail(RejectionCauses.Unimplemented, e9); continue; }
                if (!(sel.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "permanent"))
                    Fail(RejectionCauses.Unimplemented, "costModifier count of anything but permanents not implemented");
                foreach (var p in sel.EnumerateObject())
                    if (!V06Tables.CostCountFields.Contains(p.Name, StringComparer.Ordinal) && T.SelectorFields.ContainsKey(p.Name))
                        Fail(RejectionCauses.Unimplemented, $"costModifier count selector field '{p.Name}' not implemented");
            }
        }
        // W1: the const folded into the condition (an early `return` on it was unreachable, CS0162); same check if it changes
        if (DslVocabulary.CostReductionGenericOnly
            && a.TryGetProperty("direction", out var d) && d.ValueKind == JsonValueKind.String && d.GetString() == "reduce"
            && a.TryGetProperty("amount", out var am) && am.ValueKind == JsonValueKind.Object && am.TryGetProperty("mana", out var m)
            && m.ValueKind == JsonValueKind.String && System.Text.RegularExpressions.Regex.IsMatch(m.GetString()!, V06Tables.ManaPattern)
            && System.Text.RegularExpressions.Regex.IsMatch(m.GetString()!, "\\{[WUBRGC]\\}"))
            Fail(RejectionCauses.Unimplemented, "coloured cost reduction not implemented");
    }

    /// <summary>0.3.21 (W5, 107.3a): a mana cost holding an unimplemented symbol ({X}) is Unimplemented by name. 0.3.38 (F1):
    /// every symbol the engine can't read is Unimplemented by name too: a hybrid symbol in a file before 0.27, a Phyrexian symbol
    /// (O-45), any other unknown symbol.</summary>
    private void ManaCostSymbols(JsonElement o, string where)
    {
        if (!o.TryGetProperty("manaCost", out var mc) || mc.ValueKind != JsonValueKind.String) return;
        if (!InVersion(XAmounts.Since)) foreach (var sym in DslVocabulary.ManaCostUnimplementedSymbols) // {X} is read from v0.43 on (D96)
            if (mc.GetString()!.Contains("{" + sym + "}", StringComparison.Ordinal))
                Fail(RejectionCauses.Unimplemented, $"{where}{{{sym}}} in a mana cost not implemented (107.3a)");
        ManaSymbols(mc.GetString()!, where, phyrexianOk: true, xOk: true);
    }

    /// <summary>0.3.38 (F1): Unimplemented by name for each symbol of <paramref name="text"/> the engine can't read; true when it
    /// named one.</summary>
    private bool ManaSymbols(string text, string where, bool phyrexianOk = false, bool xOk = false)
    {
        bool named = false;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\\{([^}]*)\\}"))
        {
            var tok = m.Groups[1].Value.Trim().ToUpperInvariant();
            if (tok == "X" && !xOk && InVersion(XAmounts.Since)) { Fail(RejectionCauses.Unimplemented, $"{where}{{X}} not implemented here (107.3): only in a card's mana cost and an activated ability's mana cost"); named = true; continue; }
            if (tok.Length == 0 || int.TryParse(tok, out _) || tok is "W" or "U" or "B" or "R" or "G" or "C" || DslVocabulary.ManaCostUnimplementedSymbols.Contains(tok)) continue;
            // 0.3.42 (v0.28, 107.4f, D77): a single-colour Phyrexian symbol in a card's or an Adventure's mana cost, or in an
            // attackCost's cost; anywhere else (activation costs, ward, cost modifiers) and before 0.28 it stays Unimplemented.
            if (tok.Split('/') is [var pc, "P"] && pc.Length == 1 && "WUBRG".Contains(pc[0]))
            {
                if (phyrexianOk && _minor >= DslVocabulary.Batch4Minor) continue;
                Fail(RejectionCauses.Unimplemented, phyrexianOk ? $"{where}Phyrexian mana symbol {{{tok}}} needs schema 0.28 (107.4f)"
                    : $"{where}Phyrexian mana symbol {{{tok}}} not implemented here (107.4f, O-45)");
                named = true;
                continue;
            }
            if (ManaCost.IsHybridSymbol(tok))
            {
                if (_minor >= DslVocabulary.Batch3Minor) continue;
                Fail(RejectionCauses.Unimplemented, $"{where}hybrid mana symbol {{{tok}}} needs schema 0.27 (107.4e)");
            }
            else if (tok.Split('/').Contains("P")) Fail(RejectionCauses.Unimplemented, $"{where}Phyrexian mana symbol {{{tok}}} not implemented (107.4f, O-45)");
            else Fail(RejectionCauses.Unimplemented, $"{where}mana symbol {{{tok}}} not implemented");
            named = true;
        }
        return named;
    }

    /// <summary>0.3.42 (D77): set while an attackCost static's fields are checked, whose `cost` may hold Phyrexian symbols.</summary>
    private bool _attackCostField;

    private void StaticParams(JsonElement a)
    {
        if (!a.TryGetProperty("static", out var s) || s.ValueKind != JsonValueKind.String || !T.StaticNodes.TryGetValue(s.GetString()!, out var node)) return;
        var paramFields = T.AbilityKinds["static"].Fields.Where(f => f.Key != "static" && !V06Tables.StaticCommonFields.Contains(f.Key)).Select(f => f.Key);
        foreach (var f in paramFields)
            if (a.TryGetProperty(f, out _) && !node.Allowed.Contains(f)) Fail(RejectionCauses.Slot, $"static '{s.GetString()}' takes no '{f}'");
        foreach (var f in node.Required)
        {
            if (!a.TryGetProperty(f, out var v)) Fail(RejectionCauses.Slot, $"static '{s.GetString()}' needs '{f}'");
            else if (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 0) Fail(RejectionCauses.Parameter, $"static '{s.GetString()}' needs a non-empty '{f}'");
        }
        if (node.AnyOf && !node.Allowed.Any(f => a.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0))
            Fail(RejectionCauses.Slot, $"static '{s.GetString()}' needs at least one of {string.Join("/", node.Allowed)}");
        if (s.GetString() == "attackCost" && a.TryGetProperty("per", out var perEl) && !AbilityShapes.YourPermanents(perEl)) // E10
            Fail(RejectionCauses.Unimplemented, "attackCost `per`: permanents you control, by types or subtypes, only");
        if (s.GetString() != "attackCost") KeywordParams(a, s.GetString() == "grantKeyword");
        // 0.3.45 (v0.29, §2): an amount object only in modifyPT (definePT / setPT keep integers: a computed set would be a CDA, 604.3).
        if (!V06Tables.StaticAmountNodes.Contains(s.GetString()!, StringComparer.Ordinal))
            foreach (var f in new[] { "power", "toughness" })
                if (a.TryGetProperty(f, out var pv) && pv.ValueKind == JsonValueKind.Object) Fail(RejectionCauses.Unimplemented, $"static '{s.GetString()}' with an amount object for '{f}' not implemented"); // 0.3.42: attackCost's own `cost` (its field table)
        // E8a row 7 (manifest ruleStaticPlayers): whose spells a rule static is about, and castAsThoughFlash's one form.
        if (InVersion(DslVocabulary.Batch8aSince) && V06Tables.RuleStaticPlayers.TryGetValue(s.GetString()!, out var rsp))
        {
            if (a.TryGetProperty("players", out var rpv) && rpv.ValueKind == JsonValueKind.String && !rsp.Contains(rpv.GetString()!, StringComparer.Ordinal))
                Fail(RejectionCauses.Unimplemented, $"static '{s.GetString()}' with players '{rpv.GetString()}' not implemented");
            if (a.TryGetProperty("spells", out var rsv) && rsv.ValueKind == JsonValueKind.Object && !(rsv.TryGetProperty("of", out var rso) && rso.ValueKind == JsonValueKind.String && rso.GetString() == "spell"))
                Fail(RejectionCauses.Unimplemented, $"{s.GetString()}: `spells` is a selector of: spell");
            if (s.GetString() is "castAsThoughFlash" or DslVocabulary.CastForManaValue or CantBeCountered.Node or LibraryTop.Cast or GraveyardStatic.Node && (V06Tables.RuleStaticWithout[s.GetString()!].Any(f => a.TryGetProperty(f, out _))
                || (a.TryGetProperty("duration", out var rdv) && rdv.ValueKind == JsonValueKind.String && rdv.GetString() != "whileSourceRemains")))
                Fail(RejectionCauses.Unimplemented, $"{s.GetString()}: only for as long as its source remains, without affected, while or zone, is implemented");
        }
        if (InVersion(DslVocabulary.Batch9aSince) && s.GetString() is "freeFirstEquip" or "equipAtInstantSpeed") // E9a (manifest equipStatics)
        {
            string G(string k) => a.TryGetProperty(k, out var gv) ? gv.ValueKind == JsonValueKind.String ? gv.GetString()! : gv.GetRawText() : "";
            if (E9aLists.WhyNotEquipStatic(s.GetString()!, G("players"), G("duration"), G("while"), a.TryGetProperty("zone", out _) || a.TryGetProperty("affected", out _)) is { } eqw) Fail(RejectionCauses.Unimplemented, eqw);
        }
        if (InVersion(WholeStatics.SinceOf(s.GetString()!)) && WholeStatics.WhyNot(s.GetString()!, a) is { } notWhole) Fail(RejectionCauses.Unimplemented, notWhole); // D108 (manifest wholeStatics)
        if (s.GetString() == LegendRule.Node && InVersion(LegendRule.Since) && (V06Tables.RuleStaticWithout[LegendRule.Node].Any(f => a.TryGetProperty(f, out _)) // D104
            || a.TryGetProperty("duration", out var ldv) && ldv.ValueKind == JsonValueKind.String && ldv.GetString() != "whileSourceRemains" || !a.TryGetProperty("affected", out var laf) || !LegendRule.IsAffected(laf)))
            Fail(RejectionCauses.Unimplemented, LegendRule.Refused);
        if (s.GetString() == "extraTrigger" && V06Tables.RuleStaticWithout["extraTrigger"].Any(f => a.TryGetProperty(f, out _))) // E8a row 10
            Fail(RejectionCauses.Unimplemented, "extraTrigger: only from the battlefield, without zone, is implemented");
        // 0.3.36 (§5.3, ruling 3e2c7b6 change 8): "controls <selector>" reads other permanents' types (layer 4) and controllers
        // (layer 2), so on a layer-2 or layer-4 static it would be a 613.8 dependency this engine doesn't order: rejected by name.
        if (a.TryGetProperty("while", out var wh) && wh.ValueKind == JsonValueKind.Object && wh.TryGetProperty("condition", out var whc)
            && whc.ValueKind == JsonValueKind.String && whc.GetString() == "controls" && wh.TryGetProperty("selector", out var whs)
            && ControlsDefinition(whs) == null && s.GetString() is "setController" or "changeTypes")
            Fail(RejectionCauses.Unimplemented, $"'controls' with a selector on a layer-2/4 static ('{s.GetString()}') not implemented (613.8)");
        // AE (walkthrough §2.4/§6.2): "equipped creature" only where the 613.8a argument holds (StaticNode.HostAffected).
        if (a.TryGetProperty("affected", out var af) && af.ValueKind == JsonValueKind.Object && af.TryGetProperty("relation", out _)
            && (node.HostAffected != true || (node.HostAffectedSince is { } hs && !InVersion(hs)))) // 0.3.36: HostAffectedSince (changeTypes from v0.25)
            Fail(RejectionCauses.Unimplemented, $"static '{s.GetString()}' affecting the equipped creature not implemented");
    }

    /// <summary>0.3.36 (v0.25): a keyword's parameter matches the keyword: protection needs `from` (exactly one of colors/quality),
    /// landwalk needs `walk`, a granted ward needs `cost`; any other keyword takes none of them.</summary>
    private void KeywordParams(JsonElement a, bool applies)
    {
        string? k = a.TryGetProperty("keyword", out var kv) && kv.ValueKind == JsonValueKind.String ? kv.GetString() : null;
        bool hasFrom = a.TryGetProperty("from", out var from), hasWalk = a.TryGetProperty("walk", out _), hasCost = a.TryGetProperty("cost", out _);
        if (!applies || k == null) { if (hasFrom || hasWalk || hasCost) Fail(RejectionCauses.Slot, "from/walk/cost belong to grantKeyword and keyword abilities only"); return; }
        if (k == "protection" ? !hasFrom : hasFrom) Fail(RejectionCauses.Slot, k == "protection" ? "protection needs 'from'" : $"keyword '{k}' takes no 'from'");
        if (k == "landwalk" ? !hasWalk : hasWalk) Fail(RejectionCauses.Slot, k == "landwalk" ? "landwalk needs 'walk'" : $"keyword '{k}' takes no 'walk'");
        if (hasCost && k != "ward") Fail(RejectionCauses.Slot, $"keyword '{k}' takes no 'cost'");
        if (k == "ward" && a.TryGetProperty("static", out _) && !hasCost) Fail(RejectionCauses.Slot, "a granted ward needs 'cost'");
        if (hasFrom && from.ValueKind == JsonValueKind.Object && (from.TryGetProperty("colors", out _) == from.TryGetProperty("quality", out _)))
            Fail(RejectionCauses.Parameter, "protection 'from' needs exactly one of colors/quality");
    }

    /// <summary>0.3.36: the canonical keyword strings a protection/landwalk/ward (with its parameter) stands for (Keywords.*Prefix).</summary>
    internal static List<string> CanonicalKeywords(JsonNode a)
    {
        var k = (string?)a["keyword"];
        var l = new List<string>();
        if (k == "protection" && a["from"] is JsonObject f)
        {
            if ((string?)f["quality"] == "colorsOutsideCommanderIdentity") l.Add(MtgEngine.Keywords.ProtectionOutsideCommanderIdentity);
            else if (f["colors"] is JsonArray cs) foreach (var c in "WUBRG".Select(x => x.ToString())) if (cs.Any(n => (string?)n == c)) l.Add(MtgEngine.Keywords.ProtectionPrefix + c);
        }
        else if (k == "landwalk" && a["walk"] is JsonNode w)
        {
            using var d = JsonDocument.Parse(w.ToJsonString());
            l.Add(MtgEngine.Keywords.LandwalkPrefix + Canon(d.RootElement));
        }
        else if (k == "ward" && (string?)a["cost"] is string wc) l.Add(MtgEngine.Keywords.WardPrefix + ManaCost.Parse(wc));
        return l;
    }

    private void Expand(JsonElement kw)
    {
        if (!kw.TryGetProperty("keyword", out var k) || k.ValueKind != JsonValueKind.String || !T.KeywordExpansions.TryGetValue(k.GetString()!, out var tmpl)) return;
        // E9b (manifest grantedKeywordAbility.printedSince): a printed one is the same engine ability as a granted one; not judged as a hand-written effect.
        if (V06Tables.PrintedKeywordAbilitiesSince.TryGetValue(k.GetString()!, out var ps) && InVersion(ps)) return;
        // 0.3.26: a keyword from a later MINOR (valuesSince) is not expanded in an older file (its value is already Vocabulary).
        if (T.AbilityKinds["keyword"].Fields["keyword"].ValuesSince is { } kvs && kvs.TryGetValue(k.GetString()!, out var ksince) && !InVersion(ksince)) return;
        string costs = kw.TryGetProperty("costs", out var c) ? c.GetRawText() : "[]";
        using var doc = JsonDocument.Parse(ExpandTemplate(tmpl, costs, kw.TryGetProperty("n", out var nn) && nn.ValueKind == JsonValueKind.Number ? nn.GetRawText() : null));
        foreach (var a in doc.RootElement.EnumerateArray()) Ability(a.Clone(), 1);
    }

    /// <summary>0.3.26: a keyword expansion's template with its placeholders filled: $costs (the keyword ability's costs) and $n (its
    /// number, bushido N; 0 when absent: constraint bushidoNeedsN rejects that card anyway).</summary>
    public static string ExpandTemplate(string tmpl, string costs, string? n)
        => tmpl.Replace("\"$costs\"", costs).Replace("\"$n\"", n ?? "0");

    // ------------------------------------------------------------------ generic field walk
    private readonly record struct Ctx(string Kind, string? CondPos, JsonElement? Owner);

    private void Fields(JsonElement obj, Dictionary<string, FieldSpec> specs, Ctx ctx, string? skip = null)
    {
        foreach (var p in obj.EnumerateObject())
            if (p.Name != skip && (!specs.TryGetValue(p.Name, out var ps) || !InVersion(ps.Since))) Fail(RejectionCauses.Structure, $"unknown field '{p.Name}'");
        foreach (var (name, spec) in specs.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (!InVersion(spec.Since)) continue;
            bool noncreature = spec.CreatureOnlySince is string cs && InVersion(cs) && obj.TryGetProperty("types", out var ty) && ty.ValueKind == JsonValueKind.Array
                && !ty.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && t.GetString() == "Creature"); // E8a row 9
            if (!obj.TryGetProperty(name, out var v))
            {
                bool excused = noncreature || spec.RequiredUnless is string ru && ru.Split('|').Any(u => obj.TryGetProperty(u, out _) && specs.TryGetValue(u, out var us) && InVersion(us.Since)); // 0.3.38: a '|' list (addMana color)
                if (spec.Required && !excused) Fail(RejectionCauses.Structure, $"missing '{name}'");
                continue;
            }
            if (noncreature) Fail(RejectionCauses.Unimplemented, $"'{name}' on a noncreature token not implemented");
            Value(name, spec, v, ctx with { Owner = obj });
        }
    }

    private void Value(string name, FieldSpec spec, JsonElement v, Ctx ctx)
    {
        if (v.ValueKind == JsonValueKind.Null) { Fail(RejectionCauses.Structure, $"'{name}' must not be null"); return; }
        switch (spec.Type)
        {
            case "enum":
                if (v.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, $"'{name}' must be a string"); break; }
                if (spec.NamedSince != null && InVersion(spec.NamedSince) && !spec.Values!.Contains(v.GetString()!, StringComparer.Ordinal)) // batch 7b (122.1)
                {
                    if (NamedCounters.IsNamed(v.GetString())) break;
                    if (NamedCounters.Ruled.Contains(v.GetString()!, StringComparer.Ordinal)) { Fail(RejectionCauses.Unimplemented, $"'{name}' value '{v.GetString()}' not implemented (a counter with rules of its own)"); break; }
                }
                if (!spec.Values!.Contains(v.GetString()!, StringComparer.Ordinal)
                    || (spec.ValuesSince != null && spec.ValuesSince.TryGetValue(v.GetString()!, out var vs) && !InVersion(vs))) // G1: a value from a later MINOR
                    Fail(RejectionCauses.Vocabulary, $"'{name}' value '{v.GetString()}' unknown");
                else if (spec.Implemented != null && !spec.Implemented.Contains(v.GetString()!, StringComparer.Ordinal)
                         && !(spec.ImplementedSince != null && spec.ImplementedSince.TryGetValue(v.GetString()!, out var isn) && InVersion(isn))) // 0.3.46
                    Fail(RejectionCauses.Unimplemented, $"'{name}' value '{v.GetString()}' not implemented");
                break;
            case "int" when spec.OrXSince is { } ox && InVersion(ox) && XAmounts.IsPlainX(v): break; // D102: "remove X counters"
            case "int":
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n)) { Fail(RejectionCauses.Structure, $"'{name}' must be an integer"); break; }
                if (spec.Min != null && n < spec.Min) Fail(RejectionCauses.Parameter, $"'{name}' must be >= {spec.Min}");
                break;
            case "bool":
                if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) Fail(RejectionCauses.Structure, $"'{name}' must be a boolean");
                break;
            case "string":
                if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"'{name}' must be a string");
                else if (string.IsNullOrWhiteSpace(v.GetString())) Fail(RejectionCauses.Parameter, $"'{name}' must not be empty");
                break;
            case "mana":
                if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"'{name}' must be a string");
                else if (name == "amount" && InVersion(XAmounts.Since) && System.Text.RegularExpressions.Regex.IsMatch(v.GetString()!, V06Tables.ManaPatternX)) { } // 107.3a (D96): an activation cost
                else if (!System.Text.RegularExpressions.Regex.IsMatch(v.GetString()!, V06Tables.ManaPattern) && !ManaSymbols(v.GetString()!, $"'{name}': ", _attackCostField && name == "cost")
                    && !System.Text.RegularExpressions.Regex.IsMatch(v.GetString()!, _attackCostField && name == "cost" ? V06Tables.ManaPatternPhyrexian : V06Tables.ManaPatternHybrid))
                    Fail(RejectionCauses.Parameter, $"'{name}' is not a mana amount");
                break;
            case "strlist":
                if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of strings"); break; }
                int len = 0; bool allStr = true;
                foreach (var e in v.EnumerateArray())
                {
                    len++;
                    if (e.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of strings"); allStr = false; continue; }
                    string s = spec.ValuesFrom == "subtypes" ? SubtypeTable.Normalize(e.GetString()!) : e.GetString()!;
                    var vals = ValuesOf(spec);
                    if (vals != null && (_strictVocabulary || !spec.LegacyFreeText) && (!vals.Contains(s, StringComparer.Ordinal)
                        || (spec.ValuesSince != null && spec.ValuesSince.TryGetValue(s, out var svs) && !InVersion(svs)))) Fail(RejectionCauses.Vocabulary, $"'{name}' value '{s}' unknown"); // 0.3.37: valuesSince
                    else if (spec.Implemented != null && !spec.Implemented.Contains(s, StringComparer.Ordinal)
                        && !(spec.ImplementedSince != null && spec.ImplementedSince.TryGetValue(s, out var lsn) && InVersion(lsn))) Fail(RejectionCauses.Unimplemented, $"'{name}' value '{s}' not implemented");
                }
                if (allStr && spec.NonEmpty && len == 0) Fail(RejectionCauses.Parameter, $"'{name}' must not be empty");
                if (allStr && spec.ImplLen != null && len > 0 && len != spec.ImplLen) Fail(RejectionCauses.Unimplemented, $"'{name}' with {len} entries not implemented");
                break;
            case "chosenColors": // E8b (702.16a, 608.2d): protection's quality in an effect: exactly [{"chosen": "color"}]
                if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0) { Fail(RejectionCauses.Structure, $"'{name}' must be a non-empty array"); break; }
                foreach (var cc in v.EnumerateArray())
                    if (cc.ValueKind == JsonValueKind.String)
                    { if (!spec.Values!.Contains(cc.GetString()!, StringComparer.Ordinal)) Fail(RejectionCauses.Vocabulary, $"'{name}' value '{cc.GetString()}' unknown"); }
                    else if (!E8bLists.IsChosenColor(cc)) Fail(RejectionCauses.Structure, $"'{name}' holds colours or {{\"chosen\": \"color\"}}");
                if (v.GetArrayLength() != 1 || v[0].ValueKind == JsonValueKind.String) Fail(RejectionCauses.Unimplemented, "an effect granting protection from anything but one chosen colour not implemented");
                break;
            case "colorCombos": // 0.3.38 (v0.27, §3.3): addMana combinations, e.g. [["R","R"],["R","W"],["W","W"]]
                if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of colour lists"); break; }
                {
                    int nc = 0, width = -1;
                    foreach (var combo in v.EnumerateArray())
                    {
                        nc++;
                        if (combo.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"'{name}' must be an array of colour lists"); continue; }
                        int w = 0;
                        foreach (var c in combo.EnumerateArray())
                        {
                            w++;
                            if (c.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"'{name}' must be an array of colour lists");
                            else if (!spec.Values!.Contains(c.GetString()!, StringComparer.Ordinal)) Fail(RejectionCauses.Vocabulary, $"'{name}' value '{c.GetString()}' unknown");
                        }
                        if (w == 0) Fail(RejectionCauses.Parameter, $"'{name}' entries must not be empty");
                        if (width >= 0 && w != width) Fail(RejectionCauses.Parameter, $"'{name}' entries must all have the same length");
                        width = w;
                    }
                    if (nc == 0) Fail(RejectionCauses.Parameter, $"'{name}' must not be empty");
                }
                break;
            case "object":
                if (v.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, $"'{name}' must be an object"); break; }
                if (spec.Fields != null) Fields(v, spec.Fields, ctx);
                if (spec.Fields?.ContainsKey("spentOn") == true && v.TryGetProperty("effects", out _) && (v.TryGetProperty("grantKeyword", out _) || v.TryGetProperty("duration", out _))) Fail(RejectionCauses.Unimplemented, "a mana rider with both a keyword and effects not implemented"); // D97
                break;
            case "riderEffects": // D97 (manifest riderEffects)
                if (RiderEffects.Refused(v) is string rw) Fail(v.ValueKind == JsonValueKind.Array ? RejectionCauses.Unimplemented : RejectionCauses.Structure, rw);
                break;
            case "selector":
                {
                    if (_described && spec.Position == "target") { Selector(v, "target", out _); break; } // D127: every word of the selector; no shape
                    // E8a row 2 (manifest selfOrAnother): "~ or another nontoken Dwarf you control enters".
                    if (spec.Position == "triggerSource" && InVersion(DslVocabulary.Batch8aSince) && V06Tables.SelfOrAnother(v) is JsonElement soa
                        && ctx.Owner is System.Text.Json.JsonElement soo && V06Tables.IsEntersOnly(soo)) { Selector(soa, "triggerSource", out _); break; }
                    // E9a row 6 (manifest leavesGraveyard): judged whole; the zone is not a watcher field elsewhere.
                    if (spec.Position == "triggerSource" && InVersion(DslVocabulary.Batch9aSince) && ctx.Owner is System.Text.Json.JsonElement lgo
                        && lgo.TryGetProperty("on", out var lgn) && lgn.ValueKind == JsonValueKind.String && lgn.GetString() == "leavesGraveyard")
                    {
                        if (!E9aLists.IsLeavesGraveyard(lgo, v)) Fail(RejectionCauses.Unimplemented, E9aLists.LeavesGraveyardRefused);
                        else Selector(E9aLists.WithoutZone(v), "triggerSource", out _);
                        break;
                    }
                    // 0.3.49 (v0.33, D84): "this creature or a commander you control" (manifest zoneReturns.triggerSourceAnyOf) rides whole.
                    if (spec.Position == "triggerSource" && InVersion(DslVocabulary.Batch6a3Since) && V06Tables.IsSelfOrCommanderSource(v)) break;
                    // 0.3.49 (v0.33, D84): a zone return's target (manifest zoneReturns) is checked whole by ZoneReturnShape.
                    if (spec.Position == "target" && ctx.Kind != null && InVersion(DslVocabulary.Batch6a3Since)
                        && ctx.Owner is System.Text.Json.JsonElement zre && zre.TryGetProperty("node", out var zrn) && zrn.ValueKind == JsonValueKind.String && zrn.GetString() == "moveZone"
                        && ZoneReturnTargetKind(v, ctx.Kind, zre) is string zk) { _lastTarget = zk == "word" ? ListWord(v) : null; break; }
                    if (spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) // E9b (manifest perOpponentTarget): rides whole
                        && ctx.Owner is System.Text.Json.JsonElement poe && poe.TryGetProperty("node", out var pon) && pon.ValueKind == JsonValueKind.String
                        && pon.GetString() == "tap" && V06Tables.IsPerOpponentTargetShape(v)) { _lastTarget = null; break; }
                    if (spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) // E9b (manifest playerSacrifice): rides whole
                        && ctx.Owner is System.Text.Json.JsonElement pse && pse.TryGetProperty("node", out var psn) && psn.ValueKind == JsonValueKind.String
                        && psn.GetString() == "sacrifice" && V06Tables.IsPlayerSacrificeShape(v)) { _lastTarget = null; break; }
                    string? word = Selector(v, spec.Position!, out bool ok);
                    // 0.3.51 (v0.35, E6b; 611.2c; manifest spellGroups): a spell's pump / grantKeyword / untap on a group rides whole (a word that
                    // names the same set, creaturesYouControl, is that group too); its list word is "group".
                    if (ok && spec.Position == "target" && ctx.Kind == "spell" && InVersion(DslVocabulary.Batch6bSince)
                        && ctx.Owner is System.Text.Json.JsonElement sge && sge.TryGetProperty("node", out var sgn) && sgn.ValueKind == JsonValueKind.String
                        && DslVocabulary.SpellGroupNodes.Contains(sgn.GetString()!) && V06Tables.IsSpellGroupShape(v)) { _lastTarget = "group"; break; }
                    if (ok && spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) // E9b (manifest destroyGroup)
                        && ctx.Owner is System.Text.Json.JsonElement dge && dge.TryGetProperty("node", out var dgn) && dgn.ValueKind == JsonValueKind.String
                        && dgn.GetString() == "destroy" && V06Tables.IsDestroyGroupShape(v)) { _lastTarget = "group"; break; }
                    if (ok && spec.Position == "target" && ctx.Kind == "activated" && InVersion(DslVocabulary.Batch7bSince) // batch 7b (manifest removeKeywordGroup)
                        && ctx.Owner is System.Text.Json.JsonElement rke && rke.TryGetProperty("node", out var rkn) && rkn.ValueKind == JsonValueKind.String
                        && rkn.GetString() == "removeKeyword" && V06Tables.IsSpellGroupShape(v)) break;
                    // 0.3.53 (v0.36, E7a, D87): a triggered ability's one chosen target (603.3d), word or not; an activated ability's group or
                    // qualified creature target (manifest triggerListTarget, attachTriggerObject, qualifiedTarget, activatedGroups).
                    if (ok && spec.Position == "target" && ctx.Kind is "triggered" or "activated" && InVersion(DslVocabulary.Batch7aSince)
                        && ctx.Owner is System.Text.Json.JsonElement e7 && e7.TryGetProperty("node", out var e7n) && e7n.ValueKind == JsonValueKind.String)
                    {
                        string n7 = e7n.GetString()!;
                        if (ctx.Kind == "triggered" && name == "to" && n7 == "attach" && V06Tables.AttachTriggerObjectShape(e7) == "attachment") break;
                        if (ctx.Kind == "triggered" && name == "target" && V06Tables.TriggerListTargetNodes.Contains(n7) && V06Tables.IsTriggerTargetAnyShape(v)
                            && !(word != null && T.TriggerShapes.TryGetValue(n7, out var ts7) && ts7.Contains(word))
                            && (word != null || V06Tables.TriggerSingleTargetNodes.Contains(n7)))
                        {
                            if (n7 != "damage" && v.GetProperty("of").GetString() != "permanent") Fail(RejectionCauses.Unimplemented, $"triggered '{n7}' on a chosen target other than a permanent not implemented");
                            else if (V06Tables.TriggerSingleTargetNodes.Contains(n7) && !V06Tables.ListTargetEffectOk(e7)) Fail(RejectionCauses.Unimplemented, $"triggered '{n7}' on a chosen target with this duration not implemented");
                            break;
                        }
                        if (ctx.Kind == "activated" && V06Tables.ActivatedGroupNodes.Contains(n7) && V06Tables.IsGroupPumpShape(v)) break;
                        if (ctx.Kind == "activated" && V06Tables.QualifiedTargetNodes.Contains(n7) && V06Tables.IsQualifiedCreatureTarget(v)
                            && !(word != null && T.ActivatedTargets.TryGetValue(n7, out var at7) && at7.Contains(word))) { _lastTarget = "targetCreature"; break; }
                    }
                    // 0.3.38 (v0.27, walkthrough 2026-12-12-batch3 §5, rule 10): damage to each [selector] in any ability, and a pick at
                    // random among a [selector] (destroy in an activated ability): one general shape, word or not (the alias
                    // eachCreatureOpponentsControl canonicalises to it); the manifest's eachTarget / randomTarget list where.
                    if (ok && spec.Position == "target" && ctx.Kind != null && InVersion(DslVocabulary.Batch3Since)
                        && ctx.Owner is System.Text.Json.JsonElement me && me.TryGetProperty("node", out var mn) && mn.ValueKind == JsonValueKind.String
                        && ((V06Tables.DamageEachNodes.TryGetValue(mn.GetString()!, out var dek) && dek.Contains(ctx.Kind) && V06Tables.IsDamageEachShape(v))
                            || (V06Tables.RandomTargetNodes.TryGetValue(mn.GetString()!, out var rtk) && rtk.Contains(ctx.Kind) && V06Tables.IsRandomShape(v))
                            || (InVersion(DslVocabulary.Batch6a2Since) && V06Tables.ChosenObjectNodes.TryGetValue(mn.GetString()!, out var cok) && cok.Contains(ctx.Kind) && V06Tables.IsChosenShape(v)))) // 0.3.48
                        break;
                    // 0.3.42 (v0.28, §7): an activated damage's "target attacking or blocking creature" (manifest combatTarget).
                    if (ok && word == null && spec.Position == "target" && ctx.Kind == "activated" && InVersion(DslVocabulary.Batch4Since)
                        && ctx.Owner is System.Text.Json.JsonElement cte && cte.TryGetProperty("node", out var ctn) && ctn.ValueKind == JsonValueKind.String
                        && V06Tables.CombatTargetNodes.TryGetValue(ctn.GetString()!, out var ctk) && ctk.Contains("activated") && V06Tables.IsCombatTargetShape(v))
                        break;
                    // 0.3.42 (v0.28, §8): a grantAbility static's "[subtype]s you control" (manifest grantAffected) rides whole.
                    if (ok && word == null && spec.Position == "staticAffected" && InVersion(DslVocabulary.Batch4Since)
                        && ctx.Owner is System.Text.Json.JsonElement gae && gae.TryGetProperty("static", out var gan) && gan.ValueKind == JsonValueKind.String
                        && V06Tables.GrantAffectedNodes.Contains(gan.GetString()!, StringComparer.Ordinal) && V06Tables.IsGrantAffectedShape(v))
                        break;
                    // 0.3.45 (v0.29, §3): a modifyPT / grantKeyword / grantAbility static's filtered affected (manifest filteredAffected).
                    if (ok && word == null && spec.Position == "staticAffected" && InVersion(DslVocabulary.Batch5Since)
                        && ctx.Owner is System.Text.Json.JsonElement fae && fae.TryGetProperty("static", out var fan) && fan.ValueKind == JsonValueKind.String
                        && V06Tables.FilteredAffectedNodes.Contains(fan.GetString()!, StringComparer.Ordinal) && V06Tables.IsFilteredAffectedShape(v, InVersion(DslVocabulary.Batch8aSince), InVersion(RiderEffects.Since) && V06Tables.FilteredAffectedStateNodes.Contains(fan.GetString()!, StringComparer.Ordinal),
                            InVersion(EquipmentRules.Since) && EquipmentRules.HostNodes.Contains(fan.GetString()!, StringComparer.Ordinal)))
                        break;
                    // D104: noLegendRule's group (manifest legendRuleAffected); StaticParams names what isn't built.
                    if (ok && word == null && spec.Position == "staticAffected" && InVersion(LegendRule.Since)
                        && ctx.Owner is System.Text.Json.JsonElement lre && lre.TryGetProperty("static", out var lrn) && lrn.ValueKind == JsonValueKind.String && lrn.GetString() == LegendRule.Node && LegendRule.IsAffected(v))
                        break;
                    // 0.3.42 (v0.28, §8): a rule static's affected "you" (manifest playerAffected).
                    if (ok && word == null && spec.Position == "staticAffected" && InVersion(DslVocabulary.Batch4Since)
                        && ctx.Owner is System.Text.Json.JsonElement pae && pae.TryGetProperty("static", out var pan) && pan.ValueKind == JsonValueKind.String
                        && V06Tables.PlayerAffectedNodes.Contains(pan.GetString()!, StringComparer.Ordinal) && V06Tables.IsPlayerAffectedShape(v))
                        break;
                    // 0.3.21: a selector slot defined but not implemented yet (cost modifier amount per/totalManaValue, part 2).
                    if (ok && spec.Implemented is { Length: 0 }) { Fail(RejectionCauses.Unimplemented, $"'{name}' not implemented"); break; }
                    // E1: a watcher source (of permanent, WatcherSourceFields only) is implemented without a word; the constraints
                    // pair it with the watcher events.
                    if (ok && word == null && spec.Position == "triggerSource" && V06Tables.IsWatcherShape(v, InVersion(DslVocabulary.Batch2Since))) { }
                    // 0.3.37 (v0.26, §2.1): castSpell's source is the spell as cast; the constraints pair `of: spell` with castSpell.
                    else if (ok && word == null && spec.Position == "triggerSource" && InVersion(DslVocabulary.Batch2Since) && V06Tables.IsCastSourceShape(v)) { }
                    // 0.3.42 (v0.28, §1.6): dealsDamage's "a source you control" (any source, spells too); the constraints pair `of: any`
                    // with amountAtLeast.
                    else if (ok && word == null && spec.Position == "triggerSource" && InVersion(DslVocabulary.Batch4Since) && V06Tables.IsAmountSourceShape(v)) { }
                    else if (ok && word == null && spec.Position == "attachment" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch7aSince)
                             && ctx.Owner is System.Text.Json.JsonElement ae7 && V06Tables.AttachTriggerObjectShape(ae7) == "attachment") { } // 0.3.53 (v0.36, E7a)
                    // 0.3.28 (v0.21): a triggered ability's chosen target (manifest `triggerTarget`) needs no word.
                    else if (ok && word == null && spec.Position == "attachment" && ctx.Kind == "triggered" && InVersion(DslVocabulary.TriggerTargetSince)
                             && V06Tables.IsTriggerTargetShape(v)) { }
                    // 0.3.35 (ruling deb93ed-card-pool): or in the other slot of `triggerTarget.implementsAlso` ("attach this to target ..."),
                    // the attachment {self: true}: a chosen target, word or not (it sets no target word: the pairing is the shape).
                    else if (ok && ctx.Kind == "triggered" && InVersion(DslVocabulary.TriggerTargetSince) && V06Tables.IsTriggerTargetShape(v)
                             && ctx.Owner is System.Text.Json.JsonElement ce && V06Tables.IsAlsoTargetSlot(ce, name)) { break; }
                    else if (ok && word == null && spec.Position == "damageRecipient" && v.TryGetProperty("of", out var rof) && rof.ValueKind == JsonValueKind.String && rof.GetString() == "permanent")
                        Fail(RejectionCauses.Unimplemented, "damage recipient 'permanent' not implemented"); // E2 (ruling b40c0c9 ask 4)
                    // 0.3.36 (v0.25, §8.4): a triggered pump's group (Nagao) rides whole; locked at resolution (611.2c).
                    else if (ok && word == null && spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch1Since)
                             && ctx.Owner is System.Text.Json.JsonElement pe && pe.TryGetProperty("node", out var pn) && pn.ValueKind == JsonValueKind.String
                             && V06Tables.TriggerGroupNodes.TryGetValue(pn.GetString()!, out var gns) && InVersion(gns) && V06Tables.IsGroupPumpShape(v)) { } // 0.3.37: + addCounters (Cathars' Crusade)
                    // 0.3.37 (v0.26, §5.1, O-30): a chosen target of any controller, player or permanent, for addCounters/damage.
                    else if (ok && word == null && spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch2Since)
                             && ctx.Owner is System.Text.Json.JsonElement ae && ae.TryGetProperty("node", out var an) && an.ValueKind == JsonValueKind.String
                             && V06Tables.TriggerTargetAnyNodes.Contains(an.GetString()!, StringComparer.Ordinal) && V06Tables.IsTriggerTargetAnyShape(v)) { }
                    // 0.3.42 (v0.28, §6): castFromGraveyard's chosen card in your graveyard (manifest triggerTarget.graveyardCard).
                    else if (ok && word == null && spec.Position == "target" && ctx.Kind == "triggered" && InVersion(DslVocabulary.Batch4Since)
                             && ctx.Owner is System.Text.Json.JsonElement ge && ge.TryGetProperty("node", out var gn) && gn.ValueKind == JsonValueKind.String
                             && gn.GetString() == "castFromGraveyard" && V06Tables.IsGraveyardCardTargetShape(v)) { }
                    // 0.3.46 (v0.30, walkthrough 2026-12-18-batch5 §6): dealsDamage "to a player or planeswalker" (manifest playerOrPlaneswalker).
                    else if (ok && word == null && spec.Position == "damageRecipient" && InVersion(DslVocabulary.Batch5bSince) && V06Tables.IsPlayerOrPlaneswalkerShape(v)) { }
                    else if (ok && word == null && spec.Position is "target" or "staticAffected" or "triggerSource" or "attachment" or "damageRecipient" or "effectSource")
                        Fail(RejectionCauses.Unimplemented, $"selector '{name}' has no engine shape yet");
                    // 0.3.37 (v0.26): a group of a group node that happens to have a word ("creatures you control") rides whole too.
                    // (Any group node from its MINOR, as the manifest's triggerGroups says: a pump of "creatures you control" was refused
                    // by the checker at v0.25 while the oracle accepted it; fixed here, verdict change recorded in the 0.3.37 report.)
                    if (ok && word != null && spec.Position == "target" && ctx.Kind == "triggered"
                        && ctx.Owner is System.Text.Json.JsonElement we && we.TryGetProperty("node", out var wn) && wn.ValueKind == JsonValueKind.String
                        && V06Tables.TriggerGroupNodes.TryGetValue(wn.GetString()!, out var wgs) && InVersion(wgs) && V06Tables.IsGroupPumpShape(v)) break;
                    // AE: an effect's chosen-target slot is the one at position "target" (attach names it `to`).
                    if (ok && word != null && spec.Position == "target" && ctx.Kind != null) _lastTarget = word;
                    break;
                }
            case "amount": Amount(name, v, spec); break;
            case "condition": Condition(name, v, spec.Position == "nested" ? ctx.CondPos : spec.Position); break;
            case "conditions":
                if (v.ValueKind != JsonValueKind.Array) Fail(RejectionCauses.Structure, $"'{name}' must be an array of conditions");
                else foreach (var e in v.EnumerateArray()) Condition(name, e, ctx.CondPos);
                break;
            case "costs": Costs(v, ctx.Kind); break;
            case "additionalCosts": SpellAdditionalCosts(v); break; // 0.3.48 (v0.32, D83)
            case "results": { var keep = _lastTarget; DiceResults(v, ctx); _lastTarget = keep; } break; // 0.3.51 (v0.35, D86)
            case "ability": // 0.3.36 (v0.25, 113.10): a granted ability: activated or triggered, judged as a card's
                if (v.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, $"'{name}' must be an ability object"); break; }
                // 0.3.42 (v0.28, §9; manifest v06.grantedKeywordAbility): a keyword ability whose expansion is granted ("has myriad").
                bool gkw = v.TryGetProperty("kind", out var gk0) && gk0.ValueKind == JsonValueKind.String && gk0.GetString() == "keyword"
                           && InVersion(DslVocabulary.Batch4Since) && v.TryGetProperty("keyword", out var gkn) && gkn.ValueKind == JsonValueKind.String
                           && V06Tables.GrantedKeywordAbilities.Contains(gkn.GetString())
                           && (!V06Tables.GrantedKeywordAbilitiesSince.TryGetValue(gkn.GetString()!, out var gks) || InVersion(gks));
                if (gkw && v.GetProperty("keyword").GetString() == "equip" && !E9aLists.GrantsToEquipment(ctx.Owner)) // E9a row 3 (301.5): only an Equipment can use it
                { Fail(RejectionCauses.Unimplemented, "a granted equip on anything but Equipment not implemented"); break; }
                if (gkw && v.TryGetProperty("costModifier", out _) && InVersion(Monarch.Since)) { Fail(RejectionCauses.Unimplemented, "a granted equip with its own costModifier not implemented"); break; } // D112
                if (!gkw && !(v.TryGetProperty("kind", out var gk) && gk.ValueKind == JsonValueKind.String && gk.GetString() is "activated" or "triggered"))
                { Fail(RejectionCauses.Unimplemented, "a granted ability other than activated, triggered or a granted keyword ability not implemented"); break; }
                { var keep = _lastTarget; Ability(v, 1); if (v.ValueKind == JsonValueKind.Object) WrittenOutEquip(v, v.TryGetProperty("kind", out var wok) && wok.ValueKind == JsonValueKind.String ? wok.GetString() : null); _lastTarget = keep; }
                break;
            case "abilities": // 0.3.27 (v0.20, 111.3): a token's own abilities, judged as a card's (one ability vocabulary)
                if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"'{name}' must be an array"); break; }
                { var keep = _lastTarget; foreach (var ab in v.EnumerateArray()) Ability(ab, 0); _lastTarget = keep; } // the outer effect's target stays
                break;
            case "effects": Effects(v, ctx.Kind, ctx.Owner!.Value); break;
            default: Fail(RejectionCauses.Structure, $"table error: field type '{spec.Type}'"); break;
        }
    }

    /// <summary>0.3.38 (v0.27, walkthrough §2.6): `{"chosen":"creatureType"}` in subtypes / anySubtypes, `{"chosen":"color"}` in
    /// colors / anyColors: the value the ability's source chose as it entered (614.1c), bound before evaluation (I21). Implemented
    /// at costAffected only (Urza's Incubator); elsewhere a named rejection.</summary>
    private void ChosenRef(JsonElement e, string field, string position, JsonElement sel)
    {
        if (!InVersion(DslVocabulary.Batch3Since)) { Fail(RejectionCauses.Vocabulary, $"selector '{field}' value 'chosen' not implemented before DSL {DslVocabulary.Batch3Since}"); return; }
        if (e.EnumerateObject().Count() != 1 || e.GetProperty("chosen").ValueKind != JsonValueKind.String)
        { Fail(RejectionCauses.Structure, $"selector '{field}' chosen reference must be {{\"chosen\": <kind>}}"); return; }
        string kind = e.GetProperty("chosen").GetString()!;
        string want = V06Tables.ChosenRefFields.TryGetValue(field, out var wk) ? wk : ""; // the manifest's selector.chosen.fields
        if (kind != want) { Fail(RejectionCauses.Parameter, $"selector '{field}' cannot hold a chosen '{kind}'"); return; }
        if (V06Tables.ChosenPositionsSince.TryGetValue(position, out var cps) && InVersion(cps) // batch 7b (607.2d)
            && (position != "triggerSource" || (sel.TryGetProperty("of", out var sof) && sof.ValueKind == JsonValueKind.String && sof.GetString() == "spell"))) return;
        if (position != V06Tables.CostAffected) Fail(RejectionCauses.Unimplemented, $"selector '{field}' chosen reference at position {position} not implemented (costAffected only)");
    }

    private string[]? ValuesOf(FieldSpec spec) => spec.ValuesFrom == "subtypes" ? T.SelectorFields["subtypes"].Values : spec.Values;

    private string? _lastTarget;

    // ------------------------------------------------------------------ selector
    private string? Selector(JsonElement s, string position, out bool ok)
    {
        ok = false;
        if (s.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "selector must be an object"); return null; }
        int before = F.Count;
        foreach (var p in s.EnumerateObject())
        {
            if (!T.SelectorFields.TryGetValue(p.Name, out var f) || !InVersion(f.Since)) { Fail(RejectionCauses.Vocabulary, $"selector field '{p.Name}' unknown"); continue; }
            if (!f.Positions.Contains(position) || (f.PositionsSince != null && f.PositionsSince.TryGetValue(position, out var psn) && !InVersion(psn))) // 0.3.28
            { Fail(RejectionCauses.Position, $"selector field '{p.Name}' not legal at position {position}"); continue; }
            var v = p.Value;
            switch (f.Type)
            {
                case "bool":
                    if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be a boolean");
                    break;
                case "string":
                    if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be a string");
                    else if (string.IsNullOrWhiteSpace(v.GetString())) Fail(RejectionCauses.Parameter, $"selector '{p.Name}' must not be empty");
                    break;
                case "enum":
                    if (v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be a string");
                    else if (!f.Values!.Contains(v.GetString()!, StringComparer.Ordinal)
                             || (f.ValuesSince != null && f.ValuesSince.TryGetValue(v.GetString()!, out var fvs) && !InVersion(fvs))) // 0.3.37
                        Fail(RejectionCauses.Vocabulary, $"selector '{p.Name}' value '{v.GetString()}' unknown");
                    else if (p.Name == "mode" && v.GetString() == "random" && position != "target") // 0.3.38 (§5): an effect target only
                        Fail(RejectionCauses.Position, $"selector mode 'random' not legal at position {position}");
                    break;
                case "selector": // 0.3.37 (v0.26): attachedBy: a nested selector over the attachments (no of/self of its own)
                    Nested(v, f.Sub!["position"][0], p.Name);
                    break;
                case "selectors": // 0.3.37 (v0.26): anyOf: alternatives, each a nested selector
                    if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() < 2) { Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be an array of at least two selectors"); break; }
                    foreach (var e in v.EnumerateArray()) Nested(e, f.Sub!["position"][0], p.Name);
                    if (!_described && v.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && DescribedTargets.MemberFields.Any(m => e.TryGetProperty(m, out _) && T.SelectorFields[m] is { } mf && mf.PositionsSince!.TryGetValue("anyOfMember", out var ms) && InVersion(ms)))) Fail(RejectionCauses.Unimplemented, $"selector '{p.Name}' with a keyword in a member outside a described target not implemented"); // D127
                    if (position != "spellSpent" && v.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && (e.TryGetProperty("colorless", out _) || e.TryGetProperty("stats", out _)))) Fail(RejectionCauses.Unimplemented, $"selector '{p.Name}' with `colorless` or `stats` implemented for spells only"); // D110, D113
                    else if (v.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("stats", out var st) && st.ValueKind == JsonValueKind.Array && st.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("stat", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "manaValue"))) // D113
                        Fail(RejectionCauses.Unimplemented, $"selector '{p.Name}': a spell's power or toughness only, not its mana value");
                    break;
                case "enumlist":
                    if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be an array"); break; }
                    if (v.GetArrayLength() == 0) Fail(RejectionCauses.Parameter, $"selector '{p.Name}' must not be empty");
                    foreach (var e in v.EnumerateArray())
                        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("chosen", out _)) ChosenRef(e, p.Name, position, s); // 0.3.38 (v0.27, §2.6)
                        else if (e.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"selector '{p.Name}' must be an array of strings");
                        else if (!f.Values!.Contains(p.Name is "subtypes" or "notSubtypes" ? SubtypeTable.Normalize(e.GetString()!) : e.GetString()!, StringComparer.Ordinal)
                                 || (f.ValuesSince != null && f.ValuesSince.TryGetValue(e.GetString()!, out var evs) && !InVersion(evs))) Fail(RejectionCauses.Vocabulary, $"selector '{p.Name}' value '{e.GetString()}' unknown"); // 0.3.37
                    break;
                case "stats":
                    if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, "selector 'stats' must be an array"); break; }
                    if (v.GetArrayLength() == 0) Fail(RejectionCauses.Parameter, "selector 'stats' must not be empty");
                    foreach (var e in v.EnumerateArray())
                    {
                        if (e.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "stats entry must be an object"); continue; }
                        foreach (var q in e.EnumerateObject()) if (q.Name is not ("stat" or "op" or "value")) Fail(RejectionCauses.Structure, $"unknown stats field '{q.Name}'");
                        SubEnum(e, "stat", f.Sub!["stat"]); SubEnum(e, "op", f.Sub["op"]);
                        if (!e.TryGetProperty("value", out var val) || val.ValueKind != JsonValueKind.Number || !val.TryGetInt32(out _)) Fail(RejectionCauses.Structure, "stats 'value' must be an integer");
                    }
                    break;
                case "quantity":
                    if (v.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "selector 'quantity' must be an object"); break; }
                    foreach (var q in v.EnumerateObject()) if (q.Name is not ("kind" or "n")) Fail(RejectionCauses.Structure, $"unknown quantity field '{q.Name}'");
                    SubEnum(v, "kind", f.Sub!["kind"]);
                    if (v.TryGetProperty("n", out var nn))
                    {
                        if (nn.ValueKind != JsonValueKind.Number || !nn.TryGetInt32(out int nv)) Fail(RejectionCauses.Structure, "quantity 'n' must be an integer");
                        else if (nv < 1) Fail(RejectionCauses.Parameter, "quantity 'n' must be >= 1");
                    }
                    break;
            }
        }
        if (!NestedPositions.Contains(position) && !s.TryGetProperty("of", out _) && !s.TryGetProperty("self", out _)) Fail(RejectionCauses.Structure, "selector needs 'of' or 'self'");
        if (F.Count != before) return null;
        ok = true;
        Constraints("selector", s);
        if (F.Count != before) { ok = false; return null; }
        return _wordByCanon.TryGetValue(position, out var m) && m.TryGetValue(Canon(s), out var w)
            ? (DslVocabulary.TargetWordsSince.TryGetValue(w, out var wsince) && !InVersion(wsince) ? null : w) // 0.3.47: a word from a later MINOR is no word before it
            : null;
    }

    /// <summary>0.3.37 (v0.26): positions of nested selectors (attachedBy, anyOf members): no `of`/`self` of their own; they read the
    /// object the outer selector matches (anyOf) or its attachments (attachedBy).</summary>
    private static readonly string[] NestedPositions = V06Tables.NestedSelectorPositions;
    private void Nested(JsonElement v, string position, string name)
    {
        if (v.ValueKind != JsonValueKind.Object || !v.EnumerateObject().Any()) { Fail(RejectionCauses.Structure, $"selector '{name}' needs a non-empty selector object"); return; }
        Selector(v, position, out _);
    }

    private void SubEnum(JsonElement o, string name, string[] values)
    {
        if (!o.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) Fail(RejectionCauses.Structure, $"'{name}' must be a string");
        else if (!values.Contains(v.GetString()!, StringComparer.Ordinal)) Fail(RejectionCauses.Vocabulary, $"'{name}' value '{v.GetString()}' unknown");
    }

    /// <summary>Canonical JSON: keys sorted, arrays of scalars sorted, no whitespace. Selector equality is equality of this form.</summary>
    public static string Canon(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                return "{" + string.Join(",", e.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => JsonSerializer.Serialize(p.Name) + ":" + Canon(p.Value))) + "}";
            case JsonValueKind.Array:
                var items = e.EnumerateArray().Select(Canon).ToList();
                if (e.EnumerateArray().All(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number)) items.Sort(StringComparer.Ordinal);
                return "[" + string.Join(",", items) + "]";
            default: return Scalar(e);
        }
    }

    /// <summary>0.3.3 (ruling 9be8fc7 F5): a scalar by its decoded value, never its raw text ("\u0070layer" is "player").</summary>
    public static string Scalar(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => JsonSerializer.Serialize(e.GetString()),
        JsonValueKind.Number => e.TryGetDecimal(out var d) ? d.ToString("G29", System.Globalization.CultureInfo.InvariantCulture) : e.GetDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => e.GetRawText(),
    };

    // ------------------------------------------------------------------ amount / cost / condition
    private void Amount(string name, JsonElement v, FieldSpec spec)
    {
        if (v.ValueKind == JsonValueKind.Number)
        {
            if (!v.TryGetInt32(out int n)) Fail(RejectionCauses.Structure, $"'{name}' must be an integer");
            else if (spec.Min != null && n < spec.Min) Fail(RejectionCauses.Parameter, $"'{name}' must be >= {spec.Min}");
            return;
        }
        if (v.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, $"'{name}' must be an integer or an amount object"); return; }
        if (!InVersion(spec.AmountObjectSince)) { Fail(RejectionCauses.Structure, $"'{name}' must be an integer"); return; } // 0.3.25: pump before v0.18
        if (!v.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, $"'{name}' amount needs a string 'kind'"); return; }
        if (!T.AmountKinds.TryGetValue(k.GetString()!, out var ak) || !InVersion(ak.Since)) { Fail(RejectionCauses.Vocabulary, $"amount kind '{k.GetString()}' unknown"); return; }
        if (!ak.Positions.Contains(spec.Position!)) { Fail(RejectionCauses.Position, $"amount kind '{k.GetString()}' not legal in {spec.Position}"); return; }
        var ps = ak.Params ?? new();
        Fields(v, ps, new Ctx("amount", null, null), skip: "kind");
        if (k.GetString() == "fixed" && v.TryGetProperty("n", out var nv) && nv.ValueKind == JsonValueKind.Number && nv.TryGetInt32(out int fn) && spec.Min != null && fn < spec.Min)
            Fail(RejectionCauses.Parameter, $"'{name}' must be >= {spec.Min}");
        // 0.3.25 (v0.18, D57): a counted kind counts permanents with the count fields a counted cost amount implements.
        if (ak.CountFields != null && v.TryGetProperty("of", out var sel) && sel.ValueKind == JsonValueKind.Object)
        {
            if (!(sel.TryGetProperty("of", out var sof) && sof.ValueKind == JsonValueKind.String && sof.GetString() == ak.CountOf))
                Fail(RejectionCauses.Unimplemented, $"amount kind '{k.GetString()}' count of anything but {ak.CountOf}s not implemented");
            foreach (var p in sel.EnumerateObject())
                if (!ak.CountFields.Contains(p.Name, StringComparer.Ordinal) && !(spec.Position == "effect" && V06Tables.EffectCountFieldsSince.TryGetValue(p.Name, out var efs) && InVersion(efs)) && T.SelectorFields.ContainsKey(p.Name))
                    Fail(RejectionCauses.Unimplemented, $"amount kind '{k.GetString()}' count selector field '{p.Name}' not implemented");
        }
        bool supported = ak.Supported || (ak.SupportedSince != null && InVersion(ak.SupportedSince));
        if (!supported) Fail(RejectionCauses.Unimplemented, $"amount kind '{k.GetString()}' not implemented");
        else if (ak.ImplementedPositions != null && !ak.ImplementedPositions.Contains(spec.Position!)
                 && !(ak.ImplementedPositionsSince != null && ak.ImplementedPositionsSince.TryGetValue(spec.Position!, out var ips) && InVersion(ips)))
            Fail(RejectionCauses.Unimplemented, $"amount kind '{k.GetString()}' not implemented in {spec.Position}");
    }

    /// <summary>0.3.25 (v0.18, ruling 9571415): an amount object whose kind is not `fixed` (computed when the effect is applied, 608.2h).</summary>
    internal static bool IsComputed(JsonElement v)
        => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() != "fixed";

    /// <summary>0.3.25: where a computed amount may stand (manifest `amount.computedSlots`, `amount.computedOwners`), and `statOf` `of:
    /// target` needs a targeted effect (or spell targets) in the same owner. Run on an effect list the field walk accepted.</summary>
    private void ComputedAmounts(string kind, JsonElement effects, bool hasTarget)
    {
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("node", out var nEl) || nEl.ValueKind != JsonValueKind.String) continue;
            string node = nEl.GetString()!;
            if (!T.EffectNodes.TryGetValue(node, out var en)) continue;
            foreach (var (slot, spec) in en.Slots.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (spec.Type != "amount" || !e.TryGetProperty(slot, out var v) || !IsComputed(v)) continue;
                // Only a kind this file's MINOR implements: an earlier file keeps its verdict (I13; the kind is Unimplemented there).
                if (!(T.AmountKinds.TryGetValue(v.GetProperty("kind").GetString()!, out var ak) && InVersion(ak.Since)
                      && (ak.Supported || (ak.SupportedSince != null && InVersion(ak.SupportedSince))))) continue;
                if (!V06Tables.ComputedAmountOwners.Contains(kind) || !(V06Tables.ComputedAmountSlots.TryGetValue(node, out var slots) && slots.Contains(slot)))
                    Fail(RejectionCauses.Unimplemented, $"computed amount in {kind} '{node}.{slot}' not implemented");
                else if (v.TryGetProperty("kind", out var k) && k.GetString() == "statOf" && v.TryGetProperty("of", out var of)
                    && of.ValueKind == JsonValueKind.String && of.GetString() == "target" && !hasTarget)
                    Fail(RejectionCauses.Constraint, $"amount statOf 'of: target' needs a targeted effect in the same {kind}");
            }
        }
    }

    /// <summary>0.3.48 (v0.32, D83; 601.2b, 601.2f, 118.8): a spell's additional costs. Defined: a list of cost objects; implemented: exactly
    /// one `discard` with `count` (no selector).</summary>
    private void SpellAdditionalCosts(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, "additionalCosts must be an array"); return; }
        if (v.GetArrayLength() == 0) { Fail(RejectionCauses.Structure, "additionalCosts must not be empty"); return; }
        foreach (var c in v.EnumerateArray())
        {
            if (c.ValueKind != JsonValueKind.Object || !c.TryGetProperty("cost", out var ck) || ck.ValueKind != JsonValueKind.String)
            { Fail(RejectionCauses.Structure, "an additional cost needs a string 'cost'"); return; }
            if (!T.CostKinds.TryGetValue(ck.GetString()!, out var kind0)) { Fail(RejectionCauses.Vocabulary, $"cost '{ck.GetString()}' unknown"); return; }
            int before = F.Count;
            Fields(c, kind0.Params, new Ctx("cost", null, null), skip: "cost");
            if (F.Count != before) return;
            if (ck.GetString() != "discard" || c.TryGetProperty("selector", out _))
            { Fail(RejectionCauses.Unimplemented, $"spell additional cost '{ck.GetString()}'{(c.TryGetProperty("selector", out _) ? " with a selector" : "")} not implemented"); return; }
        }
        if (v.GetArrayLength() != 1) Fail(RejectionCauses.Unimplemented, "more than one spell additional cost not implemented");
    }

    private void Costs(JsonElement v, string kind)
    {
        if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, "costs must be an array"); return; }
        var spec = T.AbilityKinds[kind];
        int n = 0; bool allImpl = true;
        var seenKinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in v.EnumerateArray())
        {
            n++;
            if (c.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "cost must be an object"); allImpl = false; continue; }
            if (!c.TryGetProperty("cost", out var ck) || ck.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, "cost needs a string 'cost'"); allImpl = false; continue; }
            string cn = ck.GetString()!;
            if (!T.CostKinds.TryGetValue(cn, out var kind0) || !InVersion(kind0.Since)) { Fail(RejectionCauses.Vocabulary, $"cost '{cn}' unknown"); allImpl = false; continue; }
            string cpos = kind == "keyword" ? "activated" : kind;
            if (!kind0.Positions.Contains(cpos) || (spec.Costs.Length > 0 && !spec.Costs.Contains(cn))) { Fail(RejectionCauses.Slot, $"cost '{cn}' not legal for {kind}"); allImpl = false; continue; }
            int before = F.Count;
            Fields(c, kind0.Params, new Ctx("cost", null, null), skip: "cost");
            if (kind0.ObjectScope.Length > 0 && c.TryGetProperty("selector", out var cs) && cs.ValueKind == JsonValueKind.Object && F.Count == before
                && Canon(cs) != "{\"self\":true}"
                && !(cn == "sacrifice" && kind == "activated" && InVersion(DslVocabulary.Batch6a3Since) && V06Tables.IsSacrificeChosenShape(cs))) // 0.3.49 (v0.33, D84): "Sacrifice a land"
                Fail(RejectionCauses.Constraint, $"cost '{cn}' selector must be {{self:true}} (objectScope)");
            if (!spec.CostsImplemented.Contains(cn)) allImpl = false;
            if (!seenKinds.Add(cn) && spec.ImplementedCostsMax != null) allImpl = false; // a kind twice: not implemented
        }
        if (n == 0) Fail(RejectionCauses.Structure, "costs must not be empty");
        else if (!allImpl || (spec.ImplementedCostsMax is int mx ? n > mx : n != spec.ImplementedCosts)) Fail(RejectionCauses.Unimplemented, "cost list not implemented");
    }

    private void Condition(string name, JsonElement v, string? pos)
    {
        if (v.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, $"'{name}' must be a condition object"); return; }
        if (!v.TryGetProperty("condition", out var ck) || ck.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, "condition needs a string 'condition'"); return; }
        string cn = ck.GetString()!;
        if (!T.ConditionKinds.TryGetValue(cn, out var kind) || !InVersion(kind.Since)) { Fail(RejectionCauses.Vocabulary, $"condition '{cn}' unknown"); return; }
        if (pos != null && (!kind.Positions.Contains(pos) || (kind.PositionsSince != null && kind.PositionsSince.TryGetValue(pos, out var psn) && !InVersion(psn))))
        { Fail(RejectionCauses.Position, $"condition '{cn}' not legal in {pos}"); return; }
        int before = F.Count;
        Fields(v, kind.Params, new Ctx("condition", pos, null), skip: "condition");
        bool supportedHere = kind.Supported || (pos != null && kind.SupportedSince != null && kind.SupportedSince.TryGetValue(pos, out var ss) && InVersion(ss));
        if (!supportedHere) { Fail(RejectionCauses.Unimplemented, $"condition '{cn}' not implemented"); return; }
        if (cn == "controls" && F.Count == before && Prepared.OfCards(v)) Fail(RejectionCauses.Unimplemented, Prepared.ControlsCardRefused); // D119 (109.4): it would be asked of no permanent, and threw in play
        if (cn == Prepared.Condition && F.Count == before && !(v.TryGetProperty("selector", out var gcs) && Prepared.Counts(gcs))) Fail(RejectionCauses.Unimplemented, Prepared.ConditionRefused);
        if (cn == "controls" && F.Count == before)
        {
            bool atLeastOk = !v.TryGetProperty("atLeast", out var al) || (al.TryGetInt32(out int a1) && a1 == 1)
                || (pos != null && kind.AtLeastSince != null && kind.AtLeastSince.TryGetValue(pos, out var als) && InVersion(als)); // 0.3.37: "six or more lands"
            // 0.3.36 (v0.25, §5.3): a static's `while` takes any selector ("as long as you control a Mountain"); StaticParams limits
            // it to layer 5-7 nodes.
            bool shape = v.TryGetProperty("selector", out var sel) && (ControlsDefinition(sel) != null
                || (pos != null && kind.AnySelectorSince != null && kind.AnySelectorSince.TryGetValue(pos, out var asn) && InVersion(asn)));
            if (!atLeastOk || !shape) Fail(RejectionCauses.Unimplemented, "controls condition shape not implemented (definition selector, atLeast 1 only)");
        }
    }

    /// <summary>The engine-local definition id of a {of:permanent, definition:X} selector, else null.</summary>
    public static string? ControlsDefinition(JsonElement sel)
    {
        if (sel.ValueKind != JsonValueKind.Object) return null;
        var props = sel.EnumerateObject().ToList();
        if (props.Count != 2 || !sel.TryGetProperty("of", out var of) || of.GetString() != "permanent"
            || !sel.TryGetProperty("definition", out var d) || d.ValueKind != JsonValueKind.String) return null;
        return d.GetString();
    }

    // ------------------------------------------------------------------ effects
    private void Effects(JsonElement v, string kind, JsonElement owner)
    {
        if (v.ValueKind != JsonValueKind.Array) { Fail(RejectionCauses.Structure, "effects must be an array"); return; }
        var ak = T.AbilityKinds[kind];
        int count = v.GetArrayLength();
        if (count == 0) { Fail(RejectionCauses.Structure, "effects must not be empty"); return; }
        // 0.3.42 (v0.28, §10; manifest attachThenReflexive): Thorin's attach-then-reflexive pair is checked whole by its one shape.
        if (kind == "triggered" && InVersion(DslVocabulary.Batch4Since) && V06Tables.IsAttachThenReflexiveShape(v)) return;
        string? apart = null;
        if (InVersion(ComposedEffects.Since) && IsComposed(v, kind, owner, out apart)) return; // D132 (manifest composedEffects): each judged alone
        else if (apart != null) { Fail(RejectionCauses.Unimplemented, apart); return; }
        if (InVersion(DescribedTargets.Since) && IsDescribed(v, kind, owner)) { DescribedEffect(v, kind, owner); return; } // D127 (manifest describedTargets)
        string? shapeTargets = kind == "spell" ? owner.TryGetProperty("targets", out var stw) && stw.ValueKind == JsonValueKind.String ? stw.GetString() : "none" : null;
        if (AbilityShapes.Of(kind, v, shapeTargets, _asMode) is { } whole && InVersion(whole.Since)) return; // E10 (manifest abilityShapes): judged whole
        if (kind == "triggered" && v.ValueKind == JsonValueKind.Array) // E10 (manifest triggerAddManaNot): refused, never ignored
            foreach (var ame in v.EnumerateArray())
                if (ame.ValueKind == JsonValueKind.Object && ame.TryGetProperty("node", out var amn) && amn.ValueKind == JsonValueKind.String && amn.GetString() == "addMana")
                    foreach (var no in EventReferences.TriggerAddManaNot) if (ame.TryGetProperty(no, out _)) Fail(RejectionCauses.Unimplemented, $"trigger addMana {no} not implemented");
        if (kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) && V06Tables.IsCounterThenExileShape(v)) // E9b (manifest counterThenExile): whole
        {
            if (!V06Tables.IsCounterThenExileTrigger(owner)) Fail(RejectionCauses.Unimplemented, "a counter, then an exile of a creature defending player controls, needs exactly 'whenever this attacks'");
            return;
        }
        // 0.3.46 (v0.30, D81; manifest effectLists): a spell's or triggered ability's list of effects, each a listed node.word.
        // 0.3.51 (v0.35, E6b): lengths by MINOR (lengthsSince), and a one-effect spell of a `singles` shape is a list of one.
        bool lenOk = count >= 2 && count <= DslVocabulary.EffectListMaxAt(_minor)
            || (count == 1 && InVersion(DslVocabulary.Batch6bSince) && DslVocabulary.EffectListSingles.TryGetValue(kind, out var singles)
                && v[0].ValueKind == JsonValueKind.Object && v[0].TryGetProperty("node", out var sn0) && sn0.ValueKind == JsonValueKind.String
                && v[0].TryGetProperty("target", out var st0) && ListWordOf(sn0.GetString()!, st0, kind) is { } sw0 && singles.Contains(sn0.GetString() + "." + sw0));
        lenOk |= count == 1 && _asMode && kind == "spell";
        bool isList = InVersion(DslVocabulary.Batch5bSince) && DslVocabulary.EffectListShapes.TryGetValue(kind, out var lshapes) && lenOk
            && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("node", out var xn) && xn.ValueKind == JsonValueKind.String
                && ListWordOfEffect(xn.GetString()!, x, kind) is { } xw && lshapes.Contains(xn.GetString() + "." + xw)
                && !(DslVocabulary.EffectListShapeSince(kind, xn.GetString() + "." + xw) is { } lss && !InVersion(lss))); // 0.3.48 (v0.32)
        if (_asMode && kind == "spell" && !isList) { Fail(RejectionCauses.Unimplemented, "a mode (or a gift spell) whose effects are not an implemented effect list"); return; }
        if (count > ak.MaxEffects && !isList) Fail(RejectionCauses.Constraint, $"{kind} takes at most {ak.MaxEffects} effects");
        else if (isList) { }
        else if ((ak.ImplementedEffectsMax is int emx ? count > emx : count != ak.ImplementedEffects)
                 && !(kind == "triggered" && InVersion(DslVocabulary.Batch1Since) && V06Tables.IsAttachThenGrantShape(v)) // 0.3.36 (§8.3)
                 && !(kind == "triggered" && InVersion(DslVocabulary.Batch4Since) && V06Tables.IsUntapThenExtraCombatShape(v))) // 0.3.42 (§5)
            Fail(RejectionCauses.Unimplemented, $"{kind} with {count} effects not implemented");
        // 0.3.53 (v0.36, E7a, D87): at most one chosen target in a triggered list; a search by the target's controller follows an earlier effect
        // of a list and needs a permanent target (608.2h).
        if (isList && kind == "triggered" && v.EnumerateArray().Count(x => ListWordOfEffect(x.GetProperty("node").GetString()!, x, kind) == "target") > 1)
            Fail(RejectionCauses.Unimplemented, "a triggered effect list with more than 1 chosen target not implemented");
        for (int i7 = 0; i7 < count; i7++)
            if (v[i7].ValueKind == JsonValueKind.Object && v[i7].TryGetProperty("node", out var n7) && n7.ValueKind == JsonValueKind.String && n7.GetString() == "search"
                && v[i7].TryGetProperty("library", out var l7) && l7.ValueKind == JsonValueKind.String && l7.GetString() == "targetController" && InVersion(DslVocabulary.Batch7aSince)
                && !(isList && i7 > 0 && owner.TryGetProperty("targets", out var o7) && o7.ValueKind == JsonValueKind.String && DslVocabulary.SearchControllerTargets.Contains(o7.GetString()!)))
                Fail(RejectionCauses.Unimplemented, "a search by the target's controller outside a spell's effect list after an effect on its permanent target not implemented");
        int targeted = 0; bool hasTarget = false, sawOptional = false, afterTable = false;
        var sharedSeen = new HashSet<string>(StringComparer.Ordinal);
        string? spellTargets = owner.TryGetProperty("targets", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null;
        string? costKind = null;
        if (kind == "activated" && owner.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array && cs.GetArrayLength() == 1
            && cs[0].ValueKind == JsonValueKind.Object && cs[0].TryGetProperty("cost", out var c0) && c0.ValueKind == JsonValueKind.String) costKind = c0.GetString();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "effect must be an object"); continue; }
            if (!e.TryGetProperty("node", out var nEl) || nEl.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, "effect needs a string 'node'"); continue; }
            string node = nEl.GetString()!;
            if (!T.EffectNodes.TryGetValue(node, out var en) || !InVersion(en.Since)) { Fail(RejectionCauses.Vocabulary, $"effect node '{node}' unknown"); continue; }
            if (!ak.Effects.Contains(node) || (ak.EffectsSince != null && ak.EffectsSince.TryGetValue(node, out var esn) && !InVersion(esn))) // 0.3.26: EffectsSince
            { Fail(RejectionCauses.Slot, $"effect node '{node}' not legal in a {kind}"); continue; }
            if (kind == "activated" && InVersion(DslVocabulary.Batch8bSince) && E8bLists.IsPutBack(e)) continue; // E8b (401.4; manifest putBack): judged whole
            if (kind == "activated" && node == "grantKeyword" && e.TryGetProperty("keywords", out _) && InVersion(DescribedTargets.Since)) { Fail(RejectionCauses.Unimplemented, "several keywords granted by an activated ability with another effect not implemented"); continue; } // D127
            int before = F.Count; _lastTarget = null;
            Fields(e, en.Slots, new Ctx(kind, null, e), skip: "node");
            // 0.3.29 (manifest optionalEffects): "you may" / "if you do" (the slots carry `since`; here: kinds and order).
            bool opt = e.TryGetProperty("optional", out var oEl) && oEl.ValueKind == JsonValueKind.True;
            bool iyd = e.TryGetProperty("ifYouDid", out var iEl) && iEl.ValueKind == JsonValueKind.True;
            bool iydn = e.TryGetProperty("ifYouDidNot", out var inEl) && inEl.ValueKind == JsonValueKind.True;
            bool FlagOk(string f) => V06Tables.OptionalKinds.GetValueOrDefault(f, Array.Empty<string>()).Contains(kind)
                || (InVersion(DslVocabulary.Batch5bSince) && V06Tables.OptionalKindsBatch5b[f].Contains(kind) && (kind != "spell" || isList)); // 0.3.46
            if (opt && !FlagOk("optional")) Fail(RejectionCauses.Unimplemented, $"an optional effect not implemented in a {kind}");
            if (iyd && !sawOptional) Fail(RejectionCauses.Constraint, $"constraint {V06Tables.IfYouDidConstraint}: 'ifYouDid' needs an earlier 'optional' effect");
            else if (iyd && !FlagOk("ifYouDid")) Fail(RejectionCauses.Unimplemented, $"an 'ifYouDid' effect not implemented in a {kind}");
            if (iydn && !sawOptional) Fail(RejectionCauses.Constraint, $"constraint {V06Tables.IfYouDidConstraint}: 'ifYouDidNot' needs an earlier 'optional' effect");
            else if (iydn && iyd) Fail(RejectionCauses.Constraint, "an effect is not both 'ifYouDid' and 'ifYouDidNot'");
            else if (iydn && !FlagOk("ifYouDidNot")) Fail(RejectionCauses.Unimplemented, $"an 'ifYouDidNot' effect not implemented in a {kind}");
            if (opt) sawOptional = true;
            // 0.3.37 (v0.26): a counter kind implemented only in some ability kinds (hone: triggered; manifest counterKindsImplemented),
            // and a damage `source` other than the ability's (triggered only): legal Magic, not implemented elsewhere.
            if (node == "addCounters" && e.TryGetProperty("kind", out var ckEl) && ckEl.ValueKind == JsonValueKind.String
                && V06Tables.CounterKindKinds.TryGetValue(ckEl.GetString()!, out var ckk) && !ckk.Contains(kind))
            { Fail(RejectionCauses.Unimplemented, $"addCounters kind '{ckEl.GetString()}' not implemented in a {kind}"); continue; }
            if (node == "addCounters" && e.TryGetProperty("kind", out var nkEl) && nkEl.ValueKind == JsonValueKind.String && InVersion(DslVocabulary.Batch7bSince)
                && NamedCounters.IsNamed(nkEl.GetString()) && !V06Tables.NamedCounterKinds.Contains(kind)) // batch 7b
            { Fail(RejectionCauses.Unimplemented, $"addCounters kind '{nkEl.GetString()}' not implemented in a {kind}"); continue; }
            if (V06Tables.EffectSlotKinds.TryGetValue(node, out var esk) && esk.FirstOrDefault(x => e.TryGetProperty(x.Key, out _) && !x.Value.Contains(kind)) is { Key: not null } bsk)
            { Fail(RejectionCauses.Unimplemented, $"{node} '{bsk.Key}' not implemented in a {kind}"); continue; }
            // E8b (manifest resolutionChoice): protection and its `from` go together, in an effect list only (the colour is chosen before it).
            if (node == "grantKeyword" && F.Count == before && InVersion(DslVocabulary.Batch8bSince))
            {
                bool prot = e.TryGetProperty("keyword", out var pk) && pk.ValueKind == JsonValueKind.String && pk.GetString() == "protection";
                if (prot != e.TryGetProperty("from", out _)) { Fail(RejectionCauses.Slot, "protection and 'from' go together"); continue; }
                if (prot && e.TryGetProperty("keywords", out _)) { Fail(RejectionCauses.Unimplemented, "protection together with 'keywords' not implemented"); continue; }
                if (prot && !isList) { Fail(RejectionCauses.Unimplemented, $"an effect granting protection outside an effect list not implemented"); continue; }
            }
            if (node == CastFree.Node && F.Count == before && CastFree.Refused(e) is string cfw) { Fail(RejectionCauses.Unimplemented, cfw); continue; } // D100 (manifest castFree)
            if (node == "pay" && F.Count == before && E8bLists.PayOf(e, out string? pwhy) == null) { Fail(RejectionCauses.Unimplemented, pwhy!); continue; } // E8b (manifest resolutionPayment)
            if (node == "reflexive" && isList && F.Count == before && InVersion(DslVocabulary.Batch8bSince) && (E8bLists.WhenPaidOf(e, out string? rwhy) == null || AttachCreated.Is(e) && !InVersion(AttachCreated.Since))) { Fail(RejectionCauses.Unimplemented, rwhy ?? AttachCreated.Refused); continue; } // E8b (manifest whenPaid)
            if (node == PlayFromExile.DelayedNode && F.Count == before && PlayFromExile.DelayedOf(e, out string? dlwhy) == null) { Fail(RejectionCauses.Unimplemented, dlwhy!); continue; } // D99 (manifest delayedAfterExile)
            if (node == "lookTop" && F.Count == before && E8bLists.LookTopOf(e, out string? lwhy) == null) { Fail(RejectionCauses.Unimplemented, lwhy!); continue; } // E8b (manifest lookTop)
            // 0.3.49 (v0.33, D84): zone returns (manifest zoneReturns), judged whole.
            if (node == "moveZone" && F.Count == before && InVersion(DslVocabulary.Batch6a3Since) && ZoneReturnShape(e, kind, isList, owner, v) is bool zr)
            {
                if (zr && e.TryGetProperty("target", out var zt) && ZoneReturnTargetKind(zt, kind, e) is "graveyardCard" or "exileUntil" or "word" && ListWord(zt) is not "movedByPreviousEffect")
                { hasTarget = true; if (ak.MaxTargetedEffects is int zmt && ++targeted > zmt) Fail(RejectionCauses.Unimplemented, $"{kind} with more than {zmt} targeted effect not implemented"); }
                continue;
            }
            // a later slot (under / until / delayUntil) outside a zone return is not implemented
            if (node == "moveZone" && F.Count == before && (e.TryGetProperty("under", out _) || e.TryGetProperty("until", out _) || e.TryGetProperty("delayUntil", out _)))
            { Fail(RejectionCauses.Unimplemented, "moveZone 'under' / 'until' / 'delayUntil' outside a zone-return shape not implemented"); continue; }
            if (!isList && !ak.EffectsImplemented.Contains(node) // 0.3.48: a list effect is implemented by its listed shape (v06.effectLists)
                || !isList && (ak.EffectsImplementedSince != null && ak.EffectsImplementedSince.TryGetValue(node, out var eis) && !InVersion(eis))) // 0.3.27
            { Fail(RejectionCauses.Unimplemented, $"effect node '{node}' not implemented in a {kind}"); continue; }
            // 0.3.28 (manifest triggerTarget.implements): implemented in a triggered ability only with a chosen target in that slot.
            // 0.3.35: or as the other slot of `triggerTarget.implementsAlso` (`to`, with attachment {self: true}).
            if (kind == "triggered" && V06Tables.TriggerTargetSlotOk(node, e, InVersion(DslVocabulary.Batch7aSince)) == false)
            { Fail(RejectionCauses.Unimplemented, $"effect node '{node}' not implemented in a {kind} without a chosen target as its {V06Tables.TriggerTargetImplements.GetValueOrDefault(node, "target")}"); continue; }
            // 0.3.48 (v0.32, D83): a triggered moveZone of a chosen permanent (manifest chosenObjects) goes to its owner's hand only.
            if (node == "moveZone" && kind == "triggered" && F.Count == before && e.TryGetProperty("target", out var cmt) && V06Tables.IsChosenShape(cmt)
                && !(e.TryGetProperty("destination", out var cmd) && cmd.ValueKind == JsonValueKind.String && cmd.GetString() == "hand"))
            { Fail(RejectionCauses.Unimplemented, "moveZone of a chosen permanent: only destination 'hand' is implemented"); continue; }
            if (F.Count == before) EffectIf(e, kind, isList, spellTargets, v); // 0.3.51 (v0.35, E6b; manifest effectIf)
            if (F.Count == before && afterTable && (iyd || iydn))
                Fail(RejectionCauses.Constraint, "'ifYouDid' / 'ifYouDidNot' on the effect after a results table (its previous effect is ambiguous)"); // 0.3.51 (D86)
            afterTable = node == "rollDice" && e.TryGetProperty("results", out _);
            if (kind == "triggered" && (isList || V06Tables.TriggerSingleTargetNodes.Contains(node)) && ListWordOfEffect(node, e, kind) == "target") { hasTarget = true; if (isList) _lastTarget = null; } // 0.3.53: judged by its list shape
            if (F.Count != before || _lastTarget == null) continue;
            string w = _lastTarget;
            // 0.3.51 (v0.35; manifest effectLists.sameTargetSince): list effects naming the spell's `targets` word share its one target.
            bool sharesTarget = isList && kind == "spell" && InVersion(DslVocabulary.EffectListSameTargetSince) && w == spellTargets && !sharedSeen.Add(w);
            if (w.StartsWith("target", StringComparison.Ordinal) && !sharesTarget && ak.MaxTargetedEffects is int mt && ++targeted > mt)
                Fail(RejectionCauses.Unimplemented, $"{kind} with more than {mt} targeted effect not implemented");
            bool shapeOk = isList ? ListShapeOk(node, w, spellTargets) : kind switch
            {
                "spell" => DslVocabulary.SpellTripleSet.Contains((node, w, spellTargets ?? "none")),
                "triggered" => T.TriggerShapes.TryGetValue(node, out var ws) && ws.Contains(w)
                    && !(DslVocabulary.TriggerShapesSince.TryGetValue(node + "." + w, out var tss) && !InVersion(tss)), // 0.3.30: damage.self from v0.23
                "activated" => T.ActivatedTargets.TryGetValue(node, out var aws) && aws.Contains(w), // 0.3.2: addMana too
                _ => true,
            };
            if (!shapeOk && node == "scry" && w != "you") Fail(RejectionCauses.Unimplemented, "scry by a player other than you, or by several players at once (701.22c), not implemented"); // 0.3.50
            else if (!shapeOk) Fail(RejectionCauses.Constraint, $"effect '{node}' with target '{w}' is not an implemented shape");
            if (w.StartsWith("target", StringComparison.Ordinal)) hasTarget = true;
        }
        ComputedAmounts(kind, v, hasTarget || (spellTargets != null && spellTargets != "none"));
        DiceResultAmounts(v, null); // 0.3.51 (v0.35, E6b)
        if (InVersion(DslVocabulary.Batch8bSince) && E8bLists.PaysTwice(v)) Fail(RejectionCauses.Unimplemented, "more than one payment in an effect list not implemented"); // E8b
        if (InVersion(AttachCreated.Since) && AttachCreated.Misplaced(v)) Fail(RejectionCauses.Unimplemented, AttachCreated.Refused); // D105 (manifest whenCreated)
        if (CastFree.Twice(v)) Fail(RejectionCauses.Unimplemented, CastFree.TwiceRefused); // D100
        if (PlayFromExile.Unlinked(v)) Fail(RejectionCauses.Unimplemented, "a delayed ability without an exileTop before it not implemented"); // D99
        if (InVersion(DslVocabulary.Batch8bSince) && E8bLists.UnboundChosen(v, kind) is string ub) Fail(RejectionCauses.Unimplemented, ub); // E8b
    }

    /// <summary>D127: the table has a row for this one effect, and no older shape takes it. An effect an older shape takes keeps it, so that cards and logs stay as they were (I13). The checker
    /// and the reducer both ask here, with the same words (v0.50's), so a later MINOR that widens an older shape can't move a card from one to the other.</summary>
    private bool IsDescribed(JsonElement effects, string kind, JsonElement owner)
    {
        if (_older || _asMode && !(InModes && ModesShape.EffectKinds.Contains(kind)) || DescribedTargets.Of(kind, effects, owner) == null && !(Grouped && DescribedGroups.Of(kind, effects, owner) != null)) return false;
        var older = Older();
        older.Effects(effects, kind, owner);
        return older.F.Count > 0;
    }
    /// <summary>D132: two or three effects no older rule takes together, each taken alone in this place, about one target. Older rules and each effect alone are judged with v0.50's words.</summary>
    private bool IsComposed(JsonElement effects, string kind, JsonElement owner, out string? apart)
    {
        apart = null;
        if (_older || _asMode && !(InModes && ModesShape.EffectKinds.Contains(kind))) return false;
        if (_asMode && effects.GetArrayLength() == 1 && IsDescribed(effects, kind, owner)) return false; // D127's or D133's own
        bool takes = ComposedEffects.Takes(kind, effects, owner, _asMode ? ComposedEffects.MinInMode : ComposedEffects.MinEffects, Grouped, InModes, out apart);
        if (!takes && apart == null) return false;
        var older = Older();
        older.Effects(effects, kind, owner);
        if (older.F.Count == 0 || !effects.EnumerateArray().All(e => TakenAlone(e, kind, owner))) { apart = null; return false; }
        return takes;
    }
    private bool TakenAlone(JsonElement e, string kind, JsonElement owner)
    {
        string node = e.GetProperty("node").GetString()!;
        var one = new V06Checker(this) { _older = false, _groups = Grouped };
        if (Grouped) one._minor = DslVocabulary.MinorOf(DescribedGroups.Since); // D133: with the words of v0.52, so that a later MINOR can't move a card either
        if (ComposedEffects.OnlyInList.TryGetValue(kind, out var only) && only.Contains(node)) one.Fields(e, T.EffectNodes[node].Slots, new Ctx(kind, null, e), skip: "node");
        else { var alone = ComposedEffects.Alone(e, kind, owner); one.Effects(alone.GetProperty("effects"), kind, alone); }
        return one.F.Count == 0;
    }
    private void DescribedEffect(JsonElement v, string kind, JsonElement owner)
    {
        var e = v[0]; string node = e.GetProperty("node").GetString()!;
        _described = true;
        Fields(e, T.EffectNodes[node].Slots, new Ctx(kind, null, e), skip: "node");
        _described = false;
        if (DescribedGroups.Of(kind, v, owner) != null) // D133: nothing is chosen
        {
            ComputedAmounts(kind, v, false);
            if (kind == "spell" && owner.TryGetProperty("targets", out var none) && !(none.ValueKind == JsonValueKind.String && none.GetString() == "none")) Fail(RejectionCauses.Constraint, "a spell about a group takes no 'targets'");
            return;
        }
        bool self = e.GetProperty("target").TryGetProperty("self", out _);
        ComputedAmounts(kind, v, !self);
        if (kind == "spell" && !DescribedTargets.WordFits(owner.TryGetProperty("targets", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null, e.GetProperty("target")))
            Fail(RejectionCauses.Constraint, "spell 'targets' says something its effect's target doesn't");
    }

    /// <summary>0.3.46 (v0.30, D81): a list effect's shape; a spell's targeted effect uses its `targets`, and "its controller"
    /// (gainLife.targetController) needs a creature target (INT-48).</summary>
    private string? ListWord(JsonElement t) => t.ValueKind == JsonValueKind.String ? t.GetString()
        : t.ValueKind == JsonValueKind.Object && _wordByCanon.TryGetValue("target", out var m) && m.TryGetValue(Canon(StripQuantity(t)), out var w)
            && !(DslVocabulary.TargetWordsSince.TryGetValue(w, out var ws) && !InVersion(ws)) ? w : null;
    /// <summary>0.3.51 (v0.35, E6b; manifest spellGroups): a spell's group of a group node is the list word "group".</summary>
    /// <summary>0.3.53 (v0.36, E7a): the list word of a whole effect: "target" for a triggered effect on the ability's chosen target,
    /// "targetController" for a search by that player, else its target's word; null = no list shape.</summary>
    private string? ListWordOfEffect(string node, JsonElement e, string kind)
    {
        if (node is "choose" or "lookTop" or "pay" or "reflexive" && InVersion(DslVocabulary.Batch8bSince)) return "you"; // E8b
        if (node == PlayFromExile.DelayedNode) return "you"; // D99
        if (InVersion(DslVocabulary.Batch7aSince))
        {
            if (kind == "spell" && node == "search") return e.TryGetProperty("library", out var lb) && lb.ValueKind == JsonValueKind.String ? lb.GetString() : null;
            if (kind == "triggered" && V06Tables.TriggerListTargetNodes.Contains(node) && e.TryGetProperty("target", out var ct) && V06Tables.TriggerTargetSpecOf(ct) != null)
                return V06Tables.ListTargetEffectOk(e) ? "target" : null;
        }
        return e.TryGetProperty("target", out var t) ? ListWordOf(node, t, kind) : null;
    }
    private string? ListWordOf(string node, JsonElement t, string kind)
        => kind == "spell" && InVersion(DslVocabulary.Batch6bSince) && DslVocabulary.SpellGroupNodes.Contains(node) && V06Tables.IsSpellGroupShape(t) ? "group"
         : kind == "triggered" && node == "destroy" && InVersion(DslVocabulary.Batch9bSince) && V06Tables.IsDestroyGroupShape(t) ? "group" : ListWord(t); // E9b

    /// <summary>0.3.51 (v0.35, E6b; 608.2c; manifest effectIf): an effect's `if`, in a spell's or triggered ability's effect list only:
    /// `is` takes `of` and `selector`, `compare` takes `left`, `op` and `right`; `of: target` needs the spell's target.</summary>
    private void EffectIf(JsonElement e, string kind, bool isList, string? spellTargets, JsonElement list)
    {
        if (!e.TryGetProperty("if", out var c) || c.ValueKind != JsonValueKind.Object) return;
        if (!(kind is "spell" or "triggered") || !isList) { Fail(RejectionCauses.Unimplemented, $"an effect's 'if' outside a spell's or triggered ability's effect list not implemented"); return; }
        string? cond = c.TryGetProperty("condition", out var ce) && ce.ValueKind == JsonValueKind.String ? ce.GetString() : null;
        string[] req = cond == "is" ? new[] { "of", "selector" } : new[] { "left", "op", "right" };
        string[] forb = cond == "is" ? new[] { "left", "op", "right" } : new[] { "of", "selector" };
        if (req.Any(f => !c.TryGetProperty(f, out _)) || forb.Any(f => c.TryGetProperty(f, out _)))
        { Fail(RejectionCauses.Structure, $"'if' condition '{cond}' takes exactly {string.Join(", ", req)}"); return; }
        if (cond == "is" && kind != "spell" || cond == "is" && (spellTargets == null || spellTargets == "none"))
            Fail(RejectionCauses.Constraint, "'if' condition 'is' of 'target' needs a spell with targets");
    }

    /// <summary>0.3.51 (v0.35, E6b, D86; 706.3a-b; manifest diceResults): a rollDice `results` table.</summary>
    private void DiceResults(JsonElement v, Ctx ctx)
    {
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0) { Fail(RejectionCauses.Structure, "'results' must be a non-empty array of rows"); return; }
        string kind = ctx.Kind ?? "";
        if (kind is not ("spell" or "triggered")) { Fail(RejectionCauses.Unimplemented, $"a results table in a {kind} not implemented"); return; }
        var owner = ctx.Owner!.Value;
        int sides = owner.TryGetProperty("sides", out var sd) && sd.TryGetInt32(out int sv) ? sv : 0;
        if (owner.TryGetProperty("count", out var cn) && cn.TryGetInt32(out int cv) && cv != 1) { Fail(RejectionCauses.Unimplemented, "a results table for more than one die not implemented"); return; }
        var rowSpec = T.EffectNodes["rollDice"].Slots["results"].Fields!;
        var ranges = new List<(int Min, int Max)>();
        var ak = T.AbilityKinds[kind];
        foreach (var row in v.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) { Fail(RejectionCauses.Structure, "a results row must be an object"); return; }
            foreach (var p in row.EnumerateObject()) if (!rowSpec.ContainsKey(p.Name)) { Fail(RejectionCauses.Structure, $"unknown field '{p.Name}'"); return; }
            if (!row.TryGetProperty("min", out var mn) || !mn.TryGetInt32(out int min) || !row.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array)
            { Fail(RejectionCauses.Structure, "a results row needs an integer 'min' and an 'effects' array"); return; }
            int? max = row.TryGetProperty("max", out var mx) ? (mx.TryGetInt32(out int mxv) ? mxv : -1) : null;
            if (min < 1 || max is < 1) { Fail(RejectionCauses.Parameter, "a results row's 'min' and 'max' must be >= 1"); return; }
            if (max is int m0 && m0 < min) { Fail(RejectionCauses.Constraint, "a results row's 'max' is below its 'min'"); return; }
            if (min > sides || max > sides) { Fail(RejectionCauses.Constraint, $"a results row beyond the die's {sides} sides (a dead row: modifiers are not built, 706.2b)"); return; }
            int hi = max ?? int.MaxValue;
            if (ranges.Any(r => min <= r.Max && r.Min <= hi)) { Fail(RejectionCauses.Constraint, "results rows overlap"); return; }
            ranges.Add((min, hi));
            int n = ef.GetArrayLength();
            if (n == 0 || n > DslVocabulary.EffectListLengthsSince.Keys.Max()) { Fail(RejectionCauses.Unimplemented, $"a results row with {n} effects not implemented"); return; }
            foreach (var e in ef.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("node", out var nEl) || nEl.ValueKind != JsonValueKind.String) { Fail(RejectionCauses.Structure, "effect needs a string 'node'"); return; }
                string node = nEl.GetString()!;
                if (!T.EffectNodes.TryGetValue(node, out var en) || !InVersion(en.Since)) { Fail(RejectionCauses.Vocabulary, $"effect node '{node}' unknown"); return; }
                if (!ak.Effects.Contains(node)) { Fail(RejectionCauses.Slot, $"effect node '{node}' not legal in a {kind}"); return; }
                int before = F.Count;
                Fields(e, en.Slots, new Ctx(kind, null, e), skip: "node");
                if (F.Count != before) return;
                if (node == "rollDice") { Fail(RejectionCauses.Unimplemented, "a roll inside a results row (roll again, 706.3c) not implemented"); return; }
                if (e.TryGetProperty("ifYouDid", out _) || e.TryGetProperty("ifYouDidNot", out _) || e.TryGetProperty("if", out _))
                { Fail(RejectionCauses.Unimplemented, "a results row effect with 'ifYouDid', 'ifYouDidNot' or 'if' not implemented"); return; }
                string? w = e.TryGetProperty("target", out var t) ? ListWordOf(node, t, kind) : null;
                if (w == null || w.StartsWith("target", StringComparison.Ordinal) || !DslVocabulary.EffectListShapes[kind].Contains(node + "." + w)
                    || (DslVocabulary.EffectListShapeSince(kind, node + "." + w) is { } lss && !InVersion(lss)))
                { Fail(RejectionCauses.Unimplemented, $"a results row effect '{node}' with target '{w}' not implemented (untargeted effect-list shapes only)"); return; }
            }
            ComputedAmounts(kind, ef, false);
            DiceResultAmounts(ef, owner);
        }
    }

    /// <summary>0.3.51 (v0.35, E6b; 706.2, 608.2h): amount kind diceResult needs a roll of one die before it: an earlier rollDice in the same
    /// effects (count 1), or the roll whose results row holds it (`row`).</summary>
    private void DiceResultAmounts(JsonElement effects, JsonElement? row)
    {
        if (!InVersion(DslVocabulary.Batch6bSince)) return;
        // E9b (608.2h; manifest destroyGroup.amount): "for each permanent destroyed this way" needs a mass destroy earlier in the same list
        bool destroyed = false;
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            if (!destroyed && e.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("kind", out var dk) && dk.ValueKind == JsonValueKind.String && dk.GetString() == "destroyedThisWay"))
                Fail(RejectionCauses.Constraint, "amount kind 'destroyedThisWay' needs a 'destroy' of a group earlier in the same ability");
            if (e.TryGetProperty("node", out var dn) && dn.ValueKind == JsonValueKind.String && dn.GetString() == "destroy" && e.TryGetProperty("target", out var dt) && V06Tables.IsDestroyGroupShape(dt)) destroyed = true;
        }
        bool rolled = row != null;
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            bool uses = e.EnumerateObject().Any(p => IsDiceResult(p.Value))
                || (e.TryGetProperty("if", out var c) && c.ValueKind == JsonValueKind.Object && c.EnumerateObject().Any(p => IsDiceResult(p.Value)));
            if (uses && !rolled) Fail(RejectionCauses.Constraint, "amount kind 'diceResult' needs a roll of one die earlier in the same ability");
            if (e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "rollDice")
                rolled = !(e.TryGetProperty("count", out var cn) && cn.TryGetInt32(out int cv) && cv != 1);
        }
    }
    private static bool IsDiceResult(JsonElement v) => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "diceResult";

    /// <summary>0.3.49 (v0.33): "any number of target ..." (quantity {kind: upTo}, no n) names the same word (manifest zoneReturns.targetQuantity).</summary>
    private JsonElement StripQuantity(JsonElement t)
    {
        if (!InVersion(DslVocabulary.Batch6a3Since) || !t.TryGetProperty("quantity", out var q) || !IsAnyNumber(q)) return t;
        var o = new System.Text.Json.Nodes.JsonObject();
        foreach (var p in t.EnumerateObject()) if (p.Name != "quantity") o[p.Name] = System.Text.Json.Nodes.JsonNode.Parse(p.Value.GetRawText());
        return JsonDocument.Parse(o.ToJsonString()).RootElement.Clone();
    }
    private static bool IsAnyNumber(JsonElement q) => q.ValueKind == JsonValueKind.Object && q.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String
        && k.GetString() == "upTo" && !q.TryGetProperty("n", out _) && q.EnumerateObject().Count() == 1;

    /// <summary>0.3.49 (v0.33, D84): which zone-return target this is, or null: a graveyard card, {self: true}, Banishing Light's chosen
    /// target, or a word (targetCreatureYouControl, with or without "any number"; movedByPreviousEffect).</summary>
    private string? ZoneReturnTargetKind(JsonElement t, string kind, JsonElement effect)
    {
        if (t.ValueKind != JsonValueKind.Object) return null;
        if (V06Tables.IsGraveyardCardTargetShapeV33(t)) return "graveyardCard";
        if (kind == "activated" && Canon(t) == "{\"self\":true}") return "self";
        if (kind == "triggered" && InVersion(DslVocabulary.Batch8aSince) && V06Tables.IsTriggerObjectRef(t)) return "diedCard"; // E8a row 4
        if (kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) && V06Tables.IsDiedCardOfSubtype(t)) return "diedCard"; // E9b row 10
        if (kind == "triggered" && InVersion(DslVocabulary.Batch9bSince) && V06Tables.IsExileHostTarget(t)) return "exileHost"; // E9b row 11
        if (kind == "spell" && ListWord(t) is "targetCreatureYouControl" or "movedByPreviousEffect") return "word";
        if (kind == "triggered" && effect.TryGetProperty("until", out _) && V06Tables.IsExileUntilTargetShape(t)
            && (!t.TryGetProperty("anyTypes", out _) || InVersion(AuraRules.Since))) return "exileUntil";
        return null;
    }

    /// <summary>0.3.49 (v0.33, D84; manifest zoneReturns): a moveZone that is one of the zone-return shapes: true (implemented), false
    /// (a zone-return shape with a fault, already failed), null (not one: the general path judges it).</summary>
    private bool? ZoneReturnShape(JsonElement e, string kind, bool isList, JsonElement owner, JsonElement list)
    {
        if (!e.TryGetProperty("target", out var t) || ZoneReturnTargetKind(t, kind, e) is not string tk) return null;
        string? S(string f) => e.TryGetProperty(f, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
        string? dest = S("destination"), under = S("under"), until = S("until"), delay = S("delayUntil");
        bool flags = e.TryGetProperty("optional", out _) || e.TryGetProperty("ifYouDid", out _) || e.TryGetProperty("ifYouDidNot", out _);
        bool Bad(string why) { Fail(RejectionCauses.Unimplemented, why); return false; }
        string w = tk == "word" ? ListWord(t)! : tk;
        switch (w)
        {
            case "graveyardCard":
                if (!V06Tables.GraveyardCardMoveNodes["moveZone"].TryGetValue(kind, out var gd) || dest == null || !gd.Contains(dest))
                    return Bad($"moveZone of a graveyard card to '{dest}' not implemented in a {kind}");
                if (until != null || delay != null || under != null || flags) return Bad("moveZone of a graveyard card takes no under/until/delayUntil/flags");
                if (kind == "activated" && owner.TryGetProperty("zone", out var gz) && gz.GetString() == "graveyard") return Bad("a graveyard card target from a graveyard ability not implemented");
                return true;
            case "self":
                if (!(owner.TryGetProperty("zone", out var sz) && sz.GetString() == "graveyard") || dest != "hand")
                    return Bad("moveZone of {self: true} is implemented only from a graveyard ability (zone graveyard) to its owner's hand");
                if (until != null || delay != null || under != null || flags) return Bad("moveZone of this card from your graveyard takes no under/until/delayUntil/flags");
                return true;
            case "diedCard":
                return !isList && owner.TryGetProperty("trigger", out var dtr) && dtr.ValueKind == JsonValueKind.Object && V06Tables.DiedCardReturnOk(dtr, e) ? true
                    : Bad("moveZone of the trigger object: only the card of another permanent that died, to its owner's hand, is implemented");
            case "exileHost":
                return !isList && owner.TryGetProperty("trigger", out var htr) && V06Tables.ExileHostOk(htr, e) ? true
                    : Bad("moveZone of the equipped creature: only an exile when this is put into a graveyard from the battlefield is implemented");
            case "exileUntil":
                if (kind != "triggered" || dest != "exile" || until != "sourceLeaves") return Bad("moveZone of a chosen permanent: only a triggered exile 'until' sourceLeaves is implemented");
                if (delay != null || under != null || flags) return Bad("exile until ~ leaves takes no under/delayUntil/flags");
                return true;
            case "targetCreatureYouControl":
            case "movedByPreviousEffect":
                {
                    if (kind != "spell" || !isList || list.GetArrayLength() < 2) return Bad($"moveZone '{w}' outside a spell's effect list not implemented"); // a mode's list may be one effect long
                    string? targets = owner.TryGetProperty("targets", out var tg) && tg.ValueKind == JsonValueKind.String ? tg.GetString() : null;
                    var first = list[0]; var second = list[1];
                    bool firstOk = first.TryGetProperty("node", out var fn) && fn.GetString() == "moveZone" && first.TryGetProperty("target", out var ft) && ListWord(ft) == "targetCreatureYouControl"
                        && first.TryGetProperty("destination", out var fd) && fd.GetString() == "exile";
                    bool secondOk = second.TryGetProperty("node", out var sn) && sn.GetString() == "moveZone" && second.TryGetProperty("target", out var st2) && ListWord(st2) == "movedByPreviousEffect";
                    if (!firstOk || !secondOk || targets != "targetCreatureYouControl") return Bad("a blink is a spell list: moveZone exile of targetCreatureYouControl (targets of that word), then moveZone of movedByPreviousEffect");
                    if (flags) return Bad("a blink's effects take no optional flags");
                    if (w == "targetCreatureYouControl")
                    {
                        if (under != null || until != null || delay != null) return Bad("the blink's exile takes no under/until/delayUntil");
                        if (t.TryGetProperty("quantity", out var q) && !IsAnyNumber(q)) return Bad("a spell target quantity other than {kind: upTo} (any number) not implemented");
                        return true;
                    }
                    if (dest != "battlefield" || under == null || until != null) return Bad("the blink's return needs destination battlefield and 'under'");
                    return true;
                }
        }
        return null;
    }
    private static bool ListShapeOk(string node, string w, string? spellTargets)
        => DslVocabulary.EffectListSpellTargets.TryGetValue(node + "." + w, out var need) ? spellTargets == need : !w.StartsWith("target", StringComparison.Ordinal);

    // ------------------------------------------------------------------ constraint grammar
    private void Constraints(string scope, JsonElement obj)
    {
        foreach (var c in T.Constraints)
        {
            if (c.Scope != scope) continue;
            if (c.ExceptSince != null && InVersion(c.ExceptSince) && c.Except!.All(m => Holds(m, obj))) continue; // 0.3.42 (§6)
            bool allIf = c.If.All(m => Holds(m, obj));
            bool violated = c.Kind == "forbids" ? allIf : allIf && !c.Then.All(m => Holds(m, obj));
            if (violated) Fail(RejectionCauses.Constraint, $"constraint {c.Id}");
        }
    }

    public static bool Holds(Match m, JsonElement root)
    {
        var vals = Resolve(root, m.Path);
        switch (m.Op)
        {
            case "present": return vals.Count > 0;
            case "absent": return vals.Count == 0;
            case "eq": return vals.Any(v => JsonEq(v, m.Value!.Value));
            case "ne": return vals.Any(v => !JsonEq(v, m.Value!.Value));
            case "in": return vals.Any(v => m.Value!.Value.EnumerateArray().Any(x => JsonEq(v, x)));
            default: throw new InvalidOperationException($"constraint op '{m.Op}' unknown");
        }
    }

    private static bool JsonEq(JsonElement a, JsonElement b)
        => a.ValueKind == b.ValueKind && (a.ValueKind is JsonValueKind.True or JsonValueKind.False || Canon(a) == Canon(b)); // F5: decoded

    public static List<JsonElement> Resolve(JsonElement root, string path)
    {
        var cur = new List<JsonElement> { root };
        foreach (var seg in path.Split('.'))
        {
            string name = seg; string? idx = null;
            int br = seg.IndexOf('[');
            if (br >= 0) { name = seg[..br]; idx = seg[(br + 1)..^1]; }
            var next = new List<JsonElement>();
            foreach (var e in cur)
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var child) || child.ValueKind == JsonValueKind.Null) continue;
                if (idx == null) next.Add(child);
                else if (child.ValueKind == JsonValueKind.Array)
                {
                    if (idx == "*") next.AddRange(child.EnumerateArray());
                    else if (int.TryParse(idx, out int i) && i < child.GetArrayLength()) next.Add(child[i]);
                }
            }
            cur = next;
        }
        return cur;
    }

    // ------------------------------------------------------------------ reducer: v0.6 -> pre-0.6 JSON
    /// <summary>Rewrites a card the checker accepted into the pre-0.6 shape: selectors become target words (the shorthand
    /// table inverted), fixed amounts become integers, trigger.source becomes scope, v0.6 conditions become the v0.5
    /// permanent/commander form, static.affected becomes target. Everything else is copied.</summary>
    private static void ReduceTriggered(JsonObject a, V06Checker chk)
    {
        if (a["trigger"] is JsonObject tr && tr["source"] is JsonNode src)
        {
            // E1: a watcher source has no word; the reduced card carries it whole (scope "watcher").
            using var sd = JsonDocument.Parse(src.ToJsonString());
            // 0.3.42 (v0.28, §1.6): amountAtLeast's "a source you control" ({controller: you, of: any}) is a source, not the player word.
            if (tr["amountAtLeast"] == null && chk.TryWord("triggerSource", sd.RootElement) is string sw) tr["scope"] = sw;
            else { tr["scope"] = "watcher"; tr["watcherSource"] = src.DeepClone(); }
            tr.Remove("source");
        }
        if (a["interveningIf"] is JsonObject ii)
        {
            // 0.3.37 (v0.26, §6): `is`, controls with any selector, and atLeast > 1 ride whole (`interveningIfV06`); the engine reads
            // them when the trigger would be queued, placed and resolved (603.4).
            string? ic = (string?)ii["condition"];
            bool whole = ic == "is" || ic == "firstCombatPhase" || ic == Monarch.NoMonarch || ic == Prepared.Condition || (ic == "controls" && ii["atLeast"] is JsonNode al && (int)al != 1);
            if (ic == "controls" && !whole && ii["selector"] is JsonNode isel) { using var id = JsonDocument.Parse(isel.ToJsonString()); whole = ControlsDefinition(id.RootElement) == null; }
            if (whole) { a["interveningIfV06"] = ii.ToJsonString(); a.Remove("interveningIf"); }
            else a["interveningIf"] = ReduceCondition(ii);
        }
        // 0.3.42 (v0.28, §10): Thorin's attach-then-reflexive rides whole; the loader reads its selectors as chosen-target specs.
        if (a["effects"] is JsonArray tef) { using var td = JsonDocument.Parse(tef.ToJsonString()); if (V06Tables.IsAttachThenReflexiveShape(td.RootElement) || V06Tables.IsCounterThenExileShape(td.RootElement) || AbilityShapes.Of("triggered", td.RootElement) != null) return; }
        chk.ReduceEffects(a, triggered: true);
    }

    public static JsonObject Reduce(JsonElement card, V06Tables? tables = null, bool asMode = false, int minor = 0)
    {
        var t = tables ?? V06Tables.Default;
        var chk = new V06Checker(t) { _asMode = asMode, _marks = minor >= DslVocabulary.MinorOf(DescribedTargets.Since), _composes = minor >= DslVocabulary.MinorOf(ComposedEffects.Since), _groups = minor >= DslVocabulary.MinorOf(DescribedGroups.Since), _inModes = minor >= DslVocabulary.MinorOf(ModesShape.EffectsSince) };
        var o = JsonNode.Parse(card.GetRawText())!.AsObject();
        if (o["abilities"] is JsonArray abs0)
        {
            // 0.3.36 (v0.25): protection and landwalk abilities are keywords with a parameter: they become canonical card keywords
            // (Keywords.*Prefix), and a grantKeyword with a parameter becomes one static per canonical keyword (layer 6 unchanged).
            var outList = new JsonArray();
            foreach (var an in abs0.ToList())
            {
                abs0.Remove(an);
                if (an is JsonObject ka && (string?)ka["kind"] == "keyword" && DslVocabulary.ParamKeywords.Contains((string?)ka["keyword"]))
                {
                    if (o["keywords"] is not JsonArray kws) o["keywords"] = kws = new JsonArray();
                    foreach (var ck in CanonicalKeywords(ka)) kws.Add(ck);
                    continue;
                }
                if (an is JsonObject sa && (string?)sa["kind"] == "static" && (string?)sa["static"] == "grantKeyword" && (sa["from"] != null || sa["walk"] != null || sa["cost"] != null))
                {
                    foreach (var ck in CanonicalKeywords(sa))
                    {
                        var copy = sa.DeepClone().AsObject();
                        copy.Remove("from"); copy.Remove("walk"); copy.Remove("cost"); copy["keyword"] = ck;
                        outList.Add(copy);
                    }
                    continue;
                }
                if (an is JsonObject en && AuraRules.IsEnchant(en)) { o[AuraRules.CardKey] = en["selector"]!.ToJsonString(); continue; } // D98 (702.5a)
                outList.Add(an);
            }
            o["abilities"] = outList;
        }
        if (o["abilities"] is JsonArray abs)
            foreach (var an in abs)
            {
                if (an is not JsonObject a) continue;
                switch ((string?)a["kind"])
                {
                    case "triggered":
                        ReduceTriggered(a, chk);
                        break;
                    case "activated":
                        ReduceActivateIf(a);
                        chk.ReduceEffects(a);
                        break;
                    case "keyword":
                        // AE: an implemented keyword ability is its expansion (v06 §3.6), reduced like any activated ability.
                        // Only equip is implemented, and its expansion is one ability, so the replacement keeps ability indices.
                        {
                            var kwName = (string?)a["keyword"];
                            if (kwName == null || !t.KeywordExpansions.TryGetValue(kwName, out var tmpl)) break;
                            var exp = JsonNode.Parse(ExpandTemplate(tmpl, a["costs"]?.ToJsonString() ?? "[]", a["n"]?.ToJsonString()))!.AsArray();
                            // 0.3.36 (702.6c): an equip quality rides the attach effect whole (`targetQuality`), ANDed with its target word.
                            if (kwName == "equip" && a["target"] is JsonObject q && exp[0]?["effects"]?[0] is JsonObject qe) qe["targetQuality"] = q.ToJsonString();
                            var own = a["costModifier"]?.DeepClone(); // D112: the ability's own, carried whole
                            if (exp.Count != 1 || exp[0] is not JsonObject ea) throw new InvalidOperationException($"keyword '{kwName}' expansion is not one ability (not implemented)");
                            a.Clear();
                            foreach (var (k, v) in ea.ToList()) { ea.Remove(k); a[k] = v; }
                            if (own != null) a["costModifier"] = own;
                            a["expandedFrom"] = kwName; // 0.3.22: the loader marks the ability as this keyword's (an equip-only cost modifier, 702.6)
                            if ((string?)a["kind"] == "triggered") ReduceTriggered(a, chk); // 0.3.26: bushido's expansion is a triggered ability
                            else chk.ReduceEffects(a);
                            break;
                        }
                    case "static":
                        if (a["ability"] is JsonObject ga) // 0.3.36: a granted ability is reduced like a card's own
                        {
                            // 0.3.42 (v0.28, §9): a granted keyword ability is its expansion ("equipped creature has myriad"), one ability.
                            if ((string?)ga["kind"] == "keyword" && (string?)ga["keyword"] is string gkw && t.KeywordExpansions.TryGetValue(gkw, out var gtmpl))
                            {
                                var gexp = JsonNode.Parse(ExpandTemplate(gtmpl, ga["costs"]?.ToJsonString() ?? "[]", ga["n"]?.ToJsonString()))!.AsArray();
                                if (gexp.Count != 1 || gexp[0] is not JsonObject gea) throw new InvalidOperationException($"granted keyword '{gkw}' expansion is not one ability (not implemented)");
                                ga.Clear();
                                foreach (var (k, v) in gea.ToList()) { gea.Remove(k); ga[k] = v; }
                                ga["expandedFrom"] = gkw;
                            }
                            if ((string?)ga["kind"] == "triggered") ReduceTriggered(ga, chk);
                            else { ReduceActivateIf(ga); chk.ReduceEffects(ga); }
                        }
                        // 0.3.45 (v0.29, §2): a static modifyPT's amount object: `fixed` is its integer; a computed kind rides whole
                        // (`computedAmounts.<slot>`, the slot keeps 0); the engine reads it on every read in layer 7c (611.3a).
                        if ((string?)a["static"] == "modifyPT")
                            foreach (var slot in new[] { "power", "toughness" })
                                if (a[slot] is JsonObject sao)
                                {
                                    if ((string?)sao["kind"] == "fixed") { a[slot] = (int)sao["n"]!; continue; }
                                    if (a["computedAmounts"] is not JsonObject scm) a["computedAmounts"] = scm = new JsonObject();
                                    scm[slot] = sao.DeepClone();
                                    a[slot] = 0;
                                }
                        if (a["affected"] is JsonNode aff)
                        {
                            // 0.3.42 (§8): a grantAffected selector has no word: the static's target is the selector itself.
                            string? aw = (string?)a["static"] is "extraTrigger" or LegendRule.Node ? aff.ToJsonString() : chk.TryWordNode("staticAffected", aff); // E8a row 10: always the selector, never a team word
                            if (aw == null && (string?)a["static"] == "grantAbility" && aff is JsonObject afo && IsGrantAffectedNode(afo)) aw = afo.ToJsonString();
                            // 0.3.45 (v0.29, §3): a filtered affected rides whole too (the checker gated the version and the node).
                            if (aw == null && V06Tables.FilteredAffectedNodes.Contains((string?)a["static"] ?? "", StringComparer.Ordinal) && aff is JsonObject ffo
                                && IsFilteredAffectedNode(ffo)) aw = ffo.ToJsonString();
                            if (aw == null && V06Tables.PlayerAffectedNodes.Contains((string?)a["static"] ?? "", StringComparer.Ordinal) && aff is JsonObject pao
                                && (string?)pao["of"] == "player" && (string?)pao["controller"] == "you" && pao.Count == 2) aw = "you"; // 0.3.42 (§8)
                            a["target"] = aw; a.Remove("affected");
                        }
                        if (a["while"] is JsonObject w)
                        {
                            // 0.3.36 (v0.25, §5): host, turn and controls-with-a-selector ride whole (`whileV06`); the static's entry
                            // carries them and EffectHooks.StaticConditionHolds reads them at each application (611.3a).
                            string? wc = (string?)w["condition"];
                            bool whole = wc is "host" or "turn" or "enduringStory" or WholeStatics.EnteredThisTurn;
                            if (wc == "controls" && w["selector"] is JsonNode wsel) { using var wd = JsonDocument.Parse(wsel.ToJsonString()); whole = ControlsDefinition(wd.RootElement) == null; }
                            if (whole) { a["whileV06"] = w.ToJsonString(); a.Remove("while"); }
                            else a["while"] = ReduceCondition(w);
                        }
                        break;
                }
            }
        if (o["spell"] is JsonObject sp) chk.ReduceEffects(sp, spell: true);
        if (o["adventure"] is JsonObject adv && adv["spell"] is JsonObject asp) chk.ReduceEffects(asp, spell: true); // F
        if (o[Prepared.Layout] is JsonObject pre && pre["spell"] is JsonObject psp) chk.ReduceEffects(psp, spell: true); // D119
        return o;
    }

    private string? TryWord(string position, JsonElement sel)
        => _wordByCanon.TryGetValue(position, out var m) && m.TryGetValue(Canon(sel), out var w) ? w : null;

    internal string? TryWordNode(string position, JsonNode sel)
    {
        using var d = JsonDocument.Parse(sel.ToJsonString());
        return TryWord(position, d.RootElement);
    }

    private string Word(string position, JsonNode sel)
    {
        using var d = JsonDocument.Parse(sel.ToJsonString());
        return _wordByCanon[position][Canon(d.RootElement)];
    }

    private static bool IsEachOrRandomNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsDamageEachShape(d.RootElement) || V06Tables.IsRandomShape(d.RootElement); }

    private static bool IsGroupNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsGroupPumpShape(d.RootElement); }
    private static bool IsWholeMoveNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsDiedCardOfSubtype(d.RootElement) || V06Tables.IsExileHostTarget(d.RootElement); } // E9b
    private static bool IsDestroyGroupNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsDestroyGroupShape(d.RootElement); } // E9b
    private static bool IsSpellGroupNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsSpellGroupShape(d.RootElement); }

    private static bool IsAlsoSlotNode(JsonObject e, string slot)
    {
        using var d = JsonDocument.Parse(e.ToJsonString());
        return V06Tables.IsAlsoTargetSlot(d.RootElement, slot) && d.RootElement.TryGetProperty(slot, out var v) && V06Tables.IsTriggerTargetShape(v);
    }

    private static bool IsZoneReturnWholeNode(JsonNode v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsGraveyardCardTargetShapeV33(d.RootElement); }
    private static JsonObject WithoutQuantity(JsonObject o) { var c = o.DeepClone().AsObject(); c.Remove("quantity"); return c; }
    private static bool IsFilteredAffectedNode(JsonObject v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsFilteredAffectedShape(d.RootElement); }
    private static bool IsGrantAffectedNode(JsonObject v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsGrantAffectedShape(d.RootElement); }
    private static bool IsCombatNode(JsonObject v) { using var d = JsonDocument.Parse(v.ToJsonString()); return V06Tables.IsCombatTargetShape(d.RootElement); }

    private void ReduceEffects(JsonObject owner, bool triggered = false, bool spell = false)
    {
        if (owner["effects"] is not JsonArray effs) return;
        if (_composes && (effs.Count >= ComposedEffects.MinEffects || _asMode && _inModes))
        {
            using var od = JsonDocument.Parse(owner.ToJsonString());
            if (IsComposed(od.RootElement.GetProperty("effects"), triggered ? "triggered" : spell ? "spell" : "activated", od.RootElement, out _)) // D132: every selector rides whole
            {
                foreach (var en in effs)
                {
                    var ce = en!.AsObject(); var kept = new[] { "target", "to", "attachment" }.Where(s => ce[s] != null).ToDictionary(s => s, s => ce[s]!.DeepClone());
                    foreach (var s in kept.Keys) ce.Remove(s);
                    ReduceSlots(ce, triggered, skipTarget: true);
                    foreach (var (s, k) in kept) ce[s] = k;
                    ce[ComposedEffects.Mark] = true;
                }
                return;
            }
        }
        if (_marks && effs.Count == 1 && effs[0] is JsonObject de)
        {
            using var od = JsonDocument.Parse(owner.ToJsonString());
            if (IsDescribed(od.RootElement.GetProperty("effects"), triggered ? "triggered" : spell ? "spell" : "activated", od.RootElement)) // D127: the target rides whole
            { var whole = de["target"]?.DeepClone(); ReduceSlots(de, triggered, skipTarget: true); if (whole != null) de["target"] = whole; de[DescribedTargets.Mark] = true; return; } // D133: proliferate has none
        }
        using (var sd = JsonDocument.Parse(effs.ToJsonString())) if (AbilityShapes.Of(triggered ? "triggered" : spell ? "spell" : "activated", sd.RootElement, mode: spell && _asMode) != null) return; // E10: rides whole (D102: a shape of another kind of ability doesn't)
        foreach (var en in effs)
        {
            if (en is not JsonObject e) continue;
            if ((string?)e["node"] == "moveZone" && e["count"] != null) { using var pb = JsonDocument.Parse(e.ToJsonString()); if (E8bLists.IsPutBack(pb.RootElement)) continue; } // E8b: rides whole
            // 0.3.51 (v0.35, D86): a results table's rows are effect lists of the same ability: reduced the same way.
            if ((string?)e["node"] == "rollDice" && e["results"] is JsonArray rows)
                foreach (var r in rows) if (r is JsonObject ro) ReduceEffects(ro, triggered, spell);
            // 0.3.51 (v0.35, E6b): a spell's group rides whole (a word like creaturesYouControl too).
            if (triggered && (string?)e["node"] == "moveZone" && e["target"] is JsonObject mzo && IsWholeMoveNode(mzo)) continue; // E9b rows 10-11: rides whole
            if (triggered && (string?)e["node"] == "moveZone" && e["until"] != null && e["target"] is JsonObject uto)
            { var whole = uto.DeepClone(); ReduceSlots(e, triggered, skipTarget: true); e["target"] = whole; continue; } // D98: "until ~ leaves": the selector, never its word (a new word must not change an older card)
            if (triggered && (string?)e["node"] == "destroy" && e["target"] is JsonObject dgo && IsDestroyGroupNode(dgo)) continue; // E9b: rides whole
            if (triggered && (string?)e["node"] == "tap" && e["target"] is JsonObject poo && poo["controller"] is JsonValue pov && pov.ToString() == "eachOpponent") continue; // E9b: rides whole
            if (triggered && (string?)e["node"] == "sacrifice" && e["target"] is JsonObject pso && (string?)pso["mode"] == "chosen") continue; // E9b: rides whole
            if (e["target"] is JsonObject sgo && ((spell && DslVocabulary.SpellGroupNodes.Contains((string?)e["node"] ?? "")) || (string?)e["node"] == "removeKeyword") && IsSpellGroupNode(sgo)) // removeKeyword: batch 7b
            { var whole = sgo.DeepClone(); ReduceSlots(e, triggered, skipTarget: true); e["target"] = whole; continue; }
            // 0.3.53 (v0.36, E7a): an activated group rides whole; a qualified creature target is the word targetCreature plus its quality.
            if (!triggered && !spell && e["target"] is JsonObject a7 && (string?)e["node"] is string an7)
            {
                using var d7 = JsonDocument.Parse(a7.ToJsonString());
                if (V06Tables.ActivatedGroupNodes.Contains(an7) && V06Tables.IsGroupPumpShape(d7.RootElement))
                { var whole = a7.DeepClone(); ReduceSlots(e, triggered, skipTarget: true); e["target"] = whole; continue; }
                if (V06Tables.QualifiedTargetNodes.Contains(an7) && V06Tables.IsQualifiedCreatureTarget(d7.RootElement)
                    && !(TryWordNode("target", a7) is string w7 && T.ActivatedTargets.TryGetValue(an7, out var at7) && at7.Contains(w7)))
                { ReduceSlots(e, triggered, skipTarget: true); e["target"] = "targetCreature"; e["targetQuality"] = V06Tables.TargetQualityOf(a7); continue; }
            }
            ReduceSlots(e, triggered, skipTarget: false);
        }
    }

    private void ReduceSlots(JsonObject e, bool triggered, bool skipTarget)
    {
        {
            string? alsoSlot = triggered && V06Tables.TriggerTargetImplementsAlso.TryGetValue((string)e["node"]!, out var ia) && IsAlsoSlotNode(e, ia.Slot) ? ia.Slot : null; // read before any slot is reduced
            foreach (var (slot, spec) in T.EffectNodes[(string)e["node"]!].Slots)
            {
                if (e[slot] is not JsonNode v) continue;
                if (skipTarget && slot == "target") continue; // 0.3.51: the caller keeps it whole
                if (spec.Type == "selector" && spec.Position == "search") { } // I: a search filter is a full selector (no shorthand word)
                else if (spec.Type == "selector" && spec.Position == "attachment" && TryWordNode(spec.Position, v) == null) e[slot] = v.DeepClone(); // 0.3.28: a chosen target rides whole
                else if (spec.Type == "selector" && triggered && slot == "to" && TryWordNode(spec.Position!, v) == null) e[slot] = v.DeepClone(); // 0.3.53 (E7a): an attach's chosen host of any controller rides whole
                else if (spec.Type == "selector" && slot == alsoSlot) e[slot] = v.DeepClone(); // 0.3.35: so does one in `implementsAlso`'s slot
                else if (spec.Type == "selector" && triggered && slot == "target" && (TryWordNode(spec.Position!, v) == null || (V06Tables.TriggerGroupNodes.ContainsKey((string)e["node"]!) && IsGroupNode(v)))) e[slot] = v.DeepClone(); // 0.3.36: a group; 0.3.37: or a chosen target of any controller
                else if (spec.Type == "selector" && !_wordByCanon.ContainsKey(spec.Position!)) e[slot] = v.DeepClone(); // 0.3.38: a position with no shorthand words (spellSpent, couldProduce) rides whole
                else if (spec.Type == "selector" && slot == "target" && TryWordNode(spec.Position!, v) == null && IsEachOrRandomNode(v)) e[slot] = v.DeepClone(); // 0.3.38 (§5): each / random rides whole
                else if (spec.Type == "selector" && slot == "target" && !triggered && v is JsonObject cto && TryWordNode(spec.Position!, v) == null && IsCombatNode(cto))
                { e[slot] = "targetCreature"; e["targetQuality"] = V06Tables.CombatQuality(cto); } // 0.3.42 (§7): the word plus its state
                else if (spec.Type == "selector" && slot == "target" && (string?)e["node"] == "moveZone" && IsZoneReturnWholeNode(v)) e[slot] = v.DeepClone(); // 0.3.49 (v0.33): a graveyard card rides whole
                else if (spec.Type == "selector" && slot == "target" && (string?)e["node"] == "moveZone" && v is JsonObject qo && qo["quantity"] is JsonObject qq
                         && (string?)qq["kind"] == "upTo" && qq["n"] == null && TryWordNode(spec.Position!, WithoutQuantity(qo)) is string qw)
                { e[slot] = qw; e["targetQuantity"] = "anyNumber"; } // 0.3.49 (v0.33): "any number of target ..." (the word plus its quantity)
                else if (spec.Type == "selector") e[slot] = Word(spec.Position!, v);
                else if (spec.Type == "amount" && v is JsonObject ca && (string?)ca["kind"] != "fixed")
                {
                    // 0.3.25 (v0.18): a computed amount rides the reduced effect whole (`computedAmounts.<slot>`); the slot keeps a placeholder
                    // the pre-0.6 parser accepts (1, or 0 for pump's +N/+M). The loader attaches it; the engine reads it when the effect is applied.
                    if (e["computedAmounts"] is not JsonObject cm) e["computedAmounts"] = cm = new JsonObject();
                    cm[slot] = ca.DeepClone();
                    e[slot] = (string)e["node"]! == "pump" ? 0 : 1;
                }
                else if (spec.Type == "amount") e[slot] = v is JsonObject ao ? (int)ao["n"]! : v.DeepClone();
            }
        }
    }

    /// <summary>0.3.38 (v0.27, §3.5): an `activateIf` the pre-0.6 shape can't say (controls with any selector or atLeast > 1,
    /// opponents) rides whole as `activateIfV06`; the engine reads it at each activation and each offer (602.5, 605.3).</summary>
    private static void ReduceActivateIf(JsonObject a)
    {
        if (a["activateIf"] is not JsonObject ai) return;
        string? c = (string?)ai["condition"];
        bool whole = c == "opponents" || c == "step" || (c == "controls" && ai["atLeast"] is JsonNode al && (int)al != 1);
        if (c == "controls" && !whole && ai["selector"] is JsonNode s) { using var d = JsonDocument.Parse(s.ToJsonString()); whole = ControlsDefinition(d.RootElement) == null; }
        if (whole) { a["activateIfV06"] = ai.ToJsonString(); a.Remove("activateIf"); }
        else a["activateIf"] = ReduceCondition(ai);
    }

    private static JsonObject ReduceCondition(JsonObject c)
    {
        if ((string?)c["condition"] == "controlsCommander") return new JsonObject { ["condition"] = "controlsCommander" };
        using var d = JsonDocument.Parse(c["selector"]!.ToJsonString());
        return new JsonObject { ["condition"] = "controls", ["permanent"] = ControlsDefinition(d.RootElement) };
    }
}

/// <summary>Amount evaluation dispatches on AmountKinds[kind].EvaluatedAt, a table value, so the evaluation time is a
/// property of the kind and not of the file or of this code (second-opinion finding 17). A1 implements "parse"; the
/// other times need a game context and are filled in by the slices that turn those kinds on.</summary>
public static class AmountEvaluator
{
    public sealed record Context(int? AnnouncedX = null, Func<JsonElement, int>? CountAtResolution = null);

    public static string EvaluatedAt(string kind, V06Tables? t = null) => (t ?? V06Tables.Default).AmountKinds[kind].EvaluatedAt;

    public static int Evaluate(JsonElement amount, Context? ctx = null, V06Tables? t = null)
    {
        string kind = amount.ValueKind == JsonValueKind.Number ? "fixed" : amount.GetProperty("kind").GetString()!;
        switch (EvaluatedAt(kind, t))
        {
            case "parse":
                return amount.ValueKind == JsonValueKind.Number ? amount.GetInt32() : amount.GetProperty("n").GetInt32();
            case "announce":
                return ctx?.AnnouncedX ?? throw new InvalidOperationException($"amount '{kind}' is fixed at announcement; no announced value in this context");
            case "resolve":
                return ctx?.CountAtResolution?.Invoke(amount) ?? throw new InvalidOperationException($"amount '{kind}' is read when the effect resolves; not implemented in 0.3.0");
            default: throw new InvalidOperationException($"amount kind '{kind}' has unknown evaluatedAt '{EvaluatedAt(kind, t)}'");
        }
    }
}

public static partial class DslLoader
{
    /// <summary>0.3.38: the stand-in a refused dfc card loads through (its id and name; no faces).</summary>
    private static JsonObject DfcPlaceholder(JsonElement c) => new()
    {
        ["id"] = c.TryGetProperty("id", out var di) && di.ValueKind == JsonValueKind.String ? di.GetString() : "?",
        ["oracleId"] = c.TryGetProperty("oracleId", out var doi) && doi.ValueKind == JsonValueKind.String ? doi.GetString() : "?",
        ["name"] = c.TryGetProperty("name", out var dn) && dn.ValueKind == JsonValueKind.String ? dn.GetString() : "?",
        ["types"] = new JsonArray("Land"), ["manaCost"] = "",
    };

    /// <summary>v0.6 entry: check, then either reduce+parse (supported) or load as unsupported with reason and cause.</summary>
    private static CardDefinition ParseCardV06(JsonElement c, HashSet<string> seen, List<CardDefinition> extra, int minor = 6, bool asMode = false)
    {
        if (!asMode && CastWaysShape.Of(c, minor) is { } ways) // D101: parsed as printed without them, and once more as the overloaded spell
        {
            var wv = V06Checker.Check(c, minor: minor);
            if (!wv.Supported) return ParseCard(c, seen, extra, forcedBad: wv.Reason, forcedCause: wv.Cause);
            using var pd = JsonDocument.Parse(ways.Plain!.ToJsonString());
            var d = ParseCardV06(pd.RootElement.Clone(), seen, extra, minor);
            if (!d.Supported) return d;
            if (ways.Overloaded == null) return d with { Flashback = ways.Flashback };
            using var od = JsonDocument.Parse(ways.Overloaded.ToJsonString());
            var over = ParseCardV06(od.RootElement.Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), new List<CardDefinition>(), minor, asMode: true); // its tokens are the printed spell's
            return over.Supported ? d with { OverloadCost = ways.Overload, Overloaded = over } : d with { Supported = false, UnsupportedReason = "overloaded: " + over.UnsupportedReason, UnsupportedCause = over.UnsupportedCause };
        }
        if (!asMode && ModesShape.Of(c, minor) is { } split) // 700.2, 702.174: parsed once per mode, then put together
        {
            var mv = V06Checker.Check(c, minor: minor);
            if (!mv.Supported) return ParseCard(c, seen, extra, forcedBad: mv.Reason, forcedCause: mv.Cause);
            var defs = new List<CardDefinition>(); var made = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (_, card) in split.Cards)
            {
                using var md = JsonDocument.Parse(card.ToJsonString());
                var more = new List<CardDefinition>();
                var d = ParseCardV06(md.RootElement.Clone(), defs.Count == 0 ? seen : new HashSet<string>(StringComparer.OrdinalIgnoreCase), more, minor, asMode: true);
                if (!d.Supported) return defs.Count == 0 ? d : defs[0] with { Supported = false, UnsupportedReason = $"mode {defs.Count + 1}: {d.UnsupportedReason}", UnsupportedCause = d.UnsupportedCause };
                foreach (var t in more) // tokens and faces: the same for every mode, or one mode's own
                {
                    string text = JsonSerializer.Serialize(t);
                    if (made.TryAdd(t.Id, text)) extra.Add(t);
                    else if (made[t.Id] != text) return defs.Append(d).First() with { Supported = false, UnsupportedReason = "modes that create different tokens not implemented", UnsupportedCause = RejectionCauses.Unimplemented };
                }
                defs.Add(d);
            }
            return ModesShape.Join(split, defs);
        }
        // 0.3.38 (v0.27, §4, D73; 712): a transforming double-faced card registers two definitions, the front (the deck's card)
        // and the back (id "::back"), linked both ways like an Adventure (D46). Unsupported if either face is.
        if (V06Checker.TrySplitDfc(c, minor, out var dfront, out var dback, out var derr))
        {
            var dv = V06Checker.Check(c, minor: minor);
            using var fd = JsonDocument.Parse((dfront ?? DfcPlaceholder(c)).ToJsonString());
            if (derr != null || !dv.Supported)
                return ParseCard(fd.RootElement.Clone(), seen, extra, forcedBad: derr ?? dv.Reason, forcedCause: derr != null ? RejectionCauses.Structure : dv.Cause);
            using var bd = JsonDocument.Parse(dback!.ToJsonString());
            var frontDef = ParseCardV06(fd.RootElement.Clone(), seen, extra, minor);
            var backDef = ParseCardV06(bd.RootElement.Clone(), seen, extra, minor);
            if (!frontDef.Supported) return frontDef;
            if (!backDef.Supported) return frontDef with { Supported = false, UnsupportedReason = "back face: " + backDef.UnsupportedReason, UnsupportedCause = backDef.UnsupportedCause };
            var ident = (frontDef.ColorIdentity ?? new List<string>()).Union(backDef.ColorIdentity ?? new List<string>()).OrderBy(x => x, StringComparer.Ordinal).ToList();
            extra.Add(backDef with { FrontFaceOf = frontDef.Id });
            return frontDef with { BackFaceId = backDef.Id, ColorIdentity = frontDef.ColorIdentity == null && backDef.ColorIdentity == null ? null : ident }; // 903.4d: both faces
        }
        var verdict = V06Checker.Check(c, minor: minor, asMode: asMode);
        if (!verdict.Supported)
        {
            // 0.3.38: a dfc card in an older file holds no top-level types: refused by name through a placeholder, never a throw.
            if (c.ValueKind == JsonValueKind.Object && c.TryGetProperty("layout", out var ol) && ol.ValueKind == JsonValueKind.String
                && ol.GetString() == DslVocabulary.DfcLayout && !c.TryGetProperty("types", out _))
            {
                using var pd = JsonDocument.Parse(DfcPlaceholder(c).ToJsonString());
                return ParseCard(pd.RootElement.Clone(), seen, extra, forcedBad: verdict.Reason, forcedCause: verdict.Cause);
            }
            return ParseCard(c, seen, extra, forcedBad: verdict.Reason, forcedCause: verdict.Cause);
        }
        if (ClassLevels.Of(c, minor)?.Marked is { } marked) { using var ld = JsonDocument.Parse(marked.ToJsonString()); c = ld.RootElement.Clone(); } // D109: the abilities of each level carry it
        if (Sagas.Of(c, minor)?.Marked is { } saga) { using var sd = JsonDocument.Parse(saga.ToJsonString()); c = sd.RootElement.Clone(); } // D118: one triggered ability per chapter number
        var reduced = V06Checker.Reduce(c, asMode: asMode, minor: minor);
        using var doc = JsonDocument.Parse(reduced.ToJsonString());
        var def = ParseCard(doc.RootElement.Clone(), seen, extra, v06Words: true, dslMinor: minor, asMode: asMode);
        // The checker accepted it but the pre-0.6 loader did not: the tables over-promise. Surfaced loudly as a cause the
        // grid catches (oracle says supported, loader says Unimplemented).
        return def.Supported ? def : def with { UnsupportedCause = RejectionCauses.Unimplemented };
    }

    /// <summary>Test-only: parse every pre-0.6 card a second time with the pre-0.6 parser and throw on any difference from
    /// the lowered result (Supported, the definition, token definitions). Off in production; the test runner turns it on. Internal (0.3.0 F5): like TestEmitHook, only tests may set it (pinned by I1's IL scan).</summary>
    internal static bool LegacyCrossCheck { get; set; }
    /// <summary>Test diagnostics: pre-0.6 card loads the cross-check compared (all equal, or the load threw), by outcome.</summary>
    public static long CrossCheckedSupported { get; private set; }
    public static long CrossCheckedUnsupported { get; private set; }
    /// <summary>Test diagnostics (T1): pre-0.6 card loads rejected by name because lowering drops a field.</summary>
    public static long CrossCheckedDropRejected { get; private set; }

    /// <summary>T1 (ruling 8f3814e): reason text for a pre-0.6 card whose lowering drops content-bearing fields.</summary>
    internal static string DroppedFieldsReason(IReadOnlyList<string> dropped)
        => string.Join(", ", dropped.Distinct(StringComparer.Ordinal)) + " not implemented (pre-0.6 field with no v0.6 slot)";

    /// <summary>v0.1-v0.5 entry (0.3.0, slice A2): lower to v0.6, then check, reduce and parse. Supported-ness and the definition
    /// come from that path. A card that ends unsupported keeps the pre-0.6 parser's reason text (v0.1-v0.5 files load as before)
    /// and gains a cause.</summary>
    private static CardDefinition ParseCardLowered(JsonElement c, HashSet<string> seen, List<CardDefinition> extra, int minor = -1)
    {
        if (c.ValueKind != JsonValueKind.Object) return ParseCard(c, seen, extra); // structural error text as before
        int extraBefore = extra.Count;
        using var lowered = JsonDocument.Parse(DslLowering.ToV06(c, out var dropped).ToJsonString());
        if (dropped.Count > 0)
        {
            // T1 (ruling 8f3814e): a field the lowering would drop is a named rejection, never a silent drop. Checked first, so
            // the reason names the dropped field whatever else the card holds. The pre-0.6 parse is not this card's meaning
            // (it read some of these fields, e.g. activated addMana amount), so the cross-check asserts the rejection instead.
            var rej = ParseCard(c, seen, extra, forcedBad: DroppedFieldsReason(dropped), forcedCause: RejectionCauses.Unimplemented);
            if (LegacyCrossCheck)
            {
                if (rej.Supported || rej.UnsupportedCause != RejectionCauses.Unimplemented || rej.UnsupportedReason != DroppedFieldsReason(dropped))
                    throw new InvalidOperationException($"lowering cross-check: card '{rej.Id}' drops {string.Join(", ", dropped)} but is not rejected by name");
                CrossCheckedDropRejected++;
            }
            return rej;
        }
        var verdict = V06Checker.Check(lowered.RootElement, strictVocabulary: false);
        CardDefinition def;
        if (verdict.Supported)
        {
            using var reduced = JsonDocument.Parse(V06Checker.Reduce(lowered.RootElement).ToJsonString());
            def = ParseCard(reduced.RootElement.Clone(), seen, extra); // lowered pre-0.6: no v0.6-only words (AE)
            if (!def.Supported)
                def = def with { UnsupportedReason = ParseCard(c, new HashSet<string>(StringComparer.OrdinalIgnoreCase), new List<CardDefinition>()).UnsupportedReason ?? def.UnsupportedReason,
                                 UnsupportedCause = RejectionCauses.Unimplemented };
        }
        else
        {
            def = ParseCard(c, seen, extra);
            if (!def.Supported && def.UnsupportedReason == DslLoader.TokenSupertypesReason)
                return def with { UnsupportedCause = RejectionCauses.Unimplemented }; // named, not a Structure error (ruling 4d25501)
            // The checker rejects what the pre-0.6 parser accepted: the lowered path decides (and the cross-check fails loudly).
            def = def.Supported ? def with { Supported = false, UnsupportedReason = verdict.Reason, UnsupportedCause = verdict.Cause }
                                : def with { UnsupportedCause = verdict.Cause };
        }
        if (LegacyCrossCheck)
        {
            var shadowExtra = new List<CardDefinition>();
            var legacy = ParseCard(c, new HashSet<string>(StringComparer.OrdinalIgnoreCase), shadowExtra);
            string Dump(CardDefinition d) => JsonSerializer.Serialize(d with { UnsupportedCause = null });
            string a = Dump(legacy), b = Dump(def);
            string ta = string.Join("|", shadowExtra.Select(Dump)), tb = string.Join("|", extra.Skip(extraBefore).Select(Dump));
            if (a != b || ta != tb)
                throw new InvalidOperationException($"lowering cross-check: card '{def.Id}' differs from the pre-0.6 parse\n  legacy:  {a}\n  lowered: {b}"
                    + (ta != tb ? $"\n  tokens legacy: {ta}\n  tokens lowered: {tb}" : ""));
            if (def.Supported) CrossCheckedSupported++; else CrossCheckedUnsupported++;
        }
        return def;
    }
}
