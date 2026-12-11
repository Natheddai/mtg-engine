// Slice E1 (engine 0.3.7, ruling 4ff86d6; walkthrough docs/walkthroughs/2026-11-20-e-trigger-scope.md §3-§5): triggered abilities
// whose source is a selector over permanents ("whenever another creature you control dies"). One game event is one trigger
// group (INT-4): an SBA batch (704.3), one destroyAll resolution, one CreateTokens call (603.6a), or a single move. Watchers are
// checked once per group, after its last member commits (I22):
//   - leaves/dies look back (603.10a): watchers and their abilities are those on the group's S0 battlefield (members included),
//     each mover is read from its logged LKI (types, subtypes, token flag, attachments);
//   - enters look forward (603.6a): watchers are on the battlefield after the group, newcomers included.
// The controller is the watcher's controller at that time (603.3a). Detection never runs in replay: TriggerQueuedEvent is the
// logged fact (I7). Self-sourced abilities stay on the existing per-move path (TriggerDef.Source == null).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>E1: one game event for trigger purposes (INT-4). Engine memory only across its own 616.1 pauses, like SbaBatch:
    /// CheckSbaMark traps any other survival, so a rebuilt state never needs it. S0 is fixed history (the state the event began
    /// from), so reading it at a resume is consistent with I18.</summary>
    private sealed class TriggerGroup
    {
        public required string Kind { get; init; }           // sba | destroyAll | tokens | move
        public required GameState S0 { get; init; }
        public ImmutableHashSet<int> LookBack { get; init; } = ImmutableHashSet<int>.Empty; // members whose LKI is read at S0
        public List<ObjectMovedZoneEvent> Moves { get; } = new();
        public List<TokenCreatedEvent> Created { get; } = new();
        public List<DamageDealtEvent> Damage { get; } = new(); // E2: combat | damage groups
    }
    private TriggerGroup? _group;

    /// <summary>TEST-ONLY ablation seams for E1/I22 (each shown failing in WatcherTests). None in production.</summary>
    [Flags] internal enum WatcherAblation { None = 0, PerMemberDetection = 1, LiveLookBack = 2, PerMemberOneOrMore = 4, StoredMoverController = 8, StoredSelfLeaveController = 16,
        OneGroupForBothSteps = 32, HostController301_5d = 64, PerEventSelfDamage = 128, PerSourceQualified = 256,
        NoNewcomerWatchers = 512,
        PerMemberIsDealtDamage = 1024,   // 0.3.26 ablation: "is dealt damage" once per damage member, not once per event (603.2c, 510.2)
        BecomesBlockedPerBlocker = 2048, // 0.3.26 ablation: "becomes blocked" once per blocker, not once (509.3c)
        BlockTriggersNotDetected = 4096 } // 0.3.26 ablation: blocks/becomes blocked never detected (the bushido tests must see it) // 0.3.21 (ruling d4391ad, two Knights): enters watchers that entered in the same event are skipped (the bug 603.6a rules out)
    internal WatcherAblation TestWatcherAblation { get; set; }

    /// <summary>Opens the group of a multi-member event. Groups don't nest (an SBA batch or a destroyAll never starts inside
    /// another one); a nested open is a bug.</summary>
    private void OpenGroup(string kind, GameState s0, ImmutableHashSet<int>? lookBack = null)
    {
        if (_group != null) throw new InvalidOperationException($"E1: trigger group '{kind}' opened inside group '{_group.Kind}'.");
        _group = new TriggerGroup { Kind = kind, S0 = s0, LookBack = lookBack ?? ImmutableHashSet<int>.Empty };
    }

    private void CloseGroup(string kind)
    {
        var g = _group ?? throw new InvalidOperationException($"E1: trigger group '{kind}' closed without being open.");
        if (g.Kind != kind) throw new InvalidOperationException($"E1: closing trigger group '{kind}' but '{g.Kind}' is open.");
        _group = null;
        DetectWatchers(g);
    }

    /// <summary>A committed move: a member of the open group, or a group of one. S0 of a single move is the state immediately
    /// before its commit (CommitLogged).</summary>
    private void WatchMove(ObjectMovedZoneEvent ev)
    {
        if (ev.FromZone != Zone.Battlefield && ev.NewObject.Zone != Zone.Battlefield) return;
        if (_preMove.Seq != ev.Seq) throw new InvalidOperationException($"E1: no pre-move state for move #{ev.Seq}.");
        if (_group != null && (TestWatcherAblation & WatcherAblation.PerMemberDetection) == 0) { _group.Moves.Add(ev); return; }
        var g = new TriggerGroup { Kind = "move", S0 = _preMove.S0 };
        g.Moves.Add(ev);
        DetectWatchers(g);
    }

    /// <summary>A created token: a member of the open group (CreateTokens opens one), or a group of one.</summary>
    private void WatchCreated(TokenCreatedEvent ev, GameState s0)
    {
        if (_group != null && (TestWatcherAblation & WatcherAblation.PerMemberDetection) == 0) { _group.Created.Add(ev); return; }
        var g = new TriggerGroup { Kind = "tokens", S0 = s0 };
        g.Created.Add(ev);
        DetectWatchers(g);
    }

    /// <summary>INT-3/INT-4 look-back state for a member of the open destroyAll group (the SBA batch has its own, _sbaBatch.S0).</summary>
    private GameState? GroupLookBack(int oldId)
        => _group != null && _group.LookBack.Contains(oldId) && (TestWatcherAblation & WatcherAblation.LiveLookBack) == 0
           && _group.S0.Objects.ContainsKey(oldId) ? _group.S0 : null;

    private static IReadOnlyList<string> Supers(bool legendary, bool basic)
        => legendary && basic ? new[] { "Basic", "Legendary" } : legendary ? new[] { "Legendary" } : basic ? new[] { "Basic" } : Array.Empty<string>();

    private void DetectWatchers(TriggerGroup g)
    {
        var left = g.Moves.Where(m => m.FromZone == Zone.Battlefield).ToList();
        if (left.Count > 0) DetectLeaveWatchers(left, (TestWatcherAblation & WatcherAblation.LiveLookBack) != 0 ? State : g.S0);
        var entered = g.Moves.Where(m => m.NewObject.Zone == Zone.Battlefield).Select(m => (m.NewObject.Id, m.Seq))
            .Concat(g.Created.Select(t => (t.Token.Id, t.Seq))).ToList();
        if (entered.Count > 0) DetectEnterWatchers(entered);
        if (g.Damage.Count > 0) DetectDamage(g.Damage); // E2: combat / damage groups
    }

    /// <summary>Leaves/dies watchers, looking back (603.10a). I22: reads only `view` (the group's S0) and the movers' logged LKI;
    /// never the live state and never HostOf (pinned by IL scan in Test_Inv22_*).</summary>
    private void DetectLeaveWatchers(List<ObjectMovedZoneEvent> left, GameState view)
    {
        {
            foreach (var wid in view.Battlefield)
            {
                if (!view.Objects.TryGetValue(wid, out var w)) continue;
                if (!EffectHooks.TryEffectiveDef(w, view, Cards, out var wdef) || wdef == null) continue;
                int wctl = EffectHooks.DerivedController(w, view, Cards);
                foreach (var tr in EffectHooks.EffectiveTriggers(w, view, Cards))
                {
                    if (tr.Source == null || !(tr.On(TriggerEvent.Dies) || tr.On(TriggerEvent.LeavesBattlefield))) continue;
                    var hits = new List<int>();
                    foreach (var m in left)
                    {
                        if (!tr.On(TriggerEvent.LeavesBattlefield) && m.NewObject.Zone != Zone.Graveyard) continue; // 700.4 (T11: exiled instead)
                        var l = m.LastKnown;
                        bool basic = Cards.TryGet(l.DefinitionId, out var ld) && ld != null && ld.IsBasicLand;
                        // Ruling a079afb finding 1 (603.10a, 603.3a, INT-2): the mover's controller as S0's layers derive it (a
                        // gainControl effect is a layer-2 entry), not its stored controller. The LKI's types come from the same view.
                        int ctl = view.Objects.TryGetValue(m.OldObjectId, out var mo)
                            ? ((TestWatcherAblation & WatcherAblation.StoredMoverController) != 0 ? EffectHooks.StoredForAblation(mo) : EffectHooks.DerivedController(mo, view, Cards))
                            : l.ControllerIndex; // LKI: derived at construction (I23)
                        var cand = new Candidate(CandidateKind.Permanent, m.OldObjectId, new CharView(ctl,
                            (IReadOnlyList<string>?)l.Types ?? Array.Empty<string>(), (IReadOnlyList<string>?)l.Subtypes ?? Array.Empty<string>(),
                            Supers(l.IsLegendary, basic), l.IsToken));
                        int? host = l.Attachments is { } at && at.Any(a => a.Id == wid) ? m.OldObjectId : null; // never HostOf on a departed host
                        if (Selectors.Matches(tr.Source, cand, new SelectorContext(wid, wctl, host))) hits.Add(m.Seq);
                    }
                    QueueWatcher(tr, wdef, wid, wctl, hits, EffectHooks.LastKnownOf(w, view, Cards),
                        tr.On(TriggerEvent.LeavesBattlefield) ? "leaves" : "dies");
                }
            }
        }

    }

    /// <summary>Enters watchers, looking forward (603.6a): the state after the whole event, newcomers included.</summary>
    private void DetectEnterWatchers(List<(int Id, int Seq)> entered)
    {
        foreach (var wid in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if ((TestWatcherAblation & WatcherAblation.NoNewcomerWatchers) != 0 && entered.Any(e => e.Id == wid)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.EntersBattlefield)) continue;
                var hits = new List<int>();
                foreach (var (id, seq) in entered)
                {
                    if (!State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield) continue;
                    var (types, subs) = EffectHooks.DerivedTypes(o, State, Cards);
                    bool leg = false, basic = false;
                    if (EffectHooks.TryEffectiveDef(o, State, Cards, out var od) && od != null) { leg = od.IsLegendary; basic = od.IsBasicLand; }
                    var cand = new Candidate(CandidateKind.Permanent, id, new CharView(EffectHooks.DerivedController(o, State, Cards),
                        types, subs.Select(SubtypeTable.Normalize).ToList(), Supers(leg, basic), o.IsToken));
                    if (Selectors.Matches(tr.Source, cand, new SelectorContext(wid, wctl, host))) hits.Add(seq);
                }
                QueueWatcher(tr, wdef, wid, wctl, hits, EffectHooks.LastKnownOf(w, State, Cards), "ETB");
            }
        }
    }

    /// <summary>603.2c / INT-4: one trigger per matching member, or one per event for "one or more". The triggered ability's
    /// source is the watcher (113.7a: it resolves without it), its controller the watcher's (603.3a).</summary>
    private void QueueWatcher(TriggerDef tr, CardDefinition wdef, int wid, int wctl, List<int> hits, LastKnownInfo wlki, string what, List<int>? objects = null)
    {
        if (hits.Count == 0) return;
        bool once = tr.OneOrMore && (TestWatcherAblation & WatcherAblation.PerMemberOneOrMore) == 0;
        int n = 0;
        foreach (var seq in once ? hits.Take(1) : hits)
        {
            // 0.3.36 (§8.3): an effect on the trigger object (Atarka's "it gains double strike") is stamped with the object it saw.
            var pump = tr.Pump is { Word: "triggerObject" } tp && objects != null && n < objects.Count ? tp with { TriggerObject = objects[n] } : tr.Pump;
            n++;
            QueueTrigger(wctl, wdef.Id, wid, $"{wdef.Name} {what} ({(tr.OneOrMore ? "watcher, one or more" : "watcher")})",
                tr.Effect, tr.EffectValue, seq, wlki, tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, pump: pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional);
        }
    }

    /// <summary>TEST-ONLY ablation (0.3.36 §8.2): a partner quality is ignored (every blocker / blocked creature triggers).</summary>
    internal static bool TestPartnerIgnored;

    // ================================================================== E2: attacks, damage (ruling b40c0c9; addendum 2026-11-21)

    /// <summary>E2 (INT-4, 510.2/510.4): one combat damage step is one event. Ablation OneGroupForBothSteps (test only) carries
    /// the first-strike step's members into the regular step's group instead of detecting them.</summary>
    private void OpenCombatGroup()
    {
        OpenGroup("combat", State);
        if (_carriedDamage != null) { _group!.Damage.AddRange(_carriedDamage); _carriedDamage = null; }
    }
    private List<DamageDealtEvent>? _carriedDamage;

    private void CloseCombatGroup(bool firstStrikeStep)
    {
        if (_group == null || _group.Kind != "combat") return;
        if (firstStrikeStep && (TestWatcherAblation & WatcherAblation.OneGroupForBothSteps) != 0)
        { _carriedDamage = _group.Damage.ToList(); _group = null; return; }
        CloseGroup("combat");
    }

    /// <summary>E2 (INT-5): one "deals N damage to each ..." instruction is one event (Blaze Commando ruling).</summary>
    private void OpenDamageGroup() { if (_group == null) OpenGroup("damage", State); }
    private void CloseDamageGroup() { if (_group != null && _group.Kind == "damage") CloseGroup("damage"); }

    /// <summary>A committed damage event (amount > 0): a member of the open combat/damage group, or an event of its own.</summary>
    private void WatchDamage(DamageDealtEvent d)
    {
        if (_group != null && _group.Kind is "combat" or "damage" && (TestWatcherAblation & WatcherAblation.PerMemberDetection) == 0)
        { _group.Damage.Add(d); return; }
        DetectDamage(new List<DamageDealtEvent> { d });
    }

    private Candidate LiveCandidate(GameObject o)
    {
        var (types, subs) = EffectHooks.DerivedTypes(o, State, Cards);
        bool leg = false, basic = false;
        if (EffectHooks.TryEffectiveDef(o, State, Cards, out var od) && od != null) { leg = od.IsLegendary; basic = od.IsBasicLand; }
        return new Candidate(CandidateKind.Permanent, o.Id, new CharView(EffectHooks.DerivedController(o, State, Cards),
            types, subs.Select(SubtypeTable.Normalize).ToList(), Supers(leg, basic), o.IsToken));
    }

    /// <summary>Recipient filter: a player recipient matching the selector, relative to the trigger's controller.</summary>
    private static bool RecipientOk(Selector? r, DamageDealtEvent d, int ctl)
        => r == null || d.RecipientPlayerIndex is int p
            && Selectors.Matches(r, new Candidate(CandidateKind.Player, p, new CharView(p, Array.Empty<string>())), new SelectorContext(-1, ctl));

    /// <summary>Damage triggers of one event (603.10: look forward; the sources still exist). INT-5: an unqualified "whenever ~
    /// deals damage" triggers once per (source, event); a recipient-qualified one once per (source, matching recipient).</summary>
    private void DetectDamage(List<DamageDealtEvent> members)
    {
        if (members.Count == 0) return;
        var sources = members.Select(d => d.SourceObjectId).Distinct().ToList();
        bool perEvent = (TestWatcherAblation & WatcherAblation.PerEventSelfDamage) != 0;
        bool perSource = (TestWatcherAblation & WatcherAblation.PerSourceQualified) != 0;
        // ---- self: the damage source's own abilities; controlled by its controller now (603.3a, layer 2)
        foreach (var sid in sources)
        {
            if (!State.Objects.TryGetValue(sid, out var so) || !Cards.TryGet(so.DefinitionId, out var def) || def == null) continue;
            int ctl = EffectHooks.DerivedController(so, State, Cards);
            foreach (var tr in EffectHooks.EffectiveTriggers(so, State, Cards))
            {
                if (tr.Source != null || !tr.On(TriggerEvent.DealsDamage)) continue;
                var mine = members.Where(d => d.SourceObjectId == sid && (!tr.Combat || d.IsCombat) && RecipientOk(tr.Recipient, d, ctl)).ToList();
                if (mine.Count == 0) continue;
                var hits = perEvent ? mine
                    : tr.Recipient == null || perSource ? mine.Take(1).ToList()
                    : mine.GroupBy(d => d.RecipientPlayerIndex).Select(g => g.First()).ToList();
                foreach (var d in hits)
                    QueueTrigger(ctl, def.Id, sid, $"{def.Name} deals damage", tr.Effect, tr.EffectValue, d.Seq,
                        EffectHooks.LastKnownOf(so, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                        targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional);
            }
        }
        // ---- watchers (combat damage only, damageWatcherNeedsCombat)
        foreach (var wid in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.DealsDamage)) continue;
                var hits = new List<int>();
                foreach (var sid in sources)
                {
                    if (!State.Objects.TryGetValue(sid, out var so) || so.Zone != Zone.Battlefield) continue;
                    if (!Selectors.Matches(tr.Source, LiveCandidate(so), new SelectorContext(wid, wctl, host))) continue;
                    var mine = members.Where(d => d.SourceObjectId == sid && (!tr.Combat || d.IsCombat) && RecipientOk(tr.Recipient, d, wctl)).ToList();
                    if (mine.Count == 0) continue;
                    hits.AddRange(tr.Recipient == null || perSource ? new[] { mine[0].Seq }
                        : mine.GroupBy(d => d.RecipientPlayerIndex).Select(g => g.First().Seq));
                }
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "deals combat damage");
            }
        }
        DetectDealtDamage(members);
    }

    /// <summary>0.3.26 (v0.19, ruling 684f7ce item 4, INT-20): "whenever ~ is dealt damage" and "whenever [a selector] is dealt damage".
    /// 603.2c: once per damage event however much damage is in it, so once per recipient per group (combat damage is one event,
    /// 510.2; one "deals N damage to each" instruction is one, INT-5). Only damage that was dealt is a member (amount > 0): prevented
    /// damage triggers nothing (603.2g, 615). Look forward: the recipient is read live (it is still on the battlefield; SBAs come
    /// after the event). The trigger's source is the recipient (self) or the watcher; its controller is theirs now (603.3a, I23).</summary>
    private void DetectDealtDamage(List<DamageDealtEvent> members)
    {
        bool perMember = (TestWatcherAblation & WatcherAblation.PerMemberIsDealtDamage) != 0;
        var recips = members.Where(d => d.RecipientObjectId != null).GroupBy(d => d.RecipientObjectId!.Value)
            .Select(g => (Id: g.Key, Seqs: perMember ? g.Select(d => d.Seq).ToList() : new List<int> { g.First().Seq })).ToList();
        if (recips.Count == 0) return;
        // ---- self: the recipient's own abilities
        foreach (var (rid, seqs) in recips)
        {
            if (!State.Objects.TryGetValue(rid, out var ro) || ro.Zone != Zone.Battlefield) continue;
            if (!EffectHooks.TryEffectiveDef(ro, State, Cards, out var rdef) || rdef == null) continue;
            int ctl = EffectHooks.DerivedController(ro, State, Cards);
            foreach (var tr in EffectHooks.EffectiveTriggers(ro, State, Cards))
            {
                if (tr.Source != null || !tr.On(TriggerEvent.IsDealtDamage)) continue;
                foreach (var seq in seqs)
                    QueueTrigger(ctl, rdef.Id, rid, $"{rdef.Name} is dealt damage", tr.Effect, tr.EffectValue, seq,
                        EffectHooks.LastKnownOf(ro, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                        targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional);
            }
        }
        // ---- watchers: one trigger per matching recipient (a selector over permanents)
        foreach (var wid in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.IsDealtDamage)) continue;
                var hits = new List<int>();
                foreach (var (rid, seqs) in recips)
                    if (State.Objects.TryGetValue(rid, out var ro) && ro.Zone == Zone.Battlefield
                        && Selectors.Matches(tr.Source, LiveCandidate(ro), new SelectorContext(wid, wctl, host))) hits.AddRange(seqs);
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "is dealt damage");
            }
        }
    }

    /// <summary>0.3.26 (v0.19, ruling 684f7ce items 1-3, INT-20): one declaration of blockers is one event (509.1, INT-4). "Whenever ~
    /// blocks" triggers once per blocker (509.3a); "whenever ~ becomes blocked" once per attacker that this declaration blocked,
    /// however many creatures block it (509.3c). Characteristics are read live right after the declaration (509.3f: as the
    /// creature blocks or becomes blocked). Self abilities first, then watchers (a selector over the blockers / the attackers).</summary>
    private void DetectBlockTriggers(BlockersDeclaredEvent dev)
    {
        if (dev.Assignments.IsEmpty || (TestWatcherAblation & WatcherAblation.BlockTriggersNotDetected) != 0) return;
        bool perBlocker = (TestWatcherAblation & WatcherAblation.BecomesBlockedPerBlocker) != 0;
        var blockers = dev.Assignments.Select(a => a.BlockerId).Distinct().ToList();
        var blocked = perBlocker ? dev.Assignments.Select(a => a.AttackerId).ToList() : dev.Assignments.Select(a => a.AttackerId).Distinct().ToList();
        // ---- self
        foreach (var (ids, ev, what) in new[] { (blockers, TriggerEvent.Blocks, "blocks"), (blocked, TriggerEvent.BecomesBlocked, "becomes blocked") })
            foreach (var id in ids)
            {
                if (!State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield) continue;
                if (!EffectHooks.TryEffectiveDef(o, State, Cards, out var def) || def == null) continue;
                foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
                {
                    if (tr.Source != null || !tr.On(ev)) continue;
                    if (tr.Partner != null)
                    {
                        // 0.3.36 (§8.2, INT-23): one trigger per other creature of this block that matches the partner quality as the
                        // block is declared (509.3f); that creature is the trigger object.
                        var partners = ev == TriggerEvent.Blocks
                            ? dev.Assignments.Where(x => x.BlockerId == id).Select(x => x.AttackerId)
                            : dev.Assignments.Where(x => x.AttackerId == id).Select(x => x.BlockerId);
                        foreach (var pid in partners.Distinct())
                        {
                            if (!State.Objects.TryGetValue(pid, out var po) || po.Zone != Zone.Battlefield) continue;
                            var pc = LiveCandidate(po);
                            pc = pc with { View = pc.View with { Keywords = EffectHooks.EffectiveKeywords(po, State, Cards) } };
                            if (!TestPartnerIgnored && !Selectors.Matches(tr.Partner, pc, new SelectorContext(id, Ctl(o, StoredCtl.Triggers)))) continue;
                            QueueTrigger(Ctl(o, StoredCtl.Triggers), def.Id, id, $"{def.Name} {what}", tr.Effect, tr.EffectValue, dev.Seq,
                                EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer,
                                requiresCommander: tr.RequiresCommander, pump: tr.Pump is { } ppe ? ppe with { TriggerObject = pid } : null, optional: tr.Optional);
                        }
                        continue;
                    }
                    QueueTrigger(Ctl(o, StoredCtl.Triggers), def.Id, id, $"{def.Name} {what}", tr.Effect, tr.EffectValue, dev.Seq,
                        EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                        targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional);
                }
            }
        // ---- watchers
        foreach (var wid in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null) continue;
                var hits = new List<int>();
                foreach (var (ids, ev) in new[] { (blockers, TriggerEvent.Blocks), (blocked, TriggerEvent.BecomesBlocked) })
                {
                    if (!tr.On(ev)) continue;
                    hits.AddRange(ids.Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield
                        && Selectors.Matches(tr.Source, LiveCandidate(o), new SelectorContext(wid, wctl, host))).Select(_ => dev.Seq));
                }
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "blocks / becomes blocked");
            }
        }
    }

    /// <summary>301.5d/603.3a: an Equipment's trigger is its controller's, not the equipped creature's. Ablation: the host's.</summary>
    private int WatcherController(GameObject w, int wctl, int? host)
        => (TestWatcherAblation & WatcherAblation.HostController301_5d) != 0 && host is int h && State.Objects.TryGetValue(h, out var ho)
            ? EffectHooks.DerivedController(ho, State, Cards) : wctl;

    /// <summary>E2 (508.1m, 508.3a/d, INT-4): watchers of one declaration of attackers, look forward (live state after it).</summary>
    private void DetectAttackWatchers(IReadOnlyList<int> attackers, int declSeq)
    {
        if (attackers.Count == 0) return;
        foreach (var wid in State.Battlefield.ToArray())
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.Attacks)) continue;
                var matched = attackers.Where(a => State.Objects.TryGetValue(a, out var ao) && ao.Zone == Zone.Battlefield
                    && Selectors.Matches(tr.Source, LiveCandidate(ao), new SelectorContext(wid, wctl, host))).ToList();
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), matched.Select(_ => declSeq).ToList(), EffectHooks.LastKnownOf(w, State, Cards), "attacks", matched);
            }
        }
    }
}
