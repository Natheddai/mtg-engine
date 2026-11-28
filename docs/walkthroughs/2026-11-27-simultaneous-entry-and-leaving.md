# Walkthrough — Simultaneous entry (Bug A) and a player leaving mid-resolution (Bug B)

Ruling d311b70, slice J0; Part A approved with changes A1–A2 by ruling a47c668 (§A3a). Base: engine 0.3.17 (the J guard). Level-1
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

### B2. Each staged field
| Field | Leaver is the one concerned | Leaver isn't concerned |
|---|---|---|
| `_search` | The searcher's spell or ability is a stack object they controlled. If it's a card, it's their owned object and leaves (800.4a). If it's an ability, it ceases to exist. Either way **drop the staging and the item**. | **Keep it.** The request stays pending for the searcher. If the leaver owned a found card, that card leaves the game: re-validate at submission (drop it from `Found`; a now-empty assignment fills slots in order, INT-10). |
| `_pendingReplacement` (616.1 order, with its remainder) | The chooser is the affected object's controller (616.1). If they left, their objects left with them: the remainder skips their moves. If the event's other parts remain (another player's move in the same list), **800.4h**: the next player in turn order orders the rest. | **Keep it**, and drop any of the leaver's objects from the remainder. |
| `_pendingCopyChoice` | The copy's controller left, so the copy ceases to exist (800.4a): drop it. | Keep it. Targets owned by the leaver become illegal at resolution as usual. |
| `_activation` (choices before costs are paid) | Drop it: nothing is logged and the activation never began. | Keep it. |
| `_manaChoice` | The ability's controller left: drop it. | Keep it. |
| `_cast` (casting in progress) | Drop it (the spell never finished being cast). | Keep it. A target owned by the leaver is re-checked when the cast completes (601.2c). |
| `_sbaMark` / `_sbaBatch` (a legend-rule or similar SBA choice) | SBA choices are rule choices: **800.4h**, the next player in turn order chooses for the leaver's batch. Their objects have left anyway, so usually the choice dissolves. | Keep it. Drop the leaver's objects from the batch. |
| `_group` | Keep it open while any staged work that will close it survives. Close it only when that work is dropped. | Keep it. |

- **800.4g in this vocabulary:** no object asks a *non-controller* to choose (no "target opponent chooses" node), so it
  has no caller yet. The plan reserves the hook: a staged request whose `PlayerIndex` is the leaver and isn't the object's
  controller goes to a player the controller picks.
- **Q2:** confirm that "keep, re-validate at submission" is acceptable for a found card owned by the leaver. Only possible
  when searching another player's library, which O-21 doesn't allow yet.

### B3. The fix (plan)
`LeavePlayer` stops clearing unconditionally. For each field: if its owner or controller is the leaver, drop it and the
dependent stack item (800.4a). Otherwise keep it, filter out the leaver's objects, and re-raise the same `Pending` request
(same `RequestId`). `AutoAdvance` never re-runs a resolution while staging is held. `ValidateState` already checks that
staging and pending match.

### B4. Tests
- Three players: player 0 Cultivate with `AssignFoundCards` pending, `LeavePlayer(2)`: same request, same found cards, no
  new search.
- The same during a 616.1 pause after one move: no second resolution; the remainder resumes.
- The leaver is the searcher: the spell leaves (800.4a), nothing staged.
- A legend-rule batch for the leaver goes to the next player (800.4h).
- Ablation `ClearAllOnLeave` re-creates the reviewer's repro.
