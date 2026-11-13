# Contributing (session protocol)

1. Read `docs/INVARIANTS.md` and `docs/ARCHITECTURE.md` first.
2. Run the full test suite before and after (`dotnet run --project
   src/MtgEngine.Tests`, plus the 1,000-game fuzz); do not land with red.
3. Append to `docs/DECISIONS.md` for any architectural choice (reason included).
4. Update `docs/ARCHITECTURE.md` whenever the structure changes.
5. Report any invariant that cannot be kept — adjust the item only by recording
   the contradiction in `docs/INVARIANTS.md`, never by silently resolving it.
6. No game-behaviour change rides with a guardrails/docs edit; version bumps
   follow the schema-diff gate (`versionOk: false` ⇒ new version name).
