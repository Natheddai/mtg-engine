# Walkthrough — Simultaneous entry (Bug A) and a player leaving mid-resolution (Bug B)

Ruling d311b70, slice J0; Part A approved with changes A1–A2 by ruling a47c668 (§A3a); Part B revised per ruling a47c668 B1–B6 (§B1a–B7); approved with C1–C2 by ruling 8e30398 (§B4a–B4b); built in 0.3.19 (D52). Base: engine 0.3.17 (the J guard). Level-1
quotes come from `docs/cr/MagicCompRules_20261106.txt`. Questions for the reviewer are marked **Q**.

## Part A — permanents entering at the same time

### A0. The bug
`PlaceFound` (EngineSearch.cs) hands every found card to `ContinueMoves` as one list. `ContinueMoves` calls `MoveZone` once per card,
so card 2's self entry replacements are collected (`EffectHooks.SelfEntries`) on a state that already holds card 1.
`UnlessHolds` then counts card 1 as "already controlled". INT-6 (level 2) says an entry's `unless` reads the state before
the move, and objects entering at the same time aren't counted. The reviewer reproduced it: Mountain then Radiant Summit,
with one basic already controlled, puts Summit in untapped.

### A1. Where several permanents enter in one event today
- **Search** (`PlaceFound`): the only `MoveListRemainder` path whose destination can be the battlefield. The other
  `MoveListRemainder` users go to library, graveyard or exile (mulligan bottom, cleanup discard, the countered-spell tail).
- **createToken** with an amount above 1: each token is created one after another. Token definitions in the vocabulary have no
  `unless` entry, so the bug can't show there yet, but the same rule applies (§A3).
