using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Command zone part A (0.3.23, ruling 4a1c595, walkthrough 2026-11-29-command-zone §1, §2, §3.1, §4, §5, §6): setup
/// (903.6, 903.7, 702.124b), casting from the command zone with the tax (903.8, 601.2f), the state-based return (704.6d) with its
/// decline flag, commander damage (903.10a, 704.6c), "controls a commander" (903.3/903.3d, INT-16) and leave cases. 903.9b (a
/// commander going to hand or library) is part B (0.3.24): `CommandZonePartBTests.cs`.</summary>
public static partial class CommandZoneTests
{
    // ---------------------------------------------------------------- cards (test data, schema v0.17)
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string TgtCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
    private const string TgtPlayer = "{\"mode\":\"target\",\"of\":\"player\"}";
    private static string Legend(string id, string name, string cost, string colors, int p, int t, string abilities = "", string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"" + cost + "\",\"supertypes\":[\"Legendary\"],\"types\":[\"Creature\"],"
           + "\"subtypes\":[\"Golem\"],\"colorIdentity\":[" + colors + "],\"power\":" + p + ",\"toughness\":" + t + extra + ",\"abilities\":[" + abilities + "]}";
    private static string Spell(string id, string name, string type, string effect)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{1}\",\"types\":[\"" + type + "\"],"
           + "\"abilities\":[],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[" + effect + "]}}";
    private const string DiesDraw = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + You + "}]}";

    internal static readonly string[] Docs =
    {
        Legend("cz_seer", "Grove Seer", "{2}{G}", "\"G\"", 2, 2, DiesDraw),                 // a 3-mana commander: "When it dies, draw a card"
        Legend("cz_colossus", "Test Colossus", "{4}", "", 7, 7),                             // 7 power: three hits are 21
        Legend("cz_squire", "Dawn Squire", "{W}", "\"W\"", 1, 1),                            // a {W} commander: the tax-order pin
        Legend("cz_twin", "Twin Scout", "{1}", "", 1, 1),                                    // a second commander (702.124)
        Legend("cz_pinger", "Test Pinger", "{2}", "", 1, 1,                                   // non-combat damage by a commander
            "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"damage\",\"amount\":3,\"target\":" + TgtPlayer + "}]}"),
        Spell("cz_slay", "Test Slay", "Instant", "{\"node\":\"destroy\",\"target\":" + TgtCreature + "}"),
        Spell("cz_exile", "Test Exile", "Instant", "{\"node\":\"moveZone\",\"target\":" + TgtCreature + ",\"destination\":\"exile\"}"),
        Spell("cz_bounce", "Test Bounce", "Instant", "{\"node\":\"moveZone\",\"target\":" + TgtCreature + ",\"destination\":\"hand\"}"),
        Spell("cz_tokcopy", "Test Token Copy", "Sorcery", "{\"node\":\"copyPermanent\",\"target\":" + TgtCreature + "}"),
        // Part B (0.3.24, 903.9b): a tuck, stored hand/library/command replacements, and a Clone commander (ruling 04ed6c9 item 6).
        Spell("cz_tuck", "Test Tuck", "Instant", "{\"node\":\"moveZone\",\"target\":" + TgtCreature + ",\"destination\":\"libraryTop\"}"),
        Warden("cz_exiler", "Exile Warden", "{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"battlefield\",\"toZone\":\"hand\"}", "exile"),
        Warden("cz_returner", "Grave Turner", "{\"event\":\"dies\",\"scope\":\"each\"}", "hand"),
        Warden("cz_tucker", "Hand Tucker", "{\"event\":\"zoneChange\",\"scope\":\"each\",\"fromZone\":\"battlefield\",\"toZone\":\"hand\"}", "libraryTop"),
        Warden("cz_recaller", "Command Recaller", "{\"event\":\"zoneChange\",\"scope\":\"each\",\"toZone\":\"command\"}", "hand"),
        Legend("cz_mimic", "Mimic Regent", "{3}", "\"U\"", 0, 0, "",
            ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":" + TgtCreature + "}]}"),
    };
    /// <summary>A 1/1 for {1} with one replacement ability: "if [replaces] would happen, move it to [destination] instead".</summary>
    private static string Warden(string id, string name, string replaces, string destination)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Wizard\"],"
           + "\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"replacement\",\"replaces\":" + replaces
           + ",\"instead\":{\"node\":\"moveZone\",\"destination\":\"" + destination + "\"},\"duration\":\"indefinite\"}]}";
    // "Command Anthem" (DurationTests, schema v0.2): other creatures you control get +1/+1 as long as you control a commander.
    private const string Anthem = "{\"id\":\"cz_anthem\",\"oracleId\":\"cz_anthem\",\"name\":\"Command Anthem\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],"
        + "\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"pump\",\"target\":\"otherCreaturesYouControl\",\"power\":1,\"toughness\":1,"
        + "\"duration\":\"asLongAs\",\"while\":{\"condition\":\"controlsCommander\"}}]}";
    internal static readonly string[] CommanderIds = { "cz_seer", "cz_colossus", "cz_squire", "cz_twin", "cz_pinger" };
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.17\",\"cards\":[" + string.Join(",", cards) + "]}";

    internal static IEnumerable<CardDefinition> Load()
    {
        var all = DslLoader.LoadFromJson(Doc(Docs)).All
            .Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.2\",\"cards\":[" + Anthem + "]}").All).ToList();
        foreach (var d in all) Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})");
        return all;
    }

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= BuildDb();
    private static CardDatabase BuildDb()
    {
        var baseDb = FuzzTests.ExamplePool()?.db ?? TestHelpers.Cards(); // the pool's fog_shield/peace_watch for leave case (f)
        var merged = baseDb.All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Load()) merged[d.Id] = d;
        foreach (var d in CostModifierTests.Db().All.Where(d => d.Id is "pearl_medallion" or "c_thief")) merged[d.Id] = d; // c_thief: you control all creatures
        return new CardDatabase(merged.Values);
    }

    // ---------------------------------------------------------------- setup and drivers
    /// <summary>22 lands, the extras, then grizzlies up to 40 cards (no one decks out in these games).</summary>
    private static List<string> Deck(string land, params (string, int)[] extra)
    {
        int n = 22 + extra.Sum(e => e.Item2);
        return TestHelpers.Deck(new[] { (land, 22) }.Concat(extra).Concat(n < 40 ? new[] { ("grizzly", 40 - n) } : Array.Empty<(string, int)>()).ToArray());
    }

    internal static GameEngine Game(ulong seed, List<List<string>> commanders, List<List<string>> decks, int rampTo = 9, CardDatabase? db = null)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = decks.Count, Decklists = decks, Seed = seed, Cards = db ?? Db(), CommandZone = commanders, StartingLife = 40,
        });
        TestHelpers.KeepAllMulligans(eng);
        if (rampTo > 0) TestHelpers.AdvanceRamping(eng, rampTo);
        return eng;
    }

    private static GameEngine Two(ulong seed, string c0, string? c1 = null, (string, int)[]? d0 = null, (string, int)[]? d1 = null, int rampTo = 9, string land = "forest")
        => Game(seed, new() { new() { c0 }, c1 == null ? new() : new() { c1 } },
            new() { Deck(land, d0 ?? new[] { ("cz_slay", 6) }), Deck(land, d1 ?? new[] { ("grizzly", 4) }) }, rampTo);

    private static void Ok(SubmitResult r) { if (!r.Ok) throw new Exception("scripted: " + r.Rejection?.Reason); }

    /// <summary>The live object of commander card <paramref name="key"/> (null if it left the game).</summary>
    private static GameObject? Card(GameEngine eng, int key) => eng.State.Objects.Values.FirstOrDefault(o => o.CommanderKey == key);
    private static int Key(GameEngine eng, int owner, int i = 0)
        => eng.Log.OfType<GameCreatedEvent>().Any() ? eng.State.Objects.Values.Where(o => o.CommanderKey != null && o.OwnerIndex == owner).Select(o => o.CommanderKey!.Value).OrderBy(k => k).ElementAt(i) : -1;

    /// <summary>Pass (no attacks, no blocks) until <paramref name="at"/> holds. A CommanderZoneChoiceRequest is answered with
    /// <paramref name="czAnswer"/> (null: stop there, it's the test's to answer).</summary>
    private static void Until(GameEngine eng, Func<GameEngine, bool> at, bool? czAnswer = null, int max = 3000)
    {
        for (int i = 0; i < max; i++)
        {
            if (at(eng)) return;
            if (eng.State.IsGameOver || eng.Pending == null) throw new Exception("scripted: game ended first");
            switch (eng.Pending)
            {
                case CommanderZoneChoiceRequest cz when czAnswer is bool a: Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(cz.RequestId, cz.PlayerIndex, a))); break;
                case CommanderZoneChoiceRequest: throw new Exception("scripted: an unexpected commander choice");
                case PriorityActionRequest pr: Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass))); break;
                case DeclareAttackersRequest da: Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, da.PlayerIndex, ImmutableArray<AttackAssignment>.Empty))); break;
                case DeclareBlockersRequest db: Ok(eng.SubmitDecision(new DeclareBlockersResponse(db.RequestId, db.PlayerIndex, ImmutableArray<BlockAssignment>.Empty))); break;
                default: TestHelpers.AutoHandleNonPriority(eng); if (eng.Pending is not (PriorityActionRequest or CommanderZoneChoiceRequest or DeclareAttackersRequest or DeclareBlockersRequest) && !at(eng)) throw new Exception("scripted: stuck on " + eng.Pending?.GetType().Name); break;
            }
        }
        throw new Exception("scripted: never reached");
    }
    private static bool MainFor(GameEngine e, int p) => LeaveForced.PriorityFor(e, p, true);
    private static void ToMain(GameEngine eng, int p, bool? cz = null)
    {
        int t0 = eng.State.TurnNumber;
        Until(eng, e => MainFor(e, p) && e.State.TurnNumber > t0, cz);
        TestHelpers.PlayLandThenTapAll(eng, p);
    }

    /// <summary>Player p casts the command-zone object of commander <paramref name="key"/>: returns the payment request's cost and
    /// pays it, then lets it resolve.</summary>
    private static ManaCost CastCommander(GameEngine eng, int p, int key)
    {
        var obj = Card(eng, key)!;
        Assert.Equal(Zone.Command, obj.Zone, "in the command zone");
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == obj.Id), "offered from the command zone (903.8)");
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, p, PriorityActionType.CastSpell, obj.Id)));
        var mr = (ManaPaymentRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, p, null)));
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, p));
        Assert.Equal(Zone.Battlefield, Card(eng, key)!.Zone, "resolved onto the battlefield");
        return mr.Cost;
    }

    /// <summary>Player p casts <paramref name="spell"/> from hand at <paramref name="target"/>; resolves it (both players pass).
    /// Stops at a commander choice if one follows (left to the test).</summary>
    private static void CastAt(GameEngine eng, int p, string spell, int target)
    {
        DrawUntil(eng, p, spell);
        if (!MainFor(eng, p)) ToMain(eng, p);
        TestHelpers.TapAllLands(eng, p);
        LeaveForced.CastAt(eng, p, spell, target, TargetType.Permanent);
        Until(eng, e => e.Pending is CommanderZoneChoiceRequest || (e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest));
    }

    private static void DrawUntil(GameEngine eng, int p, string def)
    {
        for (int i = 0; i < 30; i++)
        {
            if (TestHelpers.HandCardOf(eng, p, def) >= 0) return;
            ToMain(eng, p);
        }
        throw new Exception($"scripted: p{p} never drew {def}");
    }
    private static DeclareAttackersRequest ToDeclare(GameEngine eng, int p)
    {
        Until(eng, e => e.Pending is DeclareAttackersRequest d && d.PlayerIndex == p);
        return (DeclareAttackersRequest)eng.Pending!;
    }

    private static void CastThief(GameEngine eng, int p)
    {
        DrawUntil(eng, p, "c_thief");
        if (!MainFor(eng, p)) ToMain(eng, p);
        TestHelpers.Cast(eng, p, TestHelpers.HandCardOf(eng, p, "c_thief"));
        Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest);
    }

    private static CommanderZoneChoiceRequest Asked(GameEngine eng)
        => eng.Pending as CommanderZoneChoiceRequest ?? throw new Exception("expected a commander choice, got " + eng.Pending?.GetType().Name);
    private static void Answer(GameEngine eng, bool yes)
    {
        var q = Asked(eng);
        Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(q.RequestId, q.PlayerIndex, yes)));
    }

    internal static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log equality");
    }

    // ---------------------------------------------------------------- §1 setup
    [MtgTest]
    public static void Test_CZ_Setup_CommandZone_40Life_TwoCommanders()
    {
        var eng = Game(9101, new() { new() { "cz_seer", "cz_twin" }, new() { "cz_colossus" } },
            new() { Deck("forest", ("grizzly", 18)), Deck("forest", ("grizzly", 18)) }, rampTo: 0);
        var s = eng.State;
        Assert.True(s.CommandZoneMode, "command-zone mode");
        Assert.Equal(3, s.Command.Length, "three commanders in the command zone (903.6, 702.124b)");
        Assert.True(s.Command.All(id => s.Objects[id].CommanderKey == id && s.Objects[id].Zone == Zone.Command), "each key is the card's setup id (903.3)");
        Assert.Equal(81, s.Command.Min(), "ids after every library (two 40-card decks: 1..80)");
        Assert.True(s.Command.Select(id => s.Objects[id].OwnerIndex).SequenceEqual(new[] { 0, 0, 1 }), "seat then list order");
        Assert.Equal("cz_twin", s.Objects[s.Command[1]].DefinitionId, "list order within a seat");
        foreach (var pl in s.Players)
        {
            Assert.Equal(40, pl.Life, "903.7: 40 life");
            Assert.Equal(7, pl.Hand.Length, "903.7: seven cards");
            Assert.Equal(33, pl.Library.Length, "the library is the 40 decklist cards less the 7 drawn: no commander in it");
            Assert.False(pl.Library.Concat(pl.Hand).Any(id => s.Objects[id].CommanderKey != null), "the commanders are not in the library");
        }
        Assert.Equal("cz_seer", s.Players[0].CommanderDefId, "the designation is filled from the cards (INT-7 reads it)");
        Assert.Equal("cz_twin", s.Players[0].PartnerDefId, "the second commander");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CZ_Setup_Rejections()
    {
        Exception? Try(Action a) { try { a(); return null; } catch (Exception ex) { return ex; } }
        var decks = new List<List<string>> { Deck("forest"), Deck("forest") };
        Assert.NotNull(Try(() => GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = decks, Cards = Db(),
            CommandZone = new() { new() { "cz_seer", "cz_twin", "cz_squire" }, new() } })), "three commanders: rejected (702.124)");
        Assert.NotNull(Try(() => GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = decks, Cards = Db(),
            CommandZone = new() { new() { "cz_seer" }, new() }, CommanderDefIds = new() { "cz_seer", "cz_seer" } })), "both modes at once: rejected");
        Assert.NotNull(Try(() => GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = decks, Cards = Db(),
            CommandZone = new() { new() { "cz_seer" } } })), "one list per player");
    }

    // ---------------------------------------------------------------- §2 casting and the tax
    /// <summary>Scenario 1: a 3-mana commander dies and its owner puts it in the command zone; the next cast costs 5, the one
    /// after 7 (903.8). Its dies trigger still triggers (603.10a: it died; 704.6d moves it on afterwards).</summary>
    [MtgTest]
    public static void Test_CZ_Tax_ThreeFiveSeven_AcrossDeathAndExile()
    {
        var eng = Two(9102, "cz_seer", d0: new[] { ("cz_slay", 6), ("cz_exile", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{2}{G}"), CastCommander(eng, 0, key), "first cast: no tax");
        int hand = eng.State.Players[0].Hand.Length;
        CastAt(eng, 0, "cz_slay", Card(eng, key)!.Id);
        var q = Asked(eng);
        Assert.Equal("704.6d", q.Rule, "offered by 704.6d at the next check");
        Assert.Equal(Zone.Graveyard, eng.State.Objects[q.ObjectId].Zone, "it died first");
        Assert.True(eng.State.QueuedTriggers.Any(t => t.SourceObjectId == Card(eng, key)!.Id || t.Controller == 0), "its dies trigger is waiting (603.10a)");
        Answer(eng, true);
        Assert.Equal(Zone.Command, Card(eng, key)!.Zone, "back in the command zone");
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, 0));
        Assert.True(eng.State.Players[0].Hand.Length >= hand, "the dies trigger drew a card");
        for (int i = 0; i < 4; i++) ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{4}{G}"), CastCommander(eng, 0, key), "second cast: {2} more (903.8)");
        CastAt(eng, 0, "cz_exile", Card(eng, key)!.Id);
        Assert.Equal(Zone.Exile, eng.State.Objects[Asked(eng).ObjectId].Zone, "exiled: offered too (704.6d)");
        Answer(eng, true);
        for (int i = 0; i < 3; i++) ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{6}{G}"), CastCommander(eng, 0, key), "third cast: {4} more");
        Assert.Equal(3, eng.State.Players[0].CommanderCasts!.Single(c => c.Key == key).Casts, "three casts counted for this card");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CZ_CastOnlyAtNormalTiming_AndOnlyByOwner()
    {
        var eng = Two(9103, "cz_seer", "cz_colossus", rampTo: 5);
        int k0 = Key(eng, 0), k1 = Key(eng, 1);
        Until(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 1 && e.State.ActivePlayer == 0);
        var pr1 = (PriorityActionRequest)eng.Pending!;
        Assert.False(pr1.Available.Any(a => a.CardObjectId == Card(eng, k1)!.Id), "a creature commander: not in another player's turn (903.8, 307.1)");
        ToMain(eng, 1);
        pr1 = (PriorityActionRequest)eng.Pending!;
        Assert.True(pr1.Available.Any(a => a.CardObjectId == Card(eng, k1)!.Id), "its own main phase: offered");
        Assert.False(pr1.Available.Any(a => a.CardObjectId == Card(eng, k0)!.Id), "another player's commander: never offered");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr1.RequestId, 1, PriorityActionType.CastSpell, Card(eng, k0)!.Id));
        Assert.False(r.Ok, "casting another player's commander: rejected (903.8, I15)");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CZ_TwoCommanders_TwoCounts_702_124d()
    {
        var eng = Game(9104, new() { new() { "cz_seer", "cz_twin" }, new() }, new() { Deck("forest", ("cz_slay", 6)), Deck("forest") }, rampTo: 7);
        int ka = Key(eng, 0, 0), kb = Key(eng, 0, 1);
        ToMain(eng, 0);
        CastCommander(eng, 0, kb);
        CastAt(eng, 0, "cz_slay", Card(eng, kb)!.Id);
        Answer(eng, true);
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{2}{G}"), CastCommander(eng, 0, ka), "the first commander: no tax (its own count is 0)");
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{3}"), CastCommander(eng, 0, kb), "the second: {2} more");
        Finish(eng);
    }

    /// <summary>The tax is an additional cost before reductions (601.2f): Pearl Medallion on a {W} commander with tax {2} gives
    /// {1}{W}. Reducing first would lose the {1} to the floor: {2}{W} (the TaxAfterReductions ablation).</summary>
    [MtgTest]
    public static void Test_CZ_Tax_PearlMedallion_1W()
    {
        var eng = Game(9105, new() { new() { "cz_squire" }, new() },
            new() { Deck("plains", ("cz_slay", 6), ("pearl_medallion", 6)), Deck("plains") }, rampTo: 5);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 0, "cz_slay", Card(eng, key)!.Id);
        Answer(eng, true);
        DrawUntil(eng, 0, "pearl_medallion");
        ToMain(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "pearl_medallion"));
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, 0));
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{1}{W}"), CastCommander(eng, 0, key), "{W} + {2} tax - {1} (Pearl Medallion): the tax is in the total before reductions");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CZ_Ablation_TaxAfterReductions_Fails()
        => CostModifierTests.Ablated(Costs.Ablation.TaxAfterReductions, Test_CZ_Tax_PearlMedallion_1W, "TaxAfterReductions");
    [MtgTest]
    public static void Test_CZ_Ablation_PerObjectCount_Fails() => Cz(GameEngine.CzAblation.PerObjectCount, Test_CZ_Tax_ThreeFiveSeven_AcrossDeathAndExile, "PerObjectCount");
    [MtgTest]
    public static void Test_CZ_Ablation_NoKeyCarry_Fails() => Cz(GameEngine.CzAblation.NoKeyCarry, Test_CZ_Tax_ThreeFiveSeven_AcrossDeathAndExile, "NoKeyCarry (MoveZone)");

    internal static void Cz(GameEngine.CzAblation a, Action run, string what)
    {
        bool threw = false;
        GameEngine.TestCzAblation = a;
        try { run(); } catch (Exception ex) { threw = true; Console.WriteLine($"  ablation {what}: {ex.Message.Split('\n')[0]}"); }
        finally { GameEngine.TestCzAblation = GameEngine.CzAblation.None; }
        Assert.True(threw, what + " should fail under the ablation");
    }

    // ---------------------------------------------------------------- §3.1 704.6d
    [MtgTest]
    public static void Test_CZ_704_6d_Declined_NotOfferedAgainUntilItMoves()
    {
        var eng = Two(9106, "cz_seer", d0: new[] { ("cz_slay", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 0, "cz_slay", Card(eng, key)!.Id);
        Answer(eng, false);
        var gy = Card(eng, key)!;
        Assert.Equal(Zone.Graveyard, gy.Zone, "it stays in the graveyard");
        Assert.True(gy.CommanderReturnDeclined, "the decline is a logged fact on the object");
        Assert.True(eng.Log.OfType<CommanderReturnDeclinedEvent>().Any(e => e.ObjectId == gy.Id), "CommanderReturnDeclinedEvent");
        Until(eng, e => e.State.TurnNumber > 12 && MainFor(e, 0)); // many later checks: no commander choice (Until throws on one)
        Assert.False(Asked0(eng), "not offered again");
        Assert.False(eng.State.Command.Any(), "it never went to the command zone");
        Finish(eng);
    }
    private static bool Asked0(GameEngine eng) => eng.Pending is CommanderZoneChoiceRequest;

    /// <summary>0.3.95: a check looks for commanders to offer only among the objects made since the last check that found nothing. Ablation, from one id too high: a commander just put into exile isn't offered.</summary>
    [MtgTest]
    public static void Test_CZ_704_6d_Ablation_MadeTooHigh_NotOffered()
    {
        foreach (bool high in new[] { false, true })
        {
            var eng = Two(9106, "cz_seer", rampTo: 7); int key = Key(eng, 0);
            ToMain(eng, 0); CastCommander(eng, 0, key);
            if (high) eng.TestSbaAblation = GameEngine.SbaAblation.MadeTooHigh;
            eng.TestMoveObject(Card(eng, key)!.Id, Zone.Exile);
            Assert.Equal(!high, Asked0(eng), "704.6d: the choice");
        }
    }

    [MtgTest]
    public static void Test_CZ_Ablation_NoDeclineFlag_Fails() => Cz(GameEngine.CzAblation.NoDeclineFlag, Test_CZ_704_6d_Declined_NotOfferedAgainUntilItMoves, "NoDeclineFlag");

    /// <summary>A bounced commander whose owner declines 903.9b goes to the hand (part A's behaviour, now the "no" answer). Cast
    /// from hand it pays no tax and isn't counted (903.8 counts command-zone casts only).</summary>
    [MtgTest]
    public static void Test_CZ_903_9b_BounceDeclined_GoesToHand_CastFromHandNoTax()
    {
        var eng = Two(9107, "cz_seer", d0: new[] { ("cz_bounce", 6) }, rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 0, "cz_bounce", Card(eng, key)!.Id);
        Assert.Equal("903.9b", Asked(eng).Rule, "903.9b is offered");
        Answer(eng, false);
        Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest);
        Assert.Equal(Zone.Hand, Card(eng, key)!.Zone, "declined: to the hand");
        Assert.False(Asked0(eng), "no 704.6d offer for a hand");
        ToMain(eng, 0);
        TestHelpers.Cast(eng, 0, Card(eng, key)!.Id);
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Select(d => d.Request).OfType<ManaPaymentRequest>().Last().Cost == ManaCost.Parse("{2}{G}"), "from hand: the printed cost");
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, 0));
        Assert.Equal(1, eng.State.Players[0].CommanderCasts!.Single().Casts, "only the command-zone cast is counted");
        Finish(eng);
    }

    // ---------------------------------------------------------------- §4 commander damage
    private static void AttackWith(GameEngine eng, int p, IEnumerable<int> ids, int defender)
    {
        var da = ToDeclare(eng, p);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, p, ids.Select(id => new AttackAssignment(id, defender)).ToImmutableArray())));
        Until(eng, e => e.State.IsGameOver || e.State.Step is TurnStep.Main2 or TurnStep.End);
    }

    /// <summary>Scenario 3: a 7-power commander deals 14, dies, comes back, is recast for {2} more and hits a third time: 21 from
    /// one commander loses the game (704.6c, 903.10a), across a zone change (the key, 903.3). A token copy's damage and
    /// non-combat damage don't count.</summary>
    [MtgTest]
    public static void Test_CZ_21CombatDamage_AcrossZoneChange_TokenCopyAndNonCombatDontCount()
    {
        var eng = Two(9108, "cz_colossus", "cz_pinger", d0: new[] { ("cz_slay", 6) }, d1: new[] { ("cz_tokcopy", 6) }, rampTo: 13);
        int key = Key(eng, 0), pk = Key(eng, 1);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        for (int hit = 0; hit < 2; hit++)
        {
            ToMain(eng, 0);
            AttackWith(eng, 0, new[] { Card(eng, key)!.Id }, 1);
        }
        Assert.Equal(14, eng.State.Players[1].CommanderDamage!.Single(d => d.Key == key).Amount, "14 from the colossus");
        Assert.Equal(40 - 14, eng.State.Players[1].Life, "life too");
        // p1 makes a token copy of the colossus and hits p0 with it: not commander damage (903.3).
        ToMain(eng, 1);
        CastAt(eng, 1, "cz_tokcopy", Card(eng, key)!.Id);
        int tok = eng.State.Battlefield.First(id => eng.State.Objects[id].IsToken);
        Assert.Null(eng.State.Objects[tok].CommanderKey, "a token copy is not a commander");
        ToMain(eng, 1);
        AttackWith(eng, 1, new[] { tok }, 0);
        Assert.Equal(33, eng.State.Players[0].Life, "the token copy hit p0 for 7");
        Assert.Null(eng.State.Players[0].CommanderDamage, "a token copy's damage is not commander damage");
        // It dies and comes back; the next cast pays {2} more; the record is the card's, so it carries on.
        ToMain(eng, 0);
        CastAt(eng, 0, "cz_slay", Card(eng, key)!.Id);
        Answer(eng, true);
        ToMain(eng, 0);
        Assert.Equal(ManaCost.Parse("{6}"), CastCommander(eng, 0, key), "recast: {2} more");
        Assert.False(eng.State.IsGameOver, "not yet");
        ToMain(eng, 0);
        AttackWith(eng, 0, new[] { Card(eng, key)!.Id }, 1);
        Assert.True(eng.State.Players[1].HasLost, "21 combat damage from one commander: p1 loses (704.6c)");
        Assert.True(eng.State.Players[1].Life > 0, "with life left (40 - 28 = 12): the loss is 704.6c's, not 704.5a's");
        Assert.True(eng.Log.OfType<PlayerLostEvent>().Any(l => l.PlayerIndex == 1 && l.Reason.StartsWith("704.6c")), "the reason is 704.6c");
        Assert.Equal(0, eng.State.Players[0].CommanderDamage?.Count ?? 0, "nothing recorded on the attacker");
        Finish(eng);
    }

    /// <summary>0.3.31 (ruling 767b7d2 change 5; CR 120.8, 615.6, 903.10a): a commander's combat damage that a prevention stops entirely
    /// is no damage dealt: the committed zero-amount event adds nothing to the tally and costs no life.</summary>
    [MtgTest]
    public static void Test_CZ_PreventedCommanderDamage_NotRecorded()
    {
        var db = new CardDatabase(Db().All.Where(d => d.Id != "pv_sanctuary").Concat(DslLoader.LoadFromJson(PreventionTests.Doc(PreventionTests.Sanctuary)).All));
        var eng = Game(9131, new() { new() { "cz_colossus" }, new() }, new() { Deck("forest", ("cz_slay", 6)), Deck("forest", ("pv_sanctuary", 4)) }, 13, db);
        int key = Key(eng, 0);
        int sanct = eng.State.Objects.Values.First(o => o.DefinitionId == "pv_sanctuary" && o.Zone == Zone.Library).Id;
        eng.TestMoveObject(sanct, Zone.Battlefield);
        Assert.True(eng.State.ReplacementEffects.Any(e => e.SourceDefId == "pv_sanctuary" && e.PreventAll), "p1's 'prevent all damage to you'");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        ToMain(eng, 0);
        int mark = eng.Log.Count;
        AttackWith(eng, 0, new[] { Card(eng, key)!.Id }, 1);
        var hit = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Single(d => d.RecipientPlayerIndex == 1 && d.IsCombat);
        Assert.True(hit.Amount == 0 && hit.CommanderKey == key, "the commander's combat damage event, prevented in full");
        Assert.Equal(40, eng.State.Players[1].Life);
        Assert.Null(eng.State.Players[1].CommanderDamage, "nothing added to the tally (903.10a: damage dealt)");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_CZ_NonCombatDamage_ByCommander_NotRecorded()
    {
        var eng = Two(9109, "cz_pinger", rampTo: 7);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        ToMain(eng, 0);
        int pid = Card(eng, key)!.Id;
        var pr = (PriorityActionRequest)eng.Pending!;
        var act = pr.Available.First(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == pid);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, act.Type, pid, act.AbilityIndex)));
        var at = (AbilityTargetsRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(at.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1)))));
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, 0));
        Assert.Equal(37, eng.State.Players[1].Life, "3 damage dealt");
        Assert.Null(eng.State.Players[1].CommanderDamage, "non-combat damage is not commander damage (903.10a)");
        Assert.True(eng.Log.OfType<DamageDealtEvent>().All(d => d.CommanderKey == null || d.IsCombat), "no key on non-combat damage");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ_Ablation_NonCombatCounts_Fails() => Cz(GameEngine.CzAblation.NonCombatCounts, Test_CZ_NonCombatDamage_ByCommander_NotRecorded, "NonCombatCounts");

    // ---------------------------------------------------------------- §5 controls a commander (903.3d, INT-16)
    [MtgTest]
    public static void Test_CZ_ControlsACommander_AnyPlayers_NotACopy_INT16()
    {
        var eng = Two(9110, "cz_seer", "cz_colossus", d0: new[] { ("cz_anthem", 4), ("c_thief", 4), ("cz_tokcopy", 4), ("grizzly", 6) }, rampTo: 11);
        int k1 = Key(eng, 1);
        int bear = TestHelpers.SetupCreature(eng, 0, "grizzly");
        DrawUntil(eng, 0, "cz_anthem");
        ToMain(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "cz_anthem"));
        Until(eng, e => e.State.Stack.IsEmpty && MainFor(e, 0));
        int P() => EffectHooks.FullPower(eng.State.Objects[bear], eng.State, eng.Cards);
        Assert.Equal(2, P(), "p0's commander is in the command zone: no commander on the battlefield");
        // p1 casts its commander; p0 makes a token copy of it: a copy is not a commander (903.3).
        ToMain(eng, 1);
        CastCommander(eng, 1, k1);
        ToMain(eng, 0);
        CastAt(eng, 0, "cz_tokcopy", Card(eng, k1)!.Id);
        Assert.True(eng.State.Battlefield.Any(id => eng.State.Objects[id].IsToken && eng.State.Objects[id].CommanderKey == null), "a token copy, with no key");
        Assert.Equal(2, P(), "controlling a token copy of a commander is not controlling a commander (903.3)");
        // p0 takes control of every creature (c_thief), p1's commander included: "a commander" is any player's (903.3d; the
        // Fierce Guardianship ruling, INT-16). (The legend rule then puts the token copy into the graveyard.)
        ToMain(eng, 0);
        CastThief(eng, 0);
        Assert.Equal(0, EffectHooks.DerivedController(Card(eng, k1)!, eng.State, eng.Cards), "p0 controls p1's commander");
        Assert.Equal(3, P(), "controls another player's commander: +1/+1 (903.3d, INT-16)");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_CZ_Ablation_CommanderByDefId_Fails() => Cz(GameEngine.CzAblation.CommanderByDefId, Test_CZ_ControlsACommander_AnyPlayers_NotACopy_INT16, "CommanderByDefId");

    // ---------------------------------------------------------------- §6 leaving (800.4a)
    /// <summary>Leave case (c), for the leave test's scripted setups: four players, p0's commander was destroyed by p1 and p0's
    /// 704.6d choice is pending (each seat then leaves: the owner asked, the destroyer, bystanders).</summary>
    internal static GameEngine LeaveSetup704_6d()
    {
        var eng = Game(9113, new() { new() { "cz_seer" }, new() { "cz_colossus" }, new() { "cz_squire" }, new() { "cz_twin" } },
            new() { Deck("forest"), Deck("forest", ("cz_slay", 10)), Deck("forest"), Deck("forest") }, rampTo: 13);
        int key = Key(eng, 0);
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        CastAt(eng, 1, "cz_slay", Card(eng, key)!.Id);
        Asked(eng);
        return eng;
    }

    /// <summary>Leave cases (a) and (b): a leaver's commander in the command zone, and one on the battlefield under another
    /// player's control, both leave the game with their owner (800.4a).</summary>
    [MtgTest]
    public static void Test_CZ_Leave_CommandZoneAndStolenCommander_LeaveWithOwner()
    {
        var eng = Game(9111, new() { new() { "cz_seer" }, new() { "cz_colossus", "cz_twin" }, new() { "cz_squire" } },
            new() { Deck("forest", ("c_thief", 8)), Deck("forest"), Deck("forest") }, rampTo: 10);
        int stolenKey = Key(eng, 1, 0), czKey = Key(eng, 1, 1);
        ToMain(eng, 1);
        CastCommander(eng, 1, stolenKey);
        ToMain(eng, 0);
        CastThief(eng, 0);
        Assert.Equal(0, EffectHooks.DerivedController(Card(eng, stolenKey)!, eng.State, eng.Cards), "p0 controls p1's commander");
        Assert.Equal(Zone.Command, Card(eng, czKey)!.Zone, "p1's other commander is in the command zone");
        eng.LeavePlayer(1);
        Assert.Null(Card(eng, stolenKey), "(b) the stolen commander left with its owner (800.4a)");
        Assert.Null(Card(eng, czKey), "(a) the command-zone commander left too");
        Assert.True(eng.State.Command.All(id => eng.State.Objects[id].OwnerIndex != 1), "nothing of p1's in the command zone");
        int tl = eng.State.TurnNumber;
        Until(eng, e => e.State.TurnNumber > tl + 2 && e.Pending is PriorityActionRequest);
        Finish(eng);
    }

    /// <summary>Leave case (f), ruling 4a1c595 Q4 (declared approximation, DECISIONS): damage records from a leaver's commander
    /// keep counting. The colossus's third hit takes p1 to 21; the same combat's damage to p2 pauses for p2's 616.1 order (two
    /// prevention shields), so the check hasn't run yet when p0 (the colossus's owner) leaves. At that check p1 loses.</summary>
    [MtgTest]
    public static void Test_CZ_Leave_21FromLeaversCommander_StillLoses_Q4()
    {
        if (FuzzTests.ExamplePool() == null) throw new SkipException("contract/examples not on disk (fog_shield, peace_watch)");
        var eng = Game(9112, new() { new() { "cz_colossus" }, new() { "cz_seer" }, new() { "cz_squire" } },
            new() { Deck("forest", ("grizzly", 8)), Deck("forest"), Deck("plains", ("fog_shield", 6), ("peace_watch", 6)) }, rampTo: 9);
        int key = Key(eng, 0);
        TestHelpers.SetupCreature(eng, 2, "fog_shield");
        TestHelpers.SetupCreature(eng, 2, "peace_watch");
        int g = TestHelpers.SetupCreature(eng, 0, "grizzly");
        ToMain(eng, 0);
        CastCommander(eng, 0, key);
        for (int hit = 0; hit < 2; hit++)
        {
            ToMain(eng, 0);
            AttackWith(eng, 0, new[] { Card(eng, key)!.Id }, 1);
        }
        Assert.Equal(14, eng.State.Players[1].CommanderDamage!.Single().Amount, "14 so far");
        ToMain(eng, 0);
        var da = ToDeclare(eng, 0);
        TestHelpers.AutoAnswerReplacementOrder = false;
        try
        {
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, 0, ImmutableArray.Create(
                new AttackAssignment(Card(eng, key)!.Id, 1), new AttackAssignment(g, 2)))));
            Until(eng, e => e.Pending is ReplacementOrderRequest);
        }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Assert.Equal(21, eng.State.Players[1].CommanderDamage!.Single(d => d.Key == key).Amount, "21 recorded; the check hasn't run (p2's damage is paused)");
        Assert.False(eng.State.Players[1].HasLost, "not yet");
        eng.LeavePlayer(0);
        Assert.Null(Card(eng, key), "the colossus left with its owner (800.4a)");
        Until(eng, e => e.State.IsGameOver || e.State.Players[1].HasLost);
        Assert.True(eng.State.Players[1].HasLost, "the record still counts: p1 loses at the next check (704.6c; Q4)");
        Assert.True(eng.Log.OfType<PlayerLostEvent>().Any(l => l.PlayerIndex == 1 && l.Reason.StartsWith("704.6c")), "704.6c");
        Finish(eng);
    }
}
