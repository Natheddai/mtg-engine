using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>D127 (v0.50, ruling ENGINE-2027-01-01-one-effect-any-permanent): one effect on a described permanent, or on the ability's own, in a spell, a triggered and an activated ability.</summary>
public static class DescribedTargetTests
{
    private const string Creature = "\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]", Permanent = "\"of\":\"permanent\",\"mode\":\"target\"", Self = "{\"self\":true}", Eot = ",\"duration\":\"untilEndOfTurn\"";
    private static readonly string[] Places = { "spell", "activated", "triggered" };
    /// <summary>What each effect says beside its target.</summary>
    private static readonly Dictionary<string, string> Says = new(StringComparer.Ordinal)
    {
        ["addCounters"] = ",\"kind\":\"p1p1\",\"count\":2", ["damage"] = ",\"amount\":1", ["destroy"] = "", ["grantKeyword"] = ",\"keywords\":[\"vigilance\",\"lifelink\"]" + Eot, ["moveZone"] = ",\"destination\":\"exile\"",
        ["pump"] = ",\"power\":1,\"toughness\":1" + Eot, ["tap"] = "", ["untap"] = "",
    };
    private static string Effect(string node, string target, string? says = null) => "{\"node\":\"" + node + "\"" + (says ?? Says[node]) + ",\"target\":" + target + "}";
    /// <summary>A card "own_card" with that one effect; an activated ability costs {1}, a trigger is "when this enters".</summary>
    private static string Card(string place, string effect, string targets = "targetPermanent", string more = "", string type = "Artifact") => "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{1}\"," + (place == "spell"
        ? "\"types\":[\"Instant\"],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]}}"
        : "\"types\":[\"" + type + "\"]" + (type == "Creature" ? ",\"power\":2,\"toughness\":5,\"subtypes\":[\"Golem\"]" : "") + ",\"abilities\":[{\"kind\":\"" + place + "\"," + (place == "activated" ? "\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]" : "\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}") + more + ",\"effects\":[" + effect + "]}]}");
    private static string File(string card, string version = "0.50") => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
    private static CardDatabase Load(string card)
    {
        var d = DslLoader.LoadFromJson(File(card)); var bad = d.All.FirstOrDefault(c => !c.Supported);
        Assert.True(bad == null, $"{bad?.UnsupportedReason}: {card}");
        return new CardDatabase(TestHelpers.Cards().All.Concat(d.All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
    }
    private static JsonElement Json(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }
    private static AbilityEffect EffectOf(CardDefinition d) => CheckDescribed.Uses(d).Single().Effect;

    private sealed record Game(GameEngine Eng, CardDatabase Db, int Me, int[] Ids, string[] Words, ImmutableArray<TargetOption>? Options);
    /// <summary>A board for the card with one permanent that fits and one miss for each word; the spell or ability is begun, and what it offers returned.</summary>
    private static Game Begin(string card, string place, Func<DescribedBoard.Look, bool>? accept = null, Action<GameEngine, int[]>? first = null, string? target = null)
    {
        var db = Load(card); var def = db.Get("own_card"); target ??= CheckDescribed.Uses(def).Single().Target;
        var looks = new List<DescribedBoard.Look>(); var words = new List<string>();
        if (target is { } t) { var (fit, misses) = DescribedBoard.Find(Json(t), accept); looks.Add(fit); looks.AddRange(misses.Select(m => m.Look)); words.AddRange(misses.Select(m => m.Word)); }
        var with = DescribedBoard.With(db, looks);
        var (eng, me, ids) = DescribedBoard.Set(with, looks, "own_card", place == "activated" ? Zone.Battlefield : place == "triggered" ? Zone.Library : Zone.Hand);
        first?.Invoke(eng, ids.Append(me).ToArray());
        var options = DescribedBoard.Start(eng, place, me, 0, out string? refused); Assert.True(refused == null, place + ": " + refused);
        if (place == "triggered") me = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "own_card");
        return new Game(eng, with, me, ids, words.ToArray(), options);
    }
    private static void Offers(Game g, string what)
    {
        var got = g.Options?.Select(o => o.Id).ToHashSet() ?? g.Eng.State.Stack.Last().Targets.Select(t => t.Id).ToHashSet();
        Assert.True(got.Contains(g.Ids[0]), what + ": the one that fits is not offered");
        for (int i = 1; i < g.Ids.Length; i++) Assert.False(got.Contains(g.Ids[i]), $"{what}: offered, though it fails by '{g.Words[i - 1]}'");
    }
    private static void Done(GameEngine eng) { FuzzTests.ValidateState(eng); Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replays from its log"); }

    // ------------------------------------------------------------------ every effect in every place
    /// <summary>115.1, 601.2c, 602.2b, 603.3d, 608.2b: for each of the 24 pairs "[effect] target tapped (untapped) creature with power 3 or less that isn't black": only the one that fits is offered; chosen, the effect
    /// happens to it and to nothing else; and when it stops fitting before it resolves (it untaps or taps, or grows) nothing happens to it.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_EveryEffectInEveryPlace_OnlyWhatFits_ReadAgainAsItResolves()
    {
        int n = 0;
        foreach (string node in Says.Keys)
            foreach (string place in Places)
            {
                bool untapped = node == "tap"; string what = place + " " + node;
                string target = "{" + Creature + ",\"state\":[\"" + (untapped ? "untapped" : "tapped") + "\"],\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":3}],\"notColors\":[\"B\"]}", card = Card(place, Effect(node, target), "targetCreature");
                foreach (string stop in new[] { "", "state", "stats" })
                {
                    var g = Begin(card, place); Offers(g, what); Assert.Equal("notColors,state,stats", string.Join(",", g.Words.OrderBy(w => w, StringComparer.Ordinal)));
                    if (g.Options != null) DescribedBoard.Choose(g.Eng, g.Ids[0]);
                    DescribedBoard.Pay(g.Eng); Assert.Equal(1, g.Eng.State.Stack.Length);
                    if (stop == "state") g.Eng.TestFact(new ObjectTappedEvent(0, g.Ids[0], untapped)); else if (stop == "stats") g.Eng.TestSetCounters(g.Ids[0], 3);
                    var was = g.Eng.State; var e = EffectOf(g.Db.Get("own_card"));
                    DescribedBoard.Resolve(g.Eng);
                    string? did = DescribedBoard.Did(was, g.Eng, g.Db, e, g.Ids[0]);
                    Assert.True(did != null == (stop == ""), $"{what}{(stop == "" ? "" : ", its target no longer fits by " + stop)}: {did ?? "nothing happened"}");
                    Assert.Equal(stop == "" ? SpellOutcome.AbilityEffects : SpellOutcome.Fizzle, g.Eng.Log.OfType<SpellResolvedEvent>().Last().Outcome);
                    for (int i = 1; i < g.Ids.Length; i++) Assert.True(DescribedBoard.Did(was, g.Eng, g.Db, e, g.Ids[i]) is null, what + ": another permanent too");
                    Done(g.Eng); n++;
                }
            }
        Assert.Equal(72, n);
    }

