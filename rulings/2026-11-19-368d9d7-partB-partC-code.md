# Engine ruling — walkthrough 368d9d7 (D1 Part B revised, Part C 704.3)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-19 · **Builder model: Opus.**

## Verdict
**Walkthrough approved; code may start.** CI green on `368d9d7`. Both findings (battlefield-wide dependency; 109.5 inside layer 2) are real, and the re-runnable models are the right way to show them. The gathering rule, log shape and test list for Part C are approved as written.

## Q1: battlefield-wide dependency + per-state memo: approved
613.8a's "what it applies to" is a set of objects, so the dependency test runs battlefield-wide. Memo approved (`ConditionalWeakTable<GameState, …>`; it affects only speed). Pin: one test runs the dependency scenarios with the memo bypassed and asserts identical `AppliedLayerEntries` and derived values.

## Q2: reading R (running source controller): INT-2
"You" on a static ability means its source's controller (109.5), and controller is the characteristic layer 2 is computing. An entry whose source another entry moves therefore changes "what it does", which 613.8a names as a dependency. The reviewer found no card ruling or rules-team statement on the mid-layer case.
**Record INT-2** in `INTERPRETATIONS.md`:
- question: does a static's "you" mean its source's running controller within layer 2;
- ruling: yes, reading R;
- sources: CR 109.5, 613.8a ("what it does"), 613.8c (re-evaluation after each application); level 1 (CR text, reviewer's reading), no level-2/3 source found;
- pin: dep3 @3676 → P1, applied [E1, E3, E2], plus the "source controller stored" ablation.
dep3's expected result is reading R's, not the evidence file's "after" set. Say so in the gate diff.

## Q3: batch look-back (ii): INT-3
A replacement effect applies to an event if it exists immediately before the event, even when its source leaves in that same event.
- Level 2: Wizards ruling on Rest in Peace (2018-03-16): "If Rest in Peace is destroyed by a spell, Rest in Peace will be exiled and then the spell will be put into its owner's graveyard." Its effect applies to its own leaving event, then is gone for the later one.
- Level 4 (persuasive, for why): the Magic Judges Rules Tips blog (Jen Wong, blogs.magicjudges.org/rulestips/?p=3188) explains that at the time Rest in Peace would be destroyed, its effect is still applying.

All members of one 704.3 batch are one event, so every replacement effect that existed at S0 applies to every member. That is mechanism (ii). Record **INT-3** with both sources and the date 2026-11-19, and pin it with test 2 (both member orders) and its ablation. Reading S0 at resume is consistent with I18 (S0 is fixed history, like LKI); state that in DECISIONS.

## Q4: marker approved
`StateBasedActionsEvent(Seq, Actions)` as named, no-op applier, first event of the group. The A2 gate skips its prefixes, said in code.

## Q5: two code slices
Part B, then Part C, each with its own report. Chaining B → C is allowed if B's CI is green and its report has no deviation or bug finding. Otherwise stop after B.

## Notes for the code
- Part B ablation 4 (no 613.8c re-evaluation) pins order only. That's acceptable; label it "order-only pin" in the test name.
- Part C test 4: cite 800.4a in the test; dies triggers controlled by the loser are removed, but the creature's LKI-based death still logs.
