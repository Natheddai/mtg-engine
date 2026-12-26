using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.32: the player surface (docs/PLAYER_API.md; rulings f6a4b8c step 2 and f6653ff items 1-4, 7). The games are the fuzz's
/// (RunOneManaAwareSeed with 4 players, seeds 0-49: every game also gets ValidateState and, at seed % 10 == 0, replay-from-log equality
/// there) and the four-deck game (seeds 0-9, ValidateState every step, replay equality at the end), checked at points along the way.</summary>
public static class PlayerSurfaceTests
{
    private const int FuzzSeeds = 50, DeckSeeds = 10;

    internal static readonly JsonSerializerOptions ViewJson = new()
    {
        WriteIndented = false, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
    internal static string Canon(PlayerView v) => JsonSerializer.Serialize(v, ViewJson);
    internal static string CanonPreview(CombatPreview v) => JsonSerializer.Serialize(v, ViewJson);

    // ------------------------------------------------------------------ hidden information helpers
    /// <summary>D96 (701.20a): the cards a player is choosing from after revealing them are public until the choice is made: the ones the log says were revealed last.</summary>
    internal static ImmutableArray<int> RevealedIds(GameEngine eng)
        => eng.Pending is LibraryLookRequest { Groups: not null } ? eng.Log.OfType<CardsRevealedEvent>().Last().CardIds : ImmutableArray<int>.Empty;
    /// <summary>D110: those, and the top card of the seat's own library while it may look at it (LibraryTopTests says when).</summary>
    internal static ImmutableArray<int> SeenIds(GameEngine eng, int seat) => eng.ViewFor(seat).Self.LibraryTop is { } top ? RevealedIds(eng).Add(top.ObjectId) : RevealedIds(eng);

    /// <summary>Object ids hidden from <paramref name="seat"/>: every library, every other seat's hand, a card face down in exile it may not look at; not a card being <paramref name="revealed"/> now.</summary>
    internal static HashSet<int> HiddenIds(GameState s, int seat, ImmutableArray<int> revealed = default)
    {
        var h = new HashSet<int>();
        foreach (var p in s.Players)
        {
            h.UnionWith(p.Library);
            if (p.Index != seat) h.UnionWith(p.Hand);
        }
        foreach (var l in s.ExileLinks ?? ImmutableList<ExileLink>.Empty) if (l.FaceDown && (l.Lookers >> seat & 1) == 0) h.UnionWith(l.ExiledIds); // D110 (406.3): their ids are shown, not what they are
        if (!revealed.IsDefault) h.ExceptWith(revealed);
        return h;
    }

    /// <summary>The same state with the identities of the cards hidden from <paramref name="seat"/> permuted among themselves (the same
    /// total cards, different identities). Commander cards keep theirs: which cards are commanders is public (903.3).</summary>
    internal static GameState Permute(GameState s, int seat, Random rng, ImmutableArray<int> revealed = default)
    {
        var ids = HiddenIds(s, seat, revealed).Where(id => s.Objects.TryGetValue(id, out var o) && o.CommanderKey == null).OrderBy(id => id).ToList();
        var defs = ids.Select(id => s.Objects[id].DefinitionId).ToList();
        for (int i = defs.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (defs[i], defs[j]) = (defs[j], defs[i]); }
        var objs = s.Objects;
        for (int i = 0; i < ids.Count; i++) objs = objs.SetItem(ids[i], objs[ids[i]] with { DefinitionId = defs[i] });
        return s with { Objects = objs };
    }

    /// <summary>Every object id a view shows.</summary>
    internal static IEnumerable<int> IdsIn(PlayerView v)
    {
        foreach (var c in v.Self.Hand) yield return c.ObjectId;
        foreach (var c in v.Revealed ?? ImmutableArray<RevealedCard>.Empty) yield return c.ObjectId; // D96
        foreach (var sv in v.Seats)
        {
            foreach (var c in sv.Graveyard) yield return c.ObjectId;
            foreach (var c in sv.CommandZone) yield return c.ObjectId;
        }
        foreach (var p in v.Battlefield)
        {
            yield return p.ObjectId;
            if (p.AttachedToObjectId is int a) yield return a;
            foreach (var x in p.AttachedHere) yield return x;
            foreach (var x in p.BlockingAttackers) yield return x;
        }
        foreach (var it in v.Stack)
        {
            if (it.SourceObjectId is int so) yield return so;
            foreach (var t in it.Targets) if (t.Type == TargetType.Permanent) yield return t.Id;
        }
        foreach (var c in v.Exile) yield return c.ObjectId;
    }

    // ------------------------------------------------------------------ the game driver
    /// <summary>Runs the fuzz games (4 players, seeds 0..fuzzSeeds-1) and the four-deck games (seeds 0..deckSeeds-1), calling
    /// <paramref name="check"/> at every <paramref name="every"/>-th decision of each game (the first decision included).</summary>
    internal static int Drive(Action<string, GameEngine> check, int every, int fuzzSeeds = FuzzSeeds, int deckSeeds = DeckSeeds)
    {
        int games = 0;
        ulong? cur = null; int step = 0;
        FuzzTests.OnStep = (seed, eng) =>
        {
            if (cur != seed) { cur = seed; step = 0; }
            if (step++ % every == 0) check($"fuzz seed {seed}", eng);
        };
        try { for (ulong seed = 0; seed < (ulong)fuzzSeeds; seed++) { FuzzTests.RunOneManaAwareSeed(seed, players: 4); games++; } }
        finally { FuzzTests.OnStep = null; }
        for (ulong seed = 0; seed < (ulong)deckSeeds; seed++)
        {
            var eng = DeckGameTests.NewGame(seed);
            var rng = new Random(unchecked(DeckGameTests.DecisionStreamBase + (int)seed));
            var seen = new FuzzTests.LoopSeen();
            int steps = 0;
            while (!eng.State.IsGameOver && eng.State.TurnNumber <= 60 && steps < 4000 && eng.Log.Count < FuzzTests.LogCap)
            {
                var pend = eng.Pending;
                if (pend == null) break;
                if (steps++ % every == 0) check($"deck seed {seed}", eng);
                FuzzTests.RandomDecision(eng, pend, rng, seed, seen);
                FuzzTests.ValidateState(eng);
            }
            FuzzTests.ValidateState(eng);
            Assert.True(eng.VerifyReplay().Equal, $"deck seed {seed}: replay-from-log equality");
            games++;
        }
        return games;
    }

    // ------------------------------------------------------------------ the surface run (one pass, shared by the tests below)
    internal sealed class SurfaceRun
    {
        public int Games, Points, Views, Probes, ProbeKinds, FactsChecked, PendingChecks, SeatRejections, CombatViews;
        public readonly HashSet<string> Kinds = new();
        public readonly List<string> Violations = new();
        public void Bad(string s) { if (Violations.Count < 10) Violations.Add(s); }
    }

    private static SurfaceRun? _run;
    private static SurfaceRun Run => _run ??= RunSurface(25, FuzzSeeds, DeckSeeds);

    /// <summary>At each point, for every seat: the view equals the view of the same state with that seat's hidden cards permuted, and
    /// it holds no hidden id (f6a4b8c step 2); PendingFor and the seat handle route the request (A-1, item 1); the handle rejects a
    /// response for another seat; rejection probes naming hidden ids give the same reason after the permutation (item 2); and every
    /// 10th point, CardFacts answers the same for every definition in the game, own decklist always, opponent-only hidden never (item 4).</summary>
    internal static SurfaceRun RunSurface(int every, int fuzzSeeds, int deckSeeds)
    {
        var r = new SurfaceRun();
        int point = 0;
        r.Games = Drive((at, eng) =>
        {
            r.Points++;
            var s = eng.State;
            var rng = new Random(r.Points * 7919 + 17);
            bool facts = point++ % 10 == 0;
            for (int seat = 0; seat < s.Players.Length; seat++)
            {
                var hidden = HiddenIds(s, seat, SeenIds(eng, seat));
                var v1 = eng.ViewFor(seat);
                var perm = eng.TestFork(Permute(s, seat, rng, SeenIds(eng, seat)));
                var v2 = perm.ViewFor(seat);
                r.Views++;
                string c1 = Canon(v1), c2 = Canon(v2);
                if (c1 != c2) r.Bad($"{at} seat {seat}: view changed when hidden cards were permuted");
                foreach (var id in IdsIn(v1)) if (hidden.Contains(id) && s.Objects[id].Zone != Zone.Exile) r.Bad($"{at} seat {seat}: view shows hidden id {id}");
                if (s.Combat is { } cb)
                {
                    r.CombatViews++;
                    foreach (var a in cb.Attackers.Where(a => !a.RemovedFromCombat && !cb.RemovedFromCombat.Contains(a.AttackerId)))
                        if (v1.Battlefield.FirstOrDefault(p => p.ObjectId == a.AttackerId) is { } pv && pv.AttackingPlayer != a.DefenderPlayerIndex)
                            r.Bad($"{at}: attacker {a.AttackerId} shows AttackingPlayer {pv.AttackingPlayer}");
                    foreach (var b in cb.Blockers.Where(b => !cb.RemovedFromCombat.Contains(b.BlockerId)))
                        if (v1.Battlefield.FirstOrDefault(p => p.ObjectId == b.BlockerId) is { } bv && !bv.BlockingAttackers.Contains(b.AttackerId))
                            r.Bad($"{at}: blocker {b.BlockerId} doesn't show attacker {b.AttackerId}");
                }

                // A-1 / item 1: routing and the seat handle.
                r.PendingChecks++;
                var pend = eng.Pending;
                var want = pend != null && pend.PlayerIndex == seat ? pend : null;
                var handle = eng.Seat(seat);
                if (!ReferenceEquals(eng.PendingFor(seat), want) || !ReferenceEquals(handle.Pending(), want))
                    r.Bad($"{at} seat {seat}: PendingFor/Seat.Pending routed a request for seat {pend?.PlayerIndex}");
                if (pend != null)
                {
                    int other = (pend.PlayerIndex + 1) % s.Players.Length;
                    // A handle for the deciding seat given a response that claims another seat, and the reverse.
                    var lie = eng.TestFork();
                    var claimOther = new PriorityActionResponse(pend.RequestId, other, PriorityActionType.Pass);
                    var claimSelf = new PriorityActionResponse(pend.RequestId, pend.PlayerIndex, PriorityActionType.Pass);
                    if (seat == pend.PlayerIndex)
                    {
                        if (lie.Seat(seat).Submit(claimOther).Ok) r.Bad($"{at}: seat {seat}'s handle accepted a response for seat {other}");
                        if (lie.Seat(other).Submit(claimSelf).Ok) r.Bad($"{at}: seat {other}'s handle accepted a response for seat {seat}");
                        if (lie.Log.Count != eng.Log.Count) r.Bad($"{at}: a rejected handle submit logged something");
                        r.SeatRejections += 2;
                        Probe(at, eng, perm, pend, hidden, r);
                    }
                }

                // Item 4: card facts.
                if (facts && eng.Log[0] is GameCreatedEvent gc)
                {
                    var own = gc.Decklists[seat].ToHashSet();
                    var visible = new HashSet<string>(IdsIn(v1).Where(id => s.Objects.ContainsKey(id)).Select(id => s.Objects[id].DefinitionId));
                    foreach (var def in gc.Decklists.SelectMany(d => d).Distinct().OrderBy(d => d, StringComparer.Ordinal))
                    {
                        r.FactsChecked++;
                        var f1 = handle.CardFacts(def);
                        var f2 = perm.Seat(seat).CardFacts(def);
                        if ((f1 == null) != (f2 == null)) r.Bad($"{at} seat {seat}: CardFacts({def}) changed when hidden cards were permuted");
                        if (own.Contains(def) && f1 == null) r.Bad($"{at} seat {seat}: no facts for {def} in its own deck");
                        bool inHiddenOnly = !own.Contains(def) && !visible.Contains(def) && !(want is PriorityActionRequest pq && pq.Available.Any(a => a.DefinitionId == def))
                            && !Adventures(eng, def).Any(x => own.Contains(x) || visible.Contains(x));
                        if (inHiddenOnly && f1 != null) r.Bad($"{at} seat {seat}: facts for {def}, which it may not know");
                    }
                }
            }
        }, every, fuzzSeeds, deckSeeds);
        return r;
    }

    private static IEnumerable<string> Adventures(GameEngine eng, string def)
    {
        if (eng.Cards.TryGet(def, out var d) && d != null)
        {
            if (d.AdventureId != null) yield return d.AdventureId;
            if (d.AdventureOf != null) yield return d.AdventureOf;
        }
    }

    /// <summary>Item 2: answers that name hidden ids, sent on a fork of the real state and on the permuted fork; both are rejected
    /// with byte-identical reasons. Every submit path that takes an object id from the caller is probed when its request is pending.</summary>
    private static void Probe(string at, GameEngine eng, GameEngine perm, DecisionRequest pend, HashSet<int> hidden, SurfaceRun r)
    {
        var s = eng.State;
        // Up to three hidden ids: the top of each library and the first card of each other hand, in seat order.
        var ids = s.Players.SelectMany(p => p.Library.Take(1).Concat(p.Index != pend.PlayerIndex ? p.Hand.Take(1) : Enumerable.Empty<int>()))
            .Where(hidden.Contains).Distinct().Take(3).ToList();
        // 0.3.37: a search shows the searcher every card of the searched library (701.23a, SearchLibraryRequest.Cards), so those are
        // not hidden from this request. With them probed, the permuted fork (whose library identities differ from the request's)
        // could legally find one (seen at 4-player fuzz seed 28 once batch 2 changed the permutation stream).
        if (pend is SearchLibraryRequest seen) ids.RemoveAll(seen.Cards.Contains);
        if (ids.Count == 0) return;
        int q = pend.RequestId, pi = pend.PlayerIndex;
        var probes = new List<DecisionResponse>();
        foreach (var id in ids)
        {
            switch (pend)
            {
                case PriorityActionRequest:
                    foreach (var t in new[] { PriorityActionType.PlayLand, PriorityActionType.CastSpell, PriorityActionType.CastAdventure, PriorityActionType.ActivateManaAbility })
                        probes.Add(new PriorityActionResponse(q, pi, t, id));
                    probes.Add(new PriorityActionResponse(q, pi, PriorityActionType.ActivateAbility, id, 0));
                    probes.Add(new PriorityActionResponse(q, pi, PriorityActionType.ActivateAbility, id, 1));
                    break;
                case TargetSelectionRequest:
                    probes.Add(new TargetSelectionResponse(q, pi, ImmutableArray.Create(new Target(TargetType.Permanent, id)))); break;
                case ChooseCopyTargetsRequest:
                    probes.Add(new ChooseCopyTargetsResponse(q, pi, ImmutableArray.Create(new Target(TargetType.Permanent, id)))); break;
                case AbilityTargetsRequest:
                    probes.Add(new AbilityTargetsResponse(q, pi, ImmutableArray.Create(new Target(TargetType.Permanent, id)))); break;
                case DiscardRequest dr:
                    probes.Add(new DiscardResponse(q, pi, Enumerable.Repeat(id, dr.CountToDiscard).ToImmutableArray())); break;
                case BottomCardsRequest br:
                    probes.Add(new BottomCardsResponse(q, pi, Enumerable.Repeat(id, br.CountToBottom).ToImmutableArray())); break;
                case DeclareAttackersRequest:
                    probes.Add(new DeclareAttackersResponse(q, pi, ImmutableArray.Create(new AttackAssignment(id, (pi + 1) % s.Players.Length)))); break;
                case DeclareBlockersRequest db when db.Attackers.Length > 0:
                    probes.Add(new DeclareBlockersResponse(q, pi, ImmutableArray.Create(new BlockAssignment(id, db.Attackers[0].AttackerId)))); break;
                case SearchLibraryRequest:
                    probes.Add(new SearchLibraryResponse(q, pi, ImmutableArray.Create(id))); break;
                case TriggerOrderRequest:
                    probes.Add(new TriggerOrderResponse(q, pi, ImmutableArray.Create(id))); break;
                case OrderBlockersRequest:
                    probes.Add(new OrderBlockersResponse(q, pi, ImmutableArray.Create(id))); break;
            }
        }
        foreach (var resp in probes)
        {
            var a = eng.TestFork().SubmitDecision(resp);
            var b = perm.TestFork().SubmitDecision(resp);
            r.Probes++;
            r.Kinds.Add(pend.GetType().Name + (resp is PriorityActionResponse pr ? ":" + pr.Action : ""));
            if (a.Ok || b.Ok) { r.Bad($"{at}: probe {resp} with a hidden id was accepted"); continue; }
            if (a.Rejection!.Reason != b.Rejection!.Reason)
                r.Bad($"{at}: rejection differs when hidden cards are permuted: '{a.Rejection.Reason}' vs '{b.Rejection.Reason}'");
        }
    }

    // ------------------------------------------------------------------ tests: non-interference, routing, probes, facts
    [MtgTest]
    public static void Test_PS_NonInterference_ViewsRoutingProbesAndFacts()
    {
        var r = Run;
        r.ProbeKinds = r.Kinds.Count;
        Console.WriteLine($"PS-NONINTERFERENCE games={r.Games} points={r.Points} views={r.Views} combatViews={r.CombatViews} pendingChecks={r.PendingChecks} " +
            $"seatRejections={r.SeatRejections} probes={r.Probes} probeKinds={r.ProbeKinds} [{string.Join(",", r.Kinds.OrderBy(k => k))}] facts={r.FactsChecked}");
        Assert.True(r.Violations.Count == 0, "violations: " + string.Join(" | ", r.Violations));
        Assert.True(r.Games == FuzzSeeds + DeckSeeds && r.Views > 1000 && r.Probes > 1000 && r.FactsChecked > 1000 && r.CombatViews > 0,
            $"the run is too small: games {r.Games} views {r.Views} probes {r.Probes} facts {r.FactsChecked} combat {r.CombatViews}");
    }

    /// <summary>Ablation (f6a4b8c step 2): one opponent hand card's definition id in the view is caught; the hand size alone is not.</summary>
    [MtgTest]
    public static void Test_PS_NonInterference_Ablation_LeakedHandCardIsCaught()
    {
        var clean = RunSurface(25, 3, 0);
        Assert.True(clean.Violations.Count == 0, "clean run: " + string.Join(" | ", clean.Violations)); // hand sizes are in every view
        GameEngine.TestViewAblation = GameEngine.ViewAblation.LeakOpponentHandDef;
        try
        {
            var r = RunSurface(25, 3, 0);
            Assert.True(r.Violations.Any(v => v.Contains("view changed")), "the leaked definition id was not caught");
        }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }

    /// <summary>Ablation (item 2): the named rejection messages for hidden ids are caught by the probes.</summary>
    [MtgTest]
    public static void Test_PS_RejectionProbes_Ablation_NamedHiddenCardIsCaught()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.NamedHiddenRejection;
        try
        {
            var r = RunSurface(25, 3, 0);
            Assert.True(r.Violations.Any(v => v.Contains("rejection differs")), "a named rejection for a hidden id was not caught");
        }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }

