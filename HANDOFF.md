# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine release **0.2.19** (DSL 0.5; SHA in `reports/`, slice C). Previous: 0.2.18 = `2af578a`. Last reviewed `main`: `aa7cf25`.
- Compiler vendors `contract/` at the release SHA the reviewer names.
- Roles: Engine builder (this repo), Compiler builder (own repo; reads only
  `contract/`), Reviewer (separate chat; reads GitHub: commits, CI
  check-runs, `reports/`).

## Open items
- 704.3 simultaneity: SBAs are applied one action per pass (e.g. two lethal-damaged creatures, one shrinking the other). Needs its own walkthrough; recorded as a known approximation in DECISIONS (2026-11-14).
- Effect-driven battlefield entry and Clone copies do not set the enters-tapped flag from the right definition (`Engine.cs` moveZone-to-battlefield path passes no `tapped`; the Clone path uses the Clone's flag, not the copied permanent's; CR 614.12). Report-only finding from the v0.6 second opinion; reachability from a loadable card not established.
- Faithful Aura entry (v0.6 design §7.2): the Aura's host is chosen **before** 616.1 ordering (declared approximation, accepted in ruling f9ee7a7). A faithful form (choice after ordering, before commit) is **required before any effect can put an Aura onto the battlefield without casting it**; until then the loader must reject such effects (reachability gate, v0.6 §6.6).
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
