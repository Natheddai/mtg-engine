# Walkthrough update — the combat preview, against 0.3.40 (ruling ENGINE-2026-12-17-combat-preview, step 1)

Status: **design delta only, no code.** For review before the build. Approved design: `docs/walkthroughs/2026-12-05-player-surface-1.1.md`
(written at 0.3.33) with ruling `ENGINE-2026-12-05-c00d5f5.md` changes 1-6. Code read at `origin/main` `4544929` (engine 0.3.40,
DSL v0.27, `PlayerApi` 1.4.0); "0.3.33" below is the code tree of `fc92fae`. CR text: `docs/cr/MagicCompRules_20261106.txt`.
Builder model: Opus, as the ruling names.

**In plain terms:** the plan from December 5 still works: the engine answers "if these attack and those block, what happens?"
by playing the fight out on a private copy of the game where every card the asker can't see is a blank, nobody casts anything,
and every choice made for a player is listed in the answer. Since then the engine learned new choices (cards that ask
something as they enter, paying with Treasures, cancelling a cast) and a more exact first-strike step. None of them changes
the plan's shape: the copy never casts or activates anything, so the payment and cancel choices never come up in it; the
entering choices can come up (a token made when a creature dies) and get a stated default like every other choice. Two small
additions make the copy safer: a list of every kind of question the engine can ask, each with what the copy does about it,
and a stricter "is the real game at a safe point?" check. The menace fix is designed here too. Nothing is needed from the user.

## 0. Names that moved
| Dec 5 design | Now | Why |
|---|---|---|
| `PlayerApi` 1.1.0, engine 0.3.34 | **`PlayerApi` 1.5.0, engine 0.3.41** | 1.1.0-1.4.0 went to other slices; asks and preview are additive (minor) |
| D66 (sandbox) | **D67** | D66 went to .NET 10 |
| I24 "A preview never changes the game" | unchanged | the next free invariant is still I24 |
| test prefix `Test_PS11_` | **`Test_PS15_`** | matches the version; the §6 table is otherwise kept |
| Ask 5 (1.2.0) | **not in this cut** | the ruling lists asks 1, 2, 4; `CardFactsView.Abilities` already exists as sentences (D74, 0.3.39) |

## 1. Every `_log` reader (c00d5f5 change 1, recounted)
Six readers now (listed by `Test_PS15_LogReaders_Listed`; a seventh fails the test until it is reviewed for the sandbox). The
sandbox's log is the real log as a frozen, read-only prefix plus its own suffix (design §3.2, unchanged).

