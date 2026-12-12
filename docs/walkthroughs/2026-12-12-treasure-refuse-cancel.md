# Walkthrough — Treasure pays while casting, unpayable casts are refused, a cast can be cancelled (0.3.40, PlayerApi 1.4.0)

Status: **design only, no code.** For the walkthrough review the ruling asks for (T2). Ruling
`ENGINE-2026-12-12-d4d8d32-treasure-cancel` (committed verbatim in `rulings/`). Branch from `main` `412767f` (0.3.39, PlayerApi
1.3.0, schema v0.27). CR text from `docs/cr/MagicCompRules_20261106.txt`. Line numbers are at `412767f`.

**In plain terms:** a Treasure (or anything that makes mana by tapping and/or sacrificing itself) will count toward what you can
afford and be offered while you pay, with lands always used first so a Treasure is only spent when needed. The engine will refuse
to start a cast or ability nothing can pay for, with a message saying why. Every step of casting or activating gets a cancel that
puts you back at priority with nothing changed. Three points need the reviewer's choice (§9).

Verified = read in the code or CR at `412767f`; Suspected = expected, checked in the build.

## 1. What is there now (Verified)

- `EngineAffordable.cs:98` (`PlanSources`) skips any mana ability whose costs are not exactly {T}: `!k.Tap || … ||
  k.SacrificeSelf …`. A Treasure's ability (`Dsl.cs:2155`, 111.10a: costs `tap` + `sacrifice self`, one `addMana` with five
  colours) is therefore in no plan, no `Affordable` and no `ManaSourcesRequest` (`EngineManaPayment.PaymentSources` reuses it).
- `Engine.cs:2081` `BeginCast` checks the zone, support, timing and that a target exists, never cost. `RequestManaPayment`
  (:2206) asks a `ManaPaymentRequest` even when `SourcesRequest` returns null (no choice pays); `SubmitMana` (:2221) then rejects
  every answer and nothing offers a way out.
- Activations: `WhyCannotActivate(withSources: true)` (`EngineActivated.cs:140`, F3) refuses an untargeted non-mana activation
  that the pool plus sources can't pay; `BeginActivation` (:239) refuses a targeted one with no affordable target (D68 (2)),
  because `AbilityTargetOptions` lists only affordable targets. Neither message says what the player can make.
- Staging (D68): a cast lives in `_cast` (`PendingCast`), an activation in `_activation` (`PendingActivation`); nothing is
  appended until the commit. The commit appends the staged sources first (`AppendManaSources`, `EngineManaPayment.cs:119`,
  called at `Engine.cs:2241` and `EngineActivated.cs:395`); it is **not pausable**, which is fine today because tapping is not
  a zone change.
- The only staging requests are those of `BeginCast`/`SubmitTargets`/`RequestManaPayment` (cast) and `ContinueActivationChoices`
  (activation). `ManaChoiceRequest` (`EngineActivated.cs:591–635`) is asked only after `CommitActivation`, while the mana ability
  resolves (605.3b), and `OptionalEffectRequest` only during resolution; neither is asked while anything is staged.

## 2. Which sources are planned, and in what order (ruling items 1–3)

**The set.** `PlanSources` accepts an offered mana ability (605.1a) when:
- its costs are **{T} and/or sacrifice this object, at least one of them**, and nothing else (no untap, discard, life, counters);
- its total mana cost is zero after modifiers (`TotalAbilityCost`), its effects all add mana (not optional, no "if you do"), at
  most one colour choice, no restricted or listed mana (D72), commander identity and `CouldProduce` as today.

