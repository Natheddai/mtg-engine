using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
// The player surface (docs/PLAYER_API.md, rulings f6a4b8c and f6653ff; DECISIONS D64). What a player program (a bot in mtg-play,
// later a UI) and the runner that hosts a game may call. A player program holds a PlayerSeat: its seat's view, its seat's
// pending request, a submit that only answers for that seat, and the facts of cards that seat may know. Everything here reads
// state and returns new immutable records: never stored in state, never logged (I2, I8 unaffected).

namespace MtgEngine;

/// <summary>The player surface's version (semantic: a removed or changed member is major, an added one minor). docs/PLAYER_API.md.</summary>
public static class PlayerApi
{
    public const string Version = "1.40.0"; // 1.40.0 (engine 0.3.91): LoopOption.Most and MostWhy. 1.39.0 (engine 0.3.90, D126): PlayerSeat.PreviewLoop; PriorityActionType.ProposeLoop with PriorityActionResponse.Loop and Times; LoopAnswerRequest and LoopAnswerResponse; PriorityActionRequest.MustAct. 1.38.0 (engine 0.3.89, D124): PermanentView.Mana; SeatView.ManaPool and MoreMana; StackItemView.HitsAllCreaturesOf and HitsAllPermanentsOf. 1.37.0 (engine 0.3.87, D121): StackItemView.Description of a triggered ability is a sentence that says what set it off; PlayerView.NoTargets and ChosenEffects; PlayerSeat.PublicChoices; ChooseWordRequest.DefinitionId; DiceRolledEvent.DefinitionId and SourceObjectId. 1.36.0 (engine 0.3.82, D119): PermanentView.Prepared; CardView.PreparedBy and PreparedByName; CardFactsView.PrepareId and PrepareTargetsRequired; events prepared, unprepared. 1.35.0 (engine 0.3.81, D118): SeatView.AttackTaxes; event attackTaxed. 1.34.0 (engine 0.3.80, D117): AttackerOption lists only what that creature may attack; MustAttack also for "attacks each combat if able"; event attackBarred. 1.33.0 (engine 0.3.79, D116): ChooseCopyTargetsRequest.Current and Original (new targets for a spell or ability itself, or a copy of an ability); events abilityCopied, targetsChanged; DiceRolledEvent.Added. 1.32.0 (engine 0.3.77, D112, D114): PlayerView.Monarch; AlternativeCostRequest kind `sneak`, AbilityCostChoiceRequest cost kind `return`. 1.31.0 (engine 0.3.76, D110): SelfView.LibraryTop; CardView.FaceDown and ExiledWith (a face-down card has no definition id for a seat that may not look at it); FreeCastOption.Land; LibraryLookRequest.FaceDown. 1.30.0 (engine 0.3.75, D109): PermanentView.Level (a Class). 1.29.0 (engine 0.3.74, D108): AbilityTargetsRequest.Min 0 for an activated ability ("up to one target"); ChooseObjectsRequest.Min, ForPlayer and Earlier; AttackablePlaneswalker.MaxAttackers; DeclareAttackersRequest.MustAttackTogether. 1.28.0 (engine 0.3.73, D107): planeswalkers: PermanentView.Loyalty, AttackingPlaneswalker and Text; CardFactsView.Loyalty and AbilityLoyalty; AvailableAction.LoyaltyChange; AttackerOption.Planeswalkers and MustAttackPlaneswalkers; AttackAssignment.PlaneswalkerId and AttackerInfo.PlaneswalkerId; CombatPreview.Planeswalkers. 1.27.0 (engine 0.3.72, D106): EntryChoiceRequest kind riot (options +1/+1 counter, haste); a creature with changeling lists the subtype "every creature type". 1.26.0 (engine 0.3.71, D105): AttackerOption.MustAttack and DeclareAttackersRequest.Suggested (goad); PermanentView.GoadedBy and NoCombatDamage. 1.25.0 (engine 0.3.69, D103): ChooseXRequest.SourceStackId ("you may pay {X}" as an ability resolves). 1.24.0 (engine 0.3.68, D102): TriggerOrderRequest.Items and ReplacementOrderRequest.Items; ChooseManaMixRequest; ChooseXRequest for "remove X counters". 1.23.0 (engine 0.3.67, D101): AlternativeCostOption kinds manaValue, overload and flashback, WhyNot and Tap; AbilityCostChoiceRequest kind tap; CastChoices.Way. 1.22.0 (engine 0.3.66, D100): FreeCastRequest; a cast's questions may come during a resolution, and cancelling them returns to it. 1.21.0 (engine 0.3.65, D99): CardView.Playable for exiled cards; PlayLand, CastSpell and CastAdventure can name a card in exile; EntryChoiceRequest kind `word`. 1.20.0 (engine 0.3.64, D98): EntryChoiceRequest kind `enchant`. 1.19.0 (engine 0.3.63, D97): ManaSourcesRequest.Convoke / SuggestedConvoke, ManaSourcesResponse.Convoke. 1.18.0 (engine 0.3.62, D96): ChooseXRequest, LibraryLookRequest.Groups / Least / Destinations (LibraryLookResponse.Destination), ChooseCopyTargetsRequest.Count, StackItemView.X / ManaValue, PlayerView.Revealed. 1.17.0 (engine 0.3.61, D95): ChooseModesRequest, GiftRequest, TargetSelectionRequest.Mode, ChooseCopyTargetsRequest.Mode, PlayerView.HexproofThisTurn, a stack description for a spell with modes or a gift. 1.16.0 (engine 0.3.60, D94): OptionalEffectRequest.Cost, asked of the player who may pay; WardCost is information, never part of a price. 1.15.0 (engine 0.3.59, D93): ManaPile.Kept. 1.14.0 (engine 0.3.58, D92): ProliferateRequest/ProliferateResponse; AbilityTargetsRequest.ForPlayer. 1.13.0 (engine 0.3.57, D91): AlternativeCostRequest/AlternativeCostResponse. 1.12.0 (engine 0.3.56, D90): LibraryLookRequest/LibraryLookResponse (look at the top N, 701.20e; that seat only), ChooseWordRequest/ChooseWordResponse (a colour or creature type chosen on resolution, 608.2d), ChooseObjectsRequest.Ordered (cards of the own hand onto the library, 401.4), SourceStackId on ManaSourcesRequest and AbilityManaPaymentRequest (a payment made on resolution, 118.12), PermanentView.Ward is what an opponent is charged; additive. 1.11.0 (engine 0.3.55, D89): SeatView.HasEnduringStory (702.195b; public; always in the JSON), AbilityCostChoiceRequest CostKind "sacrifice" asked once per permanent for "sacrifice N"; additive. 1.10.0 (engine 0.3.54, D88): PermanentView.Counters (its counters other than +1/+1, by name; public, 122.1; absent when none); additive. 1.9.0 (engine 0.3.50, ruling ENGINE-2026-12-19-batch6a-part4): ScryRequest/ScryResponse (scry N, 701.22a; the seat sees its own top cards only); additive. 1.8.0 (engine 0.3.49, D84): TargetSelectionRequest.Min/Max (any number of targets), AbilityCostChoiceRequest CostKind "sacrifice" (sacrifice another permanent), graveyard activations in Available; additive. 1.7.0 (engine 0.3.48, D83): AbilityCostChoiceRequest.SpellObjectId (a spell's additional discard cost), DiscardRequest.Reason (an effect's discard; null = cleanup), ChooseObjectsRequest/ChooseObjectsResponse (choose N permanents, not targeted); additive. 1.6.0 (engine 0.3.42, D76-D78): AttackCostRequest/AttackCostResponse and AttackerOption.AttackCosts, ChooseSourceRequest/ChooseSourceResponse, HybridAs "P" (Phyrexian: 2 life), DeclareBlockersRequest.Requirements/MustObey/Suggested, OptionalEffectRequest.ForPlayer, AbilityTargetsRequest.Min/Max; additive. 1.5.0 (engine 0.3.41, D67): PreviewCombat and PreviewBlocks (CombatProposal, CombatPreview, BlocksPreview, flags and named defaults), AvailableAction.IsManaAbility and TargetsRequired, CardFactsView.TargetsRequired, AdventureTargetsRequired and EntersTapped; additive. 1.4.0 (engine 0.3.40, D75): DecisionRequest.Cancelable and CancelResponse, ManaStep.Sacrifices and ManaSourceOption.Sacrifices, sacrifice sources in Affordable, ManaPlan and the sources step, the start and target refusals; flags never serialized; additive. 1.3.0 (engine 0.3.39, D74): AvailableAction.Sentence, AbilityTargetsRequest.Sentence, SearchLibraryRequest.Sentence, CardDefinitions on the search, arrange and assign requests, CardFactsView.Abilities; never serialized; additive. 1.2.0 (engine 0.3.38, ruling 41a321a, D71-D73): EntryChoiceRequest, tagged mana piles (ManaPool.Tagged, ManaPaymentResponse.FromPiles), hybrid halves (HybridAs), ManaChoiceRequest.Combinations, PermanentView.Chosen and .Transformed; additive. 1.1.1 (engine 0.3.37, ruling 6233943 §9 Q3): F3 (batch 1 review) and a trigger's chosen target of any controller or a player (AbilityTargetsRequest options, ward cost on TargetOption); additive. 1.1.0 (engine 0.3.34, ruling 84d2701): ManaSourcesRequest (601.2g), PLAYER_API.md §4a
}

