# Engine ruling — triggered targets + attach (69f3851, 0.3.28) and "you may" (348cdd9, 0.3.29) → approved; next: dice (Vrondiss) + the walkthrough for Frodo's prevention (milestone 1, slice 5)

Reviewer model: Claude Opus 5.5 · Date: 2026-12-03 · **Builder model: Opus** (a new random event that must be logged, and a walkthrough on the replacement path). Fresh chat. Roadmap: **milestone 1**, "What's left of milestone 1": Vrondiss's dice (item 3) and Frodo's prevention (item 4).

**In plain terms:** Frodo's attach and both "you may" abilities work. Vrondiss and Frodo load and play out either way. Each needs one more piece:
- **Vrondiss** reacts whenever you roll dice, so this slice adds dice.
- **Frodo** can't be damaged during your turn. That runs through replacement effects, which always get a written plan first, so the slice ends with that plan and stops.

It costs one Opus session. Nothing is needed from the user.

## Verdict on 0.3.28 and 0.3.29
- CI `test` and `lint` success on `69f3851` (code tree `943c1e8`), `ad23744` and `348cdd9` (code tree `824e22e`); `lint` on both report commits. Ruling `55a36c4` committed verbatim (byte-compared).
- **T2 read**:
  - 4a: `PlaceInOrder`/`PlaceOneTrigger`, `TriggerTargetMatches`, the 608.2b recheck, triggered `ResolveAttach`. 603.3b order first, then 603.3d per trigger: none means dropped and logged, one is taken without a question, several pause on `AbilityTargetsRequest` with a trigger id.
  - 4b: `AskTriggerOptional` after the 608.2b recheck, `RunAbilityEffects` with `ifYouDid` reading the last answer, the leave rows.

  Both match the approved walkthrough with its changes.
- **Code-level ablations** in a copy (targeted tests only):
  - the trigger's "you may" question removed fails both `Test_YM_` trigger tests ("asked once … (603.5)");
  - a choice among several targets turned into taking the first fails all three `Test_TG_` tests.
- The 1000-game digest: kept in 0.3.28 (after your own fix of finding 4). Changed in 0.3.29 for exactly the 125 games that now carry the "you may" cards. That analysis is the right evidence.
- Checker 0.3.29: `sha256sum -c` passes. **Araba Mothrider now passes** (reviewer run). Relayed with the contract; 0.3.28 was not relayed separately, and 0.3.26 is removed.
- **Deviations accepted:**
  - 4a-1: the Equipment-creature test waits on multi-type cards (O-30), and your correction to §B3's wording is right.
  - 4a-2: the `implements` key instead of a constraint.
  - **4b-1: triggers still run one effect (O-31).** Acceptable for milestone 1. It's the next thing to fix when a deck card needs "if you do" in a trigger.
  - 4b-2: no "you may" in spells.
- **Note for later (no work now):** `TriggerTargetMatches` is a second target-legality path beside the spell and activated one. It's safe only because trigger targets load with `controller: you` alone (hexproof and ward can't apply; line ~1958). When a trigger can target an opponent's permanent, it must share the hexproof/ward/legality code. Add that to the O-30 entry or a new O-item, so it isn't forgotten.
- Finding 4 of 0.3.28 (a pushed commit that changed fuzz bytes, then fixed): state the digest **before** pushing a code commit, every time.

## This slice (0.3.30, schema v0.23)
1. **Rolling dice (706).** An effect node "roll a dN" (706.1), and "roll N dN".
   - The result comes from the game's seeded random stream and is **logged as a fact** (I8, like a shuffle result), so replay reads it from the log.
   - The natural result is the logged value; no modifiers yet (706.2).
   - Results tables and result-dependent effects (706.3) are an open item, unless the builder finds them cheap.
2. **"Whenever you roll one or more dice"** as a trigger event: once per roll instruction, however many dice it rolls ("one or more"). Planar dice don't exist here.
3. **Vrondiss end to end:** "Whenever you roll one or more dice, you may have Vrondiss deal 1 damage to itself", with "you may" (0.3.29). Dealing damage to itself must trigger its enrage (0.3.26), so test the chain: roll → optional damage to itself → enrage → optional Dragon Spirit.
4. **The fuzz:** a roll card in the pool, if that keeps the 1000 games' bytes for the games without it. State the digest either way, before pushing.
5. **Walkthrough, last, docs only, then stop:** Frodo's "During your turn, prevent all damage that would be dealt to Frodo".
   - Is it a replacement-style prevention (615.1a, the existing `preventDamage` instead node on damage) with a turn condition, or a static?
   - Where does the condition "during your turn" live, so it's general (any replacement or static ability with a turn condition)?
   - What does 615.6 mean here?
   - Which modules change (I11), and what's the version impact?

**Tests:** a roll is logged and replays equal; two rolls in one instruction trigger Vrondiss once; Vrondiss's chain with yes and no answers; `ValidateState` and replay equality; per-commit ablations. Schema v0.23 + schema-diff + `COMPILER_README.md`. Last code commit: republish the checker as `dist/engine-checkcard-0.3.30`. Then the walkthrough, then the report.

## Report
The usual template, plus 2–3 Magic scenarios. For example: you roll a d20, Vrondiss deals 1 damage to itself, its enrage triggers, and you get a 5/4 Dragon Spirit.
