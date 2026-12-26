using System;
using System.Collections.Generic;
using System.Linq;
// Immutable game state (records). All mutations go through GameEvent + EventApplier.
// The applier is deliberately dumb: new IDs, orders, snapshots are all stated in
// events by the engine. RebuildFromLog folds events with no Cards database.
using System.Collections.Immutable;

using System.Text.Json.Serialization;

namespace MtgEngine;

public enum TurnStep
{
    Untap, Upkeep, Draw,
    Main1,
    BeginningOfCombat, DeclareAttackers, DeclareBlockers, FirstStrikeDamage, CombatDamage, EndOfCombat,
    Main2, End, Cleanup,
}

public enum GameStatus { PreGameMulligan, InProgress, Finished }

public static class TurnStructure
{
    public static readonly ImmutableArray<TurnStep> AllSteps = ImmutableArray.Create(
        TurnStep.Untap, TurnStep.Upkeep, TurnStep.Draw,
        TurnStep.Main1,
        TurnStep.BeginningOfCombat, TurnStep.DeclareAttackers, TurnStep.DeclareBlockers,
        TurnStep.FirstStrikeDamage, TurnStep.CombatDamage, TurnStep.EndOfCombat,
        TurnStep.Main2, TurnStep.End, TurnStep.Cleanup);

    /// <summary>Does this step grant priority? Untap never does (502.3); cleanup only if triggers.</summary>
    public static bool HasPriority(TurnStep s) => s != TurnStep.Untap;

    public static bool IsMainPhase(TurnStep s) => s is TurnStep.Main1 or TurnStep.Main2;

    public static bool IsCombatStep(TurnStep s) => s is TurnStep.BeginningOfCombat or TurnStep.DeclareAttackers
        or TurnStep.DeclareBlockers or TurnStep.FirstStrikeDamage or TurnStep.CombatDamage or TurnStep.EndOfCombat;

    public static TurnStep? Next(TurnStep s)
    {
        int i = AllSteps.IndexOf(s);
        return i < 0 || i + 1 >= AllSteps.Length ? null : AllSteps[i + 1];
    }
}

public sealed record PlayerState(
    int Index,
    string Name,
    int Life,
    ImmutableArray<int> Library,   // index 0 = top
    ImmutableArray<int> Hand,
    ImmutableArray<int> Graveyard,
    ManaPool Mana,
    int LandsPlayedThisTurn,
    bool AttemptedDrawFromEmpty,   // set on draw attempt, cleared after SBA check (704.5b)
    bool HasLost,
    bool HasLeft,
    int MulligansTaken,
    bool HasKeptMulligan,
    int PoisonCounters = 0,         // stubbed in Phase 2 (model only, no producers)
    string? CommanderDefId = null, // designated commander definition (controlsCommander predicate)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PartnerDefId = null, // serialized only when set (older logs keep their hash); D1: a second commander (702.124); its color identity joins the first's (INT-7)
    // CZ (0.3.23, CR 903.8): times this player has cast each commander card (by key) from the command zone. Folded from
    // SpellCastEvent.FromCommandZone. Null when empty (serialized only when set).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableList<CommanderCount>? CommanderCasts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int EquipsThisTurn = 0, // E9a: equip abilities this player activated this turn, however paid
    // CZ (903.10a, 704.6c): combat damage this player has been dealt by each commander card (by key) over the game. Folded
    // from DamageDealtEvent.CommanderKey. Null when empty.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableList<CommanderDamageTaken>? CommanderDamage = null,
    // 0.3.42 (v0.28, walkthrough §4): spells this player has cast this turn, folded from SpellCastEvent (a copy put on the stack is
    // not cast, 707.10, and logs no SpellCastEvent) and reset at each turn's start. Rule of Law's ruling (2019-07-12): spells cast
    // before it arrived and spells that were countered count. Omitted at 0.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SpellsCastThisTurn = 0,
    // 0.3.42 (§4): "can't cast spells this turn" (Silence), set by CastProhibitedEvent, ended at the next turn's start (the engine
    // gives no priority in cleanup, so nothing is cast between 514.2 and then). Omitted when false.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CantCastThisTurn = false,
    // E8a row 8 (305.2): additional land plays granted this turn (Explore), set by AdditionalLandEvent, ended at the next turn's start.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ExtraLandsThisTurn = 0,
    // E8a row 1 (702.195a-b): the enduring story designation, set by EnduringStoryEvent and never removed.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HasEnduringStory = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HexproofThisTurn = false, // 702.11c (D95): until end of turn
    // "Their first noncreature spell each turn": the definition ids of the spells this player cast this turn, in order (an Adventure as what was
    // cast), folded from SpellCastEvent and cleared with SpellsCastThisTurn. Null when none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableList<string>? SpellIdsCastThisTurn = null
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableList<AttackTax>? AttackTaxes = null // D118 (508.1h): what each creature that attacks this player costs, and until whose turn; null: nothing
)
{
    public bool IsAlive => !HasLost && !HasLeft;
}

/// <summary>CZ (903.8): casts of the commander card <paramref name="Key"/> from the command zone.</summary>
public sealed record CommanderCount(int Key, int Casts);
/// <summary>CZ (903.10a): combat damage dealt by the commander card <paramref name="Key"/> over the game.</summary>
public sealed record CommanderDamageTaken(int Key, int Amount);

