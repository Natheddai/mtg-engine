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
