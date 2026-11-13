using System;
using System.Collections.Generic;
using System.Linq;
// Decision-request protocol: the engine pauses and emits a typed request;
// a human, AI, or test supplies the answer. The engine never blocks or reads input.
// Schema v2: TriggerOrderRequest carries queue TriggerIds (not stack ids).
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace MtgEngine;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(MulliganRequest), "mulligan")]
[JsonDerivedType(typeof(BottomCardsRequest), "bottomCards")]
[JsonDerivedType(typeof(PriorityActionRequest), "priority")]
[JsonDerivedType(typeof(TargetSelectionRequest), "targets")]
[JsonDerivedType(typeof(ChooseCopyTargetsRequest), "chooseCopyTargets")]
[JsonDerivedType(typeof(ManaPaymentRequest), "mana")]
[JsonDerivedType(typeof(TriggerOrderRequest), "triggerOrder")]
[JsonDerivedType(typeof(ReplacementOrderRequest), "replacementOrder")]
[JsonDerivedType(typeof(DiscardRequest), "discard")]
[JsonDerivedType(typeof(DeclareAttackersRequest), "declareAttackers")]
[JsonDerivedType(typeof(DeclareBlockersRequest), "declareBlockers")]
[JsonDerivedType(typeof(OrderBlockersRequest), "orderBlockers")]
public abstract record DecisionRequest(int RequestId, int PlayerIndex, string Kind);

public sealed record MulliganRequest(int RequestId, int PlayerIndex, ImmutableArray<int> HandCardIds, int MulligansTaken)
    : DecisionRequest(RequestId, PlayerIndex, "Mulligan");

public sealed record BottomCardsRequest(int RequestId, int PlayerIndex, int CountToBottom, ImmutableArray<int> HandCardIds)
    : DecisionRequest(RequestId, PlayerIndex, "BottomCards");

public enum PriorityActionType { Pass, PlayLand, CastSpell, ActivateManaAbility }

public sealed record AvailableAction(PriorityActionType Type, int CardObjectId, string DefinitionId);

public sealed record PriorityActionRequest(int RequestId, int PlayerIndex, TurnStep Step, bool CanPlaySorcerySpeed, ImmutableArray<AvailableAction> Available)
    : DecisionRequest(RequestId, PlayerIndex, "Priority");

public sealed record TargetSelectionRequest(int RequestId, int PlayerIndex, int HandCardId, string DefinitionId, string TargetType, ImmutableArray<TargetOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "Targets");

/// <summary>Choose new targets for a spell copy (CR 707.10b): issued at
/// resolution by the copy effect, answered by the copy's controller.
/// Unlike TargetSelectionRequest this carries no hand card, stages no
/// PendingCast, and triggers no mana payment — the copy is never cast.</summary>
public sealed record ChooseCopyTargetsRequest(int RequestId, int PlayerIndex, int SourceStackId, string CopiedDefinitionId, ImmutableArray<TargetOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseCopyTargets");

public sealed record TargetOption(TargetType Type, int Id, string Label, ManaCost? WardCost = null);

public sealed record ManaPaymentRequest(int RequestId, int PlayerIndex, ManaCost Cost, ManaPool Available, int HandCardId, string DefinitionId)
    : DecisionRequest(RequestId, PlayerIndex, "Mana");

public sealed record TriggerOrderRequest(int RequestId, int PlayerIndex, ImmutableArray<int> TriggerIds, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "TriggerOrder");

public sealed record DiscardRequest(int RequestId, int PlayerIndex, int CountToDiscard, ImmutableArray<int> HandCardIds)
    : DecisionRequest(RequestId, PlayerIndex, "Discard");

/// <summary>Declare attackers (508.1). One request to the active player.</summary>
public sealed record AttackerOption(int CreatureId, string Label, ImmutableArray<int> CanAttackPlayerIndices);

public sealed record DeclareAttackersRequest(int RequestId, int PlayerIndex, ImmutableArray<AttackerOption> LegalAttackers)
    : DecisionRequest(RequestId, PlayerIndex, "DeclareAttackers");

/// <summary>Declare blockers (509.1). One request per defending player with attackers.</summary>
public sealed record AttackerInfo(int AttackerId, string Label, int AttackingPlayerIndex);

public sealed record BlockerOption(int CreatureId, string Label, ImmutableArray<int> CanBlockAttackerIds);

public sealed record DeclareBlockersRequest(int RequestId, int PlayerIndex, ImmutableArray<AttackerInfo> Attackers, ImmutableArray<BlockerOption> LegalBlockers)
    : DecisionRequest(RequestId, PlayerIndex, "DeclareBlockers");

/// <summary>Order multiple blockers of one attacker (509.2). Asked of the attacking player.</summary>
public sealed record OrderBlockersRequest(int RequestId, int PlayerIndex, int AttackerId, ImmutableArray<int> BlockerIds)
    : DecisionRequest(RequestId, PlayerIndex, "OrderBlockers");

// --- responses (one per request kind) ---
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(MulliganResponse), "mulligan")]
[JsonDerivedType(typeof(BottomCardsResponse), "bottomCards")]
[JsonDerivedType(typeof(PriorityActionResponse), "priority")]
[JsonDerivedType(typeof(TargetSelectionResponse), "targets")]
[JsonDerivedType(typeof(ChooseCopyTargetsResponse), "chooseCopyTargets")]
[JsonDerivedType(typeof(ManaPaymentResponse), "mana")]
[JsonDerivedType(typeof(TriggerOrderResponse), "triggerOrder")]
[JsonDerivedType(typeof(ReplacementOrderResponse), "replacementOrder")]
[JsonDerivedType(typeof(DiscardResponse), "discard")]
[JsonDerivedType(typeof(DeclareAttackersResponse), "declareAttackers")]
[JsonDerivedType(typeof(DeclareBlockersResponse), "declareBlockers")]
[JsonDerivedType(typeof(OrderBlockersResponse), "orderBlockers")]
public abstract record DecisionResponse(int RequestId, int PlayerIndex);

