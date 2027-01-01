using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MtgEngine;

/// <summary>D122 (I10, I25): which tokens on a big battlefield are the same, so that an answer is worked out once for all of them. Every token stays its own object
/// with its own id; this index sits beside the state, never in it or in the log, and changes speed only. It holds stored facts (what the state's records
/// say), never a worked-out answer, so it may be carried from one state to the next: <see cref="Carry"/> moves only what the event touched, and an
/// event it doesn't know leaves the next state without an index, which is then built anew when asked for. A permanent that anything names (a target, a
/// blocker, a host, the source of an effect on others) is alone, and so is every permanent that isn't a token: being alone is always right, only slower.
/// Finished before it is shared (two threads may read one state).</summary>
internal sealed class TokenGroups
{
    /// <summary>Boards with fewer tokens than this have no index: every reader then walks the battlefield as before.</summary>
    private const int FewestTokens = 24, FewestPermanents = 200;
    /// <summary>TEST-ONLY: another number of tokens from which boards are grouped (int.MaxValue: never, with the code as it was before groups).</summary>
    internal static int? TestFewest { get; set { field = value; EffectHooks.AnewAfter(0); Table.Clear(); _lastCounted = null; } }
    /// <summary>TEST-ONLY: no groups and none of the lists beside them: every answer is worked out by itself, as before D122.</summary>
    internal static bool TestAsBefore => TestFewest == int.MaxValue;
    /// <summary>TEST-ONLY ablations: one thing left out of what makes two tokens the same.</summary>
    [Flags] internal enum Ablation { None = 0, Tapped = 1, Damage = 2, Copy = 4, Attacked = 8, Target = 16, Affected = 32, FirstStrikers = 64, Own = 128 }
    internal static Ablation TestAblation { get; set { field = value; EffectHooks.AnewAfter(0); Table.Clear(); } }
    private static bool Off(Ablation a) => (TestAblation & a) != 0;
    /// <summary>TEST-ONLY: how many layer answers came from a group's other member.</summary>
    internal static long TestShared;
    /// <summary>TEST-ONLY: how many permanents the loops here were given to look at.</summary>
    internal static long TestLooked;
    private static ImmutableArray<int> Whole(GameState s) { TestLooked += s.Battlefield.Length; return s.Battlefield; }
    private static ImmutableArray<int> List(int[] ids) { TestLooked += ids.Length; return ImmutableCollectionsMarshal.AsImmutableArray(ids); }

    private static readonly ConditionalWeakTable<GameState, TokenGroups> Table = new();
    [ThreadStatic] private static int[]? _lastCounted; [ThreadStatic] private static bool _lastWorth;

    // ---- what the state's records say about ids, each part kept while its records stay ----
    private sealed class Facts
    {
        public required HashSet<int> Named;                              // ids that anything but an effect names
        public required HashSet<int> Hosts;                              // ids something on the battlefield is attached to
        public required Dictionary<int, int>? Affected;                  // id -> a number for the set of resolved effects that hold it (611.2c)
        public required EffectFacts Effects;
        public required int[] SharedTimes;                               // the effective timestamps of the effects that reach others, ascending (613.7)
        public required GameState State;                                 // combat and copies are read from it
        public Facts With(GameState s, HashSet<int> named) => new() { Named = named, Hosts = Hosts, Affected = Affected, Effects = Effects, SharedTimes = SharedTimes, State = s };
    }
    private readonly Facts _facts;
    private readonly ImmutableDictionary<Key, ImmutableSortedSet<int>> _groups;
    private readonly ImmutableSortedSet<int> _alone;
    private TokenGroup[]? _each;
    private Dictionary<int, int[]>? _attached;
    private int[]? _honed, _costers;
    private TokenGroups(Facts f, ImmutableDictionary<Key, ImmutableSortedSet<int>> groups, ImmutableSortedSet<int> alone) { _facts = f; _groups = groups; _alone = alone; }