| Reader | Where | In the sandbox | Why nothing leaks |
|---|---|---|---|
| `QueueBatchEntryTriggers` | `Engine.cs:878` | suffix only (an entrant of the sandbox's own batch is always in the suffix) | reads its own moves |
| `LastKnownFromLog` (via `AmountNow`, 3 call sites) | `Engine.cs:1704` | prefix + suffix; a prefix move whose `FromZone` was hidden to the seat returns null | answers public moves only |
| `Status` (game-over reason) | `PlayerApi.cs:141` | not called (the preview reads `PlayerLostEvent` from its suffix) | — |
| `ReplayCheck` → `RebuildFromLog` | `PlayerApi.cs:154` | not called; the tests call it on the real engine after previews | — |
| `TestFork` | `PlayerApi.cs:207` | test-only, never on a sandbox | — |
| **`KnownDefinitions`** (new, 0.3.39, D74: card facts) | `PlayerApi.cs:296` | not called (no card facts in the sandbox) | reads `GameCreatedEvent` decklists for the seat's own facts only |

## 2. Every question the engine can ask, and what the sandbox does
New since 0.3.33: `EntryChoiceRequest` (D71), `ManaSourcesRequest` (D68), `ManaChoiceRequest.Combinations` (D72), `Cancelable`
and `CancelResponse` (D75), refusal at a cast's start (D75). The build adds one table, `SandboxAnswers`, that classifies **every**
`DecisionRequest` subtype as *answered by default* or *never reached*; a test fails when a subtype is unclassified (the same
reasoning as the log-reader list). A *never reached* request met in the sandbox ends the run with `Complete = false` and flag
`Unexpected` naming the request kind: never a guess, never an exception (I15).

| Request | Sandbox | Default (named in `Choices`) |
|---|---|---|
| `PriorityActionRequest` | answered | pass (`NoOtherActions` flag); built **without offers** (§6) |
| `DeclareAttackersRequest` | answered | the proposal's attacks for `AttackingSeat`; none for any other seat on the way (§3.5) |
| `DeclareBlockersRequest` | answered | the proposal's blocks for that seat, else none |
| `OrderBlockersRequest` | answered | the caller's `Orders`, else the listed order (O-2) |
| `TriggerOrderRequest`, `ReplacementOrderRequest` | answered | the listed order (616.1 for the second) |
| `AbilityTargetsRequest` (trigger targets, D70) | answered | the first option listed (c00d5f5 change 5); ward is paid from the pool at placement and only payable targets are listed, so no extra question |
| `OptionalEffectRequest` | answered | yes (603.5) |
| `CommanderZoneChoiceRequest` | answered | yes (903.9a-b, 704.6d) |
| `DiscardRequest` (cleanup, next-turn previews) | answered | the first cards listed (514.1); another seat's hand is placeholders |
| **`EntryChoiceRequest`** (new) | answered | the first option listed: a reveal (614.12a), a copy (707.5, asked first, 616.1c), a type or colour (614.1c) — see §4 |
| `TargetSelectionRequest`, `ManaPaymentRequest`, **`ManaSourcesRequest`**, `AbilityCostChoiceRequest`, `AbilityManaPaymentRequest`, **`ManaChoiceRequest`** (with **`Combinations`**) | never reached | only inside a cast or an activation, which the sandbox never starts (every priority answer is a pass) |
| `ChooseCopyTargetsRequest`, `SearchLibraryRequest`, `ArrangeLibraryTopRequest`, `AssignFoundCardsRequest` | never reached | copy spells need a cast; a search trigger is left out at placement (§3) |
| `MulliganRequest`, `BottomCardsRequest` | never reached | game start only |

**Cancel and refusal (D75).** The sandbox never sends `CancelResponse`: `Cancelable` is set only on requests of a staged,
uncommitted cast or activation, and the sandbox never stages one. Refusal at a cast's start is a `SubmitResult` on a cast the
sandbox never submits. `PaymentGuardForTest` (D75) holds trivially and `ValidateState` runs on every sandbox in the tests.

**When the preview is allowed (stricter than Dec 5).** `Paused()` now also covers `EntryChoiceRequest` (`Engine.cs:347`). The
preview is allowed only when the real pending request is a `PriorityActionRequest`, `DeclareAttackersRequest` or
`DeclareBlockersRequest` **and** every staging field is null: `_cast`, `_castMove`, `_pendingReplacement`, `_pendingCopyChoice`,
`_activation`, `_manaChoice`, `_optional`, `_optionalAccepted`, `_search`, `_triggerTargets`, `_group`, `_carriedDamage`,
`_sbaBatch`, `_sbaMark`, `_czAnswers` (eight of these are new since 0.3.33). Otherwise a `Rejection` (I15). Test: over the
four-deck games and the fuzz games, at every one of those three requests, all staging fields are null (so the rule never
refuses a point the design meant to allow). The sandbox constructor copies no staging field; each starts null.

## 3. Hidden information and random numbers since 0.3.33
- **Random choice (D73, 0.3.38):** "destroy a creature at random" draws the game's stream (`ChooseAtRandom`, `Engine.cs:999`,
  `RandomChosenEvent`). It is an effect *word* (`random`), not a `CardEffect`, so the table becomes
  `DslVocabulary.ReadsHiddenOrRandom(effect, word)`: `DrawCards`, `Search`, `RollDice`, and any effect with word `random`. The
  sandbox's stream is the fixed constant of design §3.2, so even an unflagged draw could not show the real next value; the flag
  says the result is one possible result. The three new effects (`AttachSourceTo`, `TapTarget`, `Transform`) read nothing
  hidden and use no randomness; the completeness test classifies them.
- **Reveals (D71):** `CardRevealedEvent` stays in the real log only. The sandbox redacts every hidden card whether or not it was
  revealed earlier (conservative; the same as `PlayerView` today, O-46).
- **Search names (D74):** searches are left out at placement, so `SearchLibraryRequest.CardDefinitions` never reaches a sandbox.
- **Tagged mana (D72):** pools and their piles are public state; the sandbox keeps them (they empty between steps, 106.4).

