# Engine ruling — addendum to card batch 3: double strike with first strike (510.4), and checker item K5 (Chromatic Star)

Date: 2026-12-12 · Builder model: **Opus** (the batch 3 builder, same PR) · Reviewer model: Opus · Roadmap: milestone 3 (decks play correctly); found in the user's playtest (2026-12-12). **Goes into card batch 3 on engine PR 13** (branch `claude/project-thread-phchf9`), next to `ENGINE-2026-12-12-72e517c-batch3.md` and its walkthrough ruling `ENGINE-2026-12-12-41a321a.md`.

**In plain terms:** a creature with both double strike and first strike hits only once. The user's Frodo, with Maul of the Skyclaves (which gives first strike) and double strike, dealt 6 instead of 12. Double strike alone works. The rules say a double striker always deals damage in both combat damage steps, whatever else it has. The fix is in the engine's combat code, in the batch now being built, with tests for every case the rules spell out. Nothing is needed from you.

## What was checked (engine `72e517c`; PR 13's head `41a321a` changes no code yet)
- `Engine.DealsThisStep` (~2610): the first step deals for first strike or double strike (right); the second step deals for every creature **without first strike**, so a creature with both is left out. That is the bug.
- CR 510.4 (also 702.4b, 702.7b), level 1, vendored `MagicCompRules_20261106.txt`: the second step's damage dealers are "the remaining attackers and blockers that had neither first strike nor double strike as the first combat damage step began, as well as the remaining attackers and blockers that currently have double strike." 702.4c: removing double strike during the first step stops the second hit. 702.4d: giving double strike after the first step to a first striker that already dealt damage lets it deal again. 702.7c: gaining first strike after the first step doesn't stop a creature that had neither from dealing in the second step; losing first strike after dealing in the first doesn't let it deal again (unless it has double strike).
- Today the second step reads the creature's current first strike, so 702.7c's two cases are also wrong (no deck card reaches them yet, but the rule is one rule).
- Batch 3's walkthrough touches no combat damage code (it reads first/double strike only in a "doesn't have" condition), so the two don't collide.

## The fix (in batch 3: 0.3.38, no PlayerApi or DSL change)
1. As the first combat damage step begins (510.4), record in the combat state which attackers and blockers had first strike or double strike (a field on the combat record, immutable state, I2; written by an event or derived from logged facts so replay matches, I4 and P4 on the Play side).
2. The second step's dealers: the remaining attackers and blockers **not** in that record, plus the remaining ones that **currently have double strike**. Nothing else changes (the skip rule for the first step, 510.4's "remaining", removal from combat).
3. Keywords are read from the characteristics view, as now (granted by Equipment or effects, I21).
4. Name the change in CHANGELOG; a DECISIONS entry only if the recorded set is new architecture (the builder says which).

## Tests (each calls `FuzzTests.ValidateState` and checks replay from the log; ablations shown failing, one line each)
- A creature with double strike that gets first strike from an Equipment (the Maul shape) deals damage twice, unblocked and blocked.
- Double strike alone deals twice; first strike alone deals once (regression).
- 702.4c: double strike removed during the first step (between the steps, at priority) → no second hit.
- 702.4d: double strike given after the first step to a first striker that dealt damage → it deals again.
- 702.7c, both halves: a creature with neither gains first strike between the steps → it still deals in the second step; a first striker without double strike loses first strike between the steps → it doesn't deal again.
- A test card may be defined in the test where no deck card grants or removes a keyword at instant speed.

## Checker item K5 (added 2026-12-12 from compiler review `COMPILER-2026-12-12-05d35bd-review.md`, before any builder committed this file)
The 0.3.37 `check-card` smoke gets stuck ("ResolveAll stuck on ManaChoiceRequest") on Chromatic Star ("{1}, {T}, Sacrifice this artifact: Add one mana of any color." and "When this artifact is put into a graveyard from the battlefield, draw a card."), while Lotus Petal, Manalith and Celestial Prism (the same any-colour `addMana`) pass. Find why the smoke leaves that request unanswered (likely the sacrifice cost's graveyard trigger meeting the colour choice), fix it with batch 3's other checker fixes, and add Chromatic Star as a checker test that passes. Not a deck card; one corpus card today.

## Process
- Commit this file verbatim to `rulings/` on PR 13 before the build commits (after the walkthrough ruling's copy if that is already there). If the build is already pushed when this arrives, add the fix as further commits on the same PR before the batch review; still one batch review (START §3).
- The batch report lists it under its own heading with the tests and ablations.

## How it reaches the play screen
Play runs a relayed engine binary. The Play re-pin to 0.3.37 (`PLAY-2026-12-12-repin-0.3.37.md`) does **not** carry this fix. It reaches the screen with the first Play re-pin past 0.3.38 (REVIEWER_STATUS Next, Play item (d)), which also needs answers for batch 3's new PlayerApi 1.2.0 requests.
