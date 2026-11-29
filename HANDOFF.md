# Engine handoff (State)

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## State
- **Version:** engine 0.3.23, Card DSL schema v0.17.
- **Current ruling:** `4a1c595` — command-zone walkthrough approved with changes; part A coded (0.3.23): setup (903.6/903.7),
  casting with the tax (903.8), 704.6d with the decline flag, commander damage (704.6c/903.10a), "controls a commander"
  (INT-16), leave cases (a), (b), (c), (f); the command-zone fuzz arm; selector `token` at `effectCount`. D55.
- **Command zone:** part A done. Part B (next, 0.3.24): 903.9b (walkthrough §3.2) with draws (Q3, a declared approximation:
  a draw redirected to the command zone is a replaced draw), Q5 (re-offer after a later change), the reserved replacement
  index 62 as a named constant rejected by name at load, leave cases (d) and (e). The finish-line game from the three real
  decklists waits for a user decision (none of the three commanders compiles yet; reviewer to rule).
- **Cost modifiers:** parts 1 and 2 done (0.3.22). Not yet: coloured reductions (118.7b-d), {X} (W5), alternative costs
  (Kíli, Buster Sword), "costs N" (W6), "historic" (Excalibur, not expressible). Embercleave's enters-attach trigger and The
  Lonely Mountain's token (`createToken` in an activated ability) are separate vocabulary.
- **This slice touched:** `Events.cs`, `State.cs`, `Objects.cs`, `Engine.cs`, `EngineActivated.cs`, `Effects.cs`, `Costs.cs`,
  `Decisions.cs`, `ReplacementOrder.cs`, `DslV06Tables.cs`; schema v0.17 `token` description; contract pack.
- **Next slice:** command zone part B, after review of part A.
- **Queued (no work now):** a spell carrying `pump`/`grantKeyword` ("creatures you control get +N/+M until end of turn"),
  with the mass pumps (ruling 2d60a72); from the compiler's `fb9e670`: a `stats` field in `watcherSource` ("another creature
  with power 2 or less enters"), and an optional ("you may") slot in triggered abilities (ruling d4391ad).
- **Finding:** protection (702.16) is not implemented (no keyword); queued with new keywords (ruling 9919ea8).

## Open items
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
  auto-answer flag set (`StaticGuard`), so that cause is ruled out from here on. Cause unknown; record only.
- **O-24** — Retire name mode (`CommanderDefIds`/`PartnerDefIds`, D1) once its tests move to command-zone mode: there a
  token copy or Clone of your commander "is" your commander (a known wrong answer, 903.3). Command-zone mode is the general
  rule; name mode is the special case (ruling 4a1c595 change 4).
- **O-25** — Until part B (903.9b), a commander put into its owner's hand or library goes there: a bounced or tucked commander
  is not offered the command zone (704.6d covers graveyard and exile only). Cast from the hand it pays no tax and isn't counted.
- **O-8** — Compiler fixture `tests/fixtures/oracle_v06_random.jsonl`, stamp
  0.8: 2,000/2,000 agree, cause compared on schema-valid lines only; a
  schema-invalid line's cause is unspecified (ruling 1641bdf).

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