## 4. Entering during combat: replacements, choices and riders
A creature dying in combat and a token entering from a dies trigger go through the engine's own path: the SBA move
(`RunSbaOnce`, `Engine.cs:3600`) and `MoveZone` → `AppendReplaced` (`Engine.cs:242`, I6), the only commit paths, unchanged.
- **616.1 order:** two or more applicable entries ask `ReplacementOrderRequest`; the default is the listed order, named with
  rule 616.1 (design §3.4 step 7, unchanged). Other-scope entries (D71) apply to tokens; tokens apply their own self entries
  (O-16 closed). Tested both orders (§7).
- **Entry choices (D71):** a copy entry is asked first (616.1c), then a reveal or a choice, each inside the replacement pass
  (stage/re-run, I18). In the sandbox each takes the first option listed, named with its rule and the entering object. A
  reveal's options come from the entering player's hand: for the asking seat that is its real hand (it may see it); for another
  seat the hand is placeholders with no types, so the engine lists no option and asks nothing ("if you don't" applies, as the
  real engine does with no card to reveal); the answer then carries `HiddenZoneTouched` naming that entry, because the real
  player might have revealed. Tokens are not asked entry choices (O-47), in the real game or the sandbox.
- **Mana riders (D72):** a rider reaches only a permanent cast with rider mana; the sandbox casts nothing, so the only riders it
  sees are those already on battlefield objects (public).
- **Commander dying:** 903.9a-b default yes, named (design, unchanged).

## 5. The first-strike step and "attacked this turn" (0.3.38)
- **First-strike step event** (`FirstStrikeStepBeganEvent`, `RecordFirstStepStrikers`, `Engine.cs:2891`): the engine now records
  which creatures had first or double strike as the first combat damage step began (`Combat.FirstStepStrikers`), and
  `DealsThisStep` (`Engine.cs:2877`) reads it for the regular step: 702.4c (losing double strike between steps), 702.4d (gaining
  double strike after dealing first-strike damage), 702.7c (gaining first strike after the first step doesn't stop regular
  damage). The sandbox runs the same step code (`Engine.cs:3390-3410`), so `DamageLine.Step` is read from the step in which each
  `DamageDealtEvent` was logged, never recomputed, and the preview's two damage steps are the real ones (510.4). In a sandbox
  nobody acts between the steps, so 702.4c-d and 702.7c can change things only through a trigger; the preview still follows them.
  Tests: the design's first-strike test, plus double strike dealing in both steps; ablation: `ShouldSkipFirstStrike` forced
  (`Engine.cs:3082`).
- **`AttackedTurn`** (D73): set by the `AttackersDeclaredEvent` applier (`Events.cs:972`) on the sandbox's own state only;
  "attacked this turn" (`Amounts.cs:160`, `DslV06Tables.cs:240`) then reads the same value the real game would. A next-turn
  preview compares it with the sandbox's own `TurnNumber`.
- **Tapped and target triggers (D70, 0.3.37):** attackers tapping (508.1f) now fire "becomes tapped" triggers (603.2e,
  `EngineWatchers.cs:479`), and a trigger's chosen target fires "becomes the target" triggers: both run in the sandbox as in the
  game, with the defaults above.

## 6. Cost (c00d5f5 change 2)
Since 0.3.33 each priority request got heavier: offers carry sentences (`Describe`, D74), plans with sacrifice sources (D75)
and tagged mana (D72). The design's cut (a sandbox flag read at `Engine.cs:3868`, so a sandbox `PriorityActionRequest` has no
offers; no engine code reads `Available`, so passing needs none) matters more now. **Measurement in the build:** the design's
scratch harness (four-deck games, seeds 0-9, Release), before and after the cut; median, p95 and max **per bot decision at 128
previews**, separately for own-turn and next-turn previews; target p95 ≤ 1 s on the CI-class container; a miss is a finding with
the numbers, not a failure. `Test_PS15_Preview_Cost` prints, never asserts time (I1). The `Budget` bound stays (2,000 decisions,
20,000 events, `PlayerCount` turns).

