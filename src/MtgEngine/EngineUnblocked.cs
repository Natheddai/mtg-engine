// "Attacks and isn't blocked" and "assigns no combat damage this turn" (0.3.71, schema v0.46, DECISIONS D105; ruling ENGINE-2026-12-24-small-shapes, slice A): Dwarven Vigilantes.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>"You may have it deal damage equal to its power to target creature. If you do, it assigns no combat damage this turn" as card data (manifest `abilityShapes`).</summary>
internal static class Unblocked
{
    internal const string Event = "attacksUnblocked", Node = "assignNoCombatDamage", Since = DslVocabulary.Batch14Since, ShapeName = "damageThenNoCombatDamage";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "triggered", Since, JsonDocument.Parse("[{\"node\":\"damage\",\"optional\":true,\"amount\":{\"kind\":\"statOf\",\"of\":\"source\",\"stat\":\"power\"},"
        + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}},{\"node\":\"" + Node + "\",\"target\":{\"self\":true},\"duration\":\"untilEndOfTurn\",\"ifYouDid\":true}]").RootElement.Clone());
    /// <summary>The target is the trigger's (603.3d); the power is read as the damage is dealt, or as it last was (608.2h).</summary>
    internal static ImmutableArray<AbilityEffect> Lower() => ImmutableArray.Create(
        new AbilityEffect(CardEffect.DamageAny, 0, 1, "creature", null, null, "target", Amount: new ComputedAmount("statOf", Stat: "power", Ref: "source"), Optional: true),
        new AbilityEffect(CardEffect.NoCombatDamage, 0, 0, "", null, null, "self", IfYouDid: true));
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (UnblockedTests): a defender who has nothing to block with is not looked at; the mark is not read where damage is assigned.</summary>
    [Flags] internal enum UnblockedAblation { None = 0, EmptyDeclarationSkipped = 1, MarkNotRead = 2 }
    internal static UnblockedAblation TestUnblockedAblation { get; set; }

    /// <summary>509.3g (Wizards 2013-04-15): the creatures attacking this defender that the declaration left without a blocker, however they came to attack. Each defender's creatures
    /// block only what attacks that defender (802.4a), so each declaration settles its own attackers. Empty when no card in the game reads it.</summary>
    private List<int> UnblockedBy(BlockersDeclaredEvent dev)
        => !Cards.AnyUnblockedTrigger || State.Combat is not { } c || dev.Assignments.IsEmpty && (TestUnblockedAblation & UnblockedAblation.EmptyDeclarationSkipped) != 0 ? new()
            : DeclaredAttackersOn(dev.DefendingPlayer).Select(a => a.AttackerId).Where(id => !c.RemovedFromCombat.Contains(id) && !c.Attackers.First(a => a.AttackerId == id).WasBlocked).ToList();

    /// <summary>510.1a: this permanent assigns no combat damage this turn. Gone: nothing to mark (400.7).</summary>
    private bool RunNoCombatDamage(AbilityRun run, ReplacementTail next)
    {
        if (State.Objects.TryGetValue(run.SourceId, out var o) && o.Zone == Zone.Battlefield) Append(new CombatDamageWithheldEvent(0, o.Id, State.TurnNumber));
        return RunTail(next, null);
    }

    /// <summary>Read where attackers and blockers assign (DealsThisStep), so by the combat preview too.</summary>
    private bool AssignsNoCombatDamage(GameObject o) => o.NoCombatDamageTurn != 0 && o.NoCombatDamageTurn == State.TurnNumber && (TestUnblockedAblation & UnblockedAblation.MarkNotRead) == 0;
}
