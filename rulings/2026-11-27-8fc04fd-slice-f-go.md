# Engine ruling — f5a33fc..8fc04fd (slice E) → slice F: Adventure code

Reviewer model: Claude Opus 5.5 · Date: 2026-11-27 · **Builder model: Opus** (decision type, resolution destination through `AppendReplaced`, characteristics view: all on the walkthrough list).

**In plain terms:** slice E is approved: tokens now cease to exist when they leave the battlefield, as the rules say. The Adventure plan is approved too, so this slice builds it. That's the mechanic on Bofur and Glóin, where you can cast the small spell first, then later cast the creature from exile. The two Dwarves still won't be playable after this slice. Each also needs a small effect the engine doesn't have yet (Bofur's spell gives two keywords; Glóin's spell hits each creature your opponents control; Glóin adds mana at your first main phase), and those come next. The slice costs one Opus session and touches the engine's most delicate code, so the reviewer does a full read afterwards. What could go wrong is the card ending up in the wrong zone, or being castable when it shouldn't be; the tests and scenarios cover each case. Nothing is needed from the user except the scenario check.

## Verdict on 8fc04fd (slice E)
**Approved.** CI green on `d81d54b` (`test`, `lint`); `3ccb4e5` shares the push (local gates shown); `8fc04fd` is the report (`lint` only). Ruling verbatim. The E1 ablation fails both key tests. D45 (111.8) is a reasonable declared approximation: no shipped effect moves a token twice. The floating-mana pin is good. **The CR 106.4 correction is right:** 500.4 doesn't govern the pool; my citation was wrong. E3 is clear. Finding 1 was caught by the local gate before the push, which is the point of running it.
**Deck line:** the compiler's real numbers (compiler + engine checker, `output/v06/deck-report.md`, engine 0.3.11) are **Dain 5/79, Frodo 0/76, Vrondiss 3/77**. Use these from now on, and say which compiler report they come from.

## Walkthrough answers
- **Q1: Adventure first, with test cards (your plan).** The three vocabulary items are slice G, next. Bofur and Glóin load when both are in.
- **Q2: any permanent card, not only Creature.** CR 716 places no type restriction on the normal characteristics, and Adventures have been printed on non-creature permanents (mtg.wiki "Adventure", level 4, persuasive only). Add one test with an enchantment adventurer test card. The constraint stays "the normal card is a permanent card."
- **Q3: accept I17's shortcut as a declared approximation.** The level-2 ruling says the copy is exiled as it resolves and then ceases as a state-based action. Record a DECISIONS entry (next ID) naming the gap (no "card put into exile" event for the copy; no shipped trigger watches exile), and pin it with a test.
- **Q4: the controller, settled at level 1.** CR 716.3d: "its controller exiles it. For as long as that card remains exiled, that player may play it." "That player" is the controller. Cite 716.3d; no ruling needed.

## INT-8 (record in `docs/cr/INTERPRETATIONS.md`, level 2 unless noted)
Wizards' release-notes rulings dated **2026-06-29**, printed on Bofur, Reliable Guardian // Concerted Care (The Hobbit). The reviewer read them on third-party pages that reproduce Gatherer's rulings: https://mtg.wtf/card/hob/215a/Bofur-Reliable-Guardian and https://www.cardtrader.com/en/cards/401209. If you can reach Scryfall or Gatherer, prefer that URL and say so.
- If an adventurer card ends up in exile for any other reason than by exiling itself while resolving, it gives no permission to cast it.
- A copy of an Adventure spell is exiled as it resolves, then ceases to exist as a state-based action; it can't be cast as a permanent (your Q3 approximation).
- Casting a card as an Adventure isn't casting it for an alternative cost.
- If an object becomes a copy of an object that has an Adventure, the copy also has an Adventure (matches 716.2b, level 1).
- **Countered or fizzled → graveyard, no permission:** level 1, CR 716.3d. The exile happens only "as it resolves". No separate ruling needed.

## Scope (as the walkthrough, with the answers above)
§1–§7 as written: schema v0.13 `adventure` field, the `AsAdventure` stack flag, `CastAdventure`, the resolution exile destination carried through `ResolveSpellTail` (fresh at resume, I18), `ExilePermissions` with `PlayPermissionGrantedEvent`, copies, the 616.1 both-orders test on the stack→exile move, and the three ablations. Contract: new schema + schema-diff, regenerated capabilities, a `COMPILER_README.md` section (`layout: adventure` implemented, the field shape, and which characteristics apply where). Publish a new checker build (`dist/engine-checkcard-<version>/`) because the tables change.

## Report (as ruling 5a5c02b §5)
Plus the real deck line above (unchanged by this slice), and **Magic scenarios (2–3) in plain terms**, e.g. "You cast Concerted Care (the Adventure half) on your creature; it resolves. Engine: the card is in exile, and you may cast the creature from there later, but not Concerted Care again." and "Your Concerted Care is countered. Engine: it goes to your graveyard; you can't cast the creature from exile."

One slice: push, CI green, stop. The reviewer does a full read (T2).
