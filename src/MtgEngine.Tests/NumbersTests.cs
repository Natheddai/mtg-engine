using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.PlaneswalkerTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>D120 (ruling ENGINE-2026-12-31-numbers-never-flip): every game number is exact up to one billion, either way, and held there; none turns over to the other sign.
/// Every scenario ends with ValidateState and replay (Done); Holds also runs it with the old 32-bit arithmetic, where it must fail.</summary>
public static class NumbersTests
{
    private const int M = 1_000_000_000;
    private const string Mine = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}", Tgt = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", AnyT = "{\"of\":\"any\",\"mode\":\"target\"}",
        Me = "{\"of\":\"player\",\"controller\":\"you\"}", Foes = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}";
    private static string Spell(string id, string targets, params string[] effects) => C(id, "Instant", "{0}", ",\"colors\":[\"R\"],\"spell\":{\"targets\":\"" + targets + "\",\"effects\":[" + string.Join(",", effects) + "]}");
    private static string Gains(string n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + Me + "}";
    private static string Loses(string n) => "{\"node\":\"loseLife\",\"amount\":" + n + ",\"target\":" + Foes + "}";
    private static string Pump(int p, int t) => "{\"node\":\"pump\",\"power\":" + p + ",\"toughness\":" + t + ",\"target\":" + Tgt + ",\"duration\":\"untilEndOfTurn\"}";
    private static string Count(string kind, string more, int times = 1) => "{\"kind\":\"" + kind + "\"" + more + ",\"of\":" + Mine + (times == 1 ? "" : ",\"times\":" + times) + "}";
    private static readonly string TotalPower = Count("total", ",\"stat\":\"power\""), Greatest = Count("greatest", ",\"stat\":\"power\"");
    private static string Doubles(string id) => C(id, "Enchantment", "{0}", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"lifeGain\",\"scope\":\"you\"},\"instead\":{\"node\":\"gainLife\",\"mode\":\"double\"},\"duration\":\"indefinite\"}]");
    private static readonly string[] Cards =
    {
        Spell("n_gain3", "none", Gains("3")), Spell("n_gain", "none", Gains("" + M)), Spell("n_drain", "none", Loses("" + int.MaxValue)), Spell("n_lose3", "none", Loses("3")),
        Spell("n_hit3", "targetAny", "{\"node\":\"damage\",\"amount\":3,\"target\":" + AnyT + "}"), Spell("n_hitmost", "targetAny", "{\"node\":\"damage\",\"amount\":" + Greatest + ",\"target\":" + AnyT + "}"),
        Spell("n_hitall", "targetAny", "{\"node\":\"damage\",\"amount\":" + TotalPower + ",\"target\":" + AnyT + "}"), Spell("n_gainall", "none", Gains(TotalPower)), Spell("n_gaincount", "none", Gains(Count("count", "", M))),
        Spell("n_up", "targetCreature", Pump(3, 3)), Spell("n_upmost", "targetCreature", Pump(M, M)), Spell("n_down", "targetCreature", Pump(-M, 0)), Spell("n_down3", "targetCreature", Pump(-3, 0)),
        Spell("n_grow", "targetCreature", "{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":3,\"target\":" + Tgt + "}"),
        Spell("n_growall", "targetCreature", "{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":" + TotalPower + ",\"target\":" + Tgt + "}"),
        C("n_box", "Artifact", "{0}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"addCounters\",\"kind\":\"charge\",\"count\":3,\"target\":{\"self\":true}}]}]"),
        C("n_box4", "Artifact", "{0}", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{4}\"}],\"effects\":[{\"node\":\"addCounters\",\"kind\":\"charge\",\"count\":3,\"target\":{\"self\":true}}]}]"),
        Doubles("n_twice"), C("n_ds", "Creature", "{0}", Body("Dwarf", 1, 5, ",\"keywords\":[\"double_strike\"]")), C("n_link", "Creature", "{0}", Body("Bat", 1, 1, ",\"keywords\":[\"lifelink\"],\"colors\":[\"R\"]")),
        C("n_cmd", "Creature", "{0}", ",\"supertypes\":[\"Legendary\"]" + Body("Ogre", 1, 1)),
    };
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = Db2().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { AuraTests.Shape("e10-sword-of-hours"), AuraTests.Shape("e9b-karns-bastion").Replace("\"karns_bastion\"", "\"e9_bastion\"").Replace("{4}", "{0}").Replace("\"types\":[\"Land\"]", "\"manaCost\":\"{0}\",\"types\":[\"Artifact\"]"), "{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", Cards) + "]}" }.SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    /// <summary>Player 0's main phase; everything listed has been there since before this turn.</summary>
    private static GameEngine Table(int players, (int, string)[] perms, params string[] spells) { var eng = BoardOn(Db(), 120, new int[players], perms, spells); Rested(eng); return eng; }
    private static void Play(GameEngine eng, string id, int? target = null) { int h = Put(eng, 0, id, Zone.Hand); PassTo(eng, 0); TestHelpers.Cast(eng, 0, h, target); Ask(eng); }
    private static (int P, int T) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(O(eng, id), eng.State, eng.Cards);
    private static void Wrapping(Action run) { Numbers.TestWraps = true; try { run(); } finally { Numbers.TestWraps = false; } }
    /// <summary>The scenario holds, and fails with the arithmetic from before D120.</summary>
    private static void Holds(string what, Action run) { run(); Wrapping(() => B1ProtectionTests.Fails(run, "32-bit " + what)); }

    [MtgTest]
    public static void Test_Numbers_TheModule()
    {
        foreach (int s in new[] { 1, -1 })
        {
            Assert.Equal((s * (M - 1), s * M, s * M, s * M), (Numbers.Add(s * (M - 2), s), Numbers.Add(s * (M - 1), s), Numbers.Add(s * M, s), Numbers.Add(s * int.MaxValue, s * int.MaxValue)), "sums");
            Assert.Equal((s * M, s * M, s * 999_999_999), (Numbers.Times(s * 500_000_000, 2), Numbers.Times(s * int.MaxValue, int.MaxValue), Numbers.Times(s * 333_333_333, 3)), "products");
            Assert.Equal((s * M, s * (M - 1)), (Numbers.Subtract(s * M, -s), Numbers.Subtract(s * M, s)), "differences");
            Assert.Equal(s * (M - 1), Numbers.Sum(new[] { s * M, s * M, -s }), "held after each step");
        }
        Assert.Equal(Numbers.Min, Numbers.Times(int.MinValue, int.MaxValue), "the largest product"); Assert.Equal(2L * int.MaxValue, Numbers.Exact(new[] { int.MaxValue, int.MaxValue }), "for comparing only");
    }

    // ------------------------------------------------------------------ life (119.3, 704.5a)
    [MtgTest]
    public static void Test_Numbers_LifeGain()
    {
        foreach (var (from, to) in new[] { (M - 4, M - 1), (M - 3, M), (M - 1, M), (M, M) })
        { var eng = Table(2, Array.Empty<(int, string)>(), "n_gain3"); eng.TestSetLife(0, from); Play(eng, "n_gain3"); Assert.Equal(to, Life(eng, 0), $"{from} + 3"); Done(eng); }
        Holds("the reported game: 2,147,483,646 + 3", () => { var eng = Table(2, Array.Empty<(int, string)>(), "n_gain3"); eng.TestSetLife(0, int.MaxValue - 1); Play(eng, "n_gain3"); Assert.True(!eng.State.IsGameOver && Life(eng, 0) == M, "still playing (704.5a)"); Done(eng); });
        Holds("a billion three times", () => { var eng = Table(2, Array.Empty<(int, string)>(), "n_gain"); for (int i = 0; i < 3; i++) Play(eng, "n_gain"); Assert.Equal(M, Life(eng, 0), "held"); Done(eng); });
    }
    [MtgTest]
    public static void Test_Numbers_LifeLoss()
    {
        var one = Table(3, Array.Empty<(int, string)>(), "n_lose3"); one.TestSetLife(1, M); one.TestSetLife(2, M - 1); Play(one, "n_lose3"); Assert.Equal((M - 3, M - 4), (Life(one, 1), Life(one, 2)), "exact on the way down"); Done(one);
        Holds("the most a card can say, lost", () =>
        {
            var eng = Table(3, Array.Empty<(int, string)>(), "n_drain"); eng.TestSetLife(1, M); Play(eng, "n_drain");
            Assert.Equal((-M, -M), (Life(eng, 1), Life(eng, 2)), "held below"); Assert.True(!eng.State.Players[1].IsAlive && !eng.State.Players[2].IsAlive, "both lose (704.5a)"); Done(eng);
        });
    }
    /// <summary>120.3f: the lifelink creature's controller gains as much as it deals; the damage and the life are each held.</summary>
    [MtgTest]
    public static void Test_Numbers_Lifelink_CombatDamage() => Holds("lifelink", () =>
    {
        foreach (int counters in new[] { M - 2, M - 1, M })
        {
            var eng = Table(3, new[] { (0, "n_link") }); int c = One(eng, "n_link", 0); eng.TestSetCounters(c, counters); eng.TestSetLife(0, counters); eng.TestSetLife(1, M);
            int p = Math.Min(M, counters + 1); Assert.Equal((p, p), PT(eng, c), "1/1 with the counters"); Attacks(eng, 0, (c, 1)); AfterCombat(eng);
            Assert.Equal((M, M - p), (Life(eng, 0), Life(eng, 1)), $"{counters} counters"); Assert.Equal(p < M, eng.State.Players[1].IsAlive, "0 life loses"); Assert.Equal(p, eng.Log.OfType<DamageDealtEvent>().Single().LifeGained); Done(eng);
            eng = Table(2, new[] { (0, "n_link") }); c = One(eng, "n_link", 0); eng.TestSetCounters(c, M); eng.TestSetLife(0, int.MaxValue - 1); Attacks(eng, 0, (c, 1)); LeaveForced.Until(eng, e => e.State.IsGameOver); Assert.Equal((M, true), (Life(eng, 0), eng.State.Players[0].IsAlive), "the winner's life"); Done(eng);
        }
    });
    /// <summary>616.1: two doubling effects one on another, held at each. Not three: with a third order to choose, the resolving spell starts over (an older fault in the
    /// paused emission, found here; report 2026-12-31).</summary>
    [MtgTest]
    public static void Test_Numbers_Doubling_Stacked() => Holds("two doublers", () =>
    {
        foreach (var (doublers, start, life) in new[] { (1, 20, 26), (2, 20, 32), (1, M - 7, M - 1), (1, M - 6, M), (2, M - 13, M - 1), (2, M - 12, M), (2, M - 1, M), (2, M, M) })
        { var eng = Table(2, Enumerable.Repeat((0, "n_twice"), doublers).ToArray(), "n_gain3"); eng.TestSetLife(0, start); Play(eng, "n_gain3"); Assert.Equal(life, Life(eng, 0), $"{doublers} doublers from {start}"); Done(eng); }
        var big = Table(2, new[] { (0, "n_twice"), (0, "n_twice") }, "n_gain"); big.TestSetLife(0, 1); Play(big, "n_gain"); Assert.Equal(M, Life(big, 0), "four billion"); Done(big);
    });

    // ------------------------------------------------------------------ damage (120.3, 704.5g)
    [MtgTest]
    public static void Test_Numbers_DamageMarked()
    {
        void Hit(int marked) { var eng = Table(2, new[] { (1, "v_tough") }, "n_hit3"); int c = One(eng, "v_tough", 1); eng.TestMarkDamage(c, marked); Play(eng, "n_hit3", c); Assert.Equal((int)Math.Min(M, marked + 3L), O(eng, c).Damage, $"{marked} + 3"); Done(eng); }
        Hit(M - 4); Hit(M - 3); Hit(M - 1); Hit(M); Holds("damage marked", () => Hit(int.MaxValue - 1)); // indestructible, so it stays (702.12b)
        foreach (var (counters, marked, dies) in new[] { (M - 6, M - 4, true), (M - 5, M - 4, false), (M - 5, M - 3, true), (M, M - 3, true) }) // a 0/5 with the counters
        { var eng = Table(2, new[] { (1, "z_wall") }, "n_hit3"); int c = One(eng, "z_wall", 1); eng.TestSetCounters(c, counters); eng.TestMarkDamage(c, marked); Play(eng, "n_hit3", c); Assert.Equal(dies, !OnBf(eng, c), $"704.5g: {marked} + 3 on {counters} + 5"); Done(eng); }
    }
    /// <summary>"Damage equal to" the greatest power reads a number near the end; 614.1a, Torbran: 2 more from a red source. The schema has no doubling of damage.</summary>
    [MtgTest]
    public static void Test_Numbers_DamageEqualTo_AndMore()
    {
        void Run(int counters, int dealt, params string[] torbran)
        {
            var eng = Table(3, torbran.Append(Bear).Select(x => (0, x)).ToArray(), "n_hitmost"); eng.TestSetCounters(One(eng, Bear, 0), counters); eng.TestSetLife(1, M); Play(eng, "n_hitmost", 1);
            Assert.Equal((dealt, M - dealt), (eng.Log.OfType<DamageDealtEvent>().Single().Amount, Life(eng, 1)), $"{counters} counters, {torbran.Length} more"); Done(eng);
        }
        Run(M - 3, M - 1); Run(M - 5, M - 1, "torbran");
        Holds("greatest power", () => { Run(M - 2, M); Run(M, M); }); Holds("2 more damage", () => { Run(M - 4, M, "torbran"); Run(M - 3, M, "torbran"); Run(M, M, "torbran"); });
    }
    /// <summary>Adding up power over many creatures: the total for damage, life and counters.</summary>
    [MtgTest]
    public static void Test_Numbers_TotalPower() => Holds("total power", () =>
    {
        foreach (var (each, total) in new[] { (333_333_331, M - 1), (333_333_332, M), (M / 2, M), (M, M) })
        {
            GameEngine Three(string spell) { var e = Table(3, new[] { (0, Bear), (0, Bear), (0, Bear) }, spell); foreach (int b in All(e, Bear, 0)) e.TestSetCounters(b, each); e.TestSetLife(1, M); return e; }
            var eng = Three("n_hitall"); Play(eng, "n_hitall", 1); Assert.Equal(M - total, Life(eng, 1), $"damage from three of {each} + 2"); Done(eng);
            eng = Three("n_gainall"); eng.TestSetLife(0, 1); Play(eng, "n_gainall"); Assert.Equal(M, Life(eng, 0), "life"); Done(eng);
            eng = Three("n_growall"); int c = All(eng, Bear, 0)[0]; Play(eng, "n_growall", c); Assert.Equal(M, O(eng, c).PlusOneCounters, "counters"); Done(eng);
        }
    });
    /// <summary>903.10a: 21 from one commander still loses at any life; the total from each is held.</summary>
    [MtgTest]
    public static void Test_Numbers_CommanderDamage()
    {
        GameEngine Hit(int power)
        {
            var eng = BoardOn(Db(), 121, new int[3], Array.Empty<(int, string)>(), Array.Empty<string>(), new() { new() { "n_cmd" }, new(), new() });
            int hand = eng.State.Objects.Values.Single(o => o.Zone == Zone.Command && o.OwnerIndex == 0).Id; PassTo(eng, 0); TestHelpers.Cast(eng, 0, hand, action: PriorityActionType.CastSpell); Settle(eng);
            Rested(eng); int c = One(eng, "n_cmd", 0); eng.TestSetCounters(c, power - 1); eng.TestSetLife(1, M); Attacks(eng, 0, (c, 1)); AfterCombat(eng); return eng;
        }
        foreach (var (power, alive) in new[] { (20, true), (21, false), (M - 1, false), (M, false) })
        { var eng = Hit(power); Assert.Equal((alive, M - power, power), (eng.State.Players[1].IsAlive, Life(eng, 1), eng.State.Players[1].CommanderDamage!.Single().Amount), $"{power} damage"); Done(eng); }
        var last = Hit(20); var one = last.Log.OfType<DamageDealtEvent>().Single();
        Holds("commander damage", () => // the player has lost long before, so the total is folded from the events alone
        {
            var s = last.State; foreach (var (n, total) in new[] { (M - 21, M - 1), (1, M), (1, M), (M, M), (M, M) }) { s = EventApplier.Apply(s, one with { Amount = n }); Assert.Equal(total, s.Players[1].CommanderDamage!.Single().Amount, "commander damage"); }
            Assert.Equal(-M, s.Players[1].Life, "and the life");
        });
    }

    // ------------------------------------------------------------------ counters (122.1)
    /// <summary>701.34a gives one more of each kind: +1/+1, a named one, loyalty and poison together. 704.5c: ten or more poison still loses.</summary>
    [MtgTest]
    public static void Test_Numbers_Counters_Proliferate() => Holds("one more counter", () =>
    {
        foreach (var (n, more) in new[] { (9, 10), (M - 2, M - 1), (M - 1, M), (M, M) })
        {
            var eng = Table(3, new[] { (0, "e9_bastion"), (0, Bear), (0, "n_box"), (0, W3) }); int b = One(eng, Bear, 0), box = One(eng, "n_box", 0), w = One(eng, W3, 0);
            eng.TestSetCounters(b, n); eng.TestSetCounters(box, n, "charge"); Set(eng, w, n); eng.TestSetPoison((1, 9)); PassTo(eng, 0);
            Ok(ActivatedAbilityTests.Act(eng, 0, One(eng, "e9_bastion", 0), 1)); LeaveForced.Until(eng, e => e.Pending is ProliferateRequest);
            eng.TestSetPoison((1, n)); var q = (ProliferateRequest)eng.Pending!; Ok(eng.SubmitDecision(new ProliferateResponse(q.RequestId, 0, q.Permanents, q.Players))); Settle(eng);
            Assert.Equal((more, more, more, more, false), (O(eng, b).PlusOneCounters, NamedCounters.CountOf(O(eng, box), "charge"), Loyal(eng, w), eng.State.Players[1].PoisonCounters, eng.State.Players[1].IsAlive), $"{n} and one more"); Done(eng);
        }
    });
    [MtgTest]
    public static void Test_Numbers_Counters_Added() => Holds("counters put on", () =>
    {
        foreach (var (n, more) in new[] { (M - 4, M - 1), (M - 3, M), (M - 1, M), (M, M) })
        {
            var eng = Table(2, new[] { (0, Bear), (0, "n_box") }, "n_grow"); int b = One(eng, Bear, 0), box = One(eng, "n_box", 0); eng.TestSetCounters(b, n); eng.TestSetCounters(box, n, "charge");
            Play(eng, "n_grow", b); Ok(Use(eng, box, 0)); Settle(eng); Assert.Equal((more, more), (O(eng, b).PlusOneCounters, NamedCounters.CountOf(O(eng, box), "charge")), $"{n} + 3"); Done(eng);
        }
    });
    /// <summary>606.4: +1 as a cost; at the end it can still be paid and changes nothing. -3 is exact.</summary>
    [MtgTest]
    public static void Test_Numbers_Loyalty() => Holds("a loyalty cost", () =>
    {
        foreach (var (n, more) in new[] { (M - 2, M - 1), (M - 1, M), (M, M) })
        {
            var eng = Table(2, new[] { (0, W3) }); int w = One(eng, W3, 0); Set(eng, w, n); Ok(Use(eng, w, 0)); Settle(eng); Assert.Equal((more, 21), (Loyal(eng, w), Life(eng, 0)), $"{n} + 1"); Done(eng);
            eng = Table(2, new[] { (0, W3) }); w = One(eng, W3, 0); Set(eng, w, n); Ok(Use(eng, w, 1)); Settle(eng); Assert.Equal((n - 3, 25), (Loyal(eng, w), Life(eng, 0)), $"{n} - 3"); Done(eng);
        }
    });
    /// <summary>Sword of Hours doubles the +1/+1 counters: exact, then held.</summary>
    [MtgTest]
    public static void Test_Numbers_Counters_Doubled() => Holds("counters doubled", () =>
    {
        foreach (var (who, n, more) in new[] { (Bear, 499_999_998, M - 2), (Bear, 499_999_999, M), (Bear, 600_000_000, M), (Bear, M, M), ("n_ds", 249_999_998, M - 4), ("n_ds", 300_000_000, M) }) // one more as it attacks, then doubled; twice with double strike
        {
            var eng = Table(3, new[] { (0, who), (0, "sword_of_hours") }); int c = One(eng, who, 0); Attach(eng, One(eng, "sword_of_hours", 0), c); eng.TestSetCounters(c, n); eng.TestSetLife(1, M);
            eng.TestDiceResultModifier = 100; Attacks(eng, 0, (c, 1)); AfterCombat(eng); Assert.Equal(more, O(eng, c).PlusOneCounters, $"{who}: {n} + 1, doubled"); Done(eng); // 12 or more always doubles
        }
    });

    // ------------------------------------------------------------------ power and toughness (613.4)
    [MtgTest]
    public static void Test_Numbers_PowerToughness()
    {
        void Run(int counters, (int, int) want, params string[] pumps)
        { var eng = Table(2, new[] { (0, Bear) }, pumps.Distinct().ToArray()); int c = One(eng, Bear, 0); eng.TestSetCounters(c, counters); foreach (string p in pumps) Play(eng, p, c); Assert.Equal(want, PT(eng, c), $"2/2, {counters} counters, {string.Join(", ", pumps)}"); Done(eng); }
        Run(M - 3, (M - 1, M - 1)); Run(M - 6, (M - 1, M - 1), "n_up"); Run(0, (2 - M, 2), "n_down"); Run(0, (-M + 3, 5), "n_down", "n_down3", "n_up");
        Holds("base, counters and pumps", () => { Run(M - 2, (M, M)); Run(M, (M, M)); Run(M - 5, (M, M), "n_up"); Run(M, (M, M), "n_up", "n_upmost", "n_upmost"); });
        Holds("power below zero", () => { Run(0, (-M, 2), "n_down", "n_down3"); Run(0, (-M, 2), "n_down", "n_down", "n_down"); });
    }

    // ------------------------------------------------------------------ mana (106.4)
    [MtgTest]
    public static void Test_Numbers_Mana()
    {
        var colors = new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless };
        static int Of(ManaPool p, ManaColor c) => c switch { ManaColor.White => p.White, ManaColor.Blue => p.Blue, ManaColor.Black => p.Black, ManaColor.Red => p.Red, ManaColor.Green => p.Green, _ => p.Colorless };
        Holds("mana added", () =>
        {
            var eng = Table(2, Array.Empty<(int, string)>());
            foreach (var c in colors) foreach (var (n, held) in new[] { (M - 1, M - 1), (1, M), (1, M), (M, M) })
            { eng.TestFact(new ManaAddedEvent(0, 0, c, n)); Assert.Equal((held, c == ManaColor.White ? held : M), (Of(eng.State.Players[0].Mana, c), eng.State.Players[0].Mana.Total), $"{c}, and the total"); }
            Done(eng);
        });
        // six billion in the pool pays for five billion and one, not for one of a colour it hasn't got: both totals alone would be held at the same number
        var full = new ManaPool(M, M, M, M, M, M); var cost = new ManaCost(M, M, M, M, M, 0, 1);
        Assert.True(full.CanPay(cost) && full.CanPay(cost with { Generic = M }), "covered"); Assert.True(!(full with { Colorless = M - 1 }).CanPay(cost with { Generic = M }), "one short of six billion");
        Assert.True(!full.CanPay(cost with { White = M, Colorless = M, Generic = 1 }), "nothing left for the generic one");
        var eng2 = Table(2, new[] { (0, "n_box4") }); foreach (var c in colors) eng2.TestFact(new ManaAddedEvent(0, 0, c, M));
        Ok(Use(eng2, One(eng2, "n_box4", 0), 0)); Settle(eng2); Assert.Equal(6L * M - 4, eng2.State.Players[0].Mana.ExactTotal, "{4} paid from six billion, exactly"); Done(eng2);
    }

    // ------------------------------------------------------------------ computed amounts (107.3, 608.2h)
    [MtgTest]
    public static void Test_Numbers_ComputedAmounts() => Holds("count, times and plus", () =>
    {
        var eng = Table(2, new[] { (0, Bear), (0, Bear), (0, Bear) }, "n_gaincount"); var of = EffectHooks.ParseSelectorCached(Mine); var ctx = new AmountContext(0, 0, null, null, _ => null);
        foreach (var (times, n) in new[] { (333_333_333, M - 1), (333_333_334, M), (M, M), (int.MaxValue, M) }) // the number of tokens to create is read the same way
            Assert.Equal(n, Amounts.Evaluate(new ComputedAmount("count", of, times), ctx, eng.State, eng.Cards), $"3 x {times}");
        foreach (var (x, times, plus, n) in new[] { (499_999_999, 2, 1, M - 1), (499_999_999, 2, 2, M), (M, 2, 1, M), (M, 3, -1, M - 1), (M, -2, 0, -M), (M, -1, -1, -M) })
            Assert.Equal(n, Amounts.OfX(new ComputedAmount("x", Times: times, Plus: plus), x), $"{x} x {times} + {plus}");
        eng.TestSetLife(0, 1); Play(eng, "n_gaincount"); Assert.Equal(M, Life(eng, 0), "a billion for each of three"); Done(eng);
    });

    // ------------------------------------------------------------------ the combat preview
    [MtgTest]
    public static void Test_Numbers_CombatPreview() => Holds("the preview", () =>
    {
        foreach (int counters in new[] { M - 4, M - 2, M })
        {
            var eng = Table(3, new[] { (0, "n_link"), (0, "torbran"), (0, "w_twice"), (1, "z_wall") }); int a = One(eng, "n_link", 0), d = One(eng, "w_twice", 0), w = One(eng, "z_wall", 1);
            eng.TestSetCounters(a, counters); eng.TestSetCounters(d, counters); eng.TestSetCounters(w, counters); eng.TestSetLife(0, M - 1); eng.TestSetLife(1, M); eng.TestSetLife(2, M);
            var p = PreviewTests.Attack(0, new[] { (a, 1), (d, 2) }); var pv = PreviewTests.Preview(eng, 0, p); int mark = PreviewTests.PlayLikePreview(eng, p);
            PreviewTests.SameAsTheGame(pv, eng, mark, $"{counters} counters"); Assert.Equal((M, M - Math.Min(M, counters + 3)), (pv.Players.Single(x => x.Seat == 0).LifeAfter, pv.Players.Single(x => x.Seat == 1).LifeAfter), "life after"); Done(eng);
        }
    });
}
