using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice F (ruling 8fc04fd): adventurer cards (CR 716) and INT-8. Every scenario validates state and asserts
/// replay-from-log equality.</summary>
public static class FTests
{
    private static string Doc(string ver, params string[] cards) => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + string.Join(",", cards) + "]}";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private static string Gain(int n) => "{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}]}";
    private static string Adv(string name, string type, string spell)
        => "{\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[\"" + type + "\"],\"subtypes\":[\"Adventure\"],\"text\":\"\",\"spell\":" + spell + "}";
    private static string Adventurer(string id, string name, string types, string rest, string adventure)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "],\"layout\":\"adventure\","
            + rest + "\"abilities\":[],\"adventure\":" + adventure + "}";

    // Test adventurers, all {0} // {0}. Knight's Gift is an instant (no target); Hunter's Shot a sorcery with a target (fizzle);
    // Charm's Wish sits on an enchantment (ruling 8fc04fd Q2: any permanent card).
    internal const string Knight = "f_knight", Hunter = "f_hunter", Charm = "f_charm", Bear = "f_bear", Cancel = "f_cancel", Twin = "f_twin", Bounce = "f_bounce";
    internal static readonly string KnightCard = Adventurer(Knight, "Test Knight", "\"Creature\"", "\"subtypes\":[\"Knight\"],\"power\":2,\"toughness\":2,",
        Adv("Knight's Gift", "Instant", Gain(2)));
    internal static readonly string HunterCard = Adventurer(Hunter, "Test Hunter", "\"Creature\"", "\"subtypes\":[\"Human\"],\"power\":3,\"toughness\":3,",
        Adv("Hunter's Shot", "Sorcery", "{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":" + TargetCreature + "}]}"));
    internal static readonly string CharmCard = Adventurer(Charm, "Test Charm", "\"Enchantment\"", "", Adv("Charm's Wish", "Sorcery", Gain(1)));
    private static string Plain(string id, string name, string types, string rest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]," + rest + "}";
    private static readonly string[] Others =
    {
        Plain(Bear, "Test Bear", "\"Creature\"", "\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2,\"abilities\":[]"),
        Plain(Cancel, "Test Cancel", "\"Instant\"", "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}"),
        Plain(Twin, "Test Twin", "\"Instant\"", "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"newTargets\":\"same\",\"node\":\"copySpell\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}"),
        Plain(Bounce, "Test Bounce", "\"Sorcery\"", "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":" + TargetCreature + "}]}"),
    };

    private static CardDatabase? _db;
    internal static CardDatabase Db(params string[] extraDocs)
    {
        if (extraDocs.Length == 0 && _db != null) return _db;
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var doc in new[] { Doc("0.13", new[] { KnightCard, HunterCard, CharmCard }.Concat(Others).ToArray()) }.Concat(extraDocs))
            foreach (var d in DslLoader.LoadFromJson(doc).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        var db = new CardDatabase(merged.Values);
        if (extraDocs.Length == 0) _db = db;
        return db;
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>Player 0 in their first main phase holding every listed card; player 1 holds only forests.</summary>
    private static GameEngine Game(ulong seed, CardDatabase db, params string[] hand)
    {
        var deck = TestHelpers.Deck(("forest", 20));
        foreach (var c in hand.Distinct()) deck.AddRange(TestHelpers.Deck((c, 4)));
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = db,
            Decklists = new List<List<string>> { deck, TestHelpers.Deck(("forest", 40)) },
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        foreach (var c in hand.Distinct()) TestHelpers.DrawUntilHas(eng, 0, c);
        TestHelpers.GoToMainFor(eng, 0);
        return eng;
    }

    private static PriorityActionRequest Prio(GameEngine eng)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        return eng.Pending as PriorityActionRequest ?? throw new Exception($"expected priority, got {eng.Pending?.GetType().Name}");
    }

    private static int InHand(GameEngine eng, string id) => TestHelpers.HandCardOf(eng, 0, id);
    private static ObjectMovedZoneEvent LastMoveOf(GameEngine eng, int oldId) => eng.Log.OfType<ObjectMovedZoneEvent>().Last(m => m.OldObjectId == oldId);
    private static int StackObj(GameEngine eng, int handId) => LastMoveOf(eng, handId).NewObject.Id;

    /// <summary>Cast `card` as an Adventure; returns its stack object id.</summary>
    private static int CastAdventure(GameEngine eng, string card, int? target = null)
    {
        int h = InHand(eng, card);
        TestHelpers.Cast(eng, 0, h, target, PriorityActionType.CastAdventure);
        return StackObj(eng, h);
    }

    private static bool PermissionFor(GameEngine eng, int exileId, int player)
        => eng.State.PlayPermissions?.Any(p => p.ObjectId == exileId && p.Player == player) ?? false;

    // ------------------------------------------------------------------ load and gates (schema v0.13, I13)
    [MtgTest]
    public static void Test_F_Load_AdventurerCard_V013_AndGates()
    {
        var db = DslLoader.LoadFromJson(Doc("0.13", KnightCard, CharmCard));
        var k = db.Get(Knight);
        Assert.True(k.Supported && k.AdventureId == Knight + "::adventure", "loads with its Adventure: " + k.UnsupportedReason);
        var a = db.Get(k.AdventureId!);
        Assert.Equal("Knight's Gift|Instant|Adventure|" + Knight, $"{a.Name}|{a.Types![0]}|{a.Subtypes![0]}|{a.AdventureOf}", "the alternative characteristics (716.2)");
        Assert.True(a.Effect == CardEffect.GainLife && a.EffectValue == 2, "the Adventure's spell");
        Assert.True(k.IsCreature && k.Power == 2 && k.Effect == CardEffect.None, "the normal characteristics (716.4)");
        Assert.True(db.Get(Charm).Supported && db.Get(Charm).IsEnchantment, "an enchantment adventurer loads (ruling 8fc04fd Q2)");
        var old = DslLoader.LoadFromJson(Doc("0.12", KnightCard)).Get(Knight);
        Assert.False(old.Supported, "0.12: adventure is not a 0.12 card field (I13)");
        Assert.Contains(old.UnsupportedReason ?? "", "adventure");
        // Structure: an Instant adventurer, a missing layout, a wrong subtype, an unknown field.
        foreach (var (bad, why) in new[]
        {
            (KnightCard.Replace("\"types\":[\"Creature\"],\"layout\"", "\"types\":[\"Sorcery\"],\"layout\""), "permanent card"),
            (KnightCard.Replace("\"layout\":\"adventure\",", ""), "needs layout"),
            (KnightCard.Replace("\"subtypes\":[\"Adventure\"]", "\"subtypes\":[\"Arcane\"]"), "subtypes must be exactly"),
            (KnightCard.Replace("\"text\":\"\",\"spell\"", "\"power\":1,\"spell\""), "unknown adventure field"),
        })
        {
            var d = DslLoader.LoadFromJson(Doc("0.13", bad)).Get(Knight);
            Assert.False(d.Supported, why);
            Assert.Contains(d.UnsupportedReason ?? "", why);
            Assert.Equal(RejectionCauses.Structure, d.UnsupportedCause ?? "", why + ": Structure");
        }
        using var rep = JsonDocument.Parse(CheckCard.RunJson(Doc("0.13", KnightCard)));
        var rs = rep.RootElement.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(1, rs.Count, "one card (716.2c): the Adventure is reported with it");
        Assert.Equal("pass", rs[0].GetProperty("outcome").GetString()!, "check-card passes");
        Assert.Contains(rs[0].GetProperty("reason").GetString()!, "adventure: smoke scenario completed");
    }

    [MtgTest]
    public static void Test_F_Oracle_AgreesOnAdventureCards()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var cases = new[]
        {
            ("0.13", KnightCard), ("0.13", HunterCard), ("0.13", CharmCard), ("0.12", KnightCard),
            ("0.13", KnightCard.Replace("\"layout\":\"adventure\",", "")),
            ("0.13", KnightCard.Replace("\"types\":[\"Creature\"],\"layout\"", "\"types\":[\"Land\"],\"layout\"")),
            ("0.12", KnightCard.Replace(",\"adventure\":" + Adv("Knight's Gift", "Instant", Gain(2)), "")),
        };
        foreach (var (ver, card) in cases)
        {
            string cid; using (var cj = JsonDocument.Parse(card)) cid = cj.RootElement.GetProperty("id").GetString()!;
            var d = DslLoader.LoadFromJson(Doc(ver, card)).Get(cid);
            var o = oracle.Check(card, ver);
            string loader = d.Supported ? "pass" : d.UnsupportedCause ?? "?";
            Assert.Equal(loader, o.Supported ? "pass" : o.Cause ?? "?", $"oracle vs loader at {ver}: {d.UnsupportedReason}");
        }
    }

    // ------------------------------------------------------------------ 716.3: both offered; 716.3a: the Adventure's own timing
    [MtgTest]
    public static void Test_F_Offer_BothCasts_AdventureTimingIsItsOwn()
    {
        var eng = Game(8101, Db(), Knight, Hunter, Bear);
        int k = InHand(eng, Knight), hu = InHand(eng, Hunter);
        var p = Prio(eng);
        Assert.True(p.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == k), "the creature, at sorcery speed in your main phase");
        Assert.True(p.Available.Any(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == k && a.DefinitionId == Knight + "::adventure"),
            "the Adventure (716.3)");
        Assert.False(p.Available.Any(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == hu),
            "Hunter's Shot needs a target creature and there is none (716.3a: only the Adventure is evaluated)");
        TestHelpers.Cast(eng, 0, InHand(eng, Bear)); // a creature on the stack: sorcery-speed casts are closed now
        p = Prio(eng);
        Assert.True(p.PlayerIndex == 0 && !eng.State.Stack.IsEmpty, "holding priority with Test Bear on the stack");
        Assert.True(p.Available.Any(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == k), "Knight's Gift is an instant: castable now");
        Assert.False(p.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == k), "Test Knight is a creature: not now (307.1)");
        Finish(eng);
    }

    // ------------------------------------------------------------------ 716.3b / 716.4: characteristics on the stack and elsewhere
    private static void AdventureCharacteristicsOnStack(EffectHooks.FAblation abl)
    {
        EffectHooks.TestFAblation = abl;
        try
        {
            var eng = Game(8102, Db(), Knight);
            int h = InHand(eng, Knight);
            Assert.True(EffectHooks.TryEffectiveDef(eng.State.Objects[h], eng.State, eng.Cards, out var inHand) && inHand!.Name == "Test Knight", "in hand: the normal characteristics (716.4)");
            int so = CastAdventure(eng, Knight);
            var obj = eng.State.Objects[so];
            Assert.True(obj.AsAdventure && obj.Zone == Zone.Stack, "on the stack as an Adventure");
            Assert.True(eng.State.Stack[^1].DefinitionId == Knight + "::adventure", "the stack item is the Adventure");
            Assert.True(EffectHooks.TryEffectiveDef(obj, eng.State, eng.Cards, out var onStack) && onStack != null, "a definition");
            Assert.Equal("Knight's Gift|Instant|0", $"{onStack!.Name}|{string.Join(",", onStack.Types!)}|{onStack.Power ?? 0}",
                "716.3b: only the alternative characteristics (name, type, no power)");
            Finish(eng);
        }
        finally { EffectHooks.TestFAblation = EffectHooks.FAblation.None; }
    }

    [MtgTest]
    public static void Test_F_716_3b_StackHasOnlyTheAdventuresCharacteristics() => AdventureCharacteristicsOnStack(EffectHooks.FAblation.None);

    [MtgTest]
    public static void Test_F_Ablation_IgnoreAsAdventure_Fails()
    {
        try { AdventureCharacteristicsOnStack(EffectHooks.FAblation.IgnoreAsAdventure); }
        catch (Exception e) { Console.WriteLine("  ablation IgnoreAsAdventure: " + e.Message); return; }
        throw new Exception("ablated: the 716.3b test should fail");
    }

    // ------------------------------------------------------------------ 716.3d: resolve to exile, permission, cast the creature
    private static (GameEngine Eng, int ExileId, int LifeBefore) ResolveKnightsGift(EffectHooks.FAblation abl, ulong seed = 8103)
    {
        EffectHooks.TestFAblation = abl;
        try
        {
            var eng = Game(seed, Db(), Knight);
            int life = eng.State.Players[0].Life;
            int so = CastAdventure(eng, Knight);
            TestHelpers.ResolveAll(eng);
            return (eng, LastMoveOf(eng, so).NewObject.Id, life);
        }
        finally { EffectHooks.TestFAblation = EffectHooks.FAblation.None; }
    }

    [MtgTest]
    public static void Test_F_Resolve_ExiledWithPermission_ThenCastCreatureFromExile()
    {
        var (eng, ex, life) = ResolveKnightsGift(EffectHooks.FAblation.None);
        Assert.Equal(life + 2, eng.State.Players[0].Life, "Knight's Gift resolved");
        Assert.True(eng.State.Exile.Contains(ex) && eng.State.Objects[ex].DefinitionId == Knight, "716.3d: exiled instead of the graveyard");
        Assert.False(eng.State.Objects[ex].AsAdventure, "716.4: in exile it has its normal characteristics");
        Assert.True(PermissionFor(eng, ex, 0), "its controller may play it while it stays exiled");
        var g = eng.Log.OfType<PlayPermissionGrantedEvent>().Single();
        Assert.True(g.ObjectId == ex && g.Player == 0 && g.Rule == "716.3d", "logged as a fact");
        Finish(eng);
        var p = Prio(eng);
        Assert.True(p.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == ex), "cast Test Knight from exile");
        Assert.False(p.Available.Any(a => a.Type == PriorityActionType.CastAdventure && a.CardObjectId == ex), "never as an Adventure this way (716.3d)");
        var noAdv = eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.CastAdventure, ex));
        Assert.False(noAdv.Ok, "CastAdventure from exile is rejected");
        Finish(eng);
        TestHelpers.Cast(eng, 0, ex);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == Knight), "Test Knight is on the battlefield");
        Assert.True(eng.State.PlayPermissions == null, "the permission ended when the card left exile");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_F_Ablation_NoAdventureExile_Fails()
    {
        var (eng, ex, _) = ResolveKnightsGift(EffectHooks.FAblation.NoAdventureExile);
        Assert.True(eng.State.Players[0].Graveyard.Contains(ex), "ablated: Knight's Gift goes to the graveyard (the resolve test then fails)");
    }

    [MtgTest]
    public static void Test_F_Ablation_NoPermission_Fails()
    {
        var (eng, ex, _) = ResolveKnightsGift(EffectHooks.FAblation.NoPermission);
        Assert.True(eng.State.Exile.Contains(ex) && !PermissionFor(eng, ex, 0), "ablated: exiled, but no permission");
        Assert.False(Prio(eng).Available.Any(a => a.CardObjectId == ex), "ablated: not castable from exile (the cast-from-exile test then fails)");
    }

    [MtgTest]
    public static void Test_F_EnchantmentAdventurer_ResolvesToExile_CastFromExile()
    {
        var eng = Game(8104, Db(), Charm);
        int life = eng.State.Players[0].Life;
        int so = CastAdventure(eng, Charm);
        TestHelpers.ResolveAll(eng);
        int ex = LastMoveOf(eng, so).NewObject.Id;
        Assert.True(eng.State.Players[0].Life == life + 1 && PermissionFor(eng, ex, 0), "Charm's Wish resolved; Test Charm exiled with a permission");
        TestHelpers.Cast(eng, 0, ex);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == Charm), "the enchantment is on the battlefield");
        Finish(eng);
    }

    // ------------------------------------------------------------------ countered, fizzled: graveyard, no permission (716.3d level 1)
    [MtgTest]
    public static void Test_F_Countered_GoesToGraveyard_NoPermission()
    {
        var eng = Game(8105, Db(), Knight, Cancel);
        int so = CastAdventure(eng, Knight);
        TestHelpers.Cast(eng, 0, InHand(eng, Cancel), eng.State.Stack[^1].StackId);
        TestHelpers.ResolveAll(eng);
        var mv = LastMoveOf(eng, so);
        Assert.True(mv.NewObject.Zone == Zone.Graveyard && eng.State.Players[0].Graveyard.Contains(mv.NewObject.Id), "countered: the owner's graveyard");
        Assert.True(eng.State.PlayPermissions == null && !eng.Log.OfType<PlayPermissionGrantedEvent>().Any(), "no permission");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_F_Fizzled_GoesToGraveyard_NoPermission()
    {
        var eng = Game(8106, Db(), Hunter, Bear, Bounce);
        TestHelpers.Cast(eng, 0, InHand(eng, Bear));
        TestHelpers.ResolveAll(eng);
        int bear = eng.State.Battlefield.Single(id => eng.State.Objects[id].DefinitionId == Bear);
        // Hunter's Shot targets the Bear; with it on the stack, lethal damage is marked on the Bear (test hook), so the target is gone.
        int so = CastAdventure(eng, Hunter, bear);
        eng.TestMarkDamage(bear, 5); // the target dies (704.5g) before resolution
        TestHelpers.ResolveAll(eng);
        var mv = LastMoveOf(eng, so);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Fizzle), "608.2b: no legal target");
        Assert.True(mv.NewObject.Zone == Zone.Graveyard, "fizzled: the owner's graveyard");
        Assert.True(eng.State.PlayPermissions == null, "no permission");
        Finish(eng);
    }

    // ------------------------------------------------------------------ the permission ends when the card leaves exile (400.7)
    [MtgTest]
    public static void Test_F_PermissionEnds_WhenCardLeavesExile()
    {
        var (eng, ex, _) = ResolveKnightsGift(EffectHooks.FAblation.None, 8107);
        Assert.True(PermissionFor(eng, ex, 0), "granted");
        eng.TestMoveObject(ex, Zone.Graveyard); // another effect moves it (test hook; no shipped effect moves cards out of exile)
        Assert.True(eng.State.PlayPermissions == null, "the new object has no permission (400.7)");
        int gy = LastMoveOf(eng, ex).NewObject.Id;
        Assert.False(Prio(eng).Available.Any(a => a.CardObjectId == gy || a.CardObjectId == ex), "nothing to cast from exile or the graveyard");
        Finish(eng);
    }

    // ------------------------------------------------------------------ copy (716.3c) and D47 (I17's shortcut)
    [MtgTest]
    public static void Test_F_Copy_IsAnAdventure_CeasesWithoutExile_D47()
    {
        var eng = Game(8108, Db(), Knight, Twin);
        int life = eng.State.Players[0].Life;
        int so = CastAdventure(eng, Knight);
        TestHelpers.Cast(eng, 0, InHand(eng, Twin), eng.State.Stack[^1].StackId);
        int at = eng.Log.Count;
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(at).OfType<SpellCopiedEvent>().Single();
        Assert.True(copied.Copy.AsAdventure && copied.Copy.IsCopy && copied.Copy.DefinitionId == Knight + "::adventure",
            "716.3c: the copy is an Adventure with the alternative characteristics");
        Assert.Equal(life + 4, eng.State.Players[0].Life, "the copy and the original both resolved (+2 each)");
        Assert.False(eng.State.Objects.ContainsKey(copied.Copy.Id), "the copy ceased (I17)");
        Assert.False(eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copied.Copy.Id),
            "D47 (declared approximation): no 'put into exile' move for the copy (INT-8: it is exiled, then ceases as an SBA)");
        int ex = LastMoveOf(eng, so).NewObject.Id;
        Assert.Equal(1, eng.State.PlayPermissions?.Count ?? 0, "one permission: the card, not the copy");
        Assert.True(PermissionFor(eng, ex, 0), "for the original card in exile");
        Finish(eng);
    }

    // ------------------------------------------------------------------ 616.1, both orders on the stack->exile move
    // Two replacements apply to "a card would be put into exile from the stack": one puts it into its owner's hand, one on the
    // bottom of its library. The affected card's controller orders them (616.1); whichever applies, it isn't in exile, so no
    // permission (716.3d: "for as long as that card remains exiled").
    private static string Redirect(string id, string name, string dest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"stack\",\"toZone\":\"exile\"},"
            + "\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + dest + "\"},\"duration\":\"indefinite\"}]}";

    private static void BothOrders(bool handFirst)
    {
        var db = Db(Doc("0.2", Redirect("f_toHand", "Hand Redirect", "hand"), Redirect("f_toLib", "Library Redirect", "libraryBottom")));
        var eng = Game(handFirst ? 8109UL : 8110UL, db, Knight, "f_toHand", "f_toLib");
        TestHelpers.Cast(eng, 0, InHand(eng, "f_toHand")); TestHelpers.ResolveAll(eng);
        TestHelpers.Cast(eng, 0, InHand(eng, "f_toLib")); TestHelpers.ResolveAll(eng);
        int so = CastAdventure(eng, Knight);
        // Pass priority until the 616.1 choice for the Adventure's exile move.
        int guard = 0;
        while (eng.Pending is not ReplacementOrderRequest && guard++ < 20)
        {
            var p = Prio(eng);
            Assert.True(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
        }
        var req = eng.Pending as ReplacementOrderRequest ?? throw new Exception("616.1: a replacement order choice for the exile move");
        Assert.Equal(0, req.PlayerIndex, "the affected card's controller chooses (616.1)");
        Assert.Equal(2, req.CandidateReplacementIds.Length, "both apply");
        int handId = eng.State.ReplacementEffects.Single(r => req.CandidateReplacementIds.Contains(r.Id) && eng.State.Objects.TryGetValue(r.SourceObjectId, out var src) && src.DefinitionId == "f_toHand").Id;
        var order = handFirst ? req.CandidateReplacementIds.OrderBy(i => i == handId ? 0 : 1) : req.CandidateReplacementIds.OrderBy(i => i == handId ? 1 : 0);
        Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, order.ToImmutableArray())).Ok, "order");
        TestHelpers.AutoHandleNonPriority(eng);
        var mv = LastMoveOf(eng, so);
        if (handFirst) Assert.True(mv.NewObject.Zone == Zone.Hand && eng.State.Players[0].Hand.Contains(mv.NewObject.Id), "hand first: in the hand");
        else Assert.True(mv.NewObject.Zone == Zone.Library && eng.State.Players[0].Library[^1] == mv.NewObject.Id, "library first: on the bottom of the library");
        Assert.True(eng.State.PlayPermissions == null && !eng.Log.OfType<PlayPermissionGrantedEvent>().Any(), "not in exile: no permission");
        Assert.Equal(1, eng.Log.OfType<ObjectMovedZoneEvent>().Count(m => m.OldObjectId == so), "one move (616.1: one replacement applied)");
        Finish(eng);
    }

    [MtgTest] public static void Test_F_616_1_StackToExile_HandFirst() => BothOrders(true);
    [MtgTest] public static void Test_F_616_1_StackToExile_LibraryFirst() => BothOrders(false);

    // ================================================================== G0 (ruling eb03fc5): a paused counter, resumed
    // An Adventure counterspell (the shape of Hypnotic Sprite // Mesmeric Glare) counters Test Bear. Two replacements apply to
    // "a spell would be put into a graveyard from the stack" (hand / library bottom), so the countered spell's move pauses for
    // the 616.1 choice. On resume, the counterspell itself must still go to exile with its permission (716.3d, I18).
    internal const string Sprite = "g_sprite";
    internal static readonly string SpriteCard = Adventurer(Sprite, "Test Sprite", "\"Creature\"", "\"subtypes\":[\"Faerie\"],\"power\":1,\"toughness\":1,",
        Adv("Test Glare", "Instant", "{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}"));
    private static string RedirectFromStackToGrave(string id, string name, string dest)
        => Redirect(id, name, dest).Replace("\"toZone\":\"exile\"", "\"toZone\":\"graveyard\"");

    private static void PausedCounter(bool handFirst, GameEngine.GAblation abl)
    {
        var db = Db(Doc("0.13", SpriteCard), Doc("0.2", RedirectFromStackToGrave("g_toHand", "Hand Redirect G", "hand"), RedirectFromStackToGrave("g_toLib", "Library Redirect G", "libraryBottom")));
        var eng = Game(handFirst ? 8201UL : 8202UL, db, Sprite, Bear, "g_toHand", "g_toLib");
        eng.TestGAblation = abl;
        TestHelpers.Cast(eng, 0, InHand(eng, "g_toHand")); TestHelpers.ResolveAll(eng);
        TestHelpers.Cast(eng, 0, InHand(eng, "g_toLib")); TestHelpers.ResolveAll(eng);
        int bearHand = InHand(eng, Bear);
        TestHelpers.Cast(eng, 0, bearHand);
        int bearStack = StackObj(eng, bearHand);
        int counter = CastAdventure(eng, Sprite, eng.State.Stack[^1].StackId);
        int guard = 0;
        while (eng.Pending is not ReplacementOrderRequest && guard++ < 20)
        {
            var p = Prio(eng);
            Assert.True(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)).Ok, "pass");
        }
        var req = eng.Pending as ReplacementOrderRequest ?? throw new Exception("616.1: the countered spell's move pauses");
        Assert.Equal(2, req.CandidateReplacementIds.Length, "both replacements apply to the countered spell");
        int handId = eng.State.ReplacementEffects.Single(r => req.CandidateReplacementIds.Contains(r.Id) && eng.State.Objects.TryGetValue(r.SourceObjectId, out var src) && src.DefinitionId == "g_toHand").Id;
        var order = handFirst ? req.CandidateReplacementIds.OrderBy(i => i == handId ? 0 : 1) : req.CandidateReplacementIds.OrderBy(i => i == handId ? 1 : 0);
        Assert.True(eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0, order.ToImmutableArray())).Ok, "order");
        TestHelpers.AutoHandleNonPriority(eng);
        var bearMv = LastMoveOf(eng, bearStack);
        if (handFirst) Assert.True(bearMv.NewObject.Zone == Zone.Hand, "the countered Bear went where the chosen replacement sent it: hand");
        else Assert.True(bearMv.NewObject.Zone == Zone.Library, "the countered Bear went where the chosen replacement sent it: library");
        var cMv = LastMoveOf(eng, counter);
        Assert.True(cMv.NewObject.Zone == Zone.Exile, "the resumed Adventure counterspell is exiled (716.3d)");
        Assert.True(PermissionFor(eng, cMv.NewObject.Id, 0), "with its permission");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Counter), "resolved as a counter");
        Finish(eng);
    }

    [MtgTest] public static void Test_G0_PausedCounter_AdventureExiled_HandFirst() => PausedCounter(true, GameEngine.GAblation.None);
    [MtgTest] public static void Test_G0_PausedCounter_AdventureExiled_LibraryFirst() => PausedCounter(false, GameEngine.GAblation.None);

    [MtgTest]
    public static void Test_G0_Ablation_CounterResumeToGraveyard_Fails()
    {
        try { PausedCounter(true, GameEngine.GAblation.CounterResumeToGraveyard); }
        catch (Exception e) { Console.WriteLine("  ablation CounterResumeToGraveyard: " + e.Message); return; }
        throw new Exception("ablated: the paused-counter test should fail");
    }
}
