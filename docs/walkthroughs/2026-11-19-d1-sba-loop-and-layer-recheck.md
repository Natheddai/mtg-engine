# Walkthrough — D1: the SBA loop (INT-1) and the layer 2/4 applicability re-check (613.8a)

Ruling d6bfe2f §2. Docs only: **no code until this is approved.** Base: engine 0.3.4 (`618e283`, the copy commit).
Both items touch commit-path plumbing (the SBA pass in `AutoAdvance`, pause/resume, `LayerEntriesFor`), hence one walkthrough.
Questions for the reviewer are marked **Q**.

## Part A. The SBA loop (INT-1, `docs/cr/INTERPRETATIONS.md`)

### A1. Today
`AutoAdvance` runs `RunSbaOnce()` at the top of every iteration and `continue`s when it acted (Engine.cs `if (RunSbaOnce()) continue;`).
`RunSbaOnce` performs one action per call (the first applicable one in a fixed order) and returns true; the 704.5g branch calls
`MoveZone(id, Graveyard, …)`, which routes through the replacement engine. A creature with lethal damage and an applicable "dies → skip"
replacement is never moved, stays lethally damaged, and the next call picks the same creature again. The only bound is the
`guard++ < 5000` at the top, which **throws** `InvalidOperationException("AutoAdvance guard tripped")`. A replaced move logs a
`ReplacementAppliedEvent`; for an indefinite replacement no `GameState` field changes (`ApplyReplacementApplied` only touches
`ShieldRemaining` when `NewRemaining` is set), so I expect the state to be **unchanged** by the pass. Test 1 asserts this before the
detector is written (it is the premise of A3; if the log shows another state-changing event per pass, I stop and report).

### A2. What INT-1 requires
A replaced SBA counts as performed (704.3), so the check repeats. If the repeat can never end by itself and only mandatory actions
are involved, the game is a draw (104.4b, 733.4). A 616.1 order choice inside the loop is treated as mandatory (declared
approximation, DECISIONS 2026-11-19).

### A3. Detection: a state-repeat test, not a cap
A pass is a *fixed point* when it acted and the state after it equals the state before it. `GameSerialization.StatesEqual` already
decides state equality (it is the replay-equality comparator), so no new fingerprint is invented.

```
private GameState? _sbaMark;        // engine memory: State at the start of the last SBA pass that acted; null when none
// in AutoAdvance, replacing `if (RunSbaOnce()) continue;`:
var before = State;
if (RunSbaOnce())
{
    if (Paused()) { _sbaMark = before; return; }                 // a 616.1 pause: the pass completes at resume (A4)
    if (StatesEqual(before, State)) { EndAsDraw(...); return; }   // fixed point: the next pass would be identical
    _sbaMark = before; continue;
}
_sbaMark = null;                                                  // an SBA-free iteration: the loop (if any) is over
```
Two details decide correctness:
1. **The comparison is of the whole `GameState`** (objects, zones, damage, life, effects, queues), so any real progress (a zone
   change, life change, a shield count going down) is not a repeat. A bounded loop that makes progress (a finite shield) still
   terminates by itself; only a true fixed point is declared a draw.
2. **Period 1 is enough for INT-1.** One pass handles the first applicable object; if that object stays, the next pass picks the same
   object. Longer cycles need state to change and change back; the only way the engine can produce one is a replacement that
   re-enters the battlefield with a **new object id** (400.7), which is progress and not a repeat, and which also clears the damage that
   made it lethal. I will add the cap as the existing backstop (the 5000 guard stays, now a bug trap), not as the detector.

### A4. Where it sits in the pause/resume path
- **No pause (one replacement candidate, or none that need ordering):** the pass completes inside `RunSbaOnce`, so `before`/`State`
  compare directly. Detected on the first pass; the log shows one `ReplacementAppliedEvent` then the end of the game.
- **A 616.1 pause (two or more candidates, `ReplacementOrderRequest`):** `RunSbaOnce` returns after staging; `AutoAdvance` unwinds
  (`Pending is ReplacementOrderRequest` return at the top). The pass finishes on the resume path, which then calls
  `AutoAdvance` again. I do **not** touch the staging or the resume code (I18 stays: outcomes are computed fresh at resume). The
  detector instead compares at the **next** pass: `_sbaMark` (the state at the start of the pass that paused) against the state at the
  start of this pass. If the chosen order left the state unchanged, the second pass starts from the same state as the first, so
  `StatesEqual(_sbaMark, State)` at the top of the next `RunSbaOnce` call ends the game **before a second order request is asked**.
  So the player answers one request; if that answer reproduces the state, the game is a draw. If another order (the both-orders test)
  moves the creature, the state differs and no draw is declared.
  Implementation shape: the check moves to the top of the SBA step (`if (_sbaMark != null && StatesEqual(_sbaMark, State)) draw`),
  with `_sbaMark` set whenever a pass acted, and cleared by an SBA-free iteration. This form covers both the unpaused and the
  paused case with one check and no change to the resume code.
