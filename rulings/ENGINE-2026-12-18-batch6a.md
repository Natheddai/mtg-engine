# Engine ruling — card batch 6a: zones, costs, activations

Date: 2026-12-18. **Builder model: Sonnet.** **Reviewer model: Sonnet.** If the builder finds the batch needs a new decision type, replacement code or a layer change (START §10.1), it stops, writes that part as a walkthrough in the PR, and the user starts an Opus session for it. Milestone 3 plan `notes/milestone-3-plan.md` row E6a; REVIEWER_STATUS "Next 3 slices" item 2. No written walkthrough otherwise (§10.5); the engine's Start doc still requires one for anything on its written-walkthrough list.

**In plain terms:** teach the engine zone returns and blinks, additional costs, new activated costs and effects, destroying noncreature permanents, and scry, draw and discard, so about 31 more deck cards can be played.

## Process
1. Fetch this ruling from `mtg-reviewer` `main`. Branch from the engine's `origin/main` (`895c237`, 0.3.46); never push to `main`, never merge your own pull request.
2. **First commit:** this ruling, verbatim, in `rulings/`.
3. Gate 1 and the gate-2 build locally before every push; open the PR; check CI once when it finishes (no polling). If CI fails on several pushes in a row, stop and write down what is left in `HANDOFF.md`. Size: one short session. If the batch does not fit, finish part 1, list part 2 in `HANDOFF.md` and stop.

## Scope
- **Cards:** the deck cards the compiler's current deck report refuses for this scope (plan: 31, Dain 7, Frodo 9, Samurai 5, Vrondiss 11), plus HANDOFF's batch-5 leftovers for E6a (Magmaquake; Blacksmith's Skill and Tyvar's Stand if they fit). List every card in the PR with the shape it needs; a card left out gets its reason and the slice that takes it.
- **Shapes:** zone returns and blinks (a returned object is a new object, CR 400.7; Cloudshift, Banishing Light), additional costs (601.2b, 601.2f-h), new activated costs and effects (602), destroy for any permanent type, scry (701.22), draw and discard. Each as the general rule (I9: no per-card code).
- **Carried:** O-50 (activations offer every legal target, 601.2c). O-36 only if a return needs a delayed trigger with `optional` or `search`.
- Every new scenario test calls `FuzzTests.ValidateState` and checks replay-from-log equality; any 616.1-relevant change gets a both-orders test.

## Release
Version bump, `CHANGELOG.md`, `DECISIONS.md` if architectural, contract pack and `dist/` refreshed, `capabilities` diff stated, a new schema and schema-diff if the DSL changes. Report in the latest template.
