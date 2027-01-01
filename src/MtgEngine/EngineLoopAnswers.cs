using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>D126 (733.2a): one choice of a recorded round made again in a later one. The answer names objects, and a later round may have others: an object the round itself made is the one made at the same
/// point of this round; else the same object; else what it became (400.7: the creature that died and returned); else one just like it (the next of ten Treasures). None of them on offer: no answer, and the
/// loop ends there. Nothing the engine suggests is ever taken instead.</summary>
public sealed partial class GameEngine
{
    /// <summary>Every kind of request, and whether a loop makes that choice again. Not: what looks into a library (a round with it isn't offered), and what can't come twice in one step. A test fails on a
    /// kind this table doesn't name.</summary>
    internal static readonly IReadOnlyDictionary<Type, bool> LoopAnswers = new Dictionary<Type, bool>
    {
        [typeof(PriorityActionRequest)] = true, [typeof(TargetSelectionRequest)] = true, [typeof(ChooseCopyTargetsRequest)] = true, [typeof(AbilityTargetsRequest)] = true,
        [typeof(ManaPaymentRequest)] = true, [typeof(AbilityManaPaymentRequest)] = true, [typeof(ManaSourcesRequest)] = true, [typeof(ManaChoiceRequest)] = true, [typeof(ChooseManaMixRequest)] = true,
        [typeof(AbilityCostChoiceRequest)] = true, [typeof(AlternativeCostRequest)] = true, [typeof(ChooseModesRequest)] = true, [typeof(GiftRequest)] = true, [typeof(ChooseXRequest)] = true,
        [typeof(TriggerOrderRequest)] = true, [typeof(ReplacementOrderRequest)] = true, [typeof(OptionalEffectRequest)] = true, [typeof(CommanderZoneChoiceRequest)] = true, [typeof(EntryChoiceRequest)] = true,
        [typeof(ChooseSourceRequest)] = true, [typeof(ChooseObjectsRequest)] = true, [typeof(DiscardRequest)] = true, [typeof(ChooseWordRequest)] = true, [typeof(ProliferateRequest)] = true, [typeof(FreeCastRequest)] = true,
        [typeof(SearchLibraryRequest)] = false, [typeof(ArrangeLibraryTopRequest)] = false, [typeof(AssignFoundCardsRequest)] = false, [typeof(ScryRequest)] = false, [typeof(LibraryLookRequest)] = false,
        [typeof(DeclareAttackersRequest)] = false, [typeof(AttackCostRequest)] = false, [typeof(DeclareBlockersRequest)] = false, [typeof(OrderBlockersRequest)] = false,
        [typeof(MulliganRequest)] = false, [typeof(BottomCardsRequest)] = false, [typeof(LoopAnswerRequest)] = false,
    };

    /// <summary>An answer the loop gave, as it is logged: of a list of options only those chosen, so 10,000 rounds beside 1,000 Treasures don't keep 1,000 offers each. The answer names them by their new numbers.</summary>
    internal static DecisionLoggedEvent Compact(DecisionLoggedEvent d)
    {
        static ImmutableArray<int> Count(int n) => Enumerable.Range(0, n).ToImmutableArray();
        static ImmutableArray<TargetOption> Aimed(ImmutableArray<TargetOption> all, ImmutableArray<Target> at) => all.Where(o => at.Any(t => t.Type == o.Type && t.Id == o.Id)).ToImmutableArray();
        return (d.Request, d.Response) switch
        {
            (PriorityActionRequest q, PriorityActionResponse a) => d with { Request = q with { Available = q.Available.Where(x => x.Type == a.Action && x.CardObjectId == a.CardObjectId && x.AbilityIndex == a.AbilityIndex).ToImmutableArray() } },
            (ManaSourcesRequest q, ManaSourcesResponse a) => d with
            {
                Request = q with { Options = a.Chosen.Select(i => q.Options[i]).ToImmutableArray(), Suggested = ImmutableArray<int>.Empty, Convoke = a.Convoke?.Select(i => q.Convoke!.Value[i]).ToImmutableArray(), SuggestedConvoke = null },
                Response = a with { Chosen = Count(a.Chosen.Length), Convoke = a.Convoke is { } c ? Count(c.Length) : null },
            },
            (AbilityCostChoiceRequest q, AbilityCostChoiceResponse a) => d with { Request = q with { Options = ImmutableArray.Create(q.Options[a.OptionIndex]) }, Response = a with { OptionIndex = 0 } },
            (AbilityTargetsRequest q, AbilityTargetsResponse a) => d with { Request = q with { Options = Aimed(q.Options, a.Targets) } },
            (TargetSelectionRequest q, TargetSelectionResponse a) => d with { Request = q with { Options = Aimed(q.Options, a.Targets) } },
            (ChooseObjectsRequest q, ChooseObjectsResponse a) => d with { Request = q with { Options = a.Chosen } },
            _ => d,
        };
    }

