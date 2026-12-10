# Walkthrough — tapping mana while paying (601.2g, 605.3a), and every legal target offered (601.2c)

Status: **design only, no code.** For review before the slice that builds it. Engine 0.3.33 (`main` `2a3bb07`) / schema
v0.24 / `PlayerApi` 1.0.0. No ruling: the user's request after a playtest (2026-12-10), with the user's choice of the full
rules fix over a smaller one. CR text from `docs/cr/MagicCompRules_20261106.txt`.

**In plain terms:** today you must tap your lands *before* you start casting or activating, and an activated ability only
lets you pick targets you can already pay for from the mana you have floating. In real Magic you pick your targets first
and tap lands while you pay. The user hit this in a game: Dwarven Mauler makes "equip this creature" free, so the engine
thought Basilisk Collar's equip was already paid for, never offered to tap lands, and left Dáin (equip still {2}) off the
target list. The fix: choose targets from everything you could pay for with your untapped mana sources, then, if the pool
is short, the engine asks which mana sources to tap, and taps them as part of paying.

Verified = read in the code or CR at `2a3bb07`; Suspected = expected, to be checked in the build.

## 1. The bug, exactly (Verified)

- `EngineActivated.cs:178` `AbilityTargetOptions` keeps only targets whose total (`Costs.AbilityTotal`, per target, D53)
  the **current pool** pays. Its callers: the offer (`AvailableAbilities`, :198), `BeginActivation` (:216), the target
  request (`ContinueActivationChoices`, :230), and `Payable` in `PriceActions` (`EngineAffordable.cs:183`).
- `AvailableAbilities` offers an ability as payable (`NeedsMana` false) when **some** target is payable from the pool. Only
  when **none** is does it fall back to `NeedsMana` true, and only then does `PriceActions` attach a `ManaPlan`.
- Dáin deck, Collar on the battlefield, Mauler and Dáin both in play, pool empty: Mauler's `costModifier` (equip targeting
  it costs {2} less) makes Mauler's total {0}, so the action is `Payable`, has no `ManaPlan`, and the target request lists
  Mauler only. Dáin needs {2} and is never offered. The page shows "Equip" with no "tap mana for me".
- `PLAYER_API.md` §4 documents this ("An activation's target options already exclude unpayable ones"), from ruling
  `f6653ff` item 3. That sentence is what this slice changes.
- Casts have the mirror problem: `BeginCast` (`Engine.cs:1765`) offers every legal target, but `SubmitMana` (:1882) rejects
  a short pool ("Activate mana abilities first") and, with no cancel (Play O-15), the cast cannot go on. Reachable today
  only through a target-dependent cost after targets (ward, `TargetOption.WardCost`).

## 2. The rules