public sealed record MulliganResponse(int RequestId, int PlayerIndex, bool Keep) : DecisionResponse(RequestId, PlayerIndex);
public sealed record BottomCardsResponse(int RequestId, int PlayerIndex, ImmutableArray<int> CardObjectIdsToBottom) : DecisionResponse(RequestId, PlayerIndex);
public sealed record PriorityActionResponse(int RequestId, int PlayerIndex, PriorityActionType Action, int CardObjectId = 0) : DecisionResponse(RequestId, PlayerIndex);
public sealed record TargetSelectionResponse(int RequestId, int PlayerIndex, ImmutableArray<Target> Targets) : DecisionResponse(RequestId, PlayerIndex);
public sealed record ChooseCopyTargetsResponse(int RequestId, int PlayerIndex, ImmutableArray<Target> Targets) : DecisionResponse(RequestId, PlayerIndex);
public sealed record ManaPaymentResponse(int RequestId, int PlayerIndex, Dictionary<ManaColor, int>? GenericFrom) : DecisionResponse(RequestId, PlayerIndex);
public sealed record TriggerOrderResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedTriggerIds) : DecisionResponse(RequestId, PlayerIndex);

/// <summary>616.1: order the simultaneous replacements applying to one event.
/// Emitted only when ≥2 candidates apply (0/1 keep the synchronous fast path).
/// CandidateReplacementIds are presented in deterministic timestamp-then-id
/// order (today's application order); answering with the presented order
/// reproduces pre-616.1 behavior exactly. TargetEventSeq is 0 while proposed
/// (unsequenced): the committed event's Seq is reserved fresh at resume time
/// and cited by the applied/retired facts, never pre-reserved at propose.</summary>
public sealed record ReplacementOrderRequest(int RequestId, int PlayerIndex, int TargetEventSeq, ImmutableArray<int> CandidateReplacementIds, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ReplacementOrder");

public sealed record ReplacementOrderResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedReplacementIds) : DecisionResponse(RequestId, PlayerIndex);
public sealed record DiscardResponse(int RequestId, int PlayerIndex, ImmutableArray<int> CardObjectIdsToDiscard) : DecisionResponse(RequestId, PlayerIndex);
public sealed record AttackAssignment(int AttackerId, int DefenderPlayerIndex);
public sealed record DeclareAttackersResponse(int RequestId, int PlayerIndex, ImmutableArray<AttackAssignment> Assignments) : DecisionResponse(RequestId, PlayerIndex);
public sealed record BlockAssignment(int BlockerId, int AttackerId);
public sealed record DeclareBlockersResponse(int RequestId, int PlayerIndex, ImmutableArray<BlockAssignment> Assignments) : DecisionResponse(RequestId, PlayerIndex);
public sealed record OrderBlockersResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedBlockerIds) : DecisionResponse(RequestId, PlayerIndex);

/// <summary>Rejection for illegal actions: human-readable reason, never a crash (spec).</summary>
public sealed record Rejection(string Reason)
{
    public override string ToString() => Reason;
}
