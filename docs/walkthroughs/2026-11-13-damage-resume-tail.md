# Walkthrough — instead-emission tail run twice (fuzz findings 1–3)

Status: proposal. No code written. Stop for go-ahead. Base `126d9b1` (main), harness `slice-a/fuzz-examples` a005e55.

## 1. Repro and where the tail runs twice
Seeds 1, 330, 377, 439, 507, 985. P1 controls `pain_scholar` (replaces damage with "draw 2 instead", 614.1a). P0 casts `fireball` at it.
1. Fireball resolves. The resolve path builds `ResolveSpellTail(SpellObjectIdToMove=fireball)` (`dttail`, Engine.cs ~2554) and calls `DealEffectDamagePausable(..., dttail)`.
2. `AppendReplaced(DamageDealtEvent, out _, tail)`: one candidate, so the fast path (cands < 2). `ReplacementEngine.Apply` returns `Event = null` (damage replaced) and `Emission = draw 2`.
3. `RunEmission(emission, tail)` → `DrawN(..., tail)`. The two `CardDrawnEvent`s commit, then the draw loop runs the tail at its end: `RunTail(ResolveSpellTail)` → `MoveSpellToGraveyardOrCeasePausable` → `ObjectMovedZoneEvent` (fireball 165 → 168). `AppendReplaced` sets `tailConsumed = true` and returns.
4. Back in `DealEffectDamagePausable`: the `out _` discards `tailConsumed`. `dev == null`, and `ResolveSpellTail.RunOnSkip` is true (ReplacementOrder.cs:21), so line 575 does not return; `RunTail(tail, null)` runs the tail a **second** time → `MoveZone: object 165 missing (spell resolved)`.
Combat damage hides the same shape: its tails are null (`NoTail`), so a second run is a no-op.

## 2. Every discarded `tailConsumed` (Engine.cs)
| site | caller shape | verdict |
|---|---|---|
| :456 `ContinueDraws` (`out _`, tail passed `null`) | real tail rides `DrawListRemainder` and runs once at loop end | safe: emission gets `NoTail` |
| :554 `EmitDamagePausable` | all five combat call sites pass no tail (1735–1791) | safe **today**; latent if a tail-bearing combat caller appears |
| :572 `DealEffectDamagePausable` | callers 2554/2558 pass `dttail` | **BUG** (this finding); 2448/2569 pass no tail, safe |
| :585 `LoseLifeNPausable` | caller 2590 passes a tail | safe today: `insteadPairings` allows only `skip` for `lifeLoss`, so no emission; latent |
| :597 `GainLifeNPausable` | uses `tailConsumed` | correct (the model for the fix) |
| :750 `MoveZone` (`out _`) | zone moves never emit (comment at :800; `moveZone` only retargets destination) | safe |
`Effects.cs:541` and `Engine.cs:2376` are unrelated `out _` (zone parse, TryGetValue).

## 3. Resume shapes and the fix
Resume (`CommitReplacementResume`): with `outcome.Emission != null` it runs `ContinueRemainderInner(new InsteadEmissionRemainder(emission, staged.Tail, staged.Remainder))` and returns; the tail is consumed once through the emission. Move/Draw/Damage/Life all take that branch, so **the resume path is correct for all four shapes**; only the fast path (cands < 2) is wrong, in the damage and (latently) life-loss and combat callers.
Fix, in `GainLifeNPausable`'s style, applied to `EmitDamagePausable`, `DealEffectDamagePausable`, `LoseLifeNPausable`:
```
var dev = AppendReplaced(..., out bool tailConsumed, tail);
if (Paused()) return false;
if (dev != null && dev.Amount > 0) QueueDealsDamageTriggers(...);   // damage only; unchanged order
if (tailConsumed) return true;                                       // instead-emission already ran the tail
```
(Fixing the latent two is one-line each and keeps the four sites uniform.)

## 4. Findings 2 and 3
**2 (seeds 397, 745, 849, 765): engine bug, no code yet.** Proof (seed 397 at the failure): `attackers=[157,199] blockers=[] orders=[157:222/226] losers=1`. `ApplyPlayerGone` (Events.cs ~860–880) prunes `Attackers` and `Blockers` of the gone player's creatures (CR 800.4a: their objects leave the game; 506.4: a permanent that leaves the battlefield is removed from combat) but never touches `BlockerOrders`, so the order still names removed blockers/attackers. The damage code tolerates it (`LiveCombatant` filter, Engine.cs ~1724), so behaviour is unchanged today; `ValidateState` is right that the state is inconsistent. Proposed fix, in the applier (pure): after the pruning, `BlockerOrders.RemoveAll(o => attacker removed || any ordered id no longer a blocker of that attacker)`, matching `ApplyBlockerOrder`'s replace-whole-entry style. Note: the engine cites 509.2 for the order; I am not certain the current CR keeps damage-assignment order (changed in 2024), a docs question, not for this slice.
**3 (seed 600): not an engine bug; `ValidateState` is too strict.** `Queued trigger 3 cites missing event 4818`: the check is `TriggeringEventSeq >= eng.Log.Count`, treating Seq as a log index. At failure `Log.Count = 4802`, last Seq 4821, and an event with Seq 4818 **is** in the log. I16 requires only strictly ascending Seq by position, not contiguity; `AppendReplaced`'s fast path reserves `_seq++` even when the proposed event is replaced away (damage → draw), so gaps are legal. The event was never removed. Proposed fix: assert that the cited Seq exists in the log (set/binary search). This is a proof the rule was wrong, not a loosening.

## 5. Tests (all with `FuzzTests.ValidateState` + replay equality)
- Fast path: `pain_scholar` vs `fireball` (1 candidate) → spell leaves the stack once; exactly one graveyard move; ablation: revert the fix, test fails with the seed-1 message.
- 616.1 both orders: add a second damage replacement so two candidates pause; resume in each order; assert one tail run in both (this is the owed `DamageResume` end-to-end test).
- Life-loss and combat variants: structural test that each discarded-outcome site either consumes `tailConsumed` or is allowlisted (IL walk in the I19 style).
- Finding 2: a combat test where the defending player loses mid-damage with an ordered block; assert `BlockerOrders` empty; ablation reverts the prune.
- Finding 3: replay test with a replaced damage then a queued trigger (`seq != index`); passes under the corrected check, fails under the old one.
- Regression seeds: 1, 330, 377, 439, 507, 985 (finding 1), 397, 745, 849, 765 (finding 2), 600 (finding 3) run by name in the suite.

## 6. I18 / I19 impact
I18 (resume computed fresh): none, resume path unchanged. I19 (token sink): none; `RunEmission` and token routing untouched. I16: unchanged; the log keeps ascending Seq, only the checker's reading of it changes.

## 7. Existing test expectations
None expected to change: no existing test has a tail-bearing damage instead-emission (that gap is why this survived), and no test asserts `BlockerOrders` after a player leaves. I will grep and confirm when coding, and list any exception before changing it.
