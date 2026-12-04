# Engine ruling — dice + Vrondiss (0.3.30, 767b7d2) → approved; Frodo prevention walkthrough → approved with changes; next: build it (0.3.31)

Reviewer model: Claude Opus 5.5 · Date: 2026-12-04 · **Builder model: Opus** (replacement-path code: `ReplacementEngine`, `GateHolds`, the preventDamage arm). Fresh chat. Roadmap: **milestone 1**, "What's left of milestone 1" item 4 (Frodo, slice 4: prevention during your turn).

**In plain terms:** dice work, and Vrondiss now works from start to finish in the engine. Frodo's plan is approved with three changes. The main one: the engine has a known rules mistake for permanents that say "prevent 1 of that damage" (they wear out like a one-time shield, but a permanent's ability should keep working on every hit). Frodo's fix sits in the same code, so this slice fixes both with one rule. It also closes a gap where a delayed "you may" or search was quietly skipped, and tidies the docs and the checker folder. After this, Frodo is done in the engine, and the next engine step is the four-deck test game. It costs one Opus session. Nothing is needed from the user.

## Verdict on 0.3.30 (`22de4b3..e720ce8`)
- CI `test` and `lint` success on `767b7d2` (code tree = `aeb63a9`: the commit adds only `dist/` and `HANDOFF.md`) and on `e720ce8`. Ruling `348cdd9` committed verbatim (byte-compared).
- **T2 read:** `EngineDice.cs` (`RollDiceNow`, `DetectRollTriggers`), `DiceRolledEvent` and its apply (restores the RNG state only; replay never draws: I4, I8), the triggered roll through `RunAbilityEffects`, the triggered damage to itself through `DealEffectDamagePausable` with the 400.7 check (a source that left deals nothing), the loader arms and `TriggerShapesSince`. Matches the ruling.
- **Code-level ablations** in a copy (targeted `Test_DX_` only):
  - one trigger per die (the loop bound changed in the code, not the test flag) fails `Test_DX_OneOrMoreDice_TriggerOnce_ScopeYou` ("expected <1> actual <2>");
  - `DiceRolledEvent` apply made a no-op fails `Test_DX_Roll_IsOneLoggedFact_AndReplays` (the stream's new state).
- Digest stated before push, 125 games changed (seed % 8 == 6), the rest byte-identical: right.
- Checker 0.3.30: `sha256sum -c` passes; relayed with the full contract to `relay/engine-contract-0.3.30/` and `relay/engine-checkcard-0.3.30/`. 0.3.27 removed; 0.3.29 kept (the compiler's current pin).
- **Deviations accepted:** one code commit; a triggered roll rides the `Pump` slot (O-32 records it; that slot now carries two kinds, so the next kind that needs a carrier gets its own field).
- **Model:** the commit trailers show 0.3.30 and the walkthrough were made on Sonnet, not the Opus the ruling named. The approval rests on the artifacts (CI, the reviewer's code read and two ablations, a full read of the walkthrough), not on the model. This slice is replacement-path code: **Opus**.
- **Second Opinion audit of `e720ce8`** (relayed by the user): every finding below was checked against the code by the reviewer and is adopted.

## The walkthrough (`docs/walkthroughs/2026-12-04-prevent-all.md`): approved with these changes
CR text checked against `docs/cr/MagicCompRules_20261106.txt` (615.1, 615.1a, 615.6, 615.7, 615.10, 615.12, 611.3a–b, 120.8, 702.2b, 702.15b).

1. **Question 1 — 615.10, in this slice, as the one rule; whether it wears out depends on where it came from.** A prevention from a **static ability** (any replacement ability of a permanent, whatever its `duration`, `indefinite` included) never wears out: it prevents up to its amount **in each applicable damage event, separately** (615.10). A prevention **created by a spell or ability resolving** keeps the shield behaviour (615.7: counted down, retired at 0). "All" is then just the amount word of the same rule, not a separate special case. Today a static "prevent 1 of that damage" counts down like a shield: that is a level-1 wrong result on cards the engine calls supported, and it is in the same arm you are changing. Before you change it:
   - list in the report every test and contract example that pins the old static count-down, with its new expected result. Known so far: `Test_Replacement_FogPartialExhaust` and `contract/examples-v06/fog_shield.json` / `peace_watch.json` (both `duration: indefinite` on a permanent); `Effects.cs` ~1230 is the arm;
   - state the 1000-game digest before pushing, as always;
   - CHANGELOG + DECISIONS entry (it changes behaviour for existing v0.23 files with no schema change; I13 is about the schema, so no version bump is needed for that part).
2. **Question 2 — statics gate:** replacements only, as you recommend. Record "the shared condition gate for statics (`staticGate`)" as an open item.
3. **Question 3 — 615.12** stays out. Open item; no deck card needs it.
4. **Fix magic scenario 3.** On your turn an opponent's creature can't attack. Write it as: Frodo attacks on your turn and a lifelink creature blocks it — the damage to Frodo is prevented and the blocker's controller gains no life; then the same board on the opponent's turn (Frodo blocks), where the gate is false, damage is dealt and lifelink gains.
5. **Zero-amount events (120.8, 615.6).** Keeping the committed zero-amount event is fine only if every consumer treats 0 as "no damage dealt". Pin each one with a test: "is dealt damage" and "deals damage" triggers (Vrondiss's enrage, the Dragon Spirit's sacrifice trigger), lifelink (702.15b), deathtouch (702.2b), marked damage, and **commander damage (903.10a)**: a commander's combat damage to a player that a prevention stops must not add to the tally (not Frodo's case, but the same zero-amount event).
6. The gate: `whose: you` read through the derived controller (I23) at the time the event would happen (615.1). Approved as written, with the control-change test.

## Also in this slice
- **Delayed triggers drop "you may" and search (bug, Second Opinion finding 1, reviewer-verified).** `DelayedTrigger` has no `Optional` or `Search` field and `FireDueDelayed` passes neither, but the loader accepts `delayUntil` with `optional` and with `search` (the `search` arm in `TryTrigger` has no `delayed` check). At fire, the question is never asked and the search does nothing, with no message. Smallest fix, this slice: named `Unimplemented` rejections for `delayUntil` + `optional` and `delayUntil` + `search`, as `createToken`/`attach`/`sacrifice`/`pump`/`rollDice` already have; a test each, and an ablation. Carrying both through a delayed trigger is an open item.
- **Deathtouch citation:** the code cites 704.5g for deathtouch; it is **704.5h**. Fix the comments (`Engine.cs` ~3074–3082, `Objects.cs` line 31). Also an open item, no code now (SBA is commit path): 704.5h counts deathtouch damage dealt "since the last time state-based actions were checked", but `DeathtouchDamage` stays set until damage is removed at cleanup.
- **`HANDOFF.md` is stale** (it still describes the 0.3.29 slice under "This slice touched", says three decklists and none compiles, and calls the `optional` slot queued, though 0.3.29 built it). Bring it to the 0.3.31 state.
- **`dist/` holds 17 checker builds (40 MB).** Keep only the current one in `dist/`, deleting the rest in this slice (the reviewer's `relay/` keeps the pinned and next versions). Never republish a checker under a version number already used.
- No work now: the five public `Test*` hooks on `GameEngine` become internal when the player surface for `mtg-play` is documented and versioned.
- **Checker finding (from the compiler, `9692efe` finding 2):** Force of Savagery and Kongming, Sleeping Dragon fail the checker with "did not enter". Force of Savagery is an 8/0: it enters and dies to 704.5f, so the smoke stage should accept "entered, then left by an SBA". Find Kongming's cause. Fix both in the checker if each is a checker bug; if either is an engine bug, report it and don't fold it in.
- **`COMPILER_README.md`, one line (compiler finding 3):** `triggerShapes.attach` lists the `to` words, while every other node there lists target words.

## Tests and close
The walkthrough's §6 list, with the changes above, plus: a static "prevent 1 of that damage" prevents 1 in each of three events in one turn (615.10); a resolved "prevent the next 3" still counts down (615.7); both orders (616.1) for two preventions on one event. Ablations `GateIgnoresTurn`, `ExhaustsLikeShield`, `WhoseOpponent` and one for 615.10 (static counts down) shown failing in the code. Schema v0.24 + schema-diff + `COMPILER_README.md` section; engine 0.3.31; last code commit republishes the checker as `dist/engine-checkcard-0.3.31`.

## Report
The usual template, 2–3 Magic scenarios (e.g. "On your turn an opponent Shocks Frodo: no damage. On their turn the same Shock kills it."), and the list from change 1.

## Next (for orientation, not this slice)
Slice 6, the four-deck game (`ROADMAP.md`, milestone 1 item 5), once the compiler publishes the decks.
