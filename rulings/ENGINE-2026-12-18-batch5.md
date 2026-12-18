# Engine ruling — E5b, card batch 5: amounts and "if you do" (milestone 3)

**Split 2026-12-18 (user, Second Opinion):** this is now **E5b**, the card batch. O-26's rest and the test switch moved to **E5a** (`ENGINE-2026-12-18-batch5a.md`), which merges first; E5b branches from E5a's merge. The O-26 bullet and the W1 ride-along below are E5a's, not E5b's.

Date: 2026-12-18 · No model named (Duet, START §10 rule 1). Walkthrough first: computed amounts change the DSL schema, and the 616.1 order below is replacement work (START §10.1). Plan: `notes/milestone-3-plan.md`, row E5. A fresh engine thread on a fresh branch from `origin/main` (0.3.43, `238e278`).

**In plain terms:** teach the engine amounts that are worked out during the game ("X", "that much", "one for each"), "if you do" and "if you don't", triggers that do several things, and statics that count or name a subtype. It also brings in The Reaver Cleaver and the three cards C4 held back.

## Process
1. **First commit**, verbatim from `mtg-reviewer` `main`: this ruling into `rulings/`.
2. **Step 1, the written walkthrough** (docs only): `docs/walkthroughs/2026-12-18-batch5.md`. Push it, open the PR, **stop** for the reviewer's go-ahead. No engine code before it.
3. **Step 2, the build**, on the same branch after the go-ahead; then `HANDOFF.md` (its own budgets), report, `CHANGELOG`, `DECISIONS` for anything architectural, contract pack and `dist/` from the merged code. Stop for one build review. Never merge your own PR.
4. Skills by the Start doc only. Long runs (suite, 1,000 fuzz) run unattended: start them, check once when done, no polling. Run gate 1 and the gate-2 build locally before every push. If CI fails on several pushes in a row, stop, write down what's left in `HANDOFF.md`, and say so: the work goes on in a fresh session.

## The cards (about 32, plus The Reaver Cleaver)
The cards whose only engine gaps are `variable-amounts`, `may-and-if-you-do`, `multi-effect`, `static-counted` or `static-subtype-or-filter` in the compiler's `output/v06/blocker-triage.json` (compiler `main`; after C4 merges, its merge). The walkthrough lists them by name with their gap, and names any it leaves for a later batch and why. Plus **The Reaver Cleaver** (moved from E4) and the Vrondiss loop pieces **Scourge of Valkas** and **Dragon Tempest** if they are not already in that list. Work from the Oracle text in `relay/oracle/` and the CR in `docs/cr/`; every rules question goes to `INTERPRETATIONS.md` with its source, never from memory.

## What the walkthrough must cover
- **Computed amounts (O-27):** X from the cost (107.3), "that much"/"that many" from the event that caused it (603.7c style look-back), "for each" counts read on resolution (608.2h). One DSL shape for all three, its schema version bump (I13), and when each is locked in.
- **"If you do" / "if you don't" (O-31, 608.2c–d):** the optional part is a decision; the dependent part reads whether it happened. Multi-effect triggers resolve in printed order (608.2c).
- **Counted and subtype statics:** layer 7c counts recomputed on each read (I10), subtype filters read through the characteristics view (I21).
- **O-26:** done in E5a, not here.
- **The Vrondiss loop test** (ROADMAP milestone 3 note): Scourge of Valkas plus Dragon Tempest run a long optional trigger chain inside the fuzz time budget, and the game ends cleanly when players die.
- Every touched invariant, by heading (I6, I10, I11, I13, I18, I21 at least), and the cost on the 1,000-game fuzz.

## Ride along
- **C4's three held-back cards** (`COMPILER-2026-12-18-8fb1bb1-review.md`), each with a test: add `colors` to `amountSource.fields` if the loader reads it (Torbran); the checker probe for a watcher `dealsDamage` with `amountAtLeast` must deal enough damage (Dragonborn Champion); the bushido probe must not attack with a defender creature (Opal-Eye). Also an `addDamage` smoke probe, and `ManifestOracle.cs` reads `manaPatternPhyrexian`.
- From E5a's review (`ENGINE-2026-12-18-4d709c7-review.md`): the `ci` push run times out at the 45-minute `timeout-minutes` while the PR run passes in about 34 minutes; raise the test job's timeout to 75 minutes (no other CI change). Give D79's limits (entry-capable moves and 903.9b events keep one pass; nested step order not staged) an O-n in HANDOFF.
- From E4's review: re-fetch Norn's Annex's ruling page for INT-40 if reachable (else say so); the checker has no Reliquary Tower check, so add one.

## Tests and pass bar
Every scenario test calls `ValidateState` and checks replay-from-log equality; a both-orders test for every 616.1 meeting; ablations failing for each new amount kind, "if you do", and the re-check. Gate 1 (suite and 1,000 fuzz) green, gate 2 builds with 0 warnings, capabilities diff stated, schema-diff passes. With the new cards switched off, the 1,000-game fuzz digest equals 0.3.43's.

## Report
Usual template. Magic scenarios with the engine's actual results, e.g. "Scourge of Valkas and Dragon Tempest out, a Dragon enters: each Dragon you control deals damage equal to the number of Dragons, and the chain stops when an opponent dies." Which cards moved and why. Engine findings for C5 and Play in their own section.