    /// <summary>The ability's own permanent, for every pair of the table: the effect happens to it, untargeted; and if it left before the ability resolves, nothing happens (400.7, 608.2h).</summary>
    [MtgTest]
    public static void Test_DescribedTarget_ItsOwnPermanent_EveryPair_AndNothingIfItLeft()
    {
        int n = 0;
        foreach (var row in DescribedTargets.Table)
            foreach (string place in row.Own)
                foreach (bool leaves in new[] { false, true })
                {
                    string card = Card(place, Effect(row.Node, Self), type: "Creature"), what = place + " " + row.Node + " itself";
                    if (DslLoader.LoadFromJson(File(card)).All.First() is var d && !CheckDescribed.Uses(d).Any()) { Assert.True(d.Supported, what); Assert.True(DslLoader.LoadFromJson(File(card, "0.49")).All.First().Supported, what + ": an older shape"); continue; }
                    var g = Begin(card, place, first: (eng, ids) => { if (row.Node == "untap" && place == "activated") eng.TestFact(new ObjectTappedEvent(0, ids[^1], true)); });
                    DescribedBoard.Pay(g.Eng); Assert.Equal(1, g.Eng.State.Stack.Length); Assert.True(g.Eng.State.Stack[0].Targets.IsEmpty, what + ": no target");
                    if (row.Node == "untap" && place == "triggered") g.Eng.TestFact(new ObjectTappedEvent(0, g.Me, true));
                    var was = g.Eng.State; int hand = was.Players[0].Hand.Length;
                    if (leaves) g.Eng.TestMoveObject(g.Me, Zone.Hand);
                    DescribedBoard.Resolve(g.Eng);
                    if (leaves) Assert.True(g.Eng.State.Players[0].Hand.Length == hand + 1 && g.Eng.State.Battlefield.Length == was.Battlefield.Length - 1, what + ": it had left, and something happened");
                    else Assert.True(DescribedBoard.Did(was, g.Eng, g.Db, EffectOf(g.Db.Get("own_card")), g.Me) != null, what + ": nothing happened");
                    Done(g.Eng); n++;
                }
        Assert.True(n >= 20, "pairs played: " + n);
    }