    /// <summary>Ablation (item 4): facts for any loaded definition are caught (an opponent-only card answers).</summary>
    [MtgTest]
    public static void Test_PS_CardFacts_Ablation_AnyLoadedIsCaught()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.CardFactsForAnyLoaded;
        try
        {
            var r = RunSurface(25, 3, 0);
            Assert.True(r.Violations.Any(v => v.Contains("which it may not know")), "facts for an opponent-only card were not caught");
        }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }

    // ------------------------------------------------------------------ Payable / Affordable agreement (f6a4b8c step 2, f6653ff item 3)
    internal sealed class AffordRun
    {
        public int Points, Actions, PayableChecked, NotPayableChecked, PlansFollowed, NewActivationOffers, NotAffordableChecked, LeavesTried, Interrupted, SkippedBig;
        public readonly List<string> Violations = new();
        public void Bad(string s) { if (Violations.Count < 10) Violations.Add(s); }
    }

    /// <summary>At priority requests: every action marked payable is submitted on a fork and completed (choices answered) without a
    /// mana rejection; every cast marked not payable is rejected for mana at payment; every action marked affordable and not payable
    /// succeeds when its plan is followed first; every cast marked not affordable stays unpayable after activating every offered
    /// {T}-only mana source, for every colour choice (up to 256 combinations; larger points are counted and skipped).</summary>
    internal static AffordRun RunAfford(int every, int fuzzSeeds, int deckSeeds)
    {
        var r = new AffordRun();
        Drive((at, eng) =>
        {
            if (eng.Pending is not PriorityActionRequest pr) return;
            r.Points++;
            int pi = pr.PlayerIndex;
            foreach (var a in pr.Available)
            {
                if (a.Type is PriorityActionType.Pass or PriorityActionType.PlayLand or PriorityActionType.ActivateManaAbility) continue;
                r.Actions++;
                if (a.Type == PriorityActionType.ActivateAbility && !a.Payable) r.NewActivationOffers++;
                if (a.Payable && !a.Affordable) r.Bad($"{at}: {a} payable but not affordable");
                if (a.Payable && !a.ManaPlan.IsEmpty) r.Bad($"{at}: {a} is payable but carries a plan");
                if (!a.Payable && a.Affordable && a.ManaPlan.IsEmpty && GameEngine.TestViewAblation == GameEngine.ViewAblation.None) r.Bad($"{at}: {a} is affordable, not payable, and has no plan");
                if (!a.Affordable && !a.ManaPlan.IsEmpty) r.Bad($"{at}: {a} has a plan but is not affordable");
                if (a.Payable)
                {
                    r.PayableChecked++;
                    var why = Complete(eng.TestFork(), pr, a, out bool interrupted);
                    if (why != null) r.Bad($"{at}: payable {a.Type} {a.DefinitionId} failed: {why}");
                    continue;
                }
                if (a.Type is PriorityActionType.CastSpell or PriorityActionType.CastAdventure)
                {
                    r.NotPayableChecked++;
                    // 0.3.34 (601.2g, D68): a cast the pool can't pay asks for mana sources while paying when they cover it.
                    var nf = eng.TestFork();
                    int nm = nf.Log.Count;
                    var why = Complete(nf, pr, a, out _);
                    bool tapped = nf.Log.Skip(nm).OfType<DecisionLoggedEvent>().Any(e => e.Request is ManaSourcesRequest);
                    if (why == null && !tapped) r.Bad($"{at}: {a.Type} {a.DefinitionId} marked not payable was cast with the pool");
                    else if (why == null && !a.Affordable) r.Bad($"{at}: {a.Type} {a.DefinitionId} marked not affordable was paid by tapping while paying");
                    else if (why != null && !IsManaRefusal(why)) r.Bad($"{at}: not payable {a.DefinitionId} rejected, but not for mana: {why}");
                    else if (why != null && a.Affordable) r.Bad($"{at}: affordable {a.DefinitionId} not paid by tapping while paying: {why}");
                }
                else
                {
                    // An activation offered only with a plan: submitted before its plan is paid, it goes on (601.2g via 602.2b).
                    // 0.3.34 (601.2c, D68): a targeted one goes on to its targets (the sources are asked while paying). 0.3.36 (F3):
                    // an untargeted one goes on to the sources request (or a cost choice before it) when they pay.
                    var af = eng.TestFork();
                    var rej = af.SubmitDecision(new PriorityActionResponse(pr.RequestId, pi, a.Type, a.CardObjectId, a.AbilityIndex));
                    if (rej.Ok && af.Pending is AbilityTargetsRequest) { }
                    else if (rej.Ok && a.Affordable && af.Pending is ManaSourcesRequest or AbilityCostChoiceRequest) { }
                    else if (rej.Ok || !(IsManaRefusal(rej.Rejection!.Reason) || rej.Rejection.Reason.Contains("could pay for")))
                        r.Bad($"{at}: unpaid activation {a.DefinitionId}#{a.AbilityIndex}: {(rej.Ok ? "accepted" : rej.Rejection!.Reason)}");
                }
                if (a.Affordable)
                {
                    var f = eng.TestFork();
                    string? fail = FollowPlan(f, pi, a.ManaPlan, out bool interrupted);
                    if (interrupted) { r.Interrupted++; continue; }
                    if (fail != null) { r.Bad($"{at}: plan for {a.Type} {a.DefinitionId} failed at a step: {fail}"); continue; }
                    r.PlansFollowed++;
                    var why = Complete(f, (PriorityActionRequest)f.Pending!, a, out bool intr2);
                    if (why != null) r.Bad($"{at}: {a.Type} {a.DefinitionId} after its plan: {why}");
                }
            }
            // Not affordable: activate every {T}-only mana source, every colour choice, and look for a leaf that pays.
            var notAff = pr.Available.Where(a => a.Type is PriorityActionType.CastSpell or PriorityActionType.CastAdventure && !a.Affordable).ToList();
            if (notAff.Count == 0) return;
            var sources = pr.Available.Where(a => a.Type == PriorityActionType.ActivateManaAbility
                || a.Type == PriorityActionType.ActivateAbility && a.Payable && TapOnlyMana(eng, a)).GroupBy(a => a.CardObjectId).ToList();
            long combos = 1;
            foreach (var g in sources) combos *= Math.Max(1, g.Count()) * 5; // an upper bound (any-colour choices)
            if (combos > 4096 && sources.Count > 0) { r.SkippedBig++; return; }
            r.NotAffordableChecked += notAff.Count;
            void Leaf(GameEngine f)
            {
                r.LeavesTried++;
                var pool = f.State.Players[pi].Mana;
                foreach (var a in notAff)
                {
                    bool paid = a.Type == PriorityActionType.CastSpell ? CastWaysTests.PoolPays(f, pi, a.CardObjectId, pool)
                        : pool.CanPay(Costs.SpellTotal(f.State, f.Cards, pi, f.Cards.Get(a.DefinitionId), ImmutableArray<Target>.Empty));
                    if (paid) r.Bad($"{at}: {a.DefinitionId} marked not affordable is paid after tapping every source (pool {pool})");
                }
            }
            void Dfs(GameEngine f, int i)
            {
                if (r.LeavesTried > 200000) return;
                if (i == sources.Count) { Leaf(f); return; }
                foreach (var act in sources[i])
                {
                    var g = f.TestFork();
                    var p = (PriorityActionRequest)g.Pending!;
                    var res = g.SubmitDecision(new PriorityActionResponse(p.RequestId, pi, act.Type, act.CardObjectId, act.AbilityIndex));
                    if (!res.Ok) continue;
                    if (g.Pending is ManaChoiceRequest mc && mc.PlayerIndex == pi)
                    {
                        for (int k = 0; k < mc.Options.Length; k++)
                        {
                            var h = g.TestFork();
                            if (h.SubmitDecision(new ManaChoiceResponse(mc.RequestId, pi, k)).Ok && h.Pending is PriorityActionRequest { PlayerIndex: var hp } && hp == pi) Dfs(h, i + 1);
                        }
                    }
                    else if (g.Pending is PriorityActionRequest { PlayerIndex: var gp } && gp == pi) Dfs(g, i + 1);
                }
            }
            if (sources.Count == 0) Leaf(eng.TestFork()); else Dfs(eng.TestFork(), 0);
        }, every, fuzzSeeds, deckSeeds);
        return r;
    }

    /// <summary>A {T}-only mana ability (the test's own reading of the card, independent of the engine's PlanSources).</summary>
    private static bool TapOnlyMana(GameEngine eng, AvailableAction a)
    {
        if (!eng.State.Objects.TryGetValue(a.CardObjectId, out var o) || !EffectHooks.TryEffectiveDef(o, eng.State, eng.Cards, out var d) || d?.Activated == null) return false;
        if (a.AbilityIndex < 0 || a.AbilityIndex >= d.Activated.Count) return false;
        var ab = d.Activated[a.AbilityIndex];
        return ab.IsManaAbility && ab.Costs == new AbilityCosts(Tap: true) && ab.Effects.All(e => e.Effect == CardEffect.AddMana && !e.Optional);
    }

    /// <summary>Submit each plan step on <paramref name="f"/> (answering a ManaChoiceRequest with the step's colour). Null when every step
    /// was accepted and the seat holds priority again; interrupted when something else is asked first (a trigger, another seat).</summary>
    internal static string? FollowPlan(GameEngine f, int pi, ImmutableArray<ManaStep> plan, out bool interrupted)
    {
        interrupted = false;
        foreach (var st in plan)
        {
            if (f.Pending is not PriorityActionRequest p || p.PlayerIndex != pi) { interrupted = true; return null; }
            var res = f.SubmitDecision(new PriorityActionResponse(p.RequestId, pi, st.Type, st.ObjectId, st.AbilityIndex));
            if (!res.Ok) return res.Rejection!.Reason;
            if (f.Pending is ManaChoiceRequest mc && mc.PlayerIndex == pi)
            {
                int k = st.Choice is ManaColor c ? mc.Options.IndexOf(c) : -1;
                if (k < 0) return $"the step names colour {st.Choice} but the ability offers {string.Join(",", mc.Options)}";
                res = f.SubmitDecision(new ManaChoiceResponse(mc.RequestId, pi, k));
                if (!res.Ok) return res.Rejection!.Reason;
            }
            else if (st.Choice != null) return "the step names a colour but no choice was asked";
        }
        if (f.Pending is not PriorityActionRequest { PlayerIndex: var q } || q != pi) interrupted = true;
        return null;
    }

    /// <summary>Submit <paramref name="a"/> and answer what follows until the action is done: targets (a cast's first option), costs (option 0), mana (the engine's default allocation, or option 0). Null on success, else the reason.</summary>
    /// <summary>A rejection for mana. 0.3.40 (D75): a cast or activation nothing can pay for is refused at its start with "Can't cast X:
    /// it costs …" / "Can't activate X: it costs …" (was "Insufficient mana …" at the payment step).</summary>
    internal static bool IsManaRefusal(string why) => why.Contains("Insufficient mana")
        || (why.StartsWith("Can't cast ") || why.StartsWith("Can't activate ")) && why.Contains(": it costs ");

    internal static string? Complete(GameEngine f, PriorityActionRequest pr, AvailableAction a, out bool interrupted)
    {
        interrupted = false;
        var res = f.SubmitDecision(new PriorityActionResponse(f.Pending!.RequestId, pr.PlayerIndex, a.Type, a.CardObjectId, a.AbilityIndex));
        if (!res.Ok) return res.Rejection!.Reason;
        for (int guard = 0; guard < 10; guard++)
        {
            var p = f.Pending;
            if (p == null || p.PlayerIndex != pr.PlayerIndex || p is PriorityActionRequest) return null;
            switch (p)
            {
                case TargetSelectionRequest ts:
                    {
                        // "any number of" (Min 0) with nothing to target: none is a legal answer (601.2c).
                        res = f.SubmitDecision(new TargetSelectionResponse(ts.RequestId, ts.PlayerIndex, ts.Options.IsEmpty ? ImmutableArray<Target>.Empty : ImmutableArray.Create(new Target(ts.Options[0].Type, ts.Options[0].Id))));
                        break;
                    }
                case ManaPaymentRequest mp:
                    res = f.SubmitDecision(new ManaPaymentResponse(mp.RequestId, mp.PlayerIndex, null));
                    if (res.Ok) return null;
                    break;
                case AbilityTargetsRequest at:
                    if (at.Options.IsEmpty) return "no payable ability target";
                    res = f.SubmitDecision(new AbilityTargetsResponse(at.RequestId, at.PlayerIndex, ImmutableArray.Create(new Target(at.Options[0].Type, at.Options[0].Id))));
                    break;
                case AbilityCostChoiceRequest ac:
                    res = f.SubmitDecision(new AbilityCostChoiceResponse(ac.RequestId, ac.PlayerIndex, 0)); break;
                case AlternativeCostRequest wy: // D101: the first way that can be paid (none: the first, for its refusal)
                    res = f.SubmitDecision(new AlternativeCostResponse(wy.RequestId, wy.PlayerIndex, Math.Max(0, wy.Options.ToList().FindIndex(o => o.Affordable)))); break;
                case ChooseModesRequest cm: // D95: the first modes that can be chosen
                    res = f.SubmitDecision(new ChooseModesResponse(cm.RequestId, cm.PlayerIndex, cm.Options.Where(o => o.Legal).Take(cm.Least).Select(o => o.Index).ToImmutableArray())); break;
                case ChooseXRequest xq: // D96: "affordable" means payable at X = 0
                    res = f.SubmitDecision(new ChooseXResponse(xq.RequestId, xq.PlayerIndex, 0)); break;
                case GiftRequest gr:
                    res = f.SubmitDecision(new GiftResponse(gr.RequestId, gr.PlayerIndex, null)); break;
                case AbilityManaPaymentRequest am:
                    res = f.SubmitDecision(new AbilityManaPaymentResponse(am.RequestId, am.PlayerIndex, 0));
                    if (res.Ok) return null;
                    break;
                case ManaSourcesRequest ms: // 0.3.34 (601.2g): the engine's suggestion
                    res = f.SubmitDecision(ManaSourcesBot.Respond(ms, null));
                    break;
                default:
                    return null; // the action went through and something else is asked (a mana choice, a trigger): done
            }
            if (!res.Ok) return res.Rejection!.Reason;
        }
        return null;
    }

    private static AffordRun? _afford;
    private static AffordRun Afford => _afford ??= RunAfford(40, FuzzSeeds, DeckSeeds);

    [MtgTest]
    public static void Test_PS_PayableAndAffordable_AgreeWithTheEngine()
    {
        var r = Afford;
        Console.WriteLine($"PS-AFFORDABLE points={r.Points} actions={r.Actions} payableChecked={r.PayableChecked} notPayableChecked={r.NotPayableChecked} " +
            $"plansFollowed={r.PlansFollowed} newActivationOffers={r.NewActivationOffers} notAffordableChecked={r.NotAffordableChecked} leaves={r.LeavesTried} " +
            $"interrupted={r.Interrupted} skippedBig={r.SkippedBig}");
        Assert.True(r.Violations.Count == 0, "violations: " + string.Join(" | ", r.Violations));
        Assert.True(r.PayableChecked > 100 && r.NotPayableChecked > 100 && r.PlansFollowed > 100 && r.NotAffordableChecked > 10 && r.NewActivationOffers > 0,
            "the run is too small or never needed a plan");
    }

    /// <summary>Ablation (item 3): plans one step short fail when followed.</summary>
    [MtgTest]
    public static void Test_PS_Affordable_Ablation_PlanMissingAStepIsCaught()
    {
        GameEngine.TestViewAblation = GameEngine.ViewAblation.PlanDropsStep;
        try
        {
            var r = RunAfford(40, 5, 0);
            Assert.True(r.Violations.Any(v => v.Contains("after its plan")), "a plan missing a step was not caught");
        }
        finally { GameEngine.TestViewAblation = GameEngine.ViewAblation.None; }
    }

    /// <summary>Item 3's log change, bounded: each fuzz game (seeds 0-49) run with the new offers hidden and shown has the same events,
    /// except that a logged priority request may list extra ActivateAbility entries (each marked not payable when the request was
    /// made); removing them gives the hidden run's request byte for byte, and every response is identical.</summary>
    [MtgTest]
    public static void Test_PS_NewOffers_OnlyGrowTheLoggedPriorityRequests()
    {
        List<GameEvent> RunGame(ulong seed, bool hide)
        {
            List<GameEvent>? log = null;
            GameEngine.TestHideAffordableOffers = hide;
            FuzzTests.OnGameEnd = (_, eng) => log = eng.Log.ToList();
            try { FuzzTests.RunOneManaAwareSeed(seed); }
            finally { FuzzTests.OnGameEnd = null; GameEngine.TestHideAffordableOffers = false; }
            return log!;
        }
        static string J(object o) => GameSerialization.LogToJson(new List<GameEvent> { (GameEvent)o });
        int grown = 0, extra = 0, gamesChanged = 0;
        for (ulong seed = 0; seed < 50; seed++)
        {
            var a = RunGame(seed, true);
            var b = RunGame(seed, false);
            Assert.Equal(a.Count, b.Count, $"seed {seed}: event count");
            bool changed = false;
            for (int i = 0; i < a.Count; i++)
            {
                if (J(a[i]) == J(b[i])) continue;
                changed = true;
                Assert.True(a[i] is DecisionLoggedEvent { Request: PriorityActionRequest } && b[i] is DecisionLoggedEvent { Request: PriorityActionRequest },
                    $"seed {seed} event {i}: a difference outside a logged priority request: {a[i].GetType().Name}");
                var da = (DecisionLoggedEvent)a[i]; var db = (DecisionLoggedEvent)b[i];
                var ra = (PriorityActionRequest)da.Request; var rb = (PriorityActionRequest)db.Request;
                static (PriorityActionType, int, string, int) K(AvailableAction x) => (x.Type, x.CardObjectId, x.DefinitionId, x.AbilityIndex); // the logged fields
                var had = ra.Available.Select(K).ToHashSet();
                var added = rb.Available.Where(x => !had.Contains(K(x))).ToList();
                Assert.True(added.All(x => !x.Payable && x.Affordable && !x.ManaPlan.IsEmpty), $"seed {seed} event {i}: an added activation is offered with a plan");
                Assert.True(added.All(x => x.Type == PriorityActionType.ActivateAbility), $"seed {seed} event {i}: only activations are added");
                Assert.Equal(J(da), J(db with { Request = rb with { Available = rb.Available.Where(x => had.Contains(K(x))).ToImmutableArray() } }),
                    $"seed {seed} event {i}: the request without the added activations, and the response");
                grown++; extra += added.Count;
            }
            if (changed) gamesChanged++;
        }
        Console.WriteLine($"PS-NEWOFFERS seeds=50 gamesChanged={gamesChanged} requestsGrown={grown} activationsAdded={extra}");
        Assert.True(grown > 0, "no request grew: the new offers were never made");
    }

    // ------------------------------------------------------------------ status, replay, log text
    [MtgTest]
    public static void Test_PS_StatusAndVerifyReplay_OnFuzzGames()
    {
        int over = 0, checkedGames = 0;
        FuzzTests.OnGameEnd = (seed, eng) =>
        {
            checkedGames++;
            var st = eng.Status;
            Assert.Equal(eng.State.IsGameOver, st.IsGameOver, $"seed {seed}");
            Assert.Equal(eng.State.Winner, st.Winner, $"seed {seed}");
            Assert.Equal(eng.State.TurnNumber, st.TurnNumber, $"seed {seed}");
            if (st.IsGameOver) { over++; Assert.NotNull(st.EndReason, $"seed {seed}: a finished game says why"); }
            var rr = eng.VerifyReplay();
            Assert.True(rr.Equal && rr.Events == eng.Log.Count && rr.FirstDifference == null, $"seed {seed}: VerifyReplay {rr}");
            var bad = eng.TestFork(eng.State with { Players = eng.State.Players.SetItem(0, eng.State.Players[0] with { Life = eng.State.Players[0].Life + 1 }) });
            var br = bad.VerifyReplay();
            Assert.True(!br.Equal && br.FirstDifference == "players", $"seed {seed}: a changed life total is found ({br})");
        };
        try { for (ulong seed = 0; seed < 20; seed++) FuzzTests.RunOneManaAwareSeed(seed); }
        finally { FuzzTests.OnGameEnd = null; }
        Console.WriteLine($"PS-STATUS games={checkedGames} over={over}");
        Assert.True(over > 0, "no game ended");
    }

    /// <summary>Item 7: the log text has no "\r", also when the serializer writes Windows line endings; ablation: kept, it has.</summary>
    [MtgTest]
    public static void Test_PS_LogToJson_NoCarriageReturn()
    {
        var eng = TestHelpers.NewGame(new List<List<string>> { Enumerable.Repeat("forest", 40).ToList(), Enumerable.Repeat("island", 40).ToList() }, 3, TestHelpers.Cards());
        var log = eng.Log.ToList();
        string linux = GameSerialization.LogToJson(log);
        Assert.False(linux.Contains('\r'), "no \\r on this platform");
        try
        {
            GameSerialization.TestOsNewline = "\r\n";
            Assert.Equal(linux, GameSerialization.LogToJson(log), "Windows line endings are written as \\n");
            GameSerialization.TestKeepOsNewline = true;
            Assert.True(GameSerialization.LogToJson(log).Contains('\r'), "ablation: the OS newline kept");
        }
        finally { GameSerialization.TestOsNewline = null; GameSerialization.TestKeepOsNewline = false; }
    }

    /// <summary>The surface version and the seat handle's basics.</summary>
    [MtgTest]
    public static void Test_PS_SurfaceVersionAndSeatHandle()
    {
        Assert.Equal("1.33.0", PlayerApi.Version);
        var eng = TestHelpers.NewGame(new List<List<string>> { Enumerable.Repeat("forest", 40).ToList(), Enumerable.Repeat("island", 40).ToList() }, 3, TestHelpers.Cards());
        var p = eng.Pending!;
        var mine = eng.Seat(p.PlayerIndex);
        var theirs = eng.Seat(1 - p.PlayerIndex);
        Assert.True(ReferenceEquals(mine.Pending(), p) && theirs.Pending() == null, "routing");
        Assert.NotNull(mine.CardFacts(p.PlayerIndex == 0 ? "forest" : "island"), "own deck");
        Assert.Null(mine.CardFacts(p.PlayerIndex == 0 ? "island" : "forest"), "the other deck's only card is hidden");
        Assert.Null(mine.CardFacts("no_such_card"), "unknown");
        FuzzTests.ValidateState(eng);
        Assert.True(eng.VerifyReplay().Equal, "replay");
    }
}
