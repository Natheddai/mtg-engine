# Engine handoff (State)

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## State
- **Version:** engine 0.3.28, Card DSL schema v0.21.
- **Current ruling:** `55a36c4` — 0.3.27 approved; "you may" walkthrough approved with changes (A1: no question when every
  target is illegal, 608.2b, and cite 608.2c/608.2d; A2: `ifYouDid` on every effect of the "if you do" sentence, each needing an
  earlier `optional` effect in the same ability; "if you don't" an open item; "ask even when the effect would do nothing" a
  declared approximation in DECISIONS). Slice 4a coded (0.3.28): targets for triggered abilities (603.3d, 608.2b; D60),
  triggered `attach` (Frodo's form), `stats` evaluated, check-card reach blocker for fliers; checker republished
  (`dist/engine-checkcard-0.3.28`, built from `943c1e8`). **Vrondiss and Frodo stay unsupported** until "you may" (slice 4b).
- **Command zone:** parts A and B done (903.6–903.10a, 704.6c/d). The finish-line game from the three real decklists waits for
  a user decision (none of the three commanders compiles yet; reviewer to rule).
- **Cost modifiers:** parts 1 and 2 done (0.3.22). Not yet: coloured reductions (118.7b-d), {X} (W5), alternative costs
  (Kíli, Buster Sword), "costs N" (W6), "historic" (Excalibur, not expressible). Embercleave's enters-attach trigger and The
  Lonely Mountain's token (`createToken` in an activated ability) are separate vocabulary.
- **This slice touched:** `Engine.cs` (`PlaceInOrder`, `PlaceOneTrigger` targets, `SubmitTriggerTargets`, resolution recheck
  and attach), `EngineActivated.cs`/`EngineWatchers.cs`, `Selectors.cs` (`stats`), `Cards.cs`/`Objects.cs`/`Events.cs`/
  `Decisions.cs` (null-omitted `TargetSpec`, `TriggerId`), `Dsl.cs`/`DslV06*.cs` (`triggerTarget`, `positionsSince`),
  `Describe.cs`, `CheckCard.cs`, `ManifestOracle.cs`, `FuzzTests.ValidateState` (trigger-target staging); schema v0.21 and the
  contract pack; `docs/BLOCK_MAP.md`; checker in `dist/`.
- **Next slice:** 4b, "you may" (0.3.29, schema v0.22): walkthrough §A with ruling 55a36c4's changes 1–3; Vrondiss and Frodo
  end to end (yes and no); the fuzz reaches both answers; checker `dist/engine-checkcard-0.3.29`. Then the rest of milestone 1.
- **Queued (no work now):** a spell carrying `pump`/`grantKeyword` ("creatures you control get +N/+M until end of turn"),
  with the mass pumps (ruling 2d60a72); from the compiler's `fb9e670`: a `stats` field in `watcherSource` ("another creature
  with power 2 or less enters"), and an optional ("you may") slot in triggered abilities (ruling d4391ad).
- **Finding:** protection (702.16) is not implemented (no keyword); queued with new keywords (ruling 9919ea8).

## Open items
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

- **O-30** — 0.3.28 (ruling 55a36c4): a triggered ability's chosen target exists only as a triggered `attach`'s `attachment`
  (yours, a permanent). Not yet: targets in other triggered effects or other controllers; living weapon's "attach this to it"
  (Unimplemented); an Equipment that is also a creature can't be written (multi-type cards), so 301.5c for a triggered attach is
  untested for a triggered attach (the walkthrough §B3 case; `ResolveAttach` defers to `LegalEquipHost`).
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
- **O-11** — Infinite shields (no-amount prevention).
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
  names). Reviewer (separate chat; reads GitHub: commits, CI check-runs,
  `reports/`).

## Process (full text: `CLAUDE.md`, `CONTRIBUTING.md`)
- One slice, then stop. Push to `origin/main`; CI green on the pushed SHA;
  report in `reports/<date>-<short-head>.md`.
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment). Never force-push.
