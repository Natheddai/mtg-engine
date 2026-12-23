# Engine ruling — E8a: storied, enchanted-or-equipped, and three permissions (first builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: new DSL schema shapes, statics applied in layers 6 and 7c). **Walkthrough: no.** `LayerOf`, `DependencyOrder`, `AppendReplaced`, replacement, pause staging and decision types stay untouched. If a row needs one of them, leave that card out and say why; don't build it.
Milestone 3 plan, E8 cards regrouped. Runs beside `ENGINE-2026-12-23-e8b-library-payment-colour.md` (second). **Release after E7b: 0.3.55, DSL v0.38, D89** (take the next free numbers if the order changes).

**In plain terms:** nine more deck cards become playable, seven of them in Dain: the "enduring story" Dwarves, Koll, Magda, Bifur and the Blacksmith, plus Sigarda's Aid (Frodo) and Explore (Vrondiss). What could go wrong: the moment you get your enduring story must be exact, so the tests pin it. Nothing is needed from you.

## Start point: now, before E7a merges
- **Branch from engine PR 29's head, `f4da175`** (branch `claude/project-thread-c1cn8j`), or its newer head if it moved. Not from `main`, and not from E7b's branch: no row needs E7b.
- **Why this is safe:** the reviewer merged E7a (`9136e9b`) with E7b (`5078e4c`): conflicts in three places, all neighbouring additions in `DslV06.cs` and `DslV06Tables.cs`. The result built with 0 warnings and passed the checker on all 20 shape files. At `f4da175` the same two files conflict. Expect the same kind of conflict here.
- If PR 29 changes in review, merge its branch in. Never rebase.
- **Leave alone until E7a and E7b are both on `main`:** version, `CHANGELOG.md`, `HANDOFF.md`, DECISIONS IDs, `SupportedMinor`, schema files, `capabilities.json`, `contract/`, `dist/`, `reports/`, `docs/BLOCK_MAP.md`, `docs/PLAYER_API.md`. No PR before then.
- Gate every new shape on one constant, `Batch8aSince = "0.36"`, while you build. New engine code goes in its own file (`EngineE8a.cs`); keep edits to `Dsl.cs`, `DslV06.cs`, `DslV06Tables.cs` and `CheckCard.cs` small, and reformat nothing.

## Build (each as the general rule; reviewer probed the 0.3.53 + E7b checker, the refusal is quoted)
| # | Shape | Deck cards | CR |
|---|---|---|---|
| 1 | Keyword `storied` and a condition `enduringStory`. The story is a marker on the **player**, set by a logged event, never removed. Three or more permanents that are artifacts, Sagas or legendary; each counts once; tokens and lands count; a storied permanent must be there at that moment | all of row 2, Bifur | 702.195a-c |
| 2 | `enduringStory` as the `while` of a static. New places: `attackCost` with a gate ("duration whileSourceRemains only"); a static on artifacts **and** creatures ("'anyTypes' not legal at position staticAffected"). Fíli's token trigger is one trigger: "itself, or another nontoken Dwarf", so a token copy of Fíli triggers for itself | Fíli the Pathfinder, Dáin Lord of the Iron Hills, Thorin Oakenshield (Dain) | 611.3a, 604.1, 508.1h, 702.21a |
| 3 | Static group of **tokens** that are **enchanted or equipped** ("'token'", "'attachedBy' not legal at position staticAffected"), whoever controls the Aura or Equipment; +1/+1 once however many are attached (rulings 2021-02-05) | Koll, the Forgemaster (Dain) | 613.4c, 301.5, 303.4 |
| 4 | A dies trigger whose creature was enchanted or equipped, read from last known information, that returns the card to its owner's hand ("'moveZone' with target 'triggerObject'"). It finds the card only in the graveyard it went to; if the card has moved on, nothing | Koll | 603.10a, 603.6c, 400.7e, 903.9b |
| 5 | Activation cost "sacrifice N [selector]" ("unknown field 'count'"), all N sacrificed together as one cost. **Don't list every set of N** (5 of 20 Treasures is 15,504 sets): ask N times with today's `AbilityCostChoiceRequest`, one permanent each, already chosen ones left out; nothing is sacrificed until all are chosen, and cancel backs out | Magda, Brazen Outlaw (Dain) | 118.3, 601.2h, 602.2b, 701.21a |
| 6 | `search` with an `anyOf` filter ("an artifact or Dragon card") | Magda | 701.23a-b |
| 7 | Static permission: you may cast [selector] spells as though they had flash. One reader, used by the offer list and by the cast check. The attach trigger already passes | Sigarda's Aid (Frodo) | 601.3b, 702.8a |
| 8 | Resolving effect "you may play an additional land this turn", first in a spell list before `draw`. Several add up; the permission ends with the turn; normal land timing (rulings 2017-03-14). Every place that reads "one land per turn" reads one function | Explore (Vrondiss) | 305.2, 305.2a-b, 116.2a |
| 9 | A created **noncreature** token with its own abilities ("missing 'power'"): an Equipment token named Axe with a host bonus and equip {2} | Iron Hills Blacksmith (Dain) | 111.3, 111.4, 301.5 |
| 10 | "If a triggered ability of a [selector] you control triggers, it triggers an additional time." Each instance chooses its own targets. Two such permanents add one each. **Not** delayed or reflexive triggers. **Build last;** drop it if the slice is long | Bifur, Melodic Rider (Dain) | 603.2d, 603.3d |

