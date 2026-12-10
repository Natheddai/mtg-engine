# Contributing (session protocol)

1. Session-start reading: see `CLAUDE.md` "Read at session start".
2. Run the full test suite + the 1,000-game fuzz before and after, from the
   repository root; do not land with red:
   - gate 1, two-project: `dotnet run --project src/MtgEngine.Tests`
   - gate 2, single-assembly, **build only**: `dotnet build tools/single-assembly -c Release`
     (engine + tests as one assembly; `internal` is visible there, so it is the
     permissive shape and is never run; it only proves the one-assembly compile).
   CI prints the gate-1 count line and the gate-2 build result in its job
   summary; don't paste logs. Pushes touching only `reports/` or `rulings/` skip CI.
   A SKIP is never silent: a test that cannot run its check throws
   `SkipException`, the runner prints `SKIP name: reason` and
   `RESULT: ALL PASS, N SKIPPED`, and every skipped test is listed in the
   report by name and reason (report line `Skips:`).
   CI (`.github/workflows/ci.yml`) runs gate 1 + the fuzz, builds gate 2, and checks
   `contract/` on every push (`tools/check-contract.sh`: every file byte-checked against
   its source or the live tool output; an unlisted new file fails).
   **CI must be green on the pull request's head before review** (work goes on a branch and a pull request; the review thread merges it (a merge commit) once its verdict approves and CI is green on the head; the user decides direction and Magic rules, not merges. Never merge your own pull request). Its result-line check
   is exact (`^RESULT: ALL PASS$`), so a SKIP fails CI until a human rules on it.
3. Append to `docs/DECISIONS.md` for any architectural choice (reason included).
4. Update `docs/ARCHITECTURE.md` whenever the structure changes.
   Reports: keep narration ≤2 KB. Evidence lines are never cut (per-commit ablation,
   gates line, deviations, findings). Don't spend commits trimming a report.
5. Report any invariant that cannot be kept — adjust the item only by recording
   the contradiction in `docs/INVARIANTS.md`, never by silently resolving it.
6. Frozen files (never refreshed per slice): `src/schema/card-dsl.v0.1`–`v0.4`
   and their `contract/` copies, existing `contract/schema-diff-*.json`,
   `contract/examples/`, and the v0.1/v0.2 spec/diff/draft docs. A new schema
   version adds files; it never edits frozen ones (I13).
7. Rulings: the reviewer's ruling file is committed verbatim under
   `rulings/<date>-<base-short>-<topic>.md` as the slice's FIRST commit. The
   report's first lines are `git log -3 --oneline` and `git status --short`
   (the ruling's base SHA must be in HEAD's history and the tree clean, else stop and say so).
8. No game-behaviour change rides with a guardrails/docs edit; version bumps
   follow the schema-diff gate (`versionOk: false` ⇒ new version name).
