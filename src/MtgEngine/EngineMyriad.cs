using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.42 (v0.28, walkthrough 2026-12-17-batch4 §9; 702.116a): myriad's answers so far. Remaining = the opponents still to be
/// asked (turn order from the controller), Accepted = those answered yes. Engine memory, never state: nothing of the effect has
/// happened while it is asked (I18: the tokens are made from live state once the last answer is in).</summary>
internal sealed record PendingMyriad(int RequestId, int Controller, int StackId, ImmutableArray<int> Remaining, ImmutableArray<int> Accepted);

/// <summary>0.3.42 (§9; 702.116a): the delayed "exile the tokens at end of combat": the marked tokens still to exile, one move each
/// (a move may pause for a 616.1 order), then the trigger's resolution.</summary>
internal sealed record ExileMarkedTail(int StackId, ImmutableArray<int> Ids) : ReplacementTail;

public sealed partial class GameEngine
{
    private PendingMyriad? _myriad; // non-null iff Pending is a myriad OptionalEffectRequest

    /// <summary>TEST-ONLY ablation (Batch4MyriadTests): the tokens enter untapped and not attacking.</summary>
    internal static bool TestMyriadNotAttacking { get; set; }

    // map: keyword myriad
    /// <summary>702.116a: "for each opponent other than defending player, you may create a token that's a copy of that creature that's
    /// tapped and attacking that player". The defending player is the one this creature was attacking as it became an attacking creature
    /// (card ruling 2015-11-04); the opponents are asked in turn order from the controller, one OptionalEffectRequest each.</summary>
    private void ResolveAttackingCopies(StackItem top)
    {
        var decl = State.Combat?.Attackers.FirstOrDefault(a => a.AttackerId == top.SourceObjectId);
        int n = State.Players.Length;
        var opps = decl == null ? ImmutableArray<int>.Empty
            : Enumerable.Range(1, n - 1).Select(i => (top.ControllerIndex + i) % n)
                .Where(p => State.Players[p].IsAlive && p != decl.DefenderPlayerIndex).ToImmutableArray();
        if (opps.IsEmpty || !MyriadSourceLive(top.SourceObjectId)) { RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null); return; }
        AskMyriad(new PendingMyriad(0, top.ControllerIndex, top.StackId, opps, ImmutableArray<int>.Empty));
    }

    /// <summary>D78 (declared approximation): the copies are made from the creature on the battlefield; if it has left, none are.</summary>
    private bool MyriadSourceLive(int id) => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield;

    private void AskMyriad(PendingMyriad m)
    {
        if (m.Remaining.IsEmpty) { FinishMyriad(m); return; }
        var top = State.Stack.First(it => it.StackId == m.StackId);
        string src = State.Objects.TryGetValue(top.SourceObjectId, out var so) ? Cards.Get(so.DefinitionId).Name : "the creature";
        int rid = NextReq();
        int p = m.Remaining[0];
        _myriad = m with { RequestId = rid };
        Pending = new OptionalEffectRequest(rid, m.Controller, m.StackId, 0,
            $"{top.TriggerName ?? src}: create a token copy of {src}, tapped and attacking player {p}? (702.116a)", ForPlayer: p);
    }

    private SubmitResult SubmitMyriad(PendingMyriad m, OptionalEffectResponse resp)
    {
        _myriad = null;
        Pending = null;
        int p = m.Remaining[0];
        AskMyriad(m with { Remaining = m.Remaining.RemoveAt(0), Accepted = resp.Use ? m.Accepted.Add(p) : m.Accepted });
        if (Pending != null) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>The answers are in: the tokens enter at the same time (ruling 2015-11-04), one token group (603.6a), each a copy
    /// (707.2) entering tapped and, if it's a creature, attacking its player (508.4: never declared). One delayed trigger (603.7) exiles
    /// them at end of combat: its id marks them.</summary>
    private void FinishMyriad(PendingMyriad m)
    {
        var top = State.Stack.FirstOrDefault(it => it.StackId == m.StackId);
        if (top == null) { Append(new PriorityResetEvent(0, ActiveOrNext())); return; }
        var decl = State.Combat?.Attackers.FirstOrDefault(a => a.AttackerId == top.SourceObjectId);
        var players = m.Accepted.Where(p => State.Players[p].IsAlive && p != m.Controller && p != decl?.DefenderPlayerIndex).ToList();
        if (decl == null || players.Count == 0 || !AliveCheck(m.Controller) || !State.Objects.TryGetValue(top.SourceObjectId, out var src) || src.Zone != Zone.Battlefield)
        { RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null); return; }
        var def = Cards.Get(top.DefinitionId);
        int tid = State.NextTriggerId;
        Append(new DelayedTriggerCreatedEvent(0, new DelayedTrigger(tid, m.Controller, def.Id, src.Id, $"{def.Name}: exile the myriad tokens",
            CardEffect.ExileMarkedTokens, tid, State.TurnNumber, TurnStep.EndOfCombat, EffectHooks.LastKnownOf(src, State, Cards))));
        var snap = EffectHooks.CopySnapshot(src, State, null, null);
        OpenGroup("tokens", State);
        foreach (int p in players)
        {
            int nid = State.NextObjectId;
            var nobj = new GameObject(nid, snap.CopiedDefId, m.Controller, m.Controller, Zone.Battlefield, !TestMyriadNotAttacking, 0, 0, State.TurnNumber)
                { IsToken = true, ExileMark = tid }; // 707.2, 111.1
            nobj = ReplacementEngine.TokenEntering(nobj, State, Cards, (TestEntryAblation & EntryAblation.TokenNoSelfEntries) != 0);
            var s0 = State;
            var tev = (TokenCreatedEvent)Append(new TokenCreatedEvent(0, nobj, $"{def.Name}: myriad token copy", top.StackId));
            Append(new CopiedEvent(0, new CopyEntry(State.NextCopyId, nid, snap.CopiedDefId, snap.ExceptKeywords.ToImmutableOrNull(), snap.ExceptTypes.ToImmutableOrNull(), tev.Seq)));
            DetectStaticEntry(nobj, tev.Seq);
            DetectReplacementEntry(nobj, tev.Seq);
            DetectTokenEntryTriggers(State.Objects[nid], tev.Seq);
            WatchCreated(tev, s0);
            // Ruling 2015-11-04: a token that isn't a creature enters but isn't attacking.
            if (!TestMyriadNotAttacking && State.Combat != null && State.Objects.TryGetValue(nid, out var tok) && tok.Zone == Zone.Battlefield && IsCreature(tok))
                Append(new AttackerAddedEvent(0, nid, p));
        }
        CloseGroup("tokens");
        RunTail(new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects), null);
    }

    /// <summary>The delayed trigger resolves: every permanent it marked is exiled (a token then ceases to exist, 704.5d).</summary>
    private void ResolveExileMarked(StackItem top)
    {
        var ids = State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && o.ExileMark == top.EffectValue).OrderBy(id => id).ToImmutableArray();
        RunTail(new ExileMarkedTail(top.StackId, ids), null);
    }

    private bool RunExileMarked(ExileMarkedTail em, GameEvent? main)
    {
        int i = 0;
        while (i < em.Ids.Length && !(State.Objects.TryGetValue(em.Ids[i], out var o) && o.Zone == Zone.Battlefield)) i++;
        if (i >= em.Ids.Length) return RunTail(new ResolveTriggerTail(em.StackId, SpellOutcome.AbilityEffects), main);
        MoveZone(em.Ids[i], Zone.Exile, em.StackId, "exiled at end of combat (702.116a)", tail: em with { Ids = em.Ids.RemoveRange(0, i + 1) });
        return !Paused();
    }

    /// <summary>A player left while myriad was asking (800.4a). The controller: the ability left with them, nothing is made. An
    /// opponent: dropped from the answers; if they were being asked, the next opponent is asked (a new request).</summary>
    private bool MyriadAfterLeave(int leaver, DecisionRequest? asked)
    {
        var m = _myriad!;
        if (m.Controller == leaver)
        {
            _myriad = null;
            if (State.Stack.Any(it => it.StackId == m.StackId)) RunTail(new ResolveTriggerTail(m.StackId, SpellOutcome.AbilityEffects), null);
            return true;
        }
        bool wasAsked = m.Remaining.Length > 0 && m.Remaining[0] == leaver;
        var m2 = m with { Remaining = m.Remaining.Remove(leaver), Accepted = m.Accepted.Remove(leaver) };
        if (!wasAsked) { _myriad = m2; Pending = asked; return false; }
        _myriad = null;
        AskMyriad(m2);
        return true;
    }
}
