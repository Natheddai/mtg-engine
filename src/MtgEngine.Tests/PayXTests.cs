using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>"You may pay {X}" as an ability resolves, and "put all [these] cards from among the revealed ones into your hand" (107.3f, 118.12, 701.20a; D103): Depala, Pilot Exemplar
/// from data/shapes/payx-depala.json; the "z_" cards are made up. Every scenario ends with ValidateState and replay equality (Done).</summary>
public static class PayXTests
{
    internal const string Depala = "depala_pilot_exemplar", File = "payx-depala";
    internal static string C(string id, string types, string cost, string more) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"types\":[\"" + types.Replace(" ", "\",\"") + "\"]" + (cost == "" ? "" : ",\"manaCost\":\"" + cost + "\"") + more + "}";
    internal static string Body(string subtypes, int p, int t, string more = "") => ",\"subtypes\":[\"" + subtypes.Replace(" ", "\",\"") + "\"],\"power\":" + p + ",\"toughness\":" + t + more;
    private static readonly string[] Extra =
    {
        C("z_dwarf", "Creature", "{1}", Body("Dwarf Scout", 1, 1)), C("z_ogre", "Creature", "{1}", Body("Ogre", 1, 1)), C("z_car", "Artifact", "{1}", Body("Vehicle", 2, 3)),
        C("z_both", "Artifact Creature", "{1}", Body("Dwarf Vehicle", 1, 1)),
        C("z_rock", "Artifact", "{1}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"spendOnly\":{\"cast\":{\"of\":\"spell\"}}}]}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(AuraTests.Shape(File)).All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + string.Join(",", Extra) + "]}").All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(ulong seed, int lands, params (int P, string Id)[] perms) => BoardOn(Db(), seed, new[] { lands, 0, 0 }, perms.Append((0, Depala)).ToArray(), new[] { "z_dwarf", "z_ogre", "z_car", "z_both" });
    /// <summary>The same, player 0 about to declare attackers with a Depala who may attack.</summary>
    private static GameEngine Ready(ulong seed, int lands, params (int P, string Id)[] perms) => LeaveForced.Until(Game(seed, lands, perms), e => e.Pending is DeclareAttackersRequest { PlayerIndex: 0 });

