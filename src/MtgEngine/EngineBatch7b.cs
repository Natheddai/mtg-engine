using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>Card batch 7b (122.1, 122.2): one kind of counter with a name of its own on an object ("charge", "gold") and how many. The object
/// keeps a list ordered by name (ordinal), null when it has none, so older logs and states keep their bytes.</summary>
public sealed record NamedCounter(string Name, int Count);

/// <summary>122.1: a counter is a marker; a name without rules of its own is data. Names the rules give a meaning are never taken as plain
/// markers: they need their rule built (122.1a-j), so they are refused by name.</summary>
public static class NamedCounters
{
    /// <summary>Counter names with a rule of their own: +1/+1 and -1/-1 (122.1a), keyword counters (122.1b), shield, stun, finality, hone,
    /// loyalty, defense, lore (122.1c-j, 714.3) and the counters players get (poison, rad, experience, energy, ticket).</summary>
    public static readonly string[] Ruled =
    {
        "deathtouch", "decayed", "defense", "double strike", "energy", "exalted", "experience", "finality", "first strike", "flying", "haste",
        "hexproof", "hone", "indestructible", "lifelink", "lore", "loyalty", "m1m1", "menace", "p1p1", "poison", "rad", "reach", "shadow",
        "shield", "stun", "ticket", "trample", "vigilance",
    };
    public const string Pattern = "^[a-z]+([ -][a-z]+)*$";

    /// <summary>A well-formed name: lower-case letters, single inner spaces or hyphens.</summary>
    public static bool WellFormed(string s) => !s.EndsWith('\n') && System.Text.RegularExpressions.Regex.IsMatch(s, Pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    /// <summary>A plain marker: well formed and without a rule of its own.</summary>
    public static bool IsNamed(string? s) => s != null && WellFormed(s) && !Ruled.Contains(s, StringComparer.Ordinal);

    /// <summary>How many counters of this kind the object has: p1p1 and hone have their own fields, every other name is in the list.</summary>
    public static int CountOf(GameObject o, string name) => name switch
    {
        "p1p1" => o.PlusOneCounters,
        "hone" => o.HoneCounters,
        _ => o.Counters is { } l ? l.Where(c => c.Name == name).Select(c => c.Count).FirstOrDefault() : 0,
    };

    /// <summary>The object with exactly <paramref name="count"/> counters of that name (0 removes the entry; an empty list is null).</summary>
    public static GameObject Set(GameObject o, string name, int count)
    {
        var rest = (o.Counters ?? ImmutableArray<NamedCounter>.Empty).Where(c => c.Name != name);
        if (count > 0) rest = rest.Append(new NamedCounter(name, count));
        var l = rest.OrderBy(c => c.Name, StringComparer.Ordinal).ToImmutableArray();
        return o with { Counters = l.IsEmpty ? null : l };
    }

    /// <summary>The event that leaves the object with this many counters of the kind (absolute, I3; p1p1 has no kind on the event).</summary>
    internal static CounterChangedEvent Changed(GameObject o, string name, int newCount) => new(0, o.Id, newCount, name == "p1p1" ? null : name);

    /// <summary>What a player sees on a permanent (public, 122.1): hone and named counters; null when there are none.</summary>
    internal static ImmutableArray<NamedCounter>? Visible(GameObject o)
    {
        var l = o.Counters ?? ImmutableArray<NamedCounter>.Empty;
        if (o.HoneCounters > 0) l = l.Add(new NamedCounter("hone", o.HoneCounters)).OrderBy(c => c.Name, StringComparer.Ordinal).ToImmutableArray();
        return l.IsEmpty ? null : l;
    }
}

/// <summary>Card batch 7b: the static modifyPT amounts that read the source's counters or the affected creature (611.3a, 613.4c). They run in
/// layer 7c and read only layer 2-6 output, so no 613.8 loop.</summary>
internal static class Batch7bAmounts
{
    /// <summary>TEST-ONLY ablations: the chosen type is dropped from a static or a cast trigger; a creature counts once per shared type;
    /// every attached permanent counts; the affected creature counts itself; a copy doesn't trigger "cast or copy"; named counters
    /// are not read.</summary>
    [Flags] internal enum Ablation { None = 0, ChosenUnbound = 1, OncePerType = 2, AnyAttachment = 4, CountsItself = 8, CopyIgnored = 16, CountersUnread = 32, KeywordKept = 64, CountersSurviveMove = 128 }
    internal static Ablation Test { get; set; }
    internal static bool Off(Ablation a) => (Test & a) != 0;

    /// <summary>The chosen type or colour of a static's or a trigger's source, bound into its selector (607.2d: linked to the object that
    /// made the choice, so each banner uses its own; no choice made: the placeholder stays and matches nothing).</summary>
    internal static Selector Bind(Selector s, GameObject src) => Off(Ablation.ChosenUnbound) ? s : Selectors.BindChosen(s, src.ChosenType, src.ChosenColor);

    /// <summary>One computed amount for one affected object, or null when the kind is not one of this batch's.</summary>
    internal static int? Read(JsonElement a, GameObject src, int you, GameObject affected, GameState state, CardDatabase cards)
    {
        int times = a.TryGetProperty("times", out var tm) && tm.TryGetInt32(out int t) ? t : 1;
        switch (a.GetProperty("kind").GetString())
        {
            case "countersOn": // "for each charge counter on ~"
                return Off(Ablation.CountersUnread) ? 0 : times * NamedCounters.CountOf(src, a.GetProperty("counter").GetString()!);
            case "attachedTo": // "for each Aura and Equipment attached to it" (301.5, 303.4), whoever controls it
                {
                    var sel = EffectHooks.ParseSelectorCached(a.GetProperty("of").GetRawText());
                    var ctx = new SelectorContext(src.Id, you);
                    int n = 0;
                    foreach (var id in state.Battlefield)
                        if (state.Objects.TryGetValue(id, out var o) && EffectHooks.HostOf(o, state)?.Id == affected.Id
                            && (Off(Ablation.AnyAttachment) || Selectors.Matches(sel, Amounts.PermanentCandidate(o, state, cards, colors: false), ctx))) n++;
                    return times * n;
                }
            case "sharesType": // "for each other creature you control that shares a creature type with it" (205.3m)
                {
                    var mine = CreatureTypes(affected, state, cards);
                    if (mine.Count == 0) return 0;
                    var sel = EffectHooks.ParseSelectorCached(a.GetProperty("of").GetRawText());
                    int n = 0;
                    foreach (var o in Amounts.Matching(sel, src.Id, you, state, cards))
                    {
                        if (o.Id == affected.Id && !Off(Ablation.CountsItself)) continue;
                        int shared = CreatureTypes(o, state, cards).Count(mine.Contains);
                        n += Off(Ablation.OncePerType) ? shared : Math.Min(1, shared);
                    }
                    return times * n;
                }
            default: return null;
        }
    }

    private static HashSet<string> CreatureTypes(GameObject o, GameState state, CardDatabase cards)
        => EffectHooks.DerivedTypes(o, state, cards).subtypes.Select(SubtypeTable.Normalize).Where(s => SubtypeTable.Creature.Contains(s, StringComparer.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
}
