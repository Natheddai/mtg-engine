# Walkthrough — cost modifiers (spells and activated abilities)

Ruling 2d60a72 ("Then: cost-modifiers walkthrough"). Engine 0.3.20 at time of writing. **Approved by ruling d4391ad with
W1–W6; §6 records those changes and wins over §0–§5 where they differ.**

## 0. Cards in scope, and what I could not confirm

Card text below is the engine's reading of the printed text. I could not fetch Oracle text in this session (the web fetch
was refused and no corpus file in either repo carries these cards), so each reading needs a check against the
compiler's corpus. Cards marked **(?)** I could not read with confidence, so I haven't designed around them.

| Card | Reading | Shape |
|---|---|---|
| Defense Grid | each spell costs {3} more to cast except during its controller's turn | increase, any caster, `turn: notCasterTurn` |
| Dragonlord's Servant | Dragon spells you cast cost {1} less | reduce, `you`, subtype Dragon |
| Dragonspeaker Shaman | Dragon spells you cast cost {2} less | reduce, `you`, subtype Dragon |
| Goblin Anarchomancer | each spell you cast that's red or green costs {1} less | reduce, `you`, colours any-of {R,G} |
| Pearl Medallion | white spells you cast cost {1} less | reduce, `you`, colour W |
| Dwarven Mauler **(?)** | — | to confirm |
| Embercleave | this spell costs {1} less for each attacking creature you control | self, counted |
| Earthquake Dragon | this spell costs {X} less, X = total mana value of Dragons you control | self, counted (sum of MV) |
| Excalibur | likewise, X = total mana value of historic permanents you control (to confirm) | self, counted (sum of MV) |
| The Lonely Mountain, Kíli, Buster Sword **(?)** | — | to confirm (activated-ability or equip cost shapes expected) |

## 1. One mechanism, as data

A **cost modifier** is one record. It works in one of two positions:

- **static**: a permanent's static ability, active while the permanent is on the battlefield and not ability-wiped (613.1f,
  read through the characteristics view, I10/I21);
- **self**: on a spell's own definition ("this spell costs … less"), read while that card is being cast (601.2f).

```
CostModifier(
  Position:   static | self,
  AppliesTo:  spell | activated,          // activated: 602.2b, the activation cost
  Direction:  increase | reduce,
  Amount:     ManaCost (fixed: generic or coloured)  |  count(Selector) × ManaCost  |  totalManaValue(Selector) as generic,
  Affected:   predicate on the spell or ability being paid for:
                colors (any-of), types, subtypes (any-of),
                caster: you | opponent | any            // relative to the modifier's DERIVED controller (I23)
                turn:   any | casterTurn | notCasterTurn,
                targets: Selector?                       // "spells that target …"; matched on the announced targets
                source: Selector?                        // activated only: whose ability, which permanents
)
```

- Counted amounts reuse the existing `Selectors` (I21: characteristics view only). `totalManaValue` sums the mana value
  of the selected permanents.
- No per-card code (I9): Defense Grid and Pearl Medallion are two records with different fields.
- **Coded first (part 1):** `static` + `self`, `spell` only, fixed amounts, generic reductions and generic or coloured
  increases, predicates `colors`/`types`/`subtypes`/`caster`/`turn`. That covers Defense Grid, Dragonlord's Servant,
  Dragonspeaker Shaman, Goblin Anarchomancer and Pearl Medallion. **Part 2:** counted and `totalManaValue` amounts
  (Embercleave, Earthquake Dragon, Excalibur), then `activated` and `targets`/`source` once the **(?)** cards are confirmed.

## 2. The cost rules (CR 2026-11-06, quoted from `docs/cr/MagicCompRules_20261106.txt`)

- **601.2f:** "The total cost is the mana cost or alternative cost (as determined in rule 601.2b), plus all additional
  costs and cost increases, and minus all cost reductions. If multiple cost reductions apply, the player may apply them in
  any order. If the mana component of the total cost is reduced to nothing by cost reduction effects, it is considered to
  be {0}. It can't be reduced to less than {0}. Once the total cost is determined, any effects that directly affect the
  total cost are applied. Then the resulting total cost becomes "locked in." If effects would change the total cost after
  this time, they have no effect."
