# Engine ruling — E5a: the rest of O-26 (616.1f for draws, life changes and zone moves), and the test switch (milestone 3)

Date: 2026-12-18 · No model named (Duet, START §10 rule 1). Split from E5 by the user, 2026-12-18 (Second Opinion); the card batch is E5b (`ENGINE-2026-12-18-batch5.md`). A fresh engine thread on a fresh branch from `origin/main` (0.3.43, `238e278`). One slice, one fresh session (START §10 rule 9).

**In plain terms:** when two or more replacement effects want to change the same draw, life change or move between zones, the right player now chooses the order, just as E4 did for damage. No new cards.

## Process
1. **First commit**, verbatim from `mtg-reviewer` `main`: this ruling into `rulings/`.
2. **A short written walkthrough** (`docs/walkthroughs/2026-12-18-batch5a.md`, about one page; required by the engine Start doc because it touches `ReplacementEngine`/`ReplacementOrder`). Push it, open the PR, **stop** for the go-ahead.
3. **The build** on the same branch; `HANDOFF.md`, report, `CHANGELOG`, `DECISIONS` if architectural, contract pack and `dist/`. Run gate 1 and the gate-2 build locally before every push. Stop for one build review; never merge your own PR. If CI fails on several pushes in a row, stop, write down what's left in `HANDOFF.md`, and say so.

## Scope
- **616.1f for non-entry draws, life gain and loss, and zone moves**, on the same pattern as D76 (damage): the affected player, or the affected object's controller, chooses among the replacements that apply; each applied one re-checks what still applies (616.1e–f). Use replacements the engine already has (the `instead` draw and life-gain kinds; an existing "instead of going to the graveyard" move). Entering stays as it is (already ordered).
- **Both-orders tests** for each event kind where two replacements can meet, each checking `ValidateState` and replay-from-log equality; an ablation that drops the re-check fails.
- **The test switch (W1's finding):** remove `TestRestore0341` and its three branches in `Engine.cs`; give `TestTriggerConditionIgnored` a test that turns it on, or remove it.
- If a part truly cannot fit one short session, the walkthrough says which and why; it goes to **E6a** (zone moves, beside blinks), and E6a then gets a walkthrough for that part. No other slice.

## Pass bar
Gate 1 (suite and 1,000 fuzz) green, gate 2 builds with 0 warnings, capabilities diff stated (expected none). The fuzz digest equals 0.3.43's unless a fuzz game meets two non-damage replacements at once; if it changes, name the games and why.
