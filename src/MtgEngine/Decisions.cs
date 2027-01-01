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
[JsonDerivedType(typeof(AbilityTargetsRequest), "abilityTargets")]
[JsonDerivedType(typeof(AbilityCostChoiceRequest), "abilityCostChoice")]
[JsonDerivedType(typeof(AlternativeCostRequest), "alternativeCost")]
[JsonDerivedType(typeof(ChooseModesRequest), "chooseModes")]
[JsonDerivedType(typeof(GiftRequest), "gift")]
[JsonDerivedType(typeof(ChooseXRequest), "chooseX")]
[JsonDerivedType(typeof(AbilityManaPaymentRequest), "abilityMana")]
[JsonDerivedType(typeof(ManaChoiceRequest), "manaChoice")]
[JsonDerivedType(typeof(ChooseManaMixRequest), "chooseManaMix")]
[JsonDerivedType(typeof(SearchLibraryRequest), "searchLibrary")]
[JsonDerivedType(typeof(ArrangeLibraryTopRequest), "arrangeLibraryTop")]
[JsonDerivedType(typeof(AssignFoundCardsRequest), "assignFoundCards")]
[JsonDerivedType(typeof(CommanderZoneChoiceRequest), "commanderZoneChoice")]
[JsonDerivedType(typeof(OptionalEffectRequest), "optionalEffect")]
[JsonDerivedType(typeof(ManaSourcesRequest), "manaSources")]
[JsonDerivedType(typeof(EntryChoiceRequest), "entryChoice")]
[JsonDerivedType(typeof(ChooseSourceRequest), "chooseSource")]
[JsonDerivedType(typeof(AttackCostRequest), "attackCost")]
[JsonDerivedType(typeof(ChooseObjectsRequest), "chooseObjects")]
[JsonDerivedType(typeof(ChooseWordRequest), "chooseWord")]
[JsonDerivedType(typeof(ProliferateRequest), "proliferate")]
[JsonDerivedType(typeof(LibraryLookRequest), "libraryLook")]
[JsonDerivedType(typeof(FreeCastRequest), "freeCast")]
[JsonDerivedType(typeof(ScryRequest), "scry")]
[JsonDerivedType(typeof(LoopAnswerRequest), "loopAnswer")]
public abstract record DecisionRequest(int RequestId, int PlayerIndex, string Kind)
{
    /// <summary>0.3.40 (PlayerApi 1.4.0, D75): true when this request belongs to a cast or activation not yet committed, so a
    /// CancelResponse drops it and asks the same player for priority again (734.1-734.2, nothing to reverse). False on every other
    /// request. Never serialized: false on a request read back from a log.</summary>
    [JsonIgnore] public bool Cancelable { get; init; }
}

/// <summary>1.22.0 (D100; 608.2g): "you may cast a spell from your hand without paying its mana cost", asked while the source's spell or ability resolves: one of the options, or
/// none. After a choice come the usual questions of a cast, still during that resolution; a cancel there returns to this question. To its seat only (the options are hand cards).</summary>
public sealed record FreeCastRequest(int RequestId, int PlayerIndex, int SourceObjectId, ImmutableArray<FreeCastOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "FreeCast");
/// <summary>One card, and the definition it would be cast as: itself or its Adventure (716.3a), with that half's printed mana value.</summary>
public readonly record struct FreeCastOption(int CardObjectId, string DefinitionId, int ManaValue)
{
    /// <summary>1.31.0 (D110): the card is a land and would be played, not cast (Mosswort Bridge).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Land { get; init; }
}

public sealed record MulliganRequest(int RequestId, int PlayerIndex, ImmutableArray<int> HandCardIds, int MulligansTaken)
    : DecisionRequest(RequestId, PlayerIndex, "Mulligan");

public sealed record BottomCardsRequest(int RequestId, int PlayerIndex, int CountToBottom, ImmutableArray<int> HandCardIds)
    : DecisionRequest(RequestId, PlayerIndex, "BottomCards");

public enum PriorityActionType { Pass, PlayLand, CastSpell, ActivateManaAbility, ActivateAbility, CastAdventure, ProposeLoop } // F: CastAdventure (CR 716.3), appended. D126: ProposeLoop (733.2a), never in Available: see PreviewLoop

/// <summary>One legal priority action. AbilityIndex (0.3.1) names which of the object's activated abilities
/// (CardDefinition.Activated) an ActivateAbility entry is; serialized only when nonzero, so older logs read unchanged.</summary>
public sealed record AvailableAction(PriorityActionType Type, int CardObjectId, string DefinitionId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AbilityIndex = 0)
{
    /// <summary>0.3.32 (PLAYER_API.md §4): the seat's current mana pool pays this action's total now. Never serialized (the log's
    /// bytes do not move); true on a request read back from a log.</summary>
    [JsonIgnore] public bool Payable { get; init; } = true;
    /// <summary>0.3.32 (ruling f6653ff item 3): the pool plus a plan of the seat's offered mana abilities ({T}-only; 0.3.40: also sacrifice-self, D75) pays it. Never serialized.</summary>
    [JsonIgnore] public bool Affordable { get; init; } = true;
    /// <summary>0.3.32: when Affordable and not Payable, the mana abilities to activate first (in order), by the documented rule;
    /// otherwise empty. Not promised to stay valid after another action changes the board. Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<ManaStep> ManaPlan { get; init; } = ImmutableArray<ManaStep>.Empty;
    /// <summary>0.3.39 (PlayerApi 1.3.0, D74): for an ActivateAbility entry, printed or granted, the ability as a player reads it
    /// ("{2}, Sacrifice Wrench: Draw a card."); null for every other entry. Never serialized: null on a request read back from a log.</summary>
    [JsonIgnore] public string? Sentence { get; init; }
    /// <summary>1.28.0 (D107; 606): for a loyalty ability, the change of loyalty its cost is (+1, 0, −2); null for every other action. Never serialized.</summary>
    [JsonIgnore] public int? LoyaltyChange { get; init; }
    /// <summary>0.3.41 (PlayerApi 1.5.0, ask 1; 605.1a): true for every ActivateManaAbility entry and for an ActivateAbility entry
    /// whose ability is a mana ability by the engine's own test (ActivatedDef.IsManaAbility); false otherwise. Never serialized.</summary>
    [JsonIgnore] public bool IsManaAbility { get; init; }
    /// <summary>0.3.41 (PlayerApi 1.5.0, ask 2; 601.2c, 115.1): how many targets the next target request asks for: a CastSpell's
    /// definition's, a CastAdventure's Adventure's, an ActivateAbility's ability's; 0 for every other entry. Exact today (0 or 1;
    /// no modes, kicker or "up to N" exist). Never serialized.</summary>
    [JsonIgnore] public int TargetsRequired { get; init; }
}

