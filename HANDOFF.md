# Engine handoff (State) <!-- budget total=10000 preamble=400 -->

Current state only; budgets: `CLAUDE.md` "State size". Full text of every item below: `docs/archive/handoff-archive.md`
block "2026-12-17, from a1ce72f" (read only when a line points there). History: git log, `src/CHANGELOG.md`, `reports/`.

## State <!-- budget 2000 -->
- **Version:** engine 0.3.43, DSL schema v0.28, `PlayerApi` 1.6.0, .NET 10 (D66). `dist/` stays at 0.3.42 (W1 changes no
  behaviour or API; the next feature release builds 0.3.44's folders). CI `dist-check` rebuilds the newest folders.
- **Last slice:** W1 (ruling `ENGINE-2026-12-18-warnings-cleanup`): build warnings 54 to 0, `TreatWarningsAsErrors` in all
  three `.csproj` files; fuzz digest byte-identical to 0.3.42. Report in `reports/` (2026-12-18). Waits on its review.
- **Next 3 slices** (milestone 3, plan in the reviewer repo `notes/milestone-3-plan.md`):
  1. Review and merge of W1. Goal: 0 warnings, CI fails on a new one.
  2. C4, compiler step for batch 4 (not this repo). Goal: the compiler emits batch 4's shapes.
  3. E5, card batch 5, engine half (ruling needed; walkthrough first; Reaver Cleaver joins it).
- **W1 finding:** `GameEngine.TestRestore0341` and `TestTriggerConditionIgnored` are never set by any code; the
  `restore-0.3.41` digest leaves batch 4's cards out but does not run the 0.3.41 damage pass. Reviewer to rule.
- **Play O-8 / O-23:** no engine part left (0.3.41 `IsManaAbility`; `Test_B4_PlayO23_*`).
- **Finding:** 128 previews per bot decision miss the 1 s p95 target (own turn 1.09 s, next turn 10.0 s); 0.3.41 report F1.
- **Partly built:** command zone A+B done; cost modifiers parts 1-2 (not: coloured reductions, {X}, alternative costs,
  "costs N", "historic").
- **Queued (no work now):** spell pump/grantKeyword on a group; computed spell pumps; `stats` in `watcherSource`; O-44; O-15;
  PlayerApi minors (`EventsFor`, O-46, A-4 sentences, JSON `Payable`). Detail: archive.

## Open items <!-- budget 5000 -->
One line each; full text in the archive block.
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
- **O-26** 616.1f for non-entry, non-damage events (draws, life, moves); damage done in D76.
- **O-27** Computed amounts not yet: X, dice, "this way", `triggerObject`, statics/replacements, non-permanent counts.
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

## Deferred slices <!-- budget 1600 -->
Written walkthrough and go-ahead before any code. Closed: O-11 (0.3.31), O-16 (0.3.38), O-19 (0.3.12).
- **O-9** Legend rule (704.5j): the controller chooses which to keep; needs a decision type.
- **O-10** Auras / attachment (`enchantedCreature`); walkthrough reviewed and sound, parked.
- **O-12** Draw doubling (`mode: double` on draw).
- **O-13** Chosen-target `instead` (`preventDamage` with a chosen target).
- **O-14** A damage-emitting edge needs its own walkthrough and exclusion-set case.
- **O-15** Walkthrough C rest: C3 counter-amount modifiers (Hardened Scales shape).
- **O-17** No order choice among self entries made applicable by a redirect (D42); 614.12 vs "lose all abilities".
- **O-18** Clone `plusCounters` arrive after entry, not on the move (122.6).

## Roles and process <!-- budget 600 -->
- Roles: engine builder (this repo); compiler builder (reads `contract/`); Play builder (reads `dist/engine-player-*` via
  the reviewer's relay); reviewer (reads GitHub). Process: `CLAUDE.md` "How work is done here" and `CONTRIBUTING.md`.
