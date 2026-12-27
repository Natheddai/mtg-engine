using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

// Slice I (0.3.16, ruling 8217061; walkthrough docs/walkthroughs/2026-11-27-library-search.md): searching a library
// (CR 701.23), reveal (701.20a/701.23e), the found cards' destinations, and the shuffle (701.24) from state RNG (I1, I8).
// Each answer is validated against the live library when it is submitted (I18); the moves stage a MoveListRemainder across
// 616.1 pauses, rebuilt from live state at resume.

/// <summary>A search awaiting an answer: inputs only (the spec, who searches, the tail to run after), never a precomputed
/// outcome. Stage: "search" (which cards), "arrange" (their order on top), "assign" (which card fills which slot).</summary>
internal sealed record PendingSearch(int RequestId, int Searcher, int Owner, SearchSpec Spec, int CauseStack, ReplacementTail Tail,
    ImmutableArray<int> Found, string Stage)
{
    /// <summary>D101 (701.23i): one of several players searching by one instruction: what the others found, and who is next.</summary>
    public LandSearches? Group { get; init; }
}

/// <summary>After a search's moves: close its trigger group (one instruction, one event for watchers, I22), shuffle the
/// owner's library when the instruction says "then shuffle" (608.2c: after the moves), then the resolution tail.</summary>
internal sealed record SearchFinishTail(bool CloseGroup, int ShuffleOwner, ReplacementTail Inner) : ReplacementTail;

public sealed partial class GameEngine
{
    private PendingSearch? _search; // non-null iff Pending is a SearchLibrary / ArrangeLibraryTop / AssignFoundCards request

    /// <summary>TEST-ONLY ablations for slice I (each shown failing in ITests). Never set by engine code (I1 IL scan).</summary>
    [Flags] internal enum IAblation { None = 0, ShuffleFoundToo = 1, NoAssign = 2, IgnoreMin = 4 }
    internal static IAblation TestIAblation { get; set; }

    /// <summary>Test/ValidateState accessor: the staged search, if any.</summary>
    internal (int RequestId, int Searcher, string Stage)? StagedSearch => _search == null ? null : (_search.RequestId, _search.Searcher, _search.Stage);
    /// <summary>Test accessor (leave test): the staged search's resolving stack id, and the staged 616.1 resume's kind.</summary>
    internal int? StagedSearchCause => _search?.CauseStack;
    internal string? StagedResumeKind => _pendingReplacement?.Resume.GetType().Name;

    /// <summary>The library cards the filter matches, in library order. A library card's view is its printed characteristics:
    /// no layer applies outside the battlefield here (no vocabulary effect reaches a library), so I21 holds.</summary>
    private ImmutableArray<int> SearchEligible(SearchSpec spec, int owner) => LibraryMatches(spec.Filter, State.Players[owner].Library, owner);