So a Treasure and Lotus Petal ({T}, sacrifice) and a sacrifice-only source such as an Eldrazi Spawn token (no {T}: 302.6 doesn't
apply; the offer's own legality, `WhyCannotActivate`, already decides) are planned. Chromatic Star (a mana cost), anything with
two colour choices, and restricted mana stay "make it first" (rest of R-7). Each object is one source used at most once: a
{T} source because it taps, a sacrificing one because it leaves.

**The order (item 2).** Today: single-colour sources first, then the rest, ascending object id. New: **sources that don't
sacrifice, then sources that do**; within each group today's order. The leave-out pass already walks from the last source back
to the first, so it drops sacrificing sources first; nothing else in `PlanFor` changes. Result: no plan or suggestion ever
sacrifices when tapping alone pays. `PLAYER_API.md` §4 gets the new first sort key.

**Sacrifices (item 3).** `ManaSourceOption` and `ManaStep` gain `Sacrifices` (bool). To keep log bytes (requests are logged
inside `DecisionLoggedEvent`), it is a `[JsonIgnore]` init property, as `Payable`/`Sentence` are (D74): logs and golden logs
don't move. It is part of record equality, which both the staging check (`CheckSourcesAnswer`) and `StagedSourcesLive` compute
the same way.

**The user's case worked through** (Frodo deck: an untapped Plains, a Treasure from Gold Pan, Dúnedain Blade {1}{W}, pool empty):
1. Sources in order: Plains (no sacrifice, single colour W), Treasure (sacrifices; variants W, U, B, R, G).
2. Leave-out pass from the back: without the Treasure the Plains makes one mana for a two-mana cost, keep it; without the Plains
   the Treasure alone makes one, keep it.
3. Variants in order: Plains W; Treasure's first colour that still pays: W (pays the generic).
4. `ManaPlan` = [tap Plains, sacrifice Treasure for W (`Sacrifices = true`)]; `Affordable = true`, `Payable = false`. Casting asks
   `ManaSourcesRequest` with options [Plains W, Treasure W, U, B, R, G] and `Suggested` = [0, 1].
Lightning Greaves {2}: the same, the Treasure's W paying generic. Steelshaper's Gift {W} with the Plains tapped: the only
source is the Treasure, plan [Treasure W]. Two Plains and a Treasure for the Blade: leave-out drops the Treasure (two Plains
pay), plan [Plains, Plains], the Treasure is kept.

## 3. Committing a sacrificing source (item 4)

601.2g before 601.2h: each chosen source is activated as a mana ability (605.3b) before the cost is paid, through the source's
own activation path, with **no new event type** (I3–I5). Per source, in option order:
- {T}-only source: exactly today's events (`ObjectTappedEvent` + `ManaAddedEvent`; an activated one logs
  `ManaAbilityActivatedEvent` first). Unchanged bytes.
- Sacrificing source: `ManaAbilityActivatedEvent`, `ObjectTappedEvent` if it has {T}, then the sacrifice as the cost it is:
  `MoveZone(id, Graveyard, null, "sacrificed (cost)")`, the same routed move `RunActivationSteps` makes for a Treasure at priority
  (701.21a; through the pre-event hook, I6), then its `ManaAddedEvent`s. The token then ceases at the next SBA check (704.5d,
  111.7) as today.

**The sacrifice can pause** (616.1: two replacements that both apply to the move, or an optional one). Today's commit can't.
Design: the commit becomes a chain of `ReplacementTail`s (engine memory, like `CastTail` and `PlayLandTail`), so a pause resumes
exactly where it stopped:
- `StagedSourceTail(Player, Option, Effects, Rest, Then)`: the sacrifice's move carries it. When it runs (inside `MoveZone` on the
  fast path, at resume after a pause) it appends this source's mana, then commits `Rest` the same way, then runs `Then`.
  The mana is computed when the tail runs, from the ability's effect list captured at commit (as `AbilityRun` captures
  `Effects`) and the staged colour in `Option.Choice` (I18: read fresh at resume; for a planned source it is fixed data).
- Cast: `Then` = `CastPayTail(Player, HandCardId, DefinitionId, Targets, the allocation answer)`: pays the locked total from the
  live pool with the stored answer (`ManaPoolSetEvent`, riders read from it), then the existing `MoveZone` to the stack with
  `CastTail`. `SubmitMana` still validates the answer against the projected pool before appending anything, so a bad answer is
  rejected with nothing changed; an unpayable pool at the tail is an engine bug and throws (as `RunActivationSteps` does).