    // ------------------------------------------------------------------ playing
    private static int[] OnTop(GameEngine eng, params string[] ids)
    {
        var lib = eng.State.Players[0].Library.ToList(); var top = new List<int>();
        foreach (var id in ids) { int c = lib.First(x => O(eng, x).DefinitionId == id); lib.Remove(c); top.Add(c); }
        eng.TestFact(new LibraryShuffledEvent(0, 0, top.Concat(lib).ToImmutableArray(), eng.State.Rng.S)); return top.ToArray();
    }
    private static void Attack(GameEngine eng, int who)
    {
        LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest { PlayerIndex: 0 });
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new AttackAssignment(who, 1)))));
    }
    /// <summary>Passes until "you may pay {X}?" is asked, and answers it.</summary>
    private static void May(GameEngine eng, bool yes)
    {
        var was = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = null; try { LeaveForced.Until(eng, e => e.Pending is OptionalEffectRequest); } finally { TestHelpers.AutoOptionalUse = was; }
        var q = (OptionalEffectRequest)eng.Pending!; Assert.True(q.PlayerIndex == 0 && q.Description.Contains("pay {X}", StringComparison.Ordinal), "asked of Depala's controller: " + q.Description);
        Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, 0, yes)));
    }
    private static SubmitResult SayX(GameEngine eng, int x) => eng.SubmitDecision(new ChooseXResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, x));
    private static void PayIt(GameEngine eng)
    {
        if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, ms.PlayerIndex, ms.Suggested)));
        if (eng.Pending is AbilityManaPaymentRequest mp) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(mp.RequestId, mp.PlayerIndex, 0)));
    }
    private static int Tapped(GameEngine eng) => All(eng, "plateau", 0).Count(x => O(eng, x).Tapped);
    private static string Ids(GameEngine eng, IEnumerable<int> ids) => string.Join(" ", ids.Select(i => O(eng, i).DefinitionId).OrderBy(x => x, StringComparer.Ordinal));

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_PayX_Depala_LoadsPassesAndSaysItsText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string json = AuraTests.Shape(File), r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), r);
        string card = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
        Assert.True(oracle.Check(card, "0.45").Supported && !oracle.Check(card, "0.44").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.45\"", "\"0.44\"")).All.First().Supported, "from v0.45");
        string says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json));
        foreach (var part in new[] { "Other Dwarves you control get +1/+1", "Vehicle creatures you control get +1/+1", "Whenever Depala, Pilot Exemplar becomes tapped, you may pay {X}. If you do, reveal the top X cards of your library, put all Dwarf and Vehicle cards from among them into your hand, "
            + "then put the rest on the bottom of your library in a random order." })
            Assert.True(says.Contains(part, StringComparison.Ordinal), "says: " + part + "\n" + says);
    }

    /// <summary>What isn't exactly the shape is refused, by the loader and by the oracle.</summary>
    [MtgTest]
    public static void Test_PayX_NearMisses_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        const string pay = "{\"node\":\"pay\",\"mana\":\"{X}\",\"optional\":true}", look = "{\"node\":\"lookTop\",\"count\":{\"kind\":\"x\"},\"reveal\":true,\"take\":{\"all\":[{\"of\":\"card\",\"subtypes\":[\"Dwarf\"]}]},\"destination\":\"hand\",\"rest\":\"bottomRandom\",\"ifYouDid\":true}";
        string Card(string kind, string effects) => C("z_try", "Creature", "{1}", Body("Ogre", 1, 1, ",\"abilities\":[{" + kind + ",\"effects\":[" + effects + "]}]"));
        const string trig = "\"kind\":\"triggered\",\"trigger\":{\"on\":\"becomesTapped\",\"source\":{\"self\":true}}";
        foreach (var (card, ok) in new[] { (Card(trig, pay + "," + look), true), (Card(trig, pay + "," + look.Replace("[\"Dwarf\"]}", "[\"Dwarf\"]},{\"of\":\"card\",\"types\":[\"Land\"]}")), true), (Card(trig, look), false) /* nothing chose X */,
            (Card(trig, pay), false), (Card(trig, look + "," + pay), false), (Card(trig, pay.Replace("{X}", "{2}") + "," + look), false) /* a fixed payment chooses no X */, (Card(trig, pay.Replace(",\"optional\":true", "") + "," + look), false),
            (Card(trig, pay + "," + look.Replace(",\"ifYouDid\":true", "")), false), (Card(trig, pay.Replace("{X}", "{X}{R}") + "," + look), false), (Card(trig, pay + "," + look.Replace("\"all\"", "\"each\"")), false), (Card(trig, pay + "," + look.Replace("[{\"of\":\"card\",\"subtypes\":[\"Dwarf\"]}]", "[]")), false),
            (Card("\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}]", pay + "," + look), false) })
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + card + "]}").All.First();
            Assert.Equal(ok, d.Supported, card + ": " + d.UnsupportedReason); Assert.Equal(ok, oracle.Check(card, "0.45").Supported, "oracle: " + card);
        }
    }

    // ------------------------------------------------------------------ the two bonuses
    /// <summary>613.4c, 301.7: other Dwarves you control; a Vehicle only while it is a creature; a Dwarf Vehicle gets both.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_Bonuses()
    {
        var eng = Game(103000, 0, (0, "z_dwarf"), (0, "z_ogre"), (0, "z_car"), (0, "z_both"), (1, "z_dwarf")); (int, int) PT(string id, int p = 0) => (EffectHooks.FullPower(O(eng, One(eng, id, p)), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, One(eng, id, p)), eng.State, eng.Cards));
        Assert.Equal(((3, 3), (2, 2), (1, 1), (3, 3), (1, 1)), (PT(Depala), PT("z_dwarf"), PT("z_ogre"), PT("z_both"), PT("z_dwarf", 1)), "Depala herself, a Dwarf, an Ogre, a Dwarf Vehicle, their Dwarf");
        int car = One(eng, "z_car", 0); Assert.Equal((2, 3), PT("z_car"), "not a creature");
        eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, car, "z_car", "changeTypes", 0, 0, "", "untilEndOfTurn", null, false, seq, AddTypes: ImmutableArray.Create("Creature"), Origin: "resolution", AffectedIds: ImmutableArray.Create(car), CreatedTurn: eng.State.TurnNumber));
        Assert.Equal((3, 4), PT("z_car"), "crewed"); LeaveForced.Until(eng, e => e.State.ActivePlayer != 0); Assert.Equal((2, 3), PT("z_car"), "no longer"); Done(eng);
    }

    // ------------------------------------------------------------------ paying X
    /// <summary>107.3f, 118.12, 701.20a, 608.2c: X from 0 to what the pool and the lands pay, chosen as it resolves; the top X are shown to everybody; every Dwarf and Vehicle card among them goes to
    /// the hand together, unasked; the rest goes to the bottom. A card below the X is not touched.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_RevealsXAndTakesAll()
    {
        foreach (var (x, took) in new[] { (4, "z_both z_car z_dwarf"), (2, "z_dwarf"), (0, "") })
        {
            var eng = Ready(103001, 4); var top = OnTop(eng, "z_dwarf", "z_ogre", "z_car", "z_both", "z_dwarf"); Attack(eng, One(eng, Depala, 0)); Assert.True(O(eng, One(eng, Depala, 0)).Tapped && eng.State.Stack.Length == 1, "attacking tapped her: one trigger");
            var hand = eng.State.Players[0].Hand; int lib = eng.State.Players[0].Library.Length; int stack = eng.State.Stack[^1].StackId; May(eng, true);
            var q = (ChooseXRequest)eng.Pending!; Assert.Equal((0, 0, 4, -1, (int?)null, (int?)stack), (q.PlayerIndex, q.Least, q.Most, q.AbilityIndex, q.SpellObjectId, q.SourceStackId), "up to the four lands"); FuzzTests.ValidateState(eng);
            foreach (int bad in new[] { -1, 5 }) { int n = eng.Log.Count; Assert.True(!SayX(eng, bad).Ok && eng.Log.Count == n, "not X = " + bad); }
            int from = eng.Log.Count; Ok(SayX(eng, x)); PayIt(eng); Assert.True(eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest, "nothing more is asked: " + eng.Pending); Assert.Equal(x, Tapped(eng), "X paid");
            var now = eng.State.Players[0]; Assert.Equal(took, Ids(eng, now.Hand.Except(hand)), "every Dwarf and Vehicle card"); Assert.Equal(lib - now.Hand.Except(hand).Count(), now.Library.Length, "the rest is still in the library");
            var shown = eng.Log.Skip(from).OfType<CardsRevealedEvent>().ToList(); if (x == 0) Assert.True(shown.Count == 0, "X = 0: nothing to reveal"); else Assert.True(shown.Count == 1 && shown[0].CardIds.SequenceEqual(top.Take(x)), "the top X, once");
            if (x > 0) Assert.True(now.Library[^1] == top[1] && now.Library[0] == (x == 4 ? top[4] : top[2]), "the Ogre is on the bottom; what lay under the X is on top now");
            Done(eng);
        }
    }

    /// <summary>608.2d, 118.12: declined, nothing is paid, revealed or moved. X = 0 is a payment, of nothing (118.5); with nothing to pay with no number is asked for.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_DeclinedOrNothingToPayWith()
    {
        foreach (var (lands, yes) in new[] { (3, false), (0, true) })
        {
            var eng = Ready(103002, lands); OnTop(eng, "z_dwarf"); Attack(eng, One(eng, Depala, 0)); var hand = eng.State.Players[0].Hand; int from = eng.Log.Count; May(eng, yes);
            Assert.True(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && Tapped(eng) == 0 && eng.State.Players[0].Hand.SequenceEqual(hand) && !eng.Log.Skip(from).OfType<CardsRevealedEvent>().Any(), "nothing happened"); Done(eng);
        }
    }

    /// <summary>609.3: more than the library holds reveals all of it. 106.6: mana that only spells may spend doesn't count towards X.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_ShortLibrary_AndRestrictedMana()
    {
        var eng = Ready(103003, 3, (0, "z_rock")); int rock = One(eng, "z_rock", 0); OnTop(eng, "z_dwarf"); foreach (var id in eng.State.Players[0].Library.Skip(2).ToArray()) eng.TestMoveObject(id, Zone.Exile); int lib = eng.State.Players[0].Library.Length; Assert.Equal(2, lib, "setup");
        Attack(eng, One(eng, Depala, 0)); PassTo(eng, 0); Ok(ModesTests.Start(eng, 0, rock, 0)); May(eng, true); Assert.Equal(3, ((ChooseXRequest)eng.Pending!).Most, "the lands only");
        Ok(SayX(eng, 3)); PayIt(eng); Assert.Equal(2, eng.Log.OfType<CardsRevealedEvent>().Last().CardIds.Length, "both cards"); Assert.Equal(1, eng.State.Players[0].Library.Length, "the other card went back"); Done(eng);
    }

    /// <summary>[wotc] 2016-09-20: she has to change from untapped to tapped: attacking with vigilance, or tapping her again, does nothing.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_OnlyWhenSheBecomesTapped()
    {
        var eng = Ready(103004, 2); int d = One(eng, Depala, 0);
        eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, d, Depala, "grantKeyword", 0, 0, "", "indefinite", null, false, seq, Keyword: "vigilance", Origin: "resolution", AffectedIds: ImmutableArray.Create(d), CreatedTurn: eng.State.TurnNumber));
        Attack(eng, d); Assert.True(!O(eng, d).Tapped && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty, "vigilance"); Done(eng);
    }

    /// <summary>800.4a, 107.3f: another player leaves while X is asked and takes a land with them: the greatest X is worked out again. Depala's controller leaves: it is over.</summary>
    [MtgTest]
    public static void Test_PayX_Depala_SomeoneLeavesWhileXIsAsked()
    {
        foreach (int who in new[] { 1, 0 })
        {
            var eng = Ready(103005, 2, (1, "plateau")); int theirs = One(eng, "plateau", 1);
            eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, theirs, "plateau", "setController", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(theirs), ControllerPlayer: 0, CreatedTurn: eng.State.TurnNumber));
            Attack(eng, One(eng, Depala, 0)); May(eng, true); Assert.Equal(3, ((ChooseXRequest)eng.Pending!).Most, "a borrowed land pays too"); eng.LeavePlayer(who); FuzzTests.ValidateState(eng);
            if (who == 1) { Assert.Equal(2, ((ChooseXRequest)eng.Pending!).Most, "asked again"); Ok(SayX(eng, 2)); PayIt(eng); Assert.Equal(2, Tapped(eng), "paid"); } else Assert.True(eng.Pending is not ChooseXRequest, "not asked of anyone else");
            Done(eng);
        }
    }

    /// <summary>Without the payment being made (ablation) the tests above notice; and a second trigger while X is open can't be: one question at a time.</summary>
    [MtgTest]
    public static void Test_PayX_Ablation_NothingPaid()
    {
        var eng = Ready(103006, 3); eng.TestE8bAblation = GameEngine.E8bAblation.PayNothing; OnTop(eng, "z_dwarf"); Attack(eng, One(eng, Depala, 0)); May(eng, true); Ok(SayX(eng, 2)); PayIt(eng);
        Assert.True(eng.State.Players[0].Mana.Total == 2, "ablation: the mana stays, so \"X paid\" is a real check");
    }

    internal static GameEngine LeaveSetupPayX() { var e = Ready(103010, 3); OnTop(e, "z_dwarf", "z_car"); Attack(e, One(e, Depala, 0)); May(e, true); Assert.True(e.Pending is ChooseXRequest, "setup"); return e; }

    /// <summary>The schema step (I13): `mana` took coloured and generic symbols and now also takes {X}. "^A$" that became "^(A|B)$" is an addition; any other change of a pattern stays breaking.</summary>
    [MtgTest]
    public static void Test_PayX_SchemaDiff_APatternWithOneMoreAlternative()
    {
        static string S(string minor, string pattern) => "{\"$id\":\"x/card-dsl.v0." + minor + ".json\",\"properties\":{\"schemaVersion\":{\"pattern\":\"^0." + minor + "\"},\"mana\":{\"pattern\":" + System.Text.Json.JsonSerializer.Serialize(pattern) + "}}}";
        static bool Breaks(string a, string b) => !System.Text.Json.JsonDocument.Parse(SchemaDiff.CompareJson(S("1", a), S("2", b))).RootElement.GetProperty("compatible").GetBoolean();
        Assert.True(!Breaks("^(a|[|(])+$", "^((a|[|(])+|X)$"), "one more");
        foreach (var (a, b) in new[] { ("^a+$", "^(b+|X)$"), ("^a+$", "^a+X$"), ("^(a+|X)$", "^a+$"), ("^a|b$", "^(a|b|X)$"), ("^a+$", "^(a+|X)") }) Assert.True(Breaks(a, b), a + " -> " + b);
    }
}