    /// <summary>What two tokens of a group have in common: the whole record but its id, what it copies (707.2), its place in combat (506.4, 509.1h, 510.4), the resolved
    /// effects that hold it (611.2c) and its own effects on itself with their place among the timestamps (613.7d).</summary>
    private sealed record Key(GameObject Body, string? Copy, (int Player, int? Walker, bool Removed, bool Struck, bool Blocked)? Place, int Affected, string? Own)
    {
        public bool Equals(Key? o) => o != null && Affected == o.Affected && Place == o.Place && Body.Equals(o.Body) && Copy == o.Copy && Own == o.Own;
        public override int GetHashCode() => HashCode.Combine(Body.DefinitionId, Body.Tapped, Body.PlusOneCounters, Body.Damage, Body.EnteredTurnNumber, Place, HashCode.Combine(Affected, Body.AttackedTurn, Own));
    }

    /// <summary>The key of a battlefield object, or null: it is alone.</summary>
    private static Key? KeyOf(GameObject o, Facts f)
    {
        if (!o.IsToken || EffectHooks.HostOf(o, f.State) != null || o.Counters != null || o.Zone != Zone.Battlefield) return null;
        if (f.Named.Contains(o.Id) || f.Hosts.Contains(o.Id) || f.Effects.SourcesOfShared.Contains(o.Id)) return null;
        string? own = null;
        if (!f.Effects.Own.IsEmpty && f.Effects.Own.TryGetValue(o.Id, out var mine) && !Off(Ablation.Own))
        {
            var sb = new System.Text.StringBuilder();
            foreach (var e in mine)
            {
                int at = Array.BinarySearch(f.SharedTimes, e.Timestamp); // not attached: its effects keep their own timestamp (613.7e)
                if (at >= 0) return null;
                sb.Append(~at).Append('@').Append(EffectFacts.Content(e)).Append('\n');
            }
            own = sb.ToString();
        }
        (int, int?, bool, bool, bool)? place = null;
        if (f.State.Combat is { } c)
        {
            bool struck = c.FirstStepStrikers?.Contains(o.Id) == true && !Off(Ablation.FirstStrikers), gone = c.RemovedFromCombat.Contains(o.Id);
            if (AttackerIn(c, o.Id) is { } a) place = Off(Ablation.Attacked) ? (0, null, gone, struck, a.WasBlocked) : (a.DefenderPlayerIndex, a.PlaneswalkerId, a.RemovedFromCombat || gone, struck, a.WasBlocked);
            else if (struck || gone) place = (-1, null, gone, struck, false);
        }
        var body = o with { Id = 0 };
        if (Off(Ablation.Tapped)) body = body with { Tapped = false };
        if (Off(Ablation.Damage)) body = body with { Damage = 0 };
        return new Key(body, Off(Ablation.Copy) ? null : EffectHooks.CopyEntryFor(o, f.State) is { } copy ? EffectFacts.Content(copy) : null, place,
            f.Affected != null && f.Affected.TryGetValue(o.Id, out int n) && !Off(Ablation.Affected) ? n : 0, own);
    }

    /// <summary>Every id that a record of the state names in a way that sets the token apart, but for the effects (EffectFacts) and what is attached (Hosts).
    /// TokenGroupTests lists every member of the state's records that holds an id and says why one is not here.</summary>
    private static HashSet<int> NamedIn(GameState s)
    {
        var h = new HashSet<int>();
        void All(ImmutableArray<Target> ts) { if (!ts.IsDefaultOrEmpty) foreach (var t in ts) if (t.Type == TargetType.Permanent) h.Add(t.Id); }
        if (!Off(Ablation.Target))
            foreach (var it in s.Stack) // 115.1
            {
                All(it.Targets);
                if (it.Choices is { } ch) { if (ch.ModeTargets is { } by) foreach (var ts in by) All(ts); if (ch.Sneak?.PlaneswalkerId is int w) h.Add(w); }
            }
        foreach (var r in s.ReplacementEffects) { h.Add(r.SourceObjectId); if (r.SourceObjectFilter is int a) h.Add(a); if (r.RedirectTo is int b) h.Add(b); } // 609.7a, 614.9
        if (s.Combat is { } c)
        {
            foreach (var b in c.Blockers) { h.Add(b.BlockerId); h.Add(b.AttackerId); }
            foreach (var o in c.BlockerOrders) { h.Add(o.AttackerId); foreach (int id in o.OrderedBlockerIds) h.Add(id); }
            foreach (var a in c.Attackers) if (a.PlaneswalkerId is int w) h.Add(w);
        }
        if (s.BlockRequirements != null) foreach (var b in s.BlockRequirements) { h.Add(b.BlockerId); h.Add(b.AttackerId); }
        if (s.BlockAllRequirements != null) foreach (var b in s.BlockAllRequirements) h.Add(b.AttackerId);
        if (s.ActivationsThisTurn != null) foreach (var a in s.ActivationsThisTurn) h.Add(a.ObjectId);
        if (s.ExileLinks != null) foreach (var l in s.ExileLinks) h.Add(l.SourceObjectId);
        return h;
    }

