# Engine ruling — E8b: look at the top cards, pay as it resolves, choose a colour (second builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: decision types, pause and resume, new DSL schema shapes). **Walkthrough: yes**, short, reviewed before code; its review is one fresh Opus session.
Milestone 3 plan, "Next candidates" regrouped. Runs beside `ENGINE-2026-12-23-e8a-storied-statics.md` (first). **Release after E8a: 0.3.56, DSL v0.39, D90** (take the next free numbers if the order changes).

**In plain terms:** nine more deck cards become playable, five of them in Slow Samurai: cards that look at the top of your library, "you may pay {2}; if you do, draw", and spells that give protection from a colour you choose. What could go wrong: these ask you something in the middle of an effect, and other players must not see your library. That is why the design is checked first. Nothing is needed from you.

## Steps and start points
1. **Walkthrough: may start now**, beside E8a. Branch from engine PR 29's head (`f4da175`, or newer). Two commits: this ruling verbatim, then `docs/walkthroughs/2026-12-23-e8b-library-payment-colour.md`, at most 8 KB. Push with `[skip ci]`, no PR, report one line, stop.
2. **Code: starts when both are true:** the walkthrough is approved, and **E7b's pull request is open**. Merge E7b's PR head (or `main`, if E7b has merged) into your branch first. Orcrist and Herald's Horn read the chosen type, which E7b changes, and by then `DslV06Tables.cs` has settled.
3. **Finish and PR: when E8a is on `main`.** Steps as in E8a's "Process". Until then leave the same shared files alone (E8a's list), keep new code in `EngineE8b.cs`, gate on one constant `Batch8bSince` set to the schema version your base accepts, and put what's left in commit messages.

## Build (each as the general rule)
| # | Shape | Deck cards | CR |
|---|---|---|---|
| 1 | Look at the top N cards; you may reveal one that matches [filter] and put it into your hand; the rest go to the bottom in a random order, or stay on top (N = 1), or, if you didn't take it, you may put it into your graveyard. Only that player sees the cards; a revealed card is public; fewer than N cards: look at what's there. The random order is a logged shuffle result (I8) | Dáin's Company (Dain), Herald's Horn, Gathering Stone (Samurai) | 701.20a, 701.20e, 608.2c-d, 401.2 |
| 2 | "You may pay {cost}. **If you do**, [effect]" as a triggered ability resolves. Mana abilities may be used while paying; asked once; can't pay: not offered | Dawn of Hope (Samurai) | 118.12, 118.3, 608.2g |
| 3 | "You may pay {cost}. **When you do**, [effect]": a reflexive trigger players can respond to (ruling 2022-02-18). The general form of what Thorin, Mountain-king has | Ancestral Katana (Samurai) | 603.12, 603.12a |
| 4 | Trigger event "whenever you gain life": once per life-gain event, each lifelink source its own event (rulings 2018-10-05, 2023-09-01); gaining 0 is no event | Dawn of Hope | 119.9, 603.2 |
| 5 | Choose a colour as the spell resolves, then grant protection from it until end of turn, to a target or to a group filtered by colour ("'colors' not legal at position target"). The group is fixed on resolution: a creature that turns white later doesn't get it (ruling 2009-10-01) | Brave the Elements, Feat of Resistance (Frodo) | 105.4, 608.2d, 611.2c, 702.16a-e |
| 6 | Spell list `addCounters` on a target creature you control, then a keyword on the same creature ("not an implemented shape"; "at most 1 effects") | Feat of Resistance | 608.2c, 122.1 |
| 7 | Draw N, then put M cards from your hand on top of your library in any order. Nobody else sees which | Brainstone (Vrondiss) | 401.4, 608.2c |
| 8 | Choose a creature type as a trigger resolves, then create one Treasure for each creature you control of that type | Orcrist, Goblin-cleaver (Dain, Samurai) | 608.2d, 608.2h, 205.3m, 111.10a |

Herald's Horn with no type chosen never puts a card into your hand (ruling 2017-08-25). Gathering Stone's third ability is two trigger events with one effect (it enters; your upkeep). Dáin's Company also needs E8a's checker fix F4.
Out: cards exiled from the top that may be played later (Cori Mountain Monastery, Outpost Siege, Dragonhawk), Mystic Forge, Green Sun's Twilight ({X}), Depala ({X}), "unless they pay" (Esper Sentinel).

## The walkthrough answers only these
1. **Requests.** Prefer today's: `ChooseObjectsRequest`, `ArrangeLibraryTopRequest`, `ManaSourcesRequest`, `OptionalEffectRequest`. Name each new request or field, who receives it, and its PlayerApi minor version. Expected new: one library look request and one "choose a colour or type as it resolves" request; not one per card.
2. **Hidden information.** What each seat, the log view and a preview learn at each step of rows 1 and 7; when a revealed card stops being known (701.20a, 701.20d). A preview never asks and never reads the library.
3. **Payment.** Where the payment pauses, what is committed before it (nothing), and what a mana ability used while paying can and can't change. How "if you do" and "when you do" read the answer. A declined or impossible payment draws nothing and makes no trigger.
4. **Resume.** For each pause: what is staged, what is read again from the live state (I18), and the replay argument. Nested pauses: row 1 inside a trigger list, row 7's draw meeting a 616.1 choice.
5. **The card table:** card, DSL text, anything you'd leave out.

## Tests
Per row: the behaviour, `FuzzTests.ValidateState`, replay-from-log equality, an ablation shown failing, a shape file, and the player surface (each new request answered by a seat, an illegal answer rejected, I15). Also: hidden-information tests for rows 1 and 7 (no other seat's view or request names the cards); row 1 with an empty library and with fewer than N cards; row 2 paid with a Treasure during resolution; row 5 where the chosen colour makes your own Equipment fall off (702.16d) and where the target is gone (608.2b); row 8 with zero matching creatures.

## Process
As in E8a: quick tests locally, full suite and fuzz in CI, hourly safety pushes with `[skip ci]`, stop at about 150k tokens of context with what's left in the commit message, one final push, one PR, one report, never merge. The report adds a line for Play: which new requests its bots must answer at the next re-pin.
