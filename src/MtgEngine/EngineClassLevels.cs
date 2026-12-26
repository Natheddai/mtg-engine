// Class levels (0.3.75, schema v0.46, DECISIONS D109; ruling ENGINE-2026-12-25-classes-dice-sagas, row 2; CR 717): Barbarian Class.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>717.2: "[cost]: Level N" and the abilities under it. In the card file a level bar is an ability of the kind `classLevel` with its `level`, its `cost` and its `abilities` (manifest
/// `v06.classLevels`). A Class is judged as the ordinary card that has all those abilities at once, and in place of each bar an ability with that cost at sorcery speed (the manifest's template).
/// Lowered: the level ability is an activated ability "only at level N-1" whose effect is "becomes level N" (717.2a), and each ability under a bar carries the least level it exists from.</summary>
internal static class ClassLevels
{
    internal const string Since = DslVocabulary.Batch14Since, Kind = "classLevel", Subtype = "Class", Mark = "atClassLevel", Bar = "classLevelBar", Condition = "classLevel";
    private static readonly string[] Fields = { "kind", "level", "cost", "abilities" }, Kinds = { "static", "triggered" }, NotUnder = { "while", "ifChosen", "limit", "zone" };
    private const string BarTemplate = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"$cost\"}],\"timing\":\"sorcery\",\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}";

    /// <summary>TEST-ONLY ablation (ClassLevelTests): the abilities of every level are there from the start.</summary>
    internal static bool TestAllLevels { get; set => field = EffectHooks.AnewAfter(value); }

    /// <summary>Judged: the card as the checker reads it, without its Class subtype. Marked: the card as it is parsed. Or the cause and reason of a refusal.</summary>
    internal sealed record Split(JsonObject? Judged, JsonObject? Marked, string? Cause = null, string? Error = null);

    private static bool Is(JsonElement a) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == Kind;

    /// <summary>Null: neither a Class nor a card with a level bar, or a file of an older version (where both are refused as before).</summary>
    internal static Split? Of(JsonElement card, int minor)
    {
        if (minor < DslVocabulary.MinorOf(Since) || card.ValueKind != JsonValueKind.Object) return null;
        bool isClass = card.TryGetProperty("subtypes", out var st) && st.ValueKind == JsonValueKind.Array && st.EnumerateArray().Any(s => s.ValueKind == JsonValueKind.String && SubtypeTable.Normalize(s.GetString()!) == Subtype);
        var abs = card.TryGetProperty("abilities", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().ToList() : new List<JsonElement>();
        if (!isClass && !abs.Any(Is)) return null;
        Split No(string cause, string why) => new(null, null, cause, why);
        if (!isClass) return No(RejectionCauses.Constraint, "a level bar belongs to a Class (717.2)");
        if (!abs.Any(Is)) return No(RejectionCauses.Unimplemented, "a Class without level bars not implemented");
        var judged = JsonNode.Parse(card.GetRawText())!.AsObject(); var marked = JsonNode.Parse(card.GetRawText())!.AsObject();
        judged["subtypes"] = new JsonArray(st.EnumerateArray().Where(s => !(s.ValueKind == JsonValueKind.String && SubtypeTable.Normalize(s.GetString()!) == Subtype)).Select(s => JsonNode.Parse(s.GetRawText())).ToArray());
        JsonArray flat = new(), lowered = new();
        int level = 1;
        foreach (var x in abs)
        {
            if (!Is(x))
            {
                if (level > 1) return No(RejectionCauses.Structure, "an ability after a level bar belongs in that bar's `abilities`");
                flat.Add(JsonNode.Parse(x.GetRawText())); lowered.Add(JsonNode.Parse(x.GetRawText())); continue;
            }
            foreach (var f in x.EnumerateObject()) if (!Fields.Contains(f.Name, StringComparer.Ordinal)) return No(RejectionCauses.Structure, $"unknown field '{f.Name}' in a level bar");
            if (!x.TryGetProperty("level", out var lv) || lv.ValueKind != JsonValueKind.Number || !lv.TryGetInt32(out int n) || n != level + 1) return No(RejectionCauses.Parameter, "level bars are 2, 3, ... in order (717.2a)");
            if (!x.TryGetProperty("cost", out var c) || c.ValueKind != JsonValueKind.String) return No(RejectionCauses.Structure, "a level bar needs 'cost', a mana cost (other costs not implemented)");
            if (!x.TryGetProperty("abilities", out var under) || under.ValueKind != JsonValueKind.Array || under.GetArrayLength() == 0) return No(RejectionCauses.Structure, "a level bar needs 'abilities'");
            level = n;
            var bar = JsonNode.Parse(BarTemplate.Replace("$cost", JsonEncodedText.Encode(c.GetString()!).ToString(), StringComparison.Ordinal))!.AsObject();
            flat.Add(bar.DeepClone()); bar[Bar] = n; lowered.Add(bar);
            foreach (var u in under.EnumerateArray())
            {
                if (!(u.ValueKind == JsonValueKind.Object && u.TryGetProperty("kind", out var uk) && uk.ValueKind == JsonValueKind.String && Kinds.Contains(uk.GetString()!, StringComparer.Ordinal)))
                    return No(RejectionCauses.Unimplemented, "under a level bar only static and triggered abilities are implemented");
                if (NotUnder.FirstOrDefault(f => u.TryGetProperty(f, out _)) is { } odd) return No(RejectionCauses.Unimplemented, $"an ability under a level bar with '{odd}' not implemented");
                if (uk.GetString() == "static" && !(u.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.String && d.GetString() == "whileSourceRemains")) return No(RejectionCauses.Unimplemented, "a static under a level bar lasts as long as its source remains, only");
                flat.Add(JsonNode.Parse(u.GetRawText())); var m = JsonNode.Parse(u.GetRawText())!.AsObject(); m[Mark] = n; lowered.Add(m);
            }
        }
        judged["abilities"] = flat; marked["abilities"] = lowered;
        return new Split(judged, marked);
    }

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["kind"] = Kind, ["subtype"] = Subtype, ["fields"] = Fields, ["firstLevel"] = 2, ["kinds"] = Kinds, ["notUnder"] = NotUnder, ["staticDuration"] = "whileSourceRemains",
        ["judgedAs"] = JsonDocument.Parse(BarTemplate).RootElement.Clone(),
    };