/// <summary>0.3.32 (ruling f6653ff item 3): one step of a mana plan. Type and AbilityIndex name the exact offered action
/// (ActivateManaAbility or ActivateAbility); Choice answers the ManaChoiceRequest that ability asks, when it asks one.</summary>
public sealed record ManaStep(PriorityActionType Type, int ObjectId, int AbilityIndex, ManaColor? Choice)
{
    /// <summary>0.3.40 (PlayerApi 1.4.0, D75): the step sacrifices its source (a Treasure). Never serialized.</summary>
    [JsonIgnore] public bool Sacrifices { get; init; }
}

public sealed record PriorityActionRequest(int RequestId, int PlayerIndex, TurnStep Step, bool CanPlaySorcerySpeed, ImmutableArray<AvailableAction> Available)
    : DecisionRequest(RequestId, PlayerIndex, "Priority")
{
    /// <summary>1.39.0 (D126; 733.2c): this player stopped a proposed loop here, so a pass is refused: something else must be done first. False when there is nothing they could do.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool MustAct { get; init; }
}

public sealed record TargetSelectionRequest(int RequestId, int PlayerIndex, int HandCardId, string DefinitionId, string TargetType, ImmutableArray<TargetOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "Targets")
{
    /// <summary>0.3.49 (PlayerApi 1.8.0, D84; 601.2c, 115.1d): "any number of target ..." (Eerie Interlude): how many targets to choose,
    /// inclusive, each a different option (Min 0, Max the number of options). Both absent: exactly the spell's TargetsRequired (old logs keep their bytes).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Min { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Max { get; init; }
    /// <summary>1.17.0 (700.2c): the mode these targets are for (its number in ChooseModesRequest); one request for each chosen mode that targets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Mode { get; init; }
}

/// <summary>Choose new targets for a spell copy (CR 707.10b): issued at
/// resolution by the copy effect, answered by the copy's controller.
/// Unlike TargetSelectionRequest this carries no hand card, stages no
/// PendingCast, and triggers no mana payment — the copy is never cast.
/// Answer: exactly the copied spell's number of targets, each legal; or an
/// EMPTY Targets, which means "keep all the copied spell's targets" (115.7d,
/// 707.10c: they may stay even if now illegal; the copy then fails to resolve
/// normally, 608.2b). The empty answer alone skips validation (ruling
/// 2d60a72 F4). Not asked at all when fewer options are live than the copy
/// needs: the copy keeps the original targets (F1).</summary>
public sealed record ChooseCopyTargetsRequest(int RequestId, int PlayerIndex, int SourceStackId, string CopiedDefinitionId, ImmutableArray<TargetOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseCopyTargets")
{
    /// <summary>1.17.0 (700.2g): the mode of the copied spell these targets are for. An empty answer keeps that mode's targets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Mode { get; init; }
    /// <summary>1.18.0 (D96; 601.2c, 707.10c): how many different targets to name, as many as the copied spell has; absent: the number the card prints (one, for a mode).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Count { get; init; }
    /// <summary>1.33.0 (D116; 115.7d): the targets these would replace, in order. An answer names as many, place by place: one that is repeated in its place stays, even if illegal; an empty
    /// answer keeps them all. Absent where a spell copies a spell.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<Target>? Current { get; init; }
    /// <summary>1.33.0 (D116): true: new targets for the spell or ability itself, not for a copy of it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Original { get; init; }
}

public sealed record TargetOption(TargetType Type, int Id, string Label, ManaCost? WardCost = null);

// --- 0.3.1 (slice B1): activation decisions. Each lists every legal answer explicitly (the agent never computes legality)
// and shows only what the deciding player may know (their own hand, their own pool, public objects).

/// <summary>Choose the target of an activated ability (601.2c via 602.2b). Not keyed to a hand card: the source is the
/// object whose ability is being activated. Options are every legal target for which the whole activation can still be
/// paid (a target whose ward cost could not be paid is not offered).</summary>
/// <summary>0.3.28 (walkthrough 2026-12-03 §B, 603.3d): with TriggerId set, the targets of that queued triggered ability, chosen as it is
/// put on the stack (AbilityIndex is then -1).</summary>
public sealed record AbilityTargetsRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, string Description, ImmutableArray<TargetOption> Options,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? TriggerId = null)
    : DecisionRequest(RequestId, PlayerIndex, "AbilityTargets")
{
    /// <summary>0.3.39 (PlayerApi 1.3.0, D74): what a player reads: "Choose the target for Wrench: {3}, {T}: Tap target creature."
    /// Description stays the log's text (its 0.3.38 bytes). Never serialized: null on a request read back from a log.</summary>
    [JsonIgnore] public string? Sentence { get; init; }
    /// <summary>0.3.42 (PlayerApi 1.6.0, walkthrough 2026-12-17 §10; 115.1d): for a target group that isn't exactly one target ("any number
    /// of target Equipment", "up to one target creature"), how many to choose, inclusive. Both absent: exactly one (old logs keep their bytes).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Min { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Max { get; init; }
    /// <summary>E9b (603.3d): the player this target is chosen for ("for each opponent, ... target creature that player controls"); absent otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ForPlayer { get; init; }
}

