# Walkthrough — E9a: equip and casting costs

**Design only.** Code read and probed at `7e0817f` (0.3.56). Row numbers are the ruling's.

## 0. Probes (`check-card`)
| Probe | Result |
|---|---|
| Cyan's cost (counts permanents only) and trigger (no such event) | refused |
| Puresteel's draw; Bruenor's +2/+0; Flawless Maneuver's effect; Kíli's draw without its limit | **pass**: tests only |
| **Kíli's "triggers only once each turn"** (`limit: oncePerTurn` on a trigger) | **refused: not in the ruling's rows**. New row 8 |
| Granting `equip` | refused; written out as `activated` it passes |
| **Metalcraft** (`while: controls`, `atLeast: 3`) | **refused: `while` takes 1 only**. Joins row 3 |
| Free first equip, instant-speed equip, free spell | no shape |
| Excalibur: +10/+0, vigilance, equip legendary creature, total mana value of one selector | **pass**. Missing: "historic" only |
| Horn's cost reduction with no entry choice | passes (the bug to fix) |

## 1. The {0} choice (rows 1, 4)
- **Where.** 601.2b (602.2b): first question, before targets (601.2c), pricing (601.2f) and mana (601.2g). `BeginActivation` stages it in `PendingActivation.Alternative` (null = not asked).
- **How a seat sees it.** New `AlternativeCostRequest(PlayerIndex, SourceObjectId, AbilityIndex?, SpellObjectId?, Options)`; option: `Kind` (`printed`/`free`), `Cost`, `PermittedBy?` (object id), `Affordable`. Answer `AlternativeCostResponse(OptionIndex)`. Cancelable. Unaffordable: rejected (I15). **PlayerApi 1.13.0**, additive.
- Always asked when a permission applies (118.9b), unless the printed equip cost is {0}.
- **What {0} replaces:** the whole printed equip cost, non-mana parts included. Increases, reductions and ward still apply (601.2f). One helper returns the ability with empty costs; every reader of costs uses it.
- **Offer:** `Payable`/`Affordable` are true if either way is.
- **Shape:** rule static `freeFirstEquip`, `players: "you"`; optional `while`: `enduringStory` (Kíli) or `turn: you` (Forge Anew) (`StaticConditionHolds`). One gate, `FreeEquipSource(player)`: count 0 and a permanent of yours permits it. Two permanents: one option, one free equip.
- An equip ability is `ActivatedDef.Keyword == "equip"`, so "equip Human" counts and reconfigure would not (ruling 2023-06-16).

**Row 2:** rule static `equipAtInstantSpeed`, `while: {turn: you}` required. `WhyCannotActivate`'s sorcery gate, and only that, passes for an equip ability (702.6a, 602.5d, 117.1b).

