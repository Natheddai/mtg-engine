# Engine ruling — 44d730c..f9de587 (T1, AE fix, Aura walkthrough)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-20 · **Builder model: Sonnet** for §2 (routine); Opus for the E walkthrough after it.

## Verdict
**T1 and `0df8c32` approved.** CI green on `f9de587`. Finding your own AE over-promise and committing the fix before T1 was right. **The Aura walkthrough is sound** (the per-direction 613.8a argument, host re-derived at resume, redirect-clearing, the 303.4f gate), **but Auras are deferred.** The reason is value, not quality: see §1.

## 1. Asks, from the user's decks (reviewer count, compiler oracle data)
18 enchantment cards: **3 Auras** (2 "enchant creature", 1 "enchant basic land you control"), **1 Class** (gated), 1 DFC (Path of Mettle), **13 plain**. Auras would unlock at most 2 cards for an edit to `MoveResume`, `ReplacementEngine` and a new schema version. The next blockers in the ranking are larger: equipped-creature triggers 9, `whenever ~ enters or attacks` 4, Treasure 7, enters-tapped 5.
- Ask 1: answered above.
- Ask 2: no.
- Ask 3: keep AE's two `hostAffected` nodes; add per need.
- Ask 4: the §6 gate is confirmed for when Auras ship.
- Ask 5: v0.9 is fine for the compiler when Auras ship.
- Keep the walkthrough committed as **parked**. Add one line to HANDOFF saying so: reviewed and sound, resume after E.

## 2. This slice (T1): plain Enchantment only
Walkthrough §2 as written: `CardKind.Enchantment`, the permanent arm, the manifest values, the subtype gate (Saga/Class/Room/Case/Role/Background, plus **Aura** rejected by name for now), `spellBodyNotOnEnchantment`, and tests P1/P2 plus the gate ablation. No schema change. Also:
- **Compiler question:** the reference oracle never reads `activatedTargets.attach`, because its slots are `attachment`/`to`, not `target`. Is that intended? Answer in the report. If the table entry is meaningful, say how the oracle should read it.
- Re-vendor the compiler corpus: `tests/golden/oracle_v06_random.jsonl` from mtg-compiler at `8ba2d48`, sha256 `6fd74559…6320b`. Fetching it read-only from that repo at that SHA is allowed for this file only. Regenerate expected-diff and list the changed lines.
Gates, report, push, CI green, stop.

## 3. Next: E walkthrough (trigger scope), then stop
Per HANDOFF's E line, aimed at the ranking: non-self trigger sources through `Selectors`; `relation: host` at `triggerSource` ("whenever equipped creature attacks / deals combat damage to a player"); `whenever ~ enters or attacks`; `LastKnownInfo.Attachments` (AE ask 5); the trigger controller from the source (603.3a, the 301.5d case); batching/"one or more" (603.2c); and the 40 Perchance trigger scenarios (`tests/scenarios/perchance/`) as acceptance tests. Say which of the 40 become loadable.