**Where the story is checked (row 1, decided):** right after each committed event or simultaneous group, **before** that event's triggers are looked for and before state-based actions (702.195c). `DetectWatchers`, reached as a group closes, is the natural seam for moves and tokens; also cover changes that aren't moves (control, types). So: a third legendary that dies at once to the legend rule still gives the story (ruling 2026-06-29), and Bifur entering as your third gets his own enter trigger twice (ruling 2026-06-29). Detection happens in play only; replay reads the logged event.

Out: Kíli and Bruenor (equip for {0} is an alternative cost, casting area), Balin (discard your hand, draw that many), Dáin Ironfoot (reflexive attach of a created token), Konda's Banner (needs E7b's shared-type count), Cyan.

## Carried
- **F4** (checker, found today): "~ has lifelink as long as you control **another** Dwarf" on a Dwarf fails with "gate-closed: entry #1 still applies with its gate closed". The same card as an Elf passes, so the likely cause is the checker's second copy, itself a Dwarf, holding the gate open. Confirm that, then close the gate properly; an ablation that ignores the condition must still fail. Blocks Dáin's Company (E8b).
- Findings from the E7a and E7b reviews, if they name this slice.

## Tests
Per row: the behaviour, `FuzzTests.ValidateState`, replay-from-log equality, an ablation shown failing, and a file in `data/shapes/`. Also:
- row 1: three artifacts without a storied permanent give nothing, and losing one before Thorin arrives still gives nothing; one legendary artifact counts once; the story stays after every storied permanent is gone; two players can both have it;
- row 2: no tax and no ward before the story, both from the moment it is held; the attack cost is locked when declared;
- rows 3-4: the token loses the bonus as the last attachment leaves; a creature and its Equipment leaving together still counts as equipped;
- row 5: with four Treasures the ability isn't offered; five sacrifices are one payment;
- row 7: a creature spell still waits for your main phase; row 8: no land outside your own main phase; two Explores allow three lands.

## Process
- First commit: this ruling, verbatim. Quick tests locally (`only <pattern>`, gate-2 build); full suite and fuzz run in CI. Tests print a summary plus failures only.
- Push work in progress about hourly, `[skip ci]`, with what's left **in the commit message**. At about 150k tokens of context do that and stop.
- **Code ready before E7b merges:** push, report one line ("code ready at <sha>, waiting for E7b"), stop.
- **When E7a and E7b are on `main`** (the coordinator says so): merge `main` in, set the constant to the new schema version, write the shared files, regenerate manifest, contract and dist, run the quick tests plus E7a's and E7b's, push once without `[skip ci]`, open the PR, report once, stop. If that merge is messy (more than neighbouring additions, or other slices' tests fail for reasons you can't see quickly), stop and say so: pairs then end.
- Report: `card | shape | built or why not`, capabilities diff, PlayerApi change (the player view must show the enduring story: a minor version), CI run URL, corpus and deck lines with numbers, 2–3 "Magic scenarios to check". Never merge.