- Nothing else in the vocabulary puts several cards onto the battlefield at once ("return all", "put all" don't exist yet).

### A2. What the rules say each observer sees
- **Self entry replacement (614.12):** "check the characteristics of the permanent as it would exist on the battlefield,
  taking into account replacement effects that have already modified how it enters…, continuous effects from the
  permanent's own static abilities…, and continuous effects that already exist". An `unless` condition is read before the
  event (INT-6). So simultaneous entrants are neither counted nor able to modify each other's entry.
- **Enter triggers (603.6a):** "Each time an event puts one or more permanents onto the battlefield, all permanents on the
  battlefield (including the newcomers) are checked for any enters-the-battlefield triggers that match the event." So
  entrant 1's "whenever another creature enters" sees entrant 2 *and* entrant 2's sees entrant 1. The check happens once
  per event, after all of them are there.
- **Watchers (I22):** one trigger group per event. Search already opens one `search` group for two or more moves.

### A3. The fix (plan)
1. **The batch is data.** `MoveIntent` lists carry the ids of objects already entered in the same simultaneous event.
   Concretely, `MoveListRemainder` gains `ImmutableArray<int> BatchEntered` (the *new* battlefield ids of earlier moves in
   the same list), and `ContinueMoves(moves, tail, batchEntered)` threads it. The field is filled from the logged
   `ObjectMovedZoneEvent`s, never from a snapshot, so a resume after a 616.1 pause rebuilds it from the remainder (I18).
2. **`UnlessHolds` excludes the batch.** A new parameter `IReadOnlySet<int> simultaneous` is skipped in the battlefield
   count, like `movingOldId` is today. This only removes entries: with only entries in the batch, the live battlefield
   minus the batch equals the battlefield before the event. A batch that also *removes* permanents doesn't exist in the
   vocabulary. **Q1:** confirm no exact "state before the event" snapshot is needed until a mixed event exists.
3. **Other entry replacements from batch members.** A non-self entry replacement (a "creatures you control enter with a
   counter" static) of entrant 1 must not apply to entrant 2 (614.12: only effects that already exist). The replacement
   collector skips entries whose source is in the batch. The vocabulary has no such static on a searchable card yet, so
   this ships with a test card.
4. **Enter triggers once per event.** Already true for the `search` group: `DetectWatchers` runs at group close, when
   all entrants are on the battlefield. Self ETB triggers fire per move with each object's own event. A test pins that
   entrant 2's "whenever another … enters" sees entrant 1 (603.6a).
5. **createToken N:** the same batch threading when the tokens are created in one instruction.
6. **Lift the J guard** (`search` with more than one battlefield card), and drop its rejection from the manifest.

### A3a. Ruling a47c668 changes (approved with A1–A2)
**A1 — the whole event, not only entries.** A batch member is not, for *any* move in the same event (a non-battlefield one
included, such as Cultivate's card going to hand), a source of a continuous effect (614.12: only effects that "already exist"
count) or of a replacement effect (614.4: it must exist before the event). Plan, replacing A3.2–A3.3's two separate filters
with one view:
- `MoveIntent` lists thread `ImmutableArray<int> Batch` = the *new* ids of the earlier moves in the same list that entered the
  battlefield, read from their committed `ObjectMovedZoneEvent`s. `MoveListRemainder` and `MoveResume` carry it across a 616.1
  pause; at resume the paused move uses the staged batch and the rest continues with batch + its own new id (I18: ids are
  facts, nothing about their effects is snapshotted).
- `AppendReplaced` and `CommitReplacementResume` evaluate candidates and the pass (`CandidatesFor`, `Apply`, `ApplyOrdered`,
  hence `SelfEntries`/`UnlessHolds`) on `BeforeBatch(State, batch)`: the live state with the batch members removed from
  `Battlefield` and `Objects`, and every continuous, replacement and copy entry whose source is a batch member removed.
  The outcome commits to the live state as before. Q1 confirmed: for an event that only adds objects (nothing leaves the
  battlefield), that view is the state before the event for every battlefield-reading observer. The library cards already
  moved are not put back; no entry condition reads a library. A mixed event (something also leaves the battlefield) does
  not exist in the vocabulary and would need a real before-state; `ContinueMoves` asserts it never builds a batch for one.
- Pins (test cards, the vocabulary has no searchable card with these statics): (a) Summit `unless` — both found orders;
  (b) a batch member's layer-4 static ("other creatures you control are Bears") does not satisfy another entrant's "unless
  you control a Bear"; (c) a batch member's `zoneChange` replacement (library→hand, exile instead) does not exile Cultivate's
  hand card; (d) both orders of a 616.1 pause on an entrant, the exclusion intact after resume. Ablation `NoBatchExclusion`
  (live state instead of the view) reproduces (a)–(c).

**A2 — "enters" triggers with an "if".** `QueueTrigger` checks the intervening "if" when it queues (603.4), so a self ETB
queued per move sees only earlier entrants. 603.6a: all entrants must be on the battlefield first. Plan: during a batch
(a list of two or more moves), `FinishMoveZone` does not queue a battlefield entrant's self enters triggers; after the last
move commits (and before the list's tail, so before the group closes and watchers run), `ContinueMoves` queues them for
every entrant in move order, each citing its own move `Seq`. Leaves/dies triggers are unchanged. `CreateTokens` with an
amount above 1 needs no change (A3.5 withdrawn): a token takes no entry replacement (D41), its creation is not routed (I19),
and `CreateTokens` queues no self enters trigger (loader tokens have no abilities; a token copy is created one at a time). Pins: A's "if"
is satisfied only by B, and B's only by A, each in both found orders (four runs); ablation `PerMoveEntryTriggers`.

### A4. Tests
- The reviewer's repro in both found orders: Summit enters tapped either way.
- Both orders of a 616.1 pause on entrant 1: entrant 2's `unless` still excludes entrant 1 after resume.
- Two entrants with "whenever another creature enters": both trigger (603.6a), one group (I22).
- A batch-member entry static doesn't modify the other entrant.
- Ablation `NoBatchExclusion` re-creates the repro.

## Part B — a player leaves while something is staged

### B0. The bug
`LeavePlayer` clears every staged field whoever leaves, then `AutoAdvance` re-resolves the top of the stack from the
start. After a reveal, the searcher can pick different cards; after a 616.1 pause partway through the moves, a spell can
resolve again with cards already placed.

### B1. The rules
- **104.3a:** a player may concede at any time.
- **800.4a:** what ends is the leaver's owned objects; effects giving them control; objects they controlled on the stack
  not represented by cards (which cease to exist); then any remaining objects they control are exiled. Priority passes if
  they had it. Nothing else stops: **another player's resolving spell keeps resolving.**
- **800.4g:** an *object's* required choice for a player who left (other than whether to pay a cost) is made by a player the
  object's controller chooses. If an opponent of the controller was to choose, it's another opponent if possible.
- **800.4h:** a choice only a *rule* requires passes to the next player in turn order.

### B1a. Ruling a47c668 on the first draft (not approved)
B1–B6 below replace the first draft's §B2–B4 table and plan. **No Part B code until this revision is reviewed.**
- **INT-11** (`docs/cr/INTERPRETATIONS.md`, level 1 by 608.2m + a level-4 source): an instant, sorcery or ability whose
  controller leaves part-way through resolving **continues**. What would act on the leaver or their objects does nothing;
  nothing enters, is created or is dealt damage under or to them (800.4a/b/d/e); other players' parts still happen. The
  first draft's "drop the staging and the item" for resolving spells and abilities is withdrawn. A resolving **permanent**
  spell is not covered by 608.2m, so dropping it (the card leaves the game, 800.4a) stays.
- **800.4j/k:** the leaver's turn "continues to its completion without an active player" (§B3).

### B2. Roles (B1): who can differ
For each staged field: **C** = controller of the object whose work is staged (the resolving spell or ability, the spell
being cast, the ability being activated); **A** = the player the pending request asks; **O** = owner (or controller) of the
objects the staged work acts on. **L** = the leaver. Only combinations today's vocabulary can produce are listed; each
"keep" re-raises the request (see B6 for its id).

| Field | Who is who today | L = C | L = A ≠ C | L = O only | L none of them |
|---|---|---|---|---|---|
| `_search` (search / arrange / assign) | C = A = O = searcher (library "you" only, O-21) | INT-11: L's library and found cards left the game, so the search does nothing: drop `_search`, run its `Tail` (the rest of the effect list, the resolution tail) | can't occur | can't occur (Q2) | keep |
| `_pendingReplacement` (616.1 order + remainder) | A = affected player (move: the object's controller or `EntersUnder`; draw/life: that player; damage: the recipient or its controller). C = the cause's controller, may differ. O = owner of moved/damaged objects | INT-11: keep A's request if its candidates are unchanged; L's replacement sources left (their entries retire), so recompute: a changed set is a new request, fewer than 2 commits on the fast path. The remainder continues; L's parts do nothing (per kind, B4) | the event's object or player is L's: rebuild returns nothing for the staged event (B4); continue the remainder. If the object is another player's that L only controlled, 800.4a ends the control effect first and the owner is now its controller: recompute and ask the owner (616.1 is a rule's choice, 800.4h does not arise) | drop L's members from the remainder as it runs (missing objects skip; player sets skip L) | keep; recompute candidates the same way (L's sources may have been among them) |
| `_pendingCopyChoice` (copy's new targets) | A = C = the copy spell's controller (Twincast); O = the copied spell's controller | the copy would be put onto the stack under L: 800.4b, it isn't; drop the choice, continue the copy spell's tail (its card left the game, so no move) | can't occur | L's spell was the one copied: it left the stack; no copy is created (declared approximation, §B4a `CopySpell`). Targets L owned are not offered | keep |
| `_cast` (casting in progress) | A = C = caster | drop: the spell never became cast and its card left the game | can't occur | a chosen or offered target was L's: see B6 | keep |
| `_activation` (choices before costs) | A = C = activator | drop (nothing logged; 800.4a) | can't occur | as `_cast` | keep |
| `_manaChoice` | A = C = the mana ability's controller | drop (the mana would go to L; 800.4a) | can't occur | can't occur | keep |
| `_sbaBatch` (704.3 batch across its own 616.1 pause) | A = the paused member's controller; members belong to several players | L's members left: skip them in `SbaBatchRemainder`; other players' members still move and the batch end runs (B5) | as `_pendingReplacement` | skip L's members; L in `Losers` is moot (already gone) | keep |
| `_sbaMark` / `_sbaMarkRequest` | the INT-1 fixed-point mark of the paused SBA pass | — | — | — | drop always: leaving changes the state, so the next pass must not see a fixed point from before it (only costs one extra pass) |
| `_group` | the trigger group the staged work will close | keep while any staged work that closes it survives; close it when that work is dropped (watchers controlled by L: 800.4d, never put on the stack; `ApplyPlayerGone` already filters L's queued triggers) | | | |

**800.4g (B2 "not settled").** Who makes a later choice the departed **controller** would have made is a declared
approximation, not a rule: the next player in turn order who is still in the game (borrowing 800.4h), to be recorded in
DECISIONS when Part B code lands. In today's vocabulary no choice reaches it: every resolution-time choice of C is about
C's own library, found cards or mana (search, arrange, assign, mana colour, addManaIdentity), which leave with C and so need
no choice; the copy's new targets are dropped with the copy (800.4b). 616.1 orders are a rule's choice for the affected
player (A), not C's.

**B5 corrections.** The first draft's legend-rule row and test are withdrawn: there is no legend-rule choice today (O-9,
lowest id kept), and when O-9 lands, the leaver's legend choice disappears with their permanents (800.4a); nobody makes it
for them. What must survive is the **other players'** part of the same state-based batch (`_sbaBatch` row).

**Every mutable private field on `GameEngine`** (all partial files):
- Rows above: `_search`, `_pendingReplacement`, `_pendingCopyChoice`, `_cast`, `_activation`, `_manaChoice`, `_sbaBatch`,
  `_sbaMark`, `_sbaMarkRequest`, `_group`.
- `_carriedDamage`: set only under the test ablation `OneGroupForBothSteps`; no row.
- `_damageDealtFor`: "this turn's combat damage step already dealt damage". Keep: with B3 the turn no longer ends early, so
  the marker stays right (it is keyed by turn and step, so it is harmless even if it went stale).
- `_preMove`: the state just before the latest move (E1 look-back), overwritten by the next move and read only for it; no row.
- `_log`, `_seq`, `_nextRequestId`: the log and two counters, never cleared; no row. `Pending` is re-raised per row.
- `Test*` properties and `TestEmitHook`: test-only seams; no row.

### B3. The turn doesn't end early (800.4j, 800.4k)
**Reproduce first.** From the code: `LeavePlayer` appends `TurnStartedEvent(TurnNumber + 1, next)` as soon as the active
player leaves, and `AutoAdvance` does the same whenever the active player is not alive. A scratch run (3 players, player 0
leaves in their first main phase with an empty stack; not committed) shows the next logged events are `PlayerLeftEvent`,
`TurnStartedEvent` (next turn, player 1) and `PlayerTurnBeganEvent`: the rest of player 0's turn is skipped.
**Plan.** Leaving never starts a turn. `ActivePlayer` stays the leaver until the turn's cleanup ends ("without an active
player"); every place the active player would act or receive priority uses the next player in turn order still in the game:
- **Priority (800.4j, 117.3a/b):** "the active player receives priority" goes to that next player; all passes with an empty
  stack end the step as usual; with objects on the stack the top resolves.
- **Turn-based actions:** untap and draw are the active player's (502.3, 504.1): none. Declare attackers (508.1) has no one to
  declare, so no creatures attack and the combat damage steps are skipped (508.8). An attack already declared by the
  leaver: their creatures left the game (`ApplyPlayerGone` removes them from combat); other players' blockers stay
  blocking nothing. Damage to the leaver is not assigned (800.4e). Cleanup (514.1) discards no one; 514.2 still ends
  "until end of turn" effects. "At the beginning of your end step" triggers of the leaver don't trigger (800.4d).
- **APNAP (101.4)** starts at the next player in turn order (`StepTriggers` already skips players not in the game; the
  `PriorityResetEvent` it appends must go to that player, not to `ActivePlayer`).
- **The next turn (800.4k):** `NextAliveAfter(leaver)`, at the normal turn boundary.
- **An open priority round (117.4, as built):** a pass the leaver made doesn't count, so the round restarts with the same
  holder (declared approximation, D52: earlier passes are asked again).
- **No conflict with staged work:** since no turn starts mid-resolution, a kept request is still answered in the same step.

### B4. Staging isn't only moves (800.4b, 800.4d, 800.4e)
What each staged part does when it touches the leaver, at resume (rebuilt from live state, I18):
- **Moves** (`MoveResume`, `MoveListRemainder`, `SbaBatchRemainder`, `MassDestroyRemainder`, `CounterSecondMoveRemainder`):
  a moved object that left the game is gone, so the rebuild returns nothing and the list continues. A move onto the
  battlefield under L (`ControllerOverride` = L) doesn't happen: the object stays in its zone (800.4b).
- **Draws** (`DrawResume`, `DrawListRemainder`): a draw by L doesn't happen and logs nothing. Today the rebuild's defensive
  fallback would log `DrawAttemptedEmptyEvent` for a departed player: that path must check `IsAlive` first.
- **Damage** (`DamageResume`, `DamageSetRemainder` players and objects, `CombatRemainder`): damage to L or L's permanents
  isn't dealt (they're gone; combat damage to a departed player is not assigned, 800.4e). Damage **from** a source L
  controlled is still dealt if the source is still in the game (e.g. a resolving ability's LKI source): it is the event's
  facts, not L's choice.
- **Life** (`LifeResume`, `LifeSetRemainder`): L's life doesn't change.
- **Token creation** (an instead emission's `createToken`, a resolving spell's tokens): none is created under L (800.4b);
  for another player as usual.

### B4a. Ruling 8e30398 C1: every effect that can run after the leaver is gone
Work runs after a leave only from a staged pause (616.1 order, search, copy choice, mana choice), so "the rest of the
resolution" is a tail, a loop remainder, or the next effect of an ability's list (`AbilityEffectsTail`). Every
`CardEffect` kind, as it runs then (L = the leaver; "gone" = left the game with L, 800.4a):

| `CardEffect` | When it touches L | Rule |
|---|---|---|
| `None` (permanent spell enters) | L's card is gone and the spell isn't covered by 608.2m: its move is skipped, nothing enters | 800.4a, 608.2m |
| `DrawCards` | L draws nothing and nothing is logged (not `DrawAttemptedEmpty`); other players' draws happen | 800.4a |
| `DestroyTargetCreature` | the target is gone: the move is skipped, the spell still finishes (608.2b was already checked) | 800.4a |
| `CounterTargetSpell` | L's countered spell left the stack with L; the counterspell's own move and marker still happen | 800.4a |
| `GainLife`, `LoseLife` | L's life doesn't change (a player who left has no life total in the game) | 800.4a |
| `DamageAny` | not dealt to L or L's permanents. Damage from a source L controlled is still dealt by its last known information | 800.4a, 800.4e, 608.2h |
| `CreateToken` | none is created under L; tokens for other players are | 800.4b |
| `AddCounters` | L's permanent is gone: nothing | 800.4a |
| `MoveZoneTo` | L's object is gone: skipped. A move onto the battlefield under L doesn't happen; the object stays where it is | 800.4a, 800.4b |
| `CopyPermanent` | Clone's own move under L is skipped (L's card). The copied permanent being L's doesn't matter: the copy's values were fixed before the pause | 800.4a, 707.2 |
| `CopySpell` | a copy under L isn't created. **Declared approximation:** if the copied spell left the stack with L while the copy's targets are being chosen, no copy is created (no rule says whether a spell that's gone can still be copied) | 800.4b |
| `DestroyAll` | victims are recomputed live, so L's creatures aren't among them | 800.4a |
| `AddMana` | mana for L isn't added | 800.4a |
| `Pump`, `GrantKeyword` | the affected set is locked; members that left are dropped. Created even when its controller is L (it outlives its source, 611.2c) | 611.2c |
| `GainControl` | no object changes control to L: the effect isn't created | 800.4a, 800.4b |
| `Attach` | L's Equipment or host is gone: nothing | 800.4a |
| `Search` | L's library is gone: nothing (searcher L); shuffle is already guarded by `IsAlive` | 800.4a |

### B4b. Ruling 8e30398 C2: finishing without the stack object
When L controlled the resolving object, `PlayerLeftEvent` has already removed its stack item, and its card if L owned it.
Every resolution tail, when it runs:
- `ResolveSpellTail` with the spell's own move: the card is gone, so the move is skipped and the tail continues.
- `ResolveSpellTail` / `ResolveTriggerTail` marker: the stack item is gone, so no `SpellResolvedEvent` (its applier
  would fail). A `PriorityResetEvent` stands in for the marker's priority effect: the active player, or the next player
  in turn order still in the game (117.3b, 800.4j). A counter marker whose countered item is gone already works.
- `AdventureExileTail`: no play permission for a player who left. `CastTail`: runs only when the cast move landed.
- `PlayLandTail`, `DrawPhaseTail`, `ActivationTail`: no `LandPlayedEvent` for L; their priority reset goes to L only
  if L is still in the game, otherwise to the next player as above.
- `SearchFinishTail`: closes the group, then the shuffle (guarded), then its inner tail as above.
- `AbilityEffectsTail`: the next effect runs, with the B4a rows. `DamagePlayersTail`: skips players who left.
- A staged 616.1 event whose subject is gone (moved object, drawing player, damaged player or object, life player, or a
  move under L) is rebuilt as nothing: it is skipped, and its tail or remainder runs as for a skipped event.
Pins: the searcher leaves (spell and activated-ability search), the caster leaves while another player orders a 616.1
choice, the leave test's forced setups (each seat), and the leave test itself.

### B5. The fix (plan)
`LeavePlayer`: append `PlayerLeftEvent` (800.4a facts, as today), then apply the rows in §B2: drop exactly the fields
whose row says so (with their dependent stack item only where 800.4a removes it and INT-11 doesn't keep its resolution),
keep the rest, and re-raise the kept request (B6). Never start a turn (§B3). `AutoAdvance` never re-runs a resolution while
staging is held, and `ValidateState` keeps checking that staging and `Pending` match.

### B6. Resume details
- **Same `RequestId`?** Only if the re-raised request is identical (same options). If anything changed (a candidate left
  with its source, a found card or target left the game), it is a **new** request with a new id. `DecisionLoggedEvent`
  stores the request it answers, so the log always shows the request actually answered; replay rebuilds state from facts
  and never reads requests (I4, I8), so replay-from-log still matches. A test pins both cases.
- **A cast in progress whose target left:** the target request is recomputed. If a required target now has no legal
  choice, the cast is reversed (734.1: the action can't be legally completed; 734.2: the player who had priority keeps it)
  instead of leaving a request with no legal answer. Already-chosen targets that left stay chosen (601.2c); they're
  illegal at resolution as usual (608.2b).
- **A stack card L controls but doesn't own:** exiled by 800.4a's last step (as its own move, the card's owner unaffected).
  Unreachable today (no effect lets a player control a spell they don't own); the rule is in the plan for when one exists.
- **Q2:** accepted (found cards owned by the leaver need searching another player's library, O-21).

### B7. Tests (when Part B code is approved)
- The active player leaves in their main phase (3 players): no `TurnStartedEvent` until after that turn's cleanup;
  priority goes to the next player; no attack is declared; "until end of turn" effects end in cleanup; the next turn is
  the next player's.
- Another player is ordering replacements (616.1, A ≠ C) while the caster concedes: same request when its candidates
  are unchanged, a new id when the caster's replacement source was among them; the spell keeps resolving (INT-11).
- Player 0's Cultivate with `AssignFoundCards` pending, player 2 leaves: same request, same found cards, no new search.
- The same during a 616.1 pause after one move: no second resolution; the remainder resumes.
- The searcher leaves mid-search: the search does nothing, the rest of the resolution happens, nothing is staged.
- A draw/damage/life/token remainder touching the leaver: their part does nothing, others' parts happen (B4).
- An SBA batch paused for another player: the leaver's members are skipped, the others' moves and the batch end complete.
- Ablation `ClearAllOnLeave` re-creates the reviewer's repro.