/// <summary>Everything seat <see cref="Seat"/> may know now (PLAYER_API.md §2). No object id of a card in a hidden zone (any
/// library, another seat's hand) appears in it, and it does not change when those cards' identities change.</summary>
public sealed record PlayerView(
    int Seat, int TurnNumber, int ActivePlayer, TurnStep Step,
    int PriorityPlayer,
    GameStatusView Status,
    SelfView Self,
    ImmutableArray<SeatView> Seats,
    ImmutableArray<PermanentView> Battlefield,
    ImmutableArray<StackItemView> Stack,
    ImmutableArray<CardView> Exile)
{
    /// <summary>1.18.0 (D96; 701.20a): the cards a player has revealed and is choosing from right now; every seat sees them. Null when there are none.</summary>
    public ImmutableArray<RevealedCard>? Revealed { get; init; }
    /// <summary>1.32.0 (D112; 726.1): the seat that is the monarch, public; null while nobody is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Monarch { get; init; }
    /// <summary>1.37.0 (D121; 601.2c, 602.2b): while this seat is asked for an action: its spells and abilities with no legal target, each with the reason in plain words. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<NoTargetView>? NoTargets { get; init; }
    /// <summary>1.37.0 (D121; 608.2d): the effects still going on that depend on a colour or creature type chosen as they were made, public. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<ChosenEffectView>? ChosenEffects { get; init; }
}

public sealed record SelfView(ImmutableArray<CardView> Hand, ManaPool ManaPool, int LibrarySize, int MulligansTaken, bool HasKeptHand)
{
    /// <summary>1.31.0 (D110; 401.5): the top card of this seat's library while a permanent it controls lets it look (Mystic Forge); null otherwise, and while a payment is unfinished. Nobody else's view has it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CardView? LibraryTop { get; init; }
}

public sealed record SeatView(
    int Seat, string Name, int Life, int HandSize, int LibrarySize, bool HasLost, bool HasLeft,
    int PoisonCounters,
    ImmutableArray<CardView> Graveyard,
    ImmutableArray<CardView> CommandZone,
    ImmutableArray<CommanderDamageView> CommanderDamageTaken,
    ImmutableArray<CommanderCastView> CommanderCasts,
    bool HasEnduringStory = false, bool HexproofThisTurn = false)
{
    /// <summary>1.35.0 (D118; 508.1h): what each creature that attacks this player costs its controller because of a resolved effect ("until your next turn, creatures can't attack you unless
    /// ..."), one entry for each effect; all of them add up, and AttackCosts already has them. It is not about their planeswalkers. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<AttackTaxView>? AttackTaxes { get; init; }
    /// <summary>1.38.0 (D124; 106.4a): the seat's floating mana, public. Its Tagged piles are the restricted (Restricted) and the kept (Kept: not lost as steps end) mana. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ManaPool? ManaPool { get; init; }
    /// <summary>1.38.0 (D124): how much more mana its permanents could make now. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MoreManaView? MoreMana { get; init; }
}

