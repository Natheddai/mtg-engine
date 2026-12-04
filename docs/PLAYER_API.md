# Player surface (`PlayerApi` 1.0.0): written walkthrough

Status: **proposal, step 1 of ruling f6a4b8c.** No code yet. The reviewer and the Second Opinion read this; step 2
builds exactly what is approved here. Once built, this file is the surface's documentation and ships in
`dist/engine-player-<engine version>/`.

**Who it is for:** a *player program* (a bot in `mtg-play`, or later a UI) that plays one seat, and the *runner* that
hosts a game and hands each seat its view. The engine cannot stop code in the same process from using reflection, so
"hidden" here means that **a player program that uses only this surface cannot see what its seat may not know**. It is
protection against accidental cheating, not against hostile code.

## 0. Trust model in one paragraph
The **runner** owns the `GameEngine`. It gives each player program only: that seat's `PlayerView`, the pending request
when (and only when) it is addressed to that seat, and a way to submit an answer. Two members stay public for the runner
and are **runner-only** because they carry hidden information: `Log` (I8) and `Pending` (it may be addressed to another
seat, finding A-1 below). The seed is runner-only too (section 8).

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
| `GameEngine.SubmitDecision(DecisionResponse) → SubmitResult` | Answer the pending request. `SubmitResult.Ok`, or `Rejection.Reason` (I15: illegal answers are rejected, never thrown). | The only way a game moves. |
| `GameEngine.LeavePlayer(int seat)` | A player concedes or leaves (104.3a, 800.4a). | The runner needs a timeout/concede path. |

**Playing a seat (player program)**
| Member | Meaning | Why |
|---|---|---|
| `GameEngine.ViewFor(int seat) → PlayerView` | **New.** Everything that seat may know now (section 2). | Replaces reading `State`. |
| `GameEngine.PendingFor(int seat) → DecisionRequest?` | **New (fix for A-1).** The pending request if it is addressed to `seat`, else `null`. | `Pending` can show another seat's hand or library. |
| every `DecisionRequest` / `DecisionResponse` record in `Decisions.cs`, and the records they carry (`AvailableAction`, `TargetOption`, `Target`, `ManaAllocation`, `AttackerOption`, `AttackerInfo`, `BlockerOption`, `AttackAssignment`, `BlockAssignment`) | The decision protocol: each request lists every legal answer; the program picks one. | Already shaped for this. |
| `AvailableAction.Payable` | **New** (section 4). | So no program re-derives costs. |
| `SubmitResult`, `Rejection` | The answer's outcome. | |
| the value types those records use: `TurnStep`, `PriorityActionType`, `TargetType`, `Zone`, `ManaColor`, `ManaCost`, `ManaPool` (fields, `Total`, `CanPay`, `ForColor`) | | |
| JSON: the `$type` discriminators on requests and responses | A program in another language can use the same protocol over JSON. | |

**Runner checks**
| Member | Meaning | Why |
|---|---|---|
| `GameEngine.Status → GameStatusView` | **New** (section 5). | The runner's loop without `State`. |
| `GameEngine.VerifyReplay() → ReplayResult` | **New** (section 5). | The record check without `State`. |
| `GameEngine.Log` | **Runner-only: contains hidden information (I8)** (every card drawn, every shuffle's result, the RNG state). | A record needs the log digest and counts. |
| `GameEngine.Pending` | **Runner-only**: the pending request whoever it is for. | The runner routes it with `PendingFor`. |

**Slated for removal (on the surface in 1.x, removed in 2.0.0):** `OrderBlockersRequest`/`OrderBlockersResponse`. They model the damage-assignment order that the current CR 510.1c–d
removed (O-2). A program must answer it (any order is legal) but should not build anything on it. When O-2 is done, a
divided-damage request replaces it: a major version.

**Everything else that is public is engine-internal** and may change without a version bump: all `GameEvent` records,
`GameState` and its records (`PlayerState`, `GameObject`, `StackItem`, …), `CardDefinition` and the DSL types, `Costs`,
`EffectHooks`, `GameSerialization`, `ReplacementEngine`, `Selectors`, `Describe`, the checkers, `GameEngine.Cards`, and
`GameEngine.RebuildFromLog`. Section 6 makes the dangerous ones internal; the rest stay public for the checker and tests
and are named here as not promised. `DecisionRequest.Kind` (a string) is engine-internal; use the record type or `$type`.

## 2. `PlayerView ViewFor(int seat)`
An immutable snapshot built on demand from current state (never stored in state, never logged: I2, I8 unaffected). Built
by one function, `PlayerViews.Build(GameState, CardDatabase, int seat)`, which reads characteristics only through the
existing layer functions (I10, I21). All lists are in a fixed order (zone order, or ascending id where a zone has no
order), so the same state always gives the same view.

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
    ImmutableArray<CommanderCastView> CommanderCasts);          // 903.8: casts from the command zone (the tax is 2 per cast)

