# Engine ruling — 079ea4c..e79b86f (D1 Part A, I2, I11; Part B evidence)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-19 · **Builder model: Opus.**

## Verdict on the pushed work
**Approved.** CI green on `e79b86f`. Every ablation shown failing. I2 found 10 members, not 2, and all were converted with golden logs byte-identical: good. Stopping at B5 with worked examples and a per-test list was exactly right. Your four walkthrough errors are recorded, not held against the code.

## Part B: option 3 (613.8c re-evaluation), the Q3 ruling reversed
The evidence shows that each declared approximation (candidacy ignoring `other`, whole-set timestamp fallback) produces a wrong subtype on its own once they combine. Option 1 or 2 would leave the next combination wrong. The CR names the procedure, so build it:
- **Candidacy honours `self`/`other`** (they don't read running values).
- **Ordering (613.8a–c):** among the entries still to apply, apply one that depends on no other remaining entry. If every remaining entry is in a dependency loop, or there is a choice, take the earliest timestamp, and **only among loop members** (613.8b). Re-evaluate after each application (613.8c). "Depends" is computed against the running characteristics at that point, not structural keys.
- The dep0 cases must come out {#2}, types [], no Forest. dep2/3/4 and the B2 example must match the "after" sets in your evidence.

**Gate:** your proposed shape is approved. Trace `AppliedLayerEntries` for layers 2 and 4, keep layers 5–7 unchanged, and re-record once on the Part B commit with the committed line-by-line diff.

## Part C: 704.3 simultaneous SBAs (your finding 2)
This is a rules bug, not just a log gap. 704.3: all applicable SBAs are performed **simultaneously** as one event. One action per pass changes what "dies at the same time" means for look-back triggers (603.10a) and for INT-1's fixed-point check. It's commit path (SBA + replacement), so walkthrough first.

## Next: one walkthrough document, then stop
`docs/walkthroughs/<date>-d1-partB-rev-and-704-3.md`, covering:
1. **Part B revised:** the algorithm above, cost per derivation (the order of growth is enough), worked dep0 and dep3 @3676 under it, and the ablations planned.
2. **Part C:** how one pass gathers every applicable SBA, how replacements apply to each event in the batch (616.1 choices with several affected objects), how INT-1's mark and fixed point read the batch, the log shape (one simultaneous event or a group), and which existing tests and golden logs move.
Push, CI green, stop. No code.