/// <summary>1.35.0 (D118): one such effect: the cost for one attacking creature, and the seat whose next turn ends it.</summary>
public sealed record AttackTaxView(ManaCost Cost, int UntilTurnOf); // 1.17.0: 702.11c // 1.11.0 (D89; 702.195b): public information

public sealed record CardView(int ObjectId, string DefinitionId)
{
    /// <summary>1.36.0 (D119; 723.3): in exile, a copy of a prepare spell (no card): the prepared permanent it belongs to, whose controller may cast it, and that permanent's name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PreparedBy { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PreparedByName { get; init; }
    /// <summary>1.21.0 (D99): in exile, who may play this card and until when; null when nobody may. Public, as the card is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PlayableView? Playable { get; init; }
    /// <summary>1.31.0 (D110; 406.3): in exile face down. DefinitionId is "" for a seat that may not look at it. ExiledWith: the permanent that exiled it (its id stays when it has left).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FaceDown { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ExiledWith { get; init; }
}
/// <summary>1.21.0 (D99). Until: untilEndOfTurn | untilEndOfYourNextTurn | untilYourNextEndStep ("your" is <paramref name="Player"/>'s) | noLimit (a card its Adventure
/// exiled, 716.3d). SpellOnly: cast only, never played as a land or cast as an Adventure.</summary>
public sealed record PlayableView(int Player, string Until, bool SpellOnly);
public sealed record CommanderDamageView(int CommanderKey, string DefinitionId, int Amount);
public sealed record CommanderCastView(int CommanderKey, string DefinitionId, int Casts);

