# Changelog

Keep-a-changelog style. Changesets land as git commits (tagged `engine-v0.2.N`
per release), one reviewed slice at a time. `Unreleased` tracks the current batch.

## [Unreleased] — docs + I1 hardening; non-string enum fields reject (I9)

### Non-string enum fields reject with a named reason — behaviour change

- `ParseCard` first runs `NonStringEnumField` over the whole card (skipping
  the test-only `expect` block): a field in `DslVocabulary.EnumStringFields`
  holding anything but a string (null = absent) rejects the card with
  `<field> must be a string (got <JsonValueKind>)`, e.g. `layout must be a
  string (got Number)`; a field in `EnumStringArrayFields` that is not an
  array of strings rejects with `<field> must be an array of strings (got
  <kind>)` or `(got <kind> at [i])`. It runs before every other card check,
  so it is the card's reason and no later read sees the bad value.
- Tables: `EnumStringFields` = every enum/const-valued field of the v0.5
  schema (color, condition, cost, damageScope, delayUntil, destination,
  duration, event, kind, layout, mode, newTargets, node, on, player, scope,
  static, target, targets) plus closed-set strings the schema leaves open
  (fromZone, toZone, keyword); `EnumStringArrayFields` = colorIdentity,
  types, supertypes, keywords, colors, addTypes, removeTypes. Each name was
  checked to be string-typed everywhere it appears in the v0.5 schema.
- Fields found misbehaving before the fix (property test over every shipped
  card in `cards.json` + `contract/examples`):
  - **loaded silently:** `layout`, `scope`, `targets`, `damageScope`,
    `newTargets`, `delayUntil`; `colorIdentity`, `keywords`, `supertypes`
    (given as a string, or with a non-string element);
  - **crashed the loader** (`InvalidOperationException`, not a named
    rejection): `color` and `target` in a land's `addMana` effect, and a
    non-string `layout` together with `faces`.
- Unchanged: every existing rejection text; every shipped card still loads
  (all 30 examples pass `check-card`); manifest unchanged.
- Test: `Test_Dsl_NonStringEnumFieldsNeverLoadSilently` — exact texts
  (`"layout": 3` rejects; a normal card and `"layout": null` load; `layout`
  3 + `faces` rejects instead of crashing) plus the property: every enum
  field of every shipped card set to a number (array fields: to a string, and
  their first element to a number) must never load and never throw anything
  but the file-level `InvalidDataException`.

### CI (GitHub Actions)

- `.github/workflows/ci.yml` as ruled: on every push and PR, ubuntu-24.04,
  .NET 8: two-project shape (suite + 1000 fuzz), single-assembly shape, then
  contract freshness (live manifest == `contract/capabilities.json`); logs
  uploaded as `suite-logs`. The result-line check is anchored, so
  `RESULT: ALL PASS, N SKIPPED` fails CI. One adjustment: the freshness step
  runs `capabilities` with `--no-build`, because on a cold build `dotnet run`
  prints compiler warnings to stdout ahead of the JSON.
- CLAUDE.md + CONTRIBUTING: "CI must be green on the pushed SHA before review."

### Docs + I1 hardening


- Release record: `[0.2.18] — 2026-11-12 — commit 2af578a` (below).
- I1: removed `Formats.LoadFromFile` (filesystem read inside the engine
  library; no callers). `Test_Inv01` now also scans the engine library's IL
  (same walker as I19; engine types = namespace `MtgEngine`, so both build
  shapes are covered) and fails if any method references `System.IO.File`,
  `Directory` or `FileStream`, except `Describe.RunFile`, the CLI entry I1
  names as its boundary; a stale allowlist entry also fails. Ablation: with
  `LoadFromFile` present the test fails naming `Formats.LoadFromFile` in both
  shapes. Explicit SKIP if IL is unreadable.
- Deleted the zip-era browser harness page and driver (`index.html`,
  `main.pjs`); git history is the archive.
- HANDOFF: §2/§4 marked as a dated snapshot; §4's manifest diff now points at
  `contract/capabilities.json`. CONTRIBUTING: the SKIP rule.

## [0.2.18] — 2026-11-12 — commit 2af578a — table-driven contract keys

### Layouts table (manifest `layouts`, `layoutsDefinedNotImplemented`)

- `DslVocabulary.Layouts = { "normal" }` and `DefinedLayouts` (the v0.5
  schema enum: normal, split, dfc, adventure, mdfc). The loader's layout check
  reads `LayoutSet` (case-insensitive, as before) instead of a `"normal"`
  literal. Rejection text unchanged: `layout 'x' (multi-face) not implemented
  in Phase 2`, also for `faces` and for undefined layouts.
- Manifest: `layouts: ["normal"]`, `layoutsDefinedNotImplemented:
  ["adventure","dfc","mdfc","split"]` (ordinal-sorted like every other
  `*DefinedNotImplemented` key).
- Tests: `Test_Capabilities_LayoutsRoundTrip` (manifest = tables; every
  implemented layout loads Supported incl. upper-case; every defined-not-
  implemented layout, an undefined one and `faces` load unsupported with the
  exact old reason); `Test_Inv12` and the manifest-shape test cover both keys.
- Version 0.2.17 → 0.2.18 (the eight manifest-pin tests follow).

### DSL version table (manifest `dslAccepted`) — behaviour change

- `DslVersion.Accepted = { "0.1", "0.2", "0.3", "0.4", "0.5" }`: exactly the
  versions with a schema file. `IsCompatible` keeps its range check first
  (same text for `0.6`, `1.0`, malformed, missing) and then requires
  MAJOR.MINOR to be in the table. PATCH stays tolerated (`0.5.9` loads).
- **Now rejected** (used to load): `0.0` (and `0.0.x`) and negative minors
  such as `0.-1`, with the new reason `schemaVersion 'v' not accepted by
  engine DSL 0.5 (no schema for M.m; accepted: 0.1, 0.2, 0.3, 0.4, 0.5)`.
  No existing rejection text changed.
- Manifest: `dslAccepted: ["0.1","0.2","0.3","0.4","0.5"]` (`dsl` stays the
  last entry).
- Tests: `Test_DslVersion_AcceptRejectMatrix` (exact texts for every branch);
  `Test_DslVersion_EveryAcceptedVersionHasASchemaFile` (both directions:
  every accepted version has `src/schema/card-dsl.vM.m.json` with a matching
  `$id`, and every schema file's version is accepted; SKIP if no repo on
  disk); Inv12 covers the key.

### Contract pack

- `contract/capabilities.json` regenerated: vs 0.2.17 the `engine` string
  changed and six keys were added (`dslAccepted`, `layouts`,
  `layoutsDefinedNotImplemented`, `insteadPairings`, `insteadTargets`,
  `copyNewTargets`); nothing removed or otherwise changed.
- `contract/COMPILER_README.md`: engine 0.2.18; rules now point at the new
  keys instead of restating lists; new section "Manifest keys added in
  0.2.18" with one JSON example per key and the table each comes from; the
  `0.0` behaviour change stated.
- Schemas, spec docs, `cards.json`, schema-diffs and examples unchanged
  (byte-compared; schema-diffs re-run). All 30 examples pass `check-card` on
  0.2.18.

### Instead pairings, copy newTargets, instead targets (manifest `insteadPairings`, `copyNewTargets`, `insteadTargets`)

- `DslVocabulary.InsteadPairings`: 15 `(Node, Event, Modes)` rows — skip × all
  six events; moveZone × dies/zoneChange; preventDamage × damage; draw ×
  draw/damage; gainLife × lifeGain [double] / damage; createToken ×
  draw/damage. `TryReplacement`'s pairing checks read `Pairs(node, event)` and
  its mode checks read `ModeAllowed(node, event, mode)`; each node keeps its old
  rejection text and the old check order (the draw/gainLife mode branch picks
  the same message the old three checks did). skip gains a pairing check that
  is unreachable today (all six events pair).
- `DslVocabulary.CopyNewTargets = { "same", "choose" }`: the copySpell arm
  reads `CopyNewTargetSet`; text unchanged.
- Manifest: `insteadPairings` (node → event → modes, in `insteadNodes` /
  `replacesEvents` order), `insteadTargets` (the existing fixed-target table,
  now serialized), `copyNewTargets`.