- **The `_sbaMark` memory is engine-local, like `_pendingReplacement`.** It is not state and not in the log. After
  `RebuildFromLog` there is no mark, so a rebuilt engine needs one more pass to re-establish it. Replay equality is unaffected
  (the draw is an explicit event in the log). **Q1:** is "a rebuilt engine continued mid-loop declares the draw one pass later" acceptable?
  The alternative is to put the mark in `GameState` (a field set by a new event per acting SBA pass), which would change every
  golden log that contains an SBA; I recommend against it.

### A5. The outcome
The game ends as a draw: `GameEndedEvent(Seq, Winner: null)` (the existing event; `Winner = null` is already "no winner"), preceded by
nothing new. 104.4b says the game is a draw when a loop of mandatory actions would repeat forever; with several players it is a
draw for the whole game (104.4b, 800.4 elimination does not apply: nobody lost). `Pending = null`, same teardown as a finished game
(`IsGameOver`). The `ReplacementAppliedEvent` of the repeated pass stays in the log, so a reader sees the cause. `ValidateState` and
replay equality hold: the draw is an event with no stated IDs. **Q2:** should the draw event carry a reason string (a new field is a
log-shape change)? I propose **no new field**; the cause is in the preceding `ReplacementAppliedEvent` and in the test.

### A6. Tests (each with ValidateState + replay equality)
1. Skip-dies + lethal damage, one replacement: the game ends as a draw, `Winner == null`, no exception, exactly one
   `ReplacementAppliedEvent` before `GameEndedEvent`.
2. Two candidates (skip + a second dies replacement), **both orders**: the order that leaves the creature in play ends the game after
   one `ReplacementOrderRequest` (no second request is asked); the order that moves it away (skip applied second never fires) leaves
   the game running and the creature gone.
3. Progress is not a repeat: a skip shield with a finite count (`ShieldRemaining` decreasing) ends the loop normally; no draw.
4. 3 players: the draw ends the whole game (no winner, nobody eliminated by it).
5. Ablation: with the `StatesEqual` check removed, test 1 hits the 5000 guard and throws (the pre-fix behaviour, recorded as the
   one-line failure).
6. Fuzz: the pool keeps avoiding the skip card; add no new fuzz vocabulary.

## Part B. Layer 2/4 applicability re-check (613.8a)

### B1. Today
`LayerEntriesFor(obj, layer, controller, types, …)` filters the layer's entries by `EntryAppliesTo(e, obj, controller, types)` **once**,
using the controller/types the caller passes (layer 2: the printed controller; layer 4: the printed types plus the already derived
controller), then orders the survivors by `DependencyOrder` (613.8). So an entry that depends on another is ordered after it, but
whether it applies is not evaluated against the characteristics the earlier entry produced.
- `DerivedController` then applies the ordered `setController` entries in sequence without re-checking.
- `DerivedTypes` re-checks `EntryAppliesTo` per entry against the **running** `types`, but only for entries that survived the
  up-front filter against the printed types.

### B2. The rule
613.8a: an effect is dependent on another if applying the other would change what the first applies to. 613.8 orders by
dependency and **then** each effect is applied to whatever it applies to at that point. Concretely (3 players): P1 controls a creature
C. Effect X (resolution, "P2 gains control of C", writes controller) and static Y from P0's permanent, "creatures you control" with
a controller-reading match, `setController` to P0 (reads controller). Y depends on X (it reads what X writes), so X applies first,
C is now P2's, and Y — which applies only to creatures *P0 controls* — no longer matches C. Today Y was admitted by the up-front
filter against C's printed controller and applies anyway. With 2 players the printed and the derived controller coincide often
enough to hide it; with 3+ players a third controller makes it observable (B2 finding).

### B3. The change (one helper, layers 2 and 4 only)
`LayerEntriesFor` keeps its signature but for `layer == 2 || layer == 4` stops pre-filtering on controller/types: it keeps the
filters that do not depend on the running characteristics (layer, `obj.Zone`, resolution-set membership, source on the battlefield)
and returns the **candidate** list ordered by `DependencyOrder`. The two appliers re-check `EntryAppliesTo` against the running
controller / types before applying each entry:
```
DerivedController:  foreach e in candidates(layer 2): if (!EntryAppliesTo(e, obj, c /*running*/, printedTypes, …)) continue; apply
DerivedTypes:       already re-checks; the candidate list now includes entries that only match after an earlier type change
```
The 4-argument `EntryAppliesTo(e, obj, state, cards)` (used by `IsSummoningSick`, 302.6) answers
"is this entry applied to the object" for layer 2 and 4 entries; I will make it a membership test of the entry in the list of
**actually applied** entries (`AppliedLayerEntries(obj, layer)`), so the 302.6 control-duration check sees the same answer as the
derivation. Layers 5+ are unchanged (they already read the fully derived values).

