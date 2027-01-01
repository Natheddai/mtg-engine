# Architecture (engine 0.3.3, DSL 0.8)

## Projects and modules

- `src/MtgEngine/` — the library. `Mana` (costs/pools), `Rng` (seeded
  SplitMix64), `Cards` (card DB types), `Dsl` (DSL versions, `DslVocabulary`
  dispatch tables, capabilities manifest, DSL-driven loader), `Describe`
  (deterministic card renderer), `Objects` (`GameObject`/stack items/zones/
  combat/trigger/copy/replacement records + last-known info), `State`
  (immutable records), `Events` (`GameEvent` + dumb `EventApplier` fold),
  `Decisions` (request/response records + `Rejection`), `Effects`
  (`EffectHooks.Propose` pre-event hook, layer engine, `ReplacementEngine`),
  `Engine` (`GameEngine`: construction, commit paths, decision handling, combat,
  SBA), `EngineActivated` (0.3.1, slice B1: the activation path of CR 602 as a
  `partial` of `GameEngine`: choices first, then one commit — `AbilityActivatedEvent`,
  costs, priority; routed costs pause as an `ActivationRemainder`; resolution of
  activated stack items; 302.6 summoning sickness from `TurnMarks`; 0.3.2: the effect list
  runs as a chain of `AbilityEffectsTail`s, mana abilities (605.1a, derived) run without a
  stack item, `ManaChoiceRequest`, resolution-created continuous effects), `ReplacementOrder` (616.1 propose/commit staging + resumes/tails),
  `Serialization` (snapshot/log JSON, equality, hashing), `PlayerApi` and `EngineAffordable` (0.3.32: the player
  surface, below), `Formats` (external
  format/legality data loader), `RulesVersion` (Comprehensive Rules pin).
  v0.6 loading (0.3.0): `DslV06Tables` (the `v06` manifest tables: selector
  fields per position, shorthands, amount/cost/condition/ability kinds, effect
  slot signatures, constraints as data), `SubtypeTable`, `DslV06` (`V06Checker`:
  table-driven verdict + `RejectionCauses`; `Reduce` to the pre-0.6 shape;
  `AmountEvaluator`), `DslLowering` (v0.1-v0.5 card -> v0.6), `Selectors` (pure
  selector evaluation over a caller-computed characteristics view, I21).
- `src/MtgEngine.Tests/` — self-contained console runner (no xUnit):
  `TestRunner` reflection runner, `TestFramework` asserts, `TestHelpers`
  (deterministic drivers), rule/behavior suites, `CheckCard` smoke harness,
  `SchemaDiff` machine version gate, `InvariantTests` (one test per
  `docs/INVARIANTS.md` item), `FuzzTests` (seeded random games + `ValidateState`).
- `.github/workflows/ci.yml` — CI on every push/PR: gate 1 (suite +
  fuzz, result line must be exactly `RESULT: ALL PASS`), the gate-2 build, and contract
  freshness (live `capabilities` == `contract/capabilities.json`).
- `tools/single-assembly/` — a second build shape for the same suite: engine +
  tests compiled into one assembly (`MtgTests`), the shape the retired zip-era
  browser harness used. No sources of its own; it globs `**/*.cs` of the two `src/` folders. Gate 2 is
  build-only (CONTRIBUTING step 2): the two-project shape is the real gate and
  proves the engine's public/`InternalsVisibleTo` surface; this shape is the
  permissive one (`internal` visible everywhere) and is never run.
- `src/cards.json` + `src/schema/` — the 40-card test set (DSL 0.1) and the
  versioned card-DSL schemas (0.1-0.6) with spec/diff docs.
- `src/data/formats.json` — canonical format/legality data (empty ban lists at
  adoption; the engine assumes nothing about formats).

## The event pipeline

`action → proposed event → hook → log → state → SBA/triggers`. A call site
builds a proposed event (IDs/snapshots stated up front by the engine), then
commits through one of two paths: `Append` (plain: `EffectHooks.Propose`,
today identity) or `AppendReplaced` (the routed kinds — draw, damage, life,
zone moves: `ReplacementEngine.CandidatesFor`/`Apply`; 0/1 candidates commit
inline, ≥2 stage a `ReplacementOrderRequest` and pause; a commander's 903.9b
answer pauses the same way, D56). Commit assigns the
next `Seq`, appends to the log, and folds `EventApplier.Apply` (pure mechanical
update, watermark-validated). `ValidateState` pins log/`Seq` lockstep (I16).
Replay (`RebuildFromLog`) refolds the bare log with no card database (I4).

State-based actions (704.3, D1 Part C): one check gathers every applicable action from the state it began from (S0) and is
one event: a `StateBasedActionsEvent` marker (no-op applier), the member moves in S0 battlefield order (each through
`AppendReplaced`; a pause stages an `SbaBatchRemainder`), then the losses. While the batch runs, replacement candidacy (INT-3),
the members' LKI and their leaves/dies ability view read S0, and the members' source retirements wait for the batch end. The
batch context (`_sbaBatch`) is engine memory that lives only across the batch's own 616.1 pauses, like the INT-1 mark.

Simultaneous entry (D51, 0.3.18): a move list that is one event (today a search's found cards) threads its **batch** (the new
ids of the earlier moves that entered the battlefield, read from their committed events) through `ContinueMoves`,
`MoveListRemainder` and `MoveResume`. Each later move's replacements are evaluated on `BeforeBatch` (live state without the
batch as objects or as effect sources), and the entrants' own enters triggers are queued after the last move (603.6a).
Unlike `_sbaBatch`, the batch is data in the staged remainder, so nothing about it is engine memory.