/// <summary>Choose which cards pay a "discard N cards" activation cost (601.2h). Options are every legal set of exactly
/// N cards from the activator's own hand; asked only when more than one set exists.
/// 0.3.48 (PlayerApi 1.7.0, D83): also a spell's additional cost (601.2b, 601.2h): then <see cref="SpellObjectId"/> names the card being
/// cast (SourceObjectId is the same card and AbilityIndex is 0 and means nothing); it is never among the options (601.2a).</summary>
public sealed record AbilityCostChoiceRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, string CostKind, int Count,
    ImmutableArray<ImmutableArray<int>> Options)
    : DecisionRequest(RequestId, PlayerIndex, "AbilityCostChoice")
{
    /// <summary>0.3.48 (PlayerApi 1.7.0): the card being cast when this is a spell's additional cost; null for an activation (old logs
    /// keep their bytes).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SpellObjectId { get; init; }
}

/// <summary>0.3.48 (PlayerApi 1.7.0, D83): choose exactly <paramref name="Count"/> of <paramref name="Options"/> (object ids) for an effect
/// that names no target ("return a land you control to its owner's hand": 608.2c, not targeting, so hexproof does not matter).
/// <paramref name="SourceObjectId"/> is the resolving ability's source; <paramref name="Description"/> says what happens to the chosen
/// objects. Asked only when there are more options than Count. Answer with a ChooseObjectsResponse.</summary>
public sealed record ChooseObjectsRequest(int RequestId, int PlayerIndex, int SourceObjectId, int Count, ImmutableArray<int> Options, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseObjects")
{
    /// <summary>E8b (401.4): the order of the answer matters: Chosen[0] ends on top of the library; Options are then the player's own hand.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Ordered { get; init; }
    /// <summary>1.29.0 (D108): the fewest to choose ("you may choose": 0, and Chosen may be empty); absent: exactly Count.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Min { get; init; }
    /// <summary>1.29.0 (D108): the player whose permanents the options are, where one player chooses for each ("for each player, choose a creature that player controls"); absent otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ForPlayer { get; init; }
    /// <summary>1.29.0 (D108): where each player chooses in turn, what those before chose (they are known, Wizards 2021-07-23); the same may be chosen again. Absent: nothing yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? Earlier { get; init; }
}

/// <summary>0.3.50 (PlayerApi 1.9.0; 701.22a): scry <paramref name="Count"/>. <paramref name="Cards"/> are the top cards of the player's own
/// library, top first (all of them when the library holds fewer than Count, 609.3); only this seat is asked and only this seat's
/// CardFacts learn them (I24, P2). <paramref name="SourceObjectId"/> is the resolving ability's source. Answer with a ScryResponse
/// that names each card exactly once: Top (back on top, Top[0] the new top card) and Bottom (to the bottom, the last one the new
/// bottom card); either list may be empty.</summary>
public sealed record ScryRequest(int RequestId, int PlayerIndex, int SourceObjectId, int Count, ImmutableArray<int> Cards, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "Scry")
{
    /// <summary>The definition id of each card of Cards, same order (the scrying player looks at them, 701.22a). Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<string> CardDefinitions { get; init; } = ImmutableArray<string>.Empty;
}

/// <summary>Choose how the activator's own mana pays an activation's mana cost (ward included). Options are every distinct
/// pool-after-payment allocation of the generic part; asked only when more than one exists (ruling 50fa442 ask 6).</summary>
public sealed record AbilityManaPaymentRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, ManaCost Cost, ManaPool Available,
    ImmutableArray<ManaAllocation> Options)
    : DecisionRequest(RequestId, PlayerIndex, "AbilityMana")
{
    /// <summary>E8b (118.12, 608.2g): set = a payment made as this stack item resolves, not an activation (AbilityIndex is -1); can't be cancelled.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SourceStackId { get; init; }
}

/// <summary>0.3.34 (ruling 84d2701, CR 601.2g, 605.3a): one way to use one of the payer's {T}-only (0.3.40: or sacrifice-self, D75) mana sources while paying:
/// the priority action it would be (ActivateManaAbility or ActivateAbility, AbilityIndex), the colour chosen for it (null when
/// it asks none) and the mana it makes.</summary>
public sealed record ManaSourceOption(int ObjectId, PriorityActionType Type, int AbilityIndex, ManaColor? Choice, ManaPool Produced)
{
    /// <summary>0.3.40 (PlayerApi 1.4.0, D75): using this option sacrifices the source ("Sacrifice Treasure: add {W}"). Never
    /// serialized (answers name options by index).</summary>
    [JsonIgnore] public bool Sacrifices { get; init; }
}

/// <summary>0.3.34 (ruling 84d2701, CR 601.2g, 605.3a): after targets are chosen and the total is locked (601.2f), the pool
/// can't pay it, so the payer chooses which mana sources to activate before paying (601.2h). Asked only then. Options: every
/// way of using each {T}-only or (0.3.40) sacrifice-self mana source the payer could activate at priority (PLAYER_API.md §4's sources, same order);
/// Suggested: the ManaPlan rule's plan for Cost, as option indices. HandCardId names a cast; SourceObjectId/AbilityIndex an
/// activation. The answer names at most one option per object, and Pool plus what they make must pay Cost.</summary>
public sealed record ManaSourcesRequest(int RequestId, int PlayerIndex, ManaCost Cost, ManaPool Pool, ImmutableArray<ManaSourceOption> Options,
    ImmutableArray<int> Suggested, int? HandCardId, int? SourceObjectId, int? AbilityIndex)
    : DecisionRequest(RequestId, PlayerIndex, "ManaSources")
{
    /// <summary>E8b (118.12, 608.2g): set = a payment made as this stack item resolves (HandCardId and AbilityIndex are null); can't be cancelled.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SourceStackId { get; init; }
    /// <summary>1.19.0 (D97; 702.51a, 702.126a): for a spell with convoke or improvise, the ways to tap a permanent instead of paying mana; null when there are none.
    /// The answer names them by index in Convoke, at most one for each permanent, and none that is also used for mana.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<ConvokeOption>? Convoke { get; init; }
    /// <summary>1.19.0 (D97): beside Suggested, indices into Convoke: the two together always pay.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? SuggestedConvoke { get; init; }
}

/// <summary>1.19.0 (D97; 702.51a): one untapped permanent and what tapping it pays for: one mana of the colour, or {1} (null).</summary>
public sealed record ConvokeOption(int ObjectId, ManaColor? Pays);

