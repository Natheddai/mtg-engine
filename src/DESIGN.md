# DESIGN — MTG Core Engine, Phase 2 (event vocabulary v2 + combat)

## 1. State model (immutable records)

`GameState(Seed, Rng, NextObjectId, NextStackId, NextTriggerId, TurnNumber, ActivePlayer, Step, PriorityPlayer, PassCount, Stack, Players, Battlefield, Exile, Command, Objects, Losers, ExtraTurns, StepsSkippedThisTurn, QueuedTriggers, DelayedTriggers, Combat, Status, Mulligan, Winner)` + `PlayerState(Index, Name, Life, Library[0]=top, Hand, Graveyard, Mana, LandsPlayedThisTurn, AttemptedDrawFromEmpty, HasLost, HasLeft, MulligansTaken, HasKeptMulligan, PoisonCounters)`.

- `GameObject(Id, DefinitionId, Owner, Controller, Zone, Tapped, Damage, ExtraPower, ExtraToughness, PlusOneCounters, EnteredTurnNumber, DeathtouchDamage)`. Identity = Id; **every zone change creates a new Id** (CR 400.7, old Id deleted). IDs are deterministic ints (`NextObjectId`), never Guids. `EnteredTurnNumber` drives summoning sickness (302.6); `PlusOneCounters` is the only counter with producers (tests); `ExtraPower/ExtraToughness` are written by the engine via the continuous-effect interface (§9); `DeathtouchDamage` marks damage from a deathtouch source for SBA 704.5g and is cleared with damage at cleanup.
- `PlayerState.PoisonCounters` is a **model stub** (present in state, counters event exists, no producers in Phase 2).
- Combat lives in `CombatState(AttackingPlayer, Attackers[AttackerDecl: AttackerId, DefenderPlayerIndex, RemovedFromCombat, WasBlocked], Blockers[BlockerDecl], RemovedFromCombat{ids}, FirstStrikeDamageDone, BlockerOrders[OrderedBlockers per attacker], BlockersDeclaredBy)`. Null outside combat steps (`ApplyStep` clears it when leaving combat steps).
- Pending triggers live in state: `QueuedTriggers[QueuedTrigger: TriggerId, Controller, DefinitionId, SourceObjectId (may dangle — LastKnown is truth), TriggerName, Effect, EffectValue, TriggeringEventSeq, LastKnown, DelayedUntilStep?, ConditionControlsDef?, FromDelayed]` and `DelayedTriggers[DelayedTrigger: ... FireTurnNumber, FireStep]`. Replay folds queue/place/drop/fire events and **never re-runs trigger detection** (no Cards DB in the applier).
- Other: `RngState(S)` (SplitMix64) consumed only by shuffle + coin flip. `ManaPool(W,U,B,R,G,C)`; `C` pays only `C`. `Exile`/`Command` are global Id lists. 2–6 players, seating order, elimination 800.4 (owned objects removed everywhere, controlled stack items removed, active/priority passes on). Extra turns queued (500.7), steps skippable (500.4).

## 2. Event vocabulary (schema v2)

`EventSchema.Version = 2`. `GameCreatedEvent` carries `Version`; the applier rejects any other version, so **v1 (Phase 1) logs do not replay**. Every mutation is proposed through `EffectHooks.Propose` (§3) then folded by the deliberately dumb `EventApplier`: no Cards database, no RNG calls, no ID generation — new IDs, orders, snapshots, and RNG outcomes are all stated in the events by the engine.

| Group | Events (JSON `$type`) | Notes |
|---|---|---|
| setup | `created`, `shuffled` (+`ResultingOrder`, `NewRngS`), `mullTaken` (counter only), `mullKept` | mulligan moves/shuffles/draws are separate facts |
| turns | `turnStarted` (resets lands-played, clears combat/mulligan), `step` (empties pools 106.4, clears `Combat` outside combat steps) | applier derives the clears; see §4 for the remaining explicit resets |
| mana/tap | `manaAdded`, `manaSet`, `tapped`, `untapAll` | |
| zones | `movedZone` (**the** zone-change fact: `OldObjectId` must exist in `FromZone`; `NewObject` carries the engine-allocated identity, `Id == NextObjectId`; `CauseStackId?`; `Reason`; `LastKnown` snapshot), `drawn` (one per card, both IDs stated), `drawEmpty` (logged fact SBA reads), `landPlayed` (engine states `NewLandsPlayed`; applier installs) | removed in v2: `PermanentEntered`, `CardDrawn`(*plural*), `Discard`, `BottomCards`, `ObjectMovedToGraveyard` (all subsumed by `movedZone`) |
| stack | `cast` (hand→stack move is a prior `movedZone`; `StackObjectId` must exist in `Zone.Stack`), `triggerQueued` (+`QueuedTrigger`, incl. `TriggeringEventSeq`), `triggerPlaced` (consumes queue; carries `TriggerId/Effect/EffectValue/ConditionControlsDef/FromDelayed/DelayedUntilStep` — resolution executes these, never re-derives), `triggerDropped` (intervening-if false at placement), `resolved` (thin marker: pops `StackId`, outcome enum only), `delayedCreated`, `delayedFired` | removed in v2: `StackResolvedMarker`, `CardsDrawnResolved`, `DestroyResolved`, `CounterResolved`, `SpellFizzled` (moves/draws are own facts; fizzle = `resolved` with `Outcome=Fizzle`) |
| combat | `attackers`, `blockers`, `blockerOrder`, `removedCombat`, `damageDealt` (per source→recipient incl. player damage; `LifeGained` for lifelink and `Deathtouch` flag stated), `counters` (absolute new count, stated) | declarations are first-class log facts for replay |
| life/damage | `life` (absolute), `damage` (absolute mark; SBA/tests use it) | combat damage flows through `damageDealt`, not these |
| players | `lost`, `left` (shared 800.4 core: `ApplyPlayerGone`), `pass`, `prioReset`, `coin` (+`NewRngS` stated), `extraTurn`, `skipStep`, `decision` (audit trail, applier no-op), `ended` | |