- **601.2c** the player announces targets; nothing limits them to what the pool already pays.
- **601.2f** the total cost is then determined (locked in; the engine's `LockedCost`).
- **601.2g** "If the total cost includes a mana payment, the player then has a chance to activate mana abilities … Mana
  abilities must be activated before costs are paid." **601.2h** pays the total; partial payments are not allowed.
- **602.2b** activating an ability follows 601.2b–i (equip's cost is its activation cost; **702.6a**).
- **605.3a** a mana ability may be activated "whenever they are casting a spell or activating an ability that requires a
  mana payment". **605.3b** it resolves immediately, no stack.

## 3. Design

### 3.1 Which targets are offered (601.2c)
`AbilityTargetOptions` keeps a target when its total is **affordable**: the pool plus a plan of the seat's {T}-only mana
sources pays it — the same test, sources and exactness as `Affordable` (§4 of `PLAYER_API.md`, `PlanSources`/`Feasible`),
with the ability's own source excluded when the ability taps, untaps or sacrifices it. A new pool-only twin
(`PoolPayableTargetOptions`) keeps `Payable`'s meaning unchanged.

Why not every legal target: with no cancel (O-15), a target that nothing can pay for would strand the activation. A target
payable only with a source that is not {T}-only (a sacrifice-for-mana ability, Mossfire Valley's {1},{T}) is still left out:
**declared approximation** (new DECISIONS entry at build; next free ID after D67, which the combat preview holds). Floating
that mana first, as today, still works.

Casts: target options stay all legal targets (unchanged); the payment step below removes the dead end for any shortfall
that {T}-only sources can cover.

### 3.2 The new decision: `ManaSourcesRequest` (601.2g, 605.3a)
Asked once, after targets and other cost choices and after the total is locked (601.2f), **only when the pool cannot pay
the locked total**. Never asked when the pool already pays, so every game that floats first (all of Play's agents today,
the page's "tap mana for me", the fuzz agents) sees no new request.

```csharp
public sealed record ManaSourceOption(int ObjectId, PriorityActionType Type, int AbilityIndex, ManaColor? Choice, ManaPool Produced);
public sealed record ManaSourcesRequest(int RequestId, int PlayerIndex, ManaCost Cost, ManaPool Pool,
    ImmutableArray<ManaSourceOption> Options, ImmutableArray<int> Suggested, int? HandCardId, int? SourceObjectId, int? AbilityIndex)
    : DecisionRequest;   // one of HandCardId (a cast) or SourceObjectId/AbilityIndex (an activation)
public sealed record ManaSourcesResponse(int RequestId, int PlayerIndex, ImmutableArray<int> Chosen) : DecisionResponse;
```
- `Options`: one entry per way of using each {T}-only source (`PlanSources`' variants, in its documented order), colour
  pre-chosen, so no `ManaChoiceRequest` is asked mid-payment.
- `Suggested`: the `ManaPlan` rule's plan for this total, as option indices (a program or the page can answer with it).
- Accepted answer: at most one option per object; pool + produced pays the locked total (exact test). Extra mana is
  allowed (605.3a lets a player tap more; it stays in the pool until the step ends, 106.4). Otherwise a rejection (I15),
  nothing committed, the request stays.
- After it: the allocation step runs on the **projected** pool (`ManaPaymentRequest` / `AbilityManaPaymentRequest` with
  `Available` = pool + produced), as today.

### 3.3 Commit order (staged; state stays frozen between requests)
The chosen sources live in `PendingActivation` / `PendingCast` (new field `ManaSources`) until the commit. At commit,
before any cost is paid, each source's existing facts are appended in option order, the same events its priority action
appends today: `ObjectTappedEvent` + `ManaAddedEvent` (plain land mana, `Engine.cs:1729`), or `ManaAbilityActivatedEvent` +
tap + `ManaAddedEvent` for an `ActivateAbility` mana ability (one shared helper, so the two paths cannot drift). Then the
payment events as today (`ManaPoolSetEvent`, `AbilityActivatedEvent` …). No new event type. Triggers on tapping wait until
the cast or activation is complete (603.3), which is already how the commit path places triggers (Suspected; a test
checks it). A pause later in the commit (616.1 ordering) comes after these facts, so I18 is untouched: nothing about the
sources is computed at resume.

### 3.4 What changes outside the engine (Suspected, measured in the build)
- **`PlayerApi` 1.x minor, additive:** one request type and its response. `PLAYER_API.md` §4: the sentence in §1 above is
  replaced; `Payable`/`Affordable`/`ManaPlan` keep their meaning. Version number set by the reviewer (1.1.0 is the combat
  preview's, not built yet; this can ship before or with it).
- **Log:** a new request/answer pair inside `DecisionLoggedEvent` when it is asked; no event shape changes.
- **Fuzz digest:** changes, because the wider target lists change what the random agents pick. Measured and stated in the
  report; the fuzz agents get a `ManaSourcesRequest` answer (random feasible subset, seeded).
- **Capabilities manifest:** unchanged (no vocabulary change).
- **Play:** must answer `ManaSourcesRequest` at its re-pin (random agents: `Suggested`; the page: "Tap mana" prompt with
  "Tap for me" = `Suggested`, or click lands). Until then Play stays on its pinned engine.

## 4. Tests (each new scenario calls `FuzzTests.ValidateState` and checks replay-from-log equality)
1. **The playtest bug:** Collar, Mauler, Dáin, 2 untapped Plains, empty pool → equip's targets are Mauler **and** Dáin;
   Dáin → `ManaSourcesRequest` (Suggested = both Plains) → Dáin equipped, both Plains tapped, pool empty.
   **Ablation:** pool-only target filter → Dáin missing, test fails.
2. Mauler chosen with the empty pool → no `ManaSourcesRequest` (cost {0}), log identical to today's.
3. Pool already pays → no new request (bytes of today's log for that scenario unchanged).
4. Rejections (I15): answer short of the total; two options of one object; an unknown index; the ability's own {T} source
   is never an option. Each leaves state and log unchanged.
5. A cast with a target-dependent cost (ward on the target) that the pool can't pay → `ManaSourcesRequest` → cast succeeds.
   **Ablation:** today's reject path.
6. A colour-choice source (Command Tower-style) via its `Choice` option, and a two-mana source (Sol Ring) counted as two.
7. Event order: source facts before `ManaPoolSetEvent` / `AbilityActivatedEvent`; a "becomes tapped" trigger waits until
   the activation is on the stack (603.3).
8. A target payable only with a non-{T}-only source is not offered (the declared approximation), and is after floating.
9. `PlayerSurfaceTests`: the new request carries no hidden information (sources are the seat's own permanents).

## 5. Files the build touches
`EngineActivated.cs` (target filter, staged sources, commit), `Engine.cs` (cast payment, submit dispatch), `EngineAffordable.cs`
(shared source list, pool-only twin), `Decisions.cs` (two records), `PlayerApi.cs` (version), `docs/PLAYER_API.md`,
`docs/DECISIONS.md`, `src/CHANGELOG.md`, tests (`ActivatedAbilityTests`, `PlayerSurfaceTests`, `FuzzTests` agent, a new
`ManaDuringPaymentTests.cs`). Not touched: layers, replacements, SBA, schema, manifest.

## 6. Questions for the reviewer
1. Offer targets by affordability (this design) or every legal target with a rejection at payment? This design avoids a dead
   end while there is no cancel (O-15).
2. Ship as its own `PlayerApi` minor before the combat preview, or fold into the 1.1.0 build?
3. Scope of sources during payment: {T}-only, as `ManaPlan` (this design), or every mana ability (needs a mid-payment
   choice step for costs like sacrifice, and a walkthrough of its own)?

Side finding (not in scope): the target request's description reads "Attach targetCreatureYouControl" (the ability's raw
text); worth a readable sentence in the ability-sentences ask (1.1 ask 5).