- Activation: `Then` = `ActivationPayTail(...)`: the mana payment, then {T}/{Q}/counters, then `RunActivationSteps` as today
  (its `ActivationRemainder` keeps handling pauses in the later routed costs).
One path for every source: {T}-only sources never pause, so for them the chain appends exactly today's events in today's order.

**Triggers.** "Whenever an artifact you control is put into a graveyard" triggers on the sacrifice and is queued in state (I7);
it is put on the stack only when a player would next receive priority (603.3), i.e. after `CastTail` has cast the spell: above
it. A cancelled cast commits nothing, so nothing triggers (acceptance test 4).

**Not offered twice.** A source the same action already uses for another cost is not offered. Today the only such costs that
use a battlefield object are an activation's own {T}, {Q} and "sacrifice this" (`PaymentExclude`, `EngineManaPayment.cs:48`);
discard uses the hand. Spells have no sacrifice additional cost in the DSL (Suspected; the build confirms by grep and says so).

**Leave.** `RecheckPaymentAfterLeave` already re-asks from live state when a staged or offered source leaves; sacrificing
sources go through the same check unchanged.

## 4. Refusing what can't be paid (item 5; 601.2h, 734.1, I15)

**Where.** At the start, with nothing staged and the `PriorityActionRequest` still pending (a rejection, I15):
- `BeginCast` (hand, exile permission, command zone with tax, Adventure): after the timing and target checks, refuse when the
  priced total is not `Affordable`: `TotalCastCost(def, no targets, …)` (equal to `Costs.CastTotal`/`SpellTotal` that
  `PriceActions` uses) against the spend-legal pool (`SpendLegal` flattening, D72) plus the planned sources. See Q2 for targeted
  spells.
- `BeginActivation`: the existing two checks (F3 untargeted, D68 targeted) stay where they are, now with the §2 sources; only
  their message changes. Mana abilities keep their pool-only check (unchanged, out of scope).

**Message** (one function, used for casts, Adventures and activations):
`Can't cast Dúnedain Blade: it costs {1}{W}, and your pool {} plus the 1 mana source the engine can use makes at most 1 mana.
If you have another way to make mana, make it first, then try again.` ("activate" for abilities; the count is of planned
sources; "makes at most N" is pool total plus source maximum, colour mismatches named when that is the reason.)

**After the start.** A choice that raises the locked total can make it unaffordable: today only a cast's target (ward, or a
target-dependent increase). An activation's targets are already limited to affordable ones and its cost choice (discard) does not
change the mana total, so it can't happen there. For the cast, **proposed (Q1):** `SubmitTargets` refuses the answer with the same
message and leaves the `TargetSelectionRequest` pending (now `Cancelable`): the player picks another target or cancels. The
ruling's wording reverses the cast to priority *and* refuses the answer; but a refused answer is not logged, so the pending
request would change with no log entry, and §4a's rule "a rejection, nothing logged, the request stays" would have its first
exception. With cancel in place the player gets the same outcome with one press, and the log records it.

**The guard.** In `FuzzTests.ValidateState`: when `Pending` is a `ManaPaymentRequest` or `AbilityManaPaymentRequest`, its
`Available` pool must equal the live pool plus the staged sources (`Projected`) and must pay its `Cost` (spend-legal piles for a
cast). An internal accessor exposes the staged sources. With the refusals, the old "ask a payment no one can make" branch in
`RequestManaPayment` is unreachable; it stays as a fail-safe that the guard would catch. Ablation `NoRefusal` (start check off)
fails the guard on acceptance test 5's scenario. Existing tests that set `MpAblation.NoSourcesStep` reach that branch by design;
they skip the guard while that ablation is set (named in the report).

## 5. Cancel (item 6; 734.1–734.2)