Death-path unification (regression-tested): SBA deaths (704.5f/g, legend) and destroy-by-spell emit the **identical `movedZone` shape** (same zones, same reason family, trigger queueing off the move Seq). Murder vs indestructible (702.12): the target's move is skipped, the spell still resolves (`Outcome=Destroy`, no move fact for that target).

## 3. Pre-event hook (`EffectHooks.Propose`)

`GameEngine.Append` routes **every** event through `EffectHooks.Propose(ev, State)` before assigning `Seq` and folding. Zone changes, draws, damage, and life changes all pass through it. In Phase 2 no replacement is registered (`ApplyReplacement` is identity); Phase 3 replacement effects (614–616) plug in here without protocol changes. The applier comment records the invariant: it folds logged (post-replacement) events verbatim.

## 4. `PriorityResetEvent` audit (kept, not derived)

`ApplyStep`/`ApplyTurnStarted` already derive the routine clears (`PriorityPlayer=-1, PassCount=0`), so resets are only emitted where the next holder is a **decision the log must record** (replay needs the same holder without re-running decision logic):

| Emitter (Engine.cs) | Reason (CR) | Why explicit |
|---|---|---|
| `PlayLand` | special action retains priority (116.2c) | holder + pass-count reset is new information |
| `ActivateManaAbility` | mana ability, no priority pass (605.1b/117.1c) | same |
| cast announcement (`BeginCast` mana leg) | caster retains priority after casting (117.3c) | same |
| draw-step entry (AutoAdvance) | first priority holder of the step | step advance only clears; someone must name the holder |
| trigger placement (`PlaceTriggers`) | active player gets priority after 603.3 | same |
| `LeavePlayer` recovery | holder left/died; reset to active/next-alive | recovery choice, must be logged |

No reset is emitted on resolution paths (resolving the top with passes remaining just continues; the applier never invents a holder).

## 5. Decision-request protocol

Synchronous engine; auto-advances until `Pending` or `GameOver`. Every response carries `(RequestId, PlayerIndex)`; `SubmitDecision` checks turn/status/liveness/id-match/legality and returns `SubmitResult(Ok, Rejection?)` — illegal play is a `Rejection` value, never an exception. After a **successful** decision cascade, one `DecisionLoggedEvent(Request, Response)` is appended (audit position: after, not before — the log records what was answered; applier no-op).

Requests: `Mulligan→BottomCards`, `PriorityAction(Available=[Pass always, PlayLand?, CastSpell*, ActivateManaAbility*])`, `TargetSelection` (601 announcement; ward costs surface as `TargetOption.WardCost`), `ManaPayment(Cost, Available; null = auto)`, `TriggerOrder(TriggerIds` — queue ids in APNAP order`)`, `Discard`, plus combat:

- `DeclareAttackersRequest(LegalAttackers[AttackerOption: CreatureId, CanAttackPlayerIndices])` → `DeclareAttackersResponse(AttackAssignment(AttackerId, DefenderPlayerIndex)[])`. Empty is always legal (may simply attack with no one). 508 validation: untapped, no sickness (`EnteredTurnNumber`, haste excepted), no `defender`, no `cant_attack`, attack targets a live opponent (multiplayer choice).
- `DeclareBlockersRequest(Attackers[AttackerInfo], LegalBlockers[BlockerOption: CreatureId, CanBlockAttackerIds])` → response, **one per defending player that is attacked**. 509.1 validation per pair: untapped, no `cant_block`, evasion matrix (flying blocked only by flying/reach; 702.9), menace count rule (§7). Empty always legal.
- `OrderBlockersRequest(AttackerId, BlockerIds)` → `OrderedBlockerIds` permutation, asked of the attacking player when an attacker has 2+ blockers (509.2). Stored per-attacker in `CombatState.BlockerOrders` so replay reproduces damage assignment without re-deciding.

## 6. Trigger system (603, 603.7, 608.2h, 603.10)

Detection runs at fixed points (zone moves, damage, step entries, draws) and emits `triggerQueued` with `TriggeringEventSeq` + `LastKnownInfo` snapshot (characteristics, controller, counters, effective P/T computed via §9). Intervening-if (`ifControls` def id, minimal Phase-2 form) is checked at **queue, place (drop → `triggerDropped`), and resolution** (fizzle outcome). Delayed (`delayedUntil`: endStep or upkeep): resolution creates `DelayedTrigger` (`delayedCreated`); at the due step's entry due triggers fire (`delayedFired` → `triggerQueued` with `FromDelayed=true`).

Effect-carrying resolution (correctness fix, regression-tested by `omen_heron`): `TriggerPlacedEvent`/`StackItem` carry the queued trigger's own `Effect/EffectValue/DelayedUntilStep/FromDelayed`. Resolution executes those fields — it never re-reads the card definition, so (a) resolving the End-step-fired trigger does not re-create the delayed trigger (the infinite regress), and (b) multi-trigger cards resolve the right trigger. `SourceObjectId` may dangle after zone change; LKI from the log is the source of truth (603 independence: triggers resolve even if the source left).

Firing order: simultaneous triggers queue in APNAP order (603.3b); multi-trigger controllers answer `TriggerOrderRequest`; placement consumes the queue.

## 7. Combat machine (505, 508, 509, 510, 702-part)

Steps: Beginning-of-Combat → DeclareAttackers → DeclareBlockers (+ order) → First-Strike damage → regular damage → End-of-Combat. FS/regular steps skip when no creature would deal damage in them (510.4-style); with no attackers the whole combat is priority-only. `WasBlocked` is set at declaration (509.1h: stays blocked even if blockers die — tested); leaving the battlefield removes from combat (`removedCombat`, 509.1h/508.1j: deals no damage — tested via Murder-after-blockers).