- Tests: `Test_Capabilities_InsteadPairingsRoundTrip` — manifest literal;
  every pairing loads flat and with each listed mode; the table complement
  (21 node × event cases) rejects with the exact old pairing text; `double`
  where unlisted and an unknown `triple` on every pairing reject with the exact
  old mode texts; every insteadTarget loads and every chosen target keeps its
  old text; every copyNewTargets value (and absent) loads, `random` keeps its
  text. Inv12 checks all three keys against the tables. The existing 15-case
  `Test_CrossKind_LoaderRejects` is unchanged and green.

### Guardrails (commit 5768cdc, landed at the 0.2.17 version string)


- Fuzz gate: `Test_Fuzz_1000SeededRandomGames_CompleteWithoutIllegalState`
  now runs seeds **0–999** (was 1–1000), the range every logged fuzz run
  before 0.2.17 used; seed 0 is covered again.
- I1 scope: `src/MtgEngine/MtgEngine.csproj` removes `System.Net.Http` and
  `System.IO` from the implicit global usings (the engine compiles without
  both; four files keep an explicit `using System.IO;`). The single-assembly
  csproj mirrors both removals.
- I19 test: comment that the IL scan sees direct calls only (a wrapper of
  `AppendReplaced` must be added to its routing list). Its structural half
  now reports an explicit **SKIP** with a reason on a runtime that cannot read
  IL, instead of being able to pass silently. The runner gained a `SKIP`
  outcome (`SkipException`): `SKIP name: reason` lines, a `SKIPPED:` tail,
  `RESULT: ALL PASS, N SKIPPED`; with no skips the count line is unchanged.
- The zip-era browser Roslyn harness is retired as a gate (not runnable from
  the Claude Code sessions); gate wording now describes the single-assembly
  shape on its own terms (DECISIONS).
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment); CLAUDE.md and HANDOFF reworded. CLAUDE.md's slice-end line now
  says "in **both** build shapes".
- Removed `scratch/` (0.2.16 contract pack copy, logs, manifest snapshot):
  git history is the archive and `contract/` the only vendoring source.

## [0.2.17] — 2026-11-12 — commit acaa26f — I19 token-sink invariant + build shapes (no game behaviour)

- Invariant: **I19** in `docs/INVARIANTS.md` (header now 19): token creation
  is a replacement sink — `TokenCreatedEvent` never routes through
  `AppendReplaced` / `CandidatesFor` / `Apply` / `ApplyOrdered` /
  `TryApplyOne`. Pinned by `Test_Inv19_TokenCreationIsAReplacementSink`:
  behavioural half (a damage shield and a draw→token entry live; the sink makes
  a token; no `ReplacementAppliedEvent` cites any `TokenCreatedEvent`;
  `CandidatesFor` is empty for a token event) plus a structural half read from
  the engine's IL (no `TokenCreatedEvent` construction site calls
  `AppendReplaced`; `CreateTokens` commits through `Append`; no routing method
  references `TokenCreatedEvent`). Ablations: routing `CreateTokens` through
  `AppendReplaced`, or adding a token arm to `CandidatesFor`, each fail the
  test; the behavioural half alone cannot see the first (zero candidates make
  `AppendReplaced` commit exactly like `Append`).
- Version: engine 0.2.16 → 0.2.17. Manifest change is the `engine` string
  only; the eight manifest-pin tests now expect 0.2.17. DSL stays 0.5.
- Contract pack: `contract/` (replaces `scratch/zip-0.2.N/` as the compiler's
  vendoring source) regenerated for 0.2.17; `COMPILER_README.md` rewritten for
  engine 0.2.17 / DSL 0.5 (the 0.2.16 pack still described engine 0.2.9 / DSL
  0.2).
- Tests: 328 non-fuzz + the 1000-game fuzz test (runner reports 329 total).
- Nullability (no behaviour change): engine library now builds with 0
  warnings. `TryReplacement`'s out param is `[NotNullWhen(true)]`;
  `MatchesDamageTarget` reads the recipient player through a local guarded by
  `playerHit` instead of `.Value`; the 704.5j legend-rule pass is one explicit
  move (keep the lowest id, move the next) instead of a loop whose `k++` was
  unreachable. Test-file warnings (38) are left as they are.
- Build: `src/MtgEngine/MtgEngine.csproj` grants `InternalsVisibleTo` to
  `MtgEngine.Tests`. The documented two-project build had never compiled
  (`HardeningTests` reads three `internal` `DslVocabulary` sets); every prior
  pass came from the single-assembly browser harness.
- Build: `tools/single-assembly/MtgTests.csproj` (new) compiles the same 51
  files as one assembly, mirroring the harness, with repo-relative paths and no
  warning suppression. Both shapes are now required gates (CONTRIBUTING step
  2, `src/README.md`, `CLAUDE.md`).
- Docs: `src/README.md` run line no longer claims 148 tests; `CLAUDE.md` and
  `HANDOFF.md` added at the repo root; `.gitignore` for `bin/`/`obj/`;
  `docs/ARCHITECTURE.md` lists `tools/`; `docs/DECISIONS.md` records the finding.
- The two build-shape commits landed at 0.2.16 with the manifest unchanged
  (`capabilities` byte-identical to `scratch/capabilities-0.2.16.json` apart
  from the trailing newline the console writer adds).

## [3a] — Changeset 3a: guardrails (shipped 2026-11-12 on engine 0.2.14; no game behaviour)

- Docs: `docs/INVARIANTS.md` (18 invariants, each pinned by a test),
  `docs/ARCHITECTURE.md` (projects/modules, event pipeline, decision protocol,
  rule-area map), `docs/DECISIONS.md` (dated append-only log, seeded with the
  DSL-after-Phase-2, 0.2→0.3-split, DecisionLogged-audit-position, menace-M1
  and end-step-only-delayed decisions), `CONTRIBUTING.md` (session protocol).
  No invariant contradicted the code at adoption; the pool is unchanged.
- `src/MtgEngine.Tests/InvariantTests.cs`: 18 executable tests (303 total),
  one per invariant — assembly refs/determinism, 100-game replay, Seq/cause/ID
  facts + tamper pin, log-alone rebuild, single zone-change shape, hook
  coverage + live draw/lifeGain interceptions, trigger/state/decision/shuffle
  logging, data-only cards, computed characteristics, module homes, manifest
  equality, versionOk gate (0.3-split precedent pinned both ways), external
  format data, rejections, Seq-by-position across replacement/paused scenarios,
  707.10a cease, fresh-at-resume ordering.
- Version pinning: `RulesVersion.EffectiveDate` (`2025-11-07`) surfaced as
  `comprehensiveRules` in the capabilities manifest (sole manifest delta, no
  engine bump — still 0.2.14, all existing pins unchanged). Format data homed
  in `src/data/formats.json` (empty bans at adoption; audit found none in
  code) with the `Formats` loader + embedded mirror + sync test.

### Verification

- 303/303 non-fuzz (285 + 18 invariant) + 1000/1000 fuzz seeds 0–999 green.
- Fresh `capabilities.json` regenerated (diff vs the 0.2.14 proof is exactly
  the `comprehensiveRules` key). All 26 examples `check-card` pass;
  schema-diff v0.2-vs-v0.3 still minor/minor, `versionOk: true`.

## [0.2.16] — cross-kind instead pairings (draw→token, damage→draw/gainLife/token)

### The answered rule question

An emitting edge reads the ALREADY-REDUCED amount in `cur` at its turn in
the 616.1 pass (CR 616.1c sequential application): fixed substituted
count, beneficiary is the entry controller, gated on a positive remainder
— a fully-prevented remainder is a no-op (no application, no emission).
`[prevent, emit]` and `[emit, prevent]` are genuinely different outcomes,
pinned by a both-orders proof test over one 2-point combat hit (general-3
shield + damage→draw-2 emitter): prevent-first draws nothing (shield
3→1), emit-first draws two (shield untouched) — not shared-outcome
attribution like the 0.2.15 combat-only/general pair.

### Added

- Loader pairing table: draw pairs with draw/damage; gainLife pairs with
  lifeGain/damage (the damage arm rejects `mode`: cross-kind gains are
  flat-only; doubling stays lifeGain-only); createToken pairs with
  draw/damage only (needs integer `amount` >= 1 plus a nested `token`
  object validated through `TryTokenDef` — same creature-token rules as
  one-shot createToken; target/destination/mode rejected with reasons).
  dies/zoneChange/lifeGain/lifeLoss never take createToken;
  draw→gainLife, lifeGain→draw, lifeLoss→gain stay rejected naming the
  pairing. Draw doubling stays deferred (`mode` on damage rejected).
