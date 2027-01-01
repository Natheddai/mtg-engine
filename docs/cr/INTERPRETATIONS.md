# Rules interpretations

Rulings for questions the Comprehensive Rules leave vague, silent or apparently conflicting (CONTRIBUTING.md, "Rules
interpretations"). The reviewer supplies each, with source and authority level: **1** CR text; **2** official Wizards card
rulings / release notes; **3** Wizards rules-team statements; **4** judge sources (persuasive only). Each entry is pinned
by a test and cited by its ID in code. Where no source settles a point, the point is a declared approximation in
`docs/DECISIONS.md` instead. CR pin: 2026-11-06 (`docs/cr/`).

## INT-1 — Does a state-based action whose event a replacement effect replaced count as "performed" (704.3)?

- **Question.** A creature has lethal damage marked (704.5g) and a "skip" dies-replacement applies, so it stays on the
  battlefield still lethally damaged. Was a state-based action *performed* by that check, so the check repeats (704.3)?
- **Ruling: yes (Reading A).** The game performs the action; 614.6 ("If an event is replaced, it never happens") says the
  replaced *event* never happens, not that no action was performed. So the check repeats. A skip that leaves the
  creature lethally damaged repeats forever with only mandatory actions: **the game is a draw** (104.4b, 733.4). A 616.1
  order choice inside the loop is a required choice, not an optional action; the loop is treated as mandatory (that last
  point is a declared approximation, `docs/DECISIONS.md` 2026-11-19).
- **Sources.**
  - Level 1: CR 704.3: the game "performs all applicable state-based actions … If any state-based actions are
    performed as a result of a check, the check is repeated." CR 704.7's example (Lich's Mirror replacing a state-based
    game loss, "you keep playing") treats a replaced SBA as handled by that check.
  - Level 4 (persuasive): Irina Samonova, L2 judge, "State-Based Actions",
    https://cantrip.ru/en/mtg-judge/SBA.shtml : on Lich's Mirror replacing an SBA loss, SBAs are checked again because
    one SBA "has happened (even though the player didn't actually lose…)".
- **Date.** Ruling 9be8fc7, 2026-11-19 (`rulings/2026-11-19-9be8fc7-contract-fixes.md` §2).
- **Level.** 1 (CR 704.3, 704.7), supported by 4.
- **Test.** `D1SbaLoopTests` (0.3.4, D1 Part A): `Test_D1Sba_SkipDies_LethalDamage_IsADraw`,
  `Test_D1Sba_TwoDiesReplacements_BothOrders`, `Test_D1Sba_ProgressIsNotARepeat_BlockerDiesThenFixedPoint`,
  `Test_D1Sba_ThreePlayers_DrawEndsTheWholeGame`, `Test_D1Sba_ReexecutedEngine_SameContinuation`. Code: `GameEngine.SbaStep`.

## INT-2 — Inside layer 2, is a static ability's "you" its source's running controller?

- **Question.** A static control-changing effect gives objects to "you" (or "an opponent" of you), and its source is itself a
  permanent whose controller another layer-2 effect changes. While layer 2 is being applied, does "you" mean the source's
  controller as layer 2 has left it so far, or its controller before layer 2 (the stored controller)?
