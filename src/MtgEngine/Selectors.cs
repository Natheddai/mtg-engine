// Selectors (slice A2, engine 0.3.0): one pure evaluator for v0.6 selectors. It replaces `TeamMatches` (static entries) and
// the chosen-target type checks. I21: evaluation reads an explicit characteristics view that the CALLER computed up to what it
// needs (a layer-N entry passes the controller/types derived through the earlier layers); this file never calls
// EffectHooks.Derived* or LayeredPT (IL-pinned, transitively). A lowered `controller:"you"` means the source's STORED controller.
// Design note: docs/walkthroughs/2026-11-14-a2-selectors-note.md.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

public enum CandidateKind { Permanent, Player, Spell }

/// <summary>The characteristics a selector may read (I21). For a player candidate, Controller is the player's own index.</summary>
public readonly record struct CharView(int Controller, IReadOnlyList<string> Types);

public readonly record struct Candidate(CandidateKind Kind, int Id, CharView View);

/// <summary>SourceController is the source's stored controller (for a spell's targets: the caster).</summary>
public readonly record struct SelectorContext(int SourceObjectId, int SourceController);

public sealed record Selector(
    string? Of, string? Mode, bool Self, string? Relation, string? Controller, bool Other,
    ImmutableArray<string> Types, ImmutableArray<string> NotTypes,
    ImmutableArray<string> Subtypes, ImmutableArray<string> NotSubtypes, ImmutableArray<string> Supertypes,
    ImmutableArray<string> Unhandled);

public static class Selectors
{
    /// <summary>Fields with behaviour in A2. Any other field present is recorded in Unhandled and Matches refuses it.</summary>
    private static readonly HashSet<string> Handled = new(StringComparer.Ordinal)
        { "of", "mode", "self", "relation", "controller", "other", "types", "notTypes", "subtypes", "notSubtypes", "supertypes" };

    // CR 115.4: "any target" = a creature, a player, a planeswalker or a battle.
    private static readonly string[] AnyTargetPermanentTypes = { "Creature", "Planeswalker", "Battle" };

    public static Selector Parse(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new ArgumentException("selector must be a JSON object");
        string? Str(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool Bool(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        ImmutableArray<string> List(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToImmutableArray()
            : ImmutableArray<string>.Empty;
        ImmutableArray<string> Sub(string k) => List(k).Select(SubtypeTable.Normalize).ToImmutableArray();
        var unhandled = e.EnumerateObject().Select(p => p.Name).Where(n => !Handled.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToImmutableArray();
        return new Selector(Str("of"), Str("mode"), Bool("self"), Str("relation"), Str("controller"), Bool("other"),
            List("types"), List("notTypes"), Sub("subtypes"), Sub("notSubtypes"), List("supertypes"), unhandled);
    }

    private static readonly Dictionary<string, Dictionary<string, Selector>> ShorthandCache = BuildShorthands();

    private static Dictionary<string, Dictionary<string, Selector>> BuildShorthands()
    {
        var r = new Dictionary<string, Dictionary<string, Selector>>(StringComparer.Ordinal);
        foreach (var (pos, words) in V06Tables.Default.Shorthands)
        {
            var m = new Dictionary<string, Selector>(StringComparer.Ordinal);
            foreach (var (w, json) in words) { using var d = JsonDocument.Parse(json); m[w] = Parse(d.RootElement); }
            r[pos] = m;
        }
        return r;
    }

    /// <summary>The selector a pre-0.6 word stands for in a position (the `v06.selector.shorthands` table), or null.</summary>
    public static Selector? Shorthand(string position, string? word)
        => word != null && ShorthandCache.TryGetValue(position, out var m) && m.TryGetValue(word, out var s) ? s : null;

    /// <summary>613.8 dependency inputs (walkthrough §12 finding 5): what the selector reads when it matches. A selector that
    /// names a controller reads the controller; one that filters on types, subtypes or supertypes reads types; `relation`
    /// (host) reads neither. A missing selector is treated as reading both (the conservative edge).</summary>
    public static (bool ReadsController, bool ReadsTypes) Reads(Selector? s)
    {
        if (s == null) return (true, true);
        bool ctl = s.Controller != null && s.Controller != "any";
        bool ty = !s.Types.IsEmpty || !s.NotTypes.IsEmpty || !s.Subtypes.IsEmpty || !s.NotSubtypes.IsEmpty || !s.Supertypes.IsEmpty;
        return (ctl, ty);
    }

    public static bool Matches(Selector s, Candidate c, SelectorContext ctx)
    {
        if (!s.Unhandled.IsEmpty)
            throw new InvalidOperationException($"selector field(s) {string.Join(", ", s.Unhandled)} have no behaviour in engine 0.3.0 (loader should have rejected the card)");
        if (s.Relation != null || !s.Subtypes.IsEmpty || !s.NotSubtypes.IsEmpty || !s.Supertypes.IsEmpty)
            throw new InvalidOperationException("selector relation/subtypes/supertypes have no behaviour in engine 0.3.0 (loader should have rejected the card)");

        switch (s.Of)
        {
            case null: break;
            case "permanent": if (c.Kind != CandidateKind.Permanent) return false; break;
            case "player": if (c.Kind != CandidateKind.Player) return false; break;
            case "spell": if (c.Kind != CandidateKind.Spell) return false; break;
            case "any":
                if (s.Mode == "target" && c.Kind == CandidateKind.Permanent && !AnyTargetPermanentTypes.Any(t => c.View.Types.Contains(t))) return false;
                if (s.Mode == "target" && c.Kind == CandidateKind.Spell) return false;
                break;
            default: throw new InvalidOperationException($"selector of:'{s.Of}' has no behaviour in engine 0.3.0");
        }
        if (s.Self && (c.Kind == CandidateKind.Player || c.Id != ctx.SourceObjectId)) return false;
        if (s.Other && c.Kind != CandidateKind.Player && c.Id == ctx.SourceObjectId) return false;
        if (!s.Types.IsEmpty && (c.Kind == CandidateKind.Player || !s.Types.All(t => c.View.Types.Contains(t)))) return false;
        if (!s.NotTypes.IsEmpty && c.Kind != CandidateKind.Player && s.NotTypes.Any(t => c.View.Types.Contains(t))) return false;
        switch (s.Controller)
        {
            case null or "any": break;
            case "you": if (c.View.Controller != ctx.SourceController) return false; break;
            case "opponent": if (c.View.Controller == ctx.SourceController) return false; break;
            default: throw new InvalidOperationException($"selector controller:'{s.Controller}' has no behaviour in engine 0.3.0");
        }
        return true;
    }
}