    /// <summary>Renames the ids of one answer; an id is given out once.</summary>
    private sealed class LoopNames(GameEngine eng, LoopRun run, LoopStep step)
    {
        private readonly HashSet<int> _used = new();
        private readonly GameState _start = run.Round.Start, _now = run.Base!;
        public int? Object(int id, IEnumerable<int> offered)
        {
            var open = offered.Where(x => !_used.Contains(x)).ToHashSet();
            int? found = Find(id, open); if (found is int f) _used.Add(f);
            return found;
        }
        private int? Find(int id, HashSet<int> open)
        {
            if ((TestLoopAblation & LoopAblation.NoRenaming) != 0) return open.Contains(id) ? id : null;
            if (id >= _start.NextObjectId)
            {
                int made = id - _start.NextObjectId + _now.NextObjectId; if (open.Contains(made)) return made;
                return eng.State.Objects.TryGetValue(made, out var it) && it.IsToken ? Like(it, eng.State, open) : null; // like tokens can be one option (I25)
            }
            if (open.Contains(id)) return id;
            for (; run.Scanned < eng._log.Count; run.Scanned++) if (eng._log[run.Scanned] is ObjectMovedZoneEvent m) run.Became[m.OldObjectId] = m.NewObject.Id;
            int last = id; while (run.Became.TryGetValue(last, out int next)) last = next;
            if (last != id && open.Contains(last)) return last;
            return step.At.Objects.TryGetValue(id, out var was) ? Like(was, step.At, open) : null;
        }
        private int? Like(GameObject was, GameState at, HashSet<int> open)
        {
            int by = EffectHooks.DerivedController(was, at, eng.Cards);
            foreach (int x in open.Order())
                if (eng.State.Objects.TryGetValue(x, out var o) && o.DefinitionId == was.DefinitionId && o.Zone == was.Zone && (o.Tapped == was.Tapped || (TestLoopAblation & LoopAblation.LikeMayBeTapped) != 0) && o.PlusOneCounters == was.PlusOneCounters && o.IsToken == was.IsToken
                    && (o.Counters ?? ImmutableArray<NamedCounter>.Empty).SequenceEqual(was.Counters ?? ImmutableArray<NamedCounter>.Empty) && EffectHooks.DerivedController(o, eng.State, eng.Cards) == by) return x;
            return null;
        }
        public ImmutableArray<int>? Objects(IEnumerable<int> ids, IEnumerable<int> offered)
        {
            var all = offered.ToList(); var res = ImmutableArray.CreateBuilder<int>();
            foreach (int id in ids) if (Object(id, all) is int x) res.Add(x); else return null;
            return res.ToImmutable();
        }
        public int Stack(int id) => id >= _start.NextStackId ? id - _start.NextStackId + _now.NextStackId : id;
        public int Trigger(int id) => id >= _start.NextTriggerId ? id - _start.NextTriggerId + _now.NextTriggerId : id;
        public int Replacement(int id) => id >= _start.NextReplacementId ? id - _start.NextReplacementId + _now.NextReplacementId : id;
        public ImmutableArray<Target>? Targets(ImmutableArray<Target> ts, ImmutableArray<TargetOption> options)
        {
            var res = ImmutableArray.CreateBuilder<Target>();
            foreach (var t in ts)
            {
                var ids = options.Where(o => o.Type == t.Type).Select(o => o.Id);
                int? id = t.Type switch { TargetType.Player => ids.Contains(t.Id) ? t.Id : null, TargetType.StackItem => ids.Contains(Stack(t.Id)) ? Stack(t.Id) : null, _ => Object(t.Id, ids) };
                if (id is not int x) return null;
                res.Add(new Target(t.Type, x));
            }
            return res.ToImmutable();
        }
    }