    // ---- making and carrying ----
    private static bool Worth(GameState s)
    {
        int few = TestFewest ?? FewestTokens;
        if (s.Battlefield.Length < few) return false;
        var ids = ImmutableCollectionsMarshal.AsArray(s.Battlefield)!;
        if (ReferenceEquals(ids, _lastCounted)) return _lastWorth;
        int tokens = 0; bool ascending = true; // a board that isn't in id order is not grouped: the readers put things back in battlefield order by id
        for (int i = 0; i < ids.Length; i++) { if (i > 0 && ids[i] <= ids[i - 1]) ascending = false; if (s.Objects.TryGetValue(ids[i], out var o) && o.IsToken) tokens++; }
        _lastWorth = ascending && (tokens >= few || TestFewest == null && ids.Length >= FewestPermanents); _lastCounted = ids;
        return _lastWorth;
    }
    /// <summary>The state's index, or null: too few tokens to be worth one.</summary>
    public static TokenGroups? Of(GameState s)
    {
        if (!Worth(s)) return null;
        if (Table.TryGetValue(s, out var x)) return x;
        x = Build(s); Table.AddOrUpdate(s, x);
        return x;
    }
    internal static TokenGroups Build(GameState s)
    {
        var hosts = new HashSet<int>();
        foreach (int id in s.Battlefield) if (s.Objects.TryGetValue(id, out var o) && EffectHooks.HostOf(o, s) is { } h) hosts.Add(h.Id);
        Dictionary<int, int>? affected = null; Dictionary<(int, int), int>? sets = null;
        foreach (var e in s.ContinuousEffects)
            if (e.AffectedIds is { IsDefaultOrEmpty: false } ids)
            {
                affected ??= new(); sets ??= new();
                foreach (int id in ids)
                {
                    var set = (affected.GetValueOrDefault(id), e.Id);
                    if (!sets.TryGetValue(set, out int n)) sets[set] = n = sets.Count + 1;
                    affected[id] = n;
                }
            }
        var effects = EffectFacts.Of(s);
        var f = new Facts { Named = NamedIn(s), Hosts = hosts, Affected = affected, Effects = effects, SharedTimes = TimesOf(effects, s), State = s };
        var groups = new Dictionary<Key, List<int>>(); var alone = new List<int>();
        foreach (int id in s.Battlefield)
        {
            if (!s.Objects.TryGetValue(id, out var o)) continue;
            if (KeyOf(o, f) is not { } k) alone.Add(id);
            else if (groups.TryGetValue(k, out var l)) l.Add(id);
            else groups[k] = new List<int> { id };
        }
        return new TokenGroups(f, groups.ToImmutableDictionary(g => g.Key, g => ImmutableSortedSet.CreateRange(g.Value)), ImmutableSortedSet.CreateRange(alone));
    }
    private static int[] TimesOf(EffectFacts e, GameState s)
    {
        if (e.Own.IsEmpty) return Array.Empty<int>(); // read for tokens with their own effects only
        var r = new int[e.Shared.Count];
        for (int i = 0; i < r.Length; i++) r[i] = EffectHooks.EffectiveTimestamp(e.Shared[i], s);
        Array.Sort(r); return r;
    }

