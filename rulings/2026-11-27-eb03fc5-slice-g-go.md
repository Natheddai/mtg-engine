# Engine ruling — 8fc04fd..eb03fc5 (slice F, Adventure) → slice G: Bofur's and Glóin's effects + two fixes

Reviewer model: Claude Opus 5.5 · Date: 2026-11-27 · **Builder model: Opus** (G0 is on the pause/resume path).

**In plain terms:** Adventure is approved, after a full read. This slice adds the three small effects Bofur and Glóin still need, so both Dwarves become playable once the compiler re-pins. It also fixes two bugs. The first is in this slice's Adventure code: in one rare paused case, an Adventure that counters a spell would go to the graveyard instead of exile. The second is in the card checker: it couldn't test Equipment outside white or green, which wrongly failed the compiler's Kor Halberd. It costs one Opus session. What could go wrong is the mana trigger firing in the wrong main phase, or the damage hitting your own creatures; the scenarios cover both. Nothing is needed from the user except the scenario check.

## Verdict on 8f8bd59 (slice F)
**Approved, with one bug to fix (G0).** CI green on `8f8bd59` (`test`, `lint`); `eb03fc5` is the report. Ruling verbatim. All three ablations fail the right test. Reviewer full read (T2) of the `Engine.cs`, `Effects.cs` and `ReplacementOrder.cs` diff:
- The 716.3b view is right.
- `CastAdventure` is offered from the Adventure's own timing and targets.
- The cast from exile needs the player's own permission, and is never as an Adventure.
- The permission is granted only if the committed move landed in exile, and is computed at commit (I18).
- Fizzle (`"608.2b: fizzled"`) and countered (`"countered"`) correctly keep the graveyard.
- Copies cease (D47).

Deviations 1–5 accepted. The published checker is verified the right way (strace, byte-identical rebuild).

**Bug (reviewer, T2):** `Engine.cs` ~2906–2909, `CounterTargetSpell`. When moving the *countered* spell pauses for a 616.1 choice, the counterspell's own move is queued as `MoveIntent(top.SourceObjectId, Zone.Graveyard, …, "spell resolved")`. On resume that intent goes straight to the graveyard and never passes through the Adventure check in `MoveSpellToGraveyardOrCeasePausable`. So an Adventure counterspell (real cards exist, e.g. Hypnotic Sprite // Mesmeric Glare) resolving in that paused case is put into the graveyard with no permission (716.3d). Report whether any other `MoveListRemainder`/`MoveIntent` built for a resolving spell has the same shape.

## G0. Fix (first code commit)
Route the paused remainder through the same destination decision as the unpaused path, so a resumed counterspell resolution reads `AsAdventure` fresh (I18). Test: an Adventure test card with "counter target spell" counters a spell whose move pauses (two test replacements, both orders, 616.1). Then: the counterspell is in exile with its permission, and the countered spell went where the chosen replacement sent it. Ablate the fix; the test must fail.

## G1. Bofur's and Glóin's effects (walkthrough §0 items 1–3)
Oracle text, copied from the compiler's data:
- Concerted Care {1}{W}, Instant — Adventure: "Target artifact or creature you control gains hexproof and indestructible until end of turn."
- Easy Pickings {2}{R}, Sorcery — Adventure: "Easy Pickings deals 1 damage to each creature your opponents control."
- Glóin the Mighty {3}{R}, Legendary Creature — Dwarf Warrior 4/3: "At the beginning of your first main phase, add {R}{R}."

Build:
1. **`grantKeyword` as a spell effect:** one target "artifact or creature you control", one or more keywords, until end of turn (layer 6, 611.2c). Only keywords the engine already grants.
2. **`damage` from a spell to each creature your opponents control:** a set, not a target. Damage is dealt simultaneously. Your own creatures are untouched.
3. **A "your first main phase" step trigger** and **`addMana` as a triggered effect.** Read CR 505.1 and its subrules from the local CR and cite them: only the first main phase of the turn counts, so a second main phase (after combat, or from an extra-combat effect if one ships) doesn't trigger it. It uses the stack (605.1b: not a mana ability). The mana lasts until the phase ends (106.4, already pinned).

Tests, each with `ValidateState` + replay equality: the real three cards, loaded as v0.13 with `layout: adventure`. Cast Concerted Care on an artifact you control; the card is then in exile. Easy Pickings with your own and opponents' 1/1s on the battlefield. Glóin triggers in your first main phase but not your second, and not on an opponent's turn. Ablate the "first" restriction; the second-main test must fail. Add Bofur and Glóin to `src/cards.json` if that's how real cards ship to the contract.

## G2. The card checker (compiler finding O-9)
The compiler's Kor Halberd (`{W}`, Equip {1}) passes the static checks, but `check-card`'s smoke run fails: "Cast mana failed: Insufficient mana to pay {1}{G} (pool W5 U0 B0 R0 G0 C0)". The harness seems to cast a green test creature to equip, while it provisions mana from the card under test's own colors. Make the harness provision whatever its own helper objects need, or use a colorless helper. Test with an Equipment whose only colored symbol is non-green. The verdict must not depend on the card's colors. **Republish the checker** (`dist/engine-checkcard-<version>/`) after G, from the final tree, verified as last time.

## G3. Intrinsic mana from basic land types: walkthrough only (added 2026-11-27, Second Opinion's bug check)
**Bug, verified by the reviewer on both sides:** a land with a basic land type has no mana ability unless its card data spells one out. Mana comes only from `def.Produces` (`EffectHooks.EffectiveProduces`). Real oracle text prints that mana as reminder text, e.g. Plateau "({T}: Add {R} or {W}.)", and the compiler strips reminder text. So Plateau, Radiant Summit, Cinder Glade and a real-data Mountain load with no mana ability, and the 0.3.11 checker passes them.
CR 305.6 (level 1, local CR 2026-11-06): an object with the land card type and a basic land type "has the intrinsic ability '{T}: Add [mana symbol]'", even if its text box doesn't contain it. 305.7: setting a land's subtype to basic land types removes its rules-text abilities and old land types, and gives the new types' mana abilities.
Because this derives abilities from the layer-4 subtypes, it touches the characteristics view and layers: **write the walkthrough and stop; code in the next slice.** Cover at least:
- the derivation from *derived* subtypes, so 305.7 type changes work;
- a land with two basic land types (Plateau: two abilities, choose which to activate);
- what happens to existing data that spells the ability out (the engine's own basics): no doubled abilities;
- 613.1f "loses all abilities";
- `describe` and the checker, which should show the intrinsic ability;
- the manifest declaration the compiler will read (C7);
- tests with the real parenthesised text.

## Contract and versions
Next version per CHANGELOG. A new schema version only if the new shapes need one (I13; `schema-diff` decides). Regenerated capabilities, a `COMPILER_README.md` section for each new shape, the republished checker.

## Report (as ruling 5a5c02b §5)
The deck line is now **Dain 5/79, Frodo 7/76, Vrondiss 4/77** (compiler report `a81c4fc` corrected for G3: Plateau, Radiant Summit and Cinder Glade have no mana ability yet). **Magic scenarios (2–3),** e.g.:
- "You cast Easy Pickings while you and your opponent each control a 1/1. Engine: theirs dies, yours lives; the card goes to exile, and you may cast Glóin later."
- "Glóin is on the battlefield. Engine: in your first main phase you get {R}{R}; in your second main phase, nothing."

One slice: push, CI green, stop. The reviewer does a full read of G0.