/// <summary>0.3.2: choose the color of mana an ability adds ("add one mana of any color", "add {R} or {W}"), asked as the ability
/// resolves (605.3b), after its costs. Options are every color it can add; Amount is how many of that color.</summary>
/// 0.3.38 (v0.27, D72): Combinations set = the choice is among these lists of mana ("{R}{R}, {R}{W}, or {W}{W}"); OptionIndex
/// then picks one list and Options is empty.
public sealed record ManaChoiceRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, int Amount, ImmutableArray<ManaColor> Options,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<ImmutableArray<ManaColor>>? Combinations = null)
    : DecisionRequest(RequestId, PlayerIndex, "ManaChoice");

/// <summary>0.3.42 (PlayerApi 1.6.0, D76; 609.7a): choose a source as an ability resolves (Opal-Eye: "the next time a source of
/// your choice would deal damage this turn"). Options: the object ids of the battlefield's permanents, the stack's spells and the
/// command zone's objects, in id order (objects only "referred to by" another object are left out: a declared approximation).
/// Recomputed from the live state when answered (I18). Logged (I8).</summary>
public sealed record ChooseSourceRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, ImmutableArray<int> Options, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseSource");

/// <summary>I (0.3.16, CR 701.23a/b/d): the searcher looks at every card of the library (Cards, library order) and finds
/// Min..Max of the Eligible ones (the filter's matches). Sent to the searcher only; the log holds the truth (I8).</summary>
public sealed record SearchLibraryRequest(int RequestId, int PlayerIndex, int SourceStackId, int LibraryOwner,
    ImmutableArray<int> Cards, ImmutableArray<int> Eligible, int Min, int Max, string Purpose)
    : DecisionRequest(RequestId, PlayerIndex, "SearchLibrary")
{
    /// <summary>0.3.39 (PlayerApi 1.3.0, D74): what may be found and what happens to it ("Find up to one basic Plains card. …").
    /// Purpose stays the log's text (its 0.3.38 bytes). Never serialized: null on a request read back from a log.</summary>
    [JsonIgnore] public string? Sentence { get; init; }
    /// <summary>0.3.39: the definition id of each card of Cards, same order, for the searcher only while this request is pending
    /// (701.23a: the searcher looks at the library). Never serialized: empty on a request read back from a log.</summary>
    [JsonIgnore] public ImmutableArray<string> CardDefinitions { get; init; } = ImmutableArray<string>.Empty;
}
/// <summary>I (CR 401.4, 701.24b): the owner orders found cards that go on top together; Cards[0] of the answer ends on top.</summary>
public sealed record ArrangeLibraryTopRequest(int RequestId, int PlayerIndex, int SourceStackId, ImmutableArray<int> Cards)
    : DecisionRequest(RequestId, PlayerIndex, "ArrangeLibraryTop")
{
    /// <summary>0.3.39: the definition id of each card of Cards, same order (the owner's own found cards). Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<string> CardDefinitions { get; init; } = ImmutableArray<string>.Empty;
}
/// <summary>I (Cultivate's split): which found card fills which destination slot. Asked only when every slot gets a card
/// and the slots differ (INT-10: with fewer found, the slots fill in written order).</summary>
public sealed record AssignFoundCardsRequest(int RequestId, int PlayerIndex, int SourceStackId, ImmutableArray<int> Cards, ImmutableArray<string> Slots)
    : DecisionRequest(RequestId, PlayerIndex, "AssignFoundCards")
{
    /// <summary>0.3.39: the definition id of each card of Cards, same order (the searcher's own found cards). Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<string> CardDefinitions { get; init; } = ImmutableArray<string>.Empty;
}
/// <summary>CZ (0.3.23, CR 704.6d; 903.9b in part B): the owner of commander ObjectId may put it into the command zone. Rule
/// names the rule offering it ("704.6d").</summary>
public sealed record CommanderZoneChoiceRequest(int RequestId, int PlayerIndex, int ObjectId, string Rule, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "CommanderZoneChoice");
/// <summary>0.3.38 (D71, walkthrough §2.1; 614.12a, 614.1c, 707.5): a choice made as a permanent enters, asked of the player it
/// enters under. EntryObjectId: the moving object (its id before the move); DefinitionId: the definition it enters with. Kind:
/// reveal (a hand card id, or "none") | copy (a battlefield permanent id, or "none" when AllowNone) | creatureType | color | enchant (0.3.64, D98; 303.4f:
/// a battlefield permanent id, what the Aura enchants; never "none") | word (0.3.65, D99; 607.2m: one of the words the card offers, "Khans") | riot (0.3.72, D106; 702.136a:
/// "+1/+1 counter" or "haste"). Options:
/// every legal choice (ids as invariant strings), recomputed fresh at every re-run of the pass (I18).</summary>
public sealed record EntryChoiceRequest(int RequestId, int PlayerIndex, int EntryObjectId, string DefinitionId, string EntryKind,
    ImmutableArray<string> Options, bool AllowNone, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "EntryChoice");

