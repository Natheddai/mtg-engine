# Walkthrough — E8b: look at the top cards, pay as it resolves, choose a colour or type

**Design only.** Ruling `ENGINE-2026-12-23-e8b-library-payment-colour`. Code read at `f4da175` (E7b at `5078e4c`). Row numbers are the ruling's.

## 1. Requests (PlayerApi: next free minor; additive)
All go only to the ability's controller (`PendingFor`). A cancel is rejected (I15).

| Step | Request |
|---|---|
| 1 | **New `LibraryLookRequest`**: `SourceObjectId, Count, Cards` (top first), `Eligible, MaxTake, MayGraveyard, Description`, `CardDefinitions` (never serialized, as scry). Answer `LibraryLookResponse(Take, ToGraveyard)`. Asked even with nothing eligible: it is how the player sees the cards (701.20e). Fewer than N: those there are. Empty library: not asked |
| 2, 3 | `OptionalEffectRequest`; then `ManaSourcesRequest` only if the pool can't pay; then `AbilityManaPaymentRequest` only if there's more than one way to pay. The last two gain `SourceStackId`, omitted when null: set = paid during resolution (then `AbilityIndex` is null on the first, -1 on the second) |
| 5, 8 | **New `ChooseWordRequest`**: `SourceStackId, WordKind` (`color`/`creatureType`), `Options, Description`. Answer `ChooseWordResponse(Choice)`. Options are the entry choice's own lists (105.4; 205.3m) |
| 7 | `ChooseObjectsRequest` with new `Ordered` (omitted when false): options = your hand, `Chosen[0]` ends on top (401.4). Asked when the hand exceeds M, or two or more cards go |

`AutoAdvanceCore` must stop on both new types and on `ManaSourcesRequest`.

## 2. Hidden information
| Moment | Looking player | Other seats | Log (runner only) |
|---|---|---|---|
| Row 1 asked | the cards, through the request | nothing | the request, once answered |
| Taken | card in hand | hand and library sizes; the reveal is public (701.20a) but no view shows it: O-46, unchanged | `CardsRevealedEvent`, then the move |
| Rest to bottom | which cards, **not their order** | nothing | new `LibraryBottomedEvent(Player, Bottom, NewRngS)` |
| Into the graveyard | public | public | routed move |
| Left on top | knows it (Horn ruling 2017-08-25) | not revealed | no event |
| Row 7 | own hand and order | sizes only (401.4) | draws, routed moves |

- **The reveal ends** once the card is in hand, a new object in a hidden zone (400.7). Bottomed cards are reordered, so none stays known (701.20d).
- **Random order:** drawn from `State.Rng` and stated with the new stream state (I8, as `DiceRolledEvent`). Not `LibraryShuffledEvent`: the library isn't shuffled (701.24a). No cards left: no event.
- `Description` names no card.
- **Preview (I24):** a trigger with a look is `ReadsHiddenOrRandom`: left out and flagged. An object already on the stack may reach a question in the sandbox, whose library is placeholders: take nothing; first M cards; first word; pay with suggested sources, first allocation (as `AttackCostRequest`), named in `Choices`. The player is never asked; the real library is never read.

