# Walkthrough — slice C: the manifest states the engine's real limits (audit #1 part 2)

Status: proposal, docs only. No code. Stop for go-ahead. Base: `main` after the fuzz-findings chain.
Rule being enforced: I12 — the manifest is generated from the tables the loader *consults*, never hand-listed.

## 1. Problem
The compiler cannot see several limits the loader enforces, so it hand-copies them (`engine_check.py`) or emits cards the engine then rejects. Facts in this repo (Dsl.cs):
- Type sets: `typeSet.SetEquals` against `{Creature}`, `{Land}`, `{Instant}`, `{Sorcery}` (~L402). Supertypes: only `Legendary`, `Basic` (~L412). Neither is in the manifest. `Glorious Anthem` (Enchantment) loads unsupported ("type set [Enchantment] not implemented in Phase 2") yet the compiler can still produce it.
- Spell shapes: `TrySpellEffect` (L725) accepts a `(node, target, targets)` triple only through a `switch` with `when` guards. There is no table to read, so nothing can be generated from it.
- `EffectTargets` (L109) is a hand-written array consumed only by the manifest (L277, L323). It lists `targetPermanent`, which no loader path accepts. It is the one key that is *not* generated from a consulted table, which is an I12 gap today.
- Per-position limits are inline literals: `spell|trigger|activated ability needs exactly 1 effect` (L511, L630, L698), `addMana` `you`-only (L650), `ward` single mana cost and one ward ability (L480, L1241–1252), `faces`/`modes` rejected (L519–522), self-scoped trigger events (`SelfScopedTriggerEvents`, L105: a real table, but absent from the manifest).

## 2. Proposed manifest keys (each generated from a table the loader reads)
| key | value | source table (loader consults it) |
|---|---|---|
| `cardTypes` | `[["Creature"],["Land"],["Instant"],["Sorcery"]]` accepted type sets | new `DslVocabulary.TypeSets`; the `SetEquals` chain becomes a lookup in it |
| `supertypes` | `["Basic","Legendary"]` | new `DslVocabulary.Supertypes` replacing the two `if`s |
| `spellTriples` | `[{node,target,targets}, …]` | new `DslVocabulary.SpellTriples`; `TrySpellEffect` first requires membership, then the switch only assigns the effect |
| `effectsPerAbility` | `{spell:1, trigger:1, activated:1}` | new const table read by the three `!= 1` checks |
| `selfScopedTriggerEvents` | existing `SelfScopedTriggerEvents` | already consulted; just emitted |
| `activatedShapes` | `[{cost:"tap", node:"addMana", target:"you"}]` | new table read by the activated-ability parser (cost kinds stay in `costs`) |
| `ward` | `{costKinds:["mana"], maxPerCard:1}` | new table read by `TryWard` and the multi-ward check |
| `unsupportedCardKeys` | `["faces","modes"]` | new table the L519–522 checks iterate (reason text stays the loader's) |
`you`-only draw/gainLife needs no key: it falls out of `spellTriples` (draw and gainLife appear only with target `you`).

## 3. `effectTargets`
Derive it, do not hand-list: the union of target operands over `spellTriples`, the trigger-effect shapes and `activatedShapes`. `targetPermanent` then disappears from the manifest (nothing accepts it). Because the loader paths differ per position, the cleaner shape is per-position (`spellTriples` carries its own targets); I propose keeping `effectTargets` as the derived union for compatibility and marking in COMPILER_README that `spellTriples` is authoritative.

## 4. Making "the table is the dispatch" provable (not a second copy)
Risk: a table next to a `switch` can drift (I12's whole point). Two guards:
1. The loader *consults* the table: a triple not in `SpellTriples` is rejected before the switch runs, so removing a table row removes the capability.
2. Exhaustive grid test: for every `node ∈ DefinedEffectNodes × target ∈ EffectTargets∪{""} × targets ∈ SpellTargets`, synthesize a one-effect spell (params `amount/count:1`, `kind:p1p1`, `destination:graveyard`, a token spec) and assert `Supported ⇔ triple ∈ SpellTriples`. Ablation: delete a `case` (e.g. `damage/targetPlayer`) or a table row; the grid test fails naming the triple.
`Test_Inv12` grows one assertion per new key (key == serialized table), the same pattern as the 0.2.18 keys. Ablation per key: change the table, the manifest, or neither; each mismatch fails.

## 5. Version and contract consequences
- Manifest-only change: DSL schema unchanged (v0.5), so no `schema-diff` and no schema version. Engine becomes **0.2.19**; `contract/capabilities.json` regenerates; `COMPILER_README.md` gets a "keys added in 0.2.19" section; `check-contract.sh` already pins both.
- No game behaviour changes: every loaded card keeps its status. The 30 examples and 40-card set all still load Supported (engine-side expected delta: 0).
- Compiler-side coverage will **drop**: cards it currently emits whose type set is outside the four above (Glorious Anthem and every artifact, enchantment, planeswalker, multi-type permanent, and any supertype beyond Legendary/Basic) were already engine-unsupported; the compiler will now see that in the manifest and stop claiming them as supported. I cannot give the exact count from this repo (I never read compiler code); the compiler's corpus run gives it directly as `status(before) − status(after)`. Equip (43 cards) is unaffected by C and stays the next feature after it.

## 6. Order of work after go-ahead (one commit each, ablation each)
1. `cardTypes` + `supertypes` tables and keys. 2. `spellTriples` (table + grid test). 3. `effectsPerAbility`, `activatedShapes`, `ward`, `unsupportedCardKeys`, `selfScopedTriggerEvents`. 4. Derive `effectTargets`; drop `targetPermanent`. 5. Version 0.2.19 bump, regenerate `contract/capabilities.json`, README section, CHANGELOG, DECISIONS (I12 now covers every key), HANDOFF.

## 7. Open questions for the reviewer
- Keep `effectTargets` as a derived union, or remove it in favour of `spellTriples` plus per-position keys? (Removal is a breaking manifest change for the compiler.)
- Reason strings stay unexported (the compiler's texts are its own; statuses are compared), per the 0.2.18 ruling.
