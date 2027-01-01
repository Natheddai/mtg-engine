using System;
using System.Collections.Generic;
using System.Linq;
// Event log, schema v2: every mutation is a GameEvent applied via EventApplier.
// The applier is deliberately dumb: new IDs, orders, snapshots, and RNG outcomes
// are all stated in events by the engine. Replaying the log from the seed
// reproduces the identical state with no Cards database and no RNG calls.
// v1 logs (Phase 1) do not replay under v2 (see SchemaVersion).
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>Event-schema version. Bumped on any breaking vocabulary change.</summary>
public static class EventSchema
{
    public const int Version = 2;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(GameCreatedEvent), "created")]
[JsonDerivedType(typeof(LibraryShuffledEvent), "shuffled")]
[JsonDerivedType(typeof(MulliganTakenEvent), "mullTaken")]
[JsonDerivedType(typeof(MulliganKeptEvent), "mullKept")]
[JsonDerivedType(typeof(TurnStartedEvent), "turnStarted")]
[JsonDerivedType(typeof(StepAdvancedEvent), "step")]
[JsonDerivedType(typeof(ManaAddedEvent), "manaAdded")]
[JsonDerivedType(typeof(ManaPoolSetEvent), "manaSet")]
[JsonDerivedType(typeof(ObjectTappedEvent), "tapped")]
[JsonDerivedType(typeof(UntapAllEvent), "untapAll")]
[JsonDerivedType(typeof(PermanentExertedEvent), "permanentExerted")]
[JsonDerivedType(typeof(PermanentGoadedEvent), "permanentGoaded")]
[JsonDerivedType(typeof(CombatDamageWithheldEvent), "combatDamageWithheld")]
[JsonDerivedType(typeof(AttackBarredEvent), "attackBarred")]
[JsonDerivedType(typeof(AttackTaxedEvent), "attackTaxed")]
[JsonDerivedType(typeof(ObjectMovedZoneEvent), "movedZone")]
[JsonDerivedType(typeof(CardDrawnEvent), "drawn")]
[JsonDerivedType(typeof(DrawAttemptedEmptyEvent), "drawEmpty")]
[JsonDerivedType(typeof(LandPlayedEvent), "landPlayed")]
[JsonDerivedType(typeof(SpellCastEvent), "cast")]
[JsonDerivedType(typeof(TriggerQueuedEvent), "triggerQueued")]
[JsonDerivedType(typeof(TriggerPlacedEvent), "triggerPlaced")]
[JsonDerivedType(typeof(TriggerDroppedEvent), "triggerDropped")]
[JsonDerivedType(typeof(SpellResolvedEvent), "resolved")]
[JsonDerivedType(typeof(DelayedTriggerCreatedEvent), "delayedCreated")]
[JsonDerivedType(typeof(DelayedTriggerFiredEvent), "delayedFired")]
[JsonDerivedType(typeof(ContinuousCreatedEvent), "continuousCreated")]
[JsonDerivedType(typeof(ContinuousExpiredEvent), "continuousExpired")]
[JsonDerivedType(typeof(ContinuousRetiredEvent), "continuousRetired")]
[JsonDerivedType(typeof(ReplacementCreatedEvent), "replacementCreated")]
[JsonDerivedType(typeof(ReplacementExpiredEvent), "replacementExpired")]
[JsonDerivedType(typeof(ReplacementRetiredEvent), "replacementRetired")]
[JsonDerivedType(typeof(ReplacementAppliedEvent), "replacementApplied")]
[JsonDerivedType(typeof(CopiedEvent), "copied")]
[JsonDerivedType(typeof(CopyRetiredEvent), "copyRetired")]
[JsonDerivedType(typeof(SpellCopiedEvent), "spellCopied")]
[JsonDerivedType(typeof(AbilityCopiedEvent), "abilityCopied")]
[JsonDerivedType(typeof(TargetsChangedEvent), "targetsChanged")]
[JsonDerivedType(typeof(AttackersDeclaredEvent), "attackers")]
[JsonDerivedType(typeof(BlockersDeclaredEvent), "blockers")]
[JsonDerivedType(typeof(BlockerOrderEvent), "blockerOrder")]
[JsonDerivedType(typeof(RemovedFromCombatEvent), "removedCombat")]
[JsonDerivedType(typeof(FirstStrikeStepBeganEvent), "firstStrikeStepBegan")]
[JsonDerivedType(typeof(CardRevealedEvent), "cardRevealed")]
[JsonDerivedType(typeof(DamageDealtEvent), "damageDealt")]
[JsonDerivedType(typeof(TokenCreatedEvent), "tokenCreated")]
[JsonDerivedType(typeof(CounterChangedEvent), "counters")]
[JsonDerivedType(typeof(LifeChangedEvent), "life")]
[JsonDerivedType(typeof(DamageMarkedEvent), "damage")]
[JsonDerivedType(typeof(PlayerLostEvent), "lost")]
[JsonDerivedType(typeof(PlayerLeftEvent), "left")]
[JsonDerivedType(typeof(MonarchEvent), "monarch")]
[JsonDerivedType(typeof(PriorityPassedEvent), "pass")]
[JsonDerivedType(typeof(PriorityResetEvent), "prioReset")]
[JsonDerivedType(typeof(CoinFlippedEvent), "coin")]
[JsonDerivedType(typeof(DiceRolledEvent), "diceRolled")]
[JsonDerivedType(typeof(ClassLevelChangedEvent), "classLevelChanged")]
[JsonDerivedType(typeof(RandomChosenEvent), "randomChosen")]
[JsonDerivedType(typeof(PreparedEvent), "prepared")]
[JsonDerivedType(typeof(UnpreparedEvent), "unprepared")]
[JsonDerivedType(typeof(TransformedEvent), "transformed")] // 0.3.38 (v0.27, §5)
[JsonDerivedType(typeof(ExtraTurnAddedEvent), "extraTurn")]
[JsonDerivedType(typeof(StepSkippedEvent), "skipStep")]
[JsonDerivedType(typeof(DecisionLoggedEvent), "decision")]
[JsonDerivedType(typeof(LoopProposedEvent), "loopProposed")]
[JsonDerivedType(typeof(LoopEndedEvent), "loopEnded")]
[JsonDerivedType(typeof(BlockRequirementCreatedEvent), "blockRequirement")]
[JsonDerivedType(typeof(BlockAllRequirementCreatedEvent), "blockAllRequirement")]
[JsonDerivedType(typeof(PlayerHexproofEvent), "playerHexproof")]
[JsonDerivedType(typeof(CastProhibitedEvent), "castProhibited")]
[JsonDerivedType(typeof(AdditionalLandEvent), "additionalLand")]
[JsonDerivedType(typeof(PlayerCounterChangedEvent), "playerCounterChanged")]
[JsonDerivedType(typeof(EnduringStoryEvent), "enduringStory")]
[JsonDerivedType(typeof(ExtraPhaseAddedEvent), "extraPhaseAdded")]
[JsonDerivedType(typeof(AttackerAddedEvent), "attackerAdded")]
[JsonDerivedType(typeof(StateBasedActionsEvent), "sba")]
[JsonDerivedType(typeof(TokenCeasedEvent), "tokenCeased")]
[JsonDerivedType(typeof(CommanderReturnDeclinedEvent), "commanderReturnDeclined")]
[JsonDerivedType(typeof(PlayPermissionGrantedEvent), "playPermissionGranted")]
[JsonDerivedType(typeof(ExileLinkCreatedEvent), "exileLinkCreated")]
[JsonDerivedType(typeof(ExileLinkEndedEvent), "exileLinkEnded")]
[JsonDerivedType(typeof(ExileLookerAddedEvent), "exileLookerAdded")]
[JsonDerivedType(typeof(LibraryScriedEvent), "scried")]
[JsonDerivedType(typeof(LibraryBottomedEvent), "libraryBottomed")]
[JsonDerivedType(typeof(PlayPermissionEndedEvent), "playPermissionEnded")]
[JsonDerivedType(typeof(GameEndedEvent), "ended")]
[JsonDerivedType(typeof(AbilityActivatedEvent), "abilityActivated")]
[JsonDerivedType(typeof(PlayerTurnBeganEvent), "turnBegan")]
[JsonDerivedType(typeof(ManaAbilityActivatedEvent), "manaAbilityActivated")]
[JsonDerivedType(typeof(AttachedEvent), "attached")]
[JsonDerivedType(typeof(CardsRevealedEvent), "cardsRevealed")]
[JsonDerivedType(typeof(ActivationReversedEvent), "activationReversed")]
[JsonDerivedType(typeof(AttackReversedEvent), "attackReversed")]
public abstract record GameEvent(int Seq);

// --- setup (v2: Version carried; shuffle states its resulting order) ---
public sealed record GameCreatedEvent(int Seq, int Version, ulong Seed, int PlayerCount, List<List<string>> Decklists, List<string> PlayerNames, List<string>? Commanders = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] List<string?>? Partners = null,
    // CZ (0.3.23, CR 903.6/903.7/702.124b): command-zone mode. Per player, the commander cards (0-2 definition ids) that begin
    // in the command zone, and the starting life. Both omitted when absent (old logs keep their bytes and hash).
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] List<List<string>>? CommandZone = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? StartingLife = null) : GameEvent(Seq); // D1: additive (old logs replay unchanged)
/// <summary>I (0.3.16, CR 701.20a/701.23e): cards were revealed by an instruction that says so. Not a zone change (701.20b);
/// the applier records nothing (a logged fact; nothing in the vocabulary triggers on it).</summary>
public sealed record CardsRevealedEvent(int Seq, int PlayerIndex, ImmutableArray<int> CardIds, int? CauseStackId) : GameEvent(Seq);
public sealed record LibraryShuffledEvent(int Seq, int PlayerIndex, ImmutableArray<int> ResultingOrder, ulong NewRngS) : GameEvent(Seq);
public sealed record MulliganTakenEvent(int Seq, int PlayerIndex) : GameEvent(Seq); // counter only; moves/shuffle/draws are separate facts
public sealed record MulliganKeptEvent(int Seq, int PlayerIndex) : GameEvent(Seq);

/// <summary>D98 (734.1): an activation that could no longer be paid was taken back: what the activation event (<paramref name="ActivationSeq"/>) did is undone.
/// StackId is null for a mana ability. The mana made meanwhile stays.</summary>
public sealed record ActivationReversedEvent(int Seq, int ActivationSeq, int? StackId, int Player, int SourceObjectId, int AbilityIndex, bool OncePerTurn, bool Equip, ImmutableArray<int> DroppedTriggers) : GameEvent(Seq)
{
    /// <summary>D107 (606.3): a loyalty ability: the permanent's one loyalty activation this turn (a fact, I3).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Loyalty { get; init; }
}
/// <summary>D98 (734.1, 508.1): a declaration of attackers whose cost could no longer be paid was taken back; the player declares again.</summary>
public sealed record AttackReversedEvent(int Seq, int DeclaredSeq, int Player, ImmutableArray<AttackedBefore> Attackers, ImmutableArray<int> DroppedTriggers) : GameEvent(Seq);
/// <summary>One attacker as it was before: the turn it last attacked, and whether the declaration tapped it.</summary>
public sealed record AttackedBefore(int ObjectId, int AttackedTurn, bool WasTappedForIt);

// --- turns ---
public sealed record TurnStartedEvent(int Seq, int TurnNumber, int ActivePlayer) : GameEvent(Seq);
/// <summary>0.3.1: the active player's turn began (follows TurnStartedEvent). Folds TurnMarks for 302.6/602.5a. A separate fact
/// (not a field on TurnStartedEvent) so pre-B logs, which lack it, rebuild to their recorded state hash.</summary>
public sealed record PlayerTurnBeganEvent(int Seq, int Player, int TurnNumber) : GameEvent(Seq);
/// <summary>0.3.1 (slice B1): an activated ability was put on the stack (602.2a), before its costs are paid. States the stack
/// item (id validated against NextStackId) and whether it spends a once-each-turn use (602.5b).</summary>
public sealed record AbilityActivatedEvent(int Seq, StackItem Item, bool OncePerTurn) : GameEvent(Seq)
{
    /// <summary>E9a: an equip ability (702.6), counted for "the first equip ability you activate each turn" (a fact, I3).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Equip { get; init; }
    /// <summary>D107 (606.3): a loyalty ability: the permanent's one loyalty activation this turn (a fact, I3).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Loyalty { get; init; }
}
/// <summary>0.3.2 (slice B2): a mana ability was activated (605.3b: no stack). Logged before its costs, for the audit trail
/// and the once-each-turn use (602.5b).</summary>
public sealed record ManaAbilityActivatedEvent(int Seq, int Player, int SourceObjectId, int AbilityIndex, bool OncePerTurn) : GameEvent(Seq)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? X { get; init; } // 107.3a (D96)
}
public sealed record StepAdvancedEvent(int Seq, TurnStep NewStep) : GameEvent(Seq);

// --- mana / tapping ---
/// <summary>0.3.38 (D72): <paramref name="Tag"/> set = the mana goes to a tagged pile (a restriction or a rider; serialised only then).</summary>
public sealed record ManaAddedEvent(int Seq, int PlayerIndex, ManaColor Color, int Amount,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ManaPile? Tag = null) : GameEvent(Seq);
/// <summary>A payment's result. 0.3.38 (D72): the half paid for each hybrid symbol and the tagged piles spent, recorded for the
/// reader (the applier installs NewPool only); serialised only when present.</summary>
public sealed record ManaPoolSetEvent(int Seq, int PlayerIndex, ManaPool NewPool,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<string> HybridAs = default,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<PileUse> Spent = default) : GameEvent(Seq);
public sealed record ObjectTappedEvent(int Seq, int ObjectId, bool Tapped) : GameEvent(Seq);

