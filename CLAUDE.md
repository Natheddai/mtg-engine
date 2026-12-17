# MTG rules engine — Claude Code project memory (Start)

C# / .NET 10 deterministic Magic: The Gathering rules engine. Event-sourced,
immutable state, cards as DSL data only. This file is Start: it never names a
version, a head commit, or a ruling — those live in `HANDOFF.md` (State),
checked fresh every session by the checklist below. (Enforced: `docs-lint`,
see "Hard rules" below.)

## Connect-and-verify checklist (run at session start, and again after any resume)
1. **Attach and fetch.** `add_repo` `Natheddai/mtg-engine` (push) and
   `Natheddai/mtg-reviewer` (read); `git fetch` both. Refused → tell the user
   which repo, and to check the Claude GitHub App row in claude.ai's GitHub
   settings. Never work around it.
2. **State freshness:** run `git fetch --depth=50 origin main` first. The
   anchor is the last commit that touched `HANDOFF.md`:
   `git log -1 --format=%H origin/main -- HANDOFF.md`. Every commit after it
   must be docs-only (every file in `git diff --name-only <anchor>..origin/main`
   is a `*.md` file or under `reports/`, `rulings/` or `dist/`; release folders
   under `dist/` are built from the code commit before them). If the anchor has no
   parent in the clone (`git rev-parse <anchor>^` fails), fetch deeper before
   you judge: in a shallow clone the boundary commit looks like it touched
   every file. Anything else → say State is stale.
3. **Push check.** A dry-run push to the branch you'll actually push to (your
   working branch, never `main`): `git push --dry-run origin HEAD:<branch>`.
4. **CI.** Check-runs on the full hash of the latest commit of `main` that
   touched code, **and** on the head of any open pull request of yours.
   Check-runs exist only on a push's **last** commit, so earlier commits in a
   batched push show none (normal: judge them by the last one, after checking
   that its code tree matches). `ci.yml` skips only `reports/**` and
   `rulings/**`; any other change, a `CLAUDE.md` edit included, runs the full
   `test` job. Valid results: success, "skipped (reports/rulings only)", "not
   run yet", or the failure. A green `lint` run is not CI evidence on its own;
   a red one is a failure to report. Never a bare "ok".
5. **Fallback, only if 1 or 3 fail.** The GitHub plugin tools. Plugin present
   but erroring = "failed"; absent = "unavailable". Writing through the
   plugin is a declared fallback only, with `push_files` as one commit for
   the whole slice, never per-file commits. Afterwards, fetch and confirm the
   remote head equals the commit the plugin returned, and
   `git diff <local commit> origin/main` is empty.
6. **First line of the first reply: the evidence, not "ok".** E.g.
   `access: anchor <sha> (last HANDOFF.md commit), N docs-only commits since,
   head <sha>, push dry-run ok to <branch>, CI success on <sha> (M runs), plugin
   not needed`.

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

## Rules interpretations
When the CR is vague, silent or seems to conflict, the reviewer supplies a
ruling with source and authority level: 1 CR text; 2 official Wizards card
rulings / release notes; 3 Wizards rules-team statements; 4 judge sources
(persuasive only). Record each in `docs/cr/INTERPRETATIONS.md` (ID, question,
ruling text, source URL, date, level, test name once one exists), pin it with
a test, and cite the ID in code. Never decide one from memory. If no source
settles it, record a declared approximation in DECISIONS.

## Read at session start
- Always: this file and `HANDOFF.md` (State: current ruling, open items,
  next slices).
- `docs/INVARIANTS.md` on demand (the Hard rules above list every heading;
  each entry is pinned by `Test_InvNN_*`): read the full entry for each
  invariant the slice touches; for any commit-path slice (the
  written-walkthrough list below), read the whole file.
- `docs/ARCHITECTURE.md` only if the slice touches structure. `docs/DECISIONS.md`:
  only the entries the slice names (use its ID index), or the last 3.
- `CONTRIBUTING.md` holds the gate details; read it when a gate or ritual is
  in question.
- **Never read** `docs/archive/`, `reports/`, `contract/examples/`, or the
  whole `src/CHANGELOG.md` (read its top entry only).

These docs are the source of truth. This file only points at them and adds
the Claude Code specifics.

## Commands
**Setup, before the first `dotnet` call in a fresh container:**
`apt-get update -qq && apt-get install -y -qq dotnet-sdk-10.0 >/dev/null`.
If package restore is blocked, run `dotnet restore --source <empty dir>`.

Run from the repo root. Gate 1 (the two-project suite + fuzz) must pass; gate 2 (single-assembly) must **build** (CONTRIBUTING step 2):
```bash
dotnet run --project src/MtgEngine.Tests                    # gate 1, two-project shape: full suite + 1000-game fuzz
dotnet build tools/single-assembly -c Release               # gate 2: BUILD ONLY, never run (the permissive shape)
dotnet run --project src/MtgEngine.Tests -- capabilities    # manifest (generated from DslVocabulary)
dotnet run --project src/MtgEngine.Tests -- check-card <file.json>    # 0 pass / 2 unsupported / 1 fail
dotnet run --project src/MtgEngine.Tests -- describe <file.json>
dotnet run --project src/MtgEngine.Tests -- schema-diff <old.json> <new.json>   # exit 2 = version-rule violation
python3 tools/docs-lint.py                                  # docs lint: run it yourself before pushing a Start/Reference edit
```
No NuGet packages, no xUnit. The test runner is a console app (`[MtgTest]` attribute). Keep it that way: the single-assembly gate compiles all `**/*.cs` of both projects as one assembly (build only). (The zip-era browser Roslyn harness is retired as a gate; see DECISIONS guardrails entries, ID index.)