    /// <summary>Makes the index of the state after an event from the one before it, moving only the permanents the event touched. Each event with a line here
    /// changes nothing else about any permanent; one without a line that changes a record read here leaves the next state without an index.</summary>
    public static void Carry(GameState before, GameState after, GameEvent e) { CarryNow(before, after, e); TestAfterEvent?.Invoke(after, e); }
    /// <summary>TEST-ONLY: called with each new state and its event.</summary>
    internal static Action<GameState, GameEvent>? TestAfterEvent;
    private static void CarryNow(GameState before, GameState after, GameEvent e)
    {
        if (!Table.TryGetValue(before, out var x)) return;
        if (!Worth(after)) return;
        bool effects = before.ContinuousEffects != after.ContinuousEffects, copies = before.CopyEffects != after.CopyEffects, named = NamesMoved(before, after),
            attack = before.Combat?.Attackers != after.Combat?.Attackers || !ReferenceEquals(before.Combat?.FirstStepStrikers, after.Combat?.FirstStepStrikers),
            removed = !ReferenceEquals(before.Combat?.RemovedFromCombat, after.Combat?.RemovedFromCombat);
        if (attack) return; // each attacker's place in combat: built anew
        if (ReferenceEquals(before.Objects, after.Objects) && before.Battlefield == after.Battlefield && !effects && !copies && !named && !removed) { Table.AddOrUpdate(after, x); return; }
        int one = -1, two = -1;
        switch (e)
        {
            case ObjectTappedEvent t: one = t.ObjectId; break;
            case DamageDealtEvent d: one = d.RecipientObjectId ?? -1; break; // and a shield's amount: a replacement effect, named either way
            case DamageMarkedEvent d: one = d.ObjectId; break;
            case CounterChangedEvent t: one = t.ObjectId; break;
            case TokenCreatedEvent t: one = t.Token.Id; break;
            case ObjectMovedZoneEvent m: one = m.OldObjectId; two = m.NewObject.Id; break;
            case TokenCeasedEvent t: one = t.ObjectId; break;
            case CardDrawnEvent d: one = d.OldObjectId; two = d.NewObjectId; break;
            case RemovedFromCombatEvent r: one = r.ObjectId; break;
            case CopiedEvent c: one = c.Entry.ObjectId; copies = false; break;
            case CopyRetiredEvent r: foreach (var c in before.CopyEffects) if (c.Id == r.EffectId) { one = c.ObjectId; copies = false; } break;
            case ContinuousCreatedEvent { Effect.AffectedIds: null } c: one = c.Effect.SourceObjectId; effects = false; break;
            case ContinuousRetiredEvent r when x._facts.Effects.OwnedBy(r.EffectId, before) is int src: one = src; effects = false; break;
            case AbilityActivatedEvent or ManaAbilityActivatedEvent or TargetsChangedEvent or ReplacementCreatedEvent or ReplacementRetiredEvent or ReplacementExpiredEvent or ExileLinkCreatedEvent or ExileLinkEndedEvent
                when ReferenceEquals(before.Objects, after.Objects): break; // names only
            default: if (!ReferenceEquals(before.Objects, after.Objects) || before.Battlefield != after.Battlefield) return; break;
        }
        if (effects || copies || AttachmentMoved(one, before, after, x._facts.Hosts) || AttachmentMoved(two, before, after, x._facts.Hosts)) return;
        if (removed && e is not RemovedFromCombatEvent || before.Combat?.Blockers != after.Combat?.Blockers) return;
        var f = x._facts.With(after, named ? NamedIn(after) : x._facts.Named);
        if (before.ContinuousEffects != after.ContinuousEffects) { f.Effects = EffectFacts.Of(after); f.SharedTimes = TimesOf(f.Effects, after); }
        var groups = x._groups; var alone = x._alone;
        Move(one); if (two != one) Move(two);
        if (named)
        {
            foreach (int id in x._facts.Named) if (!f.Named.Contains(id) && id != one && id != two) Move(id);
            foreach (int id in f.Named) if (!x._facts.Named.Contains(id) && id != one && id != two) Move(id);
        }
        Table.AddOrUpdate(after, new TokenGroups(f, groups, alone));

        void Move(int id)
        {
            if (id < 0) return;
            if (before.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield)
            {
                if (KeyOf(o, x._facts) is not { } k) alone = alone.Remove(id);
                else if (groups.TryGetValue(k, out var l)) groups = l.Count == 1 ? groups.Remove(k) : groups.SetItem(k, l.Remove(id));
            }
            if (after.Objects.TryGetValue(id, out o) && o.Zone == Zone.Battlefield)
            {
                if (KeyOf(o, f) is not { } k) alone = alone.Add(id);
                else groups = groups.SetItem(k, groups.TryGetValue(k, out var l) ? l.Add(id) : ImmutableSortedSet.Create(id));
            }
        }
    }
    private static bool NamesMoved(GameState a, GameState b)
        => a.Stack != b.Stack || a.ReplacementEffects != b.ReplacementEffects || a.Combat?.Attackers != b.Combat?.Attackers || a.Combat?.Blockers != b.Combat?.Blockers || a.Combat?.BlockerOrders != b.Combat?.BlockerOrders || !ReferenceEquals(a.BlockRequirements, b.BlockRequirements)
           || !ReferenceEquals(a.BlockAllRequirements, b.BlockAllRequirements) || !ReferenceEquals(a.ActivationsThisTurn, b.ActivationsThisTurn) || !ReferenceEquals(a.ExileLinks, b.ExileLinks);
    /// <summary>The permanent is attached, before or after, or it was a host and has left (what was on it is on nothing now, 701.3d).</summary>
    private static bool AttachmentMoved(int id, GameState before, GameState after, HashSet<int> hosts)
        => id >= 0 && (before.Objects.TryGetValue(id, out var o) && EffectHooks.HostOf(o, before) != null || after.Objects.TryGetValue(id, out var n) && EffectHooks.HostOf(n, after) != null
            || hosts.Contains(id) && n?.Zone != Zone.Battlefield);

