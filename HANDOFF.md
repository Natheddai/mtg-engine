# Engine handoff (State) <!-- budget total=10000 preamble=400 -->

Current state only; budgets: `CLAUDE.md` "State size". Full text of every item below: `docs/archive/handoff-archive.md`
block "2026-12-17, from a1ce72f" (read only when a line points there). History: git log, `src/CHANGELOG.md`, `reports/`.

## State <!-- budget 1700 -->
- **Version:** engine 0.3.45, DSL schema v0.29, `PlayerApi` 1.6.0, .NET 10 (D66). `dist/` at 0.3.45 (built from the
  E5b code commit). CI `dist-check` rebuilds the newest folders; CI test job timeout 75 minutes.
- **Last slice:** E5b part 1 (ruling `ENGINE-2026-12-18-batch5`, walkthrough go-ahead on PR 20): static computed amounts
  and filtered statics (D80; Blackblade Reforged, Takeno), checker fixes for C4's Torbran, Dragonborn Champion, Opal-Eye;
  Reliquary Tower check; INT-48/49 recorded. Report in `reports/` (2026-12-18). Waits on its review (PR 20).
- **Next 3 slices** (milestone 3, plan in the reviewer repo `notes/milestone-3-plan.md`):
  1. E5b part 2, fresh session, same ruling and go-ahead (list below).
  2. C5, compiler step for batch 5 (not this repo).
  3. E6a.
- **Play O-8 / O-23:** no engine part left (0.3.41 `IsManaAbility`; `Test_B4_PlayO23_*`).
- **Finding:** 128 previews per bot decision miss the 1 s p95 target (own turn 1.09 s, next turn 10.0 s); 0.3.41 report F1.
- **Partly built:** command zone A+B done; cost modifiers parts 1-2 (not: coloured reductions, {X}, alternative costs,
  "costs N", "historic").
- **Queued (no work now):** spell pump/grantKeyword on a group; computed spell pumps; `stats` in `watcherSource`; O-44; O-15;
  PlayerApi minors (`EventsFor`, O-46, A-4 sentences, JSON `Payable`). Detail: archive.