**`CancelResponse(RequestId, PlayerIndex)`**: a new `DecisionResponse` (`[JsonDerivedType(..., "cancel")]`, since responses are
logged). **`Cancelable`** on `DecisionRequest`: a `[JsonIgnore]` init property (false by default), so logged request bytes
don't move (Q3).

| Request | Cancelable | Why |
|---|---|---|
| `TargetSelectionRequest` (cast) | yes | `_cast` staged, nothing committed (601.2c) |
| `ManaSourcesRequest` (cast or activation) | yes | staged; sources not yet activated (601.2g) |
| `ManaPaymentRequest` | yes | staged until the answer is accepted |
| `AbilityTargetsRequest` with `TriggerId == null` | yes | `_activation` staged |
| `AbilityTargetsRequest` with `TriggerId` set | no | a trigger's target (603.3d): the ability is put on the stack regardless; not a player's action |
| `AbilityCostChoiceRequest` | yes | staged (discard not yet made) |
| `AbilityManaPaymentRequest` | yes | staged |
| `ManaChoiceRequest` | no | asked only after `CommitActivation` while the mana ability resolves (605.3b): its costs are paid |
| `OptionalEffectRequest`, `ChooseCopyTargetsRequest`, search requests | no | asked during resolution |
| `ReplacementOrderRequest`, `EntryChoiceRequest`, `CommanderZoneChoiceRequest` | no | asked inside a 616.1 pause, including one during a cast's or activation's commit (§3): events are already appended |
| `PriorityActionRequest` and every other request | no | nothing staged (Pass is the way out) |

`Cancelable` is set at the six creation sites of the "yes" rows (`Engine.cs:2114`, `:2217`; `EngineManaPayment.cs:79`;
`EngineActivated.cs:257`, `:267`, `:286`). `ValidateState` checks it is true exactly when a cast or activation is staged and
`Pending` is one of those requests.

**Accepting it** (`SubmitDecision`, before the type match; the stale-id and wrong-player checks already apply): if
`!req.Cancelable`, refuse: `This request can't be cancelled: …` (I15, never an exception). Otherwise drop `_cast` or
`_activation` with its staged sources, set `Pending = null`, and issue the same player's priority from live state through
`EmitPriorityRequest` (the function that built the original; the caster holds priority, 117.1, asserted). Not `AutoAdvance`,
so no step logic re-runs. The only event appended is the usual `DecisionLoggedEvent(req, CancelResponse)` (I8), whose applier is
a no-op: the state (no Seq or log inside it) is identical, so replay from the log is equal (I4, I16). Mana floated before
the start was its own priority action and stays in the pool. A Treasure offered in a cancelled `ManaSourcesRequest` was never
touched.

**Leave and game over.** `LeavePlayer` and `ClearStaging` already drop staged casts and activations; they don't change.

**Fuzz.** The random agent never sends `CancelResponse` (ruling item 9); a scenario test covers each cancelable type.

## 6. Versions and documents (item 7)

- Engine 0.3.40, `PlayerApi` 1.4.0 (additive: `Sacrifices`, `Cancelable`, `CancelResponse`, the refusals). DSL and schema
  unchanged; the capabilities manifest should not change (the diff is stated in the report).
- `PLAYER_API.md`: §4 the sacrifice-last order, the source set; §4a `Sacrifices`, the refusal replacing "a cast whose shortfall
  no source covers gets the `ManaPaymentRequest`", the ward paragraph (Q1); a new section for `Cancelable`/`CancelResponse` with
  the table above. The combat preview (D67) is renamed to PlayerApi 1.5.0 where it is mentioned.