## 3. Payment (118.12, 118.3, 608.2g, 605.3a-b)
1. At `pay`, `OptionalPossible` = `AffordableWithSources`. False: not offered, counts as declined (INT-49).
2. "No": declined. "Yes": sources, then allocation, staged in `_resolutionPay`. **Nothing of the payment is committed yet**.
3. Commit: `CommitSources(chosen, ResolutionPayTail)`: each source's facts, `ManaPoolSetEvent`, the next effect. A Treasure's sacrifice may pause (616.1); the rest rides the tail, as in D75.
- **Sources:** the planned set, {T}-only and sacrifice-self (R-7's limit, unchanged) plus the pool.
- **A mana ability can** tap or sacrifice permanents, even the attacker, and make triggers that wait until resolution ends (603.3). **It can't** change the cost or the answer already given. Extra mana stays in the pool (106.4).
- **"If you do"** is today's `ifYouDid`: it reads the choice to pay, not what then happened (118.12).
- **"When you do"** is node `reflexive`, `when: {paid: true}`, skipped when declined. When reached it queues one trigger (603.12, 603.12a) in state (I7), citing the payment's Seq and carrying the trigger object. It goes on the stack at the next priority (603.3), so players can respond. It uses E7a's attach: Equipment or creature gone, nothing moves (400.7, 701.3b). E8a row 10 must not double it (603.2d).
- Declined or impossible: no draw, trigger or mana event.

## 4. Resume (I18)
| Pause | Staged | Read again at the answer |
|---|---|---|
| Look | `_effectChoice`: run, effect, next | top N, filter, chosen type |
| Taken card's move (616.1, or 903.9b for a commander) | `LookRestTail`: looked-at ids minus taken | which are still in the library; the RNG |
| Pay | run, cost, chosen sources | offered sources, pool |
| Choose word | `_effectChoice` | the options; the answer goes into the run (`ChosenWord`) |
| Put back | `_effectChoice` | the hand |

- **Row 1 in a list:** later effects wait behind `LookRestTail`.
- **Row 7 meeting a 616.1 choice:** the draw stages its own remainder with the list as tail. The put-back question is built from the hand after all draws. Moves run last-chosen first, so `Chosen[0]` ends on top; a 903.9b pause between them keeps the rest in `MoveListRemainder`. Fewer than M cards: all of them (609.3). An empty-library draw loses the game only after the put-back (704.3).
- **Replay (I4):** the applier folds stated facts only, the bottom order, RNG state, bound colour and queued trigger included.
- **A player leaves (800.4a):** the asked player: the question is dropped as declined and the tail runs (INT-11). Another: the question is re-asked; a payment no longer possible counts as declined.

## 5. The other rows
- **Row 4, `gainsLife` (119.9):** (a) A committed `LifeChangedEvent` that raises the total, on the direct and `LifeResume` paths. (b) `DetectDamage`: once per lifelink **source** in the damage group, amounts summed. Gaining 0 or prevented damage: none.
- **Row 5:** after the choice, the group is matched once by derived colours and locked (611.2c). The entry stores `protection:<colour>`; today's readers (702.16b-f, 704.5n) are unchanged. Target gone: nothing happens, nothing is asked (608.2b).
- **Row 6:** later effects name the same target.
- **Row 8:** the count is read after the choice (608.2h). Zero matches: no event.
- **`{"chosen": ...}` in an effect** binds to the run's `choose` if the list has one before it, else to the source's entry choice (607.2d). Both of one kind: refused by name. Source gone: read from its logged entry event (608.2h). No choice: matches nothing.

## 6. Card table
| Card | DSL |
|---|---|
| Dáin's Company | enters: `lookTop` `count: 4, take: {filter: {of: card, anySubtypes: [Dwarf, Equipment]}, upTo: 1}, rest: "bottomRandom"`. |
| Herald's Horn | your upkeep: `lookTop` 1, filter `types: [Creature], subtypes: [{chosen: creatureType}]`, `rest: "top"` |
| Gathering Stone | two triggers (enters; your upkeep), same effect: `lookTop` 1, filter `subtypes: [{chosen: creatureType}]`, `rest: "topOrGraveyard"` |
| Dawn of Hope | `on: gainsLife` (you): `pay {mana: "{2}"}` optional; `draw` 1 `ifYouDid` |
| Ancestral Katana | attacks `alone`, `anySubtypes: [Samurai, Warrior]`: `pay {1}` optional; `reflexive {when: {paid: true}, ability: {effects: [attach self to triggerObject]}}` |
| Brave the Elements | `choose: color`; `grantKeyword protection, from: {colors: [{chosen: color}]}` on each creature you control with `colors: [W]` |
| Feat of Resistance | `targetCreatureYouControl`: `addCounters` 1; `choose: color`; the same `grantKeyword` on the target |
| Brainstone | `draw` 3; `moveZone` `count: 2, destination: libraryTop, target: {of: card, zone: hand, mode: chosen, controller: you}` |
| Orcrist | equipped creature deals combat damage to a player: `choose: creatureType`; `createToken` Treasure, `count` = creatures you control of `{chosen: creatureType}` |

Refused by name: `rest: top` or `topOrGraveyard` with N > 1; taking more than one card; `pay` with anything but mana, or not optional; `ifYouDid` after a `choose`. All nine cards are covered in full; Dáin's Company needs E8a F4.