/// <summary>E8b (701.20e): the player looks at the top <paramref name="Count"/> cards of their own library (Cards, top first; fewer when the library
/// holds fewer, 609.3). Asked even when nothing is Eligible: it is how the player sees the cards. Only this seat is asked and learns them (I24, P2);
/// Description names no card. Answer with a LibraryLookResponse.</summary>
public sealed record LibraryLookRequest(int RequestId, int PlayerIndex, int SourceObjectId, int Count, ImmutableArray<int> Cards, ImmutableArray<int> Eligible,
    int MaxTake, bool MayGraveyard, string Description) : DecisionRequest(RequestId, PlayerIndex, "LibraryLook")
{
    /// <summary>The definition id of each card of Cards, same order. Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<string> CardDefinitions { get; init; } = ImmutableArray<string>.Empty;
    /// <summary>1.18.0 (D96; 701.20a): the cards are revealed to every player (PlayerView.Revealed). Groups: the cards each "a [filter] card" may take, at most one
    /// each, a card for one of them only; Least: how many must be taken; Destinations: where they may go together ("hand", "battlefield"), the response's
    /// Destination names one (null: the first). Null, 0 and null for an ordinary look.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<ImmutableArray<int>>? Groups { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Least { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<string>? Destinations { get; init; }
    /// <summary>1.31.0 (D110; 702.75a): the card taken (exactly one: Least is 1) is exiled face down, and nobody else sees it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FaceDown { get; init; }
}
/// <summary>E8b (608.2d; 105.4, 205.3m): a colour or a creature type chosen as an effect of stack item SourceStackId is reached. WordKind:
/// color | creatureType; Options: every legal answer. The ability's controller answers with a ChooseWordResponse; it can't be declined.</summary>
public sealed record ChooseWordRequest(int RequestId, int PlayerIndex, int SourceStackId, string WordKind, ImmutableArray<string> Options, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseWord")
{
    /// <summary>1.37.0 (D121): the card whose effect asks. Null on a request from an older log.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DefinitionId { get; init; }
}

/// <summary>0.3.29 (603.5, 608.2c, 608.2d; walkthrough 2026-12-03 §A, ruling 55a36c4): "you may" — the controller of the resolving
/// ability (or of the spell) chooses whether to perform effect EffectIndex of stack item SourceStackId. Asked as the effect is
/// reached during resolution; one type for every optional effect. Description: the effect's sentence.</summary>
/// 0.3.42 (v0.28, §9; 702.116a): ForPlayer = myriad's opponent: "create a token attacking this player?" (one request per opponent other
/// than the defending player, in turn order from the controller); omitted otherwise.
public sealed record OptionalEffectRequest(int RequestId, int PlayerIndex, int SourceStackId, int EffectIndex, string Description,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? ForPlayer = null)
    : DecisionRequest(RequestId, PlayerIndex, "OptionalEffect")
{
    /// <summary>PlayerApi 1.16.0 (702.21a, 118.12a): set = "pay this?" (ward; "unless that player pays"). PlayerIndex is the player who may pay, not
    /// the ability's controller; "yes" pays, "no" lets the effect happen (Description says what). Omitted otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ManaCost? Cost { get; init; }
}

/// <summary>How much of each color pays the generic part of a mana cost (colored parts are fixed by the cost).</summary>
/// 0.3.38 (D72): HybridAs = the half paid for each hybrid symbol (one option per payable way); ByRule = pay by the engine's default
/// rule (ManaPool.Pay), the one option offered when the pool holds tagged mana. Both serialised only when set.
public sealed record ManaAllocation(int White, int Blue, int Black, int Red, int Green, int Colorless,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<string> HybridAs = default,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool ByRule = false)
{
    public Dictionary<ManaColor, int>? ToGenericFromOrRule() => ByRule ? null : ToGenericFrom();
    public Dictionary<ManaColor, int> ToGenericFrom() => new()
    {
        [ManaColor.White] = White, [ManaColor.Blue] = Blue, [ManaColor.Black] = Black,
        [ManaColor.Red] = Red, [ManaColor.Green] = Green, [ManaColor.Colorless] = Colorless,
    };
}

public sealed record ManaPaymentRequest(int RequestId, int PlayerIndex, ManaCost Cost, ManaPool Available, int HandCardId, string DefinitionId)
    : DecisionRequest(RequestId, PlayerIndex, "Mana");

public sealed record TriggerOrderRequest(int RequestId, int PlayerIndex, ImmutableArray<int> TriggerIds, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "TriggerOrder")
{
    /// <summary>1.24.0: what each trigger is, in TriggerIds' order. Null on logs written before it, and in a preview.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<OrderItem>? Items { get; init; }
}

public sealed record DiscardRequest(int RequestId, int PlayerIndex, int CountToDiscard, ImmutableArray<int> HandCardIds)
    : DecisionRequest(RequestId, PlayerIndex, "Discard")
{
    /// <summary>0.3.48 (PlayerApi 1.7.0, D83): why the player discards. Null: the cleanup step's discard to maximum hand size (514.1;
    /// old logs keep their bytes). Otherwise the resolving effect, e.g. "Mask of Memory: discard 1 card (701.9)".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; init; }
}

/// <summary>Declare attackers (508.1). One request to the active player.</summary>
public sealed record AttackerOption(int CreatureId, string Label, ImmutableArray<int> CanAttackPlayerIndices)
{
    // 1.34.0 (D117; 508.1c): CanAttackPlayerIndices and Planeswalkers are this creature's own: a creature that can't attack a player this combat has fewer than another, and isn't offered with none.
    /// <summary>0.3.42 (PlayerApi 1.6.0, D77; 508.1d, 508.1h): what this creature adds to the attack's cost when it attacks each
    /// player, parallel to CanAttackPlayerIndices (a zero cost where that player has no attackCost); null when no player has one.
    /// Never serialized.</summary>
    [JsonIgnore] public ImmutableArray<ManaCost>? AttackCosts { get; init; }

    /// <summary>1.26.0 (D105; 508.1d, 701.15b): the players this creature must be declared as attacking one of, because it is goaded or attacks each combat if able (1.34.0, D117): any of them obeys as many of its requirements as
    /// it can. Those it attacks for free come first, and the first always is one. Null: it may stay home. A declaration that leaves it out, or sends it elsewhere, is rejected.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? MustAttack { get; init; }

    /// <summary>1.28.0 (D107; 508.1b): the planeswalkers this creature may be declared as attacking instead of a player (AttackAssignment.PlaneswalkerId); null when no opponent has one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<AttackablePlaneswalker>? Planeswalkers { get; init; }

    /// <summary>1.28.0 (D107; 701.15b): with MustAttack, the planeswalkers it may be declared as attacking instead of one of those players: they obey as many of its requirements. Null:
    /// none. With them, the first player of MustAttack is no longer always one it attacks for free: DeclareAttackersRequest.Suggested is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? MustAttackPlaneswalkers { get; init; }
}

/// <summary>0.3.42 (PlayerApi 1.6.0, D77; 508.1d-j): attacking with the declared creatures costs <paramref name="Cost"/> (the total
/// of every attackCost, locked in, 508.1h). Answer with an AttackCostResponse that names the mana sources to use (indices into
/// <paramref name="Options"/>, 508.1i; <paramref name="Suggested"/> is the engine's plan) and, for a hybrid or Phyrexian symbol, the
/// halves (HybridAs; "P" pays 2 life, 119.4), or with a CancelResponse to declare again (Cancelable is always true). The pool and
/// options exclude the creatures the declaration taps (508.1f; vigilance taps none). Nothing is committed until it is paid.</summary>
public sealed record AttackCostRequest(int RequestId, int PlayerIndex, ImmutableArray<AttackAssignment> Assignments, ManaCost Cost,
    ManaPool Pool, int Life, ImmutableArray<ManaSourceOption> Options, ImmutableArray<int> Suggested)
    : DecisionRequest(RequestId, PlayerIndex, "AttackCost");

public sealed record DeclareAttackersRequest(int RequestId, int PlayerIndex, ImmutableArray<AttackerOption> LegalAttackers)
    : DecisionRequest(RequestId, PlayerIndex, "DeclareAttackers")
{
    /// <summary>1.26.0 (D105; 508.1d): the fewest attacks that are legal and free when some creature must attack (AttackerOption.MustAttack); null when no creature must.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<AttackAssignment>? Suggested { get; init; }
    /// <summary>1.29.0 (D108; 508.1c-d): creatures that must attack and must share the few attacks that are free (every one at a planeswalker with MaxAttackers): at least this many of them must attack, and no
    /// AttackerOption.MustAttack is set. Suggested is one legal declaration. 1.34.0 (D117): creatures that aren't in it may still have a MustAttack of their own. Null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AttackersNeeded? MustAttackTogether { get; init; }
}
/// <summary>1.29.0 (D108): at least <paramref name="Count"/> of <paramref name="Creatures"/> must be declared as attackers.</summary>
public sealed record AttackersNeeded(int Count, ImmutableArray<int> Creatures);

/// <summary>Declare blockers (509.1). One request per defending player with attackers.</summary>
public sealed record AttackerInfo(int AttackerId, string Label, int AttackingPlayerIndex)
{
    /// <summary>1.28.0 (D107): the planeswalker of yours it is attacking, or null: you (or nothing any more: that planeswalker has left combat, 506.4c).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PlaneswalkerId { get; init; }
}

public sealed record BlockerOption(int CreatureId, string Label, ImmutableArray<int> CanBlockAttackerIds);

public sealed record DeclareBlockersRequest(int RequestId, int PlayerIndex, ImmutableArray<AttackerInfo> Attackers, ImmutableArray<BlockerOption> LegalBlockers)
    : DecisionRequest(RequestId, PlayerIndex, "DeclareBlockers")
{
    /// <summary>0.3.42 (PlayerApi 1.6.0, D78; 509.1c): the block requirements on this defender's creatures ("target creature blocks
    /// it this turn if able"), as (blocker, attacker) pairs; null when none. The declaration must obey <see cref="MustObey"/> of them
    /// (the most that can be obeyed without breaking a restriction such as menace, 509.1b); <see cref="Suggested"/> is one legal
    /// declaration that does. A declaration obeying fewer is rejected.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<BlockAssignment>? Requirements { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int MustObey { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<BlockAssignment>? Suggested { get; init; }
}

/// <summary>E9b (701.34a): proliferate: choose any number (none is legal) of the Permanents and Players listed, which are all that have a counter; each
/// gets one more of each kind it has. Not targets. Answer with a ProliferateResponse.</summary>
public sealed record ProliferateRequest(int RequestId, int PlayerIndex, int SourceObjectId, ImmutableArray<int> Permanents, ImmutableArray<int> Players, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "Proliferate");

/// <summary>Order multiple blockers of one attacker (pre-Foundations 509.2; not in the current CR, see HANDOFF). Asked of the attacking player.</summary>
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
[JsonDerivedType(typeof(AbilityTargetsResponse), "abilityTargets")]
[JsonDerivedType(typeof(AbilityCostChoiceResponse), "abilityCostChoice")]
[JsonDerivedType(typeof(AlternativeCostResponse), "alternativeCost")]
[JsonDerivedType(typeof(ChooseModesResponse), "chooseModes")]
[JsonDerivedType(typeof(GiftResponse), "gift")]
[JsonDerivedType(typeof(ChooseXResponse), "chooseX")]
[JsonDerivedType(typeof(AbilityManaPaymentResponse), "abilityMana")]
[JsonDerivedType(typeof(ManaChoiceResponse), "manaChoice")]
[JsonDerivedType(typeof(ChooseManaMixResponse), "chooseManaMix")]
[JsonDerivedType(typeof(SearchLibraryResponse), "searchLibrary")]
[JsonDerivedType(typeof(ArrangeLibraryTopResponse), "arrangeLibraryTop")]
[JsonDerivedType(typeof(AssignFoundCardsResponse), "assignFoundCards")]
[JsonDerivedType(typeof(CommanderZoneChoiceResponse), "commanderZoneChoice")]
[JsonDerivedType(typeof(EntryChoiceResponse), "entryChoice")]
[JsonDerivedType(typeof(ChooseSourceResponse), "chooseSource")]
[JsonDerivedType(typeof(OptionalEffectResponse), "optionalEffect")]
[JsonDerivedType(typeof(ManaSourcesResponse), "manaSources")]
[JsonDerivedType(typeof(CancelResponse), "cancel")]
[JsonDerivedType(typeof(AttackCostResponse), "attackCost")]
[JsonDerivedType(typeof(ChooseObjectsResponse), "chooseObjects")]
[JsonDerivedType(typeof(ChooseWordResponse), "chooseWord")]
[JsonDerivedType(typeof(ProliferateResponse), "proliferate")]
[JsonDerivedType(typeof(LibraryLookResponse), "libraryLook")]
[JsonDerivedType(typeof(FreeCastResponse), "freeCast")]
[JsonDerivedType(typeof(ScryResponse), "scry")]
[JsonDerivedType(typeof(LoopAnswerResponse), "loopAnswer")]
public abstract record DecisionResponse(int RequestId, int PlayerIndex);

public sealed record MulliganResponse(int RequestId, int PlayerIndex, bool Keep) : DecisionResponse(RequestId, PlayerIndex);
public sealed record BottomCardsResponse(int RequestId, int PlayerIndex, ImmutableArray<int> CardObjectIdsToBottom) : DecisionResponse(RequestId, PlayerIndex);
public sealed record PriorityActionResponse(int RequestId, int PlayerIndex, PriorityActionType Action, int CardObjectId = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AbilityIndex = 0) : DecisionResponse(RequestId, PlayerIndex)
{
    /// <summary>1.39.0 (D126; 733.2a): for ProposeLoop: LoopOption.Loop of what to repeat, and how many times (1 to GameEngine.MaxLoopTimes).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Loop { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Times { get; init; }
}
public sealed record AbilityTargetsResponse(int RequestId, int PlayerIndex, ImmutableArray<Target> Targets) : DecisionResponse(RequestId, PlayerIndex);
public sealed record AbilityCostChoiceResponse(int RequestId, int PlayerIndex, int OptionIndex) : DecisionResponse(RequestId, PlayerIndex);
public sealed record AbilityManaPaymentResponse(int RequestId, int PlayerIndex, int OptionIndex) : DecisionResponse(RequestId, PlayerIndex);
public sealed record ManaSourcesResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Chosen) : DecisionResponse(RequestId, PlayerIndex) // 0.3.34
{
    /// <summary>1.19.0 (D97): indices into the request's Convoke: the permanents tapped to help pay. Left out: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? Convoke { get; init; }
}
/// <summary>0.3.40 (PlayerApi 1.4.0, D75): back out of the cast or activation the pending request belongs to. Accepted only when the
/// request has Cancelable = true; nothing is committed, and the same player gets priority again (734.2). Logged (I8).</summary>
public sealed record CancelResponse(int RequestId, int PlayerIndex) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.42 (PlayerApi 1.6.0, D77): pay an AttackCostRequest. Sources: indices into its Options (each object once); GenericFrom
/// and HybridAs as on ManaPaymentResponse (HybridAs left out: mana where the pool pays that half, else life).</summary>
public sealed record AttackCostResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Sources,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<ManaColor, int>? GenericFrom = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? HybridAs = null) : DecisionResponse(RequestId, PlayerIndex);
public sealed record ManaChoiceResponse(int RequestId, int PlayerIndex, int OptionIndex) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.48 (PlayerApi 1.7.0, D83): exactly the request's Count distinct ids from its Options.</summary>
public sealed record ChooseObjectsResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Chosen) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>E8b: Take: at most MaxTake of the LibraryLookRequest's Eligible cards (revealed, then put into the hand); ToGraveyard: looked-at cards
/// not taken, only when MayGraveyard. Both may be empty.</summary>
public sealed record LibraryLookResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Take, ImmutableArray<int> ToGraveyard) : DecisionResponse(RequestId, PlayerIndex)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Destination { get; init; } // 1.18.0 (D96)
}
/// <summary>1.22.0: the FreeCastRequest option to cast, or null for none.</summary>
public sealed record FreeCastResponse(int RequestId, int PlayerIndex, int? OptionIndex) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>E9b: any subset of the ProliferateRequest's Permanents and Players, each at most once.</summary>
public sealed record ProliferateResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Permanents, ImmutableArray<int> Players) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>E8b: one of the ChooseWordRequest's Options.</summary>
public sealed record ChooseWordResponse(int RequestId, int PlayerIndex, string Choice) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.50 (PlayerApi 1.9.0; 701.22a): every card of the ScryRequest exactly once, in Top (top first) or Bottom (the last one ends
/// at the very bottom).</summary>
public sealed record ScryResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Top, ImmutableArray<int> Bottom) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.42 (D76): Chosen is one of the request's Options (an object id).</summary>
public sealed record ChooseSourceResponse(int RequestId, int PlayerIndex, int Chosen) : DecisionResponse(RequestId, PlayerIndex);
public sealed record SearchLibraryResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Found) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>Order: the found cards, top first.</summary>
public sealed record ArrangeLibraryTopResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Order) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>CardForSlot[i]: the found card that goes to Slots[i].</summary>
public sealed record AssignFoundCardsResponse(int RequestId, int PlayerIndex, ImmutableArray<int> CardForSlot) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>CZ: true = put the commander into the command zone.</summary>
public sealed record CommanderZoneChoiceResponse(int RequestId, int PlayerIndex, bool ToCommandZone) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.38 (D71): Choice is one of the request's Options, or "none" where AllowNone.</summary>
public sealed record EntryChoiceResponse(int RequestId, int PlayerIndex, string Choice) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.29: true = perform the optional effect ("you may"); false = skip it and every `ifYouDid` effect that follows it.</summary>
public sealed record OptionalEffectResponse(int RequestId, int PlayerIndex, bool Use) : DecisionResponse(RequestId, PlayerIndex);
public sealed record TargetSelectionResponse(int RequestId, int PlayerIndex, ImmutableArray<Target> Targets) : DecisionResponse(RequestId, PlayerIndex);
public sealed record ChooseCopyTargetsResponse(int RequestId, int PlayerIndex, ImmutableArray<Target> Targets) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>0.3.38 (D72): HybridAs names the half paid for each hybrid symbol of the cost, in order ("R", "W", "2"); FromPiles the tagged
/// piles to spend (indexes into Available.Tagged). Either may be left out: the engine's default rule (ManaPool.Pay) pays then.</summary>
public sealed record ManaPaymentResponse(int RequestId, int PlayerIndex, Dictionary<ManaColor, int>? GenericFrom,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? HybridAs = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<PileUse>? FromPiles = null) : DecisionResponse(RequestId, PlayerIndex);
public sealed record TriggerOrderResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedTriggerIds) : DecisionResponse(RequestId, PlayerIndex);

