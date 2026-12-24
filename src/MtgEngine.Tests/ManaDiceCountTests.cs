using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.GameEngine;

namespace MtgEngine.Tests;

/// <summary>E10 (ruling ENGINE-2026-12-23-e10-mana-dice-counts): kept mana, dice results, exert, doubled counters, whole hands, and "that much" /
/// "it" on every event. The deck cards are data/shapes/e10-*.json; every scenario ends with ValidateState and replay equality.</summary>
public static class ManaDiceCountTests
{
    private const string V = DslVocabulary.Batch10Since;
    internal static string Shape(string f) => File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/shapes/e10-" + f + ".json"));
    private static string Perm(string id, string types, string abilities, string more = "", string cost = "{0}")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + string.Join(",", types.Split(' ').Select(t => "\"" + t + "\"")) + "]" + more + ",\"abilities\":[" + abilities + "]}";
    private static string PT(int p, int t) => ",\"power\":" + p + ",\"toughness\":" + t;
    private const string Player = "{\"controller\":\"you\",\"of\":\"player\"}", Mine = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    private static string Trig(string on, string effects) => "{\"kind\":\"triggered\",\"trigger\":{" + on + "},\"effects\":[" + effects + "]}";
    private static string OnHit(string source) => "\"on\":\"dealsDamage\",\"source\":" + source + ",\"combat\":true,\"recipient\":{\"of\":\"player\"}";
    private const string CounterOnIt = "{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}}";
    private const string DrawMuch = "{\"node\":\"draw\",\"count\":{\"kind\":\"eventAmount\"},\"target\":" + Player + "}";
    private static string Counters(string kind, string n, string to) => "{\"node\":\"addCounters\",\"kind\":\"" + kind + "\",\"count\":" + n + ",\"target\":" + to + "}";
    private const string Much = "{\"kind\":\"eventAmount\"}", Self = "{\"self\":true}", It = "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}";

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = BatchE9bTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; } }
        foreach (var f in new[] { "savage-ventmaw", "component-pouch", "vexing-puzzlebox", "sword-of-hours", "three-tree-city", "arena-of-glory", "sphere-of-safety", "duergar-mine-captain", "balin" }) Add(Shape(f));
        Add(Shape("sword-of-hours").Replace("\"sword_of_hours\"", "\"e10_sword\"").Replace("{2}", "{0}"));
        Add(Shape("balin").Replace("\"balin_loremaster\"", "\"e10_balin\"").Replace("{3}{R}{R}", "{0}"));
        Add(Shape("duergar-mine-captain").Replace("\"duergar_mine_captain\"", "\"e10_captain\"").Replace("{1}{R/W}", "{0}"));
        Add(Shape("three-tree-city").Replace("\"three_tree_city\"", "\"e10_city\"").Replace("{2}", "{0}").Replace("\"supertypes\":[\"Legendary\"],", ""));
        Add("{\"schemaVersion\":\"" + V + "\",\"cards\":[" + string.Join(",",
            Perm("e10_sacroll", "Artifact", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"addMana\",\"target\":" + Player + ",\"color\":\"R\"},{\"node\":\"rollDice\",\"sides\":20,\"target\":" + Player + "}]}"),
            Perm("e10_heir", "Enchantment", Trig(OnHit(Mine), CounterOnIt)),
            Perm("e10_reader", "Enchantment", Trig(OnHit(Mine), DrawMuch)),
            Perm("e10_all", "Enchantment", Trig(OnHit(Mine) + ",\"oneOrMore\":true", DrawMuch)),
            Perm("e10_five", "Enchantment", Trig("\"on\":\"dealsDamage\",\"source\":{\"controller\":\"you\",\"of\":\"any\"},\"recipient\":{\"of\":\"player\"},\"amountAtLeast\":3", DrawMuch)),
            Perm("e10_blockmark", "Enchantment", Trig("\"on\":\"becomesBlocked\",\"source\":" + Mine, CounterOnIt)),
            Perm("e10_dicer", "Artifact", Trig("\"on\":\"rollsDice\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}", Counters("charge", Much, Self))),
            Perm("e10_mana1", "Creature", Trig("\"on\":\"attacks\",\"source\":{\"self\":true}", "{\"node\":\"addMana\",\"color\":\"R\",\"target\":" + Player + "}"), PT(1, 1)),
            Perm("e10_two", "Creature", "", PT(2, 2)), Perm("e10_three", "Creature", "", PT(3, 3)), Perm("e10_wall", "Creature", "", PT(0, 7)),
            Perm("e10_twice", "Creature", "", PT(1, 5) + ",\"keywords\":[\"double_strike\"]"),
            Perm("e10_dwarf", "Creature", "", ",\"subtypes\":[\"Dwarf\"]" + PT(1, 1)), Perm("e10_dwarf2", "Creature", "", ",\"subtypes\":[\"Dwarf\"]" + PT(1, 1)),
            Perm("e10_aura", "Enchantment", ""), Perm("e10_big", "Creature", "", PT(4, 4), "{2}{R}"), Perm("e10_ogre", "Creature", "", PT(2, 2), "{2}"), Perm("e10_giant", "Creature", "", PT(5, 5), "{4}{R}"), Perm("e10_one", "Creature", "", PT(1, 1), "{1}"), Perm("e10_gadget", "Artifact", "", "", "{1}"),
            Perm("e10_dwarfaura", "Creature", "", ",\"subtypes\":[\"Dwarf\"]" + PT(1, 1)),
            Perm("e10_haste", "Creature", "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"untap\"}],\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + Player + "}]}", PT(1, 1))) + "]}");
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(ulong seed, int players, string[] mine, string[] theirs, params string[] spells)
        => CostModifierTests.SetupWith(Db(), "plateau", players, seed, new[] { (0, mine), (1, theirs) }, Array.Empty<(int, string)>(), spells);
    private static GameObject O(GameEngine eng, int id) => eng.State.Objects[id];
    private static int One(GameEngine eng, string id, int p = 0) => B1ProtectionTests.One(eng, id, p);
    private static List<int> Each(GameEngine eng, string id, int p = 0) => eng.State.Battlefield.Where(x => O(eng, x).DefinitionId == id && O(eng, x).ControllerIndex == p).ToList();
    private static void Ok(SubmitResult r) => ActivatedAbilityTests.Must(r, "answer");
    private static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    private static void Fails(Action a, string what) => B1ProtectionTests.Fails(a, what);
    private static int Charge(GameEngine eng, int id, string kind = "charge") => NamedCounters.CountOf(O(eng, id), kind);
    private static int Hand(GameEngine eng, int p = 0) => eng.State.Players[p].Hand.Length;
    private static int HandCard(GameEngine eng, string id)
    {
        int h = TestHelpers.HandCardOf(eng, 0, id);
        if (h < 0) { eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Hand); h = TestHelpers.HandCardOf(eng, 0, id); }
        return h;
    }
    /// <summary>A card of player 0's library onto the battlefield, untapped or as it enters.</summary>
    private static int Put(GameEngine eng, string id)
    {
        if (!eng.State.Players[0].Library.Any(x => O(eng, x).DefinitionId == id)) throw new Exception("not in the library: " + id);
        eng.TestMoveObject(eng.State.Players[0].Library.First(x => O(eng, x).DefinitionId == id), Zone.Battlefield); TestHelpers.AutoHandleNonPriority(eng);
        return Each(eng, id)[^1];
    }
    private static void Settle(GameEngine eng, Func<DecisionRequest, bool>? stop = null)
    {
        for (int i = 0; i < 300; i++)
        {
            if (eng.Pending is null || stop?.Invoke(eng.Pending) == true) return;
            if (eng.Pending is not PriorityActionRequest pr) { var was = eng.Pending; TestHelpers.AutoHandleNonPriority(eng); if (ReferenceEquals(was, eng.Pending)) return; continue; }
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) return;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
        }
        throw new Exception("Settle: no end");
    }
    /// <summary>Player 0 activates an ability at priority; the stack is left alone.</summary>
    private static SubmitResult Act(GameEngine eng, int obj, int idx, int? target = null)
    {
        TestHelpers.AutoHandleNonPriority(eng);
        return ActivatedAbilityTests.Act(eng, 0, obj, idx, target);
    }
    /// <summary>The next roll's result is <paramref name="want"/>: the natural face is read from the game's own stream.</summary>
    private static void NextRoll(GameEngine eng, int sides, int want) => eng.TestDiceResultModifier = want - (eng.State.Rng.NextInt(sides).Item1 + 1);
    private static void Attack(GameEngine eng, int defender, params int[] ids)
    {
        var dar = eng.Pending as DeclareAttackersRequest ?? TestHelpers.PassToDeclare(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ids.Select(i => new AttackAssignment(i, defender)).ToImmutableArray())));
    }
    private static void Combat(GameEngine eng, params (int Blocker, int Attacker)[] blocks)
        => TestHelpers.FinishCombat(eng, q => q.PlayerIndex == 1 ? blocks.Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray() : ImmutableArray<BlockAssignment>.Empty);
    private static void Equip(GameEngine eng, int sword, int host)
    {
        Ok(Act(eng, sword, 0, host)); Settle(eng);
        Assert.Equal((int?)host, B1ProtectionTests.HostOf(eng, sword), "setup: equipped");
    }

    // ------------------------------------------------------------------------------------------------ step 2: "it" and "that much"
    /// <summary>603.2, 608.2h (Rakish Heir): a watcher of combat damage knows which creature dealt it and how much, per creature; "one or more" adds
    /// all of it up; a watcher of any source with a threshold too; a watcher of blocked creatures knows the creature.</summary>
    [MtgTest]
    public static void Test_E10_Watchers_KnowSourceAndAmount()
    {
        var eng = Setup(51001, 2, new[] { "e10_heir", "e10_reader", "e10_two", "e10_three" }, Array.Empty<string>());
        int two = One(eng, "e10_two"), three = One(eng, "e10_three"), hand = Hand(eng);
        Attack(eng, 1, two, three); Combat(eng); Settle(eng);
        Assert.True(O(eng, two).PlusOneCounters == 1 && O(eng, three).PlusOneCounters == 1, "one counter on each creature that hit");
        Assert.Equal(hand + 5, Hand(eng), "2 and 3 cards");
        Finish(eng);

        void Whole(E10Ablation a)
        {
            var e2 = Setup(51002, 2, new[] { "e10_all", "e10_two", "e10_three" }, Array.Empty<string>());
            e2.TestE10Ablation = a;
            int h2 = Hand(e2);
            Attack(e2, 1, One(e2, "e10_two"), One(e2, "e10_three")); Combat(e2); Settle(e2);
            Assert.Equal(h2 + 5, Hand(e2), "one trigger, all 5 damage");
            Assert.Equal(1, e2.Log.OfType<TriggerPlacedEvent>().Count(t => t.DefinitionId == "e10_all"), "one trigger");
            Finish(e2);
        }
        Whole(E10Ablation.None); Fails(() => Whole(E10Ablation.NoEventAmount), "ablation: no amount on the trigger");

        var e3 = Setup(51003, 2, new[] { "e10_five", "e10_blockmark", "e10_two", "e10_three" }, new[] { "e10_wall" });
        int h3 = Hand(e3), blocked = One(e3, "e10_two");
        Attack(e3, 1, blocked, One(e3, "e10_three")); Combat(e3, (One(e3, "e10_wall", 1), blocked)); Settle(e3);
        Assert.Equal(h3 + 3, Hand(e3), "3 damage from one source: three cards");
        Assert.Equal(1, O(e3, blocked).PlusOneCounters, "the blocked creature got the counter");
        Finish(e3);
    }

    /// <summary>706.2, 706.4 (Vexing Puzzlebox): the counters are the result, a number added counts; several dice: their results added up (agreed with
    /// the user 2026-12-23).</summary>
    [MtgTest]
    public static void Test_E10_RollTrigger_KnowsTheResult()
    {
        void Run(E10Ablation a)
        {
            var eng = Setup(51004, 2, new[] { "e10_dicer" }, Array.Empty<string>());
            eng.TestE10Ablation = a;
            int box = One(eng, "e10_dicer");
            NextRoll(eng, 20, 16); eng.TestRollDice(0, 20); Settle(eng);
            Assert.Equal(16, Charge(eng, box), "rolled 16: 16 counters");
            eng.TestDiceResultModifier = 0; eng.TestRollDice(0, 6, 3); Settle(eng);
            Assert.Equal(16 + eng.Log.OfType<DiceRolledEvent>().Last().Results.Sum(), Charge(eng, box), "three dice: the sum");
            eng.TestRollDice(1, 6); Settle(eng);
            Assert.Equal(2, eng.Log.OfType<TriggerPlacedEvent>().Count(), "an opponent's roll triggers nothing");
            Finish(eng);
        }
        Run(E10Ablation.None); Fails(() => Run(E10Ablation.NoEventAmount), "ablation: the result isn't on the trigger");
    }

    /// <summary>An event that supplies no amount or no object: refused by name wherever the reference stands, in every version (it used to load and do 1
    /// or nothing). A trigger's addMana refuses the fields it would ignore.</summary>
    [MtgTest]
    public static void Test_E10_MissingReferences_Refused()
    {
        void No(string ability, string part, string version = V)
        {
            string card = Perm("e10_no", "Enchantment", ability), json = "{\"schemaVersion\":\"" + version + "\",\"cards\":[" + card + "]}";
            var d = DslLoader.LoadFromJson(json).Get("e10_no");
            Assert.True(!d.Supported && d.UnsupportedReason!.Contains(part), $"refused naming '{part}': {d.UnsupportedReason ?? "loaded"}");
            var o = new ManifestOracle(DslCapabilities.ToJson()).Check(card, version);
            Assert.True(!o.Supported, "the oracle refuses it too: " + ability);
        }
        const string enters = "\"on\":\"entersBattlefield\",\"source\":{\"self\":true}", upkeep = "\"on\":\"upkeep\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}";
        foreach (var v in new[] { V, "0.41", "0.35" })
        {
            No(Trig(enters, DrawMuch), "supplies no amount", v);
            No(Trig(upkeep, DrawMuch), "supplies no amount", v);
            No(Trig(enters, CounterOnIt), "triggerObject", v);
            No(Trig(upkeep, CounterOnIt), "triggerObject", v);
        }
        No(Trig("\"on\":\"attacks\",\"source\":" + Mine, Counters("p1p1", Much, It)), "'attacks' supplies no amount");
        No(Trig("\"on\":\"attacks\",\"source\":{\"self\":true}", "{\"node\":\"addMana\",\"color\":\"R\",\"target\":" + Player + ",\"spendOnly\":{\"cast\":{\"of\":\"spell\",\"types\":[\"Creature\"]}}}"), "spendOnly");
    }

    /// <summary>106.3, 603.2: "add {R}" from an attack trigger adds it (it used to resolve and add nothing).</summary>
    [MtgTest]
    public static void Test_E10_AttackTrigger_AddsMana()
    {
        var eng = Setup(51005, 2, new[] { "e10_mana1" }, Array.Empty<string>());
        Attack(eng, 1, One(eng, "e10_mana1")); Settle(eng);
        Assert.Equal(1, eng.State.Players[0].Mana.Red, "one red mana in the pool");
        TestHelpers.PassUntil(eng, e => e.State.Step != TurnStep.DeclareAttackers);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "gone with the step");
        Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ row 1: Savage Ventmaw
    /// <summary>500.5, 514.2: Ventmaw's six mana stay through the steps and phases of the turn, are spent after mana that would be lost, pay in the
    /// second main phase, and are gone when the turn is over.</summary>
    [MtgTest]
    public static void Test_E10_KeptMana()
    {
        var eng = Setup(51006, 2, new[] { "savage_ventmaw" }, Array.Empty<string>(), "e10_ogre");
        HandCard(eng, "e10_ogre");
        Attack(eng, 1, One(eng, "savage_ventmaw")); Settle(eng);
        Assert.Equal(6, eng.State.Players[0].Mana.Total, "{R}{R}{R}{G}{G}{G}");
        Combat(eng);
        Assert.Equal(TurnStep.Main2, eng.State.Step, "second main phase");
        Assert.True(eng.State.Players[0].Mana.Total == 6 && eng.State.Players[0].Mana.Tagged.Length == 2, "all six are still there");
        TestHelpers.Cast(eng, 0, HandCard(eng, "e10_ogre")); Settle(eng);
        Assert.True(Each(eng, "e10_ogre").Count == 1 && eng.State.Players[0].Mana.Total == 4, "two of them paid for the Ogre");
        int turn = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.End);
        Assert.Equal(4, eng.State.Players[0].Mana.Total, "still there in the end step");
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "until end of turn: gone");
        Finish(eng);
    }

    /// <summary>106.4: ordinary mana beside it is lost as always, and is spent first.</summary>
    [MtgTest]
    public static void Test_E10_KeptMana_PlainManaFirst()
    {
        var pool = ManaPool.Empty.Add(ManaColor.Red, 1).AddTagged(new ManaPile(ManaColor.Red, 2, "x", -1, Kept: true));
        var paid = pool.TryPay(ManaCost.Parse("{R}"))!;
        Assert.True(paid.Red == 0 && paid.Tagged[0].Count == 2, "the mana that would be lost pays first");
        Assert.True(pool.AtStepEnd().Total == 2 && pool.AtStepEnd().Red == 0, "a step ends: only the kept mana stays");
    }

    // ------------------------------------------------------------------------------------------------ rows 2 and 3: Component Pouch, Vexing Puzzlebox
    /// <summary>706.3a: 1-9 one component counter, 10-20 two; the counter is spent for two mana of different colours.</summary>
    [MtgTest]
    public static void Test_E10_ComponentPouch()
    {
        foreach (var (roll, n) in new[] { (1, 1), (9, 1), (10, 2), (20, 2) })
        {
            var eng = Setup(51007, 2, new[] { "component_pouch" }, Array.Empty<string>());
            int pouch = One(eng, "component_pouch");
            Assert.True(!Act(eng, pouch, 0).Ok, "no counter: no mana");
            NextRoll(eng, 20, roll); Ok(Act(eng, pouch, 1)); Settle(eng);
            Assert.Equal(n, Charge(eng, pouch, "component"), $"rolled {roll}");
            Finish(eng);
        }
        var e2 = Setup(51008, 2, new[] { "component_pouch" }, Array.Empty<string>());
        int p2 = One(e2, "component_pouch");
        e2.TestSetCounters(p2, 1, "component");
        int before = e2.State.Players[0].Mana.Total;
        Ok(Act(e2, p2, 0));
        var q = e2.Pending as ManaChoiceRequest ?? throw new Exception("the two colours are asked");
        Assert.Equal(10, q.Combinations!.Value.Length, "ten pairs of different colours");
        Ok(e2.SubmitDecision(new ManaChoiceResponse(q.RequestId, 0, 0)));
        Assert.True(e2.State.Players[0].Mana.Total == before + 2 && Charge(e2, p2, "component") == 0, "two mana, no stack");
        Finish(e2);
    }

    /// <summary>605.1a, 605.3b (Wizards ruling 2022-06-10): the Puzzlebox's first ability is a mana ability although it rolls: no stack, nobody can
    /// respond. Its own roll triggers the counters, which wait for the next priority (603.3).</summary>
    [MtgTest]
    public static void Test_E10_Puzzlebox_ManaAbilityRolls()
    {
        var eng = Setup(51009, 2, new[] { "vexing_puzzlebox" }, Array.Empty<string>());
        int box = One(eng, "vexing_puzzlebox"), mana = eng.State.Players[0].Mana.Total;
        Assert.True(eng.AbilityIsManaForTest(box, 0) == true && eng.AbilityIsManaForTest(box, 1) == false, "the first is a mana ability, the search is not");
        NextRoll(eng, 20, 16);
        Ok(Act(eng, box, 0));
        var q = (ManaChoiceRequest)eng.Pending!;
        Assert.True(eng.State.Stack.IsEmpty && !eng.Log.OfType<DiceRolledEvent>().Any(), "nothing on the stack; no die before the ability resolves");
        Ok(eng.SubmitDecision(new ManaChoiceResponse(q.RequestId, 0, 1)));
        Assert.True(eng.State.Players[0].Mana.Total == mana + 1 && eng.Log.OfType<DiceRolledEvent>().Count() == 1, "the mana and the roll, at once");
        Assert.True(Charge(eng, box) == 0 && eng.State.Stack.Length == 1, "the counters wait on the stack");
        Settle(eng);
        Assert.Equal(16, Charge(eng, box), "the result");
        Finish(eng);
    }

    /// <summary>601.2g, 605.3a, I24: usable while paying for a spell. Planning, pricing and previews never roll; the roll happens as the source is used,
    /// and the counters are put on after the spell is cast (603.3).</summary>
    [MtgTest]
    public static void Test_E10_Puzzlebox_WhilePayingForASpell()
    {
        var eng = Setup(51010, 2, new[] { "vexing_puzzlebox" }, Array.Empty<string>(), "e10_gadget");
        HandCard(eng, "e10_gadget");
        int turn = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        foreach (var l in eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau").ToList()) eng.TestMoveObject(l, Zone.Graveyard);
        int box = One(eng, "vexing_puzzlebox"), h = HandCard(eng, "e10_gadget");
        var rng = eng.State.Rng;
        var pr = (PriorityActionRequest)eng.Pending!;
        Assert.True(pr.Available.Any(a => a.Type == PriorityActionType.CastSpell && a.CardObjectId == h && a.Affordable), "the Puzzlebox makes the spell affordable");
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, h)));
        var ms = eng.Pending as ManaSourcesRequest ?? throw new Exception("asks for sources, got " + eng.Pending?.GetType().Name);
        Assert.True(ms.Options.Any(o => o.ObjectId == box) && !eng.Log.OfType<DiceRolledEvent>().Any() && rng.Equals(eng.State.Rng), "offered, and nothing rolled yet");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        Assert.Equal(1, eng.Log.OfType<DiceRolledEvent>().Count(), "one roll");
        int cast = eng.Log.ToList().FindIndex(e => e is SpellCastEvent c && c.DefinitionId == "e10_gadget"), placed = eng.Log.ToList().FindIndex(e => e is TriggerPlacedEvent t && t.DefinitionId == "vexing_puzzlebox");
        Assert.True(cast >= 0 && placed > cast, "the trigger goes on the stack after the spell is cast");
        Settle(eng);
        Assert.True(Each(eng, "e10_gadget").Count == 1 && Charge(eng, box) == eng.Log.OfType<DiceRolledEvent>().Single().Results[0], "the spell and the counters");
        Finish(eng);
    }

    /// <summary>118.3, 701.23: 100 charge counters: an artifact card from the library onto the battlefield; 99 aren't enough.</summary>
    [MtgTest]
    public static void Test_E10_Puzzlebox_Search()
    {
        var eng = Setup(51011, 2, new[] { "vexing_puzzlebox" }, Array.Empty<string>(), "e10_gadget");
        int box = One(eng, "vexing_puzzlebox"), n = eng.State.Battlefield.Length;
        eng.TestSetCounters(box, 99, "charge");
        Assert.True(!Act(eng, box, 1).Ok, "99 counters: no");
        eng.TestSetCounters(box, 100, "charge");
        Ok(Act(eng, box, 1)); Settle(eng);
        Assert.True(Charge(eng, box) == 0 && eng.State.Battlefield.Length == n + 1, "an artifact came in");
        Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ row 4: Sword of Hours
    /// <summary>701.10e, 706.2 (Wizards rulings 2021-07-23): the result must be greater than the damage dealt, equal isn't; 12 always counts; no
    /// counters stay no counters.</summary>
    [MtgTest]
    public static void Test_E10_SwordOfHours_RollAgainstDamage()
    {
        void Run(string who, int start, int roll, int end)
        {
            var eng = Setup(51012, 2, new[] { "e10_sword", who }, Array.Empty<string>());
            int c = One(eng, who);
            Equip(eng, One(eng, "e10_sword"), c);
            var dar = TestHelpers.PassToDeclare(eng, 0);
            Attack(eng, 1, c); Settle(eng);
            Assert.Equal(1, O(eng, c).PlusOneCounters, "attacks: one counter");
            eng.TestSetCounters(c, start); NextRoll(eng, 12, roll);
            Combat(eng); Settle(eng);
            Assert.Equal(end, O(eng, c).PlusOneCounters, $"{who} with {start} counters rolled {roll}");
            Finish(eng);
        }
        Run("e10_two", 3, 6, 6);   // 5 damage, rolled 6: doubled
        Run("e10_two", 3, 5, 3);   // equal: not greater
        Run("e10_two", 3, 1, 3);
        Run("e10_two", 13, 12, 26); // 15 damage: a 12 still doubles
        Run("e10_two", 0, 12, 0);
    }

    /// <summary>510.4, 603.2: double strike: two triggers, each with its own damage. 400.7: a creature that died isn't doubled, the die is still rolled.
    /// Damage split between creatures and players is one amount (agreed with the user 2026-12-23).</summary>
    [MtgTest]
    public static void Test_E10_SwordOfHours_DoubleStrike_Died_Split()
    {
        var eng = Setup(51013, 2, new[] { "e10_sword", "e10_twice" }, Array.Empty<string>());
        int c = One(eng, "e10_twice");
        Equip(eng, One(eng, "e10_sword"), c);
        Attack(eng, 1, c); Settle(eng);
        eng.TestDiceResultModifier = 100; // every roll doubles
        Combat(eng); Settle(eng);
        Assert.Equal(4, O(eng, c).PlusOneCounters, "1, doubled twice");
        Assert.Equal("2,3", string.Join(",", eng.Log.OfType<TriggerQueuedEvent>().Select(t => t.Trigger.Pump?.EventAmount).Where(x => x != null)), "2 damage, then 3 with the new counter");
        Finish(eng);

        var e2 = Setup(51014, 2, new[] { "e10_sword", "e10_two" }, new[] { "e10_three" });
        int c2 = One(e2, "e10_two");
        Equip(e2, One(e2, "e10_sword"), c2);
        Attack(e2, 1, c2); Settle(e2);
        Combat(e2, (One(e2, "e10_three", 1), c2)); Settle(e2);
        Assert.True(!e2.State.Objects.ContainsKey(c2) && e2.Log.OfType<DiceRolledEvent>().Count() == 1, "it died; the die was rolled, nothing else");
        Finish(e2);

        var e3 = Setup(51015, 2, new[] { "e10_sword", "e10_three" }, new[] { "e10_two", "e10_dwarf" });
        int c3 = One(e3, "e10_three");
        Equip(e3, One(e3, "e10_sword"), c3);
        Attack(e3, 1, c3); Settle(e3);
        Combat(e3, (One(e3, "e10_two", 1), c3), (One(e3, "e10_dwarf", 1), c3)); Settle(e3);
        Assert.Equal(4, e3.Log.OfType<TriggerQueuedEvent>().Select(t => t.Trigger.Pump?.EventAmount).Single(x => x != null)!.Value, "2 and 2 damage to two blockers: one roll against 4");
        Finish(e3);
    }

    // ------------------------------------------------------------------------------------------------ row 5: Three Tree City
    /// <summary>605.3b, 608.2h, 106.4: mana of one colour for each creature of the chosen type you control; none: no mana and no question; the plan for a
    /// spell counts it too.</summary>
    [MtgTest]
    public static void Test_E10_ThreeTreeCity()
    {
        void Run(string want, int n)
        {
            string? was = TestHelpers.EntryWant;
            try
            {
                TestHelpers.EntryWant = want;
                var eng = Setup(51016, 2, new[] { "e10_dwarf", "e10_dwarf", "e10_dwarf2", "e10_two" }, new[] { "e10_dwarf" }, "e10_city");
                int land = HandCard(eng, "e10_city");
                eng.TestMoveObject(land, Zone.Battlefield); TestHelpers.AutoHandleNonPriority(eng);
                int city = Each(eng, "e10_city")[^1], mana = eng.State.Players[0].Mana.Total;
                Assert.Equal(want, O(eng, city).ChosenType, "chosen as it entered");
                Ok(Act(eng, city, 0));
                if (n > 0)
                {
                    var q = eng.Pending as ManaChoiceRequest ?? throw new Exception("the colour is asked");
                    Assert.True(q.Options.Length == 5 && q.Amount == n, $"{n} mana of one colour");
                    Ok(eng.SubmitDecision(new ManaChoiceResponse(q.RequestId, 0, 1)));
                }
                Assert.True(eng.Pending is PriorityActionRequest && eng.State.Players[0].Mana.Total == mana + n, $"{n} mana for {want}, no more questions");
                Finish(eng);
            }
            finally { TestHelpers.EntryWant = was; }
        }
        Run("Dwarf", 3); Run("Elf", 0);
    }

    /// <summary>605.3b, 601.2g: a counted amount is worked out while a payment is planned: three Dwarves, so the City pays the rest of {4}{R}. Ablation: planned
    /// as no mana, the spell isn't offered.</summary>
    [MtgTest]
    public static void Test_E10_ThreeTreeCity_PlannedForASpell()
    {
        void Run(E10Ablation a)
        {
            string? was = TestHelpers.EntryWant;
            try
            {
                TestHelpers.EntryWant = "Dwarf";
                var eng = Setup(51027, 2, new[] { "e10_dwarf", "e10_dwarf", "e10_dwarf2" }, Array.Empty<string>(), "e10_city", "e10_giant");
                eng.TestMoveObject(HandCard(eng, "e10_city"), Zone.Battlefield); TestHelpers.AutoHandleNonPriority(eng);
                int city = Each(eng, "e10_city")[^1], h = HandCard(eng, "e10_giant");
                foreach (var l in eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && x != city && !O(eng, x).Tapped && O(eng, x).DefinitionId is "plateau" or "e10_city" && x != city).ToList()) eng.TestFact(new ObjectTappedEvent(0, l, true));
                eng.TestE10Ablation = a;
                Assert.Equal(2, eng.State.Players[0].Mana.Total, "setup: {W}{W} in the pool, no untapped land but the City");
                var pr = (PriorityActionRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, h)));
                var ms = eng.Pending as ManaSourcesRequest ?? throw new Exception("sources are asked, got " + eng.Pending?.GetType().Name);
                Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
                if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
                Settle(eng);
                Assert.True(Each(eng, "e10_giant").Count == 1 && O(eng, city).Tapped, "cast with the City's three mana and the pool's two");
                Finish(eng);
            }
            finally { TestHelpers.EntryWant = was; }
        }
        Run(E10Ablation.None);
        Fails(() => Run(E10Ablation.NoPlannedCount), "ablation: the amount isn't counted while planning");
    }

    // ------------------------------------------------------------------------------------------------ row 6: Arena of Glory
    /// <summary>701.43a-b, 502.3: exerted, it stays tapped in its controller's next untap step and untaps in the one after; exerted twice is still one
    /// step. The logged event names what stayed (I3, I4).</summary>
    [MtgTest]
    public static void Test_E10_Exert_NextUntapStepOnly()
    {
        void Run(int times, E10Ablation a)
        {
            var eng = Setup(51017, 2, new[] { "e10_two" }, Array.Empty<string>(), "arena_of_glory");
            eng.TestE10Ablation = a;
            int arena = Put(eng, "arena_of_glory");
            Untapped(eng, arena);
            Ok(Act(eng, arena, 0));
            Assert.True(O(eng, arena).Tapped && eng.Log.OfType<PermanentExertedEvent>().Count() == 1, "tapped and exerted");
            if (times == 2) { eng.TestFact(new ObjectTappedEvent(0, arena, false)); Untapped(eng, arena); Ok(Act(eng, arena, 0)); }
            int t = eng.State.TurnNumber;
            NextUpkeep(eng, 0);
            Assert.True(O(eng, arena).Tapped, "your next untap step: it stays tapped");
            var u = eng.Log.OfType<UntapAllEvent>().Last(x => x.PlayerIndex == 0);
            Assert.True(u.StayedTapped is { } st && st.SequenceEqual(new[] { arena }) && !u.Untapped!.Value.Contains(arena), "the event says so");
            Assert.True(eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && x != arena).All(x => !O(eng, x).Tapped), "the rest untapped");
            NextUpkeep(eng, 0);
            Assert.True(!O(eng, arena).Tapped, "the untap step after that: it untaps");
            Finish(eng);
        }
        Run(1, E10Ablation.None); Run(2, E10Ablation.None);
        Fails(() => Run(1, E10Ablation.ExertIgnored), "ablation: exert does nothing");
    }
    private static void Untapped(GameEngine eng, int id)
    {
        if (O(eng, id).Tapped) eng.TestFact(new ObjectTappedEvent(0, id, false));
        if (eng.State.Players[0].Mana.Red == 0) eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 1));
    }
    private static void GiveTo(GameEngine eng, int id, int player)
        => eng.TestCreateEffect((eid, seq) => new ContinuousEffectEntry(eid, id, O(eng, id).DefinitionId, "setController", 0, 0, "target", "indefinite", null, false, seq,
            Origin: "resolution", AffectedIds: ImmutableArray.Create(id), ControllerPlayer: player, CreatedTurn: eng.State.TurnNumber));
    private static void NextUpkeep(GameEngine eng, int player)
    {
        int turn = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn && e.State.ActivePlayer == player && e.State.Step == TurnStep.Upkeep);
    }

    /// <summary>701.43a, 502.3, I23: "your next untap step": under another player's control it untaps in theirs. Any permanent whose control changed
    /// untaps with its new controller, not its old one (it used to follow the stored one).</summary>
    [MtgTest]
    public static void Test_E10_UntapStep_FollowsControl()
    {
        void Run(E10Ablation a)
        {
            var eng = Setup(51018, 2, new[] { "e10_two" }, Array.Empty<string>(), "arena_of_glory");
            eng.TestE10Ablation = a;
            int arena = Put(eng, "arena_of_glory"), two = One(eng, "e10_two");
            Untapped(eng, arena); Ok(Act(eng, arena, 0));
            foreach (var id in new[] { arena, two }) GiveTo(eng, id, 1);
            eng.TestFact(new ObjectTappedEvent(0, two, true));
            NextUpkeep(eng, 1);
            Assert.True(!O(eng, arena).Tapped && !O(eng, two).Tapped, "both untap in their controller's untap step");
            eng.TestFact(new ObjectTappedEvent(0, two, true));
            NextUpkeep(eng, 0);
            Assert.True(O(eng, two).Tapped, "and not in their owner's");
            Assert.Equal(0, O(eng, arena).ExertedBy, "player 0's next untap step is over");
            Finish(eng);
        }
        Run(E10Ablation.None);
        Fails(() => Run(E10Ablation.UntapStoredController), "ablation: the stored controller untaps them");
        Fails(() => Run(E10Ablation.ExertEveryPlayer), "ablation: exert counts for every player");
    }

    /// <summary>106.6 (Wizards ruling 2024-06-07): each creature spell Arena of Glory's mana helped pay for gains haste, also when the two mana pay for two
    /// spells; an artifact doesn't.</summary>
    [MtgTest]
    public static void Test_E10_ArenaOfGlory_Haste()
    {
        var eng = Setup(51019, 2, Array.Empty<string>(), Array.Empty<string>(), "arena_of_glory", "e10_ogre", "e10_gadget");
        int arena = Put(eng, "arena_of_glory");
        Untapped(eng, arena); Ok(Act(eng, arena, 0));
        TestHelpers.Cast(eng, 0, HandCard(eng, "e10_ogre")); Settle(eng);
        Assert.True(B1ProtectionTests.Has(eng, One(eng, "e10_ogre"), "haste"), "the creature has haste");
        Finish(eng);
    }

    /// <summary>106.6: the two mana spent on two spells: both creatures gain haste; spent on an artifact and a creature: the creature only.</summary>
    [MtgTest]
    public static void Test_E10_ArenaOfGlory_TwoSpells()
    {
        foreach (var first in new[] { "e10_one", "e10_gadget" })
        {
            var eng = Setup(51024, 2, Array.Empty<string>(), Array.Empty<string>(), "arena_of_glory", "e10_one", "e10_one", "e10_gadget");
            int arena = Put(eng, "arena_of_glory");
            Untapped(eng, arena); Ok(Act(eng, arena, 0));
            TestHelpers.Cast(eng, 0, HandCard(eng, first)); Settle(eng);
            TestHelpers.Cast(eng, 0, HandCard(eng, "e10_one")); Settle(eng);
            Assert.True(Each(eng, "e10_one").Count == (first == "e10_one" ? 2 : 1) && Each(eng, "e10_one").All(x => B1ProtectionTests.Has(eng, x, "haste")), "every creature it paid for");
            Assert.True(Each(eng, "e10_gadget").All(x => !B1ProtectionTests.Has(eng, x, "haste")), "not the artifact");
            Finish(eng);
        }
    }

    /// <summary>601.2g-h: mana already in the pool in a pile of its own (Arena of Glory's, Ventmaw's) still pays when lands are needed as well: the
    /// engine's own suggestion is accepted, and the creature gains haste.</summary>
    [MtgTest]
    public static void Test_E10_PilesPayBesideLands()
    {
        foreach (bool kept in new[] { false, true })
        {
            var eng = Setup(51024, 2, Array.Empty<string>(), Array.Empty<string>(), "e10_big", "arena_of_glory");
            int turn = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
            int arena = Put(eng, "arena_of_glory"), h = HandCard(eng, "e10_big");
            var pile = kept ? new ManaPile(ManaColor.Red, 2, "savage_ventmaw", -1, Kept: true) : new ManaPile(ManaColor.Red, 2, "arena_of_glory", 0);
            eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 2, pile));
            eng.TestFact(new ObjectTappedEvent(0, arena, true));
            var pr = (PriorityActionRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, h)));
            var ms = eng.Pending as ManaSourcesRequest ?? throw new Exception("asks for sources, got " + eng.Pending?.GetType().Name);
            Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
            if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
            Settle(eng);
            int big = One(eng, "e10_big");
            Assert.True(eng.State.Players[0].Mana.Total == 0 && B1ProtectionTests.Has(eng, big, "haste") == !kept, "cast with both; haste only from the Arena");
            Finish(eng);
        }
    }

    // ------------------------------------------------------------------------------------------------ row 7: Sphere of Safety
    /// <summary>508.1h: {X} for each attacker, X the defender's enchantments, itself included, and locked in as the attack is declared; two of them add
    /// up; the attacker's own enchantments don't count.</summary>
    [MtgTest]
    public static void Test_E10_SphereOfSafety()
    {
        void Run(string[] theirs, int perAttacker, int attackers)
        {
            var eng = Setup(51020, 2, new[] { "e10_two", "e10_two", "e10_aura" }, theirs);
            var dar = TestHelpers.PassToDeclare(eng, 0);
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray<AttackAssignment>.Empty)));
            dar = TestHelpers.PassToDeclare(eng, 0);
            for (int i = 0; i < 9; i++) eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.White, 1), keepQuestion: true);
            var atk = Each(eng, "e10_two").Take(attackers).Select(x => new AttackAssignment(x, 1)).ToImmutableArray();
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, atk)));
            var q = eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked: " + eng.Pending?.GetType().Name);
            Assert.Equal(perAttacker * attackers, q.Cost.Generic, $"{perAttacker} for each of {attackers}");
            Finish(eng);
        }
        Run(new[] { "sphere_of_safety" }, 1, 1);
        Run(new[] { "sphere_of_safety", "e10_aura", "e10_aura" }, 3, 2);
        Run(new[] { "sphere_of_safety", "sphere_of_safety" }, 4, 1);
    }

    /// <summary>508.1h: the cost is locked in as the attack is declared: an enchantment that leaves before it is paid changes nothing.</summary>
    [MtgTest]
    public static void Test_E10_SphereOfSafety_LockedIn()
    {
        var eng = Setup(51025, 2, new[] { "e10_two" }, new[] { "sphere_of_safety", "e10_aura" });
        var dar = TestHelpers.PassToDeclare(eng, 0);
        for (int i = 0; i < 3; i++) eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.White, 1), keepQuestion: true);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(One(eng, "e10_two"), 1)))));
        var q = eng.Pending as AttackCostRequest ?? throw new Exception("no attack cost asked");
        Assert.Equal(2, q.Cost.Generic, "two enchantments");
        int aura = One(eng, "e10_aura", 1), mana = eng.State.Players[0].Mana.Total;
        var gone = O(eng, aura) with { Zone = Zone.Graveyard };
        eng = eng.TestFork(eng.State with { Battlefield = eng.State.Battlefield.Remove(aura), Objects = eng.State.Objects.SetItem(aura, gone) });
        q = eng.Pending as AttackCostRequest ?? throw new Exception("still asked");
        Ok(eng.SubmitDecision(new AttackCostResponse(q.RequestId, 0, ImmutableArray<int>.Empty)));
        for (int i = 0; i < 5 && eng.Pending is ManaSourcesRequest ms; i++) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        Assert.Equal(mana - 2, eng.State.Players[0].Mana.Total, "still {2}");
    }

    // ------------------------------------------------------------------------------------------------ row 8: Duergar Mine-Captain
    /// <summary>107.6, 611.2c (Wizards rulings 2008-08-01): {Q} needs a tapped creature without summoning sickness; every attacking creature gets +1/+0,
    /// whoever controls it; the set is fixed as it resolves.</summary>
    [MtgTest]
    public static void Test_E10_MineCaptain()
    {
        var eng = Setup(51021, 2, new[] { "e10_captain", "e10_two", "e10_three" }, new[] { "e10_wall" });
        int cap = One(eng, "e10_captain"), two = One(eng, "e10_two"), three = One(eng, "e10_three");
        Assert.True(!Act(eng, cap, 0).Ok, "untapped: {Q} can't be paid");
        Attack(eng, 1, cap, two); Settle(eng);
        Ok(Act(eng, cap, 0)); Settle(eng);
        Assert.True(!O(eng, cap).Tapped, "untapped as a cost");
        int P(int id) => EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards);
        Assert.True(P(cap) == 3 && P(two) == 3 && P(three) == 3 && P(One(eng, "e10_wall", 1)) == 0, "the attackers, and only they (the 3/3 stays 3)");
        Assert.True(eng.State.ContinuousEffects.Last().AffectedIds!.Value.OrderBy(x => x).SequenceEqual(new[] { cap, two }.OrderBy(x => x)), "the set is fixed: a creature attacking later gets nothing (611.2c)");
        Finish(eng);
    }

    /// <summary>302.6: {Q} in the cost: not while the creature came under your control this turn, though it is tapped.</summary>
    [MtgTest]
    public static void Test_E10_MineCaptain_SummoningSick()
    {
        var eng = Setup(51026, 2, Array.Empty<string>(), Array.Empty<string>(), "e10_captain");
        int cap = Put(eng, "e10_captain");
        eng.TestFact(new ObjectTappedEvent(0, cap, true));
        var r = Act(eng, cap, 0);
        Assert.True(!r.Ok && r.Rejection!.Reason.Contains("302.6", StringComparison.Ordinal), "summoning sick: " + r.Rejection?.Reason);
        Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ row 9: Balin, Loremaster
    /// <summary>701.9a, 608.2c-d: the whole hand as one event; the draw and the damage read how many; the story is checked as that part resolves; declined
    /// or empty-handed: X is 0, no draw and no damage event.</summary>
    [MtgTest]
    public static void Test_E10_Balin()
    {
        void Run(bool story, bool use, bool empty, E10Ablation a = E10Ablation.None)
        {
            var eng = Setup(51022, 3, new[] { "e10_dicer" }, Array.Empty<string>(), "e10_balin");
            eng.TestE10Ablation = a;
            if (story) eng.TestGiveStory(0);
            int b = HandCard(eng, "e10_balin");
            foreach (var h in eng.State.Players[0].Hand.Where(x => x != b).Skip(empty ? 0 : 3).ToList()) eng.TestMoveObject(h, Zone.Library);
            int x = eng.State.Players[0].Hand.Length - 1, l1 = eng.State.Players[1].Life, l2 = eng.State.Players[2].Life, log = eng.Log.Count, yard = eng.State.Players[0].Graveyard.Length;
            var asked = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = use;
            try { TestHelpers.Cast(eng, 0, b); Settle(eng); } finally { TestHelpers.AutoOptionalUse = asked; }
            var since = eng.Log.Skip(log).ToList();
            int n = use ? x : 0;
            Assert.Equal(yard + n, eng.State.Players[0].Graveyard.Length, "discarded");
            Assert.Equal(n, since.OfType<CardDrawnEvent>().Count(), "that many drawn");
            Assert.Equal(story ? n : 0, l1 - eng.State.Players[1].Life, "damage only with the story");
            Assert.Equal(story ? n : 0, l2 - eng.State.Players[2].Life, "each opponent");
            if (!story || n == 0) Assert.True(!since.OfType<DamageDealtEvent>().Any(), "no damage event");
            Assert.True(!empty || x == 0, "setup: an empty hand");
            Finish(eng);
        }
        Run(true, true, false); Run(false, true, false); Run(true, false, false); Run(true, true, true);
    }

    /// <summary>603.2: another Dwarf entering triggers it too, a creature that is no Dwarf doesn't.</summary>
    [MtgTest]
    public static void Test_E10_Balin_AnotherDwarf()
    {
        var eng = Setup(51023, 2, new[] { "e10_balin" }, Array.Empty<string>(), "e10_dwarf", "e10_two");
        int T() => eng.Log.OfType<TriggerPlacedEvent>().Count(t => t.DefinitionId == "e10_balin");
        int was = T();
        TestHelpers.Cast(eng, 0, HandCard(eng, "e10_two")); Settle(eng);
        Assert.Equal(was, T(), "no Dwarf");
        TestHelpers.Cast(eng, 0, HandCard(eng, "e10_dwarf")); Settle(eng);
        Assert.Equal(was + 1, T(), "a Dwarf");
        Finish(eng);
    }

    // ------------------------------------------------------------------------------------------------ the loader and the manifest
    [MtgTest]
    public static void Test_E10_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        var bad = new List<string>(); int cells = 0;
        foreach (var f in new[] { "savage-ventmaw", "component-pouch", "vexing-puzzlebox", "sword-of-hours", "three-tree-city", "arena-of-glory", "sphere-of-safety", "duergar-mine-captain", "balin" })
            BatchE9bTests.Mutate(Shape(f), (card, what) =>
            {
                if (f == "vexing-puzzlebox" && what.StartsWith("of \"any\" -> \"permanent\"", StringComparison.Ordinal)) return; // before E10: the manifest doesn't say that rollsDice takes no permanent as its source
                foreach (var v in what == "whole" ? new[] { "0.41", V } : new[] { V })
                {
                    cells++;
                    var o = oracle.Check(card, v);
                    CardDefinition d;
                    try { d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(); }
                    catch (Exception ex) { bad.Add($"{f} {what} at {v}: the loader throws {ex.GetType().Name}"); continue; }
                    if (d.Supported != o.Supported) bad.Add($"{d.Id} {what} at {v}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
                    if (what == "whole" && f != "vexing-puzzlebox" && d.Supported != (v == V)) bad.Add($"{d.Id} at {v}: {(d.Supported ? "supported" : d.UnsupportedReason)}");
                }
            });
        Assert.True(cells > 100, "cells " + cells);
        Assert.True(bad.Count == 0, $"{bad.Count} of {cells}: " + string.Join("\n | ", bad.Take(130)));
    }

    [MtgTest]
    public static void Test_E10_SacrificedSource_RollsWhilePaying()
    {
        var eng = Setup(51010, 2, new[] { "e10_sacroll", "e10_dicer" }, Array.Empty<string>(), "e10_gadget");
        HandCard(eng, "e10_gadget");
        int turn = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > turn && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
        foreach (var l in eng.State.Battlefield.Where(x => O(eng, x).ControllerIndex == 0 && O(eng, x).DefinitionId == "plateau").ToList()) eng.TestMoveObject(l, Zone.Graveyard);
        int h = HandCard(eng, "e10_gadget");
        var pr = (PriorityActionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, h)));
        var ms = eng.Pending as ManaSourcesRequest ?? throw new Exception("asks for sources, got " + eng.Pending?.GetType().Name);
        Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested)));
        if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        Settle(eng);
        Assert.Equal(1, Each(eng, "e10_gadget").Count, "cast");
        Assert.Equal(1, eng.Log.OfType<DiceRolledEvent>().Count(), "the die is rolled (605.3b)");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E10_OneOrMore_OncePerPlayerHit()
    {
        var eng = Setup(51003, 3, new[] { "e10_all", "e10_two", "e10_three" }, Array.Empty<string>());
        var dar = TestHelpers.PassToDeclare(eng, 0);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray<AttackAssignment>.Empty)));
        dar = TestHelpers.PassToDeclare(eng, 0);
        int hand = Hand(eng);
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(One(eng, "e10_two"), 1), new AttackAssignment(One(eng, "e10_three"), 2)))));
        Combat(eng); Settle(eng);
        Assert.Equal(2, eng.Log.OfType<TriggerPlacedEvent>().Count(t => t.DefinitionId == "e10_all"), "one trigger for each player hit (603.2c)");
        Assert.Equal(hand + 5, Hand(eng), "2 cards and 3 cards");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E10_SacrificedSource_RollsAtPriority()
    {
        var eng = Setup(51010, 2, new[] { "e10_sacroll", "e10_dicer" }, Array.Empty<string>());
        Ok(Act(eng, One(eng, "e10_sacroll"), 0)); Settle(eng);
        Assert.Equal(1, eng.Log.OfType<DiceRolledEvent>().Count(), "rolled");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E10_KeptMana_VentmawLeaves()
    {
        var eng = Setup(51006, 2, new[] { "savage_ventmaw" }, Array.Empty<string>(), "e10_ogre");
        int v = One(eng, "savage_ventmaw");
        Attack(eng, 1, v); Settle(eng);
        eng.TestMoveObject(v, Zone.Graveyard);
        eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Blue, 3));
        TestHelpers.PassUntil(eng, e => e.State.Step == TurnStep.Main2);
        Assert.True(eng.State.Players[0].Mana.Total == 6 && eng.State.Players[0].Mana.Blue == 0, "the six stay without Ventmaw (ruling 2015-02-25), the blue is lost");
        Finish(eng);
    }
    [MtgTest]
    public static void Test_E10_Exert_UntappedBeforeTheStep()
    {
        var eng = Setup(51017, 2, new[] { "e10_two" }, Array.Empty<string>(), "arena_of_glory");
        int arena = Put(eng, "arena_of_glory");
        Untapped(eng, arena); Ok(Act(eng, arena, 0));
        eng.TestFact(new ObjectTappedEvent(0, arena, false));
        NextUpkeep(eng, 0);
        Assert.True(!O(eng, arena).Tapped && O(eng, arena).ExertedBy == 0, "the effect ends without doing anything (ruling 2024-06-07)");
        eng.TestFact(new ObjectTappedEvent(0, arena, true)); NextUpkeep(eng, 0);
        Assert.True(!O(eng, arena).Tapped, "the untap step after that untaps it");
        Finish(eng);
    }
}
