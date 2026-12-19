# Engine ruling — card batch 6a part 4 (E6a-4): scry

Date: 2026-12-19. **Builder model: Opus.** **Reviewer model: Opus.** Reason: START §10.1 (a new decision type, `ScryRequest`; the engine's Start doc puts decision types on its written-walkthrough list). Follows PR 24 (part 3, 0.3.49, DSL v0.33; review `ENGINE-2026-12-19-d857ddb-review.md`). Milestone 3 plan row E6a; `ENGINE-2026-12-18-batch6a.md` is the parent (process and release rules apply unchanged).

**In plain terms:** the engine learns to scry: look at the top cards of your library and put any of them on the bottom. Imperial Oath, Loran's Escape and Path of Ancestry need it, and 224 cards in the whole pool use scry, so it is the general piece, not three cards. It also fixes two small timing points the last review found. Nothing is needed from the user.

## Go-ahead
`docs/walkthroughs/2026-12-18-batch6a-part2.md` §5 is approved as the design (this file is the go-ahead; no second walkthrough) with the corrections below, **unless** at build time a point of §5 proves wrong or a change reaches `ReplacementEngine` ordering: then stop, write the delta in the PR, and wait. Brainstone stays out (it is not scry; `HANDOFF.md` keeps it).

## CR rules to apply
- **701.22a:** scry N = look at the top N cards, put any number on the bottom in any order and the rest on top in any order. One decision (`ScryRequest`, cards and N; answer: the cards for the bottom in order, the rest in order), logged (I8). If the library holds fewer than N cards, the player looks at all of them (state it with the rule you rely on in the report; never guess).
- **701.22b:** scry 0 is no scry event: no request, and "whenever you scry" abilities don't trigger. Test it.
- **701.22d:** a "whenever you scry" trigger, if one is added (none of these cards needs it: add none), fires after the whole process.
- **701.22c** (several players scry at once, APNAP decisions, simultaneous moves): not needed by these cards; refuse it in the checker with a named reason rather than build half of it.
- **Hidden information (I24, P2):** only the scrying player sees the cards; the request goes to that seat alone, previews never reveal them, and a card put on top or on the bottom stays hidden from the others. The library change is one event shape (I5) whose payload the player surface redacts for the other seats; test that a bot of another seat cannot read it.
- Leave script (800.4a) for the new request.

## Cards
- **Imperial Oath** (create three 2/2 white Samurai tokens with vigilance, scry 3): token creation as today, then `scry`.
- **Loran's Escape** (target artifact or creature gains hexproof and indestructible until end of turn, scry 1): if the until-end-of-turn spell grant on that target is not built, it waits for E6b with Blacksmith's Skill; say so, build only the `scry` half's shape test.
- **Path of Ancestry** (enters tapped; {T}: one mana of any color in your commander's color identity; when that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1). The last ability is a delayed triggered ability created by the mana ability that triggers when that mana is spent (106.6, 106.6a, 603.7a; card rulings 2020-11-10 and 2023-07-28: types checked right after the cast; two mana from one activation give two triggers, each scry 1). Build it only if it fits as the general 106.6 mechanic (mana that carries its delayed trigger to the spell it pays, I7 for the trigger store); otherwise report its true reason and propose a slice. No per-card code (I9).

## Carried from the PR 24 review (small, build here)
- **F1 (610.3d):** several exile links ended by one event (two Banishing Lights destroyed together) return their cards in one simultaneous batch, not one batch per link. Test it.
- **F2:** an exile of several targets by one effect (Eerie Interlude's "exile any number") is one simultaneous move batch (`ContinueMoves` with a batch), so leaves-the-battlefield abilities look back over all of them (603.10a). Test it with a "whenever another creature leaves" observer if the engine has one; otherwise test that the moves share one batch.
- **F3:** fix the comment citations in `EngineZoneReturns.cs`: a triggered ability's "source already left" is 610.3b (610.3a for a spell or activated ability), not 610.3c; the "immediately" in D84/O-53 is 610.3, not 610.3a.

## Scope and process
- Required tests (each with `FuzzTests.ValidateState` and replay-from-log equality): scry N with some to the bottom and the order kept; scry with a short library; scry 0 (no request, no event); hidden from other seats and from previews (I24); an illegal answer refused (I15); the F1 and F2 tests; an ablation for each (scry puts nothing on the bottom; the links return one by one: a test must fail).
- Out of scope: Brainstone; E6b's until-end-of-turn spell effects; Forge Anew's statics (O-54).
- Branch from the engine's `origin/main` (the merge of PR 24 or later); commit this ruling verbatim as the first commit. Gate 1 and the gate-2 build locally before every push; check CI once when it finishes; if CI fails on several pushes in a row, stop and write down what is left. Size: one short session.

## Release
Version bump (0.3.50), a new minor schema and schema-diff (v0.34) for `scry`, `PlayerApi` minor for `ScryRequest`/`ScryResponse` (Play must answer it at its next re-pin: say so in the report), `CHANGELOG.md`, DECISIONS only if architectural, contract pack and `dist/`, `capabilities` diff, fuzz digest change stated (it should not move unless a batch card is in the pool), report in the latest template.
