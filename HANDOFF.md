# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine **0.3.0 slice A1** (DSL 0.6 accepted; SHA in `reports/`). Previous release 0.2.19 = `1cad938`. Last reviewed `main`: `1cad938`.
- **A2 is the next stop point** (ruling 1cad938): `Selectors` replaces `TeamMatches`/target paths, v0.1-v0.5 lowered onto the v0.6 path, `LayerEntriesFor` order gate, I21 pin test. Then slices **B -> D1 -> D2 -> E -> C** (walkthrough §8).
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

- A1 findings (report 1cad938-sliceA1): subtype table is a Forge-derived proxy, not CR 205.3 text (swap when the pin text is readable); fixtures `Test`/`Hound`/`Seraph` are not CR subtypes, so A2 must decide whether card-side subtype validation applies only to files declaring 0.6 (recommended: yes); positions `resolutionAffected` and `staticCount` have no hosting slot yet; `replacement` bodies pass through un-recomposed until slice C; `Unimplemented` is a seventh rejection cause beyond the walkthrough's six; the `ContinuousEffectEntry` origin flag (ruling item 6) is not needed until a log shape changes.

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