    // ---- readers ----
    /// <summary>Each group once (its first member and all its members), in id order of the first members. A small board: every permanent by itself, in battlefield
    /// order, and nothing is built.</summary>
    public static Walk Each(GameState s) { var all = Of(s)?.EachNow(); TestLooked += all?.Length ?? s.Battlefield.Length; return new(s, all); }
    private TokenGroup[] EachNow()
    {
        if (_each != null) return _each;
        var objects = _facts.State.Objects; var r = new TokenGroup[_alone.Count + _groups.Count]; int n = 0;
        foreach (int id in _alone) r[n++] = new TokenGroup(objects[id], null);
        foreach (var l in _groups.Values) r[n++] = new TokenGroup(objects[l.Min], l.Count == 1 ? null : l);
        Array.Sort(r, static (a, b) => a.Rep.Id.CompareTo(b.Rep.Id));
        return _each = r;
    }
    /// <summary>The object whose answers this one shares: the first of its group, or itself.</summary>
    public GameObject FirstOf(GameObject o)
        => KeyOf(o, _facts) is { } k && _groups.TryGetValue(k, out var l) && l.Count > 1 && l.Min != o.Id ? _facts.State.Objects[l.Min] : o;

    /// <summary>What may be attached to the permanent (the caller reads HostOf): on a small board every permanent.</summary>
    public static ImmutableArray<int> MayBeOn(int host, GameState s)
    {
        if (Of(s) is not { } x) return Whole(s);
        if (x._attached == null)
        {
            var d = new Dictionary<int, int[]>();
            if (x._facts.Hosts.Count > 0) // I20: read through HostOf
                foreach (var g in x._alone.Where(id => EffectHooks.HostOf(s.Objects[id], s) != null).GroupBy(id => EffectHooks.HostOf(s.Objects[id], s)!.Id)) d[g.Key] = g.ToArray();
            x._attached = d;
        }
        return x._attached.TryGetValue(host, out var r) ? List(r) : ImmutableArray<int>.Empty;
    }
    /// <summary>The permanents with hone counters (122.1j): on a small board every permanent.</summary>
    public static ImmutableArray<int> MayBeHoned(GameState s)
        => Of(s) is { } x ? List(x._honed ??= x.Those(static (o, _) => o.HoneCounters > 0, s)) : Whole(s);
    private int[] Those(Func<GameObject, GameState, bool> of, GameState s)
    {
        List<int>? r = null;
        foreach (var g in EachNow()) if (of(g.Rep, s)) foreach (int id in g) (r ??= new()).Add(id);
        if (r == null) return Array.Empty<int>();
        r.Sort(); return r.ToArray();
    }
    /// <summary>The permanents, in battlefield order, whose definition (or what it copies) passes: on a small board every permanent. Only for what a definition
    /// says: the caller still asks each one what it has now.</summary>
    public static ImmutableArray<int> MayHave(GameState s, CardDatabase cards, Func<CardDefinition, bool> has)
    {
        return Of(s) is { } x ? x.Having(s, cards, has) : Whole(s);
    }
    private ImmutableArray<int> Having(GameState s, CardDatabase cards, Func<CardDefinition, bool> has)
        => List(Those((o, st) => !EffectHooks.TryEffectiveDef(o, st, cards, out var d) || d == null || has(d), s));
    /// <summary>The permanents that change costs (their definition says so; no effect grants it): on a small board every permanent.</summary>
    public static ImmutableArray<int> MayChangeCosts(GameState s, CardDatabase cards)
        => Of(s) is not { } x ? Whole(s) : List(x._costers ??= MayHave(s, cards, Costs.MayChange).ToArray());
    /// <summary>The permanents with an ability that triggers on one of these events, or that an effect may have given one: on a small board every permanent.</summary>
    public static ImmutableArray<int> MayWatch(GameState s, CardDatabase cards, TriggerEvent on, TriggerEvent or = TriggerEvent.None, TriggerEvent also = TriggerEvent.None)
        => Of(s) is { } x ? x.Watching(s, cards, on, or, also) : Whole(s);
    private ImmutableArray<int> Watching(GameState s, CardDatabase cards, TriggerEvent on, TriggerEvent or, TriggerEvent also)
    {
        bool grants = EffectFacts.Of(s).Grants;
        bool Any(IEnumerable<TriggerDef>? ts) { if (ts != null) foreach (var t in ts) if (t.On(on) || or != TriggerEvent.None && t.On(or) || also != TriggerEvent.None && t.On(also)) return true; return false; }
        return List(Those((o, st) => grants ? Any(EffectHooks.EffectiveTriggers(o, st, cards)) : !EffectHooks.TryEffectiveDef(o, st, cards, out var d) || d == null || Any(d.Triggers), s));
    }

