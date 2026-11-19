using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.ActivatedAbilityTests;

namespace MtgEngine.Tests;

/// <summary>D1 copy commit (engine 0.3.4; walkthrough docs/walkthroughs/2026-11-19-copy-activated-abilities.md, approved by ruling
/// d6bfe2f): a permanent that is a copy offers and uses the copied object's activated abilities (CR 707.2, 613.1a). Every scenario
/// calls ValidateState and asserts replay-from-log equality (Check). The copiers are v0.8 cards loaded next to the B cards.</summary>
public static class CopyActivatedTests
{
    private const string Tgt = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static string Spell => "{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":" + Tgt + "}]}";

    private static string Copier(string id, string type, string cost, string printed = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"],"
           + (type == "Creature" ? "\"subtypes\":[\"Beast\"],\"power\":0,\"toughness\":0," : "\"subtypes\":[],")
           + "\"abilities\":[" + printed + "],\"spell\":" + Spell + "}";

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Db().All) merged[d.Id] = d;
        var mine = new[]
        {
            Copier("zcopy_clone", "Creature", "{2}"),
            Copier("zcopy_tokens", "Sorcery", "{2}"),
            Copier("zcopy_dorkclone", "Creature", "{2}", BCards.Act(BCards.Tap, BCards.AddMana("G"))), // a copier WITH a printed ability
        };
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.8\",\"cards\":[" + string.Join(",", mine) + "]}").All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + LayerTests.Hum() + "]}").All) merged[d.Id] = d;
        return _db = new CardDatabase(merged.Values);
    }

    private static GameEngine Game(ulong seed, (string, int)[] mine, (string, int)[] opp)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { TestHelpers.Deck(new[] { ("forest", 24) }.Concat(mine).ToArray()), TestHelpers.Deck(new[] { ("forest", 24) }.Concat(opp).ToArray()) },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 5);
        return eng;
    }

    /// <summary>Cast `copier` from `player`'s hand on `model` (a fresh main phase of theirs) and resolve it; returns the new battlefield object.</summary>
    private static int CopyOf(GameEngine eng, int player, string copier, int model)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == player && e.Pending is PriorityActionRequest);
        TestHelpers.GoToMainFor(eng, player);
        TestHelpers.DrawUntilHas(eng, player, copier, 1);
        TestHelpers.GoToMainFor(eng, player);
        int c = TestHelpers.HandCardOf(eng, player, copier);
        TestHelpers.PlayLandThenTapAll(eng, player);
        var before = new HashSet<int>(eng.State.Battlefield); // after the land drop: only the copy is new
        TestHelpers.Cast(eng, player, c, model);
        TestHelpers.ResolveAll(eng);
        return eng.State.Battlefield.First(id => !before.Contains(id) && eng.State.Objects[id].ControllerIndex == player);
    }

    private static int Ctl(GameEngine eng, int id) => EffectHooks.DerivedController(eng.State.Objects[id], eng.State, eng.Cards);

    // 1 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_CloneOfDork_OffersCopiedManaAbility_SickThenNot()
    {
        var eng = Game(9301, new[] { ("zcopy_clone", 16) }, new[] { ("zorvax_dork", 16) });
        int dork = TestHelpers.SetupCreature(eng, 1, "zorvax_dork");
        int clone = CopyOf(eng, 0, "zcopy_clone", dork);
        Assert.Equal("zorvax_dork", eng.State.CopyEffects.Single(e => e.ObjectId == clone).CopiedDefId, "setup: the clone is a copy of the dork");
        Assert.True(eng.Cards.Get("zcopy_clone").Activated == null || eng.Cards.Get("zcopy_clone").Activated!.Count == 0, "the printed Clone has no activated ability");
        // 302.6: the model has been under its controller's control for turns; the clone entered this turn. The check reads control
        // duration, not the definition: the same definition is unsick on the model and sick on the copy.
        Assert.False(Avail(eng, 0, clone), "302.6/602.5a: the clone entered this turn; it cannot use the copied {T} ability");
        Assert.True(eng.State.Objects[clone].EnteredTurnNumber == eng.State.TurnNumber, "setup: it entered this turn");
        Check(eng);
        NextMain(eng, 0);
        Prio(eng, 0);
        Assert.True(Avail(eng, 0, clone), "707.2: next turn the copy offers the copied ability");
        int g = eng.State.Players[0].Mana.Green, at = eng.Log.Count;
        Must(Act(eng, 0, clone), "clone: {T}: add {G}");
        Assert.True(eng.Log.Skip(at).Any(e => e is ManaAbilityActivatedEvent m && m.SourceObjectId == clone), "a mana ability of the clone (605.1a, from the copied definition)");
        Assert.False(eng.Log.Skip(at).Any(e => e is AbilityActivatedEvent), "605.3b: no stack item");
        Assert.Equal(g + 1, eng.State.Players[0].Mana.Green, "one green added");
        Check(eng);
    }

    // 2 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_CloneOfRitualist_SacrificePause_BothOrders()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var eng = Game(9302, new[] { ("zcopy_clone", 8), ("zorvax_rest", 4), ("zorvax_hush", 4) }, new[] { ("zorvax_ritualist", 16) });
            int model = TestHelpers.SetupCreature(eng, 1, "zorvax_ritualist");
            TestHelpers.SetupCreature(eng, 0, "zorvax_rest");
            TestHelpers.SetupCreature(eng, 0, "zorvax_hush");
            int clone = CopyOf(eng, 0, "zcopy_clone", model);
            NextMain(eng, 0);
            var pr = Prio(eng, 0);
            int r0 = eng.State.Players[0].Mana.Red;
            TestHelpers.AutoAnswerReplacementOrder = false;
            try { Must(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, clone, 0)), "clone: sacrifice, add {R}{R}"); }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
            var ror = eng.Pending as ReplacementOrderRequest ?? throw new Exception("sacrificing the copy with two dies replacements pauses (616.1)");
            Assert.Equal(r0, eng.State.Players[0].Mana.Red, "no mana before the cost is paid");
            Check(eng);
            var order = reverse ? ror.CandidateReplacementIds.Reverse().ToImmutableArray() : ror.CandidateReplacementIds;
            bool restFirst = eng.State.ReplacementEffects.First(e => e.Id == order[0]).SourceDefId == "zorvax_rest";
            Must(eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, 0, order)), "order");
            var moved = eng.Log.OfType<ObjectMovedZoneEvent>().Last(e => e.OldObjectId == clone);
            Assert.Equal(restFirst ? Zone.Exile : Zone.Hand, moved.NewObject.Zone, "the chosen order decides (fresh at resume, I18)");
            Assert.Equal(r0 + 2, eng.State.Players[0].Mana.Red, "the copied effect ran at resume, after the cost: {R}{R}");
            Assert.False(eng.Log.OfType<AbilityActivatedEvent>().Any(e => e.Item.SourceObjectId == clone), "a mana ability: never on the stack");
            Assert.True(eng.StagedActivationRemainderStackId == null, "nothing staged after the resume");
            Check(eng);
        }
    }

    // 3 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_CloneOfTyrant_ResolvesAfterCopyIsGone()
    {
        var eng = Game(9303, new[] { ("zcopy_clone", 16) }, new[] { ("zorvax_tyrant", 8), ("grizzly", 8) });
        int tyrant = TestHelpers.SetupCreature(eng, 1, "zorvax_tyrant");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int clone = CopyOf(eng, 0, "zcopy_clone", tyrant);
        NextMain(eng, 0);
        Mana(eng, 0);
        Must(Act(eng, 0, clone, target: bear), "clone: {3}, sacrifice: gain control of the bear");
        var item = eng.State.Stack.Single(s => s.SourceObjectId == clone);
        Assert.Equal("zorvax_tyrant", item.DefinitionId, "the item records the effective (copied) definition id");
        Assert.False(eng.State.Battlefield.Contains(clone), "the copy was sacrificed as a cost");
        Check(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(0, Ctl(eng, bear), "113.7a: the ability resolves from the copied definition after its source is gone");
        Check(eng);
    }

    // 4 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_CopyUnderHumility_HasNoAbility_613_1f_After_613_1a()
    {
        var eng = Game(9304, new[] { ("zcopy_clone", 8), ("t_hum", 8) }, new[] { ("zorvax_dork", 16) });
        int dork = TestHelpers.SetupCreature(eng, 1, "zorvax_dork");
        int clone = CopyOf(eng, 0, "zcopy_clone", dork);
        NextMain(eng, 0);
        Assert.True(Avail(eng, 0, clone), "setup: before Humility the copy offers the copied ability");
        TestHelpers.SetupCreature(eng, 0, "t_hum");
        NextMain(eng, 0);
        Assert.False(Avail(eng, 0, clone), "613.1f: layer 6 removes the copied ability (layer 1 copied it, layer 6 removes it)");
        var r = Act(eng, 0, clone);
        Assert.False(r.Ok, "the activation is rejected as well as not offered");
        Check(eng);
    }

    // 5 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_TokenCopy_HasTheAbility()
    {
        var eng = Game(9305, new[] { ("zcopy_tokens", 16) }, new[] { ("zorvax_dork", 16) });
        int dork = TestHelpers.SetupCreature(eng, 1, "zorvax_dork");
        int tok = CopyOf(eng, 0, "zcopy_tokens", dork);
        Assert.True(eng.Log.OfType<TokenCreatedEvent>().Any(t => t.Token.Id == tok), "setup: a token copy entered");
        Assert.False(Avail(eng, 0, tok), "302.6: a token that entered this turn is sick");
        NextMain(eng, 0);
        Prio(eng, 0);
        Assert.True(Avail(eng, 0, tok), "707.2: the token copy has the copied {T} ability");
        int g = eng.State.Players[0].Mana.Green;
        Must(Act(eng, 0, tok), "token: {T}: add {G}");
        Assert.Equal(g + 1, eng.State.Players[0].Mana.Green, "one green added");
        Check(eng);
    }

    // 6 -------------------------------------------------------------------------------------------------------------
    [MtgTest]
    public static void Test_D1Copy_CopyOfVanilla_OffersNone_AndCopierLosesItsPrinted()
    {
        var eng = Game(9306, new[] { ("zcopy_clone", 8), ("zcopy_dorkclone", 8) }, new[] { ("grizzly", 16) });
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int clone = CopyOf(eng, 0, "zcopy_clone", bear);
        int dc = CopyOf(eng, 0, "zcopy_dorkclone", bear);
        Assert.True(eng.Cards.Get("zcopy_dorkclone").Activated!.Count == 1, "setup: the second copier prints a {T} mana ability");
        NextMain(eng, 0);
        Prio(eng, 0);
        Assert.False(Avail(eng, 0, clone), "a copy of a creature without activated abilities offers none");
        Assert.False(Avail(eng, 0, dc), "707.2: the copier's own printed ability is gone; it is a copy of the bear");
        Assert.False(Act(eng, 0, dc).Ok, "and it cannot be activated");
        Check(eng);
    }
}
