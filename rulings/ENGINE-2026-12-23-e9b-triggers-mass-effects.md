# Engine ruling — E9b: triggers, targets and mass effects (second builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: a new decision type, new DSL schema shapes). **Walkthrough: yes**, short, reviewed before code by one fresh Opus session.
Starts only after E8b (engine PR 32) is on `main`. Runs beside E9a (`ENGINE-2026-12-23-e9a-equip-casting-costs.md`), which owns the shared files. **Version, DSL version and DECISIONS ID: the next free ones after E9a**, taken only once E9a is merged.

**In plain terms:** six more deck cards become playable: proliferate, a mass destroy that gains life, tapping one creature per opponent, and three triggers (Auron, Michiko, Oathkeeper). What could go wrong: life gained for something that wasn't destroyed, or the wrong player choosing. Nothing is needed from you.

## Build (each as the general rule)
| # | Shape | Deck card | CR |
|---|---|---|---|
| 1 | Effect `proliferate`: choose any number of permanents and/or players that have a counter, then give each one more of **each** kind already there. Chosen on resolution, no targets, none is legal, opponents' permanents and players count | Karn's Bastion (Samurai) | 701.34a, 122.1 |
| 2 | "Destroy all [filter]" from a trigger, then "gain 1 life for each permanent destroyed this way" as one life gain. Count what was really destroyed, not what matched | Ori (Dain) | 701.8a, 701.8b, 608.2h |
| 3 | "For each opponent, up to one target [filter] that player controls" on a trigger: a separate optional target per opponent, the defending player included. Zero targets is legal | Hammers of Moradin (Dain) | 603.3d, 115.1d, 115.6, 608.2b |
| 4 | `myriad` **printed** on a creature (granted myriad already works) | Hammers of Moradin | 702.116a |
| 5 | "Do X. When you do, [ability with a target]" where X is putting counters. The target is chosen when the second ability goes on the stack, and only if X happened (ruling 2025-06-06) | Auron (Samurai) | 603.12, 603.12a |
| 6 | Target filters "creature defending player controls" and "power less than this creature's power" | Auron | 508.5, 508.5a, 802.2a, 608.2b, 608.2h |
| 7 | "Exile until this leaves the battlefield" from that second ability. If the source left after it triggered, nothing is exiled | Auron | 610.3, 610.3b |
| 8 | Trigger "a source an opponent controls deals damage to you": any damage, combat or not, once per source per damage event, whatever the amount (rulings 2005-06-01) | Michiko (Samurai) | 120.3a, 510.2 |
| 9 | "That player sacrifices a permanent of their choice": the source's controller chooses, on resolution, no target | Michiko | 701.21a |
| 10 | "Whenever equipped creature dies, return that card under your control if it's a Samurai card". Check the **card's** type in the graveyard, not what the creature was (ruling 2004-12-01) | Oathkeeper (Samurai) | 603.10a |
| 11 | "When this is put into a graveyard from the battlefield, exile equipped creature": the creature it was attached to as it left | Oathkeeper | 603.10a, 608.2h |
| 12 | **Only if room** (E7b review, F2): named counters such as charge and oil put by an ability or spell; "loses [keyword]" on one target | none | 122.1, 113.10 |

Order: 2, 3-4, 5-7, 8-9, 10-11, 1, 12. If the cap comes near, stop after a complete card. No row changes casting, layers or replacement code. If a row turns out to need that, **drop it** and say so: E9a runs beside this slice. Row 12 may only use the existing keyword-removal path.

**Correction to the hand-off note:** it says the "event already happened" rule covers only spells and activated abilities. That is 610.3a; 610.3b says the same for triggered abilities, and it is the one Auron needs.

## What the probe showed (`check-card`, E8b head `88f85e1`, 0.3.56 / DSL 0.39)
- **Already passes:** Auron's +1/+1 counter on itself; myriad when granted (`b4-card-blade-of-selves.json`).
- **Refused:** printed `myriad` ("attackingCopies not implemented in a triggered"); `proliferate` (unknown); `destroy` with `mode: each`, and `destroyAll`, in a trigger; a trigger's `tap` with `quantity: upTo 1`; `addCounters` followed by `reflexive` (it exists only after attach or pay); `controller: defendingPlayer`; `dealsDamage` watching an opponent's source ("damageWatcherNeedsCombat"); all three Oathkeeper shapes tried; row 12, both halves, from an activated ability.
- **Probe first (not settled, the refusals may be my field names):**
  - Michiko: how another player's own choice of sacrifice is written (`mode: choose` is not a word).
  - Auron: how "power less than this creature's power" is written.
  - Ori: life for each permanent destroyed this way was not tried at all.
  Look in the manifest and existing shape files, and drop what already works.

