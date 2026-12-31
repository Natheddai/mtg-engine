using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// Mana model — CR 106 (Mana), 107.4 (colorless), 202 (mana cost).
// Colored WUBRG, colorless C, generic N. Pool empties each step/phase (106.4).
namespace MtgEngine;

public enum ManaColor { White, Blue, Black, Red, Green, Colorless }

/// <summary>Immutable mana cost. Generic can be paid with any mana; {C} needs colorless. 0.3.38 (D72, CR 107.4e, 202.2d):
/// <paramref name="Hybrid"/> holds the cost's hybrid symbols in written order ("{R/W}{2/W}"); null when it has none, so a cost
/// without them serialises as before. The counted fields are the non-hybrid part.</summary>
public sealed record ManaCost(int White, int Blue, int Black, int Red, int Green, int Colorless, int Generic,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Hybrid = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    int X = 0) // 107.3 (D96): how many {X} symbols; Costs turns them into generic mana once X is chosen
{
    public static readonly ManaCost Zero = new(0, 0, 0, 0, 0, 0, 0);

    /// <summary>Mana value (202.3), each {X} counted 0 (107.3g; on the stack Costs.ManaValueOnStack adds it): a hybrid symbol counts its largest component (202.3f: {2/W} is 2).</summary>
    public int Total => Numbers.Hold(ExactTotal);
    /// <summary>D120: the total not held at the ceiling, for comparing it with what a pool holds.</summary>
    internal long ExactTotal => Numbers.Exact([White, Blue, Black, Red, Green, Colorless, Generic, Numbers.Sum(HybridSymbols, h => TestHybridCountsTwo ? 2 : Math.Max(h.First.Total, h.Second.Total))]);
    /// <summary>TEST-ONLY ablation (0.3.38, rule 7): every hybrid symbol counts 2 toward mana value (202.3f ignored).</summary>
    internal static bool TestHybridCountsTwo;

    /// <summary>The non-hybrid part.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public ManaCost Concrete => Hybrid == null ? this : this with { Hybrid = null };

    /// <summary>Each hybrid symbol as its two halves in written order ({R/W}: {R} then {W}; {2/W}: {2} then {W}).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<(string Symbol, ManaCost First, ManaCost Second)> HybridSymbols
    {
        get
        {
            if (string.IsNullOrEmpty(Hybrid)) return Array.Empty<(string, ManaCost, ManaCost)>();
            var list = new List<(string, ManaCost, ManaCost)>();
            foreach (var tok in Hybrid.Split('}', StringSplitOptions.RemoveEmptyEntries))
            {
                var sym = tok.TrimStart('{');
                var parts = sym.Split('/');
                list.Add((sym, Half(parts[0]), Half(parts[1])));
            }
            return list;
        }
    }

    private static ManaCost Half(string h) => int.TryParse(h, out int n) ? Zero with { Generic = n }
        : string.Equals(h, "P", StringComparison.OrdinalIgnoreCase) ? Zero : Parse("{" + h + "}"); // 0.3.42 (107.4f): the life half pays no mana

