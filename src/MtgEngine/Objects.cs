using System;
using System.Collections.Generic;
using System.Linq;
// Game objects + stack items. CR 400.7: zone change => new identity (new Id).
// New IDs are always stated in events by the engine; the applier never generates them.
using System.Collections.Immutable;

using System.Text.Json.Serialization;

namespace MtgEngine;

public enum Zone { Library, Hand, Battlefield, Graveyard, Stack, Exile, Command }

public enum TargetType { Player, Permanent, StackItem, Card } // 0.3.42 (§6): Card = a card in a graveyard (a triggered ability's chosen target)

/// <summary>An object in a zone. Identity = Id; moving zones creates a NEW GameObject with a new Id.
/// IsCopy marks a 707.10 spell copy on the stack (or, D119, a prepare spell's copy waiting in exile): when it would leave the
/// stack for any reason it ceases to exist instead of moving to a zone
/// (never a graveyard object). Clone permanents are real objects and are
/// NOT flagged — they go to a real graveyard when they die.</summary>
public sealed record GameObject(
    int Id,
    string DefinitionId,
    int OwnerIndex,
    int ControllerIndex,
    Zone Zone,
    bool Tapped = false,
    int Damage = 0,
    int PlusOneCounters = 0, // +1/+1 counters (Phase 2, layer 7d)
    int EnteredTurnNumber = 0, // turn this object entered its current zone (summoning-sickness tracking, Phase 2)
    bool DeathtouchDamage = false, // marked by damage from a deathtouch source (704.5h, 702.2b; cleared with damage, O-34)
    bool IsCopy = false, // 707.10a: spell-copy flag (a copy on the stack, or D119 a prepare spell's copy waiting in exile; Clone permanents are real)
    // AE (I20): the permanent or player this attachment is attached to (301.5c: one at most). Read only through
    // EffectHooks.HostOf: "attached" means HostOf != null (701.3d: a host that left leaves this stale, no event).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] Target? AttachedTo = null,
    // 613.7e: Seq of the AttachedEvent that last attached it (an Equipment gets a new timestamp each time it becomes attached).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AttachTimestamp = 0,
    // E1 (ruling 4ff86d6 ask 6): a token (111.1), set by TokenCreatedEvent's object and kept across zone moves. On the object,
    // not the definition: a token copy of a nontoken card is a token (707.2). Serialized only when true.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsToken = false,
    // F (0.3.13, CR 716.3b/716.3c): a spell on the stack cast as an Adventure (or a copy of one): it has only its alternative
    // characteristics. Set by SpellCastEvent / SpellCopiedEvent; every zone change builds a fresh object, so it never survives
    // leaving the stack (716.4). Serialized only when true.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AsAdventure = false,
    // 0.3.38 (v0.27, §5, rule 10): the turn number in which this object was last declared as an attacker (508.1), set by
    // AttackersDeclaredEvent; removal from combat keeps it, a new object (zone change) starts at 0. Serialized only when set.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AttackedTurn = 0,
    // 0.3.38 (v0.27, §4, D73; 712, 701.27): the back face is up (DefinitionId then names the back face's definition) and how
    // many times this object has transformed (701.27g). A new object (zone change, 400.7) starts front up at 0 (712.8).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Transformed = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int TransformCount = 0,
    // CZ (0.3.23, CR 903.3): a commander card. The id the card got in the command zone at setup, carried by every zone change
    // (MoveZone, RebuildProposed) like IsToken; never set on a token, a token copy or a spell copy. Read through
    // EffectHooks.IsCommander. Serialized only when set.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int? CommanderKey = null,
    // CZ (704.6d): the owner declined the command zone at a check while this object was in a graveyard or exile. A new object
    // (the next zone change) clears it. Set only by CommanderReturnDeclinedEvent. Serialized only when true.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CommanderReturnDeclined = false,
    // 0.3.37 (v0.26, 122.1j, INT-25): hone counters on this object. Read only by EffectHooks.LayeredPT (layer 7c, on the creature an
    // Equipment carrying them is attached to). A new object (400.7) starts with none. Serialized only when set.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int HoneCounters = 0,
    // 0.3.38 (v0.27, D71, 614.1c, walkthrough §2.6): the creature type / colour chosen as this permanent entered ("as this enters,
    // choose ..."), set on the move event's new object by the entry replacement pass. Not a copiable value (707.2); a new object
    // (400.7) starts with none. Serialized only when set.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChosenType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChosenColor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChosenWord = null, // D99 (607.2m): "as this enters, choose Khans or Dragons", like the two above
    // 0.3.42 (v0.28, §9; 702.116a): a myriad token: the id of the delayed trigger that exiles it at end of combat. Set on the token as
    // it is created; a new object (400.7) has none. Serialized only when set.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ExileMark = 0,
    // E10 (701.43a): the players (one bit each) who exerted this permanent and whose next untap step hasn't come. A new object has none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ExertedBy = 0,
    // Batch 7b (122.1): counters with other names ("charge", "gold"), by name; a new object (400.7, 122.2) has none. Null when empty.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<NamedCounter>? Counters = null,
    // D105 (701.15a): the players (one bit each) who goaded this permanent and whose next turn hasn't begun. Not an ability and not a copiable value; a new object has none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int GoadedBy = 0,
    // D105 (510.1a): the turn number in which this permanent assigns no combat damage.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int NoCombatDamageTurn = 0,
    // D109 (717.2b): a Class's level, 0 for the first: a designation, not copiable; it stays when the controller changes, and a new object has none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ClassLevel = 0,
    // D117 (508.1c): the players this permanent can't attack in one combat. Not an ability and not a copiable value; a new object has none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AttackBar? AttackBar = null,
    // D119 (723.3): the id of the waiting copy of its prepare spell while this permanent is prepared, else 0. Not an ability and not a copiable value; a new object has none.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Prepared = 0
);

