# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine **0.3.0 slice A2** (DSL 0.6; SHA in `reports/`). A1 = `6f58832` (approved, ruling 7cf8241). Last reviewed `main`: `7cf8241`.
- Engine **0.3.1**: CR pin 2026-11-06; slice **B1** (activated abilities, costs, timing/limits, 302.6, fizzle), approved in ruling 7ed61a8.
- Engine **0.3.2**, DSL **0.7**: slice **B2** (effect lists, resolution-created effects with origin flag / locked set / 613.7b,
  `pump`/`grantKeyword`/`gainControl`, derived mana abilities with 605.1a's library criterion, `ManaChoiceRequest`, painland)
  per ruling 7ed61a8-B2, approved in ruling 9be8fc7.
- Engine **0.3.3**, DSL **0.8**: contract fixes per ruling 9be8fc7 (+ copy amendment). **Next: D1**, whose first commit is
  the 707.2 copy fix once its walkthrough (`docs/walkthroughs/2026-11-19-copy-activated-abilities.md`) is approved; D1 also
  takes the F1 SBA loop (INT-1: a draw) and the layer 2/4 re-check finding. Then D2 -> E -> C.
- Compiler vendors `contract/` at the release SHA the reviewer names.
- Roles: Engine builder (this repo), Compiler builder (own repo; reads only
  `contract/`), Reviewer (separate chat; reads GitHub: commits, CI
  check-runs, `reports/`).

## Open items
- 704.3 simultaneity: SBAs are applied one action per pass (e.g. two lethal-damaged creatures, one shrinking the other). Needs its own walkthrough; recorded as a known approximation in DECISIONS (2026-11-14).
- Faithful Aura entry (v0.6 design §7.2): the Aura's host is chosen **before** 616.1 ordering (declared approximation, accepted in ruling f9ee7a7). A faithful form (choice after ordering, before commit) is **required before any effect can put an Aura onto the battlefield without casting it**; until then the loader must reject such effects (reachability gate, v0.6 §6.6).
- Retire damage-assignment order. The engine's `BlockerOrders` models the pre-Foundations rule (CR 509.2 /
  old 510.1c). Current CR 510.1c–d (Nov 2025): a blocked or multiply-blocking creature's damage is
  "divided as its controller chooses among them" at the damage step; no order is announced at declare blockers.
  Combat + a decision type, so walkthrough first.
- I2 checks record-ness, not immutability. I11 checks only that `DependencyOrder` exists. Both owed.

- Subtype table: regenerated from CR 205.3 (2026-11-06) in 0.3.1 (ruling 50fa442).
- Positions `resolutionAffected` and `staticCount` have no hosting slot yet; `replacement` bodies pass through until slice C (accepted, pinned by tests).
- Not routed through `Selectors` yet: fixed player sets (`you`/`eachOpponent`/`eachPlayer`), `destroyAll`, replacement `scope`/`instead` matching (slice C), trigger `scope` (slice E).

- F1: skip-a-death replacement + lethal damage loops the SBA pass forever (found in B1 fuzz; not fixed; the fuzz pool avoids
  it). Ruled INT-1 (`docs/cr/INTERPRETATIONS.md`): a replaced SBA counts as performed, the loop is a draw (104.4b). D1.
- Layer 2/4 applicability is decided once against printed controller/types; an entry that depends on another (613.8a) is
  ordered after it but its own applicability is not re-checked. Observable with 3+ players since B2 (gain control vs an
  "other creatures you control" control static). Layers: walkthrough first. (B2 finding; D1 per ruling 9be8fc7)
- Activated abilities read the printed definition, not the copy-effective one (707.2): a copy lacks the copied object's
  activated abilities and keeps its own printed ones. Walkthrough written (2026-11-19, awaiting approval); the fix is
  D1's first commit. COMPILER_README lists it under known limitations. (B1 bug, found in B2)
- Compiler fixture (`tests/fixtures/oracle_v06_random.jsonl`): 16 schema-valid lines differ because it was made with the
  0.3.1 manifest; the compiler should regenerate it against 0.3.3 (`expected-diff.json` lists them).
- Declared approximations (B1, accepted in ruling 7ed61a8): activation costs are paid in one fixed order (601.2h lets the
  player choose); ward is an added cost, not a trigger (702.21a). Both in DECISIONS (0.3.1 activation path).

## Deferred slices (written walkthrough + go-ahead before any code)
- Auras / attachment (`enchantedCreature` static target).
- Infinite shields (no-amount prevention).
- Draw doubling (`mode: double` on draw; today a named rejection).
- Chosen-target `instead` (`preventDamage` with a chosen target).
- Any edge that emits damage (the end-to-end `DamageResume` both-orders test exists since 0.2.18;
  a damage-emitting edge still needs its own walkthrough and an exclusion-set case).
- CR 704.5j legend rule: the controller chooses which legend to keep (the
  engine keeps the lowest id). Needs a decision type.

## Process (full text: `CLAUDE.md`, `CONTRIBUTING.md`)
- One slice, then stop. Push to `origin/main`; CI green on the pushed SHA;
  report in `reports/<date>-<short-head>.md`.
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment). Never force-push.
