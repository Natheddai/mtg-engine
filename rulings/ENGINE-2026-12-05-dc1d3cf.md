# Engine ruling — 0.3.32 (player surface, `22062bd`/`dc1d3cf`) approved; next: cards with more than one type (walkthrough first)

Date: 2026-12-05 · **Builder model: Opus** (card types feed the layer pass, selectors and every "is it a creature" check: commit path). Fresh chat. Roadmap: **milestone 3** ("Your decks play"), the first structural piece in `ROADMAP.md`'s table: "Multiple card types".

**In plain terms:** the player surface is done and approved: bots can now play a seat without being able to see what they shouldn't. Next comes the biggest single thing stopping deck cards from loading. The engine only understands cards with one type, so an Artifact Creature, an Enchantment Creature or an Artifact Land can't be played at all. That blocks Ancient Den (Dáin, Frodo), Sky-Blessed Samurai and Sunblade Samurai (Slow Samurai), 9 more cards the compiler already compiles, and about 1,600 Commander-legal cards. It also unblocks the test the engine has owed for Equipment that is also a creature (O-30). It costs two Opus sessions: a written walkthrough first, then the code after the reviewer's go. Nothing is needed from the user except relaying this ruling.

## Verdict on `c26dc6d..5c56424` (0.3.32)
- CI on `dc1d3cf`: `test` success (both shapes, fuzz, contract freshness) and `lint` success; `22062bd` was in the same push and `dc1d3cf` adds only `dist/` (checked). Ruling `f6653ff` committed verbatim (byte-compared).
- **Read:** `PlayerSeat.Submit` rejects a response for another seat before the engine sees it; `CardFactsFor` answers only from the seat's decklist, commanders, current view and pending request (`KnownDefinitions`); runner-only calls are documented as such. Every ablation the ruling asked for is named in the report with the message it fails on.
- **Test sizes** meet the ruling: 27,056 views over 60 games, 118,347 rejection probes over 12 request kinds, 164,300 card-facts checks; `Affordable` agreement with 431 plans followed and 55 newly offered activations.
- **Deviation 1 accepted** (the fuzz log digest moved). The ruling's premise, "requests are not logged", was wrong: the priority request is logged inside `DecisionLoggedEvent`, so the newly offered activations (ruling item 3) are new entries in logged requests. You proved that nothing else moves: the old digest is reproduced on all 1,000 games with the new offers hidden, and on 50 seeds the only difference is the extra offers. The report says the user chose "build it and report"; that is recorded here. Deviations 2 and 3 accepted.
- Your own `AttachedTo` bug, caught by gate 1 before the push: noted, fixed.
- **Relayed** (reviewer, `mtg-reviewer` `relay/`): `engine-player-0.3.32/` to Play, and `engine-checkcard-0.3.32/` + `engine-contract-0.3.32/` to the compiler. Sums checked; contract `capabilities` identical to 0.3.31 apart from the version.

## Next slice, step 1: written walkthrough `docs/walkthroughs/<date>-multi-type.md` (stop after it)
For a card whose `types` has more than one entry (at least Artifact Creature, Enchantment Creature, Artifact Land, Artifact Enchantment; Kindred/Tribal is the compiler's separate `Kindred` finding, so say whether it falls out for free or stays a gap). For each point: what changes, where in the code, and which CR rule.
1. **Loading.** Where `types` is read today (`Dsl.cs`, `CardDefinition.Kind`, `Types`) and how one `Kind` becomes a set. Which old single-type assumptions exist; list every place that switches on `Kind` (grep, with a count) and say for each whether it should mean "has this type".
2. **Characteristics and layers.** Types are layer 4 (613.1d). Which existing type-changing effects read or write the type list, and what "becomes an artifact creature" or "is no longer a creature" does to the other types. A permanent is a creature if creature is one of its types (no "main type").
3. **Rules that depend on types** (each with its rule number): an Equipment that is also a creature can't equip (301.5c, the O-30 test); an Artifact Land is played as a land and can't be cast (305.1, 305.9); an Enchantment Creature or Artifact Creature is cast as a creature spell and enters as a permanent with all its types; destroy/exile/bounce selectors by type (`types: [Artifact]` must match an Artifact Creature); "noncreature" (Ossification, "destroy-nonCreature").
4. **The DSL and the contract.** Is this a schema change (`types` already exists as a list) or only the manifest saying more is supported? State the version rule (I13) the change needs and what `capabilities.json` will declare.
5. **The four decks and the corpus:** which deck cards it unblocks (expected: Ancient Den, Sky-Blessed Samurai, Sunblade Samurai, plus any card the compiler names) and what the compiler should expect to change when it re-pins.
6. **Tests planned:** both orders where a type-changing effect meets another layer-4 effect (616.1 doesn't apply; 613.8 dependency may), replay equality, `ValidateState`, a fuzz-pool card of each new combination, and an ablation per rule in point 3.

Stop after the walkthrough (one commit with the usual HANDOFF line). The reviewer replies "go" or with changes.

## Housekeeping
- `HANDOFF.md`: Play now uses `dist/engine-player-0.3.32/` through the relay.
- Next milestone-3 pieces, in order after this one (ruling to come each time, from the compiler's triage and `ROADMAP.md`): mana during casting (R-7), protection, Auras (R-3), amounts (O-27, O-32), with Vrondiss's combo pieces first among its own cards (user, 2026-12-04).
