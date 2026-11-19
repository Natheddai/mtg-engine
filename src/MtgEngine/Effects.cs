using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// Placeholder effect interfaces so later phases (layers, replacement, combat) hook in
// without rewrites. Engine calls EffectHooks at defined points; Phase 1 registers nothing.
// Schema v2: Propose is the single pre-event interception point ("would" hook).
// Zone changes, draws, damage, and life changes are proposed here before commit.
// Nothing registers in Phase 2; Phase 3 replacement effects plug in here.
namespace MtgEngine;

/// <summary>Continuous effect (CR 611; layers CR 613 land in Phase 3). Placeholder.</summary>
public interface IContinuousEffect
{
    string Name { get; }
    /// <summary>Layer 1..7 per CR 613.1. Phase 1 effects must return 7 (or throw if misused).</summary>
    int Layer { get; }
    bool AppliesTo(GameObject obj, GameState state);
    GameObject Apply(GameObject obj, GameState state);
}

/// <summary>Replacement effect (CR 614-616). Placeholder.</summary>
public interface IReplacementEffect
{
    string Name { get; }
    bool AppliesTo(GameEvent ev, GameState state);
    /// <summary>Return a substitute event, or null to mean "use original".</summary>
    GameEvent? Replace(GameEvent ev, GameState state);
}

/// <summary>Static registry consulted by the engine. Empty in Phase 2 (except query defaults).</summary>
public static class EffectHooks
{
    private static readonly List<IContinuousEffect> _continuous = new();
    private static readonly List<IReplacementEffect> _replacement = new();

    public static IReadOnlyList<IContinuousEffect> Continuous => _continuous;
    public static IReadOnlyList<IReplacementEffect> Replacement => _replacement;

    public static void RegisterContinuous(IContinuousEffect e) => _continuous.Add(e);
    public static void RegisterReplacement(IReplacementEffect e) => _replacement.Add(e);
    public static void ClearAll() { _continuous.Clear(); _replacement.Clear(); }

    /// <summary>Apply replacement to an event (identity in Phase 2).</summary>
    public static GameEvent ApplyReplacement(GameEvent ev, GameState state)
    {
        foreach (var r in _replacement)
            if (r.AppliesTo(ev, state))
                return r.Replace(ev, state) ?? ev;
        return ev;
    }

    /// <summary>
    /// Single pre-event interception point ("would" hook): zone changes, draws,
    /// damage, and life changes are proposed here before being committed to the log.
    /// Phase 3 replacement effects will intercept here. Returns the event to commit.
    /// </summary>
    public static GameEvent Propose(GameEvent proposed, GameState state)
        => ApplyReplacement(proposed, state);

    // ---- keyword / stat queries (layers slice: derived reads, CR 613) ----

    /// <summary>CR 613.1 layer for a static node. "modifyPT" is the live 7c
    /// dispatch name; the "pump" arm stays for pre-0.2.9 log entries (older
    /// engines logged Node="pump" verbatim, and the applier stores entries
    /// verbatim — dropping the arm would silently un-apply old logs).
    /// Files never carry a layer (draft §0); the engine maps nodes to layers.</summary>
    public static int LayerOf(string node) => node switch
    {
        "setController" => 2,
        "changeTypes" => 4,
        "changeColors" => 5,
        "grantKeyword" or "removeKeyword" or "removeAllAbilities" => 6,
        "definePT" => 71,
        "setPT" => 72,
        "pump" or "modifyPT" => 73,
        _ => 73,
    };

    /// <summary>One layer op for dependency ordering (613.8): which
    /// characteristics an op reads (for its target match) and writes.</summary>
    public sealed record LayerOpKey(int Index, int Timestamp, bool ReadsController, bool ReadsTypes, bool WritesController, bool WritesTypes);

    /// <summary>613.8 application order within one layer: dependency first
    /// (an op that another's target match depends on goes first), else
    /// timestamp (613.7). Dependency loops fall back to pure timestamp
    /// order (613.8b). Returns the op indices in application order.
    /// Pure, deterministic, no engine state — unit-tested directly.</summary>
    public static int[] DependencyOrder(IList<LayerOpKey> ops)
    {
        int n = ops.Count;
        var succ = new List<int>[n];
        for (int i = 0; i < n; i++) succ[i] = new List<int>();
        var indeg = new int[n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                if (i == j) continue;
                bool iDependsOnJ = (ops[j].WritesController && ops[i].ReadsController)
                    || (ops[j].WritesTypes && ops[i].ReadsTypes);
                if (iDependsOnJ) { succ[j].Add(i); indeg[i]++; }
            }
        var ready = new SortedSet<(int ts, int pos)>();
        for (int i = 0; i < n; i++) if (indeg[i] == 0) ready.Add((ops[i].Timestamp, i));
        var order = new List<int>();
        while (ready.Count > 0)
        {
            var first = ready.Min; ready.Remove(first);
            order.Add(ops[first.pos].Index);
            foreach (int k in succ[first.pos])
                if (--indeg[k] == 0) ready.Add((ops[k].Timestamp, k));
        }
        if (order.Count != n)
            return ops.OrderBy(o => o.Timestamp).ThenBy(o => o.Index).Select(o => o.Index).ToArray();
        return order.ToArray();
    }