A player leaving (D52, 0.3.19) may happen at any waiting point. `LeavePlayer` keeps staged work that doesn't belong to the
leaver and re-raises its request; a 616.1 resume is rebuilt from live state (I18), so a subject that left rebuilds as
nothing and is skipped. Tails tolerate a stack item that left with its controller. The turn is never ended early.

## The player surface (0.3.32, `docs/PLAYER_API.md`, D64)

`PlayerApi.cs`: `PlayerApi.Version` (1.0.0), the read-only views (`PlayerView` and its records, `GameStatusView`,
`ReplayResult`, `CardFactsView`), the seat handle `PlayerSeat` (the only object a player program holds: its seat's view,
its seat's pending request, a submit that answers only for that seat, card facts it may know), and the runner's members
on `GameEngine` (`Seat`, `ViewFor`, `PendingFor`, `Status`, `VerifyReplay`). `EngineAffordable.cs`: `Payable`,
`Affordable` and `ManaPlan` on each priority action (the plan uses only offered {T}-only mana abilities), and the
activations offered only with a plan. Both read state and return new records; nothing is stored in state or logged
(the new `AvailableAction` fields are `[JsonIgnore]`). `GameEngine.State`, the `Test*` hooks and the staged-state
accessors are `internal`. A rejection for an action not on offer that names an id the seat may not see is one generic
message (`VisibleTo`, `HiddenRejection`). `GameSerialization.LogToJson` writes `\n` line endings on every platform.

**Face-down obligation (ruling f6653ff item 6).** Met for exile since 0.3.76 (D110: `HiddenLink`, `MayLook`; the non-interference test has the case). The engine has no face-down spells or permanents yet. The slice that adds one
(a face-down exiled card, a face-down spell or permanent, or a card revealed to only some players) must filter it in
`ViewFor`, the requests and the rejection paths: the identity is shown only to the controller and to any player an
effect allows; every other seat sees only the face-down characteristics; and the non-interference test gets a face-down
case. The rules, quoted from the CR the engine pins (`docs/cr/MagicCompRules_20261106.txt`): 708.2 "Face-down spells and
face-down permanents have no characteristics other than those listed by the ability or rules that allowed the spell or
permanent to be face down." 708.5 "At any time, you may look at a face-down spell you control on the stack or a
face-down permanent you control (even if it’s phased out). You can’t look at face-down cards in any other zone or
face-down spells or permanents controlled by another player." So a face-down card in exile is shown to its controller
only when the effect that exiled it says so (708.5's second sentence); on the stack and the battlefield, always.

## The decision-request protocol

The engine never blocks: `AutoAdvance` runs until `PendingRequest` (mulligan,
bottom, priority, targets, mana, trigger order, replacement order, copy-target
choice, discard, attackers/blockers/order; 0.3.1: ability targets, ability cost
choice, ability mana allocation; 0.3.23: the commander-zone choice, 704.6d, asked by
the SBA check before it acts, D55) or game over. Answers go through
`SubmitDecision`, which validates (wrong player/stale/duplicates/illegals →
`Rejection`, nothing logged) or commits and audit-logs (`DecisionLoggedEvent`
after the applied facts, I18). Pauses stage inputs only (never outcomes);
resumes rebuild the base event fresh from live state + the actual answer (I18).

## Where each rule area lives

- Turn structure/priority/stack/casting/SBA: `Engine.cs` (500/116/405/601/704).
- Combat (508/509/510, 702-part) incl. simultaneous damage: `Engine.cs`.
- Triggers (603): queue/place/drop/resolve in `Engine.cs`; records in
  `Objects.cs`; APNAP/trigger-order decisions in `Decisions.cs`.
- Layers (613): `Effects.cs` (`LayerOf`, `LayerPass`, `LayeredPT`). Layers 2 and 4 (since 0.3.4, D1 Part B) are one
  battlefield-wide 613.8a-c pass per state (`LayerPass`, memoised per `GameState`): dependency is judged on the running
  controllers/types of every battlefield object, loops in timestamp order among their members (613.8b), re-evaluated
  after each application (613.8c); `DerivedController`/`DerivedTypes`/`AppliedLayerEntries` read it. Layers 5-7 use
  `LayerEntriesFor` in timestamp order. Which objects a static entry affects comes from `Selectors`.
- Costs (601.2f, 602.2b, 118.7; 0.3.21, D53): `Costs.cs` is the one module that works out a total cost (`SpellTotal` for a
  cast, `AbilityTotal` for an activation): base cost + increases − reductions (INT-14), floored per component.
  Static modifiers come from `EffectHooks.EffectiveCostModifiers` (613.1f), the self one from the definition being cast;
  `affected` is matched by `Selectors` against a view `Costs.SpellView` builds (I21). The total is locked into the cast or
  activation staging when the payment request is raised (`LockedCost`). 0.3.22 (D54): counted amounts (`per`,
  `totalManaValue`) count battlefield permanents through `Amounts` (0.3.25, D57: derived controller/types, colours, attacking);
  activated-ability modifiers read the ability's source, `keywordAbility` and `targeting`; a targeted ability is priced per
  target (`AbilityTargetOptions`), so its target comes before its price. Printed colours: `PrintedColors.Of` (`Cards.cs`),
  stored in `CardDefinition.Colors`, read by layer 5 and `SpellView` alike; `ColorIdentity` is identity only.
- Amounts (0.3.25, D57; 608.2h, 107.1b): `Amounts.cs` is the one reader of a computed amount (`count` with `times`,
  `greatest`, `total`, `statOf` source/target), and of a counted cost amount (`Costs.AmountOf` calls `Amounts.Count` /
  `Amounts.TotalManaValue`). The loader keeps a computed amount whole (`CardDefinition.EffectAmount`, `TriggerDef.Amount`,
  `AbilityEffect.Amount`/`PowerAmount`/`ToughnessAmount`; carried on the queued trigger and the stack item); the engine reads it
  when the effect is applied (`AmountNow`: the spell's switch, the trigger's branch, `RunAbilityEffect` per effect), once, and
  every remainder carries the number. A referenced object that left reads the LastKnown of its logged move (`LastKnownFromLog`).
- Replacement (614-616): `Effects.cs` (`ReplacementEngine`) + 616.1 staging in
  `ReplacementOrder.cs` + `Engine.cs` commit/resume paths. Entry replacements (0.3.10, C1): the hook synthesises the entering
  object's own `entersBattlefield` self entries (and the lowered card-level `entersTapped`) from an `EntryContext` (definition
  as it would enter, the player it enters under) that `AppendReplaced` and `RebuildProposed` build; they are candidates beside
  the stored entries and are never stored (DECISIONS D41). 903.9b (0.3.24, command zone part B, D56): for a commander card
  that would go to its owner's hand or library (a draw included) the hook also synthesises a `commanderReturn` candidate (id
  index 62, reserved) from a `CommanderContext`; the pass can then stop with `ReplacementOutcome.Ask` and commit nothing: the
  engine stages the inputs (the order, `ReplacementResume.CommanderAnswers`) and asks the owner with a
  `CommanderZoneChoiceRequest` (rule `903.9b`); each answer re-runs the pass from the rebuilt base event (I18).
