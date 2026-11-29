# Engine ruling — db10bd7..b6a7358 (cost modifiers part 2, printed colours) → command zone walkthrough (docs only)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-29 · **Builder model: Opus** (design, commit path). Fresh chat.

**In plain terms:** the cost cards and the colour fix are approved. Next, the engine gets the command zone, as the user chose: commanders start there, you cast them from there with commander tax, they can go back there, and 21 combat damage from one commander loses the game. This slice only writes the design and stops for review. It costs one Opus session. No risk to the code yet. Nothing is needed from the user.

## Verdict on 9919ea8
- CI `test` and `lint` success on `9919ea8`; `lint` on `b6a7358`. Ruling verbatim (the `b8eab00` version).
- In a fresh copy, **two full runs: 725 passed each, fuzz ALL PASS.** No `A2OrderGateTests` failure.
- Reviewer read the `Costs.cs`, `EngineActivated.cs`, `Selectors.cs`, `Effects.cs`, `Engine.cs` diffs and the colour path in `Dsl.cs`/`Cards.cs` (`PrintedColors.Of`; token colours unchanged; the commander mana letters now read `ColorIdentity`). Targets before price; affordability per target. **Approved.**
- Checker 0.3.22: hashes OK. On the compiler's `fb9e670` output: **1404/32643**, nothing gained or lost. Copied to `relay/` with the contract.
- Deviations accepted: no protection tests (there's no protection, so it's queued as a keyword); refusals by name; field names; fuzz seed choice; INT-15.

## Next: the command zone (walkthrough only; stop before code)
The engine has none today. Quote each rule from the CR file and design:
1. **Setup** (903.6, 903.7): each commander starts face up in the command zone; 40 life. Two commanders (D1, partner) each.
2. **Casting** (903.8, 601.2f): a player may cast a commander they own from the command zone, with normal timing. The tax is an **additional cost**: {2} per previous cast of that commander from the command zone. Put it in the slot reserved in `Costs`, so it comes before reductions, and a generic reduction can lower it. Test: Pearl Medallion on a white commander with tax {2}. Count the casts per commander card, not per object, so the count survives zone changes. Two commanders, two counts.
3. **Going back:**
   - 704.6d is a state-based **choice** by the owner: graveyard or exile since the last check.
   - 903.9b is a replacement by the owner: hand or library, "may apply more than once", an exception to 614.5.
   - Say which existing decision type and replacement path each uses (`ReplacementEngine`/`ReplacementOrder`, the SBA module, I11), how it orders with other replacements (616.1, both-orders test), and what the leave paths do with it.
4. **Commander damage** (704.6c, 903.10a): combat damage only, per commander card, across zone changes. Where it's recorded (state, an event: I3/I4), and the SBA.
5. **What a commander is** (903.3, 903.3d): the card, not a copy or a token copy. Existing "controls a commander" readings keep working.
6. **Leaving** (800.4a): the leaver's commanders leave, and their damage records stop mattering. Say what the leave test must reach.
7. **Lists:** new events, decision types and state fields; schema and manifest changes (if any) and the version bump; fuzz reach counters (cast from the command zone, tax > 0, return by 704.6d and by 903.9b, a 21-damage loss); scenario tests with replay.
8. **Out of scope** (say so): deck construction checks (903.5), Brawl (903.12), and cards that refer to the command zone or the tax (later, as data).

Stop after the walkthrough. If anything here doesn't fit the engine's structure, say so in it rather than bending the design.

## Queue note (no work now)
- Protection (702.16) isn't in the engine; it's queued with new keywords.
- The compiler will emit `colors` (colour indicator) at its re-pin to 0.3.22.

## Report
Short: CI line, walkthrough path, open questions for the reviewer (with rule numbers), and 2–3 Magic scenarios the design must get right.
