# Engine handoff (State)

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## State
- **Version:** engine 0.3.9, Card DSL schema v0.10.
- **Last code commit this file describes:** `067d585` — 0.3.9, stored-controller
  sweep + I23 (ruling 7a205ad; full detail in `src/CHANGELOG.md`
  `[Unreleased] — 0.3.9`).
- **Current ruling:** `4c2faf9` — reviews `067d585` (verdict: Sweep approved,
  CI green); approves the C walkthrough, narrowed (§1); starts this
  session-start-overhaul slice (§2, docs only — Builder: Sonnet).
- **This slice touches:** `CLAUDE.md` (Start), `HANDOFF.md` (this file,
  State), `docs/DECISIONS.md` (adds an ID index only — no entry's text
  changed), `docs/INVARIANTS.md` (adds one `### I<n> — ...` heading per item
  for the new exact-match lint — no invariant's meaning, number or test
  changed), and a new `.github/workflows/docs-lint.yml`. No code and no
  Reference *content* (INVARIANTS/INTERPRETATIONS semantics) changed.
- **Next slice:** C0/C1 code, per ruling 4c2faf9 §1 (Builder: Opus) — self-entry
  replacements (`enterTapped`, `enterUntapped`, `enterWithCounters`, `unless`,
  synthesised self entries, card-level `entersTapped` lowered), INT-6 `unless`
  (evaluate on pre-move state; same-time entries uncounted), both-orders tests
  (`enterTapped` vs `enterUntapped`, two `enterWithCounters` on one object),
  and the F3 fix (a step-trigger's scope was being discarded). Then, per the
  standing order (ruling f6ebf39, revised 669541a): attachment follow-ups ->
  multi-type cards -> Auras resume (O-10 below; parked since 669541a, due
  after slice E — E1 and E2 are both done).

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
  done, E1/E2.) In scope for slice C.
- **O-5** — Positions `resolutionAffected` and `staticCount` have no hosting
  slot yet; `replacement` bodies pass through until slice C (accepted, pinned
  by tests).
- **O-6** — F1 (the fixed-point SBA draw, INT-1/104.4b) has been fixed since
  D1 Part A (DECISIONS index D34); the fuzz pool still has no skip-dies card
  (no new fuzz vocabulary was added in D1).
- **O-7** — Layer 2/4 applicability is decided once against printed
  controller/types; an entry that depends on another (613.8a) is ordered
  after it, but its own applicability is not re-checked. Observable with 3+
  players since B2 (gain control vs. an "other creatures you control" control
  static). Walkthrough first.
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
