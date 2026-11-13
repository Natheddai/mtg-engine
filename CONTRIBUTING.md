# Contributing (session protocol)

1. Read `docs/INVARIANTS.md` and `docs/ARCHITECTURE.md` first.
2. Run the full test suite + the 1,000-game fuzz before and after, in **both**
   build shapes, from the repository root; do not land with red in either:
   - two-project: `dotnet run --project src/MtgEngine.Tests`
   - single-assembly: `dotnet run --project tools/single-assembly` (engine +
     tests as one assembly; `internal` is visible there, so it alone cannot
     prove the two-project build compiles).
   Report the final count line from each.
   A SKIP is never silent: a test that cannot run its check throws
   `SkipException`, the runner prints `SKIP name: reason` and
   `RESULT: ALL PASS, N SKIPPED`, and every skipped test is listed in the
   report by name and reason.
   CI (`.github/workflows/ci.yml`) runs both shapes + the fuzz and checks
   `contract/capabilities.json` against the live manifest on every push.
   **CI must be green on the pushed SHA before review.** Its result-line check
   is exact (`^RESULT: ALL PASS$`), so a SKIP fails CI until a human rules on it.
3. Append to `docs/DECISIONS.md` for any architectural choice (reason included).
4. Update `docs/ARCHITECTURE.md` whenever the structure changes.
5. Report any invariant that cannot be kept — adjust the item only by recording
   the contradiction in `docs/INVARIANTS.md`, never by silently resolving it.
6. No game-behaviour change rides with a guardrails/docs edit; version bumps
   follow the schema-diff gate (`versionOk: false` ⇒ new version name).
