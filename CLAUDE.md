# MTG rules engine — Claude Code project memory (Start)

C# / .NET 10 deterministic Magic: The Gathering rules engine. Event-sourced,
immutable state, cards as DSL data only. This file is Start: it never names a
version, a head commit, or a ruling — those live in `HANDOFF.md` (State),
checked fresh every session by the script below. (Enforced: `docs-lint`,
see "Hard rules" below.)

## Session start (and again after any resume)
1. `add_repo` `Natheddai/mtg-engine` (push) and `Natheddai/mtg-reviewer` (read) if not attached. Refused → tell the user
   which repo, and to check the Claude GitHub App row in claude.ai's GitHub settings. Never work around it.
2. On your working branch run `tools/session-check.sh`. It checks State freshness, the push dry-run and CI, and prints
   one line. Put that line first in your first reply. Read further only if it fails: it names what failed. CI runs on
   pull requests and on pushes to `main`, not on branch pushes; "not run yet" is a valid result, a bare "ok" is not.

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

## Read when needed
`CONTRIBUTING.md`, one section each: **When a rule is unclear** (before you interpret the CR; never decide one from memory), **Finishing a slice**
(before the last commits and the report), **Contract pack** (when the DSL or `contract/` changes), **State size** (when you edit `HANDOFF.md`),
**More commands**.

## Read at session start
- Always: this file and `HANDOFF.md` (State: current ruling, open items, next slices).
- **Code:** look up the mechanic in `docs/CODE_MAP.md` (`grep -A8 '^## effect scry' docs/CODE_MAP.md`; the ruling lists
  the entries), search, and read only those line ranges. Never open `Engine.cs`, `Dsl.cs`, `DslV06.cs`,
  `DslV06Tables.cs` or `Effects.cs` whole. Adding a mechanic: `docs/ADD_A_MECHANIC.md`.
- `docs/INVARIANTS.md` on demand (the Hard rules above list every heading;
  each entry is pinned by `Test_InvNN_*`): read the full entry for each
  invariant the slice touches; for any commit-path slice (the
  written-walkthrough list below), read the whole file.
- `docs/ARCHITECTURE.md` only if the slice touches structure. `docs/DECISIONS.md`:
  only the entries the slice names (use its ID index), or the last 3.
- **Never read** `docs/archive/`, `reports/`, `contract/examples/`, or the
  whole `src/CHANGELOG.md` (read its top entry only).

These docs are the source of truth. This file only points at them and adds
the Claude Code specifics.

## Commands
**Setup, before the first `dotnet` call in a fresh container:**
`apt-get update -qq && apt-get install -y -qq dotnet-sdk-10.0 >/dev/null`.
If package restore is blocked, run `dotnet restore --source <empty dir>`.

No NuGet packages, no xUnit: the test runner is a console app (`[MtgTest]`). Run from the repo root. You run the tests for what you changed and a short random run; CI is the full gate
(CONTRIBUTING step 2):
```bash
dotnet run --project src/MtgEngine.Tests -- only <Class>.   # tests whose name contains the text
dotnet run --project src/MtgEngine.Tests -- fuzz-games 0 20 /tmp/games.json   # short random run
dotnet run --project src/MtgEngine.Tests -- check-card <file.json>    # 0 pass / 2 unsupported / 1 fail
```

## How work is done here
- **New files are named after the mechanic, never the slice** (`EngineWard.cs`, not `EngineE8b.cs` or `batch4.py`).
  Don't rename old ones yet.
- **One slice per change set, then stop for external review.** Work runs as threads in one claude.ai project: its coordinator starts your thread with a ruling and starts a separate review thread when you open a pull request. The reviewer reads GitHub only: pull requests, commits, CI check-runs, `reports/`. The user relays nothing: ask them only Magic or direction questions.
- **Branch and pull request:** work on a branch from `origin/main` (the one your session is given), push it, and open a pull request against `main`. Never push to `main`. The reviewer reviews the pull request's head; the review thread merges it (a merge commit) once its verdict approves and CI is green on the head; the user decides direction and Magic rules, not merges. Never merge your own pull request. Fixes asked in review go on the same branch. Never force-push; never rewrite pushed history. The last commit of a slice adds its report and replaces `HANDOFF.md` (only what the next builder needs; never repeat the report). After a slice tell the user: `PR <link>, CI green at <SHA>, report in reports/`.
- **Written walkthrough before code** for anything touching `AppendReplaced`, `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, layers (`LayerOf`/`DependencyOrder`), copy effects, instead emissions, or decision types. Write it, stop, and wait for go-ahead. A ruling may skip the walkthrough for a slice outside these areas, and says so.
- **Model:** every ruling names its builder model at the top. Opus only for engine work on replacement, layers, copy, pause/resume, decision types or the DSL schema; Sonnet for everything else. If your session runs on another model than the ruling names, say so in your first reply.
- **Skills:** load only these plugin skills, each when it applies, and no others by default (each costs credit): `superpowers:systematic-debugging` when a test fails or something behaves unexpectedly; `superpowers:verification-before-completion` before calling a slice done or opening a pull request.
- Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Any 616.1-relevant change gets a both-orders test.
- If a CR question is uncertain, say so and cite the rule number. Do not guess.
- Report bugs found in your own work during verification. Don't silently fold them in.
- Commit messages: `<version>: <slice>`, the version being the one `CHANGELOG.md`'s top entry names.
- Rulings are read-only, from `Natheddai/mtg-reviewer` `rulings/engine/` on `main`.

## Output discipline
- Redirect every build/test run to a file; show only `tail -n 5` plus `grep -E "FAIL|SKIP|RESULT"`. Use `-nologo -v q` where supported.
- Never print a full suite or fuzz log into the conversation. **CI is the evidence**: don't attach or paste logs. Exception: one-line ablation failures.
- Don't re-read a file you just wrote; grep for a symbol rather than reading a whole file.
- **Never attach bundles or patches; the push is the deliverable.** The reviewer reads GitHub directly: commits, CI check-runs, `reports/`.
