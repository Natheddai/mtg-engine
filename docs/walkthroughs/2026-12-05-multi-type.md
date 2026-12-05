# Walkthrough — cards with more than one card type (ruling dc1d3cf, step 1)

Status: **design only, no code.** For review before the slice that builds it. Engine 0.3.32 / schema v0.24.
CR text read from `docs/cr/MagicCompRules_20261106.txt`.

**In plain terms:** the engine stores a card's types as a list already, and almost everything that runs during a game
(combat, layers, targeting, "destroy target artifact", equip) already asks "does it have this type?". What blocks an
Artifact Creature is the front door: the loader turns the list into a single "kind" and refuses any card whose list has
more than one entry. The plan is to drop that single kind, answer "is it a creature / a land / ..." from the list, and let
the manifest say which combinations work. Two real rules gaps open up once such cards exist (a Land Creature tapping for
mana the turn it arrives, and the card-check smoke driver), and both are fixed in the same slice.

Verified = read in the code or CR at `origin/main` 5c56424; Suspected = expected, not yet run.

## 1. Loading: from one `Kind` to a type set

**Where `types` is read today (Verified).**
- `Dsl.cs:665-677` reads the `types` array into `types` (a list) and `typeSet`. `CardKind kind` is set only when
  `typeSet.Count == 1` and the one entry is in `DslVocabulary.CardTypeKinds` (`Dsl.cs:205-210`); anything else gets
  `bad = "type set [...] not implemented in Phase 2"`. The full list is still stored: `CardDefinition.Types`
  (`Dsl.cs:879`, `new List<string>(types)`).
- The v0.6 checker blocks it a second time: `DslV06.cs:72-74` fails any set with more than one distinct type ("multi-type
  cards not implemented", Unimplemented) before the loader sees it. *(Corrected in step 2: the first version of this line named
  `DslV06Tables.cs:339`, which is `createToken`'s `types` slot, not the card's.)*
- The schema does **not** block it: `card-dsl.v0.24.json` card `types` is `minItems: 1` with no `maxItems`.

**Change.** Remove `CardKind Kind` from `CardDefinition` and the `CardKind` enum. The single source is `Types` (always set
by the loader; the two `new CardDefinition(` sites are both in `Dsl.cs`). The predicates in `Cards.cs:341-345` become
"has this printed type": `IsLand => Types.Contains("Land")`, likewise `IsCreature`, `IsArtifact`, `IsEnchantment`; new
`IsInstant`; `IsSpell` (instant or sorcery) unchanged in meaning. These read the **printed** definition; every in-game
check keeps reading the derived view (`EffectHooks.DerivedTypes`, I10/I21), as it does today.

**Accepted type sets.** Any non-empty set drawn from the four permanent types we have (Artifact, Creature, Enchantment,
Land; 110.4), e.g. Artifact Creature, Enchantment Creature, Artifact Land, Artifact Enchantment, Land Creature (Dryad
Arbor), Artifact Creature Land. Instant and Sorcery stay single-type (every real card combining them with another type is
Kindred). Duplicates in the list are a Structure rejection. Order is kept as printed (it is the type line).

**Every site that switches on `Kind` (grep `CardKind\.` in `src/MtgEngine`: 18 hits in 3 files; 14 outside the
vocabulary table; plus 9 in tests).**

| Site | Today | Meaning after |
|---|---|---|
| `Cards.cs:341-345` (5 predicates) | `Kind == X` | has type X (printed) |
| `Dsl.cs:205-210` `CardTypeKinds` | name → enum | a closed name set (`CardTypes`); manifest `cardTypes` unchanged |
| `Dsl.cs:674-677` | single kind or reject | type-set rule above |
| `Dsl.cs:709` P/T required | `kind == Creature` | has Creature (an Artifact Creature needs P/T) |
| `Dsl.cs:785` replacement on spell | Instant or Sorcery | unchanged (`IsSpell`) |
| `Dsl.cs:813`, `:956` clone shape | `kind == Creature` | **exactly** `[Creature]`; the constraints `spellBodyNotOnArtifact/Enchantment/Land` already forbid a spell body on the others (`types[*]`), so Phyrexian Metamorph-style cards stay Constraint |
| `Dsl.cs:833` / `:1122` / `:1608` `TrySpellEffect` kind | passes the kind through | pass `IsSpell`/instant flag instead |
| `Dsl.cs:1698` token def | `CardKind.Creature` | `Types = ["Creature"]` (createToken stays creature-only, §4) |
| `Engine.cs:2604` `CanCastNow` | `Kind == Instant` | `IsInstant` |

