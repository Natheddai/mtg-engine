// The monarch (725 to 726; 0.3.77, schema v0.46, DECISIONS D112; ruling ENGINE-2026-12-25-monarch-sneak, row 1): "you become the monarch", "if there is no monarch", and an equip ability that costs less
// "if you're the monarch": Crown of Gondor. The two abilities every monarch has belong to no object (726.2).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

internal static class Monarch
{
    internal const string Since = DslVocabulary.Batch14Since, Node = "becomeMonarch", ShapeName = "becomeMonarch", NoMonarch = "noMonarch", CostGate = "ifMonarch";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "triggered", Since, JsonDocument.Parse("[{\"node\":\"" + Node + "\",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]").RootElement.Clone());
    internal static ImmutableArray<AbilityEffect>? Lower(string name) => name == ShapeName ? ImmutableArray.Create(new AbilityEffect(CardEffect.BecomeMonarch, 0, 0, "", "you", null, "you")) : null;

    /// <summary>The rules-made source of the monarch's two abilities (726.2: they have none): every card database knows it, none lists it, and no object is ever one.</summary>
    internal const string DefId = "rules::monarch";
    private const string Draws = "At the beginning of the monarch's end step, that player draws a card.", Moves = "Whenever a creature deals combat damage to the monarch, its controller becomes the monarch.";
    internal static readonly CardDefinition Def = new(DefId, "The Monarch", "", null, null, null, Draws + "\n" + Moves);
    internal static string TextOf(CardEffect effect) => effect == CardEffect.DrawCards ? Draws : Moves;
    internal const string ItsController = "itsController";
    internal static string? Text(AbilityEffect e) => e.Effect != CardEffect.BecomeMonarch ? null : e.Word == ItsController ? "its controller becomes the monarch" : "you become the monarch";

    [Flags] internal enum Ablation { None = 0, NeverReplaced = 1 }
    /// <summary>TEST-ONLY ablation (MonarchTests): the first monarch stays.</summary>
    internal static Ablation TestAblation { get; set; }
}

public sealed partial class GameEngine
{
    /// <summary>726.1, 726.3: one monarch at most; a new one replaces the old.</summary>
    private void MakeMonarch(int player, int? cause, string reason)
    {
        if (!AliveCheck(player) || State.Monarch == player || State.Monarch != null && AliveCheck(State.Monarch.Value) && (Monarch.TestAblation & Monarch.Ablation.NeverReplaced) != 0) return;
        Append(new MonarchEvent(0, player, cause, reason));
    }

    /// <summary>726.4: the monarch left the game: at the same time the active player becomes the monarch, or the next player in turn order.</summary>
    private void PassMonarchOn() { if (State.Monarch is int m && !State.Players[m].IsAlive) MakeMonarch(ActiveOrNext(), null, "726.4: the monarch left the game"); }

    /// <summary>726.2: at the beginning of the monarch's end step; controlled by whoever is the monarch as it triggers.</summary>
    private void QueueMonarchDraw(int stepSeq)
    { if (State.Monarch == State.ActivePlayer) QueueTrigger(State.ActivePlayer, Monarch.DefId, -1, "The Monarch end step", CardEffect.DrawCards, 1, stepSeq, FallbackLKI(Monarch.DefId, State.ActivePlayer), null); }

    /// <summary>726.2: combat damage dealt to the monarch, one trigger for each creature that dealt it. Controlled by the monarch who was hit.</summary>
    private void QueueMonarchHits(List<DamageDealtEvent> members)
    {
        if (State.Monarch is not int m) return;
        foreach (var d in members)
            if (d.IsCombat && d.Amount > 0 && d.RecipientPlayerIndex == m)
                QueueTrigger(m, Monarch.DefId, -1, "The Monarch combat damage", CardEffect.EffectList, 0, d.Seq, FallbackLKI(Monarch.DefId, m), null, cause: ImmutableArray.Create(d.SourceObjectId),
                    pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "triggerObject", List: ImmutableArray.Create(new AbilityEffect(CardEffect.BecomeMonarch, 0, 0, "", null, null, Monarch.ItsController))) { TriggerObject = d.SourceObjectId });
    }

    /// <summary>Who becomes it is read as the ability resolves: you, or the creature's controller, as it last was if it's gone (608.2h).</summary>
    private bool RunBecomeMonarch(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int? who = e.Word != Monarch.ItsController ? run.Controller : run.TriggerObject is not int id ? null
            : State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield ? Ctl(o) : LastKnownFromLog(id)?.ControllerIndex;
        if (who is int p) MakeMonarch(p, run.StackId, e.Word == Monarch.ItsController ? "726.2" : "you become the monarch");
        return RunTail(next, null);
    }
}
