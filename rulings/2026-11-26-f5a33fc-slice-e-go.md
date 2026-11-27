# Engine ruling — 19f32e5..f5a33fc (slice D) → slice E: tokens cease to exist + Adventure walkthrough

Reviewer model: Claude Opus 5.5 · Date: 2026-11-26 · **Builder model: Opus.**

**In plain terms:** slice D is approved, so Command Tower, Arcane Signet and Treasure work in the engine. While building Treasure, the engine found a real rules bug it already had: a token that leaves the battlefield (a sacrificed Treasure, a dead Soldier token) stays around in the graveyard or exile, when under the rules it should cease to exist. This slice fixes that. Then it plans, without code, the next feature: Adventure cards. Two Dwarves in the decks (Bofur, Reliable Guardian and Glóin the Mighty) are blocked only on that. The slice costs one Opus session. What could go wrong is a "dies" trigger on a token no longer firing; the tests and scenarios cover that. Nothing is needed from the user except the scenario check, and a go-ahead on the walkthrough afterwards.

## Verdict on fa224d1 (slice D)
**Approved.** CI green on `baa422b` and `fa224d1` (`test`, `lint`); `fbe6ca7` shares `fa224d1`'s push (local gates shown); `f5a33fc` is the report (`lint` only). The ruling was committed verbatim. INT-7 is recorded correctly; the reviewer checked its 903.4f quote against the local CR. The published checker in `dist/engine-checkcard-0.3.11/` matches its SHA256SUMS. The reviewer has copied it to `relay/engine-checkcard-0.3.11/`, with the cumulative contract in `relay/engine-contract-0.3.11/`.
**Deviations accepted.** 1: pool-first payment is D29's existing model. 2, 3 (D43 partner setup, additive), 4: fine. 5: covered by E1 below. **Findings:** good catches, especially both own bugs found before commit.

## E1. Tokens outside the battlefield cease to exist (O-19; code)
Read CR 111.7, 111.8 and 704.5d from the local CR (2026-11-06) and cite them.
- **704.5d / 111.7:** a token in any zone other than the battlefield ceases to exist, as a state-based action. Any zone-change triggers it caused trigger **before** it ceases (111.7's note). Lives in the SBA module (I11). It's logged as an event, and replay rebuilds it (I2, I4).
- **111.8:** a token that has left the battlefield can't move to another zone or come back; if it would, it stays where it is. First find whether any shipped effect can move a token twice before SBAs are checked (e.g. exile-and-return, or a move during the same resolution). **If none can:** record a declared approximation in DECISIONS (next ID) and pin it with a test that names the gap. **If one can:** that's an instead-style change to the move path, so write it into the walkthrough below and don't code it.
- **Tests,** each with `ValidateState` + replay equality:
  - a sacrificed Treasure is gone after SBAs (finishing D2's deviation 5);
  - a creature token that dies still triggers a "whenever a creature you control dies" ability, and is then gone;
  - a "leaves the battlefield" trigger on a token resolves using last known information;
  - a token that's bounced or exiled is gone;
  - a nontoken card in the same event is unaffected.
- Ablate the SBA; the Treasure and dies-trigger tests must fail.
- **One pin, no behaviour change (user, 2026-11-26):** if no test already pins it, add one showing that mana in the pool survives priority passes and a spell resolving within a step, and is gone after the step changes (CR 500.4 / 106.4; cite what the local CR says). Name the existing test if there is one.

## E2. Adventure walkthrough (no code; stop after it)
Scope: **Adventurer cards only, CR 716**, aimed at Bofur, Reliable Guardian // Concerted Care and Glóin the Mighty // Easy Pickings. Read 716 in full from the local CR and quote rule numbers. **Out of scope** (later slices): preparation cards (CR 723, Lorehold Archivist; they create copies in exile) and transforming double-faced cards (CR 712, Path of Mettle).
The walkthrough must cover at least:
- how a card's alternative Adventure characteristics are represented (schema shape: a new version, per I13), and which characteristics apply in each zone and on the stack;
- casting as an Adventure: what's on the stack, and what happens on resolution, being countered, or leaving the stack another way;
- the permission to cast the creature later from exile: who has it, and when it ends;
- copies of an Adventure spell, and an Adventure spell moved by another effect;
- every touch on the walkthrough list in CLAUDE.md (instead emissions, decision types, AppendReplaced), each named;
- the tests it will add, including both-orders tests where 616.1 applies;
- which source settles each point. Where the CR is silent, name the official card ruling to fetch, and the reviewer will source it.

## E3. One README clarification (added 2026-11-27, from the compiler's re-pin)
The compiler's local check calls Command Tower unsupported because `activatedShapes` has no `addManaIdentity` entry, while the `v06.*` tables declare it. In `contract/COMPILER_README.md`, state plainly which tables govern which files: that `activatedShapes` and `spellTriples` are pre-0.6 loader tables, and that files stamped 0.6 or later are judged by the `v06.*` tables (or say what is true if that's wrong). Don't hand-edit the manifest (I12); if a table is wrong, fix its generator. The compiler's next slice (R-5) runs your published checker on its deck cards, and any disagreement comes back to you as a finding.

## Report (as ruling 5a5c02b §5)
Per-commit table with ablations; gates; capabilities diff (none expected); deviations; findings; CI link with a line per changed number; the deck line; **Magic scenarios** (2–3) for E1, e.g. "You sacrifice a Treasure. Engine: it's gone; nothing is left in your graveyard." and "Your 1/1 Soldier token dies while you control Blood Artist. Engine: Blood Artist triggers; the token is gone." Then the walkthrough's path.

Push, CI green, stop.