- **118.7:** "What a player actually needs to do to pay a cost may be changed or reduced by effects. … Paying a cost
  changed or reduced by an effect counts as paying the original cost."
- **118.7a:** "Effects that reduce a cost by an amount of generic mana affect only the generic mana component of that
  cost. They can't affect the colored or colorless mana components of that cost."
- **118.7b:** "If a cost is reduced by an amount of colored or colorless mana, but the cost doesn't require mana of that
  type, the cost is reduced by that amount of generic mana."
- **118.7c:** "If a cost is reduced by an amount of colored mana that exceeds its mana component of that color, the
  cost's mana component of that color is reduced to nothing and the cost's generic mana component is reduced by the
  difference." (118.7d: the same for colorless.) 118.7e–g (hybrid, Phyrexian, snow) don't apply: `ManaCost` has none of
  those symbols, so the loader rejects them.
- **118.9c/d:** an alternative cost doesn't change the mana cost. Increases and reductions apply to the alternative cost.
- **602.2b:** "An activated ability's analog to a spell's mana cost (as referenced in rule 601.2f) is its activation cost."

**Order the engine implements:** base (mana cost, the Adventure's cost for an Adventure, 716.3a) → + additional costs
(none today; a commander-tax slot, 903.8, when command-zone casting exists) → + all increases → − all reductions, each
by 118.7a–d → floor each component at 0 → ward (see below). A generic reduction never touches coloured or colorless mana.

**Reduction order (601.2f "in any order"):** with only generic, coloured and colorless symbols and every increase
applied first, the result doesn't depend on the order: generic reductions subtract from generic; coloured ones subtract
from their colour and spill the rest into generic (118.7b/c); the floor is taken once at the end. **Declared
approximation:** no order choice is offered, the same as the fixed cost order in D29. The
both-orders test checks that two reductions give the same total in both orders. If hybrid symbols ever come in, the
choice becomes observable (118.7e) and needs a decision type.

**Ward:** the engine models ward as an added cost (D29; 702.21a makes it a trigger). Under the real
rule a reduction can't reduce a ward payment, so ward is added **after** the floor and is never reduced or increased. A
"costs more" effect doesn't apply to it either.

## 3. Every place that works out a cost today → one function

| Site | Today | After |
|---|---|---|
| `Engine.TotalCastCost` (RequestManaPayment, SubmitMana): spells, an Adventure (adventure def), cast from exile permission (716.3d) | printed cost + ward of targeted permanents | `Costs.Total` |
| `EngineActivated.TotalAbilityCost` (activation commit, AbilityManaPaymentRequest options), equip included (equip is an activated ability, AE) | activation mana + ward | `Costs.Total` |
| `EngineActivated.AbilityTargetOptions`: offers only targets whose total is payable | `TotalAbilityCost` per target | `Costs.Total` per target |
| `EngineActivated.WhyCannotActivate`: legality of an offered ability | `CanPay(ab.Costs.Mana)`, printed, no ward | `Costs.Total` with no targets (ward is checked per target above) |
| Offered `CastSpell`/`CastAdventure` (`CastableNow`) | no mana check (pool-first; payment rejects later) | unchanged: still no mana check. Stated so the cost change doesn't silently become a legality change |
| Commander tax | **doesn't exist**: commanders are names only (identity, "controls a commander"); no command-zone casting | slot reserved in `Costs.Total`; no work now |
| Smoke checker (`CheckCard.StockCost`, `EnsureMana(def.Cost)`) | printed cost | stocks `Costs.Total` for the spell it is about to cast (a reduction then stocks less, an increase more) |
| Test bots (`LeaveTests.PickPriority`, fuzz mana-aware bot) | `CanPay(def.Cost)` | the same public read (test code, so not a commit path) |

`Costs.Total(state, cards, payer, CostSubject, targets) → ManaCost` lives in one new module, `Costs.cs` (the same
one-module rule as I11 for layers, replacements and SBA; I'll propose it as an I11 extension). It is a pure read of
state and the characteristics view. `CostSubject` is either (spell definition as cast, Adventure flag, hand/exile
object) or (source object, ability index). The modifiers are collected from the battlefield's static abilities and the
subject's own `self` entry.

**Which characteristics are read:** the engine moves the card hand→stack after payment (the spell path, D29 "pays mana before the move"). So the
characteristics are those the spell **will have on the stack**: the Adventure's own characteristics when cast as an
Adventure (716.3b), the card's otherwise. The caster is the spell's controller.

## 4. Source leaves, controller changes or leaves; lock-in

- **Lock-in (601.2f):** the total is computed once, when the payment request is raised (`ManaPaymentRequest`,
  `AbilityManaPaymentRequest`, or at commit when no payment request is needed), and **stored in the staging**
  (`PendingCast.LockedCost`, `PendingActivation.LockedCost`). `SubmitMana` and the activation commit pay the stored total.
  Today `SubmitMana` recomputes from live state. That makes no difference now but would once a modifier can change in
  between (see the next point). The request itself carries the cost and is logged with its answer, so replay is unchanged
  (I8). No new event.
- **A player leaves while a payment request is pending (D52):** the total is already locked in, so it doesn't change even
  if the leaver controlled a modifier. The kept request is re-raised unchanged (same id, B6). Before lock-in (at a target
  request, say), nothing is cached: the next computation simply doesn't see the departed modifiers.
- **The modifier's source leaves the battlefield or loses its abilities** before lock-in: it isn't counted. After: no
  effect.
- **Controller changes:** `caster: you/opponent` is evaluated against the source's **derived** controller at computation
  time (I23). A gain-control effect before lock-in changes whose spells it affects. After lock-in it doesn't.
- **Counted amounts** (Embercleave's attackers, Earthquake Dragon's Dragons) are read at computation time too, and locked
  with the total.
- **Offered actions** use fresh computations (no lock), so an offered ability can become unpayable at commit only through
  a mid-activation leave. D52's existing reversal (734.1) covers that.

## 5. Schema, manifest, version

- **Schema v0.16** (minor, additive, I13): `abilities[*]` gains `{"kind":"costModifier", appliesTo, direction, amount,
  affected}`. The card gains `costModifier` (the `self` position) with the same fields minus `appliesTo` (always `spell`).
  `amount` is `{"mana":"{1}"}`, `{"mana":"{1}","per":<selector>}` or `{"totalManaValue":<selector>}`. New
  `contract/card-dsl.v0.16.json` + `schema-diff-v015-v016.json` (exit 0: additive).
- **Manifest** (generated from `DslVocabulary`, I12): new key `costModifiers` = `{ positions: [static, self], appliesTo:
  [spell], directions: [increase, reduce], amountKinds: [fixed], affected: [colors, types, subtypes, caster, turn],
  caster: [you, opponent, any], turn: [any, casterTurn, notCasterTurn] }` in part 1. Part 2 adds `amountKinds: per,
  totalManaValue`, `appliesTo: activated`, and `affected: targets, source`. Unsupported fields are rejected by name until
  their part ships.
- **Version:** engine 0.3.21 for part 1 (schema v0.16), 0.3.22 for part 2 (schema v0.17 if new fields).
- **Tests planned:** each deck card in a hand test (reduction floors: Pearl Medallion on a {W} spell costs {W}, not {0};
  Dragonspeaker Shaman on a {1}{R} Dragon costs {R}). Defense Grid on the caster's turn vs. another turn. Two reductions
  in both orders (equal totals). Lock-in vs. a leave at the payment request (the total doesn't change). A gain-control
  change before lock-in. Ward added after the floor. The smoke checker on each deck card. Every scenario test runs
  `FuzzTests.ValidateState` and replay equality. Fuzz pool: add Pearl Medallion and Defense Grid shapes.

## 6. Changes from review (ruling d4391ad, W1–W6)

**W1 — the four cards, Oracle text from the compiler's `oracle-cards-20261127` (cited by the ruling):**

| Card | Oracle text (short) | Placement |
|---|---|---|
| Dwarven Mauler | equip abilities you activate that target this creature cost {2} less | part 2: `appliesTo: activated`, ability kind equip, `targets: self` |
| The Lonely Mountain | {4}{R}, {T}: create a 2/2 Dwarf; this ability costs {1} less for each Equipment you control | part 2: self position on the ability (W4), counted |
| Kíli the Resourceful | may pay {0} rather than the equip cost of the first equip each turn | **out of scope**: an alternative cost (118.9), not a modifier |
| Buster Sword | then you may cast a spell … without paying its mana cost | **out of scope**: casting without paying (118.9, from a trigger) |

**W2 — `affected` is a general selector.** New selector position `costAffected` (the spell being paid for). Legal fields:
`of`, `controller`, `types`, `notTypes`, `anyTypes`, `subtypes`, `notSubtypes`, `anySubtypes`, and two new ones, `colors`
(all of) and `anyColors` (at least one of), both v0.16 and `costAffected` only. A constraint requires `of: spell`.
`controller` is relative to the modifier's derived controller (I23): `you` = spells you cast, `opponent` = your opponents'.
What is read (I21: a characteristics view built by `Costs.cs`, never a `Derived*` call from `Selectors`): the spell as it
will be on the stack (§3): types and subtypes of the definition being cast (the Adventure's for an Adventure, 716.3b), its
controller = the caster, and its **colours from its mana cost** (105.2, 202.2a), not `colorIdentity` (that is colour
identity, 903.4; see the report's findings). The four shapes the ruling names are tests:
Thalia `{of:spell, notTypes:[Creature]}` (increase {1}), Goblin Electromancer `{of:spell, controller:you,
anyTypes:[Instant,Sorcery]}` (reduce {1}), Grand Arbiter Augustin IV `{of:spell, controller:opponent}` (increase {1}),
Sphere of Resistance `{of:spell}` (increase {1}). `turn` stays a field of its own (Defense Grid).

**W3 — increases before reductions (INT-14, level 2; ruling updated in reviewer commit 06f66b3).** The official Pearl
Medallion rulings (2023-07-28) say to apply cost increases before cost reductions, and that the reduction touches only the
generic component (601.2f, 118.7a); each component is floored at {0}. Defense Grid and Pearl Medallion on a {W} spell cast in
another player's turn: {W} + {3} = {3}{W}, then − {1} generic = **{2}{W}** (reductions first would give {3}{W}). Tests: that
case; two Medallions on a {1}{W} spell cost {W} (they stack and stop at zero generic); one Medallion on a {W} spell still
costs {W}. Ablations: reductions first; no floor.

**W4 — the self position sits on the object it changes.** For a spell: card field `costModifier` (`direction`, `amount`,
optional `turn`; no `appliesTo` and no `affected`, since the subject is the card itself). For an activated ability (part 2):
the same object under that ability, `abilities[i].costModifier`. Part 1 codes only the card field; the ability field is
not in the v0.16 schema (unknown, Structure) and arrives in v0.17 with the same object shape, so nothing already written
changes. A self modifier is read from the definition being cast, so an adventurer card's self modifier doesn't apply to its
Adventure and the reverse (716.3b).

**W5 — X.** 107.3a: the controller announces X as part of casting. The same Pearl Medallion rulings (level 2, recorded in
INT-14) settle the order: X is chosen before the total cost is worked out, so a generic reduction applies after X and can
lower the X part. **The engine has no {X} in mana costs:** `ManaCost` can't hold X and no DSL card can carry one (the copy
note in `Dsl.cs`, Q4). Until now a card with `{X}` in its `manaCost` made the load throw; part 1 makes it a named
`Unimplemented` rejection ("{X} in a mana cost not implemented (107.3a)") in the checker, pinned by a test. The reduction-after-X
order comes with the slice that implements X.

**W6 — "costs N" effects** (Trinisphere, 601.2f "effects that directly affect the total cost") are out of scope. Nothing in
v0.16 can express one: `direction` is `increase | reduce` and an amount is added or subtracted. Any other `direction` is a
`Vocabulary` rejection; a test pins `atLeast`.

**Second Opinion test (ruling d4391ad, unrelated to costs):** two "another creature you control enters" watchers
entering in one event each trigger for the other (603.6a, INT-4).

**Part 1 as built** (unchanged from §1 except as above): `static` and `self` positions, `appliesTo: spell` only (`activated`
is `Unimplemented`), amount `{"mana": …}` only (`per` and `totalManaValue` are `Unimplemented` by name), generic
reductions only (a coloured reduction is `Unimplemented` by name; increases may be coloured), `turn: any | casterTurn |
notCasterTurn`. One module, `Costs.cs` (I11 extension, DECISIONS D53), also computes activation totals (ward only today), so
every site in §3 reads one function; totals are locked into the staging (§4).