    private static bool Same<T>(ImmutableArray<T>? a, ImmutableArray<T>? b) => (a?.IsDefault != false ? ImmutableArray<T>.Empty : a.Value).SequenceEqual(b?.IsDefault != false ? ImmutableArray<T>.Empty : b.Value);
    private static ImmutableArray<int>? Order(ImmutableArray<int> ids, Func<int, int> name, ImmutableArray<int> asked)
        => ids.Select(name).ToImmutableArray() is var r && r.Order().SequenceEqual(asked.Order()) ? r : null;

    /// <summary>The proposer's request where the recorded round used an ability of a permanent: with that ability alone, of every permanent of the same card, instead of everything the board offers (1,000 Treasures
    /// take most of a round's time). Whether it can be paid for is BeginActivation's to say, as always. False: the ordinary request is built.</summary>
    private bool AskOnlyAgain(LoopRun run)
    {
        var step = run.Round.Steps[run.Index];
        if (step.Response is not PriorityActionResponse { Action: PriorityActionType.ActivateAbility } a || !step.At.Objects.TryGetValue(a.CardObjectId, out var was) || was.Zone != Zone.Battlefield) return false;
        int pi = State.PriorityPlayer; var offers = ImmutableArray.CreateBuilder<AvailableAction>(); offers.Add(JustPass[0]);
        foreach (var (act, _) in AbilitiesOffered(pi, State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && o.DefinitionId == was.DefinitionId))) if (act.AbilityIndex == a.AbilityIndex) offers.Add(act);
        if (offers.Count == 1) return false;
        run.Narrow = true; Pending = new PriorityActionRequest(NextReq(), pi, State.Step, CanPlaySorcerySpeed(pi), offers.ToImmutable());
        return true;
    }

    /// <summary>The recorded answer to this request, or why there is none. Anything in the question that decides what the answer means must be as it was.</summary>
    private (DecisionResponse? Answer, string? Why) AnswerAgain(LoopRun run, LoopStep step, DecisionRequest now)
    {
        if (now.GetType() != step.Request.GetType() || now.PlayerIndex != step.Request.PlayerIndex || run.Base == null) return (null, Differs);
        var n = new LoopNames(this, run, step); int id = now.RequestId, p = now.PlayerIndex;
        (DecisionResponse?, string?) Made(DecisionResponse? r) => r == null ? (null, "The same choice can't be made again.") : (r, null);
        var other = ((DecisionResponse?)null, (string?)Differs);
        switch (step.Request, step.Response, now)
        {
            case (PriorityActionRequest, PriorityActionResponse a, PriorityActionRequest q):
                return n.Object(a.CardObjectId, q.Available.Where(x => x.Type == a.Action && x.AbilityIndex == a.AbilityIndex).Select(x => x.CardObjectId)) is int o0 ? (a with { RequestId = id, CardObjectId = o0 }, null)
                    : (null, "The same thing can't be done again: what it needs is gone, used or can't be paid for.");
            case (TargetSelectionRequest was, TargetSelectionResponse a, TargetSelectionRequest q):
                return was.DefinitionId != q.DefinitionId || was.Mode != q.Mode ? other : Made(n.Targets(a.Targets, q.Options) is { } t1 ? a with { RequestId = id, Targets = t1 } : null);
            case (ChooseCopyTargetsRequest was, ChooseCopyTargetsResponse a, ChooseCopyTargetsRequest q):
                return was.CopiedDefinitionId != q.CopiedDefinitionId || was.Mode != q.Mode || was.Count != q.Count ? other : Made(n.Targets(a.Targets, q.Options) is { } t2 ? a with { RequestId = id, Targets = t2 } : null);
            case (AbilityTargetsRequest was, AbilityTargetsResponse a, AbilityTargetsRequest q):
                return was.AbilityIndex != q.AbilityIndex || was.ForPlayer != q.ForPlayer ? other : Made(n.Targets(a.Targets, q.Options) is { } t3 ? a with { RequestId = id, Targets = t3 } : null);
            case (ManaPaymentRequest was, ManaPaymentResponse a, ManaPaymentRequest q):
                return was.DefinitionId != q.DefinitionId || was.Cost.ToString() != q.Cost.ToString() || a.FromPiles != null && !Same<ManaPile>(was.Available.Tagged, q.Available.Tagged) ? other : Made(a with { RequestId = id });
            case (AbilityManaPaymentRequest was, AbilityManaPaymentResponse a, AbilityManaPaymentRequest q):
            {
                if (was.Cost.ToString() != q.Cost.ToString()) return other;
                var paid = was.Options[a.OptionIndex];
                int at = q.Options.ToList().FindIndex(x => x with { HybridAs = default } == paid with { HybridAs = default } && Same<string>(x.HybridAs, paid.HybridAs));
                return Made(at < 0 ? null : a with { RequestId = id, OptionIndex = at });
            }
            case (ManaSourcesRequest was, ManaSourcesResponse a, ManaSourcesRequest q):
            {
                if (was.Cost.ToString() != q.Cost.ToString()) return other;
                var chosen = ImmutableArray.CreateBuilder<int>(); var all = q.Options.Select((o, i) => (o, i)).ToList();
                foreach (var use in a.Chosen.Select(i => was.Options[i]))
                {
                    var like = all.Where(x => x.o.Type == use.Type && x.o.AbilityIndex == use.AbilityIndex && x.o.Choice == use.Choice).ToList();
                    if (n.Object(use.ObjectId, like.Select(x => x.o.ObjectId)) is not int o6) return Made(null);
                    chosen.Add(like.First(x => x.o.ObjectId == o6).i);
                }
                ImmutableArray<int>? taps = null;
                if (a.Convoke is { } helped)
                {
                    var also = ImmutableArray.CreateBuilder<int>(); var ways = (q.Convoke ?? ImmutableArray<ConvokeOption>.Empty).Select((o, i) => (o, i)).ToList();
                    foreach (var use in helped.Select(i => was.Convoke!.Value[i]))
                    {
                        if (n.Object(use.ObjectId, ways.Where(x => x.o.Pays == use.Pays).Select(x => x.o.ObjectId)) is not int o6) return Made(null);
                        also.Add(ways.First(x => x.o.ObjectId == o6 && x.o.Pays == use.Pays).i);
                    }
                    taps = also.ToImmutable();
                }
                return Made(a with { RequestId = id, Chosen = chosen.ToImmutable(), Convoke = taps });
            }
            case (ManaChoiceRequest was, ManaChoiceResponse a, ManaChoiceRequest q):
            {
                if (was.Amount != q.Amount || (was.Combinations == null) != (q.Combinations == null)) return other;
                int at = was.Combinations is { } sets ? q.Combinations!.Value.ToList().FindIndex(c => c.SequenceEqual(sets[a.OptionIndex])) : q.Options.IndexOf(was.Options[a.OptionIndex]);
                return Made(at < 0 ? null : a with { RequestId = id, OptionIndex = at });
            }
            case (ChooseManaMixRequest was, ChooseManaMixResponse a, ChooseManaMixRequest q): return was.Amount != q.Amount ? other : Made(a with { RequestId = id });
            case (AbilityCostChoiceRequest was, AbilityCostChoiceResponse a, AbilityCostChoiceRequest q):
            {
                if (was.CostKind != q.CostKind || was.Count != q.Count) return other;
                if (n.Objects(was.Options[a.OptionIndex], q.Options.SelectMany(x => x).Distinct()) is not { } ids9) return Made(null);
                var set = ids9.ToHashSet(); int at = q.Options.ToList().FindIndex(x => set.SetEquals(x));
                return Made(at < 0 ? null : a with { RequestId = id, OptionIndex = at });
            }
            case (AlternativeCostRequest was, AlternativeCostResponse a, AlternativeCostRequest q):
            {
                var way = was.Options[a.OptionIndex];
                var like = q.Options.Select((o, i) => (o, i)).Where(x => x.o.Kind == way.Kind && x.o.Affordable && x.o.Cost.ToString() == way.Cost.ToString() && (x.o.PermittedBy == null) == (way.PermittedBy == null)).ToList();
                if (way.PermittedBy is int by) { int? o10 = n.Object(by, like.Select(x => x.o.PermittedBy!.Value)); like = like.Where(x => x.o.PermittedBy == o10).ToList(); }
                return Made(like.Count == 0 ? null : a with { RequestId = id, OptionIndex = like[0].i });
            }
            case (ChooseModesRequest was, ChooseModesResponse a, ChooseModesRequest q): return was.Options.Length != q.Options.Length ? other : Made(a with { RequestId = id });
            case (GiftRequest, GiftResponse a, GiftRequest): return Made(a with { RequestId = id });
            case (ChooseXRequest was, ChooseXResponse a, ChooseXRequest q): return was.Cost.ToString() != q.Cost.ToString() ? other : Made(a.X > q.Most || a.X < q.Least ? null : a with { RequestId = id });
            case (TriggerOrderRequest, TriggerOrderResponse a, TriggerOrderRequest q): return Order(a.OrderedTriggerIds, n.Trigger, q.TriggerIds) is { } order14 ? Made(a with { RequestId = id, OrderedTriggerIds = order14 }) : other;
            case (ReplacementOrderRequest, ReplacementOrderResponse a, ReplacementOrderRequest q): return Order(a.OrderedReplacementIds, n.Replacement, q.CandidateReplacementIds) is { } order15 ? Made(a with { RequestId = id, OrderedReplacementIds = order15 }) : other;
            case (OptionalEffectRequest was, OptionalEffectResponse a, OptionalEffectRequest q): return was.EffectIndex != q.EffectIndex || was.ForPlayer != q.ForPlayer || was.Cost?.ToString() != q.Cost?.ToString() ? other : Made(a with { RequestId = id });
            case (CommanderZoneChoiceRequest was, CommanderZoneChoiceResponse a, CommanderZoneChoiceRequest q): return was.Rule != q.Rule ? other : Made(a with { RequestId = id });
            case (EntryChoiceRequest was, EntryChoiceResponse a, EntryChoiceRequest q):
            {
                if (was.EntryKind != q.EntryKind || was.DefinitionId != q.DefinitionId) return other;
                string? c = a.Choice != "none" && was.EntryKind is "reveal" or "copy" or "enchant" && int.TryParse(a.Choice, out int of) ? n.Object(of, q.Options.Select(x => int.TryParse(x, out int i) ? i : -1))?.ToString(System.Globalization.CultureInfo.InvariantCulture) : a.Choice;
                return Made(c == null || c != "none" && !q.Options.Contains(c) ? null : a with { RequestId = id, Choice = c });
            }
            case (ChooseSourceRequest was, ChooseSourceResponse a, ChooseSourceRequest q): return was.AbilityIndex != q.AbilityIndex ? other : Made(n.Object(a.Chosen, q.Options) is int o19 ? a with { RequestId = id, Chosen = o19 } : null);
            case (ChooseObjectsRequest was, ChooseObjectsResponse a, ChooseObjectsRequest q):
                return was.Count != q.Count || was.ForPlayer != q.ForPlayer || was.Min != q.Min || was.Ordered != q.Ordered ? other : Made(n.Objects(a.Chosen, q.Options) is { } ids20 ? a with { RequestId = id, Chosen = ids20 } : null);
            case (DiscardRequest was, DiscardResponse a, DiscardRequest q): return was.CountToDiscard != q.CountToDiscard ? other : Made(n.Objects(a.CardObjectIdsToDiscard, q.HandCardIds) is { } ids21 ? a with { RequestId = id, CardObjectIdsToDiscard = ids21 } : null);
            case (ChooseWordRequest was, ChooseWordResponse a, ChooseWordRequest q): return was.WordKind != q.WordKind || was.DefinitionId != q.DefinitionId ? other : Made(q.Options.Contains(a.Choice) ? a with { RequestId = id } : null);
            case (ProliferateRequest, ProliferateResponse a, ProliferateRequest q): return Made(a.Players.All(x => q.Players.Contains(x)) && n.Objects(a.Permanents, q.Permanents) is { } ids23 ? a with { RequestId = id, Permanents = ids23 } : null);
            case (FreeCastRequest was, FreeCastResponse a, FreeCastRequest q):
            {
                if (a.OptionIndex is not int i) return Made(a with { RequestId = id });
                var like = q.Options.Select((o, k) => (o, k)).Where(x => x.o.DefinitionId == was.Options[i].DefinitionId).ToList();
                return Made(n.Object(was.Options[i].CardObjectId, like.Select(x => x.o.CardObjectId)) is int o24 ? a with { RequestId = id, OptionIndex = like.First(x => x.o.CardObjectId == o24).k } : null);
            }
            default: return other;
        }
    }
}
