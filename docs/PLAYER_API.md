# Player surface (`PlayerApi` 1.44.0)

Status: **built in engine 0.3.32** (rulings f6a4b8c and f6653ff; DECISIONS D64). This file is the surface's documentation
and ships in `dist/engine-player-<engine version>/`. Step 1 (the walkthrough, `f6653ff`) was approved with the additions of
ruling f6653ff, written in below; the surface stays 1.0.0 because nothing had shipped. **1.1.0 (engine 0.3.34, ruling 84d2701,
D68):** mana abilities while paying, `ManaSourcesRequest`/`ManaSourcesResponse` (§4a); additive. **1.1.1 (engine 0.3.37, ruling
6233943 §9 Q3, D70):** an untargeted activation may tap mana sources while paying (F3, 601.2g; engine 0.3.36), and a triggered
ability's `AbilityTargetsRequest` may offer a player or a permanent of any controller; a warded option carries its `WardCost`
(information only since 1.16.0); additive. **1.2.0 (engine 0.3.38,
ruling 41a321a, D71-D73):** `EntryChoiceRequest` (a choice made as a permanent enters: reveal, copy, creature type, color);
tagged mana (`ManaPool.Tagged` piles of `ManaPile`, `ManaPaymentResponse.FromPiles`); hybrid costs (`ManaAllocation.HybridAs`,
`ManaAllocation.ByRule`, `ManaPaymentResponse.HybridAs`); `ManaChoiceRequest.Combinations`; `PermanentView.Chosen` and
`PermanentView.Transformed`. Every new member is serialised only when set, so 1.1.1 records read the same; additive.
**Play impact:** a 1.1.1 program still plays every game that has no batch 3 card. A game with one can send it an
`EntryChoiceRequest` (unknown to it), a pool with tagged piles or a hybrid allocation; `mtg-play` stays pinned at engine 0.3.37
until it re-pins to 0.3.38 and answers these. **1.3.0 (engine 0.3.39, ruling 72e517c-card-text, review 191d33b, D74):**
sentences for people (`AvailableAction.Sentence`, `AbilityTargetsRequest.Sentence`, `SearchLibraryRequest.Sentence`,
`CardFactsView.Abilities`) and the searcher's card names (`CardDefinitions` on the search, arrange and assign requests);
none of them is serialized, so 0.3.38 records and logs read the same; additive. **1.4.0 (engine 0.3.40, ruling
d4d8d32-treasure-cancel, review 0848ff3, D75):** a mana ability that taps and/or sacrifices its source (a Treasure) is a planned
source (§4), sacrificed last and marked `Sacrifices` on `ManaStep` and `ManaSourceOption`; a cast or activation nothing can
pay for is refused at its start, and a target that makes a cast unpayable is refused at the target prompt (§4a);
`DecisionRequest.Cancelable` and `CancelResponse` back out of a cast or activation (§4b). The flags are never serialized;
`CancelResponse` is a logged response, so a 1.3.0 program reads every log that has none; additive. **1.5.0 (engine 0.3.41,
rulings combat-preview and credit-rules, review bb8ae06, D67):** the combat preview, `PlayerSeat.PreviewCombat` and
`PlayerSeat.PreviewBlocks` (§4c), which never change the game (I24); `AvailableAction.IsManaAbility` and `TargetsRequired`,
`CardFactsView.TargetsRequired`, `AdventureTargetsRequired` and `EntersTapped` (§1); none of them goes into a log, so 1.4.0
records and logs read the same; additive. The engine now enforces every "can't be blocked except by N or more" minimum (menace:
2) when blocks are declared (802.4b; D7 retired), so a program that declared one blocker for a menace attacker now gets a
rejection naming the minimum; `PreviewBlocks` says the minimum. **1.6.0 (engine 0.3.42, ruling ENGINE-2026-12-17-batch4, review
3e69875, D76-D78):** new requests a seat must answer: `AttackCostRequest` (§4d), `ChooseSourceRequest` (§4d); new fields
`AttackerOption.AttackCosts`, `DeclareBlockersRequest.Requirements`, `.MustObey` and `.Suggested`, `OptionalEffectRequest.ForPlayer`,
`AbilityTargetsRequest.Min` and `.Max`, `DecisionLoggedEvent.Note`; the `HybridAs` value `"P"` (a Phyrexian half paid with 2
life); events `CastProhibitedEvent`, `ExtraPhaseAddedEvent` (and a second `DeclareAttackersRequest` in the same turn),
`AttackerAddedEvent`, `BlockRequirementCreatedEvent`, `PlayPermissionGrantedEvent`/`PlayPermissionEndedEvent` (a card cast from a
graveyard: `TargetType.Card`). New requests and fields are additive; a 1.5.0 program that never meets the batch 4 cards sees no
difference. A damage spell's sentence now names its card ("Bolt deals three damage to any target"), as card text does.
**1.7.0 (engine 0.3.48, ruling ENGINE-2026-12-18-batch6a-part2, D83):** a new request, `ChooseObjectsRequest` (§4e), and two
fields: `AbilityCostChoiceRequest.SpellObjectId` (a spell's discard cost, §4e) and `DiscardRequest.Reason` (an effect's discard).
An activation's `AbilityTargetsRequest` now lists every legal target; one the seat can't pay for is refused when chosen (O-50).
Additive; a 1.6.0 program that never meets these cards sees no difference.
**1.8.0 (engine 0.3.49, ruling ENGINE-2026-12-18-batch6a-part3, D84):** `TargetSelectionRequest.Min` and `.Max` (§4f), the
`AbilityCostChoiceRequest` `CostKind` "sacrifice" (§4f), and activations of a card in your graveyard in `Available`
(`CardObjectId` = the graveyard card). Additive; a 1.7.0 program that never meets these cards sees no difference.
**1.9.0 (engine 0.3.50, ruling ENGINE-2026-12-19-batch6a-part4, D85):** a new request, `ScryRequest` (§4g), answered with a
`ScryResponse`. Additive; a 1.8.0 program that never meets a scry card sees no difference, but Play must answer it at its next
re-pin (P5: an unanswered or illegal answer is the agent's bug).
**1.10.0 (engine 0.3.54, ruling ENGINE-2026-12-23-e7b-chosen-type-counts, D88):** `PermanentView.Counters`: the permanent's counters
other than +1/+1, each a `NamedCounter` (`Name`, `Count`), ordered by name; null, and left out of the JSON, when it has none. Counters are
public (122.1). No new request. Additive.
**1.11.0 (engine 0.3.55, ruling ENGINE-2026-12-23-e8a-storied-statics, D89):** `SeatView.HasEnduringStory`: this player has an enduring
story (702.195b), public, kept for the rest of the game. No new request; a cost "sacrifice five Treasures" asks the `AbilityCostChoiceRequest`
with `CostKind` "sacrifice" again until all are chosen (§4f). Additive.
**1.12.0 (engine 0.3.56, ruling ENGINE-2026-12-23-e8b-library-payment-colour, D90):** two new requests, `LibraryLookRequest` (answer
`LibraryLookResponse`) and `ChooseWordRequest` (answer `ChooseWordResponse`); `ChooseObjectsRequest.Ordered`; `SourceStackId` on
`ManaSourcesRequest` and `AbilityManaPaymentRequest` (a payment made as an effect resolves); all in §4h. `PermanentView.Ward` is now what an
opponent is charged: a ward that triggers an additional time (Bifur, 603.2d) shows twice its cost (1.11.0 showed the printed cost). Additive;
Play must answer the new requests at its next re-pin (P5).
**1.13.0 (engine 0.3.57, ruling ENGINE-2026-12-23-e9a-equip-casting-costs, D91):** one new request, `AlternativeCostRequest` (answer
`AlternativeCostResponse`), §4i. Additive; Play must answer it at its next re-pin (P5).
**1.14.0 (engine 0.3.58, ruling ENGINE-2026-12-23-e9b-triggers-mass-effects, D92):** one new request, `ProliferateRequest` (answer
`ProliferateResponse`), and `AbilityTargetsRequest.ForPlayer`; both in §4j. A `ChooseObjectsRequest` for a sacrifice may now go to a player
who doesn't control the resolving ability. Additive; Play must answer them at its next re-pin (P5).
**1.15.0 (engine 0.3.59, ruling ENGINE-2026-12-23-e10-mana-dice-counts, D93):** no new request. `ManaPile.Kept`: this mana isn't lost as
steps and phases end, until the turn ends. A mana ability may now roll a die as it is used, also while paying (Vexing Puzzlebox); planning and
previews never roll. `ManaChoiceRequest.Amount` can be a counted number, and an `AttackCostRequest` can ask for mana per enchantment. Additive.
**1.16.0 (engine 0.3.60, ruling ENGINE-2026-12-24-ward-trigger, D94):** ward is a triggered ability. No new request; a new question: `OptionalEffectRequest.Cost`, "pay
this, or the effect happens", §4k. **It goes to a player who doesn't control the ability**: for ward, whoever controls the spell or ability that targeted the
creature. `WardCost` is information, never part of a price: every legal target is offered, whatever the seat can pay. Additive; Play must answer it at its next re-pin (P5).
**1.17.0 (engine 0.3.61, ruling ENGINE-2026-12-24-modes-cast-choices, D95):** two new requests, `ChooseModesRequest` (answer `ChooseModesResponse`) and `GiftRequest`
(answer `GiftResponse`); `TargetSelectionRequest.Mode` and `ChooseCopyTargetsRequest.Mode`; `SeatView.HexproofThisTurn`; `StackItemView.Description` of a spell or ability with
chosen modes or a promised gift says what was chosen. All in §4l. Additive; Play must answer both at its next re-pin (P5).
**1.18.0 (engine 0.3.62, ruling ENGINE-2026-12-24-x-costs, D96):** one new request, `ChooseXRequest` (answer `ChooseXResponse`); `LibraryLookRequest.Groups`, `Least` and `Destinations`
with `LibraryLookResponse.Destination`; `ChooseCopyTargetsRequest.Count`; `StackItemView.X` and `ManaValue`; `PlayerView.Revealed`. All in §4m. Additive; Play must answer all three at its next re-pin (P5).
**Sentences vs log text:** `Sentence` is what a player reads. `Purpose` and every `Description` string are **log text**:
they are written into the log as they were at 0.3.38 and keep those bytes; a program shows `Sentence`, not them. A request
read back from a log has `Sentence` null and `CardDefinitions` empty (never serialized). `StackItemView.Description` is
for display and uses the same sentence as the menu. **Since 1.37.0** (§4zf) a triggered ability's is a sentence too, and the
`Description` of a target, "you may" or ordering question holds plain words only, so showing one by mistake does no harm.

**Who it is for:** a *player program* (a bot in `mtg-play`, or later a UI) that plays one seat, and the *runner* that
hosts a game and hands each seat its handle. The engine cannot stop code in the same process from using reflection, so
"hidden" here means that **a player program that uses only this surface cannot see what its seat may not know**. It is
protection against accidental cheating, not against hostile code.

## 0. Trust model in one paragraph
The **runner** owns the `GameEngine`. It gives each player program only a **`PlayerSeat`** (`GameEngine.Seat(int)`): that
seat's view, the pending request when (and only when) it is addressed to that seat, a submit that answers only for that
seat, and the facts of cards that seat may know. Everything else on `GameEngine` is **runner-only**: `ViewFor`,
`PendingFor` and `SubmitDecision` take any seat number (so a program holding the engine with a wrong number would see
another seat's hand), `Log` carries hidden information (I8), and `Pending` may be addressed to another seat (finding A-1).
The seed is runner-only too (section 8).

## 1. What is the surface
`PlayerApi.Version` (`public static class PlayerApi { public const string Version = "1.0.0"; }`) is in the DLL. Semantic
versioning: removing or changing a member listed here is a **major** bump, adding one is **minor**, and a fix that leaves
every listed member's shape and meaning unchanged is a **patch**. Only the members listed below are on the surface.

**Setting up a game (runner)**
| Member | Meaning | Why |
|---|---|---|
| `CardDatabase.FromJson(string)`, `DslLoader.LoadFromJson(string)` | Load card definitions (same result; the first calls the second). | Every game needs a database. |
| `NewGameOptions` (`PlayerCount`, `Decklists`, `Seed`, `PlayerNames`, `CommandZone`, `StartingLife`, `Cards`; `CommanderDefIds`/`PartnerDefIds` **deprecated**, name mode, O-24) | The game's inputs. Decklists are definition ids, library order before the opening shuffle. | One shape for every game. |
| `GameEngine.NewGame(NewGameOptions)` | Creates the game and runs it to the first decision. | |
| `GameEngine.Seat(int seat) → PlayerSeat` | The handle a player program is given. | The only thing a program holds (§0). |
| `GameEngine.LeavePlayer(int seat)` | A player concedes or leaves (104.3a, 800.4a). | The runner needs a timeout/concede path. |

**Playing a seat (player program, through `PlayerSeat`)**
| Member | Meaning | Why |
|---|---|---|
| `PlayerSeat.Seat` | The seat number this handle plays. | |
| `PlayerSeat.View() → PlayerView` | Everything this seat may know now (section 2). | Replaces reading `State`. |
| `PlayerSeat.Pending() → DecisionRequest?` | The pending request if it is for this seat, else `null`. | Fix for A-1. |
| `PlayerSeat.Submit(DecisionResponse) → SubmitResult` | Answer this seat's request. A response whose `PlayerIndex` is not this seat is rejected, whatever it says; so is any response while no request is pending for this seat. | `SubmitDecision` checks only the seat the response claims. |
| `PlayerSeat.CardFacts(string definitionId) → CardFactsView?` | A card's printed facts, only for cards this seat may know (section 2a). | Bots need costs, types and P/T of what they see. |
| `PlayerSeat.PublicChoices(int after = -1)` (1.37.0) | The choices and rolls every player may know, oldest first (§4zf). | So a page can say what was chosen. |
| every `DecisionRequest` / `DecisionResponse` record in `Decisions.cs`, and the records they carry (`AvailableAction`, `ManaStep`, `TargetOption`, `Target`, `ManaAllocation`, `AttackerOption`, `AttackerInfo`, `BlockerOption`, `AttackAssignment`, `BlockAssignment`) | The decision protocol: each request lists every legal answer; the program picks one. | Already shaped for this. |
| `AvailableAction.Payable`, `.Affordable`, `.ManaPlan`; `ManaStep` | Section 4. | So no program re-derives costs. |
| `AvailableAction.IsManaAbility`, `.TargetsRequired` (1.5.0, never serialized) | Whether the entry is a mana ability by the engine's own test (605.1a); how many targets its next target request asks for (0 or 1 today; a cost question, §4i, or X, §4m, may come first). | So a bot needn't guess either from the card. |
| `CardFactsView.TargetsRequired`, `.AdventureTargetsRequired`, `.EntersTapped` (1.5.0) | Targets of the card's spell and of its Adventure; true when it always enters tapped (a conditional one is false: the engine decides as it enters). | Planning a turn. |
| `PlayerSeat.PreviewCombat`, `.PreviewBlocks` (1.5.0) | Section 4c. | So a bot can weigh attacks and blocks with the engine's own rules. |
| `PlayerView` and the records it carries; `CardFactsView`; `GameStatusView` | Sections 2, 2a, 5. | |
| `SubmitResult`, `Rejection` | The answer's outcome (I15: rejected, never thrown). | |
| the value types those records use: `TurnStep`, `PriorityActionType`, `TargetType`, `Zone`, `StackItemKind`, `ManaColor`, `ManaCost`, `ManaPool` (fields, `Total`, `CanPay`, `ForColor`) | | |
| JSON: the `$type` discriminators on requests and responses | A program in another language can use the same protocol over JSON. | |

**JSON and the new fields:** `Payable`, `Affordable` and `ManaPlan` are `[JsonIgnore]`, so a program that uses the JSON
protocol from another language does not see them (a later minor version can add a JSON form). A request read back from a
log has the defaults (`true`, `true`, empty).

**Runner-only (on the surface, never given to a player program)**
| Member | Meaning | Why runner-only |
|---|---|---|
| `GameEngine.ViewFor(int seat) → PlayerView` | Seat `seat`'s view (what `PlayerSeat.View` returns). | Takes any seat number. |
| `GameEngine.PendingFor(int seat) → DecisionRequest?` | The pending request if it is for `seat`, else `null`. | Takes any seat number. |
| `GameEngine.SubmitDecision(DecisionResponse) → SubmitResult` | Answer the pending request, whoever it is for. | Checks only the seat the response claims. |
| `GameEngine.Status → GameStatusView` | Section 5. | (Every seat also gets it in its view.) |
| `GameEngine.VerifyReplay() → ReplayResult` | Section 5. | Rebuilds from the log. |
| `GameEngine.Log` | Every event (I8): every card drawn, every shuffle's result, the RNG state. | Hidden information. |
| `GameEngine.Pending` | The pending request whoever it is for. | Finding A-1. |

**Slated for removal (on the surface in 1.x, removed in 2.0.0):** `OrderBlockersRequest`/`OrderBlockersResponse`. They
model the damage-assignment order that the current CR 510.1c–d removed (O-2). A program must answer it (any order is legal)
but should not build anything on it. When O-2 is done, a divided-damage request replaces it: a major version.

**Everything else that is public is engine-internal** and may change without a version bump: all `GameEvent` records,
`GameState` and its records (`PlayerState`, `GameObject`, `StackItem`, …), `CardDefinition` and the DSL types, `Costs`,
`EffectHooks`, `GameSerialization`, `ReplacementEngine`, `Selectors`, `Describe`, the checkers, `GameEngine.Cards`, and
`GameEngine.RebuildFromLog`. Section 6 lists what was made internal. `DecisionRequest.Kind` (a string) is engine-internal;
use the record type or `$type`.

## 2. `PlayerView`
An immutable snapshot built on demand from current state by one function, `GameEngine.ViewFor` (never stored in state,
never logged: I2, I8 unaffected). It reads characteristics only through the layer functions (I10, I21): derived types,
colours, keywords, P/T, controller (I23). All lists are in a fixed order (zone order; battlefield, exile and the stack in
state order; commander entries by key), so the same state always gives the same view.

```csharp
public sealed record PlayerView(
    int Seat, int TurnNumber, int ActivePlayer, TurnStep Step,
    int PriorityPlayer,                 // -1 when no one holds priority (during resolution, pre-game)
    GameStatusView Status,              // section 5
    SelfView Self,
    ImmutableArray<SeatView> Seats,     // every seat in seating order, this one included (public facts only)
    ImmutableArray<PermanentView> Battlefield,
    ImmutableArray<StackItemView> Stack,          // index 0 = bottom, last = top (as GameState)
    ImmutableArray<CardView> Exile);              // see "Exile" below

public sealed record SelfView(
    ImmutableArray<CardView> Hand,      // own hand: object id + definition id of each card, hand order
    ManaPool ManaPool, int LibrarySize, int MulligansTaken, bool HasKeptHand);

public sealed record SeatView(
    int Seat, string Name, int Life, int HandSize, int LibrarySize, bool HasLost, bool HasLeft,
    int PoisonCounters,
    ImmutableArray<CardView> Graveyard,           // graveyard order, index 0 = bottom
    ImmutableArray<CardView> CommandZone,         // objects in the command zone this seat owns
    ImmutableArray<CommanderDamageView> CommanderDamageTaken,   // 903.10a: combat damage dealt to this seat by each commander
    ImmutableArray<CommanderCastView> CommanderCasts,           // 903.8: casts from the command zone (the tax is 2 per cast)
    bool HasEnduringStory = false)                              // 1.11.0: 702.195b
{ ManaPool? ManaPool; MoreManaView? MoreMana; }                 // 1.38.0, §4zg

public sealed record CardView(int ObjectId, string DefinitionId);
public sealed record CommanderDamageView(int CommanderKey, string DefinitionId, int Amount);
public sealed record CommanderCastView(int CommanderKey, string DefinitionId, int Casts);

public sealed record PermanentView(
    int ObjectId, string DefinitionId, int Owner,
    int Controller,                      // the derived controller (I23)
    bool Tapped, bool SummoningSick,     // SummoningSick: 302.6, as the engine decides it for attacks and {T} costs (creatures only)
    int Damage, bool IsToken, int PlusOneCounters,
    int? AttachedToObjectId, int? AttachedToPlayer,    // 301.5c / 701.3; null when not attached (stale hosts read as null);
                                         // AttachedToPlayer is always null in 1.0: the engine attaches only to permanents
    ImmutableArray<int> AttachedHere,                   // objects attached to this one
    // derived characteristics, from the layer pass (613):
    ImmutableArray<string> Types, ImmutableArray<string> Subtypes, ImmutableArray<string> Colors,
    int? Power, int? Toughness,          // null unless it is a creature now
    ImmutableArray<string> Keywords,     // effective keywords after layer 6 (abilities removed → empty), ordinal order
    ManaCost? WardCost,                  // 702.21: what ward will ask an opponent's spell or ability for as it resolves, all instances added up (information, no part of a price); null = no ward
    int? CommanderKey,                   // set on a commander card (903.3), command-zone mode
    int? AttackingPlayer,                // the player it is attacking (508.1); null if it is not attacking
    ImmutableArray<int> BlockingAttackers, // the attackers it blocks (509.1); empty if it is not blocking
    string? Chosen = null,               // 1.2.0: the creature type or color chosen as it entered (614.12a); null = none
    bool Transformed = false)            // 1.2.0: its back face is up (712.8); public
{ PermanentManaView? Mana; }             // 1.38.0, §4zg

public sealed record StackItemView(
    int StackId, StackItemKind Kind, string DefinitionId, int Controller,
    int? SourceObjectId,                 // the source if it is still a public object; null if it left to a hidden zone
    ImmutableArray<Target> Targets, bool IsCopy, bool AsAdventure,
    string? Description)                 // the ability's sentence, a triggered one's with what set it off (§4zf); null for a spell without modes, X or a gift
{ int? X; int? ManaValue; }              // 1.18.0, §4m; 1.38.0, §4zg: HitsAllCreaturesOf, HitsAllPermanentsOf
```

Field notes, in Magic terms:
- **Own seat**: the hand is the only place a view shows cards in a hidden zone. Library size, not contents. "Counters"
  on a player: the engine has poison counters only (no card gives the first one yet; proliferate adds more, and ten lose the game, 704.5c); other player counters are later
  vocabulary.
- **Other seats**: hand size and library size only. Never an id.
- **Command zone** (903.1, a public zone): per owner. **Commander damage and casts**: shown for every seat (public,
  903.10a, 903.8); the definition id is the commander card's (which cards are commanders is public, 903.3).
- **Battlefield**: every permanent, every seat. `Keywords` carries keyword names (since 0.3.97 also `cant_attack`, `cant_block` and
  `cant_be_blocked` while a rule on a group covers the permanent, like "creatures without flying can't block this turn"); v1 carries one keyword parameter,
  `WardCost`, because that is the one a program needs to judge a cast (section 4). Other parameters are a later minor.
  **Combat**: `AttackingPlayer` and `BlockingAttackers` come from the declarations; a creature removed from combat shows
  neither.
- **Stack**: every item. `SourceObjectId` is null if the object with that id is no longer in a public zone. Today a
  stack item keeps its source's old id (a new object gets a new id, 400.7), so the id never names a hidden card; the null
  rule is a guard for future changes.
- **Graveyards**: public, ordered. **Exile**: the engine has no face-down cards, so every exiled card is face up and
  listed. The first slice that adds a face-down card must filter it here (the obligation in `ARCHITECTURE.md`), and the
  non-interference test then needs a face-down case.
- **Revealed information** (a card revealed by a search with `reveal`, `CardsRevealedEvent`): **not in v1's view.** A
  later minor version adds it (with `EventsFor`, section 3).
- **Not in v1**: queued triggers (not yet on the stack), continuous and replacement effects as entries, play permissions
  from a graveyard (they show up as `CastSpell` actions in the priority request). Those from exile are in the view since 1.21.0 (§4p).

**The invariant:** no object id of a card in a hidden zone (any library; another seat's hand) appears anywhere in
`ViewFor(seat)`, and the view does not change when the identities of the cards in those zones change. The
non-interference test is the proof (section 10).

## 2a. `CardFactsView CardFacts(string definitionId)`
```csharp
public sealed record CardFactsView(string DefinitionId, string Name, ManaCost? ManaCost, int ManaValue,
    ImmutableArray<string> Types, ImmutableArray<string> Subtypes, ImmutableArray<string> Colors, int? Power, int? Toughness,
    ImmutableArray<string> Keywords, string? AdventureId, string Text)
{
    public ImmutableArray<string> Abilities { get; init; }   // 1.3.0: Abilities[i] = the sentence of printed activated ability i
}
```
`Abilities` (1.3.0) is indexed like `CardDefinition.Activated`, which is the `AbilityIndex` of an `ActivateAbility` entry on
a permanent or hand card of that definition. It covers printed abilities only; a granted ability (an Equipment's "equipped
creature has …") is not the definition's: its menu entry's `AvailableAction.Sentence` names it.
The **printed** facts of a definition (`Text` = the engine's own sentence, from `Describe`; not promised word for word).
It answers **only** for definitions in that seat's own decklist (and commanders), or that appear in its current view or
its pending request (a named definition, or the card behind an id the request lists: its own hand, its own search), with
each such card's Adventure and an Adventure's card (716.2c: one card). For everything else, an unknown id included, it
gives the same `null`. Why: answering for any loaded definition would tell a bot whether a card is in someone's deck (the
runner loads exactly the decks in play), which breaks the section 2 invariant. Read-only, never logged.

## 3. `ViewEvent`s: deferred to a later minor version
v1 does **not** ship `EventsFor(int seat, int sinceIndex)`. Reasons: classifying the engine's ~70 event types by who may
see what (draws, searches, reveals, shuffles, 616.1 facts) is its own audited slice, and a bot can play from `PlayerView`
plus its own requests. When it comes it is additive (1.x). Until then, a program that wants history keeps its own views.
**Reveals (1.2.0, open item O-46):** a card revealed as a cost of entering ("you may reveal a Mountain card from your hand",
701.20a) is public for that moment, but no view shows it to the other seats: it is in a hidden zone before and after, and
`PlayerView` shows only current state. The reveal is in the log (`CardRevealedEvent`). The same holds for a card taken from the top of a library (1.12.0; `CardsRevealedEvent`). Showing it to opponents is part of
these deferred view events.

## 4. `Payable`, `Affordable`, `ManaPlan`
```csharp
public sealed record AvailableAction(PriorityActionType Type, int CardObjectId, string DefinitionId, int AbilityIndex = 0)
{
    [JsonIgnore] public bool Payable { get; init; } = true;
    [JsonIgnore] public bool Affordable { get; init; } = true;
    [JsonIgnore] public ImmutableArray<ManaStep> ManaPlan { get; init; } = ImmutableArray<ManaStep>.Empty;
    [JsonIgnore] public string? Sentence { get; init; }   // 1.3.0: set on every ActivateAbility entry, printed or granted
}
public sealed record ManaStep(PriorityActionType Type, int ObjectId, int AbilityIndex, ManaColor? Choice)
{   [JsonIgnore] public bool Sacrifices { get; init; } }   // 1.4.0: this step sacrifices its source
```
None of them is serialized: requests are logged inside `DecisionLoggedEvent`, and these fields never reach the log.

**`Payable`**, against the seat's **current mana pool** (`ManaPool.CanPay`), with the engine's own totals (`Costs`):
| Action | `Payable` = |
|---|---|
| `Pass`, `PlayLand`, `ActivateManaAbility` | true (plain mana abilities have no mana cost) |
| `CastSpell` | `Costs.CastTotal(…)` is payable: printed cost, cost modifiers, the commander tax from the command zone (903.8). **Untargeted.** |
| `CastAdventure` | `Costs.SpellTotal(…, the Adventure's definition, no targets)` is payable. |
| `ActivateAbility` | its untargeted total (`Costs.AbilityTotal`), or for a targeted ability some target's total, is payable (ward is never in it). |

**`Affordable`** (ruling f6653ff item 3): the total `Payable` uses can be paid by the pool plus a plan of the seat's mana
sources:
- **Which sources count:** every mana ability the engine offers that seat in this request (605.1a), of **both kinds**:
  `ActivateManaAbility` (plain lands, intrinsic land mana) and `ActivateAbility` whose ability is a mana ability (Sol
  Ring, Arcane Signet, Command Tower, Commander's Sphere, Hedron Archive, Clifftop Retreat, The Autonomous Furnace, The
  Hunter Maze in the four decks). **Only abilities whose costs are {T} and/or "sacrifice this"** (1.4.0: a Treasure; total cost zero after modifiers; no
  other sacrifice, life, discard, counters or mana) and whose every effect adds mana (not optional), with at most one colour
  choice. So Mossfire Valley ({1}, {T}) is never in a plan, and a source with no commander identity makes nothing. A
  source that makes two mana counts as two. Each object is used at most once (one {T}), with any one of its abilities
  and any colour choice it allows.
- **Restricted sources** (0.3.85; 106.6, 601.2g): a source whose mana has a spending restriction is in the plan and in `ManaSourcesRequest.Options` only for a spell or ability its mana may pay for, and never for a cost paid as something resolves or to attack. Still not planned: a source that makes a fixed list or a free mix of mana (Crucible of the Spirit Dragon's storage counters), one whose ability has a mana or other cost, and one whose mana effects have different restrictions.
- **The plan rule:** sources that don't sacrifice come before those that do (1.4.0), then those with restricted mana first (0.3.85, so a source that pays for anything is left over), then within each: sources are ordered single-colour sources first (every way of using it makes the same one colour),
  then the rest, ascending object id within each. Start from every source; going from the last source back to the first,
  leave a source out when the rest still pays. Then, in that order, give each kept source its first usable way (ability
  index order, then colours in the order the ability lists them; WUBRG for an identity) that still lets the rest pay.
  The test of "pays" is exact (the coloured part is a matching, decided by Hall's condition; generic needs only the count).
- `ManaPlan` is that plan when `Affordable && !Payable`; otherwise it is empty. A program submits each step in order
  (an `ActivateManaAbility` or `ActivateAbility` priority action naming `ObjectId`/`AbilityIndex`; when the ability asks
  a `ManaChoiceRequest`, it answers with the option equal to `Choice`), then the action.
- **Activations that need mana first** are offered too, the way casts are: in the priority request with `Payable = false`,
  `Affordable = true` and a `ManaPlan`. An untargeted one qualifies when a plan pays its total; a targeted one when a plan
  pays the total for at least one legal target, and its plan is the one for the first such target in option order. The
  plan never uses the ability's own source if the ability taps, untaps or sacrifices it. One that no plan pays is not
  offered. One submitted before its plan is paid is paid while paying (§4a): the engine asks a `ManaSourcesRequest` after
  its targets (0.3.36: untargeted activations too, finding F3). 1.4.0: one that no choice of those sources pays is refused at
  its start with the §4a message, on offer or not; nothing is staged or logged.

What none of this promises:
- **A plan staying valid after another action changes the board** (a step can trigger something, a land can leave).
- **Ward.** A spell or ability that targets an opponent's permanent with ward is put on the stack like any other; ward then triggers and,
  as it resolves, asks the caster to pay (§4k). If they can't or don't, the spell or ability is countered and what it cost stays paid. The
  information to judge it is on the view (`PermanentView.WardCost`) and on the target request (`TargetOption.WardCost`): keep that much back.
- **Other target-dependent costs on casts.** If the pool cannot pay the total with the chosen targets, the engine refuses them. An activation's target options are those the pool plus the seat's sources pay for (§4a).
- Non-mana costs and timing are already conditions of being offered.

## 4a. Mana abilities while paying (1.1.0: `ManaSourcesRequest`, CR 601.2c, 601.2g, 605.3a)
```csharp
public sealed record ManaSourceOption(int ObjectId, PriorityActionType Type, int AbilityIndex, ManaColor? Choice, ManaPool Produced);
public sealed record ManaSourcesRequest(int RequestId, int PlayerIndex, ManaCost Cost, ManaPool Pool, ImmutableArray<ManaSourceOption> Options,
    ImmutableArray<int> Suggested, int? HandCardId, int? SourceObjectId, int? AbilityIndex);
public sealed record ManaSourcesResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Chosen);
```
- **An activation's target options** (`AbilityTargetsRequest`) are the legal targets whose total the pool
  **plus the seat's {T}-only mana sources** (the sources of §4) pays, not the pool alone. `Payable`, `Affordable` and
  `ManaPlan` on the priority action keep their §4 meaning (pool alone for `Payable`). Declared approximation D68: the full
  rule offers every legal target (601.2c) and reverses an unpayable announcement (734); an activation's target no source
  can pay for is still left out (an open item now that cancel exists, D75), and a mana ability with any other cost (Mossfire Valley's {1}) is never used while
  paying: float its mana first.
- **When it is asked:** after targets and cost choices, once the total is locked (601.2f), **only when the pool cannot pay
  it** and some choice of sources can (601.2g). A cast (`HandCardId` set) or an activation (`SourceObjectId`,
  `AbilityIndex` set). **No request is asked when the pool already pays** (except for a spell with convoke or improvise, §4n), so a program that floats mana first (every
  `ManaPlan` follower) never sees one. 1.4.0: a cast or activation whose shortfall no source covers never gets here. It is
  refused at its start, nothing staged or logged and the priority request still pending, with one message such as `Can't cast
  Blade Test: it costs {1}{W}, your pool is empty, and you have no untapped mana source the engine can use. If you have another
  way to make mana, make it first.` A cast target whose total (a target-dependent cost) can't be paid is refused
  at the target prompt with `Can't cast <name> targeting <targets>: …`; the prompt stays open. A spell that a target-dependent
  reduction could make cheaper is not refused at its start; its chosen target is checked instead. The engine never leaves a
  payment request pending that its projected pool can't pay (checked in `FuzzTests.ValidateState`).
- **Options:** every way of using each source the seat could activate at priority now (same legality: untapped,
  controlled, 302.6, 602.5b), in §4's source order, then ability index, then colour; `Choice` is the colour picked for
  an ability that asks one (so no `ManaChoiceRequest` follows). An activation's own source is never an option when the
  ability taps, untaps or sacrifices it. `Suggested`: the §4 plan rule's plan for `Cost`, as option indices. 1.4.0:
  `Sacrifices` (not serialized) marks an option that sacrifices its source.
- **Answer:** option indices, at most one per object; `Pool` plus what they make must pay `Cost` (extra mana is allowed and
  stays in the pool, 106.4). Otherwise a rejection, nothing logged, the request stays. Then the allocation step
  (`ManaPaymentRequest`/`AbilityManaPaymentRequest`, its pool the projected one) as before.
- **Log order at commit:** the announcement (an activation's item on the stack, 602.2a), then each chosen source's own
  facts in option order (`ObjectTappedEvent` + `ManaAddedEvent`; an activated mana ability also logs
  `ManaAbilityActivatedEvent` first), then the payment (`ManaPoolSetEvent`). A cast logs the sources before its payment and
  move to the stack, as its existing order is. No new event type. 1.4.0: a sacrificing source logs
  `ManaAbilityActivatedEvent`, `ObjectTappedEvent` if it taps, its move to the graveyard (the sacrifice, routed like every
  zone change; a token then ceases to exist, 704.5d), then its `ManaAddedEvent` (what it adds is fixed before the sacrifice). A trigger the sacrifice causes goes on the
  stack when a player next receives priority, above the spell (603.3).
- **Hidden information:** the options are the seat's own permanents; no ids are taken from the caller except option indices.

## 4b. Cancel (1.4.0: `Cancelable`, `CancelResponse`; CR 734.1, D75)
```csharp
// on DecisionRequest:  [JsonIgnore] public bool Cancelable { get; init; }
public sealed record CancelResponse(int RequestId, int PlayerIndex) : DecisionResponse(RequestId, PlayerIndex);
```
- **Cancelable** (true only while a cast or activation is staged and nothing of it is committed): `TargetSelectionRequest`
  (a cast), `ManaSourcesRequest`, `ManaPaymentRequest` (a cast), `AbilityTargetsRequest` of an activation (`TriggerId` null),
  `AbilityCostChoiceRequest`, `AbilityManaPaymentRequest`. Not cancelable: `ManaChoiceRequest` (asked while a mana ability
  resolves), a trigger's targets, anything asked during resolution, combat declarations or a 616.1 pause, and
  `PriorityActionRequest` (pass instead). `Cancelable` is never serialized: false on a request read back from a log.
- **Answer** `CancelResponse` to a cancelable request: the staged cast or activation and its staged sources are dropped, the
  game state is unchanged, and the same player gets a fresh priority request. The answer is logged (I8); replay gives the
  same state. Mana floated before the start stays in the pool. To any other request it is a rejection, never an exception.
- Backing out of a cast that could be completed is not a CR action; it is a declared digital-play choice (D75), allowed only
  while nothing is committed, so it is 734.1's result with nothing to reverse.

## 4c. Combat preview (1.5.0: `PreviewCombat`, `PreviewBlocks`; D67, I24)
```csharp
public CombatPreview PreviewCombat(CombatProposal proposal);                       // on PlayerSeat
public BlocksPreview PreviewBlocks(int attackingSeat, ImmutableArray<AttackAssignment> attacks);
public sealed record CombatProposal(int AttackingSeat, ImmutableArray<AttackAssignment> Attacks,
    ImmutableArray<BlockAssignment> Blocks, ImmutableArray<BlockerOrderProposal> Orders);
public sealed record CombatPreview(bool Legal, string? Rejection, int TurnsAdvanced, ImmutableArray<CreatureOutcome> Creatures,
    ImmutableArray<PlayerOutcome> Players, ImmutableArray<PreviewChoice> Choices, ImmutableArray<PreviewFlag> Flags, bool Complete);
```
- **What it answers:** "if these creatures attack and those block, what happens?" The engine copies the game into a private
  sandbox engine and plays the combat through its own code from the attacks on: attack triggers, blocks (509.1), bushido and
  other block triggers, first-strike and regular damage steps (510.4), state-based actions after each step (704), commander
  damage (704.6c), lifelink, trample, deathtouch, removal from combat (506.4). The real game (state, log, sequence, pending
  request, random stream) is only read (I24).
- **When:** while a priority, declare attackers or declare blockers request is pending and nothing is staged (a cast,
  activation, payment, search, 616.1 pause or trigger target being chosen): otherwise a rejection (I15). Any seat may ask about
  any seat's combat: from another point the run passes priority (and turns, `TurnsAdvanced`) to reach it. Once the attacking
  seat has declared attackers, the proposal must name exactly those attacks.
- **Defaults, each named in `Choices` with its rule:** every priority is a pass (nobody casts or activates; flag
  `NoOtherActions`); seats other than the attacker declare no attackers (508.1); a defending seat blocks with the proposal's
  blocks it controls, else none (509.1a); damage assignment order as given, else listed (510.1c); triggers in listed order
  (603.3b); 616.1 replacements in listed order; a trigger's target is the first option (603.3d); "you may" is yes (603.5); the
  command zone is yes; a discard is the first cards listed (514.1); an entry choice is the first option.
- **Hidden information:** the sandbox replaces every card the asking seat may not see (libraries, other seats' hands; a
  commander keeps its identity, 903.3) with a placeholder and fixes the random stream, so the answer depends only on what the
  seat may see. A trigger that would draw, search or roll (`DslVocabulary.ReadsHiddenOrRandom`) is left out (flag
  `LeftOutHidden` or `Random`); anything else that touches a hidden zone runs on placeholders (flag `HiddenZoneTouched`).
- **Outcomes:** each combatant's power and toughness as the first combat damage step begins, the damage it deals and is dealt
  (`DamageLine.Step`: 1 first strike, 2 regular, 0 another step), whether it dies or leaves and where, removal from combat;
  each player's life before and after, combat damage taken, life gained, commander damage after, poison, and whether they
  would lose (with the rule; the engine's own SBAs: life, 21 commander damage, ten poison). `Complete` is false when the run stopped early: a budget (flag `Budget`) or a request the sandbox
  never answers (flag `Unexpected`, naming it).
- **`PreviewBlocks`:** for each attacker, the creatures of its defending seat that could block it (the engine's own
  `DeclareBlockersRequest` list) and `MinimumBlockers` (2 for menace, 702.111b; every "N or more" rule).
- Not promised: the text of `Choices` and `Flags` (for humans); the time a preview takes (it plays the turn through: a preview
  of the next seat's combat costs more than one of your own).

## 4d. Batch 4 requests (1.6.0: `AttackCostRequest`, `ChooseSourceRequest`, block requirements, myriad; D76-D78)
- **`AttackCostRequest`** (508.1h-j; Ghostly Prison, Norn's Annex): comes right after a legal `DeclareAttackersResponse` when an
  attacked player has an attack cost. `Cost` is the total, locked in; `Options`/`Suggested`/`Pool` as on `ManaSourcesRequest`
  (the creatures the declaration taps are left out, 508.1f; a vigilant attacker's mana ability can pay). Answer
  `AttackCostResponse(Sources, GenericFrom?, HybridAs?)` to pay all of it (no partial payment, 508.1j), or `CancelResponse` to
  declare attackers again (`Cancelable` is always true). Nothing is committed until it is paid. `AttackerOption.AttackCosts`
  gives each creature's share per player before you declare.
- **Phyrexian mana** (107.4f, 119.4): a `{W/P}` half is paid with W or with 2 life; name it in `HybridAs` (`"W"` or `"P"`), in
  `ManaPaymentResponse` and `AttackCostResponse` alike. **Default** when `HybridAs` is left out: mana where the pool pays that
  half, else life; the combat preview and the random agent use it. A real seat always gets the choice.
- **`ChooseSourceRequest`** (609.7a; Opal-Eye): on resolution, choose one object id from `Options` (the
  battlefield's, the stack's and the command zone's objects, in id order). Answer `ChooseSourceResponse(Chosen)`.
- **Block requirements** (509.1c; Grappling Hook): `DeclareBlockersRequest.Requirements` lists (blocker, attacker) pairs; a
  declaration must obey `MustObey` of them (the most obeyable without breaking a restriction); `Suggested` is one legal
  declaration that does. A declaration that obeys fewer is rejected. `DecisionLoggedEvent.Note` says when the maximum came from
  the bounded search (a declared approximation).
- **Myriad** (702.116a; Blade of Selves): `OptionalEffectRequest.ForPlayer` names the opponent a token copy would attack (one
  request per other opponent); the tokens enter attacking (`AttackerAddedEvent`, no attack triggers, 508.4).
- **Thorin's Equipment:** `AbilityTargetsRequest.Min`/`.Max` (null means exactly one): answer with between Min and Max
  distinct offered targets.
- **Extra combat** (500.8; Genji Glove): `ExtraPhaseAddedEvent`, then a second combat with its own `DeclareAttackersRequest`.
- **Can't cast** (101.2; Rule of Law, Silence): a cast the rule forbids is not in `AvailableActions` and is refused with a
  rejection if tried; `CastProhibitedEvent` logs Silence's prohibition as it resolves.

## 4e. Batch 6a requests (1.7.0: discard costs and effects, chosen objects; D83)
- **A spell's discard cost** (601.2h; Thrill of Possibility): after the targets, an `AbilityCostChoiceRequest` with `CostKind`
  "discard" and `SpellObjectId` = the card being cast (its `AbilityIndex` means nothing then) offers every set of cards that pays;
  answer `AbilityCostChoiceResponse(OptionIndex)` or `CancelResponse`. Asked only when there is more than one set. A cast whose
  hand can't pay is not offered and is refused if tried.
- **An effect's discard** (701.9): a `DiscardRequest` whose `Reason` names the effect (null for cleanup, 514.1); answer as always.
- **`ChooseObjectsRequest`** (608.2c; Gruul Turf): choose exactly `Count` distinct ids from `Options` (not targets). Answer
  `ChooseObjectsResponse(Chosen)`.

## 4f. Batch 6a part 3 requests (1.8.0: any number of targets, sacrifice costs; D84)
- **Any number of targets** (601.2c, 115.1d; Eerie Interlude): a `TargetSelectionRequest` with `Min` and `Max` set: choose between
  `Min` and `Max` different options (zero allowed when `Min` is 0). Both null: exactly the spell's `TargetsRequired`, as before.
- **Sacrifice another permanent as a cost** (602.2, 118.3; Earthquake Dragon, Buried Ruin): an `AbilityCostChoiceRequest` with
  `CostKind` "sacrifice": each option is one permanent you control that the cost allows. Asked only when there is more than one.
  (1.11.0) "Sacrifice N": the same request, once per permanent, without those already chosen; nothing is sacrificed until all N are
  chosen (one payment, 601.2h), and cancel backs out. Not asked when exactly N qualify.
- **From the graveyard** (602.1; Earthquake Dragon): an ability that works only while its card is in your graveyard is offered
  as an `ActivateAbility` action whose `CardObjectId` is the graveyard card.

## 4g. Scry (1.9.0; D85)
- **`ScryRequest`** (701.22a; Imperial Oath, "When this enters, scry 2"): `Cards` are the top cards of your own library, top first
  (all of them when it holds fewer than `Count`, 609.3), with `CardDefinitions` (never serialized). Answer a `ScryResponse` that
  names each card exactly once: `Top` (back on top, `Top[0]` the new top card) and `Bottom` (to the bottom, the last one the new
  bottom card); either may be empty. Only the scrying seat is sent it; no other seat's view, pending or card facts change.
  Scry 0 asks nothing (701.22b); an empty library asks nothing.

## 4h. Look, pay and choose as an effect resolves (1.12.0; D90)
All of these go only to the controller of the resolving ability, and none can be cancelled.
- **`LibraryLookRequest`** (701.20e; Dáin's Company, Herald's Horn, Gathering Stone): `Cards` are the top `Count` cards of your own library,
  top first (fewer when it holds fewer, 609.3), with `CardDefinitions` (never serialized). Answer `LibraryLookResponse(Take, ToGraveyard)`:
  `Take` at most `MaxTake` ids from `Eligible` (revealed, then put into your hand); `ToGraveyard` cards you did not take, only when
  `MayGraveyard`. Both may be empty. It is asked even when nothing is `Eligible`: it is how you see the cards. The other cards stay on top or go
  to the bottom in a random order that nobody is told; `Description` says which. An empty library asks nothing.
- **`ChooseWordRequest`** (608.2d; Brave the Elements, Feat of Resistance, Orcrist): `WordKind` is "color" or "creatureType", `Options` every
  legal answer (105.4, 205.3m). Answer `ChooseWordResponse(Choice)` with one of them. It can't be declined.
- **`ChooseObjectsRequest` with `Ordered` true** (401.4; Brainstone): `Options` are cards of your own hand, and the order counts: `Chosen[0]`
  ends on top of your library. `Ordered` is left out of the JSON when false.
- **A payment on resolution** (118.12, 608.2g; Dawn of Hope, Ancestral Katana): "you may pay" is an `OptionalEffectRequest`, not asked when you
  can't pay. After "yes", a `ManaSourcesRequest` if your pool can't pay, then an `AbilityManaPaymentRequest` if there is more than one way to
  pay. Both carry `SourceStackId` (the resolving ability; null in every other payment); on the first `HandCardId` and `AbilityIndex` are null, on
  the second `AbilityIndex` is -1.

## 4i. Which cost to pay (1.13.0; D91)
**`AlternativeCostRequest`** (118.9, 601.2b): asked first, before targets, when you may pay {0} rather than an equip ability's cost (Kíli, Bruenor,
Forge Anew: `SourceObjectId`, `AbilityIndex`) or rather than a spell's mana cost (Flawless Maneuver: `SpellObjectId` set, `AbilityIndex` -1).
`Options` are `free` and `printed`, each with `Cost` (before tax, increases and reductions), `Affordable` and, for `free`, `PermittedBy`.
Answer `AlternativeCostResponse(OptionIndex)` with an affordable one; an unaffordable one is refused and asked again. Cancelable. Paying the
printed cost still uses up the turn's first equip. `Payable` and `Affordable` of the offered action are true when either way is.

## 4j. Proliferate, a target for each opponent, another player's sacrifice (1.14.0; D92)
- **`ProliferateRequest`** (701.34a; Karn's Bastion): sent to the controller as the ability resolves. `Permanents` and `Players` are all that have a
  counter, yours and your opponents'. Answer `ProliferateResponse(Permanents, Players)` with any of them, each at most once; both may be empty.
  Each chosen one gets one more of every kind it has. Not targets; nothing with a counter: not asked. It can't be cancelled.
- **`AbilityTargetsRequest.ForPlayer`** (603.3d; Hammers of Moradin, "for each opponent, tap up to one target creature that player controls"): one
  request per opponent with a legal target, in turn order, `Min` 0; `ForPlayer` is that opponent's seat. Null, and left out of the JSON, otherwise.
- **`ChooseObjectsRequest` for "that player sacrifices a permanent of their choice"** (701.21a; Michiko Konda): sent to the player who
  sacrifices, not to the ability's controller; `Options` are the permanents that player controls. With one it isn't asked.

## 4k. "Unless that player pays" (1.16.0; D94)
**`OptionalEffectRequest.Cost`** (118.12a; ward, 702.21a; Esper Sentinel): a `ManaCost`, null and left out of the JSON on every other "you may". Set, the request
means: pay this now, or the effect happens. `PlayerIndex` is the player who may pay, not the controller of the resolving ability (`SourceStackId`); `Sentence` says
what happens if they don't. Answer `OptionalEffectResponse(true)` to pay: from the pool, else a `ManaSourcesRequest` or `AbilityManaPaymentRequest` with
`SourceStackId` follows, as in §4h. `false` declines. A Treasure or another {T} mana source may be used for it; one with a mana cost of its own can't.
- **Ward** asks once for each ward that triggered, each by itself. One not paid counters the spell or ability; the others then ask nothing.
- Not asked: a cost the player can't pay, and a spell or ability that is already gone. {0} is asked (Esper Sentinel at power 0 or less).

## 4l. Modes and gift (1.17.0; D95)
Asked in this order as a spell is cast: modes, the way to pay (§4i), gift, then targets, then costs. All are `Cancelable`; nothing is logged or paid before the last answer.
- **`ChooseModesRequest`** (700.2, 601.2b, 602.2b; Return to Nature, Umezawa's Jitte): for a spell `SpellObjectId` is set and `AbilityIndex` is -1; for an ability `SourceObjectId`
  and `AbilityIndex` name it. `Options`: every printed mode with its number, a sentence, `Legal` and, if not, `WhyNot` (a mode with no legal target, 700.2a). Answer
  `ChooseModesResponse(Modes)` with `Least` to `Most` different legal numbers, in any order; they happen in printed order. It is asked even when only one mode can be chosen.
  A spell or ability with no choosable mode isn't offered.
- **`TargetSelectionRequest.Mode`**: the mode these targets are for, one request for each chosen mode that targets; null, and left out of the JSON, otherwise. The same object may be
  chosen for two modes (115.3). A modal ability's target is asked by `AbilityTargetsRequest`, as always.
- **`ChooseCopyTargetsRequest.Mode`** (700.2g): a copy has the same modes; its new targets are asked mode by mode. An empty answer keeps that mode's targets.
- **`GiftRequest`** (702.174; Dawn's Truce): `Gift` is "card". Answer `GiftResponse(Opponent)` with a seat from `Opponents`, or null to promise nothing.
- **`SeatView.HexproofThisTurn`** (702.11c): opponents can't target that player this turn. Such a player isn't in an opponent's options.

## 4m. {X} (1.18.0; D96)
- **`ChooseXRequest`** (107.3a, 601.2b, 602.2b; Magmaquake, Tyvar's Stand): asked after modes, the way to pay and the gift, before targets. For a spell `SpellObjectId` is set and
  `AbilityIndex` is -1; for an ability `SourceObjectId` and `AbilityIndex`. `Cost` is the cost as printed. Answer `ChooseXResponse(X)`, a whole number from `Least` (0) to `Most`.
  It is asked even when `Most` is 0. `Cancelable`; nothing is logged or paid before the last answer. A spell cast without paying its mana cost has X = 0 and isn't asked (107.3b).
- **`Most`** is what the pool and the mana sources the engine plans can pay, after increases, commander tax and reductions. A source it doesn't plan (a mana ability with a mana or other cost of its own) isn't
  counted: use that one first, then cast. With a reduction that depends on the target, `Most` is for the best target; the target question still offers every legal target, and refuses one whose total can't be paid (the question stays open).
- The offers in `PriorityActionRequest` price a card with {X} at X = 0: castable means castable with some X.
- **`StackItemView.X`**: the number chosen, null without one (public). **`StackItemView.ManaValue`**: a spell's mana value on the stack, X counted (202.3e); null for an ability.
- **`TargetSelectionRequest`** for "up to X target ..." (Klauth's Will): `Min` 0, `Max` at most X.
- **`ChooseCopyTargetsRequest.Count`** (707.10c): a copy of a spell with several targets has as many as the original: name exactly `Count` different ones, or keep the old ones. Absent: the number the card prints (one, for a mode).
- **`LibraryLookRequest` with `Groups`** (701.20a; Green Sun's Twilight): the cards are revealed to everyone, and every seat sees them in `PlayerView.Revealed` while the choice is open. `Groups` has one list
  for each "a [kind of] card": take at most one card from each, a card counting for one of them only (INT-64). Take at least `Least` (INT-63). `Destinations` are "hand", or "hand" and "battlefield":
  `LibraryLookResponse.Destination` names one for all the cards taken, null means the first. `ToGraveyard` stays empty. The rest go to the bottom in a random order that nobody is told.

## 4n. Convoke and improvise (1.19.0; D97)
- **`ManaSourcesRequest.Convoke`** (702.51a, 702.126a; Obelisk of Urd, The Wandering Rescuer): for a spell with convoke or improvise, one `ConvokeOption(ObjectId, Pays)` for each way to tap one of your
  untapped creatures (improvise: artifacts) instead of paying mana: `Pays` is one of its colours that the total asks for, or null for {1}. Null when there is nothing to tap; then the request is as before.
- **Answer** `ManaSourcesResponse(Chosen) { Convoke = [indices] }`; left out: none. A permanent counts once, over both lists. Tapping one that would pay for nothing is refused, and what is left must be payable
  from `Pool` and the chosen sources. A refusal leaves the question open.
- **`SuggestedConvoke`** goes with `Suggested`: the two together always pay. A bot that answers with `Suggested` alone is refused when mana isn't enough. Mana comes first, then as few creatures as possible, the weakest first.
- For such a spell the question is asked **also when the pool can pay** (then both suggestions are empty), but not for a total of {0}.
- The next `ManaPaymentRequest.Cost` is what the tapped permanents leave (it can be {0}). They are tapped after the mana abilities, so "becomes tapped" triggers go on the stack above the spell.
- An offer's `Affordable` and `ChooseXRequest.Most` count these permanents. `ManaPlan` holds only its mana steps: tapping a creature for convoke isn't an action of its own.
- If using a source, or a player who leaves while it is used, makes a staged creature unable to pay, the cast is taken back (734.1): nothing is tapped, the card stays, the mana stays in your pool, and you have priority.
- **Restricted mana** already in the pool (Fíli and Kíli, Haven of the Spirit Dragon) now counts in this question, for spells it may be spent on.

## 4o. What an Aura enchants (1.20.0; D98)

An Aura put onto the battlefield without being cast (Banishing Light gives one back) enchants what the player it enters under chooses (303.4f).
That player gets an `EntryChoiceRequest` with `EntryKind` `enchant`: `Options` are the ids of every permanent it may enchant, `AllowNone` is
false, and it is asked even when there is one option. It isn't a target, so an opponent's hexproof creature can be listed. With nothing to
enchant nothing is asked and the card stays where it is. A bot should put a helpful Aura on its own creature and not take the first option.
An Aura that is cast asks the usual `TargetSelectionRequest`.

## 4p. Cards played from exile (1.21.0; D99)

- `PlayLand`, `CastSpell` and `CastAdventure` offers can name a card in **exile** (`CardObjectId`). Look the card up in `PlayerView.Exile` too, not only in the hand. Everything after the offer is the same:
  a land uses the land play, a spell its cost and its timing.
- `CardView.Playable` on a card in `PlayerView.Exile`: `Player` who may play it, `Until` (`untilEndOfTurn`, `untilEndOfYourNextTurn`, `untilYourNextEndStep`, `noLimit`; "your" is that player's) and
  `SpellOnly` (cast only: a card its own Adventure exiled). Null when nobody may play it. Every seat sees it. A card not played in time stays in exile and `Playable` goes back to null.
- `untilYourNextEndStep` ends as that end step begins: the last chance is your second main phase (instants: until the step ends).
- `EntryChoiceRequest` with `EntryKind` `word`: "as this enters, choose Khans or Dragons". `Options` are the words, `AllowNone` is false. `PermanentView` shows the word where it shows a chosen color or type.

## 4q. A spell cast while something resolves (1.22.0; D100)

- `FreeCastRequest`: "you may cast a spell with mana value 5 or less from your hand without paying its mana cost". Each option is a way to cast one card of the seat's own hand: `CardObjectId`, `DefinitionId` (the
  Adventure half has its own) and `ManaValue`. Answer with `FreeCastResponse`: the index, or null to cast nothing. Only the caster is sent it. It can't be cancelled; null is the way out.
- After an index come the usual questions of a cast (modes, gift, targets, a discard as a cost, mana sources, payment), each `Cancelable`. **A cancel goes back to `FreeCastRequest`, not to priority**, so a program
  that cancels must be ready for the same request again. There is no question about another way to pay, and X is 0 and isn't asked. The price may still be more than nothing: an additional cost or a tax is paid as ever.
- After the cast nobody gets priority until the first spell or ability has finished. Then the active player does, with the new spell on the stack.

## 4r. More ways to pay for a spell (1.23.0; D101)

- `AlternativeCostRequest` (§4i) has three new `Kind`s for a spell: `manaValue` (Kentaro: generic mana equal to the spell's mana value), `overload` (Winds of Abandon) and `flashback` (Prismatic Strands, a card in the seat's own graveyard).
  It is asked whenever a card has more than one way, so also when only one of them can be used now. `Affordable` is false for the others and `WhyNot` says why: no legal target, nothing to tap, or the total. `Tap` is set for a flashback cost that taps a permanent.
- **`overload` changes the spell:** "target" becomes "each", so no targets are asked after it. `TargetsRequired` of the offer is that of the printed spell while the printed spell can be cast, and 0 when only the overloaded one can. Read `Options[i].Kind` before you choose: the first affordable option is not always the one you want.
- A card with flashback is offered as `CastSpell` from the graveyard. With only one way there is no question.
- `AbilityCostChoiceRequest` has the `CostKind` `tap`: which permanent to tap for that cost, one per option, asked after the targets. `SpellObjectId` is set. Not asked when only one will do. The chosen permanent can't also make mana for the same spell.
- `SearchLibraryRequest` may come to each of several players in turn from one spell (Winds of Abandon), one request for each creature that player lost.
- **0.3.84:** `SearchLibraryRequest` is also asked when nothing matches: `Eligible` is empty, `Min` and `Max` are 0, and the only
  answer is an empty `Found`. Before, the search finished without a request. No type changed.
- `ManaSourcesRequest.Suggested` now spends the least life that still pays (before: as much as could stand in for mana).

## 4s. What an ordering question says, and mana in any combination of colours (1.24.0; D102)

- **`TriggerOrderRequest.Items` and `ReplacementOrderRequest.Items`:** one `OrderItem` for each id, in the same order as `TriggerIds` or `CandidateReplacementIds`. `Id` is that id. `SourceName` is the name of the card it comes from. `Text` is
  that ability's text. `Cause` says what set it off, for example "Grizzly Bears died" or "your upkeep began", and is null when the engine doesn't know. The ids, their order, the answer and the result are as before, so a program that ignores `Items` works as it did.
- An item of a card this seat may not see says "a hidden card" and "An ability of a hidden card." (A-3). `Items` is null in a log written before 1.24.0 and inside a preview.
- **`ChooseManaMixRequest`** ("add X mana in any combination of colors", 106.1; Klauth, Crucible of the Spirit Dragon): `Amount` mana, each of one of `Colors`. Answer `ChooseManaMixResponse(Mana)`: `ManaAmount(Color, Count)`, each colour at most
  once, together exactly `Amount`. Not `Cancelable`: the ability has been paid for or is resolving. Not asked for 0 mana.
- **`ChooseXRequest` for "remove X counters"** (Crucible): `AbilityIndex` names the ability; `Most` is the number of those counters on the permanent. No counters: it is still asked, with `Most` 0.
- **Mana for some spells or abilities only** (106.6): a `ManaPile` with `Restricted` true; `Only` is set when a triggered ability made it (Klauth: spells only). Offers, `Affordable` and the payment options count such mana only where it may pay: for a Dragon spell, or for an
  ability of a Dragon on the battlefield. Since 0.3.85 a source that makes such mana is planned too (`ManaSourcesRequest`, `ManaPlan`, `Affordable`), only for what the restriction allows (§4). Kept mana (`Kept`) can now also be restricted.

## 4t. "You may pay {X}" as an ability resolves (1.25.0; D103)

- **`ChooseXRequest.SourceStackId`** (107.3f; Depala, Pilot Exemplar): set when an ability on the stack asks for X while it resolves; it is that ability's id, `SpellObjectId` is null, `AbilityIndex` is -1 and `SourceObjectId` is its source. It is null (and left out
  of the JSON) for every question asked before, so a program that answers `ChooseXRequest` needs no change. First comes the usual `OptionalEffectRequest` ("you may pay {X}"); after a yes, X from 0 to `Most`, then the payment if X is more than 0.
- Not `Cancelable`: X = 0 is always legal and counts as paid. `Most` counts the pool and the mana sources the engine plans, as for any payment. When only 0 can be paid, X isn't asked: it is 0.
- The texts in `Items` (§4s) are better for two cards: a "when that mana is spent" ability (Path of Ancestry) says what was cast, and two destroy triggers of one card (Duergar Hedge-Mage) say what each destroys. They are still not promised word for word.

## 4u. Creatures that must attack (1.26.0; D105)

- **`AttackerOption.MustAttack`** (508.1d, 701.15b; goad): set when this creature must attack: it has to be declared as attacking one of these players. Null (and left out of the JSON) when it may stay home. A player it can attack for free is always first; one with a cost (§4d, `AttackCosts`) is only
  there when attacking them obeys as much. Nobody has to pay, so a creature that could attack only at a cost has null.
- **`DeclareAttackersRequest.Suggested`**: the fewest attacks that are legal, all of them free; null when no creature must attack.
- **A program must read one of them.** An answer that leaves such a creature home, or sends it at another player, is refused with a reason that names the creature, the players and 508.1d; the question stays open. "Attack with nothing" is therefore no longer always legal: send `Suggested ?? empty` instead,
  also when a cost can't be paid or was taken back. The previews refuse such a proposal with the same reason, and make the suggested attacks for the other seats.
- **`PermanentView.GoadedBy`** (public): the players who goaded it and whose next turn hasn't begun; left out when none. **`PermanentView.NoCombatDamage`** (public): it assigns no combat damage this turn (510.1a; Dwarven Vigilantes); left out when false.
- Events: `PermanentGoadedEvent`, `CombatDamageWithheldEvent`. A mark's end has no event of its own: it is part of `TurnStartedEvent`.

## 4v. Riot and changeling (1.27.0; D106)

- **`EntryChoiceRequest` with `EntryKind` `riot`** (702.136a; Rhythm of the Wild): the creature is about to enter and its controller picks one of `Options`: `+1/+1 counter` or `haste`. `AllowNone` is false. A creature with riot twice gets the question twice. The answer is a word of `Options`, as for a color.
- **The subtype `every creature type`** (702.73a; changeling): a card or permanent with changeling lists it among its subtypes, after the printed ones. Show it as it is, and treat it as having each creature type.
- **"Can't be countered"** (101.2): a counterspell may still target such a spell. It resolves, and the spell stays on the stack.

## 4w. Planeswalkers (1.28.0; D107)

Nothing changes for a program while no opponent has a planeswalker: every new field is then null and left out of the JSON.

- **`AttackerOption.Planeswalkers`** (508.1b): the planeswalkers this creature may be declared as attacking instead of a player: `ObjectId`, `Defender` (the opponent who controls it) and `Cost` (null: free). To attack one, answer `new AttackAssignment(creature, Defender) { PlaneswalkerId = ObjectId }`. A planeswalker with another
  player's index, or something that isn't one, is refused with a reason.
- **A program that rebuilds an attack must copy `PlaneswalkerId`**: from `Suggested`, from `AttackCostRequest.Assignments`, and into a `CombatProposal` for a declared attack (otherwise the preview answers that it isn't the attack that was declared).
- **`AttackerOption.MustAttackPlaneswalkers`**: with `MustAttack`, the planeswalkers that obey as many requirements. The first player of `MustAttack` is then not always free to attack; `Suggested` always is. `MustAttack` itself is still never empty.
- **Loyalty abilities** are ordinary `ActivateAbility` offers at sorcery speed, with `AvailableAction.LoyaltyChange` (+1, 0, −2). After one, that permanent offers none this turn. One that adds mana is no mana ability.
- **`PermanentView.Loyalty`**, **`AttackingPlaneswalker`** (`AttackingPlayer` is its controller; null again once it has left combat), **`AttackerInfo.PlaneswalkerId`** for the blocking player; **`CardFactsView.Loyalty`** and **`AbilityLoyalty`** (one entry for each of `Abilities`).
- **`CombatPreview.Planeswalkers`**: loyalty before and after, the damage dealt and whether it dies. A planeswalker that is no creature isn't listed among `Creatures`, and damage to it is no damage to a player.
- **`PermanentView.Text`**: this permanent's own text when it differs from its card's: a token of Helm of the Host "isn't legendary". Null: show the card's text.
- Events: `DamageDealtEvent.LoyaltyLost` and `Unmarked`; `CounterChangedEvent` with the kind `loyalty`; `Loyalty` on `AbilityActivatedEvent`; the state-based action `704.5i`.

## 4x. The first planeswalker cards (1.29.0; D108)

Every new field is null and left out of the JSON unless one of these cards asks.

- **`AbilityTargetsRequest.Min` 0** ("up to one target"): `Targets` may be empty, and that is a real choice. Absent: exactly one, as before. With no legal target there is no question.
- **`ChooseObjectsRequest.Min` 0** ("each player may choose"): `Chosen` may be empty. Absent: exactly `Count`. **`Earlier`**: what the players before chose; the same may be chosen again.
- **`ChooseObjectsRequest.ForPlayer`**: whose creatures the options are. The player asked chooses the one that player **keeps**; the others are sacrificed. So choose your best for yourself and the weakest for an opponent.
- **`AttackablePlaneswalker.MaxAttackers`**: the most creatures that can attack this planeswalker in this combat; more are refused with 508.1c, and the same question stands.
- **`DeclareAttackersRequest.MustAttackTogether`** (`Count`, `Creatures`): at least that many of these creatures (goaded, or since 1.34.0 with "attacks each combat if able") must attack; these have no `AttackerOption.MustAttack` then; another creature may still have one (1.34.0). `Suggested` is one legal declaration. The count is of those that attack for free (R-13, 0.3.88): one that pays to attack a player doesn't count, and the places it leaves must be filled by the others, so after a refusal send `Suggested`.
- **Loyalty abilities at instant speed**: The Wandering Emperor offers hers on any player's turn while she entered this turn. A program that looks for loyalty offers only in its own main phase misses them.

## 4y. Classes, ignored dice, Underdark Rift (1.30.0; D109)

- **`PermanentView.Level`**: the level of a Class (717) once it is above 1. Absent (null) at level 1 and on every other permanent.
- **Gaining a level** is an ordinary offer in `Available`: an activated ability at sorcery speed, offered only for the next level. There is no new question.
- **Ignored dice**: an ordering question or a history line about a roll says which results were ignored. No answer changes.
- **Underdark Rift**: its ability asks for one target as usual; the roll happens as it resolves. It exiles the land itself.
- **A bot** breaks on nothing here. To play the cards well it gains a level when it has the mana left over in its main phase, and uses the Rift on an opponent's permanent only.

## 4z. The top card of the library, face-down exile (1.31.0; D110)

Every new field is null or false, and left out of the JSON, unless one of these cards is in play. A field shows a card only to the seat that may look at it.

- **`SelfView.LibraryTop`** (401.5; Mystic Forge): the top card of your own library while an effect lets you look at it. Null while you are paying for something (the next card stays unseen until the payment is done). Never in another seat's view.
- **`CastSpell` / `CastAdventure` offers** can name that card. There is nothing else to answer: it is cast like a card in hand.
- **`CardView.FaceDown`** and **`ExiledWith`** (406.3, 702.75a; hideaway): a card in exile face down, and the permanent that exiled it. `DefinitionId` is `""` for a seat that may not look at it: show a card back. A seat that may look sees the card, also after the permanent has left.
- **`LibraryLookRequest.FaceDown`**: the card you take is exiled face down and the rest goes to the bottom in a random order. `Least` is 1: exactly one card must be taken, also when only one is offered.
- **`FreeCastRequest`** may offer a **land** (`FreeCastOption.Land` true; Mosswort Bridge): answering with it plays the land, as your land for the turn. It is not offered when you can't play a land. Declining is always allowed, and the card stays exiled.
- **The log** is the runner's: it holds the identity of a card exiled face down, as it already does for draws. Never show it to a seat.
- **A bot** that respects `Least` breaks on nothing here. To play the cards well it looks at `LibraryTop` before it uses Mystic Forge's exile ability, and takes the best card with hideaway.

## 4za. The monarch, finality counters, sneak (1.32.0; D111 to D114)

- **`PlayerView`: `Monarch`** (726; Crown of Gondor): the seat of the monarch, null and left out of the JSON when there is none. Its two triggers are on the stack without a source object (`SourceObjectId` null); their description names the monarch.
- **Finality counters** show in `PermanentView.Counters` as any named counter does. Such a permanent is exiled instead of going to the graveyard; beside another replacement of the same move its controller is asked for the order (`ReplacementOrderRequest`, as always).
- **`CastSpell` offers** can name a creature card in your graveyard during your turn (Leonardo). Nothing else to answer.
- **`AlternativeCostRequest` option `sneak`** (702.190a): only in your own declare blockers step, when you control an unblocked attacking creature. It is asked only if there is another way to cast the card at that moment (a flash permission); otherwise the offer itself is the sneak cast.
- **`AbilityCostChoiceRequest.CostKind` `return`**: which unblocked attacker goes back to its owner's hand, when there are several. The spell isn't cast yet: cancel takes it back.
- **A bot** that casts any affordable offer will now also be offered sneak in its declare blockers step, and answers `return` as it answers `tap`: any option is legal.

## 4zb. New targets for what is on the stack, a number added to a roll (1.33.0; D116)

- **`ChooseCopyTargetsRequest`** is now also asked by Strionic Resonator (for the copy of an ability) and Wyll's Reversal (for a copy, or for the spell or ability itself).
  - **`Original`** (left out of the JSON when false): true when the new targets are for the spell or ability itself, false for a copy of it. Tell the player which: after a 15 or more Wyll's Reversal asks both, one after the other.
  - **`Current`** (null where a spell copies a spell, as before): the present targets, in order. **An empty answer keeps them all.** Otherwise name as many as `Current` has, place by place; naming the same one again in its place keeps it, also when it isn't in `Options` (it may be illegal by now). `Options` may hold fewer than `Current`.
  - One request for each word "target" that something else could be chosen for; no request when there is nothing else.
- **Abilities on the stack as targets**: the offers of these cards list `TargetType.StackItem` options for abilities too, with "ability of [card]" in the description.
- **A roll** may have a number added to it (706.2); the history line and `DiceRolledEvent.Added` give it apart from what the die showed.
- **A bot** that answers these requests with no targets keeps everything as it was, which is always legal.

## 4zc. Creatures that must attack by themselves, players they can't attack (1.34.0; D117)

No new request and no new field.
- **`AttackerOption.MustAttack`** is now also set for a creature with "attacks each combat if able", not only for a goaded one. `Suggested` obeys it.
- **`AttackerOption.CanAttackPlayerIndices` and `Planeswalkers`** leave out the players this creature can't attack in this combat, and the planeswalkers they control. They can differ from one creature to the next. An attack that isn't offered is refused with 508.1c, and the same question stands.
- **A bot** must take its attacks from the offered places of each creature, not from the list of all opponents.
- The event `attackBarred` (public) names the creature and the players.

## 4zd. Sagas, and a price on attacking a player (1.35.0; D118)

No new request.
- **`SeatView.AttackTaxes`** (null, and left out of the JSON, while there are none): one `AttackTaxView(Cost, UntilTurnOf)` for each effect that says "creatures can't attack you unless their controller pays": what each attacking creature costs, and whose next turn ends it. They add up. Permanents with such a static ability (Ghostly Prison) are not in it, as before; `AttackerOption.AttackCosts` has the full price of each offered place, these included.
- **Lore counters** are in `PermanentView`'s counters under `lore`. Each chapter goes on the stack as an ability named after it ("Summon: Yojimbo chapter II").
- Chapters that trigger together, also with other triggers of that moment, come as the usual `TriggerOrderRequest`; targets as the usual `AbilityTargetsRequest`.
- The event `attackTaxed` (public) names the player, the price and whose turn ends it.

## 4ze. Prepared creatures (1.36.0; D119)

No new request.
- **`PermanentView.Prepared`** (null, and left out of the JSON, while it isn't prepared): the object id of the copy of its prepare spell that waits in exile. That copy is in the exile list as a `CardView` with **`PreparedBy`** (the permanent) and **`PreparedByName`**; it is no card and belongs to nobody's hand.
- The permanent's controller casts it with the ordinary `CastSpell` of the priority request, by the copy's id, when they could cast a spell of its type and can pay. It is offered to nobody else. The targets come as the usual `TargetSelectionRequest`.
- **`CardFactsView.PrepareId`** and **`PrepareTargetsRequired`**: the definition of a card's prepare spell and its number of targets.
- The events `prepared` and `unprepared` are public. When the permanent leaves, the copy is gone in the same event; there is no event of its own.

## 4zf. What happened, why not, and what was chosen (1.37.0; D121)
Engine 0.3.87, ruling ENGINE-2026-12-31-player-facing-facts. No new request, and no answer changes. All additive, except that
some display text reads differently (never promised, §9).

**A triggered ability's line** (`StackItemView.Description`): what set it off, then the card's own sentence: "Giant Spider died.
Whenever another artifact or creature is put into a graveyard from the battlefield, put a +1/+1 counter on equipped creature."
(603.2). It stays the same after its source has left (113.7a), and a copy of a triggered ability has the line of the one it copies.
Where the rules say nothing set it off, the sentence stands alone. A card a player may not know is "a hidden card". The same words
head `AbilityTargetsRequest.Sentence` of a trigger, a trigger's "you may" (`OptionalEffectRequest.Description`), and the reason a trigger was
dropped. The engine's internal trigger names stay in the log and in `StackItem.TriggerName`, which are not on the surface.
A program that matched a "you may" by its `Description` ("... ETB: you may (603.5).") must match by `SourceStackId`'s card instead.

**`PlayerView.NoTargets`** (`NoTargetView`: `ObjectId`, `DefinitionId`, `AbilityIndex`, `Reason`, `Sentence`): while this seat has a
priority request, the spells in its hand and command zone and the abilities of its permanents (and of cards in its hand) that have no legal
target (601.2c, 602.2b). `AbilityIndex` is null for a spell; `DefinitionId` names the Adventure for an Adventure; `Sentence` is the ability's text.
`Reason` names each thing that would be a target but for shroud (702.18a), hexproof (702.11b-c) or protection (702.16b), "Frodo, Determined
Hero would be a target, but has shroud.", at most three and then how many more; otherwise what is missing, "There is no creature you
control to target." It is about targets only: an ability that also can't be paid for or used now may be listed too. What is on offer
(`Available`) is as before, and nothing on it is listed. Null: nothing to say. Only the seat itself gets it.

**`PlayerSeat.PublicChoices(after)`** (`PublicChoice`: `Seq`, `Player`, `Card`, `DefinitionId`, `ObjectId`, `Kind`, `Chosen`, `Text`): every public
choice since the one numbered `after`, oldest first, the same for every seat. `Kind`:
| `Kind` | `Chosen` | when it is told |
|---|---|---|
| `mode` | the mode's text | as the spell or ability is put on the stack (700.2), one entry a mode |
| `number` | the number for {X} | the same; for "you may pay {X}" as it is answered |
| `player` | the opponent's name | the same (a promised gift) |
| `color`, `creatureType` | a letter; the type | as it is chosen, as a permanent enters (614.1c) or while something resolves (608.2d) |
| `word`, `riot` | the word; the counter or haste | as the permanent enters |
| `mana` | the mana, "{R}{R}" | as a mana ability or effect asks which colour. A colour picked inside a payment (`ManaSourcesRequest`) is not told |
| `dice` | the kept results, with what was added | as it is rolled (706) |

`Text` is the whole as a sentence ("Alice chose red for Brave the Elements."). Keep the last `Seq` shown and pass it next time. Nothing
chosen among hidden cards is ever in it: a search, a look at a library, a scry, a discard, an order of cards; nor a choice of a cast that was
taken back. No card asks for a card name yet; when one does, its word comes through the same request and the same list.

**`PlayerView.ChosenEffects`** (`ChosenEffectView`: `Card`, `DefinitionId`, `Controller`, `Kind`, `Chosen`, `Affected`, `Until`, `Text`): the effects still
going on that depend on a colour or creature type chosen as they were made (611.2c): Brave the Elements and the creatures it covers, Prismatic
Strands with `Affected` empty (it is about damage). It leaves the view when the effect ends, or when nothing it applied to is left.
What a permanent chose as it entered stays in `PermanentView.Chosen`. A bonus counted from a die or from X shows in `Power` and `Toughness`.

New record fields: `ChooseWordRequest.DefinitionId`, the card that asks. `NoTargets` and `ChosenEffects` are left out of the JSON when null.

## 4zg. Mana on the board, and spells that hit everything (1.38.0; D124)
Engine 0.3.89, ruling ENGINE-2026-12-31-screen-facts. No new request and no answer changes; every member is left out of the JSON when null. Every number is
read from public things alone (the board, life totals, how many cards are in a hand), so all seats see the same.

**`PermanentView.Mana`** (`PermanentManaView`: `Colors`, `Usable`): what the permanent's mana abilities make (605.1a); null without one. `Colors` in the order
W U B R G C, whether it is tapped or not; empty while the board gives it none (a land that copies what opponents' lands could make, against none). `Usable`: one
of them could be used now and would make mana: untapped, not summoning sick (302.6), its condition met, its other costs payable, the mana in its cost there from the pool or other
permanents. An ability that would cost the player their last life isn't usable (704.5a).

**`SeatView.ManaPool`**: each player's floating mana (106.4), null when empty. Mana with a limit on what it pays for is in its own pile with `Restricted` set.

**`SeatView.MoreMana`** (`MoreManaView`): the most mana the player's permanents could still make, on top of the pool; null when none.
- `Total`: mana paid to make mana is taken off, so a Signet beside a land adds one. Mana with a limit on its use counts.
- `White` to `Colorless`: each colour by itself, as "up to". A land that makes white or blue counts under both, so the colours add up to more than `Total`; and a source paid for with another's mana
  may leave fewer of a colour than it says (Plateau and Boros Signet: white 2, and one of them pays for the Signet). Never too low without `ColorsAtLeast`.
- `AtLeast` (`Total`) and `ColorsAtLeast` (the colours): the number is certain, and more may be possible: a die is rolled for it, something is given up for it, life runs short, mana comes with life that could pay for more (0.3.90), or an ability
  can be used again and again. Show such a number as "at least".
- Not counted: cards in hand (nobody else knows them), spells, and an ability that isn't a mana ability. The number says nothing about what a card in hand could be cast with.

**`StackItemView.HitsAllCreaturesOf`, `HitsAllPermanentsOf`**: the seats whose creatures, or whose permanents, the spell or ability on the stack hits all of as it is written: it destroys, exiles, or returns
all of them, takes control of them, deals damage to each, gives each less toughness (−N/−N, not −2/−0), or has them all sacrificed. Null: nobody's. The modes chosen count, the others don't; so does overload.
"Each creature you don't control" names the opponents. A group that leaves some out by what they are ("without flying", "with power 4 or greater", "artifacts") isn't all. "All nonland permanents" counts as all creatures
and not as all permanents. It says what the card reads, not what will happen: a creature may be indestructible or tougher than the damage, and a table result counts before the roll.

## 4zh. Do it again, N times (1.39.0; D126)
Engine 0.3.90, ruling ENGINE-2026-12-31-repeat-a-loop (733.2). A player does something once by hand, then proposes to repeat it. **One new request** (`LoopAnswerRequest`), one new action, one flag on a request.

**1. Look.** `PlayerSeat.PreviewLoop()` → `LoopsPreview(Loops, WhyNone)`, for the seat that has priority. Ask when the player opens "Repeat", not at every view: it plays three more rounds on a private copy (I24). Each `LoopOption`:
- `Loop`: its number, for the proposal. `Steps`: what one round does, as sentences. `WhyNot`: null, or why it can't be repeated (shown; proposing it is refused with the same words). Those that can come first, the shortest first.
- `PerRound`: a `LoopSeatChange` for each player that one round changes something for: `Life`, `CardsDrawn` (a number, nobody knows the cards), `Poison`, `Mana` (left over) and `Permanents` by name (`Number`, `Counters`, `Power`, `Toughness`, each as a change in all). `Steady`: the next three rounds do the same by the same amounts.

Something can be repeated when it began and ended at the same place: the same step, the same player with priority, the same things on the stack. Not when a die, a coin, a shuffle, a random choice or a look into a library is in it, or a choice by another player; nor when not even one more round is possible. **1.40.0:** with room for only one or two more, `Most` is 1 or 2 and `MostWhy` says why (shown; proposing more is refused with the same words); `Most` null: up to 10,000.

**2. Propose.** `PriorityActionResponse(…, PriorityActionType.ProposeLoop) { Loop = …, Times = 1 to 10,000 }` (`GameEngine.MaxLoopTimes`). Never in `Available`, so no bot picks it.

**3. Answer.** Each other living player in turn order gets a `LoopAnswerRequest`: `Proposer`, `Times`, `Steps`, `PerRound`, `Places` (where in a round this player gets priority: `Place`, and `Text`, "Blood Artist's triggered ability is on the stack.") and
`End` (where a player asked before stopped it, or null). `LoopAnswerResponse` with neither `Round` nor `Place` accepts, **which is always legal and what a bot answers**. With both, the loop goes to that place in that round (from 1) and no further; it must be earlier than `End`. The player needn't say what they will do. Not cancelable.

**4. It runs** inside the submit of the last answer: each choice is made again through the ordinary paths, so the log, the view and `PublicChoices` are as if it was done by hand. 1,000 rounds on a small board take about a second; 1,000 that each use up a Treasure, with 1,000 in play, minutes. Show that it is working.
It ends after `Times` rounds, at the named place, or at the first thing that differs: another question, something else on the stack, a choice that can't be made again, a player who left, or (1.40.0) a die, coin, shuffle, random choice or look into a library that wasn't in the recorded round. The log says so in a `LoopEndedEvent` (`Rounds` done whole, `Reason`, `StoppedBy`); `LoopProposedEvent` marks its start.

**5. Who stopped it must act** (733.2c): their `PriorityActionRequest` has `MustAct`, and a pass is refused until they have done something. A cast they take back doesn't count. It isn't set when they could do nothing. A bot that stops loops must look at it.

An answer the loop gave has `DecisionLoggedEvent.ByLoop`, and of a list of options its request keeps those chosen. A replay that feeds answers to a new game leaves these out: the last acceptance makes them again.


## 4zi. Play ahead on guessed cards (1.41.0; D128)
For a bot that tries things out. `PlayerSeat.Imagine(Guess)` → `ImagineResult(Game, Refused)`: a game of its own that goes on from here by the full rules, with the cards this seat can't see as the guess says. The real game isn't changed (I24), and nothing the seat doesn't see shows in it (I26).
- **When:** this seat has priority, declares attackers or declares blockers, and it is its own question. Not inside a cast or a resolution: play into those in the imagined game.
- **`Guess(Definitions, Seed, Seats)`.** `Definitions`: a `CardDatabase` in which the names are looked up. `Seed`: what shuffles, dice and coins bring. `Seats`: a `SeatGuess(Seat, Hand, Library, FaceDownExile)` for each seat it says something of: definition ids, the library's top card first, one entry for every card of the zone (`SeatView.HandSize`, `LibrarySize`; for a card face down in exile **`CardView.Owner`** is new), or the list left out (`default`).
  A null entry is a blank card: it can be drawn, held and discarded, and nobody can play it. An entry for a card the seat sees already changes nothing.
  **Guess your own library too:** you know which cards are left in it, not their order. A card you have put on top or on the bottom is yours to put in its place.
- **Refused** with a sentence: not your question, a list of the wrong length, a seat named twice, a name that is neither in `Definitions` nor a card you can see (the same sentence whether or not the real game has such a card), or a card that your `Definitions` hold as one the engine doesn't support (1.42.0; leave it blank).
- **`ImaginedGame`:** `Pending` (any seat's question: you answer for everybody), `Submit`, `View(seat)`, `CardFacts(id)`, `IsOver`, `Winner`. Every kind of request can come up; answer each as in a real game. Your hand and everything public keep their ids, hidden cards have new ones. No log, and no loops to propose (§4zh).
- A hidden commander is the first card of that name in its owner's guess (hand, then library), or nowhere. Who the commanders are stays known (903.3).
- The same position, guess and answers give the same game. Imagining takes about 0.3 ms.
- **`ImaginedGame.Copy()`** (1.42.0; D129): a second game that stands where this one does, **at any question**, in the middle of a cast or a resolution too. Imagine once for a guess, then copy for every line you try: a copy takes a few microseconds. The two go on apart: the same answers bring the same in both, shuffles and dice too, and nothing done in one shows in the other. To try other luck, imagine again with another `Seed`.
- **Several threads** (1.43.0; D130): play each copy on a thread of its own, as many at once as you like, copies of one game or of several. The results are those of one thread.
  One game is never used by two threads at once, not even to read `Pending` or `View`. The one exception is `Copy()`: several threads may copy a game that nobody is playing just then. So keep the imagined game as it is and let every thread copy it.
  `Imagine` itself reads the real game: call it where you answer the real game's questions.
- **What it costs** (release build, four players at turn 24, 50 answers a try, 4 cores; 0.3.95): a copy 0.003 ms; an answer 0.03 to 0.04 ms on one thread, 0.010 to 0.011 ms with four together, so about 1,800 to 2,000 tries a second; 20 to 24 KB an answer. A `View` isn't in it.

## 4zj. What is on the stack, all at once (1.44.0; D131)
`PlayerSeat.PreviewStack(int count)` → `StackPreview`: how many items from the top down are the same, and what the first `count` of them do **if nobody responds**. The game isn't changed (I24). Any seat may ask while any player has priority; the answer holds only what that seat may see (P2).
- **`Run`**: the same ability of the same card, under the same controller, with the same targets, doing the same thing. What set them off may differ. Never more than `Run` are resolved, however large `count` is.
- **`Resolved`**: how many the numbers stand for. **`Complete`**: all that were asked for, and every number is certain. If not, `Reasons` says why in plain sentences ("P1 has a choice to make: a target.", "Cards are drawn, and which ones isn't known.", "P2 loses the game. 2 of 3 can be told."), and the numbers are those after `Resolved` items (0: nothing can be told, before equals after).
- **`Players`**: life, poison, hand and library size before and after, and `LoseReason` where that player loses by then (704.5). **`Gained`, `Lost`**: permanents by name, controller and count. **`Counters`**: permanents whose counters change, those that change alike in one entry with their ids.
- **`Waiting`**: abilities these set off, by name and count. They are not resolved and in no number. When one would come before the last item asked for, `Complete` is false: in the game it goes on top of the rest and resolves first.
- Not told: anything else that changes, such as tapped permanents, damage, power or mana, or a permanent that turns over (transforms) or becomes a copy of another.
- Refused (`Legal` false) with a sentence: nobody has priority, an empty stack, a `count` below 1, the middle of a cast.
- 1,000 identical triggers take about 0.2 s, four players with 1,000 tokens.
- The wording of `Reasons` and of `WaitingAbility.Text` may change.

## 5. Runner checks without `State`
```csharp
public sealed record GameStatusView(
    int TurnNumber, int ActivePlayer, TurnStep Step,
    bool IsPreGame,                 // mulligans still being taken
    bool IsGameOver, int? Winner,   // Winner: seat, or null for a draw / no winner
    string? EndReason);             // once over: the last PlayerLostEvent.Reason, or "left" for a PlayerLeftEvent; else null
public GameStatusView Status { get; }

public sealed record ReplayResult(bool Equal, int Events, string? FirstDifference);
public ReplayResult VerifyReplay();   // RebuildFromLog(Log) compared with the current state by GameSerialization.StatesEqual
```
(The ruling's name `GameStatus` clashes with the existing `GameStatus` enum in state, so the record is `GameStatusView`;
the property is still `Status`.) `FirstDifference` names the first differing top-level state field, for a bug report; it
is a hint, not part of the contract. `VerifyReplay` is read-only.

## 6. The back doors (made internal in 0.3.32)
`InternalsVisibleTo("MtgEngine.Tests")` lets the tests keep using them; the single-assembly gate compiles both projects as
one assembly, so both gates are unaffected.
- `GameEngine.State`.
- the hooks `TestSetLife`, `TestMarkDamage`, `TestMoveObject`, `TestSetCounters`, `TestRollDice`.
- `AddExtraTurn`, `SkipStep`, `FlipCoin` (tests or engine only).
- the test accessors `StagedReplacement`, `StagedCopyChoice`, `SbaBatchDeparted`, and also `StagedActivation`,
  `StagedTriggerTarget`, `StagedActivationRemainderStackId`, `StagedManaChoice`, `StagedOptional`, `StagedSearch` (the
  same kind of test accessor, missed by the step 1 list).

**Stay public, not on the surface:** `Costs` (its helpers take a `GameState`, which a program can no longer get from the
engine; `CheckCard` uses them), `GameEngine.RebuildFromLog` and `GameSerialization` (the runner path is `VerifyReplay`;
anyone holding `Log` already holds the hidden information), and `GameEngine.Cards`.

## 7. Hidden-information audit of `Decisions.cs`
Every request kind, what it shows the seat it is sent to, whether that seat may know it, and (ruling f6653ff item 2) what
its submit path says about an object id the caller sends that the seat may not see.

| Request | Shows its seat | Allowed? | Submit path, hidden id from the caller |
|---|---|---|---|
| `MulliganRequest` | own hand ids, mulligans taken | yes (own hand) | no ids taken |
| `BottomCardsRequest` | own hand ids, count | yes | "Card object N is not in your hand." (id only) |
| `LoopAnswerRequest` | who proposes what, how often; one round as sentences and numbers; the places where this seat gets priority | yes: what was just played before everyone, in names of public objects only; drawn or discarded cards as a number | Round and Place only from `Places`; nothing else named |
| `PriorityActionRequest` | step; each action's object id and definition id: own hand cards, own permanents, own command-zone cards, exiled cards it may play | yes (own or public) | **fixed:** an action not on offer naming an object the seat may not see gets one generic message, `Illegal action <action> for card <id>: not available now (wrong step, tapped, or already used).`, built without looking the object up. Before 0.3.32 `WhyCannotActivate` (`"<Name> #id is not in your hand."`, or whether the card has ability #i) and the cast branch (`"<Name> cannot be cast now…"`, `"…needs a legal target…"`) read the hidden card's definition. |
| `TargetSelectionRequest` | the card being cast (id, definition), legal targets: permanents, players, stack items, each with ward cost | yes: the spell is announced (601.2a) and every option is public | `ValidateTarget` checks the battlefield (or the stack) first: "Target permanent N is no longer on the battlefield." (id only) |
| `ChooseCopyTargetsRequest` | the copied spell, public options | yes | as `TargetSelectionRequest` |
| `ManaPaymentRequest` | the spell's total cost, own pool, the card being cast | yes | no ids taken |
| `AbilityTargetsRequest` | source, description (log text), public options (every legal one, 1.7.0; only affordable ones 1.1.0-1.6.0); 1.3.0: `Sentence` ("Choose the target for X: <the ability's sentence>") | yes | checked against the offered options: "Target … N is not one of the offered legal targets." (id only) |
| `AbilityCostChoiceRequest` | sets of own hand ids (a "discard N" cost; 1.7.0: of an activation or, with `SpellObjectId`, of the spell being cast) | yes | an option index |
| `AbilityManaPaymentRequest` | cost, own pool, allocations | yes | an option index |
| `ManaSourcesRequest` (1.1.0) | the locked total, own pool, own mana sources ({T} and/or sacrifice-self, 1.4.0) with what each makes, a suggestion | yes (own permanents) | option indices only |
| `ManaChoiceRequest` | colors | yes | an option index |
| `ChooseManaMixRequest` (1.24.0) | the amount and the colors | yes (public) | the color or the sum only |
| `TriggerOrderRequest` | ids of own queued triggers, a fixed sentence; 1.24.0: each one's source name, text and cause | yes: a card this seat may not see is "a hidden card" | "Trigger N is not yours to order." (id only) |
| `ReplacementOrderRequest` | opaque entry ids; a sentence naming the event kind and a player (`DescribeProposed`: never a card); 1.24.0: each one's source name and text | yes today; see A-3; a card this seat may not see is "a hidden card" | "Replacement N is not a candidate…" (id only) |
| `DiscardRequest` | own hand ids; 1.7.0: `Reason`, the effect's sentence (null for cleanup) | yes | "Card N is not in hand." (id only) |
| `ChooseObjectsRequest` (1.7.0) | the resolving source's id, public battlefield ids, a count, a sentence | yes (public) | "Object N is not one you can choose." (id only) |
| `ChooseObjectsRequest` with `Ordered` (1.12.0) | own hand ids, a count, a sentence | yes (own hand); only that seat is sent it (401.4) | as the row above |
| `LibraryLookRequest` (1.12.0) | the top cards of the seat's own library and their definitions, which of them it may take, a sentence that names no card | yes: that player looks at them (701.20e); only that seat is sent it | "Card #N is not one you can take." (id only) |
| `AlternativeCostRequest` (1.13.0) | the seat's own permanent or the card it is casting, the costs, the permitting permanent; 1.23.0: why a way can't be used, what it taps | yes (public, or its own card) | "Option N is not offered." / the cost only |
| `ChooseModesRequest` (1.17.0) | the card being cast or the source's id, the printed modes, which can be chosen | yes: a hidden hand card is shown only to its own seat; the reason a mode can't be chosen reads public targets | "Mode N ..." (a number only) |
| `GiftRequest` (1.17.0) | the card being cast, the opponents' seats | yes (its own card) | no ids taken |
| `ChooseXRequest` (1.18.0; 1.25.0 `SourceStackId`, the resolving ability's id, public) | the card being cast or the source's id, its printed cost, the greatest X the seat can pay | yes: only that seat is sent it, and the greatest X reads its own pool and permanents | "X must be 0 to N, not M" (numbers only) |
| `LibraryLookRequest` with `Groups` (1.18.0) | the revealed cards, which of them fit each kind, where they may go | yes (revealed to everyone, 701.20a) | no ids taken |
| `ProliferateRequest` (1.14.0) | the resolving source's id, every permanent and player with a counter, a sentence | yes (counters are public, 122.1) | "Object #N is not a permanent with a counter." (id only) |
| `ChooseWordRequest` (1.12.0) | the resolving item's id, every colour or creature type, a sentence | yes (public) | no ids taken |
| `ScryRequest` (1.9.0) | the top cards of the seat's own library and their definitions, a count, a sentence | yes: the scrier looks at them (701.22a); only that seat is sent it | "Card #N is not one of the cards you are scrying." (id only) |
| `DeclareAttackersRequest` / `DeclareBlockersRequest` (1.26.0: `MustAttack`, `Suggested`, from public marks and costs) | own creatures, public attackers | yes | `ValidateAttacker` / `ValidateBlock` check the battlefield and control first: "Attacker N is not on the battlefield." (id only); a name only for a permanent |
| `OrderBlockersRequest` | public creatures | yes (slated for removal) | the current blockers' ids only |
| `SearchLibraryRequest` | every card of the searched library in order, which are eligible; 1.3.0: `CardDefinitions` (each card's definition id, same order) and `Sentence` ("Find up to one basic Plains card. Reveal it and put it into your hand, then shuffle.") | yes: the searcher looks at the whole library (701.23a); `library` accepts `you` only today (O-21); only the searcher is sent it, and only while it is pending | checked against `Eligible`: "Card #N doesn't match the search (701.23a)." (id only) |
| `ArrangeLibraryTopRequest` / `AssignFoundCardsRequest` | the cards it found; 1.3.0: `CardDefinitions` for them | yes (own search) | checked against the found cards (no names) |
| `CommanderZoneChoiceRequest` | own commander's id and name, including at 903.9b as it would be drawn or put into its library | yes: the rule gives the owner this choice, so the owner learns it | no ids taken |
| `OptionalEffectRequest` | the resolving item and the effect's sentence | yes (public) | no ids taken |
| `FreeCastRequest` (1.22.0) | the resolving source's id, own hand card ids with their definitions and mana values | yes (own hand); only that seat is sent it | "Option N is not offered." (the index only) |
| `EntryChoiceRequest` (1.2.0) | the entering card (its definition: it is about to be public), and as options own hand card ids (a reveal), battlefield permanent ids (a copy; since 1.20.0 also `EntryKind` `enchant`, §4o), or names (a type, a color, since 1.21.0 a `word`, §4p) | yes (own hand, public battlefield) | checked against `Options`: "'N' is not one of the reveal options." (the id only) |

**Findings:**
- **A-1 (leak, fixed): `Pending` is one public property.** A program that reads it while another seat is deciding sees
  that seat's request: its hand ids in a mulligan or discard, its whole library in a search. Fix: `PlayerSeat.Pending()`
  (and the runner's `PendingFor`), `Pending` runner-only.
- **A-2 (runner rule, not a code leak): the seed.** The engine's one RNG, seeded from `NewGameOptions.Seed`, decides
  every shuffle, die and coin. A program that knows the seed can work out every library. The seed is not in any view or
  request; the runner must not give it to a player program (section 8). The `Log` carries RNG states too (runner-only).
- **A-3 (latent, open item O-37): self-entry replacement ids encode an object id.** `CandidateReplacementIds` for a
  card's own entry replacements (and `CommanderReturnId`) are computed from the moving object's id, which can be a hidden
  card's id. Today the request goes only to that card's owner, who may know it, so nothing leaks. It becomes a leak if a
  seat other than the owner ever orders replacements for a card moving out of a hidden zone (O-21). The ids are opaque.
- **A-4 (limit, closed in 1.24.0):** `TriggerOrderRequest` and `ReplacementOrderRequest` gave opaque ids without per-id
  descriptions. `Items` (§4s) now says what each one is. Answering in the presented order is always legal.
- **A-5 (leak, fixed in 0.3.32, ruling f6653ff item 2): rejections named hidden cards.** See the `PriorityActionRequest`
  row. Every other submit path that takes an object id from the caller says only the id (column 4).
- **A-6 (leak, fixed, ruling f6653ff item 1): any seat number.** `ViewFor`/`PendingFor` take any seat and
  `SubmitDecision` checks only the seat the response claims. Fix: the `PlayerSeat` handle; those three are runner-only.

## 8. Determinism
What the engine promises to a player program and a runner:
- **Same inputs, same game.** The same `NewGameOptions` (decklists, seed, seats, mode, the same card database) and the
  same sequence of answers give the same log, byte for byte, and the same `PlayerView` for each seat at each point. The
  engine reads no clock, network, file or unseeded randomness (I1); every random result comes from its own RNG
  (`RngState`, seeded with `Seed`) and is logged (I8).
- **The seed.** One seed decides the opening shuffle of every library and every later shuffle, die roll and coin flip,
  in log order. Two games with the same seed and decklists start with the same libraries. Players' own randomness (a bot
  choosing at random) must come from the player's own RNG, never the engine's: then a game record is (options, answers).
  The runner keeps the seed from player programs (A-2).
- **Across platforms.** The 1,000-game digest is pinned and is the same on every run (no per-process string hashing
  reaches the log). This repo's CI runs on Linux only. `mtg-play`'s CI already runs 1,000 four-deck games on Windows and
  Linux and compares the records byte for byte; the one difference it found was the log text's line ending
  (`GameSerialization.LogToJson` wrote the OS newline, `\r\n` on Windows). Since 0.3.32 the log text always uses `\n`
  (the bytes on Linux are unchanged). A difference across platforms is an engine bug.

## 9. Versioning and delivery
- `PlayerApi.Version` is in `MtgEngine.dll`. This file states what each version promises.
- Delivered as `dist/engine-player-<engine version>/` (`MtgEngine.dll`, its `.deps.json`, this file, `README.md`,
  `SHA256SUMS` covering every file including `README.md`), built from the same commit as the checker folder. The reviewer
  relays it to `mtg-play`.
- **Promised:** the members in section 1, their meaning, the hidden-information invariant (section 2), the card-facts
  rule (2a) and determinism (section 8), within a major version.
- **Not promised:** anything named engine-internal; the text of `Rejection.Reason`, `Description` strings, `CardFactsView.Text`
  and target labels (for humans and logs); the numeric values of object, stack, trigger and replacement ids (opaque, compare
  for equality only); which game state a given seed produces across engine versions (a rules fix can change a game).
- A surface change that is **not additive** requires a ruling. An additive one is a minor bump noted in `CHANGELOG.md`.

## 10. Tests (`PlayerSurfaceTests`)
- **Non-interference** (fuzz games seeds 0–49 with 4 players, four-deck games seeds 0–9; every 25th decision; every seat):
  the view serialized canonically equals the view of the same state with that seat's hidden cards permuted (commander
  cards keep theirs, 903.3), and no hidden id appears in it. At the same points: `PendingFor`/`PlayerSeat.Pending`
  routing, the handle rejecting a response for another seat (both ways, nothing logged), rejection probes naming hidden
  ids on every submit path the pending request has (byte-identical reasons after the permutation), and every 10th point
  `CardFacts` for every definition in the game (same answer after the permutation; own deck always; opponent-only hidden
  never). Ablations: an opponent hand card's definition id in the view; the named rejections; facts for any loaded card.
- **Payable/Affordable agreement** (the same games, every 40th decision): payable actions complete without a mana
  rejection; not-payable casts are rejected for mana; affordable plans followed on a fork then the action succeeds;
  not-affordable casts stay unpayable after activating every {T}-only source in every colour combination. Ablation: a
  plan one step short.
- The new offers' log change, bounded (fuzz seeds 0–49, each run with the offers hidden and shown): the same events, except
  logged priority requests that list extra `ActivateAbility` entries (each offered with a plan); without them the request
  and its response are byte-identical.
- **Combat preview** (`PreviewTests`, 1.5.0): bushido (Konda, Devoted Retainer), first strike with SBA after each step and
  removal from combat, double strike, trample, deathtouch and lifelink, commander damage (704.6c), 616.1 both orders, another
  seat's combat next turn, an attack trigger's target, hidden triggers left out, an unexpected request stopping honestly,
  rejections (a hidden id named generically), `PreviewBlocks` against the engine's own request; each compared with the game
  played with the same defaults, and the real engine checked unchanged after every preview (I24). Non-interference: the same
  answer with every hidden card permuted. Every engine field named by reflection; staging clear at every allowed point of the
  four-deck and fuzz games; the log readers listed (IL). Ablations: the run on the real engine, no redaction and no drop, the
  drop off, bushido dropped, the first-strike step skipped, the last-listed 616.1 order, commander damage read early, the
  flying check removed.
- `VerifyReplay` and `Status` on fuzz games (and a changed life total found as `players`); the log text without `\r`
  (ablation: the OS newline kept); the version and the handle.
