# Engine ruling — tokens from triggers (56523e8, 0.3.27) approved; "you may" walkthrough (55a36c4) approved with changes; next: triggered targets + attach (0.3.28), then "you may" (0.3.29)

Reviewer model: Claude Opus 5.5 · Date: 2026-12-03 · **Builder model: Opus** for both slices (each adds a decision type). Fresh chat each. Roadmap: **milestone 1**, "What's left of milestone 1" items 3 and 4 (Vrondiss, Frodo).

**In plain terms:** Vrondiss's Dragon Spirit appears, fights and sacrifices itself, and the card checker no longer fails the 27 correct spells. Your plan for the two new questions to the player is approved, with four corrections. It's built in two slices, back to back, with no further design read in between:
1. "Which one?": a triggered ability that chooses a target, so Frodo can attach an Equipment.
2. "Do you want to?" (you may), so Vrondiss and Frodo become fully supported.

Each costs one Opus session. Nothing is needed from the user.

## Verdict on 56523e8 (0.3.27)
- CI `test` and `lint` success on `55a36c4` (its code tree is `56523e8`'s); `lint` on `0dd2077` (report only). Ruling `708cf4d` committed verbatim (byte-compared). `56523e8` = `03ec5f9` plus `dist/` and HANDOFF.
- **Checker fix confirmed by the reviewer** with the 0.3.27 checker on the compiler's own output: Dogpile, Spitting Earth and Torrent of Fire now pass.
- **T1 read** of the triggered `createToken` (the one token path, I19; count read on resolution) and `sacrifice` (the source only if it is still that permanent under the ability's controller, 400.7/I23; routed move, I6). **Code-level ablation** in a copy: a fixed count of 1 fails `Test_TT_TriggeredTokenCount_IsComputedAtResolution` (`expected <2> actual <1>`).
- The digest is unchanged; R-2 is confirmed and pinned (`IgnoreTokenColors`); `BLOCK_MAP` is current. Checker 0.3.27: `sha256sum -c` passes; relayed with the contract (0.3.25 removed).
- **Deviation 1 (attach not built) is right.** A target chosen as a trigger goes on the stack is a new decision (603.3d), which is on the walkthrough list. Stopping was the correct call. Deviation 2 accepted.

## The walkthrough (55a36c4): approved, with these changes
1. **A1, a target gone by resolution:** if every target of the ability is illegal on resolution, it does nothing (608.2b), so **no question is asked**. "Still asked" applies only to an ability that resolves, for example 0 tokens to create. Drop "as Arena and paper do": it isn't a rules source. Record "ask even when the effect would do nothing" as a declared approximation in DECISIONS.
2. **A1, who chooses:** cite 608.2c ("the controller of the spell or ability follows its instructions") and 608.2d, not 101.4/800.4. 101.4 is APNAP for several players choosing at once.
3. **A2, `ifYouDid`:** on **every** effect of the "if you do" sentence, not only the next one ("If you do, draw a card and you gain 2 life" is two effects). The constraint becomes: each `ifYouDid` effect needs an earlier `optional` effect in the same ability. Say in DECISIONS that "if you don't" isn't covered (open item).
4. **A4 (903.9b stays separate):** agreed. The reasons given are right: a pause inside 616.1 staging, not an effect of a resolving ability.

§B is approved as written: `AbilityTargetsRequest` with a nullable trigger id, targets chosen as each trigger is put on the stack after 603.3b ordering, removed with no legal target (603.3d, logged), and checked again on resolution (608.2b).

## Slice 4a, now: triggered targets + attach (0.3.28, schema v0.21)
1. Walkthrough §B as approved, with B3's tests and ablations.
2. **`attach` in triggered abilities:** Frodo's form (the target is the attachment, `to` is the source), using the existing `stats` selector for "mana value 2 or 3". 701.3a–c and 301.5c as in the last ruling.
3. **A small checker fix (compiler finding, `1f6416d`):** the smoke stage can't drive a "becomes blocked" / "is dealt damage" trigger on a creature with flying: "creature has a becomes-blocked/is-dealt-damage trigger but cannot attack or be blocked". Reproduced by the reviewer on Araba Mothrider (Flying, Bushido 1) with checker 0.3.27. Give the smoke stage a blocker that can block it (reach or flying). Test with Araba Mothrider and Mothrider Samurai.
4. Last code commit: republish the checker as `dist/engine-checkcard-0.3.28`.

## Slice 4b, right after (0.3.29, schema v0.22): "you may"
Walkthrough §A with changes 1–3. Its tests (A7), Vrondiss and Frodo end to end with "you may" (yes and no), and the fuzz reaching both answers. The digest stays only if no fuzz card says "you may": state it either way. Republish the checker as `dist/engine-checkcard-0.3.29`.

## Report (each slice)
The usual template, plus 2–3 Magic scenarios. For example: Frodo enters with a mana value 2 Equipment and a mana value 4 one on your side; only the first can be chosen, and it moves onto Frodo.