Sites using the predicates (`IsLand` 8, `IsCreature` 7, `IsArtifact` 2, `IsEnchantment` 1, `IsSpell` 2 in the engine), each
checked: `Engine.cs:1761` (a land is played, not cast) and `:3279/3289/3296` (no cast offer for a land) become exactly
300.2a/305.9 for an Artifact Land; `:2587` PlayLand accepts it; `:3271` offers PlayLand; `:3569` the permanent-spell arm
already takes any of the four; `:2398` token check; `:3827/3849` and `Describe.cs:485` copy shapes; `EngineActivated.cs:626`
(LKI keyword read of a gone source, printed: an Artifact Creature counts, correct). None needs "the main type".
Fallbacks that synthesise a type from `Kind` when `Types` is empty (`Effects.cs:88-89`, `Costs.cs:179`,
`PlayerApi.cs:263`) are removed; `Types` is never empty after load (a test pins it).
Tests: `CheckCard.cs:113-125` switches on `Kind` for the smoke driver; it becomes an ordered check: has Land → land smoke
(305.9 wins), else has Creature → creature smoke, else instant/sorcery → spell smoke, else artifact/enchantment smoke. The
other 3 test uses (`EnchantmentTests`, `AeEquipmentTests`, `GTests`) are single-type assertions and move to `Types`.

## 2. Characteristics and layers (613.1d)

- **Printed types feed layer 4 already as a list (Verified):** `Effects.cs:84` `PrintedTypes` returns `def.Types`; the
  layer pass applies `changeTypes` with `ChangeTypes(cur, remove, add)` (`Effects.cs:353/367/446`, add skips a duplicate).
  So an Artifact Creature enters the layer pass as `[Artifact, Creature]` with no change.
- **"Is a creature" is derived already:** `IsCreatureDerived` (`Effects.cs:483`) = derived types contain Creature;
  combat, summoning sickness, SBAs 704.5f/g, targeting and selectors all read it or `CharView.Types`. 300.2: such an object
  "combines the aspects of each" type, which a set gives with no main type.
- **"Is no longer a creature"** (`removeTypes: [Creature]`) leaves Artifact, Enchantment, Land in place (205.1b form). It
  then has no P/T (208.3; 208.3a: P/T effects still exist but do nothing); 704.5f/g stop applying; an attached Equipment
  becomes unattached by 704.5n (already wired, `EngineAttach.cs:39`).
- **"Becomes an artifact creature"** (addTypes) keeps the object's other card types because 205.1b says so for that phrase
  (and for "in addition to its other types" and "is still a [type]"). *(Wording corrected per ruling 5d9d7e3.)* 205.1a's
  set form ("becomes an X", replaces all card types) has no node today (`changeTypes` is add/remove only); the compiler can
  write it as `removeTypes` of every other type in `cardTypes` plus `addTypes`, which is exact for our closed list. *(Not
  accepted by ruling 5d9d7e3: it breaks silently when more types arrive. 205.1a's set form stays a named gap, O-38.)*
- **613.8 dependency** needs no change: applicability is decided on the types as they stand in the pass (O-7 caveat
  unchanged). Multi-type objects make 613.8a(b) dependencies reachable from printed cards, which is why §6 has both-orders
  tests.

## 3. Rules that depend on types

| Rule | Behaviour | Where | Status |
|---|---|---|---|
| 301.5c | An Equipment that is also a creature can't equip; it can't equip itself | `LegalEquipHost` (`EngineAttach.cs:16-21`): `!et.Contains("Creature")`, `h.Id == e.Id` | Code exists; **untested** (O-30). Equip still activates (702.6a) and does nothing on resolution (701.3b) |
| 704.5n | Equipment that becomes a creature while attached becomes unattached | `EngineAttach.cs:39` | exists; new test via a creature-Equipment |
| 300.2a, 305.9 | Artifact Land: played as a land only, never cast | `Engine.cs:1761`, `:3279/3289/3296`, `:2587` | falls out of `IsLand` = has Land |
| 305.1, 116.2a | it uses the land drop | PlayLand path | unchanged |
| 601.2a, 608.3 | Artifact/Enchantment Creature cast as a creature spell (sorcery timing) with all its types on the stack, enters with all of them | `Costs.SpellView` (`def.Types`), `Engine.cs:3569` | falls out |
| 302.6, 602.5a | **A Land Creature's mana ability can't be activated while summoning sick** | `ActivateMana` (`Engine.cs:1716`), offers `Engine.cs:3305`, `EngineAffordable.cs:88` | **gap (Verified by reading):** the land-mana path never checks 302.6 because no land was a creature. Add the `IsCreature && IsSummoningSick` check (haste aside) at the one activation site and both offer sites |
| selectors | `types: [Artifact]` matches an Artifact Creature; `notTypes: [Creature]` ("noncreature", Ossification-style) excludes it; `anyTypes` | `Selectors.cs:123-125` (`All`/`Any` over `View.Types`) | falls out |
| 205.3d | subtypes must belong to one of the types | flattened `SubtypeTable` (no per-type check today) | unchanged; not a regression |

## 4. The DSL and the contract

- **Schema:** no change needed. `types` is already a list without `maxItems`; `schema-diff` of v0.24 against itself is
  trivially ok, and I13 bumps only when the diff tool says `versionOk: false`. **Recommendation: no schema cut; DSL stays
  0.24, engine 0.3.33.** (Question R1.)
- **Manifest (C3 for the compiler: support is read only from it):** `v06.cardFields`'s `types` today says nothing about
  length (the `ImplLen: 1` lives in the checker table only). New key `v06.cardTypeSets`:
  `{"combinable": ["Artifact","Creature","Enchantment","Land"], "alone": ["Instant","Sorcery"], "since": "0.3.33"}`,
  generated from the same table the checker reads (I12). `cardTypes` stays the six names.
- **Not in this slice, named:** `createToken` `types` keeps `implLen: 1` (artifact creature tokens such as Thopter or
  Construct are a token-vocabulary slice); Kindred stays a gap: `Kindred` is not in `cardTypes`, so a "Kindred Instant —
  Goblin" is still rejected with the reason "type 'Kindred' not implemented" (it needs 308.1's casting rule and 205.3m
  creature types on a non-creature). Planeswalker and Battle unchanged (not in `cardTypes`).

