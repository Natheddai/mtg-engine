# Walkthrough — retire damage-assignment order (combat damage assignment, CR 510.1c-d)

Status: proposal, docs only, **no code**. Base `5eda4da` (engine 0.2.19). Ruling: `rulings/2026-11-14-f9ee7a7.md` §3 item 5 (optional item of `v06-design`). Inputs: `scenarios-combat-reviewed.txt` (40 scenarios, C01-C40; the earlier brief said 35). Not part of v0.6.
Touches: combat damage emission, pause/resume staging (`StageCombat`), a decision type. All three are walkthrough-first areas, so nothing here is approved until the reviewer says go.

## 0. The rule (verified against CR 2026-06-19, the pinned text since 7850e26)

| Rule | Text (paraphrase unless quoted) |
|---|---|
| 509.2 | After blockers are declared, the active player receives priority. (The pre-2025 509.2 "damage assignment order" step is gone.) |
| 510.1 | The active player announces how each attacking creature assigns combat damage, then the defending player does the same for each blocking creature. Turn-based action, no stack. |
| 510.1a | Each attacking/blocking creature assigns damage equal to its power; zero or negative power assigns none. |
| 510.1b | An unblocked creature assigns its damage to what it is attacking. |
| **510.1c** | A blocked creature assigns its damage to its blockers; none remain ⇒ nothing; one remains ⇒ all to it; several ⇒ "divided as its controller chooses among them" (quote, ≤15 words). |
| 510.1d | Blocking creature, same logic over the creatures it blocks. |
| 510.1e | After a player assigns damage for all their creatures, the total assignment is checked for legality; if illegal, the game returns to the moment before that player began assigning. |
| 510.2 | All assigned combat damage is dealt simultaneously; turn-based, no spells or abilities between assignment and dealing. |
| 702.19b | Trample: lethal damage must be assigned to **each** blocker first; only excess may go to the player/planeswalker. Lethal counts damage already marked and damage assigned in the same step but **ignores effects that change the damage actually dealt**. The controller may assign less than lethal to blockers, but then can't assign to the player. |
| 702.19d | Trampler blocked, no blockers remain at assignment: all damage to the defending player. |
| 702.2c | Any nonzero deathtouch damage to a creature counts as lethal when checking for excess. |

The old rule (an announced order, lethal to the first before any to the next) is what the engine still models. The new rule imposes **no order**: any division among blockers is legal (C01-C03); trample only constrains the player share (C05-C07). `120.6` (definition of lethal) was not retrieved; I rely on 702.19b/702.2c as above and on the engine's existing `LethalNeeded`.

## 1. What the engine does today (code at `5eda4da`)

- `CombatState.BlockerOrders` (`Objects.cs:211`), `BlockerOrderEvent` (`Events.cs:161`, applier `:774`), `OrderBlockersRequest/Response` (`Decisions.cs:76,119`), `FirstAttackerNeedingOrder` (`Engine.cs:1585`), `SubmitOrderBlockers` (`:1601`), and the 509.2 step in `AutoAdvance` (`:2040-2053`) that asks the **attacking player** to order each multiply-blocked attacker's blockers before the damage step.
- Combat damage emission (`Engine.cs:~1717-1785`): per attacker, in order, `assign = min(remaining, LethalNeeded(blocker))`; "non-trample remainder goes to the last blocker"; trample surplus to the player. So the engine can only produce the *ordered-lethal-first* division. C02 (1 to Bears, 3 to Vanguard), C03 (4/0), C07 (trample, nothing to the player although 2 is lethal) are **not producible today**. C01/C05/C06/C09/C10 happen to match what ordered-lethal-first yields only for a lucky order.
- Staging for 616.1 pauses: `StageCombat(fss, attackerIds, ai, bi, remaining, blockersPhase, bj)`; resume re-enters at `(ai, bi)` with `remaining` carried. Damage itself goes through `EmitDamagePausable` → `AppendReplaced` (`DamageResume`).
- Blockers: `SubmitDeclareBlockers` rejects a blocker assigned twice (`Engine.cs:1548`): **each blocker blocks one attacker**. So 510.1d never needs a choice today (C21-C23 need a "can block additional creatures" ability the engine does not have; out, §7).
- Test/harness surface that mentions the old types: `FuzzTests.cs` (handler `:663`, ValidateState `:183`), `TestHelpers.cs` (4 sites), `CombatScenarioTests.cs` (`_4_MultiBlockOrderedTrample`, `:178,:368`), `CombatShieldTests.cs:165`, `CrossKindInsteadTests.cs:121,605,626,638`, `ReplacementOrderTests.cs:102`, `RuleTests_Keywords.cs:372`, `Phase1RevisionTests.cs:66,114,122` (a **golden log** containing `BlockerOrder atk=83 order=[87,92]` and `DecisionLogged OrderBlockersRequest->OrderBlockersResponse`).