/// <summary>F (CR 716.3d): Player may play the exiled card ObjectId for as long as it remains exiled. A new object (400.7) has
/// no entry: the applier drops the entry when the object leaves exile.
/// 0.3.42 (v0.28, walkthrough 2026-12-17-batch4 §6; 601.3): FromGraveyard = "you may cast target card from your graveyard this
/// turn" (Norika): cast only, never a land play; it ends when the card leaves the graveyard (400.7) and, with UntilEndOfTurn, at
/// cleanup (514.2). Both default false and are omitted from logs and state (older bytes unchanged).</summary>
/// <summary>0.3.49 (v0.33, D84; 610.3, 400.7): cards an effect exiled that return to the battlefield later. LinkId is the Seq of the
/// ExileLinkCreatedEvent. SourceObjectId: the permanent whose leaving returns them ("until ~ leaves the battlefield", Banishing Light),
/// or -1 for a delayed return (Eerie Interlude: its delayed trigger names the link). ExiledIds are the cards' ids in exile; one that
/// left exile is a new object (400.7) and doesn't return. Under: "owner" or "you" (Controller, the ability's controller).</summary>
public sealed record ExileLink(int LinkId, int SourceObjectId, int Controller, ImmutableArray<int> ExiledIds, string Under)
{
    /// <summary>D110 (406.3, 607.2a): the cards are face down, exiled with the source, and return nowhere; Lookers: who may look at them, one bit for each player. Such a link ends when its last card leaves exile,
    /// not when the source does. Both are left out when unset, so older logs keep their bytes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FaceDown { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Lookers { get; init; }
}

