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
    [Flags] internal enum E9bAblation { None = 0, IndestructibleToo = 1, GraveyardOnly = 2, OneByOne = 4, ControllerChooses = 8, AnyOpponentsCreature = 16, PrintedPower = 32, WardsOneByOne = 64, WhatTheCreatureWas = 128, FollowHost = 256, OneKindOnly = 512, NoPoisonLoss = 1024 }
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
    /// <summary>508.5: "target creature defending player controls": exactly one target, for the player the source attacked (Pump.TargetPlayers, stamped
    /// as the ability triggers; -1: none, so there is no legal target).</summary>
    internal const string DefendingPlayerWord = "defendingPlayer";
    internal static bool IsPerPlayerTarget(AbilityEffect? pump) => pump?.Word is PerOpponentWord or DefendingPlayerWord;
    private ImmutableArray<(string Spec, int Min, int Max, int? Seat)> PerPlayerGroups(QueuedTrigger q)
    {
        if (q.Pump!.Word == DefendingPlayerWord)
            return ImmutableArray.Create((q.TargetSpec!, 1, 1, (int?)(q.Pump.TargetPlayers is { IsEmpty: false } tp ? tp[0] : -1)));
        int n = State.Players.Length;
        return Enumerable.Range(1, n - 1).Select(i => (q.Controller + i) % n).Where(p => State.Players[p].IsAlive)
            .Select(p => (q.TargetSpec!, 0, 1, (int?)p)).ToImmutableArray();
    }
    /// <summary>I23: the derived controller of a chosen permanent; -1 when it is gone.</summary>
    private int TargetSeat(Target t) => t.Type == TargetType.Permanent && State.Objects.TryGetValue(t.Id, out var o) && o.Zone == Zone.Battlefield ? Ctl(o) : -1;
    /// <summary>608.2b: the targets still legal, each also still controlled by the player it was chosen for.</summary>
    private ImmutableArray<Target> LegalPerPlayerTargets(StackItem top)
    {
        var sel = ParseTargetSpec(BoundSpec(top.TargetSpec!, top.SourceObjectId));
        var seats = top.Pump!.TargetPlayers ?? ImmutableArray<int>.Empty;
        return top.Targets.Where((t, i) => TriggerTargetLegal(sel, t, top.ControllerIndex, top.SourceObjectId)
            && ((TestE9bAblation & E9bAblation.AnyOpponentsCreature) != 0 || (i < seats.Length && TargetSeat(t) == seats[i]))).ToImmutableArray();
    }

    /// <summary>The player an attacker was declared against (508.5: kept if it is removed from combat); null: it isn't a declared attacker.</summary>
    private int? DefendingPlayerOf(int attackerId)
        => State.Combat?.Attackers.FirstOrDefault(a => a.AttackerId == attackerId)?.DefenderPlayerIndex;

    /// <summary>"power less than [the source]'s power" (V06Tables.CounterThenExile): the comparison becomes a number before the selector is matched
    /// (I21): the source's derived power now, or its last known power if it left (608.2h). Read as the target is chosen and again on resolution.</summary>
    private string BoundSpec(string spec, int sourceId)
    {
        if (!spec.Contains(V06Tables.PowerBelowSource, StringComparison.Ordinal)) return spec;
        int? power = (TestE9bAblation & E9bAblation.PrintedPower) != 0 ? 2
            : State.Objects.TryGetValue(sourceId, out var o) && o.Zone == Zone.Battlefield ? EffectHooks.FullPower(o, State, Cards) : LastKnownFromLog(sourceId)?.Power;
        return spec.Replace(V06Tables.PowerBelowSource, "\"op\":\"<=\",\"value\":" + (power is int p ? p - 1 : int.MinValue).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>122.1, 603.12: "put a +1/+1 counter on it": the source, if it is still that permanent (400.7). The counter event is this run's
    /// "you did" (PaidSeq), read by a later "when you do"; no counter, no trigger.</summary>
    private bool RunCounterOnSource(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (e.Value <= 0 || !State.Objects.TryGetValue(run.SourceId, out var o) || o.Zone != Zone.Battlefield) return RunTail(next, null);
        int seq = Append(new CounterChangedEvent(0, run.SourceId, o.PlusOneCounters + e.Value)).Seq;
        return RunTail(next is AbilityEffectsTail n ? n with { Run = n.Run with { PaidSeq = seq } } : next, null);
    }

    /// <summary>701.34a, 122.1: every permanent (anyone's, hexproof or not: no targets) and living player with a counter, now (I18).</summary>
    private (ImmutableArray<int> Permanents, ImmutableArray<int> Players) ProliferateNow()
        => (State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && !KindsOn(o).IsEmpty).ToImmutableArray(),
            State.Players.Where(p => p.IsAlive && p.PoisonCounters > 0).Select(p => p.Index).ToImmutableArray());
    private static ImmutableArray<string> KindsOn(GameObject o)
        => (o.PlusOneCounters > 0 ? new[] { "p1p1" } : Array.Empty<string>()).Concat((NamedCounters.Visible(o) ?? ImmutableArray<NamedCounter>.Empty).Where(c => c.Count > 0).Select(c => c.Name)).ToImmutableArray();
    private bool RunProliferate(AbilityRun run, AbilityEffect e, ReplacementTail next)
        => State.Players[run.Controller].IsAlive ? AskProliferate(new PendingEffectChoice(run, e, next, run.Controller), null) : RunTail(next, null);
    /// <summary>Asked on resolution; nothing with a counter: not asked. A player leaving: asked again from live state (800.4a).</summary>
    private bool AskProliferate(PendingEffectChoice ec, DecisionRequest? asked)
    {
        var (perms, players) = ProliferateNow();
        if (perms.IsEmpty && players.IsEmpty) { _effectChoice = null; bool done = RunTail(ec.Next, null); return asked != null || done; }
        _effectChoice = ec;
        Pending = asked is ProliferateRequest q && q.Permanents.SequenceEqual(perms) && q.Players.SequenceEqual(players) ? q
            : new ProliferateRequest(NextReq(), ec.Player, ec.Run.SourceId, perms, players, $"{Cards.Get(ec.Run.DefId).Name}: proliferate (701.34a)");
        return false;
    }
    /// <summary>One action: every count is read before the first counter event; state-based actions and triggers come after the last (704.3).</summary>
    private SubmitResult SubmitProliferate(ProliferateRequest req, ProliferateResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Effect.Effect != CardEffect.Proliferate || ec.Player != req.PlayerIndex) return SubmitResult.Fail("No matching proliferate in progress (stale request).");
        var (perms, players) = ProliferateNow();
        var ids = resp.Permanents.IsDefault ? ImmutableArray<int>.Empty : resp.Permanents;
        var who = resp.Players.IsDefault ? ImmutableArray<int>.Empty : resp.Players;
        if (ids.Distinct().Count() != ids.Length || who.Distinct().Count() != who.Length) return SubmitResult.Fail("Choose each permanent and player at most once (701.34a).");
        foreach (int id in ids) if (!perms.Contains(id)) return SubmitResult.Fail($"Object #{id} is not a permanent with a counter.");
        foreach (int p in who) if (!players.Contains(p)) return SubmitResult.Fail($"Player {p} is not a player with a counter.");
        _effectChoice = null;
        Pending = null;
        var more = ids.SelectMany(id => KindsOn(State.Objects[id]).Take((TestE9bAblation & E9bAblation.OneKindOnly) != 0 ? 1 : int.MaxValue)
                .Select(k => (GameEvent)NamedCounters.Changed(State.Objects[id], k, NamedCounters.CountOf(State.Objects[id], k) + 1)))
            .Concat(who.Select(p => new PlayerCounterChangedEvent(0, p, "poison", State.Players[p].PoisonCounters + 1))).ToList();
        foreach (var ev in more) Append(ev);
        RunTail(ec.Next, null);
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }
    /// <summary>TEST-ONLY: poison counters given together (no card gives the first one yet).</summary>
    internal void TestSetPoison(params (int Player, int Count)[] to)
    {
        foreach (var (p, n) in to) Append(new PlayerCounterChangedEvent(0, p, "poison", n));
    }

    /// <summary>Row 10 (603.10a doesn't reach the "if", which is judged on resolution): the graveyard card's characteristics match (I21).</summary>
    private bool DiedCardMatches(AbilityRun run, AbilityEffect e, int cardId)
    {
        var sel = EffectHooks.ParseSelectorCached(e.GroupSelector!);
        var view = GraveyardCardView(State.Objects[cardId]);
        if ((TestE9bAblation & E9bAblation.WhatTheCreatureWas) != 0) view = view with { Subtypes = LastKnownFromLog(run.TriggerObject!.Value)?.Subtypes?.ToList() ?? new List<string>() };
        return Selectors.Matches(sel, new Candidate(CandidateKind.Card, cardId, view), new SelectorContext(-1, run.Controller));
    }
    /// <summary>Row 11 (603.10a): what a departing attachment was attached to, in the state it looks back at; stamped on its own trigger.</summary>
    private AbilityEffect? StampLeftHost(AbilityEffect? pump, ObjectMovedZoneEvent mv)
        => pump is { Word: ZoneReturnWords.LeftHost } p && LeaverView(mv) is { } back && back.Objects.TryGetValue(mv.OldObjectId, out var o)
            ? p with { TriggerObject = EffectHooks.HostOf(o, back)?.Id } : pump;
    private int? HostStillThere(int? hostId)
        => hostId is not int h ? null : State.Objects.TryGetValue(h, out var o) && o.Zone == Zone.Battlefield ? h
            : (TestE9bAblation & E9bAblation.FollowHost) != 0 ? DiedCardInGraveyard(h) : null;

    /// <summary>702.21a (D70): the ward costs of these chosen targets together; each must be paid. Null: none has ward.</summary>
    private ManaCost? WardsOf(ImmutableArray<Target> targets, int controller)
    {
        ManaCost? sum = null;
        foreach (var t in targets)
            if (t.Type == TargetType.Permanent && State.Objects.TryGetValue(t.Id, out var o) && TriggerWard(o, controller) is ManaCost w)
                sum = sum is not { } s ? w : new ManaCost(s.White + w.White, s.Blue + w.Blue, s.Black + w.Black, s.Red + w.Red, s.Green + w.Green,
                    s.Colorless + w.Colorless, s.Generic + w.Generic, s.Hybrid == null && w.Hybrid == null ? null : s.Hybrid + w.Hybrid);
        return sum;
    }
    private bool CanPayWards(ImmutableArray<Target> targets, int controller)
        => (TestE9bAblation & E9bAblation.WardsOneByOne) != 0 || WardsOf(targets, controller) is not { } w || State.Players[controller].Mana.CanPay(w);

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
