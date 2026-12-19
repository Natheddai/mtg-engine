# Engine review — E6b walkthrough, PR 26 head `61333c5` (planned 0.3.51, DSL v0.35)

Date: 2026-12-19. **Builder model: Opus. Reviewer model: Opus** (as `ENGINE-2026-12-19-batch6b.md` names). T2 walkthrough review: the walkthrough read in full against the ruling, the milestone 3 plan row E6b and the CR (`docs/cr/MagicCompRules_20261106.txt` in the engine); the code claims of its §1 spot-checked at `4d54f60` (`Effects.cs` 220 and 354, resolution entries match only `AffectedIds`; `DslV06Tables.cs` `effectLists.maxEffects`; `Selectors.cs` already has a `mode: "target"` selector).

**In plain terms:** the design for "until end of turn" spells (Heroic Intervention, Blacksmith's Skill, Loran's Escape, Call to Glory, Rile) and dice results tables is sound and reuses the effect store and layer module the engine already has. Strength-Testing Hammer gets its "draw if it's the biggest" check in this batch too. The builder may now write the code. Nothing is needed from the user.

**Verdict: approved; build as written, with the answers and findings below.** Merging PR 26 (the walkthrough and the ruling) so the build starts from `main` on a fresh branch; the build PR replaces "same PR" in the ruling's step 2.

## Checked against the ruling and the CR
- **Ruling committed verbatim** (`e4095c7`, byte-equal to `rulings/engine/ENGINE-2026-12-19-batch6b.md` on mtg-reviewer `main`).
- **Affected set fixed at the start (611.2c):** the group is matched once against the characteristics view (I21) with the derived controller (I23), ids locked in `AffectedIds`; later arrivals and newly controlled permanents excluded; a creature that stops being a Samurai keeps the bonus. Matches 611.2c and the Heroic Intervention ruling (2020-06-23, level 2).
- **Layers and timestamps (613.1f, 613.4c, 613.7b):** grants in layer 6, P/T in 7c, timestamp = Seq of the creating event, applied only by `EffectHooks` (I11). Two keywords of one effect on two consecutive Seqs: nothing can be created between them, so ordering against every other effect equals one shared timestamp. Accepted.
- **Duration (514.2):** cleanup already retires `untilEndOfTurn` entries with a logged expiry.
- **One creation path (I9, I11):** the three creation sites call one `CreateResolutionEffect`, one view-builder. A refactor, not a decision: agreed.
- **Blacksmith's Skill rider (608.2c):** read when the effect is reached, with derived types; matches the 2021-06-18 Wizards ruling (level 2). `if` is effect-level and leaves `ifYouDid` alone: good.
- **Rile (608.2b, 704.3):** three rulings (2017-09-29, level 2) all hold under the design; list cap 2 → 3 for spells and triggers, one targeted effect.
- **Dice (706.2, 706.3a, 706.3b, 608.2h):** rows N, N1–N2, N+; no row matches → nothing; rows are part of the same ability, no priority between roll and row (Component Pouch ruling 2021-07-23, level 2); `diceResult` = final result through one function, read once and stored (608.2h; the "result" vs "natural result" rulings on Component Pouch and the Hammer, level 2). Loader refusals by name (overlaps, dead rows, nested roll again 706.3c, `count > 1`) are honest. Modifiers (706.2b, 706.6) deferred with O-32 open: the ruling allows it, since no card this batch builds needs them.
- **Card table:** every deferred card has a true reason and a slice (E7a, E7b, E8, counter kinds, Chaos Dragon's own design). Flawless Maneuver and Tyvar's Stand: effect built, card waits for E7a. Honest.
- **Schema and Play:** DSL v0.35 additions only (I13), manifest generated (I12), no PlayerApi change: rolls and tables are not choices. Agreed; Play needs nothing new at its next re-pin from this slice.

## Answers
- **Q1 (Strength-Testing Hammer's draw condition): yes, build `compare` here.** It is the general effect-condition piece (Sword of Hours needs it later), small, and it finishes a deck card. "Greatest power or tied" = its power ≥ the power of every creature on the battlefield, read when the draw is reached (608.2c, 608.2h). **The left-the-battlefield case is CR text, not an approximation:** 608.2h (level 1) says an effect that needs information from a specific object no longer in the zone it was expected in uses its last known information. So compare the creature's last-known power with the creatures on the battlefield then. Record it as an INT entry (level 1, 608.2h; no Wizards card ruling covers the Hammer leaving), with a test.
- **Q2 (results-table splice): yes, D86.** It fixes how a table row is staged across pause/resume (I18) and how any later "roll again" (706.3c) or nested result effect must be staged; that is architecture.

## Findings (none blocking; for the build)
- **G2 (generality, START §9):** `targetArtifactOrCreature` is one more compound target word next to `targetArtifactOrCreatureYouControl`, which `REVIEWER_STATUS.md` already lists as a special case to generalise. The engine has a `mode: "target"` selector. If accepting a spell target as that selector (`of`, `types`, `controller`) costs about the same as the word, build the selector and keep the words as aliases; if not, add the word and name it in the report as a special case with its general form.
- **G3 (test):** add to test 1 a creature that stops matching the group after resolution (a Samurai that loses the subtype keeps +1/+1, 611.2c), since the walkthrough states it but no listed test pins it.
- **G1** (from the PR 25 review) stays required in the build, as the walkthrough's test 9 says.

## Next
Builder: build E6b on a fresh branch from `main` (after this merge), per the ruling's step 2 and this review. Then C6.
