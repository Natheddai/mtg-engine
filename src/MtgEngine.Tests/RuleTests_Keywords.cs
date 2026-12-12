using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// CR 302.6 + evergreen keywords (702.x) + static pump behind the continuous-effect interface (611).
namespace MtgEngine.Tests;

public static class RuleTests_Keywords
{
    private static GameEngine Duel(string land0, string land1, ulong seed)
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck((land0, 12), ("grizzly", 1)),
            TestHelpers.Deck((land1, 12), ("grizzly", 1)),
        };
        var eng = TestHelpers.NewGame(decks, seed);
        TestHelpers.KeepAllMulligans(eng);
        return eng;
    }

    private static List<string> With(List<string> deck, params (string id, int n)[] extra)
    {
        var d = new List<string>(deck);
        foreach (var (id, n) in extra) for (int i = 0; i < n; i++) d.Add(id);
        return d;
    }

    [MtgTest]
    public static void Test_302_6_SummoningSickness_CannotAttack()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 201);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 3);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        // Same-turn declare step: a sick creature is not offered — the engine auto-declares empty.
        int mark = eng.Log.Count;
        int turnN = eng.State.TurnNumber;
        bool sawRequest = false;
        int g = 0;
        while (g++ < 400)
        {
            if (eng.State.IsGameOver) throw new Exception("game over");
            if (eng.State.TurnNumber != turnN || eng.State.Step == TurnStep.Main2) break;
            TestHelpers.AutoHandleNonPriority(eng);
            if (eng.Pending is DeclareAttackersRequest) { sawRequest = true; break; }
            if (eng.Pending is PriorityActionRequest pr)
            {
                eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                continue;
            }
            if (eng.Pending == null) break;
            throw new Exception($"sickness probe stuck on {eng.Pending.GetType().Name}.");
        }
        Assert.False(sawRequest, "no declare request when the only attacker is sick (auto-empty, 302.6)");
        var autoEv = eng.Log.Skip(mark).OfType<AttackersDeclaredEvent>().FirstOrDefault();
        Assert.NotNull(autoEv);
        Assert.True(autoEv!.Assignments.IsEmpty, "sick attackers auto-declare as empty");
        // Next turn it is no longer sick: offered and able to deal damage.
        var dar2 = TestHelpers.SetupAttack(eng, 0);
        Assert.True(dar2.LegalAttackers.Any(o => o.CreatureId == bear), "healed creature must be offered");
        eng.SubmitDecision(new DeclareAttackersResponse(dar2.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(bear, 1))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(18, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_302_6_Haste_CanAttackSameTurn()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("mountain", 20), ("swift_goblin", 3)),
            TestHelpers.Deck(("mountain", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 202);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int gob = TestHelpers.SetupCreature(eng, 0, "swift_goblin");
        var dar = TestHelpers.PassToDeclare(eng, 0); // same turn as cast
        Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == gob), "haste ignores sickness (302.6)");
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(gob, 1))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(17, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_508_1_DefenderCannotAttack()
    {
        var decks = new List<List<string>>
        {
            With(TestHelpers.Deck(("island", 10), ("forest", 10)), ("pacifist_wall", 2), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 203);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int wall = TestHelpers.SetupCreature(eng, 0, "pacifist_wall");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        Assert.False(dar.LegalAttackers.Any(o => o.CreatureId == wall), "defender not offered");
        Assert.True(dar.LegalAttackers.Any(o => o.CreatureId == bear), "bear offered");
        var bad = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(wall, 1))));
        Assert.False(bad.Ok, "defender attack must be rejected");
        Assert.Contains(bad.Rejection!.Reason, "defender");
        var ok = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(bear, 1))));
        Assert.True(ok.Ok, ok.Rejection?.Reason ?? "");
        TestHelpers.FinishCombat(eng);
        Assert.Equal(18, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_508_1_CannotAttackItself_Rejected()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 204);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        var bad = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(bear, 0))));
        Assert.False(bad.Ok, "attacking yourself must be rejected");
        Assert.Contains(bad.Rejection!.Reason, "yourself");
    }

    [MtgTest]
    public static void Test_702_9_Flying_EvasionAndReach()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 20), ("sky_drake", 3)),
            With(TestHelpers.Deck(("forest", 12)), ("grizzly", 2), ("giant_spider", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 205);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int drake = TestHelpers.SetupCreature(eng, 0, "sky_drake");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int spider = TestHelpers.SetupCreature(eng, 1, "giant_spider");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(drake, 1))));
        // P1's blockers: spider (reach) can block the drake; bear cannot (702.9).
        bool sawBearAttempt = false;
        TestHelpers.FinishCombat(eng, dbr =>
        {
            Assert.False(dbr.LegalBlockers.Any(b => b.CreatureId == bear), "ground bear cannot block flyer");
            Assert.True(dbr.LegalBlockers.Any(b => b.CreatureId == spider), "reach spider can block flyer");
            if (!sawBearAttempt)
            {
                var bad = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
                    ImmutableArray.Create(new BlockAssignment(bear, drake))));
                Assert.False(bad.Ok, "ground blocking flyer must be rejected");
                Assert.Contains(bad.Rejection!.Reason, "flying");
                sawBearAttempt = true;
            }
            return ImmutableArray.Create(new BlockAssignment(spider, drake));
        });
        Assert.True(sawBearAttempt, "blocker request must have been answered");
        // Spider (2/4) eats the drake (2/1); drake's 2 damage is short of lethal.
        Assert.False(eng.State.Battlefield.Contains(drake), "drake must die to the spider");
        Assert.True(eng.State.Battlefield.Contains(spider), "spider survives 2 damage");
        Assert.Equal(20, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_702_9_Flying_UnblockableDealsDamage()
    {
        // A flyer attacking a player with only ground creatures hits unblocked.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("island", 20), ("sky_drake", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 206);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int drake = TestHelpers.SetupCreature(eng, 0, "sky_drake");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        Assert.True(bear >= 0, "blocker set up");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(drake, 1))));
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(18, eng.State.Players[1].Life);
        Assert.True(eng.Log.OfType<BlockersDeclaredEvent>().All(e => e.Assignments.IsEmpty),
            "no blocks possible against the flyer");
    }

    [MtgTest]
    public static void Test_702_7_FirstStrike_KillsBeforeRegular()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("first_blade", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 207);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int blade = TestHelpers.SetupCreature(eng, 0, "first_blade");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(blade, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(bear, blade)));
        // First strike kills the bear before it deals damage; still blocked, so no trample-through.
        Assert.False(eng.State.Battlefield.Contains(bear), "bear must die to first strike");
        Assert.True(eng.State.Battlefield.Contains(blade), "blade takes no damage");
        Assert.Equal(0, eng.State.Objects[blade].Damage);
        Assert.Equal(20, eng.State.Players[1].Life);
        Assert.Equal(1, eng.Log.OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == blade));
    }

    [MtgTest]
    public static void Test_702_4_DoubleStrike_DealsTwice()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("mountain", 20), ("twin_axe", 3)),
            TestHelpers.Deck(("mountain", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 208);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int axe = TestHelpers.SetupCreature(eng, 0, "twin_axe");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(axe, 1))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(16, eng.State.Players[1].Life);
        Assert.Equal(2, eng.Log.OfType<DamageDealtEvent>().Count(d => d.SourceObjectId == axe));
    }

    [MtgTest]
    public static void Test_702_2_Deathtouch_DestroysToughCreature()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("venom_snake", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 209);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int snake = TestHelpers.SetupCreature(eng, 0, "venom_snake");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(snake, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(bear, snake)));
        Assert.False(eng.State.Battlefield.Contains(bear), "2/2 must die to 1 deathtouch damage");
        Assert.False(eng.State.Battlefield.Contains(snake), "snake takes 2 back and dies");
        var dealt = eng.Log.OfType<DamageDealtEvent>().First(d => d.SourceObjectId == snake);
        Assert.True(dealt.Deathtouch, "damage must be flagged deathtouch");
        Assert.Equal(20, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_702_18_Trample_CarriesOverLethal()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("trample_beast", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 210);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int beast = TestHelpers.SetupCreature(eng, 0, "trample_beast");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(beast, 1))));
        TestHelpers.FinishCombat(eng, dbr =>
            ImmutableArray.Create(new BlockAssignment(bear, beast)));
        Assert.False(eng.State.Battlefield.Contains(bear), "bear takes 2 lethal");
        Assert.True(eng.State.Battlefield.Contains(beast), "beast survives 2 back");
        Assert.Equal(18, eng.State.Players[1].Life); // 4 - 2 lethal = 2 trample
    }

    [MtgTest]
    public static void Test_702_15_Lifelink_GainsLife()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("soul_warden", 3)),
            TestHelpers.Deck(("plains", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 211);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int warden = TestHelpers.SetupCreature(eng, 0, "soul_warden");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(warden, 1))));
        TestHelpers.FinishCombat(eng);
        Assert.Equal(22, eng.State.Players[0].Life);
        Assert.Equal(18, eng.State.Players[1].Life);
        var dealt = eng.Log.OfType<DamageDealtEvent>().First(d => d.SourceObjectId == warden);
        Assert.Equal(2, dealt.LifeGained);
    }

    [MtgTest]
    public static void Test_702_20_Vigilance_DoesNotTap()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("vigilant_guard", 3)),
            TestHelpers.Deck(("plains", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 212);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int guard = TestHelpers.SetupCreature(eng, 0, "vigilant_guard");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(guard, 1))));
        TestHelpers.FinishCombat(eng);
        Assert.False(eng.State.Objects[guard].Tapped, "vigilance attacker stays untapped (702.20)");
        Assert.Equal(18, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_702_111_Menace_NeedsTwoBlockers()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("sneak_thief", 3)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 213);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int thief = TestHelpers.SetupCreature(eng, 0, "sneak_thief");
        int bearA = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int bearB = TestHelpers.SetupCreature(eng, 1, "grizzly");
        var dar = TestHelpers.SetupAttack(eng, 0);
        eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(thief, 1))));
        bool rejected = false;
        TestHelpers.FinishCombat(eng, dbr =>
        {
            var bad = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex,
                ImmutableArray.Create(new BlockAssignment(bearA, thief))));
            Assert.False(bad.Ok, "single blocker on menace must be rejected");
            Assert.Contains(bad.Rejection!.Reason, "menace");
            rejected = true;
            return ImmutableArray.Create(new BlockAssignment(bearA, thief), new BlockAssignment(bearB, thief));
        });
        Assert.True(rejected, "blocker request must have been seen");
        // 3 power: 2 to the first bear (lethal), 1 to the second; both bears deal 2 back.
        Assert.False(eng.State.Battlefield.Contains(thief), "thief takes 4 back and dies");
        int deadBears = (eng.State.Battlefield.Contains(bearA) ? 0 : 1) + (eng.State.Battlefield.Contains(bearB) ? 0 : 1);
        Assert.Equal(1, deadBears);
        Assert.True(eng.Log.OfType<BlockerOrderEvent>().Any(o => o.AttackerId == thief), "order logged for 2 blockers");
        Assert.Equal(20, eng.State.Players[1].Life);
    }

    [MtgTest]
    public static void Test_702_12_Indestructible_SurvivesDestroy()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("plains", 20), ("adamant_golem", 3)),
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 214);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int golem = TestHelpers.SetupCreature(eng, 0, "adamant_golem");
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        Assert.True(m >= 0, "P1 holds Murder");
        TestHelpers.Cast(eng, 1, m, golem);
        TestHelpers.ResolveAll(eng);
        // 702.12: indestructible permanents can't be destroyed — still on the battlefield.
        Assert.True(eng.State.Battlefield.Contains(golem), "golem survives Murder");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Destroy),
            "spell still resolves (attempt logged)");
        Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Any(e =>
            e.FromZone == Zone.Battlefield && e.NewObject.Zone == Zone.Graveyard && e.NewObject.DefinitionId == "adamant_golem"),
            "no battlefield-to-graveyard move for the golem");
    }

    [MtgTest]
    public static void Test_702_11_Hexproof_CannotBeTargetedByOpponents()
    {
        var decks = new List<List<string>>
        {
            With(TestHelpers.Deck(("forest", 10), ("swamp", 10)), ("grizzly", 2), ("murder", 2)),
            TestHelpers.Deck(("forest", 20), ("shroud_elf", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 215);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int elf = TestHelpers.SetupCreature(eng, 1, "shroud_elf");
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int m = TestHelpers.HandCardOf(eng, 0, "murder");
        Assert.True(m >= 0, "P0 holds Murder");
        // Manual cast flow to inspect + override targets.
        TestHelpers.AutoHandleNonPriority(eng);
        var pr0 = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr0);
        eng.SubmitDecision(new PriorityActionResponse(pr0!.RequestId, 0, PriorityActionType.CastSpell, m));
        var tr = eng.Pending as TargetSelectionRequest;
        Assert.NotNull(tr);
        Assert.False(tr!.Options.Any(o => o.Id == elf), "hexproof excluded from opponent options (702.11)");
        Assert.True(tr.Options.Any(o => o.Id == bear), "own bear is a legal target");
        var bad = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0,
            ImmutableArray.Create(new Target(TargetType.Permanent, elf))));
        Assert.False(bad.Ok, "hexproof target must be rejected");
        Assert.Contains(bad.Rejection!.Reason, "hexproof");
    }

    [MtgTest]
    public static void Test_702_21_Ward_AddedCostAndPayment()
    {
        // Ward {2}: Murder on the mage costs {1}{B}{B} + {2} = {3}{B}{B}.
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("swamp", 20), ("murder", 3)),
            TestHelpers.Deck(("island", 20), ("ward_mage", 3)),
        };
        // Insufficient case: 3 swamps cannot pay {3}{B}{B}.
        var eng = TestHelpers.NewGame(decks, seed: 216);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 6);
        int mage = TestHelpers.SetupCreature(eng, 1, "ward_mage");
        TestHelpers.DrawUntilHas(eng, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int m = TestHelpers.HandCardOf(eng, 0, "murder");
        TestHelpers.AutoHandleNonPriority(eng);
        var pr0 = eng.Pending as PriorityActionRequest;
        var start = eng.SubmitDecision(new PriorityActionResponse(pr0!.RequestId, 0, PriorityActionType.CastSpell, m));
        Assert.True(start.Ok, "Murder without ward is payable: " + start.Rejection?.Reason);
        var tr = eng.Pending as TargetSelectionRequest;
        Assert.NotNull(tr);
        // 0.3.40 (D75, review Q1): the ward target makes the total {3}{B}{B}, which nothing can pay, so the target is refused at the
        // target prompt and the prompt stays open (was: the target taken, then "Insufficient mana" at the payment).
        var pick = eng.SubmitDecision(new TargetSelectionResponse(tr!.RequestId, 0,
            ImmutableArray.Create(new Target(TargetType.Permanent, mage))));
        Assert.False(pick.Ok, "ward cost must be unpayable here");
        Assert.Contains(pick.Rejection!.Reason, "Can't cast Murder targeting");
        Assert.Contains(pick.Rejection!.Reason, "it costs {3}{B}{B}");
        Assert.True(ReferenceEquals(tr, eng.Pending), "the target prompt stays open");
        // Sufficient case: 6 swamps pay {3}{B}{B}.
        var eng2 = TestHelpers.NewGame(decks, seed: 217);
        TestHelpers.KeepAllMulligans(eng2);
        TestHelpers.AdvanceRamping(eng2, 11);
        int mage2 = TestHelpers.SetupCreature(eng2, 1, "ward_mage");
        TestHelpers.DrawUntilHas(eng2, 0, "murder", 1);
        TestHelpers.GoToMainFor(eng2, 0);
        TestHelpers.TapAllLands(eng2, 0);
        TestHelpers.PassUntil(eng2, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int m2 = TestHelpers.HandCardOf(eng2, 0, "murder");
        TestHelpers.Cast(eng2, 0, m2, mage2);
        TestHelpers.ResolveAll(eng2);
        Assert.False(eng2.State.Battlefield.Contains(mage2), "paid ward: mage dies");
    }

    [MtgTest]
    public static void Test_702_8_Flash_CastOffTurn()
    {
        var decks = new List<List<string>>
        {
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            With(TestHelpers.Deck(("island", 12)), ("flash_spirit", 2), ("sage_owl", 2)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 218);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 1, "flash_spirit", 1);
        // P0 passes in own main; P1 answers with flash on P0's turn.
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1 && e.State.Step == TurnStep.Main1);
        int spirit = TestHelpers.HandCardOf(eng, 1, "flash_spirit");
        Assert.True(spirit >= 0, "P1 holds Flash Spirit");
        TestHelpers.TapAllLands(eng, 1);
        TestHelpers.Cast(eng, 1, spirit);
        TestHelpers.ResolveAll(eng);
        bool entered = false;
        foreach (var id in eng.State.Battlefield)
            if (eng.State.Objects[id].DefinitionId == "flash_spirit") entered = true;
        Assert.True(entered, "flash creature cast on opponent's turn (702.8)");
        // Non-flash on opponent's turn is still sorcery-locked.
        TestHelpers.DrawUntilHas(eng, 1, "sage_owl", 1);
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1 && e.State.Step == TurnStep.Main1);
        int owl = TestHelpers.HandCardOf(eng, 1, "sage_owl");
        if (owl >= 0 && eng.State.ActivePlayer == 0)
        {
            bool threw = false;
            try { TestHelpers.Cast(eng, 1, owl); }
            catch (Exception ex) { threw = ex.Message.Contains("sorcery"); }
            Assert.True(threw, "non-flash must be sorcery-locked off-turn");
        }
    }

    [MtgTest]
    public static void Test_611_Anthem_PumpsTeam()
    {
        var decks = new List<List<string>>
        {
            With(TestHelpers.Deck(("plains", 10), ("forest", 10)), ("anthem_bearer", 2), ("grizzly", 2)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
        };
        var eng = TestHelpers.NewGame(decks, seed: 219);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int bearer = TestHelpers.SetupCreature(eng, 0, "anthem_bearer");
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        Assert.True(bearer != bear, "two creatures set up");
        // 2 damage is lethal to a 2/2 but not to a pumped 2/3.
        eng.TestMarkDamage(bear, 2);
        Assert.True(eng.State.Battlefield.Contains(bear), "anthem +1/+1 saves the bear (611)");
        Assert.Equal(2, eng.State.Objects[bear].Damage);
    }

    [MtgTest]
    public static void Test_800_PoisonCounters_StubbedModel()
    {
        // Poison counters are model-only in Phase 2 (no producers): default 0, replay-stable.
        var eng = TestHelpers.New2P(seed: 220);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMain1(eng);
        foreach (var p in eng.State.Players) Assert.Equal(0, p.PoisonCounters);
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        foreach (var p in rebuilt.Players) Assert.Equal(0, p.PoisonCounters);
    }
}
