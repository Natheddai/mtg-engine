# HANDOFF.md archive

Append only: blocks are added at the end, never edited or removed (ruling ENGINE-2026-12-17-credit-rules §2; CI `state-budget`).

---

**Block 2026-12-17, from a1ce72f:** `HANDOFF.md` as it stood, verbatim (the budget trim moved every item here whole; the State file keeps one line each).

# Engine handoff (State)

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## State
- **Version:** engine 0.3.40, Card DSL schema **v0.27** (unchanged). Player surface `PlayerApi` **1.4.0** (additive: `Sacrifices`
  on `ManaStep` and `ManaSourceOption`, `DecisionRequest.Cancelable`, all never serialized; `CancelResponse`, a logged response).
  Runtime .NET 10 (D66). `dist/engine-player-0.3.40/` and `dist/engine-checkcard-0.3.40/`, each with `BUILD.txt`; CI's
  `dist-check` job rebuilds the newest folders and compares every file (the 0.3.39 folders were removed; the relay keeps them).
- **This slice (rulings `ENGINE-2026-12-12-d4d8d32-treasure-cancel`, `ENGINE-2026-12-12-0848ff3` (walkthrough review); PR 15):**
  a mana ability costing {T} and/or sacrificing its source (a Treasure) is planned and offered while paying, sacrificed last; a
  cast or activation nothing can pay for is refused at its start with one message, a cast target that makes it unpayable is
  refused at the prompt (which stays open), a spell a target-dependent reduction could make cheaper is checked at its chosen
  target; every request of a staged, uncommitted cast or activation is `Cancelable` and `CancelResponse` drops it. The engine
  never leaves an unpayable payment request pending (`PaymentGuardForTest` in `ValidateState`). Fuzz agent: other targets after a
  refusal, then cancel. Fuzz digest moves; `fuzz-digest - restore-0.3.39` gives 0.3.39's. D75.
- **Current ruling:** `ENGINE-2026-12-12-0848ff3` (with `d4d8d32-treasure-cancel`). Earlier: `191d33b`.
- **Next:** the build review of PR 15. Then the combat preview (PlayerApi 1.5.0, D67). Play re-pins to 1.4.0 (its re-pin ruling,
  part B: play 0.1.12 on 0.3.40).
- **Milestone 1:** all four commanders run in the engine from the compiler's cards (`DeckGameTests`, seeds 0-9; vendored relay
  `compiler-decks-cb453d1`, DSL stamp 0.24, `DeckGameTests.VendoredDslStamp`).
- **Command zone:** parts A and B done. **Cost modifiers:** parts 1 and 2 done; not yet: coloured reductions, {X}, alternative
  costs, "costs N", "historic".
- **Report:** `reports/2026-12-12-fb5c758.md` (the slice's last commit).
- **This slice touched:** `Decisions.cs` (`Cancelable`, `Sacrifices`, `CancelResponse`), `EngineAffordable.cs` (sources, order,
  ablation switch), `EngineManaPayment.cs` (commit of sacrifice sources, refusal message, guard), `Engine.cs` (start and target
  refusal, cancel), `EngineActivated.cs` (activation refusal, cancelable requests), `Costs.cs` (`TargetDependentReduction`),
  `PlayerApi.cs`, `Dsl.cs` (versions); tests `TreasureCancelTests` (new), `FuzzTests` (agent, guard, `restore-0.3.39`), changed
  expectations in `PlayerSurfaceTests`, `B3ManaTests`, `ComputedAmountTests`, three `RuleTests_*`, version pins; docs PLAYER_API
  (§4, §4a, new §4b), DECISIONS (D75, D68 cross-reference); `contract/` (manifest version, COMPILER_README).
- **Queued (no work now):** a spell `pump`/`grantKeyword` on a group; computed amounts in a spell pump; a `stats` field in
  `watcherSource`; becomesTarget from copies and retargeting (O-44); C3 counter-amount modifiers (O-15). Player surface later
  minors: `EventsFor` (§3), revealed cards in the view (O-46), per-id sentences for trigger and replacement order (A-4), a JSON form of
  `Payable`.

## Open items
- **O-50** — Ruling d4d8d32-treasure-cancel item 7 (D75): now that cancel exists, an activation could offer every legal target
  (601.2c, D68 (2)'s general form) instead of only those the pool plus the planned sources pay; not done. Also from review Q2: a
  spell that a target-dependent reduction could make cheaper is offered with the untargeted `Affordable` (its chosen target is
  checked), so the offer can say not affordable for a cast some target would allow. Batch 3 review L2 (Fíli and Kíli's restricted
  mana in planning) is not covered by this slice and stays carried with R-7's rest (restricted and listed mana in planning).
- **O-49** — Found in 0.3.39's card text (Q1(a)): Thorin, Company's Leader's trigger counts combat damage to a player only; its
  Oracle text says "a player or battle". Battles are not in the engine; the card text says what the engine does ("to a player").
- **O-48** — Found in 0.3.38's checker work (K3, pre-existing, D7's M1): with no second creature able to block, the engine accepts
  a lone blocker for a menace attacker; 702.111b says it can't be blocked except by two or more. The checker smoke now sets up a
  second blocker (ablation `OneBlocker`); the engine's block legality needs a sourced fix (combat: walkthrough first).
- **O-47** — 0.3.38 (D71): entry choices are not asked for a token (a reveal is taken as not made, a "choose" entry is left
  unchosen, entries apply in presentation order with no 616.1 order request). No token in the card pool needs one yet.
- **O-46** — Ruling 41a321a Q3: a card revealed as a cost of entering is logged (`CardRevealedEvent`) but not in `PlayerView`;
  other players learn it only from the log. A later PlayerApi minor.
- **O-45** — Ruling 41a321a F1: Phyrexian mana (107.4f) is a named `Unimplemented` cause (check-card exit 2), as is any other
  unknown mana symbol.
- **O-44** — Ruling 6233943 §9 Q5 (D70): `becomesTarget` fires when a spell or ability is cast, activated or put on the stack
  (601.2i, 602.2b, 603.3d). Not yet: a copy's targets (707.10c) and a changed target (115.7); both refused at the loader, not
  approximated. Needs a sourced ruling before it is built.
- **O-43** — Ruling 6233943 H4 (D70): `attachedBy`/host conditions read an attachment's printed types (an Equipment animated or
  turned into a creature keeps its printed host read). `attachedBy` is limited to its manifest positions; the printed read stays.
