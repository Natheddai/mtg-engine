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

    /// <summary>508.1d: how many of its requirements a creature obeys by attacking <paramref name="defender"/>: "attacks if able", and "attacks a player other than the one who
    /// goaded it" for each of them (701.15b). Not attacking obeys none. Later requirements on attacks belong here.</summary>
    private static int RequirementsObeyed(GameObject o, int defender) => o.GoadedBy == 0 ? 0 : 1 + BitOperations.PopCount((uint)(o.GoadedBy & ~(1 << defender)));

    /// <summary>508.1d: the players this creature may be declared as attacking so that it obeys as many of its requirements as it can, those it attacks for free first; null when nothing
    /// binds it. Nobody has to pay to attack, so only a player it can attack for free sets how many that is; one it would have to pay for may still be chosen when it obeys as many.
    /// Creatures don't limit one another today, so each is judged alone; a rule like "no more than one creature can attack" would join here, over all of them.</summary>
    private ImmutableArray<int>? MustAttack(GameObject o, ImmutableArray<int> foes, Func<int, bool> free)
    {
        if (o.GoadedBy == 0 || (TestGoadAblation & GoadAblation.MarksNotRead) != 0) return null;
        bool Free(int p) => (TestGoadAblation & GoadAblation.CostsIgnored) != 0 || free(p);
        int most = foes.Where(Free).Select(p => RequirementsObeyed(o, p)).DefaultIfEmpty(0).Max();
        return most == 0 ? null : foes.Where(p => RequirementsObeyed(o, p) >= most).OrderBy(p => Free(p) ? 0 : 1).ToImmutableArray();
    }

    /// <summary>The request, with one legal declaration when a creature is bound to attack (each to the first player it may attack).</summary>
    private static DeclareAttackersRequest WithAttackRequirements(DeclareAttackersRequest req)
        => req.LegalAttackers.All(a => a.MustAttack == null) ? req
            : req with { Suggested = req.LegalAttackers.Where(a => a.MustAttack != null).Select(a => new AttackAssignment(a.CreatureId, a.MustAttack!.Value[0])).ToImmutableArray() };

    /// <summary>508.1d at the declaration: null when every creature obeys as many of its requirements as it could, else why not (I15).</summary>
    private string? CheckAttackRequirements(int player, ImmutableArray<AttackAssignment> declared)
    {
        ImmutableArray<int>? foes = null;
        var costs = new Dictionary<int, bool>();
        bool Free(int p) => costs.TryGetValue(p, out bool f) ? f : costs[p] = AttackCostOf(p).IsZero;
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o) || o.GoadedBy == 0 || !CanAttackAtAll(o, player)) continue;
            foes ??= FoesOf(player);
            if (MustAttack(o, foes.Value, Free) is not { } must) continue;
            var a = declared.FirstOrDefault(x => x.AttackerId == id);
            if (a != null && must.Contains(a.DefenderPlayerIndex)) continue;
            return $"{BlockLabel(id)} is goaded and must attack {string.Join(" or ", must.Select(p => State.Players[p].Name))} (508.1d, 701.15b).";
        }
        return null;
    }

    private ImmutableArray<int> FoesOf(int player) => State.Players.Where(p => p.IsAlive && p.Index != player).Select(p => p.Index).ToImmutableArray();
}
