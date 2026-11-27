# Walkthrough — Intrinsic mana abilities from basic land types (CR 305.6 / 305.7)

Ruling eb03fc5 G3. Docs only: **no code until this is approved** (it derives abilities from layer-4 output, so it touches
the characteristics view and layers, and adds an `AbilityIndex` meaning to a decision type). Base: engine 0.3.14 (slice G).
Questions for the reviewer are marked **Q**. Sources: level 1 = CR 2026-11-06 (`docs/cr/MagicCompRules_20261106.txt`),
quoted from the local file; card text from the compiler's data as relayed in the ruling, plus third-party card pages
(mtg.wtf) for Radiant Summit. **The reviewer sources the card text.**

## 0. The bug (verified by the reviewer, reproduced here)
Mana comes only from `CardDefinition.Produces`, which the loader sets from a spelled-out `{T}: Add [one color]` ability
(`Dsl.IsLegacyLandMana`), and is read through `EffectHooks.EffectiveProduces` (null when a layer-6 `removeAllAbilities`
applies). Real Oracle text prints a land's basic-type mana as **reminder text** (Plateau: "({T}: Add {R} or {W}.)"), and
the compiler strips reminder text, so Plateau, Radiant Summit, Cinder Glade and a real-data Mountain load with
`"abilities": []` and no mana ability. The 0.3.11+ checker passes them: `SmokeLand` only plays the land and runs the
entry check.

## 1. The rules (level 1)
- **305.6:** "The basic land types are Plains, Island, Swamp, Mountain, and Forest. … An object with the land card type
  and a basic land type has the intrinsic ability '{T}: Add [mana symbol],' even if the text box doesn't actually contain
  that text or the object has no text box. For Plains, [mana symbol] is {W}; for Islands, {U}; for Swamps, {B}; for
  Mountains, {R}; and for Forests, {G}."
- **305.7:** setting a land's subtype to one or more basic land types makes it lose its old land types, "all abilities
  generated from its rules text … and it gains the appropriate mana ability for each new basic land type." And: "If a
  land gains one or more land types in addition to its own, it keeps its land types and rules text, and it gains the new
  land types and mana abilities."
- **613.1f** (layer 6): ability-adding and ability-removing effects apply here, after layer 4 (613.1d, type-changing).
- **605.1a:** the intrinsic ability is an activated mana ability (no target, could add mana, not a loyalty ability, moves
  no card to or from a library), so it doesn't use the stack (605.3b).

