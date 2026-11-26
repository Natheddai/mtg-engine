# Walkthrough C — the replacement "enters" family + replacement scope through Selectors

Status: **proposal, no code** (ruling 7a205ad: "then the C walkthrough, and stop"). Base: engine 0.3.9 (58c2604), schema v0.10.
Touches `AppendReplaced`, `ReplacementEngine`/`ReplacementOrder`, pause/resume staging, a new decision type and I19, so it waits for go-ahead.
CR text below is paraphrased from my reading, **not re-fetched this session**; each rule marked † must be re-read from the primary text
before code (I will not code from the paraphrase).

## 0. What C covers, and what I propose to split off

Design §C (v06-design line 487): enters tapped (unless), enters with counters, "as this enters you may pay/reveal", synthesised self
entries, optional-cost decision, both-orders tests for the competing-effect scenarios R15–R19. Proposed split, in this order:

| Part | Content | Why separate |
|---|---|---|
| **C0** | Fix 122.2/400.7: counters survive a zone change (finding F1 below) | Pre-existing bug, its own commit; C1's counters build on it |
| **C1** | `entersBattlefield` event, `enterTapped`, `enterUntapped`, `enterWithCounters` (p1p1), `unless`, `affected` selector, synthesised self entries, card-level `entersTapped` lowered to a self entry, scope through Selectors | One commit-path change: the move arm |
| **C2** | `optionalCost` (pay N life / reveal a card matching a selector) and its decision type | New decision type + pause inside a replacement application |
| **C3** | Counter-amount modifiers on "counters would be put" (Hardened Scales / Doubling Season shape) | A new replaceable event (counter placement) for every source of counters, not just entry |

Ask A1: approve the split, or keep C as one slice.

## 1. Rules (CR)

- **614.1c / 614.1d** †: "[this] enters with …", "as [this] enters …", and "[this permanent] enters …"/"[objects] enter …" are replacement effects.
- **614.12** †: to decide which replacement effects apply to a permanent as it enters, look at the permanent *as it would exist on the battlefield*: replacement effects that already modified how it enters, its own static abilities, and continuous effects that already exist and would apply. Today `MoveZone` honours this only for the copy definition (Engine.cs:833).
- **614.15 / 616.1a / 616.1e** (settled in v06-design §0, ruling f9ee7a7): a permanent's own "enters tapped / with counters" is not a self-replacement; the affected object's controller orders it with the others.
- **616.1f** †: after one effect applies, repeat the check. An effect applied earlier can make another inapplicable or newly applicable.
- **614.5**: each replacement gets one opportunity per event (the existing `excluded` chain).
- **122.6** †: a permanent that enters with counters has them as it enters (not put on afterwards). **122.2** †: counters do not survive a zone change.
- **110.2** †: who controls the entering permanent (the player who put it there, unless the effect says otherwise). That is the controller "you" is evaluated against for entering objects.

## 2. Schema v0.11 (new version: these are additions, so I13 requires a cut)

Replacement (`$defs/replacementAbility`), additive only:
- `replaces.event` gains `"entersBattlefield"`.
- `replaces.affected`: a selector (`$defs/selector`), allowed only with `entersBattlefield`. For example, `{"of":"permanent","types":["Creature"],"controller":"opponent"}` for "creatures your opponents control enter tapped". `scope` stays required; for `entersBattlefield`, `self` means this object, and `you`/`each` combine with `affected`.
- `instead.node` gains `enterTapped`, `enterUntapped`, `enterWithCounters` (`kind:"p1p1"`, `amount` = an amount expression; only `fixed` in C1).
- `unless`: a `conditionV06`, allowed only on `entersBattlefield` replacements (the `unless` position already exists in `ConditionKinds`).
- C2 adds `optionalCost` (`{"cost":"payLife","n":2}` | `{"cost":"reveal","selector":…}`).

Card-level `entersTapped:true` keeps loading, lowered to a synthesised `self`/`enterTapped` entry (§4), so there is one path rather than two.
The manifest gains the nodes, the event, and the `unless` position (generated from the tables, I12).

## 3. Where battlefield entries happen today

