using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>D133 (v0.52): one effect on every permanent a card describes, a rule on a group read live (611.2c), proliferate and scry in every kind of ability. Real cards come from data/shapes/group-*.</summary>
public static class DescribedGroupTests
{
    private const string Creatures = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", Mine = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}", Theirs = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\"}",
        Small = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\",\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":2}]}", You = "{\"of\":\"player\",\"controller\":\"you\"}", Eot = ",\"duration\":\"untilEndOfTurn\"";
    private static readonly string[] Places = { "spell", "activated", "triggered" };
    private static string E(string node, string target, string more = "") => "{\"node\":\"" + node + "\"" + (target == "" ? "" : ",\"target\":" + target) + more + "}";
    private static string Grant(string t, string k) => E("grantKeyword", t, ",\"keyword\":\"" + k + "\"" + Eot);
    private static string Pump(string t, int n) => E("pump", t, $",\"power\":{n},\"toughness\":{n}" + Eot);
    private static string Card(string place, string effects, string targets = "none") => "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{0}\"," + (place == "spell"
        ? "\"types\":[\"Instant\"],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}}"
        : "\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"" + place + "\"," + (place == "activated" ? "\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]" : "\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}") + ",\"effects\":[" + effects + "]}]}");
    private static string File(string card, string version = "0.52") => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
    private static string Body(string id, int p, int t, string more = "") => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Golem\"],\"power\":" + p + ",\"toughness\":" + t + more + "}";
    private const string Mourner = ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}},\"effects\":[{\"node\":\"gainLife\",\"target\":{\"of\":\"player\",\"controller\":\"you\"},\"amount\":1}]}]";
    private static CardDatabase Db(string card, string version = "0.52")
    {
        var d = DslLoader.LoadFromJson(File(string.Join(",", card, Body("own_two", 2, 2), Body("own_big", 4, 4), Body("own_bird", 1, 1, ",\"keywords\":[\"flying\"]"), Body("own_rock", 2, 2, ",\"keywords\":[\"indestructible\"]"), Body("own_mourner", 1, 1, Mourner)), version)); var bad = d.All.FirstOrDefault(c => !c.Supported);
        Assert.True(bad == null, $"{bad?.Id}: {bad?.UnsupportedReason}");
        return new CardDatabase(TestHelpers.Cards().All.Prepend(CheckModes.FuzzPlateau).Concat(d.All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
    }
    private static CardDatabase Shapes() => new(TestHelpers.Cards().All.Prepend(CheckModes.FuzzPlateau).Concat(FuzzTests.ShapePool()).Concat(Db(Card("spell", E("draw", You, ",\"count\":1"))).All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
    /// <summary>The permanents stand, the card is ready in its place, and player 0 uses it: it is on the stack.</summary>
    private static GameEngine Used(CardDatabase db, string place, (int, string)[] perms, string card = "own_card", Action<GameEngine>? before = null, params string[] later)
    {
        var eng = BoardOn(db, 9961, new[] { 2, 2 }, place == "activated" ? perms.Append((0, card)).ToArray() : perms, (place == "activated" ? Array.Empty<string>() : new[] { card }).Concat(later).ToArray());
        ActivatedAbilityTests.NextMain(eng, 0);
        foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 9));
        int me = place == "activated" ? One(eng, card, 0) : Put(eng, 0, card, Zone.Hand);
        before?.Invoke(eng);
        DescribedBoard.Start(eng, place, me, 0, out string? no); Assert.True(no == null, no ?? ""); DescribedBoard.Pay(eng); Assert.Equal(1, eng.State.Stack.Length);
        return eng;
    }
    private static (int P, int T) Size(GameEngine eng, int id) => (EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards));
    private static bool Has(GameEngine eng, int id, string k) => EffectHooks.HasKeyword(O(eng, id), k, eng.State, eng.Cards);
    private static void Same(GameEngine eng) { FuzzTests.ValidateState(eng); Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "its log gives the same state"); }

    // ------------------------------------------------------------------ 611.2c: a rule on a group
    /// <summary>"Creatures your opponents control can't block this turn" (611.2c; Wizards on Cosmotronic Wave, 2018-10-05): one that arrives later can't block either, in every place, alone and beside another effect, as a word or in a list
    /// of words, and in files of older versions too. The caster's own creature can. At cleanup it is over. The ablation that fixes the set lets the late one block.</summary>
    [MtgTest]
    public static void Test_GroupRule_HoldsForCreaturesThatArriveLater()
    {
        foreach (string place in Places)
            foreach (string version in new[] { "0.52", "0.50" })
                foreach (string effects in new[] { Grant(Theirs, "cant_block"), E("draw", You, ",\"count\":1") + "," + Grant(Theirs, "cant_block"), E("grantKeyword", Theirs, ",\"keywords\":[\"haste\",\"cant_block\"]" + Eot) })
                    foreach (bool locked in new[] { false, true })
                    {
                        if (version == "0.50" && !DslLoader.LoadFromJson(File(Card(place, effects), version)).All.First().Supported) continue; // no older rule takes it there
                        var eng = Used(Db(Card(place, effects), version), place, new[] { (1, "own_two"), (0, "own_two") }, later: new[] { "own_big" });
                        int early = One(eng, "own_two", 1), mine = One(eng, "own_two", 0);
                        GroupRules.TestLocked = locked; try { DescribedBoard.Resolve(eng); } finally { GroupRules.TestLocked = false; }
                        int late = Put(eng, 0, "own_big", Zone.Battlefield); eng.TestFact(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(eng.State.NextContinuousId, late, "own_big", "setController", 0, 0, "self", "untilEndOfTurn", null, false, eng.Log.Count, Origin: "resolution", AffectedIds: ImmutableArray.Create(late), ControllerPlayer: 1, CreatedTurn: eng.State.TurnNumber)));
                        string what = $"{place} v{version} {effects}";
                        bool Bars(int id) => EffectHooks.HasKeyword(O(eng, id), "cant_block", eng.State, eng.Cards) || GroupRules.Holds(O(eng, id), "cant_block", eng.State, eng.Cards);
                        Assert.True(Bars(early) && !Bars(mine), what); Assert.Equal(!locked, Bars(late), what + ": the late one");
                        Assert.Equal(locked ? 1 : 0, eng.AbleBlockerCount(mine, 1), what);
                        if (locked) continue;
                        Assert.True(new PlayerSeat(eng, 0).View().Battlefield.First(p => p.ObjectId == late).Keywords.Contains("cant_block"), what + ": the screen says so");
                        if (effects.Contains("haste", StringComparison.Ordinal)) Assert.True(Has(eng, early, "haste") && !Has(eng, late, "haste"), what + ": haste is a word, given to who was there");
                        Same(eng);
                        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > 2 && e.State.ActivePlayer == 1); Assert.True(!GroupRules.On(O(eng, early), eng.State, eng.Cards).Any(), what + ": over at cleanup");
                    }
    }

    /// <summary>Falter, Goblin Locksmith's kind: who the rule covers is read at each declaration (Wizards on Seismic Stomp, 2016-06-08): a flier that loses flying can't block, one that gains it can. Cosmotronic Wave and Pyrophobia, the real cards.</summary>
    [MtgTest]
    public static void Test_GroupRule_RealCards()
    {
        string P(string id) => FuzzTests.ShapePool().First(d => d.Id.EndsWith("group-" + id, StringComparison.Ordinal)).Id;
        var eng = Used(Shapes(), "spell", new[] { (0, "own_two"), (1, "own_bird"), (1, "own_two") }, P("falter")); DescribedBoard.Resolve(eng);
        int atk = One(eng, "own_two", 0), bird = One(eng, "own_bird", 1), walker = One(eng, "own_two", 1); Assert.Equal(1, eng.AbleBlockerCount(atk, 1));
        void Word(int id, string node) => eng.TestFact(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(eng.State.NextContinuousId, id, "own_two", node, 0, 0, "self", "untilEndOfTurn", null, false, eng.Log.Count, Keyword: "flying", Origin: "resolution", AffectedIds: ImmutableArray.Create(id), CreatedTurn: eng.State.TurnNumber)));
        Word(bird, "removeKeyword"); Assert.Equal(0, eng.AbleBlockerCount(atk, 1)); Word(walker, "grantKeyword"); Assert.Equal(1, eng.AbleBlockerCount(atk, 1)); Same(eng);

        eng = Used(Shapes(), "spell", new[] { (0, "own_two"), (1, "own_big"), (1, "own_bird") }, P("cosmotronic-wave")); int big = One(eng, "own_big", 1); DescribedBoard.Resolve(eng);
        Assert.Equal(1, O(eng, big).Damage); Assert.True(!eng.State.Battlefield.Any(x => O(eng, x).DefinitionId == "own_bird"), "one damage kills it"); Assert.Equal(0, eng.AbleBlockerCount(One(eng, "own_two", 0), 1)); Same(eng);
        Assert.True(FuzzTests.ShapePool().First(d => d.Id == P("pyrophobia")).SpellEffects!.Value.Length == 2, "damage, then the rule");
    }

    /// <summary>508.1c, 509.1b: "can't attack" on a group takes the late creature from the attackers a player is offered; "can't be blocked" on your creatures covers one that comes later, and a word of an older file ("creaturesYouControl") is the same rule.</summary>
    [MtgTest]
    public static void Test_GroupRule_CantAttack_CantBeBlocked()
    {
        var eng = Used(Db(Card("spell", Grant(Mine, "cant_attack"))), "spell", new[] { (0, "own_two"), (0, "own_bird") }); DescribedBoard.Resolve(eng);
        foreach (int id in new[] { One(eng, "own_two", 0), One(eng, "own_bird", 0) }) Assert.True(GroupRules.Holds(O(eng, id), "cant_attack", eng.State, eng.Cards) && !Has(eng, id, "cant_attack"), "a rule, not its word");
        int turn = eng.State.TurnNumber; TestHelpers.PassUntil(eng, e => e.Pending is DeclareAttackersRequest || e.State.TurnNumber > turn);
        Assert.True(eng.Pending is not DeclareAttackersRequest d || d.LegalAttackers.IsEmpty, "nobody may attack");
        foreach (string version in new[] { "0.52", "0.30" })
            foreach (string place in version == "0.52" ? Places : new[] { "activated" })
            {
                if (!DslLoader.LoadFromJson(File(Card(place, Grant(Mine, "cant_be_blocked")), version)).All.First().Supported) { Assert.Equal("0.30", version); continue; }
                eng = Used(Db(Card(place, Grant(Mine, "cant_be_blocked")), version), place, new[] { (0, "own_two"), (1, "own_big") }, later: new[] { "own_bird" }); DescribedBoard.Resolve(eng);
                int late = Put(eng, 0, "own_bird", Zone.Battlefield); Assert.Equal(0, eng.AbleBlockerCount(late, 1)); Assert.Equal(0, eng.AbleBlockerCount(One(eng, "own_two", 0), 1)); Same(eng);
            }
    }

    /// <summary>I25: on a board of many identical tokens the rule is the same for each, one that stops fitting leaves its group, and the grouped readers agree with the plain ones.</summary>
    [MtgTest]
    public static void Test_GroupRule_ManyTokens()
    {
        int? few = TokenGroups.TestFewest; TokenGroups.TestFewest = 4;
        try
        {
            var eng = Used(Db(Card("spell", Grant("{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"notKeywords\":[\"flying\"]}", "cant_block"))), "spell", new[] { (0, "own_big") });
            for (int i = 0; i < 12; i++) eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, "own_two", 1, 1, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "setup", null));
            Assert.Equal(12, eng.AbleBlockerCount(One(eng, "own_big", 0), 1)); DescribedBoard.Resolve(eng); Assert.Equal(0, eng.AbleBlockerCount(One(eng, "own_big", 0), 1));
            int one = One(eng, "own_two", 1); eng.TestFact(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(eng.State.NextContinuousId, one, "own_two", "grantKeyword", 0, 0, "self", "untilEndOfTurn", null, false, eng.Log.Count, Keyword: "flying", Origin: "resolution", AffectedIds: ImmutableArray.Create(one), CreatedTurn: eng.State.TurnNumber)));
            Assert.Equal(1, eng.AbleBlockerCount(One(eng, "own_big", 0), 1)); var two = eng.State.Battlefield.Where(x => x != one && O(eng, x).IsToken).Take(2).ToArray(); Assert.Equal(eng.TestAnswersOf(two[0], Array.Empty<int>()), eng.TestAnswersOf(two[1], Array.Empty<int>())); Assert.True(eng.TestAnswersOf(one, Array.Empty<int>()).Contains("rules=\n", StringComparison.Ordinal) && eng.TestAnswersOf(two[0], Array.Empty<int>()).Contains("rules=cant_block", StringComparison.Ordinal), "the rule is one of the answers"); Same(eng);
        }
        finally { TokenGroups.TestFewest = few; }
    }

    // ------------------------------------------------------------------ groups
    /// <summary>611.2c, 608.2c: "Creatures you control with power 2 or less get +2/+2 and gain flying": both are about the same creatures, in every place, and one that arrives later gets neither. The ablation that asks for the group again
    /// gives no flying. The same group after something else in between isn't guessed at.</summary>
    [MtgTest]
    public static void Test_Group_OneSentence_OneSet()
    {
        foreach (string place in Places)
            foreach (bool again in new[] { false, true })
            {
                var eng = Used(Db(Card(place, Pump(Small, 2) + "," + Grant(Small, "flying"))), place, new[] { (0, "own_two"), (0, "own_big") }, later: new[] { "own_mourner" }); int two = One(eng, "own_two", 0), big = One(eng, "own_big", 0);
                GameEngine.TestGroupAskedAgain = again; try { DescribedBoard.Resolve(eng); } finally { GameEngine.TestGroupAskedAgain = false; }
                Assert.Equal((4, 4), Size(eng, two)); Assert.Equal((4, 4), Size(eng, big)); Assert.Equal(!again, Has(eng, two, "flying")); Assert.True(!Has(eng, big, "flying"), "never in the group");
                int late = Put(eng, 0, "own_mourner", Zone.Battlefield); Assert.Equal((1, 1), Size(eng, late)); Assert.True(!Has(eng, late, "flying"), "arrived after"); Same(eng);
                Assert.True(!DslLoader.LoadFromJson(File(Card(place, Pump(Small, 2) + "," + E("gainLife", You, ",\"amount\":1") + "," + Grant(Small, "flying")))).All.First().Supported, "the same group, apart");
            }
    }

    /// <summary>701.8a, 702.12b, 603.10a: "destroy all creatures" in each place: an indestructible one stays, and two that watch creatures die see each other and the third die at the same time (three deaths each).</summary>
    [MtgTest]
    public static void Test_Group_DestroyedAtOnce()
    {
        foreach (string place in Places)
            foreach (string node in new[] { "destroy", "destroyAll" })
            {
                var eng = Used(Db(Card(place, E(node, Creatures) + "," + E("draw", You, ",\"count\":1"))), place, new[] { (0, "own_mourner"), (1, "own_mourner"), (1, "own_two"), (0, "own_rock") });
                var life = eng.State.Players.Select(p => p.Life).ToArray(); DescribedBoard.Resolve(eng);
                Assert.Equal((life[0] + 3, life[1] + 3), (eng.State.Players[0].Life, eng.State.Players[1].Life), place + " " + node); Assert.True(OnBf(eng, One(eng, "own_rock", 0)), "indestructible"); Same(eng);
            }
    }

    /// <summary>608.2c: with nothing in the group the rest of the ability still happens, in each place; and `other` leaves the ability's own permanent out (a spell, which is no permanent, doesn't take the word).</summary>
    [MtgTest]
    public static void Test_Group_Empty_AndOther()
    {
        foreach (string place in Places)
        {
            var eng = Used(Db(Card(place, E("tap", Creatures) + "," + E("gainLife", You, ",\"amount\":2"))), place, Array.Empty<(int, string)>()); int life = eng.State.Players[0].Life; DescribedBoard.Resolve(eng); Assert.Equal(life + 2, eng.State.Players[0].Life); Same(eng);
            string other = E("tap", "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Artifact\"],\"other\":true}"); var d = DslLoader.LoadFromJson(File(Card(place, other))).All.First(); Assert.Equal(place != "spell", d.Supported, place);
            if (place == "spell") continue;
            eng = Used(Db(Card(place, other)), place, Array.Empty<(int, string)>()); DescribedBoard.Resolve(eng); Assert.True(!O(eng, One(eng, "own_card", 0)).Tapped, "not itself");
        }
        string aimed = E("addCounters", "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", ",\"kind\":\"p1p1\",\"count\":1") + "," + Pump("{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"other\":true}", 1);
        foreach (string place in Places) Assert.True(!DslLoader.LoadFromJson(File(Card(place, aimed, place == "spell" ? "targetCreature" : "none"))).All.First().Supported, "other than the target, or than the source?");
    }

    /// <summary>122.1: "put a hone counter on each Equipment you control" puts that kind, never +1/+1, alone and in a list, wherever and in whatever version the loader takes it; on top of what is there, and on nobody else's.</summary>
    [MtgTest]
    public static void Test_Group_NamedCounters_KeepTheirKind()
    {
        const string equipment = "{\"mode\":\"each\",\"of\":\"permanent\",\"subtypes\":[\"Equipment\"],\"controller\":\"you\"}";
        string blade = Body("own_blade", 1, 1).Replace("\"types\":[\"Creature\"],\"subtypes\":[\"Golem\"],\"power\":1,\"toughness\":1", "\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"]", StringComparison.Ordinal), draw = E("draw", You, ",\"count\":1"); var ran = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string kind in new[] { "hone", "charge", "p1p1" })
            foreach (string place in Places)
                foreach (string version in new[] { "0.50", "0.51", "0.52" })
                    for (int shape = 0; shape < 3; shape++)
                    {
                        string put = E("addCounters", equipment, $",\"kind\":\"{kind}\",\"count\":2"), card = Card(place, shape == 0 ? put : shape == 1 ? put + "," + draw : draw + "," + put), what = $"{kind} {place} v{version} {shape}";
                        if (!DslLoader.LoadFromJson(File(card, version)).All.First().Supported) continue;
                        var eng = Used(Db(card + "," + blade, version), place, new[] { (0, "own_blade"), (1, "own_blade"), (0, "own_two") });
                        int mine = One(eng, "own_blade", 0), theirs = One(eng, "own_blade", 1); eng.TestSetCounters(mine, 1, kind == "p1p1" ? null : kind); DescribedBoard.Resolve(eng);
                        Assert.Equal(3, NamedCounters.CountOf(O(eng, mine), kind), what); if (kind != "p1p1") Assert.Equal(0, O(eng, mine).PlusOneCounters, what + ": no +1/+1 counter");
                        Assert.Equal((0, 0), (NamedCounters.CountOf(O(eng, theirs), kind), NamedCounters.CountOf(O(eng, One(eng, "own_two", 0)), kind)), what + ": only yours, only Equipment"); Same(eng);
                        if (place == "triggered" && version != "0.50") ran.Add(kind + (shape == 0 ? " alone" : " in a list"));
                    }
        Assert.Equal(6, ran.Count, "each kind was tried alone and in a list: " + string.Join(", ", ran));
    }

    /// <summary>check-card on a made-up card for each effect, place and word of a description: the permanent that fits is hit, and one that fails by each word alone isn't.</summary>
    [MtgTest] public static void Test_Group_EachWordAlone_Spell() => EachWord("spell");
    [MtgTest] public static void Test_Group_EachWordAlone_Activated() => EachWord("activated");
    [MtgTest] public static void Test_Group_EachWordAlone_Triggered() => EachWord("triggered");
    private static readonly string[] Words = { "\"attacking\":true", "\"state\":[\"attacking\"]", "\"state\":[\"blocking\"]", "\"state\":[\"tapped\"]", "\"state\":[\"untapped\"]", "\"notColors\":[\"B\"]", "\"colors\":[\"W\"]", "\"token\":true", "\"token\":false", "\"anyKeywords\":[\"flying\"]", "\"notKeywords\":[\"flying\"]",
        "\"controller\":\"opponent\"", "\"controller\":\"you\"", "\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":3}]", "\"stats\":[{\"stat\":\"manaValue\",\"op\":\">=\",\"value\":3}]", "\"subtypes\":[\"Goblin\"]", "\"anySubtypes\":[\"Elf\",\"Soldier\"]", "\"supertypes\":[\"Legendary\"]", "\"notSupertypes\":[\"Legendary\"]", "\"notTypes\":[\"Artifact\"]" };
    private static readonly (string Node, string More)[] Says = { ("destroy", ""), ("destroyAll", ""), ("tap", ""), ("untap", ""), ("damage", ",\"amount\":1"), ("addCounters", ",\"kind\":\"p1p1\",\"count\":1"), ("pump", ",\"power\":1,\"toughness\":1" + Eot), ("grantKeyword", ",\"keyword\":\"trample\"" + Eot), ("grantKeyword", ",\"keyword\":\"cant_block\"" + Eot), ("grantKeyword", ",\"keywords\":[\"haste\",\"cant_be_blocked\"]" + Eot) };
    private static void EachWord(string place)
    {
        int tried = 0, k = Array.IndexOf(Places, place); var bad = new List<string>();
        for (int w = 0; w < Words.Length; w++)
            for (int i = 0; i < Says.Length; i++)
            {
                if ((w + i) % 3 != k && w % 5 != 0) continue; // every pair in one place, and a fifth of the words in all three
                if (Says[i].Node == "tap" && Words[w].Contains("tapped\"", StringComparison.Ordinal) && !Words[w].Contains("untapped", StringComparison.Ordinal) || Says[i].Node == "tap" && Words[w].Contains("attacking", StringComparison.Ordinal) || Says[i].Node == "untap" && (Words[w].Contains("untapped", StringComparison.Ordinal) || Words[w].Contains("blocking", StringComparison.Ordinal))) continue; // nothing would change
                string said = CheckCard.RunJson(File(Card(place, E(Says[i].Node, "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]," + Words[w] + "}", Says[i].More))));
                if (!said.Contains("\"pass\"", StringComparison.Ordinal)) bad.Add(Words[w] + " " + Says[i] + ": " + said); else if (said.Contains("not touched", StringComparison.Ordinal)) tried++;
            }
        Assert.True(bad.Count == 0, $"{bad.Count}: {string.Join("\n", bad.Take(4))}"); Assert.True(tried > 60, $"{tried} tried"); Console.WriteLine($"  {place}: {tried} tried");
    }

    /// <summary>I12: the loader and the manifest's own reader give the same verdict on thousands of made-up effects, alone and in lists, in v0.52 and the two versions before, where no described group loads alone that didn't.</summary>
    [MtgTest]
    public static void Test_Group_Grid_TheManifestSaysWhatTheLoaderTakes()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); var rng = new Random(133); var wrong = new List<string>(); int n = 0, taken = 0, gaps = 0;
        string[] words = Words.Concat(new[] { "\"other\":true", "\"state\":[\"attached\"]", "\"controller\":\"eachOpponent\"", "\"commander\":true", "\"attackedThisTurn\":true", "\"zone\":\"battlefield\"", "\"quantity\":{\"kind\":\"all\"}", "\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Creature\"],\"anyKeywords\":[\"flying\"]}]", "\"attacking\":1", "\"colour\":\"red\"" }).ToArray();
        string[] odd = { ",\"optional\":true", ",\"duration\":\"indefinite\"", ",\"amount\":{\"kind\":\"eventAmount\"}", ",\"amount\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\"}}", ",\"keyword\":\"protection\"", ",\"kind\":\"charge\"" };
        string Group() => "{\"of\":\"permanent\",\"mode\":\"" + (rng.Next(12) == 0 ? "target" : "each") + "\"" + (rng.Next(4) > 0 ? ",\"types\":[\"Creature\"]" : "") + string.Concat(Enumerable.Range(0, rng.Next(3)).Select(_ => words[rng.Next(words.Length)]).GroupBy(w => w[..w.IndexOf(':')]).Select(g => "," + g.First())) + "}";
        foreach (string version in new[] { "0.52", "0.51", "0.50" })
            for (int i = 0; i < 5000; i++)
            {
                string place = Places[rng.Next(3)], same = Group(); int count = rng.Next(5) < 2 ? 1 : 2 + rng.Next(2);
                string effects = string.Join(",", Enumerable.Range(0, count).Select(_ =>
                {
                    string more = rng.Next(14) == 0 ? odd[rng.Next(odd.Length)] : "";
                    switch (rng.Next(7)) { case 0: return E("proliferate", rng.Next(8) == 0 ? You : "", more); case 1: return E("scry", rng.Next(8) == 0 ? "{\"of\":\"player\",\"mode\":\"each\"}" : You, ",\"count\":2" + more); case 2: return E("draw", You, ",\"count\":1" + more); }
                    var (node, say) = Says[rng.Next(Says.Length)]; return E(node, rng.Next(3) > 0 ? same : Group(), more != "" && say.Contains(more[..more.IndexOf(':')], StringComparison.Ordinal) ? say : say + more);
                }));
                string card = Card(place, effects, rng.Next(20) == 0 ? "targetCreature" : same.Contains("\"target\"", StringComparison.Ordinal) ? "targetPermanent" : "none");
                CardDefinition? d = null; try { d = DslLoader.LoadFromJson(File(card, version)).All.First(); } catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException) { }
                bool loads = d?.Supported == true, said = oracle.Check(card, version).Supported; n++; if (loads) taken++;
                if (!loads && said && oracle.Check(card, "0.50").Supported) { gaps++; continue; } // what the manifest has said since before v0.51 and the loader refuses (O-90, O-93)
                if (loads != said) wrong.Add($"v{version} loader {loads} ({d?.UnsupportedReason}), oracle {said} ({string.Join(",", oracle.Check(card, version).Causes)}): {card}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n}: {string.Join("\n", wrong.Take(5))}"); Assert.True(taken > 2000, $"{taken} loaded"); Console.WriteLine($"  {n} cards, {taken} loaded, {gaps} of an older gap");
    }

    /// <summary>I15: a mode that only returns a creature you control to your hand (Alley Evasion) is refused with a reason; before 0.3.97 it stopped its whole file.</summary>
    [MtgTest]
    public static void Test_Group_AModeThatReturnsYourCreature_IsRefused_NotThrown()
    {
        const string Yours = "{\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";
        string card = "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{W}\",\"types\":[\"Instant\"],\"spell\":{\"modes\":{\"least\":1,\"most\":1,\"list\":[{\"targets\":\"targetCreatureYouControl\",\"effects\":[" + E("pump", Yours, ",\"power\":1,\"toughness\":2" + Eot) + "]},{\"targets\":\"targetCreatureYouControl\",\"effects\":[" + E("moveZone", Yours, ",\"destination\":\"hand\"") + "]}]}}}";
        foreach (string version in new[] { "0.52", "0.50" }) { var c = DslLoader.LoadFromJson(File(card, version)).All.First(); Assert.True(!c.Supported && c.UnsupportedReason!.Contains("mode 2", StringComparison.Ordinal), c.UnsupportedReason ?? "loads"); }
    }

    // ------------------------------------------------------------------ proliferate, scry
    /// <summary>701.34a: proliferate alone in a spell and a trigger, and in a list with a draw: any number of the permanents and players with counters, the opponent's poison included; nothing chosen is fine. 701.22a-b: "Scry 2" in an activated ability
    /// shows two cards.</summary>
    [MtgTest]
    public static void Test_Proliferate_And_Scry_InEveryPlace()
    {
        foreach (string place in Places)
            foreach (string effects in new[] { E("proliferate", ""), E("proliferate", "") + "," + E("draw", You, ",\"count\":1") })
            {
                var eng = Used(Db(Card(place, effects)), place, new[] { (0, "own_two"), (1, "own_big") }, before: e => { e.TestSetCounters(One(e, "own_two", 0), 1); e.TestSetCounters(One(e, "own_big", 1), 2); e.TestSetPoison((1, 1)); });
                for (int i = 0; i < 9 && eng.Pending is PriorityActionRequest p && !eng.State.Stack.IsEmpty; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
                Assert.True(eng.Pending is ProliferateRequest { Permanents.Length: 2, Players.Length: 1, PlayerIndex: 0 }, $"{place}: {eng.Pending?.GetType().Name}");
                int hand = eng.State.Players[0].Hand.Length; Ok(eng.SubmitDecision(new ProliferateResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(One(eng, "own_two", 0)), ImmutableArray.Create(1)))); DescribedBoard.Resolve(eng);
                Assert.Equal((2, 2, 2), (O(eng, One(eng, "own_two", 0)).PlusOneCounters, O(eng, One(eng, "own_big", 1)).PlusOneCounters, eng.State.Players[1].PoisonCounters)); Assert.Equal(hand + (effects.Contains("draw", StringComparison.Ordinal) ? 1 : 0), eng.State.Players[0].Hand.Length); Same(eng);
            }
        var ball = Used(Db(Card("activated", E("scry", You, ",\"count\":2"))), "activated", Array.Empty<(int, string)>());
        for (int i = 0; i < 9 && ball.Pending is PriorityActionRequest p && !ball.State.Stack.IsEmpty; i++) Ok(ball.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
        Assert.True(ball.Pending is ScryRequest { PlayerIndex: 0 }, $"{ball.Pending?.GetType().Name}"); DescribedBoard.Resolve(ball); Assert.Equal(1, ball.Log.OfType<LibraryScriedEvent>().Count()); Same(ball);
    }

    /// <summary>D131, D128: the stack preview takes a group with no case of its own: what it says is what then happens, and the real game isn't touched.</summary>
    [MtgTest]
    public static void Test_Group_ThePreviewSaysWhatHappens()
    {
        var eng = Used(Db(Card("activated", E("addCounters", Mine, ",\"kind\":\"p1p1\",\"count\":1") + "," + E("destroy", Theirs))), "activated", new[] { (0, "own_two"), (0, "own_big"), (1, "own_two"), (1, "own_rock") });
        var p = new PlayerSeat(eng, 0).PreviewStack(1); Assert.True(p.Legal && p.Complete && p.Resolved == 1, string.Join(" ", p.Reasons)); Assert.Equal((2, 1), (p.Counters.Sum(c => c.Count), p.Lost.Sum(c => c.Count)));
        DescribedBoard.Resolve(eng); Assert.Equal(3, eng.State.Battlefield.Count(x => O(eng, x).DefinitionId is "own_two" or "own_big" or "own_rock")); Same(eng);
    }

    /// <summary>Every shape card passes check-card, whose stage looks at who was hit and who wasn't.</summary>
    [MtgTest]
    public static void Test_Group_RealCards_CheckCard()
    {
        var files = System.IO.Directory.GetFiles(System.IO.Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "group-*.json"); Assert.Equal(18, files.Length);
        foreach (var f in files) { string said = CheckCard.RunJson(System.IO.File.ReadAllText(f)); Assert.True(said.Contains("\"pass\"", StringComparison.Ordinal) && !said.Contains("not tried", StringComparison.Ordinal), f + said); }
    }
}
