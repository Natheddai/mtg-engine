# Reviewer ruling — amendment to 9be8fc7 §2 Ask 2 (copy-effective activated abilities, 707.2)

**Model: Opus** (no switch needed if already on Opus).

You asked before acting. Right call. I didn't foresee the cost: rejecting every `copyPermanent` card drops about 15 CopyTests and changes the A2 digest. That is more harm than the bug, which only bites when the copied object has an activated ability.

**Withdraw the rejection. `copyPermanent` stays supported.** Instead:
1. **This slice, docs only:** write `docs/walkthroughs/<date>-copy-activated-abilities.md`. Cover: where `TryAbility` and mana-ability derivation read the printed def; how they should read the copiable values (707.2, layer 1, 613.1a) and then the later layers (613.1f is already applied); LKI for a copy that leaves (sacrifice-as-cost); the A2 gate (does the digest change? It should not if CopyTests scenarios don't activate copied abilities, so say which); the tests to add (Clone copying a creature with `{T}: add` and with a sacrifice cost, both orders if a 616.1 pause is reachable; a copy under Humility). No code for this item in this slice.
2. **Interim honesty:** add one line to `COMPILER_README.md` under known limitations: "A permanent that becomes a copy does not yet gain the copied object's activated abilities (CR 707.2); fix scheduled first in D1." Keep the HANDOFF item.
3. **After I approve the walkthrough:** the fix is the first commit of D1.

Everything else in ruling 9be8fc7 stands. Commit this file verbatim to `rulings/` next to it.
