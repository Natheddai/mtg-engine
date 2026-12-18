# Engine ruling — W1, build warnings cleanup (milestone 3, between E4 and E5)

Date: 2026-12-18 · No model named (Duet, START §10.1). Asked by the user on 2026-12-18 from the compiler warnings in a CI log of the E4 branch. **No walkthrough** (START §10.5): no engine behaviour changes, so none of the risky areas is touched in substance. A fresh engine thread on a fresh branch from `origin/main` **after E4 (PR 17) merges**; it may run beside C4 (another repo), and E5's code waits for it.

**In plain terms:** the build prints about 55 warnings. Three of them are in the engine's own cost code and point at a spot that would crash if a value were ever missing; the rest are untidy test code. Fix them all, change no game behaviour, and make CI fail if a new warning appears.

## Process
1. **First commit**, verbatim from `mtg-reviewer` `main`: this ruling into `rulings/`.
2. Fix, then `HANDOFF.md` (its own budgets), report, `CHANGELOG`; stop at the open PR for one review. Never merge your own PR. Skills by the Start doc. Long runs (suite, 1,000 fuzz) unattended: start, check once when done.

## Scope
- **Engine code** (`src/MtgEngine/`):
  - `Costs.cs` (lines 49, 80, 128 at 0.3.41; recheck the numbers after E4): CS8602, a possibly null value dereferenced. For each, find what can be null and why (systematic debugging), then either prove it can't be null at that point and say so in a one-line comment with the guard the compiler accepts, or handle the null the way the surrounding code handles a missing value. No `!` without the comment saying why it holds.
  - `DslV06.cs` line 277: CS0162, unreachable code after `if (!DslVocabulary.CostReductionGenericOnly) return;` (a const). Keep the check that would apply if the const changed, reworded so the compiler doesn't flag it, or remove the dead part and note it in the report; the capabilities manifest must not change.
- **Tests** (`src/MtgEngine.Tests/`): every warning in the log (duplicate `using`, CS8604 on `Assert.True(..., msg)` messages, CS8600/8602/8625, the unused `castExample`). Prefer fixing the helper's signature (e.g. `string? msg`) over touching each call.
- **A guard:** after the cleanup, the CI `test` job builds both projects with warnings as errors (`-warnaserror`, or `TreatWarningsAsErrors` in both `.csproj` files), and the gate-2 single-assembly build too. Name in the report any warning code you had to leave out of the guard, with the reason.
- Nothing else: no new cards, no DSL or API change, no renames beyond what a fix needs.

## Pass bar
- The build prints 0 warnings on both projects and the single-assembly build.
- **Behaviour unchanged:** the 1,000-game fuzz digest is byte-identical to E4's merged digest, the capabilities manifest and contract pack unchanged, every test green. Any difference is a finding to stop on, not to explain away.
- Engine version: a patch bump (0.3.42 → 0.3.43 if E4 merges as 0.3.42); `dist/` rebuilt from the merged code only if the release rules require it for a patch, otherwise say why not.
- CI green on the PR head.

## Report
Usual template, ≤2 KB narration. For each of the three `Costs.cs` sites: what could be null, whether any game path reaches it, and the fix. The warning count before and after. The fuzz digest line from E4 and from this branch side by side.
