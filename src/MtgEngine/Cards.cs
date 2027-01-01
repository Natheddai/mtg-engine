using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
// Card definitions: data-driven test set (JSON in src/cards.json).
// Keywords are read by the engine through EffectHooks query helpers so Phase 3
// can replace the mechanism behind the continuous-effect interface.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

public enum CardEffect
{
    None = 0,
    /// <summary>Draw N cards (e.g. Divination).</summary>
    DrawCards = 1,
    /// <summary>Destroy target creature (e.g. Murder).</summary>
    DestroyTargetCreature = 2,
    /// <summary>Counter target spell (e.g. Cancel).</summary>
    CounterTargetSpell = 3,
    /// <summary>Gain N life.</summary>
    GainLife = 4,
    /// <summary>Deal N damage (spell: target creature or fixed player set; trigger: fixed player set).</summary>
    DamageAny = 5,
    /// <summary>Fixed player set loses N life (not damage).</summary>
    LoseLife = 6,
    /// <summary>Create N tokens (spec in TokenId, controller in EffectTargetPlayer).</summary>
    CreateToken = 7,
    /// <summary>Put N +1/+1 counters on target creature (one-shot, not the layer-7d effect).</summary>
    AddCounters = 8,
    /// <summary>Move target creature to MoveDestination (one-shot zone change).</summary>
    MoveZoneTo = 9,
    /// <summary>Enter as a copy of target creature (e.g. Clone). Creature spell
    /// with targets=targetCreature; resolution snapshots the target into a
    /// CopyEntry (exceptions in CopyExceptKeywords/Types, counters in
    /// CopyPlusCounters) instead of entering as printed.</summary>
    CopyPermanent = 11,
    /// <summary>Copy target spell onto the stack (not cast). Same targets
    /// (CopyNewTargets="same"), or a resolution-time choice by the copy
    /// controller (CopyNewTargets="choose", CR 707.10b).</summary>
    CopySpell = 12,
    /// <summary>Destroy every creature on the battlefield (e.g. Wrath of God).</summary>
    DestroyAll = 10,
    // 0.3.2 (slice B2): activated-ability effects.
    /// <summary>Add mana (a fixed color, or a choice among colors) to the controller's pool.</summary>
    AddMana = 13,
    /// <summary>Resolution-created +N/+M (layer 7c) on a locked set (611.2c).</summary>
    Pump = 14,
    /// <summary>Resolution-created keyword grant (layer 6) on a locked set.</summary>
    GrantKeyword = 15,
    /// <summary>Resolution-created control change (layer 2) to the ability's controller.</summary>
    GainControl = 16,
    /// <summary>AE: equip (702.6a): attach the ability's source Equipment to the target creature you control (701.3).</summary>
    Attach = 17,
    /// <summary>I (0.3.16): search a library (CR 701.23), carrying a SearchSpec.</summary>
    Search,
    /// <summary>0.3.27 (v0.20, ruling 708cf4d item 3): a triggered ability's "sacrifice it" / "sacrifice ~" (701.21a): its source,
    /// if that permanent is still on the battlefield under the ability's controller, moves to its owner's graveyard.</summary>
    Sacrifice,
    /// <summary>0.3.30 (v0.23, ruling 348cdd9, CR 706): "roll N dS" — the controller rolls `Value` dice of `Sides` sides in one
    /// instruction; the results come from the game's seeded random stream and are logged as one fact (I8).</summary>
    RollDice,
    /// <summary>0.3.35 (ruling deb93ed-card-pool; 301.5b, 701.3a): a triggered ability attaches its own source (an Equipment) to
    /// its chosen target ("When this Equipment enters, attach it to target creature you control").</summary>
    AttachSourceTo,
    /// <summary>0.3.36 (v0.25, 701.26a): an activated ability's "tap target creature" (Wrench's granted ability).</summary>
    TapTarget,
    /// <summary>0.3.38 (v0.27, §4, D73; 701.27): a triggered "transform ~": its own source turns over, if it is still that
    /// permanent, it is a transforming double-faced card, and it has not transformed since the ability was put on the stack
    /// (701.27g).</summary>
    Transform,
    /// <summary>0.3.42 (v0.28, D76; 615.7): an activated "prevent the next N damage that would be dealt to ~ this turn": a shield
    /// on the ability's source, counted down, made at resolution (Opal-Eye's {1}{W}).</summary>
    PreventDamageShield,
    /// <summary>0.3.42 (v0.28, D76; 609.7a, 614.9): "the next time a source of your choice would deal damage this turn, that damage
    /// is dealt to ~ instead": the controller chooses a source as it resolves (ChooseSourceRequest); a redirect entry follows.</summary>
    RedirectNextDamage,
    /// <summary>0.3.42 (v0.28, D78; 509.1c): a triggered "[you may have] target creature block it this turn if able" (Grappling Hook):
    /// a block requirement for the chosen creature and the trigger object (the attacking creature), made at resolution.</summary>
    MustBlock,
    /// <summary>0.3.42 (v0.28, §4; 101.2): a spell's "your opponents can't cast spells this turn" (Silence): one CastProhibitedEvent
    /// per opponent alive at resolution.</summary>
    CantCast,
    /// <summary>E8a row 8 (305.2): "you may play an additional land this turn" (Explore): one AdditionalLandEvent. List effect only.</summary>
    AdditionalLand,
    /// <summary>E10 (701.10e): "double the number of +1/+1 counters on it": that many more are put on it. List effect only.</summary>
    DoubleCounters,
    /// <summary>E10 (701.9a): "discard your hand", as one event; how many cards is the run's "this way". List effect only.</summary>
    DiscardHand,
    /// <summary>Counter the spell or ability with stack id AbilityEffect.StackItem (702.21a, 701.6a): ward's effect.</summary>
    CounterStackItem,
    /// <summary>0.3.42 (v0.28, §5; 500.8): a triggered "after this phase, there is an additional combat phase" (Genji Glove): one
    /// ExtraPhaseAddedEvent at resolution. Its optional first part, "untap it" (the trigger object), rides in the trigger's Pump.</summary>
    ExtraCombat,
    /// <summary>0.3.42 (v0.28, §5; 701.26b): a triggered "untap it" (the trigger object) on its own.</summary>
    UntapTriggerObject,
    /// <summary>0.3.42 (v0.28, §9; 702.116a): myriad's "for each opponent other than defending player, you may create a token that's a
    /// copy of that creature, tapped and attacking that player; exile the tokens at end of combat" (Blade of Selves).</summary>
    AttackingCopies,
    /// <summary>0.3.42 (§9; 702.116a): the delayed "exile the tokens at end of combat": every permanent whose ExileMark equals the
    /// trigger's EffectValue.</summary>
    ExileMarkedTokens,
    /// <summary>0.3.42 (v0.28, §10; 603.12, 701.3): Thorin, Mountain-king: "attach any number of target Equipment you control to target
    /// creature you control" (Pump.GroupTargetSpec the Equipment's selector, TargetSpec the creature's; the chosen targets are the
    /// Equipment, then the creature last), then, if one or more became attached this way, the reflexive trigger Pump.Reflexive (its
    /// target chosen as it is put on the stack, Pump.ReflexiveTargetSpec) with that creature as its trigger object.</summary>
    AttachManyThenReflexive,
    /// <summary>0.3.42 (v0.28, §6; 601.3): "you may cast target [card] from your graveyard this turn" (Norika): the trigger's chosen
    /// target is a card in its controller's graveyard; resolution grants a PlayPermission (from the graveyard, cast only, until end
    /// of turn). The "you may" is the permission itself.</summary>
    CastFromGraveyard,
    /// <summary>0.3.46 (v0.30, walkthrough 2026-12-18-batch5 §4, D81; 608.2c): a triggered ability's list of effects (Pump.List), run in
    /// order through the one effect runner (RunAbilityEffects), as an activated ability's list is.</summary>
    EffectList,
    /// <summary>0.3.48 (v0.32, D83; 701.9a-b): "discard N cards": the affected player (Word "you": the ability's controller) chooses N
    /// cards from their hand as the effect is applied (asked with a DiscardRequest only when the hand holds more than N); each card's
    /// move is routed (I6) and may pause (I18).</summary>
    Discard,
    /// <summary>0.3.49 (v0.33, D84; 603.7, 610.3d): a delayed "return those cards to the battlefield under their owner's control" (Eerie
    /// Interlude): the cards of the exile link whose id is EffectValue that are still in exile, together (one simultaneous move).</summary>
    ReturnLinked,
    /// <summary>D99 (701.18b): the controller exiles the top Value cards of their library; Word: how long they may play them (PlayFromExile.Durations), "" = not at all.</summary>
    ExileTop,
    /// <summary>D99 (603.7): Value damage to each opponent at the controller's next end step for each card the list's ExileTop took that is still exiled. As a
    /// delayed trigger's effect: EffectValue is the exile link, Amount.Times the damage for each card.</summary>
    DelayedDamage,
    /// <summary>D100 (608.2g, 118.9): "you may cast a spell from your hand with mana value N or less without paying its mana cost": Value (or Amount): the limit; Word: "&lt;=" or
    /// "="; GroupSelector: the spell filter, or none. Its own question also answers the "you may".</summary>
    CastFree,
    /// <summary>0.3.50 (v0.34, ruling ENGINE-2026-12-19-batch6a-part4; 701.22a): "scry N" (Value = N; Word "you": the ability's
    /// controller). The player looks at the top N cards of their library (all of them if fewer, 609.3) and answers one ScryRequest:
    /// the cards for the bottom in order and the rest on top in order; one LibraryScriedEvent (I8). Scry 0 is nothing (701.22b).</summary>
    Scry,
    /// <summary>E8b (608.2d, 105.4, 205.3m): the controller chooses a colour or a creature type as the effect is reached (Word: color |
    /// creatureType); later effects of the same run read it as {"chosen": kind} (AbilityRun.ChosenColor / ChosenType).</summary>
    ChooseWord,
    /// <summary>E8b (701.20e, 608.2d): the controller looks at the top Value cards of their library, may reveal one that GroupSelector matches
    /// and put it into their hand; Word says where the rest goes: bottomRandom | top | topOrGraveyard (it may be put into the graveyard).</summary>
    LookTop,
    /// <summary>E8b (118.12): "you may pay [mana]" as the ability resolves; Word is the cost.</summary>
    PayMana,
    /// <summary>E8b (603.12): "when you do": a reflexive triggered ability, triggered if this resolution's payment was made.</summary>
    WhenPaid,
    /// <summary>E8b (401.4): the controller puts Value cards from their hand on top of their library in any order.</summary>
    PutBackOnTop,
    /// <summary>E9b (701.8a-b): "destroy all [group]" in a triggered list: GroupSelector, matched once as the effect is applied.</summary>
    DestroyGroup,
    /// <summary>E9b (701.34a): any number of permanents and/or players with a counter, chosen as it resolves; one more of each kind there.</summary>
    Proliferate,
    /// <summary>0.3.51 (v0.35, E6b; 701.26b): "untap all [group]" (Call to Glory): each permanent matching GroupSelector as the effect is
    /// applied untaps (one ObjectTappedEvent each, battlefield order). Spell effect lists only.</summary>
    UntapGroup,
    /// <summary>Batch 7b (113.10b, 611.2c, 613.1f): "[group] lose [keywords] until end of turn": one layer-6 removal per keyword on the
    /// permanents that match as the ability resolves.</summary>
    RemoveKeyword,
    /// <summary>D104 (603.7): the delayed "sacrifice it" and "exile it" of a token an ability made; EffectValue is the token's object id.</summary>
    SacrificeMade,
    ExileMade,
    /// <summary>D105 (701.15a): goad the ability's target.</summary>
    Goad,
    /// <summary>D105 (510.1a): the ability's source assigns no combat damage this turn.</summary>
    NoCombatDamage,
    /// <summary>D106 (611.2a, 613.1f): the target gains an ability, with no end (LastingGrants).</summary>
    GrantAbility,
    /// <summary>D106 (205.1b, 613.1d): the target becomes these creature types in addition to its others, with no end.</summary>
    ChangeTypes,
    /// <summary>D109 (717.2a): "this Class's level becomes N" (a level bar's ability, ClassLevels).</summary>
    GainLevel,
    /// <summary>D110 (608.2g, 607.2a): play a card the source exiled face down, if the total power counted now is at least Value.</summary>
    PlayExiled,
    /// <summary>D112 (726.1): a player becomes the monarch: Word "you", or "itsController" (the creature that hit the monarch).</summary>
    BecomeMonarch,
    /// <summary>D116 (707.10): copy the target spell or ability; its controller may choose new targets for the copy. Word: StackCopies' target words.</summary>
    CopyOnStack,
    /// <summary>D116 (115.7d): you may choose new targets for the target spell or ability.</summary>
    ChooseNewTargets,
    /// <summary>D117 (706, 508.1c): each player rolls a die of Sides; the source can't attack the opponents with the highest result this combat.</summary>
    RollToBarAttacks,
    /// <summary>D118 (508.1h): until your next turn, each creature that attacks you costs its controller AttackCost.</summary>
    TaxAttacks,
    /// <summary>D119 (723.3a): the source becomes prepared.</summary>
    BecomePrepared,
    /// <summary>D127 (701.26b): untap the target, or (Word "self") the ability's own permanent.</summary>
    UntapTarget,
}