| Path | Site | Routed through `AppendReplaced`? |
|---|---|---|
| land play, spell resolves (permanent), effect `moveZone → battlefield`, redirect to battlefield | `MoveZone` (Engine.cs:826) → `AppendReplaced` | yes |
| token creation | Engine.cs:1790, 3003 (`TokenCreatedEvent`) | **no**, a sink (I19) |

The tapped state is decided today by an OR of the caller's flag, `def.EntersTapped` and the copied def's `EntersTapped`, *before* the proposal is
built. C1 replaces the two def reads with replacement candidates. The caller's flag stays: "put onto the battlefield tapped" is part of the
instruction, not a replacement.

## 4. Design (C1)

**4.1 Candidates for a battlefield-entering `ObjectMovedZoneEvent`.** These are the union of:
- (a) active entries (`Active(state)`) with `ReplacesEvent == "entersBattlefield"` whose `scope`/`affected` match the hypothetical entered object (4.2) and whose `unless` does not hold (4.3);
- (b) **synthesised self entries** from the entering object's definition as it would exist: the copied definition when a `CopyIntent` is present, else its own (614.12, 707.9 via the existing Clone path). Its replacement abilities with `scope:"self"` and `entersBattlefield`, plus the lowered `entersTapped` flag.

  These entries are not in `state.Replacements`: the object is not on the battlefield yet, so no `ReplacementCreatedEvent` exists for them. **Ids:** deterministic negative ids `-(OldObjectId * 64 + abilityIndex + 1)`, with abilityIndex 63 reserved for the lowered flag. They are never stored and never collide with the positive ids that the creation events allocate. `ReplacementOrderRequest.CandidateReplacementIds` and `ReplacementAppliedEvent.ReplacementId` carry them. The applier must treat a negative id as "no stored entry to update". I have not yet checked that `ReplacementAppliedEvent`'s applier tolerates an unknown id; that is a step-1 check, and if it does not, C1 adds that branch with a test.

**4.2 Matching against the hypothetical object (614.12).** Build `S' = EventApplier.Apply(S, proposedMove)`, with the copy folded in if there is a `CopyIntent`. Appliers are pure and generate no ids, so this commits nothing. Then evaluate `affected` with the selector machinery on `S'`, using derived characteristics and the derived controller (I23). Three consequences:
- "creatures your opponents control" sees a land that an animation static would make a creature;
- "you" is the controller it **enters under**, not the stored controller of the card in hand or graveyard. This fixes finding F2;
- modifications already applied in this chain are part of `S'` (616.1f), because each step re-derives from the current proposal.

**4.3 `unless`.** This is evaluated on **S** (before the move), so the entering land never counts itself. The ruling for the specific families
(checklands "unless you control a Mountain or a Forest", fastlands "two or fewer other lands", Cinder Glade "two or more basic lands")
should come from the reviewer at level 2 (card rulings). Ask A3; this becomes an INT entry with a test.

**4.4 Applying.** Each node is a *modification* of the proposal, never an emission:
- `enterTapped` sets `NewObject.Tapped = true`;
- `enterUntapped` sets it false;
- `enterWithCounters` adds n to `NewObject.PlusOneCounters` in the move event itself (122.6). This migrates the Clone `postEnterCounters` path (a separate `CounterChangedEvent` after entry) into the same field. **Log bytes change** for `CopyPlusCounters` cards (one event fewer, counters on the move event).

**4.5 616.1 ordering.**
- With ≥2 candidates, the existing `ReplacementOrderRequest` path is used: chooser = the controller the object enters under (I23 path), and the outcome is recomputed fresh at resume (I18).
- No outcome shortcut: `enterTapped` vs `enterUntapped` do not commute (whichever applies last wins), so the choice is observable.
- Both-orders tests for every pair the reviewer's R15–R19 name.
- 616.1f re-check happens after each application through the existing loop.
- A zone redirect (e.g. a `moveZone` instead) that sends the object elsewhere drops the entry candidates for that proposal. A redirect *to* the battlefield makes them newly applicable.

