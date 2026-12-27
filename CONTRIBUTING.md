# Contributing (session protocol)

- **CI** (`.github/workflows/ci.yml`; pull requests and `main`; `reports/`/`rulings/`-only pushes skip it): the whole
  suite, the 1,000 random games, the single-assembly build (build only), `contract/` byte checks
  (`tools/check-contract.sh`) and `docs/CODE_MAP.md` freshness. It must be green on the pull request's head; don't
  watch it or paste logs.
- **A SKIP fails CI** until a human rules on it: a test that can't run its check throws `SkipException`, and the report
  lists each by name and reason (`Skips:`).
- An invariant that cannot be kept: record the contradiction in `docs/INVARIANTS.md`; never resolve it silently.
- Frozen (never edited): `src/schema/card-dsl.v0.1`–`v0.4` and their `contract/` copies, existing
  `contract/schema-diff-*.json`, `contract/examples/`, the v0.1/v0.2 spec docs. A new schema version adds files (I13).
- No game-behaviour change rides with a docs edit.
- Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality; a 616.1 change gets a
  both-orders test.

## When a rule is unclear (rules interpretations)
When the CR is vague, silent or seems to conflict, the reviewer supplies a
ruling with source and authority level: 1 CR text; 2 official Wizards card
rulings / release notes; 3 Wizards rules-team statements; 4 judge sources
(persuasive only). Record each in `docs/cr/INTERPRETATIONS.md` (ID, question,
ruling text, source URL, date, level, test name once one exists), pin it with
a test, and cite the ID in code. Never decide one from memory. If no source
settles it, record a declared approximation in DECISIONS.

## Finishing a slice
- Green: the tests for your change and the short random run. Stated: the `capabilities` diff.
- Updated: `docs/CODE_MAP.md` (`tools/code-map.py`), a one-line `CHANGELOG.md` entry linking the report,
  `DECISIONS.md` (next ID) for an architectural choice, `ARCHITECTURE.md` if structure changed, `contract/` copies.
- The last commit adds the one record, `reports/<date>-<short-head>.md` (result with a link to the ruling at its commit,
  deviations, findings, skips; evidence lines such as ablations and the CI link are never cut), and replaces
  `HANDOFF.md` with only what the next builder needs.
- Commit messages: `<version>: <slice>`, the version `CHANGELOG.md`'s top entry names.
- Then tell the user: `PR <link>, CI green at <SHA>, report in reports/`.

## State size
- **State size:** `HANDOFF.md` keeps the byte budgets written in its own headings (at most 10000 bytes in all). What doesn't fit moves whole to `docs/archive/handoff-archive.md` with a one-line pointer, never deleted; a trim is its own commit with no decisions in it. CI (`tools/state-budget/`, vendored from the relay) fails when the file or a section is over budget, an `O-n` vanishes without staying in the file or the archive, or the archive loses a line.

## Contract pack (for the compiler)
- **One new DSL version per compiler hand-off, not per slice.** `HANDOFF.md` says whether the newest version is still open: an open one takes the slice's additions; once handed off it is frozen and the next slice cuts a new one.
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
The test runner is a console app (`[MtgTest]`); keep it so, since gate 2 compiles both projects as one assembly.