- **O-42** — Ruling 3e2c7b6 answer 3 (declared approximation, D69): protection reads a source's current colours; a source that has
  left its zone is judged by its printed colours (same class as O-41). A resolving spell is still on the stack (608.2), so the
  common cases read current colours.
- **O-41** — Ruling 72600a6 finding 2 (pre-existing): `DealAbilityDamage` (`EngineActivated.cs:626`) gives a gone source's
  deathtouch and lifelink only if its printed card is a creature; 702.2b/702.15b apply to any source. Unreachable today (only
  creatures carry them); fix when a noncreature source with either keyword can be written.
- **O-40** — Walkthrough 1.1 F2: 704.5c (ten poison counters) is not checked in `RunSbaOnce`; unreachable today (no poison
  producer: `addCounters` kind `poison` not implemented). Must land with the first poison producer.
- **O-39** — Walkthrough 1.1 F1: 605.1a's library clause (`Dsl.cs:1220`) checks `DrawCards` only, so an `[addMana, search]`
  activated ability would count as a mana ability. Reachability to be pinned by a test in the 1.1 build, which fixes it with a
  classification table.
- **O-38** — Ruling 5d9d7e3: 205.1a's set form ("becomes a [type]" without "in addition to its other types" / "still a"): every
  card type is replaced (Instant/Sorcery kept). No node; the general form is a `setTypes` node (schema change, I13). Until then
  the compiler leaves such cards Unimplemented (never `removeTypes` of every other type). Also open by name: Kindred (308.1,
  205.3m), multi-type tokens (`createToken` `types` `implLen: 1`), reconfigure (702.151; `LegalEquipHost` refuses every creature
  Equipment, recheck when it lands), a per-type subtype check (205.3d).
