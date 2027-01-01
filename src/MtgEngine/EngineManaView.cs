using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>1.38.0 (D124; 605.1a): what a permanent's mana abilities make. Colors: every colour (and colourless) one of them could add, in WUBRGC order, tapped or not; empty when the board gives
/// them none now ("a color that a land an opponent controls could produce"). Usable: one of them could be used now and would make mana: untapped, no summoning sickness, its condition met, its
/// other costs payable, mana in a cost out of the controller's pool or other permanents.</summary>
public sealed record PermanentManaView(ImmutableArray<ManaColor> Colors, bool Usable);

/// <summary>1.38.0 (D124): how much more mana a player's permanents could make now, on top of the pool. Total: the most the player could end up with beyond the pool, mana paid into a cost taken
/// off. Each colour by itself: a source that makes one of several colours counts once under each of them, so the colours add up to more than Total. A colour is "up to": a source that must be paid for with another's mana can leave fewer. Read from the board, life totals and
/// numbers of cards in hand alone, so it is the same for every seat.</summary>
public sealed record MoreManaView(int Total, int White, int Blue, int Black, int Red, int Green, int Colorless)
{
    /// <summary>Total is the lowest it can be: more may be possible, depending on a choice, a die or an ability that can be used again and again.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public bool AtLeast { get; init; }
    /// <summary>The same for the numbers by colour.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public bool ColorsAtLeast { get; init; }
    public int ForColor(ManaColor c) => c switch { ManaColor.White => White, ManaColor.Blue => Blue, ManaColor.Black => Black, ManaColor.Red => Red, ManaColor.Green => Green, _ => Colorless };
}