/// <summary>616.1: order the simultaneous replacements applying to one event.
/// Emitted only when ≥2 candidates apply (0/1 keep the synchronous fast path).
/// CandidateReplacementIds are presented in deterministic timestamp-then-id
/// order (today's application order); answering with the presented order
/// reproduces pre-616.1 behavior exactly. TargetEventSeq is 0 while proposed
/// (unsequenced): the committed event's Seq is reserved fresh at resume time
/// and cited by the applied/retired facts, never pre-reserved at propose.</summary>
public sealed record ReplacementOrderRequest(int RequestId, int PlayerIndex, int TargetEventSeq, ImmutableArray<int> CandidateReplacementIds, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ReplacementOrder")
{
    /// <summary>1.24.0: what each replacement effect is, in CandidateReplacementIds' order. Null on logs written before it, and in a preview.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<OrderItem>? Items { get; init; }
}

public sealed record ReplacementOrderResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedReplacementIds) : DecisionResponse(RequestId, PlayerIndex);
public sealed record DiscardResponse(int RequestId, int PlayerIndex, ImmutableArray<int> CardObjectIdsToDiscard) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>DefenderPlayerIndex: the player attacked, or the controller of the planeswalker attacked.</summary>
public sealed record AttackAssignment(int AttackerId, int DefenderPlayerIndex)
{
    /// <summary>1.28.0 (D107; 508.1b): the planeswalker attacked (AttackerOption.Planeswalkers), or null: the player.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PlaneswalkerId { get; init; }
}
public sealed record DeclareAttackersResponse(int RequestId, int PlayerIndex, ImmutableArray<AttackAssignment> Assignments) : DecisionResponse(RequestId, PlayerIndex);
public sealed record BlockAssignment(int BlockerId, int AttackerId);
public sealed record DeclareBlockersResponse(int RequestId, int PlayerIndex, ImmutableArray<BlockAssignment> Assignments) : DecisionResponse(RequestId, PlayerIndex);
public sealed record OrderBlockersResponse(int RequestId, int PlayerIndex, ImmutableArray<int> OrderedBlockerIds) : DecisionResponse(RequestId, PlayerIndex);