    /// <summary>0.3.42 (107.4f, 119.4, D77): the life a payment's named halves cost, 2 per Phyrexian symbol paid with life ("P").</summary>
    public static int LifeFor(IReadOnlyList<string>? hybridAs)
        => hybridAs == null || hybridAs is ImmutableArray<string> { IsDefault: true } ? 0 : Numbers.Times(2, hybridAs.Count(h => string.Equals(h, "P", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The concrete costs this cost can be paid as (one half per hybrid symbol, 107.4e), in the fixed order: the first
    /// symbol's first half before its second, then the next symbol's. The first payable one is the default payment (D72).</summary>
    public IReadOnlyList<(ManaCost Cost, ImmutableArray<string> HybridAs)> Resolutions()
    {
        var hs = HybridSymbols;
        var concrete = Concrete;
        if (hs.Count == 0) return new[] { (concrete, ImmutableArray<string>.Empty) };
        var result = new List<(ManaCost, ImmutableArray<string>)>();
        void Rec(int i, ManaCost acc, ImmutableArray<string> chosen)
        {
            if (i == hs.Count) { result.Add((acc, chosen)); return; }
            var parts = hs[i].Symbol.Split('/');
            Rec(i + 1, AddPlain(acc, hs[i].First), chosen.Add(parts[0]));
            Rec(i + 1, AddPlain(acc, hs[i].Second), chosen.Add(parts[1]));
        }
        Rec(0, concrete, ImmutableArray<string>.Empty);
        return result;
    }

    /// <summary>0.3.66 (D100): <see cref="Resolutions"/> without the repeats, in the same order. Two answers that differ only in which of
    /// several identical symbols takes which half cost the same mana and the same life, so only the first of them is listed: among
    /// identical symbols the first halves come first. n identical symbols give n + 1 ways, not 2^n (Norn's Annex and 40 attackers).
    /// The first payable one is the one <see cref="Resolutions"/> gives.</summary>
    public IEnumerable<(ManaCost Cost, ImmutableArray<string> HybridAs)> DistinctResolutions()
    {
        if (TestEveryResolution) return Resolutions();
        var hs = HybridSymbols;
        // the previous identical symbol of each symbol (-1: none)
        var before = Enumerable.Range(0, hs.Count).Select(i => Enumerable.Range(0, i).LastOrDefault(j => string.Equals(hs[j].Symbol, hs[i].Symbol, StringComparison.OrdinalIgnoreCase), -1)).ToArray();
        return From(0, Concrete, ImmutableArray<string>.Empty);
        IEnumerable<(ManaCost, ImmutableArray<string>)> From(int i, ManaCost acc, ImmutableArray<string> chosen)
        {
            // a run of symbols with only one half left to take is walked here, so a long cost isn't a deep chain of iterators
            bool First(int k) => before[k] < 0 || chosen[before[k]] == hs[before[k]].Symbol.Split('/')[0];
            while (i < hs.Count && !First(i)) { acc = AddPlain(acc, hs[i].Second); chosen = chosen.Add(hs[i].Symbol.Split('/')[1]); i++; }
            if (i == hs.Count) { yield return (acc, chosen); yield break; }
            var parts = hs[i].Symbol.Split('/');
            foreach (var r in From(i + 1, AddPlain(acc, hs[i].First), chosen.Add(parts[0]))) yield return r;
            foreach (var r in From(i + 1, AddPlain(acc, hs[i].Second), chosen.Add(parts[1]))) yield return r;
        }
    }

    /// <summary>Ablation (D100): every resolution, repeats included, as before 0.3.66.</summary>
    [ThreadStatic] internal static bool TestEveryResolution;

    /// <summary>The concrete cost for one half named per hybrid symbol (a response's HybridAs); null when the names don't fit.</summary>
    public ManaCost? Resolve(IReadOnlyList<string> hybridAs)
    {
        var hs = HybridSymbols;
        if (hybridAs.Count != hs.Count) return null;
        var acc = Concrete;
        for (int i = 0; i < hs.Count; i++)
        {
            var parts = hs[i].Symbol.Split('/');
            if (string.Equals(hybridAs[i], parts[0], StringComparison.OrdinalIgnoreCase)) acc = AddPlain(acc, hs[i].First);
            else if (string.Equals(hybridAs[i], parts[1], StringComparison.OrdinalIgnoreCase)) acc = AddPlain(acc, hs[i].Second);
            else return null;
        }
        return acc;
    }

    private static ManaCost AddPlain(ManaCost a, ManaCost b) => Costs.Add(a, b) with { Hybrid = a.Hybrid }; // b is one half of a symbol

    /// <summary>The colours its symbols name (105.2, 202.2d): coloured symbols and both colours of each hybrid symbol.</summary>
    public IEnumerable<ManaColor> SymbolColors()
    {
        foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green })
            if (ForColor(c) > 0 || HybridSymbols.Any(h => h.First.ForColor(c) > 0 || h.Second.ForColor(c) > 0)) yield return c;
    }

    /// <summary>Whether a symbol is a hybrid symbol the engine implements: two different colours, {2/colour}, or (0.3.42, 107.4f)
    /// a single-colour Phyrexian symbol {colour/P}, whose halves are the colour and 2 life ("P"). Hybrid Phyrexian stays unknown.</summary>
    public static bool IsHybridSymbol(string tok)
    {
        var p = tok.ToUpperInvariant().Split('/');
        if (p.Length == 2 && p[1] == "P") return p[0].Length == 1 && "WUBRG".Contains(p[0][0]);
        if (p.Length != 2 || p[1].Length != 1 || !"WUBRG".Contains(p[1][0])) return false;
        return p[0] == "2" || (p[0].Length == 1 && "WUBRG".Contains(p[0][0]) && p[0] != p[1]);
    }

    /// <summary>0.3.42 (107.4f): holds a Phyrexian symbol ({W/P}).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool HasPhyrexian => Hybrid != null && Hybrid.Contains("/P}", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nothing to pay. A cost with {X} is not nothing until X is chosen (Costs then returns it without {X}).</summary>
    public bool IsZero => Total == 0 && X == 0;

    public int ForColor(ManaColor c) => c switch
    {
        ManaColor.White => White,
        ManaColor.Blue => Blue,
        ManaColor.Black => Black,
        ManaColor.Red => Red,
        ManaColor.Green => Green,
        ManaColor.Colorless => Colorless,
        _ => 0,
    };

    /// <summary>Parse "{1}{U}{U}", "{G}", "{2}{B}", "{C}", "{0}". {X} only where <paramref name="allowX"/> says so (a card's own mana cost, an activation
    /// cost): everywhere else it stays an unknown symbol.</summary>
    public static ManaCost Parse(string s, bool allowX = false)
    {
        int w = 0, u = 0, b = 0, r = 0, g = 0, c = 0, gen = 0, x = 0;
        var hybrid = new System.Text.StringBuilder();
        if (string.IsNullOrWhiteSpace(s)) return Zero;
        s = s.Trim();
        if (s is "0" or "") return Zero;
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] == '{')
            {
                int j = s.IndexOf('}', i);
                if (j < 0) throw new FormatException($"Bad mana cost: {s}");
                var tok = s.Substring(i + 1, j - i - 1).Trim();
                if (int.TryParse(tok, out int n)) gen = Numbers.Add(gen, n);
                else switch (tok.ToUpperInvariant())
                {
                    case "W": w++; break;
                    case "U": u++; break;
                    case "B": b++; break;
                    case "R": r++; break;
                    case "G": g++; break;
                    case "C": c++; break;
                    case "X" when allowX: x++; break;
                    case var t when IsHybridSymbol(t): hybrid.Append('{').Append(t).Append('}'); break;
                    case var t when t.Contains('P'): throw new FormatException($"Phyrexian mana symbol {{{tok}}} not implemented (O-45)");
                    default: throw new FormatException($"Unknown mana symbol {{{tok}}}");
                }
                i = j + 1;
            }
            else if (char.IsDigit(s[i]))
            {
                int j = i;
                while (j < s.Length && char.IsDigit(s[j])) j++;
                gen = Numbers.Add(gen, int.Parse(s.Substring(i, j - i)));
                i = j;
            }
            else if (char.IsWhiteSpace(s[i])) i++;
            else throw new FormatException($"Bad mana cost char '{s[i]}' in: {s}");
        }
        return new ManaCost(w, u, b, r, g, c, gen, hybrid.Length == 0 ? null : hybrid.ToString(), x);
    }

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        if (Generic > 0) sb.Append('{').Append(Generic).Append('}');
        sb.Append(new string('W', White)).Append(new string('U', Blue)).Append(new string('B', Black));
        // Use letters; ToString compact: {W} style would be verbose, use symbolic
        string s = "";
        s += Repeat("{X}", X);
        s += Generic > 0 ? "{" + Generic + "}" : "";
        s += Hybrid ?? "";
        s += Repeat("{W}", White) + Repeat("{U}", Blue) + Repeat("{B}", Black) + Repeat("{R}", Red) + Repeat("{G}", Green) + Repeat("{C}", Colorless);
        return s == "" ? "{0}" : s;
        static string Repeat(string t, int n) { var sb2 = new System.Text.StringBuilder(); for (int k = 0; k < n; k++) sb2.Append(t); return sb2.ToString(); }
    }
}

