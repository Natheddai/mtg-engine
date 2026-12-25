// "Create an Equipment token. When you do, attach it to target creature you control", and a keyword for each equipped attacking creature
// (0.3.71, schema v0.46, DECISIONS D105; ruling ENGINE-2026-12-24-small-shapes, slice A): Dáin Ironfoot.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>`reflexive` with `when: {created: true}` in a triggered list (603.12; manifest `whenCreated`): right after a createToken of one Equipment.</summary>
internal static class AttachCreated
{
    internal const string Since = DslVocabulary.Batch14Since, Word = "createdToken", GroupShapeName = "equippedAttackersGain";
    internal const string Refused = "\"when you do\" after a token was made: only right after a createToken of one Equipment token, and only \"attach it to target creature you control\"";
    private const string To = "{\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static readonly JsonElement Whole = Json("{\"node\":\"reflexive\",\"when\":{\"created\":true},\"ability\":{\"effects\":[{\"node\":\"attach\",\"attachment\":{\"of\":\"permanent\",\"ref\":\"createdByPreviousEffect\"},\"to\":" + To + "}]}}");
    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    /// <summary>611.2c: "each equipped attacking creature gains [keyword] until end of turn", whoever controls them; the group is locked as it resolves.</summary>
    internal static AbilityShapes.Shape GroupShape => new(GroupShapeName, "triggered", Since, Json("[{\"node\":\"grantKeyword\",\"keyword\":\"$keyword\",\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"mode\":\"each\","
        + "\"types\":[\"Creature\"],\"attacking\":true,\"attachedBy\":{\"subtypes\":[\"Equipment\"]}}}]"));
    internal static ImmutableArray<AbilityEffect> LowerGroup(JsonElement e)
        => ImmutableArray.Create(new AbilityEffect(CardEffect.GrantKeyword, 0, 0, "", null, null, "group", Keyword: e.GetProperty("keyword").GetString(), Duration: "untilEndOfTurn", GroupSelector: e.GetProperty("target").GetRawText()));

    internal static bool Is(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("when", out var w) && w.ValueKind == JsonValueKind.Object && w.TryGetProperty("created", out _);
    internal static AbilityEffect? Of(JsonElement e, out string? why)
    {
        why = JsonElement.DeepEquals(e, Whole) ? null : Refused;
        return why != null ? null : new AbilityEffect(CardEffect.WhenPaid, 0, 0, "", null, null, Word, Reflexive: new AbilityEffect(CardEffect.AttachSourceTo, 0, 0, "", null, null, "triggerObject"), ReflexiveTargetSpec: To);
    }

    /// <summary>One of these that doesn't stand right after the making of one Equipment token.</summary>
    internal static bool Misplaced(JsonElement effects)
    {
        JsonElement? before = null;
        foreach (var e in effects.EnumerateArray())
        {
            if (Is(e) && !(before is { ValueKind: JsonValueKind.Object } b && MakesOneEquipment(b))) return true;
            before = e;
        }
        return false;
    }
    private static bool MakesOneEquipment(JsonElement e)
        => e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "createToken" && !e.TryGetProperty("optional", out _) && !e.TryGetProperty("computedAmounts", out _)
            && (!e.TryGetProperty("count", out var c) || c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int k) && k == 1)
            && e.TryGetProperty("subtypes", out var st) && st.ValueKind == JsonValueKind.Array && st.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "Equipment");

    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["node"] = "reflexive", ["when"] = "created", ["after"] = "createToken", ["count"] = 1, ["subtype"] = "Equipment", ["whole"] = Whole };
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (AttachCreatedTests): the reflexive ability triggers but carries no token.</summary>
    internal static bool TestReflexiveWithoutToken { get; set; }

    /// <summary>603.12: the ability triggers once the token has been made, citing its creation and carrying that token; none made: nothing.</summary>
    private void RunWhenCreated(AbilityRun run, AbilityEffect e)
    {
        if (run.Made is { } made) QueueReflexive(run.Controller, Cards.Get(run.DefId), run.SourceId, e.Reflexive!, TestReflexiveWithoutToken ? null : made.Id, made.Seq, e.ReflexiveTargetSpec);
    }
}
