using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice G1 (ruling eb03fc5): the real Bofur, Reliable Guardian // Concerted Care and Glóin the Mighty // Easy Pickings,
/// and the three effects they need. Every scenario validates state and asserts replay-from-log equality.</summary>
public static class GTests
{
    private static string Doc(string ver, params string[] cards) => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + string.Join(",", cards) + "]}";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";

    // Oracle text (ruling eb03fc5, from the compiler's data; Bofur's creature half per mtg.wtf/card/hob/215a).
    internal const string BofurId = "bofur_reliable_guardian", GloinId = "gloin_the_mighty";
    internal static readonly string Bofur =
        "{\"id\":\"" + BofurId + "\",\"oracleId\":\"" + BofurId + "\",\"name\":\"Bofur, Reliable Guardian\",\"manaCost\":\"{W}\",\"supertypes\":[\"Legendary\"],"
        + "\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\",\"Scout\"],\"power\":1,\"toughness\":1,\"keywords\":[\"lifelink\"],\"text\":\"Lifelink\",\"layout\":\"adventure\",\"abilities\":[],"
        + "\"adventure\":{\"name\":\"Concerted Care\",\"manaCost\":\"{1}{W}\",\"types\":[\"Instant\"],\"subtypes\":[\"Adventure\"],"
        + "\"text\":\"Target artifact or creature you control gains hexproof and indestructible until end of turn. (Then exile this card. You may cast the creature later from exile.)\","
        + "\"spell\":{\"targets\":\"targetArtifactOrCreatureYouControl\",\"effects\":[{\"node\":\"grantKeyword\",\"keywords\":[\"hexproof\",\"indestructible\"],"
        + "\"duration\":\"untilEndOfTurn\",\"target\":{\"anyTypes\":[\"Artifact\",\"Creature\"],\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\"}}]}}}";
    internal static readonly string Gloin =
        "{\"id\":\"" + GloinId + "\",\"oracleId\":\"" + GloinId + "\",\"name\":\"Glóin the Mighty\",\"manaCost\":\"{3}{R}\",\"supertypes\":[\"Legendary\"],"
        + "\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\",\"Warrior\"],\"power\":4,\"toughness\":3,\"text\":\"At the beginning of your first main phase, add {R}{R}.\",\"layout\":\"adventure\","
        + "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"firstMainPhase\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},"
        + "\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"amount\":2,\"target\":" + You + "}]}],"
        + "\"adventure\":{\"name\":\"Easy Pickings\",\"manaCost\":\"{2}{R}\",\"types\":[\"Sorcery\"],\"subtypes\":[\"Adventure\"],"
        + "\"text\":\"Easy Pickings deals 1 damage to each creature your opponents control. (Then exile this card. You may cast the creature later from exile.)\","
        + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}}}";
    // Helpers: a 1/1 for each side, an artifact, and the lands.
    private static string Plain(string id, string name, string types, string rest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]," + rest + "}";
    private const string Elf = "g_elf", Relic = "g_relic";
    private static readonly string[] Helpers =
    {
        Plain(Elf, "Test Elf", "\"Creature\"", "\"subtypes\":[\"Elf\"],\"power\":1,\"toughness\":1,\"abilities\":[]"),
        Plain(Relic, "Test Relic", "\"Artifact\"", "\"abilities\":[]"),
    };

    // A 1/1 with two self-scoped damage replacements: two candidates on one damage event pause for a 616.1 order.
    private const string WardedId = "g_warded";
    private static string SelfRepl(string node, string ps)
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"self\"},\"instead\":{\"node\":\"" + node + "\"" + ps + "},\"duration\":\"indefinite\"}";
    private static readonly string Warded = Plain(WardedId, "Test Warded", "\"Creature\"", "\"subtypes\":[\"Elf\"],\"power\":1,\"toughness\":1,\"abilities\":["
        + SelfRepl("preventDamage", ",\"amount\":1,\"target\":\"self\"") + "," + SelfRepl("draw", ",\"amount\":1") + "]");

    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc("0.14", new[] { Bofur, Gloin }.Concat(Helpers).ToArray())).All
            .Concat(DslLoader.LoadFromJson(Doc("0.5", Warded)).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return _db = new CardDatabase(merged.Values);
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>Both players' decks hold their listed cards (4 each) and basics; player 0 is in their first main phase.</summary>
    private static GameEngine Game(ulong seed, string[] p0, string[] p1, GameEngine.GAblation abl = GameEngine.GAblation.None)
    {
        List<string> Deck(string[] cs, string land) { var d = TestHelpers.Deck((land, 20)); foreach (var c in cs.Distinct()) d.AddRange(TestHelpers.Deck((c, 4))); return d; }
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { Deck(p0, "plains").Concat(TestHelpers.Deck(("mountain", 20))).ToList(), Deck(p1, "forest") },
        });
        eng.TestGAblation = abl;
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        return eng;
    }

    /// <summary>Put a card of `def` from the player's library onto the battlefield (test setup, as another effect would).</summary>
    private static int Put(GameEngine eng, int player, string def)
    {
        int id = eng.State.Players[player].Library.First(i => eng.State.Objects[i].DefinitionId == def);
        eng.TestMoveObject(id, Zone.Battlefield);
        return eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == id).NewObject.Id;
    }

    private static int ToHand(GameEngine eng, int player, string def)
    {
        int id = eng.State.Players[player].Library.First(i => eng.State.Objects[i].DefinitionId == def);
        eng.TestMoveObject(id, Zone.Hand);
        return eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == id).NewObject.Id;
    }

    private static PriorityActionRequest Prio(GameEngine eng)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        return eng.Pending as PriorityActionRequest ?? throw new Exception($"expected priority, got {eng.Pending?.GetType().Name}");
    }

    private static void TapAll(GameEngine eng, int player)
    {
        foreach (var id in eng.State.Battlefield.ToArray())
        {
            var o = eng.State.Objects[id];
            if (o.ControllerIndex == player && !o.Tapped && eng.Cards.Get(o.DefinitionId).IsLand) TestHelpers.TapForMana(eng, player, id);
        }
    }

    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(eng.State.Objects[id], kw, eng.State, eng.Cards);
    private static bool PermissionFor(GameEngine eng, int exileId) => eng.State.PlayPermissions?.Any(p => p.ObjectId == exileId && p.Player == 0) ?? false;

    // ------------------------------------------------------------------ load
    [MtgTest]
    public static void Test_G1_Load_BofurAndGloin_V014_AndGates()
    {
        var db = DslLoader.LoadFromJson(Doc("0.14", Bofur, Gloin));
        var b = db.Get(BofurId); var g = db.Get(GloinId);
        Assert.True(b.Supported && g.Supported, $"both load: {b.UnsupportedReason} / {g.UnsupportedReason}");
        var care = db.Get(b.AdventureId!); var pick = db.Get(g.AdventureId!);
        Assert.True(care.Effect == CardEffect.GrantKeyword && care.GrantedKeywords!.SequenceEqual(new[] { "hexproof", "indestructible" }) && care.IsInstant, "Concerted Care");
        Assert.True(pick.Effect == CardEffect.DamageAny && pick.EffectValue == 1 && pick.EffectTargetPlayer == DslVocabulary.EachCreatureOpponentsControl && !pick.NeedsTargets, "Easy Pickings: a set, not a target");
        var tr = g.Triggers!.Single();
        Assert.True(tr.Event == TriggerEvent.FirstMainPhase && tr.Effect == CardEffect.AddMana && tr.EffectValue == 2 && tr.ManaColor == ManaColor.Red, "Glóin's trigger");
        // describe reads the same Oracle sentences back (Easy Pickings once described as "damage to you").
        Assert.Contains(Describe.Card(care, db), "Target artifact or creature you control gains hexproof and indestructible until end of turn.");
        Assert.Contains(Describe.Card(pick, db), "Easy Pickings deals one damage to each creature your opponents control."); // 0.3.42 (N1)
        Assert.Contains(Describe.Card(g, db), "At the beginning of your first main phase, add {R}{R}.");
        foreach (var (card, id, why) in new[] { (Bofur, BofurId, "keywords"), (Gloin, GloinId, "firstMainPhase") })
        {
            var old = DslLoader.LoadFromJson(Doc("0.13", card)).Get(id);
            Assert.False(old.Supported, $"{id} in 0.13: {why} is 0.14 (I13)");
            Assert.Contains(old.UnsupportedReason ?? "", why);
        }
        using var rep = JsonDocument.Parse(CheckCard.RunJson(Doc("0.14", Bofur, Gloin)));
        foreach (var r in rep.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString()!, "check-card: " + r.GetProperty("card").GetString() + " " + r.GetProperty("reason").GetString());
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (card, ver) in new[] { (Bofur, "0.14"), (Gloin, "0.14"), (Bofur, "0.13"), (Gloin, "0.13") })
        {
            string id; using (var cj = JsonDocument.Parse(card)) id = cj.RootElement.GetProperty("id").GetString()!;
            var d = DslLoader.LoadFromJson(Doc(ver, card)).Get(id);
            var o = oracle.Check(card, ver);
            Assert.Equal(d.Supported ? "pass" : d.UnsupportedCause ?? "?", o.Supported ? "pass" : o.Cause ?? "?", $"oracle vs loader, {id} at {ver}");
        }
    }

    /// <summary>0.3.41 (ask 2's ablation, PlayerSurface15Tests): Bofur in hand with mana up; the offered Adventure and creature casts.</summary>
    internal static (AvailableAction Adventure, AvailableAction Creature, GameEngine Eng) BofurOffers(ulong seed)
    {
        var eng = Game(seed, new[] { BofurId, Relic, Elf }, new[] { Elf });
        Put(eng, 0, "plains"); Put(eng, 0, "plains"); Put(eng, 0, Relic);
        int bofur = ToHand(eng, 0, BofurId);
        var p = Prio(eng);
        return (p.Available.Single(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == bofur),
            p.Available.Single(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == bofur), eng);
    }

    // ------------------------------------------------------------------ Concerted Care (grantKeyword spell)
    [MtgTest]
    public static void Test_G1_ConcertedCare_OnAnArtifact_ThenBofurFromExile()
    {
        var eng = Game(8301, new[] { BofurId, Relic, Elf }, new[] { Elf });
        Put(eng, 0, "plains"); Put(eng, 0, "plains");
        int relic = Put(eng, 0, Relic), mine = Put(eng, 0, Elf), theirs = Put(eng, 1, Elf);
        int bofur = ToHand(eng, 0, BofurId);
        TapAll(eng, 0);
        var p = Prio(eng);
        Assert.True(p.Available.Any(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == bofur), "Concerted Care is castable");
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastAdventure, bofur)).Ok, "cast Concerted Care");
        TestHelpers.AutoHandleNonPriority(eng);
        var tr = eng.Pending as TargetSelectionRequest ?? throw new Exception("a target choice");
        var ids = tr.Options.Select(o => o.Id).OrderBy(x => x).ToArray();
        Assert.Equal(string.Join(",", new[] { relic, mine }.OrderBy(x => x)), string.Join(",", ids),
            "options: an artifact or creature you control (the relic and your elf; not the opponent's elf, not a land)");
        Assert.True(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, relic)))).Ok, "target the relic");
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is ManaPaymentRequest mr) Assert.True(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null)).Ok, "pay {1}{W}");
        int so = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == bofur).NewObject.Id;
        TestHelpers.ResolveAll(eng);
        Assert.True(Has(eng, relic, Keywords.Hexproof) && Has(eng, relic, Keywords.Indestructible), "the relic gains hexproof and indestructible");
        Assert.False(Has(eng, mine, Keywords.Hexproof), "only the target");
        int ex = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == so).NewObject.Id;
        Assert.True(eng.State.Exile.Contains(ex) && PermissionFor(eng, ex), "the card is in exile; you may cast Bofur later (716.3d)");
        Finish(eng);
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > 1 && e.Pending is PriorityActionRequest, 400);
        Assert.False(Has(eng, relic, Keywords.Hexproof) || Has(eng, relic, Keywords.Indestructible), "until end of turn (514.2)");
        Finish(eng);
    }

    // ------------------------------------------------------------------ Easy Pickings (damage to each creature your opponents control)
    [MtgTest]
    public static void Test_G1_EasyPickings_OpponentsCreaturesOnly_Simultaneous()
    {
        var eng = Game(8302, new[] { GloinId, Elf }, new[] { Elf });
        for (int i = 0; i < 3; i++) Put(eng, 0, "mountain");
        int mine = Put(eng, 0, Elf), theirs1 = Put(eng, 1, Elf), theirs2 = Put(eng, 1, Elf);
        int gloin = ToHand(eng, 0, GloinId);
        TapAll(eng, 0);
        int at = eng.Log.Count;
        TestHelpers.Cast(eng, 0, gloin, null, PriorityActionType.CastAdventure);
        TestHelpers.ResolveAll(eng);
        var dmg = eng.Log.Skip(at).OfType<DamageDealtEvent>().ToList();
        Assert.Equal(2, dmg.Count, "1 damage to each of the opponent's two creatures");
        Assert.True(dmg.All(d => d.Amount == 1 && d.RecipientObjectId is int r && (r == theirs1 || r == theirs2)), "theirs only");
        Assert.True(eng.State.Battlefield.Contains(mine), "your 1/1 lives");
        Assert.False(eng.State.Battlefield.Contains(theirs1) || eng.State.Battlefield.Contains(theirs2), "theirs die");
        var sba = eng.Log.Skip(at).OfType<StateBasedActionsEvent>().First(b => b.Actions.Any(a => a.Rule == "704.5g"));
        Assert.Equal(2, sba.Actions.Count(a => a.Rule == "704.5g"), "both die in one state-based action check (simultaneous damage)");
        int ex = eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.DefinitionId == GloinId && m.NewObject.Zone == Zone.Exile).NewObject.Id;
        Assert.True(PermissionFor(eng, ex), "the card goes to exile, and you may cast Glóin later");
        Finish(eng);
    }

    /// <summary>616.1 inside the set: the first opponent creature's damage has two replacements, so Easy Pickings pauses there
    /// (DamageSetRemainder with RemainingObjects). Either order, the second creature is still dealt its damage at resume (I18),
    /// in the same damage group; prevent-first: no draw; draw-first: its controller draws instead of the damage.</summary>
    [MtgTest]
    public static void Test_G1_EasyPickings_PauseInsideTheSet_BothOrders()
    {
        foreach (bool preventFirst in new[] { true, false })
        {
            TestHelpers.AutoAnswerReplacementOrder = false;
            try
            {
                var eng = Game(8304, new[] { GloinId }, new[] { WardedId, Elf });
                for (int i = 0; i < 3; i++) Put(eng, 0, "mountain");
                int warded = Put(eng, 1, WardedId), plain = Put(eng, 1, Elf);
                int gloin = ToHand(eng, 0, GloinId);
                TapAll(eng, 0);
                int at = eng.Log.Count, draws0 = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1);
                TestHelpers.Cast(eng, 0, gloin, null, PriorityActionType.CastAdventure);
                ReplacementOrderRequest? req = null;
                for (int i = 0; i < 200 && req == null; i++)
                {
                    TestHelpers.AutoHandleNonPriority(eng);
                    if (eng.Pending is ReplacementOrderRequest r) { req = r; break; }
                    if (eng.Pending is PriorityActionRequest pr)
                        Assert.True(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)).Ok);
                    else throw new Exception("stuck on " + eng.Pending?.GetType().Name);
                }
                Assert.NotNull(req, "two replacements on one damage event pause (616.1)");
                Assert.False(eng.Log.Skip(at).OfType<DamageDealtEvent>().Any(d => d.RecipientObjectId == plain), "paused before the second creature");
                var ids = eng.Log.OfType<ReplacementCreatedEvent>().Where(e => e.Effect.SourceObjectId == warded).Select(e => e.Effect).ToList();
                int prevent = ids.First(e => e.InsteadNode == "preventDamage").Id, draw = ids.First(e => e.InsteadNode == "draw").Id;
                var order = preventFirst ? ImmutableArray.Create(prevent, draw) : ImmutableArray.Create(draw, prevent);
                Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(req!.RequestId, req.PlayerIndex, order)).Ok);
                TestHelpers.ResolveAll(eng);
                Assert.True(eng.Log.Skip(at).OfType<DamageDealtEvent>().Any(d => d.RecipientObjectId == plain && d.Amount == 1), "the rest of the set at resume");
                Assert.False(eng.State.Battlefield.Contains(plain), "the plain 1/1 dies");
                Assert.True(eng.State.Battlefield.Contains(warded), "the warded 1/1 lives");
                Assert.Equal(draws0 + (preventFirst ? 0 : 1), eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 1),
                    preventFirst ? "prevented: nothing left to replace with a draw" : "replaced by a draw");
                Assert.True(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.DefinitionId == GloinId && m.NewObject.Zone == Zone.Exile), "exiled after the resume");
                Finish(eng);
            }
            finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        }
    }

    // ------------------------------------------------------------------ Glóin: your first main phase only (505.1a)
    private static (int Main1, int Main2, int OppTurn) GloinRun(GameEngine.GAblation abl)
    {
        var eng = Game(8303, new[] { GloinId }, Array.Empty<string>(), abl);
        Put(eng, 0, GloinId); // Glóin enters during this main phase: its trigger waits for the next first main phase
        int AddedIn(int turn, TurnStep step) => eng.Log.OfType<ManaAddedEvent>().Count(m => m.PlayerIndex == 0 && m.Color == ManaColor.Red && m.Amount == 2
            && TurnStepAt(eng, m.Seq) == (turn, step));
        int t = eng.State.TurnNumber;
        // Opponent's turn, then our next turn to its end.
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber == t + 2 && e.State.Step == TurnStep.End && e.Pending is PriorityActionRequest, 2000);
        int main1 = AddedIn(t + 2, TurnStep.Main1), main2 = AddedIn(t + 2, TurnStep.Main2), opp = eng.Log.OfType<ManaAddedEvent>().Count(m => TurnStepAt(eng, m.Seq).Turn == t + 1 && m.Color == ManaColor.Red && m.Amount == 2);
        if (abl == GameEngine.GAblation.None)
        {
            var placed = eng.Log.OfType<TriggerPlacedEvent>().Where(p => p.DefinitionId == GloinId).ToList();
            Assert.True(placed.Count >= 1, "it uses the stack (605.1b: not a mana ability)");
            Finish(eng);
        }
        return (main1, main2, opp);
    }

    /// <summary>The turn and step in force when event `seq` was logged (from the log's turn/step events).</summary>
    private static (int Turn, TurnStep Step) TurnStepAt(GameEngine eng, int seq)
    {
        int turn = 0; TurnStep step = TurnStep.Untap;
        foreach (var e in eng.Log)
        {
            if (e.Seq > seq) break;
            if (e is TurnStartedEvent ts) { turn = ts.TurnNumber; step = TurnStep.Untap; }
            else if (e is StepAdvancedEvent sa) step = sa.NewStep;
        }
        return (turn, step);
    }

    [MtgTest]
    public static void Test_G1_Gloin_FirstMainOnly_NotSecond_NotOpponentsTurn()
    {
        var (m1, m2, opp) = GloinRun(GameEngine.GAblation.None);
        Assert.Equal(1, m1, "in your first main phase: {R}{R}");
        Assert.Equal(0, m2, "in your second main phase: nothing (505.1a)");
        Assert.Equal(0, opp, "on the opponent's turn: nothing (your first main phase)");
    }

    [MtgTest]
    public static void Test_G1_Ablation_NotOnlyFirstMain_Fails()
    {
        var (m1, m2, _) = GloinRun(GameEngine.GAblation.NotOnlyFirstMain);
        Assert.True(m1 == 1 && m2 == 1, "ablated: it also triggers in the second main phase (the first-main test then fails)");
        try { Assert.Equal(0, m2, "in your second main phase: nothing (505.1a)"); }
        catch (Exception e) { Console.WriteLine("  ablation NotOnlyFirstMain: " + e.Message); return; }
        throw new Exception("ablated: the second-main assertion should fail");
    }

    /// <summary>Found in verification: the activated table is derived from the spell triples, so it picked up Easy Pickings'
    /// set, and an activated copy loaded and resolved as a no-op. The set is spell-only; the activated shape is unsupported.</summary>
    [MtgTest]
    public static void Test_G1_EachCreatureOpponentsControl_IsSpellOnly()
    {
        string pinger = "{\"id\":\"g_pinger\",\"oracleId\":\"g_pinger\",\"name\":\"Test Pinger\",\"manaCost\":\"{2}\",\"types\":[\"Artifact\"],"
            + "\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"damage\",\"amount\":1,"
            + "\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}]}";
        var d = DslLoader.LoadFromJson(Doc("0.14", pinger)).Get("g_pinger");
        Assert.True(!d.Supported, "an activated damage to each creature your opponents control is not implemented");
        Assert.True(!DslVocabulary.ActivatedTargets["damage"].Contains(DslVocabulary.EachCreatureOpponentsControl), "manifest: not an activated target");
        var o = new ManifestOracle(DslCapabilities.ToJson()).Check(JsonDocument.Parse(pinger).RootElement.GetRawText(), "0.14");
        Assert.True(!o.Supported, "the reference oracle agrees");
    }

    /// <summary>The new shapes stay where they were asked for: activated grantKeyword takes `keyword` only, triggered damage takes
    /// no object set, triggered addMana has no `orColors`. Loader and reference oracle agree on each.</summary>
    [MtgTest]
    public static void Test_G1_NewShapes_OutsideTheirPositions_Unsupported_OracleAgrees()
    {
        const string A = "{\"id\":\"n_x\",\"oracleId\":\"n_x\",\"name\":\"N\",\"manaCost\":\"{2}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[";
        string[] cards =
        {
            A + "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"grantKeyword\",\"keywords\":[\"hexproof\",\"indestructible\"],\"duration\":\"untilEndOfTurn\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}]}",
            A + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"upkeep\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}]}",
            A + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"firstMainPhase\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},\"effects\":[{\"node\":\"addMana\",\"color\":\"R\",\"orColors\":[\"G\"],\"amount\":1,\"target\":" + You + "}]}]}",
        };
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var c in cards)
        {
            var d = DslLoader.LoadFromJson(Doc("0.14", c)).Get("n_x");
            var o = oracle.Check(c, "0.14");
            Assert.True(!d.Supported, "unsupported: " + c[A.Length..Math.Min(c.Length, A.Length + 60)]);
            Assert.True(!o.Supported && o.Cause == d.UnsupportedCause, $"oracle {o.Supported}/{o.Cause} vs loader {d.UnsupportedCause} ({d.UnsupportedReason})");
        }
    }

    // ================================================================== G2: check-card's Equipment smoke for any color (compiler O-9)
    // Kor Halberd's shape ({W} Equipment, Equip {1}, equipped creature gets +1/+0); and the same in blue, black, red and green.
    private static string Halberd(string id, string cost)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],"
            + "\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"power\":1,\"toughness\":0,\"duration\":\"whileSourceRemains\"},"
            + "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]}";

    [MtgTest]
    public static void Test_G2_CheckCard_EquipmentOfAnyColor_Passes()
    {
        foreach (var (id, cost) in new[] { ("g2_halberd_w", "{W}"), ("g2_halberd_u", "{U}"), ("g2_halberd_b", "{B}"), ("g2_halberd_r", "{R}"), ("g2_halberd_g", "{G}"), ("g2_halberd_c", "{1}") })
        {
            using var rep = JsonDocument.Parse(CheckCard.RunJson(Doc("0.14", Halberd(id, cost))));
            var r = rep.RootElement.GetProperty("results").EnumerateArray().Single();
            Assert.Equal("pass", r.GetProperty("outcome").GetString()!, $"{id} ({cost}): {r.GetProperty("reason").GetString()}");
            Assert.Contains(r.GetProperty("reason").GetString()!, "(cast, equip)");
        }
    }
}
