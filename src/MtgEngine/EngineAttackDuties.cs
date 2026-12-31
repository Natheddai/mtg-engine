// "Attacks each combat if able" as a card's own ability, and "each player rolls a dN. If one or more opponents had the highest result, this creature can't attack those players or
// planeswalkers they control this combat" (0.3.80, schema v0.49, DECISIONS D117; ruling ENGINE-2026-12-26-chaos-dragon-wording, rows 1 and 2): Chaos Dragon.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The players a creature can't attack in one combat (508.1c), one bit each, and which combat that is: the turn, and the combat phase of that turn.</summary>
public sealed record AttackBar(int Players, int TurnNumber, int Combat);

internal static class AttackDuties
{
    internal const string Since = DslVocabulary.Batch17Since, IfAble = "attacksIfAble", Node = "cantAttack", Highest = "highestRollingOpponents", ThisCombat = "thisCombat", ShapeName = "rollToBarAttacks";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "triggered", Since, JsonDocument.Parse("[{\"node\":\"rollDice\",\"sides\":\"$die\",\"target\":{\"mode\":\"each\",\"of\":\"player\"}},{\"node\":\"" + Node
        + "\",\"players\":\"" + Highest + "\",\"target\":{\"self\":true},\"duration\":\"" + ThisCombat + "\"}]").RootElement.Clone());
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef)
        => name == ShapeName ? ImmutableArray.Create(new AbilityEffect(CardEffect.RollToBarAttacks, 0, 0, "", null, null, "self", Sides: ef[0].GetProperty("sides").GetInt32())) : null;
    internal static string? Text(AbilityEffect e, string name)
        => e.Effect == CardEffect.RollToBarAttacks ? $"each player rolls a d{e.Sides}. If one or more opponents had the highest result, {name} can't attack those players or planeswalkers they control this combat" : null;

    [Flags] internal enum Ablation { None = 0, PlaneswalkersIgnored = 1, OwnRollIgnored = 2, OneOfTheTied = 4, RequirementWins = 8, OutlivesCombat = 16 }
    /// <summary>TEST-ONLY ablations (AttackDutyTests): a barred player's planeswalkers may be attacked; the controller's own roll isn't compared; only one of the tied opponents is barred;
    /// a creature that must attack ignores the restriction; the restriction lasts the turn.</summary>
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;
}

public sealed partial class GameEngine
{
    /// <summary>Every player in the game rolls one die, in turn order from the active player (101.4), each roll that player's own with their own extra dice and triggers. The highest result is over all
    /// of them; each opponent who has it is barred, and nobody is when only you have it (Wizards 2021-07-23). About this object only (400.7).</summary>
    private bool RunRollToBarAttacks(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var rolled = new List<(int Player, int Result)>();
        for (int i = 0; i < State.Players.Length; i++)
        {
            int p = (State.ActivePlayer + i) % State.Players.Length;
            if (RollDiceNow(p, e.Sides, 1, null, run.DefId, run.SourceId) is int seq) rolled.Add((p, DiceResultOf(seq)));
        }
        int me = run.Controller;
        if (AttackDuties.Off(AttackDuties.Ablation.OwnRollIgnored)) rolled.RemoveAll(r => r.Player == me);
        var barred = rolled.Where(r => r.Player != me && r.Result == rolled.Max(x => x.Result)).Select(r => r.Player).ToList();
        if (AttackDuties.Off(AttackDuties.Ablation.OneOfTheTied)) barred = barred.Take(1).ToList();
        if (barred.Count > 0 && State.Objects.TryGetValue(run.SourceId, out var o) && o.Zone == Zone.Battlefield)
            Append(new AttackBarredEvent(0, o.Id, barred.ToImmutableArray(), State.TurnNumber, State.CombatPhasesThisTurn));
        return RunTail(next, null);
    }

    /// <summary>The players this creature can't attack in the present combat, one bit each.</summary>
    private int BarredFrom(GameObject o)
        => o.AttackBar is not { } b || b.TurnNumber != State.TurnNumber || b.Combat != State.CombatPhasesThisTurn && !AttackDuties.Off(AttackDuties.Ablation.OutlivesCombat)
            || AttackDuties.Off(AttackDuties.Ablation.RequirementWins) && (o.GoadedBy != 0 || OwnAttackRequirements(o) > 0) ? 0 : b.Players;

    /// <summary>508.1c (I15): why this creature can't attack that player, or a planeswalker they control as attackers are declared; null when it can.</summary>
    private string? WhyBarred(AttackAssignment a)
        => State.Objects.TryGetValue(a.AttackerId, out var o) && (BarredFrom(o) & 1 << a.DefenderPlayerIndex) != 0 && !(a.PlaneswalkerId != null && AttackDuties.Off(AttackDuties.Ablation.PlaneswalkersIgnored))
            ? $"{BlockLabel(o.Id)} can't attack {State.Players[a.DefenderPlayerIndex].Name} or planeswalkers they control this combat (508.1c)." : null;

    /// <summary>508.1d: how many "attacks each combat if able" abilities this creature has now. Nothing is looked at when no card of the game has one.</summary>
    private int OwnAttackRequirements(GameObject o) => !Cards.AnyAttacksIfAble ? 0 : EffectHooks.EffectiveRuleStatics(o, State, Cards).Count(rs => rs.Node == AttackDuties.IfAble);

    /// <summary>508.1d with 508.1c: this creature must attack, and all it can attack for free are planeswalkers that only so many creatures can attack, so it shares those places with others.</summary>
    private static bool SharesPlaces(AttackerOption a)
    {
        if (a.MustAttack is not { } must || must.Any(p => a.AttackCosts is not { } c || c[a.CanAttackPlayerIndices.IndexOf(p)].IsZero)) return false;
        var free = FreePlaces(a).ToList();
        return free.Count > 0 && free.All(w => w.MaxAttackers != null);
    }
    private static IEnumerable<AttackablePlaneswalker> FreePlaces(AttackerOption a) => a.MustAttackPlaneswalkers is { } ws ? a.Planeswalkers!.Value.Where(w => w.Cost == null && ws.Contains(w.ObjectId)) : Array.Empty<AttackablePlaneswalker>();
    private int ObeyedAtWalker(int creature) => RequirementsObeyed(State.Objects[creature], null);

    /// <summary>Which of the creatures that share places get one so that together they obey the most requirements (508.1d): those with the most first, each moving earlier ones to another place if
    /// that makes room. Creature to planeswalker.</summary>
    private Dictionary<int, int> DividePlaces(List<AttackerOption> sharing)
    {
        var at = new Dictionary<int, int>();
        var options = sharing.ToDictionary(a => a.CreatureId, a => FreePlaces(a).ToList());
        bool Place(int creature, HashSet<int> tried)
        {
            foreach (var w in options[creature]) if (at.Count(x => x.Value == w.ObjectId) < w.MaxAttackers) { at[creature] = w.ObjectId; return true; }
            foreach (var w in options[creature])
                if (tried.Add(w.ObjectId))
                    foreach (int other in at.Where(x => x.Value == w.ObjectId).Select(x => x.Key).ToList())
                        if (Place(other, tried)) { at[creature] = w.ObjectId; return true; }
            return false;
        }
        foreach (var a in sharing.OrderByDescending(a => ObeyedAtWalker(a.CreatureId))) Place(a.CreatureId, new HashSet<int>());
        return at;
    }
}