public enum TriggerEvent
{
    None,
    EntersBattlefield,
    Dies,
    LeavesBattlefield, // any battlefield exit (Phase 2)
    Attacks,           // declares as attacker (Phase 2)
    DealsDamage,       // deals damage to anything (Phase 2)
    Upkeep,            // beginning of each upkeep (Phase 2)
    EndStep,           // beginning of each end step (Phase 2)
    Draw,              // whenever you draw a card (Phase 2)
    FirstMainPhase,    // G1 (0.3.14): beginning of the first main phase of the turn (505.1a, 505.1b)
    Blocks,            // 0.3.26 (v0.19): "whenever ~ blocks" (509.3a: once per combat per blocker)
    BecomesBlocked,    // 0.3.26 (v0.19): "whenever ~ becomes blocked" (509.3c: once, however many creatures block it)
    IsDealtDamage,     // 0.3.26 (v0.19): "whenever ~ is dealt damage" (603.2c: once per damage event; prevented damage, none, 603.2g)
    RollsDice,         // 0.3.30 (v0.23): "whenever you roll one or more dice" (706; once per roll instruction, however many dice it rolls)
    CastSpell,         // 0.3.37 (v0.26): "whenever you cast a ... spell" (601.2i: when it becomes cast; a copy is not cast, 707.10)
    BecomesTapped,     // 0.3.37 (v0.26): "whenever ~ becomes tapped" (603.2e: not on entering tapped; a no-op tap is no event)
    GainsLife,         // E8b (119.9): "whenever you gain life" (once per life-gain event, however much; lifelink: once per source and damage event)
    LeavesGraveyard,   // E9a (v0.40, 603.10a): "whenever one or more [type] cards leave your graveyard" (once per event, 603.2c)
    BeginningOfCombat, // D104 (507.1): "at the beginning of combat [on your turn]", each combat phase of the turn
    AttacksUnblocked,  // D105 (509.3g): "whenever ~ attacks and isn't blocked", once, as blockers are declared
    BecomesTarget,     // 0.3.37 (v0.26): "whenever ~ becomes the target of a spell or ability [an opponent controls]" (601.2i, 602.2b, 603.3d)
    /// <summary>D118 (715.2b): lore counters were put on this Saga and it reached this chapter. No card file names it: a chapter is lowered to it.</summary>
    Chapter,
}

