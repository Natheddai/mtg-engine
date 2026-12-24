# Contributing (session protocol)

1. Session-start reading: see `CLAUDE.md` "Read at session start".
2. Run the tests for what you changed (`-- only <Class>.`) and a short random run (`-- fuzz-games 0 20 <file>`);
   do not push red. CI is the full gate: the whole suite (gate 1, two-project), the 1,000 random games, and the
   single-assembly build (gate 2, **build only**: engine + tests as one assembly; `internal` is visible there, so it
   is never run). CI prints the counts in its job summary; don't paste logs. Pushes touching only `reports/` or
   `rulings/` skip CI.
   A SKIP is never silent: a test that cannot run its check throws
   `SkipException`, the runner prints `SKIP name: reason` and
   `RESULT: ALL PASS, N SKIPPED`, and every skipped test is listed in the
   report by name and reason (report line `Skips:`).
   CI (`.github/workflows/ci.yml`) also checks `contract/` (`tools/check-contract.sh`: every file byte-checked against
   its source or the live tool output; an unlisted new file fails) and `docs/CODE_MAP.md`
   (`tools/code-map.py --check`).
   **CI must be green on the pull request's head before review** (work goes on a branch and a pull request; the review thread merges it (a merge commit) once its verdict approves and CI is green on the head; the user decides direction and Magic rules, not merges. Never merge your own pull request). Its result-line check
   is exact (`^RESULT: ALL PASS$`), so a SKIP fails CI until a human rules on it.
3. Append to `docs/DECISIONS.md` for any architectural choice (reason included).
4. Update `docs/ARCHITECTURE.md` whenever the structure changes.
   Reports: one per slice, short (result, deviations, findings, skips). Evidence lines are never cut.
5. Report any invariant that cannot be kept — adjust the item only by recording
   the contradiction in `docs/INVARIANTS.md`, never by silently resolving it.
6. Frozen files (never refreshed per slice): `src/schema/card-dsl.v0.1`–`v0.4`
   and their `contract/` copies, existing `contract/schema-diff-*.json`,
   `contract/examples/`, and the v0.1/v0.2 spec/diff/draft docs. A new schema
   version adds files; it never edits frozen ones (I13).
7. Rulings stay in mtg-reviewer; the report links to the slice's ruling at its commit (the ruling's base SHA must be
   in HEAD's history, else stop and say so). Older copies under `rulings/` stay as they are.
8. No game-behaviour change rides with a guardrails/docs edit; version bumps
   follow the schema-diff gate (`versionOk: false` ⇒ new version name).

The sections below came from `CLAUDE.md` (2026-12-24, so that every session loads less); they are as binding as before.

## When a rule is unclear (rules interpretations)
When the CR is vague, silent or seems to conflict, the reviewer supplies a
ruling with source and authority level: 1 CR text; 2 official Wizards card
rulings / release notes; 3 Wizards rules-team statements; 4 judge sources
(persuasive only). Record each in `docs/cr/INTERPRETATIONS.md` (ID, question,
ruling text, source URL, date, level, test name once one exists), pin it with
a test, and cite the ID in code. Never decide one from memory. If no source
settles it, record a declared approximation in DECISIONS.

## Finishing a slice
- Each slice ends with: the tests for your change and the short random run green, `capabilities` diff stated, `docs/CODE_MAP.md` regenerated, `CHANGELOG.md` entry (one line that links to the report), `DECISIONS.md` entry if architectural (give it the next ID in the index), `ARCHITECTURE.md` if structure changed, and the contract copies refreshed (see "Contract pack").
- **One record per slice:** `reports/<date>-<short-head>.md`, short: result (with the ruling link), deviations, findings, skips. **Evidence lines are never cut** (per-commit ablation, CI link).
- Rulings live in `Natheddai/mtg-reviewer` under `rulings/engine/` (read-only for builders; never write to it). When your thread is started with a ruling ("new ruling `<file>`"; that is how the coordinator starts it, not a user message), attach that repo read-only and read the file from `main`. Don't copy it into this repo: the report links to it at its commit.
- Commit messages: `<version>: <slice>`, e.g. `<version>: I19 token-sink invariant + stale docs` (the actual `<version>` is whatever `CHANGELOG.md`'s top entry names — never hard-code one here, see `CLAUDE.md` "Hard rules"). Releases are identified by commit SHA (tag pushes are blocked in this environment); never force-push or rewrite pushed history. **CI must be green on the pull request's head before review** (`.github/workflows/ci.yml`: full suite, 1000 random games, single-assembly build, contract and code-map freshness; a SKIP fails it).

## State size
- **State size:** `HANDOFF.md` keeps the byte budgets written in its own headings (at most 10000 bytes in all). What doesn't fit moves whole to `docs/archive/handoff-archive.md` with a one-line pointer, never deleted; a trim is its own commit with no decisions in it. CI (`tools/state-budget/`, vendored from the relay) fails when the file or a section is over budget, an `O-n` vanishes without staying in the file or the archive, or the archive loses a line.

## Contract pack (for the compiler)
- **One new DSL version per compiler hand-off, not per slice.** `HANDOFF.md` says whether the newest version is still open: an open one takes the slice's additions; once handed off it is frozen and the next slice cuts a new one. No schema redesign before milestone 3 is done.
- Refresh `contract/` with `tools/update-contract.sh` (it writes only what changed); `COMPILER_README.md` is hand-written. <!-- lint-ok --> `card-dsl.v0.1`–`v0.4`, the existing frozen schema-diffs, `examples/` and the v0.1/v0.2 spec docs are never touched (CONTRIBUTING). The compiler repo vendors this folder. Never read or edit compiler code from this repo.

## More commands
```bash
python3 tools/code-map.py                                   # regenerate docs/CODE_MAP.md after any code or test edit
tools/update-contract.sh                                    # write the contract/ copies from their sources
dotnet run --project src/MtgEngine.Tests -- capabilities    # manifest (generated from DslVocabulary)
dotnet run --project src/MtgEngine.Tests -- describe <file.json>
dotnet run --project src/MtgEngine.Tests -- schema-diff <old.json> <new.json>   # exit 2 = version-rule violation
python3 tools/docs-lint.py                                  # docs lint: run it yourself before pushing a Start/Reference edit
```
No NuGet packages, no xUnit. The test runner is a console app (`[MtgTest]` attribute). Keep it that way: the single-assembly gate compiles all `**/*.cs` of both projects as one assembly (build only). (The zip-era browser Roslyn harness is retired as a gate; see DECISIONS guardrails entries, ID index.)
