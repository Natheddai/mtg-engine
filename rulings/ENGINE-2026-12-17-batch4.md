# Engine ruling — E4, card batch 4: damage replacement, attack and cast restrictions (milestone 3, slice 1)

Date: 2026-12-17 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: damage replacement and redirection, the 616.1 order across non-entry events, and new decision types for attack costs). Milestone 3 go: the user, 2026-12-17 20:28 UTC. Plan: `notes/milestone-3-plan.md`, row E4. A fresh engine thread on a fresh branch from `origin/main` (0.3.41, `6d17f19`).

**In plain terms:** teach the engine the 19 batch-4 cards' rules: damage that gets bigger, smaller, moved or floored (Torbran, Opal-Eye, Worship, Dragonborn Champion), taxes and limits on attacking (Ghostly Prison, Norn's Annex, Grappling Hook), limits on casting (Rule of Law, Silence), and a handful of new actions (extra combat, cast from graveyard this turn, channel, no maximum hand size, myriad).

## Process
1. **First commit**, verbatim from `mtg-reviewer` `main`: this ruling into `rulings/`. Re-vendor `relay/state-budget/` byte-for-byte into `tools/state-budget/` with its `SHA256SUMS` and `SOURCE.txt` (IDs now count only where they start a line); run it on `HANDOFF.md`.
2. **Step 1, the written walkthrough** (docs only): `docs/walkthroughs/2026-12-17-batch4.md`. Push it, open the PR, **stop** for the reviewer's go-ahead. No engine code before it.
3. **Step 2, the build**, on the same branch after the go-ahead; then `HANDOFF.md` (its own budgets), the report, `CHANGELOG`, `DECISIONS` for anything architectural, contract pack and `dist/` from the merged code. Stop for one build review. Never merge your own PR.
4. Skills by the Start doc only. Long runs (suite, 1,000 fuzz) run unattended: start them, check once when done, no polling.

## The cards (19; compiler labels from `cfe9a2f`)
Leftovers from batch 3: Blade of Selves (myriad, 702.116), The Reaver Cleaver, Thorin, Mountain-king, Lorehold Archivist // Restore Relic.
New: Desert, Dragonborn Champion, Eiganjo, Seat of the Empire, Genji Glove, Ghostly Prison, Goldspan Dragon, Grappling Hook, Norika Yamazaki, the Poet, Norn's Annex, Opal-Eye, Konda's Yojimbo, Reliquary Tower, Rule of Law, Silence, Torbran, Thane of Red Fell, Worship.
Work from the Oracle text in `relay/oracle/` and the CR in `docs/cr/`; every rules question goes to `INTERPRETATIONS.md` with its source, never from memory.

## What the walkthrough must cover
- **Damage replacement** (614.1a, 614.9, 615): modification (Torbran, +2 to each source you control dealing damage to an opponent or their permanents), redirection from a source chosen on resolution (Opal-Eye; 609.7a, 614.9), prevention of the next 1 to itself, a life floor (Worship, 614.1a; it is not prevention), and Dragonborn Champion's "5 or more damage" trigger reading the final amount after every replacement.
- **O-26, carried and in:** 616.1f for every non-entry event. Torbran, Opal-Eye's shield and Worship can all meet one damage event; the affected player or the affected object's controller picks the order (616.1, 616.1e–f), each applied replacement re-checks what still applies. Both-orders tests for each pair that can meet, with the ablation that drops the re-check failing.
- **O-13, out, with the reason:** O-13 is `preventDamage` with a chosen *target*. No batch-4 card needs it: Opal-Eye chooses a *source* on resolution (609.7a), not a target, and its prevention applies to itself. It stays open for the batch that first prints a targeted prevention.
- **O-35** (615.12, "can't be prevented"): out unless the walkthrough shows a batch-4 card or test meets it; say which.
- **Attack costs as a decision** (508.1g–i): Ghostly Prison's {2} and Norn's Annex's {W/P} per attacker, paid during declare attackers with mana abilities allowed (508.1i). Phyrexian mana (107.4f, 2 life instead): O-45 is either built here for costs only, or Norn's Annex is reported as left for a later batch; the walkthrough says which and why. New decision types go in the walkthrough with how the preview (I24) and replay handle them.
- **Block requirements** (509.1c): Grappling Hook's "blocks it if able", maximum requirements obeyed.
- **Casting prohibitions** (601.3a, 604.1): Rule of Law (one spell per player per turn, counted across the turn) and Silence (opponents, this turn). The legal-action list never offers a forbidden cast; a forbidden cast submitted anyway is a rejection (I15).
- **Extra combat phase** (500.8): Genji Glove; with the Sun-Spider `GoToMainFor` finding (an extra main phase showed on turn 36), fix or explain it here.
- **Cast from graveyard this turn** (Norika's target enchantment card; 601.3 permission, the card stays an ordinary cast), "attacks alone" (506.5).
- **Channel** (Eiganjo: discard as a cost from hand, cost reduced per legendary creature you control, 601.2f), target attacking or blocking creature; Desert's "during the end of combat step" timing.
- **Granted mana abilities** (Goldspan Dragon's Treasures "add two mana") and its "becomes the target of a spell" trigger.
- **No maximum hand size** (402.2, 514.1).
- **Myriad** (702.116): token copies tapped and attacking each other opponent, exiled at end of combat. A copy of a legend is still handled by the legend rule as today (original kept; the choice itself is O-9, milestone 4).
- **Thorin:** attach any number of target Equipment, then the reflexive damage equal to its power (603.12).
- **Two leftovers may move, the walkthrough decides:** The Reaver Cleaver ("that many" Treasures) needs computed amounts (O-27), which is E5; if so, it moves to E5, and no part of E5 is built early. Lorehold Archivist's prepare (CR 723) makes a copy in exile; if that is more than a small piece, it moves to E8 (token copies) and the report says so. The compiler cannot read "prepare" yet either.
- Every touched invariant, by heading (I6, I11, I15, I18, I24 at least), and the cost on the 1,000-game fuzz.

## Ride along (small, each with a test or a reason it stays open)
Play O-8 (mana-ability flag, the rest) and O-23 (equip offered with no mana and never on the commander); the compiler's Mox Jasper `activateIf` in the checker smoke run; Sun-Spider `GoToMainFor` (above); card-text N1, N2; Treasure doc N4–N6. **Not in E4:** F1 (preview fast path), O-40 (ten poison), O-9 (milestone 4), anything of E5's.

## Tests and pass bar
Every scenario test calls `ValidateState` and checks replay-from-log equality; a both-orders test for every 616.1 meeting; ablations failing for the re-check, the floor, redirection and each new decision. Gate 1 (suite and 1,000 fuzz) green, gate 2 builds, capabilities diff stated, the four decks' checker lines rise, CI green on the PR head. New decisions are flagged for Play: they reach its agents at the P6 re-pin, not before.

## Report
Usual template. Magic scenarios with the engine's actual results, e.g. "Torbran out; the opponent at 3 has Worship and a creature; an unblocked 2/2 deals 4, and their life goes to 1." Which leftovers moved and why. Engine findings for the compiler (C4) and Play in their own section.
