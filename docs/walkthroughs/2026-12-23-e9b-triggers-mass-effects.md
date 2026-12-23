# Walkthrough — E9b: triggers, targets and mass effects

**Design only.** Ruling `ENGINE-2026-12-23-e9b-triggers-mass-effects`. Code read at `7e0817f` (0.3.56 / DSL 0.39). Row numbers are the ruling's.

## 0. Probe results
| Probe | Result |
|---|---|
| Michiko's **trigger** (row 8) | **Already loads**: `source: {of: any, controller: opponent}, recipient: {of: player, controller: you}, amountAtLeast: 1`. `DetectDamage` groups it per (source, recipient) in one event, combat or not, spells included. Read in code, not played (check-card's smoke game has no opponent damage). Missing: "that player" |
| Michiko's sacrifice (row 9) | No wording works (10 tried): `sacrifice` acts on its own source only |
| Auron's power (row 6) | No wording works: `stats.value` is integers only, `<` is unknown. `until: sourceLeaves` already passes for `controller: opponent` |
| Ori (row 2) | `destroyAll` isn't legal in a trigger; no amount kind for "this way" (6 tried) |
| Printed myriad (row 4) | The keyword expands correctly; only the implemented-nodes list refuses it |

## 1. Proliferate (701.34a, 122.1)
- **Asked:** new `ProliferateRequest(SourceObjectId, Permanents, Players, Description)`, to the ability's controller, on resolution. Answer `ProliferateResponse(Permanents, Players)`: any subset, both may be empty. `ChooseObjectsRequest` doesn't fit: exact count, objects only. PlayerApi: next free minor, additive.
- **Offered:** battlefield permanents with any counter (`PlusOneCounters`, `HoneCounters`, `Counters`), whoever controls them, hexproof or not (no target); living players with poison, the only player counter modelled. Nothing to offer: not asked.
- **Logged:** `DecisionLoggedEvent` (I8), then one existing `CounterChangedEvent` per permanent and kind, through `NamedCounters.Changed`, count + 1 read at the answer.
- **Players:** new `PlayerCounterChangedEvent(Player, Kind, NewCount)`. Proliferate becomes the first poison producer, so 704.5c joins `RunSbaOnce` beside 704.5a (closes O-40). No card gives the first poison counter yet: tests seed it through the same event.
- **Pause:** `_effectChoice`; options recomputed at the answer (I18). A player leaves: controller, the ability is gone; another, re-asked without them. Preview (I24): chooses nothing, named in `Choices`.

## 2. Ori: the number destroyed (701.8a-b, 608.2h)
- `destroy` with `mode: each`, in a triggered list, then `gainLife` with amount `{kind: destroyedThisWay}`.
- Victims are matched once, indestructible left out (702.12b), moved in one trigger group (603.10a) by `ContinueMoves` + `CloseGroupTail`, as the blink's exile. Replacement sources go last, as `destroyAll` does: an enchantment that replaces the others' moves may itself be a victim.
- **The count** is read from the log when `gainLife` is reached: this effect's committed moves off the battlefield (cause = this stack item, reason "destroyed", after the effect began). Never the matched number (I3), never staged across a 616.1 pause (I18).
- **It counts permanents that went elsewhere**, e.g. to exile (Fumigate ruling 2024-11-08, same wording).
- One life-gain event; none for 0.

## 3. Hammers: a target per opponent (603.3d, 115.1d, 115.6, 608.2b)
- DSL: `tap`, target `{mode: target, of: permanent, types: [Creature], controller: eachOpponent, quantity: {kind: upTo, n: 1}}`.
- **Offered:** `TriggerTargetGroups` returns one 0..1 group per opponent **seat**, in turn order from the controller. Each is an `AbilityTargetsRequest` with a new `ForPlayer`. Seats with nothing legal, or gone, are skipped but keep their index, so a departure between questions can't shift the groups.
- **Stored:** the flat target list, plus a parallel `TargetPlayers` on the placed trigger's `Pump` (in state and log, omitted when null).
- **Rechecked** one by one: on the battlefield, targetable, a creature, **still controlled by the player it was chosen for**. A creature that moved from opponent A to B is illegal. Illegal ones are skipped; all illegal, nothing happens. No targets chosen: it resolves and does nothing.
- Myriad's copies are added by `AttackerAddedEvent`, never declared, so neither trigger fires (508.4). D78's limit stays: Hammers gone before myriad resolves makes no copies.