## 2. Derivation: from *derived* subtypes, never cached (I10, I21)
- New read in the characteristics view, `EffectHooks.EffectiveManaAbilities(obj, state, cards)`, returning an ordered list
  of mana abilities (each: color, origin `intrinsic` | `printed`). Steps:
  1. `DerivedTypes(obj)` (layers 1–4, the existing 613.8 pass). If the types contain `Land`, add one intrinsic ability per
     basic land type in the derived subtypes, in the fixed order W, U, B, R, G (305.6's order; deterministic, I8).
  2. Add the printed mana ability (`def.Produces`) unless the loader folded it (§4).
  3. If `AbilityWiped(obj)` (a layer-6 `removeAllAbilities` applies), return empty (613.1f; layer 6 follows layer 4, so
     intrinsic abilities are removed too, whatever the timestamps: 613.1 orders the layers, and timestamps order effects only
     within a layer, 613.7).
- Because step 1 reads derived subtypes, a layer-4 `changeTypes` with `addSubtypes: ["Forest"]` on a Mountain gives
  {R} and {G} (305.7, "in addition"), and a copy (layer 1) of Plateau has both abilities. Nothing is stored on the object.
- `EffectiveProduces` stays as a thin wrapper for the single-ability case (and for every caller that reads it today),
  so no other read changes.
- **305.7 "set" form.** The engine has no "becomes a [basic land type]" node: `changeTypes` is remove/add lists, which
  is not "setting" the subtype (no loss of rules-text abilities). **Q3.** I propose the loader rejects (named, reachability
  gate) a `changeTypes` whose `removeSubtypes` contains a basic land type, until a set-subtype node ships with its own
  version. Today no shipped card does it; without the gate, "remove Plains" would silently keep a printed {W}.

## 3. Two basic land types (Plateau, Radiant Summit, Cinder Glade)
- 305.6 gives one intrinsic ability **per** basic land type, so Plateau has two abilities, "{T}: Add {R}" and
  "{T}: Add {W}", and the player chooses which to activate (the reminder text "{R} or {W}" is shorthand for that).
  **Q1.** Two abilities (my plan, literal 305.6) or one ability with a color choice (the existing `orColors` shape)? It
  matters for anything that counts or names abilities, and for 613.1f "loses [one] ability" effects later.
- Decision: `PriorityActionType.ActivateManaAbility` gets one `AvailableAction` per effective mana ability, with
  `AbilityIndex` = its index in `EffectiveManaAbilities`. `AbilityIndex` is serialized only when nonzero (existing
  attribute), so every single-ability land keeps today's log bytes. `ActivateMana` reads the list fresh at submission
  (I18) and rejects an out-of-range index with a rejection, never an exception (I15). The events are unchanged:
  `ObjectTappedEvent` + `ManaAddedEvent(color, 1)` + `PriorityResetEvent`.
- Radiant Summit and Cinder Glade also have C1's "enters tapped unless you control two or more basic lands": that
  already works (INT-6); only the mana is missing.

## 4. Data that spells the ability out (the engine's basics): no doubled abilities
- The engine's own `plains` … `forest` (`src/cards.json`, v0.1) and `contract/examples-v06/plains.json` spell
  "{T}: Add {W}." as an ability, and load as `Produces = W`. With §2 alone they would have two {W} abilities.
- **Fold rule (loader):** a printed ability in the exact legacy land shape (`IsLegacyLandMana`: tap only, one `addMana`
  of one color, amount 1, no timing/limit/zone/condition) whose color is the symbol of a basic land type the card
  **prints**, is the intrinsic ability written out. The loader records it as folded (`Produces` stays for describe, a new
  `ProducesIsIntrinsic = true`), and §2 step 2 skips it. Result: an engine Plains has exactly one ability, like a real
  Plains. A spelled-out ability of another color, or any other shape (`orColors`, `amount: 2`, an extra cost), is rules
  text and stays (a "Mountain" whose data says "{T}: Add {G}" has {R} and {G}).
- **Q2.** Fold on load (my plan; it keeps 305.7 right later: a folded ability is intrinsic, so it follows the derived
  type) or suppress at read time when a printed ability equals an intrinsic one?
- Logs and hashes: an engine basic produces the same events as today; fuzz seeds replay unchanged (the fuzz pool has no
  two-type land; adding Plateau to the pool changes fuzz games, so that is its own commit with the fuzz seed list).

## 5. `describe` and the checker
- `describe` (printed definition, no game state): a land with basic land types prints the reminder form
  "({T}: Add {R} or {W}.)" (one symbol: "({T}: Add {R}.)") from the printed subtypes; a folded ability is not printed
  twice; unfolded printed mana abilities print as today. Plateau's describe then matches its Oracle text.
- Checker (`SmokeLand`): after the land enters, for each `EffectiveManaAbilities` entry, untap if needed, activate it by
  `AbilityIndex`, and require one `ManaAddedEvent` of that color; `ValidateState` throughout. A land whose derived types
  include a basic land type but which offers no mana action **fails** (that is the bug's signature). The reason names the
  colors ("mana: {R}, {W}").

## 6. Manifest (compiler rule C7: never let the compiler emit a shape the engine doesn't run)
- New key `v06.intrinsicLandMana`: `{"rule": "305.6", "basicLandTypes": {"Plains": "W", "Island": "U", "Swamp": "B",
  "Mountain": "R", "Forest": "G"}, "abilitiesPerType": 1, "foldsSpelledOut": true}`, generated from the same table the
  engine reads (I12). It tells the compiler: emit `"abilities": []` for basic-type mana (the reminder text stays stripped),
  and a spelled-out copy in the exact shape is folded, never doubled.
- **Q4.** No new schema version (no new shape; `schema-diff` would show nothing), and the behaviour applies to every
  stamp, because it is a rule of the game, not vocabulary: a 0.13 Plateau gains its mana too. Verdicts don't change (such
  lands were already "supported", which was the problem). The engine version bumps and the CHANGELOG names it.

## 7. Tests (each: `FuzzTests.ValidateState` + replay-from-log equality), with the real parenthesised text
- **Plateau** (Land — Mountain Plains, `"text": "({T}: Add {R} or {W}.)"`, `"abilities": []`): two mana actions; activate
  each (two turns), {R} then {W}; an out-of-range `AbilityIndex` is a rejection.
- **Real-data Mountain** (Basic Land — Mountain, `"text": "({T}: Add {R}.)"`, `"abilities": []`): one action, {R}.
- **Engine Plains** (spelled out): exactly one action. Ablation `NoFold`: two actions, so the test fails.
- **Radiant Summit** (Land — Mountain Plains, reminder text + C1 `unless`): enters tapped with fewer than two basics;
  next turn {R} or {W}.
- **305.7 in addition:** a `changeTypes addSubtypes [Forest]` static on lands you control; a Mountain offers {R} and {G};
  when the static's source leaves, only {R}.
- **613.1f, both orders:** `removeAllAbilities` on lands and the `changeTypes` above, created in both timestamp orders:
  no mana action either way (layer 6 after layer 4).
- **describe:** Plateau prints "({T}: Add {R} or {W}.)"; the engine Plains prints one "{T}: Add {W}".
- **Checker:** Plateau passes with "mana: {R}, {W}"; ablation `IntrinsicOff` (no derivation): Plateau fails with
  "no mana action". The 30 `examples-v06` keep their verdicts.
- **Fixture:** the compiler's 2,000-line corpus (`oracle_v06_random`) is rerun; any verdict change is listed.

## 8. Out of scope
- 305.7's "set" form (a later node, §2/Q3). Land creatures (Dryad Arbor: summoning sickness on {T} abilities, 302.6):
  multi-type cards are still rejected by the loader, so this is unreachable; the multi-type slice must add the 302.6
  check to `ActivateMana`. Snow and "basic" supertypes are unaffected (305.7: setting a subtype adds or removes no
  supertypes).