## 2. "Equips activated this turn"
- `PlayerState.EquipsThisTurn`, folded from `AbilityActivatedEvent`, which gains `Equip` (omitted when false): the applier reads the fact, never a card (I3, I4).
- Reset for every player where `ActivationsThisTurn` is, as a turn begins.
- The event is committed only in `CommitActivation`. Rejected or cancelled: nothing is logged (I15). A preview runs on a fork (I24); it answers with the first affordable option, `free` first, and names it in `Choices`.
- Counted however paid, countered or not, granted or printed.
- **Reading (INT-55): equips activated before the permanent arrived, or before the story began, count.** "First … each turn" names one activation of the turn. No official ruling found (Scryfall rulings file of 2026-11-13; the three cards' pages). Level 1.

## 3. Row 4 and the cast path
- Card field `alternativeCost: {mana: "{0}", if: {condition: "controlsCommander"}}`. Only {0} with that condition is implemented.
- **There is no alternative-cost path to join** (tax is an additional cost, 903.8). This slice makes the one path. `PendingCast.Alternative` holds one answer (118.9a).
- `BeginCast` asks before targets. `Costs.SpellTotal` takes the answer and swaps **only the base**: {0} + tax + increases − reductions, floor, then ward (118.9d). Refusals before the answer use the cheapest allowed way. The total locks as today.
- The condition is read once, at the question.
- Anyone's commander counts (903.3d, ruling 2020-04-17): `ControlsCommander` does this in command-zone mode, which the tests use; name mode sees only your own (O-24).
- The mana value still reads the printed cost (118.9c).

## 4. Row 6: `leavesGraveyard`
- Source: `{of: card, controller: you, zone: graveyard, types}`, always "one or more". `WatchMove` today drops moves that don't touch the battlefield; it now keeps moves out of a graveyard. `DetectWatchers` gets one branch: watchers, controllers and card characteristics are read from the group's S0 (603.10a, I22). One trigger per group (603.2c, ruling 2025-06-06). "Your" = owner. Tokens aren't cards (108.2b).

| Case | Batches |
|---|---|
| Exile, return to hand, reanimation | one trigger per move |
| Several cards by one instruction | one `OpenGroup`, one trigger. No engine effect does this yet: tested by hook |
| Cast from the graveyard | leaves as it moves to the stack (601.2a): one trigger, put above the spell |
| Cyan leaves in the same event; Cyan itself reanimated | triggers (S0), the counter does nothing; none |


## 5. Rows 3, 5, 7, 8 and the carried fix
- **Row 3:** `grantedKeywordAbility` gains `equip`; its expansion is the usual attach with `Keyword = "equip"`. `controls.atLeastSince.while` = 0.40; `StaticConditionHolds` counts instead of stopping at one. Once activated, the stack item resolves by `GrantedFrom` (113.7a, rulings 2020-08-07).
- **Row 5:** `per: {of: card, zone: graveyard, controller: you, types}`, on a card's own modifier only. The card being cast is left out of the count: by 601.2a it is already on the stack, though the engine moves it later. Generic only: {W} stays (118.7a).
- **Row 7: build it.** One selector field, `historic: true` (700.6), at `totalManaValue`.
- **Row 8 (new, Kíli):** `limit: "oncePerTurn"` on a trigger. `TriggerQueuedEvent` carries `Once` (source object id, ability index); state keeps the set, cleared with the turn. Two Dwarves at once: one draw. A new object starts fresh (400.7).
  **Open:** with Bifur ("triggers an additional time", 603.2d) does Kíli draw once or twice? No ruling found. Proposed: **once** (Kíli's own limit). Reviewer to confirm.
- **Chosen type:** a card-level check in `DslV06` and `ManifestOracle`. Every `{chosen: K}` needs a `choose` of K earlier in its own effect list, or an entry `choose` of K on the card (607.2d); else refused by name, cause Constraint, at every schema version. Four tests: Horn without its choice, its reduction alone, a choice of the wrong kind, the real Horn.

## 6. Card table (nothing left out)
| Card | DSL beyond what passes today |
|---|---|
| Kíli | `freeFirstEquip`, `while: enduringStory`; enters trigger, `other`, `anySubtypes: [Dwarf, Equipment]`, `draw` 1, `limit: oncePerTurn` |
| Bruenor | `freeFirstEquip`; `modifyPT` power `{attachedTo, times: 2}` |
| Forge Anew | entry trigger (built); `equipAtInstantSpeed`; `freeFirstEquip`, both `while: turn you`. Closes O-54 |
| Puresteel Paladin | optional `draw` on an Equipment entering; `grantAbility` `equip {0}`, `while: controls` 3 artifacts |
| Flawless Maneuver | `alternativeCost`; `grantKeyword` indestructible, your creatures |
| Cyan | `costModifier` `per` graveyard cards; `leavesGraveyard`: `addCounters` 1 on itself |
| Excalibur | `costModifier` `totalManaValue: {historic: true, controller: you}`; `equip` {2}, target Legendary |

## 7. Tests, beyond the ruling's list
Refused, cancelled and previewed equips leave the count at 0; a non-mana equip cost for {0}; {0} plus ward; tax plus {0}; commander sacrificed for mana after the choice; Cyan cast from the graveyard; row 8 with two entries at once, next turn, and Bifur.

## 8. Files (for E9b to avoid)
- **This slice only:** `Costs.cs`, `Amounts.cs`, `EngineActivated.cs`, `EngineAffordable.cs`, `EngineManaPayment.cs`, `EnginePreview.cs`, `PlayerApi.cs`, `Decisions.cs`, `State.cs`, `Serialization.cs`, the ruling's shared files.
- **Both slices likely:** `Dsl.cs`, `DslV06.cs`, `DslV06Tables.cs`, `Cards.cs`, `Effects.cs`, `Selectors.cs`, `Describe.cs`, `Events.cs`, `Objects.cs`, `ManifestOracle.cs`, `FuzzTests.cs`, `CheckCard.cs`; `Engine.cs` (`BeginCast` to `RunCastPay`); `EngineWatchers.cs` (`WatchMove`, `DetectWatchers`, `QueueWatcher`).

## 9. Build state after part 4 (remove before the pull request)
Done in part 4:
- `Test_CM2_Loader_ShapesAndRejections`: broken by 9e802d0 (row 7 made Excalibur legal, so `notExpressible` is empty); the test follows.
- A chosen type or colour nothing chooses: `E9aLists.NeverChosen`, cause Constraint, every version (manifest `selector.chosen.needsChoice`).
- Review item 4: equip written out as an activated ability is refused from v0.40 (`E9aLists.IsWrittenOutEquip`, manifest `writtenOutEquip`). Older files still load it (I13).
- Review item 3's refusals, game tests for Flawless Maneuver and instant-speed equip, ablations: `BatchE9aTests`.
- `CheckCard.DriveEntries` triggers Kíli's draw and checks that a second entry in the turn draws nothing.
- Random games: prefix `e9a-` added; the 250 affected games ran on this code: no failure, every shape card played.

Tests passing on this code: BatchE9aTests, CostModifier, B1, Vocab. BatchE9aTriggerTests, CostModifierPart2Tests, B3EntryTests, Batch6a and B2Trig passed one or two small edits earlier. BatchE8b, Batch7b, ChosenOn and AeEquipment passed only before the written-out-equip check was narrowed: rerun.

Left, in order:
1. In the 250 games Cyan (12 casts), Excalibur (2) and Forge Anew (2) were cast but no ability of theirs was used. The e8b cards must be used (`FuzzTests.cs`, "never used"); e9a cards are only checked as played. Give their decks more copies or a matching card, then add `e9a-` to that check.
2. Not rerun since part 3: V06Grid, DslTests, Hardening, CommandZone, Preview, GraveyardCast, Invariant, the rest of the suite, the full 1000 games, single-assembly.
3. Shared files: `contract/capabilities.json` is stale (new manifest keys above), CHANGELOG, HANDOFF, DECISIONS D91, PLAYER_API.md, oracle copy, report, dist. `COMPILER_README.md` line 650 still calls Excalibur not expressible; add that equip must use the keyword (a file older than v0.40 is not refused).
4. Rest of cea2ab8's items 7 and 8: a describe sentence for `alternativeCost`; LeaveForced, LayerTests and PlayerSurfaceTests entries; schema v0.40 recheck with jsonschema.