/// <summary>0.3.38 (D72, 106.6): mana with a spending restriction or a rider, kept apart from the pool's plain mana. The ability
/// that made it is named by its definition and index, so the restriction ("spend this mana only to cast ...") or the rider ("if
/// that mana is spent on ...") is read from card data. <paramref name="Restricted"/>: spendable only as that ability says.</summary>
public sealed record ManaPile(ManaColor Color, int Count, string SourceDefinitionId, int AbilityIndex, bool Restricted = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Kept = false, // E10 (500.5): not lost as steps and phases end, until end of turn
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? SourceId = null, // D97 (603.7e): the permanent that made it, only for a rider that triggers
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ManaOnly? Only = null) // D102: the restriction itself, for mana a triggered ability made (AbilityIndex -1; it may be granted by another card)
;
/// <summary>D102 (106.6): "spend this mana only to cast [Cast] or activate abilities of [Activate]": selectors as JSON, null: not that way at all.</summary>
public sealed record ManaOnly(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Cast,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Activate = null);

/// <summary>0.3.38: how much of one pile (its index in the pool's Tagged list, as the request showed it) a payment spends.</summary>
public sealed record PileUse(int Pile, int Count);

/// <summary>0.3.38: a payment's result: the pool after it, the half paid for each hybrid symbol, the piles it spent.</summary>
public sealed record ManaPaid(ManaPool After, ImmutableArray<string> HybridAs, ImmutableArray<PileUse> Spent);