- DECISIONS **D75** (next free ID): narrows D68 (3) (sacrificing sources are planned and offered; sacrifice last); the refusal;
  cancel as a declared digital-play choice (a player backing out of a cast that could be completed is not a CR action; allowed
  only while nothing is committed, so its result is 734.1's with nothing to reverse). D68's "O-15" becomes "D75".
- CHANGELOG (≤10 lines); `HANDOFF.md` open item: activations offer every legal target, now that cancel exists (D68 (2)'s
  general form). `dist/` 0.3.40 with `BUILD.txt`.
- **Fuzz digest:** expected to move (Treasure sources are now on offer in `ManaSourcesRequest`, so the seeded choice can differ).
  The report proves the cause with a test-only switch restoring 0.3.39's source set and order: with it, the 0.3.39 digest.

## 7. Tests (each scenario calls `FuzzTests.ValidateState` and checks replay from the log; ablations fail one line each)

Frodo deck's compiled cards (`decks/`, R-5b) where named.
1. User's case: Plains + Treasure from Gold Pan, Dúnedain Blade: `Affordable`, plan [Plains, Treasure W]; the request offers the
   Treasure with `Sacrifices`; after the answers the Blade is on the stack, Plains tapped, Treasure gone. Lightning Greaves too.
   Ablation `SacrificeNotPlanned` (0.3.39's filter) fails it.
2. Colour: Plains tapped, Treasure only, Steelshaper's Gift: paid by the Treasure for W.
3. Prefer tapping: two Plains + Treasure: plan and suggestion keep the Treasure. Ablation `SacrificeOrderIgnored` fails it.
4. Sacrifice trigger: test card "whenever an artifact you control is put into a graveyard from the battlefield, you gain 1
   life": the trigger is above the cast spell; none after a cancel. Plus a 616.1 pause on the sacrifice (two test
   replacements on the Treasure's move): the cast completes after the order answer, sources and payment in order.
5. Refused: Plains only, Blade: `CastSpell` refused with the message, no event, same `PriorityActionRequest` pending. Gold Pan's
   equip {1} with nothing: refused. A ward target raising the total: the target answer refused (Q1), then cancel.
6. Guard with ablation `NoRefusal` failing on test 5's scenario.
7. Cancel at each "yes" row: same player at priority, state JSON unchanged, replay equal; the Treasure still untapped on the
   battlefield after a cancelled `ManaSourcesRequest`; floated mana still in the pool; `CancelResponse` to a
   `DeclareAttackersRequest`, a `PriorityActionRequest` and a trigger's `AbilityTargetsRequest` refused.
8. Regression: the 0.3.34/0.3.36 {T}-only payment tests and plan-order tests unchanged except where the order changes a
   suggestion (each named in the report).
9. Fuzz: 1000 games with the guard on.

## 8. Fíli and Kíli (finding L2 of the batch 3 review)

The ruling does **not** cover it: item 1 keeps restricted and listed mana (D72) out of planning ("Still not planned … restricted
or listed mana"). Fíli and Kíli's mana stays "make it first"; once in the pool, its piles count wherever the spell may spend them
(`SpendLegal`), so the refusal never blocks a spell the floated mana pays. The refusal message tells the player to make such mana
first. The report repeats this.

## 9. Questions for the reviewer

- **Q1 — after a cost-raising target:** refuse the answer and keep the target request (cancelable), as §4 proposes, or the
  ruling's reverse-to-priority with an unlogged refusal? Recommendation: the first.
- **Q2 — targeted casts at the start:** the ruling prices the start with the untargeted total, as `Affordable` does. Two edges
  differ from "some target could be paid": a target-dependent reduction (`Costs.TargetsHold`) makes the untargeted total too high
  (a cast refused that one target could pay), and ward on every legal target makes it too low (a start allowed that no target
  pays; then Q1's refusal and cancel). Recommendation: keep the ruling's form (the offer and the refusal agree, the second edge is
  handled by Q1 and cancel), and record the first edge in HANDOFF as a known limit (no card in the four decks has such a
  reduction for spells; the build checks).
- **Q3 — `Cancelable` and `Sacrifices` not serialized** (`[JsonIgnore]`), so logs and golden logs keep their bytes; a client
  reads them from the live request. Agree?
