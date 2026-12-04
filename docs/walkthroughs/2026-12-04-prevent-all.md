# Walkthrough — Frodo's "During your turn, prevent all damage that would be dealt to Frodo" (ruling 348cdd9, item 5)

Status: **design only, no code.** For review before the slice that builds it. Engine 0.3.30 / schema v0.23.

**In plain terms:** Frodo can't be hurt during your turn. The engine already has a "damage shield" that soaks up a set
amount and then goes away. Frodo needs a different kind: one that soaks up *everything*, never runs out, and only works
on your turn. This plan says where each piece lives so later cards ("as long as it's your turn…", "during an opponent's
turn…") reuse it instead of getting their own code.
- **The shield:** the same `damage → preventDamage` replacement the engine has, plus an "all" amount that never wears out.
- **"During your turn":** a gate on the replacement, checked fresh each time damage would happen. It is the same condition
  the engine already uses for "activate only during your turn", not a new one.
- **Nothing else changes:** damage that is prevented doesn't happen, so no "is dealt damage" triggers, no lifelink.

## 1. Replacement-style prevention, or a static?

**A replacement-style prevention, the existing `preventDamage` instead node on a `damage` replacement.** Reasons:
- 615.1a: an effect that says "prevent" is a prevention effect, and 615.1 says it works like a replacement effect (it
  watches for a damage event that *would* happen). It is not a characteristic, so it has no place in the layer pass
  (`LayerOf`/`DependencyOrder`, I11); statics in this engine are layer entries.
- It comes from a static ability (611.3), so it is not locked in (611.3a) and lasts exactly as long as Frodo is on the
  battlefield (611.3b). That is what `whileSourceRemains` already means: `DetectReplacementEntry` creates the entry on
  entry and it is retired when the source leaves.
- Scope is the source itself: `target: self` already exists (`MatchesDamageTarget`, "self" = `!playerHit &&
  RecipientObjectId == SourceObjectId`). Frodo needs no new target word.

Card shape (draft, to be fixed by the ruling):
`{"kind":"replacement","replaces":{"event":"damage","scope":"each"},"instead":{"node":"preventDamage","amount":"all","target":"self"},"duration":"asLongAs","while":{"condition":"turn","whose":"you"}}`.
The turn gate is §2. `scope: each` is "from any source" (Frodo is hurt by anyone's creatures and spells).

What is **new** for the node: `amount` accepts the word `"all"` (today it is a positive integer). A shield today is a
finite counter (`ShieldRemaining`; an exhausted shield retires). "All" is represented as a flag on the entry
(`PreventAll`), not as a big number, so the retirement logic can never fire for it and the log never shows a fake count.

## 2. Where does "during your turn" live?

**On the replacement's gate, evaluated by the one condition evaluator, read at the time the event would happen.** Today:
- `GateHolds` (Effects.cs) is the only replacement gate. It handles `asLongAs` with two kinds (`controls`,
  `controlsCommander`), and `EffectHooks.ReplacementHolds` reads live state each time (I10: nothing cached in the entry).
- The condition `turn` (`whose: you|opponent`) already exists, but only for `activateIf` and `interveningIf`.

Proposal: no new condition kind and no new duration. (a) Allow `turn` in the replacement's `while` position (a new
position name in the conditions table, `replacementGate`). (b) Make `GateHolds` call the shared condition evaluator for
every kind instead of its two hard-coded cases, so a gate is "any condition the table allows in this position". (c) `whose:
you` means *the active player is the source's derived controller* (I23, read through `Ctl`, never the stored owner or
controller), evaluated against the state the replacement pass sees. Control changes mid-turn therefore change the answer
at once: if an opponent steals Frodo on your turn, it is no longer "your turn" for Frodo's new controller.