    private static readonly ConditionalWeakTable<AttackerDecl[], Dictionary<int, AttackerDecl>> Attackers = new();
    /// <summary>The creature's declaration as an attacker, or null.</summary>
    public static AttackerDecl? AttackerIn(CombatState c, int id)
    {
        if (c.Attackers.Length < 16 || TestAsBefore) { foreach (var a in c.Attackers) if (a.AttackerId == id) return a; return null; }
        return Attackers.GetValue(ImmutableCollectionsMarshal.AsArray(c.Attackers)!, static all => { var d = new Dictionary<int, AttackerDecl>(all.Length); foreach (var a in all) d.TryAdd(a.AttackerId, a); return d; }).GetValueOrDefault(id);
    }

    private sealed class Blocks { public Dictionary<int, List<int>> ByAttacker = new(), ByBlocker = new(); }
    private static readonly ConditionalWeakTable<BlockerDecl[], Blocks> BlockTable = new();
    private static Blocks BlocksIn(CombatState c) => BlockTable.GetValue(ImmutableCollectionsMarshal.AsArray(c.Blockers)!, static all =>
    {
        var x = new Blocks();
        static void Add(Dictionary<int, List<int>> d, int k, int v) { if (!d.TryGetValue(k, out var l)) d[k] = l = new(); l.Add(v); }
        foreach (var b in all) { Add(x.ByAttacker, b.AttackerId, b.BlockerId); Add(x.ByBlocker, b.BlockerId, b.AttackerId); }
        return x;
    });
    private static bool Few(CombatState c) => c.Blockers.Length < 16 || TestAsBefore;
    /// <summary>The creatures declared as blockers of this attacker, and the attackers this creature was declared to block, in the declaration's order.</summary>
    public static IEnumerable<int> BlockersOf(CombatState c, int attacker)
        => Few(c) ? c.Blockers.Where(b => b.AttackerId == attacker).Select(b => b.BlockerId) : BlocksIn(c).ByAttacker.TryGetValue(attacker, out var l) ? l : Array.Empty<int>();
    public static IEnumerable<int> BlockedBy(CombatState c, int blocker)
        => Few(c) ? c.Blockers.Where(b => b.BlockerId == blocker).Select(b => b.AttackerId) : BlocksIn(c).ByBlocker.TryGetValue(blocker, out var l) ? l : Array.Empty<int>();
    public static bool IsBlocker(CombatState c, int id)
    {
        if (!Few(c)) return BlocksIn(c).ByBlocker.ContainsKey(id);
        foreach (var b in c.Blockers) if (b.BlockerId == id) return true;
        return false;
    }