## 5. The four decks and the corpus

- **Deck cards (Suspected, from the ruling; the engine side holds only the compiled lines):** Ancient Den (Dáin, Frodo;
  Artifact Land), Sky-Blessed Samurai and Sunblade Samurai (Slow Samurai), plus the 9 others the ruling counts. The vendored
  decks (`src/MtgEngine.Tests/decks/`) list them as `compiler_unsupported` / `Unimplemented`, with no card data, so the
  engine can't count them; whether each then passes depends on its other abilities.
- **What the compiler should expect at re-pin:** the manifest gains `cardTypeSets`; the `dsl` stamp is unchanged (no cut);
  cards whose only blocker was the type set move to supported under `check-card`; Kindred and multi-type tokens stay
  rejected with named reasons. About 1,600 Commander-legal cards (ruling's figure) are reachable in principle; the
  compiler's coverage delta is the measure.

## 6. Tests planned

All scenario tests call `FuzzTests.ValidateState` and assert replay-from-log equality.
1. **Loading:** each accepted combination loads (`Types` as printed, predicates true for each); Instant+Artifact,
   a duplicate type, and `Kindred` are rejected with their reasons; check-card and the v0.6 checker agree on every row.
   The manifest oracle test covers `cardTypeSets`.
2. **301.5c (O-30):** an Artifact Creature — Equipment with equip: activating equip resolves without attaching; also via a
   triggered `attach` (the O-30 case). **Ablation:** drop `!et.Contains("Creature")` → it attaches; the test fails.
3. **704.5n:** a non-creature Equipment attached, then a layer-4 effect adds Creature → unattached. Ablation: the existing
   `NoSba704_5n` flag.
4. **305.9:** an Artifact Land in hand gets a PlayLand offer and no cast offer; a cast request is rejected (I15).
   Ablation: `IsLand` read as `Types[0] == "Land"` (Ancient Den prints Artifact first) → a cast offer appears; the test fails.
5. **Cast as a creature:** Artifact Creature and Enchantment Creature cast at sorcery timing, on the stack with both types,
   enter with both; "destroy target artifact" and "destroy target enchantment" can target each; `notTypes: [Creature]`
   excludes them. Ablation: selector `types` matched against the first type only → a target is missing.
6. **302.6 on a Land Creature:** tapping it for mana the turn it entered is rejected and not offered; with haste or next
   turn it works. Ablation: remove the new check → the test fails.
7. **Layer 4, both orders (616.1 does not apply; 613.8 does):** on a printed Artifact Creature, A = "artifacts you control
   are also enchantments" and B = "creatures you control lose the artifact type". A depends on B (B changes what A applies
   to, 613.8a(b)); B does not depend on A. Result with either timestamp order: `[Creature]`. And "is no longer a creature"
   on an Artifact Creature: keeps Artifact, has no P/T (208.3).
8. **Fuzz pool:** a `MultiTypeTests.FuzzLoad()` with one card of each new combination (Artifact Creature, Enchantment
   Creature, Artifact Land, Artifact Enchantment, Land Creature, an Equipment Creature). Adding cards to the pool moves the
   fuzz digest; I'll show, as last slice, that the 1,000 games with the new cards excluded reproduce the old digest.
9. Gate 1 and gate 2, contract refreshed (`capabilities.json`, `COMPILER_README.md`), `capabilities` diff stated.

## Questions for the reviewer
- **R1.** No schema cut (DSL stays v0.24; the manifest gains `cardTypeSets`), or cut v0.25 so the compiler's stamp marks
  the change?
- **R2.** Remove `CardKind` outright (recommended: one source of truth), or keep it as a derived convenience?
- **R3.** The 302.6 mana gap (§3) is fixed in this slice because a Land Creature makes it reachable. Alternatively reject
  Land Creature for now. Recommended: fix it.
