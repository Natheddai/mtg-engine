using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.41 (PlayerApi 1.5.0, D67, I24; walkthroughs 2026-12-05 §3/§6 and 2026-12-17 delta): the combat preview. Every game
/// test ends with ValidateState and replay-from-log equality (CostModifierTests.Finish), and every preview is checked to leave the
/// real engine's state, log, sequence, pending request and random stream as they were (I24).</summary>
public static class PreviewTests
{
    // ---------------------------------------------------------------- cards and setup
    private static string OnAttack(string effect)
        => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[" + effect + "]}";
    internal static readonly string Seeker = B1ProtectionTests.CreatureCard("pv_seeker", 2, 2,
        OnAttack("{\"node\":\"search\",\"filter\":{\"of\":\"card\"},\"destination\":\"hand\",\"shuffle\":\"after\"}"));
    internal static readonly string Scholar = B1ProtectionTests.CreatureCard("pv_scholar", 2, 2,
        OnAttack("{\"node\":\"draw\",\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}"));

    internal static readonly string Scout = B1ProtectionTests.CreatureCard("pv_scout", 2, 2,
        OnAttack("{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"types\":[\"Creature\"]},\"destination\":\"battlefield\",\"shuffle\":\"after\"}"));

    private static CardDatabase? _db;
    /// <summary>The scenario set (Plateau, the fetch, trigger-target cards), the E2 replacement cards, the four decks' compiled cards
    /// (Konda, Devoted Retainer) and the two attack-trigger cards above.</summary>
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3TriggerTargetTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in PerchanceTriggerTests.E2Db().All) merged.TryAdd(d.Id, d);
        foreach (var d in DeckGameTests.Db().All) merged.TryAdd(d.Id, d);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(Seeker, Scholar, Scout)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    private static GameEngine Setup(ulong seed, string[] mine, string[] theirs, int players = 2)
    {
        var boards = new List<(int, string[])> { (0, mine), (1, theirs) };
        return CostModifierTests.SetupWith(Db(), "plateau", players, seed, boards.ToArray(), Array.Empty<(int, string)>());
    }
    private static int One(GameEngine eng, string def, int p, int skip = 0)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == def && eng.State.Objects[x].ControllerIndex == p).OrderBy(x => x).Skip(skip).First();
    internal static CombatProposal Attack(int seat, (int Id, int Def)[] attacks, (int Blocker, int Attacker)[]? blocks = null)
        => new(seat, attacks.Select(a => new AttackAssignment(a.Id, a.Def)).ToImmutableArray(),
            (blocks ?? Array.Empty<(int, int)>()).Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray(), ImmutableArray<BlockerOrderProposal>.Empty);

    // ---------------------------------------------------------------- I24: the real engine is only read
    private sealed record Snap(GameState State, int LogCount, string LogJson, DecisionRequest? Pending, ulong Rng);
    private static Snap Take(GameEngine eng)
        => new(eng.State, eng.Log.Count, GameSerialization.LogToJson(eng.Log.ToList()), eng.Pending, eng.State.Rng.S);
    private static void Untouched(GameEngine eng, Snap s, string what)
    {
        Assert.True(ReferenceEquals(eng.State, s.State) && GameSerialization.StatesEqual(eng.State, s.State), what + ": the state is the same (I24)");
        Assert.Equal(s.LogCount, eng.Log.Count, what + ": the log has the same length (I24)");
        Assert.Equal(s.LogJson, GameSerialization.LogToJson(eng.Log.ToList()), what + ": the log is the same (I24)");
        Assert.True(ReferenceEquals(eng.Pending, s.Pending), what + ": the pending request is the same (I24)");
        Assert.Equal(s.Rng, eng.State.Rng.S, what + ": the random stream is the same (I24)");
    }
    /// <summary>Preview as <paramref name="seat"/>, asserting the real engine is untouched.</summary>
    internal static CombatPreview Preview(GameEngine eng, int seat, CombatProposal p)
    {
        var s = Take(eng);
        var r = eng.PreviewCombatFor(seat, p);
        Untouched(eng, s, "PreviewCombat");
        return r;
    }
    private static BlocksPreview PreviewBlocks(GameEngine eng, int seat, int attacking, ImmutableArray<AttackAssignment> attacks)
    {
        var s = Take(eng);
        var r = eng.PreviewBlocksFor(seat, attacking, attacks);
        Untouched(eng, s, "PreviewBlocks");
        return r;
    }

    // ---------------------------------------------------------------- the real game played with the preview's defaults
    /// <summary>Plays the proposal on <paramref name="eng"/> (a real engine or a fork) with the defaults the preview names: every
    /// priority a pass, other seats attack and block with nothing, the first option, the listed order, yes. Independent code from
    /// the engine's driver. Stops where the preview stops: once the attacking seat's combat is over.</summary>
    internal static int PlayLikePreview(GameEngine eng, CombatProposal p, bool lastListed = false)
    {
        int mark = eng.Log.Count, turn = -1;
        bool attacked = eng.Pending is not DeclareAttackersRequest && eng.State.ActivePlayer == p.AttackingSeat && eng.State.Combat?.AttackingPlayer == p.AttackingSeat
            && eng.State.Step is TurnStep.DeclareAttackers or TurnStep.DeclareBlockers or TurnStep.FirstStrikeDamage or TurnStep.CombatDamage;
        if (attacked) turn = eng.State.TurnNumber;
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            for (int n = 0; n < 3000; n++)
            {
                if (eng.State.IsGameOver) break;
                if (attacked && (eng.State.TurnNumber != turn || eng.State.Combat == null
                    || eng.State.Step is not (TurnStep.DeclareAttackers or TurnStep.DeclareBlockers or TurnStep.FirstStrikeDamage or TurnStep.CombatDamage))) break;
                var q = eng.Pending ?? throw new Exception("nothing pending");
                ImmutableArray<int> Ord(ImmutableArray<int> x) => lastListed ? x.Reverse().ToImmutableArray() : x;
                DecisionResponse r = q switch
                {
                    PriorityActionRequest pr => new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass),
                    DeclareAttackersRequest d when d.PlayerIndex == p.AttackingSeat && !attacked => new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, p.Attacks),
                    DeclareAttackersRequest d => new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, ImmutableArray<AttackAssignment>.Empty),
                    DeclareBlockersRequest d => new DeclareBlockersResponse(d.RequestId, d.PlayerIndex, attacked
                        ? p.Blocks.Where(b => eng.State.Objects[b.BlockerId].ControllerIndex == d.PlayerIndex).ToImmutableArray() : ImmutableArray<BlockAssignment>.Empty),
                    OrderBlockersRequest o => new OrderBlockersResponse(o.RequestId, o.PlayerIndex, p.Orders.FirstOrDefault(x => x.AttackerId == o.AttackerId)?.OrderedBlockerIds
                        ?? Ord(p.Blocks.Where(b => b.AttackerId == o.AttackerId && o.BlockerIds.Contains(b.BlockerId)).Select(b => b.BlockerId).Concat(o.BlockerIds).Distinct().ToImmutableArray())),
                    TriggerOrderRequest t => new TriggerOrderResponse(t.RequestId, t.PlayerIndex, Ord(t.TriggerIds)),
                    ReplacementOrderRequest ro => new ReplacementOrderResponse(ro.RequestId, ro.PlayerIndex, Ord(ro.CandidateReplacementIds)),
                    AbilityTargetsRequest a => new AbilityTargetsResponse(a.RequestId, a.PlayerIndex, ImmutableArray.Create(new Target(a.Options[0].Type, a.Options[0].Id))),
                    OptionalEffectRequest o => new OptionalEffectResponse(o.RequestId, o.PlayerIndex, true),
                    ManaSourcesRequest { SourceStackId: not null } ms => new ManaSourcesResponse(ms.RequestId, ms.PlayerIndex, ms.Suggested), // E8b (118.12)
                    AbilityManaPaymentRequest { SourceStackId: not null } am => new AbilityManaPaymentResponse(am.RequestId, am.PlayerIndex, 0),
                    CommanderZoneChoiceRequest c => new CommanderZoneChoiceResponse(c.RequestId, c.PlayerIndex, true),
                    DiscardRequest dr => new DiscardResponse(dr.RequestId, dr.PlayerIndex, dr.HandCardIds.Take(dr.CountToDiscard).ToImmutableArray()),
                    ProliferateRequest pl => new ProliferateResponse(pl.RequestId, pl.PlayerIndex, pl.Permanents, pl.Players), // E9b
                    LibraryLookRequest ll => new LibraryLookResponse(ll.RequestId, ll.PlayerIndex, ll.Eligible.Take(1).ToImmutableArray(), ImmutableArray<int>.Empty), // E8b
                    ChooseWordRequest cw => new ChooseWordResponse(cw.RequestId, cw.PlayerIndex, cw.Options[0]), // E8b
                    ChooseObjectsRequest co => new ChooseObjectsResponse(co.RequestId, co.PlayerIndex, co.Options.Take(co.Count).ToImmutableArray()),
                    ScryRequest sq => new ScryResponse(sq.RequestId, sq.PlayerIndex, sq.Cards, ImmutableArray<int>.Empty), // 0.3.50
                    EntryChoiceRequest e => new EntryChoiceResponse(e.RequestId, e.PlayerIndex, e.Options.IsEmpty ? "none" : e.Options[0]),
                    _ => throw new Exception("PlayLikePreview: unexpected " + q.GetType().Name),
                };
                LeaveForced.Ok(eng.SubmitDecision(r));
                if (q is DeclareAttackersRequest da && da.PlayerIndex == p.AttackingSeat && !attacked) { attacked = true; turn = eng.State.TurnNumber; }
            }
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        return mark;
    }

    /// <summary>The preview's outcome equals the game's from <paramref name="mark"/>: who left the battlefield and where, each
    /// creature's damage dealt and taken, each player's life, commander damage and loss.</summary>
    internal static void SameAsTheGame(CombatPreview pv, GameEngine eng, int mark, string what)
    {
        Assert.True(pv.Legal && pv.Complete, $"{what}: the preview is legal and complete ({pv.Rejection})");
        var log = eng.Log.Skip(mark).ToList();
        foreach (var c in pv.Creatures)
        {
            var left = log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == c.ObjectId && m.FromZone == Zone.Battlefield);
            Assert.Equal(left?.NewObject.Zone.ToString(), c.LeftBattlefieldTo, $"{what}: #{c.ObjectId} {c.DefinitionId} left the battlefield to");
            int dealt = log.OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == c.ObjectId).Sum(d => d.Amount);
            int taken = log.OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == c.ObjectId).Sum(d => d.Amount);
            Assert.Equal(dealt, c.Dealt.Sum(d => d.Amount), $"{what}: damage #{c.ObjectId} {c.DefinitionId} deals");
            Assert.Equal(taken, c.Taken.Sum(d => d.Amount), $"{what}: damage #{c.ObjectId} {c.DefinitionId} is dealt");
        }
        foreach (var pl in pv.Players)
        {
            var ps = eng.State.Players[pl.Seat];
            Assert.Equal(ps.Life, pl.LifeAfter, $"{what}: seat {pl.Seat} life");
            Assert.Equal(ps.PoisonCounters, pl.PoisonAfter, $"{what}: seat {pl.Seat} poison");
            Assert.Equal(log.OfType<PlayerLostEvent>().Any(l => l.PlayerIndex == pl.Seat), pl.WouldLose || pl.LostBeforeCombat, $"{what}: seat {pl.Seat} loses");
            var cd = (ps.CommanderDamage ?? ImmutableList<CommanderDamageTaken>.Empty).OrderBy(c => c.Key).Select(c => (c.Key, c.Amount)).ToList();
            Assert.True(cd.SequenceEqual(pl.CommanderDamageAfter.Select(c => (c.CommanderKey, c.Amount))), $"{what}: seat {pl.Seat} commander damage");
        }
    }

    private static CreatureOutcome Of(CombatPreview pv, int id) => pv.Creatures.Single(c => c.ObjectId == id);

    // ---------------------------------------------------------------- bushido: Konda and Devoted Retainer
    private static (CombatPreview Pv, GameEngine Eng, int Mark, int Konda, int Beast) Konda(ulong seed)
    {
        var eng = Setup(seed, new[] { "konda_lord_of_eiganjo" }, new[] { "trample_beast" });
        int konda = One(eng, "konda_lord_of_eiganjo", 0), beast = One(eng, "trample_beast", 1);
        eng.TestSetCounters(beast, 2); // a 6/6
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (konda, 1) }, new[] { (beast, konda) });
        var pv = Preview(eng, 0, p);
        int mark = PlayLikePreview(eng, p);
        return (pv, eng, mark, konda, beast);
    }

    [MtgTest]
    public static void Test_PS15_Preview_Konda()
    {
        var (pv, eng, mark, konda, beast) = Konda(15001);
        var k = Of(pv, konda);
        Assert.Equal(8, k.PowerWhenDamageBegins, "bushido 5 resolved before damage: Konda is 8/8 (702.45a)");
        Assert.Equal(8, k.ToughnessWhenDamageBegins, "toughness 8");
        Assert.Equal(8, k.Dealt.Sum(d => d.Amount), "Konda deals 8");
        Assert.True(Of(pv, beast).Dies && !k.Dies, "the 6/6 dies, indestructible Konda survives");
        Assert.True(k.Dealt.All(d => d.Step == 2), "regular combat damage step");
        SameAsTheGame(pv, eng, mark, "Konda");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation DropEveryTrigger: the bushido trigger is not resolved in the sandbox, so Konda is 3/3 and the test fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_NoBushido_KondaFails()
    {
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.DropEveryTrigger;
        try
        {
            var (pv, eng, _, konda, beast) = Konda(15001);
            Assert.Equal(3, Of(pv, konda).PowerWhenDamageBegins, "ablation: Konda stays 3/3");
            Assert.False(Of(pv, beast).Dies, "ablation: the 6/6 survives, unlike the game");
            CostModifierTests.Finish(eng);
        }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
    }

    [MtgTest]
    public static void Test_PS15_Preview_DevotedRetainer()
    {
        var eng = Setup(15002, new[] { "grizzly" }, new[] { "devoted_retainer" });
        int bear = One(eng, "grizzly", 0), ret = One(eng, "devoted_retainer", 1);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (bear, 1) }, new[] { (ret, bear) });
        var pv = Preview(eng, 0, p);
        Assert.Equal(2, Of(pv, ret).PowerWhenDamageBegins, "bushido 1: the Retainer is 2/2 as damage begins");
        Assert.True(Of(pv, ret).Dies && Of(pv, bear).Dies, "both 2/2s die");
        SameAsTheGame(pv, eng, PlayLikePreview(eng, p), "Retainer");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- first strike, removed from combat, SBA after each step
    private static (CombatPreview Pv, GameEngine Eng, int Mark, int Blade, int Bear, int Other) FirstStrike(ulong seed)
    {
        var eng = Setup(seed, new[] { "first_blade", "grizzly" }, new[] { "grizzly" });
        int blade = One(eng, "first_blade", 0), mine = One(eng, "grizzly", 0), theirs = One(eng, "grizzly", 1);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (blade, 1), (mine, 1) }, new[] { (theirs, blade) });
        var pv = Preview(eng, 0, p);
        return (pv, eng, PlayLikePreview(eng, p), blade, theirs, mine);
    }

    [MtgTest]
    public static void Test_PS15_Preview_FirstStrike_RemovedFromCombat_And_Sba()
    {
        var (pv, eng, mark, blade, theirs, mine) = FirstStrike(15003);
        Assert.True(Of(pv, theirs).Dies && Of(pv, theirs).RemovedFromCombat, "the blocking 2/2 dies after the first-strike step (704.5g) and leaves combat (506.4)");
        Assert.True(Of(pv, theirs).Dealt.IsEmpty, "it deals no damage (510.4)");
        Assert.True(Of(pv, blade).Dealt.All(d => d.Step == 1) && !Of(pv, blade).Dies, "the first striker deals its damage in step 1 and survives");
        Assert.True(Of(pv, mine).Dealt.Single().Step == 2, "the unblocked 2/2 deals its damage in the regular step");
        Assert.True(pv.Players[1].CombatDamageTaken == 2 && pv.Players[1].LifeAfter == pv.Players[1].LifeBefore - 2, "the defender takes 2");
        SameAsTheGame(pv, eng, mark, "first strike");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation SkipFirstStrikeStep (ShouldSkipFirstStrike forced in the sandbox): both 2/2s trade; the test fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_FirstStrikeSkipped_Fails()
    {
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.SkipFirstStrikeStep;
        try
        {
            var (pv, eng, _, blade, _, _) = FirstStrike(15003);
            Assert.True(Of(pv, blade).Dies, "ablation: the first striker dies, unlike the game");
            CostModifierTests.Finish(eng);
        }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
    }

    [MtgTest]
    public static void Test_PS15_Preview_DoubleStrikeTrampleDeathtouchLifelink()
    {
        var eng = Setup(15004, new[] { "twin_axe", "trample_beast", "soul_warden" }, new[] { "grizzly", "venom_snake", "grizzly" });
        int axe = One(eng, "twin_axe", 0), tr = One(eng, "trample_beast", 0), sw = One(eng, "soul_warden", 0);
        int g1 = One(eng, "grizzly", 1), g2 = One(eng, "grizzly", 1, 1), snake = One(eng, "venom_snake", 1);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (axe, 1), (tr, 1), (sw, 1) }, new[] { (g1, tr), (snake, sw) });
        var pv = Preview(eng, 0, p);
        var a = Of(pv, axe);
        Assert.True(a.Dealt.Count(d => d.Step == 1 && d.Recipient.Type == TargetType.Player) == 1 && a.Dealt.Count(d => d.Step == 2) == 1,
            "unblocked double strike deals to the player in both steps (702.4b)");
        _ = g2;
        Assert.True(Of(pv, tr).Dealt.Any(d => d.Recipient.Type == TargetType.Player && d.Amount == 2), "trample: 2 lethal to the 2/2, 2 to the player (702.19b)");
        Assert.True(Of(pv, sw).Dies && Of(pv, snake).Dies, "deathtouch kills the 2/2 lifelinker; the 1/1 snake dies too (702.2b)");
        Assert.True(pv.Players[0].LifeGained >= 2, "lifelink: its controller gains what it dealt (702.15b)");
        SameAsTheGame(pv, eng, PlayLikePreview(eng, p), "keywords");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- commander damage (704.6c)
    private static (CombatPreview Pv, GameEngine Eng, int Konda) CommanderAt18(ulong seed)
    {
        var deck = TestHelpers.Deck(("plateau", 24), ("grizzly", 16));
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Decklists = new() { deck, deck.ToList() }, Seed = seed, Cards = Db(), StartingLife = 40,
            CommandZone = new() { new() { "konda_lord_of_eiganjo" }, new() },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        int cz = eng.State.Objects.Values.Single(o => o.CommanderKey != null && o.Zone == Zone.Command).Id;
        eng.TestMoveObject(cz, Zone.Battlefield);
        int konda = One(eng, "konda_lord_of_eiganjo", 0);
        eng.TestSetCounters(konda, 15); // 18/18
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(konda, 1)))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(18, eng.State.Players[1].CommanderDamage!.Single().Amount, "setup: 18 commander damage");
        TestHelpers.GoToMainFor(eng, 0, eng.State.TurnNumber + 1);
        eng.TestSetCounters(konda, 0); // 3/3
        TestHelpers.PassToDeclare(eng, 0);
        return (Preview(eng, 0, Attack(0, new[] { (konda, 1) })), eng, konda);
    }

    [MtgTest]
    public static void Test_PS15_Preview_CommanderDamage()
    {
        var (pv, eng, konda) = CommanderAt18(15005);
        var d = pv.Players[1];
        Assert.Equal(21, d.CommanderDamageAfter.Single().Amount, "18 + 3 = 21 from one commander");
        Assert.Equal("konda_lord_of_eiganjo", d.CommanderDamageAfter.Single().DefinitionId, "named by its card");
        Assert.True(d.WouldLose && d.LifeAfter > 0, "the defender would lose to commander damage with life left (704.6c)");
        SameAsTheGame(pv, eng, PlayLikePreview(eng, Attack(0, new[] { (konda, 1) })), "commander damage");
        Assert.True(eng.State.Players[1].HasLost, "the game agrees");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation CommanderDamageBeforeStep: the preview reads commander damage as the attacks began (18); the test fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_CommanderDamageBeforeStep_Fails()
    {
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.CommanderDamageBeforeStep;
        try
        {
            var (pv, eng, _) = CommanderAt18(15005);
            Assert.Equal(18, pv.Players[1].CommanderDamageAfter.Single().Amount, "ablation: 18, not 21");
            CostModifierTests.Finish(eng);
        }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
    }

    // ---------------------------------------------------------------- 616.1: the default order, both orders
    private const string DmgDraw = "e2_dmg_draw", DmgGain = "e2_dmg_gain";
    /// <summary>Bob has two "instead" replacements for damage dealt to him (draw two; gain 3 life). The preview takes the first
    /// listed (616.1, named in Choices). Played in the game: first listed = the preview; last listed = the other result.</summary>
    private static (CombatPreview Pv, int LifeFirst, int LifeLast, int Before, bool DrawFirst) Replacements()
    {
        GameEngine Fresh(out int bear)
        {
            var e = Setup(15006, new[] { "grizzly" }, new[] { DmgDraw, DmgGain });
            bear = One(e, "grizzly", 0);
            TestHelpers.PassToDeclare(e, 0);
            return e;
        }
        var eng = Fresh(out int bear);
        var p = Attack(0, new[] { (bear, 1) });
        var pv = Preview(eng, 0, p);
        int before = eng.State.Players[1].Life;
        PlayLikePreview(eng, p);
        int lifeFirst = eng.State.Players[1].Life;
        CostModifierTests.Finish(eng);
        var e2 = Fresh(out int bear2);
        PlayLikePreview(e2, Attack(0, new[] { (bear2, 1) }), lastListed: true);
        int lifeLast = e2.State.Players[1].Life;
        CostModifierTests.Finish(e2);
        bool drawFirst = lifeFirst == before;
        return (pv, lifeFirst, lifeLast, before, drawFirst);
    }

    [MtgTest]
    public static void Test_PS15_Preview_616_1_Default_BothOrders()
    {
        var (pv, first, last, before, drawFirst) = Replacements();
        Assert.True(first != last, $"616.1 both orders: the two orders give different results ({first} vs {last})");
        Assert.True(first == before || first == before + 3, "the first-listed order: draw two (life unchanged) or gain 3");
        Assert.Equal(first, pv.Players[1].LifeAfter, "the preview equals the game answered first-listed");
        Assert.True(pv.Choices.Any(c => c.Rule == "616.1" && c.Seat == 1), "the default is named with rule 616.1");
        if (drawFirst) Assert.True(pv.Flags.Any(f => f.Kind == "HiddenZoneTouched"), "drawing placeholders is flagged");
    }

    /// <summary>Ablation LastListedDefault: the preview takes the last listed and equals the other order; the test fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_LastListed616_Fails()
    {
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.LastListedDefault;
        try
        {
            var (pv, first, last, _, _) = Replacements();
            Assert.Equal(last, pv.Players[1].LifeAfter, "ablation: the preview gives the last-listed result");
            Assert.True(pv.Players[1].LifeAfter != first, "ablation: not the first-listed result");
        }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
    }

    // ---------------------------------------------------------------- another seat's combat, next turn
    [MtgTest]
    public static void Test_PS15_Preview_AnySeat_NextTurn()
    {
        var eng = Setup(15007, new[] { "grizzly" }, new[] { "trample_beast" });
        int bear = One(eng, "grizzly", 0), beast = One(eng, "trample_beast", 1);
        Assert.True(eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0 && eng.State.ActivePlayer == 0, "setup: seat 0's main phase");
        var p = Attack(1, new[] { (beast, 0) }, new[] { (bear, beast) });
        var pv = Preview(eng, 0, p);
        Assert.Equal(1, pv.TurnsAdvanced, "the run passes to seat 1's turn");
        Assert.True(pv.Flags.Any(f => f.Kind == "TurnsAdvanced") && pv.Flags.Any(f => f.Kind == "NoOtherActions"), "flags name the passed turn and the passes");
        Assert.True(pv.Flags.Any(f => f.Kind == "HiddenZoneTouched"), "seat 1's draw is a placeholder, flagged");
        Assert.True(pv.Choices.Any(c => c.Seat == 0 && c.Rule == "508.1"), "seat 0 declares no attackers on its own turn, named");
        Assert.True(Of(pv, bear).Dies && !Of(pv, beast).Dies && Of(pv, bear).Controller == 0, "the 2/2 chump-blocks the 4/4");
        var asked1 = eng.PreviewCombatFor(1, p);
        Assert.True(asked1.Legal && Of(asked1, bear).Dies, "seat 1 may ask the same question");
        SameAsTheGame(pv, eng, PlayLikePreview(eng, p), "next turn");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- an attack trigger with a target (603.3d default)
    [MtgTest]
    public static void Test_PS15_Preview_AttackTriggerWithTarget()
    {
        var eng = Setup(15008, new[] { "b3_slinger" }, new[] { "grizzly", "venom_snake" });
        int sl = One(eng, "b3_slinger", 0), snake = One(eng, "venom_snake", 1);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (sl, 1) });
        var pv = Preview(eng, 0, p);
        Assert.True(pv.Choices.Any(c => c.Rule == "603.3d" && c.Seat == 0), "the trigger's target is the first option listed, named (603.3d)");
        Assert.True(pv.Creatures.Any(c => c.Taken.Any(d => d.Step == 0 && d.SourceId == sl)), "the trigger's damage is outside the damage steps (Step 0)");
        SameAsTheGame(pv, eng, PlayLikePreview(eng, p), "attack trigger");
        _ = snake;
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- hidden information: left out, and what happens without that
    [MtgTest]
    public static void Test_PS15_Preview_HiddenTriggerLeftOut()
    {
        var eng = Setup(15009, new[] { "pv_scholar", "pv_seeker" }, new[] { "grizzly" });
        int sch = One(eng, "pv_scholar", 0), see = One(eng, "pv_seeker", 0);
        TestHelpers.PassToDeclare(eng, 0);
        var pv = Preview(eng, 0, Attack(0, new[] { (sch, 1), (see, 1) }));
        Assert.True(pv.Legal && pv.Complete, "the run finishes");
        Assert.Equal(2, pv.Flags.Count(f => f.Kind == "LeftOutHidden"), "the draw and the search triggers are left out, each named");
        CostModifierTests.Finish(eng);
    }

    /// <summary>delta Q3: a never-reached request met in a run ends it with Complete=false and flag Unexpected naming the request,
    /// never an exception (I15). Forced with ablation NoDrop: the search trigger is put on the stack and resolves, asking a
    /// SearchLibraryRequest.</summary>
    [MtgTest]
    public static void Test_PS15_Preview_UnexpectedRequest_StopsHonestly()
    {
        var eng = Setup(15009, new[] { "pv_scholar", "pv_seeker" }, new[] { "grizzly" });
        int see = One(eng, "pv_seeker", 0);
        TestHelpers.PassToDeclare(eng, 0);
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.NoDrop;
        CombatPreview pv;
        try { pv = Preview(eng, 0, Attack(0, new[] { (see, 1) })); }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
        Assert.True(pv.Legal && !pv.Complete, "the run stops, not finished");
        Assert.True(pv.Flags.Any(f => f.Kind == "Unexpected" && f.What.Contains("SearchLibrary")), "the flag names the request kind: " + string.Join("; ", pv.Flags.Select(f => f.What)));
        Assert.False(GameEngine.SandboxAnswers[typeof(SearchLibraryRequest)], "a search is a never-reached request");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_PS15_SandboxAnswers_EveryRequestClassified()
    {
        var kinds = typeof(DecisionRequest).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(DecisionRequest)) && !t.IsAbstract).ToHashSet();
        var missing = kinds.Where(t => !GameEngine.SandboxAnswers.ContainsKey(t)).Select(t => t.Name).ToList();
        Assert.True(missing.Count == 0, "every DecisionRequest subtype is classified for the sandbox; missing: " + string.Join(", ", missing));
        Assert.True(GameEngine.SandboxAnswers.Keys.All(kinds.Contains), "no stale entry");
    }

    [MtgTest]
    public static void Test_PS15_ReadsHiddenOrRandom_EveryEffectClassified()
    {
        foreach (CardEffect e in Enum.GetValues<CardEffect>()) DslVocabulary.ReadsHiddenOrRandom(e, null); // throws on an unclassified member
        Assert.True(DslVocabulary.ReadsHiddenOrRandom(CardEffect.DrawCards, null) && DslVocabulary.ReadsHiddenOrRandom(CardEffect.Search, null)
            && DslVocabulary.ReadsHiddenOrRandom(CardEffect.RollDice, null), "draw, search and dice read hidden cards or randomness");
        Assert.True(DslVocabulary.ReadsHiddenOrRandom(CardEffect.DestroyTargetCreature, "random"), "the random word does (D73)");
        Assert.False(DslVocabulary.ReadsHiddenOrRandom(CardEffect.Transform, null) || DslVocabulary.ReadsHiddenOrRandom(CardEffect.TapTarget, null)
            || DslVocabulary.ReadsHiddenOrRandom(CardEffect.AttachSourceTo, null), "the three newest effects don't");
    }

    // ---------------------------------------------------------------- rejections (I15)
    [MtgTest]
    public static void Test_PS15_Preview_RejectsMidStep_And_Illegal()
    {
        var eng = Setup(15010, new[] { "grizzly", "trample_beast" }, new[] { "grizzly" });
        int bear = One(eng, "grizzly", 0), beast = One(eng, "trample_beast", 0), theirs = One(eng, "grizzly", 1);
        int hidden = eng.State.Players[1].Hand.First();
        string hiddenName = eng.Cards.Get(eng.State.Objects[hidden].DefinitionId).Name;
        TestHelpers.PassToDeclare(eng, 0);
        var bad = Preview(eng, 0, Attack(0, new[] { (theirs, 1) }));
        Assert.True(!bad.Legal && bad.Rejection != null, "a creature seat 0 doesn't control can't attack: " + bad.Rejection);
        var hid = Preview(eng, 0, Attack(0, new[] { (hidden, 1) }));
        Assert.True(!hid.Legal && !hid.Rejection!.Contains(hiddenName, StringComparison.OrdinalIgnoreCase),
            "a card in another seat's hand is rejected without its name: " + hid.Rejection);
        var unused = Preview(eng, 0, Attack(0, new[] { (bear, 1) }, new[] { (beast, bear) }));
        Assert.True(!unused.Legal && unused.Rejection!.Contains("never declared"), "a block by a creature no defender controls: " + unused.Rejection);
        Assert.False(Preview(eng, 7, Attack(0, new[] { (bear, 1) })).Legal, "no seat 7");
        Assert.False(Preview(eng, 0, Attack(5, new[] { (bear, 1) })).Legal, "no attacking seat 5");
        // Attackers declared: the proposal must name them.
        var dar = (DeclareAttackersRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(bear, 1)))));
        var dbr = MenaceTests.ToBlockers(eng);
        var wrong = Preview(eng, 1, Attack(0, new[] { (beast, 1) }));
        Assert.True(!wrong.Legal && wrong.Rejection!.Contains("already declared"), "attacks already declared must be named: " + wrong.Rejection);
        var right = Preview(eng, 1, Attack(0, new[] { (bear, 1) }, new[] { (theirs, bear) }));
        Assert.True(right.Legal && Of(right, bear).Dies && Of(right, theirs).Dies, "from the defender's blocker request, the trade");
        LeaveForced.Ok(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, 1, ImmutableArray.Create(new BlockAssignment(theirs, bear)))));
        // Mid-step: a request other than priority, attackers or blockers.
        for (int i = 0; i < 50 && eng.Pending is PriorityActionRequest pr; i++)
            LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        CostModifierTests.Finish(eng);
        var eng2 = Setup(15011, new[] { "grizzly", "grizzly" }, new[] { "grizzly" });
        int a1 = One(eng2, "grizzly", 0), a2 = One(eng2, "grizzly", 0, 1), b1 = One(eng2, "grizzly", 1);
        var d2 = TestHelpers.PassToDeclare(eng2, 0);
        LeaveForced.Ok(eng2.SubmitDecision(new DeclareAttackersResponse(d2.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a1, 1)))));
        var dbr2 = MenaceTests.ToBlockers(eng2);
        _ = a2;
        LeaveForced.Ok(eng2.SubmitDecision(new DeclareBlockersResponse(dbr2.RequestId, 1, ImmutableArray.Create(new BlockAssignment(b1, a1)))));
        CostModifierTests.Finish(eng2);
    }

    /// <summary>A request other than priority, declare attackers or declare blockers: the preview is refused (I15).</summary>
    [MtgTest]
    public static void Test_PS15_Preview_RefusedAtOtherRequests()
    {
        var eng = Setup(15012, new[] { "grizzly", "grizzly" }, new[] { "grizzly", "grizzly" });
        int a = One(eng, "grizzly", 0);
        int b1 = One(eng, "grizzly", 1), b2 = One(eng, "grizzly", 1, 1);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1)))));
        var dbr = MenaceTests.ToBlockers(eng);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, 1, ImmutableArray.Create(new BlockAssignment(b1, a), new BlockAssignment(b2, a)))));
        for (int i = 0; i < 50 && eng.Pending is not OrderBlockersRequest; i++)
            if (eng.Pending is PriorityActionRequest pr) LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
            else break;
        Assert.True(eng.Pending is OrderBlockersRequest, "setup: the attacker orders its two blockers");
        var r = Preview(eng, 0, Attack(0, new[] { (a, 1) }));
        Assert.True(!r.Legal && r.Rejection!.Contains("only while"), "refused at an order request: " + r.Rejection);
        var o = (OrderBlockersRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new OrderBlockersResponse(o.RequestId, 0, o.BlockerIds)));
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- PreviewBlocks
    private static (BlocksPreview Bp, DeclareBlockersRequest Real, int Drake, int Thief, int Bear, int Spider, int Grizzly) Blocks(ulong seed)
    {
        var eng = Setup(seed, new[] { "sky_drake", "sneak_thief", "grizzly" }, new[] { "giant_spider", "grizzly" });
        int drake = One(eng, "sky_drake", 0), thief = One(eng, "sneak_thief", 0), bear = One(eng, "grizzly", 0);
        int spider = One(eng, "giant_spider", 1), griz = One(eng, "grizzly", 1);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var atk = ImmutableArray.Create(new AttackAssignment(drake, 1), new AttackAssignment(thief, 1), new AttackAssignment(bear, 1));
        var bp = PreviewBlocks(eng, 1, 0, atk);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, atk)));
        var real = MenaceTests.ToBlockers(eng);
        TestHelpers.FinishCombat(eng, _ => ImmutableArray<BlockAssignment>.Empty);
        CostModifierTests.Finish(eng);
        return (bp, real, drake, thief, bear, spider, griz);
    }

    [MtgTest]
    public static void Test_PS15_PreviewBlocks()
    {
        var (bp, real, drake, thief, bear, spider, griz) = Blocks(15013);
        Assert.True(bp.Legal && bp.Attackers.Length == 3, "three attackers");
        AttackerBlockOptions A(int id) => bp.Attackers.Single(a => a.AttackerId == id);
        Assert.True(A(drake).CanBeBlockedBy.SequenceEqual(new[] { spider }), "a flyer: only the reach creature (702.9b, 702.17b)");
        Assert.True(A(thief).CanBeBlockedBy.OrderBy(x => x).SequenceEqual(new[] { spider, griz }.OrderBy(x => x)) && A(thief).MinimumBlockers == 2, "menace: both, two or more (702.111b)");
        Assert.True(A(bear).CanBeBlockedBy.Length == 2 && A(bear).MinimumBlockers == 1, "a 2/2: both, one");
        foreach (var a in bp.Attackers)
            Assert.True(a.CanBeBlockedBy.OrderBy(x => x).SequenceEqual(real.LegalBlockers.Where(o => o.CanBlockAttackerIds.Contains(a.AttackerId)).Select(o => o.CreatureId).OrderBy(x => x)),
                $"#{a.AttackerId}: equals the engine's own blocker request");
    }

    /// <summary>Ablation NoFlyingCheck (the flying check removed from CanBlock): the Grizzly is listed for the flyer; the test fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_PreviewBlocks_NoFlyingCheck_Fails()
    {
        GameEngine.TestBlockAblation = GameEngine.BlockAblation.NoFlyingCheck;
        try
        {
            var (bp, _, drake, _, _, _, griz) = Blocks(15013);
            Assert.True(bp.Attackers.Single(a => a.AttackerId == drake).CanBeBlockedBy.Contains(griz), "ablation: the Grizzly is listed for the flyer");
        }
        finally { GameEngine.TestBlockAblation = GameEngine.BlockAblation.None; }
    }

    // ---------------------------------------------------------------- I24 and non-interference
    [MtgTest]
    public static void Test_PS15_Preview_RealGameUntouched()
    {
        var (pv, eng, _, _, _) = Konda(15001); // Preview() asserts state, log, sequence, pending and stream unchanged
        Assert.True(pv.Legal, "the preview ran");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Ablation OnRealEngine: the run plays on the real engine; the snapshot check fails.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_OnRealEngine_Fails()
    {
        var eng = Setup(15001, new[] { "konda_lord_of_eiganjo" }, new[] { "trample_beast" });
        int konda = One(eng, "konda_lord_of_eiganjo", 0);
        TestHelpers.PassToDeclare(eng, 0);
        var s = Take(eng);
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.OnRealEngine;
        try { eng.PreviewCombatFor(0, Attack(0, new[] { (konda, 1) })); }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
        Assert.True(eng.Log.Count > s.LogCount, "ablation: the real log grew, which the I24 check catches");
    }

    /// <summary>§3.3: the answer depends only on what the asking seat may see. The same preview on a fork whose hidden cards
    /// (libraries, the other seat's hand) are permuted gives the same answer. Ablation (a): no redaction and the drop off, with an
    /// attack trigger that searches for a creature card and puts it onto the battlefield (answered first-eligible, test-only): the
    /// real library decides and the answers differ. Ablation (b), the drop off with redaction on, is
    /// Test_PS15_Ablation_DropOff_NoFlag_Fails.</summary>
    private static bool SameUnderPermutation(GameEngine.PreviewAblation ab, ulong seed)
    {
        var eng = Setup(seed, new[] { "pv_scout", "grizzly" }, new[] { "grizzly" });
        int sch = One(eng, "pv_scout", 0);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (sch, 1) });
        var fork = eng.TestFork(Permuted(eng.State, 0));
        GameEngine.TestPreviewAblation = ab;
        try
        {
            string a = Describe(eng.PreviewCombatFor(0, p)), b = Describe(fork.PreviewCombatFor(0, p));
            return a == b;
        }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; CostModifierTests.Finish(eng); }
    }
    /// <summary>Every library, and every hand but seat's, gets its definitions rotated (ids, zones and counts stay).</summary>
    internal static GameState Permuted(GameState s, int seat)
    {
        var objs = s.Objects.ToBuilder();
        foreach (var pl in s.Players)
        {
            void Rotate(IEnumerable<int> ids)
            {
                var l = ids.Where(i => s.Objects[i].CommanderKey == null).ToList(); // a commander keeps its identity (903.3)
                if (l.Count < 2) return;
                var defs = l.Select(i => s.Objects[i].DefinitionId).ToList();
                for (int i = 0; i < l.Count; i++) objs[l[i]] = s.Objects[l[i]] with { DefinitionId = defs[(i + 1) % l.Count] };
            }
            Rotate(pl.Library);
            if (pl.Index != seat) Rotate(pl.Hand);
        }
        return s with { Objects = objs.ToImmutable() };
    }
    internal static string Describe(CombatPreview pv) => System.Text.Json.JsonSerializer.Serialize(pv);

    /// <summary>Ablation (b): the drop off with redaction on: the search trigger is no longer named LeftOutHidden.</summary>
    [MtgTest]
    public static void Test_PS15_Ablation_DropOff_NoFlag_Fails()
    {
        var eng = Setup(15009, new[] { "pv_scholar", "pv_seeker" }, new[] { "grizzly" });
        int sch = One(eng, "pv_scholar", 0);
        TestHelpers.PassToDeclare(eng, 0);
        GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.NoDrop;
        CombatPreview pv;
        try { pv = Preview(eng, 0, Attack(0, new[] { (sch, 1) })); }
        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
        Assert.False(pv.Flags.Any(f => f.Kind == "LeftOutHidden"), "ablation: the draw trigger is not named, so the flag test fails");
        Assert.True(pv.Flags.Any(f => f.Kind == "HiddenZoneTouched"), "ablation: the draw ran on placeholders");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_PS15_Preview_NonInterference()
    {
        int differs = 0;
        for (ulong seed = 15020; seed < 15024; seed++)
            Assert.True(SameUnderPermutation(GameEngine.PreviewAblation.None, seed), $"seed {seed}: permuted hidden cards give the same answer");
        for (ulong seed = 15020; seed < 15024; seed++)
            if (!SameUnderPermutation(GameEngine.PreviewAblation.NoRedaction | GameEngine.PreviewAblation.NoDrop | GameEngine.PreviewAblation.AnswerSearchFirst, seed)) differs++;
        Console.WriteLine($"  PS15 non-interference ablation NoRedaction+NoDrop: {differs}/4 seeds differ");
        Assert.True(differs > 0, "ablation (no redaction, no drop): the drawn card shows through");
    }

    // ---------------------------------------------------------------- the staging fields, by name
    private static readonly string[] Staging = GameEngine.SandboxFieldTable.Where(kv => kv.Value == "staging").Select(kv => kv.Key).ToArray();
    private static FieldInfo[] EngineFields() => typeof(GameEngine).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    /// <summary>The sandbox constructor's table names every instance field of GameEngine, by name, and the staging fields are
    /// exactly: _cast, _pendingReplacement, _pendingCopyChoice, _activation, _manaChoice, _sourceChoice (0.3.42), _optional, _optionalAccepted,
    /// _search, _triggerTargets, _group, _carriedDamage, _sbaBatch, _sbaMark, _sbaMarkRequest, _czAnswers, _myriad (0.3.42). `_castMove` is scratch:
    /// SubmitMana sets it (through RunCastPay) and reads it in the same call, so it is never read stale; so is `_decisionNote` (0.3.42):
    /// SubmitDecision clears it, the block check writes it, and the same call logs and clears it.</summary>
    [MtgTest]
    public static void Test_PS15_EngineFields_EveryFieldByName()
    {
        var names = EngineFields().Select(f => f.Name).ToHashSet();
        var table = GameEngine.SandboxFieldTable.Keys.ToHashSet();
        Assert.True(names.SetEquals(table), "the table names every field; unnamed: " + string.Join(", ", names.Except(table)) + "; stale: " + string.Join(", ", table.Except(names)));
        var want = new[] { "_cast", "_pendingReplacement", "_pendingCopyChoice", "_activation", "_manaChoice", "_sourceChoice", "_optional", "_optionalAccepted",
            "_search", "_triggerTargets", "_group", "_carriedDamage", "_sbaBatch", "_sbaMark", "_sbaMarkRequest", "_czAnswers", "_myriad", "_effectChoice" /* 0.3.48 (D83) */, "_loop" /* D126 */ };
        Assert.True(Staging.OrderBy(x => x).SequenceEqual(want.OrderBy(x => x)), "the staging fields, by name: " + string.Join(", ", Staging));
    }

    /// <summary>Each staging field set (by reflection) makes the preview refuse, naming the field; restored, it is allowed again.</summary>
    [MtgTest]
    public static void Test_PS15_EachStagingField_Refuses()
    {
        var eng = Setup(15014, new[] { "grizzly" }, new[] { "grizzly" });
        int bear = One(eng, "grizzly", 0);
        TestHelpers.PassToDeclare(eng, 0);
        var p = Attack(0, new[] { (bear, 1) });
        foreach (var name in Staging)
        {
            var f = typeof(GameEngine).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            var old = f.GetValue(eng);
            f.SetValue(eng, Dummy(f.FieldType));
            try
            {
                var r = eng.PreviewCombatFor(0, p);
                Assert.True(!r.Legal && r.Rejection!.Contains(name), $"{name} set: refused, named ({r.Rejection})");
            }
            finally { f.SetValue(eng, old); }
        }
        Assert.True(Preview(eng, 0, p).Legal, "every staging field clear: allowed");
        CostModifierTests.Finish(eng);
    }
    private static object Dummy(Type t)
    {
        var u = Nullable.GetUnderlyingType(t);
        if (u != null) return u == typeof(int) ? 1 : u.IsValueType ? Activator.CreateInstance(u)! : RuntimeHelpers.GetUninitializedObject(u);
        if (t == typeof(string)) return "x";
        if (t.IsValueType) return Activator.CreateInstance(t)!;
        if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
        if (t.IsInterface || t.IsAbstract)
        {
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) return Array.CreateInstance(t.GetGenericArguments()[0], 0);
            throw new Exception("no dummy for " + t);
        }
        return t.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(t)! : RuntimeHelpers.GetUninitializedObject(t);
    }

    /// <summary>delta §2: over the four-deck games and the fuzz games, at every priority, declare attackers and declare blockers
    /// request, every staging field is clear (the rule never refuses a point the design meant to allow). At sampled declare
    /// blockers points of the four-deck games the preview of the blocks the game then makes equals the game played on with all
    /// passing on a fork (Preview_MatchesTheGame), and the real game is untouched.</summary>
    [MtgTest]
    public static void Test_PS15_StagingClear_AndPreviewMatchesTheGame_FourDeck()
    {
        int points = 0, compared = 0, skipped = 0;
        for (ulong seed = 0; seed < 10; seed++)
        {
            var eng = DeckGameTests.NewGame(seed);
            var rng = new Random(unchecked(DeckGameTests.DecisionStreamBase + (int)seed));
            var seen = new FuzzTests.LoopSeen();
            int steps = 0, blockPoint = 0;
            while (!eng.State.IsGameOver && eng.State.TurnNumber <= 60 && steps++ < 4000 && eng.Log.Count < FuzzTests.LogCap)
            {
                var pend = eng.Pending;
                if (pend == null) break;
                if (pend is PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest)
                {
                    points++;
                    Assert.Equal(null, eng.OpenStaging(), $"seed {seed}: staging clear at a {pend.Kind} request");
                }
                if (pend is DeclareBlockersRequest dbr && blockPoint++ >= 0 && eng.State.Combat is { } c)
                {
                    var atk = c.Attackers.Select(a => new AttackAssignment(a.AttackerId, a.DefenderPlayerIndex)).ToImmutableArray();
                    var blocks = dbr.LegalBlockers.Take(1).Where(o => o.CanBlockAttackerIds.Any())
                        .Select(o => new BlockAssignment(o.CreatureId, o.CanBlockAttackerIds.First(id => eng.State.Objects[id].ControllerIndex == c.AttackingPlayer)))
                        .Where(b => eng.MinimumBlockers(eng.State.Objects[b.AttackerId]) == 1).ToImmutableArray();
                    var p = new CombatProposal(c.AttackingPlayer, atk, blocks, ImmutableArray<BlockerOrderProposal>.Empty);
                    var pv = Preview(eng, dbr.PlayerIndex, p);
                    bool clean = pv.Legal && pv.Complete && !pv.Flags.Any(f => f.Kind is "LeftOutHidden" or "Random" or "HiddenZoneTouched" or "Unexpected" or "Budget");
                    if (!pv.Legal) throw new Exception($"seed {seed}: preview refused at a blocker request: {pv.Rejection}");
                    if (clean)
                    {
                        var fork = eng.TestFork();
                        SameAsTheGame(pv, fork, PlayLikePreview(fork, p), $"four-deck seed {seed} turn {eng.State.TurnNumber}");
                        FuzzTests.ValidateState(fork);
                        compared++;
                    }
                    else skipped++;
                }
                FuzzTests.RandomDecision(eng, pend, rng, seed, seen);
                FuzzTests.ValidateState(eng);
            }
            CostModifierTests.Finish(eng);
        }
        Console.WriteLine($"  PS15 four-deck: {points} allowed points, staging clear at all; {compared} previews equal the game on a fork, {skipped} not compared (flagged: hidden, random or unexpected)");
        Assert.True(compared > 0, "at least one preview compared with the game");
    }

    /// <summary>The fuzz games: every allowed point has every staging field clear (first 100 games, the fuzz's own driver).</summary>
    [MtgTest]
    public static void Test_PS15_StagingClear_Fuzz()
    {
        int points = 0;
        FuzzTests.OnStep = (_, eng) =>
        {
            var pend = eng.Pending;
            if (pend is PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest)
            {
                points++;
                if (eng.OpenStaging() is string f) throw new Exception($"staging field {f} open at a {pend.Kind} request");
            }
        };
        try { for (ulong s = 0; s < 100; s++) FuzzTests.RunOneManaAwareSeed(s); }
        finally { FuzzTests.OnStep = null; }
        Console.WriteLine($"  PS15 fuzz 0-99: {points} allowed points, staging clear at all");
        Assert.True(points > 0, "points seen");
    }

    // ---------------------------------------------------------------- the log readers (delta §1)
    /// <summary>The only methods of GameEngine that read `_log` are the six listed (plus the sandbox's own and the writers). A new
    /// reader fails this test until it is reviewed for the sandbox.</summary>
    [MtgTest]
    public static void Test_PS15_LogReaders_Listed()
    {
        var known = new HashSet<string>
        {
            // the six readers of delta §1
            "QueueBatchEntryTriggers", "EntryChoiceOf" /* E8b (W4): from SandboxLogFloor on */, "LastKnownFromLog", "MadeAs" /* 0.3.88: what came onto the battlefield or the stack, public */, "get_Status", "VerifyReplay", "TestFork", "KnownDefinitions", "KnownDefinitionsNow",
            // writers and plumbing
            "CommitLogged", "get_Log", ".ctor", "SandboxFor",
            // the sandbox's own (D67): reads its suffix
            "Drive", "FlagSuffix", "RunCombat",
            // 0.3.42 (Thorin, 603.12): reads only the Seq of the event it appended just before, in the same call (the sandbox's own)
            "ResolveAttachManyThenReflexive", "RunResolutionPay", // E8b (603.12): the payment's own Seq, likewise
            // 0.3.49 (D84; 400.7): which objects the previous effect of the same resolution exiled; reads back no further than the sandbox's floor
            "ExiledByPreviousEffect",
            "DestroyedThisWay", // E9b
            "ExiledFrom", // D99 (400.7): the objects this resolution's exileTop made; reads back no further than the sandbox's floor, and a preview leaves exileTop out
            // 0.3.51 (D86; 706.2): the roll this resolution appended (its Seq rides the run); in a sandbox that roll is in the suffix
            "DiceResultOf",
            // 0.3.55 (E8a row 4; 400.7e): where the permanent that died went, a public move; guarded by HiddenPrefixMove as LastKnownFromLog is
            "DiedCardInGraveyard",
            "CountersOnceOn", // D119: only behind the test-only ablation TokenKeepsCounter, never in a game
            "PlaneswalkerOutcomes", // D107: from the sandbox's own suffix on, public facts only
            // 0.3.68 (D102): what an ordering question says of its items; in a preview they are null (EngineOrderItems)
            "MayName", "EventAt" /* 0.3.69: TriggerCause and RiderOf read through it */, "TriggerCause", "EntryById",
            // 0.3.87 (D121): the queued trigger behind an item of the stack, public; in a preview it words that preview's own question, with no cause (as D102). The other two answer the real game's players only
            "QueuedBehind", "PublicChoicesAfter", "TestLog" /* a writer, test-only */,
            // 0.3.90 (D126): a loop. SubmitOne, LoopPasses and EndLoop log or count; the others read the round in the log, and a round with chance or a hidden card in it isn't offered
            "SubmitOne", "LoopPasses", "EndLoop", "RoundSince", "TryRound", "ChangeBetween", "MustActNow", "Find",
            // 0.3.91: AskLoopAnswer keeps where the run began; ChanceIn reads the run's own rounds (a die, coin, shuffle, random choice or look into a library that wasn't in the recorded one); neither runs in a preview of a decision
            "AskLoopAnswer", "ChanceIn",
            // 0.3.92 (D128): PublicLog reads the real game's log for an imagined game and keeps the public facts only (ImagineTests); nothing of it runs in a preview
            "PublicLog",
            // 0.3.93 (D129): CopyImagined copies an imagined game's log whole; only ImaginedGame.Copy calls it
            "CopyImagined",
            // 0.3.95 (D131): a stack preview reads what its own sandbox logged since an item began to resolve (from = _log.Count then), never the copied prefix
            "RunStack", "HiddenSince", "ResolveOne",
        };
        var readers = LogReaders();
        var unknown = readers.Where(m => !known.Contains(m)).ToList();
        Assert.True(unknown.Count == 0, "unreviewed _log readers: " + string.Join(", ", unknown));
        Assert.True(new[] { "QueueBatchEntryTriggers", "LastKnownFromLog" }.All(readers.Contains), "the two readers the sandbox changes are found");
    }
    internal static HashSet<string> LogReaders()
    {
        var log = typeof(GameEngine).GetField("_log", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var found = new HashSet<string>();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        IEnumerable<MethodBase> Methods(Type t) => t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all))
            .Concat(t.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public).SelectMany(Methods));
        foreach (var m in Methods(typeof(GameEngine)))
        {
            var body = m.GetMethodBody()?.GetILAsByteArray();
            if (body == null) continue;
            for (int i = 0; i + 4 < body.Length; i++)
                if (body[i] is 0x7B or 0x7C) // ldfld, ldflda
                {
                    try
                    {
                        if (m.Module.ResolveField(BitConverter.ToInt32(body, i + 1), m.DeclaringType!.IsGenericType ? m.DeclaringType.GetGenericArguments() : null,
                            m.IsGenericMethod ? m.GetGenericArguments() : null) == log)
                        { found.Add(Outer(m)); break; }
                    }
                    catch (ArgumentException) { }
                }
        }
        return found;
    }
    /// <summary>A lambda's or local function's compiler name ("&lt;Outer&gt;b__0") reports its outer method.</summary>
    private static string Outer(MethodBase m)
    {
        string n = m.Name;
        if (n.StartsWith("<", StringComparison.Ordinal)) { int e = n.IndexOf('>'); if (e > 1) return n[1..e]; }
        if (m.DeclaringType is { } t && t.Name.StartsWith("<", StringComparison.Ordinal)) { int e = t.Name.IndexOf('>'); if (e > 1) return t.Name[1..e]; }
        return n;
    }

    // ---------------------------------------------------------------- cost (prints, never asserts time: I1)
    /// <summary>delta §6: per bot decision, the time of 128 previews (own turn: the deciding seat's attacks; next turn: the next
    /// seat attacking with nothing, which runs to its combat), median, p95 and max, with the offers cut (EmitPriorityRequest skips
    /// building offers in the sandbox) and without it (ablation OffersBuilt). The full numbers come from the `preview-cost`
    /// command in Release (the report quotes them); the suite runs it small, as a smoke test of the path.</summary>
    [MtgTest]
    public static void Test_PS15_Preview_Cost() => RunCost(seeds: 1, perSeed: 1, previews: 4);

    internal static int RunCost(int seeds, int perSeed, int previews)
    {
        foreach (var ab in new[] { GameEngine.PreviewAblation.OffersBuilt, GameEngine.PreviewAblation.None })
        {
            var own = new List<double>(); var next = new List<double>();
            for (ulong seed = 0; seed < (ulong)seeds; seed++)
            {
                var eng = DeckGameTests.NewGame(seed);
                var rng = new Random(unchecked(DeckGameTests.DecisionStreamBase + (int)seed));
                var seen = new FuzzTests.LoopSeen();
                int steps = 0, taken = 0;
                while (!eng.State.IsGameOver && eng.State.TurnNumber <= 60 && steps++ < 4000 && eng.Log.Count < FuzzTests.LogCap && taken < perSeed)
                {
                    var pend = eng.Pending;
                    if (pend == null) break;
                    if (pend is DeclareAttackersRequest dar && !dar.LegalAttackers.IsEmpty)
                    {
                        taken++;
                        var atk = dar.LegalAttackers.Take(2).Select(o => new AttackAssignment(o.CreatureId, o.CanAttackPlayerIndices.First())).ToImmutableArray();
                        int seat = dar.PlayerIndex, nextSeat = (seat + 1) % eng.State.Players.Length;
                        GameEngine.TestPreviewAblation = ab;
                        try
                        {
                            own.Add(Time(() => { for (int i = 0; i < previews; i++) eng.PreviewCombatFor(seat, new CombatProposal(seat, atk, default, default)); }));
                            next.Add(Time(() => { for (int i = 0; i < previews; i++) eng.PreviewCombatFor(seat, new CombatProposal(nextSeat, ImmutableArray<AttackAssignment>.Empty, default, default)); }));
                        }
                        finally { GameEngine.TestPreviewAblation = GameEngine.PreviewAblation.None; }
                    }
                    FuzzTests.RandomDecision(eng, pend, rng, seed, seen);
                }
            }
            static string Stat(List<double> v) { if (v.Count == 0) return "n/a"; v.Sort(); return $"median {v[v.Count / 2]:F3}s p95 {v[Math.Min(v.Count - 1, (int)Math.Ceiling(v.Count * 0.95) - 1)]:F3}s max {v[^1]:F3}s (n={v.Count})"; }
            Console.WriteLine($"  PS15 cost ({(ab == GameEngine.PreviewAblation.None ? "with the cut" : "offers built")}), per decision at {previews} previews: own-turn {Stat(own)}; next-turn {Stat(next)}");
        }
        return 0;
    }
    private static double Time(Action a) { var sw = System.Diagnostics.Stopwatch.StartNew(); a(); return sw.Elapsed.TotalSeconds; }
}
