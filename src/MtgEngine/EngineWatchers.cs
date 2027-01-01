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
        public List<(QueuedTrigger Trigger, GameState? LookBack)> Queued { get; } = new(); // E8a row 10: triggers queued while the group is open
        public int DealingId { get; init; } // 0.3.42 (D76): one simultaneous dealing (combat | damage groups): the Seq at its open
    }
    /// <summary>0.3.42 (D76, Q1): the simultaneous dealing now under way (a combat damage step or one damage instruction), or null.</summary>
    private int? CurrentDealing => _group is { Kind: "combat" or "damage" } g ? g.DealingId : null;

    /// <summary>0.3.42 (D76, Q1): a redirect used in this dealing has been used: it is retired when the dealing ends.</summary>
    private void RetireDealing(TriggerGroup g)
    {
        if (g.Kind is not ("combat" or "damage")) return;
        foreach (var e in State.ReplacementEffects.Where(r => r.ConsumedDealing == g.DealingId).OrderBy(r => r.Id).ToList())
            CommitLogged(new ReplacementRetiredEvent(_seq++, e.Id, "redirect used"));
    }
    private TriggerGroup? _group;

    /// <summary>TEST-ONLY ablation seams for E1/I22 (each shown failing in WatcherTests). None in production.</summary>
    [Flags] internal enum WatcherAblation { None = 0, PerMemberDetection = 1, LiveLookBack = 2, PerMemberOneOrMore = 4, StoredMoverController = 8, StoredSelfLeaveController = 16,
        OneGroupForBothSteps = 32, HostController301_5d = 64, PerEventSelfDamage = 128, PerSourceQualified = 256,
        NoNewcomerWatchers = 512,
        PerMemberIsDealtDamage = 1024,   // 0.3.26 ablation: "is dealt damage" once per damage member, not once per event (603.2c, 510.2)
        BecomesBlockedPerBlocker = 2048, // 0.3.26 ablation: "becomes blocked" once per blocker, not once (509.3c)
        BlockTriggersNotDetected = 4096, LoneLeaverReadAfter = 8192 } // 0.3.26 ablation: blocks/becomes blocked never detected (the bushido tests must see it) // 0.3.21 (ruling d4391ad, two Knights): enters watchers that entered in the same event are skipped (the bug 603.6a rules out)
    internal WatcherAblation TestWatcherAblation { get; set; }

    /// <summary>Opens the group of a multi-member event. Groups don't nest (an SBA batch or a destroyAll never starts inside
    /// another one); a nested open is a bug.</summary>
    private void OpenGroup(string kind, GameState s0, ImmutableHashSet<int>? lookBack = null)
    {
        if (_group != null) throw new InvalidOperationException($"E1: trigger group '{kind}' opened inside group '{_group.Kind}'.");
        _group = new TriggerGroup { Kind = kind, S0 = s0, LookBack = lookBack ?? ImmutableHashSet<int>.Empty, DealingId = _seq };
    }

    private void CloseGroup(string kind)
    {
        var g = _group ?? throw new InvalidOperationException($"E1: trigger group '{kind}' closed without being open.");
        if (g.Kind != kind) throw new InvalidOperationException($"E1: closing trigger group '{kind}' but '{g.Kind}' is open.");
        _group = null;
        RetireDealing(g);
        DetectWatchers(g);
    }

    /// <summary>A committed move: a member of the open group, or a group of one. S0 of a single move is the state immediately
    /// before its commit (CommitLogged).</summary>
    private void WatchMove(ObjectMovedZoneEvent ev)
    {
        if (ev.FromZone is not (Zone.Battlefield or Zone.Graveyard) && ev.NewObject.Zone != Zone.Battlefield) return; // E9a row 6: + out of a graveyard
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
        CheckStory(); // E8a (702.195c): the event or simultaneous group is complete, its triggers not yet looked for
        foreach (var (q, back) in g.Queued) if (State.QueuedTriggers.Any(x => x.TriggerId == q.TriggerId)) QueueExtra(q, back); // E8a row 10
        var left = g.Moves.Where(m => m.FromZone == Zone.Battlefield).ToList();
        if (left.Count > 0) DetectLeaveWatchers(left, (TestWatcherAblation & WatcherAblation.LiveLookBack) != 0 ? State : g.S0);
        var unburied = g.Moves.Where(m => m.FromZone == Zone.Graveyard && m.NewObject.Zone != Zone.Graveyard).ToList(); // E9a row 6
        if (unburied.Count > 0) DetectGraveyardLeaves(unburied, TestGraveyardWatchersLive ? State : g.S0);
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
            foreach (var wid in TokenGroups.MayWatch(view, Cards, TriggerEvent.Dies, TriggerEvent.LeavesBattlefield))
            {
                if (!view.Objects.TryGetValue(wid, out var w)) continue;
                if (!EffectHooks.TryEffectiveDef(w, view, Cards, out var wdef) || wdef == null) continue;
                int wctl = EffectHooks.DerivedController(w, view, Cards);
                foreach (var tr in EffectHooks.EffectiveTriggers(w, view, Cards))
                {
                    if (tr.Source == null || !(tr.On(TriggerEvent.Dies) || tr.On(TriggerEvent.LeavesBattlefield))) continue;
                    var hits = new List<int>(); var hitObjs = new List<int>(); var hitPlayers = new List<int?>();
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
                            Supers(l.IsLegendary, basic), l.IsToken,
                            Power: l.Types?.Contains("Creature") == true ? l.Power : null, Toughness: l.Types?.Contains("Creature") == true ? l.Toughness : null, // 0.3.37: stats from LKI (603.10a)
                            Attached: l.Attachments is { } la ? la.Select(LkiAttachmentView).ToList() : null));
                        int? host = l.Attachments is { } at && at.Any(a => a.Id == wid) ? m.OldObjectId : null; // never HostOf on a departed host
                        if (Selectors.Matches(tr.Source, cand, new SelectorContext(wid, wctl, host))) { hits.Add(m.Seq); hitObjs.Add(m.OldObjectId); hitPlayers.Add(ctl); }
                    }
                    QueueWatcher(tr, wdef, wid, wctl, hits, EffectHooks.LastKnownOf(w, view, Cards),
                        tr.On(TriggerEvent.LeavesBattlefield) ? "leaves" : "dies", hitObjs, hitPlayers, lookBack: view); // 0.3.37: "that player" = the mover's controller (603.10a)
                }
            }
        }

    }

    /// <summary>0.3.37 (§3.2): an attachment of a departed permanent, from its logged id and definition (printed types, I21).</summary>
    private CharView LkiAttachmentView(AttachmentInfo a)
        => Cards.TryGet(a.DefinitionId, out var ad) && ad != null
            ? new CharView(-1, (IReadOnlyList<string>?)ad.Types ?? Array.Empty<string>(), (ad.Subtypes ?? new List<string>()).Select(SubtypeTable.Normalize).ToList())
            : new CharView(-1, Array.Empty<string>());

    /// <summary>Enters watchers, looking forward (603.6a): the state after the whole event, newcomers included.</summary>
    private void DetectEnterWatchers(List<(int Id, int Seq)> entered)
    {
        var views = new Dictionary<int, Candidate>();
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.EntersBattlefield))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if ((TestWatcherAblation & WatcherAblation.NoNewcomerWatchers) != 0 && entered.Any(e => e.Id == wid)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.EntersBattlefield)) continue;
                var hits = new List<int>(); var hobj = new List<int>();
                foreach (var (id, seq) in entered)
                {
                    if (!State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield) continue;
                    if (!views.TryGetValue(id, out var cand)) views[id] = cand = LiveCandidate(o); // 0.3.37: full view (stats, attachedBy), once per entrant
                    if (Selectors.Matches(tr.Source, cand, new SelectorContext(wid, wctl, host))) { hits.Add(seq); hobj.Add(id); }
                }
                QueueWatcher(tr, wdef, wid, wctl, hits, EffectHooks.LastKnownOf(w, State, Cards), "ETB", hobj);
            }
        }
    }

    /// <summary>603.2c / INT-4: one trigger per matching member, or one per event for "one or more". The triggered ability's
    /// source is the watcher (113.7a: it resolves without it), its controller the watcher's (603.3a).</summary>
    private void QueueWatcher(TriggerDef tr, CardDefinition wdef, int wid, int wctl, List<int> hits, LastKnownInfo wlki, string what, List<int>? objects = null,
        List<int?>? players = null, List<int?>? amounts = null, GameState? lookBack = null) // 0.3.37: per hit, the trigger object, the event's player and amount (§5.2-5.3)
    {
        if (hits.Count == 0) return;
        if (tr.OneOrMore && amounts is { Count: > 1 }) amounts = new List<int?> { Numbers.Sum(amounts, a => a ?? 0) }; // E10: one trigger for the whole event: all of it
        bool once = tr.OneOrMore && (TestWatcherAblation & WatcherAblation.PerMemberOneOrMore) == 0;
        int n = 0;
        foreach (var seq in once ? hits.Take(1) : hits)
        {
            // 0.3.36 (§8.3): an effect on the trigger object (Atarka's "it gains double strike") is stamped with the object it saw.
            var pump = tr.Pump is { Word: "triggerObject" } tp && objects != null && n < objects.Count ? tp with { TriggerObject = objects[n] } : tr.Pump;
            if (pump is { DamageSource: "triggerObject" } && objects != null && n < objects.Count) pump = pump with { TriggerObject = objects[n] };
            int? ep = players != null && n < players.Count ? players[n] : null, ea = amounts != null && n < amounts.Count ? amounts[n] : null;
            // D102: what this trigger saw: its own hit, or every one of them when it triggers once for all.
            ImmutableArray<int>? saw = objects == null ? null : once ? objects.Distinct().ToImmutableArray() : n < objects.Count ? ImmutableArray.Create(objects[n]) : null;
            n++;
            QueueTrigger(wctl, wdef.Id, wid, $"{wdef.Name} {what} ({(tr.OneOrMore ? "watcher, one or more" : "watcher")})",
                tr.Effect, tr.EffectValue, seq, wlki, tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, eventPlayer: ep, eventAmount: ea, lookBack: lookBack, oncePerTurn: tr.OncePerTurn, ability: tr, cause: saw);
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
        { _carriedDamage = _group.Damage.ToList(); var cg = _group; _group = null; RetireDealing(cg); return; }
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

    /// <summary>0.3.37: the full characteristics view (stats, attachments, keywords: v0.26 watcher sources), I21.</summary>
    private Candidate LiveCandidate(GameObject o) => Amounts.FullCandidate(o, State, Cards);

    /// <summary>Recipient filter: a player recipient matching the selector, relative to the trigger's controller.</summary>
    private bool RecipientOk(Selector? r, DamageDealtEvent d, int ctl)
        => r == null || (d.RecipientPlayerIndex is int p
            ? Selectors.Matches(r, new Candidate(CandidateKind.Player, p, new CharView(p, Array.Empty<string>())), new SelectorContext(-1, ctl))
            // 0.3.46 (v0.30, The Reaver Cleaver): "to a player or planeswalker": a permanent recipient as damage left it (detected before SBA, 704.3)
            : d.RecipientObjectId is int ro && State.Objects.TryGetValue(ro, out var rob) && rob.Zone == Zone.Battlefield
              && Selectors.Matches(r, Amounts.PermanentCandidate(rob, State, Cards), new SelectorContext(-1, ctl)));

    /// <summary>Damage triggers of one event (603.10: look forward; the sources still exist). INT-5: an unqualified "whenever ~
    /// deals damage" triggers once per (source, event); a recipient-qualified one once per (source, matching recipient).</summary>
    private void DetectDamage(List<DamageDealtEvent> members)
    {
        if (members.Count == 0) return;
        var sources = members.Select(d => d.SourceObjectId).Distinct().ToList();
        DetectLifelinkGains(members); // E8b (119.9, 702.15e)
        QueueMonarchHits(members); // D112 (726.2)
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
                    : mine.GroupBy(d => (d.RecipientPlayerIndex, d.RecipientObjectId)).Select(g => g.First()).ToList(); // INT-5; 0.3.46: a planeswalker recipient too
                foreach (var d in hits)
                {
                    // 0.3.46 (The Reaver Cleaver's "that many", 603.2g, 120.3): the damage dealt to this trigger's recipient (or by this
                    // event, or in all when one trigger covers them), stamped on the queued trigger (D70).
                    int much = perEvent ? d.Amount : tr.Recipient == null || perSource ? Numbers.Sum(mine, x => x.Amount)
                        : Numbers.Sum(mine.Where(x => x.RecipientPlayerIndex == d.RecipientPlayerIndex && x.RecipientObjectId == d.RecipientObjectId), x => x.Amount);
                    QueueTrigger(ctl, def.Id, sid, $"{def.Name} deals damage", tr.Effect, tr.EffectValue, d.Seq,
                        EffectHooks.LastKnownOf(so, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                        targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition,
                        eventAmount: UsesEventAmount(tr) ? much : null, ability: tr);
                }
            }
        }
        // ---- watchers (combat damage only, damageWatcherNeedsCombat)
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.DealsDamage))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.DealsDamage)) continue;
                var hits = new List<int>();
                if (tr.AmountAtLeast > 0)
                {
                    // 0.3.42 (v0.28, §1.6): any source (a spell too), combat or not. The source's controller is the one the event states
                    // (I23, read when the damage was dealt); one trigger per (source, recipient) whose committed final amount is at least
                    // N (603.2c; Torbran and prevention already applied, Worship leaves Amount alone, 120.4c). Unqualified: per source (INT-5).
                    var from = tr.Pump?.List is { } pl && pl.Any(IsPlayerSacrifice) ? new List<int?>() : null; var fromObj = new List<int>(); var fromAmt = new List<int?>(); // E10: "it", "that much". E9b: "that player" = the source's controller as the damage was dealt
                    foreach (var g in members.Where(d => (!tr.Combat || d.IsCombat) && RecipientOk(tr.Recipient, d, wctl)
                                 && (tr.Source.Controller switch { "you" => d.SourceController == wctl, "opponent" => d.SourceController != wctl, _ => true }))
                             .GroupBy(d => tr.Recipient == null ? (d.SourceObjectId, (int?)null, (int?)null) : (d.SourceObjectId, d.RecipientPlayerIndex, d.RecipientObjectId)))
                        if (Numbers.Sum(g, d => d.Amount) >= tr.AmountAtLeast) { hits.Add(g.First().Seq); from?.Add(g.First().SourceController); fromObj.Add(g.Key.SourceObjectId); fromAmt.Add(Numbers.Sum(g, d => d.Amount)); }
                    QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "deals damage", fromObj, from, UsesEventAmount(tr) ? fromAmt : null);
                    continue;
                }
                var hitObj = new List<int>(); var hitAmt = new List<int?>(); // E10: the source that dealt it and how much, per trigger
                var hitPlayer = new List<int?>();
                foreach (var sid in sources)
                {
                    if (!State.Objects.TryGetValue(sid, out var so) || so.Zone != Zone.Battlefield) continue;
                    if (!Selectors.Matches(tr.Source, LiveCandidate(so), new SelectorContext(wid, wctl, host))) continue;
                    var mine = members.Where(d => d.SourceObjectId == sid && (!tr.Combat || d.IsCombat) && RecipientOk(tr.Recipient, d, wctl)).ToList();
                    if (mine.Count == 0) continue;
                    foreach (var part in tr.Recipient == null || perSource ? new[] { mine } : mine.GroupBy(d => d.RecipientPlayerIndex).Select(g => g.ToList()).ToArray())
                    {
                        hits.Add(part[0].Seq); hitObj.Add(sid); hitAmt.Add(Numbers.Sum(part, d => d.Amount)); hitPlayer.Add(part[0].RecipientPlayerIndex);
                    }
                }
                if (tr.OneOrMore && tr.Recipient != null && !perSource) // 603.2c: "to a player": once for each player hit, with the damage dealt to that player (rulings 2019-10-04, 2023-09-01)
                {
                    foreach (var g in Enumerable.Range(0, hits.Count).GroupBy(i => hitPlayer[i]))
                        QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), g.Select(i => hits[i]).ToList(), EffectHooks.LastKnownOf(w, State, Cards), "deals combat damage", g.Select(i => hitObj[i]).ToList(), amounts: UsesEventAmount(tr) ? g.Select(i => hitAmt[i]).ToList() : null);
                    continue;
                }
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "deals combat damage", hitObj, amounts: UsesEventAmount(tr) ? hitAmt : null);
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
            .Select(g => (Id: g.Key, Seqs: perMember ? g.Select(d => d.Seq).ToList() : new List<int> { g.First().Seq },
                Amounts: perMember ? g.Select(d => d.Amount).ToList() : new List<int> { Numbers.Sum(g, d => d.Amount) })).ToList(); // 0.3.37: the damage dealt (603.2g)
        if (recips.Count == 0) return;
        // ---- self: the recipient's own abilities
        foreach (var (rid, seqs, amts) in recips)
        {
            if (!State.Objects.TryGetValue(rid, out var ro) || ro.Zone != Zone.Battlefield) continue;
            if (!EffectHooks.TryEffectiveDef(ro, State, Cards, out var rdef) || rdef == null) continue;
            int ctl = EffectHooks.DerivedController(ro, State, Cards);
            foreach (var tr in EffectHooks.EffectiveTriggers(ro, State, Cards))
            {
                if (tr.Source != null || !tr.On(TriggerEvent.IsDealtDamage)) continue;
                for (int k = 0; k < seqs.Count; k++)
                    QueueOne(tr, rdef, rid, ctl, seqs[k], EffectHooks.LastKnownOf(ro, State, Cards), "is dealt damage", rid, null, amts[k]);
            }
        }
        // ---- watchers: one trigger per matching recipient (a selector over permanents)
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.IsDealtDamage))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.IsDealtDamage)) continue;
                var hits = new List<int>(); var hobj = new List<int>(); var hamt = new List<int?>();
                foreach (var (rid, seqs, amts) in recips)
                    if (State.Objects.TryGetValue(rid, out var ro) && ro.Zone == Zone.Battlefield
                        && Selectors.Matches(tr.Source, LiveCandidate(ro), new SelectorContext(wid, wctl, host)))
                    { hits.AddRange(seqs); hobj.AddRange(seqs.Select(_ => rid)); hamt.AddRange(amts.Select(a => (int?)a)); }
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "is dealt damage", hobj, amounts: hamt);
            }
        }
    }

    /// <summary>0.3.26 (v0.19, ruling 684f7ce items 1-3, INT-20): one declaration of blockers is one event (509.1, INT-4). "Whenever ~
    /// blocks" triggers once per blocker (509.3a); "whenever ~ becomes blocked" once per attacker that this declaration blocked,
    /// however many creatures block it (509.3c). Characteristics are read live right after the declaration (509.3f: as the
    /// creature blocks or becomes blocked). Self abilities first, then watchers (a selector over the blockers / the attackers).</summary>
    private void DetectBlockTriggers(BlockersDeclaredEvent dev)
    {
        var unblocked = UnblockedBy(dev); // D105 (509.3g)
        if (dev.Assignments.IsEmpty && unblocked.Count == 0 || (TestWatcherAblation & WatcherAblation.BlockTriggersNotDetected) != 0) return;
        bool perBlocker = (TestWatcherAblation & WatcherAblation.BecomesBlockedPerBlocker) != 0;
        var blockers = dev.Assignments.Select(a => a.BlockerId).Distinct().ToList();
        var blocked = perBlocker ? dev.Assignments.Select(a => a.AttackerId).ToList() : dev.Assignments.Select(a => a.AttackerId).Distinct().ToList();
        // ---- self
        foreach (var (ids, ev, what) in new[] { (blockers, TriggerEvent.Blocks, "blocks"), (blocked, TriggerEvent.BecomesBlocked, "becomes blocked"), (unblocked, TriggerEvent.AttacksUnblocked, "attacks and isn't blocked") })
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
                                requiresCommander: tr.RequiresCommander, pump: tr.Pump is { } ppe ? ppe with { TriggerObject = pid } : null, optional: tr.Optional, condition: tr.Condition, ability: tr, cause: ImmutableArray.Create(pid));
                        }
                        continue;
                    }
                    QueueTrigger(Ctl(o, StoredCtl.Triggers), def.Id, id, $"{def.Name} {what}", tr.Effect, tr.EffectValue, dev.Seq,
                        EffectHooks.LastKnownOf(o, State, Cards), tr.IfControls, delayedUntil: tr.DelayedUntilStep,
                        targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, ability: tr);
                }
            }
        // ---- watchers
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.Blocks, TriggerEvent.BecomesBlocked, TriggerEvent.AttacksUnblocked))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null) continue;
                var hits = new List<int>(); var hobj = new List<int>(); // E10: the creature that blocks / is blocked ("it")
                foreach (var (ids, ev) in new[] { (blockers, TriggerEvent.Blocks), (blocked, TriggerEvent.BecomesBlocked), (unblocked, TriggerEvent.AttacksUnblocked) })
                {
                    if (!tr.On(ev)) continue;
                    hobj.AddRange(ids.Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield
                        && Selectors.Matches(tr.Source, LiveCandidate(o), new SelectorContext(wid, wctl, host))));
                }
                hits.AddRange(hobj.Select(_ => dev.Seq));
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), hits, EffectHooks.LastKnownOf(w, State, Cards), "blocks / becomes blocked", hobj);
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
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.Attacks))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.Attacks)) continue;
                if (tr.Alone && attackers.Count != 1 && (TestB2Ablation & B2Ablation.AloneIgnored) == 0) continue; // 0.3.37 (506.5: the only creature declared)
                var matched = attackers.Where(a => State.Objects.TryGetValue(a, out var ao) && ao.Zone == Zone.Battlefield
                    && Selectors.Matches(tr.Source, LiveCandidate(ao), new SelectorContext(wid, wctl, host))).ToList();
                if (tr.AtLeast > 0 && matched.Count < tr.AtLeast && (TestB3AttackAblation & B3AttackAblation.AtLeastIgnored) == 0) continue; // 0.3.38 (508.3d): at least N of them
                QueueWatcher(tr, wdef, wid, WatcherController(w, wctl, host), matched.Select(_ => declSeq).ToList(), EffectHooks.LastKnownOf(w, State, Cards), "attacks", matched);
            }
        }
    }

    // ================================================================== 0.3.37 (v0.26): cast, tapped, target triggers (walkthrough 2026-12-11-batch2 §2)

    /// <summary>TEST-ONLY ablations (0.3.37, ruling 6233943's list): a spell copy triggers castSpell (707.10 ignored); entering tapped
    /// triggers becomesTapped (603.2e ignored).</summary>
    [Flags] internal enum B2Ablation { None = 0, CopyIsCast = 1, EnterTappedTriggers = 2, AloneIgnored = 4, EnteredIgnored = 8 }
    internal static B2Ablation TestB2Ablation { get; set; }
    /// <summary>TEST-ONLY ablations (0.3.38, rule 10): the "at least N" threshold is ignored (any one matching attacker triggers);
    /// a random choice draws from a fresh stream and leaves the game's stream where it was (I8); a transform trigger ignores
    /// whether its source has transformed since it was put on the stack (701.27g).</summary>
    [Flags] internal enum B3AttackAblation { None = 0, AtLeastIgnored = 1, RandomFreshStream = 2, TransformIgnoresStamp = 4 }
    internal static B3AttackAblation TestB3AttackAblation { get; set; }

    /// <summary>One trigger of `tr` on watcher/source `wid`, with its trigger object and the event's player and amount stamped (§5.2-5.3).</summary>
    private void QueueOne(TriggerDef tr, CardDefinition wdef, int wid, int wctl, int seq, LastKnownInfo wlki, string what, int? triggerObject, int? eventPlayer, int? eventAmount = null)
    {
        var pump = tr.Pump is { } tp && (tp.Word == "triggerObject" || tp.DamageSource == "triggerObject") && triggerObject is int to ? tp with { TriggerObject = to } : tr.Pump;
        QueueTrigger(wctl, wdef.Id, wid, $"{wdef.Name} {what}", tr.Effect, tr.EffectValue, seq, wlki, tr.IfControls, delayedUntil: tr.DelayedUntilStep,
            targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander, search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: pump, tokenId: tr.TokenId,
            targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, eventPlayer: eventPlayer, eventAmount: eventAmount, oncePerTurn: tr.OncePerTurn, ability: tr, cause: triggerObject is int cto ? ImmutableArray.Create(cto) : null);
    }

    /// <summary>The spell as it became cast (601.2i): its definition's characteristics (the Adventure's when cast as one, 716.3), its
    /// caster, its printed mana value (a cost reduction changes what was paid, not the mana value, 202.3).</summary>
    private Candidate CastSpellCandidate(SpellCastEvent sc)
    {
        if (!Cards.TryGet(sc.DefinitionId, out var def) || def == null) return new Candidate(CandidateKind.Spell, sc.StackObjectId, new CharView(sc.Controller, Array.Empty<string>()));
        var v = Costs.SpellView(def, sc.Controller);
        return new Candidate(CandidateKind.Spell, sc.StackObjectId, v with { Subtypes = (v.Subtypes ?? Array.Empty<string>()).Select(SubtypeTable.Normalize).ToList(),
            Supertypes = Supers(def.IsLegendary, def.IsBasicLand), ManaValue = Costs.ManaValueOnStack(def, sc.Choices?.X) }); // 202.3e
    }

    /// <summary>castSpell (601.2i): every battlefield watcher whose source selector matches the spell, once per spell (603.2c). The
    /// trigger player is the caster. A copy is not cast (707.10): SpellCopiedEvent never reaches here (ablation CopyIsCast).</summary>
    private void DetectCastTriggers(int seq, int caster, Candidate spell, bool copied = false)
    {
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.CastSpell))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.CastSpell) || (copied && !tr.OrCopied)) continue; // batch 7b: a copy only for "cast or copy"
                var ctx = new SelectorContext(wid, wctl, host);
                if (!Selectors.Matches(Batch7bAmounts.Bind(tr.Source, w), spell, ctx) || !IsNthThisTurn(tr, Batch7bAmounts.Bind(tr.Source, w), caster, ctx)) continue;
                QueueOne(tr, wdef, wid, WatcherController(w, wctl, host), seq, EffectHooks.LastKnownOf(w, State, Cards), "cast trigger", spell.Id, caster);
            }
        }
    }

    /// <summary>becomesTapped (603.2e, 701.26a): a permanent that was untapped on the battlefield became tapped (an object entering
    /// tapped never was untapped there; a tap of a tapped permanent logs nothing). Self abilities and watchers, read live.</summary>
    private void DetectTapTriggers(int seq, int objectId)
    {
        if (!State.Objects.TryGetValue(objectId, out var o) || o.Zone != Zone.Battlefield) return;
        if (EffectHooks.TryEffectiveDef(o, State, Cards, out var def) && def != null)
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
                if (tr.Source == null && tr.On(TriggerEvent.BecomesTapped))
                    QueueOne(tr, def, objectId, Ctl(o, StoredCtl.Triggers), seq, EffectHooks.LastKnownOf(o, State, Cards), "becomes tapped", objectId, null);
        var cand = Amounts.FullCandidate(o, State, Cards);
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.BecomesTapped))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
                if (tr.Source != null && tr.On(TriggerEvent.BecomesTapped) && Selectors.Matches(tr.Source, cand, new SelectorContext(wid, wctl, host)))
                    QueueOne(tr, wdef, wid, WatcherController(w, wctl, host), seq, EffectHooks.LastKnownOf(w, State, Cards), "becomes tapped (watcher)", objectId, null);
        }
    }

    /// <summary>becomesTarget (601.2i spells, 602.2b activated, 603.3d triggered; INT-24): once per targeted permanent per spell or
    /// ability (603.2c), if the spell or ability's controller matches `by` (relative to the trigger's controller). The trigger player is
    /// that controller. A copy's targets become targets too (Dormant Gomazoa, Wizards ruling 2010-06-15; D94), and so do new targets chosen for it, but not those that stay (603.2e; D116).
    /// <paramref name="stackId"/>: the spell or ability, for ward.</summary>
    private void DetectTargetTriggers(int seq, int byPlayer, ImmutableArray<Target> targets, int stackId, bool bySpell = false)
    {
        if (targets.IsDefaultOrEmpty) return;
        var ids = targets.Where(t => t.Type == TargetType.Permanent).Select(t => t.Id).Distinct().ToList();
        foreach (var tid in ids)
        {
            if (!State.Objects.TryGetValue(tid, out var o) || o.Zone != Zone.Battlefield) continue;
            if (EffectHooks.TryEffectiveDef(o, State, Cards, out var def) && def != null)
            {
                int ctl = Ctl(o, StoredCtl.Triggers);
                foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
                    if (tr.Source == null && tr.On(TriggerEvent.BecomesTarget) && ByOk(tr.By, byPlayer, ctl, bySpell))
                        QueueOne(tr, def, tid, ctl, seq, EffectHooks.LastKnownOf(o, State, Cards), "becomes the target", tid, byPlayer);
                QueueWards(o, def, byPlayer, seq, stackId);
            }
        }
        foreach (var wid in TokenGroups.MayWatch(State, Cards, TriggerEvent.BecomesTarget))
        {
            if (!State.Objects.TryGetValue(wid, out var w)) continue;
            if (!EffectHooks.TryEffectiveDef(w, State, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, State, Cards);
            int? host = EffectHooks.HostOf(w, State)?.Id;
            foreach (var tr in EffectHooks.EffectiveTriggers(w, State, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.BecomesTarget) || !ByOk(tr.By, byPlayer, WatcherController(w, wctl, host), bySpell)) continue;
                foreach (var tid in ids)
                    if (State.Objects.TryGetValue(tid, out var o) && o.Zone == Zone.Battlefield
                        && Selectors.Matches(tr.Source, Amounts.FullCandidate(o, State, Cards), new SelectorContext(wid, wctl, host)))
                        QueueOne(tr, wdef, wid, WatcherController(w, wctl, host), seq, EffectHooks.LastKnownOf(w, State, Cards), "becomes the target (watcher)", tid, byPlayer);
            }
        }
    }

    /// <summary>0.3.42 (v0.28, §8, Goldspan; 115.1): `by` with `of: spell` needs a spell (not an ability); `of` player or any, or none,
    /// takes both. Its `controller` is the spell or ability's controller, relative to the trigger's.</summary>
    private static bool ByOk(Selector? by, int byPlayer, int ctl, bool bySpell = false)
    {
        if (by == null) return true;
        if (by.Of == "spell" && !bySpell && !TestB4BySpellIgnored) return false;
        var asPlayer = by.Of is "spell" or "any" ? by with { Of = null } : by;
        return Selectors.Matches(asPlayer, new Candidate(CandidateKind.Player, byPlayer, new CharView(byPlayer, Array.Empty<string>())), new SelectorContext(-1, ctl));
    }
    /// <summary>TEST-ONLY ablation (0.3.42, §8): `by: {of: spell}` takes an ability too.</summary>
    internal static bool TestB4BySpellIgnored;
}
