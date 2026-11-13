# Contributing (session protocol)

1. Read `docs/INVARIANTS.md` and `docs/ARCHITECTURE.md` first.
2. Run the full test suite + the 1,000-game fuzz before and after, in **both**
   build shapes, from the repository root; do not land with red in either:
   - two-project: `dotnet run --project src/MtgEngine.Tests`
   - single-assembly: `dotnet run --project tools/single-assembly` (the shape
     the browser Roslyn harness uses; `internal` is visible there, so it alone
     cannot prove the two-project build compiles).
   Report the final count line from each.
3. Append to `docs/DECISIONS.md` for any architectural choice (reason included).
4. Update `docs/ARCHITECTURE.md` whenever the structure changes.
5. Report any invariant that cannot be kept — adjust the item only by recording
   the contradiction in `docs/INVARIANTS.md`, never by silently resolving it.
6. No game-behaviour change rides with a guardrails/docs edit; version bumps
   follow the schema-diff gate (`versionOk: false` ⇒ new version name).
