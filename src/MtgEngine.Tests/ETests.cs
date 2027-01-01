using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice E1 (ruling f5a33fc): tokens outside the battlefield cease to exist (CR 111.7, 704.5d), the 111.8 approximation
/// (DECISIONS D45), and the mana-pool pin (CR 106.4, 500.4). Every scenario validates state and asserts replay-from-log equality.</summary>
public static class ETests
{
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.12\",\"cards\":[" + string.Join(",", cards) + "]}";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string GainOne = "[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]";
    private static string Card(string id, string name, string types, string rest)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{0}\",\"types\":[" + types + "]," + rest + "}";
    private static string Sorcery(string id, string name, string effect, string targets = "none")
        => Card(id, name, "\"Sorcery\"", "\"abilities\":[],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]}");
    private static string Watcher(string id, string name, string on)
        => Card(id, name, "\"Enchantment\"", "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}},\"effects\":" + GainOne + "}]");

    // All cost {0}, so one main phase casts everything; the watchers are enchantments, so the only creatures are the ones a test makes.
    private const string Muster = "e_muster", Artist = "e_artist", Leave = "e_leave", Exile = "e_exile", Bounce = "e_bounce", Wrath = "e_wrath", Bear = "e_bear";
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var cards = new[]
        {
            Sorcery(Muster, "Muster Test", "{\"node\":\"createToken\",\"target\":" + You + ",\"name\":\"Soldier\",\"power\":1,\"toughness\":1,\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"colors\":[\"W\"]}"),
            Watcher(Artist, "Dies Watcher Test", "dies"),            // "Whenever a creature you control dies, you gain 1 life." (Blood Artist's trigger shape)
            Watcher(Leave, "Leave Watcher Test", "leavesBattlefield"), // "Whenever a creature you control leaves the battlefield, you gain 1 life."
            Sorcery(Exile, "Exile Test", "{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":" + TargetCreature + "}", "targetCreature"),
            Sorcery(Bounce, "Bounce Test", "{\"node\":\"moveZone\",\"destination\":\"hand\",\"target\":" + TargetCreature + "}", "targetCreature"),
            Sorcery(Wrath, "Wrath Test", "{\"node\":\"destroyAll\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}"),
            Card(Bear, "Bear Test", "\"Creature\"", "\"subtypes\":[\"Bear\"],\"power\":2,\"toughness\":2,\"abilities\":[]"),
        };
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Doc(cards)).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return _db = new CardDatabase(merged.Values);
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>Player 0, first main phase, holding every listed card (each {0}).</summary>
    private static GameEngine Game(ulong seed, GameEngine.SbaAblation sba, params string[] hand)
    {
        var deck = TestHelpers.Deck(("forest", 20));
        foreach (var c in hand.Distinct()) deck.AddRange(TestHelpers.Deck((c, 4)));
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = Db(),
            Decklists = new List<List<string>> { deck, TestHelpers.Deck(("forest", 40)) },
        });
        eng.TestSbaAblation = sba;
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        foreach (var c in hand.Distinct()) TestHelpers.DrawUntilHas(eng, 0, c);
        TestHelpers.GoToMainFor(eng, 0);
        return eng;
    }

    private static void CastResolve(GameEngine eng, string card)
    {
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, card));
        TestHelpers.ResolveAll(eng);
    }

    private static int SoldierToken(GameEngine eng)
        => eng.State.Battlefield.Single(id => eng.State.Objects[id].IsToken && eng.State.Objects[id].DefinitionId.Contains("::token::"));

    private static bool Exists(GameEngine eng, int oldId, out int at)
    {
        at = -1;
        // The token's object in its new zone: the move's new id (400.7), found from the log.
        var mv = eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.OldObjectId == oldId);
        if (mv == null) return eng.State.Objects.ContainsKey(oldId);
        at = mv.NewObject.Id;
        return eng.State.Objects.ContainsKey(mv.NewObject.Id);
    }

    // ------------------------------------------------------------------ 704.5d: the Treasure (finishes D2's deviation 5)
    [MtgTest]
    public static void Test_SliceE_Treasure_SacrificedThenCeases()
    {
        var (eng, treasure, at, _) = DTests.TreasureForRed(DTests.D2Db(), 7201);
        var mv = eng.Log.Skip(at).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == treasure);
        Assert.True(mv.NewObject.Zone == Zone.Graveyard, "sacrificed: it moved to the graveyard (701.21a)");
        var ceased = eng.Log.Skip(at).OfType<TokenCeasedEvent>().SingleOrDefault(c => c.ObjectId == mv.NewObject.Id);
        Assert.True(ceased is { Zone: Zone.Graveyard }, "704.5d: the token in the graveyard ceased to exist");
        Assert.False(eng.State.Objects.ContainsKey(mv.NewObject.Id), "no object left");
        Assert.False(eng.State.Players[0].Graveyard.Contains(mv.NewObject.Id), "nothing is left in the graveyard");
        Assert.True(eng.Log.Skip(at).OfType<StateBasedActionsEvent>().Any(b => b.Actions.Any(a => a.Rule == "704.5d" && a.ObjectId == mv.NewObject.Id)),
            "logged as a 704.5d state-based action");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_SliceE_Ablation_NoTokenCease_TreasureStays()
    {
        var (eng, treasure, at, _) = DTests.TreasureForRed(DTests.D2Db(), 7201, GameEngine.SbaAblation.NoTokenCease);
        var mv = eng.Log.Skip(at).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == treasure);
        Assert.True(eng.State.Objects.ContainsKey(mv.NewObject.Id), "ablated: the Treasure stays in the graveyard (the cease test then fails)");
    }

    // ------------------------------------------------------------------ a dying token still triggers, then ceases (111.7's note)
    private static (GameEngine Eng, int Token, int LifeBefore, int At) TokenDiesUnderWatcher(GameEngine.SbaAblation sba)
    {
        var eng = Game(7301, sba, Artist, Muster);
        CastResolve(eng, Artist);
        CastResolve(eng, Muster);
        int token = SoldierToken(eng), life = eng.State.Players[0].Life, at = eng.Log.Count;
        eng.TestMarkDamage(token, 1); // 704.5g: lethal damage
        TestHelpers.ResolveAll(eng);
        return (eng, token, life, at);
    }

    /// <summary>0.3.95: a check looks for a token off the battlefield only among the objects made since the last check that found nothing. Ablation, from one id too high: the dead token stays.</summary>
    [MtgTest]
    public static void Test_SliceE_Ablation_MadeTooHigh_ADeadTokenStays()
    {
        foreach (bool high in new[] { false, true })
        {
            var (eng, token, _, at) = TokenDiesUnderWatcher(high ? GameEngine.SbaAblation.MadeTooHigh : GameEngine.SbaAblation.None);
            var dead = eng.Log.Skip(at).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == token);
            Assert.Equal(high, eng.State.Objects.ContainsKey(dead.NewObject.Id), "704.5d: the token in the graveyard");
        }
    }

    [MtgTest]
    public static void Test_SliceE_DyingToken_TriggersDiesWatcher_ThenCeases()
    {
        var (eng, token, life, at) = TokenDiesUnderWatcher(GameEngine.SbaAblation.None);
        var tail = eng.Log.Skip(at).ToList();
        int iDies = tail.FindIndex(e => e is ObjectMovedZoneEvent m && m.OldObjectId == token && m.NewObject.Zone == Zone.Graveyard);
        int iQueued = tail.FindIndex(e => e is TriggerQueuedEvent q && q.Trigger.DefinitionId == Artist);
        int iCease = tail.FindIndex(e => e is TokenCeasedEvent);
        Assert.True(iDies >= 0 && iQueued > iDies && iCease > iQueued, "the token dies, the watcher triggers, then (next SBA check) the token ceases");
        Assert.Equal(life + 1, eng.State.Players[0].Life, "the dies trigger resolved: +1 life");
        Assert.False(Exists(eng, token, out _), "the token is gone");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_SliceE_Ablation_NoTokenCease_DyingTokenStays()
    {
        var (eng, token, life, _) = TokenDiesUnderWatcher(GameEngine.SbaAblation.NoTokenCease);
        Assert.Equal(life + 1, eng.State.Players[0].Life, "ablated: the trigger still resolves");
        Assert.True(Exists(eng, token, out _), "ablated: the token stays in the graveyard (the dies test then fails)");
    }

    // ------------------------------------------------------------------ leaves-the-battlefield trigger: look-back (603.10a), LKI
    [MtgTest]
    public static void Test_SliceE_ExiledToken_LeavesTrigger_UsesLastKnownInfo()
    {
        var eng = Game(7302, GameEngine.SbaAblation.None, Leave, Muster, Exile);
        CastResolve(eng, Leave);
        CastResolve(eng, Muster);
        int token = SoldierToken(eng), life = eng.State.Players[0].Life, at = eng.Log.Count;
        CastResolve(eng, Exile);
        var tail = eng.Log.Skip(at).ToList();
        var mv = tail.OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == token);
        Assert.True(mv.NewObject.Zone == Zone.Exile, "exiled");
        Assert.True(mv.LastKnown.DefinitionId.Contains("::token::") && mv.LastKnown.ControllerIndex == 0 && mv.LastKnown.Power == 1,
            "the move carries the token's last known information (a 1/1 creature you controlled)");
        int iQueued = tail.FindIndex(e => e is TriggerQueuedEvent q && q.Trigger.DefinitionId == Leave);
        int iCease = tail.FindIndex(e => e is TokenCeasedEvent c && c.ObjectId == mv.NewObject.Id && c.Zone == Zone.Exile);
        int iPlaced = tail.FindIndex(e => e is TriggerPlacedEvent p && p.DefinitionId == Leave);
        Assert.True(iQueued >= 0 && iCease > iQueued && iPlaced > iCease,
            "triggered on the move (matched on LKI), the token ceased, then the trigger went on the stack (704.3)");
        Assert.Equal(life + 1, eng.State.Players[0].Life, "it resolved with the token gone: +1 life");
        Assert.False(eng.State.Exile.Contains(mv.NewObject.Id) || eng.State.Objects.ContainsKey(mv.NewObject.Id), "the token is gone from exile");
        Finish(eng);
    }

    // ------------------------------------------------------------------ bounced token; a nontoken card in the same event
    [MtgTest]
    public static void Test_SliceE_BouncedToken_Ceases()
    {
        var eng = Game(7303, GameEngine.SbaAblation.None, Muster, Bounce);
        CastResolve(eng, Muster);
        int token = SoldierToken(eng), hand = eng.State.Players[0].Hand.Length;
        CastResolve(eng, Bounce);
        Assert.False(Exists(eng, token, out int newId), "the token went to its owner's hand and ceased");
        Assert.True(newId > 0 && !eng.State.Players[0].Hand.Contains(newId), "nothing of it is left in the hand");
        Assert.Equal(hand - 1, eng.State.Players[0].Hand.Length, "the hand lost only the cast Bounce Test");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_SliceE_SameEvent_NontokenCardUnaffected()
    {
        var eng = Game(7304, GameEngine.SbaAblation.None, Muster, Bear, Wrath);
        CastResolve(eng, Bear);
        CastResolve(eng, Muster);
        int token = SoldierToken(eng);
        int bear = eng.State.Battlefield.Single(id => eng.State.Objects[id].DefinitionId == Bear);
        int at = eng.Log.Count;
        CastResolve(eng, Wrath);
        var moves = eng.Log.Skip(at).OfType<ObjectMovedZoneEvent>().Where(m => m.OldObjectId == token || m.OldObjectId == bear).ToList();
        Assert.Equal(2, moves.Count, "both died in the one destroyAll event");
        int bearCard = moves.Single(m => m.OldObjectId == bear).NewObject.Id;
        Assert.True(eng.State.Players[0].Graveyard.Contains(bearCard), "the nontoken Bear card stays in the graveyard");
        Assert.False(Exists(eng, token, out _), "the token ceased");
        Assert.False(eng.Log.Skip(at).OfType<TokenCeasedEvent>().Any(c => c.ObjectId == bearCard), "no cease for a card");
        Finish(eng);
    }

    // ------------------------------------------------------------------ 111.8: declared approximation (DECISIONS D45)
    /// <summary>Names the gap: the move path has no 111.8 guard (a token that left the battlefield moving again stays put). No shipped
    /// effect can move one object twice before SBAs: spells have one effect, triggered and activated effect vocabularies have no
    /// move node, an `instead moveZone` replaces the move (one move), and a delayed trigger runs after an SBA check. This pins those
    /// facts; adding a move node to a trigger or activated ability (or a second spell effect) breaks it and reopens D45.</summary>
    [MtgTest]
    public static void Test_SliceE_111_8_Approximation_NoShippedDoubleMove()
    {
        // 0.3.48 (D83): a trigger may move only by "chosen" mode, which picks among permanents still on the battlefield when it
        // resolves, so it can't move an object that has already left; a token it returns ceases at the next SBA check (704.5d).
        Assert.Equal("triggered", string.Join(",", V06Tables.ChosenObjectNodes["moveZone"]), "D45/D83: only a trigger moves, by chosen mode");
        foreach (var d in TestHelpers.Cards().All.Concat(Db().All))
            foreach (var t in d.Triggers ?? new())
                if (t.Effect == CardEffect.EffectList)
                    foreach (var e in t.Pump?.List ?? ImmutableArray<AbilityEffect>.Empty)
                        if (e.Effect == CardEffect.MoveZoneTo) Assert.Equal("chosen", e.Word, $"D45/D83: {d.Id}'s trigger moves only a chosen permanent");
        Assert.False(DslVocabulary.ActivatedEffectNodes.Contains("moveZone"), "D45: no activated effect moves an object (sacrifice is a cost, one move)");
        foreach (var d in TestHelpers.Cards().All.Concat(Db().All))
            if (d.Supported && d.Effect == CardEffect.MoveZoneTo)
                Assert.True(d.Activated == null || d.Activated.All(a => a.Effects.All(e => e.Effect != CardEffect.MoveZoneTo)), $"D45: {d.Id} moves once");
        using var m = System.Text.Json.JsonDocument.Parse(DslCapabilities.ToJson());
        var trig = m.RootElement.GetProperty("v06").GetProperty("abilityKinds").GetProperty("triggered").GetProperty("effectsImplemented");
        Assert.True(trig.EnumerateArray().Any(e => e.GetString() == "moveZone"), "D83: the manifest offers triggered moveZone (chosen mode only)");
    }

    // ------------------------------------------------------------------ mana pool pin (user, 2026-11-26): CR 106.4, 500.4
    /// <summary>106.4: mana stays in the pool until the end of the step or phase. It survives priority passes and a spell
    /// resolving inside the step, and is gone once the step changes. (The existing Test_106_4_ManaEmpties_OnStepChange pins only
    /// the emptying.)</summary>
    [MtgTest]
    public static void Test_106_4_ManaSurvivesPassesAndResolution_WithinStep()
    {
        var eng = Game(7305, GameEngine.SbaAblation.None, Muster);
        int forest = TestHelpers.HandCardOf(eng, 0, "forest");
        TestHelpers.PlayLand(eng, 0, forest);
        TestHelpers.TapForMana(eng, 0, eng.State.Battlefield[^1]);
        Assert.Equal(1, eng.State.Players[0].Mana.Green, "{G} in the pool");
        int turn = eng.State.TurnNumber;
        int passes = eng.Log.OfType<PriorityPassedEvent>().Count();
        CastResolve(eng, Muster); // {0}: the {G} is not spent; both players pass and the spell resolves
        Assert.True(eng.Log.OfType<PriorityPassedEvent>().Count() >= passes + 2, "both players passed priority");
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(), "a spell resolved");
        Assert.True(eng.State.Step == TurnStep.Main1 && eng.State.TurnNumber == turn, "still the same main phase");
        Assert.Equal(1, eng.State.Players[0].Mana.Green, "the {G} survived the passes and the resolution");
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.BeginningOfCombat && e.Pending is PriorityActionRequest);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "the pool emptied when the phase ended (106.4)");
        Finish(eng);
    }
}