- Engine: kind-independent single entry-id exclusion set (CR 614.5)
  threaded through all four resume shapes — the `DamageResume`/`MoveResume`
  `Empty`-drop is fixed (it was only sound while no emission targeted
  damage). Every emitting edge carries the entry controller as beneficiary
  (`ReplacementEmission.TokenDefId` for the token edges).
- `ReplacementDef`/`ReplacementEntry` gain `InsteadTokenId`
  (loader-registered extra def, null otherwise); the token sink arm runs in
  `RunEmission` (`CreateTokens` under the entry controller —
  `TokenCreatedEvent` is not a routed kind and never re-enters
  `AppendReplaced`; the `MaxInsteadDepth` = 32 fail-hard guard is retained
  for the draw/damage/gain chains). Stated sink invariant: no future slice
  routes token creation without re-proving termination.
- `Describe`: "create a/two 1/1 Soldier creature token(s) instead" from the
  token `TypeLine`, and the damage trigger sentence falls back from the
  prevent-target word to the replaces scope for targetless emitters ("If
  damage would be dealt to you, draw 2 cards instead"). `CheckCard`
  field-mirror pins the token id; `FuzzTests.ValidateState` pins
  createToken amount/token-id/pairing/token-resolution plus the non-token
  null rule, the cross-kind doubles ban, and the draw/gainLife pairing
  ranges. New examples `hoarder_loot.json` (each-draw→token Hullbreacher
  shape) + `pain_scholar.json` (damage→draw).
- 12 new `CrossKindInsteadTests` (loader binds + 15-case reject matrix,
  the both-orders proof, draw→token live via opponent Divination,
  damage→gain/damage→token combat lives, damage→draw→token chain fan-out
  exact counts, kind-independent exclusion pinned directly on the damage
  path, describe goldens, check-card pass, manifest flip, the in-suite
  v0.4→v0.5 gate shape). Six older pins flip (CombatShield/Copy/Layer/
  ReplacementOrder manifests 0.2.15 → 0.2.16; Duration/Vocabulary dsl pins
  0.4 → 0.5); `DslTests` + `InvariantTests` ranges accept 0.5, reject 0.6+.

### Schema-version decision (0.5, per I13)

- `schema-diff` v0.4 vs v0.5: exactly the `createToken` instead-node enum
  addition plus the nested `token` object keys, zero breaking,
  `compatible: true`, `requiredBump: minor` / `actualBump: minor`
  (`versionOk: true`). `src/schema/card-dsl.v0.4.json` is byte-identical to
  the 0.2.15 pack copy; `card-dsl.v0.5.json` carries the key ($id/title/
  `schemaVersion` pattern all 0.5; v0.4 prose kept). Loader
  `DslVersion.SupportedMinor` 4 → 5 (range check unchanged, so 0.1–0.4
  files — including 0.4-marked cross-kind cards — keep loading; both
  shipped examples are marked 0.5). Standing proof artifact:
  `schema-diff-v04-v05-0.2.16.json` (also in the 0.2.16 compiler pack).

### Verification

- 327/327 non-fuzz (315 + 12 cross-kind) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green. Three test-side fixes, no
  engine redesign after the first green run: `Describe` scope-fallback for
  targetless damage emitters (was "to a permanent", now "to you" for
  you-scoped entries), the token-count golden ("two", amount is 2), and
  combat-window scoping (while digging for the bear, `SetupCreature` draws
  through live turns the Hullbreacher entry legitimately replaces —
  correct behavior, excluded from the fan-out counts by a post-declaration
  mark).
- Fresh `capabilities.json` regenerated (diff vs 0.2.15 is exactly the
  engine + dsl bumps + the `createToken` instead-node promotion into the
  implemented list; defined-not-implemented stays empty). All
  30 examples (28 + hoarder_loot + pain_scholar) `check-card` pass; new
  `describe` goldens pinned in-suite.

### Deferred (NOT this slice)

- Infinite ("prevent all") shields, draw doubling, auras/enchantedCreature.

## [0.2.15] — combat-only damage scope (damageScope=combat)

### Added

- Schema-additive qualifier: `replaces: {..., "damageScope": "combat"}`
  (Tangle / Moment's-Peace shape; absent means `"all"`, the old behavior).
  The key is an enum (`all|combat`), not a boolean, so the machine
  schema-diff gate observes the addition and justifies the minor bump.
  Loader: unknown values rejected naming the vocabulary; `combat` on any
  non-damage event rejected with a reason (`damageScope ... needs replaces
  damage`). Damage + skip with a combat scope loads (a coherent shield).
  `ReplacementDef` / `ReplacementEntry` gain `DamageScope` (default `"all"`;
  legacy field-less log entries fold to `"all"` by the constructor default,
  pinned by the 0.2.12-regession-style fold plus the new live-entry checks).
- Engine: `ScopeDamage` — the single predicate both commit paths share
  (`CandidatesFor` listing and the `TryApplyOne` arm used by `Apply` and
  616.1 `ApplyOrdered`) — returns false for combat-scoped entries on
  non-combat events. Listing and ordered application agree by construction.
- `Describe`: "If combat damage would be dealt to you, prevent N of that
  damage." (plus the until-end-of-turn tail for the Tangle instant).
  `CheckCard` field-mirror pins the scope; `FuzzTests.ValidateState` pins
  combat scope to damage events and the vocabulary to all/combat. New
  examples `peace_watch.json` (permanent) + `tangle_fog.json` (instant).
- `CombatShieldTests` +12 (315 total): scope binds (incl. a 0.2-marked
  combat card, the lenient-minor precedent) + bad-pairing matrix, the
  `CandidatesFor` arm both ways on live state, combat prevented /
  non-combat full for each shield kind, both 616.1 orders over the same
  2-point combat event (combat-only + general shields: proposed
  timestamp-then-id, chosen order honored, per-entry consumption attributed,
  DecisionLogged after the applied facts, Seq lockstep, replay equality),
  exhaustion handoff to the general shield (second hit is a fast path, no
  new request), the Tangle spell shell (controller snapshot, same-turn
  coverage, cleanup expiry, full hit after), describe goldens, check-card
  pass on both example shapes, manifest flip, the in-suite v0.3→v0.4 gate
  shape. One manifest pin flips in each of the six older flip tests
  (0.2.14 → 0.2.15); `DurationTests` + `VocabularyTests` dsl pins 0.3 →
  0.4; `DslTests` + `InvariantTests` version ranges accept 0.4, reject 0.5+.
  No other test changed meaning.

### The flagged 616.1 interaction, and how it is tested

- One 2-point combat damage event to player 0, covered by a general shield
  (prevent 3, older) and a combat-only shield (prevent 2, newer). Two
  identical-seed games submit the two legal orders. Order [general,
  combat]: general prevents 2 (1 left), combat sees 0 and logs nothing.
  Order [combat, general]: combat exhausts preventing 2 (and retires),
  general sees 0 and logs nothing. Same final life either way; the
  per-shield remaining, the applied-entries log, and the logged response
  order differ — the engine honors the affected player's choice and
  attributes consumption to the entry that actually applied. A third test
  pins the negative side: on non-combat damage the same board lists only
  the general shield (no 616.1 request stages), proved both by
  `CandidatesFor` on live state and by the absent `DecisionLogged`
  request in the log.

### Schema-version decision (0.4, per I13)

- `schema-diff` v0.3 vs v0.4: exactly the `damageScope` enum addition
  (`+all`, `+combat`), zero breaking, `compatible: true`,
  `requiredBump: minor` / `actualBump: minor` (`versionOk: true`).
  `src/schema/card-dsl.v0.3.json` is byte-identical to the 0.2.14 pack
  copy again; `card-dsl.v0.4.json` carries the key ($id/title/
  `schemaVersion` pattern all 0.4; v0.3 prose kept). Loader
  `DslVersion.SupportedMinor` 3 → 4 (range check unchanged, so 0.1/0.2/0.3
  files — including 0.2-marked combat cards — keep loading; both shipped
  examples are marked 0.4). Standing proof artifact:
  `schema-diff-v03-v04-0.2.15.json` (also in the 0.2.15 compiler pack).

### Verification

- 315/315 non-fuzz (303 + 12 combat-shield) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green — first full run clean except
  three test-side shaping fixes (deck depth + bolt mana ramp; no engine
  change): two deck enlargements and an `EnsureMana` in the bolt helper,
  then a deeper opposing deck for the triple-combat test.
- Fresh `capabilities.json` regenerated (diff vs 0.2.14 is exactly the
  engine + dsl bumps + the additive `damageScopes` key). All 28 examples
  (26 + peace_watch + tangle_fog) `check-card` pass; both new `describe`
  goldens pinned in-suite.

### Deferred (NOT this slice)

- Infinite ("prevent all") shields, cross-kind instead pairings, draw
  doubling, auras/enchantedCreature.

## [note] — schema v0.2 migration (implemented: compat retirement in 0.2.8, pump→modifyPT in 0.2.9)

- `src/schema/card-dsl.v0.2.json`, `card-dsl-v0.2-draft.md`, `card-dsl-v0.2-diff.md`
  were the contract for the rest of v0.2 (migration/retirement). That rest
  shipped as 0.2.8 (compat retirement) and 0.2.9 (pump→modifyPT); the
  vocabulary + durations/expiry + layers + replacement-hook + copy-effects
  slices below were implemented earlier.

## [0.2.14] — instead gain doubling (mode=double)

### Added

- Schema-additive op-mode: `instead: {node: gainLife, mode: "double"}`
  (Rhox Faithmender: double the replaced gain; no `amount` alongside —
  absent mode keeps the flat shape). `ReplacementDef` / `ReplacementEntry`
  gain `InsteadDoubles` (default false); entry creation threads it on both
  permanent and spell paths. Loader: `mode` rejected on every other node
  (draw doubling deferred, skip/moveZone/preventDamage take no mode),
  unknown modes rejected, `amount` + `mode` rejected as mutually exclusive.
- Engine: `CandidatesFor` + the gainLife arm accept doubling entries
  (stored `InsteadAmount` 0); the emission substitutes twice the replaced
  gain (`MatchesLife` already pins genuine gains, so the doubled count is
  >= 2 — never a zero emission). Chain exclusion, 616.1 ordering, tails,
  and the fail-hard depth cap are untouched: a doubled gain is an ordinary
  `gainLife` emission other entries re-enter once each (two doublers compound
  3 → 6 → 12; doubler-vs-flat order decides 5 vs 10).
- `Describe`: "gain twice that much life instead". `CheckCard` field-mirror
  pins the flag; `FuzzTests.ValidateState` pins doubling to gainLife/amount-zero.
  New example `faithmender_double.json`.
- `InsteadDrawGainTests` +6 (285 total): bind matrix, single (3 → 6),
  two doublers (3 → 12, one application each), doubler↔flat both timestamp
  orders (5 / 10), describe golden, doubling check-card pass. One manifest
  pin flips 0.2.13 → 0.2.14 (this file's own; `insteadNodes` table unchanged).

### Schema-version decision (reworked per review: bump to 0.3)

- `schema-diff` v0.2 vs v0.3: exactly one addition (`instead/mode` enum
  `+double`), zero breaking, `compatible: true`, `requiredBump: minor` /
  `actualBump: minor` (`versionOk: true`). The mode addition ships in the
  new 0.3 name instead of the existing 0.2 file (the earlier no-rename call
  was wrong — `versionOk: false` was the tool working as designed, not a
  quirk). `src/schema/card-dsl.v0.2.json` is byte-identical to the 0.2.13
  pack copy again; `card-dsl.v0.3.json` carries the mode key ($id/title/
  `schemaVersion` pattern all 0.3; historical v0.2 prose kept). Loader
  `DslVersion.SupportedMinor` 2 → 3 (range check unchanged, so 0.1/0.2
  files — including 0.2-marked mode cards, the established lenient
  precedent — keep loading; the shipped doubling example is marked 0.3).
  The v0.1→v0.2 proof is unaffected. Standing proof artifact:
  `schema-diff-v02-v03-0.2.14.json` (also in the 0.2.14 compiler pack),
  replacing the `versionOk: false` interim file (deleted).

### Verification

- 285/285 non-fuzz (279 + 6 doubling) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green — first full run, no fixes.
- Fresh `capabilities.json` regenerated (diff vs 0.2.13 is exactly the
  engine + dsl bumps — no table changes). All 26 examples (25 + faithmender_double)
  `check-card` pass; doubling sentence pinned by the in-suite golden (flat
  branch byte-identical for all old cards).

### Deferred (NOT this slice)

- Draw doubling, cross-kind instead pairings, combat qualifier,
  auras/enchantedCreature.

## [0.2.13] — copy choose + copy tokens (CR 707.10b, token copies)

### Added

- Loader: `copySpell` `newTargets: choose` binds (spell `targets: targetSpell`
  + effect on `targetSpell`); non-creature-spell `copyPermanent` (copy tokens)
  binds (spell `targets: targetCreature` + effect `copyPermanent` on
  `targetCreature`, with the Clone optional `except` keywords/types +
  `plusCounters` p1p1). The copy deferred set is now empty.
- Resolution-time choice (707.10b): a NEW decision pair
  `ChooseCopyTargetsRequest` / `ChooseCopyTargetsResponse` (carries
  `SourceStackId` + `CopiedDefinitionId`; options and validation come from the
  COPIED def via `LegalTargetOptions` / `ValidateTarget` — cast-time
  `TargetSelectionRequest` reuse was rejected: wrong lifecycle, wrong dispatch,
  wrong def). The copy's controller chooses at resolution, before
  `SpellCopiedEvent` commits (propose/commit: nothing committed pre-answer;
  staging is the inputs-only `PendingCopyChoice`; `LeavePlayer` discards it;
  `AutoAdvance` early-returns on the new request kind; `ValidateState` pins
  the staging invariant). Fast paths: copied spell targetless → no request;
  zero legal options → keep same targets (the copy is still created; the
  normal fizzle path applies later). Middle-case rule (user question): ANY
  non-empty option pool pauses — even a single option, even short of a future
  N>1 — mirroring `BeginCast` (which fails only on empty); N==0 targetless
  copies never pause. Twincast's `ResolveSpellTail(Copy)` + cease move into
  the resume continuation (exactly-once tail ownership).
- Copy tokens: `CopySnapshot` (ultimate def + unioned exceptions — the
  existing chain-resolution logic, no new chain machinery) → a fresh
  `GameObject` controlled by the effect target player → `CopiedEvent` BEFORE
  static/replacement entry creation + `DetectTokenEntryTriggers`
  (FinishMoveZone ordering) → `plusCounters` after the spell tail resolves;
  new `SpellOutcome.CopyToken`. Retirement / `PlayerGone` key on the object
  id unchanged. The token-entry replacement gap is pre-existing for all
  tokens and is explicitly NOT smuggled in; `AppendReplaced` is untouched by
  both shapes (commits go through direct `Append`, never the zone-move
  replacement set).
- `Describe`: choose sentence ("Copy target spell. You may choose new targets
  for the copy. The copy isn't cast.") + token sentence ("Create a token
  that's a copy of target creature" + except/counters tails). `CheckCard`:
  copy-token smoke arm; new `twincast_choose` + `token_copy` examples both
  pass check + describe.
- `CopyTests` +9 (279 total): choose/targetless/no-legal-options
  (`ChooseNewTargetsRetargets`, `ChooseNewTargetsRejectsIllegal`,
  `ChooseTargetlessCopiesWithoutPause`, `ChooseNoLegalOptionsKeepsSame` —
  hexproof floor: the opponent's shroud elf is murdered by its own
  controller, the twin keeps same targets, the copy fizzles on the hexproof
  illegality) + tokens (`TokenCreatesCopyOfTarget`,
  `TokenRetiresOnDeath` — except-flying token of sky drake; the post-death
  lookup sees printed flying again, `TokenCopiesACopy`,
  `TokenFizzlesWhenTargetGone`) + `ChooseAndTokenBind`. Six pinned manifest
  tests flip 0.2.12 → 0.2.13 (Copy, InsteadDrawGain, Layer, ReplacementOrder,
  Replacement, SpellShield).

### Verification

- 279/279 non-fuzz (270 + 9 choose/token) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders).
- Fresh `capabilities.json` regenerated (diff vs 0.2.12 is exactly the engine
  bump — no table changes). All 25 staging examples (23 + twincast_choose +
  token_copy) `check-card` pass with matching behavior.
- Fixes during verification (test-authoring only, no engine redesign):
  temp-probe diagnosis of shared-prologue mana emptying (removed after),
  hexproof-floor redesign of the no-legal-options test, deck-composition
  fixes.

### Deferred (NOT this slice)

- Cross-kind instead pairings, doubling op-mode for gain, combat qualifier,
  auras/enchantedCreature.

## [0.2.12] — spell-position shields (controller-anchored)

### Added

- Replacement abilities on Instant/Sorcery cards instantiate on resolution
  (`CreateSpellShields`, before the spell's own effect and tail move — after
  the fizzle checks, so fizzled/countered spells create nothing). Plain
  facts (never pause, never emit): the new shields are live for the spell's
  own stack→graveyard/cease move (608.2m last-step ordering), and with ≥2
  covering it they stage the 616.1 choice carrying the same
  `ResolveSpellTail` — no new tail shape, and `tailConsumed` stays false
  (zone moves never emit), exactly as the walkthrough predicted.
- Controller-anchored entries: `ReplacementEntry.ControllerIndex` (default
  -1 = derive from battlefield source, the unchanged permanent path). Spell
  entries snapshot the caster; `ControllerOf` — the single choke point every
  scope check already takes its controller from — prefers the snapshot, so
  it feeds MatchesZone/ScopePlayer/damage/life scopes and asLongAs gates
  uniformly. The snapshot is what survives the Twincast-cease case (the
  copy's object is deleted at pop, so derivation would dangle). Spell
  entries skip source-exit retirement and are matched by snapshot in
  `ApplyPlayerGone`; `ValidateState` exempts them from the
  battlefield-source invariant (and pins the source def is a spell).
- Loader: `whileSourceRemains` rejected at spell position (`needs a
  battlefield source ... use 'untilEndOfTurn'`); permanent-anchored keeps it.
  Other durations unchanged (`untilEndOfTurn` is the Fog shape). Pure shield
  spells (no spell block, `Effect.None`) render only their ability sentences.
- `SpellShieldTests` (11): loader rejection + bindings, permanent-anchored
  regression (constructor default, legacy field-less JSON fold, live Fog
  golden), live Fog-shape with same-turn hit + cleanup expiry, own-move
  self-application, reversed-pick ordering with creation < move < applied <
  SpellResolved < DecisionLogged Seq assertions, fizzle-creates-nothing
  (double-cast), counter-creates-nothing, Twincast-cease survival,
  skip-keeps-shield (no exhaustion, expiry resumes draws), manifest flip.
  `CheckCard` gains a pure-shield-spell smoke arm (cast → entry exists →
  resolved); the new spell-fog shape passes headless check + describe.
- One-sentence uniformity answer (user question): the snapshot lives inside
  `ControllerOf`, so it feeds every scope check by construction — plus the
  permanent regression pin proving the derive path is byte-identical.

### Verification

- 270/270 non-fuzz (259 + 11 shields) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders).
- Fresh `capabilities.json` regenerated (diff vs 0.2.11 is exactly the
  engine bump — no table changes). All eight examples (clone, twincast,
  fog, rest, hush, reflection, faithmender, spell-fog) `check-card` pass
  with matching behavior.
- Three test-authoring fixes during verification (no engine changes):
  sorcery-speed cast-while-stacking (resolve between the two casts), thin
  mine decks decking out past two Divinations (bumped), same-turn mana pool
  sizing for back-to-back casts (ramp before the single tap-all).

## [0.2.11] — instead draw/gainLife substitution (same-kind)

### Added

- `instead` nodes `draw` / `gainLife` implemented in replacement position
  (same-kind pairings only: `draw→draw` with `amount` = substituted cards,
  `lifeGain→gainLife` with `amount` = substituted life; cross pairings and
  targets/destinations stay deferred with reason). No schema change — the
  `instead` object already allowed `amount`; the count rides `InsteadAmount`.
  Manifest `insteadNodes` is all five; `insteadNodesDefinedNotImplemented`
  is empty.
- Uniform skip-then-emit model: the arm nulls the original (Seq still
  consumed, cites hold) and records a `ReplacementEmission`; the engine runs
  it post-pass through the normal pausable paths (`DrawN` /
  `GainLifeNPausable`) with the 614.5 chain exclusion (entries already
  applied up-chain get no second opportunity on the substituted events).
  Substituted draws are real `CardDrawnEvent`s (replacement re-check +
  `DetectDrawTriggers` per card, empty-library handling inherited);
  substituted gains are `LifeChangedEvent`s (no gain trigger exists in the
  8-kind vocabulary, so nothing to queue; SBA reads the total live).
  Flat substitution (schema shape — doubling stays a deferred op-mode).
- 616.1 composition: the emission runs only after the pass fully unwinds
  (fast path: inline after facts; resume: `InsteadEmissionRemainder`
  wrapping the staged tail/remainder), so nested pauses stage normally and
  never clobber outer staging. `DecisionLogged` lands after the emitted
  events; `tailConsumed` (explicit `out` on `AppendReplaced`) keeps the
  "primitives own their tail" convention — exactly one tail run on every
  path.
- Fail-hard depth cap (`MaxInsteadDepth = 32`): 614.5 exclusion terminates
  every legal chain within entries+1, so the cap only fires on an engine
  bug — and then it throws `InvalidOperationException` instead of
  truncating, because a truncated chain would commit a quietly-wrong state.
- `InsteadDrawGainTests` (9): compounding two-Reflections→four (FIRST —
  proves per-chain exclusion scoping across independent sub-chains; a
  shared used-set would yield 3), self-chain termination, spell-draw fanout
  (tail still resolves the spell), Faithmender flat single + double
  re-entry, Reflection-vs-Hush in both 616.1 orders (applied-count
  structure), draw-triggers-per-card with no gain triggers, loader pairings,
  manifest flip. `CheckCard` gains a live draw-substitution probe
  (turn-draw window asserts fanout + one `draw`-kind application) plus the
  `reflection_draw` / `faithmender_gain` examples.

### Verification

- 259/259 non-fuzz (250 + 9 instead) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders).
- Fresh `capabilities.json` regenerated (diff vs 0.2.10 is exactly the
  engine bump + the two instead nodes live + the deferred list emptied).
  All seven examples (clone, twincast, fog, rest, hush, reflection,
  faithmender) `check-card` pass with matching behavior.
- One verification-loop bug, same resume-path family as last slice:
  the substituted gain's emission consumed the spell tail and the outer
  pausable re-ran it (missing spell-graveyard move); the `tailConsumed`
  signal pins exactly-once tail ownership on every path.

## [0.2.10] — 616.1 interactive replacement ordering

### Added

- `ReplacementOrderRequest` / `ReplacementOrderResponse` decision pair
  (`Decisions.cs`, modeled on the trigger-APNAP plumbing): the affected player
  (draw→drawer, life→player, damage→recipient player else recipient-object
  controller, zone-move→moved-object controller) orders the replacements that
  apply to an event — the main event's Seq is reserved fresh at resume
  (propose consumes no Seq; the request carries `TargetEventSeq = 0`), the
  single pass runs in the chosen order against live state, the main event
  commits first, and every follow-up (trigger detection, zone/retire/entry
  creation, loop continuations) reads the committed event + live post-commit
  state. Emitted only when ≥2 candidates apply (0/1 keep the synchronous fast
  path); the response must order exactly the candidate set (wrong
  player / stale / duplicate / missing / extra → `Rejection`, no state
  change), and each answer is audit-logged (`DecisionLoggedEvent` after the
  applied/retired facts, noting the chosen order).
- Propose/commit split (`ReplacementOrder.cs` new: `ReplacementResume`
  inputs-only staging — base-event intent + candidate ids + caller tail /
  loop remainder — plus `MoveIntent`/`CopyIntent`, `DrawPhaseTail`,
  `ResolveSpellTail`, mass-destroy/damage-set/life-set/combat remainders).
  Combat damage emission continues AFTER the paused emission (attacker/blocker
  coordinates advance past the committed event); draw loops keep drawing on a
  fast-path skip (the draw-step tail still resets priority at the end).
- `ReplacementOrderTests` (5): manifest flip (`replacementOrdering =
  interactive-616.1`), validation rejections, reversed-pick two-shield
  mirror, skip-first + exile-first on one dies — all with `ValidateState`
  (new staging↔pending invariant) + replay-from-log equality. `TestHelpers`
  auto-answers with the proposed order (pre-616.1 behavior); `FuzzTests`
  answers randomly and replays every 100th game.
- Capabilities manifest gains `replacementOrdering = interactive-616.1`
  (engine 0.2.10, DSL still 0.2, EventSchema still v2 — protocol + engine
  rule, not card DSL).

### Verification

- 250/250 non-fuzz (245 + 5 ordering) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders).
- Fresh `capabilities.json` regenerated (diff vs 0.2.9 is exactly the engine
  bump + the new key). Clone Beast / Twincast Spell / Fog / Rest / Hush
  `check-card` pass with matching behavior.
- Two verification-loop fixes, both with regression pins in the new tests:
  combat re-emitted the paused attacker's damage after every resume
  (coordinates retried instead of continuing past the committed event —
  caught by the ordering mirrors asserting single damage events), and a
  fast-path draw skip returned out of the draw loop without resetting
  priority (draw-step `AutoAdvance` loop — caught by the Hush draw tests).

## [0.2.9] — pump→modifyPT loader migration (rename-with-compat)

### Changed

- Loader: the v0.1 `static: pump` spelling is validated under legacy rules
  (defaults +1/+1, symmetric only — asymmetric stays `modifyPT`) and now emits
  `Node="modifyPT"` (`Dsl.TryStatic` legacy alias ahead of the vocabulary
  lookup; `Statics` strings carry the dispatch name — the `"anthem"` display
  string is gone). `cards.json` stays v0.1 (`anthem_bearer` keeps the pump
  spelling) as the compat proof — no card rewrite.
- Manifest: `DslVocabulary.StaticEffects` and `DefinedStaticEffects` drop
  `"pump"` (9 live nodes). `capabilities.json` `staticEffects` shows
  `modifyPT` only — no `pump` alongside it, and no `pump` sitting in
  `staticEffectsDefinedNotImplemented` either (verified: neither `"pump"` nor
  `"anthem"` appears anywhere in the manifest). Accepting the old spelling is
  a loader parsing concern, not a capability — the manifest reports what the
  engine dispatches.
- Read-path log compat (deliberate, NOT dropped with the manifest entry):
  `EffectHooks.LayerOf`/`LayeredPT` still fold pre-0.2.9 `Node="pump"` log
  entries (older engines logged the file spelling verbatim; the applier stores
  entries verbatim, so dropping the arm would silently un-apply old logs) —
  proven by the new `Test_Replay_Pre029PumpEntriesFold`.
- `EngineVersion.Current` 0.2.8 → 0.2.9 (DSL stays 0.2, schema files and all
  card behaviors unchanged); the three pinned manifest tests flip.

### Added

- `MigrationTests` (3): pump normalizes to modifyPT (explicit + defaulted
  deltas, no pump/anthem string survives), asymmetric pump still rejected
  naming symmetry, 40/40 `cards.json` reload-identical golden (Supported +
  normalized-def snapshot for `anthem_bearer`, no legacy string in any def).
- `ReplayTests.Test_Replay_Pre029PumpEntriesFold`: a live anthem log with its
  entries rewritten to the old spelling folds to identical behavior and —
  modulo the spelling — identical state.
- Machine schema-diff v0.1→v0.2 proof bundled (re-run on current files):
  requiredBump `minor`, actualBump `minor`, 57 additions, 0 breaking,
  compatible, versionOk (artifact `schema-diff-v01-v02.json`, also shipped in
  the 0.2.9 compiler pack).

### Verification

- 245/245 non-fuzz (241 + 3 migration + 1 replay) + 1000/1000 fuzz seeds 0–999.
- Fresh `capabilities.json` regenerated (engine 0.2.9 / DSL 0.2, modifyPT-only
  statics verified above). Clone Beast / Twincast Spell / Fog / Rest / Hush
  `check-card` pass with matching behavior.

## [0.2.8] — compat retirement (quiescent P/T fields + dead readers out)

### Removed

- `GameObject.ExtraPower`/`ExtraToughness` (quiescent 0 since the layers
  slice — no writer ever remained; `MoveZone` no longer carries them, token
  and spell-copy constructions drop the two zero args). All P/T reads go
  through `LayeredPT`/`FullPower`/`FullToughness` (7a/7b/7c + 7d counters).
- Dead readers with no callers: `EffectHooks.EffectivePower`,
  `EffectHooks.EffectiveToughness` (printed + counters + Extra), and the
  `EffectHooks.StaticPump` compat path (superseded by 7c entry summation in
  `LayeredPT`). `CheckCard.ValidateStaticPumpPlaceHolder` (unused stub).
- Log-schema compatible both ways (EventSchema stays v2): old logs carry the
  retired properties as unknown JSON (ignored on fold — proven by the new
  legacy-compat replay test); new logs omit them (old appliers default them).

### Added

- `ReplayTests.Test_Replay_LegacyCompatFields_Ignored`: a live log with
  nonzero `extraPower`/`extraToughness` injected into every object payload
  folds identically — old 0.2.7 logs replay under the 0.2.8 applier.
- `EngineVersion.Current` 0.2.7 → 0.2.8 (DSL stays 0.2, schema files and
  capabilities tables unchanged); the three pinned manifest tests flip.

### Verification

- 241/241 non-fuzz + 1000/1000 fuzz seeds 0–999.
- Fresh `capabilities.json` regenerated (engine 0.2.8 / DSL 0.2, tables
  unchanged). Clone Beast / Twincast Spell `check-card` pass with matching
  `describe` goldens.

## [0.2.7] — v0.2 copy-effects slice (Clone enter-as-copy + Twincast stack copies, CR 707)

### Added

- Loader: spell-position `copyPermanent` (Clone shape only: creature card +
  `targets: targetCreature` + effect `copyPermanent` on `targetCreature`;
  optional `except` keywords/types + `plusCounters` p1p1) and `copySpell`
  (`targets: targetSpell`, effect on `targetSpell`, `newTargets: same` only)
  bind to `CardEffect.CopyPermanent/CopySpell`. Deferred shapes load
  unsupported-with-reason: `copySpell` newTargets choose/bogus, non-creature
  `copyPermanent` (copy tokens), bad except/plusCounters params, unknown
  pairing targets. A spell body on a creature card is allowed only for the
  Clone shape (other spell bodies on creatures stay rejected).
- Engine: battlefield copies live in `GameState.CopyEffects` as a fold of
  `CopiedEvent` facts (+ `CopyRetiredEvent` on battlefield exit, player-gone
  filter). `EffectHooks.TryEffectiveDef` overlay rewires every printed read
  (types/subtypes/colors, keyword seed, triggers/produces/ward, L7 base P/T,
  legend name) through the copy chain (chains resolve to the ultimate printed
  def with unioned exceptions); ETB detection reads the entering object so
  copied ETBs fire under the copied name. `MoveZone` takes a copy param
  (`CopiedEvent` before detection); Clone resolves enter-as-copy
  (`SpellOutcome.EnterBattlefield`), Twincast as a stack copy
  (`SpellCopiedEvent`, `SpellOutcome.Copy`, same targets; fizzle when the
  target leaves, 608.2b).
- `Describe` templates ("You may have this creature enter as a copy of ..."
  / "Copy target spell with the same targets. The copy isn't cast.");
  `CheckCard` clone driver (opp-grizzly model + copy assertions) + twincast
  driver (untap-refresh before the live-stack tap, plus a 707.10a
  no-non-battlefield-zone-move assertion on the copy object); 20 new
  `CopyTests` (incl. the 707.10a cease trio: resolving/countered/fizzled
  spell copies never move to a zone) + 1 shield-exhaustion `StateAt`
  regression; log-order `Seq` invariant in `ValidateState`.

### Fixed (post-report, same 0.2.7 line — no manifest change)

- CR 707.10a: spell copies are flagged `IsCopy` on their stack object
  (`SpellCopiedEvent`); every off-stack path — normal resolution, fizzle
  (608.2b), counter (of or by a copy) — now skips the zone move via
  `MoveSpellToGraveyardOrCease`, and `ApplyResolved` deletes the still-present
  flagged object when its stack item pops. Previously a resolving copy ran the
  ordinary graveyard path and left a phantom duplicate object in its owner's
  graveyard. Copies of permanent spells still enter the battlefield; Clone
  permanents are unaffected (real objects, never flagged). Old 0.2.7 logs
  replay identically under the fixed applier.

### Deferred (NOT this slice)

- `copySpell` newTargets choose, copy tokens, 616.1 interactive choice,
  instead draw/gainLife, spell-granted shields, migration/retirement.

### Verification

- 240/240 non-fuzz + 1000/1000 fuzz seeds 0–999.
- Fresh `capabilities.json` regenerated (engine 0.2.7 / DSL 0.2):
  `effectNodes` gains copyPermanent/copySpell, deferred exactly
  preventDamage/skip. Clone Beast / Twincast Spell examples both `check-card`
  pass with matching `describe` goldens.

## [0.2.6] — v0.2 replacement hook slice (permanent replacements, skip/moveZone/preventDamage)

### Added

- Loader: `kind: replacement` binds (`replaces` event/scope/zones, `instead` skip/moveZone/preventDamage, duration + `while`) -> `ReplacementDef`. New manifest tables `insteadNodes`/`insteadNodesDefinedNotImplemented`; `instead` draw/gainLife load unsupported-with-reason (deferred); spell/trigger-position preventDamage/skip stay "not implemented" (instead-only nodes).
- Engine: active replacement list as fold of created/expired/retired/applied facts + `ReplacementAppliedEvent` (+ shield remaining); `AppendReplaced` routes zone moves, draws, damage, life gain/loss; skip drops, moveZone rewrites dest, preventDamage reduces + consumes shield (exhaust -> retire); single pass in timestamp-then-id order (616.1 interactive choice deferred, deterministic + logged); once-per-event inherent.
- Durations: whileSourceRemains retire on source exit, untilEndOfTurn cleanup expiry, asLongAs read gate (reuse WhileHolds). Creation on ETB with Timestamp = enter Seq (like statics).
- `Describe` templates; `CheckCard` replacement driver (creation counts + live per-kind checks + duration behavior); 16 new `ReplacementTests`; Wrath simultaneous-destroy orders non-sources before sources so a Rest-style source covers the whole batch (still sequential per-move, sources last).
- Hardening in slice: ApplyPlayerGone filters replacement effects of gone objects; PlayLand skip when land-play move replaced/skipped; SubmitMana fail when hand->stack rewritten off stack; Fuzz ValidateState replacement watermarks/shield/source invariants.

### Deferred (NOT this slice)

- 616.1 ReplacementOrderRequest interactive choice, instead draw/gainLife, spell-granted shields (spell-position preventDamage), combat-only qualifier, copy effects, migration.

### Verification

- 219/219 non-fuzz + 1000/1000 fuzz seeds 0–999.
- Fresh `capabilities.json` regenerated (engine 0.2.6 / DSL 0.2): `insteadNodes` exactly skip/moveZone/preventDamage, deferred exactly draw/gainLife, all six replaces events route; one-shot set unchanged (copyPermanent/copySpell/preventDamage/skip). Fog / Rest / Hush all `check-card` pass with matching `describe` goldens.

## [0.2.5] — v0.2 layers/derived reads slice (static layer engine, effective ability view)
### Added

- Loader: all 10 static nodes bind (`pump` + the 9 layer-mapped: `setController`
  L2, `changeTypes` L4, `changeColors` L5, `grantKeyword`/`removeKeyword`/
  `removeAllAbilities` L6, `definePT` 7a, `setPT` 7b, `modifyPT` 7c), with strict
  per-node param pairing (each node takes exactly its own params; asymmetric
  `modifyPT` is the point — Rancor +2/+0 binds). Team targets
  `otherCreaturesYouControl`/`creaturesYouControl`/`eachCreature` all bind
  (`asLongAs` still requires `while`, other durations still take none).
  `you`/`enchantedCreature` stay unsupported-with-reason (player-statics need no
  layers; auras need attachment). `DslVersion` 0.2 / `EngineVersion` 0.2.5;
  manifest flip (no shape change): `staticEffects` = all 10, `staticTargets` =
  the 3 teams (defined-not-implemented empty). Schema files UNCHANGED.
  `DurationTests.Test_Duration_NonPump` flipped to `LayerNodesBindNow`.
- Engine: layer engine (`Effects.cs`, CR 613) — `LayerOf`, generic topological
  `DependencyOrder` (applicability edges first, timestamp breaks ties; mutual
  dependency falls back to pure timestamp, 613.8b), sequential per-object
  derivation: L2 controller → L4 types → L5 colors → L6 abilities → L7a/7b/7c
  P/T + 7d counters. L4 applicability uses printed creature-ness + derived
  controller; L6/L7 use fully derived types/controller. Intra-application
  tiebreak (L6): same (source, timestamp) grants materialize before, and are
  spared by, that group's own removals; later groups clear earlier grants.
  Effective views: keywords, trigger list (printed unless wiped — no
  trigger-granting node in v0.2), mana ability, ward cost, `LayeredPT`.
  `EntryAppliesTo` overloads (layer-appropriate printed/derived reads +
  611.2a source-on-battlefield backstop + `asLongAs` read gate).
  `HasKeyword` takes state (layer-6 read). All engine reads rewired from
  printed to derived: `IsCreature` gates, keyword checks, trigger detection
  (incl. the dies-trigger LKI probe), mana-ability offers, ward costs,
  hexproof; flash stays printed (hand/stack context, layers never apply).
  `StaticPump` now sums applicable 7c deltas (compat path; `ExtraPower`/
  `ExtraToughness` stay quiescent at 0 and retire at migration).
- `Describe`: one template per static node + team phrases. `CheckCard`:
  static driver generalized per node kind (creation counts + live application
  checks instead of pump-only); the `removeAllAbilities` spot check is
  tiebreak-aware (same-application grants are the expected survivors — a pure
  stripper still expects the empty set).
- 23 new `LayerTests` (loader bindings incl. strict pairing + targets +
  asLongAs pairing, dependency unit, manifest flip; engine walkthroughs:
  Humility×Rancor both timestamp orders, Imp/Rune-Mare/dork/ward silencing,
  dependency-beats-timestamp, same-group tiebreak, Moonbound-Seraph worked
  tiebreak example (strip listed first, grant survives at the same Seq, later
  Humility clears it), set+modify, define+counters, setController,
  changeTypes/Colors, asLongAs gate, EOT expiry through layers; describe
  goldens, check-card pass, replay equality throughout).

- Manifest cleanup (layers close-out): the nine static-only layer nodes
  (`setController`/`changeTypes`/`changeColors`/`grantKeyword`/`removeKeyword`/
  `removeAllAbilities`/`definePT`/`setPT`/`modifyPT`) were never one-shot
  effect nodes — removed from `DefinedEffectNodes`, so
  `effectNodesDefinedNotImplemented` is exactly
  `copyPermanent,copySpell,preventDamage,skip` (acceptance set re-locked;
  one-shot positions now report those names as unknown).

### Corrected

- CR 613.2 (layer order beats timestamp): a 7c modify always applies after a
  7b set, so Humility-then-Rancor AND Rancor-then-Humility are both 3/1 — only
  the layer-6 trample grant differs by timestamp. The v0.2 diff draft said 1/1
  for Humility-after-Rancor; that contradicts 613.2 (Giant Growth on a
  Humility'd creature is likewise 4/4, not 1/1).

### Verification

- 203/203 non-fuzz + 1000/1000 fuzz seeds 0–999.
- Fresh `capabilities.json` regenerated (engine 0.2.5 / DSL 0.2): all 10
  statics implemented, defined-not-implemented empty; `effectNodesDefinedNotImplemented`
  is exactly `copyPermanent,copySpell,preventDamage,skip`. Humility-Hound +
  Rancor-Pup + Moonbound-Seraph all `check-card` pass with matching `describe`
  goldens.

## [0.2.4] — v0.2 durations/expiry slice (static durations, upkeep delay, expiry/retirement events)

### Added

- Loader: static `duration` indefinite/untilEndOfTurn/whileSourceRemains/asLongAs
  (+ `while` clause: `controls`+permanent / `controlsCommander`, same shapes as
  intervening-if). `asLongAs` requires `while`; `while` on other durations,
  asymmetric pump deltas, and non-pump static nodes load unsupported-with-reason.
  `delayUntil: upkeep` binds (`TurnStep.Upkeep`); endStep keeps working.
  Manifest flip (no shape change): `durations` = all four, `steps` = endStep +
  upkeep (both defined-not-implemented lists empty).
- Engine: `ContinuousEffects` state list (pure fold of logged facts, never
  independently mutated) + `NextContinuousId` watermark. Additive events
  (`EventSchema` stays v2): `ContinuousCreated` (entry + timestamp = entering
  event's Seq), `ContinuousExpired` (cleanup 514.2), `ContinuousRetired`
  (source left the battlefield — all durations, 611.2a). Creation fires when a
  permanent with statics enters (MoveZone + token paths); retirement fires on
  battlefield exit; `asLongAs` is a read-time gate in `StaticPump` (re-checked
  at application, resumes when the clause holds). `StaticPump` reads the list
  (source on battlefield, same controller, not self); player-leave filters
  effects whose source object is gone.
- `Describe`: "until end of turn" / "for as long as {Name} remains on the
  battlefield" / "as long as you control ..." suffixes. `CheckCard`: static-pump
  driver (creation count, live bonus on a second copy; expiry / retirement /
  gate-close per duration; commander designation extended to
  `WhileRequiresCommander` statics).
- 17 new `DurationTests` (loader bindings incl. while pairing + asymmetric +
  non-pump + upkeep delay, engine expiry/retirement/gates incl. timestamp +
  replay equality, upkeep-delay firing at upkeep, describe goldens, duration
  trio check-card pass, manifest flip).

### Verification

- 180/180 non-fuzz + 1000/1000 fuzz seeds 0-999.
- Fresh `capabilities.json` regenerated (engine 0.2.4 / DSL 0.2): durations all
  four + steps endStep/upkeep implemented, nothing defined-not-implemented.
  Duration trio (untilEndOfTurn / whileSourceRemains / asLongAs-controls) all
  `check-card` pass.

## [0.2.3] — v0.2 vocabulary slice (DSL 0.2: destroyAll, controlsCommander, targetAny/targetPlayer/targetOpponent)

## [0.2.3] — v0.2 vocabulary slice (DSL 0.2: destroyAll, controlsCommander, targetAny/targetPlayer/targetOpponent)

### Added

- `src/schema/card-dsl.v0.2.json`: MINOR-only schema revision (machine-verified:
  required minor / actual minor / versionOk / compatible, 57 additions,
  0 breaking). New: `destroyAll` node, `controlsCommander` condition,
  `targetAny`/`targetPlayer`/`targetOpponent` effect + spell targets, layer-mapped
  static nodes / replacement / copy / durations / `while` clause (schema-valid,
  engine-unsupported until their batches).
- Loader: `destroyAll` arm (`targets: none` + `target: eachCreature`, strict
  pairing — never aliased); `damage`/`loseLife` targeted-player arms with
  matching `spell.targets`; `controlsCommander` intervening-if (no `permanent`
  key). `DslVersion` 0.1→0.2 (0.1 files still load); `DslVocabulary` +
  manifest extended (`spellTargets`, new nodes/targets/condition).
- Engine: `CardEffect.DestroyAll` + mass-destroy resolution (`MassDestroy`,
  indestructible skip, per-death caused moves); `NewGameOptions.CommanderDefIds`
  → `GameCreatedEvent.Commanders` → `PlayerState.CommanderDefId` (replay folds
  it); `RequiresCommander` carried on `TriggerDef`/`QueuedTrigger`/
  `TriggerPlacedEvent`/`StackItem`/`DelayedTrigger`, checked at queue + place
  (drop) + resolve (fizzle); `LegalTargetOptions`/`ValidateTarget` player arms
  (`any`/`player`/`opponent`; hexproof permanents-only, ward permanents-only);
  targeted player damage + life-loss resolution.
- `Describe`: "Destroy all creatures.", any-target / target-player(-opponent)
  sentences, ", if you control your commander" intervening-if clause.
- `CheckCard`: destroy-all + targeted-player damage/lose-life drivers;
  commander designation (`[def.Id, null]`) when the card requires it.
- 13 new `VocabularyTests` (loader bindings incl. strict-agreement mismatches,
  engine Wrath / Fireball-any-both-arms / opponent-exclusion / commander gate,
  describe goldens, Wrath + Fireball + commander-gated check-card passes,
  manifest lists, 0.1-compat).

### Verification

- 164/164 non-fuzz + 1000/1000 fuzz seeds 0-999.
- Fresh `capabilities.json` regenerated (engine 0.2.3 / DSL 0.2): 11 effect
  nodes implemented, `destroyAll` listed, 13 defined-not-implemented (copy,
  prevention, layer statics, …). Wrath / Fireball / commander-gated trio all
  `check-card` pass.

## [0.2.2] — one-shot node wiring (DSL still 0.1)

### Added

- Spell dispatch arms for the five already-specified v0.1 nodes: `damage`
  (targetCreature + you/eachOpponent/eachPlayer), `loseLife` (fixed player
  sets), `createToken` (controller fixed set; creature tokens only; loader
  registers deterministic `<card>::token::<i>` defs in the same database),
  `addCounters` p1p1 (targetCreature; poison stays unsupported), `moveZone`
  (targetCreature → hand/graveyard/exile/libraryTop/libraryBottom/
  battlefield; top insertion via additive `InsertLibraryTop` on
  `ObjectMovedZoneEvent`).
- Trigger arms for `damage` + `loseLife` with fixed player sets only
  (`EffectTargetPlayer` carried on `TriggerDef`/`QueuedTrigger`/
  `TriggerPlacedEvent`/`StackItem`/`DelayedTrigger`).
- New additive event `TokenCreatedEvent` (schema still v2) with applier fold;
  `SpellOutcome` += Damage, LifeLoss, Token, Counters, ZoneChange,
  AbilityDamage, AbilityLifeLoss. `EmitDamage` takes `isCombat` (spell/trigger
  damage logs `IsCombat=false`); lifelink/deathtouch read off the source
  creature when present.
- `check-card` smoke drivers for all five spell shapes + `lifeLost` expect
  key (spell + trigger paths).

### Verification

- 148/148 non-fuzz (16 new `NodeWiringTests`: loader bindings, engine
  execution incl. Bolt-kills-bear / life-loss-is-not-damage / tokens /
  counters-pump-vs-SBA / Unsummon / tuck-top / trigger burn+leech, describe
  goldens, check-card pass + expect) + 1000/1000 fuzz seeds 0-999.
- Fresh `capabilities.json` regenerated from the interpreter (engine 0.2.2):
  all ten effect nodes implemented, defined-not-implemented lists empty.
  Fixed during re-delivery: `effectTargets` omitted `eachOpponent`/`eachPlayer`
  even though the loader accepts them (manifest-only drift — the exact class
  the dispatch-table generation was supposed to prevent); now lists all six.

## [0.2.1] — Changeset-3 Part A: contract hardening (DSL still 0.1)

### Added

- `DslVocabulary` (`src/MtgEngine/Dsl.cs`): single source of truth for every
  closed vocabulary. The loader consults it; `DslCapabilities.ToJson()`
  serializes it. New manifest keys: `stepsDefinedNotImplemented`,
  `durationsDefinedNotImplemented`, `staticTargets`, `triggerScopes`,
  `effectTargets`.
- `describe <file>` (`src/MtgEngine/Describe.cs`): deterministic plain-English
  card renderer (exit 0 ok / 1 file failure).
- `schema-diff <old> <new>` (`src/MtgEngine.Tests/SchemaDiff.cs`): additions
  vs breaking changes + version-rule enforcement (exit 0 / 2 / 1).
- `check-card` `expect` blocks (`src/MtgEngine.Tests/CheckCard.cs`): per-card
  `draws` / `lifeGained` / `targetDestroyed` / `triggerPlaced` semantic
  assertions evaluated on log windows around the card's own resolution.
- 20 new tests (`Phase1RevisionTests`: 53-event golden combat list, unified
  death shape, hook identity; `HardeningTests`: dispatch round-trips,
  describe goldens, schema-diff cases, expect pass/fail).

### Corrected

- Manifest `steps` is `["endStep"]` (was `["endStep","upkeep"]`) and
  `durations` is `["indefinite"]` (was `["indefinite","untilEndOfTurn"]`):
  upkeep-delay and untilEndOfTurn are schema-valid but accepted nowhere, so
  they moved to the new defined-not-implemented lists.
- Unknown values now fail with `unknown` reasons distinct from `not
  implemented` reasons (both name the value).

### Verification

- 132/132 non-fuzz tests (all 112 prior tests unchanged) + 1000/1000 fuzz.

## [0.2.0] — Phase 2 + card DSL v0.1

- Full combat (508/509/510/702-part), 17 keywords, 8 trigger kinds.
- Card DSL v0.1 contract (`src/schema/`) + `DslLoader` migration of all 40
  cards (zero behavior change), `capabilities` + `check-card` commands.
- 112/112 non-fuzz + 1000/1000 fuzz green.