    /// <summary>TEST-ONLY: the groups as text, to compare a carried index with one built anew.</summary>
    internal string TestText() => string.Join("; ", _groups.Values.Select(l => string.Join(" ", l)).OrderBy(t => t, StringComparer.Ordinal)) + " | " + string.Join(" ", _alone);
}

/// <summary>One group: its first member, and all of them (null: only that one).</summary>
internal readonly struct TokenGroup(GameObject rep, ImmutableSortedSet<int>? all)
{
    public readonly GameObject Rep = rep;
    public readonly ImmutableSortedSet<int>? All = all;
    public int Count => All?.Count ?? 1;
    public Ids GetEnumerator() => new(Rep.Id, All);
    public struct Ids(int one, ImmutableSortedSet<int>? all)
    {
        private readonly bool _many = all != null; private bool _done; private ImmutableSortedSet<int>.Enumerator _in = all != null ? all.GetEnumerator() : default;
        public readonly int Current => _many ? _in.Current : one;
        public bool MoveNext() { if (_many) return _in.MoveNext(); if (_done) return false; return _done = true; }
    }
}

/// <summary>The groups of a board, without an allocation on a small one.</summary>
internal readonly struct Walk(GameState s, TokenGroup[]? groups)
{
    public E GetEnumerator() => new(s, groups);
    public struct E(GameState s, TokenGroup[]? groups)
    {
        private int _i = -1; private TokenGroup _now;
        public readonly TokenGroup Current => _now;
        public bool MoveNext()
        {
            if (groups != null) { if (++_i >= groups.Length) return false; _now = groups[_i]; return true; }
            while (++_i < s.Battlefield.Length) if (s.Objects.TryGetValue(s.Battlefield[_i], out var o)) { _now = new TokenGroup(o, null); return true; }
            return false;
        }
    }
}

/// <summary>What the list of continuous effects says, worked out once per list: whether any is in layer 2 or 4 or grants an ability, which reach other
/// objects, and which are a permanent's own on itself only ("this creature gets +1/+1 for each artifact you control").</summary>
internal sealed class EffectFacts
{
    public bool Layer24, Grants, Storied;
    public IReadOnlyList<ContinuousEffectEntry> Shared = Array.Empty<ContinuousEffectEntry>(), Rules = Array.Empty<ContinuousEffectEntry>(); // Rules: D133
    public HashSet<int> SourcesOfShared = new();
    public ImmutableDictionary<int, ImmutableArray<ContinuousEffectEntry>> Own = ImmutableDictionary<int, ImmutableArray<ContinuousEffectEntry>>.Empty;
    private static readonly ConditionalWeakTable<ContinuousEffectEntry[], EffectFacts> Table = new();
    private static readonly EffectFacts None = new();

