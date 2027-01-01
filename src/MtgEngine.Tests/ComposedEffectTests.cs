using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>D132 (v0.51): two or three effects that each work alone, in one spell, triggered or activated ability, about one target (608.2b-c). Real cards come from data/shapes/composed-*.</summary>
public static class ComposedEffectTests
{
    private const string Creature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", You = "{\"of\":\"player\",\"controller\":\"you\"}", Opponents = "{\"of\":\"player\",\"mode\":\"each\",\"controller\":\"opponent\"}", Self = "{\"self\":true}";
    private const string Small = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"stats\":[{\"stat\":\"power\",\"op\":\"<=\",\"value\":2}]}";
    private static string E(string node, string target, string more = "") => "{\"node\":\"" + node + "\",\"target\":" + target + more + "}";
    private static string Gain(int n) => E("gainLife", You, ",\"amount\":" + n);
    private static string Pump(string t, int p, int q) => E("pump", t, $",\"power\":{p},\"toughness\":{q},\"duration\":\"untilEndOfTurn\"");
    private static string Grant(string t, string k) => E("grantKeyword", t, ",\"keyword\":\"" + k + "\",\"duration\":\"untilEndOfTurn\"");
    private static string Card(string place, string effects, string targets = "targetCreature") => "{\"id\":\"own_card\",\"oracleId\":\"own_card\",\"name\":\"Card\",\"manaCost\":\"{0}\"," + (place == "spell"
        ? "\"types\":[\"Instant\"],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + effects + "]}}"
        : "\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"" + place + "\"," + (place == "activated" ? "\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]" : "\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}}") + ",\"effects\":[" + effects + "]}]}");
    private static string File(string card, string version = "0.51") => "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
    private static string Body(string id, int p, int t, string more = "") => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Golem\"],\"power\":" + p + ",\"toughness\":" + t + more + "}";
    private static CardDatabase Db(params string[] cards)
    {
        var d = DslLoader.LoadFromJson(File(string.Join(",", cards.Append(Body("own_two", 2, 5)).Append(Body("own_weak", 1, 2))))); var bad = d.All.FirstOrDefault(c => !c.Supported);
        Assert.True(bad == null, $"{bad?.Id}: {bad?.UnsupportedReason}");
        return new CardDatabase(TestHelpers.Cards().All.Prepend(CheckModes.FuzzPlateau).Concat(d.All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
    }
    private static (GameEngine, int Me, int Target) Board(CardDatabase db, string place, string target = "own_two", int owner = 1)
    {
        var eng = BoardOn(db, 9951, new[] { 2, 0 }, place == "activated" ? new[] { (owner, target), (0, "own_card") } : new[] { (owner, target) }, place == "activated" ? Array.Empty<string>() : new[] { "own_card" });
        ActivatedAbilityTests.NextMain(eng, 0);
        return (eng, place == "activated" ? One(eng, "own_card", 0) : Put(eng, 0, "own_card", Zone.Hand), One(eng, target, owner));
    }
    private static void Use(GameEngine eng, string place, int me, int? target)
    {
        var o = DescribedBoard.Start(eng, place, me, 0, out string? no); Assert.True(no == null, no ?? "");
        if (o != null) DescribedBoard.Choose(eng, target!.Value);
        DescribedBoard.Pay(eng); Assert.Equal(1, eng.State.Stack.Length);
    }
    private static (int P, int T) Size(GameEngine eng, int id) => (EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards));

    /// <summary>608.2b: "Destroy target creature. You gain 3 life." With the target gone nothing happens, the life included; with it there, both do.</summary>
    [MtgTest]
    public static void Test_Composed_TargetGone_NothingHappens()
    {
        foreach (string place in new[] { "spell", "activated", "triggered" })
            foreach (bool gone in new[] { true, false })
            {
                var (eng, me, t) = Board(Db(Card(place, E("destroy", Creature) + "," + Gain(3))), place);
                Use(eng, place, me, t); int life = eng.State.Players[0].Life;
                if (gone) eng.TestMoveObject(t, Zone.Hand);
                DescribedBoard.Resolve(eng);
                Assert.Equal(gone ? life : life + 3, eng.State.Players[0].Life); Assert.Equal(!gone, eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == t && m.NewObject.Zone == Zone.Graveyard));
                FuzzTests.ValidateState(eng);
            }
    }

    /// <summary>608.2c: "Target creature with power 2 or less gets +2/+2 and gains flying", in each place: the description is asked as the ability begins to resolve, not again between its effects.
    /// The ablation that asks again leaves it without flying.</summary>
    [MtgTest]
    public static void Test_Composed_TheDescriptionIsAskedOnce()
    {
        foreach (string place in new[] { "spell", "activated", "triggered" })
            foreach (bool ablated in new[] { false, true })
            {
                var (eng, me, t) = Board(Db(Card(place, Pump(Small, 2, 2) + "," + Grant(Small, "flying"))), place);
                Use(eng, place, me, t);
                ComposedEffects.TestChecksAgain = ablated;
                try { DescribedBoard.Resolve(eng); } finally { ComposedEffects.TestChecksAgain = false; }
                Assert.Equal((4, 7), Size(eng, t)); Assert.Equal(!ablated, EffectHooks.HasKeyword(O(eng, t), Keywords.Flying, eng.State, eng.Cards));
                FuzzTests.ValidateState(eng);
            }
    }

    /// <summary>704.3: state-based actions wait for the whole ability: a creature with lethal damage still gains the counter and then dies, and a player at 0 who gains life in the same ability goes on playing.</summary>
    [MtgTest]
    public static void Test_Composed_StateBasedActionsWait()
    {
        var (eng, me, t) = Board(Db(Card("spell", E("damage", Creature, ",\"amount\":2") + "," + E("addCounters", Creature, ",\"kind\":\"p1p1\",\"count\":1"))), "spell", "own_weak");
        Use(eng, "spell", me, t); DescribedBoard.Resolve(eng);
        Assert.True(OnBf(eng, t), "two damage on a 1/2, then a counter: 2/3"); Assert.Equal((2, 3), Size(eng, t)); FuzzTests.ValidateState(eng);
        (eng, me, _) = Board(Db(Card("spell", E("loseLife", "{\"of\":\"player\",\"mode\":\"each\"}", ",\"amount\":1") + "," + Gain(1), "none")), "spell");
        eng.TestFact(new LifeChangedEvent(0, 0, 1));
        Use(eng, "spell", me, null); DescribedBoard.Resolve(eng);
        Assert.True(eng.State.Players[0].IsAlive, "0 life, then 1"); Assert.Equal(1, eng.State.Players[0].Life); FuzzTests.ValidateState(eng);
    }

    /// <summary>"Each opponent loses 1 life and you gain 1 life" with the opponent at 1: they lose the game after the whole ability, and the life was gained (704.5a).</summary>
    [MtgTest]
    public static void Test_Composed_DrainAtOneLife()
    {
        var (eng, me, _) = Board(Db(Card("triggered", E("loseLife", Opponents, ",\"amount\":1") + "," + Gain(1))), "triggered");
        eng.TestFact(new LifeChangedEvent(0, 1, 1)); int life = eng.State.Players[0].Life;
        Use(eng, "triggered", me, null); DescribedBoard.Resolve(eng);
        Assert.True(!eng.State.Players[1].IsAlive, "the opponent lost"); Assert.Equal(life + 1, eng.State.Players[0].Life);
    }

    /// <summary>In the order written (608.2c): the draw comes before the discard, so the drawn card can be the one discarded; and the other way round with an empty hand nothing is discarded.</summary>
    [MtgTest]
    public static void Test_Composed_InTheOrderWritten()
    {
        string draw = E("draw", You, ",\"count\":1"), discard = E("discard", You, ",\"count\":1");
        foreach (bool first in new[] { true, false })
        {
            var (eng, me, _) = Board(Db(Card("activated", first ? draw + "," + discard : discard + "," + draw)), "activated");
            foreach (int c in eng.State.Players[0].Hand) eng.TestMoveObject(c, Zone.Library);
            int from = eng.Log.Count; Use(eng, "activated", me, null); DescribedBoard.Resolve(eng);
            Assert.Equal(first ? 0 : 1, eng.State.Players[0].Hand.Length); Assert.Equal(first, eng.Log.Skip(from).OfType<ObjectMovedZoneEvent>().Any(m => m.FromZone == Zone.Hand && m.NewObject.Zone == Zone.Graveyard)); FuzzTests.ValidateState(eng);
        }
        Assert.True(!DslLoader.LoadFromJson(File(Card("activated", discard))).All.First().Supported, "discard alone in an activated ability stays refused");
    }

    /// <summary>605.1a: an Egg's ability moves a card from a library: no mana ability, so it uses the stack and isn't offered while a cost is paid. Mana and something else, without a draw, is refused.</summary>
    [MtgTest]
    public static void Test_Composed_AnEggIsNoManaAbility()
    {
        var egg = FuzzTests.ShapePool().First(d => d.Id.EndsWith("composed-darkwater-egg", StringComparison.Ordinal));
        Assert.True(!egg.Activated![0].IsManaAbility && egg.Activated[0].Effects.Count == 3, "three effects, on the stack");
        string mana = E("addMana", You, ",\"color\":\"G\",\"amount\":1");
        Assert.True(!DslLoader.LoadFromJson(File(Card("activated", mana + "," + Gain(1) + "," + E("scry", You, ",\"count\":1")))).All.First().Supported, "a list with mana needs a draw");
    }

    /// <summary>701.6a: "Counter target spell. You gain 3 life." A spell that can't be countered stays, and the life is gained; a spell that left the stack before is no target any more, and nothing happens (608.2b).</summary>
    [MtgTest]
    public static void Test_Composed_Counter()
    {
        foreach (string how in new[] { "countered", "can't be", "gone" })
        {
            var db = Db(Card("spell", E("counter", "{\"mode\":\"target\",\"of\":\"spell\"}") + "," + Gain(3), "targetSpell"), Body("own_sure", 2, 2), Body("own_rule", 1, 1, ",\"abilities\":[" + "{\"kind\":\"static\",\"static\":\"cantBeCountered\",\"players\":\"you\",\"spells\":{\"of\":\"spell\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}" + "]"));
            var eng = BoardOn(db, 9952, new[] { 3, 0 }, how == "can't be" ? new[] { (0, "own_rule") } : Array.Empty<(int, string)>(), new[] { "own_card", "own_sure" }); ActivatedAbilityTests.NextMain(eng, 0);
            eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 5));
            DescribedBoard.Start(eng, "spell", Put(eng, 0, "own_sure", Zone.Hand), 0, out _); DescribedBoard.Pay(eng); int under = eng.State.Stack.Last().StackId, card = eng.State.Stack.Last().SourceObjectId, life = eng.State.Players[0].Life;
            var o = DescribedBoard.Start(eng, "spell", Put(eng, 0, "own_card", Zone.Hand), 0, out _);
            if (o != null) Ok(eng.SubmitDecision(new TargetSelectionResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(new Target(TargetType.StackItem, under)))));
            DescribedBoard.Pay(eng); int top = eng.State.Stack.Last().StackId;
            if (how == "gone") { eng.TestMoveObject(card, Zone.Hand); eng.TestFact(new SpellResolvedEvent(0, under, SpellOutcome.Counter, null, null)); }
            for (int i = 0; i < 9 && eng.State.Stack.Any(s => s.StackId == top); i++) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, ((PriorityActionRequest)eng.Pending!).PlayerIndex, PriorityActionType.Pass)));
            Assert.Equal(how == "gone" ? life : life + 3, eng.State.Players[0].Life); Assert.Equal(how == "can't be" ? 1 : 0, eng.State.Stack.Length);
            if (how == "countered") Assert.True(eng.State.Players[0].Graveyard.Any(x => O(eng, x).DefinitionId == "own_sure"), "in its owner's graveyard");
            FuzzTests.ValidateState(eng);
        }
    }

    /// <summary>205.4g, 205.4b: a snow basic land is a basic land to a card that asks for one, and the word needs v0.51.</summary>
    [MtgTest]
    public static void Test_Composed_SnowLand()
    {
        string snow = "{\"id\":\"own_snow\",\"oracleId\":\"own_snow\",\"name\":\"Snow-Covered Forest\",\"supertypes\":[\"Basic\",\"Snow\"],\"types\":[\"Land\"],\"subtypes\":[\"Forest\"]}";
        Assert.True(!DslLoader.LoadFromJson(File(snow, "0.50")).All.First().Supported, "not before v0.51");
        var db = Db(snow); Assert.True(db.Get("own_snow") is { IsSnow: true, IsBasicLand: true }, "both");
        var eng = BoardOn(db, 9953, new[] { 1, 0 }, new[] { (0, "own_snow") }, Array.Empty<string>()); int land = One(eng, "own_snow", 0);
        Assert.True(Selectors.Matches(Selectors.Parse(JsonDocument.Parse("{\"of\":\"permanent\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"]}").RootElement), Amounts.FullCandidate(O(eng, land), eng.State, eng.Cards), new SelectorContext(land, 0)), "basic");
    }

    /// <summary>Two different targets are refused, and the reason says so; the same lists of an older file are refused as they were (I13).</summary>
    [MtgTest]
    public static void Test_Composed_TwoTargets_Refused()
    {
        foreach (string place in new[] { "spell", "activated", "triggered" })
        {
            var c = DslLoader.LoadFromJson(File(Card(place, Pump(Creature, 1, 1) + "," + Grant(Small, "flying")))).All.First();
            Assert.True(!c.Supported && c.UnsupportedReason!.Contains("two different targets", StringComparison.Ordinal), $"{place}: {c.UnsupportedReason}");
            Assert.True(!DslLoader.LoadFromJson(File(Card(place, E("destroy", Small) + "," + Gain(1) + "," + Gain(1)), "0.50")).All.First().Supported, place + ": not before v0.51");
        }
    }

    /// <summary>611.2c: "can't attack", "can't block" and "can't be blocked" hold on a group for creatures that arrive later too (Wizards on Cosmotronic Wave, 2018-10-05), and the engine's word is given
    /// to the creatures there: refused in a list, in all three places, and the reason says so (a trigger takes no word on a group at all yet). On one creature, and another word on the group, the same list loads; "can't block" on the target then works.</summary>
    [MtgTest]
    public static void Test_Composed_RuleWordOnAGroup_Refused()
    {
        const string Theirs = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\"}", Mine = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}";
        static CardDefinition Load(string place, string effects, string targets, string version = "0.51") => DslLoader.LoadFromJson(File(Card(place, effects, targets), version)).All.First();
        int older = 0; var oracle = new ManifestOracle(V06Grid.Manifest);
        foreach (string place in new[] { "spell", "activated", "triggered" })
        {
            foreach (string word in new[] { "cant_attack", "cant_block", "cant_be_blocked" })
            {
                int refused = 0;
                foreach (string group in new[] { Theirs, Mine }) // damage and Theirs with cant_block: Cosmotronic Wave, Hazardous Blast, Pyrophobia
                    foreach (string grant in new[] { Grant(group, word), Grant(group, word).Replace($"\"keyword\":\"{word}\"", $"\"keywords\":[\"trample\",\"{word}\"]", StringComparison.Ordinal) })
                        foreach (string rest in new[] { E("damage", Theirs, ",\"amount\":1"), E("draw", You, ",\"count\":1"), E("draw", You, ",\"count\":1") + "," + Gain(1) })
                            foreach (string list in new[] { rest + "," + grant, grant + "," + rest })
                            {
                                if (Load(place, list, "none", "0.50").Supported) { older++; continue; } // a list an older rule takes is that rule's (I13)
                                var c = Load(place, list, "none"); Assert.True(!c.Supported && !oracle.Check(Card(place, list, "none"), "0.51").Supported, $"{place} {word}: taken: {list}");
                                if (c.UnsupportedReason!.Contains("on a group in a list", StringComparison.Ordinal)) refused++; // else one effect alone isn't taken in this place
                            }
                Assert.True(refused >= (place == "triggered" ? 0 : 2), $"{place} {word}: {refused} lists refused by this rule");
                var one = Load(place, E("damage", Creature, ",\"amount\":1") + "," + Grant(Creature, word), "targetCreature"); Assert.True(one.Supported, $"{place} {word} on a target: {one.UnsupportedReason}");
            }
            if (place != "triggered") { var other = Load(place, E("draw", You, ",\"count\":1") + "," + Grant(Mine, "flying"), "none"); Assert.True(other.Supported, $"{place} flying on a group: {other.UnsupportedReason}"); } // a trigger takes no word on a group yet
            var (eng, me, target) = Board(Db(Card(place, E("damage", Creature, ",\"amount\":1") + "," + Grant(Creature, "cant_block"))), place);
            Use(eng, place, me, target); DescribedBoard.Resolve(eng);
            Assert.True(EffectHooks.HasKeyword(O(eng, target), "cant_block", eng.State, eng.Cards), place + ": the target can block"); FuzzTests.ValidateState(eng);
        }
        Console.WriteLine($"  {older} lists are an older rule's");
    }

    /// <summary>D131, D128, D126: the stack preview, an imagined game and a repeated ability take such a list with no case of their own: what the preview says is what then happens.</summary>
    [MtgTest]
    public static void Test_Composed_ThePreviewSaysWhatHappens()
    {
        var (eng, me, _) = Board(Db(Card("activated", E("loseLife", Opponents, ",\"amount\":1") + "," + Gain(2) + "," + E("addCounters", Self, ",\"kind\":\"p1p1\",\"count\":1"))), "activated");
        for (int i = 0; i < 3; i++) { PassTo(eng, 0); Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateAbility, me, 0))); DescribedBoard.Pay(eng); }
        var p = new PlayerSeat(eng, 0).PreviewStack(3);
        Assert.True(p.Legal && p.Complete && p.Run == 3 && p.Resolved == 3, $"{p.Run} {p.Resolved} {string.Join(" ", p.Reasons)}");
        DescribedBoard.Resolve(eng);
        foreach (var x in p.Players) Assert.Equal(eng.State.Players[x.Seat].Life, x.LifeAfter);
        Assert.Equal(3, O(eng, me).PlusOneCounters); FuzzTests.ValidateState(eng);
    }

    /// <summary>117.1a, 601.2c: every spell and ability of the shape cards is offered by the engine when it can be used: read from the actions a player is given, not from the answer to one tried blindly.</summary>
    [MtgTest]
    public static void Test_Composed_EveryOneIsOffered()
    {
        int spells = 0, abilities = 0;
        foreach (var def in FuzzTests.ShapePool().Where(d => d.Id.Contains("composed-", StringComparison.Ordinal)))
            foreach (var u in CheckComposed.Uses(def).Where(u => u.Place != "triggered"))
            {
                var db = new CardDatabase(TestHelpers.Cards().All.Prepend(CheckModes.FuzzPlateau).Concat(FuzzTests.ShapePool()).Concat(Db().All).GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
                var looks = new List<DescribedBoard.Look>(); if (u.Target != null && JsonDocument.Parse(u.Target).RootElement is var t && t.GetProperty("of").GetString() == "permanent") looks.Add(DescribedBoard.Find(t).Fit);
                var with = DescribedBoard.With(db, looks); var (eng, me, _) = DescribedBoard.Set(with, looks, def.Id, u.Place == "activated" ? Zone.Battlefield : Zone.Hand, spare: true);
                if (def.Id.EndsWith("absorb", StringComparison.Ordinal)) { DescribedBoard.Start(eng, "spell", Put(eng, 0, "dt_mob", Zone.Hand), 0, out string? no); Assert.True(no == null, no ?? ""); DescribedBoard.Pay(eng); }
                var acts = ((PriorityActionRequest)eng.Pending!).Available;
                Assert.True(acts.Any(a => a.Type == (u.Place == "spell" ? PriorityActionType.CastSpell : PriorityActionType.ActivateAbility) && a.CardObjectId == me && (u.Place == "spell" || a.AbilityIndex == u.Index)), $"{def.Name}: its {u.Place} isn't offered");
                if (u.Place == "spell") spells++; else abilities++;
            }
        Assert.Equal((6, 3), (spells, abilities));
    }

    /// <summary>I12: the loader and the manifest's own reader give the same verdict on thousands of made-up lists, in v0.50 and v0.51.</summary>
    [MtgTest]
    public static void Test_Composed_Grid_TheManifestSaysWhatTheLoaderTakes()
    {
        var oracle = new ManifestOracle(V06Grid.Manifest); var rng = new Random(132); var wrong = new List<string>(); int n = 0, taken = 0, gaps = 0;
        string[] targets = { Creature, Creature, Small, "{\"mode\":\"target\",\"of\":\"permanent\"}", You, You, Opponents, "{\"of\":\"player\",\"mode\":\"each\"}", Self, "{\"mode\":\"target\",\"of\":\"player\"}", "{\"mode\":\"target\",\"of\":\"any\"}", "{\"mode\":\"target\",\"of\":\"spell\"}", "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}", "{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]}" };
        (string Node, string More)[] says = { ("destroy", ""), ("tap", ""), ("untap", ""), ("counter", ""), ("draw", ",\"count\":1"), ("discard", ",\"count\":1"), ("scry", ",\"count\":2"), ("gainLife", ",\"amount\":2"), ("loseLife", ",\"amount\":1"), ("damage", ",\"amount\":1"), ("damage", ",\"amount\":{\"kind\":\"eventAmount\"}"),
            ("addCounters", ",\"kind\":\"p1p1\",\"count\":1"), ("addCounters", ",\"kind\":\"charge\",\"count\":1"), ("pump", ",\"power\":1,\"toughness\":1,\"duration\":\"untilEndOfTurn\""), ("grantKeyword", ",\"keyword\":\"flying\",\"duration\":\"untilEndOfTurn\""), ("grantKeyword", ",\"keyword\":\"flying\",\"duration\":\"indefinite\""), ("grantKeyword", ",\"keyword\":\"cant_block\",\"duration\":\"untilEndOfTurn\""),
            ("moveZone", ",\"destination\":\"exile\""), ("moveZone", ",\"destination\":\"graveyard\""), ("addMana", ",\"color\":\"G\",\"amount\":1"), ("createToken", ",\"predefined\":\"Treasure\""), ("sacrifice", "") };
        foreach (string version in new[] { "0.51", "0.50" })
            for (int i = 0; i < 6000; i++)
            {
                string place = new[] { "spell", "activated", "triggered" }[rng.Next(3)], main = targets[rng.Next(targets.Length)]; int count = rng.Next(12) == 0 ? 4 : 2 + rng.Next(2);
                string effects = string.Join(",", Enumerable.Range(0, count).Select(_ => { var (node, more) = says[rng.Next(says.Length)]; string t = node is "draw" or "discard" or "scry" or "gainLife" or "addMana" or "createToken" && rng.Next(10) > 0 ? You : rng.Next(5) > 0 ? main : targets[rng.Next(targets.Length)]; return E(node, t, more + (rng.Next(20) == 0 ? ",\"optional\":true" : "")); }));
                string word = main.Contains("\"target\"", StringComparison.Ordinal) ? main.Contains("spell", StringComparison.Ordinal) ? "targetSpell" : main.Contains("any", StringComparison.Ordinal) ? "targetAny" : main.Contains("player", StringComparison.Ordinal) ? "targetPlayer" : rng.Next(2) == 0 ? "targetPermanent" : "targetCreature" : "none";
                string card = Card(place, effects, rng.Next(12) == 0 ? "targetCreature" : word);
                CardDefinition? d = null; try { d = DslLoader.LoadFromJson(File(card, version)).All.First(); } catch (Exception e) when (e is not NullReferenceException) { }
                bool loads = d?.Supported == true, said = oracle.Check(card, version).Supported; n++; if (loads) taken++;
                if (!loads && said && oracle.Check(card, "0.50").Supported) { gaps++; continue; } // an older list (D81) the loader refuses when its first effect chooses nothing: as it was before v0.51
                if (loads != said) wrong.Add($"v{version} loader {loads} ({d?.UnsupportedReason}), oracle {said} ({string.Join(",", oracle.Check(card, version).Causes)}): {card}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n}: {string.Join("\n", wrong.Take(4))}"); Assert.True(taken > 600, $"{taken} loaded"); Console.WriteLine($"  {n} lists, {taken} loaded, {gaps} of an older gap");
    }

    /// <summary>Every shape card passes check-card, whose stage looks at each effect of the list (but a snow land, which has none).</summary>
    [MtgTest]
    public static void Test_Composed_RealCards_CheckCard()
    {
        var files = System.IO.Directory.GetFiles(System.IO.Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "composed-*.json"); Assert.Equal(16, files.Length);
        foreach (var f in files) { string said = CheckCard.RunJson(System.IO.File.ReadAllText(f)); Assert.True(said.Contains("\"pass\"", StringComparison.Ordinal) && (f.Contains("snow", StringComparison.Ordinal) || said.Contains(": ", StringComparison.Ordinal) && !said.Contains("not tried", StringComparison.Ordinal)), f + said); }
    }
}
