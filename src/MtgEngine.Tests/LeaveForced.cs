using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Leave test, forced setups (ruling 8e30398 §2): for each kind of waiting, a 4-player game with decks built for it is
/// driven (seeded random answers) to the first moment that kind is pending. That moment is then rebuilt once per seat and the
/// seat leaves: the one asked, the resolving object's controller, an affected owner and a bystander, where they differ (B1).
/// After the leave the game is played on with the same checks.</summary>
internal static class LeaveForced
{
    private sealed record Setup(string Kind, Func<int, List<string>> Deck, Func<GameEngine, bool> At);

    internal static List<string> D(params (string, int)[] parts) => TestHelpers.Deck(parts);
    internal static bool Resume(GameEngine e, string kind) => e.Pending is ReplacementOrderRequest && e.StagedResumeKind == kind;

    private static readonly Setup[] Setups =
    {
        new("SearchLibraryRequest", _ => D(("forest", 14), ("mountain", 6), ("cultivate", 6), ("dwarven_recruiter", 4), ("i_dwarf", 6), ("grizzly", 4)), e => e.Pending is SearchLibraryRequest),
        new("ArrangeLibraryTopRequest", _ => D(("mountain", 14), ("forest", 4), ("dwarven_recruiter", 8), ("i_dwarf", 10), ("grizzly", 4)), e => e.Pending is ArrangeLibraryTopRequest),
        new("AssignFoundCardsRequest", _ => D(("forest", 16), ("cultivate", 10), ("grizzly", 8), ("murder", 2)), e => e.Pending is AssignFoundCardsRequest),
        new("OrderBlockersRequest", _ => D(("forest", 16), ("grizzly", 16), ("giant_spider", 4)), e => e.Pending is OrderBlockersRequest),
        new("DeclareBlockersRequest", _ => D(("forest", 16), ("grizzly", 16)), e => e.Pending is DeclareBlockersRequest),
        // 2026-12-10: random games stopped reaching this once multiplayer first turns draw (103.8c); two colours and a {1} ability.
        new("AbilityManaPaymentRequest", _ => D(("forest", 12), ("mountain", 12), ("zorvax_harp", 12)), e => e.Pending is AbilityManaPaymentRequest),
        // 0.3.42 (batch 4): Ghostly Prison's attack cost (508.1h) and Opal-Eye's source choice (609.7a).
        new("AttackCostRequest", _ => D(("plains", 10), ("forest", 8), ("b4_prison", 6), ("grizzly", 12)), e => e.Pending is AttackCostRequest),
        new("ChooseSourceRequest", _ => D(("plains", 18), ("b4_opaleye", 14), ("grizzly", 4)), e => e.Pending is ChooseSourceRequest),
        new("AbilityCostChoiceRequest", _ => D(("forest", 14), ("mountain", 4)).Concat(BCards.Ids.SelectMany(id => Enumerable.Repeat(id, 2))).ToList(), e => e.Pending is AbilityCostChoiceRequest),
    };

    private const int SeedTries = 40, StepBound = 1500;

    /// <summary>Drive a fresh game to its <paramref name="stopAt"/>-th answer (or to the first time <paramref name="at"/>
    /// holds, when stopAt is null). Returns the engine, its answer stream and the step reached; null if never reached.</summary>
    private static (GameEngine eng, Random rng, int step)? Drive(Setup s, int seed, int? stopAt)
    {
        var pool = FuzzTests.ExamplePool();
        var db = pool?.db ?? TestHelpers.Cards();
        var decks = Enumerable.Range(0, 4).Select(p => s.Deck(p)).ToList();
        if (decks.SelectMany(d => d).Any(id => !db.TryGet(id, out var cd) || cd == null || !cd.Supported)) return null;
        var eng = TestHelpers.NewGame(decks, (ulong)(seed * 104729 + 17), db);
        var rng = new Random(seed * 7 + 3);
        for (int step = 0; step < StepBound && !eng.State.IsGameOver && eng.Pending != null; step++)
        {
            if (stopAt == null ? s.At(eng) : step == stopAt) return (eng, rng, step);
            LeaveTests.Answer(eng, rng);
        }
        return null;
    }

