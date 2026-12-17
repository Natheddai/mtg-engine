namespace MtgEngine;

/// <summary>0.3.42 (v0.28, walkthrough 2026-12-17 §5; 500.8, 505.1, 701.26b): an additional combat phase (Genji Glove). The
/// turn structure reads <see cref="GameState.ExtraCombats"/> after EndOfCombat (<c>NextUnskipped</c>); entering BeginningOfCombat
/// begins a fresh combat and counts the phase (<see cref="GameState.CombatPhasesThisTurn"/>, the condition firstCombatPhase).</summary>
public sealed partial class GameEngine
{
    /// <summary>Ablation NoExtraCombat: the additional combat phase never begins.</summary>
    internal static bool TestNoExtraCombat { get; set; }

    /// <summary>The resolving ability's parts in order: "untap it" (the trigger object, if still that permanent, 400.7), then
    /// "after this phase, there is an additional combat phase".</summary>
    private void ResolveExtraCombat(StackItem top)
    {
        if (top.Pump is { Effect: CardEffect.UntapTriggerObject, TriggerObject: int id }
            && State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield && o.Tapped)
            Append(new ObjectTappedEvent(0, id, false));
        if (top.Effect == CardEffect.ExtraCombat) Append(new ExtraPhaseAddedEvent(0, top.StackId));
    }
}
