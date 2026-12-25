using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// 0.3.48 (ruling ENGINE-2026-12-18-batch6a-part2, walkthrough 2026-12-18-batch6a-part2 §2, §3, §6; D83): a spell's additional cost
// "discard N cards" (601.2b, 601.2f, 601.2h, 118.8), the effect "discard N cards" (701.9a-b) and an effect that chooses objects without
// targeting them ("return a land you control to its owner's hand", 608.2c). Each choice is a logged decision (I8); each card or
// permanent moves through the routed move (I6) and may pause (I18). No per-card code (I9).

namespace MtgEngine;

/// <summary>0.3.48 (D83): a resolving effect waiting for its player's choice (a DiscardRequest with a Reason, or a ChooseObjectsRequest):
/// the run, the effect, what follows. Engine memory only, like PendingSourceChoice; the options are recomputed at the answer (I18).</summary>
internal sealed record PendingEffectChoice(AbilityRun Run, AbilityEffect Effect, ReplacementTail Next, int Player)
{
    /// <summary>E8b (605.3a): the mana sources chosen for a payment during resolution; null = none asked yet.</summary>
    public ImmutableArray<ManaSourceOption>? Sources { get; init; }
    /// <summary>D108 (EachPlayerChoice): the objects chosen so far, in order, and the players who have answered.</summary>
    public ImmutableArray<int> Chosen { get; init; } = ImmutableArray<int>.Empty;
    public ImmutableArray<int> Answered { get; init; } = ImmutableArray<int>.Empty;
    /// <summary>D109: for "allButChosen", the player each of <see cref="Chosen"/> was chosen for, in the same order.</summary>
    public ImmutableArray<int> ChosenFor { get; init; } = ImmutableArray<int>.Empty;
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (0.3.48): the spell's discard cost is chosen but never paid (the ruling's cost ablation).</summary>
    internal static bool TestSpellDiscardAblation;

    private PendingEffectChoice? _effectChoice; // 0.3.48: non-null iff Pending is an effect's DiscardRequest or a ChooseObjectsRequest

    /// <summary>Test/ValidateState accessor (0.3.48): the player whose effect choice (discard, choose objects) is pending, if any.</summary>
    internal int? StagedEffectChoicePlayer => _effectChoice?.Player;

    // ------------------------------------------------------------------ the spell's discard cost
    // map: cost discard
    /// <summary>The cards of <paramref name="player"/>'s hand that can pay <paramref name="def"/>'s discard cost: never the card being cast
    /// (601.2a: it is on the stack), matching the cost's card selector if it has one (printed characteristics: no layer applies in a hand).</summary>
    private ImmutableArray<int> SpellDiscardCandidates(int player, CardDefinition def, int castId)
    {
        var sel = def.SpellDiscardSelector is string sj ? EffectHooks.ParseSelectorCached(sj) : null;
        var b = ImmutableArray.CreateBuilder<int>();
        foreach (int id in State.Players[player].Hand)
        {
            if (id == castId) continue;
            if (sel != null)
            {
                if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var d) || d == null) continue;
                var sups = new List<string>();
                if (d.IsBasicLand) sups.Add("Basic");
                if (d.IsLegendary) sups.Add("Legendary");
                var view = new CharView(player, d.Types ?? new List<string>(), d.Subtypes ?? new List<string>(), sups, false, d.Name);
                if (!Selectors.Matches(sel, new Candidate(CandidateKind.Card, id, view), new SelectorContext(-1, player))) continue;
            }
            b.Add(id);
        }
        return b.ToImmutable();
    }

    /// <summary>Can the discard cost be paid now (601.2h: no partial payment)? True for a spell without one.</summary>
    private bool SpellDiscardPayable(int player, CardDefinition def, int castId)
        => def.SpellDiscardCount <= 0 || SpellDiscardCandidates(player, def, castId).Length >= def.SpellDiscardCount;

    /// <summary>The one refusal text for a discard cost the hand can't pay (601.2h: no partial payment; I15).</summary>
    private string SpellDiscardRefusal(int player, CardDefinition def, int castId)
        => $"{def.Name} can't be cast: its additional cost is to discard {def.SpellDiscardCount} card(s) and your hand holds {SpellDiscardCandidates(player, def, castId).Length} other card(s) that can pay it (601.2h).";

    /// <summary>After the targets (601.2c): ask which cards pay the discard cost when there is more than one way (601.2h; the total
    /// cost was fixed at 601.2f and any order of payment is legal), then the mana payment.</summary>
    private SubmitResult ContinueCastCosts(int player, int castId, CardDefinition def, ImmutableArray<Target> targets)
    {
        if (def.SpellDiscardCount > 0 && _cast is { DiscardIds: null })
        {
            var cand = SpellDiscardCandidates(player, def, castId);
            var sets = Subsets(cand, def.SpellDiscardCount);
            if (sets.IsEmpty) throw new InvalidOperationException($"{def.Name}: discard cost unpayable after BeginCast checked it (state is frozen during a cast)");
            if (sets.Length == 1) _cast = _cast with { DiscardIds = sets[0] };
            else
            {
                Pending = new AbilityCostChoiceRequest(NextReq(), player, castId, 0, "discard", def.SpellDiscardCount, sets)
                    { Cancelable = true, SpellObjectId = castId };
                return SubmitResult.Success();
            }
        }
        if (AskTapCost(player, castId, def, targets) is { } tap) return tap; // D101 (702.34a)
        return RequestManaPayment(player, castId, def, targets);
    }

    private SubmitResult SubmitSpellCostChoice(AbilityCostChoiceRequest req, AbilityCostChoiceResponse resp)
    {
        if (_cast == null || _cast.HandCardId != req.SpellObjectId)
            return SubmitResult.Fail("No matching cast in progress (stale cost request).");
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        var def = Cards.Get(_cast.DefinitionId);
        _cast = req.CostKind is "tap" or "return" ? _cast with { TapForCost = req.Options[resp.OptionIndex][0] } : _cast with { DiscardIds = req.Options[resp.OptionIndex] };
        return ContinueCastCosts(req.PlayerIndex, _cast.HandCardId, def, _cast.Targets);
    }

    /// <summary>Every set of exactly <paramref name="n"/> of <paramref name="cand"/>, in order.</summary>
    private static ImmutableArray<ImmutableArray<int>> Subsets(ImmutableArray<int> cand, int n)
    {
        var res = ImmutableArray.CreateBuilder<ImmutableArray<int>>();
        void Rec(int start, ImmutableArray<int> acc)
        {
            if (acc.Length == n) { res.Add(acc); return; }
            for (int i = start; i < cand.Length; i++) Rec(i + 1, acc.Add(cand[i]));
        }
        Rec(0, ImmutableArray<int>.Empty);
        return res.ToImmutable();
    }

    // ------------------------------------------------------------------ the discard effect and the chosen-objects move
    /// <summary>"Discard N cards" as an effect (701.9a-b): the ability's controller chooses (Word "you"). A hand of N or fewer cards is
    /// discarded whole with no question; otherwise a DiscardRequest with this effect as its Reason.</summary>
    private bool RunDiscardEffect(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = run.Controller;
        if (!State.Players[p].IsAlive || e.Value <= 0) return RunTail(next, null);
        var hand = State.Players[p].Hand;
        if (hand.Length <= e.Value) return DiscardThese(p, hand, run, next);
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new DiscardRequest(NextReq(), p, e.Value, hand) { Reason = DiscardReason(run, e) };
        return false;
    }

    private string DiscardReason(AbilityRun run, AbilityEffect e) => $"{Cards.Get(run.DefId).Name}: discard {e.Value} card{(e.Value == 1 ? "" : "s")} (701.9)";

    private bool DiscardThese(int p, ImmutableArray<int> ids, AbilityRun run, ReplacementTail next)
    {
        int? cause = run.StackId < 0 ? null : run.StackId;
        ContinueMoves(ids.Select(id => new MoveIntent(id, Zone.Graveyard, cause, "discarded", null, false, false, null)).ToImmutableArray(), next);
        return !Paused() && Pending == null;
    }

    /// <summary>The permanents an effect's chosen-objects selector matches now (608.2c, read as it resolves; not targeting).</summary>
    private ImmutableArray<int> ChosenObjectOptions(AbilityRun run, AbilityEffect e)
    {
        var sel = EffectHooks.ParseSelectorCached(e.GroupSelector!);
        if (IsPlayerSacrifice(e) && Chooser(run, e) < 0) return ImmutableArray<int>.Empty; // E9b
        int? host = State.Objects.TryGetValue(run.SourceId, out var so) && so.Zone == Zone.Battlefield ? EffectHooks.HostOf(so, State)?.Id : null;
        var ctx = new SelectorContext(run.SourceId, Chooser(run, e), host); // E9b: for "that player sacrifices", "you" is that player
        return State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o)
            && Selectors.Matches(sel, Amounts.FullCandidate(o, State, Cards), ctx)).OrderBy(id => id).ToImmutableArray();
    }

    /// <summary>"Return a [selector] to its owner's hand" with no target: the controller chooses Value of the matching permanents (all of
    /// them, with no question, when there are that many or fewer), then each moves (routed, I6).</summary>
    private bool RunChosenMove(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = Chooser(run, e), n = Math.Max(1, e.Value); // E9b: "that player sacrifices": the event's player chooses (701.21a)
        if (p < 0 || !State.Players[p].IsAlive) return RunTail(next, null);
        var opts = ChosenObjectOptions(run, e);
        if (opts.Length <= n) return MoveChosen(opts, run, e, next);
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = new ChooseObjectsRequest(NextReq(), p, run.SourceId, n, opts, ChooseDescription(run, e, n));
        return false;
    }

    private string ChooseDescription(AbilityRun run, AbilityEffect e, int n)
        => IsPlayerSacrifice(e) ? $"{Cards.Get(run.DefId).Name}: choose {n} to sacrifice (701.21a)." : $"{Cards.Get(run.DefId).Name}: choose {n} to {(e.Destination == Zone.Hand ? "return to its owner's hand" : $"put into {e.Destination}")} (608.2c).";

    private bool MoveChosen(ImmutableArray<int> ids, AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int? cause = run.StackId < 0 ? null : run.StackId;
        var dest = e.Destination ?? Zone.Hand;
        string why = dest == Zone.Hand ? "returned to hand" : dest == Zone.Exile ? "exiled" : "put into graveyard";
        if (IsPlayerSacrifice(e)) (dest, why) = (Zone.Graveyard, "sacrificed"); // E9b
        ContinueMoves(ids.Select(id => new MoveIntent(id, dest, cause, why, null, false, false, null)).ToImmutableArray(), next);
        return !Paused() && Pending == null;
    }

    /// <summary>The effect's DiscardRequest answer: exactly the count, each card in the player's hand now (I18: read live).</summary>
    private SubmitResult SubmitEffectDiscard(DiscardRequest req, DiscardResponse resp)
    {
        var ec = _effectChoice!;
        if (resp.CardObjectIdsToDiscard.Length != req.CountToDiscard) return SubmitResult.Fail($"Must discard {req.CountToDiscard} card(s).");
        if (resp.CardObjectIdsToDiscard.Distinct().Count() != resp.CardObjectIdsToDiscard.Length) return SubmitResult.Fail("A card is named twice.");
        var hand = State.Players[ec.Player].Hand;
        foreach (var id in resp.CardObjectIdsToDiscard)
            if (!hand.Contains(id)) return SubmitResult.Fail($"Card {id} is not in your hand.");
        _effectChoice = null;
        Pending = null;
        DiscardThese(ec.Player, resp.CardObjectIdsToDiscard, ec.Run, ec.Next);
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    private SubmitResult SubmitChooseObjects(ChooseObjectsRequest req, ChooseObjectsResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Run.SourceId != req.SourceObjectId) return SubmitResult.Fail("No matching choice in progress (stale request).");
        if (EachPlayerChoice.Is(ec.Effect)) return SubmitEachPlayerChoice(ec, req, resp); // D108
        var opts = ec.Effect.Effect == CardEffect.PutBackOnTop ? State.Players[ec.Player].Hand : ChosenObjectOptions(ec.Run, ec.Effect); // I18: recomputed from the live state
        if (resp.Chosen.IsDefault || resp.Chosen.Length != req.Count) return SubmitResult.Fail($"Choose exactly {req.Count}.");
        if (resp.Chosen.Distinct().Count() != resp.Chosen.Length) return SubmitResult.Fail("An object is named twice.");
        foreach (var id in resp.Chosen)
            if (!opts.Contains(id)) return SubmitResult.Fail($"Object {id} is not one you can choose.");
        _effectChoice = null;
        Pending = null;
        if (ec.Effect.Effect == CardEffect.PutBackOnTop) PutBack(resp.Chosen, ec); // E8b (401.4)
        else MoveChosen(resp.Chosen, ec.Run, ec.Effect, ec.Next);
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>800.4a (a player left while an effect choice is pending): the leaver's choice is not made and the rest resolves
    /// (INT-11); for anyone else the question is asked again from live state, or settled with no question when it no longer needs one.
    /// Returns true when the staged tail ran.</summary>
    private bool RecheckEffectChoiceAfterLeave(DecisionRequest? asked, int leaver)
    {
        var ec = _effectChoice!;
        if (ec.Effect.Effect is CardEffect.CastFree or CardEffect.PlayExiled) // D100: the same request while the same can be cast
        {
            if (ec.Player != leaver && asked is FreeCastRequest fr && fr.Options.SequenceEqual(FreeCastOptions(ec))) { Pending = asked; return false; }
            FreeCastAfterLeave(ec, leaver);
            return Pending == null;
        }
        if (EachPlayerChoice.Is(ec.Effect)) return EachPlayerChoiceAfterLeave(ec, asked, leaver); // D108
        if (ec.Effect.Unless != null) return RecheckUnlessAfterLeave(ec, asked, leaver); // ward (800.4a, 800.4f)
        if (ec.Player == leaver && ec.Effect.Effect == CardEffect.PayMana) { _effectChoice = null; DeclinePayment(ec); return true; } // D103: nothing was paid, so "if you do" didn't happen
        if (ec.Player == leaver) { _effectChoice = null; RunTail(ec.Next, null); return true; }
        if (IsPlayerSacrifice(ec.Effect) && ec.Run.Controller == leaver) { _effectChoice = null; RunTail(ec.Next, null); return true; } // E9b (800.4a): the ability left with its controller
        if (ec.Effect.Effect == CardEffect.Proliferate) return AskProliferate(ec, asked); // E9b: asked again without the leaver
        if (ec.Effect.Effect == CardEffect.ChooseWord) { Pending = asked; return false; } // E8b (W1): the options are the rules' own lists
        if (ec.Effect.Effect == CardEffect.LookTop) { Pending = asked; return false; } // E8b (W1): the looker's own library is unchanged by another's leaving
        if (ec.Effect.Effect == CardEffect.PayMana) return RecheckResolutionPayAfterLeave(asked); // E8b (W1)
        if (ec.Effect.Effect == CardEffect.PutBackOnTop) return RunPutBack(ec, asked); // E8b (W1)
        if (ec.Effect.Effect == CardEffect.Scry) { Pending = asked; return false; } // 0.3.50: the scrier's own library is unchanged by another's leaving
        if (ec.Effect.Effect == CardEffect.Discard)
        {
            var hand = State.Players[ec.Player].Hand;
            if (hand.Length <= ec.Effect.Value) { _effectChoice = null; DiscardThese(ec.Player, hand, ec.Run, ec.Next); return true; }
            Pending = asked is DiscardRequest dr && dr.HandCardIds.SequenceEqual(hand) ? dr : new DiscardRequest(NextReq(), ec.Player, ec.Effect.Value, hand) { Reason = DiscardReason(ec.Run, ec.Effect) };
            return false;
        }
        var opts = ChosenObjectOptions(ec.Run, ec.Effect);
        int n = Math.Max(1, ec.Effect.Value);
        if (opts.Length <= n) { _effectChoice = null; MoveChosen(opts, ec.Run, ec.Effect, ec.Next); return true; }
        Pending = asked is ChooseObjectsRequest cq && cq.Options.SequenceEqual(opts) ? cq : new ChooseObjectsRequest(NextReq(), ec.Player, ec.Run.SourceId, n, opts, ChooseDescription(ec.Run, ec.Effect, n));
        return false;
    }
}
