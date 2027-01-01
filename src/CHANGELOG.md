# Changelog

Keep-a-changelog style. One reviewed slice per git commit; releases are identified
by commit SHA (no tags). `Unreleased` tracks the current batch. From the code map on, an entry is one line that links to its report.

## [Unreleased] — 0.3.98: each mode of a "choose one" spell takes what a spell takes (DSL v0.53)
- D134: `reports/2027-01-01-d238346.md`.

## [Unreleased] — 0.3.97: effects on every permanent a card describes; "can't block" on a group as a rule; proliferate and scry everywhere (DSL v0.52)
- D133: `reports/2027-01-01-5987e20.md`.

## [Unreleased] — 0.3.96: two or three effects in one ability; the supertype Snow (DSL v0.51)
- D132: `reports/2027-01-01-e6ad6d0.md`.

## [Unreleased] — 0.3.95: what resolving the top of the stack does; bots two to three times as fast (no schema change)
- `PlayerApi` 1.44.0 (D131): `reports/2027-01-01-236e2ca.md`.

## 0.3.94: copies of an imagined game played on several threads, and what a try costs (no schema change)
- `PlayerApi` 1.43.0 (D130): `reports/2027-01-01-7309f2b.md`.

## 0.3.93: an imagined game is copied at any question; imagining is faster (no schema change)
- `PlayerApi` 1.42.0 (D129): `reports/2027-01-01-267326f.md`.

## 0.3.92: a player program plays ahead on guessed cards; faster answers; a creature that dies alone looks back (no schema change)
- `PlayerApi` 1.41.0 (D128, I26): `reports/2027-01-01-ceeaff1.md`.

## 0.3.91: one effect on any permanent a card can describe (DSL v0.50)
- D127, `PlayerApi` 1.40.0: `reports/2027-01-01-4407496.md`.

## 0.3.89: mana on the board and spells that hit everything, for the screen; chains of "instead" (no schema change)
- `PlayerApi` 1.38.0 (D124, D125): `reports/2026-12-31-d2c6c81.md`.

## 0.3.88: identical tokens as one group (no schema change)
- 1,000 of one token play without waiting, 3,000 stay playable; the second forced attacker (R-13): `reports/2026-12-31-3ac9ceb.md`.

## 0.3.87: triggers say what set them off, a missing target says why, public choices are visible (no schema change)
- `PlayerApi` 1.37.0 (D121): `reports/2026-12-31-951ebda.md`.

## 0.3.86: very large numbers stop at one billion instead of turning negative (no schema change)
- Life, damage, counters, power and toughness, mana, computed amounts: `reports/2026-12-31-59b81c8.md`.

## 0.3.85: a spell or ability that only restricted mana can pay for is offered (no schema change)
- Haven of the Spirit Dragon, Fíli and Kíli: `reports/2026-12-28-441f2d6.md`.

## 0.3.84: a search with nothing to find still asks its searcher (no schema change)
- Asked with an empty `Eligible`, so a player program can say the search found nothing: `reports/2026-12-27-ef9d9f0.md`.

## 0.3.83: 0.3.83: a board with many mana sources (ten Treasures under Goldspan Dragon) no longer stops the engine; the checker lets a creature that must attack block (no schema change)
- CI tests a Release build with debug checks kept on; no engine code change: `reports/2026-12-27-25d3f09.md`.
- What a board can pay is worked out source by source; Klauth's Will: `reports/2026-12-26-a66c9f0.md`.

## 0.3.82, ruling ENGINE-2026-12-26-prepared: creature cards with a prepare spell, "if there are N or more [types] cards in your graveyard", a token copy of a card exiled from a graveyard (schema v0.49, D119)
- Lorehold Archivist; a token copy of a double-faced card shows its other face: `reports/2026-12-26-e210348.md`.

## 0.3.81, ruling ENGINE-2026-12-25-classes-dice-sagas (row 4): Sagas, a price on attacking a player until their next turn (schema v0.49, D118)
- Summon: Yojimbo: `reports/2026-12-26-469f911.md`.

## 0.3.80, ruling ENGINE-2026-12-26-chaos-dragon-wording: "attacks each combat if able", players a creature can't attack this combat, five kinds of wrong wording (schema v0.49, D117)
- Chaos Dragon; 40 cards read right: `reports/2026-12-26-313b495.md`.

## 0.3.79, ruling ENGINE-2026-12-26-stack-copies: a triggered ability copied, new targets for a spell or ability on the stack, a number added to a die roll, the copy of an Aura spell (schema v0.48, D116)
- Strionic Resonator, Wyll's Reversal: `reports/2026-12-26-ae28592.md`.

## 0.3.78, ruling ENGINE-2026-12-25-slow-boards: big boards at a normal pace (D115), Mask of Memory's trigger is the Mask's own (no schema change)
- What the layers and a seat's known cards say is worked out once for each state: `reports/2026-12-26-168befb.md`.

## 0.3.77, ruling ENGINE-2026-12-25-monarch-sneak: what a leaving player still controlled, the monarch, finality counters, casts from the graveyard, sneak (schema v0.47, D111 to D114)
- Crown of Gondor, Leonardo, Sewer Samurai: `reports/2026-12-25-547dc16.md`.

## 0.3.76, ruling ENGINE-2026-12-25-hidden-cards: the top card of the library seen and cast, hideaway (schema v0.46, D110)
- Mystic Forge, Mosswort Bridge; who may look at a hidden card: `reports/2026-12-25-877d2f8.md`.

## 0.3.75, ruling ENGINE-2026-12-25-classes-dice-sagas: Class levels, extra dice with the lowest ignored, a permanent put beneath the top X cards, "exile this" as a cost (schema v0.46, D109)
- Barbarian Class, Underdark Rift; who keeps which creature after a player leaves (The Eternal Wanderer): `reports/2026-12-25-b8fd9c6.md`.

## 0.3.74, ruling ENGINE-2026-12-24-planeswalkers, slice 2: the first planeswalker cards: "up to one target", exile until its owner's end step, one creature kept for each player, each player may choose, an attack limit (schema v0.46, D108)
- The Wandering Emperor, The Eternal Wanderer, Banishing Slash, Druid of Purification; the time 0.3.73 cost is won back: `reports/2026-12-25-9424c89.md`.

## 0.3.73, ruling ENGINE-2026-12-24-planeswalkers, slice 1: planeswalkers, the rule: loyalty, loyalty abilities, attacking and damaging them (schema v0.46, D107)
- The rule for the cards of slice 2; the text of a token copy that isn't legendary: `reports/2026-12-25-71d62ca.md`.

## 0.3.72, ruling ENGINE-2026-12-24-small-shapes, slice B: changeling, riot, "creature spells you control can't be countered", an ability and a creature type gained for good (schema v0.46, D106)
- Taurean Mauler, Rhythm of the Wild, Sensei Golden-Tail: `reports/2026-12-25-edfc9e6.md`.

## 0.3.71, ruling ENGINE-2026-12-24-small-shapes, slice A: goad and attack requirements, "attacks and isn't blocked", "assigns no combat damage this turn", "when you do" after a token (schema v0.46, D105)
- Dáin Ironfoot, Dwarven Vigilantes, Glóin, Dwarf Emissary: `reports/2026-12-25-1040f2a.md`.

## 0.3.70, ruling ENGINE-2026-12-24-token-copies: token copies made by an ability, beginning of combat, no legend rule for some permanents (schema v0.45, D104)
- Helm of the Host, Cadric, Soul Kindler: `reports/2026-12-25-bc6331e.md`.

## 0.3.69, ruling ENGINE-2026-12-24-left-over-cards, slice 3: paying {X} as an ability resolves, Equipment for some creatures, counters counted on entry, two better ordering texts (schema v0.45, D103)
- Depala, Konda's Banner, Banner of Kinship: `reports/2026-12-24-8504795.md`.

## 0.3.68, ruling ENGINE-2026-12-24-left-over-cards, slice 2: an ordering question says what each item is; mana in any combination of colours (schema v0.44, D102)
- Klauth, Crucible of the Spirit Dragon; a Samurai with {X} under Kentaro: `reports/2026-12-24-71fa7e2.md`.

## 0.3.67, ruling ENGINE-2026-12-24-left-over-cards: other ways to pay for a spell (overload, flashback, its mana value), and suggested payments that keep your life (schema v0.44, D101)
- Winds of Abandon, Kentaro, Prismatic Strands: `reports/2026-12-24-93e500b.md`.

## 0.3.66, ruling ENGINE-2026-12-24-cast-while-resolving: casting a spell while another resolves, sources that left play keep their colour, and attack costs with many symbols (schema v0.44, D100)
- Rishkar's Expertise, Buster Sword; the Norn's Annex crash: `reports/2026-12-24-90e11ee.md`.

## 0.3.65, ruling ENGINE-2026-12-24-play-from-exile: playing cards from exile, and copied static and replacement abilities (schema v0.43, D99)
- Cori Mountain Monastery, Outpost Siege, Dragonhawk; two findings of the Auras review: `reports/2026-12-24-4da0d71.md`.

## 0.3.64, ruling ENGINE-2026-12-24-auras: Auras, and a payment that comes up short (schema v0.43, D98)
- Ethereal Armor, All That Glitters, Ossification; an Aura that enters without being cast; two findings of the convoke review: `reports/2026-12-24-e893524.md`.

## 0.3.63, ruling ENGINE-2026-12-24-convoke: convoke, mana that triggers when spent, and three payment mistakes (schema v0.43, D97)
- Obelisk of Urd, The Wandering Rescuer, Path of Ancestry; restricted and tagged mana while paying; findings of the E10, ward and {X} reviews: `reports/2026-12-24-6a6360c.md`.

## 0.3.62, ruling ENGINE-2026-12-24-x-costs: {X} in mana costs and activation costs (schema v0.43, D96)
- Four deck cards; X is asked, kept on the stack item and copied; a copy has as many targets as the original: `reports/2026-12-24-db0b977.md`.

## 0.3.61, ruling ENGINE-2026-12-24-modes-cast-choices: modes on spells and activated abilities, gift a card (schema v0.43, D95)
- Four deck cards; a replacement ability with a field it doesn't know is refused; a prevention reads its source: `reports/2026-12-24-808a8c3.md`.

## 0.3.60, ruling ENGINE-2026-12-24-ward-trigger: ward as a triggered ability, Esper Sentinel (schema v0.42, D94)
- Ward goes on the stack and is paid or counters; one new deck card; two equal wards are two: `reports/2026-12-24-a281586.md`.

## 0.3.59, ruling ENGINE-2026-12-23-e10-mana-dice-counts, E10: mana, dice and counted amounts (schema v0.42, D93)
- Nine deck cards, triggers that did too little, time per action back at 0.3.52's: `reports/2026-12-24-1fc4ede.md`.

## 0.3.58, ruling ENGINE-2026-12-23-e9b-triggers-mass-effects, E9b: triggers, targets and mass effects (schema v0.41, D92)
- Code map and shorter per-slice routine, no behaviour change: `reports/2026-12-23-5e57e70.md`.
- `proliferate` (701.34a) and ten poison counters lose the game (704.5c, closes O-40).
- A triggered ability's "destroy all [group]", then `destroyedThisWay`: only what was really destroyed counts (701.8, 608.2h).
- "For each opponent, up to one target creature that player controls" (603.3d, 608.2b); `myriad` printed on a card (702.116a).
- A +1/+1 counter, then "when you do, exile a weaker creature defending player controls until this leaves" (603.12, 508.5, 610.3b).
- "That player sacrifices a permanent of their choice" on damage to you (701.21a); a died Samurai card returns; the equipped creature is exiled (603.10a).
- Fix: a trigger's targets are offered only when all their wards can be paid together (D70's shortcut for 702.21a stays, see D92).
- PlayerApi 1.14.0: `ProliferateRequest`, `AbilityTargetsRequest.ForPlayer`. Six deck cards pass check-card, each played and used in the random games.
- Eight tests carried from the E9a review; INT-55 names the late-arrival test.

## [Unreleased] — 0.3.57, ruling ENGINE-2026-12-23-e9a-equip-casting-costs, E9a: equip and casting costs (schema v0.40, D91)
- `freeFirstEquip` ({0} rather than the first equip cost each turn; INT-55) and `equipAtInstantSpeed` (702.6a, 602.5d), each with its `while`.
- `equip` granted to a group of Equipment while a condition holds (702.6d); `alternativeCost`: {0} while you control a commander (118.9, 903.3d).
- Cost modifiers count cards in your graveyard and historic permanents (601.2f, 700.6); trigger `leavesGraveyard`, once per event (603.2c, 603.10a).
- Trigger `limit: oncePerTurn`: the limit goes on after additional triggers (603.2d, INT-56). PlayerApi 1.13.0: `AlternativeCostRequest`.
- Refused by name: a chosen type nothing chooses (607.2d, every version); equip written out as an activated ability (from v0.40).
- Seven deck cards pass check-card; `e9a-*.json` are in the 1000 random games, used, and each free-equip card gave a free equip.

## [Unreleased] — 0.3.56, ruling ENGINE-2026-12-23-e8b-library-payment-colour, E8b: look at the top cards, pay on resolution, choose a colour (schema v0.39, D90)
- `lookTop`: look at the top N, take one that matches, the rest to the bottom in a logged random order, on top, or into the graveyard (701.20e).
- `pay` with `ifYouDid`, and `reflexive` "when you do", as a triggered ability resolves (118.12, 603.12); trigger `gainsLife` (119.9, 702.15e).
- `choose` a colour or creature type on resolution; protection from it on a target or a locked group (608.2d, 611.2c); a Treasure per creature.
- Spell lists `addCounters` then more on the same target; cards from the hand onto the library in any order (401.4).
- PlayerApi 1.12.0: `LibraryLookRequest`, `ChooseWordRequest`, `ChooseObjectsRequest.Ordered`, `SourceStackId` on two payment requests.
- Review b87e790: `PermanentView.Ward` is the cost charged (F1); the random games count casts and ability uses apart (F2); attack cost locked in (F5).
- Nine deck cards pass check-card; `e8b-*.json` are in the 1000 random games, each played and used; `fuzz-shard <from> <to>` splits the games.

