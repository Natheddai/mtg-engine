# Engine ruling — command zone part A (04ed6c9, 0.3.23) → approved; next: part B (903.9b), 0.3.24

Reviewer model: Claude Opus 5.5 · Date: 2026-11-29 · **Builder model: Opus** (commit path: the replacement pass can now stop and ask). Fresh chat. Roadmap: **milestone 1** (Commander basics).

**In plain terms:** part A works. Commanders start in the command zone at 40 life, the tax goes up by 2 each cast, and a commander that dies or is exiled can go back to the command zone. 21 combat damage from one commander now loses the game. Part B is next: a commander about to go to its owner's hand or library, a draw included, can go to the command zone instead. That changes how replacement effects run, so it gets the usual walkthrough tests and ablations. It costs one Opus session. At the end, it publishes a new checker so the compiler can catch up in one step. Nothing is needed from the user.

## Verdict on 04ed6c9
- CI `test` and `lint` success on `04ed6c9`; `lint` on `890e4f7` (report only). Ruling `4a1c595` committed verbatim (byte-compared).
- **Reviewer's own runs:** gate 1 `747 passed, 0 failed`, `RESULT: ALL PASS`, and `CZ-REACH games=200 cmdCast=184 cmdTax=50 ret704_6d=136 cmdDeclined=85 cmdDamage21=3`, identical to the report. **Two ablations, made by editing the code itself** (not the test switches), in a copy: tax added after reductions fails `Test_CZ_Tax_PearlMedallion_1W` (`expected <{1}{W}> actual <{2}{W}>`); the decline flag ignored fails `Test_CZ_704_6d_Declined_NotOfferedAgainUntilItMoves`.
- **Full read of the code diff** (`Engine.cs`, `Events.cs`, `Costs.cs`, `Effects.cs`, `State.cs`, `Objects.cs`, `Decisions.cs`, `DslV06Tables.cs`, the `FuzzTests` checks). It matches the approved design:
  - The tax is added to the base before increases and reductions, in `Costs.SpellTotal` only (903.8, 601.2f), and is locked in with the total.
  - 704.6d asks every offer before the check acts, owners in APNAP order. Answers are recomputed from live state at each resume (I18), and a "no" is a logged fact.
  - The key is stated on combat damage only, from the live source.
  - One reader for "controls a commander" (INT-16, any player's).
  - Every place that builds a new object from an old one was checked: `MoveZone` and `RebuildProposed` carry the key, a draw keeps it (`old with`), and token, token-copy and spell-copy constructions get none.
  - `IsCopy` marks spell copies only, so `ValidateCommanders` doesn't wrongly reject a Clone commander.
- **The compiled Dwarven Mauler played in the engine** (reviewer item from `563b1c0`): your fixture's cost-modifier ability is byte-identical to the compiler's output. With the real `{R}` cost, `Test_CM2_DwarvenMauler_TargetFilter` passes: an equip aimed at Mauler costs `{0}`, and aimed at another creature it pays full price.
- `token` at `effectCount` (compiler finding 1) and the `BLOCK_MAP` row: done as ruled. The deviations are accepted.
- **Finding (yours to fix, part B item 6):** ruling `4a1c595` change 1 asked for a test that a commander **under a copy effect** keeps its key. None was added, and the report doesn't say so. The code looks right: `MoveZone` carries the key into a copy entry.

## Part B: this slice (0.3.24)
Walkthrough §3.2 as approved in `4a1c595`, with its answers:
1. **903.9b** as a replacement candidate the replacement pass synthesises for a commander that would go to its owner's hand or library, from anywhere. The pass can now stop and ask (`CommanderZoneChoiceRequest`, rule `903.9b`). The owner chooses; the controller orders with the other replacements (616.1, Q2).
2. **Draws (Q3):** in the same arm. Declared approximation in DECISIONS: a redirected draw is a replaced draw (121.6), so no "drew a card" fact follows for it.
3. **Q5:** after a "no", re-offer only once a later replacement has changed the event again (declared approximation). Keep your termination bound.
4. **The reserved replacement index 62:** a named constant, and a card that would need that index is rejected by name at load (I15).
5. **Leave cases (d) and (e)** from §6.
6. **The copy-effect test** missing from part A: a commander that entered as a copy of another creature keeps its key; tax, 704.6d and commander damage still follow it.
7. **Tests:** a both-orders test for 616.1 (903.9b with another hand or library replacement, each order); scenario tests with `ValidateState` and replay-from-log equality. Fuzz: the command-zone arm gains `ret903_9b` (add a bounce and a tuck card to its pool). The 1000 games keep their bytes.
8. Retire O-25. HANDOFF: name the next slice "milestone 1 deck features, as ruled".
9. **Last commit: republish the checker** as `dist/engine-checkcard-0.3.24`, as at `9919ea8`, so the reviewer can relay contract + checker 0.3.24 to the compiler in one re-pin (skipping 0.3.23).

Ablations, one line each: no 903.9b candidate on a draw; a "no" re-offered with no change since; the controller (not the owner) answering 903.9b; index 62 colliding silently.

## Report
The usual template, plus 2–3 Magic scenarios. For example: an opponent bounces your commander with an Unsummon effect and you put it in the command zone; it costs {2} more next time. And: a Hinder-style effect would put it on top of your library, and you choose the command zone instead.
