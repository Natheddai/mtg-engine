# Engine ruling — 2d60a72..ef9f325 (slice J part 4) → cost modifiers part 1 (code)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-28 · **Builder model: Opus** (commit path, new schema). Fresh chat.

**In plain terms:** the freeze is fixed, and you can now keep a copy's old target. The design for cards that make spells cheaper or dearer is approved with six changes. This slice builds the first part: cards like Pearl Medallion, Defense Grid and the Dragon cost reducers. It costs one Opus session. Medium risk: it changes how every cost is worked out, so the tests below must cover each place. Nothing is needed from the user except the scenario check.

## Verdict on d4391ad / ef9f325
- CI `test` and `lint` success on `d4391ad`; `lint` on `ef9f325`. The ruling was committed verbatim (the F4 version).
- In a fresh copy: **692 passed** (plus the reviewer's 4 checks), fuzz ALL PASS. The leave test ran in 27 s.
- Reviewer read the `Engine.cs`, `Decisions.cs` and test diffs. Reviewer repros:
  - F1 case: nobody is asked, and the game goes on.
  - F4 three-player case: an empty answer keeps the old target. Naming the old target is still rejected, which is accepted because "keep" is the empty answer.
- **F1–F4 approved. INT-13 accepted** (level 1, 115.7d and 707.10c).
- Report layout is fine. No 0.3.20 checker publish is needed.

## The walkthrough: approved with W1–W6
Commit the changes into the walkthrough first, then code part 1. No second stop unless a change forces a different design; then stop and say why.

**W1. The four unconfirmed cards** (Oracle text, from the compiler's oracle file `oracle-cards-20261127`):
- Dwarven Mauler: "Equip abilities you activate that target this creature cost {2} less to activate." This is part 2: `activated`, an ability-kind filter (equip) and `targets: self`.
- The Lonely Mountain: "{4}{R}, {T}: Create a 2/2 red Dwarf creature token. This ability costs {1} less to activate for each Equipment you control. Activate only as a sorcery." This is part 2, see W4.
- Kíli the Resourceful: "As long as you have an enduring story, you may pay {0} rather than pay the equip cost of the first equip ability you activate each turn." This is an **alternative cost**, not a modifier. Out of scope.
- Buster Sword: "... then you may cast a spell from your hand with mana value less than or equal to that damage without paying its mana cost." This is casting without paying (an alternative cost, from a trigger). Out of scope.

**W2. "Affected" is a selector, not a field list.** Use the general selector over the spell's characteristics (`of: spell`), with the existing fields plus whatever part 1 needs. It must express:
- "noncreature spells" (`notTypes`): Thalia, Guardian of Thraben;
- "instant and sorcery spells" (any-of types): Goblin Electromancer;
- "spells your opponents cast": Grand Arbiter Augustin IV;
- "spells" with no filter: Sphere of Resistance.

Add those four as tests. The turn condition (Defense Grid) can be a field of its own.

**W3. Increases before reductions.** Defense Grid and Pearl Medallion on a {W} spell cast in another player's turn cost {2}{W}, not {3}{W}. Record it as **INT-14, level 2**: the official Pearl Medallion rulings (2023-07-28, https://scryfall.com/card/mh3/347/pearl-medallion):
- "apply those increases before applying cost reductions";
- the reduction "reduces only the generic mana component of that cost".

Rule: 601.2f, 118.7a. Tests:
- the case above;
- two Pearl Medallions on a {1}{W} spell cost {W} (they stack, and stop at zero generic);
- one Medallion on a {W} spell still costs {W}.

**W4. "Self" works on activated abilities too.** The Lonely Mountain reduces one of its own abilities. Put the self-position modifier on the object it changes: on the card for a spell, on the ability for an activated ability. Only the spell case is coded in part 1, but the schema shape must not need changing in part 2.

**W5. X.** The same rulings settle it (level 2, in INT-14): "If a spell you cast has {X} in its mana cost, you choose the value of X before calculating the spell's total cost." So a generic reduction applies after X is announced, and can lower the X part. Do that in part 1 if the engine has {X} in mana costs, with a test. If it doesn't, say so.

**W6. "Costs three mana" effects** (Trinisphere: 601.2f "effects that directly affect the total cost") are out of scope. Reject them by name if anything can express them.

## Part 1 code
As the walkthrough's part 1, with W2–W6, including its planned tests and the W2/W3 tests. Every scenario test runs `FuzzTests.ValidateState` and replay equality. Add one more test, unrelated to costs (Second Opinion): two Corpse Knight-style watchers ("another creature you control enters") entering in one event each trigger for the other (603.6a, INT-4), so each opponent loses 2. If no card can make them enter together, use the simultaneous-entry setup from the INT-4 tests. Add the fuzz pool shapes, with reach counters, and publish the checker if its smoke stage changes (it will: it stocks `Costs.Total`). The I11 extension for `Costs.cs` goes to DECISIONS with the next ID.

## Queue note (no work now)
From the compiler's report `fb9e670`:
- a `stats` field in `watcherSource` ("another creature with power 2 or less enters": 8 sentences);
- an optional ("you may") slot in triggered abilities, the most common unread word in its new triggers.

## Report
Same layout as last time:
- gates line, capabilities diff, schema diff exit code;
- per-commit ablation (undo the increases-first order; undo the floor; undo the newcomer check for the two Knights);
- the new checker folder and its line on the compiler's `fb9e670` output;
- the deck line (cite this ruling: 13/79, 12/76, 13/77) and corpus 1404/32643, 50/652, 37/220;
- 2–3 Magic scenarios.