/// <summary>An activated ability's cost list (CR 602.1a, 118), slice B1. Each kind appears at most once (loader-enforced).
/// Paid all together during activation (601.2h via 602.2b); payability is checked before anything is logged.</summary>
public sealed record AbilityCosts(
    ManaCost? Mana = null,
    bool Tap = false,
    bool Untap = false,
    bool SacrificeSelf = false,
    int DiscardCount = 0,        // "discard N cards": the activator chooses from their hand
    bool DiscardSelf = false,    // "discard this card" (hand-zone abilities, e.g. cycling)
    int PayLife = 0,
    int RemoveP1P1 = 0,
    int SacrificeCount = 1, // E8a row 5: "sacrifice N [selector]": how many the SacrificeSelector takes, all in one event
    string? SacrificeSelector = null, // 0.3.49 (v0.33, D84): "sacrifice a [selector]" (a permanent you control, chosen as the cost is paid, 601.2h, 701.21a)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Exert = false, // E10 (701.43a): "exert this permanent"
    NamedCounter? RemoveNamed = null,    // batch 7b: "remove N [name] counters from ~" (122.1, 602.2b)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RemoveXKind = null) // D102 (107.3a): "remove X [kind] counters from ~"; once X is chosen it reads as RemoveNamed or RemoveP1P1
{
    /// <summary>D107 (606.4): a loyalty ability's cost: how many loyalty counters are put on (+) or removed (−) from this permanent; null: not a loyalty ability.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Loyalty { get; init; }
    /// <summary>D109: "exile this" (LibraryDepth.CostRefusal).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool ExileSelf { get; init; }
}

/// <summary>One effect of an activated ability (0.3.2: the effect list, finding 13). One-shot effects mirror a one-effect spell
/// (Effect/Value/TargetsRequired/TargetType/TargetPlayer/CounterKind, via the spell triple table); AddMana carries a color or a
/// choice; Pump/GrantKeyword/GainControl carry their layer parameters, the affected word ("self", "targetCreature",
/// "creaturesYouControl") and a duration. Serialized on the stack item, so the item states what it will do.</summary>
public sealed record AbilityEffect(
    CardEffect Effect,
    int Value,
    int TargetsRequired,
    string TargetType,           // "" | creature | any | player | opponent
    string? TargetPlayer,        // fixed player set when untargeted ("you", "eachOpponent", ...)
    string? CounterKind,
    string Word,                 // the effect's target word (shorthand)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ManaColor? Color = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<ManaColor>? Choice = null, // "add one mana of any of these"
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Power = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Toughness = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Keyword = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Duration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool FromCommanderIdentity = false, // D1: addManaIdentity (903.4f, INT-7)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SearchSpec? Search = null, // I: an activated search (Arid Mesa)
    // 0.3.25 (v0.18): computed amounts, read when this effect is applied (608.2h): Value's (draw, life, damage, counters, tokens) and pump's.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? PowerAmount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? ToughnessAmount = null,
    // 0.3.29 (v0.22, 603.5, 608.2c-d): "you may" — the controller is asked as this effect is reached; `IfYouDid`: runs only if the
    // last optional effect before it in the list was performed ("if you do").
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IfYouDid = false,
    // 0.3.30 (v0.23, CR 706): RollDice — the die's number of sides (Value is the number of dice).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Sides = 0,
    // 0.3.36 (v0.25, 702.6c): an equip quality, a selector (JSON) the target must also match ("Equip legendary creature").
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetQuality = null,
    // 0.3.36 (v0.25, walkthrough §8.2-8.4): a triggered effect's subject. Word "triggerObject": the object the trigger saw (set at queue
    // time in TriggerObject: Mirror Shield's blocker, Atarka's attacking Dragon); "group": the permanents matching GroupSelector at
    // resolution (611.2c, Nagao); "chosenTarget": the trigger's chosen target (Celestial Armor's "that creature").
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TriggerObject = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GroupSelector = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? Keywords = null, // 0.3.36: "gains A and B" (one entry each)
    // 0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §5.2-5.3): the trigger event's player ("that player", Word "triggerPlayer") and the
    // damage it dealt ("that much", AmountFromEvent), stamped when the trigger is queued (in state, I7); DamageSource "triggerObject":
    // the trigger object deals the damage (Wrathful Red Dragon), with its last-known information if it left (608.2h, 113.7a).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EventPlayer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EventAmount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AmountFromEvent = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DamageSource = null,
    // 0.3.38 (v0.27, D72, 106.6): addMana's spending restriction ("spend this mana only to cast <selector> spells", SpendOnlyCast)
    // and rider ("if that mana is spent on a <selector> spell, it gains <keyword> until end of turn"), selectors as JSON; the mana
    // goes to a tagged pile (ManaPile). CouldProduce: "one mana of any color that <selector> could produce" (106.7, least fixed
    // point); Combinations: one of these lists of colours ("{R}{R}, {R}{W}, or {W}{W}"), asked as one choice.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SpendOnlyCast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SpendOnlyActivate = null, // D102 (106.6): "... or activate abilities of Dragons": the permanent whose ability it is
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<ManaColor>? Mix = null, // D102: "in any combination of colors": the whole amount split by its player among these
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RiderSpentOn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RiderKeyword = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? RiderEffect = null, // D97 (106.6a, 603.7a): "when that mana is spent to cast ..., [effects]"
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CouldProduce = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<ImmutableArray<ManaColor>>? Combinations = null,
    // 0.3.42 (v0.28, §10; 603.12, 115.1d): Thorin's attach-then-reflexive. GroupTargetSpec: the selector of a group of chosen targets asked
    // before the trigger's own TargetSpec (with its `quantity`); Reflexive: the reflexive trigger's one effect; ReflexiveTargetSpec: its
    // chosen target's selector (with its `quantity`), chosen as it is put on the stack (603.3d).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GroupTargetSpec = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? Reflexive = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReflexiveTargetSpec = null,
    // 0.3.46 (v0.30, walkthrough 2026-12-18-batch5 §4-5, D81): "if you don't" (runs only if the last optional effect before it was not
    // performed, 608.2c, CR 118.12); a moveZone effect's destination; a triggered ability's effect list (Effect EffectList).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IfYouDidNot = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Zone? Destination = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<AbilityEffect>? List = null,
    // 0.3.48 (v0.32, D83): createToken's "tapped" (the token is created tapped, 111.1 with 110.5b).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Tapped = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TokenId = null, // 0.3.48: a listed createToken's registered token definition
    // 0.3.49 (v0.33, D84; 610.3, 110.2a): a zone return's "under your/its owner's control" ("you" | "owner"), "until ~ leaves the battlefield"
    // ("sourceLeaves": the return waits on a linked exile, read by one watcher), and a delayed return's step (603.7: "at the beginning of
    // the next end step").
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LookTake? Take = null, // D96: lookTop that reveals and takes by several filters
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Under = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Until = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TurnStep? DelayUntil = null,
    // 0.3.51 (v0.35, E6b; 608.2c): the effect happens only if this holds when it is reached (Blacksmith's Skill, Strength-Testing Hammer).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EffectCondition? If = null,
    // 0.3.51 (v0.35, E6b, D86; 706.3a-b): rollDice's results table; the row holding the result runs right after the roll.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<DiceRow>? Results = null,
    // E9b (603.3d, 608.2b): a trigger whose targets are chosen for given players ("for each opponent, up to one target creature that player
    // controls"): the player each chosen target (same index) was chosen for, stamped as it is put on the stack; rechecked on resolution.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? TargetPlayers = null,
    // E10 (500.5): addMana's "until end of turn, you don't lose this mana as steps and phases end" (a pile marked Kept).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool KeepMana = false,
    // Ward (702.21a, 118.12a): "[this effect] unless that player pays [cost]"; and the stack id of the spell or ability a ward counters,
    // stamped as the ward triggers (I7).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnlessPays? Unless = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StackItem = null)
{
    /// <summary>D104 (707.2): what a listed "create a token that's a copy of [Word]" says besides what it copies; null on every other effect.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TokenCopy? Copy { get; init; }
    /// <summary>D106: GrantAbility: the ability it gives, by its place in the GrantedAbilities of the card GrantFrom; ChangeTypes: the creature types it adds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? GrantIndex { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? GrantFrom { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<string>? AddSubtypes { get; init; }
    /// <summary>D108 (115.6): "up to one target": the ability can be activated with none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool UpToOne { get; init; }
    /// <summary>D133 (608.2c): this effect and the one beside it are one sentence about the same group: the permanents are found once.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool SameGroup { get; init; }
    /// <summary>D108: with DelayUntil, that step of the turn of the card's owner ("that player's next end step").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool OwnersStep { get; init; }
    /// <summary>D116 (706.2): the number added to a roll.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ComputedAmount? RollPlus { get; init; }
    /// <summary>D118: TaxAttacks: the mana cost of one attacking creature.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AttackCost { get; init; }
}

/// <summary>118.12a: the payment that stops an effect. Player: who may pay ("triggerPlayer", the trigger event's player). Mana: a fixed
/// cost; or Generic: a generic cost worked out once as the ability resolves (608.2h).</summary>
public sealed record UnlessPays(string Player,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mana = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Generic = null)
{
    /// <summary>The cost is plain mana (the only kind built). Whoever adds another kind: see GameEngine.RunUnless, which must then ask even
    /// when the spell is already gone (118.12a).</summary>
    [JsonIgnore] public bool IsPlainMana => Mana != null || Generic != null;
}

/// <summary>0.3.51 (v0.35, E6b; 608.2c): an effect's condition, read when the effect is reached. Kind "is": the ability's target (Of
/// "target") is on the battlefield and matches Selector (JSON), derived characteristics (I21). Kind "compare": Left Op Right, two
/// amounts read now (608.2h; a fixed amount is LeftN / RightN). Op "atLeast" only.</summary>
public sealed record EffectCondition(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Of = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Selector = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Left = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LeftN = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Op = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Right = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int RightN = 0);

/// <summary>0.3.51 (v0.35, E6b, D86; 706.3a): one row of a results table: results Min..Max (Max null: "Min+"), and its effects.</summary>
public sealed record DiceRow(int Min,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Max,
    ImmutableArray<AbilityEffect> Effects)
{
    public bool Holds(int result) => result >= Min && (Max is not int m || result <= m);
}

/// <summary>0.3.49 (v0.33, D84): the words of a zone return's MoveZoneTo effects (AbilityEffect.Word).</summary>
public static class ZoneReturnWords
{
    public const string GraveyardCard = "graveyardCard";            // the chosen target card in your graveyard
    public const string SelfFromGraveyard = "selfFromGraveyard";    // the ability's source card, from your graveyard (not targeted)
    public const string ExileUntil = "exileUntil";                  // the chosen target permanent, only while the source is still there (610.3)
    public const string DiedCard = "triggerObject";                 // E8a row 4: "return that card": the card the creature the trigger saw die became (400.7e)
    public const string LeftHost = "leftHost";                      // E9b: the permanent the source was attached to as it left the battlefield (603.10a)
    public const string MovedByPreviousEffect = "movedByPreviousEffect"; // "that card" / "those cards": what the previous effect moved (400.7)
}

/// <summary>An activated ability (CR 602; 605 when it is a mana ability), slices B1/B2. Index = position in
/// CardDefinition.Activated (the ability index carried by AvailableAction / PriorityActionResponse / StackItem).</summary>
public sealed record ActivatedDef(
    int Index,
    AbilityCosts Costs,
    string Timing,               // "instant" | "sorcery" (602.5d)
    bool OncePerTurn,            // 602.5b: tracked per object (400.7: a new object starts fresh)
    string Zone,                 // "battlefield" | "hand"
    List<AbilityEffect> Effects, // 1..2 (painland: [addMana, damage you]); at most one targets
    bool IsManaAbility,          // 605.1a: no target, adds mana, not loyalty, no card to/from a library; no stack (605.3b)
    string? IfControlsDef = null,        // activateIf controls (definition)
    bool IfControlsCommander = false,    // activateIf controlsCommander
    string Text = "",
    string? Keyword = null,                  // 0.3.22: "equip" when this ability is the expansion of the equip keyword (702.6)
    CostModifierDef? SelfCostModifier = null, // 0.3.22 (v0.17, W4): "this ability costs ... less" (abilities[i].costModifier)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GrantedFrom = null, // 0.3.36: a granted ability's source definition (113.10)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int GrantedIndex = 0, // 0.3.36: its index in that definition's GrantedAbilities
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IfCondV06 = null) // 0.3.38 (v0.27, §3.5): a v0.6 activateIf (controls any selector/atLeast, opponents)
{
    /// <summary>The effect that targets (at most one), else the first: target legality reads it.</summary>
    [JsonIgnore] public AbilityEffect Primary => Effects.FirstOrDefault(e => e.TargetsRequired > 0) ?? Effects[0];
    /// <summary>A modal ability (Modal set) targets nothing until its mode is chosen; that mode is an ability of its own.</summary>
    [JsonIgnore] public int TargetsRequired => Modal != null ? 0 : Primary.TargetsRequired;
    /// <summary>D108 (115.6): it can't be activated without a legal target. False for one with no target and for "up to one target".</summary>
    [JsonIgnore] public bool NeedsTarget => TargetsRequired > 0 && !Primary.UpToOne;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ModalDef? Modal { get; init; }
}

/// <summary>Slice I (0.3.16, CR 701.23/701.24, walkthrough 2026-11-27-library-search): one "search [library] for [quantity]
/// [filter] cards" instruction. Filter is a general selector over library cards (`of: card`; printed characteristics, I21).
/// Max &lt; 0 = any number (107.1c). Min &gt; 0 only for 701.23d's forced find (no stated quality). Then: destination slots
/// filled in order (hand, battlefield, battlefieldTapped, graveyard, exile, libraryTop); a slot's Count &lt; 0 takes every
/// remaining found card. Shuffle: "after" (608.2c: after the moves), "beforePlacing" (701.24b: the found cards stay out of
/// the shuffle, then go on top in the searcher's order), or "none". Library: "you" (the searcher's own).</summary>
public sealed record SearchSpec(Selector Filter, int Min, int Max, bool Reveal, ImmutableArray<SearchSlot> Then, string Shuffle, string Library = "you");
public sealed record SearchSlot(int Count, string To);

/// <summary>0.3.21 (schema v0.16, walkthrough 2026-11-28-cost-modifiers §1/§6, ruling d4391ad): one cost modifier (601.2f, 118.7).
/// Static position (`abilities[*]` kind costModifier, on a permanent): Affected is a general selector at position costAffected over
/// the spell being paid for (W2). Self position (card field `costModifier`): Affected is null (the subject is the card itself, W4).
/// Part 1: AppliesTo "spell"; Amount a fixed mana amount (a reduction is generic only); Turn any | casterTurn | notCasterTurn, read
/// against the caster (the spell's controller).</summary>
/// 0.3.22 (v0.17, part 2): Per (count the matching permanents, Amount each) or TotalManaValue (generic = their total mana value;
/// Amount is then zero); AppliesTo "activated" (Affected then reads the ability's source permanent); Keyword (field `keywordAbility`) "equip" (equip
/// abilities only, 702.6); Targets (field `targeting`: at least one announced target matches). An ability's own self modifier sits on ActivatedDef.
public sealed record CostModifierDef(string AppliesTo, string Direction, ManaCost Amount, Selector? Affected, string Turn = "any",
    Selector? Per = null, Selector? TotalManaValue = null, string? Keyword = null, Selector? Targets = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IfMonarch = false) // D112: "if you're the monarch", an equip ability's own only
{
    [JsonIgnore] public bool Increases => Direction == "increase";
}

public sealed record TriggerDef(
    TriggerEvent Event,
    CardEffect Effect,
    int EffectValue = 0, // e.g. draw count / life amount
    string? IfControls = null, // intervening-if: controller must control a permanent with this definition id (checked at trigger + place + resolve)
    TurnStep? DelayedUntilStep = null, // if set, resolving queues a delayed trigger for this step (603.7)
    string? TargetPlayer = null, // fixed player selector for one-shot trigger effects ("you"/"eachOpponent"/"eachPlayer")
    bool RequiresCommander = false, // intervening-if controlsCommander (checked at trigger + place + resolve)
    Selector? Source = null, // E1: a watcher source (603.6a/603.6c); null = the ability's own source (the self path)
    bool OneOrMore = false,  // E1: 603.2c, once per event when at least one member matches (INT-4)
    bool Combat = false,     // E2: dealsDamage counts combat damage only (510)
    Selector? Recipient = null, // E2: dealsDamage "...to a player/opponent/you"; INT-5: once per matching recipient
    string Scope = "self", // C0 (F3): trigger.scope. Player events (upkeep/endStep/draw): self ≡ you = the ability's controller's step/draw, each = every one
    ManaColor? ManaColor = null, // G1: a triggered addMana's color (EffectValue = the amount); not a mana ability (605.1b)
    SearchSpec? Search = null, // I: a triggered search (Effect = Search)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? Amount = null, // 0.3.25 (v0.18): read at resolution (608.2h); EffectValue is then a placeholder
    // 0.3.26 (v0.19, ruling 684f7ce): further trigger events of the same ability ("whenever ~ enters or attacks"); 603.2c: it
    // triggers once per event that occurs. Object events only; one occurrence triggers the ability at most once.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<TriggerEvent>? OrOn = null,
    // E9a row 8 (v0.40): "this ability triggers only once each turn": the ability's place among the card's triggered abilities; null = no limit.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OncePerTurn = null,
    // D99 (607.2m, 614.12c): the ability exists only while the word chosen as the permanent entered is this one (EffectHooks.EffectiveTriggers).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IfChosen = null,
    // 0.3.26 (v0.19): a triggered pump on the ability's own source ("it gets +N/+N until end of turn"; bushido, 702.45a). It
    // resolves through the activated-ability effect path (EngineActivated.RunAbilityEffect), the one pump code path.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbilityEffect? Pump = null,
    // 0.3.27 (v0.20, ruling 708cf4d item 2): a triggered createToken's loader-registered token definition (111.3, 111.4).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TokenId = null,
    // 0.3.28 (v0.21, ruling 55a36c4, walkthrough 2026-12-03 §B): the chosen target's selector (its v0.6 JSON), chosen as the trigger
    // is put on the stack (603.3d) and checked again on resolution (608.2b). Today: a triggered attach's attachment (Frodo).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetSpec = null,
    // 0.3.29 (v0.22, ruling 55a36c4 slice 4b): "you may" — the controller chooses on resolution (603.5, 608.2d).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false,
    // 0.3.36 (v0.25, §8.2, INT-23): blocks / becomesBlocked: the other creature must match this when the block is declared; one
    // trigger per matching partner, which is the trigger object.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? Partner = null,
    // 0.3.37 (v0.26, walkthrough 2026-12-11-batch2): attacks `alone` (506.5); becomesTarget's `by` (the spell or ability's controller,
    // a player selector relative to the trigger's controller); an entering self source's state ("enters untapped", 603.6a);
    // an intervening-if condition in its v0.6 JSON (controls with any selector and atLeast, `is`), checked when it triggers, at
    // placement and on resolution (603.4) by EvalTriggerCondition.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Alone = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? By = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EnterState = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Condition = null,
    // 0.3.38 (v0.27, §5; 508.3d): attacks with at least this many matching attackers (0 = no threshold); implies one trigger.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AtLeast = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool OrCopied = false, // batch 7b: "whenever you cast or copy" (707.10)
    // 0.3.42 (v0.28, §1.6): dealsDamage watcher over any source: one source's final damage to one recipient is at least this (0 = none).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AmountAtLeast = 0,
    // 0.3.45 (v0.29, §2): the keyword ability this trigger is the expansion of ("bushido"; read by a static's keywordValue amount).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? KeywordOf = null,
    // castSpell: the spell is its caster's Nth matching this trigger's source this turn ("their first noncreature spell each turn"; 0: any).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Nth = 0
)
{
    /// <summary>D109 (717.2): the ability exists from this level of its Class on (0: always; EffectHooks.EffectiveTriggers).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int AtLevel { get; init; }
    /// <summary>D118 (715.2): a Saga's chapter ability: its chapter number (0: any other ability).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Chapter { get; init; }
    /// <summary>0.3.26: true when `e` is this ability's event or one of its further events (OrOn).</summary>
    public bool On(TriggerEvent e) => Event == e || (OrOn != null && !TestOrOnIgnored && OrOn.Contains(e));
    /// <summary>The ability's events, its first event first.</summary>
    public IEnumerable<TriggerEvent> AllEvents() => OrOn == null || TestOrOnIgnored ? new[] { Event } : new[] { Event }.Concat(OrOn);
    /// <summary>TEST-ONLY ablation (CommanderTriggerTests): further events are ignored (only the first event triggers).</summary>
    internal static bool TestOrOnIgnored { get; set; }
}

/// <summary>One structured static ability (CR 604/611; layers slice wires all
/// nine layer-mapped nodes). Duration: indefinite | untilEndOfTurn |
/// whileSourceRemains | asLongAs. asLongAs carries a while clause (controls+
/// permanent or controlsCommander), re-checked at application (read-time gate,
/// no events). Loader-populated; LayerTests pins every pairing.
/// Node params (strict per-node pairing in the loader): modifyPT carries
/// Power/Toughness deltas (asymmetric allowed; the legacy "pump" file spelling
/// normalizes to modifyPT with symmetric-only validation); definePT/setPT carry
/// constant Power/Toughness; grantKeyword/removeKeyword carry Keyword;
/// removeAllAbilities carries none; changeTypes carries type lists;
/// changeColors carries Colors; setController carries Player.</summary>
/// <summary>0.3.42 (v0.28, D77): a static ability that changes a game rule for players rather than an object's characteristics, so it
/// has no layer (613): the rule that it changes reads it from the permanents on the battlefield (EffectHooks.EffectiveRuleStatics,
/// which removeAllAbilities wipes). attackCost (508.1d, 508.1h): each creature attacking its controller (Player "you") costs Cost.
/// cantCast (§4, 101.2): each player (Player "eachPlayer") can't cast more than N spells each turn (Rule of Law, N = 1).</summary>
public sealed record RuleStaticDef(string Node, ManaCost? Cost = null, string? Player = null, int N = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Spells = null, // E8a row 7: castAsThoughFlash's spells (selector JSON)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? While = null, // E8a row 2: the ability's condition (v0.6 JSON; EffectHooks.EffectiveRuleStatics)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Affected = null, // E8a row 10: extraTrigger's permanents (selector JSON)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Per = null); // E10 (508.1h): attackCost is Cost for each permanent matching this (selector JSON), counted as attackers are declared

public sealed record StaticDef(
    string Node, // layer-mapped static node (see DslVocabulary.StaticEffects)
    string Target, // team, e.g. "otherCreaturesYouControl"
    int Power, // power delta/constant (+N; symmetric with Toughness for legacy pump files only)
    int Toughness, // toughness delta/constant (+N)
    string Duration, // indefinite | untilEndOfTurn | whileSourceRemains | asLongAs
    string? WhileControlsDef = null, // asLongAs: controller must control this definition id
    bool WhileRequiresCommander = false, // asLongAs: controlsCommander (read-time gate)
    string? Player = null, // setController target player ("you"/"opponent")
    List<string>? Colors = null, // changeColors color list
    string? Keyword = null, // grantKeyword/removeKeyword keyword (lowercase)
    List<string>? AddTypes = null, // changeTypes additions (card types)
    List<string>? RemoveTypes = null, // changeTypes removals (card types)
    List<string>? AddSubtypes = null, // changeTypes additions (subtypes)
    List<string>? RemoveSubtypes = null, // changeTypes removals (subtypes)
    string? WhileCond = null, // 0.3.36 (v0.25): asLongAs host | turn | controls-with-a-selector condition, v0.6 JSON (EffectHooks.StaticConditionHolds)
    string? Zone = null, // 0.3.36 (v0.25): "graveyard" = functions from its owner's graveyard (113.6b); null = battlefield
    int? GrantIndex = null, // 0.3.36 (v0.25): grantAbility: index into the source definition's GrantedAbilities
    string? Amounts = null // 0.3.45 (v0.29): modifyPT's computed amounts ({"power":…,"toughness":…}, v0.6 JSON), read in layer 7c (EffectHooks.StaticAmount)
);

/// <summary>0.3.36 (v0.25, 113.10, 613.1f): one ability a grantAbility static gives ("equipped creature has '...'"): exactly one of an
/// activated or a triggered ability, stored on the granting card's definition.</summary>
public sealed record GrantedAbility(ActivatedDef? Activated, TriggerDef? Trigger);

/// <summary>One structured replacement ability (CR 614-616; hook slice wires
/// permanents' replacement abilities). ReplacesEvent: draw | damage | dies |
/// zoneChange | lifeGain | lifeLoss. Scope: you | each | self — for object
/// events (dies/zoneChange) self = the source object itself, you = objects its
/// controller controls, each = any object; for player events (draw/lifeGain/
/// lifeLoss) self ≡ you = the source's controller; for damage self = damage to
/// the source object itself, you = damage to its controller (player or
/// controller's creatures), each = any damage. FromZone/ToZone optionally
/// narrow zoneChange (and name the dies shape). InsteadNode: skip | moveZone
/// (needs InsteadDestination) | preventDamage (needs InsteadAmount +
/// InsteadTarget) | draw (same-kind flat count rides InsteadAmount; cross-kind
/// damage→draw is a FIXED substituted count, beneficiary is the entry
/// controller) | gainLife (same-kind flat/double; cross-kind damage→gainLife
/// is flat-only, beneficiary is the entry controller, mode=double rejected)
/// | createToken (cross-kind only: replaces draw or damage; fixed token count
/// rides InsteadAmount, token definition rides InsteadTokenId, tokens enter
/// under the entry controller). DamageScope (0.2.15): "all" (default, covers
/// every damage event) or "combat" (combat damage only — the Tangle /
/// Moment's-Peace shape); meaningful on damage replacements only, rejected
/// on other events. Duration + while
/// clause follow the static rules (indefinite | untilEndOfTurn |
/// whileSourceRemains | asLongAs + while). Loader-populated; ReplacementTests
/// pins every pairing.</summary>
public sealed record ReplacementDef(
    string ReplacesEvent, // draw | damage | dies | zoneChange | lifeGain | lifeLoss
    string Scope, // you | each | self (see summary for per-event meaning)
    string? FromZone, // optional zone filter (zone names, e.g. "battlefield")
    string? ToZone, // optional zone filter (zone names, e.g. "graveyard")
    string InsteadNode, // skip | moveZone | preventDamage | draw | gainLife | createToken
    int InsteadAmount, // preventDamage shield amount (+N) | draw/flat-gain/token substituted count (+N; 0 for skip/moveZone/doubling)
    bool InsteadDoubles, // gainLife mode=double (0.2.14): double the replaced gain; InsteadAmount is 0
    string? InsteadTarget, // preventDamage target (anyTarget word)
    string? InsteadDestination, // moveZone destination zone name
    string Duration, // indefinite | untilEndOfTurn | whileSourceRemains | asLongAs
    string? WhileControlsDef = null, // asLongAs: controller must control this definition id
    bool WhileRequiresCommander = false, // asLongAs: controlsCommander (read-time gate)
    string DamageScope = "all", // 0.2.15: all | combat (damage only; absent in old files folds to all)
    string? InsteadTokenId = null, // 0.2.16: createToken token definition (loader-registered extra def; null otherwise)
    EntryCondition? Unless = null, // C1 (schema 0.11): entersBattlefield only; the modification applies unless this holds (INT-6)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PreventAll = false, // 0.3.31 (v0.24): preventDamage amount "all" (InsteadAmount 0)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhileTurn = null, // 0.3.31 (v0.24): asLongAs gate `turn` (you | opponent)
    // 0.3.38 (v0.27, D71, walkthrough §2.3-§2.6): entersBattlefield only. RevealCard: optionalCost reveal (a hand card the selector
    // matches; revealing it stops this replacement, 614.12a). ChooseKind: instead `choose` (creatureType | color, 614.1c). CopyOf /
    // CopyOptional: instead `enterAsCopy` (707.5, 616.1c). Affected: scope `other` (the object as it would exist on the battlefield).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? RevealCard = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChooseKind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] System.Collections.Immutable.ImmutableArray<string>? ChooseWords = null, // D99: ChooseKind "word": the words offered
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? CopyOf = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CopyOptional = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? Affected = null,
    // 0.3.42 (v0.28, D76): Source: a damage replacement's source filter (`replaces.source`, read through the view, I21; Torbran's
    // "a red source you control"). WhileCond: an asLongAs gate `controls` with a selector (Worship's "if you control a creature").
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Selector? Source = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EntryCondition? WhileCond = null
)
{
    /// <summary>D103: enterWithCounters: a named kind (null: +1/+1), and a counted number in place of InsteadAmount, read on the state before the move.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CounterKind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ComputedAmount? InsteadCount { get; init; }
}

/// <summary>C1 (schema 0.11): the `unless` of an entersBattlefield self replacement ("this enters tapped unless you control
/// two or more basic lands"), parsed from a v0.6 condition object. Kind: controls (Selector + AtLeast: at least AtLeast
/// permanents you control match) | any (Of: at least one holds) | not (Of[0] does not hold). Evaluated by
/// ReplacementEngine.UnlessHolds on the state before the move (INT-6).</summary>
public sealed record EntryCondition(string Kind, Selector? Selector = null, int AtLeast = 1, IReadOnlyList<EntryCondition>? Of = null);

public sealed record CardDefinition(
    string Id,
    string Name,
    string TypeLine,
    ManaCost? Cost,          // null = no cost (lands)
    int? Power,
    int? Toughness,
    string Text,
    bool IsBasicLand = false,
    ManaColor? Produces = null,   // for basic lands / mana abilities
    bool EntersTapped = false,
    CardEffect Effect = CardEffect.None,
    int EffectValue = 0,
    int TargetsRequired = 0,      // 0 or 1 in Phase 2
    string TargetType = "",       // "creature" | "spell" | "" (for UI + legality)
    bool IsLegendary = false,
    List<TriggerDef>? Triggers = null,
    List<string>? StaticAbilities = null, // containers only in Phase 1 (layers later)
    List<string>? Keywords = null,        // evergreen keywords, lowercase (Phase 2)
    ManaCost? WardCost = null,            // ward cost (Phase 2)
    string OracleId = "",                 // stable oracle identity (DSL v0.1)
    bool Supported = true,                // false = uses DSL nodes this build cannot execute
    string? UnsupportedReason = null,      // set when Supported is false; surfaced at cast time
    string? EffectTargetPlayer = null,     // fixed player selector for one-shot effects ("you"/"eachOpponent"/"eachPlayer"); null = target chosen at cast
    string? TokenId = null,                // loader-registered token definition (CreateToken)
    string? CounterKind = null,            // "p1p1" (AddCounters; poison stays unsupported)
    Zone? MoveDestination = null,          // one-shot zone-change destination (MoveZoneTo)
    bool MoveToLibraryTop = false,          // libraryTop (vs libraryBottom) for MoveZoneTo
    List<StaticDef>? Statics = null,         // structured static abilities (layers slice: all 9 layer-mapped nodes)
    List<string>? Types = null,             // printed card types, e.g. ["Creature"] (layer 4 reads)
    List<string>? Subtypes = null,          // printed subtypes, e.g. ["Bear"] (layer 4 reads)
    List<string>? Colors = null,             // 0.3.22 (ruling 11dcff7 P1): printed colours, from PrintedColors.Of (202.2a/b, 204); layer 5 reads
    List<ReplacementDef>? Replacements = null, // structured replacement abilities (hook slice: permanents' CR 614-616 effects)
    List<string>? CopyExceptKeywords = null, // copyPermanent: keywords to drop from the copy (707.2 exceptions)
    List<string>? CopyExceptTypes = null, // copyPermanent: types/subtypes to drop from the copy
    int CopyPlusCounters = 0, // copyPermanent: +1/+1 counters the copy enters with (layer 7d)
    string? CopyNewTargets = null, // copySpell: "same" (keep targets) or "choose" (707.10b resolution choice); null otherwise
    string? UnsupportedCause = null, // 0.3.0: RejectionCauses code when Supported is false and the card came through the v0.6 checker; null for pre-0.6 files
    List<ActivatedDef>? Activated = null, // 0.3.1 (slice B1): non-mana activated abilities, by ability index
    string? AdventureId = null, // F (0.3.13, CR 716): the loader-registered definition of this card's Adventure (its alternative characteristics, 716.2)
    string? AdventureOf = null, // F: on an Adventure definition, the adventurer card it belongs to (716.2c: one card)
    List<string>? GrantedKeywords = null, // G1 (0.3.14): a grantKeyword spell's keywords, until end of turn (layer 6, 611.2c)
    SearchSpec? Search = null, // I (0.3.16): a search spell's instruction (Effect = Search)
    bool ProducesIsIntrinsic = false, // H1 (0.3.15): `Produces` is a printed basic land type's intrinsic ability written out (305.6), folded on load
    List<CostModifierDef>? CostModifiers = null, // 0.3.21 (v0.16): static cost modifiers this permanent has (read through EffectHooks.EffectiveCostModifiers)
    bool FreeWithCommander = false, // E9a (118.9, 903.3d): "If you control a commander, you may cast this spell without paying its mana cost."
    CostModifierDef? SelfCostModifier = null, // 0.3.21 (v0.16): "this spell costs ... less/more" (read by Costs while the card is being cast)
    List<string>? ColorIdentity = null, // 0.3.22 (ruling 11dcff7 P1): `colorIdentity` data (903.4); commander identity and deck legality only, never colour
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComputedAmount? EffectAmount = null, // 0.3.25 (v0.18): the spell effect's amount, read when it is applied (608.2h); EffectValue is then a placeholder
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SpellPumpPower = 0, // 0.3.35: a pump spell's +N (Effect = Pump)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SpellPumpToughness = 0, // 0.3.35: a pump spell's +M
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetQuality = null, // 0.3.36: an ability's spell view: its equip quality (702.6c)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<GrantedAbility>? GrantedAbilities = null, // 0.3.36: abilities its grantAbility statics give (113.10)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BackFaceId = null, // 0.3.38 (v0.27, §4, D73; 712): a transforming double-faced card's back face, a second registered definition (the D46 pattern)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FrontFaceOf = null, // 0.3.38: on a back face, its front face (712.8: only the front exists outside the battlefield and the stack)
    [property: JsonIgnore] int TargetSourceId = -1, // 0.3.53 (E7a): an activated ability's "spell view" only: its source, for "another target" (TargetQuality)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EffectGroupSelector = null, // 0.3.38 (v0.27, §5): a damage spell's "each [selector]" (the set read as it resolves; the eachCreatureOpponentsControl alias too)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<RuleStaticDef>? RuleStatics = null, // 0.3.42 (v0.28, D77): statics the turn rules read directly (no layer), through EffectHooks.EffectiveRuleStatics
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<AbilityEffect>? SpellEffects = null // 0.3.46 (v0.30, D81; 608.2c): a spell's list of effects, run through the one effect runner; Effect/TargetType stay the first effect's (targets, 608.2b)
)
{
    /// <summary>0.3.48 (v0.32, D83; 601.2b, 601.2f, 601.2h, 118.8): a spell's additional cost "discard N cards" (N; 0 = none). The cards are
    /// chosen while the spell is cast (after its targets) from the caster's hand, never the card being cast (601.2a), and discarded as the
    /// cost is paid; a hand that can't pay it means the spell can't be cast (I15).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int SpellDiscardCount { get; init; }
    /// <summary>0.3.48: the cards a spell's discard cost may use (a card selector, JSON), or null for any card.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SpellDiscardSelector { get; init; }
    /// <summary>0.3.49 (v0.33, D84; 601.2c, 115.1d): "any number of target ...": zero to all of the legal targets, each different.
    /// TargetsRequired is then 1 (the target word's legality) and only the count changes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool AnyNumberOfTargets { get; init; }
    /// <summary>205.4g: the supertype Snow. Nothing asks for it yet; it is printed on the card.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsSnow { get; init; }
    /// <summary>107.3a, 601.2c (D96): with AnyNumberOfTargets, the most targets ("up to X"); null: as many as there are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ComputedAmount? UpToTargets { get; init; }
    /// <summary>0.3.51 (v0.35, E6b): a list spell targeted by its `targets` word alone (the word's `target` selector, I21), whatever its
    /// first effect: the spell's effects run as a list (SpellEffects). Null: the first effect's legacy targeting.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SpellTargetWord { get; init; }

    /// <summary>D119 (723.1): the loader-registered definition of this card's prepare spell; and, on that definition, the card it belongs to.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PrepareId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PrepareOf { get; init; }
    /// <summary>D101 (702.96a): the overload cost, and the spell it makes: the same card with "each" for "target", read from the printed effects at load.</summary>
    /// <summary>D114 (702.190a): the mana part of the sneak cost.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ManaCost? SneakCost { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ManaCost? OverloadCost { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CardDefinition? Overloaded { get; init; }
    /// <summary>D101 (702.34a): the flashback cost, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public FlashbackDef? Flashback { get; init; }

    /// <summary>D107 (306.5a): a planeswalker's printed loyalty, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Loyalty { get; init; }

    /// <summary>D103 (301.5b): "can be attached only to a [selector]" (JSON) on an Equipment, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AttachOnlyTo { get; init; }

    /// <summary>D98 (702.5a): an Aura's "enchant [quality]" as a selector (JSON); null for anything but an Aura. "You" is the Aura's controller.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EnchantSelector { get; init; }

    // 0.3.33 (ruling 5d9d7e3, D65): "has this PRINTED type" (300.2: an Artifact Creature is both; no main type). CardKind is gone;
    // `Types` is the one source and is never empty after load. In-game checks read the derived view (EffectHooks.DerivedTypes).
    private bool HasType(string t) => Types != null && ((TestMultiTypeAblation & MultiTypeAblation.PrintedFirstTypeOnly) != 0
        ? Types.Count > 0 && Types[0].Equals(t, StringComparison.OrdinalIgnoreCase)
        : Types.Contains(t, StringComparer.OrdinalIgnoreCase));
    /// <summary>TEST-ONLY ablations (0.3.33): read only the first printed type (the old "one kind" shape), or match selector types
    /// against an object's first type only. Never set by engine code; the runner's StaticGuard resets them.</summary>
    [Flags] internal enum MultiTypeAblation { None = 0, PrintedFirstTypeOnly = 1, SelectorFirstTypeOnly = 2 }
    internal static MultiTypeAblation TestMultiTypeAblation { get; set; }
    public bool IsLand => HasType("Land");
    public bool IsCreature => HasType("Creature");
    public bool IsArtifact => HasType("Artifact"); // AE (301)
    public bool IsPlaneswalker => HasType(Planeswalkers.Type); // D107 (306)
    public bool IsEnchantment => HasType("Enchantment"); // T1: a non-Aura enchantment (303.1, 303.2)
    public bool IsInstant => HasType("Instant");
    public bool IsSpell => IsInstant || HasType("Sorcery");
    public bool NeedsTargets => TargetsRequired > 0;
    /// <summary>700.2: "Choose one —" and the like: the spell's own effect and target fields say nothing; each mode is a definition of its own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ModalDef? Modal { get; init; }
    /// <summary>702.174a: "Gift a card".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool GiftsCard { get; init; }
    /// <summary>Whether some way to cast it targets.</summary>
    [JsonIgnore] public bool MayTarget => NeedsTargets || Modal != null && Modal.Modes.Any(m => m.NeedsTargets);
}

/// <summary>0.3.22 (ruling 11dcff7 P1, CR 202.2, 204): the one function for an object's printed colours. A colour indicator (the card
/// field `colors`, v0.17) wins; otherwise the colours of the coloured mana symbols in the mana cost (202.2a), none = colourless
/// (202.2b). Colour identity (903.4) is never read here. WUBRG order. The loader stores the result in CardDefinition.Colors, and
/// both the permanent path (EffectHooks.EffectiveColors, layer 5's start) and the spell path (Costs.SpellView) read that field.
/// Declared approximation: abilities that set colour (devoid, 702.114) are not modelled (manifest `printedColors`).</summary>
public static class PrintedColors
{
    public static List<string> Of(ManaCost? cost, IReadOnlyList<string>? indicator)
    {
        if (indicator != null) return new[] { "W", "U", "B", "R", "G" }.Where(indicator.Contains).ToList();
        var c = cost ?? ManaCost.Zero;
        // 0.3.38 (202.2d): a hybrid symbol is both its colours.
        return c.SymbolColors().Select(k => k switch { ManaColor.White => "W", ManaColor.Blue => "U", ManaColor.Black => "B", ManaColor.Red => "R", _ => "G" }).ToList();
    }
}

/// <summary>Canonical keyword names (lowercase). Engine reads via EffectHooks.HasKeyword.</summary>
public static class Keywords
{
    public const string Flying = "flying";
    public const string Reach = "reach";
    public const string FirstStrike = "first_strike";
    public const string DoubleStrike = "double_strike";
    public const string Deathtouch = "deathtouch";
    public const string Trample = "trample";
    public const string Lifelink = "lifelink";
    public const string Vigilance = "vigilance";
    public const string Haste = "haste";
    public const string Menace = "menace";
    public const string Defender = "defender";
    public const string Indestructible = "indestructible";
    public const string Hexproof = "hexproof";
    public const string Ward = "ward";
    public const string Flash = "flash";
    public const string CantAttack = "cant_attack";
    public const string CantBlock = "cant_block";
    public const string Shroud = "shroud"; // 0.3.36 (702.18)
    public const string Storied = "storied"; // E8a row 1 (702.195a)
    public const string Convoke = "convoke"; // D97 (702.51a): read by the payment (TapRuleOf)
    public const string Improvise = "improvise"; // D97 (702.126a)
    public const string Changeling = "changeling"; // D106 (702.73a): read by the loader (MtgEngine.Changeling)
    public const string Riot = "riot"; // D106 (702.136a): the loader makes it the entry replacement (MtgEngine.Riot)
    public const string CantBeBlocked = "cant_be_blocked"; // 0.3.36: "can't be blocked" (509.1b), a declared non-CR keyword like cant_block
    // 0.3.36: parameterised keywords live in the same set as canonical strings (walkthrough 2026-12-11 §2); not listed as names.
    /// <summary>0.3.41 (O-48, 509.1b): "can't be blocked except by N or more creatures", by keyword: menace (702.111b) needs 2. Read
    /// only by GameEngine.MinimumBlockers; a later "three or more" keyword is one more row.</summary>
    internal static readonly (string Keyword, int Minimum)[] BlockMinimums = { (Menace, 2) };
    internal const string ProtectionPrefix = "protection:"; // + colour letter (702.16a)
    internal const string ProtectionOutsideCommanderIdentity = "protection:outsideCommanderIdentity"; // expanded at read time (702.16h)
    internal const string LandwalkPrefix = "landwalk:"; // + canonical selector JSON (702.14a)
    internal const string WardPrefix = "ward:"; // + mana cost (702.21a, granted ward)
}

public sealed class CardDatabase
{
    private readonly Dictionary<string, CardDefinition> _byId;

    public CardDatabase(IEnumerable<CardDefinition> defs)
    {
        _byId = defs.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
    }

    public CardDefinition Get(string id)
    {
        if (!TryGet(id, out var d) || d == null)
            throw new KeyNotFoundException($"Unknown card id '{id}'.");
        return d;
    }

    public bool TryGet(string id, out CardDefinition? def)
    {
        if (_byId.TryGetValue(id, out def)) return true;
        if (!string.Equals(id, Monarch.DefId, StringComparison.Ordinal)) return false;
        def = Monarch.Def; return true; // D112: rules-made, in no list of cards
    }

    public IEnumerable<CardDefinition> All => _byId.Values;
    /// <summary>E8a row 1: whether any card has or statically gives storied (702.195a); CheckStory also looks at effects now applying.</summary>
    internal bool AnyStoried => _anyStoried ??= _byId.Values.Any(d => d.Keywords?.Contains(Keywords.Storied) == true || d.GrantedKeywords?.Contains(Keywords.Storied) == true
        || d.Statics?.Any(x => x.Keyword == Keywords.Storied) == true);
    private bool? _anyStoried;
    /// <summary>E8a row 10: whether any card has an extraTrigger static (EffectHooks.ExtraTriggers).</summary>
    internal bool AnyExtraTrigger => _anyExtraTrigger ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == "extraTrigger") == true);
    private bool? _anyExtraTrigger;
    /// <summary>D104: whether any card has a noLegendRule static (LegendRule.Exempts).</summary>
    internal bool AnyNoLegendRule => _anyNoLegendRule ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == LegendRule.Node) == true);
    private bool? _anyNoLegendRule;
    /// <summary>D105: whether any card has, or gives, an "attacks and isn't blocked" trigger (UnblockedBy).</summary>
    internal bool AnyUnblockedTrigger => _anyUnblockedTrigger ??= _byId.Values.Any(d => d.Triggers?.Any(t => t.On(TriggerEvent.AttacksUnblocked)) == true || d.GrantedAbilities?.Any(g => g.Trigger?.On(TriggerEvent.AttacksUnblocked) == true) == true);
    private bool? _anyUnblockedTrigger;
    /// <summary>D108: whether any card of the game is a planeswalker (Planeswalkers.Is asks this first: no effect makes one, and a copy's model is a card of the game).</summary>
    internal bool AnyPlaneswalker => _anyPlaneswalker ??= _byId.Values.Any(d => d.IsPlaneswalker);
    private bool? _anyPlaneswalker;
    /// <summary>D109: whether any card of the game says "roll that many dice plus one and ignore the lowest" (RollDiceNow asks this first).</summary>
    internal bool AnyExtraDice => _anyExtraDice ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == WholeStatics.ExtraDice) == true);
    private bool? _anyExtraDice;
    /// <summary>D117: whether any card of the game says "attacks each combat if able" (asked for each creature as attackers are declared).</summary>
    internal bool AnyAttacksIfAble => _anyAttacksIfAble ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == AttackDuties.IfAble) == true);
    private bool? _anyAttacksIfAble;
    /// <summary>D118: whether any card of the game is a Saga (asked with every check of state-based actions).</summary>
    internal bool AnySaga => _anySaga ??= _byId.Values.Any(d => d.Triggers?.Any(t => t.Chapter > 0) == true);
    private bool? _anySaga;
    /// <summary>D119: whether any card of the game has a prepare spell (asked with every offer and every cast).</summary>
    internal bool AnyPrepare => _anyPrepare ??= _byId.Values.Any(d => d.PrepareId != null);
    private bool? _anyPrepare;
    /// <summary>D110: whether any card of the game lets a player look at the top card of their library, or cast from there (both are asked all the time).</summary>
    internal bool AnySeeTop => _anySeeTop ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == LibraryTop.See) == true);
    private bool? _anySeeTop;
    internal bool AnyCastFromTop => _anyCastFromTop ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == LibraryTop.Cast) == true);
    private bool? _anyCastFromTop;
    /// <summary>D113: whether any card of the game lets a player cast from their graveyard with a static (asked with every offer).</summary>
    internal bool AnyCastFromGraveyard => _anyCastFromGraveyard ??= _byId.Values.Any(d => d.RuleStatics?.Any(r => r.Node == GraveyardStatic.Node) == true);
    private bool? _anyCastFromGraveyard;
    /// <summary>D128: every switch above, worked out now: copies of one imagined game are played on several threads.</summary>
    internal void WorkOutSwitches() => _ = AnyStoried | AnyExtraTrigger | AnyNoLegendRule | AnyUnblockedTrigger | AnyPlaneswalker | AnyExtraDice | AnyAttacksIfAble | AnySaga | AnyPrepare | AnySeeTop | AnyCastFromTop | AnyCastFromGraveyard;
    public int Count => _byId.Count;

    /// <summary>D102: where a triggered ability is printed or granted, by identity; the card itself first, then any card (a copy, a grant). Null: made by a rule or an effect.</summary>
    internal TriggerRef? TriggerRefOf(TriggerDef t, string defId)
    {
        if (_byId.TryGetValue(defId, out var d) && d.Triggers is { } own) for (int i = 0; i < own.Count; i++) if (ReferenceEquals(own[i], t)) return new TriggerRef(d.Id, i);
        if (_triggerRefs == null)
        {
            var refs = new Dictionary<TriggerDef, TriggerRef>(ReferenceEqualityComparer.Instance);
            foreach (var c in _byId.Values)
            {
                for (int i = 0; i < (c.Triggers?.Count ?? 0); i++) refs.TryAdd(c.Triggers![i], new TriggerRef(c.Id, i));
                for (int i = 0; i < (c.GrantedAbilities?.Count ?? 0); i++) if (c.GrantedAbilities![i].Trigger is { } g) refs.TryAdd(g, new TriggerRef(c.Id, i, true));
            }
            _triggerRefs = refs; // built whole before it is shared: games on several threads use one database
        }
        return _triggerRefs.GetValueOrDefault(t);
    }
    private Dictionary<TriggerDef, TriggerRef>? _triggerRefs;

    public static CardDatabase FromJson(string json) => DslLoader.LoadFromJson(json);
}
