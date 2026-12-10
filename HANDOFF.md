# Engine handoff (State)

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## State
- **Version:** engine 0.3.33, Card DSL schema v0.24 (unchanged). Player surface `PlayerApi` 1.0.0 (unchanged). **Runtime: .NET 10
  (`net10.0`, LTS)** since engine PR 5 (user decision 2026-12-05, D66; no ruling, no version cut, no code change).
  `dist/engine-player-0.3.33/` and `dist/engine-checkcard-0.3.33/` (from engine PR 4) are .NET 8 builds made before this move;
  **0.3.34 is the first .NET 10 `dist/`**, so Play (and the compiler's checker runner) must be on .NET 10 before taking it.
- **Open walkthrough (no ruling; user request, 2026-12-10):** `docs/walkthroughs/2026-12-10-mana-during-payment.md`:
  tap mana sources while paying (601.2g, 605.3a) and offer every affordable target (601.2c). Fixes the playtest bug where
  Dwarven Mauler hid Dáin from Basilisk Collar's equip targets. **Waiting for review; no code before its go-ahead.**
- **Previous slice (no ruling; user request via the coordinator, 2026-12-10):** the first player's first-turn draw is skipped only
  in two-player games (103.8a); in three- or more-player games nobody skips it (103.8c). Before, every game skipped it.
  Touched `Engine.cs` (draw step), `RuleTests_Turns.cs` (two tests), two seeded tests (`ComputedAmountTests` seed,
  `LeaveForced` one forced setup), `src/CHANGELOG.md`. No version cut, manifest unchanged; Play's 4-player records change
  from turn 1 at its next re-pin. No decision ID used (D67 stays reserved for the combat preview build).
- **Current ruling:** `72600a6` — multi-type build (engine PR 2) approved; this slice (no engine code): rulings committed
  verbatim, the merge rule in `CLAUDE.md`/`CONTRIBUTING.md` (the review thread merges after an approving verdict and green CI),
  `dist/engine-player-0.3.33/` and `dist/engine-checkcard-0.3.33/` (built from `91fe4d6`, code tree of `3046746`; 0.3.32 folders
  replaced, the reviewer's relay keeps them), and the **written walkthrough for `PlayerApi` 1.1.0**
  (`docs/walkthroughs/2026-12-05-player-surface-1.1.md`): the combat preview (asks 3/3b) and asks 1, 2, 4, 5. **Waiting for
  review; no build before its go-ahead.** Proposed: 1.1.0 = asks 1-4 (preview first), 1.2.0 = ask 5; invariant I24 and D67 at
  build (D66 is .NET 10). Earlier: `5d9d7e3` (multi-type build), `dc1d3cf`, `f6653ff`/`f6a4b8c` (player surface).
- **Milestone 1:** all four commanders run in the engine from the compiler's cards. The decks (relay `compiler-decks-cb453d1`) are
  vendored in `src/MtgEngine.Tests/decks/` and play a four-player game in CI (`DeckGameTests`, seeds 0-9).
- **Command zone:** parts A and B done (903.6–903.10a, 704.6c/d).
- **Cost modifiers:** parts 1 and 2 done (0.3.22). Not yet: coloured reductions (118.7b-d), {X} (W5), alternative costs
  (Kíli, Buster Sword), "costs N" (W6), "historic" (Excalibur, not expressible). Embercleave's enters-attach trigger and The
  Lonely Mountain's token (`createToken` in an activated ability) are separate vocabulary.
- **This slice touched:** the three `.csproj` files (`net10.0`), `ci.yml` (`setup-dotnet` 10.0.x), `CLAUDE.md` (setup line,
  `dotnet-sdk-10.0`), `src/README.md`, `CHANGELOG.md`, `DECISIONS.md` (D66).
  Earlier (engine PR 4): docs only (`CLAUDE.md`, `CONTRIBUTING.md`, the walkthrough, this file, `src/CHANGELOG.md`), `rulings/`,
  `dist/`. Next slice (the build, after review) touches a new `EnginePreview.cs`, `PlayerApi.cs`, `Decisions.cs`, `Engine.cs`
  (one `CanBlock` predicate, sandbox priority without offers, `PlaceOneTrigger` drop), `Dsl.cs`/`DslVocabulary` (two
  classification tables), `docs/PLAYER_API.md`, `docs/INVARIANTS.md` (I24 if adopted).
- **Queued (no work now):** a spell carrying `pump`/`grantKeyword` ("creatures you control get +N/+M until end of turn"),
  with the mass pumps (ruling 2d60a72); a `stats` field in `watcherSource` (compiler `fb9e670`). Player surface later minors:
  `EventsFor` (§3), revealed cards in the view, per-id sentences for trigger/replacement order (A-4), a JSON form of `Payable`.
- **Finding:** protection (702.16) is not implemented (no keyword); queued with new keywords (ruling 9919ea8).

## Open items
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
- **O-33** — Ruling 767b7d2 Q2: the shared condition gate for statics (`staticGate`); `turn` is built only in a damage
  replacement's `while` (not statics, `activateIf`, `interveningIf`, or other replacement events).
- **O-34** — Ruling 767b7d2: 704.5h counts deathtouch damage dealt "since the last time state-based actions were checked", but
  `DeathtouchDamage` stays set until damage is removed at cleanup (SBA is commit path: walkthrough first). The logged SBA reason
  text still says "704.5g: deathtouch" (kept for log bytes; comments now cite 704.5h).
- **O-35** — Ruling 767b7d2 Q3: 615.12 "damage can't be prevented" (no flag; prevention would need to skip, with a both-orders test).
- **O-36** — Ruling 767b7d2: carry `optional` and `search` through delayed triggers (`DelayedTrigger` has neither slot; today both
  are named Unimplemented, manifest `delayedTriggers`).
- **O-26** — Ruling 9571415 (deviation 1 of 0.3.24): apply 616.1f for every event (stored entries that become applicable
  after another replacement changed the event), with a test on a non-commander event; today only commander events (D56 (c))
  and self entries (D42) do. In whichever slice next touches the replacement pass.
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
  effect in a triggered ability (so `ifYouDid` there), are not built.
- **O-30** — 0.3.28 (ruling 55a36c4; ruling 348cdd9 adds: `TriggerTargetMatches` is a second target-legality path to unify): a triggered ability's chosen target exists only as a triggered `attach`'s `attachment`
  (yours, a permanent). Not yet: targets in other triggered effects or other controllers; living weapon's "attach this to it"
  (Unimplemented); an Equipment that is also a creature can't be written (multi-type cards), so 301.5c for a triggered attach is
  untested for a triggered attach (the walkthrough §B3 case; `ResolveAttach` defers to `LegalEquipHost`). 0.3.33: that test exists
  (`MultiTypeTests.Test_MT_O30_TriggeredAttach_CreatureEquipment_DoesNothing`).
- **O-29** — 0.3.27 (ruling 708cf4d): `sacrifice` is a triggered ability's own source only. Not yet: a chosen sacrifice
  ("sacrifice a creature", 701.21a with a choice), in spells or activated abilities; `createToken` in activated abilities.
- **O-28** — 0.3.26 (ruling 684f7ce): not yet: a creature that blocks several attackers (a blocker is assigned once; 509.3a's
  "even if it blocks several" is unreachable), "becomes tapped", "becomes the target", "cast", "beginning of combat", "put into a
  graveyard from the battlefield" (milestone 3); `orOn` with `combat`/`recipient`; `dealsDamage` with `isDealtDamage` in one
  ability; a triggered pump on anything but its source.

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
- **O-15** — Rest of walkthrough C (deferred by ruling 4c2faf9 §1): other-scope
  entry replacements (`replaces.affected`, "creatures your opponents control enter
  tapped", their own schema version), C2 `optionalCost` ("as this enters, you may
  pay/reveal", a decision type), C3 counter-amount modifiers (Hardened Scales shape).
- **O-16** — DECISIONS D41: tokens (token copies included) ignore entry
  replacements; lifts only with token routing (I19 re-proof first).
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
