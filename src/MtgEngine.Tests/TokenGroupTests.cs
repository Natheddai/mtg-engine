using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>D122 (I10, I25; ruling ENGINE-2026-12-31-identical-tokens): identical tokens as one group. A group changes speed only: the walkthrough's table of what splits a
/// group, one test a row, each with every token's own answers worked out as before groups and compared with what its group says; the ablations; the
/// carried index against one built anew after every event; random games with groups from two tokens on.</summary>
public static class TokenGroupTests
{
    // ------------------------------------------------------------------ the checks
    /// <summary>In this state: the index is what a new one would be, the lists beside it miss nothing, and each member's own answers are its group's.</summary>
    internal static int CheckState(GameEngine eng, string at)
    {
        var s = eng.State; if (TokenGroups.Of(s) == null) return 0;
        Assert.Equal(null, eng.TestListsMiss(), $"{at}: a list misses");
        var groups = new List<List<int>>(); foreach (var g in TokenGroups.Each(s)) { var l = new List<int>(); foreach (int id in g) l.Add(id); groups.Add(l); }
        var big = groups.Where(g => g.Count > 1).ToList(); if (big.Count == 0) return 0;
        var blockers = groups.Take(40).Select(g => g[0]).ToList();
        var said = big.Select(g => eng.TestAnswersOf(g[0], blockers.Where(b => !g.Contains(b)).ToList())).ToList();
        var views = Enumerable.Range(0, s.Players.Length).Select(p => PlayerSurfaceTests.Canon(eng.ViewFor(p))).ToList();
        AsBefore(() =>
        {
            for (int i = 0; i < big.Count; i++)
                foreach (int id in big[i].Count <= 12 ? big[i] : big[i].Take(4).Concat(big[i].TakeLast(4)))
                    Assert.Equal(eng.TestAnswersOf(id, blockers.Where(b => !big[i].Contains(b)).ToList()), said[i], $"{at}: token {id} by itself, and what its group says");
            for (int p = 0; p < views.Count; p++) Assert.Equal(PlayerSurfaceTests.Canon(eng.ViewFor(p)), views[p], $"{at}: the view of seat {p}");
        });
        return big.Count;
    }
    private static void AsBefore(Action run) { int? few = TokenGroups.TestFewest; TokenGroups.TestFewest = int.MaxValue; try { run(); } finally { TokenGroups.TestFewest = few; } }

    /// <summary>Runs with groups from <paramref name="few"/> tokens on, and after every event compares the carried index with one built anew.</summary>
    internal static T Checked<T>(int few, Func<T> run)
    {
        TokenGroups.TestFewest = few;
        TokenGroups.TestAfterEvent = (s, e) =>
        {
            if (TokenGroups.Of(s) is { } carried) Assert.Equal(TokenGroups.Build(s).TestText(), carried.TestText(), $"the groups carried over event {e.Seq}, {e.GetType().Name}");
        };
        try { return run(); } finally { TokenGroups.TestAfterEvent = null; TokenGroups.TestFewest = null; }
    }

