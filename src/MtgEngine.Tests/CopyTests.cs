using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Copy effects slice (card-DSL v0.2, CR 707): Clone-style enter-as-copy
// (copyPermanent on a creature spell), copy-tokens (copyPermanent on a
// non-creature spell: a fresh token enters as the copy), Twincast-style
// stack copies (copySpell, same targets or 707.10b choose-new-targets).
// Copied characteristics read through the EffectHooks overlay
// (TryEffectiveDef); copies live in GameState.CopyEffects as a fold of
// Copied/CopyRetired facts. Deferred: X-cost sources (moot — ManaCost
// cannot represent X).
// Test-shape rule: copy cards are deliberately-cast CREATURES (clone),
// SORCERIES (copy tokens) or INSTANTS (twincast), mono-color costs,
// forest/island (mine) + swamp/forest (opp) decks.

namespace MtgEngine.Tests;

public static class CopyTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string CopyPermEffect(string exceptJson = "", string plusJson = "")
        => "{\"node\":\"copyPermanent\",\"target\":\"targetCreature\"" + exceptJson + plusJson + "}";

    private static string Clone(string id = "t_clone", string name = "Clone Beast", string cost = "{2}{G}",
        int p = 0, int t = 0, string exceptJson = "", string plusJson = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[],"
            + "\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + CopyPermEffect(exceptJson, plusJson) + "]}}";

    private static string Twin(string id = "t_twin", string name = "Twincast Test", string cost = "{1}{U}{U}",
        string newTargets = "same", bool withTargets = true)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Instant\"],\"subtypes\":[],"
            + "\"abilities\":[],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"copySpell\",\"target\":\"targetSpell\""
            + (withTargets ? ",\"newTargets\":\"" + newTargets + "\"" : "") + "}]}}";

    private static string TokenCopy(string id = "t_tokcopy", string name = "Token Copy", string cost = "{2}{G}",
        string exceptJson = "", string plusJson = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Sorcery\"],\"subtypes\":[],"
            + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + CopyPermEffect(exceptJson, plusJson) + "]}}";

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static List<string> Mine(params (string id, int n)[] parts)
        => TestHelpers.Deck(parts);

    private static readonly List<string> OppBase =
        TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2));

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

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    /// <summary>Cast twin onto a live stack spell: no phase jumps (GoToMainFor /
    /// EnsureMana would pass priority around and resolve the stack first).</summary>
    private static int CastTwinOnStack(GameEngine eng, int stackId, string twinId = "t_twin")
    {
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, twinId);
        if (hid < 0) throw new Exception($"0 never drew {twinId}");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, hid, stackId);
        return mark;
    }

    /// <summary>Cast the named card from the player's hand for the fixed target; returns the pre-cast log size.</summary>
    private static int CastFor(GameEngine eng, int player, string defId, int target)
    {
        TestHelpers.DrawUntilHas(eng, player, defId, 1);
        TestHelpers.GoToMainFor(eng, player);
        var db = eng.Cards;
        EnsureMana(eng, player, db.Get(defId).Cost ?? ManaCost.Zero);
        int hid = TestHelpers.HandCardOf(eng, player, defId);
        if (hid < 0) throw new Exception($"{player} never drew {defId}");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, player, hid, target);
        return mark;
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        FuzzTests.ValidateStateObserver?.Invoke(eng); // A2 order gate collects scenario engines
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    // --- loader bindings ---

    [MtgTest]
    public static void Test_Copy_BindAll()
    {
        var db = Overlay(Clone(), Twin());
        var c = db.Get("t_clone");
        Assert.Equal(CardEffect.CopyPermanent, c.Effect);
        Assert.Equal(1, c.TargetsRequired);
        Assert.Equal("creature", c.TargetType);
        Assert.True(c.IsCreature, "clone shape keeps the creature kind");
        Assert.True(c.CopyExceptKeywords == null && c.CopyExceptTypes == null && c.CopyPlusCounters == 0, "plain clone has no exceptions");
        var t = db.Get("t_twin");
        Assert.Equal(CardEffect.CopySpell, t.Effect);
        Assert.Equal(1, t.TargetsRequired);
        Assert.Equal("spell", t.TargetType);
        Assert.Equal("same", t.CopyNewTargets);
        // Except + counters bind.
        var db2 = Overlay(Clone("t_clone2", "Clone X", "{2}{G}", 0, 0,
            ",\"except\":{\"keywords\":[\"flying\"],\"types\":[\"Bird\"]}",
            ",\"plusCounters\":{\"kind\":\"p1p1\",\"count\":2}"));
        var c2 = db2.Get("t_clone2");
        Assert.True(c2.Supported, c2.UnsupportedReason ?? "");
        Assert.True(c2.CopyExceptKeywords!.SequenceEqual(new[] { "flying" }), "except keywords bind");
        Assert.True(c2.CopyExceptTypes!.SequenceEqual(new[] { "Bird" }), "except types bind");
        Assert.Equal(2, c2.CopyPlusCounters);
    }

    [MtgTest]
    public static void Test_Copy_ChooseAndTokenBind()
    {
        // newTargets choose binds on instants; the token shape (copyPermanent
        // on a non-creature spell) binds with the same 707.2 params.
        var db = Overlay(
            Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"),
            TokenCopy("t_tokcopy", "Token Copy", "{2}{G}"),
            TokenCopy("t_tokfly", "Sky Token", "{2}{G}", ",\"except\":{\"keywords\":[\"flying\"]}",
                ",\"plusCounters\":{\"kind\":\"p1p1\",\"count\":2}"));
        var tc = db.Get("t_twinC");
        Assert.True(tc.Supported, tc.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.CopySpell, tc.Effect);
        Assert.Equal("choose", tc.CopyNewTargets);
        var tk = db.Get("t_tokcopy");
        Assert.True(tk.Supported, tk.UnsupportedReason ?? "");
        Assert.Equal(CardEffect.CopyPermanent, tk.Effect);
        Assert.False(tk.IsCreature, "token shape is a non-creature spell");
        Assert.Equal(1, tk.TargetsRequired);
        Assert.Equal("creature", tk.TargetType);
        Assert.True(tk.CopyExceptKeywords == null && tk.CopyPlusCounters == 0, "plain token has no exceptions");
        var tf = db.Get("t_tokfly");
        Assert.True(tf.Supported, tf.UnsupportedReason ?? "");
        Assert.True(tf.CopyExceptKeywords!.SequenceEqual(new[] { "flying" }), "token except binds");
        Assert.Equal(2, tf.CopyPlusCounters);
    }

    [MtgTest]
    public static void Test_Copy_RejectDeferredAndBadPairings()
    {
        var cases = new (string id, string card, string needle)[]
        {
            // Unknown newTargets stays rejected (choose|same are the vocabulary).
            ("x_nx", Twin("x_nx", "X", "{1}{U}{U}", "bogus"), "newTargets"),
            // Unknown pairing targets.
            ("x_tp", Twin("x_tp", "X", "{1}{U}{U}").Replace("\"target\":\"targetSpell\"", "\"target\":\"targetCreature\""), "targetCreature"),
            ("x_cp", Clone("x_cp").Replace("\"targets\":\"targetCreature\"", "\"targets\":\"none\""), "spell body"),
            // Spell body on a non-copy creature stays rejected.
            ("x_sb", Critter("x_sb", "X", "{3}", 2, 2, "")
                .Replace("\"abilities\":[]", "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}"), "spell body on a non-spell card"),
            // Bad except / plusCounters params.
            ("x_ek", Clone("x_ek", "X", "{2}{G}", 0, 0, ",\"except\":{\"keywords\":[\"vaporous\"]}"), "except keyword"),
            ("x_et", Clone("x_et", "X", "{2}{G}", 0, 0, ",\"except\":{\"types\":[\"\"]}"), "except.types"),
            ("x_pk", Clone("x_pk", "X", "{2}{G}", 0, 0, "", ",\"plusCounters\":{\"kind\":\"poison\",\"count\":1}"), "p1p1"),
            ("x_pc", Clone("x_pc", "X", "{2}{G}", 0, 0, "", ",\"plusCounters\":{\"kind\":\"p1p1\",\"count\":0}"), "count >= 1"),
        };
        foreach (var (id, card, needle) in cases)
        {
            var d = DslLoader.LoadFromJson(Doc(card)).Get(id);
            Assert.False(d.Supported, id + " must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", needle, id);
        }
    }

    [MtgTest]
    public static void Test_Copy_RejectUnknownNodes()
    {
        string Bad(string id, string effJson)
        {
            string card = "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"X\",\"manaCost\":\"{3}\",\"types\":[\"Sorcery\"],\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[" + effJson + "]}}";
            return DslLoader.LoadFromJson(Doc(card)).Get(id).UnsupportedReason ?? "";
        }
        Assert.Contains(Bad("x_cn", "{\"node\":\"clone\",\"target\":\"targetCreature\"}"), "clone");
    }

    // --- engine walkthroughs ---

    [MtgTest]
    public static void Test_Copy_CloneEntersAsCopy()
    {
        var db = Overlay(Clone());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4)), new List<string>(OppBase), 601);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int mark = CastFor(eng, 0, "t_clone", bear);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield
                && m.NewObject.DefinitionId == "t_clone");
        Assert.NotNull(entered, "clone never entered");
        var copy = eng.Log.Skip(mark).OfType<CopiedEvent>()
            .FirstOrDefault(c => c.Entry.ObjectId == entered!.NewObject.Id);
        Assert.NotNull(copy, "no CopiedEvent for the clone");
        Assert.Equal("grizzly", copy!.Entry.CopiedDefId);
        Assert.Equal(entered!.Seq, copy.Entry.Timestamp, "copy timestamp is the entering event's Seq");
        var eo = eng.State.Objects[entered.NewObject.Id];
        Assert.Equal(2, EffectHooks.FullPower(eo, eng.State, db), "clone P/T must be the model's printed 2/2");
        Assert.Equal(2, EffectHooks.FullToughness(eo, eng.State, db));
        Assert.True(EffectHooks.IsCreatureDerived(eo, eng.State, db), "clone of a creature is a creature");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.EnterBattlefield));
        Assert.True(eng.State.Battlefield.Contains(entered.NewObject.Id), "clone stays on the battlefield");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CloneOfPumpedIgnoresPumpButKeepsLayers()
    {
        // Opp pumps its bear with an anthem; my clone copies the PRINTED bear
        // (2/2, not 3/3). Then my own anthem still pumps my clone (layers
        // compose after the copy).
        var db = Overlay(Clone());
        var mine = TestHelpers.Deck(("forest", 12), ("plains", 8), ("t_clone", 4), ("anthem_bearer", 2));
        var opps = TestHelpers.Deck(("forest", 10), ("plains", 8), ("grizzly", 2), ("anthem_bearer", 2), ("murder", 2));
        var eng = Fresh2P(db, mine, opps, 602);
        int oppAnthem = TestHelpers.SetupCreature(eng, 1, "anthem_bearer");
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db), "anthem must pump the bear to 3/3");
        int mark = CastFor(eng, 0, "t_clone", bear);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone");
        var eo = eng.State.Objects[entered.NewObject.Id];
        Assert.Equal(2, EffectHooks.FullPower(eo, eng.State, db), "clone must copy printed P/T, not the pump");
        Assert.Equal(2, EffectHooks.FullToughness(eo, eng.State, db));
        // My anthem then pumps my clone (3/3) but not the model (still 3/3 via its own).
        int myAnthem = TestHelpers.SetupCreature(eng, 0, "anthem_bearer");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[entered.NewObject.Id], eng.State, db), "my anthem pumps the clone");
        Assert.Equal(3, EffectHooks.FullPower(eng.State.Objects[bear], eng.State, db), "model stays 3/3 via its own anthem");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CloneCopiesETBTrigger()
    {
        // Rune Mare draws on ETB; my clone entering as a Rune Mare draws too,
        // under the copied name.
        var db = Overlay(Clone());
        var opps = TestHelpers.Deck(("plains", 12), ("forest", 8), ("rune_mare", 2), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4)), opps, 603);
        int mare = TestHelpers.SetupCreature(eng, 1, "rune_mare");
        int mark = CastFor(eng, 0, "t_clone", mare);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone");
        var trig = eng.Log.Skip(mark).OfType<TriggerPlacedEvent>()
            .FirstOrDefault(t => t.TriggerName.Contains("Rune Mare") && t.TriggerName.Contains("ETB"));
        Assert.NotNull(trig, "copied ETB must fire under the copied name");
        // Count only post-cast draws: CastFor's phase jumps include a turn draw.
        Assert.Equal(1, eng.Log.Skip(mark).OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0), "copied ETB draws one");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CloneExceptionsAndCounters()
    {
        // Sky Drake (2/1 flying): except flying + 2 counters => 4/3, no flying.
        var db = Overlay(Clone("t_clone2", "Clone X", "{2}{G}", 0, 0,
            ",\"except\":{\"keywords\":[\"flying\"]}",
            ",\"plusCounters\":{\"kind\":\"p1p1\",\"count\":2}"));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("sky_drake", 2), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone2", 4)), opps, 604);
        int drake = TestHelpers.SetupCreature(eng, 1, "sky_drake");
        int mark = CastFor(eng, 0, "t_clone2", drake);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone2");
        var eo = eng.State.Objects[entered.NewObject.Id];
        Assert.False(EffectHooks.HasKeyword(eo, Keywords.Flying, eng.State, db), "except flying must drop flying");
        Assert.Equal(4, EffectHooks.FullPower(eo, eng.State, db), "2/1 + 2 counters = 4/3");
        Assert.Equal(3, EffectHooks.FullToughness(eo, eng.State, db));
        Assert.Equal(2, eo.PlusOneCounters, "plusCounters ride 7d as object counters");
        var copy = eng.Log.Skip(mark).OfType<CopiedEvent>().First(c => c.Entry.ObjectId == entered.NewObject.Id);
        Assert.True(copy.Entry.ExceptKeywords!.Contains("flying"), "exception snapshot in the fact");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CloneFizzlesWhenTargetGone()
    {
        // Target removed in response: the clone is countered by the game
        // rules (608.2b), never enters, logs no CopiedEvent.
        var db = Overlay(Clone());
        // Opp casts nothing: all-swamp so the answering Murder always has BB.
        var opps = TestHelpers.Deck(("swamp", 20), ("murder", 2), ("grizzly", 2));
        var eng = Fresh2P(db, Mine(("forest", 18), ("grizzly", 2), ("t_clone", 4)), opps, 605);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1); // preload while the stack is empty
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly"); // mine: opp lands stay fresh for the murder
        int mark = CastFor(eng, 0, "t_clone", bear);
        // Opponent murders the bear in response (no phase jumps: the clone is on the stack).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        TestHelpers.TapAllLands(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew murder");
        TestHelpers.Cast(eng, 1, m, bear);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Fizzle), "targetless clone must fizzle");
        Assert.False(eng.Log.Skip(mark).OfType<CopiedEvent>().Any(), "fizzled clone logs no copy");
        Assert.False(eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == "t_clone"), "fizzled clone stays out");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CopyRetiresWhenObjectLeaves()
    {
        // Murder the clone: the entry retires with its object; a recast clone
        // starts a fresh entry (new identity, new timestamp).
        var db = Overlay(Clone());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4)), new List<string>(OppBase), 606);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int mark = CastFor(eng, 0, "t_clone", bear);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone");
        int entryId = eng.Log.OfType<CopiedEvent>().First(c => c.Entry.ObjectId == entered.NewObject.Id).Entry.Id;
        // Murder the clone.
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, m, entered.NewObject.Id);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<CopyRetiredEvent>().Any(e => e.EffectId == entryId), "copy must retire with its object");
        Assert.False(eng.State.CopyEffects.Any(e => e.Id == entryId), "retired entry leaves state");
        // Recast: a second CopiedEvent with a new id.
        int mark2 = CastFor(eng, 0, "t_clone", bear);
        TestHelpers.ResolveAll(eng);
        var copies = eng.Log.OfType<CopiedEvent>().ToList();
        Assert.Equal(2, copies.Count);
        Assert.NotEqual(copies[0].Entry.Id, copies[1].Entry.Id);
        Assert.True(eng.State.CopyEffects.Any(e => e.Id == copies[1].Entry.Id), "recast clone holds a live entry");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CopyChainUnionsExceptions()
    {
        // Clone B copies Clone A (707.2: copy the copy as modified): B resolves
        // to the ultimate printed def with the union of both exceptions.
        var db = Overlay(
            Clone("t_cloneA", "Clone A", "{2}{G}", 0, 0, ",\"except\":{\"keywords\":[\"flying\"]}"),
            Clone("t_cloneB", "Clone B", "{2}{G}"));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("sky_drake", 2), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_cloneA", 2), ("t_cloneB", 2)), opps, 607);
        int drake = TestHelpers.SetupCreature(eng, 1, "sky_drake");
        int markA = CastFor(eng, 0, "t_cloneA", drake);
        TestHelpers.ResolveAll(eng);
        var enteredA = eng.Log.Skip(markA).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_cloneA");
        int markB = CastFor(eng, 0, "t_cloneB", enteredA.NewObject.Id);
        TestHelpers.ResolveAll(eng);
        var enteredB = eng.Log.Skip(markB).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_cloneB");
        var copyB = eng.Log.Skip(markB).OfType<CopiedEvent>().First(c => c.Entry.ObjectId == enteredB.NewObject.Id);
        Assert.Equal("sky_drake", copyB.Entry.CopiedDefId, "chain resolves to the ultimate printed def");
        Assert.True(copyB.Entry.ExceptKeywords!.Contains("flying"), "first copy's exception carries through");
        var eo = eng.State.Objects[enteredB.NewObject.Id];
        Assert.False(EffectHooks.HasKeyword(eo, Keywords.Flying, eng.State, db), "B has no flying");
        Assert.Equal(2, EffectHooks.FullPower(eo, eng.State, db));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_LegendRuleSeesCopiedName()
    {
        // A clone of a legend collides with the original (same effective name).
        string legend = "{\"id\":\"t_leg\",\"oracleId\":\"t_leg\",\"name\":\"Legend Test\",\"manaCost\":\"{3}\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],\"supertypes\":[\"Legendary\"],\"power\":3,\"toughness\":3,\"abilities\":[]}";
        var db = Overlay(legend, Clone());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_clone", 4), ("t_leg", 2)), new List<string>(OppBase), 608);
        int leg = TestHelpers.SetupCreature(eng, 0, "t_leg");
        int mark = CastFor(eng, 0, "t_clone", leg);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_clone");
        // Legend rule (keep earliest): the later clone dies.
        Assert.False(eng.State.Battlefield.Contains(entered.NewObject.Id), "clone of a legend must die to 704.5j");
        Assert.True(eng.State.Battlefield.Contains(leg), "original legend survives");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TwincastCopiesSpellSameTargets()
    {
        // Opp casts divination; twin copies it on the stack. Copy resolves
        // first (draw 2), then the original (draw 2): 4 draws, one cast.
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4), ("divination", 2));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("divination", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 609);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1); // preload while the stack is empty
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d); // stays on the stack
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int d0you = eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0);
        int d0opp = eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 1);
        int mark = CastTwinOnStack(eng, stackId);
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == stackId);
        Assert.NotNull(copied, "no SpellCopiedEvent for the divination");
        Assert.Equal(1, eng.Log.OfType<SpellCastEvent>().Count(e => e.DefinitionId == "divination"), "the copy is never cast");
        Assert.Equal(0, copied!.Controller, "copy controller is the twincaster");
        Assert.Equal(0, copied.Copy.OwnerIndex, "707.10: a spell copy is owned by the player who put it on the stack (0.3.1 fix)");
        // The copy (controlled by me) draws 2 for me; the original draws 2 for the opponent.
        Assert.Equal(2, eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0) - d0you, "copy draws 2 for its controller");
        Assert.Equal(2, eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 1) - d0opp, "original draws 2");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Copy), "no Copy resolution in log");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TwincastFizzlesWhenTargetGone()
    {
        // Opp's divination is cancelled in response... no: simpler — twin a
        // spell, then the spell resolves before the twin does? Stack order
        // can't do that (twin is on top). Instead: target a spell that gets
        // countered above the twin.
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("divination", 2), ("cancel", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 610);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1); // preload while the stack is empty
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        // Opp casts divination.
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d);
        int divStack = eng.State.Stack[^1].StackId;
        // I twin the divination (no phase jumps: the divination is on the stack).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        CastTwinOnStack(eng, divStack);
        int twinStack = eng.State.Stack[^1].StackId;
        // Opp cancels the divination above my twin: divination leaves, twin fizzles.
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int c = TestHelpers.HandCardOf(eng, 1, "cancel");
        TestHelpers.Cast(eng, 1, c, divStack);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(e => e.StackId == twinStack && e.Outcome == SpellOutcome.Fizzle),
            "twin with a departed target must fizzle");
        Assert.False(eng.Log.OfType<SpellCopiedEvent>().Any(e => e.SourceStackId == divStack), "fizzled twin copies nothing");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TwincastCopiesCreatureSpell()
    {
        // Copying a creature spell puts a second creature onto my side (the
        // copy IS that spell — no CopyEntry involved).
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4));
        var opps = TestHelpers.Deck(("forest", 12), ("island", 8), ("grizzly", 2), ("murder", 2));
        var eng = Fresh2P(db, mine, opps, 611);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1); // preload while the stack is empty
        TestHelpers.DrawUntilHas(eng, 1, "grizzly", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int g = TestHelpers.HandCardOf(eng, 1, "grizzly");
        TestHelpers.Cast(eng, 1, g);
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int mark = CastTwinOnStack(eng, stackId);
        TestHelpers.ResolveAll(eng);
        var mine_ = eng.State.Battlefield
            .Where(id => eng.State.Objects[id].DefinitionId == "grizzly" && eng.State.Objects[id].ControllerIndex == 0)
            .ToList();
        Assert.Equal(1, mine_.Count, "my copied bear must enter");
        Assert.False(eng.State.CopyEffects.Any(e => e.ObjectId == mine_[0]), "a spell copy IS the spell (no CopyEntry)");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- 707.10a regression: copies cease to exist off the stack ---

    [MtgTest]
    public static void Test_Copy_SpellCopyCeasesToExist()
    {
        // CR 707.10a: a resolving spell copy ceases to exist — it never
        // moves to a zone. Twincast on the opponent's Divination: the
        // opponent's graveyard gains only the real Divination; the copy
        // leaves no phantom object behind.
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4), ("divination", 2));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("divination", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 612);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d);
        int stackId = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int myGraveBefore = eng.State.Players[0].Graveyard.Length;
        int oppGraveBefore = eng.State.Players[1].Graveyard.Length;
        int mark = CastTwinOnStack(eng, stackId);
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == stackId);
        Assert.NotNull(copied, "no SpellCopiedEvent for the divination");
        int copyId = copied!.Copy.Id;
        Assert.True(copied.Copy.IsCopy, "spell copy must carry the IsCopy flag");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copyId),
            "copy must never move to a zone (707.10a: cease to exist)");
        Assert.False(eng.State.Objects.ContainsKey(copyId), "ceased copy must be gone from objects");
        Assert.Equal(oppGraveBefore + 1, eng.State.Players[1].Graveyard.Length, "opponent graveyard gains only the real divination");
        Assert.Equal(myGraveBefore + 1, eng.State.Players[0].Graveyard.Length, "my graveyard gains only the real twincast");
        Assert.Equal(1, eng.State.Players[1].Graveyard.Count(id => eng.State.Objects[id].DefinitionId == "divination"),
            "exactly one divination (the real one) in the opponent graveyard");
        Assert.Equal(1, eng.State.Players[0].Graveyard.Count(id => eng.State.Objects[id].DefinitionId == "t_twin"),
            "exactly the real twincast in my graveyard");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_CounteredCopyCeasesToExist()
    {
        // A countered spell copy ceases to exist too: Cancel on the copy
        // sends only the real Cancel to a graveyard; the copy leaves nothing.
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twin", 4));
        var opps = TestHelpers.Deck(("island", 20), ("divination", 2), ("cancel", 2));
        var eng = Fresh2P(db, mine, opps, 613);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        // Bulk ramp BEFORE the live-stack sequence: the opponent must afford
        // divination + cancel back-to-back with no untap between the casts.
        // (Preloads alone may find both cards in opening hands, leaving the
        // opponent on ~4 lands.) Top up afterwards in case ramping discarded one.
        TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 6);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.DrawUntilHas(eng, 1, "cancel", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1); // deep blue float: divination + cancel with no untap between
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d);
        int divStack = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int myGraveBefore = eng.State.Players[0].Graveyard.Length;
        int oppGraveBefore = eng.State.Players[1].Graveyard.Length;
        int mark = CastTwinOnStack(eng, divStack);
        // Let the twin resolve (the copy is created) without resolving the rest.
        TestHelpers.PassUntil(eng, e => e.Log.OfType<SpellCopiedEvent>().Any(c => c.SourceStackId == divStack));
        var copied = eng.Log.OfType<SpellCopiedEvent>().First(c => c.SourceStackId == divStack);
        int copyStack = copied.CopyStackId, copyId = copied.Copy.Id;
        // Opponent cancels the copy (live stack; floating mana covers it).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        int c = TestHelpers.HandCardOf(eng, 1, "cancel");
        if (c < 0) throw new Exception("opponent never drew cancel");
        TestHelpers.Cast(eng, 1, c, copyStack);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
            .Any(e => e.Outcome == SpellOutcome.Counter && e.TargetStackId == copyStack),
            "no Counter resolution against the copy");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copyId),
            "countered copy must never move to a zone (707.10a)");
        Assert.False(eng.State.Objects.ContainsKey(copyId), "countered copy must be gone from objects");
        Assert.Equal(oppGraveBefore + 2, eng.State.Players[1].Graveyard.Length, "opponent graveyard gains divination + cancel only");
        Assert.Equal(myGraveBefore + 1, eng.State.Players[0].Graveyard.Length, "my graveyard gains only the real twincast");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_FizzledCopyCeasesToExist()
    {
        // A fizzled spell copy ceases to exist: twin a Murder, kill its
        // creature target in response, and the copy fizzles away while both
        // real Murders still reach the opponent's graveyard.
        var db = Overlay(Twin());
        var mine = TestHelpers.Deck(("island", 12), ("forest", 8), ("t_twin", 4), ("grizzly", 2));
        var opps = TestHelpers.Deck(("swamp", 20), ("murder", 4), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 614);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly"); // mine: opp lands stay fresh
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 2);
        // Bulk ramp BEFORE the live-stack sequence: the opponent must afford
        // two murders back-to-back with no untap between. Top up afterwards
        // in case ramping discarded a preloaded card.
        TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 6);
        TestHelpers.DrawUntilHas(eng, 0, "t_twin", 1);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 2);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1); // deep black float: two murders with no untap between
        int m1 = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, m1, bear);
        int m1Stack = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int myGraveBefore = eng.State.Players[0].Graveyard.Length;
        int oppGraveBefore = eng.State.Players[1].Graveyard.Length;
        int mark = CastTwinOnStack(eng, m1Stack);
        // Second murder kills the bear above the twin: the twin still has a
        // live spell target, so the copy is created — targeting a dead bear.
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        int m2 = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m2 < 0) throw new Exception("opponent never drew a second murder");
        TestHelpers.Cast(eng, 1, m2, bear);
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == m1Stack);
        Assert.NotNull(copied, "twin must still copy the live murder");
        int copyId = copied!.Copy.Id, copyStack = copied.CopyStackId;
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>()
            .Any(e => e.StackId == copyStack && e.Outcome == SpellOutcome.Fizzle),
            "targetless copy must fizzle");
        Assert.False(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copyId),
            "fizzled copy must never move to a zone (707.10a)");
        Assert.False(eng.State.Objects.ContainsKey(copyId), "fizzled copy must be gone from objects");
        // Both real murders reach the graveyard through the stack (m1 via
        // fizzle, m2 via resolution); the copy contributes no stack->graveyard
        // move. Log-scoped (not raw graveyard counts) so pre-sequence cleanup
        // discards cannot pollute the assertion.
        Assert.Equal(2, eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .Count(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Graveyard && m.NewObject.DefinitionId == "murder"),
            "both real murders reach the graveyard; the copy contributes none");
        Assert.True(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .Any(m => m.OldObjectId == bear && m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard),
            "the real bear died to the second murder");
        Assert.Equal(myGraveBefore + 2, eng.State.Players[0].Graveyard.Length, "my graveyard gains bear + twincast only");
        Assert.Equal(oppGraveBefore + 2, eng.State.Players[1].Graveyard.Length, "opponent graveyard gains both murders only");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- 707.10b choose-new-targets ---

    [MtgTest]
    public static void Test_Copy_ChooseNewTargetsRetargets()
    {
        // Opp murders my bear; my choose-twin copies the murder but retargets
        // the copy onto the opponent's bear. The copy kills A, the original
        // kills B.
        var db = Overlay(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"));
        var mine = TestHelpers.Deck(("island", 12), ("forest", 4), ("t_twinC", 4), ("grizzly", 2));
        var opps = TestHelpers.Deck(("swamp", 12), ("forest", 8), ("murder", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 619);
        int bearB = TestHelpers.SetupCreature(eng, 0, "grizzly");
        int bearA = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "t_twinC", 1); // preload while the stack is empty
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, m, bearB);
        int murderStack = eng.State.Stack[^1].StackId;
        TestHelpers.AutoAnswerChooseCopyTargets = false;
        try
        {
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            int mark = CastTwinOnStack(eng, murderStack, "t_twinC");
            TestHelpers.PassUntil(eng, e => e.Pending is ChooseCopyTargetsRequest);
            var req = (ChooseCopyTargetsRequest)eng.Pending!;
            Assert.Equal(0, req.PlayerIndex, "the copy controller makes the choice");
            Assert.Equal(murderStack, req.SourceStackId);
            Assert.Equal("murder", req.CopiedDefinitionId);
            Assert.Equal(2, req.Options.Length, "both bears are legal murder targets");
            var ok = eng.SubmitDecision(new ChooseCopyTargetsResponse(req.RequestId, 0,
                ImmutableArray.Create(new Target(TargetType.Permanent, bearA))));
            Assert.True(ok.Ok, ok.Rejection?.Reason ?? "legal choice accepted");
            TestHelpers.ResolveAll(eng);
            var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == murderStack);
            Assert.NotNull(copied, "no SpellCopiedEvent for the murder");
            Assert.Equal(0, copied!.Controller, "copy controller is the twincaster");
            Assert.Equal(bearA, copied.Targets.Single().Id, "copy retargeted onto A");
            Assert.Equal(0, copied.Copy.OwnerIndex, "707.10: owned by the twincaster, not the original's owner (0.3.1 fix)");
            Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Copy), "no Copy resolution in log");
            Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Response is ChooseCopyTargetsResponse), "choice audit-logged");
            Assert.True(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
                .Any(mv => mv.OldObjectId == bearA && mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard && mv.CauseStackId == copied.CopyStackId),
                "copy destroyed A");
            Assert.True(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
                .Any(mv => mv.OldObjectId == bearB && mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard),
                "original destroyed B");
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
    }

    [MtgTest]
    public static void Test_Copy_ChooseNewTargetsRejectsIllegal()
    {
        // Wrong-count sets and illegal targets reject with nothing committed; the
        // same choice stays pending and a legal answer still completes.
        var db = Overlay(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"));
        var mine = TestHelpers.Deck(("island", 12), ("forest", 4), ("t_twinC", 4), ("grizzly", 2));
        var opps = TestHelpers.Deck(("swamp", 12), ("forest", 8), ("murder", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 620);
        int bearB = TestHelpers.SetupCreature(eng, 0, "grizzly");
        TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, "t_twinC", 1);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, m, bearB);
        int murderStack = eng.State.Stack[^1].StackId;
        TestHelpers.AutoAnswerChooseCopyTargets = false;
        try
        {
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            CastTwinOnStack(eng, murderStack, "t_twinC");
            TestHelpers.PassUntil(eng, e => e.Pending is ChooseCopyTargetsRequest);
            var req = (ChooseCopyTargetsRequest)eng.Pending!;
            int logBefore = eng.Log.Count;
            // 0.3.20 (ruling 2d60a72 F4): an empty set now means "keep the old targets", so the wrong-count case is two.
            var short_ = eng.SubmitDecision(new ChooseCopyTargetsResponse(req.RequestId, 0,
                ImmutableArray.Create(new Target(TargetType.Permanent, bearB), new Target(TargetType.Permanent, bearB))));
            Assert.False(short_.Ok, "wrong-count target set must reject");
            var badType = eng.SubmitDecision(new ChooseCopyTargetsResponse(req.RequestId, 0,
                ImmutableArray.Create(new Target(TargetType.Player, 1))));
            Assert.False(badType.Ok, "illegal target must reject");
            var stale = eng.SubmitDecision(new ChooseCopyTargetsResponse(req.RequestId + 999, 0,
                ImmutableArray.Create(new Target(TargetType.Permanent, bearB))));
            Assert.False(stale.Ok, "stale request id must reject");
            Assert.False(eng.Log.OfType<SpellCopiedEvent>().Any(e => e.SourceStackId == murderStack), "rejections commit nothing");
            Assert.Equal(logBefore, eng.Log.Count, "rejections log nothing");
            Assert.True(eng.Pending is ChooseCopyTargetsRequest r2 && r2.RequestId == req.RequestId, "same choice stays pending");
            var ok = eng.SubmitDecision(new ChooseCopyTargetsResponse(req.RequestId, 0,
                ImmutableArray.Create(new Target(TargetType.Permanent, bearB))));
            Assert.True(ok.Ok, ok.Rejection?.Reason ?? "legal choice accepted after rejections");
            TestHelpers.ResolveAll(eng);
            var copied = eng.Log.OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == murderStack);
            Assert.NotNull(copied, "no SpellCopiedEvent after legal answer");
            Assert.Equal(bearB, copied!.Targets.Single().Id, "copy keeps the legal answer");
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
    }

    [MtgTest]
    public static void Test_Copy_ChooseTargetlessCopiesWithoutPause()
    {
        // A choose-twin copying a targetless spell (divination) never pauses:
        // same fast path as "same", with empty targets.
        var db = Overlay(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"));
        var mine = TestHelpers.Deck(("island", 16), ("forest", 4), ("t_twinC", 4), ("divination", 2));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("divination", 2), ("grizzly", 2));
        var eng = Fresh2P(db, mine, opps, 621);
        TestHelpers.DrawUntilHas(eng, 0, "t_twinC", 1);
        TestHelpers.DrawUntilHas(eng, 1, "divination", 1);
        TestHelpers.GoToMainFor(eng, 1);
        TestHelpers.PlayLandThenTapAll(eng, 1);
        int d = TestHelpers.HandCardOf(eng, 1, "divination");
        TestHelpers.Cast(eng, 1, d);
        int divStack = eng.State.Stack[^1].StackId;
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        int mark = CastTwinOnStack(eng, divStack, "t_twinC");
        TestHelpers.ResolveAll(eng);
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == divStack);
        Assert.NotNull(copied, "no SpellCopiedEvent for the divination");
        Assert.Equal(0, copied!.Targets.Length, "targetless copy has empty targets");
        Assert.False(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Response is ChooseCopyTargetsResponse), "targetless copy asks nothing");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Copy), "no Copy resolution in log");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_ChooseNoLegalOptionsKeepsSame()
    {
        // Zero-options floor (Phase 2 N=1: fewer-than-N-but-nonzero is empty):
        // with no legal targets for the copied spell the request is skipped
        // and the copy keeps the original targets, fizzling normally after.
        // Hexproof floor: the only creature is the opponent's hexproof elf,
        // which the opponent can murder (their own creature) but I can never
        // choose — zero legal options for the copy, no second cast required.
        var db = Overlay(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"));
        var mine = TestHelpers.Deck(("island", 14), ("swamp", 6), ("t_twinC", 2));
        var opps = TestHelpers.Deck(("swamp", 12), ("forest", 8), ("murder", 2), ("shroud_elf", 2));
        var eng = Fresh2P(db, mine, opps, 622);
        // Pre-ramp the opponent's land drops so the {1}{G} elf is castable
        // on setup (its colors must both be on the battlefield).
        for (int i = 0; i < 3; i++)
        {
            TestHelpers.GoToMainFor(eng, 1);
            TestHelpers.PlayLandThenTapAll(eng, 1);
        }
        int victim = TestHelpers.SetupCreature(eng, 1, "shroud_elf"); // the only creature, and hexproof to me
        TestHelpers.DrawUntilHas(eng, 0, "t_twinC", 1);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int om = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, om, victim);
        int murderStack = eng.State.Stack[^1].StackId;
        // I twin the murder; at twin resolution the elf is the only creature
        // and hexproof excludes it from my options (zero options, no pause).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int t = TestHelpers.HandCardOf(eng, 0, "t_twinC");
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, t, murderStack);
        int twinStack = eng.State.Stack[^1].StackId;
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.Log.OfType<DecisionLoggedEvent>().Any(e => e.Response is ChooseCopyTargetsResponse), "zero options asks nothing");
        var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == murderStack);
        Assert.NotNull(copied, "copy is still created with no options to choose from");
        Assert.Equal(victim, copied!.Targets.Single().Id, "copy keeps the original targets");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.StackId == twinStack && e.Outcome == SpellOutcome.Copy), "no Copy resolution for the twin");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.StackId == copied.CopyStackId && e.Outcome == SpellOutcome.Fizzle), "copy with illegal targets fizzles");
        Assert.False(eng.State.Battlefield.Contains(victim), "the original murder killed the elf");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- copy tokens ---

    [MtgTest]
    public static void Test_Copy_TokenCreatesCopyOfTarget()
    {
        // A token-copy sorcery creates a fresh token that enters as a copy of
        // target creature (TokenCreatedEvent + CopiedEvent, no zone move).
        var db = Overlay(TokenCopy());
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_tokcopy", 4)), new List<string>(OppBase), 623);
        int bear = TestHelpers.SetupCreature(eng, 1, "grizzly");
        int mark = CastFor(eng, 0, "t_tokcopy", bear);
        TestHelpers.ResolveAll(eng);
        var tev = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().FirstOrDefault();
        Assert.NotNull(tev, "no TokenCreatedEvent");
        Assert.Equal(0, tev!.Token.ControllerIndex, "token controller is the caster");
        var copy = eng.Log.Skip(mark).OfType<CopiedEvent>().FirstOrDefault(c => c.Entry.ObjectId == tev.Token.Id);
        Assert.NotNull(copy, "no CopiedEvent for the token");
        Assert.Equal("grizzly", copy!.Entry.CopiedDefId);
        var tok = eng.State.Objects[tev.Token.Id];
        Assert.Equal(2, EffectHooks.FullPower(tok, eng.State, db), "token P/T is the model's printed 2/2");
        Assert.Equal(2, EffectHooks.FullToughness(tok, eng.State, db));
        Assert.True(eng.State.Battlefield.Contains(tev.Token.Id), "token stays on the battlefield");
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.CopyToken), "no CopyToken resolution in log");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TokenRetiresOnDeath()
    {
        // The named retirement proof: kill a copy-token and its CopyEntry must
        // retire — a post-death TryEffectiveDef lookup sees the printed box
        // again (flying returns), not the overlaid one.
        var db = Overlay(TokenCopy("t_tokfly", "Sky Token", "{2}{G}", ",\"except\":{\"keywords\":[\"flying\"]}"));
        var opps = TestHelpers.Deck(("swamp", 10), ("island", 8), ("sky_drake", 2), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_tokfly", 4)), opps, 624);
        int drake = TestHelpers.SetupCreature(eng, 1, "sky_drake");
        int mark = CastFor(eng, 0, "t_tokfly", drake);
        TestHelpers.ResolveAll(eng);
        var tev = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().First();
        var entry = eng.Log.Skip(mark).OfType<CopiedEvent>().First(c => c.Entry.ObjectId == tev.Token.Id).Entry;
        var tok = eng.State.Objects[tev.Token.Id];
        Assert.False(EffectHooks.HasKeyword(tok, Keywords.Flying, eng.State, db), "token drops flying via except");
        Assert.Equal(2, EffectHooks.FullPower(tok, eng.State, db));
        // Murder the token.
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        TestHelpers.Cast(eng, 1, m, tev.Token.Id);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<CopyRetiredEvent>().Any(e => e.EffectId == entry.Id), "token copy must retire with its object");
        Assert.False(eng.State.CopyEffects.Any(e => e.Id == entry.Id), "retired entry leaves state");
        var death = eng.Log.OfType<ObjectMovedZoneEvent>().First(mv => mv.OldObjectId == tev.Token.Id && mv.FromZone == Zone.Battlefield);
        // Slice E1 (704.5d): the token then ceased to exist, so the lookup reads the object as it entered the graveyard (the move's
        // stated new object) against the current state: printed flying, because the overlay is gone.
        Assert.True(eng.Log.OfType<TokenCeasedEvent>().Any(c => c.ObjectId == death.NewObject.Id), "704.5d: the dead token ceased to exist");
        Assert.False(eng.State.Objects.ContainsKey(death.NewObject.Id), "no token left in the graveyard");
        Assert.True(EffectHooks.HasKeyword(death.NewObject, Keywords.Flying, eng.State, db), "post-death lookup sees printed flying: the overlay is gone");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TokenCopiesACopy()
    {
        // A token-copy of a clone resolves to the ultimate printed def with
        // the union of exceptions (same snapshot as permanent copies).
        var db = Overlay(
            Clone("t_cloneA", "Clone A", "{2}{G}", 0, 0, ",\"except\":{\"keywords\":[\"flying\"]}"),
            TokenCopy("t_tokB", "Token B", "{2}{G}"));
        var opps = TestHelpers.Deck(("island", 12), ("forest", 8), ("sky_drake", 2), ("murder", 2));
        var eng = Fresh2P(db, Mine(("forest", 20), ("t_cloneA", 2), ("t_tokB", 2)), opps, 625);
        int drake = TestHelpers.SetupCreature(eng, 1, "sky_drake");
        int markA = CastFor(eng, 0, "t_cloneA", drake);
        TestHelpers.ResolveAll(eng);
        var enteredA = eng.Log.Skip(markA).OfType<ObjectMovedZoneEvent>()
            .First(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == "t_cloneA");
        int markB = CastFor(eng, 0, "t_tokB", enteredA.NewObject.Id);
        TestHelpers.ResolveAll(eng);
        var tevB = eng.Log.Skip(markB).OfType<TokenCreatedEvent>().First();
        var copyB = eng.Log.Skip(markB).OfType<CopiedEvent>().First(c => c.Entry.ObjectId == tevB.Token.Id);
        Assert.Equal("sky_drake", copyB.Entry.CopiedDefId, "token-of-copy resolves to the ultimate printed def");
        Assert.True(copyB.Entry.ExceptKeywords!.Contains("flying"), "first copy's exception carries through");
        var eo = eng.State.Objects[tevB.Token.Id];
        Assert.False(EffectHooks.HasKeyword(eo, Keywords.Flying, eng.State, db), "token has no flying");
        Assert.Equal(2, EffectHooks.FullPower(eo, eng.State, db));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Copy_TokenFizzlesWhenTargetGone()
    {
        // Target removed in response: the token spell fizzles (608.2b), no
        // token is created and no CopiedEvent is logged.
        var db = Overlay(TokenCopy());
        var opps = TestHelpers.Deck(("swamp", 20), ("murder", 2), ("grizzly", 2));
        var eng = Fresh2P(db, Mine(("forest", 18), ("grizzly", 2), ("t_tokcopy", 4)), opps, 626);
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1); // preload while the stack is empty
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly"); // mine: opp lands stay fresh for the murder
        int mark = CastFor(eng, 0, "t_tokcopy", bear);
        // Opponent murders the bear in response (no phase jumps: the token spell is on the stack).
        TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1);
        TestHelpers.TapAllLands(eng, 1);
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew murder");
        TestHelpers.Cast(eng, 1, m, bear);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Fizzle), "targetless token spell must fizzle");
        Assert.False(eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Any(), "fizzled token spell creates no token");
        Assert.False(eng.Log.Skip(mark).OfType<CopiedEvent>().Any(), "fizzled token spell logs no copy");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    // --- describe goldens ---

    [MtgTest]
    public static void Test_Copy_DescribeGoldens()
    {
        var db = Overlay(Clone(), Twin());
        Assert.Contains(Describe.Card(db.Get("t_clone")), "enter as a copy of target creature");
        Assert.Contains(Describe.Card(db.Get("t_twin")), "Copy target spell with the same targets");
        var db2 = Overlay(Clone("t_clone2", "Clone X", "{2}{G}", 0, 0,
            ",\"except\":{\"keywords\":[\"flying\"]}",
            ",\"plusCounters\":{\"kind\":\"p1p1\",\"count\":2}"));
        string d2 = Describe.Card(db2.Get("t_clone2"));
        Assert.Contains(d2, "doesn't have flying");
        Assert.Contains(d2, "with two +1/+1 counters on it");
        var db3 = Overlay(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"), TokenCopy());
        Assert.Contains(Describe.Card(db3.Get("t_twinC")), "You may choose new targets for the copy");
        Assert.Contains(Describe.Card(db3.Get("t_tokcopy")), "Create a token that's a copy of target creature");
    }

    // --- check-card + manifest ---

    [MtgTest]
    public static void Test_Copy_CheckCardPass()
    {
        string cloneOut = OutcomeOf(CheckCard.RunJson(Doc(Clone())), "t_clone");
        Assert.True(cloneOut.StartsWith("pass"), cloneOut);
        string twinOut = OutcomeOf(CheckCard.RunJson(Doc(Twin())), "t_twin");
        Assert.True(twinOut.StartsWith("pass"), twinOut);
        string chooseOut = OutcomeOf(CheckCard.RunJson(Doc(Twin("t_twinC", "Twincast Choose", "{1}{U}{U}", "choose"))), "t_twinC");
        Assert.True(chooseOut.StartsWith("pass"), chooseOut);
        string tokOut = OutcomeOf(CheckCard.RunJson(Doc(TokenCopy())), "t_tokcopy");
        Assert.True(tokOut.StartsWith("pass"), tokOut);
    }

    [MtgTest]
    public static void Test_Copy_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.53", root.GetProperty("engine").GetString());
        var nodes = root.GetProperty("effectNodes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(nodes.Contains("copyPermanent") && nodes.Contains("copySpell"), "copy nodes implemented");
        var notImpl = root.GetProperty("effectNodesDefinedNotImplemented").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(notImpl.SetEquals(new[] { "skip" }), "one-shot deferred set is now exactly skip (0.3.42: preventDamage built as a one-shot shield, D76)");
    }
}
