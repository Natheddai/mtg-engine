# Card-compiler contract — MTG engine 0.2.17 / Card DSL 0.5

This folder is the whole interface between the engine and the card compiler.
The compiler vendors a copy, pinned by engine version, and never edits it. The
engine never reads compiler code.

Source of truth for **shape**: `card-dsl.v0.5.json` (JSON Schema, draft
2020-12; `additionalProperties: false` everywhere, so typos fail loudly).
Source of truth for **what the engine runs**: `capabilities.json`, the output
of the engine's `capabilities` command (generated from the loader's dispatch
tables, `DslVocabulary`; never hand-edited — invariant I12).

## Files

- `capabilities.json` — engine version, DSL version, Comprehensive Rules pin,
  and every implemented node/value. Emit only values listed as implemented.
  Lists ending in `DefinedNotImplemented` are schema-valid but load as
  unsupported.
- `card-dsl.v0.1.json` … `card-dsl.v0.5.json` — every schema version. Older
  files keep loading (see rule 1).
- `schema-diff-v01-v02.json`, `-v02-v03`, `-v03-v04`, `-v04-v05` — the engine's
  machine `schema-diff` output for each step (all `versionOk: true`, all MINOR,
  0 breaking). Regenerated at 0.2.17 and semantically identical to the 0.2.16
  copies.
- `card-dsl-v0.1-spec.md` — versioning + loader contract (schema wins on shape,
  spec wins on process). `card-dsl-v0.2-diff.md` — the v0.1→v0.2 design note.
- `cards.json` — the engine's 40-card test set (DSL 0.1, all Supported). Copy
  their shapes. `anthem_bearer` still spells the legacy `pump`; it loads as
  `modifyPT`.
- `examples/` — 30 single-card or small-set files, each with its own
  `schemaVersion`. **All 30 pass `check-card` on engine 0.2.17.** Grouped:
  - basics (0.1): `plains` (land mana ability), `murder` (kill), `divination`
    (draw), `rune_mare` (ETB trigger), `burn` (eachOpponent damage), `edict`
    (eachOpponent life loss)
  - 0.2 vocabulary: `wrath` (destroyAll), `fireball` (targetAny),
    `fiercecub` (interveningIf controlsCommander)
  - durations/layers (0.2): `ephemeral_anthem`, `moonlit_anthem`,
    `lingering_anthem`, `humility_hound`, `rancor_pup`, `moonbound_seraph`
  - replacement (0.2): `fog_shield` (damage→preventDamage), `rest_peace`
    (dies→moveZone exile), `hush_draw` (draw→skip), `reflection_draw`
    (draw→draw), `faithmender_gain` (lifeGain→gainLife flat), `spell_fog`
    (spell-position shield, untilEndOfTurn)
  - 0.3: `faithmender_double` (lifeGain→gainLife `mode: double`)
  - 0.4: `peace_watch`, `tangle_fog` (`damageScope: combat`, permanent and
    spell position)
  - 0.5: `pain_scholar` (damage→draw), `hoarder_loot` (draw→createToken,
    Hullbreacher shape)
  - copy (0.2): `clone_beast` (Clone enter-as-copy), `token_copy` (token that
    enters as a copy), `twincast_spell` (`newTargets: same`), `twincast_choose`
    (`newTargets: choose`)

## Rules the compiler must obey

1. **Version.** Every file (set or single card) declares `schemaVersion`. The
   engine loads a file iff MAJOR = 0 and MINOR ≤ 5 (patch ignored); otherwise
   the whole file is rejected. Declare the lowest version whose schema has
   every field the card uses (e.g. `mode` needs 0.3, `damageScope` 0.4,
   `createToken` as an instead node 0.5).
2. **Closed vocabularies.** Effect nodes, trigger events/scopes, costs,
   conditions, steps, durations, static effects/targets, spell and effect
   targets, instead nodes, replaced events, damage scopes, keywords: use exactly
   the strings in `capabilities.json`. Anything else, or anything in a
   `…DefinedNotImplemented` list, does **not** crash: the card loads with
   `Supported=false` and a reason, and casting it is rejected with that
   reason. Never rely on silent behaviour.
