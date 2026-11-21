# MTG rules engine — Claude Code project memory

C# / .NET 8 deterministic Magic: The Gathering rules engine. Event-sourced, immutable state, cards as DSL data only. Current: engine 0.3.8, Card DSL schema v0.10.

## Read at session start
- Always: this file, `docs/INVARIANTS.md` (I1–I19, each pinned by `Test_InvNN_*`), `HANDOFF.md` (heads, open and deferred items).
- `docs/ARCHITECTURE.md` only if the slice touches structure. `docs/DECISIONS.md`: only the entries the slice names, or the last 3.
- `CONTRIBUTING.md` holds the gate details; read it when a gate or ritual is in question.
- **Never read** `docs/archive/`, `reports/`, `contract/examples/`, or the whole `src/CHANGELOG.md` (read its top entry only).

These docs are the source of truth. This file only points at them and adds the Claude Code specifics.

## Commands
Run from the repo root. Gate 1 (the two-project suite + fuzz) must pass; gate 2 (single-assembly) must **build** (CONTRIBUTING step 2):
```bash
dotnet run --project src/MtgEngine.Tests                    # gate 1, two-project shape: full suite + 1000-game fuzz
dotnet build tools/single-assembly -c Release               # gate 2: BUILD ONLY, never run (the permissive shape)
dotnet run --project src/MtgEngine.Tests -- capabilities    # manifest (generated from DslVocabulary)
dotnet run --project src/MtgEngine.Tests -- check-card <file.json>    # 0 pass / 2 unsupported / 1 fail
dotnet run --project src/MtgEngine.Tests -- describe <file.json>
dotnet run --project src/MtgEngine.Tests -- schema-diff <old.json> <new.json>   # exit 2 = version-rule violation
```
No NuGet packages, no xUnit. The test runner is a console app (`[MtgTest]` attribute). Keep it that way: the single-assembly gate compiles all `**/*.cs` of both projects as one assembly (build only). (The zip-era browser Roslyn harness is retired as a gate; see DECISIONS 0.2.17 guardrails.)
## Hard rules (summary; the full text is in INVARIANTS.md)
- No network, clock, filesystem-at-runtime, or LLM use in the engine. Randomness comes only from `RngState` (SplitMix64) in state.
- State is immutable. Every change is a logged event. Appliers are pure and generate no IDs. The log alone rebuilds state.
- `Log[i].Seq` is strictly ascending by position (I16). Every commit path, `AppendReplaced` and 616.1 resume included, logs the main event first.
- Paused 616.1 outcomes are computed **fresh at resume** from live state and the chosen order, never snapshotted at propose (I18).
- Spell copies cease to exist and never touch a zone (I17, CR 707.10a).
- No per-card code. Unknown constructs load as unsupported with a reason, never a crash and never a silent no-op.
- The capabilities manifest is generated from the dispatch tables. Never hand-edit it (I12).
- Schema: if `schema-diff` reports `versionOk: false`, cut a new version name. Never absorb an addition into an existing version (I13).
- Token creation is a replacement **sink**. `TokenCreatedEvent` never routes through `AppendReplaced`. Routing it requires re-proving instead-chain termination in a written walkthrough first (I19).
- **Rules interpretations.** When the CR is vague, silent or seems to conflict, the reviewer supplies a ruling with source and authority level: 1 CR text; 2 official Wizards card rulings / release notes; 3 Wizards rules-team statements; 4 judge sources (persuasive only). Record each in `docs/cr/INTERPRETATIONS.md` (ID, question, ruling text, source URL, date, level, test name once one exists), pin it with a test, and cite the ID in code. Never decide one from memory. If no source settles it, record a declared approximation in DECISIONS.

## How work is done here
- **One slice per change set, then stop for external review.** The reviewer is a separate chat and reads GitHub: commits, CI check-runs, `reports/`.
- **Written walkthrough before code** for anything touching `AppendReplaced`, `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, layers (`LayerOf`/`DependencyOrder`), copy effects, instead emissions, or decision types. Write it, stop, and wait for go-ahead.
- Rulings live in `Natheddai/mtg-reviewer` under `rulings/engine/` (read-only for builders). When the user says "new ruling `<file>`", attach that repo read-only, fetch the file from `main`, and commit it verbatim to `rulings/` as the slice's first commit, as before. Never write to mtg-reviewer.
- Start of slice: commit the ruling file verbatim to `rulings/` (first commit); the report starts with `git log -3 --oneline` + `git status --short`.
- Each slice ends with: full suite + 1000 fuzz green in **both** build shapes, `capabilities` diff stated, `CHANGELOG.md` entry, `DECISIONS.md` entry if architectural, `ARCHITECTURE.md` if structure changed, and the contract pack refreshed where it changed (see below). CHANGELOG entries ≤10 lines; DECISIONS only for architecture. Report: `reports/<date>-<short-head>.md` in the template the latest ruling gives. Keep narration ≤2 KB; **evidence lines are never cut** (per-commit ablation, gates line, deviations, findings). Don't spend commits trimming a report.
- Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Any 616.1-relevant change gets a both-orders test.
- If a CR question is uncertain, say so and cite the rule number. Do not guess.
- Report bugs found in your own work during verification. Don't silently fold them in.
- Commit messages: `<version>: <slice>`, e.g. `0.2.17: I19 token-sink invariant + stale docs`. Releases are identified by commit SHA (tag pushes are blocked in this environment). Push to `origin/main` before reporting and state the pushed SHA; never force-push or rewrite pushed history. **CI must be green on the pushed SHA before review** (`.github/workflows/ci.yml`: both shapes + fuzz + contract freshness; a SKIP fails it).

## Output discipline
- Redirect every build/test run to a file; show only `tail -n 5` plus `grep -E "FAIL|SKIP|RESULT"`. Use `-nologo -v q` where supported.
- Never print a full suite or fuzz log into the conversation. Run gate 1 and the gate-2 build locally before pushing, but **CI is the evidence**: don't attach or paste logs. Exception: one-line ablation failures.
- Don't re-read a file you just wrote; grep for a symbol rather than reading a whole file.
- **Never attach bundles or patches; the push is the deliverable.** The reviewer reads GitHub (ruling 7ed61a8).

## Contract pack for the compiler
On each release, refresh in `contract/` only what changed: `capabilities.json` (CI checks it), `COMPILER_README.md`, `cards.json` if `src/cards.json` changed, and a **new** schema + schema-diff when a version is cut. `card-dsl.v0.1`–`v0.4`, the existing schema-diffs, `examples/` and the v0.1/v0.2 spec docs are frozen (CONTRIBUTING). The compiler repo vendors this folder. Never read or edit compiler code from this repo.
