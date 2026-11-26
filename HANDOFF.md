# Engine handoff — open items

Current state only. History: git log, `src/CHANGELOG.md`, `reports/`, `docs/archive/`.

## Heads
- Engine **0.3.0 slice A2** (DSL 0.6; SHA in `reports/`). A1 = `6f58832` (approved, ruling 7cf8241). Last reviewed `main`: `7cf8241`.
- Engine **0.3.1**: CR pin 2026-11-06; slice **B1** (activated abilities, costs, timing/limits, 302.6, fizzle), approved in ruling 7ed61a8.
- Engine **0.3.2**, DSL **0.7**: slice **B2** (effect lists, resolution-created effects with origin flag / locked set / 613.7b,
  `pump`/`grantKeyword`/`gainControl`, derived mana abilities with 605.1a's library criterion, `ManaChoiceRequest`, painland)
  per ruling 7ed61a8-B2, approved in ruling 9be8fc7.
- Engine **0.3.4**, DSL **0.8**: D1 copy commit (707.2, walkthrough approved in ruling d6bfe2f); D1 walkthrough `0d02ded` (INT-1 SBA
  loop, layer 2/4 re-check) awaits go-ahead, no code yet. Corpus re-vendored; Perchance trigger scenarios encoded (all 40 subjects
  rejected by the loader: non-self enters/dies triggers, Artifact/Enchantment types, auras, batching). Then AE -> Auras/Enchantment -> C -> E -> attachment follow-ups -> multi-type cards (ruling f6ebf39; re-ranked after each slice).
- Engine **0.3.9**, DSL **0.10**: stored-controller sweep + I23 (ruling 7a205ad). C walkthrough
  `docs/walkthroughs/2026-11-21-c-enters-tapped-replacement-scope.md` awaits go-ahead, no code.
- Engine 0.3.8, DSL 0.10: slice **E2** (attack and combat-damage watchers, equipped-creature triggers, INT-4 ext.,
  INT-5 self damage counting, derived controllers for self leave/damage triggers and attack/block legality), ruling b40c0c9.
  Approved (ruling 7a205ad). Next per ruling f6ebf39 order: C (enters-tapped + replacement scope) -> attachment follow-ups -> multi-type
  cards; Auras resume after E.
- Engine 0.3.7, DSL 0.9: slice **E1** (watcher triggers for dies/enters/leaves, trigger groups, INT-4, I22, LKI
  characteristics + attachments, `GameObject.IsToken`), ruling 4ff86d6; approved in ruling a079afb, with T1 fixes (watcher
  derived controller; `ResolveAll` settles). E2 addendum `docs/walkthroughs/2026-11-21-e2-attacks-combat-damage.md` awaits
  go-ahead, no code (needs schema v0.10). 14 of the 40 Perchance scenarios are games now.
- Engine 0.3.6, DSL 0.8: plain **Enchantment** type + subtype gate (ruling 669541a). **Auras are parked**: the walkthrough
  `docs/walkthroughs/2026-11-20-auras-enchantment.md` was reviewed and is sound; resume after slice E. Corpus re-vendored (compiler 8ba2d48, ruling 9b8ced6). E walkthrough
  `docs/walkthroughs/2026-11-20-e-trigger-scope.md` awaits go-ahead, no code (proposes E1/E2 split, schema v0.9 `token`/`oneOrMore`).
- Engine 0.3.5, DSL 0.8: slice **AE** (Artifact type, Equipment, equip, 704.5n, 613.7e, I20), approved in ruling
  edb1cc6; T1 `equipNeedsEquipmentSubtype` + own fix `spellBodyNotOnArtifact`. Auras/Enchantment walkthrough
  `docs/walkthroughs/2026-11-20-auras-enchantment.md` awaits go-ahead, no code (needs schema v0.9 for the enchant selector).
- Engine 0.3.3, DSL 0.8: contract fixes per ruling 9be8fc7 (+ copy amendment).
- Compiler vendors `contract/` at the release SHA the reviewer names.
- Roles: Engine builder (this repo), Compiler builder (own repo; reads only
  `contract/`), Reviewer (separate chat; reads GitHub: commits, CI
  check-runs, `reports/`).

## Open items
- Faithful Aura entry (v0.6 design §7.2): the Aura's host is chosen **before** 616.1 ordering (declared approximation, accepted in ruling f9ee7a7). A faithful form (choice after ordering, before commit) is **required before any effect can put an Aura onto the battlefield without casting it**; until then the loader must reject such effects (reachability gate, v0.6 §6.6).
- Retire damage-assignment order. The engine's `BlockerOrders` models the pre-Foundations rule (CR 509.2 /
  old 510.1c). Current CR 510.1c–d (Nov 2025): a blocked or multiply-blocking creature's damage is
  "divided as its controller chooses among them" at the damage step; no order is announced at declare blockers.
  Combat + a decision type, so walkthrough first.
- D1 Part B done (613.8a-c battlefield-wide, INT-2). D1 Part C done (704.3: one check is one event, `StateBasedActionsEvent`
  marker; INT-3 look-back to S0), awaiting review.
- D1 closed (cleanup slice): 704.5j groups by `DerivedController`; the pre-0.6 loader rejects `createToken.supertypes` (named).
  Legendary tokens are future vocabulary. A three-copy legend batch is still not expressible (one effect per spell).
- T1 (ruling 8f3814e): pre-0.6 lowering rejects, by name, every field it would drop (addMana `amount: 1` is the identity
  exception). Approved (ruling 4323f8e).
- AE (Artifacts + Equipment): walkthrough `docs/walkthroughs/2026-11-20-ae-artifacts-equipment.md` approved (ruling f6ebf39);
  implemented (engine 0.3.5). Awaiting review. Order after AE (revised in ruling 669541a: Auras parked after E): plain Enchantment (done) -> E walkthrough -> C (enters-tapped + replacement scope) -> E (trigger scope, incl.
  "whenever equipped creature attacks/dies") -> attachment follow-ups -> multi-type cards (Ancient Den stays rejected).

- Subtype table: regenerated from CR 205.3 (2026-11-06) in 0.3.1 (ruling 50fa442).
- Positions `resolutionAffected` and `staticCount` have no hosting slot yet; `replacement` bodies pass through until slice C (accepted, pinned by tests).
- Not routed through `Selectors` yet: fixed player sets (`you`/`eachOpponent`/`eachPlayer`), `destroyAll`, replacement `scope`/`instead` matching (slice C), (trigger sources: all five object events done in E1/E2).

- F1 fixed in D1 Part A (0.3.4): a fixed-point SBA pass ends the game as a draw (INT-1, 104.4b). The fuzz pool still has no
  skip-dies card (no new fuzz vocabulary in D1).
- Layer 2/4 applicability is decided once against printed controller/types; an entry that depends on another (613.8a) is
  ordered after it but its own applicability is not re-checked. Observable with 3+ players since B2 (gain control vs an
  "other creatures you control" control static). Layers: walkthrough first. (B2 finding; D1 per ruling 9be8fc7)
- Compiler fixture (`tests/fixtures/oracle_v06_random.jsonl`) at stamp 0.8: 2,000/2,000 agree (cause compared on schema-valid
  lines only; schema-invalid input is "rejected", cause unspecified, ruling 1641bdf).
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