3. **Engine limits** (loader-enforced; mismatches load as unsupported with a
   reason):
   - **Spells:** exactly 1 effect. Spell `targets` must agree with the effect's
     `target` (strict pairing, no inference): `destroyAll` = `targets: none` +
     `target: eachCreature`; `damage` = `targetCreature`/`targetAny` (same in
     both places), `targetPlayer`/`targetOpponent` (matching), or a fixed set
     with `targets: none`; `loseLife` = `targetPlayer`/`targetOpponent`
     (matching) or a fixed set; `createToken` = fixed player set with
     `targets: none`, `count` ≥ 1 (default 1), creature token object;
     `addCounters` = `kind: p1p1` on `targetCreature` (poison unsupported);
     `moveZone` moves `targetCreature` to hand / graveyard / exile /
     libraryTop / libraryBottom / battlefield; `copyPermanent` on
     `targetCreature` (creature spell = Clone enter-as-copy; non-creature spell
     = a token that enters as a copy; optional `except` keywords/types and
     p1p1 `plusCounters`); `copySpell` = `targets: targetSpell` + effect on
     `targetSpell` with `newTargets` `same` (default) or `choose` (CR 707.10b).
   - **`targetAny`** = battlefield creatures + players (no planeswalker kind
     yet). Hexproof and ward protect permanents only.
   - **Triggers:** exactly 1 effect; trigger effect nodes are
     `damage`/`draw`/`gainLife`/`loseLife`; `draw`/`gainLife` to `you` only;
     `damage`/`loseLife` to fixed sets (`you`/`eachOpponent`/`eachPlayer`), no
     targeting off the stack. Self-scoped events (`entersBattlefield`, `dies`,
     `leavesBattlefield`, `attacks`, `dealsDamage`) require `scope: self`.
     `interveningIf: {condition: controlsCommander}` (no `permanent` key)
     gates queue, place and resolve.
   - **Activated:** exactly one cost, `tap`, and exactly one effect,
     `addMana` (land mana abilities).
   - **Statics:** the 9 layer nodes (`setController` L2, `changeTypes` L4,
     `changeColors` L5, `grantKeyword`/`removeKeyword`/`removeAllAbilities` L6,
     `definePT` 7a, `setPT` 7b, `modifyPT` 7c) on `otherCreaturesYouControl` /
     `creaturesYouControl` / `eachCreature`, with durations `indefinite` /
     `untilEndOfTurn` / `whileSourceRemains` / `asLongAs` (`asLongAs` requires
     `while`: `controls`+`permanent` or `controlsCommander`). Each node takes
     exactly its own params. `you`/`enchantedCreature` targets are unsupported
     (auras need attachment).
   - **Replacements** (`kind: replacement`, `replaces` + `instead` +
     `duration`): every instead node in the manifest is implemented, but only
     in these pairings — every other combination is a named rejection:

     | `instead.node` | pairs with `replaces.event` | params |
     |---|---|---|
     | `skip` | any of the six events | none |
     | `moveZone` | `dies`, `zoneChange` | `destination` |
     | `preventDamage` | `damage` | `amount` ≥ 1 + fixed `target` (`you`/`self`/`eachCreature`/`eachOpponent`/`eachPlayer`) |
     | `draw` | `draw`, `damage` | `amount` ≥ 1 (no `mode`; draw doubling is not implemented) |
     | `gainLife` | `lifeGain` | `amount` ≥ 1, **or** `mode: double` with no `amount` |
     | `gainLife` | `damage` | `amount` ≥ 1 only (no `mode`) |
     | `createToken` | `draw`, `damage` | `amount` ≥ 1 + nested `token` object |

     Cross-kind edges (`damage`→draw/gainLife/token, `draw`→token) give the
     substitute to the entry's **controller**, read the already-reduced amount
     (CR 616.1c), and do nothing on a zero remainder. `replaces.damageScope`
     (`all` default, `combat`) is valid on `damage` only. Chosen-target
     instead targets (`targetPlayer`, `targetCreature`, …) load unsupported.
     At spell position (instants/sorceries) `whileSourceRemains` is rejected;
     use `untilEndOfTurn`. Multiple applicable replacements are ordered by the
     affected player (`replacementOrdering: interactive-616.1`).
   - **Multi-face and modal:** `layout` other than `normal`, any `faces`, or
     any `modes` loads unsupported (adventure / split / dfc / mdfc / modal
     spells are not implemented).
4. **Identity.** Every card needs a unique engine-local `id` and a stable
   `oracleId`; creatures need `power`/`toughness`; `text` is informational.
5. **No per-card code.** Bespoke behaviour is allowed only as a named engine
   primitive already in the schema. If the effect you want is not an
   implemented node, leave the card unsupported or ask for a schema MINOR bump.
6. **Verify with the engine.** `check-card mycard.json` → exit 0 pass / 2
   unsupported (+reason) / 1 fail. It smoke-casts or triggers the card in a
   scripted game; a card may carry a test-only `expect` block. `describe
   mycard.json` renders deterministic plain English for diffing against oracle
   text.

Engine 0.2.17 / DSL 0.5 / Comprehensive Rules 2025-11-07. Manifest delta from
0.2.16: the `engine` string only.
