# Reviewer ruling — engine ac87f6a: Slice A found real bugs

Base SHA: `ac87f6a`. First: commit this file verbatim as `rulings/2026-11-13-ac87f6a-fuzz-findings.md`; report starts with `git log -3 --oneline` + `git status --short`.

## 1. Verdict on Slice A
**Accepted as a harness; correctly not merged.** You stopped at the right place. The audit said "expect the first run to find something": 11 of 1000 games fail. Reach counters are real (≥2-candidate replacement 91, paused resume 91, copy 114, token 219, layer 368), all floors > 0.
- **Keep `slice-a/fuzz-examples` (d43dacd). Don't merge it red and don't delete it** (user: leave that branch alone; only `ci/red-demo` is to be deleted).
- Merge only once green, and only by fixing the engine or **proving** a ValidateState rule wrong. Never by dropping seeds or loosening a check.

## 2. Rulings on your findings
| # | Finding | Ruling |
|---|---|---|
| 1 | `DealEffectDamagePausable` / `EmitDamagePausable` discard `tailConsumed` (`out _`, Engine.cs ~571): the spell-to-graveyard tail runs inside the emission and again after | **Real bug; this is the DamageResume end-to-end test I flagged as owed in 0.2.18.** Commit-path ⇒ **written walkthrough, then stop for go-ahead.** |
| 2 | "Order lists non-blocker" / "Order for unknown attacker" after `PlayerLost` (seeds 397, 745, 849, 765) | Investigate, **no code.** CR 800.4a: when a player leaves, their objects leave the game and are removed from combat. Decide from the rule whether the engine must clear the order lists (bug) or `ValidateState` is too strict. Cite the rule. |
| 3 | "Queued trigger cites missing event" (seed 600) | Same investigation. A trigger queued for an event that is not in the log is a log-integrity (I16/replay) question: say whether the event was removed or never logged. |
| 4 | 100k-event `hoarder_loot` snowball | `LogCap` accepted **for the harness only**. It must not be a silent pass: count capped games, list their seeds in the failure/summary line, and assert the count against a stated bound. Say whether the snowball is a legitimate infinite-token loop under the rules (then fine) or an engine runaway. |

## 3. Walkthrough (docs-only commit `docs/walkthroughs/2026-11-13-damage-resume-tail.md`, then continue to §4)
1. The event sequence for the repro (P1 `pain_scholar`, P0 `fireball`), step by step, showing where the tail runs twice.
2. A list of **every** `out _` / discarded outcome in `Engine.cs` and the Move/Draw/Life/Damage resume shapes; for each, state whether the discard is safe. (If one is wrong, the others may be too.)
3. How the other three resume shapes consume the tail, and the proposed fix in the same style.
4. Findings 2 and 3 with the CR citation and proposed fix.
5. Tests: both orders (616.1), replay equality, `ValidateState`; an **ablation** (revert the fix, the repro seed fails; seed list above as regression seeds).
6. I18 and I19 impact: none, or why.
7. Whether the corrected behaviour changes any existing test expectation (list them).
Then **stop for go-ahead on the code**.

## 4. In the meantime: Slice B (guardrails) from `ENGINE-ruling-audit.md` proceeds on `main` without waiting. It is independent. Gate 2 is build-only there, so CI is now one suite run.

## 5. Report template as before; list each finding with seeds.
