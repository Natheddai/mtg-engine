using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Prepared creatures (CR 723.1-723.4, 704.5e, 601.2i) and Lorehold Archivist // Restore Relic (D119; ruling ENGINE-2026-12-26-prepared). [wotc] = a Wizards ruling, all of 2026-03-20. Every scenario ends with
/// ValidateState and replay (Done).</summary>
public static class PreparedTests
{
    internal const string Archivist = "lorehold_archivist", Spell = Archivist + "::prepare", File = "prepare-lorehold-archivist";
    private const string Rock = "r_rock", Golem = "r_golem", Elf = "r_elf", Zap = "r_zap", Bell = "r_bell", Boss = "r_boss", Hydra = "r_hydra", Sees = "r_sees", Tax = "r_tax", Cheap = "r_cheap", No = "r_no",
        Truce = "r_truce", Helm = "helm_of_the_host", Two = "r_two", Has = "r_has", Pumped = "r_pumped", YouP = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string On(string trigger, string effects) => "{\"kind\":\"triggered\",\"trigger\":" + trigger + ",\"effects\":[" + effects + "]}";
    private static string Gain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + YouP + "}";
    private static string Enters(string effects) => On("{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}", effects);
    private static string Costs(string direction) => ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"" + direction + "\",\"amount\":{\"mana\":\"{1}\"},\"affected\":{\"of\":\"spell\"}}]";
    private const string Upkeep = "{\"on\":\"upkeep\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}}", Becomes = "{\"node\":\"becomePrepared\",\"target\":{\"self\":true}}";
    /// <summary>A second prepare card, with an instant that has no target: it becomes prepared at each of your upkeeps, and can be sacrificed for {W}.</summary>
    internal static readonly string Second = C(Truce, "Creature", "{0}", Body("Cat", 3, 3, ",\"layout\":\"prepare\",\"prepare\":{\"name\":\"Small Truce\",\"manaCost\":\"{W}\",\"types\":[\"Instant\"],\"text\":\"You gain 5 life.\",\"spell\":{\"targets\":\"none\",\"effects\":["
        + Gain(5) + "]}},\"abilities\":[" + On(Upkeep, Becomes) + ",{\"kind\":\"activated\",\"costs\":[{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"target\":" + YouP + "}]}]"));
    private static readonly string[] Extra =
    {
        Second, C(Rock, "Artifact", "{0}", ""), C(Golem, "Artifact\",\"Creature", "{0}", Body("Golem", 2, 2)), C(Elf, "Creature", "{0}", Body("Elf", 1, 1)),
        C(Zap, "Instant", "{0}", ",\"spell\":{\"targets\":\"none\",\"effects\":[" + Gain(1) + "]}"), C(Bell, "Artifact", "{0}", ",\"abilities\":[" + Enters(Gain(7)) + "]"),
        C(Boss, "Creature", "{0}", Body("Giant", 6, 6, ",\"supertypes\":[\"Legendary\"]")), C(Hydra, "Creature", "{X}{R}", Body("Hydra", 1, 1)), C(Tax, "Artifact", "{0}", Costs("increase")), C(Cheap, "Artifact", "{0}", Costs("reduce")),
        C(Sees, "Enchantment", "{0}", ",\"abilities\":[" + On("{\"on\":\"castSpell\",\"source\":{\"of\":\"spell\",\"controller\":\"you\",\"anyTypes\":[\"Instant\",\"Sorcery\"]}}", Gain(100)) + "]"),
        "{\"id\":\"" + Two + "\",\"oracleId\":\"" + Two + "\",\"name\":\"Two Faces // Other Face\",\"layout\":\"dfc\",\"faces\":[{\"name\":\"Two Faces\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"abilities\":[" + On(Upkeep, "{\"node\":\"transform\",\"target\":{\"self\":true}}") + "]},{\"name\":\"Other Face\",\"types\":[\"Creature\"],\"power\":4,\"toughness\":4}]}",
        C(Has, "Enchantment", "{0}", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":" + Upkeep + ",\"interveningIf\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"controller\":\"you\",\"anyTypes\":[\"Artifact\",\"Creature\"]},\"atLeast\":2},\"effects\":[" + Gain(3) + "]}]"),
        C(Pumped, "Creature", "{0}", Body("Hydra", 1, 1, ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterWithCounters\",\"kind\":\"p1p1\",\"amount\":2},\"duration\":\"indefinite\"}]")),
        C(No, "Instant", "{0}", ",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = SagaTests.Db().All.Concat(CommandZoneTests.Db().All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { AuraTests.Shape(File), AuraTests.Shape("copytoken-helm-of-the-host"), "{\"schemaVersion\":\"0.49\",\"cards\":[" + string.Join(",", Extra) + "]}" }.SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ the game
    /// <summary>Player 0's main phase; what is listed has been there since before this turn. Each player has six Plateaus.</summary>
    private static GameEngine Table(int players, (int P, string Id)[] perms, params string[] cards)
        => BoardOn(Db(), 119, Enumerable.Repeat(6, players).ToArray(), perms, cards.Concat(new[] { Rock, Golem, Elf, Zap, No }).ToArray());
    private static readonly (int, string)[] One1 = { (0, Archivist) };
    private static void Bury(GameEngine eng, int p, params string[] ids) { foreach (string id in ids) Put(eng, p, id, Zone.Graveyard); }
    private static int Copy(GameEngine eng, int id) => OnBf(eng, id) ? O(eng, id).Prepared : -1;
    private static int Copies(GameEngine eng) => eng.State.Exile.Count(x => O(eng, x).IsCopy);
    private static int Mark(GameEngine eng) => eng.Log.OfType<PreparedEvent>().Count();
    /// <summary>To player p's next first main phase, everything resolved on the way.</summary>
    private static void Main1(GameEngine eng, int p) { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > t && e.State.ActivePlayer == p && e.State.Step == TurnStep.Main1 && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest q && q.PlayerIndex == p); }
    /// <summary>An Archivist of player 0's, prepared by its own ability; player 0's main phase with three Rocks in the graveyard.</summary>
    private static (GameEngine Eng, int Archivist) Ready(int players = 2, (int, string)[]? more = null, params string[] cards)
    {
        var eng = Table(players, One1.Concat(more ?? Array.Empty<(int, string)>()).ToArray(), cards); Bury(eng, 0, Rock, Rock, Rock); Main1(eng, 0); int a = One(eng, Archivist, 0);
        Assert.True(Copy(eng, a) > 0, "setup: prepared"); return (eng, a);
    }
    private static bool Offered(GameEngine eng, int copy) => eng.Pending is PriorityActionRequest q && q.Available.Any(a => a.CardObjectId == copy);
    private static bool Refused(GameEngine eng, int p, int copy)
    { PassTo(eng, p); var q = (PriorityActionRequest)eng.Pending!; var was = eng.State; bool no = !eng.SubmitDecision(new PriorityActionResponse(q.RequestId, p, PriorityActionType.CastSpell, copy)).Ok; Assert.True(ReferenceEquals(was, eng.State), "a rejection changes nothing"); return no && !Offered(eng, copy); }
    private static void Mana(GameEngine eng, int p) { PassTo(eng, p); foreach (var color in new[] { ManaColor.Red, ManaColor.White }) eng.TestFact(new ManaAddedEvent(0, p, color, 3)); PassTo(eng, p); }
    /// <summary>That player casts the waiting copy; returns the spell.</summary>
    private static int Cast(GameEngine eng, int p, int copy, int? target = null) { Mana(eng, p); TestHelpers.Cast(eng, p, copy, target); return eng.Log.OfType<SpellCastEvent>().Last().StackId; }
    private static void Countered(GameEngine eng, int spell) { int h = Put(eng, 1, No, Zone.Hand); PassTo(eng, 1); TestHelpers.Cast(eng, 1, h, spell); }
    private static int Grave(GameEngine eng, int p, string id) => eng.State.Players[p].Graveyard.First(x => O(eng, x).DefinitionId == id);
    private static void With(Prepared.Ablation a, Action run) { Prepared.TestAblation = a; try { run(); } finally { Prepared.TestAblation = 0; } }
    private static void Holds(Prepared.Ablation without, Action run) { run(); With(without, () => B1ProtectionTests.Fails(run, without.ToString())); }
    private static void Lose(GameEngine eng, int id, string what) => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, Archivist, what, 0, 0, "self", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber));

    // ------------------------------------------------------------------ the card file and its text
    [MtgTest]
    public static void Test_LoadsAndSays()
    {
        string json = AuraTests.Shape(File), card = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
        var db = DslLoader.LoadFromJson(json); string says = Describe.Card(db.All.First(d => d.PrepareOf == null), db); Console.WriteLine(says);
        foreach (string part in new[] { "First strike", "if there are three or more artifact and/or creature cards in your graveyard", "becomes prepared", "Restore Relic", "{2}{W}{R}", "artifact or creature card from your graveyard", "Create a token that's a copy of it" })
            Assert.True(says.Contains(part, StringComparison.OrdinalIgnoreCase), part + "\n in: " + says);
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        Assert.True(oracle.Check(card, "0.49").Supported && !oracle.Check(card, "0.48").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.49\"", "\"0.48\"")).All.First().Supported, "from v0.49");
        string check = CheckCard.RunJson(json); Assert.True(check.Contains("prepare spell: smoke", StringComparison.Ordinal) && check.Contains("\"pass\"", StringComparison.Ordinal), check);
        check = CheckCard.RunJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + Second + "]}"); Assert.True(check.Contains("\"pass\"", StringComparison.Ordinal), check);
    }

    [MtgTest]
    public static void Test_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string card = System.Text.Json.JsonDocument.Parse(AuraTests.Shape(File)).RootElement.GetProperty("cards")[0].GetRawText();
        void No(string what, string cause, string from, string to)
        {
            string bad = card.Replace(from, to); Assert.True(bad != card, "setup: " + what); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + bad + "]}").All.First(); Console.WriteLine($"  {what}: {d.UnsupportedReason}");
            Assert.True(!d.Supported && !oracle.Check(bad, "0.49").Supported, what); Assert.True(d.UnsupportedReason!.Contains(cause, StringComparison.OrdinalIgnoreCase), $"{what}: {d.UnsupportedReason}");
        }
        No("the layout without its spell", "prepar", "\"prepare\":{", "\"prepar\":{"); No("the spell without its layout", "prepare", "\"layout\":\"prepare\",", ""); No("a prepare spell that is a creature", "", "[\"Sorcery\"]", "[\"Creature\"]");
        No("a prepare spell with {X}", "", "\"manaCost\":\"{2}{R}{W}\"", "\"manaCost\":\"{X}{R}{W}\""); No("cards in an opponent's graveyard counted", "graveyardCount", "\"zone\":\"graveyard\",\"controller\":\"you\",\"anyTypes\":[\"Artifact\",\"Creature\"]},\"atLeast\"", "\"zone\":\"graveyard\",\"controller\":\"opponent\",\"anyTypes\":[\"Artifact\",\"Creature\"]},\"atLeast\"");
        No("cards in exile counted", "graveyardCount", "\"zone\":\"graveyard\",\"controller\":\"you\",\"anyTypes\":[\"Artifact\",\"Creature\"]},\"atLeast\"", "\"zone\":\"exile\",\"controller\":\"you\",\"anyTypes\":[\"Artifact\",\"Creature\"]},\"atLeast\"");
        No("another creature becomes prepared", "", "\"node\":\"becomePrepared\",\"target\":{\"self\":true}", "\"node\":\"becomePrepared\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}");
    }

    /// <summary>The loader and the oracle agree about every one-word change of the card.</summary>
    [MtgTest]
    public static void Test_Mutations_LoaderAgreesWithOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>(); int n = 0, refused = 0;
        string[] words = { "each", "target", "player", "permanent", "card", "you", "opponent", "any", "Artifact", "Creature", "Instant", "Sorcery", "Enchantment", "graveyard", "exile", "hand", "becomePrepared", "graveyardCount", "controls", "movedByPreviousEffect", "prepare", "adventure", "none", "targetCardInGraveyard", "upkeep", "endStep", "triggered" };
        foreach (string json in new[] { AuraTests.Shape(File), "{\"cards\":[" + Second + "]}" })
            foreach (var (card, _) in BatchE7aTests.Mutants(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(), words, everywhere: true))
            {
                bool loads; try { loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.49\",\"cards\":[" + card + "]}").All.First().Supported; } catch (Exception) { loads = false; }
                bool says = oracle.Check(card, "0.49").Supported; n++; if (!loads) refused++; if (loads != says) wrong.Add($"loader {loads}, oracle {says}: {card}");
            }
        Console.WriteLine($"  {n} changed cards, {refused} refused"); Assert.True(n > 100 && refused > 50, "it changed something"); Assert.True(wrong.Count == 0, $"{wrong.Count}: " + string.Join("\n", wrong.Take(5)));
    }

    // ------------------------------------------------------------------ the upkeep trigger (603.4)
    /// <summary>[wotc]: three cards that are artifacts and/or creatures; an artifact creature counts once; cards in another graveyard, other cards and tokens don't count.</summary>
    [MtgTest]
    public static void Test_Trigger_ThreeCards()
    {
        void Case(string what, bool yes, string[] mine, params string[] theirs)
        {
            var eng = Table(2, One1); Bury(eng, 0, mine); Bury(eng, 1, theirs); Main1(eng, 0); int a = One(eng, Archivist, 0);
            Assert.Equal((yes ? 1 : 0, yes ? 1 : 0, yes), (eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.SourceObjectId == a), Copies(eng), Copy(eng, a) > 0), what); Done(eng);
        }
        Case("two", false, new[] { Rock, Elf }); Case("three", true, new[] { Rock, Elf, Elf }); Case("four", true, new[] { Rock, Rock, Elf, Elf }); Case("an artifact creature and two others", true, new[] { Golem, Rock, Elf });
        Case("an artifact creature counts once", false, new[] { Golem, Rock, Zap }); Case("three instants", false, new[] { Zap, Zap, Zap }); Case("in an opponent's graveyard", false, new[] { Rock, Rock }, Rock, Rock, Rock);
        var e = Table(2, One1); Bury(e, 0, Rock, Rock, Rock); Main1(e, 1); Assert.Equal(0, Mark(e), "not in an opponent's upkeep"); Done(e);
    }

    /// <summary>603.4: three as it triggers, two as it resolves: nothing happens.</summary>
    [MtgTest]
    public static void Test_Trigger_AskedAgain()
    {
        void Run()
        {
            var eng = Table(2, One1); Bury(eng, 0, Rock, Rock, Rock); OnStack(eng, Archivist); eng.TestMoveObject(Grave(eng, 0, Rock), Zone.Exile); Settle(eng);
            Assert.Equal((0, 0), (Mark(eng), Copies(eng)), "one was exiled in response"); Done(eng);
        }
        Run(); GameEngine.TestTriggerConditionNoRecheck = true; try { B1ProtectionTests.Fails(Run, "the \"if\" isn't asked again"); } finally { GameEngine.TestTriggerConditionNoRecheck = false; }
    }

    // ------------------------------------------------------------------ becoming prepared (723.3a), staying so (723.3c, 723.3d)
    /// <summary>723.1, 723.3a: one copy with the spell's characteristics only, in exile, public; not a second one while it is prepared; again on the next upkeep after the spell was cast.</summary>
    [MtgTest]
    public static void Test_OneCopy_AndAgain()
    {
        var (eng, a) = Ready(); int c = Copy(eng, a); Assert.Equal((Spell, Zone.Exile, true), (O(eng, c).DefinitionId, O(eng, c).Zone, O(eng, c).IsCopy)); Assert.Equal("Restore Relic", Db().Get(Spell).Name);
        foreach (int seat in new[] { 0, 1 })
        {
            var v = eng.ViewFor(seat); Assert.Equal(c, v.Battlefield.Single(x => x.ObjectId == a).Prepared, "the view"); var card = v.Exile.Single(x => x.ObjectId == c);
            Assert.Equal((a, "Lorehold Archivist"), (card.PreparedBy ?? 0, card.PreparedByName), "the waiting copy");
        }
        Main1(eng, 0); Assert.Equal((c, 1, 1), (Copy(eng, a), Mark(eng), Copies(eng)), "still prepared: nothing new");
        Cast(eng, 0, c); Settle(eng); Assert.Equal((0, 0), (Copy(eng, a), Copies(eng)), "cast"); Bury(eng, 0, Elf); Main1(eng, 0); Assert.Equal((2, 1), (Mark(eng), Copies(eng)), "prepared again"); Assert.True(Copy(eng, a) != c, "a new copy"); Done(eng);
    }

    /// <summary>723.3c, 704.5e: the copy ceases to exist at once when the permanent leaves the battlefield, however it leaves; back again it isn't prepared (400.7).</summary>
    [MtgTest]
    public static void Test_Leaves()
    {
        Holds(Prepared.Ablation.CopyOutlivesPermanent, () =>
        {
            foreach (var to in new[] { Zone.Graveyard, Zone.Exile, Zone.Hand, Zone.Library })
            {
                var (eng, a) = Ready(); int c = Copy(eng, a); eng.TestMoveObject(a, to); Assert.Equal((0, false, false), (Copies(eng), eng.State.Exile.Contains(c), eng.State.Objects.ContainsKey(c)), to + ": gone in the same step"); Settle(eng);
                if (to != Zone.Library) { int had = eng.State.Objects.Values.Where(o => o.OwnerIndex == 0 && o.DefinitionId == Archivist && o.Zone == to).Max(o => o.Id); eng.TestMoveObject(had, Zone.Battlefield); int again = One(eng, Archivist, 0); Settle(eng); Assert.Equal((0, 0), (Copy(eng, again), Copies(eng)), "a new object"); }
                Done(eng);
            }
        });
        var (e, _) = Ready(3); e.LeavePlayer(0); Assert.Equal(0, Copies(e), "its owner left the game"); Assert.True(!e.State.Objects.Values.Any(o => o.DefinitionId == Spell), "nothing is left of it"); FuzzTests.ValidateState(e);
    }

    /// <summary>723.3c: without abilities, not a creature, or a copy of something else, it stays prepared and the spell may be cast.</summary>
    [MtgTest]
    public static void Test_WhatKeepsIt()
    {
        foreach (string what in new[] { "removeAllAbilities", "copy" })
        {
            var (eng, a) = Ready(2, new[] { (0, Elf) }); int c = Copy(eng, a);
            if (what == "copy") eng.TestFact(new CopiedEvent(0, new CopyEntry(eng.State.NextCopyId, a, Elf, null, null, eng.Log.Count))); else Lose(eng, a, what);
            Assert.Equal((c, 1), (Copy(eng, a), Copies(eng)), what); Cast(eng, 0, c, Grave(eng, 0, Rock)); Settle(eng); Assert.Equal((0, 0, 1), (Copy(eng, a), Copies(eng), Tokens(eng, Rock).Count), what + ": cast"); Done(eng);
        }
    }

    /// <summary>723.3b, 109.4: whoever controls it now may cast the copy, nobody else; the token is that player's.</summary>
    [MtgTest]
    public static void Test_Stolen()
    {
        Holds(Prepared.Ablation.OwnerMayCast, () =>
        {
            var (eng, a) = Ready(3); int c = Copy(eng, a); Bury(eng, 1, Elf); Steal(eng, a, 1); Assert.Equal((c, 1), (Copy(eng, a), Copies(eng)), "still prepared"); Mana(eng, 0); Assert.True(Refused(eng, 0, c), "not its owner"); Main1(eng, 1); Assert.True(!Offered(eng, c) || eng.Pending!.PlayerIndex == 1);
            Assert.Equal(1, Mark(eng), "the upkeep of its new controller, who has one card"); Cast(eng, 1, c, Grave(eng, 1, Elf)); Assert.Equal(0, Copy(eng, a), "no longer prepared"); Settle(eng); Assert.Equal((1, 0), (Tokens(eng, Elf, 1).Count, Tokens(eng, Rock).Count)); Done(eng);
        });
    }

    /// <summary>The reading listed in the ruling (723.3c, 800.4a): a player who took the prepared creature leaves: it goes back, still prepared. Its owner leaves: both are gone.</summary>
    [MtgTest]
    public static void Test_Stolen_AndAPlayerLeaves()
    {
        var (eng, a) = Ready(3); int c = Copy(eng, a); Steal(eng, a, 1); eng.LeavePlayer(1); Settle(eng); Assert.Equal((true, c, 1), (OnBf(eng, a), Copy(eng, a), Copies(eng)), "the thief left"); Done(eng);
        (eng, a) = Ready(3); Steal(eng, a, 1); eng.LeavePlayer(0); Assert.Equal((false, 0), (OnBf(eng, a), Copies(eng)), "the owner left"); Settle(eng); FuzzTests.ValidateState(eng);
    }

    /// <summary>723.2, 707.2: a copy of a prepared creature has the prepare spell but isn't prepared; it becomes so by its own ability, with a copy of its own.</summary>
    [MtgTest]
    public static void Test_CopyOfAPreparedCreature()
    {
        var (eng, a) = Ready(2, new[] { (0, Helm) }); Attach(eng, One(eng, Helm, 0), a); LeaveForced.Until(eng, e => Tokens(e, Archivist).Count == 1); int t = Tokens(eng, Archivist)[0]; Settle(eng);
        Assert.Equal((0, 1), (Copy(eng, t), Copies(eng)), "the token isn't prepared"); Attach(eng, One(eng, Helm, 0), t); Main1(eng, 0); Assert.True(Copy(eng, t) > 0 && Copy(eng, t) != Copy(eng, a), "by its own trigger"); Assert.Equal(2, Copies(eng));
        eng.TestMoveObject(t, Zone.Graveyard); Settle(eng); Assert.True(Copies(eng) == 1 && Copy(eng, a) > 0, "the token's copy goes with it"); Done(eng);
    }

    // ------------------------------------------------------------------ casting the copy (723.3b, 601)
    /// <summary>601.2, 723.3b: no permission without the mana, the time or a target; then it is an ordinary cast from exile, by its controller, for its mana cost.</summary>
    [MtgTest]
    public static void Test_Cast_WhenAndForWhat()
    {
        var (eng, a) = Ready(); int c = Copy(eng, a); Assert.True(Refused(eng, 0, c) || eng.Pending is not PriorityActionRequest, "no mana in the pool");
        (eng, a) = Ready(); c = Copy(eng, a); Mana(eng, 0); Assert.True(Offered(eng, c), "enough mana"); foreach (int id in eng.State.Players[0].Graveyard.ToArray()) eng.TestMoveObject(id, Zone.Exile); PassTo(eng, 0); Assert.True(Refused(eng, 0, c), "no target"); Assert.Equal(c, Copy(eng, a)); Done(eng);
        (eng, a) = Ready(); c = Copy(eng, a); LeaveForced.Until(eng, e => e.State.Step == TurnStep.BeginningOfCombat && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); Mana(eng, 0); Assert.True(Refused(eng, 0, c), "a sorcery, in combat"); Assert.Equal(c, Copy(eng, a)); Done(eng);
        (eng, a) = Ready(); c = Copy(eng, a); Cast(eng, 0, c); var spell = eng.State.Objects.Values.Single(o => o.Zone == Zone.Stack); Assert.Equal((Spell, 0, 0, true, false), (spell.DefinitionId, spell.OwnerIndex, spell.ControllerIndex, spell.IsCopy, spell.IsToken), "on the stack"); Assert.Equal((0, 0), (Copy(eng, a), Copies(eng)), "unprepared as it became cast");
        Assert.Equal(2, eng.State.Players[0].Mana.Total, "{2}{R}{W} of six"); Settle(eng); Assert.True(!eng.State.Objects.Values.Any(o => o.DefinitionId == Spell), "the copy is gone (704.5e)"); Assert.Equal(1, Tokens(eng, Rock).Count); Done(eng);
        // only the creature may be cast from hand
        eng = Table(2, One1, Archivist); int h = Put(eng, 0, Archivist, Zone.Hand); PassTo(eng, 0); Mana(eng, 0); var q = (PriorityActionRequest)eng.Pending!; Assert.Equal(1, q.Available.Count(x => x.CardObjectId == h), "one way to cast the card"); TestHelpers.Cast(eng, 0, h); Settle(eng); Assert.Equal(2, All(eng, Archivist, 0).Count); Assert.Equal(0, Copies(eng), "it doesn't enter prepared"); Done(eng);
    }

    /// <summary>601.2i: casting it is what unprepares, so there is no second cast; a cast taken back leaves everything as it was (734.1).</summary>
    [MtgTest]
    public static void Test_Cast_Once_OrTakenBack()
    {
        Holds(Prepared.Ablation.StaysPrepared, () => { var (eng, a) = Ready(); int c = Copy(eng, a); Cast(eng, 0, c); Assert.Equal((0, 1), (Copy(eng, a), eng.Log.OfType<UnpreparedEvent>().Count())); Settle(eng); Mana(eng, 0); Assert.True(!Offered(eng, c), "not twice"); Done(eng); });
        var (e, b) = Ready(); int copy = Copy(e, b); Mana(e, 0); var q = (PriorityActionRequest)e.Pending!; Ok(e.SubmitDecision(new PriorityActionResponse(q.RequestId, 0, PriorityActionType.CastSpell, copy))); Assert.True(e.Pending is TargetSelectionRequest, "asks for the target");
        Ok(e.SubmitDecision(new CancelResponse(e.Pending!.RequestId, 0))); Assert.Equal((copy, 1), (Copy(e, b), Copies(e)), "taken back"); Mana(e, 0); Assert.True(Offered(e, copy), "and offered again"); Cast(e, 0, copy); Settle(e); Assert.Equal(1, Tokens(e, Rock).Count); Done(e);
    }

    /// <summary>[wotc]: countered, or its target gone (608.2b): the creature stays unprepared and the copy is gone.</summary>
    [MtgTest]
    public static void Test_Cast_Countered_OrNoTarget()
    {
        foreach (bool countered in new[] { true, false })
        {
            var (eng, a) = Ready(); int t = Grave(eng, 0, Rock), s = Cast(eng, 0, Copy(eng, a), t); if (countered) Countered(eng, s); else eng.TestMoveObject(t, Zone.Exile); Settle(eng);
            Assert.Equal((0, 0, 0), (Copy(eng, a), Copies(eng), Tokens(eng, Rock).Count), countered ? "countered" : "target gone"); Assert.True(!eng.State.Objects.Values.Any(o => o.DefinitionId == Spell), "no copy anywhere"); Done(eng);
        }
    }

    /// <summary>601.2f: taxes and reductions count; 601.2i: "whenever you cast" sees it.</summary>
    [MtgTest]
    public static void Test_Cast_CostChanges_AndTriggers()
    {
        foreach (var (card, left) in new[] { (Tax, 1), (Cheap, 3) })
        { var (eng, a) = Ready(2, new[] { (1, card), (0, Sees) }); Cast(eng, 0, Copy(eng, a)); Assert.Equal(left, eng.State.Players[0].Mana.Total, card); int life = Life(eng, 0); Settle(eng); Assert.Equal(life + 100, Life(eng, 0), "you cast a sorcery"); Done(eng); }
    }

    /// <summary>723.3a: the trigger copied: the second ability finds it prepared already and does nothing.</summary>
    [MtgTest]
    public static void Test_TriggerCopied()
    {
        var eng = Table(2, One1.Append((0, StackCopyTests.Strionic)).ToArray()); Bury(eng, 0, Rock, Rock, Rock); OnStack(eng, Archivist); PassTo(eng, 0); int item = eng.State.Stack.Single().StackId; TestHelpers.TapAllLands(eng, 0);
        Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, StackCopyTests.Strionic, 0), 0, item)); LeaveForced.Until(eng, e => e.State.Stack.Count(i => i.DefinitionId == Archivist) == 2); Settle(eng); Assert.Equal((1, 1), (Mark(eng), Copies(eng)), "once"); Done(eng);
    }

    /// <summary>A second prepare card, with an instant: cast in an opponent's turn, while the Archivist's own copy waits; each spell unprepares its own creature.</summary>
    [MtgTest]
    public static void Test_AnotherPrepareCard()
    {
        var (eng, a) = Ready(2, new[] { (0, Truce) }); int t = One(eng, Truce, 0), c = Copy(eng, t); Assert.True(c > 0 && Copies(eng) == 2, "both prepared"); Main1(eng, 1); Mana(eng, 0); Assert.True(Offered(eng, c) && !Offered(eng, Copy(eng, a)), "the instant, not the sorcery");
        int life = Life(eng, 0); Cast(eng, 0, c); Assert.True(Copy(eng, t) == 0 && Copy(eng, a) > 0, "its own creature only"); Settle(eng); Assert.Equal((life + 5, 1), (Life(eng, 0), Copies(eng))); Done(eng);
    }

    /// <summary>707.10, 723.3b: a copy of the prepare spell made on the stack isn't cast and unprepares nothing: the creature, prepared again meanwhile, stays so.</summary>
    [MtgTest]
    public static void Test_StackCopy()
    {
        var (eng, a) = Ready(); int first = Grave(eng, 0, Rock); Cast(eng, 0, Copy(eng, a), first); var of = eng.State.Stack.Single(); int waits = eng.State.NextObjectId;
        eng.TestFact(new PreparedEvent(0, a, new GameObject(waits, Spell, 0, 0, Zone.Exile, false, 0, 0, eng.State.TurnNumber) { IsCopy = true })); // as a second trigger would
        eng.TestFact(new SpellCopiedEvent(0, new GameObject(eng.State.NextObjectId, Spell, 0, 0, Zone.Stack, false, 0, 0, eng.State.TurnNumber, false, true), eng.State.NextStackId, 0, ImmutableArray.Create(new Target(TargetType.Card, Grave(eng, 0, Rock) == first ? eng.State.Players[0].Graveyard.Last(x => O(eng, x).DefinitionId == Rock) : first)), of.StackId));
        Assert.Equal((2, waits, 1), (eng.State.Stack.Length, Copy(eng, a), eng.Log.OfType<UnpreparedEvent>().Count()), "the copy unprepares nothing"); Settle(eng); Assert.Equal((2, waits, 1), (Tokens(eng, Rock).Count, Copy(eng, a), Copies(eng)), "both resolved"); Done(eng);
    }

    /// <summary>A known limit (O-86): the mana sources of a cast are used before its card goes to the stack, so a prepared creature sacrificed for the mana that would pay for its own spell takes the copy with it, and the
    /// cast is taken back (by 601.2a the copy would be on the stack by then). No printed prepare card can do this.</summary>
    [MtgTest]
    public static void Test_Cast_PaidWithTheCreatureItself()
    {
        var (eng, _) = Ready(2, new[] { (0, Truce) }); int t = One(eng, Truce, 0), c = Copy(eng, t), life = Life(eng, 0); PassTo(eng, 0); TestHelpers.TapAllLands(eng, 0); LeaveForced.Until(eng, e => e.State.Step == TurnStep.BeginningOfCombat && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: no mana"); var q = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(q.RequestId, 0, PriorityActionType.CastSpell, c)));
        var src = (ManaSourcesRequest)eng.Pending!; Assert.Equal(t, src.Options.Single().ObjectId, "the only source"); Ok(eng.SubmitDecision(new ManaSourcesResponse(src.RequestId, 0, src.Suggested))); if (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, 0, null)));
        Assert.Equal((false, 0, 1), (OnBf(eng, t), eng.State.Stack.Length, eng.State.Players[0].Mana.Total), "taken back, the mana stays"); FuzzTests.ValidateState(eng); Settle(eng); Assert.Equal((life, 1), (Life(eng, 0), Copies(eng)), "only the Archivist's copy waits"); Done(eng);
    }

    /// <summary>"If you control two or more artifacts and/or creatures": the same list of types in the older condition; an artifact creature is one permanent.</summary>
    [MtgTest]
    public static void Test_Controls_AnyOfTheTypes()
    {
        foreach (var (more, yes) in new[] { (new[] { Rock, Elf }, true), (new[] { Golem }, false), (new[] { Golem, Rock }, true), (new[] { Has }, false) })
        { var eng = Table(2, more.Append(Has).Select(x => (0, x)).ToArray()); int life = Life(eng, 0); Main1(eng, 0); Assert.Equal(life + (yes ? 3 : 0), Life(eng, 0), string.Join("+", more)); Done(eng); }
    }

    /// <summary>800.4a, 112.2: the player who cast the spell leaves: it is gone. Its creature's owner leaves while the player who took it has cast the spell: that spell is theirs and resolves.</summary>
    [MtgTest]
    public static void Test_OwnerLeaves_WithTheSpellOnTheStack()
    {
        var (eng, a) = Ready(3); Cast(eng, 0, Copy(eng, a)); eng.LeavePlayer(0); Assert.True(eng.State.Stack.IsEmpty && !eng.State.Objects.Values.Any(o => o.DefinitionId == Spell), "800.4a: the spell is gone"); FuzzTests.ValidateState(eng);
        (eng, a) = Ready(3); Bury(eng, 1, Elf); int c = Copy(eng, a); Steal(eng, a, 1); Main1(eng, 1); Cast(eng, 1, c, Grave(eng, 1, Elf)); eng.LeavePlayer(0); Settle(eng); Assert.Equal((false, 1), (OnBf(eng, a), Tokens(eng, Elf, 1).Count), "cast by the player who stole it: theirs (112.2)"); Done(eng);
    }

    /// <summary>I24: a cast tried on a copy of the game, and a combat preview, change nothing here.</summary>
    [MtgTest]
    public static void Test_Preview()
    {
        var (eng, a) = Ready(); Mana(eng, 0); int c = Copy(eng, a), n = eng.Log.Count; var was = eng.State; var fork = eng.TestFork(); TestHelpers.Cast(fork, 0, c); Settle(fork); Assert.Equal((0, 1), (Copy(fork, a), Tokens(fork, Rock).Count), "the copy of the game");
        eng.PreviewCombatFor(0, new CombatProposal(0, ImmutableArray.Create(new AttackAssignment(a, 1)), default, default)); Assert.True(ReferenceEquals(was, eng.State) && eng.Log.Count == n && Copy(eng, a) == c, "nothing here"); Done(eng);
    }

    // ------------------------------------------------------------------ Restore Relic (608.2b, 707.2)
    /// <summary>The token is the printed card: "enters" triggers work; it isn't tapped, has no haste and stays; an opponent's card and an instant aren't targets.</summary>
    [MtgTest]
    public static void Test_Relic_Token()
    {
        var (eng, a) = Ready(2, null, Bell); Bury(eng, 0, Bell, Zap); Bury(eng, 1, Elf); Mana(eng, 0); var q = (PriorityActionRequest)eng.Pending!; Ok(eng.SubmitDecision(new PriorityActionResponse(q.RequestId, 0, PriorityActionType.CastSpell, Copy(eng, a))));
        Assert.Equal(string.Join(",", eng.State.Players[0].Graveyard.Where(x => O(eng, x).DefinitionId is Rock or Bell).OrderBy(x => x)), string.Join(",", ((TargetSelectionRequest)eng.Pending!).Options.Select(o => o.Id).OrderBy(x => x)), "your artifact and creature cards"); Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 0)));
        int life = Life(eng, 0), bell = Grave(eng, 0, Bell); Cast(eng, 0, Copy(eng, a), bell); Settle(eng); int t = Tokens(eng, Bell).Single(); Assert.Equal((life + 7, false, 1), (Life(eng, 0), O(eng, t).Tapped, eng.State.Exile.Count(x => O(eng, x).DefinitionId == Bell)), "it entered, the card is in exile");
        Main1(eng, 0); Assert.True(OnBf(eng, t), "it stays"); Done(eng);
    }

    /// <summary>707.2: what is printed, not how the permanent last was: no counters, X is 0; a creature token has no haste (302.6).</summary>
    [MtgTest]
    public static void Test_Relic_PrintedCard()
    {
        void Run()
        {
            var (eng, a) = Ready(2, new[] { (0, Hydra) }); int h = One(eng, Hydra, 0); eng.TestSetCounters(h, 3); eng.TestMoveObject(h, Zone.Graveyard); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, Hydra)); Settle(eng); int t = Tokens(eng, Hydra).Single();
            Assert.Equal((1, 1, false), (EffectHooks.FullPower(O(eng, t), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, t), eng.State, eng.Cards), Has(eng, t, "haste")), "a 1/1"); Done(eng);
        }
        Holds(Prepared.Ablation.TokenKeepsCounter, Run);
    }

    /// <summary>704.5j: a legend beside the one you control: you keep one. 723.2: another Archivist: a token with the prepare spell, not prepared. 715.3a (D118): a Saga token starts at chapter I.</summary>
    [MtgTest]
    public static void Test_Relic_LegendArchivistSaga()
    {
        var (eng, a) = Ready(2, new[] { (0, Boss) }, Boss); Bury(eng, 0, Boss); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, Boss)); Settle(eng); Assert.Equal(1, All(eng, Boss, 0).Count, "the legend rule"); Done(eng);
        (eng, a) = Ready(2, null, Archivist); Bury(eng, 0, Archivist); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, Archivist)); Settle(eng); int t = Tokens(eng, Archivist).Single(); Assert.Equal((0, 0), (Copy(eng, t), Copies(eng)), "not prepared"); Bury(eng, 0, Elf); Main1(eng, 0); Assert.True(Copy(eng, t) > 0 && Copies(eng) == 2, "but it can be"); Done(eng);
        (eng, a) = Ready(2, null, SagaTests.Yojimbo); Bury(eng, 0, SagaTests.Yojimbo); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, SagaTests.Yojimbo)); Settle(eng); t = Tokens(eng, SagaTests.Yojimbo).Single();
        Assert.Equal((1, "I"), (NamedCounters.CountOf(O(eng, t), Sagas.Counter), string.Join(",", eng.Log.OfType<TriggerQueuedEvent>().Where(e => e.Trigger.SourceObjectId == t && e.Trigger.Chapter > 0).Select(e => Sagas.Roman(e.Trigger.Chapter)))), "one lore counter"); Done(eng);
    }

    /// <summary>614.12, 707.2: the token enters with the counters the card says; 707.8a: a card with two faces makes a token with both, so it can transform.</summary>
    [MtgTest]
    public static void Test_Relic_EntersWith_TwoFaces()
    {
        var (eng, a) = Ready(2, null, Pumped); Bury(eng, 0, Pumped); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, Pumped)); Settle(eng); Assert.Equal(2, O(eng, Tokens(eng, Pumped).Single()).PlusOneCounters, "enters with two counters"); Done(eng);
        (eng, a) = Ready(2, null, Two); Bury(eng, 0, Two); Cast(eng, 0, Copy(eng, a), Grave(eng, 0, Two)); Settle(eng); int t = eng.State.Battlefield.Single(x => O(eng, x).IsToken); Assert.True(!O(eng, t).Transformed && EffectHooks.DerivedTypes(O(eng, t), eng.State, eng.Cards).types.Contains("Artifact"), "front face");
        Main1(eng, 0); Assert.True(OnBf(eng, t) && O(eng, t).Transformed && EffectHooks.DerivedTypes(O(eng, t), eng.State, eng.Cards).types.Contains("Creature"), "it transformed"); Assert.Equal(4, EffectHooks.FullPower(O(eng, t), eng.State, eng.Cards)); Done(eng);
    }

    /// <summary>903.9a: your commander is exiled and the token made first; then its owner may put the commander into the command zone.</summary>
    [MtgTest]
    public static void Test_Relic_Commander()
    {
        var (eng, a) = Ready(2, null, Boss); int b = eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == Boss); eng = eng.TestFork(eng.State with { CommandZoneMode = true, Objects = eng.State.Objects.SetItem(b, O(eng, b) with { CommanderKey = 77 }) });
        eng.TestMoveObject(b, Zone.Graveyard); b = Grave(eng, 0, Boss); LeaveForced.Until(eng, e => e.Pending is CommanderZoneChoiceRequest); Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(eng.Pending!.RequestId, 0, false))); // it stays in the graveyard
        Cast(eng, 0, Copy(eng, a), b); LeaveForced.Until(eng, e => e.Pending is CommanderZoneChoiceRequest); Assert.Equal(1, Tokens(eng, Boss).Count, "the token first"); Ok(eng.SubmitDecision(new CommanderZoneChoiceResponse(eng.Pending!.RequestId, 0, true))); Settle(eng); Assert.Equal((Zone.Command, 1), (eng.State.Objects.Values.Single(o => o.CommanderKey == 77).Zone, Tokens(eng, Boss).Count), "the command zone, and the token stays"); FuzzTests.ValidateState(eng);
    }
}
