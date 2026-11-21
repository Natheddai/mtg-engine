# Engine ruling — 2250e1f..bbb17b2 (slice E2)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-21 · **Builder model: Opus** (the sweep touches mana, priority-adjacent checks and triggers).

## Verdict
**Approved.** CI green on `bbb17b2` (and on `87de65e`, `386b36e`). Every INT-5 and 301.5d ablation fails as required, and the both-orders test runs inside one combat damage step with 3 players. Finding and separately fixing your own B2 bug (`386b36e`) and the pre-existing enters-source bug (`7a205ad`) was exactly right. Deviations 1–3 accepted; deviation 2 keeps the main RNG stream, which is the right instinct.

## Ask 1: stored-controller sweep first (one slice), then the C walkthrough
Three bugs of this class in two slices say it's systemic, and each one silently gives a stolen permanent to the wrong player. Fix the class, not instances:
1. **Inventory:** every read of `ControllerIndex` / `SourceController` outside appliers, LKI construction and the layer-2 derivation itself. For each, what it should read (live derived controller; S0/LKI derived for look-back) and the CR line (e.g. 702.15b lifelink: the source's controller; 702.21a ward; 702.11 hexproof; 106.4/605 mana abilities of permanents you control; 503/513 upkeep/end-step "your" triggers).
2. **Fix each.** One test per site, using a stolen permanent (`gainControl`), plus one ablation per site group.
3. **New invariant I23:** outside the allowlisted places (appliers, the layer-2 derivation, LKI construction), no code reads `ControllerIndex` directly; everything goes through `DerivedController`. Pin it with an IL scan and a decoy, like I20–I22.
4. Fuzz: add a `gainControl` card to the pool if it isn't there, with a reach counter `stolen`.

Then the C walkthrough (enters-tapped family + replacement scope), and stop.
