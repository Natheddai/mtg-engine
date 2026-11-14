# Reviewer ruling — v0.6 design: second-opinion findings

Base: your head after `ENGINE-ruling-f9ee7a7.md` (state it). First: commit this file **and the attached `SECOND-OPINION-v06-design-2026-11-14.md`** verbatim under `rulings/`; report starts with `git log -3 --oneline` + `git status --short`.

## 1. Status
An independent reviewer read your walkthrough, the touched code and the 2026-06-19 CR. **The direction holds**: attachment model, unrouted attach, B first, all agreed. It found 17 issues underneath. I checked the code-level claims myself: `MoveResume` has no host field; `TeamNeedsCreature` returns `true`, so `LayerOpKey` marks every entry `ReadsTypes`; `RunSbaOnce` returns after one action; `LastKnownInfo` has no attachment data. **All confirmed.** I accept all 17 findings with the decisions below. Read the attached file in full: section references below are to it.

## 2. Decisions (amend the walkthrough accordingly)
| # | Finding | Decision |
|---|---|---|
| 1 | Aura loses its host on the 616.1 pause path | Host is a staged input on `MoveResume`, **re-derived at resume from the stack item's target** (I18). Redirect-clearing moves to **D1**. `ValidateState`: `AttachedTo != null` ⇒ on the battlefield. D1 test: Aura cast with two zone-change replacements, both orders, ends attached. Correct §7.3. |
| 2 | I21 as worded loops forever (I15) | Reword I21: a selector for a layer-N entry gets a **characteristics view parameter** computed up to what layer N needs, and never calls `Derived*`/`LayeredPT`. The IL pin asserts that. Keep "source's stored controller" semantics for lowered `controller:you`. |
| 3 | `count` in a static can read power (layer-7 cycle) | Split into `effectCount` (may read stats) and `staticCount` (may not), table-driven; grid ablation shows cause `Position`. |
| 4 | Resolution effects can't reuse static entries (611.2c) | In **slice A**: a `resolutionAffected` position, evaluated once, with the locked object-id list logged in the entry; an origin flag (static vs resolution) gating the "source on battlefield" check and the 613.7e max rule (613.7b for resolution effects). |
| 5 | Layer change touches more than two sites | `LayerOpKey` reads/writes derived from the selector's fields (`relation:host` reads neither); `EffectiveKeywords` sorts on the effective timestamp, groups on the original. The evidence test compares `LayerEntriesFor` order, plus a 613.7e keyword case. |
| 6 | Living weapon / reconfigure need non-public fields | Add `ref ∈ {createdByPreviousEffect, movedByPreviousEffect}`, an `activateIf` condition position, and per-kind `maxEffects`. **Every `KeywordExpansions` template must pass the same manifest oracle as a hand-written card** (test). |
| 7 | Constraints grow into a second loader | Constraints are **data in a closed grammar** (`implies`, `forbids`, `cardHas`; scope `ability|card`). The oracle contains no constraint names (grep test). A predicate the grammar can't express is a schema change with a walkthrough. (The compiler-side cross-check against `check-card` comes in a later compiler ruling.) |
| 8 | Free-text subtypes ⇒ silent no-ops (I9) | Closed subtype table from CR 205.3, exported; unknown subtype rejects with cause `Vocabulary`; exact match. (The user's main deck is Dwarves: this one matters.) |
| 9 | SBA one action per pass vs 704.3 | Attachment SBAs (704.5m/n/p) run **after** 704.5f/g/j; fix the §6.3 wording ("simultaneously" was wrong); the -1/-1 Aura test. Record one-action-per-pass as a known approximation in DECISIONS, and add a HANDOFF open item "704.3 simultaneity (e.g. two lethal creatures, one shrinking the other)": its own walkthrough later. |
| 10 | No attachments in last-known info | `LastKnownInfo.Attachments` lands in **D1** (one log-format change). Mass moves compute every object's LKI before the first move: say in the amendment whether the engine already does; don't guess. |
| 11 | Dangling id: conditions | All three: "attached" ≡ `HostOf != null` everywhere; no 704.5n event for a host that left (701.3d); I20 IL pin with the named allowlist. |
| 12 | §7.2 approximation false under 616.1b | Stays accepted while gated. When D3 lifts the gate: a loud failure if a replacement changed the entering controller or destination. Extend the gate to Aura tokens (`createToken`, Role tokens) and copy effects. |
| 13 | B needs an ability index | Goes in B's walkthrough: ability index on the action, response and `StackItem`; ability target request; effect list on the stack item; fuzz handlers. |
| 14 | Slice order | **B → D1 → D2 → C → E. D3 parked** until a node needs it. Report which paths onto the battlefield set the `EntersTapped` flag (played land, effect-put land, copy of an enters-tapped permanent). |
| 15 | CR checks | 702.151c–e don't exist: drop the wait; honour **301.5c**'s reconfigure exception in attach legality. 614.15/616.1a resolved: own entry replacements are ordinary (616.1e). Fix the §6.7 301.5e over-generalisation. Counter-modifying replacements (122.6) mean slice C either confines itself to entry counters or routes a counters family (touches I6): **decide in C's walkthrough**, not now. |
| 16 | Pin date | Find out which document `RulesVersion.EffectiveDate = "2025-11-07"` reflects (the second opinion found no CR with that date). Move the pin to the 2026-06-19 text. **Read 702.2c (deathtouch) in both texts** and report the change: deathtouch + trample matters for equipment decks. |
| 17 | `evaluatedAt` not read by the loader | The evaluator dispatches on `AmountKinds[k].EvaluatedAt`. |

## 3. Deliverables (docs only), then stop
1. Walkthrough amendment: a new section "§12 Second-opinion amendments" mapping each finding to the changed section, plus the edits in place. Restate per-slice yields in **cards** from `card-map.json` with the new order.
2. Still owed from my previous ruling: the README note, the rule re-fetches (now including 702.2c and the pin question), the damage-assignment walkthrough.
3. Report: anything you **disagree** with in the second opinion, with the argument. Disagreement is welcome; don't adopt a fix you think is wrong.

Then stop. I review the amendment delta, then give the go-ahead for slice A.
