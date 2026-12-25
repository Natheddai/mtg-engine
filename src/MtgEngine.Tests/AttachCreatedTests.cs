using System;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"Create an Equipment token. When you do, attach it to target creature you control" (603.12) and "each equipped attacking creature gains double strike" (611.2c), D105: Dáin Ironfoot.
/// Every scenario ends with ValidateState and replay (Done).</summary>
public static class AttachCreatedTests
{
    private const string Two = "double_strike";

    [MtgTest]
    public static void Test_Dain_LoadsAndSaysItsText()
        => LoadsAndSays(Files[0], "create a colorless Equipment artifact token named Axe", "When you do, attach it to target creature you control.", "Whenever Dáin Ironfoot attacks, attacking creatures that are equipped gain double strike until end of turn.");

    [MtgTest]
    public static void Test_AttachCreated_NearMisses_Refused()
    {
        string make = "{\"node\":\"createToken\",\"name\":\"Axe\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"},\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}]}]}";
        string when = "{\"node\":\"reflexive\",\"when\":{\"created\":true},\"ability\":{\"effects\":[{\"node\":\"attach\",\"attachment\":{\"of\":\"permanent\",\"ref\":\"createdByPreviousEffect\"},\"to\":{\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}}";
        string life = "{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}", group = "{\"node\":\"grantKeyword\",\"keyword\":\"double_strike\",\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"attacking\":true,\"attachedBy\":{\"subtypes\":[\"Equipment\"]}}}";
        string On(string ev, params string[] effects) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + ev + "\",\"source\":{\"self\":true}},\"effects\":[" + string.Join(",", effects) + "]}"; string Enter(params string[] e) => On("entersBattlefield", e);
        Refused(("alone", Enter(when)), ("before the token", Enter(when, make)), ("something between", Enter(make, life, when)), ("two tokens", Enter(make.Replace("\"count\":1", "\"count\":2"), when)), ("no Equipment", Enter(make.Replace("\"Equipment\"", "\"Clue\""), when)),
            ("an opponent's creature", Enter(make, when.Replace("\"to\":{\"controller\":\"you\"", "\"to\":{\"controller\":\"opponent\""))), ("another effect", Enter(make, when.Replace("{\"node\":\"attach\"", life + ",{\"node\":\"attach\""))), ("not created", Enter(make, when.Replace("true", "false"))),
            ("equipped by an Aura", On("attacks", group.Replace("Equipment", "Aura"))), ("yours only", On("attacks", group.Replace("\"attacking\"", "\"controller\":\"you\",\"attacking\""))), ("with no end", On("attacks", group.Replace("untilEndOfTurn", "indefinite"))), ("beside another effect", On("attacks", group, life)));
    }

    /// <summary>603.12, 603.3d: any creature you control, chosen as the second ability goes on the stack, after the Axe is there; alone, he carries it himself. Ablation: the ability carries no token.</summary>
    [MtgTest]
    public static void Test_Dain_TheAxe()
    {
        foreach (bool ablated in new[] { false, true })
        {
            GameEngine.TestReflexiveWithoutToken = ablated;
            try
            {
                var eng = Game(105000, 2, new[] { (0, Bear), (1, "z_big") }, Dain); int bear = One(eng, Bear, 0), d = Put(eng, 0, Dain); var q = Target(eng, bear); int axe = Tokens(eng, Axe).Single();
                Assert.Equal(string.Join(",", new[] { bear, d }.OrderBy(x => x)), string.Join(",", q.Options.Select(o => o.Id).OrderBy(x => x)), "creatures you control, him too"); Assert.True(Host(eng, axe) == null && q.PlayerIndex == 0, "made, not yet attached"); Settle(eng);
                Assert.Equal<int?>(ablated ? null : bear, Host(eng, axe), $"attached ({ablated})"); if (ablated) continue;
                Assert.Equal((3, 2), (EffectHooks.FullPower(O(eng, bear), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, bear), eng.State, eng.Cards)), "+1/+0"); Done(eng);
            }
            finally { GameEngine.TestReflexiveWithoutToken = false; }
        }
        var alone = Game(105001, 2, new[] { (1, "z_big") }, Dain); int him = Put(alone, 0, Dain); Settle(alone); Assert.Equal<int?>(him, Host(alone, Tokens(alone, Axe).Single()), "himself"); Done(alone);
    }

    /// <summary>608.2b, 701.3b, 110.2: the Axe gone: nothing moves (another Axe neither); the target gone or no longer yours: it stays unattached; Dáin gone: it still happens.</summary>
    [MtgTest]
    public static void Test_Dain_ChangedInResponse()
    {
        void Case(ulong seed, string what, bool attached, Action<GameEngine, int, int, int> then)
        {
            var eng = Game(seed, 2, new[] { (0, Bear) }, Dain); int bear = One(eng, Bear, 0), d = Put(eng, 0, Dain); Target(eng, bear); int axe = Tokens(eng, Axe).Single(); then(eng, axe, bear, d); Settle(eng);
            Assert.True(!OnBf(eng, axe) || Host(eng, axe) == (attached ? bear : null), what); Assert.True(!OnBf(eng, bear) || eng.State.Battlefield.All(x => Host(eng, x) != bear) == !attached, what + ": what the creature carries"); Done(eng);
        }
        Case(105010, "the Axe gone", false, (e, axe, bear, d) => e.TestMoveObject(axe, Zone.Graveyard));
        Case(105011, "the creature gone", false, (e, axe, bear, d) => e.TestMoveObject(bear, Zone.Hand));
        Case(105012, "the creature stolen", false, (e, axe, bear, d) => Steal(e, bear, 1));
        Case(105013, "Dáin gone", true, (e, axe, bear, d) => e.TestMoveObject(d, Zone.Graveyard));
    }

    /// <summary>611.2c, 301.5: attacking creatures with an Equipment as it resolves, anybody's; not one with only an Aura, not one that stays home; kept without the Equipment, not gained later; gone at the end of the turn.</summary>
    [MtgTest]
    public static void Test_Dain_DoubleStrikeForEquippedAttackers()
    {
        var eng = Game(105020, 2, new[] { (0, Dain), (0, Bear), (0, "z_big"), (0, "z_none"), (0, "z_stick"), (0, "z_mirror"), (0, "z_white"), (1, Bear) }); int d = One(eng, Dain, 0), bear = One(eng, Bear, 0), big = One(eng, "z_big", 0), home = One(eng, "z_none", 0), axe = Tokens(eng, Axe).Single(), stick = One(eng, "z_stick", 0);
        int late = One(eng, "z_white", 0); Attach(eng, axe, bear); Attach(eng, stick, home); Attacks(eng, 0, (d, 1), (bear, 1), (big, 1), (late, 1)); OnStack(eng, Dain); int life = Life(eng, 1); Settle(eng);
        Assert.Equal("False True False False False", string.Join(" ", new[] { d, bear, big, late, home }.Select(x => Has(eng, x, Two))), "only the equipped one that attacks");
        eng.TestMoveObject(axe, Zone.Graveyard); Attach(eng, stick, big); Assert.True(Has(eng, bear, Two) && !Has(eng, big, Two), "locked as it resolved"); Blocks(eng, 1); At(eng, TurnStep.Main2);
        Assert.Equal(life - 1 - 2 * 2 - 5 - 1, Life(eng, 1), "the bear hits twice"); LeaveForced.Until(eng, e => e.State.TurnNumber > 5 && e.State.ActivePlayer == 1); Assert.True(!Has(eng, bear, Two), "until end of turn"); Done(eng);
        eng = Game(105021, 2, new[] { (0, Dain), (0, Bear) }); d = One(eng, Dain, 0); bear = One(eng, Bear, 0); axe = Tokens(eng, Axe).Single(); Attach(eng, axe, bear); Attacks(eng, 0, (d, 1), (bear, 1)); OnStack(eng, Dain); Steal(eng, axe, 1); Settle(eng);
        Assert.True(Has(eng, bear, Two), "whoever controls the Equipment"); Done(eng);
    }

    /// <summary>707.2, 603.12: Helm of the Host on Dáin: the token makes an Axe of its own and that one is attached, not the first; its attack gives double strike too.</summary>
    [MtgTest]
    public static void Test_Dain_CopiedByHelm()
    {
        var eng = Game(105030, 2, new[] { (0, Dain), (0, Helm), (0, Bear) }); int d = One(eng, Dain, 0), bear = One(eng, Bear, 0), first = Tokens(eng, Axe).Single(); Attach(eng, first, d); Attach(eng, One(eng, Helm, 0), d);
        OnStack(eng, Helm); LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest); int copy = Tokens(eng, Dain).Single(); Target(eng, copy); Settle(eng); int second = Tokens(eng, Axe).Single(x => x != first);
        Assert.Equal((d, copy), (Host(eng, first) ?? 0, Host(eng, second) ?? 0), "each Axe where it belongs"); Attacks(eng, 0, (copy, 1), (bear, 1)); Settle(eng); Assert.True(Has(eng, copy, Two) && !Has(eng, bear, Two), "the token's own attack trigger"); Done(eng);
    }
}