    // ------------------------------------------------------------------ the loader's marks
    private static int? Num(JsonElement a, string field) => a.TryGetProperty(field, out var v) && v.TryGetInt32(out int n) ? n : null;
    /// <summary>The condition "this Class is level N or greater", as a static's condition.</summary>
    private static string From(int level) => "{\"condition\":\"" + Condition + "\",\"atLeast\":" + level + "}";
    /// <summary>Of a level static's condition: its level, or null.</summary>
    internal static int? LevelOf(string? cond) => cond != null && cond.StartsWith("{\"condition\":\"" + Condition + "\"", StringComparison.Ordinal) ? Num(JsonDocument.Parse(cond).RootElement, "atLeast") : null;
    internal static TriggerDef Marked(JsonElement a, TriggerDef t) => Num(a, Mark) is int n ? t with { AtLevel = n } : t;
    internal static RuleStaticDef Marked(JsonElement a, RuleStaticDef s) => Num(a, Mark) is int n ? s with { While = From(n) } : s;
    internal static StaticDef Marked(JsonElement a, StaticDef s) => Num(a, Mark) is int n ? s with { Duration = "asLongAs", WhileCond = From(n) } : s;
    internal static ActivatedDef Marked(JsonElement a, ActivatedDef d) => Num(a, Bar) is int n
        ? d with { Effects = new List<AbilityEffect> { new(CardEffect.GainLevel, n, 0, "", null, null, "self") }, IfCondV06 = "{\"condition\":\"" + Condition + "\",\"is\":" + (n - 1) + "}", Text = $"level {n}" } : d;
    /// <summary>The level an activated ability gives, or null for any other.</summary>
    internal static int? Gives(ActivatedDef a) => a.Effects.Count == 1 && a.Effects[0].Effect == CardEffect.GainLevel ? a.Effects[0].Value : null;
    /// <summary>Whether this level bar's ability can be activated now, by the level alone (717.2a).</summary>
    internal static bool Holds(JsonElement cond, GameObject? o) => o != null && o.Zone == Zone.Battlefield && LevelOf(o) == cond.GetProperty("is").GetInt32();

    internal static int LevelOf(GameObject o) => Math.Max(1, o.ClassLevel);
}

/// <summary>717.2b: a Class permanent's level is now <paramref name="Level"/>: a designation, not a counter and not a copiable value; a new object is level 1 again.</summary>
public sealed record ClassLevelChangedEvent(int Seq, int ObjectId, int Level) : GameEvent(Seq);

public sealed partial class GameEngine
{
    // (no card file names this effect: ClassLevels lowers a level bar to it)
    /// <summary>717.2a: "this Class's level becomes N", if it is still there.</summary>
    private bool RunGainLevel(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (State.Objects.TryGetValue(run.SourceId, out var o) && o.Zone == Zone.Battlefield) Append(new ClassLevelChangedEvent(0, o.Id, e.Value));
        return RunTail(next, null);
    }
}

/// <summary>D109 (608.2b, 611.2a): "target creature [you control] gets +N/+N and gains [keyword] until end of turn" in a triggered ability: two effects about its one target (manifest `abilityShapes`).</summary>
internal static class PumpAndKeyword
{
    internal const string Name = "pumpAndKeywordOnTarget", YoursName = Name + "YouControl";
    internal static IEnumerable<AbilityShapes.Shape> Shapes() => new[] { Name, YoursName }.Select(n =>
    {
        string target = "\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]" + (n == YoursName ? ",\"controller\":\"you\"" : "") + "}}";
        return new AbilityShapes.Shape(n, "triggered", DslVocabulary.Batch14Since, JsonDocument.Parse("[{\"node\":\"pump\",\"power\":\"$nat\",\"toughness\":\"$nat\"," + target + ",{\"node\":\"grantKeyword\",\"keyword\":\"$keyword\"," + target + "]").RootElement.Clone()) { SharesTarget = true };
    });
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name is not (Name or YoursName) ? null : ImmutableArray.Create(
        new AbilityEffect(CardEffect.Pump, 0, 1, "creature", null, null, "target", Power: ef[0].GetProperty("power").GetInt32(), Toughness: ef[0].GetProperty("toughness").GetInt32(), Duration: "untilEndOfTurn"),
        new AbilityEffect(CardEffect.GrantKeyword, 0, 1, "creature", null, null, "target", Keyword: ef[1].GetProperty("keyword").GetString(), Duration: "untilEndOfTurn"));
    /// <summary>Two effects about a trigger's one target, as this shape lowers them.</summary>
    internal static bool Is(ImmutableArray<AbilityEffect> l) => l.Length == 2 && l[0] is { Effect: CardEffect.Pump, Word: "target" } && l[1] is { Effect: CardEffect.GrantKeyword, Word: "target" };
}
