using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>E9b (ruling ENGINE-2026-12-23-e9b, walkthrough 2026-12-23): triggers, targets and mass effects.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (BatchE9bTests): indestructible permanents are destroyed; a victim exiled instead isn't counted;
    /// victims leave one event at a time.</summary>
    [Flags] internal enum E9bAblation { None = 0, IndestructibleToo = 1, GraveyardOnly = 2, OneByOne = 4, ControllerChooses = 8, AnyOpponentsCreature = 16 }
    internal E9bAblation TestE9bAblation { get; set; }

    /// <summary>701.21a: "that player sacrifices a permanent of their choice": chosen as it resolves (no target), among the permanents that player
    /// controls then (GroupSelector's "you" is that player).</summary>
    internal static bool IsPlayerSacrifice(AbilityEffect e) => e.Effect == CardEffect.Sacrifice && e.Word == PlayerSacrificeWord;
    internal const string PlayerSacrificeWord = "triggerPlayer";
    /// <summary>Who makes an effect's choice of objects: the event's player for "that player sacrifices" (-1: none), else the ability's controller.</summary>
    private int Chooser(AbilityRun run, AbilityEffect e)
        => IsPlayerSacrifice(e) && (TestE9bAblation & E9bAblation.ControllerChooses) == 0 ? run.EventPlayer ?? -1 : run.Controller;

    /// <summary>603.3d, 115.1d: "for each opponent, tap up to one target creature that player controls" (Pump.Word): one optional target per living
    /// opponent, asked in turn order from the controller. An answer changes nothing in state before the last one, and a player leaving asks
    /// everything again (800.4a), so the group order can't shift under a question.</summary>
    internal const string PerOpponentWord = "perOpponent";
    internal static bool IsPerPlayerTarget(AbilityEffect? pump) => pump?.Word == PerOpponentWord;
    private ImmutableArray<(string Spec, int Min, int Max, int? Seat)> PerPlayerGroups(QueuedTrigger q)
    {
        int n = State.Players.Length;
        return Enumerable.Range(1, n - 1).Select(i => (q.Controller + i) % n).Where(p => State.Players[p].IsAlive)
            .Select(p => (q.TargetSpec!, 0, 1, (int?)p)).ToImmutableArray();
    }
    /// <summary>I23: the derived controller of a chosen permanent; -1 when it is gone.</summary>
    private int TargetSeat(Target t) => t.Type == TargetType.Permanent && State.Objects.TryGetValue(t.Id, out var o) && o.Zone == Zone.Battlefield ? Ctl(o) : -1;
    /// <summary>608.2b: the targets still legal, each also still controlled by the player it was chosen for.</summary>
    private ImmutableArray<Target> LegalPerPlayerTargets(StackItem top)
    {
        var sel = ParseTargetSpec(top.TargetSpec!);
        var seats = top.Pump!.TargetPlayers ?? ImmutableArray<int>.Empty;
        return top.Targets.Where((t, i) => TriggerTargetLegal(sel, t, top.ControllerIndex, top.SourceObjectId)
            && ((TestE9bAblation & E9bAblation.AnyOpponentsCreature) != 0 || (i < seats.Length && TargetSeat(t) == seats[i]))).ToImmutableArray();
    }

    private const string DestroyGroupKind = "destroyGroup";

    /// <summary>701.8a-b, 608.2f: "destroy all [group]": matched once, now, through the characteristics view (I21); indestructible permanents aren't
    /// destroyed (702.12b). One simultaneous event (one trigger group, 603.10a), each a routed move (I5, I6) that may pause (I18). A victim that is
    /// itself a replacement source goes last, as in destroyAll, so its effect still covers the others.</summary>
    private bool RunDestroyGroup(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var sources = new HashSet<int>(State.ReplacementEffects.Select(r => r.SourceObjectId));
        var victims = GroupNow(run, e.GroupSelector!).Where(id => (TestE9bAblation & E9bAblation.IndestructibleToo) != 0 || !HasKeyword(State.Objects[id], Keywords.Indestructible)).OrderBy(id => sources.Contains(id) ? 1 : 0).ToImmutableArray();
        if (next is AbilityEffectsTail n) next = n with { Run = n.Run with { DestroyVictims = (n.Run.DestroyVictims ?? ImmutableArray<int>.Empty).AddRange(victims) } };
        if (victims.IsEmpty) return RunTail(next, null);
        int cause = run.StackId < 0 ? -1 : run.StackId;
        bool group = victims.Length > 1 && _group == null && (TestE9bAblation & E9bAblation.OneByOne) == 0;
        if (group) OpenGroup(DestroyGroupKind, State, victims.ToImmutableHashSet());
        ContinueMoves(victims.Select(id => new MoveIntent(id, Zone.Graveyard, cause, "destroyed", null, false, false, null)).ToImmutableArray(),
            group ? new CloseGroupTail(DestroyGroupKind, next) : next);
        return !Paused();
    }

    /// <summary>608.2h: how many permanents were destroyed this way: this run's own victims whose committed move off the battlefield this ability
    /// caused, wherever they went (Wizards ruling 2024-11-08, same wording). Read from the log (I3), never the matched number.</summary>
    private int DestroyedThisWay(AbilityRun run)
    {
        if (run.DestroyVictims is not { } vs) return 0;
        int cause = run.StackId < 0 ? -1 : run.StackId, count = 0;
        var mine = vs.ToHashSet();
        for (int k = _log.Count - 1; k >= SandboxLogFloor; k--)
            if (_log[k] is ObjectMovedZoneEvent { FromZone: Zone.Battlefield } mv && mv.CauseStackId == cause && mv.Reason == "destroyed" && mv.NewObject.Zone != Zone.Battlefield && mine.Contains(mv.OldObjectId)
                && ((TestE9bAblation & E9bAblation.GraveyardOnly) == 0 || mv.NewObject.Zone == Zone.Graveyard)) count++;
        return count;
    }
}