public sealed record CardView(int ObjectId, string DefinitionId);
public sealed record CommanderDamageView(int CommanderKey, string DefinitionId, int Amount);
public sealed record CommanderCastView(int CommanderKey, string DefinitionId, int Casts);

public sealed record PermanentView(
    int ObjectId, string DefinitionId, int Owner,
    int Controller,                      // the derived controller (I23)
    bool Tapped, bool SummoningSick,     // SummoningSick: 302.6, as the engine decides it for attacks and {T} costs
    int Damage, bool IsToken, int PlusOneCounters,
    int? AttachedToObjectId, int? AttachedToPlayer,    // 301.5c / 701.3; null when not attached (stale hosts read as null)
    ImmutableArray<int> AttachedHere,                   // objects attached to this one
    // derived characteristics, from the layer pass (613):
    ImmutableArray<string> Types, ImmutableArray<string> Subtypes, ImmutableArray<string> Colors,
    int? Power, int? Toughness,          // null unless it is a creature now
    ImmutableArray<string> Keywords,     // effective keywords after layer 6 (abilities removed → empty)
    ManaCost? WardCost,                  // 702.21: the ward cost a spell or ability of an opponent must pay; null = no ward
    int? CommanderKey);                  // set on a commander card (903.3), command-zone mode

public sealed record StackItemView(
    int StackId, StackItemKind Kind, string DefinitionId, int Controller,
    int? SourceObjectId,                 // the source if it is still a public object; null if it left to a hidden zone
    ImmutableArray<Target> Targets, bool IsCopy, bool AsAdventure,
    string? Description);                // a triggered ability's name / the ability's sentence; null for a spell
