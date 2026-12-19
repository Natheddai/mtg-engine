# Engine ruling — card batch 6a part 3 (E6a-3): zone returns, blinks, linked exile

Date: 2026-12-18. **Builder model: Opus.** **Reviewer model: Opus.** Reason: START §10.1 (`ContinueMoves` / replacement staging, a persisted state record, pause/resume). Follows PR 23 (part 2, 0.3.48, DSL v0.32, merged `e541703`; review `ENGINE-2026-12-18-7f80568-review.md`). Milestone 3 plan row E6a; `ENGINE-2026-12-18-batch6a.md` is the parent (cards, process and release rules apply unchanged).

**In plain terms:** the engine learns to send a creature away and bring it back (Cloudshift, Eerie Interlude), to bring a card back from a graveyard, and to exile something only until a permanent leaves (Banishing Light). It is the biggest piece of E6a, about 11 deck cards. Scry is E6a-4.

## Go-ahead
`docs/walkthroughs/2026-12-18-batch6a-part2.md` §4 is approved as the design, with the corrections below; this file is the go-ahead and no second walkthrough is needed **unless** you find at build time that a point of §4 is wrong or that a change reaches `ReplacementEngine` ordering: then stop, write the delta in the PR, and wait. Build in §4's order (1 graveyard card targets, 2 return to the battlefield, 3 blink, 4 delayed return and linked exile). Reviewer answers to what §4 leaves open:
- **Variable-count targets** ("any number of target creatures you control"): add a spell/trigger target quantity `upTo` / `anyNumber` reusing the selector table's `quantity`; chosen at 601.2c (115.1d), each target checked on resolution, the spell fizzles only if all are illegal (608.2b).
- **Banishing Light's** "nonland permanent an opponent controls" is a selector (`notTypes` / `controller opponent`), not a new target word where the selector table already says it; add the minimum.
- Never per-card code (I9); the linked exile and the delayed return are DSL nodes read by one watcher each.

## CR corrections and rules to apply
- A returned or blinked object is a **new object** (400.7): no memory of the old one, summoning sick (302.6), enters-triggers fire (603.6a), counters and damage gone. Under whose control: Cloudshift says "under your control", Eerie Interlude "under their owner's control"; a plain "until" return is the owner's unless stated (610.3c). A parameter, not two nodes.
- **A token** that is exiled ceases to exist and never returns (111.7 / 400.7); a copy: I17. A returned **Aura** keeps today's behaviour (O-1, O-47); say so in the report.
- **Linked exile, 610.3:** the second one-shot effect is created when the specified event happens. **610.3a/b:** if Banishing Light has already left the battlefield before its enter-trigger resolves, the target is **not exiled at all**. Test it. If the exiled card has left exile when the return happens, nothing returns (400.7). Simultaneous returns are simultaneous (610.3d). The record "exiled by X until X leaves" is state that is **rebuilt from events** (I3, I4), never cached on an object (I10), read by one watcher (I22), and survives save/replay.
- **Delayed return (Eerie Interlude)** uses the delayed-trigger store (603.7a/b: created at resolution, triggers once, I7); it must return the cards that were actually exiled, found by their new ids from the move event.
- **Return from a graveyard** (Ironsoul Enforcer; Earthquake Dragon's "return from graveyard to hand" as a paid ability): target card in a graveyard (115.1; 608.2b if gone). The move is the routed move (I5, I6), so replacements pause and resume (I18).
- Any 616.1-relevant path gets a both-orders test (the entering step takes replacements like "enters tapped").

## Scope
- **Cards:** Cloudshift, Eerie Interlude, Forge Anew, Buried Ruin, Haven of the Spirit Dragon, Banishing Light, Ironsoul Enforcer, Earthquake Dragon. Report each card's shape and the checker's text; any card that does not fit gets its true reason and a slice, not a silent drop (part 1 did that). O-36 only if a return needs a delayed trigger with `optional` or `search`; otherwise it stays open.
- **Required tests** (each with `FuzzTests.ValidateState` and replay-from-log equality): blink returns a new object (summoning sick, ETB fires once); Cloudshift two targets; token exiled does not return; Banishing Light leaves before its trigger resolves (nothing exiled), leaves after (returns, owner's control); the exiled card moved by someone else (no return); Eerie Interlude at the next end step with a zero-target cast; graveyard-card target gone at resolution (fizzle); a replacement on the return pauses and resumes (I18); previews never change the game and never reveal hidden cards (I24); leave scripts (800.4a) for any new request; an ablation for the linked-exile watcher (return never fires: a test must fail).
- **Out of scope:** scry (E6a-4); Blacksmith's Skill, Tyvar's Stand (E6b), Magmaquake (E7a); any change to `ReplacementEngine` ordering without stopping first.

## Release
As the parent ruling: version bump (0.3.49), a new minor schema and schema-diff if words are added, `CHANGELOG.md`, DECISIONS (D84, architectural), contract pack and `dist/`, `capabilities` diff, state the fuzz digest change (it should not move unless a batch card is in the pool), report in the latest template with the Mask of Memory approximation written as an `O-n` (see the PR 23 review). Branch from the engine's `origin/main` (`e541703` or later); commit this ruling verbatim as the first commit.