## E5b part 2 <!-- budget 1000 -->
Walkthrough `docs/walkthroughs/2026-12-18-batch5.md` and its go-ahead hold. Left: effect lists (O-31); "if you do" /
"if you don't" in spells and triggers (INT-49, 118.12 tests, the can't-be-done test); Swords to Plowshares (INT-48);
`statOf` of the trigger object (Warstorm Surge); grantKeyword on the trigger object (Dragon Tempest); recipient anyOf
player/planeswalker and The Reaver Cleaver; Scourge of Valkas; the Vrondiss loop test. Cards left to later slices:
Green Sun's Twilight (E7a, with X); Path to Exile, Mask of Memory, Imperial Oath, Sword of the Animist, Chain Reaction,
Magmaquake (E6a); Blacksmith's Skill, Tyvar's Stand (E6a/E7a); Buster Sword, Kentaro, Excalibur, Bruenor (E7a);
Ethereal Armor, All That Glitters, Stoneforge Masterwork (E8).
Reviewer answers: X waits for E7a; Takeno in D80; Swords in INT-48; "if you do" in INT-49. Start from D80's code
(`EffectHooks.StaticAmount`, `Batch5StaticTests`); run gate 1 locally before each push.

## Open items <!-- budget 4300 -->
One line each; full text in the archive block. Closed: O-26 (0.3.44, D79).
- **O-51** D79's limits: a move a replacement could send onto the battlefield and 903.9b events keep one pass; a nested step order inside an emission is not staged.
- **O-50** Activations could offer every legal target now that cancel exists (601.2c); target-dependent reduction offer.
- **O-49** Thorin's trigger counts damage to a player only ("or battle"; no battles in the engine).
- **O-47** Entry choices are not asked for tokens (D71).
- **O-46** A card revealed as an entry cost is logged but not in `PlayerView`.
- **O-45** Hybrid Phyrexian (`{G/U/P}`) and unknown mana symbols are a named `Unimplemented` (Phyrexian built, D77).
- **O-44** `becomesTarget` from copies' targets and changed targets: refused, needs a ruling.
- **O-43** `attachedBy`/host conditions read an attachment's printed types.
- **O-42** Protection reads a gone source's printed colours (declared approximation, D69).
- **O-41** `DealAbilityDamage`: a gone noncreature source loses deathtouch/lifelink (unreachable).
- **O-40** 704.5c (ten poison) not in `RunSbaOnce`; lands with the first poison producer.
- **O-38** 205.1a set form ("becomes a [type]"), Kindred, multi-type tokens, reconfigure, per-type subtypes.
- **O-37** Self-entry replacement ids encode a possibly hidden object id (record only).
- **O-33** Shared condition gate for statics: `turn` not yet in `activateIf`, `interveningIf`, other replacements.
- **O-34** 704.5h deathtouch damage is kept until cleanup (SBA, walkthrough first).
- **O-35** 615.12 "damage can't be prevented" not built.
- **O-36** `optional` and `search` through delayed triggers.
- **O-27** Computed amounts not yet: X, dice, "this way", `triggerObject`, replacements, statics other than modifyPT, non-permanent counts.
- **O-1** Faithful Aura entry (host chosen before 616.1 ordering; declared approximation).
- **O-2** Retire the pre-Foundations damage-assignment order (510.1c-d); combat + decision type, walkthrough first.
- **O-3** D1 cleanup residual: legendary tokens, three-copy legend batch.
- **O-4** Not routed through `Selectors`: fixed player sets, `destroyAll`, replacement scope/instead.
- **O-5** `resolutionAffected`/`staticCount` have no hosting slot; `replacement` bodies via the v0.6 checker.
- **O-6** Fuzz pool has no skip-dies card (F1 fixed since D34).
- **O-7** Layer 2/4 applicability not re-checked after 613.8a ordering (walkthrough first).
- **O-21** Search gaps: another player's library, Open the Armory's Aura half, changeling.
- **O-22** `PlaceOneTrigger` rechecks an intervening "if" at placement (603.4; record only, repro in archive).
- **O-20** No card data reaches a land with layer-4 type change or layer-6 lose-all-abilities.
- **O-23** One-off `A2OrderGateTests` failure in 0.3.21 (record only).
- **O-24** Retire name mode (`CommanderDefIds`/`PartnerDefIds`) for command-zone mode (903.3).
- **O-8** Compiler fixture `oracle_v06_random.jsonl`: causes compared on schema-valid lines only.
- **O-32** Dice results tables and roll modifiers (706.2-3) not built.
- **O-31** "If you don't", "you may" in spells, multi-effect triggers (but attach-then-grant).
- **O-30** Triggered targets: living weapon still `Unimplemented`; detail in archive.
- **O-29** `sacrifice` is a trigger's own source only; no chosen sacrifice; no tokens in activated abilities.
- **O-28** Not yet: a blocker blocking several attackers, "beginning of combat", "put into a graveyard from the battlefield",
  `orOn` with `combat`/`recipient`, `dealsDamage` with `isDealtDamage` in one ability.

## Deferred slices <!-- budget 1200 -->
Written walkthrough and go-ahead before any code. Closed: O-11 (0.3.31), O-16 (0.3.38), O-19 (0.3.12).
- **O-9** Legend rule (704.5j): the controller chooses which to keep; needs a decision type.
- **O-10** Auras / attachment (`enchantedCreature`); walkthrough reviewed and sound, parked.
- **O-12** Draw doubling (`mode: double` on draw).
- **O-13** Chosen-target `instead` (`preventDamage` with a chosen target).
- **O-14** A damage-emitting edge needs its own walkthrough and exclusion-set case.
- **O-15** Walkthrough C rest: C3 counter-amount modifiers (Hardened Scales shape).
- **O-17** No order choice among self entries made applicable by a redirect (D42); 614.12 vs "lose all abilities".
- **O-18** Clone `plusCounters` arrive after entry, not on the move (122.6).

## Roles and process <!-- budget 400 -->
- Roles: engine builder (this repo); compiler builder (reads `contract/`); Play builder (reads `dist/engine-player-*` via
  the reviewer's relay); reviewer (reads GitHub). Process: `CLAUDE.md` "How work is done here" and `CONTRIBUTING.md`.
