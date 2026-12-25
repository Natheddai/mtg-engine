using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.49 (v0.33, walkthrough 2026-12-18-batch6a-part2 §4, ruling ENGINE-2026-12-18-batch6a-part3, D84): zone returns.
/// (1) A chosen target card in your graveyard, to your hand or the battlefield (Buried Ruin, Haven of the Spirit Dragon, Forge Anew,
/// Ironsoul Enforcer); an ability that works from the graveyard returns its own card (Earthquake Dragon). (2) A return to the
/// battlefield is an ordinary routed move (I5, I6): replacements may apply and pause it (616.1, I18); the card enters as a new object
/// (400.7: summoning sick, 302.6; no counters or damage; its enters abilities trigger, 603.6a). (3) A blink is an exile, then "that
/// card": the previous effect's targets, found by their move events (the log records each old and new id), still in exile and not
/// tokens (111.8). (4) A delayed return (603.7) and a linked exile ("until ~ leaves the battlefield", 610.3) are exile links in state
/// (ExileLinkCreatedEvent/ExileLinkEndedEvent, I3, I4, never on an object, I10): the delayed trigger names its link; the linked returns
/// are made by one watcher (LinkedReturnStep) as soon as the link's source is no longer that permanent on the battlefield.</summary>
/// <summary>0.3.50 (review F2): after the moves of one simultaneous event opened as a trigger group: close it (watchers checked once,
/// I22), then the rest.</summary>
internal sealed record CloseGroupTail(string Kind, ReplacementTail Inner) : ReplacementTail;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (ZoneReturnTests): NoLinkedReturn = the linked-exile watcher never returns anything;
    /// IgnoreSourceGone = Banishing Light's exile happens even if it left before its trigger resolved (610.3b ruling ignored);
    /// TokensReturn = an exiled token is returned (111.8 ignored). 0.3.50: LinksOneByOne = the watcher ends one link per pass, so
    /// two links ended by one event return their cards in two moves (610.3d ignored, review F1); ExileOneByOne = a blink's exile
    /// of several targets is one move after another, each its own event (603.10a look-back lost, review F2).</summary>
    [Flags] internal enum ZoneReturnAblation { None = 0, NoLinkedReturn = 1, IgnoreSourceGone = 2, TokensReturn = 4, LinksOneByOne = 8, ExileOneByOne = 16 }
    internal static ZoneReturnAblation TestZoneReturnAblation { get; set; }

    /// <summary>All the run's targets: an any-number spell's (AllTargets), else its one target.</summary>
    private static ImmutableArray<Target> RunTargets(AbilityRun run)
        => run.AllTargets ?? (run.Target is Target t ? ImmutableArray.Create(t) : ImmutableArray<Target>.Empty);

    /// <summary>400.7: the new id of each original object an effect of this ability moved to exile, if that new object is still in
    /// exile and is a card (111.8: a token that left the battlefield never comes back). Read from the logged move events, in target order.</summary>
    private ImmutableArray<int> ExiledByPreviousEffect(AbilityRun run)
    {
        var b = ImmutableArray.CreateBuilder<int>();
        foreach (var t in RunTargets(run))
        {
            if (t.Type != TargetType.Permanent) continue;
            int? nid = null;
            for (int k = _log.Count - 1; k >= SandboxLogFloor && nid == null; k--)
                if (_log[k] is ObjectMovedZoneEvent mv && mv.OldObjectId == t.Id) nid = mv.NewObject.Id;
            if (nid is int id && StillExiledCard(id)) b.Add(id);
        }
        return b.ToImmutable();
    }

    private bool StillExiledCard(int id)
        => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Exile && State.Exile.Contains(id)
           && (!o.IsToken || (TestZoneReturnAblation & ZoneReturnAblation.TokensReturn) != 0);

    /// <summary>110.2a, 610.3c: "under your control" is the ability's controller; "under its owner's control" (and the default) is each
    /// card's owner (610.3c: a linked return is under its owner's control unless the effect says otherwise).</summary>
    private ImmutableArray<MoveIntent> ReturnIntents(ImmutableArray<int> ids, string? under, int controller, string reason, int? cause)
        => ids.Select(id => new MoveIntent(id, Zone.Battlefield, cause, reason,
            under == "you" ? controller : State.Objects[id].OwnerIndex, false, false, null)).ToImmutableArray();

    /// <summary>The zone-return effects of the one effect runner; false = not one of them.</summary>
    private bool TryRunZoneReturn(AbilityRun run, AbilityEffect e, ReplacementTail next, out bool result)
    {
        result = false;
        int? cause = run.StackId < 0 ? null : run.StackId;
        switch (e.Word)
        {
            case ZoneReturnWords.GraveyardCard:
                // 608.2b rechecked the target as the ability began to resolve; it is still that card in its owner's graveyard.
                if (run.Target is { Type: TargetType.Card } gt && State.Objects.TryGetValue(gt.Id, out var go) && go.Zone == Zone.Graveyard)
                {
                    var dest = e.Destination ?? Zone.Hand;
                    MoveZone(gt.Id, dest, cause, dest == Zone.Battlefield ? "returned to the battlefield" : "returned to hand",
                        controllerOverride: dest == Zone.Battlefield ? run.Controller : null, tail: next); // 110.2a: under the ability's controller
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case ZoneReturnWords.SelfFromGraveyard:
                // 400.7: only if the source is still that card in its owner's graveyard (it may have left and come back as a new object).
                if (State.Objects.TryGetValue(run.SourceId, out var so) && so.Zone == Zone.Graveyard && State.Players[so.OwnerIndex].Graveyard.Contains(run.SourceId))
                {
                    MoveZone(run.SourceId, Zone.Hand, cause, "returned to hand", tail: next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case ZoneReturnWords.DiedCard:
                if (DiedCardInGraveyard(run.TriggerObject) is int dead)
                {
                    if (e.Destination == Zone.Battlefield)
                    {
                        // E9b row 10 (Oathkeeper): "if it's a Samurai card" is checked now, on the card in the graveyard, not on what the creature was.
                        if (!DiedCardMatches(run, e, dead)) { result = RunTail(next, null); return true; }
                        MoveZone(dead, Zone.Battlefield, cause, "returned to the battlefield", controllerOverride: run.Controller, tail: next); // 110.2a
                        result = !Paused(); return true;
                    }
                    MoveZone(dead, Zone.Hand, cause, "returned to hand", tail: next); // a commander's owner may choose the command zone (903.9b)
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case ZoneReturnWords.LeftHost:
                // E9b row 11: only that same object, still on the battlefield. A host that died or left and came back is a new object, which
                // 400.7e doesn't follow (it covers the object whose move triggered the ability: the Equipment).
                if (HostStillThere(run.TriggerObject) is int hostId)
                {
                    MoveZone(hostId, Zone.Exile, cause, "exiled", tail: next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case ZoneReturnWords.ExileUntil:
                // Banishing Light (card ruling 2014-04-26; 610.3b, a triggered ability whose source already left): if it left the
                // battlefield before its ability resolved, nothing is exiled.
                bool srcThere = State.Objects.TryGetValue(run.SourceId, out var bo) && bo.Zone == Zone.Battlefield;
                if ((srcThere || (TestZoneReturnAblation & ZoneReturnAblation.IgnoreSourceGone) != 0)
                    && run.Target is { Type: TargetType.Permanent } et && State.Objects.TryGetValue(et.Id, out var eo) && eo.Zone == Zone.Battlefield)
                {
                    MoveZone(et.Id, Zone.Exile, cause, "exiled", tail: next);
                    result = !Paused(); return true;
                }
                result = RunTail(next, null); return true;
            case "targetCreatureYouControl":
                {
                    // The blink's exile: every target still on the battlefield (an any-number spell's, rechecked by 608.2b), each its
                    // own routed move (I5, I6) that may pause (I18). 0.3.50 (review F2): two or more are one simultaneous event (one
                    // instruction, 608.2c): one trigger group whose members' last-known information and leaves-the-battlefield
                    // abilities look back at the state before the first of them left (603.10a, INT-4), as one destroyAll does.
                    var exile = RunTargets(run).Where(t => t.Type == TargetType.Permanent && State.Objects.TryGetValue(t.Id, out var xo) && xo.Zone == Zone.Battlefield)
                        .Select(t => new MoveIntent(t.Id, Zone.Exile, cause, "exiled", null, false, false, null)).ToImmutableArray();
                    if (exile.IsEmpty) { result = RunTail(next, null); return true; }
                    bool group = exile.Length > 1 && _group == null && (TestZoneReturnAblation & ZoneReturnAblation.ExileOneByOne) == 0;
                    if (group) OpenGroup(ExileGroupKind, State, exile.Select(m => m.OldObjectId).ToImmutableHashSet());
                    ContinueMoves(exile, group ? new CloseGroupTail(ExileGroupKind, next) : next);
                    result = !Paused(); return true;
                }
            case ZoneReturnWords.MovedByPreviousEffect:
                {
                    var moved = ExiledByPreviousEffect(run);
                    string under = e.Under ?? "owner";
                    if (e.Until == "sourceLeaves")
                    {
                        // 610.3: linked to the source; the watcher returns them when it leaves (also if it already has).
                        if (!moved.IsEmpty) Append(new ExileLinkCreatedEvent(0, run.SourceId, run.Controller, moved, under, "610.3"));
                        result = RunTail(next, null); return true;
                    }
                    if (e.DelayUntil is TurnStep step)
                    {
                        // D108: "that player's next end step": the owner's, as the card last was on the battlefield (a token's too; it never returns)
                        int? owner = e.OwnersStep && run.Target is { } ot ? LastKnownFromLog(ot.Id)?.OwnerIndex : null;
                        if (e.OwnersStep && owner == null) { result = RunTail(next, null); return true; } // it never left
                        if (Planeswalkers.Off(Planeswalkers.Ablation.ReturnAtControllers)) owner = e.OwnersStep ? run.Controller : null;
                        // 603.7a-b: a delayed triggered ability, created now; "the next end step" is this turn's unless it has begun.
                        var link = (ExileLinkCreatedEvent)Append(new ExileLinkCreatedEvent(0, -1, run.Controller, moved, under, "603.7"));
                        var def = Cards.Get(run.DefId);
                        LastKnownInfo lki = State.Objects.TryGetValue(run.SourceId, out var dso) ? EffectHooks.LastKnownOf(dso, State, Cards) : FallbackLKI(run.DefId, run.Controller);
                        Append(new DelayedTriggerCreatedEvent(0, new DelayedTrigger(State.NextTriggerId, run.Controller, run.DefId, run.SourceId,
                            $"{def.Name}: return the exiled cards", CardEffect.ReturnLinked, link.Seq, TurnOfNext(step), step, lki) { StepOf = owner }));
                        result = RunTail(next, null); return true;
                    }
                    // Cloudshift: now, together (610.3d), each a new object (400.7).
                    if (moved.IsEmpty) { result = RunTail(next, null); return true; }
                    ContinueMoves(InTurnOrder(ReturnIntents(moved, under, run.Controller, "returned to the battlefield", cause)), next, ImmutableArray<int>.Empty);
                    result = !Paused(); return true;
                }
        }
        return false;
    }

    /// <summary>The delayed return (Eerie Interlude): the link's cards still in exile, together, under their owner's control.</summary>
    private void ResolveReturnLinked(StackItem top)
    {
        var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
        var link = State.ExileLinks?.FirstOrDefault(l => l.LinkId == top.EffectValue);
        if (link == null) { RunTail(tail, null); return; }
        Append(new ExileLinkEndedEvent(0, link.LinkId, "603.7"));
        var ids = link.ExiledIds.Where(StillExiledCard).ToImmutableArray();
        if (ids.IsEmpty) { RunTail(tail, null); return; }
        ContinueMoves(InTurnOrder(ReturnIntents(ids, link.Under, link.Controller, "returned to the battlefield", top.StackId)), tail, ImmutableArray<int>.Empty);
    }

    /// <summary>The one linked-exile watcher (610.3): a link whose source is no longer that permanent on the battlefield ends, and its
    /// cards still in exile return under their owner's control (610.3c). Run by the main loop before state-based actions; a declared
    /// approximation of "immediately after" (610.3, D84): the return waits until the effect or event that moved the source has
    /// finished. 0.3.50 (review F1, 610.3d): every link ended at one pass was ended by the same event (the loop runs between events),
    /// so all their cards return in one simultaneous move batch, in link order. True when it did something (the loop goes round again).</summary>
    private bool LinkedReturnStep()
    {
        if (State.ExileLinks is not { Count: > 0 } links || (TestZoneReturnAblation & ZoneReturnAblation.NoLinkedReturn) != 0) return false;
        var ended = links.Where(l => l.SourceObjectId >= 0 && !l.FaceDown // D110: a hidden card never returns;  a delayed return's link: its delayed trigger returns the cards
            && !(State.Objects.TryGetValue(l.SourceObjectId, out var src) && src.Zone == Zone.Battlefield)).ToList();
        if (ended.Count == 0) return false;
        if ((TestZoneReturnAblation & ZoneReturnAblation.LinksOneByOne) != 0) ended = ended.Take(1).ToList();
        var returns = ImmutableArray.CreateBuilder<MoveIntent>();
        foreach (var link in ended)
        {
            Append(new ExileLinkEndedEvent(0, link.LinkId, "610.3"));
            returns.AddRange(ReturnIntents(link.ExiledIds.Where(StillExiledCard).ToImmutableArray(), link.Under, link.Controller, "returned to the battlefield (610.3)", null));
        }
        // 0.3.55: a link ended, so the state is not the one the last state-based check left (no INT-1 repeat); its mark must not outlive a
        // 616.1 pause of the return (two entry replacements on the returned card).
        _sbaMark = null; _sbaMarkRequest = null;
        if (returns.Count > 0) ContinueMoves(InTurnOrder(returns.ToImmutable()), NoTail.Instance, ImmutableArray<int>.Empty);
        return true;
    }

    /// <summary>0.3.50 (review F2): the trigger group of a blink's simultaneous exile.</summary>
    private const string ExileGroupKind = "exile";

    private bool RunCloseGroup(CloseGroupTail t)
    {
        CloseGroup(t.Kind);
        return RunTail(t.Inner, null);
    }
}
