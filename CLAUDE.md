# MTG rules engine — Claude Code project memory

C# / .NET 8 deterministic Magic: The Gathering rules engine. Event-sourced, immutable state, cards as DSL data only. Current: engine 0.2.18, Card DSL schema v0.5.

## Read first, every session
1. `docs/INVARIANTS.md`: the 19 numbered rules (I1–I19). Each is pinned by `Test_InvNN_*` in `src/MtgEngine.Tests/InvariantTests.cs`.
2. `docs/ARCHITECTURE.md`: module map and the event pipeline.
3. `CONTRIBUTING.md`: the session protocol.
4. `HANDOFF.md`: current open items and the reviewer workflow.
5. `docs/DECISIONS.md`: append-only reasons. Read the latest entries before touching a related area.

These docs are the source of truth. This file only points at them and adds the Claude Code specifics.

## Commands
Run from the repo root. The suite must pass in **both** build shapes (CONTRIBUTING step 2):
```bash
dotnet run --project src/MtgEngine.Tests                    # gate 1, two-project shape: full suite + 1000-game fuzz
dotnet run --project tools/single-assembly                  # gate 2, single-assembly shape (engine + tests as one assembly)
dotnet run --project src/MtgEngine.Tests -- capabilities    # manifest (generated from DslVocabulary)
dotnet run --project src/MtgEngine.Tests -- check-card <file.json>    # 0 pass / 2 unsupported / 1 fail
dotnet run --project src/MtgEngine.Tests -- describe <file.json>
dotnet run --project src/MtgEngine.Tests -- schema-diff <old.json> <new.json>   # exit 2 = version-rule violation
```
No NuGet packages, no xUnit. The test runner is a console app (`[MtgTest]` attribute). Keep it that way: the single-assembly gate compiles the same 51 files as one assembly. (The zip-era browser Roslyn harness is retired as a gate; see DECISIONS 0.2.17 guardrails.)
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

## How work is done here
- **One slice per change set, then stop for external review.** The reviewer is a separate chat and sees only what the user pastes: report + `git diff` + test output.
- **Written walkthrough before code** for anything touching `AppendReplaced`, `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, layers (`LayerOf`/`DependencyOrder`), copy effects, instead emissions, or decision types. Write it, stop, and wait for go-ahead.
- Each slice ends with: full suite + 1000 fuzz green in **both** build shapes, `capabilities` diff stated, `CHANGELOG.md` entry, `DECISIONS.md` entry if architectural, `ARCHITECTURE.md` if structure changed, README test count updated, and the contract pack refreshed (see below).
- Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Any 616.1-relevant change gets a both-orders test.
- If a CR question is uncertain, say so and cite the rule number. Do not guess.
- Report bugs found in your own work during verification. Don't silently fold them in.
- Commit messages: `<version>: <slice>`, e.g. `0.2.17: I19 token-sink invariant + stale docs`. Releases are identified by commit SHA (tag pushes are blocked in this environment). Push to `origin/main` before reporting and state the pushed SHA; never force-push or rewrite pushed history. **CI must be green on the pushed SHA before review** (`.github/workflows/ci.yml`: both shapes + fuzz + contract freshness; a SKIP fails it).

## Contract pack for the compiler
On each release, refresh `contract/` (formerly `scratch/zip-0.2.N/`): `capabilities.json`, all `card-dsl.v0.*.json`, every `schema-diff-*.json`, `cards.json`, `examples/`, `COMPILER_README.md`. The compiler repo vendors this folder. Never read or edit compiler code from this repo.