- Copies (707): snapshot/overlay in `Effects.cs`, stack arms + cease in
  `Engine.cs`, records in `Events.cs`/`Objects.cs`.
- Activated abilities (602), mana abilities (605), costs (118), summoning sickness (302.6):
  `EngineActivated.cs`; `ActivatedDef`/`AbilityEffect`/`AbilityCosts` in `Cards.cs`; the loader
  arm `TryActivated`/`TryAbilityEffect` in `Dsl.cs` (one-shot effects via the spell triple table).
- Attachment (0.3.5, slice AE: 301.5, 701.3, 702.6, 704.5n, 613.7e): `EngineAttach.cs` (`LegalEquipHost`,
  `AttachObject`/`UnattachObject`, `ResolveAttach`, the 704.5n gather); state `GameObject.AttachedTo`/`AttachTimestamp`
  and `AttachedEvent` (`Objects.cs`/`Events.cs`); `EffectHooks.HostOf` (the only reader, I20) and `EffectiveTimestamp`
  (613.7e) in `Effects.cs`; selector `relation:"host"` in `Selectors` via `SelectorContext.HostId`. Equip is the v0.6 keyword
  expansion, reduced by `V06Checker.Reduce` to an activated `attach` (`CardEffect.Attach`, resolved in `EngineActivated.cs`).
- Watcher triggers (0.3.7, slice E1: 603.2c, 603.6a, 603.10a, INT-4, I22): `EngineWatchers.cs` (`TriggerGroup`,
  `OpenGroup`/`CloseGroup`, `WatchMove`/`WatchCreated`, `DetectLeaveWatchers`/`DetectEnterWatchers`, `QueueWatcher`). Groups
  open in the destroyAll arm, around `CreateTokens` and with the SBA batch; `FinishMoveZone` and token creation report members;
  `CommitLogged` (the one log-append path) keeps the pre-move state for single moves. Loader: `TriggerDef.Source`/`OneOrMore`
  from a reduced card's `scope: "watcher"` (`V06Checker.Reduce`); tables `V06Tables.WatcherEvents`/`WatcherSourceFields`
  (manifest `v06.watcherSource`). State: `GameObject.IsToken`; `LastKnownInfo.Types`/`Subtypes`/`IsToken`/`Attachments`.
  E2 (0.3.8, INT-4/INT-5): `DetectAttackWatchers` (after `SubmitDeclareAttackers`), groups `combat` (`OpenCombatGroup` in
  `DealCombatDamage`, closed there or in `ContinueCombat`) and `damage` (`OpenDamageGroup` around the damage-set loops, closed
  there or in `ContinueDamageSet`); `QueueDealsDamageTriggers` now hands every damage event to `WatchDamage`, and `DetectDamage`
  runs the self and watcher damage triggers per event. `TriggerDef.Combat`/`Recipient`.
  0.3.26 (D58, INT-20): `DetectBlockTriggers` (after `SubmitDeclareBlockers` commits the `BlockersDeclaredEvent`) and
  `DetectDealtDamage` (called from `DetectDamage`, same groups) for `blocks`/`becomesBlocked`/`isDealtDamage`, self and watchers.
  A trigger's events are `Event` plus `TriggerDef.OrOn`; detection sites ask `TriggerDef.On(e)`. A triggered `pump`
  (`TriggerDef.Pump`, an `AbilityEffect` on the queued trigger and stack item) resolves through `RunAbilityEffects`.