/// <summary>Immutable mana pool (106.4). One entry per color + colorless, plus 0.3.38's tagged piles (empty: serialised as before).</summary>
public sealed record ManaPool(int White, int Blue, int Black, int Red, int Green, int Colorless,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<ManaPile> Tagged = default)
{
    public static readonly ManaPool Empty = new(0, 0, 0, 0, 0, 0);

    public int Total => Numbers.Hold(ExactTotal);
    /// <summary>D120: the total not held at the ceiling, for comparing it with a cost.</summary>
    internal long ExactTotal => Numbers.Exact([White, Blue, Black, Red, Green, Colorless, Tagged.IsDefaultOrEmpty ? 0 : Numbers.Sum(Tagged, p => p.Count)]);

    [System.Text.Json.Serialization.JsonIgnore] public bool HasTagged => !Tagged.IsDefaultOrEmpty;

    public int ForColor(ManaColor c) => c switch
    {
        ManaColor.White => White,
        ManaColor.Blue => Blue,
        ManaColor.Black => Black,
        ManaColor.Red => Red,
        ManaColor.Green => Green,
        ManaColor.Colorless => Colorless,
        _ => 0,
    };

    public ManaPool Add(ManaColor c, int n = 1) => c switch
    {
        ManaColor.White => this with { White = Numbers.Add(White, n) },
        ManaColor.Blue => this with { Blue = Numbers.Add(Blue, n) },
        ManaColor.Black => this with { Black = Numbers.Add(Black, n) },
        ManaColor.Red => this with { Red = Numbers.Add(Red, n) },
        ManaColor.Green => this with { Green = Numbers.Add(Green, n) },
        ManaColor.Colorless => this with { Colorless = Numbers.Add(Colorless, n) },
        _ => this,
    };

    /// <summary>Add tagged mana: into the pile from the same ability with the same colour, else a new pile at the end.</summary>
    public ManaPool AddTagged(ManaPile pile)
    {
        var list = Tagged.IsDefault ? ImmutableArray<ManaPile>.Empty : Tagged;
        for (int i = 0; i < list.Length; i++)
        {
            var p = list[i];
            if (p.Color == pile.Color && p.SourceDefinitionId == pile.SourceDefinitionId && p.AbilityIndex == pile.AbilityIndex && p.Restricted == pile.Restricted && p.Kept == pile.Kept && p.SourceId == pile.SourceId && p.Only == pile.Only)
                return this with { Tagged = list.SetItem(i, p with { Count = Numbers.Add(p.Count, pile.Count) }) };
        }
        return this with { Tagged = list.Add(pile) };
    }

    /// <summary>E10 (500.5): what is left as a step or phase ends: only mana an effect keeps until end of turn.</summary>
    public ManaPool AtStepEnd()
    {
        if (!HasTagged) return Empty;
        var kept = Tagged.Where(p => p.Kept).ToImmutableArray();
        return kept.IsEmpty ? Empty : Empty with { Tagged = kept };
    }