## 2. Design

### 2.1 One decision type, asked only when there is a choice

```csharp
public sealed record AssignCombatDamageRequest(int RequestId, int PlayerIndex, int SourceId, int Power,
    ImmutableArray<DamageRecipient> Recipients, bool Trample, bool DeathtouchSource) : DecisionRequest(RequestId, PlayerIndex, "AssignCombatDamage");
public sealed record DamageRecipient(Target Target, int LethalNeeded);        // blocker (Permanent) or the defending player
public sealed record AssignCombatDamageResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Amounts) : DecisionResponse(...);   // parallel to Recipients
```
- **Asked when** the attacker (a) would deal damage this step (`DealsThisStep`, `Pow > 0`), (b) is blocked with at least one live blocker and has either ≥2 live blockers **or** trample (with one live blocker and no trample there is no choice, 510.1c: all damage to it). Otherwise the engine assigns by rule with no decision, so the common single-block path and every unblocked attacker are unchanged.
- **Addressee:** the attacking creature's controller (510.1c "its controller"). The engine today addresses `c.AttackingPlayer`; in a normal game they coincide. If a creature changes controller mid-combat the controller wins (rule text). Ask #2 below.
- `Recipients` lists live blockers in a fixed canonical order (blocker declaration order from `c.Blockers`) and, when `Trample`, the defending player last. The order is **display only**; nothing in legality depends on it (that is the point of retiring ordering).
- `LethalNeeded` is computed by the existing `LethalNeeded(blocker, deathtouch)` at request time (marked damage and deathtouch accounted, 702.19b/702.2c). It ignores replacement/prevention, as 702.19b says. Recipients with `LethalNeeded == 0` are shown as such.

### 2.2 Legality = one pure validator (I-new)

`CombatDamageRules.Validate(power, trample, recipients, amounts) -> Ok | Reason`, a static pure function (no `Engine` access), used by `SubmitDecision`, by the auto-assigner and by the fuzz handler:
1. `amounts.Length == recipients.Length`, all `>= 0`, `sum == power` (510.1a: it assigns damage equal to its power; excess "lost" is expressed by assigning it to a blocker, C04).
2. Non-trample: the player recipient is absent (all to blockers).
3. Trample: if `amount[player] > 0` then for **every** blocker `amount[b] >= LethalNeeded[b]` (702.19b). With **no** live blockers the request is not asked; all goes to the player (702.19d).
4. Nothing else. In particular **no order constraint** (C02, C03, C07 legal).

