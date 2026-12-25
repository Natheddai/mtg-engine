// Changeling (0.3.72, schema v0.46, DECISIONS D106; ruling ENGINE-2026-12-24-small-shapes, slice B): Taurean Mauler.
using System;
using System.Collections.Generic;
using System.Linq;

namespace MtgEngine;

/// <summary>702.73a, 604.3: a card with changeling is every creature type, in every zone. The loader puts one mark beside the printed subtypes, so everything that starts from them
/// (layer 4, a copy, the last known information, a card in a library) has it, and losing all abilities (layer 6) takes nothing away. The mark is never spelled out as 300 words: the
/// derived types are read for every creature in every check. Who asks whether something has a subtype asks <see cref="Has"/>; who needs its creature types asks <see cref="Of"/> and
/// <see cref="Shares"/>.</summary>
public static class Changeling
{
    internal const string Since = DslVocabulary.Batch14Since;
    /// <summary>The mark. A player sees it among a permanent's or a card's subtypes (PlayerApi 1.27.0).</summary>
    public const string Every = "every creature type";

    /// <summary>TEST-ONLY ablations (ChangelingTests): nobody reads the mark; not in a zone other than the battlefield; "shares a creature type" doesn't read it.</summary>
    [Flags] internal enum Ablation { None = 0, Unread = 1, NotInOtherZones = 2, SharesUnread = 4 }
    internal static Ablation Test { get; set; }

    internal static List<string> Mark(List<string> subtypes, List<string>? keywords)
        => keywords?.Contains(Keywords.Changeling) == true ? subtypes.Append(Every).ToList() : new List<string>(subtypes);

    /// <summary>Whether an object with these subtypes has the subtype. Creature types only: never Equipment, Aura or a land type (205.3m). <see cref="Every"/> as the one asked for
    /// (a changeling host, EquipmentRules.BindHost) is "any creature type at all".</summary>
    internal static bool Has(IReadOnlyList<string> subtypes, string type, CandidateKind kind = CandidateKind.Permanent)
    {
        if (type == Every) return subtypes.Any(t => t == Every || GameEngine.CreatureTypeNames.Contains(t));
        for (int i = 0; i < subtypes.Count; i++) if (subtypes[i] == type) return true;
        for (int i = 0; i < subtypes.Count; i++)
            if (subtypes[i] == Every)
                return GameEngine.CreatureTypeNames.Contains(type) && (Test & Ablation.Unread) == 0 && (kind != CandidateKind.Card || (Test & Ablation.NotInOtherZones) == 0);
        return false;
    }

    /// <summary>The creature types among the subtypes; for a changeling the mark alone.</summary>
    internal static HashSet<string> Of(IEnumerable<string>? subtypes)
    {
        var l = (subtypes ?? Array.Empty<string>()).Select(SubtypeTable.Normalize).Where(t => t == Every || GameEngine.CreatureTypeNames.Contains(t)).ToHashSet(StringComparer.Ordinal);
        return l.Contains(Every) ? new HashSet<string>(StringComparer.Ordinal) { Every } : l;
    }

    /// <summary>How many creature types two objects share, their types as <see cref="Of"/> gives them (every one: 1, enough for "shares a creature type").</summary>
    internal static int Shares(HashSet<string> a, HashSet<string> b)
        => a.Count == 0 || b.Count == 0 ? 0 : (a.Contains(Every) || b.Contains(Every)) && (Test & Ablation.SharesUnread) == 0 ? 1 : a.Count(b.Contains);

    /// <summary>205.1a: taking one creature type from an object that is every creature type leaves it all the others.</summary>
    internal static void Remove(List<string> subtypes, string type)
    {
        if (GameEngine.CreatureTypeNames.Contains(type) && subtypes.Remove(Every)) subtypes.AddRange(SubtypeTable.Creature.Where(t => !subtypes.Contains(t)));
        subtypes.Remove(type);
    }
}