    /// <summary>The seats to leave from (B1): asked, the resolving object's controller, an affected owner, a bystander.</summary>
    private static List<(string Role, int Seat)> Seats(GameEngine eng)
    {
        var roles = new List<(string, int)>();
        void Add(string r, int p) { if (p >= 0 && eng.State.Players[p].IsAlive && roles.All(x => x.Item2 != p)) roles.Add((r, p)); }
        Add("asked", eng.Pending!.PlayerIndex);
        if (!eng.State.Stack.IsEmpty) Add("resolving controller", eng.State.Stack[^1].ControllerIndex);
        foreach (int o in AffectedOwners(eng)) Add("affected owner", o);
        foreach (var p in eng.State.Players.Where(p => p.IsAlive)) Add("bystander", p.Index);
        return roles.Take(4).ToList();
    }

    private static IEnumerable<int> AffectedOwners(GameEngine eng)
    {
        IEnumerable<TargetOption> opts = eng.Pending switch
        {
            TargetSelectionRequest t => t.Options, AbilityTargetsRequest a => a.Options, ChooseCopyTargetsRequest c => c.Options, _ => Array.Empty<TargetOption>(),
        };
        foreach (var o in opts)
        {
            if (o.Type == TargetType.Player) yield return o.Id;
            else if (o.Type == TargetType.Permanent && eng.State.Objects.TryGetValue(o.Id, out var ob)) yield return ob.OwnerIndex;
        }
        if (eng.Pending is DeclareBlockersRequest or OrderBlockersRequest && eng.State.Combat != null) yield return eng.State.Combat.AttackingPlayer;
        if (eng.Pending is ReplacementOrderRequest ro)
        {
            if (eng.State.Stack.Length > 0) yield return eng.State.Stack[^1].ControllerIndex;
            foreach (var id in ro.CandidateReplacementIds) // the candidates' sources' controllers (leaving changes the candidate set)
                if (eng.State.ReplacementEffects.FirstOrDefault(r => r.Id == id) is { } re && eng.State.Objects.TryGetValue(re.SourceObjectId, out var so)) yield return so.ControllerIndex;
        }
        if (eng.Pending is ChooseCopyTargetsRequest cc && eng.State.Stack.FirstOrDefault(it => it.StackId == cc.SourceStackId) is { } copied)
            yield return copied.ControllerIndex; // the copied spell's controller
    }

    // ------------------------------------------------------------------ scripted setups (kinds a random bot rarely reaches)

