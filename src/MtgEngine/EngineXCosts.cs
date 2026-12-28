// {X} costs (107.3a-b, 107.3g, 601.2b, 602.2b; DECISIONS D96; walkthrough ENGINE-2026-12-24-x-costs-walkthrough). X is asked after the way to pay and before
// the targets, kept in CastChoices.X (a spell's or an ability's stack item, its event, every copy), and read from there: never from the card or the
// mana spent. Costs is the only place that turns {X} into mana. Also here: reveal the top cards, then choose from among them (701.20a).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>`lookTop` that reveals and chooses (manifest abilityShapes `revealChoose`). Each: a card filter for each "a [filter] card", at most one card for
/// each; Least: how many must be taken if that many can be; OrBattlefield: when it holds, the taken cards may go onto the battlefield instead.</summary>
public sealed record LookTake(ImmutableArray<string> Each, int Least, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EffectCondition? OrBattlefield = null)
{
    /// <summary>D103: "put all [filter] and [filter] cards from among them into your hand": every card that matches one of them; nothing is chosen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool All { get; init; }
}

/// <summary>Where the amount X may stand (manifest `v06.xAmounts`): in the spell of a card with {X} in its mana cost, or in an activated ability with {X}
/// in its own cost (107.3i-k). Anywhere else on a card it is refused by name.</summary>
internal static class XAmounts
{
    internal const string Since = DslVocabulary.Batch11Since;
    internal const string Refused = "amount X in an effect whose own cost has no {X} (107.3i-k), or on a permanent's own entry or trigger (107.3m), not implemented";

    internal static bool IsX(JsonElement v) => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "x";
    private static bool Has(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Array => v.EnumerateArray().Any(Has),
        JsonValueKind.Object => IsX(v) || v.EnumerateObject().Any(p => Has(p.Value)),
        _ => false,
    };
    private static bool CostHasX(JsonElement o, string f) => o.TryGetProperty(f, out var c) && c.ValueKind == JsonValueKind.String && c.GetString()!.Contains("{X}", StringComparison.Ordinal);