/// <summary>D124 (rulings ENGINE-2026-12-31-screen-facts, parts 1 and 3): the mana facts of a view. Worked out from the state when a view asks (I10, I24): nothing is activated, logged or kept.
/// Tokens of a group are one answer (I25).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (ManaViewTests): summoning sickness and taps are ignored; mana paid into a cost isn't taken off; a hand card counts.</summary>
    [Flags] internal enum ManaViewAblation { None = 0, AlwaysUsable = 1, CostIgnored = 2, HandCounts = 4 }
    internal static ManaViewAblation TestManaViewAblation { get; set; }

    /// <summary>One mana ability as one use of it reads now.</summary>
    private sealed class ManaWay
    {
        public ManaCost? Cost;              // mana it costs (null: none)
        public int Life, Cards;             // life paid or lost to its own damage, cards discarded
        public string? Sacrifices; public int SacrificeCount;
        public bool Taps, Leaves;           // {T} or {Q}; "sacrifice this", "exile this": once for each permanent
        public int Times = 1;               // uses in a row, for one that neither taps nor leaves
        public bool Again;                  // no end to its uses but what they cost
        public int Amount;                  // mana one use makes
        public int[] Most = new int[6];     // the most of each colour one use can make
        public int Mask;                    // the colours it can make at all
        public List<int> Units = new();     // its mana, each by the colours it may be; 0: which colour it can be isn't known
        public bool Gains, LastLife;        // it gives its controller life; only the life it costs rules it out (704.5a)
        public bool Restricted, Unsure;     // 106.6; some of what it makes depends on more than the board
        public bool Usable, Paid;           // everything but mana is there and it would make some; its mana is there too
        public bool Open;                   // everything but mana is there, whatever it makes
        public int Uses;                    // how often one that costs mana may still be used
        public bool Once => Taps || Leaves;
    }

    /// <summary>A group of like permanents and its mana abilities.</summary>
    private sealed class ManaSource
    {
        public required TokenGroup Group; public int Controller; public List<ManaWay> Ways = new();
        public int First => Group.Rep.Id; public int Count => Group.Count;
        public int Base; public List<int> BaseUnits = new(); public bool BaseRestricted; // what it makes with no mana paid in
    }

    /// <summary>What a seat's plain sources make: permanents that only tap for one mana, with no other cost or condition. Nearly every land is one, so they are counted, not listed.</summary>
    private sealed class PlainMana
    {
        public long[] Of = new long[64]; // those usable now, by the colours each may make
        public bool Any;
        public long For(int mask) { long n = 0; for (int m = 1; m < 64; m++) if ((m & mask) != 0) n += Of[m]; return n; }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardDefinition, System.Runtime.CompilerServices.StrongBox<int>> PrintedMana = new();
    /// <summary>The colours of a card's one-mana "{T}: Add" abilities (305.6 and the short form), while no effect changes types or takes abilities away: then they are the card's own, read once for each.</summary>
    private int PrintedManaOf(GameObject o, CardDefinition def)
    {
        if (PrintedMana.TryGetValue(def, out var known)) return known.Value;
        int mask = 0; foreach (var m in ManaAbilitiesOf(o)) mask |= 1 << (int)m.Color;
        PrintedMana.AddOrUpdate(def, new(mask)); return mask;
    }

    /// <summary>The mana abilities of a permanent (605.1a), or null: it has none.</summary>
    private ManaSource? ManaSourceOf(TokenGroup g, bool byType, bool byAbility)
    {
        var o = g.Rep;
        int p = Ctl(o, StoredCtl.Actions);
        bool all = (TestManaViewAblation & ManaViewAblation.AlwaysUsable) != 0;
        List<ManaWay>? ways = null;
        if (byType) foreach (var m in ManaAbilitiesOf(o))
        {
            var w = new ManaWay { Taps = true, Amount = 1, Mask = 1 << (int)m.Color, Usable = all || !o.Tapped && !ManaTapSick(o) };
            w.Most[(int)m.Color] = 1; w.Units.Add(w.Mask); (ways ??= new()).Add(w);
        }
        if (byAbility && AbilityDefOf(o, out var def) && def.Activated != null)
            foreach (var ab in def.Activated)
                if (ab.IsManaAbility && ab.Zone == "battlefield") (ways ??= new()).Add(WayOf(o, def, ab, p, all));
        return ways == null ? null : new ManaSource { Group = g, Controller = p, Ways = ways };
    }

    private ManaWay WayOf(GameObject o, CardDefinition def, ActivatedDef ab, int p, bool all)
    {
        var k = ab.Costs;
        int? x = k.RemoveXKind == null ? null : k.RemoveXKind == "p1p1" ? o.PlusOneCounters : NamedCounters.CountOf(o, k.RemoveXKind); // 107.3a: the most it could be
        var w = new ManaWay
        {
            Life = k.PayLife, Cards = k.DiscardCount, Sacrifices = k.SacrificeSelector, SacrificeCount = k.SacrificeSelector == null ? 0 : k.SacrificeCount, Taps = k.Tap || k.Untap, Leaves = k.SacrificeSelf || k.ExileSelf,
            Usable = all || WhyCannotActivate(p, o.Id, ab.Index, ignoreMana: true) == null, Unsure = k.Untap || k.Mana is { X: > 0 },
        };
        foreach (var e in ab.Effects) if (e.Effect == CardEffect.DamageAny && e.TargetPlayer is "you" or "eachPlayer") w.Life = Numbers.Add(w.Life, e.Value);
        w.Gains = ab.Effects.Any(e => e.Effect == CardEffect.GainLife);
        if (w.Life > 0 && w.Life >= State.Players[p].Life) { w.LastLife = !o.Tapped; w.Usable = false; } // 704.5a: nobody uses the mana they lost the game for
        if (k.Mana != null && TotalAbilityCost(o.Id, ab, ImmutableArray<Target>.Empty, p) is { IsZero: false } cost && (TestManaViewAblation & ManaViewAblation.CostIgnored) == 0) w.Cost = cost;
        if (!w.Once && !ab.OncePerTurn)
        {
            if (k.RemoveP1P1 > 0) w.Times = o.PlusOneCounters / k.RemoveP1P1;
            else if (k.RemoveNamed is { Count: > 0 } n) w.Times = NamedCounters.CountOf(o, n.Name) / n.Count;
            else w.Again = x == null;
        }
        foreach (var e0 in ab.Effects)
        {
            if (e0.Results is { } rows) { w.Unsure |= rows.Any(r => r.Effects.Any(e => e.Effect == CardEffect.AddMana)); continue; } // 706.2: nobody knows the roll
            if (e0.Effect != CardEffect.AddMana) continue;
            var opts = e0.FromCommanderIdentity ? EffectHooks.CommanderIdentity(p, State, Cards) ?? ImmutableArray<ManaColor>.Empty // 903.4f
                : e0.CouldProduce is string from ? CouldProduceColors(from, p, o.Id) // 106.7
                : e0.Mix ?? (e0.Color is { } one && e0.Choice == null ? ImmutableArray.Create(one) : e0.Choice) ?? ImmutableArray<ManaColor>.Empty;
            foreach (var c in opts) w.Mask |= 1 << (int)c;
            foreach (var combo in e0.Combinations ?? ImmutableArray<ImmutableArray<ManaColor>>.Empty) foreach (var c in combo) w.Mask |= 1 << (int)c;
            if (e0.Optional || e0.IfYouDid || e0.IfYouDidNot || e0.If != null || e0.Amount is { Kind: "x" } && x == null) { w.Unsure = true; continue; }
            w.Restricted |= e0.SpendOnlyCast != null || e0.SpendOnlyActivate != null;
            if (e0.Combinations is { Length: > 0 } lists) { AddLists(w, lists); continue; }
            int n = e0.Amount is { Kind: "x" } ax ? AmountNow(ax, p, o.Id, null, null, x) : WithCount(e0, p, o.Id).Value;
            if (n <= 0 || opts.IsEmpty) continue;
            w.Amount = Numbers.Add(w.Amount, n);
            int mask = 0; foreach (var c in opts) { mask |= 1 << (int)c; w.Most[(int)c] = Numbers.Add(w.Most[(int)c], n); }
            // "N mana of any one color": one of them may be any of the colours, what the others are hangs on that
            for (int i = 0; i < Math.Min(n, 20); i++) w.Units.Add(opts.Length == 1 || e0.Mix != null || i == 0 ? mask : 0);
        }
        w.Open = w.Usable; w.Usable &= w.Amount > 0;
        return w;
    }

    /// <summary>"{W}{W}, {W}{U} or {U}{U}": the lists are of one length, and when they are every way to pick that many of the colours, each mana may be any of them.</summary>
    private static void AddLists(ManaWay w, ImmutableArray<ImmutableArray<ManaColor>> lists)
    {
        int n = lists.Max(l => l.Length), mask = 0; if (lists.Any(l => l.Length != n)) w.Unsure = true;
        w.Amount = Numbers.Add(w.Amount, n);
        var most = new int[6];
        foreach (var l in lists) for (int c = 0; c < 6; c++) { int here = l.Count(x => (int)x == c); most[c] = Math.Max(most[c], here); if (here > 0) mask |= 1 << c; }
        for (int c = 0; c < 6; c++) w.Most[c] = Numbers.Add(w.Most[c], most[c]);
        int kinds = BitCount(mask), ways = 1; for (int i = 1; i <= n; i++) ways = ways * (kinds + i - 1) / i; // so many ways to pick n of them with repeats
        bool any = lists.Select(l => string.Concat(l.Select(x => (int)x).Order())).Distinct().Count() == ways;
        for (int i = 0; i < n; i++) w.Units.Add(any || i == 0 && lists.All(l => l.Length == n) ? mask : 0);
    }

    private sealed record BoardMana(GameState State, ManaViewAblation Off, Dictionary<int, PermanentManaView> Each, MoreManaView?[] More);
    private BoardMana? _boardMana;
    /// <summary>The facts for the whole board: each permanent's (by id; the tokens of a group share one), and for each seat what more it could make (null: nothing). The state says it all, so
    /// the seats that look at one state share one answer.</summary>
    private BoardMana ManaFacts() => _boardMana is { } k && ReferenceEquals(k.State, State) && k.Off == TestManaViewAblation ? k : _boardMana = ManaFactsNow();
    private BoardMana ManaFactsNow()
    {
        var each = new Dictionary<int, PermanentManaView>(); var more = new MoreManaView?[State.Players.Length];
        var by = new List<ManaSource>?[State.Players.Length]; var plain = new PlainMana?[State.Players.Length];
        var effects = EffectFacts.Of(State); bool printed = !effects.Layer24 && EffectHooks.TestHAblation == EffectHooks.HAblation.None; foreach (var e in State.ContinuousEffects) printed &= e.Node != "removeAllAbilities";
        foreach (var g in TokenGroups.Each(State))
        {
            // Most permanents make none: only a land, a card that says so, or one an effect may have changed is asked.
            if (!EffectHooks.TryEffectiveDef(g.Rep, State, Cards, out var def) || def == null) continue;
            bool byType = effects.Layer24 || def.Produces != null || def.IsLand, byAbility = effects.Grants || def.Activated != null && def.Activated.Exists(static a => a.IsManaAbility);
            if (!byType && !byAbility) continue;
            if (!byAbility && printed)
            {
                int makes = PrintedManaOf(g.Rep, def); if (makes == 0) continue;
                bool now = (TestManaViewAblation & ManaViewAblation.AlwaysUsable) != 0 || !g.Rep.Tapped && !(def.IsCreature && ManaTapSick(g.Rep));
                var land = plain[Ctl(g.Rep, StoredCtl.Actions)] ??= new(); if (now) { land.Of[makes] += g.Count; land.Any = true; }
                each[g.Rep.Id] = new PermanentManaView(ColoursIn[makes], now);
                continue;
            }
            if (ManaSourceOf(g, byType, byAbility) is not { } s) continue;
            bool only = true; int can = 0;
            foreach (var w in s.Ways) { only &= w is { Cost: null, Life: 0, Cards: 0, Sacrifices: null, Taps: true, Leaves: false, Unsure: false, Restricted: false, Gains: false } && w.Amount == 1; if (w.Usable) can |= w.Mask; }
            if (!only) { (by[s.Controller] ??= new()).Add(s); continue; }
            var its = plain[s.Controller] ??= new();
            if (can != 0) { its.Of[can] += s.Count; its.Any = true; }
            each[s.First] = ManaOf(s, can != 0);
        }
        for (int p = 0; p < by.Length; p++)
        {
            if (by[p] == null && plain[p] is not { Any: true }) continue;
            var mine = by[p] ?? new();
            more[p] = MoreMana(p, mine, plain[p] ?? new());
            foreach (var s in mine) each[s.First] = ManaOf(s, s.Ways.Any(w => w.Usable && w.Paid));
        }
        return new BoardMana(State, TestManaViewAblation, each, more);
    }
    private static PermanentManaView ManaOf(ManaSource s, bool now)
    {
        int mask = 0; foreach (var w in s.Ways) mask |= w.Mask;
        return new PermanentManaView(ColoursIn[mask], now);
    }
    private static readonly ImmutableArray<ManaColor>[] ColoursIn = Enumerable.Range(0, 64).Select(m => Enumerable.Range(0, 6).Where(c => (m & (1 << c)) != 0).Select(c => (ManaColor)c).ToImmutableArray()).ToArray();

    /// <summary>What the seat could make beyond its pool. Sources that cost no mana come first; then those that cost mana, the cheapest first, as long as each leaves the player with more than it
    /// took: every step can really be taken, so the total is never too high.</summary>
    private MoreManaView? MoreMana(int p, List<ManaSource> mine, PlainMana plain)
    {
        var pl = State.Players[p];
        bool unsure = false, colorsUnsure = false; long total = 0;
        int life = Math.Max(0, pl.Life - 1), cards = pl.Hand.Length;
        long dear = 0; foreach (var s in mine) dear += (long)s.Count * s.Ways.Where(w => w.Usable && w.Once).Select(w => w.Life).DefaultIfEmpty().Max();
        if (mine.Any(s => s.Ways.Any(w => w.Usable && w.Gains)) && (dear > life || mine.Any(s => s.Ways.Any(w => w.LastLife || w.Usable && !w.Once && w.Life > 0)))) unsure = colorsUnsure = true; // 0.3.90: the life Pristine Talisman gives could pay for another
        if (dear <= life) { life -= (int)dear; foreach (var s in mine) foreach (var w in s.Ways) if (w.Once) w.Life = 0; } // life enough for all of them: it decides nothing
        // ---- no mana paid: once for each permanent, tapping and leaving together or one after the other
        var have = new long[64]; // unrestricted mana that can pay for something, by the colours it may be
        void Gain(List<int> units, int amount, bool restricted, long times)
        {
            total += amount * times; if (restricted) return;
            foreach (int u in units) have[u] += times;
            if (amount > units.Count) have[0] += (amount - units.Count) * times;
        }
        var pool = pl.Mana.HasTagged ? pl.Mana.Flatten(x => !x.Restricted) : pl.Mana;
        for (int c = 0; c < 6; c++) have[1 << c] += Amount(pool, c);
        for (int m = 1; m < 64; m++) { have[m] += plain.Of[m]; total += plain.Of[m]; }
        var forLife = new List<(ManaSource S, ManaWay W, int Gain)>();
        foreach (var s in mine)
        {
            IEnumerable<ManaWay> Free(bool taps, bool leaves) => s.Ways.Where(w => w.Usable && w.Cost == null && w.Once && w.Taps == taps && w.Leaves == leaves && w.Life == 0 && w.Cards == 0 && w.Sacrifices == null);
            var tap = Free(true, false).MaxBy(w => (w.Amount, !w.Restricted)); var leave = Free(false, true).MaxBy(w => (w.Amount, !w.Restricted)); var both = Free(true, true).MaxBy(w => (w.Amount, !w.Restricted));
            foreach (var w in s.Ways) if (w.Open && w.Unsure) unsure = colorsUnsure = true;
            var used = (both?.Amount ?? 0) > (tap?.Amount ?? 0) + (leave?.Amount ?? 0) ? new[] { both } : new[] { tap, leave };
            foreach (var w in used)
            {
                if (w == null) continue;
                s.Base += w.Amount; s.BaseRestricted |= w.Restricted;
                if (w.Amount == 1) s.BaseUnits.Add(s.Ways.Where(o => o.Usable && o.Cost == null && o.Taps == w.Taps && o.Leaves == w.Leaves && o.Life == 0 && o.Cards == 0 && o.Sacrifices == null && !o.Restricted).Aggregate(0, (m, o) => m | (o.Amount == 1 ? o.Mask : 0)));
                else { s.BaseUnits.AddRange(w.Units); for (int i = w.Units.Count; i < w.Amount && i < 20; i++) s.BaseUnits.Add(0); }
            }
            foreach (var w in s.Ways) if (w.Usable && w.Cost == null && w.Once && w.Life > 0 && w.Cards == 0 && w.Sacrifices == null && w.Amount > s.Base) forLife.Add((s, w, w.Amount - s.Base));
        }
        // ---- paying life (119.4): what gives most for it first
        var paidLife = new HashSet<ManaSource>();
        foreach (var (s, w, gain) in forLife.OrderByDescending(f => (double)f.Gain / f.W.Life))
        {
            if (paidLife.Contains(s)) continue;
            int n = Math.Min(s.Count, life / w.Life);
            if (n < s.Count && life > 0 && forLife.Any(f => f.W.Life != w.Life)) unsure = true; // which of them to use is a choice
            if (n == 0) continue;
            paidLife.Add(s); life -= n * w.Life;
            Gain(w.Units, w.Amount, w.Restricted, n);
            Gain(s.BaseUnits, s.Base, s.BaseRestricted, s.Count - n);
        }
        foreach (var s in mine) if (!paidLife.Contains(s)) Gain(s.BaseUnits, s.Base, s.BaseRestricted, s.Count);
        // ---- used more than once, or giving up something else
        var given = new HashSet<int>(); var leavers = new HashSet<int>();
        if (mine.Any(s => s.Ways.Any(w => w.Sacrifices != null))) foreach (var s in mine) if (s.Ways.Any(w => w.Leaves)) foreach (int id in s.Group) leavers.Add(id);
        foreach (var s in mine)
            foreach (var w in s.Ways)
            {
                if (!w.Usable || w.Cost != null || w.Once && w.Cards == 0 && w.Sacrifices == null) continue;
                if (w.Once && s.Base > 0) { unsure = true; continue; } // instead of what it makes for nothing
                long n = (long)(w.Once ? 1 : w.Again ? int.MaxValue : w.Times) * s.Count;
                if (w.Life > 0) { n = Math.Min(n, life / w.Life); life -= (int)(n * w.Life); }
                if (w.Cards > 0) { n = Math.Min(n, cards / w.Cards); cards -= (int)(n * w.Cards); }
                if (w.Sacrifices != null)
                {
                    // Not itself, and not a permanent that is worth mana by leaving: which to give up is a choice.
                    var c = SacrificeCandidates(p, w.Sacrifices).Where(id => id != s.First && !given.Contains(id) && !leavers.Contains(id)).ToList();
                    n = Math.Min(n, c.Count / Math.Max(1, w.SacrificeCount)); given.UnionWith(c.Take((int)(n * w.SacrificeCount))); unsure = true;
                }
                if (n >= int.MaxValue) { n = 1; unsure = colorsUnsure = true; } // no end to it
                w.Times = (int)Math.Min(int.MaxValue, w.Once ? 1 : Math.Max(1, n / s.Count));
                Gain(w.Units, w.Amount, w.Restricted, n);
            }
        // ---- paying mana to make more (605.3a, 601.2g): a Signet turns one mana into two
        var costly = new List<(ManaSource S, ManaWay W, int Net, List<int> Needs, int Generic)>(); bool restrictedUsed = false;
        foreach (var s in mine)
            foreach (var w in s.Ways)
            {
                if (!w.Usable || w.Cost == null) continue;
                if (NeedsOf(w.Cost) is not { } needs) { unsure = colorsUnsure = true; continue; }
                costly.Add((s, w, w.Amount - (int)Math.Min(int.MaxValue, w.Cost.ExactTotal) - (w.Once ? s.Base : 0), needs, w.Cost.Generic));
                w.Uses = w.Again ? 1 : s.Count * w.Times; if (w.Again && costly[^1].Net > 0) unsure = true; // over and over: counted once
            }
        var left = mine.ToDictionary(s => s, s => s.Count);
        var gains = costly.Where(c => c.Net > 0).OrderBy(c => c.W.Cost!.ExactTotal + (c.W.Once ? c.S.Base : 0)).ThenByDescending(c => c.Net).ToList();
        for (bool again = true; again;)
        {
            again = false;
            foreach (var (s, w, net, needs, generic) in gains)
            {
                if (paidLife.Contains(s) || w.Cards > 0 || w.Sacrifices != null) { unsure = true; continue; } // something else would be given up for it
                for (; (w.Once ? left[s] : w.Uses) > 0 && life >= w.Life; _ = w.Once ? left[s]-- : w.Uses--)
                {
                    var after = (long[])have.Clone();
                    if (w.Once && !s.BaseRestricted && !Take(after, s.BaseUnits, s.Base) || !Pay(after, needs, generic)) break;
                    have = after; total -= w.Cost!.ExactTotal + (w.Once ? s.Base : 0); life -= w.Life; w.Paid = again = true; restrictedUsed |= w.Restricted;
                    Gain(w.Units, w.Amount, w.Restricted, 1);
                }
            }
        }
        // ---- which abilities that cost mana could be paid for, and whether a colour or an order kept one out that might have been paid for another way
        long all = have.Sum();
        foreach (var (s, w, net, needs, generic) in costly)
        {
            if (!w.Paid)
            {
                var others = (long[])have.Clone();
                w.Paid = (!w.Once || s.BaseRestricted || Take(others, s.BaseUnits, s.Base)) && Pay(others, needs, generic);
                if (!w.Paid && all - (w.Once && !s.BaseRestricted ? s.Base : 0) >= needs.Count + generic && Colourful(mine, plain, pool, s, needs)) { w.Paid = true; if (net > 0) unsure = true; }
            }
            if (net > 0 && left[s] > 0 && (restrictedUsed || pl.Mana.HasTagged)) unsure = true;
            if (w.Paid && w.Again) colorsUnsure = true;
        }
        var by = new long[6]; bool any = plain.Any; for (int c = 0; c < 6; c++) by[c] = plain.For(1 << c);
        foreach (var s in mine)
        {
            foreach (var w in s.Ways) { if (w.Cost == null) w.Paid = w.Usable; any |= w.Usable && w.Paid; }
            var now = s.Ways.Where(w => w.Usable && w.Paid).ToList();
            for (int c = 0; c < 6; c++)
            {
                int Best(Func<ManaWay, bool> of) => now.Where(of).Select(w => w.Most[c]).DefaultIfEmpty().Max();
                by[c] += (long)s.Count * Math.Max(Best(w => w.Taps && !w.Leaves) + (long)Best(w => w.Leaves && !w.Taps), Best(w => w.Taps && w.Leaves));
                foreach (var w in now) if (!w.Once) by[c] += (long)s.Count * w.Times * w.Most[c];
            }
        }
        if ((TestManaViewAblation & ManaViewAblation.HandCounts) != 0) total += pl.Hand.Count(id => State.Objects[id].DefinitionId.Length % 2 == 0);
        if (!any && !unsure) return null;
        return new MoreManaView(Numbers.Hold(total), Numbers.Hold(by[0]), Numbers.Hold(by[1]), Numbers.Hold(by[2]), Numbers.Hold(by[3]), Numbers.Hold(by[4]), Numbers.Hold(by[5])) { AtLeast = unsure, ColorsAtLeast = colorsUnsure };
    }

    /// <summary>TEST-ONLY: the most mana the payment planner counts on for the player asked (<see cref="PlanSources"/>): never more than <see cref="MoreMana"/> tells.</summary>
    internal int TestPlannedMana(PriorityActionRequest pr) => Numbers.Hold(PlanSources(pr.PlayerIndex, pr.Available, null).Sum(s => (long)s.Variants.Max(v => v.Produced.Total)));

    /// <summary>The coloured symbols of a cost, each by the colours that pay it; null for a cost with another kind of symbol ({2/W}, Phyrexian).</summary>
    private static List<int>? NeedsOf(ManaCost cost)
    {
        var r = new List<int>();
        for (int c = 0; c < 6; c++) for (int i = 0; i < Demand(cost, c); i++) r.Add(1 << c);
        foreach (var (_, a, b) in cost.HybridSymbols)
        {
            if (a.ExactTotal != 1 || b.ExactTotal != 1 || a.Generic + b.Generic > 0) return null;
            int m = 0; for (int c = 0; c < 6; c++) if (Demand(a, c) + Demand(b, c) > 0) m |= 1 << c;
            r.Add(m);
        }
        return r;
    }
    /// <summary>Takes exactly these units out; false: they have been spent.</summary>
    private static bool Take(long[] have, List<int> units, int amount)
    {
        foreach (int u in units) if (--have[u] < 0) return false;
        return amount <= units.Count || (have[0] -= amount - units.Count) >= 0;
    }
    /// <summary>Pays with the mana that has the least other use; false when that doesn't do.</summary>
    private static bool Pay(long[] have, List<int> needs, int generic)
    {
        foreach (int need in needs)
        {
            int best = -1;
            for (int m = 1; m < 64; m++) if (have[m] > 0 && (m & need) != 0 && (best < 0 || BitCount(m) < BitCount(best))) best = m;
            if (best < 0) return false;
            have[best]--;
        }
        for (int bits = 0; bits <= 6 && generic > 0; bits++)
            for (int m = 0; m < 64 && generic > 0; m++)
                if (BitCount(m) == bits && have[m] > 0) { int n = (int)Math.Min(have[m], generic); have[m] -= n; generic -= n; }
        return generic == 0;
    }
    /// <summary>Whether the pool and the seat's other permanents could make the colours the symbols ask for, whatever was picked above: the ability might then be paid for in another order.
    /// For each set of symbols, enough mana of the colours that pay them (Hall).</summary>
    private static bool Colourful(List<ManaSource> mine, PlainMana plain, ManaPool pool, ManaSource but, List<int> needs)
    {
        for (int set = 1; set < 1 << Math.Min(needs.Count, 10); set++)
        {
            int mask = 0; for (int i = 0; i < needs.Count; i++) if ((set & 1 << i) != 0) mask |= needs[i];
            long there = plain.For(mask);
            int Of(int[] most) { long n = 0; for (int c = 0; c < 6; c++) if ((mask & 1 << c) != 0) n += most[c]; return Numbers.Hold(n); }
            for (int c = 0; c < 6; c++) if ((mask & 1 << c) != 0) there += Amount(pool, c);
            foreach (var s in mine) there += (long)(s == but ? s.Count - 1 : s.Count) * s.Ways.Where(w => w.Usable && !w.Restricted).Select(w => Math.Min(w.Amount, Of(w.Most))).DefaultIfEmpty().Max();
            if (there < BitCount(set)) return false;
        }
        return true;
    }
}