    internal static GameEngine Game4(params List<string>[] decks) => GameN(null, decks);
    internal static GameEngine GameN(CardDatabase? db, params List<string>[] decks)
    {
        var pool = FuzzTests.ExamplePool();
        var eng = TestHelpers.NewGame(decks.ToList(), 9301, db ?? pool?.db ?? TestHelpers.Cards());
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 13); // every seat has three lands before the setup casts
        return eng;
    }
    internal static List<string> Mono(string land, params (string, int)[] cards) => D(new[] { (land, 18) }.Concat(cards).ToArray());
    internal static readonly List<string> Filler = Mono("forest", ("grizzly", 10));

    /// <summary>Pass and answer (fixed stream) until <paramref name="at"/> holds; declares no attacks or blocks.</summary>
    internal static GameEngine Until(GameEngine eng, Func<GameEngine, bool> at, int max = 3000)
    {
        var rng = new Random(5);
        for (int i = 0; i < max; i++)
        {
            if (at(eng)) return eng;
            if (eng.State.IsGameOver || eng.Pending == null) throw new Exception("scripted setup: game ended first");
            switch (eng.Pending)
            {
                case PriorityActionRequest pr: Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); break;
                case DeclareAttackersRequest da: Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, da.PlayerIndex, da.Suggested ?? ImmutableArray<AttackAssignment>.Empty))); break;
                case DeclareBlockersRequest db: Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, ImmutableArray<BlockAssignment>.Empty))); break;
                case OptionalEffectRequest oe when TestHelpers.AutoOptionalUse is bool use: Ok(eng.SubmitDecision(new OptionalEffectResponse(oe.RequestId, oe.PlayerIndex, use))); break; // 0.3.29
                default: LeaveTests.Answer(eng, rng); break;
            }
        }
        throw new Exception("scripted setup: never reached");
    }
    internal static void Ok(SubmitResult r) { if (!r.Ok) throw new Exception("scripted setup: " + r.Rejection?.Reason); }
    internal static int On(GameEngine eng, int p, string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);

    /// <summary>Player <paramref name="p"/> casts <paramref name="spell"/> from hand at <paramref name="target"/> (lands tapped);
    /// stops at the target request if <paramref name="stopAtTargets"/>.</summary>
    internal static void CastAt(GameEngine eng, int p, string spell, int targetId, TargetType tt, bool stopAtTargets = false)
    {
        TestHelpers.TapAllLands(eng, p);
        var pr = (PriorityActionRequest)eng.Pending!;
        int hid = TestHelpers.HandCardOf(eng, p, spell);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.CastSpell, hid)));
        var tr = (TargetSelectionRequest)eng.Pending!;
        if (stopAtTargets) return;
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, p, ImmutableArray.Create(new Target(tt, targetId)))));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, p, null)));
    }
    internal static bool PriorityFor(GameEngine e, int p, bool stackEmpty)
        => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == p && e.State.Stack.IsEmpty == stackEmpty
           && (!stackEmpty || (e.State.ActivePlayer == p && e.State.Step == TurnStep.Main1));

    private static readonly (string Kind, Func<GameEngine> Build)[] Scripts =
    {
        ("LoopAnswerRequest", LoopTests.LeaveSetup), // D126 (733.2b): the next player is asked about a proposed loop
        ("CommanderZoneChoiceRequest", CommandZoneTests.LeaveSetup704_6d), // CZ (0.3.23): leave case (c), 704.6d pending
        ("CommanderZoneChoiceRequest (903.9b)", CommandZoneTests.LeaveSetup903_9b), // CZ part B (0.3.24): leave cases (d), (e)
        ("AbilityTargetsRequest (trigger, 603.3d)", TriggeredTargetTests.LeaveSetup), // 0.3.28: a trigger's target, placement recomputed
        ("OptionalEffectRequest", OptionalEffectTests.LeaveSetup), // 0.3.29: "you may" mid-list; the asker leaving skips it (INT-11)
        ("EntryChoiceRequest", B3EntryTests.LeaveSetup), // 0.3.38 (D71): an "as this enters" choice; the chooser leaving: the card is gone (800.4a)
        ("ManaSourcesRequest (resolution, 118.12)", BatchE8bTests.LeaveSetupPay), // E8b (W1): the payer leaving pays nothing; anyone else is re-asked
        ("AbilityManaPaymentRequest (resolution, 118.12)", BatchE8bTests.LeaveSetupHowToPay), // E8b (W1)
        ("ChooseObjectsRequest (hand, 401.4)", BatchE8bTests.LeaveSetupPutBack), // E8b (W1)
        ("AlternativeCostRequest (equip)", BatchE9aTests.LeaveSetupEquip), ("AlternativeCostRequest (spell)", BatchE9aTests.LeaveSetupSpell), // E9a (601.2b)
        ("OptionalEffectRequest (ward, 118.12a)", WardTests.LeaveSetupAsk), ("ManaSourcesRequest (ward)", WardTests.LeaveSetupSources), // D94: the payer isn't the ability's controller
        ("ReplacementOrderRequest (ward paid with a Treasure)", WardTests.LeaveSetupSacrifice), ("ReplacementOrderRequest (countered by ward)", WardTests.LeaveSetupCountered),
        ("OptionalEffectRequest (unless that player pays)", WardTests.LeaveSetupSentinel),
        ("ChooseManaMixRequest (trigger)", ManaMixTests.LeaveSetupMix), ("ChooseManaMixRequest (mana ability)", ManaMixTests.LeaveSetupAbilityMix), // D102
        ("ChooseModesRequest", ModesTests.LeaveSetupModes), ("TargetSelectionRequest (a mode's)", ModesTests.LeaveSetupModeTarget), ("GiftRequest", ModesTests.LeaveSetupGift), ("ChooseXRequest", XCostTests.LeaveSetupX), ("ChooseXRequest (ability)", XCostTests.LeaveSetupAbilityX), ("ChooseXRequest (resolution)", PayXTests.LeaveSetupPayX), /* D103 */ ("LibraryLookRequest (revealed)", XCostTests.LeaveSetupReveal), // D96
        ("TargetSelectionRequest (up to X)", XCostTests.LeaveSetupUpTo), ("ChooseCopyTargetsRequest (two targets)", XCostTests.LeaveSetupCopy), // D95 (601.2b-c)
        ("ChooseCopyTargetsRequest (the original's, 115.7d)", StackCopyTests.LeaveSetupOriginal), ("ChooseCopyTargetsRequest (a trigger's copy)", StackCopyTests.LeaveSetupTrigger), ("ChooseCopyTargetsRequest (after a roll)", StackCopyTests.LeaveSetupRolled), // D116
        ("ChooseModesRequest (ability)", ModesTests.LeaveSetupAbilityModes), ("ChooseCopyTargetsRequest (a mode's)", ModesTests.LeaveSetupCopy),
        ("LibraryLookRequest", BatchE8bTests.LeaveSetupLook), // E8b (W1)
        ("ChooseWordRequest", BatchE8bTests.LeaveSetupWord), // E8b (W1): the chooser leaving skips it, anyone else is re-asked
        ("ChooseObjectsRequest", Batch6a2Tests.LeaveSetupChoose), // 0.3.48 (D83): a chosen permanent; the chooser leaving skips it, anyone else is re-asked (800.4a)
        ("ChooseObjectsRequest (for each player)", EachPlayerChoiceTests.LeaveSetupKeep), ("ChooseObjectsRequest (each player in turn)", EachPlayerChoiceTests.LeaveSetupDruid), // D108
        ("DiscardRequest (effect, 701.9)", Batch6a2Tests.LeaveSetupDiscard), // 0.3.48 (D83): an effect's discard; the discarding player leaving skips it
        ("AbilityCostChoiceRequest (sacrifice)", Batch6a3Tests.LeaveSetupSacrifice), // 0.3.49 (D84): "sacrifice a land" from the graveyard; the activator leaving ends it (800.4a)
        ("TargetSelectionRequest (any number)", Batch6a3Tests.LeaveSetupAnyNumber), // 0.3.49 (D84): Eerie Interlude's target range
        ("ProliferateRequest", BatchE9bTests.LeaveSetupProliferate), // E9b: the chooser leaving skips it, anyone else is re-asked
        ("ScryRequest", Batch6a4Tests.LeaveSetupScry), // 0.3.50 (701.22a): the scrier leaving skips it; anyone else leaving re-asks the same request (800.4a)
        ("FreeCastRequest", CastFreeTests.LeaveSetupFree), ("TargetSelectionRequest (during a resolution)", CastFreeTests.LeaveSetupFreeTarget), ("ManaSourcesRequest (during a resolution)", CastFreeTests.LeaveSetupFreeSources), // D100 (608.2g)
        ("ManaPaymentRequest (during a resolution)", CastFreeTests.LeaveSetupFreePayment), ("ReplacementOrderRequest (during a resolution)", CastFreeTests.LeaveSetupFreeWaiting),
        ("TargetSelectionRequest", () =>
        {
            var eng = Game4(Mono("swamp", ("murder", 10)), Filler, Filler, Filler);
            TestHelpers.SetupCreature(eng, 1, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, "murder");
            Until(eng, e => PriorityFor(e, 0, true) && e.State.Players[0].Library.Length > 0 && e.State.TurnNumber > 8);
            CastAt(eng, 0, "murder", On(eng, 1, "grizzly"), TargetType.Permanent, stopAtTargets: true);
            return eng;
        }),
        // 0.3.34 (601.2g): murder announced with an empty pool and untapped swamps; the seats leave while the sources are asked.
        ("ManaSourcesRequest", () =>
        {
            var eng = Game4(Mono("swamp", ("murder", 10)), Filler, Filler, Filler);
            TestHelpers.SetupCreature(eng, 1, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, "murder");
            Until(eng, e => PriorityFor(e, 0, true) && e.State.TurnNumber > 8 && e.State.Step == TurnStep.Main1 && e.State.Players[0].Mana.Total == 0);
            var pr = (PriorityActionRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, TestHelpers.HandCardOf(eng, 0, "murder"))));
            var tr = (TargetSelectionRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, On(eng, 1, "grizzly"))))));
            if (eng.Pending is not ManaSourcesRequest) throw new Exception("scripted setup: no mana-source request (" + eng.Pending?.GetType().Name + ")");
            return eng;
        }),
        ("ChooseCopyTargetsRequest", () =>
        {
            var eng = Game4(Mono("island", ("twincast_choose", 10)), Mono("swamp", ("murder", 10)), Filler, Filler);
            TestHelpers.SetupCreature(eng, 2, "grizzly");
            TestHelpers.SetupCreature(eng, 3, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, "twincast_choose");
            TestHelpers.DrawUntilHas(eng, 1, "murder");
            Until(eng, e => PriorityFor(e, 1, true) && e.State.TurnNumber > 12);
            CastAt(eng, 1, "murder", On(eng, 2, "grizzly"), TargetType.Permanent);
            Until(eng, e => PriorityFor(e, 0, false));
            int murderStack = eng.State.Stack[^1].StackId;
            CastAt(eng, 0, "twincast_choose", murderStack, TargetType.StackItem);
            return Until(eng, e => e.Pending is ChooseCopyTargetsRequest);
        }),
        // Ruling 2d60a72 F2: only one seat has a legal target, so that seat leaving empties the option list (F1).
        ("ChooseCopyTargetsRequest (one target seat)", () =>
        {
            var eng = Game4(Mono("island", ("twincast_choose", 10)), Mono("swamp", ("murder", 10)), Filler, Filler);
            TestHelpers.SetupCreature(eng, 2, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, "twincast_choose");
            TestHelpers.DrawUntilHas(eng, 1, "murder");
            Until(eng, e => PriorityFor(e, 1, true) && e.State.TurnNumber > 12);
            CastAt(eng, 1, "murder", On(eng, 2, "grizzly"), TargetType.Permanent);
            Until(eng, e => PriorityFor(e, 0, false));
            int murderStack = eng.State.Stack[^1].StackId;
            CastAt(eng, 0, "twincast_choose", murderStack, TargetType.StackItem);
            return Until(eng, e => e.Pending is ChooseCopyTargetsRequest);
        }),
        ("TriggerOrderRequest", () =>
        {
            var eng = Game4(Mono("plains", ("dawn_priest", 12)), Filler, Filler, Filler);
            TestHelpers.SetupCreature(eng, 0, "dawn_priest");
            TestHelpers.SetupCreature(eng, 0, "dawn_priest");
            return Until(eng, e => e.Pending is TriggerOrderRequest);
        }),
        ("resume:LifeResume", () =>
        {
            var eng = Game4(Mono("plains", ("dawn_priest", 6), ("faithmender_double", 5), ("faithmender_gain", 5)), Filler, Filler, Filler);
            foreach (var id in new[] { "faithmender_double", "faithmender_gain", "dawn_priest" }) TestHelpers.SetupCreature(eng, 0, id);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { return Until(eng, e => Resume(e, "LifeResume")); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }),
        ("resume:DrawResume", () =>
        {
            var eng = Game4(Filler, Mono("island", ("hush_draw", 6), ("reflection_draw", 6)), Filler, Filler);
            TestHelpers.SetupCreature(eng, 1, "hush_draw");
            TestHelpers.SetupCreature(eng, 1, "reflection_draw");
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { return Until(eng, e => Resume(e, "DrawResume")); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }),
        ("resume:DamageResume", () =>
        {
            var eng = Game4(Filler, Mono("plains", ("fog_shield", 6), ("peace_watch", 6)), Filler, Filler);
            TestHelpers.SetupCreature(eng, 1, "fog_shield");
            TestHelpers.SetupCreature(eng, 1, "peace_watch");
            int g = TestHelpers.SetupCreature(eng, 0, "grizzly");
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                Until(eng, e => e.Pending is DeclareAttackersRequest da && da.PlayerIndex == 0 && da.LegalAttackers.Any(o => o.CreatureId == g));
                var dar = (DeclareAttackersRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(g, 1)))));
                return Until(eng, e => Resume(e, "DamageResume"));
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }),
        ("resume:MoveResume", () =>
        {
            var eng = Game4(Mono("swamp", ("murder", 10)), Mono("plains", ("rest_peace", 10)), Filler, Filler);
            TestHelpers.SetupCreature(eng, 1, "rest_peace");
            TestHelpers.SetupCreature(eng, 1, "rest_peace");
            TestHelpers.SetupCreature(eng, 2, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, "murder");
            Until(eng, e => PriorityFor(e, 0, true) && e.State.TurnNumber > 8);
            CastAt(eng, 0, "murder", On(eng, 2, "grizzly"), TargetType.Permanent);
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { return Until(eng, e => Resume(e, "MoveResume")); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }),
    };

    private static void LeaveEachSeat(string kind, Func<GameEngine> build, LeaveTests.Stats st)
    {
        var probe = build();
        foreach (var (role, seat) in Seats(probe))
        {
            var eng = build();
            var w = LeaveTests.Begin(eng, $"scripted {kind} ({role} p{seat})");
            var rng = new Random(11);
            try
            {
                st.Games++;
                LeaveTests.CheckedLeave(eng, seat, w, st);
                for (int k = 0; k < 600 && !eng.State.IsGameOver && eng.Pending != null; k++)
                {
                    w.Where = $"scripted {kind} ({role} p{seat}) +{k}";
                    LeaveTests.Answer(eng, rng);
                    LeaveTests.AfterCall(eng, w);
                }
                FuzzTests.ValidateState(eng);
                if (!GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())))
                    throw new Exception($"{w.Where}: replay-from-log mismatch at the end");
            }
            finally { LeaveTests.End(eng); }
        }
    }

    internal static void RunAll(LeaveTests.Stats st, bool scriptsOnly = false)
    {
        foreach (var (kind, build) in Scripts) LeaveEachSeat(kind, build, st);
        if (scriptsOnly) return;
        foreach (var s in Setups)
        {
            (GameEngine eng, Random rng, int step)? found = null;
            int seed = 0;
            for (seed = 1; seed <= SeedTries && found == null; seed++) found = Drive(s, seed, null);
            if (found == null) { Console.WriteLine($"  LEAVE-FORCED {s.Kind}: not reached in {SeedTries} seeds"); continue; }
            seed--;
            int step = found.Value.step;
            var seats = Seats(found.Value.eng);
            foreach (var (role, seat) in seats)
            {
                var again = Drive(s, seed, step) ?? throw new Exception($"forced {s.Kind}: replay of seed {seed} to step {step} failed");
                var eng = again.eng;
                var w = LeaveTests.Begin(eng, $"forced {s.Kind} seed {seed} step {step} ({role})");
                try
                {
                    st.Games++;
                    LeaveTests.CheckedLeave(eng, seat, w, st);
                    for (int k = 0; k < 600 && !eng.State.IsGameOver && eng.Pending != null; k++)
                    {
                        w.Where = $"forced {s.Kind} seed {seed} step {step} ({role}) +{k}";
                        LeaveTests.Answer(eng, again.rng);
                        LeaveTests.AfterCall(eng, w);
                    }
                    FuzzTests.ValidateState(eng);
                    if (!GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())))
                        throw new Exception($"{w.Where}: replay-from-log mismatch at the end");
                }
                finally { LeaveTests.End(eng); }
            }
        }
    }
}
