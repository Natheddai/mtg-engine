// Riot (0.3.72, schema v0.46, DECISIONS D106; ruling ENGINE-2026-12-24-small-shapes, slice B): Rhythm of the Wild.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>702.136a: "you may have this permanent enter with an additional +1/+1 counter on it. If you don't, it gains haste": an entry replacement (614.1c, 614.12) with one choice, asked of the
/// player the permanent enters under. Printed (the keyword `riot`), the loader makes it a self entry of the card, one for each time it is there; given to others (Rhythm of the Wild), it is an
/// entry of scope `other`. Each instance is asked by itself (702.136b).</summary>
internal static class Riot
{
    internal const string Node = "riot", Since = DslVocabulary.Batch14Since, Rule = "702.136a", Counter = "+1/+1 counter", Haste = "haste", HasteKind = "riotHaste";
    internal static readonly ImmutableArray<string> Options = ImmutableArray.Create(Counter, Haste);

    /// <summary>The keyword as printed, as the entry replacement it is.</summary>
    internal static List<ReplacementDef>? Lower(List<ReplacementDef>? replacements, List<string>? keywords)
    {
        int n = keywords?.Count(k => k == Keywords.Riot) ?? 0;
        return n == 0 ? replacements : (replacements ?? new List<ReplacementDef>()).Concat(Enumerable.Range(0, n).Select(_ => new ReplacementDef(DslVocabulary.EntryEvent, "self", null, null, Node, 0, false, null, null, "indefinite"))).ToList();
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (RiotTests): the haste comes only after the permanent has entered and its triggers were looked for; the haste lasts until end of turn.</summary>
    [Flags] internal enum RiotAblation { None = 0, NoHaste = 1, HasteThisTurn = 2 }
    internal static RiotAblation TestRiotAblation { get; set; }

    /// <summary>The haste chosen in the pass, right after the move and its applications and before anything looks at the new permanent: a layer-6 entry on that object with no end. It
    /// stays when Rhythm of the Wild leaves or the creature changes hands, isn't a copiable value (707.2), and ends with the object.</summary>
    private void CommitRiotHaste(ReplacementOutcome outcome)
    {
        if (outcome.Event is not ObjectMovedZoneEvent mv || mv.NewObject.Zone != Zone.Battlefield || (TestRiotAblation & RiotAblation.NoHaste) != 0) return;
        foreach (var _ in outcome.Applied.Where(a => a.Kind == Riot.HasteKind))
        {
            int seq = _seq; // 613.7b
            Append(new ContinuousCreatedEvent(0, new ContinuousEffectEntry(State.NextContinuousId, mv.NewObject.Id, mv.NewObject.DefinitionId, "grantKeyword", 0, 0, "self",
                (TestRiotAblation & RiotAblation.HasteThisTurn) != 0 ? "untilEndOfTurn" : "indefinite", null, false, seq, Keyword: Keywords.Haste,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(mv.NewObject.Id), CreatedTurn: State.TurnNumber)));
        }
    }
}
