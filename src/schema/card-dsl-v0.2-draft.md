# Card DSL v0.2 — DRAFT proposal (not implemented, awaiting approval)

> Status: **proposal only**. No engine, schema, or test change in this batch
> implements any of it. Part B begins only after this draft is approved
> (possibly amended). When approved, v0.2 ships as a MINOR bump: every v0.1
> file keeps loading unchanged, and a 0.1 engine marks v0.2 cards unsupported
> naming the new node (forward-compatible by construction).

## 0. Design principles (carried over)

- **Named nodes only.** Every behavior is a schema node with typed params.
  Unknown/unimplemented nodes mark the card unsupported with a reason —
  never a crash, never a silent no-op.
- **Layers derived from nodes, never stated.** Each continuous node maps to
  exactly one CR 613.1 layer (table below); files do not carry a `layer`
  field, so a compiler cannot mislayer a card.
- **Timestamps engine-assigned.** Files never carry timestamps; the engine
  states them in events (resolution order), like every other Id/order.
- **Derived, not cached.** Post-layer characteristics are computed from
  state + log on read; `ExtraPower/ExtraToughness` (Phase 2) are retired.
- **One hook.** Replacement/prevention plug into the existing
  `EffectHooks.Propose` pre-event point; choices are logged decisions (616.1).

## 1. Continuous-effect nodes (new `static` values + durations)

v0.1 `static: pump` migrates to `modifyPT` (same shape, §6). All nodes take
`target` (team: `you`, `otherCreaturesYouControl`, `eachCreature`,
`enchantedCreature` — v0.2 adds only teams the engine can already enumerate)
and `duration` (one of §4). Layer is fixed per node:

