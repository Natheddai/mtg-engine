# A2 note: `Selectors` replaces `TeamMatches` and the chosen-target checks; v0.1-v0.5 go through lowering

Owed by v0.6 design §8 row A ("a short note when the `Selectors`/`TeamMatches` merge is written"). Holds to §12 (finding 2: I21; finding 5: `LayerOpKey`). Ruling 7cf8241 is the go-ahead.

## 1. Module
`Selectors` (new, `src/MtgEngine/Selectors.cs`) is pure. Its entry point is `Matches(Selector, Candidate, SelectorContext)`.
- `Candidate` = kind (permanent / player / spell) + id + a **characteristics view** (`CharView`: controller, types). The caller computes the view up to what it needs (I21): today's `EntryAppliesTo` already receives the layer-appropriate controller and types, and the target checks pass `DerivedController`/`DerivedTypes`. `Selectors` calls no `EffectHooks.Derived*` and no `LayeredPT` (IL pin with ablation, transitive within the engine assembly).
- `SelectorContext` = source object id + the source's **stored** controller (lowered `controller:"you"` keeps today's semantics; for a spell's targets it is the caster).
- Fields with behaviour in A2: `of`, `mode` (how it is chosen, never a filter), `self`, `types`, `controller`, `other`. Any other field reaching `Matches` throws (I15 class); the loader cannot produce one (`implemented` lists in `V06Tables`).
- `of:"any"` in a `mode:"target"` selector is CR 115.4's "any target": a player, or a permanent that is a creature, planeswalker or battle (the engine has only creatures). Outside target mode `of:"any"` is "any object" (`triggerSource` `each`, not routed in A2).

## 2. Call sites (A2 only)
- **`TeamMatches`** (static entries): `Matches(Shorthand("staticAffected", e.Target), ...)`. `ContinuousEffectEntry` keeps its `Target` word, so **no log shape changes** and old logs replay unchanged; an unknown word matches nothing (as today).
- **`LayerOpKey`** (finding 5): `ReadsController` = the selector has a `controller` other than `any`; `ReadsTypes` = it has `types`/`notTypes`/`subtypes`/`notSubtypes`/`supertypes`; `relation:"host"` reads neither. Built by `Selectors.Reads(sel)`; `TeamNeedsCreature` is deleted. For the three static words this yields exactly today's keys (`eachCreature` reads types only), so `LayerEntriesFor` order is unchanged; the gate test proves it on recorded states.
- **Chosen targets** (`LegalTargetOptions`, `ValidateTarget`): the "is a creature / is a player / is an opponent / is a spell" test is `Matches` with the spell's target selector. Zone, hexproof (702.11), ward and in-game checks stay where they are, and every rejection message is unchanged.
- **Not routed in A2** (later slices own them): fixed player sets (`you`/`eachOpponent`/`eachPlayer`), `destroyAll`, replacement `scope`/`instead` matching (slice C), trigger `scope` (slice E).

## 3. Lowering is the live path
`DslLowering.ToV06` (engine) rewrites a v0.1-v0.5 card into v0.6, then the card takes the v0.6 path: check, reduce, parse. Rules:
- Card-side subtype vocabulary is checked only for files declaring 0.6 (ruling 7cf8241 F2).
- A pre-0.6 card that ends unsupported keeps the pre-0.6 loader's reason **text** (the parse of the original card), so v0.1-v0.5 files load as before; it also gets a `cause`. Supported-ness and the definition come from the live path.
- A test-only cross-check (`DslLoader.LegacyCrossCheck`, on for the whole test run and the fuzz) parses every pre-0.6 card both ways and throws on any difference in `Supported` or in the definition.

## 4. Gates added
`LayerEntriesFor` order: a digest of every non-empty `LayerEntriesFor` result (object × layer 2/4/5/6/7) over the 8 golden logs (every event prefix) and the `LayerTests`/`CopyTests` scenarios, recorded at `7cf8241` and compared on A2. The test also reports how many layer-2/4 lists had ≥2 entries, so it cannot pass vacuously.