/// <summary>One permanent. AttackingPlayer: the player it is attacking (null if it is not an attacking creature); BlockingAttackers:
/// the attackers it blocks (empty if it is not blocking). Both from the combat declarations (508, 509), removed-from-combat excluded.</summary>
public sealed record PermanentView(
    int ObjectId, string DefinitionId, int Owner,
    int Controller,
    bool Tapped, bool SummoningSick,
    int Damage, bool IsToken, int PlusOneCounters,
    int? AttachedToObjectId, int? AttachedToPlayer,
    ImmutableArray<int> AttachedHere,
    ImmutableArray<string> Types, ImmutableArray<string> Subtypes, ImmutableArray<string> Colors,
    int? Power, int? Toughness,
    ImmutableArray<string> Keywords,
    ManaCost? WardCost,
    int? CommanderKey,
    int? AttackingPlayer,
    ImmutableArray<int> BlockingAttackers,
    // 1.2.0 (engine 0.3.38, D71/D73): the creature type or colour chosen as it entered (public, 614.1c), and whether it is
    // transformed (its back face up, 712.8). Left out of the JSON when unset, so 1.1.x readers see the same bytes.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Chosen = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Transformed = false,
    // 1.10.0 (D88): its counters other than +1/+1, by name (public, 122.1). Left out of the JSON when there are none.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<NamedCounter>? Counters = null,
    // 1.26.0 (D105): the players who goaded it and whose next turn hasn't begun (701.15a); whether it assigns no combat damage this turn (510.1a). Left out of the JSON when unset.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? GoadedBy = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool NoCombatDamage = false)
{
    /// <summary>1.28.0 (D107; 306.5c): a planeswalker's loyalty now, null for any other permanent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Loyalty { get; init; }
    /// <summary>1.38.0 (D124; 605.1a): what its mana abilities make, and whether one could be used now. Null: it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PermanentManaView? Mana { get; init; }
    /// <summary>1.30.0 (D109; 717.2b): a Class's level when it is above 1; null for level 1 and for every other permanent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Level { get; init; }
    /// <summary>1.36.0 (D119; 723.3): prepared, and then the object id of the waiting copy of its prepare spell in exile (its controller casts it with an ordinary CastSpell); null when it isn't prepared.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Prepared { get; init; }
    /// <summary>1.28.0 (D107; 508.1b): the planeswalker this attacking creature is attacking (AttackingPlayer is then its controller), or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? AttackingPlaneswalker { get; init; }
    /// <summary>1.28.0 (D107): this permanent's own text, when it differs from its card's: a token copy that isn't legendary (Helm of the Host). Null: the card's text holds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Text { get; init; }
}

public sealed record StackItemView(
    int StackId, StackItemKind Kind, string DefinitionId, int Controller,
    int? SourceObjectId,
    ImmutableArray<Target> Targets, bool IsCopy, bool AsAdventure,
    string? Description)
{
    /// <summary>1.18.0 (D96; 107.3a, 202.3e): the number chosen for {X}, null without one; and a spell's mana value on the stack, X counted.</summary>
    public int? X { get; init; }
    public int? ManaValue { get; init; }
    /// <summary>1.38.0 (D124): the seats all of whose creatures this would hit as written, their number or absence aside: destroy, exile, return or sacrifice them all, damage or a minus to each. "All
    /// artifacts" or "each attacking creature" is not all. Null: nobody's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? HitsAllCreaturesOf { get; init; }
    /// <summary>1.38.0 (D124): the same for all permanents; those seats are in HitsAllCreaturesOf too. Null: nobody's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int>? HitsAllPermanentsOf { get; init; }
}
/// <summary>1.18.0 (D96; 701.20a): a card a player is revealing now, to every seat.</summary>
public sealed record RevealedCard(int ObjectId, string DefinitionId, int Player);

/// <summary>The game's status for the runner and for every seat (§5). Winner: a seat, or null for a draw or no winner yet.
/// EndReason: once the game is over, the last PlayerLostEvent's reason, or "left" when the last loss was a PlayerLeftEvent.</summary>
public sealed record GameStatusView(int TurnNumber, int ActivePlayer, TurnStep Step, bool IsPreGame, bool IsGameOver, int? Winner, string? EndReason);

/// <summary>The runner's record check (§5): the log rebuilt and compared with the current state. FirstDifference names the first
/// differing top-level state field (a hint for a bug report, not part of the contract).</summary>
public sealed record ReplayResult(bool Equal, int Events, string? FirstDifference);

/// <summary>A card's printed facts (ruling f6653ff item 4). Text is the engine's own rendering (Describe), not promised word for word.</summary>
public sealed record CardFactsView(string DefinitionId, string Name, ManaCost? ManaCost, int ManaValue, ImmutableArray<string> Types,
    ImmutableArray<string> Subtypes, ImmutableArray<string> Colors, int? Power, int? Toughness, ImmutableArray<string> Keywords,
    string? AdventureId, string Text)
{
    /// <summary>1.36.0 (D119; 723.1): the definition of this card's prepare spell (null: none), and how many targets it needs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PrepareId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PrepareTargetsRequired { get; init; }
    /// <summary>1.3.0 (engine 0.3.39, D74): Abilities[i] is the sentence of the definition's printed activated ability i (CardDefinition
    /// .Activated, the AbilityIndex of an ActivateAbility entry). Granted abilities are not the definition's: AvailableAction.Sentence names them.</summary>
    public ImmutableArray<string> Abilities { get; init; } = ImmutableArray<string>.Empty;
    /// <summary>1.5.0 (engine 0.3.41, ask 2): how many targets casting this card's spell asks for (0 or 1).</summary>
    public int TargetsRequired { get; init; }
    /// <summary>1.5.0 (ask 2): how many targets casting its Adventure asks for; 0 when it has none.</summary>
    public int AdventureTargetsRequired { get; init; }
    /// <summary>1.5.0 (ask 4; 614.1c-d): true when the card always enters tapped: its card-level entersTapped flag, or a self
    /// entersBattlefield replacement enterTapped with no unless, reveal or while condition. False for a conditional one (a check
    /// land), whose application the engine decides as the card enters.</summary>
    public bool EntersTapped { get; init; }
    /// <summary>1.28.0 (D107; 306.5a): a planeswalker's printed loyalty, null for any other card.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Loyalty { get; init; }
    /// <summary>1.28.0 (D107; 606): the change of loyalty that activating Abilities[i] costs, null for an ability that isn't a loyalty ability; the list is null when none is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ImmutableArray<int?>? AbilityLoyalty { get; init; }
}

/// <summary>What a player program holds (ruling f6653ff item 1): one seat's view, that seat's pending request, a submit that
/// answers only for that seat, and the facts of cards that seat may know. Made by <see cref="GameEngine.Seat"/>.</summary>
public sealed class PlayerSeat
{
    private readonly GameEngine _engine;
    internal PlayerSeat(GameEngine engine, int seat) { _engine = engine; Seat = seat; }

    /// <summary>The seat this handle plays.</summary>
    public int Seat { get; }

    /// <summary>Everything this seat may know now.</summary>
    public PlayerView View() => _engine.ViewFor(Seat);

    /// <summary>The pending request if it is addressed to this seat, else null.</summary>
    public DecisionRequest? Pending() => _engine.PendingFor(Seat);

    /// <summary>Answer this seat's pending request. A response whose PlayerIndex is not this seat is rejected, whatever it says.</summary>
    public SubmitResult Submit(DecisionResponse response)
    {
        if (response.PlayerIndex != Seat)
            return SubmitResult.Fail($"This handle plays seat {Seat}; the response is for seat {response.PlayerIndex}.");
        if (_engine.PendingFor(Seat) == null)
            return SubmitResult.Fail($"No decision is pending for seat {Seat}.");
        return _engine.SubmitDecision(response);
    }

    /// <summary>The printed facts of <paramref name="definitionId"/> if this seat may know that card (it is in this seat's own
    /// decklist, or appears in its current view or pending request), else null (the same null for an unknown id).</summary>
    public CardFactsView? CardFacts(string definitionId) => _engine.CardFactsFor(Seat, definitionId);

    /// <summary>1.37.0 (D121): the choices and rolls every player may know (modes, X, colours, creature types, words, dice; what was hidden is never among them), oldest first, whose Seq is
    /// above <paramref name="after"/>. A page keeps the last Seq it has shown and asks for what came later. The same for every seat.</summary>
    public ImmutableArray<PublicChoice> PublicChoices(int after = -1) => _engine.PublicChoicesAfter(after);

    /// <summary>1.5.0 (D67, I24): what would happen if this combat were fought, as this seat may know it. Plays the fight out on a
    /// private copy in which nobody casts or activates anything and the cards this seat can't see are placeholders; every choice
    /// made for a player is named in Choices. The game is not changed. Allowed while a priority, declare attackers or declare
    /// blockers request is pending, for any seat's combat (the run passes turns to reach it, named in Flags).</summary>
    public CombatPreview PreviewCombat(CombatProposal proposal) => _engine.PreviewCombatFor(Seat, proposal);

    /// <summary>1.5.0: for these attacks, which creatures each defending seat could block each attacker with, and how many
    /// blockers each attacker needs (2 for menace, 702.111b). The game is not changed.</summary>
    public BlocksPreview PreviewBlocks(int attackingSeat, ImmutableArray<AttackAssignment> attacks) => _engine.PreviewBlocksFor(Seat, attackingSeat, attacks);

    /// <summary>1.39.0 (D126; 733.2a): what this player has just done that can be done again and again from here, and what one round of it does. Tried out on a private copy, as this seat may know the
    /// game; the game is not changed. To repeat one: a PriorityActionResponse with Action ProposeLoop, Loop and Times.</summary>
    public LoopsPreview PreviewLoop() => _engine.PreviewLoopFor(Seat);
}

public sealed partial class GameEngine
{
    /// <summary>A handle for seat <paramref name="seat"/>: the only object a player program is given (PLAYER_API.md §0).</summary>
    public PlayerSeat Seat(int seat)
    {
        if (seat < 0 || seat >= State.Players.Length) throw new ArgumentOutOfRangeException(nameof(seat));
        return new PlayerSeat(this, seat);
    }

    /// <summary>Runner-only: the pending request if it is addressed to <paramref name="seat"/>, else null (finding A-1).</summary>
    public DecisionRequest? PendingFor(int seat) => Pending != null && (Pending.PlayerIndex == seat
        || ((TestViewAblation & ViewAblation.SearchToOtherSeats) != 0 && Pending is SearchLibraryRequest)) ? Pending : null;

    /// <summary>Runner-only: the game's status.</summary>
    public GameStatusView Status
    {
        get
        {
            string? why = null;
            if (State.IsGameOver)
                for (int i = _log.Count - 1; i >= 0; i--)
                {
                    if (_log[i] is PlayerLostEvent pl) { why = pl.Reason; break; }
                    if (_log[i] is PlayerLeftEvent) { why = "left"; break; }
                }
            return new GameStatusView(State.TurnNumber, State.ActivePlayer, State.Step, State.Status == GameStatus.PreGameMulligan,
                State.IsGameOver, State.Winner, why);
        }
    }

    /// <summary>Runner-only: rebuild the state from the log and compare it with the current state (read-only).</summary>
    public ReplayResult VerifyReplay()
    {
        var rebuilt = RebuildFromLog(_log);
        if (GameSerialization.StatesEqual(State, rebuilt)) return new ReplayResult(true, _log.Count, null);
        string? first = null;
        using (var a = JsonDocument.Parse(GameSerialization.SnapshotToJson(State)))
        using (var b = JsonDocument.Parse(GameSerialization.SnapshotToJson(rebuilt)))
        {
            var bp = b.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetRawText());
            foreach (var p in a.RootElement.EnumerateObject())
                if (!bp.TryGetValue(p.Name, out var bv) || bv != p.Value.GetRawText()) { first = p.Name; break; }
            first ??= bp.Keys.FirstOrDefault(k => !a.RootElement.TryGetProperty(k, out _));
        }
        return new ReplayResult(false, _log.Count, first);
    }

    /// <summary>Runner-only: everything <paramref name="seat"/> may know now (§2).</summary>
    public PlayerView ViewFor(int seat)
    {
        if (seat < 0 || seat >= State.Players.Length) throw new ArgumentOutOfRangeException(nameof(seat));
        var s = State;
        var me = s.Players[seat];
        CardView Card(int id) => new(id, s.Objects.TryGetValue(id, out var o) ? o.DefinitionId : "");
        var self = new SelfView(me.Hand.Select(Card).ToImmutableArray(), me.Mana, me.Library.Length, me.MulligansTaken, me.HasKeptMulligan) { LibraryTop = TopSeenBy(seat) is int top ? Card(top) : null };

        var board = ManaFacts(); var (mana, more) = (board.Each, board.More);
        var seats = s.Players.Select(p => new SeatView(p.Index, p.Name, p.Life, p.Hand.Length, p.Library.Length, p.HasLost, p.HasLeft,
            p.PoisonCounters,
            p.Graveyard.Select(Card).ToImmutableArray(),
            s.Command.Where(id => s.Objects.TryGetValue(id, out var co) && co.OwnerIndex == p.Index).Select(Card).ToImmutableArray(),
            (p.CommanderDamage ?? ImmutableList<CommanderDamageTaken>.Empty).OrderBy(c => c.Key)
                .Select(c => new CommanderDamageView(c.Key, CommanderDefId(c.Key), c.Amount)).ToImmutableArray(),
            (p.CommanderCasts ?? ImmutableList<CommanderCount>.Empty).OrderBy(c => c.Key)
                .Select(c => new CommanderCastView(c.Key, CommanderDefId(c.Key), c.Casts)).ToImmutableArray(), p.HasEnduringStory, p.HexproofThisTurn) { AttackTaxes = p.AttackTaxes?.Select(t => new AttackTaxView(ManaCost.Parse(t.Cost), t.UntilTurnOf)).ToImmutableArray(), ManaPool = p.Mana.ExactTotal == 0 ? null : p.Mana, MoreMana = more[p.Index] }).ToImmutableArray();

        if ((TestViewAblation & ViewAblation.LeakOpponentHandDef) != 0)
        {
            // TEST-ONLY (the non-interference test's ablation): one opponent hand card's definition id enters the view.
            var opp = s.Players.FirstOrDefault(p => p.Index != seat && p.Hand.Length > 0);
            if (opp != null) seats = seats.SetItem(opp.Index, seats[opp.Index] with { Name = seats[opp.Index].Name + "|" + s.Objects[opp.Hand[0]].DefinitionId });
        }

        var bf = BattlefieldView(s, mana);
        var lines = StackLines(seat);
        var reach = s.Stack.ToDictionary(it => it.StackId, HitsAllOf);
        var stack = s.Stack.Select(it => new StackItemView(it.StackId, it.Kind, it.DefinitionId, it.ControllerIndex,
            IsPublicObject(it.SourceObjectId) ? it.SourceObjectId : null, it.Targets,
            it.Kind == StackItemKind.Spell && s.Objects.TryGetValue(it.SourceObjectId, out var so) && so.IsCopy,
            it.Kind == StackItemKind.Spell && s.Objects.TryGetValue(it.SourceObjectId, out var sa) && sa.AsAdventure,
            lines[it.StackId]) { X = it.Choices?.X, ManaValue = it.Kind == StackItemKind.Spell && Cards.TryGet(it.DefinitionId, out var vd) && vd != null ? Costs.ManaValueOnStack(vd, it.Choices?.X) : null, HitsAllCreaturesOf = reach[it.StackId].Creatures, HitsAllPermanentsOf = reach[it.StackId].Permanents }).ToImmutableArray();
        CardView Exiled(int id) => Cards.AnyPrepare && Prepared.Of(id, s) is { } prepared ? Card(id) with { PreparedBy = prepared.Id, PreparedByName = EffectHooks.TryEffectiveDef(prepared, s, Cards, out var pdef) ? pdef!.Name : prepared.DefinitionId } : HiddenLink(id) is { } face ? (MayLook(face, seat) ? Card(id) : new CardView(id, "")) with { FaceDown = true, ExiledWith = face.SourceObjectId } // D110 (406.3)
            : s.PlayPermissions?.FirstOrDefault(p => p.ObjectId == id && !p.FromGraveyard) is { } p
            ? Card(id) with { Playable = new PlayableView(p.Player, p.UntilEndOfTurn ? PlayFromExile.ThisTurn : p.Until ?? "noLimit", !p.Play) } : Card(id); // 1.21.0
        var exile = s.Exile.Select(Exiled).ToImmutableArray();
        return new PlayerView(seat, s.TurnNumber, s.ActivePlayer, s.Step, s.PriorityPlayer, Status, self, seats, bf, stack, exile)
        {
            Monarch = s.Monarch,
            NoTargets = NoTargetsFor(seat),
            ChosenEffects = ChosenEffects(),
            Revealed = Pending is LibraryLookRequest { Groups: not null } rl ? rl.Cards.Select(id => new RevealedCard(id, s.Objects[id].DefinitionId, rl.PlayerIndex)).ToImmutableArray() : null,
        };
    }

    /// <summary>TEST-ONLY: a copy of this engine (its own log list; every other engine-memory field is immutable or shared, so a
    /// fork is used only at a top-level request and only by tests), with <paramref name="state"/> in place of the state when given.
    /// The non-interference test forks with hidden cards permuted; the affordability test follows plans on a fork.</summary>
    internal GameEngine TestFork(GameState? state = null)
    {
        var e = (GameEngine)MemberwiseClone();
        e._log = new List<GameEvent>(_log); e._marks = new List<LoopMark>(_marks);
        if (state != null) e.State = state;
        return e;
    }

    /// <summary>TEST-ONLY ablations of the player surface (each shown failing in PlayerSurfaceTests). Never set by engine code.</summary>
    [Flags] internal enum ViewAblation { None = 0, LeakOpponentHandDef = 1, NamedHiddenRejection = 2, CardFactsForAnyLoaded = 4, PlanDropsStep = 8, SearchToOtherSeats = 16, AdventureTargetsFromCard = 32, EntersTappedFlagOnly = 64 }
    internal static ViewAblation TestViewAblation { get; set; }

    /// <summary>A commander card's definition id by its key (903.3: which cards are commanders is public), or "" if none is found.</summary>
    private string CommanderDefId(int key)
        => State.Objects.Values.Where(o => o.CommanderKey == key).OrderBy(o => o.Id).Select(o => o.DefinitionId).FirstOrDefault() ?? "";

    /// <summary>Whether object <paramref name="id"/> is in a public zone (battlefield, stack, a graveyard, exile unless it is face down there, the command zone).</summary>
    private bool IsPublicObject(int id)
        => State.Objects.TryGetValue(id, out var o) && o.Zone is Zone.Battlefield or Zone.Stack or Zone.Graveyard or Zone.Exile or Zone.Command && !(o.Zone == Zone.Exile && HiddenLink(id) != null);

    /// <summary>Whether seat <paramref name="seat"/> may see object <paramref name="id"/>: it is in a public zone or in that seat's own
    /// hand, or an effect lets it look (D110: the top card of its library, a card face down in exile). Every other id (another seat's hand, any library, no such object) is hidden to it (ruling f6653ff item 2). The one answer, read everywhere.</summary>
    internal bool VisibleTo(int seat, int id)
        => IsPublicObject(id) || (seat >= 0 && seat < State.Players.Length && State.Players[seat].Hand.Contains(id))
            || SeesAsTop(seat, id) || HiddenLink(id) is { } face && MayLook(face, seat);

    private string? StackDescription(StackItem it)
    {
        if (it.Kind == StackItemKind.TriggeredAbility) return TestInternalTriggerNames ? it.TriggerName : Cards.TryGet(it.DefinitionId, out var td) && td != null ? $"A triggered ability of {td.Name}." : null; // 1.37.0: a line of its own (TriggerLine) unless the log doesn't have it
        if (it.Kind == StackItemKind.ActivatedAbility) // 0.3.36: granted ones too; 0.3.39 (D74): the sentence a player reads
            return Cards.TryGet(it.DefinitionId, out var d) && d != null && AbilityOfItem(it, d) is { } ab ? Describe.ActivatedSentence(d, ab, Cards) + (it.Choices?.X is int ax ? $" X = {ax}." : "") : null; // 107.3a: X is public
        if (it.Choices != null) return Cards.TryGet(it.DefinitionId, out var sd) && sd != null ? Describe.AsChosen(sd, it.Choices, Cards) : null; // 700.2f: public (1.17.0)
        return null;
    }

    /// <summary>0.3.39 (D74): the sentence of a queued trigger's target request: "Choose the target for Frodo, Determined Hero: Whenever …".
    /// The trigger is found on its source's definition, printed or granted, by its effect and target selector.</summary>
    private string TriggerTargetSentence(QueuedTrigger q)
    {
        string name = Cards.TryGet(q.DefinitionId, out var d) && d != null ? d.Name : q.TriggerName;
        if (d == null) return $"Choose the target for {name}.";
        var item = TriggerItem(q.Controller, q); // 1.37.0: what set it off comes first, as on the stack
        string set = item.Cause is { } cause ? cause + ". " : "";
        if (q.Ability != null && TriggerOf(q).Trigger != null) return ForTarget(item.SourceName, set + item.Text);
        TriggerDef? t = (d.Triggers ?? new List<TriggerDef>()).FirstOrDefault(x => x.TargetSpec == q.TargetSpec && x.Effect == q.Effect && x.Chapter == q.Chapter);
        if (t != null) return ForTarget(name, set + Describe.TriggerText(d, t, Cards));
        // 0.3.42 (§10; 603.12): a reflexive trigger's target: the sentence of the ability it came from.
        if ((d.Triggers ?? new List<TriggerDef>()).FirstOrDefault(x => x.Pump?.ReflexiveTargetSpec is string rs && rs == q.TargetSpec) is { } rt)
            return $"Choose the target for {name}'s reflexive trigger: {set}{Describe.TriggerText(d, rt, Cards)}";
        // 0.3.42 (N2, review 2381390): a granted trigger's wording comes from the grant on its own source object (the granting card
        // that gives it now), not the first card in the database with an equal trigger; the database scan stays only for a source
        // that has left the battlefield.
        if (State.Objects.TryGetValue(q.SourceObjectId, out var so))
            foreach (var (g, _, _) in EffectHooks.GrantedAbilitiesOf(so, State, Cards))
                if (g.Trigger is { } gt && gt.TargetSpec == q.TargetSpec && gt.Effect == q.Effect)
                    return ForTarget(name, set + Describe.TriggerText(d with { Name = name }, gt, Cards));
        foreach (var g in Cards.All.Where(c => c.GrantedAbilities != null).SelectMany(c => c.GrantedAbilities!))
            if (g.Trigger is { } gt && gt.TargetSpec == q.TargetSpec && gt.Effect == q.Effect)
                return ForTarget(name, set + Describe.TriggerText(d with { Name = name }, gt, Cards));
        return item.Text.Length > 0 && item.Text != q.TriggerName ? ForTarget(name, set + item.Text) : $"Choose the target for {name}."; // "when you do" (603.12): the line it has on the stack
    }
    /// <summary>The source is named once: in front, or by the sentence when that begins with it.</summary>
    private static string ForTarget(string name, string sentence)
        => sentence.StartsWith(name, StringComparison.Ordinal) ? $"Choose the target. {sentence}" : $"Choose the target for {name}: {sentence}";

    /// <summary>Every permanent, in battlefield order. D122: the tokens of a group are the same but for their ids, so one view is made for all of them.</summary>
    private ImmutableArray<PermanentView> BattlefieldView(GameState s, Dictionary<int, PermanentManaView> mana)
    {
        if (TokenGroups.Of(s) == null) return s.Battlefield.Where(id => s.Objects.ContainsKey(id)).Select(id => PermanentViewOf(s.Objects[id], mana)).ToImmutableArray();
        var all = ImmutableArray.CreateBuilder<PermanentView>(s.Battlefield.Length);
        foreach (var g in TokenGroups.Each(s)) { var v = PermanentViewOf(g.Rep, mana); foreach (int id in g) all.Add(id == v.ObjectId ? v : v with { ObjectId = id }); }
        all.Sort(static (a, b) => a.ObjectId.CompareTo(b.ObjectId)); // a grouped board is in id order
        return all.ToImmutable();
    }

    private PermanentView PermanentViewOf(GameObject o, Dictionary<int, PermanentManaView> mana)
    {
        var s = State;
        var (types, subtypes) = EffectHooks.DerivedTypes(o, s, Cards);
        bool creature = types.Contains("Creature");
        int? p = null, t = null;
        if (creature) { var pt = EffectHooks.LayeredPT(o, s, Cards); p = pt.power; t = pt.toughness; }
        var host = EffectHooks.HostOf(o, s);
        int? hostPlayer = null; // the engine attaches only to permanents (AttachObject); I20: AttachedTo is read only by HostOf
        var here = TokenGroups.MayBeOn(o.Id, s).Where(id => id != o.Id && s.Objects.TryGetValue(id, out var a) && EffectHooks.HostOf(a, s)?.Id == o.Id).ToImmutableArray();
        int? attacking = null, attackedWalker = null;
        var blocking = ImmutableArray<int>.Empty;
        if (s.Combat is { } c && !c.RemovedFromCombat.Contains(o.Id))
        {
            var atk = TokenGroups.AttackerIn(c, o.Id) is { RemovedFromCombat: false } declared ? declared : null;
            if (atk != null) (attacking, attackedWalker) = (atk.DefenderPlayerIndex, atk.PlaneswalkerId != null ? AttackedNow(atk).Planeswalker : null);
            blocking = TokenGroups.BlockedBy(c, o.Id).ToImmutableArray();
        }
        bool sick = creature && IsSummoningSick(o);
        return new PermanentView(o.Id, o.DefinitionId, o.OwnerIndex, EffectHooks.DerivedController(o, s, Cards), o.Tapped, sick,
            o.Damage, o.IsToken, o.PlusOneCounters, host?.Id, hostPlayer, here,
            types.ToImmutableArray(), subtypes.ToImmutableArray(), EffectHooks.EffectiveColors(o, s, Cards).ToImmutableArray(), p, t,
            EffectHooks.EffectiveKeywords(o, s, Cards).OrderBy(k => k, StringComparer.Ordinal).ToImmutableArray(),
            EffectHooks.WardPayment(o, s, Cards), o.CommanderKey, attacking, blocking, o.ChosenType ?? o.ChosenColor ?? o.ChosenWord, o.Transformed, NamedCounters.Visible(o),
            o.GoadedBy == 0 ? null : Goad.Players(o.GoadedBy), o.NoCombatDamageTurn != 0 && o.NoCombatDamageTurn == s.TurnNumber)
        { Loyalty = types.Contains(Planeswalkers.Type) ? Planeswalkers.LoyaltyOf(o) : null, AttackingPlaneswalker = attackedWalker, Text = OwnTextOf(o), Level = o.ClassLevel > 1 ? o.ClassLevel : null, Prepared = o.Prepared != 0 ? o.Prepared : null, Mana = mana.GetValueOrDefault(o.Id) }; // 0.3.38: the face that is up is public (712.8)
    }

    // ------------------------------------------------------------------ card facts (ruling f6653ff item 4)
    /// <summary>The printed facts of a definition seat <paramref name="seat"/> may know, else null.</summary>
    internal CardFactsView? CardFactsFor(int seat, string definitionId)
    {
        if (seat < 0 || seat >= State.Players.Length || string.IsNullOrEmpty(definitionId)) return null;
        if (!Cards.TryGet(definitionId, out var def) || def == null) return null;
        if ((TestViewAblation & ViewAblation.CardFactsForAnyLoaded) == 0 && !KnownDefinitions(seat).Contains(definitionId)) return null;
        var types = (def.Types ?? new List<string>()).ToImmutableArray(); // 0.3.33: no Kind fallback
        return new CardFactsView(def.Id, def.Name, def.Cost, def.Cost?.Total ?? 0, types, (def.Subtypes ?? new List<string>()).ToImmutableArray(),
            (def.Colors ?? new List<string>()).ToImmutableArray(), def.Power, def.Toughness,
            (def.Keywords ?? new List<string>()).ToImmutableArray(), def.AdventureId, Describe.Card(def, Cards))
            {
                Abilities = (def.Activated ?? new List<ActivatedDef>()).Select(a => Describe.ActivatedSentence(def, a, Cards)).ToImmutableArray(),
                TargetsRequired = def.TargetsRequired,
                AdventureTargetsRequired = def.AdventureId is string aid && Cards.TryGet(aid, out var adv) && adv != null ? adv.TargetsRequired : 0,
                PrepareId = def.PrepareId, PrepareTargetsRequired = def.PrepareId is string pid && Cards.TryGet(pid, out var pre) && pre != null ? pre.TargetsRequired : 0, // D119
                EntersTapped = AlwaysEntersTapped(def),
                Loyalty = def.Loyalty,
                AbilityLoyalty = def.Activated?.Any(a => a.Costs.Loyalty != null) == true ? def.Activated.Select(a => a.Costs.Loyalty).ToImmutableArray() : null,
            };
    }

    /// <summary>0.3.41 (ask 4): the card always enters tapped (614.1c-d). The TEST-ONLY ablation reads only the card-level flag.</summary>
    internal bool AlwaysEntersTapped(CardDefinition def)
        => def.EntersTapped || ((TestViewAblation & ViewAblation.EntersTappedFlagOnly) == 0 && (def.Replacements ?? new List<ReplacementDef>()).Any(r =>
            r.ReplacesEvent == DslVocabulary.EntryEvent && r.Scope == "self" && r.InsteadNode == "enterTapped" && r.Unless == null
            && r.RevealCard == null && r.Duration == "indefinite" && r.WhileControlsDef == null && !r.WhileRequiresCommander && r.WhileTurn == null));

    /// <summary>The definitions seat <paramref name="seat"/> may know: its own decklist and commanders, everything in its current view,
    /// and everything its pending request names (with each named card's Adventure and an Adventure's card, 716.2c: one card).</summary>
    internal HashSet<string> KnownDefinitions(int seat)
    {
        // The same while the state, the pending request, the seat and _paying (TopSeenBy) are: a player program asks for card after card of one view.
        if (_known is { } k && k.Seat == seat && ReferenceEquals(k.State, State) && ReferenceEquals(k.Pending, Pending) && k.Paying == _paying && !TestKnownNotKept) return k.Ids;
        var ids = KnownDefinitionsNow(seat);
        _known = new KnownIds(State, Pending, seat, _paying, ids);
        return ids;
    }
    private sealed record KnownIds(GameState State, DecisionRequest? Pending, int Seat, bool Paying, HashSet<string> Ids);
    private KnownIds? _known;
    /// <summary>TEST-ONLY: the known definitions are collected on every question.</summary>
    internal static bool TestKnownNotKept { get; set; }

    /// <summary>Collected from the state, not from a built view (which works out every permanent); LayerReadMemoTests holds it against the view.</summary>
    internal HashSet<string> KnownDefinitionsNow(int seat)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        if (_log.Count > 0 && _log[0] is GameCreatedEvent gc)
        {
            if (seat < gc.Decklists.Count) known.UnionWith(gc.Decklists[seat]);
            if (gc.CommandZone is { } cz && seat < cz.Count) known.UnionWith(cz[seat]);
            if (gc.Commanders is { } cm && seat < cm.Count && cm[seat] is string c1) known.Add(c1);
            if (gc.Partners is { } pt && seat < pt.Count && pt[seat] is string p1) known.Add(p1);
        }
        var s = State;
        void Card(int id) { if (s.Objects.TryGetValue(id, out var o)) known.Add(o.DefinitionId); }
        foreach (int id in s.Players[seat].Hand) Card(id);
        if (TopSeenBy(seat) is int top) Card(top); // D110
        foreach (var p in s.Players)
        {
            foreach (int id in p.Graveyard) Card(id);
            foreach (var d in p.CommanderDamage ?? ImmutableList<CommanderDamageTaken>.Empty) known.Add(CommanderDefId(d.Key));
            foreach (var c in p.CommanderCasts ?? ImmutableList<CommanderCount>.Empty) known.Add(CommanderDefId(c.Key));
        }
        foreach (int id in s.Command) Card(id);
        foreach (int id in s.Battlefield) Card(id);
        foreach (var it in s.Stack) known.Add(it.DefinitionId);
        foreach (int id in s.Exile) if (HiddenLink(id) is not { } face || MayLook(face, seat)) Card(id); // D110 (406.3)
        if (PendingFor(seat) is { } req) known.UnionWith(RequestDefinitions(req));
        foreach (var id in known.ToList())
            if (Cards.TryGet(id, out var d) && d != null)
            {
                if (d.AdventureId != null) known.Add(d.AdventureId);
                if (d.AdventureOf != null) known.Add(d.AdventureOf);
                if (d.PrepareId != null) known.Add(d.PrepareId); // D119
                if (d.PrepareOf != null) known.Add(d.PrepareOf);
            }
        known.Remove("");
        return known;
    }

    /// <summary>Definitions a request shows its seat: the ones it names, and those of the cards it lists by id (own hand, own search).</summary>
    internal IEnumerable<string> RequestDefinitions(DecisionRequest req)
    {
        IEnumerable<int> ids = req switch
        {
            MulliganRequest m => m.HandCardIds,
            BottomCardsRequest b => b.HandCardIds,
            DiscardRequest d => d.HandCardIds,
            SearchLibraryRequest sl => sl.Cards,
            ArrangeLibraryTopRequest al => al.Cards,
            AssignFoundCardsRequest af => af.Cards,
            CommanderZoneChoiceRequest cz => new[] { cz.ObjectId },
            AbilityCostChoiceRequest ac => ac.Options.SelectMany(o => o),
            ChooseObjectsRequest co => co.Options, // 0.3.48 (D83): what this seat chooses among: permanents on the battlefield (public), or, when Ordered, its own hand (W5: to that seat only)
            ProliferateRequest pl => pl.Permanents, // E9b (701.34a): permanents on the battlefield (public)
            LibraryLookRequest ll => ll.Cards, // E8b (701.20e, W5): the top of the seat's own library, to that seat only
            FreeCastRequest fc => fc.Options.Select(o => o.CardObjectId), // D100: the seat's own hand, to that seat only; D110: or a face-down card it may look at
            ScryRequest sc => sc.Cards, // 0.3.50 (701.22a): the top of the seat's own library, to that seat only
            _ => Array.Empty<int>(),
        };
        foreach (var id in ids) if (State.Objects.TryGetValue(id, out var o)) yield return o.DefinitionId;
        switch (req)
        {
            case PriorityActionRequest pr: foreach (var a in pr.Available) yield return a.DefinitionId; break;
            case TargetSelectionRequest ts: yield return ts.DefinitionId; break;
            case FreeCastRequest fc: foreach (var o in fc.Options) yield return o.DefinitionId; break; // an Adventure half too
            case ChooseCopyTargetsRequest cc: yield return cc.CopiedDefinitionId; break;
            case ManaPaymentRequest mp: yield return mp.DefinitionId; break;
            case EntryChoiceRequest ec: // 1.2.0 (D71): the entering card, and the cards a reveal, copy or enchant choice lists (own hand, battlefield)
                yield return ec.DefinitionId;
                foreach (var opt in ec.Options)
                    if (int.TryParse(opt, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int oid)
                        && State.Objects.TryGetValue(oid, out var oo)) yield return oo.DefinitionId;
                break;
        }
    }
}