## 4. Auron (603.12, 603.12a, 508.5, 610.3b)
- DSL: `addCounters` on self, then `reflexive {when: {countersPut: true}, ability: {effects: [moveZone exile, until: sourceLeaves, target]}}`; target adds `controller: defendingPlayer` and `stats: [{stat: power, op: "<", value: {kind: statOf, stat: power, of: source}}]`.
- **"You did"** = the `addCounters` committed at least one `CounterChangedEvent` that raised the count. Its Seq is kept on the run (as `PaidSeq`) and cited by `QueueReflexive`. Auron gone: no counter, no second ability.
- **Defending player:** read from Auron's `AttackerDecl` as the second ability triggers (kept if removed from combat, 508.5; one player, 508.5a), stored in `TargetPlayers`, rechecked as in 3.
- **Power:** the caller turns the comparison into a number before `Selectors.Matches` (I21), from Auron's derived power **now**, or its last known power if it left (608.2h). Read twice: when the target is chosen (counter included) and on resolution. Equal is illegal.
- **Auron gone before resolution:** existing `ExileUntil`: nothing is exiled. Return: existing `ExileLink`.
- The engine has no planeswalkers, so "attacking a planeswalker" can't be tested.

## 5. Michiko (120.3a, 510.2, 603.2c, 701.21a)
- **Remembered:** the event's own `SourceObjectId` and `SourceController`, stated when the damage was dealt (I23). The controller is stamped as `EventPlayer`.
- **Grouping (I22):** per source and damage event. Two attackers: two triggers. Double strike: two steps, two triggers. Prevented damage has no event.
- **Sacrifice:** `sacrifice`, target `{of: permanent, mode: chosen, controller: triggerPlayer}`. On resolution **that player** gets a `ChooseObjectsRequest` (Count 1) over the permanents they control. One: taken without asking. None, or the player left: nothing. The move is routed (I6), reason "sacrificed".

## 6. Oathkeeper (603.10a, 400.7, 400.7e)
- **Row 10:** `on: dies`, source `relation: host`; `moveZone` to the battlefield, `under: you`, target `{of: card, ref: triggerObject, subtypes: [Samurai]}`. The filter reads the **card's** printed subtypes in the graveyard. `DiedCardInGraveyard` finds it; a token or a card already gone gives nothing.
- **Row 11:** `on: dies`, source self; `moveZone` to exile, target `relation: host`. The host is read from the look-back state (`LeaverView`) and stamped as the trigger object. Unattached: nothing.
- **Both die together:** both trigger. The creature is a new object in the graveyard, and 400.7e covers only the object whose move triggered the ability (Oathkeeper), so the exile finds nothing. A Samurai card returns, in either order.
- Known limit: no changeling support (702.73a).

## 7. Card table
| Card | Section | Left out |
|---|---|---|
| Ori, Plate Stacker | 2 | — |
| Hammers of Moradin | 3 + `keyword: myriad` | — |
| Auron, Venerated Guardian | 4 | planeswalker attack |
| Michiko Konda, Truth Seeker | 5 | — |
| Oathkeeper, Takeno's Daisho | 6 | changeling |
| Karn's Bastion | 1 | — |

Row 12: not designed here, only if room. No row needs casting, layers or replacement code.

## 8. Code and tests
- **New:** `EngineE9b.cs`, `BatchE9bTests.cs`, `data/shapes/e9b-*.json` (six).
- **Changed** (engine): `Engine`, `EngineWatchers`, `EngineE8b`, `EngineLists`, `EngineActivated` (`AbilityRun` and runner cases only), `EngineZoneReturns`, `Selectors`, `Amounts`, `Cards`, `Events`, `Decisions`, `PlayerApi`, `EnginePreview`, `Describe`, `Dsl`, `DslV06`, `DslV06Tables`. Tests: `FuzzTests`, `CheckCard` (opponent damage), `ManifestOracle`, `PreviewTests`.
- **Overlap with E9a:** likely the DSL files, `Cards.cs`, `Describe.cs` and `EngineActivated.cs`.
- **DSL number:** one constant `Batch9bSince`, held at the current version until E9a merges, then moved with the shape files.
- **Tests:** the ruling's list. Added: Ori with a replacement that exiles (still counted) and one that is itself a victim; a target that changes opponents; a player leaving between target questions; ten poison; both orders of Oathkeeper's triggers; 616.1 both orders for Ori's and Michiko's moves.
