# MTG rules engine (C# / .NET 10)

Deterministic, event-sourced Magic: The Gathering rules engine. Cards are DSL
data only (schema `src/schema/`, current v0.5).

## Layout
- `src/MtgEngine/` — the engine library (no packages).
- `src/MtgEngine.Tests/` — console test runner (`[MtgTest]`), CLI commands
  (`capabilities`, `check-card`, `describe`, `schema-diff`).
- `tools/single-assembly/` — gate 2 (build only): same sources as one assembly.
- `src/schema/`, `src/cards.json` — DSL schemas and the engine's test set.
- `contract/` — the compiler's contract pack (vendored at a release SHA).
- `.github/workflows/ci.yml` — CI: gate 1 + fuzz, gate-2 build, contract freshness.

## Build / run (repo root)
```sh
dotnet run --project src/MtgEngine.Tests      # gate 1: suite + 1000-game fuzz
dotnet build tools/single-assembly -c Release   # gate 2: build only
```

## Docs
`CLAUDE.md` (commands, rules), `docs/INVARIANTS.md`, `docs/ARCHITECTURE.md`,
`src/DESIGN.md` (state model, protocols, DSL contract), `src/CHANGELOG.md`.
