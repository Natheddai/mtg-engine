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
| `PlayLand` | special action retains priority (116.3) | holder + pass-count reset is new information |
| `ActivateManaAbility` | mana ability, no priority pass (605.3b) | same |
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
- `OrderBlockersRequest(AttackerId, BlockerIds)` → `OrderedBlockerIds` permutation, asked of the attacking player when an attacker has 2+ blockers (pre-Foundations 509.2; the current CR has no such step, see HANDOFF). Stored per-attacker in `CombatState.BlockerOrders` so replay reproduces damage assignment without re-deciding.

## 6. Trigger system (603, 603.7, 608.2h, 603.10)

Detection runs at fixed points (zone moves, damage, step entries, draws) and emits `triggerQueued` with `TriggeringEventSeq` + `LastKnownInfo` snapshot (characteristics, controller, counters, effective P/T computed via §9). Intervening-if (`ifControls` def id, minimal Phase-2 form) is checked at **queue, place (drop → `triggerDropped`), and resolution** (fizzle outcome). Delayed (`delayedUntil`: endStep or upkeep): resolution creates `DelayedTrigger` (`delayedCreated`); at the due step's entry due triggers fire (`delayedFired` → `triggerQueued` with `FromDelayed=true`).

Effect-carrying resolution (correctness fix, regression-tested by `omen_heron`): `TriggerPlacedEvent`/`StackItem` carry the queued trigger's own `Effect/EffectValue/DelayedUntilStep/FromDelayed`. Resolution executes those fields — it never re-reads the card definition, so (a) resolving the End-step-fired trigger does not re-create the delayed trigger (the infinite regress), and (b) multi-trigger cards resolve the right trigger. `SourceObjectId` may dangle after zone change; LKI from the log is the source of truth (603 independence: triggers resolve even if the source left).

Firing order: simultaneous triggers queue in APNAP order (603.3b); multi-trigger controllers answer `TriggerOrderRequest`; placement consumes the queue.

## 7. Combat machine (505, 508, 509, 510, 702-part)

Steps: Beginning-of-Combat → DeclareAttackers → DeclareBlockers (+ order) → First-Strike damage → regular damage → End-of-Combat. FS/regular steps skip when no creature would deal damage in them (510.4-style); with no attackers the whole combat is priority-only. `WasBlocked` is set at declaration (509.1h: stays blocked even if blockers die — tested); leaving the battlefield removes from combat (`removedCombat`, 509.1h/508.1j: deals no damage — tested via Murder-after-blockers).

- 508.1/509.1 legality as in §5. Menace (702.111) simplification **M1**: a single-blocker declaration on a menace attacker is rejected **only for the defender who could fix it** (has an unassigned able blocker, evasion-respecting via `CanFixMenace`); otherwise the violation stands and is attributed to earlier declarations. Exact cross-defender coordination is out of scope for Phase 2.
- Damage assignment (`DealCombatDamage`): per attacker, lethal-to-each-blocker-in-order then trample remainder to the defending player (702.19/510.1c); blocked-with-no-live-blockers + no trample deals nothing (510.1c, tested); first-strike kills don't strike back (tested); double strike deals in both steps; deathtouch flags `DeathtouchDamage` (any amount lethal, 702.2); lifelink states `LifeGained` on the event. All damage in a step is simultaneous (state applied from the computed set). Cleanup clears damage + `DeathtouchDamage`.
- Leaving-player filtering (800.4a): declarations involving a player who left are dropped from `CombatState` without aborting combat (4-player split tested: P3 concedes mid-combat, game continues).

## 8. Keywords in engine (all once, CR-cited unit tests)

flying + reach evasion matrix (702.9), first strike (702.7), double strike (702.4), deathtouch (702.2), trample (702.19), lifelink (702.15), vigilance (702.20, no tap on attack), haste (302.6), menace (702.111, M1), defender (cannot attack; can block — wall), indestructible (702.12: no destroy by damage/effects; still dies to 0 toughness, 704.5f), hexproof (excluded from opponent target options + `ValidateTarget` rejects), ward (added generic cost at 601 announcement; unpaid = no cast), flash (cast any time you could cast an instant; sorcery lock otherwise). `cant_attack`/`cant_block` exist as keywords and are enforced, but no test-set card carries them (engine-tested only via defender/menace paths).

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

## 13–26. Per-version history

Moved to `docs/archive/DESIGN-13-26.md` (engine 0.2.1–0.2.16 slices). Current behaviour: `docs/ARCHITECTURE.md`, `docs/INVARIANTS.md`, `contract/COMPILER_README.md`.
