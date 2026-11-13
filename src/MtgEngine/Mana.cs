using System;
using System.Collections.Generic;
using System.Linq;
// Mana model — CR 106 (Mana), 107.4 (colorless), 202 (mana cost).
// Colored WUBRG, colorless C, generic N. Pool empties each step/phase (106.4).
namespace MtgEngine;

public enum ManaColor { White, Blue, Black, Red, Green, Colorless }

/// <summary>Immutable mana cost. Generic can be paid with any mana; {C} needs colorless.</summary>
public sealed record ManaCost(int White, int Blue, int Black, int Red, int Green, int Colorless, int Generic)
{
    public static readonly ManaCost Zero = new(0, 0, 0, 0, 0, 0, 0);

    public int Total => White + Blue + Black + Red + Green + Colorless + Generic;

    public bool IsZero => Total == 0;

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

    /// <summary>Parse "{1}{U}{U}", "{G}", "{2}{B}", "{C}", "{0}". X not supported in Phase 1.</summary>
    public static ManaCost Parse(string s)
    {
        int w = 0, u = 0, b = 0, r = 0, g = 0, c = 0, gen = 0;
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
                if (int.TryParse(tok, out int n)) gen += n;
                else switch (tok.ToUpperInvariant())
                {
                    case "W": w++; break;
                    case "U": u++; break;
                    case "B": b++; break;
                    case "R": r++; break;
                    case "G": g++; break;
                    case "C": c++; break;
                    default: throw new FormatException($"Unknown mana symbol {{{tok}}}");
                }
                i = j + 1;
            }
            else if (char.IsDigit(s[i]))
            {
                int j = i;
                while (j < s.Length && char.IsDigit(s[j])) j++;
                gen += int.Parse(s.Substring(i, j - i));
                i = j;
            }
            else if (char.IsWhiteSpace(s[i])) i++;
            else throw new FormatException($"Bad mana cost char '{s[i]}' in: {s}");
        }
        return new ManaCost(w, u, b, r, g, c, gen);
    }

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        if (Generic > 0) sb.Append('{').Append(Generic).Append('}');
        sb.Append(new string('W', White)).Append(new string('U', Blue)).Append(new string('B', Black));
        // Use letters; ToString compact: {W} style would be verbose, use symbolic
        string s = "";
        s += Generic > 0 ? "{" + Generic + "}" : "";
        s += Repeat("{W}", White) + Repeat("{U}", Blue) + Repeat("{B}", Black) + Repeat("{R}", Red) + Repeat("{G}", Green) + Repeat("{C}", Colorless);
        return s == "" ? "{0}" : s;
        static string Repeat(string t, int n) { var sb2 = new System.Text.StringBuilder(); for (int k = 0; k < n; k++) sb2.Append(t); return sb2.ToString(); }
    }
}

/// <summary>Immutable mana pool (106.4). One entry per color + colorless.</summary>
public sealed record ManaPool(int White, int Blue, int Black, int Red, int Green, int Colorless)
{
    public static readonly ManaPool Empty = new(0, 0, 0, 0, 0, 0);

    public int Total => White + Blue + Black + Red + Green + Colorless;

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
        ManaColor.White => this with { White = White + n },
        ManaColor.Blue => this with { Blue = Blue + n },
        ManaColor.Black => this with { Black = Black + n },
        ManaColor.Red => this with { Red = Red + n },
        ManaColor.Green => this with { Green = Green + n },
        ManaColor.Colorless => this with { Colorless = Colorless + n },
        _ => this,
    };

    /// <summary>Can this pool pay cost? Colored must match; {C} needs colorless; generic any.</summary>
    public bool CanPay(ManaCost cost)
    {
        if (White < cost.White || Blue < cost.Blue || Black < cost.Black ||
            Red < cost.Red || Green < cost.Green || Colorless < cost.Colorless) return false;
        int leftover = (White - cost.White) + (Blue - cost.Blue) + (Black - cost.Black) +
                       (Red - cost.Red) + (Green - cost.Green) + (Colorless - cost.Colorless);
        return leftover >= cost.Generic;
    }

    /// <summary>
    /// Pay cost, consuming colored first then generic from the largest remaining piles
    /// (deterministic). Returns null if unpayable. Caller may supply an explicit
    /// generic allocation via <paramref name="genericFrom"/> for decision control.
    /// </summary>
    public ManaPool? TryPay(ManaCost cost, Dictionary<ManaColor, int>? genericFrom = null)
    {
        if (!CanPay(cost)) return null;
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
            int sum = 0; foreach (var v in genericFrom.Values) sum += v;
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
