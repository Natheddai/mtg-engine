# Engine ruling — commander trigger events (708cf4d, 0.3.26, schema v0.19) → approved; next: tokens and attach from triggers + the "you may" walkthrough (milestone 1, slice 3)

Reviewer model: Claude Opus 5.5 · Date: 2026-12-03 · **Builder model: Opus** (new effects in triggered abilities, a token with its own abilities, and a walkthrough for a new decision type). Fresh chat. Roadmap: **milestone 1**, "What's left of milestone 1" items 3 and 4 (Vrondiss, Frodo).

**In plain terms:** bushido, enrage and "enters or attacks" work. This slice builds:
- what Vrondiss's and Frodo's triggers **do**: create a 5/4 red and green Dragon Spirit that sacrifices itself after it deals damage, and attach a chosen Equipment to Frodo;
- a fix for the card checker, which wrongly fails 27 correct spells;
- a written plan, with no code yet, for "you may". Both triggers say "you may", and that needs a new kind of question to the player, which always gets a design read first.

It costs one Opus session. Nothing is needed from the user.

## Verdict on 708cf4d
- CI `test` and `lint` success on `708cf4d`; `lint` on `71029c5` (report only). Ruling `684f7ce` committed verbatim (byte-compared). The code tree of `708cf4d` is `be8fbc9` plus `dist/` and HANDOFF.
- **T2 read** of `DetectBlockTriggers`, `DetectDealtDamage`, `TriggerDef.On`/`orOn` at every detection site, and the triggered pump:
  - 509.3a/c/f: once per blocker, once per blocked attacker, read live right after the logged declaration;
  - 603.2c: once per recipient per damage group, detected before SBAs;
  - 603.2g: only damage actually dealt;
  - the pump goes through the one activated-pump path (400.7).
  It matches the ruling. Deviations 1–3 accepted; O-28 noted.
- **Code-level ablations** (in a copy, `only Test_CT_`): removing the `DetectDealtDamage` call fails the Vrondiss and checker tests; making the block watchers look in the wrong zone fails both Konda tests. 4 failures in all, each with the right message.
- The 1000-game digest is identical to 0.3.25. Checker 0.3.26: `sha256sum -c` passes; relayed with the contract (0.3.24 removed).
- Your finding 1 (`be8fbc9`), caught before the push: good. That's what the checker exists for. **But it has a second gap you didn't hit, and that is item 1 below.**

## This slice (0.3.27, schema v0.20 if the vocabulary changes)
1. **Checker bug, first commit.** Found by the compiler (`095205a`, finding 1) and reproduced by the reviewer on 0.3.25 and 0.3.26. The spell smoke stage of `check-card` compares damage with the card's fixed `EffectValue`, never with a computed amount (`CheckCard.cs` around lines 1422, 1425 and 1438; the life, draw and other spell checks probably too). The engine resolves correctly, but the checker fails the card:
   - Dogpile: "player 1 life 20 != 19 after targeted damage" (no attackers, so 0 is right);
   - Spitting Earth: "damage amount 5 != 1" (five Mountains, so 5 is right).

   That hides 27 correct corpus cards. Compute the expected value with `Amounts.Evaluate` on the state just before resolution, for every spell check that compares an amount. Test with three computed-amount spells (count, greatest, a 0 result). Per-commit ablation.
2. **`createToken` in a triggered ability** (it's in `effects` but not `effectsImplemented`). The token's `colors` slot (since 0.12) must give the token those colours (111.3; **R-2**: check whether it already does, and test either way). Vrondiss's token: a 5/4 red and green Dragon Spirit with flying.
3. **A token with its own abilities** (111.3: the creating effect defines the token's text). A slot on `createToken` that takes the same ability list a card has, validated by the same tables, so there is one ability vocabulary. Vrondiss: "When this token deals damage, sacrifice it." That needs:
   - the existing `dealsDamage` self trigger, on the token;
   - **a `sacrifice` effect on `self`** (701.21a), general for any triggered ability ("sacrifice it", "sacrifice ~"). A sacrifice that needs a choice ("sacrifice a creature") is an open item, not this slice.
4. **`attach` in a triggered ability** (in `effects`, not implemented). 701.3a–c: it can't attach to something it couldn't equip; it does nothing if it's already attached there; a new timestamp. 301.5c: an Equipment can't equip itself. Frodo: the **attachment** is the target ("target Equipment you control with mana value 2 or 3") and `to` is the source. If the selector can't express a mana value of 2 or 3, add that range field, generally (it filters anything with a mana value).
5. **"You may": walkthrough only, the last part of this slice, then stop.** 603.5: the ability goes on the stack whether or not its controller means to use the option, and the choice is made on resolution (608.2d). Design it as **one general yes/no decision for every optional effect**, not one per card. Say whether `CommanderZoneChoiceRequest` (903.9b, a "may" too) becomes a case of it, or stays as it is and why. Say how a "no" is logged (I8) and replayed, what bots see, and the version impact. Until it's built, items 2–4 are tested without "may", and Vrondiss and Frodo stay unsupported (the compiler will refuse their "you may"). Name that in HANDOFF.

**Tests:** Vrondiss's token created by a test enrage trigger: colours, flying, 5/4, and it's sacrificed after dealing combat damage. A token's triggered ability fires and is logged like a card's. Frodo-style attach: a mana value 2 Equipment attaches; a mana value 4 one is not a legal target; already attached does nothing; an Equipment creature can't be chosen to equip itself. Every scenario with `ValidateState` and replay equality, and per-commit ablations; the digest stays (state it); `BLOCK_MAP` current.

**Last code commit:** republish the checker as `dist/engine-checkcard-0.3.27`. Then the walkthrough (docs only), then the report.

## Report
The usual template, plus 2–3 Magic scenarios. For example: Vrondiss is dealt damage, a 5/4 red and green Dragon Spirit with flying appears, attacks, deals damage and is sacrificed. And: an Equipment with mana value 3 is attached to a creature by a trigger, then attached again to the same creature, which does nothing.