This generalizes the way the ruling asks. Any replacement with a turn condition ("if you would draw on an opponent's
turn…") uses the same `while`. Statics are **not built** here; the layer pass would call the same evaluator for "as long as
it's your turn" statics (one more position, `staticGate`), recorded as an open item rather than done now.

## 3. What does 615.6 mean here?

615.6: if damage that would be dealt is prevented, it never happens; a modified event may occur instead. For
prevent-all with nothing instead:
- **Never happens** = no marked damage, no "deals damage" / "is dealt damage" triggers (Vrondiss's enrage and watchers
  alike), no lifelink gain, no deathtouch kill. Today a fully prevented damage event is still *committed* with `Amount` 0
  and every consumer gates on `Amount > 0` (`Engine.cs`, `QueueDealsDamageTriggers`; `LifeGained` is reduced with the
  remainder). That behavior is kept: the committed zero-amount event plus the `ReplacementApplication` record is how the
  log states the fact (I3, I8). Tests pin each consumer (below), including deathtouch (704.5h), which I have not yet
  confirmed reads the amount and will test first.
- **A modified event may occur instead** matters only when the entry also has an instead (e.g. "prevent it and gain that
  much life"). That is the existing cross-kind path and is untouched; an instruction that can't be carried out is ignored
  (the 615.6 / 614.6 sentence).
- **Not built:** 615.12 "damage can't be prevented" (no such flag exists; prevent-all would need to skip, and the
  both-orders test must come with it). I will not claim it.

## 4. Modules that change (I11) and version impact

| Module | Change |
|---|---|
| `Effects.cs` (`ReplacementEngine`: `TryApplyOne`, `GateHolds`, matching) | `PreventAll` mode in the preventDamage arm (no count, never `exhausted`, `prevented = dd.Amount`); `GateHolds` delegates to the shared condition evaluator. |
| `Objects.cs` / `Events.cs` | `ReplacementEntry.PreventAll` and the gate fields; `ReplacementCreatedEvent` carries them **null-omitted/default-omitted** so old logs keep their bytes (as with `Sides` in 0.3.30). |
| `Engine.cs` (`DetectReplacementEntry`) | Copies the gate and `PreventAll` onto the entry at entry to the battlefield. No new trigger path. |
| `Dsl.cs`, `DslV06.cs`, `DslV06Tables.cs` | `amount: "all"`; condition `turn` allowed in position `replacementGate`; manifest keys derived from the tables (I12). |
| Schema | **v0.24, minor** (`+ "all"` for amount, `+ turn` in `while`); schema-diff and `COMPILER_README.md` section. |
| Not touched | layers (`LayerOf`), SBA, `AppendReplaced` ordering code, copy effects, decisions, pause/resume staging. |

Per the project rules this slice touches `ReplacementEngine`/`AppendReplaced`, so **it needs this walkthrough approved
before code**. Version impact: pre-0.24 files keep every verdict and cause (`amount: "all"` and a `turn` gate are
Vocabulary/Constraint rejections in older files, the same pattern as 0.23). Engine 0.3.31.

## 5. Magic scenarios

1. **Frodo, your turn.** You control Frodo, 2/2. On your turn an opponent's Shock targets it. 2 damage would be dealt;
   the entry prevents all of it. Frodo stays undamaged, no enrage-type trigger fires, the shield is still there.
2. **Frodo, their turn.** On the opponent's turn the gate is false, so the entry does not apply and the same Shock kills
   Frodo. (A both-turns test with the same board.)
3. **Lifelink and prevent-all.** A lifelink creature attacks into Frodo on your turn (when it is blocked by Frodo): the
   damage is prevented, and the attacker's controller gains **no** life (615.6; the log shows a zero-amount event).

## 6. Tests and ablations (all in the slice)

- Replay equality and `FuzzTests.ValidateState` on every new scenario; both-orders tests (616.1) with a second prevention
  and with a gain-life instead on the same event (affected object's controller chooses).
- Turn flips mid-game: your turn prevents, theirs doesn't; control change mid-turn flips the gate; Frodo leaves play and the
  entry disappears.
- No trigger/lifelink/deathtouch on prevented damage. Never exhausted: ten damage events in one turn, all prevented.
- Ablations: `GateIgnoresTurn` (prevents on both turns), `ExhaustsLikeShield` (retires after the first event),
  `WhoseOpponent` (inverted). Each must fail its test.
- Fuzz: a Frodo-style card only in a fenced seed class if the other 875+ game logs keep their bytes; the digest stated
  before pushing.

## 7. Questions for the reviewer

1. **Finite static prevention (615.10).** A static "prevent 1 of that damage" applies separately to every event; today any
   finite `preventDamage` is consumed like a spell's shield (O-11). I would leave existing cards alone (their
   behavior is pinned in many tests) and only give `all` the non-depleting behavior. Do you want 615.10 for finite static
   amounts handled in the same slice, or as a separate one? (It changes the behavior of `asLongAs`/`whileSourceRemains` cards.)
2. **Statics gate.** Build the shared gate for statics now, or only for replacements (my recommendation)?
3. **615.12 "can't be prevented"** stays out of this slice unless you say otherwise.