| node | params | layer (CR 613.1) | example |
|---|---|---|---|
| `setController` | `player`: you/opponent | 2 — control-changing | Control Magic |
| `changeTypes` | add/remove `types`/`subtypes` lists | 4 — type-changing | Blood Moon (nonbasic → Mountain, plus ability removal §2) |
| `changeColors` | `colors` list | 5 — color-changing | Painter's Servant |
| `grantKeyword` | `keyword` | 6 — ability-adding | Levitation (flying) |
| `removeKeyword` | `keyword` | 6 — ability-removing | Humility (all abilities) |
| `definePT` | `power`, `toughness` (constants in v0.2) | 7a — characteristic-defining | */* deferred: functional CDA (`power = graveyard count`) needs an expression language — v0.3 |
| `setPT` | `power`, `toughness` | 7b — P/T-setting | Humility (1/1), Turn to Frog (3/1 — fixed in v0.2) |
| `modifyPT` | `power`, `toughness` deltas | 7c — P/T-modifying | Giant Growth (+3/+3), anthem (+1/+1) |
| `addCounters` (wired) | `kind: p1p1`, `count` | 7d — counters | Arcbound Ravager modular |

Interaction order inside a layer: **dependency first** (613.8: A depends on B
if applying B changes A's applicability/values — e.g. Humility vs Magus of
the Moon), otherwise **timestamp** (613.7); dependency loops fall back to
pure timestamp order (613.8b). Timestamps: continuous effects from
resolutions/ETB get the resolving event's Seq; simultaneous ETBs use APNAP
order. Proposed state (open question Q1): store active continuous effects as
a state list `ContinuousEffects[{id, sourceObjectId, node, params, timestamp,
duration, whileCond?}]`, appended by resolution/ETB events, removed by
leave-the-battlefield/duration-expiry events — all first-class log facts so
replay stays engine-free.

## 2. Replacement & prevention (new ability kind `replacement`)

```json
{ "kind": "replacement",
  "replaces": { "event": "draw | damage | dies | zoneChange | lifeGain | lifeLoss",
                "scope": "you | each | self", "fromZone": "battlefield?", "toZone": "graveyard?" },
  "instead": { "node": "skip | moveZone | preventDamage | draw | gainLife | ...", "...": "..." },
  "duration": "indefinite | untilEndOfTurn | whileSourceRemains | asLongAs",
  "while": { "condition": "controls", "permanent": "<id>" } }
```

- `instead.skip` drops the event (exile-instead-of-dying = `replaces:
  {event: dies}→ instead: {node: moveZone, toZone: exile}` — same `movedZone`
  hook as SBA/spell deaths, §7 edge).
- Prevention (`preventDamage`, CR 615) is a `replacement` with a shield:
  `{node: preventDamage, amount, target}`; partial shields track remaining
  amounts in state; "prevent the next N" consumes one shield per event.
- **616.1 choice:** when several replacements could apply to one event, the
  affected player (or controller) picks the order via a new decision request;
  the pick is a `DecisionLoggedEvent`. **Once per event:** each replacement
  id applies to a given event Seq at most once (engine-enforced; re-propose
  loops are rejected with a reason, never spin).
- `asLongAs` carries the same `while` clause shape as v0.1 `interveningIf`
  (`controls` + permanent id); `whileSourceRemains` ends when the source
  leaves the battlefield (leave event retires its effects — §7 edge).

## 3. Copy effects (CR 707)

| node | params | semantics |
|---|---|---|
| `copyPermanent` | `target: targetCreature`, `except` (keywords/types to drop), `plusCounters` (kind/count), `asThough` (extra P/T? no — layer-correct: exceptions apply at copy time, then counters at 7d) | ETB-as-copy (Clone): copiable values = printed name/types/colors/P-T/keywords + other copy effects (707.2); counters and 7b/7c/7d interact per layers (§7 edge) |
| `copySpell` | `target: targetSpell`, `newTargets` (choose|same) | put a copy on the stack (707.10); copy is not "cast" |

Copy events are first-class (`copied` fact stating source + copiable snapshot
+ exceptions) so replay never re-derives.

## 4. Durations (shared by §1–2)

`indefinite` | `untilEndOfTurn` (cleanup 514.2 expiry event) |
`whileSourceRemains` (source's battlefield exit retires it) |
`asLongAs` (+ `while` condition, checked like intervening-if at application).
Expiry/retirement are logged events, never silent state edits.

## 5. Example v0.2 cards (acceptance set; engine must render/describe them)

- **Humility** (`removeKeyword: all` 6 + `setPT: 1/1` 7b, indefinite) —
  layer conflict with anthem (7c) and Opalescence-style dependency.
- **Rest in Peace** (`replacement`: dies/zoneChange-to-graveyard →
  exile, `whileSourceRemains`).
- **Clone** (`copyPermanent` + `plusCounters` variant for the
  copy×counters×setPT edge).
- **Giant Growth** (`modifyPT` untilEndOfTurn), **Blood Moon**
  (`changeTypes` whileSourceRemains), **Fog Bank**-style prevention shield.

## 6. Migration (Phase-2 retirement, only after approval)

- `static: pump` (anthem) → `modifyPT {power:+1, toughness:+1,
  target: otherCreaturesYouControl, duration: indefinite}`. All 40 v0.1
  cards reload identically (golden test).
- Retire: `StaticAbilities` "anthem" + `GameObject.ExtraPower/ExtraToughness`
  + `EffectHooks.StaticPump/FullPower/FullToughness` mechanism (keep
  `HasKeyword` query shape; keywords become layer-6 grants).
- Event vocabulary: additive facts only (`continuousCreated/retired`,
  `replacementApplied`, `copied`, shield counters) — `EventSchema` stays v2
  unless a breaking change is unavoidable (then v3 + migration note).

## 7. Open questions for approval (do not assume)

- **Q1.** Active-effects list in state (proposed §1) vs recompute-from-log:
  list is replay-friendly (fold of facts) — OK, or recompute every read?
- **Q2.** `definePT` constants-only in v0.2 (functional CDA deferred to v0.3)?
- **Q3.** `changeTypes` removing abilities (Blood Moon's "lose all abilities")
  — model as `removeKeyword: all` bundled in the same effect, or separate node?
- **Q4.** Copy of spells with X / additional costs — v0.2 `copySpell` without
  X support (unsupported-with-reason), or include?
- **Q5.** 616.1 choice UI: new `ReplacementOrderRequest` decision (like
  trigger APNAP) — agreed?
- **Q6.** Acceptance set above + CR 613/614 worked examples as unit tests —
  any additions/removals before I lock the list?
