# Engine ruling — card batch 6a part 2 (E6a-2): discard, additional costs, small spell shapes

Date: 2026-12-18. **Builder model: Opus.** **Reviewer model: Opus.** Reason: START §10.1 (new decision types, pause/resume staging). Follows PR 22 (part 1, 0.3.47, DSL v0.31; review `ENGINE-2026-12-18-b46063b-review.md`). Milestone 3 plan row E6a; `ENGINE-2026-12-18-batch6a.md` is still the parent ruling (cards, process, release rules apply unchanged).

**In plain terms:** the engine learns to ask "which card do you discard?", both as a cost of casting a spell and as an effect, and finishes the cards that only needed the part 1 words. Zone returns and blinks (the bigger share) and scry are separate slices after this one.

## Go-ahead for the walkthrough
`docs/walkthroughs/2026-12-18-batch6a-part2.md` §2, §3 and §6 are approved as the design for this slice (this file is the go-ahead; no second walkthrough). Its §4 and §5 are not built here. Reviewer answers to its four questions:
1. **Spell field `additionalCosts`**, as proposed. A card-level field next to `costModifier` is for changes to a cost; an additional cost belongs to the spell ability being cast (CR 118.8, 601.2b, 601.2f).
2. **Reuse `AbilityCostChoiceRequest`**, but name the spell case with an explicit field (for example `SpellObjectId`), never `AbilityIndex = -1`. Additive and documented; PlayerApi 1.7.0 together with the `DiscardRequest` reason field of §3. Play re-pin: only if its bots must answer a changed shape; say so in the report.
3. **Brainstone is not scry.** It puts cards from the hand back on top (no CR 701.22). Leave it out; list it with its own shape in `HANDOFF.md`.
4. **Split: keep the proposed order.** E6a-2 (this) first because it sets the pattern for "ask the player a new question" that §4's Gruul Turf choice and §5's scry reuse; §4 (zone returns, about 11 deck cards, the largest share) is E6a-3, ruling to follow; §5 scry is E6a-4.

## CR corrections to the walkthrough (apply these)
- §2: which cards are discarded is part of **paying** the total cost (601.2h), not announced at 601.2b (601.2b only announces *optional* additional costs such as kicker). The total cost is fixed at 601.2f. 601.2h lets costs be paid in any order, so asking the discard choice after targets (601.2c) and before the mana payment is legal; keep it.
- The card being cast is already on the stack (601.2a); it can't be one of the discarded cards. A cost with no legal payment (one-card hand for "discard a card") is unpayable: the cast is not offered (I15), and if the player cancels midway the cast is reversed (CR 734), nothing left half-paid (601.2h: no partial payments).
- §3: "discard a card" as an effect is 701.9; the player chooses unless the effect says otherwise (701.9b). "You may draw two cards. If you do, discard a card" uses the existing optional-effect and `ifYouDid` machinery (INT-49).

## Scope
- **Cards:** Big Score, Seize the Spoils, Thrill of Possibility, Tormenting Voice (spell discard cost); Mask of Memory (discard effect); Beast Within (`destroy.targetPermanent` + `createToken.targetController` in a spell list); Gruul Turf (choice of a permanent without a target); Blacksmith's Skill, Tyvar's Stand and Magmaquake, which part 1 left out although the builder wrote that they fit: build them or give each its true reason. I did not verify those three shapes myself; the builder's report states each card's shape and what the checker said.
- **Shapes:** spell `additionalCosts` (discard first; `count`, optional selector); `discard` effect node; a choose-a-permanent request for "return a land you control to its owner's hand" (name it generally: choose N of these objects); `createToken.you` and `.targetController` in spell lists; O-50 (601.2c: activations offer every legal target) with the cost work.
- **Required tests** (each with `FuzzTests.ValidateState` and replay-from-log equality): one-card hand is refused (I15); two cards asks and discards the chosen card; cancel after the discard choice restores everything; a replacement on the discard (a Rest in Peace-style exile) pauses and resumes (I18); a both-orders test for any 616.1-relevant path; previews never change the game and never reveal hidden cards (I24). An ablation for the cost (cast without paying it must fail a test).
- **Out of scope (stop and write a walkthrough in the PR instead):** anything in §4 or §5 of the walkthrough; any change to `ReplacementEngine` ordering.

## Release
As the parent ruling: version bump (0.3.48), a new minor schema and schema-diff, `CHANGELOG.md`, DECISIONS (D83, architectural), contract pack and `dist/`, `capabilities` diff, report in the latest template. Branch from the engine's `origin/main` after PR 22 merges; commit this ruling verbatim as the first commit.
