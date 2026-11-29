# Engine ruling — ef9f325..db10bd7 (cost modifiers part 1) → part 2 + printed colours

Reviewer model: Claude Opus 5.5 · Date: 2026-11-29 · **Builder model: Opus** (commit path). Fresh chat.

**In plain terms:** the first part of cheaper/dearer spells is approved. This slice adds the rest: discounts that count something (Embercleave, Earthquake Dragon, Excalibur) and discounts on abilities (Dwarven Mauler, The Lonely Mountain). It also fixes an old bug: the engine thinks a Forest is green. It costs one Opus session, medium risk (the colour fix touches every "white creature"/protection check). Nothing is needed from the user except the scenario check.

## Verdict on 11dcff7
- CI `test` and `lint` success on `11dcff7`; `lint` on `db10bd7`. Ruling verbatim.
- In a fresh copy, **three full runs: 709 passed each, fuzz ALL PASS.** `A2OrderGateTests` didn't fail in any of them.
- Reviewer read `Costs.cs` and the `Engine.cs`, `EngineActivated.cs`, `Selectors.cs`, `Effects.cs`, `Cards.cs` and `EngineWatchers.cs` diffs. One cost function; increases then generic-only reductions with the floor; ward after; total locked at the payment request. **Approved.**
- Checker 0.3.21: hashes OK. On the compiler's `fb9e670` output: 1404/32643, no card gained or lost (the compiler doesn't emit v0.16 yet). Copied to `relay/` with the contract.
- {X}: refusing by name is accepted. Part 1's report is complete.

## P1 (bug, fix): printed colours come from colour identity
`CardDefinition.Colors` is filled from `colorIdentity`, and layer 5 starts from it. Colour identity isn't colour (903.4 vs 202.2). A Forest's identity is green, so today a Forest is a green permanent; a green creature with a {R} ability is red and green.

Fix: printed colours come from the mana cost (202.2a); a card with no coloured mana symbols is colourless (202.2b). Lands, artifacts and so on are colourless unless an effect says otherwise. `colorIdentity` stays for deck legality only.

A colour indicator (204) isn't in the card file today, and reading those cards from their mana cost alone would be wrong: Dryad Arbor and Crimson Kobolds would become colourless. So in the same v0.17 cut, **add an optional card field `colors`**, the printed colours (204 colour indicator). When present, it replaces the mana-cost reading. The compiler will fill it from Scryfall's colour indicator at its next re-pin (364 cards carry one; 3 are supported today). Abilities that set colour (devoid, 702.114) stay a declared approximation; name them in the manifest notes.

Tests:
- a Forest isn't green (a "green permanents" selector doesn't match it);
- a card with `colors: ["G"]` and no coloured mana (Dryad Arbor's shape) is green;
- a creature with protection from green can be blocked and damaged by an animated Forest (if the vocabulary can animate a land; otherwise by any colourless source);
- a permanent with protection from green still can't be targeted by a green spell (702.16, the source's colour);
- deck legality still uses `colorIdentity`: every existing deck and identity test passes unchanged;
- a mono-green card with a {R} activation cost is green only;
- `changeColors` still overrides (layer 5);
- the fuzz and every existing colour test still pass.

Then check that `Costs.SpellView` and the permanent path use one colour function (I10, D53 style: one place).

## P2: the one-time failure
Note in the report whether `A2OrderGateTests` failed in any run this slice. Also look for static state a test could leave set: `Costs.TestAblation` is static, unlike the watcher ablations, which live on the engine. Make it per-engine or confirm it is always reset. If it never recurs and nothing is found, record it as an O item and move on.

## Part 2 (as the approved walkthrough, with W4)
- **Counted reductions** ("{1} less for each …", "{X} less where X is …"): Embercleave (attacking creatures you control), Earthquake Dragon (total mana value of Dragons you control), Excalibur (total mana value of historic permanents you control).
  - Use the existing `count` amount and its selector positions, not a new counter.
  - Counted when the total is locked in (601.2f), and a reduction still never goes below {0} generic.
  - Excalibur's "historic" is an any-of over artifact, the Legendary supertype and the Saga subtype (700.6). If the selector can't say "artifact **or** Legendary **or** Saga", refuse the card by name. Don't add a word just for it.
- **Activated abilities** (602.2b): Dwarven Mauler ("Equip abilities you activate that target this creature cost {2} less"); The Lonely Mountain (self on the ability, "{1} less … for each Equipment you control").
  - Same function, same order, same lock-in as spells.
  - Ward is still added after.
- Tests:
  - each card;
  - a counted reduction bigger than the generic part ({W} stays {W});
  - Embercleave cast in combat with 0, 2 and 7 attackers;
  - a count that changes after the lock-in doesn't change what is paid;
  - Embercleave cast outside your combat (no attackers) costs full price (official Embercleave ruling);
  - Dwarven Mauler's discount doesn't apply to equip abilities aimed at another creature;
  - Equip {1} aimed at Dwarven Mauler costs {0} (generic only, floor);
  - the discount doesn't touch a non-equip way of attaching (an enters trigger that attaches).
- **Target before price** (601.2c then 601.2f, via 602.2b). Mauler's discount depends on the target, so the cost must be worked out after the target is chosen. Also fix the affordability check: `CanActivate` prices an ability with no targets, so it would refuse an equip that is only affordable with Mauler's discount. It must be affordable if some legal target makes it affordable, like `AbilityTargetOptions` already does per target. Test: 2 mana, an Equip {3} aimed at Mauler is offered and paid with {1}.
- Fuzz shapes with reach counters. Publish the checker. Schema v0.17 with its diff.

## Queue note (no work now)
The engine has no command zone: commanders can't be cast from it, so there's no commander tax (903.8) and no commander damage. Since the goal is a Commander engine, the reviewer has proposed to the user that this is the next walkthrough after this slice. A later ruling will say.

## Report
Same layout as part 1:
- per-commit ablation: undo the colour fix; count at resolution instead of lock-in; drop the target filter;
- gates line, capabilities and schema diffs;
- the new checker's line on the compiler's `fb9e670` output;
- the deck line (cite this ruling: 13/79, 12/76, 13/77) and corpus 1404/32643, 50/652, 37/220;
- 2–3 Magic scenarios.
