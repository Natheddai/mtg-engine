# Engine ruling — E9a: equip and casting costs (first builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: activation and casting steps, new DSL schema shapes). **Walkthrough: yes**, short, reviewed before code by one fresh Opus session.
Starts only after E8b (engine PR 32) is on `main`. Runs beside E9b (`ENGINE-2026-12-23-e9b-triggers-mass-effects.md`). **Release: 0.3.57, DSL v0.40, D91** (take the next free numbers if they are gone).

**In plain terms:** six more deck cards become playable: free or instant-speed equipping, a free spell while you control a commander, and a creature that gets cheaper as your graveyard fills. What could go wrong: a "free" equip offered twice in a turn, or a cost that changes while you are paying it. Nothing is needed from you.

## Build (each as the general rule)
| # | Shape | Deck cards | CR |
|---|---|---|---|
| 1 | "You may pay {0} rather than pay the equip cost of the first equip ability you activate each turn", with an optional condition (enduring story) and an optional "during each of your turns". The player chooses {0} or the printed cost when announcing. Reconfigure is not equip (ruling 2023-06-16) | Kíli, Bruenor (Dain), Forge Anew (Frodo) | 602.2b, 601.2b, 601.2f, 702.6a |
| 2 | "During your turn, you may activate equip abilities any time you could cast an instant" | Forge Anew | 702.6a, 602.5d |
| 3 | A static that grants `equip {cost}` to a group, while a count condition holds (metalcraft). The printed equip stays usable. Once activated it resolves even if the source or the count is gone (rulings 2020-08-07) | Puresteel Paladin (Samurai) | 702.6d, 207.2c |
| 4 | "If you control a commander, you may cast this spell without paying its mana cost". Anyone's commander counts (ruling 2020-04-17). Additional costs, increases and reductions still apply; its mana value does not change | Flawless Maneuver (Frodo) | 118.9, 118.9a, 118.9c, 118.9d, 903.3d |
| 5 | A spell costs {1} less for each [type] card in your graveyard; the total is fixed before mana is paid | Cyan (Samurai) | 601.2f, 118.7 |
| 6 | Trigger event "one or more [type] cards leave your graveyard": once per simultaneous batch (ruling 2025-06-06). Looks back in time | Cyan | 603.10a |
| 7 | **Only if room:** cost reduction by the total mana value of historic permanents you control, fixed before paying (ruling 2024-07-05), and "Equip legendary creature" | Excalibur (Dain) | 601.2f, 700.6 |

**"First ... each turn" (row 1):** count every equip activation by that player this turn, including ones made before the permanent arrived or the story began. So Kíli arriving after you already equipped gives nothing until next turn. This is the plain reading of the words; there is no official ruling on it. Record it in `INTERPRETATIONS.md` as such, after looking for one. Two such permanents do not give two free equips: both name the same first activation.

## What the probe showed (`check-card`, E8b head `88f85e1`, 0.3.56 / DSL 0.39)
- **Already passes:** Bruenor's +2/+0 for each attached Equipment (`modifyPT`, `attachedTo`, `times: 2`); a flat {1} reduction on your Equipment's activated abilities. These are smoke passes only: still test Bruenor's bonus.
- **Refused:** granting a keyword ability with `grantAbility` ("a granted ability other than activated, triggered or a granted keyword ability not im…"); this is row 3.
- **Missing:** no graveyard-leaving event among the manifest's `triggerEvents` (row 6).
- **Not settled:** my JSON for Cyan's cost and Puresteel's draw had wrong field names, so those refusals say nothing about support. The manifest does list `per` and `totalManaValue` as cost amounts. Rows 1, 2, 4 and 7, Kíli's draw and Forge Anew's entry trigger were not probed (HANDOFF O-54 says that trigger is built). **Probe all of these first** and drop what already works.

**Small carried fix (finding 1 of `ENGINE-2026-12-23-88f85e1-review.md`):** the loader refuses, by name, a card that looks for "the chosen type" but never chooses one (Herald's Horn without its entry choice; also its cost reduction alone). One test per refusal; the real Herald's Horn still loads (607.2d).

## The walkthrough answers only these (at most 8 KB, in `docs/walkthroughs/`)
1. Where the {0} choice sits in announcing an activation, how a seat sees and answers it, and any PlayerApi change.
2. Where the "equips activated this turn" count lives (state, from events: I3, I4), when it resets, and why a rejected or previewed activation doesn't count (I15, I24).
3. How row 4 joins the existing alternative-cost path, so that only one alternative applies (118.9a) and commander tax still counts.
4. One batch, one trigger for row 6: which event groups count as simultaneous, and exile, reanimation and casting from the graveyard.
5. The card table: card, DSL text, anything left out.

## Tests
Per row: the behaviour, `FuzzTests.ValidateState`, replay-from-log equality, an ablation shown failing, a shape file, the player surface. Also:
- Row 1: second equip in a turn costs full price; paying the printed cost for the first uses it up; Kíli without an enduring story; Forge Anew on an opponent's turn; Bruenor plus Forge Anew still gives one free equip.
- Row 2: instant-speed equip with a spell on the stack on your turn; refused on an opponent's turn and for a non-equip sorcery-speed ability.
- Row 3: metalcraft lost with the ability on the stack; the granted equip counts as the turn's first.
- Row 4: with an opponent's commander under your control; with none; under a cost increase.
- Row 5: a graveyard larger than the generic cost still leaves {W} to pay. Row 6: two cards leaving at once give one counter; a noncreature card gives none.
- **Random games:** add this slice's cards to the pool (its file prefix in `ShapeFilePrefixes`, `FuzzTests.cs`) with a check that each is played and its new ability used. A card at 0 plays needs copies or lands of its colour.

## Process
- First commit: this ruling, verbatim. Then the walkthrough, pushed with `[skip ci]`; report one line and stop. Code starts in a fresh thread once it is approved.
- **Context: 300k for the builder.** Read the real count after every step (last `message.usage`, input + cache read + cache creation + output, in the newest `/root/.claude/projects/*/*.jsonl`); guesses ran about 100k low. Near the cap, push with what's left in the commit message and stop. Everyone else: 150k.
- This builder owns the shared files (version, CHANGELOG, HANDOFF, DECISIONS ID, DSL version and schema, capabilities, contract, dist). E9b leaves them alone until this slice is on `main`.
- Quick tests locally, full suite and fuzz in CI. Hourly safety pushes with `[skip ci]`, then one final push.
- **CI time:** the `test` job stops at 120 minutes and E8a's runs took 75-96. Report this slice's time. "Cancelled" at the limit is a slow runner, not a failed test; if a run passes 105 minutes, say so in the report.
- Before the PR, check the last CI run and name any failing test in the PR and the report. Never merge.
- No new Opus slice starts here after 2026-12-24 04:00 UTC; one already running continues.
- Report: `card | shape | built or why not`, capabilities diff, PlayerApi change and what Play's bots must answer, CI URL and time, 2-3 "Magic scenarios to check". Close O-54 if Forge Anew is complete.