- **O-37** — Ruling f6a4b8c audit A-3 (`docs/PLAYER_API.md` §7): self-entry replacement ids (and `CommanderReturnId`) encode the
  moving object's id, which can be a hidden card's. Safe while only the owner orders them; a leak if a non-owner ever orders
  replacements for a card leaving a hidden zone (e.g. from another player's library, O-21). Record only.
- **O-33** — Ruling 767b7d2 Q2: the shared condition gate for statics (`staticGate`); `turn` is built in a damage replacement's
  `while` and (0.3.36) a static's `while`; not yet in `activateIf`, `interveningIf`, or other replacement events.
- **O-34** — Ruling 767b7d2: 704.5h counts deathtouch damage dealt "since the last time state-based actions were checked", but
  `DeathtouchDamage` stays set until damage is removed at cleanup (SBA is commit path: walkthrough first). The logged SBA reason
  text still says "704.5g: deathtouch" (kept for log bytes; comments now cite 704.5h).
- **O-35** — Ruling 767b7d2 Q3: 615.12 "damage can't be prevented" (no flag; prevention would need to skip, with a both-orders test).
- **O-36** — Ruling 767b7d2: carry `optional` and `search` through delayed triggers (`DelayedTrigger` has neither slot; today both
  are named Unimplemented, manifest `delayedTriggers`).
- **O-26** — Ruling 9571415 (deviation 1 of 0.3.24): apply 616.1f for every event. 0.3.38 (D71): closed for entry events (a
  copy's entries re-run); still open for other non-commander events, with a test, in whichever slice next touches the pass.
- **O-27** — Computed amounts not yet (ruling 9571415): X in a mana cost (107.3a, the casting path), die results, "this way"
  counts (an earlier effect's result), `statOf` `triggerObject` (the queued trigger records no trigger object; "one or more"
  has none), amounts in statics and replacements (`implementedPositions` effect only), counts of anything but permanents.
- **O-1** — Faithful Aura entry (v0.6 design §7.2, DECISIONS index D24): the
  Aura's host is chosen before 616.1 ordering (declared approximation, ruling
  f9ee7a7 ask 4). The faithful form (choice after ordering, before commit) is
  required before any effect can put an Aura onto the battlefield without
  casting it; until then the loader must reject such effects (reachability
  gate, v0.6 §6.6).
- **O-2** — Retire the pre-Foundations damage-assignment order. `BlockerOrders`
  models old CR 509.2/510.1c. Current CR 510.1c–d (Nov 2025): a blocked or
  multiply-blocking creature's damage is "divided as its controller chooses
  among them" at the damage step; no order is announced at declare blockers.
  Combat + a decision type — walkthrough first.
- **O-3** — D1's cleanup residual: `704.5j` groups by `DerivedController`; the
  pre-0.6 loader rejects `createToken.supertypes` (named). Legendary tokens
  are future vocabulary; a three-copy legend batch is still not expressible
  (one effect per spell). See O-9.
- **O-4** — Not routed through `Selectors` yet: fixed player sets
  (`you`/`eachOpponent`/`eachPlayer`), `destroyAll`, replacement
  `scope`/`instead` matching. (Trigger sources: all five object events are
  done, E1/E2.) Walkthrough C §4.7; deferred by ruling 4c2faf9 §1 together with
  other-scope entries (O-15).
- **O-5** — Positions `resolutionAffected` and `staticCount` have no hosting
  slot yet; `replacement` bodies still pass through the v0.6 checker (validated by
  the pre-0.6 loader, entry shapes included) until other-scope entries (O-15).
- **O-6** — F1 (the fixed-point SBA draw, INT-1/104.4b) has been fixed since
  D1 Part A (DECISIONS index D34); the fuzz pool still has no skip-dies card
  (no new fuzz vocabulary was added in D1).
- **O-7** — Layer 2/4 applicability is decided once against printed
  controller/types; an entry that depends on another (613.8a) is ordered
  after it, but its own applicability is not re-checked. Observable with 3+
  players since B2 (gain control vs. an "other creatures you control" control
  static). Walkthrough first.
- **O-21** — Search gaps: another player's library (`library` accepts `you` only), Open the Armory's Aura half (no Aura card
  can be in a library until O-10), changeling (not implemented, so a changeling card isn't a Dwarf card yet).
- **O-22** — `PlaceOneTrigger` rechecks an intervening "if" when the trigger is put on the stack; 603.4 describes checks
  when it triggers and when it resolves only (ruling 8e30398, record only). Repro (scratch, JTests helpers): a search puts
  a creature with "when this enters, if you control a Frail Mite, draw" and a Frail Mite (0 toughness) onto the
  battlefield together; the trigger is queued, SBAs put the Mite into the graveyard, then `TriggerDroppedEvent
  "intervening-if failed at placement"` instead of `TriggerPlacedEvent` (it should go on the stack and draw nothing).
  0.3.37: the same three-point check applies to the new `interveningIf` selectors and `controls atLeast` (unchanged policy).
- **O-20** — No card data reaches a land with a layer-4 type change or a layer-6 `removeAllAbilities` (static targets are
  creature teams; a v0.6 `affected` selector has no engine shape), so H1's 305.7 and 613.1f tests drive the characteristics
  view with resolution-origin entries. A land-wide static (or "becomes a [basic land type]", 305.7's set form) needs its own
  vocabulary slice; then those tests should run through cards.
- **O-23** — Ruling 11dcff7 P2: `A2OrderGateTests.Test_A2_LayerEntriesFor_OrderUnchanged` failed once in 0.3.21 (a nested
  reflection exception); it did not fail in any run of 0.3.22. The runner now fails any test that leaves a static ablation or
  auto-answer flag set (`StaticGuard`), so that cause is ruled out from here on. 0.3.26 (ruling 684f7ce): the gate reruns every
  LayerTests/CopyTests test by reflection, so any of those failing shows up as exactly that message (seen this slice while the
  version pins were stale); a failure now names its input (golden file, scenario test, or dependency scenario with its seed),
  the counters so far and the innermost exception. Record only.
- **O-24** — Retire name mode (`CommanderDefIds`/`PartnerDefIds`, D1) once its tests move to command-zone mode: there a
  token copy or Clone of your commander "is" your commander (a known wrong answer, 903.3). Command-zone mode is the general
  rule; name mode is the special case (ruling 4a1c595 change 4).
- **O-8** — Compiler fixture `tests/fixtures/oracle_v06_random.jsonl`, stamp
  0.8: 2,000/2,000 agree, cause compared on schema-valid lines only; a
  schema-invalid line's cause is unspecified (ruling 1641bdf).

- **O-32** — 0.3.30 (ruling 348cdd9): dice results tables (706.3: "if the result is 1-9 ... 10-19 ...") and roll modifiers/rerolls (706.2)
  are not built; a roll's result is the logged natural value. A triggered roll rides the stack item's `Pump` slot (D62); a second
  triggered effect kind that needs it should get its own slot.
- **O-31** — 0.3.29 (ruling 55a36c4 change 3): "if you don't" is not covered (no flag); "you may" in spells, and more than one
  effect in a triggered ability (so `ifYouDid` there), are not built. 0.3.36 (D69): the one two-effect trigger shape built is
  attach-then-grant (Celestial Armor).
- **O-30** — 0.3.37: targets in triggered `addCounters`/`damage` of any controller are built (ward paid at placement, D70);
  living weapon still Unimplemented. 0.3.28 (ruling 55a36c4; ruling 348cdd9 adds: `TriggerTargetMatches` is a second target-legality path to unify): a triggered ability's chosen target exists only as a triggered `attach`'s `attachment`
  (yours, a permanent). Not yet: targets in other triggered effects or other controllers; living weapon's "attach this to it"
  (Unimplemented); an Equipment that is also a creature can't be written (multi-type cards), so 301.5c for a triggered attach is
  untested for a triggered attach (the walkthrough §B3 case; `ResolveAttach` defers to `LegalEquipHost`). 0.3.33: that test exists
  (`MultiTypeTests.Test_MT_O30_TriggeredAttach_CreatureEquipment_DoesNothing`).
- **O-29** — 0.3.27 (ruling 708cf4d): `sacrifice` is a triggered ability's own source only. Not yet: a chosen sacrifice
  ("sacrifice a creature", 701.21a with a choice), in spells or activated abilities; `createToken` in activated abilities.
- **O-28** — 0.3.26 (ruling 684f7ce): not yet: a creature that blocks several attackers (a blocker is assigned once; 509.3a's
  "even if it blocks several" is unreachable), "beginning of combat", "put into a
  graveyard from the battlefield" (milestone 3) ("becomes tapped", "becomes the target", "cast" built in 0.3.37); `orOn` with `combat`/`recipient`; `dealsDamage` with `isDealtDamage` in one
  ability. (0.3.36: a triggered pump on a group, locked at resolution, is built.)

## Deferred slices (written walkthrough + go-ahead before any code)
- **O-9** — CR 704.5j legend rule: the controller chooses which legend to
  keep (the engine currently keeps the lowest id). Needs a decision type. See
  O-3.
- **O-10** — Auras / attachment (`enchantedCreature` static target).
  Walkthrough reviewed and sound
  (`docs/walkthroughs/2026-11-20-auras-enchantment.md`); parked since ruling
  669541a, due after slice E — done (E1 0.3.7, E2 0.3.8).
- **O-11** — closed in 0.3.31: "prevent all" is `amount: "all"` (never counted; a spell's `untilEndOfTurn` Fog included).
- **O-12** — Draw doubling (`mode: double` on draw; today a named rejection).
- **O-13** — Chosen-target `instead` (`preventDamage` with a chosen target).
- **O-14** — Any edge that emits damage: the end-to-end `DamageResume`
  both-orders test exists since 0.2.18, but a damage-emitting edge still
  needs its own walkthrough and an exclusion-set case.
- **O-15** — Rest of walkthrough C (ruling 4c2faf9 §1): other-scope entries and C2 `optionalCost` were built in 0.3.38 (D71);
  left: C3 counter-amount modifiers (Hardened Scales shape).
- **O-16** — closed in 0.3.38 (D71, ruling 41a321a Q1): tokens run the self-entry path; a token copy of a creature that
  enters with a +1/+1 counter enters with it.
- **O-17** — DECISIONS D42: no order choice among self entries made applicable by
  a redirect; 614.12 does not see a battlefield "lose all abilities" effect.
- **O-18** — Clone `copyPermanent` with `plusCounters` still puts its counters on
  after entry (a `CounterChangedEvent`), not on the move event (122.6). Walkthrough
  C §4.4 proposed folding it into the move; not in ruling 4c2faf9's narrowed C1
  (log bytes would change for those cards).

- **O-19** — closed in 0.3.12 (slice E1): tokens outside the battlefield cease to exist (704.5d, D45).

## Roles
- Engine builder (this repo). Compiler builder (own repo; reads only
  `contract/`, which this repo vendors at the release SHA the reviewer
  names). Play builder (own repo `mtg-play`; reads only this repo's
  `dist/engine-player-<version>/`, through the reviewer's relay). Reviewer
  (separate chat; reads GitHub: commits, CI check-runs, `reports/`).

## Process (full text: `CLAUDE.md`, `CONTRIBUTING.md`)
- One slice, then stop. Branch + pull request against `main`; CI green on its head; report in
  `reports/<date>-<short-head>.md`. The review thread merges after an approving verdict (ruling 72600a6).
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment). Never force-push.

- 2026-12-17 (0.3.41, PR 16): **O-48** closed (every "N or more" block minimum enforced, D67 (5)); **O-39** closed (605.1a library clause covers any effect that moves a library card).

---

**Block 2026-12-18, from 8aa7440:** the State section and the O-26 and O-45 lines of `HANDOFF.md` as they stood before 0.3.42 replaced them, verbatim.

## State <!-- budget 2000 -->
- **Version:** engine 0.3.41, DSL schema v0.27, `PlayerApi` 1.5.0, .NET 10 (D66). `dist/engine-player-0.3.41/`,
  `dist/engine-checkcard-0.3.41/` with `BUILD.txt`; CI `dist-check` rebuilds the newest folders.
- **Last slice:** PR 16 (rulings `ENGINE-2026-12-17-combat-preview`, `credit-rules`, review bb8ae06): combat preview (D67, I24),
  menace "N or more" minimums (D7 retired), surface asks, O-39, F4; report in `reports/` (2026-12-17). Waits on its build review.
- **Next 3 slices** (stop at milestone 2's finish for the user):
  1. Build review and merge of PR 16; reviewer relays `engine-player-0.3.41`. Goal: Play can call `PreviewCombat`.
  2. Play bot v1 step 2b on 0.3.41 (not this repo). Goal: bot attacks and blocks with the preview, 1,000-game finish line.
  3. After Sir's go: card batch 4, engine half (Opus, ruling needed). Goal: batch 4's deck cards load and play.
- **Finding:** 128 previews per bot decision miss the 1 s p95 target (own turn 1.09 s, next turn 10.0 s); report F1.
- **Milestone 1:** all four commanders run from the compiler's cards (`DeckGameTests`, seeds 0-9, relay `compiler-decks-cb453d1`).
- **Partly built:** command zone A+B done; cost modifiers parts 1-2 (not: coloured reductions, {X}, alternative costs,
  "costs N", "historic").
- **Queued (no work now):** spell pump/grantKeyword on a group; computed spell pumps; `stats` in `watcherSource`; O-44; O-15;
  PlayerApi minors (`EventsFor`, O-46, A-4 sentences, JSON `Payable`). Detail: archive.

- **O-45** Phyrexian and unknown mana symbols are a named `Unimplemented`.
- **O-26** 616.1f for every non-entry event.

**Block 2026-12-18, from 0fdeb28 (0.3.44, E5a):** the O-26 line of `HANDOFF.md` as it stood before 0.3.44 closed it (D79), verbatim.

- **O-26** 616.1f for non-entry, non-damage events (draws, life, moves); damage done in D76.

**Block 2026-12-18, from c1516b5 (0.3.46, E5b part 2):** the O-31 line of `HANDOFF.md` as it stood before 0.3.46 closed it (D81), verbatim.

- **O-31** "If you don't", "you may" in spells, multi-effect triggers (but attach-then-grant).

**Block 2026-12-18, from 0a41cdf (0.3.48, E6a part 2):** the O-50 line of `HANDOFF.md` as it stood before 0.3.48 closed it (D83), verbatim.

- **O-50** Activations could offer every legal target now that cancel exists (601.2c); target-dependent reduction offer.

**Block 2026-12-23, from 6187625 (0.3.54, E7b):** the O-23 line of `HANDOFF.md`, a record only, moved out for room, verbatim.

- **O-23** One-off `A2OrderGateTests` failure in 0.3.21 (record only).

---

**Block 2026-12-23, from 65ebbc7:** open item moved here whole for the budget (still open, unreachable today).

- **O-41** `DealAbilityDamage`: a gone noncreature source loses deathtouch/lifelink (unreachable).

---

**Block 2026-12-23, from E9a (0.3.57):** open item closed (D91), its line verbatim.

- **O-54** Forge Anew: only its entry trigger is built; equip at instant speed on your turn and the first equip each turn for {0} need statics (later slice).

---

**Block 2026-12-23, from E9b (0.3.58):** open item closed (D92), its line verbatim.

- **O-40** 704.5c (ten poison) not in `RunSbaOnce`; lands with the first poison producer.

**Block 2026-12-23, from E9b (0.3.58):** State line moved out for room, verbatim.

- **Play O-8 / O-23:** no engine part left (0.3.41 `IsManaAbility`; `Test_B4_PlayO23_*`).

**Block 2026-12-24, from f1909c1 (0.3.62):** closed by 0.3.63 (D97), verbatim.

- **O-55** Path of Ancestry: needs a mana rider that makes a delayed trigger when the mana is spent (106.6a, 603.7a) on `addManaIdentity`, and a "shares a creature type with your commander" selector (0.3.50 report).

**Block 2026-12-24, from 2d360ac (0.3.63):** closed or changed by 0.3.64 (D98), verbatim.

- **O-1** Faithful Aura entry (host chosen before 616.1 ordering; declared approximation).
- **O-10** Auras / attachment (`enchantedCreature`); walkthrough reviewed and sound, parked.
- **O-21** Search gaps: another player's library (the target's controller's own: built), Open the Armory's Aura half, changeling.
- Batch 5 cards left: Ethereal Armor, All That Glitters (E8). Planeswalkers are not an engine card type yet.

**Block 2026-12-24, from 4bb23f7 (0.3.65):** closed or changed by 0.3.66 (D100), verbatim.

- **O-42** Protection reads a gone source's printed colours (declared approximation, D69).
- **O-67** Play-from-exile limits: D99. A gone source: printed lifelink only.
- Batch 5 cards left: Buster Sword.

**Block 2026-12-24, from e047260 (0.3.66):** closed or changed by 0.3.67 (D101), verbatim.

- **Next:** left-over cards: {X} rows 5, 8, 7, 6; modes rows 4, 6; convoke row 4; Auras card 4; Mystic Forge (each ruling plans them). Then token copies, then the small shapes in the cast-while-resolving ruling. Its Mosswort Bridge isn't built.
- Batch 5 cards left: Sword of the Animist; Kentaro.

**Block 2026-12-25, from 19fd231 (0.3.70):** still true, moved for room by 0.3.71 (D105), verbatim.

- **O-6** Fuzz pool has no skip-dies card (F1 fixed since D34).
- **O-8** Compiler fixture `oracle_v06_random.jsonl`: causes compared on schema-valid lines only.

**Block 2026-12-26, from f9898b8 (0.3.77):** closed by 0.3.78 (D115 and the Mask's new form), verbatim.

- **O-69** Boards of 60+ permanents are slow: own slice (0.3.66 report).
- **O-52** Mask of Memory's granted trigger reads "you" as the equipped creature's controller, not the Mask's; differs only after a control change (PR 23 review).

**Block 2026-12-26, from b40424f (0.3.78):** closed or changed by 0.3.79 (D116), verbatim.

- **O-44** `becomesTarget` from changed targets: no such effect yet.
- **O-32** Dice results tables built (D86: spell and triggered, untargeted rows; D93: activated, counters on this only); roll modifiers (706.3) not built.

## 2026-12-27 trim (milestone 4): HANDOFF.md as it stood at `2ad30d9`

Current state only; budgets: `CONTRIBUTING.md` "State size". Full text of every item below: `docs/archive/handoff-archive.md`
block "2026-12-17, from a1ce72f" (read only when a line points there). History: git log, `src/CHANGELOG.md`, `reports/`.

#### State <!-- budget 1700 -->
- **Version:** engine 0.3.83, `PlayerApi` 1.36.0, .NET 10 (D66). `dist/` at 0.3.83. Last: D119.
- **DSL:** v0.49, open (since 0.3.80): the next slice adds to it until the compiler takes it. v0.48 is frozen as 0.3.79 shipped it.
- **Next:** `REVIEWER_STATUS.md`.
- **Random-game pool:** next free seeds: % 64 == 62. A slice adds its files' prefix to `ShapeFilePrefixes`; `Test_Fuzz_1000` fails on one never played.
- **Play:** a re-pin brings no new question; `PermanentView.Prepared`, `CardView.PreparedBy` (1.36.0), `SeatView.AttackTaxes` (1.35.0), attacks only from the offered places (1.34.0), `Current`, `Original` on `ChooseCopyTargetsRequest` (1.33.0), `Monarch`, `sneak`, `return` (1.32.0), `LibraryTop`, `FaceDown` (1.31.0), `PermanentView.Level` (1.30.0), `Min` 0 on `AbilityTargetsRequest` and `ChooseObjectsRequest`, `ForPlayer`, `MaxAttackers`, `MustAttackTogether` (1.29.0), `AttackAssignment.PlaneswalkerId` (1.28.0: keep it in a rebuilt attack), `EntryChoiceRequest` kind `riot` (1.27.0), `AttackerOption.MustAttack` and `Suggested` (1.26.0: ignoring both is refused), `ChooseXRequest.SourceStackId` (1.25.0), `ChooseManaMixRequest`, `Items`, `ChooseXRequest` for counters (1.24.0), and older ones (PLAYER_API.md).
- **Finding:** 128 previews per bot decision miss the 1 s p95 target (0.3.41 report F1).
- **Partly built:** command zone A+B done; cost modifiers (not: coloured reductions, "costs N"; alternative costs only {0} with a commander).
- **Queued:** computed spell pumps other than `diceResult`; `stats` in `watcherSource`; O-15;
  PlayerApi minors (`EventsFor`, O-46, JSON `Payable`).

#### Batch 5 cards left to later slices <!-- budget 500 -->
Sword of the Animist.
Effect lists hold at most 3 effects (`maxEffects`). E6a cards not yet built: see the walkthrough's card table.

#### Open items <!-- budget 4300 -->
Full text: archive block. Archived: O-6, O-8, O-23, O-41. Closed: O-26 (D79), O-31 (D81), O-50 (D83), O-54 (D91), O-40 (D92), O-55 (D97), O-1 and O-10 (D98), O-42 (D100), O-69 (D115), O-52 (0.3.78), O-44 (D116).
- **O-86** Prepared: D119 (its limits).
- **O-85** Sagas: D118 (read ahead, lore removed, faces).
- **O-84** D117 (its limits; 508.1d with a tax).
- **O-83** "Copy target creature spell".
- **O-82** "Change the target" (115.7a to c); D116.
- **O-81** D111 to D114 (their limits).
- **O-80** D110 (its limits).
- **O-79** D109.
- **O-78** D108.
- **O-77** Planeswalkers: D107. Not: battles, "−X", emblems, tokens, double-faced, 606.5.
- **O-76** D106.
- **O-75** Shape cards' own tokens are missing in the random games (0.3.71 report).
- **O-74** D105.
- **O-73** Token copies: D104.
- **O-72** D103.
- **O-71** D102.
- **O-70** D101.
- **O-68** D100.
- **O-67** Play from exile: D99. A gone source: printed lifelink only.
- **O-66** Aura limits: D98. Ossification owes a test with a land that stops being yours or basic.
- **O-65** Convoke: D97 (delve, giving convoke or improvise, "each creature that convoked it").
- **O-64** {X} limits: D96.
- **O-63** Modes, gift: D95.
- **O-61** E10: D93. Not: `dies` "this or another".
- **O-62** Ward limits: D94 (a non-mana ward must always be asked).
- **O-60** E9b: D92.
- **O-59** E9a: D91.
- **O-58** E8b: D90.
- **O-57** E8a: D89.
- **O-56** E7b: D88.
- **O-53** D84: a linked return (610.3 "immediately") runs at the main loop's next pass, before SBAs and any priority.
- **O-51** D79's limits: a move a replacement could send onto the battlefield and 903.9b events keep one pass; a nested step order inside an emission is not staged.
- **O-49** Thorin's trigger counts damage to a player only (no battles in the engine).
- **O-47** Entry choices are not asked for tokens (D71).
- **O-46** Cards revealed as an entry cost or taken by a look (Dáin's Company): logged, not in `PlayerView`.
- **O-45** Hybrid Phyrexian (`{G/U/P}`) and unknown mana symbols are a named `Unimplemented` (Phyrexian built, D77).
- **O-43** `attachedBy`/host conditions read an attachment's printed types.
- **O-38** 205.1a set form ("becomes a [type]"), Kindred, multi-type tokens, reconfigure, per-type subtypes.
- **O-37** Self-entry replacement ids encode a possibly hidden object id (record only).
- **O-33** Shared condition gate for statics: `turn` not yet in `activateIf`, `interveningIf`, other replacements.
- **O-34** 704.5h deathtouch damage is kept until cleanup (SBA, walkthrough first).
- **O-35** 615.12 "damage can't be prevented" not built.
- **O-36** `optional` and `search` through delayed triggers.
- **O-27** Computed amounts not yet: "this way", replacements, statics other than modifyPT, non-permanent counts.
- **O-2** Retire the pre-Foundations damage-assignment order (510.1c-d); combat + decision type, walkthrough first.
- **O-3** D1 cleanup residual: legendary tokens, three-copy legend batch.
- **O-4** Not routed through `Selectors`: fixed player sets, `destroyAll`, replacement scope/instead.
- **O-5** `resolutionAffected`/`staticCount` have no hosting slot; `replacement` bodies via the v0.6 checker.
- **O-7** Layer 2/4 applicability not re-checked after 613.8a ordering (walkthrough first).
- **O-21** Search gaps: another player's library (the target's controller's own: built).
- **O-22** `PlaceOneTrigger` rechecks an intervening "if" at placement (603.4; record only, repro in archive).
- **O-20** No card data reaches a land with layer-4 type change or layer-6 lose-all-abilities.
- **O-24** Retire name mode (`CommanderDefIds`/`PartnerDefIds`) for command-zone mode (903.3).
- **O-32** Dice results tables built (D86: spell and triggered, untargeted rows; D93: activated, counters on this only); a number added to a roll only as Wyll's Reversal has it (D116).
- **O-30** Triggered targets: one chosen target built, also in lists; not two, not a listed `destroy`, not living weapon.
- **O-29** `sacrifice` is a trigger's own source only; chosen sacrifice only as an activation cost (0.3.49).
- **O-28** Not yet: a blocker blocking several attackers, "put into a graveyard from the battlefield",
  `orOn` with `combat`/`recipient`, `dealsDamage` with `isDealtDamage` in one ability.

#### Deferred slices <!-- budget 1200 -->
Written walkthrough and go-ahead before any code. Closed: O-11 (0.3.31), O-16 (0.3.38), O-19 (0.3.12).
- **O-9** Legend rule (704.5j): the controller chooses which to keep; needs a decision type.
- **O-12** Draw doubling (`mode: double` on draw).
- **O-13** Chosen-target `instead` (`preventDamage` with a chosen target).
- **O-14** A damage-emitting edge needs its own walkthrough and exclusion-set case.
- **O-15** Walkthrough C rest: C3 counter-amount modifiers (Hardened Scales shape).
- **O-17** No order choice among self entries made applicable by a redirect (D42); 614.12 vs "lose all abilities".
- **O-18** Clone `plusCounters` arrive after entry, not on the move (122.6).

#### Roles and process <!-- budget 400 -->
- Roles: engine builder (this repo); compiler builder (reads `contract/`); Play builder (reads `dist/engine-player-*` via
  the reviewer's relay); reviewer (reads GitHub). Process: `CLAUDE.md` "How work is done here" and `CONTRIBUTING.md`.

## 2026-12-31 (0.3.89)
- **O-87** closed (D125): three or more life-gain doublers: the spell never finished resolving (report 2026-12-31).
- **O-88** Lifelink's life is part of the damage event (`DamageDealt`), so an effect that replaces life gain (Boon Reflection, Rhox Faithmender) doesn't apply to it. 120.3f and 120.4c: results of damage, life gained by lifelink included, are modified by the effects that replace them. Older than 0.3.88; found while testing D125, left as is because the ruling changes no effect's reach.
- State line moved here: 0.3.85: Crucible's storage mana still isn't counted.
- **O-88** Lifelink's life is part of the damage event (`DamageDealt`), so an effect that replaces life gain (Boon Reflection, Rhox Faithmender) doesn't apply to it. 702.15b and 119.3 make it a life gain of its own. Older than 0.3.88; found while testing D125, left as is because the ruling changes no effect's reach.

## 2026-12-31 (0.3.90)
- **O-89** Repeating something N times (D126, 733.2), what it leaves out: loops over several steps or turns (an extra combat each round); a loop of only mandatory actions being a draw (733.4, 104.4b); a loop that two players share, where the one who can must stop (733.3); jumping ahead by arithmetic, so 1,000 rounds that each pay with one of 1,000 Treasures take minutes. Tokens that two different cards make are not "just like" each other, even with the same name and numbers, so a round that used one card's token can't go on with the other's: do a second round by hand first.
- From `HANDOFF.md` "State": 0.3.84 asks `SearchLibraryRequest` even with nothing eligible; Play has not been run against it.

## 2027-01-01 (0.3.91)
- **O-90** One effect on a described permanent (D127), what it leaves out: more than one target, "up to one", and a second effect in the same ability; an amount read from the trigger's event ("that much damage"); delayed triggers and triggers about "that creature"; the modes of a modal spell; a trigger that moves its own permanent (it may have left and come back, 400.7e); the supertype Snow (Squall Drifter);
  counters of other kinds. Found beside it, all older: the manifest allows four things the loader refuses (an effect of a delayed trigger that isn't built; "damage to each" beside a `targets` word; a keyword a spell gives for good; until v0.50, two subtypes joined by "or" as an activated ability's target). "-4/-0" is described as "-4/+0".
- From `HANDOFF.md` "State": Finding: 128 previews per bot decision miss the 1 s p95 target. 0.3.87 (§4zf of `docs/PLAYER_API.md`): trigger lines, `NoTargets`, `PublicChoices`, `ChosenEffects`. A new public kind of choice goes in `ChoiceOf`. Play's rows on "you may" texts no longer match.

## 2027-01-01 (0.3.92)
- **O-91** Playing ahead on guessed cards (D128), what it leaves out: `ImaginedGame.Copy`, several threads and the measuring command (part 3 of the walkthrough, its next slice); imagining from inside a cast, an activation or a resolution. `Imagine` itself takes about 2.4 ms mid-game with four players, most of it probably `KnownToSeat`'s walk through the records: too slow for a new guess at every try.
- From `HANDOFF.md` "State": 0.3.90 (§4zh): Play answers `LoopAnswerRequest` (bots accept). 0.3.89 (§4zg): a new mana cost goes in `WayOf`. 0.3.88: equal tokens share answers (`TokenGroups`, I25). 0.3.87 (§4zf of `docs/PLAYER_API.md`).

## 2027-01-01 (0.3.97)
- **O-94** Effects on a described group (D133), what they leave out: "other" in a spell or beside a target (it means other than the one named before; Exhilarating Elocution and In Oketra's Name are compiled that way today); counters of other kinds on a group; "you may"; a modal spell's modes; returning or exiling a group; a rule on a group goes on until the turn ends when its player has left the game.
- **O-93** "Can't block" on a group is built (D133 (1)). **O-90**: an activated ability that deals damage to each creature you control now loads, as the manifest says.

## 2027-01-01 (0.3.98)
- **O-95** Modes that take what a spell takes (D134), what they leave out: a mode of an activated ability and another ability of a card whose spell is modal (`v06.modes.effectsKinds`), modal triggers (603.3c); a search in a list of a triggered or activated ability.
- **O-94** A modal spell's modes take described groups now (D134).
- From `HANDOFF.md` "State": DSL v0.52 is frozen; PR 78 is repaired. Groups, proliferate and scry were built in 0.3.97 (D133), 227 cards.