- Triggered targets (0.3.28, D60: 603.3d, 608.2b): `TriggerDef.TargetSpec` (the target selector's JSON) rides `QueuedTrigger`,
  `TriggerPlacedEvent` and `StackItem`. `Engine.cs`: `PlaceInOrder` places an ordered list and stops at a paused placement;
  `PlaceOneTrigger` computes options (`TriggerTargetOptions`/`TriggerTargetMatches`, a `CharView` with mana value, power and
  toughness) and may pause on an `AbilityTargetsRequest` with `TriggerId` (staging `_triggerTargets`: the remainder of the order;
  answered by `SubmitTriggerTargets`, routed from `SubmitAbilityTargets`). Resolution rechecks against the same matcher, then a
  triggered `attach` calls `ResolveAttach`. Selector `stats` is evaluated in `Selectors.Matches`.
- Optional effects (0.3.29, D61: 603.5, 608.2c-d): `EngineOptional.cs` (`PendingOptional`, `_optional`, `AskOptional`,
  `SubmitOptionalEffect`, `AskTriggerOptional`). A trigger asks in `ResolveTop` after its 608.2b recheck (flag `StackItem.Optional`,
  carried from `TriggerDef.Optional` through `QueuedTrigger`/`TriggerPlacedEvent`); an activated list asks in `RunAbilityEffects`
  (`AbilityEffect.Optional`/`IfYouDid`, `AbilityRun.LastOptionalDeclined`). Manifest `v06.optionalEffects` (`V06Tables.OptionalKinds`).
- Mana while paying (0.3.34, D68: 601.2g, 605.3a): `EngineManaPayment.cs` (`ManaSourceOffers`, `PaymentSources`, `SourcesRequest`,
  `AppendManaSources`, `SubmitManaSources`, `RecheckPaymentAfterLeave`); the request in `Decisions.cs`; asked from `ContinueActivationChoices`
  (`EngineActivated.cs`) and `RequestManaPayment` (`Engine.cs`); the staged choice rides `PendingActivation`/`PendingCast.ManaSources`.
- Card batch 1 (0.3.36, D69): **legality in one place each**: `Engine.cs` `WhyUntargetable` (shroud, hexproof on the derived
  controller, protection; every target path: spells, activated and triggered abilities, equip) and `WhyCantBlock` (protection,
  landwalk, `cant_be_blocked`); `EngineAttach.cs` `LegalEquipHost` (protection, 704.5n); the equip quality `QualityMatches` (`Engine.cs`);
  damage prevention by protection is a rules-made entry in `ReplacementEngine` (`ProtectionEntries`, `Effects.cs`).
  `EffectHooks.EffectiveKeywords` expands the canonical keyword strings (`ProtectionsOf`, `LandwalksOf`, `WardCosts`: one entry per instance).
  Static conditions: `EffectHooks.StaticConditionHolds` (host, turn, controls a selector; "you" = `SourceYou`, owner in the
  graveyard) and `InFunctioningZone` (`StaticDef.Zone`, entries created on entering that zone by `DetectStaticEntry`). Granted
  abilities: `CardDefinition.GrantedAbilities`, reached through layer-6 `grantAbility` entries (`GrantIndex`) by
  `EffectHooks.GrantedAbilitiesOf`/`EffectiveActivated`/`EffectiveTriggers`; the stack item records `GrantedFrom`/`GrantedIndex`
  (`AbilityOfItem`). Trigger subjects: `TriggerDef.Partner` (`DetectBlockTriggers`), `AbilityEffect.TriggerObject` on the trigger's `Pump` slot,
  stamped when it is queued (`EngineWatchers.cs`), resolved with `GrantToObject` in `Engine.cs`.
- Dice (0.3.30, D62: 706): `EngineDice.cs` (`RollDiceNow`, `DetectRollTriggers`, `TestRollDice`); `DiceRolledEvent` in `Events.cs`; `CardEffect.RollDice` runs in `EngineActivated.cs` (`RunAbilityEffect`) and, for a trigger, from `Engine.cs` via the stack item's `Pump` slot.
- Results tables, effect conditions, spell groups (0.3.51, D86: 706.2-706.3, 608.2c, 611.2c): `EngineBatch6b.cs` (`AfterRoll` splices the chosen row into the run's `AbilityEffectsTail`; `DiceResultOf` reads the logged roll; `EffectIfHolds`; `UntapGroupNow`); `AbilityRun.RollSeq`/`TriggerObject`; `CreateResolutionEffect` (`EngineActivated.cs`) writes every list effect's until-end-of-turn entry (target words, trigger object, locked group).
- Trigger-object attach, activated groups (0.3.53, D87: 701.3, 608.2f): `EngineE7a.cs`; a triggered list's chosen target is word `target` in `CreateResolutionEffect` (`EngineActivated.cs`); the shapes and their manifest keys (`triggerListTarget`, `attachTriggerObject`, `qualifiedTarget`, `activatedGroups`) are in `DslV06Tables.cs`.
- Named counters, counted static bonuses (0.3.54, D88: 122.1, 607.2d, 613.4c): `EngineBatch7b.cs` (`NamedCounters`: the one store, `GameObject.Counters`, its names and the `CounterChangedEvent` it writes; `Batch7bAmounts`: binds the chosen type and reads `countersOn`/`attachedTo`/`sharesType`, called from `EffectHooks`). Keyword removal runs through `CreateResolutionEffect`; "cast or copy" in `DetectCastTriggers` (`EngineWatchers.cs`).
- Storied, extra lands, extra triggers (0.3.55, D89: 702.195, 305.2, 603.2d): `EngineE8a.cs` (`CheckStory`: the one place the enduring story is given, called before an event's triggers are looked for; `HasLandPlayLeft`: the one land-limit reader; `DiedCardInGraveyard`; `QueueExtra`). `EffectHooks.ExtraTriggers` is the one reader of `extraTrigger`; `castAsThoughFlash` is read in `EngineCastLimits.cs`.
- Look at the top, pay and choose on resolution (0.3.56, D90: 701.20e, 118.12, 608.2d, 603.12): `EngineE8b.cs` (the shapes' checks shared by loader and checker; `LookRestTail`, `ResolutionPayTail`; `QueueReflexive`, the one way a reflexive trigger is queued; the life-gain triggers), staged in `_effectChoice` like the discard below. The library filter reader `LibraryMatches` is shared with `EngineSearch.cs`; a word chosen in a list is bound per run.
- Equip and casting costs (0.3.57, D91: 118.9, 601.2b, 702.6, 603.10a): `EngineE9a.cs` (the shapes' checks shared by loader and checker; `FreeEquipSource`, `EquipChoice` and `SpellChoice`, the one alternative-cost question; `DetectGraveyardLeaves`). The answer sits in `PendingActivation`/`PendingCast` `.Alternative`; prices are still read through `Costs`.
- Triggers, targets and mass effects (0.3.58, D92: 701.8, 701.21a, 701.34a, 603.3d, 603.12, 610.3b): `EngineE9b.cs` (`RunDestroyGroup` and `DestroyedThisWay`; `PerPlayerGroups` and `LegalPerPlayerTargets`, a target chosen for one player; `BoundSpec`, power less than the source's; `RunCounterOnSource`; `RunProliferate`, staged in `_effectChoice`; `StampLeftHost`).
- Ward and "unless that player pays" (0.3.60, D94: 702.21a, 118.12a, 701.6a): `EngineWard.cs` (`QueueWards`, called where a target is known: `DetectTargetTriggers`; `RunUnless`, the one runner of `AbilityEffect.Unless`, over D90's payment on resolution; `RunCounterStackItem`; `RecheckUnlessAfterLeave`; `IsNthThisTurn`). `EffectHooks.WardPayment` is information for the views, never a price.
- Modes and gift (0.3.61, D95: 601.2b, 700.2, 702.174): `CastChoices.cs` (`ModesShape`: splits a card into one ordinary card per mode for the checker and the loader; `CastChoices`: what was chosen, carried by the staged cast, the stack item and its copies) and `EngineCastChoices.cs` (the questions, `ResolveSpellParts` and its pause tail, the per-mode targets of a copy, `EquippedCreatureNow`, the "you and creatures you control" shield). `AllBlockRequirements` in `EngineBlockRequirements.cs` expands "all creatures able to block it".
- {X} costs (0.3.62, D96: 107.3, 601.2b, 202.3e, 701.20a): `EngineXCosts.cs` (`XAmounts`: where the amount X may stand, shared by loader and checker; `CastXRequest`, `AbilityXRequest`, `GreatestX`; `RunRevealAndChoose`, staged in `_effectChoice`). The number sits in `CastChoices.X`; `Costs.AtX` is the one place it becomes mana, `Amounts.OfX` the one place an amount reads it.
- Convoke (0.3.63, D97: 702.51, 702.126, 106.6a, 734.1): `EngineConvoke.cs` (`TapRuleOf`, `ConvokeOptions`, `Without`/`LeftAfter`: what a tapped permanent pays; `WithConvoke`: the planner's units; `CastStillPayable`/`ReverseCast`; `SharesTypeWithCommander`; `RiderEffects`: the shape shared by loader and checker). Riders that trigger: `SpentRidersOf`, `QueueSpentRiders` (`EngineManaTags.cs`).
- Auras (0.3.64, D98: 303.4, 702.5, 704.5m): `AuraRules.cs` (the shape, shared by loader and checker) and `EngineAura.cs` (`Auras.LegalHost`; `Auras.WithHost`, the one writer of an entering Aura's host; `Auras.Entry`, the last step of `ReplacementEngine.Apply`/`ApplyOrdered`; `AuraTargetOptions`, `HostOfResolvingAura`, `StrandedAuras`, `InTurnOrder`).
- Play from exile (0.3.65, D99: 701.18b, 116.2a, 514.2, 500.4, 603.7): `EnginePlayFromExile.cs` (`PlayFromExile`: the shapes, shared by loader and checker; `PlayableOutsideHand`, `AddExilePlayOffers`; `RunExileTop`; `EndPermissionsAtCleanup`, `EndPermissionsAtEndStep`; `RunDelayedDamage`, `ResolveDelayedDamage`) and `ChosenWords.cs` ("choose Khans or Dragons", `ifChosen`).
- Casting while resolving (0.3.66, D100: 608.2g, 118.9, 601.2, 734.1): `EngineCastWhileResolving.cs` (`CastFree`: the shape, shared by loader and checker; `FreeCastOptions`: what can be cast, asked by the offer and the acceptance; `AskFreeCast`, `EndFreeCast`, `CancelFreeCast`, `FreeCastAfterLeave`). The staged run rides on `PendingCast.For` and `CastPayTail.For`, and as `CastTail.Then` once the cost is being paid.
- Ways to pay for a spell (0.3.67, D101: 118.9, 702.34, 702.96): `CastWays.cs` (`CastWaysShape`: the shape and the second reading with "each", shared by loader and checker) and `EngineCastWays.cs` (`WaysToCast`, the one list; `AsCast`, the definition a cast uses; `PricedByWay`, `SpellChoice`, `AskTapCost`; `RunLandsForExiled`; `CreateColorShield`). The way travels in `PendingCast.Alternative` and, for overload and flashback, `CastChoices.Way`.
- What an ordering question says (0.3.68, D102: 603.3b, 616.1): `EngineOrderItems.cs` (`TriggerItems`, `ReplacementItems`; `MayName`, the one check for a hidden card; `TriggerRef` and `QueuedTrigger.Cause` carry the ability and what set it off).
- What a player reads (0.3.87, D121): `EngineTriggerLines.cs` (`TriggerLine`: a trigger's cause and sentence, found through the log), `EngineNoTarget.cs` (`NoTargetsFor`, `WhyNoTarget`), `EnginePublicChoices.cs` (`PublicChoicesAfter`, the kinds that are told; `ChosenEffects`).
- Facts for the screen (0.3.89, D124): `EngineManaView.cs` (`ManaFacts`: what each permanent makes and what more each seat could make, one answer per state; `MoreMana`) and `EngineStackReach.cs` (`HitsAllOf`: whose creatures or permanents an item on the stack hits all of). A new cost or shape of a mana ability must be read in `WayOf`.
- One effect on a described permanent (0.3.91, D127: 115.1, 608.2b): `DescribedTargets.cs` (`Table`: which effect, in which kind of ability, with which slots; `Of`: is this effect the table's; `Lower`: to the one effect runner; `Manifest`). `DslV06.IsDescribed` asks it only for what the older shapes refuse. A new effect on a target is a row there. `DescribedBoard.cs` (tests) builds a board from a description.
- Two or three effects in one ability (0.3.96, D132: 608.2b-c): `ComposedEffects.cs` (`Table`: which effect may stand in a list and on what; `Takes`: the table and the one target; `Alone`; `Lower`; `Manifest`). `DslV06.IsComposed` asks it only for lists the older shapes refuse, and judges each effect alone. `CheckComposed.cs` (tests) looks at every effect of a list.
- What a mode may do (0.3.98, D134: 700.2): `V06Checker.IsDescribed` and `IsComposed` with `_asMode` (`Older`: what a mode took before v0.53; `ModesShape.EffectsSince`). Play is D95's, unchanged: `EngineCastChoices.cs` (`PartsOf`, `ResolveSpellParts`).
- Effects on a described group (0.3.97, D133: 611.2c, 608.2c): `DescribedGroups.cs` (`Table`, `Places`, `Of`, `Lower`, `OneSet`; and `GroupRules`, the rules on a group that no layer reads). Asked by the same readers as `DescribedTargets`. `GroupOf` (EngineActivated) is who a group effect is about, `Barred` (Engine) who can't attack, block or be blocked.
- Stack preview (0.3.95, D131, I24): `EngineStackPreview.cs` (`PreviewStackFor`, `SameOnTop`: which items are the same; `RunStack`: resolves them on the combat preview's sandbox, where `SandboxHoldsTrigger` lets new triggers wait).
- Playing ahead on guessed cards (0.3.92, D128, I26): `EngineImagine.cs` (`ImagineFor`; `ImaginedBuild`: the state with hidden cards made anew; `KnownToSeat`, `DefinitionsFor`: the database; `PublicLog`: the log's public extract). Not a sandbox: `_preview` stays null and `_imagined` is set, so every rule runs. `CopyImagined` (0.3.93, D129) makes its twin by `CopiedFieldTable`. Copies are played on several threads (0.3.94, D130): what they both reach and changes is listed in `ImagineThreadTests`; `play-ahead-cost` (tests) measures a try.
- Repeating something (0.3.90, D126: 733.2): `EngineLoops.cs` (`RoundSince`: a round from the log; `PreviewLoopFor`/`TryRound`: three rounds on a sandbox; `SubmitProposeLoop`, `SubmitLoopAnswer`; `LoopPasses` and `DriveLoop`: the run; `MustActNow`) and `EngineLoopAnswers.cs` (`LoopAnswers`: every kind of request, a new one must be added; `AnswerAgain`, `LoopNames`, `Compact`).
- Mana in any combination of colours (0.3.68, D102: 106.1, 106.6, 107.3a): `EngineManaMix.cs` (the question), `AbilityShapes` `manaMix…` (the shapes), `EngineManaTags.cs` (`PoolForAbility`, `SourceMatches`: mana for abilities of some permanents), `EngineXCosts.cs` (`WithXCounters`: "remove X counters").
- Paying {X} as an ability resolves (0.3.69, D103: 107.3f): `EngineXCosts.cs` (`AskPayX`, `PayingX`; `XAmounts.PaysX` the shape's gate; `TakeRevealed` moves the taken cards, chosen or all of them), from `AskResolutionPay` (`EngineE8b.cs`).
- Equipment for some creatures, and "shares with equipped creature" (0.3.69, D103: 301.5b, 704.5n, 613.4c): `EquipmentRules.cs` (`Refusal`, `AllowsHost` asked by `LegalEquipHost`; `BindHost` asked by `EffectHooks.TeamMatches`).
- Counters counted on entry (0.3.69, D103: 614.1c, 607.2d): `ReplacementEngine` (`EntryCounters`; `CountsChosen` puts such an entry after the choice).
- Token copies (0.3.70, D104: 707.2, 707.9b, 603.7, 507.1): `EngineCopyToken.cs` (`MakeTokenCopy`, the one way to make a token copy, also for the copy spell and myriad; `CopyTokens`: the shapes, shared by loader and checker; `CopiedNow`, `EquippedNowOrLast`; `TurnOfNext`; `ResolveMadeLeaves`). What is copied: `EffectHooks.CopySnapshot`/`CopyValues` (`CopyIntent`), and `LastKnownInfo.Copy` for a copy that has left.
- "The legend rule doesn't apply to …" (0.3.70, D104: 704.5j): `LegendRule` (`EngineCopyToken.cs`; `Exempts`, asked by the state-based actions in `Engine.cs`).
- Requirements on attacks (0.3.71, D105: 508.1d, 701.15): `EngineGoad.cs` (`MustAttack`, read by the request and by `CheckAttackRequirements`; `RequirementsObeyed`, where a later "attacks if able" joins; `Goad.EndingMarks`, asked as a turn begins). `CanAttackAtAll` is the one test of who may be declared.
- "Attacks and isn't blocked", "assigns no combat damage this turn" (0.3.71, D105: 509.3g, 510.1a): `EngineUnblocked.cs` (`UnblockedBy`, asked by `DetectBlockTriggers`; `AssignsNoCombatDamage`, asked by `DealsThisStep`).
- "When you do" after a token was made (0.3.71, D105: 603.12): `EngineAttachCreated.cs` (`RunWhenCreated`; `AttachCreated`: the shape, shared by loader and checker).
- Changeling (0.3.72, D106: 702.73a): `Changeling.cs` (the loader's `Mark`, and `Has`, `Of`, `Shares`, `Remove`, the only readers of creature types). A new place that compares creature types must ask it.
- Riot (0.3.72, D106: 702.136, 614.12): `EngineRiot.cs` (`Riot.Lower`: the keyword becomes entry replacements; `CommitRiotHaste`, right after the entry commits).
- "Can't be countered" (0.3.72, D106: 101.2): `EngineCantBeCountered.cs` (`SpellCantBeCountered`, asked by both ways to counter a spell).
- An ability or a creature type gained for good (0.3.72, D106: 611.2a, 611.2c): `EngineLastingGrants.cs` (`LastingGrants`: the shape, shared by loader and checker); `RetireSourceEffects` drops such an effect once its creature has left.
- Planeswalkers (0.3.73, D107: 306, 606, 508.1b, 506.4): `EnginePlaneswalkers.cs` (`Planeswalkers`: what the loader, the checker and the rules share, and `Results`, the one place that says what damage does to a permanent, called at the end of the damage steps; `WhyNotLoyalty`, `PayLoyalty`; `AttackablePlaneswalkers`, `WhyNotAttackable`; `AttackedNow`, the one answer to "what is it attacking"; `RemoveChangedFromCombat`, right before the state-based actions). Read `Planeswalkers.Is`, never the printed type.
- The first planeswalker cards (0.3.74, D108): `EngineUpToOne.cs` (`UpToOne`: the shapes with one optional or tapped target, and `WithoutTarget`), `EngineEachPlayerChoice.cs` (`EachPlayerChoice`, `RunEachPlayerChoice`: the next open question, or the one event), `EngineAttackLimit.cs` (`WholeStatics`: rule statics with one accepted form; `WhyTooMany`, 508.1c; `SharedPlaces`, read by `EngineGoad.cs`). `DelayedTrigger.StepOf`: the player whose step a delayed trigger waits for.
- Classes, ignored dice and the library depth (0.3.75, D109: 717, 706.6): `EngineClassLevels.cs` (`ClassLevels`: judges and lowers the level bars, and says from which level an ability is there; `ClassLevelChangedEvent`; `RunGainLevel`), `EngineDice.cs` (`ExtraDiceOf`; `RollDiceNow`, the one roll), `EngineLibraryDepth.cs` (`LibraryDepth`: the shape, the `exile` cost, and what clears the depth when a move is sent elsewhere).
- The top card of the library and hideaway (0.3.76, D110: 401.5, 406.3, 702.75): `EngineLibraryTop.cs` (`TopSeenBy`, the one answer to who sees a library's top card; `CastableFromTop`, for the offer and the check; `_paying`, set while a cost is being paid; `CardNeeds`: statics and shapes that need a partner on the card), `EngineHideaway.cs` (`Hideaway`: the two shapes; `HiddenLink` and `MayLook`, the one answer to who sees a face-down exiled card; `AddHiddenCardLookers`, at the main loop's pass; `RunPlayExiled`, the land or the free cast). Never read `ExileLink.Lookers` elsewhere.
- Identical tokens as one group (0.3.88, D122, I25): `TokenGroups.cs` (`TokenGroups`: which tokens are the same, `Carry`, `Each` for a loop that asks one member for all, and the lists of rare things, `MayBeOn`, `MayWatch`, `MayChangeCosts`; `EffectFacts`: what the list of continuous effects says). Tests ask `EngineTokenGroupChecks.cs`; times: `token-bench`.
- What the layers say, kept per state (0.3.78, D115): `LayerReadMemo.cs` (`ReadMemoFor`, the one way in; `AnewAfter`, for test switches); used by `StaticConditionHolds`, `LayerEntriesFor`, `EffectiveKeywords`, `LayeredPT` (`Effects.cs`). A seat's known definitions: `KnownDefinitions` (`PlayerApi.cs`).
- Copies on the stack and new targets (0.3.79, D116: 707.10, 115.7d to 115.7f, 706.2, 608.3f): `EngineStackCopies.cs` (`StackCopies`: the shapes; `PartsOnStack`, the one answer to what the targets of a spell or ability on the stack are and what else they may be; `AskNewTargets`, `CommitNewTargets`; `AppendSpellCopy`, for every copy of a spell; `AddedToRoll`). `ChooseCopyTargetsRequest` asks for both a copy and an original.
- Attack duties (0.3.80, D117: 508.1c, 508.1d): `EngineAttackDuties.cs` (`AttackDuties`: the static and the shape; `RunRollToBarAttacks`; `BarredFrom` and `WhyBarred`, the one answer to whom a creature can't attack; `OwnAttackRequirements`; `DividePlaces`, who gets the shared places at a planeswalker). `EngineGoad.cs` counts all requirements.
- Prepared (0.3.82, D119: 723): `EnginePrepared.cs` (`Prepared`: the vocabulary, the folds and the questions; `RunBecomePrepared`, `MayCastPrepared`, `UnprepareCast`). `GameObject.Prepared` is the id of the copy that waits in exile; the copy goes with the mark, in the same fold. The cast itself is the ordinary cast from exile (`EnginePlayFromExile.cs`).
- Sagas (0.3.81, D118: 505.4, 704.5s, 715): `EngineSagas.cs` (`Sagas`: judges a card file's chapters and lowers each to a trigger with its number; `PutTurnLoreCounters`, before anyone gets priority in the first main phase; `DetectChapters`, called by every place that can put lore counters; `SagaIsOver`, asked by the state-based actions in `Engine.cs`). A price on attacking a player that no permanent holds up: `PlayerState.AttackTaxes`, set by `AttackTaxedEvent`, added in `EngineAttackCost.cs`.
- The monarch and Leonardo (0.3.77, D111 to D114): `EngineLeftBehind.cs` (800.4a, 800.4c), `EngineMonarch.cs` (726), `ReplacementEngine.RulesEntries` (finality and protection, made up per event), `EngineGraveyardCast.cs` (`GraveyardStaticAllows`), `EngineSneak.cs` (`SneakOptions`, `PaySneak`, `JoinAttack`).
- A source that has left play (0.3.66, D100: 113.7a, 608.2h): `LastKnownInfo.Colors`, `SourceColorsNow` (`EngineActivated.cs`), `DamageDealtEvent.GoneColors`.
- Payments taken back (0.3.64, D98: 601.2h, 734.1): `EnginePaymentReversal.cs` (`PayTail`, `MayFallShort`, `ReverseActivation`, `ReverseAttack`).
- Discard and chosen objects (0.3.48, D83: 601.2h, 701.9, 608.2c): `EngineDiscard.cs` (a spell's discard cost: `ContinueCastCosts`, paid first in `RunCastPay`; the effect `discard` and a trigger's chosen-permanent move, staged in `_effectChoice` and answered by `DiscardRequest` with `Reason` / `ChooseObjectsRequest`); both effects run from `TryRunListEffect` (`EngineLists.cs`).
- Zone returns (0.3.49, D84: 400.7, 610.3, 603.7): `EngineZoneReturns.cs` (`TryRunZoneReturn` for a graveyard card, this card from the graveyard, exile until this leaves, the blink exile and its return; `ResolveReturnLinked` for the delayed return; `LinkedReturnStep`, the one watcher, called from `AutoAdvanceCore` before SBAs; it returns every link that ended at once in one move, 610.3d). Several blink exiles share one trigger group (`CloseGroupTail`, 603.10a). Exile links are state rebuilt from `ExileLinkCreatedEvent`/`ExileLinkEndedEvent` (`GameState.ExileLinks`, `ExileLink` in `Objects.cs`); sacrifice-a-[selector] costs ride `PendingActivation.SacrificeIds`.
- Scry (0.3.50, D85: 701.22): `EngineScry.cs` (`RunScryEffect` stages the effect choice and asks a `ScryRequest` of the scrying seat only; `SubmitScry` checks the answer against the live library and logs one `LibraryScriedEvent`).
- Combat preview (0.3.41, D67, I24): `EnginePreview.cs` (`PreviewCombatFor`, `PreviewBlocksFor`, the sandbox constructor
  `GameEngine(real, seat)`, `Redact`, `SandboxFieldTable`, the driver and result records); hooks in `Engine.cs` read
  `_preview` (log floor, trigger drop, damage start, priority). Block minimums: `Keywords.BlockMinimums` (`Cards.cs`), enforced
  in `CanBlock`/`MinimumBlockers`/`SubmitDeclareBlockers` (`Engine.cs`).
- Controller reads (0.3.9, I23): rules code asks `EffectHooks.DerivedController` (via `EffectHooks.Ctl(o, state, cards,
  StoredCtl group)`); the stored `GameObject.ControllerIndex` is the layer-2 base, read only by appliers, the derivation and
  construction sites.
- Resolution-created continuous effects (611.2c, 613.7b): `ContinuousEffectEntry` with
  `Origin = "resolution"` (locked `AffectedIds`, `ControllerPlayer`, `CreatedTurn`); read in
  `EffectHooks.EntryAppliesTo` and the layer pass, created in `EngineActivated.cs`.
- Contract conformance (0.3.3): `tools/schema-conformance/validate.py` (Python `jsonschema`, CI only, outside both
  projects) validates the cards the suite's loader accepted (runner env `MTG_EMIT_ACCEPTED_V06`, test seam
  `DslLoader.TestLoadHook`), `contract/examples-v06/` and the compiler fixture under `tests/fixtures/`. Generators in the
  test runner: `examples-v06`, `verdicts-random`; `tools/check-contract.sh` regenerates and byte-compares their outputs.
- Schema versions above 0.6 reuse the v0.6 tables: an entry with `since` exists only from that
  version (`V06Checker`, `ManifestOracle`); lowering targets v0.6 and drops 0.7 slots. Shorthand rows in
  `V06Tables.V06OnlyShorthands` (AE) exist only for v0.6+ input: lowering skips them.
- DSL/versions/capabilities: `Dsl.cs`. Every card goes through the v0.6 path:
  a 0.6 card is checked (`V06Checker`), reduced and parsed; a v0.1-v0.5 card is
  lowered first (`DslLowering`). Chosen-target type checks use `Selectors`.
  CR pin: `RulesVersion`;
  formats: `Formats` + `src/data/formats.json`.
