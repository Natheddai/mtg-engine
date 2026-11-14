# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine release **0.2.18 = `2af578a`** (DSL 0.5). Last reviewed `main`: `ac87f6a`.
- Compiler vendors `contract/` at the release SHA the reviewer names.
- Roles: Engine builder (this repo), Compiler builder (own repo; reads only
  `contract/`), Reviewer (separate chat; reads GitHub: commits, CI
  check-runs, `reports/`).

## Open items
- Fuzz findings (ruling `ac87f6a`): branch `slice-a/fuzz-examples` (red, keep, merge only when green).
  Walkthrough `docs/walkthroughs/2026-11-13-damage-resume-tail.md` awaits go-ahead (tail double-run;
  `BlockerOrders` prune in `ApplyPlayerGone`; `ValidateState` Seq-vs-index check).
- I2 checks record-ness, not immutability. I11 checks only that `DependencyOrder` exists. Both owed.

## Deferred slices (written walkthrough + go-ahead before any code)
- Auras / attachment (`enchantedCreature` static target).
- Infinite shields (no-amount prevention).
- Draw doubling (`mode: double` on draw; today a named rejection).
- Chosen-target `instead` (`preventDamage` with a chosen target).
- Any edge that emits damage. It owes the end-to-end `DamageResume` test with
  a non-empty exclusion set.
- CR 704.5j legend rule: the controller chooses which legend to keep (the
  engine keeps the lowest id). Needs a decision type.

## Process (full text: `CLAUDE.md`, `CONTRIBUTING.md`)
- One slice, then stop. Push to `origin/main`; CI green on the pushed SHA;
  report in `reports/<date>-<short-head>.md`.
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment). Never force-push.
