using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice J part 3 (ruling 8e30398): the leave-at-any-time test. In seeded games with 2–6 players, players leave at
/// random while the engine is waiting, and only machine-checkable properties are asserted (ruling §3): nothing throws, no
/// stall, a departed player is never asked, nothing resolves twice, no search is offered twice, revealed cards stay the
/// same, the turn carries on when the active player leaves (800.4j), state validates and replay matches. Who takes over a
/// departed player's choice is for the hand-written tests (PartBTests). Coverage is enforced: every DecisionRequest and
/// ReplacementResume subtype (by reflection) must be reached at a leave, by the random games or a forced setup.</summary>
public static class LeaveTests
{
    /// <summary>The fixed seed list (leave points are drawn from each seed's own stream).</summary>
    internal static readonly ulong[] Seeds = Enumerable.Range(1, 240).Select(i => (ulong)(i * 7919 + 13)).ToArray();
    internal const int MaxSteps = 2500, MaxTurns = 40;
    /// <summary>Stated bound on games that stop at the step or turn cap instead of finishing (counted, reported).</summary>
    internal const double MaxCapShare = 0.5;
    /// <summary>The leave test prints a warning above this many seconds (Sir, 2026-12-23: a slow CI machine is not a failure;
    /// ruling 2d60a72 F3 made it one).</summary>
    internal const double WarnSeconds = 180;

    internal sealed class Stats
    {
        public readonly Dictionary<string, int> Reached = new();
        public int Games, Leaves, CapHits;
        public void Reach(string kind) => Reached[kind] = Reached.GetValueOrDefault(kind) + 1;
    }