- 508.1/509.1 legality as in §5. Menace (702.111) simplification **M1**: a single-blocker declaration on a menace attacker is rejected **only for the defender who could fix it** (has an unassigned able blocker, evasion-respecting via `CanFixMenace`); otherwise the violation stands and is attributed to earlier declarations. Exact cross-defender coordination is out of scope for Phase 2.
- Damage assignment (`DealCombatDamage`): per attacker, lethal-to-each-blocker-in-order then trample remainder to the defending player (702.18/510.1c); blocked-with-no-live-blockers + no trample deals nothing (510.1c, tested); first-strike kills don't strike back (tested); double strike deals in both steps; deathtouch flags `DeathtouchDamage` (any amount lethal, 702.2); lifelink states `LifeGained` on the event. All damage in a step is simultaneous (state applied from the computed set). Cleanup clears damage + `DeathtouchDamage`.
- Leaving-player filtering (800.4a): declarations involving a player who left are dropped from `CombatState` without aborting combat (4-player split tested: P3 concedes mid-combat, game continues).

## 8. Keywords in engine (all once, CR-cited unit tests)

flying + reach evasion matrix (702.9), first strike (702.7), double strike (702.4), deathtouch (702.2), trample (702.18), lifelink (702.15), vigilance (702.20, no tap on attack), haste (302.6), menace (702.111, M1), defender (cannot attack; can block — wall), indestructible (702.12: no destroy by damage/effects; still dies to 0 toughness, 704.5f), hexproof (excluded from opponent target options + `ValidateTarget` rejects), ward (added generic cost at 601 announcement; unpaid = no cast), flash (cast any time you could cast an instant; sorcery lock otherwise). `cant_attack`/`cant_block` exist as keywords and are enforced, but no test-set card carries them (engine-tested only via defender/menace paths).

## 9. Durations/expiry + static pump (611, 514.2)

`GameState.ContinuousEffects` is the active-effects list, purely a fold of the
logged `continuousCreated/expired/retired` facts, never independently mutated
(the engine states every id and timestamp; the applier is a dumb fold, so
replay stays engine-free). Creation fires when a permanent with statics enters
the battlefield (timestamp = the entry event's Seq, 613.7); `untilEndOfTurn`
entries expire in cleanup (514.2, logged `continuousExpired`); any entry whose
source leaves the battlefield retires (logged `continuousRetired`, 611.2a —
indefinite statics end with their source too); `asLongAs` entries carry a
`while` clause re-checked at application (read-time gate in
`EffectHooks.StaticPump`/`WhileHolds`, no events — the bonus resumes when the
clause holds again). Leaving players filter effects whose source object is gone
(800.4a). The layers slice (§15) wires every other static node and re-derives
all reads; the loader accepts all four durations plus `upkeep` delays.
`FullPower/FullToughness` = layered P/T (base + 7a/7b/7c + counters); LKI
snapshots them. Tested: `anthem_bearer` indefinite across turns, expiry in
cleanup, retirement on Murder, asLongAs controls/commander gates, upkeep-delay
firing at upkeep (all with replay equality).

## 10. Replay, serialization, fuzz

`RebuildFromLog` folds from `GameCreated` (libraries re-minted, then shuffled/drawn per log). Replay uses **no Cards database and no RNG** — proven by `Test_Replay_EventsOnly_NoCardsDatabaseNeeded`. `GameSerialization` gives snapshot/log JSON + `StatesEqual`/`StateHash`. `DecisionLoggedEvent` and `BlockerOrderEvent`/`BlockersDeclaredBy` exist for audit/replay fidelity (applier no-ops / stored verbatim). Fuzz: 1000 seeded games (seeds 1–1000) with combat agents (random attackers/blocks incl. menace retry + empty fallback, random orders, mana-aware casting, APNAP shuffles), `ValidateState` invariants each game (ID watermarks, queue/delayed liveness + event-seq bounds, combat ref integrity, loser/dead consistency, poison non-negative) plus replay-equality on every 100th seed.

## 11. Phase-2 simplifications (confirm before building on them)

1. `DecisionLoggedEvent` is appended **after** each successful decision cascade (audit position).
2. `BlockerOrders` are stored per-attacker in state (replay fidelity over minimalism).
3. Menace uses the M1 per-defender fix rule (§7), not full cross-table coordination.

## 12. Card DSL v0.1 (contract + loader)

Contract: `src/schema/card-dsl.v0.1.json` (JSON Schema, draft 2020-12 — normative on
shape) + `src/schema/card-dsl-v0.1-spec.md` (versioning, loader contract, changelog).
File = `{schemaVersion, cards[]}`; card = engine-local `id` + stable `oracleId` +
`name`/`manaCost`/`supertypes`/`types`/`subtypes`/`colorIdentity`/`power`/`toughness`/
`loyalty` + `keywords` + `abilities[]` + optional `spell` body; multi-face
(`layout` + `faces`: split/dfc/adventure/mdfc) and modal spells (`modes`) are fully
specified but unsupported before Phase 3.

Loader (`Dsl.cs`, data-driven — zero per-card code): structural problems (bad JSON,
missing version/types/id, duplicate ids, bad mana syntax) throw `InvalidDataException`
and fail the file; unknown or unimplemented *nodes* mark that card
`Supported=false` with an `UnsupportedReason` naming the node. Implemented in Phase 2:
effect nodes draw/destroy/counter/gainLife/addMana (single-effect spells/triggers,
targets none/targetCreature/targetSpell, trigger targets always you), 8 trigger
events (scopes: self for object events, self/you/each for upkeep/end/draw),
tap→addMana land abilities (map to the mana-ability path), pump-static
(otherCreaturesYouControl, all four durations + asLongAs while clauses),
ward-as-cost, controls/controlsCommander-intervening-if (also as while
clauses), endStep/upkeep-delay. Everything else (damage/loseLife/createToken/addCounters/moveZone
nodes, multi-effect lists, non-tap activated, other scopes/steps/targets, unknown
keywords/types/supertypes, faces/modes) → unsupported with reason. Unsupported cards
load fine but `BeginCast` rejects them with the DSL reason (visible, never silent);
they contribute no triggers/statics (null abilities), so the engine treats them as
vanilla uncastables.

Versioning (spec §1): accept iff `MAJOR == 0 && MINOR <= 2` (engine DSL 0.2, patch
ignored); otherwise the whole file is rejected. `DslCapabilities.ToJson()` is the
compiler-facing manifest (`engine`, `dsl`, implemented nodes/triggers/keywords/
costs/conditions/steps/durations/statics/spell-targets). `check-card <file>`
(`CheckCard`, Tests assembly) overlays candidate cards onto the stage set, then per
card runs a scripted game — land: play; creature: cast (+ satisfy `ifControls`,
attack for attacks/damage triggers, run 2 rounds for upkeep/end/draw triggers,
Murder it for dies/leaves triggers, assert placement/delayed-creation); spell:
cast with staged victim/stack-spell and assert the resolution outcome — and reports
pass | fail | unsupported + reason (exit 0/1/2). The 40-card set is fully migrated;
`Test_Dsl_MigratedSetFullySupported` pins 40/40 supported (zero behavior change).

## 13. Changeset-3 Part-A hardening (engine 0.2.1, DSL still 0.1)

No Phase-2 behavior changed (all 112 prior tests pass unchanged); 20 new tests
(`Phase1RevisionTests`, `HardeningTests`) + 2 new headless commands.

1. **Phase-1 verification (no code needed).** All six revisions were already in
   place: destroy decomposes into `MoveZone` (first-class `movedZone` with a new
   400.7 identity + `CauseStackId` = resolving stack); SBA deaths (704.5f/g/j)
   call the same `MoveZone` with `CauseStackId = null` — one death-event shape,
   proven by `Test_Phase1_DeathShapeUnified_SpellAndSBA`; `triggerQueued` is
   logged with `TriggeringEventSeq`; draws are discrete `drawn` facts;
   `LastKnown` rides every zone move; `EffectHooks.Propose` is the single commit
   path (`Engine.Append`, identity in Phase 2). The full ordered list for the
   first-strike-double-block scenario is pinned as a 53-event golden
   (`Test_Phase1_Scenario9_FullOrderedEventList`): FS damage 1+1, imp 704.5g
   death → queued/placed draw trigger → draw, regular damage kills the blade
   back, `EndOfCombat` → Main2.
2. **Capabilities from dispatch tables.** `DslVocabulary` is the single source of
   truth: `DslLoader` consults its sets (`Spell/Trigger/ActivatedEffectNodes`,
   `TriggerEventsByName`, `KeywordSet` derived by reflection over the engine's
   `Keywords` constants, costs/conditions/delay-steps/durations/static tables)
   and `DslCapabilities.ToJson()` serializes the same tables — unknown vs
   unimplemented values fail with distinct reasons naming the value. Two
   manifest corrections fell out: `steps` is now `["endStep"]` (+
   `stepsDefinedNotImplemented: ["upkeep"]`) and `durations` is
   `["indefinite"]` (+ `durationsDefinedNotImplemented: ["untilEndOfTurn"]`) —
   upkeep-delay and untilEndOfTurn are schema-valid but accepted nowhere.
   Additive manifest keys: `staticTargets`, `triggerScopes`, `effectTargets`,
   `steps/durationsDefinedNotImplemented`.
3. **`describe <file>`** (`Describe.cs`, engine lib): one fixed template per
   supported node (numbers as words, trigger phrasing per CR 603 shape,
   intervening-if/delayUntil appended), unsupported cards render
   `Unsupported: <reason>`. Golden-tested on 8 cards; all 40 render
   deterministically with their names.
4. **`schema-diff <old> <new>`** (`SchemaDiff.cs`): collects enum sets, `$defs`
   keys, `required` sets, and scalar narrowings (type/pattern/const/format/
   min/max) per schema path; additions → `minor`, anything removed/narrowed →
   `major` (breaking). Version from `$id` (`card-dsl.vX.Y`) else title. Exit 0
   versioned-and-compatible-or-covered, 2 version-rule violation, 1 IO/parse.
5. **`check-card` expect blocks** (test-file only, stripped before shipping;
   loader ignores them): per-card `expect` with `draws` / `lifeGained` /
   `lifeLost` totals
   over the card's own (cast→resolve] / (place→resolve] log windows (discrete
   `drawn` facts; life via `RebuildFromLog` prefix folds), `targetDestroyed`
   (a BF→GY move in the spell window), `triggerPlaced`. Unknown keys fail.
   Exit codes unchanged (0/1/2).

