using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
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
/// <summary>I23 site groups (ablation seams).</summary>
[Flags] internal enum StoredCtl { None = 0, Triggers = 1, Combat = 2, Protection = 4, Actions = 8, Conditions = 16, Replacement = 32, Layers = 64, Lki = 128 }

public static partial class EffectHooks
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
        "grantKeyword" or "grantAbility" or "removeKeyword" or "removeAllAbilities" => 6,
        "definePT" => 71,
        "setPT" => 72,
        "pump" or "modifyPT" => 73,
        GroupRules.Node => 0, // D133: a rule about the game (613.11), no layer's
        _ => 73,
    };

    internal static List<string> PrintedTypes(GameObject obj, GameState state, CardDatabase cards)
    {
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null && def.Types != null && def.Types.Count > 0)
            return new List<string>(def.Types);
        return new List<string>(); // 0.3.33: no Kind fallback (Types is never empty after load)
    }

    internal static List<string> PrintedSubtypes(GameObject obj, GameState state, CardDatabase cards)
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
        if (state.CopyEffects.Length > 16 && !TokenGroups.TestAsBefore) return CopiesById.GetValue(System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsArray(state.CopyEffects)!,
            static all => { var d = new Dictionary<int, CopyEntry>(all.Length); foreach (var e in all) d.TryAdd(e.ObjectId, e); return d; }).GetValueOrDefault(obj.Id); // D122
        foreach (var e in state.CopyEffects)
            if (e.ObjectId == obj.Id) return e;
        return null;
    }
    private static readonly ConditionalWeakTable<CopyEntry[], Dictionary<int, CopyEntry>> CopiesById = new();

    /// <summary>Effective printed definition: the copied definition minus
    /// 707.2 exceptions when the object entered as a copy, else the object's
    /// own printed definition. Null state skips the copy lookup (hand/stack
    /// contexts where copies never exist); unknown ids stay unknown.</summary>
    /// <summary>Slice F test-only ablations (default off; only tests may set it, pinned by I1's IL scan).</summary>
    [Flags] internal enum FAblation { None = 0, IgnoreAsAdventure = 1, NoAdventureExile = 2, NoPermission = 4 }
    internal static FAblation TestFAblation { get; set => field = AnewAfter(value); }

    public static bool TryEffectiveDef(GameObject obj, GameState state, CardDatabase cards, out CardDefinition? def)
    {
        def = null;
        if (!cards.TryGet(obj.DefinitionId, out var printed) || printed == null) return false;
        // F (CR 716.3b, 716.4): on the stack as an Adventure, only the alternative characteristics; everywhere else the normal ones.
        if (obj.AsAdventure && obj.Zone == Zone.Stack && printed.AdventureId is string aid && (TestFAblation & FAblation.IgnoreAsAdventure) == 0
            && cards.TryGet(aid, out var adv) && adv != null)
        { def = adv; return true; }
        var e = CopyEntryFor(obj, state);
        if (e == null) { def = printed; return true; }
        if (!cards.TryGet(e.CopiedDefId, out var copied) || copied == null) return false;
        def = CopiedDef(copied, e); // its own method, so a permanent that copies nothing makes no closure (0.3.76)
        return true;
    }

    /// <summary>The copied card with the copy effect's exceptions (707.9).</summary>
    private static CardDefinition CopiedDef(CardDefinition copied, CopyEntry e)
    {
        var noKw = e.ExceptKeywords;
        var noTy = e.ExceptTypes;
        bool plain = e.ExceptSupertypes is { } noSu && noSu.Contains(CopyTokens.Legendary); // D104 (707.9b)
        return copied with
        {
            Keywords = copied.Keywords == null ? null
                : copied.Keywords.Where(k => noKw == null || !noKw.Value.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList(),
            Types = copied.Types == null ? null
                : copied.Types.Where(t => noTy == null || !noTy.Value.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList(),
            Subtypes = copied.Subtypes == null ? null
                : copied.Subtypes.Where(t => noTy == null || !noTy.Value.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList(),
            IsLegendary = copied.IsLegendary && !plain,
        };
    }

    /// <summary>Snapshot the copiable values of a copy target (CR 707.2):
    /// the ULTIMATE printed definition (copy chains resolve here, exceptions
    /// union across the chain) plus this copy's own 707.2 exceptions.</summary>
    internal static CopyIntent CopySnapshot(GameObject target, GameState state, List<string>? exceptKeywords, List<string>? exceptTypes)
    {
        var c = CopyValues(target.DefinitionId, CopyEntryFor(target, state));
        if (exceptKeywords != null) c.ExceptKeywords.AddRange(exceptKeywords);
        if (exceptTypes != null) c.ExceptTypes.AddRange(exceptTypes);
        return c;
    }

    /// <summary>The same from a definition and the copy effect on it, live or last known (D104).</summary>
    internal static CopyIntent CopyValues(string definitionId, CopyEntry? e)
        => new(e?.CopiedDefId ?? definitionId, e?.ExceptKeywords?.ToList() ?? new(), e?.ExceptTypes?.ToList() ?? new(), e?.ExceptSupertypes?.ToList());

    /// <summary>Static-entry match (0.3.0, slice A2): the entry's pre-0.6 word stands for its `staticAffected` selector
    /// (v06 shorthand table), evaluated by `Selectors` over the caller's characteristics view (I21). The entry keeps the word,
    /// so the log shape is unchanged; an unknown word matches nothing.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Selector> _teamSels = new(StringComparer.Ordinal);
    private static bool TeamMatches(string target, GameObject obj, int controller, List<string> types, GameObject src, GameState state, CardDatabase cards)
    {
        // 0.3.42 (§8): a target starting "{" is a grantAffected selector (a layer-6 grant; subtypes read from the layer-4 result).
        var sel = target.StartsWith("{", StringComparison.Ordinal) ? _teamSels.GetOrAdd(target, j => { using var d = System.Text.Json.JsonDocument.Parse(j); return Selectors.Parse(d.RootElement); })
            : Selectors.Shorthand("staticAffected", target);
        if (sel is { SharesWithHost: not null }) sel = EquipmentRules.BindHost(sel, src, state, cards); // D103: read in 7c only
        var subs = sel != null && (!sel.Subtypes.IsDefaultOrEmpty || !sel.AnySubtypes.IsDefaultOrEmpty)
            ? (TestAffectedPrintedSubtypes && cards.TryGet(obj.DefinitionId, out var pd) && pd != null ? (pd.Subtypes ?? new List<string>()) : DerivedTypes(obj, state, cards).subtypes).Select(SubtypeTable.Normalize).ToList()
            : null;
        // I23: a static's "you" is its source's derived controller (a stolen anthem pumps the thief's team); retires the
        // D1 approximation "layers 5-7 read the stored controller".
        var cv = subs == null ? new CharView(controller, types) : new CharView(controller, types, subs);
        // E8a row 3 (613.4c): "each creature token you control that's enchanted or equipped": the token flag and what is attached now
        // (ids, layer-4 types and stored attachments only: layers 5-7 ask, none of them is read here).
        if (sel is { State.IsDefaultOrEmpty: false }) cv = cv with { Tapped = obj.Tapped }; // D97 (110.5): a status, not a characteristic: no layer reads or changes it
        if (sel is { AnyColors.IsDefaultOrEmpty: false }) cv = cv with { Colors = EffectiveColors(obj, state, cards) }; // D103
        if (sel is { Token: not null }) cv = cv with { IsToken = obj.IsToken };
        if (sel is { AttachedBy: not null }) cv = cv with { Attached = AttachedViews(obj, state, cards) };
        return sel != null && Selectors.Matches(Batch7bAmounts.Bind(sel, src), new Candidate(CandidateKind.Permanent, obj.Id, cv),
            new SelectorContext(src.Id, SourceYou(src, state, cards, StoredCtl.Layers), HostOf(src, state)?.Id));
    }

    /// <summary>TEST-ONLY ablation (E8a row 3): "enchanted or equipped" sees nothing attached.</summary>
    internal static bool TestIgnoreAttachedBy { get; set => field = AnewAfter(value); }
    private static List<CharView> AttachedViews(GameObject host, GameState state, CardDatabase cards)
    {
        if (TestIgnoreAttachedBy) return new();
        var r = new List<CharView>();
        foreach (var id in TokenGroups.MayBeOn(host.Id, state))
            if (id != host.Id && state.Objects.TryGetValue(id, out var a) && HostOf(a, state)?.Id == host.Id)
            {
                var (t, s) = DerivedTypes(a, state, cards);
                r.Add(new CharView(DerivedController(a, state, cards), t, s.Select(SubtypeTable.Normalize).ToList()));
            }
        return r;
    }

    /// <summary>0.3.36 (109.5, INT-22): a static's "you": its source's derived controller on the battlefield, its owner in a graveyard
    /// (an object there has no controller; Anger).</summary>
    internal static int SourceYou(GameObject src, GameState state, CardDatabase cards, StoredCtl group)
        => src.Zone == Zone.Battlefield ? Ctl(src, state, cards, group) : src.OwnerIndex;

    /// <summary>0.3.36 (113.6b, §6): the zone a static entry's source functions from (battlefield unless the entry says graveyard).</summary>
    internal static bool InFunctioningZone(ContinuousEffectEntry e, GameObject src)
        => src.Zone == (e.SourceZone == "graveyard" && !TestGraveyardStaticsOff ? Zone.Graveyard : Zone.Battlefield);
    /// <summary>TEST-ONLY ablation (0.3.36 §6): graveyard statics read as battlefield statics (their source "must be on the battlefield").</summary>
    internal static bool TestGraveyardStaticsOff { get; set => field = AnewAfter(value); }

    /// <summary>AE (I20, 701.3d, v06 §12.10): the permanent this object is attached to, or null. The only reader of
    /// `AttachedTo`: a stale id (host left the battlefield) reads as unattached. Ids and zones only (no Derived*, I21).</summary>
    public static GameObject? HostOf(GameObject obj, GameState state)
        => obj.AttachedTo is { Type: TargetType.Permanent } t && state.Objects.TryGetValue(t.Id, out var h) && h.Zone == Zone.Battlefield ? h : null;

    /// <summary>AE (613.7a + 613.7e): an entry's effective timestamp. A static's effect has its source's timestamp, and an
    /// attachment gets a new one each time it becomes attached (kept when it is unattached). Every site that orders continuous
    /// entries reads this (LayerEntriesFor, EffectiveKeywords, the 613.8 pass); the logged entry keeps its creation timestamp.</summary>
    /// <summary>Test seam (AE ablation E6): when true, entries keep their creation timestamp (613.7e off).</summary>
    internal static bool TestNoAttachTimestamp { get; set => field = AnewAfter(value); }

    internal static int EffectiveTimestamp(ContinuousEffectEntry e, GameState state)
        => !TestNoAttachTimestamp && e.Origin != "resolution" && state.Objects.TryGetValue(e.SourceObjectId, out var src) && src.AttachTimestamp > e.Timestamp
            ? src.AttachTimestamp : e.Timestamp;

    /// <summary>Whether this static entry currently applies to this object at
    /// the given layer context (controller/types already derived through
    /// previous layers by the caller). Static abilities of permanents affect
    /// battlefield permanents only; the source must be on the battlefield
    /// (611.2a retirement is logged, this is the read backstop); asLongAs
    /// re-checks its while clause at application (resumes when true).</summary>
    public static bool EntryAppliesTo(ContinuousEffectEntry e, GameObject obj, int controller, List<string> types, GameState state, CardDatabase cards)
    {
        if (obj.Zone != Zone.Battlefield) return false;
        if (e.Origin == "resolution") return e.AffectedIds?.Contains(obj.Id) == true || (TestGroupReadLive && e.Target == "group"); // 611.2c: locked set; no source, no team match
        if (!state.Objects.TryGetValue(e.SourceObjectId, out var src) || !InFunctioningZone(e, src)) return false;
        if (e.Duration == "asLongAs")
        {
            // 0.3.36 (finding, 109.5): the while clause's "you" is the source's controller (it was the affected object's).
            int you = TestWhileReadsAffected ? controller : SourceYou(src, state, cards, StoredCtl.Conditions);
            if (!WhileHolds(e, you, state, o => Ctl(o, state, cards, StoredCtl.Conditions))) return false;
            if (e.WhileCond != null && !StaticConditionHolds(e.WhileCond, src, you, state, cards, inPass: false)) return false;
        }
        return (TestIgnoreSelectorTeam && e.Target.StartsWith("{", StringComparison.Ordinal)) || TeamMatches(e.Target, obj, controller, types, src, state, cards);
    }

    /// <summary>TEST-ONLY ablation (0.3.53, F3): a selector-affected static applies to every permanent; the card checker must catch it.</summary>
    internal static bool TestIgnoreSelectorTeam { get; set => field = AnewAfter(value); }
    /// <summary>TEST-ONLY ablation (0.3.36 finding): the while clause reads the affected object's controller (the pre-0.3.36 bug).</summary>
    internal static bool TestWhileReadsAffected { get; set => field = AnewAfter(value); }
    /// <summary>TEST-ONLY ablation (0.3.36 §5): StaticConditionHolds always answers true (the condition is ignored).</summary>
    internal static bool TestIgnoreStaticCondition { get; set => field = AnewAfter(value); }

    private sealed record StaticCond(string Kind, Selector? Sel, string? Whose, int AtLeast = 1);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, StaticCond> _staticConds = new(StringComparer.Ordinal);

    /// <summary>0.3.36 (v0.25, walkthrough 2026-12-11 §5): the one evaluator of a static's host / turn / controls-with-a-selector
    /// condition, read fresh at each application (611.3a, I10). <paramref name="you"/> is the source's controller (109.5).
    /// host: the source is attached and its host matches, read from the host's printed/copied characteristics (no layer in this
    /// engine changes supertypes; I21). turn: TurnHolds. controls: a permanent <paramref name="you"/> control matches, read through
    /// the characteristics view without colours (the loader allows it on layer 5-7 statics only, so the layer-2/4 pass never asks).</summary>
    internal static bool StaticConditionHolds(string json, GameObject src, int you, GameState state, CardDatabase cards, bool inPass)
    {
        if (TestIgnoreStaticCondition) return true;
        var c = _staticConds.GetOrAdd(json, j =>
        {
            using var d = System.Text.Json.JsonDocument.Parse(j);
            var r = d.RootElement;
            string k = r.GetProperty("condition").GetString()!;
            return new StaticCond(k, r.TryGetProperty("selector", out var s) ? Selectors.Parse(s) : null,
                r.TryGetProperty("whose", out var w) ? w.GetString() : null, r.TryGetProperty("atLeast", out var al) ? al.GetInt32() : 1);
        });
        // Only these two read characteristics (the others are cheaper than a look in the memo); the layer-2/4 pass answers for its own running values.
        var memo = !inPass && c.Kind is "host" or "controls" ? ReadMemoFor(src, state, cards) : null;
        if (memo == null) return ConditionHoldsNow(c, src, you, state, cards, inPass);
        if (memo.Condition(src.Id, you, c) is bool known) return known;
        bool holds = ConditionHoldsNow(c, src, you, state, cards, inPass);
        memo.KeepCondition(src.Id, you, c, holds);
        return holds;
    }

    private static bool ConditionHoldsNow(StaticCond c, GameObject src, int you, GameState state, CardDatabase cards, bool inPass)
    {
        var ctx = new SelectorContext(src.Id, you, HostOf(src, state)?.Id);
        switch (c.Kind)
        {
            case "turn": return TurnHolds(c.Whose!, you, state);
            case ClassLevels.Condition: return ClassLevels.TestAllLevels || ClassLevels.LevelOf(src) >= c.AtLeast; // D109 (717.2); reads no characteristics
            case WholeStatics.EnteredThisTurn: return src.EnteredTurnNumber == state.TurnNumber; // D108: this object (400.7), whoever controls it
            case "enduringStory": if (TestStoryGateOpen) return true; return you >= 0 && you < state.Players.Length && state.Players[you].HasEnduringStory; // E8a row 2 (702.195b); reads no characteristics
            case "host":
                {
                    var h = HostOf(src, state);
                    if (h == null) return false;
                    bool leg = false, basic = false;
                    if (TryEffectiveDef(h, state, cards, out var hd) && hd != null) { leg = hd.IsLegendary; basic = hd.IsBasicLand; }
                    var supers = leg && basic ? new[] { "Basic", "Legendary" } : leg ? new[] { "Legendary" } : basic ? new[] { "Basic" } : Array.Empty<string>();
                    // I23: the host's derived controller, read only when the selector names one (a layer-2/4 pass never reads it).
                    int hc = c.Sel!.Controller == null ? -1
                        : inPass ? throw new InvalidOperationException("a host condition naming a controller inside the layer-2/4 pass (613.8)")
                        : Ctl(h, state, cards, StoredCtl.Conditions);
                    var view = new CharView(hc, PrintedTypes(h, state, cards), PrintedSubtypes(h, state, cards).Select(SubtypeTable.Normalize).ToList(),
                        supers, h.IsToken, IsCommander: IsCommander(h));
                    return Selectors.Matches(c.Sel!, new Candidate(CandidateKind.Permanent, h.Id, view), ctx);
                }
            case "controls":
                if (inPass) throw new InvalidOperationException("'controls' with a selector inside the layer-2/4 pass (the loader rejects it there, 613.8)");
                int have = 0; // E9a row 3: "as long as you control three or more artifacts"
                foreach (var id in state.Battlefield)
                {
                    if (!state.Objects.TryGetValue(id, out var o) || Ctl(o, state, cards, StoredCtl.Conditions) != you) continue;
                    if (Selectors.Matches(c.Sel!, Amounts.PermanentCandidate(o, state, cards, colors: false), ctx) && ++have >= c.AtLeast) return true;
                }
                return false;
            default: throw new InvalidOperationException($"static condition '{c.Kind}' has no evaluator");
        }
    }

    /// <summary>Layer-appropriate applicability, read as one call. Layers 2 and 4 (D1 Part B): membership in the entries the
    /// layer pass actually applied to this object (`AppliedLayerEntries`), so 302.6's control-duration check and the derivation
    /// agree. L5+ see the fully derived values.</summary>
    public static bool EntryAppliesTo(ContinuousEffectEntry e, GameObject obj, GameState state, CardDatabase cards)
    {
        int layer = e.Layer;
        if (layer is 2 or 4) return AppliedLayerEntries(obj, layer, state, cards).Any(a => a.Id == e.Id);
        return EntryAppliesTo(e, obj, DerivedController(obj, state, cards), DerivedTypes(obj, state, cards).types, state, cards);
    }

    /// <summary>Entries of layer 5, 6 or 7 for one object, in timestamp order (613.7). Layers 2 and 4 are ordered only by
    /// `LayerPass` (613.8, I11); asking for them here is an engine bug. <paramref name="controller"/> and <paramref name="types"/> are
    /// the object's derived ones, so the answer is one per (state, object, layer) and the memo may keep it: callers only read it.</summary>
    private static ContinuousEffectEntry[] LayerEntriesFor(GameObject obj, int layer, int controller, List<string> types, GameState state, CardDatabase cards)
    {
        if (layer is 2 or 4) throw new ArgumentException("layers 2 and 4 are ordered by LayerPass only (613.8, I11)", nameof(layer));
        var memo = ReadMemoFor(obj, state, cards);
        var kept = memo?.Of(obj, TokenGroups.Of(state));
        if (kept?.Entries(layer) is { } known) return known;
        var ops = LayerEntriesNow(obj, layer, controller, types, state, cards);
        kept?.Keep(layer, ops);
        return ops;
    }

    /// <summary>Layer 7 groups 7a/7b/7c (71/72/73) so define/set/modify order together.</summary>
    private static bool InLayer(ContinuousEffectEntry e, int layer) => layer == 7 ? e.Layer is 71 or 72 or 73 : e.Layer == layer;
    private static ContinuousEffectEntry[] LayerEntriesNow(GameObject obj, int layer, int controller, List<string> types, GameState state, CardDatabase cards)
    {
        List<ContinuousEffectEntry>? ops = null;
        if (EffectFacts.ForMany(state) is { } many) // D122: another permanent's effect on itself is never this one's
        {
            foreach (var e in many.Reaching(obj.Id)) if (InLayer(e, layer) && EntryAppliesTo(e, obj, controller, types, state, cards)) (ops ??= new()).Add(e);
        }
        else foreach (var e in state.ContinuousEffects) if (InLayer(e, layer) && EntryAppliesTo(e, obj, controller, types, state, cards)) (ops ??= new()).Add(e);
        if (ops == null) return Array.Empty<ContinuousEffectEntry>();
        if (ops.Count == 1) return new[] { ops[0] };
        return TestReverseTimestampOrder ? ops.OrderByDescending(e => EffectiveTimestamp(e, state)).ToArray() // TEST-ONLY ablation (Batch6bTests)
            : ops.OrderBy(e => EffectiveTimestamp(e, state)).ToArray();
    }
    /// <summary>Whether a static's target is its own source and nothing else ("this creature gets ..."), D122.</summary>
    internal static bool TargetIsSelf(string target) => SelfTargets.GetOrAdd(target, static t => t.StartsWith("{", StringComparison.Ordinal)
        ? _teamSels.GetOrAdd(t, j => { using var d = System.Text.Json.JsonDocument.Parse(j); return Selectors.Parse(d.RootElement); }) is { Self: true }
        : Selectors.Shorthand("staticAffected", t) is { Self: true });
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> SelfTargets = new(StringComparer.Ordinal);
    /// <summary>TEST-ONLY ablations (0.3.51, Batch6bTests): a resolution group entry applies to every permanent (its set read live, not
    /// locked, 611.2c); layer 5-7 entries in reverse timestamp order (613.7).</summary>
    internal static bool TestGroupReadLive { get; set => field = AnewAfter(value); }
    internal static bool TestReverseTimestampOrder { get; set => field = AnewAfter(value); }
    /// <summary>Test accessor (0.3.51): an object's layer-7 entries (7a-7c) in the order the layer module applies them (613.7).</summary>
    internal static IReadOnlyList<ContinuousEffectEntry> Layer7Order(GameObject obj, GameState state, CardDatabase cards)
        => LayerEntriesFor(obj, 7, DerivedController(obj, state, cards), DerivedTypes(obj, state, cards).types, state, cards);

    // ---- D1 Part B: layers 2 and 4 by 613.8a-c, battlefield-wide (walkthrough 2026-11-19-d1-partB-rev-and-704-3) ----

    /// <summary>One application of a layer-2/4 entry in the pass, in order. `SourceController` is the source's running
    /// controller at that point (INT-2), `ToPlayer` what a layer-2 entry gives the object (null: nothing).</summary>
    internal sealed record LayerStep(ContinuousEffectEntry Entry, int? SourceController, int? ToPlayer);

    /// <summary>The result of the layer-2 and layer-4 passes over one state's battlefield. Read-only once built.</summary>
    internal sealed class LayerPassResult
    {
        public readonly Dictionary<int, int> Controller = new();
        public readonly Dictionary<int, List<ContinuousEffectEntry>> Applied2 = new(), Applied4 = new();
        public readonly Dictionary<int, (List<string> Types, List<string> Subtypes)> Types = new();
        public readonly List<LayerStep> Order2 = new(), Order4 = new();
    }

    private sealed class LayerMemo { public CardDatabase? Cards; public LayerPassResult? Result; }
    private static readonly ConditionalWeakTable<GameState, LayerMemo> LayerMemos = new();

    /// <summary>Test seam (ruling 368d9d7 Q1 pin): when true, every read recomputes the pass instead of using the per-state memo.
    /// The memo only affects speed: the pass is a pure function of (state, cards).</summary>
    internal static bool BypassLayerMemo;

    private static bool HasLayer24(GameState state)
    {
        if (EffectFacts.ForMany(state) is { } many) return many.Layer24;
        foreach (var e in state.ContinuousEffects) if (e.Layer is 2 or 4) return true;
        return false;
    }

    /// <summary>The layer-2/4 pass for this state, memoised per (state, cards) (ruling 368d9d7 Q1).</summary>
    internal static LayerPassResult LayerPass(GameState state, CardDatabase cards)
    {
        if (BypassLayerMemo) return ComputeLayerPass(state, cards);
        var memo = LayerMemos.GetValue(state, _ => new LayerMemo());
        lock (memo)
        {
            if (memo.Result == null || !ReferenceEquals(memo.Cards, cards)) { memo.Result = ComputeLayerPass(state, cards); memo.Cards = cards; }
            return memo.Result;
        }
    }

    /// <summary>Whether a layer-2/4 entry applies to the object, given the object's running controller and types and the
    /// source's running controller (INT-2). Candidacy (611.2a/c, the selector's self/other) and the match in one place.</summary>
    private static bool AppliesInPass(ContinuousEffectEntry e, GameObject obj, int controller, IReadOnlyList<string> types, int? sourceController, GameState state, CardDatabase cards)
    {
        if (obj.Zone != Zone.Battlefield) return false;
        if (e.Origin == "resolution") return e.AffectedIds?.Contains(obj.Id) == true || (TestGroupReadLive && e.Target == "group"); // 611.2c: locked set
        if (!state.Objects.TryGetValue(e.SourceObjectId, out var src) || !InFunctioningZone(e, src)) return false;
        // Inside the layer-2/4 derivation: the running pass, not DerivedController (that is what is being computed). I23 allowlist.
        // 0.3.36 (finding, 109.5): "you" in the while clause is the source's controller, not the affected object's.
        int you = TestWhileReadsAffected ? controller : sourceController ?? src.ControllerIndex;
        if (e.Duration == "asLongAs" && !WhileHolds(e, you, state, o => o.ControllerIndex)) return false;
        if (e.WhileCond != null && !StaticConditionHolds(e.WhileCond, src, you, state, cards, inPass: true)) return false;
        var sel = Selectors.Shorthand("staticAffected", e.Target);
        return sel != null && Selectors.Matches(sel, new Candidate(CandidateKind.Permanent, obj.Id, new CharView(controller, types)),
            new SelectorContext(src.Id, sourceController ?? src.ControllerIndex, HostOf(src, state)?.Id));
    }

    /// <summary>What a layer-2 entry gives the object: its named player, or its source's running controller ("you") or that
    /// player's next opponent (INT-2). Null when the entry gives nothing.</summary>
    private static int? GivesController(ContinuousEffectEntry e, int? sourceController, GameState state)
    {
        if (e.Node != "setController") return null;
        if (e.ControllerPlayer is int cp) return cp; // 0.3.2: resolution control effect names its player
        if (e.Player == null || !state.Objects.TryGetValue(e.SourceObjectId, out var src)) return null;
        int sc = sourceController ?? src.ControllerIndex;
        return e.Player == "you" ? sc : state.NextAliveAfter(sc);
    }

    private static LayerPassResult ComputeLayerPass(GameState state, CardDatabase cards)
    {
        var r = new LayerPassResult();
        var objs = state.Battlefield.Where(id => state.Objects.ContainsKey(id)).ToList();
        var printed = objs.ToDictionary(x => x, x => (IReadOnlyList<string>)PrintedTypes(state.Objects[x], state, cards));

        // Layer 2: running controller of every battlefield object.
        var R = objs.ToDictionary(x => x, x => state.Objects[x].ControllerIndex);
        foreach (var x in objs) r.Applied2[x] = new List<ContinuousEffectEntry>();
        int? SrcCtl(ContinuousEffectEntry e, Dictionary<int, int> rr) => e.Origin != "resolution" && rr.TryGetValue(e.SourceObjectId, out var c) ? c : null;
        bool A2(ContinuousEffectEntry e, int x, Dictionary<int, int> rr)
            => GivesController(e, SrcCtl(e, rr), state) != null && AppliesInPass(e, state.Objects[x], rr[x], printed[x], SrcCtl(e, rr), state, cards);
        Dictionary<int, int> After2(ContinuousEffectEntry f, Dictionary<int, int> rr)
        {
            var to = GivesController(f, SrcCtl(f, rr), state);
            var n = new Dictionary<int, int>(rr);
            if (to != null) foreach (var x in objs) if (A2(f, x, rr)) n[x] = to.Value;
            return n;
        }
        bool Depends2(ContinuousEffectEntry e, Dictionary<int, int> rr, Dictionary<int, int> r2)
        {
            foreach (var x in objs)
            {
                bool before = A2(e, x, rr);
                if (before != A2(e, x, r2)) return true;                                              // what it applies to
                if (before && GivesController(e, SrcCtl(e, rr), state) != GivesController(e, SrcCtl(e, r2), state)) return true; // what it does
            }
            return false;
        }
        var rem2 = state.ContinuousEffects.Where(e => e.Layer == 2).ToList();
        while (rem2.Count > 0)
        {
            var afters = rem2.ToDictionary(f => f.Id, f => After2(f, R));
            var pick = PickNext(rem2, (e, f) => Depends2(e, R, afters[f.Id]), state);
            rem2.Remove(pick);
            var sc = SrcCtl(pick, R);
            var to = GivesController(pick, sc, state);
            r.Order2.Add(new LayerStep(pick, sc, to));
            if (to == null) continue;
            var nR = new Dictionary<int, int>(R);
            foreach (var x in objs) if (A2(pick, x, R)) { nR[x] = to.Value; r.Applied2[x].Add(pick); }
            R = nR;
        }
        foreach (var x in objs) r.Controller[x] = R[x];

        // Layer 4: running types (controller fixed by layer 2; "you" reads the source's layer-2 controller).
        var T = objs.ToDictionary(x => x, x => new List<string>(printed[x]));
        var S = objs.ToDictionary(x => x, x => PrintedSubtypes(state.Objects[x], state, cards));
        foreach (var x in objs) r.Applied4[x] = new List<ContinuousEffectEntry>();
        int? Src4(ContinuousEffectEntry e) => e.Origin != "resolution" && R.TryGetValue(e.SourceObjectId, out var c) ? c : null;
        bool A4(ContinuousEffectEntry e, int x, Dictionary<int, List<string>> tt)
            => e.Node == "changeTypes" && AppliesInPass(e, state.Objects[x], R[x], tt[x], Src4(e), state, cards);
        Dictionary<int, List<string>> After4(ContinuousEffectEntry f, Dictionary<int, List<string>> tt)
        {
            var n = new Dictionary<int, List<string>>(tt);
            foreach (var x in objs) if (A4(f, x, tt)) n[x] = ChangeTypes(tt[x], f.RemoveTypes, f.AddTypes);
            return n;
        }
        var rem4 = state.ContinuousEffects.Where(e => e.Layer == 4).ToList();
        while (rem4.Count > 0)
        {
            var afters = rem4.ToDictionary(f => f.Id, f => After4(f, T));
            var pick = PickNext(rem4, (e, f) => objs.Any(x => A4(e, x, T) != A4(e, x, afters[f.Id])), state);
            rem4.Remove(pick);
            r.Order4.Add(new LayerStep(pick, Src4(pick), null));
            var nT = new Dictionary<int, List<string>>(T);
            foreach (var x in objs)
                if (A4(pick, x, T))
                {
                    nT[x] = ChangeTypes(T[x], pick.RemoveTypes, pick.AddTypes);
                    S[x] = ChangeTypes(S[x], pick.RemoveSubtypes, pick.AddSubtypes);
                    r.Applied4[x].Add(pick);
                }
            T = nT;
        }
        foreach (var x in objs) r.Types[x] = (T[x], S[x]);
        return r;
    }

    private static List<string> ChangeTypes(List<string> cur, IEnumerable<string>? remove, IEnumerable<string>? add)
    {
        var n = new List<string>(cur);
        foreach (var t in remove ?? Enumerable.Empty<string>()) Changeling.Remove(n, t); // D106: card types too, which it leaves to a plain Remove
        foreach (var t in add ?? Enumerable.Empty<string>()) if (!n.Contains(t)) n.Add(t);
        return n;
    }

    /// <summary>613.8a-c: among the remaining entries, one that depends on no other remaining entry; if every remaining entry
    /// waits on a dependency loop, the members of the loops that depend on nothing outside their loop (613.8b). Earliest
    /// timestamp among those, then entry id. The caller re-evaluates after each application (613.8c).</summary>
    private static ContinuousEffectEntry PickNext(List<ContinuousEffectEntry> rem, Func<ContinuousEffectEntry, ContinuousEffectEntry, bool> dependsOn, GameState state)
    {
        var deps = rem.ToDictionary(e => e.Id, e => rem.Where(f => f.Id != e.Id && dependsOn(e, f)).Select(f => f.Id).ToHashSet());
        var free = rem.Where(e => deps[e.Id].Count == 0).ToList();
        if (free.Count == 0)
        {
            var loops = StronglyConnected(rem.Select(e => e.Id).ToList(), deps).Where(c => c.Count > 1 && c.All(y => deps[y].IsSubsetOf(c)));
            var members = loops.SelectMany(c => c).ToHashSet();
            free = rem.Where(e => members.Contains(e.Id)).ToList();
            if (free.Count == 0) throw new InvalidOperationException("613.8b: no entry is ready (dependency graph without a source loop)");
        }
        return free.OrderBy(e => EffectiveTimestamp(e, state)).ThenBy(e => e.Id).First();
    }

    /// <summary>Tarjan's strongly connected components (deterministic: nodes and edges visited in ascending id order).</summary>
    private static List<HashSet<int>> StronglyConnected(List<int> nodes, Dictionary<int, HashSet<int>> edges)
    {
        var index = new Dictionary<int, int>(); var low = new Dictionary<int, int>(); var stack = new Stack<int>(); var on = new HashSet<int>();
        var result = new List<HashSet<int>>(); int counter = 0;
        void Visit(int v)
        {
            index[v] = low[v] = counter++; stack.Push(v); on.Add(v);
            foreach (var w in edges[v].OrderBy(x => x))
            {
                if (!index.ContainsKey(w)) { Visit(w); low[v] = Math.Min(low[v], low[w]); }
                else if (on.Contains(w)) low[v] = Math.Min(low[v], index[w]);
            }
            if (low[v] != index[v]) return;
            var comp = new HashSet<int>(); int u;
            do { u = stack.Pop(); on.Remove(u); comp.Add(u); } while (u != v);
            result.Add(comp);
        }
        foreach (var v in nodes.OrderBy(x => x)) if (!index.ContainsKey(v)) Visit(v);
        return result;
    }

    /// <summary>Whether this object is the state's own battlefield object (the pass covers it); anything else (a probe of a
    /// departed object, a hypothetical copy) is derived by replaying the pass's global order against its own values.</summary>
    private static bool InPass(GameObject obj, GameState state)
        => obj.Zone == Zone.Battlefield && state.Objects.TryGetValue(obj.Id, out var cur) && cur.Zone == Zone.Battlefield && cur == obj;

    private static (int controller, List<ContinuousEffectEntry> applied2, List<string> types, List<string> subtypes, List<ContinuousEffectEntry> applied4) Derive24(GameObject obj, GameState state, CardDatabase cards)
    {
        if (obj.Zone != Zone.Battlefield || !HasLayer24(state))
            return (obj.ControllerIndex, new(), PrintedTypes(obj, state, cards), PrintedSubtypes(obj, state, cards), new());
        var pass = LayerPass(state, cards);
        if (InPass(obj, state))
        {
            var (t, s) = pass.Types[obj.Id];
            return (pass.Controller[obj.Id], new(pass.Applied2[obj.Id]), new(t), new(s), new(pass.Applied4[obj.Id]));
        }
        // Not the state's battlefield object: apply the pass's order (613.8 is one order for the layer) to its own values.
        int c = obj.ControllerIndex; var ty = PrintedTypes(obj, state, cards); var sub = PrintedSubtypes(obj, state, cards);
        var a2 = new List<ContinuousEffectEntry>(); var a4 = new List<ContinuousEffectEntry>();
        foreach (var st in pass.Order2)
            if (st.ToPlayer is int to && AppliesInPass(st.Entry, obj, c, ty, st.SourceController, state, cards)) { c = to; a2.Add(st.Entry); }
        foreach (var st in pass.Order4)
            if (st.Entry.Node == "changeTypes" && AppliesInPass(st.Entry, obj, c, ty, st.SourceController, state, cards))
            { ty = ChangeTypes(ty, st.Entry.RemoveTypes, st.Entry.AddTypes); sub = ChangeTypes(sub, st.Entry.RemoveSubtypes, st.Entry.AddSubtypes); a4.Add(st.Entry); }
        return (c, a2, ty, sub, a4);
    }

    /// <summary>Derived controller after layer 2 (613.1b), from the battlefield-wide 613.8 pass (`LayerPass`). "you" is the
    /// source's running controller, "opponent" the next alive player after it (INT-2).</summary>
    public static int DerivedController(GameObject obj, GameState state, CardDatabase cards)
    {
        // The most frequent read of all: the controller alone, without building the type lists beside it (E10, half the time of a game).
        if (obj.Zone != Zone.Battlefield || !HasLayer24(state)) return obj.ControllerIndex;
        return InPass(obj, state) ? LayerPass(state, cards).Controller[obj.Id] : Derive24(obj, state, cards).controller;
    }

    /// <summary>I23 (0.3.9, ruling 7a205ad): the one way rules code reads who controls a permanent: its derived controller
    /// (layer 2, 613.1b). The site group names the ablation that reverts that group of reads to the stored controller.</summary>
    internal static int Ctl(GameObject o, GameState state, CardDatabase cards, StoredCtl group)
        => (TestStoredController & group) != 0 ? StoredForAblation(o) : DerivedController(o, state, cards);

    /// <summary>I23 allowlist: the stored controller, read only by the ablation seams (Ctl, the E1/E2/D1 ablations).</summary>
    internal static int StoredForAblation(GameObject o) => o.ControllerIndex;

    /// <summary>TEST-ONLY: site groups read the stored controller (each I23 ablation). None in production.</summary>
    internal static StoredCtl TestStoredController { get; set => field = AnewAfter(value); }

    /// <summary>Derived types/subtypes after layer 4 (613.1d), from the same pass.</summary>
    public static (List<string> types, List<string> subtypes) DerivedTypes(GameObject obj, GameState state, CardDatabase cards)
    {
        var d = Derive24(obj, state, cards);
        return (d.types, d.subtypes);
    }

    /// <summary>D1 Part B: the layer-2 or layer-4 entries the pass applied to this object, in application order.</summary>
    public static IReadOnlyList<ContinuousEffectEntry> AppliedLayerEntries(GameObject obj, int layer, GameState state, CardDatabase cards)
        => layer switch
        {
            2 => Derive24(obj, state, cards).applied2,
            4 => Derive24(obj, state, cards).applied4,
            _ => throw new ArgumentOutOfRangeException(nameof(layer), "layers 2 and 4 only"),
        };

    /// <summary>Whether the object is a creature after layer 4 (uses derived types).</summary>
    public static bool IsCreatureDerived(GameObject obj, GameState state, CardDatabase cards) => HasDerivedType(obj, "Creature", state, cards);

    /// <summary>D108: whether the object has this card type after layer 4: the same answer as DerivedTypes, without building the lists beside it (as DerivedController does).</summary>
    internal static bool HasDerivedType(GameObject obj, string type, GameState state, CardDatabase cards)
    {
        if (obj.Zone != Zone.Battlefield || !HasLayer24(state)) return TryEffectiveDef(obj, state, cards, out var def) && def?.Types?.Contains(type) == true;
        return (InPass(obj, state) ? LayerPass(state, cards).Types[obj.Id].Item1 : Derive24(obj, state, cards).types).Contains(type);
    }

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
    public static IReadOnlySet<string> EffectiveKeywords(GameObject obj, GameState state, CardDatabase cards)
    {
        var memo = ReadMemoFor(obj, state, cards);
        var kept = memo?.Of(obj, TokenGroups.Of(state));
        if (kept?.Keywords is { } known) return known; // read-only for every caller: it is the memo's own
        var now = WalkKeywords(obj, state, cards, null);
        if (kept != null) kept.Keywords = now;
        return now;
    }

    /// <summary>The one layer-6 keyword walk. <paramref name="wards"/>, when given, receives each instance of ward ("ward:{cost}") with the
    /// application that granted it: the set returned keeps one of two equal grants.</summary>
    private static HashSet<string> WalkKeywords(GameObject obj, GameState state, CardDatabase cards, List<(string Keyword, string Group)>? wards)
    {
        var acc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        if (TryEffectiveDef(obj, state, cards, out var def0) && def0?.Keywords != null)
            foreach (var k in def0.Keywords)
                if (k == Keywords.ProtectionOutsideCommanderIdentity) { foreach (var x in ProtectionOutsideIdentity(controller, state, cards)) acc[x] = "printed"; }
                else acc[k] = "printed";
        if (wards != null && def0?.WardCost is { } printedWard) wards.Add((Keywords.WardPrefix + printedWard, "printed"));
        var ops = LayerEntriesFor(obj, 6, controller, types, state, cards);
        // Same-application ties: grants before that application's own removals.
        var grantsFirst = ops.Length < 2 ? ops : ops.OrderBy(e => EffectiveTimestamp(e, state))
            .ThenBy(e => e.Node is "grantKeyword" ? 0 : 1).ToArray();
        foreach (var e in grantsFirst)
        {
            string g = AbilityGroup(e);
            if (e.Node == "grantKeyword" && e.Keyword == Keywords.ProtectionOutsideCommanderIdentity)
            {
                // 0.3.36 (702.16h-i, 903.4f, INT-21): expanded at read time against the grant's source controller's commanders ("your", 109.5).
                int who = state.Objects.TryGetValue(e.SourceObjectId, out var gsrc) ? Ctl(gsrc, state, cards, StoredCtl.Layers) : controller;
                foreach (var k in ProtectionOutsideIdentity(who, state, cards)) acc[k] = g;
            }
            else if (e.Node == "grantKeyword" && e.Keyword != null)
            {
                acc[e.Keyword] = g;
                if (wards != null && e.Keyword.StartsWith(Keywords.WardPrefix, StringComparison.Ordinal)) wards.Add((e.Keyword, g));
            }
            else if (e.Node == "removeKeyword" && e.Keyword != null && !Batch7bAmounts.Off(Batch7bAmounts.Ablation.KeywordKept))
            {
                if (acc.TryGetValue(e.Keyword, out var eg) && eg != g) acc.Remove(e.Keyword);
                wards?.RemoveAll(w => w.Group != g && string.Equals(w.Keyword, e.Keyword, StringComparison.OrdinalIgnoreCase));
            }
            else if (e.Node == "removeAllAbilities")
            {
                foreach (var k in acc.Keys.ToList())
                    if (acc[k] != g) acc.Remove(k);
                wards?.RemoveAll(w => w.Group != g);
            }
        }
        return new HashSet<string>(acc.Keys, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>0.3.36 (Commander's Plate, INT-21): "protection from each colour that's not in your commander's color identity":
    /// one protection per colour outside the player's commanders' combined identity (903.4, 702.16h); none without a commander
    /// (903.4f); all five for a colourless identity.</summary>
    public static IEnumerable<string> ProtectionOutsideIdentity(int player, GameState state, CardDatabase cards)
    {
        if (player < 0 || player >= state.Players.Length || CommanderIdentity(player, state, cards) is not { } id) yield break;
        foreach (var (l, c) in new[] { ("W", ManaColor.White), ("U", ManaColor.Blue), ("B", ManaColor.Black), ("R", ManaColor.Red), ("G", ManaColor.Green) })
            if (!id.Contains(c)) yield return Keywords.ProtectionPrefix + l;
    }

    /// <summary>0.3.36 (702.16a): the colours (W/U/B/R/G) this object has protection from now (layer 6, after expansion).</summary>
    public static HashSet<string> ProtectionsOf(GameObject obj, GameState state, CardDatabase cards)
        => new(EffectiveKeywords(obj, state, cards).Where(k => k.StartsWith(Keywords.ProtectionPrefix, StringComparison.Ordinal))
            .Select(k => k.Substring(Keywords.ProtectionPrefix.Length)), StringComparer.Ordinal);

    /// <summary>0.3.36 (702.16b-f): whether an object with these protections is protected from a source with these colours.</summary>
    public static bool ProtectedFrom(HashSet<string> protections, IEnumerable<string>? sourceColors)
        => protections.Count > 0 && sourceColors != null && sourceColors.Any(protections.Contains);

    /// <summary>0.3.36 (702.14a-c): the landwalk selectors (canonical JSON) this object has now.</summary>
    public static List<string> LandwalksOf(GameObject obj, GameState state, CardDatabase cards)
        => EffectiveKeywords(obj, state, cards).Where(k => k.StartsWith(Keywords.LandwalkPrefix, StringComparison.Ordinal))
            .Select(k => k.Substring(Keywords.LandwalkPrefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>The colours printed on a card or token definition.</summary>
    internal static IEnumerable<string> CardColors(string definitionId, CardDatabase cards)
        => cards.TryGet(definitionId, out var d) && d?.Colors != null ? d.Colors : Enumerable.Empty<string>();

    /// <summary>0.3.36: colours of a damage or ability source that is still an object: live on the battlefield, else its card's. A source that has
    /// left is no object here: GameEngine.SourceColorsNow reads its last known colours (608.2h, D100), and a damage event carries them.</summary>
    public static IReadOnlyList<string> SourceColors(int objectId, GameState state, CardDatabase cards)
    {
        if (!state.Objects.TryGetValue(objectId, out var o)) return Array.Empty<string>();
        if (o.Zone == Zone.Battlefield) return EffectiveColors(o, state, cards);
        return PrintedColors(o, state, cards);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Selector> SelectorParseCache = new(StringComparer.Ordinal);
    /// <summary>0.3.36: a selector stored as canonical JSON (landwalk keywords, static conditions), parsed once per distinct text.
    /// A parse cache only (deterministic; never state, I10).</summary>
    public static Selector ParseSelectorCached(string json)
        => SelectorParseCache.GetOrAdd(json, j => { using var d = System.Text.Json.JsonDocument.Parse(j); return Selectors.Parse(d.RootElement); });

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

    /// <summary>TEST-ONLY ablation (PlayFromExileTests): every "• Word —" ability exists, whatever was chosen.</summary>
    internal static bool TestChosenWordIgnored { get; set => field = AnewAfter(value); }

    /// <summary>Effective trigger list after layer 6: printed triggers unless a
    /// removeAllAbilities applies (no trigger-granting node exists in v0.2).</summary>
    public static List<TriggerDef> EffectiveTriggers(GameObject obj, GameState state, CardDatabase cards)
    {
        var list = new List<TriggerDef>();
        if (TryEffectiveDef(obj, state, cards, out var def) && def?.Triggers != null && !AbilityWiped(obj, state, cards)) list.AddRange(def.Triggers);
        if (!TestChosenWordIgnored) list.RemoveAll(t => t.IfChosen != null && t.IfChosen != obj.ChosenWord); // D99 (614.12c): only the chosen ability exists; no choice, neither
        if (!ClassLevels.TestAllLevels) list.RemoveAll(t => t.AtLevel > ClassLevels.LevelOf(obj)); // D109 (717.2)
        // 0.3.36 (113.10, 613.1f): granted triggers follow the printed ones, in grant timestamp order.
        foreach (var (g, _, _) in GrantedAbilitiesOf(obj, state, cards)) if (g.Trigger != null) list.Add(g.Trigger);
        return list;
    }

    /// <summary>0.3.36 (v0.25, 113.10, 613.1f): the abilities layer-6 grantAbility entries give this object, in timestamp order. A
    /// removeAllAbilities applied after a grant (later timestamp) removes it; one applied before it doesn't (613.7). Each comes with
    /// its source definition id and its index there (the stack item names them, so it resolves after the grant ends, 113.7a).</summary>
    public static List<(GrantedAbility Ability, string SourceDefId, int Index)> GrantedAbilitiesOf(GameObject obj, GameState state, CardDatabase cards)
    {
        var res = new List<(GrantedAbility, string, int)>();
        if (TestNoGrantedAbilities || obj.Zone != Zone.Battlefield || !AnyGrant(state)) return res;
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 6, controller, types, state, cards))
        {
            if (e.Node == "removeAllAbilities") { res.Clear(); continue; }
            if (e.Node != "grantAbility" || e.GrantIndex is not int gi || !cards.TryGet(e.SourceDefId, out var sdef)) continue;
            if (sdef?.GrantedAbilities is { } gl && gi >= 0 && gi < gl.Count) res.Add((gl[gi], sdef.Id, gi));
        }
        return res;
    }

    private static bool AnyGrant(GameState state)
    {
        if (EffectFacts.ForMany(state) is { } many) return many.Grants;
        foreach (var e in state.ContinuousEffects) if (e.Node == "grantAbility") return true;
        return false;
    }
    /// <summary>TEST-ONLY ablation (0.3.36 §8.1): no object has granted abilities.</summary>
    internal static bool TestNoGrantedAbilities { get; set => field = AnewAfter(value); }

    /// <summary>0.3.36 (113.10): the object's activated abilities: printed ones (positions kept; 613.1f removal is checked by the
    /// caller, TryAbility) followed by granted ones, numbered after them and marked with their source (GrantedFrom/GrantedIndex).</summary>
    public static List<ActivatedDef>? EffectiveActivated(GameObject obj, CardDefinition def, GameState state, CardDatabase cards)
    {
        var granted = GrantedAbilitiesOf(obj, state, cards).Where(g => g.Ability.Activated != null).ToList();
        if (granted.Count == 0) return def.Activated;
        var list = new List<ActivatedDef>(def.Activated ?? new List<ActivatedDef>());
        foreach (var (g, src, gi) in granted) list.Add(g.Activated! with { Index = list.Count, GrantedFrom = src, GrantedIndex = gi });
        return list;
    }

    /// <summary>613.1f: whether a layer-6 removeAllAbilities applies, so the object has none of its printed activated abilities
    /// (0.3.2; B1 read the printed list without this check).</summary>
    public static bool AbilitiesRemoved(GameObject obj, GameState state, CardDatabase cards) => AbilityWiped(obj, state, cards);

    /// <summary>H1 (0.3.15, CR 305.6): each basic land type's intrinsic mana ability, in 305.6's order (W, U, B, R, G). The
    /// manifest key `v06.intrinsicLandMana` is this table (I12).</summary>
    public static readonly (string Type, ManaColor Color)[] BasicLandMana =
    {
        ("Plains", ManaColor.White), ("Island", ManaColor.Blue), ("Swamp", ManaColor.Black), ("Mountain", ManaColor.Red), ("Forest", ManaColor.Green),
    };
    public static bool IsBasicLandType(string subtype) => BasicLandMana.Any(b => string.Equals(b.Type, subtype, StringComparison.OrdinalIgnoreCase));
    public static ManaColor? BasicLandTypeColor(string subtype)
    {
        foreach (var b in BasicLandMana) if (string.Equals(b.Type, subtype, StringComparison.OrdinalIgnoreCase)) return b.Color;
        return null;
    }

    /// <summary>TEST-ONLY ablations for slice H (ruling 2b38e8b): `NoFold` makes the loader keep a spelled-out intrinsic ability
    /// as rules text (an engine Plains gets two {W} abilities); `IntrinsicOff` drops the 305.6 derivation (the pre-H bug).</summary>
    [Flags] internal enum HAblation { None = 0, NoFold = 1, IntrinsicOff = 2 }
    internal static HAblation TestHAblation { get; set => field = AnewAfter(value); }

    /// <summary>One mana ability an object has now (H1): its color, and whether it is a basic land type's intrinsic ability.</summary>
    public sealed record ManaAbility(ManaColor Color, bool Intrinsic);

    /// <summary>H1 (0.3.15, walkthrough 2026-11-27 §2, INT-9): the object's mana abilities, by `AbilityIndex`. One intrinsic ability per
    /// basic land type in its *derived* subtypes when its derived types include Land (305.6; layers 1-4, so a copy or a layer-4
    /// "in addition" type counts, 305.7), then its printed ability unless the loader folded it (§4). Empty when a layer-6
    /// removeAllAbilities applies: layer 6 follows layer 4 whatever the timestamps (613.1f, 613.7). Computed, never cached (I10).</summary>
    public static List<ManaAbility> EffectiveManaAbilities(GameObject obj, GameState state, CardDatabase cards)
    {
        var list = new List<ManaAbility>();
        if (!TryEffectiveDef(obj, state, cards, out var def) || def == null) return list;
        if (AbilityWiped(obj, state, cards)) return list;
        bool intrinsicOn = (TestHAblation & HAblation.IntrinsicOff) == 0;
        if (intrinsicOn)
        {
            var (types, subtypes) = DerivedTypes(obj, state, cards);
            if (types.Contains("Land", StringComparer.OrdinalIgnoreCase))
                foreach (var (t, c) in BasicLandMana)
                    if (subtypes.Contains(t, StringComparer.OrdinalIgnoreCase)) list.Add(new ManaAbility(c, true));
        }
        if (def.Produces is ManaColor p && !(def.ProducesIsIntrinsic && intrinsicOn)) list.Add(new ManaAbility(p, false));
        return list;
    }

    /// <summary>Effective mana ability after layer 6 (null when wiped): the first of `EffectiveManaAbilities`, for callers that
    /// only ask whether the object has one.</summary>
    public static ManaColor? EffectiveProduces(GameObject obj, GameState state, CardDatabase cards)
    {
        var abs = EffectiveManaAbilities(obj, state, cards);
        return abs.Count == 0 ? null : abs[0].Color;
    }

    /// <summary>0.3.21: the static cost modifiers an object has now (613.1f: none when a layer-6 removeAllAbilities applies; a copy's
    /// are the copied card's, via TryEffectiveDef). Computed, never cached (I10). Read only by `Costs`.</summary>
    public static IReadOnlyList<CostModifierDef> EffectiveCostModifiers(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!TryEffectiveDef(obj, state, cards, out var def) || def?.CostModifiers == null) return Array.Empty<CostModifierDef>();
        return AbilityWiped(obj, state, cards) ? Array.Empty<CostModifierDef>() : def.CostModifiers;
    }

    /// <summary>0.3.42 (D77): the rule statics this permanent has (none once layer 6 removes its abilities).</summary>
    public static IReadOnlyList<RuleStaticDef> EffectiveRuleStatics(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!TryEffectiveDef(obj, state, cards, out var def) || def?.RuleStatics == null) return Array.Empty<RuleStaticDef>();
        return AbilityWiped(obj, state, cards) ? Array.Empty<RuleStaticDef>()
            : def.RuleStatics.All(r => r.While == null) ? def.RuleStatics
            : RuleStaticsNow(def.RuleStatics, obj, state, cards); // its own method, so the other cases make no closure (0.3.76)
    }
    private static List<RuleStaticDef> RuleStaticsNow(IReadOnlyList<RuleStaticDef> all, GameObject obj, GameState state, CardDatabase cards)
        => all.Where(r => r.While == null || StaticConditionHolds(r.While, obj, SourceYou(obj, state, cards, StoredCtl.Conditions), state, cards, inPass: false)).ToList(); // E8a row 2 (611.3a)

    /// <summary>TEST-ONLY ablation (E8a row 10): extraTrigger statics ignored.</summary>
    internal static bool TestNoExtraTrigger;
    /// <summary>E8a row 10 (603.2d): how many additional times a triggered ability of this permanent triggers in <paramref name="view"/>:
    /// one for each extraTrigger static that is about it, never compounding (two make three triggers, not four). The one reader; only a
    /// permanent counts ("of a Dwarf you control").</summary>
    public static int ExtraTriggers(int sourceId, GameState view, CardDatabase cards)
    {
        if (!cards.AnyExtraTrigger || TestNoExtraTrigger) return 0;
        if (!view.Objects.TryGetValue(sourceId, out var src) || src.Zone != Zone.Battlefield) return 0;
        int n = 0; Candidate? cand = null;
        foreach (var id in TokenGroups.MayHave(view, cards, static d => d.RuleStatics != null))
            if (view.Objects.TryGetValue(id, out var o))
                foreach (var rs in EffectiveRuleStatics(o, view, cards))
                    if (rs.Node == "extraTrigger" && Selectors.Matches(ParseSelectorCached(rs.Affected!), cand ??= Amounts.FullCandidate(src, view, cards),
                            new SelectorContext(id, DerivedController(o, view, cards)))) n++;
        return n;
    }

    /// <summary>702.21a: every ward this permanent has now, one cost each: the printed one, then one per grant that survives layer 6, by
    /// timestamp. A list, because equal grants are separate abilities (Plate Armor, Wizards ruling 2021-07-23).</summary>
    public static List<ManaCost> WardCosts(GameObject obj, GameState state, CardDatabase cards)
    {
        if (!AnyWard(obj, state, cards)) return new List<ManaCost>();
        var wards = new List<(string Keyword, string Group)>();
        WalkKeywords(obj, state, cards, wards);
        return wards.Select(w => ManaCost.Parse(w.Keyword.Substring(Keywords.WardPrefix.Length))).ToList();
    }

    /// <summary>Whether anything gives this permanent ward at all, before removals: its card, or a layer-6 grant. Not read from the keyword set, which
    /// keeps one of two equal grants, so it can be empty of ward while one is left.</summary>
    private static bool AnyWard(GameObject obj, GameState state, CardDatabase cards)
    {
        if (TryEffectiveDef(obj, state, cards, out var def) && def?.WardCost != null) return true;
        var (types, _) = DerivedTypes(obj, state, cards);
        foreach (var e in LayerEntriesFor(obj, 6, DerivedController(obj, state, cards), types, state, cards))
            if (e.Node == "grantKeyword" && e.Keyword?.StartsWith(Keywords.WardPrefix, StringComparison.Ordinal) == true) return true;
        return false;
    }

    /// <summary>Information for a player (TargetOption, PermanentView): what an opponent who targets this permanent will be asked to pay in all,
    /// additional triggers included (603.2d). Not a price: ward triggers and is paid as it resolves. Null: no ward.</summary>
    public static ManaCost? WardPayment(GameObject obj, GameState state, CardDatabase cards)
    {
        var each = WardCosts(obj, state, cards);
        if (each.Count == 0) return null;
        int times = 1 + ExtraTriggers(obj.Id, state, cards);
        return Enumerable.Repeat(each, times).SelectMany(x => x).Aggregate(Costs.Add);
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
        var memo = ReadMemoFor(obj, state, cards);
        var kept = memo?.Of(obj, TokenGroups.Of(state));
        if (kept?.PT is { } known) return known;
        var now = LayeredPTNow(obj, state, cards); TestLayerAnswers++;
        if (kept != null) kept.PT = now;
        return now;
    }

    /// <summary>TEST-ONLY: how many times a power and toughness was worked out (TokenGroupTests: as often for 3,000 tokens as for 1,000).</summary>
    internal static long TestLayerAnswers;
    private static (int power, int toughness) LayeredPTNow(GameObject obj, GameState state, CardDatabase cards)
    {
        int p = 0, t = 0;
        if (TryEffectiveDef(obj, state, cards, out var def) && def != null)
        { p = Numbers.Hold(def.Power ?? 0); t = Numbers.Hold(def.Toughness ?? 0); }
        var (types, _) = DerivedTypes(obj, state, cards);
        int controller = DerivedController(obj, state, cards);
        var ops = LayerEntriesFor(obj, 7, controller, types, state, cards);
        foreach (var e in ops.Where(e => e.Node == "definePT")) { p = e.Power; t = e.Toughness; }
        foreach (var e in ops.Where(e => e.Node == "setPT")) { p = e.Power; t = e.Toughness; }
        foreach (var e in ops.Where(e => e.Node is "pump" or "modifyPT")) // "pump": pre-0.2.9 log compat
        {
            if (e.Amounts == null) { p = Numbers.Add(p, e.Power); t = Numbers.Add(t, e.Toughness); continue; }
            // 0.3.45 (v0.29, §2; 611.3a, 613.4c, I10): a static's computed amount is read now, on every read, never stored.
            p = Numbers.Add(p, StaticAmount(e, "power", e.Power, obj, state, cards));
            t = Numbers.Add(t, StaticAmount(e, "toughness", e.Toughness, obj, state, cards));
        }
        p = Numbers.Add(p, obj.PlusOneCounters); t = Numbers.Add(t, obj.PlusOneCounters); // 7d: counters
        // 0.3.37 (v0.26, 122.1j, 613.4c, INT-25): +1/+0 per hone counter on each Equipment attached to it. Read from the counters, not from
        // an ability (losing all abilities doesn't stop it); derived, never cached (I10): unattach, leaving, removal change it at once.
        if (!TestHoneIgnored)
            foreach (var id in TokenGroups.MayBeHoned(state))
                if (state.Objects.TryGetValue(id, out var eq) && eq.HoneCounters > 0 && HostOf(eq, state)?.Id == obj.Id
                    && DerivedTypes(eq, state, cards).subtypes.Contains("Equipment"))
                    p = Numbers.Add(p, eq.HoneCounters);
        return (p, t);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Text.Json.JsonElement> _staticAmounts = new(StringComparer.Ordinal);
    /// <summary>TEST-ONLY ablation (0.3.45, E5b): a static's computed amount is read once, at the entry's first read, and kept (the bug
    /// 611.3a rules out; Blackblade must see a land played later).</summary>
    internal static bool TestStaticAmountCached { get; set => field = AnewAfter(value); }
    /// <summary>TEST-ONLY ablation (E10): "as long as you have an enduring story" always holds.</summary>
    internal static bool TestStoryGateOpen { get; set => field = AnewAfter(value); }
    internal static bool TestKeywordValueFirstOnly { get; set => field = AnewAfter(value); } // ablation: only the first bushido instance counts
    /// <summary>TEST-ONLY ablation (0.3.46, reviewer test 3 of 13a79f7; I21): a filtered affected reads printed subtypes, not layer 4's.</summary>
    internal static bool TestAffectedPrintedSubtypes { get; set => field = AnewAfter(value); }
    private static readonly Dictionary<(int, string), int> _staticAmountCache = new();

    /// <summary>0.3.45 (v0.29, walkthrough 2026-12-18-batch5 §2): a static modifyPT's amount for one affected object, read in layer 7c.
    /// `count` counts permanents through the characteristics view (I21; the loader refuses power/toughness in it, so no 613.8 loop) with
    /// the source's "you" (I23); `keywordValue` sums the N of every instance of the keyword the affected object has (702.45b; DECISIONS
    /// D80: Takeno's sum is a declared approximation).</summary>
    internal static int StaticAmount(ContinuousEffectEntry e, string slot, int dflt, GameObject obj, GameState state, CardDatabase cards)
    {
        var root = _staticAmounts.GetOrAdd(e.Amounts!, j => { using var d = System.Text.Json.JsonDocument.Parse(j); return d.RootElement.Clone(); });
        if (!root.TryGetProperty(slot, out var a)) return dflt;
        if (TestStaticAmountCached && _staticAmountCache.TryGetValue((e.Id, slot), out int cached)) return cached;
        int v;
        if (a.GetProperty("kind").GetString() == "keywordValue")
        {
            string kw = a.GetProperty("keyword").GetString()!;
            var inst = EffectiveTriggers(obj, state, cards).Where(tr => tr.KeywordOf == kw && tr.Pump != null).Select(tr => tr.Pump!.Power);
            v = TestKeywordValueFirstOnly ? inst.FirstOrDefault() : Numbers.Sum(inst); // D80: every instance counts (702.45b)
        }
        else
        {
            if (!state.Objects.TryGetValue(e.SourceObjectId, out var src)) return dflt;
            v = Batch7bAmounts.Read(a, src, SourceYou(src, state, cards, StoredCtl.Layers), obj, state, cards)
                ?? Amounts.Evaluate(ComputedAmount.FromJson(a), new AmountContext(SourceYou(src, state, cards, StoredCtl.Layers), src.Id, null, null, _ => null), state, cards);
        }
        if (TestStaticAmountCached) _staticAmountCache[(e.Id, slot)] = v;
        return v;
    }
    internal static void ResetStaticAmountCache() => _staticAmountCache.Clear();

    /// <summary>asLongAs while clause (same shapes as intervening-if): controls
    /// a named permanent, or controls the designated commander.</summary>
    public static bool WhileHolds(ContinuousEffectEntry e, int controller, GameState state, Func<GameObject, int> ctlOf)
        => WhileHolds(e.WhileControlsDef, e.WhileRequiresCommander, controller, state, ctlOf);

    /// <summary>TEST-ONLY ablation (0.3.37, ruling 6233943 change 3): hone counters are not read.</summary>
    internal static bool TestHoneIgnored { get; set => field = AnewAfter(value); }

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
        var (types, subtypes) = DerivedTypes(obj, state, cards);
        ImmutableArray<AttachmentInfo>? att = null;
        if (obj.Zone == Zone.Battlefield)
        {
            var list = TokenGroups.MayBeOn(obj.Id, state).Where(id => id != obj.Id && state.Objects.TryGetValue(id, out var a) && HostOf(a, state)?.Id == obj.Id)
                .Select(id => new AttachmentInfo(id, state.Objects[id].DefinitionId)).ToImmutableArray();
            if (!list.IsEmpty) att = list;
        }
        ImmutableArray<string>? colors = null; // D100
        if (obj.Zone == Zone.Battlefield && EffectiveColors(obj, state, cards) is var now && !now.ToHashSet(StringComparer.Ordinal).SetEquals(CardColors(obj.DefinitionId, cards))) colors = now.ToImmutableArray();
        return new LastKnownInfo(obj.DefinitionId, obj.OwnerIndex, Ctl(obj, state, cards, StoredCtl.Lki), // I23: who controlled it (603.10a)
            obj.Tapped, obj.Damage, FullPower(obj, state, cards), FullToughness(obj, state, cards),
            obj.PlusOneCounters, leg,
            types.ToImmutableArray(), subtypes.Select(SubtypeTable.Normalize).ToImmutableArray(), obj.IsToken, att, obj.Zone == Zone.Battlefield ? HostOf(obj, state)?.Id : null, colors, obj.Zone == Zone.Battlefield ? CopyEntryFor(obj, state) : null);
    }

    /// <summary>asLongAs while clause for replacement entries (same shapes as
    /// statics: controls a named permanent, or controls the commander).</summary>
    /// <summary>D1 (INT-7, CR 903.4, 903.4a, 903.4f): the colors in a player's commander color identity, WUBRG order. Read from
    /// the commanders' card definitions (`colorIdentity` data), i.e. the identity established before the game (903.4a), never
    /// the live characteristics. Null = the player has no commander (903.4f: undefined, the ability does nothing); empty =
    /// colorless identity (INT-7: no mana, not {C}). Two commanders: the union of both identities (INT-7).</summary>
    public static ImmutableArray<ManaColor>? CommanderIdentity(int player, GameState state, CardDatabase cards)
    {
        var pl = state.Players[player];
        if (string.IsNullOrEmpty(pl.CommanderDefId)) return null;
        var letters = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in new[] { pl.CommanderDefId, pl.PartnerDefId })
            if (!string.IsNullOrEmpty(id)) foreach (var c in cards.Get(id).ColorIdentity ?? new List<string>()) letters.Add(c); // 0.3.22: identity, not colour (P1)
        var b = ImmutableArray.CreateBuilder<ManaColor>();
        foreach (var (l, c) in new[] { ("W", ManaColor.White), ("U", ManaColor.Blue), ("B", ManaColor.Black), ("R", ManaColor.Red), ("G", ManaColor.Green) })
            if (letters.Contains(l)) b.Add(c);
        return b.ToImmutable();
    }

    public static bool ReplacementHolds(ReplacementEntry e, int controller, GameState state, CardDatabase cards)
        => WhileHolds(e.WhileControlsDef, e.WhileRequiresCommander, controller, state, o => Ctl(o, state, cards, StoredCtl.Conditions))
           && (e.WhileTurn == null || ReplacementEngine.TurnGate(e.WhileTurn, controller, state));

    /// <summary>0.3.31 (ruling 767b7d2 change 6): the condition `turn` ("during your turn" / "during an opponent's turn"). `you`:
    /// the active player is <paramref name="controller"/>, the reader's derived controller (I23: never the stored owner or
    /// controller); `opponent`: the active player is another player (in this engine's multiplayer every other player is an
    /// opponent). Read against the state the caller passes, i.e. when the event would happen (615.1). The one evaluator of the
    /// condition: today only the replacement gate calls it (`activateIf`/`interveningIf`/statics `turn` are not built).</summary>
    public static bool TurnHolds(string whose, int controller, GameState state)
        => whose == "you" ? state.ActivePlayer == controller : state.ActivePlayer != controller;

    /// <summary>CZ (0.3.23, CR 903.3/903.3d, INT-16): a commander card object (never a token, token copy or spell copy; a commander
    /// under a copy effect stays one).</summary>
    public static bool IsCommander(GameObject o) => o.CommanderKey != null;

    /// <summary>"Controls a commander" (903.3d), the one reading for every reader (activateIf, intervening if, asLongAs).
    /// Command-zone mode: <paramref name="controller"/> controls (I23) a battlefield permanent that is a commander, any player's
    /// (INT-16). Name mode (D1): controls a permanent whose definition is their own designated commander (known approximation:
    /// a copy matches too; retire with name mode).</summary>
    public static bool ControlsCommander(int controller, GameState state, Func<GameObject, int> ctlOf)
    {
        bool cz = state.CommandZoneMode && (GameEngine.TestCzAblation & GameEngine.CzAblation.CommanderByDefId) == 0;
        string? cmd = state.Players[controller].CommanderDefId, partner = state.Players[controller].PartnerDefId; // D1: either commander
        if (!cz && string.IsNullOrEmpty(cmd)) return false;
        foreach (var id in state.Battlefield)
        {
            if (!state.Objects.TryGetValue(id, out var o)) continue;
            if (ctlOf(o) != controller) continue;
            if (cz) { if (IsCommander(o)) return true; continue; }
            if (o.DefinitionId.Equals(cmd, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(partner) && o.DefinitionId.Equals(partner, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static bool WhileHolds(string? controlsDef, bool requiresCommander, int controller, GameState state, Func<GameObject, int> ctlOf)
    {
        if (requiresCommander) return ControlsCommander(controller, state, ctlOf);
        if (controlsDef != null)
        {
            foreach (var id in state.Battlefield)
            {
                if (!state.Objects.TryGetValue(id, out var o)) continue;
                if (ctlOf(o) != controller) continue;
                if (o.DefinitionId.Equals(controlsDef, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
        return true;
    }
}

/// <summary>One application of a replacement entry to a proposed event.</summary>
public sealed record ReplacementApplication(int Id, string Kind, int? NewRemaining, bool Exhausted, string Note, int? Dealing = null);

/// <summary>0.3.42 (D76, O-26, 616.1): the damage step loop met two or more applicable replacements and has no staged order that
/// covers them for this affected player: nothing is committed; the engine stages the inputs and asks (ReplacementOrderRequest).</summary>
public sealed record OrderAsk(int AffectedPlayer, ImmutableArray<int> Ids);

/// <summary>0.3.42 (D76): one answered 616.1 order of a damage event, in the order the loop asked them (the affected player then,
/// and the ids ordered). The loop reads them in turn; one that no longer covers the set (a new candidate, another affected player)
/// is passed over and the next one is read, or a new order is asked (616.2 re-ask).</summary>
public sealed record DamageOrder(int Affected, ImmutableArray<int> Ids);

/// <summary>C1 (ruling 5a5c02b): what the hook needs to know about the object a proposed zone move would put onto the
/// battlefield. DefinitionId: the definition it would have there (CR 614.12: "check the permanent's characteristics as it would
/// exist on the battlefield"; the copied definition when a copy effect applies as it enters, 616.1c/707.9). EntersUnder: the
/// player it would enter under (110.2, 110.2a), who is "you" for its own entry replacements and who orders them (616.1).
/// Computed by the engine's allowlisted construction sites (I23); TestAblation: C1 ablation bits (tests only).</summary>
public sealed record EntryContext(string DefinitionId, int EntersUnder, int TestAblation = 0)
{
    public const int AblateNoSelfEntries = 1, AblateUnlessIgnored = 2, AblateResumeDefaultOrder = 4,
        AblateOtherOnOldState = 8, AblateRevealNotAsked = 16, AblateCopyAfterEntries = 32; // 0.3.38 (D71) test-only ablations
    /// <summary>0.3.38 (D71, walkthrough §2.1): the entry choices answered so far (EntryChoiceResponse.Choice), consumed in the
    /// order the pass asks; AnswerStart: the first answer the pass reads (1 when the engine's 616.1c copy step read answer 0).</summary>
    public ImmutableArray<string> Answers { get; init; } = ImmutableArray<string>.Empty;
    public int AnswerStart { get; init; }
    /// <summary>0.3.38 (707.5, 616.1c): the copiable values chosen by an `enterAsCopy` answer (null: none chosen). DefinitionId is
    /// then this copied definition; the engine applies the copy as it enters (CopiedEvent, FinishMoveZone).</summary>
    public string? AnsweredCopyDefId { get; init; }
    public int? AnsweredCopyObjectId { get; init; }
}

/// <summary>0.3.38 (D71, walkthrough §2.1): the pass reached an entry replacement that needs a choice of the player the object
/// enters under ("you", 614.12a) and has no answer left: nothing is committed; the engine stages the inputs and asks
/// (EntryChoiceRequest). Kind: reveal | copy | creatureType | color | enchant (D98). Options are recomputed at every re-run (I18).</summary>
public sealed record EntryAsk(int PlayerIndex, int OldObjectId, string DefinitionId, string Kind, ImmutableArray<string> Options, bool AllowNone, string Description);

/// <summary>0.3.38 (701.20a, §2.3): a card revealed from a hand to stop an entry replacement; logged as CardRevealedEvent.</summary>
public sealed record EntryReveal(int PlayerIndex, int CardObjectId, int EnteringOldObjectId);

/// <summary>0.3.38 (D71): per-pass memory of the entry choices: the next answer to read, the ask when one is missing, the reveals.</summary>
internal sealed class EntryPass
{
    public EntryContext? Entry;
    public int Next;
    public EntryAsk? Ask;
    public readonly List<EntryReveal> Revealed = new();
    public EntryPass(EntryContext? entry) { Entry = entry; Next = entry?.AnswerStart ?? 0; }
    public bool TryAnswer(out string answer)
    {
        answer = "";
        if (Entry == null || Next >= Entry.Answers.Length) return false;
        answer = Entry.Answers[Next++];
        return true;
    }
}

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
    ReplacementEmission? Emission, CommanderAsk? Ask = null, EntryAsk? EntryAsk = null, IReadOnlyList<EntryReveal>? Revealed = null,
    OrderAsk? OrderAsk = null)
{
    /// <summary>303.4g: an Aura with nothing to enchant stays in its zone: no event, no applications, and its Seq is given back.</summary>
    public bool Stays { get; init; }
}

/// <summary>CZ part B (903.9b, walkthrough 2026-11-29-command-zone §3.2): the pass reached 903.9b's candidate with no answer left,
/// so it committed nothing; the engine stages the inputs and asks the owner. Each answer re-runs the pass from the rebuilt base
/// event on live state (I18).</summary>
public sealed record CommanderAsk(int OwnerIndex, int ObjectId);

/// <summary>CZ part B (903.9b): what the pass needs for an event whose subject is a commander card in command-zone mode. Answers:
/// the owner's answers so far, consumed in the order the pass offers. DrawAsMove: for a draw, the library-to-command move a "yes"
/// turns the draw into (built by the engine's allowlisted construction site, RebuildProposed; null before any answer, I6/I23).
/// Null context = not a commander event: the pass is exactly as before (no byte changes elsewhere).</summary>
public sealed record CommanderContext(ImmutableArray<bool> Answers, ObjectMovedZoneEvent? DrawAsMove = null, int TestAblation = 0)
{
    public const int AblateNoDrawCandidate = 1, AblateReofferWithoutChange = 2, AblateOnce = 4;
}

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
        ImmutableArray<int>? excluded = null, int depth = 0, GameState? lookBack = null, EntryContext? entry = null, CommanderContext? cz = null)
    {
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        GameEvent? cur = ev;
        var ep = new EntryPass(entry); // 0.3.38 (D71): entry choices
        foreach (var e in Active(state))
        {
            if (cur == null) break; // a skip/instead already dropped the event
            if (excluded?.Contains(e.Id) == true) continue; // 614.5 chain exclusion
            var es = EvalState(e, state, lookBack);
            if (!GateHolds(e, es, cards)) continue;
            if (!ControllerOf(e, es, cards, out int controller)) continue;
            TryApplyOne(e, controller, ref cur, es, cards, applied, excluded, depth, ref emission, ep);
            if (ep.Ask != null) return EntryStop(applied, ep);
        }
        if (ev is DamageDealtEvent or ObjectMovedZoneEvent) // 0.3.36 (702.16e), D113 (122.1h): the rules-made ones (the fast path has at most one candidate)
            foreach (var e in RulesEntries(ev, state, cards))
            {
                if (cur == null || excluded?.Contains(e.Id) == true) continue;
                TryApplyOne(e, e.ControllerIndex, ref cur, state, cards, applied, excluded, depth, ref emission);
            }
        ApplyRemainingSelfEntries(ev, entry, ref cur, state, cards, applied, excluded, depth, ref emission, ep);
        if (ep.Ask != null) return EntryStop(applied, ep);
        // CZ part B (903.9b): with 0 or 1 candidates the rules-made one has no place in an order, so it is first offered here.
        var czp = new CommanderPass();
        if (!CommanderPostPass(ref cur, state, cards, applied, excluded, depth, ref emission, cz, czp, lookBack))
            return new ReplacementOutcome(null, applied, null, czp.Ask);
        return AuraEntry(new ReplacementOutcome(cur, applied, emission, Revealed: ep.Revealed.Count == 0 ? null : ep.Revealed), state, cards, excluded, depth, lookBack, entry, ep);
    }

    /// <summary>D98 (303.4f-g): the pass's last step for an entering Aura (Auras.Entry); one sent to the graveyard instead meets the stored
    /// entries that haven't applied yet (616.1f), which can't bring it back to the battlefield (it still has nothing to enchant).</summary>
    private static ReplacementOutcome AuraEntry(ReplacementOutcome done, GameState state, CardDatabase cards, ImmutableArray<int>? excluded, int depth,
        GameState? lookBack, EntryContext? entry, EntryPass ep)
        => Auras.Entry(done, state, cards, entry, ep, (ev, applied) =>
        {
            GameEvent? cur = ev;
            ReplacementEmission? emission = null; // a move's replacement never emits
            foreach (var e in Active(state))
            {
                if (cur == null) break;
                if (excluded?.Contains(e.Id) == true || applied.Any(a => a.Id == e.Id) || e.InsteadDestination == "battlefield") continue;
                var es = EvalState(e, state, lookBack);
                if (GateHolds(e, es, cards) && ControllerOf(e, es, cards, out int controller)) TryApplyOne(e, controller, ref cur, es, cards, applied, excluded, depth, ref emission);
            }
            return cur;
        });

    /// <summary>0.3.38 (D71): the pass stopped for an entry choice: nothing is committed (the applications are discarded).</summary>
    private static ReplacementOutcome EntryStop(List<ReplacementApplication> applied, EntryPass ep)
        => new(null, applied, null, EntryAsk: ep.Ask);

    // ------------------------------------------------------------------ CZ part B: 903.9b, the commander's return

    /// <summary>903.9b's rules-made candidate uses the self-entry id encoding with this ability index (reserved: a card whose
    /// replacement abilities would reach it is rejected by name at load, I15). -(OldObjectId*64 + 63).</summary>
    public const int CommanderReturnIndex = 62;
    public const string CommanderReturnKind = "commanderReturn";
    public static int CommanderReturnId(int oldObjectId) => -(oldObjectId * 64 + CommanderReturnIndex + 1);
    public static bool IsCommanderReturnId(int id) => DecodeSelfEntryId(id) is { AbilityIndex: CommanderReturnIndex };

    /// <summary>Per-pass memory of 903.9b's offers: the next answer to read, the stored applications counted at the last offer
    /// (-1: never offered in this pass; Q5: a re-offer needs a stored entry to have changed the event since), and the ask when an
    /// answer is missing.</summary>
    private sealed class CommanderPass
    {
        public int Next;
        public int LastOffer = -1;
        public CommanderAsk? Ask;
    }

    /// <summary>903.9b applies to the event as it now stands: it would put a commander card (CommanderKey, 903.3) into its owner's
    /// hand or library, by a move from anywhere or by a draw (INT-17, Q3: 121.1). Hands and libraries are always their owner's
    /// here (400.3). The owner must still be in the game.</summary>
    private static bool CommanderReturnApplies(GameEvent? cur, GameState state, CommanderContext? cz, out int objectId, out int owner)
    {
        objectId = -1; owner = -1;
        if (cz == null || !state.CommandZoneMode) return false;
        int oldId;
        switch (cur)
        {
            case ObjectMovedZoneEvent mv when mv.NewObject.Zone is Zone.Hand or Zone.Library: oldId = mv.OldObjectId; break;
            case CardDrawnEvent dw when (cz.TestAblation & CommanderContext.AblateNoDrawCandidate) == 0: oldId = dw.OldObjectId; break;
            default: return false;
        }
        if (!state.Objects.TryGetValue(oldId, out var o) || o.CommanderKey == null) return false;
        if (o.OwnerIndex < 0 || o.OwnerIndex >= state.Players.Length || !state.Players[o.OwnerIndex].IsAlive) return false;
        objectId = oldId; owner = o.OwnerIndex;
        return true;
    }

    /// <summary>One offer of 903.9b at its turn in the pass. False when an answer is missing (the ask is recorded). A "yes" puts
    /// the commander into the command zone instead (a draw becomes the library-to-command move, DECISIONS D56: a replaced draw,
    /// 121.6); a "no" leaves the event as it is.</summary>
    private static bool OfferCommanderReturn(ref GameEvent? cur, GameState state, CommanderContext cz, CommanderPass p,
        List<ReplacementApplication> applied)
    {
        if (!CommanderReturnApplies(cur, state, cz, out int oid, out int owner)) return true; // not applicable at its turn
        p.LastOffer = StoredApplications(applied);
        if (p.Next >= cz.Answers.Length) { p.Ask = new CommanderAsk(owner, oid); return false; }
        if (!cz.Answers[p.Next++]) return true;
        cur = cur switch
        {
            ObjectMovedZoneEvent mv => mv with { NewObject = mv.NewObject with { Zone = Zone.Command }, InsertLibraryTop = false, LibraryBeneath = null },
            CardDrawnEvent dw => (cz.DrawAsMove ?? throw new InvalidOperationException("903.9b: a redirected draw needs its move (engine bug)")) with { Seq = dw.Seq },
            _ => cur,
        };
        applied.Add(new ReplacementApplication(CommanderReturnId(oid), CommanderReturnKind, null, false,
            $"903.9b: commander #{oid} put into the command zone instead"));
        return true;
    }

    private static int StoredApplications(List<ReplacementApplication> applied) => applied.Count(a => !IsCommanderReturnId(a.Id));

    /// <summary>903.9b "may apply more than once to the same event" (an exception to 614.5) and 616.1f: after the pass, while
    /// something changes, offer 903.9b if it applies and has not been offered since the last change by a stored entry (Q5,
    /// DECISIONS D56), then apply the stored entries that haven't applied and now match, in presentation order (no order choice,
    /// as D42 for self entries). A stored entry applies at most once (614.5), and 903.9b can apply again only after one changed the
    /// event, so the loop ends within 2n+1 applications; the guard is the fail-hard backstop. Commander events only (cz != null).</summary>
    private static bool CommanderPostPass(ref GameEvent? cur, GameState state, CardDatabase cards, List<ReplacementApplication> applied,
        ImmutableArray<int>? excluded, int depth, ref ReplacementEmission? emission, CommanderContext? cz, CommanderPass p, GameState? lookBack)
    {
        if (cz == null || !state.CommandZoneMode) return true;
        for (int guard = 0; guard < 256; guard++)
        {
            if (cur == null) return true;
            bool progress = false;
            bool changed = p.LastOffer < 0 || StoredApplications(applied) > p.LastOffer || (cz.TestAblation & CommanderContext.AblateReofferWithoutChange) != 0;
            bool once = (cz.TestAblation & CommanderContext.AblateOnce) != 0 && applied.Any(a => IsCommanderReturnId(a.Id));
            if (changed && !once && CommanderReturnApplies(cur, state, cz, out _, out _))
            {
                int before = applied.Count;
                if (!OfferCommanderReturn(ref cur, state, cz, p, applied)) return false;
                if (applied.Count > before) progress = true;
            }
            foreach (var e in Active(state))
            {
                if (cur == null) break;
                if (excluded?.Contains(e.Id) == true || applied.Any(a => a.Id == e.Id)) continue;
                var es = EvalState(e, state, lookBack);
                if (!GateHolds(e, es, cards)) continue;
                if (!ControllerOf(e, es, cards, out int controller)) continue;
                int before = applied.Count;
                TryApplyOne(e, controller, ref cur, es, cards, applied, excluded, depth, ref emission);
                if (applied.Count > before) progress = true;
            }
            if (!progress) return true;
        }
        throw new InvalidOperationException("903.9b post-pass did not terminate (engine bug)");
    }

    private static ReplacementEntry SynthCommanderReturn(int oldObjectId, string defId, int owner)
        => new(CommanderReturnId(oldObjectId), oldObjectId, defId, CommanderReturnKind, "self", null, null,
            CommanderReturnKind, 0, false, null, null, "indefinite", null, false, int.MaxValue, 0, owner);

    // ------------------------------------------------------------------ C1: entersBattlefield self entries

    // map: effect enterTapped, effect enterWithCounters
    /// <summary>C1 (walkthrough C §4.1b, ruling 5a5c02b): the synthesised self entries of the object a move would put onto the
    /// battlefield: its definition's `entersBattlefield` replacement abilities (self scope), plus the card-level `entersTapped`
    /// flag lowered to an `enterTapped` entry (ability index 63), so there is one path. They are not in state: the object is not
    /// on the battlefield yet (614.12), so no ReplacementCreatedEvent exists for them. Ids are deterministic and negative,
    /// -(OldObjectId*64 + abilityIndex + 1), never stored, and cannot collide with the positive ids creation facts allocate.
    /// An entry whose `unless` holds on `state` (the state before the move, INT-6) is not returned. Presentation order: ability
    /// index (the lowered flag last).</summary>
    public static List<ReplacementEntry> SelfEntries(ObjectMovedZoneEvent mv, EntryContext? entry, GameState state, CardDatabase cards)
    {
        var list = new List<ReplacementEntry>();
        if (entry == null || (entry.TestAblation & EntryContext.AblateNoSelfEntries) != 0) return list;
        if (!cards.TryGet(entry.DefinitionId, out var def) || def == null) return list;
        if (def.Replacements != null)
            for (int i = 0; i < def.Replacements.Count && i < (DslLoader.TestAllowReservedReplacementIndex ? LoweredFlagIndex : CommanderReturnIndex); i++) // 62: 903.9b's
            {
                var r = def.Replacements[i];
                if (r.ReplacesEvent != DslVocabulary.EntryEvent || r.Scope != "self") continue;
                if (r.InsteadNode == "enterAsCopy") continue; // 0.3.38 (616.1c): the engine's copy step, before the pass (EntryCopyStep)
                if (r.Unless != null && (entry.TestAblation & EntryContext.AblateUnlessIgnored) == 0
                    && UnlessHolds(r.Unless, mv.OldObjectId, entry.EntersUnder, state, cards)) continue;
                list.Add(Synth(mv.OldObjectId, i, def.Id, r.InsteadNode, r.InsteadAmount, entry.EntersUnder));
            }
        if (def.EntersTapped) list.Add(Synth(mv.OldObjectId, LoweredFlagIndex, def.Id, "enterTapped", 0, entry.EntersUnder));
        // D103 (607.2d): a number that counts the chosen type comes after the choice, whatever order the card lists them in.
        return list.Any(e => CountsChosen(e, cards)) ? list.OrderBy(e => CountsChosen(e, cards) ? 1 : 0).ToList() : list;
    }

    /// <summary>D103: an entry whose number of counters depends on this permanent's own "as this enters, choose a creature type".</summary>
    private static bool CountsChosen(ReplacementEntry e, CardDatabase cards) => EntryDefOf(e, cards)?.InsteadCount?.Of is { } of && of.Subtypes.Any(x => x.StartsWith(Selectors.ChosenPrefix, StringComparison.Ordinal));

    /// <summary>D103 (614.12, 122.6): how many counters the object enters with: a fixed number, or the permanents that match on the battlefield before the move (the state
    /// `unless` reads too, INT-6), for the player it enters under. The type is the one just chosen; none chosen: nothing matches.</summary>
    private static int EntryCounters(ReplacementEntry e, ReplacementDef? rd, ObjectMovedZoneEvent mv, int you, GameState state, CardDatabase cards)
        => rd?.InsteadCount?.Of is not { } of ? e.InsteadAmount
            : Amounts.Count(Selectors.BindChosen(of, mv.NewObject.ChosenType, mv.NewObject.ChosenColor) with { Other = true }, mv.OldObjectId, you, state, cards);

    /// <summary>The ability index reserved for the lowered card-level `entersTapped` flag in a self entry's id.</summary>
    public const int LoweredFlagIndex = 63;

    /// <summary>The (old object id, ability index) a synthesised self entry's negative id encodes; null for a stored entry.</summary>
    /// <summary>0.3.36 (702.16e, D69): protection's prevention uses the self-entry id encoding with index 61: -(RecipientObjectId*64 + 62).
    /// Never stored: computed from the event and live state wherever candidates are listed. No reservation at load is needed: it
    /// is only ever a candidate for a damage event, a self entry only for a move to the battlefield, so the two never share a list
    /// (and an exclusion set carried down an emission chain names the recipient, never the new object that enters).</summary>
    public const int ProtectionIndex = 61;
    public const string ProtectionKind = "protection";
    public static int ProtectionId(int recipientObjectId) => -(recipientObjectId * 64 + ProtectionIndex + 1);

    /// <summary>0.3.36 (702.16e): the rules-made prevention for a damage event: one entry when the recipient permanent has protection from
    /// a colour of the damage source (live on the battlefield or stack, else the last known, D100). It prevents all of that event's
    /// damage and never counts down (615.6, like "all"); its controller is the recipient's (616.1 orders it with the others).</summary>
    internal static List<ReplacementEntry> ProtectionEntries(DamageDealtEvent dd, GameState state, CardDatabase cards)
    {
        var list = new List<ReplacementEntry>();
        if ((GameEngine.TestProtectionAblation & GameEngine.ProtectionAblation.IgnoreDamage) != 0) return list;
        if (dd.Amount <= 0 || dd.RecipientObjectId is not int rid || !state.Objects.TryGetValue(rid, out var r) || r.Zone != Zone.Battlefield) return list;
        if (!EffectHooks.ProtectedFrom(EffectHooks.ProtectionsOf(r, state, cards), DamageSourceColors(dd, state, cards))) return list;
        list.Add(new ReplacementEntry(ProtectionId(rid), rid, r.DefinitionId, "damage", "self", null, null, "preventDamage", 0, false, "self", null,
            "indefinite", null, false, int.MaxValue, 0, EffectHooks.Ctl(r, state, cards, StoredCtl.Replacement), PreventAll: true));
        return list;
    }

    /// <summary>D113 (122.1h): a finality counter's replacement uses the same id encoding with index 60. Never stored: made up for the move from the live counter, one for a
    /// permanent however many it has. It is only ever a candidate for battlefield to graveyard, so it never shares a list with a self entry or protection.</summary>
    public const int FinalityIndex = 60;
    /// <summary>TEST-ONLY ablation: a sacrifice ignores it. Never set by engine code.</summary>
    internal static bool TestFinalityIgnoresSacrifice { get; set; }
    private static readonly List<ReplacementEntry> NoEntries = new();

    /// <summary>The replacements the rules make up for one event: protection's prevention (702.16e), a finality counter's exile (122.1h). Read afresh wherever candidates are listed.</summary>
    internal static IReadOnlyList<ReplacementEntry> RulesEntries(GameEvent ev, GameState state, CardDatabase cards) => ev switch
    {
        DamageDealtEvent dd => ProtectionEntries(dd, state, cards),
        ObjectMovedZoneEvent { FromZone: Zone.Battlefield, NewObject.Zone: Zone.Graveyard } mv when state.Objects.TryGetValue(mv.OldObjectId, out var o) && NamedCounters.CountOf(o, Finality) > 0
            && !(TestFinalityIgnoresSacrifice && mv.Reason.Contains("sacrific", StringComparison.Ordinal)) => new List<ReplacementEntry> {
            new(-(o.Id * 64 + FinalityIndex + 1), o.Id, o.DefinitionId, "zoneChange", "self", "battlefield", "graveyard", "moveZone", 0, false, null, "exile",
                "indefinite", null, false, int.MaxValue, 0, EffectHooks.Ctl(o, state, cards, StoredCtl.Replacement)) },
        _ => NoEntries,
    };
    public const string Finality = "finality";

    public static (int OldObjectId, int AbilityIndex)? DecodeSelfEntryId(int id)
        => id >= 0 ? null : ((-id - 1) / 64, (-id - 1) % 64);

    private static ReplacementEntry Synth(int oldObjectId, int index, string defId, string node, int amount, int entersUnder)
        => new(-(oldObjectId * 64 + index + 1), oldObjectId, defId, DslVocabulary.EntryEvent, "self", null, null,
            node, amount, false, null, null, "indefinite", null, false, int.MaxValue, 0, entersUnder);

    /// <summary>0.3.38 (§2.2, INT-34): the players who are <paramref name="you"/>'s opponents now: every other player still in
    /// the game (102.2, 102.3; 800.4a: a player who left is no one's opponent). Ablation: count every starting player.</summary>
    public static int OpponentCount(int you, GameState state)
        => TestOpponentsCountStarting ? state.Players.Length - 1 : state.Players.Count(p => p.Index != you && p.IsAlive);
    public static bool TestOpponentsCountStarting;

    // ------------------------------------------------------------------ 0.3.38 (D71): entry choices and other-scope entries

    /// <summary>The answer meaning "none" (a "you may" declined): EntryChoiceResponse.Choice for AllowNone requests.</summary>
    public const string EntryChoiceNone = "none";

    private static string NameOf(string defId, CardDatabase cards) => cards.TryGet(defId, out var d) && d != null ? d.Name : defId;
    private static string Describe(string node) => node switch
    {
        "enterTapped" => "enters tapped", "enterUntapped" => "enters untapped", "enterWithCounters" => "enters with counters", _ => node,
    };

    /// <summary>The entry replacement ability an entry stands for: a stored other-scope entry names its index (DefIndex); a
    /// synthesised self entry encodes it in its id. Null for the lowered card-level flag.</summary>
    internal static ReplacementDef? EntryDefOf(ReplacementEntry e, CardDatabase cards)
    {
        if (!cards.TryGet(e.SourceDefId, out var def) || def?.Replacements == null) return null;
        int idx = e.DefIndex ?? (DecodeSelfEntryId(e.Id) is { } dec ? dec.AbilityIndex : -1);
        return idx >= 0 && idx < def.Replacements.Count && def.Replacements[idx].ReplacesEvent == DslVocabulary.EntryEvent ? def.Replacements[idx] : null;
    }

    /// <summary>0.3.38 (§2.4, 614.1d, 614.12): does an other-scope entry apply to the object a move would put onto the battlefield?
    /// Decided on the object as it would exist there: a hypothetical state with the object on the battlefield under the player it
    /// enters under, with the definition it will have (a copy chosen on entry, 616.1c), read through the characteristics view (I10,
    /// I21). Pure: the hypothetical state is never committed (I2, I4). "You" is the entry's controller. Ablation: decide on the
    /// object as it is before the move.</summary>
    internal static bool OtherEntryAffects(Selector affected, ReplacementEntry e, int controller, ObjectMovedZoneEvent mv, EntryContext entry,
        GameState state, CardDatabase cards)
    {
        GameObject o; GameState view;
        if ((entry.TestAblation & EntryContext.AblateOtherOnOldState) != 0)
        {
            if (!state.Objects.TryGetValue(mv.OldObjectId, out var old)) return false;
            o = old; view = state;
        }
        else
        {
            o = mv.NewObject with { DefinitionId = entry.DefinitionId, Zone = Zone.Battlefield, ControllerIndex = entry.EntersUnder };
            view = state with { Objects = state.Objects.SetItem(o.Id, o), Battlefield = state.Battlefield.Add(o.Id) };
        }
        int ctl = EffectHooks.Ctl(o, view, cards, StoredCtl.Conditions);
        var (types, subs) = EffectHooks.DerivedTypes(o, view, cards);
        var cand = new Candidate(CandidateKind.Permanent, o.Id, new CharView(ctl, types, subs.Select(SubtypeTable.Normalize).ToList(), SupersOf(o, view, cards), o.IsToken));
        return Selectors.Matches(affected, cand, new SelectorContext(e.SourceObjectId, controller));
    }

    private static string[] SupersOf(GameObject o, GameState state, CardDatabase cards)
    {
        bool leg = false, basic = false;
        if (EffectHooks.TryEffectiveDef(o, state, cards, out var od) && od != null) { leg = od.IsLegendary; basic = od.IsBasicLand; }
        return leg && basic ? new[] { "Basic", "Legendary" } : leg ? new[] { "Legendary" } : basic ? new[] { "Basic" } : Array.Empty<string>();
    }

    /// <summary>0.3.38 (§2.3): the cards in <paramref name="you"/>'s hand the reveal selector matches (printed characteristics, as
    /// for a library search; no layer reaches a hand), in hand order. The entering card is never one (it is moving).</summary>
    public static ImmutableArray<string> RevealOptions(Selector card, int movingOldId, int you, GameState state, CardDatabase cards)
    {
        var b = ImmutableArray.CreateBuilder<string>();
        if (you < 0 || you >= state.Players.Length) return b.ToImmutable();
        foreach (int id in state.Players[you].Hand)
        {
            if (id == movingOldId || !state.Objects.TryGetValue(id, out var o) || !cards.TryGet(o.DefinitionId, out var d) || d == null) continue;
            var sups = new List<string>();
            if (d.IsBasicLand) sups.Add("Basic");
            if (d.IsLegendary) sups.Add("Legendary");
            var view = new CharView(you, d.Types ?? new List<string>(), (d.Subtypes ?? new List<string>()).Select(SubtypeTable.Normalize).ToList(), sups, false, d.Name);
            if (Selectors.Matches(card, new Candidate(CandidateKind.Card, id, view), new SelectorContext(-1, you)))
                b.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return b.ToImmutable();
    }

    /// <summary>0.3.38 (§2.6): the options of "choose a creature type" (205.3m, SubtypeTable.Creature) or "choose a colour".</summary>
    public static ImmutableArray<string> ChooseOptions(string kind)
        => kind == "color" ? DslVocabulary.ChooseColors.ToImmutableArray() : SubtypeTable.Creature.ToImmutableArray();

    /// <summary>0.3.38 (§2.5, 707.5, 616.1c): the definition's "you may have this enter as a copy of [selector]" ability (the first;
    /// null when it has none).</summary>
    public static ReplacementDef? CopyEntryOf(CardDefinition def)
        => def.Replacements?.FirstOrDefault(r => r.ReplacesEvent == DslVocabulary.EntryEvent && r.Scope == "self" && r.InsteadNode == "enterAsCopy");

    /// <summary>0.3.38 (§2.5): the permanents an entering object may copy: every battlefield permanent the selector matches (any
    /// controller; a choice, not a target, so hexproof and shroud are irrelevant, 707.5), read through the characteristics view.</summary>
    public static ImmutableArray<string> CopyOptions(Selector of, int movingOldId, int you, GameState state, CardDatabase cards)
    {
        var b = ImmutableArray.CreateBuilder<string>();
        foreach (int id in state.Battlefield)
        {
            if (id == movingOldId || !state.Objects.TryGetValue(id, out var o)) continue;
            int ctl = EffectHooks.Ctl(o, state, cards, StoredCtl.Conditions);
            var (types, subs) = EffectHooks.DerivedTypes(o, state, cards);
            var cand = new Candidate(CandidateKind.Permanent, o.Id, new CharView(ctl, types, subs.Select(SubtypeTable.Normalize).ToList(), SupersOf(o, state, cards), o.IsToken));
            if (Selectors.Matches(of, cand, new SelectorContext(movingOldId, you))) b.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return b.ToImmutable();
    }

    /// <summary>INT-6 (`docs/cr/INTERPRETATIONS.md`, level 2: Wizards card rulings 2015-08-25 on the battle lands; CR 205.4c for
    /// "basic"): an entry's `unless` is evaluated on the state BEFORE the move, so the entering object never counts itself and
    /// objects entering at the same time are not counted. "You" is the player it enters under. The moving object's old id is
    /// excluded (a battlefield-to-battlefield move is a new object entering, 400.7).</summary>
    public static bool UnlessHolds(EntryCondition c, int movingOldId, int you, GameState state, CardDatabase cards)
    {
        switch (c.Kind)
        {
            case "any": return c.Of!.Any(x => UnlessHolds(x, movingOldId, you, state, cards));
            case "not": return !UnlessHolds(c.Of![0], movingOldId, you, state, cards);
            case "opponents": return OpponentCount(you, state) >= c.AtLeast; // 0.3.38 (§2.2): Spectator Seating
            case "controls":
            {
                int n = 0;
                foreach (var id in state.Battlefield)
                {
                    if (id == movingOldId || !state.Objects.TryGetValue(id, out var o)) continue;
                    int ctl = EffectHooks.Ctl(o, state, cards, StoredCtl.Conditions); // I23: "you control" is the derived controller
                    if (ctl != you) continue;
                    var (types, subs) = EffectHooks.DerivedTypes(o, state, cards);
                    bool leg = false, basic = false;
                    if (EffectHooks.TryEffectiveDef(o, state, cards, out var od) && od != null) { leg = od.IsLegendary; basic = od.IsBasicLand; }
                    var supers = leg && basic ? new[] { "Basic", "Legendary" } : leg ? new[] { "Legendary" } : basic ? new[] { "Basic" } : Array.Empty<string>();
                    var cand = new Candidate(CandidateKind.Permanent, o.Id, new CharView(ctl, types, subs.Select(SubtypeTable.Normalize).ToList(), supers, o.IsToken));
                    if (Selectors.Matches(c.Selector!, cand, new SelectorContext(movingOldId, you))) n++;
                }
                return n >= c.AtLeast;
            }
            default: throw new InvalidOperationException($"unless condition '{c.Kind}' has no behaviour (loader should have rejected the card)");
        }
    }

    /// <summary>616.1f: after the pass (or the player's ordered pass), the self entries that apply now and have not applied yet
    /// are applied, in presentation order. This is how an entry becomes newly applicable after an earlier effect in the chain
    /// redirected the object onto the battlefield (DECISIONS D42: their relative order is not offered as a choice).</summary>
    private static void ApplyRemainingSelfEntries(GameEvent ev, EntryContext? entry, ref GameEvent? cur, GameState state, CardDatabase cards,
        List<ReplacementApplication> applied, ImmutableArray<int>? excluded, int depth, ref ReplacementEmission? emission, EntryPass? ep = null)
    {
        if (cur is not ObjectMovedZoneEvent || ev is not ObjectMovedZoneEvent mv0 || entry == null) return;
        foreach (var e in SelfEntries(mv0, entry, state, cards))
        {
            if (cur == null) break;
            if (excluded?.Contains(e.Id) == true || applied.Any(a => a.Id == e.Id)) continue;
            TryApplyOne(e, entry.EntersUnder, ref cur, state, cards, applied, excluded, depth, ref emission, ep);
            if (ep?.Ask != null) return;
        }
    }

    /// <summary>0.3.38 (D41 amended, D71; ruling 41a321a Q1 and Q7): how a token enters (614.1c-d, 614.12, 707.5, 111.1). Its own
    /// self entries (printed, or copied for a token copy) and the stored other-scope entries that affect it apply through the
    /// same arm as a moving card (TryApplyOne), on a probe move that is never logged or committed. Token creation stays a sink
    /// (I19): no entry node emits an event, so nothing here can chain into another token, and no ReplacementAppliedEvent
    /// cites a TokenCreatedEvent; the result is carried by the token object itself (I4). Entry choices are not asked for a
    /// token (O-47): a reveal is taken as not made, a "choose" entry is left unchosen, and the entries apply in presentation
    /// order (own entries first) with no 616.1 order request.</summary>
    public static GameObject TokenEntering(GameObject token, GameState state, CardDatabase cards, bool ablateOwnEntries = false)
    {
        int tokCtl = EffectHooks.DerivedController(token, state, cards); // I23: as it would exist on the battlefield (614.12)
        var entry = new EntryContext(token.DefinitionId, tokCtl);
        var lk = new LastKnownInfo(token.DefinitionId, token.OwnerIndex, tokCtl, false, 0, 0, 0, 0, false, IsToken: true);
        var probe = new ObjectMovedZoneEvent(0, token.Id, token, Zone.Battlefield, null, "token enters", lk);
        var list = new List<ReplacementEntry>();
        if (!ablateOwnEntries)
            foreach (var e in SelfEntries(probe, entry, state, cards))
                if (e.InsteadNode != "choose") list.Add(e);
        foreach (var e in Active(state))
        {
            if (e.ReplacesEvent != DslVocabulary.EntryEvent || e.Scope != "other") continue;
            if (!GateHolds(e, state, cards) || !ControllerOf(e, state, cards, out int ctl)) continue;
            if (EntryDefOf(e, cards)?.Affected is { } aff && OtherEntryAffects(aff, e, ctl, probe, entry, state, cards)) list.Add(e);
        }
        GameEvent? cur = probe;
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        foreach (var e in list)
        {
            if (cur == null) break;
            int under = e.Scope == "other" && ControllerOf(e, state, cards, out int c2) ? c2 : tokCtl;
            var before = cur;
            var ep = new EntryPass(entry);
            TryApplyOne(e, under, ref cur, state, cards, applied, null, 0, ref emission, ep);
            if (ep.Ask != null)
            {
                cur = before; // the arm returned before changing anything
                if (!ep.Ask.AllowNone) continue;
                var ep2 = new EntryPass(entry with { Answers = ImmutableArray.Create(EntryChoiceNone) });
                TryApplyOne(e, under, ref cur, state, cards, applied, null, 0, ref emission, ep2);
                if (ep2.Ask != null) cur = before;
            }
        }
        return cur is ObjectMovedZoneEvent done ? done.NewObject : token;
    }

    /// <summary>616.1 candidates: the entries that would be CONSIDERED for the
    /// proposed event (same gate/controller/match/node conditions as one pass
    /// of Apply, including shield-remaining and proposed-amount guards for
    /// damage). Pure read of pre-commit state; commits nothing. The engine
    /// emits a ReplacementOrderRequest when this yields ≥2 (0/1 keep the
    /// synchronous fast path through Apply).</summary>
    public static List<ReplacementEntry> CandidatesFor(GameEvent proposed, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded = null, GameState? lookBack = null, EntryContext? entry = null, CommanderContext? cz = null, int? dealing = null)
    {
        var list = new List<ReplacementEntry>();
        foreach (var e in Active(state))
        {
            if (excluded?.Contains(e.Id) == true) continue; // 614.5: no second opportunity down-chain
            var es = EvalState(e, state, lookBack); // INT-3 (only a 704.3 batch member's move passes lookBack)
            if (!GateHolds(e, es, cards)) continue;
            if (!ControllerOf(e, es, cards, out int controller)) continue;
            switch (proposed)
            {
                case ObjectMovedZoneEvent omv when e.ReplacesEvent == DslVocabulary.EntryEvent:
                    // 0.3.38 (D71, §2.4): an other-scope entry ("creatures your opponents control enter tapped"), decided on the
                    // object as it would exist on the battlefield (614.12).
                    if (e.Scope == "other" && omv.NewObject.Zone == Zone.Battlefield && entry != null
                        && EntryDefOf(e, cards)?.Affected is { } aff && OtherEntryAffects(aff, e, controller, omv, entry, es, cards))
                        list.Add(e);
                    break;
                case ObjectMovedZoneEvent mv when MatchesZone(e, mv, controller, es, cards)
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
                    && MatchesDamageTarget(e, dd, controller, es, cards)
                    && ScopeDamage(e.Scope, e.DamageScope, e.SourceObjectId, dd, controller, es, cards)
                    && dd.Amount > 0
                    && SourcePasses(e, dd, controller, es, cards) // 609.7: every damage replacement reads its source filter
                    && (e.InsteadNode == "preventDamage" ? !CountsDown(e) || e.ShieldRemaining > 0
                        : e.InsteadNode == "draw" ? e.InsteadAmount >= 1
                        : e.InsteadNode == "gainLife" ? e.InsteadAmount >= 1 && !e.InsteadDoubles
                        : e.InsteadNode == "createToken" ? e.InsteadAmount >= 1 && e.InsteadTokenId != null
                        : e.InsteadNode == "addDamage" ? e.InsteadAmount >= 1
                        : e.InsteadNode == "redirectDamage" ? RedirectApplies(e, dd, es, cards, dealing)
                        : e.InsteadNode == "skip"):
                    list.Add(e);
                    break;
                case LifeChangedEvent lf when MatchesLife(e, lf, controller, es)
                    && (e.InsteadNode == "skip"
                        || (e.InsteadNode == "gainLife" && (e.InsteadAmount >= 1 || e.InsteadDoubles))):
                    list.Add(e);
                    break;
            }
        }
        // C1: the entering object's own entry modifications are candidates alongside the stored entries (616.1e: none is a
        // self-replacement effect, 614.15). Only when the move goes to the battlefield as proposed; one that becomes applicable
        // after a redirect is applied by the post-pass (616.1f).
        if (proposed is ObjectMovedZoneEvent pm && pm.NewObject.Zone == Zone.Battlefield)
            foreach (var e in SelfEntries(pm, entry, state, cards))
                if (excluded?.Contains(e.Id) != true && !CountsChosen(e, cards)) list.Add(e); // D103: it applies once the type is chosen (616.1f), so there is nothing to order
        // 0.3.36 (702.16e, walkthrough 2026-12-11 §3.4): protection's prevention, a rules-made candidate in the 616.1 set.
        // D113 (122.1h): a finality counter's exile, the same way.
        if (proposed is DamageDealtEvent or ObjectMovedZoneEvent)
            foreach (var e in RulesEntries(proposed, state, cards))
                if (excluded?.Contains(e.Id) != true) list.Add(e);
        // CZ part B (903.9b): the rules-made candidate, presented last; never excluded (an exception to 614.5). A self entry needs a
        // battlefield destination and 903.9b a hand or library, so the two never meet in one list.
        if (CommanderReturnApplies(proposed, state, cz, out int coid, out int cowner))
            list.Add(SynthCommanderReturn(coid, state.Objects[coid].DefinitionId, cowner));
        return list;
    }

    /// <summary>616.1 resume: the same single pass as Apply, but in the
    /// player's chosen order. Runs at resume time against live state; the
    /// skip/moveZone/preventDamage arms are byte-identical (TryApplyOne).</summary>
    public static ReplacementOutcome ApplyOrdered(GameEvent ev, IList<int> order, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded = null, int depth = 0, GameState? lookBack = null, EntryContext? entry = null, CommanderContext? cz = null)
    {
        var byId = new Dictionary<int, ReplacementEntry>();
        foreach (var e in Active(state)) byId[e.Id] = e;
        // C1: self entries are recomputed here, at resume, from the rebuilt event and live state (I18), never from the propose.
        bool defaultOrder = entry != null && (entry.TestAblation & EntryContext.AblateResumeDefaultOrder) != 0;
        if (ev is ObjectMovedZoneEvent emv && !defaultOrder)
            foreach (var e in SelfEntries(emv, entry, state, cards)) byId[e.Id] = e;
        foreach (var e in RulesEntries(ev, state, cards)) byId[e.Id] = e; // 0.3.36 (702.16e), D113 (122.1h): recomputed at resume (I18)
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        GameEvent? cur = ev;
        var czp = new CommanderPass();
        var ep = new EntryPass(entry); // 0.3.38 (D71)
        if (ev is ObjectMovedZoneEvent omv && entry != null && !defaultOrder)
            foreach (var e in Active(state)) // other-scope entries need the entry context to match (recomputed at resume, I18)
                if (e.ReplacesEvent == DslVocabulary.EntryEvent && e.Scope == "other") byId[e.Id] = e;
        foreach (int id in order)
        {
            if (cur == null) break;
            if (cz != null && IsCommanderReturnId(id))
            {
                // CZ part B (903.9b): its turn in the controller's order; the owner answers (INT-18).
                if (!OfferCommanderReturn(ref cur, state, cz, czp, applied)) return new ReplacementOutcome(null, applied, null, czp.Ask);
                continue;
            }
            if (excluded?.Contains(id) == true) continue; // defensive: validated pre-pass; exclusion wins
            if (!byId.TryGetValue(id, out var e)) continue; // stale id: validated earlier; defensive skip
            var es = EvalState(e, state, lookBack);
            if (!GateHolds(e, es, cards)) continue;
            if (!ControllerOf(e, es, cards, out int controller)) continue;
            TryApplyOne(e, controller, ref cur, es, cards, applied, excluded, depth, ref emission, ep);
            if (ep.Ask != null) return EntryStop(applied, ep);
        }
        ApplyRemainingSelfEntries(ev, entry, ref cur, state, cards, applied, excluded, depth, ref emission, ep);
        if (ep.Ask != null) return EntryStop(applied, ep);
        if (!CommanderPostPass(ref cur, state, cards, applied, excluded, depth, ref emission, cz, czp, lookBack))
            return new ReplacementOutcome(null, applied, null, czp.Ask);
        return AuraEntry(new ReplacementOutcome(cur, applied, emission, Revealed: ep.Revealed.Count == 0 ? null : ep.Revealed), state, cards, excluded, depth, lookBack, entry, ep);
    }

    /// <summary>One entry's application arm (shared by Apply and ApplyOrdered).</summary>
    private static void TryApplyOne(ReplacementEntry e, int controller, ref GameEvent? cur,
        GameState state, CardDatabase cards, List<ReplacementApplication> applied,
        ImmutableArray<int>? excluded, int depth, ref ReplacementEmission? emission, EntryPass? ep = null, int? dealing = null)
    {
        switch (cur)
        {
            case ObjectMovedZoneEvent emv when e.ReplacesEvent == DslVocabulary.EntryEvent:
            {
                // C1: a modification of how the object enters, never an emission (I19 untouched). CR 614.1c/614.1d; 122.6: an
                // object that enters with counters has them as it enters (on the move event itself, not put on afterwards).
                if (emv.NewObject.Zone != Zone.Battlefield) break;
                var rd = EntryDefOf(e, cards);
                if (e.Scope == "other")
                {
                    // 0.3.38 (D71, §2.4): decided on the object as it would exist on the battlefield, at its turn in the pass.
                    if (ep?.Entry == null || rd?.Affected == null || !OtherEntryAffects(rd.Affected, e, controller, emv, ep.Entry, state, cards)) break;
                }
                else if (e.SourceObjectId != emv.OldObjectId) break;
                if (rd?.RevealCard != null && ep?.Entry != null && (ep.Entry.TestAblation & EntryContext.AblateRevealNotAsked) == 0)
                {
                    // 0.3.38 (§2.3, 614.12a): "you may reveal a [card] from your hand; if you don't, [node]". Asked even when the
                    // object enters tapped anyway (ruling Q2); not asked with no card to reveal.
                    var opts = RevealOptions(rd.RevealCard, emv.OldObjectId, ep.Entry.EntersUnder, state, cards);
                    if (opts.Length > 0)
                    {
                        if (!ep.TryAnswer(out var ans))
                        {
                            ep.Ask = new EntryAsk(ep.Entry.EntersUnder, emv.OldObjectId, ep.Entry.DefinitionId, "reveal", opts, true,
                                $"As {NameOf(ep.Entry.DefinitionId, cards)} enters, you may reveal a card from your hand. If you don't, it {Describe(e.InsteadNode)} (614.12a).");
                            return;
                        }
                        if (ans != EntryChoiceNone && opts.Contains(ans))
                        {
                            ep.Revealed.Add(new EntryReveal(ep.Entry.EntersUnder, int.Parse(ans, System.Globalization.CultureInfo.InvariantCulture), emv.OldObjectId));
                            applied.Add(new ReplacementApplication(e.Id, "reveal", null, false,
                                $"replacement #{e.Id} ({e.SourceDefId}) not applied: card #{ans} revealed (614.12a)"));
                            break;
                        }
                    }
                }
                if (e.InsteadNode == "choose")
                {
                    // 0.3.38 (§2.6, 614.1c): "as this enters, choose a creature type / colour"; stored on the new object.
                    if (rd?.ChooseKind is not { } kind || ep?.Entry == null) break;
                    var opts = kind == "word" ? rd.ChooseWords ?? ImmutableArray<string>.Empty : ChooseOptions(kind);
                    if (!ep.TryAnswer(out var ans))
                    {
                        ep.Ask = new EntryAsk(ep.Entry.EntersUnder, emv.OldObjectId, ep.Entry.DefinitionId, kind, opts, false,
                            $"As {NameOf(ep.Entry.DefinitionId, cards)} enters, choose {(kind == "word" ? ChosenWords.Or(opts) : kind == "color" ? "a colour" : "a creature type")} (614.1c).");
                        return;
                    }
                    if (!opts.Contains(ans)) break; // validated at submit (I15); defensive
                    cur = emv with { NewObject = kind == "word" ? emv.NewObject with { ChosenWord = ans } : kind == "color" ? emv.NewObject with { ChosenColor = ans } : emv.NewObject with { ChosenType = ans } };
                    applied.Add(new ReplacementApplication(e.Id, "choose", null, false, $"replacement #{e.Id} ({e.SourceDefId}) chose {ans}"));
                    break;
                }
                // map: instead riot, keyword riot
                if (e.InsteadNode == Riot.Node)
                {
                    // D106 (702.136a, 614.12a): one instance, one choice of the player it enters under. The haste is made right after the move (CommitRiotHaste).
                    if (ep?.Entry == null) break;
                    if (!ep.TryAnswer(out var how))
                    {
                        ep.Ask = new EntryAsk(ep.Entry.EntersUnder, emv.OldObjectId, ep.Entry.DefinitionId, Riot.Node, Riot.Options, false,
                            $"{NameOf(ep.Entry.DefinitionId, cards)} enters with your choice of a +1/+1 counter or haste (riot, {Riot.Rule}).");
                        return;
                    }
                    if (how == Riot.Counter) cur = emv with { NewObject = emv.NewObject with { PlusOneCounters = Numbers.Add(emv.NewObject.PlusOneCounters, 1) } };
                    applied.Add(new ReplacementApplication(e.Id, how == Riot.Counter ? Riot.Node : Riot.HasteKind, null, false, $"replacement #{e.Id} ({e.SourceDefId}) riot: {how}"));
                    break;
                }
                // map: effect enterTapped, effect enterWithCounters
                if (e.InsteadNode == "enterTapped")
                    cur = emv with { NewObject = emv.NewObject with { Tapped = true } };
                else if (e.InsteadNode == "enterUntapped")
                    cur = emv with { NewObject = emv.NewObject with { Tapped = false } };
                else if (e.InsteadNode == "enterWithCounters" && (e.InsteadAmount >= 1 || rd?.InsteadCount != null))
                {
                    int n = EntryCounters(e, rd, emv, ep?.Entry?.EntersUnder ?? e.ControllerIndex, state, cards);
                    cur = emv with { NewObject = rd?.CounterKind is { } named ? NamedCounters.Set(emv.NewObject, named, Numbers.Add(NamedCounters.CountOf(emv.NewObject, named), n))
                        : emv.NewObject with { PlusOneCounters = Numbers.Add(emv.NewObject.PlusOneCounters, n) } };
                    applied.Add(new ReplacementApplication(e.Id, e.InsteadNode, null, false, $"replacement #{e.Id} ({e.SourceDefId}) {e.InsteadNode} {n}"));
                    break;
                }
                else break;
                applied.Add(new ReplacementApplication(e.Id, e.InsteadNode, null, false,
                    $"replacement #{e.Id} ({e.SourceDefId}) {e.InsteadNode}"));
                break;
            }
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
                        // 614.12: a permanent redirected onto the battlefield enters as its definition says (enters tapped,
                        // with counters): C1's self entries become applicable here and run in the post-pass (616.1f).
                        var nn = mv.NewObject with { Zone = dest };
                        cur = mv with { NewObject = nn, InsertLibraryTop = dest == Zone.Library && toTop, LibraryBeneath = null };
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
                    && ScopeDamage(e.Scope, e.DamageScope, e.SourceObjectId, dd, controller, state, cards):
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
                    if (e.InsteadNode == "addDamage" && e.InsteadAmount >= 1)
                    {
                        // 0.3.42 (D76, Torbran, 616.1/120.4b): "deals that much damage plus N instead". Re-checked at its turn: a fully
                        // prevented event no longer meets it (ruling 2019-10-04); the NoRecheck ablation skips that check.
                        if (dd.Amount <= 0 && (TestDamageAblation & DamageAblation.NoRecheck) == 0) break;
                        if (!SourcePasses(e, dd, controller, state, cards)) break;
                        int amt = Numbers.Add(dd.Amount, e.InsteadAmount);
                        cur = dd with { Amount = amt, LifeGained = dd.LifeGained > 0 ? amt : 0 }; // lifelink: damage dealt (702.15b)
                        applied.Add(new ReplacementApplication(e.Id, "addDamage", null, false,
                            $"replacement #{e.Id} ({e.SourceDefId}) added {e.InsteadAmount} damage ({amt})"));
                        break;
                    }
                    if (e.InsteadNode == "redirectDamage")
                    {
                        // 0.3.42 (D76, Opal-Eye, 614.9/609.7a): the chosen source's damage is dealt to the redirect's creature instead;
                        // it does nothing (and is not used) when that creature is gone or no longer a creature.
                        if (!RedirectApplies(e, dd, state, cards, dealing)) break;
                        int to = e.RedirectTo!.Value;
                        cur = dd with { RecipientPlayerIndex = null, RecipientObjectId = to, CommanderKey = null };
                        applied.Add(new ReplacementApplication(e.Id, "redirectDamage", null, dealing == null,
                            $"replacement #{e.Id} ({e.SourceDefId}) redirected {dd.Amount} damage to #{to}", dealing));
                        break;
                    }
                    if (e.InsteadNode != "preventDamage") break; // cross-kind only above; anything else does not apply
                    // 0.3.31 (ruling 767b7d2 change 1): one rule, whether it wears out depends on where it came from. A
                    // shield made by a resolving spell counts down and retires at 0 (615.7); a static ability's prevention
                    // prevents up to its amount in EACH applicable event, separately (615.10), and is never counted or
                    // exhausted. "all" is the amount word of the same rule: the whole event, never counted (615.1a, 615.6).
                    bool counts = CountsDown(e);
                    if (counts && e.ShieldRemaining <= 0) break; // exhausted shields retire on exhaustion; never apply empty
                    int cap = e.PreventAll ? dd.Amount : counts ? e.ShieldRemaining : e.InsteadAmount;
                    int prevented = Math.Min(dd.Amount, cap);
                    if (prevented <= 0) break; // event already fully prevented: no-op, shield untouched, no application
                    int left = Numbers.Subtract(dd.Amount, prevented);
                    int gained = dd.LifeGained > 0 ? left : 0; // lifelink tracks damage actually dealt (702.15b)
                    cur = dd with { Amount = left, LifeGained = gained };
                    if (counts)
                    {
                        int remain = Numbers.Subtract(e.ShieldRemaining, prevented);
                        bool exhausted = remain <= 0;
                        applied.Add(new ReplacementApplication(e.Id, "preventDamage", remain, exhausted,
                            $"replacement #{e.Id} ({e.SourceDefId}) prevented {prevented} damage ({remain} shield left)"));
                    }
                    else
                    {
                        bool ablExhaust = e.PreventAll && (TestPreventAblation & PreventAblation.ExhaustsLikeShield) != 0; // ablation only
                        applied.Add(new ReplacementApplication(e.Id, "preventDamage", null, ablExhaust,
                            $"replacement #{e.Id} ({e.SourceDefId}) prevented {prevented} damage{(e.PreventAll ? " (all)" : "")}"));
                    }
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
                        int gain = Numbers.Subtract(lf.NewLife, state.Players[lf.PlayerIndex].Life);
                        int sub = e.InsteadDoubles ? Numbers.Times(2, gain) : e.InsteadAmount;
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
        foreach (var a in applied) if (!IsCommanderReturnId(a.Id)) set.Add(a.Id); // 903.9b: never in the exclusion set (614.5 exception)
        return set.ToImmutableArray();
    }

    /// <summary>INT-3 (`docs/cr/INTERPRETATIONS.md`, D1 Part C): a replacement effect applies to an event if it exists
    /// immediately before the event, even when its source leaves in that same event. For a member's move inside a 704.3
    /// batch the engine passes S0 as lookBack: an entry that existed at S0 is judged there (its source's controller and
    /// zone, its gate, the moving object's characteristics), so a source that already left earlier in the batch still
    /// applies. The entry itself (and its remaining count) is the live one. Entries created after S0 are judged live.</summary>
    private static GameState EvalState(ReplacementEntry e, GameState state, GameState? lookBack)
        => lookBack != null && lookBack.ReplacementEffects.Any(x => x.Id == e.Id) ? lookBack : state;

    private static List<ReplacementEntry> Active(GameState state)
        => state.ReplacementEffects.OrderBy(e => e.Timestamp).ThenBy(e => e.Id).ToList();

    /// <summary>Spell-anchored entries (0.2.12) carry an explicit controller
    /// snapshot: the granting spell leaves the stack during its own tail
    /// (or ceases entirely, for copies), so there is no battlefield source to
    /// read. This is the single choke point every scope check (MatchesZone
    /// scope, ScopePlayer, MatchesDamageTarget/ScopeDamage, MatchesLife
    /// scope, GateHolds/WhileHolds) already takes its controller from — the
    /// snapshot feeds all of them uniformly by construction.</summary>
    private static bool ControllerOf(ReplacementEntry e, GameState state, CardDatabase cards, out int controller)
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
        controller = EffectHooks.Ctl(src, state, cards, StoredCtl.Replacement); // I23: a stolen source's replacement is the thief's (614)
        return true;
    }

    /// <summary>0.3.31 TEST-ONLY ablations (ruling 767b7d2): GateIgnoresTurn (the `turn` gate always holds), WhoseOpponent (`you`
    /// read as `opponent` and back), ExhaustsLikeShield (an "all" entry retires after its first application), StaticCountsDown
    /// (a static's finite prevention is counted down like a spell's shield: the pre-0.3.31 behaviour, 615.10 broken). Never set
    /// by engine code; the runner's StaticGuard fails any test that leaves one set.</summary>
    [Flags] internal enum PreventAblation { None = 0, GateIgnoresTurn = 1, WhoseOpponent = 2, ExhaustsLikeShield = 4, StaticCountsDown = 8 }
    internal static PreventAblation TestPreventAblation { get; set; }

    /// <summary>0.3.31 (615.7 vs 615.10): a preventDamage entry is counted down (a shield) only when a resolving spell or
    /// ability created it (`CreateSpellShields`: the entry carries its explicit controller, ControllerIndex &gt;= 0) and its
    /// amount is a number. A permanent's replacement ability (`DetectReplacementEntry`, ControllerIndex -1), whatever its
    /// duration, applies separately to each event; "all" is never counted.</summary>
    internal static bool CountsDown(ReplacementEntry e)
        => !e.PreventAll && (e.ControllerIndex >= 0 || (TestPreventAblation & PreventAblation.StaticCountsDown) != 0);

    /// <summary>The replacement gate's `turn` reading (ruling 767b7d2 change 6), with the test ablations.</summary>
    internal static bool TurnGate(string whose, int controller, GameState state)
    {
        if ((TestPreventAblation & PreventAblation.GateIgnoresTurn) != 0) return true;
        if ((TestPreventAblation & PreventAblation.WhoseOpponent) != 0) whose = whose == "you" ? "opponent" : "you";
        return EffectHooks.TurnHolds(whose, controller, state);
    }

    private static bool GateHolds(ReplacementEntry e, GameState state, CardDatabase cards)
    {
        if (e.Duration == "asLongAs")
        {
            if (!ControllerOf(e, state, cards, out int controller)) return false;
            if (!EffectHooks.ReplacementHolds(e, controller, state, cards)) return false;
            // 0.3.42 (v0.28, D76): `controls` with a selector (Worship), read now through the shared condition evaluator (INT-6's).
            return DefOf(e, cards)?.WhileCond is not { } wc || UnlessHolds(wc, -1, controller, state, cards);
        }
        return true; // indefinite | whileSourceRemains | untilEndOfTurn read true until retired/expired
    }

    /// <summary>0.3.42: the replacement ability a stored entry stands for (DefIndex; set when the ability carries fields the entry
    /// does not copy: an entry modification, a damage source filter, a `controls` gate). Null otherwise.</summary>
    internal static ReplacementDef? DefOf(ReplacementEntry e, CardDatabase cards)
        => e.DefIndex is int i && cards.TryGet(e.SourceDefId, out var def) && def?.Replacements != null && i >= 0 && i < def.Replacements.Count
            ? def.Replacements[i] : null;

    // ------------------------------------------------------------------ 0.3.42 (D76): damage stages, O-26 step loop

    /// <summary>TEST-ONLY ablations (walkthrough §1.5). NoRecheck: a staged order is followed without re-checking each entry
    /// (Torbran still adds after a full prevention). NoReask: no new order is asked after a redirect (the new candidate is never
    /// offered). WorshipAsAmount: the life floor lowers the damage instead of the life loss. NoRedirectGate: 614.9 ignored.</summary>
    [Flags] internal enum DamageAblation { None = 0, NoRecheck = 1, NoReask = 2, WorshipAsAmount = 4, NoRedirectGate = 8 }
    internal static DamageAblation TestDamageAblation { get; set; }

    /// <summary>The damage source as a selector reads it (I21): the event's source controller (I23, stated by the engine), its
    /// types through the view and its colours (live, or the last known ones the event carries: D100).</summary>
    private static IReadOnlyList<string> DamageSourceColors(DamageDealtEvent dd, GameState state, CardDatabase cards)
        => dd.GoneColors is { } gone ? gone : EffectHooks.SourceColors(dd.SourceObjectId, state, cards);
    private static CharView DamageSourceView(DamageDealtEvent dd, GameState state, CardDatabase cards)
    {
        IReadOnlyList<string> types = Array.Empty<string>();
        if (state.Objects.TryGetValue(dd.SourceObjectId, out var o)) types = EffectHooks.DerivedTypes(o, state, cards).types;
        return new CharView(dd.SourceController, types, Colors: DamageSourceColors(dd, state, cards));
    }

    /// <summary>A damage replacement's source filter (`replaces.source`): null passes everything.</summary>
    private static bool SourcePasses(ReplacementEntry e, DamageDealtEvent dd, int controller, GameState state, CardDatabase cards)
    {
        if (e.SourceColor is { } colour && DamageSourceView(dd, state, cards).Colors?.Contains(colour) != true) return false; // D101
        var sel = DefOf(e, cards)?.Source;
        if (sel == null) return true;
        return Selectors.Matches(sel, new Candidate(CandidateKind.Permanent, dd.SourceObjectId, DamageSourceView(dd, state, cards)),
            new SelectorContext(e.SourceObjectId, controller));
    }

    /// <summary>Opal-Eye's redirect applies to this damage event: its source is the chosen object (400.7: a new object is another
    /// source), the creature it redirects to is still a creature on the battlefield (614.9), the event deals damage, and the
    /// redirect is unused or was used in this same simultaneous dealing (Q1: every event of that source in one dealing).</summary>
    private static bool RedirectApplies(ReplacementEntry e, DamageDealtEvent dd, GameState state, CardDatabase cards, int? dealing)
    {
        if (e.SourceObjectFilter is not int src || e.RedirectTo is not int to) return false;
        if (dd.SourceObjectId != src || dd.Amount <= 0) return false;
        if (e.ConsumedDealing is int used && used != dealing) return false;
        if (dd.RecipientObjectId == to) return false; // already dealt to it
        if ((TestDamageAblation & DamageAblation.NoRedirectGate) != 0) return true;
        return state.Objects.TryGetValue(to, out var o) && o.Zone == Zone.Battlefield && EffectHooks.IsCreatureDerived(o, state, cards);
    }

    /// <summary>0.3.42 (D76, O-26, walkthrough §1.5; 616.1, 616.1e, 616.2): the replacement pass of one damage event, one application
    /// at a time (StepLoop), then the result stage (120.4c, Worship). Pure: reads state, never mutates (I4); the engine commits.</summary>
    public static ReplacementOutcome DamageSteps(DamageDealtEvent ev, ImmutableArray<DamageOrder> orders, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded, int depth, GameState? lookBack, int? dealing)
    {
        var r = StepLoop(ev, orders, state, cards, excluded, depth, lookBack, dealing,
            (TestDamageAblation & DamageAblation.NoRecheck) != 0, (TestDamageAblation & DamageAblation.NoReask) != 0);
        if (r.OrderAsk != null) return r;
        var cur = r.Event;
        if (cur is DamageDealtEvent fin) cur = Planeswalkers.Results(fin.RecipientPlayerIndex == null ? fin : (DamageDealtEvent)LifeFloorStage(fin, state, cards, r.Applied, excluded), state, cards); // D107 (120.4c)
        return r with { Event = cur };
    }

    /// <summary>TEST-ONLY ablations of the 0.3.44 step loop for draws, life changes and moves (D79). NoRecheck: the first set is
    /// followed, each pick applied to the event as first proposed (a stale entry still applies). NoReask: later steps offer only
    /// entries of the first set (a newly applicable one, 616.2, is never offered).</summary>
    [Flags] internal enum StepAblation { None = 0, NoRecheck = 1, NoReask = 2 }
    internal static StepAblation TestStepAblation { get; set; }

    /// <summary>0.3.44 (D79, O-26 closed; 616.1, 616.1e, 616.1f, 616.2): the replacement pass of one draw, life change or move that is
    /// not an entry and has no 903.9b context, one application at a time (StepLoop). A move redirected onto the battlefield stops the
    /// loop there (its entry modifications are not applied, as before 0.3.44: a declared limit). Pure (I4).</summary>
    public static ReplacementOutcome Steps(GameEvent ev, ImmutableArray<DamageOrder> orders, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded, int depth, GameState? lookBack)
        => StepLoop(ev, orders, state, cards, excluded, depth, lookBack, null,
            (TestStepAblation & StepAblation.NoRecheck) != 0, (TestStepAblation & StepAblation.NoReask) != 0);

    /// <summary>The step loop (D76, generalized in D79). Each step recomputes the applicable entries from the event as it now stands
    /// (614.5: one applied to it is never one again). None: done. One: applied (616.1e). Two or more: the affected player's staged
    /// order is used while it covers the set and that player is still the affected one; else the next staged order; else nothing is
    /// committed and an order is asked (OrderAsk). The loop ends when the event is dropped or substituted (skip, instead), or becomes
    /// another kind of event or a move onto the battlefield.</summary>
    private static ReplacementOutcome StepLoop(GameEvent ev, ImmutableArray<DamageOrder> orders, GameState state, CardDatabase cards,
        ImmutableArray<int>? excluded, int depth, GameState? lookBack, int? dealing, bool noRecheck, bool noReask)
    {
        var applied = new List<ReplacementApplication>();
        ReplacementEmission? emission = null;
        GameEvent? cur = ev;
        var passed = new HashSet<int>(); // picked but no longer applicable at its turn (defensive: the candidate check agrees)
        int k = 0;
        List<ReplacementEntry>? first = null;
        bool damage = ev is DamageDealtEvent;
        for (int guard = 0; guard < 256; guard++)
        {
            if (cur == null || cur.GetType() != ev.GetType()) break;
            if (cur is ObjectMovedZoneEvent cmv && cmv.NewObject.Zone == Zone.Battlefield && ev is ObjectMovedZoneEvent omv0
                && omv0.NewObject.Zone != Zone.Battlefield) break;
            var ex = new HashSet<int>(passed);
            if (excluded.HasValue) ex.UnionWith(excluded.Value);
            foreach (var a in applied) ex.Add(a.Id);
            List<ReplacementEntry> cands;
            if (noRecheck && first != null) cands = first.Where(c => !ex.Contains(c.Id)).ToList();
            else
            {
                cands = CandidatesFor(cur, state, cards, ex.ToImmutableArray(), lookBack, null, null, dealing);
                if (noReask && first != null && !damage) cands = cands.Where(c => first.Any(f => f.Id == c.Id)).ToList();
            }
            first ??= cands;
            if (cands.Count == 0) break;
            ReplacementEntry pick;
            if (cands.Count == 1) pick = cands[0];
            else
            {
                int affected = ReplacementOrderSupport.AffectedPlayerOf(cur, state, cards);
                var ids = new HashSet<int>(cands.Select(c => c.Id));
                ReplacementEntry? chosen = null;
                while (k < orders.Length)
                {
                    var o = orders[k];
                    bool covers = ids.All(o.Ids.Contains) && o.Affected == affected;
                    if (covers || (noReask && o.Ids.Any(ids.Contains)))
                    {
                        int id = o.Ids.First(ids.Contains);
                        chosen = cands.First(c => c.Id == id);
                        break;
                    }
                    k++;
                }
                if (chosen == null) return new ReplacementOutcome(null, applied, null, OrderAsk: new OrderAsk(affected, cands.Select(c => c.Id).ToImmutableArray()));
                pick = chosen;
            }
            int before = applied.Count;
            var es = pick.Id < 0 ? state : EvalState(pick, state, lookBack);
            int controller = pick.Id < 0 ? pick.ControllerIndex : (ControllerOf(pick, es, cards, out int c0) ? c0 : -1);
            if (controller < 0) { passed.Add(pick.Id); continue; }
            if (noRecheck && !damage && applied.Count > 0)
            {
                // the ablation: the pick is applied to the event as first proposed, its result taking the place of the current one
                GameEvent? stale = ev;
                TryApplyOne(pick, controller, ref stale, es, cards, applied, excluded, depth, ref emission, null, dealing);
                if (applied.Count != before) cur = stale; else passed.Add(pick.Id);
                continue;
            }
            TryApplyOne(pick, controller, ref cur, es, cards, applied, excluded, depth, ref emission, null, dealing);
            if (applied.Count == before) passed.Add(pick.Id);
        }
        return new ReplacementOutcome(cur, applied, emission);
    }

    /// <summary>0.3.42 (D76, 120.4c; Worship ruling 2004-10-04): the result stage. Damage that would reduce a player's life below a
    /// `lifeFloor` entry's floor reduces it to the floor instead: the event's LifeLoss says so; Amount stays the damage dealt. A life
    /// already below the floor is left unchanged (Q2, declared approximation). Never a 616.1 candidate. The first entry that applies
    /// is applied; after it the life no longer goes below the floor.</summary>
    private static GameEvent LifeFloorStage(DamageDealtEvent dd, GameState state, CardDatabase cards, List<ReplacementApplication> applied,
        ImmutableArray<int>? excluded)
    {
        if (dd.Amount <= 0 || dd.RecipientPlayerIndex is not int p || p < 0 || p >= state.Players.Length) return dd;
        foreach (var e in Active(state))
        {
            if (e.InsteadNode != "lifeFloor" || e.ReplacesEvent != "damage" || excluded?.Contains(e.Id) == true) continue;
            if (!GateHolds(e, state, cards) || !ControllerOf(e, state, cards, out int controller) || controller != p || !SourcePasses(e, dd, controller, state, cards)) continue;
            int life = state.Players[p].Life, floor = e.InsteadAmount;
            int loss = dd.LifeLoss ?? dd.Amount;
            if (Numbers.Subtract(life, loss) >= floor) continue;
            int newLoss = life >= floor ? Numbers.Subtract(life, floor) : 0;
            applied.Add(new ReplacementApplication(e.Id, "lifeFloor", null, false,
                $"replacement #{e.Id} ({e.SourceDefId}) left {floor} life ({dd.Amount} damage dealt, {newLoss} life lost)"));
            if ((TestDamageAblation & DamageAblation.WorshipAsAmount) != 0)
                return dd with { Amount = newLoss, LifeGained = dd.LifeGained > 0 ? newLoss : 0 };
            return dd with { LifeLoss = newLoss };
        }
        return dd;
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
            "you" => EffectHooks.Ctl(obj, state, cards, StoredCtl.Replacement) == controller, // I23
            "self" => mv.OldObjectId == e.SourceObjectId,
            _ => false,
        };
    }

    private static bool ScopeDamage(string scope, string damageScope, int sourceObjectId, DamageDealtEvent dd, int controller, GameState state, CardDatabase cards)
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
                || (dd.RecipientObjectId.HasValue && state.Objects.TryGetValue(dd.RecipientObjectId.Value, out var o) && EffectHooks.Ctl(o, state, cards, StoredCtl.Replacement) == controller
                    && !Planeswalkers.OutsideYou(o, state, cards)), // I23; D107 (306.7: damage to a planeswalker isn't damage to you)
            // self = damage to the source object itself (Fog Bank shape).
            "self" => dd.RecipientObjectId == sourceObjectId,
            _ => false,
        };
    }

    /// <summary>InsteadTarget of "you and [group]" (615.1a): the entry's controller, or a permanent its RecipientSelector matches now.</summary>
    internal const string YouAndGroup = "youAndGroup";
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
                || (!playerHit && state.Objects.TryGetValue(recipObj, out var oo) && IsOpponent(EffectHooks.Ctl(oo, state, cards, StoredCtl.Replacement), controller, state)), // I23
            "eachPlayer" => playerHit,
            YouAndGroup => playerHit ? recipPlayer == controller : e.RecipientSelector != null && state.Objects.TryGetValue(recipObj, out var gr)
                && Selectors.Matches(EffectHooks.ParseSelectorCached(e.RecipientSelector), Amounts.PermanentCandidate(gr, state, cards), new SelectorContext(e.SourceObjectId, controller)),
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