## The walkthrough answers only these (at most 8 KB, in `docs/walkthroughs/`)
1. Proliferate: the decision a seat sees and answers, how it is logged (I8), any PlayerApi change, and that each counter goes through the existing counter events.
2. Row 2: where the number really destroyed comes from (I3, I18).
3. Row 3: how the per-opponent targets are offered, stored and rechecked one by one (608.2b), with four players.
4. Rows 5-7: what counts as "you did", and which power is compared when the target is chosen and again on resolution.
5. Row 8: which source and controller are remembered, and the grouping when several creatures hit at once (I22).
6. The card table: card, DSL text, anything left out.

## Tests
Per row: the behaviour, `FuzzTests.ValidateState`, replay-from-log equality, an ablation shown failing, a shape file, the player surface. Also:
- Row 1: a permanent with two kinds gets one of each; an opponent's permanent; a player with a counter; choosing nothing; a card with counters outside the battlefield is not offered.
- Row 2: an indestructible artifact survives and gives no life; your own are untouched; tokens count; an artifact enchantment counts once; one life-gain event; nothing destroyed gives no life.
- Rows 3-4: four players; one opponent without creatures; no targets at all; one of three targets becomes illegal and the others are still tapped; the myriad copies enter attacking and trigger neither myriad nor the tap (ruling 2022-06-10).
- Rows 5-7: no counter placed, no second ability; equal power is not a legal target; the target grows, or Auron shrinks, before resolution; Auron leaves before resolution, nothing exiled; Auron shrinks afterwards, the creature stays exiled; Auron leaves, it returns under its owner's control; an exiled token doesn't return; attacking a planeswalker.
- Rows 8-9: noncombat damage; two attackers give two sacrifices; double strike gives two; prevented damage gives none; your own source gives none; damage to your creature gives none; a player with no permanents.
- Rows 10-11: a creature that only became a Samurai doesn't return; a Samurai card that lost the type does; an opponent's Samurai card returns under your control; a token doesn't; the card already gone from the graveyard; Oathkeeper destroyed while attached and while unattached; both dying together.
- Any row where simultaneous effects can be ordered two ways (616.1) gets a both-orders test.
- **Random games:** add this slice's cards to the pool (its file prefix in `ShapeFilePrefixes`, `FuzzTests.cs`) with a check that each is played and its new ability used. A card at 0 plays needs copies or lands of its colour.

## Process
- First commit: this ruling, verbatim. Then the walkthrough, pushed with `[skip ci]`; report one line and stop. Code starts in a fresh thread once it is approved.
- **This is the second builder of the pair.** Until E9a is on `main`, leave alone: version, CHANGELOG, HANDOFF, DECISIONS ID, DSL version and schema, capabilities, contract, dist. Write what is left for them in the commit messages.
- **After E9a merges:** merge `main` in (never rebase), take the next free numbers, finish the shared files, rerun **both** slices' tests, and get a full green CI run before the review. The report lists every file with a conflict and how it was resolved; the reviewer reads those fixes. If the merge gets messy, stop and say so.
- **Context: 300k for the builder.** Read the real count after every step (last `message.usage`, input + cache read + cache creation + output, in the newest `/root/.claude/projects/*/*.jsonl`); guesses ran about 100k low. Near the cap, push with what's left in the commit message and stop. Everyone else: 150k.
- Quick tests locally, full suite and fuzz in CI. Hourly safety pushes with `[skip ci]`, then one final push.
- **CI time:** the `test` job stops at 120 minutes and E8a's runs took 75-96. Report this slice's time. "Cancelled" at the limit is a slow runner, not a failed test; if a run passes 105 minutes, say so in the report.
- Before the PR, check the last CI run and name any failing test in the PR and the report. Never merge.
- No new Opus slice starts here after 2026-12-24 04:00 UTC; one already running continues.
- Report: `card | shape | built or why not`, capabilities diff, PlayerApi change and what Play's bots must answer (proliferate, sacrifice choice, per-opponent targets), CI URL and time, 2-3 "Magic scenarios to check" (include Oathkeeper and its creature dying together).
