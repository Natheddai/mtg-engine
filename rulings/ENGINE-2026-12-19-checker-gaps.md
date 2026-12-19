# Engine ruling — E6c: checker and manifest gaps from the C6 review

Date: 2026-12-19. **Builder model: Sonnet.** **Reviewer model: Opus** (user's choice, 2026-12-19). Reason for Sonnet: the work is the manifest generator (I12) and the check-card smoke harness, plus two missing tests; it touches no replacement, layer, copy, pause/resume or decision-type code and adds no schema shape (START §10.1). **Walkthrough skipped** (START §10.5, one line): nothing here is on the engine Start doc's walkthrough list. If the builder finds a fix that does reach one of those areas, it stops, writes the walkthrough and waits for the reviewer.

Advances milestone 3 (`notes/milestone-3-plan.md`, between E6b and E7a); source: `COMPILER-2026-12-19-6932ea9-review.md` "Engine findings relayed", and `ENGINE-2026-12-19-747db9e-review.md` H1, H2. Follows E6b (PR 27, 0.3.51, DSL v0.35).

**In plain terms:** after the last batch the compiler turned many cards into valid card files, but the engine's own self-check refused or mis-judged some of them for reasons that are the checker's fault, not the cards'. This slice fixes the checker so those cards are judged fairly, and adds the two test gaps the last review found. Nothing about how the game plays changes. Nothing is needed from the user.

## Scope
1. **Spell `scry` is advertised but not implemented** (7 cards, checker says "unknown"): the manifest lists it but `effectsImplemented` does not. Find out which is wrong (I12: the manifest is generated from the dispatch tables, so a mismatch is a generator or table bug) and make both agree. If spell scry works in play, the checker must pass those cards; if it does not, say so and list the true gap.
2. **Check-card smoke with no legal target in play** (Shatter, Smelt, Demystify, Verdigris, Quiet Purity, Battle Display, Skull of Orm, Protomatter Powder, Phyrexian Reclamation): the smoke cannot cast or activate a card whose targets need a permanent the probe board lacks. Give the probe board what the card's selector needs (a target of the right kind), as general rules from the selector, not per card (I9).
3. **"Draw N then discard N" fails the hand-count check** (Careful Study, Prying Eyes, Thoughtflare): the check compares hand size without allowing for a discard that follows the draw. Fix the expectation from the effect list.
4. **"Return a creature you control" on enter bounces the probe itself** (Keymaster Rogue, Shrieking Drake, Storm Sculptor, Whitemane Lion): the probe creature is the only candidate, so the ETB returns it and the check misreads that as failure. Add a second creature to the probe board when the card's own ETB needs one.
5. **H1 (PR 27 review):** a test where the Strength-Testing Hammer's compare comes out false while the creature is still on the battlefield (a bigger creature elsewhere, no draw). Ablate: a `compare` that always held must fail it.
6. **H2:** the report gives the CI link (START §9): the run URL on the head commit, plus the corpus line, deck progress line (quote the compiler's latest, `6932ea9`) and "Magic scenarios to check" (say "none" if none).
7. Cards to prove it: run `check-card` on every card named in items 1 to 4 (take their JSON from `relay/compiler-decks-6932ea9/` and the compiler's `card-status` list if needed, read-only) and state the before and after verdict per card in the report. A card still refused after the fix gets its true reason and, if it is an engine gap, an `O-n` in `HANDOFF.md`.

## Also read
If the compiler's batch 7 report (`reports/` in mtg-compiler, merged after 2026-12-19) names further engine asks, the reviewer will add them as a short addendum file in `rulings/engine/` before this thread starts; the builder reads that addendum if it exists, and does not go looking for more.

## Out of scope
Cost changes and {X} (E7a), library search (E7b), Auras and classes (E8), anything that changes how a game plays. No DSL change, so no new schema version; the capabilities diff is expected to be the `effectsImplemented` list only.

## Process
Gate 1 and the gate-2 build locally before every push; check CI once when it finishes (no polling); if CI fails on several pushes in a row, stop and write down what is left in `HANDOFF.md`. One slice per fresh session, one short build session. Every new scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Skills: START §10.7 only. Report in the latest template; commits: the ruling verbatim first.

## Release
Patch version bump (0.3.52), `CHANGELOG.md`, contract pack and `dist/` refreshed (`capabilities.json` diff stated, fuzz digest change stated: none expected), `HANDOFF.md` replaced. DECISIONS only if architectural.
## Usage line (START §10.11)
The builder reports, in the report's last line, the data for the status line: sessions used and commits split planning/status vs code.
