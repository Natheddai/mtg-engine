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

    /// <summary>`pay` as built (118.12): an optional payment of a fixed amount of mana, once in a list.</summary>
    internal static AbilityEffect? PayOf(JsonElement e, out string? why)
    {
        why = null;
        string mana = e.TryGetProperty("mana", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString()! : "";
        if (!(e.TryGetProperty("optional", out var o) && o.ValueKind == JsonValueKind.True)) why = "pay without 'optional' not implemented"; // "unless you pay" and forced payments
        else if (!System.Text.RegularExpressions.Regex.IsMatch(mana, PayPattern)) why = $"pay '{mana}' not implemented (generic or coloured mana, more than none)";
        return why != null ? null : new AbilityEffect(CardEffect.PayMana, 0, 0, "", "you", null, mana);
    }
    internal const string PayPattern = "^\\{[1-9][0-9]?\\}$|^(\\{[1-9][0-9]?\\})?(\\{[WUBRGC]\\})+$";
    internal static bool PaysTwice(JsonElement effects)
        => effects.EnumerateArray().Count(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "pay") > 1;

    /// <summary>`reflexive` as built in a list (603.12): "when you do, attach this to that permanent": `when` is exactly {paid: true}; the ability is
    /// one attach of the source to the trigger object, neither optional nor conditional.</summary>
    internal static AbilityEffect? WhenPaidOf(JsonElement e, out string? why)
    {
        static bool Keys(JsonElement o, params string[] ks) => o.ValueKind == JsonValueKind.Object && o.EnumerateObject().Count() == ks.Length && ks.All(k => o.TryGetProperty(k, out _));
        static bool Is(JsonElement o, string k, string v) => o.GetProperty(k).ValueKind == JsonValueKind.String && o.GetProperty(k).GetString() == v;
        why = null;
        if (AttachCreated.Is(e)) return AttachCreated.Of(e, out why); // D105
        if (Keys(e, "node", "when", "ability") && e.GetProperty("when") is var w && Keys(w, "paid") && w.GetProperty("paid").ValueKind == JsonValueKind.True
            && e.GetProperty("ability") is var ab && Keys(ab, "effects") && ab.GetProperty("effects") is { ValueKind: JsonValueKind.Array } fx && fx.GetArrayLength() == 1
            && fx[0] is var at && Keys(at, "node", "attachment", "to") && Is(at, "node", "attach")
            && Keys(at.GetProperty("attachment"), "self") && at.GetProperty("attachment").GetProperty("self").ValueKind == JsonValueKind.True
            && at.GetProperty("to") is var to && Keys(to, "of", "ref") && Is(to, "of", "permanent") && Is(to, "ref", "triggerObject"))
            return new AbilityEffect(CardEffect.WhenPaid, 0, 0, "", null, null, "triggerObject", Reflexive: new AbilityEffect(CardEffect.AttachSourceTo, 0, 0, "", null, null, "triggerObject"));
        why = "reflexive ability not implemented in this shape (in a list: when {paid: true}, attach this to the trigger object)";
        return null;
    }
    /// <summary>A "when you do" with no payment before it in its list.</summary>
    internal static bool WhenPaidUnpaid(JsonElement effects)
    {
        bool paid = false;
        foreach (var e in effects.EnumerateArray())
        {
            string? n = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("node", out var nn) && nn.ValueKind == JsonValueKind.String ? nn.GetString() : null;
            if (n == "pay") paid = true; else if (n == "reflexive" && !paid && !AttachCreated.Is(e)) return true;
        }
        return false;
    }

    internal const int MaxPutBack = 20;
    /// <summary>"Put N cards from your hand on top of your library in any order" (401.4), as written: no other field.</summary>
    internal static bool IsPutBack(JsonElement e)
    {
        static bool Is(JsonElement o, string k, string v) => o.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String && x.GetString() == v;
        return e.ValueKind == JsonValueKind.Object && e.EnumerateObject().Count() == 4 && Is(e, "node", "moveZone") && Is(e, "destination", "libraryTop")
            && e.TryGetProperty("count", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int n) && n is >= 1 and <= MaxPutBack
            && e.TryGetProperty("target", out var t) && t.ValueKind == JsonValueKind.Object && t.EnumerateObject().Count() == 4
            && Is(t, "of", "card") && Is(t, "zone", "hand") && Is(t, "mode", "chosen") && Is(t, "controller", "you");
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

/// <summary>E8b (118.12): a payment during resolution after its staged sources (605.3b): the mana from the live pool, then Next.</summary>
/// Choice: who pays, and what happens if it turns out that they can't.
internal sealed record ResolutionPayTail(PendingEffectChoice Choice, ManaCost Cost, Dictionary<ManaColor, int>? GenericFrom) : PayTail(Choice.Player);

/// <summary>E8b: look at the top cards, pay as it resolves, choose a colour or a creature type. Every pause stages the run and what follows
/// (I18); every answer is a logged decision (I8). No per-card code (I9).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (BatchE8bTests): the chosen word is dropped (references stay unbound and match nothing); a spell list's
    /// counter on its target creature (row 6) puts nothing.</summary>
    [Flags] internal enum E8bAblation { None = 0, WordUnbound = 1, NoSpellListCounter = 2, LookNothingTaken = 4, LookRestStays = 8, EntryChoiceUnread = 16, PayNothing = 32, LifelinkUnseen = 64, GainPerDamage = 128, LifeEventUnseen = 256, ReflexiveUnpaid = 512, NoReflexive = 1024, PutBackUnordered = 2048 }
    internal E8bAblation TestE8bAblation { get; set; }

    // ------------------------------------------------------------------ choose a word (608.2d)
    private bool RunChooseWord(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = run.Controller;
        if (!State.Players[p].IsAlive) return RunTail(next, null); // INT-11: nobody chooses; later references match nothing
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new ChooseWordRequest(NextReq(), p, run.StackId, e.Word, ReplacementEngine.ChooseOptions(e.Word),
            $"{Cards.Get(run.DefId).Name}: choose a {(e.Word == "color" ? "color" : "creature type")} (608.2d)") { DefinitionId = run.DefId };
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
        if (e.Effect == CardEffect.AddMana && e.Amount?.Of is { } mof) e = e with { Amount = e.Amount with { Of = BoundToSource(mof, run.SourceId) } }; // E10 (607.2d): the type its land chose as it entered
        if (run.ChosenColor == null && run.ChosenType == null || (TestE8bAblation & E8bAblation.WordUnbound) != 0) return e;
        ComputedAmount? A(ComputedAmount? a) => a?.Of is { } s ? a with { Of = Selectors.BindChosen(s, run.ChosenType, run.ChosenColor) } : a;
        if (e.Amount?.Of != null || e.PowerAmount?.Of != null || e.ToughnessAmount?.Of != null)
            e = e with { Amount = A(e.Amount), PowerAmount = A(e.PowerAmount), ToughnessAmount = A(e.ToughnessAmount) };
        if (e.Keyword == prot && run.ChosenColor is { } c)
            e = e with { Keyword = Keywords.ProtectionPrefix + c, Keywords = ImmutableArray.Create(Keywords.ProtectionPrefix + c) };
        if (e.GroupSelector is { } g && g.Contains("\"chosen\"", StringComparison.Ordinal)) e = e with { GroupSelector = BindJson(g, run) };
        return e;
    }

    // ------------------------------------------------------------------ pay as it resolves (118.12, 608.2g)
    /// <summary>The payment's next question, or its commit: sources when the pool can't pay (605.3a), then how to pay when there is more than one
    /// way. Nothing is committed before the last answer. No way left to pay: it counts as declined (118.3, INT-49).</summary>
    private bool AskResolutionPay(PendingEffectChoice st)
    {
        if (st.Effect.Word == PayX) return AskPayX(st); // D103 (107.3f)
        int p = st.Player;
        var cost = ManaCost.Parse(st.Effect.Word);
        var live = State.Players[p].Mana;
        _effectChoice = st;
        if (st.Sources == null && !live.CanPay(cost))
        {
            if (SourcesRequest(p, cost, null, null, st.Run.SourceId, null) is not { } sr) { _effectChoice = null; Pending = null; return DeclinePayment(st); }
            Pending = sr with { Cancelable = false, SourceStackId = st.Run.StackId };
            return false;
        }
        var pool = Projected(live, st.Sources, p);
        var allocs = ManaAllocations(pool, cost);
        if (allocs.Length > 1)
        {
            Pending = new AbilityManaPaymentRequest(NextReq(), p, st.Run.SourceId, -1, cost, pool, allocs) { SourceStackId = st.Run.StackId };
            return false;
        }
        return CommitResolutionPay(st, cost, allocs.Length == 1 ? allocs[0] : null);
    }

    private bool CommitResolutionPay(PendingEffectChoice st, ManaCost cost, ManaAllocation? how)
    {
        _effectChoice = null;
        Pending = null;
        return PayWithSources(st.Player, st.Sources ?? ImmutableArray<ManaSourceOption>.Empty, new ResolutionPayTail(st, cost, how?.ToGenericFromOrRule()));
    }

    private bool RunResolutionPay(ResolutionPayTail t)
    {
        var next = t.Choice.Next;
        if ((TestE8bAblation & E8bAblation.PayNothing) != 0) return RunTail(next, null);
        int p = t.Choice.Player;
        // 800.4a: a sacrificed source can wait on a replacement choice (616.1); someone who left meanwhile may be the payer, or have taken a source.
        if (!State.Players[p].IsAlive) return DeclinePayment(t.Choice);
        if (State.Players[p].Mana.Pay(t.Cost, t.GenericFrom, null, null, SpendRank(p, null)) is not { } paid)
            return MayFallShort(t) ? DeclinePayment(t.Choice)
                : throw new InvalidOperationException($"payment {t.Cost} unpayable at commit (checked at choice time)");
        Append(new ManaPoolSetEvent(0, p, paid.After, default, paid.Spent.IsDefaultOrEmpty ? default : paid.Spent));
        return RunTail(next is AbilityEffectsTail n ? n with { Run = n.Run with { PaidSeq = _log[^1].Seq } } : next, null);
    }

    /// <summary>603.12, 603.12a ("when you do"): if this resolution's payment was made, the reflexive ability triggers once, now, citing the payment
    /// and carrying the object the outer trigger saw; not paid: nothing.</summary>
    private void RunWhenPaid(AbilityRun run, AbilityEffect e)
    {
        int? cause = run.PaidSeq ?? ((TestE8bAblation & E8bAblation.ReflexiveUnpaid) != 0 ? 0 : null);
        if (cause is not int seq || e.Reflexive is not { } r || (TestE8bAblation & E8bAblation.NoReflexive) != 0) return;
        if (r.Word == DefendingPlayerWord) r = r with { TargetPlayers = ImmutableArray.Create(DefendingPlayerOf(run.SourceId) ?? -1) }; // E9b (508.5)
        QueueReflexive(run.Controller, Cards.Get(run.DefId), run.SourceId, r, run.TriggerObject, seq, e.ReflexiveTargetSpec);
    }

    // map: effect reflexive
    /// <summary>603.12, 603.3 (W3): the one way a reflexive ability is queued (I7): it goes on the stack the next time a player would get priority.</summary>
    private void QueueReflexive(int controller, CardDefinition def, int sourceId, AbilityEffect r, int? triggerObject, int triggeringSeq, string? targetSpec)
    {
        var lki = State.Objects.TryGetValue(sourceId, out var so) ? EffectHooks.LastKnownOf(so, State, Cards) : FallbackLKI(def.Id, controller);
        QueueTrigger(controller, def.Id, sourceId, $"{def.Name} reflexive", r.Effect, 0, triggeringSeq, lki, null, pump: r with { TriggerObject = triggerObject }, targetSpec: targetSpec, reflexive: true); // 603.2d: Bifur doesn't double it
    }

    /// <summary>The staged remainder with the payment counted as declined ("if you do" / "when you do" then don't happen).</summary>
    private bool DeclinePayment(PendingEffectChoice st)
        => st.Effect.Unless != null ? RunUnpaid(st) : RunTail(st.Next is AbilityEffectsTail t ? t with { Run = t.Run with { LastOptionalDeclined = true } } : st.Next, null);

    private SubmitResult SubmitResolutionSources(ManaSourcesRequest req, ManaSourcesResponse resp)
    {
        if (_effectChoice is not { } st || !IsPayment(st.Effect) || st.Run.StackId != req.SourceStackId) return SubmitResult.Fail("No matching payment in progress (stale mana-source request).");
        if (CheckSourcesAnswer(req, resp, null, null, out _) is string why) return SubmitResult.Fail(why);
        AskResolutionPay(st with { Sources = ChosenOptions(req, resp) });
        return AfterResolutionPay();
    }

    private SubmitResult SubmitResolutionMana(AbilityManaPaymentRequest req, AbilityManaPaymentResponse resp)
    {
        if (_effectChoice is not { } st || !IsPayment(st.Effect) || st.Run.StackId != req.SourceStackId) return SubmitResult.Fail("No matching payment in progress (stale mana request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        CommitResolutionPay(st, req.Cost, req.Options[resp.OptionIndex]);
        return AfterResolutionPay();
    }

    private SubmitResult AfterResolutionPay()
    {
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>800.4a (W1): another player left while the payment is pending. Same sources: the same question; else it is asked again from live
    /// state, or counts as declined when nothing can pay any more. True when the staged tail ran.</summary>
    private bool RecheckResolutionPayAfterLeave(DecisionRequest? asked)
    {
        var st = _effectChoice!;
        if (st.Effect.Word == PayX) return AskPayX(st, asked) || Pending == null; // D103: the most that can be paid now
        bool stale = asked is ManaSourcesRequest ms ? !SourceOptions(PaymentSources(st.Player, null, null, null)).SequenceEqual(ms.Options) : !StagedSourcesLive(st.Player, st.Sources, null, null, null);
        if (!stale) { Pending = asked; return false; }
        if (!AffordableWithSources(st.Player, ManaCost.Parse(st.Effect.Word), null)) { _effectChoice = null; Pending = null; DeclinePayment(st); return true; }
        AskResolutionPay(st with { Sources = null });
        return Pending == null;
    }

    // ------------------------------------------------------------------ put cards from your hand on top (401.4)
    /// <summary>As many as there are (609.3), chosen as the effect is reached; asked when there is a choice of cards or of their order.</summary>
    private bool RunPutBack(PendingEffectChoice st, DecisionRequest? asked = null)
    {
        var pl = State.Players[st.Player];
        int n = Math.Min(st.Effect.Value, pl.Hand.Length);
        _effectChoice = null; Pending = null;
        if (!pl.IsAlive || n == 0) return RunTail(st.Next, null);
        if (n == 1 && pl.Hand.Length == 1) return PutBack(pl.Hand, st);
        _effectChoice = st;
        Pending = asked is ChooseObjectsRequest cq && cq.Options.SequenceEqual(pl.Hand) ? cq : new ChooseObjectsRequest(NextReq(), st.Player, st.Run.SourceId, n, pl.Hand,
            $"{Cards.Get(st.Run.DefId).Name}: put {n} card{(n == 1 ? "" : "s")} from your hand on top of your library, the first chosen on top (401.4).") { Ordered = true };
        return false;
    }

    /// <summary>The last chosen moves first, so the first chosen ends on top; each move is routed (I6).</summary>
    private bool PutBack(ImmutableArray<int> chosen, PendingEffectChoice st)
    {
        int? cause = st.Run.StackId < 0 ? null : st.Run.StackId;
        ContinueMoves(((TestE8bAblation & E8bAblation.PutBackUnordered) != 0 ? chosen : chosen.Reverse()).Select(id => new MoveIntent(id, Zone.Library, cause, "put on top of library", null, false, true, null)).ToImmutableArray(), st.Next);
        return !Paused() && Pending == null;
    }

    // ------------------------------------------------------------------ "whenever you gain life" (119.9)
    /// <summary>A committed life change that raised the total is one life-gain event, however much (119.9).</summary>
    private void DetectLifeChange(LifeChangedEvent e, GameState before)
    {
        if (e.NewLife > before.Players[e.PlayerIndex].Life && (TestE8bAblation & E8bAblation.LifeEventUnseen) == 0) DetectLifeGain(e.PlayerIndex, e.Seq);
    }

    /// <summary>702.15e: each source with lifelink causes its own life-gain event; one source's simultaneous damage to several recipients is one
    /// (Dawn of Hope, Wizards ruling 2023-09-01). The gain rides on the damage events, so no LifeChangedEvent reports it too.</summary>
    private void DetectLifelinkGains(List<DamageDealtEvent> members)
    {
        if ((TestE8bAblation & E8bAblation.LifelinkUnseen) != 0) return;
        foreach (var g in members.Where(d => d.LifeGained > 0).GroupBy(d => (d.SourceObjectId, d.SourceController)))
            foreach (var d in (TestE8bAblation & E8bAblation.GainPerDamage) != 0 ? g.ToList() : g.Take(1).ToList())
                if (State.Players[g.Key.SourceController].IsAlive) DetectLifeGain(g.Key.SourceController, d.Seq);
    }

    private void DetectLifeGain(int player, int seq)
    {
        foreach (var id in TokenGroups.MayWatch(State, Cards, TriggerEvent.GainsLife))
        {
            if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            int ctl = Ctl(o, StoredCtl.Triggers); // I23
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
                if (tr.Source == null && tr.Event == TriggerEvent.GainsLife && (tr.Scope == "each" || ctl == player))
                    QueueTrigger(ctl, def.Id, id, $"{def.Name} gains life", tr.Effect, tr.EffectValue, seq, EffectHooks.LastKnownOf(o, State, Cards),
                        tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander,
                        search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
        }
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
        if (e.Take != null) return RunRevealAndChoose(run, e, next); // D96
        var (cards, eligible) = LookNow(run, e);
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new LibraryLookRequest(NextReq(), p, run.SourceId, e.Value, cards, eligible, 1, e.Word == "topOrGraveyard",
            Hideaway.Hides(e) ? $"{Cards.Get(run.DefId).Name}: look at the top {(e.Value == 1 ? "card" : e.Value + " cards")} of your library and exile one face down (702.75a)" :
            $"{Cards.Get(run.DefId).Name}: look at the top {(e.Value == 1 ? "card" : e.Value + " cards")} of your library (701.20e)") { CardDefinitions = DefinitionsOf(cards), Least = Hideaway.Hides(e) ? 1 : 0, FaceDown = Hideaway.Hides(e) };
        return false;
    }

    private SubmitResult SubmitLibraryLook(LibraryLookRequest req, LibraryLookResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Effect.Effect != CardEffect.LookTop || ec.Player != req.PlayerIndex) return SubmitResult.Fail("No matching look in progress (stale request).");
        if (ec.Effect.Take != null) return SubmitRevealAndChoose(ec, req, resp);
        var (cards, eligible) = LookNow(ec.Run, ec.Effect);
        var take = resp.Take.IsDefault ? ImmutableArray<int>.Empty : resp.Take;
        var gy = resp.ToGraveyard.IsDefault ? ImmutableArray<int>.Empty : resp.ToGraveyard;
        if (take.Length > 1) return SubmitResult.Fail("You may take at most 1 card.");
        bool hides = Hideaway.Hides(ec.Effect); // D110: exactly one, unseen by the others
        if (hides && take.Length != 1) return SubmitResult.Fail("Exile exactly 1 of these cards (702.75a).");
        foreach (int id in take) if (!eligible.Contains(id)) return SubmitResult.Fail($"Card #{id} is not one you can take.");
        if (!gy.IsEmpty && ec.Effect.Word != "topOrGraveyard") return SubmitResult.Fail("This effect puts no looked-at card into your graveyard.");
        if (gy.Distinct().Count() != gy.Length || gy.Any(id => !cards.Contains(id) || take.Contains(id))) return SubmitResult.Fail("Only looked-at cards you don't take can go to your graveyard, each once.");
        _effectChoice = null;
        Pending = null;
        if ((TestE8bAblation & E8bAblation.LookNothingTaken) != 0) take = ImmutableArray<int>.Empty;
        int? cause = ec.Run.StackId < 0 ? null : ec.Run.StackId;
        if (!take.IsEmpty && !hides) Append(new CardsRevealedEvent(0, ec.Player, take, cause)); // 701.20a: revealed, then put into the hand
        MoveIntent M(int id, Zone z, string why) => new(id, z, cause, why, null, false, false, null);
        ReplacementTail then = new LookRestTail(ec.Run, ec.Effect, cards.Where(id => !take.Contains(id) && !gy.Contains(id)).ToImmutableArray(), ec.Next);
        ContinueMoves(take.Select(id => hides ? M(id, Zone.Exile, "exiled face down") : M(id, Zone.Hand, "put into hand")).Concat(gy.Select(id => M(id, Zone.Graveyard, "put into graveyard"))).ToImmutableArray(),
            hides ? new HideTail(ec.Run, take, then) : then);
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