## [Unreleased] — 0.3.55, ruling ENGINE-2026-12-23-e8a-storied-statics, E8a: storied, enchanted-or-equipped, permissions (schema v0.38, D89)
- Keyword `storied` and the enduring story: a permanent mark on the player, given by a logged event before that event's triggers (702.195a-c).
- `while: enduringStory` on statics, `attackCost` and `extraTrigger`; static groups by `anyTypes`, `token`, `attachedBy` (611.3a, 613.4c).
- A dies trigger returns the card itself to hand (603.10a, 400.7e); "~ or another [selector] enters" is one trigger (603.2c).
- Sacrifice N as one cost, chosen one by one (601.2h); `search` with `anyOf`; artifact tokens with abilities (111.3).
- `castAsThoughFlash` (601.3b), `additionalLand` (305.2), `extraTrigger` (603.2d; never delayed or reflexive triggers).
- check-card: a gate the second copy holds open is closed (F4); a counted team bonus on a creature is summed as it is now (review d654818, F1).
- Manifest oracle: search filter `of`, search destination, protection `from` (review f4da175, F2). PlayerApi 1.11.0: `SeatView.HasEnduringStory`.
- Fix (older, 0.3.49): a linked-exile return after a state-based action no longer throws when two replacements apply to the entry (610.3, 616.1).
- Nine deck cards pass check-card. All 67 shape cards since batch 5 are in the 1000 random games, each checked as played; `fuzz-digest exclude-shapes`.

## [Unreleased] — 0.3.54, ruling ENGINE-2026-12-23-e7b-chosen-type-counts, E7b: the chosen type, counters and counted bonuses (schema v0.37, D88)
- The chosen creature type in a static's group and in a cast trigger's source, read from that object's own choice (607.2d).
- Counters with any plain name ("charge", "gold"): one store on the object, put by triggers, paid as a cost, gone on a zone change (122.1, 122.2).
- Static amounts `countersOn`, `attachedTo`, `sharesType` (611.3a, 613.4c); `removeKeyword` on a group until end of turn (611.2c, 613.1f).
- `castSpell` with `orCopied`: "whenever you cast or copy" (707.10). Card text for all of these.
- PlayerApi 1.10.0: `PermanentView.Counters` (additive).
- Nine deck cards pass check-card; shape files `b7b-*.json`; loader and manifest oracle compared on every one-step mutation of them.

## [Unreleased] — 0.3.53, ruling ENGINE-2026-12-23-e7a-triggers-abilities, E7a: triggers and abilities that do one more thing (schema v0.36, D87)
- Triggered abilities: one chosen target for `pump`, `grantKeyword`, `tap`, `addCounters`, `damage`, alone or in a list (603.3d, 608.2b).
- Triggered `attach` of this Equipment to the trigger object, or of the trigger object to a chosen target (701.3a-b, 301.5c).
- Activated: "another target creature you control", `addCounters` on a group, `createToken`. Spell lists: `search` by the target's controller.
- Loader fix: `damage` to each creature as a selector was refused although the manifest and checker allowed it since v0.27.
- check-card: helper creature beside a static (F1); a lord's second copy is judged by its selector, plus a plain creature that must stay out (F3).
- Card text: templates for all of the above; a card name keeps its capital inside a trigger sentence.
- Ten deck cards pass check-card; shape files `e7a-*.json`. PlayerApi 1.9.0 unchanged.

## [Unreleased] — 0.3.52, ruling ENGINE-2026-12-19-checker-gaps, E6c: checker and manifest gaps (no schema change, DSL v0.35)
- Manifest: spell `scry` now in `effectsImplemented` (`scry.you`, since 0.34); the loader treats a spell list starting with `scry` as a list (701.22a).
- check-card smoke: probe board gets a target of the kind the card's selector needs; draw-then-discard hand count follows the effect list; a second creature for "return a creature you control" ETBs.
- H1: Strength-Testing Hammer `compare` false with the creature still on the battlefield (ablation: an always-true compare fails it).
- Gameplay unchanged; capabilities diff: `effectsImplemented` (+scry, +scry.you) only.

## [Unreleased] — 0.3.51, ruling ENGINE-2026-12-19-batch6b, E6b: spell effects until end of turn, dice results tables (schema v0.35, D86)
- Spell lists: `pump`, `grantKeyword`, `untap` on a group (locked at resolution, 611.2c) or on the spell's one target; up to 3 effects.
- Spell target `targetArtifactOrCreature` (review G2: a word, not the general selector, because spell `targets` is a word enum).
- Effect `if` (608.2c): `is` of the target, `compare` of two amounts (Hammer; a gone creature reads last-known power, INT-53).
- `rollDice` `results` tables (706.3a, D86: the row is spliced into the run, so a pause in it resumes there); amount `diceResult`.
- Resolution effects: one creation path for target words, the trigger object and groups; one entry per keyword (613.7b).
- Cards: Heroic Intervention, Loran's Escape, Blacksmith's Skill, Call to Glory, Rile, Strength-Testing Hammer pass.
- 13 new tests (`Batch6bTests`, eight ablations), G1 (computed scry count), G3 (a Samurai that stops being one keeps +1/+1).

## [Unreleased] — 0.3.50, ruling ENGINE-2026-12-19-batch6a-part4, E6a part 4: scry (schema v0.34, D85)
- Effect node `scry` (701.22a): spell and triggered effect lists, and a triggered ability's one effect; `count` may be computed.
- `ScryRequest`/`ScryResponse` (PlayerApi 1.9.0), one `LibraryScriedEvent`; scry 0 is nothing (701.22b); a short library looks at all.
- Hidden: only the scrier's seat is asked and learns the cards; previews leave a scry trigger out (I24). 701.22c refused by name.
- Review F1: links ended by one event return their cards in one batch (610.3d). F2: a blink's multi-exile is one event (603.10a).
- Review F3: citations fixed (610.3b for a trigger whose source left; "immediately" is 610.3).
- Cards: Imperial Oath passes; Loran's Escape waits for its grant half (E6b); Path of Ancestry not built (report).
- A spell list that starts with `createToken` registered its token twice (found by check-card); the loader keeps one.
- 9 new tests (`Batch6a4Tests`, three ablations, one leave script); version pins updated.

## [Unreleased] — 0.3.49, ruling ENGINE-2026-12-18-batch6a-part3, E6a part 3: zone returns, blinks, linked exile (schema v0.33, D84)
- `moveZone` targets a card in your graveyard (to hand or battlefield), "this card from your graveyard to your hand" (activated, `zone: graveyard`), sacrifice-a-land cost.
- Blink: exile target creature you control, then return it (`ref: movedByPreviousEffect`, `under` you/owner, optional `delayUntil: endStep`); "any number of targets" (`quantity: upTo`).
- Banishing Light: exile until this leaves (`until: sourceLeaves`); exile links rebuilt from two new events, one watcher, delayed return trigger (610.3, 603.7).
- Cards: Cloudshift, Eerie Interlude, Buried Ruin, Haven of the Spirit Dragon, Banishing Light, Ironsoul Enforcer, Earthquake Dragon pass; Forge Anew's ETB only (card stays refused).
- PlayerApi 1.8.0 (`TargetSelectionRequest.Min`/`Max`, cost kind "sacrifice"); manifest key `zoneReturns`.
- 13 new tests (`Batch6a3Tests`, three ablations, two leave scripts); version pins updated.

## [Unreleased] — 0.3.48, ruling ENGINE-2026-12-18-batch6a-part2, E6a part 2: discard as a cost and an effect (schema v0.32, D83)
- Spell field `additionalCosts` (discard, `count`): paid first while casting (601.2h, choice after targets, before mana); unpayable → not offered and refused (I15); cancel undoes it.
- Effect node `discard` (701.9) in spell and trigger lists; `DiscardRequest.Reason` names it. Triggered `moveZone` of a `chosen` permanent to hand (608.2c) asks the new `ChooseObjectsRequest`.
- List shapes `destroy.targetPermanent`, `createToken.you` / `.targetController` (and `tapped`) in spells. PlayerApi 1.7.0 (`AbilityCostChoiceRequest.SpellObjectId`).
- Cards: Big Score, Seize the Spoils, Thrill of Possibility, Tormenting Voice, Mask of Memory, Beast Within, Gruul Turf pass the checker.
- O-50 closed: activations offer every legal target; an unaffordable one is refused at its choice (retires D68 (2)).
- 12 new tests (`Batch6a2Tests`, one ablation, two leave scripts); version pins and five older tests updated; manifest keys `spellAdditionalCosts`, `chosenObjects`, `effectLists.shapesSince`.

## [Unreleased] — 0.3.47, ruling ENGINE-2026-12-18-batch6a, E6a part 1: destroy any permanent type (schema v0.31, D82)
- `destroy` takes `targetPermanent`, `targetArtifact`, `targetEnchantment` (v0.31) in spells, activated and triggered abilities:
  one rule for every permanent type (701.8a, 115.1; indestructible survives, 702.12b); `optional` works in a trigger.
- Cards: Duergar Hedge-Mage, Argentum Armor, Hoard-Smelter Dragon pass the checker whole; Beast Within waits for part 2.
- Part 2 (discard cost and effect, scry, returns and blinks) is a walkthrough, `docs/walkthroughs/2026-12-18-batch6a-part2.md`.
- 8 new tests (`Batch6aDestroyTests`, one ablation); 11 version pins and 3 tests updated for 0.3.47 / v0.31; manifest key
  `targetWordsSince`; the manifest oracle gates a word by its first MINOR.

## 0.3.46, ruling ENGINE-2026-12-18-batch5, go-ahead 13a79f7: card batch 5 part 2 (schema v0.30, D81)
- Effect lists of up to 2 in spells and triggered abilities, run by the one effect runner; `ifYouDidNot`; `ref targetController`
  (last-known). Swords to Plowshares (INT-48), "if you do"/"if you don't" (INT-49, 118.12, 608.2d: impossible = not done).
- The Reaver Cleaver (player-or-planeswalker recipient; "that many" Treasures from the damage dealt), Scourge of Valkas,
  Warstorm Surge (`statOf` trigger object, LKI), Dragon Tempest (`grantKeyword` on the entering object). Vrondiss loop test.
- Fix: a damage trigger's `createToken` count `eventAmount` was read as 1 and not stamped on the self path.
- Reviewer tests: optional action impossible when reached; Takeno's bonus on a Samurai made by another effect (+ ablation).

## 0.3.45, ruling ENGINE-2026-12-18-batch5, walkthrough go-ahead (PR 20): card batch 5 part 1 (schema v0.29, D80)
- A `modifyPT` static's power/toughness may be an amount (layer 7c, read on every look): `count` (Blackblade Reforged) and new
  `keywordValue` (Takeno: the sum of every bushido instance, declared approximation). Static `affected` may be a filtered group
  ("other Samurai creatures you control"). Manifest: `staticAmountNodes`, `filteredAffected`, `replacementSource` (Torbran's
  `colors`, already read since 0.28; `amountSource` stays the watcher's).
- Checker: Opal-Eye (defender) is not sent to attack; a dealsDamage watcher's `amountAtLeast` is driven (Dragonborn Champion);
  an `addDamage` smoke probe (Torbran); Reliquary Tower's hand size is checked. `ManifestOracle` reads `manaPatternPhyrexian`.
- CI test job timeout 45 to 75 minutes. O-51 holds D79's limits. INT-48/49 recorded for part 2. Part 2 (lists, "if you do",
  Swords, Reaver Cleaver, Vrondiss) is left for a fresh session (HANDOFF).