**4.6 Tokens and I19.**
- "Creatures your opponents control enter tapped" must apply to tokens (a token enters the battlefield like any permanent; rule number not re-checked †). Today `TokenCreatedEvent` is a sink and never sees replacements.
- Proposal: route `TokenCreatedEvent` through a **restricted** candidate set: entry modifications only. Never `skip`, `moveZone`, emissions or any other instead node.
- Termination re-proof required by I19:
  - modification nodes never emit an event, so the instead-chain recursion that I19 protects is never entered;
  - each entry applies at most once per event (614.5 `excluded`), so a token creation commits after at most |candidates| applications, plus at most one 616.1 pause.
- I19's text changes from "never routes" to "routes only for entry modifications, which never emit". `Test_Inv19_*` gains a decoy: an emission node offered on a token proposal is rejected.
- Ask A2: go / no-go. The fallback is a declared approximation: tokens ignore entry replacements, recorded in DECISIONS, with loads reporting the gap.

**4.7 Scope through Selectors (HANDOFF: "replacement scope/instead matching (slice C)").**
- Existing `scope` words lower to selectors: `self` → `{self:true}`, `you` → `{controller:"you"}`, `each` → `{}`.
- `MatchesZone`, `ScopeDamage` and the draw/life arms call one `ScopeMatches(entry, affectedObjectOrPlayer, viewState)` that evaluates the selector.
- Behaviour is unchanged for existing words (pinned by the current replacement suite plus a lowering cross-check test that both paths agree on every corpus replacement).
- `affected` uses the same function.

## 5. Decision types, staging, invariants

- C1 adds no decision type (it reuses `ReplacementOrderRequest`). C2 adds `OptionalCostRequest(PlayerIndex, EntryId, Cost, Legal)`. That is a pause inside one application: the staged proposal is the pre-application one, and at resume the cost and modification are computed fresh (I18). Its own both-orders and ablation tests.
- Invariants touched: I18 (resume freshness), I19 (4.6), I23 (chooser and "you" via the derived controller, plus the hypothetical-state reads, which are new allowlist-free reads through `DerivedController`), I16 (one move event, counters folded in, so no new ordering).
- No new invariant is proposed. Optionally, I24 could state "entry modifications never emit", pinned by an IL/dispatch scan. Ask A4.

## 6. Tests and ablations (C1)

- One scenario per node × path (land play, spell, effect move, redirect, token, Clone of each), each with `ValidateState` + replay equality.
- Both-orders tests: `enterTapped` + `enterUntapped`; two `enterWithCounters`; opponent's "enter tapped" + own `enterUntapped`; and the reviewer's R15–R19 once relayed. Ask A5: relay R15–R19's text.
- `unless` true/false per INT entry.
- Ablations:
  - hypothetical view off (evaluate on S) → the animated-land case flips;
  - self entries off → taplands enter untapped;
  - fresh-at-resume off → the both-orders test fails;
  - token routing off → the token case flips.
- Fuzz: add one `entersBattlefield` other-scope card and one `enterWithCounters` self card on the separate E2 stream. Reach counters `enterMod` and `enterModPaused`, with floors.

## 7. Findings from preparing this (not fixed)

- **F1 (pre-existing, reachable): counters survive zone changes.** `MoveZone` (Engine.cs:840) and `RebuildProposed` (Engine.cs:289) copy `old.PlusOneCounters` into the new object. CR 122.2/400.7 say the new object has none. Verified with a scratch test (not committed): +1/+1 counter on a creature, then `t_blink` (moveZone → battlefield); the returned object has `PlusOneCounters = 1`. It is also visible through bounce + recast. Proposed fix: C0, its own commit, a test per path, and an ablation. Log bytes change for affected games.
- **F2: `scope:"you"` on a `zoneChange` replacement reads the old object's controller.** For a move *to* the battlefield that should be the controller it enters under. Folded into C1 §4.2 if approved; there is whether a corpus card exercises it is not checked.
- **F3: step-trigger `scope` is parsed and discarded.** Upkeep, end-step and draw triggers fire every step for every permanent regardless of scope. Also listed in the 0.3.9 report.