A response failing `Validate` is rejected with `SubmitResult.Fail(reason)` and `Pending` stays (510.1e's "return to before assigning" is modelled as "re-ask"). This is the whole behavioural change.

### 2.3 Where assignment lives in the flow (510.1 before 510.2)

CR: all assignments for all attackers are announced (510.1), **then** all damage is dealt simultaneously (510.2). Today emission interleaves per attacker. I keep emission per attacker (the engine's existing sequencing, `Seq` per damage event; simultaneity is expressed today by SBA running only after the step's emission) but move **all assignment choices before the first damage event of the step**:

1. At the damage step (first-strike or regular), before emitting anything, collect every attacker needing a choice (stable order: attacker ids ascending). For each, `Pending = AssignCombatDamageRequest` ... this repeats until none remain (same loop shape as the current 509.2 `needOrder` loop at `AutoAdvance:2040`, so no new control-flow shape).
2. Each accepted answer is logged as `CombatDamageAssignedEvent(AttackerId, Recipients, Amounts)` and applied to a new field `CombatState.Assignments : ImmutableArray<AssignedDamage>`. The decision is also in the log as `DecisionLogged` as for every decision, so replay can re-derive; the new event makes the **state** rebuildable without re-running the validator (I2).
3. Emission reads `Assignments` for attackers that have one; for attackers with no choice it computes the forced assignment (same code the validator uses). **The assignments are inputs (player choices), not replacement outcomes**, so I18 (paused outcomes computed fresh at resume) is not violated: resume re-reads the stored assignment, computes each `DamageDealt` proposal's replacement outcome fresh.
4. After the step's last damage event, `Assignments` is cleared by the existing step-advance applier (no new "clear" event: the field is empty whenever `Step` leaves a damage step; I add the assertion to `ValidateState`).

Why store in state and not keep it in `StageCombat`: a staged tuple holds an index, not a log-rebuildable choice; a replay that starts mid-step (golden logs, `AppendReplaced` resume tests) must see the choice. The cost is one new event and one state field.

### 2.4 Staging change (`StageCombat`)

`StageCombat(fss, attackerIds, ai, bi, remaining, blockersPhase, bj)` becomes `(fss, attackerIds, ai, ri, blockersPhase, bj)`: `ri` indexes into attacker `ai`'s stored recipients, the next one to emit. `remaining` disappears (amounts are explicit). This is a **pause/resume staging change**; I18 and I16 argue as follows:
- Every damage event for recipient `i` is emitted through `EmitDamagePausable` exactly as today, so the 616.1 pause path, `DamageResume`, `RebuildProposed` are untouched.
- The resume point is `(ai, ri)`; recipients before `ri` already have logged `DamageDealtEvent`s (log-order main event first, I16).
- A recipient whose amount is 0 emits nothing (no event for 0 damage, same as today's `assign > 0` guard).
- If a recipient left the battlefield between assignment and its turn (possible only through a replacement that moves it during the same step), its remaining amount is **lost**, as 510.2 treats assigned damage as dealt to what is assigned at that time and today's code `continue`s on missing objects (`!TryGetValue`).

### 2.5 Removed / retained

| item | proposal |
|---|---|
| `OrderBlockersRequest/Response`, 509.2 step, `FirstAttackerNeedingOrder`, `SubmitOrderBlockers` | **removed from the engine.** Keep the two types as `[Obsolete]` polymorphic registrations so an old log still *deserializes* (`DecisionLoggedEvent` carries them); the engine never emits them. |
| `BlockerOrderEvent`, `ApplyBlockerOrder` | kept as an inert applier (no-op) for old logs, never emitted. The state field `BlockerOrders` is **removed**; old-log replay of that event leaves state unchanged. Replaying an old log *through the new engine* will **not** reproduce its damage (the engine now asks different questions); that is a documented break, not a silent one: ask #1. |
| `Combat.BlockerOrders` prune in player loss (`Events.cs:883-889`) | replaced by clearing recipients for a player who left in the same function (assignments only exist inside a step, so only matters for a mid-step loss: a test, §5). |
| ValidateState `BlockerOrders` checks | replaced by `Assignments` checks: attacker in combat, recipients ⊆ live blockers ∪ {defender}, `sum == power at assignment`, outside damage steps empty. |

The fuzz handler for `OrderBlockersRequest` becomes a handler for `AssignCombatDamageRequest` that draws a **random legal** division (see §4), never a permutation.

## 3. Commit-path / rule arguments

- **Does this touch `AppendReplaced`, `ReplacementEngine`, 616.1?** No. Damage proposals go through `EmitDamagePausable` as today. What changes is *which amounts are proposed and in what sequence*, plus the resume index. A both-orders test stays required (project rule for any 616.1-relevant change): two damage-replacement effects on one blocker that receives a *chosen* (non-lethal-first) share, run in both orders, with the pause occurring between two recipients of the same attacker, then resume continues with the next recipient of the stored assignment.
- **New instead-chain / pause shapes?** None. The staging tuple changes (§2.4); the shape (pause between damage events of one assignment, resume re-enters) is the existing one.
- **I18:** argued in §2.3 step 3.
- **I16:** the new `CombatDamageAssignedEvent` is appended before any `DamageDealtEvent` of the step, on a path that is not `AppendReplaced`; `Log[i].Seq` ascending is preserved by `Append`.
- **I6 (pre-event hook coverage):** assignment is not a hooked kind; the walker allow-list gains one named line for the new event.
- **I1:** no entropy: the auto-assigner and the fuzz handler draw from the engine/test RNG state, not ambient sources.
- **Decision protocol:** `DecisionRequest` is closed-polymorphic: register `AssignCombatDamageRequest/Response` with `JsonDerivedType`; the fuzz harness gets the handler (otherwise fuzz stalls, as with `ChooseCopyTargetsRequest`).

## 4. Fuzz and auto-assign

- `CombatDamageRules.AutoAssign(power, trample, recipients)` = lethal-first in listed order, remainder to the player (trample) or the last blocker: exactly today's behaviour. Test helpers (`TestHelpers.AutoOrderBlockers` sites) call it, so most existing scenario tests keep their outcomes with a one-line helper swap.
- Fuzz handler: pick a uniformly random composition of `power` over legal recipients: choose how many to give the player (0 if any blocker is below lethal, else any), then split the rest with `rng` (stars-and-bars). The 1000-game fuzz therefore exercises non-lethal-first shares, which today are unreachable.

## 5. Tests (what the slice would add; each calls `ValidateState` and asserts replay-from-log equality)

C-numbers are `scenarios-combat-reviewed.txt`. "New" = unreachable today; "Reg" = reachable today, now covered by the new path; "Out" = see §7.

| scenario | assert | class |
|---|---|---|
| C01 4 divided 2/2 over Bears (2/2), Vanguard (2/1) | both die; attacker takes 4 | Reg |
| **C02** 1 to Bears, 3 to Vanguard | Bears survives with 1 marked; Vanguard dies; P2 takes 0 | **New** |
| **C03** 4 to Bears, 0 to Vanguard | Vanguard lives with 0 marked; no `DamageDealtEvent` for 0 | **New** |
| C04 excess to a lone blocker, no trample | no choice asked; P2 stays 20 | Reg |
| C05 trample 6 vs one 2/2 | choice asked (trample); 2+4 legal, 1+5 **illegal** (<lethal to blocker, player share >0) | **New** (the illegal half) |
| C06 trample 6 vs 2/2 and 3/3 | 2+3+1 legal; 2+2+2 illegal; 3+3+0 legal | New (illegal cases) |
| **C07** trample, assign 3+3+0 to player | legal; both die; P2 stays 20 | **New** |
| C08 trample vs 0/1 indestructible | 1 lethal (702.19b ignores indestructible); 1+5 legal; Myr survives | Reg |
| C09 deathtouch non-trample, 1+1 over two blockers | both die | New (1+1 split) |
| C10 deathtouch + trample 6, 1+1+4 | both die; P2 to 16 | New |
| C17-C20 blocker removed/bounced before damage | choice set shrinks to live blockers; 0 live ⇒ none asked (non-trample deals 0; trample all to player, 702.19d) | Reg |
| C36 trample 11 vs 2/2 | 2 lethal, 9 to player | Reg |
| C24 blocker trample does nothing | 702.19a; no player recipient for a blocker's damage | Reg |
| C29-C35, C37-C40 (lifelink, commander, SBA, indestructible, marked damage) | unaffected by assignment choice; run as regression | Reg |
| first strike + regular step on one double-strike attacker (new, not in the file) | assignment re-asked in the second step; `LethalNeeded` includes first-step damage | New |
| player loses mid-step (existing `PlayerLossPrunesBlockerOrders` analogue) | no stale `Assignments` | New |
| 616.1 both-orders: two replacements on a blocker with a chosen non-lethal share, pause between recipients, resume | identical final state in both orders; replay equal | New |

Ablations (one per rule claimed load-bearing, each a named test that must fail when the rule is removed):
1. drop the "player share > 0 ⇒ every blocker ≥ lethal" check ⇒ C05's illegal split is accepted ⇒ FAIL.
2. restore an order constraint (lethal-first) in `Validate` ⇒ C02/C03/C07 rejected ⇒ FAIL.
3. drop `sum == power` ⇒ an under-assignment is accepted and damage is silently lost ⇒ FAIL.
4. skip `Assignments` clearing ⇒ `ValidateState` assertion fires in the next step ⇒ FAIL.
5. emit before all choices are collected (interleave) ⇒ a test with two multiply-blocked attackers where the second answer depends on marked damage from the first's emission shows a different `LethalNeeded` ⇒ FAIL. (This one pins §2.3's "all choices before the first damage".)

## 6. Slice shape, version, contract

- One slice, engine **0.2.20** (behaviour + decision protocol change; DSL v0.5 untouched; `capabilities.json` expected unchanged, so the contract diff is the engine string only). A decision-protocol change is outside the manifest; the CHANGELOG entry must say so, and `COMPILER_README` needs no edit (the compiler does not consume decisions). Say "protocol break" in the entry.
- Invariant proposed: **I22** (next free number after I21 proposed in v0.6; if v0.6 slices land first the numbers shift): "combat damage is only emitted from a validated assignment; `CombatDamageRules.Validate` is the single legality predicate". Pinned by a test that walks IL to forbid direct `DamageDealtEvent` construction outside `EmitDamagePausable`'s callers, plus ablations 1-3.
- Order of work inside the slice: (1) `CombatDamageRules` + table tests (pure, no engine); (2) decision types + event + state field + ValidateState; (3) emission/staging rewrite; (4) remove the 509.2 step and old code; (5) update the 12 call sites listed in §1 and the golden log. Each is one commit; both-orders test and ablations land with (3).

## 7. Out of scope

- **Blocker damage choice (510.1d)** for a blocker blocking several attackers (C21-C23): the engine has no ability letting a blocker block more than one attacker. The request type is reusable (`SourceId`, recipients = attackers) when that ability exists; not built now.
- **Trample over planeswalkers (702.19c/e/f)** and attacking battles: the engine's attackers target players only.
- **Protection** (C13, C28), **Deflecting Palm** (C27), **Fog/prevention spells** (C25-C26): not about assignment; run as regression only if the engine already supports them (I did not audit which of C11-C40 already have tests; the table marks only the assignment-relevant ones).
- **Assignment modifiers** ("assigns combat damage equal to toughness", "as though it weren't blocked"): not representable in the DSL today.
- **Defending-player simultaneity across multiple attackers' choices in multiplayer APNAP** beyond "ask in attacker-id order": the CR text I retrieved says the active player announces for all attackers, then the defending player for all blockers (510.1); a creature controlled by a non-active player attacking is not modelled.

## 8. Uncertainties and asks

Uncertain, stated plainly:
- **510.1e "return to before assigning"** modelled as re-ask; the exact reversal semantics for multiple attackers (does the whole player's set restart?) I read as per-player, but the text I retrieved was a summary.
- **120.6** (lethal damage definition) not retrieved; relying on 702.19b/702.2c/engine `LethalNeeded`.
- The scenario file count is 40, not the 35 the earlier brief said.

Asks:
1. Old logs: is it acceptable that logs containing `BlockerOrderEvent`/`OrderBlockers*` still deserialize but do not replay damage through the new engine (documented break)? Or must they replay (then the old rule must live behind a version flag, which I recommend against)?
2. Addressee: the attacking creature's *controller*, not `AttackingPlayer`. Confirm.
3. Is "assignments stored in state via `CombatDamageAssignedEvent`" (§2.3) acceptable, versus carrying the choice only in the staged tuple (smaller, but a mid-step replay cannot rebuild it)?
4. Version name 0.2.20 vs 0.3.0 for a protocol break.
5. Should combat-damage legality get its own invariant (I22), or be a `CombatDamageRules` test only?