    /// <summary>The plain mana plus every pile <paramref name="legal"/> allows, as plain mana (for feasibility: legal mana of
    /// one colour is interchangeable).</summary>
    public ManaPool Flatten(Func<ManaPile, bool> legal)
    {
        var f = new ManaPool(White, Blue, Black, Red, Green, Colorless);
        if (Tagged.IsDefaultOrEmpty) return f;
        foreach (var p in Tagged) if (legal(p)) f = f.Add(p.Color, p.Count);
        return f;
    }

    /// <summary>Can this pool pay cost? Colored must match; {C} needs colorless; generic any. Tagged mana counts only when it
    /// has no spending restriction (a rider pile is plain mana for paying); a hybrid symbol may be paid with either half.</summary>
    public bool CanPay(ManaCost cost) => CanPay(cost, p => !p.Restricted);

    /// <summary>As CanPay, with <paramref name="legal"/> saying which piles may pay (601.2h for a spell).</summary>
    public bool CanPay(ManaCost cost, Func<ManaPile, bool> legal) => CanPay(cost, legal, 0);

    /// <summary>0.3.42 (D77): as CanPay, where a Phyrexian symbol's life half is open only while the payer has that much life
    /// (<paramref name="life"/>, 119.4: 2 per symbol). Callers that pass no life (abilities, ward, attack costs) pay mana only.</summary>
    public bool CanPay(ManaCost cost, Func<ManaPile, bool> legal, int life)
    {
        if (cost.X > 0) throw new InvalidOperationException($"{cost}: X must be chosen before paying (Costs turns it into mana)");
        var f = Flatten(legal);
        if (cost.Hybrid == null) return f.CanPayPlain(cost);
        foreach (var r in cost.DistinctResolutions()) if (ManaCost.LifeFor(r.HybridAs) <= Math.Max(0, life) && f.CanPayPlain(r.Cost)) return true;
        return false;
    }

    private bool CanPayPlain(ManaCost cost)
    {
        if (White < cost.White || Blue < cost.Blue || Black < cost.Black ||
            Red < cost.Red || Green < cost.Green || Colorless < cost.Colorless) return false;
        return Numbers.Exact([White, Blue, Black, Red, Green, Colorless]) >= cost.Concrete.ExactTotal; // each colour covers its own: what is left covers the generic part
    }

    /// <summary>Pay with plain mana and unrestricted piles (the engine's default rule; see Pay). Null if unpayable.</summary>
    public ManaPool? TryPay(ManaCost cost, Dictionary<ManaColor, int>? genericFrom = null)
        => Pay(cost, genericFrom, null, null, p => p.Restricted ? -1 : 2)?.After;

    /// <summary>0.3.38 (D72): pay <paramref name="cost"/>. Hybrid: the halves named in <paramref name="hybridAs"/>, else the first
    /// payable resolution (ManaCost.Resolutions' order). Piles: <paramref name="rank"/> gives each tagged pile its place (-1: may
    /// not pay; 0 and 1: before plain mana; 2: after it; ties in pile order). Named piles (<paramref name="fromPiles"/>): exactly
    /// those, coloured symbols of their colour first; then plain mana pays the rest. Otherwise coloured symbols are paid from the
    /// ranked piles before plain mana, then plain, then the late piles; generic from the early piles, then plain mana
    /// (<paramref name="genericFrom"/> when given, else the largest remaining plain amounts first, ties in WUBRGC order), then the
    /// late piles. With no tagged mana this is the rule before 0.3.38, unchanged.</summary>
    public ManaPaid? Pay(ManaCost cost, Dictionary<ManaColor, int>? genericFrom, IReadOnlyList<string>? hybridAs,
        IReadOnlyList<PileUse>? fromPiles, Func<ManaPile, int> rank, int life = 0)
    {
        if (hybridAs is { Count: > 0 } || cost.Hybrid != null)
        {
            if (hybridAs is { Count: > 0 })
            {
                if (cost.Resolve(hybridAs) is not ManaCost named || ManaCost.LifeFor(hybridAs) > Math.Max(0, life)) return null;
                return PayConcrete(named, genericFrom, fromPiles, rank) is { } p1 ? new ManaPaid(p1.After, hybridAs.ToImmutableArray(), p1.Spent) : null;
            }
            foreach (var r in cost.DistinctResolutions())
                if (ManaCost.LifeFor(r.HybridAs) <= Math.Max(0, life) && PayConcrete(r.Cost, genericFrom, fromPiles, rank) is { } p2) return new ManaPaid(p2.After, r.HybridAs, p2.Spent);
            return null;
        }
        return PayConcrete(cost, genericFrom, fromPiles, rank) is { } p3 ? new ManaPaid(p3.After, ImmutableArray<string>.Empty, p3.Spent) : null;
    }

