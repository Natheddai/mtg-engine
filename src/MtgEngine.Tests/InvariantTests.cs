using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;

// Changeset 3a guardrails: one executable test per docs/INVARIANTS.md item.
// Each test name cites its item number, so a failure points at the rule broken.
// No game behaviour is changed by these tests; all prior suites run unchanged.

namespace MtgEngine.Tests;

public static class InvariantTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration)
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope
            + "\"},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static List<string> Mine(params (string id, int n)[] parts)
        => TestHelpers.Deck(parts);

    private static readonly List<string> OppBase =
        TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2));

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    /// <summary>Short deterministic game: keep, play a land when offered, otherwise
    /// pass; everything else auto-handled. No test-side RNG. Ends after turn 8.</summary>
    private static GameEngine PlayShort(ulong seed)
    {
        var eng = TestHelpers.New2P(seed);
        TestHelpers.KeepAllMulligans(eng);
        int n = 0;
        while (n++ < 2000)
        {
            if (eng.State.IsGameOver) break;
            if (eng.State.TurnNumber > 8) break;
            TestHelpers.AutoHandleNonPriority(eng);
            TestHelpers.AutoHandleCombat(eng);
            if (eng.Pending is PriorityActionRequest pr)
            {
                var land = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand);
                SubmitResult r = land != null
                    ? eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.PlayLand, land.CardObjectId))
                    : eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("PlayShort: " + r.Rejection?.Reason);
            }
            else if (eng.Pending is null) break;
            else throw new Exception($"PlayShort stuck on {eng.Pending.GetType().Name}");
        }
        return eng;
    }

    private static void AssertSeqAscending(GameEngine eng)
    {
        for (int i = 1; i < eng.Log.Count; i++)
            Assert.True(eng.Log[i].Seq > eng.Log[i - 1].Seq,
                $"log order violation at index {i}: Seq {eng.Log[i].Seq} after {eng.Log[i - 1].Seq}");
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    // --- I1: no network/clock/LLM; seeded RNG ---

    [MtgTest]
    public static void Test_Inv01_EngineHasNoNetworkClockLlmDependencies()
    {
        var asm = typeof(GameEngine).Assembly;
        var refs = asm.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();
        foreach (var bad in new[] { "System.Net.Http", "System.Net.Sockets", "System.Net.WebSockets",
            "System.Net.Security", "System.Net.HttpListener", "TorchSharp", "ML.NET", "Microsoft.ML",
            "Microsoft.AspNetCore", "EntityFramework" })
            Assert.False(refs.Any(r => r.Equals(bad, StringComparison.OrdinalIgnoreCase)),
                "engine must not reference " + bad + " (refs: " + string.Join(",", refs) + ")");
        // Seeded determinism: same seed + decks => identical hash (a clock read or
        // ambient RNG would break this across runs).
        var a = TestHelpers.New2P(4242);
        var b = TestHelpers.New2P(4242);
        Assert.Equal(GameSerialization.StateHash(a.State), GameSerialization.StateHash(b.State));
        Assert.True(RngState.FromSeed(7).Equals(RngState.FromSeed(7)), "seeded RNG is a pure value");

        // No filesystem in the engine library (0.2.18): read from IL, same walker
        // as I19, so a stray File/Directory/FileStream use can't come back. Engine
        // types are namespace `MtgEngine` exactly (tests are `MtgEngine.Tests`),
        // which picks out the library in both build shapes. The one exception is
        // the boundary I1 names inside the library: Describe.RunFile (CLI entry).
        var ioTypes = new[] { typeof(System.IO.File), typeof(System.IO.Directory), typeof(System.IO.FileStream) };
        var allowed = new HashSet<string> { "Describe.RunFile" };
        var offenders = new List<string>();
        var allowedSeen = new HashSet<string>();
        bool ilReadable = false;
        foreach (var m in AllMethods(asm).Where(m => m.DeclaringType?.Namespace == "MtgEngine"))
        {
            var ilRefs = IlReferences(m).ToList();
            if (m.GetMethodBody() != null) ilReadable = true;
            if (!ilRefs.Any(r => (r is Type t && ioTypes.Contains(t)) || (r is not Type && r.DeclaringType != null && ioTypes.Contains(r.DeclaringType))))
                continue;
            var owner = m.DeclaringType!;
            while (owner.DeclaringType != null && owner.Name.StartsWith('<')) owner = owner.DeclaringType; // closures/lambdas -> outer type
            string name = owner.Name + "." + m.Name;
            if (allowed.Contains(name)) allowedSeen.Add(name); else offenders.Add(name);
        }
        if (!ilReadable) throw new SkipException("I1 behavioural checks passed; IO scan not run: this runtime cannot read method IL");
        Assert.True(offenders.Count == 0, "engine library touches the filesystem outside the I1 boundary: " + string.Join(", ", offenders));
        // Ambient time/entropy (0.2.18 audit): same IL walker. Randomness comes only from RngState.
        var offClock = new List<string>();
        foreach (var m in AllMethods(asm).Where(m => m.DeclaringType?.Namespace == "MtgEngine"))
            foreach (var r in IlReferences(m))
            {
                string? bad = ForbiddenAmbient(r);
                if (bad != null) offClock.Add($"{m.DeclaringType!.Name}.{m.Name} uses {bad}");
            }
        Assert.True(offClock.Count == 0, "engine library reads ambient time/entropy (I1): " + string.Join("; ", offClock.Distinct()));
        // Test-only seams are never set from the engine library (0.2.19 ruling; 0.3.0 F5 adds the lowering seams): only tests may.
        var seamNames = new[] { "set_TestEmitHook", "set_LegacyCrossCheck", "set_TestPostLower", "set_TestCostStepRewrite", "set_TestLoadHook", "set_TestCAblation", "set_TestDAblation", "set_TestDLoaderAblation", "set_TestFAblation", "set_TestGAblation", "set_TestHAblation", "set_TestIAblation" };
        var seamSetters = new List<string>();
        foreach (var m in AllMethods(asm).Where(m => m.DeclaringType?.Namespace == "MtgEngine"))
            foreach (var r in IlReferences(m))
                if (r is System.Reflection.MethodBase mb && seamNames.Contains(mb.Name))
                    seamSetters.Add($"{m.DeclaringType!.Name}.{m.Name} sets {mb.Name.Substring(4)}");
        Assert.True(seamSetters.Count == 0, "engine library sets a test-only seam: " + string.Join("; ", seamSetters.Distinct()));
        // The allowlist must not outlive its reason: a listed method that no
        // longer touches the filesystem is a stale exception.
        Assert.Equal(string.Join(",", allowed.OrderBy(x => x)), string.Join(",", allowedSeen.OrderBy(x => x)));
    }

    // --- I2: immutable state; log rebuilds 100 games ---

    [MtgTest]
    public static void Test_Inv02_StateImmutable_ReplayMatches100Games()
    {
        foreach (var t in new[] { typeof(GameState), typeof(PlayerState), typeof(GameObject) })
            Assert.NotNull(t.GetMethod("<Clone>$"), t.Name + " must be an immutable record");
        for (ulong seed = 1000; seed < 1100; seed++)
        {
            var eng = PlayShort(seed);
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
    }

    /// <summary>I2 (D1, ruling 1641bdf Q4): immutability, not only record-ness. Walks every type reachable from `GameState`'s
    /// properties and fields (generic arguments, nullables, and every engine subtype of an abstract or polymorphic engine type) and
    /// fails on any `List`, `Dictionary`, `HashSet` or array member. No allowlist (an allowlist erodes I2).</summary>
    [MtgTest]
    public static void Test_Inv02_StateTypesHoldNoMutableCollection()
    {
        var bad = MutableCollectionMembers(typeof(GameState));
        Assert.True(bad.Count == 0, "mutable collection reachable from GameState: " + string.Join(", ", bad));
        // Not vacuous: the walk reaches the copy overlay and a known decoy is caught.
        Assert.True(ReachableTypes(typeof(GameState)).Contains(typeof(CopyEntry)), "the walk reaches CopyEntry (via GameState.CopyEffects)");
        Assert.Equal(1, MutableCollectionMembers(typeof(Inv02Decoy)).Count, "the decoy's List<string> member is caught");
    }

    private sealed record Inv02Decoy(int A, List<string> Bad);

    internal static HashSet<Type> ReachableTypes(Type root)
    {
        var engineAsm = typeof(GameState).Assembly;
        var seen = new HashSet<Type>();
        var todo = new Stack<Type>(); todo.Push(root);
        while (todo.Count > 0)
        {
            var t = todo.Pop();
            if (!seen.Add(t)) continue;
            foreach (var g in t.IsGenericType ? t.GetGenericArguments() : Type.EmptyTypes) todo.Push(g);
            if (t.IsArray) todo.Push(t.GetElementType()!);
            if (t.Assembly != engineAsm && t.Assembly != typeof(InvariantTests).Assembly) continue;
            foreach (var sub in engineAsm.GetTypes().Where(x => x != t && t.IsAssignableFrom(x))) todo.Push(sub);
            foreach (var m in t.GetProperties(BindingFlags.Public | BindingFlags.Instance)) todo.Push(m.PropertyType);
            foreach (var m in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)) todo.Push(m.FieldType);
        }
        return seen;
    }

    internal static List<string> MutableCollectionMembers(Type root)
    {
        static bool Mutable(Type t) => t.IsArray
            || (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(List<>) || t.GetGenericTypeDefinition() == typeof(Dictionary<,>)
                                    || t.GetGenericTypeDefinition() == typeof(HashSet<>)));
        static Type Unwrap(Type t) => Nullable.GetUnderlyingType(t) ?? t;
        var engineAsm = typeof(GameState).Assembly;
        var bad = new List<string>();
        foreach (var t in ReachableTypes(root).Where(t => t.Assembly == engineAsm || t.Assembly == typeof(InvariantTests).Assembly).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            foreach (var m in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(m => m.DeclaringType == t))
                if (Mutable(Unwrap(m.PropertyType))) bad.Add($"{t.Name}.{m.Name}");
            foreach (var m in t.GetFields(BindingFlags.Public | BindingFlags.Instance).Where(m => m.DeclaringType == t))
                if (Mutable(Unwrap(m.FieldType))) bad.Add($"{t.Name}.{m.Name}");
        }
        return bad;
    }

    // --- I3: events are facts; no ID generation in appliers ---

    [MtgTest]
    public static void Test_Inv03_EventsCarrySeqCauseIds_ApplierGeneratesNothing()
    {
        var eng = PlayShort(42);
        for (int i = 0; i < eng.Log.Count; i++)
            Assert.Equal(i, eng.Log[i].Seq);
        var mv = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault();
        Assert.NotNull(mv, "a short game must contain zone moves (land plays)");
        foreach (var m in eng.Log.OfType<ObjectMovedZoneEvent>())
        {
            Assert.True(m.OldObjectId > 0, "move cites an explicit old ID");
            Assert.True(m.NewObject.Id > 0, "move cites an explicit new ID");
            Assert.True(m.NewObject.Id != m.OldObjectId, "zone change mints a new identity (400.7)");
            Assert.True(!string.IsNullOrEmpty(m.Reason), "move carries a reason");
            Assert.NotNull(m.LastKnown, "move carries last-known information");
            Assert.True(!string.IsNullOrEmpty(m.LastKnown.DefinitionId), "LKI names the definition");
        }
        foreach (var d in eng.Log.OfType<DecisionLoggedEvent>())
        {
            Assert.NotNull(d.Request);
            Assert.NotNull(d.Response);
            Assert.Equal(d.Request.RequestId, d.Response.RequestId);
        }
        // The applier validates stated IDs instead of generating them: a tampered
        // new ID must fail loudly rather than fold.
        var log = eng.Log.ToList();
        int idx = log.FindIndex(e => e is ObjectMovedZoneEvent);
        var badMove = (ObjectMovedZoneEvent)log[idx];
        log[idx] = badMove with { NewObject = badMove.NewObject with { Id = badMove.NewObject.Id + 100000 } };
        try { GameEngine.RebuildFromLog(log); Assert.Fail("tampered ID must not fold"); }
        catch (InvalidOperationException) { }
        // RNG advances only through stated shuffle/coin facts: a one-event log
        // (creation only) replays with the pristine seed RNG.
        var one = GameEngine.RebuildFromLog(eng.Log.Take(1).ToList());
        Assert.True(one.Rng.Equals(RngState.FromSeed(eng.Log.OfType<GameCreatedEvent>().First().Seed)),
            "applier consumed no RNG beyond stated facts");
    }

    // --- I4: applier is mechanical; log alone rebuilds (no Cards DB) ---

    [MtgTest]
    public static void Test_Inv04_LogAloneRebuildsState_NoRulesLogic()
    {
        // RebuildFromLog takes ONLY the event list — no card database parameter
        // exists, so the fold cannot consult rules logic by construction.
        for (ulong seed = 2000; seed < 2005; seed++)
        {
            var eng = PlayShort(seed);
            var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
            Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), $"seed {seed}: log alone must rebuild state");
            Assert.Equal(GameSerialization.StateHash(eng.State), GameSerialization.StateHash(rebuilt));
        }
    }

    // --- I5: one zone-change shape ---

    [MtgTest]
    public static void Test_Inv05_ZoneChangeIsOneEventShape()
    {
        var asm = typeof(GameEngine).Assembly;
        var carriers = asm.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(GameEvent)) && t.GetProperty("FromZone") != null)
            .ToList();
        Assert.Equal(1, carriers.Count);
        Assert.Equal(typeof(ObjectMovedZoneEvent), carriers[0]);
        foreach (var p in new[] { "OldObjectId", "NewObject", "FromZone", "CauseStackId", "Reason", "LastKnown" })
            Assert.NotNull(typeof(ObjectMovedZoneEvent).GetProperty(p), "move must carry " + p);
        // Creations are distinct facts, not moves.
        Assert.NotNull(asm.GetType("MtgEngine.TokenCreatedEvent"));
        Assert.NotNull(asm.GetType("MtgEngine.SpellCopiedEvent"));
        Assert.NotNull(asm.GetType("MtgEngine.CopiedEvent"));
        var eng = PlayShort(43);
        Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(), "land plays must move zones");
        foreach (var m in eng.Log.OfType<ObjectMovedZoneEvent>())
            Assert.True(m.FromZone != m.NewObject.Zone || m.InsertLibraryTop, "a move relocates (or tucks)");
    }

    // --- I6: single pre-event hook ---

    [MtgTest]
    public static void Test_Inv06_PreEventHookCoversDrawDamageLifeZone()
    {
        Assert.NotNull(typeof(EffectHooks).GetMethod("Propose"), "the single pre-event hook must exist");
        foreach (var m in new[] { "CandidatesFor", "Apply", "ApplyOrdered" })
            Assert.NotNull(typeof(ReplacementEngine).GetMethod(m), "hook entry " + m + " must exist");
        // C1 (0.3.10): entersBattlefield is a zone move's entry modification, routed by the same hook (AppendReplaced).
        Assert.Equal("damage,dies,draw,entersBattlefield,lifeGain,lifeLoss,zoneChange",
            string.Join(",", DslVocabulary.ReplacesEvents.OrderBy(s => s, StringComparer.Ordinal)));
        // Live proof, draw→skip: one Hush + Divination => both draws vanish with
        // one applied fact each, committed through the hook.
        var db = Overlay(
            Critter("o_hush", "Hush Test", "{3}", 2, 2, Repl("draw", "you", "skip", "", "indefinite")));
        var eng = Fresh2P(db, Mine(("island", 12), ("o_hush", 4), ("divination", 4)), new List<string>(OppBase), 806);
        TestHelpers.SetupCreature(eng, 0, "o_hush");
        TestHelpers.DrawUntilHas(eng, 0, "divination", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(0, 1, 0, 0, 0, 0, 2));
        int mark = eng.Log.Count;
        int drawsBefore = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "divination"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - drawsBefore);
        Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "skip"),
            "skipped draws must log an applied fact through the hook");
        // Live proof, lifeGain→gainLife substitute: Faith + Balm => gain is replaced.
        var db2 = Overlay(
            Critter("o_faith", "Faith Test", "{3}", 2, 2, Repl("lifeGain", "you", "gainLife", ",\"amount\":2", "indefinite")),
            "{\"id\":\"t_balm\",\"oracleId\":\"t-balm\",\"name\":\"Balm Test\",\"manaCost\":\"{2}{W}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":3}]}}");
        var eng2 = Fresh2P(db2, Mine(("plains", 12), ("o_faith", 4), ("t_balm", 4)), new List<string>(OppBase), 807);
        TestHelpers.SetupCreature(eng2, 0, "o_faith");
        TestHelpers.DrawUntilHas(eng2, 0, "t_balm", 1);
        TestHelpers.GoToMainFor(eng2, 0);
        EnsureMana(eng2, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int mark2 = eng2.Log.Count;
        TestHelpers.Cast(eng2, 0, TestHelpers.HandCardOf(eng2, 0, "t_balm"));
        TestHelpers.ResolveAll(eng2);
        Assert.Equal(22, eng2.State.Players[0].Life); // 3 becomes 2 through the hook
        Assert.True(eng2.Log.Skip(mark2).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "gainLife"));
        FuzzTests.ValidateState(eng);
        FuzzTests.ValidateState(eng2);
        AssertReplayEqual(eng);
        AssertReplayEqual(eng2);

        // Structural half (0.2.18 audit, same walker as I19): every engine method that constructs a
        // draw / damage / life / zone-change event must call AppendReplaced, so no commit path can
        // bypass the hook. Allowlist: the named test hooks only; each must still construct one.
        var appendReplaced = typeof(GameEngine).GetMethod("AppendReplaced", BindingFlags.NonPublic | BindingFlags.Instance)!;
        // CommitThenTail is the one wrapper around AppendReplaced (0.2.18); it must itself call it (asserted below).
        var commitThenTail = typeof(GameEngine).GetMethod("CommitThenTail", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Assert.True(IlReferences(commitThenTail).Any(r => r is MethodInfo mi && mi == appendReplaced), "CommitThenTail must call AppendReplaced");
        var routedCtors = new[] { typeof(CardDrawnEvent), typeof(DamageDealtEvent), typeof(LifeChangedEvent), typeof(ObjectMovedZoneEvent) }
            .Select(t => t.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First()).ToHashSet();
        var i6Allowed = new HashSet<string>(I6Allowlist);
        var i6Seen = new HashSet<string>();
        var i6Bad = new List<string>();
        int sites = 0;
        var asm6 = typeof(GameEngine).Assembly;
        foreach (var m in AllMethods(asm6).Where(m => m.DeclaringType?.Namespace == "MtgEngine"))
        {
            var refs = IlReferences(m).ToList();
            if (!refs.Any(r => r is ConstructorInfo ci && routedCtors.Contains(ci))) continue;
            sites++;
            var owner = m.DeclaringType!;
            while (owner.DeclaringType != null && owner.Name.StartsWith('<')) owner = owner.DeclaringType;
            string name = owner.Name + "." + m.Name;
            if (refs.Any(r => r is MethodInfo mi && (mi == appendReplaced || mi == commitThenTail))) continue;
            if (i6Allowed.Contains(name)) i6Seen.Add(name); else i6Bad.Add(name);
        }
        if (sites == 0) throw new SkipException("I6 behavioural half passed; structural half not run: this runtime cannot read method IL");
        Assert.True(i6Bad.Count == 0, "methods construct a routed event without AppendReplaced (I6): " + string.Join(", ", i6Bad.Distinct()));
        Assert.Equal(string.Join(",", i6Allowed.OrderBy(x => x)), string.Join(",", i6Seen.OrderBy(x => x)));
        // RebuildProposed only builds the base; the resume commit must go through ApplyOrdered.
        var applyOrdered = typeof(ReplacementEngine).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Single(x => x.Name == "ApplyOrdered");
        Assert.True(IlReferences(typeof(GameEngine).GetMethod("CommitReplacementResume", BindingFlags.NonPublic | BindingFlags.Instance)!)
            .Any(r => r is MethodInfo mi && mi == applyOrdered), "CommitReplacementResume must commit via ReplacementEngine.ApplyOrdered");
    }

    /// <summary>Named exceptions to the I6 walker: the TestSetLife hook (TestMarkDamage builds DamageMarkedEvent, not a routed kind), plus RebuildProposed (the 616.1 resume's
    /// fresh base event; it commits through ReplacementEngine.ApplyOrdered, asserted below), plus ReplacementEngine.TokenEntering
    /// (0.3.38, D71: a probe move that is never logged or committed; a token is created, not moved (111.1), and its entry runs the
    /// moving card's entry arm on that probe; flagged in the 0.3.38 report for a ruling). Nothing else without a ruling.</summary>
    private static readonly string[] I6Allowlist = { "GameEngine.RebuildProposed", "GameEngine.TestSetLife", "ReplacementEngine.TokenEntering" };

    // --- I7: pending triggers live in state; creation is logged ---

    [MtgTest]
    public static void Test_Inv07_PendingTriggersInState_CreationLogged()
    {
        Assert.NotNull(typeof(GameState).GetProperty("QueuedTriggers"));
        Assert.NotNull(typeof(GameState).GetProperty("DelayedTriggers"));
        var db = Overlay(Critter("t_up", "Upkeep Test", "{3}", 2, 2,
            "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"upkeep\",\"scope\":\"you\"},"
            + "\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}"));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_up", 4)), new List<string>(OppBase), 808);
        TestHelpers.SetupCreature(eng, 0, "t_up");
        // C0 F3: "your upkeep" fires only in its controller's upkeep, so play past one more of player 0's turns (before F3 the
        // opponent's upkeep on the next turn queued it too; this test's old window relied on that).
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 + 2 && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(), "upkeeps must queue triggers");
        Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(), "queued triggers must be placed");
        foreach (var p in eng.Log.OfType<TriggerPlacedEvent>())
            Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.TriggerId == p.TriggerId),
                "every placed trigger pairs with a queued fact");
        foreach (var q in eng.State.QueuedTriggers)
            Assert.True(q.TriggeringEventSeq >= 0 && q.TriggeringEventSeq < eng.Log.Count,
                "live queued triggers cite their triggering Seq");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- I8: decisions and shuffles are logged ---

    [MtgTest]
    public static void Test_Inv08_DecisionsAndShufflesLogged()
    {
        var eng = TestHelpers.New2P(809);
        Assert.True(eng.Pending is MulliganRequest, "game opens awaiting mulligan decisions");
        TestHelpers.KeepAllMulligans(eng);
        var logged = eng.Log.OfType<DecisionLoggedEvent>()
            .Where(e => e.Request is MulliganRequest).ToList();
        Assert.Equal(2, logged.Count);
        foreach (var e in logged)
            Assert.Equal(e.Request.RequestId, e.Response.RequestId);
        var shuffles = eng.Log.OfType<LibraryShuffledEvent>().ToList();
        Assert.Equal(2, shuffles.Count);
        foreach (var s in shuffles)
        {
            Assert.Equal(40, s.ResultingOrder.Length);
            Assert.Equal(40, s.ResultingOrder.Distinct().Count());
        }
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- I9: no per-card code; unsupported names its reason ---

    [MtgTest]
    public static void Test_Inv09_CardsAreData_UnsupportedNamesReason()
    {
        var db = TestHelpers.Cards();
        Assert.Equal(40, db.Count);
        var bad = db.All.Where(d => !d.Supported).ToList();
        Assert.Equal(0, bad.Count, "shipped set: " + string.Join(",", bad.Select(d => d.Id + ":" + d.UnsupportedReason)));
        var doom = DslLoader.LoadFromJson(
            "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"doom\",\"oracleId\":\"doom-test\",\"name\":\"Doom\"," +
            "\"types\":[\"Sorcery\"],\"manaCost\":\"{R}\",\"spell\":{\"targets\":\"none\"," +
            "\"effects\":[{\"node\":\"annihilate\",\"target\":\"you\"}]}}]}").Get("doom");
        Assert.False(doom.Supported);
        Assert.Contains(doom.UnsupportedReason ?? "", "annihilate");
        var seer = DslLoader.LoadFromJson(
            "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"seer\",\"oracleId\":\"seer-test\",\"name\":\"Seer\"," +
            "\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\"," +
            "\"trigger\":{\"on\":\"planeswalk\",\"scope\":\"self\"}," +
            "\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}]}").Get("seer");
        Assert.False(seer.Supported);
        Assert.Contains(seer.UnsupportedReason ?? "", "planeswalk");
    }

    // --- I10: derived characteristics are computed ---

    [MtgTest]
    public static void Test_Inv10_DerivedCharacteristicsComputedNeverCached()
    {
        foreach (var p in new[] { "Power", "Toughness", "Keywords", "Types", "Subtypes", "Colors" })
            Assert.True(typeof(GameObject).GetProperty(p) == null, "GameObject must not cache " + p);
        var eng = TestHelpers.New2P(810);
        TestHelpers.KeepAllMulligans(eng);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        var obj = eng.State.Objects[bear];
        var pt = EffectHooks.LayeredPT(obj, eng.State, eng.Cards);
        Assert.Equal(2, pt.power);
        Assert.Equal(2, pt.toughness);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- I11: rule logic lives in its module ---

    [MtgTest]
    public static void Test_Inv11_RuleLogicLivesInItsDesignatedModule()
    {
        var asm = typeof(GameEngine).Assembly;
        var layerOfs = asm.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.Name == "LayerOf").ToList();
        Assert.Equal(1, layerOfs.Count);
        Assert.Equal(typeof(EffectHooks), layerOfs[0].DeclaringType);
        Assert.NotNull(typeof(EffectHooks).GetMethod("LayerPass", BindingFlags.NonPublic | BindingFlags.Static)); // D1 Part B: the 613.8 pass
        Assert.NotNull(typeof(EffectHooks).GetMethod("LayeredPT"));
        Assert.NotNull(asm.GetType("MtgEngine.ReplacementEngine"));
        Assert.NotNull(typeof(ReplacementEngine).GetMethod("CandidatesFor"));
        Assert.NotNull(typeof(GameEngine).GetMethod("RunSbaOnce", BindingFlags.NonPublic | BindingFlags.Instance),
            "SBA must live in GameEngine");
    }

    /// <summary>I11 (D1, proposal b): the SBA fixed-point check lives in `GameEngine` next to `RunSbaOnce`: `SbaStep` is the only
    /// caller of `RunSbaOnce`, it holds the `StatesEqual` test and the draw, and `AutoAdvanceCore` reaches the SBA only through it.</summary>
    [MtgTest]
    public static void Test_Inv11_SbaFixedPointLivesNextToRunSbaOnce()
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var run = typeof(GameEngine).GetMethod("RunSbaOnce", flags)!;
        var step = typeof(GameEngine).GetMethod("SbaStep", flags);
        Assert.NotNull(step, "GameEngine.SbaStep exists");
        var callers = typeof(GameEngine).Assembly.GetTypes().SelectMany(t => t.GetMethods(flags).Cast<MethodBase>().Concat(t.GetConstructors(flags)))
            .Where(m => IlReferences(m).Contains(run)).Select(m => m.DeclaringType!.Name + "." + m.Name).ToList();
        Assert.Equal("GameEngine.SbaStep", string.Join(",", callers), "RunSbaOnce is called only by SbaStep");
        var refs = IlReferences(step!).ToList();
        Assert.True(refs.Contains(typeof(GameSerialization).GetMethod("StatesEqual")!), "SbaStep holds the state-equality test");
        Assert.True(refs.Any(r => r is ConstructorInfo c && c.DeclaringType == typeof(GameEndedEvent)), "SbaStep declares the draw");
        Assert.True(IlReferences(typeof(GameEngine).GetMethod("AutoAdvanceCore", flags)!).Contains(step!), "AutoAdvanceCore runs SBAs through SbaStep");
    }

    /// <summary>I11 extension (0.3.21, DECISIONS D53): cost totals live in `Costs`. IL scan of the engine assembly: the only readers of
    /// a card's cost modifiers (`CardDefinition.CostModifiers` / `SelfCostModifier`) are `Costs` and `EffectHooks.EffectiveCostModifiers`
    /// (plus the record's own generated members); `EffectiveCostModifiers` and `Costs.Modified` are called only from `Costs`; and the
    /// engine's two total-cost sites delegate to `Costs`. Control: `Costs.SpellTotal` does read them (the scan isn't vacuous).</summary>
    [MtgTest]
    public static void Test_Inv11_CostTotalsLiveInCosts()
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var all = typeof(GameEngine).Assembly.GetTypes().SelectMany(t => t.GetMethods(flags).Cast<MethodBase>().Concat(t.GetConstructors(flags))).ToList();
        bool InCosts(MethodBase m) { for (var t = m.DeclaringType; t != null; t = t.DeclaringType) if (t == typeof(Costs)) return true; return false; }
        var getters = new[] { typeof(CardDefinition).GetProperty("CostModifiers")!.GetMethod!, typeof(CardDefinition).GetProperty("SelfCostModifier")!.GetMethod!,
            typeof(ActivatedDef).GetProperty("SelfCostModifier")!.GetMethod! }; // 0.3.22: the ability-level self modifier (W4)
        var eff = typeof(EffectHooks).GetMethod("EffectiveCostModifiers", flags)!;
        var mod = typeof(Costs).GetMethod("Modified", flags)!;
        var bad = all.Where(m => !InCosts(m) && m.DeclaringType != typeof(CardDefinition) && m.DeclaringType != typeof(ActivatedDef) && m != eff && IlReferences(m).Any(r => getters.Contains(r)))
            .Select(m => m.DeclaringType!.Name + "." + m.Name).ToList();
        Assert.Equal("", string.Join(",", bad), "cost modifiers are read only by Costs and EffectiveCostModifiers");
        var effCallers = all.Where(m => IlReferences(m).Contains(eff) && !InCosts(m)).Select(m => m.DeclaringType!.Name + "." + m.Name).ToList();
        Assert.Equal("", string.Join(",", effCallers), "EffectiveCostModifiers is called only from Costs");
        var modCallers = all.Where(m => IlReferences(m).Contains(mod) && !InCosts(m)).Select(m => m.DeclaringType!.Name + "." + m.Name).ToList();
        Assert.Equal("", string.Join(",", modCallers), "Costs.Modified is called only from Costs");
        Assert.True(IlReferences(typeof(Costs).GetMethod("SpellTotal", flags)!).Contains(eff), "control: SpellTotal reads EffectiveCostModifiers");
        Assert.True(IlReferences(typeof(Costs).GetMethod("AbilityTotal", flags)!).Contains(eff), "control: AbilityTotal reads EffectiveCostModifiers (0.3.22)");
        Assert.True(IlReferences(typeof(GameEngine).GetMethod("TotalCastCost", flags)!).Contains(typeof(Costs).GetMethod("SpellTotal", flags)!), "TotalCastCost delegates to Costs");
        Assert.True(IlReferences(typeof(GameEngine).GetMethod("TotalAbilityCost", flags)!).Contains(typeof(Costs).GetMethod("AbilityTotal", flags)!), "TotalAbilityCost delegates to Costs");
    }

    /// <summary>I11 (D1 Part B, ruling 368d9d7): `LayerPass` is the only ordering of layer-2/4 entries. IL: `PickNext` (613.8a-c)
    /// is called only by `ComputeLayerPass`, which only `LayerPass` calls, which only `Derive24` (the reader behind
    /// `DerivedTypes`, `AppliedLayerEntries`) and, since 0.3.59, `DerivedController` (the controller alone, for speed) call; `LayerEntriesFor` refuses layers 2 and 4. Behaviour: over the
    /// six recorded A2 dependency logs (every 7th prefix with two or more layer-2/4 entries), every object's applied layer-2/4
    /// lists are unchanged when the state's entry list is reversed (no list-order tiebreak).</summary>
    [MtgTest]
    public static void Test_Inv11_LayerPassIsTheOnlyLayer24Ordering()
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var all = typeof(EffectHooks).Assembly.GetTypes().SelectMany(t => t.GetMethods(flags).Cast<MethodBase>().Concat(t.GetConstructors(flags))).ToList();
        string CallersOf(string name)
        {
            var m = typeof(EffectHooks).GetMethod(name, flags)!;
            return string.Join(",", all.Where(x => IlReferences(x).Contains(m)).Select(x => x.Name).Distinct().OrderBy(x => x, StringComparer.Ordinal));
        }
        Assert.Equal("ComputeLayerPass", CallersOf("PickNext"), "613.8a-c ordering is reached only from the pass");
        Assert.Equal("LayerPass", CallersOf("ComputeLayerPass"), "the pass is computed only behind the memo");
        Assert.Equal("Derive24,DerivedController,HasDerivedType", CallersOf("LayerPass"), "the readers of the pass: all of it, the controller alone, or (D108) one card type alone");
        var lef = typeof(EffectHooks).GetMethod("LayerEntriesFor", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (int layer in new[] { 2, 4 })
        {
            bool threw = false;
            try { lef.Invoke(null, new object?[] { null, layer, 0, new List<string>(), null, null }); }
            catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException) { threw = true; }
            Assert.True(threw, $"LayerEntriesFor refuses layer {layer}");
        }
        var gate = typeof(A2OrderGateTests);
        var cards = (string[])gate.GetField("GateCards", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var recorded = gate.GetMethod("RecordedDependencyLog", BindingFlags.NonPublic | BindingFlags.Static)!;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}").All) merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        int states = 0, multi = 0;
        for (int k = 0; k < 6; k++)
        {
            var log = (List<GameEvent>)recorded.Invoke(null, new object[] { "dep" + k })!;
            var s = GameEngine.RebuildFromLog(new[] { log[0] });
            int eligible = 0;
            for (int i = 1; i < log.Count; i++)
            {
                s = EventApplier.Apply(s, log[i]);
                if (s.ContinuousEffects.Count(e => EffectHooks.LayerOf(e.Node) is 2 or 4) < 2 || eligible++ % 7 != 0) continue;
                states++;
                var rev = s with { ContinuousEffects = s.ContinuousEffects.Reverse().ToImmutableArray() };
                foreach (int id in s.Battlefield)
                    foreach (int layer in new[] { 2, 4 })
                    {
                        var a = EffectHooks.AppliedLayerEntries(s.Objects[id], layer, s, db);
                        if (a.Count >= 2) multi++;
                        Assert.Equal(string.Join(",", a.Select(e => e.Id)), string.Join(",", EffectHooks.AppliedLayerEntries(rev.Objects[id], layer, rev, db).Select(e => e.Id)),
                            $"dep{k}@{i} obj {id} layer {layer}: the state's list order does not matter");
                    }
            }
        }
        Assert.True(states > 0 && multi > 0, $"not vacuous ({states} states, {multi} applied lists with two or more entries)");
        Console.WriteLine($"  I11: {states} states, {multi} multi-entry applied lists, independent of list order");
    }

    // --- I12: manifest equals dispatch tables ---

    [MtgTest]
    public static void Test_Inv12_ManifestEqualsDispatchTables()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        var union = DslVocabulary.SpellEffectNodes.Concat(DslVocabulary.TriggerEffectNodes)
            .Concat(DslVocabulary.ActivatedEffectNodes).Distinct()
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();
        Assert.Equal(string.Join(",", union), string.Join(",",
            root.GetProperty("effectNodes").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.TriggerEventsByName.Keys.OrderBy(s => s, StringComparer.Ordinal)),
            string.Join(",", root.GetProperty("triggerEvents").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.Keywords),
            string.Join(",", root.GetProperty("keywords").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.InsteadNodes.OrderBy(s => s, StringComparer.Ordinal)),
            string.Join(",", root.GetProperty("insteadNodes").EnumerateArray().Select(e => e.GetString()).OrderBy(s => s, StringComparer.Ordinal)));
        Assert.Equal(EngineVersion.Current, root.GetProperty("engine").GetString());
        Assert.Equal(DslVersion.Supported, root.GetProperty("dsl").GetString());
        Assert.Equal(RulesVersion.EffectiveDate, root.GetProperty("comprehensiveRules").GetString());
        Assert.Equal(string.Join(",", DslVocabulary.SpellTriples.Select(x => x.Node + "/" + x.Target + "/" + x.Targets)),
            string.Join(",", root.GetProperty("spellTriples").EnumerateArray().Select(e => e.GetProperty("node").GetString() + "/" + e.GetProperty("target").GetString() + "/" + e.GetProperty("targets").GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.SpellTriples.Select(x => x.Target).Concat(DslVocabulary.ActivatedShapes.Select(a => a.Target)).Distinct().OrderBy(x => x, StringComparer.Ordinal)),
            string.Join(",", root.GetProperty("effectTargets").EnumerateArray().Select(e => e.GetString())));
        Assert.True(root.GetProperty("effectTargets").EnumerateArray().Any(e => e.GetString() == "targetPermanent"), "targetPermanent is an accepted effect target from v0.31 (0.3.47: destroy any permanent; manifest v06.targetWordsSince)");
        Assert.Equal(string.Join(",", DslVocabulary.SelfScopedTriggerEvents),
            string.Join(",", root.GetProperty("selfScopedTriggerEvents").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.EffectsPerAbility.Select(e => e.Kind + "=" + e.Count)),
            string.Join(",", root.GetProperty("effectsPerAbility").EnumerateObject().OrderBy(e => e.Name, StringComparer.Ordinal).Select(e => e.Name + "=" + e.Value.GetInt32())));
        Assert.Equal(string.Join(",", DslVocabulary.ActivatedShapes.Select(a => a.Cost + "/" + a.Node + "/" + a.Target)),
            string.Join(",", root.GetProperty("activatedShapes").EnumerateArray().Select(e => e.GetProperty("cost").GetString() + "/" + e.GetProperty("node").GetString() + "/" + e.GetProperty("target").GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.WardCostKinds) + "|" + DslVocabulary.WardMaxPerCard,
            string.Join(",", root.GetProperty("ward").GetProperty("costKinds").EnumerateArray().Select(e => e.GetString())) + "|" + root.GetProperty("ward").GetProperty("maxPerCard").GetInt32());
        Assert.Equal(string.Join(",", DslVocabulary.UnsupportedCardKeys),
            string.Join(",", root.GetProperty("unsupportedCardKeys").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal)),
            string.Join(",", root.GetProperty("cardTypes").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.Supertypes),
            string.Join(",", root.GetProperty("supertypes").EnumerateArray().Select(e => e.GetString())));
        // 0.2.18 contract keys: each is its dispatch table, serialized.
        Assert.Equal(string.Join(",", DslVocabulary.Layouts),
            string.Join(",", root.GetProperty("layouts").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.DefinedLayouts.Where(l => !DslVocabulary.LayoutSet.Contains(l)).OrderBy(l => l, StringComparer.Ordinal)),
            string.Join(",", root.GetProperty("layoutsDefinedNotImplemented").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVersion.Accepted),
            string.Join(",", root.GetProperty("dslAccepted").EnumerateArray().Select(e => e.GetString())));
        foreach (var node in root.GetProperty("insteadPairings").EnumerateObject())
            foreach (var ev in node.Value.EnumerateObject())
            {
                Assert.True(DslVocabulary.Pairs(node.Name, ev.Name), $"manifest pairing {node.Name}>{ev.Name} not in the table");
                Assert.Equal(string.Join(",", DslVocabulary.ModesFor(node.Name, ev.Name)),
                    string.Join(",", ev.Value.EnumerateArray().Select(e => e.GetString())));
            }
        Assert.Equal(DslVocabulary.InsteadPairings.Length,
            root.GetProperty("insteadPairings").EnumerateObject().Sum(n => n.Value.EnumerateObject().Count()));
        Assert.Equal(string.Join(",", DslVocabulary.InsteadTargets),
            string.Join(",", root.GetProperty("insteadTargets").EnumerateArray().Select(e => e.GetString())));
        Assert.Equal(string.Join(",", DslVocabulary.CopyNewTargets),
            string.Join(",", root.GetProperty("copyNewTargets").EnumerateArray().Select(e => e.GetString())));
    }

    // --- I13: schema versioning + versionOk gate ---

    [MtgTest]
    public static void Test_Inv13_SchemaBumpFollowsVersionOkGate()
    {
        foreach (var v in new[] { "0.1", "0.2", "0.3", "0.4", "0.5" })
            DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[]}");
        foreach (var v in new[] { "1.0", "0.51", "9.9" })
        {
            try { DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[]}"); Assert.Fail(v + " must be rejected"); }
            catch (System.IO.InvalidDataException) { }
        }
        string Old(string ver)
            => "{\"$id\":\"https://example.com/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"instead\":{\"properties\":{\"node\":{\"enum\":[\"gainLife\"]}}}}}";
        string addition = ",\"mode\":{\"enum\":[\"double\"]}";
        string New(string ver)
            => "{\"$id\":\"https://example.com/card-dsl.v" + ver + ".json\",\"title\":\"Card DSL v" + ver + "\","
            + "\"properties\":{\"instead\":{\"properties\":{\"node\":{\"enum\":[\"gainLife\"]}" + addition + "}}}}";
        using (var ok = JsonDocument.Parse(SchemaDiff.CompareJson(Old("0.2"), New("0.3"))))
        {
            var r = ok.RootElement;
            Assert.Equal("minor", r.GetProperty("requiredBump").GetString());
            Assert.Equal("minor", r.GetProperty("actualBump").GetString());
            Assert.True(r.GetProperty("versionOk").GetBoolean(), "0.2->0.3 absorbs the 0.2.14 mode addition");
            Assert.True(r.GetProperty("compatible").GetBoolean());
        }
        using (var bad = JsonDocument.Parse(SchemaDiff.CompareJson(Old("0.2"), New("0.2"))))
        {
            var r = bad.RootElement;
            Assert.Equal("minor", r.GetProperty("requiredBump").GetString());
            Assert.Equal("none", r.GetProperty("actualBump").GetString());
            Assert.False(r.GetProperty("versionOk").GetBoolean(), "absorbing the field into 0.2 must fail the gate (the 0.3-split precedent)");
        }
    }

    // --- I14: format data lives in data files ---

    [MtgTest]
    public static void Test_Inv14_FormatDataExternal_LoaderAndEmptyBans()
    {
        var data = Formats.LoadDefault();
        Assert.True(data.Formats.Count >= 1, "at least one format entry must exist");
        foreach (var f in data.Formats)
        {
            Assert.True(!string.IsNullOrEmpty(f.Name), "format entries are named");
            Assert.NotNull(f.Banned);
            Assert.NotNull(f.Restricted);
        }
        Assert.True(data.Formats.All(f => f.Banned.Count == 0), "no bans at adoption");
        foreach (var d in TestHelpers.Cards().All)
            Assert.True(data.IsLegalEverywhere(d.Id), d.Id + " must be legal everywhere at adoption");
        foreach (var p in typeof(CardDefinition).GetProperties())
            Assert.False(p.Name.Contains("ban", StringComparison.OrdinalIgnoreCase)
                || p.Name.Contains("format", StringComparison.OrdinalIgnoreCase)
                || p.Name.Contains("legal", StringComparison.OrdinalIgnoreCase),
                "format data must not live on CardDefinition (" + p.Name + ")");
        // I14 (reworded 0.2.18): formats.json is the source, Formats.EmbeddedJson the engine's copy
        // (I1 forbids reading the file at runtime). The file MUST be found and MUST match; absent = FAIL.
        string? root = HardeningTests.FindRepoRoot();
        Assert.NotNull(root, "repo root (src/schema) not found: I14 cannot be checked");
        string path = System.IO.Path.Combine(root!, "src", "data", "formats.json");
        Assert.True(System.IO.File.Exists(path), "src/data/formats.json is missing");
        // The raw-string literal has no final newline; the file ends with one. Nothing else may differ.
        string file = System.IO.File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n');
        Assert.Equal(Formats.EmbeddedJson.Replace("\r\n", "\n").TrimEnd('\n'), file, "Formats.EmbeddedJson differs from src/data/formats.json");
    }

    // --- I15: illegal actions are rejections ---

    [MtgTest]
    public static void Test_Inv15_IllegalActionsReturnRejectionsNeverThrow()
    {
        var eng = TestHelpers.New2P(815);
        var first = (MulliganRequest)eng.Pending!;
        int logBefore = eng.Log.Count;
        int loggedBefore = eng.Log.OfType<DecisionLoggedEvent>().Count();
        var ok = eng.SubmitDecision(new MulliganResponse(first.RequestId, first.PlayerIndex, true));
        Assert.True(ok.Ok, ok.Rejection?.Reason);
        // Stale: answer the consumed request again.
        var stale = eng.SubmitDecision(new MulliganResponse(first.RequestId, first.PlayerIndex, true));
        Assert.False(stale.Ok);
        Assert.Contains(stale.Rejection?.Reason ?? "", "Stale");
        // Wrong player: current id, other player.
        var cur = eng.Pending!;
        var wrong = eng.SubmitDecision(new MulliganResponse(cur.RequestId, 1 - cur.PlayerIndex, true));
        Assert.False(wrong.Ok);
        Assert.Contains(wrong.Rejection?.Reason ?? "", "pending is for player");
        // Wrong type: priority-shaped answer to a mulligan request.
        var mistyped = eng.SubmitDecision(new PriorityActionResponse(cur.RequestId, cur.PlayerIndex, PriorityActionType.Pass));
        Assert.False(mistyped.Ok);
        Assert.Contains(mistyped.Rejection?.Reason ?? "", "does not match");
        Assert.Equal(loggedBefore + 1, eng.Log.OfType<DecisionLoggedEvent>().Count());
        Assert.Equal(logBefore + 2, eng.Log.Count); // MulliganKeptEvent + the audited answer; the three illegal submits logged nothing
        // Unsupported cards reject at cast time with the DSL reason (never a crash).
        var doomDoc = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"doom\",\"oracleId\":\"doom-test\",\"name\":\"Doom\","
            + "\"types\":[\"Sorcery\"],\"manaCost\":\"{R}\",\"spell\":{\"targets\":\"none\","
            + "\"effects\":[{\"node\":\"annihilate\",\"target\":\"you\"}]}}]}";
        var db = new CardDatabase(TestHelpers.Cards().All.Concat(DslLoader.LoadFromJson(doomDoc).All));
        var eng2 = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>>
            {
                TestHelpers.Deck(("mountain", 20), ("doom", 3)),
                TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            },
            Seed = 77,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng2);
        TestHelpers.DrawUntilHas(eng2, 0, "doom", 1);
        TestHelpers.GoToMainFor(eng2, 0);
        TestHelpers.PlayLandThenTapAll(eng2, 0);
        int hid = TestHelpers.HandCardOf(eng2, 0, "doom");
        Assert.True(hid >= 0, "holds the unsupported spell");
        var pr = eng2.Pending as PriorityActionRequest;
        Assert.NotNull(pr);
        var cast = eng2.SubmitDecision(new PriorityActionResponse(pr!.RequestId, 0, PriorityActionType.CastSpell, hid));
        Assert.False(cast.Ok, "unsupported card must not cast");
        Assert.Contains(cast.Rejection?.Reason ?? "", "not supported");
        Assert.Contains(cast.Rejection?.Reason ?? "", "annihilate");
        FuzzTests.ValidateState(eng2);
    }

    // --- I16: log position always matches Seq order ---

    [MtgTest]
    public static void Test_Inv16_LogPositionAlwaysMatchesSeqOrder()
    {
        // General fuzz-shape harness.
        for (ulong seed = 3000; seed < 3010; seed++)
        {
            var eng = PlayShort(seed);
            FuzzTests.ValidateState(eng);
            AssertSeqAscending(eng);
            AssertReplayEqual(eng);
        }
        // A paused trigger-order decision (Twin Seer queues two ETB draws;
        // driven exactly like the proven 603.3b APNAP test).
        {
            var decks = new List<List<string>>
            {
                TestHelpers.Deck(("island", 8), ("twin_seer", 7)),
                TestHelpers.Deck(("island", 8), ("twin_seer", 7)),
            };
            var eng = TestHelpers.NewGame(decks, seed: 82);
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.AdvanceRamping(eng, 4);
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.DrawUntilHas(eng, 0, "twin_seer", 1);
            TestHelpers.GoToMainFor(eng, 0);
            int seer = TestHelpers.HandCardOf(eng, 0, "twin_seer");
            Assert.True(seer >= 0, "holds Twin Seer");
            TestHelpers.PlayLandThenTapAll(eng, 0);
            TestHelpers.Cast(eng, 0, seer);
            bool sawOrder = false;
            for (int i = 0; i < 50 && !sawOrder; i++)
            {
                if (eng.Pending is TriggerOrderRequest tor)
                {
                    sawOrder = true;
                    Assert.Equal(0, tor.PlayerIndex);
                    Assert.Equal(2, tor.TriggerIds.Length);
                    var r = eng.SubmitDecision(new TriggerOrderResponse(tor.RequestId, 0, tor.TriggerIds));
                    Assert.True(r.Ok, r.Rejection?.Reason);
                    continue;
                }
                if (eng.Pending is PriorityActionRequest pr)
                {
                    eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                    continue;
                }
                if (eng.Pending is DiscardRequest dr)
                {
                    eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, dr.HandCardIds.Take(dr.CountToDiscard).ToImmutableArray()));
                    continue;
                }
                break;
            }
            Assert.True(sawOrder, "two simultaneous triggers must pause for an order");
            TestHelpers.ResolveAll(eng);
            Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Request is TriggerOrderRequest),
                "the answered order must be audit-logged");
            FuzzTests.ValidateState(eng);
            AssertSeqAscending(eng);
            AssertReplayEqual(eng);
        }
        // A paused 616.1 replacement decision (two draw-skips, turn draw).
        {
            var db = Overlay(
                Critter("o_hush1", "Hush One", "{3}", 2, 2, Repl("draw", "you", "skip", "", "indefinite")),
                Critter("o_hush2", "Hush Two", "{3}", 2, 2, Repl("draw", "you", "skip", "", "indefinite")));
            var eng = Fresh2P(db, Mine(("forest", 20), ("o_hush1", 4), ("o_hush2", 4)), new List<string>(OppBase), 3011);
            TestHelpers.SetupCreature(eng, 0, "o_hush1");
            TestHelpers.SetupCreature(eng, 0, "o_hush2");
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                var req = DriveToDrawPause(eng);
                Assert.Equal(2, req.CandidateReplacementIds.Length);
                var r = eng.SubmitDecision(new ReplacementOrderResponse(
                    req.RequestId, req.PlayerIndex, req.CandidateReplacementIds));
                Assert.True(r.Ok, r.Rejection?.Reason);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Request is ReplacementOrderRequest),
                "two covering replacements must pause for an order");
            FuzzTests.ValidateState(eng);
            AssertSeqAscending(eng);
            AssertReplayEqual(eng);
        }
    }

    /// <summary>Drive turns (no combat) until a ReplacementOrderRequest is pending.</summary>
    private static ReplacementOrderRequest DriveToDrawPause(GameEngine eng)
    {
        for (int i = 0; i < 2000; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng); // replacement left pending (flag off)
            var p = eng.Pending;
            if (p is ReplacementOrderRequest ror) return ror;
            if (p is DeclareAttackersRequest dar)
            {
                var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, ImmutableArray<AttackAssignment>.Empty));
                if (!r.Ok) throw new Exception("attackers: " + r.Rejection?.Reason);
            }
            else if (p is DeclareBlockersRequest dbr)
            {
                var r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, ImmutableArray<BlockAssignment>.Empty));
                if (!r.Ok) throw new Exception("blockers: " + r.Rejection?.Reason);
            }
            else if (p is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("pass: " + r.Rejection?.Reason);
            }
            else if (p == null) throw new Exception("idle without a replacement request");
            else throw new Exception($"stuck on {p.GetType().Name}");
        }
        throw new Exception("never reached a replacement request");
    }

    // --- I17: 707.10a — copies cease, never zone-move ---

    [MtgTest]
    public static void Test_Inv17_SpellCopyCeasesToExist_NeverZoneMoves()
    {
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4), ("divination", 2));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("divination", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 612);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d);
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int mark = CastTwinOnStack(eng, stackId);
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == stackId);
        Assert.NotNull(copied, "no SpellCopiedEvent for the divination");
        int copyId = copied!.Copy.Id;
        Assert.True(copied.Copy.IsCopy, "spell copy must carry the IsCopy flag");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copyId),
            "copy must never move to a zone (707.10a: cease to exist)");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.Id == copyId),
            "copy must never arrive from a zone path either");
        Assert.False(eng.State.Objects.ContainsKey(copyId), "ceased copy must be gone from objects");
        FuzzTests.ValidateState(eng);
        AssertSeqAscending(eng);
        AssertReplayEqual(eng);
    }

    private static string Twin(string id = "t_twin", string name = "Twincast Test")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"{1}{U}{U}\",\"types\":[\"Instant\"],\"subtypes\":[],"
            + "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":\"targetSpell\""
            + ",\"newTargets\":\"same\"}]}}";

    private static int CastTwinOnStack(GameEngine eng, int stackId, string twinId = "t_twin")
    {
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, twinId);
        if (hid < 0) throw new Exception($"0 never drew {twinId}");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, hid, stackId);
        return mark;
    }

    // --- I18: paused outcomes computed fresh at resume ---

    [MtgTest]
    public static void Test_Inv18_PausedOutcomeComputedFreshAtResume()
    {
        string Rip(string id = "o_rip", string name = "Rest Test")
            => Critter(id, name, "{3}", 2, 2, Repl("dies", "each", "moveZone", ",\"destination\":\"exile\"", "indefinite"));
        string SkipDies(string id = "o_hush", string name = "Hush Dies")
            => Critter(id, name, "{3}", 2, 2, Repl("dies", "you", "skip", "", "indefinite"));

        // Skip-first: the death never happens; the victim stays. The committed
        // shape is fully determined by the submitted order.
        {
            var db = Overlay(Rip(), SkipDies());
            var eng = Fresh2P(db, Mine(("forest", 20), ("o_rip", 4), ("o_hush", 4), ("grizzly", 4)), new List<string>(OppBase), 604);
            int rip = TestHelpers.SetupCreature(eng, 0, "o_rip");
            int hush = TestHelpers.SetupCreature(eng, 0, "o_hush");
            int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
            int ripId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == rip).Effect.Id;
            int hushId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                var (req, mark) = OppMurderForOrder(eng, bear);
                Assert.Equal(0, req.PlayerIndex);
                Assert.Equal(0, req.TargetEventSeq); // propose is unsequenced: nothing committed pre-answer
                Assert.True(req.CandidateReplacementIds.SequenceEqual(new[] { ripId, hushId }));
                int atResume = eng.Log.Count; // propose logged nothing
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(hushId, ripId)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == bear));
                Assert.True(eng.State.Battlefield.Contains(bear), "answer, not setup, kept the victim");
                var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
                Assert.Equal(1, apps.Count);
                Assert.Equal(hushId, apps[0].ReplacementId);
                var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                    .First(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged lands after the applied facts");
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            FuzzTests.ValidateState(eng);
            AssertSeqAscending(eng);
            AssertReplayEqual(eng);
        }
        // Exile-first on the identical pre-state: the victim is exiled and the
        // main event's Seq is fresh (== log length at resume), cited by the
        // applied fact — the same choice point, opposite committed outcome.
        {
            var db = Overlay(Rip(), SkipDies());
            var eng = Fresh2P(db, Mine(("forest", 20), ("o_rip", 4), ("o_hush", 4), ("grizzly", 4)), new List<string>(OppBase), 605);
            int rip = TestHelpers.SetupCreature(eng, 0, "o_rip");
            int hush = TestHelpers.SetupCreature(eng, 0, "o_hush");
            int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
            int ripId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == rip).Effect.Id;
            int hushId = eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == hush).Effect.Id;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                var (req, mark) = OppMurderForOrder(eng, bear);
                Assert.Equal(0, req.TargetEventSeq);
                int atResume = eng.Log.Count;
                var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                    ImmutableArray.Create(ripId, hushId)));
                Assert.True(ok.Ok, ok.Rejection?.Reason);
                var mv = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == bear);
                Assert.NotNull(mv);
                Assert.Equal(Zone.Exile, mv!.NewObject.Zone);
                Assert.Equal(atResume, mv.Seq); // main Seq reserved fresh at resume
                var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().ToList();
                Assert.Equal(1, apps.Count);
                Assert.Equal(mv.Seq, apps[0].TargetEventSeq); // applied cites the committed main
                Assert.True(mv.Seq < apps[0].Seq, "main first, applied after");
                var logged = eng.Log.Skip(mark).OfType<DecisionLoggedEvent>()
                    .First(e => e.Request is ReplacementOrderRequest rr && rr.RequestId == req.RequestId);
                Assert.True(logged.Seq > apps[0].Seq, "DecisionLogged lands after the applied facts");
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            FuzzTests.ValidateState(eng);
            AssertSeqAscending(eng);
            AssertReplayEqual(eng);
        }
    }

    // --- I19: token creation is a replacement sink ---

    [MtgTest]
    public static void Test_Inv19_TokenCreationIsAReplacementSink()
    {
        // Behavioural half: a damage-replacing shield and a draw→token entry are
        // live; the entry's own sink path creates tokens. CandidatesFor lists
        // nothing for a TokenCreatedEvent, and no applied fact ever cites one.
        string tok = "\"token\":{\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"]}";
        var over = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.5\",\"cards\":["
            + Critter("o_fog19", "Fog Test", "{3}", 2, 2, Repl("damage", "you", "preventDamage", ",\"amount\":3,\"target\":\"you\"", "indefinite")) + ","
            + Critter("o_hoard19", "Hoard Test", "{3}", 2, 2, Repl("draw", "you", "createToken", ",\"amount\":1," + tok, "indefinite")) + "]}");
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        var db = new CardDatabase(merged.Values);
        string tokenId = db.Get("o_hoard19").Replacements![0].InsteadTokenId!;
        var eng = Fresh2P(db, Mine(("forest", 24), ("o_fog19", 4), ("o_hoard19", 4)), new List<string>(OppBase), 819);
        TestHelpers.SetupCreature(eng, 0, "o_fog19");   // dig for the shield first: the hoarder eats player-0 draws
        TestHelpers.SetupCreature(eng, 0, "o_hoard19");
        int mark = eng.Log.Count;
        TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2); // reach a player-0 draw step
        var made = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Where(e => e.Token.DefinitionId == tokenId).ToList();
        Assert.True(made.Count >= 1, "the draw→token sink must have created a token with both entries live");
        var tokenSeqs = eng.Log.OfType<TokenCreatedEvent>().Select(e => e.Seq).ToHashSet();
        Assert.False(eng.Log.OfType<ReplacementAppliedEvent>().Any(a => tokenSeqs.Contains(a.TargetEventSeq)),
            "no ReplacementAppliedEvent may cite a TokenCreatedEvent");
        Assert.True(eng.State.ReplacementEffects.Any(e => e.ReplacesEvent == "damage")
            && eng.State.ReplacementEffects.Any(e => e.ReplacesEvent == "draw"), "draw- and damage-replacing entries are live");
        var probe = new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, tokenId, 0, 0, Zone.Battlefield,
            false, 0, 0, eng.State.TurnNumber), "I19 probe", null);
        Assert.Equal(0, ReplacementEngine.CandidatesFor(probe, eng.State, db).Count);
        FuzzTests.ValidateState(eng);
        AssertSeqAscending(eng);
        AssertReplayEqual(eng);

        // Structural half (what the ablation trips): with zero candidates,
        // AppendReplaced commits exactly like Append, so routing tokens through
        // it is invisible behaviourally until someone adds a token arm. Pin the
        // routing itself from the engine's IL: no method that constructs a
        // TokenCreatedEvent calls AppendReplaced, and neither AppendReplaced
        // nor the ReplacementEngine entry points reference TokenCreatedEvent
        // (no candidate/apply/resume arm for tokens).
        //
        // Scope: the scan sees DIRECT calls only. A helper that wraps
        // AppendReplaced (or one of the routing methods) and is called from a
        // token construction site would get past it. Any such wrapper must be
        // added to the `routing` list below and to the construction-site check.
        var asm = typeof(GameEngine).Assembly;
        var appendReplaced = typeof(GameEngine).GetMethod("AppendReplaced", BindingFlags.NonPublic | BindingFlags.Instance);
        var append = typeof(GameEngine).GetMethod("Append", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(GameEvent) }, null);
        Assert.NotNull(appendReplaced);
        Assert.NotNull(append);
        // A runtime that cannot read IL (e.g. a browser/Mono-wasm harness) must
        // not let the structural half pass silently: report SKIP with a reason.
        byte[]? probeIl;
        try { probeIl = appendReplaced!.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException) { probeIl = null; }
        if (probeIl == null || probeIl.Length == 0)
            throw new SkipException("I19 behavioural half passed; structural half not run: this runtime cannot read method IL");
        var tokenCtor = typeof(TokenCreatedEvent).GetConstructors().Single(c => c.GetParameters().Length == 4);
        var constructors = new List<MethodBase>();
        foreach (var m in AllMethods(asm))
        {
            var refs = IlReferences(m).ToList();
            if (!refs.Any(r => r is ConstructorInfo ci && ci == tokenCtor)) continue;
            constructors.Add(m);
            Assert.False(refs.Any(r => r is MethodInfo mi && mi == appendReplaced),
                $"{m.DeclaringType?.Name}.{m.Name} builds a TokenCreatedEvent and calls AppendReplaced (I19: token creation is a sink)");
        }
        Assert.True(constructors.Any(m => m.Name == "CreateTokens" && m.DeclaringType == typeof(GameEngine)),
            "CreateTokens must be a TokenCreatedEvent construction site (scan is not vacuous)");
        Assert.True(IlReferences(typeof(GameEngine).GetMethod("CreateTokens", BindingFlags.NonPublic | BindingFlags.Instance)!)
            .Any(r => r is MethodInfo mi && mi == append), "CreateTokens commits through the plain Append path");
        var routing = new List<MethodBase> { appendReplaced! };
        routing.AddRange(typeof(ReplacementEngine).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m.Name is "CandidatesFor" or "Apply" or "ApplyOrdered" or "TryApplyOne"));
        Assert.Equal(5, routing.Count);
        foreach (var m in routing)
            Assert.False(IlReferences(m).Any(r => (r is Type t && t == typeof(TokenCreatedEvent))
                    || (r is MemberInfo mem && mem is not Type && mem.DeclaringType == typeof(TokenCreatedEvent))),
                $"{m.DeclaringType?.Name}.{m.Name} references TokenCreatedEvent (I19: no token arm in replacement routing)");
    }

    // --- I20: attachment state (slice AE, walkthrough 2026-11-20 §3) ---

    /// <summary>I20 structural scan over `methods`: AttachedEvent is built only by GameEngine.AttachObject/UnattachObject;
    /// GameObject.AttachedTo is read only by EffectHooks.HostOf (and GameObject's own record members); attach legality
    /// (LegalEquipHost) is called only from equip resolution and the 704.5n gather. Returns one line per violation.</summary>
    internal static List<string> I20Violations(IEnumerable<MethodBase> methods)
    {
        var v = new List<string>();
        var ctor = typeof(AttachedEvent).GetConstructors().Single(c => c.GetParameters().Length == 6);
        var getAttached = typeof(GameObject).GetProperty("AttachedTo")!.GetMethod!;
        var legal = typeof(GameEngine).GetMethod("LegalEquipHost", BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var m in methods)
        {
            string n = $"{m.DeclaringType?.Name}.{m.Name}";
            var refs = IlReferences(m).ToList();
            if (refs.Any(r => r is ConstructorInfo ci && ci == ctor) && n is not ("GameEngine.AttachObject" or "GameEngine.UnattachObject"))
                v.Add($"{n} builds an AttachedEvent (I20: only AttachObject/UnattachObject)");
            if (refs.Any(r => r is MethodInfo mi && mi == getAttached) && m.DeclaringType != typeof(GameObject) && n != "EffectHooks.HostOf")
                v.Add($"{n} reads GameObject.AttachedTo (I20: only through EffectHooks.HostOf)");
            if (refs.Any(r => r is MethodInfo mi && mi == legal) && n != "GameEngine.ResolveAttach" && !m.Name.Contains("IllegalAttachments", StringComparison.Ordinal))
                v.Add($"{n} decides attach legality (I20: only equip resolution and 704.5n)");
            // D98: the second writer is the move event of an entering Aura (Auras.WithHost); the applier of AttachedEvent writes the state.
            if (refs.Any(r => r is MethodInfo mi && mi.Name == "set_AttachedTo" && mi.DeclaringType == typeof(GameObject)) && m.DeclaringType != typeof(GameObject)
                && n != "Auras.WithHost" && !m.Name.Contains("ApplyAttached", StringComparison.Ordinal))
                v.Add($"{n} writes GameObject.AttachedTo (I20: only Auras.WithHost and AttachedEvent's applier)");
            if (refs.Any(r => r is MethodInfo mi && mi.DeclaringType?.Name == "Auras" && mi.Name == "LegalHost")
                && !(n == "GameEngine.WhyNotEnchant" || AuraEntryOrSba(m)))
                v.Add($"{n} decides what an Aura may enchant (I20: only the cast, the entry pass and 704.5m)");
        }
        return v;
    }

    private static bool AuraEntryOrSba(MethodBase m) => m.DeclaringType?.FullName?.Contains("MtgEngine.Auras", StringComparison.Ordinal) == true // Auras.Entry and its local function
        || $"{m.DeclaringType?.Name}.{m.Name}".Contains("StrandedAuras", StringComparison.Ordinal);
    // Decoy for the I20 ablation (D98): writes a host outside the one writer.
    private static GameObject I20HostDecoy(GameObject o) => o with { AttachedTo = new Target(TargetType.Permanent, 2) };

    // Decoy for the I20 ablation: appends the event outside the helpers.
    private static GameEvent I20Decoy() => new AttachedEvent(0, 1, null, new Target(TargetType.Permanent, 2), "decoy", null);

    [MtgTest]
    public static void Test_Inv20_AttachmentStateHasOneWriterAndOneReader()
    {
        byte[]? probe;
        try { probe = typeof(EffectHooks).GetMethod("HostOf")!.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException) { probe = null; }
        if (probe == null || probe.Length == 0) throw new SkipException("I20 structural scan not run: this runtime cannot read method IL");
        var engine = AllMethods(typeof(GameEngine).Assembly).ToList();
        var found = I20Violations(engine);
        Assert.True(found.Count == 0, "I20 violations: " + string.Join("; ", found));
        // Not vacuous: the helpers are the construction sites, HostOf is a reader, and both legality callers exist.
        var ctor = typeof(AttachedEvent).GetConstructors().Single(c => c.GetParameters().Length == 6);
        Assert.Equal(2, engine.Count(m => IlReferences(m).Any(r => r is ConstructorInfo ci && ci == ctor)), "two AttachedEvent construction sites");
        Assert.True(IlReferences(typeof(EffectHooks).GetMethod("HostOf")!).Any(r => r is MethodInfo mi && mi.Name == "get_AttachedTo"), "HostOf reads AttachedTo");
        // Ablation: a method that appends the event directly is caught.
        var decoy = typeof(InvariantTests).GetMethod(nameof(I20Decoy), BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.True(I20Violations(engine.Append(decoy)).Any(x => x.StartsWith("InvariantTests.I20Decoy", StringComparison.Ordinal)), "ablation: the decoy is reported");
        var hostDecoy = typeof(InvariantTests).GetMethod(nameof(I20HostDecoy), BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.True(I20Violations(engine.Append(hostDecoy)).Any(x => x.StartsWith("InvariantTests.I20HostDecoy", StringComparison.Ordinal)), "ablation: the host decoy is reported (D98)");
        Assert.True(engine.Any(m => m.Name == "WithHost" && IlReferences(m).Any(r => r is MethodInfo mi && mi.Name == "set_AttachedTo")), "WithHost is a writer (not vacuous)");
    }

    // --- I21: selectors read only the caller's characteristics view ---

    /// <summary>Methods reachable from the roots through direct calls, ldftn (lambdas) and constructors, following any method
    /// declared in the engine assembly or in a root's own assembly. Returns the first forbidden method reached, with its path.</summary>
    private static string? I21Violation(IEnumerable<MethodBase> roots)
    {
        var engineAsm = typeof(GameEngine).Assembly;
        var rootList = roots.ToList();
        var follow = new HashSet<Assembly> { engineAsm };
        foreach (var r in rootList) if (r.DeclaringType != null) follow.Add(r.DeclaringType.Assembly);
        var from = new Dictionary<MethodBase, MethodBase?>();
        var queue = new Queue<MethodBase>();
        foreach (var r in rootList) if (from.TryAdd(r, null)) queue.Enqueue(r);
        while (queue.Count > 0)
        {
            var m = queue.Dequeue();
            if (m.DeclaringType == typeof(EffectHooks) && (m.Name.StartsWith("Derived", StringComparison.Ordinal)
                    || m.Name is "LayeredPT" or "LayerEntriesFor"))
            {
                var path = new List<string>();
                for (MethodBase? x = m; x != null; x = from[x]) path.Add($"{x.DeclaringType?.Name}.{x.Name}");
                path.Reverse();
                return string.Join(" -> ", path);
            }
            foreach (var r in IlReferences(m))
                if (r is MethodBase mb && mb.DeclaringType != null && follow.Contains(mb.DeclaringType.Assembly) && from.TryAdd(mb, m))
                    queue.Enqueue(mb);
        }
        return null;
    }

    private static IEnumerable<MethodBase> MethodsOf(params Type[] types)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var t in types)
        {
            foreach (var n in t.GetNestedTypes(all).Concat(new[] { t }))
            {
                foreach (var m in n.GetMethods(all)) yield return m;
                foreach (var c in n.GetConstructors(all)) yield return c;
            }
        }
    }

    [MtgTest]
    public static void Test_Inv21_SelectorsReadOnlyTheCharacteristicsView()
    {
        // Signature half: no Selectors entry point takes game state; the only characteristics it can see are the CharView.
        foreach (var m in typeof(Selectors).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            Assert.False(m.GetParameters().Any(p => p.ParameterType == typeof(GameState) || p.ParameterType == typeof(CardDatabase) || p.ParameterType == typeof(GameObject)),
                $"Selectors.{m.Name} takes game state (I21: only a characteristics view)");
        byte[]? probe;
        try { probe = typeof(Selectors).GetMethod("Matches")!.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException) { probe = null; }
        if (probe == null || probe.Length == 0)
            throw new SkipException("I21 signature half passed; IL half not run: this runtime cannot read method IL");
        // IL half: nothing reachable from Selectors (or the view/candidate types) calls Derived*, LayeredPT or LayerEntriesFor.
        var roots = MethodsOf(typeof(Selectors), typeof(Selector), typeof(CharView), typeof(Candidate), typeof(SelectorContext)).ToList();
        // D1 Part B retired Selectors.Reads (the structural 613.8 keys); Shorthand is the other entry point the layer pass uses.
        Assert.True(roots.Any(m => m.Name == "Matches") && roots.Any(m => m.Name == "Shorthand"), "the scan covers Matches and Shorthand");
        string? v = I21Violation(roots);
        Assert.True(v == null, "I21: Selectors reaches " + v);
        // Ablation: the same scan over a decoy that reaches DerivedTypes through a helper must report it.
        string? d = I21Violation(MethodsOf(typeof(I21Decoy)));
        Assert.True(d != null && d.Contains("DerivedTypes"), "the scan must catch an indirect Derived* call (decoy), got: " + (d ?? "nothing"));
        // The real caller side still derives: EntryAppliesTo's layered overload is where Derived* is called, not Selectors.
        Assert.True(I21Violation(new MethodBase[] { typeof(EffectHooks).GetMethod("EntryAppliesTo", new[] { typeof(ContinuousEffectEntry), typeof(GameObject), typeof(GameState), typeof(CardDatabase) })! }) != null,
            "control: the layered EntryAppliesTo overload derives the view (the scan is not blind)");
    }

    /// <summary>I22 (E1): the leaves arm of watcher detection reads only the group's S0 (its `view` parameter) and the movers' logged
    /// LKI: its body references neither the engine's live State nor EffectHooks.HostOf (603.10a; second opinion #10). The enters arm
    /// (look-forward) does read live state, which shows the scan is not blind. Behaviour half: the three ablations in WatcherTests.</summary>
    [MtgTest]
    public static void Test_Inv22_LeaveWatchersReadOnlyS0AndLki()
    {
        const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Instance;
        var leave = typeof(GameEngine).GetMethod("DetectLeaveWatchers", f);
        var enter = typeof(GameEngine).GetMethod("DetectEnterWatchers", f);
        Assert.NotNull(leave, "both arms exist"); Assert.NotNull(enter, "both arms exist");
        Assert.True(leave.GetParameters().Any(p => p.ParameterType == typeof(GameState)), "the leaves arm takes its view (S0) as a parameter");
        byte[]? probe;
        try { probe = leave.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException) { probe = null; }
        if (probe == null || probe.Length == 0) throw new SkipException("I22 IL half not run: this runtime cannot read method IL");
        string? Bad(MethodBase m) => IlReferences(m).Select(r =>
            r.DeclaringType == typeof(GameEngine) && r.Name == "get_State" ? "GameEngine.State"
            : r.DeclaringType == typeof(EffectHooks) && r.Name == "HostOf" ? "EffectHooks.HostOf" : null).FirstOrDefault(x => x != null);
        string? v = Bad(leave);
        Assert.True(v == null, "I22: the leaves arm reads " + v);
        Assert.True(Bad(enter) != null, "control: the enters arm reads live state (the scan is not blind)");
        Assert.True(Bad(typeof(I22Decoy).GetMethod("Leaves", BindingFlags.Public | BindingFlags.Static)!) != null, "decoy: a leaves arm calling HostOf is caught");
    }

    /// <summary>I25 (D122): groups of identical tokens are beside the state: no record of the state or the log mentions them, folding an event never reads them, and one place carries them. That
    /// the answers are the same is TokenGroupTests' part.</summary>
    [MtgTest]
    public static void Test_Inv25_GroupsAreBesideTheState()
    {
        var mine = new[] { typeof(TokenGroups), typeof(TokenGroup), typeof(EffectFacts), typeof(Walk) };
        foreach (var root in new[] { typeof(GameState), typeof(GameEvent) }) Assert.False(ReachableTypes(root).Any(mine.Contains), $"{root.Name} holds no group");
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        bool Reads(MethodBase m) => IlOps(m).Any(x => mine.Contains(x.Member?.DeclaringType));
        Assert.Equal("", string.Join(",", typeof(EventApplier).GetMethods(all).Where(Reads).Select(m => m.Name)), "the applier reads no group (I4)");
        var carriers = typeof(GameState).Assembly.GetTypes().Where(t => t != typeof(TokenGroups)).SelectMany(t => t.GetMethods(all)).Where(m => IlOps(m).Any(x => x.Member is MethodInfo { Name: "Carry" } c && c.DeclaringType == typeof(TokenGroups))).Select(m => m.Name).ToList();
        Assert.Equal("CommitLogged", string.Join(",", carriers), "carried where an event is committed, and nowhere else");
    }

    /// <summary>I24 (0.3.41, D67): a preview never changes the game. Structural: the preview entry points (PreviewCombatFor,
    /// PreviewBlocksFor, PreviewNotAllowed, OpenStaging, Refused, Norm) store no GameEngine field and call no state, pending, log
    /// or submit writer; SandboxFor and EndRun store only `_preview` (the TEST-ONLY ablation path that runs on the real engine).
    /// Control: SubmitDecision does write. Behavioural: after previews of a bushido combat the real state, log, sequence, pending
    /// request and random stream are unchanged (PreviewTests checks this after every preview it makes); ablation OnRealEngine
    /// grows the real log (Test_PS15_Ablation_OnRealEngine_Fails).</summary>
    [MtgTest]
    public static void Test_Inv24_PreviewNeverChangesTheGame()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        var writers = new HashSet<string> { "set_State", "set_Pending", "Append", "CommitLogged", "SubmitDecision", "SubmitOne", "DriveLoop", "AutoAdvance", "EmitPriorityRequest" };
        IEnumerable<string> Writes(MethodBase m) => IlOps(m).Where(x =>
            ((x.Op == OpCodes.Stfld || x.Op == OpCodes.Stsfld) && x.Member is FieldInfo f && f.DeclaringType == typeof(GameEngine))
            || (x.Op == OpCodes.Call || x.Op == OpCodes.Callvirt) && x.Member is MethodInfo mi && mi.DeclaringType == typeof(GameEngine) && writers.Contains(mi.Name))
            .Select(x => x.Member.Name);
        MethodBase M(string n) => typeof(GameEngine).GetMethods(all).Single(x => x.Name == n);
        foreach (var n in new[] { "PreviewCombatFor", "PreviewBlocksFor", "PreviewLoopFor", "PreviewStackFor", "RoundSince", "ChangeBetween", "PreviewNotAllowed", "OpenStaging", "Refused", "Norm" })
        {
            var w = Writes(M(n)).ToList();
            Assert.True(w.Count == 0, $"I24: {n} writes {string.Join(", ", w)}");
        }
        foreach (var n in new[] { "SandboxFor", "EndRun" })
            Assert.True(Writes(M(n)).All(x => x == "_preview"), $"I24: {n} writes only _preview: {string.Join(", ", Writes(M(n)))}");
        Assert.Equal("DriveLoop, _loop, set_Pending", string.Join(", ", Writes(M("TryRound")).Order(StringComparer.Ordinal)), "I24 (D126): TryRound sets up and drives the sandbox it has just made, and nothing else"); // LoopTests.Loop checks the real game
        Assert.True(Writes(M("SubmitDecision")).Any(), "control: SubmitDecision writes (the scan is not blind)");
        PreviewTests.Test_PS15_Preview_RealGameUntouched(); // the behavioural half
    }

    /// <summary>I23 (ruling 7a205ad): outside the allowlist no engine method reads the
    /// stored GameObject.ControllerIndex; everything else goes through
    /// EffectHooks.DerivedController (CR 613.1b, layer 2). Allowlist: GameObject's own
    /// members, the event appliers, the layer-2 derivation, the ablation seam, and the
    /// construction sites that carry the stored base into a new object.</summary>
    [MtgTest]
    public static void Test_Inv23_NoStoredControllerReadsOutsideAllowlist()
    {
        var getter = typeof(GameObject).GetProperty(nameof(GameObject.ControllerIndex))!.GetGetMethod()!;
        byte[]? probe;
        try { probe = getter.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException) { probe = null; }
        if (probe == null) throw new SkipException("I23 not run: this runtime cannot read method IL");
        bool Reads(MethodBase m) => IlReferences(m).Any(r => r is MethodInfo mi && mi == getter);
        var violations = AllMethods(typeof(GameEngine).Assembly)
            .Where(m => !I23Allowed(m) && Reads(m))
            .Select(m => Outer(m.DeclaringType!).Name + "." + m.Name).Distinct().OrderBy(x => x).ToList();
        Assert.True(violations.Count == 0, "I23: stored-controller reads outside the allowlist: " + string.Join(", ", violations));
        Assert.True(Reads(typeof(EffectHooks).GetMethod("StoredForAblation", BindingFlags.NonPublic | BindingFlags.Static)!),
            "control: the allowlisted seam does read the stored controller (the scan is not blind)");
        var decoy = typeof(I23Decoy).GetMethod("WhoControls", BindingFlags.Public | BindingFlags.Static)!;
        Assert.True(Reads(decoy) && !I23Allowed(decoy), "decoy: a direct ControllerIndex read is caught");
        var lambda = typeof(I23Decoy).GetNestedTypes(BindingFlags.NonPublic).SelectMany(t => t.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)).FirstOrDefault(Reads);
        Assert.True(lambda != null && !I23Allowed(lambda), "decoy: a read inside a compiler-generated lambda is caught");
    }

    private static Type Outer(Type t) { while (t.DeclaringType != null) t = t.DeclaringType; return t; }

    private static readonly Dictionary<Type, string[]> I23Allow = new()
    {
        [typeof(EffectHooks)] = new[] { "StoredForAblation", "AppliesInPass", "GivesController", "ComputeLayerPass", "Derive24", "DerivedController" },
        [typeof(GameEngine)] = new[] { "AppendReplaced", "RebuildProposed", "MoveZone" },
    };

    private static bool I23Allowed(MethodBase m)
    {
        var outer = Outer(m.DeclaringType!);
        if (outer == typeof(GameObject) || outer == typeof(EventApplier)) return true;
        if (!I23Allow.TryGetValue(outer, out var names)) return false;
        // m itself, or a lambda / local function compiled from it ("<Name>b__", "<Name>g__").
        string n = m.Name;
        return names.Any(a => n == a || n.StartsWith("<" + a + ">"));
    }

    private static class I23Decoy
    {
        public static int WhoControls(GameObject o) => o.ControllerIndex;
        public static IEnumerable<int> All(IEnumerable<GameObject> os) => os.Select(o => o.ControllerIndex);
    }

    private static class I22Decoy
    {
        public static bool Leaves(GameObject w, GameState s) => EffectHooks.HostOf(w, s) != null;
    }

    /// <summary>I21 ablation decoy: a "selector" that derives types itself, one call removed.</summary>
    private static class I21Decoy
    {
        public static bool Matches(GameObject o, GameState s, CardDatabase c) => Helper(o, s, c).Contains("Creature");
        private static List<string> Helper(GameObject o, GameState s, CardDatabase c) => EffectHooks.DerivedTypes(o, s, c).types;
    }

    /// <summary>I1: the ambient time/entropy members the engine must never reference (null = fine).</summary>
    private static string? ForbiddenAmbient(MemberInfo r)
    {
        var dt = r is Type t ? t : r.DeclaringType;
        if (dt == null) return null;
        if (dt == typeof(DateTime) && r.Name is "get_Now" or "get_UtcNow" or "get_Today") return "DateTime." + r.Name;
        if (dt == typeof(DateTimeOffset) && r.Name is "get_Now" or "get_UtcNow") return "DateTimeOffset." + r.Name;
        if (dt == typeof(Environment) && r.Name is "get_TickCount" or "get_TickCount64") return "Environment." + r.Name;
        if (dt == typeof(System.Diagnostics.Stopwatch)) return "Stopwatch." + r.Name;
        if (dt == typeof(Random)) return "System.Random." + r.Name;
        if (dt == typeof(Guid) && r.Name == "NewGuid") return "Guid.NewGuid";
        return null;
    }

    private static IEnumerable<MethodBase> AllMethods(Assembly asm)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var t in asm.GetTypes())
        {
            foreach (var m in t.GetMethods(all)) yield return m;
            foreach (var c in t.GetConstructors(all)) yield return c;
        }
    }

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>Members and types a method body references (call/callvirt/newobj/
    /// ldftn targets, field refs, and isinst/castclass/box/ldtoken types),
    /// read from its IL. Minimal ECMA-335 operand walker; test-only.</summary>
    /// <summary>Like IlReferences, with each reference's opcode (stfld vs ldfld).</summary>
    internal static IEnumerable<(OpCode Op, MemberInfo Member)> IlOps(MethodBase m)
    {
        byte[]? il = m.GetMethodBody()?.GetILAsByteArray();
        if (il == null) yield break;
        Type[]? typeArgs = m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArgs = m.IsGenericMethod ? m.GetGenericArguments() : null;
        int i = 0;
        while (i < il.Length)
        {
            short v = il[i++];
            if (v == 0xFE) v = unchecked((short)(0xFE00 | il[i++]));
            var op = OpCodesByValue[v];
            int size = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
            if (op.OperandType is OperandType.InlineMethod or OperandType.InlineField)
            {
                MemberInfo? r = null;
                try { r = m.Module.ResolveMember(BitConverter.ToInt32(il, i), typeArgs, methodArgs); }
                catch (ArgumentException) { }
                if (r != null) yield return (op, r);
            }
            i += size;
        }
    }

    internal static IEnumerable<MemberInfo> IlReferences(MethodBase m)
    {
        byte[]? il = m.GetMethodBody()?.GetILAsByteArray();
        if (il == null) yield break;
        Type[]? typeArgs = m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArgs = m.IsGenericMethod ? m.GetGenericArguments() : null;
        int i = 0;
        while (i < il.Length)
        {
            short v = il[i++];
            if (v == 0xFE) v = unchecked((short)(0xFE00 | il[i++]));
            var op = OpCodesByValue[v];
            int size = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
            if (op.OperandType is OperandType.InlineMethod or OperandType.InlineType or OperandType.InlineTok or OperandType.InlineField)
            {
                MemberInfo? r = null;
                try { r = m.Module.ResolveMember(BitConverter.ToInt32(il, i), typeArgs, methodArgs); }
                catch (ArgumentException) { } // unresolvable generic context: not an engine member
                if (r != null) yield return r;
            }
            i += size;
        }
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    /// <summary>Opponent murders the victim; the destruction pauses for a
    /// 616.1 choice. Returns (request, log mark at cast).</summary>
    private static (ReplacementOrderRequest req, int mark) OppMurderForOrder(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 1, m, victim);
        for (int i = 0; i < 500; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng); // replacement left pending (flag off)
            var p = eng.Pending;
            if (p is ReplacementOrderRequest ror) return (ror, mark);
            if (p is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("pass: " + r.Rejection?.Reason);
            }
            else if (p == null) throw new Exception("idle without a replacement request");
            else throw new Exception($"stuck on {p.GetType().Name}");
        }
        throw new Exception("never reached a replacement request");
    }
}