/// <summary>Rejection for illegal actions: human-readable reason, never a crash (spec).</summary>
public sealed record Rejection(string Reason)
{
    public override string ToString() => Reason;
}

/// <summary>E9a (PlayerApi 1.13.0, D91; 118.9, 601.2b): one way to pay. Kind: "printed" | "free" | (1.23.0, D101) "manaValue" (generic mana equal to the
/// spell's mana value) | "overload" (each instead of target: no targets) | "flashback" (from the graveyard; then exiled). Cost: the mana part before increases
/// and reductions. PermittedBy: the permanent (or the card itself) that lets the player pay {0}. Affordable false is refused (I15).</summary>
public sealed record AlternativeCostOption(string Kind, ManaCost Cost, bool Affordable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PermittedBy = null)
{
    /// <summary>1.23.0 (D101): why this way can't be chosen now (Affordable is false): no legal target, nothing to tap, or too little mana.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? WhyNot { get; init; }
    /// <summary>1.23.0 (702.34a): the flashback cost is tapping one untapped permanent this selector (JSON) matches; asked after the targets when there are several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Tap { get; init; }
}
/// <summary>E9a: which cost to pay, asked as an equip ability (SourceObjectId, AbilityIndex) or a spell (SpellObjectId) is announced. Cancelable.</summary>
public sealed record AlternativeCostRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, ImmutableArray<AlternativeCostOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "AlternativeCost")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SpellObjectId { get; init; }
}
public sealed record AlternativeCostResponse(int RequestId, int PlayerIndex, int OptionIndex) : DecisionResponse(RequestId, PlayerIndex);