```

Field notes, in Magic terms:
- **Own seat**: the hand is the only place a view shows cards in a hidden zone. Library size, not contents. "Counters"
  on a player: the engine has poison counters only (always 0 today, no producers); other player counters are later
  vocabulary.
- **Other seats**: hand size and library size only. Never an id.
- **Command zone** (903.1, a public zone): per owner. **Commander damage**: shown for every seat (public, 903.10a).
- **Battlefield**: every permanent, every seat. `Keywords` carries keyword names; v1 carries one keyword parameter,
  `WardCost`, because that is the one a program needs to judge a cast (section 4). Other parameters are a later minor.
- **Stack**: every item. `SourceObjectId` is null if the object with that id is no longer in a public zone. Today a
  stack item keeps its source's old id (a new object gets a new id, 400.7), so the id never names a hidden card; the null
  rule is a guard for future changes.
- **Graveyards**: public, ordered. **Exile**: the engine has no face-down exile, so every exiled card is face up and
  listed. The first slice that adds a face-down card (e.g. foretell, manifest) must filter it here: the non-interference
  test then needs a face-down case. Recorded as an obligation in `ARCHITECTURE.md` in step 2.
- **Revealed information** (a card revealed by a search with `reveal`, `CardsRevealedEvent`): **not in v1's view.** A
  program that wants it reads nothing today; a later minor version adds it (with `EventsFor`, section 3).
- **Not in v1**: queued triggers (not yet on the stack), continuous and replacement effects as entries, combat
  declarations as a structure (attacking/blocking flags per permanent are a cheap later minor), play permissions from
  exile (they show up as `CastSpell` actions in the priority request, which is what a program needs).

**The invariant:** no object id of a card in a hidden zone (any library; another seat's hand) appears anywhere in
`ViewFor(seat)`, and the view does not change when the identities of the cards in those zones change. Step 2's
non-interference test is the proof (ruling, step 2).

## 3. `ViewEvent`s: deferred to a later minor version
v1 does **not** ship `EventsFor(int seat, int sinceIndex)`. Reasons: classifying the engine's ~70 event types by who may
see what (draws, searches, reveals, shuffles, 616.1 facts) is its own audited slice, and a bot can play from `PlayerView`
plus its own requests. When it comes it is additive (1.x). Until then, a program that wants history keeps its own views.

## 4. `AvailableAction.Payable`
`AvailableAction` gains `[property: JsonIgnore] bool Payable` (default `true` so old construction sites compile). It is
never serialized; requests are not in the log, and the log bytes cannot move (the 1,000-game digest stays the same).

What it means, by action, always against the seat's **current mana pool** (`ManaPool.CanPay`), with the engine's own totals:
| Action | `Payable` = |
|---|---|
| `Pass`, `PlayLand` | true |
| `CastSpell` | `Costs.CastTotal(state, cards, seat, objectId)` is payable: printed cost, cost modifiers, the commander tax from the command zone (903.8). **Untargeted.** |
| `CastAdventure` | `Costs.SpellTotal(…, the Adventure's definition, no targets)` is payable. |
| `ActivateAbility` | true: the engine already offers an activation only if it can be completed, with at least one target whose total (ward included) is payable (`AvailableAbilities`). Computed anyway with `Costs.AbilityTotal` so the agreement test checks it. |
| `ActivateManaAbility` | true: mana abilities in the current vocabulary have no mana cost; computed with the same function for the test. |

What it does **not** promise:
- **Mana not yet made.** Untapped lands and other mana sources are not counted: a spell that needs you to tap two lands
  first is not payable now. A program activates mana abilities first (as the engine's rejection message says).
- **Ward and other target-dependent costs.** A payable *targeted* cast can still meet a ward cost after its targets are
  chosen (702.21a); if the pool cannot pay the new total, the engine rejects the payment. That is the program's risk.
  The information to judge it is on the view: `PermanentView.WardCost`, and `TargetOption.WardCost` on the target request.
- Non-mana costs and timing are already conditions of being offered.

## 5. Runner checks without `State`
```csharp
public sealed record GameStatusView(
    int TurnNumber, int ActivePlayer, TurnStep Step,
    bool IsPreGame,                 // mulligans still being taken
    bool IsGameOver, int? Winner,   // Winner: seat, or null for a draw / no winner
    string? EndReason);             // why it ended: the last PlayerLostEvent.Reason, or "left" for a PlayerLeftEvent
public GameStatusView Status { get; }

public sealed record ReplayResult(bool Equal, int Events, string? FirstDifference);
public ReplayResult VerifyReplay();   // RebuildFromLog(Log) compared with the current state by GameSerialization.StatesEqual
```
(The ruling's name `GameStatus Status` clashes with the existing `GameStatus` enum in state, so the record is
`GameStatusView`; the property is still `Status`.) `FirstDifference` names the first differing top-level field, for a
bug report; it is a hint, not part of the contract. `VerifyReplay` is read-only.

## 6. The back doors
Made **internal** in step 2 (`InternalsVisibleTo("MtgEngine.Tests")` already exists; the single-assembly gate compiles
both projects as one assembly; both gates are unaffected):
- `GameEngine.State`.
- the five hooks `TestSetLife`, `TestMarkDamage`, `TestMoveObject`, `TestSetCounters`, `TestRollDice`.
- the other state-changing members that no player or runner should call: `AddExtraTurn`, `SkipStep`, `FlipCoin`
  (tests or engine only today).
- the test accessors `StagedReplacement`, `StagedCopyChoice`, `SbaBatchDeparted`.

**Stay public, not on the surface:** `Costs` (its three helpers take a `GameState`, which a program can no longer get
from the engine; `CheckCard` uses them), `GameEngine.RebuildFromLog` and `GameSerialization` (the runner path is
`VerifyReplay`; anyone holding `Log` already holds the hidden information), and `GameEngine.Cards`.
`LeavePlayer` is public **and** on the surface (section 1).

## 7. Hidden-information audit of `Decisions.cs`
Every request kind, what it shows the seat it is sent to, and whether that seat may know it.
| Request | Shows its seat | Allowed? |
|---|---|---|
| `MulliganRequest` | own hand ids, mulligans taken | yes (own hand) |
| `BottomCardsRequest` | own hand ids, count | yes |
| `PriorityActionRequest` | step; each action's object id and definition id: own hand cards, own permanents, own command-zone cards, exiled cards it may play | yes (own or public) |
| `TargetSelectionRequest` | the card being cast (id, definition), legal targets: permanents, players, stack items, each with ward cost | yes: the spell is announced (601.2a) and every option is public |
| `ChooseCopyTargetsRequest` | the copied spell, public options | yes |
| `ManaPaymentRequest` | the spell's total cost, own pool, the card being cast | yes |
| `AbilityTargetsRequest` | source, description, public options (only payable ones) | yes |
| `AbilityCostChoiceRequest` | sets of own hand ids (a "discard N" cost) | yes |
| `AbilityManaPaymentRequest` | cost, own pool, allocations | yes |
| `ManaChoiceRequest` | colors | yes |
| `TriggerOrderRequest` | ids of own queued triggers, a fixed sentence | yes (opaque ids, no card information) |
| `ReplacementOrderRequest` | opaque entry ids; a sentence naming the event kind and a player (`DescribeProposed`: never a card) | yes today; see A-3 |
| `DiscardRequest` | own hand ids | yes |
| `DeclareAttackersRequest` / `DeclareBlockersRequest` | own creatures, public attackers | yes |
| `OrderBlockersRequest` | public creatures | yes (slated for removal) |
| `SearchLibraryRequest` | every card of the searched library in order, which are eligible | yes: the searcher looks at the whole library (701.23b); `library` accepts `you` only today (O-21) |
| `ArrangeLibraryTopRequest` / `AssignFoundCardsRequest` | the cards it found | yes (own search) |
| `CommanderZoneChoiceRequest` | own commander's id and name, including at 903.9b as it would be drawn or put into its library | yes: the rule gives the owner this choice, so the owner learns it |
| `OptionalEffectRequest` | the resolving item and the effect's sentence | yes (public) |

**Findings:**
- **A-1 (leak, fixed in step 2): `Pending` is one public property.** A program that reads it while another seat is
  deciding sees that seat's request: its hand ids in a mulligan or discard, its whole library in a search. With `State`
  internal, hand ids alone carry no definition, but a search request carries every library id of that player and the
  priority request carries own-hand definition ids. Fix (not commit path): `PendingFor(seat)`, and `Pending` documented as
  runner-only. Test in step 2: across the fuzz games, `PendingFor(s)` is null whenever `Pending.PlayerIndex != s`.
- **A-2 (runner rule, not a code leak): the seed.** The engine's one RNG, seeded from `NewGameOptions.Seed`, decides
  every shuffle, die and coin. A program that knows the seed can work out every library. The seed is not in any view or
  request; the runner must not give it to a player program (section 8). The `Log` carries RNG states too (runner-only).
- **A-3 (latent, open item O-37): self-entry replacement ids encode an object id.** `CandidateReplacementIds` for a
  card's own entry replacements (and `CommanderReturnId`) are computed from the moving object's id, which can be a hidden
  card's id (a card entering from hand, a commander being drawn). Today the request goes only to that card's owner, who may
  know it, so nothing leaks. It becomes a leak if a seat other than the owner ever orders replacements for a card moving
  out of a hidden zone (e.g. a card put onto the battlefield from another player's library, O-21). Recorded, no code now;
  the ids are documented as opaque.
- **A-4 (limit, not a leak):** `TriggerOrderRequest` and `ReplacementOrderRequest` give opaque ids without per-id
  descriptions, so a program cannot tell which trigger is which. Answering in the presented order is always legal. A
  later minor version can add per-id sentences.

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
- **Across platforms.** The 1,000-game digest is pinned in CI and is the same on every run (so no per-process string
  hashing reaches the log). CI runs on Linux only; **Windows-vs-Linux equality is not yet
  tested by this repo.** `mtg-play` comparing logs or `VerifyReplay` digests across platforms is the check, and a
  difference is an engine bug.

## 9. Versioning and delivery
- `PlayerApi.Version` is in `MtgEngine.dll`. This file states what each version promises.
- Delivered as `dist/engine-player-<engine version>/` (`MtgEngine.dll`, its `.deps.json`, this file, `README.md`,
  `SHA256SUMS` covering every file including `README.md`), built from the same commit as the checker folder. The reviewer
  relays it to `mtg-play`.
- **Promised:** the members in section 1, their meaning, the hidden-information invariant (section 2) and determinism
  (section 8), within a major version.
- **Not promised:** anything named engine-internal; the text of `Rejection.Reason`, `Description` strings and target
  labels (for humans and logs); the numeric values of object, stack, trigger and replacement ids (opaque, compare for
  equality only); which game state a given seed produces across engine versions (a rules fix can change a game).
- A surface change that is **not additive** requires a ruling. An additive one is a minor bump noted in `CHANGELOG.md`.

## Step 2 plan (for the reviewer's go)
Code: `PlayerApi.cs` (version, views, `PlayerViews.Build`), the `GameEngine` members above, `Payable` filled where
`PriorityActionRequest` is built, the internals in section 6. Tests: non-interference (seeds 0–49 × 4 players and the
four-deck seeds 0–9; several points per game; every seat; plus the hidden-id scan and its ablation), `Payable` agreement
with its ablation, `PendingFor` routing, `VerifyReplay` on the fuzz games. Then cut 0.3.32 with both `dist/` folders, the
DECISIONS entry (D64, hidden-information design), ARCHITECTURE, HANDOFF Roles, CHANGELOG, report.

**Questions for the reviewer:**
1. A-1's fix (`PendingFor`) is an addition the ruling did not list. Accept it on the surface?
2. `GameStatusView` instead of the ruling's `GameStatus` (name clash). Accept?
3. `AddExtraTurn`, `SkipStep`, `FlipCoin` and the three staged-state accessors also become internal (beyond the five
   `Test*` hooks). Accept?