    /// <summary>D102: "remove X [kind] counters": the count of a removeCounters cost is {kind: x}, exactly.</summary>
    internal const string CountersSince = DslVocabulary.Batch13Since;
    internal static bool IsPlainX(JsonElement v) => IsX(v) && v.EnumerateObject().Count() == 1;
    private static bool RemovesX(JsonElement c) => c.TryGetProperty("cost", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "removeCounters" && c.TryGetProperty("count", out var n) && IsPlainX(n);

    internal const string SymbolRefused = "{X} not implemented here (107.3): only in a card's mana cost and an activated ability's own mana cost";
    private static bool CostsHaveX(JsonElement a) => a.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array && cs.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.Object && (CostHasX(c, "amount") || RemovesX(c)));
    /// <summary>D103 (107.3f): a triggered ability with "you may pay {X}" among its effects: X is chosen as it resolves, and the rest of the ability reads it.</summary>
    internal const string PaymentSince = DslVocabulary.Batch13Since;
    private static bool PaysX(JsonElement a) => a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "triggered" && a.TryGetProperty("effects", out var ef) && ef.ValueKind == JsonValueKind.Array
        && ef.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "pay" && CostHasX(e, "mana"));
    private static bool Activated(JsonElement a) => a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "activated";
    /// <summary>{X} in the costs of anything but an activated ability (ward, equip).</summary>
    private static bool SymbolElsewhere(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Array => v.EnumerateArray().Any(SymbolElsewhere),
        JsonValueKind.Object => CostsHaveX(v) && !Activated(v) || v.EnumerateObject().Any(p => SymbolElsewhere(p.Value)),
        _ => false,
    };

    /// <summary>The refusal for a card (or a face, an Adventure, a token) that names X where nothing chose one, or null. Abilities and tokens inside an effect have
    /// their own costs, so X there is refused.</summary>
    internal static string? Misplaced(JsonElement card)
    {
        if (card.ValueKind != JsonValueKind.Object) return null;
        if (SymbolElsewhere(card)) return SymbolRefused;
        foreach (var p in card.EnumerateObject())
            if (p.Name == "spell" && CostHasX(card, "manaCost") ? Inner(p.Value) : p.Name == "abilities" && p.Value.ValueKind == JsonValueKind.Array ? p.Value.EnumerateArray().Any(InAbility)
                : p.Name is "adventure" or "faces" or "back" or Prepared.Layout ? Faces(p.Value) : Has(p.Value)) return Refused;
        return null;
        static bool Faces(JsonElement v) => v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Any(f => Misplaced(f) != null) : Misplaced(v) != null;
        static bool InAbility(JsonElement a) => a.ValueKind == JsonValueKind.Object && (Activated(a) && CostsHaveX(a) || PaysX(a)) ? Inner(a) : Has(a);
        static bool Inner(JsonElement v) => v.ValueKind switch // an ability or a token made by the effect is not this spell's X
        {
            JsonValueKind.Array => v.EnumerateArray().Any(Inner),
            JsonValueKind.Object => v.EnumerateObject().Any(p => p.Name is "abilities" or "ability" or "token" ? Has(p.Value) : Inner(p.Value)),
            _ => false,
        };
    }

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["kind"] = "x", ["symbol"] = "{X}", ["symbolInCostsOf"] = "activated", ["countersCost"] = new Dictionary<string, object> { ["cost"] = "removeCounters", ["field"] = "count", ["since"] = CountersSince },
        ["payment"] = new Dictionary<string, object> { ["kind"] = "triggered", ["node"] = "pay", ["field"] = "mana", ["since"] = PaymentSince }, ["owners"] = new[] { "spell", "activated" }, ["ownCosts"] = new[] { "abilities", "ability", "token" }, ["faces"] = new[] { "adventure", "back", "faces" },
    };
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (XCostTests): X is lost on the way to the stack; a copy forgets X; the taken cards move one by one.</summary>
    [Flags] internal enum XAblation { None = 0, LostInCast = 1, CopyForgets = 2, OneByOne = 4 }
    internal XAblation TestXAblation { get; set; }

    /// <summary>601.2c: the least and the most targets of a spell (or a mode) among <paramref name="options"/> legal ones.</summary>
    private static (int Least, int Most) TargetRange(CardDefinition view, int options, int? x)
        => !view.AnyNumberOfTargets ? (view.TargetsRequired, view.TargetsRequired) : (0, view.UpToTargets is { } u ? Math.Clamp(u.Kind == "number" ? u.Plus : Amounts.OfX(u, x), 0, options) : options);

    /// <summary>The greatest X whose cost can be paid. The total only grows with X, so: double until it can't be paid, then halve the gap. No second
    /// affordability rule: <paramref name="pays"/> is the one every cast or activation uses.</summary>
    private static int GreatestX(Func<int, bool> pays)
    {
        if (!pays(1)) return 0;
        int lo = 1, hi = 2;
        while (hi < 1 << 20 && pays(hi)) { lo = hi; hi *= 2; }
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (pays(mid)) lo = mid; else hi = mid; }
        return lo;
    }
    private static string XText(string name, int most, TapToPay? taps = null) => $"Choose X for {name}: 0 to {most}. Counted: the mana in your pool and what your lands and other simple mana sources can make{(taps == null ? "" : $", and the untapped {(taps.ForColour ? "creatures" : "artifacts")} you control, which can be tapped to help pay")}; make other mana first.";

    private ChooseXRequest CastXRequest(int player, int cardId, CardDefinition def)
    {
        bool Pays(int x, ImmutableArray<Target> targets) => CastAffordable(player, def, TotalCastCost(def, targets, player, cardId, x), out _, out _);
        // a reduction that depends on the target: the best legal target counts here; the target question refuses the others (D75)
        var best = !Costs.TargetDependentReduction(State, Cards, player, def) ? ImmutableArray<TargetOption>.Empty
            : (def.Modal is { } m ? _cast!.Modes!.Value.Select(i => m.Modes[i].Spell!) : new[] { def }).Where(v => v.NeedsTargets).SelectMany(v => LegalTargetOptions(v, player)).ToImmutableArray();
        int most = GreatestX(x => Pays(x, ImmutableArray<Target>.Empty) || best.Any(t => Pays(x, ImmutableArray.Create(new Target(t.Type, t.Id)))));
        return new ChooseXRequest(NextReq(), player, cardId, -1, 0, most, def.Cost!, XText(def.Name, most, TapRuleOf(def))) { Cancelable = true, SpellObjectId = cardId };
    }

    private ChooseXRequest AbilityXRequest(PendingActivation a, CardDefinition def, ActivatedDef ab)
    {
        var pool = PoolForAbility(a.Player, a.SourceObjectId); var src = PaymentSources(a.Player, PaymentExclude(a.SourceObjectId, ab), null, a.SourceObjectId);
        int? counters = ab.Costs.RemoveXKind is { } kind ? CountersOn(a.SourceObjectId, kind) : null; // D102 (118.3): no more than are there
        if (ab.Costs.Mana is not { X: > 0 }) return new ChooseXRequest(NextReq(), a.Player, a.SourceObjectId, a.AbilityIndex, 0, counters!.Value, ab.Costs.Mana ?? ManaCost.Zero,
            $"Choose X for {def.Name}: 0 to {counters}, the {(ab.Costs.RemoveXKind == "p1p1" ? "+1/+1" : ab.Costs.RemoveXKind)} counters on it that its cost removes.") { Cancelable = true };
        bool Pays(int x, ImmutableArray<Target> targets) => Feasible(pool, TotalAbilityCost(a.SourceObjectId, ab, targets, a.Player, x), src);
        var options = ab.TargetsRequired == 0 ? ImmutableArray<TargetOption>.Empty : LegalTargetOptions(AbilityAsSpell(def, ab, a.SourceObjectId), a.Player);
        int most = GreatestX(x => ab.TargetsRequired == 0 ? Pays(x, ImmutableArray<Target>.Empty) : options.Any(t => Pays(x, ImmutableArray.Create(new Target(t.Type, t.Id)))));
        if (counters is int c) most = Math.Min(most, c);
        return new ChooseXRequest(NextReq(), a.Player, a.SourceObjectId, a.AbilityIndex, 0, most, ab.Costs.Mana!, XText(def.Name, most)) { Cancelable = true };
    }

    private int CountersOn(int id, string kind) => State.Objects.TryGetValue(id, out var o) ? kind == "p1p1" ? o.PlusOneCounters : NamedCounters.CountOf(o, kind) : 0;
    /// <summary>D102: the ability with its X counters as a number, once X is chosen: from here on an ordinary counter cost.</summary>
    private static ActivatedDef WithXCounters(ActivatedDef ab, int? x) => x is not int n || ab.Costs.RemoveXKind is not { } kind ? ab
        : ab with { Costs = kind == "p1p1" ? ab.Costs with { RemoveXKind = null, RemoveP1P1 = n } : ab.Costs with { RemoveXKind = null, RemoveNamed = new NamedCounter(kind, n) } };

    // ------------------------------------------------------------------ "you may pay {X}" as an ability resolves (107.3f)
    /// <summary>The cost of a <c>pay</c> effect that is {X}: once X is chosen it is an ordinary payment of that much generic mana (PayingX).</summary>
    internal const string PayX = "{X}";

    /// <summary>107.3f, 118.3: X for a payment as an ability resolves, 0 to the most its controller can pay; the "you may" was answered yes. Not asked when only 0
    /// can be paid; that still counts as paid. A question that already stands is kept while the same X can be paid.</summary>
    private bool AskPayX(PendingEffectChoice st, DecisionRequest? asked = null)
    {
        _effectChoice = null; Pending = null;
        int most = GreatestX(x => AffordableWithSources(st.Player, ManaCost.Zero with { Generic = x }, null));
        if (most == 0) return AskResolutionPay(PayingX(st, 0));
        string name = Cards.Get(st.Run.DefId).Name;
        _effectChoice = st;
        Pending = asked is ChooseXRequest q && q.Most == most ? q : new ChooseXRequest(NextReq(), st.Player, st.Run.SourceId, -1, 0, most, ManaCost.Parse(PayX, allowX: true), XText(name, most)) { SourceStackId = st.Run.StackId };
        return false;
    }

    /// <summary>The payment with X chosen, and the rest of the ability reading that X.</summary>
    private static PendingEffectChoice PayingX(PendingEffectChoice st, int x)
        => st with { Effect = st.Effect with { Word = $"{{{x}}}" }, Run = st.Run with { X = x }, Next = st.Next is AbilityEffectsTail t ? t with { Run = t.Run with { X = x } } : st.Next };

    private SubmitResult SubmitX(ChooseXRequest req, ChooseXResponse resp)
    {
        if (resp.X < req.Least || resp.X > req.Most) return SubmitResult.Fail($"X must be {req.Least} to {req.Most}, not {resp.X}: more can't be paid (107.3a, 601.2h).");
        if (req.SourceStackId is int item) // D103 (107.3f): as an ability resolves
        {
            if (_effectChoice is not { Effect: { Effect: CardEffect.PayMana, Word: PayX } } st || st.Run.StackId != item || st.Player != req.PlayerIndex) return SubmitResult.Fail("No matching payment in progress (stale X request).");
            AskResolutionPay(PayingX(st, resp.X));
            return AfterResolutionPay();
        }
        if (req.SpellObjectId is int card)
        {
            if (_cast is not { } c || c.HandCardId != card) return SubmitResult.Fail("No matching cast in progress (stale X request).");
            _cast = c with { X = resp.X };
            return ContinueCastChoices(req.PlayerIndex, card, Cards.Get(c.DefinitionId));
        }
        if (_activation is not { } a || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex) return SubmitResult.Fail("No matching activation in progress (stale X request).");
        _activation = a with { X = resp.X };
        return ContinueActivationChoices();
    }

    // ------------------------------------------------------------------ reveal the top cards, choose from among them (701.20a, 608.2c-d)
    private const string RevealTakeKind = "exile"; // an ordinary several-objects-move group (603.2c, 603.6a)

    /// <summary>The revealed cards now, and for each filter the ones that match it (I18: read at the question and again at the answer).</summary>
    private (ImmutableArray<int> Cards, ImmutableArray<ImmutableArray<int>> Groups) RevealedNow(AbilityRun run, AbilityEffect e)
    {
        var cards = State.Players[run.Controller].Library.Take(e.Value).ToImmutableArray();
        return (cards, e.Take!.Each.Select(f => LibraryMatches(EffectHooks.ParseSelectorCached(f), cards, run.Controller)).ToImmutableArray());
    }
    /// <summary>Whether each card can be given a filter of its own that it matches ("a creature card and/or a land card": a card that is both fills one).</summary>
    private static bool EachFits(ImmutableArray<int> take, ImmutableArray<ImmutableArray<int>> groups, int at = 0, int used = 0)
        => at == take.Length || Enumerable.Range(0, groups.Length).Any(g => (used & 1 << g) == 0 && groups[g].Contains(take[at]) && EachFits(take, groups, at + 1, used | 1 << g));

    private bool RunRevealAndChoose(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var (cards, groups) = RevealedNow(run, e);
        if (cards.IsEmpty) return RunTail(next, null); // X plus something is never 0 here, but N times X is
        Append(new CardsRevealedEvent(0, run.Controller, cards, run.StackId < 0 ? null : run.StackId)); // 701.20a: all of them, to every player
        var eligible = cards.Where(id => groups.Any(g => g.Contains(id))).ToImmutableArray();
        if (e.Take!.All) return TakeRevealed(run, e, next, cards, eligible, false); // D103: all of them, no choice
        if (eligible.IsEmpty) return RunLookRest(new LookRestTail(run, e, cards, next)); // 609.3: nothing to choose
        bool either = e.Take!.OrBattlefield is { } c && EffectIfHolds(run, c);
        _effectChoice = new PendingEffectChoice(run, e, next, run.Controller);
        Pending = new LibraryLookRequest(NextReq(), run.Controller, run.SourceId, e.Value, cards, eligible, groups.Count(g => !g.IsEmpty), false,
            $"{Cards.Get(run.DefId).Name}: choose from among the revealed cards (701.20a)")
        { CardDefinitions = DefinitionsOf(cards), Groups = groups, Least = Math.Min(e.Take.Least, 1), Destinations = either ? ImmutableArray.Create("hand", "battlefield") : ImmutableArray.Create("hand") };
        return false;
    }

    private SubmitResult SubmitRevealAndChoose(PendingEffectChoice ec, LibraryLookRequest req, LibraryLookResponse resp)
    {
        var (cards, groups) = RevealedNow(ec.Run, ec.Effect);
        var take = resp.Take.IsDefault ? ImmutableArray<int>.Empty : resp.Take;
        if (!resp.ToGraveyard.IsDefaultOrEmpty) return SubmitResult.Fail("This effect puts no revealed card into your graveyard.");
        if (take.Distinct().Count() != take.Length) return SubmitResult.Fail("The same card can't be chosen twice.");
        if (take.Length < req.Least) return SubmitResult.Fail($"Choose at least {req.Least} card(s): the effect says to choose, not that you may (608.2c).");
        if (take.Length > groups.Length || !EachFits(take, groups)) return SubmitResult.Fail("Those cards can't be chosen together: at most one card for each kind the effect names, and one card counts for one kind only.");
        string to = resp.Destination ?? req.Destinations!.Value[0];
        if (!req.Destinations!.Value.Contains(to)) return SubmitResult.Fail($"The chosen cards can't go to '{to}': {string.Join(" or ", req.Destinations.Value)}, all together.");
        _effectChoice = null;
        Pending = null;
        TakeRevealed(ec.Run, ec.Effect, ec.Next, cards, take, to == "battlefield");
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>The taken cards move together (I5, I6), then the rest of the revealed ones go where the effect says. False: something waits.</summary>
    private bool TakeRevealed(AbilityRun run, AbilityEffect e, ReplacementTail next, ImmutableArray<int> cards, ImmutableArray<int> take, bool bf)
    {
        int? cause = run.StackId < 0 ? null : run.StackId;
        bool group = take.Length > 1 && _group == null && (TestXAblation & XAblation.OneByOne) == 0;
        ReplacementTail rest = new LookRestTail(run, e, cards.Where(id => !take.Contains(id)).ToImmutableArray(), next);
        if (group) { OpenGroup(RevealTakeKind, State, take.ToImmutableHashSet()); rest = new CloseGroupTail(RevealTakeKind, rest); }
        // 110.2a: under the control of the player who put them there; a land put there this way isn't played (305.4)
        ContinueMoves(take.Select(id => new MoveIntent(id, bf ? Zone.Battlefield : Zone.Hand, cause, bf ? "put onto the battlefield" : "put into hand", bf ? run.Controller : null, false, false, null)).ToImmutableArray(), rest);
        return !Paused() && Pending == null;
    }
}
