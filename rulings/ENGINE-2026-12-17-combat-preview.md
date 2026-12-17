# Engine ruling — the combat preview (`PlayerApi` 1.5.0): walkthrough update first, then the build, one PR

Date: 2026-12-17 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: the preview runs combat damage through the 616.1 replacement default on a copied state, adds decision-free sandbox paths and reads the commit path). A fresh engine thread. Roadmap: **milestone 2** (bot v1 step 2b waits for it); REVIEWER_STATUS "Next 3 slices" item 3.

**In plain terms:** bot v1 judges attacks and blocks by asking the engine "if these attack and those block, what happens?", so Play never copies combat rules. The design was approved on 2026-12-05 (`ENGINE-2026-12-05-c00d5f5.md`) but never built, because more urgent fixes went first. Since then the engine gained entry choices, mana payment while casting, cancel and the first-strike-step event, so the builder first writes down what those change in the approved design, stops for a go-ahead, then builds it. What could go wrong: a preview call is slow; the report measures it. Nothing is needed from the user.

## Process
1. Branch from the engine's `origin/main` (the branch your session is given). **First commit**, verbatim from `mtg-reviewer` `main` `rulings/engine/`: `ENGINE-2026-12-17-credit-rules.md` and this ruling. Then the credit-rules ruling's §1–§3 (Start doc lines, `HANDOFF.md` into the budgeted layout as its own no-decision commit, the vendored state-budget check).
2. **Step 1, the walkthrough update** (Opus): a new file `docs/walkthroughs/2026-12-17-combat-preview-delta.md` that says, against the approved `docs/walkthroughs/2026-12-05-player-surface-1.1.md` and `ENGINE-2026-12-05-c00d5f5.md` changes 1–6, what moved since 0.3.33 and what the sandbox does about each (list below). Push, open the PR, wait for CI. **Stop for the walkthrough review.** No code before the go-ahead.
3. **Step 2, the build**, on the same branch after the go-ahead; then `HANDOFF.md`, the report and `dist/`. Skills by the Start doc. Stop for one build review.

## Scope (from the approved design; nothing else)
- **The preview** (ask 3 with 3b): `PreviewCombat` on `PlayerSeat`, read-only and runner-safe, on a sandbox copy with hidden cards redacted, no player acting, every default named in `Choices`/`Flags`; per creature damage dealt and taken and whether it dies; per player damage taken and **whether they would lose** (704.5a, 903.10a / 704.6c, 704.5c); **legal blockers per attacker** (702.9b, 702.17b, 509.1b; menace reported as "needs two or more", 702.111b); a combat **another seat** would make against the asking seat (public information only); the caller's blocker order with the listed order as the default (510.1c). I24 "A preview never changes the game" in `docs/INVARIANTS.md` with its tests; the sandbox decision as **D67** (D66 went to .NET 10).
- **Asks 1, 2 and 4** of the same approved cut: `IsManaAbility` and `TargetsRequired` on `AvailableAction` (and `CardFactsView`), and unconditional "enters tapped". All `[JsonIgnore]`, never logged. Play's O-8 auto-pass and its ward guard wait for these.
- **O-48, menace with one blocker** (702.111b; review `8b49347` L1): the block legality fix, since the preview's legal-blocker answer reads the same check. Sourced, with a both-orders test where 616.1 applies and the ablation `OneBlocker` failing.
- **O-39** (605.1a's library clause, walkthrough 1.1 F1): its fix lands here, as change 6 ruled.
- `PlayerApi` **1.5.0** (asks and preview are additive: a minor), engine **0.3.41**, `dist/engine-player-0.3.41/` and `dist/engine-checkcard-0.3.41/` from the merged code, contract refreshed only where it changed.

## What the walkthrough update must cover
- Every reader of `_log` and every decision type added since 0.3.33 (`EntryChoiceRequest`, `ManaSourcesRequest`, `ManaChoiceRequest.Combinations`, the cancel path, refusal at the start of a cast): what each does in the sandbox, and why none leaks hidden information or touches the real log or random numbers.
- The first-strike-step event (D73) and `AttackedTurn`: the preview's two damage steps match the real ones (510.4, 702.4c–d, 702.7c).
- Entry replacements and riders reached during combat (a creature dying and a token entering): the sandbox applies them by the same 616.1 default, named in `Choices`.
- Which `c00d5f5` changes 1–6 still apply as written, and which `9907b3c-review` findings F1–F4 are still open (fold each open one in, or say why not).
- The cost plan: change 2's measurement (median, p95, max per bot decision at 128 previews, own-turn and next-turn), target p95 ≤ 1 s on the CI-class container; a miss is a finding, not a failure.

## Tests (build)
The approved walkthrough's §6 table and change 5, each game test with `ValidateState` and replay-from-log equality; ablations failing for the copy, hidden information, first strike, the 616.1 default, the flying check and menace; one test per new 3b answer (legal blockers, another seat's combat, who would lose, including 21 commander damage). Log, fuzz digest and `capabilities`: unchanged, or explained.

## Report
Usual template, the cost numbers, and Magic scenarios with the engine's actual preview results, e.g. "a 2/2 with bushido 1 is blocked by a 3/3: the preview says it becomes 3/3 and both die." Engine findings for Play (what bot v1 step 2b can rely on) in their own section.