    /// <summary>Every kind of waiting, from the code: the DecisionRequest subtypes and the ReplacementResume subtypes
    /// (a 616.1 order is counted under its staged resume kind as well).</summary>
    internal static IReadOnlyList<string> AllKinds()
    {
        var asm = typeof(GameEngine).Assembly;
        var req = asm.GetTypes().Where(t => !t.IsAbstract && typeof(DecisionRequest).IsAssignableFrom(t)).Select(t => t.Name);
        var resumeBase = asm.GetType("MtgEngine.ReplacementResume")!;
        var res = asm.GetTypes().Where(t => !t.IsAbstract && resumeBase.IsAssignableFrom(t)).Select(t => "resume:" + t.Name);
        return req.Concat(res).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    internal static string KindOf(GameEngine eng)
        => eng.Pending is ReplacementOrderRequest ? "resume:" + eng.StagedResumeKind : eng.Pending?.GetType().Name ?? "none";

    // ------------------------------------------------------------------ deck building (fuzz-like, own stream)

    internal static GameEngine NewLeaveGame(ulong seed, out Random rng)
    {
        var pool = FuzzTests.ExamplePool();
        var db = pool?.db ?? TestHelpers.Cards();
        rng = new Random(unchecked((int)(seed & 0x7FFFFFFF) * 31 + 101));
        int nPlayers = 2 + (int)(seed % 5);
        var lands = new[] { "forest", "island", "swamp", "mountain", "plains" };
        var spells = new[] { "grizzly", "divination", "murder", "cancel", "twin_seer", "sky_drake", "giant_spider", "soul_warden",
            "loyal_squire", "anthem_bearer", "omen_heron", "cultivate", "rampant_growth", "dwarven_recruiter", "i_dwarf" }
            .Concat(pool?.exampleIds ?? Array.Empty<string>()).Concat(BCards.Ids).Concat(AeEquipmentTests.Ids)
            .Concat(PerchanceTriggerTests.FuzzIds).Concat(C1Tests.FuzzIds).ToArray();
        var decks = new List<List<string>>();
        for (int p = 0; p < nPlayers; p++)
        {
            var d = new List<string>();
            string land = lands[rng.Next(lands.Length)];
            for (int i = 0; i < 20; i++) d.Add(rng.NextDouble() < 0.75 ? land : lands[rng.Next(lands.Length)]);
            d.Add(HTests.PlateauId); d.Add(HTests.PlateauId);
            for (int i = 0; i < 18; i++) d.Add(spells[rng.Next(spells.Length)]);
            decks.Add(d);
        }
        return TestHelpers.NewGame(decks, seed, db);
    }

    // ------------------------------------------------------------------ one answer to whatever is pending

    /// <summary>A random legal answer (the mana-aware fuzz bot's choices, compacted). Returns false if nothing is pending.</summary>
    internal static bool Answer(GameEngine eng, Random rng)
    {
        var pend = eng.Pending;
        if (pend == null) return false;
        SubmitResult r = pend switch
        {
            MulliganRequest m => eng.SubmitDecision(new MulliganResponse(m.RequestId, m.PlayerIndex, rng.NextDouble() < 0.7 || eng.State.Players[m.PlayerIndex].MulligansTaken >= 2)),
            BottomCardsRequest b => eng.SubmitDecision(new BottomCardsResponse(b.RequestId, b.PlayerIndex, b.HandCardIds.OrderBy(_ => rng.Next()).Take(b.CountToBottom).ToImmutableArray())),
            PriorityActionRequest pr => eng.SubmitDecision(PickPriority(eng, pr, rng)),
            TargetSelectionRequest t => eng.SubmitDecision(new TargetSelectionResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(Pick(t.Options, rng)))),
            ManaPaymentRequest mp => eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, mp.PlayerIndex, null)),
            TriggerOrderRequest to => eng.SubmitDecision(new TriggerOrderResponse(to.RequestId, to.PlayerIndex, to.TriggerIds.OrderBy(_ => rng.Next()).ToImmutableArray())),
            ReplacementOrderRequest ro => eng.SubmitDecision(new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, ro.CandidateReplacementIds.OrderBy(_ => rng.Next()).ToImmutableArray())),
            EntryChoiceRequest ec => eng.SubmitDecision(new EntryChoiceResponse(ec.RequestId, ec.PlayerIndex, TestHelpers.EntryPick(ec, rng))), // 0.3.38 (D71)
            ChooseCopyTargetsRequest cc => eng.SubmitDecision(new ChooseCopyTargetsResponse(cc.RequestId, cc.PlayerIndex, CopyPicks(eng, cc, rng))),
            AbilityTargetsRequest at => eng.SubmitDecision(new AbilityTargetsResponse(at.RequestId, at.PlayerIndex, ImmutableArray.Create(Pick(at.Options, rng)))),
            AbilityCostChoiceRequest ac => eng.SubmitDecision(new AbilityCostChoiceResponse(ac.RequestId, ac.PlayerIndex, rng.Next(ac.Options.Length))),
            AbilityManaPaymentRequest am => eng.SubmitDecision(new AbilityManaPaymentResponse(am.RequestId, am.PlayerIndex, rng.Next(am.Options.Length))),
            ChooseManaMixRequest mm => eng.SubmitDecision(ManaMixTests.AnyMix(mm, rng)), // D102
            ManaChoiceRequest mc => eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, mc.PlayerIndex, rng.Next(mc.Options.Length))),
            ChooseSourceRequest cs => eng.SubmitDecision(new ChooseSourceResponse(cs.RequestId, cs.PlayerIndex, cs.Options[rng.Next(cs.Options.Length)])), // 0.3.42 (609.7a)
            ManaSourcesRequest ms => eng.SubmitDecision(ManaSourcesBot.Respond(ms, rng)), // 0.3.34 (601.2g)
            CommanderZoneChoiceRequest cz => eng.SubmitDecision(new CommanderZoneChoiceResponse(cz.RequestId, cz.PlayerIndex, rng.NextDouble() < 0.75)),
            OptionalEffectRequest oe => eng.SubmitDecision(new OptionalEffectResponse(oe.RequestId, oe.PlayerIndex, rng.NextDouble() < 0.75)), // 0.3.29
            SearchLibraryRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest => eng.SubmitDecision(SearchBot.Respond(pend, rng)!),
            DiscardRequest dr => eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, dr.HandCardIds.OrderBy(_ => rng.Next()).Take(dr.CountToDiscard).ToImmutableArray())),
            DeclareAttackersRequest da => AttackCostBot.Declare(eng, da, da.LegalAttackers
                .Where(o => !o.CanAttackPlayerIndices.IsEmpty && rng.NextDouble() < 0.5)
                .Select(o => new AttackAssignment(o.CreatureId, o.CanAttackPlayerIndices[rng.Next(o.CanAttackPlayerIndices.Length)])).ToImmutableArray()),
            AttackCostRequest ac => eng.SubmitDecision(AttackCostBot.Respond(ac, rng)), // 0.3.42 (D77)
            DeclareBlockersRequest db => AnswerBlockers(eng, db, rng),
            OrderBlockersRequest ob => eng.SubmitDecision(new OrderBlockersResponse(ob.RequestId, ob.PlayerIndex, ob.BlockerIds.OrderBy(_ => rng.Next()).ToImmutableArray())),
            ProliferateRequest pl => eng.SubmitDecision(new ProliferateResponse(pl.RequestId, pl.PlayerIndex, pl.Permanents, pl.Players)), // E9b
            LibraryLookRequest { Groups: not null } lg => eng.SubmitDecision(XCostTests.AnyTake(lg, rng)), // D96
            LibraryLookRequest ll => eng.SubmitDecision(new LibraryLookResponse(ll.RequestId, ll.PlayerIndex, ll.Eligible.Take(1).ToImmutableArray(), ImmutableArray<int>.Empty)), // E8b
            ChooseWordRequest cw => eng.SubmitDecision(new ChooseWordResponse(cw.RequestId, cw.PlayerIndex, cw.Options[0])), // E8b
            ChooseModesRequest md => eng.SubmitDecision(ModesTests.AnyModes(md, rng)), GiftRequest gf => eng.SubmitDecision(ModesTests.AnyGift(gf, rng)), // D95
            ChooseXRequest xq => eng.SubmitDecision(XCostTests.AnyX(xq, rng)), // D96
            AlternativeCostRequest al => eng.SubmitDecision(new AlternativeCostResponse(al.RequestId, al.PlayerIndex, al.Options.ToList().FindIndex(o => o.Affordable))), // E9a
            ChooseObjectsRequest co => eng.SubmitDecision(new ChooseObjectsResponse(co.RequestId, co.PlayerIndex, FuzzTests.AnyObjects(co, rng))),
            FreeCastRequest fq => eng.SubmitDecision(CastFreeTests.AnyFree(fq, rng)), // D100
            ScryRequest sq => eng.SubmitDecision(new ScryResponse(sq.RequestId, sq.PlayerIndex, sq.Cards.Take(1).ToImmutableArray(), sq.Cards.Skip(1).ToImmutableArray())), // 0.3.50
            LoopAnswerRequest lq => eng.SubmitDecision(new LoopAnswerResponse(lq.RequestId, lq.PlayerIndex)), // D126: accepted
            _ => throw new Exception("leave test: unknown request " + pend.GetType().Name),
        };
        if (!r.Ok) throw new Exception($"answer to {pend.GetType().Name} rejected: {r.Rejection?.Reason}");
        return true;
    }

    /// <summary>A random copy-target answer: empty ("keep the old targets", ruling 2d60a72 F4) a quarter of the time.</summary>
    internal static ImmutableArray<Target> CopyPicks(GameEngine eng, ChooseCopyTargetsRequest cc, Random rng)
        => rng.NextDouble() < 0.25 ? ImmutableArray<Target>.Empty : cc.Current is { } now ? NewPicks(eng, cc, now, rng)
            : cc.Options.OrderBy(_ => rng.Next()).Take(cc.Count ?? (cc.Mode != null ? 1 : eng.Cards.Get(cc.CopiedDefinitionId).TargetsRequired)).Select(o => new Target(o.Type, o.Id)).ToImmutableArray();

    /// <summary>115.7d: each target stays or changes; of several, each to one of the same player's (legal for "for each opponent" too).</summary>
    private static ImmutableArray<Target> NewPicks(GameEngine eng, ChooseCopyTargetsRequest cc, ImmutableArray<Target> now, Random rng)
    {
        int? Whose(Target t) => t.Type == TargetType.Permanent && eng.State.Objects.TryGetValue(t.Id, out var o) ? EffectHooks.DerivedController(o, eng.State, eng.Cards) : null;
        var picks = now.ToArray();
        for (int i = 0; i < picks.Length; i++)
        {
            if (rng.NextDouble() < 0.3) continue;
            var free = cc.Options.Select(o => new Target(o.Type, o.Id)).Where(t => !picks.Contains(t) && (picks.Length == 1 || Whose(t) == Whose(now[i]))).ToList();
            if (free.Count > 0) picks[i] = free[rng.Next(free.Count)];
        }
        return picks.ToImmutableArray();
    }

    /// <summary>Ruling 2d60a72 F2: a pending target, ability-target or copy-target request offers at least as many options as
    /// it requires (a target that may stay counts, legal or not: 115.7d). Null if it does, else the failure text.</summary>
    internal static string? TooFewOptions(GameEngine eng)
    {
        (int have, int need)? c = eng.Pending switch
        {
            TargetSelectionRequest t => (t.Options.Length, t.Mode != null ? 1 : eng.Cards.Get(t.DefinitionId).TargetsRequired),
            AbilityTargetsRequest a => (a.Options.Length, 1),
            ChooseCopyTargetsRequest cc => (cc.Current is { } now ? now.Union(cc.Options.Select(o => new Target(o.Type, o.Id))).Count() : cc.Options.Length, cc.Count ?? eng.Cards.Get(cc.CopiedDefinitionId).TargetsRequired),
            _ => null,
        };
        return c is { } x && x.have < x.need ? $"{eng.Pending!.GetType().Name} for p{eng.Pending.PlayerIndex} offers {x.have} option(s), needs {x.need}" : null;
    }

    private static Target Pick(ImmutableArray<TargetOption> opts, Random rng)
    {
        if (opts.IsEmpty) throw new Exception("a target request with no options");
        var o = opts[rng.Next(opts.Length)];
        return new Target(o.Type, o.Id);
    }

    private static SubmitResult AnswerBlockers(GameEngine eng, DeclareBlockersRequest db, Random rng)
    {
        var asg = db.LegalBlockers.Where(o => !o.CanBlockAttackerIds.IsEmpty && rng.NextDouble() < 0.5)
            .Select(o => new BlockAssignment(o.CreatureId, o.CanBlockAttackerIds[rng.Next(o.CanBlockAttackerIds.Length)])).ToList();
        var r = eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, asg.ToImmutableArray()));
        if (!r.Ok) r = eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, db.Suggested ?? ImmutableArray<BlockAssignment>.Empty)); // 0.3.42 (509.1c)
        return r;
    }

    private static PriorityActionResponse PickPriority(GameEngine eng, PriorityActionRequest pr, Random rng)
    {
        var mana = eng.State.Players[pr.PlayerIndex].Mana;
        var ok = new List<AvailableAction> { pr.Available[0] };
        foreach (var a in pr.Available.Skip(1))
        {
            if (a.Type == PriorityActionType.ActivateAbility && !a.Payable) continue; // 0.3.32: offered only with a mana plan (as FuzzTests)
            if (a.Type == PriorityActionType.CastSpell)
            {
                if (!eng.State.Objects.TryGetValue(a.CardObjectId, out var ho)) continue;
                var def = eng.Cards.Get(ho.DefinitionId);
                if (!mana.CanPay(Costs.CastTotal(eng.State, eng.Cards, pr.PlayerIndex, a.CardObjectId))) continue;
            }
            ok.Add(a);
        }
        var pick = ok.Count <= 1 || rng.NextDouble() < 0.35 ? ok[0] : ok[1 + rng.Next(ok.Count - 1)];
        return pick.Type == PriorityActionType.Pass
            ? new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)
            : new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, pick.Type, pick.CardObjectId, pick.AbilityIndex);
    }

    // ------------------------------------------------------------------ the checks

    /// <summary>Per-game watch: resolutions started (stack ids) and searches offered (resolving stack ids).</summary>
    internal sealed class Watch
    {
        public readonly HashSet<int> Resolved = new();
        public readonly HashSet<int> SearchCauses = new();
        public int LastSearchRequest = -1;
        public string Where = "";
    }

    [ThreadStatic] private static Dictionary<GameEngine, Watch>? _watches;
    private static void OnResolve(GameEngine eng, int stackId)
    {
        if (_watches == null || !_watches.TryGetValue(eng, out var w)) return;
        if (!w.Resolved.Add(stackId)) throw new Exception($"{w.Where}: stack item {stackId} resolves twice");
    }

    internal static Watch Begin(GameEngine eng, string where)
    {
        _watches ??= new Dictionary<GameEngine, Watch>(ReferenceEqualityComparer.Instance);
        var w = new Watch { Where = where };
        _watches[eng] = w;
        GameEngine.TestOnResolveStart = OnResolve;
        return w;
    }
    internal static void End(GameEngine eng) { _watches?.Remove(eng); if (_watches is { Count: 0 }) GameEngine.TestOnResolveStart = null; }

    /// <summary>Checks after any engine call: no stall, nobody departed is asked, no search offered twice.</summary>
    internal static void AfterCall(GameEngine eng, Watch w)
    {
        if (eng.State.IsGameOver) return;
        var p = eng.Pending ?? throw new Exception($"{w.Where}: stall (game unfinished, nothing pending)");
        if (!eng.State.Players[p.PlayerIndex].IsAlive) throw new Exception($"{w.Where}: departed player {p.PlayerIndex} asked ({p.GetType().Name})");
        if (TooFewOptions(eng) is { } few) throw new Exception($"{w.Where}: {few}");
        if (p is SearchLibraryRequest sq && sq.RequestId != w.LastSearchRequest)
        {
            w.LastSearchRequest = sq.RequestId;
            if (eng.StagedSearchCause is int c && c >= 0 && !w.SearchCauses.Add(c)) throw new Exception($"{w.Where}: search offered again for stack {c}");
        }
    }

    /// <summary>One leave with every check (ruling §3).</summary>
    internal static void CheckedLeave(GameEngine eng, int leaver, Watch w, Stats st)
    {
        string kind = KindOf(eng);
        st.Reach(kind);
        if (eng.Pending is ReplacementOrderRequest) st.Reach(nameof(ReplacementOrderRequest));
        st.Leaves++;
        var before = eng.Pending;
        // Leaving in cleanup: the turn completes as it would (514.3), so only earlier steps are checked.
        bool wasActive = eng.State.ActivePlayer == leaver && eng.State.Status == GameStatus.InProgress && eng.State.Step != TurnStep.Cleanup;
        int turn = eng.State.TurnNumber, mark = eng.Log.Count;
        string where = w.Where;
        w.Where = $"{where} leave(p{leaver}, while {kind} for p{before?.PlayerIndex})";
        try { eng.LeavePlayer(leaver); }
        catch (Exception ex) { throw new Exception($"{w.Where}: threw: {ex.Message}", ex); }
        AfterCall(eng, w);
        if (!eng.State.IsGameOver)
        {
            // Revealed cards stay the same: a kept arrangement or assignment is the same request (B6).
            if (before is ArrangeLibraryTopRequest or AssignFoundCardsRequest or SearchLibraryRequest && before.PlayerIndex != leaver
                && !ReferenceEquals(before, eng.Pending) && eng.Pending?.RequestId != before.RequestId)
                throw new Exception($"{w.Where}: {before.GetType().Name} for p{before.PlayerIndex} changed (revealed cards must stay the same)");
            // 800.4j: the turn carries on without its active player.
            if (wasActive && (eng.State.TurnNumber != turn || eng.Log.Skip(mark).OfType<TurnStartedEvent>().Any()))
                throw new Exception($"{w.Where}: the active player left and the turn ended (800.4j)");
        }
        FuzzTests.ValidateState(eng);
        if (!GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())))
            throw new Exception($"{w.Where}: replay-from-log mismatch");
        w.Where = where;
    }

    /// <summary>One seeded game: answer randomly; at drawn steps, a random player still in the game leaves.</summary>
    internal static void RunLeaveGame(ulong seed, Stats st)
    {
        var eng = NewLeaveGame(seed, out var rng);
        var lrng = new Random(unchecked((int)(seed * 131 + 7)));
        var w = Begin(eng, $"seed {seed}");
        try
        {
            st.Games++;
            int n = eng.State.Players.Length;
            // Leaves: n-1 at most (the last leave ends the game). Each step leaves with a small chance while priority is pending
            // and a large one at any rarer kind of waiting, so the rare kinds are reached.
            int leavesLeft = n - 1;
            int steps = 0;
            while (!eng.State.IsGameOver && eng.State.TurnNumber <= MaxTurns && steps < MaxSteps && eng.Log.Count < FuzzTests.LogCap)
            {
                w.Where = $"seed {seed} step {steps}";
                double pl = eng.Pending switch
                {
                    PriorityActionRequest => 0.003,
                    MulliganRequest or BottomCardsRequest => 0.01,
                    ManaPaymentRequest or DiscardRequest or DeclareAttackersRequest or TargetSelectionRequest or AbilityManaPaymentRequest => 0.05,
                    _ => 0.6,
                };
                if (leavesLeft > 0 && lrng.NextDouble() < pl)
                {
                    leavesLeft--;
                    var alive = eng.State.Players.Where(p => p.IsAlive).Select(p => p.Index).ToList();
                    // A third each: the one asked, the active player, anyone.
                    double r = lrng.NextDouble();
                    int leaver = r < 1.0 / 3 && eng.Pending != null ? eng.Pending.PlayerIndex
                        : r < 2.0 / 3 ? eng.State.ActivePlayer : alive[lrng.Next(alive.Count)];
                    if (!eng.State.Players[leaver].IsAlive) leaver = alive[lrng.Next(alive.Count)];
                    CheckedLeave(eng, leaver, w, st);
                }
                if (eng.State.IsGameOver) break;
                try { Answer(eng, rng); }
                catch (Exception ex) { throw new Exception($"{w.Where}: {ex.Message}", ex); }
                AfterCall(eng, w);
                steps++;
            }
            if (!eng.State.IsGameOver) st.CapHits++;
            FuzzTests.ValidateState(eng);
            if (!GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())))
                throw new Exception($"seed {seed}: replay-from-log mismatch at game end");
        }
        finally { End(eng); }
    }

    internal static Stats RunAll(IEnumerable<ulong> seeds, bool forced = true)
    {
        var st = new Stats();
        foreach (var s in seeds) RunLeaveGame(s, st);
        if (forced) LeaveForced.RunAll(st);
        return st;
    }

    [MtgTest]
    public static void Test_Leave_AtAnyTime_RandomGames_CoverEveryKind()
    {
        var sw = Stopwatch.StartNew();
        var st = RunAll(Seeds);
        sw.Stop();
        var kinds = AllKinds();
        Console.WriteLine($"  LEAVE-REACH games={st.Games} leaves={st.Leaves} capHits={st.CapHits} seconds={sw.Elapsed.TotalSeconds:F1} "
            + string.Join(" ", kinds.Select(k => $"{k}={st.Reached.GetValueOrDefault(k)}")));
        // "::warning::" makes GitHub Actions show the line on the run's page.
        if (sw.Elapsed.TotalSeconds > WarnSeconds) Console.WriteLine($"::warning::leave test took {sw.Elapsed.TotalSeconds:F1} s, over {WarnSeconds} s");
        var missing = kinds.Where(k => st.Reached.GetValueOrDefault(k) == 0).ToList();
        Assert.True(missing.Count == 0, "kinds of waiting never reached at a leave: " + string.Join(", ", missing));
        Assert.True(st.CapHits <= MaxCapShare * st.Games, $"step/turn cap hits {st.CapHits} exceed the bound {MaxCapShare * st.Games}");
    }

    /// <summary>Ruling 8e30398 §1: with each half of the fix undone, the leave test fails (one-line failures in the report).</summary>
    private static string FailsUnder(GameEngine.BAblation a)
    {
        GameEngine.TestBAblation = a;
        try { RunAll(Seeds); }
        catch (Exception ex) { return ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestBAblation = GameEngine.BAblation.None; TestHelpers.AutoAnswerReplacementOrder = true; }
        throw new Exception($"the leave test passed with {a} (it isn't covering that bug)");
    }
    /// <summary>Ruling 2d60a72 F2: with the F1 fix undone (a copy-target choice re-raised with too few options), the leave
    /// test fails (the scripted setups are enough to show it; one line in the report).</summary>
    [MtgTest]
    public static void Test_Leave_Ablation_CopyChoiceAskShort_Fails()
    {
        GameEngine.TestBAblation = GameEngine.BAblation.CopyChoiceAskShort;
        string? line = null;
        try { LeaveForced.RunAll(new Stats(), scriptsOnly: true); }
        catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestBAblation = GameEngine.BAblation.None; TestHelpers.AutoAnswerReplacementOrder = true; }
        Assert.NotNull(line, "the leave test passed with the F1 fix undone (it isn't covering that bug)");
        Console.WriteLine("  ablation CopyChoiceAskShort: " + line);
    }
    [MtgTest] public static void Test_Leave_Ablation_ClearAllOnLeave_Fails() => Console.WriteLine("  ablation ClearAllOnLeave: " + FailsUnder(GameEngine.BAblation.ClearAllOnLeave));
    [MtgTest] public static void Test_Leave_Ablation_EarlyNextTurn_Fails() => Console.WriteLine("  ablation EarlyNextTurn: " + FailsUnder(GameEngine.BAblation.EarlyNextTurn));
}