/// <summary>1.17.0 (D95; 700.2): one mode: its number, what it does, and whether it can be chosen now (700.2a), else why not.</summary>
public sealed record ModeOption(int Index, string Sentence, bool Legal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhyNot = null);
/// <summary>1.17.0 (D95; 601.2b, 602.2b, 700.2): choose Least to Most different modes of a spell (SpellObjectId) or of an activated ability (SourceObjectId,
/// AbilityIndex), asked first of all, also when only one can be chosen. Cancelable.</summary>
public sealed record ChooseModesRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, int Least, int Most, ImmutableArray<ModeOption> Options)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseModes")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SpellObjectId { get; init; }
}
public sealed record ChooseModesResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Modes) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>1.17.0 (D95; 702.174a): promise one of Opponents the gift ("card": they draw a card before the spell's other effects), or nobody. Cancelable.</summary>
public sealed record GiftRequest(int RequestId, int PlayerIndex, int SpellObjectId, string Gift, ImmutableArray<int> Opponents) : DecisionRequest(RequestId, PlayerIndex, "Gift");
public sealed record GiftResponse(int RequestId, int PlayerIndex, int? Opponent) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>1.18.0 (D96; 107.3a, 601.2b, 602.2b): the number for {X} in a spell's mana cost (SpellObjectId set, AbilityIndex -1) or an ability's cost, from Least
/// to Most; Cost is as printed. Most: what the pool and the mana sources the engine plans can pay (PLAYER_API.md); asked even when it is 0. Cancelable.</summary>
public sealed record ChooseXRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, int Least, int Most, ManaCost Cost, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseX")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SpellObjectId { get; init; }
    /// <summary>1.25.0 (D103; 107.3f): the ability on the stack that asks "you may pay {X}" as it resolves (AbilityIndex -1, SpellObjectId null). Not cancelable: X can be 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SourceStackId { get; init; }
}
public sealed record ChooseXResponse(int RequestId, int PlayerIndex, int X) : DecisionResponse(RequestId, PlayerIndex);
/// <summary>1.24.0 (D102; 106.1, 605.3b): "add N mana in any combination of colors": how many of each of Colors, Amount in all. Asked as the ability resolves; not
/// cancelable; not asked for no mana. The answer names each colour at most once.</summary>
public sealed record ChooseManaMixRequest(int RequestId, int PlayerIndex, int SourceObjectId, int AbilityIndex, int Amount, ImmutableArray<ManaColor> Colors, string Description)
    : DecisionRequest(RequestId, PlayerIndex, "ChooseManaMix");
public sealed record ManaAmount(ManaColor Color, int Count);
public sealed record ChooseManaMixResponse(int RequestId, int PlayerIndex, ImmutableArray<ManaAmount> Mana) : DecisionResponse(RequestId, PlayerIndex);