    private (ManaPool After, ImmutableArray<PileUse> Spent)? PayConcrete(ManaCost cost, Dictionary<ManaColor, int>? genericFrom,
        IReadOnlyList<PileUse>? fromPiles, Func<ManaPile, int> rank)
    {
        var plain = new ManaPool(White, Blue, Black, Red, Green, Colorless);
        if (Tagged.IsDefaultOrEmpty)
        {
            if (fromPiles is { Count: > 0 }) return null;
            return plain.TryPayPlain(cost, genericFrom) is ManaPool a ? (a, ImmutableArray<PileUse>.Empty) : null;
        }
        var left = Tagged.Select(p => p.Count).ToArray();
        var need = new int[6];
        for (int c = 0; c < 6; c++) need[c] = cost.ForColor((ManaColor)c);
        long generic = cost.Generic; // 64 bits: the player names the piles and amounts taken off it
        var spent = new int[left.Length];
        void Use(int i, int n) { left[i] -= n; spent[i] += n; }
        ManaPool Rest(ManaPool p)
        {
            var b = ImmutableArray.CreateBuilder<ManaPile>();
            for (int i = 0; i < left.Length; i++) if (left[i] > 0) b.Add(Tagged[i] with { Count = left[i] });
            return p with { Tagged = b.Count == 0 ? default : b.ToImmutable() };
        }
        ImmutableArray<PileUse> Spent() => Enumerable.Range(0, spent.Length).Where(i => spent[i] > 0).Select(i => new PileUse(i, spent[i])).ToImmutableArray();
        if (fromPiles is { Count: > 0 })
        {
            foreach (var u in fromPiles)
            {
                if (u.Pile < 0 || u.Pile >= left.Length || u.Count <= 0 || u.Count > left[u.Pile] || rank(Tagged[u.Pile]) < 0) return null;
                int c = (int)Tagged[u.Pile].Color;
                int col = Math.Min(u.Count, need[c]);
                need[c] -= col;
                generic -= u.Count - col;
                Use(u.Pile, u.Count);
            }
            if (generic < 0) return null; // more mana named than the cost takes
            var restCost = new ManaCost(need[0], need[1], need[2], need[3], need[4], need[5], (int)generic);
            return plain.TryPayPlain(restCost, genericFrom) is ManaPool a2 ? (Rest(a2), Spent()) : null;
        }
        var order = Enumerable.Range(0, left.Length).Where(i => rank(Tagged[i]) >= 0).OrderBy(i => rank(Tagged[i])).ThenBy(i => i).ToList();
        var early = order.Where(i => rank(Tagged[i]) < 2).ToList();
        var late = order.Where(i => rank(Tagged[i]) >= 2).ToList();
        var pl = new[] { White, Blue, Black, Red, Green, Colorless };
        for (int c = 0; c < 6; c++)
        {
            foreach (var i in early) { if (need[c] == 0) break; if ((int)Tagged[i].Color != c) continue; int n = Math.Min(left[i], need[c]); Use(i, n); need[c] -= n; }
            { int n = Math.Min(pl[c], need[c]); pl[c] -= n; need[c] -= n; }
            foreach (var i in late) { if (need[c] == 0) break; if ((int)Tagged[i].Color != c) continue; int n = Math.Min(left[i], need[c]); Use(i, n); need[c] -= n; }
            if (need[c] > 0) return null;
        }
        if (genericFrom != null)
        {
            long sum = 0;
            foreach (var kv in genericFrom)
            {
                int c = (int)kv.Key;
                if (c < 0 || c > 5 || kv.Value < 0 || kv.Value > pl[c]) return null;
                pl[c] -= kv.Value; sum += kv.Value;
            }
            if (sum > generic) return null;
            generic -= sum;
            foreach (var i in early.Concat(late)) { if (generic == 0) break; int n = (int)Math.Min(left[i], generic); Use(i, n); generic -= n; }
        }
        else
        {
            foreach (var i in early) { if (generic == 0) break; int n = (int)Math.Min(left[i], generic); Use(i, n); generic -= n; }
            var piles = Enumerable.Range(0, 6).Select(c => (c: (ManaColor)c, n: pl[c])).ToArray();
            Array.Sort(piles, (a, b2) => b2.n.CompareTo(a.n) != 0 ? b2.n.CompareTo(a.n) : a.c.CompareTo(b2.c));
            for (int k = 0; k < piles.Length && generic > 0; k++) { int take = (int)Math.Min(piles[k].n, generic); pl[(int)piles[k].c] -= take; generic -= take; }
            foreach (var i in late) { if (generic == 0) break; int n = (int)Math.Min(left[i], generic); Use(i, n); generic -= n; }
        }
        if (generic != 0) return null;
        return (Rest(new ManaPool(pl[0], pl[1], pl[2], pl[3], pl[4], pl[5])), Spent());
    }

