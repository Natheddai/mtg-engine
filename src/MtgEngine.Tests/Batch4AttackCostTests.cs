using System;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.42 (D77): the test agents' answers for an attack's cost (508.1h).</summary>
internal static class AttackCostBot
{
    /// <summary>The suggested sources with default halves; seeded, one time in eight the attack is taken back instead.</summary>
    internal static DecisionResponse Respond(AttackCostRequest q, Random? rng)
        => rng != null && rng.Next(8) == 0
            ? new CancelResponse(q.RequestId, q.PlayerIndex)
            : new AttackCostResponse(q.RequestId, q.PlayerIndex, q.Suggested);

    /// <summary>Declare <paramref name="asg"/>; when nothing pays its cost (508.1h, refused), declare no attack instead. Draws no
    /// random number, so a pool without attack costs plays exactly as before.</summary>
    internal static SubmitResult Declare(GameEngine eng, DeclareAttackersRequest dar, ImmutableArray<AttackAssignment> asg)
    {
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, asg));
        if (r.Ok || asg.IsEmpty || r.Rejection?.Reason.Contains("(508.1h)") != true) return r;
        return eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, dar.Suggested ?? ImmutableArray<AttackAssignment>.Empty)); // D105: only what must attack, for free
    }
}

/// <summary>Batch 4 attack costs and Phyrexian mana (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §2, review 3e69875 Q4 and
/// change 5, D77). Ghostly Prison's and Norn's Annex's attackCost (508.1d, 508.1h-j), paid in one AttackCostRequest after a
/// valid declaration; Phyrexian symbols (107.4f) in a spell's cost, paid in mana or 2 life each (119.4). Every scenario:
/// ValidateState + replay-from-log equality.</summary>
public static class Batch4AttackCostTests
{
    private const string V = Batch4DamageTests.V;
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    private static string Creature(string id, string cost, int p, int t, string abilities, string kw = "")
        => Card(id, cost, "\"Creature\"", "\"power\":" + p + ",\"toughness\":" + t + "," + kw + "\"abilities\":[" + abilities + "]");
    internal static string AttackCost(string cost) => "{\"kind\":\"static\",\"static\":\"attackCost\",\"cost\":\"" + cost + "\",\"defender\":\"you\","
        + "\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}";
    private const string AddW = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}";

    internal static readonly string Prison = Card("b4_prison", "{2}{W}", "\"Enchantment\"", "\"abilities\":[" + AttackCost("{2}") + "]");
    internal static readonly string Annex = Card("b4_annex", "{3}{W/P}{W/P}", "\"Artifact\"", "\"abilities\":[" + AttackCost("{W/P}") + "]");
    internal static readonly string Toll1 = Card("b4_toll1", "{1}", "\"Enchantment\"", "\"abilities\":[" + AttackCost("{1}") + "]");
    internal static readonly string Toll20 = Card("b4_toll20", "{1}", "\"Enchantment\"", "\"abilities\":[" + AttackCost("{20}") + "]");
    internal static readonly string VigElf = Creature("b4_vigelf", "{W}", 1, 1, AddW, "\"keywords\":[\"Vigilance\"],");
    internal static readonly string Elf = Creature("b4_elf", "{W}", 1, 1, AddW);
    internal static readonly string Bear = Creature("b4_atkbear", "{2}", 2, 2, "");
    internal static readonly string[] All = { Prison, Annex, Toll1, Toll20, VigElf, Elf, Bear };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, params (int P, string[] Perms)[] boards)
        => CostModifierTests.SetupWith(Db(), 2, seed, boards, Array.Empty<(int, string)>(), "b4_annex");
    private static int One(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner);
    private static List<int> Mine(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner).ToList();
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    private static void Done(GameEngine eng) => Batch4DamageTests.Done(eng);
    private static ImmutableArray<AttackAssignment> Atk(int def, params int[] ids) => ids.Select(i => new AttackAssignment(i, def)).ToImmutableArray();

    /// <summary>Seat 0's declaration on its next turn, its lands untapped (this turn's declaration is passed empty).</summary>
    private static DeclareAttackersRequest NextTurnDeclare(GameEngine eng)
    {
        var dar = TestHelpers.PassToDeclare(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray<AttackAssignment>.Empty)));
        return TestHelpers.PassToDeclare(eng, 0);
    }
    private static AttackCostRequest Declare(GameEngine eng, DeclareAttackersRequest dar, ImmutableArray<AttackAssignment> asg)
    {
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, asg));
        Assert.True(r.Ok, "the declaration is legal: " + r.Rejection);
        return eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked: " + eng.Pending?.GetType().Name);
    }

    // ---------------------------------------------------------------- loader, version gate, sentences
    [MtgTest]
    public static void Test_B4_AttackCost_Loader_VersionGate_Sentences()
    {
        var db = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Prison, Annex));
        var prison = db.Get("b4_prison");
        Assert.True(prison.Supported && prison.RuleStatics is { Count: 1 } && prison.RuleStatics[0].Node == "attackCost", "Ghostly Prison: one attackCost rule static");
        Assert.Equal("{2}", prison.RuleStatics![0].Cost!.ToString(), "its cost");
        Assert.True(Describe.Card(prison).Contains("Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."), "the Oracle sentence");
        var annex = db.Get("b4_annex");
        Assert.True(annex.Supported && annex.Cost is { HasPhyrexian: true }, "Norn's Annex: a Phyrexian card cost");
        Assert.True(Describe.Card(annex).Contains("pays {W/P} for each creature"), "Annex's sentence");
        string old(string c) => "{\"schemaVersion\":\"0.27\",\"cards\":[" + c + "]}";
        var p27 = DslLoader.LoadFromJson(old(Prison)).Get("b4_prison");
        Assert.True(!p27.Supported, "attackCost before 0.28: unsupported (" + p27.UnsupportedReason + ")");
        var a27 = DslLoader.LoadFromJson(old(Card("b4_annex", "{3}{W/P}{W/P}", "\"Artifact\"", "\"abilities\":[]"))).Get("b4_annex");
        Assert.True(!a27.Supported && a27.UnsupportedReason!.Contains("0.28"), "Phyrexian card cost before 0.28: unsupported (" + a27.UnsupportedReason + ")");
        var phyAct = Creature("b4_phyact", "{1}", 1, 1, "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{W/P}\"}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}");
        var pa = DslLoader.LoadFromJson(Batch4DamageTests.Doc(phyAct)).Get("b4_phyact");
        Assert.True(!pa.Supported && pa.UnsupportedReason!.Contains("107.4f"), "Phyrexian mana in an activation cost: not implemented (" + pa.UnsupportedReason + ")");
        var badDef = Card("b4_baddef", "{1}", "\"Enchantment\"", "\"abilities\":[" + AttackCost("{1}").Replace("\"defender\":\"you\"", "\"defender\":\"each\"") + "]");
        Assert.True(!DslLoader.LoadFromJson(Batch4DamageTests.Doc(badDef)).Get("b4_baddef").Supported, "defender other than 'you': refused");
    }

    // ---------------------------------------------------------------- Ghostly Prison: {2} per attacker (seat 0 has two lands)
    [MtgTest]
    public static void Test_B4_GhostlyPrison_PerAttacker()
    {
        var eng = Setup(42001, (0, new[] { "b4_atkbear", "b4_atkbear" }), (1, new[] { "b4_prison" }));
        var dar = NextTurnDeclare(eng);
        var bears = Mine(eng, "b4_atkbear", 0);
        var opt = dar.LegalAttackers.First(o => o.CreatureId == bears[0]);
        int di = opt.CanAttackPlayerIndices.IndexOf(1);
        Assert.True(opt.AttackCosts is { } ac && ac[di].ToString() == "{2}", "the option shows {2} to attack seat 1");
        var both = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, Atk(1, bears[0], bears[1])));
        Assert.True(!both.Ok && both.Rejection!.Reason.Contains("costs {4}") && both.Rejection.Reason.Contains("at most 2 mana"),
            "two attackers cost {4}, two lands pay 2: refused (" + both.Rejection?.Reason + ")");
        int mark = eng.Log.Count;
        var q = Declare(eng, (DeclareAttackersRequest)eng.Pending!, Atk(1, bears[0]));
        Assert.Equal("{2}", q.Cost.ToString(), "one attacker: {2}");
        Assert.True(!eng.Log.Skip(mark).OfType<AttackersDeclaredEvent>().Any(), "nothing committed while the payment is asked");
        Assert.Equal(2, q.Suggested.Length, "both lands suggested");
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested)));
        var tail = eng.Log.Skip(mark).ToList();
        int iDecl = tail.FindIndex(e => e is AttackersDeclaredEvent);
        Assert.True(iDecl >= 0, "the attack is declared");
        var landTaps = tail.Skip(iDecl).OfType<ObjectTappedEvent>().Count(t => t.Tapped && !bears.Contains(t.ObjectId));
        Assert.Equal(2, landTaps, "two lands tapped after the declaration (508.1g-i)");
        Assert.True(eng.State.Combat!.Attackers.Length == 1, "one bear attacks");
        Done(eng);
    }

    /// <summary>Two attack costs add up per attacker and over attackers (Norn's Annex ruling 2011-06-01): Toll {1} with two
    /// attackers is {2}.</summary>
    [MtgTest]
    public static void Test_B4_AttackCost_SumsOverAttackers()
    {
        var eng = Setup(42008, (0, new[] { "b4_atkbear", "b4_atkbear" }), (1, new[] { "b4_toll1" }));
        var dar = NextTurnDeclare(eng);
        var bears = Mine(eng, "b4_atkbear", 0);
        var q = Declare(eng, dar, Atk(1, bears[0], bears[1]));
        Assert.Equal("{2}", q.Cost.ToString(), "{1} twice");
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, q.Suggested)));
        Assert.True(eng.State.Combat!.Attackers.Length == 2, "both attack");
        Done(eng);
    }

    [MtgTest]
    public static void Test_B4_AttackCost_Unpayable_Refused_Cancel_Reposes()
    {
        var eng = Setup(42002, (0, new[] { "b4_atkbear" }), (1, new[] { "b4_toll20", "b4_prison" }));
        var dar = NextTurnDeclare(eng);
        int bear = One(eng, "b4_atkbear", 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, Atk(1, bear)));
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("(508.1h)"), "{22} can't be paid: refused (" + r.Rejection?.Reason + ")");
        Assert.True(eng.Pending is DeclareAttackersRequest, "the declaration is still asked");
        Done(eng);
        // A payable attack, asked and then taken back: the declaration is asked again and nothing happened.
        var eng2 = Setup(42003, (0, new[] { "b4_atkbear" }), (1, new[] { "b4_prison" }));
        var dar2 = NextTurnDeclare(eng2);
        int bear2 = One(eng2, "b4_atkbear", 0);
        int mark = eng2.Log.Count;
        var q = Declare(eng2, dar2, Atk(1, bear2));
        Assert.True(q.Cancelable, "the payment can be taken back");
        LeaveForced.Ok(eng2.SubmitDecision(new CancelResponse(q.RequestId, 0)));
        Assert.True(eng2.Pending is DeclareAttackersRequest { PlayerIndex: 0 }, "cancel asks the declaration again");
        Assert.True(!eng2.Log.Skip(mark).Any(e => e is AttackersDeclaredEvent or ObjectTappedEvent or ManaPoolSetEvent), "nothing was committed");
        Done(eng2);
    }

    // ---------------------------------------------------------------- Q4: a vigilant mana creature pays, a tapped attacker can't
    [MtgTest]
    public static void Test_B4_AttackCost_VigilantManaCreature_Pays()
    {
        // This turn: the lands were tapped in main phase 1, so the elves are the only mana. Toll {1} per attacker.
        var eng = Setup(42004, (0, new[] { "b4_vigelf", "b4_elf" }), (1, new[] { "b4_toll1" }));
        var dar = TestHelpers.PassToDeclare(eng, 0);
        int vig = One(eng, "b4_vigelf", 0), elf = One(eng, "b4_elf", 0);
        var q = Declare(eng, dar, Atk(1, vig));
        Assert.True(q.Options.Any(o => o.ObjectId == vig), "the vigilant attacker isn't tapped by attacking, so its mana is on offer");
        Assert.True(q.Suggested.Length == 1, "one source suggested");
        LeaveForced.Ok(eng.SubmitDecision(new CancelResponse(q.RequestId, 0)));
        // The non-vigilant elf attacking alone: it taps to attack (508.1f), so only the vigilant elf can pay.
        var dar2 = (DeclareAttackersRequest)eng.Pending!;
        var q2 = Declare(eng, dar2, Atk(1, elf));
        Assert.True(!q2.Options.Any(o => o.ObjectId == elf), "a creature tapped by the declaration can't pay (508.1f before 508.1g)");
        Assert.True(q2.Options.Any(o => o.ObjectId == vig), "the vigilant elf can");
        LeaveForced.Ok(eng.SubmitDecision(new AttackCostResponse(q2.RequestId, 0, q2.Suggested)));
        Assert.True(eng.State.Objects[vig].Tapped && eng.State.Objects[elf].Tapped, "the elf tapped to attack, the vigilant elf for mana");
        Assert.True(eng.State.Combat!.Attackers.Single().AttackerId == elf, "the elf attacks");
        Done(eng);
    }

    [MtgTest]
    public static void Test_B4_AttackCost_TappedAttackerAlone_Refused()
    {
        var eng = Setup(42005, (0, new[] { "b4_elf" }), (1, new[] { "b4_toll1" }));
        var dar = TestHelpers.PassToDeclare(eng, 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, Atk(1, One(eng, "b4_elf", 0))));
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("508.1h"), "the elf's own mana can't pay its attack: refused (" + r.Rejection?.Reason + ")");
        Done(eng);
    }

    // ---------------------------------------------------------------- Norn's Annex: {W/P} per attacker, paid with 2 life
    [MtgTest]
    public static void Test_B4_NornsAnnex_AttackPaidWithLife()
    {
        var eng = Setup(42006, (0, new[] { "b4_atkbear" }), (1, new[] { "b4_annex" }));
        var dar = NextTurnDeclare(eng);
        int bear = One(eng, "b4_atkbear", 0);
        var q = Declare(eng, dar, Atk(1, bear));
        Assert.Equal("{W/P}", q.Cost.ToString(), "{W/P} for one attacker");
        Assert.True(q.Suggested.Length == 1, "the default suggests a land for {W} (mana where the sources can pay)");
        int life = Life(eng, 0), mark = eng.Log.Count;
        var bad = eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, ImmutableArray<int>.Empty));
        Assert.True(bad.Ok, "no sources and default halves: the pool can't pay {W}, so 2 life (" + bad.Rejection + ")");
        Assert.Equal(life - 2, Life(eng, 0), "2 life paid (119.4)");
        Assert.True(!eng.Log.Skip(mark).OfType<ObjectTappedEvent>().Any(t => t.Tapped && t.ObjectId != bear), "no land tapped");
        Done(eng);
    }

    [MtgTest]
    public static void Test_B4_NornsAnnex_Cast_LifeOrMana()
    {
        var eng = Setup(42007, (0, new[] { "b4_atkbear" }));
        TestHelpers.DrawUntilHas(eng, 0, "b4_annex");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true));
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int annex = TestHelpers.HandCardOf(eng, 0, "b4_annex");
        var pr = (PriorityActionRequest)eng.Pending!;
        // At 3 life, both halves as life (4) is refused; one half as life (2) and one as mana is taken.
        eng.TestSetLife(0, 3);
        pr = (PriorityActionRequest)eng.Pending!;
        LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, annex)));
        TestHelpers.AutoHandleNonPriority(eng);
        var mr = eng.Pending as ManaPaymentRequest ?? throw new Exception("no payment step: " + eng.Pending?.GetType().Name);
        var r = eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null, ImmutableArray.Create("P", "P")));
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("4 life") && r.Rejection.Reason.Contains("119.4"), "4 life at 3: refused (" + r.Rejection?.Reason + ")");
        int mark = eng.Log.Count;
        LeaveForced.Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null, ImmutableArray.Create("W", "P"))));
        Assert.Equal(1, Life(eng, 0), "2 life paid");
        Assert.True(eng.Log.Skip(mark).OfType<LifeChangedEvent>().Any(l => l.PlayerIndex == 0 && l.NewLife == 1), "the life payment is logged");
        TestHelpers.ResolveAll(eng);
        Assert.True(Mine(eng, "b4_annex", 0).Count == 1, "Norn's Annex resolves");
        Done(eng);
    }

    // ---------------------------------------------------------------- ablation
    [MtgTest]
    public static void Test_B4_AttackCost_Ablation_NoAttackCost_Fails()
    {
        GameEngine.TestNoAttackCost = true;
        try
        {
            Test_B4_GhostlyPrison_PerAttacker();
        }
        catch (Exception ex) { Console.WriteLine("  NoAttackCost: " + ex.Message.Split('\n')[0]); return; }
        finally { GameEngine.TestNoAttackCost = false; }
        Assert.Fail("NoAttackCost: the ablated run passed");
    }
}