- **Ruling: the running controller (reading R).** 109.5: for a static ability, "you" is "the current controller of the object
  it's on", and controller is the characteristic layer 2 is computing. An entry whose source another entry moves therefore
  changes "what it does", which 613.8a names as a dependency; 613.8c re-evaluates the order after each application. The same
  reading is used in layer 4 (the source's controller after layer 2).
- **Sources.** Level 1: CR 109.5; 613.8a (b) ("what it does to any of the things it applies to"); 613.8c (reevaluation after
  each effect is applied); the reviewer's reading of the CR text. No level-2 or level-3 source was found for the mid-layer case.
- **Scope.** Layers 2 and 4: layer 4 reads the source's controller as layer 2 left it (ruling f215951, 2026-11-20).
- **Date.** Ruling 368d9d7, 2026-11-19 (`rulings/2026-11-19-368d9d7-partB-partC-code.md`, Q2).
- **Level.** 1.
- **Test.** `D1LayerPassTests.Test_D1Layer_Int2_Dep3At3676_SourceRunningController` (dep3 @3676: P1, applied E1, E3, E2);
  ablation: the source's stored controller gives applied E1, E2 (shown failing in the D1 Part B report). Code:
  `EffectHooks.ComputeLayerPass` (`SrcCtl`, `GivesController`).

## INT-3 — Does a replacement effect whose source leaves in an event still apply to that event?

- **Question.** One 704.3 check puts several objects into the graveyard at once, and one of them is the source of a
  replacement effect (e.g. "if a creature would die, exile it instead"). The engine moves the members one at a time. Once the
  source has moved, does its effect still apply to the members that move after it?
- **Ruling: yes.** A replacement effect applies to an event if it exists immediately before the event, even when its source
  leaves in that same event. All members of one 704.3 batch are one event, so every replacement effect that existed at S0
  (the state the check began from) applies to every member.
- **Sources.**
  - Level 2: Wizards ruling on Rest in Peace (2018-03-16): "If Rest in Peace is destroyed by a spell, Rest in Peace will be
    exiled and then the spell will be put into its owner's graveyard." Its effect applies to its own leaving event, then is
    gone for the later one.
  - Level 4 (persuasive, for why): the Magic Judges Rules Tips blog (Jen Wong,
    https://blogs.magicjudges.org/rulestips/?p=3188) explains that at the time Rest in Peace would be destroyed, its effect
    is still applying.
- **Date.** Ruling 368d9d7, 2026-11-19 (`rulings/2026-11-19-368d9d7-partB-partC-code.md`, Q3).
- **Level.** 2, supported by 4.
- **Test.** `D1SbaBatchTests.Test_D1Batch_Int3_DyingSourceStillReplaces_BothMemberOrders` (both member orders); ablation
  `Test_D1Batch_Ablation_NoLookBack_LaterMemberDies` (no look-back: the later member dies). Also exercised by
  `Test_D1Batch_TwoOrderRequestsInOneBatch_ReexecuteAndTrap` (the second member's candidates include the first member's
  effect). Code: `ReplacementEngine.EvalState`, `GameEngine.LookBackFor`.

## INT-4 — What is one event for "one or more" and for look-back?

- **Question.** "Whenever one or more creatures die" triggers once per event, "whenever a creature dies" once per creature, and
  leaves-the-battlefield abilities look back to immediately before the event. Which engine operations are one event?
- **Ruling.** 603.2c: an ability triggers once each time its trigger event occurs, and repeatedly if one event contains
  multiple occurrences; "one or more" triggers once per event. One event is: **one destroy-all resolution** (603.10a's own
  example: a spell destroying all artifacts, creatures and enchantments makes an artifact's "whenever a creature dies" trigger
  once per creature, although the artifact dies at the same time); **one combat damage step** (510.2: all combat damage in a
  step is dealt simultaneously; a first-strike step and the regular step are two events, 510.4); **one `CreateTokens` call**
  (603.6a: "each time an event puts one or more permanents onto the battlefield"); **one SBA batch** (704.3, INT-3).
  **One declaration of attackers** (extension, ruling b40c0c9 ask 1, level 1): 508.1m (abilities that trigger on attackers
  being declared trigger at one point, after the whole declaration) and 508.3d (a "one or more declared" condition reads the
  declaration as one occurrence).
- **Sources.**
  - Level 1: CR 603.2c, 603.6a, 603.10a (and its example), 510.2, 510.4, 704.3 (`docs/cr/MagicCompRules_20261106.txt`).
  - Level 2 (secondary, quoted to the reviewer, not checked on Gatherer itself): the Blood Artist ruling, that it triggers for
    each creature that dies at the same time as it.
  - Level 4: Magic Judges Rules Tips blog, https://blogs.magicjudges.org/rulestips/?p=3974 (the two combat damage steps).
- **Date.** Ruling 4ff86d6, 2026-11-20 (`rulings/2026-11-20-4ff86d6-e1-go.md`, ask 5).
- **Level.** 1.
- **Tests.** `PerchanceTriggerTests.Test_Perchance_T29_One_or_more_dies_once_for_simultaneous` (once per destroy-all),
  `Test_Perchance_T30_A_creature_dies_once_per_creature` and `Test_Perchance_T09_*` (per creature, dying watcher included),
  `Test_Perchance_T07_Token_pair_triggers_twice` (one `CreateTokens` call), `Test_Perchance_T23_*` (SBA batch after combat
  damage); ablations `WatcherTests.Test_E1_I22_Ablation_*`. Code: `GameEngine.OpenGroup`/`DetectWatchers` (`EngineWatchers.cs`).
  E2 (0.3.8): `Test_E2_AttackWatchers_PerAttackerAndOneOrMore` (one declaration),
  `Test_E2_OneOrMoreCombatDamage_OncePerStep_TwoStepsTwoEvents` (one combat damage step; first strike + regular = two events),
  ablations `PerMemberDetection` and `OneGroupForBothSteps`. Code: `OpenCombatGroup`/`DetectAttackWatchers`.

## INT-5 — How often does "whenever ~ deals damage" trigger when one source damages several recipients at once?

- **Question.** One event can have one source deal damage to several recipients (trample over a blocker; "deals 1 damage to
  each opponent"). Does "whenever ~ deals damage" trigger once or once per recipient? And "...deals damage to an opponent"?
- **Ruling.** An unqualified "whenever ~ deals damage" triggers **once per event**, whatever the number of recipients. A
  recipient-qualified trigger ("...to a player", "...to an opponent") triggers **once per matching recipient**. "One event" is
  INT-4's (one combat damage step; one damage instruction such as "deals N damage to each opponent").
- **Sources.** Level 2 (seen quoted on secondary sites — the Magic Judges forum, TappedOut — not on Gatherer directly, per
  the reviewer): the Archangel of Thune ruling (a single lifelink creature dealing combat damage to several recipients at once
  is one event; the ability triggers once); the Blaze Commando ruling (triggers once per "deals" instruction however many
  players or permanents are dealt damage); the Quest for Pure Flame ruling (triggers multiple times if one source deals damage
  to multiple opponents at once).
- **Date.** Ruling b40c0c9, 2026-11-21 (`rulings/2026-11-21-b40c0c9-e2-go.md`, ask 3).
- **Level.** 2 (with the caveat above).
- **Tests.** `PerchanceTriggerTests.Test_E2_INT5_TrampleOver_UnqualifiedOncePerEvent` (ablation `PerEventSelfDamage`: twice),
  `Test_E2_INT5_EachOpponent_QualifiedOncePerRecipient` (ablation `PerSourceQualified`: once). Code: `GameEngine.DetectDamage`
  (`EngineWatchers.cs`), damage groups `OpenDamageGroup`/`OpenCombatGroup`.

## INT-6 — What does "this enters tapped unless you control two or more basic lands" read?

- **Question.** For "this enters tapped unless you control two or more basic lands" (the battle lands, e.g. Cinder Glade): what
  state is the `unless` judged on, do permanents entering at the same time count, and what is "basic"?
- **Ruling.** Judged on the state **before** the move (the entering land never counts itself); objects entering at the same
  time are **not** counted. "Basic" is the **supertype** (CR 205.4c), not a basic land type: lands with basic land types but
  without the supertype (the battle lands themselves) do not count. "You" is the player the land enters under (110.2a).
- **Sources.**
  - Level 2: Wizards card rulings for Cinder Glade, 2015-08-25, https://scryfall.com/card/who/485 (fetched 2026-11-26 through
    the session's web tool, which returns paraphrase plus short quotes, so the rulings are given here in close paraphrase; the
    page has the exact wording):
    1. The lands aren't basic lands because "basic" doesn't appear on their type line, so controlling two or more of them
       doesn't let other lands enter untapped.
    2. If this land enters with basic lands, those other lands don't count toward whether this land enters tapped or untapped.
  - Level 1: CR 205.4c ("Any land with the supertype “basic” is a basic land. Any land that doesn't have this supertype is a
    nonbasic land, even if it has a basic land type."), effective 2026-11-06 (`docs/cr/MagicCompRules_20261106.txt`).
- **Same-time entries.** No current effect puts two lands onto the battlefield in one event: every battlefield entry is its
  own `ObjectMovedZoneEvent`, and tokens are a sink (I19) that never run entry replacements (DECISIONS D41). The
  "entering at the same time" half is therefore implemented (the state read is the pre-move state, which holds no other
  entering object) but has no test, per ruling 5a5c02b §3.
- **Date.** Ruling 4c2faf9 §1 A3 and ruling 5a5c02b §3, 2026-11-26 (`rulings/2026-11-26-5a5c02b-c0-c1-go.md`).
- **Level.** 2 (the basic-supertype half also 1).
- **Tests.** `C1Tests.Test_C1_INT6_CinderGlade_TwoBasicsInPlay_EntersUntapped`, `..._OneBasic_EntersTapped`,
  `..._TwoBattleLandsAreNotBasic_EntersTapped`; ablation `Test_C1_INT6_Ablation_UnlessIgnored_TwoBasicsFails`. Code:
  `ReplacementEngine.UnlessHolds` and `SelfEntries` (`Effects.cs`).

## INT-7 — What does "Add one mana of any color in your commander's color identity" add?

- **Question.** For Command Tower and Arcane Signet ("{T}: Add one mana of any color in your commander's color identity."):
  what is added when the commander's color identity is colorless, when the player has no commander, and when the player has
  two commanders?
- **Ruling.** One mana of a color the player chooses among the colors in their commander's color identity. A colorless
  identity adds **no mana** (not {C}). No commander adds **no mana**. Two commanders: their **combined** color identity.
  One color: that color, with nothing to choose.
- **Sources.**
  - Level 2: Wizards card rulings for Command Tower, 2020-11-10, https://scryfall.com/card/cc1/8 (fetched 2026-11-26 through
    the session's web tool; close paraphrase, the page has the exact wording):
    1. With two commanders, the ability adds one mana of any color in their combined color identities.
    2. If the commander has no colors in its color identity, the ability produces no mana; it doesn't produce {C}.
    3. Without a commander, the ability produces no mana.
  - Level 1: CR 903.4 (color identity = the colors of the mana symbols in the cost and rules text, plus color indicator and
    characteristic-defining abilities), 903.4a (established before the game begins; an effect that refers to it uses the
    identity established for that card as the game began), 903.4f ("If an ability refers to the colors or number of colors
    in a commander's color identity, that quality is undefined if that player doesn't have a commander. That part of the
    ability won't do anything."), effective 2026-11-06 (`docs/cr/MagicCompRules_20261106.txt`). 903.4f settles the
    no-commander bullet at level 1; the colorless and two-commander bullets rest on level 2.
- **Engine reading.** The identity is read from the commanders' card definitions (the card's `colorIdentity` data, the
  identity established before the game, 903.4a), never from live characteristics. Two commanders are
  `NewGameOptions.PartnerDefIds` (one per player, beside `CommanderDefIds`).
- **Date.** Ruling 19f32e5 D1, 2026-11-26 (`rulings/2026-11-26-19f32e5-slice-d-go.md`).
- **Level.** 2 (the no-commander bullet also 1).
- **Tests.** `DTests.Test_D1_INT7_TwoColorCommander_ChooseEitherColor`, `..._MonoColorCommander_OfferedExactlyOneColor`,
  `..._ColorlessCommander_NoMana_NotC`, `..._NoCommander_NoMana`, `..._TwoCommanders_CombinedIdentity`; ablations
  `Test_D1_Ablation_ColorlessGivesC_Fails`, `..._NoCommanderGivesAnyColor_Fails`, `..._IgnorePartner_Fails`. Code:
  `EffectHooks.CommanderIdentity` (`Effects.cs`) and the `FromCommanderIdentity` arm of `CardEffect.AddMana`
  (`EngineActivated.cs`).

## INT-8 — Adventurer cards (CR 716): what the CR leaves to the rulings

- **Question.** For adventurer cards (Bofur, Reliable Guardian // Concerted Care; Glóin the Mighty // Easy Pickings), what
  happens when the card is exiled some other way, when an Adventure spell is copied, whether casting as an Adventure is an
  alternative cost, what a copy of an object with an Adventure has, and where a countered or fizzled Adventure spell goes.
- **Ruling.**
  1. An adventurer card exiled for any reason other than exiling itself as it resolves gives no permission to cast it.
  2. A copy of an Adventure spell is exiled as it resolves, then ceases to exist as a state-based action; it can't be cast as
     a permanent. (The engine's copy ceases without the exile step: DECISIONS D47, declared approximation.)
  3. Casting a card as an Adventure isn't casting it for an alternative cost.
  4. A copy of an object that has an Adventure also has an Adventure (CR 716.2b, level 1).
  5. Countered or fizzled: the owner's graveyard, no permission. CR 716.3d (level 1): the exile happens only "as it resolves".
  6. Who may cast it from exile: the spell's controller. CR 716.3d (level 1): "its controller exiles it. For as long as that
     card remains exiled, that player may play it."
- **Sources.** Level 2: Wizards' release-notes rulings dated 2026-06-29, printed on Bofur, Reliable Guardian (The Hobbit),
  read through a page that reproduces them: https://mtg.wtf/card/hob/215a/Bofur-Reliable-Guardian (fetched 2026-11-27; 12
  rulings, all 2026-06-29; close paraphrase, the page has the exact wording) and, per the reviewer,
  https://www.cardtrader.com/en/cards/401209. Scryfall and Gatherer were not reached from this session (the web search did
  not return them). Level 1: CR 716.2b, 716.3c, 716.3d (2026-11-06, `docs/cr/MagicCompRules_20261106.txt`).
- **Date.** Ruling 8fc04fd (slice F), 2026-11-27 (`rulings/2026-11-27-8fc04fd-slice-f-go.md`).
- **Level.** 2 (points 1-3), 1 (points 4-6).
- **Tests.** `FTests.Test_F_PermissionEnds_WhenCardLeavesExile` (1: a permission only ever comes from the resolution move),
  `Test_F_Copy_IsAnAdventure_CeasesWithoutExile_D47` (2, 716.3c), `Test_F_Countered_GoesToGraveyard_NoPermission`,
  `Test_F_Fizzled_GoesToGraveyard_NoPermission` (5), `Test_F_Resolve_ExiledWithPermission_ThenCastCreatureFromExile` (6).
  Point 3: casting as an Adventure uses the Adventure's own cost through the normal cast path; nothing alternative-cost
  exists in the engine. Point 4: a copy effect copies the definition, so `AdventureId` comes with it (no test: no shipped
  effect lets a copy of a permanent be cast as an Adventure).

## INT-9 — A land with two basic land types has two mana abilities (CR 305.6)
- **Question.** Does a land with two basic land types (Plateau: Mountain Plains, reminder "({T}: Add {R} or {W}.)") have two
  mana abilities or one ability with a color choice?
- **Ruling.** Two abilities, one per basic land type. CR 305.6: an object with the land card type and a basic land type "has
  the intrinsic ability '{T}: Add [mana symbol]'" for that type, and 305.7 gains "the appropriate mana ability for each new
  basic land type". The reminder text "{R} or {W}" is shorthand for the two abilities.
- **Sources.** Level 1: CR 305.6, 305.7 (2026-11-06, `docs/cr/MagicCompRules_20261106.txt`).
- **Date.** Ruling 2b38e8b (slice H, G3 Q1), 2026-11-27 (`rulings/2026-11-27-2b38e8b-slice-h-go.md`).
- **Level.** 1.
- **Tests.** `HTests.Test_H1_Plateau_TwoAbilities_RThenW_OutOfRangeRejected`, `Test_H1_RadiantSummit_EntersTappedThenROrW`.

## INT-10 — Cultivate finding only one basic land
- **Question.** Cultivate finds one basic land card: where does it go?
- **Ruling.** Onto the battlefield tapped; nothing goes to hand and there is no destination choice. Engine: with fewer cards
  than destination slots, the slots fill in written order (`AssignFoundCards` is asked only when every slot gets a card).
- **Sources.** Level 2: Wizards ruling 2010-08-15, "If you choose to find only one basic land card, you put it onto the
  battlefield tapped." https://scryfall.com/card/who/230
- **Date.** Ruling 8217061 (Q3), 2026-11-27.
- **Level.** 2.
- **Tests.** `ITests.Test_I_Cultivate_OneFound_EntersTapped_NothingToHand_INT10`.


## INT-11 — The controller of a resolving instant, sorcery or ability leaves the game part-way through
- **Question.** An instant, sorcery or ability is part-way through resolving and its controller leaves. Does the rest happen?
- **Ruling.** It continues. Whatever would act on the departed player or their objects does nothing, and nothing enters, is
  created or is dealt damage under or to them (800.4a, 800.4b, 800.4d, 800.4e). Other players' parts still happen.
  Resolving **permanent** spells are not covered by 608.2m.
- **Sources.** Level 1: CR 608.2m, "If an instant spell, sorcery spell, or ability that can legally resolve leaves the stack
  once it starts to resolve, it will continue to resolve fully." 800.4a takes the object off the stack; it doesn't say the
  resolution stops (2026-11-06, `docs/cr/MagicCompRules_20261106.txt`). Level 4, same conclusion, no rules cited:
  https://apps.magicjudges.org/forum/post/98583/ (Callum Milne, forum moderator, 2015-01-09); a user comment elsewhere
  argues the opposite.
- **Limits.** 800.4 doesn't address this case expressly; this applies the 608.2m text to it. Not settled: who makes a later
  choice the departed controller would have made (800.4g has the controller pick, and the controller is gone): a declared
  approximation (walkthrough 2026-11-27 §B2a), not a rule.
- **Date.** Ruling a47c668 (B2), 2026-11-27 (`rulings/2026-11-27-a47c668-slice-j-part2.md`).
- **Level.** 1 (with a level-4 source; the controller-choice gap is undecided).
- **Tests.** None yet (Part B code awaits review of the revised walkthrough).

## INT-12 — Cultivate's two cards (one to the battlefield tapped, one to hand) move as one event
- **Question.** Do the two cards of a search with two destinations (Cultivate: one onto the battlefield tapped, the other into
  your hand) move as one event, so the arriving land's replacement effect doesn't apply to the other card?
- **Ruling.** Yes, one event; the land entering doesn't apply its replacement effect to the card going to hand (614.4).
- **Sources.** Level 1: CR 608.2f ("In most cases, each such action is processed simultaneously", about an instruction that
  acts on multiple objects) and 614.4 (a replacement effect must exist before the event). 2026-11-06,
  `docs/cr/MagicCompRules_20261106.txt`.
- **Limits.** Neither rule names an instruction with two destinations, and the reviewer found no official card ruling that
  does. This is a reading, consistent with INT-4 and INT-6, not settled text. The Warden land in the pin is a test card.
- **Date.** Ruling 8e30398, 2026-11-28 (`rulings/2026-11-28-8e30398-slice-j-part3.md`).
- **Level.** 1 (a reading of 608.2f and 614.4; not settled text).
- **Tests.** `JTests.Test_JA_BatchReplacementSource_NotAppliedToHandMove`.

## INT-13 — "Choose new targets" for a copy: the old targets may stay, even if illegal; no choice when too few are left
- **Question.** When a copy's controller may choose new targets (Twincast-style `newTargets: choose`), may they keep the
  copied spell's targets once those are illegal? And what happens when fewer legal targets remain than the copy needs
  (for example, after a player leaves)?
- **Ruling.** They may keep them: an empty `ChooseCopyTargetsResponse` means "keep all the copied spell's targets", with
  no validation; the copy then fails to resolve normally if they're illegal (608.2b). With fewer live options than the
  copy needs, the choice isn't asked: the copy keeps the original targets, the same as zero options at resolution.
- **Sources.** Level 1: CR 115.7d and 707.10c ("The player may leave any number of the targets unchanged, even if those
  targets would be illegal"), 608.2b. 2026-11-06, `docs/cr/MagicCompRules_20261106.txt`.
- **Limits.** "Any number" covers keeping some targets and changing others. Copied spells have one target today, so the
  all-or-nothing keep is exact. A copy of a multi-target spell would need a per-target keep.
- **Date.** Ruling 2d60a72, 2026-11-28 (`rulings/2026-11-28-2d60a72-slice-j-part4.md`, F1 and F4).
- **Level.** 1.
- **Tests.** `JPart4Tests.Test_F1_CopyChoice_NoLiveOptionAfterLeave_NotAsked_CopyKeepsTargets`,
  `JPart4Tests.Test_F4_AfterLeave_Asked_Keep_BothDoNothing`, `JPart4Tests.Test_F4_NoLeave_OldTargetGone_Keep`,
  `JPart4Tests.Test_F4_OldTargetLegal_Keep_CopyDestroysIt`.

## INT-14 — Cost increases before cost reductions; X before the total
- **Question.** When an effect makes a spell cost more and another makes it cost less (Defense Grid and Pearl Medallion), in
  which order do they apply, and does a reduction stop at {0} generic? And with {X} in a mana cost, is X chosen before or
  after the total cost is worked out?
- **Ruling.** All increases apply first, then all reductions; a generic reduction touches only the generic component and
  stops at {0} (each component is floored). Defense Grid and Pearl Medallion on a {W} spell cast in another player's turn:
  {W} + {3} = {3}{W}, then − {1} = {2}{W}. X is chosen before the total cost is calculated, so a generic reduction can lower
  the X part. (Built in 0.3.62, D96: the greatest X on offer is worked out on the reduced total.)
- **Sources.** Level 2: the official Pearl Medallion rulings, 2023-07-28 (https://scryfall.com/card/mh3/347/pearl-medallion):
  "apply those increases before applying cost reductions"; the reduction "reduces only the generic mana component of that
  cost"; "If a spell you cast has {X} in its mana cost, you choose the value of X before calculating the spell's total cost."
  Rules: CR 601.2f, 118.7a, 107.3a. 2026-11-06, `docs/cr/MagicCompRules_20261106.txt`.
- **Limits.** Reductions are generic-only in part 1, so their relative order can't change a total (601.2f "in any order" is
  not offered, D53). Coloured reductions (118.7b-d) arrive with a later part.
- **Date.** Ruling d4391ad, 2026-11-28 (`rulings/2026-11-28-d4391ad-cost-modifiers-part1.md`, W3 and W5, as updated by
  reviewer commit 06f66b3).
- **Level.** 2.
- **Tests.** `CostModifierTests.Test_CM_DefenseGrid_Pearl_IncreasesBeforeReductions_INT14`,
  `CostModifierTests.Test_CM_PearlMedallion_StacksAndFloors_INT14`, `CostModifierTests.Test_CM_Loader_NamedRejections`, `XCostTests.Test_X_ReductionRaisesTheGreatestX`,
  ablations `Test_CM_Ablation_ReductionsFirst_Fails`, `Test_CM_Ablation_NoFloor_Fails`.

## INT-15 — Embercleave cast outside its controller's combat
- **Question.** Embercleave costs {1} less for each attacking creature you control. Cast during another player's combat, or
  outside combat, is anything counted? How low can it go, and can opponents change the count after it's announced?
- **Ruling.** Only attacking creatures **you** control count, so outside your combat phase the cost isn't reduced. The
  reduction is generic only: it can't go below {R}{R}. The count is fixed when the total is locked in; once the spell is
  announced, no one can act until it's paid, so removing attackers can't raise the cost.
- **Sources.** Level 2: the official Embercleave rulings (https://scryfall.com/card/eld/120): "If you cast Embercleave outside
  of your combat phase, its cost won't be reduced." (2019-10-04); "can't reduce its cost below {R}{R}" (2024-11-08). Rules: CR
  601.2f, 118.7a, 506.4.
- **Date.** Ruling 11dcff7, 2026-11-29 (`rulings/2026-11-29-11dcff7-cost-modifiers-part2.md`, part 2 tests).
- **Level.** 2.
- **Tests.** `CostModifierPart2Tests.Test_CM2_Embercleave_OutsideYourCombat_FullPrice`,
  `CostModifierPart2Tests.Test_CM2_Embercleave_Attackers_0_2_7`, `CostModifierPart2Tests.Test_CM2_CountChangesAfterLockIn_PaidUnchanged`.

## INT-16 — "If you control a commander": whose commander
- **Question.** Does "controls a commander" (Fierce Guardianship, Akroma's Will, the `controlsCommander` condition) mean the
  player's own commander, or any player's? Does a copy of a commander count?
- **Ruling.** Any player's commander counts: the condition is true while the player controls a permanent on the battlefield
  that is a commander, whoever owns it. A permanent copying a commander is not a commander (903.3), so it doesn't count; a
  commander under a copy effect still is one.
- **Sources.** Level 1: CR 903.3d ("a permanent on the battlefield that is a commander"), 903.3 (the copy example). Level 2:
  Fierce Guardianship ruling, 2020-04-17: "It doesn't matter whose commander you control. Any one will do." (Gatherer rulings,
  mirrored at https://mtg.wtf/card/cmm/489/Fierce-Guardianship).
- **Date.** Ruling 4a1c595, 2026-11-29 (`rulings/2026-11-29-4a1c595-command-zone-part-a.md`, Q1).
- **Level.** 2.
- **Scope.** Command-zone mode only. Name mode (commanders given as definition ids, D1) keeps its own-designated-def reading,
  a known wrong answer for copies (HANDOFF open item O-24).
- **Tests.** `CommandZoneTests.Test_CZ_ControlsACommander_AnyPlayers_NotACopy_INT16`, ablation
  `Test_CZ_Ablation_CommanderByDefId_Fails`.

## INT-17 — 903.9b covers drawing a commander
- **Question.** A draw puts the top card of a library into its owner's hand (121.1). If that card is a commander, may its
  owner put it into the command zone instead (903.9b)?
- **Ruling.** Yes. A draw is a "put into its owner's hand" event, and 903.9b applies "from anywhere". The replacement is
  offered on the draw itself. What follows a redirected draw is a declared approximation (DECISIONS D56 (a)): it is a replaced
  draw, so no "drew a card" fact follows for it.
- **Sources.** Level 1: CR 121.1 (a draw is "putting the top card of their library into their hand"), 903.9b ("If a commander
  would be put into its owner's hand or library from anywhere, its owner may put it into the command zone instead"). Level 4
  (persuasive only, under the older 903.9b wording, which also said "from anywhere"):
  https://tappedout.net/mtg-questions/if-i-return-my-commander-to-my-hand-as-it-gets-discarded-can-i-then-decide-to-return-it-to-my-command-zone-also-what-if-its-put-on-top-of-my-deck-and-i-draw-it-can-i-do-it-then
- **Date.** Ruling 4a1c595, 2026-11-29 (`rulings/2026-11-29-4a1c595-command-zone-part-a.md`, Q3); coded in 0.3.24 (ruling 04ed6c9).
- **Level.** 1.
- **Tests.** `CommandZoneTests.Test_CZ9b_Draw_Q3_ReplacedDrawToCommandZone`, ablation `Test_CZ9b_Ablation_NoDrawCandidate_Fails`.

## INT-18 — 903.9b with other replacements: the controller orders, the owner answers
- **Question.** When a commander controlled by another player would be put into its owner's hand and other replacement effects
  also apply, who orders them, and who decides 903.9b?
- **Ruling.** The affected object's controller orders the replacement effects (616.1); when 903.9b's turn comes, its owner
  decides whether to put it into the command zone.
- **Sources.** Level 1: CR 616.1 (the order goes to "the affected object's controller (or its owner if it has no
  controller)"), 903.9b ("its owner may put it into the command zone instead").
- **Date.** Ruling 4a1c595, 2026-11-29 (`rulings/2026-11-29-4a1c595-command-zone-part-a.md`, Q2); coded in 0.3.24 (ruling 04ed6c9).
- **Level.** 1.
- **Tests.** `CommandZoneTests.Test_CZ9b_StolenCommander_ControllerOrders_OwnerAnswers_Q2`, ablation
  `Test_CZ9b_Ablation_ControllerAnswers_Fails`.

## INT-19 — Computed amounts: read once when applied; current information or LKI; negative is 0
- **Question.** When an effect's amount is computed from the game ("damage equal to the number of Dwarves you control", "life
  equal to its power"), when is it read, from which object information, and what if it is negative?
- **Ruling.** The answer is determined once, when the effect is applied; for a specific object, its current information if
  it's still in the public zone it's expected to be in, else its last known information. A negative result is 0 (except
  where the effect doubles or sets). A spell or ability whose every target is illegal doesn't resolve at all, so its amount
  is never read (the ruling's "Swords to Plowshares on a bounced creature" example: no life is gained).
- **Sources.** Level 1: CR 608.2h ("the answer is determined only once, when the effect is applied"; current information or
  last known information), 107.1b (negative results are 0), 608.2b (the spell or ability is countered if all its targets are
  illegal).
- **Date.** Ruling 9571415, 2026-11-29 (`rulings/2026-11-29-9571415-computed-amounts.md`); coded in 0.3.25.
- **Level.** 1.
- **Tests.** `ComputedAmountTests.Test_CA_CountTakenOnce_TokenMidResolution` (ablation `RecountEachRecipient`),
  `Test_CA_SourceSacrificed_LastKnownPower` (ablation `NoLastKnown`), `Test_CA_DiesTrigger_LastKnownPower`,
  `Test_CA_PumpX_ThenItsPower_CurrentInformation`, `Test_CA_NegativePower_IsZero` (ablation `NoFloor`),
  `Test_CA_TargetBouncedInResponse_Fizzles`.

## INT-20 — Block and damage trigger events: once per creature per combat, once per damage event
- **Question.** How often do "whenever ~ blocks", "whenever ~ becomes blocked" and "whenever ~ is dealt damage" trigger, and
  how often does an ability with several trigger events ("whenever ~ blocks or becomes blocked", "enters or attacks")?
- **Ruling.** "Blocks" triggers once each combat for that creature, even if it blocks several creatures; "becomes blocked"
  triggers once, even if several creatures block it; both read the creature's characteristics as it blocks or becomes blocked.
  "Is dealt damage" triggers once per damage event, however much damage the event holds (combat damage is one event); damage
  that was prevented isn't dealt and triggers nothing. An ability with several trigger events triggers once per event that
  occurs; in combat, "blocks" and "becomes blocked" are separate events, so one creature can't do both in one combat. Bushido N
  is the triggered ability "whenever this creature blocks or becomes blocked, it gets +N/+N until end of turn"; each instance
  triggers separately.
- **Sources.** Level 1: CR 509.3a, 509.3c, 509.3f, 603.2c, 603.2g, 510.2, 702.45a, 702.45b.
- **Date.** Ruling 684f7ce, 2026-11-29 (`rulings/2026-11-29-684f7ce-commander-trigger-events.md`); coded in 0.3.26.
- **Level.** 1.
- **Tests.** `CommanderTriggerTests.Test_CT_Konda_Blocks_GetsPlus5UntilEndOfTurn` (ablation `BlockTriggersNotDetected`),
  `Test_CT_Konda_BlockedByTwo_TriggersOnce` (ablation `BecomesBlockedPerBlocker`), `Test_CT_TwoBushidoInstances_EachTriggers`,
  `Test_CT_Vrondiss_DealtCombatDamageByTwo_TriggersOnce` (ablation `PerMemberIsDealtDamage`), `Test_CT_PreventedDamage_NoTrigger`,
  `Test_CT_Frodo_EntersOrAttacks_EachEventTriggers` (ablation `TestOrOnIgnored`).

## INT-21 — Commander's Plate: "your commander" is read for the grant's controller, at the time it's used
- **Question.** Commander's Plate gives "protection from each color that's not in your commander's color identity". Whose
  commander, with no commander, a colourless one, or two?
- **Ruling.** "Your" is the controller of the Equipment at the time the protection is read (109.5); the identity is the
  combined identity of every commander that player has (903.4, 903.3c). "If your commander is a card that has no colors in its
  color identity, Commander's Plate gives it protection from each color." "If you have no commander, Commander's Plate grants
  no protection abilities. The equipped creature still gets +3/+3." "If you have two commanders and attach Commander's Plate
  to one, it has protection from each color not in your two commanders' combined color identity." (Wizards rulings,
  2020-11-10, Scryfall rulings bulk 2026-11-13, oracle_id cae166de-e681-40a0-83a8-3c17cf40e2fc.) Identity is fixed before the
  game (903.4a), so no layer dependency arises.
- **Sources.** Level 2: the three rulings above. Level 1: CR 109.5, 702.16a, 903.4, 903.4f.
- **Date.** Ruling 3e2c7b6, 2026-12-11 (`rulings/ENGINE-2026-12-11-3e2c7b6.md`, change 5); coded in 0.3.36.
- **Level.** 2.
- **Tests.** `B1ProtectionTests.Test_B1_CommandersPlate_IdentityAndNoCommander` (R/W, colourless, two commanders, none),
  `B1ConditionTests.Test_B1_While_YouIsTheSourcesController` (109.5 for statics; ablation `TestWhileReadsAffected`).

## INT-22 — Anger: a graveyard static's timestamp is when the card goes to the graveyard
- **Question.** Anger's "as long as this card is in your graveyard and you control a Mountain, creatures you control have
  haste" works from the graveyard. What is its timestamp, and does it matter whether a Mountain was there when Anger arrived?
- **Ruling.** "The timestamp for the "in your graveyard" ability is set at the time that this card goes to your graveyard,
  regardless of whether you control a Mountain at that time." (Wizards ruling, 2004-10-04, Scryfall rulings bulk 2026-11-13,
  oracle_id eaabd151-2160-4bff-82c0-3fa88659be98.) The ability functions only from the graveyard (113.6b); its condition is
  read continuously; "you" is the card's owner there (109.5: no controller outside the battlefield and the stack).
- **Sources.** Level 2: the ruling above. Level 1: CR 113.6b, 109.5, 613.7d.
- **Date.** Ruling 3e2c7b6, 2026-12-11 (change 5); coded in 0.3.36.
- **Level.** 2.
- **Tests.** `B1ConditionTests.Test_B1_GraveyardStatic_Anger` (ablation `TestGraveyardStaticsOff`),
  `Test_B1_GraveyardStatic_Anger_NoMountain` (ablation `TestIgnoreStaticCondition`).

## INT-23 — Mirror Shield: the deathtouch partner is read when the block is declared
- **Question.** Mirror Shield grants "whenever this creature blocks or becomes blocked by a creature with deathtouch, destroy
  that creature". When is "with deathtouch" checked, and what happens to the block?
- **Ruling.** "Once a creature without deathtouch has blocked or become blocked by the equipped creature, causing the other
  creature to gain deathtouch won't cause the ability granted by Mirror Shield to trigger." "The ability Mirror Shield grants
  triggers and resolves before combat damage is dealt. That creature won't deal combat damage to the equipped creature or be
  dealt damage by it." "If a creature with deathtouch blocks the equipped creature and is then destroyed, the equipped creature
  remains blocked." (Wizards rulings, 2020-01-24, Scryfall rulings bulk 2026-11-13, oracle_id
  57f2858e-5793-41fc-9bbb-1fdd3b99fe79.) The partner selector is matched at the block event (509.3a/c), one trigger per
  matching partner; the destroyed creature is the trigger object.
- **Sources.** Level 2: the rulings above. Level 1: CR 509.1h, 509.3a, 509.3c, 603.2.
- **Date.** Ruling 3e2c7b6, 2026-12-11 (change 5); coded in 0.3.36.
- **Level.** 2.
- **Tests.** `B1GrantTests.Test_B1_MirrorShield_DeathtouchBlocker` (ablation `TestPartnerIgnored`).

## INT-24 — Cast and becomes-the-target triggers resolve before the spell or ability that caused them
- **Question.** When do "whenever you cast" and "whenever ... becomes the target of a spell or ability" trigger, and do they
  resolve before that spell or ability?
- **Ruling.** "Thunderbreak Regent's ability will resolve before the spell or ability that caused it to trigger." (Wizards ruling
  2015-02-25, oracle_id bb04f927-0348-4a14-9e74-381f18083f6a.) "Electrostatic Infantry's triggered ability resolves before the spell
  that caused it to trigger. The ability will resolve even if that spell is countered." (Wizards ruling 2022-09-09, oracle_id
  ba8883fc-db24-4c3d-ae36-05085089c9cc; Scryfall rulings bulk via mtg-reviewer `tools/card_rulings.py`.) Cast triggers and
  becomes-the-target triggers wait until the spell has been cast and are then put on the stack above it. "Whenever you cast" triggers as the
  spell becomes cast (601.2i). A target becomes one when it is chosen (601.2c; 602.2b for an activated ability; 603.3d for a triggered ability
  as it is put on the stack); the engine reads it once the spell is cast or the ability activated (declared, D94). A copy is not cast (707.10),
  so it triggers nothing that says "cast"; its targets do become targets (INT-59).
- **Sources.** Level 2: the rulings above. Level 1: CR 601.2c, 601.2i, 602.2b, 603.3d, 707.10.
- **Date.** Ruling 6233943, 2026-12-11 (§9 Q5); coded in 0.3.37. Corrected 2026-12-24 (D94): the moment, and copies.
- **Level.** 2.
- **Tests.** `B2TriggerTests.Test_B2_CastSpell_AsCast_CostReduced_TypeFilter_CopyNeverTriggers` (ablation `CopyIsCast`),
  `Test_B2_Thunderbreak_OpponentRemoval_ThreeDamageFirst_OwnSpellNoTrigger`.

## INT-25 — Hone counters are a rule of the counter, not an ability
- **Question.** Dwalin puts hone counters on Equipment. What does a hone counter do, and does it survive "lose all abilities"?
- **Ruling.** "A creature equipped by an Equipment with hone counters on it gets +1/+0 for each hone counter on that Equipment.
  This effect is from the counter itself rather than an ability on the Equipment, so even if the Equipment loses some of its
  abilities, each hone counter will still grant +1/+0 to the creature." "The power boost applies only while the Equipment with
  hone counters is attached to a creature. If an Equipment with hone counters on it becomes unattached from a creature, leaves the
  battlefield, or has its hone counters removed, the power of the creature changes immediately." "Hone counters can be put on any
  Equipment ..." (Wizards rulings 2026-06-29, Dwalin, Weaponmaster, oracle_id cee583b7-7cc3-40ea-a227-b760839ec291.)
- **Sources.** Level 2: the rulings above. Level 1: CR 122.1j.
- **Date.** Ruling 6233943, 2026-12-11 (change 3); coded in 0.3.37.
- **Level.** 2.
- **Tests.** `B2TriggerTests.Test_B2_Hone_PlusOnePerCounter_MovesWithEquipment_EndsOnRemovalAndLeaving` (ablation `TestHoneIgnored`).

## INT-26 — Gimli dying with the creatures: it triggers for each
- **Question.** "Whenever a creature an opponent controls dies, Gimli deals 1 damage to that creature's controller." If Gimli dies
  at the same time, does it trigger?
- **Ruling.** "If Gimli, Counter of Kills dies at the same time as one or more creatures an opponent controls, the last ability will
  trigger for each of those other creatures." (Wizards ruling 2023-06-16, oracle_id 96ebcd8b-ae3c-47b0-b895-bfc9848713e5.) Leave
  watchers look back (603.10a); "that creature's controller" is its last-known controller.
- **Sources.** Level 2: the ruling above. Level 1: CR 603.10a.
- **Date.** Ruling 6233943, 2026-12-11; coded in 0.3.37.
- **Level.** 2.
- **Tests.** `B2TriggerTests.Test_B2_Gimli_DiesWithThem_TriggersForEach`, `Test_B2_Dies_TriggerPlayer_IsTheDeadCreaturesController`.

## INT-27 — Reveal lands: any land card with the subtype, never the entering land, and a tapped instruction still wins
- **Question.** "As this enters, you may reveal a Mountain or Plains card from your hand. If you don't, it enters tapped." Which cards can be revealed, and what if an effect puts it onto the battlefield tapped?
- **Ruling.** "You may reveal any land card with either or both of the appropriate subtypes. It doesn't have to be a basic land card." "The \"Snarl\" itself doesn't have any land subtypes. You can't reveal one to satisfy the ability of another." "If an effect instructs you to put one of these lands onto the battlefield tapped, it will still enter the battlefield tapped even if you reveal a land card from your hand." (Furycalm Snarl, 2021-04-16; Game Trail 2016-04-08 says the same.) The choice is made before it enters (614.12a) and the revealed card is shown to all (701.20a). The engine still asks when the land would enter tapped anyway (ruling 41a321a Q2). "If a land card with an appropriate subtype is entering the battlefield from your hand at the same time …, you may reveal the other land": unreachable today (no effect moves a card from hand to the battlefield); the first such effect adds the test.
- **Sources.** Level 2: Furycalm Snarl https://api.scryfall.com/cards/be47f44a-ff02-40a3-afe4-b57071eb75d6/rulings (oracle_id 651dea9c-2375-4e44-8e65-ba8e40f0c0ef); Game Trail https://api.scryfall.com/cards/2a84a604-7b05-4716-bcd8-40d2acdb76e8/rulings (oracle_id 00de57d2-7cb6-4337-9bc6-f6711e4dfabf). Level 1: CR 614.12a, 701.20a.
- **Date.** Ruling 72e517c-batch3 (rule 1) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3EntryTests.Test_B3_Entry_RevealLand_RevealEntersUntapped_DeclineEntersTapped`, `Test_B3_Entry_RevealLand_NoDragonNotAsked_Tapped`, `Test_B3_Entry_RevealLand_AskedEvenWhenTappedAnyway` (ablation `RevealNotAsked`).

## INT-28 — Opponents are counted when the land enters
- **Question.** "This land enters tapped unless you have two or more opponents." Starting opponents, or current ones?
- **Ruling.** "Count the number of opponents you currently have, not how many you started with. If your four-player game is down to you and a single opponent, the land enters the battlefield tapped." "If an effect puts the land onto the battlefield tapped, having two or more opponents won't untap it." (Spectator Seating, 2020-11-10; Spire Garden 2018-06-08 agrees.)
- **Sources.** Level 2: Spectator Seating https://api.scryfall.com/cards/4c62dcfc-4bc8-4551-b3c7-9eec26be3362/rulings (oracle_id cf6d10ed-85c3-48f2-8ba0-2960e03b408b); Spire Garden https://api.scryfall.com/cards/48444c3e-2068-4961-a9cd-9398052e5bd6/rulings. Level 1: CR 102.3, 800.4a.
- **Date.** Ruling 72e517c-batch3 (rule 2) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3LandTests.Test_B3_Seating_OneOpponentEntersTapped`, `Test_B3_Seating_TwoOpponentsUntapped`, `Test_B3_Seating_OpponentLeftCountsNow` (ablation `TestOpponentsCountStarting`).

## INT-29 — Other-scope entry replacements read the permanent as it would exist on the battlefield
- **Question.** "Creatures your opponents control enter tapped." Which object state decides whether it applies?
- **Ruling.** 614.12: "to determine which replacement effects apply and how they apply, check the characteristics of the permanent as it would exist on the battlefield, taking into account replacement effects that have already modified how it enters the battlefield (see rule 616.1), continuous effects from the permanent's own static abilities that would apply to it once it's on the battlefield, and continuous effects that already exist and would apply to the permanent." So the controller it enters under and its types after a copy decide it; an opponent's land and your own creature are unaffected; tokens are affected (614.1d, ruling 41a321a Q7).
- **Sources.** Level 1: CR 614.1d, 614.12 (vendored CR 2026-11-06). Ruling 72e517c-batch3 rule 3.
- **Date.** Ruling 72e517c-batch3 (rule 3) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 1.
- **Tests.** `B3EntryTests.Test_B3_Entry_Authority_OpponentCreatureTapped_OwnAndLandsNot_LifeWatcher`, `Test_B3_Entry_Authority_OpponentToken_EntersTapped`, `Test_B3_Entry_Authority_BothOrders_WithOwnCounter`, `Test_B3_Entry_Authority_DecidedAsItWouldExist_CopyOfCreature` (ablation `OtherOnOldState`).

## INT-30 — Enter as a copy: chosen first, then the copied entry abilities; unattached; tokens too
- **Question.** "You may have this enter as a copy of any Equipment on the battlefield." When is the copy chosen, which entry abilities apply, and is it attached?
- **Ruling.** "Masterwork of Ingenuity enters the battlefield unattached. It doesn't enter attached to the same creature as the Equipment it copies." (2020-08-07.) The choice is made before it enters and is not targeting (707.5, 614.12a); the copy effect is applied first (616.1c), then the copied "as enters" / "enters with" abilities (707.5, 616.1f). A double-faced permanent is copied by its face that is up (707.8). A token runs the same path, so a token copy gets the copied entry abilities (111.1, 614.12; ruling 41a321a Q1; O-16 closed).
- **Sources.** Level 2: Masterwork of Ingenuity https://api.scryfall.com/cards/80b38b13-fc19-4ffc-8100-249f9eb8cca6/rulings (oracle_id 35d458fb-dfdb-41e4-92e3-f0fd392e1c69). Level 1: CR 616.1c, 616.1f, 707.5, 707.8.
- **Date.** Ruling 72e517c-batch3 (rule 4) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3EntryTests.Test_B3_Entry_Masterwork_CopiesEquipmentWithEntersTapped` (ablation `CopyAfterEntries`), `Test_B3_Entry_Masterwork_DeclineCopy_EntersAsItself`, `Test_B3_Entry_Masterwork_CopyWithChoose_MakesItsOwnChoice`, `Test_B3_Entry_Masterwork_BothOrders_TwoEntriesAfterCopy`; `C1Tests.Test_C1_TokenCopy_GetsCopiedEntryCounters_O16Closed` (ablation `TokenNoSelfEntries`).

## INT-31 — Choose a creature type as it enters; each source binds its own choice
- **Question.** "As Urza's Incubator enters, choose a creature type." When, from which list, and do two stack?
- **Ruling.** "You choose a creature type right as it enters, before any continuous effects are applied or trigged abilities trigger." "Multiple Incubators are cumulative." (2004-10-04.) The list is 205.3m's creature types (vendored data, I9). The choice is not copiable (707.2): a copy entering makes its own (707.5).
- **Sources.** Level 2: Urza's Incubator https://api.scryfall.com/cards/c4589226-6072-409b-b598-ebd87f675a6a/rulings (oracle_id b380c04b-0bce-4328-8f0a-1425e48bee72). Level 1: CR 614.1c, 614.12a, 205.3m.
- **Date.** Ruling 72e517c-batch3 (rule 5) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3EntryTests.Test_B3_Entry_Incubator_ChosenTypeReducesThatType_TwoCumulative` (ablation `TestChosenIgnored`: `Test_B3_Entry_Incubator_Ablation_ChosenIgnored`), `Test_B3_Entry_ChosenReference_Loader`, `Test_B3_Entry_Masterwork_CopyWithChoose_MakesItsOwnChoice`.

## INT-32 — Mana with a restriction or a rider keeps it until spent; riders only reward a matching spell
- **Question.** Fíli and Kíli's "spend this mana only to cast a Dwarf, Equipment or Saga spell" and Carnelian Orb's "when that mana is spent to cast a Dragon creature spell, it gains haste": how do they travel and when does the rider apply?
- **Ruling.** "If the mana from Carnelian Orb of Dragonkind is spent to pay any part of the Dragon creature spell's cost, including an alternative or additional cost, the Dragon will gain haste until end of turn." "If the mana is spent on a non-Dragon spell that becomes a Dragon later in the turn, that creature won't have haste." "The mana created by Carnelian Orb of Dragonkind can be spent on anything, not just Dragon creature spells." (2022-06-10.) The restriction or rider stays with the mana in the pool until it is spent or empties (106.4, 106.6); the haste reaches the permanent the spell becomes (400.7a). Default spending order when the payer names no piles (ruling 41a321a Q5): legal restricted piles, matching rider piles, untagged, other riders.
- **Sources.** Level 2: Carnelian Orb of Dragonkind https://api.scryfall.com/cards/6db2741d-2722-4eb7-b09d-0d81649c7ca2/rulings (oracle_id 651c967c-8f71-4eb5-b22f-545e55ea050e). Level 1: CR 106.4, 106.6, 400.7a, 601.2h.
- **Date.** Ruling 72e517c-batch3 (rule 6) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3ManaTests.Test_B3_RestrictedMana_RefusedForNonDwarf`, `Test_B3_RestrictedMana_PaysForDwarf`, `Test_B3_RestrictedMana_Ablation_IgnoreRestriction`, `Test_B3_RiderMana_SavedForDragon`, `Test_B3_RiderMana_SpentOnNonDragon_NoGrant`, `Test_B3_RiderMana_Ablation_RiderLast`.

## INT-33 — "Could produce" is colours only, from the effects of mana abilities, with no self-feeding loop
- **Question.** Exotic Orchard: "Add one mana of any color that a land an opponent controls could produce." What counts?
- **Ruling.** "Exotic Orchard checks the effects of all mana-producing abilities of lands your opponents control, but it doesn't check their costs." "Lands that produce mana based only on what other lands \"could produce\" won't help each other unless some other land allows one of them to actually produce some type of mana." "Exotic Orchard can't be tapped for colorless mana, even if a land an opponent controls could produce colorless mana." "[It] doesn't care about any restrictions or riders … It just cares about colors of mana." (2009-02-01.) Built as a least fixed point (106.7). Replacement effects on mana abilities: none exist today, so the hook is vacuous.
- **Sources.** Level 2: Exotic Orchard https://api.scryfall.com/cards/0a4a51a3-fb8b-4611-8f94-fbcab547423c/rulings (oracle_id 27b047e3-0d41-45e2-98e9-9391d7923a1e). Level 1: CR 106.7.
- **Date.** Ruling 72e517c-batch3 (rule 7) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3ManaTests.Test_B3_CouldProduce_OpponentsLands`, `Test_B3_CouldProduce_TwoOrchardsNoLoop` (ablation `GreatestFixedPoint`).

## INT-34 — Hybrid symbols: each colour, the larger half for mana value, both colours for identity
- **Question.** Dwalin costs {1}{R/W}; Rugged Prairie's ability costs {R/W}. How do hybrid symbols count and pay?
- **Ruling.** 107.4e: a hybrid symbol "represents a cost that can be paid in one of two ways"; 202.2d: a hybrid symbol is each of its colours; 202.3f: it counts as its largest component in mana value; 903.4: identity includes both colours. Paying it is a payment choice (601.2h), logged. Phyrexian mana (107.4f) is not built: rejected by name, O-45.
- **Sources.** Level 1: CR 107.4e, 202.2d, 202.3f, 601.2h, 903.4 (vendored CR 2026-11-06). Ruling 72e517c-batch3 rule 7.
- **Date.** Ruling 72e517c-batch3 (rule 8) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 1.
- **Tests.** `B3ManaTests.Test_B3_Hybrid_Characteristics` (ablation `TestHybridCountsTwo`: `Test_B3_Hybrid_Ablation_HybridCountsTwo`), `Test_B3_Hybrid_DwalinPaidEitherWay`, `Test_B3_Hybrid_NamedHalfIsHonoured`, `Test_B3_Prairie_HybridCostAndCombinations`, `Test_B3_ManaSymbols_NamedAtLoad`.

## INT-35 — "Activate only if" on a mana ability: still a mana ability, not offered while the condition is false
- **Question.** Temple of the False God: "{T}: Add {C}{C}. Activate only if you control five or more lands." Is it a mana ability, and is it offered while paying?
- **Ruling.** 605.1a's criteria don't mention activation restrictions, so it stays a mana ability; it is activated by 602 (605.3), and a player can't begin to activate an ability that is prohibited from being activated (602.5). So it is not offered while paying (601.2g), `Payable` agrees, and a direct activation is a rejection (I15). Citation note: ruling 72e517c-batch3 cites 602.5b, which is about restrictions that persist across control changes; the rule that carries "activate only if" here is 602.5 with 605.3 and 605.1a (walkthrough §3.5).
- **Sources.** Level 1: CR 602.5, 605.1a, 605.3, 601.2g (vendored CR 2026-11-06). Ruling 72e517c-batch3 rule 8.
- **Date.** Ruling 72e517c-batch3 (rule 9) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 1.
- **Tests.** `B3LandTests.Test_B3_Temple_FourLandsNoManaFiveLandsMana` (ablation `TestActivateIfIgnored`: `Test_B3_Temple_Ablation_ConditionIgnored`), `Test_B3_Temple_PaysOnlyAtFiveWhilePaying`, `Test_B3_Verge_NoIslandOrPlains_OnlyWhite`, `Test_B3_Verge_NonBasicPlains_BlueOffered`.

## INT-36 — Transform and Path of Mettle // Metzali
- **Question.** What does a transforming double-faced card have where, and how do Path of Mettle's and Metzali's abilities read?
- **Ruling.** 712.6a: outside the battlefield and stack only the front face's characteristics; 712.6d: a transformed permanent's mana value is its front face's; 701.27c: it is the same object; 701.27g: its own ability transforms it only if it hasn't transformed since the ability went on the stack; 903.4d: identity includes the back face. Path of Mettle (2018-01-19): "Path of Mettle's first ability deals 1 damage to each creature that doesn't have any of the four listed abilities." "For Path of Mettle's last ability to trigger, any two attacking creatures you control need to each have any one of the four listed abilities." "A creature that was put onto the battlefield attacking didn't attack, so it can't be chosen at random." "A creature that attacked and was removed from combat … still attacked, so it can be chosen at random." "A creature with hexproof can be chosen at random. It will be destroyed." "A creature with indestructible can be chosen at random. It won't be destroyed." "Players can't take actions between choosing the creature at random and destroying it." The random pick is the seeded stream's next value, logged (I8).
- **Sources.** Level 2: Path of Mettle https://api.scryfall.com/cards/66d9d524-3611-48d9-86c9-48e509e8ae70/rulings (oracle_id db9ea3f9-c723-422f-98cc-a3ef7ca2c290). Level 1: CR 701.27, 712, 903.4d, 508.3d.
- **Date.** Ruling 72e517c-batch3 (rule 10) and ruling 41a321a, 2026-12-12; coded in 0.3.38.
- **Level.** 2.
- **Tests.** `B3FacesTests.Test_B3_Faces_TwoDefinitionsLinked`, `Test_B3_Faces_PathOfMettle_TransformsAfterTwoQualifyingAttackers`, `Test_B3_Faces_SecondTransformTrigger_DoesNothing` (ablation `TransformIgnoresStamp`), `Test_B3_Faces_LeavingTheBattlefield_FrontUp`, `Test_B3_Faces_Gates`; `B3PathOfMettleTests.Test_B3_PathOfMettle_EntersDamagesEachCreatureWithoutTheFourKeywords`, `Test_B3_PathOfMettle_AttackWithAtLeastTwo_Threshold` (ablation `AtLeastIgnored`), `Test_B3_PathOfMettle_RandomDestroy_HitsHexproof_SkipsNonAttackers`, `Test_B3_PathOfMettle_RandomDestroy_IndestructibleSurvives`, `Test_B3_PathOfMettle_RandomPick_IsTheSeededStreamsNext` (ablation `RandomFreshStream`).

## INT-37 — Damage has an amount stage and a result stage (Worship)
- **Question.** Where does Worship ("damage that would reduce your life total to less than 1 reduces it to 1 instead") apply, and what reads the dealt amount?
- **Ruling.** 120.4b/120.4c: replacement and prevention effects change the damage event (amount stage); effects that interact with its results, such as life loss, apply after the amount is final (result stage). Worship is a result-stage effect: "It reduces your life total to 1, not the damage to 1." The damage is still dealt and counted (lifelink, Dragonborn Champion, commander damage 903.10a read the full amount), and loss of life bypasses Worship. Worship is never offered in a 616.1 order request. Below 1 already: life unchanged (declared approximation, DECISIONS D76).
- **Sources.** Level 2: Worship https://scryfall.com/card/ss2/7 (rulings 2004-10-04), fetched 2026-12-17 and again 2026-12-18. Level 1: CR 120.4, 616.1.
- **Date.** Ruling ENGINE-2026-12-17-batch4, review 3e69875 (Q2); coded in 0.3.42.
- **Level.** 2.
- **Tests.** `Batch4DamageTests.Test_B4_Worship_FloorsLife_DamageStaysDealt_GateNeedsCreature`, `Test_B4_Worship_Lifelink_GainsTheFullAmount`, `Test_B4_Worship_LoseLife_Bypasses`, `Test_B4_Dragonborn_Worship_StillFive` (ablations `WorshipAsAmount`).

## INT-38 — Torbran adds 2 per damage event, the affected player orders it
- **Question.** How does Torbran's "+2" meet prevention and redirection, and divided damage?
- **Ruling.** Rulings 2019-10-04: the extra 2 is dealt by the original source; the affected player or the affected permanent's controller chooses the order of Torbran and other replacement or prevention effects (616.1); if all the damage is prevented, Torbran no longer applies; divided or assigned damage is divided first, then each part gets +2 (a 5/5 trampler assigning 2 and 3 deals 4 and 5). The engine re-checks applicability after each applied effect and re-asks the order (616.1e).
- **Sources.** Level 2: Torbran https://scryfall.com/card/sld/463 (rulings 2019-10-04), fetched 2026-12-17 and 2026-12-18. Level 1: CR 616.1, 510.1.
- **Date.** Ruling ENGINE-2026-12-17-batch4; coded in 0.3.42.
- **Level.** 2.
- **Tests.** `Test_B4_Torbran_AddsTwo_ToOpponentsAndTheirPermanents_RedSourcesYouControlOnly`, `Test_B4_Torbran_DividedCombatDamage_FourAndFive`, `Test_B4_TwoTorbrans_AddFour_BothOrders`, `Test_B4_Pair_Torbran*` (both orders each), ablations `NoRecheck`, `NoReask`.

## INT-39 — Choosing a source, and a redirect whose new recipient is gone (Opal-Eye)
- **Question.** What can be chosen for "a source of your choice", and what happens to the redirect if Opal-Eye is gone?
- **Ruling.** 609.7a: the source chosen is an object (a permanent, a spell on the stack, an object in the command zone, or an object referred to by an object on the stack or a waiting effect); it does not target. The engine offers permanents, stack spells and command-zone objects; the "referred to by" objects are left out (declared, DECISIONS D76). 614.9: a redirect to a creature that is no longer on the battlefield or no longer a creature does nothing, and the entry stays unused. "The next time" covers every damage event of the chosen source in one simultaneous dealing, then retires (declared interpretation, review Q1, D76). No official ruling was found for Opal-Eye.
- **Sources.** Level 1: CR 609.7a, 614.9, 400.7. Searched Scryfall bok/17 and two FAQ pages on 2026-12-17: no ruling.
- **Date.** Review 3e69875 (Q1, change 3); coded in 0.3.42.
- **Level.** 1, with a declared interpretation.
- **Tests.** `Test_B4_OpalEye_RedirectsTheChosenSourceOnce_ThenRetires`, `Test_B4_OpalEye_Trampler_BothEventsOfOneDealing_Redirected`, `Test_B4_OpalEye_Gone_DamageStays`, `Test_B4_OpalEye_SourceOptions_NoGraveyardCard_AndTheResponseMatters`, `Test_B4_OpalEye_Shield_PreventsTheNextOne`, ablation `NoRedirectGate`.

## INT-40 — Attack costs are paid per attacker; Phyrexian mana is mana or 2 life
- **Question.** How do Ghostly Prison and Norn's Annex charge, and how is a Phyrexian symbol paid?
- **Ruling.** 508.1g–h: costs to attack are totalled over the declared attackers and paid at once; a player may decline and redeclare. Ghostly Prison: "{2} for each creature they control that's attacking you"; a creature that can't attack you can still attack your planeswalker (ruling 2014-02-01); in Two-Headed Giant the cost is paid once per creature (2007-02-01). 107.4f: each Phyrexian symbol is paid with one mana of its colour or 2 life. Vigilance does not exempt a creature that taps for mana to pay (review Q4).
- **Sources.** Level 2: Ghostly Prison https://scryfall.com/card/f10/2 (rulings 2007-02-01, 2014-02-01), fetched 2026-12-17 and 2026-12-18; Norn's Annex https://scryfall.com/card/cmm/829 (ruling 2011-06-01, fetched 2026-12-17; re-fetches on 2026-12-18, at E4 and again at E5b, failed at the site). Level 1: CR 508.1g, 508.1h, 107.4f, 119.4.
- **Date.** Ruling ENGINE-2026-12-17-batch4, review 3e69875 (Q4, change 5); coded in 0.3.42.
- **Level.** 2.
- **Tests.** `Batch4AttackCostTests.*` (`Test_B4_GhostlyPrison_PerAttacker`, `Test_B4_NornsAnnex_AttackPaidWithLife`, `Test_B4_NornsAnnex_Cast_LifeOrMana`, `Test_B4_AttackCost_VigilantManaCreature_Pays`, ablation `NoAttackCost`).

## INT-41 — Spells cast this turn (Rule of Law) and can't cast (Silence)
- **Question.** What does "each player can't cast more than one spell each turn" count, and when does Silence stop?
- **Ruling.** Rulings 2019-07-12: Rule of Law counts every spell cast that turn, including spells cast before it entered, and a countered spell still counts. Copies created by a cast (707.12) count; copies put on the stack another way (707.10) are not cast and don't count. 101.2: a "can't" wins over a permission (Norika). Silence's "this turn" ends at the turn's end.
- **Sources.** Level 2: Rule of Law https://scryfall.com/card/m20/35 (rulings 2019-07-12), fetched 2026-12-17 and 2026-12-18. Level 1: CR 101.2, 601.2, 707.10, 707.12.
- **Date.** Review 3e69875 (change 2); coded in 0.3.42.
- **Level.** 2.
- **Tests.** `Batch4CastTests.*`, `Test_B4_Norika_CantCastStillApplies`.

## INT-42 — Block requirements are obeyed as far as possible (Grappling Hook)
- **Question.** How is "target creature blocks it this combat if able" checked when other restrictions (menace) apply?
- **Ruling.** 509.1c: the defending player's declaration must obey the maximum number of requirements possible without breaking a restriction. A menace attacker's lone required blocker is not required unless a second creature can join it. The engine searches declarations with a bound and logs the path it took (review Q3, DECISIONS D78).
- **Sources.** Level 1: CR 509.1c, 702.110b.
- **Date.** Review 3e69875 (Q3); coded in 0.3.42.
- **Level.** 1.
- **Tests.** `Batch4BlockTests.*` (`Test_B4_GrapplingHook_GreedyPath_Noted`, ablation `NoBlockRequirement`).

## INT-43 — An additional combat phase (Genji Glove)
- **Question.** What does "after this phase, there is an additional combat phase" add?
- **Ruling.** 500.8: the added phase comes directly after the current one, with all its steps; no main phase is added unless the effect says so. Genji Glove's first-combat condition reads the combat phases already begun this turn.
- **Sources.** Level 1: CR 500.8, 505.1. No Level 2 ruling found.
- **Date.** Ruling ENGINE-2026-12-17-batch4; coded in 0.3.42.
- **Level.** 1.
- **Tests.** `Test_B4_GenjiGlove_SecondCombat_UntappedDoubleStrike`, ablation `NoExtraCombat`.

## INT-44 — Myriad (Blade of Selves)
- **Question.** Who gets token copies, and what do they do?
- **Ruling.** 702.116a and rulings 2015-11-04: for each opponent other than the defending player you may create a token copy tapped and attacking that player; the tokens are exiled at end of combat; each instance triggers separately; with one opponent no tokens; the tokens were never declared as attackers, so attack triggers and attack costs don't apply. Approximations (DECISIONS D78): no tokens if the source has left (the CR uses last known information), players only (no planeswalker choice), the tokens are exiled one at a time.
- **Sources.** Level 2: Blade of Selves https://scryfall.com/card/c15/51 (rulings 2015-11-04), fetched 2026-12-17 and 2026-12-18. Level 1: CR 702.116a, 508.3.
- **Date.** Ruling ENGINE-2026-12-17-batch4; coded in 0.3.42.
- **Level.** 2.
- **Tests.** `Batch4MyriadTests.*`.

## INT-45 — Reflexive trigger (Thorin)
- **Question.** When does "When you do, …" trigger, and on what?
- **Ruling.** 603.12: a reflexive triggered ability triggers once the earlier part of the resolving ability is done, if it was done, and is put on the stack the next time a player would receive priority. Thorin's counts only Equipment attached by that resolution.
- **Sources.** Level 1: CR 603.12. No Level 2 ruling found.
- **Date.** Ruling ENGINE-2026-12-17-batch4; coded in 0.3.42.
- **Level.** 1.
- **Tests.** `Batch4ThorinTests.*` (`Test_B4_Thorin_AlreadyAttached_DoesNotCount`, ablation `NoReflexive`).

## INT-46 — "Draw two instead" and "skip that draw" on one draw (Thought Reflection, Island Sanctuary)
- **Question.** One draw meets "draw two cards instead" and "skip that draw". Does the drawing player choose the order, and how many cards are drawn in each order?
- **Ruling.** The drawing player chooses the order (616.1). Skip first: the draw is skipped, 0 cards. Draw-two first: the draw becomes two draws; draw-two never applies to them again (614.5), and the skip applies to each of them, so 0 cards. An optional skip is decided per draw. 0 cards in either order; the order is still asked.
- **Sources.** Level 2: Thought Reflection, Wizards rulings 2020-08-07: "If two or more replacement effects would apply to a card-drawing event, the player who's drawing the card chooses what order to apply them." and "The effects of multiple Thought Reflections are cumulative." (https://scryfall.com/card/2xm/72/thought-reflection). Island Sanctuary, Wizards ruling 2004-10-04: "If you get multiple draws or you use a spell or ability during the draw step to draw extra cards, you can have the replacement effect apply to any one or all of those." (https://scryfall.com/card/me4/15/island-sanctuary). Level 1: CR 614.5, 616.1.
- **Date.** Ruling ENGINE-2026-12-18-batch5a, review Q1 (2026-12-18); coded in 0.3.44.
- **Level.** 2.
- **Tests.** `E5aOrderTests.Test_E5a_Draw_Skip_vs_DrawTwo_BothOrders_ZeroCards` (both orders).

## INT-48 — Swords to Plowshares: life from the exiled creature's last-known power
- **Question.** Swords to Plowshares exiles target creature and "its controller gains life equal to its power". The creature has left the battlefield when the life is gained: which power, and which controller?
- **Ruling.** Use the creature's power as it last existed on the battlefield; the player who gains life is its controller as it last existed (608.2h, last-known information).
- **Sources.** Level 2: Swords to Plowshares, Wizards ruling 2022-12-08: "Use the power of the creature from when it was last on the battlefield to determine how much life is gained." (given by the reviewer, go-ahead on PR 20; not re-fetched by the builder). Level 1: CR 608.2h.
- **Date.** Ruling ENGINE-2026-12-18-batch5, review Q3 (2026-12-18); recorded in 0.3.45, coded in 0.3.46.
- **Level.** 2.
- **Tests.** `Batch5ListTests.Test_B5_Swords_ExilesAndControllerGainsLastKnownPower`, `Test_B5_Swords_StolenCreature_ControllerWhenItLeftGains` (each with an ablation).

## INT-49 — "If you do": did the player choose to do it
- **Question.** "You may [action]. If you do, [effect]": does "if you do" check what happened, or what the player chose? And an optional action that can't be done when reached?
- **Ruling.** It checks whether the player chose to do (or pay) it, regardless of what actually happened (CR 118.12, the Dermoplasm example). An optional action that can't be done when it is reached can't be chosen, so it counts as not done (CR 118.12's Standstill example, 608.2d).
- **Sources.** Level 1: CR 118.12, 608.2d (review Q4 and addition 1).
- **Date.** Ruling ENGINE-2026-12-18-batch5, review Q4 (2026-12-18); recorded in 0.3.45, coded in 0.3.46.
- **Level.** 1.
- **Tests.** `Batch5ListTests.Test_B5_TriggerList_IfYouDo_YesAndNo`, `Test_B5_TriggerList_IfYouDont_YesAndNo`, `Test_B5_OptionalImpossible_CountsAsNotDone` (with its ablation).

## INT-50 — Heroic Intervention: which permanents
- **Question.** "Permanents you control gain hexproof and indestructible until end of turn": does a permanent that enters, or that you gain control of, later that turn gain them?
- **Ruling.** No. The affected set is fixed as the spell resolves (611.2c); later arrivals and permanents you gain control of later are not in it, and a permanent in it keeps the effect even if it stops matching (Call to Glory: a creature that stops being a Samurai keeps +1/+1).
- **Sources.** Level 2: Heroic Intervention, Wizards ruling 2020-06-23 (quoted in walkthrough 2026-12-19-batch6b §3; not re-fetched by the builder). Level 1: CR 611.2c.
- **Date.** Ruling ENGINE-2026-12-19-batch6b, walkthrough review G3 (2026-12-19); coded in 0.3.51.
- **Level.** 2.
- **Tests.** `Batch6bTests.Test_B6b_Group_LockedAtResolution_LaterArrivalAndStolenUnaffected` (ablation: set read live), `Test_B6b_G3_CallToGlory_SamuraiLosesSubtype_KeepsBonus`.

## INT-51 — Blacksmith's Skill: "if it's an artifact creature" is read at resolution
- **Question.** The target was not an artifact creature when Blacksmith's Skill was cast but is one when it resolves. Does it get +2/+2?
- **Ruling.** Yes. The condition is checked as that part of the effect is reached (608.2c); a target that became an artifact creature after casting gets +2/+2, a noncreature artifact gains only the keywords.
- **Sources.** Level 2: Blacksmith's Skill, Wizards ruling 2021-06-18 (quoted in walkthrough 2026-12-19-batch6b §3; not re-fetched by the builder). Level 1: CR 608.2c.
- **Date.** Ruling ENGINE-2026-12-19-batch6b (2026-12-19); coded in 0.3.51.
- **Level.** 2.
- **Tests.** `Batch6bTests.Test_B6b_BlacksmithsSkill_IfArtifactCreature` (ablation: `if` ignored).

## INT-52 — Rile: prevented damage, illegal target
- **Question.** Rile's damage is prevented: does the creature still gain trample, and do you draw? The target is illegal as Rile resolves: do you draw?
- **Ruling.** Prevented damage: the creature still gains trample and you draw (the effects don't depend on the damage). Illegal target: the whole spell does nothing and you don't draw (608.2b).
- **Sources.** Level 2: Rile, Wizards rulings 2017-09-29 (quoted in walkthrough 2026-12-19-batch6b §3; not re-fetched by the builder). Level 1: CR 608.2b.
- **Date.** Ruling ENGINE-2026-12-19-batch6b (2026-12-19); coded in 0.3.51.
- **Level.** 2.
- **Tests.** `Batch6bTests.Test_B6b_Rile_PreventedStillTrample_TargetGoneNoDraw`.

## INT-53 — Strength-Testing Hammer: "if it has the greatest power" after the creature left
- **Question.** The equipped creature leaves the battlefield before the Hammer's trigger resolves. What power does "if it has the greatest power or is tied for greatest power among creatures on the battlefield" read?
- **Ruling.** Its last-known power, as it last existed on the battlefield (608.2h), compared with the greatest power among creatures on the battlefield now. It gets no +X/+0 (a new object, 400.7).
- **Sources.** Level 1: CR 608.2h, 400.7. No Wizards ruling covers it (walkthrough review Q1, 2026-12-19: build it on 608.2h, recorded here).
- **Date.** Walkthrough review ENGINE-2026-12-19-61333c5, Q1 (2026-12-19); coded in 0.3.51.
- **Level.** 1.
- **Tests.** `Batch6bTests.Test_B6b_Hammer_CreatureGone_LastKnownPower` (ablation: no last-known information), `Test_B6b_Hammer_PlusXIsTheFinalResult_ThenDraw`.

## INT-54 — Results tables: the row is part of the same ability
- **Question.** After a roll with a results table, does any player get priority before the row's effects, and when are the row's targets chosen?
- **Ruling.** The table is part of the ability (706.3b): the row's effects happen right after the roll, before the ability's next effect, with no priority in between; any target is chosen when the ability is put on the stack, before the roll.
- **Sources.** Level 2: Component Pouch, Wizards ruling 2021-07-23 (quoted in walkthrough 2026-12-19-batch6b §4; not re-fetched by the builder). Level 1: CR 706.3a-b.
- **Date.** Ruling ENGINE-2026-12-19-batch6b, D86 (2026-12-19); coded in 0.3.51 (rows take untargeted effects only).
- **Level.** 2.
- **Tests.** `Batch6bTests.Test_B6b_ResultsTable_PicksRowAtBoundaries` (ablation: row off by one), `Test_B6b_ResultsTable_PauseInRow_ResumesSameRow` (ablation: row not spliced).

## INT-55 — "The first equip ability you activate each turn" counts equips made before the permanent arrived
- **Question.** Kíli, Bruenor, Forge Anew: does an equip activated earlier this turn, before the card was on the battlefield, use up "the first"?
- **Ruling.** Yes. "First each turn" is a fact about the turn: the {0} choice is offered only while no equip ability was activated this turn.
- **Sources.** Level 1: the card's words. None on equip; level 2 by analogy, official rulings on the same wording ("for the first time each turn", "your second spell each turn"), quoted under B in ruling ENGINE-2026-12-23-0a5d4c0-e9a-walkthrough-review.
- **Date.** 2026-12-23, D91; coded in 0.3.57. Agreed by the user, 2026-12-23.
- **Level.** 1 (2 by analogy).
- **Tests.** `BatchE9aTests.Test_E9a_LateArrival_And_Reset`, `Test_E9a_PrintedUsesItUp`, `Test_E9a_FreeFirstEquip_OncePerTurn`.

## INT-56 — "This ability triggers only once each turn" with an additional-trigger effect (Kíli with Bifur)
- **Question.** Bifur makes an ability trigger an additional time. Does Kíli draw one card or two?
- **Ruling.** One. How many times the ability triggers is worked out with Bifur first; its own limit then leaves one each turn. The limit is per object (400.7).
- **Sources.** Level 1: CR 603.2d. No official ruling on the pair. Level 4: the answer quoted under A in the same review.
- **Date.** 2026-12-23, D91; coded in 0.3.57. Agreed by the user, 2026-12-23.
- **Level.** 1.
- **Tests.** `BatchE9aTriggerTests.Test_E9a_OnceEachTurn_AndAgainNextTurn`, `Test_E9a_OnceEachTurn_WithBifur` (ablations: no limit; limit before the additional triggers).

## INT-57 — "If the result is greater than the damage dealt" with damage dealt to several at once (Sword of Hours)
- **Question.** The equipped creature deals combat damage to several creatures or to creatures and a player at once (trample, several blockers). Is there one roll, and which damage is it compared with?
- **Ruling.** One trigger and one roll, compared with all the combat damage it dealt at that time added up. Double strike deals damage twice, so it triggers twice, each with its own damage (510.4).
- **Sources.** Level 1: CR 603.2, 510.2 (all of it is dealt at the same time). No official ruling on this card settles it. Agreed by the user, 2026-12-23.
- **Date.** Ruling ENGINE-2026-12-23-e10-mana-dice-counts, 2026-12-23; coded in 0.3.59.
- **Level.** 1, agreed reading.
- **Tests.** `ManaDiceCountTests.Test_E10_SwordOfHours_DoubleStrike_Died_Split`.

## INT-58 — "A number of charge counters equal to the result" when several dice are rolled at once (Vexing Puzzlebox)
- **Question.** "Whenever you roll one or more dice": two dice show 4 and 6. How many counters?
- **Ruling.** Ten: the results are added up; one trigger.
- **Sources.** Level 1: CR 706.2 (the result is the number after modifiers), 603.2c (one trigger for "one or more"). No official ruling on this card settles it. Agreed by the user, 2026-12-23.
- **Date.** Ruling ENGINE-2026-12-23-e10-mana-dice-counts, 2026-12-23; coded in 0.3.59.
- **Level.** 1, agreed reading.
- **Tests.** `ManaDiceCountTests.Test_E10_RollTrigger_KnowsTheResult`.

## INT-59 — A copy of a spell makes its targets "become the target"
- **Question.** A spell is copied, with its targets kept or with new ones. Do ward and "whenever this becomes the target of a spell or ability" trigger for the copy?
- **Ruling.** Yes, both ways, for the player who controls the copy: a permanent becomes the target of the copy as the copy is put on the stack (Wizards ruling on
  Dormant Gomazoa, 2010-06-15). The copy isn't cast, so nothing that says "cast" triggers.
- **Sources.** Level 2: the ruling above. Level 1: CR 702.21a, 707.10, 707.10c.
- **Date.** Ruling ENGINE-2026-12-24-ward-trigger, 2026-12-24; coded in 0.3.60. Effects that change a spell's targets aren't in the engine (O-44).
- **Level.** 2.
- **Tests.** `WardTests.Test_Ward_Copy_KeepsItsTargets`, `Test_Ward_Copy_NewTargets`, `Test_Ward_Copy_BecomesTheTarget_ThunderbreakRegent` (ablation `CopyTargetsUnseen`).

## INT-60 — A spell with several modes when every chosen target is gone (Klauth's Will with both modes)
- **Question.** One mode has a target, the other has none. Every target chosen is illegal as the spell resolves. Does the untargeted mode still happen?
- **Ruling.** No: nothing happens, the damage included. If no target was chosen at all, the damage happens. If at least one target of any mode is legal, everything else works.
- **Sources.** Level 1: CR 608.2b (its Sorin's Thirst example), 115.6. Level 2: rulings on Cryptic Command (2017-11-17, "none of its effects will happen") and Brokers Confluence (2022-04-29).
- **Date.** Ruling ENGINE-2026-12-24-modes-cast-choices, 2026-12-24; coded in 0.3.61, with a made-up card. Klauth's Will itself comes with {X}.
- **Level.** 2.
- **Tests.** `ModesTests.Test_Modes_IllegalTargets`, `Test_Modes_BothWithACommander`.

## INT-61 — You Look Upon the Tarrasque: creatures that show up later in the turn
- **Question.** "Prevent all combat damage that would be dealt this turn to you and creatures you control"; "all creatures your opponents control able to block that creature this turn do so". Are
  creatures that arrive after it resolves covered?
- **Ruling.** Yes, both. A creature that comes under your control later is protected, one you no longer control isn't; a creature an opponent gets later must block too.
- **Sources.** Level 1: CR 611.2c (an effect that changes neither characteristics nor control "can affect objects that weren't affected when that continuous effect began", with its
  prevention example), 615.1a, 509.1c. Level 2, first mode: Surge of Salvation (2023-04-14). No Wizards ruling names the second mode's wording; the rule covers it.
- **Date.** Ruling ENGINE-2026-12-24-modes-cast-choices, 2026-12-24; coded in 0.3.61.
- **Level.** 1.
- **Tests.** `ModesTests.Test_Modes_Tarrasque_PreventsCombatDamage` (ablation `LockedShield`), `Test_Modes_Tarrasque_ACreatureYouLostIsNotProtected`, `Test_Modes_Tarrasque_AllMustBlock` (ablation `BlockersLocked`).
- **Also.** "Creatures ... can't block / can't attack / can't be blocked this turn" on a group: the same rule. Level 2: Cosmotronic Wave (2018-10-05), Seismic Stomp (2016-06-08).
  D133, 0.3.97: `DescribedGroupTests.Test_GroupRule_HoldsForCreaturesThatArriveLater` (ablation `GroupRules.TestLocked`).

## INT-62 — Dawn's Truce: the promised opponent leaves the game first
- **Question.** The opponent who was promised the gift is gone as the spell resolves. Who draws, and do your permanents get indestructible?
- **Ruling.** Nobody draws. Your permanents still get indestructible: the gift was promised.
- **Sources.** Level 1: CR 702.174k (the gift "was promised" once the cost was announced), 609.3 for the draw. No Wizards ruling names this case.
- **Date.** Ruling ENGINE-2026-12-24-modes-cast-choices, 2026-12-24; coded in 0.3.61.
- **Level.** 1.
- **Tests.** `ModesTests.Test_Modes_DawnsTruce_CounteredCopiedLeft`.

## INT-63 — Green Sun's Twilight: may you take nothing?
- **Question.** A creature or land card was revealed. May you choose none, and put everything on the bottom?
- **Ruling.** No. At least one must be taken. With neither among the revealed cards, nothing is taken.
- **Sources.** Level 1: CR 608.2c (instructions are followed as written: the card says "choose", not "you may"); 701.23b (finding nothing) is only for searching.
  Level 2, closest official ruling: "you must choose a creature if you control one" (the Ring tempts you, 2023-06-16).
- **Date.** Ruling ENGINE-2026-12-24-x-costs, agreed by the user, 2026-12-24; coded in 0.3.62.
- **Level.** 1, supported by 2.
- **Tests.** `XCostTests.Test_X_GreenSunsTwilight_HandOnly_MustTake_BothTypes`.

## INT-64 — Green Sun's Twilight: a revealed card that is both a land and a creature
- **Question.** Dryad Arbor and a Forest are revealed. Can Dryad Arbor be the creature card, with the Forest taken as the land card?
- **Ruling.** Yes. A card with both types is chosen for one of the two, and another card may be chosen for the other. One card never counts for both.
- **Sources.** Level 2, closest official ruling: Atraxa, Grand Unifier, 2023-02-04 (same set): "If you choose it as the artifact card, you could also put into your hand a creature card".
- **Date.** Ruling ENGINE-2026-12-24-x-costs, agreed by the user, 2026-12-24; coded in 0.3.62.
- **Level.** 2.
- **Tests.** `XCostTests.Test_X_GreenSunsTwilight_HandOnly_MustTake_BothTypes`.

## INT-65 — Dragonhawk, Fate's Tempest: is "2 damage for each of those cards" one hit or several?
- **Question.** Three cards are still exiled and an effect adds 2 damage to each hit of a red source. Is it 6 + 2 or three times 2 + 2?
- **Ruling.** One hit: 6 at once, 8 with the effect. With no card left there is no damage (120.8).
- **Sources.** Level 2, closest official ruling: Demonlord Belzenlok, 2018-04-27, the same "for each" wording: the damage is dealt all at once.
- **Date.** Ruling ENGINE-2026-12-24-play-from-exile, 2026-12-24; coded in 0.3.65.
- **Level.** 2.
- **Tests.** `PlayFromExileTests.Test_Dragonhawk_OneHit_AndOnlyItsOwnCards`.

## INT-66 — "Until your next end step" and "at the beginning of your next end step", made during your end step
- **Question.** Dragonhawk enters during your own end step. Is that step "your next end step"?
- **Ruling.** No. That step has begun already (500.4, 513.2), so the permission lasts through your next turn until its end step begins, and the damage comes then. Made on an opponent's turn, it is your end step, not theirs.
- **Sources.** Level 1: CR 500.4, 513.2, 603.7b. Level 2, closest official ruling: Aethermage's Touch, 2017-03-14.
- **Date.** Ruling ENGINE-2026-12-24-play-from-exile, 2026-12-24; coded in 0.3.65.
- **Level.** 1, supported by 2.
- **Tests.** `PlayFromExileTests.Test_Dragonhawk_WhichEndStep`.

## INT-67 — Ward when new targets are chosen and one of the old ones stays (Wyll's Reversal)
- **Question.** New targets are chosen for a spell or ability. Does a creature that was a target and stays one trigger ward again?
- **Ruling.** No. It doesn't become a target anew; only a newly chosen target does, and its ward triggers.
- **Sources.** Level 1: CR 603.2e, 702.21a, 115.7d. No official ruling on this card settles it. Confirmed by the user, 2026-12-31.
- **Date.** Ruling ENGINE-2026-12-26-stack-copies, 2026-12-26; coded in 0.3.79 (D116 (4)).
- **Level.** 1, agreed reading.
- **Tests.** `StackCopyTests.Test_NewTargets_Ward`.

## INT-68 — An opponent who ties with you for the highest roll (Chaos Dragon)
- **Question.** You and an opponent both roll the highest result. Can the Dragon attack that opponent?
- **Ruling.** No. That opponent had the highest result too, so the Dragon can't attack them or planeswalkers they control this combat.
- **Sources.** Level 1: CR 508.1c and the card's own words. No official ruling on this card settles it. Confirmed by the user, 2026-12-31.
- **Date.** Ruling ENGINE-2026-12-26-chaos-dragon-wording, 2026-12-26; coded in 0.3.80 (D117 (4)).
- **Level.** 1, agreed reading.
- **Tests.** `AttackDutyTests.Test_Roll_EveryTie`.