public sealed record PlayPermission(int ObjectId, int Player, string Rule,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool FromGraveyard = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool UntilEndOfTurn = false,
    // D99 (701.18b): Play = "you may play that card": a land or an Adventure too (unset: the two older uses, casts only). Until = "untilEndOfYourNextTurn" or
    // "untilYourNextEndStep" (PlayFromExile; "this turn" stays UntilEndOfTurn). GrantedTurn: the turn it was given in, for the first of them.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Play = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Until = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] int GrantedTurn = 0);

public sealed record Target(TargetType Type, int Id);

public enum StackItemKind { Spell, ActivatedAbility, TriggeredAbility }

/// <summary>One entry on the stack (CR 405). Spells + basic activated/triggered abilities.</summary>
public sealed record StackItem(
    int StackId,
    StackItemKind Kind,
    string DefinitionId,
    int ControllerIndex,
    int SourceObjectId,
    ImmutableArray<Target> Targets,
    string? TriggerName = null, // for triggered abilities, human-readable
    string? ConditionControlsDef = null, // intervening-if carried from queue (checked at resolution)
    bool FromDelayed = false, // fired from a delayed trigger (603.7): execute, never re-delay
    CardEffect Effect = CardEffect.None, // queued trigger's own effect (resolution never re-derives from def)
    int EffectValue = 0,
    TurnStep? DelayedUntilStep = null, // delay routing stated at queue time (603.7)
    string? EffectTargetPlayer = null, // fixed player selector for one-shot trigger effects
    bool RequiresCommander = false, // intervening-if controlsCommander (checked at queue + place + resolve)
    // 0.3.1 (slice B1): activated abilities. Serialized only when set, so pre-B states hash as before.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AbilityIndex = 0, // index into CardDefinition.Activated
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LastKnownInfo? SourceLki = null, // 113.7a/608.2h: refreshed when the source moves
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<AbilityEffect>? Effects = null, // 0.3.2: the ability's effect list (finding 13)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ManaColor? ManaColor = null, // G1: a triggered addMana's color, stated at placement
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SearchSpec? Search = null, // I: a triggered search, stated at placement
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null, // 0.3.25: a triggered computed amount, read at resolution (608.2h)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? Pump = null, // 0.3.26: a triggered pump on its source, stated at placement
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TokenId = null, // 0.3.27: a triggered createToken's token definition
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetSpec = null // 0.3.28: the chosen target's selector (603.3d, 608.2b)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false // 0.3.29: "you may" (603.5, 608.2d)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GrantedFrom = null // 0.3.36: a granted activated ability's source definition (113.7a: resolves after the grant ends)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int GrantedIndex = 0 // 0.3.36: its index in that definition's GrantedAbilities
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Condition = null // 0.3.37: a v0.6 intervening-if (603.4), rechecked on resolution
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<string> ManaRiders = default // 0.3.38 (D72): a spell's mana riders (keywords its permanent gains until end of turn)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SourceTransformStamp = 0 // 0.3.38 (701.27g): a transform trigger's source TransformCount + 1 when put on the stack
)
{
    /// <summary>601.2b, 602.2b (D95): the modes, their targets and the promised opponent. Targets holds the same targets in one list.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CastChoices? Choices { get; init; }
    /// <summary>D118 (704.5s): the number of the chapter ability of a Saga that this is; 0 for everything else, also for a copy of one, which never triggered (707.10).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Chapter { get; init; }
}

/// <summary>509.1c: every creature <paramref name="Player"/>'s opponents control blocks <paramref name="AttackerId"/> this turn if able.</summary>
public sealed record BlockAllRequirement(int AttackerId, int Player);

/// <summary>
/// Last-known information (CR 608.2h, 603.10): what an object looked like as it left
/// its zone. Logged inside zone-change events so triggers and replay read the log,
/// never out-of-state copies. Characteristics/abilities resolve via DefinitionId.
/// </summary>
public sealed record LastKnownInfo(
    string DefinitionId,
    int OwnerIndex,
    int ControllerIndex,
    bool Tapped,
    int Damage,
    int Power,        // effective power (base + counters + static pumps)
    int Toughness,    // effective toughness (base + counters + static pumps)
    int PlusOneCounters,
    bool IsLegendary,
    // E1 (ruling 4ff86d6 ask 3): the characteristics trigger detection reads for a departed object (603.10a): layer-4 types and
    // subtypes, the token flag, and the attachments that had it as host (AE ask 5: "whenever equipped creature dies"). Built
    // from the same view as the rest of the LKI (S0 inside a group). Null on logs written before E1.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? Types = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? Subtypes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsToken = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<AttachmentInfo>? Attachments = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AttachedTo = null, // 608.2h: the permanent it was attached to (Umezawa's Jitte, 2005-02-01)
    // D100 (608.2h, 113.7a): the colours it had, only when they were not the printed ones of DefinitionId (a copy, a layer-5 effect).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? Colors = null,
    // D104 (608.2h, 707.2): what it was a copy of, with its exceptions, only for an object that was a copy.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CopyEntry? Copy = null
);

/// <summary>E1: one object attached to a departed host, as it was immediately before the event (603.10a).</summary>
public sealed record AttachmentInfo(int Id, string DefinitionId);

/// <summary>
/// A triggered ability waiting to be put on the stack (CR 603.3). Lives in
/// GameState.QueuedTriggers so replay folds TriggerQueued/TriggerPlaced events
/// without re-running trigger detection (no Cards database in the applier).
/// </summary>
public sealed record QueuedTrigger(
    int TriggerId,          // deterministic, stated in TriggerQueuedEvent
    int Controller,
    string DefinitionId,    // source card
    int SourceObjectId,     // may dangle after zone change; LastKnown is source of truth
    string TriggerName,
    CardEffect Effect,
    int EffectValue,
    int TriggeringEventSeq, // Seq of the event that caused the trigger (move, damage, step, draw)
    LastKnownInfo LastKnown,
    TurnStep? DelayedUntilStep = null, // delay routing stated at queue time (603.7)
    string? ConditionControlsDef = null, // intervening-if carried from definition (Phase 2)
    bool FromDelayed = false, // fired from a delayed trigger: execute on resolution, never re-delay
    string? EffectTargetPlayer = null, // fixed player selector for one-shot trigger effects
    bool RequiresCommander = false, // intervening-if controlsCommander (checked at queue + place + resolve)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ManaColor? ManaColor = null, // G1: a triggered addMana's color
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SearchSpec? Search = null, // I: a triggered search
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null, // 0.3.25: a computed amount, read at resolution
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? Pump = null, // 0.3.26: a triggered pump on its source
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TokenId = null, // 0.3.27: a triggered createToken's token definition
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetSpec = null // 0.3.28: the chosen target's selector (603.3d, 608.2b)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OncePerTurn = null // E9a row 8: this trigger uses up the ability's one each turn
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false // 0.3.29: "you may" (603.5, 608.2d)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Condition = null // 0.3.37: a v0.6 intervening-if (603.4)
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TriggerRef? Ability = null // D102: which ability of which card this is, for the ordering question only
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? Cause = null // D102: the objects a watcher saw ("whenever a creature you control dies"), for the ordering question only
    ,[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Chapter = 0 // D118 (704.5s): the number of the chapter ability of a Saga that this is
);

/// <summary>A delayed triggered ability (CR 603.7) waiting for its step. Lives in state.</summary>
public sealed record DelayedTrigger(
    int TriggerId,
    int Controller,
    string DefinitionId,
    int SourceObjectId, // may dangle; LastKnown is source of truth
    string TriggerName,
    CardEffect Effect,
    int EffectValue,
    int FireTurnNumber,
    TurnStep FireStep,
    LastKnownInfo LastKnown,
    string? EffectTargetPlayer = null, // fixed player selector for one-shot trigger effects
    bool RequiresCommander = false, // intervening-if controlsCommander (checked at fire)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null, // 0.3.25: read when the fired trigger resolves
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool YourStep = false // D99: "your next end step": the first FireStep of a turn of its controller's, from FireTurnNumber on
)
{
    /// <summary>D108: "that player's next end step": the same for this player, who need not be the ability's controller (603.7d-g). A step that is skipped is not it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? StepOf { get; init; }
}

/// <summary>One active continuous effect (CR 611; layers slice carries the full
/// layer-mapped params). Lives in GameState.ContinuousEffects, which is purely
/// a fold of the logged continuousCreated/expired/retired facts, never
/// independently mutated (Q1). Node params mirror StaticDef; Power/Toughness
/// are deltas for pump/modifyPT and constants for definePT/setPT. New optional
/// fields default to null so older v2 logs (pump-only entries) still fold.</summary>
public sealed record ContinuousEffectEntry(
    [property: JsonPropertyOrder(-4)] int Id, // deterministic, stated in ContinuousCreatedEvent (validated like trigger ids)
    [property: JsonPropertyOrder(-3)] int SourceObjectId, // permanent whose static ability generated this entry
    [property: JsonPropertyOrder(-2)] string SourceDefId, // definition id of the source (diagnostics; behavior reads the entry)
    string Node, // layer-mapped static node (see DslVocabulary.StaticEffects)
    int Power, // power delta/constant (+N)
    int Toughness, // toughness delta/constant (+N)
    string Target, // team, e.g. "otherCreaturesYouControl"
    string Duration, // indefinite | untilEndOfTurn | whileSourceRemains | asLongAs
    string? WhileControlsDef, // asLongAs: controller must control this definition id (read-time gate)
    bool WhileRequiresCommander, // asLongAs: controlsCommander (read-time gate)
    int Timestamp, // creating event's Seq (613.7; simultaneous ETBs get distinct Seqs)
    string? Player = null, // setController target player ("you"/"opponent")
    ImmutableArray<string>? Colors = null, // changeColors color list
    string? Keyword = null, // grantKeyword/removeKeyword keyword (lowercase)
    ImmutableArray<string>? AddTypes = null, // changeTypes additions (card types)
    ImmutableArray<string>? RemoveTypes = null, // changeTypes removals (card types)
    ImmutableArray<string>? AddSubtypes = null, // changeTypes additions (subtypes)
    ImmutableArray<string>? RemoveSubtypes = null, // changeTypes removals (subtypes)
    // 0.3.2 (slice B2, finding 4/F6): resolution-created entries. Null/default on every static entry and every pre-B2 log.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origin = null,          // "resolution"; null = static ability
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? AffectedIds = null,  // 611.2c: locked set (object ids)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ControllerPlayer = null,  // setController: the resolved "you" (113.7a)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CreatedTurn = null,       // turn created (302.6 after gain control)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhileCond = null,       // 0.3.36: asLongAs v0.6 condition (StaticConditionHolds)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceZone = null,      // 0.3.36: "graveyard" (113.6b, Anger); null = battlefield
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? GrantIndex = null,         // 0.3.36: grantAbility: index into the source definition's GrantedAbilities
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Amounts = null          // 0.3.45: modifyPT's computed amounts (v0.6 JSON), read in layer 7c
)
{
    /// <summary>D121 (608.2d, 611.2c): the colour (a letter) or creature type chosen as the effect was made, and who made it: for the players, read by no rule. Null and 0 without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Chosen { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int ChosenBy { get; init; }
    /// <summary>D133 (611.2c): a rule on a group (node `groupRule`): the description, read each time, and the player it calls "you".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RuleGroup { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int RuleBy { get; init; }
    [JsonPropertyOrder(-1)] // written out here it would come last: the JSON keeps its order
    public string Node { get; init { field = value; Layer = EffectHooks.LayerOf(value); } } = Node;
    /// <summary>The node's layer (EffectHooks.LayerOf), settled whenever the node is, so never a value that comes later (this record is compared by value).
    /// Not in the JSON (not public).</summary>
    internal int Layer { get; private init; } = EffectHooks.LayerOf(Node);
}

/// <summary>One active replacement effect (CR 614-616; hook slice carries the
/// permanent-based replacements). Lives in GameState.ReplacementEffects, which
/// is purely a fold of the logged replacementCreated/expired/retired/applied
/// facts, never independently mutated (same discipline as Q1 for continuous
/// effects). Node params mirror ReplacementDef. ShieldRemaining tracks a
/// preventDamage shield's unspent amount (only meaningful for preventDamage;
/// installed by creation, consumed by logged applications).</summary>
public sealed record ReplacementEntry(
    int Id, // deterministic, stated in ReplacementCreatedEvent (validated like trigger ids)
    int SourceObjectId, // permanent whose replacement ability generated this entry
    string SourceDefId, // definition id of the source (diagnostics; behavior reads the entry)
    string ReplacesEvent, // draw | damage | dies | zoneChange | lifeGain | lifeLoss
    string Scope, // you | each | self (per-event meaning in ReplacementDef docs)
    string? FromZone, // optional zone filter (zone names)
    string? ToZone, // optional zone filter (zone names)
    string InsteadNode, // skip | moveZone | preventDamage | draw | gainLife | createToken
    int InsteadAmount, // preventDamage shield amount at creation (+N; 0 for skip/moveZone/doubling)
    bool InsteadDoubles, // gainLife mode=double (0.2.14): double the replaced gain; InsteadAmount is 0
    string? InsteadTarget, // preventDamage target (anyTarget word)
    string? InsteadDestination, // moveZone destination zone name
    string Duration, // indefinite | untilEndOfTurn | whileSourceRemains | asLongAs
    string? WhileControlsDef, // asLongAs: controller must control this definition id (read-time gate)
    bool WhileRequiresCommander, // asLongAs: controlsCommander (read-time gate)
    int Timestamp, // creating event's Seq (613.7 analog; simultaneous ETBs get distinct Seqs)
    int ShieldRemaining, // preventDamage shield's unspent amount (installed = InsteadAmount; consumed by applications)
    int ControllerIndex = -1, // explicit controller for spell-anchored entries (0.2.12; -1 = derive from battlefield source)
    string DamageScope = "all", // 0.2.15: all | combat (damage only; legacy logs lack the field and fold to all)
    string? InsteadTokenId = null, // 0.2.16: createToken token definition (loader-registered extra def; null otherwise; legacy logs fold to null)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PreventAll = false, // 0.3.31: preventDamage "all" (never counted, never exhausted); omitted when false
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhileTurn = null, // 0.3.31: asLongAs gate "turn" (you | opponent), read at the event (615.1, I23); omitted when null
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DefIndex = null, // 0.3.38 (D71): an other-scope entersBattlefield entry's ability index in its source definition (its `affected` is read there); omitted when null. 0.3.42: also a damage entry with a source filter or a `controls` gate (read there)
    // 0.3.42 (D76, 609.7a, 614.9): a redirect made at resolution (Opal-Eye): SourceObjectFilter = the chosen source's object id (a new
    // object after a zone change is another source, 400.7), RedirectTo = the object the damage is dealt to instead. ConsumedDealing =
    // the simultaneous dealing it was first applied in (it applies to that dealing's other events, then retires; reviewer Q1).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SourceObjectFilter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RedirectTo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ConsumedDealing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RecipientSelector = null, // D95: with InsteadTarget "youAndGroup": the permanents (JSON), read when damage would be dealt
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceColor = null // D101 (609.7b): only damage from sources of this colour (a letter), read when it would be dealt; chosen as the spell resolved, so no definition has it (611.2c)
);

/// <summary>One active copy effect (CR 707; copy slice). Lives in
/// GameState.CopyEffects, which is purely a fold of the logged Copied/
/// CopyRetired facts, never independently mutated (same discipline as Q1 for
/// continuous and replacement effects). CopiedDefId is the ULTIMATE printed
/// definition the copy takes characteristics from (copy chains resolve at
/// snapshot time, exceptions unioned); the overlay swaps the object's printed
/// fields for the copied ones minus ExceptKeywords/ExceptTypes. Timestamp is
/// the entering event's Seq.</summary>
public sealed record CopyEntry(
    int Id, // deterministic, stated in CopiedEvent (validated like trigger ids)
    int ObjectId, // the copying object (a zone change gives a new id, so the entry retires with its object)
    string CopiedDefId, // ultimate printed definition id being copied
    ImmutableArray<string>? ExceptKeywords, // keywords dropped from the copy (707.2 exceptions)
    ImmutableArray<string>? ExceptTypes, // types/subtypes dropped from the copy
    int Timestamp, // entering event's Seq
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? ExceptSupertypes = null // D104: supertypes dropped from the copy ("isn't legendary")
);

/// <summary>One attacker declaration (CR 508). DefenderPlayerIndex: the defending player (508.5), whom it attacks unless PlaneswalkerId is set.</summary>
public sealed record AttackerDecl(
    int AttackerId,
    int DefenderPlayerIndex,
    bool RemovedFromCombat = false,
    bool WasBlocked = false // set when at least one blocker is declared for it (509.1h)
)
{
    /// <summary>D107 (508.1b): the planeswalker it was declared as attacking, or null (the player). DefenderPlayerIndex is then its controller, the defending player (508.5).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PlaneswalkerId { get; init; }
}

/// <summary>One blocker declaration (CR 509): BlockerId blocks AttackerId.</summary>
public sealed record BlockerDecl(
    int BlockerId,
    int AttackerId
);

/// <summary>Ordered blockers for one attacker (pre-Foundations 509.2; not in the current CR, see HANDOFF).</summary>
public sealed record OrderedBlockers(
    int AttackerId,
    ImmutableArray<int> OrderedBlockerIds
);

/// <summary>Combat state for the current turn. Null outside combat steps.</summary>
public sealed record CombatState(
    int AttackingPlayer,
    ImmutableArray<AttackerDecl> Attackers,
    ImmutableArray<BlockerDecl> Blockers,
    ImmutableHashSet<int> RemovedFromCombat, // object ids removed from combat (509.1h etc.)
    bool FirstStrikeDamageDone,              // first-strike damage step completed this combat
    ImmutableArray<OrderedBlockers> BlockerOrders, // per-attacker blocker order (pre-Foundations 509.2)
    ImmutableHashSet<int> BlockersDeclaredBy, // defending players that declared this combat (replay fidelity)
    // 0.3.38 (ruling 41a321a-double-strike, 510.4): the attackers and blockers that had first strike or double strike as the first
    // combat damage step began (FirstStrikeStepBeganEvent); null when there was no first combat damage step.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableHashSet<int>? FirstStepStrikers = null
)
{
    /// <summary>506.4: whether a declared attacker is still in combat: neither its own flag (its defending player left) nor the removed list (it left, or its controller changed) says no.</summary>
    public bool InCombat(AttackerDecl a) => !a.RemovedFromCombat && !RemovedFromCombat.Contains(a.AttackerId);
}

/// <summary>I2 (D1): state records hold immutable collections; built from loader/definition lists at the point they enter state.</summary>
internal static class ImmutableState
{
    public static ImmutableArray<T>? ToImmutableOrNull<T>(this IEnumerable<T>? xs) => xs == null ? null : xs.ToImmutableArray();
}
