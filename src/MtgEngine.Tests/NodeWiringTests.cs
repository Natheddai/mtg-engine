using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// One-shot node wiring (damage, loseLife, createToken, addCounters, moveZone):
// loader bindings, engine execution, describe goldens, check-card smoke + expect.
namespace MtgEngine.Tests;

public static class NodeWiringTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Bolt()
        => "{\"id\":\"t_bolt\",\"oracleId\":\"t-bolt\",\"name\":\"Bolt\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetCreature\",\"amount\":3}]}}";
    private static string Fires()
        => "{\"id\":\"t_fires\",\"oracleId\":\"t-fires\",\"name\":\"Fires\",\"manaCost\":\"{1}{R}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"target\":\"eachOpponent\",\"amount\":2}]}}";
    private static string Edict()
        => "{\"id\":\"t_edict\",\"oracleId\":\"t-edict\",\"name\":\"Edict\",\"manaCost\":\"{1}{B}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"loseLife\",\"target\":\"eachOpponent\",\"amount\":2}]}}";
    private static string Raise()
        => "{\"id\":\"t_raise\",\"oracleId\":\"t-raise\",\"name\":\"Raise\",\"manaCost\":\"{1}{W}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":\"you\",\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"count\":2}]}}";
    private static string Hunger()
        => "{\"id\":\"t_hunger\",\"oracleId\":\"t-hunger\",\"name\":\"Hunger\",\"manaCost\":\"{1}{G}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":\"targetCreature\"}]}}";
    private static string Unsummon()
        => "{\"id\":\"t_unsummon\",\"oracleId\":\"t-unsummon\",\"name\":\"Unsummon\",\"text\":\"Return target creature to its owner's hand.\",\"manaCost\":\"{U}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"hand\"}]}}";
    private static string Tuck()
        => "{\"id\":\"t_tuck\",\"oracleId\":\"t-tuck\",\"name\":\"Tuck\",\"manaCost\":\"{1}{U}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"target\":\"targetCreature\",\"destination\":\"libraryTop\"}]}}";
    private static string Burn()
        => "{\"id\":\"t_burn\",\"oracleId\":\"t-burn\",\"name\":\"Test Burn\",\"manaCost\":\"{1}{R}\",\"types\":[\"Creature\"],\"subtypes\":[\"Imp\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"scope\":\"self\"},\"effects\":[{\"node\":\"damage\",\"target\":\"eachOpponent\",\"amount\":1}]}]}";
    private static string Leech()
        => "{\"id\":\"t_leech\",\"oracleId\":\"t-leech\",\"name\":\"Leech\",\"manaCost\":\"{1}{B}\",\"types\":[\"Creature\"],\"subtypes\":[\"Leech\"],\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"loseLife\",\"target\":\"eachOpponent\",\"amount\":2}]}]}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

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

    private static void CastMine(GameEngine eng, string spellId, int? fixedTarget = null)
    {
        TestHelpers.DrawUntilHas(eng, 0, spellId, 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.TapAllLands(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, spellId);
        if (hid < 0) throw new Exception("never drew " + spellId);
        TestHelpers.Cast(eng, 0, hid, fixedTarget);
        TestHelpers.ResolveAll(eng);
    }

    // --- loader bindings ---

    [MtgTest]
    public static void Test_Wire_BoltBinding()
    {
        var db = Overlay(Bolt());
        var d = db.Get("t_bolt");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.DamageAny, d.Effect);
        Assert.Equal(3, d.EffectValue);
        Assert.Equal(1, d.TargetsRequired);
        Assert.Equal("creature", d.TargetType);
        Assert.Null(d.EffectTargetPlayer);
    }

    [MtgTest]
    public static void Test_Wire_FixedBindings()
    {
        var db = Overlay(Fires(), Edict());
        var f = db.Get("t_fires");
        Assert.True(f.Supported, f.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.DamageAny, f.Effect);
        Assert.Equal("eachOpponent", f.EffectTargetPlayer);
        Assert.Equal(0, f.TargetsRequired);
        var e = db.Get("t_edict");
        Assert.True(e.Supported, e.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.LoseLife, e.Effect);
        Assert.Equal(2, e.EffectValue);
        Assert.Equal("eachOpponent", e.EffectTargetPlayer);
    }

    [MtgTest]
    public static void Test_Wire_TokenBinding()
    {
        var db = Overlay(Raise());
        var d = db.Get("t_raise");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.CreateToken, d.Effect);
        Assert.Equal(2, d.EffectValue);
        Assert.Equal("you", d.EffectTargetPlayer);
        Assert.NotNull(d.TokenId);
        var tok = db.Get(d.TokenId!);
        Assert.True(tok.IsCreature);
        Assert.Equal(1, tok.Power);
        Assert.Equal(1, tok.Toughness);
        Assert.Equal("Soldier", tok.Name);
        Assert.True(tok.Supported);
    }

    [MtgTest]
    public static void Test_Wire_CounterAndZoneBindings()
    {
        var db = Overlay(Hunger(), Unsummon(), Tuck());
        var h = db.Get("t_hunger");
        Assert.True(h.Supported, h.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.AddCounters, h.Effect);
        Assert.Equal("p1p1", h.CounterKind);
        Assert.Equal(1, h.TargetsRequired);
        var u = db.Get("t_unsummon");
        Assert.True(u.Supported, u.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.MoveZoneTo, u.Effect);
        Assert.Equal(Zone.Hand, u.MoveDestination);
        Assert.False(u.MoveToLibraryTop);
        var t = db.Get("t_tuck");
        Assert.True(t.Supported, t.UnsupportedReason ?? "");
        Assert.Equal(Zone.Library, t.MoveDestination);
        Assert.True(t.MoveToLibraryTop);
    }

    [MtgTest]
    public static void Test_Wire_TriggerBindings()
    {
        var db = Overlay(Burn(), Leech());
        var b = db.Get("t_burn");
        Assert.True(b.Supported, b.UnsupportedReason ?? "");
        Assert.NotNull(b.Triggers);
        Assert.Equal(CardEffect.DamageAny, b.Triggers![0].Effect);
        Assert.Equal("eachOpponent", b.Triggers[0].TargetPlayer);
        var l = db.Get("t_leech");
        Assert.True(l.Supported, l.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.LoseLife, l.Triggers![0].Effect);
        Assert.Equal("eachOpponent", l.Triggers[0].TargetPlayer);
    }

    // --- engine execution ---

    [MtgTest]
    public static void Test_Wire_BoltKillsBear()
    {
        var db = Overlay(Bolt());
        var eng = Fresh2P(db, TestHelpers.Deck(("mountain", 20), ("t_bolt", 4)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 501);
        int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
        CastMine(eng, "t_bolt", victim);
        Assert.False(eng.State.Battlefield.Contains(victim), " Bolted bear must die");
        var dev = eng.Log.OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientObjectId == victim);
        Assert.NotNull(dev);
        Assert.False(dev!.IsCombat, "spell damage is non-combat");
        Assert.Equal(3, dev.Amount);
        Assert.NotNull(dev.CauseStackId);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Damage));
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_LoseLifeIsNotDamage()
    {
        var db = Overlay(Edict());
        var eng = Fresh2P(db, TestHelpers.Deck(("swamp", 20), ("t_edict", 4)),
            TestHelpers.Deck(("forest", 24)), 502);
        CastMine(eng, "t_edict");
        Assert.Equal(18, eng.State.Players[1].Life);
        var cast = eng.Log.OfType<SpellCastEvent>().First(e => e.DefinitionId == "t_edict");
        Assert.False(eng.Log.OfType<DamageDealtEvent>().Any(d => d.CauseStackId == cast.StackId),
            "life loss must not log damage (119.3)");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.LifeLoss));
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_TokensEnter()
    {
        var db = Overlay(Raise());
        var eng = Fresh2P(db, TestHelpers.Deck(("plains", 20), ("t_raise", 4)),
            TestHelpers.Deck(("forest", 24)), 503);
        CastMine(eng, "t_raise");
        var toks = eng.State.Battlefield
            .Where(id => eng.State.Objects[id].DefinitionId == "t_raise::token::0")
            .ToList();
        Assert.Equal(2, toks.Count);
        foreach (var id in toks)
        {
            var o = eng.State.Objects[id];
            Assert.Equal(0, o.ControllerIndex);
            Assert.Equal(0, o.OwnerIndex);
            Assert.False(o.Tapped);
            var td = db.Get(o.DefinitionId);
            Assert.Equal(1, td.Power);
            Assert.Equal(1, td.Toughness);
        }
        Assert.Equal(2, eng.Log.OfType<TokenCreatedEvent>().Count(e => e.Token.DefinitionId == "t_raise::token::0"));
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Token));
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_CountersPump()
    {
        var db = Overlay(Hunger());
        var eng = Fresh2P(db, TestHelpers.Deck(("forest", 20), ("grizzly", 2), ("t_hunger", 4)),
            TestHelpers.Deck(("forest", 24)), 504);
        int mine = TestHelpers.SetupCreature(eng, 0, "grizzly");
        CastMine(eng, "t_hunger", mine);
        Assert.True(eng.State.Objects.TryGetValue(mine, out var mo) && mo.PlusOneCounters == 1);
        Assert.True(eng.Log.OfType<CounterChangedEvent>().Any(e => e.ObjectId == mine && e.NewPlusOneCounters == 1));
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Counters));
        // 2/2 + counter = 2/3: 2 damage is no longer lethal (704.5g).
        eng.TestMarkDamage(mine, 2);
        Assert.True(eng.State.Battlefield.Contains(mine), "countered bear survives 2 damage");
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_UnsummonReturns()
    {
        var db = Overlay(Unsummon());
        var eng = Fresh2P(db, TestHelpers.Deck(("island", 20), ("t_unsummon", 4)),
            TestHelpers.Deck(("forest", 20), ("grizzly", 4)), 505);
        int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
        CastMine(eng, "t_unsummon", victim);
        Assert.False(eng.State.Battlefield.Contains(victim), "returned creature leaves the battlefield");
        var moved = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == victim && m.CauseStackId != null);
        Assert.NotNull(moved);
        Assert.Equal(Zone.Hand, moved!.NewObject.Zone);
        Assert.True(eng.State.Players[1].Hand.Contains(moved.NewObject.Id), "owner's hand holds the new identity");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.ZoneChange));
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_TuckTop()
    {
        var db = Overlay(Tuck());
        var eng = Fresh2P(db, TestHelpers.Deck(("island", 12), ("forest", 8), ("grizzly", 2), ("t_tuck", 2)),
            TestHelpers.Deck(("forest", 24)), 506);
        int mine = TestHelpers.SetupCreature(eng, 0, "grizzly");
        CastMine(eng, "t_tuck", mine);
        var moved = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == mine && m.CauseStackId != null);
        Assert.NotNull(moved);
        Assert.Equal(Zone.Library, moved!.NewObject.Zone);
        Assert.True(moved.InsertLibraryTop, "libraryTop states top insertion");
        Assert.Equal(moved.NewObject.Id, eng.State.Players[0].Library[0]);
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_TriggerBurn()
    {
        var db = Overlay(Burn());
        var eng = Fresh2P(db, TestHelpers.Deck(("mountain", 20), ("t_burn", 4)),
            TestHelpers.Deck(("forest", 24)), 507);
        int burn = TestHelpers.SetupCreature(eng, 0, "t_burn");
        var dar = TestHelpers.SetupAttack(eng, 0);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
            ImmutableArray.Create(new AttackAssignment(burn, 1))));
        Assert.True(r.Ok, "attack declaration: " + r.Rejection?.Reason);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        // 2 combat + 1 trigger damage.
        Assert.Equal(17, eng.State.Players[1].Life);
        Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "t_burn"));
        Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => !d.IsCombat && d.RecipientPlayerIndex == 1 && d.Amount == 1),
            "trigger damage is non-combat");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.AbilityDamage));
        FuzzTests.ValidateState(eng);
    }

    [MtgTest]
    public static void Test_Wire_TriggerLeech()
    {
        var db = Overlay(Leech());
        var eng = Fresh2P(db, TestHelpers.Deck(("swamp", 20), ("t_leech", 4)),
            TestHelpers.Deck(("swamp", 20), ("murder", 4)), 508);
        int leech = TestHelpers.SetupCreature(eng, 0, "t_leech");
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.TapAllLands(eng, 1);
        int hid = TestHelpers.HandCardOf(eng, 1, "murder");
        Assert.True(hid >= 0, "opponent drew Murder");
        TestHelpers.Cast(eng, 1, hid, leech);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Battlefield.Contains(leech), "leech died");
        Assert.True(eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == "t_leech"));
        Assert.Equal(18, eng.State.Players[1].Life);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.AbilityLifeLoss));
        FuzzTests.ValidateState(eng);
    }

    // --- describe ---

    [MtgTest]
    public static void Test_Wire_DescribeGoldens()
    {
        var db = Overlay(Bolt(), Fires(), Edict(), Raise(), Hunger(), Unsummon(), Tuck(), Burn(), Leech());
        var cases = new Dictionary<string, string>
        {
            ["t_bolt"] = "Bolt {R} — Sorcery\nBolt deals three damage to target creature.",
            ["t_fires"] = "Fires {1}{R} — Sorcery\nFires deals two damage to each opponent.",
            ["t_edict"] = "Edict {1}{B} — Sorcery\nEach opponent loses two life.",
            ["t_raise"] = "Raise {1}{W} — Instant\nCreate two 1/1 colorless Soldier creature tokens.",
            ["t_hunger"] = "Hunger {1}{G} — Instant\nPut a +1/+1 counter on target creature.",
            ["t_unsummon"] = "Unsummon {U} — Instant\nReturn target creature to its owner's hand.",
            ["t_tuck"] = "Tuck {1}{U} — Sorcery\nPut target creature on top of its owner's library.",
            ["t_burn"] = "Test Burn {1}{R} — Creature — Imp\nWhenever Test Burn attacks, Test Burn deals one damage to each opponent.",
            ["t_leech"] = "Leech {1}{B} — Creature — Leech\nWhen Leech dies, each opponent loses two life.",
        };
        foreach (var kv in cases)
        {
            string got = Describe.Card(db.Get(kv.Key), db);
            Assert.Equal(kv.Value, got, "describe " + kv.Key);
        }
    }

    // --- check-card ---

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    private static string WithExpect(string cardJson, string expectJson)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + cardJson.Substring(0, cardJson.Length - 1) + ",\"expect\":" + expectJson + "}]}";

    [MtgTest]
    public static void Test_Wire_CheckCard_Pass()
    {
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Bolt())), "t_bolt").StartsWith("pass"), "bolt");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Fires())), "t_fires").StartsWith("pass"), "fires");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Raise())), "t_raise").StartsWith("pass"), "raise");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Hunger())), "t_hunger").StartsWith("pass"), "hunger");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Unsummon())), "t_unsummon").StartsWith("pass"), "unsummon");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Tuck())), "t_tuck").StartsWith("pass"), "tuck");
        Assert.True(OutcomeOf(CheckCard.RunJson(Doc(Burn())), "t_burn").StartsWith("pass"), "burn");
    }

    [MtgTest]
    public static void Test_Wire_CheckCard_LifeLostExpect()
    {
        string o = OutcomeOf(CheckCard.RunJson(WithExpect(Edict(), "{\"lifeLost\":2}")), "t_edict");
        Assert.True(o.StartsWith("pass"), o);
        Assert.Contains(o, "expect ok (lifeLost=2)");
        string bad = OutcomeOf(CheckCard.RunJson(WithExpect(Edict(), "{\"lifeLost\":3}")), "t_edict");
        Assert.True(bad.StartsWith("fail"), bad);
        Assert.Contains(bad, "expect mismatch: lifeLost 2 != 3");
        string t = OutcomeOf(CheckCard.RunJson(WithExpect(Leech(), "{\"triggerPlaced\":true,\"lifeLost\":2}")), "t_leech");
        Assert.True(t.StartsWith("pass"), t);
        Assert.Contains(t, "lifeLost=2");
    }
}