## 7. The rest of the scope
- **Legal blockers and menace (O-48; c00d5f5 F3).** Evasion is already one function (`WhyCantBlock`, 0.3.36); the creature,
  untapped, `cant_block` and controller checks are still written in `LegalBlockers` (2605), `CanFixMenace` (2630) and
  `ValidateBlock` (2646). The build folds them into one `CanBlock(blocker, attacker, defender)` and one
  `MinimumBlockers(attacker)` (2 with menace, 702.111b; else 1), read by all three, by `SubmitDeclareBlockers` and by
  `PreviewBlocks`. **The fix:** 702.111b ("can't be blocked except by two or more creatures") is a restriction (509.1b), and in
  multiplayer only the defending player's own blockers count (802.4a-b), so a declaration that leaves a menace attacker with
  exactly one blocker is always illegal (a `Rejection`); `CanFixMenace` and D7's M1 attribution go (the "earlier declarations"
  case can't occur: only the attacker's own defender blocks it). `LegalBlockers` lists a creature for a menace attacker only when
  at least `MinimumBlockers` of that defender's creatures can block it. Tests: one blocker able → not listed and a lone block
  rejected; two able → listed, a lone block rejected, a double block accepted; the checker ablation `OneBlocker` fails. 616.1
  does not apply to block legality, so there is no both-orders test (stated). Log impact: a `DeclareBlockersRequest` changes
  bytes only when a defender has exactly one creature able to block a menace attacker. The fuzz agent adds a second blocker on a menace rejection and falls
  back to no blocks when it can't (`FuzzTests.cs:1107-1116`), so where a lone block used to be accepted it now declares none
  there: the fuzz digest is expected to move; the report gives old and new and the number of games that changed. D7 gets a "retired by 0.3.41 (802.4b)" note.
- **Ask 1 and O-39 (605.1a).** The test is now `Dsl.cs:1408-1409`, still draw only. Fix as designed: `DslVocabulary.EffectMovesLibraryCard`
  (true for `DrawCards`, `Search`, and `MoveZoneTo` when its destination can be a library; false for the rest, the three new
  effects included), completeness test, `[addMana, search]` test with its ablation.
- **Ask 2.** Unchanged: every cast or activation still needs 0 or 1 target (`ActivatedMaxTargetedEffects`, `Dsl.cs:1385`);
  trigger targets of any controller (D70) are chosen at placement and are not actions.
- **Ask 4.** Unchanged; the batch 3 lands (D71) with a reveal or an `unless` are conditional, so `false`.
- **c00d5f5 change 4 (F4, `loyal_squire`):** still fails `check-card` at 0.3.40 ("DrawUntilHas(grizzly): game over with 0/1").
  Read: neither the card file nor the engine rules; the checker's smoke deck (`CheckCard.cs`, the branch for a card with no
  statics or replacements, about line 582) stocks no Bear for a trigger with an intervening `controls` condition, so the smoke
  draws through its whole library. A checker fix (tests project, shipped in `dist/engine-checkcard-*`): stock two of the named
  permanent, with a test; the checker's verdict moves only for such cards (fail → pass). **Question 1.**

## 8. Status of the approved changes and the open findings
| Item | Status |
|---|---|
| c00d5f5 change 1 (`_log` readers) | applies, recounted to six (§1) |
| change 2 (cost) | applies (§6) |
| change 3 (citations) | applies: "choose new targets" is 115.7d / 707.10c; §3.4 step 5's leftover-damage rule is O-2's pre-Foundations order |
| change 4 (F4) | open; cause found (§7), fix proposed |
| change 5 (trigger target default) | applies; the test adds one attack trigger with a target |
| change 6 (O-39, O-40, O-41) | recorded; O-39's fix lands here; O-40 (704.5c, still no poison producer) and O-41 stay open |
| `9907b3c-review` F1-F4 | **all closed in 0.3.36**: F1 the §4 sentence is gone from `PLAYER_API.md`; F2 the ward case is in `ManaDuringPaymentTests`; F3 untargeted activations (PlayerApi 1.1.1); F4 the land-creature 302.6 test (`ManaDuringPaymentTests.cs:404`). Nothing to fold in |
| Design F3 (flying check three times) | half done in 0.3.36 (`WhyCantBlock`); the rest folds into `CanBlock` (§7) |

## 9. Log, fuzz digest, capabilities
Preview and asks: no event, field or logged request changes; the new `AvailableAction` and `CardFactsView` members are
`[JsonIgnore]`; capabilities unchanged (no vocabulary table changes). Menace: see §7. O-39: a card file with `[addMana, search]`
in one ability stops being a mana ability (none in the decks or the fuzz pool; stated with the test).

## 10. Questions for the reviewer
1. F4 (`loyal_squire`): fix the checker's smoke stocking in this slice (my recommendation: it is one branch and a test), or record
   it as an open item?
2. Entry-choice defaults in the sandbox: the first option listed (a reveal, a copy, the first type or colour), plus
   `HiddenZoneTouched` when another seat's reveal could not be offered. Accept, or prefer "no reveal / no copy"?
3. The `Unexpected` flag for a never-reached request (a run that stops honestly) instead of an exception: accept?