## How work is done here
- **One slice per change set, then stop for external review.** Work runs as threads in one claude.ai project: its coordinator starts your thread with a ruling and starts a separate review thread when you open a pull request. The reviewer reads GitHub only: pull requests, commits, CI check-runs, `reports/`. The user relays nothing: ask them only Magic or direction questions.
- **Branch and pull request:** work on a branch from `origin/main` (the one your session is given), push it, and open a pull request against `main`. Never push to `main`. The reviewer reviews the pull request's head; the review thread merges it (a merge commit) once its verdict approves and CI is green on the head; the user decides direction and Magic rules, not merges. Never merge your own pull request. Fixes asked in review go on the same branch. Never force-push; never rewrite pushed history. The last commit of a slice adds its report and replaces `HANDOFF.md`. After a slice tell the user: `PR <link>, CI green at <SHA>, report in reports/`.
- **Written walkthrough before code** for anything touching `AppendReplaced`, `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, layers (`LayerOf`/`DependencyOrder`), copy effects, instead emissions, or decision types. Write it, stop, and wait for go-ahead. A ruling may skip the walkthrough for a slice outside these areas, and says so.
- **Model:** every ruling names its builder model at the top. Opus only for engine work on replacement, layers, copy, pause/resume, decision types or the DSL schema; Sonnet for everything else. If your session runs on another model than the ruling names, say so in your first reply.
- **State size:** `HANDOFF.md` keeps the byte budgets written in its own headings (at most 10000 bytes in all). What doesn't fit moves whole to `docs/archive/handoff-archive.md` with a one-line pointer, never deleted; a trim is its own commit with no decisions in it. CI (`tools/state-budget/`, vendored from the relay) fails when the file or a section is over budget, an `O-n` vanishes without staying in the file or the archive, or the archive loses a line.
- **Skills:** load only these plugin skills, each when it applies, and no others by default (each costs credit): `superpowers:systematic-debugging` when a test fails or something behaves unexpectedly; `superpowers:verification-before-completion` before calling a slice done or opening a pull request.
- Rulings live in `Natheddai/mtg-reviewer` under `rulings/engine/` (read-only for builders; never write to it). When your thread is started with a ruling ("new ruling `<file>`"; that is how the coordinator starts it, not a user message), attach that repo read-only, fetch the file from `main`, and commit it verbatim to `rulings/` as the slice's first commit. The report starts with `git log -3 --oneline` + `git status --short`.
- Each slice ends with: gate 1 (suite + 1000 fuzz) green and gate 2 builds, `capabilities` diff stated, `CHANGELOG.md` entry, `DECISIONS.md` entry if architectural (give it the next ID in the index), `ARCHITECTURE.md` if structure changed, and the contract pack refreshed where it changed (see below). CHANGELOG entries ≤10 lines; DECISIONS only for architecture. Report: `reports/<date>-<short-head>.md` in the template the latest ruling gives. Keep narration ≤2 KB; **evidence lines are never cut** (per-commit ablation, gates line, deviations, findings). Don't spend commits trimming a report.
- Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Any 616.1-relevant change gets a both-orders test.
- If a CR question is uncertain, say so and cite the rule number. Do not guess.
- Report bugs found in your own work during verification. Don't silently fold them in.
- Commit messages: `<version>: <slice>`, e.g. `<version>: I19 token-sink invariant + stale docs` (the actual `<version>` is whatever `CHANGELOG.md`'s top entry names — never hard-code one here, see "Hard rules" above). Releases are identified by commit SHA (tag pushes are blocked in this environment); never force-push or rewrite pushed history. **CI must be green on the pull request's head before review** (`.github/workflows/ci.yml`: both shapes + fuzz + contract freshness; a SKIP fails it).

## Output discipline
- Redirect every build/test run to a file; show only `tail -n 5` plus `grep -E "FAIL|SKIP|RESULT"`. Use `-nologo -v q` where supported.
- Never print a full suite or fuzz log into the conversation. Run gate 1 and the gate-2 build locally before pushing, but **CI is the evidence**: don't attach or paste logs. Exception: one-line ablation failures.
- Don't re-read a file you just wrote; grep for a symbol rather than reading a whole file.
- **Never attach bundles or patches; the push is the deliverable.** The reviewer reads GitHub directly: commits, CI check-runs, `reports/`.

## Contract pack for the compiler
On each release, refresh in `contract/` only what changed: `capabilities.json` (CI checks it), `COMPILER_README.md`, `cards.json` if `src/cards.json` changed, and a **new** schema + schema-diff when a version is cut. <!-- lint-ok --> `card-dsl.v0.1`–`v0.4`, the existing schema-diffs, `examples/` and the v0.1/v0.2 spec docs are frozen (CONTRIBUTING). The compiler repo vendors this folder. Never read or edit compiler code from this repo.
