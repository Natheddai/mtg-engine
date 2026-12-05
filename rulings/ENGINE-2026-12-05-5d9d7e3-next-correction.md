# Engine ruling correction — what comes after multi-type step 2: the combat preview

Date: 2026-12-05 · **Builder model: Opus** (for the slice it schedules: the combat preview walkthrough touches combat damage and prevention, the commit path). No new work for the slice in progress. Roadmap: **milestone 2** (bot v1 and the headless runner; the current milestone's finish line comes first, `ROADMAP.md` "Ordering rule").

**In plain terms:** the multi-type ruling (`ENGINE-2026-12-05-5d9d7e3.md`) ends by saying the next engine slice is two small player additions and that the combat preview "waits on the user's combat answer". That was written before the user's answer arrived. The user had already decided: bot v1 judges combat with the engine's real combat preview, and the preview comes right after multiple card types. This file replaces that ending. It changes nothing in multi-type step 2, which goes on as ruled. Nothing is needed from the user.

## What it corrects
`ENGINE-2026-12-05-5d9d7e3.md`, section "What comes next", second bullet. It is already committed by the engine (rulings are not amended once a builder has them), so this file supersedes that bullet. Commit it verbatim with the next engine slice, before that slice's own ruling.

## The order, as the user decided (2026-12-05)
1. **Now:** multi-type step 2 (0.3.33), as `ENGINE-2026-12-05-5d9d7e3.md` rules. Unchanged.
2. **Next engine slice: the combat preview walkthrough** (`notes/engine-asks-player-surface-1.1.md` ask 3: `PlayerSeat.PreviewCombat`, read-only, on a copy of the state through the real combat-damage path, never logged, never showing hidden information). It is a written walkthrough (T2), its own ruling. Asks 1 and 2 (the mana-ability flag, CR 605.1a; target counts, CR 601.2c) are small and additive and may ride in the same `PlayerApi` 1.1.0 cut when the build is ruled.
3. Then the preview's build, the relay to Play (`engine-player-<version>`), and bot v1's build (Play), which waits for it.
4. Milestone-3 card work resumes after that: R-7, protection, Auras, amounts, as set in `ENGINE-2026-12-05-dc1d3cf.md`. The compiler's re-pin to 0.3.33 runs beside it (the compiler's own builder).

**No longer true:** "The combat preview (ask 3) waits on the user's combat answer." The user answered: wait for an engine combat preview rather than an estimate.

## One wording fix for ask 1 (Second Opinion audit, finding 9)
Ask 1's shape names three of CR 605.1a's four conditions and leaves out "its cost and effect don't move any card to or from a library" (605.1a, read in `docs/cr/MagicCompRules_20261106.txt`). The flag must be exactly the engine's own 605.1a test (`IsManaAbility`), whatever clauses that test checks; if the engine's test omits the library clause, report it as a finding. The note is corrected to say so.
