# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine release **0.2.19** (DSL 0.5; SHA in `reports/`, slice C). Previous: 0.2.18 = `2af578a`. Last reviewed `main`: `aa7cf25`.
- Compiler vendors `contract/` at the release SHA the reviewer names.
- Roles: Engine builder (this repo), Compiler builder (own repo; reads only
  `contract/`), Reviewer (separate chat; reads GitHub: commits, CI
  check-runs, `reports/`).

## Open items
- Retire damage-assignment order. The engine's `BlockerOrders` models the pre-Foundations rule (CR 509.2 /
  old 510.1c). Current CR 510.1c–d (Nov 2025): a blocked or multiply-blocking creature's damage is
  "divided as its controller chooses among them" at the damage step; no order is announced at declare blockers.
  Combat + a decision type, so walkthrough first.
- I2 checks record-ness, not immutability. I11 checks only that `DependencyOrder` exists. Both owed.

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
