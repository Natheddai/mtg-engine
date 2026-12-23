# Engine ruling — E7b: the chosen creature type, counters and counted bonuses (second builder of a pair)

Date: 2026-12-23 · **Builder model: Opus. Reviewer model: Opus** (START §10.1: new DSL schema shapes, and static bonuses that apply in layers 6 and 7c). **Walkthrough: no** — it adds selectors and amounts to statics that already exist; `LayerOf`, `DependencyOrder`, replacement, casting steps and decision types stay untouched. If one of those must change, leave that card out and say why; don't build it.
Milestone 3 plan rows E7a/E7b/E8, regrouped. Base: `e66301f` (0.3.52). Runs beside `ENGINE-2026-12-23-e7a-triggers-abilities.md`; you are the **second** builder (rules at the end). Final release after E7a: 0.3.54, DSL v0.37, D88.

**In plain terms:** nine more deck cards become playable. The banners that boost "creatures of the chosen type" work, as do charge and gold counters, Equipment that counts what is attached or which creatures share a type, and Shadowspear stripping hexproof and indestructible. What could go wrong: bonuses that change as the board changes. The tests cover those. Nothing is needed from you.

## Build (each as the general rule; the 0.3.52 checker refuses each today)
| # | Shape | Deck cards | CR |
|---|---|---|---|
| 1 | The chosen type (`{"chosen":"creatureType"}`, today legal only for cost changes) in a static's affected group and in a `castSpell` trigger's source. Reuse `Selectors.BindChosen`; read the choice from the source object, so a copy or a second banner uses its own. No choice made: matches nothing | Patchwork Banner (Vrondiss), Chronicle of Victory, Vanquisher's Banner (Samurai) | 607.2d, 611.3a, 613.4c, 613.1f, 601.2i |
| 2 | Counters with any name (charge, gold), as data: one general store on the object, not a field per name; gone when the object changes zones; left out of the log and state when empty. `addCounters` on self puts them; `removeCounters` pays a cost with them | Dragon's Hoard (Vrondiss) | 122.1, 122.2, 602.2b |
| 3 | A static amount "for each [name] counter on this" | Door of Destinies (Samurai) | 611.3a, 613.4c |
| 4 | A static amount counting what is attached to the affected creature (by subtype) | Thran Power Suit (Frodo); half of Bruenor Battlehammer | 301.5, 303.4, 613.4c |
| 5 | A static amount counting other creatures you control that share a creature type with the affected creature. Each counts once, however many types it shares (ruling 2016-01-22); no creature types, no match | Stoneforge Masterwork (Samurai) | 205.3m, 613.4c |
| 6 | A resolving effect that removes keywords from a group until end of turn. The group is fixed on resolution; a keyword gained later stays (rulings 2020-01-24) | Shadowspear (Dain, Frodo) | 113.10b, 611.2c, 613.1f, 613.7, 514.2 |
| 7 | "Whenever you cast **or copy**" a spell: a copy put on the stack triggers it though it wasn't cast, once per copy (rulings 2021-04-16) | Storm-Kiln Artist (Dain) | 707.10, 603.2c |

Out: Banner of Kinship (counters as it enters is a replacement effect), Obelisk of Urd (convoke), Three Tree City (computed mana), Herald's Horn and Gathering Stone (top of library), Bruenor's free equip (casting costs), changeling.

## Tests
Per row: the behaviour, `FuzzTests.ValidateState`, replay-from-log equality and an ablation shown failing. Also:
- row 1: two banners naming different types; a creature that becomes the type gains the bonus at once; the cast trigger resolves before the spell, and still does if the spell is countered (ruling 2017-09-29);
- row 2: 122.2 after a blink; a cost that can't be paid isn't offered;
- rows 3–5: the bonus moves as counters, attachments and creatures change, and a creature whose toughness falls to its damage dies (704.5g);
- row 6: a creature entering afterwards keeps hexproof; damage already marked on a creature that loses indestructible destroys it (ruling 2020-01-24).

## Second builder's rules (user, 2026-12-23)
1. **Leave alone until E7a merges:** version, `CHANGELOG.md`, `HANDOFF.md`, DECISIONS IDs, the schema version and schema files, `capabilities.json`, `contract/`, `dist/`. No PR before then.
2. Gate every new shape on **one constant** (`Batch7bSince`), set to `"0.35"` while you build, so your tests run with nothing shared changed. Tests that compare the manifest or schema with the committed files may fail until the merge; name them. New engine code goes in its own file where it fits; keep edits to `Dsl.cs`, `DslV06Tables.cs` and `CheckCard.cs` small and in one place each. E7a edits triggered and activated target tables and the checker's helper code: don't reformat them.
3. First commit: this ruling, verbatim. Push work in progress about hourly, `[skip ci]` in the message, with **what's left in the commit message**, not in HANDOFF. At about 150k tokens of context do that and stop.
4. **When E7a has merged** (the coordinator says so, usually in a fresh session): merge `main` in, set the constant to `"0.37"`, write the shared files (0.3.54, v0.37, D88), regenerate manifest, contract and dist, run the quick tests plus E7a's, push once without `[skip ci]`, open the PR, report once, stop. **If the merge gets messy** (conflicts beyond adjacent additions, or E7a's tests fail for reasons you can't see quickly), stop, push nothing broken and say so: pairs then end.
5. If your code is ready before E7a merges, push it, report one line ("code ready at <sha>, waiting for E7a") and stop.

Report: `card | shape | built or why not`, capabilities diff, PlayerApi change (`PermanentView` must show named counters: a minor version if it needs a field), CI run URL, corpus and deck lines with numbers, 2–3 "Magic scenarios to check". Never merge.