    /// <summary>E8b: which of these library cards of <paramref name="owner"/> the filter matches, in the given order (the search's reader).</summary>
    private ImmutableArray<int> LibraryMatches(Selector filter, ImmutableArray<int> cards, int owner)
    {
        var b = ImmutableArray.CreateBuilder<int>();
        foreach (int id in cards)
        {
            if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var d) || d == null) continue;
            var sups = new List<string>();
            if (d.IsBasicLand) sups.Add("Basic");
            if (d.IsLegendary) sups.Add("Legendary");
            var view = new CharView(owner, d.Types ?? new List<string>(), d.Subtypes ?? new List<string>(), sups, false, d.Name);
            if (Selectors.Matches(filter, new Candidate(CandidateKind.Card, id, view), new SelectorContext(-1, owner))) b.Add(id);
        }
        return b.ToImmutable();
    }

    private (int Min, int Max) SearchBounds(SearchSpec spec, int eligible)
    {
        int max = spec.Max < 0 ? eligible : Math.Min(spec.Max, eligible); // 107.1c any number; 609.3 as many as possible
        int min = (TestIAblation & IAblation.IgnoreMin) != 0 ? 0 : Math.Min(spec.Min, max); // 701.23d forced find only
        return (min, max);
    }

    /// <summary>Begins a search. The searcher is asked even when nothing matches (701.23a: they still look; the answer is empty,
    /// and a player's program can tell that the search found nothing). Returns true only when the owner has left and the tail ran
    /// without pausing; false when it asked or paused (callers unwind, as for a 616.1 pause).</summary>
    private bool StartSearch(int searcher, SearchSpec spec, int causeStack, ReplacementTail tail)
    {
        int owner = searcher; // Library "you" (the loader accepts nothing else yet)
        if (!State.Players[owner].IsAlive) return RunTail(tail, null);
        var eligible = SearchEligible(spec, owner);
        var (min, max) = SearchBounds(spec, eligible.Length);
        var st = new PendingSearch(0, searcher, owner, spec, causeStack, tail, ImmutableArray<int>.Empty, "search");
        int rid = NextReq();
        _search = st with { RequestId = rid };
        Pending = new SearchLibraryRequest(rid, searcher, causeStack, owner, State.Players[owner].Library, eligible, min, max, SearchPurpose(spec))
            { Sentence = Describe.SearchRequestSentence(spec), CardDefinitions = DefinitionsOf(State.Players[owner].Library) };
        return false;
    }

    /// <summary>0.3.39: each card's definition id, same order (a searcher's own library or found cards, 701.23a).</summary>
    private ImmutableArray<string> DefinitionsOf(ImmutableArray<int> ids)
        => ids.Select(id => State.Objects.TryGetValue(id, out var o) ? o.DefinitionId : "").ToImmutableArray();

    private static string SearchPurpose(SearchSpec s)
        => s.Shuffle == "beforePlacing" ? "found cards go on top in your order" : string.Join(", ", s.Then.Select(t => (t.Count < 0 ? "all" : t.Count.ToString()) + " to " + t.To));

    private SubmitResult SubmitSearchLibrary(SearchLibraryRequest req, SearchLibraryResponse resp)
    {
        var st = _search;
        if (st == null || st.RequestId != req.RequestId || st.Stage != "search") return SubmitResult.Fail("No matching search in progress (stale request).");
        var eligible = SearchEligible(st.Spec, st.Owner); // I18: the live library decides, not the request's copy
        var (min, max) = SearchBounds(st.Spec, eligible.Length);
        var found = resp.Found.IsDefault ? ImmutableArray<int>.Empty : resp.Found;
        if (found.Distinct().Count() != found.Length) return SubmitResult.Fail("A card can be found only once.");
        foreach (int id in found) if (!eligible.Contains(id)) return SubmitResult.Fail($"Card #{id} doesn't match the search (701.23a).");
        if (found.Length < min) return SubmitResult.Fail($"You must find {min} card(s) (701.23d).");
        if (found.Length > max) return SubmitResult.Fail($"You can find at most {max} card(s).");
        _search = null; Pending = null;
        if (st.Group is { } gs) { NextLandSearch(gs with { Found = gs.Found.AddRange(found.Select(id => (st.Searcher, id))) }); return FinishSubmit(); }
        AfterFound(st with { Found = found });
        return FinishSubmit();
    }

    private SubmitResult FinishSubmit()
    {
        if (Pending != null) return SubmitResult.Success(); // a later step asked or paused (616.1)
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>The found cards are known: reveal them if the instruction says so, then place them.</summary>
    private bool AfterFound(PendingSearch st)
    {
        var found = st.Found;
        if (st.Spec.Reveal && found.Length > 0) Append(new CardsRevealedEvent(0, st.Searcher, found, st.CauseStack < 0 ? null : st.CauseStack));
        if (st.Spec.Shuffle == "beforePlacing")
        {
            if (found.Length > 1)
            {
                int rid = NextReq();
                _search = st with { RequestId = rid, Stage = "arrange" };
                Pending = new ArrangeLibraryTopRequest(rid, st.Owner, st.CauseStack, found) { CardDefinitions = DefinitionsOf(found) }; // 401.4: the owner orders them
                return false;
            }
            return FinishBeforePlacing(st, found);
        }
        var slots = ExpandSlots(st.Spec.Then, found.Length);
        if (found.Length >= 2 && slots.Count == found.Length && slots.Distinct().Count() > 1 && (TestIAblation & IAblation.NoAssign) == 0)
        {
            int rid = NextReq();
            _search = st with { RequestId = rid, Stage = "assign" };
            Pending = new AssignFoundCardsRequest(rid, st.Searcher, st.CauseStack, found, slots.ToImmutableArray()) { CardDefinitions = DefinitionsOf(found) };
            return false;
        }
        // INT-10: with fewer cards than slots (or one destination), the slots fill in written order: Cultivate's lone card goes
        // onto the battlefield tapped.
        return PlaceFound(st, found.Select((c, i) => (c, slots[i])).ToList());
    }

    /// <summary>One destination per found card, in slot order; a slot with Count &lt; 0 takes every remaining card.</summary>
    private static List<string> ExpandSlots(ImmutableArray<SearchSlot> then, int found)
    {
        var l = new List<string>();
        foreach (var s in then)
        {
            int n = s.Count < 0 ? found - l.Count : s.Count;
            for (int i = 0; i < n && l.Count < found; i++) l.Add(s.To);
        }
        return l;
    }

    private SubmitResult SubmitArrangeLibraryTop(ArrangeLibraryTopRequest req, ArrangeLibraryTopResponse resp)
    {
        var st = _search;
        if (st == null || st.RequestId != req.RequestId || st.Stage != "arrange") return SubmitResult.Fail("No matching arrangement in progress (stale request).");
        var order = resp.Order.IsDefault ? ImmutableArray<int>.Empty : resp.Order;
        if (order.Length != st.Found.Length || order.Distinct().Count() != order.Length || order.Any(id => !st.Found.Contains(id)))
            return SubmitResult.Fail("The order must list each found card exactly once.");
        _search = null; Pending = null;
        FinishBeforePlacing(st, order);
        return FinishSubmit();
    }

    private SubmitResult SubmitAssignFoundCards(AssignFoundCardsRequest req, AssignFoundCardsResponse resp)
    {
        var st = _search;
        if (st == null || st.RequestId != req.RequestId || st.Stage != "assign") return SubmitResult.Fail("No matching assignment in progress (stale request).");
        var pick = resp.CardForSlot.IsDefault ? ImmutableArray<int>.Empty : resp.CardForSlot;
        if (pick.Length != req.Slots.Length || pick.Distinct().Count() != pick.Length || pick.Any(id => !st.Found.Contains(id)))
            return SubmitResult.Fail("Each slot needs a different found card.");
        _search = null; Pending = null;
        PlaceFound(st, pick.Select((c, i) => (c, req.Slots[i])).ToList());
        return FinishSubmit();
    }

    /// <summary>701.24b / 701.24g: the found cards stay in the library and out of the shuffle; the rest is shuffled and the
    /// found cards are on top in the chosen order. One LibraryShuffledEvent states the whole resulting order (I8, Q2).</summary>
    private bool FinishBeforePlacing(PendingSearch st, ImmutableArray<int> topOrder)
    {
        var lib = State.Players[st.Owner].Library;
        var rest = lib.Where(id => !topOrder.Contains(id)).ToImmutableArray();
        ImmutableArray<int> shuffledRest; RngState next;
        if ((TestIAblation & IAblation.ShuffleFoundToo) != 0)
        {
            var (all, nr) = State.Rng.Shuffle(lib);
            shuffledRest = all.Where(id => !topOrder.Contains(id)).ToImmutableArray(); next = nr;
        }
        else (shuffledRest, next) = State.Rng.Shuffle(rest);
        Append(new LibraryShuffledEvent(0, st.Owner, topOrder.AddRange(shuffledRest), next.S));
        return RunTail(st.Tail, null);
    }

    /// <summary>The moves, as one trigger group when there is more than one (I22), then SearchFinishTail. Each move goes
    /// through MoveZone and so the single pre-event hook (I6); a 616.1 pause stages the rest as a MoveListRemainder.</summary>
    private bool PlaceFound(PendingSearch st, List<(int Card, string To)> placements)
    {
        var moves = placements.Select(p => new MoveIntent(p.Card, p.To switch
        {
            "hand" => Zone.Hand, "graveyard" => Zone.Graveyard, "exile" => Zone.Exile,
            "battlefield" or "battlefieldTapped" => Zone.Battlefield,
            _ => throw new InvalidOperationException($"search destination '{p.To}' (the loader should have rejected it)"),
        }, st.CauseStack < 0 ? null : st.CauseStack, "search", st.Searcher != st.Owner ? st.Searcher : null, p.To == "battlefieldTapped", false, null)).ToImmutableArray();
        bool group = moves.Length > 1 && _group == null;
        if (group) OpenGroup("search", State);
        // J A1–A2 (ruling a47c668): two or more found cards move as one simultaneous event, also across two destinations
        // (INT-12: Cultivate's battlefield and hand cards are one event, 608.2f, 614.4).
        ContinueMoves(moves, new SearchFinishTail(group, st.Spec.Shuffle == "after" ? st.Owner : -1, st.Tail),
            moves.Length > 1 ? ImmutableArray<int>.Empty : null);
        return Pending == null;
    }

    private bool RunSearchFinish(SearchFinishTail t)
    {
        if (t.CloseGroup) CloseGroup("search");
        if (t.ShuffleOwner >= 0 && State.Players[t.ShuffleOwner].IsAlive) ShufflePlayer(t.ShuffleOwner); // 701.24e: even 0-1 cards
        return RunTail(t.Inner, null);
    }
}