    private static List<string> PrintedTypes(GameObject obj, GameState state, CardDatabase cards)
    {
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null && def.Types != null && def.Types.Count > 0)
            return new List<string>(def.Types);
        if (def != null && def.IsCreature) return new List<string> { "Creature" };
        if (def != null && def.IsLand) return new List<string> { "Land" };
        return new List<string>();
    }

    private static List<string> PrintedSubtypes(GameObject obj, GameState state, CardDatabase cards)
    {
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null && def.Subtypes != null)
            return new List<string>(def.Subtypes);
        return new List<string>();
    }

    private static List<string> PrintedColors(GameObject obj, GameState state, CardDatabase cards)
    {
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null && def.Colors != null)
            return new List<string>(def.Colors);
        return new List<string>();
    }

    /// <summary>Copy entry for this object, if it entered as a copy (707).</summary>
    public static CopyEntry? CopyEntryFor(GameObject obj, GameState state)
    {
        foreach (var e in state.CopyEffects)
            if (e.ObjectId == obj.Id) return e;
        return null;
    }

    /// <summary>Effective printed definition: the copied definition minus
    /// 707.2 exceptions when the object entered as a copy, else the object's
    /// own printed definition. Null state skips the copy lookup (hand/stack
    /// contexts where copies never exist); unknown ids stay unknown.</summary>
    public static bool TryEffectiveDef(GameObject obj, GameState state, CardDatabase cards, out CardDefinition? def)
    {
        def = null;
        if (!cards.TryGet(obj.DefinitionId, out var printed) || printed == null) return false;
        var e = CopyEntryFor(obj, state);
        if (e == null) { def = printed; return true; }
        if (!cards.TryGet(e.CopiedDefId, out var copied) || copied == null) return false;
        var noKw = e.ExceptKeywords;
        var noTy = e.ExceptTypes;
        def = copied with
        {
            Keywords = copied.Keywords == null ? null
                : copied.Keywords.Where(k => noKw == null || !noKw.Value.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList(),
            Types = copied.Types == null ? null
                : copied.Types.Where(t => noTy == null || !noTy.Value.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList(),
            Subtypes = copied.Subtypes == null ? null
                : copied.Subtypes.Where(t => noTy == null || !noTy.Value.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList(),
        };
        return true;
    }

    /// <summary>Snapshot the copiable values of a copy target (CR 707.2):
    /// the ULTIMATE printed definition (copy chains resolve here, exceptions
    /// union across the chain) plus this copy's own 707.2 exceptions.</summary>
    public static (string CopiedDefId, List<string> ExceptKeywords, List<string> ExceptTypes) CopySnapshot(
        GameObject target, GameState state, List<string>? exceptKeywords, List<string>? exceptTypes)
    {
        string defId = target.DefinitionId;
        var kw = new List<string>();
        var ty = new List<string>();
        var e = CopyEntryFor(target, state);
        if (e != null)
        {
            defId = e.CopiedDefId;
            if (e.ExceptKeywords != null) kw.AddRange(e.ExceptKeywords);
            if (e.ExceptTypes != null) ty.AddRange(e.ExceptTypes);
        }
        if (exceptKeywords != null) kw.AddRange(exceptKeywords);
        if (exceptTypes != null) ty.AddRange(exceptTypes);
        return (defId, kw, ty);
    }

    /// <summary>Static-entry match (0.3.0, slice A2): the entry's pre-0.6 word stands for its `staticAffected` selector
    /// (v06 shorthand table), evaluated by `Selectors` over the caller's characteristics view (I21). The entry keeps the word,
    /// so the log shape is unchanged; an unknown word matches nothing.</summary>
    private static bool TeamMatches(string target, GameObject obj, int controller, List<string> types, GameObject src)
    {
        var sel = Selectors.Shorthand("staticAffected", target);
        return sel != null && Selectors.Matches(sel, new Candidate(CandidateKind.Permanent, obj.Id, new CharView(controller, types)),
            new SelectorContext(src.Id, src.ControllerIndex));
    }

    /// <summary>Whether this static entry currently applies to this object at
    /// the given layer context (controller/types already derived through
    /// previous layers by the caller). Static abilities of permanents affect
    /// battlefield permanents only; the source must be on the battlefield
    /// (611.2a retirement is logged, this is the read backstop); asLongAs
    /// re-checks its while clause at application (resumes when true).</summary>
    public static bool EntryAppliesTo(ContinuousEffectEntry e, GameObject obj, int controller, List<string> types, GameState state, CardDatabase cards)
    {
        if (obj.Zone != Zone.Battlefield) return false;
        if (e.Origin == "resolution") return e.AffectedIds?.Contains(obj.Id) == true; // 611.2c: locked set; no source, no team match
        if (!state.Objects.TryGetValue(e.SourceObjectId, out var src) || src.Zone != Zone.Battlefield) return false;
        if (e.Duration == "asLongAs" && !WhileHolds(e, controller, state)) return false;
        return TeamMatches(e.Target, obj, controller, types, src);
    }

    /// <summary>Layer-appropriate applicability: L2 sees the printed
    /// controller, L4 the printed types (+derived controller), L5+ the fully
    /// derived values — the sequential layered derivation, read as one call.</summary>
    public static bool EntryAppliesTo(ContinuousEffectEntry e, GameObject obj, GameState state, CardDatabase cards)
    {
        int layer = LayerOf(e.Node);
        int controller = layer == 2 ? obj.ControllerIndex : DerivedController(obj, state, cards);
        var types = layer <= 4 ? PrintedTypes(obj, state, cards) : DerivedTypes(obj, state, cards).types;
        return EntryAppliesTo(e, obj, controller, types, state, cards);
    }

    private static List<ContinuousEffectEntry> LayerEntriesFor(GameObject obj, int layer, int controller, List<string> types, GameState state, CardDatabase cards)
    {
        var ops = new List<ContinuousEffectEntry>();
        foreach (var e in state.ContinuousEffects)
        {
            // Layer 7 groups 7a/7b/7c (71/72/73) so define/set/modify order together.
            if (layer == 7 ? LayerOf(e.Node) is not (71 or 72 or 73) : LayerOf(e.Node) != layer) continue;
            if (!EntryAppliesTo(e, obj, controller, types, state, cards)) continue;
            ops.Add(e);
        }
        if (ops.Count < 2 || (layer != 2 && layer != 4)) return ops.OrderBy(e => e.Timestamp).ToList();
        // 613.8 inputs (§12 finding 5): reads come from the selector's fields, not from a per-word guess.
        var keys = ops.Select((e, i) =>
        {
            return OpKeyFor(e, i, layer);
        }).ToList();
        var order = DependencyOrder(keys);
        return order.Select(i => ops[i]).ToList();
    }

    /// <summary>613.8 inputs of one entry. A resolution-created entry's set is locked (611.2c), so it reads neither controller
    /// nor types (nothing can change which objects it applies to); it still writes what its layer writes (0.3.2, walkthrough §7).</summary>
    public static LayerOpKey OpKeyFor(ContinuousEffectEntry e, int index, int layer)
    {
        var (readsController, readsTypes) = e.Origin == "resolution" ? (false, false)
            : Selectors.Reads(Selectors.Shorthand("staticAffected", e.Target));
        return new LayerOpKey(index, e.Timestamp, readsController, readsTypes,
            WritesController: layer == 2,
            WritesTypes: layer == 4 && TouchesCreatureType(e));
    }

    private static bool TouchesCreatureType(ContinuousEffectEntry e)
        => (e.AddTypes?.Contains("Creature") == true) || (e.RemoveTypes?.Contains("Creature") == true);

    /// <summary>Derived controller after layer 2 (control-changing). "you" is
    /// the source's controller; "opponent" is the next alive player in seating
    /// order after the source's controller (the opponent in 2-player games).</summary>
    public static int DerivedController(GameObject obj, GameState state, CardDatabase cards)
    {
        int c = obj.ControllerIndex;
        var types = PrintedTypes(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 2, c, types, state, cards))
        {
            if (e.Node != "setController") continue;
            if (e.ControllerPlayer is int cp) { c = cp; continue; } // 0.3.2: resolution control effect names its player
            if (e.Player == null) continue;
            if (!state.Objects.TryGetValue(e.SourceObjectId, out var src)) continue;
            c = e.Player == "you" ? src.ControllerIndex : state.NextAliveAfter(src.ControllerIndex);
        }
        return c;
    }

    /// <summary>Derived types/subtypes after layer 4 (type-changing).</summary>
    public static (List<string> types, List<string> subtypes) DerivedTypes(GameObject obj, GameState state, CardDatabase cards)
    {
        var types = PrintedTypes(obj, state, cards);
        var subs = PrintedSubtypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 4, controller, PrintedTypes(obj, state, cards), state, cards))
        {
            if (e.Node != "changeTypes") continue;
            if (!EntryAppliesTo(e, obj, controller, types, state, cards)) continue;
            foreach (var t in e.RemoveTypes ?? Enumerable.Empty<string>()) types.Remove(t);
            foreach (var t in e.AddTypes ?? Enumerable.Empty<string>()) if (!types.Contains(t)) types.Add(t);
            foreach (var s in e.RemoveSubtypes ?? Enumerable.Empty<string>()) subs.Remove(s);
            foreach (var s in e.AddSubtypes ?? Enumerable.Empty<string>()) if (!subs.Contains(s)) subs.Add(s);
        }
        return (types, subs);
    }

    /// <summary>Whether the object is a creature after layer 4 (uses derived types).</summary>
    public static bool IsCreatureDerived(GameObject obj, GameState state, CardDatabase cards)
        => DerivedTypes(obj, state, cards).types.Contains("Creature");

    /// <summary>Derived colors after layer 5 (color-changing): the op sets the
    /// object's colors to exactly its list (last timestamp wins).</summary>
    public static List<string> EffectiveColors(GameObject obj, GameState state, CardDatabase cards)
    {
        var colors = PrintedColors(obj, state, cards);
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 5, controller, types, state, cards))
        {
            if (e.Node != "changeColors" || e.Colors == null) continue;
            colors = new List<string>(e.Colors);
        }
        return colors;
    }

    private static string AbilityGroup(ContinuousEffectEntry e) => $"{e.SourceObjectId}#{e.Timestamp}";

    /// <summary>Effective keywords after layer 6 (ability-adding/removing):
    /// printed box, timestamp-ordered grants add, single removals remove one,
    /// removeAllAbilities clears the accumulated set — except grants from the
    /// same application (same source + timestamp), which materialize before
    /// and are spared by that application's own removals (the Blood Moon /
    /// Imprisoned / Song intra-application tiebreak, stated globally: no real
    /// card needs grant-then-retract, so no per-effect flag). Later-timestamp
    /// strippers clear earlier grants; later grants re-add after strippers.</summary>
    public static HashSet<string> EffectiveKeywords(GameObject obj, GameState state, CardDatabase cards)
    {
        var acc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (TryEffectiveDef(obj, state, cards, out var def0) && def0?.Keywords != null)
            foreach (var k in def0.Keywords) acc[k] = "printed";
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        var ops = LayerEntriesFor(obj, 6, controller, types, state, cards);
        // Same-application ties: grants before that application's own removals.
        var grantsFirst = ops.OrderBy(e => e.Timestamp)
            .ThenBy(e => e.Node is "grantKeyword" ? 0 : 1).ToList();
        foreach (var e in grantsFirst)
        {
            string g = AbilityGroup(e);
            if (e.Node == "grantKeyword" && e.Keyword != null) acc[e.Keyword] = g;
            else if (e.Node == "removeKeyword" && e.Keyword != null)
            {
                if (acc.TryGetValue(e.Keyword, out var eg) && eg != g) acc.Remove(e.Keyword);
            }
            else if (e.Node == "removeAllAbilities")
            {
                foreach (var k in acc.Keys.ToList())
                    if (acc[k] != g) acc.Remove(k);
            }
        }
        return new HashSet<string>(acc.Keys, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Does this object have a keyword? Reads the layer-6 effective set.</summary>
    public static bool HasKeyword(GameObject obj, string keyword, GameState state, CardDatabase cards)
        => EffectiveKeywords(obj, state, cards).Contains(keyword);

    /// <summary>Printed keyword check (hand/stack contexts where layers never apply).</summary>
    public static bool PrintedHasKeyword(CardDefinition def, string keyword)
        => def.Keywords != null && def.Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase);

    private static bool AbilityWiped(GameObject obj, GameState state, CardDatabase cards)
    {
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 6, controller, types, state, cards))
            if (e.Node == "removeAllAbilities") return true;
        return false;
    }

    /// <summary>Effective trigger list after layer 6: printed triggers unless a
    /// removeAllAbilities applies (no trigger-granting node exists in v0.2).</summary>
    public static List<TriggerDef> EffectiveTriggers(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!TryEffectiveDef(obj, state, cards, out var def) || def?.Triggers == null)
            return new List<TriggerDef>();
        return AbilityWiped(obj, state, cards) ? new List<TriggerDef>() : new List<TriggerDef>(def.Triggers);
    }

    /// <summary>613.1f: whether a layer-6 removeAllAbilities applies, so the object has none of its printed activated abilities
    /// (0.3.2; B1 read the printed list without this check).</summary>
    public static bool AbilitiesRemoved(GameObject obj, GameState state, CardDatabase cards) => AbilityWiped(obj, state, cards);

    /// <summary>Effective mana ability after layer 6 (null when wiped).</summary>
    public static ManaColor? EffectiveProduces(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!TryEffectiveDef(obj, state, cards, out var def) || def?.Produces == null) return null;
        return AbilityWiped(obj, state, cards) ? null : def.Produces;
    }

    /// <summary>Effective ward cost after layer 6 (null when wiped).</summary>
    public static ManaCost? EffectiveWard(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!TryEffectiveDef(obj, state, cards, out var def) || def?.WardCost == null) return null;
        return AbilityWiped(obj, state, cards) ? null : def.WardCost;
    }

    /// <summary>Effective P/T after layers 7a/7b/7c + 7d counters: definePT
    /// constants apply oldest-first (each overwrites), then setPT (each
    /// overwrites), then +1/+1-counter and modifyPT deltas add (the "pump" spelling
    /// in pre-0.2.9 log entries folds the same way — log compat, not a capability).
    /// CR 613.2: layer order beats timestamp — a 7c modify always applies after
    /// a 7b set, so Humility-then-Rancor and Rancor-then-Humility are both 3/1;
    /// only the layer-6 grant (trample) differs by timestamp.</summary>
    public static (int power, int toughness) LayeredPT(GameObject obj, GameState state, CardDatabase cards)
    {
        int p = 0, t = 0;
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null)
        { p = def.Power ?? 0; t = def.Toughness ?? 0; }
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        var ops = LayerEntriesFor(obj, 7, controller, types, state, cards);
        foreach (var e in ops.Where(e => e.Node == "definePT")) { p = e.Power; t = e.Toughness; }
        foreach (var e in ops.Where(e => e.Node == "setPT")) { p = e.Power; t = e.Toughness; }
        foreach (var e in ops.Where(e => e.Node is "pump" or "modifyPT")) { p += e.Power; t += e.Toughness; } // "pump": pre-0.2.9 log compat
        p += obj.PlusOneCounters; t += obj.PlusOneCounters; // 7d: counters
        return (p, t);
    }

    /// <summary>asLongAs while clause (same shapes as intervening-if): controls
    /// a named permanent, or controls the designated commander.</summary>
    public static bool WhileHolds(ContinuousEffectEntry e, int controller, GameState state)
        => WhileHolds(e.WhileControlsDef, e.WhileRequiresCommander, controller, state);

    /// <summary>Full effective power including continuous effects (engine-side; needs state).</summary>
    public static int FullPower(GameObject obj, GameState state, CardDatabase cards)
        => LayeredPT(obj, state, cards).power;

    /// <summary>Full effective toughness including continuous effects (engine-side; needs state).</summary>
    public static int FullToughness(GameObject obj, GameState state, CardDatabase cards)
        => LayeredPT(obj, state, cards).toughness;

    /// <summary>Build last-known information for an object (engine-side, at event time).</summary>
    public static LastKnownInfo LastKnownOf(GameObject obj, GameState state, CardDatabase cards)
    {
        bool leg = false;
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null) leg = def.IsLegendary;
        return new LastKnownInfo(obj.DefinitionId, obj.OwnerIndex, obj.ControllerIndex,
            obj.Tapped, obj.Damage, FullPower(obj, state, cards), FullToughness(obj, state, cards),
            obj.PlusOneCounters, leg);
    }

    /// <summary>asLongAs while clause for replacement entries (same shapes as
    /// statics: controls a named permanent, or controls the commander).</summary>
    public static bool ReplacementHolds(ReplacementEntry e, int controller, GameState state)
        => WhileHolds(e.WhileControlsDef, e.WhileRequiresCommander, controller, state);

    private static bool WhileHolds(string? controlsDef, bool requiresCommander, int controller, GameState state)
    {
        if (requiresCommander)
        {
            string? cmd = state.Players[controller].CommanderDefId;
            if (string.IsNullOrEmpty(cmd)) return false;
            foreach (var id in state.Battlefield)
            {
                if (!state.Objects.TryGetValue(id, out var o)) continue;
                if (o.ControllerIndex != controller) continue;
                if (o.DefinitionId.Equals(cmd, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
        if (controlsDef != null)
        {
            foreach (var id in state.Battlefield)
            {
                if (!state.Objects.TryGetValue(id, out var o)) continue;
                if (o.ControllerIndex != controller) continue;
                if (o.DefinitionId.Equals(controlsDef, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
        return true;
    }
}

/// <summary>One application of a replacement entry to a proposed event.</summary>
public sealed record ReplacementApplication(int Id, string Kind, int? NewRemaining, bool Exhausted, string Note);

/// <summary>Instead production (CR 614): the original event is skipped and
/// these substituted events are emitted post-pass through the normal pausable
/// paths. ExcludedIds = entries already applied up-chain (614.5: one
/// opportunity per event-or-its-modifications, kind-independent — a single
/// entry-id set scoping the whole chain, forked to siblings, never partitioned
/// by kind); Depth guards the chain (fail-hard cap in the engine runner).
/// TokenDefId rides the draw/damage→token edge only (the sink arm resolves it
/// via CreateTokens under the entry controller, never through AppendReplaced —
/// TokenCreatedEvent is not a routed kind, so the token edge terminates by
/// construction).</summary>
public sealed record ReplacementEmission(string Kind, int PlayerIndex, int Amount,
    ImmutableArray<int> ExcludedIds, int Depth, string? TokenDefId = null);

/// <summary>Routing result: the (possibly rewritten) event to commit, or null
/// when a skip/instead dropped it, plus one record per entry that applied
/// and at most one instead-emission (the pass stops at the first null).</summary>
public sealed record ReplacementOutcome(GameEvent? Event, List<ReplacementApplication> Applied,
    ReplacementEmission? Emission);

/// <summary>Replacement hook (CR 614-616): routes proposed zone-change, draw,
/// damage, and life events through active permanent-based replacements.
/// Single pass in timestamp-then-id order; each entry applies at most once
/// per event (inherent — the pass never revisits). Multi-replacement order
/// is deterministic (NOT the 616.1 interactive choice, which is deferred to
/// a later slice and simply logged here via one fact per application).
/// Pure: reads state + cards, never mutates; the engine logs
/// ReplacementAppliedEvent facts (shield consumption) and commits or drops
/// the returned event.</summary>
public static class ReplacementEngine
{
    /// <summary>Route one proposed (Seq-stamped, pre-commit) event through all
    /// active replacements. Returns the event to commit (possibly rewritten),
    /// or null when skip dropped it.</summary>
    public static ReplacementOutcome Apply(GameEvent ev, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        GameEvent? cur = ev;
        foreach (var e in Active(state))
        {
            if (cur == null) break; // a skip/instead already dropped the event
            if (excluded?.Contains(e.Id) == true) continue; // 614.5 chain exclusion
            if (!GateHolds(e, state)) continue;
            if (!ControllerOf(e, state, out int controller)) continue;
            TryApplyOne(e, controller, ref cur, state, cards, applied, excluded, depth, ref emission);
        }
        return new ReplacementOutcome(cur, applied, emission);
    }

    /// <summary>616.1 candidates: the entries that would be CONSIDERED for the
    /// proposed event (same gate/controller/match/node conditions as one pass
    /// of Apply, including shield-remaining and proposed-amount guards for
    /// damage). Pure read of pre-commit state; commits nothing. The engine
    /// emits a ReplacementOrderRequest when this yields ≥2 (0/1 keep the
    /// synchronous fast path through Apply).</summary>
    public static List<ReplacementEntry> CandidatesFor(GameEvent proposed, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded = null)
    {
        var list = new List<ReplacementEntry>();
        foreach (var e in Active(state))
        {
            if (excluded?.Contains(e.Id) == true) continue; // 614.5: no second opportunity down-chain
            if (!GateHolds(e, state)) continue;
            if (!ControllerOf(e, state, out int controller)) continue;
            switch (proposed)
            {
                case ObjectMovedZoneEvent mv when MatchesZone(e, mv, controller, state, cards)
                    && (e.InsteadNode == "skip"
                        || (e.InsteadNode == "moveZone" && e.InsteadDestination != null
                            && ZoneForMove(e.InsteadDestination, out _, out _))):
                    list.Add(e);
                    break;
                case CardDrawnEvent dw when e.ReplacesEvent == "draw"
                    && ScopePlayer(e.Scope, controller, dw.PlayerIndex)
                    && (e.InsteadNode == "skip"
                        || (e.InsteadNode == "draw" && e.InsteadAmount >= 1)
                        || (e.InsteadNode == "createToken" && e.InsteadAmount >= 1 && e.InsteadTokenId != null)):
                    list.Add(e);
                    break;
                case DamageDealtEvent dd when e.ReplacesEvent == "damage"
                    && MatchesDamageTarget(e, dd, controller, state, cards)
                    && ScopeDamage(e.Scope, e.DamageScope, e.SourceObjectId, dd, controller, state)
                    && dd.Amount > 0
                    && (e.InsteadNode == "preventDamage" ? e.ShieldRemaining > 0
                        : e.InsteadNode == "draw" ? e.InsteadAmount >= 1
                        : e.InsteadNode == "gainLife" ? e.InsteadAmount >= 1 && !e.InsteadDoubles
                        : e.InsteadNode == "createToken" ? e.InsteadAmount >= 1 && e.InsteadTokenId != null
                        : e.InsteadNode == "skip"):
                    list.Add(e);
                    break;
                case LifeChangedEvent lf when MatchesLife(e, lf, controller, state)
                    && (e.InsteadNode == "skip"
                        || (e.InsteadNode == "gainLife" && (e.InsteadAmount >= 1 || e.InsteadDoubles))):
                    list.Add(e);
                    break;
            }
        }
        return list;
    }

    /// <summary>616.1 resume: the same single pass as Apply, but in the
    /// player's chosen order. Runs at resume time against live state; the
    /// skip/moveZone/preventDamage arms are byte-identical (TryApplyOne).</summary>
    public static ReplacementOutcome ApplyOrdered(GameEvent ev, IList<int> order, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded = null, int depth = 0)
    {
        var byId = new Dictionary<int, ReplacementEntry>();
        foreach (var e in Active(state)) byId[e.Id] = e;
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        GameEvent? cur = ev;
        foreach (int id in order)
        {
            if (cur == null) break;
            if (excluded?.Contains(id) == true) continue; // defensive: validated pre-pass; exclusion wins
            if (!byId.TryGetValue(id, out var e)) continue; // stale id: validated earlier; defensive skip
            if (!GateHolds(e, state)) continue;
            if (!ControllerOf(e, state, out int controller)) continue;
            TryApplyOne(e, controller, ref cur, state, cards, applied, excluded, depth, ref emission);
        }
        return new ReplacementOutcome(cur, applied, emission);
    }

    /// <summary>One entry's application arm (shared by Apply and ApplyOrdered).</summary>
    private static void TryApplyOne(ReplacementEntry e, int controller, ref GameEvent? cur,
        GameState state, CardDatabase cards, List<ReplacementApplication> applied,
        ImmutableArray<int>? excluded, int depth, ref ReplacementEmission? emission)
    {
        switch (cur)
        {
            case ObjectMovedZoneEvent mv when MatchesZone(e, mv, controller, state, cards):
                    if (e.InsteadNode == "skip")
                    {
                        applied.Add(new ReplacementApplication(e.Id, "skip", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) skipped {Describe(mv)}"));
                        cur = null;
                    }
                    else if (e.InsteadNode == "moveZone" && e.InsteadDestination != null
                        && ZoneForMove(e.InsteadDestination, out Zone dest, out bool toTop))
                    {
                        // 614.12: a permanent redirected onto the battlefield enters tapped if its definition says so.
                        var nn = mv.NewObject with { Zone = dest,
                            Tapped = mv.NewObject.Tapped || (dest == Zone.Battlefield && cards.Get(mv.NewObject.DefinitionId).EntersTapped) };
                        cur = mv with { NewObject = nn, InsertLibraryTop = dest == Zone.Library && toTop };
                        applied.Add(new ReplacementApplication(e.Id, "moveZone", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) moved to {e.InsteadDestination} instead"));
                    }
                    break;
                case CardDrawnEvent dw when e.ReplacesEvent == "draw" && ScopePlayer(e.Scope, controller, dw.PlayerIndex):
                    // Skip, same-kind draw substitution, and the cross-kind
                    // draw→token sink (0.2.16, Hullbreacher shape): fixed token
                    // count under the entry controller. Any other node simply
                    // does not apply here (never a silent skip).
                    if (e.InsteadNode == "skip")
                    {
                        applied.Add(new ReplacementApplication(e.Id, "skip", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) skipped a draw"));
                        cur = null;
                    }
                    else if (e.InsteadNode == "draw" && e.InsteadAmount >= 1)
                    {
                        applied.Add(new ReplacementApplication(e.Id, "draw", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) drew {e.InsteadAmount} instead"));
                        cur = null;
                        emission ??= new ReplacementEmission("draw", dw.PlayerIndex, e.InsteadAmount,
                            ChainExcluded(excluded, applied), depth + 1);
                    }
                    else if (e.InsteadNode == "createToken" && e.InsteadAmount >= 1 && e.InsteadTokenId != null)
                    {
                        applied.Add(new ReplacementApplication(e.Id, "createToken", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) created {e.InsteadAmount} token(s) instead of a draw"));
                        cur = null;
                        emission ??= new ReplacementEmission("createToken", controller, e.InsteadAmount,
                            ChainExcluded(excluded, applied), depth + 1, e.InsteadTokenId);
                    }
                    break;
                case DamageDealtEvent dd when e.ReplacesEvent == "damage"
                    && MatchesDamageTarget(e, dd, controller, state, cards)
                    && ScopeDamage(e.Scope, e.DamageScope, e.SourceObjectId, dd, controller, state):
                {
                    // Emitting edges (0.2.16) read the ALREADY-REDUCED amount in
                    // cur at their turn in the pass (CR 616.1f sequential
                    // application): fixed substituted count, beneficiary is the
                    // entry controller, gated on a positive remainder — a
                    // fully-prevented remainder is a no-op (no application, no
                    // emission), so [prevent, emit] and [emit, prevent] are
                    // genuinely different outcomes, not shared-outcome
                    // attribution like 0.2.15.
                    if (e.InsteadNode == "draw" && e.InsteadAmount >= 1)
                    {
                        if (dd.Amount <= 0) break; // remainder already gone: no-op
                        applied.Add(new ReplacementApplication(e.Id, "draw", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) drew {e.InsteadAmount} instead of damage"));
                        cur = null;
                        emission ??= new ReplacementEmission("draw", controller, e.InsteadAmount,
                            ChainExcluded(excluded, applied), depth + 1);
                        break;
                    }
                    if (e.InsteadNode == "gainLife" && e.InsteadAmount >= 1 && !e.InsteadDoubles)
                    {
                        if (dd.Amount <= 0) break; // remainder already gone: no-op
                        applied.Add(new ReplacementApplication(e.Id, "gainLife", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) gained {e.InsteadAmount} instead of damage"));
                        cur = null;
                        emission ??= new ReplacementEmission("gainLife", controller, e.InsteadAmount,
                            ChainExcluded(excluded, applied), depth + 1);
                        break;
                    }
                    if (e.InsteadNode == "createToken" && e.InsteadAmount >= 1 && e.InsteadTokenId != null)
                    {
                        if (dd.Amount <= 0) break; // remainder already gone: no-op
                        applied.Add(new ReplacementApplication(e.Id, "createToken", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) created {e.InsteadAmount} token(s) instead of damage"));
                        cur = null;
                        emission ??= new ReplacementEmission("createToken", controller, e.InsteadAmount,
                            ChainExcluded(excluded, applied), depth + 1, e.InsteadTokenId);
                        break;
                    }
                    if (e.InsteadNode != "preventDamage") break; // cross-kind only above; anything else does not apply
                    if (e.ShieldRemaining <= 0) break; // exhausted shields retire on exhaustion; never apply empty
                    int prevented = Math.Min(dd.Amount, e.ShieldRemaining);
                    if (prevented <= 0) break; // event already fully prevented: no-op, shield untouched, no application
                    int left = dd.Amount - prevented;
                    int remain = e.ShieldRemaining - prevented;
                    int gained = dd.LifeGained > 0 ? left : 0; // lifelink tracks damage actually dealt
                    cur = dd with { Amount = left, LifeGained = gained };
                    bool exhausted = remain <= 0;
                    applied.Add(new ReplacementApplication(e.Id, "preventDamage", remain, exhausted,
                        $"replacement #{e.Id} ({e.SourceDefId}) prevented {prevented} damage ({remain} shield left)"));
                    break;
                }
                case LifeChangedEvent lf when MatchesLife(e, lf, controller, state):
                    // Only skip/substitute exist today; a future instead node
                    // (deferred in the loader) must NOT silently behave as skip.
                    // A non-skip entry simply does not apply here.
                    if (e.InsteadNode == "skip")
                    {
                        applied.Add(new ReplacementApplication(e.Id, "skip", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) skipped life change"));
                        cur = null;
                    }
                    else if (e.InsteadNode == "gainLife" && (e.InsteadAmount >= 1 || e.InsteadDoubles))
                    {
                        // Doubling (0.2.14) substitutes twice the replaced
                        // gain; MatchesLife already pinned a genuine gain, so
                        // the doubled count is >= 2 (never a zero emission).
                        int gain = lf.NewLife - state.Players[lf.PlayerIndex].Life;
                        int sub = e.InsteadDoubles ? 2 * gain : e.InsteadAmount;
                        applied.Add(new ReplacementApplication(e.Id, "gainLife", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) gained {sub} instead{(e.InsteadDoubles ? " (doubled)" : "")}"));
                        cur = null;
                        emission ??= new ReplacementEmission("gainLife", lf.PlayerIndex, sub,
                            ChainExcluded(excluded, applied), depth + 1);
                    }
                    break;
            }
    }

    /// <summary>614.5 chain exclusion: entries already applied up-chain
    /// (incoming set plus every id applied in this pass, self included)
    /// get no second opportunity on the substituted events.</summary>
    private static ImmutableArray<int> ChainExcluded(ImmutableArray<int>? excluded, List<ReplacementApplication> applied)
    {
        var set = new HashSet<int>();
        if (excluded.HasValue) foreach (var id in excluded.Value) set.Add(id);
        foreach (var a in applied) set.Add(a.Id);
        return set.ToImmutableArray();
    }

    private static List<ReplacementEntry> Active(GameState state)
        => state.ReplacementEffects.OrderBy(e => e.Timestamp).ThenBy(e => e.Id).ToList();

    /// <summary>Spell-anchored entries (0.2.12) carry an explicit controller
    /// snapshot: the granting spell leaves the stack during its own tail
    /// (or ceases entirely, for copies), so there is no battlefield source to
    /// read. This is the single choke point every scope check (MatchesZone
    /// scope, ScopePlayer, MatchesDamageTarget/ScopeDamage, MatchesLife
    /// scope, GateHolds/WhileHolds) already takes its controller from — the
    /// snapshot feeds all of them uniformly by construction.</summary>
    private static bool ControllerOf(ReplacementEntry e, GameState state, out int controller)
    {
        controller = -1;
        if (e.ControllerIndex >= 0)
        {
            if (e.ControllerIndex >= state.Players.Length) return false;
            controller = e.ControllerIndex;
            return true;
        }
        if (!state.Objects.TryGetValue(e.SourceObjectId, out var src)) return false;
        if (src.Zone != Zone.Battlefield) return false; // 614 analog of 611.2a: source must be on the battlefield
        controller = src.ControllerIndex;
        return true;
    }

    private static bool GateHolds(ReplacementEntry e, GameState state)
    {
        if (e.Duration == "asLongAs")
        {
            if (!ControllerOf(e, state, out int controller)) return false;
            return EffectHooks.ReplacementHolds(e, controller, state);
        }
        return true; // indefinite | whileSourceRemains | untilEndOfTurn read true until retired/expired
    }

    private static bool ScopePlayer(string scope, int controller, int player)
        => scope == "each" || player == controller; // self ≡ you (controller) for player events

    private static bool MatchesZone(ReplacementEntry e, ObjectMovedZoneEvent mv, int controller, GameState state, CardDatabase cards)
    {
        if (e.ReplacesEvent != "dies" && e.ReplacesEvent != "zoneChange") return false;
        if (!state.Objects.TryGetValue(mv.OldObjectId, out var obj)) return false;
        if (e.ReplacesEvent == "dies")
        {
            if (mv.FromZone != Zone.Battlefield || mv.NewObject.Zone != Zone.Graveyard) return false;
            if (!EffectHooks.IsCreatureDerived(state.Objects[mv.OldObjectId], state, cards)) return false;
        }
        if (e.FromZone != null && ZoneFor(e.FromZone) != mv.FromZone) return false;
        if (e.ToZone != null && ZoneFor(e.ToZone) != mv.NewObject.Zone) return false;
        return e.Scope switch
        {
            "each" => true,
            "you" => obj.ControllerIndex == controller,
            "self" => mv.OldObjectId == e.SourceObjectId,
            _ => false,
        };
    }

    private static bool ScopeDamage(string scope, string damageScope, int sourceObjectId, DamageDealtEvent dd, int controller, GameState state)
    {
        // Combat-only qualifier (0.2.15, Tangle shape): a combat-scoped
        // shield never covers non-combat damage. "all" (and legacy field-less
        // entries, which fold to "all") covers everything. Both CandidatesFor
        // and the shared TryApplyOne arm call this, so listing and ordered
        // application agree — including under 616.1 ApplyOrdered.
        if (damageScope == "combat" && !dd.IsCombat) return false;
        return scope switch
        {
            "each" => true,
            // you = damage to the controller (as a player) or to their creatures.
            "you" => (dd.RecipientPlayerIndex == controller)
                || (dd.RecipientObjectId.HasValue && state.Objects.TryGetValue(dd.RecipientObjectId.Value, out var o) && o.ControllerIndex == controller),
            // self = damage to the source object itself (Fog Bank shape).
            "self" => dd.RecipientObjectId == sourceObjectId,
            _ => false,
        };
    }

    private static bool MatchesDamageTarget(ReplacementEntry e, DamageDealtEvent dd, int controller, GameState state, CardDatabase cards)
    {
        if (e.InsteadTarget == null) return true;
        bool playerHit = dd.RecipientPlayerIndex.HasValue;
        int recipPlayer = dd.RecipientPlayerIndex ?? -1; // read only where playerHit holds
        int recipObj = dd.RecipientObjectId ?? -1;
        return e.InsteadTarget switch
        {
            "you" => playerHit && dd.RecipientPlayerIndex == controller,
            "self" => !playerHit && dd.RecipientObjectId == e.SourceObjectId,
            "eachCreature" => !playerHit && state.Objects.TryGetValue(recipObj, out var o)
                && EffectHooks.IsCreatureDerived(o, state, cards),
            "eachOpponent" => (playerHit && IsOpponent(recipPlayer, controller, state))
                || (!playerHit && state.Objects.TryGetValue(recipObj, out var oo) && IsOpponent(oo.ControllerIndex, controller, state)),
            "eachPlayer" => playerHit,
            _ => false,
        };
    }

    private static bool IsOpponent(int player, int controller, GameState state)
        => player != controller && player >= 0 && player < state.Players.Length && state.Players[player].IsAlive;

    private static bool MatchesLife(ReplacementEntry e, LifeChangedEvent lf, int controller, GameState state)
    {
        if (e.ReplacesEvent != "lifeGain" && e.ReplacesEvent != "lifeLoss") return false;
        if (lf.PlayerIndex < 0 || lf.PlayerIndex >= state.Players.Length) return false;
        int now = state.Players[lf.PlayerIndex].Life;
        bool gain = lf.NewLife > now, loss = lf.NewLife < now;
        if (e.ReplacesEvent == "lifeGain" && !gain) return false;
        if (e.ReplacesEvent == "lifeLoss" && !loss) return false;
        return ScopePlayer(e.Scope, controller, lf.PlayerIndex);
    }

    private static string Describe(ObjectMovedZoneEvent mv)
        => mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard ? "a death"
            : $"a zone change ({mv.FromZone}->{mv.NewObject.Zone})";

    private static Zone ZoneFor(string name) => name switch
    {
        "battlefield" => Zone.Battlefield,
        "graveyard" => Zone.Graveyard,
        "exile" => Zone.Exile,
        "hand" => Zone.Hand,
        "library" => Zone.Library,
        "stack" => Zone.Stack,
        "command" => Zone.Command,
        _ => Zone.Exile, // loader-validated; unreachable
    };

    private static bool ZoneForMove(string dest, out Zone zone, out bool toTop)
    {
        toTop = false;
        switch (dest)
        {
            case "battlefield": zone = Zone.Battlefield; return true;
            case "graveyard": zone = Zone.Graveyard; return true;
            case "exile": zone = Zone.Exile; return true;
            case "hand": zone = Zone.Hand; return true;
            case "librarytop": zone = Zone.Library; toTop = true; return true;
            case "librarybottom": zone = Zone.Library; return true;
            default: zone = Zone.Exile; return false;
        }
    }
}