## [Unreleased] — 0.3.44, ruling ENGINE-2026-12-18-batch5a, walkthrough go-ahead: 616.1f for draws, life and moves (schema unchanged, D79)
- Draws, life changes and non-entry moves are replaced one application at a time (D76's step loop, now shared): each step
  re-checks what applies, a newly applicable replacement is offered (616.2), and a new set of two or more is asked again.
  Closes O-26. Moves a replacement could send onto the battlefield, and commander events, keep their pass (declared limit).
- INT-46: "draw two instead" and "skip that draw" give 0 cards in either order; the drawing player still chooses.
- `TestRestore0341` removed; `TestTriggerConditionIgnored` pinned by a test. PlayerApi 1.6.0 and capabilities unchanged.
- Own bug: a re-ask for a death in an SBA pass tripped the D1 trap; the mark now follows the new request.
- Tests: `E5aOrderTests` (both orders; ablations `TestStepAblation` NoRecheck, NoReask).

## [Unreleased] — 0.3.43, ruling ENGINE-2026-12-18-warnings-cleanup: build warnings cleanup (schema unchanged, no behaviour change)
- 54 build warnings to 0 in both projects and the single-assembly build; all three `.csproj` files now set
  `TreatWarningsAsErrors`, so CI's builds fail on any new warning.
- Engine: `Costs.cs` three `src?.` on a value TryGetValue just proved non-null (CS8602); `DslV06.cs` the
  `CostReductionGenericOnly` const folded into the coloured-reduction check (CS0162, same check); `TestRestore0341`
  and `TestTriggerConditionIgnored` are properties (CS0649 in the single-assembly build; neither is ever set).
- Tests: `Assert` messages take `string?`, `Assert.NotNull` tells the compiler its value is non-null, duplicate
  `using`s and the unused `castExample` removed, the rest fixed at the line. Fuzz digest byte-identical to 0.3.42.

## [Unreleased] — 0.3.42, ruling ENGINE-2026-12-17-batch4, review 3e69875: card batch 4 (schema v0.28, D76–D78)
- 17 cards: Torbran, Opal-Eye, Worship, Dragonborn Champion (damage stages, 616.1 re-check and re-ask; O-26 narrowed),
  Ghostly Prison, Norn's Annex (attack costs 508.1h; Phyrexian mana 107.4f; O-45 narrowed), Grappling Hook (block
  requirements 509.1c), Rule of Law, Silence (can't cast), Genji Glove (extra combat 500.8), Norika (cast from graveyard),
  Eiganjo, Desert, Goldspan Dragon, Reliquary Tower, Blade of Selves (myriad 702.116a), Thorin (reflexive trigger 603.12).
- PlayerApi 1.6.0: `AttackCostRequest`, `ChooseSourceRequest`, HybridAs "P", block `Requirements`/`MustObey`/`Suggested`,
  `OptionalEffectRequest.ForPlayer`, `AbilityTargetsRequest` Min/Max (PLAYER_API §4d).
- Fuzz: batch-4 cards join the pool (seed % 8 == 5); digest moves; `restore-0.3.41` gives 0.3.41's. Reaver Cleaver → E5,
  Lorehold Archivist → E8. Tests: `Batch4*Tests`.

## [Unreleased] — 0.3.41, ruling ENGINE-2026-12-17-combat-preview + credit-rules, review bb8ae06: combat preview (schema unchanged, D67, I24)
- PlayerApi 1.5.0: `PreviewCombat` / `PreviewBlocks` play a proposed combat in a sandbox engine (redacted state, log copy,
  fixed random stream) and return damage, deaths, life, commander damage and poison per creature and player; defaults named
  in `Choices`; hidden/random reads, unanswered requests and budget stops are `Flags`. New invariant I24.
- Menace: every "can't be blocked except by N or more" minimum enforced by the engine (retires D7); fuzz digest moves at 2 of
  1000 games, both at a menace-short block; `restore-0.3.40` gives 0.3.40's digest.
- Surface: `AvailableAction.IsManaAbility`, `TargetsRequired`, `CardFactsView.EntersTapped` (never serialized); O-39 closed.
- Checker F4: `loyal_squire` fail → pass (the only verdict change across `src/cards.json`).
- Process: HANDOFF.md budgeted (tools/state-budget in CI), archive in docs/archive/handoff-archive.md.
  Tests: `PreviewTests`, `MenaceTests`, `PlayerSurface15Tests`, `F4CheckerTests`.

## [Unreleased] — 0.3.40, ruling d4d8d32-treasure-cancel, review 0848ff3: Treasure pays, refusal, cancel (schema unchanged, D75)
- Mana sources: a mana ability costing {T} and/or "sacrifice this" (a Treasure) counts for `Affordable`/`ManaPlan` and is a
  `ManaSourcesRequest` option, sacrificed last; `Sacrifices` on `ManaStep`/`ManaSourceOption`. Sir's case: Plains + Treasure
  pay a {1}{W} Equipment.
- Refusal: a cast or activation nothing can pay for is refused at its start with one message (cost, pool, sources); a cast
  target that makes it unpayable is refused at the target prompt, which stays open; target-dependent reductions are checked at
  the chosen target. The engine never leaves an unpayable payment request pending (`ValidateState`).
- Cancel: PlayerApi 1.4.0 `DecisionRequest.Cancelable` (never serialized) and `CancelResponse` on every step of a staged cast or
  activation; the fuzz agent tries other targets after a refusal and cancels when all are refused. Fuzz digest moves
  (`restore-0.3.39` switch gives 0.3.39's). Tests: `TreasureCancelTests`.

## [Unreleased] — 0.3.39, ruling 72e517c-card-text, review 191d33b: card text and search names (schema unchanged, D74)
- Card text (`Describe`): every ability part of every deck card has a sentence (activated and hand abilities, granted abilities,
  tokens, computed amounts, triggers, statics, replacements); ~20 wrong sentences fixed; a gap fails `CardTextCoverageTests`.
- PlayerApi 1.3.0 (additive, never serialized): `AvailableAction.Sentence`, `AbilityTargetsRequest.Sentence`,
  `SearchLibraryRequest.Sentence`, `CardDefinitions` on search/arrange/assign requests, `CardFactsView.Abilities`; stack items
  read the menu sentence. `Purpose`/`Description` keep their 0.3.38 log bytes: fuzz digest unchanged.
- Release: `Deterministic` + `IncludeSourceRevisionInInformationalVersion=false`, `BUILD.txt` per dist folder, `dist-check`
  CI job, actions pinned by SHA, `permissions: contents: read`.
- Tests: `CardTextTests`, `CardTextCoverageTests` (+ golden `deck-card-text.txt`, decks of relay compiler-decks-87975a7),
  `SearchNamesTests` (P2 included).

## [Unreleased] — 0.3.38, rulings 72e517c-batch3, 41a321a, 41a321a-double-strike: card batch 3, lands and entering (schema v0.27, D71-D73)
- Entering: choices as a permanent enters (reveal, copy, creature type, colour; 614.1c-e, 707.5), `optionalCost` reveal / pay life,
  `unless` opponents, scope `other` entries, entries apply to tokens (D41 exclusion lifted, O-16 closed); reveal is log-only (O-46).
- Mana (D72): restricted and rider piles (`spendOnly`, `rider`, 106.6), `couldProduce`, `combinations`, hybrid costs (107.4e);
  an unknown symbol (Phyrexian, O-45) is `Unimplemented`. Faces and transform (D73, 712, 701.28). `activateIf` any selector.
- Selectors/effects: `anyKeywords`, `notKeywords`, `attackedThisTurn`, attacks `atLeast`, each target, random target, damage to
  each [selector]; `eachCreatureOpponentsControl` kept as a manifest-marked alias. Double strike + first strike (510.4, 702.4c-d).
- Fixes: K5 Chromatic Star colour; checker smoke §7.1; menace lone blocker found (O-48); schema-diff (anyOf, wrapped enum); mana
  plans with tagged mana (seed 51) and rider sources; describe `unless` opponents. PlayerApi 1.2.0 (Chosen, Transformed, reveals).
- Tests: `B3*` groups, `Test_B3_VersionGates`, fuzz seed % 8 == 3; INT-27..36; O-45..48.

## [Unreleased] — 0.3.37, ruling 6233943: card batch 2, triggers, counters, trigger targets (schema v0.26, D70)
- Triggers: `castSpell` (reads the spell as cast; a copy never triggers), `becomesTapped`, `becomesTarget` `by` (601.2i/602.2b/
  603.3d; copies and retargeting refused, O-44), attacks `alone`, `entered` tapped/untapped, `triggerPlayer`, `interveningIf` any
  selector, `controls` `atLeast` (rechecked at resolution), selectors `attachedBy` and `anyOf`.
- Effects: triggered `addCounters` (p1p1 and hone, 122.1j) on self, the trigger object, the equipped creature, a group or a chosen
  target of any controller (closes O-30's target half; ward paid at placement, unaffordable targets not offered, 603.3d); damage
  `source` triggerObject and `eventAmount` (damage after prevention).
- Fixes: batch 1 check-card smoke A1/A2/B1/C1; group pump with a word rode whole in the oracle but not the checker (verdict change).
- PlayerApi 1.1.1 (F3 untargeted activations; trigger targets of any controller). Keyword `valuesSince` (shroud, cant_be_blocked 0.25).
- Tests: `B2TriggerTests` (15), 20 shape files, fuzz seed % 8 == 0; INT-24..26; O-43, O-44.

## [Unreleased] — 0.3.36, ruling 3e2c7b6: card batch 1, Equipment and keyword grants (schema v0.25, D69)
- Keywords: protection from colours / outside the commander's identity (702.16; targeting, attaching + 704.5n, blocking, damage),
  shroud, landwalk, granted ward with a cost, `cant_be_blocked`; one `WhyUntargetable`, one `WhyCantBlock` (O-30 partly).
- Statics: `while` host / turn / controls a selector (layers 5-7), `affected` self, `zone` graveyard (Anger), `grantAbility`
  (layer 6; granted {T} obeys the host's 302.6), `changeTypes` on the equipped creature; equip qualities (702.6c); activated `tap`.
- Triggers: blocks/becomesBlocked `partner`, effects on the trigger object, attach-then-grant (chosen target), group pump (611.2c).
- Fixes: a static's `while` read "you" as the affected object's controller (109.5: the source's); F3 untargeted activations pay
  while paying (601.2g); version gates for `turn` in `while`, triggered `destroy`/`grantKeyword`, host `changeTypes`.
- Tests: `B1ProtectionTests`, `B1ConditionTests`, `B1GrantTests`, `ManaDuringPaymentTests` F2-F4; INT-21..23; O-42; fuzz seed % 8 == 4.

## [Unreleased] — 0.3.35, ruling deb93ed-card-pool: Equipment attaches itself by a trigger; spells on target creature (schema unchanged)
- 301.5b/701.3a: a triggered `attach` with `attachment` {self: true} and `to` a chosen target (manifest
  `triggerTarget.implementsAlso`): new `CardEffect.AttachSourceTo`, resolved through `ResolveAttach` (I20); 603.3d, 608.2b,
  301.5c as for the 0.3.28 direction. `supertypes` joins `triggerTarget.fields` (Mithril Coat); the view now carries them.
- 611.2c/613.4c: spellTriples {grantKeyword, targetCreature} and {pump, targetCreature} (fixed integers, until end of turn).
- `AttachToTargetTests` (6 scenarios, ablations IgnoreSupertypes / NoResolutionRecheck); check-card drives a pump spell; the
  reference oracle reads `implementsAlso`. `Test_TG_Loader...`: a `supertypes` attachment now loads (was Unimplemented).
- Contract: `verdicts-random-2000.jsonl` line 251 (schema-invalid) now names `Structure` first (was `Position`; O-8).

## [Unreleased] — 0.3.34, ruling 84d2701: mana abilities while paying (`PlayerApi` 1.1.0, D68; schema unchanged)
- 601.2c/601.2g/605.3a: an activation offers the targets the pool plus the payer's {T}-only mana sources pay for (was: the pool
  alone; Dwarven Mauler hid Dáin from Basilisk Collar's equip). When the pool can't pay the locked total, the new
  `ManaSourcesRequest` asks which sources to tap (with a suggestion); the choice is committed first, with the sources' usual
  events. Casts get the same step. Never asked when the pool already pays. `EngineManaPayment.cs`; `PLAYER_API.md` §4a.
- Declared approximations (D68): unaffordable targets are left out until cancel exists (O-15); mana abilities with other costs
  are not used while paying. A leave that removes a source re-asks, or reverses the action (734.1).
- `Test_CM2_TargetBeforePrice_TwoMana_EquipThreeOffered`: the bear is now offered when an untapped land tops up the pool.
  Test drivers answer the new request (fuzz agents: a seeded pick); the leave test has a scripted `ManaSourcesRequest` setup.

## [Unreleased] — first-turn draw in multiplayer (no ruling; user request 2026-12-10; no version cut, manifest unchanged)
- 103.8a/103.8c: only a two-player game skips the first player's first draw; with three or more players nobody skips it
  (`Engine.cs`, the draw step). Before, the first player skipped it in every game, so four-player games gave player 0 one
  card fewer. Tests `Test_103_8a_TwoPlayer_FirstPlayerSkipsFirstDraw`, `Test_103_8c_FourPlayer_NoPlayerSkipsFirstDraw`.
  Two-Headed Giant (103.8b) is not supported. Game logs of 3+ player games change from turn 1 (one more draw event).
- Seeded tests moved by the extra draw: `Test_CA_Dain_EachOpponentTakesTheDwarfCount` seed 9101 -> 9111 (its setup fetches Dain
  from the library; with the new draw order he was in hand); the leave test gets a forced `AbilityManaPaymentRequest` setup
  (random games reached that kind once before, none now).

## [Unreleased] — .NET 10 (no version cut: engine stays 0.3.33, manifest unchanged; user decision 2026-12-05)
- All three projects and CI target `net10.0` (LTS; .NET 8 is out of support). D66. No code change; suite, fuzz and manifest
  unchanged. The 0.3.33 `dist/` folders stay .NET 8; 0.3.34 is the first .NET 10 one.

## [Unreleased] — 0.3.33, ruling 72600a6: release folders, the merge rule, player surface 1.1 walkthrough (no code change)
- `dist/engine-player-0.3.33/` and `dist/engine-checkcard-0.3.33/` built from `91fe4d6` (code tree of `3046746`); a second clean
  publish was byte-identical; `SHA256SUMS` list every file, README included. The 0.3.32 folders are replaced (ruling 767b7d2).
- `CLAUDE.md`/`CONTRIBUTING.md`: the review thread merges a pull request (merge commit) once its verdict approves and CI is green.
- `docs/walkthroughs/2026-12-05-player-surface-1.1.md`: the combat preview (a redacted sandbox, I24 proposed, D66 at build) and
  asks 1, 2, 4, 5; findings F1 (605.1a library clause misses search, O-39), F2 (704.5c not checked, O-40).

## [Unreleased] — 0.3.33: cards with more than one card type (ruling 5d9d7e3; schema unchanged, v0.24)
- 300.2: a card is the set of its printed types. `CardKind`/`Kind` removed (D65); `Is*` read `Types` (never empty after load).
  Any non-empty set of Artifact/Creature/Enchantment/Land loads; Instant/Sorcery alone; Kindred still unknown. The list is read
  as a set (a type written twice counts once, as before). Manifest `v06.cardTypeSets` (the only addition).
- 302.6 on the land-mana path (`ManaTapSick`, derived creature status): a Land Creature or animated land that came under your
  control this turn is not offered, is rejected on submit, and is never in a `ManaPlan`. Haste excepts. Finding from step 1.
- `check-card` smoke order: Land, Creature, spell, other permanent; a land that is a creature is checked sick on entry.
- Tests: `MultiTypeTests` (19: loader, manifest, 301.5c and O-30's triggered attach, 704.5n, 305.9, selectors, 302.6 x3 with
  PlayerView, 613.8a both orders; 7 ablations). Fuzz: one card of each combination in seeds % 8 in {1, 2}.
- Process: `CLAUDE.md`/`CONTRIBUTING.md` move to branch + pull request (ruling 5d9d7e3 step 3).

## [Unreleased] — 0.3.32: the player surface 1.0.0 (rulings f6a4b8c step 2, f6653ff; schema unchanged)
- `PlayerApi.Version` 1.0.0, `docs/PLAYER_API.md`: `PlayerSeat` (View, Pending, Submit for its seat only, CardFacts), runner-only
  `ViewFor`/`PendingFor`/`Status`/`VerifyReplay`; `PermanentView` with combat (`AttackingPlayer`, `BlockingAttackers`). D64.
- `AvailableAction.Payable`/`Affordable`/`ManaPlan` (`[JsonIgnore]`, `ManaStep`); activations that need mana first offered with a
  plan of {T}-only sources (logged request lists grow; the fuzz bot skips them, games unchanged).
- Rejections for an action not on offer naming a hidden id: one generic message. `State`, `Test*`, staged accessors internal.
- `LogToJson` writes `\n` on every platform. `fuzz-digest` command (the reports' per-seed digest). Capabilities: `engine` only.
- Tests: `PlayerSurfaceTests` (non-interference, routing, probes, facts, agreement, new offers only grow logged requests,
  status/replay, line endings; 4 ablations). Bots (fuzz, leave) skip not-payable activations. `DeckGameTests`: the engine stamp
  is compared with the vendored relay's (0.3.31; DSL stamp still strict).
- `dist/` keeps `engine-checkcard-0.3.32` (SHA256SUMS now lists README.md) and the new `engine-player-0.3.32`.

## [Unreleased] — 0.3.31 + slice 6: the four-deck game (ruling eb69afd; tests only, no engine code, no version cut)
- The compiler's four decks (relay `compiler-decks-cb453d1`) vendored byte-for-byte in `src/MtgEngine.Tests/decks/`; the first test
  checks the relay's SHA256SUMS.
- R-5(b), first piece: all 66 compiled cards load and pass check-card; each list sums to 100; stamps 0.3.31 / 0.24.
- Stand-ins: unsupported lines → basics of the commander's colours (alternating for two); commanders are never replaced.
- Four-player game (Dáin, Frodo, Konda, Vrondiss), 40 life, command zone, the fuzz's random decisions: seeds 0-9, ValidateState
  every step, replay equality, each seed run twice with the same log digest. `FuzzTests.RandomDecision` (the switch, extracted).
- Harness fix (seed 7): the bots now price an Adventure before casting it; the 1000 fuzz games are byte-identical.
- Commander scenarios from the compiled cards: Frodo (attach on entering; prevented on your turn, dealt on theirs), Dáin, Vrondiss.

## [Unreleased] — 0.3.31: prevention by origin, "prevent all", the `turn` gate (Frodo; ruling 767b7d2, schema v0.24)
- 615.10 vs 615.7: a permanent's prevention applies to each event and is never counted; only a resolved spell's is a shield (D63).
  Behaviour change with no schema change (level-1 fix); 12 pinned tests and the fog_shield/peace_watch outcomes moved (report list).
- `preventDamage` `amount: "all"` (never counted, either position); `while` `turn` (you | opponent) on damage replacements, read
  through the derived controller when the damage would be dealt (I23). Frodo end to end, both turns, control change, leave.
- Zero-amount events pinned: is dealt / deals damage triggers, lifelink, deathtouch, marked damage, commander damage (903.10a).
- Delayed triggers: `optional` and `search` are named Unimplemented; manifest `delayedTriggers` (oracle agrees). 704.5h comments.
- Checker: Force of Savagery (enters, dies to 704.5f) and Kongming (legend rule killed the buddy copy) pass; turn-gate probes.
- Schema v0.24 (minor); manifest `prevention`; `dist/` keeps only `engine-checkcard-0.3.31`.

## 0.3.30: rolling dice + Vrondiss end to end (ruling 348cdd9, schema v0.23)
- Effect `rollDice` ("roll N dS", 706): the result comes from the seeded stream and is logged as one `DiceRolledEvent` (I8, like a
  shuffle); the natural result is the logged value (706.2/706.3 not yet; O-32). Triggered and activated abilities; spells: Unimplemented.
- Trigger event `rollsDice` ("whenever you roll one or more dice"): once per roll instruction, however many dice (scopes you, each).
- Triggered "deal N damage to itself" (`damage.self`, gated since 0.23 by `triggerShapesSince`; older verdicts unchanged).
- Vrondiss: roll d20 -> optional 1 damage to itself -> enrage -> optional Dragon Spirit, yes and no answers; replay equal.
- Schema v0.23 (minor, `+rollDice`, `+sides`); manifest keys `triggerShapesSince`, `effectsImplementedSince.rollDice`.
- Fuzz: dice cards only in seed % 8 == 6; 875 of 1000 game logs byte-identical to 0.3.29, the 125 others are exactly those seeds.
- Tests: `DiceTests` (ablations TriggerPerDie, IgnoreScope); `EngineDice.cs` new. Checker: `dist/engine-checkcard-0.3.30`.

## 0.3.29: "you may" (ruling 55a36c4 slice 4b, schema v0.22)
- Effect flags `optional` ("you may") and `ifYouDid` ("if you do"): one `OptionalEffectRequest` asked as the effect is reached on
  resolution (603.5, 608.2c-d; D61). No question when every target is illegal (608.2b). A "no" is a logged decision.
- Implemented in triggered (`optional`) and activated abilities (`optional`, `ifYouDid`); spells: Unimplemented. Constraint
  `ifYouDidNeedsEarlierOptional`. Declared approximation: asked even when the effect would do nothing.
- Vrondiss and Frodo load and run with "you may" (yes and no). Fuzz: two "you may" cards in seed % 8 == 5; both answers reached.
- Schema v0.22 (minor, `+optional`, `+ifYouDid`); v0.6–v0.21 verdicts unchanged. Manifest key `optionalEffects`.
- Tests: `OptionalEffectTests` (ablations NeverAsk, IgnoreIfYouDid); a LeaveForced row.

## 0.3.28: targets for triggered abilities + triggered attach (ruling 55a36c4, schema v0.21)
- A triggered ability's target is chosen as it is put on the stack (603.3d; asked only with several legal targets, removed with
  none) and checked again on resolution (608.2b). Triggered `attach` ("attach target Equipment ... to it", 701.3a–c; D60).
- Selector `stats` is evaluated (it was vocabulary only). Fixed on the way: a trigger's target was rechecked against the card's spell
  targeting before its own selector.
- Schema v0.21 (minor, manifest keys `triggerTarget`, `positionsSince`); v0.6–v0.20 verdicts and causes unchanged.
- check-card: reach blocker for a flier's becomes-blocked/is-dealt-damage trigger; a 603.3d removal counts as triggered.
- Tests: `TriggeredTargetTests` (ablations IgnoreStats, NoResolutionRecheck, ReattachSameHost); a LeaveForced row.

## 0.3.27: tokens from triggers (ruling 708cf4d, schema v0.20)
- check-card compares a spell's computed amount (read with `Amounts.Evaluate` before resolution), not its fixed value (27
  corpus cards wrongly failed; compiler finding 1 at 095205a).
- `createToken` in a triggered ability (colours, keywords, computed count); a token's own `abilities` (111.3, the card's ability
  list and tables, D59); effect `sacrifice` on the ability's own source (701.21a).
- Schema v0.20 (minor); v0.6–v0.19 verdicts and causes unchanged (new manifest key `effectsImplementedSince`).
- Not built: a triggered `attach` (Frodo): triggered abilities take no targets yet (a new decision during trigger placement).
  It and "you may" are in `docs/walkthroughs/2026-12-03-you-may.md`. "Mana value 2 or 3" is already `stats`.
- Tests: `CheckCardAmountTests`, `TokenTriggerTests` (ablations: fixed amount, token colours, token abilities, sacrifice).

## 0.3.26: commander trigger events (ruling 684f7ce, schema v0.19)
- New trigger events, self and watchers: `blocks` (509.3a), `becomesBlocked` (509.3c, once however many block it), detected from
  the logged declaration (509.3f); `isDealtDamage` (once per damage event, 603.2c/510.2; prevented damage none, 603.2g). INT-20.
- One ability, several events: `trigger.orOn` (603.2c; at most once per occurrence). Triggered `pump` on its own source runs the
  activated pump path. Keyword `bushido` N is that triggered ability (702.45a/b). D58.
- Schema v0.19 (minor): events/`bushido` valuesSince, `orOn`/`n` since, manifest `effectsSince` (triggered pump); v0.6–v0.18
  verdicts and causes unchanged. Fixes: `watcherSourceNeedsWatcherEvent` lists `firstMainPhase` (tables over-promised it);
  check-card drives block/damage events and attack/combat-damage watchers (they failed as "never placed" since 0.3.8).
- Tests: `CommanderTriggerTests` (10, four ablations), the LKI read of a target that left; A2 gate names its input on failure
  (O-23); `docs/BLOCK_MAP.md` at 0.3.26.

## 0.3.25: computed amounts (ruling 9571415, schema v0.18)
- An effect amount can be computed when the effect is applied (608.2h, INT-19): `count` (`times` each), new `greatest`/`total`
  (a stat among a selector), `statOf` source/target (current information, else LKI from the logged move). 107.1b: negative = 0.
- Every amount effect: damage, gain/lose life, draw, +1/+1 counters, token count, pump power/toughness; spells, activated and
  triggered abilities. One reader, `Amounts`, also behind counted cost amounts (`per`, `totalManaValue`). D57.
- Schema v0.18 (minor): kinds implemented from v0.18 only (earlier files keep their verdicts), `greatest`/`total`, pump amounts;
  manifest `amount.computedSlots`/`computedOwners`. `triggerObject` Unimplemented by name.
- Fix found on the way: damage/life-loss helpers ignored their tail for an amount of 0 (never reached before: amounts were >= 1).
- Tests: `ComputedAmountTests` (14, three ablations) incl. Dáin's count, count taken once, LKI, 107.1b, the 608.2b fizzle.

## 0.3.24: command zone part B (ruling 04ed6c9)
- 903.9b: a commander that would go to its owner's hand or library, a draw included (INT-17), may go to the command zone
  instead. A rules-made `commanderReturn` candidate; the replacement pass can stop for the owner's answer
  (`CommanderZoneChoiceRequest`, rule `903.9b`) and commits nothing until it has it; the controller orders (INT-18). D56.
- Declared approximations: a redirected draw is a replaced draw (no draw fact); after a "no", re-offered only once a later
  replacement changed the event (Q5). 903.9b may apply more than once (614.5 exception).
- Replacement ability index 62 is reserved (`ReplacementEngine.CommanderReturnIndex`): a card with 63+ replacement abilities
  is rejected by name at load. Schema v0.17 unchanged.
- Tests: `CommandZonePartBTests` (19, five ablations) incl. both 616.1 orders, leave cases (d)/(e), the copy-effect key test;
  fuzz command-zone arm gains a tuck and `ret903_9b`; the leave test reaches a 903.9b request. O-25 retired.

## 0.3.23: command zone part A (ruling 4a1c595)
- Command-zone mode: `NewGameOptions.CommandZone` + `StartingLife` (903.6/903.7, 702.124b); commanders are card objects keyed
  at setup (`CommanderKey`, 903.3). Cast from the command zone with the tax, added before modifiers in `Costs` (903.8, 601.2f).
- 704.6d: new decision `CommanderZoneChoiceRequest`; a decline is `CommanderReturnDeclinedEvent`. 704.6c/903.10a: combat
  damage by a commander is stated on `DamageDealtEvent.CommanderKey` and summed per player. D55; INT-16 ("a commander" = any
  player's, never a copy). Name mode (D1) unchanged.
- Selector `token` legal at `effectCount` (cost-modifier counts); schema v0.17 unchanged (schema-diff: no bump).
- Tests: `CommandZoneTests` (19, six ablations), `TokenCountTests` (2); fuzz command-zone arm (200 seeds, CZ-REACH floors);
  leave test reaches `CommanderZoneChoiceRequest`; `ValidateState` checks commander keys, counts and records.

## 0.3.22: cost modifiers part 2 + printed colours (ruling 11dcff7)
- P1: printed colours come from the mana cost (202.2a/b) or the new v0.17 card field `colors` (colour indicator, 204), never
  `colorIdentity` (now `CardDefinition.ColorIdentity`, identity only). A Forest is colourless. Ablation `ColorsFromIdentity`.
- Schema v0.17: counted amounts `per` / `totalManaValue` (selector field `attacking`), `appliesTo: activated` with
  `keywordAbility` and `targeting` (position `costTargets`), ability field `costModifier` (W4). INT-15 (Embercleave, level 2).
- Targeted abilities are priced per target (601.2c before 601.2f): Equip {3} at Dwarven Mauler is offered with 2 mana (D54).
- P2: the runner's `StaticGuard` fails any test that leaves a static ablation or auto-answer flag set.
- Tests: `CostModifierPart2Tests` (16), ablations `NoLockIn`, `NoTargetFilter`; fuzz reach `costCounted`/`abilityCostReduced`.

## 0.3.21: cost modifiers part 1 (ruling d4391ad)
- Schema v0.16: ability kind `costModifier` (spells; increase/reduce a fixed mana amount; `affected` at new position
  `costAffected`, with new `colors`/`anyColors`; `turn`), card field `costModifier` (self). `{X}` mana costs named-rejected (W5).
- `Costs.cs` (D53, I11 extension): one total for casts and activations; increases before reductions, floor, then ward (INT-14,
  level 2); totals locked into the staging at the payment request (601.2f).
- Deck cards as v0.16 data: Pearl Medallion, Defense Grid, Dragonlord's Servant, Dragonspeaker Shaman, Goblin Anarchomancer.
- Tests: `CostModifierTests` (14), two Knights (603.6a, INT-4) with ablation `NoNewcomerWatchers`; fuzz pool shapes, reach
  `costReduced`/`costIncreased`. Checker 0.3.21 stocks the engine's total.

## 0.3.20: slice J part 4 (ruling 2d60a72)
- F1: a copy-target choice left with fewer live options than the copy needs after a leave isn't asked; the copy keeps the
  original targets and the tail runs once (INT-13).
- F4: an empty `ChooseCopyTargetsResponse` keeps all the copied spell's targets, unvalidated (115.7d, 707.10c; INT-13).
  Random players answer empty a quarter of the time. One existing test's "empty is rejected" case now uses two targets.
- F2: leave-test setup with one target seat; check after every call that a target request offers ≥ the required options.
- F3: the leave test fails above 180 s. Ablation tests for F1 (leave test) and F4 (hand test).
- Cost-modifiers walkthrough (`docs/walkthroughs/2026-11-28-cost-modifiers.md`), docs only.

## 0.3.19: slice J part 3 (ruling 8e30398)
- Part B walkthrough changes C1–C2 (every effect kind after a leave; tails without the stack object).
- Part B (D52): a player may leave at any waiting point. Staged work that isn't the leaver's continues and its request is
  re-raised (same id only if unchanged); the leaver's own resolution continues without them (INT-11); the turn carries on
  without its active player (800.4j). Leave-at-any-time test (2–6 players, every kind of waiting covered by reflection).
- INT-12 recorded (Cultivate's two cards are one event); 603.4 second-check test.
- Checker: the smoke stage stocks and pays an activated ability's colours (Leonin Sun Standard's shape).
- Checker republished: `dist/engine-checkcard-0.3.19/` (SHA256SUMS; a clean second publish was byte-identical).
- O-22 recorded (`PlaceOneTrigger` rechecks the intervening "if" on placement; repro in HANDOFF).

## 0.3.18: slice J part 2 (ruling a47c668)
- `CLAUDE.md`: .NET SDK setup line under Commands (user request via ruling a47c668 §0).
- Checker smoke mana (J item 4): the stage stocks a basic for every coloured pip of the card's cost (Wastes for `{C}`),
  plays the land the cost still lacks, and ramps until the exact cost is payable before each cast of the card. One-colour
  costs keep their old decks. The shapes behind compiler f68f4f4's 297 failures (multicolour, `{C}`, 5+ mana) now cast.
- Part A (simultaneous entry, D51): a search's found cards are one event. Each move's replacements see the state without
  the earlier entrants (not counted, not sources: 614.4, 614.12, INT-6); entrants' enters triggers queue after the last
  move (603.6a). J guard lifted; manifest `v06.searchLimits` removed. Engine 0.3.18, no schema change.
- Checker republished: `dist/engine-checkcard-0.3.18/` (with SHA256SUMS; a clean second publish was byte-identical).
- Part B walkthrough revised (docs only, ruling a47c668 B1–B6; stop for review): INT-11 recorded (608.2m).
- Block map (J item 7, docs): `docs/BLOCK_MAP.md`, the reviewer's 60 blocks vs the manifest (30 supported, 9 partial, 21 missing).

## 0.3.17: slice J part 1 (ruling d311b70)
- Guard (Bug A): a `search` that can put more than one card onto the battlefield is a named rejection until simultaneous
  entry is fixed; manifest `v06.searchLimits`. Cultivate, Rampant Growth and Arid Mesa still load. No schema change.
- J0 walkthrough (docs only): `docs/walkthroughs/2026-11-27-simultaneous-entry-and-leaving.md` (Bug A, Bug B).

## 0.3.16: slice I, library search (ruling 8217061; schema v0.15)
- Effect node `search` (CR 701.23/701.24) for spells, triggers and activated abilities: a general `filter` selector over
  library cards (`of: card`; types/subtypes/supertypes, new `anySubtypes` and `name`), `count`/`upTo`/`anyNumber` (701.23d
  forced find when no quality), `reveal`, `destination` or per-card `destinations`, `shuffle` after/beforePlacing (701.24b).
- Decisions `SearchLibrary`, `ArrangeLibraryTop`, `AssignFoundCards` (two found only, INT-10); fact `CardsRevealedEvent`;
  moves as one trigger group, staged across 616.1 pauses; one `LibraryShuffledEvent` carries a top arrangement. D50.
- The seven deck cards load as v0.15 data and pass the checker. Fuzz: three search cards in seed % 4 == 0.

## 0.3.15: slice H (ruling 2b38e8b)
- H1: lands get one intrinsic mana ability per basic land type in their derived subtypes (CR 305.6, 305.7; INT-9), so Plateau,
  Radiant Summit, Cinder Glade and a real-data Mountain tap for mana; layer 6 removes them (613.1f). Spelled-out copies fold on
  load (an engine Plains has one ability). Mana actions carry `AbilityIndex` (index 0 serializes as before). D49.
- `changeTypes` removing a basic land type is a named rejection (305.7's set form). Manifest `v06.intrinsicLandMana`; no
  schema version (`schema-diff` shows nothing). check-card activates each mana ability ("mana: {W}, {R}"); a land with a
  basic land type and no mana action fails. Plateau joins the fuzz pool. H2: walkthrough only (library search).

## 0.3.14: slice G (ruling eb03fc5)
- G0: a counterspell whose countered target's move paused (616.1) resumes its own move through the same destination
  decision, so a resumed Adventure counterspell is exiled with its permission (716.3d, I18).
- Schema **v0.14** (G1): selector `anyTypes`; spell `grantKeyword` with `keywords` on `targetArtifactOrCreatureYouControl`
  (until end of turn); spell damage to each creature your opponents control (one damage event, INT-5; a pause stages the
  remaining objects); trigger `firstMainPhase` (505.1a, your turn) and triggered `addMana` (not a mana ability, 605.1b).
  Manifest `valuesSince` gates enum values by schema MINOR. Bofur and Glóin load and play (GTests). D48.
- G2: check-card's Equipment smoke uses a colorless creature, so an Equipment of any color passes (Kor Halberd {W}).
- Checker republished: `dist/engine-checkcard-0.3.14/`. G3: walkthrough only (intrinsic land mana, 305.6/305.7).

## 0.3.13: slice F, adventurer cards (ruling 8fc04fd)
- Schema **v0.13**: card field `adventure` + layout `adventure` (CR 716). The Adventure is a second definition (`<id>::adventure`).
- `PriorityActionType.CastAdventure`; on the stack as an Adventure only the alternative characteristics (716.3b). A
  resolving Adventure goes to exile and its controller may cast the card from there (`PlayPermissionGrantedEvent`,
  `GameState.PlayPermissions`), never as an Adventure again (716.3d); countered/fizzled → graveyard. D46, D47, INT-8.
- Checker republished: `dist/engine-checkcard-0.3.13/`. Test hook `TestMoveObject`.

## 0.3.12: slice E1, tokens cease to exist (ruling f5a33fc)
- CR 111.7 / 704.5d: a token in any zone but the battlefield ceases to exist as a state-based action, logged as a 704.5d
  action plus `TokenCeasedEvent` (additive; EventSchema 2). Its zone-change triggers trigger first. 111.8 is a declared
  approximation, pinned (D45). Fixes O-19 (a sacrificed Treasure no longer stays in the graveyard).
- Mana-pool pin (106.4): mana survives priority passes and a resolving spell within a step.
- E2: Adventure walkthrough (`docs/walkthroughs/2026-11-27-adventure.md`), no code. E3: COMPILER_README says which
  manifest tables judge which files.

## 0.3.11: slice D (ruling 19f32e5)
- D0 (committed as 0.3.10): `check-card` runs the entry-replacement check on every permanent (lands too); the checker is
  published framework-dependent under `dist/engine-checkcard-<version>/` with `SHA256SUMS` (reads only its argument, I1).
- D1, schema **v0.12**: effect `addManaIdentity` ("one mana of any color in your commander's color identity"), a mana
  ability through the existing `ManaChoiceRequest`. INT-7: colorless identity or no commander → no mana; two commanders
  (`PartnerDefIds`, additive `GameCreatedEvent.Partners`) → combined. Command Tower and Arcane Signet load (D43).
- D2: createToken `predefined: "Treasure"` (111.10a, DSL data parsed by the loader, D44) and `colors` (R-2); artifact
  tokens enter through the same sink (I19). Treasure is a mana ability: {T}, sacrifice, one mana of any color, no stack.

## 0.3.10: slice C0 + C1, entry replacements (ruling 5a5c02b)
- C0: counters do not survive a zone change (122.2; MoveZone + 616.1 resume). Step/draw trigger `scope` honoured (F3): "your
  upkeep/end step" only in yours, "whenever a player draws" on any draw (controller = the ability's).
- C1, schema **v0.11**: `entersBattlefield` replacements, self scope: `enterTapped`, `enterUntapped`, `enterWithCounters`
  (p1p1, fixed; on the move event, 122.6), `unless` (controls/any/not; INT-6: state before the move, basic = supertype).
  Card-level `entersTapped` lowered to the same path. Synthesised, never stored (D41); chooser = player it enters under.
- Tokens ignore entry replacements (D41, declared); redirect order + 614.12 view approximations (D42). Manifest
  `entryReplacements`; `insteadPairings`/`replacesEvents` gain the new rows. Fuzz reach `enterMod`, `enterModPaused`.

## 0.3.9: stored-controller sweep + I23 (ruling 7a205ad)
- Every rules read of a permanent's controller goes through the derived (layer-2) controller: step/draw/enters triggers,
  combat damage source (lifelink), hexproof/ward, activation and mana permission, conditions, replacement scope + 616.1
  chooser, layers 5–7 "you" (approximation retired), LKI (`controllerIndex` now derived: log bytes differ when stolen).
- I23: IL scan with an allowlist (appliers, layer-2 derivation, construction, ablation seam), control and two decoys.
- 13 stolen-permanent site tests, nine group ablations. Fuzz reach `stolen` (floor > 0; zorvax_tyrant already pooled).

## 0.3.8: slice E2, attacks + combat damage (ruling b40c0c9)
- Attack watchers (one declaration = one event, INT-4 ext.); "whenever equipped creature attacks / deals combat damage to a
  player" (`relation: host`; Equipment controller, 301.5d). Combat damage step and damage instructions are groups.
- INT-5: unqualified "deals damage" once per event; "...to a player/opponent" once per matching recipient (self path changed).
- Schema **v0.10**: `trigger.combat`, `trigger.recipient` (position `damageRecipient`; permanent rejected by name).
  `selfScopedTriggerNeedsSelfSource` retired; +3 constraints.
- Fixes: a departing object's own dies/leaves trigger and damage triggers use the derived controller (603.3a); attack/block
  legality reads the derived controller (own B2 bug).
- Tests: E2Tests (10, 6 ablations, both orders in a combat step), fuzz reach `attackWatcher`/`damageWatcher`.
- Fix (pre-existing): an enters trigger's source is the permanent that entered, not its spell object (damage it deals counts).

## 0.3.7: slice E1, watcher triggers (ruling 4ff86d6)
- Triggers whose source is a selector over permanents ("whenever another creature you control dies") for dies, enters and
  leaves; detected once per event group (INT-4), look-back from S0 + logged LKI (603.10a), look-forward for enters (603.6a). I22.
- Schema **v0.9**: `selector.token`, `trigger.oneOrMore` (603.2c). Manifest `v06.watcherSource`; `relation` legal at
  `triggerSource`; constraints `watcherEventSourceIsPermanent`, `watcherSourceNeedsWatcherEvent`, `oneOrMoreNeedsWatcherSource`;
  `selfScopedTriggerNeedsSelfSource` narrowed to attacks/dealsDamage.
- Log bytes: `LastKnownInfo` + types/subtypes/isToken/attachments; `GameObject.isToken` (DECISIONS).
- Tests: 14 Perchance scenarios as games, I22 + 3 ablations, both-orders (616.1 pause inside destroyAll), loader rows + 3
  constraint ablations, fuzz reach `watcher`/`oneOrMore`. Own fix first: oracle reads `v06.unimplementedSubtypes`.

## 0.3.6: plain Enchantment (ruling 669541a)
- `Enchantment` card type (single-type, non-Aura): `CardKind.Enchantment`, the permanent-spell arm (303.2, 608.3). Its static,
  triggered and activated abilities need nothing new. No schema change (DSL 0.8).
- Subtype gate: an Enchantment with Aura, Saga, Class, Room, Case, Role or Background is Unimplemented by name
  (`enchantment subtype 'X' not implemented`); table `V06Tables.UnimplementedSubtypes`, manifest key `unimplementedSubtypes`.
- Constraint `spellBodyNotOnEnchantment` (added with the type, per the AE lesson).
- Oracle fix (reference oracle, test-side): the chosen-target slot is read by position, not field name, so `activatedTargets.attach`
  (slot `to`) is shape-checked there as in the engine. Test `Test_T1_Oracle_AttachToSlot_IsShapeChecked` (fails on the old line).
- Tests: `EnchantmentTests` (P1, P2 with two ablations, oracle test). Pins: card-type pin, 3 Perchance verdicts, engine version.
- Auras: walkthrough reviewed and sound, **parked** until after slice E (ruling 669541a).
- Corpus re-vendored (compiler 8ba2d48 via reviewer relay, sha256 6fd74559…, ruling 9b8ced6): 1965/2000 equal; 35 manifest-skew lines listed.

## 0.3.5: slice AE, Artifacts + Equipment (ruling f6ebf39)
- AE fix (own bug, found by the grid): constraint `spellBodyNotOnArtifact`. A spell body on an Artifact was accepted by the
  tables and the manifest oracle but rejected (Unimplemented) by the loader; now both say Constraint.
- T1 (ruling edb1cc6): constraint `equipNeedsEquipmentSubtype` (card scope): equip requires `Equipment` in the printed
  subtypes, else Constraint. Expected-diff lines 740, 1396, 1720 move from supported to Constraint. Ablation test added.
- `Artifact` card type (single-type); Equipment; equip (the v0.6 keyword expansion) as an activated `attach` (702.6a: sorcery
  timing, target creature you control, 608.2b recheck, 701.3b). State `AttachedTo`/`AttachTimestamp`, `AttachedEvent`, I20.
- 704.5n performed first in the 704.3 batch (pause/resume staging unchanged). 613.7e via `EffectiveTimestamp` at every
  ordering site (A2 digest unchanged). "Equipped creature" (`relation:"host"`) for `grantKeyword`/`modifyPT`.
- Contract: manifest `cardTypes` +Artifact, equip implemented, `attach` in activated, new keys `hostAffected` and
  `v06OnlyShorthands`; no schema change. Equip/host statics are v0.6+ only. Expected-diff: 6 manifest-skew lines.
- Tests: `AeEquipmentTests` (E1-E12, L1; 5 ablations; E9 both orders), `Test_Inv20_*`, artifact check-card driver, fuzz pool
  +AE cards (`attached`, `sba704_5n` reach). Pins updated: card-type pin, 4 Perchance verdicts, 3 V06 grid expectations.

## 0.3.4: D1 copy commit (CR 707.2)
- A permanent that is a copy (Clone's enter-as-copy) now offers and activates the copied object's activated abilities; it loses its printed ones (`AbilityDefOf` = `TryEffectiveDef`, layer 1). Layer 6 removal still applies after (613.1f).
- Readers changed: `TryAbility`, `AvailableAbilities`. Stack items and mana-ability runs record the effective definition id. No event shape change; logs of games without copies are byte-identical.
- Six tests (`CopyActivatedTests`), each with ValidateState + replay; both orders on the sacrifice pause. DSL and manifest unchanged except the engine version.
- Compiler corpus re-vendored (stamp 0.8, sha256 e7e2371b…): all 1,299 schema-valid lines equal; 253 schema-invalid lines differ in cause only (listed). Cross-check oracle now reads each line's stamp (fix to c5df5f9).
- 40 Perchance trigger scenarios (`PerchanceTriggerTests`, scenario file verbatim + 38-card v0.8 pool): every subject card is rejected by the loader (verdicts pinned; rejected cast + ValidateState + replay per scenario). No engine change.
- D1 Part A: an SBA pass that acts and leaves the state unchanged ends the game as a draw (INT-1, 104.4b; `GameEndedEvent`, Winner null). Bug trap `CheckSbaMark`.
- D1 Part B: layers 2/4 by one battlefield-wide 613.8a-c pass per state (`LayerPass`, memoised); INT-2 (a static's "you" is its source's running controller in layer 2). A2 gate re-recorded on applied lists (`tools/golden/a2-gate-partB-diff.tsv`).
- D1 Part C (704.3): one SBA check is one event: a `StateBasedActionsEvent` marker, the moves in battlefield order, then the losses (104.4a: two losses in a two-player game are a draw). Replacements look back at S0 (INT-3), as do the members' LKI and dies/leaves abilities (603.10a); their source retirements are logged at the batch end. `CheckSbaMark` also runs at every `SubmitDecision` return. New logs gain the marker; no applier changes, old logs replay as before. 13 tests (`D1SbaBatchTests`, 5 of them ablations).
- D1 cleanup: 704.5j groups legends by `DerivedController` (a control-changing static now brings legends together); the pre-0.6 loader rejects `createToken.supertypes` by name (it was a silent no-op; v0.6+ already rejected the field). Tests: `Test_D1Batch_LegendRule_UsesDerivedController` + ablation, reject-matrix row `u_stoksup`.
- T1 (ruling 8f3814e): pre-0.6 lowering no longer drops fields silently. Every field it would remove or overwrite (an effect field with no v0.6 slot or only a 0.7+ slot, extra `controls` condition keys, an existing `trigger.source` / static `affected`) rejects the card by name (`<node>.<field>`, cause Unimplemented); addMana `amount: 1` stays an identity drop. Audit against the v0.1-v0.5 schemas: the only schema-valid drop is `addMana.amount` (a v0.5 `amount: 2` used to load as one mana). No committed example, golden or corpus card changes verdict; two test fixtures that carried fields their node lacks were corrected. Tests: `T1LoweringDropTests` (5, incl. the audit and an ablation), reject-matrix rows `u_lmana2`, `u_lmanaor`, `u_sdrawx`. Manifest unchanged.
- I2 pins immutability (ten state members to `ImmutableArray<T>?`, same JSON); I11 pins `DependencyOrder` and `SbaStep` by behaviour/IL. Cross-check: cause compared on schema-valid lines only.

## 0.3.3: contract fixes (ruling 9be8fc7), DSL 0.8 contract fixes (ruling 9be8fc7), DSL 0.8
- Schema **v0.8** = v0.7 with `$defs/ability` an `anyOf` (F1: the `oneOf` double-matched every valid v0.6+ activated ability).
- `schema-diff` sees added/removed `properties` and combinator changes (R3); frozen diff files checked as subsets of live output.
- CI: Python `jsonschema` conformance step over every engine-accepted v0.6+ test card, `examples-v06/`, the compiler fixture (F1b).
- `contract/examples-v06/` (30 lowered examples + expected verdicts) and a README lowering section (F2).
- Loader rejects schema-invalid v0.6+ cards it used to accept: unknown card key (`v06.cardFields`), layout case (fixture finding).
- F3 oracle input contract stated; F4 `selfExcludes_definition` removed; F5 decoded-value comparisons (loader + oracle).
- 2,000-line compiler fixture cross-check; loader verdicts in `contract/oracle/verdicts-random-2000.jsonl`.

## [0.3.2] — slice B2 (ruling 7ed61a8-B2), DSL 0.7
- Effect lists on activated abilities (1..2, at most one targeted; 608.2c order); `StackItem.Effects`. Schema **v0.7** (MINOR):
  nodes `pump`, `grantKeyword`, `gainControl`, `addMana` `amount`/`orColors`; manifest `since`, `implementedEffectsMax`, `maxTargetedEffects`.
- Resolution-created continuous effects: `ContinuousEffectEntry.Origin/AffectedIds/ControllerPlayer/CreatedTurn` (611.2c locked set,
  613.7b own-Seq timestamp, 113.7a resolved controller); locked entries read neither controller nor types in 613.8 ordering.
- Mana abilities derived (605.1a incl. the library criterion): no stack (`ManaAbilityActivatedEvent`), `ManaChoiceRequest` after costs,
  painland `[addMana, damage you]`. Only the legacy land shape stays `produces`; a creature's `{T}: add` is now subject to 302.6.
- Fix in earlier work (B1, found in B2 verification): generic activated abilities ignored a layer-6 `removeAllAbilities` (613.1f).
- Fuzz reach: +`manaAbilityGeneric`, +`lockedEffect`. Golden logs and the A2 layer-order digest unchanged.

## [0.3.1] — CR 2026-11-06 pin, CR subtype table, slice B1

### CR pin move (no version bump; ruling 50fa442 Part 1)
- `RulesVersion.EffectiveDate` 2026-06-19 -> 2026-11-06 (official text supplied by the user, kept at `docs/cr/`, reference only:
  the engine never reads it, I1). Manifest `comprehensiveRules` changes. Cited-rule audit: `docs/cr/citation-audit-20261106.md`.
- Subtype table regenerated from CR 205.3 (2026-11-06) by `tools/gen-subtype-table.py`: +Child, +Contraption; -Chorus,
  -Mindless-One, -Undercity, -Vengeance (Forge-only). U+2019 is read as U+0027 everywhere a subtype is read; manifest
  `v06.subtypeNormalize` states it and the oracle applies it. Schema unchanged.
- Fixes in earlier work (found during slice B1): a targeted `loseLife` spell had no target options (never castable); a
  spell copy was owned by the original's owner (707.10: the copier); a leaving player's owned spell stayed on the stack (800.4a).

### Slice B1: generic activated abilities (ruling 50fa442 Part 2; walkthrough 2026-11-14-slice-b.md)
- Activation (602.2): choices first (targets, discard set, ambiguous mana), then `AbilityActivatedEvent` -> costs -> priority.
  Costs: mana (+ward), tap, untap, removeCounters, payLife, discard (N / this card), sacrifice self. Timing, once per turn, activateIf.
- New pause shape: `ActivationRemainder` (routed costs re-derived at resume; unpayable at resume throws). 3 decision types.
- 302.6/602.5a in full (`PlayerTurnBeganEvent` -> `TurnMarks`); `SourceLki` on ability items (113.7a, 608.2h).
- Effects: draw, gainLife, loseLife, damage, addCounters (the spell triples). Manifest: `activatedTargets`, `implementedCostsMax`.

## [0.3.0] — slice A2: Selectors live; v0.1-v0.5 load through lowering

- `Selectors` (pure, I21): static entries (`TeamMatches`) and chosen-target type checks; entries keep their word (no log change).
- `LayerOpKey` reads come from selector fields (finding 5); `TeamNeedsCreature` removed. `LayerEntriesFor` order digest unchanged
  vs 7cf8241 (54,293 lists, 238 decided by dependency). I21 IL pin (transitive) + decoy ablation.
- v0.1-v0.5 cards: `DslLowering` -> check (non-strict vocabulary, F2) -> reduce -> parse. Old reason texts kept; `cause` added.
  Test runs cross-check every pre-0.6 load against the pre-A2 parse (13,627 equal).
- F5 (ruling 107f608): `DslLoader.LegacyCrossCheck` is `internal`; I1's IL scan also forbids library setters of it and of `TestPostLower`.
- `MoveZone` copy branch keeps the caller's tapped flag (ruling s1). Capabilities and schema unchanged.

## [Unreleased] — 0.3.0 slice A1: DSL v0.6 loader tables + manifest oracle

- `card-dsl.v0.6.json` (additive: new `$defs` + appended `oneOf` branches; `schema-diff` v0.5->v0.6 `versionOk: true`). Engine 0.3.0, `dslAccepted` +0.6.
- `V06Tables` (data) -> manifest key `v06`; `V06Checker` walks it, collects all failures, `RejectionCauses` (Structure..Constraint, + Unimplemented) exported; `check-card` prints `cause` for rejected cards.
- Supported v0.6 cards are reduced to the legacy parse; v0.1-v0.5 files still take the legacy path (switch-over is A2). No `Selectors` runtime yet.
- Constraints are a data grammar (`implies`/`forbids` over `Match`); the manifest oracle (`contract/oracle/`) reads only the manifest and names no constraint.
- Enters-tapped fix (CR 614.12): effect-driven entry, Clone, redirect, copy token (`d582b69`).
- Tests: grid 10,143 cells, all-pairs 44,612, 20,000 random cards, 8 ablations; lowering equivalence (70 cards, 30 examples); 8 pre-0.3.0 logs (49,160 events) replay to the same hash.

## [Unreleased] — docs + I1 hardening; non-string enum fields reject (I9)

### CR pin move (no version bump)

- `RulesVersion.EffectiveDate` 2025-11-07 -> 2026-06-19 (ruling f9ee7a7 ask 1). Manifest `comprehensiveRules` changes;
  `contract/capabilities.json` refreshed. No loader or behaviour change. Cited-rule diff: see the report (old text unobtainable).

### Manifest limits, slice C (0.2.19)

- New manifest keys, each a table the loader reads (I12): `cardTypes`, `supertypes`, `spellTriples` (node/target/targets;
  `TrySpellEffect` requires membership, then guards only parameters), `effectsPerAbility`, `activatedShapes`, `ward`,
  `unsupportedCardKeys`, `selfScopedTriggerEvents`. `effectTargets` is now derived (deprecated; `targetPermanent` gone,
  `eachCreature` added). Grid test: 720 triples, accept <=> listed. A listed triple with bad params says "invalid parameters".
- `MoveZone` throws if an instead-emission consumes its tail (test-only `TestEmitHook` ablation).

### Fuzz findings 1-3 + example-card fuzz pool (0.2.18)

- `CommitThenTail`: one helper hands the caller's tail over after a pausable commit, never twice (spell resolved
  through a damage->draw instead-emission moved the card twice). Resume path untouched.
- `ApplyPlayerGone` prunes `BlockerOrders` (800.4a/506.4). `ValidateState` looks up trigger Seq (I16 gaps legal).
- Fuzz spell pool includes the supported `contract/examples` cards; replay every 10th seed; reach floors; LogCap
  accounting; 11 regression seeds by name. Manifest unchanged.

### Guardrails slice B (tests/CI/docs only; no engine behaviour change)

- I14: guard fails if `src/data/formats.json` is missing or differs from `Formats.EmbeddedJson` (the old
  try/catch hid a mismatch); I14 reworded. I1 bans ambient time/entropy; I6 IL walker. `only <substr>` runner mode.
- Gate 2 (single-assembly) is build-only, recursive globs; CI skips `reports/`+`rulings/` pushes.
- `tools/check-contract.sh`: every file in `contract/` byte-checked or allowlisted.
- `rulings/` + report-header ritual; HANDOFF open items. Manifest unchanged.

### Token diet (docs only; gates and invariants unchanged)

- `HANDOFF.md` rewritten as heads + open/deferred items (12 KB → 1.3 KB);
  `src/README.md` cut to layout/build/pointers (12 KB → 1 KB).
- Archived to `docs/archive/`: CHANGELOG 0.2.0–0.2.13 + the v0.2 note, and
  `src/DESIGN.md` §13–26 (per-version history). Pointers left in place.
- CLAUDE.md: tiered session-start reading, output discipline, reviewer reads
  GitHub, trimmed per-slice rituals; CONTRIBUTING lists frozen files.

### Non-string enum fields reject with a named reason — behaviour change

- `ParseCard` first runs `NonStringEnumField` over the whole card (skipping
  the test-only `expect` block): a field in `DslVocabulary.EnumStringFields`
  holding anything but a string (null = absent) rejects the card with
  `<field> must be a string (got <JsonValueKind>)`, e.g. `layout must be a
  string (got Number)`; a field in `EnumStringArrayFields` that is not an
  array of strings rejects with `<field> must be an array of strings (got
  <kind>)` or `(got <kind> at [i])`. It runs before every other card check,
  so it is the card's reason and no later read sees the bad value.
- Tables: `EnumStringFields` = every enum/const-valued field of the v0.5
  schema (color, condition, cost, damageScope, delayUntil, destination,
  duration, event, kind, layout, mode, newTargets, node, on, player, scope,
  static, target, targets) plus closed-set strings the schema leaves open
  (fromZone, toZone, keyword); `EnumStringArrayFields` = colorIdentity,
  types, supertypes, keywords, colors, addTypes, removeTypes. Each name was
  checked to be string-typed everywhere it appears in the v0.5 schema.
- Fields found misbehaving before the fix (property test over every shipped
  card in `cards.json` + `contract/examples`):
  - **loaded silently:** `layout`, `scope`, `targets`, `damageScope`,
    `newTargets`, `delayUntil`; `colorIdentity`, `keywords`, `supertypes`
    (given as a string, or with a non-string element);
  - **crashed the loader** (`InvalidOperationException`, not a named
    rejection): `color` and `target` in a land's `addMana` effect, and a
    non-string `layout` together with `faces`.
- Unchanged: every existing rejection text; every shipped card still loads
  (all 30 examples pass `check-card`); manifest unchanged.
- Test: `Test_Dsl_NonStringEnumFieldsNeverLoadSilently` — exact texts
  (`"layout": 3` rejects; a normal card and `"layout": null` load; `layout`
  3 + `faces` rejects instead of crashing) plus the property: every enum
  field of every shipped card set to a number (array fields: to a string, and
  their first element to a number) must never load and never throw anything
  but the file-level `InvalidDataException`.

### CI (GitHub Actions)

- `.github/workflows/ci.yml` as ruled: on every push and PR, ubuntu-24.04,
  .NET 8: two-project shape (suite + 1000 fuzz), single-assembly shape, then
  contract freshness (live manifest == `contract/capabilities.json`); logs
  uploaded as `suite-logs`. The result-line check is anchored, so
  `RESULT: ALL PASS, N SKIPPED` fails CI. One adjustment: the freshness step
  runs `capabilities` with `--no-build`, because on a cold build `dotnet run`
  prints compiler warnings to stdout ahead of the JSON.
- CLAUDE.md + CONTRIBUTING: "CI must be green on the pushed SHA before review."

### Docs + I1 hardening


- Release record: `[0.2.18] — 2026-11-12 — commit 2af578a` (below).
- I1: removed `Formats.LoadFromFile` (filesystem read inside the engine
  library; no callers). `Test_Inv01` now also scans the engine library's IL
  (same walker as I19; engine types = namespace `MtgEngine`, so both build
  shapes are covered) and fails if any method references `System.IO.File`,
  `Directory` or `FileStream`, except `Describe.RunFile`, the CLI entry I1
  names as its boundary; a stale allowlist entry also fails. Ablation: with
  `LoadFromFile` present the test fails naming `Formats.LoadFromFile` in both
  shapes. Explicit SKIP if IL is unreadable.
- Deleted the zip-era browser harness page and driver (`index.html`,
  `main.pjs`); git history is the archive.
- HANDOFF: §2/§4 marked as a dated snapshot; §4's manifest diff now points at
  `contract/capabilities.json`. CONTRIBUTING: the SKIP rule.

## [0.2.18] — 2026-11-12 — commit 2af578a — table-driven contract keys

### Layouts table (manifest `layouts`, `layoutsDefinedNotImplemented`)

- `DslVocabulary.Layouts = { "normal" }` and `DefinedLayouts` (the v0.5
  schema enum: normal, split, dfc, adventure, mdfc). The loader's layout check
  reads `LayoutSet` (case-insensitive, as before) instead of a `"normal"`
  literal. Rejection text unchanged: `layout 'x' (multi-face) not implemented
  in Phase 2`, also for `faces` and for undefined layouts.
- Manifest: `layouts: ["normal"]`, `layoutsDefinedNotImplemented:
  ["adventure","dfc","mdfc","split"]` (ordinal-sorted like every other
  `*DefinedNotImplemented` key).
- Tests: `Test_Capabilities_LayoutsRoundTrip` (manifest = tables; every
  implemented layout loads Supported incl. upper-case; every defined-not-
  implemented layout, an undefined one and `faces` load unsupported with the
  exact old reason); `Test_Inv12` and the manifest-shape test cover both keys.
- Version 0.2.17 → 0.2.18 (the eight manifest-pin tests follow).

### DSL version table (manifest `dslAccepted`) — behaviour change

- `DslVersion.Accepted = { "0.1", "0.2", "0.3", "0.4", "0.5" }`: exactly the
  versions with a schema file. `IsCompatible` keeps its range check first
  (same text for `0.6`, `1.0`, malformed, missing) and then requires
  MAJOR.MINOR to be in the table. PATCH stays tolerated (`0.5.9` loads).
- **Now rejected** (used to load): `0.0` (and `0.0.x`) and negative minors
  such as `0.-1`, with the new reason `schemaVersion 'v' not accepted by
  engine DSL 0.5 (no schema for M.m; accepted: 0.1, 0.2, 0.3, 0.4, 0.5)`.
  No existing rejection text changed.
- Manifest: `dslAccepted: ["0.1","0.2","0.3","0.4","0.5"]` (`dsl` stays the
  last entry).
- Tests: `Test_DslVersion_AcceptRejectMatrix` (exact texts for every branch);
  `Test_DslVersion_EveryAcceptedVersionHasASchemaFile` (both directions:
  every accepted version has `src/schema/card-dsl.vM.m.json` with a matching
  `$id`, and every schema file's version is accepted; SKIP if no repo on
  disk); Inv12 covers the key.

### Contract pack

- `contract/capabilities.json` regenerated: vs 0.2.17 the `engine` string
  changed and six keys were added (`dslAccepted`, `layouts`,
  `layoutsDefinedNotImplemented`, `insteadPairings`, `insteadTargets`,
  `copyNewTargets`); nothing removed or otherwise changed.
- `contract/COMPILER_README.md`: engine 0.2.18; rules now point at the new
  keys instead of restating lists; new section "Manifest keys added in
  0.2.18" with one JSON example per key and the table each comes from; the
  `0.0` behaviour change stated.
- Schemas, spec docs, `cards.json`, schema-diffs and examples unchanged
  (byte-compared; schema-diffs re-run). All 30 examples pass `check-card` on
  0.2.18.

### Instead pairings, copy newTargets, instead targets (manifest `insteadPairings`, `copyNewTargets`, `insteadTargets`)

- `DslVocabulary.InsteadPairings`: 15 `(Node, Event, Modes)` rows — skip × all
  six events; moveZone × dies/zoneChange; preventDamage × damage; draw ×
  draw/damage; gainLife × lifeGain [double] / damage; createToken ×
  draw/damage. `TryReplacement`'s pairing checks read `Pairs(node, event)` and
  its mode checks read `ModeAllowed(node, event, mode)`; each node keeps its old
  rejection text and the old check order (the draw/gainLife mode branch picks
  the same message the old three checks did). skip gains a pairing check that
  is unreachable today (all six events pair).
- `DslVocabulary.CopyNewTargets = { "same", "choose" }`: the copySpell arm
  reads `CopyNewTargetSet`; text unchanged.
- Manifest: `insteadPairings` (node → event → modes, in `insteadNodes` /
  `replacesEvents` order), `insteadTargets` (the existing fixed-target table,
  now serialized), `copyNewTargets`.
- Tests: `Test_Capabilities_InsteadPairingsRoundTrip` — manifest literal;
  every pairing loads flat and with each listed mode; the table complement
  (21 node × event cases) rejects with the exact old pairing text; `double`
  where unlisted and an unknown `triple` on every pairing reject with the exact
  old mode texts; every insteadTarget loads and every chosen target keeps its
  old text; every copyNewTargets value (and absent) loads, `random` keeps its
  text. Inv12 checks all three keys against the tables. The existing 15-case
  `Test_CrossKind_LoaderRejects` is unchanged and green.

### Guardrails (commit 5768cdc, landed at the 0.2.17 version string)


- Fuzz gate: `Test_Fuzz_1000SeededRandomGames_CompleteWithoutIllegalState`
  now runs seeds **0–999** (was 1–1000), the range every logged fuzz run
  before 0.2.17 used; seed 0 is covered again.
- I1 scope: `src/MtgEngine/MtgEngine.csproj` removes `System.Net.Http` and
  `System.IO` from the implicit global usings (the engine compiles without
  both; four files keep an explicit `using System.IO;`). The single-assembly
  csproj mirrors both removals.
- I19 test: comment that the IL scan sees direct calls only (a wrapper of
  `AppendReplaced` must be added to its routing list). Its structural half
  now reports an explicit **SKIP** with a reason on a runtime that cannot read
  IL, instead of being able to pass silently. The runner gained a `SKIP`
  outcome (`SkipException`): `SKIP name: reason` lines, a `SKIPPED:` tail,
  `RESULT: ALL PASS, N SKIPPED`; with no skips the count line is unchanged.
- The zip-era browser Roslyn harness is retired as a gate (not runnable from
  the Claude Code sessions); gate wording now describes the single-assembly
  shape on its own terms (DECISIONS).
- Releases are identified by commit SHA (tag pushes are blocked in this
  environment); CLAUDE.md and HANDOFF reworded. CLAUDE.md's slice-end line now
  says "in **both** build shapes".
- Removed `scratch/` (0.2.16 contract pack copy, logs, manifest snapshot):
  git history is the archive and `contract/` the only vendoring source.

## [0.2.17] — 2026-11-12 — commit acaa26f — I19 token-sink invariant + build shapes (no game behaviour)

- Invariant: **I19** in `docs/INVARIANTS.md` (header now 19): token creation
  is a replacement sink — `TokenCreatedEvent` never routes through
  `AppendReplaced` / `CandidatesFor` / `Apply` / `ApplyOrdered` /
  `TryApplyOne`. Pinned by `Test_Inv19_TokenCreationIsAReplacementSink`:
  behavioural half (a damage shield and a draw→token entry live; the sink makes
  a token; no `ReplacementAppliedEvent` cites any `TokenCreatedEvent`;
  `CandidatesFor` is empty for a token event) plus a structural half read from
  the engine's IL (no `TokenCreatedEvent` construction site calls
  `AppendReplaced`; `CreateTokens` commits through `Append`; no routing method
  references `TokenCreatedEvent`). Ablations: routing `CreateTokens` through
  `AppendReplaced`, or adding a token arm to `CandidatesFor`, each fail the
  test; the behavioural half alone cannot see the first (zero candidates make
  `AppendReplaced` commit exactly like `Append`).
- Version: engine 0.2.16 → 0.2.17. Manifest change is the `engine` string
  only; the eight manifest-pin tests now expect 0.2.17. DSL stays 0.5.
- Contract pack: `contract/` (replaces `scratch/zip-0.2.N/` as the compiler's
  vendoring source) regenerated for 0.2.17; `COMPILER_README.md` rewritten for
  engine 0.2.17 / DSL 0.5 (the 0.2.16 pack still described engine 0.2.9 / DSL
  0.2).
- Tests: 328 non-fuzz + the 1000-game fuzz test (runner reports 329 total).
- Nullability (no behaviour change): engine library now builds with 0
  warnings. `TryReplacement`'s out param is `[NotNullWhen(true)]`;
  `MatchesDamageTarget` reads the recipient player through a local guarded by
  `playerHit` instead of `.Value`; the 704.5j legend-rule pass is one explicit
  move (keep the lowest id, move the next) instead of a loop whose `k++` was
  unreachable. Test-file warnings (38) are left as they are.
- Build: `src/MtgEngine/MtgEngine.csproj` grants `InternalsVisibleTo` to
  `MtgEngine.Tests`. The documented two-project build had never compiled
  (`HardeningTests` reads three `internal` `DslVocabulary` sets); every prior
  pass came from the single-assembly browser harness.
- Build: `tools/single-assembly/MtgTests.csproj` (new) compiles the same 51
  files as one assembly, mirroring the harness, with repo-relative paths and no
  warning suppression. Both shapes are now required gates (CONTRIBUTING step
  2, `src/README.md`, `CLAUDE.md`).
- Docs: `src/README.md` run line no longer claims 148 tests; `CLAUDE.md` and
  `HANDOFF.md` added at the repo root; `.gitignore` for `bin/`/`obj/`;
  `docs/ARCHITECTURE.md` lists `tools/`; `docs/DECISIONS.md` records the finding.
- The two build-shape commits landed at 0.2.16 with the manifest unchanged
  (`capabilities` byte-identical to `scratch/capabilities-0.2.16.json` apart
  from the trailing newline the console writer adds).

## [3a] — Changeset 3a: guardrails (shipped 2026-11-12 on engine 0.2.14; no game behaviour)

- Docs: `docs/INVARIANTS.md` (18 invariants, each pinned by a test),
  `docs/ARCHITECTURE.md` (projects/modules, event pipeline, decision protocol,
  rule-area map), `docs/DECISIONS.md` (dated append-only log, seeded with the
  DSL-after-Phase-2, 0.2→0.3-split, DecisionLogged-audit-position, menace-M1
  and end-step-only-delayed decisions), `CONTRIBUTING.md` (session protocol).
  No invariant contradicted the code at adoption; the pool is unchanged.
- `src/MtgEngine.Tests/InvariantTests.cs`: 18 executable tests (303 total),
  one per invariant — assembly refs/determinism, 100-game replay, Seq/cause/ID
  facts + tamper pin, log-alone rebuild, single zone-change shape, hook
  coverage + live draw/lifeGain interceptions, trigger/state/decision/shuffle
  logging, data-only cards, computed characteristics, module homes, manifest
  equality, versionOk gate (0.3-split precedent pinned both ways), external
  format data, rejections, Seq-by-position across replacement/paused scenarios,
  707.10a cease, fresh-at-resume ordering.
- Version pinning: `RulesVersion.EffectiveDate` (`2025-11-07`) surfaced as
  `comprehensiveRules` in the capabilities manifest (sole manifest delta, no
  engine bump — still 0.2.14, all existing pins unchanged). Format data homed
  in `src/data/formats.json` (empty bans at adoption; audit found none in
  code) with the `Formats` loader + embedded mirror + sync test.

### Verification

- 303/303 non-fuzz (285 + 18 invariant) + 1000/1000 fuzz seeds 0–999 green.
- Fresh `capabilities.json` regenerated (diff vs the 0.2.14 proof is exactly
  the `comprehensiveRules` key). All 26 examples `check-card` pass;
  schema-diff v0.2-vs-v0.3 still minor/minor, `versionOk: true`.

## [0.2.16] — cross-kind instead pairings (draw→token, damage→draw/gainLife/token)

### The answered rule question

An emitting edge reads the ALREADY-REDUCED amount in `cur` at its turn in
the 616.1 pass (CR 616.1c sequential application): fixed substituted
count, beneficiary is the entry controller, gated on a positive remainder
— a fully-prevented remainder is a no-op (no application, no emission).
`[prevent, emit]` and `[emit, prevent]` are genuinely different outcomes,
pinned by a both-orders proof test over one 2-point combat hit (general-3
shield + damage→draw-2 emitter): prevent-first draws nothing (shield
3→1), emit-first draws two (shield untouched) — not shared-outcome
attribution like the 0.2.15 combat-only/general pair.

### Added

- Loader pairing table: draw pairs with draw/damage; gainLife pairs with
  lifeGain/damage (the damage arm rejects `mode`: cross-kind gains are
  flat-only; doubling stays lifeGain-only); createToken pairs with
  draw/damage only (needs integer `amount` >= 1 plus a nested `token`
  object validated through `TryTokenDef` — same creature-token rules as
  one-shot createToken; target/destination/mode rejected with reasons).
  dies/zoneChange/lifeGain/lifeLoss never take createToken;
  draw→gainLife, lifeGain→draw, lifeLoss→gain stay rejected naming the
  pairing. Draw doubling stays deferred (`mode` on damage rejected).
- Engine: kind-independent single entry-id exclusion set (CR 614.5)
  threaded through all four resume shapes — the `DamageResume`/`MoveResume`
  `Empty`-drop is fixed (it was only sound while no emission targeted
  damage). Every emitting edge carries the entry controller as beneficiary
  (`ReplacementEmission.TokenDefId` for the token edges).
- `ReplacementDef`/`ReplacementEntry` gain `InsteadTokenId`
  (loader-registered extra def, null otherwise); the token sink arm runs in
  `RunEmission` (`CreateTokens` under the entry controller —
  `TokenCreatedEvent` is not a routed kind and never re-enters
  `AppendReplaced`; the `MaxInsteadDepth` = 32 fail-hard guard is retained
  for the draw/damage/gain chains). Stated sink invariant: no future slice
  routes token creation without re-proving termination.
- `Describe`: "create a/two 1/1 Soldier creature token(s) instead" from the
  token `TypeLine`, and the damage trigger sentence falls back from the
  prevent-target word to the replaces scope for targetless emitters ("If
  damage would be dealt to you, draw 2 cards instead"). `CheckCard`
  field-mirror pins the token id; `FuzzTests.ValidateState` pins
  createToken amount/token-id/pairing/token-resolution plus the non-token
  null rule, the cross-kind doubles ban, and the draw/gainLife pairing
  ranges. New examples `hoarder_loot.json` (each-draw→token Hullbreacher
  shape) + `pain_scholar.json` (damage→draw).
- 12 new `CrossKindInsteadTests` (loader binds + 15-case reject matrix,
  the both-orders proof, draw→token live via opponent Divination,
  damage→gain/damage→token combat lives, damage→draw→token chain fan-out
  exact counts, kind-independent exclusion pinned directly on the damage
  path, describe goldens, check-card pass, manifest flip, the in-suite
  v0.4→v0.5 gate shape). Six older pins flip (CombatShield/Copy/Layer/
  ReplacementOrder manifests 0.2.15 → 0.2.16; Duration/Vocabulary dsl pins
  0.4 → 0.5); `DslTests` + `InvariantTests` ranges accept 0.5, reject 0.6+.

### Schema-version decision (0.5, per I13)

- `schema-diff` v0.4 vs v0.5: exactly the `createToken` instead-node enum
  addition plus the nested `token` object keys, zero breaking,
  `compatible: true`, `requiredBump: minor` / `actualBump: minor`
  (`versionOk: true`). `src/schema/card-dsl.v0.4.json` is byte-identical to
  the 0.2.15 pack copy; `card-dsl.v0.5.json` carries the key ($id/title/
  `schemaVersion` pattern all 0.5; v0.4 prose kept). Loader
  `DslVersion.SupportedMinor` 4 → 5 (range check unchanged, so 0.1–0.4
  files — including 0.4-marked cross-kind cards — keep loading; both
  shipped examples are marked 0.5). Standing proof artifact:
  `schema-diff-v04-v05-0.2.16.json` (also in the 0.2.16 compiler pack).

### Verification

- 327/327 non-fuzz (315 + 12 cross-kind) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green. Three test-side fixes, no
  engine redesign after the first green run: `Describe` scope-fallback for
  targetless damage emitters (was "to a permanent", now "to you" for
  you-scoped entries), the token-count golden ("two", amount is 2), and
  combat-window scoping (while digging for the bear, `SetupCreature` draws
  through live turns the Hullbreacher entry legitimately replaces —
  correct behavior, excluded from the fan-out counts by a post-declaration
  mark).
- Fresh `capabilities.json` regenerated (diff vs 0.2.15 is exactly the
  engine + dsl bumps + the `createToken` instead-node promotion into the
  implemented list; defined-not-implemented stays empty). All
  30 examples (28 + hoarder_loot + pain_scholar) `check-card` pass; new
  `describe` goldens pinned in-suite.

### Deferred (NOT this slice)

- Infinite ("prevent all") shields, draw doubling, auras/enchantedCreature.

## [0.2.15] — combat-only damage scope (damageScope=combat)

### Added

- Schema-additive qualifier: `replaces: {..., "damageScope": "combat"}`
  (Tangle / Moment's-Peace shape; absent means `"all"`, the old behavior).
  The key is an enum (`all|combat`), not a boolean, so the machine
  schema-diff gate observes the addition and justifies the minor bump.
  Loader: unknown values rejected naming the vocabulary; `combat` on any
  non-damage event rejected with a reason (`damageScope ... needs replaces
  damage`). Damage + skip with a combat scope loads (a coherent shield).
  `ReplacementDef` / `ReplacementEntry` gain `DamageScope` (default `"all"`;
  legacy field-less log entries fold to `"all"` by the constructor default,
  pinned by the 0.2.12-regession-style fold plus the new live-entry checks).
- Engine: `ScopeDamage` — the single predicate both commit paths share
  (`CandidatesFor` listing and the `TryApplyOne` arm used by `Apply` and
  616.1 `ApplyOrdered`) — returns false for combat-scoped entries on
  non-combat events. Listing and ordered application agree by construction.
- `Describe`: "If combat damage would be dealt to you, prevent N of that
  damage." (plus the until-end-of-turn tail for the Tangle instant).
  `CheckCard` field-mirror pins the scope; `FuzzTests.ValidateState` pins
  combat scope to damage events and the vocabulary to all/combat. New
  examples `peace_watch.json` (permanent) + `tangle_fog.json` (instant).
- `CombatShieldTests` +12 (315 total): scope binds (incl. a 0.2-marked
  combat card, the lenient-minor precedent) + bad-pairing matrix, the
  `CandidatesFor` arm both ways on live state, combat prevented /
  non-combat full for each shield kind, both 616.1 orders over the same
  2-point combat event (combat-only + general shields: proposed
  timestamp-then-id, chosen order honored, per-entry consumption attributed,
  DecisionLogged after the applied facts, Seq lockstep, replay equality),
  exhaustion handoff to the general shield (second hit is a fast path, no
  new request), the Tangle spell shell (controller snapshot, same-turn
  coverage, cleanup expiry, full hit after), describe goldens, check-card
  pass on both example shapes, manifest flip, the in-suite v0.3→v0.4 gate
  shape. One manifest pin flips in each of the six older flip tests
  (0.2.14 → 0.2.15); `DurationTests` + `VocabularyTests` dsl pins 0.3 →
  0.4; `DslTests` + `InvariantTests` version ranges accept 0.4, reject 0.5+.
  No other test changed meaning.

### The flagged 616.1 interaction, and how it is tested

- One 2-point combat damage event to player 0, covered by a general shield
  (prevent 3, older) and a combat-only shield (prevent 2, newer). Two
  identical-seed games submit the two legal orders. Order [general,
  combat]: general prevents 2 (1 left), combat sees 0 and logs nothing.
  Order [combat, general]: combat exhausts preventing 2 (and retires),
  general sees 0 and logs nothing. Same final life either way; the
  per-shield remaining, the applied-entries log, and the logged response
  order differ — the engine honors the affected player's choice and
  attributes consumption to the entry that actually applied. A third test
  pins the negative side: on non-combat damage the same board lists only
  the general shield (no 616.1 request stages), proved both by
  `CandidatesFor` on live state and by the absent `DecisionLogged`
  request in the log.

### Schema-version decision (0.4, per I13)

- `schema-diff` v0.3 vs v0.4: exactly the `damageScope` enum addition
  (`+all`, `+combat`), zero breaking, `compatible: true`,
  `requiredBump: minor` / `actualBump: minor` (`versionOk: true`).
  `src/schema/card-dsl.v0.3.json` is byte-identical to the 0.2.14 pack
  copy again; `card-dsl.v0.4.json` carries the key ($id/title/
  `schemaVersion` pattern all 0.4; v0.3 prose kept). Loader
  `DslVersion.SupportedMinor` 3 → 4 (range check unchanged, so 0.1/0.2/0.3
  files — including 0.2-marked combat cards — keep loading; both shipped
  examples are marked 0.4). Standing proof artifact:
  `schema-diff-v03-v04-0.2.15.json` (also in the 0.2.15 compiler pack).

### Verification

- 315/315 non-fuzz (303 + 12 combat-shield) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green — first full run clean except
  three test-side shaping fixes (deck depth + bolt mana ramp; no engine
  change): two deck enlargements and an `EnsureMana` in the bolt helper,
  then a deeper opposing deck for the triple-combat test.
- Fresh `capabilities.json` regenerated (diff vs 0.2.14 is exactly the
  engine + dsl bumps + the additive `damageScopes` key). All 28 examples
  (26 + peace_watch + tangle_fog) `check-card` pass; both new `describe`
  goldens pinned in-suite.

### Deferred (NOT this slice)

- Infinite ("prevent all") shields, cross-kind instead pairings, draw
  doubling, auras/enchantedCreature.

## [0.2.14] — instead gain doubling (mode=double)

### Added

- Schema-additive op-mode: `instead: {node: gainLife, mode: "double"}`
  (Rhox Faithmender: double the replaced gain; no `amount` alongside —
  absent mode keeps the flat shape). `ReplacementDef` / `ReplacementEntry`
  gain `InsteadDoubles` (default false); entry creation threads it on both
  permanent and spell paths. Loader: `mode` rejected on every other node
  (draw doubling deferred, skip/moveZone/preventDamage take no mode),
  unknown modes rejected, `amount` + `mode` rejected as mutually exclusive.
- Engine: `CandidatesFor` + the gainLife arm accept doubling entries
  (stored `InsteadAmount` 0); the emission substitutes twice the replaced
  gain (`MatchesLife` already pins genuine gains, so the doubled count is
  >= 2 — never a zero emission). Chain exclusion, 616.1 ordering, tails,
  and the fail-hard depth cap are untouched: a doubled gain is an ordinary
  `gainLife` emission other entries re-enter once each (two doublers compound
  3 → 6 → 12; doubler-vs-flat order decides 5 vs 10).
- `Describe`: "gain twice that much life instead". `CheckCard` field-mirror
  pins the flag; `FuzzTests.ValidateState` pins doubling to gainLife/amount-zero.
  New example `faithmender_double.json`.
- `InsteadDrawGainTests` +6 (285 total): bind matrix, single (3 → 6),
  two doublers (3 → 12, one application each), doubler↔flat both timestamp
  orders (5 / 10), describe golden, doubling check-card pass. One manifest
  pin flips 0.2.13 → 0.2.14 (this file's own; `insteadNodes` table unchanged).

### Schema-version decision (reworked per review: bump to 0.3)

- `schema-diff` v0.2 vs v0.3: exactly one addition (`instead/mode` enum
  `+double`), zero breaking, `compatible: true`, `requiredBump: minor` /
  `actualBump: minor` (`versionOk: true`). The mode addition ships in the
  new 0.3 name instead of the existing 0.2 file (the earlier no-rename call
  was wrong — `versionOk: false` was the tool working as designed, not a
  quirk). `src/schema/card-dsl.v0.2.json` is byte-identical to the 0.2.13
  pack copy again; `card-dsl.v0.3.json` carries the mode key ($id/title/
  `schemaVersion` pattern all 0.3; historical v0.2 prose kept). Loader
  `DslVersion.SupportedMinor` 2 → 3 (range check unchanged, so 0.1/0.2
  files — including 0.2-marked mode cards, the established lenient
  precedent — keep loading; the shipped doubling example is marked 0.3).
  The v0.1→v0.2 proof is unaffected. Standing proof artifact:
  `schema-diff-v02-v03-0.2.14.json` (also in the 0.2.14 compiler pack),
  replacing the `versionOk: false` interim file (deleted).

### Verification

- 285/285 non-fuzz (279 + 6 doubling) + 1000/1000 fuzz seeds 0–999
  (10×100, random replacement orders) green — first full run, no fixes.
- Fresh `capabilities.json` regenerated (diff vs 0.2.13 is exactly the
  engine + dsl bumps — no table changes). All 26 examples (25 + faithmender_double)
  `check-card` pass; doubling sentence pinned by the in-suite golden (flat
  branch byte-identical for all old cards).

### Deferred (NOT this slice)

- Draw doubling, cross-kind instead pairings, combat qualifier,
  auras/enchantedCreature.

## Older releases

0.2.0–0.2.13 and the v0.2 migration note: `docs/archive/CHANGELOG-0.2.0-0.2.13.md` (history; read only if a task names it).
