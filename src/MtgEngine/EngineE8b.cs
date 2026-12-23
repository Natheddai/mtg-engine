using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>E8b (ruling ENGINE-2026-12-23-e8b): the shapes the loader and the checker share. A `{"chosen": kind}` in an effect list reads the
/// answer of an earlier `choose` of that kind in the same list (608.2c-d).</summary>
internal static class E8bLists
{
    internal static bool IsChosenColor(JsonElement e) => ChosenKind(e) == "color";
    private static string? ChosenKind(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.EnumerateObject().Count() == 1
        && e.TryGetProperty("chosen", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;

    /// <summary>`grantKeyword` protection from the one chosen colour (702.16a).</summary>
    internal static bool ProtectionFromChosen(JsonElement e)
        => e.TryGetProperty("keyword", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "protection"
           && e.TryGetProperty("from", out var f) && f.ValueKind == JsonValueKind.Object && f.TryGetProperty("colors", out var cs)
           && cs.ValueKind == JsonValueKind.Array && cs.GetArrayLength() == 1 && IsChosenColor(cs[0]);

    /// <summary>Why the list's choices don't fit together, or null: a reference with no `choose` of its kind before it, or a kind chosen twice
    /// (which one a reference means would be ambiguous).</summary>
    internal static string? UnboundChosen(JsonElement effects)
    {
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            foreach (var k in Refs(e)) if (!bound.Contains(k)) return $"a chosen {k} with no earlier 'choose' of it in the same effect list not implemented";
            if (e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "choose"
                && e.TryGetProperty("choice", out var c) && c.ValueKind == JsonValueKind.String && !bound.Add(c.GetString()!))
                return $"choosing a {c.GetString()} twice in one effect list not implemented";
        }
        return null;
    }

    private static IEnumerable<string> Refs(JsonElement e)
    {
        if (ChosenKind(e) is string k) return new[] { k };
        // an ability inside the effect (a token's, a granted one) has its own source and its own choices
        return e.ValueKind switch
        {
            JsonValueKind.Object => e.EnumerateObject().Where(p => p.Name is not ("abilities" or "ability")).SelectMany(p => Refs(p.Value)),
            JsonValueKind.Array => e.EnumerateArray().SelectMany(Refs),
            _ => Array.Empty<string>(),
        };
    }
}

/// <summary>E8b: look at the top cards, pay as it resolves, choose a colour or a creature type. Every pause stages the run and what follows
/// (I18); every answer is a logged decision (I8). No per-card code (I9).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (BatchE8bTests): the chosen word is dropped (references stay unbound and match nothing); a spell list's
    /// counter on its target creature (row 6) puts nothing.</summary>
    [Flags] internal enum E8bAblation { None = 0, WordUnbound = 1, NoSpellListCounter = 2 }
    internal E8bAblation TestE8bAblation { get; set; }

    // ------------------------------------------------------------------ choose a word (608.2d)
    private bool RunChooseWord(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = run.Controller;
        if (!State.Players[p].IsAlive) return RunTail(next, null); // INT-11: nobody chooses; later references match nothing
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new ChooseWordRequest(NextReq(), p, run.StackId, e.Word, ReplacementEngine.ChooseOptions(e.Word),
            $"{Cards.Get(run.DefId).Name}: choose a {(e.Word == "color" ? "color" : "creature type")} (608.2d)");
        return false;
    }

    private SubmitResult SubmitChooseWord(ChooseWordRequest req, ChooseWordResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Effect.Effect != CardEffect.ChooseWord || ec.Player != req.PlayerIndex) return SubmitResult.Fail("No matching choice in progress (stale request).");
        if (resp.Choice == null || !ReplacementEngine.ChooseOptions(ec.Effect.Word).Contains(resp.Choice))
            return SubmitResult.Fail($"'{resp.Choice}' is not a {(ec.Effect.Word == "color" ? "color" : "creature type")} you can choose.");
        _effectChoice = null;
        Pending = null;
        // The rest of the list runs with the answer (608.2c): the staged tail is this run's own remainder.
        var next = ec.Next is AbilityEffectsTail t
            ? t with { Run = ec.Effect.Word == "color" ? t.Run with { ChosenColor = resp.Choice } : t.Run with { ChosenType = resp.Choice } } : ec.Next;
        RunTail(next, null);
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>An effect with its `{"chosen": kind}` references replaced by the run's words: in its group, its amounts and a protection
    /// keyword. A word not chosen stays a placeholder, which matches nothing; protection from it is not granted.</summary>
    private AbilityEffect BindChosenWords(AbilityRun run, AbilityEffect e)
    {
        const string prot = Keywords.ProtectionPrefix + Selectors.ChosenPrefix + "color";
        if (run.ChosenColor == null && run.ChosenType == null || (TestE8bAblation & E8bAblation.WordUnbound) != 0) return e;
        ComputedAmount? A(ComputedAmount? a) => a?.Of is { } s ? a with { Of = Selectors.BindChosen(s, run.ChosenType, run.ChosenColor) } : a;
        if (e.Amount?.Of != null || e.PowerAmount?.Of != null || e.ToughnessAmount?.Of != null)
            e = e with { Amount = A(e.Amount), PowerAmount = A(e.PowerAmount), ToughnessAmount = A(e.ToughnessAmount) };
        if (e.Keyword == prot && run.ChosenColor is { } c)
            e = e with { Keyword = Keywords.ProtectionPrefix + c, Keywords = ImmutableArray.Create(Keywords.ProtectionPrefix + c) };
        if (e.GroupSelector is { } g && g.Contains("\"chosen\"", StringComparison.Ordinal)) e = e with { GroupSelector = BindJson(g, run) };
        return e;
    }

    private static string BindJson(string selector, AbilityRun run)
    {
        var o = System.Text.Json.Nodes.JsonNode.Parse(selector)!.AsObject();
        foreach (var f in new[] { "subtypes", "anySubtypes", "colors", "anyColors" })
            if (o[f] is System.Text.Json.Nodes.JsonArray a)
                for (int i = 0; i < a.Count; i++)
                    if (a[i] is System.Text.Json.Nodes.JsonObject r && (string?)r["chosen"] is string k && (k == "color" ? run.ChosenColor : run.ChosenType) is string w) a[i] = w;
        return o.ToJsonString();
    }
}