/// <summary>AE (I20, CR 701.3): an attachment becomes attached to <paramref name="NewHost"/>, or unattached when it is null.
/// Appended only by GameEngine.AttachObject / UnattachObject; a direct append, never routed (no replacement can match it).
/// <paramref name="OldHost"/> is the live host before (EffectHooks.HostOf), audit only. Reasons: "equip", "sba 704.5n".</summary>
public sealed record AttachedEvent(int Seq, int AttachmentId, Target? OldHost, Target? NewHost, string Reason, int? CauseStackId) : GameEvent(Seq);
public sealed record UntapAllEvent(int Seq, int PlayerIndex,
    // E10 (502.3, 701.43a): exactly what untapped, and what stayed tapped because this player exerted it. Both null: every tapped
    // permanent stored under this player untapped (the event as it was before 0.3.59; written while that is the whole story).
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? Untapped = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? StayedTapped = null) : GameEvent(Seq);
/// <summary>E10 (701.43a): a player exerted a permanent: it doesn't untap during that player's next untap step.</summary>
public sealed record PermanentExertedEvent(int Seq, int ObjectId, int PlayerIndex) : GameEvent(Seq);
/// <summary>D105 (701.15a): a player goaded a creature, until their next turn.</summary>
public sealed record PermanentGoadedEvent(int Seq, int ObjectId, int PlayerIndex) : GameEvent(Seq);
/// <summary>D105 (510.1a): a creature assigns no combat damage in the turn with this number.</summary>
public sealed record CombatDamageWithheldEvent(int Seq, int ObjectId, int TurnNumber) : GameEvent(Seq);
/// <summary>D117 (508.1c): a creature can't attack these players, or planeswalkers they control, in this combat of the turn (Combat: the turn's combat phases counted from 1).</summary>
public sealed record AttackBarredEvent(int Seq, int ObjectId, ImmutableArray<int> Players, int TurnNumber, int Combat) : GameEvent(Seq);

// --- zones (v2: first-class facts; IDs stated by engine, never generated here) ---
/// <summary>
/// THE zone-change fact. OldObjectId must exist in FromZone; NewObject carries the
/// engine-allocated new identity (Id must equal state NextObjectId). CauseStackId is
/// the resolving stack object that caused the move (null for SBA/turn actions).
/// LastKnown snapshots the object as it was before the move.
/// </summary>
public sealed record ObjectMovedZoneEvent(int Seq, int OldObjectId, GameObject NewObject, Zone FromZone, int? CauseStackId, string Reason, LastKnownInfo LastKnown, bool InsertLibraryTop = false) : GameEvent(Seq)
{
    /// <summary>D109 (401.7): into a library: how many cards stay above it (all of them when there are fewer). Null: the bottom, or the top with InsertLibraryTop.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? LibraryBeneath { get; init; }
}
/// <summary>One discrete draw: top-of-library OldObjectId becomes hand object NewObjectId.</summary>
public sealed record CardDrawnEvent(int Seq, int PlayerIndex, int OldObjectId, int NewObjectId) : GameEvent(Seq);
public sealed record DrawAttemptedEmptyEvent(int Seq, int PlayerIndex) : GameEvent(Seq);
/// <summary>Land play count (116.2a, one per turn). Engine states the new count; applier installs it.</summary>
public sealed record LandPlayedEvent(int Seq, int PlayerIndex, int NewLandsPlayed) : GameEvent(Seq);

// --- stack (v2: moves are ObjectMovedZoneEvents; resolution markers only pop) ---
/// <summary>Spell announcement. The hand-to-stack object move is a separate prior event; StackObjectId must exist in Zone.Stack.</summary>
public sealed record SpellCastEvent(int Seq, int StackId, int Controller, string DefinitionId, int StackObjectId, ImmutableArray<Target> Targets,
    // F (0.3.13, CR 716.3): cast as an Adventure; DefinitionId is then the Adventure's definition. Serialized only when true.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool AsAdventure = false,
    // CZ (0.3.23, CR 903.8): cast from the command zone (the applier counts it for the tax). Serialized only when true.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool FromCommandZone = false,
    // 0.3.38 (D72, 106.6): keywords a rider on the mana spent grants the permanent this spell becomes, until end of turn (400.7a).
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<string> ManaRiders = default) : GameEvent(Seq)
{
    /// <summary>The modes, their targets and the promised opponent (601.2b, D95). Serialized only when there is such a choice.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CastChoices? Choices { get; init; }
}
/// <summary>F (0.3.13, CR 716.3d): as an Adventure spell resolved, its controller exiled it; Player may play the exiled card
/// ObjectId (its new id, 400.7) for as long as it remains exiled. Emitted right after the committed stack-to-exile move.</summary>
public sealed record PlayPermissionGrantedEvent(int Seq, int ObjectId, int Player, string Rule,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool FromGraveyard = false, // 0.3.42 (§6, 601.3): Norika
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool UntilEndOfTurn = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Play = false, // D99: see PlayPermission
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Until = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int GrantedTurn = 0) : GameEvent(Seq);
/// <summary>0.3.42 (v0.28, §6; 514.2): a play permission's time ended. Removes the entry. Until (D99): which of the player's entries for the card; null: "this turn".</summary>
public sealed record PlayPermissionEndedEvent(int Seq, int ObjectId, int Player, string Reason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Until = null) : GameEvent(Seq);
/// <summary>A trigger was created (603.2). Appends to state QueuedTriggers. Never re-detected on replay.</summary>
public sealed record TriggerQueuedEvent(int Seq, QueuedTrigger Trigger) : GameEvent(Seq);
/// <summary>A queued trigger goes on the stack (603.3). Consumes the queue entry.</summary>
public sealed record TriggerPlacedEvent(int Seq, int TriggerId, int StackId, int Controller, string DefinitionId, int SourceObjectId, string TriggerName, ImmutableArray<Target> Targets, string? ConditionControlsDef = null, bool FromDelayed = false, CardEffect Effect = CardEffect.None, int EffectValue = 0, TurnStep? DelayedUntilStep = null, string? EffectTargetPlayer = null, bool RequiresCommander = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ManaColor? ManaColor = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SearchSpec? Search = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? Pump = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? TokenId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? TargetSpec = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Condition = null) : GameEvent(Seq) // 0.3.37: a v0.6 intervening-if; 0.3.29: "you may"; 0.3.28: a chosen target's selector; 0.3.27: a triggered token; 0.3.26: a triggered pump; G1: a triggered addMana's color; I: a triggered search; 0.3.25: a computed amount
{
    /// <summary>D118 (704.5s): the number of the chapter ability of a Saga that this is; 0 for every other ability.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int Chapter { get; init; }
}
/// <summary>A queued trigger was dropped (intervening-if false at placement). Consumes the queue entry.</summary>
public sealed record TriggerDroppedEvent(int Seq, int TriggerId, string Reason) : GameEvent(Seq);
public enum SpellOutcome { EnterBattlefield, Draw, Destroy, Counter, Fizzle, AbilityDraw, AbilityLife, Delayed, None, Damage, LifeLoss, Token, Counters, ZoneChange, AbilityDamage, AbilityLifeLoss, MassDestroy, Copy, CopyToken, AbilityEffects }
/// <summary>Thin resolution marker: pops StackId. All object moves/draws are separate events.</summary>
public sealed record SpellResolvedEvent(int Seq, int StackId, SpellOutcome Outcome, int? TargetObjectId, int? TargetStackId) : GameEvent(Seq);
/// <summary>A delayed trigger was created at resolution (603.7). Appends to state DelayedTriggers.</summary>
public sealed record DelayedTriggerCreatedEvent(int Seq, DelayedTrigger Delayed) : GameEvent(Seq);
/// <summary>A due delayed trigger fired (removed from state DelayedTriggers; queue follows as TriggerQueuedEvent).</summary>
public sealed record DelayedTriggerFiredEvent(int Seq, int TriggerId) : GameEvent(Seq);
/// <summary>A continuous effect (611) was created (static ability entering with
/// its source, or resolution granting one). Appends the entry — carrying its
/// engine-allocated id and timestamp — to state ContinuousEffects.</summary>
public sealed record ContinuousCreatedEvent(int Seq, ContinuousEffectEntry Effect) : GameEvent(Seq);
/// <summary>An until-end-of-turn continuous effect ended (cleanup 514.2). Removes the entry.</summary>
public sealed record ContinuousExpiredEvent(int Seq, int EffectId, string Reason) : GameEvent(Seq);
/// <summary>A continuous effect retired because its source left the battlefield
/// (611.2a static-source semantics). Removes the entry.</summary>
public sealed record ContinuousRetiredEvent(int Seq, int EffectId, string Reason) : GameEvent(Seq);
/// <summary>A replacement effect (614-616) was created (permanent with a
/// replacement ability entering the battlefield). Appends the entry — carrying
/// its engine-allocated id, timestamp (= entering event's Seq), and installed
/// shield amount — to state ReplacementEffects.</summary>
public sealed record ReplacementCreatedEvent(int Seq, ReplacementEntry Effect) : GameEvent(Seq);
/// <summary>An until-end-of-turn replacement ended (cleanup 514.2). Removes the entry.</summary>
public sealed record ReplacementExpiredEvent(int Seq, int EffectId, string Reason) : GameEvent(Seq);
/// <summary>A replacement retired because its source left the battlefield,
/// or because its shield was exhausted. Removes the entry.</summary>
public sealed record ReplacementRetiredEvent(int Seq, int EffectId, string Reason) : GameEvent(Seq);
/// <summary>A replacement applied to one event (614-616, 615 for shields).
/// TargetEventSeq is the Seq of the event it modified (or would have: skip
/// applications cite the dropped event's reserved Seq). NewRemaining carries
/// the shield's unspent amount after this application (preventDamage only);
/// the applier installs it, so shield state is purely a fold of logged facts.</summary>
/// 0.3.42 (D76): Dealing = the simultaneous dealing a redirect was applied in (stored on the entry as ConsumedDealing; omitted otherwise).
public sealed record ReplacementAppliedEvent(int Seq, int ReplacementId, int TargetEventSeq, string Kind, int? NewRemaining, string Note,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Dealing = null) : GameEvent(Seq);
/// <summary>A permanent entered as a copy of another (CR 707; copy slice).
/// Appends the entry — carrying its engine-allocated id, timestamp (= entering
/// event's Seq), ultimate copied definition, and 707.2 exceptions — to state
/// CopyEffects. Later reads overlay the object's printed characteristics.</summary>
public sealed record CopiedEvent(int Seq, CopyEntry Entry) : GameEvent(Seq);
/// <summary>A copy entry retired because its object left the battlefield
/// (a zone change is a new identity; the copy does not follow). Removes the entry.</summary>
public sealed record CopyRetiredEvent(int Seq, int EffectId, string Reason) : GameEvent(Seq);
/// <summary>A spell was copied onto the stack (CR 707.10; copy slice). The copy
/// is NOT cast (no cast-time decisions): the applier adds the stated stack
/// object (flagged IsCopy: 707.10a, it ceases to exist instead of leaving
/// the stack for a zone) and a Spell stack item with the stated targets
/// under the copy controller's control.</summary>
public sealed record SpellCopiedEvent(int Seq, GameObject Copy, int CopyStackId, int Controller, ImmutableArray<Target> Targets, int SourceStackId) : GameEvent(Seq)
{
    /// <summary>707.10: the copied spell's modes and gift, with the copy's own targets for each mode.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CastChoices? Choices { get; init; }
}
/// <summary>D116 (707.10): an ability on the stack was copied. The item is stated whole; it was neither activated nor triggered, so nothing counts it as either.</summary>
public sealed record AbilityCopiedEvent(int Seq, StackItem Item, int SourceStackId) : GameEvent(Seq);
/// <summary>D116 (115.7d): the targets a spell or ability on the stack has from now on, all of them, in order, as <paramref name="By"/> chose them. Written only if at least one is new.</summary>
public sealed record TargetsChangedEvent(int Seq, int StackId, int By, ImmutableArray<Target> Targets) : GameEvent(Seq)
{
    /// <summary>The same targets for each chosen mode, for a modal spell or ability.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<ImmutableArray<Target>>? ByMode { get; init; }
    /// <summary>The player each target is for, where the ability chose one for each opponent or for the defending player.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? Seats { get; init; }
}

