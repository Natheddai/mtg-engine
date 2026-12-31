using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>E8a (ruling ENGINE-2026-12-23-e8a-storied-statics).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (row 8): additional land plays ignored. Never set by engine code.</summary>
    internal static bool TestNoExtraLands { get; set; }

    /// <summary>TEST-ONLY ablations (E8a row 1): no story is ever given; an open trigger group doesn't delay the check; the check waits
    /// for state-based actions.</summary>
    internal static bool TestNoStory { get; set => field = EffectHooks.AnewAfter(value); }
    internal static bool TestStoryLate { get; set => field = EffectHooks.AnewAfter(value); }

    /// <summary>E8a row 1 (702.195a, c): a player with a storied permanent and three or more permanents that are artifacts, Sagas or
    /// legendary (each counted once) has an enduring story from this moment. Asked after every committed event or simultaneous group,
    /// before that event's triggers are looked for and before state-based actions; never in replay (the logged event is the fact).</summary>
    private void CheckStory(bool atSba = false)
    {
        if (_group != null || TestNoStory || TestStoryLate && !atSba) return;
        if (!MayBeStoried()) return;
        foreach (var p in State.Players)
            if (p.IsAlive && !p.HasEnduringStory && StoryHolds(p.Index)) Append(new EnduringStoryEvent(0, p.Index));
    }
    /// <summary>TEST-ONLY: CheckStory works out every permanent's keywords each time, as before the shortcut (the comparison run).</summary>
    internal static bool TestStoryNoShortcut { get; set => field = EffectHooks.AnewAfter(value); }
    /// <summary>Whether any permanent could have storied now, without working out layers: its own definition (the copied one for a
    /// copy, 707.2) prints it, or an effect gives it (layer 6). It may say yes when "loses all abilities" or a copy's exception takes the
    /// keyword away; StoryHolds then decides. It never says no when a permanent has it.</summary>
    private bool MayBeStoried()
    {
        if (TestStoryNoShortcut) return true;
        if (EffectFacts.ForMany(State) is { } many) { if (many.Storied) return true; }
        else foreach (var e in State.ContinuousEffects) if (string.Equals(e.Keyword, Keywords.Storied, StringComparison.OrdinalIgnoreCase)) return true;
        if (!Cards.AnyStoried) return false;
        foreach (var g in TokenGroups.Each(State)) if (PrintsStoried(g.Rep)) return true;
        return false;
    }
    private bool PrintsStoried(GameObject o)
        => Cards.TryGet(EffectHooks.CopyEntryFor(o, State)?.CopiedDefId ?? o.DefinitionId, out var d) && d != null && EffectHooks.PrintedHasKeyword(d, Keywords.Storied);
    /// <summary>TEST-ONLY (check-card): give a player the designation, logged like the real one.</summary>
    internal void TestGiveStory(int player) => Append(new EnduringStoryEvent(0, player));
    private bool StoryHolds(int player)
    {
        if (State.Battlefield.Length < 3) return false;
        bool storied = false;
        foreach (var g in TokenGroups.Each(State)) if (HasKeyword(g.Rep, Keywords.Storied) && Ctl(g.Rep) == player) { storied = true; break; }
        if (!storied) return false;
        int n = 0;
        foreach (var g in TokenGroups.Each(State))
        {
            var o = g.Rep;
            if (Ctl(o) != player) continue;
            var v = Amounts.PermanentCandidate(o, State, Cards, colors: false).View;
            if (v.Types.Contains("Artifact") || v.Subtypes!.Contains("Saga") || v.Supertypes!.Contains("Legendary")) n += g.Count; // a count of permanents on the battlefield
        }
        return n >= 3;
    }

    /// <summary>TEST-ONLY ablation (row 4): the card is found wherever it is now, not only in the graveyard it went to.</summary>
    internal static bool TestDiedCardAnywhere;
    /// <summary>E8a row 4 (400.7e, 603.10a): the object the permanent `oldId` became when it died, if it is still that card in its owner's
    /// graveyard. A token's is gone (111.7), and a card that left the graveyard and came back is a new object (400.7).</summary>
    private int? DiedCardInGraveyard(int? oldId)
    {
        if (oldId is not int old) return null;
        for (int k = _log.Count - 1; k >= 0; k--)
            if (_log[k] is ObjectMovedZoneEvent mv && mv.OldObjectId == old)
            {
                if (HiddenPrefixMove(k, mv)) return null; // D67: dying is public, so a sandbox may read it from before its start; a hidden move answers nothing
                int id = mv.NewObject.Id;
                if (TestDiedCardAnywhere) return State.Objects.Values.Where(o => o.DefinitionId == mv.NewObject.DefinitionId && o.OwnerIndex == mv.NewObject.OwnerIndex && o.Zone != Zone.Hand).Select(o => (int?)o.Id).LastOrDefault();
                return mv.NewObject.Zone == Zone.Graveyard && State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Graveyard && !o.IsToken
                    && State.Players[o.OwnerIndex].Graveyard.Contains(id) ? id : null;
            }
        return null;
    }

    /// <summary>TEST-ONLY: several permanents go to the graveyard in one event (a trigger group, as one "destroy all" is).</summary>
    internal void TestMoveTogether(params int[] ids)
    {
        OpenGroup(ExileGroupKind, State, ids.ToImmutableHashSet());
        ContinueMoves(ids.Select(id => new MoveIntent(id, Zone.Graveyard, null, "test hook", null, false, false, null)).ToImmutableArray(), new CloseGroupTail(ExileGroupKind, NoTail.Instance));
        if (Paused()) return;
        Pending = null; AutoAdvance();
    }

    /// <summary>TEST-ONLY ablation (row 5): the N permanents of one cost are sacrificed one event after another.</summary>
    internal static bool TestSacrificeOneByOne;

    /// <summary>TEST-ONLY ablation (row 10): inside a simultaneous event the additional triggers are counted at once, not at its end.</summary>
    internal static bool TestExtraNotAtClose;
    /// <summary>E8a row 10 (603.2d): the additional instances of a queued trigger, each queued and logged like the first (I7) and so with
    /// targets and choices of its own (603.3d). <paramref name="lookBack"/>: the state a leaves-the-battlefield trigger looks back at
    /// (603.10a), so both its source and what doubles it are read there (ruling 2019-01-25, Teysa Karlov: "at the same time").</summary>
    private void QueueExtra(QueuedTrigger q, GameState? lookBack)
    {
        for (int n = EffectHooks.ExtraTriggers(q.SourceObjectId, lookBack ?? State, Cards); n > 0; n--)
            Append(new TriggerQueuedEvent(0, q with { TriggerId = State.NextTriggerId }));
    }

    /// <summary>Row 8 (305.2, 305.2a-b): the one reader of "how many lands may this player play this turn": one, plus what was granted.
    /// Used by the offer list and by the play check.</summary>
    internal static bool HasLandPlayLeft(PlayerState p) => p.LandsPlayedThisTurn < 1 + (TestNoExtraLands ? 0 : p.ExtraLandsThisTurn);
}