## 14. One-shot node wiring (engine 0.2.2, DSL still 0.1)

## 15. Layers / derived reads (613, 611; engine 0.2.5, DSL still 0.2)

No schema change: the nine layer-mapped static nodes were already specified in
v0.2, so the layers slice wires them as loader arms + a layer engine (same
MINOR, no version bump required by the schema's own rules).

- Loader (`TryStatic`): all 10 static nodes bind with strict per-node pairing
  (each node takes exactly its own params; stray params fail with reason).
  `pump` keeps legacy symmetric defaults (+N/+N); `modifyPT` takes asymmetric
  deltas (Rancor +2/+0). Team targets `otherCreaturesYouControl` /
  `creaturesYouControl` / `eachCreature`; `you` / `enchantedCreature` stay
  unsupported-with-reason (player-statics need no layers; auras need
  attachment, future work). No spell arms exist for layer nodes (the schema
  defines no spell modifyPT etc.).
- Layer engine (`Effects.cs`): `LayerOf` maps nodes to layers (L2 copy-adjacent
  `setController`, L4 `changeTypes`, L5 `changeColors`, L6 ability
  grant/remove/strip, L7a `definePT` / 7b `setPT` / 7c `pump`+`modifyPT`, 7d
  +1/+1 counters). Derivation is sequential per object: printed → L2
  controller → L4 types → L5 colors → L6 abilities → L7 P/T. L4 applicability
  uses printed creature-ness + derived controller; L6/L7 use fully derived
  types/controller. `DependencyOrder` is a generic topological sort over
  (reads-controller/reads-types × writes-controller/writes-types) edges with
  timestamp tiebreak; mutual-dependency cycles fall back to pure timestamp
  (613.8b). L6 intra-application tiebreak: same (source, timestamp) grants
  materialize before, and are spared by, that group's own removals; later
  groups clear earlier grants (Blood Moon / Imprisoned / Song shape, stated
  globally: no real card needs grant-then-retract, so no per-effect flag).
- Effective views: keywords (accumulated set), trigger list (printed unless a
  removeAll applies — no trigger-granting node exists in v0.2), mana ability,
  ward cost, colors, `(types, subtypes)`, `LayeredPT` (define constants
  oldest-first, then set overwrites, then 7c deltas, then counters — CR 613.2:
  layer order beats timestamp, so Humility-then-Rancor and Rancor-then-Humility
  are both 3/1 and only the L6 trample grant differs by timestamp). The v0.2
  draft note claiming 1/1 for Humility-after-Rancor contradicts 613.2 and is
  corrected here. `EntryAppliesTo` has two overloads: layer-appropriate
  (printed controller/types at L2/L4, derived after) + full (source on
  battlefield, 611.2a backstop; `asLongAs` re-gates `while` at read).
- Engine rewire (`Engine.cs`): every battlefield read goes through the derived
  views — `IsCreature` gates, keyword checks, trigger detection (including the
  dies-trigger LastKnown probe, evaluated as a battlefield object), triggered
  mana-ability offers, ward costs, hexproof. Flash stays printed (hand/stack
  contexts where layers never apply). `StaticPump` sums applicable 7c deltas
  (compat path); `ExtraPower`/`ExtraToughness` stay quiescent at 0 and retire
  with the mechanism at migration.
- Land-affecting statics (literal Blood Moon on fetchlands) are out of scope:
  v0.2 defines no land team targets; the tiebreak is proven at L6 on creatures
  instead — by `Moonbound Seraph` (Darksteel-Mutation shape minus the
  aura/type change): one card granting flying while removing all abilities in
  the same application, strip listed first, grant second. The grant survives
  its own removal at the same Seq (on another creature and on the source
  itself), and a later-timestamp Humility still clears it; `check-card`'s
  `removeAllAbilities` spot check is tiebreak-aware (same-application grants
  are the expected survivors).
- Manifest hygiene (layers close-out): the nine static-only layer nodes were
  never one-shot effect nodes, so `DefinedEffectNodes` drops them and
  `effectNodesDefinedNotImplemented` is exactly
  `copyPermanent,copySpell,preventDamage,skip` (pinned by an exact-set test).
- `Describe` gains one template per static node + team phrases; `CheckCard`
  generalizes its static driver per node kind. 23 `LayerTests` pin
  the whole slice with replay equality throughout.

No schema change: the five nodes were already specified in v0.1, so they are
wired as ordinary dispatch arms (no version bump required by the schema's own
rules). Spells: `damage` (targeted + fixed sets), `loseLife` (fixed sets),
`createToken` (fixed-set controller; creature tokens only; deterministic
`<card>::token::<i>` defs registered by the loader), `addCounters` p1p1
(targeted), `moveZone` (targeted → six destinations; libraryTop inserts via
the additive `InsertLibraryTop` flag). Triggers: `damage` + `loseLife` with
fixed player sets (carried as `EffectTargetPlayer`; targeted triggers still
unsupported — no target-selection machinery). 16 new `NodeWiringTests`
(bindings, execution, describe goldens, check-card); `DslTests`/`HardeningTests`
updated where they had pinned the old unsupported status.

## 16. Replacement hook (614-616; engine 0.2.6, DSL still 0.2)

No schema change: replacement abilities were already specified in v0.2, so the
hook slice wires them as loader arms + `ReplacementEngine` (same MINOR).

- Loader (`TryReplacement`): `replaces.event` draw/damage/dies/zoneChange/
  lifeGain/lifeLoss + `scope` you/each/self (+ optional `fromZone`/`toZone`
  filters; dies IS battlefield→graveyard, contradicting filters fail as dead
  cards) + `instead` skip (no params) / moveZone (dies/zoneChange only,
  destination hand/graveyard/exile/battlefield/libraryTop/libraryBottom, no
  amount/target) / preventDamage (damage only, integer amount ≥1 shield size,
  fixed target you/self/eachCreature/eachOpponent/eachPlayer — `target*`
  words need a choice replacements never make, so they load unsupported) +
  duration indefinite/untilEndOfTurn/whileSourceRemains/asLongAs (+ `while`:
  controls+permanent / controlsCommander; asLongAs requires while, others take
  none). `instead` draw/gainLife are schema-valid but need multi-event emission,
  so they load unsupported-with-reason (deferred). No spell arms for instead
  nodes (they are instead-only).
- Engine (`Effects.cs` `ReplacementEngine`, `Engine.AppendReplaced`): active
  list is a pure fold of `replacementCreated/expired/retired/applied` facts
  (+ `NextReplacementId` watermark, shield remaining on entries). Every
  zone-change, draw, damage, and life event is proposed through the hook before
  commit (single pass, timestamp-then-id order, each entry at most once per
  event — 616.1 interactive choice deferred, deterministic + logged). Skip
  drops (no triggers/retirement/entry off the dropped event); moveZone rewrites
  dest (exile suppresses dies triggers — tested via Rest-vs-Mire-Imp); damage
  reduces + consumes shield (exhaust → immediate `replacementRetired`; lifelink
  tracks damage actually dealt; fully-prevented remainder is a no-op: shield
  untouched, no application logged). Source must be on the battlefield
  (611.2a analog); `asLongAs` re-gates `while` at application (resumes when
  true). Creation on ETB (timestamp = enter Seq); `whileSourceRemains` retires
  on source exit; `untilEndOfTurn` expires in cleanup (514.2). Simultaneous
  destroy (`destroyAll`): non-replacement-sources process before sources, so a
  Rest-style source still covers the whole batch.
- `Describe`: "If {trigger}, {instead}{duration tail}." `CheckCard`: creation
  counts + live per-kind checks (draw-skip window, combat shields incl.
  exhaustion/ordering, Murder-victim skip/moveZone, life skip via custom
  spells) + duration expiry/retirement/gate + post-retirement re-probes.
  16 `ReplacementTests` pin the slice with replay equality + `ValidateState`
  throughout (replacement watermarks/uniqueness/shield/source invariants).

## 17. Copy effects (707; engine 0.2.7, DSL still 0.2)

No schema change: copy effects were already specified in v0.2, so the slice
wires them as loader arms + `CopyEffects` fold (same MINOR).

- Loader (`TrySpellEffect` + `IsCloneShape`): Clone shape = creature card +
  `targets: targetCreature` + effect `copyPermanent` on `targetCreature`
  (optional `except: {keywords, types}` allow-listed words + `plusCounters:
  {kind: p1p1, count >= 1}`); other spell bodies on creatures stay rejected.
  Twincast shape = instant/sorcery + `targets: targetSpell` + effect
  `copySpell` on `targetSpell` with `newTargets: same` only. Deferred shapes
  load unsupported-with-reason: `newTargets` choose/bogus, non-creature
  `copyPermanent` (copy tokens), bad except/plusCounters params. X-cost
  sources need no rule (ManaCost cannot represent X).
- Engine (`Effects.cs` overlay + `Engine` resolve arms): battlefield copies
  are a pure fold of `copied/copyRetired` facts (+ `NextCopyId` watermark,
  except/counter snapshots on entries). `TryEffectiveDef` rewires every
  printed read — types/subtypes/colors, keyword seed, triggers, produces,
  ward, L7 base P/T, legend name — through the copy chain (707.2: chains
  resolve to the ultimate printed def with unioned exceptions); layers then
  compose on top (a pump on the model is NOT copied; a pump on the copy
  still applies). `DetectZoneTriggers` reads the entering object, so copied
  ETBs fire under the copied name. `MoveZone` takes a copy param and logs
  `CopiedEvent` (timestamp = entering move's Seq) before detection. Clone
  resolves enter-as-copy (`EnterBattlefield`, no ETB duplication beyond the
  copied trigger); Twincast logs `SpellCopiedEvent` and resolves the copy
  (`SpellOutcome.Copy`, same targets, controller = twincaster — a Divination
  copy draws for its own controller); illegal target on resolution fizzles
  (608.2b) with no copy logged. Copies are flagged `IsCopy` on their stack
  object: per 707.10a every off-stack path (resolution, fizzle, counter)
  skips the zone move and `ApplyResolved` deletes the still-present flagged
  object when its item pops — a resolved/countered/fizzled copy never reaches
  a graveyard. Copies of permanent spells still enter the battlefield normally
  (the copy IS the spell); Clone permanents are real objects, never flagged.
  Copy retires with its object
  (`whileSourceRemains` analog); recast starts a fresh entry. Legend rule
  (704.5j) groups by effective name, so a clone of a legend dies to the
  original.
- `Describe`: "You may have this creature enter as a copy of ..." (+
  except/plusCounters tails) / "Copy target spell with the same targets. The
  copy isn't cast." (also rendered for creature-kind Clone cards).
  `CheckCard`: dedicated Clone driver (opponent fields the model first) +
  Twincast driver (untap-refresh before the opponent's live-stack cast —
  the shared smoke prologue taps the caster's lands and mana empties across
  steps, so a live-stack tap would find nothing). 20 `CopyTests` pin the
  slice: loader bindings + deferred shapes, Clone enter/ETB/exceptions/
  fizzle/retire/chain/legend, Twincast same-targets/fizzle/creature-spell,
  707.10a cease trio (resolving/countered/fizzled copies never touch a zone),
  describe goldens, check-card pass, manifest flip — with replay equality +
  `ValidateState` throughout (copy watermarks/uniqueness/source invariants
  + whole-log `Seq` order).

## 18. Compat retirement (engine 0.2.8, DSL still 0.2)

No schema change: the layers slice had already migrated every P/T read to
the `LayeredPT` fold, leaving the old fields with no writers. This slice
retires them: `GameObject.ExtraPower`/`ExtraToughness` are gone (quiescent 0
since the layers slice; `MoveZone` no longer carries them), with the dead
readers `EffectHooks.EffectivePower`/`EffectiveToughness` (printed + counters
+ Extra) and the `EffectHooks.StaticPump` compat path (7c summation now lives
only in `LayeredPT`), plus the unused `CheckCard.ValidateStaticPumpPlaceHolder`
stub. Log-schema compatible both ways (EventSchema stays v2): pre-retirement
logs carry the retired properties as unknown JSON and fold identically
(`ReplayTests.Test_Replay_LegacyCompatFields_Ignored` injects nonzero values
and asserts an identical rebuild); post-retirement logs simply omit them.
`EngineVersion.Current` 0.2.7 → 0.2.8; the three pinned manifest tests flip.
Capabilities tables, schema files, and all card behaviors are unchanged.

## 19. Pump→modifyPT loader migration (engine 0.2.9, DSL still 0.2)

No schema change: card-dsl.v0.2.json still lists `pump` so old files validate,
and the machine v0.1→v0.2 diff stays MINOR-only (57 additions, 0 breaking —
re-run on current files and bundled as `schema-diff-v01-v02.json`). The rename
is loader-deep, not file-deep: `TryStatic` accepts the legacy spelling,
validates the legacy rules (defaults +1/+1, symmetric only), and emits
`modifyPT`; `Statics` strings, `ContinuousEffectEntry` nodes for new games,
and the 7c fold all run on `modifyPT`. The manifest reports the dispatch name
only — 9 live statics, `modifyPT` with no `pump` anywhere (neither alongside
it nor as defined-but-unimplemented). The 7c read path deliberately keeps the
old spelling for pre-0.2.9 log entries (older engines logged the file spelling
verbatim and the applier stores entries verbatim), with
`Test_Replay_Pre029PumpEntriesFold` pinning identical behavior. `cards.json`
is unchanged (v0.1, `anthem_bearer` as the compat proof). 4 new tests (3
migration + 1 replay); `EngineVersion` 0.2.8 → 0.2.9; the three pinned manifest
tests flip.

## 20. 616.1 interactive replacement ordering (engine 0.2.10, DSL still 0.2)

No schema change (protocol + engine rule, not card DSL; EventSchema stays
v2). When 2+ replacements would apply to one event, the engine stages the
propose (inputs only: candidate ids in deterministic timestamp-then-id
presentation order + the base-event intent + the caller's tail/remainder),
sets a ReplacementOrderRequest for the affected player, and unwinds WITHOUT
committing anything — no Seq consumed, nothing logged. The answer is
validated exactly (wrong player / stale / dup / missing / extra rejected
with zero log growth); then the resume reserves the main Seq FRESH, runs
ApplyOrdered in the chosen order against live state, commits main first
(lowest Seq), logs applied/retired facts, and runs every follow-up off the
committed event (trigger detection, retire-on-exit, static/replacement
entry, loop continuations, CastTail announcements).

Continuations resume AFTER the paused emission: draw/move/damage-set/life
loops stage Skip(i+1) remainders, mass destroy recomputes victims live
(the committed move already left, so it drops out naturally), and combat
advances attacker/blocker coordinates past the committed damage — retrying
the same coordinates would re-emit the damage once per answer (found in
verification: three damage events for one bear). A fast-path skip inside a
draw loop keeps drawing (the draw-step tail still resets priority at loop
end); returning early instead starves priority and wedges AutoAdvance
(found in verification via the Hush draw tests).

Audit: DecisionLoggedEvent is appended after the applied/retired facts with
the chosen order (it cites the request's TargetEventSeq = 0 propose shape,
while applied facts cite the committed main Seq). Replays fold identically
because every resume input is data (records), never a closure; LeavePlayer
discards staging like other Pending. 5 new tests pin both orders of the
two-shield mirror, both picks on one dies (skip-first drops with no dies
trigger; exile-first rewrites with no trigger), all five rejection shapes,
and replay-from-log equality throughout.

## 21. Instead draw/gainLife substitution (engine 0.2.11, DSL still 0.2)

No schema change (the instead object already allowed amount; the count
rides InsteadAmount). Same-kind pairings only: draw→draw (flat count),
lifeGain→gainLife (flat life — doubling is a deferred operation mode, not
a pairing). Uniform model: the arm sets cur=null (original skipped, Seq
still consumed) and records a ReplacementEmission; the engine runs it
post-pass through DrawN/GainLifeNPausable with the 614.5 chain exclusion
carried as data (excluded ids + depth ride the resume/remainder staging,
per the 616.1 lesson that everything the resume needs is data). Each
substituted draw re-enters CandidatesFor minus excluded ids, then fires
DetectDrawTriggers with its own Seq; each substituted gain re-enters
CandidatesFor the same way but queues no triggers (no gain trigger event
exists) — SBA reads the total live afterward.

Termination is structural, not counted: the emission's excluded set is
parent-chain ∪ applied-in-this-pass (self included), so a self-chain stops
after one application, two Reflections fan 1→4 (each sub-chain excludes
only its own up-chain — a shared used-set would wrongly yield 3, pinned
by the compounding test), and A↔B cycles collapse within entries+1. A
depth cap (32) throws fail-hard as a backstop. Pause-safety: the emission
never runs inside the Apply pass (nested pausing would clobber the outer
staging — the resume-path bug class); fast path runs it inline after facts
with the caller's tail, resume path wraps it in InsteadEmissionRemainder
(tail-less emission, then the staged tail/remainder). tailConsumed makes
exactly-once tail ownership explicit (found in verification: the gain
emission consumed the spell tail and the pausable re-ran it). 9 new tests;
EngineVersion 0.2.10 → 0.2.11; the three pinned manifest tests flip.

## 22. Spell-position shields (engine 0.2.12, DSL still 0.2)

No schema change (no new DSL keys — the ability stays kind: replacement;
only its position, on an Instant/Sorcery, is new). Duration decision:
untilEndOfTurn for spell-granted shields; whileSourceRemains is rejected at
spell position (the granting spell never persists on the battlefield, so
there is no source to track — a loud loader error instead of an
instantly-dead entry) and stays valid only for permanent-anchored
abilities. The entry carries an explicit controller snapshot (default -1
= derive, so legacy logs and every permanent entry fold identically):
spells leave the stack during their own tail, and Twincast copies cease
entirely, so derivation alone would dangle exactly when the shield must
survive. Creation order inside ResolveTop: instantiate first (plain
Append facts, Timestamp = creation Seq), then run the spell's own effect
and tail move — the shields are therefore live for that move (correct per
608.2m), and the 616.1-before-SpellResolved question resolves to the
already-built Shape-B path: the tail move stages carrying the same tail,
resume runs it once, DecisionLogged lands after SpellResolved, tailConsumed
stays false throughout (no emission exists on this path). A single-effect
constraint means no mixed primary-effect-vs-shield ordering question
exists in this slice; fizzle/counter paths create nothing. 11 new tests;
EngineVersion 0.2.11 → 0.2.12; the five pinned manifest tests flip.

## 23. Copy choose + copy tokens (engine 0.2.13, DSL still 0.2)

No schema change (no new DSL keys — `newTargets: choose` and the
non-creature `copyPermanent` shape were already schema-valid; only the
loader's accept set grows). Two independent arms sharing the copy
infrastructure. Choose (707.10b): the copy's controller picks the copy's
targets at resolution, before `SpellCopiedEvent` commits — a NEW decision
pair (`ChooseCopyTargetsRequest`, carrying `SourceStackId` +
`CopiedDefinitionId`, plus the copied def's legal options; validation
against the COPIED def on submit, exact-count + per-target legality,
rejection with no log growth). TargetSelectionRequest reuse was rejected:
cast-time lifecycle (`PendingCast`/mana flow), dispatch conflation, and
the wrong def. Staging is inputs-only (`PendingCopyChoice`: twincast +
copied ids + tail; `LeavePlayer` discards like other `Pending`s);
`AutoAdvance` early-returns; the resume commits the copy event then runs
the staged Twincast `ResolveSpellTail(Copy)` + cease exactly once.
Middle-case rule: any non-empty option pool pauses (even one option),
mirroring `BeginCast`; only empty (keep-same-targets fast path, copy
still created) and targetless (no request at all) skip. Tokens: the
existing `CopySnapshot` (ultimate def + unioned exceptions) feeds a fresh
token object (`TokenCreatedEvent`, controller = effect target player),
`CopiedEvent` commits BEFORE static/replacement entry creation and
`DetectTokenEntryTriggers` (FinishMoveZone ordering, so copied ETBs fire),
`plusCounters` lands after the spell tail resolves
(`SpellOutcome.CopyToken`). No new chain logic; retirement and
player-gone key on the object id, so the token-retires pin holds;
`AppendReplaced` untouched (direct `Append` commits, never the zone-move
replacement set). 9 new tests; EngineVersion 0.2.12 → 0.2.13; the six
pinned manifest tests flip.

## 24. Instead gain doubling (engine 0.2.14, schema additive)

One optional key: `mode: "double"` on `gainLife` instead (absent =
flat; `amount` + `mode` mutually exclusive; mode anywhere else rejected,
draw doubling explicitly deferred). The flag rides `ReplacementDef` →
`ReplacementEntry` (`InsteadDoubles`, amount 0) on both creation paths;
the gainLife arm substitutes twice the replaced gain — `MatchesLife`
guarantees a genuine gain so the emission is >= 2 and the zero-emission
hazard cannot arise. Everything downstream is shared: the doubled gain is
an ordinary `gainLife` emission through the normal pausable paths, so
614.5 exclusion, 616.1 ordering, tails, and the fail-hard depth cap apply
unchanged (two doublers compound 3 → 6 → 12, each applying once; doubler
vs flat composes 5 or 10 by timestamp order). The machine schema-diff v0.2
vs v0.3 reports exactly one addition, zero breaking, compatible, with
`versionOk: true` (required minor / actual minor): the mode addition ships
in the new 0.3 file ($id/title/pattern all 0.3), the v0.2 file reverted
byte-identical, loader `SupportedMinor` 2 → 3 (0.1/0.2 files keep loading).
Standing proof: `schema-diff-v02-v03-0.2.14.json`.
Manifest untouched (modes aren't vocabulary tables — the amount precedent).
6 new tests (+ version-accept/pin updates); EngineVersion 0.2.13 → 0.2.14;
one manifest pin flips.

## 25. Combat-only damage scope (engine 0.2.15, schema 0.4)

One optional key: `damageScope: "combat"` on `replaces` (absent = `"all"`,
the old behavior; combat on a non-damage event is a dead card and loads
unsupported-with-reason). The key is an enum (`all|combat`) rather than a
boolean so the machine gate observes the addition: schema-diff v0.3 vs v0.4
reports exactly the enum addition (`+all`, `+combat`), zero breaking,
compatible, `versionOk: true` (required minor / actual minor). The flag rides
`ReplacementDef` → `ReplacementEntry` (`DamageScope`, default `"all"`) on
both creation paths (permanent entry + spell-anchored entry with its
controller snapshot); legacy field-less entries fold to `"all"` by the
constructor default, so old logs replay unchanged. The gate lives in
`ScopeDamage`, the single predicate both commit paths share — `CandidatesFor`
listing and the `TryApplyOne` arm used by `Apply` and 616.1 `ApplyOrdered` —
so a combat-scoped entry never lists on, and never applies to, non-combat
damage, while general shields cover both. 616.1 needs no new machinery: when
a combat-only and a general shield both cover one combat event, the affected
player orders them as usual and consumption is attributed per application
(either order leaves 0 dealt but retires a different shield — the logged
response order and remaining amounts differ accordingly). Finite shields
only: "prevent all combat damage" (Tangle) is modeled as prevent-N this
turn; no infinite shields yet. 12 new tests (+ version-accept/pin updates);
EngineVersion 0.2.14 → 0.2.15; loader `SupportedMinor` 3 → 4 (0.1/0.2/0.3
files keep loading); manifest gains the additive `damageScopes` key.
Standing proof: `schema-diff-v03-v04-0.2.15.json`.

## 26. Cross-kind instead pairings (engine 0.2.16, schema 0.5)

Fixed table, four new edges: draw→token (Hullbreacher shape), damage→draw,
damage→gainLife (flat only), damage→token. The answered rule: an emitting
edge reads the ALREADY-REDUCED amount in `cur` at its turn in the pass
(CR 616.1c sequential application) and substitutes a FIXED count for the
entry controller — gated on a positive remainder, so a fully-prevented
remainder is a no-op (no application, no emission). Concretely a general-3
prevent shield plus a damage→draw-2 emitter over one 2-point combat hit
give genuinely different outcomes per order (nothing drawn + shield 3→1 vs
two draws + shield untouched), in contrast to the same-outcome attribution
of the 0.2.15 shield pair.

Loader (`Dsl.TryReplacement`): draw pairs with draw/damage; gainLife with
lifeGain/damage (damage rejects `mode`); createToken with draw/damage
(`amount` ≥ 1 plus a nested `token` object validated through `TryTokenDef`;
target/destination/mode rejected). Everything else naming those nodes
stays unsupported-with-reason. `ReplacementDef`/`ReplacementEntry` gain
`InsteadTokenId` (the loader-registered extra def; tokens enter under the
entry controller).

Engine (`Effects`/`Engine`): the exclusion set is now one kind-independent
entry-id set (CR 614.5) threaded through every resume shape — the old
`DamageResume`/`MoveResume` `Empty`-drop (sound only while no emission
targeted damage) is fixed. `TryApplyOne` applies damage emitters only on a
positive remainder (`dd.Amount <= 0` breaks: no-op); the first emission
wins (`emission ??=`), later entries still apply. The token edges run the
sink arm in `RunEmission`: `CreateTokens` under the entry controller with
no tail threading through replacement — `TokenCreatedEvent` is not a
routed kind, so the edge terminates by construction. Stated invariant: no
future slice routes token creation without re-proving termination; the
`MaxInsteadDepth` = 32 fail-hard guard stays for the other chains. The
damage trigger sentence falls back from the prevent-target word to the
replaces scope for targetless emitters (`Describe.DamageShieldPhrase`).
12 new tests; EngineVersion 0.2.15 → 0.2.16; loader `SupportedMinor`
4 → 5 (0.1–0.4 keep loading). Standing proof:
`schema-diff-v04-v05-0.2.16.json` (exactly the `createToken`
instead-node enum addition + nested token keys, zero breaking).
