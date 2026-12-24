# Engine handoff (State) <!-- budget total=10000 preamble=400 -->

Current state only; budgets: `CONTRIBUTING.md` "State size". Full text of every item below: `docs/archive/handoff-archive.md`
block "2026-12-17, from a1ce72f" (read only when a line points there). History: git log, `src/CHANGELOG.md`, `reports/`.

## State <!-- budget 1700 -->
- **Version:** engine 0.3.61, `PlayerApi` 1.17.0, .NET 10 (D66). `dist/` at 0.3.61. Last: modes, gift (D95).
- **DSL:** v0.42, open: the next slice adds to it until it is handed to the compiler. v0.41 is frozen.
- **Next:** overload and flashback (rows 4 and 6 of the modes ruling, own short slice, same walkthrough; when is the coordinator's call), {X}, convoke (with two payment mistakes, E10 report "Left"), Auras, play from exile, casting while resolving.
- **Random-game pool:** every slice adds its shape files' prefix to `ShapeFilePrefixes` (FuzzTests.cs); `Test_Fuzz_1000` fails if a card is never played; `ShapePartners`: what it needs beside it. New cards get decks of their own (`LaterGroups`, `WardDeck`, `ModesDeck`), so older cards keep their games.
- **Play:** a re-pin brings `ChooseModesRequest`, `GiftRequest` (1.17.0), `OptionalEffectRequest.Cost` (1.16.0: ward on your own spell), `ManaPile.Kept` (1.15.0), `ProliferateRequest`, `ForPlayer` (1.14.0), `AlternativeCostRequest` (1.13.0), `LibraryLookRequest`, `ChooseWordRequest`, `ChooseObjectsRequest.Ordered`, payments with `SourceStackId` (1.12.0), `SeatView.HasEnduringStory` (1.11.0), `PermanentView.Counters` (1.10.0), `ScryRequest` (1.9.0), `ChooseObjectsRequest`, `DiscardRequest.Reason`,
  `TargetSelectionRequest.Min`/`Max` (zero targets allowed) and the "sacrifice" cost choice; bots must answer all.
- **Finding:** 128 previews per bot decision miss the 1 s p95 target (own turn 1.09 s, next turn 10.0 s); 0.3.41 report F1.
- **Partly built:** command zone A+B done; cost modifiers (not: coloured reductions, {X}, "costs N"; alternative costs only {0} with a commander).
- **Queued (no work now):** computed spell pumps other than `diceResult`; `stats` in `watcherSource`; O-44; O-15;
  PlayerApi minors (`EventsFor`, O-46, A-4 sentences, JSON `Payable`). Detail: archive.

## Batch 5 cards left to later slices <!-- budget 1000 -->
Green Sun's Twilight (with X); Sword of the Animist;
Magmaquake, Tyvar's Stand ({X}; Magmaquake also `notKeywords` in `anyOf`); Buster Sword, Kentaro;
Ethereal Armor, All That Glitters (E8). Planeswalkers are not an engine card type yet.
Effect lists hold at most 3 effects (`maxEffects`). E6a cards not yet built: see the walkthrough's card table; Path of Ancestry (O-55).

## Open items <!-- budget 4300 -->
One line each; full text in the archive block. Archived: O-23, O-41. Closed: O-26 (0.3.44, D79), O-31 (0.3.46, D81), O-50 (0.3.48, D83), O-54 (0.3.57, D91), O-40 (0.3.58, D92).
- **O-63** Modes and gift limits: D95 (an ability chooses exactly one mode; no modal triggers).
- **O-61** E10's limits: D93. Not built (report): Banishing Slash, Underdark Rift, +N/+N with a keyword on one target, `dies` "this or another".
- **O-62** Ward limits: D94 (a non-mana ward must always be asked).
- **O-60** E9b limits (myriad): D92.
- **O-59** E9a: D91.
- **O-58** E8b: D90.
- **O-57** E8a: D89.
- **O-56** E7b: D88.
- **O-55** Path of Ancestry: needs a mana rider that makes a delayed trigger when the mana is spent (106.6a, 603.7a) on `addManaIdentity`, and a "shares a creature type with your commander" selector (0.3.50 report).
- **O-53** D84: a linked return (610.3 "immediately") runs at the main loop's next pass, before SBAs and any priority (declared approximation).
- **O-52** Mask of Memory's granted trigger reads "you" as the equipped creature's controller, not the Mask's; differs only after a control change (PR 23 review).
- **O-51** D79's limits: a move a replacement could send onto the battlefield and 903.9b events keep one pass; a nested step order inside an emission is not staged.
- **O-49** Thorin's trigger counts damage to a player only (no battles in the engine).
- **O-47** Entry choices are not asked for tokens (D71).
- **O-46** Cards revealed as an entry cost or taken by a look (Dáin's Company, Herald's Horn, Gathering Stone): logged, not in `PlayerView`.
- **O-45** Hybrid Phyrexian (`{G/U/P}`) and unknown mana symbols are a named `Unimplemented` (Phyrexian built, D77).
- **O-44** `becomesTarget` from changed targets: no such effect yet (copies: D94).
- **O-43** `attachedBy`/host conditions read an attachment's printed types.
- **O-42** Protection reads a gone source's printed colours (declared approximation, D69).
- **O-38** 205.1a set form ("becomes a [type]"), Kindred, multi-type tokens, reconfigure, per-type subtypes.
- **O-37** Self-entry replacement ids encode a possibly hidden object id (record only).
- **O-33** Shared condition gate for statics: `turn` not yet in `activateIf`, `interveningIf`, other replacements.
- **O-34** 704.5h deathtouch damage is kept until cleanup (SBA, walkthrough first).
- **O-35** 615.12 "damage can't be prevented" not built.
- **O-36** `optional` and `search` through delayed triggers.
- **O-27** Computed amounts not yet: X, "this way", replacements, statics other than modifyPT, non-permanent counts.
- **O-1** Faithful Aura entry (host chosen before 616.1 ordering; declared approximation).
- **O-2** Retire the pre-Foundations damage-assignment order (510.1c-d); combat + decision type, walkthrough first.
- **O-3** D1 cleanup residual: legendary tokens, three-copy legend batch.
- **O-4** Not routed through `Selectors`: fixed player sets, `destroyAll`, replacement scope/instead.
- **O-5** `resolutionAffected`/`staticCount` have no hosting slot; `replacement` bodies via the v0.6 checker.
- **O-6** Fuzz pool has no skip-dies card (F1 fixed since D34).
- **O-7** Layer 2/4 applicability not re-checked after 613.8a ordering (walkthrough first).
- **O-21** Search gaps: another player's library (the target's controller's own: built), Open the Armory's Aura half, changeling.
- **O-22** `PlaceOneTrigger` rechecks an intervening "if" at placement (603.4; record only, repro in archive).
- **O-20** No card data reaches a land with layer-4 type change or layer-6 lose-all-abilities.
- **O-24** Retire name mode (`CommanderDefIds`/`PartnerDefIds`) for command-zone mode (903.3).
- **O-8** Compiler fixture `oracle_v06_random.jsonl`: causes compared on schema-valid lines only.
- **O-32** Dice results tables built (D86: spell and triggered, untargeted rows; D93: activated, counters on this only); roll modifiers (706.3) not built.
- **O-30** Triggered targets: one chosen target built, also in lists; not two, not a listed `destroy`, not living weapon.
- **O-29** `sacrifice` is a trigger's own source only; chosen sacrifice only as an activation cost (0.3.49).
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