// --- combat (Phase 2; declarations are first-class log facts for replay) ---
public sealed record AttackersDeclaredEvent(int Seq, int AttackingPlayer, ImmutableArray<AttackAssignment> Assignments) : GameEvent(Seq);
public sealed record BlockersDeclaredEvent(int Seq, int DefendingPlayer, ImmutableArray<BlockAssignment> Assignments) : GameEvent(Seq);
public sealed record BlockerOrderEvent(int Seq, int AttackerId, ImmutableArray<int> OrderedBlockerIds) : GameEvent(Seq);
public sealed record RemovedFromCombatEvent(int Seq, int ObjectId, string Reason) : GameEvent(Seq);
/// <summary>0.3.38 (ruling 41a321a-double-strike, 510.4, 702.4c-d, 702.7c): the first combat damage step began, and these attackers
/// and blockers had first strike or double strike then (read from the characteristics view, I21). The second step's dealers are the
/// remaining ones not in this set plus the remaining ones that have double strike then.</summary>
public sealed record FirstStrikeStepBeganEvent(int Seq, ImmutableArray<int> FirstOrDoubleStrikers) : GameEvent(Seq);
/// <summary>0.3.38 (701.20a, D71, walkthrough §2.3): PlayerIndex revealed hand card CardObjectId to stop an entry replacement of
/// the object EnteringOldObjectId was (614.12a). A public fact; the card stays in the hand (no state change).</summary>
public sealed record CardRevealedEvent(int Seq, int PlayerIndex, int CardObjectId, int EnteringOldObjectId) : GameEvent(Seq);
/// <summary>
/// Combat or ability damage, logged per source and recipient (simultaneous within a step).
/// Arithmetic only: recipient damage/life adjusted by Amount; SourceController gains LifeGained (lifelink, stated).
/// </summary>
public sealed record DamageDealtEvent(int Seq, int SourceObjectId, int SourceController, int Amount, int? RecipientPlayerIndex, int? RecipientObjectId, bool IsCombat, int LifeGained, bool Deathtouch, int? CauseStackId,
    // CZ (0.3.23, CR 903.10a): combat damage dealt by the commander card with this key, stated by the engine from the source's own
    // object (the key is not a characteristic). Only on combat damage (ValidateState). Serialized only when set.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? CommanderKey = null,
    // 0.3.42 (D76, 120.4c): the life a player recipient loses when a result-stage replacement changed it (Worship); Amount stays the
    // damage dealt (lifelink, commander damage and dealt-damage triggers read it). Omitted when null: life loss = Amount.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? LifeLoss = null) : GameEvent(Seq)
{
    /// <summary>D100 (608.2h, 113.7a): the colours a source that has left last had, stated by the engine; absent while the source is there, and for a colourless one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<string>? GoneColors { get; init; }
    /// <summary>D107 (120.3c, 306.8): how many loyalty counters a planeswalker loses to it (never more than it has); absent for any other recipient.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? LoyaltyLost { get; init; }
    /// <summary>D107 (120.3e): no damage is marked: the recipient is a planeswalker and not a creature. Absent otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public bool Unmarked { get; init; }
}
/// <summary>
/// A token entered the battlefield under a player's control (one-shot createToken).
/// Tokens have no previous zone, so they are created (not moved) by this additive fact.
/// </summary>
public sealed record TokenCreatedEvent(int Seq, GameObject Token, string Reason, int? CauseStackId) : GameEvent(Seq);
/// <summary>+1/+1 counter change (absolute). Engine states the new count; applier installs it.</summary>
/// 0.3.37 (v0.26, 122.1j): Kind "hone" = the new count of hone counters instead (absent = +1/+1, old logs keep their bytes).
public sealed record CounterChangedEvent(int Seq, int ObjectId, int NewPlusOneCounters,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Kind = null) : GameEvent(Seq);

// --- life / damage (absolute sets; combat uses DamageDealtEvent) ---
public sealed record LifeChangedEvent(int Seq, int PlayerIndex, int NewLife) : GameEvent(Seq);
public sealed record DamageMarkedEvent(int Seq, int ObjectId, int NewDamage) : GameEvent(Seq);

// --- players ---
public sealed record PlayerLostEvent(int Seq, int PlayerIndex, string Reason) : GameEvent(Seq);
public sealed record PlayerLeftEvent(int Seq, int PlayerIndex) : GameEvent(Seq);
/// <summary>D112 (726.1, 726.3): this player is the monarch from now on, and whoever was is not.</summary>
public sealed record MonarchEvent(int Seq, int PlayerIndex, int? CauseStackId, string Reason) : GameEvent(Seq);
public sealed record PriorityPassedEvent(int Seq, int PlayerIndex) : GameEvent(Seq);
public sealed record PriorityResetEvent(int Seq, int NewPriorityPlayer) : GameEvent(Seq);
public sealed record CoinFlippedEvent(int Seq, int PlayerIndex, bool Result, ulong NewRngS) : GameEvent(Seq);
/// <summary>0.3.30 (CR 706.1): one roll instruction — `Results` are the natural results of its dice (706.2: no modifiers yet), drawn
/// from the game's seeded stream; the event states both the results and the stream's new state (I8, like a shuffle), so replay reads
/// them from the log. One event per instruction: "whenever you roll one or more dice" triggers once per event.</summary>
public sealed record DiceRolledEvent(int Seq, int PlayerIndex, int Sides, ImmutableArray<int> Results, ulong NewRngS) : GameEvent(Seq)
{
    /// <summary>D109 (706.6): the rolls that are ignored: for every rule they were never rolled, so Results holds only the kept dice. Stated because the stream moved on for them too.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? Ignored { get; init; }
    /// <summary>D116 (706.2): the number added to what the die shows, negative too: the result is both together. Absent: nothing said to add one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Added { get; init; }
    /// <summary>D121: the card whose effect rolled, and its object then: a fact for the players, read by no rule. Null on an older log.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DefinitionId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SourceObjectId { get; init; }
}
/// <summary>0.3.38 (v0.27, walkthrough 2026-12-12-batch3 §5): an object chosen at random among the objects a selector matched as the
/// effect resolved (not targeting). The pick is drawn from the game's seeded stream and stated here with its new state (I8, the
/// DiceRolledEvent pattern), so replay reads it from the log. Among lists the candidates in battlefield order.</summary>
public sealed record RandomChosenEvent(int Seq, ImmutableArray<int> Among, int Chosen, ulong NewRngS) : GameEvent(Seq);
/// <summary>0.3.38 (v0.27, §4, D73; 701.27a, 701.27c): a permanent turned over: the same object, now with the given face up
/// (DefinitionId names that face's definition); effects, counters, damage and attachments stay. A fact (I3), applied as a pure
/// update (I4).</summary>
public sealed record TransformedEvent(int Seq, int ObjectId, string DefinitionId, bool Transformed, int TransformCount) : GameEvent(Seq);
public sealed record ExtraTurnAddedEvent(int Seq, int PlayerIndex) : GameEvent(Seq);
public sealed record StepSkippedEvent(int Seq, TurnStep Step) : GameEvent(Seq);
/// <summary>Audit trail: every answered decision request is logged with request + response. No state change.</summary>
public sealed record DecisionLoggedEvent(int Seq, DecisionRequest Request, DecisionResponse Response) : GameEvent(Seq)
{
    /// <summary>0.3.42 (ruling dc162a4 review Q3): a note on how the engine judged the answer, e.g. that the 509.1c maximum was found by
    /// the bounded greedy search (a declared approximation). Null almost always; never serialized when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
    /// <summary>1.39.0 (D126): the running loop gave this answer, as it was given in the recorded round. A replay that feeds answers to a new game leaves these out: the accepted proposal makes them again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool ByLoop { get; init; }
}
/// <summary>D126 (733.2a): a player proposes to repeat what they did since log entry <paramref name="From"/>, <paramref name="Times"/> times. No state change; the players' answers follow as decisions.</summary>
public sealed record LoopProposedEvent(int Seq, int PlayerIndex, int From, int Times) : GameEvent(Seq);
/// <summary>D126 (733.2c): the proposer's loop is over after this many whole rounds, and why; <paramref name="StoppedBy"/>: who had named this place. No state change.</summary>
public sealed record LoopEndedEvent(int Seq, int PlayerIndex, int Rounds, string Reason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StoppedBy = null) : GameEvent(Seq);
/// <summary>0.3.42 (v0.28, D78; 509.1c): "target creature blocks it this turn if able" (Grappling Hook): a requirement that
/// <paramref name="BlockerId"/> block <paramref name="AttackerId"/> this turn. Folded into GameState.BlockRequirements; cleared at turn start.</summary>
/// <summary>0.3.42 (v0.28, §4; 101.2): <paramref name="PlayerIndex"/> can't cast spells for the rest of this turn (Silence), made by
/// the resolution of stack object <paramref name="SourceStackId"/>; the player set ("your opponents") is fixed at resolution.</summary>
public sealed record CastProhibitedEvent(int Seq, int PlayerIndex, int SourceStackId) : GameEvent(Seq);
/// <summary>E8a row 1 (702.195a): this player has an enduring story for the rest of the game.</summary>
public sealed record PlayerCounterChangedEvent(int Seq, int PlayerIndex, string Kind, int NewCount) : GameEvent(Seq); // E9b (122.1): absolute (I3); poison is the only kind modelled
public sealed record EnduringStoryEvent(int Seq, int PlayerIndex) : GameEvent(Seq);
/// <summary>E8a row 8 (305.2): the player may play Count additional lands this turn. Several add up.</summary>
public sealed record AdditionalLandEvent(int Seq, int PlayerIndex, int Count, int SourceStackId) : GameEvent(Seq);
/// <summary>0.3.42 (v0.28, §5; 500.8): an additional combat phase will follow this one (Genji Glove), made by the resolving ability.</summary>
public sealed record ExtraPhaseAddedEvent(int Seq, int SourceStackId) : GameEvent(Seq);
/// <summary>0.3.42 (v0.28, §9; 508.4, 702.116a): a permanent was put onto the battlefield attacking DefenderPlayerIndex (myriad): it
/// joins the combat's attackers without being declared (no attack triggers, no attack costs, not counted for "attacks alone").</summary>
public sealed record AttackerAddedEvent(int Seq, int AttackerId, int DefenderPlayerIndex) : GameEvent(Seq)
{
    /// <summary>D114 (508.4): the planeswalker it entered attacking, or null (the player).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PlaneswalkerId { get; init; }
}

/// <summary>0.3.49 (v0.33, D84; 610.3): an effect linked the cards it exiled to a later return (the link's id is this event's Seq).</summary>
public sealed record ExileLinkCreatedEvent(int Seq, int SourceObjectId, int Controller, ImmutableArray<int> ExiledIds, string Under, string Rule) : GameEvent(Seq)
{
    /// <summary>D110: face-down cards (ExileLink.FaceDown) and who may look at them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FaceDown { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Lookers { get; init; }
}
/// <summary>D110 (406.3): this player may look at the link's face-down cards from now on (they control the permanent that exiled them).</summary>
public sealed record ExileLookerAddedEvent(int Seq, int LinkId, int Player) : GameEvent(Seq);
/// <summary>0.3.49: a link ended (its return is happening now, 610.3; or nothing is left to return). The moves follow as their own events.</summary>
public sealed record ExileLinkEndedEvent(int Seq, int LinkId, string Rule) : GameEvent(Seq);
/// <summary>0.3.50 (v0.34; 701.22a, 701.22d): a player scried <paramref name="Count"/>: of the top cards they looked at, Top went back on
/// top (Top[0] is the new top card) and Bottom to the bottom (the last of Bottom is the new bottom card). Not a zone change (the
/// cards stay in the library, 701.22a). Empty lists: the library was empty, the scry still happened (701.22d, 609.3). The ids are in a
/// hidden zone: no player view shows them (I24, P2; PlayerView never carries library ids).</summary>
public sealed record LibraryScriedEvent(int Seq, int PlayerIndex, int Count, ImmutableArray<int> Top, ImmutableArray<int> Bottom) : GameEvent(Seq);
/// <summary>E8b: looked-at cards put on the bottom of their owner's library in a random order: Bottom states the order (its last one is the new
/// bottom card) and NewRngS the stream's new state (I8, the DiceRolledEvent pattern). Not a shuffle (701.24a). No player view shows it.</summary>
public sealed record LibraryBottomedEvent(int Seq, int PlayerIndex, ImmutableArray<int> Bottom, ulong NewRngS) : GameEvent(Seq);
public sealed record BlockRequirementCreatedEvent(int Seq, int BlockerId, int AttackerId, int SourceStackId) : GameEvent(Seq);
/// <summary>509.1c, 611.2c: "all creatures your opponents control able to block <paramref name="AttackerId"/> this turn do so": <paramref name="Player"/> is
/// the "you"; which creatures those are is read at each declaration. Folded into GameState.BlockAllRequirements; cleared with BlockRequirements.</summary>
public sealed record BlockAllRequirementCreatedEvent(int Seq, int AttackerId, int Player, int SourceStackId) : GameEvent(Seq);
/// <summary>702.11c: a player gained hexproof until end of turn (On), or it ended at cleanup (514.2).</summary>
public sealed record PlayerHexproofEvent(int Seq, int PlayerIndex, bool On) : GameEvent(Seq);
/// <summary>One state-based action of a 704.3 check: an unattach or a move (ObjectId) or a loss (PlayerIndex), with its rule.</summary>
public sealed record SbaAction(string Rule, int? ObjectId, int? PlayerIndex);
/// <summary>D1 Part C (704.3, ruling 368d9d7 Q4): the start of one simultaneous state-based-action event. Lists every action the
/// check gathered from the state before it, in the order performed (704.5n unattaches, then 704.5d token ceases in id order, then moves, in battlefield order, then
/// losses in seat order); the
/// member events follow. Audit only: the applier changes nothing.</summary>
public sealed record StateBasedActionsEvent(int Seq, ImmutableArray<SbaAction> Actions) : GameEvent(Seq);
/// <summary>E1 (0.3.12; CR 111.7, 704.5d): a token in a zone other than the battlefield ceased to exist, as a state-based action.
/// Not a zone change (I5): the object leaves the game state, so nothing triggers on it (its zone-change triggers already
/// triggered on the move that put it there, 111.7's note). The applier removes the object and its id from `Zone`'s list.</summary>
public sealed record TokenCeasedEvent(int Seq, int ObjectId, Zone Zone) : GameEvent(Seq);
/// <summary>CZ (0.3.23, CR 704.6d): at a state-based-action check, the owner of commander ObjectId (in a graveyard or exile) did
/// not put it into the command zone. Sets the object's CommanderReturnDeclined flag: it isn't offered again until it moves.</summary>
public sealed record CommanderReturnDeclinedEvent(int Seq, int ObjectId) : GameEvent(Seq);
public sealed record GameEndedEvent(int Seq, int? Winner) : GameEvent(Seq);

/// <summary>Pure fold: Apply(state, event) = new state. No Cards database, no RNG calls, no ID generation.</summary>
public static class EventApplier
{
    public static GameState Apply(GameState s, GameEvent ev)
    {
        // NOTE: no replacement hook here. The engine proposes events through
        // EffectHooks.Propose BEFORE committing them to the log; replay folds the
        // logged (post-replacement) events verbatim, never re-running detection.
        return ev switch
        {
            GameCreatedEvent e => ApplyCreated(s, e),
            LibraryShuffledEvent e => ApplyShuffled(s, e),
            MulliganTakenEvent e => ApplyMulliganTaken(s, e),
            MulliganKeptEvent e => ApplyMulliganKept(s, e),
            TurnStartedEvent e => ApplyTurnStarted(s, e),
            StepAdvancedEvent e => ApplyStep(s, e),
            ManaAddedEvent e => ApplyManaAdded(s, e),
            ManaPoolSetEvent e => ApplyManaSet(s, e),
            ObjectTappedEvent e => ApplyTapped(s, e),
            AttachedEvent e => ApplyAttached(s, e),
            UntapAllEvent e => ApplyUntapAll(s, e),
            PermanentExertedEvent e => s.Objects.TryGetValue(e.ObjectId, out var xo) ? s with { Objects = s.Objects.SetItem(e.ObjectId, xo with { ExertedBy = xo.ExertedBy | 1 << e.PlayerIndex }) } : s, // E10
            ClassLevelChangedEvent e => s with { Objects = s.Objects.SetItem(e.ObjectId, s.Objects[e.ObjectId] with { ClassLevel = e.Level }) }, // D109
            PreparedEvent e => Prepared.Apply(s, e), // D119
            UnpreparedEvent e => Prepared.Apply(s, e), // D119
            PermanentGoadedEvent e => s.Objects.TryGetValue(e.ObjectId, out var go) ? s with { Objects = s.Objects.SetItem(e.ObjectId, go with { GoadedBy = go.GoadedBy | 1 << e.PlayerIndex }) } : s, // D105
            AttackTaxedEvent e => s with { Players = s.Players.SetItem(e.Player, s.Players[e.Player] with { AttackTaxes = (s.Players[e.Player].AttackTaxes ?? ImmutableList<AttackTax>.Empty).Add(new AttackTax(e.Cost, e.UntilTurnOf)) }) }, // D118
            AttackBarredEvent e => s.Objects.TryGetValue(e.ObjectId, out var ao) ? s with { Objects = s.Objects.SetItem(e.ObjectId, ao with { AttackBar = new AttackBar(e.Players.Aggregate(
                ao.AttackBar is { } had && had.TurnNumber == e.TurnNumber && had.Combat == e.Combat ? had.Players : 0, (bits, p) => bits | 1 << p), e.TurnNumber, e.Combat) }) } : s, // D117
            CombatDamageWithheldEvent e => s.Objects.TryGetValue(e.ObjectId, out var wo) ? s with { Objects = s.Objects.SetItem(e.ObjectId, wo with { NoCombatDamageTurn = e.TurnNumber }) } : s, // D105
            ObjectMovedZoneEvent e => ApplyZoneMove(s, e),
            CardDrawnEvent e => ApplyDraw(s, e),
            DrawAttemptedEmptyEvent e => ApplyDrawEmpty(s, e),
            LandPlayedEvent e => ApplyLandPlayed(s, e),
            SpellCastEvent e => ApplyCast(s, e),
            TriggerQueuedEvent e => ApplyTriggerQueued(s, e),
            TriggerPlacedEvent e => ApplyTriggerPlaced(s, e),
            TriggerDroppedEvent e => ApplyTriggerDropped(s, e),
            SpellResolvedEvent e => ApplyResolved(s, e),
            DelayedTriggerCreatedEvent e => ApplyDelayedCreated(s, e),
            DelayedTriggerFiredEvent e => ApplyDelayedFired(s, e),
            ContinuousCreatedEvent e => ApplyContinuousCreated(s, e),
            ContinuousExpiredEvent e => ApplyContinuousRemoved(s, e.EffectId, "expired"),
            ContinuousRetiredEvent e => ApplyContinuousRemoved(s, e.EffectId, "retired"),
            ReplacementCreatedEvent e => ApplyReplacementCreated(s, e),
            ReplacementExpiredEvent e => ApplyReplacementRemoved(s, e.EffectId, "expired"),
            ReplacementRetiredEvent e => ApplyReplacementRemoved(s, e.EffectId, "retired"),
            ReplacementAppliedEvent e => ApplyReplacementApplied(s, e),
            CopiedEvent e => ApplyCopied(s, e),
            CopyRetiredEvent e => ApplyCopyRemoved(s, e.EffectId, "retired"),
            SpellCopiedEvent e => ApplySpellCopied(s, e),
            AbilityCopiedEvent e => e.Item.StackId != s.NextStackId ? throw new InvalidOperationException($"AbilityCopied: stack id {e.Item.StackId} != NextStackId {s.NextStackId}.")
                : s with { NextStackId = s.NextStackId + 1, Stack = s.Stack.Add(e.Item) },
            TargetsChangedEvent e => s with { Stack = s.Stack.Select(i => i.StackId == e.StackId ? GameEngine.WithTargetsOf(i, e.Targets, e.ByMode, e.Seats) : i).ToImmutableArray() },
            AttackersDeclaredEvent e => ApplyAttackers(s, e),
            BlockersDeclaredEvent e => ApplyBlockers(s, e),
            BlockerOrderEvent e => ApplyBlockerOrder(s, e),
            RemovedFromCombatEvent e => ApplyRemovedCombat(s, e),
            FirstStrikeStepBeganEvent e => s.Combat == null ? s : s with { Combat = s.Combat with { FirstStepStrikers = e.FirstOrDoubleStrikers.ToImmutableHashSet() } },
            DamageDealtEvent e => ApplyDamageDealt(s, e),
            TokenCreatedEvent e => ApplyTokenCreated(s, e),
            CounterChangedEvent e => ApplyCounters(s, e),
            LifeChangedEvent e => ApplyLife(s, e),
            DamageMarkedEvent e => ApplyDamage(s, e),
            PlayerLostEvent e => ApplyLost(s, e),
            PlayerLeftEvent e => ApplyLeft(s, e),
            MonarchEvent e => s with { Monarch = e.PlayerIndex },
            PriorityPassedEvent e => ApplyPass(s, e),
            PriorityResetEvent e => s with { PriorityPlayer = e.NewPriorityPlayer, PassCount = 0 },
            CoinFlippedEvent e => ApplyCoin(s, e),
            DiceRolledEvent e => s with { Rng = new RngState(e.NewRngS) },
            RandomChosenEvent e => s with { Rng = new RngState(e.NewRngS) },
            TransformedEvent e => ApplyTransformed(s, e),
            ExtraTurnAddedEvent e => s with { ExtraTurns = s.ExtraTurns.Add(e.PlayerIndex) },
            StepSkippedEvent e => s with { StepsSkippedThisTurn = s.StepsSkippedThisTurn.Add(e.Step) },
            DecisionLoggedEvent e => s,
            LoopProposedEvent or LoopEndedEvent => s, // D126: what happens in between is logged as always
            BlockAllRequirementCreatedEvent e => s with { BlockAllRequirements = (s.BlockAllRequirements ?? ImmutableList<BlockAllRequirement>.Empty).Add(new BlockAllRequirement(e.AttackerId, e.Player)) },
            PlayerHexproofEvent e => s with { Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with { HexproofThisTurn = e.On }) },
            AdditionalLandEvent e => s with { Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with { ExtraLandsThisTurn = Numbers.Add(s.Players[e.PlayerIndex].ExtraLandsThisTurn, e.Count) }) },
            PlayerCounterChangedEvent { Kind: "poison" } e => s with { Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with { PoisonCounters = e.NewCount }) },
            EnduringStoryEvent e => s with { Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with { HasEnduringStory = true }) },
            CastProhibitedEvent e => s with { Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with { CantCastThisTurn = true }) },
            ExtraPhaseAddedEvent => s with { ExtraCombats = s.ExtraCombats + 1 },
            AttackerAddedEvent e => s.Combat == null ? throw new InvalidOperationException($"AttackerAdded: no combat for {e.AttackerId}.")
                : s with { Combat = s.Combat with { Attackers = s.Combat.Attackers.Add(new AttackerDecl(e.AttackerId, e.DefenderPlayerIndex) { PlaneswalkerId = e.PlaneswalkerId }) } },
            BlockRequirementCreatedEvent e => s with { BlockRequirements = (s.BlockRequirements ?? ImmutableList<BlockAssignment>.Empty).Add(new BlockAssignment(e.BlockerId, e.AttackerId)) },
            CardRevealedEvent => s, // 0.3.38: a public fact (701.20a); the card stays where it is
            CardsRevealedEvent => s, // I: a logged fact only
            StateBasedActionsEvent e => s, // audit marker (D1 Part C)
            TokenCeasedEvent e => ApplyTokenCeased(s, e),
            CommanderReturnDeclinedEvent e => s.Objects.TryGetValue(e.ObjectId, out var cdo) && cdo.CommanderKey != null
                ? s with { Objects = s.Objects.SetItem(e.ObjectId, cdo with { CommanderReturnDeclined = true }) }
                : throw new InvalidOperationException($"CommanderReturnDeclined: {e.ObjectId} is not a commander."),
            ExileLinkCreatedEvent e => s with { ExileLinks = (s.ExileLinks ?? ImmutableList<ExileLink>.Empty).Add(new ExileLink(e.Seq, e.SourceObjectId, e.Controller, e.ExiledIds, e.Under) { FaceDown = e.FaceDown, Lookers = e.Lookers }) },
            ExileLookerAddedEvent e => s with { ExileLinks = s.ExileLinks?.Select(l => l.LinkId == e.LinkId ? l with { Lookers = l.Lookers | 1 << e.Player } : l).ToImmutableList() },
            LibraryScriedEvent e => ApplyScried(s, e),
            LibraryBottomedEvent e => s with { Rng = new RngState(e.NewRngS), Players = s.Players.SetItem(e.PlayerIndex, s.Players[e.PlayerIndex] with
                { Library = s.Players[e.PlayerIndex].Library.Where(id => !e.Bottom.Contains(id)).Concat(e.Bottom).ToImmutableArray() }) }, // E8b
            ExileLinkEndedEvent e => s with { ExileLinks = s.ExileLinks?.RemoveAll(l => l.LinkId == e.LinkId) is { Count: > 0 } rest ? rest : null },
            PlayPermissionGrantedEvent e => ApplyPermissionGranted(s, e),
            PlayPermissionEndedEvent e => ApplyPermissionEnded(s, e),
            GameEndedEvent e => s with { Status = GameStatus.Finished, Winner = e.Winner },
            AbilityActivatedEvent e => ApplyAbilityActivated(s, e),
            ActivationReversedEvent e => ApplyActivationReversed(s, e),
            AttackReversedEvent e => ApplyAttackReversed(s, e),
            ManaAbilityActivatedEvent e => e.OncePerTurn
                ? s with { ActivationsThisTurn = (s.ActivationsThisTurn ?? ImmutableList<ActivationUse>.Empty).Add(new ActivationUse(e.SourceObjectId, e.AbilityIndex)) }
                : s,
            PlayerTurnBeganEvent e => s with
            {
                TurnMarks = (s.TurnMarks ?? ImmutableList<TurnMark>.Empty).RemoveAll(m => m.Player == e.Player).Add(new TurnMark(e.Player, e.TurnNumber, e.Seq)),
            },
            _ => throw new InvalidOperationException($"Unknown event {ev.GetType().Name}"),
        };
    }

    private static GameState ApplyCreated(GameState s, GameCreatedEvent e)
    {
        if (e.Version != EventSchema.Version)
            throw new InvalidOperationException($"Log schema v{e.Version} unsupported (engine v{EventSchema.Version}).");
        var players = ImmutableArray.CreateBuilder<PlayerState>();
        var objs = ImmutableDictionary.CreateBuilder<int, GameObject>();
        int nextId = 1;
        for (int p = 0; p < e.PlayerCount; p++)
        {
            var lib = ImmutableArray.CreateBuilder<int>();
            foreach (var cardId in e.Decklists[p])
            {
                var o = new GameObject(nextId, cardId, p, p, Zone.Library);
                objs.Add(nextId, o);
                lib.Add(nextId);
                nextId++;
            }
            string name = p < e.PlayerNames.Count ? e.PlayerNames[p] : $"P{p}";
            string? cmdr = e.Commanders != null && p < e.Commanders.Count ? e.Commanders[p] : null;
            string? partner = e.Partners != null && p < e.Partners.Count ? e.Partners[p] : null;
            if (e.CommandZone != null && p < e.CommandZone.Count) // CZ: the cards state the designation (INT-7 identity reads it)
            {
                if (e.CommandZone[p].Count > 0) cmdr = e.CommandZone[p][0];
                if (e.CommandZone[p].Count > 1) partner = e.CommandZone[p][1];
            }
            players.Add(new PlayerState(p, name, e.StartingLife ?? 20, lib.ToImmutable(), ImmutableArray<int>.Empty,
                ImmutableArray<int>.Empty, ManaPool.Empty, 0, false, false, false, 0, false, 0, cmdr, partner));
        }
        // CZ (903.6): commander cards begin in the command zone, ids after every library, seat then list order. The key is the
        // card's setup id (903.3: an attribute of the card, carried across zone changes).
        var command = ImmutableArray.CreateBuilder<int>();
        if (e.CommandZone != null)
            for (int p = 0; p < e.PlayerCount && p < e.CommandZone.Count; p++)
                foreach (var cardId in e.CommandZone[p])
                {
                    objs.Add(nextId, new GameObject(nextId, cardId, p, p, Zone.Command) { CommanderKey = nextId });
                    command.Add(nextId);
                    nextId++;
                }
        var order = Enumerable.Range(0, e.PlayerCount).ToImmutableArray();
        return s with
        {
            Seed = e.Seed,
            Rng = RngState.FromSeed(e.Seed),
            NextObjectId = nextId,
            NextStackId = 1,
            NextTriggerId = 1,
            TurnNumber = 0,
            ActivePlayer = 0,
            Step = TurnStep.Untap,
            PriorityPlayer = -1,
            PassCount = 0,
            Stack = ImmutableArray<StackItem>.Empty,
            Players = players.ToImmutable(),
            Battlefield = ImmutableArray<int>.Empty,
            Exile = ImmutableArray<int>.Empty,
            Command = command.ToImmutable(),
            CommandZoneMode = e.CommandZone != null,
            Objects = objs.ToImmutable(),
            Losers = ImmutableHashSet<int>.Empty,
            ExtraTurns = ImmutableList<int>.Empty,
            StepsSkippedThisTurn = ImmutableHashSet<TurnStep>.Empty,
            QueuedTriggers = ImmutableArray<QueuedTrigger>.Empty,
            DelayedTriggers = ImmutableArray<DelayedTrigger>.Empty,
            Combat = null,
            Status = GameStatus.PreGameMulligan,
            Mulligan = new MulliganState(order, 0),
            Winner = null,
            ContinuousEffects = ImmutableArray<ContinuousEffectEntry>.Empty,
            NextContinuousId = 1,
            ReplacementEffects = ImmutableArray<ReplacementEntry>.Empty,
            NextReplacementId = 1,
            CopyEffects = ImmutableArray<CopyEntry>.Empty,
            NextCopyId = 1,
        };
    }

    /// <summary>0.3.50 (701.22a): the looked-at cards leave their places; Top goes first, Bottom last, the rest keeps its order.</summary>
    private static GameState ApplyScried(GameState s, LibraryScriedEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        var moved = e.Top.Concat(e.Bottom).ToHashSet();
        var lib = e.Top.AddRange(p.Library.Where(id => !moved.Contains(id))).AddRange(e.Bottom);
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { Library = lib }) };
    }

    private static GameState ApplyShuffled(GameState s, LibraryShuffledEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        // Order + RNG outcome stated by engine; applier only installs them.
        var np = p with { Library = e.ResultingOrder };
        return s with { Rng = new RngState(e.NewRngS), Players = s.Players.SetItem(e.PlayerIndex, np) };
    }

    private static GameState ApplyMulliganTaken(GameState s, MulliganTakenEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        var np = p with { MulligansTaken = p.MulligansTaken + 1 };
        return s with { Players = s.Players.SetItem(e.PlayerIndex, np) };
    }

    private static GameState ApplyMulliganKept(GameState s, MulliganKeptEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        var np = p with { HasKeptMulligan = true };
        var m = s.Mulligan;
        MulliganState? nm = m;
        if (m != null) nm = m with { Position = m.Position + 1 };
        return s with { Players = s.Players.SetItem(e.PlayerIndex, np), Mulligan = nm };
    }

    private static GameState ApplyTurnStarted(GameState s, TurnStartedEvent e)
    {
        var players = s.Players;
        int ending = Goad.EndingMarks(s, e.ActivePlayer); // whose "until your next turn" is over (D105, D118)
        for (int i = 0; i < players.Length; i++)
        {
            var pl = players[i];
            if (pl.AttackTaxes is { } taxes) pl = pl with { AttackTaxes = taxes.RemoveAll(t => (ending & 1 << t.UntilTurnOf) != 0) is { IsEmpty: false } left ? left : null };
            players = players.SetItem(i, pl with { LandsPlayedThisTurn = 0, SpellsCastThisTurn = 0, SpellIdsCastThisTurn = null, CantCastThisTurn = false, ExtraLandsThisTurn = 0, Mana = pl.Mana.HasTagged ? ManaPool.Empty : pl.Mana }); // E10 (514.2): "until end of turn" is over
            // 0.3.42 (§4)
        }
        var extra = s.ExtraTurns;
        if (extra.Count > 0 && extra[0] == e.ActivePlayer) extra = extra.RemoveAt(0);
        var objects = s.Objects; // D105 (701.15a): goaded "until your next turn"
        foreach (var id in s.Battlefield)
            if (objects.TryGetValue(id, out var go) && go.GoadedBy != 0) objects = objects.SetItem(id, go with { GoadedBy = go.GoadedBy & ~ending });
        return s with
        {
            Objects = objects,
            TurnNumber = e.TurnNumber,
            ActivePlayer = e.ActivePlayer,
            Step = TurnStep.Untap,
            PriorityPlayer = -1,
            PassCount = 0,
            Status = GameStatus.InProgress,
            StepsSkippedThisTurn = ImmutableHashSet<TurnStep>.Empty,
            Players = players.Select(p => p.EquipsThisTurn == 0 ? p : p with { EquipsThisTurn = 0 }).ToImmutableArray(), // E9a: every player's count, as ActivationsThisTurn
            ExtraTurns = extra,
            Combat = null,
            Mulligan = null,
            ActivationsThisTurn = null, // 602.5b: "once each turn" uses end with the turn
            BlockAllRequirements = null,
            BlockRequirements = null, // 0.3.42 (509.1c): "this turn" requirements end with the turn
            CombatPhasesThisTurn = 0, ExtraCombats = 0, // 0.3.42 (500.8)
        };
    }

    private static GameState ApplyStep(GameState s, StepAdvancedEvent e)
    {
        // 106.4: empty all pools on step change.
        var players = s.Players;
        for (int i = 0; i < players.Length; i++)
            players = players.SetItem(i, players[i] with { Mana = s.Step == TurnStep.Cleanup ? ManaPool.Empty : players[i].Mana.AtStepEnd() }); // E10 (500.5)
        var combat = s.Combat;
        if (!TurnStructure.IsCombatStep(e.NewStep)) combat = null;
        // 0.3.42 (§5; 500.8, 505.1): entering BeginningOfCombat begins a combat phase, with a fresh combat (an additional phase
        // follows EndOfCombat directly, so the old combat would otherwise carry over); leaving EndOfCombat for it uses one up.
        int phases = s.CombatPhasesThisTurn, extra = s.ExtraCombats;
        if (e.NewStep == TurnStep.BeginningOfCombat)
        {
            combat = null; phases++;
            if (s.Step == TurnStep.EndOfCombat && extra > 0) extra--;
        }
        return s with { Step = e.NewStep, PriorityPlayer = -1, PassCount = 0, Players = players, Combat = combat, CombatPhasesThisTurn = phases, ExtraCombats = extra };
    }

    private static GameState ApplyManaAdded(GameState s, ManaAddedEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        var nm = e.Tag is ManaPile t ? p.Mana.AddTagged(t with { Color = e.Color, Count = e.Amount }) : p.Mana.Add(e.Color, e.Amount);
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { Mana = nm }) };
    }

    private static GameState ApplyManaSet(GameState s, ManaPoolSetEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { Mana = e.NewPool }) };
    }

    private static GameState ApplyTapped(GameState s, ObjectTappedEvent e)
    {
        if (!s.Objects.TryGetValue(e.ObjectId, out var o)) return s;
        return s with { Objects = s.Objects.SetItem(e.ObjectId, o with { Tapped = e.Tapped }) };
    }

    // AE: 613.7e/701.3c, an attach gives the attachment a new timestamp (this event's Seq); an unattach keeps it (unread).
    private static GameState ApplyAttached(GameState s, AttachedEvent e)
    {
        if (!s.Objects.TryGetValue(e.AttachmentId, out var o)) return s;
        return s with { Objects = s.Objects.SetItem(e.AttachmentId, e.NewHost != null
            ? o with { AttachedTo = e.NewHost, AttachTimestamp = e.Seq }
            : o with { AttachedTo = null }) };
    }

    private static GameState ApplyUntapAll(GameState s, UntapAllEvent e)
    {
        var b = s.Objects.ToBuilder();
        foreach (var id in s.Battlefield)
        {
            if (!b.TryGetValue(id, out var o)) continue;
            bool untaps = o.Tapped && (e.Untapped is { } l ? l.Contains(id) : o.ControllerIndex == e.PlayerIndex);
            int exerted = o.ExertedBy & ~(1 << e.PlayerIndex); // E10 (701.43a): this was that player's next untap step
            if (untaps || exerted != o.ExertedBy) b[id] = o with { Tapped = o.Tapped && !untaps, ExertedBy = exerted };
        }
        return s with { Objects = b.ToImmutable() };
    }

    private static ImmutableArray<int> RemoveFromList(ImmutableArray<int> list, int id)
    {
        int i = list.IndexOf(id);
        return i < 0 ? list : list.RemoveAt(i);
    }

    /// <summary>THE token-creation fold. The token id must equal the state watermark.</summary>
    private static GameState ApplyTokenCreated(GameState s, TokenCreatedEvent e)
    {
        if (e.Token.Id != s.NextObjectId)
            throw new InvalidOperationException($"Token create: id {e.Token.Id} != NextObjectId {s.NextObjectId}.");
        if (e.Token.Zone != Zone.Battlefield)
            throw new InvalidOperationException($"Token create: token {e.Token.Id} is not entering the battlefield.");
        // Token ETB detection stays engine-side (603.2); self-only ETB in this build means
        // loader-generated token defs (no abilities) need no detection here.
        return s with
        {
            NextObjectId = s.NextObjectId + 1,
            Objects = s.Objects.Add(e.Token.Id, e.Token),
            Battlefield = s.Battlefield.Add(e.Token.Id),
        };
    }

    /// <summary>E1 (704.5d): remove a ceased token. Pure list maintenance; the engine only states tokens outside the battlefield.</summary>
    /// <summary>F (716.3d): record the permission; the exiled object must exist in exile.</summary>
    private static GameState ApplyPermissionGranted(GameState s, PlayPermissionGrantedEvent e)
    {
        var zone = e.FromGraveyard ? Zone.Graveyard : Zone.Exile; // 0.3.42 (§6): or a graveyard card (Norika, 601.3)
        if (!s.Objects.TryGetValue(e.ObjectId, out var o) || o.Zone != zone)
            throw new InvalidOperationException($"PlayPermissionGranted: object {e.ObjectId} is not in {(e.FromGraveyard ? "a graveyard" : "exile")}.");
        return s with { PlayPermissions = (s.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Add(new PlayPermission(e.ObjectId, e.Player, e.Rule, e.FromGraveyard, e.UntilEndOfTurn, e.Play, e.Until, e.GrantedTurn)) };
    }

    /// <summary>0.3.42 (§6, 514.2): remove this player's permission for the object that ends now; it must exist.</summary>
    private static GameState ApplyPermissionEnded(GameState s, PlayPermissionEndedEvent e)
    {
        var l = s.PlayPermissions;
        bool Ends(PlayPermission p) => p.ObjectId == e.ObjectId && p.Player == e.Player && (e.Until == null ? p.UntilEndOfTurn : p.Until == e.Until);
        if (l == null || !l.Any(Ends))
            throw new InvalidOperationException($"PlayPermissionEnded: no {e.Until ?? "untilEndOfTurn"} permission for object {e.ObjectId}, player {e.Player}.");
        var r = l.RemoveAll(Ends);
        return s with { PlayPermissions = r.IsEmpty ? null : r };
    }

    /// <summary>F: an object that leaves its zone (or ceases) takes no permission with it (400.7); null when none remain.</summary>
    /// <summary>D110 (400.7): the face-down links without the cards that left exile; one with none left is gone. The other links keep their cards' old ids, as before.</summary>
    private static ImmutableList<ExileLink>? DropHiddenCard(ImmutableList<ExileLink>? links, int card) => links == null ? null : DropHidden(links, id => id == card); // its own method, so other moves make no closure
    private static ImmutableList<ExileLink>? DropHidden(ImmutableList<ExileLink>? links, Func<int, bool> gone)
    {
        if (links == null || !links.Any(l => l.FaceDown && l.ExiledIds.Any(gone))) return links;
        var left = links.Select(l => l.FaceDown ? l with { ExiledIds = l.ExiledIds.Where(id => !gone(id)).ToImmutableArray() } : l).Where(l => !l.FaceDown || l.ExiledIds.Length > 0).ToImmutableList();
        return left.IsEmpty ? null : left;
    }
    internal static ImmutableList<PlayPermission>? DropPermissions(ImmutableList<PlayPermission>? l, int objectId)
    {
        if (l == null || !l.Any(p => p.ObjectId == objectId)) return l;
        var r = l.RemoveAll(p => p.ObjectId == objectId);
        return r.IsEmpty ? null : r;
    }

    private static GameState ApplyTokenCeased(GameState s, TokenCeasedEvent e)
    {
        if (!s.Objects.TryGetValue(e.ObjectId, out var o))
            throw new InvalidOperationException($"TokenCeased: object {e.ObjectId} missing.");
        if (!o.IsToken || o.Zone != e.Zone || e.Zone == Zone.Battlefield)
            throw new InvalidOperationException($"TokenCeased: object {e.ObjectId} is not a token outside the battlefield in {e.Zone}.");
        var players = s.Players;
        ImmutableArray<int> ex = s.Exile, cmd = s.Command;
        var pl = players[o.OwnerIndex];
        switch (e.Zone)
        {
            case Zone.Library: players = players.SetItem(o.OwnerIndex, pl with { Library = RemoveFromList(pl.Library, e.ObjectId) }); break;
            case Zone.Hand: players = players.SetItem(o.OwnerIndex, pl with { Hand = RemoveFromList(pl.Hand, e.ObjectId) }); break;
            case Zone.Graveyard: players = players.SetItem(o.OwnerIndex, pl with { Graveyard = RemoveFromList(pl.Graveyard, e.ObjectId) }); break;
            case Zone.Exile: ex = RemoveFromList(ex, e.ObjectId); break;
            case Zone.Command: cmd = RemoveFromList(cmd, e.ObjectId); break;
            case Zone.Stack: break; // no zone list
        }
        return s with { Objects = s.Objects.Remove(e.ObjectId), Players = players, Exile = ex, Command = cmd, PlayPermissions = DropPermissions(s.PlayPermissions, e.ObjectId) };
    }

    /// <summary>THE zone-change fold. All IDs stated; zero computation beyond list maintenance.</summary>
    private static GameState ApplyZoneMove(GameState s, ObjectMovedZoneEvent e)
    {
        if (!s.Objects.TryGetValue(e.OldObjectId, out var old))
            throw new InvalidOperationException($"Zone move: old object {e.OldObjectId} missing ({e.Reason}).");
        if (old.Zone != e.FromZone)
            throw new InvalidOperationException($"Zone move: object {e.OldObjectId} is in {old.Zone}, event says {e.FromZone}.");
        if (e.NewObject.Id != s.NextObjectId)
            throw new InvalidOperationException($"Zone move: new id {e.NewObject.Id} != NextObjectId {s.NextObjectId}.");
        var objs = s.Objects.Remove(e.OldObjectId).Add(e.NewObject.Id, EffectHooks.HostOf(e.NewObject, s) == null ? e.NewObject : e.NewObject with { AttachTimestamp = e.Seq }); // 613.7e (D98): an Aura enters attached
        var players = s.Players;
        ImmutableArray<int> bf = s.Battlefield, ex = s.Exile, cmd = s.Command;
        // Remove old from its zone list (stack objects live in no list).
        switch (e.FromZone)
        {
            case Zone.Library:
                {
                    bool found = false;
                    for (int pi = 0; pi < players.Length && !found; pi++)
                    {
                        var pl = players[pi];
                        int i = pl.Library.IndexOf(e.OldObjectId);
                        if (i >= 0) { players = players.SetItem(pi, pl with { Library = pl.Library.RemoveAt(i) }); found = true; }
                    }
                    if (!found) throw new InvalidOperationException($"Zone move: {e.OldObjectId} not in any library.");
                    break;
                }
            case Zone.Hand:
                {
                    var pl = players[old.OwnerIndex];
                    players = players.SetItem(old.OwnerIndex, pl with { Hand = RemoveFromList(pl.Hand, e.OldObjectId) });
                    break;
                }
            case Zone.Graveyard:
                {
                    var pl = players[old.OwnerIndex];
                    players = players.SetItem(old.OwnerIndex, pl with { Graveyard = RemoveFromList(pl.Graveyard, e.OldObjectId) });
                    break;
                }
            case Zone.Battlefield: bf = RemoveFromList(bf, e.OldObjectId); break;
            case Zone.Exile: ex = RemoveFromList(ex, e.OldObjectId); break;
            case Zone.Command: cmd = RemoveFromList(cmd, e.OldObjectId); break;
            case Zone.Stack: break; // stack objects live in no zone list
        }
        // Add new to its zone list.
        switch (e.NewObject.Zone)
        {
            case Zone.Library:
                {
                    // Engine appends to bottom (end); libraryTop effects state InsertLibraryTop.
                    var pl = players[e.NewObject.OwnerIndex];
                    players = players.SetItem(e.NewObject.OwnerIndex, e.LibraryBeneath is int above
                        ? pl with { Library = pl.Library.Insert(Math.Min(above, pl.Library.Count()), e.NewObject.Id) } // D109
                        : e.InsertLibraryTop
                        ? pl with { Library = pl.Library.Insert(0, e.NewObject.Id) }
                        : pl with { Library = pl.Library.Add(e.NewObject.Id) });
                    break;
                }
            case Zone.Hand:
                {
                    var pl = players[e.NewObject.OwnerIndex];
                    players = players.SetItem(e.NewObject.OwnerIndex, pl with { Hand = pl.Hand.Add(e.NewObject.Id) });
                    break;
                }
            case Zone.Graveyard:
                {
                    var pl = players[e.NewObject.OwnerIndex];
                    players = players.SetItem(e.NewObject.OwnerIndex, pl with { Graveyard = pl.Graveyard.Add(e.NewObject.Id) });
                    break;
                }
            case Zone.Battlefield: bf = bf.Add(e.NewObject.Id); break;
            case Zone.Exile: ex = ex.Add(e.NewObject.Id); break;
            case Zone.Command: cmd = cmd.Add(e.NewObject.Id); break;
            case Zone.Stack: break;
        }
        if (old.Prepared != 0 || Prepared.Waits(old)) Prepared.Moved(old, e.NewObject, ref objs, ref ex, bf); // D119 (723.3c)
        // 0.3.1 (113.7a, 608.2h): an activated ability whose source just moved keeps that source's last-known information.
        var stack = s.Stack;
        if (stack.Any(it => it.Kind == StackItemKind.ActivatedAbility && it.SourceObjectId == e.OldObjectId))
            stack = stack.Select(it => it.Kind == StackItemKind.ActivatedAbility && it.SourceObjectId == e.OldObjectId ? it with { SourceLki = e.LastKnown } : it).ToImmutableArray();
        return s with
        {
            NextObjectId = s.NextObjectId + 1,
            Objects = objs,
            Battlefield = bf,
            Exile = ex,
            Command = cmd,
            Players = players,
            Stack = stack,
            PlayPermissions = DropPermissions(s.PlayPermissions, e.OldObjectId), // F: 716.3d "for as long as that card remains exiled"
            ExileLinks = e.FromZone == Zone.Exile ? DropHiddenCard(s.ExileLinks, e.OldObjectId) : s.ExileLinks, // D110
        };
    }

    private static GameState ApplyDraw(GameState s, CardDrawnEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        if (p.Library.IsEmpty || p.Library[0] != e.OldObjectId)
            throw new InvalidOperationException($"Draw: top of library is not {e.OldObjectId}.");
        if (!s.Objects.TryGetValue(e.OldObjectId, out var old) || old.Zone != Zone.Library)
            throw new InvalidOperationException($"Draw: object {e.OldObjectId} not in library.");
        if (e.NewObjectId != s.NextObjectId)
            throw new InvalidOperationException($"Draw: new id {e.NewObjectId} != NextObjectId {s.NextObjectId}.");
        var nobj = old with { Id = e.NewObjectId, Zone = Zone.Hand };
        var objs = s.Objects.Remove(e.OldObjectId).Add(e.NewObjectId, nobj);
        var np = p with { Library = p.Library.RemoveAt(0), Hand = p.Hand.Add(e.NewObjectId) };
        return s with { NextObjectId = s.NextObjectId + 1, Objects = objs, Players = s.Players.SetItem(e.PlayerIndex, np) };
    }

    private static GameState ApplyDrawEmpty(GameState s, DrawAttemptedEmptyEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { AttemptedDrawFromEmpty = true }) };
    }

    private static GameState ApplyLandPlayed(GameState s, LandPlayedEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { LandsPlayedThisTurn = e.NewLandsPlayed }) };
    }

    private static GameState ApplyAbilityActivated(GameState s, AbilityActivatedEvent e)
    {
        var it = e.Item;
        if (it.StackId != s.NextStackId)
            throw new InvalidOperationException($"AbilityActivated: stack id {it.StackId} != NextStackId {s.NextStackId}.");
        if (it.Kind != StackItemKind.ActivatedAbility)
            throw new InvalidOperationException($"AbilityActivated: item kind {it.Kind}.");
        var uses = s.ActivationsThisTurn;
        if (e.OncePerTurn) uses = (uses ?? ImmutableList<ActivationUse>.Empty).Add(new ActivationUse(it.SourceObjectId, it.AbilityIndex));
        if (e.Loyalty) uses = (uses ?? ImmutableList<ActivationUse>.Empty).Add(ActivationUse.OfLoyalty(it.SourceObjectId)); // D107 (606.3)
        if (e.Equip) s = s with { Players = s.Players.SetItem(it.ControllerIndex, s.Players[it.ControllerIndex] with { EquipsThisTurn = s.Players[it.ControllerIndex].EquipsThisTurn + 1 }) }; // E9a
        return s with { NextStackId = s.NextStackId + 1, Stack = s.Stack.Add(it), ActivationsThisTurn = uses };
    }

    /// <summary>D98 (734.1): an activation taken back: off the stack, not counted, and the triggers it alone caused gone.</summary>
    private static GameState ApplyActivationReversed(GameState s, ActivationReversedEvent e)
    {
        s = DropTriggers(s, e.DroppedTriggers);
        if (e.OncePerTurn) s = s with { ActivationsThisTurn = s.ActivationsThisTurn?.Remove(new ActivationUse(e.SourceObjectId, e.AbilityIndex)) is { IsEmpty: false } left ? left : null };
        if (e.Loyalty) s = s with { ActivationsThisTurn = s.ActivationsThisTurn?.Remove(ActivationUse.OfLoyalty(e.SourceObjectId)) is { IsEmpty: false } rest ? rest : null }; // D107
        if (e.Equip) s = s with { Players = s.Players.SetItem(e.Player, s.Players[e.Player] with { EquipsThisTurn = s.Players[e.Player].EquipsThisTurn - 1 }) };
        return e.StackId is int id ? s with { Stack = s.Stack.RemoveAll(i => i.StackId == id) } : s;
    }

    /// <summary>D98 (734.1, 508.1): a declaration of attackers taken back: no combat was declared, the attackers are as they were.</summary>
    private static GameState ApplyAttackReversed(GameState s, AttackReversedEvent e)
    {
        s = DropTriggers(s, e.DroppedTriggers);
        var objs = s.Objects;
        foreach (var b in e.Attackers)
            if (objs.TryGetValue(b.ObjectId, out var o)) objs = objs.SetItem(b.ObjectId, o with { AttackedTurn = b.AttackedTurn, Tapped = o.Tapped && !b.WasTappedForIt });
        return s with { Objects = objs, Combat = null };
    }

    private static GameState DropTriggers(GameState s, ImmutableArray<int> ids)
    {
        if (ids.IsEmpty) return s;
        var uses = s.ActivationsThisTurn;
        foreach (var q in s.QueuedTriggers) if (ids.Contains(q.TriggerId) && q.OncePerTurn is int k) uses = uses?.Remove(ActivationUse.OfTrigger(q.SourceObjectId, k));
        return s with { QueuedTriggers = s.QueuedTriggers.RemoveAll(q => ids.Contains(q.TriggerId)), ActivationsThisTurn = uses is { IsEmpty: true } ? null : uses };
    }

    private static GameState ApplyCast(GameState s, SpellCastEvent e)
    {
        if (e.StackId != s.NextStackId)
            throw new InvalidOperationException($"Cast: stack id {e.StackId} != NextStackId {s.NextStackId}.");
        if (!s.Objects.TryGetValue(e.StackObjectId, out var so) || so.Zone != Zone.Stack)
            throw new InvalidOperationException($"Cast: stack object {e.StackObjectId} missing (move must precede cast).");
        var p = s.Players[e.Controller];
        if (e.FromCommandZone) // CZ (903.8): one more cast of this commander card from the command zone, by this player
        {
            int key = so.CommanderKey ?? throw new InvalidOperationException($"Cast: {e.StackObjectId} from the command zone is not a commander.");
            p = p with { CommanderCasts = CommanderFolds.Bump(p.CommanderCasts, key) };
        }
        p = p with { SpellsCastThisTurn = p.SpellsCastThisTurn + 1, SpellIdsCastThisTurn = (p.SpellIdsCastThisTurn ?? ImmutableList<string>.Empty).Add(e.DefinitionId) }; // 0.3.42 (§4): every cast counts, countered or not
        var item = new StackItem(e.StackId, StackItemKind.Spell, e.DefinitionId, e.Controller, e.StackObjectId, e.Targets, ManaRiders: e.ManaRiders) { Choices = e.Choices };
        return s with
        {
            NextStackId = s.NextStackId + 1,
            Stack = s.Stack.Add(item),
            Players = s.Players.SetItem(e.Controller, p),
            Objects = e.AsAdventure ? s.Objects.SetItem(so.Id, so with { AsAdventure = true }) : s.Objects, // F: 716.3b
        };
    }

    private static GameState ApplyTriggerQueued(GameState s, TriggerQueuedEvent e)
    {
        if (e.Trigger.TriggerId != s.NextTriggerId)
            throw new InvalidOperationException($"TriggerQueued: id {e.Trigger.TriggerId} != NextTriggerId {s.NextTriggerId}.");
        return s with
        {
            NextTriggerId = s.NextTriggerId + 1,
            QueuedTriggers = s.QueuedTriggers.Add(e.Trigger),
            ActivationsThisTurn = e.Trigger.OncePerTurn is int k // E9a row 8: per object (400.7), cleared with the turn
                ? (s.ActivationsThisTurn ?? ImmutableList<ActivationUse>.Empty).Add(ActivationUse.OfTrigger(e.Trigger.SourceObjectId, k)) : s.ActivationsThisTurn,
        };
    }

    private static GameState ApplyTriggerPlaced(GameState s, TriggerPlacedEvent e)
    {
        if (e.StackId != s.NextStackId)
            throw new InvalidOperationException($"TriggerPlaced: stack id {e.StackId} != NextStackId {s.NextStackId}.");
        int qi = -1;
        for (int i = 0; i < s.QueuedTriggers.Length; i++)
            if (s.QueuedTriggers[i].TriggerId == e.TriggerId) { qi = i; break; }
        if (qi < 0) throw new InvalidOperationException($"TriggerPlaced: queued trigger {e.TriggerId} missing.");
        var item = new StackItem(e.StackId, StackItemKind.TriggeredAbility, e.DefinitionId, e.Controller, e.SourceObjectId, e.Targets, e.TriggerName, e.ConditionControlsDef, e.FromDelayed, e.Effect, e.EffectValue, e.DelayedUntilStep, e.EffectTargetPlayer, e.RequiresCommander) { ManaColor = e.ManaColor, Search = e.Search, Amount = e.Amount, Pump = e.Pump, TokenId = e.TokenId, TargetSpec = e.TargetSpec, Optional = e.Optional, Condition = e.Condition,
            SourceTransformStamp = e.Effect == CardEffect.Transform && s.Objects.TryGetValue(e.SourceObjectId, out var tso) ? tso.TransformCount + 1 : 0, Chapter = e.Chapter }; // 0.3.38 (701.27g); D118
        return s with
        {
            NextStackId = s.NextStackId + 1,
            Stack = s.Stack.Add(item),
            QueuedTriggers = s.QueuedTriggers.RemoveAt(qi),
        };
    }

    private static GameState ApplyDelayedFired(GameState s, DelayedTriggerFiredEvent e)
    {
        int di = -1;
        for (int i = 0; i < s.DelayedTriggers.Length; i++)
            if (s.DelayedTriggers[i].TriggerId == e.TriggerId) { di = i; break; }
        if (di < 0) throw new InvalidOperationException($"DelayedFired: delayed trigger {e.TriggerId} missing.");
        return s with { DelayedTriggers = s.DelayedTriggers.RemoveAt(di) };
    }

    private static GameState ApplyTriggerDropped(GameState s, TriggerDroppedEvent e)
    {
        int qi = -1;
        for (int i = 0; i < s.QueuedTriggers.Length; i++)
            if (s.QueuedTriggers[i].TriggerId == e.TriggerId) { qi = i; break; }
        if (qi < 0) throw new InvalidOperationException($"TriggerDropped: queued trigger {e.TriggerId} missing.");
        return s with { QueuedTriggers = s.QueuedTriggers.RemoveAt(qi) };
    }

    private static GameState RemoveStackItem(GameState s, int stackId, out StackItem item)
    {
        int idx = -1;
        for (int i = s.Stack.Length - 1; i >= 0; i--) if (s.Stack[i].StackId == stackId) { idx = i; break; }
        if (idx < 0) throw new InvalidOperationException($"Resolve: stack #{stackId} missing.");
        item = s.Stack[idx];
        return s with { Stack = s.Stack.RemoveAt(idx) };
    }

    private static GameState ApplyResolved(GameState s, SpellResolvedEvent e)
    {
        // Thin marker: pops the stack item. Moves/draws are separate logged facts.
        // Countering also removes the countered spell item (its object move is a separate fact).
        // Priority derivation: after anything resolves, the active player gets priority
        // (so no PriorityResetEvent is emitted on resolution paths).
        var ns = RemoveStackItem(s, e.StackId, out var resolved);
        ns = RemoveCeasedCopy(ns, resolved);
        if (e.Outcome == SpellOutcome.Counter && e.TargetStackId.HasValue)
        {
            try
            {
                ns = RemoveStackItem(ns, e.TargetStackId.Value, out var countered);
                ns = RemoveCeasedCopy(ns, countered);
            }
            catch (InvalidOperationException) { /* already gone; keep forward progress */ }
        }
        return ns with { PriorityPlayer = ns.ActivePlayer, PassCount = 0 };
    }

    /// <summary>CR 707.10a: a spell copy that left the stack ceases to exist.
    /// A normal spell was already moved off the stack by a zone-change fact,
    /// so its source object is gone; a copy skipped that move, so its flagged
    /// stack object is still present and must be deleted here (never a zone
    /// change, never a graveyard object). Clone permanents are unaffected:
    /// they are real objects and are never flagged.</summary>
    private static GameState RemoveCeasedCopy(GameState s, StackItem item)
    {
        if (s.Objects.TryGetValue(item.SourceObjectId, out var o) && o.IsCopy && o.Zone == Zone.Stack)
            return s with { Objects = s.Objects.Remove(item.SourceObjectId) };
        return s;
    }

    private static GameState ApplyDelayedCreated(GameState s, DelayedTriggerCreatedEvent e)
    {
        if (e.Delayed.TriggerId != s.NextTriggerId)
            throw new InvalidOperationException($"DelayedCreated: id {e.Delayed.TriggerId} != NextTriggerId {s.NextTriggerId}.");
        return s with
        {
            NextTriggerId = s.NextTriggerId + 1,
            DelayedTriggers = s.DelayedTriggers.Add(e.Delayed),
        };
    }

    private static GameState ApplyContinuousCreated(GameState s, ContinuousCreatedEvent e)
    {
        if (e.Effect.Id != s.NextContinuousId)
            throw new InvalidOperationException($"ContinuousCreated: id {e.Effect.Id} != NextContinuousId {s.NextContinuousId}.");
        if (e.Effect.Origin == "resolution" && e.Effect.Timestamp != e.Seq) // 613.7b: a resolution effect's timestamp is its creation
            throw new InvalidOperationException($"ContinuousCreated: resolution effect timestamp {e.Effect.Timestamp} != its Seq {e.Seq}.");
        return s with
        {
            NextContinuousId = s.NextContinuousId + 1,
            ContinuousEffects = s.ContinuousEffects.Add(e.Effect),
        };
    }

    private static GameState ApplyContinuousRemoved(GameState s, int effectId, string what)
    {
        int i = -1;
        for (int k = 0; k < s.ContinuousEffects.Length; k++)
            if (s.ContinuousEffects[k].Id == effectId) { i = k; break; }
        if (i < 0) throw new InvalidOperationException($"Continuous{what}: effect {effectId} missing.");
        return s with { ContinuousEffects = s.ContinuousEffects.RemoveAt(i) };
    }

    private static GameState ApplyReplacementCreated(GameState s, ReplacementCreatedEvent e)
    {
        if (e.Effect.Id != s.NextReplacementId)
            throw new InvalidOperationException($"ReplacementCreated: id {e.Effect.Id} != NextReplacementId {s.NextReplacementId}.");
        return s with
        {
            NextReplacementId = s.NextReplacementId + 1,
            ReplacementEffects = s.ReplacementEffects.Add(e.Effect),
        };
    }

    private static GameState ApplyReplacementRemoved(GameState s, int effectId, string what)
    {
        int i = -1;
        for (int k = 0; k < s.ReplacementEffects.Length; k++)
            if (s.ReplacementEffects[k].Id == effectId) { i = k; break; }
        if (i < 0) throw new InvalidOperationException($"Replacement{what}: effect {effectId} missing.");
        return s with { ReplacementEffects = s.ReplacementEffects.RemoveAt(i) };
    }

    private static GameState ApplyReplacementApplied(GameState s, ReplacementAppliedEvent e)
    {
        // C1: a negative id is a synthesised self entry (ReplacementEngine.SelfEntries): an entry modification of an object as
        // it entered, never stored, so there is no entry to update. It carries no shield amount; anything else is tampering.
        if (e.ReplacementId < 0)
        {
            if (e.NewRemaining.HasValue) throw new InvalidOperationException($"ReplacementApplied: self entry {e.ReplacementId} carries a shield amount.");
            return s;
        }
        int i = -1;
        for (int k = 0; k < s.ReplacementEffects.Length; k++)
            if (s.ReplacementEffects[k].Id == e.ReplacementId) { i = k; break; }
        if (i < 0) throw new InvalidOperationException($"ReplacementApplied: effect {e.ReplacementId} missing.");
        if (e.NewRemaining.HasValue)
            return s with { ReplacementEffects = s.ReplacementEffects.SetItem(i, s.ReplacementEffects[i] with { ShieldRemaining = e.NewRemaining.Value }) };
        if (e.Dealing.HasValue) // 0.3.42 (D76): a redirect used in this dealing
            return s with { ReplacementEffects = s.ReplacementEffects.SetItem(i, s.ReplacementEffects[i] with { ConsumedDealing = e.Dealing.Value }) };
        return s;
    }

    private static GameState ApplyCopied(GameState s, CopiedEvent e)
    {
        if (e.Entry.Id != s.NextCopyId)
            throw new InvalidOperationException($"Copied: id {e.Entry.Id} != NextCopyId {s.NextCopyId}.");
        if (!s.Objects.TryGetValue(e.Entry.ObjectId, out var o) || o.Zone != Zone.Battlefield)
            throw new InvalidOperationException($"Copied: object {e.Entry.ObjectId} is not on the battlefield.");
        return s with
        {
            NextCopyId = s.NextCopyId + 1,
            CopyEffects = s.CopyEffects.Add(e.Entry),
        };
    }

    private static GameState ApplyCopyRemoved(GameState s, int effectId, string what)
    {
        int i = -1;
        for (int k = 0; k < s.CopyEffects.Length; k++)
            if (s.CopyEffects[k].Id == effectId) { i = k; break; }
        if (i < 0) throw new InvalidOperationException($"Copy{what}: effect {effectId} missing.");
        return s with { CopyEffects = s.CopyEffects.RemoveAt(i) };
    }

    /// <summary>701.27a. A token made as a copy of a double-faced card has both its faces (707.8a, D119): what it copies turns over with it. A card that has become a copy of one hasn't (its own card is another).</summary>
    private static GameState ApplyTransformed(GameState s, TransformedEvent e)
    {
        var o = s.Objects[e.ObjectId];
        if (o.IsToken)
            for (int i = 0; i < s.CopyEffects.Length; i++)
                if (s.CopyEffects[i] is var c && c.ObjectId == o.Id && c.CopiedDefId == o.DefinitionId) { s = s with { CopyEffects = s.CopyEffects.SetItem(i, c with { CopiedDefId = e.DefinitionId }) }; break; }
        return s with { Objects = s.Objects.SetItem(e.ObjectId, o with { DefinitionId = e.DefinitionId, Transformed = e.Transformed, TransformCount = e.TransformCount }) };
    }

    private static GameState ApplySpellCopied(GameState s, SpellCopiedEvent e)
    {
        // 707.10: the copy exists on the stack under the copy controller;
        // it was never cast (no cast trigger, no cost). Engine states both ids.
        if (e.Copy.Id != s.NextObjectId)
            throw new InvalidOperationException($"SpellCopied: object id {e.Copy.Id} != NextObjectId {s.NextObjectId}.");
        if (e.Copy.Zone != Zone.Stack)
            throw new InvalidOperationException($"SpellCopied: copy {e.Copy.Id} is not on the stack.");
        if (e.CopyStackId != s.NextStackId)
            throw new InvalidOperationException($"SpellCopied: stack id {e.CopyStackId} != NextStackId {s.NextStackId}.");
        var item = new StackItem(e.CopyStackId, StackItemKind.Spell, e.Copy.DefinitionId, e.Controller, e.Copy.Id, e.Targets) { Choices = e.Choices };
        return s with
        {
            NextObjectId = s.NextObjectId + 1,
            NextStackId = s.NextStackId + 1,
            Objects = s.Objects.Add(e.Copy.Id, e.Copy),
            Stack = s.Stack.Add(item),
        };
    }

    private static GameState ApplyAttackers(GameState s, AttackersDeclaredEvent e)
    {
        var attackers = e.Assignments.Select(a => new AttackerDecl(a.AttackerId, a.DefenderPlayerIndex) { PlaneswalkerId = a.PlaneswalkerId }).ToImmutableArray();
        // 0.3.38 (v0.27, §5): each declared attacker records the turn it attacked ("attacked this turn"; 508.1).
        var objs = s.Objects;
        foreach (var a in e.Assignments)
            if (objs.TryGetValue(a.AttackerId, out var ao)) objs = objs.SetItem(a.AttackerId, ao with { AttackedTurn = s.TurnNumber });
        return s with
        {
            Objects = objs,
            Combat = new CombatState(e.AttackingPlayer, attackers, ImmutableArray<BlockerDecl>.Empty,
                ImmutableHashSet<int>.Empty, false, ImmutableArray<OrderedBlockers>.Empty,
                ImmutableHashSet<int>.Empty),
        };
    }

    private static GameState ApplyBlockers(GameState s, BlockersDeclaredEvent e)
    {
        if (s.Combat == null) throw new InvalidOperationException("Blockers declared with no combat.");
        var blockers = s.Combat.Blockers.AddRange(e.Assignments.Select(a => new BlockerDecl(a.BlockerId, a.AttackerId)));
        // Mark blocked attackers (509.1h: an attacker with a declared blocker stays blocked).
        var atk = s.Combat.Attackers;
        foreach (var a in e.Assignments)
        {
            int i = -1;
            for (int k = 0; k < atk.Length; k++) if (atk[k].AttackerId == a.AttackerId) { i = k; break; }
            if (i >= 0 && !atk[i].WasBlocked) atk = atk.SetItem(i, atk[i] with { WasBlocked = true });
        }
        return s with { Combat = s.Combat with { Blockers = blockers, Attackers = atk, BlockersDeclaredBy = s.Combat.BlockersDeclaredBy.Add(e.DefendingPlayer) } };
    }

    private static GameState ApplyBlockerOrder(GameState s, BlockerOrderEvent e)
    {
        if (s.Combat == null) throw new InvalidOperationException("Blocker order with no combat.");
        var orders = s.Combat.BlockerOrders.RemoveAll(o => o.AttackerId == e.AttackerId)
            .Add(new OrderedBlockers(e.AttackerId, e.OrderedBlockerIds));
        return s with { Combat = s.Combat with { BlockerOrders = orders } };
    }

    private static GameState ApplyRemovedCombat(GameState s, RemovedFromCombatEvent e)
    {
        if (s.Combat == null) return s;
        return s with { Combat = s.Combat with { RemovedFromCombat = s.Combat.RemovedFromCombat.Add(e.ObjectId) } };
    }

    private static GameState ApplyDamageDealt(GameState s, DamageDealtEvent e)
    {
        var objs = s.Objects;
        var players = s.Players;
        if (e.RecipientObjectId.HasValue)
        {
            if (!objs.TryGetValue(e.RecipientObjectId.Value, out var o))
                throw new InvalidOperationException($"Damage: recipient {e.RecipientObjectId} missing.");
            if (!e.Unmarked) o = o with { Damage = Numbers.Add(o.Damage, e.Amount), DeathtouchDamage = o.DeathtouchDamage || (e.Deathtouch && e.Amount > 0) };
            if (e.LoyaltyLost is int lost) o = NamedCounters.Set(o, Planeswalkers.Counter, Numbers.Subtract(NamedCounters.CountOf(o, Planeswalkers.Counter), lost)); // D107: as the event states
            objs = objs.SetItem(e.RecipientObjectId.Value, o);
        }
        else if (e.RecipientPlayerIndex.HasValue)
        {
            var pl = players[e.RecipientPlayerIndex.Value];
            pl = pl with { Life = Numbers.Subtract(pl.Life, e.LifeLoss ?? e.Amount) }; // 0.3.42 (120.4c): a result-stage change (Worship)
            if (e.CommanderKey is int key && e.Amount > 0) // CZ (903.10a): add what the event states
                pl = pl with { CommanderDamage = CommanderFolds.AddDamage(pl.CommanderDamage, key, e.Amount) };
            players = players.SetItem(e.RecipientPlayerIndex.Value, pl);
        }
        if (e.LifeGained != 0)
        {
            var c = players[e.SourceController];
            players = players.SetItem(e.SourceController, c with { Life = Numbers.Add(c.Life, e.LifeGained) });
        }
        return s with { Objects = objs, Players = players };
    }

    private static GameState ApplyCounters(GameState s, CounterChangedEvent e)
    {
        if (!s.Objects.TryGetValue(e.ObjectId, out var o)) return s;
        if (e.Kind == "hone") return s with { Objects = s.Objects.SetItem(e.ObjectId, o with { HoneCounters = e.NewPlusOneCounters }) };
        if (e.Kind != null) return s with { Objects = s.Objects.SetItem(e.ObjectId, NamedCounters.Set(o, e.Kind, e.NewPlusOneCounters)) }; // batch 7b: any other name (122.1)
        return s with { Objects = s.Objects.SetItem(e.ObjectId, o with { PlusOneCounters = e.NewPlusOneCounters }) };
    }

    private static GameState ApplyLife(GameState s, LifeChangedEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        return s with { Players = s.Players.SetItem(e.PlayerIndex, p with { Life = e.NewLife }) };
    }

    private static GameState ApplyDamage(GameState s, DamageMarkedEvent e)
    {
        if (!s.Objects.TryGetValue(e.ObjectId, out var o)) return s;
        // Damage removal (cleanup 514.2) also clears deathtouch marking.
        bool clearDeathtouch = e.NewDamage == 0;
        return s with { Objects = s.Objects.SetItem(e.ObjectId, o with { Damage = e.NewDamage, DeathtouchDamage = clearDeathtouch ? false : o.DeathtouchDamage }) };
    }

    private static GameState ApplyLost(GameState s, PlayerLostEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        if (!p.IsAlive) return s;
        var np = p with { HasLost = true };
        var s2 = s with { Players = s.Players.SetItem(e.PlayerIndex, np), Losers = s.Losers.Add(e.PlayerIndex) };
        return ApplyPlayerGone(s2, e.PlayerIndex);
    }

    private static GameState ApplyLeft(GameState s, PlayerLeftEvent e)
    {
        var p = s.Players[e.PlayerIndex];
        if (!p.IsAlive) return s;
        var np = p with { HasLeft = true, HasLost = true };
        var s2 = s with { Players = s.Players.SetItem(e.PlayerIndex, np), Losers = s.Losers.Add(e.PlayerIndex) };
        return ApplyPlayerGone(s2, e.PlayerIndex);
    }

    /// <summary>800.4 cleanup shared by the lost and left paths (caller sets flags/Losers first).</summary>
    private static GameState ApplyPlayerGone(GameState s, int playerIndex)
    {
        var s2 = s;
        // 800.4: filter in-state pending triggers/delayed/combat entries referencing the gone player first.
        var qt = s2.QueuedTriggers;
        foreach (var t in s2.QueuedTriggers)
            if (t.Controller == playerIndex) qt = qt.Remove(t);
        var dt = s2.DelayedTriggers;
        foreach (var t in s2.DelayedTriggers)
            if (t.Controller == playerIndex || t.StepOf == playerIndex) dt = dt.Remove(t); // D108: a step of theirs never comes
        CombatState? combat = s2.Combat;
        if (combat != null)
        {
            var atk = combat.Attackers;
            foreach (var a in combat.Attackers)
            {
                bool attackerGone = !s2.Objects.TryGetValue(a.AttackerId, out var ao) || ao.OwnerIndex == playerIndex;
                if (attackerGone) { atk = atk.Remove(a); continue; }
                // Defender left the game: attacker is removed from combat (stays on battlefield). D107 (506.4c): one that attacks their planeswalker stays an
                // attacking creature that attacks nothing.
                if (a.DefenderPlayerIndex == playerIndex && !a.RemovedFromCombat && a.PlaneswalkerId == null)
                    atk = atk.Replace(a, a with { RemovedFromCombat = true });
            }
            var blk = combat.Blockers;
            foreach (var b in combat.Blockers)
            {
                bool blockerGone = !s2.Objects.TryGetValue(b.BlockerId, out var bo) || bo.OwnerIndex == playerIndex;
                bool attackerGone = !atk.Any(a => a.AttackerId == b.AttackerId);
                if (blockerGone || attackerGone) blk = blk.Remove(b);
            }
            // 800.4a / 506.4: the per-attacker blocker order follows its attackers and blockers out of combat
            // (it kept naming removed creatures; fuzz finding 2). Entries shrink to the survivors; empty ones go.
            var ord = ImmutableArray.CreateBuilder<OrderedBlockers>();
            foreach (var o in combat.BlockerOrders)
            {
                if (!atk.Any(a => a.AttackerId == o.AttackerId)) continue;
                var keep = o.OrderedBlockerIds.Where(id => blk.Any(b => b.AttackerId == o.AttackerId && b.BlockerId == id)).ToImmutableArray();
                if (keep.Length > 0) ord.Add(o with { OrderedBlockerIds = keep });
            }
            combat = combat with { Attackers = atk, Blockers = blk, BlockerOrders = ord.ToImmutable() };
        }
        s2 = s2 with { QueuedTriggers = qt, DelayedTriggers = dt, Combat = combat };
        // D99 (800.4a): what the player may play ends with them, and so do others' permissions for cards that leave with their owner.
        if (s2.PlayPermissions is { } pps && pps.RemoveAll(x => x.Player == playerIndex || !s2.Objects.TryGetValue(x.ObjectId, out var po) || po.OwnerIndex == playerIndex) is var left && left.Count != pps.Count)
            s2 = s2 with { PlayPermissions = left.IsEmpty ? null : left };
        s2 = s2 with { ExileLinks = DropHidden(s2.ExileLinks, id => s2.Objects.TryGetValue(id, out var ho) && ho.OwnerIndex == playerIndex) }; // D110
        // 800.4a: all objects owned by the player leave the game (not a zone change: no zone events).
        var objs = s2.Objects.ToBuilder();
        var bf = s2.Battlefield.ToBuilder();
        var exile = s2.Exile.ToBuilder();
        var command = s2.Command.ToBuilder();
        var players = s2.Players;
        var toRemove = new List<int>();
        foreach (var kv in objs) if (kv.Value.OwnerIndex == playerIndex) toRemove.Add(kv.Key);
        foreach (var id in toRemove)
        {
            objs.Remove(id);
            bf.Remove(id);
            exile.Remove(id);
            command.Remove(id);
        }
        // Remove spells/abilities they control from the stack, and (800.4a) any spell whose object they owned: that object
        // just left the game with them (e.g. a spell copy they own that another player controls). Fixed 0.3.1, fuzz finding.
        var st = s2.Stack;
        foreach (var item in s2.Stack)
            if (item.ControllerIndex == playerIndex || (item.Kind == StackItemKind.Spell && toRemove.Contains(item.SourceObjectId)))
            {
                st = st.Remove(item);
                // A copy ceases with its item (I17). A card somebody else owns stays an object until its exile is logged, the next event (D111).
                if (item.Kind == StackItemKind.Spell && objs.TryGetValue(item.SourceObjectId, out var so) && so.IsCopy)
                    objs.Remove(item.SourceObjectId);
            }
        // 800.4a: continuous + replacement effects sourced from the gone
        // player's objects end with them.
        var gone = toRemove.ToHashSet();
        var ce = s2.ContinuousEffects;
        foreach (var e in s2.ContinuousEffects)
            // A resolution effect outlives its source (611.2c), so only a control effect giving control to the gone player ends
            // with them (800.4a); its other resolution effects end by duration.
            if (e.Origin == "resolution" ? e.ControllerPlayer == playerIndex : gone.Contains(e.SourceObjectId)) ce = ce.Remove(e);
        var re = s2.ReplacementEffects;
        foreach (var e in s2.ReplacementEffects)
            // Spell-anchored entries (0.2.12) name no live source (a ceased
            // copy's object is already deleted), so they are matched by their
            // snapshotted controller as well.
            if (gone.Contains(e.SourceObjectId) || (e.ControllerIndex >= 0 && e.ControllerIndex == playerIndex)) re = re.Remove(e);
        // 800.4a likewise ends copies whose object belonged to the gone player.
        var cp = s2.CopyEffects;
        foreach (var e in s2.CopyEffects)
            if (gone.Contains(e.ObjectId)) cp = cp.Remove(e);
        s2 = s2 with { ContinuousEffects = ce, ReplacementEffects = re, CopyEffects = cp };
        for (int i = 0; i < players.Length; i++)
        {
            var pl = players[i];
            if (i == playerIndex)
                players = players.SetItem(i, pl with { Library = ImmutableArray<int>.Empty, Hand = ImmutableArray<int>.Empty, Graveyard = ImmutableArray<int>.Empty, Mana = ManaPool.Empty });
        }
        var s3 = s2 with { Objects = objs.ToImmutable(), Battlefield = bf.ToImmutable(), Exile = exile.ToImmutable(), Command = command.ToImmutable(), Stack = st, Players = players };
        int alive = s3.Players.Count(pl => pl.IsAlive);
        if (alive <= 1)
        {
            int? winner = null;
            foreach (var pl in s3.Players) if (pl.IsAlive) winner = pl.Index;
            s3 = s3 with { Status = GameStatus.Finished, Winner = winner };
        }
        return s3;
    }

    private static GameState ApplyPass(GameState s, PriorityPassedEvent e)
    {
        int n = s.Players.Length;
        int next = e.PlayerIndex;
        for (int k = 1; k <= n; k++)
        {
            int c = (e.PlayerIndex + k) % n;
            if (s.Players[c].IsAlive) { next = c; break; }
        }
        return s with { PriorityPlayer = next, PassCount = s.PassCount + 1 };
    }

    private static GameState ApplyCoin(GameState s, CoinFlippedEvent e)
    {
        return s with { Rng = new RngState(e.NewRngS) };
    }
}

/// <summary>CZ (0.3.23): the mechanical folds of the commander records (I4: add what the event states).</summary>
internal static class CommanderFolds
{
    public static ImmutableList<CommanderCount> Bump(ImmutableList<CommanderCount>? list, int key)
    {
        var l = list ?? ImmutableList<CommanderCount>.Empty;
        int i = l.FindIndex(c => c.Key == key);
        return i < 0 ? l.Add(new CommanderCount(key, 1)) : l.SetItem(i, l[i] with { Casts = l[i].Casts + 1 });
    }
    public static ImmutableList<CommanderDamageTaken> AddDamage(ImmutableList<CommanderDamageTaken>? list, int key, int amount)
    {
        var l = list ?? ImmutableList<CommanderDamageTaken>.Empty;
        int i = l.FindIndex(c => c.Key == key);
        return i < 0 ? l.Add(new CommanderDamageTaken(key, amount)) : l.SetItem(i, l[i] with { Amount = Numbers.Add(l[i].Amount, amount) });
    }
}