    public static EffectFacts Of(GameState s)
    {
        var all = ImmutableCollectionsMarshal.AsArray(s.ContinuousEffects)!;
        return all.Length == 0 ? None : Table.GetValue(all, static es =>
        {
            var x = new EffectFacts(); var shared = new List<ContinuousEffectEntry>(); var own = new Dictionary<int, List<ContinuousEffectEntry>>();
            foreach (var e in es)
            {
                x.Layer24 |= e.Layer is 2 or 4; x.Grants |= e.Node == "grantAbility"; x.Storied |= string.Equals(e.Keyword, Keywords.Storied, StringComparison.OrdinalIgnoreCase);
                if (OnlyItself(e)) { if (!own.TryGetValue(e.SourceObjectId, out var l)) own[e.SourceObjectId] = l = new(); l.Add(e); }
                else { shared.Add(e); x.SourcesOfShared.Add(e.SourceObjectId); }
            }
            x.Shared = shared; x.Rules = shared.Where(e => e.Node == GroupRules.Node).ToArray(); x.Own = own.ToImmutableDictionary(k => k.Key, k => k.Value.ToImmutableArray());
            return x;
        });
    }
    /// <summary>The facts when the list is long enough for them to pay, else null: a short list is walked.</summary>
    public static EffectFacts? ForMany(GameState s) => s.ContinuousEffects.Length > 16 && !TokenGroups.TestAsBefore ? Of(s) : null;
    /// <summary>After one more effect: the lists of 1,000 tokens that each bring their own aren't read again for each.</summary>
    public static void Carry(GameState before, GameState after, GameEvent e)
    {
        if (e is not ContinuousCreatedEvent c || !OnlyItself(c.Effect) || before.ContinuousEffects.Length < 16) return;
        if (after.ContinuousEffects.Length != before.ContinuousEffects.Length + 1 || !ReferenceEquals(after.ContinuousEffects[^1], c.Effect)) return;
        if (!Table.TryGetValue(ImmutableCollectionsMarshal.AsArray(before.ContinuousEffects)!, out var x)) return;
        int src = c.Effect.SourceObjectId;
        Table.AddOrUpdate(ImmutableCollectionsMarshal.AsArray(after.ContinuousEffects)!, new EffectFacts
        {
            Layer24 = x.Layer24, Grants = x.Grants || c.Effect.Node == "grantAbility", Storied = x.Storied || string.Equals(c.Effect.Keyword, Keywords.Storied, StringComparison.OrdinalIgnoreCase), Shared = x.Shared, Rules = x.Rules, SourcesOfShared = x.SourcesOfShared,
            Own = x.Own.SetItem(src, x.Own.TryGetValue(src, out var l) ? l.Add(c.Effect) : ImmutableArray.Create(c.Effect)),
        });
    }
    /// <summary>A permanent's constant effect on itself and nothing else, in layers 5 to 7. (Layers 2 and 4 are one pass over the whole board, 613.8.)</summary>
    private static bool OnlyItself(ContinuousEffectEntry e) => e.Origin == null && e.SourceZone == null && e.Layer is not (2 or 4) && EffectHooks.TargetIsSelf(e.Target);
    /// <summary>The source of the permanent's own effect with this id, or null.</summary>
    public int? OwnedBy(int effectId, GameState s)
    {
        foreach (var e in s.ContinuousEffects) if (e.Id == effectId) return Own.ContainsKey(e.SourceObjectId) && OnlyItself(e) ? e.SourceObjectId : null;
        return null;
    }
    /// <summary>The effects that can reach this object, in the list's order: those that reach others and its own.</summary>
    public IEnumerable<ContinuousEffectEntry> Reaching(int id) => Own.TryGetValue(id, out var own) ? Merge(own) : Shared;
    private List<ContinuousEffectEntry> Merge(ImmutableArray<ContinuousEffectEntry> own)
    {
        var r = new List<ContinuousEffectEntry>(Shared.Count + own.Length); int i = 0;
        foreach (var e in Shared) { while (i < own.Length && own[i].Id < e.Id) r.Add(own[i++]); r.Add(e); }
        while (i < own.Length) r.Add(own[i++]);
        return r;
    }

    private static readonly ConditionalWeakTable<object, string> Contents = new();
    /// <summary>An entry without what makes it one token's own (its id, its object, its timestamp), as text, so that lists are compared by content.</summary>
    public static string Content(ContinuousEffectEntry e) => Contents.GetValue(e, static o => System.Text.Json.JsonSerializer.Serialize((ContinuousEffectEntry)o with { Id = 0, SourceObjectId = 0, Timestamp = 0 }));
    public static string Content(CopyEntry e) => Contents.GetValue(e, static o => System.Text.Json.JsonSerializer.Serialize((CopyEntry)o with { Id = 0, ObjectId = 0, Timestamp = 0 }));
}