    // ------------------------------------------------------------------ every word of a description
    private static readonly (string Word, string Target)[] Descriptions =
    {
        ("types", "{" + Permanent + ",\"types\":[\"Artifact\",\"Creature\"]}"), ("anyTypes", "{" + Permanent + ",\"anyTypes\":[\"Artifact\",\"Enchantment\"]}"), ("notTypes", "{" + Permanent + ",\"notTypes\":[\"Land\"]}"),
        ("subtypes", "{" + Permanent + ",\"subtypes\":[\"Goblin\"]}"), ("anySubtypes", "{" + Permanent + ",\"anySubtypes\":[\"Elf\",\"Soldier\"]}"), ("notSubtypes", "{" + Creature + ",\"notSubtypes\":[\"Dwarf\"]}"),
        ("supertypes", "{" + Creature + ",\"supertypes\":[\"Legendary\"]}"), ("notSupertypes", "{" + Permanent + ",\"types\":[\"Land\"],\"notSupertypes\":[\"Basic\"]}"),
        ("colors", "{" + Creature + ",\"colors\":[\"G\"]}"), ("notColors", "{" + Creature + ",\"notColors\":[\"B\"]}"), ("anyKeywords", "{" + Creature + ",\"anyKeywords\":[\"flying\",\"defender\"]}"), ("notKeywords", "{" + Creature + ",\"notKeywords\":[\"flying\"]}"),
        ("state", "{" + Creature + ",\"state\":[\"attacking\"]}"), ("state", "{" + Creature + ",\"state\":[\"blocking\"]}"), ("state", "{" + Permanent + ",\"state\":[\"tapped\"]}"), ("state", "{" + Permanent + ",\"state\":[\"untapped\"]}"),
        ("stats", "{" + Creature + ",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":4}]}"), ("stats", "{" + Creature + ",\"stats\":[{\"stat\":\"toughness\",\"op\":\"<=\",\"value\":2}]}"), ("stats", "{" + Permanent + ",\"stats\":[{\"stat\":\"manaValue\",\"op\":\"=\",\"value\":3}]}"),
        ("controller", "{" + Creature + ",\"controller\":\"you\"}"), ("controller", "{" + Permanent + ",\"controller\":\"opponent\"}"), ("token", "{" + Creature + ",\"token\":true}"), ("token", "{" + Creature + ",\"token\":false}"),
        ("anyOf", "{" + Creature + ",\"anyOf\":[{\"state\":[\"attacking\"]},{\"state\":[\"blocking\"]}]}"), ("anyOf", "{" + Permanent + ",\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Enchantment\"]},{\"types\":[\"Creature\"],\"anyKeywords\":[\"flying\"]}]}"),
        // two and more together
        ("state", "{" + Creature + ",\"state\":[\"attacking\"],\"anyKeywords\":[\"flying\"]}"), ("token", "{" + Creature + ",\"token\":false,\"notColors\":[\"B\",\"R\"],\"controller\":\"opponent\"}"),
    };
    private static void EachWord(string place)
    {
        foreach (var (word, target) in Descriptions)
        {
            var g = Begin(Card(place, Effect("destroy", target)), place, target: target); string what = place + " " + target;
            Assert.True(g.Words.Contains(word), $"setup: nothing fails {target} by '{word}' alone");
            Offers(g, what);
            if (g.Options != null) DescribedBoard.Choose(g.Eng, g.Ids[0]);
            DescribedBoard.Pay(g.Eng); DescribedBoard.Resolve(g.Eng);
            Assert.True(!g.Eng.State.Battlefield.Contains(g.Ids[0]) && g.Ids.Skip(1).All(g.Eng.State.Battlefield.Contains), what + ": destroyed it alone");
            Done(g.Eng);
        }
    }
    /// <summary>115.1, 109.1, 105.2, 110.5, 506.4, 613: each word a target may be described by, with one permanent that fails by that word alone: never offered; and words together.</summary>
    [MtgTest] public static void Test_DescribedTarget_EachWordAlone_Spell() => EachWord("spell");
    [MtgTest] public static void Test_DescribedTarget_EachWordAlone_Activated() => EachWord("activated");
    [MtgTest] public static void Test_DescribedTarget_EachWordAlone_Triggered() => EachWord("triggered");

    /// <summary>Ablation: with the description left out, each of the three tests above fails, naming the word.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_Ablation_TheDescriptionIgnored_IsCaught()
    {
        foreach (string place in Places)
        {
            string? caught = null; GameEngine.TestIgnoreEquipQuality = true;
            try { EachWord(place); } catch (Exception e) { caught = e.Message; } finally { GameEngine.TestIgnoreEquipQuality = false; }
            Assert.True(caught?.Contains("though it fails by 'types'", StringComparison.Ordinal) == true, place + ": " + (caught ?? "not caught")); Console.WriteLine("  ablation: " + caught);
        }
    }

    /// <summary>The words the board above can't show: "another" (the source), a commander (903.3), "enchanted or equipped" (attachedBy), "attacked this turn" (508.1).</summary>
    [MtgTest]
    public static void Test_DescribedTarget_Another_Commander_Equipped_AttackedThisTurn()
    {
        foreach (string place in new[] { "activated", "triggered" })
        {
            var g = Begin(Card(place, Effect("destroy", "{" + Creature + ",\"other\":true}"), type: "Creature"), place, target: "{" + Creature + ",\"other\":true}");
            Assert.True(g.Options!.Value.Any(o => o.Id == g.Ids[0]) && !g.Options.Value.Any(o => o.Id == g.Me), place + ": another, never itself");
        }
        const string Gear = "{\"id\":\"dt_gear\",\"oracleId\":\"dt_gear\",\"name\":\"Gear\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]}";
        foreach (string place in Places)
            foreach (string word in new[] { "\"attachedBy\":{\"anySubtypes\":[\"Aura\",\"Equipment\"]}", "\"attackedThisTurn\":true", "\"commander\":true" })
            {
                var db = new CardDatabase(Load(Card(place, Effect("destroy", "{" + Creature + "," + word + "}"))).All.Concat(DslLoader.LoadFromJson(File(Gear)).All).Concat(DslLoader.LoadFromJson(File(new DescribedBoard.Look().Json("dt_a") + "," + new DescribedBoard.Look(Super: "Legendary").Json("dt_b"))).All).Prepend(CheckModes.FuzzPlateau)
                    .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(x => x.Last()));
                var perms = new List<(int, string)> { (0, "dt_a"), (0, "dt_gear") }; if (place == "activated") perms.Add((0, "own_card"));
                bool commander = word.Contains("commander", StringComparison.Ordinal);
                if (!commander) perms.Add((0, "dt_b"));
                var eng = WardTests.BoardOn(db, 31, new[] { 2, 2 }, perms.ToArray(), place == "activated" ? Array.Empty<string>() : new[] { "own_card" }, commander ? new List<List<string>> { new() { "dt_b" }, new() } : null);
                if (commander) eng.TestMoveObject(eng.State.Objects.Values.First(o => o.DefinitionId == "dt_b" && o.Zone == Zone.Command).Id, Zone.Battlefield);
                int a = WardTests.One(eng, "dt_a", 0), b = WardTests.One(eng, "dt_b", 0);
                if (word.Contains("attachedBy", StringComparison.Ordinal)) eng.TestFact(new AttachedEvent(0, WardTests.One(eng, "dt_gear", 0), null, new Target(TargetType.Permanent, b), "test", null));
                if (word.Contains("attacked", StringComparison.Ordinal))
                {
                    ActivatedAbilityTests.NextMain(eng, 0); var dar = TestHelpers.PassToDeclare(eng, 0);
                    WardTests.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(b, 1)))));
                    TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.Main2 && e.Pending is PriorityActionRequest); // no longer attacking
                }
                eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 5)); WardTests.PassTo(eng, 0);
                int me = place == "activated" ? WardTests.One(eng, "own_card", 0) : place == "spell" ? WardTests.Put(eng, 0, "own_card", Zone.Hand) : eng.State.Objects.Values.First(o => o.OwnerIndex == 0 && o.DefinitionId == "own_card" && o.Zone is Zone.Library or Zone.Hand).Id;
                var options = DescribedBoard.Start(eng, place, me, 0, out string? refused); Assert.True(refused == null, refused ?? "");
                var got = options?.Select(o => o.Id).ToList() ?? eng.State.Stack.Last().Targets.Select(t => t.Id).ToList();
                Assert.True(got.Contains(b) && !got.Contains(a), $"{place} {word}: {string.Join(",", got)}, the one that fits is {b}, the other {a}");
            }
    }

    // ------------------------------------------------------------------ Magic scenarios
    /// <summary>105.2c: a colourless creature is nonblack; 702.11b: a hexproof one that fits still can't be an opponent's target; 603.3d: with nothing that fits, the trigger leaves the stack.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_ColourlessIsNonblack_Hexproof_NothingFits()
    {
        string nonblack = Card("triggered", Effect("destroy", "{" + Creature + ",\"notColors\":[\"B\"]}", ""));
        (GameEngine Eng, int[] Ids, string Said) Enters(params DescribedBoard.Look[] looks)
        {
            var with = DescribedBoard.With(Load(nonblack), looks); var bare = looks.ToList();
            var (eng, me, ids) = DescribedBoard.Set(with, bare, "own_card", Zone.Library);
            foreach (var x in eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "dt_mob").ToList()) eng.TestMoveObject(x, Zone.Exile);
            WardTests.PassTo(eng, 0); int from = eng.Log.Count; var o = DescribedBoard.Start(eng, "triggered", me, 0, out _);
            return (eng, ids, o is { } many ? string.Join(",", many.Select(t => Array.IndexOf(ids, t.Id)).OrderBy(t => t)) : eng.State.Stack.IsEmpty ? eng.Log.Skip(from).OfType<TriggerDroppedEvent>().Single().Reason[..15] : "only " + Array.IndexOf(ids, eng.State.Stack[0].Targets[0].Id));
        }
        Assert.Equal("only 1", Enters(new(Colors: "B"), new(Colors: "")).Said);
        Assert.Equal("1,2", Enters(new(Colors: "B R"), new(Colors: ""), new(Colors: "G"), new(Colors: "", Keywords: "hexproof")).Said);
        Assert.Equal("no legal target", Enters(new(Colors: "B"), new(Colors: "W", Keywords: "hexproof")).Said);
    }

    /// <summary>613.1f, 608.2b: the description reads the permanent as it is now: a creature that gained flying this turn can be the target of "destroy target creature with flying", and one that loses it before the spell resolves is not destroyed.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_FlyingGainedAndLost_Layers()
    {
        string card = Card("spell", Effect("destroy", "{" + Creature + ",\"anyKeywords\":[\"flying\"]}"));
        var with = DescribedBoard.With(Load(card), new DescribedBoard.Look[] { new(), new() });
        foreach (bool loses in new[] { false, true })
        {
            var (eng, me, ids) = DescribedBoard.Set(with, new DescribedBoard.Look[] { new(), new() }, "own_card", Zone.Hand);
            void Fly(string op) { eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, ids[0], eng.State.Objects[ids[0]].DefinitionId, op, 0, 0, "", "indefinite", null, false, seq, Keyword: "flying", Origin: "resolution", AffectedIds: ImmutableArray.Create(ids[0]), CreatedTurn: eng.State.TurnNumber)); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 1)); }
            Fly("grantKeyword");
            var o = DescribedBoard.Start(eng, "spell", me, 0, out string? no); Assert.True(no == null, no ?? ""); Assert.Equal(ids[0], o!.Value.Single().Id);
            DescribedBoard.Choose(eng, ids[0]); DescribedBoard.Pay(eng); if (loses) Fly("removeKeyword");
            DescribedBoard.Resolve(eng); Assert.Equal(loses, eng.State.Battlefield.Contains(ids[0])); FuzzTests.ValidateState(eng);
        }
    }

    /// <summary>506.4: "target attacking creature" that is removed from combat before the ability resolves isn't one any more; 603.5: a declined "you may" does nothing; 610.3: "until this leaves the battlefield" brings the card back,
    /// and brings nothing back when the exile was declined (Suspension Field) or when this had already left (610.3b).</summary>
    [MtgTest]
    public static void Test_DescribedTarget_LeftCombat_YouMay_UntilItLeaves()
    {
        var g = Begin(Card("activated", Effect("pump", "{" + Creature + ",\"state\":[\"attacking\"]}")), "activated"); if (g.Options != null) DescribedBoard.Choose(g.Eng, g.Ids[0]);
        DescribedBoard.Pay(g.Eng); g.Eng.TestFact(new RemovedFromCombatEvent(0, g.Ids[0], "test")); DescribedBoard.Resolve(g.Eng);
        Assert.Equal(SpellOutcome.Fizzle, g.Eng.Log.OfType<SpellResolvedEvent>().Last().Outcome); Done(g.Eng);
        string until = Effect("moveZone", "{" + Creature + ",\"stats\":[{\"stat\":\"toughness\",\"op\":\">=\",\"value\":3}]}", ",\"destination\":\"exile\",\"until\":\"sourceLeaves\",\"optional\":true");
        foreach (string how in new[] { "yes", "no", "left" })
        {
            g = Begin(Card("triggered", until), "triggered"); if (g.Options != null) DescribedBoard.Choose(g.Eng, g.Ids[0]);
            if (how == "left") g.Eng.TestMoveObject(g.Me, Zone.Graveyard);
            DescribedBoard.Resolve(g.Eng, yes: how != "no"); Assert.Equal(how == "yes", !g.Eng.State.Battlefield.Contains(g.Ids[0]));
            if (how != "left") g.Eng.TestMoveObject(g.Me, Zone.Graveyard); DescribedBoard.Resolve(g.Eng);
            Assert.Equal(1, g.Eng.State.Battlefield.Count(x => g.Eng.State.Objects[x].DefinitionId == "dt_0")); Assert.Equal(how == "yes", g.Eng.State.Battlefield.All(x => x != g.Ids[0])); Done(g.Eng);
        }
    }

    /// <summary>107.3, 608.2h: a counted amount, one read from the target, and X.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_CountedAmounts_AndX()
    {
        string tapped = "{" + Creature + ",\"state\":[\"untapped\"],\"stats\":[{\"stat\":\"toughness\",\"op\":\">=\",\"value\":9}]}";
        foreach (string place in Places)
            foreach (var (amount, want) in new[] { ("{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Land\"]}}", 2), ("{\"kind\":\"statOf\",\"of\":\"target\",\"stat\":\"power\"}", 2) })
            {
                var g = Begin(Card(place, Effect("damage", tapped, ",\"amount\":" + amount)), place); if (g.Options != null) DescribedBoard.Choose(g.Eng, g.Ids[0]);
                DescribedBoard.Pay(g.Eng); DescribedBoard.Resolve(g.Eng); Assert.Equal(want, g.Eng.State.Objects[g.Ids[0]].Damage); Done(g.Eng);
            }
        var x = Begin(Card("spell", Effect("damage", tapped, ",\"amount\":{\"kind\":\"x\"}")).Replace("\"manaCost\":\"{1}\"", "\"manaCost\":\"{X}{1}\""), "spell"); if (x.Options != null) DescribedBoard.Choose(x.Eng, x.Ids[0]);
        DescribedBoard.Pay(x.Eng); DescribedBoard.Resolve(x.Eng); Assert.Equal(2, x.Eng.State.Objects[x.Ids[0]].Damage); Done(x.Eng);
    }

    // ------------------------------------------------------------------ real cards
    private static readonly (string File, string Pairs, string Text)[] RealCards =
    {
        ("chronomaton", "activated addCounters self", "put a +1/+1 counter on Chronomaton"), ("herald-of-the-sun", "activated addCounters target", "put a +1/+1 counter on another target creature with flying"),
        ("viridian-scout", "activated damage target", "Viridian Scout deals two damage to target creature with flying"), ("cathar-commando", "activated destroy target", "destroy target artifact or enchantment"),
        ("stonehorn-chanter", "activated grantKeyword self", "Stonehorn Chanter gains vigilance and lifelink until end of turn"), ("air-marshal", "activated grantKeyword target", "target Soldier gains flying until end of turn"),
        ("aether-spellbomb", "activated moveZone target", "return target creature to its owner's hand"), ("beacon-hawk", "activated pump self;triggered untap target", "untap target creature"), ("infantry-veteran", "activated pump target", "target attacking creature gets +1/+1 until end of turn"),
        ("icy-manipulator", "activated tap target", "tap target artifact, creature, or land"), ("horseshoe-crab", "activated untap self", "untap Horseshoe Crab"), ("arbor-elf", "activated untap target", "untap target Forest"), ("dogged-hunter", "activated destroy target", "destroy target creature token"),
        ("sandblast", "spell damage target", "Sandblast deals five damage to target attacking or blocking creature"), ("broken-wings", "spell destroy target", "destroy target artifact, enchantment, or creature with flying"), ("assassinate", "spell destroy target", "destroy target tapped creature"),
        ("revoke-existence", "spell moveZone target", "exile target artifact or enchantment"), ("righteousness", "spell pump target", "target blocking creature gets +7/+7 until end of turn"), ("burst-of-energy", "spell untap target", "untap target permanent"),
        ("elite-javelineer", "triggered damage target", "Elite Javelineer deals one damage to target attacking creature"), ("acidic-slime", "triggered destroy target", "destroy target artifact, enchantment, or land"), ("favored-of-iroas", "triggered grantKeyword self", "Favored of Iroas gains double strike until end of turn"),
        ("pegasus-courser", "triggered grantKeyword target", "another target attacking creature gains flying until end of turn"), ("man-o-war", "triggered moveZone target", "return target creature to its owner's hand"), ("glass-casket", "triggered moveZone target", "exile target creature an opponent controls with mana value 3 or less until Glass Casket leaves the battlefield"),
        ("nivix-barrier", "triggered pump target", "target attacking creature gets -4/-0 until end of turn"), ("fleshmad-steed", "triggered tap self", "tap Fleshmad Steed"), ("midnight-guard", "triggered untap self", "untap Midnight Guard"), ("hyrax-tower-scout", "triggered untap target", "untap target creature"),
    };
    private static string Shape(string file) => System.IO.File.ReadAllText(Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes", "described-" + file + ".json"));
    /// <summary>A whole real card for each pair of effect and place that has one: loads at v0.50 and not at v0.49, says what it does, and check-card plays it on a permanent that fits beside those that don't.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_RealCards_AWholeCardForEachPair()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); var pairs = new HashSet<string>();
        foreach (var (file, pair, text) in RealCards)
        {
            string json = Shape(file), card = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(); var d = DslLoader.LoadFromJson(json).All.First();
            Assert.True(d.Supported && oracle.Check(card, "0.50").Supported, file + ": " + d.UnsupportedReason); Assert.True(!oracle.Check(card, "0.49").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.50\"", "\"0.49\"")).All.First().Supported, file + " at 0.49");
            string said = CheckCard.RunJson(json); Assert.True(said.Contains("\"pass\"", StringComparison.Ordinal) && (said.Contains("a permanent that fits", StringComparison.Ordinal) || said.Contains("its own permanent", StringComparison.Ordinal)), file + ": " + said);
            var uses = CheckDescribed.Uses(d).Select(u => Describe.EffectText(u.Effect, d.Name, null, u.Target)).ToList(); Assert.True(uses.Any(t => t == text), $"{file}: {string.Join(" | ", uses)}, not {text}");
            foreach (string p in pair.Split(';')) pairs.Add(p);
        }
        foreach (var r in DescribedTargets.Table) foreach (string k in r.Targets) Assert.True(pairs.Contains($"{k} {r.Node} target") || $"{k} {r.Node}" is "spell tap" or "spell addCounters" or "spell grantKeyword" or "triggered addCounters" or "triggered tap", $"no real card: {k} {r.Node}"); // none of the listed cards has one of these five
        Console.WriteLine($"  {RealCards.Length} cards, {pairs.Count} pairs");
    }

    // ------------------------------------------------------------------ the table, the manifest and older files
    /// <summary>I12: the manifest's entry is the table; its fields are the selector's fields at position `target`, but for those that point, count or look elsewhere.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_ManifestIsTheTable()
    {
        var m = Json(V06Grid.Manifest).GetProperty("v06").GetProperty("describedTargets");
        foreach (var r in DescribedTargets.Table)
            foreach (var (key, want) in new[] { ("target", r.Targets), ("self", r.Own), ("slots", r.Slots) }) Assert.Equal(string.Join(",", want), string.Join(",", m.GetProperty("effects").GetProperty(r.Node).GetProperty(key).EnumerateArray().Select(x => x.GetString())));
        var at = V06Tables.Default.SelectorFields.Where(f => f.Value.Positions.Contains("target")).Select(f => f.Key).Except(DescribedTargets.NotHere).OrderBy(x => x, StringComparer.Ordinal);
        Assert.Equal(string.Join(",", at), string.Join(",", DescribedTargets.Fields.OrderBy(x => x, StringComparer.Ordinal)));
        Assert.Equal(0, Json(V06Grid.Manifest).GetProperty("v06").GetProperty("describedTargets").GetProperty("effects").EnumerateObject().Count(e => !DescribedTargets.Table.Any(r => r.Node == e.Name)));
    }

    /// <summary>Four things the manifest has allowed since before D127 and the loader refuses (report 0.3.91, findings): an effect of a delayed trigger, "damage to each" beside a targets word, a keyword a spell gives for
    /// good, and, until v0.50, "[a] or [b]" subtypes as an activated ability's target. Anything else the two readers differ on fails the test.</summary>
    private static bool OlderGap(string version, string card, string why) => card.Contains("delayUntil", StringComparison.Ordinal) || why.Contains("takes no spell targets", StringComparison.Ordinal)
        || why.Contains("'grantKeyword' not implemented in this shape", StringComparison.Ordinal) && card.Contains("indefinite", StringComparison.Ordinal) || version == "0.49" && why.Contains("has no engine shape yet", StringComparison.Ordinal) && card.Contains("anySubtypes", StringComparison.Ordinal);
    /// <summary>I12, I13: the loader and the manifest's independent reader agree on random effects (right and wrong words, slots, targets words, kinds), at v0.50 and at v0.49, where none of the new ones loads.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_RandomEffects_LoaderEqualsOracle()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); var rng = new Random(127); int n = 0, taken = 0, marked = 0, gaps = 0; var wrong = new List<string>();
        string[] words = { "\"state\":[\"attacking\"]", "\"state\":[\"attached\"]", "\"state\":[\"tapped\"]", "\"notColors\":[\"B\"]", "\"notColors\":[\"X\"]", "\"colors\":[\"W\"]", "\"colors\":[{\"chosen\":\"color\"}]", "\"token\":true", "\"anyKeywords\":[\"flying\"]", "\"notKeywords\":[\"flying\"]", "\"other\":true",
            "\"controller\":\"opponent\"", "\"controller\":\"you\"", "\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":3}]", "\"stats\":[]", "\"subtypes\":[\"Goblin\"]", "\"anySubtypes\":[\"Elf\",\"Soldier\"]", "\"supertypes\":[\"Legendary\"]", "\"notTypes\":[\"Land\"]", "\"anyTypes\":[\"Artifact\",\"Enchantment\"]",
            "\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Creature\"],\"anyKeywords\":[\"flying\"]}]", "\"anyOf\":[{\"types\":[\"Artifact\"]}]", "\"anyOf\":[{\"state\":[\"attacking\"]},{\"state\":[\"blocking\"]}]", "\"quantity\":{\"kind\":\"upTo\",\"n\":1}", "\"zone\":\"battlefield\"", "\"ref\":\"triggerObject\"", "\"colour\":\"red\"", "\"commander\":true" };
        string[] says = { "", ",\"kind\":\"p1p1\",\"count\":1", ",\"kind\":\"hone\",\"count\":1", ",\"amount\":2", ",\"amount\":{\"kind\":\"eventAmount\"}", ",\"amount\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\"}}", ",\"keyword\":\"flying\"" + Eot, ",\"keywords\":[\"flying\",\"haste\"]" + Eot, ",\"keyword\":\"protection\"" + Eot,
            ",\"keyword\":\"flying\",\"duration\":\"indefinite\"", ",\"destination\":\"hand\"", ",\"destination\":\"exile\"", ",\"destination\":\"graveyard\"", ",\"destination\":\"exile\",\"until\":\"sourceLeaves\"", ",\"power\":1,\"toughness\":0" + Eot, ",\"power\":{\"kind\":\"statOf\",\"of\":\"target\",\"stat\":\"power\"},\"toughness\":0" + Eot };
        foreach (string version in new[] { "0.50", "0.49" })
            for (int i = 0; i < 6000; i++)
            {
                string node = Says.Keys.ElementAt(rng.Next(Says.Count)), place = Places[rng.Next(3)];
                string target = rng.Next(8) == 0 ? Self : "{" + (rng.Next(10) == 0 ? "\"of\":\"permanent\",\"mode\":\"each\"" : rng.Next(3) > 0 ? Creature : Permanent) + string.Concat(Enumerable.Range(0, rng.Next(4)).Select(_ => words[rng.Next(words.Length)]).GroupBy(w => w[..w.IndexOf(':')]).Select(g => "," + g.First())) + "}";
                string say = (rng.Next(3) > 0 ? Says[node] : says[rng.Next(says.Length)]) + (rng.Next(8) == 0 ? ",\"optional\":true" : "");
                string more = rng.Next(8) != 0 ? "" : place == "activated" ? new[] { ",\"zone\":\"battlefield\"", ",\"zone\":\"hand\"", ",\"zone\":\"graveyard\"" }[rng.Next(3)] : place == "triggered" ? ",\"delayUntil\":\"endStep\"" : "";
                string effects = Effect(node, target, say) + (rng.Next(12) == 0 ? "," + Effect("destroy", "{" + Creature + "}") : "");
                string card = Card(place, effects, new[] { "targetPermanent", "targetPermanent", "targetCreature", "none", "targetAny", "targetArtifactOrEnchantment" }[rng.Next(6)], more);
                CardDefinition? d = null; try { d = DslLoader.LoadFromJson(File(card, version)).All.First(); } catch (Exception e) when (e is not NullReferenceException) { }
                bool loads = d?.Supported == true, said = oracle.Check(card, version).Supported; n++; if (loads) taken++;
                if (loads && CheckDescribed.Uses(d!).Any(u => u.Effect.TargetQuality != null && u.Effect.Word is "target")) { marked++; Assert.Equal("0.50", version, card); }
                if (!loads && said && OlderGap(version, card, d?.UnsupportedReason ?? "")) { gaps++; continue; }
                if (loads != said) wrong.Add($"v{version} loader {loads} ({d?.UnsupportedReason}), oracle {said} ({string.Join(",", oracle.Check(card, version).Causes)}): {card}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n}: {string.Join("\n", wrong.Take(6))}"); Assert.True(taken > 800 && marked > 500, $"{taken} loaded, {marked} by the table"); Console.WriteLine($"  {n} cards, {taken} loaded, {marked} by the table, {gaps} of an older gap");
    }

    /// <summary>601.2c: a spell's `targets` word never says more than its description, in both readers.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_TargetsWord_FitsTheDescription()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); string tapped = "{" + Creature + ",\"state\":[\"tapped\"]}", both = "{" + Permanent + ",\"anyTypes\":[\"Artifact\",\"Enchantment\"],\"controller\":\"opponent\"}";
        foreach (var (target, word, ok) in new[] { (tapped, "targetCreature", true), (tapped, "targetPermanent", true), (tapped, "targetArtifact", false), (tapped, "targetCreatureYouControl", false), (tapped, "none", false), (tapped, "targetAny", false), (both, "targetArtifactOrEnchantment", true), (both, "targetCreature", false) })
        {
            string card = Card("spell", Effect("destroy", target), word); var d = DslLoader.LoadFromJson(File(card)).All.First();
            Assert.True(d.Supported == ok && oracle.Check(card, "0.50").Supported == ok, $"{word} for {target}: {d.Supported}, {d.UnsupportedReason}");
        }
    }

    /// <summary>The 20 supported cards that check-card stopped, though the engine plays them (report 0.3.90, finding 4): each passes now, each in a file of its own. Romantic Rendezvous (discard, then draw) needed the loader too.</summary>
    [MtgTest]
    public static void Test_DescribedTarget_TwentyCardsTheCheckerStopped_Pass()
    {
        using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "checker-stopped-cards.json"))); int n = 0; var oracle = new ManifestOracle(V06Grid.Manifest);
        foreach (var c in doc.RootElement.GetProperty("cards").EnumerateArray())
        {
            string card = c.GetRawText(), said = CheckCard.RunJson(File(card)), id = c.GetProperty("id").GetString()!; n++;
            Assert.True(said.Contains("\"pass\"", StringComparison.Ordinal) && oracle.Check(card, "0.50").Supported, id + ": " + said);
        }
        Assert.Equal(20, n);
    }

    private static int Crowd => int.TryParse(Environment.GetEnvironmentVariable("MTG_CROWD"), out int n) ? n : 120; // 1000 in a build without the debug checks gives the times in the report
    /// <summary>I25: among many tokens the described targets are the same as with each token handled alone, and the time of an offer and of a round of passes stands beside that of an older "target creature" (printed, not judged).</summary>
    [MtgTest]
    public static void Test_DescribedTarget_ManyTokens_SameOffer_Time()
    {
        foreach (var (what, word) in new[] { ("older, any creature", ""), ("flying", ",\"anyKeywords\":[\"flying\"]"), ("not flying", ",\"notKeywords\":[\"flying\"]"), ("tapped", ",\"state\":[\"tapped\"]"), ("power 5 or more", ",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"value\":5}]") })
        {
            string card = Card("activated", Effect("destroy", "{" + Creature + word + "}")); var offers = new List<string>(); string time = "";
            foreach (bool groups in new[] { true, false })
            {
                var db = new CardDatabase(TokenBench.Build().All.Concat(Load(card).All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()));
                var eng = WardTests.BoardOn(db, 6, new[] { 2, 2 }, new[] { (0, "own_card") }, Array.Empty<string>());
                ActivatedAbilityTests.NextMain(eng, 0);
                if (!groups) TokenGroups.TestFewest = int.MaxValue;
                try
                {
                    TokenBench.Make(eng, TokenBench.Build().All.First(d => d.IsCreature && d.Id.StartsWith("tb_", StringComparison.Ordinal)).Id, groups ? Crowd : 60);
                    var some = eng.State.Battlefield.Where(x => eng.State.Objects[x].IsToken).Take(3).ToArray(); foreach (int x in some) eng.TestFact(new ObjectTappedEvent(0, x, true));
                    eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 9)); WardTests.PassTo(eng, 0);
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    for (int n = 0; n < 12;) if (eng.Pending is PriorityActionRequest p) { WardTests.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); n++; } else if (eng.Pending is DeclareAttackersRequest d) WardTests.Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, ImmutableArray<AttackAssignment>.Empty))); else { Assert.False(eng.State.IsGameOver, "the game ended"); TestHelpers.AutoHandleNonPriority(eng); }
                    double passes = w.Elapsed.TotalMilliseconds;
                    eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 9)); foreach (int x in some) eng.TestFact(new ObjectTappedEvent(0, x, true)); WardTests.PassTo(eng, 0); w.Restart();
                    var o = DescribedBoard.Start(eng, "activated", WardTests.One(eng, "own_card", 0), 0, out string? no); if (groups) time = $"12 passes {passes:0} ms, the offer {w.Elapsed.TotalMilliseconds:0} ms";
                    int all = eng.State.Battlefield.Count(x => eng.State.Objects[x].IsToken); offers.Add(no != null ? "none" : o!.Value.Length == 3 ? "the tapped three" : o.Value.Length >= all ? "all" : o.Value.Length.ToString());
                }
                finally { TokenGroups.TestFewest = null; }
            }
            Assert.Equal(offers[1], offers[0], what); Console.WriteLine($"  {Crowd} tokens, {what}: {offers[0]}; {time}");
        }
    }
}
