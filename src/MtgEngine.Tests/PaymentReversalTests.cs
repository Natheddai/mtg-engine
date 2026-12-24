// Convoke and payments that come up short (D97, D98): the convoke review's probes (mtg-reviewer notes/convoke-review-probes.cs.txt), then what is taken back (734.1).
using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using MtgEngine;
using static MtgEngine.GameEngine; using static MtgEngine.Tests.ModesTests; using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;
public static class PaymentReversalTests
{
    const string You = "{\"of\":\"player\",\"controller\":\"you\"}", Cv = ",\"keywords\":[\"convoke\"]", Tap = "{\"cost\":\"tap\"}", Sac = "{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}";
    static string Gain(string n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    static string Makes(string color, string costs, string more = "") => "{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[{\"node\":\"addMana\",\"color\":\"" + color + "\",\"target\":" + You + more + "}]}";
    static string Shot(string id, string cost, string kw = Cv) => C(id, "Instant", kw + Sp("\"targets\":\"none\",\"effects\":[" + Gain("3") + "]"), cost);
    static string Body(string id, string cost, string more = "") => C(id, "Creature", ",\"power\":1,\"toughness\":3" + more, cost);
    static readonly string[] Cards = {
        Body("r_w","{W}"), Body("r_g","{G}"), Body("r_none","{0}"), Body("r_wg","{W}{G}"),
        C("r_petal","Artifact",",\"abilities\":["+Makes("R",Sac)+"]"),
        Body("r_spawn","{0}",",\"abilities\":["+Makes("C",Sac)+"]"),
        Body("r_dork","{W}",",\"keywords\":[\"haste\"],\"abilities\":["+Makes("G",Tap)+"]"),
        C("r_cradle","Artifact",",\"abilities\":["+Makes("G",Tap,",\"orColors\":[\"R\"],\"amount\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}")+"]"),
        C("r_ring","Artifact",",\"abilities\":["+Makes("C",Tap,",\"amount\":2")+"]"),
        C("r_brass","Artifact",",\"abilities\":["+Makes("W",Tap,",\"orColors\":[\"U\",\"B\",\"R\",\"G\"]")+"]"),
        C("r_plate","Artifact",",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"static\",\"static\":\"changeTypes\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"addTypes\":[\"Artifact\"],\"duration\":\"whileSourceRemains\"},{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]},"+Makes("R",Sac)+"]"),
        Shot("r_three","{3}"), Shot("r_g3","{3}{G}",""), Shot("r_imp","{1}{R}",",\"keywords\":[\"improvise\"]"), Shot("r_plain","{2}",""),
    };
    static CardDatabase? _db; static CardDatabase Db(params string[] more) { if (_db != null && more.Length == 0) return _db; var all = DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", Cards.Concat(more)) + "]}").All) { Assert.True(d.Supported, $"setup: {d.Id}: {d.UnsupportedReason}"); all[d.Id] = d; }
        var db = new CardDatabase(all.Values); if (more.Length == 0) _db = db; return db; }
    static GameEngine Game(ulong seed, (int, string)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 0, 0, 0 }, perms, spells);
    static GameEngine Announce(GameEngine eng, string card) { int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Ok(Start(eng, 0, h, -1)); return eng; }
    static ManaSourcesRequest Asked(GameEngine e) => e.Pending as ManaSourcesRequest ?? throw new Exception("asked " + e.Pending?.GetType().Name);
    static SubmitResult Answer(GameEngine eng, int[] src, params int[] taps) { var q = Asked(eng); return eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, q.PlayerIndex, src.Select(s => q.Options.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray()) { Convoke = taps.Select(t => q.Convoke!.Value.ToList().FindIndex(o => o.ObjectId == t)).ToImmutableArray() }); }
    static void Rest(GameEngine eng) { if (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, m.PlayerIndex, null))); }
    static void Suggested(GameEngine eng) { var q = Asked(eng); Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, q.PlayerIndex, q.Suggested) { Convoke = q.SuggestedConvoke })); Rest(eng); }
    static bool OnStack(GameEngine eng, string id) => eng.State.Stack.Any(i => i.Kind == StackItemKind.Spell && i.DefinitionId == id);

    // A: the owner of a staged borrowed creature leaves at the LAST payment step (ManaPaymentRequest)
    [MtgTest] public static void Test_Rv_A_LeaveAtPaymentStep()
    {
        foreach (bool still in new[] { true, false })
        {
            var eng = Game(7000, new[] { (0, "r_w"), (0, "r_w"), (1, "r_g"), (0, "m_steal") }.Concat(still ? new[] { (0, "plateau"), (0, "plateau") } : Array.Empty<(int, string)>()).ToArray(), "r_three");
            int big = One(eng, "r_g", 1); PassTo(eng, 0); Say(eng, Start(eng, 0, One(eng, "m_steal", 0), 0), null, null, big); TestHelpers.ResolveAll(eng); Announce(eng, "r_three");
            var w = All(eng, "r_w", 0); Ok(Answer(eng, Array.Empty<int>(), w[0], w[1], big)); Assert.True(eng.Pending is ManaPaymentRequest, "payment step, " + eng.Pending?.GetType().Name);
            eng.LeavePlayer(1); FuzzTests.ValidateState(eng);
            if (still) { Assert.True(eng.Pending is ManaSourcesRequest, "asked again: " + eng.Pending?.GetType().Name); Suggested(eng); Assert.True(OnStack(eng, "r_three"), "cast"); }
            else { Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 } && !OnStack(eng, "r_three") && w.All(x => !O(eng, x).Tapped), "taken back: " + eng.Pending?.GetType().Name); }
            Done(eng);
        }
        // a bystander leaves: the question stays valid
        var e2 = Game(7001, new[] { (0, "r_w"), (0, "r_w"), (0, "r_w") }, "r_three"); PassTo(e2, 0); Announce(e2, "r_three"); var ws = All(e2, "r_w", 0); Ok(Answer(e2, Array.Empty<int>(), ws.ToArray())); e2.LeavePlayer(2); FuzzTests.ValidateState(e2); Assert.True(e2.Pending is ManaPaymentRequest, "still the payment"); Rest(e2); Assert.True(OnStack(e2, "r_three") && ws.All(x => O(e2, x).Tapped), "cast"); Done(e2);
        // the caster leaves at the payment step
        e2 = Game(7002, new[] { (0, "r_w"), (0, "r_w"), (0, "r_w") }, "r_three"); PassTo(e2, 0); Announce(e2, "r_three"); Ok(Answer(e2, Array.Empty<int>(), All(e2, "r_w", 0).ToArray())); e2.LeavePlayer(0); FuzzTests.ValidateState(e2); Assert.False(OnStack(e2, "r_three"), "dropped"); Done(e2);
    }
    // A2: the caster leaves while the sacrificed source waits on a 616.1 order
    [MtgTest] public static void Test_Rv_A2_CasterLeavesDuringSacrifice()
    {
        foreach (int who in new[] { 0, 2 }) {
        var eng = Game(7003, new[] { (0, "r_petal"), (0, "r_w"), (0, "r_w"), (1, "w_void"), (1, "w_void2") }, "r_three"); PassTo(eng, 0); Announce(eng, "r_three"); Ok(Answer(eng, new[] { One(eng, "r_petal", 0) }, All(eng, "r_w", 0).ToArray())); Rest(eng);
        Assert.True(eng.Pending is ReplacementOrderRequest, "waits: " + eng.Pending?.GetType().Name); eng.LeavePlayer(who); FuzzTests.ValidateState(eng);
        if (eng.Pending is ReplacementOrderRequest o) Ok(eng.SubmitDecision(new ReplacementOrderResponse(o.RequestId, o.PlayerIndex, o.CandidateReplacementIds)));
        FuzzTests.ValidateState(eng); Console.WriteLine($"  leaver {who}: pending {eng.Pending?.GetType().Name} p{eng.Pending?.PlayerIndex}, on stack {OnStack(eng, "r_three")}"); Assert.Equal(who == 2, OnStack(eng, "r_three"), "cast only if the caster is there"); Done(eng); }
    }
    // B: the staged permanent changes through the sacrifice of a mana source (improvise: an artifact only while the Equipment is there)
    [MtgTest] public static void Test_Rv_B_StagedPermanentChangesThroughSacrifice()
    {
        var eng = Game(7010, new[] { (0, "r_w"), (0, "r_plate") }, "r_imp"); int w = One(eng, "r_w", 0), pl = One(eng, "r_plate", 0); eng.TestFact(new AttachedEvent(0, pl, null, new Target(TargetType.Permanent, w), "test", null)); PassTo(eng, 0); Assert.True(EffectHooks.DerivedTypes(O(eng, w), eng.State, eng.Cards).types.Contains("Artifact"), "setup");
        Announce(eng, "r_imp"); var q = Asked(eng); Console.WriteLine($"  suggested sources {q.Suggested.Length}, taps {string.Join(",", q.SuggestedConvoke!.Value.Select(i => q.Convoke!.Value[i].ObjectId == w ? "creature" : "plate"))}");
        Ok(Answer(eng, new[] { pl }, w)); Rest(eng); FuzzTests.ValidateState(eng);
        Assert.True(!OnStack(eng, "r_imp") && !O(eng, w).Tapped && eng.State.Players[0].Mana.Total == 1 && eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "taken back, {R} kept: " + eng.Pending?.GetType().Name); Done(eng);
    }
    // C: a counted source ("{T}: add {G} for each creature you control") used after a creature was sacrificed for mana makes less than the answer was checked with.
    // The cast is taken back, the mana stays (601.2h, 734.1).
    [MtgTest] public static void Test_Rv_C_CountDropsWhilePaying()
    {
        foreach (bool spawnFirst in new[] { false, true })
        {
            var eng = Game(7020, new[] { (0, "r_cradle"), (0, "r_spawn"), (0, "r_w"), (0, "r_w") }, "r_g3"); PassTo(eng, 0); Announce(eng, "r_g3"); int cr = One(eng, "r_cradle", 0), sp = One(eng, "r_spawn", 0);
            Ok(eng.SubmitDecision(new ManaSourcesResponse(eng.Pending!.RequestId, 0, (spawnFirst ? new[] { sp, cr } : new[] { cr, sp }).Select(s => Asked(eng).Options.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray()))); Rest(eng);
            Assert.Equal((!spawnFirst, spawnFirst ? 3 : 0), (OnStack(eng, "r_g3"), eng.State.Players[0].Mana.Total), $"spawn first {spawnFirst}"); Done(eng);
        }
    }
    // ------------------------------------------------------------------ the other payments (D98): the same board, {4} where three creatures' mana and a Spawn were counted on
    private static readonly string Foe = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static readonly string[] Payers = {
        C("r_gun","Artifact",",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}],\"limit\":\"oncePerTurn\",\"effects\":[{\"node\":\"destroy\",\"target\":" + Foe + "}]}]"),
        C("r_prison","Enchantment",",\"abilities\":[" + Batch4AttackCostTests.AttackCost("{4}") + "]"),
        Body("r_hasty","{W}",",\"keywords\":[\"haste\"]"),
        Body("r_ward4","{0}",",\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}]}]"),
        Body("r_tally","{0}",",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[" + Gain("5") + "]},{\"kind\":\"triggered\",\"trigger\":{\"on\":\"becomesTapped\",\"source\":{\"self\":true}},\"effects\":[" + Gain("7") + "]}]"),
    };
    private static CardDatabase? _pay; private static CardDatabase PayDb => _pay ??= Db(Payers);
    private static ImmutableArray<int> Pick(ImmutableArray<ManaSourceOption> of, params int[] ids) => ids.Select(s => of.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray();
    private static void Throws(Action a, string what) { bool threw = false; try { a(); } catch (InvalidOperationException e) when (e.Message.Contains("unpayable at commit")) { threw = true; } Assert.True(threw, what); }

    // An activation is taken back: off the stack, the ward trigger it caused gone, not this turn's one use; it can be activated again (602.2b, 734.1).
    [MtgTest] public static void Test_Rv_ActivationTakenBack()
    {
        foreach (int mode in new[] { 0, 1, 2 }) // Spawn last; Spawn first; Spawn first, ablation
        {
            var eng = BoardOn(PayDb, 7070, new[] { 0, 0, 0 }, new[] { (0, "r_cradle"), (0, "r_spawn"), (0, "r_w"), (0, "r_w"), (0, "r_gun"), (1, "r_ward4") }, Array.Empty<string>()); PassTo(eng, 0);
            int gun = One(eng, "r_gun", 0), cr = One(eng, "r_cradle", 0), sp = One(eng, "r_spawn", 0), foe = One(eng, "r_ward4", 1); eng.TestShortPaymentThrows = mode == 2;
            Ok(Start(eng, 0, gun, 0)); Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, foe)))));
            var q = Asked(eng); var answer = new ManaSourcesResponse(q.RequestId, 0, mode == 0 ? Pick(q.Options, cr, sp) : Pick(q.Options, sp, cr));
            if (mode == 2) { Throws(() => eng.SubmitDecision(answer), "ablation: thrown"); continue; }
            Ok(eng.SubmitDecision(answer)); FuzzTests.ValidateState(eng);
            if (mode == 0) { Assert.True(eng.State.Stack.Any(i => i.Kind == StackItemKind.TriggeredAbility) && eng.State.Stack.Any(i => i.Kind == StackItemKind.ActivatedAbility), "activated, and ward triggered"); Done(eng); continue; }
            Assert.True(eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty && eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "taken back, no ward trigger: " + eng.Pending?.GetType().Name);
            Assert.Equal((3, false), (eng.State.Players[0].Mana.Total, O(eng, gun).Tapped), "the mana stays"); Assert.True(eng.State.ActivationsThisTurn == null, "not this turn's use");
            eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Green, 1)); Ok(Start(eng, 0, gun, 0)); Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, foe)))));
            Assert.True(eng.State.Stack.Any(i => i.Kind == StackItemKind.ActivatedAbility), "activated again"); Done(eng);
        }
    }

    // An attack is taken back and declared again: the attackers untapped, "attacks" and "becomes tapped" didn't trigger (508.1, 734.1).
    [MtgTest] public static void Test_Rv_AttackDeclaredAgain()
    {
        foreach (int mode in new[] { 0, 1, 2 })
        {
            var eng = BoardOn(PayDb, 7071, new[] { 0, 0, 0 }, new[] { (0, "r_cradle"), (0, "r_spawn"), (0, "r_w"), (0, "r_tally"), (1, "r_prison") }, Array.Empty<string>());
            int cr = One(eng, "r_cradle", 0), sp = One(eng, "r_spawn", 0), at = One(eng, "r_tally", 0); eng.TestShortPaymentThrows = mode == 2;
            var dar = TestHelpers.PassToDeclare(eng, 0); int life = eng.State.Players[0].Life, last = O(eng, at).AttackedTurn; var atk = ImmutableArray.Create(new AttackAssignment(at, 1));
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, atk))); var q = (AttackCostRequest)eng.Pending!;
            var answer = new AttackCostResponse(q.RequestId, 0, mode == 0 ? Pick(q.Options, cr, sp) : Pick(q.Options, sp, cr));
            if (mode == 2) { Throws(() => eng.SubmitDecision(answer), "ablation: thrown"); continue; }
            Ok(eng.SubmitDecision(answer)); FuzzTests.ValidateState(eng);
            if (mode == 0) { Assert.True(O(eng, at).Tapped && eng.State.Combat!.Attackers.Length == 1, "attacks"); TestHelpers.FinishCombat(eng); Assert.Equal(life + 12, eng.State.Players[0].Life, "both triggers"); Done(eng); continue; }
            Assert.True(eng.Pending is DeclareAttackersRequest { PlayerIndex: 0 } && eng.State.Combat == null, "asked again: " + eng.Pending?.GetType().Name);
            Assert.Equal((false, last, 0, 3), (O(eng, at).Tapped, O(eng, at).AttackedTurn, eng.State.QueuedTriggers.Length, eng.State.Players[0].Mana.Total), "as before, the mana made stays");
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(eng.Pending!.RequestId, 0, ImmutableArray<AttackAssignment>.Empty))); TestHelpers.ResolveAll(eng); Assert.Equal(life, eng.State.Players[0].Life, "nothing triggered"); Done(eng);
        }
    }

    // A payment on resolution counts as not paid (118.12): ward {4} counters the spell.
    [MtgTest] public static void Test_Rv_ResolutionPaymentNotPaid()
    {
        foreach (int mode in new[] { 0, 1, 2 })
        {
            var eng = BoardOn(PayDb, 7072, new[] { 0, 0, 0 }, new[] { (0, "r_cradle"), (0, "r_spawn"), (0, "r_w"), (0, "r_w"), (1, "r_ward4") }, new[] { "w_kill" });
            int cr = One(eng, "r_cradle", 0), sp = One(eng, "r_spawn", 0), foe = One(eng, "r_ward4", 1); eng.TestShortPaymentThrows = mode == 2;
            int h = Put(eng, 0, "w_kill", Zone.Hand); PassTo(eng, 0); Say(eng, Start(eng, 0, h, -1), null, null, foe);
            for (int i = 0; i < 9 && eng.Pending is PriorityActionRequest p; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            Ok(eng.SubmitDecision(new OptionalEffectResponse(((OptionalEffectRequest)eng.Pending!).RequestId, 0, true)));
            var q = Asked(eng); var answer = new ManaSourcesResponse(q.RequestId, 0, mode == 0 ? Pick(q.Options, cr, sp) : Pick(q.Options, sp, cr));
            if (mode == 2) { Throws(() => eng.SubmitDecision(answer), "ablation: thrown"); continue; }
            Ok(eng.SubmitDecision(answer)); FuzzTests.ValidateState(eng); TestHelpers.ResolveAll(eng);
            Assert.Equal(mode == 1, OnBf(eng, foe), "the creature survives when ward isn't paid"); Done(eng);
        }
    }

    // Someone leaves while a sacrificed source waits on a 616.1 order: the payer (nothing goes on), or the owner of the borrowed source still to be used (taken back).
    [MtgTest] public static void Test_Rv_LeaveWhilePaying()
    {
        foreach (string what in new[] { "activation", "attack" }) foreach (int who in new[] { 0, 1, 2 })
        {
            var eng = BoardOn(PayDb, 7073, new[] { 0, 0, 0 }, new[] { (0, "r_petal"), (1, "r_dork"), (0, "r_hasty"), (0, "r_ring"), (0, "r_gun"), (0, "m_steal"), (2, "r_prison"), (2, "w_void"), (2, "w_void2") }, Array.Empty<string>());
            int dork = One(eng, "r_dork", 1), petal = One(eng, "r_petal", 0), ring = One(eng, "r_ring", 0), gun = One(eng, "r_gun", 0), w = One(eng, "r_hasty", 0);
            PassTo(eng, 0); Say(eng, Start(eng, 0, One(eng, "m_steal", 0), 0), null, null, dork); TestHelpers.ResolveAll(eng); Assert.Equal(0, EffectHooks.DerivedController(O(eng, dork), eng.State, eng.Cards), "setup: borrowed");
            SubmitResult r;
            if (what == "activation") { PassTo(eng, 0); Ok(Start(eng, 0, gun, 0)); if (eng.Pending is AbilityTargetsRequest) Ok(eng.SubmitDecision(new AbilityTargetsResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, w))))); var q = Asked(eng); r = eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, Pick(q.Options, petal, dork, ring))); }
            else { var dar = TestHelpers.PassToDeclare(eng, 0); Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(w, 2))))); var q = (AttackCostRequest)eng.Pending!; r = eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, Pick(q.Options, petal, dork, ring))); }
            Ok(r); Assert.True(eng.Pending is ReplacementOrderRequest, $"{what} {who}: waits, {eng.Pending?.GetType().Name}"); eng.LeavePlayer(who); FuzzTests.ValidateState(eng);
            if (eng.Pending is ReplacementOrderRequest o) Ok(eng.SubmitDecision(new ReplacementOrderResponse(o.RequestId, o.PlayerIndex, o.CandidateReplacementIds)));
            FuzzTests.ValidateState(eng);
            if (who == 1 && what == "activation") Assert.True(eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "taken back");
            if (who == 1 && what == "attack") Assert.True(eng.Pending is DeclareAttackersRequest && !O(eng, w).Tapped, "declared again: " + eng.Pending?.GetType().Name);
            if (who == 2 && what == "activation") Assert.True(eng.State.Stack.Length == 1, "paid: a bystander left");
            Done(eng);
        }
    }

    // E: a blocker tapped for convoke still blocks and deals its damage
    [MtgTest] public static void Test_Rv_E_BlockerConvokes()
    {
        var eng = Game(7040, new[] { (1, "r_w"), (0, "r_g"), (0, "r_w"), (0, "r_none") }, "r_three"); int att = One(eng, "r_w", 1), bl = One(eng, "r_g", 0), h = Put(eng, 0, "r_three", Zone.Hand);
        var dar = TestHelpers.PassToDeclare(eng, 1); Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 1, ImmutableArray.Create(new AttackAssignment(att, 0)))));
        for (int i = 0; i < 20 && eng.Pending is not DeclareBlockersRequest; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)));
        var db = (DeclareBlockersRequest)eng.Pending!; Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, 0, ImmutableArray.Create(new BlockAssignment(bl, att))))); PassTo(eng, 0);
        Ok(Start(eng, 0, h, -1)); Ok(Answer(eng, Array.Empty<int>(), bl, One(eng, "r_w", 0), One(eng, "r_none", 0))); Rest(eng); Assert.True(O(eng, bl).Tapped && eng.State.Combat!.Blockers.Any(b => b.BlockerId == bl), "still blocking");
        TestHelpers.FinishCombat(eng); Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == bl && d.RecipientObjectId == att) && !eng.Log.OfType<DamageDealtEvent>().Any(d => d.RecipientPlayerIndex == 0), "deals damage, stays a blocker"); Done(eng);
    }
    // F: a commander an opponent controls is still yours (the builder's test checks it only if the mana is still there)
    [MtgTest] public static void Test_Rv_F_StolenCommander_PathScries()
    {
        string path = System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/convoke-path-of-ancestry.json"));
        var db = new CardDatabase(Db().All.Concat(DslLoader.LoadFromJson(path).All).Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + C("r_boss","Creature",",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"W\"],\"subtypes\":[\"Samurai\"],\"power\":2,\"toughness\":5","{W}") + "," + Body("r_sam","{1}",",\"subtypes\":[\"Samurai\"]") + "]}").All));
        foreach (bool gone in new[] { false, true }) {
        var eng = BoardOn(db, 7050, new[] { 0, 0, 0 }, new[] { (0, "path_of_ancestry"), (1, "m_steal") }, new[] { "r_sam" }, new List<List<string>> { new() { "r_boss" }, new(), new() });
        eng.TestMoveObject(eng.State.Command.Single(), gone ? Zone.Graveyard : Zone.Battlefield); if (eng.Pending is CommanderZoneChoiceRequest cz) Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(cz.RequestId, cz.PlayerIndex, false))); if (!gone) { int boss = One(eng, "r_boss", 0); PassTo(eng, 1); Say(eng, Start(eng, 1, One(eng, "m_steal", 1), 0), null, null, boss); TestHelpers.ResolveAll(eng); Assert.Equal(1, EffectHooks.DerivedController(O(eng, boss), eng.State, eng.Cards), "stolen"); }
        PassTo(eng, 0); eng.TestFact(new ObjectTappedEvent(0, One(eng, "path_of_ancestry", 0), false)); Announce(eng, "r_sam"); if (eng.Pending is ManaSourcesRequest) Suggested(eng); else Rest(eng);
        Assert.Equal(1, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "path_of_ancestry"), "scry, gone " + gone); Done(eng); }
    }
    // H: Book is an artifact type (205.3g). With Codie, Vociferous Codex (Book Construct) as commander, Living Library (Book Illusion) shares no creature type: no scry.
    [MtgTest] public static void Test_Rv_H_BookIsNoCreatureType()
    {
        string path = System.IO.File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/convoke-path-of-ancestry.json"));
        var db = new CardDatabase(Db().All.Concat(DslLoader.LoadFromJson(path).All).Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + C("r_codie","Artifact Creature",",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"W\"],\"subtypes\":[\"Book\",\"Construct\"],\"power\":1,\"toughness\":4","{3}") + "," + C("r_library","Artifact Creature",",\"subtypes\":[\"Book\",\"Illusion\"],\"power\":1,\"toughness\":1","{1}") + "]}").All));
        var eng = BoardOn(db, 7060, new[] { 0, 0, 0 }, new[] { (0, "path_of_ancestry") }, new[] { "r_library" }, new List<List<string>> { new() { "r_codie" }, new(), new() });
        PassTo(eng, 0); eng.TestFact(new ObjectTappedEvent(0, One(eng, "path_of_ancestry", 0), false)); Announce(eng, "r_library"); if (eng.Pending is ManaSourcesRequest) Suggested(eng); else Rest(eng);
        Assert.Equal(0, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == "path_of_ancestry"), "no shared creature type"); Done(eng);
    }
    // G: random boards: affordable iff an independent search pays; the suggestion is always accepted and the cast goes through
    [MtgTest] public static void Test_Rv_G_RandomPayments()
    {
        var rng = new Random(4242); string[] kinds = { "r_w", "r_g", "r_none", "r_wg", "r_dork", "r_petal", "r_spawn", "r_ring", "r_brass", "plateau" };
        string[] costs = { "{2}", "{W}{W}", "{1}{G}", "{3}{G}", "{2}{C}", "{W/G}{W/U}", "{2/W}{G}", "{1}{W}{G}", "{4}", "{G/P}{1}", "{2}{W}{W}", "{W/G}{2/W}{1}", "{1}{G}{G}", "{C}{C}", "{5}", "{R}{W}{1}" };
        var shots = costs.SelectMany((c, i) => new[] { Shot("q" + i, c), Shot("i" + i, c, ",\"keywords\":[\"improvise\"]") }).ToArray(); var db = Db(shots); int skipped = 0, yes = 0, no = 0, bad = 0, tapsUsed = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
        for (; n < 1500 && clock.Elapsed.TotalSeconds < 45; n++)
        {
            try {
            int k = 1 + rng.Next(5); var perms = Enumerable.Range(0, k).Select(_ => (0, kinds[rng.Next(kinds.Length)])).ToArray(); int ci = rng.Next(costs.Length); bool imp = rng.Next(4) == 0; string card = (imp ? "i" : "q") + ci;
            var eng = BoardOn(db, (ulong)(8000 + n), new[] { 0, 0 }, perms, new[] { card }); PassTo(eng, 0); int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0);
            eng.TestFact(new ManaAddedEvent(0, 0, (ManaColor)rng.Next(6), rng.Next(3))); int life = eng.State.Players[0].Life;
            // independent search
            var units = perms.Select(p => Uses(p.Item2, imp)).ToList(); var pool = new int[6]; for (int c = 0; c < 6; c++) pool[c] = eng.State.Players[0].Mana.ForColor((ManaColor)c);
            bool can = Search(units, 0, pool, new List<int>(), Syms(costs[ci]));
            var off = ((PriorityActionRequest)eng.Pending!).Available.SingleOrDefault(a => a.CardObjectId == h && a.Type == PriorityActionType.CastSpell) ?? throw new Exception($"no offer: board {string.Join(",", perms.Select(p => p.Item2))} {card} {costs[ci]} sup={db.Get(card).Supported} step {eng.State.Step} zone {eng.State.Objects[h].Zone}");
            var st = Start(eng, 0, h, -1); string what = $"#{n} {card} {costs[ci]} board {string.Join(",", perms.Select(p => p.Item2))} pool {string.Join("", pool)}";
            if (off.Affordable != can || st.Ok != can) { bad++; Console.WriteLine($"  MISMATCH {what}: search {can}, offer {off.Affordable}, start {st.Ok}"); continue; }
            if (!can) { no++; continue; } yes++;
            try { if (eng.Pending is ManaSourcesRequest q) { tapsUsed += q.SuggestedConvoke?.Length ?? 0; Suggested(eng); } else Rest(eng); FuzzTests.ValidateState(eng); if (!OnStack(eng, card)) { bad++; Console.WriteLine($"  NOT CAST {what} {eng.Pending?.GetType().Name}"); } }
            catch (Exception e) { bad++; Console.WriteLine($"  THROW {what}: {e.Message.Split('\n')[0]}"); }
            } catch (Exception e) when (e.StackTrace!.Contains("WardTests.Put")) { skipped++; }
        }
        Console.WriteLine($"  {n} boards ({skipped} skipped): {yes} cast, {no} refused, {tapsUsed} permanents tapped, {bad} wrong"); Assert.Equal(0, bad, "wrong");
    }
    // each use: (mana colours made) or tap (mask, flag)
    static List<(int[]? Mana, int Mask)> Uses(string id, bool imp)
    {
        var l = new List<(int[]?, int)>(); int[] M(params int[] cs) { var a = new int[6]; foreach (var c in cs) a[c]++; return a; }
        const int W = 0, R = 3, G = 4, Cl = 5; // checked against ManaColor below
        bool creature = id is "r_w" or "r_g" or "r_none" or "r_wg" or "r_dork" or "r_spawn", art = id is "r_petal" or "r_ring" or "r_brass";
        if (!imp && creature) l.Add((null, id switch { "r_w" or "r_dork" => 1 << W, "r_g" => 1 << G, "r_wg" => 1 << W | 1 << G, _ => 0 })); if (imp && art) l.Add((null, 0));
        switch (id) { case "r_dork": l.Add((M(G), 0)); break; case "r_petal": l.Add((M(R), 0)); break; case "r_spawn": l.Add((M(Cl), 0)); break; case "r_ring": l.Add((M(Cl, Cl), 0)); break; case "r_brass": for (int c = 0; c < 5; c++) l.Add((M(c), 0)); break; case "plateau": l.Add((M(R), 0)); l.Add((M(W), 0)); break; }
        return l;
    }
    static List<string> Syms(string cost) { var r = new List<string>(); foreach (var s in cost.Trim('{', '}').Split("}{")) if (int.TryParse(s, out int g)) r.AddRange(Enumerable.Repeat("1", g)); else r.Add(s); return r.OrderBy(s => s == "1" ? 1 : 0).ToList(); }
    static bool Search(List<List<(int[]? Mana, int Mask)>> units, int i, int[] pool, List<int> taps, List<string> syms)
    {
        if (i == units.Count) return PayAll(syms, 0, pool, taps, new bool[taps.Count]);
        if (Search(units, i + 1, pool, taps, syms)) return true;
        foreach (var u in units[i]) { if (u.Mana != null) { if (Search(units, i + 1, pool.Zip(u.Mana, (a, b) => a + b).ToArray(), taps, syms)) return true; } else { taps.Add(u.Mask); bool ok = Search(units, i + 1, pool, taps, syms); taps.RemoveAt(taps.Count - 1); if (ok) return true; } }
        return false;
    }
    static bool PayAll(List<string> syms, int i, int[] pool, List<int> taps, bool[] used)
    {
        if (i == syms.Count) return used.All(x => x); // every tap pays for something
        foreach (var half in syms[i].Split('/')) { if (half == "P") { if (PayAll(syms, i + 1, pool, taps, used)) return true; continue; }
            if (half == "2") { var rest = new List<string>(syms.Take(i + 1)); rest.Add("1"); rest.Add("1"); rest.AddRange(syms.Skip(i + 1)); if (PayAll(rest, i + 1, pool, taps, used)) return true; continue; }
            int c = "WUBRGC".IndexOf(half[0]);
            for (int m = 0; m < 6; m++) if (pool[m] > 0 && (half == "1" || m == c)) { pool[m]--; bool ok = PayAll(syms, i + 1, pool, taps, used); pool[m]++; if (ok) return true; }
            for (int t = 0; t < taps.Count; t++) if (!used[t] && (half == "1" || c < 5 && (taps[t] & 1 << c) != 0)) { used[t] = true; bool ok = PayAll(syms, i + 1, pool, taps, used); used[t] = false; if (ok) return true; } }
        return false;
    }
}
