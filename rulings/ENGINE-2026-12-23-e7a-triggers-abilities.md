# Engine ruling — E7a: triggers and abilities that do one more thing (first builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: new DSL schema shapes). **Walkthrough: no** — nothing here touches layers, replacement, casting steps, copy, or a new decision type. If a piece turns out to need one of those, leave that card out and say why; don't build it.
Milestone 3 plan row E7a/E7b, regrouped. Base: `e66301f` (0.3.52). **Release: 0.3.53, DSL v0.36, D87.** Runs beside `ENGINE-2026-12-23-e7b-chosen-type-counts.md`; you are the **first** builder and own every shared file.

**In plain terms:** ten more deck cards become playable, among them Path to Exile, Sword of Fire and Ice, Hero's Blade and Hammer of Nazahn. The engine already knows each action (tap, attach, search, make a token), but not in the place these cards use it. The risk is low: known actions in new places. Nothing is needed from you.

## Build (each as the general rule; reviewer probed every shape on the 0.3.52 checker, the refusal is quoted)
| # | Shape | Deck cards | CR |
|---|---|---|---|
| 1 | Triggered `attach` of this Equipment to the trigger object, optional ("without a chosen target as its attachment"). If that creature is gone, or can't be equipped, nothing moves and the Equipment stays where it is (Wizards ruling on Hero's Blade, 2020-11-10) | Hero's Blade (Frodo, Samurai) | 701.3a-b, 301.5c, 608.2h |
| 2 | Triggered `attach` of the trigger object to a chosen target creature you control, optional ("'ref' not legal at position attachment"); one trigger per Equipment entering together (ruling 2020-08-07) | Hammer of Nazahn (Frodo) | 603.2c, 603.3d, 701.3b |
| 3 | Triggered `tap` on a chosen target, plain and optional | Imperial Subduer, Kitsune Dawnblade (Samurai) | 701.26a, 603.3d |
| 4 | Chosen target in a triggered effect: `pump`, `grantKeyword`, `addCounters` on target creature, `damage` on target opponent; and one targeted effect inside a triggered effect list, then untargeted ones. If the only target is illegal on resolution nothing happens, the draw included (ruling 2020-08-07) | Sword of Fire and Ice (Frodo); unblocks many non-deck cards | 115.1d, 603.3d, 608.2b |
| 5 | Activated effect on "another target creature you control" (`other`), target chosen before the sacrifice cost is paid | Selfless Samurai (Samurai) | 115.1c, 602.2b |
| 6 | `createToken` as an activated effect (also with the ability's own cost reduction and sorcery timing, which exist) | The Lonely Mountain (Dain) | 602.2b, 111.1 |
| 7 | Activated `addCounters` on each creature you control | Abandoned Air Temple (Dain) | 608.2f, 122.1 |
| 8 | Spell `damage` to each creature, fixed or counted; X counted once on resolution, damage dealt at once | Chain Reaction (Vrondiss) | 608.2h, 608.2f, 120.3 |
| 9 | `search` by the target's controller in their own library, optional, after the exile. "Controller" is last known. Declining means no search and no shuffle (ruling 2026-01-27). The request goes to that player only; no other seat sees the cards. **Build last:** if the pause can't address another seat without new staging, leave it and say so | Path to Exile (Frodo, Samurai) | 608.2h, 608.2d, 701.23a-b |

## Carried
- **F1** (E6c review): `CheckCard` adds the helper creature in every deck branch when `ReturnsAnotherCreature(def)`; test on a creature with a static and an enter-return (Keymaster Rogue, Storm Sculptor).
- **F3** (new, found today): the checker fails every nonlegendary "lord" that has the type it boosts. `CheckCard.cs`, the `AffectedSubtypes` block, uses a second copy of the card as the creature that must **not** match, but the copy does match ("applies to a buddy outside its selector"). Judge the copy by the selector. Test: a Dwarf with "Other Dwarves you control get +1/+1" passes, and an ablation that ignores the selector still fails.
- **F2:** the report gives the CI run URL and the corpus and deck lines with their numbers (quote the compiler's latest).

## Tests
Per row: the behaviour, its illegal-target or gone-object case, `FuzzTests.ValidateState`, replay-from-log equality and an ablation shown failing. Rows 5 and 9 also go through the player surface; row 9 has a hidden-information test. A shape file per row in `data/shapes/`. If the pool can hold the new cards cheaply, add one fuzz arm; state the digest change.

## Process
- Branch from `origin/main`; this ruling verbatim is the first commit. Quick tests locally (`only <pattern>`, gate-2 build); the full suite and fuzz run in CI. Tests print a summary plus failures only.
- Push work in progress about hourly, with what's left in `HANDOFF.md` and `[skip ci]` in the commit message (each CI run takes 34–53 minutes). At about 150k tokens of context, push that note and stop.
- **One final push** holds code, dist, contract, report and HANDOFF, without `[skip ci]`. Open the PR, report once, stop. No CI watching, no merge.
- Report: `card | shape | built or why not`, capabilities diff, PlayerApi change (none expected), 2–3 "Magic scenarios to check". HANDOFF closes or narrows O-29, O-30 and O-21 where this does.
