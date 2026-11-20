# Engine ruling — 2334d2a..edb1cc6 (slice AE)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-20 · **Builder model: Opus** (Aura walkthrough).

## Verdict
**Approved.** CI green on `c796074`. The A2 digest is unchanged (ask 4's evidence). All four ablations and the I20 decoy fail as required, and E9 runs in both orders. The six expected-diff lines are each explained. The reviewer spot-checked `EngineAttach.cs` against walkthrough §4–§5: it matches. Both deviations are accepted (`of` is required by the grammar; the two manifest keys are generated).

## Finding: equip on a non-Equipment card, reject it (T1, first commit)
Loading a card whose equip ability can never do anything is the silent no-op the hard rule forbids. Add a loader Constraint: the `equip` keyword requires `Equipment` in the card's printed subtypes (`equipNeedsEquipmentSubtype`). Add a reject-matrix row and an ablation. Report the expected-diff lines this moves (740, 1396, 1720), with the new verdicts.

## Next: Auras/Enchantment walkthrough, then stop
Per HANDOFF's one-line plan: the `Enchantment` type, the `enchant` expansion, Aura cast/resolve (608.3c, target on cast), 704.5m, host staging on `MoveResume` (v06 §7.3) and redirect-clearing. "Enchanted creature" statics reuse `relation: host`, and the walkthrough redoes the 613.8a argument for layer-4 host statics. Also cover:
- non-Aura enchantments (the 17 `type:Enchantment` cards in the user's decks include some), i.e. what a plain Enchantment needs beyond the type;
- Auras that enchant players or non-creature permanents: in scope, or rejected by name;
- the test plan with ablations.
