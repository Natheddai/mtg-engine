# MTG rules engine (Start)

C# / .NET 10 deterministic Magic rules engine; cards are DSL data only. No versions, commits or rulings here
(`docs-lint`): those are in `HANDOFF.md`.

## Session start (and after a resume)
1. `add_repo` `Natheddai/mtg-engine` (push) and `Natheddai/mtg-reviewer` (read). Refused → tell the user which repo, and
   to check the Claude GitHub App row in claude.ai's GitHub settings. Never work around it.
2. Run `tools/session-check.sh`; its one line opens your first reply. Read further only if it fails.
3. Read `HANDOFF.md` and your ruling (`mtg-reviewer` `rulings/engine/` on `main`, read-only).

## Hard rules (exact `docs/INVARIANTS.md` headings — full text and tests are there)
- I1 — No network, filesystem-at-runtime, clock, or LLM dependencies
- I2 — State is immutable
- I3 — Events are facts, never commands
- I4 — Applying an event is a pure mechanical update
- I5 — Every zone change is one event shape
- I6 — Every draw, damage, life, and zone change passes through the single pre-event hook
- I7 — Pending triggers live in state, and trigger creation is logged
- I8 — Every decision and every shuffle result is logged
- I9 — No per-card code
- I10 — Derived characteristics are computed, never cached inside objects
- I11 — Layer, replacement, and SBA logic each live in one designated module
- I12 — The capabilities manifest is generated from the dispatch tables
- I13 — Schema changes follow semantic versioning
- I14 — Format data is data, not per-card code
- I15 — Illegal actions return a rejection, never an exception
- I16 — A committed event's log position always matches its Seq order
- I17 — A copy ceases to exist rather than moving to a zone
- I18 — A paused decision's outcome is computed fresh at resume
- I19 — Token creation is a replacement sink
- I20 — Attachment state has one writer and one reader
- I21 — Selector evaluation reads only the characteristics view
- I22 — Watcher triggers fire once per trigger group
- I23 — Who controls a permanent is its derived controller
- I24 — A preview never changes the game
- I25 — Groups of identical tokens change speed only
- I26 — An imagined game holds nothing its seat can't see

## Hard limits
- One slice per change set, then stop for external review: branch from `origin/main`, pull request against `main`.
  Never push to `main`, merge your own pull request, force-push or rewrite pushed history.
- **Written walkthrough, then wait for go-ahead,** before code touching `AppendReplaced`,
  `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, layers (`LayerOf`/`DependencyOrder`), copy effects,
  instead emissions or decision types, unless the ruling skips it.
- Magic rules: cite the CR rule; never decide one from memory; uncertain → say so.
- The ruling names the builder model (Opus only for the walkthrough areas and the DSL schema); say if yours differs.
- The repo is public: no personal details.
- Skills: only `superpowers:systematic-debugging` and `superpowers:verification-before-completion`, when they apply.

## Working
Setup: `apt-get update -qq && apt-get install -y -qq dotnet-sdk-10.0 >/dev/null`. No NuGet packages (restore
blocked: `dotnet restore --source <empty dir>`). From the repo root:
```bash
# Release with the debug checks kept, as in CI
dotnet run -c Release -p:MtgKeepDebugChecks=true --project src/MtgEngine.Tests -- only <Class>.    # tests whose name contains the text
dotnet run -c Release -p:MtgKeepDebugChecks=true --project src/MtgEngine.Tests -- fuzz-games 0 20 /tmp/games.json
dotnet run -c Release -p:MtgKeepDebugChecks=true --project src/MtgEngine.Tests -- check-card <file.json>   # 0 pass / 2 unsupported / 1 fail
```
- Run what you changed and the short random run; CI is the full gate. Show only failures and result lines.
- Code: find the mechanic with `grep -A8 '^## effect scry' docs/CODE_MAP.md` and read those ranges; never open
  `Engine.cs`, `Dsl*.cs` or `Effects.cs` whole. New files are named after the mechanic, never the slice.

## Read when needed
- `CONTRIBUTING.md`: finishing a slice, unclear rules, contract pack, state budget, more commands.
- `docs/INVARIANTS.md`: entries your slice touches. `docs/ADD_A_MECHANIC.md`; `ARCHITECTURE.md` for structure;
  `DECISIONS.md` by ID only.
- Not `docs/archive/`, `reports/`, `contract/examples/`; of `src/CHANGELOG.md` only the top entry.
