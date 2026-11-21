# Engine ruling — d0411f3..665a829 (slice E1)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-21 · **Builder model: Opus** (E2 addendum is design).

## Verdict
**Approved.** CI green on `665a829` and `fae99ab`. All 14 scenarios run as games, the three I22 ablations fail on the right scenario, the both-orders test is inside a destroyAll, and the oracle `unimplementedSubtypes` fix has its failing-old-line evidence. Deviations 1–4 accepted (deviation 4 is the correct 603.10a reading, consistent with INT-4).

## Findings: two to fix, first thing in the next slice (T1 commits before the addendum)
1. **Watcher "you control" must use the derived controller, not the stored one.** Not an approximation to keep: a `gainControl` effect is a layer-2 entry, so the stored and derived controllers differ in ordinary play. A creature you stole dies → "whenever a creature you control dies" must trigger for the thief (603.10a looks back at S0's derived view; 603.3a/INT-2 for the watcher's own controller). Build the mover's view from S0's layers (leaves) or the after-state (enters), as for types. Test: steal with `gainControl`, the creature dies, the thief's watcher triggers and the owner's doesn't. Ablation: the stored controller. Remove the DECISIONS approximation.
2. **`ResolveAll` leaving triggers queued: audit it.** Make the helper settle (resolve until the stack and the queue are empty) and run the suite. List every test whose result changes. For each, say whether the old expectation was wrong or the test relied on not settling, and fix the expectation or name the helper variant explicitly. Under-counted triggers in existing tests are exactly the "invisible in prose" kind of bug.

## Ask 1: E2 addendum, confirmed
Attacks, combat damage to a player (first-strike and regular steps as two events, INT-4), "whenever equipped creature attacks / deals combat damage to a player" (`relation: host` at `triggerSource`, 301.5d controller), and the declare-attackers grouping (the DECISIONS approximation; say whether the CR settles it). Then stop.