/// <summary>One use of a once-each-turn activated ability (602.5b): the object and its ability index.</summary>
public sealed record ActivationUse(int ObjectId, int AbilityIndex)
{
    /// <summary>E9a row 8: a triggered ability that "triggers only once each turn" has triggered: its place among the card's triggered
    /// abilities, below zero so that no activated ability shares it.</summary>
    public static ActivationUse OfTrigger(int objectId, int index) => new(objectId, -1 - index);
    /// <summary>D107 (606.3): a loyalty ability of this permanent was activated: one use for the permanent, whichever ability it was.</summary>
    public static ActivationUse OfLoyalty(int objectId) => new(objectId, int.MinValue);
}
/// <summary>When a player's most recent turn began: its turn number and the Seq of the PlayerTurnBeganEvent (302.6).</summary>
public sealed record TurnMark(int Player, int TurnNumber, int Seq);

public sealed record MulliganState(
    ImmutableArray<int> Order, // player indices in decision order (seating)
    int Position               // next index in Order needing a decision
);

public sealed record GameState(
    ulong Seed,
    RngState Rng,
    int NextObjectId,
    int NextStackId,
    int NextTriggerId,          // next queued/delayed trigger id (stated in TriggerQueuedEvent)
    int TurnNumber,             // 1-based; 0 = pre-game
    int ActivePlayer,           // seating index
    TurnStep Step,
    int PriorityPlayer,        // seating index holding priority (-1 = none/auto)
    int PassCount,              // consecutive passes (116 / 405)
    ImmutableArray<StackItem> Stack,       // last = top (LIFO)
    ImmutableArray<PlayerState> Players,
    ImmutableArray<int> Battlefield,
    ImmutableArray<int> Exile,
    ImmutableArray<int> Command,           // empty in Phase 2 (reserved)
    ImmutableDictionary<int, GameObject> Objects,
    ImmutableHashSet<int> Losers,          // seating indices that lost (704 / 800)
    ImmutableList<int> ExtraTurns,         // seating indices queued (500.7)
    ImmutableHashSet<TurnStep> StepsSkippedThisTurn, // (500.4 model)
    ImmutableArray<QueuedTrigger> QueuedTriggers,   // pending triggers (603.3, in-state for replay)
    ImmutableArray<DelayedTrigger> DelayedTriggers, // delayed triggers waiting for their step (603.7)
    ImmutableArray<ContinuousEffectEntry> ContinuousEffects, // active continuous effects (611; fold of created/expired/retired)
    int NextContinuousId, // next continuous-effect id (stated in ContinuousCreatedEvent)
    ImmutableArray<ReplacementEntry> ReplacementEffects, // active replacements (614-616; fold of created/expired/retired/applied)
    int NextReplacementId, // next replacement id (stated in ReplacementCreatedEvent)
    ImmutableArray<CopyEntry> CopyEffects, // active copies (707; fold of copied/retired facts)
    int NextCopyId, // next copy id (stated in CopiedEvent)
    CombatState? Combat,                   // combat declarations for this turn (null outside combat)
    GameStatus Status,
    MulliganState? Mulligan,
    int? Winner,                 // seating index if exactly one remains / game over
    // 0.3.1 (slice B1). Both are null in every pre-B state and serialized only when set, so pre-B logs rebuild to the same hash.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableList<ActivationUse>? ActivationsThisTurn = null, // 602.5b once-each-turn uses, keyed by object id (400.7); cleared at turn start
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableList<TurnMark>? TurnMarks = null, // latest turn start per player (302.6/602.5a); folded from PlayerTurnBeganEvent only
    // F (0.3.13, CR 716.3d): play-from-exile permissions; null when none, so older logs keep their hash.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableList<PlayPermission>? PlayPermissions = null,
    // CZ (0.3.23): the game was created in command-zone mode (GameCreatedEvent.CommandZone). Commanders are cards (903.3); the
    // name mode's def-id readings are off. Serialized only when true.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool CommandZoneMode = false,
    // 0.3.42 (v0.28, D78; 509.1c): this turn's block requirements (Grappling Hook); null when none, so older logs keep their hash.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableList<BlockAssignment>? BlockRequirements = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableList<BlockAllRequirement>? BlockAllRequirements = null, // 509.1c, 611.2c (D95): cleared at turn start too
    // 0.3.42 (v0.28, §5; 500.8, 505.1): combat phases begun this turn (entering BeginningOfCombat) and additional combat phases still
    // to come (ExtraPhaseAddedEvent). Both fold from facts, reset at turn start, and are omitted when 0.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    int CombatPhasesThisTurn = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    int ExtraCombats = 0,
    // 0.3.49 (v0.33, D84; 610.3, 603.7): linked exiles ("until ~ leaves the battlefield", and a delayed return's cards). Folded from
    // ExileLinkCreatedEvent / ExileLinkEndedEvent only (I3, I4), never cached on an object (I10); null when none, so older logs keep
    // their hash.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableList<ExileLink>? ExileLinks = null,
    // D112 (726.1): who is the monarch; null when nobody is, so older logs keep their hash. Set by MonarchEvent only.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Monarch = null
)
{
    public IEnumerable<int> AliveIndices =>
        Players.Where(p => p.IsAlive).Select(p => p.Index);

    public int AliveCount => Players.Count(p => p.IsAlive);

    public bool IsGameOver => Status == GameStatus.Finished;

    public PlayerState GetPlayer(int i) => Players[i];

    public GameObject? TryGetObject(int id) =>
        Objects.TryGetValue(id, out var o) ? o : null;

    /// <summary>Next alive player in seating order after <paramref name="from"/> (wraps).</summary>
    public int NextAliveAfter(int from)
    {
        int n = Players.Length;
        for (int k = 1; k <= n; k++)
        {
            int c = (from + k) % n;
            if (Players[c].IsAlive) return c;
        }
        return from;
    }
}
