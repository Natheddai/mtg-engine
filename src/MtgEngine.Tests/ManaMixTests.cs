using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Mana in any combination of colours, mana for some permanents' abilities, "remove X counters" (106.1, 106.6, 107.3a; D102): Klauth, Unrivaled Ancient and
/// Crucible of the Spirit Dragon from data/shapes/mix-*.json; the "y_" cards are made up. Every scenario ends with ValidateState and replay equality (Done).</summary>
public static class ManaMixTests
{
    /// <summary>Any answer that adds up: each mana a colour at random.</summary>
    internal static ChooseManaMixResponse AnyMix(ChooseManaMixRequest q, Random rng)
    {
        var n = new int[q.Colors.Length]; for (int i = 0; i < q.Amount; i++) n[rng.Next(n.Length)]++;
        return new(q.RequestId, q.PlayerIndex, q.Colors.Select((c, i) => new ManaAmount(c, n[i])).Where(m => m.Count > 0).ToImmutableArray());
    }

    // ------------------------------------------------------------------ cards
    internal static readonly string[] Files = { "mix-klauth", "mix-crucible-of-the-spirit-dragon" };
    private const string Klauth = "klauth_unrivaled_ancient", Crucible = "crucible_of_the_spirit_dragon", You = "{\"of\":\"player\",\"controller\":\"you\"}";
    private static string C(string id, string types, string cost, string more) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"types\":[\"" + types.Replace(" ", "\",\"") + "\"]" + (cost == "" ? "" : ",\"manaCost\":\"" + cost + "\"") + more + "}";
    private static string Body(string sub, int p, int t, string abilities) => ",\"subtypes\":[\"" + sub + "\"],\"power\":" + p + ",\"toughness\":" + t + ",\"keywords\":[\"haste\"],\"abilities\":[" + abilities + "]";
    private const string Pump = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}],\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":0,\"duration\":\"untilEndOfTurn\",\"target\":{\"self\":true}}]}";
    private const string Channel = "{\"kind\":\"activated\",\"zone\":\"graveyard\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}],\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":{\"self\":true}}]}";
    private static string Mix(string trigger, string amount, string more) => "{\"kind\":" + trigger + ",\"effects\":[{\"node\":\"addMana\",\"target\":" + You + ",\"amount\":" + amount + ",\"mix\":[\"W\",\"U\",\"B\",\"R\",\"G\"]" + more + "}]}";
    private static readonly string[] Extra =
    {
        C("y_brute", "Creature", "{2}", Body("Ogre", 3, 3, Pump)), C("y_drake", "Creature", "{1}{R}", Body("Dragon", 2, 2, Pump)), C("y_ghost", "Creature", "{3}", Body("Dragon", 1, 1, Channel)),
        C("y_tax", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"increase\",\"amount\":{\"mana\":\"{2}\"},\"affected\":{\"of\":\"spell\"}}]"),
        C("y_way", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"castForManaValue\",\"players\":\"you\",\"spells\":{\"of\":\"spell\",\"subtypes\":[\"Dragon\"]},\"duration\":\"whileSourceRemains\"}]"),
        C("y_two", "Artifact", "{1}", ",\"abilities\":[" + Mix("\"activated\",\"costs\":[{\"cost\":\"tap\"}]", "2", ",\"spendOnly\":{\"cast\":{\"of\":\"spell\"}}") + "," + Mix("\"activated\",\"costs\":[{\"cost\":\"payLife\",\"amount\":1}]", "2", ",\"spendOnly\":{\"cast\":{\"of\":\"spell\"}},\"keep\":\"untilEndOfTurn\"") + "]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.SelectMany(f => DslLoader.LoadFromJson(AuraTests.Shape(f)).All).Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + string.Join(",", Extra) + "]}").All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 0, 0, 0 }, perms, spells.Concat(new[] { "m_bear" }).ToArray());

    // ------------------------------------------------------------------ playing
    private static ManaPool Pool(GameEngine e, int p = 0) => e.State.Players[p].Mana;
    /// <summary>Until the question for the colours of the mana is asked (nobody answers it).</summary>
    private static ChooseManaMixRequest UntilMix(GameEngine eng)
    { TestHelpers.AutoAnswerManaMix = false; try { LeaveForced.Until(eng, e => e.Pending is ChooseManaMixRequest); } finally { TestHelpers.AutoAnswerManaMix = true; } return (ChooseManaMixRequest)eng.Pending!; }
    private static SubmitResult Give(GameEngine eng, params (ManaColor C, int N)[] mana)
    { var q = (ChooseManaMixRequest)eng.Pending!; return eng.SubmitDecision(new ChooseManaMixResponse(q.RequestId, q.PlayerIndex, mana.Select(m => new ManaAmount(m.C, m.N)).ToImmutableArray())); }
    private static void Attack(GameEngine eng, params int[] who)
    {
        LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest { PlayerIndex: 0 }); var q = eng.Pending!;
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(q.RequestId, 0, who.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }
    private static void Gone(GameEngine eng, int id) => eng.TestMoveObject(id, Zone.Graveyard, keepQuestion: true);
    /// <summary>The Crucible of player 0 with this many storage counters, player 0 having priority.</summary>
    private static (GameEngine, int) WithCounters(ulong seed, int counters, (int P, string Id)[] more, params string[] spells)
    { var eng = Game(seed, more.Append((0, Crucible)).ToArray(), spells); int c = One(eng, Crucible, 0); eng.TestSetCounters(c, counters, "storage"); PassTo(eng, 0); return (eng, c); }
    private static ChooseXRequest AskX(GameEngine eng, int crucible) { Ok(ModesTests.Start(eng, 0, crucible, 1)); return (ChooseXRequest)eng.Pending!; }
    private static void SayX(GameEngine eng, int x) { var q = (ChooseXRequest)eng.Pending!; Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, q.PlayerIndex, x))); }
    private static bool CanCast(GameEngine eng, string card) { int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); return eng.TestFork().SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.CastSpell, h)).Ok; }
    private static bool CanUse(GameEngine eng, int id, int ability) { PassTo(eng, 0); return ModesTests.Start(eng.TestFork(), 0, id, ability).Ok; }

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_Mix_Shapes_LoadPassCheckCardAndSayTheirText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var f in Files)
        {
            string json = AuraTests.Shape(f), r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), $"{f}: {r}");
            string card = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
            Assert.True(oracle.Check(card, "0.45").Supported, $"{f}: the oracle agrees"); Assert.True(!oracle.Check(card, "0.44").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.45\"", "\"0.44\"")).All.First().Supported, $"{f}: from v0.45");
            string says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json)); Console.WriteLine("  " + says);
            foreach (var part in f == "mix-klauth" ? new[] { "Whenever Klauth, Unrivaled Ancient attacks, add X mana in any combination of colors, where X is the total power of attacking creatures.", "Spend this mana only to cast spells.", "Until end of turn, you don't lose this mana as steps and phases end." }
                : new[] { "Put a storage counter on ", "Remove X storage counters from ", ": Add X mana in any combination of colors.", "Spend this mana only to cast Dragon spells or activate abilities of Dragons." })
                Assert.True(says.Contains(part, StringComparison.Ordinal), $"{f} says: {part}");
        }
    }

    /// <summary>What isn't exactly one of the shapes is refused by name, by the loader and by the oracle.</summary>
    [MtgTest]
    public static void Test_Mix_NearMisses_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string tap = "\"activated\",\"costs\":[{\"cost\":\"tap\"}]", rem = "\"activated\",\"costs\":[{\"cost\":\"removeCounters\",\"kind\":\"storage\",\"count\":{\"kind\":\"x\"}}]", any = ",\"spendOnly\":{\"cast\":{\"of\":\"spell\"}}";
        string One(string activate) => "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"target\":" + You + ",\"spendOnly\":{\"cast\":{\"of\":\"spell\"}" + activate + "}}]}";
        foreach (var (ability, ok) in new[] { (Mix(tap, "2", ""), true), (Mix(rem, "{\"kind\":\"x\"}", any), true), (Mix(rem.Replace("storage", "p1p1"), "{\"kind\":\"x\"}", ""), true),
            (One(",\"activate\":{\"of\":\"permanent\",\"subtypes\":[\"Dragon\"]}"), true) /* one colour, the ordinary addMana */, (One(",\"activate\":{\"of\":\"permanent\",\"controller\":\"you\"}"), false),
            (Mix(tap, "{\"kind\":\"x\"}", ""), false) /* no X chosen */, (Mix(tap, "0", ""), false), (Mix(tap, "2", "").Replace(",\"U\",\"B\",\"R\",\"G\"", ""), false), (Mix(tap, "2", "").Replace("\"U\"", "\"C\""), false), (Mix(tap, "2", "").Replace("\"U\"", "\"W\""), false),
            (Mix(rem.Replace("{\"kind\":\"x\"}", "{\"kind\":\"x\",\"plus\":1}"), "1", ""), false), (Mix(tap, "2", any.Replace("spell\"}", "spell\",\"controller\":\"you\"}")), false), (Mix(tap, "2", ",\"spendOnly\":{\"activate\":{\"of\":\"permanent\"}}"), false),
            (Mix(tap, "2", ",\"color\":\"R\""), false), (Mix(tap, "2", ",\"rider\":{\"spentOn\":{\"of\":\"spell\"}}"), false) })
        {
            string card = C("y_try", "Artifact", "{1}", ",\"abilities\":[" + ability + "]"); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + card + "]}").All.First();
            Assert.Equal(ok, d.Supported, ability + ": " + d.UnsupportedReason); Assert.Equal(ok, oracle.Check(card, "0.45").Supported, "oracle: " + ability);
        }
    }

    // ------------------------------------------------------------------ Klauth
    /// <summary>[wotc] 2021-07-23: a triggered ability that uses the stack: players can respond by removing attackers. 608.2h: X is counted as it resolves, Klauth's own power only if
    /// it still attacks. One question for all of it; what doesn't add up is refused.</summary>
    [MtgTest]
    public static void Test_Klauth_UsesTheStack_CountsAttackersAsItResolves()
    {
        foreach (var (gone, x) in new[] { ("", 7), ("y_brute", 4), (Klauth, 3) })
        {
            var eng = Game(102001, new[] { (0, Klauth), (0, "y_brute"), (0, "y_drake") }); int k = One(eng, Klauth, 0), b = One(eng, "y_brute", 0); Attack(eng, k, b); // the Drake stays home
            Assert.True(eng.State.Stack.Length == 1 && eng.Pending is PriorityActionRequest && Pool(eng).Total == 0, "on the stack, not a mana ability");
            if (gone != "") Gone(eng, gone == Klauth ? k : b);
            var q = UntilMix(eng); Assert.Equal((0, x), (q.PlayerIndex, q.Amount), "total power of attacking creatures" + gone); Assert.Equal(5, q.Colors.Length, "any colour");
            foreach (var bad in new[] { new[] { (ManaColor.Red, x - 1) }, new[] { (ManaColor.Red, x + 1) }, new[] { (ManaColor.Colorless, x) }, new[] { (ManaColor.Red, x + 1), (ManaColor.Green, -1) }, new[] { (ManaColor.Red, 1), (ManaColor.Red, x - 1) }, Array.Empty<(ManaColor, int)>() })
            { int n = eng.Log.Count; Assert.True(!Give(eng, bad).Ok && eng.Log.Count == n, "must add up, each colour once"); }
            Ok(Give(eng, (ManaColor.Blue, 1), (ManaColor.Green, x - 1))); Assert.Equal((1, x - 1, x), (Pool(eng).Tagged.Single(p => p.Color == ManaColor.Blue).Count, Pool(eng).Tagged.Single(p => p.Color == ManaColor.Green).Count, Pool(eng).Total), "that mana"); Done(eng);
        }
    }

    /// <summary>107.1b: a total below zero is 0: no mana and no question.</summary>
    [MtgTest]
    public static void Test_Klauth_BelowZero_AddsNothing()
    {
        var eng = Game(102002, new[] { (0, Klauth) }); int k = One(eng, Klauth, 0); eng.TestCreateEffect((eid, seq) => new ContinuousEffectEntry(eid, k, Klauth, "modifyPT", -6, 0, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(k), CreatedTurn: eng.State.TurnNumber)); Assert.Equal(-2, EffectHooks.FullPower(O(eng, k), eng.State, eng.Cards), "below zero"); Attack(eng, k); TestHelpers.AutoAnswerManaMix = false;
        try { LeaveForced.Until(eng, e => e.State.Stack.IsEmpty || e.Pending is ChooseManaMixRequest); } finally { TestHelpers.AutoAnswerManaMix = true; }
        Assert.True(eng.Pending is not ChooseManaMixRequest && Pool(eng).Total == 0, "nothing to choose"); Done(eng);
    }

    /// <summary>500.5, 106.6: the mana stays as steps and phases end, pays for a spell in the second main phase, never for an ability, and is gone next turn.</summary>
    [MtgTest]
    public static void Test_Klauth_ManaIsKept_SpellsOnly()
    {
        var eng = Game(102003, new[] { (0, Klauth), (0, "y_brute") }, "y_brute"); Attack(eng, One(eng, Klauth, 0)); UntilMix(eng); Ok(Give(eng, (ManaColor.Red, 4)));
        LeaveForced.Until(eng, e => e.State.Step == TurnStep.Main2 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); Assert.Equal(4, Pool(eng).Total, "kept after combat");
        Assert.True(!CanUse(eng, One(eng, "y_brute", 0), 0), "not for an ability"); int h = Put(eng, 0, "y_brute", Zone.Hand); PassTo(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null);
        Assert.Equal(2, Pool(eng).Total, "{2} paid with it"); LeaveForced.Until(eng, e => e.State.ActivePlayer != 0); Assert.Equal(0, Pool(eng).Total, "gone with the turn"); Done(eng);
    }

    /// <summary>Two piles that differ only in "kept" stay apart: one leaves with the step, the other with the turn.</summary>
    [MtgTest]
    public static void Test_Mix_KeptAndUnkeptPilesDontMerge()
    {
        var eng = Game(102004, new[] { (0, "y_two") }); int two = One(eng, "y_two", 0); PassTo(eng, 0);
        foreach (int a in new[] { 0, 1 }) { Ok(ModesTests.Start(eng, 0, two, a)); Ok(Give(eng, (ManaColor.Red, 2))); }
        Assert.Equal(4, Pool(eng).Total, "both"); LeaveForced.Until(eng, e => e.State.Step == TurnStep.Main2); Assert.Equal(2, Pool(eng).Total, "only the kept pile"); Done(eng);
    }

    // ------------------------------------------------------------------ Crucible of the Spirit Dragon
    /// <summary>605.1a, 107.3a, 602.2b: a mana ability; X is at most the counters on it and may be 0; cancelling leaves no trace; exactly X counters go.</summary>
    [MtgTest]
    public static void Test_Crucible_XCountersForXMana()
    {
        foreach (int x in new[] { 0, 1, 3 })
        {
            var (eng, c) = WithCounters(102010, 3, Array.Empty<(int, string)>()); var q = AskX(eng, c); Assert.Equal((0, 3), (q.Least, q.Most), "up to the counters");
            Assert.True(!eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, 4)).Ok, "4 is too many"); var f = eng.TestFork(); Ok(f.SubmitDecision(new CancelResponse(q.RequestId, 0))); Assert.True(!O(f, c).Tapped && NamedCounters.CountOf(O(f, c), "storage") == 3, "cancelled");
            SayX(eng, x); Assert.True(O(eng, c).Tapped && eng.State.Stack.IsEmpty && NamedCounters.CountOf(O(eng, c), "storage") == 3 - x, "paid; no stack");
            if (x == 0) Assert.True(eng.Pending is PriorityActionRequest, "no mana, nothing to choose"); else Ok(Give(eng, x == 1 ? new[] { (ManaColor.White, 1) } : new[] { (ManaColor.White, 1), (ManaColor.Black, 2) }));
            Assert.Equal(x, Pool(eng).Total, "X mana"); if (x > 0) { LeaveForced.Until(eng, e => e.State.Step != TurnStep.Main1); Assert.Equal(0, Pool(eng).Total, "it empties as usual"); } Done(eng);
        }
        var (e2, c2) = WithCounters(102011, 0, Array.Empty<(int, string)>()); Assert.Equal(0, AskX(e2, c2).Most, "no counters: X = 0"); SayX(e2, 0); Done(e2);
    }
    /// <summary>The other two abilities: {C}, and {1}, {T}: a storage counter, on the stack.</summary>
    [MtgTest]
    public static void Test_Crucible_StoresCounters()
    {
        var (eng, c) = WithCounters(102012, 1, Array.Empty<(int, string)>()); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 1)); ModesTests.Say(eng, ModesTests.Start(eng, 0, c, 0), null, null);
        Assert.Equal(1, eng.State.Stack.Length, "not a mana ability"); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty); Assert.Equal(2, NamedCounters.CountOf(O(eng, c), "storage"), "one more"); Done(eng);
    }

    /// <summary>[wotc] 2014-11-24: the mana pays for Dragon spells, alternative and additional costs too, and for abilities of a Dragon on the battlefield, not of a Dragon anywhere else.</summary>
    [MtgTest]
    public static void Test_Crucible_DragonsOnly()
    {
        GameEngine Rich(ulong seed, params (int, string)[] more) { var (e, c) = WithCounters(seed, 4, more, "y_drake", "y_brute", "y_ghost"); AskX(e, c); SayX(e, 4); Ok(Give(e, (ManaColor.Red, 4))); return e; }
        var eng = Rich(102020, (0, "y_drake"), (0, "y_brute")); Assert.True(CanCast(eng, "y_drake") && !CanCast(eng, "y_brute"), "Dragon spells"); Assert.True(CanUse(eng, One(eng, "y_drake", 0), 0) && !CanUse(eng, One(eng, "y_brute", 0), 0), "abilities of Dragons");
        int ghost = Put(eng, 0, "y_ghost", Zone.Graveyard); Assert.True(!CanUse(eng, ghost, 0), "a Dragon card in the graveyard"); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Colorless, 2)); Assert.True(CanUse(eng, ghost, 0), "with other mana it can");
        int d = One(eng, "y_drake", 0); PassTo(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, d, 0), null, null); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty); Assert.Equal(4, Pool(eng).Total, "{2} of six"); Done(eng);
        eng = Rich(102021, (1, "y_tax")); int h = Put(eng, 0, "y_drake", Zone.Hand); PassTo(eng, 0); ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null); Assert.Equal(0, Pool(eng).Total, "{1}{R} and {2} more"); Done(eng);
        eng = Rich(102022, (0, "y_way")); h = Put(eng, 0, "y_ghost", Zone.Hand); PassTo(eng, 0); CastWaysTests.Pay = "manaValue"; try { ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null); } finally { CastWaysTests.Pay = null; } Assert.Equal(1, Pool(eng).Total, "an alternative cost of three"); Done(eng);
    }

    /// <summary>106.6: the restriction is what keeps the mana from the Ogre; without it (ablation) it pays.</summary>
    [MtgTest]
    public static void Test_Crucible_Ablation_NoRestriction()
    {
        var was = GameEngine.TestManaTagAblation; GameEngine.TestManaTagAblation = GameEngine.ManaTagAblation.IgnoreRestriction;
        try { B1ProtectionTests.Fails(Test_Crucible_DragonsOnly, "no restriction"); B1ProtectionTests.Fails(Test_Klauth_ManaIsKept_SpellsOnly, "no restriction"); } finally { GameEngine.TestManaTagAblation = was; }
    }

    internal static GameEngine LeaveSetupMix() { var e = Game(102030, new[] { (0, Klauth), (0, "y_brute") }); Attack(e, One(e, Klauth, 0), One(e, "y_brute", 0)); UntilMix(e); return e; }
    internal static GameEngine LeaveSetupAbilityMix() { var (e, c) = WithCounters(102031, 3, Array.Empty<(int, string)>()); AskX(e, c); SayX(e, 3); return e; }
}
