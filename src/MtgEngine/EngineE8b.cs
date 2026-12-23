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
    internal static string? UnboundChosen(JsonElement effects, string kind)
    {
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in effects.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            if (TargetRef(e)) return "a chosen word in a target's selector not implemented"; // targets are chosen before the list runs (601.2c, 603.3d)
            // a triggered look reads the source's entry choice when the list has none (607.2d)
            if (kind == "triggered" && e.TryGetProperty("node", out var ln) && ln.ValueKind == JsonValueKind.String && ln.GetString() == "lookTop") continue;
            foreach (var k in Refs(e)) if (!bound.Contains(k)) return $"a chosen {k} with no earlier 'choose' of it in the same effect list not implemented";
            if (e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "choose"
                && e.TryGetProperty("choice", out var c) && c.ValueKind == JsonValueKind.String && !bound.Add(c.GetString()!))
                return $"choosing a {c.GetString()} twice in one effect list not implemented";
        }
        return null;
    }

    /// <summary>607.2d: a card that chooses a word as it enters and chooses the same kind again in one of its effect lists: which of the two a
    /// `{"chosen": kind}` means would be ambiguous. An ability inside an effect (a token's, a granted one) has its own source. Null: no conflict.</summary>
    internal static string? ChosenOnEntryToo(JsonElement card)
    {
        if (card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("abilities", out var abs) || abs.ValueKind != JsonValueKind.Array) return null;
        static string? S(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var entry = abs.EnumerateArray().Where(a => S(a, "kind") == "replacement" && a.TryGetProperty("instead", out var i) && S(i, "node") == "choose")
            .Select(a => S(a.GetProperty("instead"), "choose")).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (entry.Count == 0) return null;
        IEnumerable<string> Listed(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Object => (S(e, "node") == "choose" && S(e, "choice") is string k ? new[] { k } : Array.Empty<string>())
                .Concat(e.EnumerateObject().Where(p => p.Name is not ("abilities" or "ability")).SelectMany(p => Listed(p.Value))),
            JsonValueKind.Array => e.EnumerateArray().SelectMany(Listed),
            _ => Array.Empty<string>(),
        };
        return Listed(abs).Concat(Listed(card)).FirstOrDefault(entry.Contains) is string twice
            ? $"choosing a {twice} both as the card enters and in an effect list not implemented" : null;
    }

    internal static readonly string[] LookRests = { "bottomRandom", "top", "topOrGraveyard" };
    /// <summary>`lookTop` as built: at most one card taken; with "top" / "topOrGraveyard" the look is at one card.</summary>
    internal static AbilityEffect? LookTopOf(JsonElement e, out string? why)
    {
        why = null;
        int count = e.GetProperty("count").GetInt32(); string rest = e.GetProperty("rest").GetString()!;
        var take = e.GetProperty("take"); var filter = take.GetProperty("filter");
        if (take.GetProperty("upTo").GetInt32() > 1) why = "lookTop taking more than one card not implemented";
        else if (rest != "bottomRandom" && count > 1) why = $"lookTop with rest '{rest}' and more than one card not implemented";
        else if (!(filter.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "card")) why = "a lookTop filter needs of: card";
        return why != null ? null : new AbilityEffect(CardEffect.LookTop, count, 0, "", "you", null, rest, GroupSelector: filter.GetRawText());
    }
    private static bool TargetRef(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String && m.GetString() == "target" ? Refs(e).Any()
            : e.EnumerateObject().Any(p => p.Name is not ("abilities" or "ability") && TargetRef(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Any(TargetRef),
        _ => false,
    };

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

/// <summary>E8b: after the taken card's move: what happens to the looked-at cards that are still in the library.</summary>
internal sealed record LookRestTail(AbilityRun Run, AbilityEffect Effect, ImmutableArray<int> Rest, ReplacementTail Inner) : ReplacementTail;

/// <summary>E8b: look at the top cards, pay as it resolves, choose a colour or a creature type. Every pause stages the run and what follows
/// (I18); every answer is a logged decision (I8). No per-card code (I9).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (BatchE8bTests): the chosen word is dropped (references stay unbound and match nothing); a spell list's
    /// counter on its target creature (row 6) puts nothing.</summary>
    [Flags] internal enum E8bAblation { None = 0, WordUnbound = 1, NoSpellListCounter = 2, LookNothingTaken = 4, LookRestStays = 8, EntryChoiceUnread = 16 }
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

    // ------------------------------------------------------------------ look at the top cards (701.20e)
    /// <summary>607.2d, 608.2h (W4): the word the source chose as it entered: from the permanent, or, if it is gone, from its logged entry event (a
    /// sandbox reads only its own suffix, D67). Not found: no choice, which matches nothing.</summary>
    private (string? Type, string? Color) EntryChoiceOf(int sourceId)
    {
        if ((TestE8bAblation & E8bAblation.EntryChoiceUnread) != 0) return (null, null);
        if (State.Objects.TryGetValue(sourceId, out var o)) return (o.ChosenType, o.ChosenColor);
        for (int k = _log.Count - 1; k >= SandboxLogFloor; k--)
            if ((_log[k] is ObjectMovedZoneEvent m && m.NewObject.Id == sourceId ? m.NewObject : _log[k] is TokenCreatedEvent t && t.Token.Id == sourceId ? t.Token : null) is { } e)
                return (e.ChosenType, e.ChosenColor);
        return (null, null);
    }

    /// <summary>The looked-at cards now and which of them may be taken (I18: read at the question and again at the answer).</summary>
    private (ImmutableArray<int> Cards, ImmutableArray<int> Eligible) LookNow(AbilityRun run, AbilityEffect e)
    {
        var cards = State.Players[run.Controller].Library.Take(e.Value).ToImmutableArray();
        string g = e.GroupSelector!;
        if (g.Contains("\"chosen\"", StringComparison.Ordinal))
        {
            var (type, color) = EntryChoiceOf(run.SourceId);
            g = BindJson(g, run with { ChosenType = run.ChosenType ?? type, ChosenColor = run.ChosenColor ?? color });
        }
        return (cards, LibraryMatches(EffectHooks.ParseSelectorCached(g), cards, run.Controller));
    }

    private bool RunLookTop(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = run.Controller;
        if (!State.Players[p].IsAlive || State.Players[p].Library.IsEmpty) return RunTail(next, null); // INT-11; 609.3: nothing to look at
        var (cards, eligible) = LookNow(run, e);
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new LibraryLookRequest(NextReq(), p, run.SourceId, e.Value, cards, eligible, 1, e.Word == "topOrGraveyard",
            $"{Cards.Get(run.DefId).Name}: look at the top {(e.Value == 1 ? "card" : e.Value + " cards")} of your library (701.20e)") { CardDefinitions = DefinitionsOf(cards) };
        return false;
    }

    private SubmitResult SubmitLibraryLook(LibraryLookRequest req, LibraryLookResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Effect.Effect != CardEffect.LookTop || ec.Player != req.PlayerIndex) return SubmitResult.Fail("No matching look in progress (stale request).");
        var (cards, eligible) = LookNow(ec.Run, ec.Effect);
        var take = resp.Take.IsDefault ? ImmutableArray<int>.Empty : resp.Take;
        var gy = resp.ToGraveyard.IsDefault ? ImmutableArray<int>.Empty : resp.ToGraveyard;
        if (take.Length > 1) return SubmitResult.Fail("You may take at most 1 card.");
        foreach (int id in take) if (!eligible.Contains(id)) return SubmitResult.Fail($"Card #{id} is not one you can take.");
        if (!gy.IsEmpty && ec.Effect.Word != "topOrGraveyard") return SubmitResult.Fail("This effect puts no looked-at card into your graveyard.");
        if (gy.Distinct().Count() != gy.Length || gy.Any(id => !cards.Contains(id) || take.Contains(id))) return SubmitResult.Fail("Only looked-at cards you don't take can go to your graveyard, each once.");
        _effectChoice = null;
        Pending = null;
        if ((TestE8bAblation & E8bAblation.LookNothingTaken) != 0) take = ImmutableArray<int>.Empty;
        int? cause = ec.Run.StackId < 0 ? null : ec.Run.StackId;
        if (!take.IsEmpty) Append(new CardsRevealedEvent(0, ec.Player, take, cause)); // 701.20a: revealed, then put into the hand
        MoveIntent M(int id, Zone z, string why) => new(id, z, cause, why, null, false, false, null);
        ContinueMoves(take.Select(id => M(id, Zone.Hand, "put into hand")).Concat(gy.Select(id => M(id, Zone.Graveyard, "put into graveyard"))).ToImmutableArray(),
            new LookRestTail(ec.Run, ec.Effect, cards.Where(id => !take.Contains(id) && !gy.Contains(id)).ToImmutableArray(), ec.Next));
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    private bool RunLookRest(LookRestTail t)
    {
        int p = t.Run.Controller;
        if (t.Effect.Word == "bottomRandom" && State.Players[p].IsAlive && (TestE8bAblation & E8bAblation.LookRestStays) == 0)
        {
            var rest = t.Rest.Where(State.Players[p].Library.Contains).ToImmutableArray(); // I18: still there
            if (!rest.IsEmpty)
            {
                var (order, rng) = State.Rng.Shuffle(rest);
                Append(new LibraryBottomedEvent(0, p, order, rng.S)); // I8: the order is stated; the library isn't shuffled (701.24a)
            }
        }
        return RunTail(t.Inner, null);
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