    /// <summary>
    /// Pay a cost with no hybrid symbols from the plain mana only, consuming colored first then generic from the largest
    /// remaining piles (deterministic). Null if unpayable. Caller may supply an explicit generic allocation via
    /// <paramref name="genericFrom"/> for decision control. (The rule before 0.3.38.)
    /// </summary>
    private ManaPool? TryPayPlain(ManaCost cost, Dictionary<ManaColor, int>? genericFrom = null)
    {
        if (!CanPayPlain(cost)) return null;
        int w = White - cost.White, u = Blue - cost.Blue, b = Black - cost.Black,
            r = Red - cost.Red, g = Green - cost.Green, c = Colorless - cost.Colorless;
        int need = cost.Generic;
        if (genericFrom != null)
        {
            foreach (var kv in genericFrom)
            {
                int avail = kv.Key switch
                {
                    ManaColor.White => w, ManaColor.Blue => u, ManaColor.Black => b,
                    ManaColor.Red => r, ManaColor.Green => g, ManaColor.Colorless => c, _ => 0,
                };
                if (kv.Value < 0 || kv.Value > avail) return null;
            }
            long sum = Numbers.Exact(genericFrom.Values.ToArray());
            if (sum != need) return null;
            foreach (var kv in genericFrom)
            {
                switch (kv.Key)
                {
                    case ManaColor.White: w -= kv.Value; break;
                    case ManaColor.Blue: u -= kv.Value; break;
                    case ManaColor.Black: b -= kv.Value; break;
                    case ManaColor.Red: r -= kv.Value; break;
                    case ManaColor.Green: g -= kv.Value; break;
                    case ManaColor.Colorless: c -= kv.Value; break;
                }
            }
            return new ManaPool(w, u, b, r, g, c);
        }
        // Deterministic auto-pay: drain in WUBRGC order? Better drain largest first for stability,
        // but keep deterministic: order by remaining desc then enum order.
        var piles = new (ManaColor c, int n)[] { (ManaColor.White, w), (ManaColor.Blue, u), (ManaColor.Black, b), (ManaColor.Red, r), (ManaColor.Green, g), (ManaColor.Colorless, c) };
        Array.Sort(piles, (a, b2) => b2.n.CompareTo(a.n) != 0 ? b2.n.CompareTo(a.n) : a.c.CompareTo(b2.c));
        for (int k = 0; k < piles.Length && need > 0; k++)
        {
            int take = Math.Min(piles[k].n, need);
            piles[k].n -= take; need -= take;
        }
        if (need != 0) return null; // unreachable given CanPay
        foreach (var p in piles)
        {
            switch (p.c)
            {
                case ManaColor.White: w = p.n; break;
                case ManaColor.Blue: u = p.n; break;
                case ManaColor.Black: b = p.n; break;
                case ManaColor.Red: r = p.n; break;
                case ManaColor.Green: g = p.n; break;
                case ManaColor.Colorless: c = p.n; break;
            }
        }
        return new ManaPool(w, u, b, r, g, c);
    }
}
