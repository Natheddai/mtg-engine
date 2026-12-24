using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>"As this enters, choose Khans or Dragons. • Khans — ... • Dragons — ..." (D99; 607.2m, 614.12c): the entry choice `word` with its `options`, and
/// `ifChosen` on a triggered ability, which exists only while that word is the chosen one. The loader and the checker share this.</summary>
internal static class ChosenWords
{
    internal const string Since = DslVocabulary.Batch11Since, Field = "ifChosen";

    /// <summary>Two or more different words, or null.</summary>
    internal static ImmutableArray<string>? OptionsOf(JsonElement instead)
    {
        if (!instead.TryGetProperty("options", out var o) || o.ValueKind != JsonValueKind.Array || o.GetArrayLength() < 2
            || o.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString()))) return null;
        var words = o.EnumerateArray().Select(x => x.GetString()!).ToImmutableArray();
        return words.Distinct(StringComparer.Ordinal).Count() == words.Length ? words : null;
    }
    internal static string Or(ImmutableArray<string> words) => words.Length < 3 ? string.Join(" or ", words) : string.Join(", ", words.Take(words.Length - 1)) + " or " + words[^1];

    /// <summary>Why the card's words don't fit together, or null: one choice of a word at most; `ifChosen` only on the card's own triggered abilities, with a word the
    /// choice offers; and an ability for every word offered (a word that did nothing would be a lost line of text).</summary>
    internal static string? Refusal(JsonElement card)
    {
        if (card.ValueKind != JsonValueKind.Object) return null;
        static string? S(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static int Uses(JsonElement x) => x.ValueKind switch
        {
            JsonValueKind.Object => (x.TryGetProperty(Field, out _) ? 1 : 0) + x.EnumerateObject().Sum(p => Uses(p.Value)),
            JsonValueKind.Array => x.EnumerateArray().Sum(Uses),
            _ => 0,
        };
        int uses = Uses(card);
        var abs = card.TryGetProperty("abilities", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList() : new List<JsonElement>();
        var choices = abs.Where(x => S(x, "kind") == "replacement" && x.TryGetProperty("instead", out var i) && S(i, "node") == "choose" && S(i, "choose") == "word").Select(x => OptionsOf(x.GetProperty("instead"))).ToList();
        if (uses == 0 && choices.Count == 0) return null;
        if (choices.Count > 1) return "choosing a word twice as the card enters not implemented";
        var asked = abs.Where(x => x.TryGetProperty(Field, out _)).ToList();
        if (asked.Count != uses || asked.Any(x => S(x, "kind") != "triggered")) return "ifChosen only on a card's own triggered abilities (static and activated ones not implemented)";
        if (choices.Count == 0) return "ifChosen on a card that never chooses a word";
        if (choices[0] is not { } words) return null; // refused where the choice is read
        if (asked.Select(x => S(x, Field)).FirstOrDefault(w => w == null || !words.Contains(w)) is { } odd) return $"ifChosen '{odd}' is not a word the card offers";
        return words.FirstOrDefault(w => !asked.Any(x => S(x, Field) == w)) is { } idle ? $"the word '{idle}' has no ability on the card" : null;
    }

    internal static Dictionary<string, object> Manifest => new() { ["since"] = Since, ["choose"] = "word", ["options"] = "two or more different words", ["field"] = Field, ["kinds"] = new[] { "triggered" }, ["maxPerCard"] = 1, ["everyWordUsed"] = true };
}
