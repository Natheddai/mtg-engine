// Goad and attack requirements (0.3.71, schema v0.46, DECISIONS D105; ruling ENGINE-2026-12-24-small-shapes, slice A): Glóin, Dwarf Emissary.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace MtgEngine;

/// <summary>701.15: "goad target creature" in an activated ability (manifest `abilityShapes`, goadTarget). The mark is on the permanent (GameObject.GoadedBy): not an ability,
/// never copied, kept through a change of controller, gone with the object (400.7) and at the start of the next turn of the player who goaded it.</summary>
internal static class Goad
{
    internal const string Node = "goad", Since = DslVocabulary.Batch14Since, ShapeName = "goadTarget";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "activated", Since, JsonDocument.Parse("[{\"node\":\"" + Node + "\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]").RootElement.Clone());
    internal static ImmutableArray<AbilityEffect> Lower() => ImmutableArray.Create(new AbilityEffect(CardEffect.Goad, 0, 1, "creature", null, null, "targetCreature"));
    internal const string Text = "goad target creature";

    /// <summary>701.15a: the marks that end as a turn begins: those of the player whose turn it is, and of each player who has left and whose turn would have come between the last
    /// turn and this one (800.4m). An extra turn (500.7) skips nobody.</summary>
    internal static int EndingMarks(GameState before, int newActive)
    {
        if ((GameEngine.TestGoadAblation & GameEngine.GoadAblation.NeverEnds) != 0) return 0; // TEST-ONLY
        int ending = 1 << newActive, n = before.Players.Length;
        if (before.ExtraTurns.Count > 0 && before.ExtraTurns[0] == newActive) return ending;
        for (int p = (before.ActivePlayer + 1) % n; p != newActive; p = (p + 1) % n)
            if (!before.Players[p].IsAlive) ending |= 1 << p;
        return ending;
    }

    /// <summary>The players whose bits are set, in seat order.</summary>
    internal static ImmutableArray<int> Players(int marks)
    {
        var l = ImmutableArray.CreateBuilder<int>();
        for (int p = 0; marks != 0; p++, marks >>= 1) if ((marks & 1) != 0) l.Add(p);
        return l.ToImmutable();
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (GoadTests): the declaration doesn't read the marks; a player it could attack only at a cost counts as "able"; a mark never ends.</summary>
    [Flags] internal enum GoadAblation { None = 0, MarksNotRead = 1, CostsIgnored = 2, NeverEnds = 4 }
    internal static GoadAblation TestGoadAblation { get; set; }

    private bool RunGoad(AbilityRun run, Target? target, ReplacementTail next)
    {
        // 701.15d: goaded again by the same player: nothing new. A player who has left goads nothing (800.4a).
        if (target != null && AliveCheck(run.Controller) && State.Objects.TryGetValue(target.Id, out var o) && o.Zone == Zone.Battlefield && (o.GoadedBy & 1 << run.Controller) == 0)
            Append(new PermanentGoadedEvent(0, o.Id, run.Controller));
        return RunTail(next, null);
    }

    /// <summary>508.1a, 508.1c, 302.6: can this player declare this creature as an attacker at all?</summary>
    private bool CanAttackAtAll(GameObject o, int player)
        => o.Zone == Zone.Battlefield && Ctl(o) == player && IsCreature(o) && !o.Tapped && !HasKeyword(o, Keywords.Defender) && !HasKeyword(o, Keywords.CantAttack) && !IsSick(o);

    /// <summary>508.1d: how many of its requirements a creature obeys by attacking the player <paramref name="defender"/>, or (null) any planeswalker: "attacks if able", and "attacks
    /// a player other than the one who goaded it" for each of them (701.15b), which no planeswalker obeys, whoever controls it (Wizards 2023-06-16). Not attacking obeys none.
    /// Its own "attacks each combat if able" (D117) is obeyed by any attack. Later requirements on attacks belong here.</summary>
    private int RequirementsObeyed(GameObject o, int? defender)
    {
        int goaded = (TestGoadAblation & GoadAblation.MarksNotRead) != 0 ? 0 : o.GoadedBy;
        return OwnAttackRequirements(o) + (goaded == 0 ? 0 : 1 + (defender is int d ? BitOperations.PopCount((uint)(goaded & ~(1 << d))) : 0));
    }

    /// <summary>What a creature bound to attack may be declared as attacking: players, those it attacks for free first, and planeswalkers, likewise.</summary>
    private sealed record AttackDuty(ImmutableArray<int> Players, ImmutableArray<AttackablePlaneswalker> Planeswalkers);

    /// <summary>508.1d: what this creature may be declared as attacking so that it obeys as many of its requirements as it can; null when nothing binds it. Nobody has to pay to
    /// attack, so only what it can attack for free sets how many that is; what it would have to pay for may still be chosen when it obeys as many.
    /// Judged for one creature alone; where creatures limit one another ("no more than one creature can attack"), DividePlaces looks at all of them. The places are those it isn't barred from (508.1c).</summary>
    private AttackDuty? MustAttack(GameObject o, ImmutableArray<int> foes, Func<int, bool> free, ImmutableArray<AttackablePlaneswalker> walkers)
    {
        if (o.GoadedBy == 0 && !Cards.AnyAttacksIfAble) return null;
        bool costsIgnored = (TestGoadAblation & GoadAblation.CostsIgnored) != 0;
        bool Free(int p) => costsIgnored || free(p);
        int walker = RequirementsObeyed(o, null);
        int most = Math.Max(foes.Where(Free).Select(p => RequirementsObeyed(o, p)).DefaultIfEmpty(0).Max(), walkers.Any(w => costsIgnored || w.Cost == null) ? walker : 0);
        return most == 0 ? null : new AttackDuty(foes.Where(p => RequirementsObeyed(o, p) >= most).OrderBy(p => Free(p) ? 0 : 1).ToImmutableArray(),
            walker >= most ? walkers.OrderBy(w => w.Cost == null ? 0 : 1).ToImmutableArray() : ImmutableArray<AttackablePlaneswalker>.Empty);
    }

    /// <summary>The request, with one legal and free declaration when a creature is bound to attack: each attacks the first player it can attack for free, or else a planeswalker.</summary>
    private DeclareAttackersRequest WithAttackRequirements(DeclareAttackersRequest req)
    {
        var bound = req.LegalAttackers.Where(a => a.MustAttack != null).ToList();
        if (bound.Count == 0) return req;
        var sharing = bound.Where(SharesPlaces).ToList();
        var places = DividePlaces(sharing);
        var taken = places.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.Count());
        var suggested = bound.Where(a => places.ContainsKey(a.CreatureId) || !sharing.Contains(a))
            .Select(a => places.TryGetValue(a.CreatureId, out int w) ? new AttackAssignment(a.CreatureId, a.Planeswalkers!.Value.First(x => x.ObjectId == w).Defender) { PlaneswalkerId = w } : FreeAttack(a, taken)!).ToImmutableArray();
        if (places.Count == sharing.Count) return req with { Suggested = suggested };
        // D108: more creatures than places. Of those that obey equally many requirements, so many must attack, and none of them by itself; those that obey more all must while there is room.
        var free = new HashSet<int>(); var together = new List<int>(); int count = 0;
        foreach (var g in sharing.GroupBy(a => ObeyedAtWalker(a.CreatureId)))
        {
            int placed = g.Count(a => places.ContainsKey(a.CreatureId));
            if (placed == g.Count()) continue;
            free.UnionWith(g.Select(a => a.CreatureId));
            if (placed > 0) { count += placed; together.AddRange(g.Select(a => a.CreatureId)); }
        }
        return req with { Suggested = suggested, MustAttackTogether = count == 0 ? null : new AttackersNeeded(count, bound.Select(a => a.CreatureId).Where(together.Contains).ToImmutableArray()),
            LegalAttackers = req.LegalAttackers.Select(a => free.Contains(a.CreatureId) ? a with { MustAttack = null, MustAttackPlaneswalkers = null } : a).ToImmutableArray() };
    }
    private static AttackAssignment? FreeAttack(AttackerOption a, Dictionary<int, int> taken)
    {
        int first = a.MustAttack!.Value[0];
        if ((a.AttackCosts is not { } costs || costs[a.CanAttackPlayerIndices.IndexOf(first)].IsZero) || a.MustAttackPlaneswalkers is not { } ws) return new AttackAssignment(a.CreatureId, first);
        if (a.Planeswalkers!.Value.FirstOrDefault(x => x.Cost == null && ws.Contains(x.ObjectId) && (x.MaxAttackers == null || taken.GetValueOrDefault(x.ObjectId) < x.MaxAttackers)) is not { } w) return null;
        taken[w.ObjectId] = taken.GetValueOrDefault(w.ObjectId) + 1;
        return new AttackAssignment(a.CreatureId, w.Defender) { PlaneswalkerId = w.ObjectId };
    }

    /// <summary>508.1d at the declaration: null when every creature obeys as many of its requirements as it could, else why not (I15).</summary>
    private string? CheckAttackRequirements(int player, ImmutableArray<AttackAssignment> declared)
    {
        if (!Cards.AnyAttacksIfAble)
        {
            bool goaded = false;
            foreach (var g in TokenGroups.Each(State)) if (g.Rep.GoadedBy != 0) { goaded = true; break; }
            if (!goaded) return null;
        }
        var sharing = new List<AttackerOption>();
        var attacks = declared.ToDictionary(x => x.AttackerId); // each attacker is declared once (checked before this)
        foreach (var opt in LegalAttackers(player))
        {
            if (opt.MustAttack is not { } must) continue;
            if (SharesPlaces(opt)) { sharing.Add(opt); continue; } // D108 (508.1d): together, below
            var a = attacks.GetValueOrDefault(opt.CreatureId);
            var walkers = opt.MustAttackPlaneswalkers ?? ImmutableArray<int>.Empty;
            if (a != null && (a.PlaneswalkerId is int w ? walkers.Contains(w) : must.Contains(a.DefenderPlayerIndex))) continue;
            var o = State.Objects[opt.CreatureId];
            string why = string.Join(", ", new[] { o.GoadedBy != 0 ? "is goaded" : null, OwnAttackRequirements(o) > 0 ? "attacks each combat if able" : null }.Where(x => x != null));
            return $"{BlockLabel(opt.CreatureId)} {why} and must attack {string.Join(" or ", must.Select(p => State.Players[p].Name).Concat(walkers.Select(BlockLabel)))} (508.1d{(o.GoadedBy != 0 ? ", 701.15b" : "")}).";
        }
        if (sharing.Count == 0) return null;
        // R-13 (decided by the user, 2026-12-31): a creature that attacks somewhere it pays for takes none of the free places, so those are for the others: paying for one doesn't let another stay home.
        if (!TestPayingFreesTheOther) sharing.RemoveAll(s => attacks.GetValueOrDefault(s.CreatureId) is { } paid && !FreePlaces(s).Any(w => w.ObjectId == paid.PlaneswalkerId));
        var best = DividePlaces(sharing);
        int obeyed = declared.Where(a => sharing.Any(s => s.CreatureId == a.AttackerId)).Sum(a => Math.Min(ObeyedAtWalker(a.AttackerId), RequirementsObeyed(State.Objects[a.AttackerId], a.PlaneswalkerId != null ? null : a.DefenderPlayerIndex)));
        return obeyed >= best.Keys.Sum(ObeyedAtWalker) ? null
            : $"{best.Count} of the creatures that must attack ({string.Join(", ", sharing.Select(s => BlockLabel(s.CreatureId)))}) can attack a planeswalker without paying, and must, for example {string.Join(" and ", best.Keys.Select(BlockLabel))} (508.1d).";
    }

    /// <summary>TEST-ONLY ablation (AttackLimitTests): the count alone, as before R-13: one creature that pays to attack a player lets the other stay home.</summary>
    internal static bool TestPayingFreesTheOther;
    private ImmutableArray<int> FoesOf(int player) => State.Players.Where(p => p.IsAlive && p.Index != player).Select(p => p.Index).ToImmutableArray();
}