    // ------------------------------------------------------------------ the table
    private const string Target = "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static readonly string[] Extra =
    {
        ModesTests.C("tg_aim", "Instant", ModesTests.Sp("\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"pump\",\"power\":2,\"toughness\":0,\"duration\":\"untilEndOfTurn\"," + Target + "}]")),
        ModesTests.Cr("tg_big", 2, 9),
    };
    private static GameEngine Table(int count = 6, string token = "tg_big", params (int, string)[] more)
    {
        var all = TokenBench.Build().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", Extra) + "]}").All) { Assert.True(d.Supported, d.Id + d.UnsupportedReason); all[d.Id] = d; }
        foreach (var d in AeEquipmentTests.Load()) all.TryAdd(d.Id, d);
        var eng = BoardOn(new CardDatabase(all.Values), 6, new[] { 4, 4, 4 }, new[] { (0, "tb_wall"), (1, "tb_wall"), (2, "tb_wall") }.Concat(more).ToArray(), new[] { "tg_aim", "tb_rally", "tb_lord" });
        TokenBench.Make(eng, token, count);
        return eng;
    }
    private static List<int> Tokens(GameEngine eng, int player = 0) => eng.State.Battlefield.Where(id => eng.State.Objects[id].IsToken && eng.State.Objects[id].OwnerIndex == player).ToList();
    /// <summary>The groups among these tokens as the test names them: each token's place in the list, groups apart by a bar.</summary>
    private static string Split(GameEngine eng, List<int> t)
    {
        CheckState(eng, "the table"); var x = TokenGroups.Of(eng.State)!;
        return string.Join("|", t.Where(id => eng.State.Objects.ContainsKey(id)).GroupBy(id => x.FirstOf(eng.State.Objects[id]).Id).Select(g => string.Concat(g.Select(id => t.IndexOf(id)))));
    }
    private static void Row(string what, Action<GameEngine, List<int>, Action<string, string>> go, int count = 6, string token = "tg_big", params (int, string)[] more)
        => Checked(2, () =>
        {
            var eng = Table(count, token, more); var t = Tokens(eng);
            go(eng, t, (then, groups) => Assert.Equal(groups, Split(eng, t), $"{what}: {then}")); FuzzTests.ValidateState(eng);
            return 0;
        });
    private static void Fact(GameEngine eng, GameEvent e) => eng.TestFact(e);
    private static void Resolved(GameEngine eng, string node, Func<ContinuousEffectEntry, ContinuousEffectEntry> with, params int[] ids)
        => eng.TestCreateEffect((n, seq) => with(new ContinuousEffectEntry(n, ids[0], "tg_big", node, 0, 0, "group", "untilEndOfTurn", null, false, seq, Origin: "resolution", AffectedIds: ids.ToImmutableArray(), CreatedTurn: eng.State.TurnNumber)));

    [MtgTest]
    public static void Test_Groups_Tapped() => Row("tapped (508.1f, 502.3)", (eng, t, says) =>
    {
        says("all alike", "012345"); Fact(eng, new ObjectTappedEvent(0, t[1], true)); says("one is tapped", "02345|1");
        Fact(eng, new ObjectTappedEvent(0, t[4], true)); says("another too", "0235|14"); Fact(eng, new ObjectTappedEvent(0, t[1], false)); Fact(eng, new ObjectTappedEvent(0, t[4], false)); says("both untap", "012345");
    });
    [MtgTest]
    public static void Test_Groups_Counters() => Row("+1/+1 counters (122.1)", (eng, t, says) =>
    {
        Fact(eng, new CounterChangedEvent(0, t[0], 1)); says("one has a counter", "0|12345"); Fact(eng, new CounterChangedEvent(0, t[3], 1)); says("two have one", "03|1245");
        Fact(eng, new CounterChangedEvent(0, t[3], 2)); says("one has two", "0|1245|3"); Fact(eng, new CounterChangedEvent(0, t[3], 0)); says("removed", "0|12345");
        eng.TestSetCounters(t[5], 1, "charge"); says("a counter with a name", "0|1234|5");
    });
    [MtgTest]
    public static void Test_Groups_Damage() => Row("damage (120.3, 514.2)", (eng, t, says) =>
    {
        Fact(eng, new DamageMarkedEvent(0, t[2], 3)); says("one is damaged", "01345|2"); Fact(eng, new DamageMarkedEvent(0, t[5], 3)); says("two as much", "0134|25");
        NextTurn(eng); says("it wears off", "012345");
    });
    [MtgTest]
    public static void Test_Groups_Attached() => Row("equipped (301.5, 701.3)", (eng, t, says) =>
    {
        int gear = eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == Gear);
        Fact(eng, new AttachedEvent(0, gear, null, new Target(TargetType.Permanent, t[3]), "test", null)); says("one is equipped", "01245|3");
        Fact(eng, new AttachedEvent(0, gear, new Target(TargetType.Permanent, t[3]), new Target(TargetType.Permanent, t[0]), "test", null)); says("another is", "0|12345");
        Fact(eng, new AttachedEvent(0, gear, new Target(TargetType.Permanent, t[0]), null, "test", null)); says("none is", "012345");
        Fact(eng, new AttachedEvent(0, gear, null, new Target(TargetType.Permanent, t[0]), "test", null)); eng.TestMoveObject(gear, Zone.Graveyard); says("the Equipment has left", "012345");
    }, more: (0, Gear));
    private const string Gear = "ae_blade";
    [MtgTest]
    public static void Test_Groups_JustArrived() => Row("made later (302.6)", (eng, t, says) =>
    {
        TokenBench.Make(eng, "tg_big", 2); t.AddRange(Tokens(eng).Except(t).ToList()); says("made in the same turn: alike", "01234567");
        NextTurn(eng); TokenBench.Make(eng, "tg_big", 2); t.AddRange(Tokens(eng).Except(t).ToList()); says("made a turn later", "01234567|89"); NextTurn(eng); says("and it stays so", "01234567|89");
    });
    [MtgTest]
    public static void Test_Groups_Targeted_ThenPumped() => Row("targeted (115.1), and an effect on one (611.2c)", (eng, t, says) =>
    {
        int spell = Put(eng, 0, "tg_aim", Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, spell, t[2]);
        while (eng.Pending is not PriorityActionRequest) TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(t[2], eng.State.Stack[0].Targets[0].Id, "setup: the spell targets it"); says("it is a target", "01345|2");
        while (!eng.State.Stack.IsEmpty) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)));
        says("it has +2/+0", "01345|2"); NextTurn(eng); says("the turn is over", "012345");
    });
    [MtgTest]
    public static void Test_Groups_TeamPump() => Row("an effect on all of them (611.2c)", (eng, t, says) =>
    {
        TokenBench.CastAndResolve(eng, "tb_rally"); says("together", "012345"); Assert.Equal((3, 10), EffectHooks.LayeredPT(eng.State.Objects[t[4]], eng.State, eng.Cards), "+1/+1");
        TokenBench.Make(eng, "tg_big", 2); t.AddRange(Tokens(eng).Except(t).ToList()); says("made after it", "012345|67"); NextTurn(eng); says("it has ended", "01234567");
    });
    [MtgTest]
    public static void Test_Groups_Anthem() => Row("\"creatures you control get +1/+1\" (611.3a)", (eng, t, says) =>
    {
        says("the same for each", "012345"); Assert.Equal((3, 10), EffectHooks.LayeredPT(eng.State.Objects[t[4]], eng.State, eng.Cards), "+1/+1");
        eng.TestMoveObject(eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == "tb_lord"), Zone.Graveyard); says("its source has left", "012345");
    }, more: (0, "tb_lord"));
    [MtgTest]
    public static void Test_Groups_Control() => Row("control of one (613.1b)", (eng, t, says) =>
    {
        Resolved(eng, "setController", e => e with { ControllerPlayer = 1 }, t[1], t[2]); says("another player has two", "0345|1|2"); // the first is the effect's source here, so it is alone
        Assert.Equal(1, EffectHooks.DerivedController(eng.State.Objects[t[2]], eng.State, eng.Cards), "theirs"); NextTurn(eng); says("back again, and new to them (302.6 is the same)", "012345");
    });
    [MtgTest]
    public static void Test_Groups_Copies() => Row("what it copies (707.2)", (eng, t, says) =>
    {
        void Copy(int id, params string[] no) => Fact(eng, new CopiedEvent(0, new CopyEntry(eng.State.NextCopyId, id, "tb_lord", no.Length == 0 ? null : no.ToImmutableArray(), null, 0)));
        Copy(t[1]); says("one is a copy", "02345|1"); Copy(t[4]); says("two of the same", "0235|14"); Copy(t[5], "flying"); says("a copy with an exception", "023|14|5");
    });
    [MtgTest]
    public static void Test_Groups_Attacking() => Row("attacking (508.1b, 511.3)", (eng, t, says) =>
    {
        NextTurn(eng, 3); var ask = To<DeclareAttackersRequest>(eng); says("untapped, all alike", "012345");
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(ask.RequestId, 0, ImmutableArray.Create(new AttackAssignment(t[0], 1), new AttackAssignment(t[1], 1), new AttackAssignment(t[2], 2)))));
        says("two at one player, one at the other", "01|2|345"); Fact(eng, new RemovedFromCombatEvent(0, t[1], "test")); says("removed from combat (506.4)", "0|1|2|345");
        NextTurn(eng); says("combat is over; three attacked", "012|345"); NextTurn(eng, 2); says("untapped again, but the turn they attacked is noted", "012|345");
    });
    [MtgTest]
    public static void Test_Groups_FirstStrikeStep() => Row("struck in the first damage step (510.4)", (eng, t, says) =>
    {
        NextTurn(eng, 3); var ask = To<DeclareAttackersRequest>(eng);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(ask.RequestId, 0, t.Select(id => new AttackAssignment(id, 1)).ToImmutableArray()))); says("all attack one player", "012345");
        Fact(eng, new FirstStrikeStepBeganEvent(0, ImmutableArray.Create(t[2], t[3]))); says("two had first strike then, and don't now", "0145|23"); NextTurn(eng); says("combat is over", "012345");
    });
    [MtgTest]
    public static void Test_Groups_Blocking() => Row("blocking and blocked (509.1)", (eng, t, says) =>
    {
        TokenBench.Make(eng, "tg_big", 4, 1); var theirs = Tokens(eng, 1); NextTurn(eng, 3); var ask = To<DeclareAttackersRequest>(eng);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(ask.RequestId, 0, t.Take(4).Select(id => new AttackAssignment(id, 1)).ToImmutableArray()))); var block = To<DeclareBlockersRequest>(eng);
        var may = block.LegalBlockers.Where(b => theirs.Contains(b.CreatureId)).ToList(); Assert.Equal(4, may.Count, "each of theirs may block");
        Assert.True(may.All(b => b.CanBlockAttackerIds == may[0].CanBlockAttackerIds && b.CanBlockAttackerIds.SequenceEqual(t.Take(4))), "the blockers of a group share one list of attackers");
        Ok(eng.SubmitDecision(new DeclareBlockersResponse(block.RequestId, 1, ImmutableArray.Create(new BlockAssignment(theirs[0], t[1])))));
        says("the blocked one is alone", "023|1|45"); Assert.Equal("0|123", Split(eng, theirs), "and so is the one that blocks"); NextTurn(eng); says("combat is over", "0123|45"); // the damage has worn off, and the turn they attacked is noted
    });
    [MtgTest]
    public static void Test_Groups_Marks() => Row("goaded, exerted, barred, no damage (701.15, 701.43, 508.1c, 510.1a)", (eng, t, says) =>
    {
        Fact(eng, new PermanentGoadedEvent(0, t[0], 1)); says("goaded", "0|12345"); Fact(eng, new PermanentExertedEvent(0, t[1], 0)); says("exerted", "0|1|2345");
        Fact(eng, new AttackBarredEvent(0, t[2], ImmutableArray.Create(1), eng.State.TurnNumber, 1)); says("barred", "0|1|2|345"); Fact(eng, new CombatDamageWithheldEvent(0, t[3], eng.State.TurnNumber)); says("deals none", "0|1|2|3|45");
        Fact(eng, new PermanentGoadedEvent(0, t[5], 1)); says("goaded by the same player", "05|1|2|3|4");
    });
    [MtgTest]
    public static void Test_Groups_Leaving() => Row("leaving (400.7, 111.7)", (eng, t, says) =>
    {
        eng.TestMoveObject(t[0], Zone.Graveyard); says("one died", "12345"); eng.TestMoveObject(t[3], Zone.Exile); says("one is exiled", "1245");
    });
    [MtgTest]
    public static void Test_Groups_OwnEffect() => Row("a constant effect of its own on itself (613.7d)", (eng, t, says) =>
    {
        says("alike", "012345"); Assert.Equal((2, 2), EffectHooks.LayeredPT(eng.State.Objects[t[4]], eng.State, eng.Cards), "+1/+1"); Fact(eng, new ObjectTappedEvent(0, t[2], true)); says("one is tapped", "01345|2");
        Put(eng, 0, "tb_lord"); TokenBench.Make(eng, "tb_self", 2); t.AddRange(Tokens(eng).Except(t).ToList()); says("an effect on all came between them", "01345|2|67"); // 613.7d: another place among the timestamps
        eng.TestMoveObject(t[7], Zone.Graveyard); eng.TestMoveObject(t[0], Zone.Graveyard); says("two have left", "1345|2|6");
    }, token: "tb_self");
    [MtgTest]
    public static void Test_Groups_Lords() => Row("each pumps the others (613.7d)", (eng, t, says) => { says("each is alone", "0|1|2|3"); eng.TestMoveObject(t[1], Zone.Graveyard); says("one has left", "0|2|3"); }, 4, "tb_lord");
    [MtgTest]
    public static void Test_Groups_UsedThisTurn() => Row("a once-each-turn ability used (602.5b)", (eng, t, says) =>
    {
        Fact(eng, new ManaAbilityActivatedEvent(0, 0, t[2], 0, true)); says("used", "01345|2"); NextTurn(eng); says("the next turn", "012345");
    });

    /// <summary>Leaves one thing out of what makes two tokens the same: the row about it fails.</summary>
    [MtgTest]
    public static void Test_Groups_Ablations()
    {
        foreach (var (left, row, says) in new (TokenGroups.Ablation, Action, string)[]
        {
            (TokenGroups.Ablation.Tapped, Test_Groups_Tapped, "one is tapped"), (TokenGroups.Ablation.Damage, Test_Groups_Damage, "one is damaged"), (TokenGroups.Ablation.Copy, Test_Groups_Copies, "one is a copy"),
            (TokenGroups.Ablation.Attacked, Test_Groups_Attacking, "two at one player"), (TokenGroups.Ablation.Target, Test_Groups_Targeted_ThenPumped, "it is a target"), (TokenGroups.Ablation.Affected, Test_Groups_TeamPump, "made after it"),
            (TokenGroups.Ablation.FirstStrikers, Test_Groups_FirstStrikeStep, "two had first strike"), (TokenGroups.Ablation.Own, Test_Groups_OwnEffect, "an effect on all came between"),
        })
        {
            row(); string? said = null; TokenGroups.TestAblation = left;
            try { row(); } catch (Exception e) { said = e.Message; } finally { TokenGroups.TestAblation = TokenGroups.Ablation.None; }
            Assert.True(said != null && (said.Contains(says) || said.Contains("by itself, and what its group says") || said.Contains("the view of seat")), $"{left} left out, expected \"{says}\": {said ?? "nothing failed"}");
        }
    }

    // ------------------------------------------------------------------ random games
    /// <summary>`token-groups from to [tokens=N]`: random games with groups from two tokens on; after every event the carried index, and at every <paramref name="every"/>th question
    /// each member's own answers and every seat's view.</summary>
    internal static int RunGames(ulong from, ulong to, int every = 5)
    {
        int games = 0, groups = 0; long shared = TokenGroups.TestShared;
        for (ulong seed = from; seed < to; seed++, games++)
            try
            {
                Checked(2, () =>
                {
                    int step = 0; FuzzTests.OnStep = (_, e) => { if (step++ % every == 0) groups += CheckState(e, $"event {e.Log.Count}"); };
                    try { FuzzTests.RunOneManaAwareSeed(seed); } finally { FuzzTests.OnStep = null; }
                    return 0;
                });
            }
            catch (Exception e) { Console.WriteLine($"  FAIL seed {seed}: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); return 1; }
        Console.WriteLine($"  {games} games from seed {from}: {groups} groups of two or more compared token by token, {TokenGroups.TestShared - shared} answers taken from another member");
        return groups > 0 ? 0 : 1;
    }
    /// <summary>The same in the suite: games in which one player gets a crowd of one token (the 1,000 games as they are rarely hold two alike).</summary>
    [MtgTest]
    public static void Test_Groups_RandomGames_EachTokensOwnAnswers()
    {
        FuzzTests.TestTokens = 40; try { Assert.Equal(0, RunGames(0, 6, 25), "with a crowd"); } finally { FuzzTests.TestTokens = 0; }
    }

    // ------------------------------------------------------------------ what names a token
    private static IEnumerable<string> NumberMembers()
    {
        var asm = typeof(GameState).Assembly;
        static bool Number(Type t) => (Nullable.GetUnderlyingType(t) ?? t) == typeof(int) || t == typeof(Target) || t.IsGenericType && t.GetGenericArguments().Any(Number);
        foreach (var t in InvariantTests.ReachableTypes(typeof(GameState)).Where(t => t.Assembly == asm && !t.IsEnum).OrderBy(t => t.Name, StringComparer.Ordinal))
            foreach (var p in t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Where(p => p.DeclaringType == t && (Number(p.PropertyType) || t == typeof(AttackerDecl) && p.PropertyType == typeof(bool))).OrderBy(p => p.Name, StringComparer.Ordinal))
                yield return $"{t.Name}.{p.Name}";
    }
    /// <summary>Every member of the state's records that holds an object id, and what it does to the token it names; and the yes/no facts of an attacker, which the walk reads too.</summary>
    internal static readonly Dictionary<string, string> Ids = new(StringComparer.Ordinal)
    {
        ["ActivationUse.ObjectId"] = "alone (602.5b)",
        ["AttachmentInfo.Id"] = "what a departed permanent had on it",
        ["AttackerDecl.AttackerId"] = "its place in combat",
        ["AttackerDecl.PlaneswalkerId"] = "alone: the planeswalker attacked",
        ["AttackerDecl.RemovedFromCombat"] = "its place in combat (506.4)",
        ["AttackerDecl.WasBlocked"] = "its place in combat (509.1h)",
        ["BlockAllRequirement.AttackerId"] = "alone",
        ["BlockAssignment.AttackerId"] = "alone",
        ["BlockAssignment.BlockerId"] = "alone",
        ["BlockerDecl.AttackerId"] = "alone",
        ["BlockerDecl.BlockerId"] = "alone",
        ["OrderedBlockers.AttackerId"] = "alone",
        ["OrderedBlockers.OrderedBlockerIds"] = "alone",
        ["CastChoices.ModeTargets"] = "alone: a target (115.1)",
        ["StackItem.Targets"] = "alone: a target (115.1)",
        ["Target.Id"] = "alone: a target (115.1)",
        ["SneakTarget.PlaneswalkerId"] = "alone: the planeswalker attacked",
        ["CombatState.FirstStepStrikers"] = "its place in combat (510.4)",
        ["CombatState.RemovedFromCombat"] = "its place in combat (506.4)",
        ["ContinuousEffectEntry.AffectedIds"] = "the set of effects that hold it (611.2c)",
        ["ContinuousEffectEntry.SourceObjectId"] = "alone, or its own effects on itself (613.7d)",
        ["CopyEntry.ObjectId"] = "what it copies (707.2)",
        ["ExileLink.SourceObjectId"] = "alone",
        ["ExileLink.ExiledIds"] = "cards in exile",
        ["GameObject.AttachedTo"] = "alone, and its host too",
        ["GameObject.Id"] = "the one thing left out",
        ["GameObject.Prepared"] = "a copy in exile, and compared as it is",
        ["GameObject.ExileMark"] = "a trigger's number, compared as it is",
        ["GameState.Battlefield"] = "every permanent",
        ["GameState.Objects"] = "every object",
        ["GameState.Command"] = "another zone",
        ["GameState.Exile"] = "another zone",
        ["PlayerState.Graveyard"] = "another zone",
        ["PlayerState.Hand"] = "another zone",
        ["PlayerState.Library"] = "another zone",
        ["LastKnownInfo.AttachedTo"] = "what a departed permanent was on",
        ["PlayPermission.ObjectId"] = "a card in another zone",
        ["ReplacementEntry.SourceObjectId"] = "alone",
        ["ReplacementEntry.RedirectTo"] = "alone (614.9)",
        ["ReplacementEntry.SourceObjectFilter"] = "alone (609.7a)",
        ["StackItem.SourceObjectId"] = "nothing: no answer of a group reads a source",
        ["DelayedTrigger.SourceObjectId"] = "nothing: no answer of a group reads a source",
        ["QueuedTrigger.SourceObjectId"] = "nothing: no answer of a group reads a source",
        ["QueuedTrigger.Cause"] = "nothing: read when its owner orders the triggers",
        ["AbilityEffect.TriggerObject"] = "nothing: read when the ability resolves, for that object alone",
        ["ManaPile.SourceId"] = "nothing: which mana this is",
    };
    /// <summary>The other members that hold numbers: amounts, players, turns, places in lists, and the numbers of effects, triggers and stack items.</summary>
    private const string NotIds = "AbilityEffect: EventAmount EventPlayer GrantIndex Power Sides StackItem TargetPlayers TargetsRequired Toughness Value; ActivationUse: AbilityIndex; AttackBar: Combat Players TurnNumber; " 
        + "AttackTax: UntilTurnOf; AttackerDecl: DefenderPlayerIndex; BlockAllRequirement: Player; CastChoices: GiftTo Modes X; CombatState: AttackingPlayer BlockersDeclaredBy; " 
        + "CommanderCount: Casts Key; CommanderDamageTaken: Amount Key; ComputedAmount: Plus Times; " 
        + "ContinuousEffectEntry: ChosenBy ControllerPlayer CreatedTurn GrantIndex Id Layer Power RuleBy Timestamp Toughness; CopyEntry: Id Timestamp; " 
        + "DelayedTrigger: Controller EffectValue FireTurnNumber StepOf TriggerId; DiceRow: Max Min; EffectCondition: LeftN RightN; ExileLink: Controller LinkId Lookers; " 
        + "GameObject: AttachTimestamp AttackedTurn ClassLevel CommanderKey ControllerIndex Damage EnteredTurnNumber ExertedBy GoadedBy HoneCounters NoCombatDamageTurn OwnerIndex PlusOneCounters TransformCount; " 
        + "GameState: ActivePlayer AliveCount AliveIndices CombatPhasesThisTurn ExtraCombats ExtraTurns Losers Monarch NextContinuousId NextCopyId NextObjectId NextReplacementId NextStackId NextTriggerId PassCount PriorityPlayer TurnNumber Winner; " 
        + "LastKnownInfo: ControllerIndex Damage OwnerIndex PlusOneCounters Power Toughness; LookTake: Least; ManaPile: AbilityIndex Count; ManaPool: Black Blue Colorless Green Red Total White; " 
        + "MulliganState: Order Position; NamedCounter: Count; PlayPermission: GrantedTurn Player; " 
        + "PlayerState: EquipsThisTurn ExtraLandsThisTurn Index LandsPlayedThisTurn Life MulligansTaken PoisonCounters SpellsCastThisTurn; " 
        + "QueuedTrigger: Chapter Controller EffectValue OncePerTurn TriggerId TriggeringEventSeq; ReplacementEntry: ConsumedDealing ControllerIndex DefIndex Id InsteadAmount ShieldRemaining Timestamp; " 
        + "SearchSlot: Count; SearchSpec: Max Min; SneakTarget: Player; StackItem: AbilityIndex Chapter ControllerIndex EffectValue GrantedIndex SourceTransformStamp StackId; StatTest: Value; " 
        + "TriggerRef: Index; TurnMark: Player Seq TurnNumber; ";
    /// <summary>A number added to the state's records later fails here until somebody says whether it names an object, and if it does, what that does to a group
    /// (TokenGroups.NamedIn, KeyOf).</summary>
    [MtgTest]
    public static void Test_Groups_EveryIdInTheState_IsAccountedFor()
    {
        var not = NotIds.Split("; ", StringSplitOptions.RemoveEmptyEntries).SelectMany(t => t[(t.IndexOf(':') + 2)..].Split(' ').Select(m => t[..t.IndexOf(':')] + "." + m)).ToList();
        var have = NumberMembers().ToList();
        Assert.Equal("", string.Join(", ", have.Except(Ids.Keys).Except(not)), "members nobody has looked at"); Assert.Equal("", string.Join(", ", Ids.Keys.Concat(not).Except(have)), "members that are gone");
        Assert.True(have.Contains("StackItem.Targets") && have.Contains("GameObject.AttachedTo"), "not vacuous: the walk reaches the stack and the permanents");
    }

    // ------------------------------------------------------------------ the work, not the seconds
    /// <summary>One pass, with a view, in a crowd: as many layer answers for 3,000 tokens as for 1,000, and no more permanents looked at than the crowd has grown by. Before groups
    /// each answer looked at the whole board.</summary>
    [MtgTest]
    public static void Test_Groups_APass_WorksOutEachAnswerOnce()
    {
        (long Answers, long Looked) Pass(int count)
        {
            var eng = Table(count); PassTo(eng, 0); long a = EffectHooks.TestLayerAnswers, l = TokenGroups.TestLooked;
            Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.Pass))); eng.ViewFor(1);
            return (EffectHooks.TestLayerAnswers - a, TokenGroups.TestLooked - l);
        }
        var (few, many) = (Pass(1000), Pass(3000));
        Assert.Equal(few.Answers, many.Answers, "power and toughness worked out"); Assert.True(few.Answers is > 0 and < 100, $"each once: {few.Answers}"); Assert.True(many.Looked <= 3 * few.Looked, $"permanents looked at: {few.Looked}, {many.Looked}");
        AsBefore(() => { var (f, m) = (Pass(100), Pass(300)); Assert.True(f.Answers >= 100 && m.Looked > 6 * f.Looked, $"not vacuous: without groups {f}, {m}"); });
    }
    /// <summary>A preview of 10,000 attackers ends: its limit of events grows with the board (its limit of decisions stays).</summary>
    [MtgTest]
    public static void Test_Groups_Preview_TenThousandAttackers_Finishes()
    {
        var eng = Table(10000); eng.TestSetLife(1, 1000000); NextTurn(eng, 3); var ask = To<DeclareAttackersRequest>(eng);
        var p = eng.PreviewCombatFor(0, new CombatProposal(0, Tokens(eng).Select(id => new AttackAssignment(id, 1)).ToImmutableArray(), ImmutableArray<BlockAssignment>.Empty, ImmutableArray<BlockerOrderProposal>.Empty));
        Assert.True(p.Legal && p.Complete, $"{p.Rejection} {string.Join(" ", p.Flags.Select(f => f.What))}"); Assert.Equal(ask.RequestId, eng.Pending!.RequestId, "the game waits as it did");
    }

    // ------------------------------------------------------------------ helpers
    private static T To<T>(GameEngine eng) where T : DecisionRequest
    {
        for (int i = 0; i < 400 && eng.Pending is not T; i++) Step(eng);
        return (T)eng.Pending!;
    }
    private static void Step(GameEngine eng)
    {
        var q = eng.Pending!;
        if (q is PriorityActionRequest) Ok(eng.SubmitDecision(new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass)));
        else if (q is DeclareAttackersRequest) Ok(eng.SubmitDecision(new DeclareAttackersResponse(q.RequestId, q.PlayerIndex, ImmutableArray<AttackAssignment>.Empty)));
        else if (q is DeclareBlockersRequest) Ok(eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, q.PlayerIndex, ImmutableArray<BlockAssignment>.Empty)));
        else TestHelpers.AutoHandleNonPriority(eng);
    }
    private static void NextTurn(GameEngine eng, int turns = 1)
    {
        int to = eng.State.TurnNumber + turns;
        for (int i = 0; i < 2000 && eng.State.TurnNumber < to; i++) Step(eng);
        while (eng.Pending is not PriorityActionRequest) Step(eng);
    }
}