### B4. The caveat: inert candidates in a dependency cycle
Ordering runs over candidates, some of which turn out inert. An inert candidate can sit in a dependency cycle (613.8b) and force
the whole set to the timestamp fallback, where ordering only the applied entries would have kept a real dependency.
Layer 2 has one written and one read dimension (controller) and layer 4 one (creature-ness), so any cycle through an inert entry also
contains a direct edge between applying entries; the two cases I can construct differ only when an inert entry is the *only* link.
**Q3:** accept candidate-ordering plus a single re-check (simple, deterministic, one pass), or add the fixpoint — recompute the order
over the applied subset until the applied set is stable (monotone shrinking, ≤ n rounds)? I recommend the single re-check, and I will
state the residual in DECISIONS as a declared approximation if you agree.

### B5. Order gate and logs
`Test_A2_LayerEntriesFor_OrderUnchanged` folds the `LayerTests` and `CopyTests` engines. Their layer 2/4 entries come from one
source each or from entries whose match does not read what another writes, so the candidate list equals the old filtered list and the
digest should not move. I will run it first and report whether it moved; if it moves, the code stops there and I report it.
No event shape changes; no new state.

### B6. Tests (ValidateState + replay equality each)
1. The 3-player case above: Y does not apply to C after X; before the change it did (the test fails first).
2. Same cards, the opposite timestamp order of X and Y: the same result (dependency decides, not timestamp), **both orders**.
3. A type-changing pair (layer 4): Z makes a noncreature a creature, W is "creatures you control" with a type-reading match: W
   applies to the object only after Z; applied-set membership agrees with the derivation.
4. A dependency loop (613.8b): the timestamp fallback still applies (existing `DependencyOrder` unit tests stay green).
5. 302.6: a control effect that does not apply after the re-check does not make the permanent "sick" (the control-duration check
   reads the applied set).
6. Ablation: restore the up-front filter; tests 1, 3 and 5 fail (one-line failures).

## Invariants touched
- **I2 (immutable state).** `Test_Inv02` checks `GameState`/`PlayerState`/`GameObject` are *records*, which says nothing about
  immutability: B2 added `List<AbilityEffect>` fields (`ActivatedDef.Effects`, `AbilityRun.Effects`) and the loader's definitions
  carry `List<…>` throughout. These are definition data (built at load, never mutated) and engine memory (rides tails, never in
  `GameState`), but nothing pins that. Proposal: strengthen the test in D1 to walk every type reachable from `GameState`'s
  properties and fail on any `List<>`, `Dictionary<>`, `HashSet<>` or array field/property; `CopyEntry.ExceptKeywords/ExceptTypes`
  (`List<string>?`, part of state through `CopyEffects`) will fail it today, so they become `ImmutableArray<string>?` (a
  `CopiedEvent` JSON shape that stays a list of strings; golden logs unchanged), or I list them as an explicit, justified exception.
  **Q4:** convert, or allowlist?
- **I11 (rule logic in its module).** `Test_Inv11` checks that the methods *exist*. It does not check that the 613.8 ordering is the
  one used. Proposal: pin behaviour: (a) `DependencyOrder` is the only ordering of layer-2/4 entries (a test that reorders
  entries and asserts the derivation follows `DependencyOrder`, and that `LayerEntriesFor` has no second sort for those layers); (b)
  the SBA fixed-point check lives in `GameEngine` next to `RunSbaOnce`. Also `INVARIANTS.md` I11 says `RunOneSBA` while the code and
  the test use `RunSbaOnce`; I will correct the text in D1's docs commit (a name drift, no behaviour).
- **I16 (Seq strictly ascending), I18 (outcomes fresh at resume), I3 (no IDs in appliers):** untouched. The draw is the existing
  `GameEndedEvent`; the pause/resume code is not edited.

## Not in this walkthrough
Optional-action SBA loops (a loop that includes a player choice that is a real *option*, 104.4b exception), loops outside the SBA
pass (triggered-ability loops), and any layer other than 2 and 4. Copy-effect integration is done (0.3.4).

## Stop
After this commit I stop for review (ruling d6bfe2f §2). The scenario conversion (§3) is done while this waits.
